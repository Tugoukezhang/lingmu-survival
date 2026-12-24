// 12-13 (QW, owner feedback): Stamp painted swatches through layout coverage, independently of camera, weather and time of day. 建议
Shader "Hidden/Lingmu/MapPaint"
{
    Properties
    {
        // 12-13 (QW, owner feedback): The coverage alpha carries the cloud shadow below the floating island. 建议
        _MainTex ("Land, pond, path and halo coverage", 2D) = "black" {}
        _PaperTex ("Gouache", 2D) = "white" {}
        _Sea ("Cloud sea", 2D) = "white" {}
        _SkyBounds ("Cloud paper bounds", Vector) = (0,0,1,1)
        _Icons ("Landmarks", 2D) = "white" {}
        _Village ("Village", 2D) = "white" {}
        _Banks ("Banks", 2D) = "white" {}
        _Grid ("Layout", Vector) = (1,1,0,0)
        _Bounds ("Paper bounds", Vector) = (0,0,1,1)
        _Clear ("See-through sky", Float) = 0
    }
    SubShader
    {
        ZTest Always Cull Off ZWrite Off
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
        TEXTURE2D(_PaperTex); SAMPLER(sampler_PaperTex);
        TEXTURE2D(_Sea); SAMPLER(sampler_Sea);
        TEXTURE2D(_Icons); SAMPLER(sampler_Icons);
        TEXTURE2D(_Village); SAMPLER(sampler_Village);
        TEXTURE2D(_Banks); SAMPLER(sampler_Banks);
        CBUFFER_START(UnityPerMaterial)
            // 12-13 (QW, owner feedback): Use the same sky rectangle as the UI behind the cached map.
            float4 _Grid, _Bounds, _SkyBounds; half _Clear;
        CBUFFER_END
        struct Vertex { float3 position : POSITION; float3 uv : TEXCOORD0; };
        struct Varyings { float4 pos : SV_POSITION; float3 uv : TEXCOORD0; };

        // 12-13 (QW, owner feedback): Both the main island and the bridge islet shade the same pale cloud layer. 建议
        half3 cloudShade()
        {
            #if defined(UNITY_COLORSPACE_GAMMA)
                return half3(.63h, .74h, .85h);
            #else
                return half3(.355h, .507h, .692h);
            #endif
        }

        // 12-13 (QW, owner feedback): Mesh coordinates are texture UVs. Write directly to the target in native raster order. 建议
        Varyings vert(Vertex v)
        {
            Varyings o;
            float2 clipPos = v.position.xy * 2.0 - 1.0;
            #if UNITY_UV_STARTS_AT_TOP
                clipPos.y = -clipPos.y;
            #endif
            o.pos = float4(clipPos, .5, 1.0);
            o.uv = v.uv;
            return o;
        }
        ENDHLSL

        // 12-13 (QW, owner feedback): Render the cliff top, roads and ponds over cloud paper once. 建议
        Pass
        {
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment ground

            // 12-13 (QW, owner feedback): Reuse the mirrored paper coordinates for two half-height pigment strips. 建议
            float2 paperUV(float2 p, float pitch)
            {
                float2 folded = abs(frac(p / (2.0 * pitch)) * 2.0 - 1.0);
                folded.x = 1.0 - folded.x;
                return .006 + .488 * folded;
            }

            half3 swatch(float2 p, float2 corner, float pitch)
            {
                return SAMPLE_TEXTURE2D(_PaperTex, sampler_PaperTex, corner + paperUV(p, pitch)).rgb;
            }

            half4 ground(Varyings i) : SV_Target
            {
                float2 local = float2(i.uv.x, 1.0 - i.uv.y) * _Bounds.zw;
                float2 p = _Bounds.xy + local;
                // 12-13 (QW, owner feedback): Read the wider floating shadow with the existing layout sample. 建议
                half4 mask = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, (p + 1.0) / (_Grid.xy + 2.0));
                half3 sand = swatch(p, float2(0, 0), 9.0);
                half3 paving = swatch(p, float2(.5, 0), 6.0);
                if (_Grid.w > .5)
                    return half4(lerp(sand, paving, .52h), smoothstep(.43h, .56h, mask.r));

                // 12-13 (QW, owner feedback): Keep the brush grain and soften the meadow behind the original landmarks. 建议
                half3 grass = swatch(p, float2(0, .5), 15.0);
                grass = lerp(grass, grass.ggg, .12h) * half3(.94h, .98h, 1.07h);
                float2 skyUV = (p - _SkyBounds.xy) / _SkyBounds.zw;
                half3 sky = SAMPLE_TEXTURE2D(_Sea, sampler_Sea, float2(skyUV.x, 1.0 - skyUV.y)).rgb;
                #if defined(UNITY_COLORSPACE_GAMMA)
                    half fleck = (grass.g - .79h) * .45h + (sand.g - .88h) * .36h;
                    half2 earthValues = half2(.79h, 1.03h);
                #else
                    half fleck = (grass.g - .59h) * .26h + (sand.g - .75h) * .19h;
                    half2 earthValues = half2(.60h, 1.07h);
                #endif

                // 12-13 (QW, owner feedback): One bounded edge for both pond and sand. Switch pigments inside the opaque bank. 建议
                half grain = clamp(fleck, -.044h, .044h);
                half wet = mask.g + grain;
                float2 strip = paperUV(p, 5.0) * float2(1.0, .5) + float2(.5, .5 + .25 * step(.365h, wet));
                half3 pigment = SAMPLE_TEXTURE2D_LOD(_PaperTex, sampler_PaperTex, strip, 0).rgb;

                // 12-13 (QW, owner feedback): Three concentric ochre values and a broken turf lip describe only the exposed top edge. 建议
                half edge = mask.r + grain;
                half lip = mask.r + grain * 2.2h;
                half light = smoothstep(.40h, .45h, edge) * (1.0h - .48h * smoothstep(.52h, .57h, lip));
                half3 earth = lerp(pigment, pigment.ggg, .2h) * lerp(earthValues.x, earthValues.y, light);
                // A narrow cream edge separates the painted island from the clouds.
                half3 trim = lerp(sand, 1.0h, .55h);
                half3 land = lerp(trim, earth, smoothstep(.38h, .46h, edge));
                land = lerp(land, grass, smoothstep(.54h, .66h, lip));
                land = lerp(land, sand, smoothstep(.22h, .66h, mask.b + fleck * 1.55h));
                if (_Grid.z > .5)
                    land = lerp(land, paving, 1.0h - smoothstep(3.52, 3.74, length(p - .5 * _Grid.xy) + fleck));
                // 12-13 (QW, owner feedback): Keep a thin sand ribbon along the fitted waterline as it bends around inlets. 建议
                land = lerp(land, sand, smoothstep(.28h, .35h, wet));
                land = lerp(land, pigment, smoothstep(.38h, .44h, wet));

                half3 air = lerp(sky, cloudShade(), smoothstep(.018h, .55h, mask.a));
                half over = smoothstep(.32h, .385h, edge);
                // 12-24 (Claude): on the expedition chart the painted cloud sea of the page shows round the island. Only the island's soft shadow is laid on it. 建议
                #if defined(UNITY_COLORSPACE_GAMMA)
                    half3 deep = half3(.30h, .55h, .66h);
                #else
                    half3 deep = half3(.073h, .263h, .393h);
                #endif
                if (_Clear > .5h) return half4(lerp(deep, land, over), max(over, .46h * smoothstep(.02h, .60h, mask.a)));
                half3 ink = lerp(air, land, over);
                float2 border = min(local, _Bounds.zw - local);
                return half4(ink, smoothstep(.25, .75, min(border.x, border.y)));
            }
            ENDHLSL
        }

        // 12-13 (QW, owner feedback): Composite the illustrated miniatures and airship moorings in one ordered batch. 建议
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment sticker
            half4 sticker(Varyings i) : SV_Target
            {
                if (i.uv.z < .5) return SAMPLE_TEXTURE2D(_Icons, sampler_Icons, i.uv.xy);
                if (i.uv.z < 1.5) return SAMPLE_TEXTURE2D(_Village, sampler_Village, i.uv.xy);
                // 12-13 (QW, owner feedback): The bridge shadow quad uses UVs in units of the islet radius. 建议
                if (i.uv.z > 2.5)
                    return half4(cloudShade(), .9h * (1.0h - smoothstep(.88, 1.88, dot(i.uv.xy, i.uv.xy))));
                // 12-13 (QW, owner feedback): Tint only the pale border on the bridge islet. Leave the sticker artwork and its alpha intact. 建议
                half4 bank = SAMPLE_TEXTURE2D(_Banks, sampler_Banks, i.uv.xy);
                if (i.uv.x < .5 && i.uv.y > .5)
                {
                    float2 d = i.uv.xy - float2(.25, .75);
                    half ring = smoothstep(.036, .040, dot(d, d));
                    #if defined(UNITY_COLORSPACE_GAMMA)
                        bank.rgb *= lerp(1.0h, half3(.76h, .61h, .54h), ring * smoothstep(.29h, .45h, bank.b));
                    #else
                        bank.rgb *= lerp(1.0h, half3(.54h, .34h, .27h), ring * smoothstep(.068h, .171h, bank.b));
                    #endif
                }
                return bank;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
