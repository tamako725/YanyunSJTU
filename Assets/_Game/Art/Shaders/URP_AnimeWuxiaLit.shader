Shader "YanyunSJTU/URP_AnimeWuxiaLit"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        _BaseMap ("Base Map", 2D) = "white" {}
        _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Scale", Range(0, 2)) = 0.75
        _Cutoff ("Alpha Cutoff (0=Opaque, 0.4=Hair/Lashes)", Range(0, 0.9)) = 0.0
        _ShadowTint ("Anime Shadow Tint", Color) = (0.64, 0.66, 0.78, 1)
        _RimColor ("Fresnel Rim Color", Color) = (1.0, 0.92, 0.76, 1)
        _RimPower ("Rim Power", Range(1, 8)) = 3.2
        _RimStrength ("Rim Strength", Range(0, 1.5)) = 0.58
        _Smoothness ("Silk/Hair Specular", Range(0, 1)) = 0.42
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        LOD 250
        Cull Off

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float3 tangentWS  : TEXCOORD2;
                float3 bitangentWS: TEXCOORD3;
                float2 uv         : TEXCOORD4;
                float  fogFactor  : TEXCOORD5;
            };

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half _BumpScale;
                half _Cutoff;
                half4 _ShadowTint;
                half4 _RimColor;
                half _RimPower;
                half _RimStrength;
                half _Smoothness;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS, IN.tangentOS);
                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS   = NormalizeNormalPerVertex(normInputs.normalWS);
                OUT.tangentWS  = NormalizeNormalPerVertex(normInputs.tangentWS);
                OUT.bitangentWS= NormalizeNormalPerVertex(normInputs.bitangentWS);
                OUT.uv         = TRANSFORM_TEX(IN.uv, _BaseMap);
                OUT.fogFactor  = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN, half facing : VFACE) : SV_Target
            {
                half4 texSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv);
                if (_Cutoff > 0.001)
                {
                    clip(texSample.a - _Cutoff);
                }

                half3 albedo = texSample.rgb * _BaseColor.rgb;

                half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, IN.uv), _BumpScale);
                float3x3 tbn = float3x3(normalize(IN.tangentWS), normalize(IN.bitangentWS), normalize(IN.normalWS));
                float3 normalWS = normalize(mul(normalTS, tbn)) * (facing >= 0 ? 1.0 : -1.0);

                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light mainLight = GetMainLight(shadowCoord);

                // Genshin / Yanyun CG-grade 2-band cel shading with warm sunlight & cool lavender shadow
                half rawNdotL = dot(normalWS, mainLight.direction) * 0.5 + 0.5;
                half litBand = smoothstep(0.40, 0.58, rawNdotL * lerp(0.55, 1.0, mainLight.shadowAttenuation));
                half3 lightColor = lerp(_ShadowTint.rgb * 0.84, mainLight.color * 1.15, litBand);

                // Silk / hair specular highlight
                float3 viewDir = normalize(GetWorldSpaceViewDir(IN.positionWS));
                float3 halfVec = normalize(mainLight.direction + viewDir);
                half spec = pow(saturate(dot(normalWS, halfVec)), 22.0 + _Smoothness * 42.0) * _Smoothness * 0.52 * litBand;

                // Crisp CG golden Fresnel rim light
                half fresnel = pow(1.0 - saturate(dot(normalWS, viewDir)), _RimPower) * _RimStrength;
                half3 rim = _RimColor.rgb * fresnel * (0.35 + 0.65 * litBand);

                half3 ambient = SampleSH(normalWS) * 0.52;
                half3 finalCol = albedo * (lightColor + ambient) + mainLight.color * spec + rim;
                finalCol = MixFog(finalCol, IN.fogFactor);
                return half4(finalCol, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Off

            HLSLPROGRAM
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            float4 _BaseMap_ST;
            half _Cutoff;
            float3 _LightDirection;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings ShadowPassVertex(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 normWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.positionCS = TransformWorldToHClip(ApplyShadowBias(posWS, normWS, _LightDirection));
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                return OUT;
            }
            half4 ShadowPassFragment(Varyings IN) : SV_TARGET
            {
                if (_Cutoff > 0.001)
                {
                    clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv).a - _Cutoff);
                }
                return 0;
            }
            ENDHLSL
        }
    }
    Fallback "Universal Render Pipeline/Lit"
}