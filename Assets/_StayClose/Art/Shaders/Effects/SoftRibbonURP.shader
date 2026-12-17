Shader "Stay Close/Effects/Soft Ribbon URP"
{
    Properties
    {
        _Color ("Color", Color) = (1, 1, 1, 1)
        _Smoke ("Smoke", Range(0, 1)) = 0
        _SmokeScale ("Smoke Scale", Float) = 1.4
        _SmokeSpeed ("Smoke Speed", Float) = 0.5
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+10" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Smoke;
                float _SmokeScale;
                float _SmokeSpeed;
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
                output.color = input.color * _Color;
                output.uv = input.uv;
                return output;
            }

            float Hash(float2 cell)
            {
                return frac(sin(dot(cell, float2(127.1, 311.7))) * 43758.5453);
            }

            float Noise(float2 position)
            {
                float2 cell = floor(position);
                float2 blend = smoothstep(0.0, 1.0, frac(position));
                float bottom = lerp(Hash(cell), Hash(cell + float2(1, 0)), blend.x);
                float top = lerp(Hash(cell + float2(0, 1)), Hash(cell + float2(1, 1)), blend.x);
                return lerp(bottom, top, blend.y);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 flow = float2(input.uv.x * _SmokeScale - _Time.y * _SmokeSpeed, input.uv.y * 2.0);
                float wisps = Noise(flow) * 0.65 + Noise(flow * 2.7 + 5.3) * 0.35;
                float across = abs(input.uv.y + (wisps - 0.5) * 0.45 * _Smoke - 0.5) * 2.0;
                float softness = smoothstep(1.0, 0.0, across);
                float density = lerp(1.0, wisps * 1.35, _Smoke);
                return half4(input.color.rgb, input.color.a * softness * saturate(density));
            }
            ENDHLSL
        }
    }
}
