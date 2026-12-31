// Tennis ball: lit felt with a fuzzy rim, a faint self-glow so it reads at night, a bright flash on
// hard hits (picked up by bloom) and a stretch along its velocity at high speed.
// Per-ball values come from BallVisuals through a MaterialPropertyBlock:
//   _BallCenter (world), _BallVelocity (world, m/s), _Glow (0 = base glow only, 1+ = flash)
Shader "Tennis/Ball"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.85, 0.95, 0.2, 1)
        _Smoothness ("Smoothness", Range(0, 1)) = 0.15
        _FuzzColor ("Fuzz Colour", Color) = (1, 1, 0.85, 1)
        _Fuzz ("Fuzz", Range(0, 1)) = 0.55
        _BaseGlow ("Base Glow", Range(0, 1)) = 0.35
        [HDR] _GlowColor ("Hit Glow Colour", Color) = (1.1, 1.5, 0.25, 1)
        _StretchMax ("Max Stretch", Range(0, 2)) = 0.6
        _Glow ("Glow (script)", Float) = 0
        _BallCenter ("Center (script)", Vector) = (0, 0, 0, 0)
        _BallVelocity ("Velocity (script)", Vector) = (0, 0, 0, 0)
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
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Smoothness;
                half4 _FuzzColor;
                half _Fuzz;
                half _BaseGlow;
                half4 _GlowColor;
                half _StretchMax;
                half _Glow;
                float4 _BallCenter;
                float4 _BallVelocity;
            CBUFFER_END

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
                float3 wp = TransformObjectToWorld(IN.positionOS.xyz);

                // Stretch along the flight direction once the ball is really moving (volume roughly kept)
                float speed = length(_BallVelocity.xyz);
                if (speed > 1.0)
                {
                    float3 dir = _BallVelocity.xyz / speed;
                    float stretch = 1.0 + saturate((speed - 14.0) / 22.0) * _StretchMax;
                    float squash = rsqrt(stretch);
                    float3 d = wp - _BallCenter.xyz;
                    float along = dot(d, dir);
                    wp = _BallCenter.xyz + dir * along * stretch + (d - dir * along) * squash;
                }

                OUT.positionWS = wp;
                OUT.positionCS = TransformWorldToHClip(wp);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.fogFactor = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            half4 frag (Varyings IN) : SV_Target
            {
                float3 n = normalize(IN.normalWS);
                float3 v = GetWorldSpaceNormalizeViewDir(IN.positionWS);

                SurfaceData sd = (SurfaceData)0;
                sd.albedo = _BaseColor.rgb;
                sd.smoothness = _Smoothness;
                sd.occlusion = 1;
                sd.alpha = 1;
                // Self-glow: a little always (readable against the night court), a flash on hard hits
                sd.emission = _BaseColor.rgb * _BaseGlow + _GlowColor.rgb * _Glow;

                InputData inputData = (InputData)0;
                inputData.positionWS = IN.positionWS;
                inputData.normalWS = n;
                inputData.viewDirectionWS = v;
                inputData.shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                inputData.fogCoord = IN.fogFactor;
                inputData.bakedGI = SampleSH(n);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                half4 col = UniversalFragmentPBR(inputData, sd);

                // Felt: light catches the fuzz at grazing angles
                half rim = pow(1.0 - saturate(dot(n, v)), 2.2);
                col.rgb += _FuzzColor.rgb * rim * _Fuzz * (inputData.bakedGI + GetMainLight().color * 0.5);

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
