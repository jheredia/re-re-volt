Shader "ReReVolt/InkLit"
{
    Properties
    {
        [MainTexture] _BaseMap("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor("Color", Color) = (1,1,1,1)
        [HDR] _EmissionColor("Emission", Color) = (0,0,0,0)
        _EmissionMap("Emission Map", 2D) = "white" {}
        _Metallic("Metallic", Range(0,1)) = 0
        _Smoothness("Smoothness", Range(0,1)) = 0.25
        _BandCount("Light Bands", Range(2,4)) = 3
        _InkContrast("Ink Contrast", Range(0,2)) = 0.82
        _AmbientFloor("Ambient Floor", Range(0,1)) = 0.28
        [NoScaleOffset] _ClubPaintAtlas("Club Paint Atlas", 2D) = "black" {}
        [HideInInspector] _ClubPaint("Club Paint Profile", Vector) = (0,0,0,0)
        [HideInInspector] _ClubPanel("Club Paint Panel", Vector) = (0,0,1,1)
        [HideInInspector] _ClubAccent("Club Paint Accent", Color) = (1,1,1,1)
        [HideInInspector] _ClubDust("Club Dust", Color) = (0,0,0,0)
        [HideInInspector] _ClubScuffs("Club Scuffs", Vector) = (0,0,0,0)
        [HideInInspector] _MenuStudioLight("Menu Studio Light", Float) = 0
        [HideInInspector] _SrcBlend("Source Blend", Float) = 1
        [HideInInspector] _DstBlend("Destination Blend", Float) = 0
        [HideInInspector] _ZWrite("Depth Write", Float) = 1
        [HideInInspector] _Cull("Cull", Float) = 2
        [HideInInspector] _AlphaClip("Use Cutout Alpha", Float) = 0
        [HideInInspector] _Cutoff("Cutout Threshold", Range(0,1)) = 0.5
        [HideInInspector] _InkTransparent("Use Ink Glazing", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "UniversalMaterialType" = "Lit"
            "IgnoreProjector" = "True"
        }
        LOD 200

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);
        TEXTURE2D(_EmissionMap);
        SAMPLER(sampler_EmissionMap);

        float _VenueInkHasFill;
        float4 _VenueInkFillPositions[5];
        half4 _VenueInkFillColors[5];
        half4 _VenueInkSkyTone;
        half4 _VenueInkGroundTone;
        half4 _VenueInkReflectionTone;
        half _VenueInkReflectionStyle;

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _EmissionColor;
            half _Metallic;
            half _Smoothness;
            half _BandCount;
            half _InkContrast;
            half _AmbientFloor;
            half _MenuStudioLight;
            half _AlphaClip;
            half _Cutoff;
            half _InkTransparent;
        CBUFFER_END

        void InkClipAlpha(half alpha)
        {
            if (_AlphaClip > 0.5h) clip(alpha - _Cutoff);
        }

        void InkClipDepth(float2 uv)
        {
            if (_AlphaClip > 0.5h)
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).a * _BaseColor.a - _Cutoff);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]
            ZWrite [_ZWrite]
            Blend [_SrcBlend] [_DstBlend]

            HLSLPROGRAM
            #pragma target 2.5
            #pragma vertex InkVertex
            #pragma fragment InkFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma shader_feature_local _CLUB_PAINT

            #if defined(_CLUB_PAINT)
            TEXTURE2D(_ClubPaintAtlas);
            SAMPLER(sampler_ClubPaintAtlas);

            UNITY_INSTANCING_BUFFER_START(ClubPaint)
                UNITY_DEFINE_INSTANCED_PROP(float4, _ClubPaint)
                UNITY_DEFINE_INSTANCED_PROP(float4, _ClubPanel)
                UNITY_DEFINE_INSTANCED_PROP(half4, _ClubAccent)
                UNITY_DEFINE_INSTANCED_PROP(half4, _ClubDust)
                UNITY_DEFINE_INSTANCED_PROP(half4, _ClubScuffs)
            UNITY_INSTANCING_BUFFER_END(ClubPaint)

            float4 ClubPanelCoordinates(float3 position, float3 normal)
            {
                float projection = UNITY_ACCESS_INSTANCED_PROP(ClubPaint, _ClubPaint).y;
                float4 panel = UNITY_ACCESS_INSTANCED_PROP(ClubPaint, _ClubPanel);
                float2 uv = position.xz - panel.xy;
                half outward = normal.y;
                if (projection == 1.0)
                {
                    float orientation = position.x < 0.0 ? -1.0 : 1.0;
                    uv = float2((position.z - panel.x) * orientation, position.y - panel.y);
                    outward = abs(normal.x);
                }
                else if (projection == 2.0)
                {
                    uv = position.xy - panel.xy;
                    outward = -normal.z;
                }

                half4 scuffs = UNITY_ACCESS_INSTANCED_PROP(ClubPaint, _ClubScuffs);
                half sideDamage = lerp(scuffs.x, scuffs.y, saturate(0.5h + position.x * 1.35h));
                half endDamage = lerp(scuffs.w, scuffs.z, saturate(0.5h + position.z * 0.9h));
                half damage = max(sideDamage * saturate(abs(position.x) * 2.0h),
                    endDamage * saturate(abs(position.z) * 1.4h));
                return float4(uv * panel.zw + 0.5, outward, damage);
            }

            half3 ApplyClubPaint(half3 paint, float4 coordinates)
            {
                float2 profile = UNITY_ACCESS_INSTANCED_PROP(ClubPaint, _ClubPaint).xy;
                float2 tileUV = clamp(coordinates.xy, 0.016, 0.984);
                float2 atlasUV = (tileUV + float2(profile.y, 3.0 - profile.x)) * 0.25;
                half4 stamp = SAMPLE_TEXTURE2D(_ClubPaintAtlas, sampler_ClubPaintAtlas, atlasUV);
                half3 ink = half3(0.040h, 0.051h, 0.066h);
                half3 cream = half3(0.91h, 0.84h, 0.68h);
                half3 accent = UNITY_ACCESS_INSTANCED_PROP(ClubPaint, _ClubAccent).rgb;
                half face = smoothstep(0.35h, 0.82h, coordinates.z);
                half coverage = saturate(stamp.r + stamp.g + stamp.b) * face;
                paint = paint * (1.0h - coverage) + (stamp.r * ink + stamp.g * cream + stamp.b * accent) * face;

                half4 dust = UNITY_ACCESS_INSTANCED_PROP(ClubPaint, _ClubDust);
                half dustMask = saturate(stamp.a * 2.0h) * (profile.y == 0.0 ? 0.26h : 0.53h);
                paint = lerp(paint, dust.rgb, dust.a * dustMask * (1.0h - coverage * 0.45h));
                half scuff = smoothstep(0.55h, 0.91h, stamp.a) * coordinates.w;
                half3 exposed = lerp(ink * 0.65h, cream * 0.62h, smoothstep(0.83h, 0.95h, stamp.a));
                return lerp(paint, exposed, scuff * 0.78h);
            }
            #endif

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half fogFactor : TEXCOORD3;
                half3 fixtureFill : TEXCOORD4;
                #if defined(_CLUB_PAINT)
                float4 clubPanel : TEXCOORD5;
                #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings InkVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normalInputs = GetVertexNormalInputs(input.normalOS);
                output.positionCS = positionInputs.positionCS;
                output.positionWS = positionInputs.positionWS;
                output.normalWS = NormalizeNormalPerVertex(normalInputs.normalWS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                #if defined(_CLUB_PAINT)
                output.clubPanel = ClubPanelCoordinates(input.positionOS.xyz, input.normalOS);
                #endif
                output.fogFactor = ComputeFogFactor(positionInputs.positionCS.z);
                // The stylized fixture tint is diffuse and evaluated once per vertex.
                if (_VenueInkHasFill > 0.5)
                {
                    [unroll] for (int i = 0; i < 5; i++)
                    {
                        float4 fixture = _VenueInkFillPositions[i];
                        float3 delta = fixture.xyz - output.positionWS;
                        half weight = saturate(1.0 - dot(delta, delta) * fixture.w);
                        output.fixtureFill += _VenueInkFillColors[i].rgb * (weight * weight);
                    }
                    output.fixtureFill = min(output.fixtureFill, half3(.32h, .32h, .32h));
                }
                return output;
            }

            half VenueSheen(half3 normalWS, half3 view, half smoothness)
            {
                half glossy = smoothstep(0.50h, 0.87h, smoothness);
                if (glossy <= 0.0h || _VenueInkReflectionTone.a <= 0.0h || _MenuStudioLight > 0.5h) return 0.0h;
                half3 reflected = reflect(-view, normalWS);
                half fresnel = 1.0h - saturate(dot(normalWS, view));
                half skyline = 1.0h - smoothstep(0.06h, 0.57h, abs(reflected.y - 0.09h));
                half environment = 0.22h + 0.63h * skyline;
                if (_VenueInkReflectionStyle > 0.5h)
                {
                    // Broad strip shapes suggest a ceiling light box in the glazed tile.
                    half sequence = abs(frac(reflected.x * 1.8h + reflected.z * 0.27h + 0.5h) - 0.5h);
                    half stripe = (1.0h - smoothstep(0.09h, 0.32h, sequence)) * smoothstep(-0.04h, 0.42h, reflected.y);
                    environment = 0.14h + 0.87h * stripe;
                }
                return glossy * environment * (0.28h + 0.63h * fresnel * fresnel) * _VenueInkReflectionTone.a;
            }

            half4 InkFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half4 albedoSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                half alpha = albedoSample.a * _BaseColor.a;
                InkClipAlpha(alpha);
                half3 albedo = albedoSample.rgb * _BaseColor.rgb;
                #if defined(_CLUB_PAINT)
                albedo = ApplyClubPaint(albedo, input.clubPanel);
                #endif
                half3 normalWS = NormalizeNormalPerPixel(input.normalWS);
                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                half3 ambient = max(SampleSH(normalWS), _AmbientFloor.xxx);
                half vertical = smoothstep(-0.43h, 0.82h, normalWS.y);
                half3 bounceTint = lerp(_VenueInkGroundTone.rgb, _VenueInkSkyTone.rgb, vertical);
                half shade = _VenueInkSkyTone.a * lerp(1.0h, 0.42h, mainLight.shadowAttenuation);
                ambient *= lerp(1.0h, bounceTint, shade);
                ambient += input.fixtureFill;
                if (_MenuStudioLight > 0.5h)
                {
                    mainLight.direction = normalize(half3(0.36h, 0.84h, 0.42h));
                    mainLight.color = half3(0.84h, 0.79h, 0.71h);
                    mainLight.shadowAttenuation = 1.0h;
                    mainLight.distanceAttenuation = 1.0;
                    ambient = half3(0.45h, 0.47h, 0.51h);
                }

                half diffuse = saturate(dot(normalWS, mainLight.direction));
                diffuse *= mainLight.shadowAttenuation * mainLight.distanceAttenuation;
                half bands = max(2.0h, floor(_BandCount + 0.5h));
                float bandPosition = diffuse * (bands - 1.0h);
                float bandEdge = clamp(fwidth(bandPosition) * 0.55, 0.018, 0.19);
                half quantized = (floor(bandPosition) + smoothstep(0.5 - bandEdge, 0.5 + bandEdge,
                    frac(bandPosition))) / (bands - 1.0h);
                half shaped = lerp(diffuse, quantized, saturate(_InkContrast));
                shaped = saturate((shaped - 0.5h) * max(1.0h, _InkContrast) + 0.5h);
                half3 direct = mainLight.color * shaped;

                half3 viewDirection = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half3 halfDirection = SafeNormalize(mainLight.direction + viewDirection);
                half specular = pow(saturate(dot(normalWS, halfDirection)), lerp(8.0h, 64.0h, _Smoothness));
                specular *= smoothstep(0.68h, 0.77h, specular) * _Smoothness * lerp(0.25h, 1.0h, _Metallic) *
                    lerp(0.28h, 1.0h, mainLight.shadowAttenuation);
                half sheen = VenueSheen(normalWS, viewDirection, _Smoothness);
                half3 emission = SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, input.uv).rgb * _EmissionColor.rgb;
                half3 color = albedo * (ambient + direct) + mainLight.color * specular + emission +
                    _VenueInkReflectionTone.rgb * sheen;
                #if defined(_CLUB_PAINT)
                half contourCatch = 1.0h - saturate(dot(normalWS, viewDirection));
                color += albedo * (0.10h * contourCatch * contourCatch);
                #endif
                if (_InkTransparent > 0.5h)
                {
                    half grazing = 1.0h - saturate(abs(dot(normalWS, viewDirection)));
                    alpha = saturate(alpha * (1.0h + 0.24h * grazing) + sheen * 0.23h);
                }
                color = MixFog(color, input.fogFactor);
                return half4(color, alpha);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex ShadowVertex
            #pragma fragment ShadowFragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct ShadowAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct ShadowVaryings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            ShadowVaryings ShadowVertex(ShadowAttributes input)
            {
                ShadowVaryings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirectionWS = _LightDirection;
                #endif
                output.positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
                output.positionCS = ApplyShadowClamping(output.positionCS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            half4 ShadowFragment(ShadowVaryings input) : SV_Target
            {
                InkClipDepth(input.uv);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex DepthVertex
            #pragma fragment DepthFragment
            #pragma multi_compile_instancing

            struct DepthAttributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct DepthVaryings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            DepthVaryings DepthVertex(DepthAttributes input)
            {
                DepthVaryings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            half DepthFragment(DepthVaryings input) : SV_Target
            {
                InkClipDepth(input.uv);
                return input.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormalsOnly" }
            ZWrite On
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex DepthNormalsVertex
            #pragma fragment DepthNormalsFragment
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma multi_compile_instancing

            struct DepthNormalsAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct DepthNormalsVaryings
            {
                float4 positionCS : SV_POSITION;
                half3 normalWS : TEXCOORD0;
                float2 uv : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            DepthNormalsVaryings DepthNormalsVertex(DepthNormalsAttributes input)
            {
                DepthNormalsVaryings output = (DepthNormalsVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.normalWS = NormalizeNormalPerVertex(TransformObjectToWorldNormal(input.normalOS));
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            half4 DepthNormalsFragment(DepthNormalsVaryings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                InkClipDepth(input.uv);
                #if defined(_GBUFFER_NORMALS_OCT)
                    float2 octNormal = PackNormalOctQuadEncode(normalize(input.normalWS));
                    float2 remapped = saturate(octNormal * 0.5 + 0.5);
                    return half4(PackFloat2To888(remapped), 0.0);
                #else
                    return half4(NormalizeNormalPerPixel(input.normalWS), 0.0);
                #endif
            }
            ENDHLSL
        }
    }
    FallBack Off
}
