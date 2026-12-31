// Rim light for the players: an extra additive layer drawn over each character's own materials,
// so the characters' textures and shaders are untouched. Cool palette blue, strongest on the side
// facing away from the floodlight key (where a night-broadcast back light would catch them).
// Added by CharacterRim as an extra material slot on every character renderer.
Shader "Tennis/RimLight"
{
    Properties
    {
        [HDR] _RimColor ("Rim Colour", Color) = (0.45, 0.68, 1.4, 1)
        _Power ("Rim Tightness", Range(0.5, 8)) = 4.5
        _Intensity ("Intensity", Range(0, 4)) = 1.3
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }

        Pass
        {
            Name "Rim"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _RimColor;
                half _Power;
                half _Intensity;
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
                VertexPositionInputs p = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = p.positionCS;
                OUT.positionWS = p.positionWS;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.fogFactor = ComputeFogFactor(p.positionCS.z);
                return OUT;
            }

            half4 frag (Varyings IN) : SV_Target
            {
                float3 n = normalize(IN.normalWS);
                float3 v = GetWorldSpaceNormalizeViewDir(IN.positionWS);
                half fresnel = pow(1.0 - saturate(dot(n, v)), _Power);
                // Back light: weaker where the key already lights the surface
                half away = 1.0 - saturate(dot(n, GetMainLight().direction)) * 0.6;
                half3 col = _RimColor.rgb * fresnel * away * _Intensity;
                col = MixFogColor(col, half3(0, 0, 0), IN.fogFactor); // fades out into the fog like everything else
                return half4(col, 0);
            }
            ENDHLSL
        }
    }
}
