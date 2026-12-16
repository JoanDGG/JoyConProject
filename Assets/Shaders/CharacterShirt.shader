// A character's shirt with a design (CharacterShirt / ShirtDesign): a base color, a pattern (stripes,
// squares, diagonals or a tileable texture), a number on the back (and optionally the chest) and logos.
// The kit's meshes only have color-swatch UVs, so everything is placed with the vertex's T-pose position
// and normal in meters (TEXCOORD2 / TEXCOORD3, written by CharacterShirt): x right, y up, z forward.
// They move with the skinning, so the design stays on the cloth.
Shader "JoyConParty/Character Shirt"
{
    Properties
    {
        _MainTex ("Original (kit atlas)", 2D) = "white" {}
        _KeepOriginal ("Keep original shading", Range(0, 1)) = 0
        _BaseColor ("Base color", Color) = (1, 1, 1, 1)
        _PatternColor ("Pattern color", Color) = (0.1, 0.3, 0.8, 1)
        [Enum(Solid,0,Horizontal Stripes,1,Vertical Stripes,2,Squares,3,Diagonal,4,Texture,5)] _Pattern ("Pattern", Float) = 0
        _PatternScale ("Repeats per meter", Float) = 8
        _PatternWidth ("Stripe width", Range(0.05, 0.95)) = 0.5
        _PatternTex ("Pattern texture (tileable)", 2D) = "white" {}
        _TintPatternTex ("Tint the texture with the pattern color", Float) = 1
        _NumberTex ("Number (alpha)", 2D) = "black" {}
        _NumberColor ("Number color", Color) = (1, 1, 1, 1)
        _NumberRect ("Back number: center x, center y, width, height", Vector) = (0, 1, 0.2, 0.2)
        _FrontNumberRect ("Chest number (0 size = none)", Vector) = (0, 1, 0, 0)
        _ChestLogoTex ("Chest logo", 2D) = "black" {}
        _ChestLogoUV ("Chest logo UV (scale xy, offset zw)", Vector) = (1, 1, 0, 0)
        _ChestLogoRect ("Chest logo rect (0 size = none)", Vector) = (0, 1, 0, 0)
        _BackLogoTex ("Back logo", 2D) = "black" {}
        _BackLogoUV ("Back logo UV (scale xy, offset zw)", Vector) = (1, 1, 0, 0)
        _BackLogoRect ("Back logo rect (0 size = none)", Vector) = (0, 1, 0, 0)
        _Glossiness ("Smoothness", Range(0, 1)) = 0.15
        _SeeThrough ("See-through (0 = solid)", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        LOD 200

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert addshadow nolightmap nodynlightmap nodirlightmap nometa noshadowmask
        // 3.5 for one more interpolator (the screen position of the see-through dither).
        #pragma target 3.5

        sampler2D _MainTex, _PatternTex, _NumberTex, _ChestLogoTex, _BackLogoTex;
        float4 _MainTex_ST;
        float _KeepOriginal, _Pattern, _PatternScale, _PatternWidth, _TintPatternTex, _Glossiness, _SeeThrough;
        fixed4 _BaseColor, _PatternColor, _NumberColor;
        float4 _NumberRect, _FrontNumberRect, _ChestLogoRect, _BackLogoRect, _ChestLogoUV, _BackLogoUV;

        struct Input
        {
            // Packed to save interpolators: T-pose position + uv.x, T-pose normal + uv.y.
            float4 bindPosU;
            float4 bindNormalV;
            float4 screenPos;
        };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            float2 uv = TRANSFORM_TEX(v.texcoord.xy, _MainTex);
            o.bindPosU = float4(v.texcoord2.xyz, uv.x);
            o.bindNormalV = float4(v.texcoord3.xyz, uv.y);
        }

        // 1 inside a stripe, 0 outside, with soft edges one pixel wide.
        float Stripe(float t, float width)
        {
            float aa = max(fwidth(t), 0.0001);
            float d = abs(frac(t) - 0.5);
            return 1 - smoothstep(width * 0.5 - aa, width * 0.5 + aa, d);
        }

        float Checker(float2 t)
        {
            float a = Stripe(t.x, 0.5);
            float b = Stripe(t.y, 0.5);
            return a + b - 2 * a * b;
        }

        // How much pattern color there is, for one projection plane (u across, v up).
        float PatternOnPlane(float2 plane)
        {
            float2 t = plane * _PatternScale;
            if (_Pattern < 1.5) return Stripe(t.y, _PatternWidth);
            if (_Pattern < 2.5) return Stripe(t.x, _PatternWidth);
            if (_Pattern < 3.5) return Checker(t);
            return Stripe((t.x + t.y) * 0.7071, _PatternWidth);
        }

        // A decal projected along z: front (facing +z) or back. rect = center x, center y, width, height.
        // Returns the decal's uv in xy and whether this point is on it in z.
        float3 Decal(float3 p, float3 n, float4 rect, bool front)
        {
            if (rect.z <= 0 || rect.w <= 0) return float3(0, 0, 0);
            float facing = front ? n.z : -n.z;
            // Seen from the front, the character's right (+x) is on the viewer's left.
            float u = (front ? rect.x - p.x : p.x - rect.x) / rect.z + 0.5;
            float v = (p.y - rect.y) / rect.w + 0.5;
            float inside = step(0, u) * step(u, 1) * step(0, v) * step(v, 1) * smoothstep(0.05, 0.35, facing);
            return float3(u, v, inside);
        }

        // 4x4 ordered dither thresholds, (i + 0.5) / 16 (same as Character See-Through).
        static const float SeeThroughBayer[16] =
        {
            0.03125, 0.53125, 0.15625, 0.65625,
            0.78125, 0.28125, 0.90625, 0.40625,
            0.21875, 0.71875, 0.09375, 0.59375,
            0.96875, 0.46875, 0.84375, 0.34375
        };

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            #ifndef UNITY_PASS_SHADOWCASTER
            if (_SeeThrough > 0.001)
            {
                float2 pixel = floor(IN.screenPos.xy / max(IN.screenPos.w, 1e-5) * _ScreenParams.xy);
                int index = (int)fmod(pixel.x, 4) + 4 * (int)fmod(pixel.y, 4);
                clip(SeeThroughBayer[index] - _SeeThrough);
            }
            #endif
            float3 p = IN.bindPosU.xyz;
            float3 n = normalize(IN.bindNormalV.xyz + float3(0, 0, 0.0001));
            float3 w = abs(n);
            w /= (w.x + w.y + w.z);

            fixed3 color = _BaseColor.rgb;
            if (_Pattern > 4.5)
            {
                // Tileable texture, projected from the front/back, the sides and above.
                fixed4 front = tex2D(_PatternTex, p.xy * _PatternScale * 0.25);
                fixed4 side = tex2D(_PatternTex, p.zy * _PatternScale * 0.25);
                fixed4 top = tex2D(_PatternTex, p.xz * _PatternScale * 0.25);
                fixed4 tiled = front * w.z + side * w.x + top * w.y;
                if (_TintPatternTex > 0.5)
                {
                    float amount = dot(tiled.rgb, float3(0.299, 0.587, 0.114)) * tiled.a;
                    color = lerp(_BaseColor.rgb, _PatternColor.rgb, amount);
                }
                else color = lerp(_BaseColor.rgb, tiled.rgb, tiled.a);
            }
            else if (_Pattern > 0.5)
            {
                float amount = PatternOnPlane(p.xy) * w.z + PatternOnPlane(float2(p.z, p.y)) * w.x
                             + PatternOnPlane(p.xz) * w.y;
                color = lerp(_BaseColor.rgb, _PatternColor.rgb, saturate(amount));
            }

            float3 d = Decal(p, n, _BackLogoRect, false);
            fixed4 logo = tex2D(_BackLogoTex, d.xy * _BackLogoUV.xy + _BackLogoUV.zw);
            color = lerp(color, logo.rgb, logo.a * d.z);

            d = Decal(p, n, _ChestLogoRect, true);
            logo = tex2D(_ChestLogoTex, d.xy * _ChestLogoUV.xy + _ChestLogoUV.zw);
            color = lerp(color, logo.rgb, logo.a * d.z);

            d = Decal(p, n, _NumberRect, false);
            color = lerp(color, _NumberColor.rgb, tex2D(_NumberTex, d.xy).a * d.z);
            d = Decal(p, n, _FrontNumberRect, true);
            color = lerp(color, _NumberColor.rgb, tex2D(_NumberTex, d.xy).a * d.z);

            // Optionally keep the kit's own light and dark details (seams, trims) on top of the design.
            fixed3 original = tex2D(_MainTex, float2(IN.bindPosU.w, IN.bindNormalV.w)).rgb;
            float shade = dot(original, float3(0.299, 0.587, 0.114)) * 2;
            color *= lerp(1, saturate(shade), _KeepOriginal);

            o.Albedo = color;
            o.Smoothness = _Glossiness;
            o.Metallic = 0;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
