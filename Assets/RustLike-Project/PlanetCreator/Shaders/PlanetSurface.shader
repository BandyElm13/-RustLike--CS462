// Same unlit path as RustLike/Unlit No Fog, plus the mesh vertex colors.
// A lit URP shader was not drawing this generated mesh, so the planet was invisible.
Shader "RustLike/Planet Surface"
{
    Properties
    {
        _Color ("Tint", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "Unlit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float4 color : COLOR;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.color = input.color;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                // A fixed sun, so the hills read without the URP lighting pass.
                half ndotl = saturate(dot(normalize(input.normalWS), half3(0.35h, 0.85h, 0.25h)));
                half3 albedo = input.color.rgb * _Color.rgb;
                return half4(albedo * (0.4h + 0.6h * ndotl), 1);
            }
            ENDHLSL
        }
    }
}
