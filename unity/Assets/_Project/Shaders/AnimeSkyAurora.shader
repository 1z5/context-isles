Shader "ContextIsles/AnimeSkyAurora"
{
    Properties
    {
        _ZenithColor ("Zenith Color", Color) = (0.16, 0.44, 0.88, 1)
        _HorizonColor ("Horizon Color", Color) = (0.68, 0.88, 1.0, 1)
        _GroundColor ("Cloud Sea Color", Color) = (0.48, 0.68, 0.90, 1)
        _SunColor ("Sun Color", Color) = (1.6, 1.45, 1.15, 1)
        _SunDirection ("Sun Direction", Vector) = (0.45, 0.58, -0.68, 0)
        _CloudColor ("Cloud Color", Color) = (1.0, 0.99, 0.98, 1)
        _CloudOpacity ("Cloud Opacity", Range(0, 1)) = 0.65
        _AuroraColorA ("Aurora Cyan", Color) = (0.15, 1.25, 1.15, 1)
        _AuroraColorB ("Aurora Violet", Color) = (0.72, 0.35, 1.35, 1)
        _AuroraIntensity ("Aurora Intensity", Range(0, 1.5)) = 0.12
        _StarIntensity ("Star Intensity", Range(0, 1.5)) = 0.0
    }

    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" "RenderPipeline"="UniversalPipeline" }
        Cull Off
        ZWrite Off

        Pass
        {
            Name "AnimeSkyPass"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _ZenithColor;
                float4 _HorizonColor;
                float4 _GroundColor;
                float4 _SunColor;
                float4 _SunDirection;
                float4 _CloudColor;
                float _CloudOpacity;
                float4 _AuroraColorA;
                float4 _AuroraColorB;
                float _AuroraIntensity;
                float _StarIntensity;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 dirWS : TEXCOORD0;
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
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

            float Fbm(float2 p)
            {
                float v = 0.0;
                float amp = 0.5;
                for (int i = 0; i < 4; i++)
                {
                    v += amp * Noise2D(p);
                    p = p * 2.04 + float2(13.7, 7.3);
                    amp *= 0.5;
                }
                return v;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.dirWS = IN.positionOS.xyz;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 dir = normalize(IN.dirWS);
                float y = dir.y;

                // 3-stop stylized anime sky gradient (vivid blue visible even at low third-person camera horizon angles).
                float upT = saturate(pow(saturate(y * 1.45), 0.58));
                float3 sky = lerp(_HorizonColor.rgb, _ZenithColor.rgb, upT);
                float downT = saturate(-y * 2.4);
                sky = lerp(sky, _GroundColor.rgb, downT);

                // Horizon luminous mist ribbon.
                float horizonGlow = exp(-abs(y) * 10.0) * 0.22;
                sky += _HorizonColor.rgb * horizonGlow;

                // Stylized sun disc + soft anime glow halo.
                float3 sunDir = normalize(_SunDirection.xyz);
                float sunDot = saturate(dot(dir, sunDir));
                float sunHalo = pow(sunDot, 12.0) * 0.35 + pow(sunDot, 96.0) * 0.55;
                float sunDisc = smoothstep(0.9975, 0.9990, sunDot);
                sky += _SunColor.rgb * (sunHalo + sunDisc * 1.4) * smoothstep(-0.08, 0.12, y);

                // Twinkling stars in Tide twilight (seamless continuous 3D dome coordinates — zero atan2 seam!).
                if (_StarIntensity > 0.01 && y > 0.02)
                {
                    float2 starUv = (dir.xz / (abs(y) + 0.32)) * 24.0;
                    float2 cell = floor(starUv);
                    float rnd = Hash21(cell);
                    float starMask = step(0.982, rnd);
                    float twinkle = 0.6 + 0.4 * sin(_Time.y * (2.5 + rnd * 5.0) + rnd * 30.0);
                    float d = length(frac(starUv) - 0.5);
                    float starDot = smoothstep(0.32, 0.04, d) * starMask * twinkle;
                    sky += float3(0.90, 0.95, 1.0) * starDot * _StarIntensity * smoothstep(0.02, 0.16, y);
                }

                // Soft stylized anime clouds along horizon & mid-sky (seamless dir.xz projection).
                if (y > 0.005 && _CloudOpacity > 0.01)
                {
                    float2 cloudUv = dir.xz * 3.2 + float2(_Time.y * 0.014, _Time.y * 0.008);
                    float n = Fbm(cloudUv);
                    float cloudMask = smoothstep(0.46, 0.68, n) * smoothstep(0.01, 0.10, y) * smoothstep(0.78, 0.28, y);
                    float cloudLit = smoothstep(0.46, 0.82, n);
                    float3 cloudCol = lerp(_HorizonColor.rgb * 0.90, _CloudColor.rgb, cloudLit);
                    sky = lerp(sky, cloudCol, cloudMask * _CloudOpacity);
                }

                // Shimmering Compute Tide Aurora curtains framed in third-person horizon sky (100% seamless 360 deg!).
                if (_AuroraIntensity > 0.01 && y > 0.01)
                {
                    float phaseA = dir.x * 3.2 + dir.z * 2.1;
                    float phaseB = dir.z * 2.8 - dir.x * 2.4;
                    float waveA = 0.15 + sin(phaseA + _Time.y * 0.35) * 0.06 + cos(phaseB - _Time.y * 0.22) * 0.03;
                    float waveB = 0.25 + cos(phaseB * 1.15 - _Time.y * 0.28) * 0.05;
                    float bandA = exp(-abs(y - waveA) * 14.0);
                    float bandB = exp(-abs(y - waveB) * 16.0);
                    float curtain = Fbm(dir.xz * 4.2 + float2(_Time.y * 0.10, -_Time.y * 0.14));
                    float auroraMask = saturate(bandA + bandB * 0.75) * smoothstep(0.28, 0.76, curtain) * smoothstep(0.01, 0.08, y);
                    float colorBlend = saturate(sin(phaseA * 0.85 + _Time.y * 0.25) * 0.5 + 0.5);
                    float3 auroraCol = lerp(_AuroraColorA.rgb, _AuroraColorB.rgb, colorBlend);
                    sky += auroraCol * auroraMask * _AuroraIntensity * 0.95;
                }

                return half4(sky, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
