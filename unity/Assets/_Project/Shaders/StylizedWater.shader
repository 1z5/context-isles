Shader "ContextIsles/StylizedWater"
{
    Properties
    {
        _ShallowColor ("Shallow Color", Color) = (0.28, 0.78, 0.94, 0.80)
        _DeepColor ("Deep Color", Color) = (0.10, 0.36, 0.68, 0.92)
        _FoamColor ("Sparkle & Foam Color", Color) = (0.95, 0.99, 1.15, 1)
        _WaveScale ("Ripple Scale", Float) = 0.22
        _WaveSpeed ("Ripple Speed", Float) = 0.45
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off

        Pass
        {
            Name "StylizedWaterPass"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _ShallowColor;
                float4 _DeepColor;
                float4 _FoamColor;
                float _WaveScale;
                float _WaveSpeed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float fogCoord : TEXCOORD1;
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
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                posWS.y += sin(posWS.x * 0.35 + _Time.y * 1.1) * 0.06 + cos(posWS.z * 0.30 + _Time.y * 0.9) * 0.05;
                OUT.positionWS = posWS;
                OUT.positionHCS = TransformWorldToHClip(posWS);
                OUT.fogCoord = ComputeFogFactor(OUT.positionHCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float2 uvA = IN.positionWS.xz * _WaveScale + float2(_Time.y * _WaveSpeed * 0.30, _Time.y * _WaveSpeed * 0.18);
                float2 uvB = IN.positionWS.xz * (_WaveScale * 1.45) - float2(_Time.y * _WaveSpeed * 0.22, -_Time.y * _WaveSpeed * 0.25);
                float nA = Noise2D(uvA);
                float nB = Noise2D(uvB);
                float caustic = saturate(nA * 0.55 + nB * 0.55);

                float3 viewDir = normalize(GetWorldSpaceViewDir(IN.positionWS));
                float fresnel = pow(1.0 - saturate(viewDir.y), 2.2);
                float3 col = lerp(_DeepColor.rgb, _ShallowColor.rgb, saturate(caustic * 0.75 + fresnel * 0.45));

                float sparkle = smoothstep(0.76, 0.90, caustic);
                col = lerp(col, _FoamColor.rgb, sparkle * 0.72);

                col = MixFog(col, IN.fogCoord);
                float alpha = lerp(_ShallowColor.a, _DeepColor.a, 0.5);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
