// Stadium crowd: every spectator is one quad (one mesh for the whole crowd, one draw call).
// The figure (head, shoulders, arms up when cheering) is drawn procedurally from the quad's UVs.
// Per-spectator data in UV1: x = random seed, y = shirt index / 8, z = skin index / 4.
// Globals from StadiumCrowd: _CrowdCheer (0 = calm, 1+ = on their feet), _TennisTime.
Shader "Tennis/Crowd"
{
    Properties
    {
        _Brightness ("Brightness", Range(0, 3)) = 0.9
    }

    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "RenderPipeline" = "UniversalPipeline" "Queue" = "AlphaTest" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Brightness;
            CBUFFER_END

            float _CrowdCheer;
            float _TennisTime;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                float4 data       : TEXCOORD1;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float4 data       : TEXCOORD1;
                float3 normalWS   : TEXCOORD2;
                half fogFactor    : TEXCOORD3;
                half cheer        : TEXCOORD4;
            };

            Varyings vert (Attributes IN)
            {
                Varyings OUT;
                float seed = IN.data.x;
                float3 p = IN.positionOS.xyz;

                // Idle: a slow, slightly different sway for everyone
                float bob = sin(_TennisTime * (1.2 + seed * 0.9) + seed * 40.0) * 0.025;
                // Cheer: most of the crowd jumps, out of step with each other
                half cheer = saturate(_CrowdCheer * (0.55 + seed));
                float jump = cheer * max(0.0, sin(_TennisTime * (6.5 + seed * 3.0) + seed * 30.0)) * 0.3;
                p.y += bob + jump;

                VertexPositionInputs v = GetVertexPositionInputs(p);
                OUT.positionCS = v.positionCS;
                OUT.uv = IN.uv;
                OUT.data = IN.data;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.fogFactor = ComputeFogFactor(v.positionCS.z);
                OUT.cheer = cheer;
                return OUT;
            }

            static const half3 Shirts[8] =
            {
                half3(0.12, 0.34, 0.58),   // court blue
                half3(0.84, 0.94, 0.24),   // ball yellow
                half3(0.93, 0.95, 0.98),   // white
                half3(0.94, 0.24, 0.20),   // red
                half3(0.29, 0.41, 0.66),   // steel blue
                half3(1.00, 0.72, 0.30),   // orange
                half3(0.41, 0.94, 0.68),   // mint
                half3(0.10, 0.15, 0.26)    // navy
            };
            static const half3 Skins[4] =
            {
                half3(0.96, 0.80, 0.66), half3(0.82, 0.62, 0.45), half3(0.58, 0.40, 0.27), half3(0.36, 0.24, 0.16)
            };

            half4 frag (Varyings IN) : SV_Target
            {
                float2 uv = IN.uv;
                float seed = IN.data.x;
                half arms = saturate(IN.cheer * 1.6 - seed * 0.5);

                // Head on a neck (the gap is what stops the figure reading as a pill)
                float head = step(length((uv - float2(0.5, 0.84)) * float2(1.0, 1.05)), 0.115);
                float neck = step(abs(uv.x - 0.5), 0.045) * step(0.58, uv.y) * step(uv.y, 0.75);
                // Torso: broad shoulders tapering to the waist
                float2 t = uv - float2(0.5, 0.33);
                float half_w = 0.31 - max(0.0, t.y - 0.17) * 1.6 - max(0.0, -t.y) * 0.12;
                float torso = step(abs(t.x), half_w) * step(abs(t.y), 0.26);
                head = saturate(head + neck);
                // Arms up while cheering
                float2 al = uv - float2(0.22, 0.55);
                float2 ar = uv - float2(0.78, 0.55);
                float armLen = 0.34 * arms;
                float armL = step(abs(al.x + al.y * 0.3), 0.045) * step(0.0, al.y) * step(al.y, armLen);
                float armR = step(abs(ar.x - ar.y * 0.3), 0.045) * step(0.0, ar.y) * step(ar.y, armLen);

                float body = saturate(head + torso + armL + armR);
                clip(body - 0.5);

                uint si = (uint)(IN.data.y * 8.0) & 7u;
                uint ki = (uint)(IN.data.z * 4.0) & 3u;
                half3 skin = Skins[ki];
                half3 col = (head + armL + armR) > 0.5 ? skin : Shirts[si];
                col *= 0.8 + 0.35 * frac(seed * 17.3); // nobody is quite the same shade

                // Lighting: ambient from the night sky + a share of the floodlight key
                half3 n = normalize(IN.normalWS);
                Light ml = GetMainLight();
                half3 lit = col * (SampleSH(n) * 1.1 + ml.color * (saturate(dot(n, ml.direction)) * 0.5 + 0.25)) * _Brightness;

                lit = MixFog(lit, IN.fogFactor);
                return half4(lit, 1);
            }
            ENDHLSL
        }
    }
}
