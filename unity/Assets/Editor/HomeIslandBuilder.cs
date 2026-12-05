using System.IO;
using System.Linq;
using System.Collections.Generic;
using Lingmu.Game;
using Lingmu.Player;
using Lingmu.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using static SceneKit;

public static class HomeIslandBuilder
{
    [MenuItem("Lingmu/Build Home Island")]
    public static void Build()
    {
        var L = HomeIslandLayout.Generate();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var gen = Folder("HomeIsland");
        var (sun, walk) = BuildWorld(L, gen);
        var (player, mover) = MakePlayer(HomeIslandLayout.TileToWorld(L.Spawn.x, L.Spawn.y), walk);
        MakeCamera(player, mover); Grading(gen);
        var area = new GameObject("Home").AddComponent<HomeArea>(); area.walk = walk;
        var session = AddGame(player, sun); session.gameObject.AddComponent<FarmField>();
        SaveScene(scene, "HomeIsland");
    }

    public static (Light sun, IslandWalkMap walk) BuildWorld(HomeIslandLayout L, string gen)
    {
        var sun = SkyAndSun(gen);
        var island = new GameObject("Island"); island.SetActive(false);
        island.AddComponent<IslandTerrain>().seed = L.Seed;
        var walk = island.AddComponent<IslandWalkMap>(); walk.Init(L);
        CloudSea(gen, new Vector3(25, 0, -17), 26);
        var props = new GameObject("Props").transform;
        var c = L.CottageRect;
        Place(props, Props + "C01_bld_cottage", c.x + c.w / 2f - .5f, c.y + c.h / 2f - .5f, 4.4f, Fit.Width, FrontSouth); walk.Block(c);
        Place(props, Props + "C07_tent", L.Tent.x, L.Tent.y - .15f, 2.25f, Fit.Width, 90); walk.Block(L.Tent.x, L.Tent.y);
        var fire = Place(props, Props + "C15_campfire_lit", L.Campfire.x, L.Campfire.y, 1, Fit.Width, 0);
        walk.Block(L.Campfire.x, L.Campfire.y); SceneKit.AddFire(fire);
        var chest = IslandShape.HomeChestCentre(L);
        Place(props, Props + "C10_storage", chest.x - .5f, chest.y - .5f, .62f, Fit.Width, FrontSouth); walk.Block(L.Storage.x, L.Storage.y);
        Place(props, Props + "C11_shipbox", L.ShipBox.x, L.ShipBox.y, .82f, Fit.Width, FrontSouth); walk.Block(L.ShipBox.x, L.ShipBox.y);
        Place(props, Props + "C12_seedstand", L.SeedStand.x, L.SeedStand.y, 1.5f, Fit.Width, FrontSouth); walk.Block(L.SeedStand.x, L.SeedStand.y);
        Place(props, Props + "C13_dock", L.DockTile.x, L.DockTile.y + 1.9f, 3.2f, Fit.Width, 90);
        var ship = Place(props, Props + "C05_airship", L.DockTile.x + 2.2f, L.DockTile.y + 2.2f, 3.4f, Fit.Width, 90);
        ship.transform.position += Vector3.up * .6f;
        var rnd = new System.Random(L.Seed);
        var shape = IslandShape.Home(L);
        bool OffPath(PlacedProp p) => shape.PathClearance(new Vector2(p.x + .5f, p.y + .5f)) > .9f;
        int dropped = L.Trees.Count(t => !OffPath(t)) + L.Rocks.Count(r => !OffPath(r));
        foreach (var t in L.Trees.Where(OffPath))
        {
            bool pine = t.kind == "pine";
            Place(props, Props + (pine ? "C39_tree_b" : "C38-C40_tree_round"), t.x, t.y,
                (pine ? 3.6f : 3f) * (.88f + (float)rnd.NextDouble() * .3f), Fit.Height, (float)rnd.NextDouble() * 360);
            walk.Block(t.x, t.y);
        }
        foreach (var r in L.Rocks.Where(OffPath))
        {
            var rock = new GameObject("rock").AddComponent<RockView>(); rock.transform.SetParent(props, false);
            rock.transform.position = HomeIslandLayout.TileToWorld(r.x, r.y);
            rock.seed = r.x * 131 + r.y * 17 + L.Seed % 97; rock.size = r.kind == "rock_b" ? .8f : 1.05f;
            walk.Block(r.x, r.y);
        }
        FarmEdging(props, L);
        LingmuScenes.RopeBridge(props, L.BridgeTile.x - .5f, L.BridgeTile.y, -1);
        LingmuScenes.Fence(props, L.ExpandRect.x, L.ExpandRect.y, L.ExpandRect.w, L.ExpandRect.h);
        ExpandLotDressing(props, L);
        island.AddComponent<GrassField>().seed = L.Seed; island.SetActive(true);
        AssetDatabase.SaveAssets();
        Debug.Log($"[Lingmu] home island world: {L.Trees.Count} trees, {L.Rocks.Count} rocks, {dropped} left out (on a path)");
        return (sun, walk);
    }

