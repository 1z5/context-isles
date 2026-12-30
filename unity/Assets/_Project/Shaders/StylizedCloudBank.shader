Shader "ContextIsles/StylizedCloudBank"
{
    Properties
    {
        _TopColor ("Sunlit Cream Top", Color) = (1.0, 0.99, 0.95, 1.0)
        _MidColor ("Airy Midtone", Color) = (0.87, 0.94, 1.0, 1.0)
        _ShadowColor ("Cool Sky Underside", Color) = (0.58, 0.74, 0.93, 1.0)
        _RimColor ("Silver Lining Rim", Color) = (1.0, 0.98, 0.92, 1.0)
        _RimStrength ("Rim Strength", Range(0, 1.5)) = 0.42
        _Alpha ("Cloud Opacity", Range(0, 1)) = 0.84
        _SoftEdgePower ("Soft Edge Feather", Range(0.2, 3.0)) = 0.75
        _DriftSpeed ("Gentle Billow Speed", Float) = 0.38
        _DriftAmp ("Gentle Billow Amplitude", Range(0, 0.35)) = 0.08
    }

    SubShader
    {
        Tags { "Queue"="Transparent-20" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Back

        Pass
        {
            Name "StylizedCloudBankPass"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _TopColor;
                float4 _MidColor;
                float4 _ShadowColor;
                float4 _RimColor;
                float _RimStrength;
                float _Alpha;
                float _SoftEdgePower;
                float _DriftSpeed;
                float _DriftAmp;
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
                float localHeight : TEXCOORD3;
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
                float3 pos = IN.positionOS.xyz;
                float3 worldBase = TransformObjectToWorld(pos);
                // Gentle anime cloud-sea breathing without disrupting silhouette framing.
                float sway = sin(worldBase.x * 0.22 + worldBase.z * 0.17 + _Time.y * _DriftSpeed) * _DriftAmp;
                pos.y += sway * saturate(IN.normalOS.y * 0.5 + 0.5);

                VertexPositionInputs posInputs = GetVertexPositionInputs(pos);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);
                OUT.positionHCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = normInputs.normalWS;
                OUT.fogCoord = ComputeFogFactor(posInputs.positionCS.z);
                OUT.localHeight = saturate((IN.positionOS.y + 0.45) / 3.4);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 n = dot(IN.normalWS, IN.normalWS) > 0.0001
                    ? normalize(IN.normalWS)
                    : float3(0.0, 1.0, 0.0);
                float3 rawView = GetWorldSpaceViewDir(IN.positionWS);
                float3 viewDir = dot(rawView, rawView) > 0.0001
                    ? normalize(rawView)
                    : float3(0.0, 0.0, 1.0);

                Light mainLight = GetMainLight();
                float3 lightDir = dot(mainLight.direction, mainLight.direction) > 0.001
                    ? normalize(mainLight.direction)
                    : normalize(float3(0.35, 0.85, 0.40));
                float3 lightCol = max(mainLight.color, float3(0.92, 0.92, 0.90));

                // Painterly soft puff variation breaking up lobe seams into continuous cumulus banks.
                float2 wp = IN.positionWS.xz * 0.14 + float2(_Time.y * 0.018, 0.0);
                float wisp = Noise2D(wp) * 0.65 + Noise2D(wp * 2.3 + float2(7.1, 3.3)) * 0.35;

                float ndotl = dot(n, lightDir);
                float topSignal = saturate(ndotl * 0.46 + n.y * 0.48 + IN.localHeight * 0.24 + (wisp - 0.5) * 0.16);

                // Crisp-yet-soft 3-tone anime cumulus ramp: cool sky underside -> airy mid -> warm sunlit cream top.
                float midBand = smoothstep(0.24, 0.52, topSignal);
                float topBand = smoothstep(0.56, 0.82, topSignal);

                float3 col = lerp(_ShadowColor.rgb, _MidColor.rgb, midBand);
                col = lerp(col, _TopColor.rgb * lerp(float3(1.0, 1.0, 1.0), lightCol, 0.35), topBand);

                // Sunlit silver-lining Fresnel rim on upper/sunward edges.
                float ndotv = saturate(dot(n, viewDir));
                float fresnel = pow(1.0 - ndotv, 2.1);
                float sunGate = saturate(ndotl * 0.5 + 0.65) * saturate(n.y * 0.4 + 0.65);
                col += _RimColor.rgb * fresnel * _RimStrength * sunGate;

                col = MixFog(col, IN.fogCoord);

                // Soft dreamy pillow edge feathering so floating clouds separate depth gently.
                float edgeSoft = smoothstep(0.06, 0.62, pow(ndotv, _SoftEdgePower));
                float baseFade = smoothstep(0.02, 0.22, IN.localHeight + 0.08);
                float alpha = saturate(_Alpha * edgeSoft * baseFade * (0.86 + 0.14 * wisp));
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
