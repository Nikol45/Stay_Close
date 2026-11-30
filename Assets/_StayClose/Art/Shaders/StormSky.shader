Shader "Stay Close/Storm Sky"
{
    Properties
    {
        [NoScaleOffset] _OvercastSky ("Overcast HDRI", 2D) = "black" {}
        [NoScaleOffset] _NightSky ("Night HDRI", 2D) = "black" {}
        _Opacity ("Opacity", Range(0, 1)) = 0
        _Night ("Night", Range(0, 1)) = 0
        _OvercastExposure ("Overcast Exposure", Float) = 0.85
        _NightExposure ("Night Exposure", Float) = 0.25
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-150" }
        Pass
        {
            Cull Front
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_OvercastSky);
            SAMPLER(sampler_OvercastSky);
            TEXTURE2D(_NightSky);
            SAMPLER(sampler_NightSky);

            CBUFFER_START(UnityPerMaterial)
                float _Opacity;
                float _Night;
                float _OvercastExposure;
                float _NightExposure;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 direction : TEXCOORD0;
            };

            Varyings Vert(float3 positionOS : POSITION)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(positionOS);
                output.positionCS.z = UNITY_RAW_FAR_CLIP_VALUE * output.positionCS.w;
                output.direction = positionOS;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 direction = normalize(input.direction);
                float2 uv = float2(0.5 - atan2(direction.z, direction.x) / TWO_PI,
                    1.0 - acos(clamp(direction.y, -1.0, 1.0)) / PI);
                half3 color;
                if (_Night > 0.5)
                    color = SAMPLE_TEXTURE2D(_NightSky, sampler_NightSky, uv).rgb * _NightExposure;
                else
                    color = SAMPLE_TEXTURE2D(_OvercastSky, sampler_OvercastSky, uv).rgb * _OvercastExposure;
                return half4(color, _Opacity);
            }
            ENDHLSL
        }
    }
}
