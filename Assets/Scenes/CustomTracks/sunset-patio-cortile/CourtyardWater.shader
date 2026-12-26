Shader "Patio/Courtyard Water"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Varyings { float4 pos:SV_POSITION; float3 world:TEXCOORD0; float2 local:TEXCOORD1; float fog:TEXCOORD2; };
            Varyings vert(float4 pos:POSITION)
            {
                Varyings o;
                o.world=TransformObjectToWorld(pos.xyz);
                o.local=pos.xz;
                o.pos=TransformWorldToHClip(o.world);
                o.fog=ComputeFogFactor(o.pos.z);
                return o;
            }
            half4 frag(Varyings i):SV_Target
            {
                float t=_Time.y;
                float2 p=i.world.xz;
                float wave=sin(p.x*3+t+sin(p.y*3-t))+cos(p.y*5-t*1.7+sin(p.x*2+t));
                float rings=sin(length(i.local)*9-t*4+wave*.32);
                float grazing=pow(1-saturate(GetWorldSpaceNormalizeViewDir(i.world).y),4);
                half3 col=lerp(half3(.012,.14,.15),half3(.17,.52,.57),saturate(.22+wave*.1+grazing*.5));
                col+=half3(.78,.73,.47)*smoothstep(1.93,2.4,wave+.6*rings);
                return half4(MixFog(col,i.fog),1);
            }
            ENDHLSL
        }
    }
}
