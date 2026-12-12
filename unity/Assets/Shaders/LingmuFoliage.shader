// Studio Ghibli / Kazuo Oga painterly tree & shrub shader:
// - 3-band gouache canopy lighting: warm sunlit chartreuse top, rich meadow emerald midtone, cool viridian-sky shadow
// - Subtle procedural painterly brush-dapple modulation so flat polygon leaves read as lush hand-painted leaf clusters
// - 12-05 (WP-2D): thin wood in the hero's sightline so the hero stays visible and framing trees stay solid.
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

        float _LingmuFocusDist;

        // 12-05 (WP-2D): keep a hint of bark unless the trunk is right against the lens.
        void CameraFade(float3 ws, float4 positionCS)
        {
            float dist = distance(ws, _WorldSpaceCameraPos);
            // the hero sightline fade needs the gameplay camera (title / previews: 0); the near-lens fade works for every camera
            float before = _LingmuFocusDist > 0.1 ? saturate((_LingmuFocusDist - 0.4 - dist) / 1.2) : 0.0;
            if (dist >= 1.25 && before <= 0.0) return;
            float2 screenSize = GetScaledScreenParams().xy;
            float2 deltaPx = positionCS.xy - 0.5 * screenSize;
            float aim = 1.0 - smoothstep(0.12, 0.27, length(deltaPx) / screenSize.y);
            float a = lerp(1.0, 0.15, aim * before);
            if (dist < 1.25)
            {
                float centerMask = 1.0 - smoothstep(0.16, 0.34, length(deltaPx / screenSize));
                float nearFade = saturate((dist - 0.45) / 0.75);
                a = min(a, lerp(1.0, nearFade, centerMask));
            }
            if (a >= 0.995) return;
            float n = frac(52.9829189 * frac(dot(positionCS.xy, float2(0.06711056, 0.00583715))));
            clip(a - n);
        }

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

        float4 _LingmuWind;   // global wind override (World/WindField.cs); zero = the island's usual wind

        // 12-12 (QS, review round 10): Undo the uniform placement scale. Use the true mesh foot, even on raised islands. 建议
        float3 TrunkLocal(float3 relativeWS)
        {
            float3 axis = TransformObjectToWorldDir(float3(0, 1, 0), false);
            return relativeWS * rsqrt(max(dot(axis, axis), FLT_EPS));
        }

        // 12-12 (QS, review round 10): Round the foot around its axis. Leave the diverging branches on their authored normals. 建议
        float3 WoodNormal(float3 n, float3 local)
        {
            float h = saturate((local.y + _Base) / _Height);
            float root = 1 - smoothstep(0.14, 0.37, h);
            float3 roundN = SafeNormalize(float3(local.x, 0.018 * root, local.z));
            return SafeNormalize(lerp(n, roundN, root * 0.58));
        }

        float3 Sway(float3 ws)
        {
            float3 origin = TransformObjectToWorld(float3(0, 0, 0));
            // 12-12 (QS, review round 10): Flare the roots, taper the neck and lock branch sway to the crown in every pass. 建议
            if (_BarkFlat > 0.5h)
            {
                float3 local = TrunkLocal(ws - origin);
                float height = saturate((local.y + _Base) / _Height);
                float root = 1 - smoothstep(0.02, 0.23, height);
                float neck = smoothstep(0.12, 0.23, height) * (1 - smoothstep(0.23, 0.36, height));
                ws.xz += (ws.xz - origin.xz) * (0.11 * root - 0.025 * neck);
                float2 dir = float2(0.912, 0.41);
                if (dot(_LingmuWind.xy, _LingmuWind.xy) > 0.01) dir = normalize(_LingmuWind.xy);
                float wave = sin(dot(origin.xz, dir) * 0.42 - _Time.y * _WindSpeed);
                ws.xz += dir * (_Wind * wave * smoothstep(0.10, 0.95, local.y));
                return ws;
            }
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

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; float3 normalWS : TEXCOORD2; half2 treeInfo : TEXCOORD3; UNITY_VERTEX_INPUT_INSTANCE_ID };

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
                    float3 local = TrunkLocal(rest - origin);
                    o.normalWS = WoodNormal(o.normalWS, local);
                    o.uv = local.xz;
                    o.treeInfo = half2(ComputeFogFactor(o.positionCS.z), saturate((local.y + _Base) / _Height));
                    return o;
                }
                float baseY = origin.y - _Base;
                float hFrac = saturate((ws.y - baseY) / max(_Height, 0.1));
                float3 centre = float3(origin.x, baseY + _Height * _CanopyAt, origin.z);
                float3 d = ws - centre; d.y *= 1.25;
                float leaf = smoothstep(0.26, 0.44, hFrac);
                o.normalWS = normalize(lerp(o.normalWS, normalize(d + 1e-4), _Sphere * leaf));
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.treeInfo = half2(ComputeFogFactor(o.positionCS.z), leaf * hFrac);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                CameraFade(i.positionWS, i.positionCS);
                // 12-12 (QS, review round 10): Blend two upright projections of the existing bark painting across the broken FBX UVs. 建议
                half3 n = normalize(i.normalWS);
                half crown = i.treeInfo.y;
                half3 paint;
                half dapple = 0.5h;
                float3 shadowAt = i.positionWS;
                if (_BarkFlat > 0.5h)
                {
                    half h = i.treeInfo.y;
                    float3 uvw = float3(i.uv.x * 3.2, h * 1.5, i.uv.y * 3.2);
                    half3 front = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvw.xy).rgb;
                    half3 side = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvw.zy).rgb;
                    half mixSide = n.x * n.x / max(0.001h, dot(n.xz, n.xz));
                    half pigment = dot(lerp(front, side, mixSide), half3(0.30h, 0.59h, 0.11h));
                    paint = _BarkColor.rgb * clamp(1.0h + (pigment - 0.284h) * 1.6h, 0.80h, 1.20h);
                    // 12-12 (QS, review round 10): Ease the bark into the existing ground shadow without another draw. 建议
                    half foot = 1.0h - smoothstep(0.045h, 0.22h, h);
                    paint *= lerp(half3(1, 1, 1), half3(0.61h, 0.65h, 0.72h), foot);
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
                half3 col = MixFog(baseAlbedo * light, i.treeInfo.x);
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
                // 12-12 (QS, review round 10): Use the rounded root normal for the shadow bias too.
                float3 n = TransformObjectToWorldNormal(v.normalOS);
                if (_BarkFlat > 0.5h) n = WoodNormal(n, TrunkLocal(TransformObjectToWorldDir(v.positionOS.xyz, false)));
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
            half4 frag(Varyings i) : SV_Target { CameraFade(i.positionWS, i.positionCS); return 0; }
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
            // 12-12 (QS, review round 10): Keep depth normals in step with the rounded roots in forward lighting.
            Varyings vert(Attributes v)
            {
                Varyings o; UNITY_SETUP_INSTANCE_ID(v);
                o.positionWS = Sway(TransformObjectToWorld(v.positionOS.xyz));
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                if (_BarkFlat > 0.5h) o.normalWS = WoodNormal(o.normalWS, TrunkLocal(TransformObjectToWorldDir(v.positionOS.xyz, false)));
                return o;
            }
            half4 frag(Varyings i) : SV_Target { CameraFade(i.positionWS, i.positionCS); return half4(normalize(i.normalWS), 0); }
            ENDHLSL
        }
    }
    FallBack Off
}
