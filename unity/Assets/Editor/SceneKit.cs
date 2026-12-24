// Shared pieces for building the game's scenes from code: sun and sky, cloud sea, putting a model on a tile, the player
// (rigged, with an idle ↔ walk animator), the third-person camera, colour grading, the game session and the screen,
// the runtime model library (Resources/ModelLibrary.asset) and saving scenes into the build in the right order.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Lingmu.Game;
using Lingmu.Player;
using Lingmu.UI;
using Lingmu.World;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class SceneKit
{
    public const string Props = "Assets/Art/Props/";
    public const string Chars = "Assets/Art/Characters/";
    public const string Gen = "Assets/Generated";
    public const float FrontSouth = 90;    // Tripo props face +X after import (measured from where their porches / awnings lean); turned 90° their front looks south
    public static readonly string[] BuildOrder = { "Title", "HomeIsland", "Expedition", "Town", "House" };

    public enum Fit { Width, Height }

    public static string Folder(string name) { var d = $"{Gen}/{name}"; Directory.CreateDirectory(d); return d; }

    public static Material SaveMat(Material m, string folder, string name)
    {
        var path = $"{folder}/{name}.mat";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    // ---------- light, sky, clouds ----------
    public static Light SkyAndSun(string folder, bool indoor = false)
    {
        var sun = new GameObject("Sun").AddComponent<Light>();
        sun.type = LightType.Directional; sun.color = new Color(1f, 0.93f, 0.8f); sun.intensity = indoor ? 1.1f : 1.9f; sun.shadows = LightShadows.Soft; sun.shadowStrength = 0.75f;
        sun.transform.rotation = Quaternion.Euler(indoor ? 62 : 48, -32, 0);
        var shared = EnsureSharedMaterials();
        Material sky = shared.sky;
        if (!sky)
        {
            sky = SaveMat(new Material(Shader.Find("Skybox/Procedural")), folder, "Sky");
            sky.SetFloat("_SunSize", 0.035f); sky.SetFloat("_AtmosphereThickness", 0.75f); sky.SetColor("_SkyTint", new Color(0.55f, 0.72f, 0.95f));
            sky.SetColor("_GroundColor", new Color(0.93f, 0.96f, 1f)); sky.SetFloat("_Exposure", 1.25f);
        }
        RenderSettings.skybox = sky; RenderSettings.sun = sun;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        if (indoor) { RenderSettings.ambientSkyColor = new Color(0.85f, 0.78f, 0.68f); RenderSettings.ambientEquatorColor = new Color(0.7f, 0.6f, 0.5f); RenderSettings.ambientGroundColor = new Color(0.45f, 0.36f, 0.28f); }
        else { RenderSettings.ambientSkyColor = new Color(0.72f, 0.82f, 0.95f); RenderSettings.ambientEquatorColor = new Color(0.62f, 0.72f, 0.62f); RenderSettings.ambientGroundColor = new Color(0.4f, 0.47f, 0.33f); }
        RenderSettings.fog = !indoor; RenderSettings.fogMode = FogMode.Linear; RenderSettings.fogStartDistance = 30; RenderSettings.fogEndDistance = 150; RenderSettings.fogColor = new Color(0.8f, 0.88f, 0.95f);
        return sun;
    }

    // the sea of clouds and the cloud cards around an island (Lingmu.World.Backdrop, built at runtime)
    public static void CloudSea(string folder, Vector3 centre, float islandRadius = 22)
    {
        var b = new GameObject("Backdrop").AddComponent<Backdrop>();
        b.centre = centre; b.islandRadius = islandRadius;
    }

    // ---------- shared materials (Resources/Materials): their shader variants are always in the build ----------
    public struct Shared { public Material sky; }

    public static void UpdateSharedMaterials() => EnsureSharedMaterials();

    [MenuItem("Lingmu/Update Shared Materials")]
    public static Shared EnsureSharedMaterials()
    {
        const string dir = "Assets/Resources/Materials";
        Directory.CreateDirectory(dir);
        var lit = Shader.Find("Universal Render Pipeline/Lit"); var unlit = Shader.Find("Universal Render Pipeline/Unlit");
        Texture2D Tex(string path) => AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        Material Make(string name, Shader sh, System.Action<Material> setup)
        {
            var path = $"{dir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            if (m.shader != sh) m.shader = sh;
            setup(m);
            EditorUtility.SetDirty(m);
            return m;
        }
        void Cutout(Material m) { m.SetFloat("_AlphaClip", 1); m.SetFloat("_Cutoff", 0.5f); m.EnableKeyword("_ALPHATEST_ON"); m.SetOverrideTag("RenderType", "TransparentCutout"); m.renderQueue = 2450; }
        void Transparent(Material m)
        {
            m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0); m.SetFloat("_ZWrite", 0);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.SetOverrideTag("RenderType", "Transparent"); m.renderQueue = 3000;
        }
        var topShader = Shader.Find("Lingmu/IslandTop");
        if (topShader)
            Make("IslandTop", topShader, m =>
            {
                Cutout(m);
                m.SetTexture("_GrassMap", Tex("Assets/Art/Ground/grass_base.png"));
                m.SetTexture("_GrassNormal", Tex("Assets/Art/Ground/grass_base_n.png"));
                m.SetTexture("_MeadowMap", Tex("Assets/Art/Ground/grass_meadow.png"));
                m.SetTexture("_PathMap", Tex("Assets/Art/Ground/dirt_path.png"));
                m.SetTexture("_SlotGMap", Tex("Assets/Art/Farm/soil.png"));
                m.SetTexture("_SlotGNormal", Tex("Assets/Art/Farm/soil_n.png"));
                m.SetTexture("_SandMap", Tex("Assets/Art/Ground/sand_shore.png"));
                m.SetTexture("_PlazaTex", Tex("Assets/Art/Ground/stone_plaza.png"));
                m.SetTexture("_PlazaNormal", Tex("Assets/Art/Ground/stone_plaza_n.png"));
                m.SetVector("_TileScales", new Vector4(0.25f, 1f / 4.5f, 0.4f, 0.45f));
                m.SetFloat("_SandTile", 0.4f);
                m.SetFloat("_GrassBump", 0.35f);
                m.SetFloat("_SlotGBump", 0.75f);
                m.SetFloat("_MacroMix", 0.42f);
                m.SetFloat("_MacroTint", 0.09f);
                m.SetFloat("_BlendDepth", 0.24f);
            });
        var cliffShader = Shader.Find("Lingmu/IslandCliff");
        if (cliffShader)
            Make("IslandCliff", cliffShader, m =>
            {
                m.SetTexture("_CliffRockMap", Tex("Assets/Resources/Terrain/cliff_rock.png"));
                m.SetTexture("_CliffRockNormal", Tex("Assets/Resources/Terrain/cliff_rock_n.png"));
                m.SetTexture("_CliffVergeMap", Tex("Assets/Resources/Terrain/cliff_grass_verge.png"));
                m.SetTexture("_CliffBaseMap", Tex("Assets/Resources/Terrain/cliff_base_stone.png"));
                m.SetTexture("_CliffBaseNormal", Tex("Assets/Resources/Terrain/cliff_base_stone_n.png"));
                m.SetFloat("_RockTile", 4.5f);
                m.SetFloat("_BaseScale", 0.9f);
                m.SetFloat("_VergeHeight", 0.52f);
                m.SetFloat("_RockBump", 0.85f);
                m.SetFloat("_BaseBump", 0.75f);
                m.SetFloat("_BaseStartDepth", 3.8f);
                m.SetFloat("_BaseEndDepth", 5.6f);
                m.SetFloat("_HazeStartDepth", 5.6f);
                m.SetFloat("_HazeEndDepth", 7.5f);
                m.SetColor("_HazeColor", new Color(0.72f, 0.80f, 0.89f, 1f));
                m.SetFloat("_MacroTint", 0.11f);
                // 12-06 (QB-2, lifted cool shadows): the values tuned on the material, kept here so an update does not undo them
                m.SetColor("_ShadowTint", new Color(0.76f, 0.78f, 0.92f, 1f));
                m.SetColor("_DeepTint", new Color(0.62f, 0.64f, 0.82f, 1f));
                m.SetFloat("_Ambient", 0.22f);
            });
        var seaTex = Tex("Assets/Art/Sky/cloud_sea.png");
        Make("CloudSea", unlit, m => { if (seaTex) m.SetTexture("_BaseMap", seaTex); m.SetTextureScale("_BaseMap", new Vector2(9, 9)); m.SetColor("_BaseColor", new Color(0.97f, 0.98f, 1f)); });
        var layerTex = Tex("Assets/Art/Sky/cloud_layer.png");     // separate puffs a little above the sea (tools/art/make_clouds.py)
        Make("CloudLayer", unlit, m => { Transparent(m); if (layerTex) m.SetTexture("_BaseMap", layerTex); m.SetTextureScale("_BaseMap", new Vector2(6, 6)); m.SetColor("_BaseColor", new Color(1, 1, 1, 0.85f)); });
        var puff = Tex("Assets/Art/Sky/cloud_cards.png"); var mist = Tex("Assets/Art/Sky/mist_cards.png");   // 2×2 sheets painted by the image model (prompts in tools/ai/prompts)
        Make("CloudCard", unlit, m => { Transparent(m); if (puff) m.SetTexture("_BaseMap", puff); m.SetColor("_BaseColor", new Color(1, 1, 1, 0.95f)); });
        Make("MistCard", unlit, m => { Transparent(m); if (mist) m.SetTexture("_BaseMap", mist); m.SetColor("_BaseColor", new Color(1, 1, 1, 0.9f)); });
        Make("TransparentUnlit", unlit, m => { Transparent(m); });
        var mapPaint = Shader.Find("Hidden/Lingmu/MapPaint"); if (mapPaint) Make("MapPaint", mapPaint, m => { });   // the painted map (GameUI.Map), kept in the build
        // particles (fire, embers, smoke, water): URP's particle shader, additive for light, alpha for smoke and water
        var particle = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        var fxSoft = Tex("Assets/Art/FX/fx_soft.png"); var fxFlame = Tex("Assets/Art/FX/fx_flame.png"); var fxRing = Tex("Assets/Art/FX/fx_ring.png");
        void Particle(Material m, Texture t, bool additive)
        {
            Transparent(m); m.SetFloat("_Blend", additive ? 2 : 0);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            if (t) m.SetTexture("_BaseMap", t); m.SetColor("_BaseColor", Color.white);
        }
        Make("FxFlame", particle, m => Particle(m, fxFlame, true));
        Make("FxAdd", particle, m => Particle(m, fxSoft, true));
        Make("FxAlpha", particle, m => Particle(m, fxSoft, false));
        Make("FxRing", particle, m => Particle(m, fxRing, false));
        var toonShader = Shader.Find("Lingmu/Toon");
        if (toonShader) Make("Toon", toonShader, m => { });                 // the hero and the pets (World/Toon)
        Make("LitEmissive", lit, m => { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.white); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; });
        var grassShader = Shader.Find("Lingmu/Grass");
        if (grassShader)
        {
            Material Grass(string name, string tex, float cutoff, float root, float wind, float cells = 1, float vary = 0)
                => Make(name, grassShader, m => { var t = Tex(tex); if (t) m.SetTexture("_BaseMap", t); m.SetFloat("_Cutoff", cutoff); m.SetFloat("_RootShade", root); m.SetFloat("_Wind", wind); m.SetFloat("_Cells", cells); m.SetFloat("_Vary", vary); m.enableInstancing = true; });
            // grass and flowers painted by the image model (tools/ai/prompts, cut with tools/art/sprite_sheet.py): four tuft shapes in one sheet
            var tufts = Grass("Grass", "Assets/Art/Ground/grass_tufts.png", 0.45f, 0.6f, 0.07f, 2, 1);
            tufts.SetColor("_Color", new Color(0.86f, 0.9f, 0.78f));       // the painted tufts are a bright lime: calm them to the ground's greens
            tufts.SetFloat("_RootFray", 0.16f);   // 12-06 建议: ragged roots that melt into the ground
            // 11-28: the dense lawn (World/GrassField): camera-facing cards cut from a GPT-painted gouache strip of blades,
            // swaying with the field-wide gusts and lightening under them
            var lawn = Grass("GrassLawn", "Assets/Art/Ground/grass_lawn.png", 0.5f, 0.68f, 0.035f, 1, 0.8f);
            lawn.SetFloat("_Billboard", 1); lawn.SetFloat("_Bury", 0.5f); lawn.SetFloat("_Strip", 0.26f); lawn.SetFloat("_Gust", 0.07f); lawn.SetFloat("_GustSheen", 0.22f);
            lawn.SetColor("_Color", new Color(0.9f, 0.94f, 0.84f));
            lawn.SetFloat("_RootFray", 0.24f);   // 12-06 建议: no straight-bottomed bands where the cards meet the ground
            // 12-07 (GPT review "dark conical reeds, the pond looks fenced in"): the pond beds get their own painted sheet -
            // reeds, cattails, a flag iris and a rush (Antigravity wrote the prompt, gpt-image painted it); 建议 values
            var reed = Grass("Reed", "Assets/Art/Ground/reeds.png", 0.45f, 0.5f, 0.07f, 2, 0.45f);
            reed.SetColor("_Color", new Color(0.95f, 0.97f, 0.9f));
            Grass("FlowerDaisy", "Assets/Art/Ground/flower_daisy.png", 0.5f, 1f, 0.03f, 1, 0.3f);
            Grass("FlowerYellow", "Assets/Art/Ground/flower_yellow.png", 0.5f, 1f, 0.03f, 1, 0.3f);
            Grass("FlowerBlue", "Assets/Art/Ground/flower_blue.png", 0.5f, 1f, 0.03f, 1, 0.3f);
            Grass("FlowerPink", "Assets/Art/Ground/flower_pink.png", 0.5f, 1f, 0.03f, 1, 0.3f);
            Grass("LilyPad", "Assets/Art/Ground/lily_pad.png", 0.42f, 1f, 0.012f, 1, 0.08f);
            // farm crops (tools/art/make_farm.py): leaves sway like the grass
            Grass("CropLeaf", "Assets/Art/Farm/leaf.png", 0.45f, 0.8f, 0.05f);
            Grass("CropLeafThin", "Assets/Art/Farm/leaf_thin.png", 0.45f, 0.75f, 0.06f);
            Grass("CropHead", "Assets/Art/Farm/sunflower.png", 0.4f, 1f, 0.015f);
            Grass("CropEar", "Assets/Art/Farm/wheat_ear.png", 0.4f, 0.85f, 0.05f);
        }
        var soil = Tex("Assets/Art/Farm/soil.png"); var soilN = Tex("Assets/Art/Farm/soil_n.png");
        Make("SoilDry", lit, m => { if (soil) m.SetTexture("_BaseMap", soil); if (soilN) { m.SetTexture("_BumpMap", soilN); m.SetFloat("_BumpScale", 0.85f); m.EnableKeyword("_NORMALMAP"); } m.SetFloat("_Smoothness", 0.06f); m.SetColor("_BaseColor", Color.white); });
        Make("SoilWet", lit, m => { if (soil) m.SetTexture("_BaseMap", soil); if (soilN) { m.SetTexture("_BumpMap", soilN); m.SetFloat("_BumpScale", 0.65f); m.EnableKeyword("_NORMALMAP"); } m.SetFloat("_Smoothness", 0.24f); m.SetColor("_BaseColor", new Color(0.72f, 0.66f, 0.62f)); });
        Make("Produce", lit, m => { m.SetFloat("_Smoothness", 0.35f); m.SetColor("_BaseColor", Color.white); m.enableInstancing = true; });
        var stoneTex = Tex("Assets/Art/Stone/stone.png"); var stoneN = Tex("Assets/Art/Stone/stone_n.png");     // StoneKit rocks (tools/art/make_stone.py)
        Make("Stone", lit, m => { if (stoneTex) m.SetTexture("_BaseMap", stoneTex); if (stoneN) { m.SetTexture("_BumpMap", stoneN); m.SetFloat("_BumpScale", 1.2f); m.EnableKeyword("_NORMALMAP"); } m.SetFloat("_Smoothness", 0.12f); m.SetColor("_BaseColor", Color.white); m.enableInstancing = true; });
        void Glow(Material m, Color c, Color e) { m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", 0.85f); m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", e); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; m.enableInstancing = true; }
        Make("Crystal", lit, m => Glow(m, new Color(0.55f, 0.85f, 0.95f), new Color(0.15f, 0.45f, 0.55f)));
        Make("CrystalRare", lit, m => Glow(m, new Color(0.75f, 0.6f, 1f), new Color(0.4f, 0.25f, 0.7f)));
        var waterShader = Shader.Find("Lingmu/Water"); var waterN = Tex("Assets/Art/Water/water_normal.png");   // pond surface (tools/art/make_water.py)
        if (waterShader) Make("Water", waterShader, m =>
        {
            if (waterN) m.SetTexture("_NormalMap", waterN);
            // 12-06 (QB-10, sunk ponds): the colours tuned on the material, kept here so an update does not undo them
            m.SetColor("_Shallow", new Color(0.36f, 0.66f, 0.60f)); m.SetColor("_Deep", new Color(0.07f, 0.27f, 0.36f)); m.SetColor("_Sky", new Color(0.66f, 0.80f, 0.92f));
        });
        var skyShader = Shader.Find("Lingmu/Sky");
        Material sky = null;
        if (skyShader)
            sky = Make("SkyDay", skyShader, m =>
            {
                m.SetColor("_Zenith", new Color(0.10f, 0.42f, 0.88f, 1f));
                if (m.HasProperty("_MidSky")) m.SetColor("_MidSky", new Color(0.30f, 0.69f, 0.95f, 1f));
                m.SetColor("_Horizon", new Color(0.82f, 0.93f, 0.99f, 1f));
                m.SetColor("_Below", new Color(0.88f, 0.94f, 0.99f, 1f));
                m.SetColor("_Warm", new Color(1f, 0.95f, 0.83f, 1f));
                m.SetFloat("_SunGlow", 0.62f);
                m.SetFloat("_Exposure", 1.04f);
                m.SetColor("_Tint", new Color(0.5f, 0.5f, 0.5f, 0.5f));
            });
        AssetDatabase.SaveAssets();
        return new Shared { sky = sky };
    }

    // turns the panorama so its cloud banks and floating islands are in front of the starting camera (looking north)
    public const float SkyRotation = 180;

    // ---------- models ----------
    public static GameObject Asset(string folder) => AssetDatabase.LoadAssetAtPath<GameObject>($"{folder}/{Path.GetFileName(folder)}.fbx");

    // a model on a tile (tile centre, web coordinates), scaled so its width or height is `size` metres, standing on the ground
    public static GameObject Place(Transform parent, string folder, float tx, float ty, float size, Fit fit, float yaw)
    {
        var asset = Asset(folder);
        if (!asset) { Debug.LogWarning("[Lingmu] missing model " + folder); var miss = new GameObject("missing " + folder); miss.transform.SetParent(parent, false); return miss; }
        var g = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
        g.transform.rotation = Quaternion.Euler(0, yaw, 0) * g.transform.rotation;      // keep whatever turn the import gave it
        var b = Bounds(g);
        float now = fit == Fit.Height ? b.size.y : Mathf.Max(b.size.x, b.size.z);
        g.transform.localScale *= size / Mathf.Max(now, 1e-4f);
        b = Bounds(g);
        var at = HomeIslandLayout.TileToWorld(tx, ty);
        float sink = folder.Contains("C38-C40_tree_round") ? -0.052f * size : 0f;   // sink the round tree's flat root disc below the grass
        g.transform.position += new Vector3(at.x - b.center.x, -b.min.y + sink, at.z - b.center.z);
        if (!folder.StartsWith(Chars) && !folder.Contains("C05_airship") && !folder.Contains("C13_dock"))
            ContactShadow.AddStatic(g, folder.Contains("tree") ? 0.36f : 0.86f);
        else if (folder.StartsWith(Chars) && !folder.Contains("A01_player"))
            ContactShadow.Add(g);
        return g;
    }

    // flames, embers, smoke and a flickering light on a campfire model (its bed is about a fifth of the way up)
    public static FxEmitter AddFire(GameObject campfire, bool light = true)
    {
        var b = Bounds(campfire);
        var fx = new GameObject("fire").AddComponent<FxEmitter>(); fx.transform.SetParent(campfire.transform, true);
        fx.transform.position = new Vector3(b.center.x, b.min.y + 0.22f * b.size.y, b.center.z);
        fx.kind = "fire"; fx.size = 0.55f * b.size.y; fx.addLight = light;
        return fx;
    }

    // visible size, also for skinned characters
    public static Bounds Bounds(GameObject g)
    {
        bool any = false; var bb = new Bounds();
        void Add(Vector3 p) { if (!any) { bb = new Bounds(p, Vector3.zero); any = true; } else bb.Encapsulate(p); }
        foreach (var mf in g.GetComponentsInChildren<MeshFilter>()) if (mf.sharedMesh) foreach (var v in mf.sharedMesh.vertices) Add(mf.transform.TransformPoint(v));
        foreach (var s in g.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (!s.sharedMesh) continue;
            var m = new Mesh(); s.BakeMesh(m, true);
            foreach (var v in m.vertices) Add(s.transform.TransformPoint(v));
            Object.DestroyImmediate(m);
        }
        return bb;
    }

    // ---------- animation ----------
    // idle ↔ walk on the "Speed" parameter (PlayerMover / WildPet set it). Pets with only a run clip: slow run as idle.
    public static RuntimeAnimatorController Locomotion(string folder)
    {
        var fbx = $"{folder}/{Path.GetFileName(folder)}.fbx";
        var clips = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")).ToList();
        if (clips.Count == 0) return null;
        // 12-13 (QX-H, characters): Validate the motion file before deleting the old controller.
        bool hero = folder == Chars + "H01_hero";
        var gait = hero ? HeroGait() : null;
        var path = $"{Folder("Animators")}/{Path.GetFileName(folder)}.controller";
        AssetDatabase.DeleteAsset(path);
        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
        if (folder == Chars + "B01_fog_guardian")
        {
            // Preserve all eight Generic takes, including the two distinct resting poses.
            var poses = ctrl.layers[0].stateMachine;
            foreach (var clip in clips)
            {
                var pose = poses.AddState(clip.name); pose.motion = clip;
                if (clip.name == "hover") poses.defaultState = pose;
            }
            return ctrl;
        }
        AnimationClip Find(params string[] keys) => clips.FirstOrDefault(c => keys.Any(k => c.name.ToLowerInvariant().Contains(k)));
        var walk = Find("walk") ?? Find("run", "跑") ?? clips[0];
        var run = Find("run", "跑");
        var trot = clips.FirstOrDefault(c => c.name == "trot");
        // 12-13 (QW, owner feedback): Keep dizzy_idle and look_around out of the pet's default Move slot regardless of FBX subasset order. 建议
        var idle = folder.StartsWith(Chars + "P0", System.StringComparison.Ordinal)
            ? clips.FirstOrDefault(c => c.name == "idle") ?? Find("idle", "breath", "look")
            : Find("idle", "breath", "look");
        ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
        // 12-13 (QX-H, characters): Route humanoid IK to CharacterLife and keep original clip identity for the action filter. 建议
        if (hero)
        {
            idle = clips.Single(c => c.name == "idle");
            // 12-24 (Claude): the motion file has a stand of its own and the performances of tools/acting/people_clips.py
            var more = HeroMore(); idle = more.FirstOrDefault(c => c.name == "idle") ?? idle; clips.AddRange(more.Where(c => c.name != "idle"));
            var layers = ctrl.layers;
            layers[0].iKPass = true;
            ctrl.layers = layers;
        }
        var state = ctrl.CreateBlendTreeInController("Move", out var tree);
        state.iKOnFeet = !hero;
        tree.blendParameter = "Speed"; tree.useAutomaticThresholds = false;
        if (gait != null) SetGait(tree, idle, gait);
        else
        {
            tree.AddChild(idle ?? walk, 0);
            tree.AddChild(walk, 1);
            if (trot) tree.AddChild(trot, 1.5f);
            if (run != null && run != walk) tree.AddChild(run, 2);          // Speed 2: fleeing / charging pets
        }
        if (idle == null) { var ch = tree.children; ch[0].timeScale = 0.12f; tree.children = ch; }
        // action clips (chop, pick_up, water, hit …): a state each, named after the clip, played by PlayerMover.PlayAction /
        // CrossFade; one-shot clips go back to Move by themselves
        var sm = ctrl.layers[0].stateMachine;
        foreach (var c in clips)
        {
            if (c == walk || c == trot || c == run || c == idle || sm.states.Any(s => s.state.name == c.name)) continue;
            AddAct(sm, state, c, folder.StartsWith(Chars + "P0", System.StringComparison.Ordinal));
        }
        return ctrl;
    }

    static void AddAct(AnimatorStateMachine sm, AnimatorState move, AnimationClip c, bool pet)
    {
        var st = sm.AddState(c.name); st.motion = c; st.iKOnFeet = true;   // humanoids keep their feet planted
        if (!pet) Standing(st);
        // 12-13 (QX-A r3): Seated takes are released by GaleTin, never by the standing Move transition.
        if (c.isLooping || pet && (c.name == "tin_tuck" || c.name == "tin_pop")) return;
        var back = st.AddTransition(move); back.hasExitTime = true; back.exitTime = 0.95f; back.duration = 0.2f;
        // 12-13 (QW, owner feedback): Pet return fades last the same number of seconds for very short and long actions. 建议
        if (pet) { back.hasFixedDuration = true; back.duration = .12f; }
    }

    // 12-24 (Claude): a performance on the spot: the boots keep their ground and CharacterLife goes on working (World/Performance.cs)
    static void Standing(AnimatorState st) { if (st.name is "alive" or "talk" or "happy" || st.name.StartsWith("habit_", System.StringComparison.Ordinal)) { st.tag = "stand"; st.iKOnFeet = false; } }
    static AnimationClip[] HeroMore() => AssetDatabase.LoadAllAssetsAtPath(Chars + "H01_hero/H01_hero_motion.fbx").OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview") && c.name is not ("walk" or "jog" or "run")).ToArray();

    // New clips for the hero and the three residents (tools/acting/bake_people.py): import them and put them into the existing controllers, keeping every other state and id.
    //   Unity.exe -batchmode -projectPath unity -executeMethod SceneKit.UpdatePeople -quit
    [MenuItem("Lingmu/Update People")]
    public static void UpdatePeople()
    {
        AssetDatabase.Refresh(); LingmuModelImport.FixClips();
        foreach (var name in new[] { "H01_hero", "B01_npc_granny", "B02_npc_ali", "B03_npc_lumi" })
        {
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>($"{Folder("Animators")}/{name}.controller"); if (!ctrl) { Debug.LogError("[SceneKit] no controller for " + name); continue; }
            bool hero = name == "H01_hero"; var sm = ctrl.layers[0].stateMachine; var move = sm.states.First(s => s.state.name == "Move").state; var tree = (BlendTree)move.motion;
            var clips = AssetDatabase.LoadAllAssetsAtPath($"{Chars}{name}/{name}.fbx").OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")).ToDictionary(c => c.name);
            if (hero) { SetGait(tree, HeroMore().First(c => c.name == "idle"), HeroGait() ?? throw new System.InvalidOperationException("no hero gait clips")); foreach (var c in HeroMore()) if (c.name != "idle") clips[c.name] = c; }
            else { var ch = tree.children; for (int i = 0; i < ch.Length; i++) ch[i].motion = clips[ch[i].threshold < .5f ? "idle" : ch[i].threshold < 1.5f ? "walk" : "run"]; tree.children = ch; }
            foreach (var c in clips.Values)
            {
                if (c.name is "idle" or "walk" or "run" or "jog") continue;
                var have = sm.states.FirstOrDefault(s => s.state.name == c.name).state;
                if (!have) AddAct(sm, move, c, false); else { have.motion = c; Standing(have); }
            }
            EditorUtility.SetDirty(tree); EditorUtility.SetDirty(ctrl);
            Debug.Log($"[SceneKit] {name}: " + string.Join(", ", tree.children.Select(c => $"{c.threshold}={c.motion.name} {((AnimationClip)c.motion).length:0.00}s")) + "; standing: " + string.Join(", ", sm.states.Where(s => s.state.tag == "stand").Select(s => $"{s.state.name} {((AnimationClip)s.state.motion).length:0.00}s{(((AnimationClip)s.state.motion).isLooping ? " loop" : "")}")));
        }
        AssetDatabase.SaveAssets();
    }

    // 12-22 (Claude): H01's walk, jog and run (tools/blender/hero_gait.py). Null, with a warning, if the file did not import
    // as looping humanoid clips on the hero's own avatar; the old clips in H01_hero.fbx then stand in.
    public static AnimationClip[] HeroGait()
    {
        const string path = Chars + "H01_hero/H01_hero_motion.fbx";
        var mi = AssetImporter.GetAtPath(path) as ModelImporter;
        if (!mi) return null;
        var all = AssetDatabase.LoadAllAssetsAtPath(path);
        if (all.OfType<Mesh>().Any()) throw new System.InvalidOperationException("H01 motion contains geometry");
        bool shared = mi.avatarSetup == ModelImporterAvatarSetup.CopyFromOther && mi.sourceAvatar && mi.sourceAvatar.isValid;
        var clips = new[] { "walk", "jog", "run" }.Select(n => all.OfType<AnimationClip>().FirstOrDefault(c => c.name == n && c.humanMotion && c.isLooping)).ToArray();
        if (shared && clips.All(c => c)) return clips;
        Debug.LogError($"[SceneKit] H01 motion unusable (hero avatar {shared}, clips {string.Join(", ", clips.Select(c => c ? c.name : "missing"))})");
        return null;
    }

    // new pet clips from tools/blender/pet_build.py: import them and put new takes into the existing controllers
    //   Unity.exe -batchmode -projectPath unity -executeMethod SceneKit.UpdatePetGait -quit
    [MenuItem("Lingmu/Update Pet Gait")]
    public static void UpdatePetGait()
    {
        AssetDatabase.Refresh();
        foreach (var fbx in AssetDatabase.FindAssets("t:Model", new[] { Chars.TrimEnd('/') }).Select(AssetDatabase.GUIDToAssetPath).Where(p => p.StartsWith(Chars + "P0", System.StringComparison.Ordinal)))
            if (((ModelImporter)AssetImporter.GetAtPath(fbx)).animationRotationError > .2f) AssetDatabase.ImportAsset(fbx, ImportAssetOptions.ForceUpdate);   // rules older than LingmuModelImport's
        LingmuModelImport.FixClips();
        foreach (var folder in AssetDatabase.GetSubFolders(Chars.TrimEnd('/')).Where(f => Path.GetFileName(f).StartsWith("P0", System.StringComparison.Ordinal)))
        {
            var name = Path.GetFileName(folder);
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>($"{Folder("Animators")}/{name}.controller");
            if (!ctrl) { Debug.LogWarning("[SceneKit] no controller for " + name); continue; }
            var clips = AssetDatabase.LoadAllAssetsAtPath($"{folder}/{name}.fbx").OfType<AnimationClip>().ToDictionary(c => c.name.StartsWith("__preview") ? c.name + c.GetInstanceID() : c.name);
            var gait = new[] { "walk", "trot", "run" }.Select(n => clips[n]).ToArray();
            var sm = ctrl.layers[0].stateMachine; var move = sm.states.First(s => s.state.name == "Move").state;
            var tree = (BlendTree)move.motion;
            SetGait(tree, clips["idle"], gait);
            foreach (var c in clips.Values)
                if (!c.name.StartsWith("__preview") && c != clips["idle"] && !gait.Contains(c) && sm.states.All(s => s.state.name != c.name)) AddAct(sm, move, c, true);
            foreach (var s in ctrl.layers[0].stateMachine.states)
                if (s.state.motion is not BlendTree && (!s.state.motion || clips.TryGetValue(s.state.name, out var same) && s.state.motion != same)) s.state.motion = clips[s.state.name];
            EditorUtility.SetDirty(tree); EditorUtility.SetDirty(ctrl);
            Debug.Log($"[SceneKit] {name}: idle {clips["idle"].length:0.000} s, " + string.Join(", ", gait.Select(c => $"{c.name} {c.length:0.000} s{(c.isLooping ? "" : " NOT LOOPING")}")) + $", {ctrl.animationClips.Distinct().Count()} clips");
        }
        AssetDatabase.SaveAssets();
    }

    static void SetGait(BlendTree tree, AnimationClip idle, AnimationClip[] gait)
    {
        ChildMotion At(Motion m, float speed) => new ChildMotion { motion = m, threshold = speed, timeScale = 1, directBlendParameter = "Blend" };
        tree.children = new[] { At(idle, 0), At(gait[0], 1), At(gait[1], 1.5f), At(gait[2], 2) };
    }

    // new gait clips from Blender: import them and put them into the existing controller, keeping every other state and id
    //   Unity.exe -batchmode -projectPath unity -executeMethod SceneKit.UpdateHeroGait -quit
    [MenuItem("Lingmu/Update Hero Gait")]
    public static void UpdateHeroGait()
    {
        AssetDatabase.Refresh();
        AssetDatabase.ImportAsset(Chars + "H01_hero/H01_hero_motion.fbx", ImportAssetOptions.ForceUpdate);
        LingmuModelImport.FixClips();
        var gait = HeroGait() ?? throw new System.InvalidOperationException("no hero gait clips");
        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>($"{Folder("Animators")}/H01_hero.controller");
        var tree = (BlendTree)ctrl.layers[0].stateMachine.states.First(s => s.state.name == "Move").state.motion;
        SetGait(tree, (AnimationClip)tree.children[0].motion, gait);
        EditorUtility.SetDirty(tree); EditorUtility.SetDirty(ctrl);
        AssetDatabase.SaveAssets();
        Debug.Log("[SceneKit] hero gait: " + string.Join(", ", gait.Select(c => $"{c.name} {c.length:0.0000} s")));
    }

    // ---------- the player and the camera ----------
    public static (Transform player, PlayerMover mover) MakePlayer(Vector3 at, IslandWalkMap walk)
    {
        var player = new GameObject("Player");
        player.transform.position = at;
        var rigged = Asset(Chars + "A01_player_rig");
        var folder = Chars + (rigged ? "A01_player_rig" : "A01_player_unrigged");
        var body = Place(player.transform, folder, at.x - 0.5f, -at.z - 0.5f, 1.35f, Fit.Height, 0);
        body.transform.localPosition = new Vector3(0, body.transform.localPosition.y, 0);
        if (rigged)
        {
            var anim = body.GetComponentInChildren<Animator>() ?? body.AddComponent<Animator>();
            anim.runtimeAnimatorController = Locomotion(folder); anim.applyRootMotion = false;
        }
        var mover = player.AddComponent<PlayerMover>(); mover.map = walk; mover.model = body.transform;
        ContactShadow.Add(player);
        return (player.transform, mover);
    }

    public static Camera MakeCamera(Transform target, PlayerMover mover, float distance = 330f / 48f, float pitch = 0.34f)
    {
        var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
        var cam = camGo.AddComponent<Camera>(); cam.fieldOfView = 50; cam.nearClipPlane = 0.1f; cam.farClipPlane = 600;
        var data = camGo.AddComponent<UniversalAdditionalCameraData>(); data.renderPostProcessing = true; data.antialiasing = AntialiasingMode.None;   // edges are smoothed by 4× MSAA in the render pipeline asset (cheap on phone GPUs)
        var orbit = camGo.AddComponent<OrbitCamera>(); orbit.target = target; orbit.distance = distance; orbit.pitch = pitch;
        if (mover) mover.cameraTransform = camGo.transform;
        orbit.Snap();
        return cam;
    }

    // soft bloom, neutral tone mapping, a little more saturation, light vignette
    public static void Grading(string folder)
    {
        var volume = new GameObject("Grading").AddComponent<Volume>(); volume.isGlobal = true;
        var path = folder + "/Grading.asset";
        AssetDatabase.DeleteAsset(path);
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, path);
        var bloom = profile.Add<Bloom>(true); bloom.intensity.Override(0.28f); bloom.threshold.Override(1.15f); bloom.scatter.Override(0.6f);   // 11-21: lower, so the bright cloud sea no longer veils the picture
        profile.Add<Tonemapping>(true).mode.Override(TonemappingMode.Neutral);
        profile.Add<ColorAdjustments>(true);
        profile.Add<Vignette>(true).intensity.Override(0.18f);
        PaperTone(profile);
        Palette(profile);
        foreach (var comp in profile.components) AssetDatabase.AddObjectToAsset(comp, profile);
        volume.sharedProfile = profile;
    }

    // reference video 11-22 ("暖纸蓝墨底色"): shadows lean a little cool blue, highlights warm like paper in sunlight
    static void PaperTone(VolumeProfile profile)
    {
        if (profile.Has<SplitToning>()) return;
        var st = profile.Add<SplitToning>(true);
        st.shadows.Override(new Color(0.40f, 0.50f, 0.66f)); st.highlights.Override(new Color(0.99f, 0.88f, 0.70f)); st.balance.Override(-8f);
    }

    // docs/22 (owner 11-22: "not natural"): the old grading pushed exposure (+0.15) and saturation (+14) up and the meadow went
    // lime. Now neutral exposure and saturation, a touch more contrast, and only the yellow-greens lose saturation (hue vs
    // saturation curve, 0.5 = unchanged), so grass and leaves lean sage like the reference videos while red fruit, skin,
    // flowers and the dark pines keep their colour
    static void Palette(VolumeProfile profile)
    {
        if (!profile.TryGet<ColorAdjustments>(out var ca)) ca = profile.Add<ColorAdjustments>(true);
        ca.postExposure.Override(0f); ca.saturation.Override(0f); ca.contrast.Override(10f);
        if (!profile.TryGet<ColorCurves>(out var cc)) cc = profile.Add<ColorCurves>(true);
        var keys = new[] { new Keyframe(0.12f, 0.5f), new Keyframe(0.19f, 0.42f), new Keyframe(0.28f, 0.41f), new Keyframe(0.38f, 0.5f) };
        cc.hueVsSat.Override(new TextureCurve(keys, 0.5f, true, new Vector2(0, 1)));
    }

    // adds the paper tone and the palette to the grading of scenes already built (batch: -executeMethod SceneKit.UpdateGrading)
    public static void UpdateGrading()
    {
        foreach (var path in AssetDatabase.FindAssets("Grading t:VolumeProfile", new[] { "Assets/Generated" }).Select(AssetDatabase.GUIDToAssetPath))
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (!profile) continue;
            PaperTone(profile);
            Palette(profile);
            foreach (var comp in profile.components) { if (!AssetDatabase.Contains(comp)) AssetDatabase.AddObjectToAsset(comp, profile); EditorUtility.SetDirty(comp); }
            EditorUtility.SetDirty(profile);
        }
        AssetDatabase.SaveAssets();
    }

    public static GameSession AddGame(Transform player, Light sun, bool indoor = false)
    {
        var game = new GameObject("Game");
        var session = game.AddComponent<GameSession>(); session.player = player; session.sun = sun; session.indoor = indoor;
        new GameObject("UI").AddComponent<GameUI>();
        return session;
    }

    public static void SaveScene(UnityEngine.SceneManagement.Scene scene, string name)
    {
        var path = $"Assets/Scenes/{name}.unity";
        EditorSceneManager.SaveScene(scene, path);
        var all = EditorBuildSettings.scenes.Select(s => s.path).Where(p => !BuildOrder.Any(n => p.EndsWith("/" + n + ".unity"))).ToList();
        var ordered = BuildOrder.Select(n => $"Assets/Scenes/{n}.unity").Where(File.Exists).Concat(all).Select(p => new EditorBuildSettingsScene(p, true)).ToArray();
        EditorBuildSettings.scenes = ordered;
        AssetDatabase.SaveAssets();
    }

    // ---------- the runtime model library ----------
    static readonly (string key, string folder, bool animated)[] Library =
    {
        ("tree", Props + "C38-C40_tree_round", false), ("pine", Props + "C39_tree_b", false), ("bush", Props + "C41_bush", false), ("shrub", Props + "C40_shrub_leafy", false),
        ("tree_trunk", Props + "T01_tree_trunk", false),   // 11-28: the round tree without its leaves (tools/blender/split_tree.py); World/TreeCanopy grows the crown
        ("pine_trunk", Props + "T02_pine_trunk", false),   // 11-28: a continuous pine trunk with short branches (tools/blender/pine_trunk.py, Codex)
        ("fog_spirit", Props + "C43_fog_spirit", false), ("chest", Props + "C08_chest", false), ("chest_open", Props + "C09_chest_open", false), ("airship", Props + "C05_airship", false),
        ("campfire", Props + "C15_campfire_lit", false), ("tent", Props + "C07_tent", false), ("lamp", Props + "C14_lamp", false), ("fountain", Props + "C06_fountain", false),
        ("bld_shop_granny", Props + "C02_bld_shop_granny", false), ("bld_workshop", Props + "C03_bld_workshop", false), ("bld_lab", Props + "C04_bld_lab", false),
        // round 2 (Tripo website, 11-22): smart mesh from GPT multi-views, 4K textures; quadrupeds' motions from tools/blender/pet_motions.py,
        // the shark and the star bear on a humanoid rig with the website's presets (box_01 / cast_a_spell / hit_to_body_01 / defeat_02 …)
        ("pet_fox", Chars + "P00_fox", true), ("pet_pup", Chars + "P02_pup", true), ("pet_acorn", Chars + "P03_acorn", true),
        ("pet_shark", Chars + "P04_shark", true), ("pet_starbear", Chars + "P05_starbear", true), ("pet_shadecat", Chars + "P06_shadecat", true),
        // 12-13 (QW, owner feedback): Register the six grown skins after their base rigs so they can share the refreshed controllers.
        ("pet_fox_evolved", Chars + "P00_fox_evo", true), ("pet_pup_evolved", Chars + "P02_pup_evo", true),
        ("pet_acorn_evolved", Chars + "P03_acorn_evo", true), ("pet_shark_evolved", Chars + "P04_shark_evo", true),
        ("pet_starbear_evolved", Chars + "P05_starbear_evo", true), ("pet_shadecat_evolved", Chars + "P06_shadecat_evo", true),
        ("boss_guardian", Chars + "B01_fog_guardian", true), ("lighthouse", Props + "A03_lighthouse", false),
        ("npc_granny", Chars + "B01_npc_granny", true), ("npc_ali", Chars + "B02_npc_ali", true), ("npc_lumi", Chars + "B03_npc_lumi", true), ("npc_innkeeper", Chars + "B11_npc_innkeeper", true),
        ("player", Chars + "A01_player_rig", true),
        ("hero", Chars + "H01_hero", true),   // round 2 (Tripo website, 11-22): replaces the player model when a scene starts (GameSession.SwapHero)
        // hand tools (Tripo website, 11-22; tools/blender/tool_prep.py: grip at the origin): held during actions (PlayerMover.Hold)
        ("tool_axe", Props + "T01_axe", false), ("tool_pickaxe", Props + "T02_pickaxe", false), ("tool_hoe", Props + "T03_hoe", false),
        ("tool_can", Props + "T04_can", false), ("tool_net", Props + "T05_net", false),
        // cottage furniture (11-27: Codex four-view sheets -> Tripo smart mesh, decimated; World/FurnitureKit places them)
        ("furn_chair", Props + "C21_furn_chair", false), ("furn_table", Props + "C22_furn_table", false), ("furn_plant", Props + "C23_furn_plant", false),
        ("furn_shelf", Props + "C24_furn_shelf", false), ("furn_lamp", Props + "C25_furn_lamp", false), ("furn_chime", Props + "C26_furn_chime", false),
        ("furn_horse", Props + "C27_furn_horse", false), ("furn_petbed", Props + "C28_furn_petbed", false),
    };

    // the closed-eye copy of a model's texture, if tools/eyes/make_blink.py made one (World/Blink.cs)
    // (with big-island UVs, Editor/LingmuReUV.cs: the rebaked "_big_eyes_closed" one, which fits the new UVs)
    static Texture2D EyesClosed(string folder)
    {
        // 12-13 (QX-H, characters): Read the unwrap flag from the skin, regardless of FBX enumeration order.
        var fbx = folder == Chars + "H01_hero"
            ? folder + "/H01_hero.fbx"
            : AssetDatabase.FindAssets("t:Model", new[] { folder }).Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault();
        bool big = fbx != null && LingmuReUV.Wants(AssetImporter.GetAtPath(fbx));
        return AssetDatabase.FindAssets("t:Texture2D", new[] { folder }).Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => p.Contains("_eyes_closed") && p.Contains("_big") == big).Select(AssetDatabase.LoadAssetAtPath<Texture2D>).FirstOrDefault();
    }

    // models that came out of the Tripo website facing −Z (the shark and the star bear remade from three views, 11-22)
    // + the hero (11-23: re-exported with 22 motions after Tripo flipped its export, the owner saw him running backwards)
    static readonly HashSet<string> TurnAround = new HashSet<string> { "pet_shark", "pet_starbear", "hero" };

    // after new models arrive: short clip names, then the runtime library (batch: -executeMethod SceneKit.RefreshModels)
    public static void RefreshModels() { AssetDatabase.Refresh(); LingmuModelImport.FixClips(); UpdateLibrary(); EnsureSharedMaterials(); UpdateGrading(); }

    [MenuItem("Lingmu/Update Model Library")]
    public static ModelLibrary UpdateLibrary()
    {
        const string path = "Assets/Resources/ModelLibrary.asset";
        var lib = AssetDatabase.LoadAssetAtPath<ModelLibrary>(path);
        if (!lib) { lib = ScriptableObject.CreateInstance<ModelLibrary>(); AssetDatabase.CreateAsset(lib, path); }
        lib.entries = new List<ModelLibrary.Entry>();
        foreach (var (key, folder, animated) in Library)
        {
            var model = Asset(folder);
            if (!model) { Debug.LogWarning("[Lingmu] library: missing " + folder); continue; }
            Mesh far = null; Material farPaint = null;
            // 12-13 (QT, H1): the hero and the four townsfolk got 2,400-triangle far meshes too (art/lod1, tools/blender/h1_people.py)
            if (key.StartsWith("pet_") || key is "hero" or "npc_granny" or "npc_ali" or "npc_lumi" or "npc_innkeeper") far = Lod1(folder, model, out farPaint);
            // 12-13 (QW, owner feedback): Reuse the base clip objects and import turn, including the two backwards bipeds. Keep the grown blink atlas.
            var source = key.EndsWith("_evolved", System.StringComparison.Ordinal) ? lib.Find(key.Substring(0, key.Length - "_evolved".Length)) : null;
            lib.entries.Add(new ModelLibrary.Entry { key = key, model = model, animator = source?.animator ?? (animated ? Locomotion(folder) : null), yaw = source?.yaw ?? (TurnAround.Contains(key) ? 180 : 0), eyesClosed = EyesClosed(folder),
                lod1 = far, lod1Material = farPaint });
        }
        EditorUtility.SetDirty(lib);
        AssetDatabase.SaveAssets();
        Debug.Log($"[Lingmu] model library: {lib.entries.Count} models");
        return lib;
    }

    // P13c: far-view LOD1 for the pets. art/lod1/<asset>_lod1.obj + .png come from tools/blender/lod1_build.py (rest pose,
    // decimated, own UV and a colour bake, because the pet atlases are too fragmented to decimate). Fit the OBJ to the
    // LOD0 mesh space (signed axis permutation, uniform scale, offset), copy each vertex's skin weights from the nearest
    // LOD0 vertex and reuse LOD0's bind poses, so it rides the same bones and clips and the main FBX stays untouched.
    // Without the source files the last generated mesh and material are kept.
    public static Mesh Lod1(string folder, GameObject model, out Material material)
    {
        string asset = Path.GetFileName(folder), dir = Folder("LOD");
        string path = $"{dir}/{asset}_lod1.asset", matPath = $"{dir}/{asset}_lod1.mat", texPath = $"{dir}/{asset}_lod1.png";
        string src = Path.GetFullPath(Path.Combine(Application.dataPath, "../../art/lod1", asset + "_lod1"));
        material = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (!File.Exists(src + ".obj") || !File.Exists(src + ".png")) return AssetDatabase.LoadAssetAtPath<Mesh>(path);
        string obj = src + ".obj";
        var skin = model.GetComponentInChildren<SkinnedMeshRenderer>(true);
        if (!skin || !skin.sharedMesh) return null;
        var basis = skin.sharedMesh;
        Vector3[] q = basis.vertices; BoneWeight[] qWeight = basis.boneWeights; Color[] qColor = basis.colors;
        // LingmuToon reads smoothed "volume normals" from the tangent channel (70% of a pet's light); without them the far
        // mesh lit flat and its colours shifted. They are smooth, so the nearest LOD0 vertex's value carries over well.
        Vector4[] qTangent = basis.tangents;

        var pv = new List<Vector3>(); var pt = new List<Vector2>(); var pn = new List<Vector3>(); var corners = new List<Vector3Int>();
        float F(string x) => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture);
        // 12-12 (QT, H2): tools/blender/h2_far.py writes "# bone2 <obj vertex> <bone A> <bone B> <share of A>" where the
        // nearest-vertex copy plus the two-bone limit stretched the far mesh (226 vertices over seven models). Match the
        // FBX bone by full name, then by the namespace-free name; an unknown bone keeps the nearest-vertex weights.
        var overrides = new Dictionary<int, BoneWeight>();
        var bones = skin.bones;
        int SkinBone(string raw)
        {
            int i = System.Array.FindIndex(bones, x => x && x.name == raw);
            if (i >= 0) return i;
            string ShortName(string n) => n.Substring(n.LastIndexOf(':') + 1);
            var matches = Enumerable.Range(0, bones.Length).Where(j => bones[j] && ShortName(bones[j].name) == ShortName(raw)).ToArray();
            return matches.Length == 1 ? matches[0] : -1;
        }
        int unknown = 0;
        foreach (var raw in File.ReadLines(obj))
        {
            var f = raw.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
            if (f.Length == 0) continue;
            if (f.Length == 6 && f[0] == "#" && f[1] == "bone2")
            {
                int a0 = SkinBone(f[3]), a1 = SkinBone(f[4]); float share = F(f[5]);
                if (a0 < 0 || a1 < 0) { unknown++; continue; }
                if (share < .5f) { (a0, a1) = (a1, a0); share = 1 - share; }   // Unity expects the heavier bone first
                overrides[int.Parse(f[2]) - 1] = new BoneWeight { boneIndex0 = a0, weight0 = share, boneIndex1 = a1, weight1 = 1f - share };
                continue;
            }
            if (f[0] == "v") pv.Add(new Vector3(F(f[1]), F(f[2]), F(f[3])));
            else if (f[0] == "vt") pt.Add(new Vector2(F(f[1]), F(f[2])));
            else if (f[0] == "vn") pn.Add(new Vector3(F(f[1]), F(f[2]), F(f[3])));
            else if (f[0] == "f")
                for (int i = 1; i <= 3; i++) { var k = f[i].Split('/'); corners.Add(new Vector3Int(int.Parse(k[0]) - 1, int.Parse(k[1]) - 1, int.Parse(k[2]) - 1)); }
        }

        int Nearest(Vector3 p)
        {
            int best = 0; float bd = float.MaxValue;
            for (int j = 0; j < q.Length; j++) { float d = (q[j] - p).sqrMagnitude; if (d < bd) { bd = d; best = j; } }
            return best;
        }
        Bounds Box(IEnumerable<Vector3> pts) { var b = new Bounds(pts.First(), Vector3.zero); foreach (var x in pts) b.Encapsulate(x); return b; }
        var qBox = Box(q);
        int[][] perms = { new[] { 0, 1, 2 }, new[] { 0, 2, 1 }, new[] { 1, 0, 2 }, new[] { 1, 2, 0 }, new[] { 2, 0, 1 }, new[] { 2, 1, 0 } };
        Matrix4x4 axes = Matrix4x4.identity, fit = Matrix4x4.identity; float bestErr = float.MaxValue;
        var sample = Enumerable.Range(0, 160).Select(i => pv[i * pv.Count / 160]).ToArray();
        foreach (var perm in perms)
            for (int signs = 0; signs < 8; signs++)
            {
                var a = Matrix4x4.zero; a[3, 3] = 1;
                for (int r = 0; r < 3; r++) a[r, perm[r]] = (signs >> r & 1) == 0 ? 1 : -1;
                var pBox = Box(pv.Select(x => a.MultiplyPoint3x4(x)));
                float scale = qBox.size.magnitude / Mathf.Max(pBox.size.magnitude, 1e-6f);
                var m = Matrix4x4.Translate(qBox.center - pBox.center * scale) * Matrix4x4.Scale(Vector3.one * scale) * a;
                float err = 0;
                foreach (var x in sample) err += (q[Nearest(m.MultiplyPoint3x4(x))] - m.MultiplyPoint3x4(x)).sqrMagnitude;
                if (err < bestErr) { bestErr = err; axes = a; fit = m; }
            }
        if (unknown > 0) Debug.LogWarning($"[Lingmu] LOD1 {asset}: {unknown} weight corrections name unknown bones, kept nearest-vertex weights");
        float rms = Mathf.Sqrt(bestErr / sample.Length) / qBox.size.magnitude;
        if (rms > .01f) { Debug.LogWarning($"[Lingmu] LOD1 {asset}: fit error {rms:P1} of its size, skipped"); return null; }

        var index = new Dictionary<Vector3Int, int>();
        var verts = new List<Vector3>(); var norms = new List<Vector3>(); var uvs = new List<Vector2>(); var weights = new List<BoneWeight>();
        var colors = new List<Color>(); var tangents = new List<Vector4>(); var source = new List<int>(); var tris = new List<int>();
        foreach (var c in corners)
        {
            if (!index.TryGetValue(c, out int v))
            {
                v = index[c] = verts.Count;
                var p = fit.MultiplyPoint3x4(pv[c.x]); int near = Nearest(p);
                verts.Add(p); norms.Add(axes.MultiplyVector(pn[c.z]).normalized); uvs.Add(pt[c.y]);
                weights.Add(overrides.TryGetValue(c.x, out var corrected) ? corrected : qWeight[near]); source.Add(near);
                if (qColor.Length == q.Length) colors.Add(qColor[near]);
                if (qTangent.Length == q.Length) tangents.Add(qTangent[near]);
            }
            tris.Add(v);
        }
        // Front faces follow Unity's winding: most triangles' cross products must agree with the exported normals.
        int agree = 0;
        for (int t = 0; t < tris.Count; t += 3)
        {
            var n = Vector3.Cross(verts[tris[t + 1]] - verts[tris[t]], verts[tris[t + 2]] - verts[tris[t]]);
            if (Vector3.Dot(n, norms[tris[t]] + norms[tris[t + 1]] + norms[tris[t + 2]]) > 0) agree++;
        }
        if (agree * 2 < tris.Count / 3) for (int t = 0; t < tris.Count; t += 3) (tris[t + 1], tris[t + 2]) = (tris[t + 2], tris[t + 1]);

        var mesh = new Mesh { name = asset + "_lod1" };
        mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0);
        if (colors.Count == verts.Count) mesh.SetColors(colors);
        if (tangents.Count == verts.Count) mesh.SetTangents(tangents);
        mesh.boneWeights = weights.ToArray(); mesh.bindposes = basis.bindposes; mesh.bounds = basis.bounds;
        AssetDatabase.DeleteAsset(path); AssetDatabase.CreateAsset(mesh, path);

        // 建议：512 贴图、开 mipmap、夹边；同 LOD0 材质的一份拷贝，只换主贴图（Toon.Apply 按贴图另做卡通材质）。
        File.Copy(src + ".png", texPath, true);
        AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceUpdate);
        var importer = (TextureImporter)AssetImporter.GetAtPath(texPath);
        importer.maxTextureSize = 512; importer.mipmapEnabled = true; importer.wrapMode = TextureWrapMode.Clamp; importer.sRGBTexture = true;
        importer.SaveAndReimport();
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        material = new Material(skin.sharedMaterial) { name = asset + "_lod1" };
        if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", tex);
        if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", tex);
        AssetDatabase.DeleteAsset(matPath); AssetDatabase.CreateAsset(material, matPath);
        Debug.Log($"[Lingmu] LOD1 {asset}: {basis.triangles.Length / 3} -> {tris.Count / 3} triangles, fit {rms:P2}, volume normals {(tangents.Count == verts.Count ? "copied" : "MISSING")}, winding {(agree * 2 < tris.Count / 3 ? "flipped" : "kept")}");
        return mesh;
    }
}
