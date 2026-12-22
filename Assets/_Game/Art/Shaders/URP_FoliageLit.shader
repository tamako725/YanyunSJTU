Shader "YanyunSJTU/URP_FoliageLit"
{
    Properties
    {
        _BaseColor ("Tint Color", Color) = (1, 1, 1, 1)
        _BaseMap ("Leaf Albedo", 2D) = "white" {}
        _AlphaMap ("Leaf Alpha Mask", 2D) = "white" {}
        _BumpMap ("Leaf Normal", 2D) = "bump" {}
        _BumpScale ("Normal Strength", Range(0, 2)) = 0.85
        _Cutoff ("Alpha Cutoff", Range(0.05, 0.9)) = 0.38
        _SSSColor ("Backlight Glow Color", Color) = (0.95, 0.82, 0.36, 1)
        _SSSStrength ("Backlight Strength", Range(0, 1.5)) = 0.65
        _WindSpeed ("Wind Speed", Float) = 1.6
        _WindStrength ("Wind Sway Strength", Range(0, 0.35)) = 0.09
    }

    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "RenderPipeline"="UniversalPipeline" "Queue"="AlphaTest" }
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
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float2 uv         : TEXCOORD2;
                float  fogFactor  : TEXCOORD3;
            };

            TEXTURE2D(_BaseMap);  SAMPLER(sampler_BaseMap);
            TEXTURE2D(_AlphaMap); SAMPLER(sampler_AlphaMap);
            TEXTURE2D(_BumpMap);  SAMPLER(sampler_BumpMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _SSSColor;
                half _BumpScale;
                half _Cutoff;
                half _SSSStrength;
                float _WindSpeed;
                float _WindStrength;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                // Gentle wind sway proportional to height above ground (Y=2m)
                float heightFactor = saturate((posWS.y - 2.2) * 0.18);
                float phase = _Time.y * _WindSpeed + posWS.x * 0.45 + posWS.z * 0.35;
                posWS.x += sin(phase) * _WindStrength * heightFactor;
                posWS.z += cos(phase * 0.85) * (_WindStrength * 0.7) * heightFactor;

                OUT.positionWS = posWS;
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.normalWS   = TransformObjectToWorldNormal(IN.normalOS);
                OUT.uv         = TRANSFORM_TEX(IN.uv, _BaseMap);
                OUT.fogFactor  = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN, half facing : VFACE) : SV_Target
            {
                half4 baseSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv);
                half alphaMask = SAMPLE_TEXTURE2D(_AlphaMap, sampler_AlphaMap, IN.uv).r;
                half alpha = baseSample.a * alphaMask;
                clip(alpha - _Cutoff);

                half3 albedo = baseSample.rgb * _BaseColor.rgb;
                float3 nWS = normalize(IN.normalWS) * (facing >= 0 ? 1.0 : -1.0);

                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light mainLight = GetMainLight(shadowCoord);

                // Soft wrapped diffuse for lush painterly foliage
                half ndotl = saturate(dot(nWS, mainLight.direction) * 0.65 + 0.35);
                half shadowAtten = lerp(0.45, 1.0, mainLight.shadowAttenuation);
                half3 diffuse = mainLight.color * ndotl * shadowAtten;

                // Warm backlit Subsurface Scattering (golden sunlight glowing through leaves!)
                float3 viewDir = normalize(GetWorldSpaceViewDir(IN.positionWS));
                half backLight = pow(saturate(dot(viewDir, -mainLight.direction)), 3.0);
                half3 sss = _SSSColor.rgb * mainLight.color * (backLight * _SSSStrength + 0.12) * albedo;

                half3 ambient = SampleSH(nWS) * 0.85;
                half3 finalCol = albedo * (ambient + diffuse) + sss;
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

            TEXTURE2D(_BaseMap);  SAMPLER(sampler_BaseMap);
            TEXTURE2D(_AlphaMap); SAMPLER(sampler_AlphaMap);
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
                half alpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv).a
                           * SAMPLE_TEXTURE2D(_AlphaMap, sampler_AlphaMap, IN.uv).r;
                clip(alpha - _Cutoff);
                return 0;
            }
            ENDHLSL
        }
    }
    Fallback "Universal Render Pipeline/Lit"
}