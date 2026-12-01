// 步驟引導（StepGuide）用：單色、簡單明暗、可設定深度測試。
// 目標標記用 ZTest LEqual（會被前面的虛擬物件擋住，像真的浮在物件上方）；
// 視野邊緣的方向箭頭用 ZTest Always（永遠畫在最前面，不會被桌子、牆遮住）。
// URP 內建 Unlit 無法設定 ZTest，所以另寫。支援單通道立體（Quest multiview）與 GPU instancing。
Shader "Ace/Guide"
{
    Properties
    {
        _BaseColor("Color", Color) = (0.2, 0.9, 1, 0.95)
        _Shade("Shading", Range(0, 1)) = 0.35
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest("ZTest", Float) = 4
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+100" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Guide"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest [_ZTest]
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Shade;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 frag(Varyings input, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float3 n = normalize(input.normalWS) * IS_FRONT_VFACE(face, 1.0, -1.0);
                // 固定方向的柔和光：上方偏前最亮，立體箭頭看得出形狀
                half lit = saturate(dot(n, normalize(float3(0.3, 1.0, -0.4))));
                half k = lerp(1.0h, 0.55h + 0.45h * lit, _Shade);
                return half4(_BaseColor.rgb * k, _BaseColor.a);
            }
            ENDHLSL
        }
    }
}
