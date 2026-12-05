// 12-06 (QB-2): World/TiltShiftFeature.cs. Blurs by screen height only: sharp band around _TiltShift.x, softening over
// _TiltShift.z beyond _TiltShift.y, up to _TiltShift.w pixels (at 1080 lines). A golden-angle disc of 12 taps.
Shader "Hidden/Lingmu/TiltShift"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off Blend Off
        Pass
        {
            Name "TiltShift"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float4 _TiltShift;

            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = i.texcoord;
                half4 c = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0);
                float d = abs(uv.y - _TiltShift.x);
                float w = smoothstep(_TiltShift.y, _TiltShift.y + _TiltShift.z, d);
                if (w < 0.01) return c;
                float lines = _BlitTexture_TexelSize.w;
                float2 step = _BlitTexture_TexelSize.xy * (w * w * _TiltShift.w * lines / 1080.0);
                half4 sum = c; half n = 1;
                [unroll] for (int k = 0; k < 12; k++)
                {
                    float r = sqrt((k + 0.5) / 12.0);
                    float a = k * 2.39996323;
                    sum += SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv + float2(cos(a), sin(a)) * r * step, 0);
                    n += 1;
                }
                return sum / n;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
