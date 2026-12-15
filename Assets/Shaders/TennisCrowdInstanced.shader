Shader "Crowd/Instanced Spectator"
{
    Properties
    {
        _CrowdColor ("Crowd Color", Color) = (1,1,1,1)
        _SwayStrength ("Sway Strength", Float) = 1
    }

    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" }
        Pass
        {
            Lighting Off
            Cull Back
            ZWrite On

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling
            #include "UnityCG.cginc"

            UNITY_INSTANCING_BUFFER_START(CrowdProps)
                UNITY_DEFINE_INSTANCED_PROP(float4, _CrowdColor)
                UNITY_DEFINE_INSTANCED_PROP(float4, _CrowdData)
            UNITY_INSTANCING_BUFFER_END(CrowdProps)

            struct appdata
            {
                float4 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float3 worldPos : TEXCOORD0;
                float4 screenPos : TEXCOORD1;
            };

            float _SwayStrength;
            // Global, set by TennisPolishDirector while the crowd cheers (0 = idle, 1 = on their feet).
            float _CrowdExcitement;
            // Globals set by PlayerCameraView before each camera renders: a third-person camera sees through
            // the spectators it is inside of or that stand between it and its player (dithered out).
            // xyz = where the camera sees from, w = how much (0 = off, 1 = full).
            float4 _CrowdFadeEye;
            // xyz = the player's character, w = radius of the see-through tube from the camera to it.
            float4 _CrowdFadeTarget;
            // x = closer than this to the camera: hidden; y = farther than this: fully shown (meters).
            float4 _CrowdFadeNear;

            v2f vert(appdata input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float4 data = UNITY_ACCESS_INSTANCED_PROP(CrowdProps, _CrowdData);
                float topMask = saturate(input.vertex.y * 1.7);
                float frequency = data.w * data.y;
                float excitement = saturate(_CrowdExcitement);
                float sway = sin(_Time.y * frequency + data.x) * data.z * _SwayStrength * (1.0 + excitement * 1.5);
                input.vertex.x += sway * topMask;
                input.vertex.y += abs(sin(_Time.y * frequency * 0.7 + data.x)) * data.z * 0.16 * topMask;
                // Cheering: each spectator jumps on its own rhythm.
                input.vertex.y += excitement * abs(sin(_Time.y * (5.0 + data.y * 3.0) + data.x * 3.0)) * 0.14;

                v2f output;
                output.vertex = UnityObjectToClipPos(input.vertex);
                output.color = UNITY_ACCESS_INSTANCED_PROP(CrowdProps, _CrowdColor);
                output.worldPos = mul(unity_ObjectToWorld, input.vertex).xyz;
                output.screenPos = ComputeScreenPos(output.vertex);
                return output;
            }

            static const float BayerMatrix[16] = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };

            // 4x4 ordered dither threshold for a pixel, in (0, 1).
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

                // Between the camera and the player: inside a tube around that line.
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
                return input.color;
            }
            ENDCG
        }
    }
}
