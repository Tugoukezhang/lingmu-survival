using System.IO;
using Lingmu.Game;
using Lingmu.UI;
using Lingmu.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using static SceneKit;

public static class LingmuScenes
{
    const string HouseDir = "Assets/Generated/House";
    const string PaintVersion = "Lingmu-pigments-5";
    static readonly Quaternion I = Quaternion.identity;
    static float E(float a, float b, float x)
    {
        float t = Mathf.InverseLerp(a, b, x); return t * t * (3 - 2 * t);
    }

    [MenuItem("Lingmu/Build All Scenes")]
    public static void BuildAll()
    {
        AssetDatabase.Refresh(); EnsureSharedMaterials(); LingmuModelImport.FixClips(); UpdateLibrary();
        BuildTitle(); HomeIslandBuilder.Build(); BuildExpedition(); BuildTown(); BuildHouse(); UpdateGrading();
        AuditBuiltScenes();
        AssetDatabase.SaveAssets(); Debug.Log("[Lingmu] all scenes built");
    }

    public static void RebuildScenesOnly()
    {
        BuildTitle(); HomeIslandBuilder.Build(); BuildExpedition(); BuildTown(); BuildHouse();
        AuditBuiltScenes();
        AssetDatabase.SaveAssets(); Debug.Log("[Lingmu] scenes rebuilt");
    }

