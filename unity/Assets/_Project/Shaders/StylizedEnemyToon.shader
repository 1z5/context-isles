Shader "ContextIsles/StylizedEnemyToon"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.85, 0.35, 0.65, 1.0)
        _ShadowColor ("Deep Shadow Tint", Color) = (0.42, 0.44, 0.66, 1.0)
        _MidTint ("Mid Band Tint", Color) = (0.78, 0.80, 0.90, 1.0)
        _RimColor ("Rim Color", Color) = (0.90, 0.96, 1.0, 1.0)
        _RimStrength ("Rim Strength", Range(0, 1.5)) = 0.35
        _RimPower ("Rim Power", Range(1.0, 8.0)) = 3.0
        _ToonSpecColor ("Specular Color", Color) = (1.0, 0.98, 0.94, 1.0)
        _SpecStrength ("Specular Strength", Range(0, 1.5)) = 0.25
        _SpecThreshold ("Specular Threshold", Range(0.5, 0.99)) = 0.85
        _FlashColor ("Hit Flash Color", Color) = (1.0, 0.96, 0.88, 1.0)
        _FlashAmount ("Hit Flash Amount", Range(0, 1)) = 0.0
        _CrackColor ("Core Crack Glow Color", Color) = (1.0, 0.84, 0.36, 1.0)
        _CrackAmount ("Core Crack Glow Amount", Range(0, 1.5)) = 0.0
        _JellyRimBoost ("Translucent Jelly Rim", Range(0, 1)) = 0.0
        [HideInInspector] _SrcBlend ("Src Blend", Float) = 1.0
        [HideInInspector] _DstBlend ("Dst Blend", Float) = 0.0
        [HideInInspector] _ZWrite ("ZWrite", Float) = 1.0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float4 _ShadowColor;
                float4 _MidTint;
                float4 _RimColor;
                float _RimStrength;
                float _RimPower;
                float4 _ToonSpecColor;
                float _SpecStrength;
                float _SpecThreshold;
                float4 _FlashColor;
                float _FlashAmount;
                float4 _CrackColor;
                float _CrackAmount;
                float _JellyRimBoost;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float fogCoord : TEXCOORD2;
                float3 positionOS : TEXCOORD3;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);
                OUT.positionHCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = normInputs.normalWS;
                OUT.fogCoord = ComputeFogFactor(posInputs.positionCS.z);
                OUT.positionOS = IN.positionOS.xyz;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 normalWS = dot(IN.normalWS, IN.normalWS) > 0.0001
                    ? normalize(IN.normalWS)
                    : float3(0.0, 1.0, 0.0);
                float3 rawView = GetWorldSpaceViewDir(IN.positionWS);
                float3 viewDirWS = dot(rawView, rawView) > 0.0001
                    ? normalize(rawView)
                    : float3(0.0, 0.0, 1.0);

                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                float3 lightDir = dot(mainLight.direction, mainLight.direction) > 0.001
                    ? normalize(mainLight.direction)
                    : normalize(float3(0.35, 0.85, 0.40));
                float3 lightCol = max(mainLight.color, float3(0.85, 0.85, 0.85));

                // 3 crisp cel-shaded lighting bands: deep cool shadow, saturated midtone, bright sunlit cap.
                float ndotl = dot(normalWS, lightDir);
                float shadowAtten = lerp(0.55, 1.0, mainLight.shadowAttenuation);
                float lightSignal = ndotl * shadowAtten;

                float midBand = smoothstep(-0.10, -0.02, lightSignal);
                float highBand = smoothstep(0.30, 0.38, lightSignal);

                // Sky/ground hemisphere ambient fill so underside keeps rich stylized bounce instead of black.
                float hemi = normalWS.y * 0.5 + 0.5;
                float3 skyFill = SampleSH(normalWS);
                float3 groundBounce = lerp(float3(0.24, 0.28, 0.40), float3(0.54, 0.60, 0.72), hemi);
                float3 ambientFill = lerp(groundBounce, max(skyFill, groundBounce * 0.85), 0.55);

                float3 bandShadow = _BaseColor.rgb * _ShadowColor.rgb * (0.74 + ambientFill * 0.32);
                float3 bandMid = _BaseColor.rgb * _MidTint.rgb * (0.86 + lightCol * 0.18 + ambientFill * 0.18);
                float3 bandLit = _BaseColor.rgb * (lightCol * 1.16 + ambientFill * 0.20);

                float3 celColor = lerp(bandShadow, bandMid, midBand);
                celColor = lerp(celColor, bandLit, highBand);

                // Soft lit-side specular highlight dot (gives anime jelly pop & crystal facet glint).
                float3 halfVec = normalize(lightDir + viewDirWS);
                float ndoth = saturate(dot(normalWS, halfVec));
                float specDot = smoothstep(_SpecThreshold - 0.04, _SpecThreshold + 0.03, ndoth);
                float specMask = specDot * smoothstep(0.05, 0.26, ndotl) * shadowAtten;
                celColor += _ToonSpecColor.rgb * specMask * _SpecStrength;

                // Subtle Fresnel rim biased toward upper/lit hemisphere to separate silhouettes cleanly.
                float ndotv = saturate(dot(normalWS, viewDirWS));
                float fresnel = pow(1.0 - ndotv, _RimPower);
                float rimGate = lerp(0.45, 1.0, saturate(ndotl * 0.5 + 0.5)) * saturate(normalWS.y * 0.35 + 0.65);
                float3 rimTint = lerp(_RimColor.rgb, max(_BaseColor.rgb * 1.45, _RimColor.rgb), _JellyRimBoost);
                celColor += rimTint * fresnel * _RimStrength * rimGate;

                // Optional procedural core fracture veins (used on Boss core impact & break states).
                if (_CrackAmount > 0.001)
                {
                    float3 p = IN.positionOS * 3.8;
                    float w1 = abs(sin(p.x * 2.1 + p.y * 1.7 + sin(p.z * 2.6)));
                    float w2 = abs(sin(p.y * 2.4 - p.z * 2.0 + sin(p.x * 2.3)));
                    float w3 = abs(sin(p.z * 2.2 + p.x * 1.9 - sin(p.y * 2.5)));
                    float ridge = min(w1, min(w2, w3));
                    float crackLine = 1.0 - smoothstep(0.03, 0.14, ridge);
                    float corePulse = crackLine * 1.35 + fresnel * 0.45;
                    celColor += _CrackColor.rgb * corePulse * _CrackAmount;
                }

                // Volume-preserving hit flash: brightens cel bands without collapsing into a flat white cutout.
                if (_FlashAmount > 0.001)
                {
                    float flashVolume = lerp(0.56, 1.0, saturate(highBand * 0.60 + midBand * 0.35 + fresnel * 0.40));
                    float3 flashed = _FlashColor.rgb * flashVolume + celColor * 0.28;
                    celColor = lerp(celColor, flashed, saturate(_FlashAmount));
                }

                celColor = MixFog(celColor, IN.fogCoord);
                float alpha = saturate(_BaseColor.a + fresnel * 0.14 * _JellyRimBoost);
                return half4(celColor, alpha);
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
            Cull Back

            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;

            struct ShadowAttr
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct ShadowVary
            {
                float4 positionCS : SV_POSITION;
            };

            ShadowVary ShadowVert(ShadowAttr IN)
            {
                ShadowVary OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 normWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.positionCS = TransformWorldToHClip(ApplyShadowBias(posWS, normWS, _LightDirection));
                return OUT;
            }

            half4 ShadowFrag(ShadowVary IN) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct DepthAttr { float4 positionOS : POSITION; };
            struct DepthVary { float4 positionCS : SV_POSITION; };

            DepthVary DepthVert(DepthAttr IN)
            {
                DepthVary OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                return OUT;
            }

            half DepthFrag(DepthVary IN) : SV_Target { return IN.positionCS.z; }
            ENDHLSL
        }
    }
    Fallback Off
}
