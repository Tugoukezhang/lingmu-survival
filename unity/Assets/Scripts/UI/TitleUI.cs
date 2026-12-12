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
            Show(splashShown ? "title" : "advice");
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
                veil.color = new Color(.98f, .97f, .93f, step == "advice" ? .9f : .49f);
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
            var subBg = Panel(page, "sub pill", Color.white, GoalWash, false).Dock(.5f, .535f, .5f, .5f, 0, 0, 470, 72);
            var sub = Single(Label(subBg, Subtitle, FsSub, WoodDark, true)); sub.characterSpacing = 8;
            sub.Pad(20, 10, 20, 2);
            var start = saved != null ? Soft("继续游戏", 386, 108, 36, Continue) : Soft("开始游戏", 386, 108, 36, () => Show("choose"));
            start.Dock(.5f, 0, .5f, 0, 0, 134, 386, 108);
            var holder = Wrap(start.transform); UiMotion.Pulse(holder, .012f, .55f);
            // 11-28 review: larger chevrons with cocoa outlines stay readable over bright grass.
            var left = Label(holder, "»", 56, Yellow, true); left.Dock(0, .5f, 1, .5f, -12, 0, 54, 76); FineEdge(left);
            var right = Label(holder, "«", 56, Yellow, true); right.Dock(1, .5f, 0, .5f, 12, 0, 54, 76); FineEdge(right);
            // 12-12 (QR, review round 9): Keep a single readable edge without the extra extruded outline copies. 建议
            left.color = right.color = Picked;

            void SideBadge(string icon, string label, float y, Action act)
            {
                var hit = Panel(page, "button " + label, Color.clear, FlatSmall);
                // 12-12 (QR, review round 9): Unite captions and icons on matching thumb pads and show the current sound state. 建议
                hit.TopR(12, y, 148, 148);
                var disc = Panel(hit.transform, "disc", Color.white, GoalWash, false);
                disc.Middle(0, 0, 118, 130);
                KitClick(hit, act, disc);
                var glyph = KitImage(hit.transform, icon, 52);
                if (icon == "hud_settings") glyph.sprite = Kit5(Prefs.Music > 0 ? "icon_music" : "icon_music_off") ?? glyph.sprite;
                glyph.Middle(0, 22, 52, 52);
                Single(Label(hit.transform, label, FsMin, WoodDark, true)).Middle(0, -29, 108, 40);
            }
            float y0 = saved != null ? 164 : 12;
            SideBadge("hud_mail", "公告", y0, ShowNotice);
            SideBadge("hud_settings", Prefs.Music > 0 ? "音乐" : "静音", y0 + 152, () =>
            {
                Prefs.Music = Prefs.Music > 0 ? 0 : .7f; Prefs.Sfx = Prefs.Music > 0 ? .8f : 0;
                GameAudio.Refresh(); Show("title");
            });
            // 12-12 (QR, review round 9): Keep the age badge and returning-player action safely inside their hit bounds. 建议
            var age = Button(page, "12+", Color.white, WoodDark, 32, ShowAge, Kit5("badge_12plus_frame") ?? SubCardSprite); age.LowL(32, 66, 106, 90);
            var al = Label(page, "适龄提示", FsMin, Milk, true); al.LowL(16, 20, 138, 40); FineEdge(al);
            if (saved != null) Soft("新的开始", 208, 100, FsMin, () => Show("confirm"), "secondary").TopR(30, 32, 208, 100);
        }
        void ShowNotice() => Note("公告", "暖云 · 测试版\n\n· 小屋里的家具都换上了新模样，地板也暖起来了\n· 小路铺上了踏脚石，小镇的店铺挂上了招牌\n· 夜里的水晶会发光，雾灵走近挥三下就能赶走它\n\n欢迎来岛上玩，祝你在云朵上住得开心！");
        void ShowAge() => Note("适龄提示", "本游戏适合 12 岁及以上的玩家。\n\n游戏里有轻松的卡通冒险和宠物对战，画风温和，没有血腥画面。记得合理安排时间、适度游玩防沉迷，玩累了就歇一歇。");
        void Note(string title, string body)
        {
            // 12-12 (QR, review round 9): Share a non-blocking exit for the close key and backdrop. Allow the notice to wrap at large type. 建议
            var dim = Rect("note dim", screen).Fill(); dim.gameObject.AddComponent<Image>().color = new Color(.12f, .1f, .08f, .24f);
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
            Button(c, "取消", Cream, WoodDark, 36, () => Show("title")).LowL(176, 44, 264, TouchMin);
            Button(c, "重新开始", Red, WoodDark, 36, () => Show("choose")).LowR(176, 44, 264, TouchMin);
        }
        static void StarterArt(RectTransform well, string id, float size, bool happy, float aspect = 1f)
        {
            if (FrameArt("pet_turf_pad") is Sprite turf)
                KitGlyph(well, "turf", turf).Dock(.5f, 0, .5f, 0, 0, 6, size * .88f, size * .48f);
            else
                Panel(well, "ground", Hex("778669", .20f), FlatCircle, false).Dock(.5f, 0, .5f, 0, 0, 18, size * .70f, size * .12f);
            // 12-12 (QR, review round 9): Use the existing opaque painted portraits on the turf, avoiding three live preview cameras and translucent fur. Keep the model fallback. 建议
            var portrait = Resources.Load<Sprite>("UI/Portraits/portrait_" + id);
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
            Label(page, "选一只伙伴，陪你一起出发", FsTitle, WoodDark, true).Dock(.5f, 1, .5f, 1, 0, -26, 800, 78);
            // 12-12 (QR, review round 9): Leave the padded back target inside the safe edge. 建议
            BackButton(page, () => Show("title")).TopL(30, 30, 96, 96);
            var starters = GameData.Starters;
            for (int i = 0; i < starters.Count; i++)
            {
                var id = starters[i]; var sp = GameData.Species(id); bool on = picked == id;
                // 12-12 (QR, review round 9): Keep all three silhouettes aligned, with a gentle lift, honey edge and check for the chosen partner. Reserve clear space above the ears. 建议
                var img = Panel(page, "card " + id, on ? Color.white : Cream, on ? SlotActive : FlatRound);
                var c = img.Middle((i - (starters.Count - 1) * .5f) * 520, on ? 24 : 12, 482, 664);
                KitClick(img, () => { picked = id; Show("choose"); });
                var tint = Color.Lerp(ElementColor(sp.element), Milk, .78f);
                var well = Panel(c, "stage well", tint, FlatSmall, false).TopL(24, 24, 434, 294);
                StarterArt(well, id, 244, on, 1.62f);
                KitImage(well, ElementBadge(sp.element), 40).TopL(12, 12, 40, 40);
                Chip(well, sp.element + "属性", Color.Lerp(ElementColor(sp.element), Milk, .56f), 110, 40).TopL(60, 12, 110, 40);
                if (on) SelectionMark(well, 52);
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
                SkillLine(46, "打工", PetCare.Work.GetValueOrDefault(sp.work)?.name ?? sp.work);
            }
            var go = Button(page, "就选它", picked != null ? Yellow : CreamDark, WoodDark, 36, () => { if (picked != null) Show("intro"); });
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
            Button(c, "开始冒险", Yellow, WoodDark, 36, StartNew).LowL(444, 49, 350, 88);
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
