// The title page (web scenes/TitleScene.js): the game's name, 继续游戏 / 新的开始 (or 开始游戏 without a save),
// choosing one of three starter pets, a short intro, then the home island. The first scene of the build.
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
        public const string GameName = "暖云";   // the owner's name for the game (2026-11-21); same as web TitleScene.js GAME_NAME
        public const string EnglishName = "Warm Cloud", Subtitle = "云朵上，有个暖暖的家";   // 【建议】
        static readonly Dictionary<string, string> Traits = new Dictionary<string, string> { { "acorn", "结实耐打，防御最高" }, { "shark", "活泼均衡，攻守兼备" }, { "fox", "机灵敏捷，攻击最高" } };

        public Canvas canvas;
        RectTransform root, page;
        string picked;
        GameState saved;

        void Start()
        {
            if (!FindAnyObjectByType<EventSystem>()) new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            gameObject.layer = 5;   // UI (the island behind is on Default)
            canvas = gameObject.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var sc = gameObject.AddComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080); sc.matchWidthOrHeight = 1;
            gameObject.AddComponent<GraphicRaycaster>();
            root = Rect("title", transform).Fill();
            // no painted background any more: the real home island is behind the page (TitleStage, owner 11-22)
            var st = GameSession.Store.Load(() => null);
            saved = st.source != "new" ? st.state : null;
            Show(splashShown ? "title" : "advice");
        }

        static bool splashShown;   // the notice shows once per launch

        void Show(string step)
        {
            if (page) Destroy(page.gameObject);
            page = Rect(step, root).Fill();
            // pages over the island get a soft light veil so their cards read; the title page itself keeps the view clear
            if (step != "title") Panel(page, "veil", new Color(1, 0.98f, 0.94f, step == "advice" ? 0.82f : 0.45f), FlatSmall, step == "advice").rectTransform.Fill();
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

        // a painted layer, centred on (x, y) of the screen
        static Image Layer(Transform parent, string name, Vector2 at, Vector2 size)
        {
            var spr = Art(name); if (!spr) return null;
            var img = Rect(name, parent).Place(at, new Vector2(0.5f, 0.5f), Vector2.zero, size).gameObject.AddComponent<Image>();
            img.sprite = spr; img.preserveAspect = true; img.raycastTarget = false;
            return img;
        }

        // a cloud drifting right and wrapping around beyond both screen edges
        static void Cloud(Transform parent, string name, float y, float x, float width, float speed, float alpha)
        {
            var img = Layer(parent, name, new Vector2(0.5f, y), new Vector2(width, width)); if (!img) return;
            img.color = new Color(1, 1, 1, alpha); img.rectTransform.anchoredPosition = new Vector2(x, 0);
            UiMotion.Drift(img, speed, 3600);
        }

        // the healthy-gaming notice and age rating every game published in China shows when it starts: a short splash
        // before the title page (owner 11-22: the title page keeps only 暖云), tap or wait 2.5 s
        void BuildAdvice()
        {
            splashShown = true;
            var t = Label(page, "健康游戏忠告", 44, WoodDark, true); t.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 150), new Vector2(1200, 70));
            var body = Label(page, "抵制不良游戏，拒绝盗版游戏。注意自我保护，谨防受骗上当。\n适度游戏益脑，沉迷游戏伤身。合理安排时间，享受健康生活。", 34, WoodDark);
            body.lineSpacing = 30; body.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 10), new Vector2(1400, 160));
            var age = Label(page, "适龄提示：本游戏适合 12 岁以上玩家", 26, WoodMid); age.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -120), new Vector2(1000, 44));
            var skip = page.gameObject.AddComponent<Button>(); skip.transition = Selectable.Transition.None; skip.onClick.AddListener(() => Show("title"));
            var shown = page;
            StartCoroutine(After(2.5f, () => { if (page == shown) Show("title"); }));
        }

        static System.Collections.IEnumerator After(float s, System.Action a) { yield return new WaitForSecondsRealtime(s); a(); }

        // a light watercolour capsule (GPT art, Resources/UI/Kit/btn_pill*: owner 11-22 "ui应该gpt出图"); code shapes only
        // when the art is missing
        Button Soft(string text, float w, float h, float size, System.Action click, string art = "btn_pill")
        {
            var spr = Kit(art);
            var b = Button(page, text, spr ? Color.white : new Color(1, 0.995f, 0.975f, 0.89f), Hex("5a4632"), size, click, spr ? spr : Circle);
            var img = b.GetComponent<Image>(); img.type = Image.Type.Sliced;
            if (spr) { img.sprite = spr; img.color = Color.white; foreach (var s in b.GetComponents<Shadow>()) Destroy(s); }
            var l = b.GetComponentInChildren<TMPro.TMP_Text>(); l.characterSpacing = 12; l.rectTransform.Fill(4); l.color = Hex("5a4632");
            ((RectTransform)b.transform).sizeDelta = new Vector2(w, h);
            return b;
        }

        void BuildTitle()
        {
            var logo = Layer(page, "title_logo", new Vector2(0.5f, 0.79f), new Vector2(490, 312));
            if (logo) UiMotion.Bob(logo, 6, 0.42f, 0.2f);
            else
            {
                var plate = Framed(page, "plate", false).rectTransform.Place(new Vector2(0.5f, 0.78f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(620, 260));
                var t = Label(plate, GameName, 140, WoodDark, true); t.characterSpacing = 30; t.rectTransform.Fill(); t.rectTransform.offsetMin = new Vector2(0, 64);
                var en = Label(plate, EnglishName, FsSub, WoodMid); en.characterSpacing = 8; en.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 24), new Vector2(500, 44));
            }
            // gentle storybook subtitle floating under the logo (owner ref 01_标题页.jpg)
            var subRow = Rect("subtitle", page).Place(new Vector2(0.5f, 0.63f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(540, 46));
            var sub = Label(subRow, Subtitle, FsSub, Hex("fffaf0"), true);
            sub.characterSpacing = 8; sub.outlineWidth = 0.28f; sub.outlineColor = new Color32(82, 56, 38, 225);
            sub.rectTransform.Fill();
            foreach (float sx in new[] { -216f, 216f })
            {
                var spk = KitImage(subRow, "sparkle", 26); spk.color = new Color(1f, 0.96f, 0.82f, 0.9f);
                spk.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(sx, 2), new Vector2(26, 26));
            }

            // soft leaves framing the corners + warm floating light motes
            var leaves = Art("title_leaves");
            if (leaves)
            {
                var lf = Rect("leaves", page).Fill(); lf.SetAsFirstSibling();
                var li = lf.gameObject.AddComponent<Image>(); li.sprite = leaves; li.raycastTarget = false;
                var fit = lf.gameObject.AddComponent<AspectRatioFitter>(); fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent; fit.aspectRatio = leaves.rect.width / leaves.rect.height;
                UiMotion.Bob(lf, 5, 0.25f, 0.6f);
            }
            var motePos = new[] { new Vector2(-640, 220), new Vector2(-380, -140), new Vector2(420, 190), new Vector2(680, -80), new Vector2(-180, 310), new Vector2(260, -230) };
            for (int i = 0; i < motePos.Length; i++)
            {
                float sz = 24 + (i % 3) * 8;
                var m = KitImage(page, "sparkle", sz); m.color = new Color(1f, 0.96f, 0.82f, 0.65f);
                m.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), motePos[i], new Vector2(sz, sz));
                UiMotion.Bob(m, 10 + i * 2, 0.35f + i * 0.08f, i * 0.3f);
            }

            // one warm hand-drawn capsule button; with a save it continues, and starting over sits cleanly top-right
            var start = saved != null ? Soft("继续游戏", 420, 100, 38, Continue) : Soft("开始游戏", 420, 100, 38, () => Show("choose"));
            ((RectTransform)start.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0.5f), new Vector2(0, 100), new Vector2(420, 100));
            var holder = Wrap(start.transform);
            UiMotion.Pulse(holder, 0.02f, 0.6f);
            foreach (var (txt, x) in new[] { ("»", 1f), ("«", -1f) })
            {
                var c = Label(holder, txt, 60, Hex("fffaf0"), true); c.outlineWidth = 0.28f; c.outlineColor = new Color32(90, 66, 46, 235);
                c.rectTransform.Place(new Vector2(x > 0 ? 0 : 1, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-x * 46, 4), new Vector2(80, 90));
                UiMotion.Bob(c, 4, 0.9f, x > 0 ? 0 : 0.5f);
            }

            // right-side round painted icon column (owner ref 01_标题页.jpg): 公告 + 声音开关
            void SideBadge(string icon, string text, float y, System.Action act)
            {
                var b = Button(page, "", Cream, WoodDark, 26, act, Circle);
                ((RectTransform)b.transform).Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-36, y), new Vector2(82, 82));
                KitImage(b.transform, icon, 46).rectTransform.Place(new Vector2(0.5f, 0.54f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(46, 46));
                var lb = Label(b.transform, text, FsMin, Hex("fffaf0"), true); lb.enableAutoSizing = true; lb.fontSizeMin = 20; lb.fontSizeMax = 24;
                lb.outlineWidth = 0.28f; lb.outlineColor = new Color32(82, 56, 38, 240);
                lb.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 1), new Vector2(0, -2), new Vector2(96, 28));
            }
            float y0 = saved != null ? -114 : -32;
            SideBadge("hud_mail", "公告", y0, ShowNotice);
            SideBadge("hud_settings", Prefs.Music > 0 ? "音乐" : "静音", y0 - 114, () => { Prefs.Music = Prefs.Music > 0 ? 0 : 0.7f; Prefs.Sfx = Prefs.Music > 0 ? 0.8f : 0; GameAudio.Refresh(); Show("title"); });

            // bottom left: the age-appropriate badge
            var age = Button(page, "12+", Grass, Color.white, 32, ShowAge);
            ((RectTransform)age.transform).Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(28, 44), new Vector2(86, 78));
            var al = Label(page, "适龄提示", FsMin, Hex("fffaf0"), true); al.enableAutoSizing = true; al.fontSizeMin = 20; al.fontSizeMax = 22;
            al.outlineWidth = 0.28f; al.outlineColor = new Color32(70, 50, 40, 240);
            al.rectTransform.Place(new Vector2(0, 0), new Vector2(0.5f, 1), new Vector2(71, 40), new Vector2(110, 28));
            if (saved != null)
            {
                var fresh = Soft("新的开始", 200, 66, 26, () => Show("confirm"), "btn_pill_sky");
                ((RectTransform)fresh.transform).Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-36, -32), new Vector2(190, 64));
            }
        }

        void ShowNotice() => Note("公告", "暖云 · 测试版\n\n· 新的树、房子、居民和旅店老板，都重新建模了\n· 夜里的雾灵可以「驱散」了：靠近它，挥三下\n· 草地更茂密，水边有芦苇，云影会从岛上飘过\n· 界面换上了手绘边框\n\n谢谢你来岛上玩，有什么想法随时告诉我们！");
        void ShowAge() => Note("适龄提示", "本游戏适合 12 岁以上的玩家。\n\n游戏里有轻度的卡通冒险和宠物对战，没有血腥画面。请合理安排游戏时间，注意休息。");

        void Note(string title, string body)
        {
            var dim = Rect("note dim", page).Fill(); var di = dim.gameObject.AddComponent<Image>(); di.color = new Color(0.12f, 0.08f, 0.05f, 0.25f);
            var b = dim.gameObject.AddComponent<Button>(); b.transition = Selectable.Transition.None; b.onClick.AddListener(() => Destroy(dim.gameObject));
            var card = Framed(dim, "note").rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900, 560));
            GameUI.Decorate(card);
            var t = Label(card, title, FsTitle, WoodDark, true); t.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -40), new Vector2(700, 70));
            var tx = Label(card, body, FsBody, Ink, false, TMPro.TextAlignmentOptions.TopLeft); tx.rectTransform.Fill(); tx.rectTransform.offsetMin = new Vector2(70, 60); tx.rectTransform.offsetMax = new Vector2(-70, -120);
            UiMotion.PopIn(card);
        }

        // puts a button inside a holder of the same place and size, so a breathing motion and the press feedback don't fight
        static RectTransform Wrap(Transform button)
        {
            var b = (RectTransform)button;
            var holder = Rect(b.name + " holder", b.parent);
            holder.anchorMin = b.anchorMin; holder.anchorMax = b.anchorMax; holder.pivot = b.pivot; holder.anchoredPosition = b.anchoredPosition; holder.sizeDelta = b.sizeDelta;
            holder.SetSiblingIndex(b.GetSiblingIndex());
            b.SetParent(holder, false); b.Fill();
            return holder;
        }

        void BuildConfirm()
        {
            var c = Framed(page, "confirm", true).rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(920, 460));
            GameUI.Decorate(c);
            var t = Label(c, $"现在的存档（第 {saved?.day} 天）会被清除，\n确定要重新开始吗？", 38, Ink); t.rectTransform.Fill(); t.rectTransform.offsetMin = new Vector2(48, 160);
            var no = Button(c, "取消", Yellow, WoodDark, 36, () => Show("title")); ((RectTransform)no.transform).Place(new Vector2(0.5f, 0), new Vector2(1, 0), new Vector2(-18, 48), new Vector2(260, 96));
            var yes = Button(c, "重新开始", CreamDark, WoodDark, 36, () => Show("choose")); ((RectTransform)yes.transform).Place(new Vector2(0.5f, 0), new Vector2(0, 0), new Vector2(18, 48), new Vector2(260, 96));
        }

        void BuildChoose()
        {
            RectTransform headBox;
            if (HeaderRibbon is Sprite rib)
            {
                var hi = Rect("head", page).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -28), new Vector2(680, 92)).gameObject.AddComponent<Image>();
                hi.sprite = rib; hi.type = Image.Type.Sliced; hi.pixelsPerUnitMultiplier = 1.55f; hi.raycastTarget = false;
                headBox = hi.rectTransform;
            }
            else headBox = Panel(page, "head", Yellow, null, false, true).rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -28), new Vector2(680, 84));
            var head = Label(headBox, "选一只伙伴，陪你一起出发", 40, WoodDark, true); head.rectTransform.Fill();
            var back = BackButton(page, () => Show("title"), 108); ((RectTransform)back.transform).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(36, -26), new Vector2(108, 108));
            var starters = GameData.Starters;
            var turfSp = FrameArt("pet_turf_pad");
            var ribSp = FrameArt("npc_ribbon");
            for (int i = 0; i < starters.Count; i++)
            {
                var id = starters[i]; var sp = GameData.Species(id);
                bool on = picked == id;
                var card = Framed(page, "card " + id, true);
                card.color = on ? Hex("fff7e0") : Color.white;
                card.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2((i - 1) * 536, on ? 34 : 16), new Vector2(496, 668));
                if (on) card.rectTransform.localScale = Vector3.one * 1.03f;
                var btn = card.gameObject.AddComponent<Button>(); btn.transition = Selectable.Transition.None;
                btn.onClick.AddListener(() => { GameAudio.Play("click", 0.8f); picked = id; Show("choose"); });
                card.gameObject.AddComponent<UiPress>();

                // element-tinted storybook stage backdrop + grass/daisy turf pad + live 3D pet
                var stageWell = SubPanel(card.transform, "stage well", Color.Lerp(ElementColor(sp.element), Color.white, 0.78f), false).rectTransform;
                stageWell.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -28), new Vector2(436, 286));
                if (turfSp)
                {
                    var tf = Rect("turf", stageWell).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 12), new Vector2(310, 180)).gameObject.AddComponent<Image>();
                    tf.sprite = turfSp; tf.preserveAspect = true; tf.raycastTarget = false;
                }
                var stage = PetStage.Create(stageWell, "pet3d");
                ((RectTransform)stage.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 32), new Vector2(290, 290));
                if (stage.Show("pet_" + id, on ? -14 : 12)) { if (on) stage.Act("happy"); }
                else
                {
                    Destroy(stage.gameObject);
                    var img = Rect("art", stageWell).Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 12), new Vector2(240, 240)).gameObject.AddComponent<Image>();
                    img.sprite = Resources.Load<Sprite>("Icons/Pets/pet_" + id); img.preserveAspect = true; img.raycastTarget = false;
                }
                KitImage(stageWell, ElementBadge(sp.element), 52).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(14, -14), new Vector2(52, 52));
                Chip(stageWell, sp.element + "属性", ElementColor(sp.element), 112, 42).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(72, -19), new Vector2(112, 42));
                if (on)
                {
                    var tk = KitImage(stageWell, "tick", 54); tk.rectTransform.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-14, -14), new Vector2(54, 54));
                    UiMotion.PopIn(tk.rectTransform);
                }

                // curved name ribbon
                RectTransform namePlate;
                var ribSlice = SlicedFrame("npc_ribbon", new Vector4(110, 20, 110, 20));
                if (ribSlice)
                {
                    var rp = Rect("ribbon", card.transform).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, -326), new Vector2(360, 86)).gameObject.AddComponent<Image>();
                    rp.sprite = ribSlice; rp.type = Image.Type.Sliced; rp.pixelsPerUnitMultiplier = 1.45f; rp.raycastTarget = false;
                    namePlate = rp.rectTransform;
                }
                else namePlate = Panel(card.transform, "ribbon", Picked, RoundSmall, false).rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, -326), new Vector2(300, 64));
                var n = Label(namePlate, sp.name, 38, WoodDark, true); n.rectTransform.Fill(); n.rectTransform.offsetMin = new Vector2(44, 12); n.rectTransform.offsetMax = new Vector2(-44, -4);

                // structured trait + explore/work tags
                var trait = Label(card.transform, Traits.GetValueOrDefault(id, ""), FsSub, WoodDark, true);
                trait.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -378), new Vector2(436, 44));
                var strong = GameData.Elements.Where(e => Elements.Multiplier(sp.element, e) > 1).ToList();
                var weak = GameData.Elements.Where(e => Elements.Multiplier(e, sp.element) > 1).ToList();
                var matchup = Label(card.transform, $"克制：{string.Join("、", strong)}　　弱点：{string.Join("、", weak)}", FsMin, WoodMid);
                matchup.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -424), new Vector2(436, 40));

                void SkillLine(float y, string tag, string val)
                {
                    Chip(card.transform, tag, Hex("e4d6bb"), 92, 40).Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(38, y), new Vector2(92, 40));
                    var v = Label(card.transform, val, FsMin, Ink, true, TextAlignmentOptions.Left);
                    v.rectTransform.Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(142, y), new Vector2(316, 40));
                }
                SkillLine(84, "探索", Explore.SkillNames.GetValueOrDefault(sp.explore, sp.explore));
                SkillLine(34, "打工", PetCare.Work.GetValueOrDefault(sp.work)?.name ?? sp.work);
            }
            var go = Button(page, "就选它", picked != null ? Yellow : CreamDark, WoodDark, 38, () => { if (picked != null) Show("intro"); });
            go.interactable = picked != null;
            ((RectTransform)go.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 28), new Vector2(380, 98));
        }

        void BuildIntro()
        {
            var sp = GameData.Species(picked);
            var c = Framed(page, "intro", true).rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1260, 660));
            GameUI.Decorate(c);
            var well = SubPanel(c, "well", Color.Lerp(ElementColor(sp.element), Color.white, 0.8f), false).rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(48, 0), new Vector2(380, 460));
            if (FrameArt("pet_turf_pad") is Sprite turf)
            {
                var tf = Rect("turf", well).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 24), new Vector2(320, 190)).gameObject.AddComponent<Image>();
                tf.sprite = turf; tf.preserveAspect = true; tf.raycastTarget = false;
            }
            var stage = PetStage.Create(well, "pet3d");
            ((RectTransform)stage.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 52), new Vector2(320, 340));
            if (stage.Show("pet_" + picked, -16)) stage.Act("happy");
            else
            {
                Destroy(stage.gameObject);
                var img = Rect("art", well).Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(300, 300)).gameObject.AddComponent<Image>();
                img.sprite = Resources.Load<Sprite>("Icons/Pets/pet_" + picked); img.preserveAspect = true; img.raycastTarget = false;
            }
            var h = Label(c, $"{sp.name}成为了你的伙伴！", 46, WoodDark, true, TextAlignmentOptions.Left); h.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(468, -64), new Vector2(740, 70));
            var t = Label(c, "飞艇把你们送到了云海上的一座小浮岛。\n从今天起，这里就是你们的家。\n\n坐飞艇去远方的岛屿探险，\n天黑前记得回家。", 34, Ink, false, TextAlignmentOptions.TopLeft);
            t.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(468, -156), new Vector2(740, 320));
            var go = Button(c, "开始冒险", Yellow, WoodDark, 38, StartNew); ((RectTransform)go.transform).Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(468, 52), new Vector2(380, 100));
        }

        void StartNew()
        {
            GameSession.Store.Wipe();
            var s = SaveRules.NewGameState(starter: picked);
            GameSession.UseState(s);
            GameSession.Store.Save(s);
            SceneManager.LoadScene(GameSession.Scenes["home"]);
        }

        void Continue()
        {
            GameSession.UseState(saved);
            var area = saved.player.area;
            SceneManager.LoadScene(GameSession.Scenes.TryGetValue(area, out var scene) ? scene : GameSession.Scenes["home"]);
        }
    }
}
