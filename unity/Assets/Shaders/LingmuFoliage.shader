// Studio Ghibli / Kazuo Oga painterly tree & shrub shader:
// - 3-band gouache canopy lighting: warm sunlit chartreuse top, rich meadow emerald midtone, cool viridian-sky shadow
// - Subtle procedural painterly brush-dapple modulation so flat polygon leaves read as lush hand-painted leaf clusters
// 12-13 (QU, review round 10): PropOcclusion handles wood as a separate renderer from the crown.
Shader "Lingmu/Foliage"
{
    Properties
    {
        _BaseMap ("Texture", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _Height ("Model height (m)", Float) = 3
        _Base ("Foot below the pivot (m)", Float) = 0
        _Wind ("Sway at the top (m)", Float) = 0.12
        _WindSpeed ("Wind speed", Float) = 1.1
        _Flutter ("Leaf flutter (m)", Float) = 0.025
        _Wrap ("Light wrap", Range(0, 1)) = 0.48
        _Translucency ("Light through leaves", Range(0, 1)) = 0.42
        _Sphere ("Round canopy shading", Range(0, 1)) = 0.72
        _CanopyAt ("Canopy centre (share of the height)", Range(0.2, 0.9)) = 0.62
        _Bands ("Light / shade bands", Range(0, 1)) = 0.58
        _BarkColor ("Bark colour (trunks)", Color) = (0.57, 0.38, 0.21, 1)
        // 12-12 (QS, review round 10): Only models with a separate crown use the painted trunk path. 建议
        _BarkFlat ("Stripped trunk", Float) = 0
    }
    SubShader
    {
        // 12-12 (QS, review round 10): Preserve the model pivot for the shared root flare and the wind phase.
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" "DisableBatching" = "True" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            float _Height, _Base, _Wind, _WindSpeed, _Flutter;
            float _Sphere, _CanopyAt, _Bands;
            half _Wrap, _Translucency;
            half4 _BarkColor; half _BarkFlat;
        CBUFFER_END

        // 12-13 (QU, review round 10): Remove the lens and centre-screen discard. The hash below is for painted pigment only.
        float Hash31(float3 p)
        {
            p = frac(p * 0.1031);
            p += dot(p, p.yzx + 33.33);
            return frac((p.x + p.y) * p.z);
        }

        // Smooth 3D value noise for painterly Kazuo Oga gouache leaf-clump variation
        float GouacheDapple(float3 p)
        {
            float3 i = floor(p), f = frac(p);
            f = f * f * (3.0 - 2.0 * f);
            float n000 = Hash31(i), n100 = Hash31(i + float3(1,0,0)), n010 = Hash31(i + float3(0,1,0)), n110 = Hash31(i + float3(1,1,0));
            float n001 = Hash31(i + float3(0,0,1)), n101 = Hash31(i + float3(1,0,1)), n011 = Hash31(i + float3(0,1,1)), n111 = Hash31(i + float3(1,1,1));
            float nx00 = lerp(n000, n100, f.x), nx10 = lerp(n010, n110, f.x);
            float nx01 = lerp(n001, n101, f.x), nx11 = lerp(n011, n111, f.x);
            return lerp(lerp(nx00, nx10, f.y), lerp(nx01, nx11, f.y), f.z);
        }

        float4 _LingmuHeroView, _LingmuPetView;
        float BranchClear(float3 eye, float4 actor, bool hero)
        {
            if (actor.w <= 0 || actor.z + eye.z < .08 || -eye.z < .05) return 1;
            float2 gap = (eye.xy * (actor.z / -eye.z) - actor.xy) * actor.w;
            // Clear the hat and shoulders. Spread the lower fade across the root flare
            // so the foreground trunk cannot form a solid ledge just below the boots.
            if (hero)
            {
                float root = smoothstep(1.05, 2.65, -gap.y);
                gap.x *= 1.16 - .34 * root;
                gap.y = max(gap.y - .72, 0.0) + .95 * root;
            }
            else gap.y *= .76;
            return dot(gap, gap) - .70;
        }

        // Keep the axe target and its shadows. Only cut foreground wood across the two silhouettes.
        void KeepTrunk(float3 ws, float2 pixel)
        {
            if (_BarkFlat > .5h && unity_OrthoParams.w < .5 && _LingmuHeroView.w > 0)
            {
                float3 eye = TransformWorldToView(ws);
                float edge = min(BranchClear(eye, _LingmuHeroView, true), BranchClear(eye, _LingmuPetView, false));
                // A fixed screen-space fade keeps the trunk continuous around hats and shoes.
                float noise = frac(52.982 * frac(dot(floor(pixel), float2(.06711056, .00583715))));
                clip(smoothstep(-.13, .72, edge) - (.001 + .998 * noise));
            }
        }
        float4 _LingmuWind;   // global wind override (World/WindField.cs); zero = the island's usual wind

        float3 Sway(float3 ws)
        {
            float3 origin = TransformObjectToWorld(float3(0, 0, 0));
            // 12-12 (QT, precision round): The flare is in the mesh. Hold the trunk, roots and their mushrooms still in every pass. 建议
            if (_BarkFlat > 0.5h) return ws;
            float h = saturate((ws.y - origin.y + _Base) / max(_Height, 0.1));
            float bend = h * h;
            float phase = origin.x * 0.37 + origin.z * 0.29;
            float t = _Time.y * _WindSpeed;
            float gust = 0.65 + 0.35 * sin(t * 0.23 + origin.x * 0.05 + origin.z * 0.03);
            float s = (sin(t + phase) * 0.75 + sin(t * 1.9 + phase * 1.3) * 0.25) * gust;
            ws.xz += float2(1.0, 0.45) * s * _Wind * bend;
            // 11-28 (owner: "没有那种自然风吹感"): the same broad gusts that roll across the grass (Shaders/LingmuGrass.shader)
            // reach the trees: a passing gust leans the crown along the wind and sets the leaves fluttering harder, so grass
            // and trees move together as one wind instead of each swaying on its own
            float2 windDir = float2(0.912, 0.41);
            if (dot(_LingmuWind.xy, _LingmuWind.xy) > 0.01) windDir = normalize(_LingmuWind.xy);   // World/WindField.cs
            float wave = sin(dot(origin.xz, windDir) * 0.42 - _Time.y * 1.25) * 0.5 + 0.5;
            float wave2 = sin(dot(origin.xz, float2(-0.37, 0.93)) * 0.23 - _Time.y * 0.55) * 0.5 + 0.5;
            float field = wave * wave * wave * (0.55 + 0.45 * wave2);
            ws.xz += windDir * (_Wind * 1.7 * field * bend);
            float f = sin(t * 7.3 + dot(ws, float3(3.1, 2.3, 2.7)));
            ws += float3(f, f * 0.6, -f * 0.8) * _Flutter * bend * (1 + 2.2 * field);
            return ws;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fog
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            // 12-13 (QV, review round 11): Reuse the outdoor night floor, zero in daylight and when unset.
            half4 _LingmuLightShape;

            // 12-12 (QT, precision round): Wood carries a joint mask. The tufts and caps use the same stream for pigment. 建议
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; float3 normalWS : TEXCOORD2; half3 treeInfo : TEXCOORD3; half4 wood : TEXCOORD4; UNITY_VERTEX_INPUT_INSTANCE_ID };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v); UNITY_TRANSFER_INSTANCE_ID(v, o);
                // 12-12 (QS, review round 10): The stripped upper boughs are wood. Project the paint from the unswayed trunk. 建议
                float3 rest = TransformObjectToWorld(v.positionOS.xyz);
                float3 ws = Sway(rest);
                o.positionWS = ws;
                o.positionCS = TransformWorldToHClip(ws);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                float3 origin = TransformObjectToWorld(float3(0, 0, 0));
                if (_BarkFlat > 0.5h)
                {
                    // 12-12 (QT, precision round): UV.y starts at the planted turf. Carry real metres separately from the bark coordinates. 建议
                    float scale = max(length(TransformObjectToWorldDir(float3(0, 1, 0), false)), FLT_EPS);
                    o.uv = (rest.xz - origin.xz) / scale;
                    o.wood = v.color;
                    o.treeInfo = half3(ComputeFogFactor(o.positionCS.z), v.uv.y, v.uv.y * scale);
                    return o;
                }
                float baseY = origin.y - _Base;
                float hFrac = saturate((ws.y - baseY) / max(_Height, 0.1));
                float3 centre = float3(origin.x, baseY + _Height * _CanopyAt, origin.z);
                float3 d = ws - centre; d.y *= 1.25;
                float leaf = smoothstep(0.26, 0.44, hFrac);
                o.normalWS = normalize(lerp(o.normalWS, normalize(d + 1e-4), _Sphere * leaf));
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                // 12-12 (QT, precision round): Intact meshes do not carry root contact. 建议
                o.treeInfo = half3(ComputeFogFactor(o.positionCS.z), leaf * hFrac, 0);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                KeepTrunk(i.positionWS, i.positionCS.xy);
                // 12-12 (QS, review round 10): Blend two upright projections of the existing bark painting across the broken FBX UVs. 建议
                half3 n = normalize(i.normalWS);
                half crown = i.treeInfo.y;
                half3 paint;
                half dapple = 0.5h;
                // 12-12 (QT, precision round): Keep the existing bark grain through the cool branch tips. 建议
                half grain = 1.0h, joint = 0.0h;
                float3 shadowAt = i.positionWS;
                if (_BarkFlat > 0.5h)
                {
                    // 12-12 (QT, precision round): Project only on wood. Painted grass and mushrooms use their mesh colour. 建议
                    if (i.wood.r > 0.0h) paint = i.wood.rgb;
                    else
                    {
                        float3 uvw = float3(i.uv.x * 3.2, i.treeInfo.y * 2.0, i.uv.y * 3.2);
                        half3 front = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvw.xy).rgb;
                        half3 side = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvw.zy).rgb;
                        half mixSide = n.x * n.x / max(0.001h, dot(n.xz, n.xz));
                        half pigment = dot(lerp(front, side, mixSide), half3(0.30h, 0.59h, 0.11h));
                        grain = clamp(1.0h + (pigment - 0.284h) * 1.6h, 0.80h, 1.20h);
                        paint = _BarkColor.rgb * grain;
                        joint = i.wood.a;
                    }
                    // 12-12 (QT, precision round): Fade the contact wash over the first 22 centimetres regardless of the tree's fit. 建议
                    paint *= lerp(0.72h, 1.0h, smoothstep(0.0h, 0.22h, i.treeInfo.z));
                    shadowAt += n * 0.07;
                    crown = 0;
                }
                else
                {
                    // 12-12 (QS, review round 10): Keep the original dapple only on intact leafy meshes.
                    paint = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb;
                    dapple = GouacheDapple(i.positionWS * 3.8) * 0.65 + GouacheDapple(i.positionWS * 9.2) * 0.35;
                    shadowAt += n * (0.07 * (1 - saturate(crown * 4)));
                }
                Light sun = GetMainLight(TransformWorldToShadowCoord(shadowAt), i.positionWS, half4(1, 1, 1, 1));
                half ndl = dot(n, sun.direction) + (dapple - 0.5) * 0.22 * saturate(crown * 2.0);
                half wrap = saturate((ndl + _Wrap) / (1 + _Wrap));

                // Soft 3-tier Ghibli gouache canopy stepping: cool teal-viridian shade -> rich meadow green -> sunlit yellow-green crown
                half hiBand = smoothstep(0.56, 0.78, wrap);
                half midBand = smoothstep(0.26, 0.48, wrap);
                half3 canopyTone = lerp(half3(0.68, 0.79, 0.88), half3(0.96, 1.00, 0.94), midBand);
                canopyTone = lerp(canopyTone, half3(1.10, 1.09, 0.88), hiBand);
                // 12-12 (QS, review round 10): Two soft transitions keep the trunk rounded under the crown. 建议
                half3 baseAlbedo = lerp(paint, paint * canopyTone, saturate(crown * 1.6) * _Bands);
                half litWrap = lerp(wrap, midBand * 0.55 + hiBand * 0.45, _BarkFlat > 0.5h ? 0.55h : _Bands * 0.65);
                half3 view = normalize(GetWorldSpaceViewDir(i.positionWS));
                half through = pow(saturate(dot(view, -sun.direction)), 3.2) * _Translucency * (1 - saturate(ndl)) * saturate(crown * 1.8);
                half3 light = sun.color * (litWrap * 0.92 + 0.14 + through * half3(1.05, 1.02, 0.68)) * lerp(0.42, 1.0, sun.shadowAttenuation) + SampleSH(n) * 0.88;
                #if defined(_ADDITIONAL_LIGHTS)
                uint count = GetAdditionalLightsCount();
                for (uint li = 0; li < count; li++) { Light l = GetAdditionalLight(li, i.positionWS); light += l.color * l.distanceAttenuation * saturate(dot(n, l.direction) * 0.5 + 0.5); }
                #endif
                // 12-12 (QT, precision round): Cool the last part of each bough, with 20% occlusion and a soft response to daylight. 建议
                half3 col = baseAlbedo * light;
                if (_BarkFlat > 0.5h)
                {
                    half3 shade = half3(0.095h, 0.056h, 0.030h) * (0.8h * grain);
                    col = lerp(col, shade * clamp(light * 1.4h, 0.38h, 1.1h), joint);
                    // 12-13 (QV, review round 11): Let the grain modulate the soft night floor after contact and joint shade. Exclude tufts and caps. 建议
                    if (i.wood.r <= 0.0h)
                    {
                        half value = dot(col, half3(.2126h, .7152h, .0722h));
                        col += max(0.0h, .50h * _LingmuLightShape.y * grain - .35h * value);
                    }
                }
                col = MixFog(col, i.treeInfo.x);
                return half4(col, 1);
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
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection; float3 _LightPosition;
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings vert(Attributes v)
            {
                Varyings o; UNITY_SETUP_INSTANCE_ID(v);
                float3 ws = Sway(TransformObjectToWorld(v.positionOS.xyz));
                // 12-12 (QT, precision round): The shared wood mesh already has smooth radial normals.
                float3 n = TransformObjectToWorldNormal(v.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 dir = normalize(_LightPosition - ws);
                #else
                float3 dir = _LightDirection;
                #endif
                float4 cs = TransformWorldToHClip(ApplyShadowBias(ws, n, dir));
                #if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                o.positionCS = cs;
                return o;
            }
            half4 frag(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; };
            Varyings vert(Attributes v) { Varyings o; UNITY_SETUP_INSTANCE_ID(v); o.positionWS = Sway(TransformObjectToWorld(v.positionOS.xyz)); o.positionCS = TransformWorldToHClip(o.positionWS); return o; }
            half4 frag(Varyings i) : SV_Target { KeepTrunk(i.positionWS, i.positionCS.xy); return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 positionWS : TEXCOORD1; };
            // 12-12 (QT, precision round): Depth and forward use the same baked normals at the roots.
            Varyings vert(Attributes v)
            {
                Varyings o; UNITY_SETUP_INSTANCE_ID(v);
                o.positionWS = Sway(TransformObjectToWorld(v.positionOS.xyz));
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }
            // 12-13 (QU, review round 10): Match the solid camera depth pass.
            half4 frag(Varyings i) : SV_Target { KeepTrunk(i.positionWS, i.positionCS.xy); return half4(normalize(i.normalWS), 0); }
            ENDHLSL
        }
    }
    FallBack Off
}