    static void AuditBuiltScenes()
    {
        foreach (var sName in new[] { "HomeIsland", "Town", "House" })
        {
            EditorSceneManager.OpenScene($"Assets/Scenes/{sName}.unity", OpenSceneMode.Single);
            int floating = 0, sunken = 0;
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || r.name.Contains("shadow") || r.name.Contains("water") || r.name.Contains("sun") ||
                    r.name.Contains("window") || r.name.Contains("beam") || r.name.Contains("crown") || r.name.Contains("plaster") ||
                    r.name.Contains("airship") || r.name.Contains("mist") || r.name.Contains("cloud") || r.name.Contains("lamp light")) continue;
                if (r.transform.parent && (r.transform.parent.name.Contains("Wall") || r.transform.parent.name.Contains("Room") || r.transform.parent.name.Contains("abutment"))) continue;
                var b = r.bounds;
                if (b.size.sqrMagnitude < 0.001f) continue;
                if (b.min.y > 2.2f) { floating++; Debug.LogWarning($"[Audit:{sName}] high object '{r.name}' min.y={b.min.y:F2} at {b.center}"); }
                if (b.max.y < -2.5f && !r.name.Contains("Cliff") && !r.name.Contains("keel")) { sunken++; Debug.LogWarning($"[Audit:{sName}] sunken object '{r.name}' max.y={b.max.y:F2}"); }
            }
            Debug.Log($"[Audit:{sName}] clean check finished (floating={floating}, sunken={sunken})");
        }
    }
    static UnityEngine.SceneManagement.Scene NewScene() =>
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

    [MenuItem("Lingmu/Build Title")]
    public static void BuildTitle()
    {
        var scene = NewScene(); var L = HomeIslandLayout.Generate(); var gen = Folder("Title");
        HomeIslandBuilder.BuildWorld(L, gen);
        var go = new GameObject("Main Camera") { tag = "MainCamera" };
        var cam = go.AddComponent<Camera>(); cam.fieldOfView = 42; cam.nearClipPlane = .2f; cam.farClipPlane = 600;
        go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>().renderPostProcessing = true;
        var c = L.CottageRect; var stage = new GameObject("Stage").AddComponent<TitleStage>();
        stage.focus = HomeIslandLayout.TileToWorld(c.x + c.w / 2f - .5f, c.y + c.h / 2f + .5f);
        stage.heroAt = HomeIslandLayout.TileToWorld(c.x + c.w / 2f + 1.35f, c.y + c.h + 2.0f);
        Grading(gen); new GameObject("Title").AddComponent<TitleUI>(); SaveScene(scene, "Title");
    }

    [MenuItem("Lingmu/Build Expedition")]
    public static void BuildExpedition()
    {
        var scene = NewScene(); var gen = Folder("Expedition"); var sun = SkyAndSun(gen);
        CloudSea(gen, new Vector3(20, 0, -15));
        var (player, mover) = MakePlayer(new Vector3(20, 0, -20), null);
        MakeCamera(player, mover); Grading(gen);
        var exp = new GameObject("Expedition").AddComponent<ExpeditionArea>();
        exp.dockPrefab = Asset(Props + "C13_dock");
        AddGame(player, sun); SaveScene(scene, "Expedition");
    }

    // 12-12 (QR, review round 9): Give the sign the old lamp tile, clear of the bench lantern (11.10, 8.05) 建议
    static readonly Vector2 ShopSign = new(11.10f, 8.05f);

    [MenuItem("Lingmu/Build Town")]
    public static void BuildTown()
    {
        var scene = NewScene(); var gen = Folder("Town"); var sun = SkyAndSun(gen);
        int W = TownArea.W, H = TownArea.H;
        var (east, north) = TownArea.Bridges(); var plaza = new Vector2(W / 2f, H / 2f);
        var ground = new GameObject("Island"); ground.SetActive(false);
        ground.AddComponent<IslandTerrain>().preset = "town";
        var walk = ground.AddComponent<IslandWalkMap>(); walk.Init(W, H, TownArea.Land);
        // 12-12 (QT, precision round): Hand-place the pockets in terrain metres between the north gate, shop, benches and bridge approach. 建议
        var grass = ground.AddComponent<GrassField>(); grass.seed = 777;
        grass.streetPockets = new Vector2[]
        {
            new(14.95f, 3.5f), new(19.8f, 5.25f), new(15.02f, 6.1f), new(19.5f, 6.85f),
            new(7.4f, 9.9f), new(9.2f, 11.1f), new(11.35f, 12.12f), new(12.6f, 12.93f),
            new(13f, 14.8f), new(20.35f, 14.9f), new(21.9f, 12.68f), new(23.8f, 12.7f),
            new(25.2f, 12.52f), new(27.2f, 9.4f), new(28.7f, 12.8f), new(29.1f, 9.72f)
        };
        CloudSea(gen, new Vector3(plaza.x, 0, -plaza.y));
        var props = new GameObject("Props").transform;
        foreach (var h in TownArea.Houses)
        {
            Place(props, Props + (h.npc == "granny" ? "C02_bld_shop_granny" : h.npc == "ali" ? "C03_bld_workshop" : "C04_bld_lab"),
                h.x + h.w / 2f - .5f, h.y + h.h / 2f - .5f, 4.6f, Fit.Width, h.yaw);
            for (int y = h.y; y < h.y + h.h; ++y) for (int x = h.x; x < h.x + h.w; ++x) walk.Block(x, y);
            string who = h.npc == "granny" ? "B01_npc_granny" : h.npc == "ali" ? "B02_npc_ali" : "B03_npc_lumi";
            float npcSy = h.sy + (h.y < H / 2 ? .28f : -.28f); // keep skirt/feet clear of shop porch fruit crates & planks
            // 12-05 review: the rig_pet.py residents face their root's -Z, and NpcIdle / the ending turn their own transform,
            // so they greeted with their backs and walked backwards. A holder carries NpcIdle; the model inside is turned 180.
            float facing = h.y < H / 2 ? 180 : 0;
            var model = Place(props, Chars + who, h.sx, npcSy, 1.3f, Fit.Height, facing + 180);
            var anim = model.GetComponentInChildren<Animator>() ?? model.AddComponent<Animator>();
            anim.runtimeAnimatorController = Locomotion(Chars + who); anim.applyRootMotion = false;
            var npc = new GameObject(who);
            npc.transform.SetParent(props, false);
            npc.transform.SetPositionAndRotation(HomeIslandLayout.TileToWorld(h.sx, npcSy), Quaternion.Euler(0, facing, 0));
            model.transform.SetParent(npc.transform, true); model.name = "model";
            npc.AddComponent<NpcIdle>(); walk.Block(h.sx, h.sy);
        }
        var fountain = Place(props, Props + "C06_fountain", plaza.x - .5f, plaza.y - .5f, 2.2f, Fit.Width, 0);
        BuildTownFountain(fountain);
        foreach (var (x, y) in new[] { (-1, -1), (0, -1), (-1, 0), (0, 0) }) walk.Block((int)plaza.x + x, (int)plaza.y + y);
        // 12-12 (QR, review round 9): Light the plaza end of the walk, leaving just the bench lantern by the stall (-3.95, .80) 建议
        foreach (var (dx, dy, byKerb) in new[] { (-3.95f, .80f, true), (5.5f, -3f, false), (-5.5f, 3f, false), (5.5f, 3f, false) })
        {
            float x = plaza.x + dx - .5f, y = plaza.y + dy - .5f;
            var lamp = Place(props, Props + "C14_lamp", x, y, 1.8f, Fit.Height, 0);
            OutdoorFixture.Attach(lamp, OutdoorFixture.Surface.Lamp).streetLamp = true;
            // 12-12 (QR, review round 9): Keep the sign's blocked tile and seeded grass. Only the fitted foot blocks the kerb (.13 m radius) 建议
            if (byKerb)
            {
                SolidBody.Add(lamp, .13f).prop = true;
                walk.Block(Mathf.FloorToInt(ShopSign.x + .5f), Mathf.FloorToInt(ShopSign.y + .5f));
            }
            else walk.Block(Mathf.FloorToInt(x + .5f), Mathf.FloorToInt(y + .5f));
        }
        RopeBridge(props, east.x + .5f, east.y, 1); RopeBridge(props, north.x, north.y - .5f, 0, broken: true);
        ground.SetActive(true);
        var (player, mover) = MakePlayer(HomeIslandLayout.TileToWorld(east.x - 1, east.y), walk);
        var orbit = MakeCamera(player, mover).GetComponent<Lingmu.Player.OrbitCamera>();
        orbit.yaw = 42 * Mathf.Deg2Rad; orbit.Snap();
        Grading(gen);
        var area = new GameObject("Town").AddComponent<TownArea>(); area.walk = walk;
        BuildTownStreet(props, ground.GetComponent<IslandTerrain>(), north, area);
        AddGame(player, sun); AssetDatabase.SaveAssets(); SaveScene(scene, "Town");
    }

    static void BuildTownFountain(GameObject fountain)
    {
        var bounds = Bounds(fountain);
        float waterY = bounds.min.y + .302f * bounds.size.y;
        // The imported FBX includes a painted, solid jet. Clip it in both the colour and shadow passes.
        var stoneShader = Shader.Find("Lingmu/FountainBase");
        foreach (var renderer in fountain.GetComponentsInChildren<MeshRenderer>())
        {
            var materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                var source = materials[i];
                var stone = new Material(stoneShader) { name = "Fountain basin" };
                stone.SetTexture("_BaseMap", source.mainTexture);
                stone.SetTextureScale("_BaseMap", source.mainTextureScale);
                stone.SetTextureOffset("_BaseMap", source.mainTextureOffset);
                stone.SetFloat("_ClipY", bounds.min.y + .348f * bounds.size.y);
                stone.SetFloat("_WaterY", waterY);
                materials[i] = stone;
            }
            renderer.sharedMaterials = materials;
            PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
        }
        var surface = new GameObject("fountain pool");
        surface.SetActive(false);
        surface.transform.position = new Vector3(bounds.center.x, waterY, bounds.center.z);
        surface.transform.SetParent(fountain.transform, true); // preserve world metres under the fitted FBX
        var stoneLip = Resources.Load<Material>("Materials/Stone");
        LingmuDressKit.Form(surface.transform, "喷口底座", PrimitiveType.Cylinder, surface.transform.position + Vector3.up * .04f,
            I, new Vector3(.23f, .042f, .23f), stoneLip);
        LingmuDressKit.Form(surface.transform, "喷口", PrimitiveType.Cylinder, surface.transform.position + Vector3.up * .095f,
            I, new Vector3(.15f, .031f, .15f), stoneLip);
        var water = surface.AddComponent<WaterDisc>();
        water.radius = .43f * Mathf.Max(bounds.size.x, bounds.size.z);
        water.spoutHeight = .37f * bounds.size.y;
        water.streamMaterial = new Material(Shader.Find("Lingmu/FountainWater")) { name = "Fountain threads" };
        surface.SetActive(true);
    }

    // Bake each group by material. The generated meshes belong to this scene. The player loads
    // ordinary renderers, with no colliders, loose paving objects or runtime mesh combining.
    sealed class TownStreetMesh
    {
        public readonly Transform root;
        readonly System.Collections.Generic.Dictionary<Material, System.Collections.Generic.List<CombineInstance>> parts = new();
        public TownStreetMesh(Transform root) { this.root = root; }

        public void Put(Mesh mesh, Material material, Vector3 position, Vector3 size, Vector3 tilt = default)
        {
            if (!parts.TryGetValue(material, out var list)) parts.Add(material, list = new());
            list.Add(new CombineInstance { mesh = mesh, transform = Matrix4x4.TRS(position, Quaternion.Euler(tilt), size) });
        }

        public void Bake()
        {
            foreach (var pair in parts)
            {
                var mesh = new Mesh { name = root.name + " · " + pair.Key.name };
                mesh.CombineMeshes(pair.Value.ToArray());
                var piece = PropFx.Child(root, pair.Key.name, Vector3.zero).gameObject;
                piece.AddComponent<MeshFilter>().sharedMesh = mesh;
                piece.AddComponent<MeshRenderer>().sharedMaterial = pair.Key;
            }
        }
    }

    // 12-07 night (GPT round 4 #1: "the bare bench slats sit beside rounded, shaded produce crates ... give the exposed timber
    // edges the crates' small bevel"): a board of real size (put it with scale 1) whose twelve edges are cut at 45° by
    // `chamfer` metres, flat shaded, so each edge catches its own light. 44 triangles; uv 0–1 across each face like a cube.
    static readonly System.Collections.Generic.Dictionary<(Vector3, float), Mesh> planks = new();
    // 12-08: a low unit sphere (12 x 5, 96 triangles) for soft cloth scallops; the built-in sphere is 768 and the street
    // has a triangle budget (HomeIslandPlayTests: street + pond water <= 22,000)
    static Mesh pillow;
    static Mesh Pillow()
    {
        if (pillow) return pillow;
        // 12-12 (QQ): only the street-facing half (-z) is built — the back half faced into the canopy and was never seen.
        // Same angular steps as the old 12-segment ring, so outline and front shading are unchanged: 48 triangles instead of
        // 96, which pays for the chamfered stall crates and notice board within the town's triangle budget
        const int lon = 6, lat = 5;
        var v = new System.Collections.Generic.List<Vector3>(); var uv = new System.Collections.Generic.List<Vector2>();
        var t = new System.Collections.Generic.List<int>();
        for (int j = 0; j <= lat; ++j)
            for (int i = 0; i <= lon; ++i)
            {
                float th = Mathf.PI * j / lat, ph = Mathf.PI + Mathf.PI * i / lon;
                v.Add(.5f * new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph)));
                uv.Add(new Vector2((float)i / lon, 1 - (float)j / lat));
            }
        for (int j = 0; j < lat; ++j)
            for (int i = 0; i < lon; ++i)
            {
                int a = j * (lon + 1) + i, b = a + lon + 1;
                if (j > 0) { t.Add(a); t.Add(a + 1); t.Add(b); }
                if (j < lat - 1) { t.Add(a + 1); t.Add(b + 1); t.Add(b); }
            }
        pillow = new Mesh { name = "pillow" };
        pillow.SetVertices(v); pillow.SetUVs(0, uv); pillow.SetTriangles(t, 0);
        pillow.RecalculateNormals(); pillow.RecalculateBounds(); return pillow;
    }
    // 12-08 (QO, GPT round 7 #7: "nearly every mound has a closed contour, so the bed looks laid on the earth rather than set
    // into it"): a soil mound of real size (put it with scale 1) whose slope is zero at its rim, so it rises out of the ground
    // with no steep side to shade into a ring: a flat top inside `flat` of the radius, a smoothstep shoulder out to the rim.
    // Built at size (not scaled), so its normals follow the real shape. 5 rings x 14: 126 triangles
    static readonly System.Collections.Generic.Dictionary<(Vector3, float), Mesh> mounds = new();
    static Mesh Mound(Vector3 size, float flat)
    {
        if (mounds.TryGetValue((size, flat), out var made) && made) return made;
        const int rings = 5, seg = 14;
        var v = new System.Collections.Generic.List<Vector3> { new(0, size.y, 0) };
        var uv = new System.Collections.Generic.List<Vector2> { new(.5f, .5f) };
        var t = new System.Collections.Generic.List<int>();
        for (int r = 1; r <= rings; ++r)
        {
            float k = (float)r / rings, h = 1 - Mathf.Clamp01((k - flat) / (1 - flat)); h = h * h * (3 - 2 * h);
            for (int i = 0; i < seg; ++i)
            {
                float a = 2 * Mathf.PI * i / seg, x = Mathf.Cos(a) * k * .5f, z = Mathf.Sin(a) * k * .5f;
                v.Add(new Vector3(x * size.x, h * size.y, z * size.z)); uv.Add(new Vector2(.5f + x, .5f + z));
            }
        }
        // clockwise from above (Unity's front face): centre, next, this
        for (int i = 0; i < seg; ++i) { t.Add(0); t.Add(1 + (i + 1) % seg); t.Add(1 + i); }
        for (int r = 1; r < rings; ++r)
            for (int i = 0; i < seg; ++i)
            {
                int a = 1 + (r - 1) * seg + i, b = 1 + (r - 1) * seg + (i + 1) % seg, c = a + seg, d = b + seg;
                t.Add(a); t.Add(b); t.Add(d); t.Add(a); t.Add(d); t.Add(c);
            }
        var m = new Mesh { name = "soil mound" };
        m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
        m.RecalculateNormals(); m.RecalculateBounds(); m.RecalculateTangents();
        return mounds[(size, flat)] = m;
    }
    static Mesh Plank(Vector3 size, float chamfer)
    {
        if (planks.TryGetValue((size, chamfer), out var made) && made) return made;
        var h = size * .5f; float c = Mathf.Min(chamfer, .45f * Mathf.Min(size.x, Mathf.Min(size.y, size.z)));
        var v = new System.Collections.Generic.List<Vector3>(); var n = new System.Collections.Generic.List<Vector3>();
        var uv = new System.Collections.Generic.List<Vector2>(); var t = new System.Collections.Generic.List<int>();
        Vector3 Axis(int a, float s) { var e = Vector3.zero; e[a] = s; return e; }
        void Poly(Vector3 normal, params Vector3[] p)
        {
            int dom = Mathf.Abs(normal.x) >= Mathf.Abs(normal.y) && Mathf.Abs(normal.x) >= Mathf.Abs(normal.z) ? 0 : Mathf.Abs(normal.y) >= Mathf.Abs(normal.z) ? 1 : 2;
            int ua = dom == 0 ? 2 : 0, va = dom == 1 ? 2 : 1;
            int k = v.Count;
            foreach (var q in p) { v.Add(q); n.Add(normal); uv.Add(new Vector2((q[ua] + h[ua]) / size[ua], (q[va] + h[va]) / size[va])); }
            for (int i = 1; i + 1 < p.Length; i++)
            {
                bool flip = Vector3.Dot(Vector3.Cross(p[i] - p[0], p[i + 1] - p[0]), normal) < 0;
                t.AddRange(flip ? new[] { k, k + i, k + i + 1 } : new[] { k, k + i + 1, k + i });
            }
        }
        for (int a = 0; a < 3; a++)
        {
            int b = (a + 1) % 3, d = (a + 2) % 3;
            for (int s = -1; s <= 1; s += 2)
            {
                // the face, inset by the chamfer on all four sides
                Vector3 F(float sb, float sd) => Axis(a, s * h[a]) + Axis(b, sb * (h[b] - c)) + Axis(d, sd * (h[d] - c));
                Poly(Axis(a, s), F(-1, -1), F(1, -1), F(1, 1), F(-1, 1));
                // the edge strip between this face and the next axis' face (each strip once: a with b)
                for (int sb = -1; sb <= 1; sb += 2)
                {
                    Vector3 E(float sd, bool onA) => Axis(a, s * (onA ? h[a] : h[a] - c)) + Axis(b, sb * (onA ? h[b] - c : h[b])) + Axis(d, sd * (h[d] - c));
                    Poly((Axis(a, s) + Axis(b, sb)).normalized, E(-1, true), E(1, true), E(1, false), E(-1, false));
                }
            }
        }
        for (int sx = -1; sx <= 1; sx += 2) for (int sy = -1; sy <= 1; sy += 2) for (int sz = -1; sz <= 1; sz += 2)
            Poly(new Vector3(sx, sy, sz).normalized,
                new Vector3(sx * h.x, sy * (h.y - c), sz * (h.z - c)), new Vector3(sx * (h.x - c), sy * h.y, sz * (h.z - c)),
                new Vector3(sx * (h.x - c), sy * (h.y - c), sz * h.z));
        var m = new Mesh { name = $"Plank {size.x:0.###}×{size.y:0.###}×{size.z:0.###}" };
        m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateBounds(); m.RecalculateTangents();
        return planks[(size, chamfer)] = m;
    }

    // 12-12 (QR, review round 9): Overlap four rounded washes of meadow green, with a broken light vein and a soft cutout edge 建议
    static Color FlowerRosette(float u, float v)
    {
        var p = new Vector2(u - .5f, v - .5f);
        float grain = Mathf.PerlinNoise(u * 19, v * 24) - .5f;
        Color result = Color.clear;
        for (int i = 0; i < 4; i++)
        {
            float a = .48f + i * 1.61f;
            var axis = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            float t = Vector2.Dot(p, axis) / (i % 2 == 0 ? .46f : .40f);
            float side = (p.y * axis.x - p.x * axis.y) / .155f + .09f * Mathf.Sin(t * 4 + i);
            float end = (t - .45f) / .55f;
            float alpha = 1 - E(.92f, 1.06f, end * end + side * side + .07f * grain);
            if (alpha <= 0) continue;
            float wash = .20f + .58f * t - .12f * side + .15f * grain;
            var c = Color.Lerp(LingmuDressKit.Ink(0x426741), LingmuDressKit.Ink(0x87aa60), wash);
            float vein = (1 - E(.02f, .13f, Mathf.Abs(side))) * E(.04f, .28f, t) * (1 - E(.62f, .91f, t));
            c = Color.Lerp(c, LingmuDressKit.Ink(0xb9ca82), vein * (.52f + grain * .36f));
            c.a = Mathf.Max(result.a, alpha);
            result = Color.Lerp(result, c, result.a > 0 ? alpha : 1);
        }
        return result;
    }

    // 12-12 (QS, review round 10): Turn the timbers, wraps, brass and bank stones on eight sides. Open wrap edges sink into the wood. 建议
    static Mesh BridgeTurn(bool capped, params Vector2[] profile)
    {
        const int sides = 8;
        var v = new System.Collections.Generic.List<Vector3>();
        var uv = new System.Collections.Generic.List<Vector2>();
        var tri = new System.Collections.Generic.List<int>();
        foreach (var ring in profile)
        {
            int first = v.Count;
            for (int i = 0; i < sides; i++)
            {
                float a = 2 * Mathf.PI * i / sides;
                v.Add(new Vector3(ring.x * Mathf.Cos(a), ring.y, ring.x * Mathf.Sin(a)));
                uv.Add(new Vector2(.5f + .5f * Mathf.Cos(a), .5f + ring.y));
                if (first == 0) continue;
                int b = first + i, c = first + (i + 1) % sides;
                tri.AddRange(new[] { b - sides, b, c - sides, c - sides, b, c });
            }
        }
        // 12-12 (QS, review round 10): Split the end grain for flat normals. Keep upper caps in the moss at the top of the stone sheet. 建议
        if (capped) foreach (int end in new[] { 0, v.Count - sides })
        {
            int k = v.Count;
            for (int i = 0; i < sides; i++)
            {
                var p = v[end + i]; v.Add(p); uv.Add(new Vector2(.5f + p.x, .5f + .85f * p.y + .24f * p.z));
                if (i > 1) tri.AddRange(end == 0 ? new[] { k, k + i - 1, k + i } : new[] { k, k + i, k + i - 1 });
            }
        }
        // 12-12 (QS, review round 10): Supply the normal-mapped bank stones with a tangent basis as well.
        var m = new Mesh { name = "bridge turning" };
        m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0); m.RecalculateNormals(); m.RecalculateTangents(); return m;
    }

    static void BuildTownStreet(Transform props, IslandTerrain terrain, Vector2Int north, TownArea area)
    {
        var street = PropFx.Child(props, "示范街", Vector3.zero);
        var groups = new System.Collections.Generic.List<TownStreetMesh>();
        TownStreetMesh Group(Transform parent, string label, Vector3 local, float yaw = 0)
        {
            var t = PropFx.Child(parent, label, local);
            t.localRotation = Quaternion.Euler(0, yaw, 0);
            var batch = new TownStreetMesh(t); groups.Add(batch); return batch;
        }
        TownStreetMesh Plot(string label, float tx, float ty, float yaw = 0)
        {
            var at = HomeIslandLayout.TileToWorld(tx, ty);
            at.y = terrain.SurfaceHeightAt(at.x, -at.z);
            return Group(street, label, at, yaw);
        }
        Material Trim(string name) => AssetDatabase.LoadAssetAtPath<Material>($"{LingmuDressKit.Shared}/{name}.mat");
        Material Paint(string name, Material fallback) => AssetDatabase.LoadAssetAtPath<Material>($"{HouseDir}/{name}.mat") ?? fallback;
        var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        var cylinder = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
        var card = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
        var pebble = AssetDatabase.LoadAssetAtPath<Mesh>(LingmuDressKit.Shared + "/TumbledStone.asset");
        var wood = Trim("Bridge cedar"); var bark = Trim("Cedar bark"); var stone = Trim("Dressed sandstone");
        var slate = Trim("River slate"); var moss = Trim("Islet moss"); var green = Trim("Islet meadow");
        var cream = Trim("Sign cream"); var brass = Paint("Brushed brass", Trim("Cedar end grain"));
        var red = Paint("Book rose", bark); var clay = Paint("Terracotta", wood);
        var soil = Resources.Load<Material>("Materials/SoilDry");
        var leaf = Resources.Load<Material>("Materials/CropLeaf");
        // 12-12 (QR, review round 9): Share one flower-only cutout across the beds and tubs. Keep the crop and sign artwork intact (128 px) 建议
        var rosette = new Material(leaf) { name = "花叶丛" };
        rosette.SetTexture("_BaseMap", Illustration("Assets/Resources/Textures/Town", "flower_rosette", 128, 128, true, FlowerRosette));
        var daisy = Resources.Load<Material>("Materials/FlowerDaisy");
        var pink = Resources.Load<Material>("Materials/FlowerPink");
        var lampGlass = new Material(Resources.Load<Material>("Materials/LitEmissive")) { name = "广场灯玻璃" };
        lampGlass.SetColor("_BaseColor", new Color(1f, .86f, .57f));
        lampGlass.SetColor("_EmissionColor", new Color(.52f, .29f, .11f));

        // 12-07 (GPT review "oversized slabs with razor-straight raised edges read as loose panels, especially where they meet
        // the rounded cobbles; reuse the cottage path stones"): the street's slab course, its slate kerbs and the three
        // door slabs are gone; IslandTerrain lays the same fitted flagstones on the town's paths as on the home island.

        // 12-12 (QS, review round 10): Roll the cedar ends and sink the brace feet into the posts. The old outward tops left the lower ends hanging. 建议
        var gate = Plot("北桥风铃门", north.x, north.y + .48f);
        var timber = BridgeTurn(true, new(.32f, -.5f), new(.5f, -.476f), new(.5f, .476f), new(.32f, .5f));
        var wrap = BridgeTurn(false, new(.38f, -.5f), new(.5f, 0), new(.38f, .5f));
        // 12-12 (QS, review round 10): A low bevel seats the round posts. Reuse the chime profile for both braces. 建议
        var footing = BridgeTurn(true, new(.48f, -.5f), new(.50f, .29f), new(.37f, .5f));
        var tube = BridgeTurn(true, new(.5f, -.5f), new(.5f, .5f));
        var hemp = Trim("Hemp");
        gate.Put(timber, wood, new(0, 2.99f, 0), new(.33f, 3.66f, .39f), new(0, 0, 90));
        for (int s = -1; s <= 1; s += 2)
        {
            float x = s * 1.34f;
            // 12-12 (QS, review round 10): The two angled logs enter their post and beam at both ends. 建议
            gate.Put(footing, slate, new(x, .15f, 0), new(.49f, .36f, .51f), new(0, 22.5f, 0));
            gate.Put(timber, bark, new(x, 1.60f, 0), new(.28f, 2.83f, .30f));
            gate.Put(tube, wood, new(s * 1.02f, 2.595f, 0), new(.19f, .95f, .20f), new(0, 0, s * 44));
            // 12-12 (QS, review round 10): Paired turns grip both axes, with a crossed tie on the plaza side of the joint. 建议
            for (int k = -1; k <= 1; k += 2)
            {
                gate.Put(wrap, hemp, new(x, 2.70f + k * .053f, 0), new(.35f, .12f, .37f), new(0, 0, s * 5));
                gate.Put(wrap, hemp, new(x + k * .055f, 2.99f, 0), new(.40f, .126f, .46f), new(0, 0, 90 - s * 4));
                var tie = new Vector3(k * .18f, .36f, -.06f);
                gate.Put(cube, hemp, new(x, 2.85f, -.163f + k * .012f), new(.049f, tie.magnitude, .043f),
                    Quaternion.FromToRotation(Vector3.up, tie).eulerAngles);
            }
        }
        // 12-12 (QS, review round 10): Pay for the lashings with smaller chime meshes at the same pivot and full heights. 建议
        var bells = Group(gate.root, "桥头大风铃", new(0, 2.87f, 0));
        area.bridgeChime = bells.root;
        bells.Put(tube, brass, new(0, -.08f, 0), new(.58f, .12f, .38f));
        for (int i = -1; i <= 1; i++)
        {
            float h = .40f + .09f * (i + 1);
            // 12-12 (QS, review round 10): Seat the tube just inside the underside of the brass cap. 建议
            bells.Put(tube, brass, new(i * .17f, -.13f - h / 2, 0), new(.09f, h, .09f));
        }
        bells.Put(cube, cream, new(0, -.67f, 0), new(.024f, .34f, .024f));
        bells.Put(cube, red, new(0, -.91f, 0), new(.17f, .27f, .035f), new(0, 0, -7));

        void Flowers(TownStreetMesh g, Vector3 at, float spread, Material petals)
        {
            for (int i = 0; i < 7; i++)
            {
                float a = i * 2.40f, r = spread * Mathf.Sqrt(i / 6f);
                var p = at + new Vector3(Mathf.Cos(a) * r, .04f * Mathf.Sin(a), Mathf.Sin(a) * r * .70f);
                // 12-12 (QR, review round 9): Nest heads in low rosettes facing the walk (60° tilt, ±45° yaw, .36 × .34 m, .07/.14 m) 建议
                float turn = 45 * Mathf.Sin(a);
                g.Put(card, rosette, p + Vector3.up * .07f, new(.36f, .34f, 1), new(60, turn, 0));
                g.Put(card, petals, p + Vector3.up * .14f, new(.19f, .19f, 1), new(52, turn, 0));
            }
        }
        void Bench(string label, float x, float y, float yaw, int lampSide)
        {
            var g = Plot(label, x, y, yaw);
            // 12-06 (GPT review): front legs pegged through the arm tips and a turned lantern echo Granny's handmade shopfront.
            float rake = Mathf.Tan(10 * Mathf.Deg2Rad);
            for (int s = -1; s <= 1; s += 2)
            {
                float side = s * .76f;
                g.Put(cylinder, bark, new(side, .346f, -.20f), new(.07f, .347f, .07f), new(4, 0, 0));
                g.Put(cylinder, bark, new(side, .21f, .175f), new(.07f, .213f, .07f), new(-4, 0, 0));
                g.Put(cylinder, bark, new(side, .67f, .16f + .25f * rake), new(.07f, .256f, .07f), new(10, 0, 0));
                g.Put(cylinder, bark, new(side, .383f, 0), new(.05f, .21f, .05f), new(90, 0, 0));
                g.Put(Plank(new(.07f, .05f, .46f), .01f), wood, new(side, .64f, .015f), Vector3.one);
            }
            for (int i = 0; i < 4; i++)
            {
                float z = (i - 1.5f) * .12f, top = .44f + (i == 0 || i == 3 ? .012f : 0);
                g.Put(Plank(new(1.56f, .045f, .10f), .011f), wood, new(0, top - .0225f, z), Vector3.one);   // 12-07 night: bevelled boards (Plank)
                g.Put(cylinder, wood, new(0, top - .033f, z - .035f), new(.044f, .778f, .044f), new(0, 0, 90));
            }
            for (int i = 0; i < 2; i++)
            {
                float h = .62f + i * .18f;
                g.Put(Plank(new(1.56f, .11f, .04f), .01f), wood, new(0, h, .12f + (h - .42f) * rake), Vector3.one, new(10, 0, 0));
            }
            g.Put(Plank(new(1.62f, .06f, .06f), .012f), wood, new(0, .945f, .16f + .525f * rake), Vector3.one, new(10, 0, 0));
            // 12-07 (GPT + Antigravity review: "a drum lamp on a grey puck looks like a blockout prop beside the carved
            // storefront; reuse the shop's lamp head"): a slim dark post on a stepped wooden foot, a square glass lantern
            // with corner posts and a pyramid roof under the brass finial, like the lamp on Granny's porch.
            float lx = lampSide * 1.18f, lz = .05f;
            g.Put(pebble, moss, new(lx + lampSide * .16f, .036f, -.02f), new(.20f, .08f, .16f), new(0, lampSide * 24, 0));
            g.Put(cube, bark, new(lx, .03f, lz), new(.17f, .06f, .17f));
            g.Put(cube, bark, new(lx, .085f, lz), new(.115f, .05f, .115f));
            g.Put(cylinder, bark, new(lx, .78f, lz), new(.07f, .67f, .07f));
            g.Put(cube, bark, new(lx, 1.465f, lz), new(.09f, .04f, .09f));
            g.Put(cube, bark, new(lx, 1.495f, lz), new(.20f, .024f, .20f));
            g.Put(cube, lampGlass, new(lx, 1.605f, lz), new(.15f, .20f, .15f));
            for (int sx = -1; sx <= 1; sx += 2) for (int sz = -1; sz <= 1; sz += 2)
                g.Put(cube, bark, new(lx + sx * .076f, 1.605f, lz + sz * .076f), new(.024f, .22f, .024f));
            g.Put(cube, bark, new(lx, 1.715f, lz), new(.20f, .024f, .20f));
            // a four-sided roof, flat shaded (each face its own corners and normal)
            Vector3[] corner = { new(-.5f, 0, -.5f), new(.5f, 0, -.5f), new(.5f, 0, .5f), new(-.5f, 0, .5f) };
            var roofV = new System.Collections.Generic.List<Vector3>(); var roofN = new System.Collections.Generic.List<Vector3>();
            var roofT = new System.Collections.Generic.List<int>();
            var apex = new Vector3(0, 1, 0);
            for (int i = 0; i < 4; i++)
            {
                Vector3 p0 = corner[i], p1 = corner[(i + 1) % 4];
                var nrm = Vector3.Cross(apex - p0, p1 - p0).normalized;
                if (Vector3.Dot(nrm, (p0 + p1) * .5f) < 0) nrm = -nrm;
                int k = roofV.Count; roofV.AddRange(new[] { p0, apex, p1 }); roofN.AddRange(new[] { nrm, nrm, nrm });
                if (Vector3.Dot(Vector3.Cross(apex - p0, p1 - p0), nrm) > 0) roofT.AddRange(new[] { k, k + 1, k + 2 });
                else roofT.AddRange(new[] { k, k + 2, k + 1 });
            }
            int baseAt = roofV.Count;
            foreach (var c in corner) { roofV.Add(c); roofN.Add(Vector3.down); }
            roofT.AddRange(new[] { baseAt, baseAt + 1, baseAt + 2, baseAt, baseAt + 2, baseAt + 3 });
            var roof = new Mesh { name = "Lantern roof", vertices = roofV.ToArray(), normals = roofN.ToArray(),
                uv = new Vector2[roofV.Count], triangles = roofT.ToArray() };   // uv: merges with the textured wood parts
            g.Put(roof, bark, new(lx, 1.727f, lz), new(.27f, .13f, .27f));

            const int slices = 7;
            var unit = new Vector3[2 + 3 * slices]; var faces = new System.Collections.Generic.List<int>(18 * slices);
            unit[0] = Vector3.up; unit[1] = Vector3.down;
            for (int i = 0; i < slices; i++)
            {
                float a = i * (2 * Mathf.PI / slices);
                Vector3 rim = new(Mathf.Cos(a), 0, Mathf.Sin(a));
                int k = 2 + 3 * i, n = 2 + 3 * ((i + 1) % slices);
                unit[k] = (rim + Vector3.up).normalized; unit[k + 1] = rim; unit[k + 2] = (rim + Vector3.down).normalized;
                faces.AddRange(new[] { 0, n, k, k, n, k + 1, n, n + 1, k + 1,
                    k + 1, n + 1, k + 2, n + 1, n + 2, k + 2, 1, k + 2, n + 2 });
            }
            var sphere = new Mesh { name = "Lantern finial", vertices = unit, normals = unit, uv = new Vector2[unit.Length], triangles = faces.ToArray() };   // uv: merges with the textured brass parts
            g.Put(sphere, brass, new(lx, 1.885f, lz), new(.03f, .03f, .03f));
            float tub = -lampSide * 1.16f;
            g.Put(cylinder, clay, new(tub, .19f, 0), new(.55f, .20f, .55f));
            g.Put(cylinder, wood, new(tub, .34f, 0), new(.59f, .042f, .59f));
            Flowers(g, new(tub, .35f, 0), .20f, pink);
        }
        Bench("广场北长椅", 13.65f, 7.7f, -28, -1);
        Bench("广场南长椅", 19.45f, 12.85f, 145, -1);

        var board = Plot("小镇重建告示板", 20.70f, 8.05f, -23);
        area.noticeBoard = board.root;
        // 12-12 (QQ, review round 8): soften the exposed post and panel edges to match the shop trim (.02 建议, .025 建议).
        for (int s = -1; s <= 1; s += 2)
            board.Put(Plank(new(.12f, 1.42f, .15f), .02f), bark, new(s * .58f, .69f, 0), Vector3.one);
        board.Put(Plank(new(1.34f, .79f, .14f), .025f), wood, new(0, 1.01f, 0), Vector3.one);
        board.Put(card, Paint("BoardMat", cream), new(0, 1.01f, -.077f), new(1.24f, .68f, 1));
        // 12-12 (QQ, review round 8): ease the roof's exposed rim like the timber below (.03 建议).
        board.Put(Plank(new(1.56f, .11f, .39f), .03f), moss, new(0, 1.48f, 0), Vector3.one, new(-8, 0, 0));
        for (int i = 0; i < 2; i++)
        {
            var flag = Group(board.root, i == 0 ? "桥旗" : "灯塔旗", new(.48f - i * .29f, 1.43f, -.19f));
            flag.Put(cube, i == 0 ? red : brass, new(0, -.14f, 0), new(.21f, .27f, .025f), new(0, 0, i * 8 - 4));
            flag.root.gameObject.SetActive(false);
        }

        var stall = Plot("杂货铺遮阳货摊", 11.78f, 6.40f, -6);
        // 12-08 (QJ, GPT round 5 #4: "a ruler-straight striped canopy and plain supports look unfinished beside the thick
        // scalloped shop awning"): turned posts with a brass knob, a bevelled beam, and one soft rounded scallop per stripe
        // along the canopy's front edge, like the shopfront's valance (low pillows: the town has a triangle budget) 建议
        for (int s = -1; s <= 1; s += 2)
        {
            stall.Put(cylinder, bark, new(s * .79f, .88f, .22f), new(.085f, .88f, .085f));
            stall.Put(pebble, brass, new(s * .79f, 1.79f, .22f), new(.11f, .10f, .11f));
        }
        stall.Put(Plank(new(1.86f, .09f, .12f), .015f), wood, new(0, 1.67f, .21f), Vector3.one);
        for (int i = -2; i <= 2; i++)
        {
            var cloth = (i & 1) == 0 ? red : cream;
            stall.Put(cube, cloth, new(i * .36f, 1.59f, -.04f), new(.36f, .055f, .92f), new(-13, 0, 0));
            stall.Put(Pillow(), cloth, new(i * .36f, 1.43f, -.50f), new(.34f, .22f, .07f));   // a soft pillow scallop (a thin disc shadow-acned)
        }
        for (int s = -1; s <= 1; s += 2)
        {
            var at = new Vector3(s * .41f, 0, -.18f);
            // 12-12 (QQ, review round 8): match the shop trim on crate edges (.03 建议). The thin slats stay plain boxes: a 1 cm
            // bevel is sub-pixel on a phone and the town's triangle budget (19000) has no room for it
            stall.Put(Plank(new(.73f, .35f, .52f), .03f), bark, at + Vector3.up * .18f, Vector3.one);
            for (int k = 0; k < 2; k++)
                stall.Put(cube, wood, at + new Vector3(0, .13f + k * .15f, -.264f), new(.76f, .096f, .045f));
            for (int k = 0; k < 5; k++)
                stall.Put(pebble, s < 0 ? clay : green, at + new Vector3((k % 3 - 1) * .205f, .38f, (k / 3 - .5f) * .19f),
                    new(.20f, .21f + k % 2 * .035f, .19f), new(0, k * 37, 0));
        }
        // 12-12 (QR, review round 9): Set the board on its reserved tile between the crates and the walk.
        var sign = Plot("杂货木牌", ShopSign.x, ShopSign.y, -23);
        for (int s = -1; s <= 1; s += 2)
            sign.Put(cube, wood, new(0, .40f, s * .11f), new(.54f, .80f, .075f), new(s * 12, 0, 0));
        sign.Put(cube, moss, new(0, .45f, -.144f), new(.46f, .54f, .035f), new(-12, 0, 0));
        sign.Put(pebble, brass, new(0, .44f, -.19f), new(.24f, .24f, .045f));
        sign.Put(card, leaf, new(.04f, .57f, -.16f), new(.20f, .16f, 1));

        void FenceRail(TownStreetMesh g, float span, float z)
        {
            for (int i = -1; i <= 1; i++) g.Put(cube, wood, new(i * span / 2, .28f, z), new(.105f, .58f, .12f));
            for (int i = 0; i < 2; i++) g.Put(cube, wood, new(0, .18f + i * .23f, z), new(span, .083f, .075f));
        }
        void Bed(string name, float x, float y, float yaw, Material petals)
        {
            var g = Plot(name, x, y, yaw);
            // 12-07 night (Antigravity round 4: "a lone short stake pokes out at the bush's edge"): the painted crowns hide the
            // bed's rail, leaving only its end post; the beds have no rail now (Granny's vegetable patch keeps its fence)
            // 12-07 (GPT review): Vary the field shrubs along each rail and tuck their bases into the turf.
            int offset = Animator.StringToHash(name) % 360;
            void Shrub(int i, string folder, float width)
            {
                Vector3 local = new(-.79f + i * .67f, 0, .09f);
                var asset = Asset(Props + folder);
                if (!asset)
                {
                    g.Put(pebble, i == 1 ? green : moss, local + Vector3.up * (.25f - i * .035f),
                        new(1.13f - i * .10f, .65f - i * .09f, .87f), new(0, i * 51, 0));
                    return;
                }
                var shrub = (GameObject)PrefabUtility.InstantiatePrefab(asset, g.root);
                var t = shrub.transform;
                t.localRotation = Quaternion.Euler(0, 51 * i + offset, 0) * t.localRotation;
                var b = Bounds(shrub);
                t.localScale *= width / Mathf.Max(1e-4f, Mathf.Max(b.size.x, b.size.z));
                b = Bounds(shrub); var at = g.root.TransformPoint(local);
                Vector3 shift = new(at.x - b.center.x, at.y - .03f - b.min.y, at.z - b.center.z);
                t.position += shift;
                PrefabUtility.RecordPrefabInstancePropertyModifications(t);
            }
            // the bush, not the leafy shrub: at runtime Foliage swaps its Tripo mesh (~4k triangles) for a painted card crown
            // (~900), the same soft crowns as the island's trees
            Shrub(0, "C41_bush", .95f);
            Shrub(1, "C41_bush", .80f);
            Shrub(2, "C41_bush", .85f);
            Flowers(g, new(.52f, .04f, -.41f), .60f, petals);
        }
        Bed("西草坪花篱", 7, 12.20f, -19, pink);
        Bed("东草坪花篱", 25.5f, 13.65f, 31, daisy);
        Bed("桥边矮花床", 13.1f, 4.50f, -67, daisy);
        var patch = Plot("奶奶的菜畦", 5.70f, 7.80f, -8);
        FenceRail(patch, 1.85f, .76f);
        // 12-07 (QI, both round-5 reviews: "three loaves / little boats laid on the grass"): one low rounded bed of damp soil under
        // the rows meets the turf with a single soft edge, and each row is three overlapping humps (round ends, a rolling top) 建议
        // 12-08 (QK, round 6: "dark-rimmed buns" / "the bed reads black-grey"): dry warm soil, and lower humps that melt into the bed
        // 12-08 (QO, GPT round 7 #7: "nearly every mound has a closed contour"): the bed and its humps are soil mounds that
        // rise out of the ground (Mound: zero slope at the rim) instead of squashed pebbles, whose steep sides shaded into a
        // dark ring round each one. The bed's rim sinks just under the turf, the humps' rims under the bed 建议
        var tilled = soil;
        patch.Put(Mound(new(1.78f, .06f, 1.72f), .55f), tilled, new(0, -.015f, 0), Vector3.one);
        for (int i = -1; i <= 1; i++)
        {
            for (int j = -1; j <= 1; j++)
                patch.Put(Mound(new(.46f, .075f, .62f), .2f), tilled, new(i * .51f, .02f, j * .44f), Vector3.one, new(0, i * 17 + j * 29, 0));
            for (int j = -1; j <= 1; j++)
            {
                // 12-07 (GPT review): Cup each cabbage head in overlapping outer leaves.
                Vector3 plant = new(i * .51f, .19f, j * .44f);
                patch.Put(pebble, green, plant, new(.20f, .17f, .21f), new(0, i * 31 + j * 23, 0));
                for (int k = 0; k < 5; k++)
                {
                    float turn = k * 72 + i * 13 + j * 7, a = turn * Mathf.Deg2Rad;
                    patch.Put(card, leaf, new(plant.x + .07f * Mathf.Sin(a), .15f, plant.z + .07f * Mathf.Cos(a)),
                        new(.30f, .24f, 1), new(60, turn, 0));
                }
                patch.Put(card, leaf, plant + Vector3.up * .04f, new(.24f, .21f, 1), new(0, 38 + j * 33, 0));
            }
        }
        foreach (var group in groups) group.Bake();
        // 12-12 (QT collision audit, owner: "模型一定要调优，还有碰撞等等"): none of the street's furniture blocked anything —
        // the hero walked through the benches, the stall, the notice board, granny's bed and stood inside the hedges with
        // only the head showing. Prop circles along each piece (companions keep out too); the gate gets its two posts only,
        // so the bridge passage stays open. Shares are a little under the drawn size so paths past them stay wide. 建议
        void Solid(string label, float share) { var t = street.Find(label); if (t) SolidBody.Footprint(t, share); }
        Solid("广场北长椅", .80f); Solid("广场南长椅", .80f);
        Solid("杂货铺遮阳货摊", .62f); Solid("小镇重建告示板", .70f); Solid("奶奶的菜畦", .85f);
        Solid("西草坪花篱", .74f); Solid("东草坪花篱", .74f); Solid("桥边矮花床", .74f);
        for (int s = -1; s <= 1; s += 2)
        {
            var post = new GameObject("footprint"); post.transform.SetParent(gate.root, false);
            post.transform.localPosition = new Vector3(s * 1.34f, 0, 0);
            SolidBody.Add(post, .26f).prop = true;
        }
        // 12-12 (QS, review round 10): The scene owns only the material batches.
        Object.DestroyImmediate(timber); Object.DestroyImmediate(wrap);
        Object.DestroyImmediate(footing); Object.DestroyImmediate(tube);
    }

    static bool Current(string path)
    {
        var ti = AssetImporter.GetAtPath(path) as TextureImporter;
        return ti && ti.userData == PaintVersion && File.Exists(path);
    }

    static void WritePNG(string path, int w, int h, Color32[] pixels, bool normal, bool repeat, bool hasAlpha)
    {
        var temp = new Texture2D(w, h, hasAlpha ? TextureFormat.RGBA32 : TextureFormat.RGB24, false, normal);
        try { temp.SetPixels32(pixels); temp.Apply(); File.WriteAllBytes(path, temp.EncodeToPNG()); }
        finally { Object.DestroyImmediate(temp); }
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        ti.convertToNormalmap = false; ti.sRGBTexture = !normal; ti.alphaIsTransparency = hasAlpha && !normal;
        ti.wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
        ti.filterMode = FilterMode.Trilinear; ti.anisoLevel = repeat ? 8 : 2;
        ti.mipmapEnabled = true; ti.maxTextureSize = Mathf.Max(128, Mathf.NextPowerOfTwo(Mathf.Max(w, h)));
        ti.textureCompression = TextureImporterCompression.Uncompressed;
        ti.userData = PaintVersion; ti.SaveAndReimport();
    }

    static Texture2D Illustration(string dir, string name, int w, int h, bool alpha, System.Func<float, float, Color> paint)
    {
        LingmuDressKit.Dir(dir); string path = dir + "/" + name + ".png";
        if (!Current(path))
        {
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; ++y) for (int x = 0; x < w; ++x)
                pixels[y * w + x] = paint((x + .5f) / w, (y + .5f) / h);
            WritePNG(path, w, h, pixels, false, false, alpha);
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    struct Board { public float tone, phase, knotX, knotY, grain; }
    static (Texture2D colour, Texture2D normal) Oak()
    {
        LingmuDressKit.Dir(HouseDir);
        string albedo = HouseDir + "/house_floor.png", bump = HouseDir + "/house_floor_n.png";
        if (!Current(albedo) || !Current(bump))
        {
            const int n = 2048, rows = 12, cols = 3;
            var rnd = new System.Random(75021);
            float R() => (float)rnd.NextDouble();
            var shift = new float[rows]; var boards = new Board[rows * cols];
            for (int j = 0; j < rows; ++j)
            {
                shift[j] = (j % 2) * .5f + .06f + R() * .16f;
                for (int i = 0; i < cols; ++i)
                    boards[j * cols + i] = new Board { tone = .12f + .76f * R(), phase = R() * 6.283f,
                        knotX = .20f + .60f * R(), knotY = .22f + .56f * R(), grain = 6 + 4 * R() };
            }
            var honey = LingmuDressKit.Ink(0xe3ba82); var amber = LingmuDressKit.Ink(0xcf9f64);
            var pixels = new Color32[n * n]; var height = new float[pixels.Length];
            for (int y = 0; y < n; ++y)
            {
                float row = (y + .5f) * rows / n; int j = (int)row; float v = row - j;
                for (int x = 0; x < n; ++x)
                {
                    float plank = (x + .5f) * cols / n + shift[j]; int i = (int)plank;
                    var b = boards[j * cols + i % cols]; float u = plank - i;
                    float dx = (u - b.knotX) * 5, dy = (v - b.knotY) * 3;
                    float knot = Mathf.Exp(-2.3f * dx * dx - 2 * dy * dy);
                    float sweep = .048f * Mathf.Sin(u * 5 + b.phase) + .019f * Mathf.Sin(u * 10 - b.phase) + .10f * knot;
                    float fibre = Mathf.Sin((v + sweep) * b.grain * 6.283f + .55f * Mathf.Sin(8 * u + b.phase));
                    float pore = Mathf.PerlinNoise(u * 14 + b.phase * 8, v * 43 + b.phase);
                    float figure = Mathf.Sin(24 * Mathf.Sqrt(dx * dx + dy * dy + .0001f) + b.phase) * knot;
                    float edgePx = Mathf.Min(Mathf.Min(u, 1 - u) * n / cols, Mathf.Min(v, 1 - v) * n / rows);
                    float bevel = E(.2f, 3.1f, edgePx);
                    var c = Color.Lerp(amber, honey, b.tone + .105f * fibre + .13f * (pore - .5f) + .12f * figure);
                    c *= .963f + .037f * bevel + .014f * (pore - .5f);
                    c.a = 1; int k = y * n + x; pixels[k] = c;
                    height[k] = .32f * bevel + .043f * fibre + .064f * pore + .055f * figure;
                }
            }
            WritePNG(albedo, n, n, pixels, false, true, false);
            // Wrapped differences of exactly the same carving: even the two image boundaries share a bevel.
            for (int y = 0; y < n; ++y) for (int x = 0; x < n; ++x)
            {
                float dx = height[y * n + ((x + 1) % n)] - height[y * n + ((x + n - 1) % n)];
                float dy = height[((y + 1) % n) * n + x] - height[((y + n - 1) % n) * n + x];
                var v = new Vector3(-dx * .85f, -dy * .85f, 1).normalized;
                pixels[y * n + x] = new Color(.5f + .5f * v.x, .5f + .5f * v.y, .5f + .5f * v.z, 1);
            }
            WritePNG(bump, n, n, pixels, true, true, false);
        }
        return (AssetDatabase.LoadAssetAtPath<Texture2D>(albedo), AssetDatabase.LoadAssetAtPath<Texture2D>(bump));
    }

    [MenuItem("Lingmu/Build House")]
    public static void BuildHouse()
    {
        var scene = NewScene(); var gen = Folder("House"); var sun = SkyAndSun(gen, indoor: true);
        sun.intensity = 0.72f;
        RenderSettings.ambientSkyColor = new Color(0.62f, 0.56f, 0.49f);
        RenderSettings.ambientEquatorColor = new Color(0.52f, 0.44f, 0.37f);
        RenderSettings.ambientGroundColor = new Color(0.36f, 0.29f, 0.23f);
        int cols = HouseArea.Cols, rows = HouseArea.Rows, rw = Lingmu.Rules.House.RoomW, rh = Lingmu.Rules.House.RoomH;
        var room = new GameObject("Room").transform; var walk = room.gameObject.AddComponent<IslandWalkMap>();
        walk.Init(cols, rows, (x, y) => x >= HouseArea.OX && x < HouseArea.OX + rw && y >= HouseArea.OY && y < HouseArea.OY + rh);
        Vector3 C(float x, float y) => HouseArea.Cell(x, y);
        var mid = (C(0, 0) + C(rw - 1, rh - 1)) / 2;
        float northZ = C(0, -.5f).z, southZ = C(0, rh - .5f).z, westX = C(-.5f, 0).x, eastX = C(rw - .5f, 0).x;
        Material M(string label, int rgb, float smooth = .14f) => LingmuDressKit.Mat(HouseDir, label, LingmuDressKit.Ink(rgb), smooth);
        GameObject Box(string label, Material m, Vector3 p, Vector3 size) => LingmuDressKit.Form(room, label, PrimitiveType.Cube, p, I, size, m);
        GameObject Quad(string label, Material m, Vector3 p, Quaternion rot, Vector3 size) =>
            LingmuDressKit.Form(room, label, PrimitiveType.Quad, p, rot, size, m);
        Texture2D Art(string file) => AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/House/" + file);
        Material Cutout(string label, Texture t)
        {
            var m = M(label, 0xffffff); m.SetTexture("_BaseMap", t); m.SetFloat("_AlphaClip", 1); m.SetFloat("_Cutoff", .38f);
            m.EnableKeyword("_ALPHATEST_ON"); m.SetOverrideTag("RenderType", "TransparentCutout"); m.renderQueue = 2450; return m;
        }

        var oak = Oak(); var floorM = M("Floor", 0xd8be9a, .13f);
        floorM.SetTexture("_BaseMap", oak.colour); floorM.SetTextureScale("_BaseMap", new Vector2(rw / 3.6f, rh / 3.6f));
        floorM.SetTexture("_BumpMap", oak.normal); floorM.SetFloat("_BumpScale", .48f); floorM.EnableKeyword("_NORMALMAP");
        // Hand-painted Studio Ghibli botanical striped cottage wallpaper (matching 06_家园布置.jpg!)
        string wpPath = HouseDir + "/house_wallpaper.png";
        if (!Current(wpPath))
        {
            const int wn = 1024;
            var wpx = new Color32[wn * wn];
            var sageA = LingmuDressKit.Ink(0x9ec089); var sageB = LingmuDressKit.Ink(0xb4cf9e);
            var pinstripe = LingmuDressKit.Ink(0xdbe8c5); var leafDot = LingmuDressKit.Ink(0x7ca66c);
            for (int y = 0; y < wn; ++y)
            {
                float v = (y + .5f) / wn;
                for (int x = 0; x < wn; ++x)
                {
                    float u = (x + .5f) / wn;
                    float brush = Mathf.PerlinNoise(u * 19f + 3.1f, v * 31f + 7.4f);
                    float linen = Mathf.PerlinNoise(u * 140f, v * 140f);
                    float s = Mathf.Repeat(u * 12f + (brush - .5f) * .035f, 1f);
                    float band = E(.02f, .08f, s) * (1f - E(.50f, .56f, s));
                    float pin = 1f - E(.006f, .026f, Mathf.Min(Mathf.Abs(s - .03f), Mathf.Abs(s - .53f)));
                    var c = Color.Lerp(sageA, sageB, band);
                    c = Color.Lerp(c, pinstripe, pin * .46f);
                    // Delicate repeating botanical sprig motif along alternate stripes
                    int colIdx = Mathf.FloorToInt(u * 12f);
                    if (colIdx % 2 == 0)
                    {
                        float cy = Mathf.Repeat(v * 6f + (colIdx % 4) * .25f, 1f) - .5f;
                        float cx = (s - .28f) * 3.2f;
                        float petal = 1f - E(.05f, .14f, cx * cx + cy * cy * 1.8f);
                        c = Color.Lerp(c, leafDot, petal * .22f);
                    }
                    c *= .965f + .045f * brush + .025f * (linen - .5f);
                    c = Color.Lerp(c, LingmuDressKit.Ink(0xe8dfc8), .14f * E(.84f, 1f, v));
                    c.a = 1; wpx[y * wn + x] = c;
                }
            }
            WritePNG(wpPath, wn, wn, wpx, false, true, false);
        }
        var wpTex = AssetDatabase.LoadAssetAtPath<Texture2D>(wpPath);
        var plaster = M("Sage plaster", 0xf7f5ee, .08f);
        if (wpTex) { plaster.SetTexture("_BaseMap", wpTex); plaster.SetTextureScale("_BaseMap", new Vector2(2.6f, 1.2f)); }
        var panel = M("Sage boards", 0xb7c7a9); var panelB = M("Pearl sage boards", 0xc3ceaf);
        var cream = M("Cream joinery", 0xe9d6b4); var milk = M("Milk paint highlights", 0xf2e2c6);
        var trim = M("Trim", 0xaf8057, .23f); var sill = M("Waxed oak", 0xcd9e6c, .28f);
        var reveal = M("Window reveal", 0xc9bda3); var brass = M("Brushed brass", 0xceaa60, .42f);
        brass.SetFloat("_Metallic", .58f);
        var threshold = M("Threshold limestone", 0xd8c7a8);
        Box("backdrop floor", M("Surround", 0x705646), mid + Vector3.down * .25f, new Vector3(44, .1f, 36));
        Box("floor", floorM, mid + Vector3.down * .05f, new Vector3(rw, .1f, rh)).AddComponent<BoxCollider>();

        var skyTex = Illustration(HouseDir, "morning_beyond_glass", 256, 256, false, (u, v) =>
        {
            var c = Color.Lerp(LingmuDressKit.Ink(0xffe6b7), LingmuDressKit.Ink(0x90cae5), E(.05f, .93f, v));
            float cloud = Mathf.PerlinNoise(6 * u + 11, 13 * v + 8);
            c = Color.Lerp(c, new Color(1, .974f, .88f), E(.46f, .75f, cloud) * .65f);
            float tree = .105f + .12f * Mathf.PerlinNoise(u * 7 + 5, .3f) + .018f * Mathf.Sin(31 * u);
            return Color.Lerp(LingmuDressKit.Ink(0xb8cea4), c, E(tree - .014f, tree + .015f, v));
        });
        var skyM = M("Morning glass", 0xf5f3e5, .09f);
        skyM.SetTexture("_BaseMap", skyTex); skyM.SetTexture("_EmissionMap", skyTex);
        skyM.SetColor("_EmissionColor", new Color(.67f, .65f, .55f)); skyM.EnableKeyword("_EMISSION");
        var rayTex = Illustration(HouseDir, "dust_light", 192, 256, true, (u, v) =>
        {
            float side = E(0, .23f, u) * (1 - E(.72f, 1, u));
            float haze = E(0, .18f, v) * (1 - E(.83f, 1, v));
            float ribbon = .55f + .45f * Mathf.PerlinNoise(u * 8 + v * .68f, 3.6f);
            return new Color(1, .95f, .81f, side * haze * ribbon);
        });
        var patchTex = Illustration(HouseDir, "four_pane_caustic", 256, 256, true, (u, v) =>
        {
            float x = u + .095f * (v - .5f);
            float edge = E(.04f, .15f, x) * (1 - E(.85f, .96f, x)) * E(.04f, .13f, v) * (1 - E(.86f, .96f, v));
            float panes = E(.009f, .039f, Mathf.Abs(x - .5f)) * E(.009f, .037f, Mathf.Abs(v - .5f));
            return new Color(1, .94f, .74f, edge * (.10f + panes * .90f));
        });
        var rayM = LingmuDressKit.Transparent(HouseDir, "Window dust light", rayTex, new Color(1, .95f, .79f, .21f));
        var patchM = LingmuDressKit.Transparent(HouseDir, "SunPatch", patchTex, new Color(1, .94f, .72f, .60f));
        patchM.renderQueue = 2997;

        // A wall coordinate frame: +x along the wall, +z OUTSIDE. The glazing is behind the plaster line.
        // The opening is missing geometry, not a decal or a transparent rectangle on a solid box.
        void Wall(string name, Vector3 origin, float yaw, float length, float[] windows)
        {
            var rot = Quaternion.Euler(0, yaw, 0);
            Vector3 P(float x, float y, float z) => origin + rot * new Vector3(x, y, z);
            GameObject B(string label, Material mat, float x, float y, float z, float w, float h, float d) =>
                LingmuDressKit.Form(room, label, PrimitiveType.Cube, P(x, y, z), rot, new Vector3(w, h, d), mat);
            const float lo = 1.02f, hi = 2.62f, height = 3.12f, thick = .36f, half = .79f;
            B("wall " + name, plaster, length / 2, lo / 2, thick / 2, length, lo, thick);
            float cursor = 0;
            for (int j = 0; j <= windows.Length; ++j)
            {
                float end = j == windows.Length ? length : windows[j] - half;
                if (end > cursor) B("plaster pier", plaster, (cursor + end) / 2, (lo + hi) / 2, thick / 2, end - cursor, hi - lo, thick);
                if (j < windows.Length) cursor = windows[j] + half;
            }
            B("plaster header", plaster, length / 2, (hi + height) / 2, thick / 2, length, height - hi, thick);
            int boards = Mathf.Max(1, Mathf.RoundToInt(length / .32f)); float pitch = length / boards;
            for (int j = 0; j < boards; ++j)
                B("tongue and groove", j % 5 == 1 || j % 5 == 3 ? panelB : panel,
                    (j + .5f) * pitch, .46f, -.018f, pitch - .009f, .83f, .04f);
            B("skirting " + name, trim, length / 2, .077f, -.045f, length, .154f, .105f);
            B("skirting bead", sill, length / 2, .155f, -.052f, length, .042f, .09f);
            B("dado rail", cream, length / 2, .878f, -.043f, length, .095f, .12f);
            B("dado bead", milk, length / 2, .93f, -.061f, length, .035f, .135f);
            B("beam " + name, trim, length / 2, 3.072f, -.014f, length + .14f, .144f, .22f);
            B("crown fascia", cream, length / 2, 2.973f, -.043f, length + .08f, .095f, .153f);
            B("crown fillet", milk, length / 2, 2.91f, -.044f, length, .042f, .104f);

            foreach (float x in windows)
            {
                float yc = (lo + hi) / 2, wh = hi - lo, ww = 2 * half;
                var glass = Quad("window " + name, skyM, P(x, yc, .328f), rot, new Vector3(ww + .018f, wh + .018f, 1));
                glass.GetComponent<Renderer>().receiveShadows = false;
                foreach (int s in new[] { -1, 1 })
                {
                    B("oak reveal", reveal, x + s * (half - .038f), yc, .155f, .076f, wh, .33f);
                    B("window casing", cream, x + s * (half + .026f), yc, -.049f, .15f, wh + .18f, .108f);
                    B("casing bead", milk, x + s * (half - .037f), yc, -.098f, .033f, wh + .06f, .046f);
                    B("inset sash stile", sill, x + s * (half - .104f), yc, .213f, .089f, wh - .07f, .085f);
                    B("sill bracket", trim, x + s * .61f, lo - .145f, -.084f, .104f, .18f, .214f);
                }
                B("window soffit", reveal, x, hi - .03f, .154f, ww, .062f, .34f);
                B("window head", cream, x, hi + .012f, -.052f, ww + .25f, .148f, .134f);
                B("window hood", milk, x, hi + .102f, -.077f, ww + .35f, .054f, .193f);
                B("sash top rail", sill, x, hi - .102f, .21f, ww - .13f, .095f, .083f);
                B("sash bottom rail", sill, x, lo + .085f, .21f, ww - .13f, .11f, .083f);
                B("cross muntin upright", cream, x, yc, .175f, .066f, wh - .14f, .089f);
                B("cross muntin rail", cream, x, yc + .016f, .17f, ww - .15f, .072f, .096f);
                B("sash latch", brass, x, yc - .054f, .107f, .084f, .038f, .042f);
                B("window sill", sill, x, lo - .017f, .010f, ww + .33f, .115f, .555f);
                B("sill nosing", cream, x, lo - .025f, -.256f, ww + .35f, .065f, .065f);

                var from = new Vector3(x, yc + .19f, -.085f);
                var to = new Vector3(x + .43f, .038f, -2.22f);
                var up = (from - to).normalized;
                var sheetRot = rot * Quaternion.LookRotation(Vector3.Cross(Vector3.right, up).normalized, up);
                var shaft = Quad("window sunbeam", rayM, origin + rot * ((from + to) / 2), sheetRot,
                    new Vector3(ww * 1.10f, Vector3.Distance(from, to), 1));
                shaft.GetComponent<Renderer>().receiveShadows = false;
                Quad(name == "west" ? "sun patch west" : "sun patch", patchM, P(x + .40f, .009f, -1.92f),
                    rot * Quaternion.Euler(90, -9, 0), new Vector3(ww * 1.28f, 2.12f, 1));
            }
        }
        Wall("north", new Vector3(westX, 0, northZ), 0, rw, new[] { C(3.8f, 0).x - westX, C(10.1f, 0).x - westX });
        Wall("west", new Vector3(westX, 0, southZ), -90, rh, new[] { C(0, 4.2f).z - southZ });
        Wall("east", new Vector3(eastX, 0, northZ), 90, rh, new float[0]);

        void Pilaster(string label, float x, float z)
        {
            Box(label, cream, new Vector3(x, 1.53f, z), new Vector3(.223f, 3.06f, .235f));
            Box("pilaster plinth", sill, new Vector3(x, .103f, z), new Vector3(.355f, .206f, .348f));
            Box("plinth die", cream, new Vector3(x, .31f, z), new Vector3(.29f, .24f, .29f));
            Box("plinth collar", milk, new Vector3(x, .447f, z), new Vector3(.312f, .052f, .314f));
            Box("capital neck", milk, new Vector3(x, 2.78f, z), new Vector3(.269f, .062f, .278f));
            Box("pilaster capital", cream, new Vector3(x, 2.895f, z), new Vector3(.325f, .17f, .32f));
            Box("capital abacus", sill, new Vector3(x, 3.012f, z), new Vector3(.398f, .076f, .38f));
        }
        foreach (float x in new[] { westX, eastX }) foreach (float z in new[] { northZ, southZ }) Pilaster("corner pillar", x, z);
        Pilaster("north pilaster", C(2.02f, 0).x, northZ - .04f);
        Pilaster("north pilaster", C(8.50f, 0).x, northZ - .04f);
        Pilaster("east pilaster", eastX - .035f, mid.z);

        // Cutaway South entrance: keep all front doorway trim low so the hero and doorway stay 100% unobstructed from the South camera.
        float doorX = C(5.5f, 0).x, fz = southZ - .10f, left = doorX - 1, right = doorX + 1;
        void Dado(string label, float a, float b)
        {
            Box(label, panel, new Vector3((a + b) / 2, .20f, fz), new Vector3(b - a, .40f, .222f));
            Box("cutaway coping", sill, new Vector3((a + b) / 2, .418f, fz), new Vector3(b - a + .035f, .062f, .26f));
        }
        Dado("wall south left", westX, left); Dado("wall south right", right, eastX);
        foreach (float x in new[] { left, right })
        {
            Box("door shoe", threshold, new Vector3(x, .105f, fz), new Vector3(.26f, .21f, .31f));
            Box("cutaway jamb stub", cream, new Vector3(x, .32f, fz), new Vector3(.20f, .24f, .25f));
            Box("cutaway jamb cap", sill, new Vector3(x, .455f, fz), new Vector3(.27f, .055f, .29f));
        }
        Box("threshold stone", threshold, new Vector3(doorX, .016f, fz), new Vector3(2.04f, .064f, .45f));
        Box("welcome step", sill, new Vector3(doorX, -.047f, fz - .345f), new Vector3(2.13f, .095f, .41f));
        var doorMatTex = Illustration(HouseDir, "house_doormat", 256, 128, true, (u, v) =>
        {
            float dx = (u - .5f) * 2f, dy = v;
            float r = Mathf.Sqrt(dx * dx + dy * dy);
            float inside = (1f - E(.91f, .96f, r)) * E(.01f, .05f, v);
            float weave = Mathf.PerlinNoise(u * 38f, v * 22f) * .08f + Mathf.Sin(r * 42f) * .03f;
            var baseCol = Color.Lerp(LingmuDressKit.Ink(0xd9b88c), LingmuDressKit.Ink(0xc59b6b), E(.58f, .72f, r) + weave);
            float trimBand = E(.79f, .83f, r) * (1f - E(.91f, .95f, r)) + (1f - E(.09f, .13f, v)) * E(.01f, .05f, v);
            var col = Color.Lerp(baseCol, LingmuDressKit.Ink(0x7c5942), Mathf.Clamp01(trimBand) * .78f);
            col.a = inside;
            return col;
        });
        var doorMatQuad = Quad("door mat", Cutout("DoorMat", doorMatTex), new Vector3(doorX, .014f, southZ + .46f),
            Quaternion.Euler(90, 0, 0), new Vector3(1.92f, .98f, 1));
        doorMatQuad.GetComponent<Renderer>().receiveShadows = true;

        var rug = Art("house_rug.png");
        if (rug) Quad("cottage rug", Cutout("WelcomeRug", rug), new Vector3(doorX, .013f, C(0, 4.2f).z),
            Quaternion.Euler(90, 0, 0), new Vector3(2.6f, 2.6f, 1));
        else LingmuDressKit.Pebble(room, "cottage rug", new Vector3(doorX, .007f, C(0, 4.2f).z), new Vector3(2.5f, .019f, 2.42f), 0, M("Woven flax", 0xdec599));

        var bedRugTex = Illustration(HouseDir, "house_bedside_rug", 256, 192, true, (u, v) =>
        {
            float ex = E(.02f, .07f, u) * (1f - E(.93f, .98f, u));
            float ey = E(.03f, .09f, v) * (1f - E(.91f, .97f, v));
            float stripe = Mathf.Sin(u * 26f) * .5f + .5f;
            var col = Color.Lerp(LingmuDressKit.Ink(0xd8886e), LingmuDressKit.Ink(0xebd8b8), E(.35f, .65f, stripe) * .55f);
            float border = 1f - E(.07f, .13f, Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v)));
            col = Color.Lerp(col, LingmuDressKit.Ink(0x8e6448), border * .55f);
            col.a = ex * ey;
            return col;
        });
        var bedRug = Quad("bedside rug", Cutout("BedsideRug", bedRugTex), new Vector3(C(1.05f, 0).x, .011f, C(0, 1.32f).z),
            Quaternion.Euler(90, 0, 0), new Vector3(1.85f, 1.15f, 1));
        bedRug.GetComponent<Renderer>().receiveShadows = true;

        if (Asset(Props + "C20_bed")) Place(room, Props + "C20_bed", 1.52f, 1.18f, 1.92f, Fit.Width, 90f);
        else
        {
            var p = (C(0, 0) + C(1, 1)) / 2;
            Box("bed frame", trim, p + Vector3.up * .2f, new Vector3(1.8f, .4f, 1.9f));
            Box("bed sheet", M("Bed", 0xe69f8a), p + new Vector3(0,.45f,-.15f), new Vector3(1.7f,.12f,1.4f));
            Box("pillow", M("Sheet", 0xf5ead5), (C(0, 0) + C(1, 0)) / 2 + new Vector3(0,.5f,.1f), new Vector3(1.2f,.16f,.45f));
        }

        // Cozy bedside nightstand inside the reserved bed corner (does not block any placeable tile)
        var standAt = new Vector3(westX + .34f, 0, C(0, 1.18f).z);
        Box("nightstand body", trim, standAt + Vector3.up * .23f, new Vector3(.46f, .46f, .44f));
        Box("nightstand top", sill, standAt + Vector3.up * .47f, new Vector3(.52f, .05f, .48f));
        Box("nightstand drawer", cream, standAt + new Vector3(.02f, .27f, 0), new Vector3(.45f, .16f, .34f));
        LingmuDressKit.Form(room, "nightstand mug", PrimitiveType.Cylinder, standAt + new Vector3(-.04f, .54f, .06f), I, new Vector3(.10f, .045f, .10f), M("Sage mug", 0x9ab886));
        LingmuDressKit.Form(room, "nightstand candle", PrimitiveType.Cylinder, standAt + new Vector3(.08f, .55f, -.07f), I, new Vector3(.08f, .055f, .08f), M("Warm wax", 0xf6e6b8));

        // High decorative wall shelf on the windowless east wall (above furniture height)
        var shelfAt = new Vector3(eastX - .14f, 1.72f, C(0, 2.0f).z);
        LingmuDressKit.Form(room, "wall shelf plank", PrimitiveType.Cube, shelfAt, Quaternion.Euler(0, 90, 0), new Vector3(1.25f, .06f, .24f), sill);
        LingmuDressKit.Form(room, "wall shelf book a", PrimitiveType.Cube, shelfAt + new Vector3(0, .12f, .32f), Quaternion.Euler(0, 90, 0), new Vector3(.14f, .18f, .15f), M("Book rose", 0xd68976));
        LingmuDressKit.Form(room, "wall shelf book b", PrimitiveType.Cube, shelfAt + new Vector3(0, .11f, .16f), Quaternion.Euler(0, 90, 0), new Vector3(.14f, .16f, .15f), M("Book sage", 0x8ea97c));
        LingmuDressKit.Form(room, "wall shelf pot", PrimitiveType.Cylinder, shelfAt + new Vector3(0, .09f, -.28f), I, new Vector3(.13f, .065f, .13f), M("Terracotta", 0xc87d5b));
        LingmuDressKit.Pebble(room, "wall shelf plant", shelfAt + new Vector3(0, .18f, -.28f), new Vector3(.18f, .15f, .19f), 15, panel);

        float boardX = C(7, 0).x;
        Box("decorate board backing", trim, new Vector3(boardX, 1.72f, northZ - .056f), new Vector3(1.65f, 1.35f, .092f));
        var board = Art("house_board.png");
        if (board) Quad("decorate board", Cutout("BoardMat", board), new Vector3(boardX, 1.74f, northZ - .108f), I, new Vector3(1.68f, 1.40f, 1));
        else Box("decorate board", M("Cork", 0xc49d6f), new Vector3(boardX, 1.72f, northZ - .114f), new Vector3(1.47f, 1.17f, .034f));

        var lamp = new GameObject("room light").AddComponent<Light>(); lamp.type = LightType.Point;
        lamp.transform.position = mid + Vector3.up * 2.8f;
        lamp.range = 10.5f; lamp.intensity = 0.92f; lamp.color = new Color(1, .84f, .62f); lamp.shadows = LightShadows.Soft;
        var (player, mover) = MakePlayer(C(5.5f, rh - 1.2f), walk);
        var cam = MakeCamera(player, mover, 5.4f, .58f);
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.24f, .18f, .14f);
        Grading(gen); var area = new GameObject("House").AddComponent<HouseArea>(); area.walk = walk;
        AddGame(player, sun, indoor: true); AssetDatabase.SaveAssets(); SaveScene(scene, "House");
    }

    // 12-12 (QS, review round 10): One continuous turf rim and a tapered sandstone keel, in metres from the far abutment. 建议
    static void NorthIslet(Transform landing, Vector3 end, Quaternion rot)
    {
        var root = PropFx.Child(landing, "北桥对岸", Vector3.zero);
        root.SetPositionAndRotation(end, rot);
        const int sides = 32;
        var centre = Vector3.forward * 3.05f;
        var rim = new Vector3[sides + 1];
        var arc = new float[sides + 1];
        for (int i = 0; i < sides; i++)
        {
            float a = 2 * Mathf.PI * i / sides;
            float r = 1 + .063f * Mathf.Sin(3 * a) + .046f * Mathf.Sin(5 * a + .4f);
            rim[i] = new Vector3(4.52f * Mathf.Cos(a), 0, 3.10f * Mathf.Sin(a)) * r;
        }
        rim[sides] = rim[0];
        for (int i = 1; i <= sides; i++) arc[i] = arc[i - 1] + Vector3.Distance(rim[i - 1], rim[i]);

        // 12-12 (QS, review round 10): Stock IslandTop samples world-space grass. Keep the bridge seat and all foliage on the same level.
        var top = new Mesh { name = "islet turf" };
        var v = new System.Collections.Generic.List<Vector3> { centre };
        var uv = new System.Collections.Generic.List<Vector2> { Vector2.zero };
        var tri = new System.Collections.Generic.List<int>();
        for (int i = 0; i < sides; i++)
        {
            v.Add(centre + rim[i]); uv.Add(new Vector2(rim[i].x, rim[i].z));
            tri.AddRange(new[] { 0, 1 + (i + 1) % sides, 1 + i });
        }
        top.SetVertices(v); top.SetUVs(0, uv); top.SetTriangles(tri, 0);
        // 12-13 (QU merge review): IslandTop now reads baked contact from UV2. Static batching filled the missing channel with
        // these metre UVs, so the far half of the turf went negative (navy). This turf has no contact: store zeros.
        top.uv2 = new Vector2[v.Count];
        top.RecalculateNormals(); top.RecalculateTangents();
        var turf = PropFx.Child(root, "islet turf", Vector3.zero).gameObject;
        turf.AddComponent<MeshFilter>().sharedMesh = top;
        turf.AddComponent<MeshRenderer>().sharedMaterial = Resources.Load<Material>("Materials/IslandTop");

        // 12-12 (QS, review round 10): Match IslandCliff's integer perimeter repeats and metre slope UVs from sod through deep slate. 建议
        v.Clear(); uv.Clear(); tri.Clear();
        // 12-12 (QT, precision round): Roll the far bank out and tuck the next course inside it at the same height as the main island. 建议
        var rings = new[] { new Vector2(1, 0), new Vector2(1.055f, -.18f), new Vector2(.986f, -.53f),
            new Vector2(.93f, -1.38f), new Vector2(.78f, -2.72f), new Vector2(.48f, -4.18f), new Vector2(.18f, -5.48f) };
        float scale = Mathf.Round(arc[sides] / 4.3f) / arc[sides];
        int stride = sides + 1;
        for (int j = 0; j < rings.Length; j++) for (int i = 0; i <= sides; i++)
        {
            float roll = j < 2 ? 0 : .038f * Mathf.Sin(8 * Mathf.PI * (i % sides) / sides + j);
            var p = centre + rim[i] * (rings[j].x + roll) + Vector3.up * rings[j].y;
            int k = v.Count, a = k - stride;
            v.Add(p); uv.Add(new Vector2(arc[i] * scale, j == 0 ? 0 : uv[a].y + Vector3.Distance(v[a], p)));
            if (j > 0 && i < sides) tri.AddRange(new[] { a, a + 1, k, a + 1, k + 1, k });
        }
        // 12-12 (QS, review round 10): Fan the scalloped foot about its centre to avoid inverted faces. Smooth the duplicated UV seam. 建议
        int foot = v.Count - stride;
        int tip = v.Count;
        v.Add(centre + Vector3.down * 5.91f); uv.Add(uv[foot] + Vector2.up);
        for (int i = 0; i < sides; i++) tri.AddRange(new[] { tip, foot + i, foot + i + 1 });
        var wall = new Mesh { name = "islet strata" };
        wall.SetVertices(v); wall.SetUVs(0, uv); wall.SetTriangles(tri, 0); wall.RecalculateNormals();
        var normals = wall.normals;
        for (int i = 0; i <= foot; i += stride)
            normals[i] = normals[i + sides] = (normals[i] + normals[i + sides]).normalized;
        wall.normals = normals; wall.RecalculateTangents();
        var cliff = PropFx.Child(root, "islet strata", Vector3.zero).gameObject;
        cliff.AddComponent<MeshFilter>().sharedMesh = wall;
        cliff.AddComponent<MeshRenderer>().sharedMaterial = Resources.Load<Material>("Materials/IslandCliff");

        // 12-12 (QS, review round 10): Seat the old framing stones in the grass, with painted moss caps and uneven fans along the exposed rim. 建议
        var edge = new TownStreetMesh(root);
        var stone = Resources.Load<Material>("Materials/Stone");
        var cobble = BridgeTurn(true, new(.36f, -.18f), new(.5f, .07f), new(.42f, .32f), new(.20f, .48f));
        edge.Put(cobble, stone, new(-2.5f, 0, 1.6f), new(1.25f, .78f, 1.15f), new(0, 35, -6));
        edge.Put(cobble, stone, new(2.7f, 0, 2.1f), new(1.45f, .86f, 1.25f), new(0, -25, 8));
        edge.Put(cobble, stone, new(-1.8f, 0, 4.9f), new(.9f, .52f, .85f), new(0, 60, 0));
        var card = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
        var grass = Resources.Load<Material>("Materials/Grass");
        var daisy = Resources.Load<Material>("Materials/FlowerDaisy");
        foreach (int i in new[] { 1, 4, 8, 13, 16, 18, 19, 21, 26, 27, 30, 31 })
        {
            var p = centre + rim[i] * (.87f + .055f * Mathf.Sin(i));
            float h = .42f + .095f * Mathf.Sin(i * 5);
            for (int j = 0; j < 3; j++)
                edge.Put(card, grass, p + new Vector3((j - 1) * .13f, h * .36f, 0),
                    new(h * 1.48f, h, 1), new(0, i * 37 + j * 60, (j - 1) * -9));
            if (i % 3 == 0)
                for (int j = -1; j <= 1; j++)
                    edge.Put(card, daisy, p + new Vector3(j * .17f, h * .66f - j * j * .06f, -.09f),
                        new(.18f, .18f, 1), new(48, 35 * j, i * 21));
        }
        edge.Bake(); Object.DestroyImmediate(cobble);
    }

    public static void RopeBridge(Transform parent, float tx, float ty, int dir, bool broken = false)
    {
        var prefab = Asset(Props + (broken && Asset(Props + "C30_bridge_broken") ? "C30_bridge_broken" : "C30_bridge"));
        var start = HomeIslandLayout.TileToWorld(tx, ty);
        var along = dir == 1 ? Vector3.right : dir == -1 ? Vector3.left : Vector3.forward;
        var side = Vector3.Cross(Vector3.up, along); var rot = Quaternion.LookRotation(along);
        var wood = LingmuDressKit.SharedMat("Bridge cedar", 0xb38a61); var rope = LingmuDressKit.SharedMat("Hemp", 0xd7bc8a);
        const float full = 4.325f;
        string label = broken ? "broken bridge" : "rope bridge";
        if (prefab)
        {
            var g = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent); g.name = label;
            g.transform.rotation = Quaternion.Euler(0, dir == 1 ? 0 : dir == -1 ? 180 : -90, 0) * g.transform.rotation;
            var b = Bounds(g); float target = broken ? 1.85f : 4.35f;
            g.transform.localScale *= target / Mathf.Max(.0001f, dir == 0 ? b.size.z : b.size.x);
            b = Bounds(g); var mid = start + along * (broken ? .85f : 2.15f);
            g.transform.position += new Vector3(mid.x - b.center.x, -.26f - b.min.y, mid.z - b.center.z);
        }
        else
        {
            var root = new GameObject(label).transform; root.SetParent(parent, false);
            float Deck(float t) => -.022f - .24f * Mathf.Sin(t * Mathf.PI);
            for (int i = 0; i <= 10; ++i)
            {
                if (broken && i >= 5) break;
                float t = i / 10f;
                LingmuDressKit.Form(root, "bridge plank", PrimitiveType.Cube, start + along * (full * t) + Vector3.up * Deck(t),
                    rot, new Vector3(1.14f, .077f, .395f), wood);
            }
            foreach (float s in new[] { -.57f, .57f })
            {
                var prev = start + side * s + Vector3.up * .75f;
                for (int i = 0; i <= (broken ? 4 : 10); ++i)
                {
                    float t = i / 10f; var foot = start + along * (full * t) + side * s + Vector3.up * Deck(t);
                    var hand = foot + Vector3.up * .77f;
                    if (i == 0 || i == 10) LingmuDressKit.Log(root, "bridge post", foot - Vector3.up * .14f, hand + Vector3.up * .09f, .115f, wood);
                    if (i > 0) LingmuDressKit.Log(root, "hand rope", prev, hand, .042f, rope);
                    if (i % 2 == 0) LingmuDressKit.Log(root, "suspender", foot, hand, .026f, rope);
                    prev = hand;
                }
            }
        }

        // Sibling of the imported model: the prefab's fit scale must not scale the far abutment.
        var landing = new GameObject("cloud bridge abutment").transform; landing.SetParent(parent, false);
        var end = start + along * full;
        var rock = LingmuDressKit.SharedMat("Cloud granite", 0xa9a69b);
        var rockDeep = LingmuDressKit.SharedMat("Cloud granite deep", 0x878379);
        var cap = LingmuDressKit.SharedMat("Dressed sandstone", 0xd6c4a4);
        var turf = LingmuDressKit.SharedMat("Islet moss", 0x85ae5e);
        var turfLight = LingmuDressKit.SharedMat("Islet meadow", 0x99bf6f);
        Vector3 At(float a, float y, float s) => end + along * a + Vector3.up * y + side * s;
        float yaw = dir == 1 ? 90 : dir == -1 ? -90 : 0;
        // 12-12 (QS, review round 10): Only the northern broken span gets the new islet. Home and the eastern return bridge share this builder.
        bool northIslet = broken && dir == 0;
        if (northIslet) NorthIslet(landing, end, rot);
        else
        {
            // Multi-tiered far-bank island arc (replaces tiny isolated mud mound so distant bridgeheads read as full wooded islets)
            LingmuDressKit.Pebble(landing, "islet keel main", At(3.2f, -2.15f, .1f), new Vector3(5.6f, 4.0f, 7.6f), yaw + 9, rockDeep);
            LingmuDressKit.Pebble(landing, "islet keel flank l", At(2.5f, -1.65f, -2.8f), new Vector3(3.6f, 2.9f, 3.8f), yaw - 18, rock);
            LingmuDressKit.Pebble(landing, "islet keel flank r", At(2.9f, -1.75f, 2.9f), new Vector3(3.8f, 3.0f, 3.9f), yaw + 24, rock);
            LingmuDressKit.Pebble(landing, "bridgehead ledge", At(2.7f, -.56f, 0), new Vector3(6.8f, 1.15f, 9.2f), yaw, rock);
            LingmuDressKit.Pebble(landing, "bridgehead moss", At(2.9f, -.14f, .05f), new Vector3(6.4f, .38f, 8.6f), yaw - 5, turf);
            LingmuDressKit.Pebble(landing, "bridgehead crown", At(3.8f, .02f, .2f), new Vector3(4.6f, .42f, 6.2f), yaw + 11, turfLight);
            // Natural boulders framing the far bank
            LingmuDressKit.Pebble(landing, "far boulder l", At(1.6f, .05f, -2.5f), new Vector3(1.25f, .78f, 1.15f), yaw + 35, rock);
            LingmuDressKit.Pebble(landing, "far boulder r", At(2.1f, .02f, 2.7f), new Vector3(1.45f, .86f, 1.25f), yaw - 25, rock);
            LingmuDressKit.Pebble(landing, "far pebble", At(4.9f, .08f, -1.8f), new Vector3(.9f, .52f, .85f), yaw + 60, rockDeep);
        }
        // Distant foliage & lantern on the far bank (Foliage.ApplyScene upgrades trees/bushes automatically at runtime)
        void FarProp(string folder, float a, float s, float size, Fit fit, float turn, float yOff = -.08f)
        {
            var asset = Asset(Props + folder);
            if (!asset) return;
            var g = (GameObject)PrefabUtility.InstantiatePrefab(asset, landing);
            g.transform.rotation = Quaternion.Euler(0, turn, 0) * g.transform.rotation;
            var bb = Bounds(g);
            float now = fit == Fit.Height ? bb.size.y : Mathf.Max(bb.size.x, bb.size.z);
            g.transform.localScale *= size / Mathf.Max(now, 1e-4f);
            bb = Bounds(g);
            var p = At(a, yOff, s);
            g.transform.position += new Vector3(p.x - bb.center.x, p.y - bb.min.y, p.z - bb.center.z);
            if (folder == "C14_lamp")
                // 12-12 (QS, review round 10): The lamp's pool must lie parallel to the new turf.
                OutdoorFixture.Attach(g, OutdoorFixture.Surface.Lamp).lampGroundNormal = northIslet ? Vector3.up : (Vector3.up - .10f * side - .15f * along).normalized;
        }
        FarProp("C38-C40_tree_round", 3.6f, -2.2f, 3.3f, Fit.Height, yaw + 35);
        FarProp("C39_tree_b", 4.6f, 1.4f, 3.9f, Fit.Height, yaw + 110);
        FarProp("C38-C40_tree_round", 3.2f, 2.9f, 2.85f, Fit.Height, yaw + 210);
        FarProp("C41_bush", 1.9f, -1.75f, 1.1f, Fit.Width, yaw + 45);
        FarProp("C40_shrub_leafy", 2.2f, 1.95f, .95f, Fit.Width, yaw + 160);
        FarProp("C41_bush", 4.4f, -.35f, 1.15f, Fit.Width, yaw + 280, -.02f);
        // 12-12 (QS, review round 10): Lower the lamp foot with the flattened crown, keeping the other landings at their old height. 建议
        FarProp("C14_lamp", 1.05f, -1.15f, 1.65f, Fit.Height, yaw, northIslet ? 0 : .079f);

        for (int j = -1; j <= 1; ++j)
            LingmuDressKit.Form(landing, "bridge bearing stone", PrimitiveType.Cube, At(.26f,-.123f,j*.53f), rot,
                new Vector3(.513f,.24f,.83f), cap);
        for (int i = 0; i < 3; ++i)
            LingmuDressKit.Form(landing, "landing timber", PrimitiveType.Cube, At(.19f + i*.25f,.006f,0), rot, new Vector3(1.25f,.083f,.231f), wood);
        foreach (float s in new[] { -.72f, .72f })
        {
            LingmuDressKit.Log(landing, "tie post", At(.28f,-.14f,s), At(.28f,.63f,s), .128f, wood);
            LingmuDressKit.Log(landing, "rope binding", At(.28f,.45f,s), At(.28f,.525f,s), .148f, rope);
        }
        if (broken)
        {
            // A matching remnant on the other side: intentional missing span, no new walkable tiles.
            foreach (float s in new[] { -.42f, .42f })
                LingmuDressKit.Log(landing, "broken stringer", At(-1.34f,-.17f,s), At(.30f,-.09f,s), .10f, wood);
            for (int i = 1; i <= 4; ++i)
                LingmuDressKit.Form(landing, "far broken plank", PrimitiveType.Cube, At(-i*.29f,-.052f-i*.012f,0),
                    rot * Quaternion.Euler(0, i == 4 ? 8 : 0, 0), new Vector3(1.12f,.083f,.26f), wood);
        }
        var fogTex = Illustration(LingmuDressKit.Shared, "bridge_vapour", 192, 128, true, (u, v) =>
        {
            float x = (u - .5f) * 2, y = (v - .5f) * 2;
            float n = Mathf.PerlinNoise(4 + u * 7, v * 6);
            float a = 1 - E(.29f, .92f, x*x + y*y + .31f * (n - .5f));
            return new Color(.94f + .06f*n, .95f + .045f*n, 1, a * (.50f + .5f*n));
        });
        var fog = LingmuDressKit.Transparent(LingmuDressKit.Shared, "Bridge vapour", fogTex, new Color(1,.985f,.954f,.54f));
        for (int i = 0; i < 5; ++i)
        {
            float s = (i % 2 == 0 ? 1 : -1) * (.79f + i*.13f);
            LingmuDressKit.Form(landing, "bridgehead mist", PrimitiveType.Quad, At(.65f + .31f*i, -.85f + .16f*i, s),
                rot * Quaternion.Euler(0, i*57-38, -6+i*3), new Vector3(3.04f + .18f*i,1.35f+.12f*i,1), fog);
        }
    }

    public static void Fence(Transform parent, int x, int y, int w, int h)
    {
        var root = new GameObject("expansion fence").transform; root.SetParent(parent, false);
        var a = HomeIslandLayout.TileToWorld(x - .5f, y - .5f); var b = HomeIslandLayout.TileToWorld(x + w - .5f, y + h - .5f);
        var corners = new[] { a, new Vector3(b.x, 0, a.z), b, new Vector3(a.x, 0, b.z) };
        var seg = Asset(Props + "C29_fence"); var wood = seg ? null : LingmuDressKit.SharedMat("Fence cedar", 0x946b4b);
        for (int i = 0; i < 4; ++i)
        {
            var p = corners[i]; var q = corners[(i + 1) % 4];
            int n = Mathf.Max(1, Mathf.RoundToInt(Vector3.Distance(p, q))); var step = (q - p) / n;
            float yaw = Mathf.Atan2(-step.z, step.x) * Mathf.Rad2Deg;
            if (!seg) LingmuDressKit.Form(root, "rail", PrimitiveType.Cube, (p+q)/2 + Vector3.up*.35f, Quaternion.Euler(0,yaw,0),
                new Vector3(Vector3.Distance(p,q)+.06f,.06f,.06f), wood);
            for (int j = 0; j < n; ++j)
            {
                var pos = p + step * j;
                bool isGate = i == 2 && j == n / 2;
                if (seg)
                {
                    var g = (GameObject)PrefabUtility.InstantiatePrefab(seg, root);
                    if (isGate) g.name = "expansion gate";
                    g.transform.rotation = Quaternion.Euler(0, yaw, 0) * g.transform.rotation;
                    var bb = Bounds(g);
                    // Slender pastoral garden fence (~0.54 m tall, ~0.60x post thickness) instead of chunky fortress posts
                    float along = Mathf.Abs(step.x) > Mathf.Abs(step.z) ? bb.size.x : bb.size.z;
                    float lenScale = step.magnitude * 1.03f / Mathf.Max(along, 1e-4f);
                    float hScale = .54f / Mathf.Max(bb.size.y, 1e-4f);
                    float thickScale = hScale * .88f;
                    var s = g.transform.localScale;
                    g.transform.localScale = new Vector3(s.x * lenScale, s.y * hScale, s.z * thickScale);
                    bb = Bounds(g);
                    g.transform.position = new Vector3(pos.x, g.transform.position.y - bb.min.y, pos.z);
                    ContactShadow.AddStatic(g, .72f);
                }
                else
                {
                    var post = LingmuDressKit.Form(root, isGate ? "expansion gate" : "post", PrimitiveType.Cube, pos + Vector3.up * .26f, I, new Vector3(.08f, .52f, .08f), wood);
                }
            }
        }
    }
}
