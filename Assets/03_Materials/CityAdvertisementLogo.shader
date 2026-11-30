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
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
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
                float2 atlasUV : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 atlasUV : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.atlasUV = input.atlasUV;
                return output;
            }

            half InLogoBounds(float2 uv)
            {
                return all(uv >= 0) && all(uv <= 1) ? 1 : 0;
            }

            // Use the same advertising cells as the city's original atlas.
            float4 AdvertisementCell(float2 atlas)
            {
                if (atlas.x < 0.5)
                {
                    float left = atlas.x < 0.375 ? 0.315 : atlas.x < 0.4375 ? 0.375 : 0.4375;
                    float right = atlas.x < 0.375 ? 0.375 : atlas.x < 0.4375 ? 0.4375 : 0.5;
                    return float4(left, 0, right, 0.313);
                }

                if (atlas.y < 0.25)
                {
                    float row = floor(atlas.y * 16.0) * 0.0625;
                    return float4(0.5, row, 0.8125, row + 0.0625);
                }

                if (atlas.y < 0.40625)
                    return atlas.x < 0.75 ? float4(0.5, 0.25, 0.75, 0.40625) : float4(0.75, 0.25, 1, 0.40625);

                if (atlas.x < 0.75)
                    return float4(0.5, 0.40625, 0.75, 0.5);

                return atlas.x < 0.875 ? float4(0.75, 0.40625, 0.875, 0.5) : float4(0.875, 0.40625, 1, 0.5);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 atlas = float2(input.atlasUV.x, 1.0 - input.atlasUV.y);
                float4 cell = AdvertisementCell(atlas);
                float2 cellSize = cell.zw - cell.xy;
                float2 centered = (atlas - cell.xy) / cellSize - 0.5;
                float aspect = cellSize.x / cellSize.y;
                half mask;
                if (aspect >= 2.2)
                {
                    float width = min(0.86, 0.74 * 4.54 / aspect);
                    float2 uv = centered / float2(width, width * aspect / 4.54) + 0.5;
                    mask = SAMPLE_TEXTURE2D(_WideLogo, sampler_WideLogo, uv).a * InLogoBounds(uv);
                }
                else
                {
                    float2 size = 0.85 * float2(min(1.0, rcp(aspect)), min(1.0, aspect));
                    float2 uv = centered / size + 0.5;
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
