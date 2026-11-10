// Spilled liquid: glossy transparent puddle that fades out where the WipeZone cells were wiped.
Shader "Ace/SpillLiquid"
{
    Properties
    {
        _BaseColor ("Color", Color) = (0.42, 0.03, 0.03, 0.9)
        _Smoothness ("Smoothness", Range(0, 1)) = 0.85
        _EdgeSoftness ("Edge Softness", Range(0.01, 0.5)) = 0.2
        _EdgeNoise ("Edge Noise", Range(0, 1)) = 0.35
        _NoiseScale ("Edge Noise Scale (per meter)", Float) = 40
        [HideInInspector] _SpillMask ("Spill Mask", 2D) = "white" {}
        [HideInInspector] _SpillZoneSize ("Spill Zone Size", Vector) = (1, 1, 0, 0)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float _Smoothness;
                float _EdgeSoftness;
                float _EdgeNoise;
                float _NoiseScale;
                float4 _SpillZoneSize;
                float4x4 _SpillWorldToZone;
            CBUFFER_END

            #include "Assets/Ace/shader/SpillCommon.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                // Noise breaks up the cell grid so the wiped edge looks organic
                float2 zonePos = SpillZonePosition(input.positionWS);
                float mask = SampleSpillMask(zonePos);
                mask += (SpillNoise(zonePos * _NoiseScale) - 0.5) * _EdgeNoise;
                float coverage = smoothstep(0.5 - _EdgeSoftness, 0.5 + _EdgeSoftness, mask);
                clip(coverage - 0.002);

                float3 normalWS = normalize(input.normalWS);
                float3 viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                Light light = GetMainLight();

                float ndotl = saturate(dot(normalWS, light.direction));
                float3 halfDir = normalize(light.direction + viewDirWS);
                float specPower = exp2(10.0 * _Smoothness + 1.0);
                float spec = pow(saturate(dot(normalWS, halfDir)), specPower) * _Smoothness;

                float3 color = _BaseColor.rgb * (ndotl * light.color + SampleSH(normalWS)) + spec * light.color;
                return half4(color, _BaseColor.a * coverage);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