    static void FarmEdging(Transform props, HomeIslandLayout L)
    {
        var root = new GameObject("farm edging").transform; root.SetParent(props, false);
        var bark = LingmuDressKit.SharedMat("Cedar bark", 0xa77348);
        var bark2 = LingmuDressKit.SharedMat("Honey bark", 0xb88958);
        var grey = LingmuDressKit.SharedMat("River slate", 0xb0b5a7);
        var ivory = LingmuDressKit.SharedMat("Warm river stone", 0xd6c6ab);
        var f = L.FarmRect;
        var nw = HomeIslandLayout.TileToWorld(f.x - .5f, f.y - .5f);
        var se = HomeIslandLayout.TileToWorld(f.x + f.w - .5f, f.y + f.h - .5f);
        var corners = new[] { nw, new Vector3(se.x, 0, nw.z), se, new Vector3(nw.x, 0, se.z) };
        var rnd = new System.Random(L.Seed ^ 4071);
        float R() => (float)rnd.NextDouble();
        for (int j = 0; j < 4; ++j)
        {
            var a = corners[j]; var b = corners[(j + 1) % 4]; var axis = (b - a).normalized;
            float length = Vector3.Distance(a, b);
            int n = Mathf.Max(1, Mathf.RoundToInt(length / .94f));
            for (int i = 0; i < n; ++i)
            {
                // logs overlap a little; the 8 mm "end grain" discs and any gap rendered as black slivers in game (11-27 review)
                var p = a + axis * (length * i / n - (i > 0 ? .02f : 0f));   // overlap: a hair-line gap reads black under ambient occlusion
                var q = a + axis * (length * (i + 1) / n);
                float dia = .105f + .032f * R(); var lift = Vector3.up * .045f;
                LingmuDressKit.Log(root, "raised bed log", p + lift, q + lift, dia, i % 3 == 0 ? bark2 : bark);
            }
            LingmuDressKit.Pebble(root, "corner cobble", a + Vector3.up * .047f, new Vector3(.34f,.18f,.29f), R()*360, grey);
            var outwards = (a - (nw + se) * .5f).normalized;
            LingmuDressKit.Pebble(root, "corner shingle", a + outwards * .16f + Vector3.up * .017f,
                new Vector3(.18f,.085f,.15f), R()*360, ivory);
        }
        // TileToWorld takes centre indices. These are on the approach, not under the door or on the dock deck.
        var c = L.CottageRect;
        void Steps(string label, float x, float y, float pitch)
        {
            for (int i = 0; i < 3; ++i)
            {
                float tx = x + (i % 2 == 0 ? -.095f : .09f), ty = y + i * pitch;
                if (!L.IsLand(Mathf.FloorToInt(tx + .5f), Mathf.FloorToInt(ty + .5f))) continue;
                var p = HomeIslandLayout.TileToWorld(tx, ty) + Vector3.up * .011f;
                LingmuDressKit.Pebble(props, label, p, new Vector3(.64f + R() * .13f, .087f, .39f + R() * .07f),
                    -15 + R() * 30, i == 1 ? ivory : grey);
            }
        }
        Steps("cottage stepping stone", c.x + c.w * .5f - .5f, c.y + c.h - .12f, .53f);
        Steps("dock stepping stone", L.DockTile.x, L.DockTile.y + .28f, -.52f);
    }

