Shader "ContextIsles/HologramRunes"
{
    Properties
    {
        [HDR] _BaseColor ("Core Glow Color", Color) = (0.28, 1.35, 1.75, 0.78)
        [HDR] _RimColor ("Rim Glow Color", Color) = (0.65, 1.85, 2.20, 1)
        _ScanDensity ("Scanline Density", Float) = 6.5
        _ScrollSpeed ("Scroll Speed", Float) = 1.6
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off

        Pass
        {
            Name "HologramRunesPass"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float4 _RimColor;
                float _ScanDensity;
                float _ScrollSpeed;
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

                float scan = sin((IN.positionWS.y + IN.positionWS.z * 0.4) * _ScanDensity - _Time.y * _ScrollSpeed) * 0.5 + 0.5;
                float pulse = 0.85 + 0.15 * sin(_Time.y * 2.4 + IN.positionWS.x * 0.5);
                float fresnel = pow(1.0 - saturate(abs(dot(normalWS, viewDirWS))), 2.0);

                float3 col = _BaseColor.rgb * (0.72 + scan * 0.35) * pulse + _RimColor.rgb * fresnel * 0.75;
                col = MixFog(col, IN.fogCoord);
                float alpha = saturate(_BaseColor.a * (0.68 + scan * 0.25 + fresnel * 0.35));
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
