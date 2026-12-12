// Same unlit path as RustLike/Unlit No Fog, plus the mesh vertex colors.
// A lit URP shader was not drawing this generated mesh, so the planet stays unlit.
// Biome colors are baked into the vertices. This pass only lights them and adds grain.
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
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 color : COLOR;
            };

            float Grain(float3 cell)
            {
                return frac(sin(dot(cell, float3(127.1, 311.7, 74.7))) * 43758.5453);
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.color = input.color;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 n = abs(normalize(input.normalWS));
                n /= max(n.x + n.y + n.z, 0.0001);
                float3 p = input.positionWS * 1.7;
                float grain = Grain(floor(p.yzx)) * n.x + Grain(floor(p.zxy)) * n.y + Grain(floor(p.xyz)) * n.z;

                half ndotl = saturate(dot(normalize(input.normalWS), half3(0.35h, 0.85h, 0.25h)));
                half3 albedo = input.color.rgb * _Color.rgb;
                albedo *= (half)lerp(0.86, 1.08, grain);
                return half4(albedo * (0.4h + 0.6h * ndotl), 1);
            }
            ENDHLSL
        }
    }
}
