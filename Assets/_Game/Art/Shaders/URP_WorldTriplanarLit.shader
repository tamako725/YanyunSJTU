Shader "YanyunSJTU/URP_WorldTriplanarLit"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        _BaseMap ("Base Map (2K PBR)", 2D) = "white" {}
        _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Strength", Range(0, 2)) = 1.0
        _WorldScale ("Tiles Per Meter (e.g. 0.25 = 4m/tile)", Float) = 0.25
        _Smoothness ("Smoothness", Range(0, 1)) = 0.3
        _MacroVar ("Macro Variation Strength", Range(0, 0.35)) = 0.12
        _WetSheen ("Wet Puddle Sheen (Ground)", Range(0, 1)) = 0.0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        LOD 250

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
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float  fogFactor  : TEXCOORD2;
            };

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _BumpScale;
                float _WorldScale;
                half _Smoothness;
                half _MacroVar;
                half _WetSheen;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);
                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS   = NormalizeNormalPerVertex(normInputs.normalWS);
                OUT.fogFactor  = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 nWS = normalize(IN.normalWS);
                float3 blend = pow(abs(nWS), 4.0);
                blend /= max(blend.x + blend.y + blend.z, 0.0001);

                float2 uvX = IN.positionWS.zy * _WorldScale;
                float2 uvY = IN.positionWS.xz * _WorldScale;
                float2 uvZ = IN.positionWS.xy * _WorldScale;

                // Crisp world-space triplanar albedo
                half3 colX = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvX).rgb;
                half3 colY = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvY).rgb;
                half3 colZ = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvZ).rgb;
                half3 albedo = (colX * blend.x + colY * blend.y + colZ * blend.z) * _BaseColor.rgb;

                // Subtle macro organic variation so large lawns/plazas never look tiled
                float macroWave = sin(IN.positionWS.x * 0.09) * cos(IN.positionWS.z * 0.09) * 0.5 +
                                  sin((IN.positionWS.x + IN.positionWS.z) * 0.04) * 0.5;
                albedo *= (1.0 + macroWave * _MacroVar);

                // Triplanar UDN-style normal blending
                half3 tX = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvX), _BumpScale);
                half3 tY = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvY), _BumpScale);
                half3 tZ = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvZ), _BumpScale);

                float3 nX = float3(0, tX.y, tX.x);
                float3 nY = float3(tY.x, 0, tY.y);
                float3 nZ = float3(tZ.x, tZ.y, 0);
                float3 perturbedN = normalize(nWS + nX * blend.x + nY * blend.y + nZ * blend.z);

                // Main directional light + soft shadows
                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light mainLight = GetMainLight(shadowCoord);

                half ndotl = saturate(dot(perturbedN, mainLight.direction));
                half shadowAtten = mainLight.shadowAttenuation;
                half3 diffuse = mainLight.color * (ndotl * shadowAtten);

                // Hemisphere ambient (Song-dynasty sky-warm bounce)
                half3 ambient = SampleSH(perturbedN);

                // Blinn-Phong specular highlight + damp cobblestone golden reflection sheen
                float3 viewDir = normalize(GetWorldSpaceViewDir(IN.positionWS));
                float3 halfVec = normalize(mainLight.direction + viewDir);
                float puddleMask = saturate(sin(IN.positionWS.x * 0.22) * cos(IN.positionWS.z * 0.24) * 1.4) * saturate(nWS.y);
                half effSmooth = saturate(_Smoothness + puddleMask * _WetSheen * 0.65);
                half specPow = exp2(2.0 + effSmooth * 7.5);
                half spec = pow(saturate(dot(perturbedN, halfVec)), specPow) * effSmooth * 0.65 * shadowAtten;
                half fresnel = pow(1.0 - saturate(dot(perturbedN, viewDir)), 4.0) * puddleMask * _WetSheen * 0.35;
                half3 wetRefl = half3(0.96, 0.88, 0.72) * fresnel;

                half3 finalCol = albedo * (ambient + diffuse) + mainLight.color * spec + wetRefl;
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

            HLSLPROGRAM
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings ShadowPassVertex(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 normWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.positionCS = TransformWorldToHClip(ApplyShadowBias(posWS, normWS, _LightDirection));
                return OUT;
            }
            half4 ShadowPassFragment(Varyings IN) : SV_TARGET { return 0; }
            ENDHLSL
        }
    }
    Fallback "Universal Render Pipeline/Lit"
}
