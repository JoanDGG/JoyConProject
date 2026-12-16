Shader "Crowd/See-Through Unlit"
{
    // The stadium stands and their banners: a flat color (times an optional texture) that a third-person
    // camera sees through, dithered out, where it is inside them or they stand between it and its player.
    // Same rules and globals as the spectators (Crowd/Instanced Spectator), set by PlayerCameraView.
    Properties
    {
        _Color ("Color", Color) = (1, 1, 1, 1)
        _MainTex ("Texture", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        LOD 100

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
                float4 screenPos : TEXCOORD2;
            };

            fixed4 _Color;
            sampler2D _MainTex;
            float4 _MainTex_ST;
            // See Crowd/Instanced Spectator: xyz = where the camera sees from, w = how much (0 = off).
            float4 _CrowdFadeEye;
            // xyz = the player's character, w = radius of the see-through tube from the camera to it.
            float4 _CrowdFadeTarget;
            // x = closer than this to the camera: hidden; y = farther than this: fully shown (meters).
            float4 _CrowdFadeNear;

            v2f vert(appdata input)
            {
                v2f output;
                output.vertex = UnityObjectToClipPos(input.vertex);
                output.uv = TRANSFORM_TEX(input.uv, _MainTex);
                output.worldPos = mul(unity_ObjectToWorld, input.vertex).xyz;
                output.screenPos = ComputeScreenPos(output.vertex);
                return output;
            }

            static const float BayerMatrix[16] = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };

            float Bayer4(float2 pixel)
            {
                int2 cell = int2(fmod(pixel, 4.0));
                return (BayerMatrix[cell.y * 4 + cell.x] + 0.5) / 16.0;
            }

            // 1 = fully shown, 0 = hidden.
            float Visibility(float3 position)
            {
                float3 eye = _CrowdFadeEye.xyz;
                float nearRange = max(0.001, _CrowdFadeNear.y - _CrowdFadeNear.x);
                float visible = saturate((distance(position, eye) - _CrowdFadeNear.x) / nearRange);

                float3 toPlayer = _CrowdFadeTarget.xyz - eye;
                float along = dot(position - eye, toPlayer) / max(dot(toPlayer, toPlayer), 0.0001);
                if (along > 0.0 && along < 1.0)
                {
                    float radius = max(0.001, _CrowdFadeTarget.w);
                    float away = distance(position, eye + toPlayer * along);
                    visible = min(visible, saturate((away - radius * 0.6) / (radius * 0.4)));
                }
                return lerp(1.0, visible, saturate(_CrowdFadeEye.w));
            }

            fixed4 frag(v2f input) : SV_Target
            {
                if (_CrowdFadeEye.w > 0.0)
                {
                    float visible = Visibility(input.worldPos);
                    if (visible < 0.999)
                    {
                        float2 pixel = floor(input.screenPos.xy / max(input.screenPos.w, 0.0001) * _ScreenParams.xy);
                        clip(visible - Bayer4(pixel));
                    }
                }
                return tex2D(_MainTex, input.uv) * _Color;
            }
            ENDCG
        }
    }
    Fallback "Unlit/Color"
}
