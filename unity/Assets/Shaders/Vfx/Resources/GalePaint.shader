// 12-13 (QX, battle 2.0): One premultiplied pass for painted fragments, Shuriken dust and velocity-aligned sparks.
Shader "Lingmu/Vfx/GalePaint"
{
    Properties
    {
        _MainTex ("Paint", 2D) = "white" {}
        // 12-13 (QX, battle 2.0): Batch new painted cells with existing flecks, using the same premultiplied pass.
        _Flourish ("Relay motifs", 2D) = "white" {}
        _Mist ("Painted wisps", 2D) = "white" {}
        _Plumes ("Element strokes", 2D) = "white" {}
        _Surge ("Fire and water phases", 2D) = "white" {}
        _Wakes ("Element rings", 2D) = "white" {}
        _Grain ("Mist breakup", 2D) = "gray" {}
        _Mode ("Mesh / dust / streak", Float) = 0
        _GroundY ("Arena floor", Float) = 0
        _DepthFade ("Opaque depth available", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_Mist);
            SAMPLER(sampler_Mist);
            TEXTURE2D(_Plumes);
            TEXTURE2D(_Surge);
            TEXTURE2D(_Wakes);
            TEXTURE2D(_Grain);
            SAMPLER(sampler_Grain);
            TEXTURE2D(_Flourish);
            SAMPLER(sampler_Flourish);
            CBUFFER_START(UnityPerMaterial)
                float _GroundY, _Mode, _DepthFade;
            CBUFFER_END
            struct Input
            {
                float4 pos : POSITION;
                half4 tint : COLOR;
                float2 uv : TEXCOORD0;
                half4 mask : TEXCOORD1;
            };
            struct Varyings
            {
                float4 pos : SV_POSITION;
                half4 tint : COLOR;
                float2 uv : TEXCOORD0;
                // 12-13 (QX, battle 2.0): The last component is zero on all Shuriken streams. 建议
                float4 info : TEXCOORD1;
            };

            // 12-13 (QX, battle 2.0): Shuriken needs no second UV. Only our mesh writes a bounded core energy. 建议
            Varyings Vert(Input v)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(v.pos.xyz);
                o.pos = TransformWorldToHClip(world);
                // 12-13 (QX, battle 2.0): Missing secondary UV defaults to the original LDR sheet. 建议
                half4 flags = _Mode < .5 ? saturate(v.mask) : 0;
                // The dust gradient fades as the brush breaks up, without a second particle UV channel.
                if (_Mode == 1) flags.zw = half2(1, 1 - v.tint.a);
                // A two-unit interval per painting leaves room for a normalized lifetime.
                half sheet = flags.y > .2 && flags.y < .3 ? 8 : 2 + 2 * round(flags.y * 2);
                o.info = float4(world.y - _GroundY, flags.x, -TransformWorldToView(world).z,
                    flags.z > .5h ? sheet + flags.w : flags.y);
                o.uv = _Mode > 1.5 ? (float2(1,1) + saturate(v.uv)) * .25 : v.uv;
                o.tint = v.tint;
                return o;
            }

            // 12-13 (QX, battle 2.0): Feather feet even without a depth copy. Keep every non-core texel below bloom. 建议
            half4 Frag(Varyings i) : SV_Target
            {
                // 12-13 (QX, battle 2.0): Take derivatives before the atlas branch for GLES mip stability. 建议
                float2 dx = ddx(i.uv), dy = ddy(i.uv);
                half4 tex;
                UNITY_BRANCH if (i.info.w > 7.5)
                {
                    // Independent painted rise, crest and breakup. Interpolate premultiplied colours so
                    // the transparent edges do not borrow the colour of the disappearing brush.
                    float age = i.info.w - 8;
                    bool fire = i.uv.y > .5;
                    float2 cell = float2(i.uv.x * 3, i.uv.y * 2 - (fire ? 1 : 0));
                    float2 flow = fire ? float2(.04, .95) : float2(.9, .36 - .65 * age);
                    float n = SAMPLE_TEXTURE2D_GRAD(_Grain, sampler_Grain, cell * .42 - age * flow,
                        dx * float2(1.26,.84), dy * float2(1.26,.84)).r - .30;
                    // Burn out the root while the flame tip is still forming. Water breaks
                    // at the lip first. Vary the release across the width to avoid one flat fade.
                    float exposed = fire ? 1 - cell.y : cell.y;
                    float localAge = age + (exposed - .5) * .26 * (4 * age * (1 - age));
                    float phase = clamp(localAge * 2.48 + .46 * n, 0, 2);
                    float stepIndex = min(floor(phase), 1);
                    float2 warp = (fire ? float2(.024,-.034) : float2(-.018,.032)) * (cell.y * n);
                    float2 uv = i.uv + float2(stepIndex / 3.0, 0) + warp;
                    half4 a = SAMPLE_TEXTURE2D_GRAD(_Surge, sampler_Mist, uv, dx, dy);
                    half4 b = SAMPLE_TEXTURE2D_GRAD(_Surge, sampler_Mist, uv + float2(1.0/3, 0), dx, dy);
                    half blend = smoothstep(.06,.94,phase - stepIndex);
                    half alpha = lerp(a.a,b.a,blend);
                    float2 edge = min(cell,1-cell);
                    half fade = smoothstep(.012,.048,min(edge.x,edge.y)) * (1 - smoothstep(.72,1.,age));
                    float peel = smoothstep(.38, .96, localAge);
                    fade *= smoothstep(peel - .36, peel + .09, .21 + .47 * alpha + .68 * n);
                    tex.rgb = lerp(a.rgb*a.a,b.rgb*b.a,blend) / max(.01h,alpha);
                    tex.rgb *= fire ? half3(1.15h,.80h,.58h) : half3(.67h,.99h,1.13h);
                    tex.a = saturate(alpha * (1.32h + n*.41h)) * fade;
                }
                else if (i.info.w > 1.5)
                {
                    half age = fmod(i.info.w, 2.0h);
                    UNITY_BRANCH if (i.info.w > 5.5)
                        tex = SAMPLE_TEXTURE2D_GRAD(_Wakes, sampler_Mist, i.uv, dx, dy);
                    else if (i.info.w > 3.5)
                        tex = SAMPLE_TEXTURE2D_GRAD(_Plumes, sampler_Mist, i.uv, dx, dy);
                    else
                        tex = SAMPLE_TEXTURE2D_GRAD(_Mist, sampler_Mist, i.uv, dx, dy);
                    half grain = SAMPLE_TEXTURE2D_GRAD(_Grain, sampler_Grain, i.uv * 2.4 + float2(-.18, .23) * age, 2.4 * dx, 2.4 * dy).r;
                    // Let the painted wake wash across the floor after contact. Keep the
                    // full outer motif readable at its peak, then clear it from the middle.
                    if (i.info.w > 5.5)
                    {
                        float2 cell = frac(i.uv * float2(3, 2)) - .5;
                        half radius = saturate(length(cell) * 2 + .16h * (.30h - grain));
                        half arrival = smoothstep(radius - .31h, radius + .08h, age * 4.3h);
                        half drain = smoothstep(.21h, .57h, age - .25h * radius);
                        tex.a *= (.33h + .67h * arrival) * (1 - drain * .88h);
                    }
                    half density = .47h * tex.a + .53h * grain;
                    half cut = smoothstep(.08h, 1.0h, age);
                    tex.a *= smoothstep(cut - .16h, cut + .21h, density) * (1 - smoothstep(.68h, .99h, age));
                }
                else if (i.info.w > .5)
                    tex = SAMPLE_TEXTURE2D_GRAD(_Flourish, sampler_Flourish, i.uv, dx, dy);
                else
                    tex = SAMPLE_TEXTURE2D_GRAD(_MainTex, sampler_MainTex, i.uv, dx, dy);
                half alpha = saturate(tex.a * i.tint.a) * smoothstep(0, .16, i.info.x);
                UNITY_BRANCH if (_DepthFade > .5)
                {
                    float z = SampleSceneDepth(GetNormalizedScreenSpaceUV(i.pos));
                    alpha *= saturate((LinearEyeDepth(z, _ZBufferParams) - i.info.z) * 7.0);
                }
                half3 color = saturate(tex.rgb * i.tint.rgb);
                half hot = saturate(i.info.y) * smoothstep(.56h, .94h, tex.a);
                if (i.info.w > 7.5) hot = .022h * smoothstep(.68h, .99h, tex.a) * max(color.g,color.b);
                color *= 1.0h + 23.0h * hot;
                return half4(color * alpha, alpha);
            }
            ENDHLSL
        }
    }
}
