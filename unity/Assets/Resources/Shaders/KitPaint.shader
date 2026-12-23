// 2026-12-23 (Claude): the one material of the prop kit (tools/kit, Scripts/World/KitMesh.cs). The painted sheet gives the brushwork, the
// corner colour gives tint, worn edges and baked occlusion, and the light is the lawn's gouache light with more modelling in it, so
// that a prop stands on the grass in the same picture. Cut-out cards (leaves, flowers, blades) use the same code with _CUT.
Shader "Lingmu/Kit Paint"
{
    Properties
    {
        [MainTexture] _BaseMap("Painted sheet", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (1,1,1,1)
        _Sway("Free tips move by (m)", Float) = .035
        _Form("How much the form is modelled by light", Range(0,1)) = 1
        [Toggle(_CUT)] _Cut("Cut-out cards", Float) = 0
        _Damp("Wet below this world height", Float) = -1000
        _Glow("Light from inside (crystals)", Color) = (0,0,0,0)
        _NightGlow("More of it at night", Range(0,1.5)) = 0
        _Smoothness("Sheen (watered earth)", Range(0,1)) = 0
        _Crown("The crown of a tree", Range(0,1)) = 0
        _Haze("Far away (blends into the fog's colour)", Range(0,1)) = 0
        _Opens("Opens in front of the hero (trees)", Range(0,1)) = 0
        [HideInInspector] _Cull("Cull", Float) = 2
        [HideInInspector] _Mask("Alpha to coverage", Float) = 0
        [HDR] _Pane("Lamplight behind a window at night (a: how much of it)", Color) = (0,0,0,0)
        [HideInInspector] _LingmuCutY("Cut height in world metres (_SLICE)", Float) = 1000
        [HideInInspector] _ArenaTin("Battle sightline (_FADE; w: radius)", Vector) = (0,0,0,0)
        [HideInInspector] _Fade("Share of it still drawn (_FADE)", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #define _ALPHATEST_ON 1
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #pragma multi_compile_local _ _CUT
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST, _ArenaTin;
            half4 _BaseColor;
            float _Sway, _Damp, _LingmuCutY;
            half4 _Glow, _Pane;
            half _Fade, _Form, _Cut, _Cull, _Mask, _NightGlow, _Smoothness, _Crown, _Haze, _Opens;
        CBUFFER_END
        float4 _LingmuWind, _LingmuOrbitEye, _LingmuHeroView, _LingmuPetView;
        struct Corner { float3 pos : POSITION; float4 normal : NORMAL; float2 uv : TEXCOORD0; half4 paint : COLOR; };

        // Free tips lean with the island's broad gusts and flutter a little on their own (World/WindField).
        float3 Placed(Corner v)
        {
            float3 ws = TransformObjectToWorld(v.pos);
            float free = max(0, v.normal.w);
            float2 dir = dot(_LingmuWind.xy, _LingmuWind.xy) > .01 ? _LingmuWind.xy : float2(.912, .41);
            if (_Crown > 0)                                             // the crown leans as one, more the higher it is
            {
                float3 foot = GetObjectToWorldMatrix()._m03_m13_m23; float when = _Time.y * 1.05 + dot(foot.xz, float2(.71, .43));
                ws.xz += (dir * (.6 + .4 * sin(when)) + dir.yx * float2(-1, 1) * .35 * sin(when * .77 + 1.3)) * (.011 * _Crown * max(0, ws.y - foot.y) * (1 + saturate(_LingmuWind.w - 1)));
            }
            if (free > .001)
            {
                float gust = sin(dot(ws.xz, dir) * .55 - _Time.y * 1.35); gust = .35 + .65 * gust * gust * gust;
                float own = dot(ws, float3(3.7, 2.9, 4.3));
                ws.xz += (dir * gust + float2(sin(_Time.y * 2.9 + own), cos(_Time.y * 3.7 + own)) * .32) * (_Sway * free * free * (1 + saturate(_LingmuWind.w - 1)));
                ws.y += sin(_Time.y * 3.3 + own) * _Sway * .22 * free * free;
            }
            return ws;
        }
        // A tent or house between the lens and the hero is cut level above its sill (World/PropOcclusion). Maps and other cameras see it whole.
        // The airship steps aside in fine dots (World/ExplorationOcclusion).
        // In the battle the lighthouse opens a round window in front of the acting tin, as the imported tower did (OutdoorSurface).
        // Trees between the lens and the hero (or the lead pet) open in a dotted round window (subjects from World/PropOcclusion: place in the
        // camera's space, w: 1/radius). The tree under the axe never steps aside, so without this the hero worked unseen behind its leaves.
        float Beside(float3 eye, float4 who, float2 shape)
        {
            if (who.w <= 0 || eye.z > who.z - .30) return 9;
            return length((eye.xy * (who.z / max(.05, eye.z)) - who.xy) * who.w * shape);
        }
        void Slice(float3 ws, float2 pixel)
        {
            UNITY_BRANCH if (_Opens > .5h && unity_OrthoParams.w < .5)
            {
                float3 eye = TransformWorldToView(ws); eye.z = -eye.z;
                float near = min(Beside(eye, _LingmuHeroView, float2(1.0, .80)), Beside(eye, _LingmuPetView, float2(1.1, 1.1)));
                clip(near - 1.16 - .52 * frac(52.9829189 * frac(dot(floor(pixel), float2(.06711056, .00583715)))));
            }
            #ifdef _FADE
                clip(_Fade - frac(52.9829189 * frac(dot(floor(pixel), float2(.06711056, .00583715)))) - .004);
                UNITY_BRANCH if (_ArenaTin.w > 0)
                {
                    float3 axis = _ArenaTin.xyz - _WorldSpaceCameraPos, ray = ws - _WorldSpaceCameraPos; float t = dot(axis, ray) / max(.0001, dot(ray, ray));
                    if (t > 1) clip(length(axis - t * ray) / _ArenaTin.w - .77 - .48 * frac(52.982 * frac(dot(floor(pixel), float2(.06711, .00584)))));
                }
            #endif
            #ifdef _SLICE
                float3 other = _WorldSpaceCameraPos - _LingmuOrbitEye.xyz;
                if (unity_OrthoParams.w < .5 && _LingmuOrbitEye.w > .5 && dot(other, other) < .0025) clip(_LingmuCutY - ws.y);
            #endif
        }
        void Cut(float2 uv)
        {
            #ifdef _CUT
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).a - .42);
            #endif
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull [_Cull]
            AlphaToMask [_Mask]
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #pragma multi_compile_local_fragment _ _SLICE _FADE
            half _LingmuWetness, _LingmuLamplight;
            half4 _LingmuLightShape, _LingmuCastTone, _LingmuPoolTint, _LingmuNightTone;
            float4 _LingmuFireLight;
            struct Varyings { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 ws : TEXCOORD1; half4 normal : TEXCOORD2; half3 paint : TEXCOORD3; };

            Varyings Vert(Corner v)
            {
                Varyings o; o.ws = Placed(v); o.pos = TransformWorldToHClip(o.ws); o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.normal = half4(TransformObjectToWorldNormal(v.normal.xyz), ComputeFogFactor(o.pos.z));
                o.paint = v.paint.rgb * v.paint.rgb * 2;            // KitMesh stores the square root of half the multiplier
                if (_Crown > 0)                                     // no two trees are quite the same green
                {
                    float2 foot = GetObjectToWorldMatrix()._m03_m23; half a = half(frac(sin(dot(floor(foot * 8), float2(12.9898, 78.233))) * 43758.5453)), b = frac(a * 7.31h);
                    o.paint *= lerp(half3(1,1,1), half3(.92h + .20h * a, .97h + .06h * b, .88h + .22h * b), _Crown);
                }
                return o;
            }

            half4 Frag(Varyings i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                Slice(i.ws, i.pos.xy);
                half4 sheet = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                half cover = 1;
                #ifdef _CUT
                    cover = AlphaClip(sheet.a, .42h);
                #endif
                half3 paint = sheet.rgb * _BaseColor.rgb * i.paint;
                #ifdef _SLICE                                       // what the cut opens is a dim warm inside
                    if (!IS_FRONT_VFACE(face, true, false)) return half4(MixFog(paint * half3(.30h,.23h,.17h) + half3(.035h,.022h,.012h), i.normal.w), 1);
                #endif
                half3 n = normalize(i.normal.xyz);
                half wet = _LingmuWetness * smoothstep(-.1h, .7h, n.y);
                paint *= lerp(half3(1,1,1), half3(.66h,.70h,.74h), wet);
                paint *= lerp(half3(.50h,.56h,.62h), half3(1,1,1), smoothstep(-.01, .055, i.ws.y - _Damp));   // stones in the pond

                float4 at = TransformWorldToShadowCoord(i.ws + _MainLightPosition.xyz * (_Crown * .42));    // leaves close above do not darken a crown, other trees do
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    at = ComputeScreenPos(TransformWorldToHClip(i.ws));
                #endif
                Light sun = GetMainLight(at, i.ws, half4(1,1,1,1));
                half ndl = dot(n, half3(sun.direction)) * .5h + .5h;
                #ifdef _CUT
                    ndl = lerp(ndl, 1, .18h);                       // thin leaves let some of it through
                #endif
                half lit = smoothstep(.30h, .74h, ndl), deep = smoothstep(.44h, .06h, ndl), cast = smoothstep(.22h, .76h, half(sun.shadowAttenuation));
                // the lawn's two tones, pulled further apart where the form asks for it
                half3 shade = lerp(half3(.83h,.86h,.98h), half3(.66h,.69h,.83h), _Form), dark = lerp(half3(.74h,.77h,.92h), half3(.51h,.55h,.71h), _Form);
                half3 tone = lerp(lerp(shade, dark, deep * .7h), half3(1.07h,1.025h,.955h), lit);
                half3 castTone = lerp(half3(.58h,.63h,.88h), _LingmuCastTone.rgb, _LingmuLightShape.x);
                tone *= lerp(castTone, half3(1,1,1), max(cast, _LingmuCastTone.w) );
                half3 sunCol = half3(sun.color) / max(1.0h, max(half(sun.color.r), max(half(sun.color.g), half(sun.color.b))) * .9h);
                // sky from above, a little green and warmth back from the ground
                half up = n.y * .5h + .5h;
                half3 fill = SampleSH(n) * .36h * lerp(.72h, 1.12h, up) + half3(.030h,.040h,.012h) * (1 - up) * (1 - _LingmuNightTone.w);
                half3 rgb = paint * (tone * sunCol * (1 + _LingmuLightShape.w) + fill);
                half gleam = saturate(dot(n, SafeNormalize(GetWorldSpaceNormalizeViewDir(i.ws) + half3(sun.direction))));
                rgb += sunCol * (pow(gleam, 40) * .24h * wet + pow(gleam, 18) * sheet.g * _Smoothness) * lit * cast;

                if (_LingmuFireLight.w <= 0)
                {
                    #if defined(_ADDITIONAL_LIGHTS) || defined(_ADDITIONAL_LIGHTS_VERTEX)
                        uint count = GetAdditionalLightsCount();
                        for (uint k = 0; k < count; k++)
                        {
                            Light l = GetAdditionalLight(k, i.ws);
                            rgb += paint * half3(l.color) * half(l.distanceAttenuation) * smoothstep(.2h, .8h, half(dot(n, l.direction)) * .5h + .5h) * .55h;
                        }
                    #endif
                }
                rgb += paint * _Glow.rgb * (.30h + 1.1h * _NightGlow + .45h * saturate(-dot(n, half3(sun.direction))));
                half value = dot(rgb, half3(.2126h,.7152h,.0722h));
                rgb = lerp(rgb, value * _LingmuNightTone.rgb, .12h * _LingmuNightTone.w);
                half lift = max(0, _LingmuLightShape.y - .65h * value);
                rgb += lift * lerp(1, _LingmuNightTone.rgb, .5h) * i.paint;
                UNITY_BRANCH if (_LingmuFireLight.w > 0)
                {
                    float3 d = _LingmuFireLight.xyz - i.ws;
                    half falloff = 1 - smoothstep(.12, 1.0, dot(d, d) * _LingmuFireLight.w), wrap = saturate(.45h + .55h * dot(n, half3(SafeNormalize(d))));
                    half replace = .52h * _LingmuNightTone.w, weight = abs(_LingmuPoolTint.w);
                    half3 warm = lerp(_LingmuPoolTint.rgb, weight.xxx, .19h * _LingmuNightTone.w);
                    rgb += (warm * ((value + lift) * (.70h + replace + .31h * _LingmuNightTone.w)) * (.35h + .95h * wrap) - rgb * (weight * replace)) * falloff;
                }
                rgb = lerp(rgb, _Pane.rgb * (.50h + .60h * dot(i.paint, half3(.333h,.333h,.333h))), _Pane.a * _LingmuLamplight);
                rgb = lerp(rgb, half3(unity_FogColor.rgb), _Haze);
                return half4(MixFog(rgb, i.normal.w), cover);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex Shadow
            #pragma fragment Depth
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float4 Shadow(Corner v, out float2 uv : TEXCOORD0) : SV_POSITION
            {
                uv = v.uv;
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(Placed(v), TransformObjectToWorldNormal(v.normal.xyz), _LightDirection)));
            }
            half4 Depth(float4 pos : SV_POSITION, float2 uv : TEXCOORD0) : SV_Target { Cut(uv); return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex Flat
            #pragma fragment Depth
            #pragma multi_compile_local_fragment _ _SLICE _FADE
            float4 Flat(Corner v, out float2 uv : TEXCOORD0, out float3 ws : TEXCOORD1) : SV_POSITION { ws = Placed(v); uv = v.uv; return TransformWorldToHClip(ws); }
            half Depth(float4 pos : SV_POSITION, float2 uv : TEXCOORD0, float3 ws : TEXCOORD1) : SV_Target { Slice(ws, pos.xy); Cut(uv); return pos.z; }
            ENDHLSL
        }
    }
}
