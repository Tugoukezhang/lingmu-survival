using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Lingmu.Game;
using Lingmu.Rules;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static Lingmu.UI.UiKit;

namespace Lingmu.UI
{
    public class TitleUI : MonoBehaviour
    {
        public const string GameName = "暖云", EnglishName = "Warm Cloud", Subtitle = "云朵上，有个暖暖的家";
        static readonly Dictionary<string, string> Traits = new Dictionary<string, string>
        { { "acorn", "结实耐打，防御最高" }, { "shark", "活泼均衡，攻守兼备" }, { "fox", "机灵敏捷，攻击最高" } };
        public Canvas canvas;
        // 12-12 (QR, review round 9): Separate the full-screen scenery from the safe area for taps and text. 建议
        RectTransform root, screen, page;
        UnityEngine.Rect lastSafe;
        Vector2Int lastScreen;
        string picked;
        GameState saved;
        static bool splashShown;

        void Start()
        {
            if (!FindAnyObjectByType<EventSystem>()) new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            gameObject.layer = 5; canvas = gameObject.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var sc = gameObject.AddComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            sc.referenceResolution = new Vector2(1920, 1080); sc.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            gameObject.AddComponent<GraphicRaycaster>(); root = Rect("title", transform).Fill();
            var st = GameSession.Store.Load(() => null); saved = st.source != "new" ? st.state : null;
            // 12-12 (QT, precision round): Warm shared cuts over the advice and title frames before opening a card. 建议
            Show(splashShown ? "title" : "advice");
            StartCoroutine(WarmPaper());
        }
        // 12-12 (QR, review round 9): Respond to changed insets before capture. Keep background art and the advice tap surface full bleed. 建议
        void FitPage()
        {
            lastSafe = Screen.safeArea; lastScreen = new Vector2Int(Screen.width, Screen.height);
            FitSafe(page);
        }
        void Update()
        {
            if (page && (Screen.safeArea != lastSafe || lastScreen.x != Screen.width || lastScreen.y != Screen.height)) FitPage();
        }
        void Show(string step)
        {
            if (screen) { screen.gameObject.SetActive(false); Destroy(screen.gameObject); }
            screen = Rect(step, root).Fill();
            if (step != "title")
            {
                var veil = Rect("veil", screen).Fill().gameObject.AddComponent<Image>();
                // 12-12 (QT, precision round): Set the restart warning on the same modal scrim as the rest of the game. 建议
                veil.color = step == "confirm" ? Scrim : new Color(.98f, .97f, .93f, step == "advice" ? .9f : .49f);
            }
            page = Rect("safe area", screen); FitPage();
            switch (step)
            {
                case "advice": BuildAdvice(); break;
                case "title": BuildTitle(); break;
                case "confirm": BuildConfirm(); break;
                case "choose": BuildChoose(); break;
                case "intro": BuildIntro(); break;
            }
        }
        static Sprite Art(string name) => Resources.Load<Sprite>("UI/Title/" + name);
        static Image Layer(Transform parent, string name, Vector2 at, Vector2 size)
        {
            var sp = Art(name); if (!sp) return null;
            var im = KitGlyph(parent, name, sp); im.rectTransform.Place(at, Vector2.one * .5f, Vector2.zero, size); return im;
        }
        static void Cloud(Transform parent, string name, float y, float x, float width, float speed, float alpha)
        {
            var im = Layer(parent, name, new Vector2(.5f, y), new Vector2(width, width * .65f));
            if (!im) return;
            im.rectTransform.anchoredPosition = new Vector2(x, 0); im.color = new Color(1, 1, 1, alpha); UiMotion.Drift(im, speed, 3600);
        }
        void BuildAdvice()
        {
            splashShown = true;
            Label(page, "健康游戏忠告", 44, WoodDark, true).Middle(0, 148, 1180, 70);
            var t = Label(page, "抵制不良游戏，拒绝盗版游戏。注意自我保护，谨防受骗上当。\n适度游戏益脑，沉迷游戏伤身。合理安排时间，享受健康生活。", 34, Ink);
            t.Middle(0, 12, 1380, 158); t.lineSpacing = 20;
            Label(page, "适龄提示：本游戏适合 12 岁及以上玩家", FsMin, Muted).Middle(0, -118, 1000, 46);
            // 12-12 (QR, review round 9): Let a tap on the veil reach the original advice action. 建议
            var skip = screen.gameObject.AddComponent<Button>(); skip.transition = Selectable.Transition.None;
            skip.onClick.AddListener(() => Show("title"));
            var shown = page; StartCoroutine(After(2.5f, () => { if (page == shown) Show("title"); }));
        }
        static IEnumerator After(float s, Action a) { yield return new WaitForSecondsRealtime(s); a(); }

