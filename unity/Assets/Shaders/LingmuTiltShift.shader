// 12-12 (QT, precision round): One colour pass, only the upper 15% needs neighbours. 建议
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
            // 12-12 (QT, precision round): Blit.hlsl needs vertex IDs and explicit texture LOD on GLES3. 建议
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            // 12-12 (QT, precision round): The centre sample preserves near detail. Four bilinear diagonals soften the top. 建议
            float _TiltShiftRadius;

            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = i.texcoord;
                half4 c = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0);
                // 12-12 (QT, precision round): Account for URP's projection flip without flipping the colour lookup. 建议
                float height = uv.y;
                #if UNITY_UV_STARTS_AT_TOP
                    if (_ProjectionParams.x > 0) height = 1.0 - height;
                #endif
                UNITY_BRANCH if (height <= 0.85) return c;
                // 12-12 (QT, precision round): Project the radius onto the diagonals and fade in without a hard seam. 建议
                float2 d = _BlitTexture_TexelSize.xy * (_TiltShiftRadius * 0.70710678 * _BlitTexture_TexelSize.w / 1080.0);
                half4 sum = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv + d, 0)
                          + SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv - d, 0)
                          + SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv + float2(d.x, -d.y), 0)
                          + SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv + float2(-d.x, d.y), 0);
                return lerp(c, sum * 0.25h, 0.75h * smoothstep(0.85, 1.0, height));
            }
            ENDHLSL
        }
    }
    FallBack Off
}
