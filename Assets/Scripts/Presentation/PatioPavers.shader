Shader "Patio/Hand laid terracotta"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Varyings { float4 position:SV_POSITION; float3 world:TEXCOORD0; float fog:TEXCOORD1; };
            Varyings Vert(float3 position:POSITION)
            {
                Varyings o;
                o.world = TransformObjectToWorld(position);
                o.position = TransformWorldToHClip(o.world);
                o.fog = ComputeFogFactor(o.position.z);
                return o;
            }

            float Grain(float2 p)
            {
                float3 h = frac(p.xyx * float3(.1031,.1030,.0973));
                h += dot(h,h.yzx + 33.33);
                return frac((h.x+h.y)*h.z);
            }

            half4 Frag(Varyings i):SV_Target
            {
                // World space keeps the staggered courses aligned across the drain cutouts.
                float2 uv = i.world.xz / float2(4.8,3.2);
                float2 aa = max(fwidth(uv), .0001);
                uv.x += .5 * frac(.5 * floor(uv.y)) * 2;
                float2 cell = floor(uv);
                float2 edge = .5 - abs(frac(uv)-.5);
                float2 mortar = smoothstep(.008-aa*.5,.008+aa*.5,edge);
                float fade = 1-saturate(max(aa.x,aa.y)*2);
                float2 bevel = smoothstep(.008,.025,edge);
                float fleck = Grain(floor(i.world.xz * 15))-.5;
                half3 clay = lerp(half3(.34,.127,.072),half3(.59,.257,.148),Grain(cell));
                clay *= 1 + fade*(fleck*.055 + .16*(1-bevel.x*bevel.y));
                clay = lerp(half3(.13,.067,.049),clay,lerp(.97,mortar.x*mortar.y,fade));
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.world));
                half3 light = SampleSH(half3(0,1,0)) + sun.color * saturate(sun.direction.y) * sun.shadowAttenuation;
                return half4(MixFog(clay * max(light,.28),i.fog),1);
            }
            ENDHLSL
        }
    }
}
