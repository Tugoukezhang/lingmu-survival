// 12-06 (质感大修 2, owner: "毛发顺滑……宠物毛发还有那个 boss 毛发一定要做好"): the fur was only painted into the texture,
// so every pet's outline was a smooth plastic shell. This is one fur SHELL: the body drawn again a little further out along
// its soft volume normal and combed downward, keeping fewer strands the further out it is (World/Fur.cs stacks several).
// - Locks come from a 3D noise on the BIND-POSE position (UV3, Editor/LingmuFurBake.cs): it never swims while
//   the rig moves and never breaks at the thousands of seams in a Tripo atlas.
// - Each strand takes the painted colour under it, darker at the root, lighter at the tip, lit like the toon body
//   (same half-Lambert, cool shadow tones, sky fill), so the fringe reads as the same plush, not a grey halo.
// - Shells show mostly at the silhouette (fresnel): faces stay clean and the outline turns soft and fluffy. A per-model
//   mask (tools/art/make_fur_masks.py) keeps fur off eyes, noses and metal.
// Transparent, no depth write, drawn after the sky (queue 2510 + shell) from the innermost shell out. No shadows.
Shader "Lingmu/FurShell"
{
    Properties
    {
        _BaseMap ("Texture", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        // 12-12 (QS, review round 10): Share the body's packed blue channel without a second lookup.
        _FurMask ("Pet mask (pile, iris, metal / ear or lid, value)", 2D) = "white" {}
        _Plush ("Pet paint", Range(0, 1)) = 0
        _Shell ("Shell (0 root .. 1 tip)", Range(0, 1)) = 0.5
        _FurLength ("Fur length (m, World/Fur.cs sets it from the model height)", Float) = 0.01
        _Density ("Locks per model height", Float) = 80
        _Comb ("Comb (tips droop)", Range(0, 1)) = 0.35
        _Inner ("Fur facing the camera", Range(0, 1)) = 0.1
        _ShadowTint ("Shadow tone (cool sky)", Color) = (0.76, 0.79, 0.96, 1)
        _DeepTint ("Fold tone", Color) = (0.62, 0.6, 0.8, 1)
        _Step ("Light / shadow edge", Range(0, 1)) = 0.44
        _Soft ("Edge softness", Range(0.02, 0.45)) = 0.12
        _Ambient ("Sky fill", Range(0, 1)) = 0.46
        // 12-12 (QQ, GPT round 8 #1): Keep cached shell materials unchanged unless a wild renderer opts in.
        _FogKeep ("Unfogged colour retained", Range(0, 1)) = 0
        _Dorsal ("Dorsal shade", Range(0, 1)) = 0
        // 12-12 (QR, review round 9): Only WildPet supplies the facing plane and contour strength.
        _WildAxis ("Wild front to back (object space)", Vector) = (0, 0, 0, 0)
        _OutlineFogKeep ("Unfogged outline retained", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Name "FurShell"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            // 12-12 (QR, review round 9): One soft shop fill matching the ground wash, using squared distance and the existing lamp clock (.04–1 fade) 建议
            float4 _LingmuShopLight, _LingmuShopTint;
            half _LingmuLamplight;
            half3 LingmuShopWash(float3 ws)
            {
                if (_LingmuShopLight.w <= 0.0 || _LingmuLamplight <= 0.0h) return half3(0, 0, 0);
                float3 d = ws - _LingmuShopLight.xyz;
                float r2 = d.x * d.x * _LingmuShopLight.w + dot(d.yz, d.yz) * _LingmuShopTint.w;
                half k = 1.0h - smoothstep(0.04, 1.0, r2);
                return half3(_LingmuShopTint.rgb) * (k * k * _LingmuLamplight);
            }
            // 12-12 (QS, review round 10): Amber bounce fades to zero with zero slope at the hearth radius, on the same lamp clock. 建议
            float4 _LingmuFireLight;
            half3 LingmuFireWash(float3 ws)
            {
                if (_LingmuFireLight.w <= 0.0 || _LingmuLamplight <= 0.0h) return half3(0, 0, 0);
                float3 d = ws - _LingmuFireLight.xyz;
                half k = saturate(1.0 - dot(d, d) * _LingmuFireLight.w);
                return half3(0.50h, 0.235h, 0.085h) * (k * k * _LingmuLamplight);
            }

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_FurMask); SAMPLER(sampler_FurMask);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST, _FurMask_ST;
                half4 _BaseColor, _ShadowTint, _DeepTint;
                float _Shell, _FurLength, _Density, _Comb;
                half _Inner, _Step, _Soft, _Ambient;
                // 12-12 (QQ, GPT round 8 #1): Append the wild controls without disturbing existing material offsets.
                half _FogKeep, _Dorsal;
                // 12-12 (QR, review round 9): Use float for the plane so imported mesh scales cancel accurately.
                float4 _WildAxis;
                half _OutlineFogKeep;
                // 12-12 (QR, review round 9): Only packed masks carry the local paint correction.
                half _Plush;
            CBUFFER_END

            // tangentOS: the volume normal (Editor/LingmuModelImport.VolumeNormals); uv3: bind-pose position in model heights
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; float2 uv : TEXCOORD0; float3 bind : TEXCOORD2; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1;
                // 12-12 (QQ, GPT round 8 #1): Share the fog interpolator with the dorsal mask to keep the mobile slot count unchanged.
                // 12-12 (QR, review round 9): Pack facing into the existing fog interpolator.
                half3 grow : TEXCOORD2; float3 bind : TEXCOORD3; half3 fogDorsal : TEXCOORD4;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                half3 n = normalize(TransformObjectToWorldNormal(v.normalOS));
                half3 vol = normalize(TransformObjectToWorldNormal(v.tangentOS.xyz) + 1e-5);
                // 12-12 (QR, review round 9): Follow the welded volume more closely so split normals don't fan out at island seams. 建议
                half3 grow = normalize(lerp(n, vol, 0.78h));
                float k = _Shell;
                ws += grow * (_FurLength * k);
                ws.y -= _FurLength * _Comb * k * k;   // combed: the tips settle downward
                o.positionWS = ws;
                o.positionCS = TransformWorldToHClip(ws);
                o.grow = vol;
                o.bind = v.bind * _Density;
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                // 12-12 (QQ, GPT round 8 #1): Match the body's soft shape using the base object normal, independent of shell growth and combing (0.30 建议 to 0.85 建议).
                o.fogDorsal.x = ComputeFogFactor(o.positionCS.z);
                o.fogDorsal.y = smoothstep(0.30h, 0.85h, TransformObjectToWorldNormal(v.normalOS).y);   // world up: pets stand upright, and their FBX meshes may keep Blender axes (12-12 review)
                // 12-12 (QR, review round 9): Sample the same unexpanded vertex for the body and every fur layer.
                o.fogDorsal.z = clamp(dot(float4(v.positionOS.xyz, 1.0), _WildAxis), -1.0, 1.0);
                return o;
            }

            float hash31(float3 p) { p = frac(p * 0.1031); p += dot(p, p.zyx + 31.32); return frac((p.x + p.y) * p.z); }

            // 12-12 (QR, review round 9): One coherent bind-space octave keeps adjacent layers on the same clump at phone scale.
            float vnoise(float3 q)
            {
                float3 c = floor(q), f = frac(q);
                f = f * f * (3.0 - 2.0 * f);
                float a = lerp(hash31(c), hash31(c + float3(1, 0, 0)), f.x);
                float b = lerp(hash31(c + float3(0, 1, 0)), hash31(c + float3(1, 1, 0)), f.x);
                float d = lerp(hash31(c + float3(0, 0, 1)), hash31(c + float3(1, 0, 1)), f.x);
                float e = lerp(hash31(c + float3(0, 1, 1)), hash31(c + float3(1, 1, 1)), f.x);
                return lerp(lerp(a, b, f.y), lerp(d, e, f.y), f.z);
            }

            half4 frag(Varyings i) : SV_Target
            {
                half k = _Shell;
                // 12-12 (QR, review round 9): Fade subpixel locks to a stable dense root. Taper tips twice, by length and by distance to a colour boundary. 建议
                float3 q = i.bind * float3(1.0, 0.58, 1.0);
                half s = lerp(vnoise(q), 0.5, smoothstep(0.22, 0.74, length(fwidth(q))));
                half4 mask = SAMPLE_TEXTURE2D(_FurMask, sampler_FurMask, i.uv);
                half a = smoothstep(0.02h, 0.45h, s + 0.20h - 0.55h * k);
                a *= mask.r * smoothstep(0.0h, 0.48h, mask.r - 0.44h * k);
                half3 n = normalize(i.grow);
                half3 v = normalize(GetWorldSpaceViewDir(i.positionWS));
                // 12-12 (QR, review round 9): Keep the face clear and soften the last few pixels of the silhouette. 建议
                half edge = 1.0h - saturate(dot(n, v));
                edge *= edge;
                a *= lerp(_Inner, 0.94h, edge) * (1.0h - 0.79h * k * k);
                clip(a - 0.01h);

                // 12-12 (QR, review round 9): Use the same pigment and mip bias as the body so neighbouring tufts stay distinct. 建议
                half3 base = SAMPLE_TEXTURE2D_BIAS(_BaseMap, sampler_BaseMap, i.uv, -0.35h * _Plush).rgb * _BaseColor.rgb;
                base *= lerp(1.0h, 0.60h + 0.80h * mask.a, _Plush) * lerp(0.96h, 1.035h, k);

                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS), i.positionWS, half4(1, 1, 1, 1));
                half ndl = dot(n, sun.direction) * 0.5h + 0.5h;
                half shade = smoothstep(_Step - _Soft, _Step + _Soft, ndl);
                half shadow = smoothstep(0.28h, 0.72h, sun.shadowAttenuation);
                half lit = shade * lerp(0.45h, 1.0h, shadow);
                half deep = smoothstep(_Step * 0.48h + _Soft, _Step * 0.48h - _Soft, ndl);
                half3 tone = lerp(lerp(_ShadowTint.rgb, _DeepTint.rgb, deep * 0.65h), half3(1.03h, 1.0h, 0.96h), lit);
                half3 sunCol = sun.color / max(1.0h, max(sun.color.r, max(sun.color.g, sun.color.b)) * 0.9h);
                half3 col = base * tone * sunCol + base * SampleSH(n) * _Ambient;
                // 12-12 (QR, review round 9): Carry the warm grazing light through the fringe without a white halo on dark coats. 建议
                half side = dot(n, sun.direction);
                // 12-12 (QS, review round 10): Reduce the root and tip sheen by a fifth. Only the upper blue range transmits light. 建议
                half nap = edge * saturate(side * 1.45h) * (0.096h + 0.176h * k);
                half ear = saturate(1.5h * mask.b - 0.5h) * _Plush;
                half through = ear * saturate(0.32h - side) * (0.38h + 0.62h * edge);
                col += sunCol * shadow * (base * half3(1.0h, 0.80h, 0.63h) * nap
                                       + half3(0.18h, 0.063h, 0.034h) * through);
                // 12-12 (QQ, GPT round 8 #1): Match the body's matte darkening (0.14 建议) and fog retention without changing strand coverage.
                // 12-12 (QR, review round 9): Warm the painted body and fur together before dorsal shading and fog.
                col += base.rgb * LingmuShopWash(i.positionWS);
                // 12-12 (QS, review round 10): Warm the coat and its painted base before fog.
                col += base.rgb * LingmuFireWash(i.positionWS);
                col *= 1.0h - 0.14h * i.fogDorsal.y * _Dorsal;
                col = lerp(MixFog(col, i.fogDorsal.x), col, _FogKeep);
                // 12-12 (QR, review round 9): Keep the ±8% cue through fog, warming only the front by 1–2% 建议
                half front = i.fogDorsal.z;
                col *= 1.0h + 0.08h * front + half3(0.01h, 0.0h, -0.02h) * max(front, 0.0h);
                // 12-12 (QR, review round 9): Feather roughly one pixel inward on rounded edges, capped at 20% shade on wild coats 建议
                half grazing = abs(dot(n, v));
                half contour = 1.0h - smoothstep(0.0h, clamp(2.0h * fwidth(grazing), 0.08h, 0.45h), grazing);
                col *= 1.0h - 0.20h * contour * _OutlineFogKeep;
                return half4(col, saturate(a));
            }
            ENDHLSL
        }
    }
    FallBack Off
}
