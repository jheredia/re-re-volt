Shader "Patio/Sunwashed"
{
    Properties
    {
        [MainTexture] _BaseMap("Courtyard atlas", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (1,1,1,1)
        _Smoothness("Smoothness",Range(0,1)) = .18
        [HideInInspector] _Cull("Cull",Float) = 2
        [HideInInspector] _ZWrite("Depth",Float) = 1
        [HideInInspector] _BumpScale("Normal scale",Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex GardenVertex
            #pragma fragment GardenFragment
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"

            // The atlas reserves row 2 for foliage, swatch 13 for fabric and 15 for lamps.
            Varyings GardenVertex(Attributes input)
            {
                float2 tile=floor(input.texcoord*4);
                float3 p=TransformObjectToWorld(input.positionOS.xyz);
                float gust=sin(dot(p.xz,float2(.34,.23))+_Time.y*1.7)+.37*sin(p.y*2+_Time.y*3.1);
                if(tile.y==2)
                    input.positionOS.xz+=gust*float2(.085,.035)*saturate(p.y*.14);
                if(tile.y==3 && tile.x==1)
                    input.positionOS.y+=.065*gust;
                return LitPassVertex(input);
            }
            void GardenFragment(Varyings input, out half4 color:SV_Target0)
            {
                LitPassFragment(input,color);
                float2 tile=floor(input.uv*4);
                if(tile.y==3 && tile.x==3)
                    color.rgb+=half3(1,.58,.14)*(.91+.06*sin(_Time.y*2));
                if(tile.y==2)
                    color.rgb+=half3(.055,.061,.012)*saturate(-dot(input.normalWS,_MainLightPosition.xyz));
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
