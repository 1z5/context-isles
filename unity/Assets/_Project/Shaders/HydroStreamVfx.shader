Shader "ContextIsles/HydroStreamVfx"
{
    Properties
    {
        [HDR] _CoreColor ("Bright Liquid Core", Color) = (0.34, 0.88, 1.0, 0.96)
        [HDR] _EdgeColor ("Deep Sapphire Edge", Color) = (0.02, 0.28, 0.90, 0.94)
        [HDR] _FoamColor ("Flowing Foam Crest", Color) = (1.0, 1.0, 1.0, 1.0)
        _FlowSpeed ("Flow Speed", Float) = 8.5
        _NoiseScale ("Liquid Ripple Scale", Float) = 18.0
        _AlphaScale ("Alpha Scale", Range(0, 2)) = 1.15
    }

    SubShader
    {
        Tags { "Queue"="Transparent+2" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "HydroStreamPass"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _CoreColor;
                float4 _EdgeColor;
                float4 _FoamColor;
                float _FlowSpeed;
                float _NoiseScale;
                float _AlphaScale;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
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
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                OUT.color = IN.color;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float tFlow = _Time.y * _FlowSpeed;
                float waveShift = sin(IN.uv.x * 16.0 - tFlow * 1.35) * 0.26;
                float2 flowUv1 = float2(IN.uv.x * _NoiseScale - tFlow, IN.uv.y * 4.6 + waveShift);
                float2 flowUv2 = float2(IN.uv.x * (_NoiseScale * 1.95) - tFlow * 1.65, IN.uv.y * 7.8 - waveShift * 1.15);

                float n1 = Noise2D(flowUv1);
                float n2 = Noise2D(flowUv2);
                float liquid = saturate(n1 * 0.56 + n2 * 0.44);

                // Animated liquid surge & wavy boundary break-up so the jet never reads as a rigid tube/laser.
                float pinch = 0.76 + 0.24 * sin(IN.uv.x * 22.0 - tFlow * 1.5 + n1 * 3.2);
                float distCenter = abs(IN.uv.y - 0.5) * 2.0 / max(0.35, pinch);
                float edgeWobble = (n1 - 0.5) * 0.44 + (n2 - 0.5) * 0.24;
                float widthMask = 1.0 - smoothstep(0.30 + edgeWobble, 0.96 + edgeWobble * 0.4, distCenter);

                // Lacy dissolved tail + crisp feathered tip.
                float tailDissolve = smoothstep(0.02, 0.28, IN.uv.x + (n2 - 0.45) * 0.14);
                float headFade = 1.0 - smoothstep(0.92, 1.0, IN.uv.x) * 0.25;
                float centerCore = 1.0 - smoothstep(0.0, 0.68, distCenter);

                // High-contrast deep sapphire troughs vs bright aqua ridges vs crisp white flowing foam crests.
                float ridge = smoothstep(0.28, 0.78, liquid * 0.85 + centerCore * 0.30);
                float foamRibbon = smoothstep(0.64, 0.82, n1 * 0.55 + n2 * 0.45 + centerCore * 0.16);
                float foamBeads = smoothstep(0.76, 0.90, n1 * n2 * 1.75);

                float3 col = lerp(_EdgeColor.rgb, _CoreColor.rgb, ridge);
                col = lerp(col, _FoamColor.rgb, saturate(foamRibbon * 0.78 + foamBeads * 0.95));
                col *= IN.color.rgb;

                float alpha = saturate(
                    widthMask * tailDissolve * headFade
                    * (0.52 + ridge * 0.36 + foamRibbon * 0.32)
                    * IN.color.a * _AlphaScale);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
