Shader "ContextIsles/AbyssalWhaleVfx"
{
    Properties
    {
        [HDR] _BodyColor ("Deep Sapphire Core", Color) = (0.10, 0.42, 1.05, 0.84)
        [HDR] _RimColor ("Bioluminescent Rim", Color) = (0.55, 1.85, 2.60, 1.0)
        [HDR] _VeinColor ("Constellation Vein Glow", Color) = (0.80, 2.15, 2.75, 1.0)
        _FlowSpeed ("Energy Flow Speed", Float) = 2.4
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "AbyssalWhalePass"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BodyColor;
                float4 _RimColor;
                float4 _VeinColor;
                float _FlowSpeed;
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
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.5);
                return frac(p.x * p.y);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                // Gentle graceful swimming undulation along spine UV.x while preserving silhouette.
                float3 pos = IN.positionOS.xyz;
                float swim = sin(IN.uv.x * 7.0 - _Time.y * 5.2) * 0.14 * saturate(IN.uv.x * 1.4);
                pos.y += swim;
                VertexPositionInputs posInputs = GetVertexPositionInputs(pos);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);
                OUT.positionHCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = normInputs.normalWS;
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 n = normalize(IN.normalWS);
                float3 v = normalize(GetWorldSpaceViewDir(IN.positionWS));
                float ndotv = saturate(abs(dot(n, v)));
                float fresnel = pow(1.0 - ndotv, 1.85);

                // Flowing bioluminescent energy veins sweeping from snout to tail fluke.
                float streamWave = sin((IN.uv.x * 16.0 - _Time.y * _FlowSpeed) + sin(IN.uv.y * 12.566) * 0.9) * 0.5 + 0.5;
                float veinBand = smoothstep(0.76, 0.96, streamWave);

                // Soft circular starlight constellation specks across the whale's celestial dorsal skin.
                float2 starUv = float2(IN.uv.x * 28.0, IN.uv.y * 14.0);
                float2 starCell = floor(starUv);
                float2 starLocal = frac(starUv) - 0.5;
                float starRand = Hash21(starCell);
                float2 jitter = (float2(Hash21(starCell + 13.7), Hash21(starCell + 41.3)) - 0.5) * 0.45;
                float starDist = length(starLocal - jitter);
                float starDot = smoothstep(0.24, 0.03, starDist);
                float starTwinkle = 0.55 + 0.45 * sin(_Time.y * 5.2 + starRand * 40.0);
                float starMask = step(0.76, starRand) * starDot * starTwinkle;

                float tailFade = 1.0 - smoothstep(0.84, 1.02, IN.uv.x) * 0.35;
                float3 col = _BodyColor.rgb * (0.65 + 0.45 * (1.0 - ndotv))
                    + _RimColor.rgb * (fresnel * 1.15)
                    + _VeinColor.rgb * (veinBand * 0.52 + starMask * 0.95);
                float alpha = saturate((_BodyColor.a * (0.58 + fresnel * 0.55 + veinBand * 0.22)) * tailFade);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
