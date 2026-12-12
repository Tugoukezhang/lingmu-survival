// 12-12 (QS, review round 10): One opaque cutout variant for imported props and Outdoor Surface houses, loaded only by the orbit camera.
Shader "Lingmu/Prop Fade"
{
    Properties
    {
        // 12-12 (QS, review round 10): Retain the original painted material and change coverage per renderer. 建议
        [MainTexture] _BaseMap("Paint", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (1,1,1,1)
        [Normal] _BumpMap("Normal", 2D) = "bump" {}
        _BumpScale("Normal scale", Float) = 1
        _Smoothness("Smoothness", Range(0,1)) = .2
        _Metallic("Metallic", Range(0,1)) = 0
        [HideInInspector] _Cull("Cull", Float) = 2
        [HideInInspector] _Role("Surface", Float) = 0
        [HideInInspector] _Foot("Foot centre", Vector) = (0,0,0,0)
        [HideInInspector] _InvSize("Inverse dimensions", Vector) = (1,1,1,0)
        [PerRendererData] _LingmuPropCoverage("Coverage", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        Cull [_Cull]
        ZWrite On
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
        // 12-12 (QS, review round 10): Use SightlineLeaves' exact pixel lattice so overlapping layers leave the same holes. Maps stay solid. 建议
        half _LingmuPropCoverage;
        void ClipProp(float2 pixel)
        {
            if (unity_OrthoParams.w > .5) return;
            float threshold = frac(52.9829189 * frac(dot(floor(pixel), float2(0.06711056, 0.00583715))));
            clip(_LingmuPropCoverage - threshold);
        }
        ENDHLSL

        // 12-12 (QS, review round 10): Match URP Lit on the surviving pixels, including the house's warm windows and dim interior. 建议
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex LitPassVertex
            #pragma fragment PropFragment
            #pragma multi_compile_local _ _NORMALMAP
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"
            half _Role, _LingmuLamplight;
            float4 _Foot, _InvSize;
            half4 PropFragment(Varyings i, FRONT_FACE_TYPE front : FRONT_FACE_SEMANTIC) : SV_Target
            {
                ClipProp(i.positionCS.xy);
                SurfaceData s;
                InitializeStandardLitSurfaceData(i.uv, s);
                InputData input;
                InitializeInputData(i, s.normalTS, input);
                InitializeBakedGIData(i, input);
                if (_Role == 3.0h)
                {
                    if (!IS_FRONT_VFACE(front, true, false))
                        return half4(MixFog(s.albedo * half3(.30,.23,.17) + half3(.035,.022,.012), input.fogCoord), 1);
                    float y = (input.positionWS.y - _Foot.y) * _InvSize.y;
                    if (_LingmuLamplight > 0 && y > .18 && y < .56)
                    {
                        half3 paint = s.albedo;
                        #ifndef UNITY_COLORSPACE_GAMMA
                            paint = FastLinearToSRGB(saturate(paint));
                        #endif
                        half pane = .58h * smoothstep(.18,.30,y) * (1-smoothstep(.46,.56,y)) *
                            (1-smoothstep(.46h,.78h,abs(input.normalWS.y))) * smoothstep(.10h,.29h,paint.g-paint.b) *
                            smoothstep(.32h,.66h,paint.g) * smoothstep(.68h,.85h,paint.g / max(.01h,paint.r));
                        s.emission = pane * _LingmuLamplight * half3(2.8,1.32,.38);
                    }
                }
                half3 rgb = UniversalFragmentPBR(input, s).rgb;
                if (_Role == 3.0h)
                {
                    half contact = 1 - smoothstep(0.0h, .32h, half(input.positionWS.y));
                    rgb *= lerp(half3(1,1,1), half3(.70h,.73h,.86h), contact * contact * .55h);
                }
                return half4(MixFog(rgb, input.fogCoord), 1);
            }
            ENDHLSL
        }

        // 12-12 (QS, review round 10): The house still casts its normal shadow. View-dependent holes apply only to camera passes.
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex DepthOnlyVertex
            #pragma fragment PropDepth
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            float PropDepth(Varyings i) : SV_Target { ClipProp(i.positionCS.xy); return i.positionCS.z; }
            ENDHLSL
        }

        // 12-12 (QS, review round 10): Keep the same openings in the deferred normals prepass.
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma vertex DepthNormalsVertex
            #pragma fragment PropNormals
            #pragma multi_compile_local _ _NORMALMAP
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitDepthNormalsPass.hlsl"
            half4 PropNormals(Varyings i) : SV_Target
            {
                ClipProp(i.positionCS.xy);
                half4 normal;
                DepthNormalsFragment(i, normal);
                return normal;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
