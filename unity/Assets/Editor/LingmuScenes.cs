// Builds the scenes of the game from code: the title page, the home island, the expedition island, 风铃小镇 and the
// cozy 3D cottage room (hand-painted wood-plank floor, pastel-sage striped wainscoting walls, sunlit arched windows
// with golden light shafts, woven rug, 3D carved bed & framed corkboard, plus 3D rope bridges & cedar fences).
//   Unity.exe -batchmode -force-d3d11 -projectPath unity -executeMethod LingmuScenes.BuildAll -quit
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
    [MenuItem("Lingmu/Build All Scenes")]
    public static void BuildAll()
    {
        AssetDatabase.Refresh();
        EnsureSharedMaterials();
        LingmuModelImport.FixClips();
        UpdateLibrary();
        BuildTitle();
        HomeIslandBuilder.Build();
        BuildExpedition();
        BuildTown();
        BuildHouse();
        UpdateGrading();
        Debug.Log("[Lingmu] all scenes built");
    }

    static UnityEngine.SceneManagement.Scene NewScene() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

    [MenuItem("Lingmu/Build Title")]
    public static void BuildTitle()
    {
        var scene = NewScene();
        var L = HomeIslandLayout.Generate();
        var gen = Folder("Title");
        HomeIslandBuilder.BuildWorld(L, gen);
        var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
        var cam = camGo.AddComponent<Camera>(); cam.fieldOfView = 42; cam.nearClipPlane = 0.2f; cam.farClipPlane = 600;
        var data = camGo.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>(); data.renderPostProcessing = true;
        var c = L.CottageRect;
        var stage = new GameObject("Stage").AddComponent<TitleStage>();
        stage.focus = HomeIslandLayout.TileToWorld(c.x + c.w / 2f - 0.5f, c.y + c.h / 2f + 0.5f);
        stage.heroAt = HomeIslandLayout.TileToWorld(c.x + c.w / 2f - 0.2f, c.y + c.h + 2.2f);
        Grading(gen);
        new GameObject("Title").AddComponent<TitleUI>();
        SaveScene(scene, "Title");
    }

    [MenuItem("Lingmu/Build Expedition")]
    public static void BuildExpedition()
    {
        var scene = NewScene();
        var gen = Folder("Expedition");
        var sun = SkyAndSun(gen);
        CloudSea(gen, new Vector3(20, 0, -15));
        var (player, mover) = MakePlayer(new Vector3(20, 0, -20), null);
        MakeCamera(player, mover);
        Grading(gen);
        new GameObject("Expedition").AddComponent<ExpeditionArea>();
        AddGame(player, sun);
        SaveScene(scene, "Expedition");
    }

    [MenuItem("Lingmu/Build Town")]
    public static void BuildTown()
    {
        var scene = NewScene();
        var gen = Folder("Town");
        var sun = SkyAndSun(gen);
        int W = TownArea.W, H = TownArea.H;
        var (east, north) = TownArea.Bridges();
        var plaza = new Vector2(W / 2f, H / 2f);
        var ground = new GameObject("Island"); ground.SetActive(false);
        ground.AddComponent<IslandTerrain>().preset = "town";
        ground.SetActive(true);
        var walk = ground.AddComponent<IslandWalkMap>();
        walk.Init(W, H, TownArea.Land);
        ground.AddComponent<GrassField>().seed = 777;
        CloudSea(gen, new Vector3(W / 2f, 0, -H / 2f));
        var props = new GameObject("Props").transform;
        foreach (var h in TownArea.Houses)
        {
            Place(props, Props + (h.npc == "granny" ? "C02_bld_shop_granny" : h.npc == "ali" ? "C03_bld_workshop" : "C04_bld_lab"), h.x + h.w / 2f - 0.5f, h.y + h.h / 2f - 0.5f, 4.6f, Fit.Width, h.yaw);
            for (int y = h.y; y < h.y + h.h; y++) for (int x = h.x; x < h.x + h.w; x++) walk.Block(x, y);
            var who = h.npc == "granny" ? "B01_npc_granny" : h.npc == "ali" ? "B02_npc_ali" : "B03_npc_lumi";
            var npc = Place(props, Chars + who, h.sx, h.sy, 1.3f, Fit.Height, h.y < H / 2 ? 180 : 0);
            var npcAnim = npc.GetComponentInChildren<Animator>() ?? npc.AddComponent<Animator>();
            npcAnim.runtimeAnimatorController = Locomotion(Chars + who); npcAnim.applyRootMotion = false;
            npc.AddComponent<NpcIdle>();
            walk.Block(h.sx, h.sy);
        }
        var fountain = Place(props, Props + "C06_fountain", plaza.x - 0.5f, plaza.y - 0.5f, 2.2f, Fit.Width, 0);
        var fb = Bounds(fountain);
        var spray = new GameObject("fountain water").AddComponent<FxEmitter>(); spray.transform.SetParent(fountain.transform, true);
        spray.transform.position = new Vector3(fb.center.x, fb.min.y + 0.29f * fb.size.y, fb.center.z);
        spray.kind = "fountain"; spray.size = 0.42f * Mathf.Max(fb.size.x, fb.size.z); spray.spout = 0.6f * fb.size.y;
        var pool = new GameObject("fountain pool").AddComponent<Lingmu.World.WaterDisc>(); pool.transform.SetParent(fountain.transform, true);
        pool.transform.position = new Vector3(fb.center.x, fb.min.y + 0.3f * fb.size.y, fb.center.z);
        pool.radius = 0.43f * Mathf.Max(fb.size.x, fb.size.z); pool.enabled = false; pool.enabled = true;
        foreach (var (fx, fy) in new[] { (-1, -1), (0, -1), (-1, 0), (0, 0) }) walk.Block((int)plaza.x + fx, (int)plaza.y + fy);
        foreach (var (dx, dy) in new[] { (-5.5f, -3f), (5.5f, -3f), (-5.5f, 3f), (5.5f, 3f) })
        {
            float lx = plaza.x + dx - 0.5f, ly = plaza.y + dy - 0.5f;
            var lamp = Place(props, Props + "C14_lamp", lx, ly, 1.8f, Fit.Height, 0);
            var l = new GameObject("lamp light").AddComponent<Light>(); l.transform.SetParent(lamp.transform, false);
            l.transform.position = HomeIslandLayout.TileToWorld(lx, ly) + Vector3.up * 1.6f; l.type = LightType.Point; l.color = new Color(1f, 0.8f, 0.5f); l.range = 5; l.intensity = 1.2f; l.shadows = LightShadows.None;
            walk.Block(Mathf.FloorToInt(lx + 0.5f), Mathf.FloorToInt(ly + 0.5f));
        }
        RopeBridge(props, east.x + 0.5f, east.y, 1);
        RopeBridge(props, north.x, north.y - 0.5f, 0, broken: true);
        var (player, mover) = MakePlayer(HomeIslandLayout.TileToWorld(east.x - 1, east.y), walk);
        MakeCamera(player, mover);
        Grading(gen);
        var area = new GameObject("Town").AddComponent<TownArea>(); area.walk = walk;
        AddGame(player, sun);
        SaveScene(scene, "Town");
    }

    [MenuItem("Lingmu/Build House")]
    public static void BuildHouse()
    {
        var scene = NewScene();
        var gen = Folder("House");
        var sun = SkyAndSun(gen, indoor: true);
        // warm golden-morning room backdrop instead of cold grey skybox void outside the cutaway walls
        int cols = HouseArea.Cols, rows = HouseArea.Rows, rw = Lingmu.Rules.House.RoomW, rh = Lingmu.Rules.House.RoomH;
        var room = new GameObject("Room").transform;
        var walk = room.gameObject.AddComponent<IslandWalkMap>();
        walk.Init(cols, rows, (x, y) => x >= HouseArea.OX && x < HouseArea.OX + rw && y >= HouseArea.OY && y < HouseArea.OY + rh);

        var lit = Shader.Find("Universal Render Pipeline/Lit");
        var unlit = Shader.Find("Universal Render Pipeline/Unlit");
        Texture2D Htex(string fn) => AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/House/" + fn);
        Material M(string n, Color c, float smooth = 0.12f) { var m = SaveMat(new Material(lit), gen, n); m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); return m; }
        Material CutoutCard(string n, Texture2D t)
        {
            var m = SaveMat(new Material(lit), gen, n);
            m.SetColor("_BaseColor", Color.white); m.SetFloat("_Smoothness", 0.08f);
            if (t) m.SetTexture("_BaseMap", t);
            m.SetFloat("_AlphaClip", 1); m.SetFloat("_Cutoff", 0.4f); m.EnableKeyword("_ALPHATEST_ON");
            m.SetOverrideTag("RenderType", "TransparentCutout"); m.renderQueue = 2450;
            return m;
        }
        Material SoftBeam(string n, Color c)
        {
            var m = SaveMat(new Material(unlit), gen, n);
            m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0); m.SetFloat("_ZWrite", 0);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.SetOverrideTag("RenderType", "Transparent"); m.renderQueue = 3000;
            m.SetColor("_BaseColor", c);
            return m;
        }

        var floorTex = Htex("house_floor.png"); var floorN = Htex("house_floor_n.png");
        var wallTex = Htex("house_wall.png");
        var winTex = Htex("house_window.png"); var boardTex = Htex("house_board.png"); var rugTex = Htex("house_rug.png");
        var sunPatchTex = Htex("house_sunpatch.png");

        var floorM = M("Floor", Color.white, 0.18f);
        if (floorTex) { floorM.SetTexture("_BaseMap", floorTex); floorM.SetTextureScale("_BaseMap", new Vector2(rw / 3f, rh / 2.5f)); }
        else floorM.SetColor("_BaseColor", new Color(0.82f, 0.63f, 0.42f));
        if (floorN) { floorM.SetTexture("_BumpMap", floorN); floorM.SetFloat("_BumpScale", 0.85f); floorM.EnableKeyword("_NORMALMAP"); }

        // Unity's Cube -Z face (facing South toward camera) flips V: scale Y = -1 puts wainscoting at the bottom!
        var wallN = M("WallNorth", Color.white, 0.06f);
        if (wallTex) { wallN.SetTexture("_BaseMap", wallTex); wallN.SetTextureScale("_BaseMap", new Vector2(rw / 3f, -1f)); wallN.SetTextureOffset("_BaseMap", new Vector2(0, 1f)); }
        else wallN.SetColor("_BaseColor", new Color(0.96f, 0.92f, 0.84f));

        var wallSide = M("WallSide", Color.white, 0.06f);
        if (wallTex) { wallSide.SetTexture("_BaseMap", wallTex); wallSide.SetTextureScale("_BaseMap", new Vector2(rh / 3f, 1f)); }
        else wallSide.SetColor("_BaseColor", new Color(0.96f, 0.92f, 0.84f));

        var trimM = M("Trim", new Color(0.56f, 0.37f, 0.23f), 0.16f);
        var surroundM = M("Surround", new Color(0.28f, 0.22f, 0.17f), 0.02f);   // warm dark cocoa framing outside the cutaway room

        GameObject Box(string n, Material m, Vector3 centre, Vector3 size)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.name = n; g.transform.SetParent(room, false);
            g.transform.position = centre; g.transform.localScale = size; g.GetComponent<Renderer>().sharedMaterial = m;
            Object.DestroyImmediate(g.GetComponent<Collider>());
            return g;
        }
        GameObject Quad(string n, Material m, Vector3 pos, Quaternion rot, Vector3 scale)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad); q.name = n; q.transform.SetParent(room, false);
            q.transform.SetPositionAndRotation(pos, rot); q.transform.localScale = scale;
            var r = q.GetComponent<Renderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off;
            Object.DestroyImmediate(q.GetComponent<Collider>());
            return q;
        }

        Vector3 C(float x, float y) => HouseArea.Cell(x, y);
        var mid = (C(0, 0) + C(rw - 1, rh - 1)) / 2;

        // warm backdrop plane below the room so the cutaway perimeter looks clean instead of blue-grey skybox
        Box("backdrop floor", surroundM, mid + Vector3.down * 0.22f, new Vector3(44f, 0.1f, 36f));

        var floor = Box("floor", floorM, mid + Vector3.down * 0.05f, new Vector3(rw, 0.1f, rh));
        floor.AddComponent<BoxCollider>();
        // wooden floor border molding
        float northZ = C(0, -0.5f).z, southZ = C(0, rh - 0.5f).z, westX = C(-0.5f, 0).x, eastX = C(rw - 0.5f, 0).x;

        // striped wainscoting walls + sturdy corner timber posts & top beams (owner ref 06_家园布置.jpg)
        // Note: northZ = -1.0, southZ = -9.0 (room interior is northZ .. southZ, i.e. z <= northZ)
        Box("wall north", wallN, new Vector3(mid.x, 1.55f, northZ + 0.1f), new Vector3(rw + 0.4f, 3.1f, 0.2f));
        Box("wall west", wallSide, new Vector3(westX - 0.1f, 1.55f, mid.z), new Vector3(0.2f, 3.1f, rh + 0.4f));
        Box("wall east", wallSide, new Vector3(eastX + 0.1f, 1.55f, mid.z), new Vector3(0.2f, 3.1f, rh + 0.4f));
        Box("skirting north", trimM, new Vector3(mid.x, 0.08f, northZ - 0.02f), new Vector3(rw, 0.16f, 0.06f));
        Box("skirting west", trimM, new Vector3(westX + 0.02f, 0.08f, mid.z), new Vector3(0.06f, 0.16f, rh));
        Box("skirting east", trimM, new Vector3(eastX - 0.02f, 0.08f, mid.z), new Vector3(0.06f, 0.16f, rh));
        foreach (var (px, pz) in new[] { (westX, northZ), (eastX, northZ), (westX, southZ), (eastX, southZ) })
            Box("corner pillar", trimM, new Vector3(px, 1.55f, pz), new Vector3(0.24f, 3.15f, 0.24f));
        Box("beam north", trimM, new Vector3(mid.x, 3.05f, northZ - 0.02f), new Vector3(rw + 0.4f, 0.18f, 0.24f));

        // cutaway front wall with warm wood cap & doorway welcome mat
        float fz = southZ - 0.1f;
        Box("wall south left", trimM, new Vector3(C(2f, 0).x, 0.22f, fz), new Vector3(5f, 0.44f, 0.22f));
        Box("wall south right", trimM, new Vector3(C(9f, 0).x, 0.22f, fz), new Vector3(5f, 0.44f, 0.22f));
        Box("door mat", M("DoorMat", new Color(0.76f, 0.56f, 0.36f), 0.05f), new Vector3(C(5.5f, 0).x, 0.012f, C(0, rh - 0.42f).z), new Vector3(1.7f, 0.024f, 0.72f));

        // sunlit arched cottage windows + feathered 4-pane golden floor sun patches
        if (winTex)
        {
            var winM = CutoutCard("WindowMat", winTex);
            var sunPatchM = SoftBeam("SunPatch", new Color(1f, 0.94f, 0.74f, 0.36f));
            if (sunPatchTex) sunPatchM.SetTexture("_BaseMap", sunPatchTex);
            foreach (float wx in new[] { 3.8f, 10.1f })
            {
                var wp = new Vector3(C(wx, 0).x, 1.78f, northZ - 0.02f);
                // Unity Quad front face points -Z (South into the room): Quaternion.identity faces the camera!
                Quad("window north", winM, wp, Quaternion.identity, new Vector3(1.75f, 1.85f, 1f));
                Quad("sun patch", sunPatchM, new Vector3(wp.x + 0.2f, 0.008f, northZ - 1.55f), Quaternion.Euler(90, -8, 0), new Vector3(1.65f, 1.95f, 1f));
            }
            var wWest = new Vector3(westX + 0.02f, 1.78f, C(0, 4.2f).z);
            Quad("window west", winM, wWest, Quaternion.Euler(0, -90, 0), new Vector3(1.65f, 1.75f, 1f));
            Quad("sun patch west", sunPatchM, new Vector3(westX + 1.45f, 0.008f, wWest.z - 0.15f), Quaternion.Euler(90, 82, 0), new Vector3(1.55f, 1.85f, 1f));
        }

        // woven braided pom-pom center rug
        if (rugTex)
        {
            var rugM = CutoutCard("WelcomeRug", rugTex);
            Quad("cottage rug", rugM, new Vector3(C(5.5f, 0).x, 0.006f, C(0, 4.2f).z), Quaternion.Euler(90, 0, 0), new Vector3(2.6f, 2.6f, 1f));
        }

        // 3D carved wooden bed (C20_bed) top-left: yaw=180 places headboard flush against north wall, footboard facing south
        if (Asset(Props + "C20_bed"))
        {
            Place(room, Props + "C20_bed", 0.7f, 0.85f, 2.35f, Fit.Width, 180f);
        }
        else
        {
            var bedM = M("Bed", new Color(0.92f, 0.5f, 0.45f)); var sheetM = M("Sheet", new Color(0.98f, 0.96f, 0.9f));
            Box("bed frame", trimM, (C(0, 0) + C(1, 1)) / 2 + Vector3.up * 0.2f, new Vector3(1.8f, 0.4f, 1.9f));
            Box("bed sheet", bedM, (C(0, 0) + C(1, 1)) / 2 + new Vector3(0, 0.45f, -0.15f), new Vector3(1.7f, 0.12f, 1.4f));
            Box("pillow", sheetM, (C(0, 0) + C(1, 0)) / 2 + new Vector3(0, 0.5f, 0.1f), new Vector3(1.2f, 0.16f, 0.45f));
        }

        // framed walnut corkboard ("decorate board") on the room-facing -Z side of the north wall
        Box("decorate board backing", trimM, new Vector3(C(7.0f, 0).x, 1.72f, northZ - 0.025f), new Vector3(1.58f, 1.30f, 0.04f));
        if (boardTex)
        {
            var boardM = CutoutCard("BoardMat", boardTex);
            Quad("decorate board", boardM, new Vector3(C(7.0f, 0).x, 1.74f, northZ - 0.052f), Quaternion.identity, new Vector3(1.68f, 1.40f, 1f));
        }

        var lamp = new GameObject("room light").AddComponent<Light>();
        lamp.type = LightType.Point; lamp.transform.position = mid + Vector3.up * 2.8f;
        lamp.range = 14; lamp.intensity = 1.45f; lamp.color = new Color(1f, 0.91f, 0.76f); lamp.shadows = LightShadows.Soft;

        var (player, mover) = MakePlayer(C(5.5f, rh - 1.2f), walk);
        var cam = MakeCamera(player, mover, 5.4f, 0.58f);
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.24f, 0.18f, 0.14f);
        Grading(gen);
        var area = new GameObject("House").AddComponent<HouseArea>(); area.walk = walk;
        AddGame(player, sun, indoor: true);
        SaveScene(scene, "House");
    }

    // ---------- 3D rope suspension bridge & modular cedar farm fence ----------
    public static void RopeBridge(Transform parent, float tx, float ty, int dir, bool broken = false)
    {
        var folder = Props + (broken && Asset(Props + "C30_bridge_broken") ? "C30_bridge_broken" : "C30_bridge");
        if (Asset(folder))
        {
            var start = HomeIslandLayout.TileToWorld(tx, ty);
            var along = dir == 1 ? Vector3.right : Vector3.forward;
            var g = (GameObject)PrefabUtility.InstantiatePrefab(Asset(folder), parent);
            g.name = broken ? "broken bridge" : "rope bridge";
            float yaw = dir == 1 ? 0f : -90f;   // +X -> East (0°), or +Z North (-90°)
            g.transform.rotation = Quaternion.Euler(0, yaw, 0) * g.transform.rotation;
            var b = Bounds(g);
            float targetSpan = broken ? 1.85f : 4.35f;
            float span = dir == 1 ? b.size.x : b.size.z;
            g.transform.localScale *= targetSpan / Mathf.Max(span, 1e-4f);
            b = Bounds(g);
            var mid = start + along * (broken ? 0.85f : 2.15f);
            g.transform.position += new Vector3(mid.x - b.center.x, -0.26f - b.min.y, mid.z - b.center.z);
            return;
        }
        var plank = new Material(Shader.Find("Universal Render Pipeline/Lit")); plank.SetColor("_BaseColor", new Color(0.62f, 0.43f, 0.27f));
        var rope = new Material(Shader.Find("Universal Render Pipeline/Lit")); rope.SetColor("_BaseColor", new Color(0.85f, 0.75f, 0.55f));
        var root = new GameObject(broken ? "broken bridge" : "rope bridge").transform; root.SetParent(parent, false);
        var st = HomeIslandLayout.TileToWorld(tx, ty);
        var al = dir == 1 ? Vector3.right : Vector3.forward; var side = dir == 1 ? Vector3.forward : Vector3.right;
        for (int i = 0; i < 9; i++)
        {
            if (broken && (i == 4 || i == 5)) continue;
            var p = GameObject.CreatePrimitive(PrimitiveType.Cube); Object.DestroyImmediate(p.GetComponent<Collider>());
            p.transform.SetParent(root, false);
            float sag = Mathf.Sin(i / 8f * Mathf.PI) * 0.25f;
            p.transform.position = st + al * (0.3f + i * 0.45f) + Vector3.down * (0.05f + sag);
            p.transform.localScale = dir == 1 ? new Vector3(0.36f, 0.06f, 1.1f) : new Vector3(1.1f, 0.06f, 0.36f);
            p.GetComponent<Renderer>().sharedMaterial = plank;
        }
        foreach (var s in new[] { -0.55f, 0.55f })
            for (int i = 0; i < 2; i++)
            {
                var post = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Object.DestroyImmediate(post.GetComponent<Collider>());
                post.transform.SetParent(root, false); post.transform.position = st + side * s + al * (i * 4.1f) + Vector3.up * 0.35f; post.transform.localScale = new Vector3(0.1f, 0.4f, 0.1f);
                post.GetComponent<Renderer>().sharedMaterial = rope;
            }
    }

    public static void Fence(Transform parent, int x, int y, int w, int h)
    {
        var root = new GameObject("expansion fence").transform; root.SetParent(parent, false);
        var a = HomeIslandLayout.TileToWorld(x - 0.5f, y - 0.5f);
        var b = HomeIslandLayout.TileToWorld(x + w - 0.5f, y + h - 0.5f);
        var segAsset = Asset(Props + "C29_fence");
        var postAsset = Asset(Props + "C29_fence_post");
        if (segAsset)
        {
            var corners = new[] { a, new Vector3(b.x, 0, a.z), b, new Vector3(a.x, 0, b.z) };
            for (int side = 0; side < 4; side++)
            {
                var p0 = corners[side]; var p1 = corners[(side + 1) % 4];
                float len = Vector3.Distance(p0, p1);
                int n = Mathf.Max(1, Mathf.RoundToInt(len));
                var dir = (p1 - p0) / n;
                float yaw = Mathf.Atan2(-dir.z, dir.x) * Mathf.Rad2Deg;   // +X aligned along dir
                for (int k = 0; k < n; k++)
                {
                    var g = (GameObject)PrefabUtility.InstantiatePrefab(segAsset, root);
                    g.transform.rotation = Quaternion.Euler(0, yaw, 0) * g.transform.rotation;
                    var bb = Bounds(g);
                    float scale = dir.magnitude / Mathf.Max(bb.size.x, bb.size.z, 0.9f);
                    // C29_fence is authored at exact 1:1 metre scale (post at origin, rails spanning +X 1.0 m)
                    g.transform.localScale *= Mathf.Clamp(dir.magnitude, 0.85f, 1.15f);
                    bb = Bounds(g);
                    var pos = p0 + dir * k;
                    g.transform.position = new Vector3(pos.x, -bb.min.y, pos.z);
                    ContactShadow.AddStatic(g, 0.75f);
                }
            }
            return;
        }
        var wood = new Material(Shader.Find("Universal Render Pipeline/Lit")); wood.SetColor("_BaseColor", new Color(0.55f, 0.36f, 0.22f));
        void Post(Vector3 p) { var g = GameObject.CreatePrimitive(PrimitiveType.Cube); Object.DestroyImmediate(g.GetComponent<Collider>()); g.transform.SetParent(root, false); g.transform.position = p + Vector3.up * 0.3f; g.transform.localScale = new Vector3(0.12f, 0.6f, 0.12f); g.GetComponent<Renderer>().sharedMaterial = wood; }
        void Rail(Vector3 p, Vector3 q) { var g = GameObject.CreatePrimitive(PrimitiveType.Cube); Object.DestroyImmediate(g.GetComponent<Collider>()); g.transform.SetParent(root, false); g.transform.position = (p + q) / 2 + Vector3.up * 0.42f; g.transform.localScale = new Vector3(Mathf.Abs(q.x - p.x) + 0.08f, 0.08f, Mathf.Abs(q.z - p.z) + 0.08f); g.GetComponent<Renderer>().sharedMaterial = wood; }
        var c = new[] { a, new Vector3(b.x, 0, a.z), b, new Vector3(a.x, 0, b.z) };
        for (int i = 0; i < 4; i++) { Rail(c[i], c[(i + 1) % 4]); int n = Mathf.RoundToInt(Vector3.Distance(c[i], c[(i + 1) % 4])); for (int k = 0; k < n; k++) Post(Vector3.Lerp(c[i], c[(i + 1) % 4], k / (float)n)); }
    }
}
