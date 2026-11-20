Shader "Stay Close/Scent/Prey Track URP"
{
    Properties
    {
        _TrackColor ("Track Color", Color) = (1, 0.90, 0.68, 1)
        [HideInInspector] _TrackStyle ("Track Style", Float) = 0
        [HideInInspector] _DustMode ("Dust Mode", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+10" }
        Pass
        {
            Name "ScentTrack"
            
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            
            CBUFFER_START(UnityPerMaterial)
                float4 _TrackColor;
                float _TrackStyle;
                float _DustMode;
            CBUFFER_END
            
            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            
            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings output;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }

            float Pad(float2 sampleUV, float2 center, float2 padSize)
            {
                return (1.0 - length((sampleUV - center) / padSize)) * min(padSize.x, padSize.y);
            }

            float Toe(float2 sampleUV, float2 startUV, float2 endUV, float radius)
            {
                float2 spanUV = endUV - startUV;
                float along = saturate(dot(sampleUV - startUV, spanUV) / max(dot(spanUV, spanUV), 0.00001));
                float distanceToToe = length(sampleUV - (startUV + spanUV * along));
                
                return radius - distanceToToe;
            }

            float Cross2(float2 a, float2 b) { return a.x * b.y - a.y * b.x; }

            float WebTriangle(float2 sampleUV, float2 a, float2 b, float2 c)
            {
                float orientation = Cross2(b - a, c - a) >= 0.0 ? 1.0 : -1.0;
                float ab = orientation * Cross2(b - a, sampleUV - a) / max(length(b - a), 0.00001);
                float bc = orientation * Cross2(c - b, sampleUV - b) / max(length(c - b), 0.00001);
                float ca = orientation * Cross2(a - c, sampleUV - c) / max(length(a - c), 0.00001);
                
                return min(ab, min(bc, ca));
            }

            float MouseMask(float2 sampleUV)
            {
                float mask = Pad(sampleUV, float2(0, -0.30), float2(0.28, 0.33));
                
                mask = max(mask, Toe(sampleUV, float2(-0.18, -0.05), float2(-0.53, 0.34), 0.055));
                mask = max(mask, Toe(sampleUV, float2(-0.07, 0.03), float2(-0.22, 0.65), 0.052));
                mask = max(mask, Toe(sampleUV, float2(0.07, 0.03), float2(0.22, 0.65), 0.052));
                mask = max(mask, Toe(sampleUV, float2(0.18, -0.05), float2(0.53, 0.34), 0.055));
                
                return mask;
            }

            float FrogMask(float2 sampleUV)
            {
                float2 heelUV = float2(0, -0.45);
                float mask = Pad(sampleUV, heelUV, float2(0.17, 0.22));
                
                mask = max(mask, WebTriangle(sampleUV, heelUV, float2(-0.62, 0.05), float2(-0.37, 0.4)));
                mask = max(mask, WebTriangle(sampleUV, heelUV, float2(-0.37, 0.4), float2(0, 0.55)));
                mask = max(mask, WebTriangle(sampleUV, heelUV, float2(0, 0.55), float2(0.37, 0.4)));
                mask = max(mask, WebTriangle(sampleUV, heelUV, float2(0.37, 0.4), float2(0.62, 0.05)));
                mask = max(mask, Toe(sampleUV, float2(-0.05, -0.25), float2(-0.84, 0.21), 0.065));
                mask = max(mask, Toe(sampleUV, float2(-0.10, -0.17), float2(-0.46, 0.68), 0.065));
                mask = max(mask, Toe(sampleUV, float2(0, -0.08), float2(0, 0.87), 0.07));
                mask = max(mask, Toe(sampleUV, float2(0.10, -0.17), float2(0.46, 0.68), 0.065));
                mask = max(mask, Toe(sampleUV, float2(0.05, -0.25), float2(0.84, 0.21), 0.065));
                
                return mask;
            }

            float RabbitMask(float2 sampleUV)
            {
                float mask = Pad(sampleUV, float2(0, -0.05), float2(0.25, 0.70));
                
                mask = max(mask, Pad(sampleUV, float2(0, -0.43), float2(0.20, 0.37)));
                mask = max(mask, Pad(sampleUV, float2(-0.23, 0.51), float2(0.11, 0.15)));
                mask = max(mask, Pad(sampleUV, float2(-0.085, 0.69), float2(0.105, 0.15)));
                mask = max(mask, Pad(sampleUV, float2(0.085, 0.69), float2(0.105, 0.15)));
                mask = max(mask, Pad(sampleUV, float2(0.23, 0.51), float2(0.11, 0.15)));
                
                return mask;
            }

            float ChickenMask(float2 sampleUV)
            {
                float2 jointUV = float2(0.0, -0.12);

                float mask = Pad(sampleUV, jointUV, float2(0.10, 0.13));

                mask = max(mask, Toe(sampleUV, jointUV, float2(-0.55, 0.48), 0.055));

                mask = max(mask, Toe(sampleUV, jointUV, float2(0.0, 0.82), 0.06));

                mask = max(mask, Toe(sampleUV, jointUV, float2(0.55, 0.48), 0.055));

                mask = max(mask, Toe(sampleUV, jointUV, float2(0.0, -0.68), 0.045));

                return mask;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 sampleUV = input.uv * 2.0 - 1.0;
                if (_DustMode > 0.5)
                {
                    half dust = input.color.a * (1.0 - smoothstep(0.08, 1.0, length(sampleUV)));
                    return half4(input.color.rgb * dust, dust);
                }

                float edgeDistance;
                if (_TrackStyle < 0.5)
                    edgeDistance = MouseMask(sampleUV);
                else if (_TrackStyle < 1.5)
                    edgeDistance = FrogMask(sampleUV);
                else if (_TrackStyle < 2.5)
                    edgeDistance = RabbitMask(sampleUV);
                else
                    edgeDistance = ChickenMask(sampleUV);

                float antialias = clamp(fwidth(edgeDistance), 0.008, 0.035);
                half core = smoothstep(-antialias, antialias, edgeDistance);
                half outline = smoothstep(-antialias, antialias, edgeDistance + 0.045);
                half3 ink = core * _TrackColor.rgb + (outline - core) * half3(0.12, 0.07, 0.035);
                return half4(ink * _TrackColor.a, outline * _TrackColor.a);
            }
            ENDHLSL
        }
    }
}