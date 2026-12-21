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
        // 12-13 (QX-S, save/flow): Keep the load source and read-only warning through the splash screen.
        string saveNotice;
        bool starting;
        static bool splashShown;

        void Start()
        {
            if (!FindAnyObjectByType<EventSystem>()) new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            gameObject.layer = 5; canvas = gameObject.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var sc = gameObject.AddComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            sc.referenceResolution = new Vector2(1920, 1080); sc.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            gameObject.AddComponent<GraphicRaycaster>(); root = Rect("title", transform).Fill();
            // 12-13 (QX-S, save/flow): Surface recovery, migration and version problems before the player chooses a slot.
            var st = GameSession.Store.Load(() => null); saved = st.source != "new" ? st.state : null;
            saveNotice = st.Notice;
            if (!string.IsNullOrEmpty(st.log)) Debug.Log("[Lingmu] " + st.log);
            // 12-12 (QT, precision round): Warm shared cuts over the advice and title frames before opening a card. 建议
            // 12-13 (QW, owner feedback): 编辑器审计新档时，两种分辨率都从健康提示开始。 建议
            #if UNITY_EDITOR
            if (AuditSafeArea.HasValue && saved == null) splashShown = false;
            #endif
            Show(splashShown ? "title" : "advice");
            StartCoroutine(WarmPaper());
        }
        // 12-12 (QR, review round 9): Respond to changed insets before capture. Keep background art and the advice tap surface full bleed. 建议
        void FitPage()
        {
            // 12-13 (QW, owner feedback): 记录当前设备或审计安全区。 建议
            lastSafe = SafeArea; lastScreen = new Vector2Int(Screen.width, Screen.height);
            FitSafe(page);
        }
        void Update()
        {
            // 12-13 (QW, owner feedback): 安全区变化时同步标题页。 建议
            if (page && (SafeArea != lastSafe || lastScreen.x != Screen.width || lastScreen.y != Screen.height)) FitPage();
        }
        void Show(string step)
        {
            bool arriving = screen && screen.name == "advice" && step == "title";
            if (screen) { screen.gameObject.SetActive(false); Destroy(screen.gameObject); }
            screen = Rect(step, root).Fill();
            var sky = step switch
            {
                "advice" => Art("FirstLight"),
                "choose" or "intro" => Resources.Load<Sprite>("UI/CompanionMeadow"),
                _ => Art("Voyage")
            };
            if (sky)
            {
                var vista = Backdrop(screen, sky);
                if (step == "title") StartCoroutine(Beacon(vista));
                if (arriving && Art("FirstLight") is Sprite cloud) StartCoroutine(Dissolve(Backdrop(screen, cloud)));
            }
            if (step == "confirm" || !sky)
                Panel(screen, "veil", step == "confirm" ? Scrim : Cream, FlatSmall, false).rectTransform.Fill();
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
        // The picture fills the device. Buttons live on a separate canvas region inside the safe area.
        static Image Backdrop(Transform parent, Sprite sprite)
        {
            var picture = KitGlyph(parent, "panorama", sprite);
            picture.preserveAspect = false;
            var fit = picture.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectRatio = sprite.rect.width / sprite.rect.height;
            fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            return picture;
        }

        static IEnumerator Dissolve(Image mist)
        {
            for (float t = 0; t < 1 && mist; t += Time.unscaledDeltaTime / .65f)
            {
                mist.color = new Color(1, 1, 1, 1 - Mathf.SmoothStep(0, 1, t));
                yield return null;
            }
            if (mist) Destroy(mist.gameObject);
        }

        // Attach the pulse to the painted window so it stays registered when a wide screen crops the sky.
        static IEnumerator Beacon(Image vista)
        {
            var light = Rect("lantern", vista.transform).gameObject.AddComponent<RawImage>();
            light.raycastTarget = false;
            light.texture = Resources.Load<Texture2D>("Vfx/GlowSeed");
            light.Dock(.525f, .724f, .5f, .5f, 0, 0, 248, 248);
            while (light)
            {
                float pulse = Mathf.Max(0, Mathf.Cos(Time.unscaledTime * 1.55f));
                light.color = new Color(1, .95f, .8f, .12f + .83f * pulse * pulse * pulse);
                yield return null;
            }
        }

        static Color Pine => Hex("164842");
        void Wordmark(float x, float y, float width)
        {
            var logo = Art("WarmMark") ?? Art("title_logo");
            if (logo) KitGlyph(page, "title_logo", logo).Dock(x, y, .5f, .5f, 0, 0, width, width * .52f);
            else Label(page, GameName, FsDisplay, Pine, true).Dock(x, y, .5f, .5f, 0, 0, width, 100);
        }

        void BuildAdvice()
        {
            splashShown = true;
            Wordmark(.5f, .755f, 336);
            var heading = Single(Label(page, "健康游戏忠告", FsTitle, Pine, true));
            heading.characterSpacing = 9;
            heading.Middle(0, 92, 660, 74);
            Label(page, "抵制不良游戏，拒绝盗版游戏。注意自我保护，谨防受骗上当。\n适度游戏益脑，沉迷游戏伤身。合理安排时间，享受健康生活。",
                FsBody, Hex("354A45")).Middle(0, -36, 1340, 154);
            Label(page, "适龄提示：本游戏适合 12 岁及以上玩家", FsSub, Pine).Middle(0, -176, 1000, 56);
            var skip = TapSurface(screen);
            skip.onClick.AddListener(() => Show("title"));
            var shown = page; StartCoroutine(After(2.5f, () => { if (page == shown) Show("title"); }));
        }
        // 12-14 (Claude, batch 15 merge): Count rendered time only, at most .1 s a frame, so a slow first load
        // (shader warm-up on a weak phone, or the first PlayMode test) cannot skip the health advice unseen. 建议
        static IEnumerator After(float s, Action a) { for (float t = 0; t < s; t += Mathf.Min(Time.unscaledDeltaTime, .1f)) yield return null; a(); }

        static Button SunButton(RectTransform host, string text, Action click)
        {
            var key = Button(host, text, Color.clear, WoodDark, FsHeading, click, FlatSmall);
            // The painted key includes clear space around the wing tips. Keep the hit area on the gold.
            var face = KitGlyph(key.transform, "sun key", Art("SunKey"));
            face.preserveAspect = false;
            face.rectTransform.anchorMin = new Vector2(-.065f, -.35f);
            face.rectTransform.anchorMax = new Vector2(1.065f, 1.35f);
            face.rectTransform.offsetMin = face.rectTransform.offsetMax = Vector2.zero;
            face.transform.SetAsFirstSibling();
            key.targetGraphic = face;
            var caption = key.GetComponentInChildren<TextMeshProUGUI>();
            caption.color = Hex("553018");
            caption.characterSpacing = 6;
            caption.Pad(35, 0, 35, 3);
            return key;
        }

        void BuildTitle()
        {
            const float x = .218f;
            Wordmark(x, .679f, 614);
            var sub = Single(Label(page, Subtitle, FsBody, Pine, true));
            sub.characterSpacing = 6;
            sub.Dock(x, .473f, .5f, .5f, 0, 0, 710, 66);

            bool locked = GameSession.Store.ReadOnly;
            string action = saved != null ? (locked ? "只读查看" : "继续游戏") : (locked ? "存档只读" : "开始游戏");
            var start = SunButton(page, action, () =>
            {
                if (saved != null) Continue();
                else if (locked) Note("存档只读", saveNotice);
                else Show("choose");
            });
            var caption = start.GetComponentInChildren<TextMeshProUGUI>();
            caption.font = Bold;
            caption.fontSize = caption.fontSizeMin = FsTitle;
            caption.fontSizeMax = FsTitle * TextScale;
            start.Dock(x, .265f, .5f, .5f, 0, 0, 478, 118);
            if (!string.IsNullOrEmpty(saveNotice))
            {
                var warning = Panel(page, "save notice", Cream, FlatSmall, false)
                    .Dock(.5f, 0, .5f, 0, 0, 32, Mathf.Min(page.rect.width - 560, 1160), 116);
                Label(warning, saveNotice, FsSub, WoodDark, true).Pad(26, 4, 26, 4);
            }
            else if (saved != null)
                Single(Label(page, $"第 {saved.day} 天", FsSub, Pine, true)).Dock(x, .378f, .5f, .5f, 0, 0, 430, 46);

            float pitch = Mathf.Max(14 * GridStep, UiPress.TapSize(page));
            RoundKey(page, "button 公告", Kit("hud_mail"), "公告", ShowNotice, 36, 28, 14 * GridStep, floating: true);
            string audio = Prefs.Music > 0 ? "音乐" : "静音";
            var icon = Kit5(Prefs.Music > 0 ? "icon_music" : "icon_music_off") ?? Kit("hud_settings");
            RoundKey(page, "button " + audio, icon, audio, () =>
            {
                Prefs.Music = Prefs.Music > 0 ? 0 : .7f;
                GameAudio.Refresh(); Show("title");
            }, 36 + pitch, 28, 14 * GridStep, floating: true);

            var age = Button(page, "12+", Milk, WoodDark, FsBody, ShowAge, Kit5("badge_12plus_frame") ?? SubCardSprite);
            age.LowL(54, 44, Target, Target);
            if (saved != null && !locked)
                Button(page, "新的开始", Cream, WoodDark, FsSub, () => Show("confirm")).LowR(56, 44, 214, Target);
        }

        void ShowNotice() => Note("公告", "暖云 · 第一章　雾散灯明\n\n从家园的码头乘飞艇出发，去风铃小镇看看。\n\n打开地图能看到下一步要去的地方。远征前，记得带上帐篷和木材。");
        void ShowAge() => Note("适龄提示", "本游戏适合 12 岁及以上的玩家。\n\n游戏里有轻松的卡通冒险和宠物对战，画风温和，没有血腥画面。记得合理安排时间、适度游玩防沉迷，玩累了就歇一歇。");
        void Note(string title, string body)
        {
            // 12-12 (QR, review round 9): Share a non-blocking exit for the close key and backdrop. Allow the notice to wrap at large type. 建议
            // 12-12 (QT, precision round): Use the common modal contrast for age and announcement notes. 建议
            var dim = Rect("note dim", screen).Fill(); dim.gameObject.AddComponent<Image>().color = Scrim;
            // 12-13 (QW, owner feedback): 开场、标题与公告使用正文档和共享圆键，主操作居中。 建议
            var b = TapSurface(dim);
            var c = Framed(dim, "note").Middle(0, 0, 108 * GridStep, 68 * GridStep);
            void Dismiss() => UiMotion.PopOut(dim, c, true);
            b.onClick.AddListener(Dismiss);
            // 12-13 (QW, owner feedback): 开场、标题与公告使用正文档和共享圆键，主操作居中。 建议
            KitHeading(c, title, c.rect.width); Label(c, body, FsBody, Ink, false, TextAlignmentOptions.TopLeft).Pad(6 * GridStep, 5 * GridStep, 6 * GridStep, 12 * GridStep);
            CloseButton(c, Dismiss, Target).TopR(GridStep, 0, Target, Target); UiMotion.PopIn(c);
        }
        void BuildConfirm()
        {
            // 12-12 (QR, review round 9): Use the same transition for the restart confirmation. 建议
            // 12-13 (QW, owner feedback): 重新开始用珊瑚警示，三张伙伴卡保持等间距，开场字级一致。 建议
            var c = Framed(page, "confirm").Middle(0, 0, 96 * GridStep, 44 * GridStep); UiMotion.PopIn(c);
            // 12-13 (QW, owner feedback): 重开确认文字下沿距离两个按键留一格，避免侵入热区。 建议
            Label(c, $"现在的存档（第 {saved?.day} 天）会被清除，\n确定要重新开始吗？", FsBody, Ink).Pad(48, 16 * GridStep, 48, 28);
            // 12-12 (QT, precision round): Match confirm sizing without changing the reset flow. 建议
            // 12-13 (QW, owner feedback): 重新开始用珊瑚警示，三张伙伴卡保持等间距，开场字级一致。 建议
            Button(c, "取消", Cream, WoodDark, FsBody, () => Show("title")).LowL(18 * GridStep, 4 * GridStep, 28 * GridStep, Target);
            Button(c, "重新开始", Red, WoodDark, FsBody, () => Show("choose")).LowR(18 * GridStep, 4 * GridStep, 28 * GridStep, Target);
        }
        // 12-13 (QW, owner feedback): 三只全身图共用脚底锚点和画框，选中时不改变站位。 建议
        static void StarterArt(RectTransform well, string id, float size, bool happy)
        {
            size = Mathf.Min(size, well.rect.height - 44, well.rect.width - 24);
            var portrait = GameUI.Portrait(id);
            if (portrait)
            {
                // 12-13 (QW, owner feedback): 立绘底部透明留白计入脚底高度。 建议
                float lift = 24;
                Panel(well, "portrait shadow", Hex("674d38", .22f), SoftBlob, false)
                    .Dock(.5f, 0, .5f, .5f, 0, lift + size * .055f, size * .66f, size * .12f);
                var art = KitGlyph(well, "pet3d", portrait);
                art.Dock(.5f, 0, .5f, 0, 0, lift, size, size);
                return;
            }
            // 12-13 (QW, owner feedback): 缺图的模型后备也限制在相同画框内。 建议
            var stage = PetStage.Create(well, "pet3d"); stage.Dock(.5f, 0, .5f, 0, 0, 24, size, size);
            if (stage.Show("pet_" + id, happy ? -14 : 12)) { if (happy) stage.Act("happy"); }
            else
            {
                Destroy(stage.gameObject);
                KitGlyph(well, "art", Resources.Load<Sprite>("Icons/Pets/pet_" + id)).Middle(0, 6, size * .82f, size * .82f);
            }
        }
        void BuildChoose()
        {
            var heading = Panel(page, "choose title", Hex("184D47", .92f), Capsule, false)
                .Dock(.5f, 1, .5f, 1, 0, -32, 670, 92);
            Single(Label(heading, "选一只伙伴，陪你一起出发", FsTitle, Ivory, true)).rectTransform.Fill(6);
            BackButton(page, () => Show("title")).TopL(46, 30, Target, Target);
            var starters = GameData.Starters;
            for (int i = 0; i < starters.Count; i++)
            {
                var id = starters[i]; var sp = GameData.Species(id); bool on = picked == id;
                // The pet silhouettes share one horizon, the lower cards carry comparable information.
                var img = Panel(page, "card " + id, Color.clear, FlatSmall);
                var c = img.Middle((i - (starters.Count - 1) * .5f) * 540, 0, 482, 704);
                var tint = sp.element == "森" ? Hex("D8EDBF") : sp.element == "水" ? Hex("CDEAF2") : Hex("FFD5C0");
                var face = Panel(c, "details", on ? Hex("FFF5CD") : Hex("FFFBED", .94f), FlatSmall, false);
                face.LowL(0, 0, 482, 352);
                KitClick(img, () => { picked = id; Show("choose"); }, face);
                if (on)
                {
                    var edge = Panel(c, "gold edge", Hex("E9A03A"), FlatSmall, false).LowL(-5, -5, 492, 362);
                    edge.SetAsFirstSibling();
                }
                var well = Rect("stage well", c).TopL(0, 0, 482, 356);
                if (on)
                {
                    var breeze = Rect("element breeze", well).gameObject.AddComponent<RawImage>();
                    breeze.texture = Resources.Load<Texture2D>("Vfx/Starter_" + id);
                    breeze.raycastTarget = false;
                    breeze.rectTransform.Middle(0, -22, well.rect.width - 26, 234);

                }
                StarterArt(well, id, 312, on);
                var element = Panel(well, "element", Hex("FFF9EA", .93f), Capsule, false).TopL(8, 38, 88, 122);
                KitImage(element, ElementBadge(sp.element), 61).Middle(0, 19, 61, 61);
                Single(Label(element, sp.element + "属性", FsMin, Pine, true)).Middle(0, -31, 84, 38);
                if (on)
                {
                    var badge = Panel(c, "chosen", Hex("205646"), Capsule, false).TopR(6, -12, 182, 54);
                    KitImage(badge, "badge_check_yellow", 44).Middle(-60, 0, 44, 44);
                    Single(Label(badge, "已选伙伴", FsMin, Ivory, true)).Pad(58, 0, 6, 0);
                }
                Label(c, sp.name, FsHeading, WoodDark, true).TopL(32, 368, 418, 60);
                var trait = Panel(c, "starter strength", on ? Picked : Milk, Capsule, false).TopL(44, 430, 392, 48);
                Single(Label(trait, Traits.GetValueOrDefault(id, ""), FsSub, on ? WoodDark : Ink, true)).rectTransform.Fill(3);
                var strong = GameData.Elements.Where(e => Elements.Multiplier(sp.element, e) > 1);
                var weak = GameData.Elements.Where(e => Elements.Multiplier(e, sp.element) > 1);
                Label(c, $"克制：{string.Join("、", strong)}　弱点：{string.Join("、", weak)}", FsSub, WoodMid).TopL(22, 482, 438, 48);
                Panel(c, "rule", Rule, FlatSmall, false).TopL(38, 548, 406, 2);
                void SkillLine(float y, string tag, string val)
                {
                    // 12-12 (QR, review round 9): Repeat the partner's pastel colour on the two skill labels. 建议
                    Chip(c, tag, tint, 88, 38).LowL(38, y, 88, 38);
                    Single(Label(c, val, FsSub, Ink, true, TextAlignmentOptions.Left)).LowL(142, y, 300, 38);
                }
                SkillLine(98, "探索", Explore.SkillNames.GetValueOrDefault(sp.explore, sp.explore));
                // 12-12 (QT, precision round): Dim only unselected cards while retaining exact element and trait values. 建议
                SkillLine(46, "打工", PetCare.Work.GetValueOrDefault(sp.work)?.name ?? sp.work);

            }
            // 12-12 (QT, precision round): Emphasise the sole confirm action. 建议
            // 12-13 (QW, owner feedback): 重新开始用珊瑚警示，三张伙伴卡保持等间距，开场字级一致。 建议
            var go = SunButton(page, "就选它", () => { if (picked != null) Show("intro"); });
            go.Dock(.5f, 0, .5f, 0, 0, 36, 428, 110);
            go.interactable = picked != null;
            if (picked != null) go.SetLabel("选择" + GameData.Species(picked).name);
        }

        void BuildIntro()
        {
            var sp = GameData.Species(picked);
            var area = Rect("intro", page).Middle(0, 0, 1450, 644);
            var stage = Rect("well", area).Middle(-396, 0, 590, 624);
            StarterArt(stage, picked, 552, true);
            var letter = Panel(area, "letter", Hex("FFF9E9", .94f), FlatSmall, false).Middle(326, 0, 800, 578);
            Label(letter, $"{sp.name}成为了你的伙伴！", FsTitle, Pine, true, TextAlignmentOptions.Left).TopL(62, 50, 684, 76);
            Label(letter, "飞艇把你们送到了云海上的一座小浮岛。\n从今天起，这里就是你们的家。\n\n坐飞艇去远方的岛屿探险，\n带上帐篷和木材，也能在岛上过夜。", FsBody,
                Ink, false, TextAlignmentOptions.TopLeft).TopL(62, 144, 684, 244);
            SunButton(letter, "开始冒险", StartNew).LowL(62, 52, 414, 108);
            UiMotion.PopIn(letter);
        }
        void StartNew()
        {
            // 12-13 (QX-S, save/flow): Publish and travel only after the chosen starter has a verified main save.
            if (starting) return;
            var s = SaveRules.NewGameState(starter: picked);
            if (!GameSession.Store.StartNew(s))
            {
                // 12-13 (QX-S, save/flow): After a failed readback, load the committed slot again instead of offering a stale title snapshot.
                var recovered = GameSession.Store.Load(() => null);
                saved = recovered.state; saveNotice = recovered.Notice;
                Show("title");
                Note("未能开始", GameSession.Store.ReadOnly ? "存档只读，请检查存档版本或读取权限。" : "新档保存失败。请检查可用空间后重试。");
                return;
            }
            starting = true;
            GameSession.UseState(s); SceneManager.LoadScene(GameSession.Scenes["home"]);
        }
        void Continue()
        {
            // 12-13 (QX-S, save/flow): Repeat the warning in the session when the title supplies the state directly.
            if (!string.IsNullOrEmpty(saveNotice)) GameSession.PendingToast = saveNotice;
            GameSession.UseState(saved);
            SceneManager.LoadScene(GameSession.Scenes.TryGetValue(saved.player.area, out var scene) ? scene : GameSession.Scenes["home"]);
        }
    }
}
