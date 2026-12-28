Shader "ContextIsles/AnimeSlashVfx"
{
    Properties
    {
        [HDR] _CoreColor ("Cutting Edge HDR", Color) = (2.80, 2.35, 1.15, 1.0)
        [HDR] _TrailColor ("Plasma Trail HDR", Color) = (2.10, 0.92, 0.16, 0.90)
        _SweepSpeed ("Sweep Speed", Float) = 5.5
        _AlphaScale ("Alpha Scale", Range(0, 2)) = 1.0
    }

    SubShader
    {
        Tags { "Queue"="Transparent+5" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha One
        ZWrite Off
        Cull Off

        Pass
        {
            Name "AnimeSlashPass"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _CoreColor;
                float4 _TrailColor;
                float _SweepSpeed;
                float _AlphaScale;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // Feather smoothly to zero at both crescent tips (uv.x=0 and uv.x=1).
                float tipFade = pow(saturate(sin(IN.uv.x * 3.14159265)), 0.85);
                // Crisp outer razor edge (uv.y -> 1) fading gently inward (uv.y -> 0).
                float outerEdge = smoothstep(0.62, 0.96, IN.uv.y) * (1.0 - smoothstep(0.95, 1.0, IN.uv.y) * 0.45);
                float bodyFade = smoothstep(0.0, 0.35, IN.uv.y);

                // Animated high-speed kinetic energy streaks sweeping along the blade arc.
                float streak = sin(IN.uv.x * 26.0 - _Time.y * _SweepSpeed + IN.uv.y * 8.0) * 0.5 + 0.5;
                float fineStreak = sin(IN.uv.y * 34.0 + IN.uv.x * 12.0 - _Time.y * (_SweepSpeed * 1.4)) * 0.5 + 0.5;
                float energy = 0.65 + 0.35 * streak * fineStreak;

                float3 col = lerp(_TrailColor.rgb, _CoreColor.rgb, saturate(outerEdge * 1.15 + streak * 0.25)) * energy;
                float alpha = saturate(tipFade * bodyFade * (0.55 + outerEdge * 0.65) * _AlphaScale);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
