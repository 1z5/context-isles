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

                // World-space macro sun-dappled variation + micro detail.
                float macro = Noise2D(IN.positionWS.xz * _PatternScale);
                float micro = Noise2D(IN.positionWS.xz * (_PatternScale * 4.5));
                float topBlend = saturate(macro * 0.72 + micro * 0.28);
                float3 topAlbedo = lerp(_TopColorB.rgb, _TopColorA.rgb, topBlend);

                // Optional subtle architectural stone paver lines for Camp / Ruins / Summit.
                if (_TileStrength > 0.01)
                {
                    float2 g = abs(frac(IN.positionWS.xz * _TileScale) - 0.5);
                    float lineDist = max(g.x, g.y);
                    float seam = smoothstep(0.455, 0.495, lineDist);
                    float tileTone = Hash21(floor(IN.positionWS.xz * _TileScale)) * 0.10 - 0.05;
                    topAlbedo = saturate(topAlbedo + tileTone);
                    topAlbedo = lerp(topAlbedo, topAlbedo * 0.76, seam * _TileStrength);
                }

                // Automatic stylized cliff-rock blend on steep slopes & undersides.
                float cliffNoise = Noise2D(float2(IN.positionWS.x + IN.positionWS.z, IN.positionWS.y * 1.4) * 0.32);
                float3 cliffAlbedo = lerp(_CliffColorB.rgb, _CliffColorA.rgb, cliffNoise);
                float isTop = smoothstep(_SlopeThreshold - 0.10, _SlopeThreshold + 0.08, normalWS.y);
                float3 albedo = lerp(cliffAlbedo, topAlbedo, isTop);

                // Crisp two-tone anime lighting + URP real-time shadows.
                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                float ndotl = dot(normalWS, mainLight.direction);
                float litRamp = smoothstep(-0.06, 0.14, ndotl) * mainLight.shadowAttenuation;

                float3 ambient = SampleSH(normalWS) * 0.55;
                float3 shadowCol = albedo * (_ShadowTint.rgb * 0.78 + ambient * 0.45);
                float3 litCol = albedo * (mainLight.color * 0.92 + ambient * 0.35);
                float3 color = lerp(shadowCol, litCol, litRamp);

                // Subtle sky Fresnel rim to separate silhouettes cleanly.
                float fresnel = pow(1.0 - saturate(dot(normalWS, viewDirWS)), 3.2);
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
