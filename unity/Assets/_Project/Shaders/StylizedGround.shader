Shader "ContextIsles/StylizedGround"
{
    Properties
    {
        _TopColorA ("Top Color Light", Color) = (0.44, 0.78, 0.40, 1)
        _TopColorB ("Top Color Rich", Color) = (0.28, 0.62, 0.34, 1)
        _CliffColorA ("Cliff Rock Light", Color) = (0.50, 0.48, 0.46, 1)
        _CliffColorB ("Cliff Rock Dark", Color) = (0.32, 0.31, 0.34, 1)
        _ShadowTint ("Anime Shadow Tint", Color) = (0.56, 0.64, 0.82, 1)
        _RimColor ("Sky Rim Color", Color) = (0.75, 0.90, 1.0, 1)
        _RimStrength ("Rim Strength", Range(0, 1)) = 0.22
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
                    // Staggered running-bond courtyard flagstones with subtle stone grain & mossy mortar crevices.
                    float2 uv = wp * _TileScale;
                    float row = floor(uv.y);
                    uv.x += frac(row * 0.5);
                    float2 cell = floor(uv);
                    float2 f = frac(uv);
                    float2 edge = abs(f - 0.5);
                    float lineDist = max(edge.x, edge.y);
                    float bevel = smoothstep(0.42, 0.47, lineDist);
                    float mortar = smoothstep(0.468, 0.495, lineDist);

                    float stoneRnd = Hash21(cell);
                    float stoneTint = (stoneRnd - 0.5) * 0.15;
                    float warmShift = (Hash21(cell + float2(7.1, 3.9)) - 0.5) * 0.05;
                    float grain = (fine - 0.5) * 0.08;
                    topAlbedo = saturate(topAlbedo + float3(stoneTint + warmShift, stoneTint, stoneTint - warmShift * 0.7) + grain);
                    // Highlight slight bevel edge, darken mortar seams, and hint tiny moss flecks in aged crevices.
                    topAlbedo = lerp(topAlbedo, topAlbedo * 1.06, bevel * (1.0 - mortar) * 0.45 * _TileStrength);
                    float mossMask = smoothstep(0.58, 0.80, macro) * mortar;
                    float3 mortarCol = lerp(topAlbedo * 0.62, float3(0.28, 0.46, 0.30), mossMask * 0.55);
                    topAlbedo = lerp(topAlbedo, mortarCol, mortar * _TileStrength);
                }
                else
                {
                    // Painterly grass brush strokes + tiny sunlit clover/wildflower flecks (breaks up flat green planes).
                    float2 windUv = float2(wp.x * 1.65 + sin(wp.y * 0.55) * 0.6, wp.y * 0.48);
                    float blades = Noise2D(windUv * 2.4);
                    float warmSunPatch = smoothstep(0.55, 0.88, macro);
                    topAlbedo = lerp(topAlbedo, topAlbedo * float3(1.12, 1.07, 0.84), warmSunPatch * 0.45);
                    topAlbedo *= lerp(0.87, 1.09, smoothstep(0.28, 0.78, blades));

                    // Subtle scattered cream/golden meadow flower specks.
                    float2 flowerCell = floor(wp * 1.35);
                    float fRnd = Hash21(flowerCell);
                    if (fRnd > 0.89)
                    {
                        float2 fOff = float2(Hash21(flowerCell + 3.1), Hash21(flowerCell + 9.7)) * 0.55 + 0.22;
                        float d = length(frac(wp * 1.35) - fOff);
                        float dotMask = smoothstep(0.16, 0.05, d);
                        float3 speckCol = fRnd > 0.95 ? float3(1.0, 0.92, 0.58) : float3(0.98, 0.96, 0.92);
                        topAlbedo = lerp(topAlbedo, speckCol, dotMask * 0.72);
                    }
                }

                // Stratified anime cliff-rock with mossy overhang lip below plateau rims.
                float strata = Noise2D(float2((IN.positionWS.x + IN.positionWS.z) * 0.22, IN.positionWS.y * 1.35));
                float rockCrag = Noise2D(float2(IN.positionWS.x - IN.positionWS.z, IN.positionWS.y * 0.75) * 0.42);
                float3 cliffAlbedo = lerp(_CliffColorB.rgb, _CliffColorA.rgb, saturate(strata * 0.65 + rockCrag * 0.35));
                float isTop = smoothstep(_SlopeThreshold - 0.10, _SlopeThreshold + 0.08, normalWS.y);
                float lipBand = smoothstep(0.28, 0.62, normalWS.y) * (1.0 - isTop);
                cliffAlbedo = lerp(cliffAlbedo, topAlbedo * 0.78, lipBand * 0.45);
                float3 albedo = lerp(cliffAlbedo, topAlbedo, isTop);

                // Crisp two-tone anime lighting + URP real-time shadows + cool-blue Genshin shadow tint.
                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                float ndotl = dot(normalWS, mainLight.direction);
                float litRamp = smoothstep(-0.04, 0.16, ndotl) * mainLight.shadowAttenuation;

                float3 ambient = SampleSH(normalWS) * 0.52;
                float3 shadowCol = albedo * (_ShadowTint.rgb * 0.74 + ambient * 0.42);
                float3 litCol = albedo * (mainLight.color * 0.90 + ambient * 0.30);
                float3 color = lerp(shadowCol, litCol, litRamp);

                // Subtle sky Fresnel rim to separate floating-island silhouettes cleanly against horizon mist.
                float fresnel = pow(1.0 - saturate(dot(normalWS, viewDirWS)), 3.0);
                color += _RimColor.rgb * fresnel * _RimStrength * saturate(normalWS.y * 0.5 + 0.5);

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
