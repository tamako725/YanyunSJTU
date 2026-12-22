Shader "YanyunSJTU/URP_RealisticWater"
{
    Properties
    {
        _ShallowColor ("Shallow Jade Color", Color) = (0.14, 0.46, 0.48, 0.78)
        _DeepColor ("Deep Lake Color", Color) = (0.04, 0.16, 0.24, 0.94)
        _SkyReflectColor ("Sky Reflection Color", Color) = (0.92, 0.84, 0.68, 1.0)
        _SunGlintColor ("Sun Glint Color", Color) = (1.0, 0.92, 0.72, 1.0)
        _BumpMap ("Water Normal Map", 2D) = "bump" {}
        _BumpScale ("Wave Normal Strength", Range(0, 2)) = 0.85
        _WaveScale ("Wave Tiling (World Scale)", Float) = 0.08
        _WaveSpeed ("Wave Speed", Float) = 0.045
        _WaveHeight ("Vertex Wave Height", Range(0, 0.25)) = 0.045
        _FresnelPower ("Fresnel Power", Range(1, 8)) = 3.6
        _FoamColor ("Ripple Foam Color", Color) = (0.95, 0.96, 0.92, 1.0)
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" }
        LOD 300

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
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

            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor;
                half4 _DeepColor;
                half4 _SkyReflectColor;
                half4 _SunGlintColor;
                half4 _FoamColor;
                half _BumpScale;
                float _WaveScale;
                float _WaveSpeed;
                float _WaveHeight;
                half _FresnelPower;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                float t = _Time.y * 1.4;
                float wave = sin(posWS.x * 0.45 + t) * cos(posWS.z * 0.38 - t * 0.8) * _WaveHeight
                           + sin((posWS.x - posWS.z) * 0.85 + t * 1.6) * (_WaveHeight * 0.35);
                posWS.y += wave;

                OUT.positionWS = posWS;
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.normalWS   = float3(0, 1, 0);
                OUT.fogFactor  = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float2 wp = IN.positionWS.xz;
                float t = _Time.y * _WaveSpeed;

                // Dual scrolling normal maps + high-frequency micro-ripple layer
                float2 uv1 = wp * _WaveScale + float2(t * 1.0, t * 0.65);
                float2 uv2 = wp * (_WaveScale * 1.65) + float2(-t * 0.85, t * 1.15);
                float2 uv3 = wp * (_WaveScale * 3.4) + float2(t * 1.4, -t * 1.2);

                half3 n1 = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uv1), _BumpScale);
                half3 n2 = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uv2), _BumpScale * 0.8);
                half3 n3 = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uv3), _BumpScale * 0.45);

                float3 nWS = normalize(float3(
                    n1.x + n2.x + n3.x,
                    1.0,
                    n1.y + n2.y + n3.y
                ));

                float3 viewDir = normalize(GetWorldSpaceViewDir(IN.positionWS));
                Light mainLight = GetMainLight();
                float3 lightDir = normalize(mainLight.direction);

                // Fresnel: grazing angles reflect golden sky, looking down shows translucent jade depth
                half ndotv = saturate(dot(nWS, viewDir));
                half fresnel = pow(1.0 - ndotv, _FresnelPower);
                fresnel = saturate(fresnel * 0.92 + 0.08);

                // Subtle organic depth/color variation across lake
                float depthNoise = sin(wp.x * 0.07) * cos(wp.y * 0.07) * 0.5 + 0.5;
                half3 waterBody = lerp(_DeepColor.rgb, _ShallowColor.rgb, depthNoise * 0.55 + ndotv * 0.45);

                // Sky + warm golden-hour reflection gradient
                float3 reflDir = reflect(-viewDir, nWS);
                half horizonFactor = pow(1.0 - saturate(reflDir.y), 2.2);
                half3 skyRefl = lerp(SampleSH(reflDir) * 1.15, _SkyReflectColor.rgb * mainLight.color, horizonFactor);

                // Crisp golden sun specular glitter path (CG signature!)
                float3 halfVec = normalize(lightDir + viewDir);
                half ndoth = saturate(dot(nWS, halfVec));
                half sunSharp = pow(ndoth, 240.0) * 2.8;
                half sunBroad = pow(ndoth, 26.0) * 0.42;
                half3 specular = _SunGlintColor.rgb * mainLight.color * (sunSharp + sunBroad);

                // Subtle ripple crest foam
                half crest = saturate((n1.x * n2.y) * 3.5);
                half3 col = lerp(waterBody, skyRefl, fresnel) + specular + _FoamColor.rgb * crest * 0.14;

                half alpha = lerp(_ShallowColor.a, 0.97, fresnel);
                col = MixFog(col, IN.fogFactor);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
    Fallback "Universal Render Pipeline/Lit"
}