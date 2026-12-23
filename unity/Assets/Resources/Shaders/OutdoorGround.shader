Shader "Lingmu/Outdoor Ground"
{
    Properties
    {
        // 12-13 (QV, review round 11): Fitted lanterns reuse the mask slot for the original glow cell.
        _Mode("Path / lantern / fire / fitted pool", Float) = 0
        _SplatMap("Island path mask or pool atlas", 2D) = "black" {}
        // 12-07: lantern pools default to .62; the dock lifts its own (dark night planks barely warmed at .62) 建议
        _Gain("Lantern gain", Float) = .62
        // 12-06 (GPT review "two yellow dabs draw attention to the dock"): lantern and coal glows light the ground under
        // them (DstColor One: the surface gets brighter and warmer) instead of laying orange paint over it
        [HideInInspector] _SrcBlend("Src blend", Float) = 5
        [HideInInspector] _DstBlend("Dst blend", Float) = 10
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-5" "RenderType"="Transparent" }
        Blend [_SrcBlend] [_DstBlend]
        ZWrite Off
        Offset -1, -1
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half _Mode, _Gain;
            CBUFFER_END
            half _LingmuWetness, _LingmuLamplight;
            // 12-13 (QU, review round 10): The selected hearth owns its ground gain, distant fires retain the existing decal.
            float4 _LingmuFireLight;
            // 12-13 (QV, review round 11): Wet daytime lamps must not trigger the night palette.
            half4 _LingmuPoolTint, _LingmuNightTone;
            TEXTURE2D(_SplatMap); SAMPLER(sampler_SplatMap);
            struct V { float4 pos : POSITION; float2 uv : TEXCOORD0; };
            struct F { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 ws : TEXCOORD1; half fog : TEXCOORD2; };
            F Vert(V v)
            {
                F o; o.ws = TransformObjectToWorld(v.pos.xyz); o.pos = TransformWorldToHClip(o.ws);
                // 12-13 (QV, review round 11): Retain the padded atlas footprint of the fitted quad in LingmuAmbientFx. 建议
                o.uv = _Mode > 2.5h ? float2(.125, .75) + (v.uv - .5) * float2(112.0 / 512.0, 112.0 / 256.0) : v.uv;
                o.fog = ComputeFogFactor(o.pos.z); return o;
            }
            half4 Frag(F i) : SV_Target
            {
                half3 color; half alpha;
                // 12-13 (QV, review round 11): Fitted pools and wet paths share one sample. Leave the coal bed and shop on their own blend modes. 建议
                if (_Mode < .5h || _Mode > 2.5h)
                {
                    half4 mask = SAMPLE_TEXTURE2D(_SplatMap, sampler_SplatMap, i.uv);
                    // 12-13 (QV, review round 11): Replace cool grass under the lamp with a peach wash. Keep dusk and the rainy daylight cutoff. 建议
                    if (_Mode > 2.5h)
                    {
                        half wetFloor = .34h * _LingmuWetness;
                        half dusk = saturate((_LingmuLamplight - wetFloor) / (1.0h - wetFloor));
                        half4 wash = lerp(half4(.20h, .13h, .062h, .08h), half4(.40h, .245h, .125h, .36h), _LingmuNightTone.w);
                        return half4(mask.rgb, 1.0h) * wash * (mask.a * dusk);
                    }
                    alpha = _LingmuWetness * smoothstep(.09h,.62h,mask.r) * (1-smoothstep(.12h,.4h,mask.b)) * .42h;
                    Light sun = GetMainLight();
                    half3 view = GetWorldSpaceNormalizeViewDir(i.ws);
                    half sheen = pow(saturate(SafeNormalize(view + sun.direction).y), 20);
                    color = sun.color * (.012h + sheen * .23h);
                }
                else
                {
                    float2 p = i.uv * 2 - 1;
                    half falloff = 1 - smoothstep(.04h,1.0h,dot(p,p));
                    half k = falloff * falloff * (_Mode < 1.5h ? _Gain * _LingmuLamplight :
                        (.24h + .30h * _LingmuLamplight) * (.94h + .06h*sin(_Time.y*5.6h)));
                    // 12-13 (QU, review round 10): Match the quad centre to the flame in XZ and fade out just that coal-bed pass. 建议
                    if (_Mode > 1.5h && _LingmuFireLight.w > 0)
                    {
                        float2 delta = TransformObjectToWorld(float3(0, 0, 0)).xz - _LingmuFireLight.xz;
                        if (dot(delta, delta) < .01) k *= 1.0h - abs(_LingmuPoolTint.w);
                    }
                    // light, not paint: added on top of the surface's own colour (blend DstColor One), faded by the fog
                    color = half3(1.45h, .80h, .30h) * k * ComputeFogIntensity(i.fog);
                    return half4(color, 1);
                }
                return half4(MixFog(color,i.fog),alpha);
            }
            ENDHLSL
        }
    }
}
