Shader "Lingmu/Hearth"
{
    Properties
    {
        [MainTexture] _BaseMap ("Fire ink", 2D) = "black" {}
        _Grain ("Rising grain", 2D) = "gray" {}
        _Phase ("Phase", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent"
               "IgnoreProjector"="True" "DisableBatching"="True" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off
            ZWrite Off
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_Grain); SAMPLER(sampler_Grain);
            CBUFFER_START(UnityPerMaterial)
                float _Phase;
            CBUFFER_END
            float4 _LingmuWind;
            half _LingmuLamplight;
            struct Varyings { float4 pos : SV_POSITION; float3 uv : TEXCOORD0; };

            Varyings vert(float3 p : POSITION, float2 layer : TEXCOORD0)
            {
                Varyings o;
                o.uv = float3(p.xy + .5, layer.x);
                float h = o.uv.y;
                float width = length(unity_ObjectToWorld._m00_m10_m20);
                float height = length(unity_ObjectToWorld._m01_m11_m21);
                float3 root = TransformObjectToWorld(float3(0,-.5,0));
                float3 right = UNITY_MATRIX_V[0].xyz;
                float3 up = normalize(lerp(float3(0,1,0), UNITY_MATRIX_V[1].xyz, .3));
                float t = _Time.y + _Phase + layer.x * 3.7;
                float wave = sin(8.1*h - 7.6*t + 2*p.x) + .52*sin(13.2*h - 11.2*t - 3*p.x);
                float3 world = root + (right*p.x + UNITY_MATRIX_V[2].xyz*p.z)*width;
                world += up * (height*h * (1 + wave*.083));
                world += height*h*h * (right*wave*.096 + float3(_LingmuWind.x,0,_LingmuWind.y)*.14);
                o.pos = TransformWorldToHClip(world);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = i.uv.xy;
                float tongue = i.uv.z;
                float t = _Time.y + _Phase + tongue * .71;
                // Two scales of rising turbulence. This tile is stored as sRGB with a linear mean near .30.
                float broad = SAMPLE_TEXTURE2D(_Grain, sampler_Grain, uv*float2(.13,.105) + float2(.012,-.19)*t).r - .30;
                float fine = SAMPLE_TEXTURE2D(_Grain, sampler_Grain, uv*float2(.32,.19) + float2(-.03,-.44)*t).r - .30;
                float rise = smoothstep(.04,.68,uv.y);
                float2 q = uv + float2(broad*.26 + fine*.09, fine*.15 - broad*.24) * rise;
                // FireInk is painted on black. Clamp each stroke to its own gutter.
                float2 origin = lerp(float2(.02,.17), float2(.61,.14), tongue);
                float2 span = lerp(float2(.46,.39), float2(.26,.82), tongue);
                half3 fire = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, origin + saturate(q)*span).rgb;
                // A shorter curl turns over on the other side before the main tip breaks away.
                float2 curl = float2(1.09 - uv.x + .28*fine*rise, uv.y*(1.31 + .45*broad));
                half3 back = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, origin + saturate(curl)*span).rgb;
                float alive = 1 - smoothstep(.62,.98,uv.y + rise*(.52*broad - .41*fine));
                float fade = smoothstep(0,.07,min(uv.x,1-uv.x)) * (1-smoothstep(.84,1.,uv.y));
                half3 ink = fire * alive + back * (.56 + .64*fine);
                ink *= fade * (1 + rise*(.53*broad + .31*fine));
                // 12-23 (Claude): drawn like the other effects, three flat inks from the red tip to the yellow heart. By day it covers the lawn
                // behind it (light added to a bright meadow is not seen), at night it shines.
                half heat = saturate(ink.r * 1.15h), cover = smoothstep(.07h, .34h, heat);
                half3 drawn = lerp(half3(.82h,.150h,.030h), half3(1.0h,.40h,.055h), smoothstep(.16h, .46h, heat));
                drawn = lerp(drawn, half3(1.0h,.78h,.27h), smoothstep(.50h, .86h, heat));
                return half4(drawn * cover * lerp(1.04h, 1.45h, _LingmuLamplight) + ink * half3(.34h,.22h,.10h) * _LingmuLamplight, cover * lerp(.94h, .66h, _LingmuLamplight));
            }
            ENDHLSL
        }
    }
}
