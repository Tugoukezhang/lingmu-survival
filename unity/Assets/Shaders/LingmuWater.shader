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
            float _LingmuBedReady;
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
                half fog : TEXCOORD2;
                // 12-13 (QU, review round 10): Interpolate across the waterline before clamping. 建议
                half2 shore : TEXCOORD3;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                // a slow swell, none at the shore so the shoreline stays put
                float t = _Time.y;
                o.positionWS.y += (sin(o.positionWS.x * 1.7 + t * 1.3) + sin(o.positionWS.z * 2.3 - t * 1.1)) * 0.004 * saturate(v.color.r * 2 - 0.6);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                // 12-12 (QT, precision round): Expedition already stores shore span in green. For a plain pond derive it from red, reserving zero for bowls. 建议
                o.water = v.color.rgb;
                // 12-13 (QU, review round 10): Convert metres to shallow widths once per vertex.
                o.shore = half2(v.shore.x * _InvShallowWidth, v.shore.y);
                if (v.color.a > 0 && v.color.g == 0)
                    o.water.g = max(1.0h / 255.0h, (v.color.r - .28h) / .72h);
                o.fog = ComputeFogFactor(o.positionCS.z);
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
                // 12-12 (QT, precision round): Only the fountain keeps zero green after the vertex fallback. 建议
                half d = saturate(i.water.r);
                half pond = step(0.002h, i.water.g);
                half daylight = pond * (1.0h - saturate(_LingmuLamplight));
                // 12-12 (QS, review round 10): Turn the finer map and its tangent frame together. Wrap just the
                // scroll offsets so texture derivatives stay continuous on long visits. 建议
                float drift = t * _RippleSpeed;
                float2 uv = p * _RippleScale;
                float2 fine = float2(uv.x * 0.8 - uv.y * 0.6, uv.x * 0.6 + uv.y * 0.8) * 1.73;
                half2 a = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv + frac(drift * float2(0.72, 0.32)))).xy;
                half2 b = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, fine + frac(drift * float2(-0.48, 0.87)))).xy;
                b = half2(b.x * 0.8h + b.y * 0.6h, b.y * 0.8h - b.x * 0.6h);
                half2 ripple = a * 0.66h + b * 0.34h;
                half2 slope = ripple * _RippleStrength * lerp(0.42h, 1.0h, smoothstep(0.28h, 0.62h, d));
                half3 n = normalize(half3(slope.x, 1, slope.y));

                // 12-12 (QS, review round 10): Keep the bed visible at the edge, soften the bank reflection and cap
                // grazing sky fill so the deep teal survives the low phone camera. 建议
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS), i.positionWS, half4(1, 1, 1, 1));
                half shadow = lerp(0.55h, 1.0h, sun.shadowAttenuation);
                half3 V = SafeNormalize(GetWorldSpaceViewDir(i.positionWS));
                half3 ambient = SampleSH(half3(0, 1, 0));
                half3 light = sun.color * shadow * (0.44h + 0.12h * saturate(dot(n, sun.direction))) + ambient * 0.48h;
                half depth = smoothstep(0.30h, 0.89h, d);
                // 12-12 (QS, review round 10): Neutral fill keeps the dark water soft without bleaching the shallow shelf. 建议
                half3 shallow = lerp(_Shallow.rgb, _Sky.rgb, 0.20h) + half3(0.075h, 0.12h, 0.115h);
                half3 deep = lerp(_Deep.rgb, _Shallow.rgb, 0.14h) + 0.024h;
                half3 col = lerp(shallow, deep, depth * depth) * light;
                half bank = 1.0h - smoothstep(0.30h, 0.47h, d + ripple.y * 0.045h);
                col = lerp(col, _Bank.rgb * light, bank * 0.22h);
                // 12-12 (QT, precision round): Fade the sand before reaching deep teal. The bowl has its own red depth ramp. 建议
                // 12-13 (QU, review round 10): Separate the short see-through shelf from the broad pond colour gradient. 建议
                half submerged = smoothstep(0.0h, 1.0h, i.shore.x);
                half bed = 1.0h - depth;
                if (pond > 0.0h)
                {
                    half inland = smoothstep(0.14h, 0.70h, i.water.g);
                    bed = 1.0h - smoothstep(0.06h, 0.55h, i.water.g);
                    half3 centre = lerp(deep, shallow, 0.24h) + half3(0.032h, 0.056h, 0.025h);
                    half3 shelf = shallow + half3(0.156h, 0.13h, 0.106h);
                    // 12-13 (QU, review round 10): Drop the bright solid collar and lower the centre value without shifting its hue. 建议
                    if (_InvShallowWidth > 0.0)
                    {
                        bed = 1.0h - submerged;
                        shelf = shallow;
                        centre *= 0.90h;
                    }
                    half3 fill = lerp(light, half3(0.96h, 0.99h, 1.0h), 0.62h * daylight);
                    col = lerp(shelf, centre, inland) * fill;
                }
                // 12-12 (QT, precision round): Keep the sand fixed in metres. Only the refracted sun moves, with one lookup warped by the existing ripples. 建议
                bed *= _LingmuBedReady;
                float2 floorUV = float2(p.x * 0.8 + p.y * 0.6, p.y * 0.8 - p.x * 0.6);
                half3 sand = SAMPLE_TEXTURE2D(_LingmuSand, sampler_LingmuSand, floorUV * 0.56).rgb;
                col = lerp(col, sand * half3(0.68h, 0.97h, 1.12h) * light, bed * 0.55h);
                float2 webUV = p * 0.38 + frac(t * float2(0.009, -0.006)) + ripple * 0.052h;
                half web = SAMPLE_TEXTURE2D(_LingmuCaustics, sampler_LingmuCaustics, webUV).r;
                half rays = bed * sun.shadowAttenuation * saturate(sun.color.g) * (1.0h - saturate(_LingmuLamplight + _LingmuWetness));
                col = lerp(col, half3(1.0h, 0.96h, 0.76h), sqrt(saturate(web)) * rays * 0.48h);
                // 12-13 (QU, review round 10): Leave the fitted pond matte even at low viewing angles. Keep the fountain unchanged. 建议
                if (_InvShallowWidth <= 0.0)
                {
                    half grazing = 1.0h - saturate(dot(n, V));
                    half3 sky = lerp(_Sky.rgb, ambient, 0.45h) * (sun.color * 0.32h + ambient * 0.66h);
                    col = lerp(col, sky, 0.055h + 0.185h * grazing * grazing);
                }

                // 12-12 (QS, review round 10): Sunward crests carry short warm highlights. Crossfade instead of
                // adding HDR specular and re-rolling screen-sized sparkles several times a second. 建议
                half wet = saturate(_LingmuWetness);
                half grey = dot(col, half3(0.30h, 0.59h, 0.11h));
                col = lerp(col, grey.xxx, 0.11h * wet);
                half3 foamTint = _Foam.rgb * saturate(light * half3(1.0h, 0.99h, 0.94h));
                // 12-12 (QS, review round 10): Give foam and glints a common cream tint in daylight. 建议
                foamTint = lerp(foamTint, half3(1.0h, 0.95h, 0.84h), 0.82h * daylight);
                half3 H = SafeNormalize(sun.direction + V);
                half path = smoothstep(0.55h, 0.98h, saturate(dot(n, H)));
                half crest = dot(ripple, sun.direction.xz);
                half cut = clamp(_Gloss * 0.00074h, 0.10h, 0.26h);
                half glint = smoothstep(cut, cut + 0.066h, crest) * saturate(_Glint * 0.33h);
                glint *= (0.22h + 0.78h * path) * shadow * sun.shadowAttenuation * saturate(sun.color.g) * (1.0h - wet);
                half brush = smoothstep(0.13h, 0.23h, ripple.y) * 0.045h;
                // 12-12 (QS, review round 10): Retain both scrolling layers but quiet the sun flecks on the pond. 建议
                col = lerp(col, foamTint, (brush + glint) * (1.0h - 0.35h * pond) * smoothstep(0.32h, 0.55h, d));

                // 12-13 (QU, review round 10): Move the wash across the shore. Keep the foam anchored to the selected rocks and bays. 建议
                float phase = p.x * 1.12 + p.y * 0.73;
                half breath = sin(phase + t * 2.1);
                half lap = breath * 0.014h;
                half foam;
                if (_InvShallowWidth > 0.0)
                {
                    half breaks = smoothstep(0.32h, 0.68h, i.shore.y + ripple.y * 0.32h);
                    half edge = i.shore.x - 0.34h - breath * 0.09h + ripple.x * 0.42h;
                    half aa = clamp(fwidth(i.shore.x) * 0.5h, 0.02h, 0.22h);
                    half wash = 1.0h - smoothstep(0.035h, 0.24h + aa, abs(edge));
                    half fleck = 1.0h - smoothstep(0.0h, 0.13h + aa, abs(edge - 0.37h + ripple.y * 0.38h));
                    foam = breaks * (wash * 0.58h + fleck * saturate(0.10h + b.x * 0.45h));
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
                    half pad = 1.0h - smoothstep(0.004h, 0.046h, abs(padEdge - lap * 0.8h));
                    foam = max(foam, pad * (0.29h + ripple.y * 0.24h) * smoothstep(0.32h, 0.44h, d));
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
                // 12-13 (QU, review round 10): Reveal the real wet sand through gaps. Keep foam opaque enough to read at phone size. 建议
                alpha = _InvShallowWidth > 0.0 ? lerp(0.24h, alpha, submerged) : max(alpha, 0.82h * bed);
                alpha += foam * 0.45h;
                col = MixFog(col, i.fog);
                return half4(col, saturate(alpha));
            }
            ENDHLSL
        }
    }
    FallBack Off
}
