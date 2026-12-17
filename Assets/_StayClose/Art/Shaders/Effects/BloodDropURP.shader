Shader "Stay Close/Effects/Blood Drop URP"
{
    Properties
    {
        _Color ("Color", Color) = (0.3, 0.01, 0.01, 0.9)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off
            ZWrite Off
            Offset -1, -1
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(float4 positionOS : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(positionOS.xyz);
                output.uv = uv * 2.0 - 1.0;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float angle = atan2(input.uv.y, input.uv.x);
                float edge = 0.85 + 0.05 * sin(angle * 2.0) + 0.04 * sin(angle * 5.0 + 1.0);
                float mask = smoothstep(edge, edge - 0.12, length(input.uv));
                return half4(_Color.rgb, _Color.a * mask);
            }
            ENDHLSL
        }
    }
}
