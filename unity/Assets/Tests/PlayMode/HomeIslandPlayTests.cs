// Plays the real scenes for a moment, the way a player would go through them with one save: the title page, the home
// island (farm, panels stop the clock, sleeping), an expedition island (gathering, a chest, a battle on 自动, the night),
// the airship home, 风铃小镇 (talking to a resident) and the cottage room (placing furniture).
// Screenshots go to art/raw/unity/ui_*.png (dev PC only) so the layout can be checked without a phone.
using System.Collections;
using System.IO;
using System.Linq;
using Lingmu.Game;
using Lingmu.Rules;
using Lingmu.UI;
using Lingmu.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

// The dev PC is weak (8 GB, Intel HD 6000): with Blender busy beside it a test that takes ~90 s alone ran past the
// framework's 180 s default and failed on time alone (11-28). The waits and shots are fixed work, so allow 7 minutes.
[Timeout(420000)]
public class HomeIslandPlayTests
{
    [Test] public void 双指镜头_排除按键与摇杆_抬指接续转向()
    {
        var old = Lingmu.Player.OrbitCamera.OverUi;
        var screen = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Touchscreen>();
        var go = new GameObject("gesture test");
        try
        {
            var orbit = go.AddComponent<Lingmu.Player.OrbitCamera>();
            float initial = orbit.distance;
            int hits = 0;
            Lingmu.Player.OrbitCamera.OverUi = p => { hits++; return p.x > .9f * Screen.width; };
            void Touch(int id, UnityEngine.InputSystem.TouchPhase phase, float x)
            {
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(screen,
                    new UnityEngine.InputSystem.LowLevel.TouchState
                    {
                        touchId = id, phase = phase, pressure = 1,
                        position = new Vector2(x * Screen.width, .5f * Screen.height)
                    });
                UnityEngine.InputSystem.InputSystem.Update();
                orbit.SendMessage("ReadDrag");
            }
            const UnityEngine.InputSystem.TouchPhase down = UnityEngine.InputSystem.TouchPhase.Began,
                move = UnityEngine.InputSystem.TouchPhase.Moved,
                up = UnityEngine.InputSystem.TouchPhase.Ended;
            Touch(11, down, .96f); // UI
            Touch(12, down, .2f);  // joystick
            Touch(13, down, .64f);
            Touch(11, move, .78f);
            Touch(12, move, .72f);
            Touch(13, move, .58f);
            Assert.AreEqual(initial, orbit.distance, .001f, "按键和摇杆不参与捏合");
            Assert.Greater(orbit.yaw, .001f, "空白处的单指仍然能转镜");
            float yaw = orbit.yaw;
            Touch(14, down, .78f);
            Assert.AreEqual(initial, orbit.distance, .001f);
            Touch(14, move, .83f);
            Assert.AreEqual(initial * .8f, orbit.distance, .01f);
            Assert.AreEqual(yaw, orbit.yaw, .001f, "捏合时不转镜");
            Touch(13, up, .58f);
            Touch(14, move, .76f);
            Assert.Greater(orbit.yaw, yaw + .001f, "抬起第一指后第二指可接续转镜");
            Assert.AreEqual(3, hits, "只在右侧新触点按下时查询 UI");
        }
        finally
        {
            Lingmu.Player.OrbitCamera.OverUi = old;
            Object.DestroyImmediate(go);
            UnityEngine.InputSystem.InputSystem.RemoveDevice(screen);
        }
    }



    static string ShotDir => Path.GetFullPath(Path.Combine(Application.dataPath, "../../art/raw/unity"));
    string saveDir;

    [SetUp] public void UseTempSave()
    {
        Directory.CreateDirectory(ShotDir);
        PhoneScreen();
        saveDir = Path.Combine(Path.GetTempPath(), "lingmu-playtest-" + System.Guid.NewGuid().ToString("N"));
        GameSession.SaveDirOverride = saveDir;
        GameSession.ForgetState();
    }

    [TearDown] public void Clean()
    {
        GameSession.SaveDirOverride = null;
        GameSession.ForgetState();
        try { Directory.Delete(saveDir, true); } catch { }
    }

    // 12-05: batch runs have no game window and play on a 640x480 (4:3) screen, so the UI laid out for 4:3 and the 16:9
    // shots re-drew it on a shorter canvas: everything placed over the world (labels, the quest marker, speech bubbles)
    // slid up and sideways off its target (阿栗's name floated ~250 px over him). Play on a 16:9 phone-shaped screen
    // instead, the same size as the shots. Editor-only API, reached by name since this assembly also builds for players.
    static bool phoneScreen;
    internal static void PhoneScreen()
    {
        if (phoneScreen || !Application.isEditor) return;
        phoneScreen = true;
        var set = System.Type.GetType("UnityEditor.PlayModeWindow, UnityEditor.CoreModule")?.GetMethod("SetCustomRenderingResolution");
        try { set?.Invoke(null, new object[] { 1600u, 900u, "lingmu shots" }); }
        catch (System.Exception e) { Debug.LogWarning($"shots: could not set the play screen to 1600x900 ({e.InnerException?.Message ?? e.Message})"); }
    }

    // The game draws its UI as an overlay after the camera's colour grading. Rendering the canvas through the 3D camera
    // (the old way) graded the UI too and made every panel look grey. Now the scene is rendered on its own, the UI is
    // rendered by a plain camera once over black and once over white, and the two give each pixel's colour and
    // coverage exactly, so the UI is laid over the scene the way the player sees it.
    internal static void Shot(string name, Canvas canvas = null, int W = 1600, int H = 900)
    {
        Directory.CreateDirectory(ShotDir);
        var tex = Compose(canvas ? canvas : Object.FindAnyObjectByType<GameUI>()?.canvas, W, H);
        File.WriteAllBytes(Path.Combine(ShotDir, $"ui_{name}.png"), tex.EncodeToPNG());
        Object.Destroy(tex);
    }

    // 12-22 (Claude): the same picture to any path (JPG), with the interface or without it (Showcase)
    internal static void Photo(string path, bool hud, int W = 1600, int H = 900)
    {
        var game = hud ? Object.FindAnyObjectByType<GameUI>() : null; var front = hud ? Object.FindAnyObjectByType<TitleUI>() : null;
        var tex = Compose(game ? game.canvas : front ? front.canvas : null, W, H);
        File.WriteAllBytes(path, tex.EncodeToJPG(92));
        Object.Destroy(tex);
    }

    static Texture2D Compose(Canvas canvas, int W, int H)
    {
        var px = Grab(Camera.main, W, H);
        if (canvas)
        {
            var mode = canvas.renderMode;
            var ui = new GameObject("shot ui camera").AddComponent<Camera>();
            ui.enabled = false; ui.cullingMask = 1 << canvas.gameObject.layer; ui.clearFlags = CameraClearFlags.SolidColor; ui.orthographic = true;
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = ui; canvas.planeDistance = 1;
            ui.backgroundColor = Color.black; var onBlack = Grab(ui, W, H);
            ui.backgroundColor = Color.white; var onWhite = Grab(ui, W, H);
            canvas.renderMode = mode;
            Object.DestroyImmediate(ui.gameObject);
            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            var toLin = new float[256]; for (int i = 0; i < 256; i++) toLin[i] = linear ? Mathf.GammaToLinearSpace(i / 255f) : i / 255f;
            byte ToByte(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt((linear ? Mathf.LinearToGammaSpace(Mathf.Clamp01(v)) : v) * 255), 0, 255);
            for (int i = 0; i < px.Length; i++)
            {
                Color32 b = onBlack[i], w = onWhite[i], s = px[i];
                if (b.r == 0 && b.g == 0 && b.b == 0 && w.r == 255 && w.g == 255 && w.b == 255) continue;   // no UI here
                float cover = 1 - ((toLin[w.r] - toLin[b.r]) + (toLin[w.g] - toLin[b.g]) + (toLin[w.b] - toLin[b.b])) / 3f;
                float k = 1 - Mathf.Clamp01(cover);
                px[i] = new Color32(ToByte(toLin[b.r] + toLin[s.r] * k), ToByte(toLin[b.g] + toLin[s.g] * k), ToByte(toLin[b.b] + toLin[s.b] * k), 255);
            }
        }
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        tex.SetPixels32(px); tex.Apply();
        return tex;
    }

    static Color32[] Grab(Camera cam, int w, int h)
    {
        var rt = new RenderTexture(w, h, 24) { antiAliasing = 4 };
        cam.targetTexture = rt;
        Canvas.ForceUpdateCanvases();
        for (int i = 0; i < 4; i++) cam.Render();   // first frames on this PC can come out with the wrong textures
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
        RenderTexture.active = null; cam.targetTexture = null; rt.Release();
        var px = tex.GetPixels32();
        Object.Destroy(tex);
        return px;
    }

