Shader "Lingmu/Outdoor Ground"
{
    Properties
    {
        _Mode("Path / lantern / fire", Float) = 0
        _SplatMap("Island path mask", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-5" "RenderType"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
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
                half _Mode;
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
                    color = half3(1.34,.64,.18);
                    alpha = falloff * falloff * (_Mode < 1.5h ? .37h * _LingmuLamplight :
                        (.17h + .22h * _LingmuLamplight) * (.94h + .06h*sin(_Time.y*5.6h)));
                }
                return half4(MixFog(color,i.fog),alpha);
            }
            ENDHLSL
        }
    }
}