    static void ExpandLotDressing(Transform props, HomeIslandLayout L)
    {
        var root = new GameObject("expansion props").transform; root.SetParent(props, false);
        var e = L.ExpandRect;
        var cedar = LingmuDressKit.SharedMat("Cedar bark", 0xa77348);
        var cream = LingmuDressKit.SharedMat("Sign cream", 0xf2e6cc);
        var sprout = LingmuDressKit.SharedMat("Islet moss", 0x85ae5e);
        var stone = LingmuDressKit.SharedMat("River slate", 0xb0b5a7);

        // Rustic "待开垦" wooden signboard inside the south entrance of the expansion plot (clear of fence rails)
        var signAt = HomeIslandLayout.TileToWorld(e.x + e.w * .5f - .5f, e.y + e.h - 1.05f);
        LingmuDressKit.Log(root, "sign post", signAt, signAt + Vector3.up * .78f, .095f, cedar);
        LingmuDressKit.Form(root, "sign backing", PrimitiveType.Cube, signAt + Vector3.up * .76f,
            Quaternion.Euler(-8, 0, 0), new Vector3(.66f, .42f, .065f), cedar);
        LingmuDressKit.Form(root, "sign face", PrimitiveType.Cube, signAt + new Vector3(0, .76f, -.024f),
            Quaternion.Euler(-8, 0, 0), new Vector3(.56f, .32f, .028f), cream);
        LingmuDressKit.Pebble(root, "sign sprout", signAt + new Vector3(-.14f, .76f, -.045f), new Vector3(.12f, .08f, .05f), 25, sprout);

        // Small overgrown shrubs & river pebbles inside the unbought expansion plot (hidden by HomeArea once bought)
        var spots = new[] { (1.1f, 1.0f, .54f, 20f), (4.6f, 1.3f, .48f, 135f), (1.7f, 2.7f, .42f, 240f), (4.2f, 2.8f, .52f, 310f) };
        foreach (var (dx, dy, sz, yaw) in spots)
            Place(root, Props + "C40_shrub_leafy", e.x + dx - .5f, e.y + dy - .5f, sz, Fit.Width, yaw);

        var rnd = new System.Random(L.Seed ^ 911);
        for (int i = 0; i < 6; i++)
        {
            float px = e.x + .6f + (float)rnd.NextDouble() * (e.w - 1.2f);
            float py = e.y + .6f + (float)rnd.NextDouble() * (e.h - 1.4f);
            var pos = HomeIslandLayout.TileToWorld(px - .5f, py - .5f) + Vector3.up * .025f;
            float s = .22f + (float)rnd.NextDouble() * .20f;
            LingmuDressKit.Pebble(root, "lot stone", pos, new Vector3(s * 1.2f, s * .55f, s), (float)rnd.NextDouble() * 360f,
                i % 2 == 0 ? stone : sprout);
        }
    }

    public static void BuildAndShoot()
    {
        bool batcher = GraphicsSettings.useScriptableRenderPipelineBatching;
        GraphicsSettings.useScriptableRenderPipelineBatching = false;
        try
        {
            Build();
            var cam = Camera.main; var orbit = cam.GetComponent<OrbitCamera>();
            orbit.Snap(); Save(cam, "home_player.png");
            orbit.yaw = 2.6f; orbit.pitch = .5f; orbit.Snap(); Save(cam, "home_player_back.png");
            orbit.yaw = 0; orbit.pitch = .42f; orbit.Snap();
            var t = cam.transform; var pos = t.position; var rot = t.rotation; orbit.enabled = false;
            try { t.position = new Vector3(25, 26, -48); t.LookAt(new Vector3(25, 0, -18)); Save(cam, "home_overview.png"); }
            finally { t.SetPositionAndRotation(pos, rot); orbit.enabled = true; }
        }
        finally { GraphicsSettings.useScriptableRenderPipelineBatching = batcher; }
    }

    static void Save(Camera cam, string file)
    {
        const string dir = @"D:\ClaudeTools\unity";
        Directory.CreateDirectory(dir);
        var old = RenderTexture.active; var target = cam.targetTexture;
        var rt = new RenderTexture(1600, 900, 24) { antiAliasing = 4 };
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        try
        {
            cam.targetTexture = rt; LingmuTools.Shoot(cam); RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
            File.WriteAllBytes(Path.Combine(dir, file), tex.EncodeToPNG());
        }
        finally { cam.targetTexture = target; RenderTexture.active = old; Object.DestroyImmediate(tex); Object.DestroyImmediate(rt); }
    }
}

