Shader "ReReVolt/Vehicle Contact Shadow"
{
    Properties
    {
        _ContactOpacity("Opacity", Range(0, 1)) = 0.27
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-10" }
        Pass
        {
            Name "ContactShadow"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite Off
            Cull Back
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex ShadowVertex
            #pragma fragment ShadowFragment
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _ContactOpacity;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half2 footprint : TEXCOORD0;
                half fog : TEXCOORD1;
            };

            Varyings ShadowVertex(float3 positionOS : POSITION)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(positionOS);
                output.footprint = positionOS.xz;
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 ShadowFragment(Varyings input) : SV_Target
            {
                half shadow = 1.0h - smoothstep(0.16h, 1.0h, dot(input.footprint, input.footprint));
                #if defined(FOG_LINEAR) || defined(FOG_EXP) || defined(FOG_EXP2)
                    shadow *= ComputeFogIntensity(input.fog);
                #endif
                return half4(0.046h, 0.040h, 0.038h, shadow * _ContactOpacity);
            }
            ENDHLSL
        }
    }
}
