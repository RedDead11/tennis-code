// Hard court: grain + broad wear, floodlight sheen, and ball marks where the ball bounced.
// Full URP lighting (main light + shadows, Forward+ additional lights = the floodlight pools, SSAO, fog).
// Marks come from CourtSurfaceFX: _BallMarks[i] = (x, z, travel angle, time of bounce in _TennisTime).
Shader "Tennis/Court"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.15, 0.52, 0.82, 1)
        _Smoothness ("Smoothness (sheen)", Range(0, 1)) = 0.5
        _Grain ("Grain", Range(0, 0.25)) = 0.05
        _GrainScale ("Grain Scale", Float) = 28
        _MarkColor ("Ball Mark Colour", Color) = (0.78, 0.84, 0.9, 1)
        _MarkStrength ("Ball Mark Strength", Range(0, 1)) = 0.45
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Smoothness;
                half _Grain;
                float _GrainScale;
                half4 _MarkColor;
                half _MarkStrength;
            CBUFFER_END

            #define MAX_MARKS 16
            float4 _BallMarks[MAX_MARKS];
            float _BallMarkLife;
            float _TennisTime;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                half fogFactor    : TEXCOORD2;
            };

            Varyings vert (Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs p = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = p.positionCS;
                OUT.positionWS = p.positionWS;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.fogFactor = ComputeFogFactor(p.positionCS.z);
                return OUT;
            }

            float Hash21 (float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise (float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i), b = Hash21(i + float2(1, 0)), c = Hash21(i + float2(0, 1)), d = Hash21(i + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            half4 frag (Varyings IN) : SV_Target
            {
                float2 xz = IN.positionWS.xz;

                // Grain: fine grit plus broad wear patches
                float grit = ValueNoise(xz * _GrainScale);
                float wear = ValueNoise(xz * 0.35);
                half3 albedo = _BaseColor.rgb * (1.0 + (grit - 0.5) * 2.0 * _Grain) * (1.0 + (wear - 0.5) * _Grain);
                // Shine stays almost uniform: per-pixel shine noise sparkled under the hot spot lights
                half smooth = _Smoothness * (0.95 + 0.1 * wear);

                // Ball marks: soft ellipses stretched along the ball's travel, fading with age
                half mark = 0;
                [unroll]
                for (int k = 0; k < MAX_MARKS; k++)
                {
                    float4 m = _BallMarks[k];
                    float age = _TennisTime - m.w;
                    if (m.w <= 0.0 || age < 0.0 || age > _BallMarkLife) continue;
                    float2 dir = float2(cos(m.z), sin(m.z));
                    float2 d = xz - m.xy;
                    float along = dot(d, dir) - 0.06;          // the skid runs a little past the impact
                    float across = dot(d, float2(-dir.y, dir.x));
                    float e = (along * along) / (0.22 * 0.22) + (across * across) / (0.075 * 0.075);
                    float shape = smoothstep(1.0, 0.25, e);
                    float fade = 1.0 - age / _BallMarkLife;
                    mark = max(mark, shape * fade * fade);
                }
                albedo = lerp(albedo, _MarkColor.rgb, mark * _MarkStrength);
                smooth *= 1.0 - mark * 0.5; // marks are dusty, not shiny

                SurfaceData sd = (SurfaceData)0;
                sd.albedo = albedo;
                sd.smoothness = smooth;
                sd.occlusion = 1;
                sd.alpha = 1;

                InputData inputData = (InputData)0;
                inputData.positionWS = IN.positionWS;
                inputData.normalWS = normalize(IN.normalWS);
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(IN.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                inputData.fogCoord = IN.fogFactor;
                inputData.bakedGI = SampleSH(inputData.normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                half4 col = UniversalFragmentPBR(inputData, sd);
                col.rgb = MixFog(col.rgb, inputData.fogCoord);
                return col;
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/DEPTHONLY"
        UsePass "Universal Render Pipeline/Lit/DEPTHNORMALS"
        UsePass "Universal Render Pipeline/Lit/SHADOWCASTER"
    }
}