// Editor-only shared dressing assets. Keep their GUIDs stable across Build All / individual scene builds.
internal static class LingmuDressKit
{
    internal const string Shared = "Assets/Generated/IslandTrim";
    internal static Color Ink(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);
    internal static void Dir(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int k = path.LastIndexOf('/'); var parent = path.Substring(0, k); Dir(parent);
        AssetDatabase.CreateFolder(parent, path.Substring(k + 1));
    }
    internal static Material SharedMat(string name, int rgb) => Mat(Shared, name, Ink(rgb));
    internal static Material Mat(string folder, string name, Color colour, float smooth = .16f, bool unlit = false)
    {
        Dir(folder);
        string path = folder + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        var shader = Shader.Find(unlit ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit");
        if (!m) { m = new Material(shader) { name = name }; AssetDatabase.CreateAsset(m, path); }
        else m.shader = shader;
        m.SetColor("_BaseColor", colour); m.SetTexture("_BaseMap", null);
        m.SetTextureScale("_BaseMap", Vector2.one); m.SetTextureOffset("_BaseMap", Vector2.zero);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Surface", 0); m.SetFloat("_AlphaClip", 0); m.SetFloat("_ZWrite", 1); m.SetFloat("_Cull", (float)CullMode.Back);
        m.SetFloat("_SrcBlend", (float)BlendMode.One); m.SetFloat("_DstBlend", (float)BlendMode.Zero);
        m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.DisableKeyword("_ALPHATEST_ON"); m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        m.SetOverrideTag("RenderType", "Opaque"); m.SetShaderPassEnabled("ShadowCaster", true); m.renderQueue = -1;
        EditorUtility.SetDirty(m); return m;
    }
    internal static Material Transparent(string folder, string name, Texture tex, Color tint)
    {
        var m = Mat(folder, name, tint, 0, true);
        m.SetTexture("_BaseMap", tex); m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0);
        m.SetFloat("_ZWrite", 0); m.SetFloat("_Cull", (float)CullMode.Off);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        if (m.HasProperty("_SrcBlendAlpha")) m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        if (m.HasProperty("_DstBlendAlpha")) m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        m.SetOverrideTag("RenderType", "Transparent"); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.SetShaderPassEnabled("ShadowCaster", false); m.renderQueue = 3000;
        return m;
    }
    internal static GameObject Form(Transform parent, string name, PrimitiveType type, Vector3 pos, Quaternion rot, Vector3 size, Material mat)
    {
        var g = GameObject.CreatePrimitive(type); g.name = name;
        var collider = g.GetComponent<Collider>(); if (collider) Object.DestroyImmediate(collider);
        g.transform.SetParent(parent, false); g.transform.SetPositionAndRotation(pos, rot); g.transform.localScale = size;
        var r = g.GetComponent<MeshRenderer>(); r.sharedMaterial = mat;
        if (type == PrimitiveType.Quad) r.shadowCastingMode = ShadowCastingMode.Off;
        return g;
    }
    internal static void Log(Transform root, string label, Vector3 a, Vector3 b, float diameter, Material m)
    {
        var d = b - a; if (d.sqrMagnitude < .000001f) return;
        Form(root, label, PrimitiveType.Cylinder, (a + b) / 2, Quaternion.FromToRotation(Vector3.up, d.normalized),
            new Vector3(diameter, d.magnitude / 2, diameter), m);
    }

    static Mesh cobble;
    static Mesh Cobble()
    {
        if (cobble) return cobble;
        Dir(Shared); string path = Shared + "/TumbledStone.asset";
        cobble = AssetDatabase.LoadAssetAtPath<Mesh>(path); if (cobble) return cobble;
        const int n = 13;
        var v = new List<Vector3>(); var tri = new List<int>();
        float[] radius = { .34f, .49f, .50f, .39f }, y = { -.46f, -.25f, .17f, .44f };
        for (int j = 0; j < 4; ++j) for (int i = 0; i < n; ++i)
        {
            float a = 2 * Mathf.PI * i / n, r = radius[j] * (1 + .075f * Mathf.Sin(3 * a + .4f) + .042f * Mathf.Cos(5 * a));
            v.Add(new Vector3(r * Mathf.Cos(a), y[j] + .031f * Mathf.Sin(2 * a + j), r * Mathf.Sin(a)));
            if (j == 0) continue;
            int b = (j - 1) * n + i, c = (j - 1) * n + (i + 1) % n;
            tri.AddRange(new[] { b, b + n, c, c, b + n, c + n });
        }
        int cap = v.Count; v.Add(Vector3.up * .49f); v.Add(Vector3.down * .49f);
        for (int i = 0; i < n; ++i) tri.AddRange(new[] { cap, 3 * n + (i + 1) % n, 3 * n + i, cap + 1, i, (i + 1) % n });
        cobble = new Mesh { name = "TumbledStone" }; cobble.SetVertices(v); cobble.SetTriangles(tri, 0);
        cobble.RecalculateNormals(); cobble.RecalculateBounds(); AssetDatabase.CreateAsset(cobble, path); return cobble;
    }
    internal static GameObject Pebble(Transform root, string label, Vector3 pos, Vector3 size, float yaw, Material mat)
    {
        var g = new GameObject(label); g.transform.SetParent(root, false);
        g.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0)); g.transform.localScale = size;
        g.AddComponent<MeshFilter>().sharedMesh = Cobble(); g.AddComponent<MeshRenderer>().sharedMaterial = mat; return g;
    }
}
