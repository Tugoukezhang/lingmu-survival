Shader "Lingmu/Outdoor Ground"
{
    Properties
    {
        _Mode("Path / lantern / fire", Float) = 0
        _SplatMap("Island path mask", 2D) = "black" {}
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
            TEXTURE2D(_SplatMap); SAMPLER(sampler_SplatMap);
            struct V { float4 pos : POSITION; float2 uv : TEXCOORD0; };
            struct F { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 ws : TEXCOORD1; half fog : TEXCOORD2; };
            F Vert(V v)
            {
                F o; o.ws = TransformObjectToWorld(v.pos.xyz); o.pos = TransformWorldToHClip(o.ws);
                o.uv = v.uv; o.fog = ComputeFogFactor(o.pos.z); return o;
            }
            half4 Frag(F i) : SV_Target
            {
                half3 color; half alpha;
                if (_Mode < .5h)
                {
                    half4 mask = SAMPLE_TEXTURE2D(_SplatMap, sampler_SplatMap, i.uv);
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
