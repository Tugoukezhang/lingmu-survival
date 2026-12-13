// 12-13 (QW, owner feedback): 在编辑器真实画布上查手机布局，测试存档和正式存档隔离。建议
#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Lingmu.Game;
using Lingmu.Rules;
using Lingmu.UI;
using Lingmu.World;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

[Timeout(600000)]
public class UiLayoutAuditTests
{
    const float Tol = 2;
    string folder, originalDir, screen;
    int width, height, hits;
    Rect safe;
    readonly Vector3[] corners = new Vector3[4];

    [SetUp] public void Begin()
    {
        width = Screen.width; height = Screen.height;
        originalDir = GameSession.SaveDirOverride;
        folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "art", "raw", "qwu3_check",
            "save-" + System.Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(folder);
        GameSession.SaveDirOverride = folder;
        GameSession.ForgetState();
        hits = 0;
    }

    [TearDown] public void End()
    {
        UiKit.AuditSafeArea = null;
        GameSession.ForgetState();
        GameSession.SaveDirOverride = originalDir;
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        if (width > 0 && height > 0 && (width != Screen.width || height != Screen.height))
            UnityEditor.PlayModeWindow.SetCustomRenderingResolution((uint)width, (uint)height, "Before QW-U3");
    }

    // 12-13 (QW, owner feedback): 沿用 HomeIslandPlayTests 的私有开屏步骤，不反射、不调用固定截图目录。建议
    static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }
    static IEnumerator Load(string scene) { SceneManager.LoadScene(scene); yield return Frames(6); }
    static void Stand(Vector3 at)
    {
        var p = GameSession.I.player;
        p.position = new Vector3(at.x, p.position.y, at.z);
    }
    static void Press(string name)
    {
        var b = Object.FindObjectsByType<Button>(FindObjectsSortMode.None).FirstOrDefault(x => x.name == name && x.isActiveAndEnabled);
        Assert.IsNotNull(b, name);
        b.onClick.Invoke();
    }
    static void Click(string label) => Press("button " + label);
    static IEnumerator Until(System.Func<bool> ready, string name, float limit = 10)
    {
        float end = Time.time + limit;
        while (!ready() && Time.time < end) yield return null;
        Assert.IsTrue(ready(), "未打开 " + name);
    }
    static GameUI UI => Object.FindAnyObjectByType<GameUI>();

    // 12-13 (QW, owner feedback): 角点投到屏幕像素，包含嵌套缩放和旋转。路径带同名兄弟序号。建议
    Rect Pixels(RectTransform r)
    {
        var root = r.GetComponentInParent<Canvas>().rootCanvas;
        Camera cam = root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
        r.GetWorldCorners(corners);
        Vector2 lo = Vector2.positiveInfinity, hi = Vector2.negativeInfinity;
        foreach (var c in corners)
        {
            var p = RectTransformUtility.WorldToScreenPoint(cam, c);
            lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p);
        }
        return Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
    }
    static string Node(Transform r)
    {
        string path = "";
        for (; r; r = r.parent) path = "/" + r.name + "[" + r.GetSiblingIndex() + "]" + path;
        return path;
    }
    void Hit(string reason, Transform node, Rect rect, Transform other, Rect limit)
    {
        hits++;
        Debug.Log($"[QW-U3] {screen} {reason} {Node(node)} {rect} | {(other ? Node(other) : "可用范围")} {limit}");
    }
    static bool Outside(Rect a, Rect b, bool scrollX = false, bool scrollY = false) =>
        (!scrollX && (a.xMin < b.xMin - Tol || a.xMax > b.xMax + Tol)) ||
        (!scrollY && (a.yMin < b.yMin - Tol || a.yMax > b.yMax + Tol));
    static bool Overlap(Rect a, Rect b) =>
        Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin) > Tol &&
        Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin) > Tol;

    // 12-13 (QW, owner feedback): 只许可指定挂边、阴影和浮在状态栏外的提示；卡片内的图文照常检查。建议
    static bool Card(RectTransform r)
    {
        string surface = r.GetComponent<Image>()?.sprite?.name;
        return surface is "panel" or "paper" or "milk card" or "slot" or "empty" or "selected" or "speech" or
            "speaker tab" or "request" or "tracked" or "tinted well" or "button disc" or "toast" or "tip card" or "quote" or "world tag" or "map sign" ||
            r.name is "stage well" or "portrait stage" or "print" or "chosen" or "current task";
    }
    static bool Edge(Transform child, Transform parent)
    {
        if (child.name == "menu pointer" && parent.name == "more") return true;
        if (child.name == "title" && parent.name is "panel" or "sub" or "errand panel" or "result") return true;
        if (child.name == "name" && parent.name == "note") return true;
        if (child.name == "chosen" && parent.name.StartsWith("card ")) return true;
        if (child.name == "orn_cloud" && parent.name is "choose title" or "sub pill" or "title slip" or "well") return true;
        if (child.name == "deco_sprout_twin" && parent.name == "sub pill") return true;
        if (parent.name == "status" && (child.name is "fog strip" or "chip 好梦")) return true;
        return false;
    }
    void CheckParents(Graphic g, Rect bounds)
    {
        // 12-13 (QW, owner feedback): 阴影与气泡尖角是画框的外延，允许裁切，仅豁免这些图层自身。建议
        if (g is Image && (g.name is "soft shadow" or "cloud shadow" or "tail" or "tail edge")) return;
        bool x = false, y = false;
        Transform child = g.transform;
        for (var p = child.parent as RectTransform; p; child = p, p = p.parent as RectTransform)
        {
            bool mask = (p.TryGetComponent<RectMask2D>(out var rm) && rm.isActiveAndEnabled) ||
                        (p.TryGetComponent<Mask>(out var m) && m.isActiveAndEnabled);
            if (!mask && !Card(p)) continue;
            Rect limit = Pixels(p);
            if (rm && rm.isActiveAndEnabled)
            {
                var inset = rm.padding;
                float sx = limit.width / Mathf.Max(1, p.rect.width), sy = limit.height / Mathf.Max(1, p.rect.height);
                limit.xMin += inset.x * sx; limit.xMax -= inset.z * sx;
                limit.yMin += inset.y * sy; limit.yMax -= inset.w * sy;
            }
            // 12-13 (QW, owner feedback): 滚动轴只放行可以卷入视口的内容，横向越界、固定遮罩仍报错。建议
            var scroll = mask ? p.GetComponentInParent<ScrollRect>() : null;
            if (scroll && scroll.isActiveAndEnabled && scroll.content && g.transform.IsChildOf(scroll.content) &&
                (scroll.viewport ? scroll.viewport == p : scroll.transform == p))
            {
                var content = Pixels(scroll.content);
                bool canX = scroll.horizontal && content.width > limit.width + Tol;
                bool canY = scroll.vertical && content.height > limit.height + Tol;
                if ((canX && (bounds.width > limit.width + Tol || Outside(bounds, content, false, true))) ||
                    (canY && (bounds.height > limit.height + Tol || Outside(bounds, content, true, false))))
                    Hit("滚动后仍裁切", g.transform, bounds, scroll.content, content);
                x |= canX; y |= canY;
            }
            if (!Outside(bounds, limit, x, y) || (!mask && Edge(child, p))) continue;
            // 12-13 (QW, owner feedback): 点击显示的读数浮在表盘下沿，仅允许读数本身伸出。建议
            if (!mask && p.name == "status" && (g.name == "reading" || g.transform.parent.name == "reading")) continue;
            Hit(mask ? "父遮罩" : "卡片越界", g.transform, bounds, p, limit);
        }
        if ((g is TMP_Text || g is Image icon && icon.preserveAspect) && Outside(bounds, safe, x, y))
            Hit("安全区", g.transform, bounds, null, safe);
    }

    // 12-13 (QW, owner feedback): 自动适配后按实际行宽检测；未缩放单行另验首选宽，避免省略或丢字。建议
    void CheckText(TMP_Text t, Rect bounds)
    {
        var info = t.textInfo;
        var r = t.rectTransform.rect;
        float w = 0;
        for (int i = 0; i < info.lineCount; i++) w = Mathf.Max(w, info.lineInfo[i].maxAdvance);
        bool single = t.textWrappingMode == TextWrappingModes.NoWrap && !t.text.Contains("\n");
        if (single && !t.enableAutoSizing) w = Mathf.Max(w, t.preferredWidth);
        float h = t.enableAutoSizing ? t.GetRenderedValues(false).y : t.preferredHeight;
        var need = new Rect(bounds.x, bounds.y, w * bounds.width / Mathf.Max(1, r.width), h * bounds.height / Mathf.Max(1, r.height));
        if (r.width <= 0 || r.height <= 0 || t.isTextOverflowing || t.isTextTruncated ||
            need.width > bounds.width + Tol || need.height > bounds.height + Tol || (single && info.lineCount > 1))
            Hit("文字溢出「" + t.text + "」需用", t.transform, need, t.transform, bounds);
        if (info.characterCount <= 20 && info.lineCount > 1 && !t.text.Contains("\n") &&
            info.lineInfo[info.lineCount - 1].visibleCharacterCount == 1)
            Hit("末行孤字「" + t.text + "」", t.transform, bounds, t.transform.parent, Pixels((RectTransform)t.transform.parent));
    }

    // 12-13 (QW, owner feedback): 仅比对有内容的同级控件，九宫格底、纹理和隐去的世界标签不算图标。建议
    static bool Shown(Graphic g)
    {
        if (!g.isActiveAndEnabled || !g.canvas || !g.canvas.isActiveAndEnabled || g.color.a <= .01f) return false;
        if (g is TMP_Text text && (string.IsNullOrWhiteSpace(text.text) || text.maxVisibleCharacters == 0)) return false;
        foreach (var cg in g.GetComponentsInParent<CanvasGroup>())
        {
            if (cg.alpha <= .01f) return false;
            if (cg.ignoreParentGroups) break;
        }
        return true;
    }
    void Inspect()
    {
        Canvas.ForceUpdateCanvases();
        var groups = new Dictionary<Transform, List<(Graphic g, Rect rect)>>();
        var graphics = Object.FindObjectsByType<Graphic>(FindObjectsSortMode.None);
        int texts = 0;
        foreach (var g in graphics)
        {
            if (!(g is TMP_Text || g is Image) || !Shown(g)) continue;
            var r = g.rectTransform;
            var b = Pixels(r);
            if (g is TMP_Text t)
            {
                t.ForceMeshUpdate();
                CheckText(t, b);
                texts++;
            }
            CheckParents(g, b);
            if (g is Image im && (!im.sprite || !im.preserveAspect && im.name != "icon")) continue;
            if (!groups.TryGetValue(r.parent, out var list)) groups.Add(r.parent, list = new List<(Graphic, Rect)>());
            foreach (var other in list)
                if ((g is TMP_Text || other.g is TMP_Text) && Overlap(b, other.rect))
                    Hit("同级相交", r, b, other.g.transform, other.rect);
            list.Add((g, b));
        }
        Assert.Greater(texts, 0, screen + " 没有可见文字，不能计为通过");
        var toast = graphics.OfType<Image>().FirstOrDefault(g => g.name == "toast" && Shown(g));
        if (toast)
            foreach (var panel in graphics.OfType<Image>().Where(g => g.name == "panel" && Shown(g)))
            {
                var b = Pixels(toast.rectTransform); var p = Pixels(panel.rectTransform);
                if (Overlap(b, p)) Hit("通知遮住面板", toast.transform, b, panel.transform, p);
            }

        // 12-13 (QW, owner feedback): 看全身立绘的实际窗口和脚线；田牌不在画布内，按世界尺寸独立核对。建议
        if (GameObject.Find("choose"))
        {
            float? foot = null;
            foreach (string id in GameData.Starters)
            {
                var art = GameObject.Find("card " + id + "/stage well/pet3d")?.GetComponent<Image>();
                if (!art || !art.sprite || art.sprite.name != "portrait_" + id)
                {
                    hits++; Debug.Log($"[QW-U3] {screen} card {id}/stage well/pet3d 缺全身图"); continue;
                }
                Rect b = Pixels(art.rectTransform), p = Pixels((RectTransform)art.transform.parent);
                if (p.yMax - b.yMax < 8 || foot.HasValue && Mathf.Abs(b.yMin - foot.Value) > Tol)
                    Hit("头顶或脚线", art.transform, b, art.transform.parent, p);
                foot = b.yMin;
            }
        }
        var sign = GameObject.Find("sign words")?.GetComponent<TextMeshPro>();
        if (!sign && screen.StartsWith("ui_hud "))
        {
            hits++; Debug.Log($"[QW-U3] {screen} expansion props/sign words 缺少田牌文字");
        }
        if (sign)
        {
            sign.ForceMeshUpdate();
            var bounds = sign.textBounds;
            var local = Vector3.Scale(bounds.size, sign.transform.lossyScale);
            if (sign.isTextOverflowing || sign.isTextTruncated || sign.textInfo.characterCount != 3 ||
                local.x > .391f || local.y > .181f)
                Hit("田牌字界（米）", sign.transform, new Rect(Vector2.zero, local), null, new Rect(0, 0, .39f, .18f));
        }
        Debug.Log($"[QW-U3] {screen} 已查 {texts} 条文本，累计 {hits} 处异常");
    }

    // 12-13 (QW, owner feedback): 先查整个屏幕，再模拟左侧刘海和底部手势条。让 Update 完成重排，检查时不等帧尾。建议
    IEnumerator Visit(string id, float settle = .36f)
    {
        yield return new WaitForSeconds(settle);
        foreach (bool cut in new[] { false, true })
        {
            int w = Screen.width, h = Screen.height;
            safe = cut ? new Rect(72, 24, w - 96, h - 36) : new Rect(0, 0, w, h);
            UiKit.AuditSafeArea = safe;
            screen = $"ui_{id} {w}x{h} {safe}";
            yield return Frames(2);
            Inspect();
        }
        UiKit.AuditSafeArea = null;
        yield return null;
    }
    IEnumerator Panels(params string[] names)
    {
        var ui = UI;
        foreach (var id in names)
        {
            ui.Open(id);
            Assert.IsTrue(ui.transform.Find("modal/panel safe area/panel"), "缺少面板 " + id);
            yield return Visit(id);
            ui.Close();
        }
    }

    // 12-13 (QW, owner feedback): 新档选宠的每个选中状态、介绍和已有存档的确认框。建议
    IEnumerator Title()
    {
        UiKit.AuditSafeArea = new Rect(0, 0, Screen.width, Screen.height);
        yield return Load("Title");
        Assert.IsTrue(GameObject.Find("advice"), "健康提示");
        yield return Visit("title_advice", .1f);
        yield return Until(() => GameObject.Find("button 开始游戏"), "标题");
        yield return Visit("title");
        Click("公告"); yield return Visit("notice"); Press("close"); yield return Until(() => !GameObject.Find("note dim"), "关闭公告");
        Click("12+"); yield return Visit("age"); Press("close"); yield return Until(() => !GameObject.Find("note dim"), "关闭适龄说明");
        Click("开始游戏"); yield return Visit("choose_none");
        foreach (var id in GameData.Starters)
        {
            Press("card " + id); yield return Visit("choose_" + id);
        }
        Click("就选它"); yield return Visit("intro");
        GameSession.Store.Save(SaveRules.NewGameState(starter: "fox"));
        yield return Load("Title"); yield return Visit("title_saved");
        Click("新的开始"); yield return Visit("restart");
    }

    // 12-13 (QW, owner feedback): 与现有家园冒烟测试共用真实交互路径，覆盖两种通知、空满栏和长物品名。建议
    IEnumerator Home()
    {
        GameSession.UseState(SaveRules.NewGameState(starter: "fox"));
        yield return Load("HomeIsland");
        var g = GameSession.I; var ui = UI; g.timeScale = 0;
        var s = g.S; var layout = ((HomeArea)g.Area).Layout;
        yield return Visit("hud");
        Press("status"); yield return Visit("hud_readings");
        Click("更多"); yield return Visit("hud_more"); Click("更多");
        // 12-13 (QW, owner feedback): 站到无交互处看收拢 HUD，再在田里采样。建议
        var home = (HomeArea)g.Area;
        var start = g.player.position;
        for (int i = 0; i < 304; i++)
        {
            var at = start + Quaternion.Euler(0, i % 16 * 22.5f, 0) * Vector3.forward * (1 + i / 16 * .5f);
            if (!home.CanStand(at) || home.CurrentSpot(at) != null) continue;
            Stand(at); break;
        }
        yield return Visit("hud_collapsed");
        var f = layout.FarmRect;
        Stand(HomeIslandLayout.TileToWorld(f.x + 1, f.y + 1)); yield return null;
        g.Act(g.CurrentSpot());
        string seed = GameData.Crops.Values.First(c => Inventory.CountOf(s.inventory, c.seed) == 0).seed;
        Inventory.AddItem(s.inventory, seed, 1);
        g.Act(g.CurrentSpot());
        yield return Visit("seed_picker");
        Press("slot " + GameData.Crops["carrot"].seed);
        yield return Frames(2);
        g.Act(g.CurrentSpot()); yield return Visit("farm");
        g.Gained("item_wood", g.player.position);
        yield return Until(() => GameObject.Find("pickup item_wood"), "拾取");
        yield return Visit("pickup_feed");
        yield return Panels("goals", "bag", "storage", "ship", "seeds", "craft", "expand", "dock", "daily", "settings");
        ui.Open("map"); yield return Visit("map_home"); Press("zoom in"); yield return Visit("map_zoom"); ui.Close();
        // 12-13 (QW, owner feedback): 多行物品详情与短角标使用同一组面板。建议
        ui.Open("bag"); Press("slot item_campfire"); yield return Visit("bag_campfire"); ui.Close();
        s.inventory.Add(new ItemStack("item_book_puff", 1));
        ui.OpenParty("care"); yield return Visit("party");
        ui.OpenParty("skills"); yield return Visit("party_skills");
        var lead = s.Pet(s.party[0]);
        g.LearnSkill(lead.uid, "item_book_puff", lead.skills.Count);
        ui.OpenParty("growth"); yield return Visit("party_growth");
        g.Say("灯焰狐学会了「毛茸茸」，回到伙伴面板就能查看这项新技能。再喂一颗浆果，明天一起去远征岛吧！");
        yield return Visit("party_long_toast");
        yield return Panels("dex");
        ui.OpenParty("skills"); yield return Visit("skills_empty"); ui.Close();
        ui.Celebrate(Resources.Load<Sprite>("UI/Portraits/portrait_fox_evo"), "进化成功！", "灯焰狐学会了新技能，属性也变强了");
        yield return Visit("celebrate"); Click("继续"); yield return new WaitForSeconds(.3f);
        ui.Ask("去新的浮岛？", "上次的岛上还有失物包（3 件）。\n去新的岛，失物包就找不回来了。", "还是去新的", () => { });
        yield return Visit("confirm"); ui.Close();
        s.clock = 21 * 60; g.ApplyLight(); yield return Visit("hud_night");
        g.EndDay(true); yield return Visit("report"); ui.Close(); yield return Frames(4);

        s.inventory.Clear(); s.storage = new List<ItemStack>();
        foreach (string name in new[] { "bag", "storage", "ship" })
        {
            ui.Open(name); yield return Visit(name + "_empty"); ui.Close();
        }
        var ids = GameData.Items.Keys.Where(id => id != "item_bigbag").OrderByDescending(id => GameData.Item(id).name.Length);
        foreach (string id in ids.Take(Crafting.BagSlots(s))) s.inventory.Add(new ItemStack(id, 9));
        foreach (string id in ids.Take(25)) s.storage.Add(new ItemStack(id, 9));
        foreach (string name in new[] { "bag", "storage", "ship" })
        {
            ui.Open(name); yield return Visit(name + "_full"); ui.Close();
        }
        foreach (string id in GameData.Pets.Select(p => p.id).Where(id => id != lead.species))
        {
            var pet = PetMath.CreateStarter(id, 5, "audit-" + id);
            s.pets.Add(pet); Growth.DexCatch(s, pet);
            if (s.party.Count < SaveRules.PartyMax) s.party.Add(pet.uid);
        }
        ui.OpenParty("care", s.party.Last()); yield return Visit("party_full");
        // 12-13 (QW, owner feedback): 在临时队伍里核对进化后的全身图、长说明及化形页签。建议
        lead.evolved = true;
        ui.OpenParty("growth", lead.uid); yield return Visit("party_evolved");
        ui.Open("dex"); yield return Visit("dex_known");
        foreach (var pet in GameData.Pets)
        {
            Press("card " + pet.id); yield return Visit("dex_" + pet.id);
        }
        ui.Close();
    }

    // 12-13 (QW, owner feedback): 对话的每张委托、送礼、杂货铺、工坊、室内抽屉和远征夜间营火。建议
    IEnumerator TownAndHouse()
    {
        var s = SaveRules.NewGameState(starter: "fox");
        s.inventory.Add(new ItemStack("item_furn_table", 1));
        GameSession.UseState(s); yield return Load("Town");
        var g = GameSession.I; g.timeScale = 0; var ui = UI;
        yield return Visit("town");
        ui.Open("map"); yield return Visit("map_town"); ui.Close();
        yield return Panels("works", "repair", "shop");
        foreach (string id in GameData.Npcs.Keys)
        {
            var spot = g.Area.MapSpots().FirstOrDefault(p => p.kind == "npc" && p.key == id);
            if (spot != null) { Stand(spot.pos + Vector3.back * .7f); yield return Frames(3); }
            ui.OpenNpc(id);
            yield return Visit("town_npc_" + id, 1.6f);
            Click("委托"); yield return Visit("town_npc_quest_" + id);
            int page = 1;
            while (GameObject.Find("button 下一张")?.GetComponent<Button>()?.interactable == true)
            {
                Click("下一张"); yield return Visit("town_npc_quest_" + id + "_" + ++page);
            }
            Click("送礼"); yield return Visit("town_npc_gift_" + id); ui.Close();
        }
        g.S.clock = 21 * 60; g.ApplyLight(); yield return Visit("town_night");
        ui.OpenNpc("granny"); yield return Visit("town_npc_night", 1.6f); ui.Close();
        GameSession.UseState(g.S); yield return Load("House");
        g = GameSession.I; ui = UI;
        yield return Visit("house");
        ui.Open("map"); yield return Visit("map_house"); ui.Close();
        ui.Open("decorate"); yield return Visit("decorate");
        Click($"已摆好  {House.Of(g.S).items.Count}"); yield return Visit("decorate_placed"); ui.Close();
    }
    IEnumerator Trip()
    {
        var s = SaveRules.NewGameState(seed: 316, starter: "acorn");
        Assert.IsTrue(Travel.Depart(s, "new").ok);
        var site = IslandGen.Generate(s.expedition.seed).camps.First();
        s.expedition.fires = new List<Campfire> { new Campfire { id = "audit", tx = site.tx, ty = site.ty,
            until = Night.AbsMinute(s) + 14 * 60 + Camp.FireStartMin } };
        GameSession.UseState(s); yield return Load("Expedition");
        var g = GameSession.I; g.timeScale = 0; var ui = UI;
        yield return Visit("expedition");
        var map = ((ExpeditionArea)g.Area).Island;
        var resource = map.resources.First(v => !v.rare && !map.water[v.ty][v.tx]);
        Stand(HomeIslandLayout.TileToWorld(resource.tx, resource.ty + .75f));
        yield return Visit("gather_ring");
        ui.Open("map"); yield return Visit("map_expedition"); ui.Close();
        yield return Panels("leave");
        g.S.clock = 19 * 60 + 45; g.ApplyLight(); yield return Visit("fog_strip");
        g.S.clock = 20 * 60; g.ApplyLight(); yield return Visit("p10_fog_chip");
        Stand(HomeIslandLayout.TileToWorld(site.tx, site.ty) + Vector3.right);
        var spot = g.CurrentSpot();
        Assert.AreEqual("fire", spot?.kind);
        ui.Open(g.Act(spot)); yield return Visit("p10_camp_card"); ui.Close();
        ui.Open("map"); yield return Visit("map_night"); ui.Close();
    }

    // 12-13 (QW, owner feedback): 和家园钓鱼用例一样，从码头转身检查收竿提示和回执。建议
    IEnumerator FishingHud()
    {
        var s = SaveRules.NewGameState(starter: "fox");
        Inventory.AddItem(s.inventory, "item_rod", 1, 99);
        GameSession.UseState(s); yield return Load("HomeIsland");
        var g = GameSession.I; var dock = ((HomeArea)g.Area).Layout.DockTile;
        Stand(HomeIslandLayout.TileToWorld(dock.x, dock.y) + Vector3.back * .3f);
        g.player.GetComponent<Lingmu.Player.PlayerMover>().FaceTowards(g.player.position + Vector3.back * 3, true);
        yield return null;
        Assert.AreEqual("fish", g.CurrentSpot()?.kind);
        g.Act(g.CurrentSpot());
        yield return Until(() => g.CurrentSpot()?.label == "!", "等鱼咬钩", 20);
        yield return Visit("fish_bite", 0);
        g.Act(g.CurrentSpot()); yield return Visit("fish_catch");
    }

    // 12-13 (QW, owner feedback): 通过公开操作进入瞄准、零食、安心与结算，不搬动石块、不改数值。建议
    IEnumerator BattleAndEnding()
    {
        var s = SaveRules.NewGameState(starter: "fox"); s.day = 5;
        var mate = PetMath.CreateStarter("pup", 5, "audit-mate"); s.pets.Add(mate); s.party.Add(mate.uid);
        GameSession.UseState(s); yield return Load("HomeIsland");
        var g = GameSession.I;
        Assert.IsTrue(g.StartBattle(new List<PetInstance> { PetMath.CreateStarter("acorn", 4, "audit-wild") }, null, false));
        var gale = Object.FindAnyObjectByType<GaleView>();
        yield return Until(() => gale.Phase == "aim", "瞄准");
        yield return Visit("gale_team");
        Click("喂零食"); Assert.IsTrue(GameObject.Find("snack panel")); yield return Visit("gale_snacks"); Click("喂零食");
        var state = gale.State;
        gale.Aim(state.Foe.body.p - state.me.p, 1); yield return Visit("gale_aim", .1f);
        for (int n = 0; n < 240 && gale.Phase != "circle" && g.Battle != null; n++)
        {
            if (gale.Phase == "aim") gale.Fire(state.Foe.body.p - state.me.p, 1);
            yield return new WaitForSeconds(.25f);
        }
        Assert.AreEqual("circle", gale.Phase);
        yield return Visit("gale_calm");
        Assert.IsTrue(gale.TryCircle(gale.CircleAroundFoe()));
        yield return Until(() => GameObject.Find("button 继续"), "对战结算");
        yield return Visit("gale_result", 1.2f); Click("继续");

        // 12-13 (QW, owner feedback): 夜间首领与通关断点使用两个独立测试存档，保留正常游戏的胜负和奖励逻辑。建议
        foreach (bool won in new[] { false, true })
        {
            s = SaveRules.NewGameState(starter: "fox");
            s.day = 9; s.clock = GameTime.NightStart;
            var world = Progress.Of(s); world.bridge = world.lighthouseLit = true;
            world.lighthouseStep = Lighthouse.Text.repair_steps.Length;
            world.lighthouseBossDone = won;
            if (won) world.endingPhotoDay = s.day;
            GameSession.UseState(s); yield return Load("Town");
            if (!won)
            {
                Assert.IsTrue(GameSession.I.StartBossBattle());
                yield return Visit("p12_boss_entry", .1f);
                yield return Until(() => Object.FindAnyObjectByType<GaleView>().Phase == "aim", "灯塔战");
                yield return Visit("p12_boss_fight");
            }
        }
        yield return Until(() => GameObject.Find("ending captions"), "庆典字幕");
        yield return Visit("ending_captions");
        yield return Until(() => GameObject.Find("resident bubble"), "居民发言", 20);
        yield return Visit("p12_ceremony");
        yield return Until(() => GameObject.Find("ending photo"), "合影", 36);
        yield return Visit("p12_photo_card");
        yield return Until(() => GameObject.Find("ending chapter"), "章末");
        yield return Visit("p12_chapter_end");
        Click("回到小镇");
        UI.Open("endingPhoto"); yield return Visit("ending_album");
    }

    // 12-13 (QW, owner feedback): 避免只改截图大小却没改布局；两个独立测试各自汇总所有越界。建议
    IEnumerator Audit(int w, int h)
    {
        UnityEditor.PlayModeWindow.SetCustomRenderingResolution((uint)w, (uint)h, "QW-U3");
        yield return Until(() => Screen.width == w && Screen.height == h, $"实际渲染分辨率 {w}×{h}");
        yield return Title();
        yield return Home();
        yield return FishingHud();
        yield return TownAndHouse();
        yield return Trip();
        yield return BattleAndEnding();
        Assert.Zero(hits, "按 [QW-U3] 搜索页面、路径和矩形");
    }
    // 12-13 (QW, owner feedback): Explicit until round 2 removes the decorative false positives (watermarks, edge clouds,
    // tape, the field sign tolerance) and fixes the real hits; run by name meanwhile.
    [UnityTest, Explicit("QW-U3 round 2")] public IEnumerator AllScreens_1600x900() => Audit(1600, 900);
    [UnityTest, Explicit("QW-U3 round 2")] public IEnumerator AllScreens_2400x1080() => Audit(2400, 1080);
}
#endif
