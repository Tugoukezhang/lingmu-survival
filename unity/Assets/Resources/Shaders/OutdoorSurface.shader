Shader "Lingmu/Outdoor Surface"
{
    Properties
    {
        [MainTexture] _BaseMap("Paint", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (1,1,1,1)
        [Normal] _BumpMap("Normal", 2D) = "bump" {}
        _BumpScale("Normal scale", Float) = 1
        _Smoothness("Dry smoothness", Range(0,1)) = .2
        _Metallic("Metallic", Range(0,1)) = 0
        [HideInInspector] _Quarry("Mining rock", Float) = 0
        [HideInInspector] _Role("Surface", Float) = 0
        [HideInInspector] _ArenaTin("Battle sightline", Vector) = (0,0,0,0)
        [HideInInspector] _Foot("Foot centre", Vector) = (0,0,0,0)
        [HideInInspector] _InvSize("Inverse dimensions", Vector) = (1,1,1,0)
        [HideInInspector] _EaveBrush("Dry architectural colour", 2D) = "gray" {}
        [HideInInspector] _CoalGrain("Ember grain", 2D) = "gray" {}
        [HideInInspector] _Burning("Fire lit", Float) = 1
        [HideInInspector] _Cull("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST, _Foot, _InvSize, _ArenaTin;
            half4 _BaseColor;
            half _BumpScale, _Smoothness, _Metallic, _Role, _Burning, _Quarry;
        CBUFFER_END
        // Cut only the lantern between the camera and the moving tin. Keep its shadow and beam intact.
        void TinSight(float3 ws, float2 pixel)
        {
            UNITY_BRANCH if (_ArenaTin.w > 0)
            {
                float3 axis = _ArenaTin.xyz - _WorldSpaceCameraPos;
                float3 ray = ws - _WorldSpaceCameraPos;
                float t = dot(axis, ray) / max(.0001, dot(ray, ray));
                if (t > 1.0)
                {
                    float d = length(axis - t * ray) / _ArenaTin.w;
                    float grain = frac(52.982 * frac(dot(floor(pixel), float2(.06711, .00584))));
                    clip(d - (.77 + .48 * grain));
                }
            }
        }
        half _LingmuWetness, _LingmuLamplight;
        float4 _LingmuBeacon;
        // 12-13 (QU, review round 10): Share one cast tone, one shadow floor and the same selected light as the lawn.
        // 12-13 (QV, review round 11): Match the lawn on ground receivers without recolouring emissive glass.
        half4 _LingmuLightShape, _LingmuCastTone, _LingmuPoolTint, _LingmuNightTone;
        float4 _LingmuFireLight;
        // 12-12 (QT, precision round): Only StoneKit opts into the extra vertex paint on the same draw as its moss.
        struct Vertex { float3 pos : POSITION; float3 normal : NORMAL; float4 tangent : TANGENT; float2 uv : TEXCOORD0; half4 paint : COLOR; };
        // The imported fire contains tall, painted sheets. Fold them into the coal bed in every pass.
        // 12-12 (QT, precision round): Match the planted tips in the colour, depth and shadow passes. Roots stay below ground. 建议
        float3 SurfacePosition(Vertex v)
        {
            float3 ws = TransformObjectToWorld(v.pos);
            if (_Foot.w < 0 && v.pos.y > 0) ws.y += v.paint.a * _Foot.y;
            if (_Role > 3.5h && _Role < 4.5h)
            {
                float3 unit = (ws - _Foot.xyz) * _InvSize.xyz;
                // The rigid plume sits inside radius .264 in the C15 mesh. Leave the stone ring alone.
                float inside = 1 - smoothstep(.265, .33, length(unit.xz));
                ws.y -= max(0, unit.y - .145) * inside * .98 / _InvSize.y;
            }
            return ws;
        }
        ENDHLSL
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_local _ _NORMALMAP
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_CoalGrain);
            TEXTURE2D(_EaveBrush); SAMPLER(sampler_EaveBrush);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            struct Varyings {
                // 12-12 (QT, precision round): Carry signed height in metres alongside the original UVs. 建议
                float4 pos : SV_POSITION; float3 ws : TEXCOORD0; float3 uvHeight : TEXCOORD1;
                half3 normal : TEXCOORD2; half4 fogAndLights : TEXCOORD3;
                // 12-12 (QT, precision round): The skirt has independent matte pigment, with no extra sampler.
                half4 skirt : TEXCOORD5;
                #ifdef _NORMALMAP
                    half4 tangent : TEXCOORD4;
                #endif
            };
            Varyings Vert(Vertex v)
            {
                Varyings o;
                // 12-12 (QT, precision round): Read the individual stone pivot once per vertex. Imported props have a fitted world foot. 建议
                o.ws = SurfacePosition(v); o.pos = TransformWorldToHClip(o.ws);
                o.normal = TransformObjectToWorldNormal(v.normal);
                float footY = _Foot.w < 0 ? GetObjectToWorldMatrix()._m13 + _Foot.y : _Foot.y;
                o.uvHeight = float3(TRANSFORM_TEX(v.uv, _BaseMap), o.ws.y - footY);
                // 12-12 (QT, precision round): Imported props can have arbitrary colours. Only rock skirts carry coverage.
                o.skirt = _Foot.w < 0 ? v.paint : half4(0,0,0,0);
                o.fogAndLights = half4(ComputeFogFactor(o.pos.z), VertexLighting(o.ws, o.normal));
                #ifdef _NORMALMAP
                    o.tangent = half4(TransformObjectToWorldDir(v.tangent.xyz), v.tangent.w * GetOddNegativeScale());
                #endif
                return o;
            }
            // Glass is identified by the artist's painted colour bands, also in a linear-light project.
            half3 PaintedColor(half3 albedo)
            {
                #ifdef UNITY_COLORSPACE_GAMMA
                    return albedo;
                #else
                    return FastLinearToSRGB(saturate(albedo));
                #endif
            }
            half4 Frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                TinSight(i.ws, i.pos.xy);
                // 12-12 (QT, precision round): Fade cool contact over 28 cm from the fitted foot or individual rock pivot. Flat paving has zero weight. 建议
                half contact = abs(_Foot.w) * (1.0h - smoothstep(0.0, 0.28, i.uvHeight.z));
                half3 groundTint = lerp(half3(1,1,1), half3(.63h,.65h,.72h), contact);
                // 12-06 (QB-9, owner: "各个小屋的门都是碎的"): the Tripo houses are hollow shells with one-sided walls, so an
                // open doorway showed the grass behind the house and the door leaf looked shattered. Buildings draw both
                // sides (OutdoorFixture, Windows role): the inside of a wall is a dim, warm interior.
                if (!front)
                {
                    // 12-12 (QT, precision round): Continue the same falloff through open doorways.
                    half3 inside = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uvHeight.xy).rgb * _BaseColor.rgb;
                    return half4(MixFog((inside * half3(0.30, 0.23, 0.17) + half3(0.035, 0.022, 0.012)) * groundTint, i.fogAndLights.x), 1);
                }
                half3 n = normalize(i.normal);
                half slope = n.y;
                #ifdef _NORMALMAP
                    // 12-12 (QT, precision round): Keep the rock normal map off the small leaves and chips.
                    half3 ts = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uvHeight.xy), _BumpScale * (1 - i.skirt.a));
                    n = normalize(i.tangent.xyz * ts.x + cross(n, i.tangent.xyz) * i.tangent.w * ts.y + n * ts.z);
                #endif
                SurfaceData s = (SurfaceData)0;
                // 12-12 (QT, precision round): The main stone still uses its unmodified E2 atlas.
                s.albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uvHeight.xy).rgb * _BaseColor.rgb;
                s.albedo = lerp(s.albedo, i.skirt.rgb, i.skirt.a);
                s.smoothness = _Smoothness; s.metallic = _Metallic; s.occlusion = 1; s.alpha = 1;
                float3 unit = (i.ws - _Foot.xyz) * _InvSize.xyz;
                half pane = 0;
                if (_Role < 1.5h) // stone, pier boards
                {
                    half wet = _LingmuWetness * smoothstep(.12h, .84h, n.y);
                    s.albedo *= lerp(half3(1,1,1), half3(.63,.68,.71), wet);
                    s.smoothness = lerp(s.smoothness, .53h, wet);
                    // Two glass heads on C13, one at the end post and one hanging over the boards.
                    if (_Role > .5h && _LingmuLamplight > 0 && unit.y > .48)
                    {
                        half longArm = (1-smoothstep(.24,.30,abs(unit.z))) * smoothstep(.72,.755,unit.y) * (1-smoothstep(.845,.88,unit.y));
                        half shortArm = smoothstep(.38,.42,abs(unit.z)) * smoothstep(.48,.52,unit.y) * (1-smoothstep(.635,.675,unit.y));
                        half3 paint = PaintedColor(s.albedo);
                        half glass = smoothstep(.14h,.36h,paint.g-paint.b) * smoothstep(.23h,.52h,paint.r);
                        pane = max(longArm,shortArm) * glass;
                    }
                }
                else if (_Role < 2.5h) // C14 street lamp: retain the original metal bars across the glass
                {
                    if (_LingmuLamplight > 0 && unit.y > .625 && unit.y < .86)
                        pane = smoothstep(.625,.70,unit.y) * (1-smoothstep(.82,.86,unit.y)) * smoothstep(.18h,.57h,PaintedColor(s.albedo).g);
                }
                else if (_Role < 3.5h) // warm painted panes on vertical walls, below the eaves
                {
                    if (_LingmuLamplight > 0 && unit.y > .18 && unit.y < .56)
                    {
                        half3 paint = PaintedColor(s.albedo);
                        pane = .58h * smoothstep(.18,.30,unit.y) * (1-smoothstep(.46,.56,unit.y)) *
                            (1-smoothstep(.46h,.78h,abs(n.y))) * smoothstep(.10h,.29h,paint.g-paint.b) *
                            smoothstep(.32h,.66h,paint.g) * smoothstep(.68h,.85h,paint.g / max(.01h,paint.r));
                    }
                }
                else UNITY_BRANCH if (_Role < 4.5h)
                {
                    float radius = length(unit.xz);
                    half inward = saturate(dot(n.xz, -unit.xz / max(radius,.001)));
                    half bed = (1-smoothstep(.26,.40,radius)) * (1-smoothstep(.34,.42,unit.y));
                    // The flattened C15 flame folds several unrelated UV islands over the same spot.
                    // Paint the compressed centre in hearth space so its light never follows those triangles.
                    half grain = SAMPLE_TEXTURE2D(_CoalGrain, sampler_BaseMap, unit.xz * .78 + .5).r;
                    half coals = 1 - smoothstep(.215h,.30h,radius);
                    s.albedo = lerp(s.albedo * (1 - .64h * bed), half3(.105,.052,.027) * (.42h + grain), coals);
                    n = SafeNormalize(lerp(n,half3(0,1,0),coals * coals));
                    half flicker = .88h + .12h * sin(_Time.y * 4.3 + unit.x * 19 + unit.z * 13);
                    half heat = smoothstep(.27h,.59h,grain);
                    s.emission = (coals * (.056h + heat * .41h) * half3(1,.21,.038) +
                        inward * smoothstep(.255,.36,radius) * (1-smoothstep(.33,.47,unit.y)) * half3(.28,.077,.017)) * _Burning * flicker;
                }
                else // A03 has one painted mesh. Its glass sits between the balcony and roof.
                {
                    half glass = smoothstep(.675,.70,unit.y) * (1-smoothstep(.78,.80,unit.y))
                        * smoothstep(.55h,.78h,PaintedColor(s.albedo).g); // A03 atlas: wood green ~.46, lit panes ~.86
                    s.albedo *= lerp(1,.23h,glass * (1-_Burning));
                    s.emission = glass * _Burning * half3(2.8,1.32,.38);
                }
                s.emission += pane * _LingmuLamplight * half3(2.8,1.32,.38);
                InputData input = (InputData)0;
                input.positionWS = i.ws; input.normalWS = n; input.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.ws);
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    input.shadowCoord = ComputeScreenPos(TransformWorldToHClip(i.ws));
                #else
                    input.shadowCoord = TransformWorldToShadowCoord(i.ws);
                #endif
                input.bakedGI = SampleSH(n); input.vertexLighting = i.fogAndLights.yzw;
                input.shadowMask = half4(1,1,1,1); input.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.pos);
                half3 rgb;
                half moonPlane = 0;
                // 12-13 (QU, review round 10): Paving takes the bounded ground gain. Keep emission separate throughout.
                bool paving = _Role < .5h || (_Role > 3.5h && _Role < 4.5h);
                if (paving)
                {
                    // 12-05 (R3 review: navy stones on an orange dusk path): stones, planks and the campfire ring lie on the ground, so they
                    // light like it, with the gouache half-Lambert of Shaders/LingmuIslandTop (its tints and sky fill) and
                    // its normalised sun colour. Under PBR a low dusk sun gave them a third of the light and the cool sky
                    // fill took over.
                    Light sun = GetMainLight(input.shadowCoord, i.ws, input.shadowMask);
                    half ndl = dot(n, half3(sun.direction)) * .5h + .5h;
                    half lit = smoothstep(.24h, .68h, ndl);
                    half castLit = smoothstep(.22h, .76h, half(sun.shadowAttenuation));   // 12-06 kept half the light in cast shadows; 12-08 (QI) the island top's cool cast tone, so shadows read on paths and planks too 建议
                    half deep = smoothstep(.42h, .08h, ndl);
                    half3 tone = lerp(lerp(half3(.83h, .86h, .98h), half3(.74h, .77h, .92h), deep * .55h), half3(1.03h, 1.0h, .96h), lit);
                    // 12-13 (QU, review round 10): A step across the path must not change cast depth or capped sun strength. 建议
                    half3 castTone = lerp(half3(.58h, .63h, .88h), _LingmuCastTone.rgb, _LingmuLightShape.x);
                    tone *= lerp(castTone, half3(1, 1, 1), max(castLit, _LingmuCastTone.w));
                    half3 sunCol = half3(sun.color) / max(1.0h, max(half(sun.color.r), max(half(sun.color.g), half(sun.color.b))) * .9h);
                    rgb = s.albedo * (tone * sunCol * (1.0h + _LingmuLightShape.w) + input.bakedGI * .36h) + s.emission;
                    // wet stone keeps a soft sun sheen, as the PBR smoothness gave it
                    // The fitted rock mesh carries moss and grass in its paint channel. Leave those
                    // and the shared paving material alone when separating the planes of the stone.
                    if (_Role < .5h && _Foot.w < 0)
                    {
                        half crown = smoothstep(.46h, .77h, slope);
                        half sunward = smoothstep(.49h, .82h, ndl);
                        half lip = saturate(1.0h - abs(slope - .62h) * 5.4h) * sunward * castLit;
                        half3 planes = lerp(half3(.65h, .70h, .79h), half3(1.10h, 1.07h, 1.0h), crown);
                        planes += half3(.22h, .19h, .14h) * lip;
                        // Vertex paint covers moss as well as the skirt. Only the planted edge
                        // should fade into the ground. Keep the lichen on top in the same light.
                        half exposed = (1.0h - i.skirt.a * contact) * (1.0h - .65h * _LingmuNightTone.w);
                        // On a dry harvest rock hold the cool foot against grass, and catch skylight
                        // along the upper fracture, even in a cast shadow. Keep moss in the original wash.
                        half mineral = _Quarry * (1 - i.skirt.a) * (1 - _LingmuNightTone.w);
                        half ridge = smoothstep(.34h,.64h,slope) * (1 - smoothstep(.68h,.94h,slope));
                        planes *= 1 + mineral * lerp(half3(-.37h,-.32h,-.23h), half3(.21h,.20h,.13h), crown);
                        planes += mineral * ridge * (.22h + .40h * (1 - castLit)) * half3(.90h,1,1.07h);
                        rgb *= lerp(half3(1, 1, 1), planes, exposed);
                        // Separate the top plane from the shared night shadow floor.
                        moonPlane = _LingmuNightTone.w * (1.0h - .84h * contact) *
                            (crown * (.68h + .32h * sunward) + lip * .29h);
                    }
                    half wetSheen = _LingmuWetness * smoothstep(.12h, .84h, n.y);
                    rgb += sunCol * pow(saturate(dot(n, SafeNormalize(input.viewDirectionWS + half3(sun.direction)))), 48) * .3h * wetSheen * lit * castLit;   // 建议
                    // 12-12 (QT, precision round): Quiet the blue stone wash under moonlight, before warm camp and lantern lights. Leave grass, paving and noon untouched. 建议
                    if (_Foot.w < 0 && _LingmuLamplight > .24h)
                    {
                        half night = smoothstep(.24h, 1.0h, _LingmuLamplight) * (1.0h - i.skirt.a);
                        half value = dot(rgb, half3(.21h, .72h, .07h));
                        half3 moon = lerp(rgb, value.xxx, .44h) * half3(.84h, .78h, .67h);
                        rgb = lerp(rgb, moon, night);
                    }
                    // 12-13 (QU, review round 10): Run the legacy light path only when no selected analytic pool applies.
                    if (_LingmuFireLight.w <= 0)
                    {
                        #if defined(_ADDITIONAL_LIGHTS_VERTEX)
                            rgb += s.albedo * input.vertexLighting;
                        #endif
                        #if defined(_ADDITIONAL_LIGHTS)
                            uint count = GetAdditionalLightsCount();
                            for (uint li = 0; li < count; li++)
                            {
                                Light l = GetAdditionalLight(li, i.ws);
                                rgb += s.albedo * half3(l.color) * half(l.distanceAttenuation) * smoothstep(.25h, .75h, half(dot(n, l.direction) * .5h + .5h)) * .55h;
                            }
                        #endif
                    }
                }
                else rgb = UniversalFragmentPBR(input,s).rgb;
                // 12-13 (QU, review round 10): Dark pigment retains detail under eaves. Do not amplify windows or coals. 建议
                half3 diffuse = max(0.0h, rgb - s.emission) * groundTint;
                // Brush direction stays on the building, including at UV splits. Keep the
                // lanterns, window emission and the canvas props on their original lighting.
                UNITY_BRANCH if ((_Role > 2.5h && _Role < 3.5h && _InvSize.y > 0) || _Role > 4.5h)
                {
                    float3 p = i.ws - _Foot.xyz;
                    float2 paper = float2(p.x - .79 * p.z, p.y + .29 * p.z + .11 * p.x);
                    half dab = SAMPLE_TEXTURE2D(_EaveBrush, sampler_EaveBrush, paper * .48).r - .51h;

                    // Normal change per metre gives convex timber lips and recessed joints
                    // opposite signs. Fade small accents before they alias at map distance.
                    float3 dx = ddx(i.ws), dy = ddy(i.ws);
                    float span = dot(dx, dx) + dot(dy, dy);
                    float bend = (dot(dx, ddx(n)) + dot(dy, ddy(n))) / max(span, 1e-7);
                    half detail = 1.0h - smoothstep(.001, .012, span);
                    half ridge = smoothstep(1.6, 10.0, bend) * detail;
                    half joint = smoothstep(1.4, 8.0, -bend) * detail;
                    half sunny = smoothstep(-.18h, .74h, dot(n, GetMainLight().direction) + .55h * dab);
                    half dry = (1 - _LingmuNightTone.w) * (1 - .58h * _LingmuWetness);
                    half light = sunny * dry;
                    half up = smoothstep(-.6h, .42h, n.y);
                    half3 wash = lerp(half3(.82h, .85h, 1.04h), half3(1.12h, 1.045h, .94h), sunny);
                    diffuse *= lerp(1.0h, wash, dry);
                    diffuse *= 1 + dab * (.41h + .66h * dry) * (.42h + .58h * detail) - .22h * joint;
                    diffuse += (diffuse + .035h) * half3(.67h, .44h, .18h)
                        * (ridge * light * up * saturate(.63h + 3.2h * dab));
                }
                half diffuseY = dot(diffuse, half3(.2126h, .7152h, .0722h));
                half lift = max(0.0h, _LingmuLightShape.y - .65h * diffuseY);
                // 12-13 (QV, review round 11): Let paving share the indigo ground. Preserve the paint on upright props. 建议
                if (paving) diffuse = lerp(diffuse, diffuseY * _LingmuNightTone.rgb, .12h * _LingmuNightTone.w);   // 12-13 (QV merge review): match the ground. 建议
                diffuse += lift * lerp(1.0h, _LingmuNightTone.rgb, .50h);
                diffuse += moonPlane * half3(.032h, .049h, .074h) * groundTint;
                UNITY_BRANCH if (_LingmuFireLight.w > 0)
                {
                    float3 d = _LingmuFireLight.xyz - i.ws;
                    float r2 = dot(d, d) * _LingmuFireLight.w;
                    half falloff = 1.0h - smoothstep(.12, 1.0, r2);
                    // 12-13 (QV, review round 11): Replace the same fraction on stones and turf. Keep PBR's existing point-light path. 建议
                    if (paving)
                    {
                        half replace = .52h * _LingmuNightTone.w;
                        half weight = abs(_LingmuPoolTint.w);
                        half3 warmTint = lerp(_LingmuPoolTint.rgb, weight.xxx, .19h * _LingmuNightTone.w);
                        diffuse += (warmTint * ((diffuseY + lift) * (.625h + replace + .31h * _LingmuNightTone.w)) - diffuse * (weight * replace)) * falloff;
                    }
                    else
                    {
                        // 12-13 (QU, review round 10): PBR already receives the real point. Low substitutes wrap. Canvas and cabin also catch soft ground bounce. 建议
                        half wrap = saturate(.5h + .5h * dot(n, half3(SafeNormalize(d))));
                        half spill = _LingmuPoolTint.w < 0 ? .32h * wrap * falloff : 0.0h;
                        if (_Role > 2.5h && _Role < 3.5h)
                            spill += .35h * wrap * saturate(1.0 - .25 * r2);
                        diffuse += _LingmuPoolTint.rgb * ((diffuseY + lift) * spill);
                    }
                }
                if (_Role > .5h && _Role < 1.5h)
                {
                    half sweep = saturate(1.0 - abs(dot(i.ws.xz, _LingmuBeacon.xy) + _LingmuBeacon.z) * .11);
                    diffuse += half3(.09h, .046h, .014h) * (sweep * sweep * _LingmuBeacon.w * saturate(n.y));
                    // Darker soaked seams keep the grain legible under a wet specular highlight.
                    diffuse *= 1.0h - .21h * _LingmuWetness * saturate(1.0h - s.albedo.g * 2.5h);
                }
                return half4(MixFog(s.emission + diffuse, i.fogAndLights.x), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex Shadow
            #pragma fragment Depth
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float4 Shadow(Vertex v) : SV_POSITION
            {
                // 12-12 (QT, precision round): Cast the same grass tips as the forward pass.
                float3 ws = ApplyShadowBias(SurfacePosition(v), TransformObjectToWorldNormal(v.normal), _LightDirection);
                return ApplyShadowClamping(TransformWorldToHClip(ws));
            }
            half4 Depth() : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex DepthVertex
            #pragma fragment Depth
            // 12-12 (QT, precision round): Keep depth coverage aligned with the planted skirt.
            float4 DepthVertex(Vertex v, out float3 ws : TEXCOORD0) : SV_POSITION
            {
                ws = SurfacePosition(v);
                return TransformWorldToHClip(ws);
            }
            float Depth(float4 pos : SV_POSITION, float3 ws : TEXCOORD0) : SV_Target
            {
                TinSight(ws, pos.xy);
                return pos.z;
            }
            ENDHLSL
        }
    }
}
