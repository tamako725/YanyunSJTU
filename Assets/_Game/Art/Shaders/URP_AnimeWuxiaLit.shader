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
        _OutlineWidth ("Anime Outline Width", Range(0, 0.008)) = 0.0022
        _OutlineColor ("Anime Outline Color", Color) = (0.12, 0.09, 0.08, 1)
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        LOD 250
        Cull Off

        Pass
        {
            Name "AnimeOutline"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Front
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vertOutline
            #pragma fragment fragOutline
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
            };

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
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
                float _OutlineWidth;
                half4 _OutlineColor;
            CBUFFER_END

            Varyings vertOutline(Attributes IN)
            {
                Varyings OUT;
                float3 posOS = IN.positionOS.xyz + normalize(IN.normalOS) * _OutlineWidth;
                OUT.positionCS = TransformObjectToHClip(posOS);
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                return OUT;
            }

            half4 fragOutline(Varyings IN) : SV_Target
            {
                half4 texSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv);
                if (_Cutoff > 0.001) clip(texSample.a - _Cutoff);
                return half4(_OutlineColor.rgb * texSample.rgb * 0.65 + _OutlineColor.rgb * 0.35, 1.0);
            }
            ENDHLSL
        }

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
                float _OutlineWidth;
                half4 _OutlineColor;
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

                // 无外部法线贴图时直接使用光滑世界法线，杜绝面部/服饰切线噪点
                float3 baseN = normalize(IN.normalWS);
                float3 normalWS = baseN;
                if (_BumpScale > 0.01)
                {
                    half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, IN.uv), _BumpScale);
                    float3x3 tbn = float3x3(normalize(IN.tangentWS), normalize(IN.bitangentWS), baseN);
                    normalWS = normalize(mul(normalTS, tbn));
                }
                normalWS *= (facing >= 0 ? 1.0 : -1.0);

                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light mainLight = GetMainLight(shadowCoord);

                // 高精二次元三段清透 Cel 光照（面光柔润、阴影干净通透、不发灰不发脏）
                half rawNdotL = dot(normalWS, mainLight.direction) * 0.5 + 0.5;
                half shadowFactor = lerp(0.68, 1.0, mainLight.shadowAttenuation);
                half litBand = smoothstep(0.36, 0.56, rawNdotL * shadowFactor);
                half softWrap = smoothstep(0.18, 0.72, rawNdotL);
                half3 lightColor = lerp(_ShadowTint.rgb * 0.90, mainLight.color * 1.12, litBand * 0.78 + softWrap * 0.22);

                // 双层丝绸/发丝高光（主锐利高光 + 柔光天使环）
                float3 viewDir = normalize(GetWorldSpaceViewDir(IN.positionWS));
                float3 halfVec = normalize(mainLight.direction + viewDir);
                half ndoth = saturate(dot(normalWS, halfVec));
                half specSharp = pow(ndoth, 36.0 + _Smoothness * 64.0) * _Smoothness * 0.65 * litBand;
                half specSheen = pow(ndoth, 10.0) * _Smoothness * 0.16 * softWrap;

                // 细腻暖金 Fresnel 轮廓逆光
                half fresnel = pow(1.0 - saturate(dot(normalWS, viewDir)), _RimPower) * _RimStrength;
                half3 rim = _RimColor.rgb * fresnel * (0.35 + 0.65 * litBand);

                half3 ambient = SampleSH(normalWS) * 0.56;
                half3 finalCol = albedo * (lightColor + ambient) + mainLight.color * (specSharp + specSheen) + rim;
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
                float _OutlineWidth;
                half4 _OutlineColor;
            CBUFFER_END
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