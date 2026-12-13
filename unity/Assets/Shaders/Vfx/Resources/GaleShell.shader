// 12-13 (QX, battle 2.0): One curved veil per visible foe. Broken sectors disappear without leaving a second, back-facing rim.
Shader "Lingmu/Vfx/GaleShell"
{
    Properties
    {
        _Grain ("Dry gouache", 2D) = "gray" {}
        _ShellData ("Left, total, age since crack, replay", Vector) = (0,1,1,0)
    }
    SubShader
    {
        // 12-13 (QX, battle 2.0): Dynamic batching must never bake the unit dome into world coordinates.
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_Grain);
            SAMPLER(sampler_Grain);
            CBUFFER_START(UnityPerMaterial)
                float4 _ShellData;
            CBUFFER_END
            struct Varyings
            {
                float4 p : SV_POSITION;
                float3 local : TEXCOORD0;
                float3 sight : TEXCOORD1;
                float3 normal : TEXCOORD2;
            };

            // 12-13 (QX, battle 2.0): Derive normals from the unit dome so no imported mesh channels are required.
            Varyings Vert(float3 p : POSITION)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(p);
                o.p = TransformWorldToHClip(world);
                o.sight = GetWorldSpaceViewDir(world);
                o.normal = TransformObjectToWorldNormal(p);
                o.local = p;
                return o;
            }

            // 12-13 (QX, battle 2.0): Two counter-drifting washes, an irregular porcelain seam and a clear window over the eyes. 建议
            half4 Frag(Varyings i) : SV_Target
            {
                float2 p = i.local.xy;
                float time = _ShellData.w;
                float2 twist = float2(p.y, -p.x) * dot(p,p);
                float2 flow = (p + .38 * twist) * .24;
                half mist = SAMPLE_TEXTURE2D(_Grain, sampler_Grain, flow + float2(time * .041, .5)).r;
                half veil = SAMPLE_TEXTURE2D(_Grain, sampler_Grain, flow.yx * .69 - float2(time * .03, .2)).r;
                half fresnel = 1.0h - saturate(dot(normalize(i.sight), normalize(i.normal)));
                float pieces = max(1.0, _ShellData.y);
                float2 q = p + float2(.11, .23);
                float radius = length(q);
                float chip = abs(frac(radius * 4.3) - .5) - .25;
                float sector = frac(atan2(q.y, q.x + .00001) * .159155 + .57 + chip * .073) * pieces;
                float boundary = min(frac(sector), 1.0 - frac(sector)) * radius / pieces;
                float aa = clamp(fwidth(boundary), .001, .006);
                half seam = (1.0h - smoothstep(.001, .003 + aa, boundary)) * step(1.5, pieces);
                half pulse = 1.0h - smoothstep(.02, .25, _ShellData.z);
                half swirl = saturate(mist * 1.18h + veil * .68h);
                half rim = smoothstep(.45h, .91h, fresnel);
                half window = smoothstep(.10h, .66h, fresnel);
                half light = max(rim, seam * (.26h + .74h * window));
                half3 hue = lerp(half3(.51h,.32h,.77h), half3(.88h,.78h,1), swirl);
                hue = lerp(hue, half3(1,.91h,1), saturate(light + pulse * window));
                half density = saturate(_ShellData.x / pieces);
                half alpha = (.056h + (.16h + .29h * swirl) * window + .57h * light) * (.56h + .44h * density);
                alpha = saturate(alpha + pulse * .41h * light) * step(floor(sector) + .5, _ShellData.x);
                return half4(hue * alpha, alpha);
            }
            ENDHLSL
        }
    }
}
