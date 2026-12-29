Shader "ContextIsles/StylizedSkillVfx"
{
    Properties
    {
        _BaseColor ("Tint Color", Color) = (0.20, 0.68, 1.0, 1.0)
        _Mode ("VFX Mode (0=Orb, 1=TimingRing, 2=Shockwave)", Float) = 0.0
        _Age ("Normalized Age", Range(0, 1)) = 0.0
        _AlphaScale ("Alpha Scale", Range(0, 2)) = 1.0
    }

    SubShader
    {
        Tags { "Queue"="Transparent+6" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Back

        Pass
        {
            Name "StylizedSkillVfxPass"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float _Mode;
                float _Age;
                float _AlphaScale;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 normalOS : TEXCOORD1;
                float3 positionOS : TEXCOORD2;
                float3 viewDirWS : TEXCOORD3;
                float2 uv : TEXCOORD4;
            };

            float2 Rotate2D(float2 p, float angleRad)
            {
                float s = sin(angleRad);
                float c = cos(angleRad);
                return float2(c * p.x - s * p.y, s * p.x + c * p.y);
            }

            void ComputeStylizedPalette(float3 baseCol, out float3 inkCol, out float3 edgeCol, out float3 highCol)
            {
                // Detect primary combat VFX families while preserving arbitrary tint hues cleanly.
                bool isWater = (baseCol.b > 0.65 && baseCol.r < 0.62);
                bool isGold = (baseCol.r > 0.72 && baseCol.g > 0.60 && baseCol.b < 0.55);
                bool isOrange = (baseCol.r > 0.72 && baseCol.g >= 0.28 && baseCol.g <= 0.60 && baseCol.b < 0.48);

                if (isWater)
                {
                    float overMatureBoost = smoothstep(0.30, 0.55, baseCol.r);
                    inkCol = lerp(float3(0.012, 0.075, 0.34), float3(0.08, 0.24, 0.52), overMatureBoost);
                    edgeCol = lerp(float3(0.04, 0.60, 1.36), float3(0.38, 0.88, 1.50), overMatureBoost);
                    highCol = lerp(float3(0.82, 1.50, 1.72), float3(1.20, 1.66, 1.80), overMatureBoost);
                }
                else if (isGold)
                {
                    inkCol = float3(0.76, 0.20, 0.015);
                    edgeCol = float3(1.80, 0.74, 0.04);
                    highCol = float3(1.92, 1.54, 0.74);
                }
                else if (isOrange)
                {
                    inkCol = float3(0.74, 0.14, 0.015);
                    edgeCol = float3(1.78, 0.36, 0.03);
                    highCol = float3(1.86, 1.38, 0.66);
                }
                else
                {
                    inkCol = baseCol * 0.26;
                    edgeCol = baseCol * 1.48;
                    highCol = lerp(baseCol * 1.52, float3(1.68, 1.70, 1.76), 0.52);
                }
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionHCS = posInputs.positionCS;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.normalOS = IN.normalOS;
                OUT.positionOS = IN.positionOS.xyz;
                OUT.viewDirWS = GetWorldSpaceViewDir(posInputs.positionWS);
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 n = dot(IN.normalWS, IN.normalWS) > 0.0001
                    ? normalize(IN.normalWS)
                    : float3(0.0, 1.0, 0.0);
                float3 viewDir = dot(IN.viewDirWS, IN.viewDirWS) > 0.0001
                    ? normalize(IN.viewDirWS)
                    : float3(0.0, 0.0, 1.0);

                float age = saturate(_Age);
                float3 inkCol;
                float3 edgeCol;
                float3 highCol;
                ComputeStylizedPalette(_BaseColor.rgb, inkCol, edgeCol, highCol);

                // Mode 0: Cel-shaded swirling water/gold ChargeOrb sphere with ribbons & anime specular dots.
                if (_Mode < 0.5)
                {
                    float ndotv = saturate(dot(n, viewDir));
                    float rim = pow(1.0 - ndotv, 1.15);

                    float2 tilted = Rotate2D(n.xy, -0.52);
                    float flowPhase = IN.positionOS.x * 3.1 + IN.positionOS.z * 4.0;
                    float wavePrimary = sin(flowPhase * 1.8 + _Time.y * 4.2);
                    float waveDetail = sin(flowPhase * 2.5 + _Time.y * 3.1);
                    float liquidBand = tilted.y + 0.20 * (1.0 - tilted.x * tilted.x) + 0.12 * wavePrimary + 0.10 * waveDetail;

                    float upperCel = smoothstep(-0.028, 0.014, liquidBand);
                    float crestRibbon = 1.0 - smoothstep(0.007, 0.048, abs(liquidBand - 0.034));
                    float swirlRibbon = (1.0 - smoothstep(0.014, 0.042, abs(liquidBand + 0.185))) * smoothstep(0.0, 0.52, n.x + 0.30);

                    float3 col = lerp(inkCol, edgeCol, 0.14 + 0.72 * saturate(-tilted.y + 0.34) + 0.20 * upperCel);
                    col = lerp(col, inkCol, upperCel * 0.48);
                    col += edgeCol * (rim * 1.55);
                    col += highCol * (crestRibbon * 0.85 + swirlRibbon * 0.72 + 0.78 * smoothstep(0.48, 0.74, rim));

                    // Dual crisp anime glass-water specular dots.
                    float specMain = smoothstep(0.946, 0.960, dot(n, normalize(float3(-0.45, 0.54, -0.71))));
                    float specSub = smoothstep(0.980, 0.988, dot(n, normalize(float3(0.60, -0.16, -0.79))));
                    col += float3(1.70, 1.80, 1.72) * (specMain + 0.85 * specSub);

                    float alpha = saturate((0.82 + 0.16 * rim) * _AlphaScale);
                    return half4(col, alpha);
                }

                // Modes 1 & 2 render exclusively on the top cap of a unit cylinder (hollow open center!).
                if (IN.normalOS.y < 0.7) discard;

                float2 disc = IN.positionOS.xz * 2.0;
                float r = length(disc);
                float ang = atan2(disc.x, disc.y + 0.00005);
                float t = _Time.y * 2.9;

                float outerCutoff = 1.0 - smoothstep(0.955, 1.0, r);
                float ringMask;
                float innerRipple;
                float signedDist;
                float crestWidth;

                if (_Mode < 1.5)
                {
                    // Mode 1: Hollow shrinking ChargeOrb timing ring (open translucent center).
                    float contour = 0.87 + 0.016 * sin(5.0 * ang + t) + 0.013 * sin(11.0 * ang - t * 0.74);
                    float thicknessMod = 0.60 + 0.30 * sin(3.0 * ang + t) + 0.13 * sin(6.0 * ang - t);
                    signedDist = contour - r;
                    crestWidth = 0.026 + 0.098 * thicknessMod;

                    ringMask = (1.0 - smoothstep(0.0, 0.017, abs(signedDist) - crestWidth))
                        * (0.58 + 0.42 * smoothstep(0.28, 0.42, thicknessMod));
                    innerRipple = (1.0 - smoothstep(0.013, 0.030, abs(r - 0.756 - 0.034 * sin(5.0 * ang - t))))
                        * smoothstep(0.10, 0.32, sin(3.0 * ang + t));
                }
                else
                {
                    // Mode 2: Hollow expanding handoff/detonation shockwave ripple with broken wisps & _Age fade.
                    float waveWarp = 0.048 * sin(8.0 * ang + 5.0 * age) + 0.032 * sin(17.0 * ang - 3.0 * age);
                    float thicknessMod = 0.60 + 0.30 * sin(3.0 * ang + t) + 0.13 * sin(6.0 * ang - t);
                    signedDist = 0.84 - r + waveWarp;
                    crestWidth = (0.015 + 0.132 * thicknessMod) * (1.0 - age * 0.68);

                    float gapMask = smoothstep(0.09, 0.33, 0.67 + 0.35 * sin(7.0 * ang + 4.0 * age) + 0.22 * sin(17.0 * ang - 5.0 * age));
                    ringMask = (1.0 - smoothstep(crestWidth, crestWidth + 0.019, abs(signedDist))) * gapMask;
                    innerRipple = (1.0 - smoothstep(0.009, 0.032, abs(signedDist - 0.16 - 0.10 * sin(4.0 * ang + age * 12.0))))
                        * smoothstep(0.30, 0.62, cos(5.0 * ang + age * 3.0));
                }

                float rimGlow = exp(-abs(signedDist) * 10.0) * 0.38;
                float3 ringColor = lerp(edgeCol, highCol, smoothstep(-0.01, max(0.02, crestWidth), -signedDist));
                float alphaBase = saturate(0.96 * ringMask + 0.78 * innerRipple + rimGlow + 0.07 * smoothstep(0.68, 0.90, r));
                float ageFade = _Mode >= 1.5 ? (1.0 - age * age) : 1.0;
                float finalAlpha = saturate(alphaBase * outerCutoff * ageFade * _AlphaScale);
                return half4(ringColor, finalAlpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
