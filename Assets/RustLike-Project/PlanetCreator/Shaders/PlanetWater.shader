// Transparent shell. The vertex wave matches PlanetWaves.Sample so crates float on the visible surface.
// Depth foam needs the camera depth texture (on in the PC renderer). Without it, color, ripples, and highlights still draw.
Shader "RustLike/Planet Water"
{
    Properties
    {
        _Color ("Tint", Color) = (0.2, 0.55, 0.62, 0.8)
        _Shallow ("Shallow", Color) = (0.20, 0.55, 0.62, 0.78)
        _Deep ("Deep", Color) = (0.03, 0.16, 0.32, 0.92)
        _Foam ("Foam", Color) = (0.85, 0.92, 0.95, 1)
        _WaveHeight ("Wave Height", Float) = 0.4
        _WaveSpeed ("Wave Speed", Float) = 1
        _FoamWidth ("Foam Width", Float) = 2
        _SeaRadius ("Sea Radius", Float) = 100
        _PlanetCenter ("Planet Center", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "Unlit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _Shallow;
                half4 _Deep;
                half4 _Foam;
                float _WaveHeight;
                float _WaveSpeed;
                float _FoamWidth;
                float _SeaRadius;
                float4 _PlanetCenter;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 screenPos : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                float3 position = input.positionOS.xyz;
                float3 radial = position / max(length(position), 0.0001);
                float wave = sin(position.x * 0.15 + _Time.y * _WaveSpeed)
                    * sin(position.z * 0.15 + _Time.y * _WaveSpeed * 0.73);
                position += radial * wave * _WaveHeight;

                Varyings output;
                output.positionWS = TransformObjectToWorld(position);
                output.normalWS = TransformObjectToWorldNormal(radial);
                output.positionCS = TransformObjectToHClip(position);
                output.screenPos = ComputeScreenPos(output.positionCS);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 normal = normalize(input.normalWS);
                float3 viewDir = normalize(_WorldSpaceCameraPos - input.positionWS);
                float ripple = sin(input.positionWS.x * 0.35 + _Time.y * _WaveSpeed)
                    * sin(input.positionWS.z * 0.35 + _Time.y * _WaveSpeed * 0.73);
                normal = normalize(normal + float3(ripple, ripple * 0.35, -ripple) * 0.12);

                float2 uv = input.screenPos.xy / max(input.screenPos.w, 0.0001);
                float rawDepth = SampleSceneDepth(uv);
                float3 sceneWS = ComputeWorldSpacePosition(uv, rawDepth, UNITY_MATRIX_I_VP);
                float distToFloor = distance(sceneWS, input.positionWS);
                float eye = distance(_WorldSpaceCameraPos, input.positionWS);
                float depthOk = distToFloor > 0.05 && distToFloor < eye * 0.98 && distToFloor < max(_SeaRadius, 1.0);
                float foamWidth = max(_FoamWidth, 0.25);
                float shore = depthOk ? saturate(1.0 - distToFloor / foamWidth) : 0.0;
                float landRadius = distance(sceneWS, _PlanetCenter.xyz);
                float atSea = depthOk ? saturate(1.0 - abs(landRadius - _SeaRadius) / (foamWidth * 2.0)) : 0.0;
                float foam = saturate(shore * 0.65 + shore * atSea);

                float depthT = depthOk ? saturate(distToFloor / (foamWidth * 6.0)) : 0.65;
                half3 color = lerp(_Shallow.rgb, _Deep.rgb, (half)depthT) * _Color.rgb;
                color = lerp(color, _Foam.rgb, (half)foam);
                color += (half)(ripple * 0.04);

                float fresnel = pow(1.0 - saturate(dot(viewDir, normal)), 4.0);
                float3 lightDir = normalize(float3(0.35, 0.85, 0.25));
                float3 halfDir = normalize(lightDir + viewDir);
                float spec = pow(saturate(dot(normal, halfDir)), 48.0) * fresnel;
                color += (half)(fresnel * 0.28 + spec * 0.55);

                half alpha = lerp(_Shallow.a, _Deep.a, (half)depthT);
                alpha = saturate(alpha + (half)(foam * 0.25) + (half)(fresnel * 0.15));
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}
