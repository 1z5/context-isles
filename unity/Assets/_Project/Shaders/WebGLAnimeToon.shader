Shader "ContextIsles/WebGLAnimeToon"
{
    Properties
    {
        _MainTex ("Main Texture", 2D) = "white" {}
        _Color ("Tint Color", Color) = (1, 1, 1, 1)
        _MainTexHSVG ("HSVG (HueShift, Sat, Val, Gamma)", Vector) = (0, 1, 1, 1)
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.45
        _UseCutout ("Use Cutout", Float) = 0
        _Cull ("Cull Mode", Float) = 2

        _UseShadow ("Use Shadow", Float) = 1
        _ShadowColor ("Shadow Color", Color) = (0.82, 0.78, 0.86, 1)
        _ShadowBorder ("Shadow Border", Range(0, 1)) = 0.48
        _ShadowBlur ("Shadow Blur", Range(0.001, 1)) = 0.16
        _ShadowReceive ("Shadow Receive", Range(0, 1)) = 0.65

        _UseRim ("Use Rim", Float) = 0
        _RimColor ("Rim Color", Color) = (0.85, 0.93, 1.0, 0.25)
        _RimBorder ("Rim Border", Range(0, 1)) = 0.48
        _RimBlur ("Rim Blur", Range(0.001, 1)) = 0.52
        _RimFresnelPower ("Rim Fresnel Power", Range(0.5, 10)) = 3.4

        _UseEmission ("Use Emission", Float) = 0
        _EmissionMap ("Emission Map", 2D) = "black" {}
        _EmissionColor ("Emission Color", Color) = (0, 0, 0, 1)

        _LightMinLimit ("Light Min Limit", Range(0, 1)) = 0.45
        _LightMaxLimit ("Light Max Limit", Range(0, 2)) = 1.08
        _AsUnlit ("As Unlit", Range(0, 1)) = 0.18

        _OutlineColor ("Outline Color", Color) = (0.2, 0.16, 0.24, 1)
        _OutlineWidth ("Outline Width", Range(0, 1)) = 0.0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        HLSLINCLUDE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_EmissionMap);
            SAMPLER(sampler_EmissionMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _Color;
                float4 _MainTexHSVG;
                float _Cutoff;
                float _UseCutout;
                float _Cull;
                float _UseShadow;
                float4 _ShadowColor;
                float _ShadowBorder;
                float _ShadowBlur;
                float _ShadowReceive;
                float _UseRim;
                float4 _RimColor;
                float _RimBorder;
                float _RimBlur;
                float _RimFresnelPower;
                float _UseEmission;
                float4 _EmissionMap_ST;
                float4 _EmissionColor;
                float _LightMinLimit;
                float _LightMaxLimit;
                float _AsUnlit;
                float4 _OutlineColor;
                float _OutlineWidth;
            CBUFFER_END

            float3 ApplyHsvg(float3 col, float4 hsvg)
            {
                float4 K = float4(0.0, -1.0 / 3.0, 2.0 / 3.0, -1.0);
                float4 p = lerp(float4(col.bg, K.wz), float4(col.gb, K.xy), step(col.b, col.g));
                float4 q = lerp(float4(p.xyw, col.r), float4(col.r, p.yzx), step(p.x, col.r));
                float d = q.x - min(q.w, q.y);
                float e = 1.0e-5;
                float3 hsv = float3(abs(q.z + (q.w - q.y) / (6.0 * d + e)), d / (q.x + e), q.x);

                hsv.x = frac(hsv.x + hsvg.x);
                hsv.y = saturate(hsv.y * hsvg.y);
                hsv.z = max(0.0, hsv.z * hsvg.z);

                float4 K2 = float4(1.0, 2.0 / 3.0, 1.0 / 3.0, 3.0);
                float3 p2 = abs(frac(hsv.xxx + K2.xyz) * 6.0 - K2.www);
                float3 rgb = hsv.z * lerp(K2.xxx, saturate(p2 - K2.xxx), hsv.y);
                return pow(max(rgb, 0.0), max(hsvg.w, 0.01));
            }
        ENDHLSL

        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float fogCoord : TEXCOORD3;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);
                OUT.positionHCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = normInputs.normalWS;
                OUT.uv = TRANSFORM_TEX(IN.uv, _MainTex);
                OUT.fogCoord = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target
            {
                float4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv) * _Color;
                if (_UseCutout > 0.5)
                {
                    clip(tex.a - _Cutoff);
                }

                float3 albedo = ApplyHsvg(max(tex.rgb, 0.0), _MainTexHSVG);

                float3 n = dot(IN.normalWS, IN.normalWS) > 0.0001 ? normalize(IN.normalWS) : float3(0, 1, 0);
                n = IS_FRONT_VFACE(facing, n, -n);
                float3 vRaw = GetWorldSpaceViewDir(IN.positionWS);
                float3 v = dot(vRaw, vRaw) > 0.0001 ? normalize(vRaw) : float3(0, 0, 1);

                Light mainLight = GetMainLight(TransformWorldToShadowCoord(IN.positionWS));
                float ndotl = saturate(dot(n, mainLight.direction) * 0.5 + 0.5);
                float shadowAtten = lerp(1.0, mainLight.shadowAttenuation, _ShadowReceive);
                float shadeFactor = ndotl * shadowAtten;

                float halfBlur = max(0.002, _ShadowBlur * 0.5);
                float litStep = _UseShadow > 0.5
                    ? smoothstep(_ShadowBorder - halfBlur, _ShadowBorder + halfBlur, shadeFactor)
                    : 1.0;

                float3 ambient = max(SampleSH(n), 0.0);
                float3 rawLight = max(mainLight.color * 0.92 + ambient * 0.55, _LightMinLimit.xxx);
                rawLight = min(rawLight, _LightMaxLimit.xxx);
                float3 lighting = lerp(rawLight, float3(1.0, 1.0, 1.0), _AsUnlit);

                float3 litColor = albedo * lighting;
                float3 shadowColor = albedo * _ShadowColor.rgb * lerp(lighting, float3(1.0, 1.0, 1.0), 0.25);
                float3 color = lerp(shadowColor, litColor, litStep);

                if (_UseRim > 0.5)
                {
                    float ndotv = saturate(dot(n, v));
                    float fresnel = pow(saturate(1.0 - ndotv), max(0.5, _RimFresnelPower));
                    float rimBlur = max(0.002, _RimBlur * 0.5);
                    float rimMask = smoothstep(_RimBorder - rimBlur, _RimBorder + rimBlur, fresnel);
                    color += _RimColor.rgb * (rimMask * _RimColor.a);
                }

                if (_UseEmission > 0.5)
                {
                    float2 emUv = IN.uv * _EmissionMap_ST.xy + _EmissionMap_ST.zw;
                    float3 em = SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, emUv).rgb * _EmissionColor.rgb;
                    color += em;
                }

                color = MixFog(color, IN.fogCoord);
                return half4(color, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Outline"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Front
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float fogCoord : TEXCOORD1;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.uv = TRANSFORM_TEX(IN.uv, _MainTex);
                if (_OutlineWidth <= 0.0005)
                {
                    OUT.positionHCS = float4(0.0, 0.0, 0.0, 0.0);
                    OUT.fogCoord = 0.0;
                    return OUT;
                }

                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);
                float3 normWS = dot(normInputs.normalWS, normInputs.normalWS) > 0.0001
                    ? normalize(normInputs.normalWS)
                    : float3(0, 1, 0);
                float widthMeters = clamp(_OutlineWidth * 0.045, 0.0, 0.0028);
                OUT.positionHCS = TransformWorldToHClip(posInputs.positionWS + normWS * widthMeters);
                OUT.fogCoord = ComputeFogFactor(OUT.positionHCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv);
                if (_UseCutout > 0.5)
                {
                    clip(tex.a - _Cutoff);
                }

                float3 lineCol = _OutlineColor.rgb * lerp(float3(1.0, 1.0, 1.0), tex.rgb, 0.35);
                lineCol = MixFog(lineCol, IN.fogCoord);
                return half4(lineCol, 1.0);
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
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 normWS = TransformObjectToWorldNormal(IN.normalOS);
                float4 posCS = TransformWorldToHClip(ApplyShadowBias(posWS, normWS, _LightDirection));
                #if UNITY_REVERSED_Z
                    posCS.z = min(posCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    posCS.z = max(posCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                OUT.positionHCS = posCS;
                OUT.uv = TRANSFORM_TEX(IN.uv, _MainTex);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                if (_UseCutout > 0.5)
                {
                    float a = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv).a * _Color.a;
                    clip(a - _Cutoff);
                }

                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask 0
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = TRANSFORM_TEX(IN.uv, _MainTex);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                if (_UseCutout > 0.5)
                {
                    float a = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv).a * _Color.a;
                    clip(a - _Cutoff);
                }

                return 0;
            }
            ENDHLSL
        }
    }

    Fallback "Universal Render Pipeline/Unlit"
}