    static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }
    static IEnumerator Load(string scene) { SceneManager.LoadScene(scene); yield return Frames(6); }
    static IEnumerator WaitArea(string id) { for (int i = 0; i < 120 && (GameSession.I == null || GameSession.I.Area == null || GameSession.I.Area.Id != id); i++) yield return null; yield return Frames(4); }
    static void Click(string label) { var b = Object.FindObjectsByType<Button>(FindObjectsSortMode.None).FirstOrDefault(x => x.name == "button " + label && x.isActiveAndEnabled); Assert.IsNotNull(b, "按钮 " + label); b.onClick.Invoke(); }
    static void Stand(Vector3 at) { var p = GameSession.I.player; p.position = new Vector3(at.x, p.position.y, at.z); }

    // 12-05 P14: footsteps keep time with the hero's feet and sound like the ground under them
    [UnityTest] public IEnumerator P14_FootstepsFollowTheGround()
    {
        foreach (var g in new[] { "grass", "dirt", "wood", "stone" })
            for (int t = 1; t <= 3; t++)
            {
                var clip = Resources.Load<AudioClip>($"Audio/Sfx/step_{g}_{t}");
                Assert.IsNotNull(clip, $"脚步声 {g} {t}");
                var data = new float[clip.samples * clip.channels]; clip.GetData(data, 0);
                float peak = 0; foreach (var v in data) peak = Mathf.Max(peak, Mathf.Abs(v));
                if (t == 1) Debug.Log($"[P14] step_{g} {clip.length:0.00}s peak {peak:0.00}");
            }
        GameSession.UseState(SaveRules.NewGameState(starter: "fox")); yield return Load("HomeIsland");
        var home = (HomeArea)GameSession.I.Area; var L = home.Layout;
        Assert.AreEqual("dirt", home.Ground(HomeIslandLayout.TileToWorld(L.FarmRect.x + L.FarmRect.w / 2f, L.FarmRect.y + L.FarmRect.h / 2f)), "田里是土");
        Assert.AreEqual("grass", home.Ground(HomeIslandLayout.TileToWorld(L.Meadow.x, L.Meadow.y)), "草甸是草");
        var pier = HomeIslandLayout.TileToWorld(L.DockTile.x, L.DockTile.y);
        Assert.AreEqual("wood", home.Ground(pier + new Vector3(-.22f, 0, -.36f)), "码头上是木板");
        // walking: one step per footfall, on the ground under the hero. Start near the cottage where the stick's
        // (camera-relative) direction has 5 m of open ground ahead.
        var wm = Object.FindAnyObjectByType<IslandWalkMap>();
        var door = HomeIslandLayout.TileToWorld(L.CottageRect.x + L.CottageRect.w / 2f - .5f, L.CottageRect.y + L.CottageRect.h + 3f);
        var stick = new Vector2(0.6f, -0.8f);
        var camFwd = Vector3.ProjectOnPlane(Camera.main.transform.forward, Vector3.up).normalized;
        var walkDir = (camFwd * stick.y + Vector3.Cross(Vector3.up, camFwd) * stick.x).normalized;
        var start = Enumerable.Range(0, HomeIslandLayout.Cols * HomeIslandLayout.Rows)
            .Select(k => HomeIslandLayout.TileToWorld(k % HomeIslandLayout.Cols, k / HomeIslandLayout.Cols))
            .Where(c => Enumerable.Range(0, 21).All(r => Enumerable.Range(-1, 3).All(side =>
                wm.FootFits(c + walkDir * (r * .25f) + Vector3.Cross(Vector3.up, walkDir) * (side * .4f)))))
            .OrderBy(c => (c - door).sqrMagnitude).First();
        var feet = GameSession.I.player.GetComponent<Lingmu.Player.FootSteps>();
        Assert.IsNotNull(feet, "主角有脚步声");
        // batch mode never draws a frame, so the hero's animator (culled when unseen) would never move the feet: let it
        // animate to test steps that follow the feet, then cull it again to test the stride count it falls back on
        var heroAnim = GameSession.I.player.GetComponentInChildren<Animator>(); var culling = heroAnim.cullingMode;
        var ui = Object.FindAnyObjectByType<GameUI>(); ui.enabled = false;   // the touch UI would sample the stick away
        try
        {
            foreach (var mode in new[] { AnimatorCullingMode.AlwaysAnimate, culling })
            {
                heroAnim.cullingMode = mode; Stand(start); yield return new WaitForSeconds(.3f);
                int before = feet.Steps;
                Lingmu.Player.PlayerMover.Stick = stick; yield return new WaitForSeconds(1.5f);
                Lingmu.Player.PlayerMover.Stick = Vector2.zero;
                int steps = feet.Steps - before;
                Debug.Log($"[P14] {mode}: {steps} steps over {(GameSession.I.player.position - start).magnitude:0.0} m in 1.5 s, last on {feet.LastGround}");
                Assert.That(steps, Is.InRange(3, 12), $"{mode}: 走 1.5 秒大约 5–7 步");
                // 12-06 (QB-1): the home paths are paved now
                Assert.IsTrue(feet.LastGround is "grass" or "dirt" or "stone", $"家园上走的是草、土路或石板路，实际 {feet.LastGround}");
                yield return new WaitForSeconds(.4f);
            }
        }
        finally { Lingmu.Player.PlayerMover.Stick = Vector2.zero; ui.enabled = true; heroAnim.cullingMode = culling; }
        int still = feet.Steps; yield return new WaitForSeconds(.6f);
        Assert.AreEqual(still, feet.Steps, "站着不响");
        // the town plaza is paved
        yield return Load("Town");
        var plaza = HomeIslandLayout.TileToWorld(TownArea.W / 2f + 2f, TownArea.H / 2f);
        Assert.AreEqual("stone", GameSession.I.Area.Ground(plaza), "小镇广场是石板");
    }

    // 12-05 P14: the trees (everywhere) and the ponds (expedition islands; home and town float over the cloud sea) are
    // heard as the player comes near them, never indoors
    [UnityTest] public IEnumerator P14_NearSoundsFollowThePlayer()
    {
        foreach (var n in new[] { "water", "leaves" }) Assert.IsNotNull(Resources.Load<AudioClip>("Audio/Ambience/" + n), "近处环境声 " + n);
        GameSession.UseState(SaveRules.NewGameState(starter: "fox")); yield return Load("HomeIsland");
        var home = GameSession.I.Area;
        var tiles = WalkableTiles();
        var leafy = tiles.OrderByDescending(c => home.Nearby(c).leaves).First();
        var open = tiles.OrderBy(c => home.Nearby(c).leaves).First();
        var spread = tiles.Select(c => home.Nearby(c).leaves).OrderBy(v => v).ToList();
        Debug.Log($"[P14] home: leafy {home.Nearby(leafy)}, open {home.Nearby(open)}, {Lingmu.World.Foliage.Crowns.Count} crowns; leaves over the island: quartiles {spread[spread.Count / 4]:0.00} / {spread[spread.Count / 2]:0.00} / {spread[spread.Count * 3 / 4]:0.00}, {spread.Count(v => v >= .99f) * 100 / spread.Count}% full");
        Assert.IsTrue(tiles.All(c => home.Nearby(c).water == 0), "家园浮在云海上，没有水声");
        Assert.LessOrEqual(spread.Count(v => v >= .99f) * 4, spread.Count, "树叶声最响的地方不超过全岛 1/4（不然就成了一直在沙沙响）");
        Assert.Greater(home.Nearby(leafy).leaves, .6f, "树下听得见树叶");
        Assert.Greater(home.Nearby(leafy).leaves - home.Nearby(open).leaves, .5f, "空地上树叶声小得多");
        Stand(leafy); yield return new WaitForSeconds(2f);
        float leafLevel = GameAudio.NearLevel(1);
        Stand(open); yield return new WaitForSeconds(2f);
        float openLevel = GameAudio.NearLevel(1);
        Debug.Log($"[P14] leaves {leafLevel:0.00} under trees, {openLevel:0.00} in the open; ambience {GameAudio.AmbienceName}");
        Assert.Greater(leafLevel, .35f, "走到树下，树叶声起来");
        Assert.Greater(leafLevel - openLevel, .3f, "走到空地，树叶声退下去");
        Assert.AreEqual(GameTime.PhaseAt(GameSession.I.S.clock) == "night" ? "night" : "day", GameAudio.AmbienceName, "家园的环境声");
        // indoors: nothing near
        Stand(leafy); yield return new WaitForSeconds(1.5f);
        GameSession.I.GoTo("house"); yield return WaitArea("house"); yield return new WaitForSeconds(2f);
        Assert.AreEqual(0f, GameAudio.NearLevel(1), "屋里没有树叶声");
        // an expedition pond
        GameSession.UseState(P10Trip(10)); yield return Load("Expedition");
        var trip = GameSession.I.Area; var terrain = Object.FindAnyObjectByType<IslandTerrain>();
        foreach (var w in Object.FindObjectsByType<WildPet>(FindObjectsSortMode.None)) w.cooldown = Time.time + 999;   // a battle would mute the ambience
        tiles = WalkableTiles();
        var byPond = tiles.OrderBy(c => terrain.WaterDistance(c)).First();
        var dry = tiles.OrderByDescending(c => terrain.WaterDistance(c)).First();
        Debug.Log($"[P14] expedition: pond {trip.Nearby(byPond)} at {byPond}, dry {trip.Nearby(dry)} {terrain.WaterDistance(dry):0.0} m");
        Assert.Greater(trip.Nearby(byPond).water, .9f, "池塘边听得见水");
        Assert.Less(trip.Nearby(dry).water, .01f, "离池塘最远处听不见水");
        Stand(byPond); yield return new WaitForSeconds(2f);
        float pondLevel = GameAudio.NearLevel(0);
        Stand(dry); yield return new WaitForSeconds(2f);
        float dryLevel = GameAudio.NearLevel(0);
        Debug.Log($"[P14] water {pondLevel:0.00} by the pond, {dryLevel:0.00} far away; ambience {GameAudio.AmbienceName}");
        Assert.Greater(pondLevel, .85f, "走到池塘边，水声起来");
        Assert.Less(dryLevel, .05f, "走远了，水声退掉");
        Assert.AreEqual("wind", GameAudio.AmbienceName, "远征白天是风声");
    }

    // 12-05 R1 (round-2 review): world labels stay few and clear. Walking the home island at night (the review's
    // "小屋 信箱 营火 in a row" shot), no frame shows more than 3, none under a HUD block, none on top of another, none
    // outside the safe area; in town a resident's name sits just over the head, not a hand above it ("阿栗 too high").
    [UnityTest] public IEnumerator R1_WorldLabelsStayFewAndClear()
    {
        var st = SaveRules.NewGameState(starter: "fox"); st.clock = 21 * 60;
        GameSession.UseState(st); yield return Load("HomeIsland");
        var ui = Object.FindAnyObjectByType<GameUI>();
        var orbit = Camera.main.GetComponent<Lingmu.Player.OrbitCamera>();
        var layer = ui.transform.Find("safe area/hud/world labels");
        RectTransform Hud(string field) => typeof(GameUI).GetField(field, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(ui) switch
            { RectTransform r => r, Component c => c.transform as RectTransform, _ => null };
        var hud = new[] { "statusRt", "goalCard", "miniRoot", "moreTray", "joyBase", "actionBtn" }.Select(Hud).Where(r => r).ToList();
        hud.Add(ui.transform.Find("safe area/hud/clover") as RectTransform);
        Assert.GreaterOrEqual(hud.Count(r => r), 6, "找得到 HUD 各块");
        Rect OnScreen(RectTransform r) { var c = new Vector3[4]; r.GetWorldCorners(c); return Rect.MinMaxRect(c[0].x, c[0].y, c[2].x, c[2].y); }
        RectTransform[] Shown() => layer.GetComponentsInChildren<CanvasGroup>().Where(g => g.alpha > .01f).Select(g => (RectTransform)g.transform).ToArray();
        int most = 0, framesWithLabels = 0; Vector3 busiest = default;
        void Check(string where)
        {
            var shown = Shown(); var safe = Screen.safeArea;
            if (shown.Length > most) { most = shown.Length; busiest = GameSession.I.player.position; }
            if (shown.Length > 0) framesWithLabels++;
            Assert.LessOrEqual(shown.Length, 3, where + "：最多 3 个标签");
            for (int i = 0; i < shown.Length; i++)
            {
                var r = OnScreen(shown[i]); string text = shown[i].GetComponentInChildren<TMPro.TMP_Text>().text;
                Assert.IsTrue(r.xMin >= safe.xMin - 1 && r.xMax <= safe.xMax + 1 && r.yMin >= safe.yMin - 1 && r.yMax <= safe.yMax + 1, $"{where}：{text} 在安全区里");
                foreach (var h in hud)
                    if (h && h.gameObject.activeInHierarchy) Assert.IsFalse(r.Overlaps(OnScreen(h)), $"{where}：{text} 压在 {h.name} 上");
                for (int j = i + 1; j < shown.Length; j++) Assert.IsFalse(r.Overlaps(OnScreen(shown[j])), $"{where}：{text} 和别的标签叠在一起");
            }
        }
        var tiles = WalkableTiles();
        for (int k = 0; k < tiles.Count; k += Mathf.Max(1, tiles.Count / 28))
        {
            Stand(tiles[k]); orbit.Snap();
            for (int f = 0; f < 14; f++) { yield return null; Check($"夜里家园 {tiles[k]}"); }
        }
        Debug.Log($"[R1] home night: at most {most} labels, {framesWithLabels} frames with labels over {tiles.Count / Mathf.Max(1, tiles.Count / 28)} spots");
        Assert.Greater(framesWithLabels, 20, "走一圈总能看到标签");
        Stand(busiest); orbit.Snap(); yield return new WaitForSeconds(.8f); Check("最挤的地方"); Shot("r1_labels_home_night");
        // town: 阿栗's name right over the head
        var town = SaveRules.NewGameState(starter: "fox"); town.player.area = "town";
        GameSession.UseState(town); yield return Load("Town");
        ui = Object.FindAnyObjectByType<GameUI>(); layer = ui.transform.Find("safe area/hud/world labels");
        orbit = Camera.main.GetComponent<Lingmu.Player.OrbitCamera>();
        var ali = GameSession.I.Area.MapSpots().First(p => p.kind == "npc" && p.key == "ali");
        Stand(ali.pos + Vector3.back * 2.6f); orbit.Snap(); yield return new WaitForSeconds(.9f);
        var aliTag = Object.FindObjectsByType<WorldTag>(FindObjectsSortMode.None).Where(t => t.transform.parent)
            .OrderBy(t => (t.transform.parent.position - ali.pos).sqrMagnitude).First();
        var body = aliTag.transform.parent;
        Assert.Less(Vector3.Distance(body.position, ali.pos), 1f, "阿栗的模型");
        float top = body.GetComponentsInChildren<Renderer>().Where(r => r.enabled && !r.forceRenderingOff && !r.GetComponentInParent<WorldTag>() &&
            (r is MeshRenderer || r is SkinnedMeshRenderer)).Max(r => r.bounds.max.y);
        var head = Camera.main.WorldToScreenPoint(new Vector3(body.position.x, top, body.position.z));
        var name = Shown().Select(OnScreen).Where(r => r.xMin < head.x && r.xMax > head.x).OrderBy(r => Mathf.Abs(r.yMin - head.y)).ToArray();
        Assert.IsNotEmpty(name, "阿栗头上有名牌");
        float gap = name[0].yMin - head.y;
        Debug.Log($"[R1] ali: head top {top - body.position.y:0.00} m, name plate {gap:0} px above the head");
        Assert.That(gap, Is.InRange(-4f, 60f), "名牌就在头顶上方");   // 建议
        Shot("r1_labels_town_ali");
    }

    // 12-05 P16: butterflies over the grass by day (they shy away from the hero), fireflies at night, nothing indoors
    [UnityTest] public IEnumerator P16_CrittersLivenTheIslands()
    {
        Assert.IsNotNull(Resources.Load<Texture2D>("Textures/Critters/butterfly_wing"), "蝴蝶翅膀贴图");
        var state = SaveRules.NewGameState(starter: "fox"); state.clock = 10 * 60;
        GameSession.UseState(state); yield return Load("HomeIsland");
        var g = GameSession.I; g.timeScale = 0; g.S.clock = 10 * 60;
        yield return new WaitForSeconds(2.5f);
        var critters = AmbientCritters.Of(g.Area.gameObject.scene);
        Assert.IsNotNull(critters, "家园有小生命");
        var terrain = Object.FindAnyObjectByType<IslandTerrain>();
        Debug.Log($"[P16] home day: {critters.Butterflies} butterflies, {critters.Fireflies} fireflies");
        Assert.GreaterOrEqual(critters.Count, 3, "白天至少 3 只蝴蝶"); Assert.AreEqual(critters.Count, critters.Butterflies, "白天蝴蝶都在");
        Assert.AreEqual(0, critters.Fireflies, "白天没有萤火虫");
        for (int i = 0; i < critters.Count; i++)
        {
            var p = critters.ButterflyAt(i);
            Assert.IsNotNull(terrain.GroundAt(p), $"蝴蝶 {i} 在岛上方 {p}");
            Assert.That(p.y, Is.InRange(.2f, 2.2f), $"蝴蝶 {i} 的高度");
        }
        // what the player sees: the game camera on the hero, 2.2 m from a butterfly over open grass (no tree within 4 m)
        var crowns = Lingmu.World.Foliage.Crowns.Where(c => c && c.gameObject.activeInHierarchy && c.gameObject.scene == g.Area.gameObject.scene).Select(c => c.position).ToList();
        var meadow = WalkableTiles().Where(c => terrain.GroundAt(c) == "grass" && g.Area.Nearby(c).leaves == 0)
            .OrderBy(c => Vector3.Distance(c, critters.ButterflyAt(0))).First();
        int pick = 0; critters.MoveHomeForTest(pick, meadow); yield return new WaitForSeconds(1f);
        var orbit = Object.FindAnyObjectByType<Lingmu.Player.OrbitCamera>();
        var spot = meadow;
        Stand(spot + new Vector3(2.2f, 0, -.6f)); orbit.distance = 4.5f; orbit.pitch = .32f; orbit.yaw = -1.2f; orbit.Snap();
        yield return new WaitForSeconds(.3f); Shot("p16_butterfly");
        var cam = Camera.main; orbit.enabled = false;
        cam.transform.position = critters.ButterflyAt(pick) + new Vector3(.4f, .6f, -1.1f); cam.transform.LookAt(critters.ButterflyAt(pick));
        yield return null; Shot("p16_butterfly_close"); orbit.enabled = true;
        // shy: the hero walks right up to it
        var b0 = critters.ButterflyAt(pick); Stand(b0); yield return new WaitForSeconds(1.2f);
        var fled = critters.ButterflyAt(pick) - GameSession.I.player.position; fled.y = 0;
        Debug.Log($"[P16] butterfly fled to {fled.magnitude:0.00} m from the hero, height {critters.ButterflyAt(pick).y:0.00}");
        Assert.Greater(fled.magnitude, 1.0f, "主角走到跟前，蝴蝶飞开");
        // night: the butterflies fade out, fireflies come
        g.S.clock = 22 * 60; yield return new WaitForSeconds(3.5f);
        Debug.Log($"[P16] home night: {critters.Butterflies} butterflies, {critters.Fireflies} fireflies");
        Assert.AreEqual(0, critters.Butterflies, "夜里蝴蝶收起来"); Assert.GreaterOrEqual(critters.Fireflies, 4, "夜里有萤火虫");
        var grove = crowns.OrderBy(c => crowns.Count(o => Vector3.Distance(o, c) < 6f) > 2 ? 0 : 1).ThenBy(c => Vector3.Distance(c, spot)).First();
        Stand(grove + new Vector3(3f, 0, -2f)); orbit.distance = 7f; orbit.pitch = .3f; orbit.yaw = -.9f; orbit.Snap();
        yield return new WaitForSeconds(2.5f); Shot("p16_fireflies");
        // indoors: none
        g.S.clock = 10 * 60; GameSession.I.GoTo("house"); yield return WaitArea("house");
        Assert.IsNull(AmbientCritters.Of(GameSession.I.Area.gameObject.scene), "屋里没有蝴蝶");
    }

    // every tile centre the hero can stand on in the current area
    static System.Collections.Generic.List<Vector3> WalkableTiles()
    {
        var wm = Object.FindAnyObjectByType<IslandWalkMap>(); var t = Object.FindAnyObjectByType<IslandTerrain>();
        return Enumerable.Range(0, t.Cols * t.Rows).Select(k => HomeIslandLayout.TileToWorld(k % t.Cols, k / t.Cols)).Where(c => wm.FootFits(c)).ToList();
    }

    // P13c: every pet model carries a far LOD1 that rides LOD0's bones. Bake both after the clips have run: the deformed
    // shapes must coincide (catches wrong weights or bind poses). 建议容差：中心差 4%、尺寸差 8% 以内。
    [UnityTest] public IEnumerator P13_PetsCarryFarLod()
    {
        GameSession.UseState(SaveRules.NewGameState(starter: "fox")); yield return Load("HomeIsland");
        yield return new WaitForSeconds(.6f);
        var groups = Object.FindObjectsByType<LODGroup>(FindObjectsSortMode.None).Where(g => g.name.StartsWith("pet_")).ToArray();
        Assert.IsNotEmpty(groups, "宠物应带远景 LOD");
        foreach (var group in groups)
        {
            var lods = group.GetLODs();
            Assert.AreEqual(2, lods.Length, group.name);
            var near = (SkinnedMeshRenderer)lods[0].renderers[0]; var far = (SkinnedMeshRenderer)lods[1].renderers[0];
            Assert.LessOrEqual(far.sharedMesh.triangles.Length / 3, 2500, group.name);
            Assert.AreSame(near.rootBone, far.rootBone); CollectionAssert.AreEqual(near.bones, far.bones);
            Mesh a = new Mesh(), b = new Mesh();
            try
            {
                near.BakeMesh(a); far.BakeMesh(b);
                var ba = GeometryUtility.CalculateBounds(a.vertices, Matrix4x4.identity);
                var bb = GeometryUtility.CalculateBounds(b.vertices, Matrix4x4.identity);
                float size = ba.size.magnitude;
                Assert.Less((ba.center - bb.center).magnitude / size, .04f, group.name + " 远景网格偏离");
                Assert.Less((ba.size - bb.size).magnitude / size, .08f, group.name + " 远景网格变形");
            }
            finally { Object.Destroy(a); Object.Destroy(b); }
        }
        // All six species side by side, full and far meshes forced, for the review sheet.
        var six = new[] { "pet_fox", "pet_pup", "pet_acorn", "pet_shark", "pet_starbear", "pet_shadecat" };
        var origin = GameSession.I.player.position + new Vector3(0, 0, 3);
        var row = six.Select((k, i) => ModelLibrary.Place(k, null, origin + new Vector3((i - 2.5f) * .95f, 0, 0), .65f, true, 180)
            .GetComponent<LODGroup>()).ToArray();
        Assert.IsTrue(row.All(g => g), "六只宠物都应带远景 LOD");
        var ui = Object.FindAnyObjectByType<GameUI>(); ui.canvas.enabled = false;
        var cam = Camera.main; cam.GetComponent<Lingmu.Player.OrbitCamera>().enabled = false;
        foreach (var r in GameSession.I.player.GetComponentsInChildren<Renderer>()) r.enabled = false;
        // Close (4 m) to catch gross errors, then about 13 m up and back: a pet is ~6% of the screen, right at the switch.
        cam.transform.position = origin + new Vector3(0, 1.1f, -4.2f); cam.transform.LookAt(origin + Vector3.up * .35f);
        yield return new WaitForSeconds(.4f);
        foreach (var g in row) g.ForceLOD(0);
        yield return Frames(2); Shot("p13_lod_row_near");
        foreach (var g in row) g.ForceLOD(1);
        yield return Frames(2); Shot("p13_lod_row_far");
        cam.transform.position = origin + new Vector3(0, 6, -12); cam.transform.LookAt(origin + Vector3.up * .35f);
        foreach (var g in row) g.ForceLOD(0);
        yield return Frames(2); Shot("p13_lod_switch_near");
        foreach (var g in row) g.ForceLOD(1);
        yield return Frames(2); Shot("p13_lod_switch_far");
        foreach (var g in row) { g.ForceLOD(-1); Object.Destroy(g.gameObject); }
    }

    // P12 建议：固定的日期、等待上限和取景仅用于复现；战斗条件、奖励和昼夜分界取自正式规则。
    static GameState LighthouseNight(bool won = false)
    {
        var s = SaveRules.NewGameState(starter: "fox");
        s.day = 9; s.clock = GameTime.NightStart;
        var w = Progress.Of(s); w.bridge = w.lighthouseLit = true;
        w.lighthouseStep = Lighthouse.Text.repair_steps.Length; w.lighthouseBossDone = won;
        GameSession.UseState(s);
        return s;
    }

    static IEnumerator UntilP12(System.Func<bool> ready, float seconds)
    {
        float until = Time.realtimeSinceStartup + seconds;
        while (!ready() && Time.realtimeSinceStartup < until) yield return null;
        Assert.IsTrue(ready(), "等候 P12 画面超时");
    }

    [UnityTest] public IEnumerator 午夜前点灯_读完字幕仍可挑战_随后时间恢复()
    {
        var s = LighthouseNight();
        s.world.lighthouseLit = false;
        s.world.lighthouseStep = Lighthouse.StepCount - 1;
        foreach (var item in Lighthouse.Estimate(s, s.world.lighthouseStep))
            Inventory.AddItem(s.inventory, item.id, item.need);
        yield return Load("Town");
        var session = GameSession.I;
        var town = (TownArea)session.Area;
        var tower = town.MapSpots().Single(p => p.kind == "lighthouse");
        int night = GameTime.Bedtime - 5;
        s.clock = night;
        town.Act(tower);
        Assert.IsTrue(town.ReadingLampIntro && Lighthouse.CanStart(s));
        yield return UntilP12(() => !town.ReadingLampIntro, 100);
        Assert.AreEqual(night, s.clock);
        Assert.IsTrue(Lighthouse.CanStart(s));
        yield return UntilP12(() => s.clock > night, 12);
    }

    [UnityTest] public IEnumerator P12_BossEntryAndFight()
    {
        LighthouseNight(); yield return Load("Town");
        var session = GameSession.I;
        Assert.IsTrue(session.StartBossBattle());
        var gale = Object.FindAnyObjectByType<GaleView>();
        var arena = Object.FindAnyObjectByType<GaleArena>();
        Assert.AreEqual("starbear", gale.State.Foe.mon.species);
        var art = arena.transform.Find("pet starbear/jelly/boss_guardian");   // 12-06 (QB-3): the artwork rides the spring body
#if UNITY_EDITOR
        if (UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Characters/B01_fog_guardian/B01_fog_guardian.fbx"))
            Assert.IsNotNull(art, "BuildAll 应登记并使用正式模型");
#endif
        Assert.IsTrue(art || arena.transform.Find("pet starbear/jelly/pet_starbear"));
        var lamp = arena.transform.Find("lighthouse lantern");
        Assert.Greater(lamp.position.z, arena.transform.position.z);
        Assert.Less((arena.F(lamp.position) - Gale.BeamApex).Len, .001f);
        var ray = arena.transform.Find("灯塔光束").GetComponent<MeshFilter>();
        Assert.Less(Vector3.Distance(ray.transform.TransformPoint(ray.sharedMesh.vertices[0]),
            arena.W(Gale.BeamApex, arena.LampHeight)), .001f);
        if (ModelLibrary.HasModel("lighthouse")) Assert.IsNotNull(lamp.Find("lighthouse"));
        Assert.AreEqual("intro", gale.Phase);
        var foe = arena.transform.Find("pet starbear");
        float entryHeight = foe.position.y;
        Shot("p12_boss_entry");
        yield return UntilP12(() => gale.Phase == "aim", 7);
        Assert.Less(foe.position.y, entryHeight);
        Assert.IsFalse(gale.transform.Find("hint").gameObject.activeSelf);
        var an = art ? art.GetComponentInChildren<Animator>() : null;
        if (art) Assert.IsTrue(an.GetCurrentAnimatorStateInfo(0).IsName("hover"));
        gale.Fire(new GV(1, 0), .4f);
        yield return UntilP12(() => gale.Phase == "wild" && (!art || an.GetCurrentAnimatorStateInfo(0).IsName("fog_cast")), 20);
        Shot("p12_boss_fight");
    }

    static IEnumerator WinLighthouse()
    {
        var town = (TownArea)GameSession.I.Area;
        var tower = town.MapSpots().Single(p => p.kind == "lighthouse");
        Stand(tower.pos + Vector3.back * 1.4f);
        Camera.main.GetComponent<Lingmu.Player.OrbitCamera>().Snap();
        Assert.IsTrue(GameSession.I.StartBossBattle());
        var gale = Object.FindAnyObjectByType<GaleView>();
        yield return UntilP12(() => gale.Phase == "aim", 7);
        // Start at the last shot. The hit, calm, circle, result button, reward and save all use normal game entry points.
        var field = gale.State; var arena = Object.FindAnyObjectByType<GaleArena>();
        foreach (var fog in field.fog) arena.BreakFog(fog);
        field.fog.Clear(); field.field.rocks.Clear(); field.field.wind = default;
        field.Foe.calm = Gale.CalmMax - 1;
        gale.Fire(field.Foe.body.p - field.me.p, 1);
        yield return UntilP12(() => gale.Phase == "circle", 20);
        Assert.IsTrue(gale.TryCircle(gale.CircleAroundFoe()));
        yield return UntilP12(() => GameObject.Find("button 继续"), 8);
        Assert.AreEqual(GameSession.I.S.day, GameSession.Store.Load().state.world.endingPhotoDay);
    }

    [UnityTest] public IEnumerator P12_CeremonyPhotoAndJournal()
    {
        var s = LighthouseNight(); yield return Load("Town"); yield return WinLighthouse();
        string stone = GameData.Item(Lighthouse.RewardItem).name + " ×1";
        Assert.AreEqual(1, Object.FindObjectsByType<TMPro.TMP_Text>(FindObjectsSortMode.None).Count(t => t.text == stone));
        var shard = Growth.Shard("fox");
        int received = Inventory.CountOf(s.storage, shard);
        Assert.GreaterOrEqual(received, 3);
        var lines = Object.FindObjectsByType<TMPro.TMP_Text>(FindObjectsSortMode.None);
        Assert.AreEqual(1, lines.Count(t => t.text.StartsWith($"{GameData.Item(shard).name} ×{received}（")));
        Assert.AreEqual(1, lines.Count(t => t.text.Contains("在塔下等你合影")));
        Shot("ch1_lighthouse_rewards");
        var granny = GameObject.Find("B01_npc_granny").transform; var porch = granny.position;
        Click("继续");
        yield return UntilP12(() => GameObject.Find("ending captions"), 3);
        var captions = GameObject.Find("ending captions");
        Assert.IsTrue(captions.GetComponentsInChildren<TMPro.TMP_Text>().Any(t => EndingLines.Text.celebration.Contains(t.text)));
        yield return UntilP12(() => GameObject.Find("resident bubble"), 20);
        Assert.Greater(Vector3.Distance(granny.position, porch), 1);
        Assert.IsTrue(GameObject.Find("resident bubble").GetComponentsInChildren<TMPro.TMP_Text>()
            .Any(t => EndingLines.Text.residents["granny"].Contains(t.text)));
        Shot("p12_ceremony");
        yield return UntilP12(() => GameObject.Find("ending photo"), 36);
        var card = GameObject.Find("ending photo");
        Assert.IsTrue(card.GetComponentsInChildren<TMPro.TMP_Text>().Any(t => t.text.Contains($"第{s.day}天")));
        var still = card.GetComponentInChildren<RawImage>();
        Assert.IsNotNull(still.texture);
        Shot("p12_photo_card");
        var saved = GameSession.Store.Load().state;
        Assert.IsTrue(saved.world.lighthouseBossDone && saved.world.endingPhotoJpeg.Length > 0);
        var pixels = new Texture2D(2, 2);
        try
        {
            Assert.IsTrue(pixels.LoadImage(saved.world.endingPhotoJpeg));
            var colors = pixels.GetPixels32();
            Assert.IsTrue(colors.Any(c => c.r > colors[0].r + 8 || c.r < colors[0].r - 8), "合影应有实景明暗细节");
        }
        finally { Object.Destroy(pixels); }
        yield return UntilP12(() => GameObject.Find("ending chapter"), 8);
        Shot("p12_chapter_end");
        Click("回到小镇");
        Assert.IsFalse(GameSession.I.Clock.Paused);
        saved.day++; GameSession.UseState(saved); yield return Load("House");
        var session = GameSession.I;
        var journal = session.Area.MapSpots().Single(p => p.kind == "journal");
        var ui = Object.FindAnyObjectByType<GameUI>(); ui.Open(session.Area.Act(journal));
        var notes = ui.GetComponentsInChildren<TMPro.TMP_Text>().Single(t => t.text.StartsWith("灯塔旧笔记"));
        var toggle = notes.GetComponentInParent<Button>();
        Assert.IsNotNull(toggle);
        int letters = Guide.Stat(saved, "mail.first_return"), clover = saved.clover;
        toggle.onClick.Invoke();
        StringAssert.Contains(IslandNotes.Letters.First(l => l.trigger == "first_return").text, notes.text);
        StringAssert.Contains(Lighthouse.Text.intro.Last(), notes.text);
        toggle.onClick.Invoke();
        Assert.AreEqual(letters, Guide.Stat(saved, "mail.first_return"));
        Assert.AreEqual(clover, saved.clover);
        Click("雾散灯明那天");
        card = GameObject.Find("ending photo");
        Assert.IsTrue(card.GetComponentsInChildren<TMPro.TMP_Text>().Any(t => t.text.Contains($"第{s.day}天")));
        Assert.IsNotNull(card.GetComponentInChildren<RawImage>().texture);
    }

    [UnityTest] public IEnumerator P12_SkipKeepsRewardAndPhoto()
    {
        var s = LighthouseNight();
        s.inventory.Clear();
        foreach (var id in GameData.Items.Keys.Where(id => id != Lighthouse.RewardItem && id != "item_bigbag").Take(Crafting.BagSlots(s)))
            s.inventory.Add(new ItemStack(id, 1));
        yield return Load("Town"); yield return WinLighthouse();
        // 12-13 (Claude, batch 10 merge): QX-S S07 - a full bag no longer loses the light stone; it goes to the home storage.
        Assert.AreEqual(1, Object.FindObjectsByType<TMPro.TMP_Text>(FindObjectsSortMode.None)
            .Count(t => t.text == $"{GameData.Item(Lighthouse.RewardItem).name} ×1（背包满，已送至家园仓库）"));
        Assert.AreEqual(1, Inventory.CountOf(GameSession.I.S.storage, Lighthouse.RewardItem));
        Click("继续"); yield return UntilP12(() => GameObject.Find("ending captions"), 3);
        Click("跳过"); yield return UntilP12(() => GameObject.Find("ending chapter"), 2);
        var w = GameSession.Store.Load().state.world;
        Assert.AreEqual(s.day, w.endingPhotoDay); Assert.IsNotEmpty(w.endingPhotoJpeg);
        Click("回到小镇");
        Assert.IsFalse(GameSession.I.StartBossBattle());
    }

    [UnityTest] public IEnumerator P12_InterruptedPhotoResumesOnce()
    {
        LighthouseNight(); yield return Load("Town"); yield return WinLighthouse();
        var before = GameSession.Store.Load().state;
        Assert.IsNull(before.world.endingPhotoJpeg);
        int clover = before.clover, stones = Inventory.CountOf(before.inventory, Lighthouse.RewardItem);
        GameSession.UseState(before); yield return Load("Town");
        yield return UntilP12(() => GameObject.Find("ending captions"), 4);
        Click("跳过"); yield return UntilP12(() => GameObject.Find("ending chapter"), 3);
        var saved = GameSession.Store.Load().state;
        Assert.IsNotEmpty(saved.world.endingPhotoJpeg);
        Assert.AreEqual(before.world.endingPhotoDay, saved.world.endingPhotoDay);
        Assert.AreEqual(clover, saved.clover); Assert.AreEqual(stones, Inventory.CountOf(saved.inventory, Lighthouse.RewardItem));
        GameSession.UseState(saved); yield return Load("Town");
        Assert.IsNull(GameObject.Find("ending captions")); Assert.IsFalse(GameSession.I.Clock.Paused);
    }

    [UnityTest] public IEnumerator P12_GuardianPerchesAndSits()
    {
        var s = LighthouseNight(true); yield return Load("Town");
        var bird = GameObject.Find("守灯伙伴");
        Assert.IsNotNull(bird);
        var anim = bird.GetComponentInChildren<Animator>();
        bool original = bird.transform.Find("boss_guardian");
        if (original) Assert.IsTrue(anim.GetCurrentAnimatorStateInfo(0).IsName("perch"));
        var perch = bird.transform.position;
        // 12-05 review: frame the tower from the south so the perch is actually in the shot.
        Stand(GameSession.I.Area.MapSpots().Single(p => p.kind == "lighthouse").pos + Vector3.back * 4.5f);
        var orbit = Camera.main.GetComponent<Lingmu.Player.OrbitCamera>();
        orbit.yaw = 0; orbit.distance = 8; orbit.pitch = .3f; orbit.Snap();
        yield return Frames(2);
        var view = Camera.main.WorldToViewportPoint(perch);
        Assert.IsTrue(view.z > 0 && view.x > 0 && view.x < 1 && view.y > 0 && view.y < 1, "塔上的守灯伙伴应在画面里");
        Shot("p12_guardian_night");
        s.clock = GameTime.DayStart;
        yield return Frames(3);
        Assert.Less(bird.transform.position.y, perch.y);
        if (original) Assert.IsTrue(anim.GetCurrentAnimatorStateInfo(0).IsName("sit_tame"));
        var spot = GameSession.I.Area.MapSpots().Single(p => p.kind == "guardian");
        Assert.AreEqual("guardian", GameSession.I.Area.CurrentSpot(spot.pos).kind);
        string said = null;
        GameSession.I.Toast += line => said = line;
        Physics.SyncTransforms();
        var screen = Camera.main.WorldToScreenPoint(bird.GetComponent<BoxCollider>().bounds.center);
        ((TownArea)GameSession.I.Area).TapGuardian(Camera.main.ScreenPointToRay(screen));
        CollectionAssert.Contains(EndingLines.Text.guardian, said);
        yield return null;
        if (original) Assert.IsTrue(anim.GetCurrentAnimatorStateInfo(0).IsName("happy"));
    }

    [UnityTest] public IEnumerator P12_NightBeamAndChip()
    {
        var s = LighthouseNight(); yield return Load("HomeIsland");
        Assert.IsNull(GameObject.Find("远方灯塔光"));
        s.world.lighthouseBossDone = true; s.clock = GameTime.DayStart;
        yield return Frames(2); Assert.IsNull(GameObject.Find("远方灯塔光"));
        s.clock = GameTime.DuskStart;
        yield return UntilP12(() => GameObject.Find("远方灯塔光") && s.world.lastBeamNight == s.day, 5);
        Assert.IsTrue(Object.FindObjectsByType<TMPro.TMP_Text>(FindObjectsSortMode.None).Any(t => EndingLines.Text.night_beam.Contains(t.text)));
        var beam = GameObject.Find("远方灯塔光");
        Assert.AreEqual(4, beam.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3);
        Assert.AreEqual(1, beam.GetComponentsInChildren<Renderer>().Length);
        Assert.AreEqual(0, beam.GetComponentsInChildren<Light>().Length);
        s.clock = GameTime.NightStart;
        // 12-05 review: the bridge sits in the west woods; look west from inside the island, at the default pitch.
        var bridge = ((HomeArea)GameSession.I.Area).Layout.BridgeTile;
        Stand(HomeIslandLayout.TileToWorld(bridge.x + 10, bridge.y));
        var orbit = Camera.main.GetComponent<Lingmu.Player.OrbitCamera>();
        orbit.yaw = Mathf.PI / 2; orbit.pitch = .34f; orbit.distance = orbit.maxDistance; orbit.Snap();
        var visible = Camera.main.WorldToViewportPoint(beam.transform.position);
        Assert.IsTrue(visible.z > 0 && visible.x > 0 && visible.x < 1 && visible.y > 0 && visible.y < 1);
        yield return new WaitForSeconds(.3f); Shot("p12_beam_home");   // 12-05: after the toast's 0.17 s fade-in
        Assert.IsTrue(GameSession.Store.Load().state.world.lastBeamNight == s.day);
        yield return Load("Expedition");
        Assert.IsNotNull(GameObject.Find("远方灯塔光"));
        Assert.IsFalse(Object.FindObjectsByType<TMPro.TMP_Text>(FindObjectsSortMode.None)
            .Any(t => EndingLines.Text.night_beam.Contains(t.text)), "跨岛后同一晚不重播");
        s.clock = GameTime.DawnLimit; yield return Frames(2);
        Assert.IsNull(GameObject.Find("远方灯塔光"));
    }

    // P10 建议：固定种子、钟点、背包和观察距离仅用于复现画面，判定值取自实际规则。
    static GameState P10Trip(int hour = 10)
    {
        var state = SaveRules.NewGameState(seed: 316, starter: "acorn");
        Assert.IsTrue(Travel.Depart(state, "new").ok);
        state.clock = hour * 60;
        return state;
    }

    [UnityTest] public IEnumerator P10_FogAndCamp()
    {
        var state = P10Trip(20);
        var site = IslandGen.Generate(state.expedition.seed).camps.First();
        var fire = new Campfire { id = "p10", tx = site.tx, ty = site.ty, until = Night.AbsMinute(state) + Camp.FireStartMin };
        state.expedition.fires = new System.Collections.Generic.List<Campfire> { fire };
        state.inventory.RemoveAll(it => it.id == "item_wood" || it.id == "item_tent");
        Inventory.AddItem(state.inventory, "item_wood", 5);
        GameSession.UseState(state); yield return Load("Expedition");
        var g = GameSession.I; g.timeScale = 0; g.S.clock = state.clock = 20 * 60;
        var ui = Object.FindAnyObjectByType<GameUI>();
        yield return new WaitForSecondsRealtime(.5f);
        var chip = ui.transform.Find("safe area/hud/status/fog strip");
        Assert.IsTrue(chip && chip.gameObject.activeInHierarchy);
        Assert.AreEqual("起雾了 · 营火边更安心", chip.GetComponentInChildren<TMPro.TMP_Text>().text);
        StringAssert.DoesNotContain("快走开", Guide.Tips.Single(t => t.id == "night").text);
        Assert.IsFalse(ui.GetComponentsInChildren<TMPro.TMP_Text>().Any(t => t.text.Contains("快走开")));
        Shot("p10_fog_chip");
        Stand(HomeIslandLayout.TileToWorld(site.tx, site.ty) + Vector3.right);
        var spot = g.CurrentSpot(); Assert.AreEqual("fire", spot?.kind);
        ui.Open(g.Act(spot)); yield return Frames(2);
        Assert.IsTrue(g.Clock.Paused);
        Assert.IsTrue(ui.GetComponentsInChildren<TMPro.TMP_Text>().Any(t => t.text == "撑到 6:00 还需 4 根木材（持有 5）"));
        var sleep = GameObject.Find("button 在帐篷里睡到天亮").GetComponent<Button>();
        Assert.IsFalse(sleep.interactable);
        Assert.IsTrue(sleep.GetComponentsInChildren<TMPro.TMP_Text>().Any(t => t.text.Contains("工作台")));
        Shot("p10_camp_card");
        Click($"添一根柴 · 多烧 {Camp.FirePerWood / 60} 小时"); yield return Frames(2);
        Assert.IsTrue(ui.GetComponentsInChildren<TMPro.TMP_Text>().Any(t => t.text == "撑到 6:00 还需 3 根木材（持有 4）"));
        g.S.inventory.RemoveAll(it => it.id == "item_wood");
        Inventory.AddItem(g.S.inventory, "item_tent", 1); g.AfterAction(); yield return Frames(2);
        var add = GameObject.Find($"button 添一根柴 · 多烧 {Camp.FirePerWood / 60} 小时").GetComponent<Button>();
        Assert.IsFalse(add.interactable);
        Assert.IsTrue(add.GetComponentsInChildren<TMPro.TMP_Text>().Any(t => t.text.Contains("采一根木材")));
        sleep = GameObject.Find("button 在帐篷里睡到天亮").GetComponent<Button>();
        Assert.IsFalse(sleep.interactable);
        Assert.IsTrue(sleep.GetComponentsInChildren<TMPro.TMP_Text>().Any(t => t.text == "往营火再添 3 根木材"));
        fire.until = Camp.NextDawn(g.S); g.AfterAction(); yield return Frames(2);
        Assert.IsTrue(GameObject.Find("button 在帐篷里睡到天亮").GetComponent<Button>().interactable);
        Assert.IsTrue(ui.GetComponentsInChildren<TMPro.TMP_Text>().Any(t => t.text == "营火够烧到 6:00（持有 0 根木材）"));
        ui.Close();
        g.S.clock = GameTime.DayStart; yield return new WaitForSecondsRealtime(.4f);
        Assert.IsFalse(chip.gameObject.activeInHierarchy);
    }

    [UnityTest] public IEnumerator P10_MistRing()
    {
        var state = P10Trip(20);
        GameSession.UseState(state); yield return Load("Expedition");
        var g = GameSession.I; g.timeScale = 0;
        var ex = (ExpeditionArea)g.Area;
        // Seed one actual attack, independent of the random spawn direction or the player's light.
        var at = g.player.position;
        g.player.GetComponent<Lingmu.Player.PlayerMover>().enabled = false;
        var spirits = (System.Collections.Generic.List<(Night.Monster, GameObject)>)typeof(ExpeditionArea)
            .GetField("monsters", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(ex);
        spirits.Add((new Night.Monster { x = at.x * GameSession.PxPerMeter + Night.WarnRadius / 2, y = -at.z * GameSession.PxPerMeter }, Placeholder.FogMonster(ex.transform)));
        yield return null; yield return null;
        var mist = ex.transform.Find("warning");
        Assert.IsTrue(mist, "真正的雾怪攻击应在主角脚下留下提示");
        Assert.That(Vector3.ProjectOnPlane(mist.position - at, Vector3.up).magnitude, Is.LessThan(.02f));
        var mesh = mist.GetComponent<MeshFilter>();
        var petRing = Object.FindAnyObjectByType<WildPet>().transform.Find("notice ring");
        Assert.AreSame(mesh.sharedMesh, petRing.GetComponent<MeshFilter>().sharedMesh);
        Assert.AreSame(mist.GetComponent<MeshRenderer>().sharedMaterial, petRing.GetComponent<MeshRenderer>().sharedMaterial);
        Assert.That(mesh.sharedMesh.bounds.extents.x * mist.lossyScale.x, Is.EqualTo(Night.WarnRadius / GameSession.PxPerMeter).Within(.001));
        var view = mist.GetComponent<MeshRenderer>(); var ink = new MaterialPropertyBlock();
        view.GetPropertyBlock(ink); float progress = ink.GetVector("_RingStyle").y;
        g.PauseFor("p10"); yield return new WaitForSecondsRealtime(Night.WarnMs / 1000f);
        Assert.IsTrue(mist, "暂停时不能提前结算");
        view.GetPropertyBlock(ink); Assert.AreEqual(progress, ink.GetVector("_RingStyle").y);
        Shot("p10_mist_ring");
        int hp = g.S.player.hp;
        g.ResumeFor("p10"); yield return new WaitForSeconds(Night.WarnMs / 1000f + .1f);
        Assert.IsFalse(mist.gameObject.activeInHierarchy); Assert.AreEqual(hp - Night.Damage, g.S.player.hp);
    }

    [UnityTest] public IEnumerator P10_PetTagsAndRings()
    {
        var state = P10Trip(); state.clock = 12 * 60 + 30; // 建议：这只野宠午睡时观察三个真实状态
        GameSession.UseState(state); yield return Load("Expedition");
        var g = GameSession.I; var ex = (ExpeditionArea)g.Area;
        var pets = Object.FindObjectsByType<WildPet>(FindObjectsSortMode.None);
        var pet = pets.First(w => w.id == "w0"); string name = GameData.Species(pet.species).name;
        g.PauseFor("p10"); g.player.GetComponent<Lingmu.Player.PlayerMover>().enabled = false;
        foreach (var tag in Object.FindObjectsByType<WorldTag>(FindObjectsSortMode.None))
            if (tag.transform.parent != pet.transform) tag.enabled = false;
        // 12-05 review: an open tile with a clear sightline to 2 m ahead (a camp site put the hero inside the tent's box).
        var orbit = Camera.main.GetComponent<Lingmu.Player.OrbitCamera>(); orbit.yaw = 0;
        bool open = false;
        for (int ty = 2; ty < ex.Island.rows - 2 && !open; ty++)
            for (int tx = 2; tx < ex.Island.cols - 2 && !open; tx++)
            {
                var at = HomeIslandLayout.TileToWorld(tx, ty);
                if (!ex.CanStand(at) || !ex.CanStand(at + Vector3.forward * 2) || !ex.CanStand(at + Vector3.forward * 5)) continue;
                pet.transform.position = at + Vector3.forward * 30;   // nothing else to pick up or open here, so the pet is the prompt
                if (ex.CurrentSpot(at) != null) continue;
                Stand(at); orbit.Snap(); pet.transform.position = at + NearPet; Physics.SyncTransforms();
                yield return Frames(2);   // the orbit's LateUpdate refreshes its occluder list after the first frame
                open = !orbit.HidesAnchor(pet.transform.Find("tag").position);
            }
        Assert.IsTrue(open, "找不到视线通畅的空地");
        foreach (var other in pets) if (other != pet) other.transform.position = g.player.position - Vector3.forward * 12;
        orbit.Snap();
        var layer = Object.FindAnyObjectByType<GameUI>().transform.Find("safe area/hud/world labels");
        string Caption() => layer.GetComponentsInChildren<CanvasGroup>()
            .Where(c => c.alpha > .1f).Select(c => c.GetComponentInChildren<TMPro.TMP_Text>().GetParsedText())
            .FirstOrDefault(t => t.StartsWith(name));
        pet.transform.position = g.player.position + Vector3.forward * 5;
        yield return new WaitForSecondsRealtime(.6f);
        Assert.IsNull(Caption()); Shot("p10_tag_far");
        var ring = pet.transform.Find("notice ring").GetComponent<MeshRenderer>();
        Assert.IsTrue(ring.enabled);
        Assert.That(ring.transform.lossyScale.x * ring.GetComponent<MeshFilter>().sharedMesh.bounds.extents.x,
            Is.EqualTo(Stealth.Radius / GameSession.PxPerMeter).Within(.001));
        var ink = new MaterialPropertyBlock(); ring.GetPropertyBlock(ink);
        float outerOpacity = ink.GetVector("_RingStyle").x;
        pet.transform.position = g.player.position + NearPet;
        yield return new WaitForSecondsRealtime(.6f);
        Assert.AreEqual(name + " zzz", Caption());
        pet.Noticed(); yield return Frames(2);
        Assert.AreEqual(name + " !", Caption()); StringAssert.DoesNotContain("Lv.", Caption());
        ring.GetPropertyBlock(ink); Assert.Greater(ink.GetVector("_RingStyle").x, outerOpacity);
        var prompt = g.CurrentSpot(); Assert.AreSame(pet, prompt?.data); StringAssert.Contains("Lv." + pet.level, prompt.label);
        Shot("p10_tag_near");
        pet.mode = "calm"; pet.meter = (float)Stealth.Look; yield return Frames(2);
        Assert.AreEqual(name + " ?", Caption());
        g.S.clock = 21 * 60; g.ApplyLight(); yield return Frames(2);
        Assert.IsTrue(ring.enabled); Shot("p10_alert_rings");
        pet.transform.position = g.player.position + Vector3.forward * 9;
        yield return Frames(2); Assert.IsFalse(ring.enabled);
        pet.transform.position = g.player.position + Vector3.forward * 2;
        g.ResumeFor("p10"); Assert.IsTrue(ex.Encounter(pet, true));
        yield return Frames(2); Assert.IsFalse(ring.enabled);
    }

    // 2 m from the hero, ahead and to the right: straight ahead it stood behind the hero's back in the shot (round-3 review)
    static readonly Vector3 NearPet = new Vector3(1.2f, 0, 1.6f);

    [UnityTest] public IEnumerator P10_LandingWildlife()
    {
        var state = P10Trip(); var generated = IslandGen.Generate(state.expedition.seed);
        GameSession.UseState(state); yield return Load("Expedition");
        var g = GameSession.I; var orbit = Camera.main.GetComponent<Lingmu.Player.OrbitCamera>(); orbit.Snap();
        var actors = Object.FindObjectsByType<WildPet>(FindObjectsSortMode.None);
        CollectionAssert.AreEquivalent(generated.pets.Select(p => p.id).ToArray(), actors.Select(p => p.id).ToArray());
        // This seed's real encounters all start inland. 12-05 review: then nothing stands in for them (no fake pet).
        yield return Frames(3);
        Assert.IsNull(GameObject.Find("Props/shore forager"));
        Assert.IsEmpty(g.S.expedition.changes.pets);
    }

    [UnityTest] public IEnumerator P10_TripMap()
    {
        var state = P10Trip(); Assert.IsNull(state.expedition.chartedCells);
        GameSession.UseState(state); yield return Load("Expedition");
        var g = GameSession.I; var ex = (ExpeditionArea)g.Area; var ui = Object.FindAnyObjectByType<GameUI>();
        var landing = g.player.position;
        var chest = ex.Island.chests.Where(c => !c.bonus).OrderByDescending(c => (HomeIslandLayout.TileToWorld(c.tx, c.ty) - landing).sqrMagnitude).First();
        var treasure = HomeIslandLayout.TileToWorld(chest.tx, chest.ty);
        Assert.IsTrue(ex.IsCharted(landing)); Assert.IsFalse(ex.IsCharted(treasure));
        Assert.AreEqual((ex.Island.cols * ex.Island.rows + 7) / 8, g.S.expedition.chartedCells.Length);
        var start = IslandWalkMap.TileAt(landing);
        for (int y = 0; y < ex.Island.rows; y++) for (int x = 0; x < ex.Island.cols; x++)
        {
            var cell = HomeIslandLayout.TileToWorld(x, y);
            Assert.AreEqual(Vector3.ProjectOnPlane(cell - landing, Vector3.up).sqrMagnitude <= 6 * 6,
                ex.IsCharted(cell), $"登陆时的六米边界 {x},{y}");
        }
        ui.Open("map");
        var mask = (Texture2D)GameObject.Find("map clouds").GetComponent<RawImage>().texture;
        Assert.Greater(mask.GetPixel(start.x, start.y).a, .9f);
        yield return new WaitForSecondsRealtime(.8f);
        Assert.Less(mask.GetPixel(start.x, start.y).a, .01f);
        Assert.Greater(mask.GetPixel(chest.tx, chest.ty).a, .99f);
        Assert.IsFalse(ex.ChartSpots().Any(p => p.kind == "chest" && p.pos == treasure));
        var pin = (RectTransform)GameObject.Find("marks/you").transform;
        Assert.That(pin.anchorMin.x, Is.InRange(.38f, .72f), "登陆点避开左下任务卡");
        Assert.That(pin.anchorMin.y, Is.InRange(.26f, .74f));
        Shot("p10_map_fog_start");
        // Verify camera gestures against the actual chart, cloud mask and the position marker.
        RawImage Chart() => GameObject.Find("island chart").GetComponent<RawImage>();
        var paper = Chart();
        var original = paper.uvRect;
        var startUv = pin.anchorMin;
        var known = g.S.expedition.chartedCells.ToArray();
        var input = new PointerEventData(EventSystem.current) { delta = new Vector2(48, -32) };
        var moved = pin.position;
        ExecuteEvents.Execute(paper.gameObject, input, ExecuteEvents.dragHandler);
        Assert.Less(Vector2.Distance((Vector2)(pin.position - moved), input.delta), 1);
        var shifted = paper.uvRect;
        ExecuteEvents.Execute(paper.gameObject, input, ExecuteEvents.endDragHandler);
        yield return Frames(2);
        Assert.Less(Vector2.Distance(shifted.center, Chart().uvRect.center), .001f);
        paper = Chart();
        var anchor = new Vector2(.64f, .46f);
        var r = paper.rectTransform;
        input.position = RectTransformUtility.WorldToScreenPoint(null, r.TransformPoint(Rect.NormalizedToPoint(r.rect, anchor)));
        input.scrollDelta = Vector2.up;
        ExecuteEvents.Execute(paper.gameObject, input, ExecuteEvents.scrollHandler);
        yield return Frames(3);
        var enlarged = Chart().uvRect;
        Assert.Less(enlarged.width, shifted.width);
        Assert.Less(Vector2.Distance(Rect.NormalizedToPoint(shifted, anchor),
            Rect.NormalizedToPoint(enlarged, anchor)), .002f, "滚轮缩放不挪动光标下的地块");
        Shot("amber_map_pan");
        var rail = (RectTransform)GameObject.Find("zoom rail").transform;
        input.position = RectTransformUtility.WorldToScreenPoint(null, rail.TransformPoint(Vector3.down * 54));
        ExecuteEvents.Execute(rail.gameObject, input, ExecuteEvents.pointerDownHandler);
        Assert.Greater(Chart().uvRect.width, enlarged.width);
        input.position = RectTransformUtility.WorldToScreenPoint(null, rail.TransformPoint(Vector3.up * 98));
        ExecuteEvents.Execute(rail.gameObject, input, ExecuteEvents.dragHandler);
        Assert.Less(Chart().uvRect.width, enlarged.width);
        var preview = Chart().uvRect;
        ExecuteEvents.Execute(rail.gameObject, input, ExecuteEvents.pointerUpHandler);
        yield return Frames(2);
        Assert.Less(Vector2.Distance(preview.center, Chart().uvRect.center), .001f);
        Assert.AreEqual(preview.width, Chart().uvRect.width, .001f);
        Shot("amber_map_rail");
        GameObject.Find("map reset").GetComponent<Button>().onClick.Invoke();
        yield return Frames(2);
        Assert.AreEqual(original.width, Chart().uvRect.width, .001f);
        Assert.Less(Vector2.Distance(startUv, ((RectTransform)GameObject.Find("marks/you").transform).anchorMin), .001f);
        CollectionAssert.AreEqual(known, g.S.expedition.chartedCells);
        Assert.Greater(mask.GetPixel(chest.tx, chest.ty).a, .99f);
        Shot("amber_map_reset"); ui.Close();
        var partner = g.S.Pet(g.S.party[0]); string species = partner.species; int affection = partner.affection;
        partner.species = "shadecat"; partner.affection = 0;
        Assert.IsTrue(ex.ChartSpots().Any(p => p.kind == "chest" && p.pos == treasure));
        Assert.IsTrue(ex.Island.resources.Any(r => r.rare && !ex.IsCharted(HomeIslandLayout.TileToWorld(r.tx, r.ty))));
        Assert.IsFalse(ex.ChartSpots().Any(p => p.kind == "crystal" && !ex.IsCharted(p.pos)));
        partner.affection = 100;
        Assert.AreEqual(ex.Island.resources.Count(r => r.rare), ex.ChartSpots().Count(s => s.kind == "crystal"));
        partner.species = species; partner.affection = affection;
        // Walk the grid's actual dry, free path, sampling it just as the mover does.
        var path = new System.Collections.Generic.Queue<Vector2Int>();
        var parent = new System.Collections.Generic.Dictionary<Vector2Int, Vector2Int> { [start] = start };
        var end = start; path.Enqueue(start);
        while (path.Count > 0)
        {
            end = path.Dequeue();
            if ((HomeIslandLayout.TileToWorld(end.x, end.y) - treasure).sqrMagnitude <= 4) break;
            foreach (var step in new[] { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right })
            {
                var tile = end + step;
                if (!ex.walk.IsFree(tile.x, tile.y) || parent.ContainsKey(tile)) continue;
                parent[tile] = end; path.Enqueue(tile);
            }
        }
        var route = new System.Collections.Generic.Stack<Vector2Int>();
        for (var tile = end; tile != start; tile = parent[tile]) route.Push(tile);
        foreach (var pet in Object.FindObjectsByType<WildPet>(FindObjectsSortMode.None)) pet.cooldown = float.PositiveInfinity;
        foreach (var tile in route) { Stand(HomeIslandLayout.TileToWorld(tile.x, tile.y)); yield return null; }
        yield return Frames(2);
        Assert.IsTrue(ex.IsCharted(treasure)); Assert.IsTrue(ex.IsCharted(landing));
        Assert.IsTrue(ex.ChartSpots().Any(p => p.kind == "chest" && p.pos == treasure));
        ui.Open("map"); yield return new WaitForSecondsRealtime(.8f); Shot("p10_map_fog_walked"); ui.Close();
        var saved = g.S.Clone(); CollectionAssert.AreEqual(g.S.expedition.chartedCells, saved.expedition.chartedCells);
        GameSession.UseState(saved); yield return Load("Expedition");
        Assert.IsTrue(((ExpeditionArea)GameSession.I.Area).IsCharted(treasure), "读档保留走过的格");
        GameSession.I.GoTo("home"); yield return WaitArea("home");
        GameSession.I.GoTo("expedition", "last"); yield return WaitArea("expedition");
        Assert.IsFalse(((ExpeditionArea)GameSession.I.Area).IsCharted(treasure), "同岛再次出航也是新一趟");
    }

    // the look of the world from a few camera angles, without the HUD (docs/18: scene step; owner 11-21 feedback)
    // 12-06 (质感大修, owner: "碰撞也有问题"): where can the hero stand inside a prop? For every prop with height, the
    // footprint of its lower 0.45 m (legs, walls, poles; not eaves or crowns) is sampled every 10 cm and each spot the
    // walk map and the solid bodies let the hero stand on is a leak. Logged, not asserted: a probe for the fixes.
    [UnityTest] public IEnumerator 碰撞探针()
    {
        var st = SaveRules.NewGameState(starter: "fox"); st.clock = 10 * 60;
        GameSession.UseState(st);
        foreach (var scene in new[] { "HomeIsland", "Town" })
        {
            yield return Load(scene); yield return Frames(4);
            var map = GameSession.I.player.GetComponent<Lingmu.Player.PlayerMover>().map;
            var roots = new System.Collections.Generic.List<Transform>();
            foreach (var name in new[] { "Props", "Houses", "Town", "Buildings" })
            { var r = GameObject.Find(name); if (r) foreach (Transform t in r.transform) roots.Add(t); }
            var lines = new System.Collections.Generic.List<(float, string)>();
            foreach (var t in roots)
            {
                if (t.name.Contains("tree") || t.name.Contains("pine") || t.name.Contains("bush")) continue;   // crowns overhang by design
                float minY = float.MaxValue;
                var filters = t.GetComponentsInChildren<MeshFilter>().Where(f => f.sharedMesh && f.name != "contact shadow" &&
                    !f.GetComponentInParent<FxEmitter>()).ToArray();
                foreach (var f in filters) minY = Mathf.Min(minY, f.GetComponent<Renderer>() ? f.GetComponent<Renderer>().bounds.min.y : minY);
                if (filters.Length == 0 || minY == float.MaxValue) continue;
                float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue, top = minY;
                foreach (var f in filters)
                {
                    var m = f.transform.localToWorldMatrix;
                    Vector3[] vs;
                    if (f.sharedMesh.isReadable) vs = f.sharedMesh.vertices;
                    else
                    {
                        // Tripo imports keep no CPU copy: the renderer's world box stands in (eaves count as footprint)
                        var wb = f.GetComponent<Renderer>().bounds; m = Matrix4x4.identity;
                        vs = new[] { new Vector3(wb.min.x, minY, wb.min.z), new Vector3(wb.max.x, minY, wb.max.z), new Vector3(wb.min.x, wb.max.y, wb.min.z) };
                    }
                    foreach (var v in vs)
                    {
                        var w = m.MultiplyPoint3x4(v); top = Mathf.Max(top, w.y);
                        if (w.y > minY + .45f) continue;
                        x0 = Mathf.Min(x0, w.x); x1 = Mathf.Max(x1, w.x); z0 = Mathf.Min(z0, w.z); z1 = Mathf.Max(z1, w.z);
                    }
                }
                if (x0 > x1 || top - minY < .3f) continue;
                float cx = (x0 + x1) * .5f, cz = (z0 + z1) * .5f, hx = (x1 - x0) * .45f, hz = (z1 - z0) * .45f;
                int inside = 0, leak = 0;
                for (float x = -hx; x <= hx; x += .1f) for (float z = -hz; z <= hz; z += .1f)
                {
                    var q = new Vector3(cx + x, 0, cz + z); inside++;
                    if (map.FootFits(q) && (SolidBody.PushOut(q, .25f, map.FootFits) - q).sqrMagnitude < 1e-6f) leak++;
                }
                if (leak > 0) lines.Add((leak * .01f, $"{t.name}: footprint {x1 - x0:0.00}x{z1 - z0:0.00} m at ({cx:0.0},{cz:0.0}), hero fits on {leak * .01f:0.00} m² ({100f * leak / inside:0}%)"));
            }
            foreach (var l in lines.OrderByDescending(l => l.Item1)) Debug.Log($"[collide] {scene} {l.Item2}");
            Debug.Log($"[collide] {scene}: {lines.Count} of {roots.Count} props leak");
        }
    }

    // 12-06 (GPT review "even idle looks airborne": the boots hung above their own shadow): the lowest point of the posed
    // body of the hero and of the companion is on the ground the shadow lies on
    [UnityTest] public IEnumerator 主角和伙伴站着时脚底贴地()
    {
        var st = SaveRules.NewGameState(starter: "fox"); st.clock = 10 * 60;
        GameSession.UseState(st);
        yield return Load("HomeIsland");
        var L = ((HomeArea)GameSession.I.Area).Layout;
        Stand(HomeIslandLayout.TileToWorld(L.CottageRect.x + L.CottageRect.w / 2f + 2.5f, L.CottageRect.y + L.CottageRect.h + 4f));
        // batch mode draws no frame, so culled animators would leave the bind pose: let them play the idle
        var animators = Object.FindObjectsByType<Animator>(FindObjectsSortMode.None);
        foreach (var a in animators) a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        yield return new WaitForSeconds(1.5f);
        var island = Object.FindAnyObjectByType<IslandTerrain>();
        float Gap(Transform root, out string what)
        {
            var smr = root.GetComponentsInChildren<SkinnedMeshRenderer>().Where(r => r.enabled && r.name != "far").OrderByDescending(r => r.sharedMesh ? r.sharedMesh.vertexCount : 0).First();
            var baked = new Mesh(); smr.BakeMesh(baked, true);   // scaled already: place it without the scale again
            var m = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one); var ws = baked.vertices.Select(v => m.MultiplyPoint3x4(v)).ToArray();
            Object.Destroy(baked);
            float low = ws.Min(v => v.y);
            var foot = ws.Where(v => v.y < low + .03f).Aggregate(Vector3.zero, (a, v) => a + v) / ws.Count(v => v.y < low + .03f);
            float ground = island.FootHeightAt(foot.x, -foot.z);
            what = $"{root.name}: sole {low:F3} ground {ground:F3} root {root.position.y:F3} scale {smr.transform.lossyScale.x:F3} model {smr.transform.position.y:F3}";
            Debug.Log("[Lingmu] feet " + what);
            return low - ground;
        }
        var hero = GameSession.I.player;
        float hg = Gap(hero, out var h);
        var pet = Object.FindObjectsByType<CompanionActor>(FindObjectsSortMode.None).FirstOrDefault();
        string pp = "none"; float pg = pet ? Gap(pet.transform, out pp) : 0;
        Assert.That(hg, Is.InRange(-.04f, .035f), "主角鞋底贴地 " + h);
        Assert.That(pg, Is.InRange(-.04f, .035f), "伙伴脚掌贴地 " + pp);
    }

    [UnityTest] public IEnumerator 画面()
    {
        var st = SaveRules.NewGameState(starter: "fox"); st.clock = 10 * 60;
        GameSession.UseState(st);
        yield return Load("HomeIsland");
        var cam = Object.FindAnyObjectByType<Lingmu.Player.OrbitCamera>();
        var ui = Object.FindAnyObjectByType<GameUI>(); if (ui) ui.canvas.enabled = false;
        float[] yaws = { 0, 2.4f, 4.2f };
        for (int i = 0; i < yaws.Length; i++) { cam.yaw = yaws[i]; cam.Snap(); yield return new WaitForSeconds(0.4f); Shot("look_home_" + i); }
        cam.pitch = 0.2f; cam.yaw = 1.2f; cam.Snap(); yield return new WaitForSeconds(0.4f); Shot("look_home_low");
        // the round-2 hero up close (docs/21): both sides, then walking
        var L = ((HomeArea)GameSession.I.Area).Layout;
        Stand(HomeIslandLayout.TileToWorld(L.CottageRect.x + L.CottageRect.w / 2f - 0.5f, L.CottageRect.y + L.CottageRect.h + 3f));
        cam.distance = 3.0f; cam.pitch = 0.16f;
        for (int k = 0; k < 4; k++) { cam.yaw = k * Mathf.PI / 2; cam.Snap(); yield return new WaitForSeconds(0.5f); Shot("hero_" + k); }
        cam.yaw = 0.8f; cam.Snap();
        Lingmu.Player.PlayerMover.Stick = new Vector2(0.6f, -0.8f); yield return new WaitForSeconds(0.7f); Shot("hero_walk");
        Lingmu.Player.PlayerMover.Stick = Vector2.zero; yield return new WaitForSeconds(0.4f);
        // action clips: the hero's body follows what the player does (chop strike, bending to pick up, net throw)
        var mv = GameSession.I.player.GetComponent<Lingmu.Player.PlayerMover>();
        // on open ground by the field, facing east: the right hand towards a camera in the south-east
        Stand(HomeIslandLayout.TileToWorld(L.FarmRect.x + L.FarmRect.w / 2f, L.FarmRect.y + L.FarmRect.h + 1.5f));
        mv.FaceTowards(GameSession.I.player.position + Vector3.right * 3); yield return new WaitForSeconds(0.6f);
        cam.distance = 2.7f; cam.yaw = 0.45f; cam.pitch = 0.1f; cam.Snap(); yield return null;
        Assert.IsTrue(GameSession.I.HeroAction("pick_strike", 0.4f, 2.1f, tool: "tool_pickaxe"), "主角动作：敲石头");
        Assert.IsTrue(mv.Acting, "做动作时站定");
        Assert.AreEqual("tool_pickaxe", mv.HeldTool, "敲石头时手里拿着镐子");
        yield return new WaitForSeconds(0.5f); Shot("hero_chop_a"); yield return new WaitForSeconds(0.7f); Shot("hero_chop_b");
        GameSession.I.HeroAction("axe_chop", 0.35f, 1.75f, tool: "tool_axe"); yield return new WaitForSeconds(0.65f); Shot("hero_axe");
        GameSession.I.HeroAction("hoe_dig", 1.35f, 1.55f, tool: "tool_hoe"); yield return new WaitForSeconds(0.6f); Shot("hero_hoe");
        GameSession.I.HeroAction("water", 0f, 1.6f, tool: "tool_can"); yield return new WaitForSeconds(0.9f); Shot("hero_can");
        GameSession.I.HeroAction("pick_up", 0.2f, 1.8f); yield return new WaitForSeconds(0.85f); Shot("hero_pick");
        Assert.IsNull(mv.HeldTool, "捡东西不拿工具");
        GameSession.I.HeroAction("net_throw", 0f, 1.5f, "cheer", 0.3f, 1.8f, "tool_net"); yield return new WaitForSeconds(0.7f); Shot("hero_net");
        yield return new WaitForSeconds(1.6f); Shot("hero_cheer");
        yield return new WaitForSeconds(1.8f); Assert.IsFalse(mv.Acting, "动作做完回到待机");
        Assert.IsNull(mv.HeldTool, "做完收起工具");
        // the tree answers the axe: shakes and sheds leaves, and a used-up one topples and goes (World/Impact)
        var tr = ModelLibrary.Place("tree", null, GameSession.I.player.position + new Vector3(1.05f, 0, 0.25f), 2.6f, true, 0);
        GameSession.I.HeroAction("axe_chop", 0.35f, 1.75f, tool: "tool_axe"); yield return new WaitForSeconds(1.1f);
        Lingmu.World.Impact.Hit(tr, tr.transform.position + Vector3.up * 0.5f, "wood", true, GameSession.I.player.position);
        yield return new WaitForSeconds(0.12f); Shot("impact_wood");
        yield return new WaitForSeconds(0.6f); Shot("impact_fall");
        yield return new WaitForSeconds(1.6f); Assert.IsTrue(tr == null, "砍完的树倒下后消失");
        // 11-29 WP-2B: a tree round the home island takes three chops, gives 4 wood and leaves a stump
        {
            var hs = GameSession.I;
            var backTo = hs.player.position;   // the pet line-up below frames its camera from the hero: come back after
            Inventory.AddItem(hs.S.inventory, "item_axe", 1, 99);
            Spot treeSpot = null;
            foreach (Transform t in GameObject.Find("Props").transform)
            {
                if (!t.name.StartsWith("C38-C40_tree_round")) continue;
                foreach (var off in new[] { new Vector3(0, 0, -.95f), new Vector3(.95f, 0, 0), new Vector3(-.95f, 0, 0), new Vector3(0, 0, .95f) })
                {
                    Stand(t.position + off);
                    var sp = hs.CurrentSpot();
                    if (sp?.kind == "wild" && sp.key.StartsWith("tree:")) { treeSpot = sp; break; }
                }
                if (treeSpot != null) break;
            }
            Assert.IsNotNull(treeSpot, "家园的树能砍");
            StringAssert.Contains("砍 3 下", treeSpot.label, "树上写着要砍几下");
            int wood0 = Inventory.CountOf(hs.S.inventory, "item_wood");
            for (int i = 0; i < 3; i++) { hs.Act(treeSpot); yield return new WaitForSeconds(.7f); }
            Assert.AreEqual(wood0 + 4, Inventory.CountOf(hs.S.inventory, "item_wood"), "砍 3 下得到 4 块木材");
            Assert.IsFalse(HomeWild.Standing(hs.S, treeSpot.key), "树倒了，三天后才长回来");
            Assert.IsNull(hs.Area.ViewOf(treeSpot), "倒下的树不再能砍");
            yield return new WaitForSeconds(.5f); Shot("home_felled");
            Assert.IsTrue(GameObject.Find("stump"), "留下树桩");
            // 12-04: three nights later it stands again even if the hero never left the island (it used to stay a stump
            // while the rules offered an invisible tree to chop)
            yield return new WaitForSeconds(1.5f);   // the fall and fade finish (~1.7 s after the chop)
            hs.S.day += HomeWild.RegrowDays; hs.Area.OnDayEnded(); yield return null;
            Assert.IsNotNull(hs.Area.ViewOf(treeSpot), "三天后树长回来，又能砍");
            Assert.IsTrue(hs.Area.ViewOf(treeSpot).activeInHierarchy, "长回来的树看得见");
            // 12-04 (docs/28 #1): holding the action button keeps chopping - the first swing on touch-down, then one every
            // 0.66 s while the swing before is still playing; letting go must not add one more (it was never tested)
            Assert.AreEqual(treeSpot.key, hs.CurrentSpot()?.key, "还站在这棵树旁");
            int woodHold = Inventory.CountOf(hs.S.inventory, "item_wood");
            var holdGo = Object.FindAnyObjectByType<HoldButton>().gameObject;
            ExecuteEvents.Execute(holdGo, new PointerEventData(EventSystem.current), ExecuteEvents.pointerDownHandler);
            yield return new WaitForSeconds(1.55f);
            ExecuteEvents.Execute(holdGo, new PointerEventData(EventSystem.current), ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(holdGo, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
            yield return new WaitForSeconds(.9f);
            Assert.IsFalse(HomeWild.Standing(hs.S, treeSpot.key), "按住 1.5 秒：连砍 3 下，树倒了");
            Assert.AreEqual(woodHold + 4, Inventory.CountOf(hs.S.inventory, "item_wood"), "松手不会多砍一下");
            Stand(backTo); yield return null;
        }
        cam.distance = 3.0f; cam.pitch = 0.16f;
        // the round-2 fox next to the hero
        var fox = ModelLibrary.Place("pet_fox", null, GameSession.I.player.position + new Vector3(0.9f, 0, 0), 0.65f, true, 0);
        Assert.IsNotNull(fox.GetComponent<SpringBones>(), "狐狸的耳朵、尾巴会随动作晃");
        cam.yaw = Mathf.PI; cam.distance = 2.6f; cam.Snap(); yield return new WaitForSeconds(0.5f); Shot("pet_fox_0");
        cam.yaw = Mathf.PI * 1.5f; cam.Snap(); yield return new WaitForSeconds(0.5f); Shot("pet_fox_1");
        Object.Destroy(fox);
        // all six round-2 pets in a row (Tripo website, 11-22), idling with springy ears and tails
        var lineup = new System.Collections.Generic.List<GameObject>();
        string[] six = { "pet_fox", "pet_pup", "pet_acorn", "pet_shark", "pet_starbear", "pet_shadecat" };
        var basePos = GameSession.I.player.position + new Vector3(-4.0f, 0, 1.2f);
        for (int k = 0; k < six.Length; k++)
        {
            var pg = ModelLibrary.Place(six[k], null, basePos + new Vector3(k * 0.9f, 0, 0), six[k] == "pet_shark" || six[k] == "pet_starbear" ? 0.75f : 0.65f, true, 180);
            Assert.IsFalse(pg.name.StartsWith("missing"), "宠物模型 " + six[k]);
            lineup.Add(pg);
        }
        cam.yaw = 0; cam.distance = 4.6f; cam.pitch = 0.12f; GameSession.I.player.position += new Vector3(0, 0, -6); cam.Snap();
        cam.transform.position = basePos + new Vector3(2.25f, 1.1f, -3.6f); cam.transform.LookAt(basePos + new Vector3(2.25f, 0.4f, 0));
        cam.enabled = false; yield return new WaitForSeconds(0.6f); Shot("pets_lineup");
        // close-ups in the real scene light and grading, to judge the shading (11-28 owner: "油亮", fur "很硬是一块")
        cam.transform.position = basePos + new Vector3(0.45f, 0.62f, -1.35f); cam.transform.LookAt(basePos + new Vector3(0.45f, 0.3f, 0));
        yield return new WaitForSeconds(0.3f); Shot("pets_close");
        cam.transform.position = basePos + new Vector3(3.6f, 0.75f, -1.5f); cam.transform.LookAt(basePos + new Vector3(3.6f, 0.36f, 0));
        yield return new WaitForSeconds(0.3f); Shot("pets_close_b");
        // 12-13 (QW, owner feedback: "进化后还是原本的宠物"): the six evolved skins in the same spots and light, grown per design.
        foreach (var pg in lineup) pg.SetActive(false);
        var grown = new System.Collections.Generic.List<GameObject>();
        float[] growth = { 1.22f, 1.25f, 1.20f, 1.30f, 1.28f, 1.25f };
        for (int k = 0; k < six.Length; k++)
        {
            var eg = ModelLibrary.Place(six[k] + "_evolved", null, basePos + new Vector3(k * 0.9f, 0, 0),
                (six[k] == "pet_shark" || six[k] == "pet_starbear" ? 0.75f : 0.65f) * growth[k], true, 180);
            Assert.IsFalse(eg.name.StartsWith("missing"), "进化模型 " + six[k]);
            grown.Add(eg);
        }
        cam.transform.position = basePos + new Vector3(2.25f, 1.1f, -3.6f); cam.transform.LookAt(basePos + new Vector3(2.25f, 0.4f, 0));
        yield return new WaitForSeconds(0.6f); Shot("evo_lineup");
        cam.transform.position = basePos + new Vector3(0.45f, 0.7f, -1.5f); cam.transform.LookAt(basePos + new Vector3(0.45f, 0.36f, 0));
        yield return new WaitForSeconds(0.3f); Shot("evo_close");
        cam.transform.position = basePos + new Vector3(3.6f, 0.85f, -1.65f); cam.transform.LookAt(basePos + new Vector3(3.6f, 0.42f, 0));
        yield return new WaitForSeconds(0.3f); Shot("evo_close_b");
        foreach (var eg in grown) Object.Destroy(eg);
        foreach (var pg in lineup) pg.SetActive(true);
        yield return null;
        // the fox's own clips as the game's Animator plays them (11-28: in the editor its legs and neck looked frozen, so
        // the clips are judged here, in play mode): from its left side, sleep / eat / walk
        var foxAnim = lineup[0].GetComponentInChildren<Animator>();
        cam.transform.position = basePos + new Vector3(-1.25f, 0.42f, 0.05f); cam.transform.LookAt(basePos + new Vector3(0, 0.28f, 0));
        Assert.IsTrue(PetClips.Play(foxAnim, "sleep", 0f), "狐狸有睡觉动作"); yield return new WaitForSeconds(1.2f); Shot("pet_anim_sleep");
        Assert.IsTrue(PetClips.Play(foxAnim, "eat", 0f), "狐狸有吃东西动作"); yield return new WaitForSeconds(0.55f); Shot("pet_anim_eat");
        foxAnim.CrossFadeInFixedTime("Move", 0f); foxAnim.SetFloat("Speed", 1f);
        yield return new WaitForSeconds(0.4f); Shot("pet_anim_walk_a"); yield return new WaitForSeconds(0.43f); Shot("pet_anim_walk_b");
        // blinking (tools/eyes/make_blink.py): every pet has its closed-eye texture; held shut for the picture
        foreach (var pg in lineup) { var bl = pg.GetComponent<Blink>(); Assert.IsNotNull(bl, "会眨眼 " + pg.name); bl.Hold = true; }
        yield return null; Shot("pets_blink");
        // 12-05: the closed lids from the front (pup + acorn, star bear), open first for comparison: no disc, rim or lash
        // left round the lid (make_blink.py membrane fill + rim pass)
        foreach (var pg in lineup) pg.GetComponent<Blink>().Hold = false;
        Vector3[] faces = { basePos + new Vector3(1.35f, 0.34f, 0), basePos + new Vector3(3.6f, 0.4f, 0) };
        for (int f = 0; f < faces.Length; f++)
        {
            cam.transform.position = faces[f] + new Vector3(0, 0.12f, -1.05f); cam.transform.LookAt(faces[f]);
            yield return new WaitForSeconds(0.25f); Shot("pets_eyes_open_" + f);
            foreach (var pg in lineup) pg.GetComponent<Blink>().Hold = true;
            yield return null; Shot("pets_eyes_closed_" + f);
            cam.transform.position = faces[f] + new Vector3(0.75f, 0.2f, -0.8f); cam.transform.LookAt(faces[f]);
            yield return null; Shot("pets_eyes_closed_side_" + f);
            foreach (var pg in lineup) pg.GetComponent<Blink>().Hold = false;
        }
        cam.enabled = true;
        GameSession.I.player.position += new Vector3(0, 0, 6);
        foreach (var pg in lineup) Object.Destroy(pg);
        cam.distance = 6.875f;
        var ex = SaveRules.NewGameState(starter: "fox"); ex.day = 3; Travel.Depart(ex, "new"); ex.clock = 10 * 60;
        GameSession.ForgetState(); GameSession.UseState(ex);          // like pressing 继续 on the title page: no session yet
        yield return Load("Expedition");
        Assert.IsNotNull(((ExpeditionArea)GameSession.I.Area).Island, "从标题页直接进远征岛：岛上东西都要生成");
        Assert.IsTrue(Object.FindObjectsByType<WildPet>(FindObjectsSortMode.None).Length > 0, "远征岛上有野生宠物");
        cam = Object.FindAnyObjectByType<Lingmu.Player.OrbitCamera>();
        ui = Object.FindAnyObjectByType<GameUI>(); if (ui) ui.canvas.enabled = false;
        foreach (var w in Object.FindObjectsByType<WildPet>(FindObjectsSortMode.None)) w.cooldown = Time.time + 999;
        cam.yaw = 3.1f; cam.Snap(); yield return new WaitForSeconds(0.5f); Shot("look_exp_0");
        // running away from the camera shows the hero's back (owner 11-23 saw him running backwards: the re-exported model faces -Z)
        Lingmu.Player.PlayerMover.Stick = new Vector2(0, 1); yield return new WaitForSeconds(0.8f); Shot("hero_run_away"); Lingmu.Player.PlayerMover.Stick = Vector2.zero;
        cam.yaw = 0.6f; cam.pitch = 0.26f; cam.Snap(); yield return new WaitForSeconds(0.4f); Shot("look_exp_1");
        GameSession.I.S.clock = 18 * 60 + 40; GameSession.I.ApplyLight(); yield return new WaitForSeconds(0.4f); Shot("look_exp_dusk");
    }

    [UnityTest] public IEnumerator 标题页()
    {
        yield return Load("Title");
        var t = Object.FindAnyObjectByType<TitleUI>();
        Assert.IsNotNull(t, "标题页");
        yield return new WaitForSeconds(0.3f); Shot("title_advice", t.canvas);
        yield return new WaitForSeconds(2.6f);                         // the healthy-gaming notice moves on by itself
        yield return new WaitForSeconds(3f); Shot("title", t.canvas);   // the push-in has mostly settled
        Click("开始游戏");
        yield return null;
        Object.FindObjectsByType<Button>(FindObjectsSortMode.None).First(x => x.name == "card fox").onClick.Invoke();
        yield return null;
        Shot("choose", t.canvas);
        Click("就选它");
        yield return WaitArea("home");
        Assert.AreEqual("fox", GameSession.I.S.flags.starter, "选了焰尾狐开局");
        Assert.AreEqual(1, GameSession.I.S.pets.Count);
        Assert.IsTrue(GameSession.I.S.flags.opening, "新档先看飞艇开场");
        yield return UntilP12(() => OpeningFlight.I && OpeningFlight.I.Act == "flight", 8);
        yield return LeaveOpening();
    }

    // ---------------------------------------------------------------- 12-23 (Claude): the opening flight (Game/OpeningFlight)
    static IEnumerator Opening(string starter)
    {
        var s = SaveRules.NewGameState(3, starter: starter); s.flags.opening = true;
        GameSession.UseState(s); yield return Load("HomeIsland");
        yield return UntilP12(() => OpeningFlight.I && OpeningFlight.I.Act == "flight", 8);
        Assert.IsTrue(GameSession.I.Clock.Paused, "开场时岛上的时间不走");
    }
    static IEnumerator LeaveOpening()
    {
        Click("跳过"); yield return UntilP12(() => !OpeningFlight.I || OpeningFlight.I.Act == "battle", 12);
        if (OpeningFlight.I) { yield return UntilP12(() => Object.FindAnyObjectByType<GaleView>() is { } v && v.Phase == "aim", 12); Click("跳过"); }
        yield return UntilP12(() => !OpeningFlight.I, 12);
    }
    // everything that the opening borrowed is back in its place
    static void HomeAgain(Vector3 stood)
    {
        var g = GameSession.I; var ui = Object.FindAnyObjectByType<GameUI>(); var eye = Camera.main;
        Assert.IsFalse(g.S.flags.opening); Assert.IsFalse(GameSession.Store.Load().state.flags.opening, "存档里也记下已经看过");
        Assert.IsFalse(g.Clock.Paused, "时间开始走"); Assert.IsNull(g.Battle);
        Assert.IsTrue(eye.GetComponent<Lingmu.Player.OrbitCamera>().enabled); Assert.IsNull(GameObject.Find("opening flight")); Assert.IsNull(GameObject.Find("gale arena"));
        Assert.Less((g.player.position - stood).magnitude, .6f, "主角还站在家门前");
        var mover = g.player.GetComponent<Lingmu.Player.PlayerMover>(); Assert.IsTrue(mover.enabled && mover.model.IsChildOf(g.player), "模型回到主角身上");
        Assert.IsTrue(g.GetComponent<LeadPetFollower>().enabled && g.GetComponent<LeadPetFollower>().Actor.enabled);
        Assert.IsTrue(ui.canvas.enabled && !GameObject.Find("ending captions"));
    }

    // fires, circles and closes the card as a player would; `see` is called at the moments worth a picture
    internal static IEnumerator RideOn(System.Action<string> see = null)
    {
        GaleView View() => Object.FindAnyObjectByType<GaleView>();
        yield return UntilP12(() => View() is { } v && v.Phase == "aim", 14);
        for (int i = 0; i < 20; i++) yield return null;
        see?.Invoke("guide"); int shots = 0; bool hugged = false;
        for (float t = 0; t < 90 && GameSession.I.Battle != null; t += Time.deltaTime)
        {
            var v = View(); if (!v) break;
            if (v.Phase == "aim" && shots < 12)
            {
                if (shots == 1) see?.Invoke("again");
                v.Fire(v.State.Foe.body.p - v.State.me.p, .95f); shots++;
                if (shots == 1) { for (int i = 0; i < 24; i++) yield return null; see?.Invoke("shot"); }
            }
            else if (v.Phase == "circle" && !hugged)
            {
                hugged = true;
                for (int i = 0; i < 24; i++) yield return null;
                see?.Invoke("circle"); if (View() is { } now && now.Phase == "circle") Assert.IsTrue(now.TryCircle(now.CircleAroundFoe()));
            }
            yield return null;
        }
        yield return UntilP12(() => GameObject.Find("button 继续"), 10); for (int i = 0; i < 24; i++) yield return null;
        see?.Invoke("card"); Debug.Log($"[Opening] {shots} shots"); Assert.LessOrEqual(shots, 8);
        Click("继续");
    }

    [UnityTest] public IEnumerator 开场_第一次乘风_雾狼安心后回家([Values("fox", "acorn", "shark")] string starter)
    {
        var step = Time.captureDeltaTime;
        try
        {
            Time.captureDeltaTime = 1f / 20;
            yield return Opening(starter); var g = GameSession.I; var stood = g.player.position; int clock = g.S.clock; var ship = Object.FindAnyObjectByType<AirshipMooring>(); var berth = ship.Home;
            Assert.Greater((ship.transform.position - berth).magnitude, 5, "开场时飞艇在天上"); Assert.IsNull(g.S.flags.firstWinDay);
            yield return UntilP12(() => OpeningFlight.I.Act == "battle", 60);
            yield return RideOn();
            yield return UntilP12(() => !OpeningFlight.I, 60);
            HomeAgain(stood); Assert.AreEqual(clock, g.S.clock, 2); Assert.Less((ship.transform.position - berth).magnitude, .3f, "飞艇停回岛边");
            var pet = g.S.Pet(g.S.party[0]); Assert.AreEqual(5, pet.level, "第一次乘风后升一级"); Assert.AreEqual(3, pet.skills.Count);
            Assert.IsNull(g.S.flags.firstWinDay, "今日首胜还留着"); Assert.AreEqual(1, g.S.pets.Count); int full = PetMath.CalcStats(pet).hp; Assert.AreEqual(full, pet.hp ?? full, "满血回家（空值就是满血）");
        }
        finally { Time.captureDeltaTime = step; }
    }

    [UnityTest] public IEnumerator 开场_随时跳过_什么都不丢()
    {
        yield return Opening("fox"); var stood = GameSession.I.player.position;
        yield return LeaveOpening(); HomeAgain(stood);
        Assert.AreEqual(4, GameSession.I.S.Pet(GameSession.I.S.party[0]).level);
        // an old save starts at home as before
        GameSession.ForgetState(); GameSession.UseState(SaveRules.NewGameState(3, starter: "fox")); yield return Load("HomeIsland"); yield return Frames(4);
        Assert.IsFalse(OpeningFlight.I); Assert.IsFalse(GameSession.I.Clock.Paused);
    }

    // every crop at every stage, ripe ones in front, for a close look at the farm (picture: ui_farm_showcase.png)
    [UnityTest] public IEnumerator 农田展示()
    {
        var st = SaveRules.NewGameState(starter: "fox");
        var f = HomeIslandLayout.Generate().FarmRect;
        var crops = GameData.CropIds;
        for (int row = 0; row < f.h; row++)
            for (int col = 0; col < f.w; col++)
            {
                var p = new FarmPlot { tilled = true, watered = (col + row) % 2 == 0 };
                if (col < crops.Count) { var c = crops[col]; int days = GameData.Crops[c].days; p.crop = c; p.days = row == 0 ? 0 : row == 1 ? days / 2 : row == 2 ? days - 1 : days; }
                Farm.Of(st).plots[Farm.PlotKey(f.x + col, f.y + row)] = p;
            }
        GameSession.UseState(st);
        yield return Load("HomeIsland");
        Stand(HomeIslandLayout.TileToWorld(f.x + 2.5f, f.y + f.h + 1.2f));
        yield return new WaitForSeconds(0.6f);
        Shot("farm_showcase");
        var shown = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Where(r => r.name == "crop" && r.gameObject.activeInHierarchy && r.GetComponent<MeshFilter>().sharedMesh.name.EndsWith("_3")).Select(r => r.transform.parent.name).OrderBy(n => n).ToList();
        Assert.AreEqual(5, shown.Count, "五种成熟作物都显示出来：" + string.Join(" ", shown) + " day " + GameSession.I.S.day);
    }

    [UnityTest] public IEnumerator 家园岛_种地与睡觉()
    {
        GameSession.UseState(SaveRules.NewGameState(starter: "fox"));
        yield return Load("HomeIsland");
        var s = GameSession.I; var home = (HomeArea)s.Area; var ui = Object.FindAnyObjectByType<GameUI>();
        yield return Frames(2);
        Assert.IsTrue(Object.FindObjectsByType<RectTransform>(FindObjectsSortMode.None).Any(r => r.name == "goal" && r.gameObject.activeInHierarchy), "新档：目标纸条在");
        Assert.IsTrue(Object.FindObjectsByType<RectTransform>(FindObjectsSortMode.None).Any(r => (r.name == "goal mark" || r.name == "goal arrow") && r.gameObject.activeInHierarchy), "新档：指路标记指向码头");
        Shot("hud");
        var f = home.Layout.FarmRect;
        string key = Farm.PlotKey(f.x + 1, f.y + 1);
        Stand(HomeIslandLayout.TileToWorld(f.x + 1, f.y + 1));
        yield return null;
        Assert.AreEqual("开垦", s.CurrentSpot()?.verb, "站在农田上：动作是开垦");
        s.Act(s.CurrentSpot()); s.Act(s.CurrentSpot()); s.Act(s.CurrentSpot());
        var plot = Farm.PlotOf(s.S, key);
        Assert.IsTrue(plot.tilled && plot.crop == "carrot" && plot.watered, "开垦、播种、浇水");
        yield return new WaitForSeconds(0.4f);
        Shot("farm");
        ui.Open("goals"); yield return null; Shot("goals"); ui.Close();
        ui.Open("bag");
        int clock = s.S.clock;
        yield return new WaitForSeconds(1.2f);
        Assert.AreEqual(clock, s.S.clock, "打开背包时时间暂停");
        Shot("bag");
        ui.Close();
        // storage: tap a stack in the chest and it comes back to the bag; shipping box; seed stand
        s.S.storage = new System.Collections.Generic.List<ItemStack> { new ItemStack("item_wood", 12), new ItemStack("item_stone", 6), new ItemStack("item_crystal", 2) };
        int wood = Inventory.CountOf(s.S.inventory, "item_wood");
        ui.Open("storage"); yield return null; Shot("storage");
        Object.FindObjectsByType<Button>(FindObjectsSortMode.None).First(x => x.name == "slot item_wood" && x.GetComponentInParent<ScrollRect>().name == "grid chest").onClick.Invoke();
        yield return null;
        Assert.AreEqual(wood + 12, Inventory.CountOf(s.S.inventory, "item_wood"), "仓库：点一格，整堆木材回到背包");
        ui.Close();
        s.Ship("item_berry", 2);
        ui.Open("ship"); yield return null; Shot("ship"); ui.Close();
        ui.Open("seeds"); yield return null; Shot("seeds"); ui.Close();
        ui.Open("craft"); yield return null; Shot("craft"); ui.Close();
        // partner panel: the three tabs, learning from a skill book, the dex
        s.S.inventory.Add(new ItemStack("item_book_puff", 1));
        ui.OpenParty("care"); yield return new WaitForSeconds(0.3f); Shot("party");
        CheckPartyArtwork(ui);
        ui.OpenParty("skills"); yield return null; Shot("party_skills");
        var lead = s.S.Pet(s.S.party[0]); int known = lead.skills.Count;
        s.LearnSkill(lead.uid, "item_book_puff", known);
        Assert.IsTrue(lead.skills.Contains("puff") && lead.skills.Count == known + 1 && Inventory.CountOf(s.S.inventory, "item_book_puff") == 0, "伙伴面板：用技能书学会毛茸茸");
        ui.OpenParty("growth"); yield return null; Shot("party_growth");
        ui.Open("dex"); yield return null; Shot("dex"); ui.Close();
        ui.Celebrate(Resources.Load<Sprite>("Icons/Pets/pet_fox_evo"), "进化成功！", "灯焰狐学会了新技能，属性也变强了"); yield return new WaitForSecondsRealtime(0.4f);
        Shot("celebrate"); Click("继续"); yield return null;
        ui.Ask("去新的浮岛？", "上次的岛上还有失物包（3 件）。\n去新的岛，失物包就找不回来了。", "还是去新的", () => { }); yield return null;
        Shot("confirm"); ui.Close();
        Stand(HomeIslandLayout.TileToWorld(home.Layout.DockTile.x, home.Layout.DockTile.y + 0.5f)); yield return null;
        Assert.AreEqual("dock", s.CurrentSpot()?.kind, "码头");
        ui.Open("dock"); yield return null; Shot("dock"); ui.Close();
        ui.Open("daily"); yield return null; Shot("daily"); ui.Close();
        ui.Open("map"); yield return null; Shot("map_home"); ui.Close();
        ui.Open("settings"); yield return null; Shot("settings"); ui.Close();
        Stand(HomeIslandLayout.TileToWorld(home.Layout.Tent.x, home.Layout.Tent.y + 0.6f)); yield return null;
        Assert.AreEqual("tent", s.CurrentSpot()?.kind, "帐篷");
        s.Act(s.CurrentSpot()); yield return null;
        Assert.AreEqual(2, s.S.day, "睡觉后第 2 天");
        Assert.IsTrue(File.Exists(Path.Combine(saveDir, SaveCodec.KeyMain + ".txt")), "睡觉后存档");
        Shot("report");
        ui.Close(); yield return Frames(3);
        Assert.IsFalse(s.Clock.Paused, "新的一天开始走");
    }

    [UnityTest] public IEnumerator 远征岛_采集_对战_夜晚_回家()
    {
        var st = SaveRules.NewGameState(starter: "fox");
        st.day = 5;   // no new-player protection; groups of 2
        Travel.Depart(st, "new");
        GameSession.UseState(st);
        yield return Load("Expedition");
        var s = GameSession.I; var ex = (ExpeditionArea)s.Area;
        Assert.IsNotNull(ex, "远征岛场景");
        foreach (var w in Object.FindObjectsByType<WildPet>(FindObjectsSortMode.None)) w.cooldown = Time.time + 999;   // keep them calm for the pictures
        yield return new WaitForSeconds(0.3f);
        Shot("expedition");
        var exUi = Object.FindAnyObjectByType<GameUI>(); exUi.Open("map"); yield return null; Shot("map_expedition"); exUi.Close();
        // gathering: stand next to a resource
        var res = ex.Island.resources.First(r => !r.rare && !ex.Island.water[r.ty][r.tx]);
        Stand(HomeIslandLayout.TileToWorld(res.tx, res.ty + 0.75f)); yield return null;
        var spot = s.CurrentSpot();
        Assert.AreEqual("gather", spot?.kind, "资源旁：动作是采集");
        yield return Frames(2);
        Assert.IsTrue(Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Any(r => r.name == "action ring" && r.gameObject.activeInHierarchy), "能互动的东西脚下有光圈");
        Shot("gather_ring");
        s.Act(spot);
        Assert.IsTrue(s.S.expedition.changes.collected.Count > 0, "采集记入岛屿记录");
        // docs/28 #3: what was gathered pops out where the tool lands, is pulled to the hero, then shows in the pickup feed
        yield return new WaitForSeconds(0.62f);
        Assert.IsTrue(Object.FindObjectsByType<WorldDrop>(FindObjectsSortMode.None).Length > 0, "采集物从命中点弹出来");
        Shot("pickup_drop");
        yield return new WaitForSeconds(1.4f);
        var left = Object.FindObjectsByType<WorldDrop>(FindObjectsSortMode.None);
        Assert.AreEqual(0, left.Length, "掉落物飞回主角身上：" + string.Join("; ", left.Select(d => $"{d.Debug()} 主角 {s.player.position}")));
        var feedRoot = GameObject.Find("pickup feed");
        Assert.IsTrue(feedRoot && feedRoot.GetComponentsInChildren<RectTransform>().Any(r => r.name.StartsWith("pickup item_")), "左侧拾取条出现");
        Shot("pickup_feed");
        // a chest
        var chest = ex.Island.chests.First(c => !c.bonus);
        Stand(HomeIslandLayout.TileToWorld(chest.tx, chest.ty + 0.8f)); yield return null;
        if (s.CurrentSpot()?.kind == "chest") { s.Act(s.CurrentSpot()); Assert.Contains(chest.id, s.S.expedition.changes.chests, "宝箱打开了"); }
        // battle always enters Gale, then shows shared BattleOutcomeView on 「让它回去」 (win path)
        var wild = Object.FindObjectsByType<WildPet>(FindObjectsSortMode.None).First();
        Assert.IsTrue(ex.Encounter(wild, true), "碰到野生宠物：直接进入乘风对战");
        yield return new WaitForSeconds(0.5f);
        Assert.IsTrue(s.Clock.Paused, "对战中时间暂停");
        var gale = Object.FindAnyObjectByType<GaleView>();
        Assert.IsNotNull(gale, "乘风对战界面");
        var g = gale.State;
        // 12-13 (QX, battle 2.0): Include hop and tally in the expedition encounter budget. 建议
        for (int i = 0; i < 360 && gale.Phase != "circle" && s.Battle != null; i++)
        {
            if (gale.Phase == "aim") gale.Fire(g.Foe.body.p - g.me.p, 1);
            yield return new WaitForSeconds(0.25f);
        }
        Assert.AreEqual("circle", gale.Phase, "安抚满后进入放走/画圈阶段");
        Click("让它回去");
        yield return new WaitForSeconds(1.9f);
        var outcome = Object.FindAnyObjectByType<BattleOutcomeView>();
        Assert.IsNotNull(outcome, "共用结算面板");
        Assert.IsTrue(outcome.gameObject.activeInHierarchy, "结算弹窗可见");
        Assert.IsNull(s.Battle, "对战已提交");
        Shot("battle_result");
        Click("继续"); yield return null;
        Assert.IsFalse(outcome.gameObject.activeInHierarchy, "点继续关闭结算");
        Assert.IsFalse(s.Clock.Paused, "对战结束后时间继续");
        // before the fog: the strip slides in (19:00 at the latest), with the way back to the airship
        Stand(ex.ArrivePoint(s.S));
        s.S.clock = 19 * 60 + 2; s.ApplyLight();
        yield return new WaitForSecondsRealtime(0.6f);
        Assert.IsTrue(Object.FindObjectsByType<RectTransform>(FindObjectsSortMode.None).Any(r => r.name == "fog strip" && r.gameObject.activeInHierarchy), "19 点：起雾提醒");
        Shot("fog_strip");
        Click("指路回飞艇"); yield return new WaitForSecondsRealtime(0.3f);
        Shot("fog_follow");
        // the night: fog, monsters
        Stand(ex.ArrivePoint(s.S));
        s.S.clock = 20 * 60 + 15; s.ApplyLight();
        yield return new WaitForSeconds(1.5f);
        Assert.IsTrue(Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Any(t => t.name == "fog monster"), "20:10 后雾怪出现");
        Shot("night");
        // a campfire for the night: the camp card
        s.Use("item_campfire"); yield return null;
        var fireSpot = s.CurrentSpot();
        if (fireSpot?.kind == "fire") { var panel = s.Act(fireSpot); if (panel != null) { exUi.Open(panel); yield return new WaitForSecondsRealtime(0.3f); Shot("camp"); exUi.Close(); } }
        // the airship home
        var ship = ex.Island.airship;
        Stand(HomeIslandLayout.TileToWorld(ship.tx, ship.ty - 1)); yield return null;
        Assert.AreEqual("airship", s.CurrentSpot()?.kind, "飞艇");
        s.Act(s.CurrentSpot());
        yield return WaitArea("home");
        Assert.AreEqual("home", GameSession.I.S.player.area, "坐飞艇回到家园");
    }

    // 「乘风」 (docs/23 phase 1): the arena over the cloud sea, the aiming line, shots that calm the wild pet, the circle that
    // takes it home, the same summary card, and the camera and the island back as they were
    // 12-05 (WP-3B): the lit lighthouse at night: 雾林之主 behind three fog clumps, the warm beam fan, a first shot
    [UnityTest] public IEnumerator 小镇_灯塔与雾林之主()
    {
        var st = SaveRules.NewGameState(starter: "fox");
        st.day = 9; st.clock = 21 * 60;
        Progress.Of(st).bridge = true; Progress.Of(st).lighthouseStep = 3; Progress.Of(st).lighthouseLit = true;
        GameSession.UseState(st);
        yield return Load("HomeIsland");
        GameSession.I.GoTo("town"); yield return WaitArea("town");
        var s = GameSession.I;
        Assert.IsTrue(s.StartBossBattle(), "夜里灯塔点亮后能挑战雾林之主");
        yield return new WaitForSeconds(0.8f);
        var gale = Object.FindAnyObjectByType<GaleView>(); var g = gale.State;
        Assert.IsTrue(g.Boss && g.fog.Count == 3, "三团雾护着它");
        // 12-13 (QX-U, battle HUD): 原用例在登场中调用 Fire 会直接返回，必须先等首次可操作帧。
        yield return TinWait(() => gale.Phase == "aim", "首领登场完成");
        BattleFrame("boss_fog", gale);
        // straight at it: the fog shields it (no calm yet)
        gale.Fire(g.Foe.body.p - g.me.p, .9f);
        // 12-13 (QX-U, battle HUD): 确认确实完成了一弹，避免误把未出手的零安心判为成功。 建议
        Assert.AreEqual("moving", gale.Phase);
        yield return TinWait(() => gale.Phase == "aim" || s.Battle == null, "首领回应");
        Assert.AreEqual(0, g.Foe.calm, "雾没散之前撞它没有安心");
        // 12-13 (QX-U, battle HUD): 所有新增战斗采样留在工作树。
        BattleFrame("boss_after_shot", gale);
    }

    // 12-05 (WP-3C): fishing at the home dock on a rainy day - cast, wait for the bite, reel in on the "!"
    [UnityTest] public IEnumerator 家园_雨天钓鱼()
    {
        var st = SaveRules.NewGameState(starter: "fox");
        st.day = Enumerable.Range(3, 80).First(d => Weather.Of(st, d) == "rain");
        Inventory.AddItem(st.inventory, "item_rod", 1, 99);
        GameSession.UseState(st);
        yield return Load("HomeIsland");
        var s = GameSession.I; var home = (HomeArea)s.Area;
        // you fish from the pier's own tile, on its seaward half, facing the sea (HomeArea.CurrentSpot)
        var dock = HomeIslandLayout.TileToWorld(home.Layout.DockTile.x, home.Layout.DockTile.y);
        Stand(dock + new Vector3(0, 0, -.3f));
        s.player.GetComponent<Lingmu.Player.PlayerMover>().FaceTowards(s.player.position + Vector3.back * 3, true);
        yield return null;
        var fish = s.CurrentSpot();
        Assert.AreEqual("fish", fish?.kind, "站在码头上面朝大海：能钓鱼");
        yield return new WaitForSeconds(.4f); Shot("rain_home");
        int before = s.S.inventory.Sum(x => x.count);
        s.Act(fish); yield return null;
        Assert.AreEqual("收竿", s.CurrentSpot()?.verb, "甩竿后按钮变成收竿");
        // the bite and the 0.7 s reel window run on unscaled time; game time is capped per frame and falls behind in a
        // slow batch run, so wait in real time
        float biteBy = Time.unscaledTime + .24f + Fishing.BiteDelay(s.S, s.S.fishingAttempts) + Fishing.ReelWindow;
        while (s.CurrentSpot()?.label != "!" && Time.unscaledTime < biteBy) yield return null;
        Assert.AreEqual("!", s.CurrentSpot()?.label, $"鱼咬钩了，出现叹号（按钮：{s.CurrentSpot()?.verb}）");
        Shot("fish_bite");
        s.Act(s.CurrentSpot()); yield return new WaitForSeconds(.5f); Shot("fish_catch");
        yield return new WaitForSeconds(1.2f);
        Assert.AreEqual(before + 1, s.S.inventory.Sum(x => x.count), "收竿钓到一样东西");
    }

    // 12-04 (WP-2C): the whole party stands on the arena; a shot into a teammate sends it sliding (伙伴连携)
    [UnityTest] public IEnumerator 乘风_伙伴同场连携()
    {
        var st = SaveRules.NewGameState(starter: "fox");
        st.day = 5;
        foreach (var sp in new[] { "acorn", "pup" })
        {
            var pet = PetMath.CreateStarter(sp, 5, "pet-" + sp);
            st.pets.Add(pet); st.party.Add(pet.uid);
        }
        Travel.Depart(st, "new");
        GameSession.UseState(st);
        yield return Load("Expedition");
        var s = GameSession.I; var ex = (ExpeditionArea)s.Area;
        foreach (var w in Object.FindObjectsByType<WildPet>(FindObjectsSortMode.None)) w.cooldown = Time.time + 999;
        var wild = Object.FindObjectsByType<WildPet>(FindObjectsSortMode.None).OrderBy(w => w.level).ThenBy(w => w.transform.position.x).ThenBy(w => w.transform.position.z).First();
        Assert.IsTrue(ex.Encounter(wild, false), "带三只伙伴遇到野生宠物");
        yield return new WaitForSeconds(0.6f);
        var gale = Object.FindAnyObjectByType<GaleView>();
        var g = gale.State;
        Assert.AreEqual(3, g.team.Count, "三只伙伴都在场上");
        var arena = Object.FindAnyObjectByType<GaleArena>();
        var paint = arena.transform.Find("gale flecks").GetComponent<MeshRenderer>().sharedMaterial;
        Assert.AreEqual("ElementPlumes", paint.GetTexture("_Plumes").name);
        Assert.AreEqual("ElementWakes", paint.GetTexture("_Wakes").name);
        Assert.IsTrue(g.team.All(b => b.r > 0), "三只都站着");
        // 12-13 (QX-U, battle HUD): 三人队的完整状态和实际瞄准各采一张，原有样张保留。 建议
        BattleFrame("gale_team", gale);
        var mate = g.team.First(b => b != g.me); var mateStart = mate.p;
        gale.Aim(mate.p - g.me.p, .85f); yield return null;
        var readout = gale.transform.Find("launch gesture");
        var caption = readout.GetComponentsInChildren<TMPro.TMP_Text>().Single(t => t.text.Contains("85%"));
        StringAssert.Contains("伙伴接力", caption.text);
        Assert.Greater(readout.localScale.x, 0);
        BattleFrame("gale_team_aim", gale);
        BattleFrame("qxu_team", gale);
        Assert.IsTrue(gale.transform.Find("launch gesture/power").gameObject.activeInHierarchy);
        gale.Fire(mate.p - g.me.p, .85f);
        Assert.IsFalse(readout.gameObject.activeSelf, "松手后不残留预演");
        // 12-06 (QB-3): every pet's body sits on a spring ("jelly" between the holder and the model); the kick-off and
        // the bump squash it, and it rings back to its own shape once the shot is over
        var jellies = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t => t.name == "jelly").ToArray();
        Assert.GreaterOrEqual(jellies.Length, 4, "三只伙伴和野生宠物都有弹簧身体");
        float squished = 0;
        // 12-13 (QW, owner feedback): Lock 1/30 s steps for a combo review strip (ui_gale_combo_02..24): link counter, impact frame, zoom punch.
        Time.captureDeltaTime = 1 / 30f;
        for (int f = 1; f <= 24; f++)
        {
            foreach (var j in jellies) if (j) squished = Mathf.Max(squished, (j.localScale - Vector3.one).magnitude);
            yield return null;
            // 12-13 (QX-U, battle HUD): 保留原逐帧组，改用工作树内的战斗抓图。
            if (f % 2 == 0) BattleFrame($"gale_combo_{f:00}", gale);
        }
        Time.captureDeltaTime = 0;
        Assert.Greater(squished, .05f, "出手和碰撞时身体被压扁、拉长");
        // 12-13 (QX-U, battle HUD): 连携画面与三人队用同一画布。
        BattleFrame("gale_team_combo", gale);
        // 12-13 (QX, battle 2.0): A relay now includes hop, contact holds, tally and the existing first-pickup hint. 建议
        yield return TinWait(() => gale.Phase != "moving", "完整连携回放");
        Assert.AreNotEqual("moving", gale.Phase, "连携这一下放完了");
        Assert.Greater((mate.p - mateStart).Len, .2f, "队友被撞出去，滑开了");
        // 12-05 (WP-2C): the 羁绊 pips next to the pet card (a pip fills only when the bumped partner then hits a wild pet,
        // which this sideways test shot may or may not do - here the picture is for the layout)
        yield return new WaitForSeconds(0.8f);
        Assert.That(g.bond, Is.InRange(0, Gale.BondMax), "羁绊在 0–3 之间");
        // 12-13 (QX-U, battle HUD): 连携后的羁绊槽保留原文件名。
        BattleFrame("gale_team_bond", gale);
        for (int i = 0; i < 80 && gale.Phase != "aim"; i++) yield return new WaitForSeconds(0.1f);   // the wild turn may bump too
        if (gale.Phase == "aim")
        {
            yield return new WaitForSeconds(1.2f);
            foreach (var j in jellies) if (j && j.gameObject.activeInHierarchy)
                Assert.Less((j.localScale - Vector3.one).magnitude, .03f, "停下以后身体弹回原样");
        }
    }

    [UnityTest] public IEnumerator 远征岛_乘风对战()
    {
        var st = SaveRules.NewGameState(starter: "fox");
        st.day = 5;
        Travel.Depart(st, "new");
        GameSession.UseState(st);
        yield return Load("Expedition");
        var s = GameSession.I; var ex = (ExpeditionArea)s.Area;
        foreach (var w in Object.FindObjectsByType<WildPet>(FindObjectsSortMode.None)) w.cooldown = Time.time + 999;
        // the same (weakest) wild every run: unsorted FindObjectsByType picked a different one each time and a strong
        // group sometimes won before the calm circle filled (flaky "结果 lose" in 2 of 4 runs on 11-29)
        var wild = Object.FindObjectsByType<WildPet>(FindObjectsSortMode.None).OrderBy(w => w.level).ThenBy(w => w.transform.position.x).ThenBy(w => w.transform.position.z).First();
        var camAt = Camera.main.transform.position;
        int pets = s.S.pets.Count;
        Assert.IsTrue(ex.Encounter(wild, false), "碰到野生宠物：开始对战");
        yield return new WaitForSeconds(0.6f);
        var gale = Object.FindAnyObjectByType<GaleView>();
        Assert.IsNotNull(gale, "乘风对战界面");
        Assert.AreEqual("aim", gale.Phase, "轮到我瞄准");
        Assert.IsNotNull(GameObject.Find("gale arena"), "云海上的小擂台");
        Assert.IsTrue(s.Clock.Paused, "对战中时间暂停");
        var g = gale.State;
        gale.Aim(g.Foe.body.p - g.me.p, .16f); yield return null;
        var readout = gale.transform.Find("launch gesture");
        Assert.IsTrue(readout.GetComponentsInChildren<TMPro.TMP_Text>().Any(t => t.text.Contains("16%")));
        Assert.IsTrue(gale.transform.Find("goals/step 1/goal icon").GetComponent<Image>().sprite);
        BattleFrame("amber_lightpull", gale);
        gale.Aim((g.Foe.body.p - g.me.p).Rotate(0.3f), 0.8f); yield return null;
        Assert.IsTrue(Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).Count(r => r.name == "dot" && r.gameObject.activeInHierarchy) > 5, "瞄准虚线");
        // 12-13 (QX-U, battle HUD): 远征正常遭遇必须显示轨迹力度，底部不再需要独立发射卡。
        Assert.IsTrue(gale.transform.Find("launch gesture/power").gameObject.activeInHierarchy);
        BattleFrame("gale_aim", gale);
        BattleFrame("qxu_expedition", gale);
        int shots = 0; bool shotHit = false;
        // 12-13 (QX, battle 2.0): Allow the same shot cap including the new tally and hop for each pull. 建议
        for (int i = 0; i < 360 && gale.Phase != "circle" && s.Battle != null && shots < 14; i++)
        {
            if (gale.Phase == "aim")
            {
                gale.Fire(g.Foe.body.p - g.me.p, 1); shots++;
                if (!shotHit)
                {
                    shotHit = true;
                    // 12-13 (QW, owner feedback): Step 1/30 s per frame so slow shot grabs never skip a skill effect phase. Every other frame becomes a review strip.
                    Time.captureDeltaTime = 1 / 30f;
                    for (int f = 1; f <= 18; f++)
                    {
                        yield return null;
                        // 12-13 (QX, battle 2.0): Include the six hop frames before the first impact. 建议
                    // 12-13 (QX-U, battle HUD): 既有冲撞序列与新布局共用场景相机。
                    if (f == 16) BattleFrame("gale_hit", gale);
                    BattleFrame($"gale_fx_{f:00}", gale);
                    }
                    Time.captureDeltaTime = 0;
                }
            }
            yield return new WaitForSeconds(0.25f);
        }
        Assert.AreEqual("circle", gale.Phase, $"弹了 {shots} 下：安心满了（{g.Foe.calm}），结果 {g.b.over}");
        yield return new WaitForSeconds(0.5f);
        // 12-13 (QX-U, battle HUD): 圈选与收服使用原来的完整交互路径。
        BattleFrame("gale_calm", gale);
        BattleFrame("qxu_circle", gale);
        Assert.IsFalse(gale.transform.Find("me card/tin modes").gameObject.activeInHierarchy);
        Assert.IsTrue(gale.TryCircle(gale.CircleAroundFoe()), "画圈带回家");
        yield return new WaitForSeconds(2.2f);
        // 12-13 (QX-U, battle HUD): 结算出现时，旧战场组件应全部退场。
        Assert.IsNotNull(GameObject.Find("button 继续"));
        Assert.IsFalse(gale.transform.Cast<Transform>().Any(t => t.gameObject.activeInHierarchy));
        BattleFrame("gale_result", gale);
        BattleFrame("qxu_result", gale);
        Assert.IsNull(s.Battle, "对战结束");
        Assert.AreEqual(pets + 1, s.S.pets.Count, "多了一只伙伴");
        Click("继续"); yield return null; yield return null;
        Assert.IsNull(GameObject.Find("gale arena"), "擂台收起来了");
        Assert.IsFalse(s.Clock.Paused, "对战结束后时间继续");
        // 12-13 (QW): The follow camera eases back. Give it up to a second instead of two batch-mode frames (3.02 once on a slow frame).
        for (float t = 0; t < 1 && (Camera.main.transform.position - camAt).magnitude >= 3f; t += Time.deltaTime) yield return null;
        Assert.Less((Camera.main.transform.position - camAt).magnitude, 3f, "镜头回到主角身边");
    }

    [UnityTest] public IEnumerator 小镇与小屋()
    {
        var st = SaveRules.NewGameState(starter: "fox");
        st.inventory.Add(new ItemStack("item_furn_table", 1)); st.inventory.Add(new ItemStack("item_furn_lamp", 1)); st.inventory.Add(new ItemStack("item_furn_rug", 1));
        GameSession.UseState(st);
        yield return Load("HomeIsland");
        yield return new WaitForSeconds(.3f);
        DoorShots("home");
        GameSession.I.GoTo("town");
        yield return WaitArea("town");
        var s = GameSession.I; var ui = Object.FindAnyObjectByType<GameUI>();
        Assert.AreEqual(6 * 60 + 10, s.S.clock, "过吊桥 10 分钟");
        Shot("town");
        var pool = GameObject.Find("fountain pool");                  // the fountain and its rippling pool, seen from a little above
        Assert.IsNotNull(pool, "喷泉池水面");
        yield return new WaitForSeconds(0.6f);
        var cam = Camera.main.transform; var (camPos, camRot) = (cam.position, cam.rotation);
        cam.position = pool.transform.position + new Vector3(0, 2.6f, -3.6f); cam.LookAt(pool.transform.position + Vector3.up * 0.5f);
        Shot("town_fountain");
        cam.SetPositionAndRotation(camPos, camRot);
        DoorShots("town");
        var granny = TownArea.Houses[0];
        Stand(HomeIslandLayout.TileToWorld(granny.sx, granny.sy + 2.5f)); yield return new WaitForSeconds(1.2f);   // she turns to look at the player
        Shot("town_granny");
        // 11-28: Ali's and Lumi's rigs broke unseen because no test looked at them - a front shot of each resident
        foreach (var h in new[] { TownArea.Houses[1], TownArea.Houses[2] })
        {
            var at = HomeIslandLayout.TileToWorld(h.sx, h.sy);
            // Ali from the front (south); Lumi from the east - straight in front of her stands the plaza fountain
            cam.position = at + (h.npc == "lumi" ? new Vector3(2.6f, 1.3f, .9f) : new Vector3(.8f, 1.5f, -3.2f)); cam.LookAt(at + Vector3.up * .7f);
            Shot("town_" + h.npc);
        }
        cam.SetPositionAndRotation(camPos, camRot);
        Stand(HomeIslandLayout.TileToWorld(granny.sx, granny.sy + 1)); yield return null;
        Assert.AreEqual("npc", s.CurrentSpot()?.kind, "站在铃奶奶面前：聊天");
        // 11-29 WP-2A: Granny's crates, the fountain, Ali's workbench and Lumi's telescope do something now
        Stand(HomeIslandLayout.TileToWorld(granny.sx + 1.4f, granny.sy + .1f)); yield return null;
        Assert.AreEqual("basket", s.CurrentSpot()?.kind, "站在铃奶奶门口的果蔬筐旁：卖菜");
        StringAssert.Contains("今天收", s.CurrentSpot().label, "果蔬筐写着今天收什么");
        yield return Frames(2); Shot("town_basket");
        Stand(HomeIslandLayout.TileToWorld(TownArea.W / 2f - .5f, TownArea.H / 2f - 1.8f)); yield return null;
        Assert.AreEqual("fountain", s.CurrentSpot()?.kind, "喷泉边：许愿");
        int clover0 = s.S.clover, items0 = s.S.inventory.Sum(it => it.count);
        s.Act(s.CurrentSpot()); yield return null;
        Assert.IsTrue(s.S.clover > clover0 || s.S.inventory.Sum(it => it.count) > items0, "许愿得到小惊喜");
        var aliHouse = TownArea.Houses[1]; Stand(HomeIslandLayout.TileToWorld(aliHouse.sx + 1.4f, aliHouse.sy + .1f)); yield return null;
        Assert.AreEqual("works", s.CurrentSpot()?.kind, "阿栗门口工作台：看工程");
        Assert.AreEqual("works", s.Act(s.CurrentSpot()), "工作台打开工程和工具升级面板");
        ui.Open("works"); yield return new WaitForSecondsRealtime(0.3f); Shot("town_works"); ui.Close();
        var lumiHouse = TownArea.Houses[2]; Stand(HomeIslandLayout.TileToWorld(lumiHouse.sx - 1f, lumiHouse.sy + .5f)); yield return null;
        Assert.AreEqual("telescope", s.CurrentSpot()?.kind, "露米门口望远镜：观察");
        Stand(HomeIslandLayout.TileToWorld(granny.sx, granny.sy + 1)); yield return null;
        ui.OpenNpc("granny"); yield return null;
        Assert.AreEqual(1, Town.FriendOf(s.S, "granny"), "第一次聊天好感 +1");
        yield return new WaitForSecondsRealtime(1.6f);   // the line types out
        Shot("town_npc");
        ui.Open("npc:granny"); // 送礼 and 委托 boxes
        Object.FindObjectsByType<Button>(FindObjectsSortMode.None).First(x => x.name == "button 委托").onClick.Invoke(); yield return new WaitForSecondsRealtime(0.3f);
        Shot("town_npc_quest");
        Object.FindObjectsByType<Button>(FindObjectsSortMode.None).First(x => x.name.StartsWith("button 送礼")).onClick.Invoke(); yield return new WaitForSecondsRealtime(0.3f);
        Shot("town_npc_gift");
        ui.Close();
        ui.Open("shop"); yield return null; Shot("shop"); ui.Close();
        s.GoTo("home"); yield return WaitArea("home");
        {
            // 11-28 owner: "从吊桥返回家的时候会卡死没办法往前走" - the hero must stand on free ground and be able to step away
            var hs = GameSession.I; var mover = hs.player.GetComponent<Lingmu.Player.PlayerMover>();
            var at = hs.player.position;
            Assert.IsTrue(mover.map.FootFits(at), $"过桥回家：落脚点 {at} 在能走的地方");
            int free = new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back }.Count(d => mover.map.FootFits(at + d * .3f));
            Assert.GreaterOrEqual(free, 2, $"过桥回家：落脚点 {at} 至少两个方向能走");
        }
        GameSession.I.GoTo("house"); yield return WaitArea("house");
        s = GameSession.I;
        var room = (HouseArea)s.Area;
        int welcome = House.Of(s.S).items.Count;
        Assert.AreEqual(6, welcome, "第一次进小屋：已经摆好地毯、床边灯、盆栽和窗下桌凳、墙边小架");
        Inventory.AddItem(s.S.inventory, "item_furn_table", 1, 99);
        foreach (var (cx, cy) in new[] { (5.5f, 4f), (8f, 5.5f), (3f, 4f), (9f, 4f) })
        {
            if (House.Of(s.S).items.Count > welcome) break;
            Stand(HouseArea.Cell(cx, cy)); yield return null; room.PlaceInFront("item_furn_table");
        }
        int placed = House.Of(s.S).items.Count;
        Assert.AreEqual(welcome + 1, placed, "又摆了一张桌子");
        Stand(HouseArea.Cell(5.5f, 6.5f)); yield return Frames(3);
        Shot("house");
        var hui = Object.FindAnyObjectByType<GameUI>();
        hui.Open("decorate"); yield return new WaitForSecondsRealtime(0.3f); Shot("decorate");
        Click($"已摆好  {placed}"); yield return null; Shot("decorate_placed"); hui.Close();
        // WP-2B → 12-05: with a pet bed in the cottage, 「陪它休息」 sits the hero down and the lead pet curls up in it
        Inventory.AddItem(s.S.inventory, "item_furn_petbed", 1, 99);
        foreach (var (cx, cy) in new[] { (3f, 4f), (8f, 5.5f), (3f, 2f), (9f, 2f), (5.5f, 3f) })
        {
            if (House.Of(s.S).items.Any(i => i.id == "item_furn_petbed")) break;
            Stand(HouseArea.Cell(cx, cy)); yield return null; room.PlaceInFront("item_furn_petbed");
        }
        Assert.IsTrue(House.Of(s.S).items.Any(i => i.id == "item_furn_petbed"), "宠物窝摆好了");
        s.Act(StandBy(room, "petbed")); yield return new WaitForSeconds(6f);
        var lead = s.GetComponent<LeadPetFollower>();
        Assert.IsTrue(lead && lead.Actor && lead.Actor.Asleep, "陪它休息：伙伴在宠物窝里睡觉");
        Assert.Greater(lead.Actor.transform.position.y, s.player.position.y + .2f, "趴在垫子上，不是陷在窝底");
        Shot("house_petbed");
    }

    // 12-05 (polish): approach from a walkable side, as the on-screen action button does.
    static Spot StandBy(HouseArea room, string kind)
    {
        var spot = room.MapSpots().First(s => s.kind == kind);
        foreach (float radius in new[] { 1.2f, .85f, .55f, .3f })
            for (int i = 0; i < 16; i++)
            {
                var at = spot.pos + Quaternion.Euler(0, i * 22.5f, 0) * Vector3.back * radius;
                if (!room.CanStand(at) || room.CurrentSpot(at) != spot) continue;
                Stand(at); return GameSession.I.CurrentSpot();
            }
        Assert.Fail("走不到交互点：" + spot.verb); return null;
    }

    // 12-06 (QB-9, owner: "各个小屋的门都是碎的"): every doorway seen straight on from a couple of metres
    static void DoorShots(string prefix)
    {
        // doorways the player walks through have a DoorProp facing out; the townsfolk's houses (not enterable) are framed
        // from the plaza side, where their fronts face
        var fronts = Object.FindObjectsByType<Lingmu.World.DoorProp>(FindObjectsSortMode.None)
            .Select(d => (at: d.transform.position, out_: d.transform.forward)).ToList();
        var plaza = GameObject.Find("fountain pool");
        if (plaza)
            foreach (var b in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t => t.name.StartsWith("C0") && t.name.Contains("_bld_") && t.name != "C01_bld_cottage"))
            {
                var r = b.GetComponentsInChildren<Renderer>().Where(x => x.name != "contact shadow").ToArray();
                if (r.Length == 0) continue;
                var box = r[0].bounds; foreach (var x in r) box.Encapsulate(x.bounds);
                var dir = plaza.transform.position - box.center; dir.y = 0; dir.Normalize();
                float half = Mathf.Abs(Vector3.Dot(box.extents, new Vector3(Mathf.Abs(dir.x), 0, Mathf.Abs(dir.z))));
                var foot = new Vector3(box.center.x, box.min.y, box.center.z) + dir * half;
                fronts.Add((foot, dir));
            }
        Assert.IsNotEmpty(fronts, prefix + " 没有门");
        fronts = fronts.OrderBy(f => f.at.x).ToList();
        var cam = Camera.main.transform; var (camPos, camRot) = (cam.position, cam.rotation);
        for (int i = 0; i < fronts.Count; i++)
        {
            var (at, out_) = fronts[i];
            cam.position = at + out_ * 2.6f + Vector3.up * 1.35f;
            cam.LookAt(at + Vector3.up * .95f);
            Shot($"{prefix}_door_{i}");
        }
        cam.SetPositionAndRotation(camPos, camRot);
    }

    static IEnumerator CottageShot(string name)
    {
        yield return Frames(2);
        Shot(name);
    }

    [UnityTest] public IEnumerator 小屋初访_开灯喝茶看手记_主动陪伙伴休息()
    {
        GameSession.UseState(SaveRules.NewGameState(starter: "fox"));
        yield return Load("HomeIsland");
        GameSession.I.GoTo("house"); yield return WaitArea("house");
        var g = GameSession.I; g.timeScale = 0;
        var room = (HouseArea)g.Area; var items = House.Of(g.S).items;
        Assert.AreEqual(6, items.Count);
        yield return CottageShot("house_welcome");

        var lamp = StandBy(room, "lamp"); var light = items.Single(it => it.id == "item_furn_lamp");
        Assert.AreEqual("开灯", lamp.verb); g.Act(lamp); yield return Frames(2);
        Assert.IsTrue(light.lampOn); Assert.AreEqual("关灯", g.CurrentSpot().verb);
        var pool = GameObject.Find("lamp pool"); Assert.IsNotNull(pool, "开灯后地面出现暖光");
        Assert.IsEmpty(pool.transform.parent.GetComponentsInChildren<Light>());
        yield return CottageShot("house_lamp_on");
        g.Act(g.CurrentSpot()); Assert.IsFalse(light.lampOn); Assert.IsFalse(pool.activeSelf);
        var tea = StandBy(room, "tea"); g.S.player.hunger = 60;
        g.Act(tea); g.Act(tea); Assert.AreEqual(63, g.S.player.hunger);
        Assert.AreEqual("goals", g.Act(StandBy(room, "journal")));
        Assert.AreEqual("decorate", g.Act(StandBy(room, "decorate")));

        Inventory.AddItem(g.S.inventory, "item_furn_petbed");
        Assert.IsTrue(House.Place(g.S, "item_furn_petbed", 6, 4).ok); room.Refresh();
        var rest = StandBy(room, "petbed"); var lead = g.GetComponent<LeadPetFollower>();
        var mover = g.player.GetComponent<Lingmu.Player.PlayerMover>();
        var animator = mover.model.GetComponentInChildren<Animator>();
        yield return new WaitForSeconds(5f);
        Assert.IsFalse(lead.Actor.Asleep, "停留在窝边仍可自由活动");
        Assert.AreEqual("陪它休息", rest.verb);
        g.Act(rest); yield return new WaitForSeconds(6f);
        Assert.IsTrue(lead.Actor.Asleep); Assert.IsTrue(animator.GetCurrentAnimatorStateInfo(0).IsName("sit_idle"), "坐在地上陪它（P7 sit_idle）");
        Assert.AreEqual(g.player.position.y + .26f, lead.Actor.transform.position.y, .01f);
        Assert.IsTrue(room.CanStand(g.player.position));
        yield return CottageShot("house_petbed_sit");
        g.Act(g.CurrentSpot()); yield return new WaitForSeconds(.3f);
        Assert.IsFalse(lead.Actor.Asleep); Assert.IsFalse(mover.Acting);
        g.Act(StandBy(room, "petbed")); yield return new WaitForSeconds(1f);
        Assert.IsTrue(lead.Actor.Asleep);
        var ui = Object.FindAnyObjectByType<GameUI>();
        // 12-05 (polish): hold a small thumb movement across a frame without the touch UI sampling it away.
        ui.enabled = false;
        try
        {
            Lingmu.Player.PlayerMover.Stick = new Vector2(.04f, 0); yield return Frames(2);
            Assert.IsFalse(lead.Actor.Asleep); Assert.IsFalse(mover.Acting);
            Assert.AreEqual(g.player.position.y, lead.Actor.transform.position.y, .01f);
        }
        finally { Lingmu.Player.PlayerMover.Stick = Vector2.zero; ui.enabled = true; }

        string morning = null;
        g.DayEnded += report => morning = report.lines.Find(line => line.Contains("睡得很香"));
        g.Act(StandBy(room, "bed"));
        Assert.AreEqual("睡得很香（舒适）：今天上午走路更轻快", morning);
        ui.Close();
        Assert.AreEqual(1.1f, Lingmu.Player.PlayerMover.SpeedMultiplier);
        Assert.IsTrue(ui.GetComponentsInChildren<TMPro.TMP_Text>().Any(t => t.text == "好梦 · 走路 +10%"));
        g.GoTo("home"); yield return WaitArea("home");
        g = GameSession.I; g.timeScale = 0;
        Assert.AreEqual(1.1f, Lingmu.Player.PlayerMover.SpeedMultiplier, "出门也带着好梦");
        g.S.clock = 12 * 60; yield return new WaitForSecondsRealtime(.3f);
        Assert.AreEqual(1f, Lingmu.Player.PlayerMover.SpeedMultiplier);
        Assert.IsNull(GameObject.Find("chip 好梦"), "正午收起加速提示");
    }

    // 12-05 (polish): use the same view for both hours so changes of place are visible at a glance.
    static void TownPhoto(string name, Vector3 focus, Vector3 cameraOffset)
    {
        string dir = ShotDir;
        if (!Directory.Exists(dir)) return;
        var cam = Camera.main; var t = cam.transform;
        var pos = t.position; var rotation = t.rotation;
        var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
        try
        {
            t.position = focus + cameraOffset; t.LookAt(focus);
            tex.SetPixels32(Grab(cam, tex.width, tex.height)); tex.Apply();
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
        }
        finally { t.SetPositionAndRotation(pos, rotation); Object.Destroy(tex); }
    }

    [UnityTest] public IEnumerator 小镇_居民散步问候和风铃()
    {
        var st = SaveRules.NewGameState(starter: "fox"); st.clock = 9 * 60;
        GameSession.UseState(st); yield return Load("Town");
        var s = GameSession.I; s.timeScale = 0;
        var town = (TownArea)s.Area;
        var spots = town.MapSpots().Where(p => p.kind == "npc").ToArray();
        Assert.AreEqual(3, spots.Length);
        var people = Object.FindObjectsByType<NpcIdle>(FindObjectsSortMode.None);
        var actors = spots.Select(p => people.Single(n => n.name.EndsWith("_" + p.key))).ToArray();
        var anim = actors.Select(n => n.GetComponentInChildren<Animator>()).ToArray();
        var morning = actors.Select(n => n.transform.position).ToArray();
        var last = morning.ToArray(); var walked = new bool[3];
        var plaza = HomeIslandLayout.TileToWorld(16.5f, 9) + Vector3.up * .65f;
        var view = new Vector3(0, 11, -16);
        void CheckFeet()
        {
            for (int i = 0; i < actors.Length; i++)
            {
                var at = actors[i].transform.position;
                Assert.IsTrue(town.walk.FootFits(at), spots[i].key + " 的脚在路上");
                Assert.Less(Vector3.Distance(at, spots[i].pos), .02f, "聊天标记跟着居民");
                var tile = IslandWalkMap.TileAt(at);
                Assert.IsFalse(TownArea.Houses.Any(h => tile.x >= h.x && tile.x < h.x + h.w &&
                    tile.y >= h.y && tile.y < h.y + h.h), "居民不能站进房子");
            }
        }
        CheckFeet(); TownPhoto("town_life_morning", plaza, view);
        st.clock = 15 * 60;
        float deadline = Time.time + 30;
        do
        {
            yield return null; CheckFeet();
            for (int i = 0; i < actors.Length; i++)
            {
                var at = actors[i].transform.position;
                Assert.LessOrEqual(Vector3.Distance(last[i], at), 1.2f * Time.deltaTime + .01f, "换时段要走过去");
                walked[i] |= anim[i].GetFloat("Speed") > .5f;
                last[i] = at;
            }
            if (walked.All(w => w) && anim.All(a => a.GetFloat("Speed") < .02f)) break;
        } while (Time.time < deadline);
        for (int i = 0; i < actors.Length; i++)
        {
            Assert.IsTrue(walked[i], spots[i].key + " 用了走路动作");
            Assert.Less(anim[i].GetFloat("Speed"), .02f, "到地方后站定");
            Assert.Greater(Vector3.Distance(morning[i], spots[i].pos), 1f);
        }
        TownPhoto("town_life_day", plaza, view);
        var sources = Object.FindAnyObjectByType<GameAudio>().GetComponents<AudioSource>();
        Assert.IsTrue(sources.Any(a => a.loop && a.clip && a.clip.name == "town"), "白天听到小镇环境声");
        var bells = town.GetComponentsInChildren<Transform>().Where(t => t.name == "风铃").ToArray();
        Assert.That(bells.Length, Is.InRange(6, 8));
        var bell = bells[0]; var tilt = bell.localRotation;
        yield return new WaitForSeconds(.45f);
        Assert.Greater(Quaternion.Angle(tilt, bell.localRotation), .01f);
        Assert.IsEmpty(bell.GetComponentsInChildren<Light>());
        TownPhoto("town_chimes", bell.position + Vector3.down * .35f, new Vector3(.6f, .15f, -2.1f));

        var granny = actors[System.Array.FindIndex(spots, p => p.key == "granny")];
        var ui = Object.FindAnyObjectByType<GameUI>();
        var orbit = Object.FindAnyObjectByType<Lingmu.Player.OrbitCamera>();
        Stand(granny.transform.position + Vector3.back * 3.8f); orbit.yaw = 0; orbit.Snap(); yield return Frames(2);
        ui.enabled = false;
        try
        {
            Lingmu.Player.PlayerMover.Stick = Vector2.up; deadline = Time.time + 5;
            while (s.CurrentSpot()?.key != "granny" && Time.time < deadline) yield return null;
        }
        finally { Lingmu.Player.PlayerMover.Stick = Vector2.zero; ui.enabled = true; }
        var words = granny.transform.Find("mood/text");
        Assert.IsTrue(words && words.gameObject.activeInHierarchy, "走近时头顶有问候");
        Assert.AreEqual(TownLines.Greeting(st, "granny"), words.GetComponent<TMPro.TextMeshPro>().text);
        // 12-07: a spoken greeting is dark type on a matte balloon
        var balloon = words.Find("balloon");
        Assert.IsTrue(balloon && balloon.gameObject.activeInHierarchy, "问候有气泡底");
        yield return new WaitForSeconds(.25f); Shot("town_greeting");
        Assert.AreEqual(0, Town.FriendOf(st, "granny"), "路过招呼不会代替正式聊天");
        Assert.AreEqual("granny", s.CurrentSpot()?.key);
        yield return null; Click("互动"); yield return null;
        Assert.IsNotNull(GameObject.Find("button 再见"), "聊天面板打开");
        Assert.AreEqual(1, Town.FriendOf(st, "granny"));
        var talkingAt = granny.transform.position;
        st.clock = 18 * 60; yield return new WaitForSeconds(.8f);
        Assert.AreEqual(talkingAt, granny.transform.position, "聊天中换时段也不走");
        var towards = Vector3.ProjectOnPlane(s.player.position - talkingAt, Vector3.up);
        Assert.Less(Vector3.Angle(granny.transform.forward, towards), 10);
        Click("再见"); yield return new WaitForSeconds(.6f);
        Assert.Greater(Vector3.Distance(talkingAt, granny.transform.position), .1f, "道别后继续走");
        Stand(granny.transform.position + Vector3.back * 4); yield return Frames(2);
        Stand(granny.transform.position + Vector3.back); yield return Frames(2);
        Assert.IsFalse(words.gameObject.activeInHierarchy, "刚道别再经过不会连着问候");
        st.clock = 21 * 60; yield return new WaitForSecondsRealtime(.65f);
        Assert.IsTrue(sources.Any(a => a.loop && a.clip && a.clip.name == "night"), "夜里听到原来的夜声");
    }

    // 12-13 (QX-U, battle HUD): 战斗样张只写工作树。保留 QX-A 原文件名与目录，新样张进入 QX-U 检查目录。
    static void BattleFrame(string name, GaleView gale) =>
        GaleFrame("ui_" + name, gale.GetComponentInParent<Canvas>().rootCanvas, true);

    static void GaleFrame(string name, Canvas canvas, bool hud = false)
    {
        string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "../../art/raw", hud ? "qxu_check" : "qxa_check"));
        int width = Camera.main.aspect > 2 ? 2400 : 1600;
        var world = Camera.main; int height = Mathf.RoundToInt(width / world.aspect);
        var oldTarget = world.targetTexture; var oldActive = RenderTexture.active;
        var frame = new Texture2D(width, height, TextureFormat.RGB24, false);
        var paper = new GameObject("gale capture backdrop", typeof(RectTransform), typeof(RawImage));
        var ui = new GameObject("gale capture camera").AddComponent<Camera>();
        var mode = canvas.renderMode; var oldCamera = canvas.worldCamera; float distance = canvas.planeDistance;
        try
        {
            frame.SetPixels32(Grab(world, width, height)); frame.Apply();
            var image = paper.GetComponent<RawImage>(); image.texture = frame; image.raycastTarget = false;
            paper.layer = canvas.gameObject.layer;
            var rect = image.rectTransform; rect.SetParent(canvas.transform, false); rect.SetAsFirstSibling();
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
            ui.enabled = false; ui.orthographic = true; ui.clearFlags = CameraClearFlags.SolidColor;
            ui.cullingMask = 1 << paper.layer;
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = ui; canvas.planeDistance = 1;
            frame.SetPixels32(Grab(ui, width, height)); frame.Apply();
            Directory.CreateDirectory(directory);
            File.WriteAllBytes(Path.Combine(directory, name + ".png"), frame.EncodeToPNG());
        }
        finally
        {
            world.targetTexture = oldTarget; RenderTexture.active = oldActive;
            canvas.worldCamera = oldCamera; canvas.planeDistance = distance; canvas.renderMode = mode;
            Object.DestroyImmediate(paper); Object.DestroyImmediate(ui.gameObject); Object.DestroyImmediate(frame);
        }
    }

    // 12-13 (QX, battle 2.0): A straight lane on the seeded field gives one rim bank before a full-speed contact. Keep every rock and bumper. 建议
    static IEnumerator TinBattle()
    {
        var st = SaveRules.NewGameState(starter: "fox"); st.day = 5;
        var wild = PetMath.CreateStarter("fox", 4, "qx-fox");
        GameSession.UseState(st);
        yield return Load("HomeIsland");
        Assert.IsTrue(GameSession.I.StartBattle(new System.Collections.Generic.List<PetInstance> { wild }, null, false));
        var gale = Object.FindAnyObjectByType<GaleView>();
        var arena = Object.FindAnyObjectByType<GaleArena>();
        var g = gale.State;
        g.field.wind = default; arena.SetWind(default);
        g.Foe.body.p = new GV(0, -1.55f);
        var foe = arena.transform.Cast<Transform>().Single(t => t.name == "pet fox" && !t.Find("jelly/cloud tin"));
        foe.position = arena.W(g.Foe.body.p);
        var preview = Gale.Preview(g, new GV(0, -1), 1);
        Assert.IsFalse(preview.open);
        Assert.AreEqual("rim", preview.hits[0].kind);
        var hit = preview.hits.First(h => h.kind == "body");
        Assert.AreEqual((1, 3, true), (hit.banks, hit.cracked, hit.broke));
        yield return new WaitForSeconds(.3f);
    }

    // 12-13 (QX, battle 2.0): Scaled deadlines also work during slow camera readback. 建议
    static IEnumerator TinWait(System.Func<bool> ready, string reason)
    {
        float until = Time.time + 15;
        while (!ready() && Time.time < until) yield return null;
        Assert.IsTrue(ready(), reason);
    }

    // 12-13 (QX, battle 2.0): Capture the actual lid, seat and HUD at 30 Hz. Skip only the coast and hit-stop gaps between groups. 建议
    [UnityTest] public IEnumerator 乘风_罐罐弹()
    {
        float previous = Time.captureDeltaTime;
        try
        {
            Time.captureDeltaTime = 1f / 30;
            yield return TinBattle();
            var arena = Object.FindAnyObjectByType<GaleArena>();
            var gale = Object.FindAnyObjectByType<GaleView>();
            var canvas = gale.GetComponentInParent<Canvas>().rootCanvas;
            var tin = arena.GetComponentsInChildren<Transform>().Single(t => t.name == "cloud tin");
            var seat = tin.Find("tin seat");
            var lid = tin.GetComponentsInChildren<Transform>().Single(t => t.name == "Lid");
            var bank = gale.transform.Find("bank").gameObject;
            var count = gale.transform.Find("combo").GetComponentInChildren<TMPro.TMP_Text>(true);
            var strip = gale.transform.Find("shot tally").gameObject;
            var opened = lid.localRotation;
            // 12-13 (QX-A r3): The folded table may raise the pelvis, so compare actual scale and visibility at the latch.
            float openScale = seat.localScale.x;
            float initial = seat.localPosition.y, high = initial;
            int frame = 0;
            void GrabTin() => GaleFrame($"ui_tin_{frame++:00}", canvas);
            GrabTin();
            var down = new GV(0, -1);
            var expected = Gale.Preview(gale.State, down, 1);
            gale.Fire(down, 1);
            Assert.AreEqual("moving", gale.Phase);
            while (frame < 7)
            {
                yield return null;
                high = Mathf.Max(high, seat.localPosition.y);
                GrabTin();
            }
            Assert.Greater(high, initial + .05f, "起跳");
            yield return TinWait(() => Quaternion.Angle(opened, lid.localRotation) > 60, "盖子合拢");
            // 12-13 (QX-A r3): Require full closure and all seated renderers hidden, not a particular world-space y.
            yield return TinWait(() => !seat.gameObject.activeInHierarchy, "合盖后隐藏整只宠物");
            Assert.Less(seat.localScale.x, openScale);
            GrabTin();
            yield return TinWait(() => bank.activeInHierarchy, "场边反弹");
            StringAssert.Contains("1", bank.GetComponentInChildren<TMPro.TMP_Text>().text);
            // 12-13 (QX-U, battle HUD): 取实际反弹帧，确认连击、反弹同时可见且道具已退场。
            Assert.IsTrue(count.gameObject.activeInHierarchy);
            Assert.IsFalse(gale.transform.Find("button 喂零食").gameObject.activeInHierarchy);
            BattleFrame("qxu_moving", gale);
            while (frame < 12) { GrabTin(); yield return null; }
            yield return TinWait(() => count.text == "连击 2", "碰到对手");
            yield return TinWait(() => Quaternion.Angle(opened, lid.localRotation) < 45, "命中短暂开盖");
            while (frame < 18) { GrabTin(); yield return null; }
            yield return TinWait(() => !strip.activeSelf && Quaternion.Angle(opened, lid.localRotation) > 60, "继续滚动时收盖");
            yield return TinWait(() => strip.activeInHierarchy, "停下后展示这一弹");
            // 12-13 (QX-U, battle HUD): 首帧直接给最终数字，不允许先滚过一行零。
            var first = strip.GetComponentInChildren<TMPro.TMP_Text>().text;
            StringAssert.EndsWith("+" + expected.calmTotal, first);
            // 12-13 (QX-A r3): The second line is actionable on the first tally frame. 建议
            var lines = strip.GetComponentsInChildren<TMPro.TMP_Text>();
            Assert.AreEqual(2, lines.Length);
            Assert.IsTrue(lines[1].text.Contains("开罐") || lines[1].text.Contains("画圈"));
            while (frame < 24) { GrabTin(); yield return null; }
            BattleFrame("qxu_tally", gale);
            Assert.Less(Quaternion.Angle(opened, lid.localRotation), 2, "停下探头");
            Assert.IsFalse(bank.activeSelf);
            Assert.IsFalse(count.transform.parent.gameObject.activeSelf);
            var words = strip.GetComponentInChildren<TMPro.TMP_Text>();
            // 12-13 (QX-U, battle HUD): 对每一项核对真实结果，零项必须省略。点击应跳过余下交接，晕眩仍只结算一次。 建议
            Assert.AreEqual(first, words.text);
            foreach (var pair in new[] { ("连击", expected.combo), ("反弹", expected.banks), ("破雾", expected.cracked), ("连携", expected.relays) })
            {
                if (pair.Item2 > 0) StringAssert.Contains($"{pair.Item1} {pair.Item2}" + (pair.Item1 == "破雾" ? " 块" : ""), words.text);
                else StringAssert.DoesNotContain(pair.Item1, words.text);
            }
            Assert.Less(((RectTransform)strip.transform).rect.width, 1080);
            strip.GetComponent<Button>().onClick.Invoke();
            yield return TinWait(() => !strip.activeSelf, "点击跳过结算");
            yield return TinWait(() => gale.Phase == "aim", "跳过后可以继续弹");
            Assert.AreEqual(1, gale.State.Foe.skipped);
        }
        finally { Time.captureDeltaTime = previous; }
    }

    // 12-13 (QX, battle 2.0): The rules resolve immediately. Do not capture the break until the corresponding replay event. 建议
    [UnityTest] public IEnumerator 乘风_破雾()
    {
        float previous = Time.captureDeltaTime;
        try
        {
            Time.captureDeltaTime = 1f / 30;
            yield return TinBattle();
            var gale = Object.FindAnyObjectByType<GaleView>();
            var foe = gale.State.Foe;
            int hp = gale.State.Pet.hp, countdown = foe.countdown;
            var bubble = gale.transform.Find("intent 0").GetComponentInChildren<TMPro.TMP_Text>();
            Assert.AreEqual(3, foe.shell);
            gale.Fire(new GV(0, -1), 1);
            Assert.AreEqual(0, foe.shell); Assert.IsTrue(foe.dazed);
            Assert.AreNotEqual("晕", bubble.text);
            yield return TinWait(() => bubble.text == "晕", "最后一片雾壳在接触时碎掉");
            yield return null;
            // 12-13 (QX-U, battle HUD): 分别取破雾、晕住跳过和交还操作权，避免只看规则完成后的状态。 建议
            GaleFrame("ui_shell_break", gale.GetComponentInParent<Canvas>().rootCanvas);
            BattleFrame("qxu_break", gale);
            var header = gale.transform.Find("hint").GetComponentInChildren<TMPro.TMP_Text>(true);
            yield return TinWait(() => gale.Phase == "wild", "对方行动节拍");
            Assert.AreEqual("对方行动", header.text);
            Assert.AreEqual("晕住了，跳过", bubble.text);
            Assert.IsFalse(gale.transform.Find("goals").gameObject.activeSelf);
            BattleFrame("qxu_dazed", gale);
            yield return TinWait(() => gale.Phase == "aim", "晕眩消耗一次行动");
            StringAssert.StartsWith("轮到你了", header.text);
            BattleFrame("qxu_return", gale);
            Assert.AreEqual((false, 1, countdown, hp), (foe.dazed, foe.skipped, foe.countdown, gale.State.Pet.hp));
            Assert.AreNotEqual("晕", bubble.text);
        }
        finally { Time.captureDeltaTime = previous; }
    }

    // 12-13 (QX-U, battle HUD): 用实际好斗对手连续两弹，第一轮准备、第二轮冲撞；倍速只缩短演出。 建议
    [UnityTest] public IEnumerator 乘风_倒数和交接()
    {
        float saved = Time.captureDeltaTime;
        try
        {
            Time.captureDeltaTime = 1f / 30;
            var st = SaveRules.NewGameState(starter: "fox");
            st.day = 5;
            GameSession.UseState(st);
            yield return Load("HomeIsland");
            Assert.IsTrue(GameSession.I.StartBattle(new System.Collections.Generic.List<PetInstance> {
                PetMath.CreateStarter("fox", 4, "qxu-charge") }, null, false));
            var gale = Object.FindAnyObjectByType<GaleView>();
            var state = gale.State;
            var bubble = gale.transform.Find("intent 0").GetComponentInChildren<TMPro.TMP_Text>(true);
            var strip = gale.transform.Find("shot tally").gameObject;
            var header = gale.transform.Find("hint").GetComponentInChildren<TMPro.TMP_Text>(true);
            Assert.AreEqual("冲撞 2", bubble.text);
            for (int speed = 1; speed <= 2; speed++)
            {
                if (speed == 2) Click("2倍速");
                else Assert.IsTrue(gale.transform.Find("launch gesture").gameObject.activeSelf);
                var away = state.me.p - state.Foe.body.p;
                var dir = Enumerable.Range(0, 24).Select(k => away.Rotate(k * Mathf.PI / 12))
                    .First(d => !Gale.Preview(state, d, 0).hits.Any(h => h.kind == "body"));
                gale.Aim(dir, 0); yield return null;
                gale.Fire(dir, 0);
                yield return TinWait(() => strip.activeInHierarchy, "弹后小结");
                float start = Time.time;
                yield return TinWait(() => gale.Phase == "wild", "对方行动");
                Assert.AreEqual("对方行动", header.text);
                Assert.AreEqual(speed == 1 ? "冲撞 1" : "冲撞 0", bubble.text);
                Assert.IsFalse(strip.activeInHierarchy);
                yield return Frames(2);
                if (speed == 2) BattleFrame("qxu_foe_turn", gale);
                yield return TinWait(() => gale.Phase == "aim", "交回操作");
                float elapsed = Time.time - start;
                Assert.That(elapsed, Is.InRange(1.05f / speed, 1.2f / speed + 2 * Time.captureDeltaTime));
                StringAssert.StartsWith("轮到你了", header.text);
                Assert.AreEqual(speed == 1 ? "冲撞 1" : "冲撞 2", bubble.text);
            }
            Assert.IsFalse(gale.transform.Find("launch gesture").gameObject.activeSelf, "两次瞄准后收起后拉提示");
        }
        finally { Time.captureDeltaTime = saved; }
    }

    // 12-13 (QX, battle 2.0): Exercise all goal transitions through HUD and shots, restoring the pre-test tutorial preference. 建议
    [UnityTest] public IEnumerator 乘风_目标条()
    {
        const string key = "lm_gale_coach";
        bool present = PlayerPrefs.HasKey(key); string previous = PlayerPrefs.GetString(key, "");
        float frameTime = Time.captureDeltaTime;
        try
        {
            Time.captureDeltaTime = 1f / 30;
            PlayerPrefs.DeleteKey(key);
            yield return TinBattle();
            var gale = Object.FindAnyObjectByType<GaleView>();
            var g = gale.State; var canvas = gale.GetComponentInParent<Canvas>().rootCanvas;
            var lesson = gale.transform.Find("coach");
            Assert.IsTrue(lesson.gameObject.activeInHierarchy);
            Assert.IsNotEmpty(PlayerPrefs.GetString(key));
            var words = lesson.GetComponentInChildren<TMPro.TMP_Text>();
            StringAssert.Contains("拉开罐子瞄准", words.text);
            GaleFrame("ui_coach", canvas);
            yield return TinWait(() => words.text.Contains("先关罐把雾壳撞碎"), "第二条教学");
            yield return TinWait(() => words.text.Contains("安心满了画个圈"), "第三条教学");
            lesson.GetComponent<Button>().onClick.Invoke();
            Assert.IsFalse(lesson.gameObject.activeSelf);
            var veil = gale.transform.Find("foe card/calm/fog veil").GetComponent<Image>();
            // 12-13 (QX-U, battle HUD): 推荐随壳数变化；选择看实际填色和轨迹，不能只修改文案。 建议
            string Step(int i) => gale.transform.Find("goals/step " + i).GetComponentInChildren<TMPro.TMP_Text>(true).text;
            var modes = gale.transform.Find("me card/tin modes");
            var open = modes.Find("button 开罐").GetComponent<Button>();
            var shut = modes.Find("button 关罐").GetComponent<Button>();
            var tag = modes.Find("recommended");
            Assert.AreEqual("推荐", tag.GetComponentInChildren<TMPro.TMP_Text>().text);
            Assert.IsTrue(open.transform.Find("tin").GetComponent<Image>().sprite);
            Assert.IsTrue(shut.transform.Find("tin").GetComponent<Image>().sprite);
            Assert.AreEqual("① 破雾", Step(1)); Assert.IsTrue(veil.enabled);
            Assert.Greater(tag.position.x, shut.transform.position.x);
            Assert.AreEqual(UiKit.Yellow, shut.targetGraphic.color);
            Assert.AreEqual(0f, open.targetGraphic.color.a);
            GaleFrame("ui_goal_1", canvas);
            var dir = new GV(0, -1);
            gale.Aim(dir, 1);
            // 12-13 (QX-U, battle HUD): 连点同一段不反选，推荐仍留在关罐处。
            Click("开罐"); Click("开罐");
            Assert.AreEqual(UiKit.Yellow, open.targetGraphic.color);
            Assert.AreEqual(0f, shut.targetGraphic.color.a);
            Assert.Greater(tag.position.x, shut.transform.position.x);
            var expected = Gale.Preview(g, dir, 1, true);
            yield return null;
            var readout = gale.transform.Find("launch gesture");
            Assert.IsTrue(readout.GetComponentsInChildren<TMPro.TMP_Text>().Any(t => t.text.Contains("100%")));
            BattleFrame("preview_open", gale);
            var arena = Object.FindAnyObjectByType<GaleArena>();
            Assert.Less((arena.F(GameObject.Find("wind landing").transform.position) - expected.end).Len, .002f);
            // 12-13 (QX-U, battle HUD): 两段都要能直接命中。
            Click("关罐"); Assert.AreEqual(UiKit.Yellow, shut.targetGraphic.color);
            gale.Fire(dir, 1);
            yield return TinWait(() => gale.Phase == "aim", "破雾后继续安抚");
            Assert.AreEqual("✓ 破雾", Step(1)); Assert.AreEqual("② 安抚", Step(2));
            Assert.IsFalse(veil.enabled);
            // 12-13 (QX-U, battle HUD): 下一弹应接管为开罐，提示消失后恢复三步目标。 建议
            Assert.AreEqual(UiKit.Yellow, open.targetGraphic.color);
            Assert.AreEqual(0f, shut.targetGraphic.color.a);
            Assert.Less(tag.position.x, shut.transform.position.x);
            yield return TinWait(() => gale.transform.Find("goals").gameObject.activeInHierarchy, "短提示自动收起");
            GaleFrame("ui_goal_2", canvas);
            for (int i = 0; i < 5 && gale.Phase == "aim"; i++)
            {
                gale.Fire(g.Foe.body.p - g.me.p, 1);
                yield return TinWait(() => gale.Phase is "aim" or "circle", "安心逐弹增长");
            }
            Assert.AreEqual("circle", gale.Phase);
            Assert.AreEqual("✓ 安抚", Step(2)); Assert.AreEqual("③ 画圈", Step(3));
            // 12-13 (QX-U, battle HUD): 同时记录交友飘字与画圈提示，检查标题没有钻到提示下面。 建议
            yield return Frames(3);
            GaleFrame("ui_goal_3", canvas);
            BattleFrame("qxu_friend", gale);
            Assert.IsFalse(gale.transform.Find("goals").gameObject.activeSelf);
            yield return TinWait(() => gale.transform.Find("goals").gameObject.activeSelf, "画圈目标恢复");
        }
        finally
        {
            Time.captureDeltaTime = frameTime;
            if (present) PlayerPrefs.SetString(key, previous); else PlayerPrefs.DeleteKey(key);
        }
    }
    // 12-13 (QX-A r3): Cover the real first lighthouse pull and the saved demo flag in a fresh battle. 建议
    [UnityTest] public IEnumerator 乘风_灯塔首弹()
    {
        var st = SaveRules.NewGameState(starter: "fox");
        st.day = 9; st.clock = 21 * 60;
        var progress = Progress.Of(st);
        progress.bridge = progress.lighthouseLit = true;
        progress.lighthouseStep = Lighthouse.StepCount;
        GameSession.UseState(st);
        yield return Load("HomeIsland");
        GameSession.I.GoTo("town"); yield return WaitArea("town");
        Assert.IsTrue(GameSession.I.StartBossBattle());
        var gale = Object.FindAnyObjectByType<GaleView>();
        var arena = Object.FindAnyObjectByType<GaleArena>();
        yield return TinWait(() => gale.Phase == "aim", "灯塔首弹");
        var post = arena.transform.Find("lighthouse lantern");
        var paint = post.GetComponentsInChildren<MeshRenderer>().SelectMany(r => r.sharedMaterials)
            .FirstOrDefault(m => m && m.HasProperty("_ArenaTin"));
        Assert.IsTrue(paint && paint.GetVector("_ArenaTin").w > 0, "灯塔材质必须收到当前出手伙伴的视线范围");
        var path = arena.transform.Find("lighthouse route");
        var coach = gale.transform.Find("coach");
        Assert.IsTrue(path && path.gameObject.activeInHierarchy);
        Assert.AreEqual("先擦过灯光，再撞雾罩", coach.GetComponentInChildren<TMPro.TMP_Text>().text);
        Assert.IsTrue(GameSession.I.S.flags.galeRouteSeen);
        StringAssert.Contains("起风", gale.transform.Find("intent 0").GetComponentInChildren<TMPro.TMP_Text>().text);
        var pull = Gale.FirstRoute(gale.State, out var dir);
        Assert.IsNotNull(pull);
        GaleFrame("ui_boss_route", gale.GetComponentInParent<Canvas>().rootCanvas);
        gale.Aim(dir, 1);
        Assert.IsFalse(path.gameObject.activeSelf);
        Assert.IsFalse(coach.gameObject.activeSelf);
        yield return null;
        BattleFrame("preview_beam", gale);
        gale.Fire(dir, 1);
        yield return TinWait(() => gale.Phase == "aim", "首弹回到瞄准");
        Assert.AreEqual(gale.State.fog.Count, arena.FogCount);
        Assert.Less(arena.FogCount, Gale.VeilMax);
        Assert.IsFalse(path.gameObject.activeSelf);
    }


    [UnityTest] public IEnumerator 雾林之主_灯源雾环与出场收字()
    {
        var st = SaveRules.NewGameState(starter: "fox"); st.day = 9; st.clock = 21 * 60;
        var progress = Progress.Of(st); progress.bridge = progress.lighthouseLit = true; progress.lighthouseStep = 3;
        GameSession.UseState(st);
        yield return Load("HomeIsland");
        GameSession.I.GoTo("town"); yield return WaitArea("town");
        Assert.IsTrue(GameSession.I.StartBossBattle());
        var gale = Object.FindAnyObjectByType<GaleView>();
        var arena = Object.FindAnyObjectByType<GaleArena>();
        var banner = gale.transform.Find("hint");
        Assert.IsTrue(banner.gameObject.activeSelf && gale.Phase == "intro");
        // 12-13 (QX-U, battle HUD): 入场按游戏时间判断，慢抓帧不再吃掉收字时间。 建议
        float deadline = Time.time + 6;
        while (gale.Phase == "intro" && Time.time < deadline) yield return null;
        Assert.AreEqual("aim", gale.Phase);
        Assert.IsFalse(banner.gameObject.activeSelf, "登场文案整条收起");
        var lamp = arena.transform.Find("lighthouse lantern");
        var beam = arena.transform.Find("灯塔光束");
        Assert.IsNotNull(lamp); Assert.IsNotNull(beam);
        Assert.Less((arena.F(lamp.position) - Gale.BeamApex).Len, .001f);
        Assert.Less((arena.F(lamp.position) - arena.F(beam.position)).Len, .001f);
        var wreaths = arena.GetComponentsInChildren<MeshRenderer>().Where(r => r.name == "fog wreath").ToArray();
        Assert.AreEqual(3, wreaths.Length);
        foreach (var fog in gale.State.fog)
            Assert.IsTrue(wreaths.Any(r => (arena.F(r.transform.position) - fog.p).Len < .01f));
        // 12-13 (QX-U, battle HUD): 首领同版，保留雾罩且不生成捕捉道具。 建议
        GaleFrame("boss_v2", gale.GetComponentInParent<Canvas>().rootCanvas);
        Assert.IsFalse(gale.transform.Find("button 藤网").gameObject.activeInHierarchy);
        Assert.IsFalse(gale.transform.Find("button 喂零食").gameObject.activeInHierarchy);
        Assert.IsTrue(gale.transform.Find("foe card/fog shields").gameObject.activeInHierarchy);
        BattleFrame("qxu_boss", gale);
    }

    // 12-13 (QX, battle 2.0): Drive every battle-2.0 effect hook directly and keep frame strips for review.
    [UnityTest] public IEnumerator 乘风_特效样张()
    {
        var st = SaveRules.NewGameState(starter: "fox"); st.day = 5;
        var wild = PetMath.CreateStarter("fox", 4, "fx-fox-1");
        GameSession.UseState(st); yield return Load("HomeIsland");
        Assert.IsTrue(GameSession.I.StartBattle(new System.Collections.Generic.List<PetInstance> { wild }, null, false));
        var gale = Object.FindAnyObjectByType<GaleView>();
        var arena = Object.FindAnyObjectByType<GaleArena>();
        float deadline = Time.time + 10;
        while (gale.Phase != "aim" && Time.time < deadline) yield return null;
        var fx = arena.fx;
        var dummy = arena.Spawn("acorn", new GV(-1.2f, 1.4f), new GV(1, -1));
        var mate = arena.Spawn("pup", new GV(1.6f, -1.2f), new GV(-1, 1));
        Time.captureDeltaTime = 1 / 30f;
        try
        {
            fx.ShellShow(dummy, 3, 3);
            for (int f = 0; f < 12; f++) yield return null;
            Shot("fx_shell_idle");
            var from = arena.W(new GV(-3.2f, 1.4f), .5f);
            fx.ComboTick(1, dummy.holder.position); fx.ShellCrack(dummy, 1, from); fx.ShellShow(dummy, 2, 3);
            for (int f = 0; f <= 14; f++) { yield return null; if (f % 2 == 0) Shot($"fx_crack_{f:00}"); }
            for (int f = 0; f < 10; f++) yield return null;
            fx.ComboTick(5, dummy.holder.position); fx.ShellCrack(dummy, 2, from); fx.ShellShow(dummy, 0, 3); fx.ShellBreak(dummy);
            for (int f = 0; f <= 32; f++) { yield return null; if (f <= 6 || f % 2 == 0) Shot($"fx_break_{f:00}"); }
            for (int f = 0; f < 20; f++) yield return null;
            var bump = arena.W(new GV(1.8f, 1.6f), .3f);
            fx.Bumper(bump, Vector3.left, 7);
            fx.WispPop(arena.W(new GV(-1.8f, -1.6f), .4f));
            fx.BankGlow(mate, 3); fx.TinPop(mate, true);
            for (int f = 0; f <= 18; f++) { yield return null; if (f % 3 == 0) Shot($"fx_misc_{f:00}"); }
            fx.BankGlow(mate, 0);
            foreach (var el in new[] { "fire", "ice", "grass", "water", "light", "dark" })
            {
                for (int f = 0; f < 16; f++) yield return null;
                fx.MateBurst(mate, el, mate.holder.position, 1.4f);
                // 12-13 (QX review): Sample the burst, the peak, the relay rings and the settle. 建议
                for (int f = 1; f <= 22; f++) { yield return null; if (f is 3 or 6 or 12 or 18 or 22) Shot($"fx_mate_{el}_{f:00}"); }
            }
        }
        finally { Time.captureDeltaTime = 0; }
    }

    // 12-13 (QW, owner feedback): A bold wild charge leaves my pet in the authored dizzy take, then the gait returns.
    [UnityTest] public IEnumerator 乘风_被撞晕()
    {
        // 12-13 (QX merge, from QX-A): Accept the seated tin takes and rigs that predate them.
        static bool Wobbling(Animator a) => a.GetCurrentAnimatorStateInfo(0).IsName(PetClips.State(a, "tin_wobble") ?? "dizzy_idle");
        static bool Resting(Animator a) => a.GetCurrentAnimatorStateInfo(0).IsName("Move") || a.GetCurrentAnimatorStateInfo(0).IsName("tin_lounge");

        var st = SaveRules.NewGameState(starter: "fox"); st.day = 5;
        var wild = PetMath.CreateStarter("fox", 4, "dz-fox-1");
        GameSession.UseState(st); yield return Load("HomeIsland");
        Assert.IsTrue(GameSession.I.StartBattle(new System.Collections.Generic.List<PetInstance> { wild }, null, false));
        var gale = Object.FindAnyObjectByType<GaleView>();
        var arena = Object.FindAnyObjectByType<GaleArena>();
        var g = gale.State;
        Assert.AreEqual("bold", g.Foe.temper, "焰尾狐好斗");
        Animator dazed = null; int turns = 0; bool second = false;
        while (dazed == null && turns < 5 && g.b.over == null)
        {
            float deadline = Time.time + 20;
            while (gale.Phase != "aim" && Time.time < deadline && g.b.over == null) yield return null;
            if (gale.Phase != "aim") break;
            // 12-13 (QX, battle 2.0): The fox now waits a turn. Use its real forecast to stay in the charge lane instead of bouncing behind a rock. 建议
            var away = g.me.p - g.Foe.body.p;
            var dir = away; float pull = .35f;
            if (g.Foe.countdown == 1)
            {
                for (int k = 0; k < 24; k++)
                {
                    var soft = away.Rotate(k * Mathf.PI / 12);
                    var attack = Gale.PredictCharge(g, g.Foe, Gale.Preview(g, soft, 0));
                    if (attack == null || !attack.hits.Exists(h => h.kind == "body" && h.speed > 5)) continue;
                    dir = soft; pull = 0; break;
                }
            }
            gale.Fire(dir, pull); turns++;
            deadline = Time.time + 12;
            while (Time.time < deadline && dazed == null && gale.Phase != "aim")
            {
                yield return null;
                dazed = arena.GetComponentsInChildren<Animator>().FirstOrDefault(an => an.isActiveAndEnabled &&
                    Wobbling(an) && an.GetCurrentAnimatorStateInfo(0).normalizedTime > .12f);
            }
            // 12-13 (Claude, batch 10 merge): QX-C's tin_wobble starts after the recoil and runs longer than the old dizzy take, so it can
            // still be playing when the next aim phase opens. Keep watching briefly; the aim phase waits for input.
            for (float tail = Time.time + 1.4f; dazed == null && Time.time < tail; )
            {
                yield return null;
                dazed = arena.GetComponentsInChildren<Animator>().FirstOrDefault(an => an.isActiveAndEnabled &&
                    Wobbling(an) && an.GetCurrentAnimatorStateInfo(0).normalizedTime > .12f);
            }
        }
        Assert.IsNotNull(dazed, $"被撞以后晕乎乎（{turns} 回合，结果 {g.b.over}）");
        Shot("gale_dizzy");
        yield return new WaitForSeconds(.35f);
        if (Wobbling(dazed)) { second = true; Shot("gale_dizzy_b"); }
        float back = Time.time + 3;
        while (Time.time < back && !Resting(dazed)) yield return null;
        Assert.IsTrue(Resting(dazed), $"晕完回到走路姿态（第二张 {second}）");
    }

    [UnityTest] public IEnumerator 乘风_落点连携拾光与安心回放()
    {
        var st = SaveRules.NewGameState(starter: "fox"); st.day = 5;
        var mate = PetMath.CreateStarter("pup", 5, "p3-mate");
        st.pets.Add(mate); st.party.Add(mate.uid);
        var wild = PetMath.CreateStarter("acorn", 4, "p3-acorn-1");
        Growth.DexCatch(st, wild); Inventory.AddItem(st.inventory, "item_net_vine", 1, 99);
        GameSession.UseState(st); yield return Load("HomeIsland");
        Assert.IsTrue(GameSession.I.StartBattle(new System.Collections.Generic.List<PetInstance> { wild }, null, false));
        var gale = Object.FindAnyObjectByType<GaleView>();
        var arena = Object.FindAnyObjectByType<GaleArena>();
        var g = gale.State; var camera = Camera.main; var canvas = gale.GetComponentInParent<Canvas>().rootCanvas;

        // 12-13 (QX-A r3): The added relay impulse and shorter shy retreat move the return lane. Keep a real rock pickup. 建议
        gale.Fire((g.field.rocks[0].p - g.me.p).Rotate(-4 * Mathf.Deg2Rad), .8f);
        float deadline = Time.time + 20;
        while (gale.Phase != "aim" && Time.time < deadline) yield return null;
        Assert.AreEqual("aim", gale.Phase); Assert.IsNotEmpty(g.orbs);
        // 12-13 (QX-A r3): This bearing sees all three marks after the new first pull. Retain the sweep for float differences. 建议
        var dir = new GV(0, 1).Rotate(261 * Mathf.Deg2Rad);
        var preview = Gale.Preview(g, dir, 1);
        for (int bearing = 0; bearing < 360; bearing++)
        {
            if (preview.orbs > 0 && preview.hits.Exists(h => h.kind == "mate" && h.index == 1)
                && preview.hits.FindLast(h => h.kind == "body")?.by == -1) break;
            dir = new GV(0, 1).Rotate(bearing * Mathf.Deg2Rad);
            preview = Gale.Preview(g, dir, 1);
        }
        Assert.IsTrue(preview.hits.Exists(h => h.kind == "body" && h.by < 0));
        Assert.IsTrue(preview.hits.Exists(h => h.kind == "mate" && h.index == 1));
        Assert.IsTrue(g.orbs.Any(o => preview.path.Any(p => (p - o.p).Len < Gale.PetR + Gale.OrbR)));
        var petRing = GameObject.Find("shooter ring");
        Assert.IsNotNull(petRing); Assert.Less((arena.F(petRing.transform.position) - g.me.p).Len, .01f);
        var eye = camera.transform.position; var angle = camera.transform.rotation; float fov = camera.fieldOfView;
        gale.Aim(dir, 1); yield return null;
        var heartMark = GameObject.Find("heartline aim mark");   // 12-05 (R7-N02): a prediction is the hollow heart
        Assert.IsNotNull(heartMark); Assert.IsNotNull(GameObject.Find("link aim mark")); Assert.IsNotNull(GameObject.Find("star aim mark"));
        var paint = new MaterialPropertyBlock(); heartMark.GetComponent<Renderer>().GetPropertyBlock(paint);
        var tint = paint.GetColor("_BaseColor"); Assert.Greater(tint.g, tint.b, "狐狸克森，心形标记呈金色");
        var landing = GameObject.Find("wind landing"); Assert.IsNotNull(landing);
        Assert.Less((arena.F(landing.transform.position) - preview.end).Len, .002f);
        string food = GameData.Item(GameData.Species(wild.species).food).name;
        // 12-13 (QX-U, battle HUD): 沿用双人瞄准基准。长按必须显示原来的偏好/门槛并吞掉松手点击，库存不能减少。 建议
        var tip = gale.transform.Find("item tip").GetComponentInChildren<TMPro.TMP_Text>(true);
        foreach (string item in new[] { "喂零食", "藤网" })
        {
            var key = gale.transform.Find("button " + item).gameObject;
            var badge = key.transform.Find("stock").GetComponentInChildren<TMPro.TMP_Text>();
            string count = badge.text;
            Assert.IsNotEmpty(count);
            Assert.IsFalse(tip.gameObject.activeInHierarchy);
            var data = new PointerEventData(EventSystem.current) { eligibleForClick = true, button = PointerEventData.InputButton.Left };
            ExecuteEvents.Execute(key, data, ExecuteEvents.pointerDownHandler);
            yield return TinWait(() => tip.gameObject.activeInHierarchy, "长按显示说明");
            if (item == "喂零食") StringAssert.Contains(food, tip.text);
            else StringAssert.IsMatch("安心 \\d+/60|能收服", tip.text);
            ExecuteEvents.Execute(key, data, ExecuteEvents.pointerUpHandler);
            Assert.IsFalse(data.eligibleForClick);
            Assert.IsFalse(tip.gameObject.activeInHierarchy);
            Assert.AreEqual(count, badge.text);
            Assert.IsFalse(gale.transform.Find("snack panel").gameObject.activeSelf);
        }
        yield return null;
        GaleFrame("gale_aim_v2", canvas);
        BattleFrame("qxu_aim", gale);

        int before = g.Foe.calm;
        var fill = arena.transform.Find("calm ring/fill").GetComponent<MeshFilter>().sharedMesh;
        uint beforeIndices = fill.GetIndexCount(0);
        var bar = (RectTransform)gale.transform.Find("foe card/calm/fill");
        gale.Fire(dir, 1);
        Assert.Greater(g.Foe.calm, before);
        Assert.AreEqual(before / (float)Gale.CalmMax, bar.anchorMax.x, .001f, "松手时状态条仍显示接触前的安心");
        Assert.IsFalse(heartMark.activeSelf); Assert.IsFalse(landing.activeSelf);
        Assert.AreEqual(eye, camera.transform.position); Assert.AreEqual(angle, camera.transform.rotation); Assert.AreEqual(fov, camera.fieldOfView);
        deadline = Time.time + 6;
        Transform heart;
        do
        {
            yield return null;
            heart = gale.transform.Find("calm feedback/calm heart");
        } while ((!heart || !heart.gameObject.activeSelf || heart.localScale.x > .94f ||
            fill.GetIndexCount(0) <= beforeIndices) && Time.time < deadline);
        Assert.IsTrue(heart && heart.gameObject.activeSelf, "一颗心正从被安抚者飞往状态条");
        Assert.Greater(fill.GetIndexCount(0), beforeIndices, "脚下心环在接触后才增长");
        GaleFrame("gale_hit_v2", canvas);
    }

    [UnityTest] public IEnumerator 码头侧机位_离开后恢复手动视角()
    {
        var state = SaveRules.NewGameState(starter: "fox");
        Travel.Depart(state, "new"); state.clock = 17 * 60;
        GameSession.UseState(state); yield return Load("Expedition");
        var s = GameSession.I;
        var orbit = Camera.main.GetComponent<Lingmu.Player.OrbitCamera>();
        orbit.yaw = .35f;
        foreach (var wild in Object.FindObjectsByType<WildPet>(FindObjectsSortMode.None)) wild.cooldown = Time.time + 999;
        var dock = s.Area.FindPlace("airship", s.player.position).Value;
        Stand(dock); yield return new WaitForSeconds(1.5f);
        Assert.AreEqual("airship", s.CurrentSpot()?.kind);
        float LookYaw() => Mathf.DeltaAngle(0, -orbit.transform.eulerAngles.y);
        Assert.Greater(Mathf.Abs(Mathf.DeltaAngle(orbit.yaw * Mathf.Rad2Deg, LookYaw())), 35f);
        var hero = Camera.main.WorldToViewportPoint(s.player.position + Vector3.up);
        Assert.That(hero.x, Is.InRange(.12f, .85f));
        Assert.That(hero.y, Is.InRange(.15f, .85f));
        var ship = ModelLibrary.Bounds(GameObject.Find("airship")).center;
        var aboard = Camera.main.WorldToViewportPoint(ship);
        Assert.That(aboard.x, Is.InRange(hero.x + .07f, .96f));
        Assert.That(aboard.y, Is.InRange(.04f, .96f));
        Shot("dock_side");
        var ui = Object.FindAnyObjectByType<GameUI>(); ui.Open("map"); yield return null;
        Assert.IsTrue(GameObject.Find("map goal"));
        var returnNote = ui.GetComponentsInChildren<TMPro.TMP_Text>().Single(t => t.text.Contains("天黑前返航"));
        returnNote.ForceMeshUpdate();
        Assert.AreEqual(1, returnNote.textInfo.lineCount); Assert.IsFalse(returnNote.isTextTruncated);
        Shot("map_goal"); ui.Close();
        Stand(dock + Vector3.forward * 5);
        yield return new WaitForSeconds(1.8f);
        Assert.Less(Mathf.Abs(Mathf.DeltaAngle(orbit.yaw * Mathf.Rad2Deg, LookYaw())), 3f);
    }

    [UnityTest] public IEnumerator 探索菜单_背包与地图的下一步()
    {
        GameSession.UseState(SaveRules.NewGameState(starter: "fox")); yield return Load("HomeIsland");
        var s = GameSession.I; var ui = Object.FindAnyObjectByType<GameUI>();
        var hud = ui.transform.Find("safe area/hud");
        Assert.IsTrue(hud.Find("menu/button 地图").gameObject.activeInHierarchy);
        Assert.IsTrue(hud.Find("menu/button 背包").gameObject.activeInHierarchy);
        Assert.IsFalse(hud.Find("more").gameObject.activeSelf);
        var home = (HomeArea)s.Area;
        var start = s.player.position;
        bool found = false;
        for (float radius = 1; radius <= 10 && !found; radius += .5f)
            for (int i = 0; i < 16 && !found; i++)
            {
                var at = start + Quaternion.Euler(0, i * 22.5f, 0) * Vector3.forward * radius;
                if (!home.CanStand(at) || home.CurrentSpot(at) != null) continue;
                Stand(at); found = true;
            }
        Assert.IsTrue(found); yield return new WaitForSeconds(.6f);
        Assert.IsNull(GameObject.Find("button 互动"));
        Assert.AreEqual("前往飞艇码头", hud.Find("goal/text").GetComponent<TMPro.TMP_Text>().text);
        Shot("hud_collapsed");
        Click("更多"); yield return null;
        Assert.IsTrue(GameObject.Find("button 伙伴")); Click("更多");
        Click("背包"); yield return new WaitForSeconds(.3f);
        // 12-13 (QW, owner feedback): The 全部 page shows every free slot of the real capacity.
        Assert.AreEqual(System.Math.Max(0, Crafting.BagSlots(s.S) - s.S.inventory.Count),
            ui.GetComponentsInChildren<RectTransform>().Count(r => r.name == "slot"));
        Shot("bag_v2"); ui.Close(); Click("地图"); yield return null;
        Assert.IsTrue(GameObject.Find("map goal"));
        ui.Close();
        var pier = HomeIslandLayout.TileToWorld(home.Layout.DockTile.x, home.Layout.DockTile.y);
        Stand(pier + new Vector3(-.22f, 0, -.36f));
        s.player.GetComponent<Lingmu.Player.PlayerMover>().FaceTowards(pier + Vector3.back * 3, true);
        var orbit = Camera.main.GetComponent<Lingmu.Player.OrbitCamera>();
        orbit.yaw = .3f; yield return new WaitForSeconds(1.4f);
        Assert.AreEqual("fish", s.CurrentSpot()?.kind);
        Assert.Greater(Mathf.DeltaAngle(0, orbit.transform.eulerAngles.y), 35);
    }

    [UnityTest] public IEnumerator 人群标签避开帽子_委托逐张浏览()
    {
        var st = SaveRules.NewGameState(starter: "fox");
        st.player.area = "town"; GameSession.UseState(st); yield return Load("Town");
        var s = GameSession.I; var ui = Object.FindAnyObjectByType<GameUI>();
        var resident = s.Area.MapSpots().First(p => p.kind == "npc" && p.key == "granny");
        Stand(resident.pos + Vector3.back * .7f); yield return new WaitForSeconds(.8f);
        var labels = ui.transform.Find("safe area/hud/world labels").GetComponentsInChildren<CanvasGroup>()
            .Where(g => g.alpha > .01f).ToArray();
        Assert.That(labels.Length, Is.InRange(1, 3));
        Assert.AreEqual(1, labels.Count(g => g.GetComponent<Image>().color == UiKit.Picked));
        var head = Camera.main.WorldToScreenPoint(s.player.position + Vector3.up * GameSession.HeroHeight);
        foreach (var label in labels)
        {
            var rt = (RectTransform)label.transform;
            Assert.IsFalse(RectTransformUtility.RectangleContainsScreenPoint(rt, head));
            var corners = new Vector3[4]; rt.GetWorldCorners(corners);
            foreach (var corner in corners) Assert.IsTrue(Screen.safeArea.Contains((Vector2)corner));
        }
        Shot("labels_crowd");
        ui.OpenNpc("granny"); Click("委托"); yield return new WaitForSeconds(.3f);
        var card = GameObject.Find("errand granny");
        Assert.IsTrue(card);
        Assert.IsTrue(card.GetComponentsInChildren<TMPro.TMP_Text>().Any(v => v.text.Contains("奖励")));
        Assert.IsFalse(ui.GetComponentsInChildren<RectTransform>().Any(r => r.name.StartsWith("quest ")));
        Shot("npc_errand_v2");
        Click("下一张"); yield return null;
        Assert.IsNull(GameObject.Find("errand granny"));
        Assert.AreEqual(1, ui.GetComponentsInChildren<RectTransform>().Count(r => r.name.StartsWith("quest ")));
        Click("上一张"); yield return null; Assert.IsTrue(GameObject.Find("errand granny"));
    }

    [UnityTest] public IEnumerator 小镇示范街_北桥走到喷泉和杂货铺()
    {
        var state = SaveRules.NewGameState(starter: "fox"); state.clock = 12 * 60;
        GameSession.UseState(state); yield return Load("Town");
        var s = GameSession.I; s.timeScale = 0;
        var town = (TownArea)s.Area;
        var camera = Camera.main;
        var orbit = camera.GetComponent<Lingmu.Player.OrbitCamera>();
        var ui = Object.FindAnyObjectByType<GameUI>();
        var street = GameObject.Find("示范街");
        Assert.IsNotNull(street, "请先重建 Town 场景");
        var pool = Object.FindAnyObjectByType<WaterDisc>();
        Assert.IsNotNull(pool);
        Assert.IsEmpty(street.GetComponentsInChildren<Light>(true));
        // 12-06 (QB-8, owner: "固定的蓝色水柱一下就穿帮"): the jet, its crown, the splashes, the landing ripples and the
        // foam are particles now, a small set with a bounded budget (World/WaterDisc.cs)
        var water = pool.GetComponentsInChildren<ParticleSystem>(true);
        Assert.That(water.Length, Is.InRange(3, 6), "喷泉是几组粒子");
        Assert.LessOrEqual(water.Sum(p => p.main.maxParticles), 800, "喷泉粒子总量有上限");
        var wave = pool.transform.Find("落水/落点波纹")?.GetComponent<ParticleSystem>();
        Assert.IsNotNull(wave);
        // 12-06 (3rd, GPT review "pellets"): the column opens into a ring of falling water arcs, not a plume of drops
        var umbrella = pool.transform.Find("落水/水伞")?.GetComponent<MeshFilter>();
        Assert.IsNotNull(umbrella, "水柱顶上散开成一圈落下的水弧");
        Assert.Greater(umbrella.sharedMesh.vertexCount, 300);
        yield return new WaitForSeconds(.16f);
        Assert.Greater(wave.particleCount, 0, "落水点的波纹持续扩散");

        // 12-07: what is drawn (a bush's hidden Tripo mesh, swapped for its card crown by Foliage, costs nothing)
        long Triangles(GameObject root) => root.GetComponentsInChildren<MeshFilter>(true)
            .Where(f => f.sharedMesh && f.TryGetComponent(out MeshRenderer r) && r.enabled && f.gameObject.activeInHierarchy).Sum(f => Enumerable.Range(0, f.sharedMesh.subMeshCount)
                .Sum(i => (long)f.sharedMesh.GetIndexCount(i) / 3));
        long added = Triangles(street) + Triangles(pool.gameObject);
        // 12-23 (Claude): 58k. The signs, lamps, stall, benches, flower beds and the fountain are modelled pieces of the prop kit now (measured
        // 53.8k). They are welded, so the street costs fewer draws than the imported models did; the cap only stops it creeping on.
        Assert.LessOrEqual(added, 58000L, "街景与整套池水的三角面");
        // Wider paths also change the seeded ground stones and instanced grass. Measure the old
        // widths on the same grid. Including the entire replacement fountain gives an upper bound.
        long GroundCost(GrassField grass)
        {
            var field = typeof(GrassField).GetField("draws", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var batch = field.FieldType.GetGenericArguments()[0];
            var mesh = batch.GetField("mesh"); var matrices = batch.GetField("matrices");
            long count = Triangles(grass.gameObject);
            foreach (var draw in (IEnumerable)field.GetValue(grass))
                count += (long)((Mesh)mesh.GetValue(draw)).GetIndexCount(0) / 3 * ((System.Array)matrices.GetValue(draw)).Length;
            return count;
        }
        var oldGround = new GameObject("P4 ground budget reference"); oldGround.SetActive(false);
        try
        {
            var shape = TownArea.Shape();
            for (int i = 0; i < shape.curves.Count; i++)
            {
                var lane = shape.curves[i];
                if (lane.w == TownArea.StreetWidth)
                    shape.curves[i] = (lane.a, lane.b, lane.b.x < lane.a.x ? .1f : 0f, .9f);
            }
            var map = oldGround.AddComponent<IslandWalkMap>(); map.Init(TownArea.W, TownArea.H, TownArea.Land);
            for (int y = 0; y < map.Rows; y++) for (int x = 0; x < map.Cols; x++)
                if (map.IsLand(x, y) && !town.walk.IsFree(x, y)) map.Block(x, y);
            var terrain = oldGround.AddComponent<IslandTerrain>(); terrain.preset = "town"; terrain.shape = shape;
            var currentGrass = town.walk.GetComponent<GrassField>();
            var oldGrass = oldGround.AddComponent<GrassField>(); oldGrass.seed = currentGrass.seed;
            oldGround.SetActive(true); oldGrass.Build();
            long groundDelta = GroundCost(currentGrass) - GroundCost(oldGrass);
            long Stones(GameObject g) { var t = g.transform.Find("Stepping stones"); return t ? Triangles(t.gameObject) : 0; }
            Debug.Log($"[P4] 街景与池水 {added}，地面和草的差额 {groundDelta}（铺石 {Stones(town.walk.gameObject)} 对 {Stones(oldGround)}），全镇净增上限 {added + groundDelta} 三角面");
            // 12-07 建议: 19k. The town's flagstones are now flush and cheap (3.7k with the main street paved, against
            // 12.0k for the side paths alone before), and the reference ground below is laid with the same cheap stones,
            // so it lost the ~16k of stones that used to offset the street. The whole town is still ~8k lighter than
            // before; the stones get their own cap so the paving can't creep.
            Assert.LessOrEqual(Stones(town.walk.gameObject), 5000L, "小镇铺石的三角面");
            Assert.LessOrEqual(added + groundDelta, 58000L, "整镇三角面预算（含实例化植被）");
        }
        finally { oldGround.SetActive(false); Object.Destroy(oldGround); }

        IEnumerator WalkTo(Vector3 at)
        {
            float until = Time.time + 10;
            while (Time.time < until)
            {
                var d = Vector3.ProjectOnPlane(at - s.player.position, Vector3.up);
                if (d.magnitude < .12f) break;
                var forward = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized;
                var stick = new Vector2(Vector3.Dot(d, Vector3.Cross(Vector3.up, forward)), Vector3.Dot(d, forward));
                Lingmu.Player.PlayerMover.Stick = Vector2.ClampMagnitude(stick * 2, 1);
                yield return null;
            }
            Lingmu.Player.PlayerMover.Stick = Vector2.zero;
            Assert.Less(Vector3.ProjectOnPlane(s.player.position - at, Vector3.up).magnitude, .14f, $"走不到 {at}");
        }

        void Frame(string name, Vector3 subject)
        {
            var view = camera.WorldToViewportPoint(subject);
            Assert.Greater(view.z, 0);
            Assert.That(view.x, Is.InRange(.04f, .96f), name);
            Assert.That(view.y, Is.InRange(.04f, .96f), name);
            if (!Directory.Exists(ShotDir)) return;
            string directory = ShotDir;
            var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            try
            {
                tex.SetPixels32(Grab(camera, tex.width, tex.height)); tex.Apply();
                File.WriteAllBytes(Path.Combine(directory, name + ".png"), tex.EncodeToPNG());
            }
            finally { Object.Destroy(tex); }
        }

        var north = TownArea.Bridges().north;
        var granny = TownArea.Houses[0];
        ui.enabled = false;
        try
        {
            Stand(HomeIslandLayout.TileToWorld(north.x, north.y + .15f));
            orbit.Snap(); yield return Frames(2);
            Frame("town_street_bridge", street.transform.Find("北桥风铃门").position + Vector3.up * 2);
            yield return WalkTo(HomeIslandLayout.TileToWorld(16.5f, 9.15f));
            Assert.AreEqual("fountain", s.CurrentSpot()?.kind);
            orbit.Snap();
            var ray = pool.transform.position - camera.transform.position;
            var dome = GameObject.Find("C04_bld_lab").GetComponentsInChildren<Renderer>()
                .Where(r => r.name != "contact shadow");
            Assert.IsFalse(dome.Any(r => r.bounds.IntersectRay(new Ray(camera.transform.position, ray.normalized),
                out float d) && d < ray.magnitude), "圆顶占住了镜头到水池的视线");
            Frame("town_street_plaza", pool.transform.position);
            yield return WalkTo(HomeIslandLayout.TileToWorld(14.4f, 9.15f));
            yield return WalkTo(HomeIslandLayout.TileToWorld(11.1f, 9.45f));
            yield return WalkTo(HomeIslandLayout.TileToWorld(granny.sx + .35f, granny.sy + .32f));
            orbit.Snap();
            Frame("town_street_store", HomeIslandLayout.TileToWorld(granny.sx, granny.sy - 1) + Vector3.up);
            yield return WalkTo(HomeIslandLayout.TileToWorld(granny.sx + 1.1f, granny.sy - .05f));
            Assert.AreEqual("basket", s.CurrentSpot()?.kind);
            var board = town.MapSpots().Single(p => p.kind == "notice");
            Assert.AreSame(board, town.CurrentSpot(board.pos + Vector3.back * .55f));
            Assert.AreEqual("works", town.Act(board));
        }
        finally { Lingmu.Player.PlayerMover.Stick = Vector2.zero; ui.enabled = true; }
    }

    [UnityTest] public IEnumerator P11_家园土堆能挖一次_睡醒换新()
    {
        GameSession.UseState(SaveRules.NewGameState(1, starter: "fox"));
        yield return Load("HomeIsland");
        var g = GameSession.I; g.timeScale = 0;
        var home = (HomeArea)g.Area; var l = home.Layout; var shape = IslandShape.Home(l);
        Spot spot = null;
        foreach (int tile in g.S.digTiles)
        {
            int x = tile % HomeIslandLayout.Cols, y = tile / HomeIslandLayout.Cols;
            var at = HomeIslandLayout.TileToWorld(x, y); var cell = new Vector2Int(x, y);
            Assert.IsTrue(home.walk.IsFree(x, y) && home.CanStand(at));
            Assert.IsFalse(shape.field.Value.Contains(cell) || shape.levelGround.Any(r => r.Contains(cell)));
            Assert.Greater(shape.PathClearance(new Vector2(at.x, -at.z)), .5f);
            Stand(at);
            spot = g.CurrentSpot(); Assert.AreEqual("dig", spot?.kind);
        }
        Assert.NotNull(spot);
        var side = spot.pos + Vector3.right * .65f;
        if (home.CanStand(side) && home.CurrentSpot(side) == spot) Stand(side);
        var (_, tileId) = ((int, int))spot.data;
        var glint = home.transform.Find("glint mound " + tileId).GetComponentInChildren<ParticleSystem>();
        yield return new WaitForSeconds(.65f);
        for (int i = 0; i < 120 && glint.particleCount == 0; i++) yield return null;
        Assert.Greater(glint.particleCount, 0); Shot("home_dig_glint");
        int before = g.S.inventory.Sum(it => it.count), count = g.S.digTiles.Count;
        g.Act(spot); int after = g.S.inventory.Sum(it => it.count);
        Assert.Greater(after, before); Assert.AreEqual(count - 1, g.S.digTiles.Count);
        g.Act(spot); Assert.AreEqual(after, g.S.inventory.Sum(it => it.count));
        Assert.AreNotSame(spot, g.CurrentSpot());
        g.EndDay(true);
        Assert.AreEqual(g.S.day, g.S.digSpotsDay); int tomorrow = g.S.digTiles.Count;
        Assert.That(tomorrow, Is.InRange(2, 3));
        g.Act(spot); Assert.AreEqual(tomorrow, g.S.digTiles.Count);
    }

    [UnityTest] public IEnumerator P11_浇水与隔夜的土色()
    {
        var st = SaveRules.NewGameState(1, starter: "fox"); var f = HomeIslandLayout.Generate().FarmRect;
        string dry = Farm.PlotKey(f.x + 1, f.y + 1), wet = Farm.PlotKey(f.x + 2, f.y + 1);
        foreach (string key in new[] { dry, wet })
        {
            Assert.IsTrue(Farm.Till(st, key).ok); Assert.IsTrue(Farm.Plant(st, key, "item_seed_carrot").ok);
        }
        GameSession.UseState(st); yield return Load("HomeIsland");
        var g = GameSession.I; g.timeScale = 0;
        Stand(HomeIslandLayout.TileToWorld(f.x + 2, f.y + 1));
        Assert.AreEqual("浇水", g.CurrentSpot()?.verb); g.Act(g.CurrentSpot());
        Stand(HomeIslandLayout.TileToWorld(f.x + 1.5f, f.y + 2.6f));
        yield return new WaitForSeconds(.8f);
        var field = Object.FindAnyObjectByType<FarmField>().transform;
        var d = field.Find("plot " + dry + "/soil").GetComponent<MeshRenderer>();
        var w = field.Find("plot " + wet + "/soil").GetComponent<MeshRenderer>();
        // 12-13 (QV merge review): QV-G lifted wet soil from near-black to 72–80 % of dry (linear), rim darker than centre. 建议
        foreach (var m in w.sharedMaterials)
            Assert.That(m.GetColor("_BaseColor").linear.grayscale / d.sharedMaterial.GetColor("_BaseColor").linear.grayscale, Is.InRange(.70f, .82f));
        Assert.That(w.sharedMaterial.GetFloat("_Smoothness"), Is.InRange(.28f, .40f));
        Shot("home_wet_soil");
        g.EndDay(true); yield return new WaitForSeconds(.35f);
        Assert.IsFalse(Farm.PlotOf(g.S, wet).watered); Assert.AreSame(d.sharedMaterial, w.sharedMaterial, "晴天早晨恢复干土");
    }

    [UnityTest] public IEnumerator ChapterOne_FlagThenBridge()
    {
        var s = SaveRules.NewGameState(1, starter: "fox");
        Travel.GoTown(s);
        Assert.IsTrue(Town.Accept(s, "ali_wood").ok);
        Travel.LeaveTown(s);
        GameSession.UseState(s);
        yield return Load("HomeIsland");
        var g = GameSession.I; g.timeScale = 0;
        var dock = ((HomeArea)g.Area).Layout.DockTile;
        Stand(HomeIslandLayout.TileToWorld(dock.x, dock.y) + Vector3.back * .3f);
        var mover = g.player.GetComponent<Lingmu.Player.PlayerMover>();
        mover.FaceTowards(g.player.position + Vector3.back, true);
        Assert.AreEqual("fish", g.CurrentSpot()?.kind);
        mover.FaceTowards(g.player.position + Vector3.right, true);
        var mark = g.CurrentSpot();
        Assert.AreEqual("look", mark?.kind);
        g.Act(mark);
        Assert.AreEqual("dock", g.CurrentSpot()?.kind);
        Assert.AreEqual(1, Town.QuestStep(GameSession.Store.Load().state, "ali_wood"));
        Travel.GoTown(g.S);
        Assert.IsTrue(Town.Complete(g.S, "ali_wood").ok);
        Assert.IsFalse(Town.Complete(g.S, "ali_wood").ok);
        foreach (var kv in Progress.BridgeCost.items) Inventory.AddItem(g.S.inventory, kv.Key, kv.Value);
        g.S.clover = Progress.BridgeCost.clover;
        var ui = Object.FindAnyObjectByType<GameUI>();
        ui.Open("repair"); yield return Frames(3);
        Click("开工"); yield return Frames(2);
        Assert.IsTrue(g.S.world.bridge);
        Assert.IsTrue(GameSession.Store.Load().state.world.bridge);
    }

    [UnityTest] public IEnumerator ChapterOne_PagesAndPurchases()
    {
        GameSession.UseState(SaveRules.NewGameState(1, starter: "fox"));
        yield return Load("HomeIsland");
        var g = GameSession.I; g.timeScale = 0;
        var s = g.S;
        var ui = Object.FindAnyObjectByType<GameUI>();
        var pet = s.Pet(s.party[0]);
        Button[] Keys() => ui.GetComponentsInChildren<Button>().Where(b => b.isActiveAndEnabled && b.interactable).ToArray();
        void Tap(string prefix)
        {
            var btn = Keys().FirstOrDefault(b => b.name.StartsWith(prefix));
            Assert.IsNotNull(btn, "缺少可点击控件 " + prefix);
            btn.onClick.Invoke();
        }
        void Visible(string text)
        {
            Assert.IsTrue(ui.GetComponentsInChildren<TMPro.TMP_Text>().Any(t => t.text.Contains(text)), text);
        }
        void Primary()
        {
            Assert.AreEqual(1, Keys().Count(b => b.image && b.image.sprite == UiKit.BtnYellow), "每页只突出一个主操作");
        }
        ui.Open("dock"); yield return Frames(4);
        Visible(ExpeditionWind.Today(s).name); Visible(ExpeditionWind.Today(s).desc);
        Primary(); Shot("ch1_wind"); ui.Close();
        s.inventory.Clear();
        Growth.DexCatch(s, pet);
        string shard = Growth.Shard(pet.species);
        s.storage = new System.Collections.Generic.List<ItemStack> { new ItemStack(shard, 1) };
        ui.Open("dex"); yield return Frames(3);
        Tap("button 研究"); yield return Frames(3);
        Primary(); Visible("初见留影"); Visible("生态记录"); Shot("ch1_research");
        var claim = Keys().First(b => b.name == "button 领取");
        claim.onClick.Invoke(); claim.onClick.Invoke();
        yield return Frames(3);
        Visible("已领取"); Assert.AreEqual(2, Inventory.CountOf(s.storage, shard));
        Tap("button 返回图鉴"); yield return Frames(2); ui.Close();
        Inventory.AddItem(s.inventory, shard);
        ui.Open("craft"); yield return Frames(3);
        Tap("recipe shard_fire"); yield return Frames(4);
        foreach (var recipe in GameData.PetRecipes)
        {
            Assert.IsTrue(UiKit.Icon(recipe.@out), recipe.@out);
            foreach (string id in recipe.cost.Keys) Assert.IsTrue(UiKit.Icon(id), id);
        }
        Visible("火之石碎片"); Visible("先用背包"); Visible("有 3"); Primary(); Shot("ch1_shards");
        Tap("button 制作 1 次"); yield return Frames(3);
        Assert.AreEqual(1, Inventory.CountOf(s.inventory, GameData.Recipe("shard_fire").@out));
        Assert.AreEqual(0, Inventory.CountOf(s.storage, shard));
        ui.Close();
        var treat = GameData.Recipe("treat_fire");
        foreach (var kv in treat.cost) Inventory.AddItem(s.storage, kv.Key, kv.Value);
        s.clover = treat.fee;
        ui.Open("craft"); yield return Frames(3); Tap("recipe treat_fire"); yield return Frames(4);
        Assert.IsTrue(ui.GetComponentsInChildren<Image>().Any(i => i.name == "element" && i.sprite == UiKit.Kit("el_fire")));
        Visible($"手续费 {treat.fee}"); Primary(); Shot("ch1_treat");
        Tap("button 制作 1 次"); yield return Frames(2);
        Assert.AreEqual(0, s.clover);
        Assert.AreEqual(1, Inventory.CountOf(s.inventory, treat.@out));
        var saved = GameSession.Store.Load().state;
        Assert.AreEqual(0, saved.clover);
        Assert.AreEqual(1, Inventory.CountOf(saved.inventory, treat.@out)); ui.Close();
        Inventory.AddItem(s.inventory, "item_berry");
        Inventory.AddItem(s.inventory, "item_treat_water");
        ui.OpenParty("care", pet.uid); yield return Frames(3); Tap("button 换食物"); yield return Frames(3);
        Visible("同系"); Visible("好感 +10"); Primary(); Shot("ch1_feed");
        Tap("button 喂食"); yield return Frames(3);
        Assert.AreEqual(0, Inventory.CountOf(s.inventory, treat.@out));
        saved = GameSession.Store.Load().state;
        Assert.AreEqual(0, Inventory.CountOf(saved.inventory, treat.@out));
        Assert.AreEqual(s.day, saved.Pet(pet.uid).fedDay);
        Assert.AreEqual(1, Inventory.CountOf(s.inventory, "item_berry"));
        Assert.AreEqual(1, Inventory.CountOf(s.inventory, "item_treat_water")); ui.Close();
        foreach (var kv in Progress.ExpandCost.items) Inventory.AddItem(s.inventory, kv.Key, kv.Value);
        s.clover = Progress.ExpansionKitCost.clover;
        ui.Open("expand"); yield return Frames(4);
        Visible("南瓜种子"); Primary(); Shot("ch1_expand");
        Tap("button 扩建含种子"); yield return Frames(2);
        Assert.IsTrue(s.world.expanded); Assert.AreEqual(0, s.clover);
        Assert.AreEqual(Progress.ExpansionSeeds, Inventory.CountOf(s.inventory, GameData.Crops["pumpkin"].seed));
        ui.Close();
        s.clover = Comfort.FitPrice;
        foreach (string id in new[] { "item_furn_table", "item_furn_chair" })
            House.Of(s).items.Add(new HouseItem { id = id, x = id == "item_furn_table" ? 0 : 3, y = 4 });
        ui.Open("works"); yield return Frames(4);
        Visible("早餐角"); Visible("共读角"); Primary();
        var list = ui.GetComponentsInChildren<ScrollRect>().First(x => x.content && x.content.name == "content");
        list.verticalNormalizedPosition = 0; yield return Frames(2); Shot("ch1_comfort");
        Tap("button 订做"); yield return Frames(3);
        Assert.IsTrue(Comfort.Fitted(s, "breakfast")); Assert.AreEqual(0, s.clover);
        Assert.IsTrue(Comfort.Fitted(GameSession.Store.Load().state, "breakfast"));
        ui.Close();
    }

    [UnityTest] public IEnumerator P11_码头按站位与朝向选按钮()
    {
        GameSession.UseState(SaveRules.NewGameState(1, starter: "fox"));
        yield return Load("HomeIsland");
        var g = GameSession.I; g.timeScale = 0;
        var home = (HomeArea)g.Area; var tile = home.Layout.DockTile;
        var centre = HomeIslandLayout.TileToWorld(tile.x, tile.y);
        for (int y = 0; y < home.walk.Rows; y++) for (int x = 0; x < home.walk.Cols; x++)
        {
            bool deck = x == tile.x && y > tile.y && y <= tile.y + 3;
            Assert.AreEqual(home.Layout.IsLand(x, y) || deck, home.walk.IsLand(x, y));
        }
        Assert.IsFalse(home.walk.IsFree(home.Layout.Tent.x, home.Layout.Tent.y));
        var mover = g.player.GetComponent<Lingmu.Player.PlayerMover>();
        void Face(Vector3 direction) => mover.FaceTowards(g.player.position + direction, true);
        Stand(centre + Vector3.back * .3f); Face(Vector3.back);
        Assert.AreEqual("fish", g.CurrentSpot()?.kind); StringAssert.Contains("登艇", g.CurrentSpot().label);
        Face(Vector3.right);
        Assert.AreEqual("dock", g.CurrentSpot()?.kind); StringAssert.Contains("钓鱼", g.CurrentSpot().label);
        Assert.IsTrue(home.MapSpots().Any(s => s.kind == "fish"), "转向艇时钓点仍是次要标签");
        var diagonal = Vector3.right + Vector3.back;
        Stand(centre + new Vector3(-.22f, 0, -.3f)); Face(diagonal); Assert.AreEqual("fish", g.CurrentSpot()?.kind);
        Stand(centre + new Vector3(.22f, 0, -.02f)); Face(diagonal); Assert.AreEqual("dock", g.CurrentSpot()?.kind);
        Stand(centre + Vector3.forward * .35f); Face(Vector3.back);
        Assert.AreEqual("dock", g.CurrentSpot()?.kind, "栈桥内侧朝南仍然登艇");
        for (float depth = .4f; depth <= 3.2f; depth += .2f)
            Assert.IsTrue(home.CanStand(centre + depth * Vector3.back), "木板应连续可走 " + depth);
        Stand(centre + Vector3.back * 1.8f); Face(Vector3.back);
        Assert.AreEqual("dock", g.CurrentSpot()?.kind, "中段只登艇");
        Stand(centre + Vector3.back * 3.1f); Face(Vector3.back);
        Assert.AreEqual("fish", g.CurrentSpot()?.kind, "栈桥外端朝海能抛竿");
        var cast = (Vector3)g.CurrentSpot().data; Assert.Less(cast.z, g.player.position.z);
        Face(Vector3.right);
        var board = g.CurrentSpot(); Assert.AreEqual("dock", board?.kind);
        Assert.IsTrue(home.MapSpots().Any(s => s.kind == "fish" && s.pos.z < board.pos.z));
        yield return new WaitForSeconds(.75f);
        var captions = Object.FindAnyObjectByType<GameUI>().GetComponentsInChildren<TMPro.TMP_Text>()
            .Where(t => t.GetComponentsInParent<CanvasGroup>().All(group => group.alpha > .1f)).Select(t => t.text).ToArray();
        Assert.IsTrue(captions.Any(t => t.Contains("登艇")) && captions.Any(t => t.Contains("钓鱼")), "主操作和备选方向同时可见");
        Shot("home_pier_choice");
        Assert.AreEqual("dock", g.Act(board));
        Face(Vector3.back); Assert.IsNull(g.Act(board), "转身后旧登艇按钮不能打开面板");
    }

    [UnityTest] public IEnumerator 敲石_镐头停在石面附近()
    {
        GameSession.UseState(SaveRules.NewGameState(1, starter: "fox"));
        yield return Load("HomeIsland");
        var g = GameSession.I;
        Inventory.AddItem(g.S.inventory, "item_pickaxe", 1, 99);
        Spot stone = null;
        foreach (Transform t in GameObject.Find("Props").transform)
        {
            if (!t.GetComponent<RockView>()) continue;
            Stand(t.position + Vector3.back * .95f);
            var spot = g.CurrentSpot();
            if (spot?.kind == "wild" && spot.key.StartsWith("rock:")) { stone = spot; break; }
        }
        Assert.IsNotNull(stone);
        var mover = g.player.GetComponent<Lingmu.Player.PlayerMover>();
        var surface = ModelLibrary.Bounds(g.Area.ViewOf(stone));
        var prior = Time.captureDeltaTime;
        try
        {
            Time.captureDeltaTime = 1f / 30;
            Camera.main.GetComponent<Lingmu.Player.OrbitCamera>().Snap();
            yield return Frames(19);
            g.Act(stone);
            yield return Frames(13);
            for (int i = 0; i < 4; i++)
            {
                Assert.IsTrue(mover.TryWorkingTip(out var tip));
                Assert.GreaterOrEqual(tip.y, surface.max.y - .09f, "镐头不应没入石块");
                Assert.Less(surface.SqrDistance(tip), .20f * .20f, "落镐时靠近石面");
                yield return null;
            }
            Assert.AreEqual(1, HomeWild.HitsSoFar(g.S, stone.key));
        }
        finally { Time.captureDeltaTime = prior; }
    }

    [UnityTest] public IEnumerator 砍树_最后一斧到倒地都能看到树()
    {
        GameSession.UseState(SaveRules.NewGameState(1, starter: "fox"));
        yield return Load("HomeIsland");
        var g = GameSession.I;
        Inventory.AddItem(g.S.inventory, "item_axe", 1, 99);
        Spot tree = null;
        foreach (Transform t in GameObject.Find("Props").transform)
        {
            if (!t.name.StartsWith("C38-C40_tree_round")) continue;
            Stand(t.position + Vector3.back * .95f);
            var spot = g.CurrentSpot();
            if (spot?.kind == "wild" && spot.key.StartsWith("tree:")) { tree = spot; break; }
        }
        Assert.IsNotNull(tree);
        var target = g.Area.ViewOf(tree);
        var crown = target.GetComponentsInChildren<Renderer>().First(r => r.name == "crown");
        var orbit = Camera.main.GetComponent<Lingmu.Player.OrbitCamera>();
        orbit.distance = 4.6f; orbit.pitch = .25f; orbit.yaw = .95f; orbit.Snap();
        var prior = Time.captureDeltaTime;
        try
        {
            Time.captureDeltaTime = 1f / 30;
            yield return Frames(14);
            int stock = Inventory.CountOf(g.S.inventory, "item_wood");
            for (int i = 0; i < HomeWild.TreeHits - 1; i++) { g.Act(tree); yield return Frames(22); }
            g.Act(tree);
            Assert.IsNull(g.Area.ViewOf(tree));
            for (int i = 0; i < 35; ++i)
            {
                yield return null;
                Assert.IsTrue(target.activeSelf && crown.enabled && !crown.forceRenderingOff, $"最后一斧第 {i} 帧");
            }
            Assert.AreEqual(stock + 4, Inventory.CountOf(g.S.inventory, "item_wood"));
            yield return Frames(25);
            Assert.IsFalse(target.activeSelf);
        }
        finally { Time.captureDeltaTime = prior; }
    }

    [UnityTest] public IEnumerator 进化跳过与触物反馈()
    {
        GameSession.UseState(SaveRules.NewGameState(1, starter: "fox"));
        yield return Load("HomeIsland");
        var ui = Object.FindAnyObjectByType<GameUI>();
        var g = GameSession.I;
        var prior = Time.captureDeltaTime;
        try
        {
            Time.captureDeltaTime = 1f / 30;
            var spot = g.player.position + new Vector3(-1.60f, .47f, -1.55f);
            GameplayFx.Chop(spot, Vector3.forward);
            yield return Frames(3);
            var layer = g.transform.Find("gameplay effects").GetComponent<MeshRenderer>();
            Assert.IsTrue(layer.enabled);
            Assert.AreEqual("GalePowder", layer.sharedMaterial.GetTexture("_Powder").name);
            Shot("life_wood");
            yield return Frames(18);
            Assert.IsFalse(layer.enabled);
            GameplayFx.Mine(spot, Vector3.right, true);
            yield return Frames(3);
            Assert.IsTrue(layer.enabled);
            Shot("life_ore");
            yield return Frames(18);
            Assert.IsFalse(layer.enabled);
            int callbacks = 0;
            foreach (var def in GameData.Pets)
            {
                var pet = PetMath.CreateStarter(def.id, 12, "skip");
                pet.evolved = true;
                EvolveCeremony.Play(ui.transform, pet, () => callbacks++);
                yield return Frames(3);
                var show = ui.GetComponentInChildren<EvolveCeremony>();
                Assert.IsTrue(show);
                Assert.IsTrue(show.Film && Object.FindAnyObjectByType<EvolutionStage>(), "演出有自己的舞台");
                int before = callbacks;
                if (def.id == "pup")
                {
                    yield return Frames(50);
                    Shot("life_pup");
                }
                show.OnPointerClick(null);
                Assert.AreEqual(before + 1, callbacks, "跳过时同一帧交接，不闪回养成菜单");
                Assert.IsFalse(show.gameObject.activeSelf);
                show.OnPointerClick(null);
                yield return Frames(2);
                Assert.AreEqual(before + 1, callbacks);
                Assert.IsFalse(show); Assert.IsFalse(Object.FindAnyObjectByType<EvolutionStage>(), "舞台收起来了");
            }
        }
        finally { Time.captureDeltaTime = prior; }
    }

    [UnityTest] public IEnumerator 伙伴互动与进化演出()
    {
        var st = SaveRules.NewGameState(1, starter: "fox");
        var pet = st.Pet(st.party[0]);
        pet.level = PetMath.EvolveLevel; pet.affection = PetMath.EvolveAffection;
        string stone = GameData.Species(pet.species).evolution.stone;
        Inventory.AddItem(st.inventory, stone, 1);
        int stock = Inventory.CountOf(st.inventory, stone);
        GameSession.UseState(st); yield return Load("HomeIsland");
        var g = GameSession.I; g.timeScale = 0;
        var lead = g.GetComponent<LeadPetFollower>().Actor;
        var ui = Object.FindAnyObjectByType<GameUI>();
        var prior = Time.captureDeltaTime;
        try
        {
            Time.captureDeltaTime = 1f / 30;
            yield return Frames(8);
            lead.Love();
            Assert.AreEqual("heart", PropFx.Ink("heart").GetTexture("_BaseMap").name);      // 12-24: the same heart as on the pages
            yield return Frames(10); Shot("life_love");
            yield return Frames(12); Shot("life_love_end");
            ui.OpenParty("growth", pet.uid);
            yield return Frames(13); Shot("life_growth");
            Assert.IsTrue(Growth.EvolveCheck(g.S, pet.uid).ok);
            Click("进化");
            yield return Frames(2);
            var show = ui.GetComponentInChildren<EvolveCeremony>();
            Assert.IsTrue(show);
            Assert.IsTrue(pet.evolved);
            // 12-23 (Claude): the show in the round (World/EvolutionStage): lit up, wrapped, burst, landed, then its own card
            int told = 2; var stage = Object.FindAnyObjectByType<EvolutionStage>(); Assert.IsTrue(stage);
            foreach (float s in new[] { .8f, 2.0f, 3.3f, 4.8f, 5.3f, 6.0f })
            {
                int frame = Mathf.RoundToInt(s * 30); yield return Frames(frame - told); told = frame;
                Assert.IsTrue(show && show.Film); Assert.IsFalse(show.Card, "演完才给结果"); Shot($"life_evo_{frame:000}");
            }
            yield return Frames(24);
            Assert.IsTrue(show.Card); Shot("life_result");
            Assert.AreEqual(stock - 1, Inventory.CountOf(g.S.inventory, stone));
            Click("继续"); yield return Frames(15);
            Assert.IsFalse(show); Assert.IsFalse(Object.FindAnyObjectByType<EvolutionStage>());
            Assert.IsTrue(ui.transform.Find("modal/panel safe area/panel"), "回到培养页"); Assert.AreEqual(stock - 1, Inventory.CountOf(g.S.inventory, stone));
        }
        finally { Time.captureDeltaTime = prior; }
    }

    [UnityTest] public IEnumerator P11_队内队外伙伴白天散步_夜里围火睡()
    {
        var st = SaveRules.NewGameState(1, starter: "fox");
        var mate = PetMath.CreateStarter("acorn", 4, "pet-acorn");
        var resident = PetMath.CreateStarter("pup", 4, "pet-pup");
        resident.job = true;
        st.pets.Add(mate); st.pets.Add(resident); st.party.Add(mate.uid);
        GameSession.UseState(st); yield return Load("HomeIsland");
        var g = GameSession.I; g.timeScale = 0;
        var home = (HomeArea)g.Area; var l = home.Layout;
        var tent = HomeIslandLayout.TileToWorld(l.Tent.x, l.Tent.y);
        var bowl = IslandShape.HomeBowlCentre(l); var bowlAt = new Vector3(bowl.x, 0, -bowl.y);
        var fire = HomeIslandLayout.TileToWorld(l.Campfire.x, l.Campfire.y);
        CompanionActor[] Yard() => home.GetComponentsInChildren<CompanionActor>().Where(a => a.Uid != st.party[0]).ToArray();
        var yard = Yard();
        CollectionAssert.AreEquivalent(new[] { mate.uid, resident.uid }, yard.Select(a => a.Uid));
        var initial = yard.Select(a => a.transform.position).ToArray();
        foreach (var at in initial)
            Assert.Less(Mathf.Min(Vector3.Distance(at, tent), Vector3.Distance(at, bowlAt)), 3.5f);
        Stand(Vector3.Lerp(tent, bowlAt, .55f) + Vector3.back * 2.1f);
        float until = Time.time + 8f;
        while (Time.time < until && !yard.Select((a, j) => (a.transform.position - initial[j]).sqrMagnitude > .04f).All(x => x))
            yield return null;
        for (int i = 0; i < yard.Length; i++) Assert.Greater((yard[i].transform.position - initial[i]).sqrMagnitude, .04f);
        Shot("home_pets_roam");
        st.clock = 21 * 60; g.ApplyLight();
        until = Time.time + 40f;
        while (Time.time < until && yard.Any(a => !a.Asleep)) yield return null;
        foreach (var a in yard)
        {
            Assert.IsTrue(a.Asleep); Assert.Less(Vector3.Distance(a.transform.position, fire), 2.7f);
            Assert.IsTrue(home.CanStand(a.transform.position));
        }
        st.party.Reverse(); st.clock = 8 * 60; g.AfterAction(); yield return new WaitForSeconds(.8f);
        CollectionAssert.AreEquivalent(st.pets.Select(p => p.uid), home.GetComponentsInChildren<CompanionActor>().Select(a => a.Uid));
        Assert.IsTrue(Yard().All(a => !a.Asleep), "早上起身，换领队没有重影");
    }

    [UnityTest] public IEnumerator P11_小屋迎新与窝旁落座()
    {
        GameSession.UseState(SaveRules.NewGameState(1, starter: "fox"));
        yield return Load("HomeIsland"); GameSession.I.GoTo("house"); yield return WaitArea("house");
        var g = GameSession.I; g.timeScale = 0; var room = (HouseArea)g.Area;
        Assert.AreEqual(6, House.Of(g.S).items.Count);
        yield return new WaitForSeconds(.4f); yield return CottageShot("house_welcome_v2");
        Inventory.AddItem(g.S.inventory, "item_furn_petbed");
        Assert.IsTrue(House.Place(g.S, "item_furn_petbed", 5, 4).ok); room.Refresh();
        var bed = StandBy(room, "petbed");
        var side = Vector3.ProjectOnPlane(g.player.position - bed.pos, Vector3.up).normalized;
        g.Act(bed); var lead = g.GetComponent<LeadPetFollower>();
        float until = Time.time + 5f;
        while (Time.time < until && !lead.Actor.Asleep) yield return null;
        Assert.IsTrue(lead.Actor.Asleep);
        var offset = Vector3.ProjectOnPlane(g.player.position - bed.pos, Vector3.up);
        Assert.That(offset.magnitude, Is.EqualTo(.72f).Within(.04f));
        Assert.Greater(Vector3.Dot(offset.normalized, side), .95f);
        Assert.Less(Vector3.ProjectOnPlane(lead.Actor.transform.position - bed.pos, Vector3.up).magnitude, .04f);
        Assert.IsTrue(room.CanStand(g.player.position));
        yield return new WaitForSeconds(.6f); yield return CottageShot("house_petbed_sit_v2");
    }

    [UnityTest] public IEnumerator 四张名牌只取最近三张_锚点被挡时整张消失()
    {
        GameSession.UseState(SaveRules.NewGameState(starter: "fox")); yield return Load("HomeIsland");
        var s = GameSession.I;
        var ui = Object.FindAnyObjectByType<GameUI>();
        var orbit = Camera.main.GetComponent<Lingmu.Player.OrbitCamera>();
        var root = new GameObject("label visibility test");
        try
        {
            s.player.GetComponent<Lingmu.Player.PlayerMover>().enabled = false;
            Stand(new Vector3(-32, 0, -32)); orbit.yaw = 0; orbit.groundMask = 0; orbit.Snap();
            var offsets = new[] { new Vector3(-1, 0, 1), new Vector3(1, 0, 2), new Vector3(-2, 0, 3), new Vector3(2, 0, 4) };
            string[] names = { "最近", "第二", "第三", "第四" };
            var tags = new WorldTag[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                var actor = new GameObject(names[i]).transform;
                actor.SetParent(root.transform); actor.position = s.player.position + offsets[i];
                tags[i] = WorldTag.Create(actor, names[i], 1.4f, UiKit.WoodDark);
            }
            // The lead pet follows the hero with its own name tag; keep only this test's four tags in play.
            foreach (var other in Object.FindObjectsByType<WorldTag>(FindObjectsSortMode.None))
                if (!other.transform.IsChildOf(root.transform)) other.enabled = false;
            // ... and its "pet me" prompt would take the active slot, so mark today's care as done.
            foreach (var pet in s.S.pets) { pet.pettedDay = s.S.day; pet.fedDay = s.S.day; }
            var layer = ui.transform.Find("safe area/hud/world labels");
            string[] Visible() => layer.GetComponentsInChildren<CanvasGroup>().Where(g => g.alpha > .01f)
                .Select(g => g.GetComponentInChildren<TMPro.TMP_Text>().text).ToArray();
            yield return new WaitForSeconds(.8f);
            CollectionAssert.AreEquivalent(names.Take(3).ToArray(), Visible());
            var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.transform.SetParent(root.transform);
            block.transform.position = Vector3.Lerp(orbit.transform.position, tags[0].transform.position, .72f);
            block.transform.localScale = Vector3.one * 1.1f;
            Physics.SyncTransforms(); yield return Frames(2);
            Assert.IsFalse(Visible().Contains(names[0]));
            Assert.IsTrue(tags[0].GetComponentsInChildren<Renderer>(true).All(r => r.forceRenderingOff));
            block.SetActive(false);
            for (float until = Time.unscaledTime + .6f; Time.unscaledTime < until;)
            { yield return null; Assert.LessOrEqual(Visible().Length, 3); }
            CollectionAssert.AreEquivalent(names.Take(3).ToArray(), Visible());
        }
        finally { Object.Destroy(root); }
    }

    [UnityTest] public IEnumerator 飞艇挡人渐隐_移开后还原()
    {
        var state = SaveRules.NewGameState(starter: "fox");
        Travel.Depart(state, "new"); GameSession.UseState(state); yield return Load("Expedition");
        var s = GameSession.I; var orbit = Camera.main.GetComponent<Lingmu.Player.OrbitCamera>();
        var hull = GameObject.Find("airship").GetComponentsInChildren<Renderer>()
            .OrderByDescending(r => r.bounds.size.sqrMagnitude).First();
        var at = hull.bounds.center;
        Stand(at - Vector3.right * 5.5f);
        s.player.GetComponent<Lingmu.Player.PlayerMover>().enabled = false;
        orbit.groundMask = 0; orbit.distance = 8; orbit.yaw = Mathf.PI / 2;
        orbit.pitch = Mathf.Atan2(at.y - orbit.lookHeight, 5.5f);
        orbit.Snap(); yield return new WaitForSeconds(1.5f);
        Assert.IsTrue(orbit.HidesAnchor(at + Vector3.left * 2));
        // 12-23 (Claude): the ship of the prop kit thins out in dots; what is left of it is _Fade, not the alpha of its tint
        float Left() => hull.sharedMaterial.IsKeywordEnabled("_FADE") ? hull.sharedMaterial.GetFloat("_Fade") : 1;
        Assert.That(Left(), Is.EqualTo(.26f).Within(.035f));
        orbit.yaw = -Mathf.PI / 2; orbit.Snap(); yield return new WaitForSeconds(.8f);
        Assert.That(Left(), Is.GreaterThan(.96f));
    }

    // 12-23 (Claude): the trees of the prop kit lost the window the old crowns had, and the hero chopped unseen behind the leaves.
    [UnityTest] public IEnumerator 树在主角前面开窗_成熟作物会闪光()
    {
        GameSession.ForgetState(); var s = SaveRules.NewGameState(1, starter: "fox"); var f = HomeIslandLayout.Generate().FarmRect; var crop = GameData.CropIds[0];
        Farm.Of(s).plots[Farm.PlotKey(f.x, f.y)] = new FarmPlot { tilled = true, crop = crop, days = GameData.Crops[crop].days };
        Farm.Of(s).plots[Farm.PlotKey(f.x + 1, f.y)] = new FarmPlot { tilled = true, crop = crop, days = 0 };
        GameSession.UseState(s); yield return Load("HomeIsland"); yield return new WaitForSeconds(.6f);
        var crowns = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Where(r => r.name == "crown" && r.sharedMaterial.shader.name == "Lingmu/Kit Paint").ToList();
        Assert.IsNotEmpty(crowns); Assert.IsTrue(crowns.All(r => r.sharedMaterial.GetFloat("_Opens") > .5f));
        Assert.That(Shader.GetGlobalVector("_LingmuHeroView").w, Is.GreaterThan(0));
        Assert.That(FarmField.RipeAt.Count, Is.EqualTo(1));
    }

    // 12-25 (Claude): three at a time: sown with the copper hoe, picked with bare hands
    [UnityTest] public IEnumerator 农田_铜锄头播一排_成熟的一把收三棵()
    {
        GameSession.ForgetState(); var st = SaveRules.NewGameState(1, starter: "fox"); var f = HomeIslandLayout.Generate().FarmRect;
        var row = Enumerable.Range(0, 3).Select(i => Farm.PlotKey(f.x + i, f.y + 1)).ToArray(); var carrot = GameData.Crops["carrot"];
        void Bed(GameState s, bool ripe) { foreach (var k in row) Farm.Of(s).plots[k] = new FarmPlot { tilled = true, crop = ripe ? "carrot" : null, days = ripe ? carrot.days : 0 }; }
        int Sown(GameState s) => row.Count(k => Farm.PlotOf(s, k).crop != null);
        Bed(st, false); Inventory.AddItem(st.inventory, carrot.seed, 8); GameSession.UseState(st); yield return Load("HomeIsland"); yield return Frames(2);
        var g = GameSession.I; Stand(HomeIslandLayout.TileToWorld(f.x + 1, f.y + 1)); yield return null;
        Assert.AreEqual("播种", g.CurrentSpot()?.verb); g.Act(g.CurrentSpot()); Assert.AreEqual(1, Sown(g.S), "普通锄头：一次一格");
        Bed(g.S, false); g.S.toolUps = new System.Collections.Generic.List<string> { "hoe" }; yield return new WaitForSeconds(1.2f);
        int seeds = Inventory.CountOf(g.S.inventory, carrot.seed); g.Act(g.CurrentSpot()); Assert.AreEqual(3, Sown(g.S), "铜锄头：一排三格"); Assert.AreEqual(seeds - 3, Inventory.CountOf(g.S.inventory, carrot.seed));
        Bed(g.S, true); g.S.toolUps = null; yield return new WaitForSeconds(1.2f); Assert.AreEqual("收获", g.CurrentSpot()?.verb);
        int had = Inventory.CountOf(g.S.inventory, carrot.crop); g.Act(g.CurrentSpot()); yield return new WaitForSeconds(.45f); Shot("harvest_row");
        Assert.AreEqual(had + 3, Inventory.CountOf(g.S.inventory, carrot.crop), "一把收三棵"); Assert.AreEqual(0, Sown(g.S)); Assert.IsTrue(row.All(k => Farm.PlotOf(g.S, k).tilled));
    }

    // 12-23 (Claude): the ship leaves its berth with the traveller aboard, and the trip is the one GoTo makes.
    [UnityTest] public IEnumerator 登船起飞_主角上船_到家后存档正确()
    {
        GameSession.ForgetState(); var state = SaveRules.NewGameState(1, starter: "fox"); Travel.Depart(state, "new"); state.flags.trips = 2; GameSession.UseState(state);
        yield return Load("Expedition"); var g = GameSession.I; Stand(g.Area.FindPlace("airship", g.player.position).Value); yield return new WaitForSeconds(.4f);
        var ship = Object.FindAnyObjectByType<AirshipMooring>(); var berth = ship.transform.position; var mover = g.player.GetComponent<Lingmu.Player.PlayerMover>(); var stood = g.player.position;
        g.Sail("home"); yield return new WaitForSeconds(.7f); Shot("sail_1"); yield return new WaitForSeconds(1.2f); Shot("sail_2");
        Assert.That(ship.transform.position.y - berth.y, Is.GreaterThan(.6f)); Assert.IsTrue(mover.model.IsChildOf(ship.transform));
        Assert.That(Vector3.Distance(g.player.position, stood), Is.LessThan(.01f), "存档用的位置还在码头");
        var seen = Camera.main.WorldToViewportPoint(ship.transform.position); Assert.That(seen.z, Is.GreaterThan(0)); Assert.That(seen.x, Is.InRange(.1f, .9f)); Assert.That(seen.y, Is.InRange(.05f, .95f));
        float late = Time.time + 8; while (SceneManager.GetActiveScene().name != "HomeIsland" && Time.time < late) yield return null;
        yield return Frames(6); Assert.AreEqual("home", GameSession.I.S.player.area); Assert.IsTrue(GameSession.I.player.GetComponent<Lingmu.Player.PlayerMover>().enabled);
    }

    [Test] public void 手机连续三次偏慢才降一级画质()
    {
        int slow = 0; Assert.IsFalse(FrameKeeper.Judge(.05f, ref slow, 0)); Assert.IsFalse(FrameKeeper.Judge(.05f, ref slow, 0)); Assert.IsFalse(FrameKeeper.Judge(.02f, ref slow, 0));
        for (int i = 0; i < 2; i++) Assert.IsFalse(FrameKeeper.Judge(.05f, ref slow, 0)); Assert.IsTrue(FrameKeeper.Judge(.05f, ref slow, 0));
        for (int i = 0; i < 6; i++) Assert.IsFalse(FrameKeeper.Judge(.05f, ref slow, FrameKeeper.Steps.Length - 1));
    }

    [Test] public void 提示标签在临界底色上也有足够对比度()
    {
        float L(Color c)
        {
            float F(float v) => v <= .04045f ? v / 12.92f : Mathf.Pow((v + .055f) / 1.055f, 2.4f);
            return .2126f * F(c.r) + .7152f * F(c.g) + .0722f * F(c.b);
        }
        foreach (var bg in new[] { UiKit.Cream, UiKit.Picked, UiKit.Grass, UiKit.WoodDark, UiKit.Hex("777777") })
        {
            float a = L(bg), b = L(UiKit.Readable(bg, UiKit.WoodDark));
            Assert.GreaterOrEqual((Mathf.Max(a, b) + .05f) / (Mathf.Min(a, b) + .05f), 4.5f);
        }
    }

    [UnityTest] public IEnumerator P2_家园码头三时段与雨后收干()
    {
        var state = SaveRules.NewGameState(1, starter: "fox");
        state.clock = 12 * 60;
        GameSession.UseState(state); yield return Load("HomeIsland");
        var g = GameSession.I; g.timeScale = 0;
        var home = (HomeArea)g.Area;
        var tile = home.Layout.DockTile;
        var pier = HomeIslandLayout.TileToWorld(tile.x, tile.y);
        Stand(pier + Vector3.back * 1.8f);
        g.player.GetComponent<Lingmu.Player.PlayerMover>().FaceTowards(g.player.position + Vector3.right, true);
        var camera = Camera.main;
        var orbit = camera.GetComponent<Lingmu.Player.OrbitCamera>();
        orbit.yaw = -53f * Mathf.Deg2Rad; orbit.Snap();
        yield return new WaitForSeconds(2);
        var eye = camera.transform.position; var rotation = camera.transform.rotation;
        // Use the settled gameplay camera for every exposure, including its normal ship occlusion.
        void DockShot(string name)
        {
            camera.transform.SetPositionAndRotation(eye, rotation);
            Shot(name);
        }
        void CheckFeet(Transform actor)
        {
            var shadows = actor.GetComponentsInChildren<Transform>().Where(t => t.name == "contact shadow").ToArray();
            Assert.AreEqual(1, shadows.Length, actor.name);
            var slip = Vector3.ProjectOnPlane(shadows[0].position - actor.position, Vector3.up);
            Assert.Less(slip.magnitude, .08f, actor.name);
        }
        var daySun = g.sun.intensity; var dayAngle = g.sun.transform.rotation;
        var air = GameObject.Find("island ambience").GetComponent<MeshRenderer>();
        Assert.AreEqual("CanopyRay", air.sharedMaterial.GetTexture("_Canopy").name);
        Assert.AreEqual("SunFleck", air.sharedMaterial.GetTexture("_Flecks").name);
        Assert.AreEqual("LanternMote", air.sharedMaterial.GetTexture("_Seed").name);
        Assert.AreEqual("NightDrift", air.sharedMaterial.GetTexture("_NightDrift").name);
        var lead = g.GetComponent<LeadPetFollower>().Actor;
        Assert.IsTrue(lead);
        CheckFeet(g.player); CheckFeet(lead.transform);
        var dock = GameObject.Find("Props/C13_dock");
        // 12-23 (Claude): the pier is a piece of the prop kit now, it brings its own paint.
        Assert.IsTrue(dock.TryGetComponent<MeshRenderer>(out var boards) && boards.sharedMaterial.shader.name == "Lingmu/Kit Paint" && boards.sharedMaterial.shader.isSupported);
        var highPool = dock.transform.Find("lantern pool").GetComponent<MeshRenderer>();
        var shorePool = dock.transform.Find("shore lantern pool").GetComponent<MeshRenderer>();
        Assert.IsFalse(highPool.enabled || shorePool.enabled);
        foreach (var prop in new[] { "C07_tent", "C10_storage" })
            Assert.IsTrue(GameObject.Find("Props/" + prop).transform.Find("contact shadow"), prop);
        DockShot("light_day_dock");

        state.clock = 18 * 60 + 40; g.ApplyLight(); yield return Frames(2);
        Assert.Greater(Quaternion.Angle(dayAngle, g.sun.transform.rotation), 40);
        Assert.Greater(g.sun.color.r, g.sun.color.b);
        Assert.Greater(RenderSettings.ambientEquatorColor.b, RenderSettings.ambientEquatorColor.r);
        var duskSky = RenderSettings.skybox.GetColor("_Horizon");
        DockShot("light_dusk_dock");
        state.clock = 22 * 60; g.ApplyLight(); yield return Frames(2);
        Assert.Less(g.sun.intensity, daySun * .3f);
        Assert.Less(RenderSettings.skybox.GetColor("_Horizon").grayscale, duskSky.grayscale * .65f);
        Assert.IsTrue(highPool.enabled && shorePool.enabled && highPool.sharedMaterial.shader.isSupported);
        DockShot("light_night_dock");

        state.clock = 12 * 60;
        int dryDay = state.day;
        state.day = Enumerable.Range(3, 80).First(d => Weather.Of(state, d) == "rain");
        g.ApplyLight();
        Assert.Less(Shader.GetGlobalFloat("_LingmuWetness"), .1f);
        yield return new WaitForSeconds(3);
        Assert.Greater(Shader.GetGlobalFloat("_LingmuWetness"), .95f);
        Assert.IsTrue(highPool.enabled && shorePool.enabled);
        var splashes = GameObject.Find("rain splashes").GetComponent<ParticleSystem>();
        Assert.Greater(splashes.particleCount, 0);
        var cards = air.GetComponent<MeshFilter>().sharedMesh;
        var uv = cards.uv;
        Assert.IsFalse(air.enabled && cards.triangles.Any(i => uv[i].x >= 2), "雨天避免晴天光斑与萤火");
        DockShot("light_rain_pier");
        state.day = dryDay; g.ApplyLight();
        Assert.Greater(Shader.GetGlobalFloat("_LingmuWetness"), .9f);
        yield return new WaitForSeconds(4);
        Assert.Less(Shader.GetGlobalFloat("_LingmuWetness"), .01f);
        var spawn = home.Layout.Spawn;
        Stand(HomeIslandLayout.TileToWorld(spawn.x, spawn.y)); yield return Frames(4);
        CheckFeet(g.player); CheckFeet(lead.transform);
    }

    [UnityTest] public IEnumerator P2_夜间营火与两处返程灯()
    {
        var state = SaveRules.NewGameState(1, starter: "fox"); state.clock = 22 * 60;
        GameSession.UseState(state); yield return Load("HomeIsland");
        var g = GameSession.I; g.timeScale = 0;
        var tile = ((HomeArea)g.Area).Layout.Campfire;
        var fire = HomeIslandLayout.TileToWorld(tile.x, tile.y);
        Stand(fire + Vector3.back * .8f);
        var orbit = Camera.main.GetComponent<Lingmu.Player.OrbitCamera>(); orbit.yaw = .55f; orbit.Snap();
        yield return new WaitForSeconds(.7f);
        Assert.AreEqual("campfire", g.CurrentSpot()?.kind);
        var ring = GameObject.Find("action ring").GetComponent<SpriteRenderer>();
        Assert.That(ring.color.a, Is.InRange(.01f, .30f));
        Assert.IsTrue(GameObject.Find("fire pool").GetComponent<Renderer>().enabled);
        var bed = GameObject.Find("flame bed").transform;
        var tongue = GameObject.Find("flame tongue").transform;
        Assert.Greater(bed.localScale.x, tongue.localScale.x);
        Assert.Greater(tongue.position.y, bed.position.y);
        Shot("light_campfire_night");
        Stand(fire + Vector3.back * 3); yield return Frames(3);
        Assert.IsTrue(!ring.gameObject.activeInHierarchy || ring.forceRenderingOff ||
            Vector3.Distance(fire, ring.transform.position) > .3f);

        yield return Load("Town"); g = GameSession.I; g.timeScale = 0;
        var lamp = GameObject.Find("Props/C14_lamp"); Assert.IsTrue(lamp);
        var pool = lamp.transform.Find("lantern pool"); Assert.IsTrue(pool && pool.GetComponent<Renderer>().enabled);
        Stand(pool.position + Vector3.back * 1.35f);
        orbit = Camera.main.GetComponent<Lingmu.Player.OrbitCamera>(); orbit.yaw = .22f; orbit.Snap();
        yield return new WaitForSeconds(.7f); Shot("light_town_night");

        var trip = SaveRules.NewGameState(1, starter: "fox");
        Travel.Depart(trip, "new"); trip.clock = 22 * 60;
        GameSession.UseState(trip); yield return Load("Expedition"); g = GameSession.I; g.timeScale = 0;
        Stand(g.Area.FindPlace("airship", g.player.position).Value);
        yield return new WaitForSeconds(2);
        var dock = GameObject.Find("Props/dock");
        Assert.IsTrue(dock.GetComponentsInChildren<MeshRenderer>().Any(r => r.name == "lantern pool" && r.enabled));
        Shot("light_exp_night_dock");
    }
#if UNITY_EDITOR
    // 12-13 (QX-U r3): Fixed batch-12 sprite census for these fixtures. Count Image.sprite under the dialog only,
    // 12-13 (QX-U r3): including the scroll content and component shadows. See report_r3.md for the breakdown. 建议
    // A still portrait must be visible in the active stage. A breathing script elsewhere is not proof.
    static void CheckPartyArtwork(GameUI ui)
    {
        var modal = ui.transform.Find("modal");
        var info = modal.Find("panel safe area/panel/info");
        var art = info.Find("portrait stage/art").GetComponent<Image>();
        Assert.IsTrue(art.isActiveAndEnabled && art.preserveAspect && art.color.a > .99f && art.sprite, "伙伴面板：手绘立绘");
        Assert.AreSame(Resources.Load<Sprite>("UI/Portraits/portrait_fox"), art.sprite);
        // 12-24 (Claude): behind every page lies the soft picture of the place, here with a breath of the companion's own colour
        var backdrop = modal.Find("haze").GetComponent<RawImage>();
        Assert.IsTrue(backdrop.isActiveAndEnabled && backdrop.texture && backdrop.color.a > .9f, "伙伴面板：实景虚化背景");
        Assert.IsTrue(backdrop.transform.Find("wash").GetComponent<Image>().enabled, "伙伴面板：伙伴的颜色");
        foreach (string tab in new[] { "care", "skills", "growth" })
        {
            var glyph = info.Find("tab " + tab + "/face/icon").GetComponent<Image>();
            Assert.IsTrue(glyph.isActiveAndEnabled && glyph.sprite, "伙伴页签 " + tab);
        }
    }

    static void CheckQxuSprites(GameUI ui, string page)
    {
        var dialog = ui.transform.Find(page is "battle_result" or "gale_result"
            ? "battle outcome/result safe area/result" : "modal/panel safe area/panel");
        Assert.IsTrue(dialog && dialog.gameObject.activeInHierarchy, "找不到当前弹窗 " + page);
        var images = dialog.GetComponentsInChildren<Image>().Where(x => x.sprite != null).ToArray();
        // 12-24 (Claude): fewer pictures is what the pages were rebuilt for. The parts that carry meaning are still counted one by one. 建议
        Debug.Log($"[QX-U r3] {page}  本次 {images.Length}");
        Assert.Greater(images.Length, 10, page + " 几乎是空的");

        // 12-13 (QX-U r3): Extra cells or shadows must not mask the loss of a page's main illustration. 建议
        int Count(string name) => images.Count(x => x.enabled && x.name == name);
        if (page is "bag" or "bag_v2" or "storage" or "shop" or "seeds" or "craft")
        {
            var tabs = dialog.GetComponentsInChildren<Button>().Where(x => x.name.StartsWith("tab ")).ToArray();
            Assert.AreEqual(page == "shop" ? 7 : 6, tabs.Length, page);
            Assert.IsTrue(tabs.All(tab => tab.transform.Find("face/icon")?.GetComponent<Image>()?.sprite != null), page);
            Assert.AreEqual(1, Count("detail"), page);
            Assert.AreEqual(1, Count("well"), page);
            if (page != "storage") Assert.AreEqual(1, Count("quip box"), page);
        }
        if (page is "shop" or "seeds")
        {
            Assert.AreEqual(page == "shop" ? Town.Stock(GameSession.I.S).Count : GameData.CropIds.Count(), Count("price"), page);
            Assert.AreEqual(GameData.CropIds.Count(), Count("crop"), page);
        }
        if (page == "craft") Assert.AreEqual(2, Count("material"), page);
        if (page == "settings")
        {
            Assert.AreEqual(1, Count("save stamp"), page);
            Assert.IsNull(dialog.GetComponentInChildren<ScrollRect>(), "设置须完整显示");
        }
        if (page is "party" or "party_skills" or "party_growth") CheckPartyArtwork(ui);
        if (page == "party") Assert.AreEqual(1, Count("facts card"), page);
        if (page == "party_skills") Assert.AreEqual(2, Count("empty skill"), page);
        if (page == "party_growth") Assert.AreEqual(3, Count("column"), page);
        if (page == "town_works") Assert.AreEqual(11, Count("cost"), page);
        if (page is "battle_result" or "gale_result")
        {
            Assert.AreEqual(1, Count("seal"), page);
            Assert.AreEqual(1, Count("wallet"), page);
            Assert.AreEqual(page == "gale_result" ? 1 : 0, Count("recruit"), page);
        }
        if (page == "report")
        {
            Assert.AreEqual(1, Count("calendar page"), page);
            Assert.AreEqual(1, Count("journal page"), page);
            Assert.AreEqual(1, Count("sun"), page);
        }
    }

    // 12-13 (QX-U r2): 独立采集真实相机和 HUD，输出固定在本工作树，既有战斗用例不改。 建议
    static IEnumerator CaptureQxuPage(string page)
    {
        yield return new WaitForSecondsRealtime(.38f);
        Assert.AreEqual(1600, Screen.width); Assert.AreEqual(900, Screen.height);
        Canvas.ForceUpdateCanvases();
        var ui = Object.FindAnyObjectByType<GameUI>();
        var root = ui.GetComponentInParent<Canvas>().rootCanvas;
        Assert.IsTrue(root.isActiveAndEnabled);
        Assert.IsTrue(ui.transform.Find("modal/panel safe area/panel")?.gameObject.activeInHierarchy == true ||
            Object.FindAnyObjectByType<BattleOutcomeView>(), "缺少页面 " + page);
        // 12-13 (QX-U r3): Save evidence even when a sprite guard then fails.
        GaleFrame("pages/" + page + "_after", root, true);
        CheckQxuSprites(ui, page);
    }

    // 12-13 (QX-U r2): 达成安抚后分别走放回与画圈结局，两次从独立远征档开始。 建议
    static IEnumerator QxuResult(bool caught)
    {
        var st = SaveRules.NewGameState(starter: "fox");
        st.day = 5; Travel.Depart(st, "new");
        GameSession.UseState(st); yield return Load("Expedition");
        var g = GameSession.I;
        var pets = Object.FindObjectsByType<WildPet>(FindObjectsSortMode.None);
        foreach (var w in pets) w.cooldown = Time.time + 999;
        var wild = pets.OrderBy(w => w.level).ThenBy(w => w.transform.position.x).ThenBy(w => w.transform.position.z).First();
        Assert.IsTrue(((ExpeditionArea)g.Area).Encounter(wild, !caught));
        yield return new WaitForSeconds(.6f);
        var view = Object.FindAnyObjectByType<GaleView>();
        for (int i = 0; i < 360 && view.Phase != "circle" && g.Battle != null; i++)
        {
            if (view.Phase == "aim") view.Fire(view.State.Foe.body.p - view.State.me.p, 1);
            yield return new WaitForSeconds(.25f);
        }
        Assert.AreEqual("circle", view.Phase);
        yield return new WaitForSeconds(.5f);
        if (caught) Assert.IsTrue(view.TryCircle(view.CircleAroundFoe()));
        else Click("让它回去");
        yield return new WaitForSeconds(2.2f);
        Assert.IsNull(g.Battle);
        Assert.IsNotNull(GameObject.Find("button 继续"));
        yield return CaptureQxuPage(caught ? "gale_result" : "battle_result");
        Click("继续"); yield return Frames(3);
    }

    // 12-13 (QX-U r2): 按已有原图的进度准备农田、仓库、技能书和出货，恢复编辑器显示设置。 建议
    [UnityTest] public IEnumerator 七页控件_实拍前后对照()
    {
        string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../../art/raw/qxu_check/pages"));
        Directory.CreateDirectory(folder);
        saveDir = Path.Combine(folder, "save-" + System.Guid.NewGuid().ToString("N"));
        GameSession.SaveDirOverride = saveDir;
        int w = Screen.width, h = Screen.height;
        var dpi = UiKit.AuditDpi; var safe = UiKit.AuditSafeArea;
        bool large = Prefs.LargeText;
        try
        {
            UnityEditor.PlayModeWindow.SetCustomRenderingResolution(1600u, 900u, "QX-U r2");
            UiKit.AuditDpi = 0; UiKit.AuditSafeArea = new Rect(0, 0, 1600, 900);
            if (large) Prefs.LargeText = false;
            GameSession.UseState(SaveRules.NewGameState(starter: "fox")); yield return Load("HomeIsland");
            var g = GameSession.I; var ui = Object.FindAnyObjectByType<GameUI>();
            g.timeScale = 0;
            ui.Open("bag"); yield return CaptureQxuPage("bag_v2"); ui.Close();
            var f = ((HomeArea)g.Area).Layout.FarmRect;
            Stand(HomeIslandLayout.TileToWorld(f.x + 1, f.y + 1)); yield return Frames(2);
            g.Act(g.CurrentSpot()); g.Act(g.CurrentSpot()); g.Act(g.CurrentSpot());
            ui.Open("bag"); yield return CaptureQxuPage("bag"); ui.Close();
            g.S.storage = new System.Collections.Generic.List<ItemStack>
            {
                new ItemStack("item_wood", 12), new ItemStack("item_stone", 6), new ItemStack("item_crystal", 2)
            };
            ui.Open("storage"); yield return CaptureQxuPage("storage"); ui.Close();
            g.Withdraw("item_wood"); g.Ship("item_berry", 2);
            foreach (var id in new[] { "seeds", "craft", "settings" })
            {
                ui.Open(id); yield return CaptureQxuPage(id); ui.Close();
            }
            Inventory.AddItem(g.S.inventory, "item_book_puff", 1);
            ui.OpenParty("care"); yield return CaptureQxuPage("party");
            ui.OpenParty("skills"); yield return CaptureQxuPage("party_skills");
            var lead = g.S.Pet(g.S.party[0]);
            g.LearnSkill(lead.uid, "item_book_puff", lead.skills.Count);
            ui.OpenParty("growth"); yield return CaptureQxuPage("party_growth"); ui.Close();
            g.EndDay(true); yield return CaptureQxuPage("report"); ui.Close();
            var town = SaveRules.NewGameState(starter: "fox");
            town.player.area = "town"; GameSession.UseState(town); yield return Load("Town");
            ui = Object.FindAnyObjectByType<GameUI>();
            ui.Open("shop"); yield return CaptureQxuPage("shop"); ui.Close();
            ui.Open("works"); yield return CaptureQxuPage("town_works"); ui.Close();
            yield return QxuResult(false);
            yield return QxuResult(true);
        }
        finally
        {
            UiKit.AuditDpi = dpi; UiKit.AuditSafeArea = safe;
            if (large) Prefs.LargeText = true;
            if (w > 0 && h > 0) UnityEditor.PlayModeWindow.SetCustomRenderingResolution((uint)w, (uint)h, "Before QX-U r2");
        }
    }
#endif
}
