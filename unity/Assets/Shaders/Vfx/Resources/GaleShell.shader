// 12-13 (QX, battle 2.0): One curved veil per visible foe. Broken sectors disappear without leaving a second, back-facing rim.
Shader "Lingmu/Vfx/GaleShell"
{
    Properties
    {
        _Grain ("Dry gouache", 2D) = "gray" {}
        // 12-13 (QX, battle 2.0): Painted curls follow the plates. The eye centre is relative to this particular pet. 建议
        _Mist ("Cloud tile", 2D) = "white" {}
        _PlateData ("Previous, face XY, motion", Vector) = (0,0,0,1)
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
            // 12-13 (QX, battle 2.0): Curl coverage and colour come from the same atlas as the falling knots.
            TEXTURE2D(_Mist);
            SAMPLER(sampler_Mist);
            CBUFFER_START(UnityPerMaterial)
                float4 _ShellData, _PlateData;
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

            // 12-13 (QX, battle 2.0): Broad mist plates with a scalloped silhouette, thin over the actual eyes, deeper at the edge. 建议
            half4 Frag(Varyings i) : SV_Target
            {
                float2 p = i.local.xy;
                float r = length(p);
                float time = _ShellData.w;
                float2 twist = float2(p.y, -p.x);
                float2 flow = (p + twist * (.30 * r + .13 * sin(.83 * time))) * .29;
                half cloud = SAMPLE_TEXTURE2D(_Grain, sampler_Grain, flow + float2(.046, .013) * time).r;
                half tuft = SAMPLE_TEXTURE2D(_Grain, sampler_Grain, flow.yx * .55 - float2(.023, .037) * time).r;
                half fog = saturate((cloud + tuft * .62h) * 1.38h - .095h);

                // 12-13 (QX, battle 2.0): Keep seams fixed to the tiles while the painted cloud rolls slowly through each one. 建议
                float pieces = max(1.0, _ShellData.y);
                float2 q = p + float2(.055, .095);
                float angle = atan2(q.y, q.x + .00001);
                float bend = sin(r * 11.0) * .015 + .048 * r + (tuft - .33) * .036;
                float sector = frac(angle * .159155 + .486 + bend) * pieces;
                float tile = floor(sector);
                float x = frac(sector);
                float boundary = min(x, 1.0 - x) * r * (6.28318 / pieces);
                float aa = clamp(fwidth(boundary), .006, .026);
                half seam = step(1.5, pieces) * (1.0h - smoothstep(.012, .035 + aa, boundary));
                half lip = 1.0h - smoothstep(.03, .115 + aa, boundary);
                float scroll = sin(time * .78 + tile * 2.1) * .086 * _PlateData.w;
                float2 uv = saturate(float2(x + scroll + (r - .67) * .31, (r - .26) * 1.31 + .11 * (fog - .5)));
                uv = (float2(1,1) + .055 + .89 * uv) * .5;
                half4 curl = SAMPLE_TEXTURE2D_LOD(_Mist, sampler_Mist, uv, 1.0);
                half volume = saturate(.53h * fog + .54h * curl.a + .10h * sin(tile * 3.4 + 1.1));
                half fresnel = 1.0h - saturate(dot(normalize(i.sight), normalize(i.normal)));
                half edge = smoothstep(.24h, .81h, fresnel);
                // The outer mist rolls in two currents. Tile seams and the clear eye window stay put.
                float rim = .885 + .083 * volume + .032 * sin(8 * angle + 3 * r - 1.2 * time)
                    + .020 * sin(13 * angle - 2 * r + .83 * time);
                half silhouette = 1.0h - smoothstep(rim - .079, min(.997, rim + .043), r);
                half inner = 1.0h - smoothstep(.012, .086, abs(r - rim + .072));
                half eyes = smoothstep(.44, .82, length((p - _PlateData.yz) * float2(.87, .96)));
                half window = min(eyes, smoothstep(.40, .83, r));

                // 12-13 (QX, battle 2.0): The vanished plate first bruises violet, then forks and erodes into the falling puffs. 建议
                half lost = step(_ShellData.x, tile);
                half fresh = lost * (1.0h - step(_PlateData.x, tile));
                half split = smoothstep(.024, .226, _ShellData.z);
                half opening = abs(x - .5 + .092 * sin(r * 18.0) + .09 * (fog - .5));
                half gap = smoothstep(split * .52, split * .52 + .038, opening);
                half remains = (1.0h - lost) + fresh * gap * (1.0h - split * split);
                half pulse = 1.0h - smoothstep(.014, .235, _ShellData.z);
                half light = saturate(.24h * inner + .52h * lip + .31h * pulse * lip + .13h * edge);
                half3 hue = lerp(half3(.32h,.18h,.59h), half3(.76h,.60h,.98h), volume);
                hue = lerp(hue, curl.rgb, curl.a * .33h);
                hue = lerp(hue, half3(.93h,.83h,1), light);
                hue = lerp(hue, half3(.32h,.16h,.57h), seam * .94h);
                hue *= 1.0h - fresh * .44h;
                half density = .84h + .16h * saturate(_ShellData.x / pieces);
                half mantle = saturate(.20h + .54h * volume + .10h * edge + .20h * lip + .11h * inner);
                half alpha = lerp(.009h + .014h * fog, mantle * .88h, window) * silhouette * density * remains;
                return half4(hue * alpha, alpha);
            }
            ENDHLSL
        }
    }
}
