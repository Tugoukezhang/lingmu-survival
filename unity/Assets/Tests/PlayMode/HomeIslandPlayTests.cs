// Plays the real scenes for a moment, the way a player would go through them with one save: the title page, the home
// island (farm, panels stop the clock, sleeping), an expedition island (gathering, a chest, a battle on 自动, the night),
// the airship home, 风铃小镇 (talking to a resident) and the cottage room (placing furniture).
// Screenshots go to D:\ClaudeTools\unity\ui_*.png (dev PC only) so the layout can be checked without a phone.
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
    const string ShotDir = @"D:\ClaudeTools\unity";
    string saveDir;

    [SetUp] public void UseTempSave()
    {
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

    // The game draws its UI as an overlay after the camera's colour grading. Rendering the canvas through the 3D camera
    // (the old way) graded the UI too and made every panel look grey. Now the scene is rendered on its own, the UI is
    // rendered by a plain camera once over black and once over white, and the two give each pixel's colour and
    // coverage exactly, so the UI is laid over the scene the way the player sees it.
    static void Shot(string name, Canvas canvas = null)
    {
        if (!Directory.Exists(ShotDir)) return;
        canvas ??= Object.FindAnyObjectByType<GameUI>()?.canvas;
        const int W = 1600, H = 900;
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
        File.WriteAllBytes(Path.Combine(ShotDir, $"ui_{name}.png"), tex.EncodeToPNG());
        Object.Destroy(tex);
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

    // the look of the world from a few camera angles, without the HUD (docs/18: scene step; owner 11-21 feedback)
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
        yield return null; Shot("pets_blink"); cam.enabled = true;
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
        Click("就选它"); yield return null;
        Click("开始冒险");
        yield return WaitArea("home");
        Assert.AreEqual("fox", GameSession.I.S.flags.starter, "选了焰尾狐开局");
        Assert.AreEqual(1, GameSession.I.S.pets.Count);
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
        var shown = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Where(r => r.name == "produce" && r.gameObject.activeInHierarchy).Select(r => r.transform.parent.name).OrderBy(n => n).ToList();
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
        // 11-28: the partner panel shows the hand-painted portrait (owner: the 3D model looked out of place there)
        Assert.IsTrue(Object.FindObjectsByType<Lingmu.UI.PortraitBreath>(FindObjectsSortMode.None).Any(x => x.GetComponent<Image>().sprite != null), "伙伴面板：手绘立绘");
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
        for (int i = 0; i < 200 && gale.Phase != "circle" && s.Battle != null; i++)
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
        Shot("boss_fog");
        // straight at it: the fog shields it (no calm yet)
        gale.Fire(g.Foe.body.p - g.me.p, .9f);
        for (int i = 0; i < 60 && gale.Phase != "aim" && s.Battle != null; i++) yield return new WaitForSeconds(0.1f);
        Assert.AreEqual(0, g.Foe.calm, "雾没散之前撞它没有安心");
        Shot("boss_after_shot");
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
        yield return new WaitForSecondsRealtime(.24f + Fishing.BiteDelay(s.S, s.S.fishingAttempts) + .15f);
        Assert.AreEqual("!", s.CurrentSpot()?.label, "鱼咬钩了，出现叹号");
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
        Assert.IsTrue(g.team.All(b => b.r > 0), "三只都站着");
        Shot("gale_team");
        var mate = g.team.First(b => b != g.me); var mateStart = mate.p;
        gale.Aim(mate.p - g.me.p, .85f); yield return null; Shot("gale_team_aim");
        gale.Fire(mate.p - g.me.p, .85f);
        yield return new WaitForSeconds(0.45f); Shot("gale_team_combo");
        for (int i = 0; i < 40 && gale.Phase == "moving"; i++) yield return new WaitForSeconds(0.1f);
        Assert.AreNotEqual("moving", gale.Phase, "连携这一下放完了");
        Assert.Greater((mate.p - mateStart).Len, .2f, "队友被撞出去，滑开了");
        // 12-05 (WP-2C): the 羁绊 pips next to the pet card (a pip fills only when the bumped partner then hits a wild pet,
        // which this sideways test shot may or may not do - here the picture is for the layout)
        yield return new WaitForSeconds(0.8f);
        Assert.That(g.bond, Is.InRange(0, Gale.BondMax), "羁绊在 0–3 之间");
        Shot("gale_team_bond");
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
        gale.Aim((g.Foe.body.p - g.me.p).Rotate(0.3f), 0.8f); yield return null;
        Assert.IsTrue(Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).Count(r => r.name == "dot" && r.gameObject.activeInHierarchy) > 5, "瞄准虚线");
        Shot("gale_aim");
        int shots = 0; bool shotHit = false;
        for (int i = 0; i < 200 && gale.Phase != "circle" && s.Battle != null && shots < 14; i++)
        {
            if (gale.Phase == "aim")
            {
                gale.Fire(g.Foe.body.p - g.me.p, 1); shots++;
                if (!shotHit) { shotHit = true; yield return new WaitForSeconds(0.32f); Shot("gale_hit"); }
            }
            yield return new WaitForSeconds(0.25f);
        }
        Assert.AreEqual("circle", gale.Phase, $"弹了 {shots} 下：安心满了（{g.Foe.calm}），结果 {g.b.over}");
        yield return new WaitForSeconds(0.5f);
        Shot("gale_calm");
        Assert.IsTrue(gale.TryCircle(gale.CircleAroundFoe()), "画圈带回家");
        yield return new WaitForSeconds(2.2f);
        Shot("gale_result");
        Assert.IsNull(s.Battle, "对战结束");
        Assert.AreEqual(pets + 1, s.S.pets.Count, "多了一只伙伴");
        Click("继续"); yield return null; yield return null;
        Assert.IsNull(GameObject.Find("gale arena"), "擂台收起来了");
        Assert.IsFalse(s.Clock.Paused, "对战结束后时间继续");
        Assert.Less((Camera.main.transform.position - camAt).magnitude, 3f, "镜头回到主角身边");
    }

    [UnityTest] public IEnumerator 小镇与小屋()
    {
        var st = SaveRules.NewGameState(starter: "fox");
        st.inventory.Add(new ItemStack("item_furn_table", 1)); st.inventory.Add(new ItemStack("item_furn_lamp", 1)); st.inventory.Add(new ItemStack("item_furn_rug", 1));
        GameSession.UseState(st);
        yield return Load("HomeIsland");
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
        room.PlaceInFront("item_furn_table"); room.PlaceInFront("item_furn_rug");
        Stand(HouseArea.Cell(9, 4)); yield return null;
        room.PlaceInFront("item_furn_lamp");
        Assert.AreEqual(3, House.Of(s.S).items.Count, "摆了 3 件家具");
        Stand(HouseArea.Cell(5.5f, 6.5f)); yield return Frames(3);
        Shot("house");
        var hui = Object.FindAnyObjectByType<GameUI>();
        hui.Open("decorate"); yield return new WaitForSecondsRealtime(0.3f); Shot("decorate");
        Click("已摆好  3"); yield return null; Shot("decorate_placed"); hui.Close();
        // WP-2B: with a pet bed in the cottage, the lead pet curls up in it while the hero stands still
        Inventory.AddItem(s.S.inventory, "item_furn_petbed", 1, 99);
        foreach (var (cx, cy) in new[] { (3f, 4f), (8f, 5.5f), (3f, 2f), (9f, 2f), (5.5f, 3f) })
        {
            if (House.Of(s.S).items.Any(i => i.id == "item_furn_petbed")) break;
            Stand(HouseArea.Cell(cx, cy)); yield return null; room.PlaceInFront("item_furn_petbed");
        }
        Assert.IsTrue(House.Of(s.S).items.Any(i => i.id == "item_furn_petbed"), "宠物窝摆好了");
        yield return new WaitForSeconds(7f);
        var lead = s.GetComponent<LeadPetFollower>();
        Assert.IsTrue(lead && lead.Actor && lead.Actor.Asleep, "主角站着不动时，伙伴去宠物窝里睡觉");
        Assert.Greater(lead.Actor.transform.position.y, s.player.position.y + .2f, "趴在垫子上，不是陷在窝底");
        Shot("house_petbed");
    }
}
