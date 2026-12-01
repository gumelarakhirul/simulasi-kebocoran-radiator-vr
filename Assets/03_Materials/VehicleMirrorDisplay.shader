Shader "Radiator/Vehicle Mirror Display"
{
    Properties
    {
        _MirrorTexture ("Mirror Camera", 2D) = "black" {}
        _ProjectU ("Horizontal Projection", Vector) = (1, 0, 0, 0)
        _ProjectV ("Vertical Projection", Vector) = (0, 1, 0, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MirrorTexture);
            SAMPLER(sampler_MirrorTexture);

            CBUFFER_START(UnityPerMaterial)
                float4 _ProjectU;
                float4 _ProjectV;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = float2(1.0 - dot(input.positionOS, _ProjectU), dot(input.positionOS, _ProjectV));
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half3 view = SAMPLE_TEXTURE2D(_MirrorTexture, sampler_MirrorTexture, saturate(input.uv)).rgb;
                return half4(view * half3(0.92, 0.95, 0.98), 1);
            }
            ENDHLSL
        }
    }
}
