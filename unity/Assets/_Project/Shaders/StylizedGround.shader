Shader "ContextIsles/StylizedGround"
{
    Properties
    {
        _TopColorA ("Top Color Light", Color) = (0.50, 0.82, 0.38, 1)
        _TopColorB ("Top Color Rich", Color) = (0.28, 0.64, 0.33, 1)
        _CliffColorA ("Cliff Rock Light", Color) = (0.72, 0.69, 0.63, 1)
        _CliffColorB ("Cliff Rock Dark", Color) = (0.44, 0.48, 0.58, 1)
        _ShadowTint ("Anime Shadow Tint", Color) = (0.62, 0.72, 0.88, 1)
        _RimColor ("Sky Rim Color", Color) = (0.84, 0.94, 1.0, 1)
        _RimStrength ("Rim Strength", Range(0, 1)) = 0.24
        _PatternScale ("Macro Noise Scale", Float) = 0.16
        _TileStrength ("Stone Tile Grid Strength", Range(0, 1)) = 0.0
        _TileScale ("Stone Tile Scale", Float) = 0.45
        _SlopeThreshold ("Cliff Slope Threshold", Range(0.2, 0.95)) = 0.68
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _TopColorA;
                float4 _TopColorB;
                float4 _CliffColorA;
                float4 _CliffColorB;
                float4 _ShadowTint;
                float4 _RimColor;
                float _RimStrength;
                float _PatternScale;
                float _TileStrength;
                float _TileScale;
                float _SlopeThreshold;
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
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.5);
                return frac(p.x * p.y);
            }

            float Noise2D(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            float Fbm3(float2 p)
            {
                float v = 0.0;
                float a = 0.5;
                for (int i = 0; i < 3; i++)
                {
                    v += a * Noise2D(p);
                    p = p * 2.07 + float2(11.3, 5.7);
                    a *= 0.5;
                }
                return v;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);
                OUT.positionHCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = normInputs.normalWS;
                OUT.fogCoord = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 normalWS = normalize(IN.normalWS);
                float3 viewDirWS = normalize(GetWorldSpaceViewDir(IN.positionWS));

                // Multi-octave painted anime surface variation (sun-dappled fields & weathered courtyard stone).
                float2 wp = IN.positionWS.xz;
                float macro = Fbm3(wp * (_PatternScale * 0.75));
                float mid = Noise2D(wp * (_PatternScale * 2.8));
                float fine = Noise2D(wp * (_PatternScale * 9.5));
                float topBlend = saturate(macro * 0.58 + mid * 0.28 + fine * 0.14);
                // Slight stylized contrast curve so sunlit patches & richer emerald/stone pockets pop clearly.
                topBlend = smoothstep(0.18, 0.84, topBlend);
                float3 topAlbedo = lerp(_TopColorB.rgb, _TopColorA.rgb, topBlend);

                if (_TileStrength > 0.01)
                {
                    // Staggered sunlit courtyard & observatory flagstones with warm stone variation & mossy crevices.
                    float2 uv = wp * _TileScale;
                    float row = floor(uv.y);
                    uv.x += frac(row * 0.5);
                    float2 cell = floor(uv);
                    float2 f = frac(uv);
                    float2 edge = abs(f - 0.5);
                    float lineDist = max(edge.x, edge.y);
                    float bevel = smoothstep(0.41, 0.468, lineDist);
                    float mortar = smoothstep(0.468, 0.495, lineDist);

                    float stoneRnd = Hash21(cell);
                    float stoneTint = (stoneRnd - 0.5) * 0.14;
                    float warmShift = (Hash21(cell + float2(7.1, 3.9)) - 0.42) * 0.07;
                    float grain = (fine - 0.5) * 0.07;
                    topAlbedo = saturate(topAlbedo + float3(stoneTint + warmShift, stoneTint + warmShift * 0.35, stoneTint - warmShift * 0.6) + grain);
                    // Sunlit carved stone bevel & soft warm weathered seams with subtle moss pockets.
                    topAlbedo = lerp(topAlbedo, topAlbedo * float3(1.09, 1.07, 1.03), bevel * (1.0 - mortar) * 0.52 * _TileStrength);
                    float mossMask = smoothstep(0.56, 0.80, macro) * mortar;
                    float3 mortarCol = lerp(topAlbedo * 0.68, float3(0.32, 0.52, 0.34), mossMask * 0.55);
                    topAlbedo = lerp(topAlbedo, mortarCol, mortar * _TileStrength);
                }
                else
                {
                    // Painterly Mondstadt-style sunlit meadow brushstrokes + warm golden sunlight dapples.
                    float2 windUv = float2(wp.x * 1.55 + sin(wp.y * 0.52) * 0.65, wp.y * 0.46);
                    float blades = Noise2D(windUv * 2.5);
                    float warmSunPatch = smoothstep(0.48, 0.86, macro);
                    topAlbedo = lerp(topAlbedo, topAlbedo * float3(1.16, 1.11, 0.82), warmSunPatch * 0.52);
                    topAlbedo *= lerp(0.89, 1.11, smoothstep(0.25, 0.78, blades));

                    // Delicate clustered meadow clover/wildflower flecks (replaces oversized polka dots).
                    float2 flowerCell = floor(wp * 2.25);
                    float fRnd = Hash21(flowerCell);
                    float clusterGate = smoothstep(0.48, 0.76, macro);
                    if (fRnd > 0.90 && clusterGate > 0.25)
                    {
                        float2 fOff = float2(Hash21(flowerCell + 3.1), Hash21(flowerCell + 9.7)) * 0.56 + 0.22;
                        float d = length(frac(wp * 2.25) - fOff);
                        float dotMask = smoothstep(0.11, 0.035, d) * clusterGate;
                        float3 speckCol = fRnd > 0.96 ? float3(1.0, 0.92, 0.56) : float3(0.99, 0.97, 0.90);
                        topAlbedo = lerp(topAlbedo, speckCol, dotMask * 0.58);
                    }
                }

                // Stratified warm-ivory / cool blue-grey anime limestone cliffs (preserves saturated foliage tints cleanly).
                float strataWave = sin(IN.positionWS.y * 1.95 + macro * 3.4) * 0.5 + 0.5;
                float strataNoise = Noise2D(float2((IN.positionWS.x + IN.positionWS.z) * 0.24, IN.positionWS.y * 1.30));
                float rockCrag = Noise2D(float2(IN.positionWS.x - IN.positionWS.z, IN.positionWS.y * 0.72) * 0.44);
                float strataBand = smoothstep(0.24, 0.78, strataWave * 0.55 + strataNoise * 0.45);
                float cliffSat = max(_CliffColorA.r, max(_CliffColorA.g, _CliffColorA.b))
                    - min(_CliffColorA.r, min(_CliffColorA.g, _CliffColorA.b));
                float rockMask = 1.0 - smoothstep(0.16, 0.30, cliffSat);
                float3 warmIvoryCliff = lerp(
                    _CliffColorA.rgb,
                    max(_CliffColorA.rgb * float3(1.24, 1.20, 1.10), float3(0.64, 0.61, 0.55)),
                    0.44 * rockMask);
                float3 coolSlateCliff = lerp(_CliffColorB.rgb, _CliffColorB.rgb * float3(0.94, 1.00, 1.14), 0.45 * rockMask);
                float3 cliffAlbedo = lerp(coolSlateCliff, warmIvoryCliff, saturate(strataBand * 0.72 + rockCrag * 0.28));

                float isTop = smoothstep(_SlopeThreshold - 0.10, _SlopeThreshold + 0.08, normalWS.y);
                float lipBand = smoothstep(0.24, 0.64, normalWS.y) * (1.0 - isTop);
                cliffAlbedo = lerp(cliffAlbedo, topAlbedo * 0.84, lipBand * 0.52);
                float3 albedo = lerp(cliffAlbedo, topAlbedo, isTop);

                // Crisp two-tone anime lighting + URP real-time shadows + fresh periwinkle shadow tint.
                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                float ndotl = dot(normalWS, mainLight.direction);
                float litRamp = smoothstep(-0.04, 0.16, ndotl) * mainLight.shadowAttenuation;

                float3 ambient = SampleSH(normalWS) * 0.56;
                float3 shadowCol = albedo * (_ShadowTint.rgb * 0.78 + ambient * 0.44);
                float3 litCol = albedo * (mainLight.color * 0.94 + ambient * 0.32);
                float3 color = lerp(shadowCol, litCol, litRamp);

                // Luminous upward sky-sea bounce light on floating island undersides (eliminates murky dark bases!).
                float underBounce = saturate(-normalWS.y * 0.85 + 0.12) * (1.0 - isTop) * rockMask;
                color += albedo * float3(0.42, 0.62, 0.84) * (underBounce * 0.48);

                // Subtle sky Fresnel rim to separate floating-island silhouettes cleanly against horizon mist.
                float fresnel = pow(1.0 - saturate(dot(normalWS, viewDirWS)), 3.0);
                color += _RimColor.rgb * fresnel * _RimStrength * saturate(normalWS.y * 0.45 + 0.55);

                color = MixFog(color, IN.fogCoord);
                return half4(color, 1.0);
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
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;

            struct ShadowAttr { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct ShadowVary { float4 positionCS : SV_POSITION; };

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
