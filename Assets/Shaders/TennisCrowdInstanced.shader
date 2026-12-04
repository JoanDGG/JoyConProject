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
            };

            float _SwayStrength;
            // Global, set by TennisPolishDirector while the crowd cheers (0 = idle, 1 = on their feet).
            float _CrowdExcitement;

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
                return output;
            }

            fixed4 frag(v2f input) : SV_Target
            {
                return input.color;
            }
            ENDCG
        }
    }
}
