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
        World.TitleStage Stage => World.TitleStage.I;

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
            SeatPets();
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
            // 12-23 (Claude, owner: "主界面图噪点实在太多了"): no painting behind the pages. The stage is live; a page only lays a veil over it. 建议
            if (Stage && step != "choose") Stage.Title();
            if (step == "advice") Panel(screen, "veil", Hex("FBF7EC", .84f), FlatSmall, false).rectTransform.Fill();
            if (step == "confirm" && !PageHaze.On(screen).Show()) Panel(screen, "veil", Scrim, FlatSmall, false).rectTransform.Fill();
            if (arriving) StartCoroutine(Dissolve(Panel(screen, DecorationPrefix + "veil", Hex("FBF7EC", .84f), FlatSmall, false)));
            page = Rect("safe area", screen); FitPage();
            switch (step)
            {
                case "advice": BuildAdvice(); break;
                case "title": BuildTitle(); break;
                case "confirm": BuildConfirm(); break;
                case "choose": BuildChoose(); break;
            }
        }
        static Sprite Art(string name) => Resources.Load<Sprite>("UI/Title/" + name);
        static IEnumerator Dissolve(Image veil)
        {
            veil.rectTransform.Fill(); float from = veil.color.a;
            for (float t = 0; t < 1 && veil; t += Time.unscaledDeltaTime / .6f)
            {
                var c = veil.color; c.a = from * (1 - Mathf.SmoothStep(0, 1, t)); veil.color = c;
                yield return null;
            }
            if (veil) Destroy(veil.gameObject);
        }

        static bool markShown;
        // The pet that travels along on deck: the first of the party.
        PetInstance Lead => saved != null && saved.party.Count > 0 ? saved.Pet(saved.party[0]) : null;
        string LeadKey() => Lead is PetInstance p ? PetStage.KeyFor(p.species, p.evolved, p.form) : null;
        float LeadBody() => Lead is PetInstance p ? World.PetClips.Body(p.species, p.evolved) : 0;
        static Color Pine => Hex("164842");
        void Wordmark(float x, float y, float width, bool arrive = false)
        {
            var mark = WordmarkShow.Create(page, width, arrive);
            var place = mark ? (RectTransform)mark.transform : Art("WarmMark") is Sprite logo ? KitGlyph(page, "title_logo", logo).rectTransform : null;
            if (place) place.Dock(x, y, .5f, .5f, 0, 0, width, width * .5f);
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
            // A breath of light behind the words, so that a cloud passing there never swallows them. 建议
            var glow = Panel(page, DecorationPrefix + "glow", new Color(1, 1, 1, .42f), SoftBlob, false).rectTransform;
            glow.Dock(x, .50f, .5f, .5f, 0, 0, 1080, 1000);
            Wordmark(x, .690f, 668, !markShown); markShown = true;
            if (Stage) Stage.Mate(LeadKey(), LeadBody());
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
        // 12-24 (Claude): the same soft picture, the same ribbon and a sheet as high as its words. The grey sheet turned the morning to rain. 建议
        void Note(string title, string body)
        {
            // 12-12 (QR, review round 9): Share a non-blocking exit for the close key and backdrop. Allow the notice to wrap at large type. 建议
            var dim = Rect("note dim", screen).Fill(); var ground = dim.gameObject.AddComponent<Image>(); ground.color = PageHaze.On(dim).Show() ? Color.clear : Scrim;
            var b = TapSurface(dim);
            const float g = GridStep, wide = 108 * g;
            var c = Framed(dim, "note").Middle(0, 0, wide, 60 * g);
            void Dismiss() => UiMotion.PopOut(dim, c, true);
            b.onClick.AddListener(Dismiss);
            Ribbon(c, title, title == "公告" ? "hud_mail" : "badge_exclaim_circle", Mathf.Max(44 * g, GridCeil(27 * g + title.Length * (FsTitle * TextScale + 1))), false);
            var text = Label(c, body, FsBody, Ink, false, TextAlignmentOptions.TopLeft);
            float high = GridCeil(text.GetPreferredValues(body, wide - 14 * g, 0).y * TextScale + g);
            text.TopL(7 * g, 13 * g, wide - 14 * g, high); c.sizeDelta = new Vector2(wide, 13 * g + high + 6 * g);
            CloseButton(c, Dismiss, Target).TopR(g, 0, Target, Target); UiMotion.PopIn(c);
        }
        void BuildConfirm()
        {
            // 12-12 (QR, review round 9): Use the same transition for the restart confirmation. 建议
            const float g = GridStep;
            var c = Framed(page, "confirm").Middle(0, 0, 100 * g, 50 * g); UiMotion.PopIn(c);
            Ribbon(c, "重新开始？", "badge_exclaim_circle", 56 * g, true);
            // 12-13 (QW, owner feedback): 重开确认文字下沿距离两个按键留一格，避免侵入热区。 建议
            Label(c, $"现在的存档（第 {saved?.day} 天）会被清除，\n确定要重新开始吗？", FsBody, Ink).Pad(6 * g, 17 * g, 6 * g, 11 * g);
            Button(c, "取消", Cream, WoodDark, FsBody, () => Show("title")).Dock(.5f, 0, 1, 0, -2 * g, 4 * g, 30 * g, Target).Slim(9 * g);
            Button(c, "重新开始", Red, WoodDark, FsBody, () => Show("choose")).Dock(.5f, 0, 0, 0, 2 * g, 4 * g, 30 * g, Target).Slim(9 * g);
        }
        // 12-23 (Claude): three live companions, each on a cloud of its own, in front of the open sky. Under each its name and its nature; what the
        // chosen one can do stands once, in one strip. Paws at `PawLine` of the page. 建议
        const float PawLine = .475f, Column = 520;
        void BuildChoose()
        {
            var heading = Panel(page, "choose title", Hex("FFFCF4", .90f), Capsule, false).Dock(.5f, 1, .5f, 1, 0, -3 * GridStep, 670, 9 * GridStep);
            Single(Label(heading, "选一只伙伴，陪你一起出发", FsTitle, Pine, true)).rectTransform.Fill(6);
            BackButton(page, () => Show("title")).TopL(46, 30, Target, Target);
            var starters = GameData.Starters;
            for (int i = 0; i < starters.Count; i++)
            {
                var id = starters[i]; var sp = GameData.Species(id); bool on = picked == id;
                var img = Panel(page, "card " + id, Color.clear, FlatSmall);
                var c = img.Dock(.5f, PawLine, .5f, 0, (i - (starters.Count - 1) * .5f) * Column, -19.5f * GridStep, 500, 58 * GridStep);
                Rect("stage well", c).TopL(0, 0, 500, 38.5f * GridStep);
                var face = Panel(c, "details", on ? Hex("FFF0C2") : Hex("FFFCF4", .90f), MilkCard, false);
                face.LowL(3 * GridStep, 0, 500 - 6 * GridStep, 13.5f * GridStep);
                KitClick(img, () => { if (picked != id) GameAudio.Play("happy", .6f); picked = id; Show("choose"); }, face);
                KitImage(face.transform, ElementBadge(sp.element), 6.6f * GridStep).Dock(0, .5f, 0, .5f, 2.2f * GridStep, 0, 6.6f * GridStep, 6.6f * GridStep);
                Single(Label(face.transform, sp.name, FsHeading, WoodDark, true, TextAlignmentOptions.Left)).TopL(10.4f * GridStep, 1.5f * GridStep, 29 * GridStep, 5 * GridStep);
                Single(Label(face.transform, Traits.GetValueOrDefault(id, ""), FsSub, WoodMid, true, TextAlignmentOptions.Left)).TopL(10.4f * GridStep, 7 * GridStep, 32 * GridStep, 4.5f * GridStep);
                if (on) SelectionMark(face.transform, 4.6f * GridStep);
            }
            var strip = Panel(page, "starter strength", Hex("FFFCF4", .90f), Capsule, false).Dock(.5f, 0, .5f, 0, 0, 15.5f * GridStep, 148 * GridStep, 7 * GridStep);
            if (picked == null) Single(Label(strip, "点一只伙伴，看看它的本领", FsSub, WoodMid, true)).rectTransform.Fill(6);
            else
            {
                var sp = GameData.Species(picked);
                var strong = GameData.Elements.Where(e => Elements.Multiplier(sp.element, e) > 1);
                var weak = GameData.Elements.Where(e => Elements.Multiplier(e, sp.element) > 1);
                var facts = new[] { ("克制", string.Join("、", strong)), ("怕", string.Join("、", weak)), ("探索", Explore.SkillNames.GetValueOrDefault(sp.explore, sp.explore)), ("打工", PetCare.Work.GetValueOrDefault(sp.work)?.name ?? sp.work) };
                for (int i = 0; i < facts.Length; i++)
                {
                    var cell = Rect("fact " + i, strip); cell.anchorMin = new Vector2(.02f + i * .24f, 0); cell.anchorMax = new Vector2(.02f + (i + 1) * .24f, 1); cell.offsetMin = cell.offsetMax = Vector2.zero;
                    Single(Label(cell, facts[i].Item1, FsSub, WoodMid, true, TextAlignmentOptions.Right)).Dock(.5f, .5f, 1, .5f, -5.5f * GridStep, 0, 9 * GridStep, 5 * GridStep);
                    Single(Label(cell, facts[i].Item2, FsBody, WoodDark, true, TextAlignmentOptions.Left)).Dock(.5f, .5f, 0, .5f, -4 * GridStep, 0, 20 * GridStep, 5 * GridStep);
                }
            }
            var go = SunButton(page, "就选它", () => { if (picked != null) StartNew(); });
            go.Dock(.5f, 0, .5f, 0, 0, 2.6f * GridStep, 428, 110);
            // not ready yet: the key is a pale one of the same gold. Darkened, as by default, it looked dirty
            var ink = go.colors; ink.disabledColor = new Color(1, 1, 1, .58f); go.colors = ink; go.interactable = picked != null;
            if (picked == null) go.GetComponentInChildren<TextMeshProUGUI>().alpha = .62f;
            if (picked != null) go.SetLabel("就选" + GameData.Species(picked).name);
            SeatPets();
        }
        // The stage puts the paws where the page has its cards, also after a turn of the device or on a wide screen.
        void SeatPets()
        {
            if (!Stage || !screen || screen.name != "choose") return;
            Canvas.ForceUpdateCanvases();
            var ports = new List<Vector2>(); var schools = new List<int>(); var corners = new Vector3[4]; float room = 1;
            foreach (var id in GameData.Starters)
            {
                var well = page.Find("card " + id + "/stage well") as RectTransform; if (!well) return;      // the page is still being built
                well.GetWorldCorners(corners); room = Mathf.Min(room, (corners[1].y - corners[0].y) / Mathf.Max(1, Screen.height));
                ports.Add(new Vector2((corners[0].x + corners[3].x) * .5f / Mathf.Max(1, Screen.width), corners[0].y / Mathf.Max(1, Screen.height)));
                schools.Add(GameData.Species(id).element switch { "火" => 0, "水" => 1, "光" => 2, "暗" => 3, "森" => 4, _ => 5 });
            }
            Stage.Choose(GameData.Starters, schools, ports, picked, room);
        }

        void StartNew()
        {
            // 12-13 (QX-S, save/flow): Publish and travel only after the chosen starter has a verified main save.
            if (starting) return;
            var s = SaveRules.NewGameState(starter: picked);
            s.flags.opening = true;   // 12-23: the first flight and the first ride on the wind come before the first morning at home (OpeningFlight)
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
            GameSession.UseState(s); StartCoroutine(Leave(GameSession.Scenes["home"]));
        }
        // Clouds close over the page, then the island is built behind them.
        static IEnumerator Leave(string scene)
        {
            GameAudio.Play("pick"); TravelIris.Cross(scene, false, null, TravelIris.Closing);
            for (float t = 0; t < TravelIris.Closing + .05f; t += Mathf.Min(Time.unscaledDeltaTime, .05f)) yield return null;
            SceneManager.LoadScene(scene);
        }
        void Continue()
        {
            // 12-13 (QX-S, save/flow): Repeat the warning in the session when the title supplies the state directly.
            if (!string.IsNullOrEmpty(saveNotice)) GameSession.PendingToast = saveNotice;
            GameSession.UseState(saved);
            if (!starting) { starting = true; StartCoroutine(Leave(GameSession.Scenes.TryGetValue(saved.player.area, out var scene) ? scene : GameSession.Scenes["home"])); }
        }
    }
}
