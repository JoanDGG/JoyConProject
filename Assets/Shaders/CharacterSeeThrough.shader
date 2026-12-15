// The player's own character with a see-through option: Standard (metallic) shading, plus a screen-door
// dither driven by _SeeThrough (0 = solid, 1 = gone). PlayerAvatar swaps the character's opaque Standard
// materials for this shader, and PlayerCameraView raises _SeeThrough only while that player's own
// third-person camera renders and the body hides the ball, so the other players still see it solid.
// Shadows never dither.
Shader "JoyConParty/Character See-Through"
{
    Properties
    {
        _Color ("Color", Color) = (1, 1, 1, 1)
        _MainTex ("Albedo", 2D) = "white" {}
        _Glossiness ("Smoothness", Range(0, 1)) = 0.5
        [Gamma] _Metallic ("Metallic", Range(0, 1)) = 0
        [Normal] _BumpMap ("Normal map", 2D) = "bump" {}
        _BumpScale ("Normal scale", Float) = 1
        _EmissionColor ("Emission", Color) = (0, 0, 0, 1)
        _EmissionMap ("Emission map", 2D) = "white" {}
        _SeeThrough ("See-through (0 = solid)", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        LOD 200

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow
        #pragma target 3.0

        sampler2D _MainTex, _BumpMap, _EmissionMap;
        fixed4 _Color, _EmissionColor;
        half _Glossiness, _Metallic, _BumpScale, _SeeThrough;

        struct Input
        {
            float2 uv_MainTex;
            float4 screenPos;
        };

        // 4x4 ordered dither thresholds, (i + 0.5) / 16.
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
            fixed4 albedo = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            o.Albedo = albedo.rgb;
            o.Normal = UnpackScaleNormal(tex2D(_BumpMap, IN.uv_MainTex), _BumpScale);
            o.Emission = tex2D(_EmissionMap, IN.uv_MainTex).rgb * _EmissionColor.rgb;
            o.Metallic = _Metallic;
            o.Smoothness = _Glossiness;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
