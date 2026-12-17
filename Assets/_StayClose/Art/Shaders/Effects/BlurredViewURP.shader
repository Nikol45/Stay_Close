Shader "Stay Close/Effects/Blurred View URP"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        _Radius ("Radius", Range(0, 0.05)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float _Radius;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float detail = max(0.0, log2(_Radius * _ScreenParams.y * 0.45));
                half3 sum = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, input.uv, detail).rgb;
                float2 scale = float2(_ScreenParams.y / _ScreenParams.x, 1.0) * _Radius;
                for (int i = 1; i <= 28; i++)
                {
                    float angle = i * 2.39996;
                    float2 offset = float2(cos(angle), sin(angle)) * sqrt(i / 28.0) * scale;
                    sum += SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, input.uv + offset, detail).rgb;
                }
                return half4(sum / 29.0, input.color.a);
            }
            ENDHLSL
        }
    }
}