        Button Soft(string text, float w, float h, float size, Action click, string art = "btn_pill")
        {
            var b = Button(page, text, art == "btn_pill" ? Yellow : CreamDark, WoodDark, size, click);
            b.GetComponentInChildren<TextMeshProUGUI>().characterSpacing = 5;
            ((RectTransform)b.transform).sizeDelta = new Vector2(w, h); return b;
        }
        void BuildTitle()
        {
            var leaves = Art("title_leaves");
            if (leaves)
            {
                // 12-12 (QR, review round 9): Keep foliage at the physical edges beneath all controls. 建议
                var im = KitGlyph(screen, "leaves", leaves); im.preserveAspect = false; im.rectTransform.Fill(); im.transform.SetAsFirstSibling();
                var fit = im.gameObject.AddComponent<AspectRatioFitter>(); fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                fit.aspectRatio = leaves.rect.width / leaves.rect.height;
            }
            // 12-12 (QR, review round 9): Give the logo a breathing gap above its subtitle even at the bottom of the bob. 建议
            var logo = Layer(page, "title_logo", new Vector2(.5f, .745f), new Vector2(564, 344));
            if (logo) UiMotion.Bob(logo, 4, .38f);
            else
            {
                var t = Label(page, GameName, 146, Milk, true); t.characterSpacing = 20; FineEdge(t); t.Dock(.5f, .75f, .5f, .5f, 0, 0, 700, 210);
                var en = Label(page, EnglishName, FsBody, Milk); en.characterSpacing = 8; FineEdge(en); en.Dock(.5f, .64f, .5f, .5f, 0, 0, 500, 50);
            }
            // 12-12 (QR, review round 9): Use a softer subtitle plate and a wider call to action with balanced padding. 建议
            // 12-12 (QT, precision round): Use cloud tips on the main key and a paper banner under the illustrated logo. 建议
            var subBg = Panel(page, "sub pill", Color.white, GoalWash, false).Dock(.5f, .53f, .5f, .5f, 0, 0, 562, 76);
            var sub = Single(Label(subBg, Subtitle, FsSub, WoodDark, true)); sub.characterSpacing = 6;
            sub.Pad(62, 8, 62, 2);
            var start = saved != null ? Soft("继续游戏", 468, 126, FsTitle, Continue) : Soft("开始游戏", 468, 126, FsTitle, () => Show("choose"));
            start.Dock(.5f, 0, .5f, 0, 0, 126, 468, 126);
            var holder = Wrap(start.transform); UiMotion.Pulse(holder, .012f, .55f);
            for (int side = -1; side <= 1; side += 2)
            {
                KitImage(subBg, "orn_cloud", 88).Middle(side * 249, -2, 88, 68);
                KitImage(subBg, "deco_sprout_twin", 46).Middle(side * 216, 34, 46, 34);
                KitImage(holder, "orn_cloud", 84).Middle(side * 172, 0, 84, 66);
            }

            void SideBadge(string icon, string label, float y, Action act)
            {
                var hit = Panel(page, "button " + label, Color.clear, FlatSmall);
                // 12-12 (QT, precision round): Leave sky between the two rounded utility medals and enlarge their symbols. 建议
                hit.TopR(46, y, 148, 148);
                var disc = Medal(hit.transform, "disc", 132, Cream).Middle(0, 0, 132, 132);
                KitClick(hit, act, disc.GetComponent<Image>());
                var glyph = KitImage(hit.transform, icon, 60);
                if (icon == "hud_settings") glyph.sprite = Kit5(Prefs.Music > 0 ? "icon_music" : "icon_music_off") ?? glyph.sprite;
                glyph.Middle(0, 20, 60, 60);
                Single(Label(hit.transform, label, FsMin, WoodDark, true)).Middle(0, -30, 108, 40);
            }
            // 12-12 (QT, precision round): Keep badges and the optional restart key clear of the top inset. 建议
            float y0 = saved != null ? 174 : 28;
            SideBadge("hud_mail", "公告", y0, ShowNotice);
            SideBadge("hud_settings", Prefs.Music > 0 ? "音乐" : "静音", y0 + 152, () =>
            {
                Prefs.Music = Prefs.Music > 0 ? 0 : .7f; Prefs.Sfx = Prefs.Music > 0 ? .8f : 0;
                GameAudio.Refresh(); Show("title");
            });
            // 12-12 (QR, review round 9): Keep the age badge and returning-player action safely inside their hit bounds. 建议
            // 12-12 (QT, precision round): Keep the smaller age stamp within the left inset with its extended tap target. 建议
            var age = Button(page, "12+", Color.white, WoodDark, 32, ShowAge, Kit5("badge_12plus_frame") ?? SubCardSprite); age.LowL(64, 74, 96, 82);
            var al = Label(page, "适龄提示", FsMin, Milk, true); al.LowL(44, 30, 138, 40); FineEdge(al);
            if (saved != null) Soft("新的开始", 208, 100, FsMin, () => Show("confirm"), "secondary").TopR(46, 32, 208, Target);
        }
        void ShowNotice() => Note("公告", "暖云 · 测试版\n\n· 小屋里的家具都换上了新模样，地板也暖起来了\n· 小路铺上了踏脚石，小镇的店铺挂上了招牌\n· 夜里的水晶会发光，雾灵走近挥三下就能赶走它\n\n欢迎来岛上玩，祝你在云朵上住得开心！");
        void ShowAge() => Note("适龄提示", "本游戏适合 12 岁及以上的玩家。\n\n游戏里有轻松的卡通冒险和宠物对战，画风温和，没有血腥画面。记得合理安排时间、适度游玩防沉迷，玩累了就歇一歇。");
        void Note(string title, string body)
        {
            // 12-12 (QR, review round 9): Share a non-blocking exit for the close key and backdrop. Allow the notice to wrap at large type. 建议
            // 12-12 (QT, precision round): Use the common modal contrast for age and announcement notes. 建议
            var dim = Rect("note dim", screen).Fill(); dim.gameObject.AddComponent<Image>().color = Scrim;
            var b = dim.gameObject.AddComponent<Button>(); b.transition = Selectable.Transition.None;
            var c = Framed(dim, "note").Middle(0, 0, 1024, 652);
            void Dismiss() => UiMotion.PopOut(dim, c, true);
            b.onClick.AddListener(Dismiss);
            KitHeading(c, title, 1024); Label(c, body, FsBody, Ink, false, TextAlignmentOptions.TopLeft).Pad(56, 46, 56, 110);
            CloseButton(c, Dismiss, 96).TopR(20, 10, 96, 96); UiMotion.PopIn(c);
        }
        static RectTransform Wrap(Transform button)
        {
            var b = (RectTransform)button;
            var h = Rect(b.name + " holder", b.parent);
            h.anchorMin = b.anchorMin; h.anchorMax = b.anchorMax; h.pivot = b.pivot; h.sizeDelta = b.sizeDelta; h.anchoredPosition = b.anchoredPosition;
            h.SetSiblingIndex(b.GetSiblingIndex()); b.SetParent(h, false); b.Fill(); return h;
        }
        void BuildConfirm()
        {
            // 12-12 (QR, review round 9): Use the same transition for the restart confirmation. 建议
            var c = Framed(page, "confirm").Middle(0, 0, 920, 420); UiMotion.PopIn(c);
            Label(c, $"现在的存档（第 {saved?.day} 天）会被清除，\n确定要重新开始吗？", 38, Ink).Pad(48, 142, 48, 28);
            // 12-12 (QT, precision round): Match confirm sizing without changing the reset flow. 建议
            Button(c, "取消", Cream, WoodDark, 36, () => Show("title")).LowL(176, 44, 264, Target);
            Button(c, "重新开始", Red, WoodDark, 36, () => Show("choose")).LowR(176, 44, 264, Target);
        }
        static void StarterArt(RectTransform well, string id, float size, bool happy, float aspect = 1f)
        {
            if (FrameArt("pet_turf_pad") is Sprite turf)
                KitGlyph(well, "turf", turf).Dock(.5f, 0, .5f, 0, 0, 6, size * .88f, size * .48f);
            else
                Panel(well, "ground", Hex("778669", .20f), FlatCircle, false).Dock(.5f, 0, .5f, 0, 0, 18, size * .70f, size * .12f);
            // 12-12 (QR, review round 9): Use the existing opaque painted portraits on the turf, avoiding three live preview cameras and translucent fur. Keep the model fallback. 建议
            // 12-12 (QT, precision round): Honor the incoming replacement art before the original portrait and model paths. 建议
            var portrait = Kit6("pet_" + id) ?? Resources.Load<Sprite>("UI/Portraits/portrait_" + id);
            if (portrait)
            {
                float lift = size * .105f;
                Panel(well, "portrait shadow", Hex("674d38", .22f), SoftBlob, false)
                    .Dock(.5f, 0, .5f, .5f, 0, lift + size * .055f, size * .66f, size * .12f);
                var art = KitGlyph(well, "pet3d", portrait);
                art.Dock(.5f, 0, .5f, 0, 0, lift, size, size);
                // 12-12 (QR, review round 9): Breathe about the feet with a fixed phase so selecting a portrait never advances the random stream. 建议
                if (happy) UiMotion.Pulse(art, .016f, .38f);
                return;
            }
            var stage = PetStage.Create(well, "pet3d"); stage.Dock(.5f, 0, .5f, 0, 0, aspect > 1 ? 8 : 24, size * aspect, aspect > 1 ? size * 1.04f : size);
            if (stage.Show("pet_" + id, happy ? -14 : 12)) { if (happy) stage.Act("happy"); }
            else
            {
                Destroy(stage.gameObject);
                KitGlyph(well, "art", Resources.Load<Sprite>("Icons/Pets/pet_" + id)).Middle(0, 6, size * .82f, size * .82f);
            }
        }
        void BuildChoose()
        {
            // 12-12 (QT, precision round): Frame the title with clouds and a soft paper vignette rather than a scene effect. 建议
            var wash = Panel(screen, "mist", Hex("84BBD0", .16f), Vignette, false).rectTransform.Fill();
            wash.SetSiblingIndex(page.GetSiblingIndex());
            Paper(wash, true);
            var banner = Panel(page, "choose title", Color.white, GoalWash, false).Dock(.5f, 1, .5f, 1, 0, -34, 822, 94);
            KitImage(banner, "orn_cloud", 120).TopL(-46, -6, 120, 94);
            KitImage(banner, "orn_cloud", 120).TopR(-46, -6, 120, 94);
            Single(Label(banner, "选一只伙伴，陪你一起出发", FsTitle, WoodDark, true)).Pad(74, 6, 74, 0);
            BackButton(page, () => Show("title")).TopL(46, 30, Target, Target);
            var starters = GameData.Starters;
            for (int i = 0; i < starters.Count; i++)
            {
                var id = starters[i]; var sp = GameData.Species(id); bool on = picked == id;
                // 12-12 (QT, precision round): Raise the selected card by twelve reference pixels. Keep the ears free above a pastel gingham stage. 建议
                var img = Panel(page, "card " + id, Color.white, MilkCard);
                var c = img.Middle((i - (starters.Count - 1) * .5f) * 520, on ? 14.4f : 0, 482, 664);
                KitClick(img, () => { picked = id; Show("choose"); });
                if (on)
                {
                    Panel(c, "gold edge", SelectedEdge, FlatSmall, false).rectTransform.Fill(1);
                    Panel(c, "paper", Milk, FlatSmall, false).rectTransform.Fill(6);
                }
                var tint = sp.element == "森" ? Hex("DCECD2") : sp.element == "水" ? Hex("D8ECF4") : Hex("FCE2DC");
                var well = Panel(c, "stage well", tint, FlatSmall, false).TopL(14, 14, 454, 304);
                Paper(well, inset: 6, checks: true);
                StarterArt(well, id, 310, on, 1.36f);
                KitImage(well, ElementBadge(sp.element), 48).TopL(8, 10, 48, 48);
                Chip(well, sp.element + "属性", Milk, 108, 42).TopL(8, 64, 108, 42);
                if (on)
                {
                    var badge = Panel(c, "chosen", Picked, Capsule, false, true).TopR(-8, -22, 154, 56);
                    KitImage(badge, "orn_cloud", 62).TopL(-14, -6, 62, 56);
                    Single(Label(badge, "已选伙伴", FsMin, Ink, true)).Pad(20, 0, 4, 0);
                    KitImage(well, "badge_check_yellow", 48).TopR(4, 28, 48, 48);
                }
                Label(c, sp.name, FsTitle, WoodDark, true).TopL(32, 328, 418, 60);
                Label(c, Traits.GetValueOrDefault(id, ""), FsSub, Ink).TopL(32, 390, 418, 46);
                var strong = GameData.Elements.Where(e => Elements.Multiplier(sp.element, e) > 1);
                var weak = GameData.Elements.Where(e => Elements.Multiplier(e, sp.element) > 1);
                Label(c, $"克制：{string.Join("、", strong)}　弱点：{string.Join("、", weak)}", FsMin, Muted).TopL(22, 442, 438, 48);
                Panel(c, "rule", Rule, FlatSmall, false).TopL(38, 508, 406, 2);
                void SkillLine(float y, string tag, string val)
                {
                    // 12-12 (QR, review round 9): Repeat the partner's pastel colour on the two skill labels. 建议
                    Chip(c, tag, tint, 88, 38).LowL(38, y, 88, 38);
                    Single(Label(c, val, FsMin, Ink, false, TextAlignmentOptions.Left)).LowL(142, y, 300, 38);
                }
                SkillLine(98, "探索", Explore.SkillNames.GetValueOrDefault(sp.explore, sp.explore));
                // 12-12 (QT, precision round): Dim only unselected cards while retaining exact element and trait values. 建议
                SkillLine(46, "打工", PetCare.Work.GetValueOrDefault(sp.work)?.name ?? sp.work);
                if (picked != null && !on) Panel(c, "shade", Hex("3E2F26", .10f), FlatSmall, false).rectTransform.Fill(3);
            }
            // 12-12 (QT, precision round): Emphasise the sole confirm action. 建议
            var go = Button(page, "就选它", picked != null ? Yellow : CreamDark, WoodDark, FsTitle, () => { if (picked != null) Show("intro"); });
            // 12-12 (QR, review round 9): Match the title action and keep its thumb pad below the cards. 建议
            go.Dock(.5f, 0, .5f, 0, 0, 40, 386, 108); go.interactable = picked != null;
        }
        void BuildIntro()
        {
            var sp = GameData.Species(picked);
            // 12-12 (QR, review round 9): Use the same soft entry for the introduction. 建议
            var c = Framed(page, "intro").Middle(0, 0, 1220, 622); UiMotion.PopIn(c);
            var well = SubPanel(c, "well", Color.Lerp(ElementColor(sp.element), Color.white, .79f)).TopL(45, 78, 352, 438);
            StarterArt(well, picked, 320, true);
            Label(c, $"{sp.name}成为了你的伙伴！", 44, WoodDark, true, TextAlignmentOptions.Left).TopL(444, 59, 720, 74);
            Label(c, "飞艇把你们送到了云海上的一座小浮岛。\n从今天起，这里就是你们的家。\n\n坐飞艇去远方的岛屿探险，\n带上帐篷和木材，也能在岛上过夜。", 34,
                Ink, false, TextAlignmentOptions.TopLeft).TopL(444, 154, 720, 300);
            // 12-12 (QT, precision round): Match the starter confirmation on the introductory page. 建议
            Button(c, "开始冒险", Yellow, WoodDark, FsTitle, StartNew).LowL(444, 49, 386, 110);
        }
        void StartNew()
        {
            GameSession.Store.Wipe();
            var s = SaveRules.NewGameState(starter: picked);
            GameSession.UseState(s); GameSession.Store.Save(s); SceneManager.LoadScene(GameSession.Scenes["home"]);
        }
        void Continue()
        {
            GameSession.UseState(saved);
            SceneManager.LoadScene(GameSession.Scenes.TryGetValue(saved.player.area, out var scene) ? scene : GameSession.Scenes["home"]);
        }
    }
}
