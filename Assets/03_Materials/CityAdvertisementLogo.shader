Shader "Radiator/City Advertisement Logo"
{
    Properties
    {
        _WideLogo ("ASTRAtech Wordmark", 2D) = "black" {}
        _Logogram ("ASTRAtech Logogram", 2D) = "black" {}
        _BoardColor ("Board", Color) = (0.94, 0.96, 0.98, 1)
        _LogoColor ("Brand Blue", Color) = (0.043, 0.353, 0.627, 1)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" }
        Pass
        {
            Cull Back
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_WideLogo);
            SAMPLER(sampler_WideLogo);
            TEXTURE2D(_Logogram);
            SAMPLER(sampler_Logogram);

            CBUFFER_START(UnityPerMaterial)
                half4 _BoardColor;
                half4 _LogoColor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 logoUV : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 logoUV : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.logoUV = input.logoUV;
                return output;
            }

            half InLogoBounds(float2 uv)
            {
                return all(uv >= 0) && all(uv <= 1) ? 1 : 0;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.logoUV.xy;
                half mask;
                if (input.logoUV.z < 0.5)
                {
                    mask = SAMPLE_TEXTURE2D(_WideLogo, sampler_WideLogo, uv).a * InLogoBounds(uv);
                }
                else
                {
                    float2 symbolUV = (uv - float2(0.5, 0.63)) / 0.89 + 0.5;
                    float2 captionUV = (uv - float2(0.12, 0.13)) / float2(0.76, 0.19);
                    float2 sourceUV = lerp(float2(0.248, 0), float2(1, 0.68), captionUV);
                    half symbol = SAMPLE_TEXTURE2D(_Logogram, sampler_Logogram, symbolUV).a *
                        InLogoBounds(symbolUV);
                    half caption = SAMPLE_TEXTURE2D(_WideLogo, sampler_WideLogo, sourceUV).a *
                        InLogoBounds(captionUV);
                    mask = max(symbol, caption) * InLogoBounds(uv);
                }

                return lerp(_BoardColor, _LogoColor, mask);
            }
            ENDHLSL
        }
    }
}
