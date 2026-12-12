// Transparent shell. Waves move along the surface in the shader, so the collider stays still.
Shader "RustLike/Planet Water"
{
    Properties
    {
        _Color ("Color", Color) = (0.15, 0.4, 0.7, 0.8)
        _WaveHeight ("Wave Height", Float) = 0.4
        _WaveSpeed ("Wave Speed", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite On
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _WaveHeight;
                float _WaveSpeed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
            };

            Varyings vert(Attributes input)
            {
                float3 position = input.positionOS.xyz;
                float3 radial = position / max(length(position), 0.0001);
                float wave = sin(position.x * 0.15 + _Time.y * _WaveSpeed)
                    * sin(position.z * 0.15 + _Time.y * _WaveSpeed * 0.73);
                position += radial * wave * _WaveHeight;

                Varyings output;
                output.positionCS = TransformObjectToHClip(position);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                Light light = GetMainLight();
                half ndotl = saturate(dot(normalize(input.normalWS), light.direction));
                half3 rgb = _Color.rgb * (0.35h + 0.65h * ndotl);
                return half4(rgb, _Color.a);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
