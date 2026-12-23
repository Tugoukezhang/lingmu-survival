// 12-12 (QS, review round 10): The bank and stone bowl already supply depth in vertex red. Keep colour, foam,
// sun flecks and drop contacts in their shared forward pass without sampling the camera.
Shader "Lingmu/Water"
{
    Properties
    {
        _NormalMap ("Ripple normal map", 2D) = "bump" {}
        _Shallow ("Shallow colour", Color) = (0.3, 0.78, 0.8, 1)
        _Deep ("Deep colour", Color) = (0.07, 0.38, 0.64, 1)
        _Sky ("Reflected sky", Color) = (0.62, 0.8, 0.96, 1)
        _Foam ("Foam colour", Color) = (1, 1, 1, 1)
        _Bank ("Mirrored bank", Color) = (0.22, 0.34, 0.22, 1)
        // 12-07 建议 (GPT review "tight silver ripples: the water reads like a shiny insert"): broader, weaker ripples
        _RippleScale ("Ripple size (tiles per metre)", Float) = 0.3
        _RippleSpeed ("Ripple drift", Float) = 0.05
        _RippleStrength ("Ripple strength", Range(0, 1.5)) = 0.5
        _Rings ("Ring ripples", Range(0, 1)) = 1
        // 12-12 (QS, review round 10): Pond-only contact in world XZ, normalised age and starting radius. 建议
        [HideInInspector] _Contact ("Water contact", Vector) = (0, 0, 0, 0)
        // 12-13 (QU, review round 10): Only terrain ponds have a measured shoreline. Keep the fountain on its bowl ramp. 建议
        [HideInInspector] _InvShallowWidth ("Inverse shallow width", Float) = 0
        _Gloss ("Sun glint sharpness", Float) = 220
        _Glint ("Sun glint strength", Float) = 2.2
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-10" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Back

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            // 12-12 (QS, review round 10): One shadow comparison leaves room for the cookie and two normals.
            // Transparent water needs the light-space shadow, even with a screen-shadow renderer. 建议
            #pragma target 3.0
            #define _SURFACE_TYPE_TRANSPARENT 1
            #pragma multi_compile_fog
            #pragma multi_compile_fragment _ _LIGHT_COOKIES   // drifting cloud shadows (World/CloudShadows.cs)
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);
            // 12-12 (QT, precision round): Global paintings also reach IslandTerrain's material clone without a camera texture.
            TEXTURE2D(_LingmuSand); SAMPLER(sampler_LingmuSand);
            TEXTURE2D(_LingmuCaustics); SAMPLER(sampler_LingmuCaustics);
            // 12-13 (QV, review round 11): The bank swatch is shared with runtime expedition materials. Read the existing nearest lamp.
            TEXTURE2D(_LingmuPondTint); SAMPLER(sampler_LingmuPondTint);
            float _LingmuBedReady;
            float4 _LingmuFireLight;
            half4 _LingmuPoolTint;
            // 12-12 (QS, review round 10): Use the existing weather global and the pond's private material.
            // 12-12 (QS, review round 10): Ease the pond's daylight fill out with the existing dusk transition.
            float _LingmuWetness, _LingmuLamplight;
            CBUFFER_START(UnityPerMaterial)
                float4 _NormalMap_ST, _Contact;
                half4 _Shallow, _Deep, _Sky, _Foam, _Bank;
                // 12-13 (QU, review round 10): Fit the shoreline in the existing material constant buffer.
                float _RippleScale, _RippleSpeed, _InvShallowWidth;
                half _RippleStrength, _Rings, _Gloss, _Glint;
            CBUFFER_END

            // 12-13 (QU, review round 10): UV2 carries signed bank distance and the fixed breaker mask independently of lily and rain contacts. 建议
            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; float2 shore : TEXCOORD1; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                // 12-12 (QS, review round 10): Carry bank coverage, pond span and pad distance without a new sampler.
                half3 water : TEXCOORD1;
                // 12-13 (QV, review round 11): Interpolate the broad lamp pool and the weather-corrected dusk factor with fog.
                half3 atmosphere : TEXCOORD2;
                // 12-13 (QU, review round 10): Interpolate across the waterline before clamping. 建议
                half2 shore : TEXCOORD3;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                // 12-13 (QV, review round 11): Keep the shore stationary. A bowl has no UV2, even on batches which alias UV0 into it. 建议
                o.water = saturate(v.color.rgb);
                if (v.color.a > 0 && o.water.g == 0)
                    o.water.g = max(1.0h / 255.0h, saturate((o.water.r - .28h) / .72h));
                o.shore = 0;
                // 12-13 (QW, owner feedback): Follow the fitted shelf in metres. The bowl and unbaked discs never read UV2. 建议
                if (_InvShallowWidth > 0.0)
                    o.shore = half2(clamp(v.shore.x * _InvShallowWidth, -2.0, 2.0), saturate(v.shore.y));
                float t = _Time.y;
                o.positionWS.y += (sin(o.positionWS.x * 1.2 + t * .64) + sin(o.positionWS.z * 1.5 - t * .53))
                    * .0025 * saturate(o.water.r * 2 - .8);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                // 12-13 (QV, review round 11): Remove the rain contribution used by GameSession. Stretch the reflection past the light's ground pool. 建议
                half rain = .34h * saturate(_LingmuWetness);
                half night = saturate((_LingmuLamplight - rain) / (1.0h - rain));
                float2 toLamp = o.positionWS.xz - _LingmuFireLight.xz;
                half lamp = _LingmuFireLight.w > 0 ? saturate(1.0 - dot(toLamp, toLamp) * _LingmuFireLight.w * .36) : 0;
                o.atmosphere = half3(ComputeFogFactor(o.positionCS.z), night, lamp);
                return o;
            }

            // 12-12 (QS, review round 10): Anchor each drop for its lifetime. Even at full spread the ring fits inside
            // its cell, so there are no cut arcs and no need to visit the eight neighbouring cells. 建议
            float hash21(float2 p)
            {
                float3 q = frac(p.xyx * float3(0.1031, 0.1030, 0.0973));
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }

            // 12-12 (QS, review round 10): Vary the drop centre and skip some beats to hide the rain grid. 建议
            float rainRing(float2 p, float t, float width)
            {
                float2 grid = float2(p.x * 0.96 - p.y * 0.28, p.x * 0.28 + p.y * 0.96);
                float2 cell = floor(grid);
                float cycle = t * 1.23 + hash21(cell);
                float age = frac(cycle);
                float2 seed = cell + floor(cycle) * float2(1.37, 3.21);
                float2 offset = float2(hash21(seed + 7.1), hash21(seed + 23.5)) - 0.5;
                float dist = length(frac(grid) - 0.5 - offset * 0.48);
                float edge = abs(dist - (0.022 + 0.16 * age));
                float fade = saturate(age * 10.0) * (1.0 - age) * smoothstep(0.32, 0.52, hash21(seed + 5.7));
                return (1.0 - smoothstep(0.0, width, edge)) * fade;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float t = _Time.y;
                float2 p = i.positionWS.xz;
                // 12-13 (QV, review round 11): Trade the fine, fast pond normal for the bank mask. Keep both normal layers on the smaller bowl. 建议
                half d = saturate(i.water.r);
                half pond = step(.002h, i.water.g);
                half night = i.atmosphere.y;
                half daylight = pond * (1.0h - night);
                bool fitted = _InvShallowWidth > 0.0;
                float drift = t * _RippleSpeed * (fitted ? .36 : 1.0);
                float2 uv = p * (_RippleScale * (fitted ? .60 : 1.0));
                half2 a = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv + frac(drift * float2(.72, .32)))).xy;
                half2 b = a;
                UNITY_BRANCH if (!fitted)
                {
                    float2 fine = float2(uv.x * .8 - uv.y * .6, uv.x * .6 + uv.y * .8) * 1.73;
                    b = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, fine + frac(drift * float2(-.48, .87)))).xy;
                    b = half2(b.x * .8h + b.y * .6h, b.y * .8h - b.x * .6h);
                }
                half2 ripple = a * .66h + b * .34h;
                half2 slope = ripple * _RippleStrength * lerp(0.42h, 1.0h, smoothstep(0.28h, 0.62h, d));
                half3 n = normalize(half3(slope.x, 1, slope.y));

                // 12-12 (QS, review round 10): Keep the bed visible at the edge, soften the bank reflection and cap
                // grazing sky fill so the deep teal survives the low phone camera. 建议
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS), i.positionWS, half4(1, 1, 1, 1));
                half shadow = lerp(0.55h, 1.0h, sun.shadowAttenuation);
                half3 V = SafeNormalize(GetWorldSpaceViewDir(i.positionWS));
                half3 ambient = SampleSH(half3(0, 1, 0));
                half3 light = sun.color * shadow * (0.44h + 0.12h * saturate(dot(n, sun.direction))) + ambient * 0.48h;
                // 12-13 (QV, review round 11): Use measured metres for the shelf and the two bank crossings for the broad depth gradient. 建议
                half3 shallow = lerp(_Shallow.rgb, _Sky.rgb, .20h) + half3(.075h, .12h, .115h);
                half3 deep = lerp(_Deep.rgb, _Shallow.rgb, .14h) + .024h;
                half submerged = smoothstep(0.0h, 1.0h, i.shore.x);
                half bed;
                half3 col;
                UNITY_BRANCH if (fitted)
                {
                    half inland = smoothstep(.07h, .72h, i.water.g);
                    // 12-13 (QW, owner feedback): A lighter pale wash above the bed separates the shallows from the muted centre. 建议
                    // 12-23 (Claude, reference: clear river, koi pond): three clear stops, jade over the shelf, turquoise, deep teal. The old centre went grey.
                    half3 shelf = lerp(shallow, half3(.25h, .80h, .64h), .84h), mid = half3(.028h, .47h, .455h);
                    // 12-13 (QV, review round 11): Keep the blue centre close to the old chroma at noon and dusk. 建议
                    half3 centre = lerp(deep, half3(.006h, .205h, .315h), .94h);
                    half3 fill = lerp(light, half3(.96h, .99h, 1), .60h * daylight);
                    half sink = saturate(.30h * submerged + .70h * inland + ripple.x * .05h);
                    col = sink < .5h ? lerp(shelf, mid, sink * 2.0h) : lerp(mid, centre, sink * 2.0h - 1.0h);
                    // 12-13 (QV, review round 11): UV2.y favours real stone feet and inlets. Feather their slate wash back into the grass reflection. 建议
                    half2 tintUV = .09h + .82h * half2(i.shore.y, submerged) + ripple * .04h;
                    half3 bank = SAMPLE_TEXTURE2D(_LingmuPondTint, sampler_LingmuPondTint, tintUV).rgb;
                    col = lerp(col, bank, .10h * (1.0h - inland)) * fill;
                    bed = lerp(.36h, 1.0h, 1.0h - inland);
                }
                else
                {
                    // 12-13 (QV, review round 11): Preserve the unfitted disc and the stone bowl's own painted rim. 建议
                    half depth = smoothstep(.28h, .84h, d);
                    half bank = 1.0h - smoothstep(.30h, .47h, d + ripple.y * .045h);
                    col = lerp(lerp(shallow, deep * half3(.82h, .94h, 1.05h), depth * (.54h + .46h * depth)), _Bank.rgb, bank * .22h) * light;
                    bed = 1.0h - depth;
                    if (pond > 0.0h)
                    {
                        bed = 1.0h - smoothstep(.06h, .55h, i.water.g);
                        col = lerp(shallow, deep, smoothstep(.14h, .70h, i.water.g)) * lerp(light, half3(.96h, .99h, 1), .62h * daylight);
                    }
                }
                // 12-12 (QT, precision round): Keep the sand fixed in metres. Only the refracted sun moves, with one lookup warped by the existing ripples. 建议
                bed *= _LingmuBedReady;
                // 12-13 (QW, owner feedback): The fitted bed now lives on the actual terrain. Keep the painted surrogate only on discs. 建议
                UNITY_BRANCH if (!fitted)
                {
                    float2 floorUV = float2(p.x * 0.8 + p.y * 0.6, p.y * 0.8 - p.x * 0.6);
                    half3 sand = SAMPLE_TEXTURE2D(_LingmuSand, sampler_LingmuSand, floorUV * 0.56).rgb;
                    col = lerp(col, sand * half3(.68h, .97h, 1.12h) * light, bed * .55h);
                }
                float2 webUV = p * 0.38 + frac(t * float2(0.009, -0.006)) + ripple * 0.052h;
                half web = SAMPLE_TEXTURE2D(_LingmuCaustics, sampler_LingmuCaustics, webUV).r;
                // 12-23 (Claude): the light net of a clear pond, drawn rather than sampled: the zero lines of two bent wave fields are thin closed loops
                // about half a metre wide that swell, touch and part. The bed's ripples bend them too.
                UNITY_BRANCH if (fitted)
                {
                    float2 q = p * 4.3 + ripple * .9;
                    q += .62 * sin(q.yx * float2(.83, .71) + t * float2(.55, -.47)); q += .34 * sin(q.yx * float2(1.9, 1.63) + t * float2(-.71, .62));
                    half u = sin(q.x) + sin(q.y * .92 + 1.3), v = sin(q.x * .71 - q.y * .69 + .8) + cos(q.y * .97 + q.x * .35);
                    half wide = .13h + fwidth(q.x) * .9h;
                    half one = 1.0h - smoothstep(.02h, wide + .16h, abs(u)), two = 1.0h - smoothstep(.02h, wide + .10h, abs(v));
                    web = saturate(one * .8h + two * .55h + one * two * .7h) * saturate(1.25h - fwidth(q.x) * 1.1h);
                }
                half rays = bed * sun.shadowAttenuation * saturate(sun.color.g) * (1.0h - saturate(_LingmuLamplight + _LingmuWetness));
                // over the painted bed the net adds clear light and only in the shallows; mixing cream into the deep part greyed it
                UNITY_BRANCH if (fitted) col += half3(.17h, .25h, .17h) * (web * saturate(rays * 2.2h) * lerp(1.0h, .22h, smoothstep(.10h, .80h, i.water.g)));
                else col = lerp(col, half3(1.0h, 0.96h, 0.76h), sqrt(saturate(web)) * rays * 0.48h);
                // 12-13 (QV, review round 11): Reflect a cool sky even at night. Only the active lamp contributes a broken warm glimmer. 建议
                half grazing = 1.0h - saturate(dot(n, V));
                half3 sky = lerp(_Sky.rgb, half3(.15h, .26h, .46h), night);
                half fresnel = (fitted ? .015h : .035h) + (fitted ? .08h : .17h) * grazing * grazing * grazing + .095h * night;
                col = lerp(col, sky, fresnel);
                col += _LingmuPoolTint.rgb * (i.atmosphere.z * night * (.068h + .035h * ripple.x));

                // 12-12 (QS, review round 10): Sunward crests carry short warm highlights. Crossfade instead of
                // adding HDR specular and re-rolling screen-sized sparkles several times a second. 建议
                half wet = saturate(_LingmuWetness);
                half grey = dot(col, half3(0.30h, 0.59h, 0.11h));
                col = lerp(col, grey.xxx, 0.11h * wet);
                half3 foamTint = _Foam.rgb * saturate(light * half3(1.0h, 0.99h, 0.94h));
                // 12-13 (QV, review round 11): Leave a dim sky-coloured edge when the moon replaces the key. 建议
                foamTint = lerp(foamTint, half3(1.0h, .95h, .84h), .82h * daylight);
                foamTint = lerp(foamTint, half3(.32h, .46h, .58h), .62h * night);
                half3 H = SafeNormalize(sun.direction + V);
                half path = smoothstep(0.55h, 0.98h, saturate(dot(n, H)));
                half crest = dot(ripple, sun.direction.xz);
                half cut = clamp(_Gloss * 0.00074h, 0.10h, 0.26h);
                half glint = smoothstep(cut, cut + 0.066h, crest) * saturate(_Glint * 0.33h) * (fitted ? .35h : 1.0h);
                glint *= (0.22h + 0.78h * path) * shadow * sun.shadowAttenuation * saturate(sun.color.g) * (1.0h - wet);
                half brush = smoothstep(0.13h, 0.23h, ripple.y) * 0.045h;
                // 12-12 (QS, review round 10): Retain both scrolling layers but quiet the sun flecks on the pond. 建议
                col = lerp(col, foamTint, (brush + glint) * (1.0h - 0.35h * pond) * smoothstep(0.32h, 0.55h, d));

                // 12-13 (QV, review round 11): A quiet broken lip over a damp strip. Widen distant crests with derivatives of signed distance. 建议
                float phase = p.x * 1.12 + p.y * .73;
                half breath = sin(phase + t * (fitted ? .82 : 2.1));
                half lap = breath * .014h;
                half foam;
                if (fitted)
                {
                    half breaks = smoothstep(.18h, .76h, i.shore.y + ripple.y * .22h);
                    // 12-13 (QW, owner feedback): Keep a narrow painted lip over the translucent shallows. Stronger flecks follow the inlets. 建议
                    half edge = i.shore.x - .16h - breath * .035h + ripple.x * .085h;
                    half aa = clamp(fwidth(i.shore.x) * .5h, .012h, .12h);
                    half wash = 1.0h - smoothstep(.014h, .067h + aa, abs(edge));
                    half fleck = 1.0h - smoothstep(0.0h, .046h + aa, abs(edge - .16h + ripple.y * .095h));
                    foam = max(wash * lerp(.40h + .09h * breath, .78h, breaks), fleck * breaks * saturate(.21h + b.x * .38h));
                    col *= 1.0h - .12h * (1.0h - smoothstep(0.0h, .18h, i.shore.x));
                }
                else
                {
                    // 12-13 (QU, review round 10): Preserve the separate stone bowl's original rim and travelling lip. 建议
                    half gaps = smoothstep(-0.48h, 0.52h, sin(phase + 1.7 * sin(p.y * 1.4)) + ripple.x * 0.8h);
                    half edge = d - 0.32h - lap + ripple.x * 0.039h;
                    half aa = clamp(fwidth(d) * 0.55h, 0.004h, 0.035h);
                    half shore = 1.0h - smoothstep(0.006h, 0.027h + aa, abs(edge));
                    half lip = 1.0h - smoothstep(0.0h, 0.022h + aa, abs(edge - 0.065h - lap + ripple.y * 0.07h));
                    foam = shore * lerp(0.06h, 0.60h, gaps) + lip * gaps * saturate(0.13h + b.x * 0.65h);
                }
                if (pond > 0.0h)
                {
                    // 12-12 (QS, review round 10): Remove the interpolation error of squared distance on
                    // IslandTerrain's quarter-metre grid so the small rings stay round between vertices. 建议
                    half2 cell = frac(p * 4.0);
                    half padEdge = i.water.b - 0.4h - dot(cell, 1.0h - cell) * 0.0625h;
                    // 12-13 (QW, owner feedback): A broken arc travels out from wet cobbles and pads, then fades before it repeats. 建议
                    half age = frac(t * .57 + phase * .11);
                    half band = clamp(fwidth(padEdge) * .6h, .008h, .035h);
                    half pad = 1.0h - smoothstep(.002h, .018h + band, abs(padEdge - .012h - age * .105h - lap));
                    half pulse = smoothstep(0.0h, .15h, age) * (1.0h - smoothstep(.46h, 1.0h, age));
                    half leaf = step(.01h, i.water.b) * (1.0h - smoothstep(-.09h, .065h, padEdge));
                    col *= 1.0h - .15h * leaf;
                    foam = max(foam, pad * pulse * (.34h + ripple.y * .20h) * smoothstep(.27h, .36h, d));
                }

                // 12-12 (QS, review round 10): Widen distant rings by a pixel. Use world distances, not UVs, so
                // rain and contact circles stay planted as the camera turns. 建议
                float width = clamp(max(length(ddx(p)), length(ddy(p))) * 1.15, 0.018, 0.055);
                half rings = 0;
                if (wet > 0.0h) rings = rainRing(p, t, width) * wet * 0.58h;
                if (_Contact.w > 0.0)
                {
                    // 12-12 (QS, review round 10): Let a smaller wake trail behind the first impact. 建议
                    float age = _Contact.z;
                    float delta = length(p - _Contact.xy) - _Contact.w - age * 0.40;
                    float pulse = 1.0 - smoothstep(0.0, width * 1.4, abs(delta));
                    float echo = 1.0 - smoothstep(0.0, width, abs(delta + 0.105));
                    rings += (pulse + echo * 0.42 * smoothstep(0.28, 0.44, age)) * saturate(age * 12.0) * (1.0 - age) * 0.56;
                }
                foam = saturate(foam + rings * _Rings * smoothstep(0.29h, 0.39h, d));
                col = lerp(col, foamTint, foam);
                // 12-12 (QT, precision round): Let a little of the real bank through without the old silt or sculpted blue bowl overpowering the painted bed. 建议
                half alpha = lerp(0.50h + 0.18h * pond, 0.94h, smoothstep(0.28h, 0.73h, d));
                // 12-13 (QW, owner feedback): Expose real sand and pebbles near the bank, holding the deeper colour beyond the shelf. 建议
                alpha = fitted ? lerp(.35h, .92h, smoothstep(.15h, 1.0h, i.shore.x)) : max(alpha, .82h * bed);
                alpha += foam * .45h;
                col = MixFog(col, i.atmosphere.x);
                return half4(col, saturate(alpha));
            }
            ENDHLSL
        }
    }
    FallBack Off
}
