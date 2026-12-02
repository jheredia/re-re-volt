Shader "ReReVolt/RioClaroSunset"
{
    Properties
    {
        _Panorama("Sunset Panorama", 2D) = "white" {}
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry-20" "RenderType"="Opaque" }

        Pass
        {
            Name "Course Background"
            Cull Off
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_Panorama);
            SAMPLER(sampler_Panorama);

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 clipXY : TEXCOORD0;
            };

            Varyings Vert(float3 positionOS : POSITION)
            {
                Varyings output;
                output.clipXY = positionOS.xy;
                // Leave depth for Unity's skybox behind this course-specific backdrop.
                const float farDepth = lerp(UNITY_NEAR_CLIP_VALUE, UNITY_RAW_FAR_CLIP_VALUE, 0.99998);
                output.positionCS = float4(positionOS.xy, farDepth, 1.0);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // Reconstruct from this camera's projection so split-screen views share a world horizon.
                float2 uv = input.clipXY * 0.5 + 0.5;
                #if UNITY_UV_STARTS_AT_TOP
                    uv.y = 1.0 - uv.y;
                #endif
                const float farDepth = lerp(UNITY_NEAR_CLIP_VALUE, UNITY_RAW_FAR_CLIP_VALUE, 0.99998);
                float3 positionWS = ComputeWorldSpacePosition(uv, farDepth, UNITY_MATRIX_I_VP);
                float3 direction = normalize(positionWS - _WorldSpaceCameraPos);
                float2 skyUV = float2(atan2(direction.z, direction.x) / TWO_PI + 0.5,
                    asin(clamp(direction.y, -1.0, 1.0)) / PI + 0.5);
                // The longitude wraps at the sunset. Keep the mip gradient continuous at that seam.
                float2 dx = ddx(skyUV);
                float2 dy = ddy(skyUV);
                dx.x -= round(dx.x);
                dy.x -= round(dy.x);
                return SAMPLE_TEXTURE2D_GRAD(_Panorama, sampler_Panorama, skyUV, dx, dy);
            }
            ENDHLSL
        }
    }
}
