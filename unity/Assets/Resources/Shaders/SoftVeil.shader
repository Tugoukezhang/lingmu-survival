// 2026-12-24 (Claude, owner: "UI 对比参考还是有小瑕疵"): the soft picture of the place behind a page (UI/PageHaze).
// Pass 0 halves a picture, pass 1 doubles it again with a round filter, pass 2 does the same and lays warm light paper over it.
Shader "Lingmu/SoftVeil"
{
    Properties
    {
        _MainTex ("Picture", 2D) = "black" {}
        _Veil ("Paper (rgb) and how much of it", Color) = (1, .945, .86, .28)
        _Calm ("Colour kept, light kept", Vector) = (.92, .95, 0, 0)
    }
    CGINCLUDE
    #include "UnityCG.cginc"
    sampler2D _MainTex; float4 _MainTex_TexelSize; half4 _Veil; half4 _Calm;
    struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
    V vert(appdata_img v) { V o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.texcoord; return o; }
    half3 At(float2 uv, float x, float y) { return tex2D(_MainTex, uv + float2(x, y) * _MainTex_TexelSize.xy).rgb; }
    half3 Tent(float2 uv)
    {
        return (4 * At(uv, 0, 0) + 2 * (At(uv, 1, 0) + At(uv, -1, 0) + At(uv, 0, 1) + At(uv, 0, -1))
            + At(uv, 1, 1) + At(uv, 1, -1) + At(uv, -1, 1) + At(uv, -1, -1)) / 16;
    }
    half4 Halve(V i) : SV_Target { return half4((At(i.uv, 1, 1) + At(i.uv, 1, -1) + At(i.uv, -1, 1) + At(i.uv, -1, -1)) * .25, 1); }
    half4 Soften(V i) : SV_Target { return half4(Tent(i.uv), 1); }
    half4 Paper(V i) : SV_Target
    {
        half3 c = Tent(i.uv);
        #ifndef UNITY_COLORSPACE_GAMMA
        c = LinearToGammaSpace(c);
        #endif
        half grey = dot(c, half3(.30, .59, .11));
        c = lerp(grey.xxx, c, _Calm.x) * _Calm.y;
        #ifndef UNITY_COLORSPACE_GAMMA
        half3 paper = LinearToGammaSpace(_Veil.rgb);
        return half4(GammaToLinearSpace(lerp(c, paper, _Veil.a)), 1);
        #else
        return half4(lerp(c, _Veil.rgb, _Veil.a), 1);
        #endif
    }
    ENDCG
    SubShader
    {
        Cull Off ZWrite Off ZTest Always Blend Off
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment Halve
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment Soften
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment Paper
            ENDCG }
    }
}
