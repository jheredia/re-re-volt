Shader "ReReVolt/InkOutline"
{
    Properties
    {
        _OutlineColor("Outline Color", Color) = (0.035,0.025,0.02,1)
        _OutlineWidth("World-space Width", Range(0.001,0.15)) = 0.035
        _OutlineMaxPixels("Maximum Width Per View", Range(1,8)) = 3.5
        [HideInInspector] _BakedOutlineNormals("Use Baked Outline Normals", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "UniversalMaterialType" = "Unlit"
            "Queue" = "Geometry+1"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "InkOutline"
            Tags { "LightMode" = "UniversalForward" }
            Cull Front
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex OutlineVertex
            #pragma fragment OutlineFragment
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _OutlineColor;
                float _OutlineWidth;
                float _OutlineMaxPixels;
                float _BakedOutlineNormals;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 contourOS : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half fogFactor : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings OutlineVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float baked = _BakedOutlineNormals * step(0.001, dot(input.contourOS.xyz, input.contourOS.xyz));
                float3 extrusionOS = lerp(input.normalOS, input.contourOS.xyz, baked);
                float3 normalWS = SafeNormalize(TransformObjectToWorldNormal(extrusionOS));
                float4 baseCS = TransformWorldToHClip(positionWS);
                float4 deltaCS = mul(GetWorldToHClipMatrix(), float4(normalWS * _OutlineWidth, 0.0));
                float expandedW = baseCS.w + deltaCS.w;
                float widthScale = 1.0;
                if (baseCS.w > 0.001 && expandedW > 0.001)
                {
                    float2 deltaNDC = (deltaCS.xy * baseCS.w - baseCS.xy * deltaCS.w) / (baseCS.w * expandedW);
                    float pixels = length(deltaNDC * (0.5 * _ScreenParams.xy));
                    widthScale = min(1.0, _OutlineMaxPixels / max(0.001, pixels));
                }
                output.positionCS = baseCS + widthScale * deltaCS;
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 OutlineFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                return half4(MixFog(_OutlineColor.rgb, input.fogFactor), _OutlineColor.a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
