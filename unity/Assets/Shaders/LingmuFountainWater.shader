// Translucent flowing water stream & fountain jet shader: scrolling foam streaks, Fresnel rim and sun specular
// highlights over soft semi-transparent aqua water so fountain jets read as moving water instead of solid wax.
Shader "Lingmu/FountainWater"
{
    Properties
    {
        _ShallowColor ("Water tint", Color) = (0.56, 0.88, 0.96, 0.56)
        _HighlightColor ("Foam / Specular", Color) = (0.96, 0.99, 1.0, 0.90)
        _ScrollSpeed ("Flow speed", Float) = 1.65
        _Wobble ("Wobble", Float) = 1
        // 12-06: 1 = fade in and out along v (jets, arcs); 0 = no end fade (GaleArena's wind ribbon tiles v round its ring,
        // and with the fade only the first quarter of the ring ever showed, a lone white sweep on one side)
        _EndFade ("Fade the ends along v", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "FountainWater"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor, _HighlightColor;
                float _ScrollSpeed, _Wobble, _EndFade;
            CBUFFER_END

            // 12-08 (QO): uv1.x hides the surface (the battle's wind ribbon behind edge stones); meshes without uv1 read 0, all shown
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float2 uv1 : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; float3 normalWS : TEXCOORD2; half fog : TEXCOORD3; };

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
            }

            Varyings vert(Attributes v)
            {
                Varyings o;
                // 12-06 (质感大修 2, owner: 喷泉 固定的蓝色水柱一下就穿帮)
                float3 positionOS = v.positionOS.xyz;
                float wave = sin(positionOS.y * 26.0 - _Time.y * 11.0);
                float bulge = pow(saturate(sin(positionOS.y * 7.0 - _Time.y * 6.5)), 6.0);
                positionOS.xz += float2(sin(_Time.y * 3.1), cos(_Time.y * 2.7)) * (0.006 * positionOS.y * _Wobble);
                positionOS += v.normalOS * ((0.006 * wave + 0.010 * bulge) * _Wobble);
                o.positionWS = TransformObjectToWorld(positionOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = float3(v.uv, v.uv1.x);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float t = _Time.y * _ScrollSpeed;
                float u = i.uv.x, v = i.uv.y;
                float s1 = Noise(float2(u * 10.0, v * 5.0 - t * 1.4));
                float s2 = Noise(float2(u * 20.0 + 3.1, v * 9.0 - t * 2.2));
                float streak = smoothstep(0.35, 0.75, s1 * 0.65 + s2 * 0.45);
                half3 n = normalize(i.normalWS);
                half3 viewDir = normalize(GetWorldSpaceViewDir(i.positionWS));
                Light sun = GetMainLight();
                half3 halfVec = normalize(sun.direction + viewDir);
                half spec = pow(saturate(abs(dot(n, halfVec))), 28.0) * 0.75;
                half fres = pow(1.0 - saturate(abs(dot(n, viewDir))), 1.8);
                half3 col = lerp(_ShallowColor.rgb, _HighlightColor.rgb, saturate(streak * 0.8 + fres * 0.5 + spec));
                float endFade = lerp(1.0, smoothstep(0.0, 0.12, v) * smoothstep(1.0, 0.82, v), _EndFade);
                float sideFade = sin(saturate(u) * 3.14159265);
                half a = saturate(_ShallowColor.a * 0.70 + streak * 0.25 + fres * 0.22 + spec * 0.25) * endFade * (0.45 + 0.55 * sideFade) * (1.0 - saturate(i.uv.z));
                return half4(MixFog(col, i.fog), a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
