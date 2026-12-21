// Keep the carved outer basin. WaterDisc supplies the nozzle and the falling streams.
Shader "Lingmu/FountainBase"
{
    Properties
    {
        _BaseMap ("Texture", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _ClipY ("Clip above world Y", Float) = 100
        _WaterY ("Basin water surface Y", Float) = -100
        // 12-13 (QV, review round 11): Only the fitted stone foot has metre distances in UV0.zw. Imported bowls stay on the atlas. 建议
        [HideInInspector] _CourseWidth ("Foot width", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            // 12-13 (QV, review round 11): Gate the extra coordinates per material, including the old FxEmitter bowl.
            float _ClipY, _WaterY, _CourseWidth;
        CBUFFER_END

        void ClipBasin(float3 world)
        {
            clip(_ClipY - world.y);
            // The old jet skirt protrudes through the pool inside the first stone course.
            // Measure it relative to the fitted C06 pivot in both the colour and shadow passes.
            float2 d = world.xz - TransformObjectToWorld(float3(0, 0, 0)).xz;
            float cut = 6 * (_ClipY - _WaterY);
            if (_CourseWidth == 0 && world.y > _WaterY - .04)
                clip(dot(d, d) - cut * cut);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            // 12-13 (QV, review round 11): Keep the stock UV set. Its last pair is used only by the fitted foot mesh. 建议
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; float3 normalWS : TEXCOORD2; half fog : TEXCOORD3; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                // 12-13 (QV, review round 11): Ignore all unassigned UV components on imported models, even after batching. 建议
                o.uv.xy = TRANSFORM_TEX(v.uv, _BaseMap);
                o.uv.zw = _CourseWidth > 0.0 ? clamp(v.uv.zw, 0.0, _CourseWidth) : float2(0, 0);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                ClipBasin(i.positionWS);
                // 12-13 (QV, review round 11): The whole plinth uses one planar sample. Feather the joints in metres and roll a little light off the inner lip. 建议
                half4 c = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv.xy) * _BaseColor;
                if (_CourseWidth > 0.0)
                {
                    half border = min(i.uv.w, _CourseWidth - i.uv.w);
                    half seam = min(i.uv.z, border);
                    half aa = clamp(fwidth(seam) * .5h, .002h, .026h);
                    half3 face = lerp(half3(.29h, .32h, .28h), half3(.51h, .50h, .40h), saturate((c.r - .10h) * 2.8h));
                    face = lerp(half3(.54h, .39h, .23h), face, smoothstep(.026h, .052h, border));
                    c.rgb = lerp(half3(.235h, .205h, .158h), face, smoothstep(.002h, .015h + aa, seam));
                    c.rgb *= .80h + .20h * smoothstep(0.0, .19, i.uv.w);
                }
                else
                {
                    // 12-13 (QV, review round 11): Reserve the original cyan cut and wet lip for the sculpted basin. 建议
                    half blueWater = c.b - max(c.r, c.g * .90h);
                    if (i.positionWS.y > _WaterY && blueWater > .04h) discard;
                    float wet = smoothstep(_ClipY - .14, _ClipY - .02, i.positionWS.y);
                    c.rgb *= lerp(1.0, .84, wet);
                }
                half3 n = normalize(i.normalWS);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS), i.positionWS, half4(1, 1, 1, 1));
                half ndl = saturate(dot(n, sun.direction)) * 0.85 + 0.15;
                half3 light = sun.color * ndl * lerp(0.45, 1.0, sun.shadowAttenuation) + SampleSH(n) * 0.85;
                // 12-12 (QT, precision round): Recover the fitted foot from LingmuScenes' two height cuts. Match the 28 cm prop band. 建议
                float footY = _WaterY - (_ClipY - _WaterY) * (0.302 / (0.348 - 0.302));
                light *= lerp(half3(.63h,.65h,.72h), half3(1,1,1), smoothstep(0.0, 0.28, i.positionWS.y - footY));
                return half4(MixFog(c.rgb * light, i.fog), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                float3 n = TransformObjectToWorldNormal(v.normalOS);
                float4 cs = TransformWorldToHClip(ApplyShadowBias(o.positionWS, n, _LightDirection));
                #if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                o.positionCS = cs;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                ClipBasin(i.positionWS);
                return 0;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
