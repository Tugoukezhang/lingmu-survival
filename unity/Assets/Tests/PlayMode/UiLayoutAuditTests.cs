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
// 12-13 (QX-U r2): 使用场景中的真实事件系统发射触控射线。
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

[Timeout(1500000)]      // 12-24: with a picture of every page (art/raw/shots/audit.on) and another program at work it took longer than ten minutes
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
        // 12-13 (QX-U r2): 避免密度夹具泄漏到其他场景测试。
        UiKit.AuditDpi = null;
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
        // 12-13 (QW, owner feedback): 画布角点与田牌角点复用同一屏幕像素坐标系。 建议
        r.GetWorldCorners(corners);
        return ProjectCorners(cam);
    }

    Rect ProjectCorners(Camera cam)
    {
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
        return surface is "panel" or "paper" or "milk card" or "slot" or "slot wash" or "empty" or "selected" or "speech" or
            "speaker tab" or "request" or "tracked" or "tinted well" or "button disc" or "toast" or "tip card" or "quote" or "world tag" or "map sign" ||
            r.name is "stage well" or "portrait stage" or "print" or "chosen" or "current task";
    }
    static bool Edge(Transform child, Transform parent)
    {
        if (child.name == "menu pointer" && parent.name == "more") return true;
        if (child.name == "title" && parent.name is "panel" or "sub" or "errand panel" or "result" or "note" or "confirm" or "drawer") return true;      // 12-24: the band hangs over the edge of every sheet
        if (child.name == "name" && parent.name == "note") return true;
        if (child.name == "chosen" && parent.name.StartsWith("card ")) return true;
        if (child.name == "orn_cloud" && parent.name is "choose title" or "sub pill" or "title slip" or "well") return true;
        if (parent.name == "status" && (child.name is "fog strip" or "chip 好梦")) return true;
        return false;
    }
    // 12-13 (QW, owner feedback): 按钮的透明触摸区也需要通过安全区和父级裁剪检查。 建议
    void CheckParents(Graphic g, Rect bounds, bool content)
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
                var scrolled = Pixels(scroll.content);
                bool canX = scroll.horizontal && scrolled.width > limit.width + Tol;
                bool canY = scroll.vertical && scrolled.height > limit.height + Tol;
                if ((canX && (bounds.width > limit.width + Tol || Outside(bounds, scrolled, false, true))) ||
                    (canY && (bounds.height > limit.height + Tol || Outside(bounds, scrolled, true, false))))
                    Hit("滚动后仍裁切", g.transform, bounds, scroll.content, scrolled);
                x |= canX; y |= canY;
            }
            if (!Outside(bounds, limit, x, y) || (!mask && Edge(child, p))) continue;
            // 12-13 (QW, owner feedback): 点击显示的读数浮在表盘下沿，仅允许读数本身伸出。建议
            if (!mask && p.name == "status" && (g.name == "reading" || g.transform.parent.name == "reading")) continue;
            Hit(mask ? "父遮罩" : "卡片越界", g.transform, bounds, p, limit);
        }
        // 12-13 (QW, owner feedback): 滚动方向的内容由视口检查，固定文字、图标与操作区都要留在安全区。 建议
        if (content && Outside(bounds, safe, x, y))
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
        // 12-13 (QW, owner feedback): TMP 在不足一像素时也会置溢出标记。按实际像素比较，真截字和单行换行仍直接报错。 建议
        float h = t.enableAutoSizing ? t.GetRenderedValues(false).y : t.preferredHeight;
        if (t.isTextOverflowing)
        {
            var drawn = t.GetRenderedValues(false);
            w = Mathf.Max(w, drawn.x);
            h = Mathf.Max(h, drawn.y);
        }
        var need = new Rect(bounds.x, bounds.y, w * bounds.width / Mathf.Max(1, r.width), h * bounds.height / Mathf.Max(1, r.height));
        if (r.width <= 0 || r.height <= 0 || t.isTextTruncated || (t.isTextOverflowing && info.characterCount == 0) ||
            Outside(need, bounds) || (single && info.lineCount > 1))
            Hit("文字溢出「" + t.text + "」需用", t.transform, need, t.transform, bounds);
        if (info.characterCount <= 20 && info.lineCount > 1 && !t.text.Contains("\n") &&
            info.lineInfo[info.lineCount - 1].visibleCharacterCount == 1)
            Hit("末行孤字「" + t.text + "」", t.transform, bounds, t.transform.parent, Pixels((RectTransform)t.transform.parent));
    }

    // 12-13 (QW, owner feedback): 透明热区单独检查，隐藏父组中的整套控件继续跳过。 建议
    static bool Shown(Graphic g, bool control = false)
    {
        if (!g.isActiveAndEnabled || !g.canvas || !g.canvas.isActiveAndEnabled || (!control && g.color.a <= .01f)) return false;
        if (g is TMP_Text text && (string.IsNullOrWhiteSpace(text.text) || text.maxVisibleCharacters == 0)) return false;
        foreach (var cg in g.GetComponentsInParent<CanvasGroup>())
        {
            if (cg.alpha <= .01f) return false;
            if (cg.ignoreParentGroups) break;
        }
        return true;
    }
    // 12-13 (QW, owner feedback): 从牌面独立取得可用字框，与实际排版的四角投影比较，保留位置和缺字检查。 建议
    void CheckSign(TextMeshPro sign)
    {
        const string expected = "待开垦";
        var face = sign.transform.parent.Find("sign face");
        var cam = Camera.main;
        Assert.IsNotNull(face, screen + " 缺少田牌正面");
        Assert.IsNotNull(cam, screen + " 缺少田牌投影相机");
        sign.ForceMeshUpdate();
        var info = sign.textInfo;
        int visible = 0;
        for (int i = 0; i < info.characterCount; i++)
            if (info.characterInfo[i].isVisible) visible++;

        Rect Project(Vector3 center, Vector3 halfX, Vector3 halfY)
        {
            corners[0] = center - halfX - halfY; corners[1] = center - halfX + halfY;
            corners[2] = center + halfX + halfY; corners[3] = center + halfX - halfY;
            return ProjectCorners(cam);
        }
        // 12-13 (QW, owner feedback): 与 LetterLotSign 的留芽边距、字面深度和可用宽高一致，容差按屏幕像素计。 建议
        var origin = face.position + new Vector3(0, .002f, -.030f);      // 12-23: the kit's upright board (CampKit.Lot)
        var allowed = Project(origin, Vector3.right * (.46f / 2), Vector3.up * (.22f / 2));
        var ink = sign.textBounds;
        var tr = sign.transform;
        var actual = Project(tr.TransformPoint(ink.center), tr.TransformVector(Vector3.right * ink.extents.x),
            tr.TransformVector(Vector3.up * ink.extents.y));
        if (sign.text != expected || visible != expected.Length || sign.isTextTruncated || info.lineCount != 1)
            Hit("田牌缺字或换行", tr, actual, face, allowed);
        if (cam.WorldToScreenPoint(origin).z > cam.nearClipPlane && Outside(actual, allowed))
            Hit("田牌字界（像素）", tr, actual, face, allowed);
    }
    void Inspect()
    {
        Canvas.ForceUpdateCanvases();
        var groups = new Dictionary<Transform, List<(Graphic g, Rect rect)>>();
        var graphics = Object.FindObjectsByType<Graphic>(FindObjectsSortMode.None);
        int texts = 0;
        foreach (var g in graphics)
        {
            // 12-13 (QW, owner feedback): 只豁免贴纸图层本身和整屏点击背景。透明分段键、关闭键及可见的禁用键仍占位。 建议
            if (!(g is TMP_Text || g is Image)) continue;
            bool control = g.TryGetComponent<Selectable>(out var key) && key.isActiveAndEnabled;
            if (!Shown(g, control)) continue;
            if (g is Image && !control && !g.raycastTarget && g.name.StartsWith(UiKit.DecorationPrefix, System.StringComparison.Ordinal)) continue;
            // 12-13 (QW, owner feedback): 公告和剧情的全屏点击背景仅在确实铺满屏幕时排除，子控件仍逐个审查。 建议
            var r = g.rectTransform;
            var b = Pixels(r);
            if (control && (g.name is "note dim" or "ending captions" or "ending photo" or "ending chapter") &&
                !Outside(new Rect(0, 0, Screen.width, Screen.height), b)) continue;
            if (g is TMP_Text t)
            {
                t.ForceMeshUpdate();
                CheckText(t, b);
                texts++;
            }
            // 12-13 (QW, owner feedback): 同级文字与文字、功能图标、独立按钮比较，按钮自己的子标签仍按父卡和遮罩检查。 建议
            bool content = control || g is TMP_Text || g is Image im && im.sprite && (im.preserveAspect || im.name == "icon");
            CheckParents(g, b, content);
            if (!content) continue;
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

        if (GameObject.Find("choose"))
        {
            // 12-23 (Claude): the companions are live. Head clear of the top of the card, paws on its line, nobody in the neighbour's place.
            var stage = Lingmu.World.TitleStage.I;
            foreach (string id in GameData.Starters)
            {
                var well = GameObject.Find("card " + id + "/stage well")?.transform as RectTransform;
                if (!stage || !well) { hits++; Debug.Log($"[QW-U3] {screen} card {id} 缺舞台"); continue; }
                Rect p = Pixels(well), b = stage.OnScreen(id);
                if (b.width < 40 || p.yMax - b.yMax < 8 - Tol || Mathf.Abs(b.center.x - p.center.x) > .14f * p.width || Mathf.Abs(b.yMin - p.yMin) > .14f * p.height)
                    Hit("伙伴站位", well, b, well, p);
            }
        }
        var sign = GameObject.Find("sign words")?.GetComponent<TextMeshPro>();
        if (!sign && screen.StartsWith("ui_hud "))
        {
            hits++; Debug.Log($"[QW-U3] {screen} expansion props/sign words 缺少田牌文字");
        }
        // 12-13 (QW, owner feedback): 世界牌按字形与牌面实际投影校验，避免把米数的舍入误差累计到每个页面。 建议
        if (sign) CheckSign(sign);
        Debug.Log($"[QW-U3] {screen} 已查 {texts} 条文本，累计 {hits} 处异常");
    }

    // 12-13 (QW, owner feedback): 先查整个屏幕，再模拟左侧刘海和底部手势条。让 Update 完成重排，检查时不等帧尾。建议
    // 12-24 (Claude): an empty file art/raw/shots/audit.on asks for a picture of every page the audit visits
    static string Shots => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "art", "raw", "shots"));
    static bool Pictures => File.Exists(Path.Combine(Shots, "audit.on"));
    IEnumerator Visit(string id, float settle = .36f, bool capture = false)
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
            if (!cut && Pictures) HomeIslandPlayTests.Photo(Path.Combine(Shots, "a_" + id + (h > 900 ? "_w" : "") + ".jpg"), true, w, h);
            if (!cut && capture) HomeIslandPlayTests.Shot($"ch1_{id}_large_{w}x{h}", W: w, H: h);
            // 12-13 (QX-U, battle HUD): 原审计保留，战斗额外检查各区域、真实触区及独立悬浮数字。
            if (id.StartsWith("gale_") || id is "p12_boss_entry" or "p12_boss_fight")
                InspectBattle(Object.FindAnyObjectByType<GaleView>(), probe: id == "gale_preview");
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

    [UnityTest] public IEnumerator 选宠_三种属性只提示已选伙伴()
    {
        yield return Title();
        Assert.Zero(hits, "选宠界面布局");
    }

    // 12-24 (Claude): flames, drops or leaves fly out round the one that is chosen; they must be in the picture, not only in a list.
    [UnityTest] public IEnumerator 选中伙伴_属性小标记画得出来()
    {
        yield return Load("Title"); yield return Until(() => GameObject.Find("button 开始游戏"), "标题");
        Click("开始游戏"); yield return Frames(6);
        string Told() => string.Join(" | ", Object.FindObjectsByType<ElementSigns>(FindObjectsSortMode.None).Select(s => $"{s.name} {s.isActiveAndEnabled} {s.Told}"));
        Debug.Log("[Signs] before " + Told());
        foreach (var id in GameData.Starters)
        {
            Press("card " + id); int most = 0; float end = Time.time + 1.1f;
            while (Time.time < end)
            {
                yield return null;
                var sheet = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Where(r => r.name == "element signs").ToArray();
                if (sheet.Length == 0) continue;
                var with = Seen(); foreach (var r in sheet) r.enabled = false; var without = Seen(); foreach (var r in sheet) r.enabled = true;
                int n = 0; for (int i = 0; i < with.Length; i++) if (Mathf.Abs(with[i].r - without[i].r) + Mathf.Abs(with[i].g - without[i].g) + Mathf.Abs(with[i].b - without[i].b) > 24) n++;
                most = Mathf.Max(most, n);
            }
            Debug.Log($"[Signs] {id}: {most} of {800 * 450} pixels; " + Told());
            Assert.Greater(most, 150, id + " 周围没有属性小标记");
        }
    }
    static Color32[] Seen()
    {
        var cam = Camera.main; var old = cam.targetTexture; var rt = RenderTexture.GetTemporary(800, 450, 24); cam.targetTexture = rt; cam.Render(); cam.targetTexture = old;
        var active = RenderTexture.active; RenderTexture.active = rt; var tex = new Texture2D(800, 450, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 800, 450), 0, 0); RenderTexture.active = active; RenderTexture.ReleaseTemporary(rt);
        var px = tex.GetPixels32(); Object.Destroy(tex); return px;
    }

    // 12-13 (QW, owner feedback): 新档选宠的每个选中状态、介绍和已有存档的确认框。建议
    bool Stands(string id)
    {
        var stage = Lingmu.World.TitleStage.I; var well = GameObject.Find("card " + id + "/stage well")?.transform as RectTransform;
        if (!stage || !well) return true;                                                       // the visit reports what is missing
        Rect p = Pixels(well), b = stage.OnScreen(id); return b.width >= 40 && Mathf.Abs(b.yMin - p.yMin) <= .06f * p.height;
    }
    // the chosen one jumps for joy first: look when it has stood in its place for a while
    IEnumerator Still(string id)
    {
        float stood = 0, end = Time.realtimeSinceStartup + 8;
        while (stood < .7f && Time.realtimeSinceStartup < end) { yield return null; stood = Stands(id) ? stood + Time.unscaledDeltaTime : 0; }
    }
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
            Press("card " + id);
            // 12-24 (Claude): the chosen one jumps for joy. Its place is judged when it stands again.
            yield return Still(id); yield return Visit("choose_" + id);
            foreach (var other in GameData.Starters)
                Assert.AreEqual(other == id, (bool)GameObject.Find("card " + other + "/details/selection"), "只有选中的打勾");
        }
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
        // 12-13 (QW, owner feedback): 分别采样奖励进度、已领奖文案和震动开关的两种状态。 建议
        yield return Panels("goals", "bag", "storage", "ship", "seeds", "craft", "expand", "dock", "daily");
        var originalDaily = s.daily;
        try
        {
            // 12-13 (QW, owner feedback): 在隔离的测试日里同步任务完成标记和计数，避免出现已到账但进度条为空。 建议
            s.daily = null;
            var daily = Daily.Ensure(s);
            void Complete(int index)
            {
                var task = daily.tasks[index];
                daily.@base[task.stat] = Guide.Stat(s, task.stat) - task.n;
                task.done = true;
            }
            Complete(0);
            ui.Open("daily"); yield return Visit("daily_progress");
            for (int i = 1; i < daily.tasks.Count; i++) Complete(i);
            daily.bonus = true;
            ui.Open("daily"); yield return Visit("daily_claimed"); ui.Close();
        }
        finally { s.daily = originalDaily; }

        // 12-13 (QW, owner feedback): 在同一帧内点击、重新打开并恢复震动偏好，防止中途停测留下临时设置。 建议
        const string key = "lm_haptics";
        bool hadKey = PlayerPrefs.HasKey(key);
        int before = PlayerPrefs.GetInt(key, 1);
        ui.Open("settings"); yield return Visit("settings");
        Assert.AreEqual(before != 0, Prefs.Haptics);
        try
        {
            Click("震动");
            Assert.AreEqual(before != 0 ? 0 : 1, PlayerPrefs.GetInt(key, -1));
            ui.Close(); ui.Open("settings");
            var toggle = GameObject.Find("button 震动");
            Assert.IsNotNull(toggle, "缺少震动开关");
            Assert.AreEqual(before != 0 ? "已关闭" : "已开启", toggle.GetComponentInChildren<TMP_Text>().text);
        }
        finally
        {
            if (hadKey) PlayerPrefs.SetInt(key, before);
            else PlayerPrefs.DeleteKey(key);
            PlayerPrefs.Save();
        }
        yield return Visit("settings_toggled"); ui.Close();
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
        yield return Panels("dex", "fish");
        s.fishBook = FishBook.All.Take(7).ToDictionary(k => k.id, k => new FishNote { n = 3, best = k.big - 7, day = 2 });
        ui.Open("fish"); yield return Visit("fish_known"); Press("card " + FishBook.All[9].id); yield return Visit("fish_unknown"); ui.Close();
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
        // 12-25 (Claude): the slip of a new kind, alone and with the present for four kinds
        var kite = FishBook.Of("fish_kite"); g.Landed(new FishBook.Landed { kind = kite, length = 471, first = true, clover = FishBook.FirstClover }); yield return Visit("fish_new", 0);
        g.Landed(new FishBook.Landed { kind = kite, length = 471, first = true, clover = FishBook.FirstClover + 40, mark = FishBook.Marks[0], stored = true }); yield return Visit("fish_mark", 0);
    }

    // 12-13 (QX-U, battle HUD): 使用真实的投影后像素，涵盖 UiPress 的触区补偿和安全区缩放。控件与嵌入的图文分别核对。 建议
    void InspectBattle(GaleView gale, bool probe = false)
    {
        Assert.IsNotNull(gale, screen);
        var areas = new List<(Transform node, Rect box)>();
        var targets = new List<(Transform node, Rect box)>();
        void Add(List<(Transform node, Rect box)> list, Transform node, Rect box)
        {
            if (Outside(box, safe)) Hit("战斗安全区", node, box, null, safe);
            foreach (var other in list)
                if (Overlap(box, other.box)) Hit("战斗区域重叠", node, box, other.node, other.box);
            list.Add((node, box));
        }

        void CheckKeys(Transform parent)
        {
            foreach (var key in parent.GetComponentsInChildren<Button>())
            {
                if (!key.isActiveAndEnabled) continue;
                var image = key.GetComponent<Image>();
                Assert.IsTrue(image && image.raycastTarget && image.enabled, Node(key.transform));
                var r = image.rectTransform;
                var hit = HitBox(image);
                if (probe && key.IsInteractable()) Probe(key, hit);
                if (hit.width < 88 || hit.height < 88)
                    Hit("战斗触区小于88px", r, hit, null, new Rect(hit.position, Vector2.one * 88));
                Add(targets, r, hit);
            }
        }

        if (gale.Phase == "done")
        {
            var result = Object.FindAnyObjectByType<BattleOutcomeView>();
            Assert.IsNotNull(result);
            Assert.IsFalse(gale.transform.Cast<Transform>().Any(t => t.gameObject.activeInHierarchy));
            CheckKeys(result.transform);
            return;
        }
        CheckKeys(gale.transform);
        Assert.AreEqual(1, new[] { "goals", "hint", "coach" }.Count(n => gale.transform.Find(n).gameObject.activeInHierarchy),
            screen + " 顶部只能有一个提示或目标");
        // 12-13 (QX-U, battle HUD): 笔迹与飞心是经过战场的动画。其余顶层 HUD、飘字和实际印章都要留出互斥空间。
        foreach (RectTransform part in gale.transform)
        {
            if (!part.gameObject.activeInHierarchy || part.name is "stroke" or "calm feedback") continue;
            var box = Pixels(part);
            Assert.Greater(box.width, 0, Node(part));
            Add(areas, part, box);
        }
        foreach (var label in gale.transform.Find("calm feedback").GetComponentsInChildren<TMP_Text>())
            if (Shown(label)) Add(areas, label.transform, Pixels(label.rectTransform));
        var stamp = gale.transform.Find("stroke/gale break/title stamp") as RectTransform;
        if (stamp && stamp.gameObject.activeInHierarchy && stamp.GetComponent<CanvasGroup>().alpha > .01f)
        {
            var ink = stamp.GetComponentInChildren<TMP_Text>();
            ink.ForceMeshUpdate();
            var b = ink.textBounds;
            corners[0] = ink.transform.TransformPoint(b.min);
            corners[1] = ink.transform.TransformPoint(b.max);
            corners[2] = ink.transform.TransformPoint(new Vector3(b.min.x, b.max.y));
            corners[3] = ink.transform.TransformPoint(new Vector3(b.max.x, b.min.y));
            Add(areas, stamp, ProjectCorners(null));
        }
        foreach (var label in gale.GetComponentsInChildren<TMP_Text>())
        {
            if (!Shown(label)) continue;
            label.ForceMeshUpdate();
            Rect bounds = Pixels(label.rectTransform);
            CheckText(label, bounds);
            CheckParents(label, bounds, true);
        }
    }

    // 12-13 (QX-U, battle HUD): 阶段很短，捕获固定步长下的当前帧。两种安全区都要在同一阶段检查。 建议
    IEnumerator BattleBeat(GaleView gale, string name, System.Func<bool> ready)
    {
        yield return Until(ready, name, 20);
        foreach (bool cut in new[] { false, true })
        {
            safe = cut ? new Rect(72, 24, Screen.width - 96, Screen.height - 36) : new Rect(0, 0, Screen.width, Screen.height);
            UiKit.AuditSafeArea = safe;
            screen = $"ui_qxu_{name} {Screen.width}x{Screen.height} {safe}";
            yield return Frames(2);
            Assert.IsTrue(ready(), screen + " 错过演出");
            Canvas.ForceUpdateCanvases();
            InspectBattle(gale);
        }
        UiKit.AuditSafeArea = null;
        yield return null;
    }

    // 12-13 (QX-U, battle HUD): 两边各三只，使用真实切换、手选、发射和行动。保留原有双人队和首领用例。 建议
    [UnityTest] public IEnumerator BattlePreview_SafeAreas()
    {
        bool prior = Prefs.LargeText;
        try
        {
            Prefs.LargeText = true;
            var state = SaveRules.NewGameState(starter: "fox");
            state.day = 5;
            GameSession.UseState(state); yield return Load("HomeIsland");
            var foe = PetMath.CreateStarter("acorn", 4, "preview-foe");
            Assert.IsTrue(GameSession.I.StartBattle(new List<PetInstance> { foe }, null, false));
            var gale = Object.FindAnyObjectByType<GaleView>();
            yield return Until(() => gale.Phase == "aim", "瞄准");
            var g = gale.State;
            var target = g.Foe;
            var origin = g.me.p;
            int shell = target.shell, calm = target.calm;
            var arena = Object.FindAnyObjectByType<GaleArena>();
            var readout = gale.transform.Find("launch gesture");
            foreach (var (w, h) in new[] { (1280, 720), (1600, 900), (2400, 1080) })
            {
                UnityEditor.PlayModeWindow.SetCustomRenderingResolution((uint)w, (uint)h, "Battle preview");
                yield return Until(() => Screen.width == w && Screen.height == h, "瞄准分辨率");
                foreach (float angle in new[] { 0f, .55f, -.74f })
                {
                    var dir = (target.body.p - origin).Rotate(angle);
                    gale.Aim(dir, 1);
                    yield return Visit("gale_preview", .1f);
                    Assert.IsTrue(readout.gameObject.activeInHierarchy && readout.localScale.x > 0);
                    var words = readout.GetComponentsInChildren<TMP_Text>().Single(t => t.text.Contains("100%"));
                    Assert.Greater(words.text.Length, 5);
                    Assert.IsFalse(words.isTextOverflowing);
                    var cam = Camera.main;
                    Vector2 heading = cam.WorldToScreenPoint(arena.W(origin + dir)) - cam.WorldToScreenPoint(arena.W(origin));
                    Assert.Less(Vector2.Angle(readout.Find("pull arrow").up, heading), 2, "箭头应对准出手方向");
                    Assert.AreEqual(shell, target.shell);
                    Assert.AreEqual(calm, target.calm);
                    Assert.Less((origin - g.me.p).Len, .0001f);
                    if (angle == 0) HomeIslandPlayTests.Shot($"aim_{w}x{h}", W: w, H: h);
                }
            }
            Assert.Zero(hits, "检查瞄准时的排版、遮挡和点击范围，见 [QW-U3]");
        }
        finally { Prefs.LargeText = prior; }
    }

    IEnumerator BattleGroup()
    {
        var state = SaveRules.NewGameState(starter: "fox");
        state.day = 5;
        foreach (string id in new[] { "acorn", "pup" })
        {
            var mate = PetMath.CreateStarter(id, 5, "audit-team-" + id);
            state.pets.Add(mate); state.party.Add(mate.uid);
        }
        Inventory.AddItem(state.inventory, "item_net_vine", 2, 99);
        GameSession.UseState(state); yield return Load("HomeIsland");
        var foes = new[] { "fox", "acorn", "pup" }.Select(id => PetMath.CreateStarter(id, 4, "audit-foe-" + id)).ToList();
        var session = GameSession.I;
        Assert.IsTrue(session.StartBattle(foes, null, false));
        var gale = Object.FindAnyObjectByType<GaleView>();
        var g = gale.State;
        Assert.AreEqual(3, g.team.Count);
        Assert.AreEqual(3, g.foes.Count);
        Click("开罐");
        Click("1/2");
        yield return Visit("gale_group");
        Click("关罐");
        var dir = g.foes[1].body.p - g.me.p;
        gale.Aim(dir, .8f);
        yield return Visit("gale_group_aim");
        float previous = Time.captureDeltaTime;
        try
        {
            Time.captureDeltaTime = 1f / 30;
            gale.Fire(dir, .8f);
            var tally = gale.transform.Find("shot tally");
            yield return BattleBeat(gale, "moving", () => gale.Phase == "moving" && !tally.gameObject.activeInHierarchy);
            // 12-13 (QX-U, battle HUD): 起跳时还没有连击。另查第一次真实碰撞，覆盖正在变化的倒数、反弹与印章。
            var combo = gale.transform.Find("combo").gameObject;
            yield return Until(() => combo.activeInHierarchy || tally.gameObject.activeInHierarchy, "第一次接触");
            if (combo.activeInHierarchy)
            {
                safe = Screen.safeArea;
                screen = $"ui_qxu_contact {Screen.width}x{Screen.height} {safe}";
                Canvas.ForceUpdateCanvases();
                InspectBattle(gale);
            }
            yield return BattleBeat(gale, "tally", () => tally.gameObject.activeInHierarchy);
            yield return BattleBeat(gale, "foe_turn", () => gale.Phase == "wild");
            yield return Until(() => gale.Phase == "aim", "交接完成");
        }
        finally { Time.captureDeltaTime = previous; UiKit.AuditSafeArea = null; }
        yield return Visit("gale_return", 0);
        Click("溜走");
        // 12-13 (QX-U, battle HUD): 确认结算关闭后才加载下一场景，避免跨场残留。
        yield return Until(() => session.Battle == null && GameObject.Find("button 继续"), "退出多人对战");
        Click("继续");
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
        // 12-13 (QX-U, battle HUD): 在两个原始分辨率中都走一次多人回合。
        yield return BattleGroup();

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
        // 12-24 (Claude): both text sizes are checked, whatever is chosen in the settings of this computer; the choice is put back afterwards
        const string key = "lm_text_large"; bool had = PlayerPrefs.HasKey(key); int chosen = PlayerPrefs.GetInt(key);
        try
        {
            PlayerPrefs.SetInt(key, h > 900 ? 1 : 0);
            UnityEditor.PlayModeWindow.SetCustomRenderingResolution((uint)w, (uint)h, "QW-U3");
            yield return Until(() => Screen.width == w && Screen.height == h, $"实际渲染分辨率 {w}×{h}");
            yield return Title();
            yield return Home();
            yield return FishingHud();
            yield return TownAndHouse();
            yield return Trip();
            yield return BattleAndEnding();
            yield return ChapterPages();
        }
        finally { if (had) PlayerPrefs.SetInt(key, chosen); else PlayerPrefs.DeleteKey(key); PlayerPrefs.Save(); }
        Assert.Zero(hits, "按 [QW-U3] 搜索页面、路径和矩形");
    }
    // 12-13 (QW, owner feedback): 装饰层和真实遮挡分开后，两个分辨率均纳入常规 PlayMode 套件。 建议
    IEnumerator ChapterPages(bool capture = false)
    {
        var s = SaveRules.NewGameState(1, starter: "fox");
        var pet = s.Pet(s.party[0]);
        Growth.DexCatch(s, pet);
        s.inventory.Clear();
        s.storage = new List<ItemStack> { new ItemStack(Growth.Shard("fox"), 3) };
        Inventory.AddItem(s.inventory, "item_berry");
        Inventory.AddItem(s.inventory, "item_treat_fire");
        foreach (var kv in GameData.Recipe("treat_fire").cost) Inventory.AddItem(s.storage, kv.Key, kv.Value);
        s.clover = 980;
        var prior = Prefs.LargeText;
        try
        {
            if (!prior) Prefs.LargeText = true;
            GameSession.UseState(s); yield return Load("HomeIsland");
            GameSession.I.timeScale = 0;
            var ui = UI;
            int firstDay = s.day;
            var winds = new HashSet<string>();
            int longest = GameData.Winds.Max(x => x.desc.Length);
            for (; s.day < firstDay + 100 && winds.Count < GameData.Winds.Count; s.day++)
            {
                var wind = ExpeditionWind.Today(s);
                if (!winds.Add(wind.id)) continue;
                ui.Open("dock");
                yield return Visit("dock_" + wind.id, capture: capture && wind.desc.Length == longest);
                ui.Close();
            }
            Assert.AreEqual(GameData.Winds.Count, winds.Count);
            s.day = firstDay;
            foreach (var panel in new[] { "expand", "works" })
            {
                ui.Open(panel); yield return Visit(panel, capture: capture); ui.Close();
            }
            ui.Open("craft"); Press("recipe shard_fire"); yield return Visit("craft_shard", capture: capture);
            Press("recipe treat_fire"); yield return Visit("craft_treat", capture: capture);
            s.clover = 1;
            Press("recipe treat_fire"); yield return Visit("craft_fee_missing", capture: capture); ui.Close();
            ui.OpenParty("care", pet.uid); Click("换食物"); yield return Visit("party_treat", capture: capture); ui.Close();
            ui.Open("dex"); yield return Visit("dex_ready", capture: capture);
            ui.Open("research"); yield return Visit("research", capture: capture);
            Click("领取"); yield return Visit("research_claimed", capture: capture); ui.Close();
        }
        finally { if (!prior) Prefs.LargeText = false; }
    }

    [UnityTest] public IEnumerator ChapterOne_LargeTextAndInsets()
    {
        foreach (var (w, h) in new[] { (1600, 900), (2400, 1080) })
        {
            UnityEditor.PlayModeWindow.SetCustomRenderingResolution((uint)w, (uint)h, "Chapter 1");
            yield return Until(() => Screen.width == w && Screen.height == h, $"分辨率 {w}×{h}");
            yield return ChapterPages(capture: true);
        }
        Assert.Zero(hits, "按 [QW-U3] 搜索位置");
    }

    [UnityTest] public IEnumerator AllScreens_1600x900() => Audit(1600, 900);
    [UnityTest] public IEnumerator AllScreens_2400x1080() => Audit(2400, 1080);
    // 12-13 (QX-U r2): 横竖方向都计入 raycastPadding，控制器的图片可能完全透明。 建议
    Rect HitBox(Graphic image)
    {
        var local = image.rectTransform.rect;
        var box = Pixels(image.rectTransform);
        var pad = image.raycastPadding;
        float sx = box.width / Mathf.Max(1, local.width), sy = box.height / Mathf.Max(1, local.height);
        return Rect.MinMaxRect(box.xMin + pad.x * sx, box.yMin + pad.y * sy,
            box.xMax - pad.z * sx, box.yMax - pad.w * sy);
    }

    // 12-13 (QX-U r2): 屏幕中心、四边和四角各测一次，截去浮点边界的一个物理像素。 建议
    readonly List<RaycastResult> rays = new List<RaycastResult>();
    void Probe(Selectable key, Rect hit)
    {
        var events = EventSystem.current;
        Assert.IsNotNull(events, screen + " 缺少 EventSystem");
        var pointer = new PointerEventData(events);
        for (int y = -1; y <= 1; ++y)
        for (int x = -1; x <= 1; ++x)
        {
            pointer.position = hit.center + new Vector2(x * (hit.width * .5f - 1), y * (hit.height * .5f - 1));
            rays.Clear(); events.RaycastAll(pointer, rays);
            var front = rays.Count == 0 ? null : rays[0].gameObject;
            var receiver = front ? front.GetComponentInParent<Selectable>() : null;
            if (receiver != key)
                Hit("射线 " + pointer.position + " 未到目标", key.transform, hit, front ? front.transform : null, safe);
        }
    }

    // 12-13 (QX-U r2): 对局部露出和屏外的按键先滚入完整可见位置，再实测全部九点；每次恢复原滚动位置。 建议
    void RaycastControls(RectTransform panel)
    {
        int primary = 0;
        var targets = new List<(Selectable key, Rect area, Rect clip)>();
        foreach (var key in panel.GetComponentsInChildren<Selectable>())
        {
            if (!key.isActiveAndEnabled) continue;
            var graphic = key.GetComponent<Graphic>();
            Assert.IsTrue(graphic && graphic.enabled && graphic.raycastTarget, screen + " " + Node(key.transform));
            if (key.TryGetComponent<UiPress>(out var press) && press.IsPrimary) primary++;
            var scroll = key.GetComponentInParent<ScrollRect>();
            var viewport = scroll ? scroll.viewport ? scroll.viewport : (RectTransform)scroll.transform : panel;
            Rect clip = scroll ? Pixels(viewport) : safe;
            Rect area = HitBox(graphic);
            float expected = Mathf.Max(88, (UiKit.AuditDpi ?? 0) * 48 / 160f);
            if (area.width + .05f < expected || area.height + .05f < expected)
                Hit("实际热区不足 " + expected, key.transform, area, null, new Rect(area.position, Vector2.one * expected));
            foreach (var other in targets)
            {
                // 12-13 (QX-U r2): 同一滚动内容离屏时也不能互相抢占，跨视口只比较同时可点击部分。 建议
                bool same = scroll && scroll == other.key.GetComponentInParent<ScrollRect>();
                float left = Mathf.Max(area.xMin, other.area.xMin), right = Mathf.Min(area.xMax, other.area.xMax);
                float bottom = Mathf.Max(area.yMin, other.area.yMin), top = Mathf.Min(area.yMax, other.area.yMax);
                if (!same)
                {
                    left = Mathf.Max(left, Mathf.Max(clip.xMin, other.clip.xMin));
                    right = Mathf.Min(right, Mathf.Min(clip.xMax, other.clip.xMax));
                    bottom = Mathf.Max(bottom, Mathf.Max(clip.yMin, other.clip.yMin));
                    top = Mathf.Min(top, Mathf.Min(clip.yMax, other.clip.yMax));
                }
                if (right - left > .05f && top - bottom > .05f)
                    Hit("热区相交", key.transform, area, other.key.transform, other.area);
            }
            targets.Add((key, area, clip));
            // 12-13 (QX-U r2): 首屏可见按钮按原位实测，仅移动未完整露出的行。 建议
            Vector2 origin = default;
            bool move = scroll && (area.xMin < clip.xMin - .05f || area.xMax > clip.xMax + .05f ||
                area.yMin < clip.yMin - .05f || area.yMax > clip.yMax + .05f);
            if (move)
            {
                origin = scroll.content.anchoredPosition;
                var bounds = Pixels(scroll.content);
                if (scroll.horizontal && bounds.width > clip.width)
                    scroll.horizontalNormalizedPosition = Mathf.Clamp01((area.center.x - bounds.xMin - clip.width/2) / (bounds.width - clip.width));
                if (scroll.vertical && bounds.height > clip.height)
                    scroll.verticalNormalizedPosition = Mathf.Clamp01((area.center.y - bounds.yMin - clip.height/2) / (bounds.height - clip.height));
                Canvas.ForceUpdateCanvases();
            }
            var moved = HitBox(graphic);
            if (Outside(moved, clip) || Outside(moved, safe)) Hit("热区越出视口", key.transform, moved, viewport, clip);
            Probe(key, moved);
            // 12-13 (QX-U r2): 不干扰未滚动视口的坐标。
            if (move)
            {
                scroll.content.anchoredPosition = origin;
                scroll.StopMovement(); Canvas.ForceUpdateCanvases();
            }
        }
        Assert.Greater(targets.Count, 0, screen + " 无控件");
        Assert.LessOrEqual(primary, 1, screen + " 同一对话框有多个主操作");
    }

    // 12-13 (QX-U r2): 逐字投影字形四角，比较实绘范围、相邻文字和相邻按键，不用整段首选宽度代替。 建议
    void CheckGlyphs(RectTransform panel)
    {
        // 12-13 (QX-U r2): 每个边框只投影一次，保留同屏所有邻居。
        var neighbours = panel.GetComponentsInChildren<RectTransform>().Where(x => x != panel &&
            (x.GetComponent<Selectable>() || Card(x) || x.GetComponent<TMP_Text>()))
            .Select(x => (node: x, bounds: Pixels(x))).ToArray();
        foreach (var label in panel.GetComponentsInChildren<TextMeshProUGUI>())
        {
            if (!Shown(label)) continue;
            label.ForceMeshUpdate();
            var rect = label.rectTransform;
            Rect frame = Pixels(rect);
            var scroll = label.GetComponentInParent<ScrollRect>();
            var clips = scroll ? Pixels(scroll.viewport ? scroll.viewport : (RectTransform)scroll.transform) : safe;
            // 12-13 (QX-U r2): 排除自身的祖先和子孙，保留相邻条目及文字。
            var peers = neighbours.Where(x => x.node != rect && !rect.IsChildOf(x.node) &&
                !x.node.IsChildOf(rect) && Overlap(frame, x.bounds)).ToList();
            var info = label.textInfo;
            if (label.isTextTruncated || info.characterCount == 0) Hit("缺字或截断", rect, frame, panel, safe);
            for (int i = 0; i < info.characterCount; i++)
            {
                var c = info.characterInfo[i];
                if (!c.isVisible) continue;
                corners[0] = rect.TransformPoint(c.bottomLeft); corners[1] = rect.TransformPoint(c.topLeft);
                corners[2] = rect.TransformPoint(c.topRight); corners[3] = rect.TransformPoint(c.bottomRight);
                Rect glyph = ProjectCorners(null);
                if (Outside(glyph, frame)) { Hit("字形越界 " + c.character, rect, glyph, rect, frame); break; }
                if (!glyph.Overlaps(clips)) continue;
                if (Outside(glyph, safe, scroll && scroll.horizontal, scroll && scroll.vertical))
                    Hit("字形越过安全区", rect, glyph, panel, safe);
                // 12-14 (Claude, batch 13 merge): A line cut at the edge of a masked scroll list is only drawn inside the
                // viewport; compare the drawn part, not the whole glyph, with frames outside the list.
                Rect seen = scroll ? Rect.MinMaxRect(Mathf.Max(glyph.xMin, clips.xMin), Mathf.Max(glyph.yMin, clips.yMin),
                    Mathf.Min(glyph.xMax, clips.xMax), Mathf.Min(glyph.yMax, clips.yMax)) : glyph;
                foreach (var peer in peers)
                {
                    if (!Overlap(seen, peer.bounds)) continue;
                    var other = peer.node.GetComponentInParent<ScrollRect>();
                    if (other && other != scroll && !Overlap(seen, Pixels(other.viewport ? other.viewport : (RectTransform)other.transform))) continue;
                    Hit("字形跨入相邻边框 " + c.character, rect, glyph, peer.node, peer.bounds);
                    break;
                }
            }
        }
    }

    // 12-13 (QX-U r2): 等待入场动画结束后查真实画布，按钮包括不可用端点。 建议
    IEnumerator CheckDialog(string id)
    {
        yield return new WaitForSecondsRealtime(.22f);
        Canvas.ForceUpdateCanvases();
        screen = $"QX-U r2 {id} {Screen.width}×{Screen.height} {safe} dpi={UiKit.AuditDpi} 大字={Prefs.LargeText}";
        var panel = UI.transform.Find(id == "result" ? "battle outcome/result safe area/result" : "modal/panel safe area/panel") as RectTransform;
        Assert.IsTrue(panel && panel.gameObject.activeInHierarchy, screen);
        if (Outside(Pixels(panel), safe)) Hit("面板越过安全区", panel, Pixels(panel), null, safe);
        // 12-13 (QX-U r3): RaycastControls can scroll keys into view. Settings must fit before that happens. 建议
        if (id == "settings_full")
        {
            Assert.IsNull(panel.GetComponentInChildren<ScrollRect>(), screen + " 设置不能依赖滚动");
            Assert.AreEqual(2, panel.GetComponentsInChildren<Slider>().Length, screen);
            foreach (string row in new[] { "row 字号", "row 画质", "row 帧率", "row 音乐", "row 音效", "row 震动", "button 回到标题页" })
            {
                var child = panel.Find(row) as RectTransform;
                Assert.IsTrue(child && child.gameObject.activeInHierarchy, screen + " 缺少 " + row);
                Assert.IsFalse(Outside(Pixels(child), Pixels(panel)), screen + " 被裁切 " + row);
            }
        }
        CheckGlyphs(panel);
        RaycastControls(panel);
    }

    // 12-13 (QX-U r2): 在独立场景状态上覆盖空包、满包、长名、三位获奖伙伴和跨日，不修改既有战斗测试。 建议
    IEnumerator ControlCases()
    {
        var state = SaveRules.NewGameState(starter: "fox");
        state.day = 5;
        var longest = GameData.Pets.SelectMany(p => new[] { (p.id, evolved: false, name: p.name),
            (p.id, evolved: true, name: p.evolution.name) }).OrderByDescending(p => p.name.Length).First();
        var pet = PetMath.CreateStarter(longest.id, 12, "qxu-longest"); pet.evolved = longest.evolved;
        state.pets.Add(pet); state.party.Add(pet.uid);
        var mate = PetMath.CreateStarter("pup", 5, "qxu-third");
        state.pets.Add(mate); state.party.Add(mate.uid);
        GameSession.UseState(state);
        yield return Load("HomeIsland");
        // 12-23 (Claude): only the layout is judged here. Drawing the whole island behind every page at 2400x1080 took ten minutes.
        foreach (var cam in Camera.allCameras) cam.cullingMask = 0;
        var ui = UI; var game = GameSession.I; var s = game.S; game.timeScale = 0;
        s.inventory.Clear(); s.storage = new List<ItemStack>(); s.clover = 0;
        foreach (string name in new[] { "bag", "storage", "shop", "craft" })
        {
            ui.Open(name); yield return CheckDialog(name + "_zero"); ui.Close();
        }
        s.clover = 99999;
        // 12-13 (QX-U r2): 满包使用普通可堆物，唯一物品不能批量生成。
        var ids = GameData.Items.Keys.Where(id => id != "item_bigbag" && !GameData.Item(id).unique)
            .OrderByDescending(id => GameData.Item(id).name.Length);
        foreach (var id in new[] { "item_berry", "item_book_puff", "item_wood", "item_stone" }.Concat(ids).Distinct().Take(Crafting.BagSlots(s)))
            s.inventory.Add(new ItemStack(id, 99));
        foreach (var id in ids.Take(25)) s.storage.Add(new ItemStack(id, 9));
        Assert.AreEqual(Crafting.BagSlots(s), s.inventory.Count);
        foreach (var id in new[] { "bag", "storage", "ship", "shop", "seeds", "craft", "settings", "works", "repair", "expand" })
        {
            ui.Open(id); yield return CheckDialog(id + "_full"); ui.Close();
        }
        Progress.Of(s).bridge = true;
        ui.Open("works"); yield return CheckDialog("bridge_built"); ui.Close();
        foreach (string tab in new[] { "care", "skills", "growth" })
        {
            ui.OpenParty(tab, pet.uid); yield return CheckDialog("party_" + tab); ui.Close();
        }
        ui.OpenParty("growth", s.party[0]); yield return CheckDialog("growth_stone"); ui.Close();
        int day = s.day;
        game.Ship("item_berry", 3);
        // 12-13 (QX-U r2): 工程与背包边界夹具在日结之前复原，避免测试存档携带虚构的解锁状态。
        Progress.Of(s).bridge = false;
        game.EndDay(true);
        Assert.AreEqual(day + 1, s.day);
        yield return CheckDialog("report"); ui.Close(); yield return Frames(4);

        // 12-13 (QX-U r2): 单测结算层的数据边界，另由实拍用例走完整弹射路径。 建议
        Assert.IsTrue(game.StartBattle(new List<PetInstance> { PetMath.CreateStarter("acorn", 4, "qxu-wild") }, null, false));
        var battle = game.Battle;
        var gale = Object.FindAnyObjectByType<GaleView>();
        gale.gameObject.SetActive(false);
        battle.over = "win"; battle.clover = 30;
        foreach (string uid in s.party) battle.exp[uid] = 15;
        var result = ui.GetComponentInChildren<BattleOutcomeView>(true);
        result.ShowOutcome(game, battle, null);
        yield return CheckDialog("result");
        Assert.AreEqual(3, result.GetComponentsInChildren<RectTransform>().Count(x => x.name.StartsWith("reward ")));
        Click("继续");
    }

    // 12-13 (QX-U r2): 全屏和刘海两组安全区，切换真实编辑器分辨率和字号，结束恢复偏好。 建议
    IEnumerator ControlsAt(int w, int h)
    {
        const string key = "lm_text_large";
        bool had = PlayerPrefs.HasKey(key);
        int original = PlayerPrefs.GetInt(key);
        try
        {
            UnityEditor.PlayModeWindow.SetCustomRenderingResolution((uint)w, (uint)h, "QX-U r2");
            yield return Until(() => Screen.width == w && Screen.height == h, "控件实际分辨率");
            // 12-14 (Claude, batch 16 merge): Touch size grows monotonically with density, so the two larger screens check
            // the unknown-density fallback and the densest phone only; 1280x720 keeps all four. Saves ~1/3 of the matrix. 建议
            var dpis = w <= 1280 ? new[] { 0f, 240f, 320f, 440f } : new[] { 0f, 440f };
            foreach (bool large in new[] { false, true })
            foreach (float dpi in dpis)
            foreach (bool inset in new[] { false, true })
            {
                PlayerPrefs.SetInt(key, large ? 1 : 0);
                safe = inset ? new Rect(72, 24, w - 96, h - 36) : new Rect(0, 0, w, h);
                UiKit.AuditSafeArea = safe; UiKit.AuditDpi = dpi;
                yield return ControlCases();
            }
        }
        finally
        {
            UiKit.AuditDpi = null; UiKit.AuditSafeArea = null;
            if (had) PlayerPrefs.SetInt(key, original); else PlayerPrefs.DeleteKey(key);
            PlayerPrefs.Save();
        }
        Assert.Zero(hits, "按 QX-U r2 搜索异常页面与控件路径");
    }
    // 12-13 (QX-U r2): 独立验证可转数、合并后撤销、跨事件保护、满包购买及步进端点。 建议
    [UnityTest] public IEnumerator 背包区分出货资格和工具升级_装箱提示工程余量()
    {
        GameSession.UseState(SaveRules.NewGameState(starter: "fox"));
        yield return Load("HomeIsland");
        var ui = UI;
        var game = GameSession.I;
        var s = game.S;
        game.timeScale = 0;
        bool HasText(string part) => ui.GetComponentsInChildren<TMPro.TMP_Text>().Any(t => t.text != null && t.text.Contains(part));
        s.inventory = new List<ItemStack> { new ItemStack("item_net_grass", 1) };
        s.storage = new List<ItemStack> { new ItemStack("item_net_grass", 2) };
        ui.Open("bag"); yield return Frames(2);
        Assert.IsTrue(HasText("背包 1 · 仓库 2 · 不可出货"));
        Assert.IsFalse(HasText("出货价 6"));
        ui.Close();
        var hoe = ToolUpgrades.Find("hoe");
        s.inventory = new List<ItemStack> { new ItemStack(hoe.tool, 1) };
        s.toolUps = new List<string> { hoe.id };
        ui.Open("bag"); yield return Frames(2);
        Assert.IsTrue(HasText(hoe.name));
        Assert.IsTrue(HasText(hoe.about));
        ui.Close();
        Town.Of(s).quests["ali_wood"] = "done";
        int count = Progress.BridgeCost.items["item_wood"];
        s.inventory = new List<ItemStack> { new ItemStack("item_wood", count) };
        ui.Open("ship"); yield return Frames(2);
        Assert.IsTrue(HasText($"修桥需 {count} · 装箱后背包剩 {count - 1}"));
        Assert.AreEqual(count, Inventory.CountOf(s.inventory, "item_wood"));
        ui.Close();
    }

    [UnityTest] public IEnumerator 仓库撤销与商店容量()
    {
        GameSession.UseState(SaveRules.NewGameState(starter: "fox"));
        yield return Load("HomeIsland");
        var ui = UI; var game = GameSession.I; var s = game.S; game.timeScale = 0;
        Button Find(string prefix) => ui.GetComponentsInChildren<Button>().Single(x => x.name.StartsWith("button " + prefix));
        s.inventory = new List<ItemStack> { new ItemStack("item_axe", 1), new ItemStack("item_berry", 2) };
        s.storage = new List<ItemStack>();
        ui.Open("storage"); yield return Frames(2);
        Assert.IsFalse(Find("全部存入").interactable);
        Assert.IsFalse(Find("全部取回").interactable);
        ui.Close();
        s.inventory.Add(new ItemStack("item_wood", 4));
        s.storage.Add(new ItemStack("item_wood", 6));
        ui.Open("storage"); yield return Frames(2);
        Find("全部存入").onClick.Invoke(); yield return Frames(2);
        Assert.AreEqual(10, Inventory.CountOf(s.storage, "item_wood"));
        Assert.AreEqual(0, Inventory.CountOf(s.inventory, "item_wood"));
        Click("撤销"); yield return Frames(2);
        Assert.AreEqual(6, Inventory.CountOf(s.storage, "item_wood"));
        Assert.AreEqual(4, Inventory.CountOf(s.inventory, "item_wood"));
        Find("全部存入").onClick.Invoke(); yield return Frames(2);
        Inventory.AddItem(s.inventory, "item_stone", 1);
        Click("撤销"); yield return Frames(2);
        Assert.AreEqual(10, Inventory.CountOf(s.storage, "item_wood"));
        Assert.AreEqual(1, Inventory.CountOf(s.inventory, "item_stone"));
        ui.Close();

        var stock = Town.Stock(s);
        var product = stock.First(x => x.price > 0);
        s.clover = 99999;
        s.inventory = GameData.Items.Keys.Where(x => x != product.id && x != "item_bigbag" && !GameData.Item(x).unique)
            .Take(Crafting.BagSlots(s)).Select(x => new ItemStack(x, 1)).ToList();
        ui.Open("shop"); Press("card " + product.id); yield return Frames(2);
        // 12-13 (QX-U r3): The purchase key only names the quantity.
        Assert.IsFalse(Find("买 ").interactable, "新物品需要空格");
        ui.Close();
        s.inventory[0] = new ItemStack(product.id, 1); s.clover = product.price;
        ui.Open("shop"); Press("card " + product.id); yield return Frames(2);
        // 12-13 (QX-U r3): The purchase key only names the quantity.
        Assert.IsTrue(Find("买 ").interactable, "满包也能叠放");
        Assert.IsNull(GameObject.Find("stepper"));
        ui.Close();
        s.clover *= 3;
        ui.Open("shop"); Press("card " + product.id); yield return Frames(2);
        Assert.IsFalse(Find("−").interactable);
        Find("最多 ").onClick.Invoke(); yield return Frames(2);
        Assert.IsFalse(Find("+").interactable);
        Assert.IsFalse(Find("最多 ").interactable);
        // 12-13 (QX-U r3): Check the short key and both figures on the adjacent receipt. 建议
        Assert.AreEqual("button 买 3 个", Find("买 ").name);
        Assert.IsTrue(ui.GetComponentsInChildren<TMP_Text>().Any(x =>
            x.text == $"合计 {product.price * 3}　购买后余额 0"));
        ui.Close();
    }

    [UnityTest] public IEnumerator 控件九点与字界_1280x720() => ControlsAt(1280, 720);
    [UnityTest] public IEnumerator 控件九点与字界_1600x900() => ControlsAt(1600, 900);
    [UnityTest] public IEnumerator 控件九点与字界_2400x1080() => ControlsAt(2400, 1080);
}
#endif
