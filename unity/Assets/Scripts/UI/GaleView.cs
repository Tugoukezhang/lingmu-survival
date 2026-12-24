// The 「乘风」 battle (docs/23, rules in Rules/Gale.cs, stage in World/GaleArena.cs).
// Press anywhere and pull back: tapered dashes show where your pet will fly, bent by the wind; let go and it bounces off
// rocks and the stone rim into 1–3 wild pets, raising their 安心 (calm). Elemental matchups (×1.35 / ×0.75) and learned
// skills boost your bumps; you can toss snacks, use a vine net from calm >= 60, toggle 2× speed, or quick-calm weak foes.
// When calm is full, draw a circle round a wild pet to take it home, or let them go via the shared BattleOutcomeView.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Lingmu.Game;
using Lingmu.Player;
using Lingmu.Rules;
using Lingmu.World;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
// 12-13 (QX-U, battle HUD): 读长按与移出事件，松手不消耗道具。
using UnityEngine.EventSystems;
using static Lingmu.UI.UiKit;

namespace Lingmu.UI
{
    public class GaleView : MonoBehaviour
    {
        GameSession session; BattleOutcomeView outcome;
        GaleState g; GaleArena arena;
        readonly List<GaleArena.PetView> teamViews = new List<GaleArena.PetView>();
        GaleArena.PetView meView => teamViews[g.b.me.active];
        readonly List<GaleArena.PetView> foeViews = new List<GaleArena.PetView>();
        // 12-12 (QR, review round 9): A fixed field pool replaces spawning a sphere and coroutine for each light. 建议
        readonly Transform[] orbViews = new Transform[Gale.OrbMax];
        readonly GaleOrb[] lights = new GaleOrb[Gale.OrbMax];
        readonly float[] lightBorn = new float[Gale.OrbMax], lightStar = new float[Gale.OrbMax];
        int orbCount;
        // 12-13 (QX-U, battle HUD): 继续复用拾光顺序缓冲，教学只讲首次遇到的机制。
        readonly GaleOrbTake[] ordered = new GaleOrbTake[Gale.OrbMax];
        static readonly HashSet<string> learned = new HashSet<string>();
        readonly List<string> notes = new List<string>(6);
        int targetIdx;
        string phase;                       // intro | aim | rail | moving | wild | circle | done

        // camera handed back when the battle ends
        Camera cam; OrbitCamera orbit; bool orbitWas; Vector3 camPos; Quaternion camRot;
        float camFov; bool camWasOrtho;

        // HUD
        RectTransform hud, strokeLayer, foeCard, meCard, snackPanel, feedbackLayer;
        // 12-13 (QX-U, battle HUD): 角上的读数与出手控件各自成组，换阶段时整组收起。 建议
        const float U = GridStep;
        RectTransform bond, modes, launch, windCard, tipBox, hintBox, recommendation;
        TextMeshProUGUI hint, foeName, meName, windText, calmText, vigorText, speedText, netText, foeSwitchText;
        TextMeshProUGUI railText, snackText, temperament, launchText, itemTip;
        Bar calmBar, vigorBar, powerMeter;
        Image windArrow, foeBadge, meBadge, railShade, pullArrow, launchPanel;
        static readonly Color PullBase = Hex("3D5048"), PullVeil = Hex("594769"), PullClear = Hex("236547");
        readonly Image[] shields = new Image[3];
        RectTransform shieldRow;
        TextMeshProUGUI shieldText;
        Button fleeBtn, letGoBtn, snackBtn, netBtn, speedBtn, quickBtn, foeSwitchBtn, railBtn, openBtn, shutBtn;
        string snackInfo, netInfo;
        // 12-13 (QX-U, battle HUD): 同一存档切换场景不重播拖动教学，退出游戏后不额外写存档。
        static int aimCount;
        static string sessionKey;
        bool reprojecting;
        bool showingPower, showingVeils, coached;
        readonly Image[] bondPips = new Image[Gale.BondMax];
        // 12-12 (QR, review round 9): A ring of dots covers the usual finger loop without adding UI objects while drawing. 建议
        readonly Image[] strokeDots = new Image[80];
        // 12-12 (QR, review round 9): Reuse eight paired HUD slots across matches, including a full party chain and its pickups. 建议
        const int FeedbackCount = 8;
        readonly Pop[] pops = new Pop[FeedbackCount];
        readonly Flight[] flights = new Flight[FeedbackCount];
        readonly Button[] foods = new Button[4];
        readonly Image[] foodArt = new Image[4], foodLove = new Image[4];
        readonly string[] foodIds = new string[4];

        // input & options
        bool dragging; Vector2 anchor; GV aimDir; float aimPower; bool aimOk;
        GV previewWind; int previewTurn;
        // 12-12 (QR, review round 9): Reserve the gesture samples independently of visible ink. Long loops still reach the rules in full. 建议
        readonly List<GV> stroke = new List<GV>(128);
        readonly List<GV> railPath = new List<GV>();
        // 12-13 (QX-U, battle HUD): 记录实际用过的机制，取消每轮重复播报。
        bool railCapped, fast;
        // 12-13 (QW, owner feedback): GaleFx reads the live replay speed for pet poses. 建议
        internal float Speed => fast ? 2f : 1f;

        // 12-13 (QW, owner feedback): Preload the short layers when an arena opens. Keep the last six in burst atlas order. 建议
        enum Cue { Tick, Lift, Launch, Wind, Rock, Rim, Tap, Pop, Thump, Tail, Link, Finish, Fire, Water, Light, Dark, Leaf, Air }
        static readonly string[] Layers = {
            "Sfx/gale_tick", "Sfx/gale_lift", "Sfx/gale_launch", "Sfx/gale_wind", "Sfx/gale_rock", "Sfx/gale_rim",
            "Sfx/gale_tap", "Sfx/gale_pop", "Sfx/gale_thump", "Sfx/gale_tail", "Sfx/gale_link", "Sfx/gale_finish",
            "Sfx/gale_fire", "Sfx/gale_water", "Sfx/gale_light", "Sfx/gale_dark", "Sfx/gale_leaf", "Sfx/gale_air"
        };
        static readonly float[] LinkPitch = { .667f, .749f, .840f, 1, 1.122f, 1.335f };
        // 12-13 (QW, owner feedback): Same-frame relays need headroom in the shared mix. 建议
        int links, pullStep, soundFrame = -1, voicesThisFrame;
        float nextTick;
        void Sound(Cue cue, float volume, float pitch = 1) => GameAudio.Layer(Layers[(int)cue], volume, Speed * pitch);

        // 12-13 (QW, owner feedback): Four detents. Hysteresis and a short gap suppress chatter when a thumb trembles. 建议
        void Tension(float power)
        {
            int step = Mathf.Clamp(Mathf.FloorToInt(power * 4 + .04f), 0, 4);
            if (step <= pullStep)
            {
                if (power < pullStep * .25f - .055f) pullStep = step;
                return;
            }
            pullStep = step;
            if (arena.fx.Beat < nextTick) return;
            nextTick = arena.fx.Beat + .065f;
            Sound(Cue.Tick, .19f + .025f * step, .79f + .105f * step);
            Haptics.Pulse(10, 32 + step * 8, Speed);
        }

        // 12-13 (QW, owner feedback): Use a separate attack, element and after-ring. Scale the attack by tier, not calm gained. 建议
        // 12-13 (QW, owner feedback): Count the relay at the active card, independent of which pet receives it.
        void ContactCue(GaleArena.PetView hitter, GaleFx.Weight tier, bool link)
        {
            var feel = GaleFx.Feel[(int)tier];
            float weight = Mathf.InverseLerp(.04f, .19f, feel.kick);
            var body = tier == GaleFx.Weight.Graze ? Cue.Tap :
                tier is GaleFx.Weight.Hit or GaleFx.Weight.Combo ? Cue.Pop : Cue.Thump;
            // 12-13 (QW, owner feedback): Duck the additional contacts, retaining the note for every link. 建议
            if (Time.frameCount != soundFrame) { soundFrame = Time.frameCount; voicesThisFrame = 0; }
            float mix = 1f / (1 + 1.5f * voicesThisFrame++);
            float gain = (link ? .82f : 1) * mix;
            Sound(body, gain * (.36f + .29f * weight), 1.1f - .20f * weight);
            Sound((Cue)((int)Cue.Fire + GaleFx.ElementIndex(hitter)), gain * (.18f + .14f * weight));
            Sound(Cue.Tail, gain * (.10f + .14f * weight), .91f + .22f * weight);
            Haptics.Pulse(feel.ms, feel.amplitude, Speed, tier == GaleFx.Weight.Crit);
            if (!link) return;
            links++;
            // 12-13 (QW, owner feedback): Ascend a pentatonic octave without masking simultaneous hand-offs. 建议
            Sound(Cue.Link, .38f * mix, LinkPitch[Mathf.Min(links, LinkPitch.Length) - 1]);
        }

        // 12-13 (QW, owner feedback): The finish arpeggio and major tick enter together after the contact hold. 建议
        internal void FinishCue()
        {
            Sound(Cue.Finish, .53f);
            Haptics.Pulse(32, 200, Speed, true);
        }

        WaitForSeconds Wait(float sec) => new WaitForSeconds(sec / Speed);

        public bool Busy => phase is "moving" or "wild" or "done";
        public string Phase => phase;
        public GaleState State => g;

        public static GaleView Create(Transform parent)
        {
            var root = Rect("gale", parent).Fill();
            var v = root.gameObject.AddComponent<GaleView>(); v.Build(root); root.gameObject.SetActive(false); return v;
        }

        // ---------- HUD ----------
        void Build(RectTransform root)
        {
            hud = root;
            strokeLayer = Rect("stroke", root).Fill();
            railShade = Rect("rail shade", strokeLayer).Fill().gameObject.AddComponent<Image>();
            railShade.color = new Color(.12f, .18f, .19f, .16f); railShade.raycastTarget = false;
            // 12-12 (QR, review round 9): Share one sprite for the stroke. All points can batch underneath the HUD. 建议
            for (int i = 0; i < strokeDots.Length; i++)
            {
                strokeDots[i] = Panel(strokeLayer, "dot", new Color(1, .93f, .62f, .95f), FlatCircle, false);
                strokeDots[i].gameObject.SetActive(false);
            }
            // 12-13 (QX-U, battle HUD): 两张状态卡同纸、同内边距。多人只扩右侧切换位，读数不跟着移动。 建议
            RectTransform Combatant(string name, out Image badge)
            {
                var card = Panel(root, name, Color.white, MilkCard, false).rectTransform;
                var medallion = Rect("element", card);
                medallion.TopL(2 * U, name == "foe card" ? 4 * U : 2 * U, 9 * U, 9 * U);
                badge = KitImage(medallion, "el_normal", 8 * U);
                badge.rectTransform.Fill(.22f * U);
                return card;
            }
            foeCard = Combatant("foe card", out foeBadge);
            foeCard.TopL(6 * U, 3 * U, 52 * U, 17 * U);
            foeName = Single(Label(foeCard, "", FsBody, Ink, true, TextAlignmentOptions.Left));
            foeName.TopL(13 * U, U, 25 * U, 5 * U);
            var tag = Panel(foeCard, "temper", Hex("E6DCEE"), Capsule, false);
            tag.TopL(39 * U, 1.5f * U, 11 * U, 4 * U);
            temperament = Single(Label(tag.transform, "", FsMin, Ink, true));
            temperament.rectTransform.Fill();
            foeSwitchBtn = Button(foeCard, "1/2", CreamDark, Ink, FsSub, CycleTarget);
            foeSwitchBtn.TopR(2 * U, 2 * U, 13 * U, 13 * U);
            foeSwitchText = foeSwitchBtn.GetComponentInChildren<TextMeshProUGUI>();
            KitImage(foeCard, "heart", 4 * U).TopL(12 * U, 11 * U, 4 * U, 4 * U);
            calmBar = MakeBar(foeCard, "calm", Red);
            calmBar.root.TopL(17 * U, 12 * U, 19 * U, 2 * U);
            calmBar.value.gameObject.SetActive(false);
            calmText = Single(Label(foeCard, "", FsMin, Ink, true, TextAlignmentOptions.Left));
            calmText.TopL(38 * U, 10.5f * U, 13 * U, 5 * U);
            shieldRow = Rect("fog shields", foeCard).TopL(13 * U, 6 * U, 38 * U, 4 * U);
            for (int i = 0; i < shields.Length; i++)
            {
                var socket = Panel(shieldRow, "socket", Color.white, BarTrack, false).LowL(i * 8 * U, .5f * U, 7 * U, 3 * U);
                shields[i] = Panel(socket, "shield", Hex("9068B2"), BarFill, false);
                shields[i].rectTransform.Fill(3);
            }
            shieldText = Single(Label(shieldRow, "", FsMin, Ink, true, TextAlignmentOptions.Left));
            shieldText.LowL(25 * U, 0, 13 * U, 4 * U);

            // 12-13 (QX-U, battle HUD): 左下留两行固定读数，下半张只在能选罐时出现。 建议
            meCard = Combatant("me card", out meBadge);
            meCard.LowL(6 * U, 3 * U, 62 * U, 28 * U);
            meName = Single(Label(meCard, "", FsBody, Ink, true, TextAlignmentOptions.Left));
            Single(Label(meCard, "活力", FsMin, Ink, true)).TopL(12 * U, 7 * U, 7 * U, 4 * U);
            vigorBar = MakeBar(meCard, "vigor", Grass);
            vigorBar.value.gameObject.SetActive(false);
            vigorText = Single(Label(meCard, "", FsMin, Ink, true));
            vigorText.TopR(2 * U, 7 * U, 13 * U, 4 * U);
            bond = Panel(meCard, "bond", Color.white, SlotFilled, false).TopR(2 * U, U, 18 * U, 5 * U);
            Single(Label(bond, "羁绊", FsMin, Ink, true)).TopL(.5f * U, 0, 7 * U, 5 * U);
            for (int i = 0; i < bondPips.Length; i++)
            {
                var socket = Panel(bond, "socket", Milk, FlatCircle, false).TopL((8 + i * 3) * U, 1.1f * U, 2.8f * U, 2.8f * U);
                bondPips[i] = Panel(socket, "pip", Rule, FlatCircle, false);
                bondPips[i].rectTransform.Fill(3);
            }

            // 12-13 (QX-U, battle HUD): 风向盘与倍速、溜走同角。箭头随风旋转，风力短名保留在盘内。 建议
            windCard = Rect("wind", root).TopR(36 * U, 3 * U, 13 * U, 13 * U);
            var dial = Medal(windCard, "compass", 12 * U, SeaTint);
            dial.Middle(0, 0, 12 * U, 12 * U);
            Panel(dial, "ticks", Hex("5F95AB"), CompassTicks, false).rectTransform.Fill(4);
            var arrow = Rect("arrow", dial).Middle(0, 1.35f * U, 7 * U, 7 * U);
            windArrow = Panel(arrow, "shaft", Hex("457F99"), Capsule, false);
            windArrow.Middle(-.5f * U, 0, 5 * U, U);
            Panel(arrow, "head", Hex("457F99"), Direction, false).Middle(2 * U, 0, 3 * U, 3 * U).localRotation = Quaternion.Euler(0, 0, -90);
            Panel(arrow, "hub", Milk, FlatCircle, false).Middle(0, 0, U, U);
            windText = Single(Label(dial, "", FsMin, Ink, true));
            windText.Middle(0, -3.2f * U, 7 * U, 3.5f * U);
            speedBtn = BattleKey(root, "2倍速", null, ToggleSpeed, 13);
            speedBtn.TopR(21 * U, 3 * U, 13 * U, 13 * U);
            speedText = speedBtn.GetComponentInChildren<TextMeshProUGUI>();
            speedText.text = "2×";
            speedText.Middle(0, 1.8f * U, 8 * U, 4.5f * U);
            var speedFace = speedText.transform.parent;
            for (int i = 0; i < 2; i++)
                Panel(speedFace, "forward", WoodMid, Direction, false).Middle((i * 2.5f - 1.25f) * U, -2 * U, 2.5f * U, 2.5f * U)
                    .localRotation = Quaternion.Euler(0, 0, -90);
            fleeBtn = BattleKey(root, "溜走", "act_door", Flee, 13);
            fleeBtn.TopR(6 * U, 3 * U, 13 * U, 13 * U);
            hintBox = Panel(root, "hint", WoodMid, Capsule, false).rectTransform;
            hint = Single(Label(hintBox, "", FsSub, Ivory, true));
            hint.Pad(2 * U, 0, 2 * U, 0);

            // 12-13 (QX-U, battle HUD): 拖动前提示贴近罐子，开始拖动后力度和首碰结果固定在下方。
            launchPanel = Panel(root, "launch gesture", PullBase, Capsule, false);
            launch = launchPanel.Middle(0, 0, 14 * U, 7 * U);
            pullArrow = Panel(launch, "pull arrow", Picked, Direction, false);
            launchText = Single(Label(launch, "", FsBody, Ivory, true));
            powerMeter = MakeBar(launch, "power", Sky);
            powerMeter.root.Middle(2.5f * U, -2.2f * U, 27 * U, 1.8f * U);
            powerMeter.value.gameObject.SetActive(false);

            // 12-13 (QX-U, battle HUD): 右下两枚道具键只留短名和库存，长按说明与零食菜单共用上方空间。 建议
            letGoBtn = Button(root, "让它回去", CreamDark, Ink, KeyType, LetGo);
            letGoBtn.LowR(6 * U, 3 * U, 24 * U, 13 * U);
            snackBtn = BattleKey(root, "喂零食", "item_berry", ToggleSnacks, 16);
            snackBtn.LowR(6 * U, 3 * U, 16 * U, 16 * U);
            netBtn = BattleKey(root, "藤网", "item_net_vine", UseVineNet, 16);
            netBtn.LowR(24 * U, 3 * U, 16 * U, 16 * U);
            snackText = CountBadge(snackBtn);
            netText = CountBadge(netBtn);
            tipBox = Panel(root, "item tip", WoodMid, Capsule, false).LowR(6 * U, 21 * U, 36 * U, 6 * U);
            itemTip = Single(Label(tipBox, "", FsMin, Ivory, true));
            itemTip.Pad(2 * U, 0, 2 * U, 0);
            railBtn = Button(root, "风轨", CreamDark, Ink, KeyType, ToggleRail);
            railText = railBtn.GetComponentInChildren<TextMeshProUGUI>();
            quickBtn = Button(root, "一键安抚", CreamDark, Ink, KeyType, DoQuickCalm);
            quickBtn.LowR(58 * U, 4 * U, 20 * U, 13 * U);
            snackPanel = Panel(root, "snack panel", Color.white, MilkCard).LowR(6 * U, 21 * U, 84 * U, 17 * U);
            for (int i = 0; i < foods.Length; i++)
            {
                int slot = i;
                foods[i] = Button(snackPanel, "零食", Cream, Ink, FsMin, () => UseSnack(foodIds[slot]));
                foods[i].LowL((2 + i * 20) * U, 1.5f * U, 19 * U, 14 * U);
                // 12-24 (Claude): the snack itself above its name, a small star on the favourite one. 建议
                foods[i].GetComponentInChildren<TextMeshProUGUI>().Pad(.5f * U, U, .5f * U, 8.4f * U);
                foodArt[i] = KitGlyph(foods[i].transform, "icon", null); foodArt[i].Dock(.5f, 1, .5f, 1, 0, -U, 7.4f * U, 7.4f * U);
                foodLove[i] = KitImage(foods[i].transform, "badge_star_gold", 3.6f * U); foodLove[i].Dock(.5f, 1, .5f, 1, 4.6f * U, -.6f * U, 3.6f * U, 3.6f * U);
            }
            // 12-13 (QX-U, battle HUD): 所有状态都使用同一个 HUD 实例，反馈层始终在最上面。
            BuildTinHud();
            feedbackLayer = Rect("calm feedback", root).Fill();
            var outline = Resources.Load<Material>("Materials/FloatTextBold");
            for (int i = 0; i < FeedbackCount; i++)
            {
                var heart = KitImage(feedbackLayer, "heart", 42);
                heart.name = "calm heart"; heart.raycastTarget = false; heart.Middle(0, 0, 42, 42);
                heart.gameObject.SetActive(false);
                flights[i] = new Flight { icon = heart };
                // 12-13 (QW, owner feedback): 战斗标签和飘字套用字阶，保留原效果调用和时机。 建议
                var text = Single(Label(feedbackLayer, "", FsTitle, Color.white, true));
                if (outline) text.fontSharedMaterial = outline;
                text.Middle(0, 0, 540, 74); text.gameObject.SetActive(false);
                pops[i] = new Pop { label = text };
            }
        }

        // 12-13 (QX-U, battle HUD): 共用计数角标。按住后读取当前目标说明，移出或失活时同时清掉说明。 建议
        TextMeshProUGUI CountBadge(Button button)
        {
            var badge = Panel(button.transform, "stock", WoodMid, Capsule, false);
            badge.TopR(0, 0, 5.5f * U, 4.5f * U);
            var count = Single(Label(badge.transform, "", FsMin, Ivory, true));
            count.rectTransform.Fill(1);
            button.gameObject.AddComponent<GaleItemHold>().show = on =>
            {
                if (on)
                {
                    snackPanel.gameObject.SetActive(false);
                    itemTip.text = button == netBtn ? netInfo : snackInfo;
                }
                tipBox.gameObject.SetActive(on);
            };
            return count;
        }

        // 12-13 (QX-U, battle HUD): 段名、效果和推荐分开，推荐永远跟随规则，手选只影响这一弹。 建议
        RectTransform goals, streak, bankTag, tally, coach;
        readonly Image[] steps = new Image[3], goalIcons = new Image[3];
        readonly TextMeshProUGUI[] stepNames = new TextMeshProUGUI[3], intentWords = new TextMeshProUGUI[3];
        static readonly string[] Goals = { "破雾", "安抚", "画圈" };
        static readonly string[] Lessons = { "拉开罐子瞄准", "先关罐把雾壳撞碎", "安心满了画个圈" };
        const string CoachKey = "lm_gale_coach";
        TextMeshProUGUI streakText, bankText, totals, lesson;
        // 12-13 (QX-A r3): Update the pill and the second tally line without rebuilding HUD objects.
        TextMeshProUGUI openHint, shutHint, nextShot;
        Image veil;
        int step, combo, coachIndex, dryShots;
        float lessonStart, hintUntil, handoffStart, actionEnd;
        bool skipTurn;
        bool? lidChoice;
        // 12-13 (QX-A r3): Selection, launch, preview and the recommendation read the same defence.
        bool Open => lidChoice ?? Gale.AutoOpen(g, CurrentFoe());
        GaleArena.PetView bankOwner;
        GaleShot prediction;

        // 12-13 (QX-U, battle HUD): 只有当前半边填鹅黄，另一半露出共用凹槽。图标使用独立透明切片。 建议
        Button TinKey(bool open)
        {
            string title = open ? "开罐" : "关罐";
            var hit = Panel(modes, "button " + title, Color.clear, FlatSmall);
            hit.LowL((open ? 0 : 29) * U, 0, 29 * U, 12 * U);
            var face = Panel(hit.transform, "selected tin", Yellow, Capsule, false);
            face.rectTransform.Fill(2);
            var key = KitClick(hit, () => PickMode(open), face);
            var art = Resources.Load<Sprite>(open ? "UI/Battle/tin_open" : "UI/Battle/tin_closed");
            KitGlyph(hit.transform, "tin", art).TopL(2 * U, 2 * U, 7 * U, 8 * U);
            Single(Label(hit.transform, title, FsBody, Ink, true)).TopL(10 * U, U, 8 * U, 5 * U);
            // 12-13 (QX-A r3): The guardian has a light veil, never a regular shell. 建议
            var effect = Single(Label(hit.transform, "", FsMin, Ink, true, TextAlignmentOptions.Left));
            effect.TopL(10 * U, 6 * U, 18 * U, 4 * U);
            if (open) openHint = effect; else shutHint = effect;
            return key;
        }

        // 12-13 (QX-U, battle HUD): 标签只建一次。可点的教学和小结用透明大触区套住矮纸条。 建议
        void BuildTinHud()
        {
            goals = Panel(hud, "goals", Color.white, HudFrost, false).rectTransform;
            for (int i = 0; i < steps.Length; i++)
            {
                steps[i] = Panel(goals, "step " + (i + 1), Yellow, Capsule, false);
                var part = steps[i].rectTransform;
                part.anchorMin = new Vector2(i / 3f, 0);
                part.anchorMax = new Vector2((i + 1) / 3f, 1);
                part.offsetMin = new Vector2(.55f * U, .55f * U);
                part.offsetMax = -part.offsetMin;
                goalIcons[i] = KitGlyph(part, "goal icon", Kit(i == 0 ? "orn_cloud" : i == 1 ? "heart" : "act_net"));
                goalIcons[i].Dock(0, .5f, 0, .5f, 1.35f * U, 0, 4.6f * U, 4.6f * U);
                stepNames[i] = Single(Label(part, "", FsBody, Ink, true));
                stepNames[i].rectTransform.Fill();
                intentWords[i] = Bubble("intent " + i, out _);
            }
            veil = Panel(calmBar.root, "fog veil", Hex("9989B8", .52f), Capsule, false);
            veil.rectTransform.Fill();
            modes = Panel(meCard, "tin modes", Color.white, SlotFilled, false).LowL(2 * U, 2 * U, 58 * U, 12 * U);
            openBtn = TinKey(true);
            shutBtn = TinKey(false);
            recommendation = Panel(modes, "recommended", WoodMid, Capsule, false).rectTransform;
            Single(Label(recommendation, "推荐", FsMin, Ivory, true)).rectTransform.Fill();
            streakText = Bubble("combo", out streak);
            bankText = Bubble("bank", out bankTag);

            var result = Panel(hud, "shot tally", Color.clear, FlatSmall);
            tally = result.rectTransform;
            KitClick(result, () => skipTurn = true);
            var sheet = Panel(tally, "summary", Color.white, MilkCard, false);
            // 12-13 (QX-A r3): Real totals on the first line, one action on the second, inside the same MilkCard. 建议
            sheet.Pad(0, U, 0, U);
            totals = Single(Label(sheet.transform, "", FsSub, Ink, true));
            totals.Pad(2 * U, 5 * U, 2 * U, .5f * U);
            nextShot = Single(Label(sheet.transform, "", FsMin, GrassDark, true));
            nextShot.Pad(2 * U, .5f * U, 2 * U, 5.5f * U);
            var tutorial = Panel(hud, "coach", Color.clear, FlatSmall);
            coach = tutorial.rectTransform;
            KitClick(tutorial, DismissCoach);
            var paper = Panel(coach, "lesson", WoodMid, Capsule, false);
            paper.Pad(0, 6 * U, 0, 0);
            lesson = Single(Label(paper.transform, "", FsSub, Ivory, true));
            lesson.Pad(2 * U, 0, 2 * U, 0);
            trace = Panel(hud, DecorationPrefix + "pull trace", Color.white, Capsule, false); finger = Panel(hud, DecorationPrefix + "finger", Color.white, FlatCircle, false);
            trace.gameObject.SetActive(false); finger.gameObject.SetActive(false);
            var pill = Panel(hud, "button 跳过", Color.clear, FlatSmall); pill.TopR(4 * U, 2 * U, 22 * U, 11 * U);
            var face = Panel(pill.transform, "face", new Color(1, .985f, .94f, .86f), Capsule, false); face.Pad(1.5f * U, 2.5f * U, 1.5f * U, 2.5f * U);
            leave = KitClick(pill, LeavePractice, face); Single(Label(pill.transform, "跳过", FsSub, WoodDark, true)).Pad(2 * U, 2.5f * U, 2 * U, 2.5f * U);
            pill.gameObject.SetActive(false);
        }
        // 12-23 (Claude): the ride of the opening flight (Game/OpeningFlight). One line at the top says the next move, a finger shows the pull,
        // and every key that is not needed yet stays away. 建议
        bool Practice => g != null && g.b.practice;
        Button leave;
        Image finger, trace;
        float fingerFrom;
        void Guide()
        {
            if (!Practice) return;
            bool ask = phase is "aim" or "circle";
            if (ask) lesson.text = phase == "circle" ? "安心啦！绕着它画个圈，抱抱它" : g.Foe.shell > 0 ? g.turn == 0 ? "按住罐子往后拉，再松手" : "再来一次，撞碎裹住它的雾壳" : "雾壳碎啦！碰碰它，让它安心";
            if (coach.gameObject.activeSelf != ask) coach.gameObject.SetActive(ask);
            foreach (var part in new Component[] { speedBtn, windCard, modes, meCard, snackBtn, netBtn, quickBtn, railBtn, fleeBtn, letGoBtn, goals, foeSwitchBtn }) part.gameObject.SetActive(false);
            foreach (var w in intentWords) if (phase == "aim") w.transform.parent.gameObject.SetActive(false);
            arena.Intent(g, false); temperament.text = "害怕";
            leave.gameObject.SetActive(phase != "done");
        }
        void LeavePractice()
        {
            if (!Practice || phase == "done") return;
            GameAudio.Play("flee"); var s = session; var after = outcome.Closed;
            Teardown(); after?.Invoke(); s.LeavePractice();
        }
        // The pull, shown once every two seconds until the first own one: press at the tin, draw back, let go.
        void ShowPull()
        {
            bool show = Practice && phase == "aim" && !dragging && !aimOk && g.turn == 0 && !snackPanel.gameObject.activeSelf;
            if (finger.gameObject.activeSelf != show) { finger.gameObject.SetActive(show); trace.gameObject.SetActive(show); fingerFrom = arena.fx.Beat; }
            if (!show) return;
            float t = (arena.fx.Beat - fingerFrom) % 2.1f, pull = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.35f, 1.25f, t)), on = Mathf.Clamp01(t / .22f) * (1 - Mathf.InverseLerp(1.45f, 1.75f, t));
            var from = HudPoint(meView.jelly.position + Vector3.up * .35f); var way = (HudPoint(foeViews[0].holder.position) - from).normalized; var at = from - way * (17 * U * pull);
            finger.rectTransform.Dock(.5f, .5f, .5f, .5f, 0, 0, 7.5f * U, 7.5f * U); finger.rectTransform.localPosition = at; finger.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.25f, 1, Mathf.Clamp01(t / .30f));
            trace.rectTransform.sizeDelta = new Vector2(Mathf.Max(3.2f * U, (at - from).magnitude + 3.2f * U), 3.2f * U); trace.rectTransform.localPosition = (at + from) * .5f;
            trace.rectTransform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg);
            finger.color = new Color(1, 1, 1, .92f * on); trace.color = new Color(1, .97f, .86f, .42f * on);
        }
        // Nobody is held up by the last gesture: after a while the companion goes over by itself.
        IEnumerator Hug()
        {
            float until = arena.fx.Beat + 9;
            while (phase == "circle" && arena.fx.Beat < until) yield return null;
            if (phase == "circle" && Gale.LetGo(g)) End(1.1f);
        }

        // 12-13 (QX, battle 2.0): A save has a creation timestamp and seed. Switching between saves must not reset either lesson.
        void StartCoach()
        {
            DismissCoach();
            if (g.Boss || Practice) return;
            string key = $"|{session.S.createdAt}/{session.S.seed}|";
            string seen = PlayerPrefs.GetString(CoachKey, "");
            if (seen.Contains(key)) return;
            PlayerPrefs.SetString(CoachKey, seen + key);
            coachIndex = 0;
            // 12-13 (QX-U, battle HUD): 教学占用同一个顶部位置，不积压开局提示。
            lessonStart = arena.fx.Beat;
            lesson.text = Lessons[0] + "　" + SmallRun("跳过 ›");
            coach.gameObject.SetActive(true);
            Say("");
        }

        // 12-13 (QX, battle 2.0): Bulk activation during the boss introduction must not revive an old tally or an empty lesson.
        void HideShotWidgets()
        {
            streak.gameObject.SetActive(false);
            bankTag.gameObject.SetActive(false);
            tally.gameObject.SetActive(false);
            // 12-13 (QX-U, battle HUD): 复用场景时不让上场的长按、旧轨迹或动效残留。 建议
            coach.gameObject.SetActive(false);
            tipBox.gameObject.SetActive(false);
            launch.gameObject.SetActive(false);
            bankOwner = null;
            skipTurn = false;
            if (phase != "done") { hint.text = ""; hintBox.gameObject.SetActive(false); }
            foreach (var p in pops) p.label.gameObject.SetActive(false);
            foreach (var f in flights) f.icon.gameObject.SetActive(false);
        }

        // 12-13 (QX, battle 2.0): Clear markers before the capture shrink, retreat, or result beats.
        void HideTinHud()
        {
            HideShotWidgets();
            // 12-13 (QX-U, battle HUD): 关闭抓捕前的整组控件，避免遗留角标和可点的切换键。
            goals.gameObject.SetActive(false); modes.gameObject.SetActive(false);
            meCard.gameObject.SetActive(false); foeCard.gameObject.SetActive(false);
            speedBtn.gameObject.SetActive(false); windCard.gameObject.SetActive(false);
            arena.Intent(g, false);
            for (int i = 0; i < intentWords.Length; i++)
            {
                intentWords[i].transform.parent.gameObject.SetActive(false);
                if (i < foeViews.Count && foeViews[i].revealedShell > 0)
                {
                    foeViews[i].revealedShell = 0;
                    arena.fx.ShellShow(foeViews[i], 0, g.foes[i].shellMax);
                }
            }
        }

        // 12-13 (QX-U, battle HUD): 教学结束直接回到三步目标。
        void DismissCoach()
        {
            if (Practice && phase is "aim" or "circle") return;
            // 12-13 (QX-A r3): The first real drag owns the aim line. Dismiss the lesson and its dots together.
            if (g != null && g.Boss && arena) arena.HideRoute();
            showingVeils = false;
            coach.gameObject.SetActive(false);
            UpdateHeader();
        }

        // 12-13 (QX-U, battle HUD): 点哪一半就选哪一半。即使手指没移动，也重算同一条瞄准线。
        void PickMode(bool open)
        {
            if (phase != "aim" && phase != "rail") return;
            DismissCoach();
            lidChoice = open;
            // 12-13 (QX merge): Preview the selected tin pose immediately (QX-A).
            arena.PreviewTin(open);
            Refresh();
            Reaim();
        }

        void Reaim()
        {
            if (!aimOk || phase != "aim") return;
            // 12-13 (QX-U, battle HUD): 重算同一次瞄准，保留新手提示次数。
            reprojecting = true;
            aimOk = false;
            Aim(aimDir, aimPower);
            reprojecting = false;
        }

        // 12-13 (QX, battle 2.0): Use only revealed contacts while replaying. Group capture requires every remaining pet. 建议
        void RefreshTinHud(GaleFoe foe, int calm)
        {
            int shell = g.Boss ? arena.FogCount : foeViews[targetIdx].revealedShell;
            int max = g.Boss ? shields.Length : foe.shellMax;
            shieldRow.gameObject.SetActive(max > 0);
            shieldText.text = g.Boss ? $"雾罩 ×{shell}" : $"雾壳 {shell}/{max}";
            for (int i = 0; i < shields.Length; i++)
            {
                shields[i].transform.parent.gameObject.SetActive(i < max);
                shields[i].enabled = i < shell;
            }
            veil.enabled = !g.Boss && shell > 0 && calm < Gale.CalmMax;
            bool ready = phase == "circle" || (phase != "moving" && Gale.AllCalm(g));
            step = ready ? 2 : shell > 0 && calm < Gale.CalmMax ? 0 : 1;
            // Use the visible stage, not the result already computed for the end of the shot.
            temperament.text = g.Boss
                ? step switch { 0 => "每弹沾光", 1 => "开罐安抚", _ => "画圈结缘" }
                : foe.temper == "bold" ? "好斗" : "胆小";
            // 12-13 (QX-U, battle HUD): 顶部共用一个位置。推荐与当前选择分离，多目标跟随选中的对手。 建议
            for (int i = 0; i < steps.Length; i++)
            {
                steps[i].color = i == step ? Yellow : i < step ? LeafTint : Color.clear;
                stepNames[i].color = i < step ? GrassDark : i > step ? Muted : Ink;
                goalIcons[i].color = new Color(1, 1, 1, i == step ? 1 : .58f);
                // 12-13 (QX-A r3): Name the lighthouse defence consistently with the pips. 建议
                var title = i == 0 && g.Boss ? "破罩" : Goals[i];
                stepNames[i].text = (i < step ? "✓ " : "①②③"[i] + " ") + title;
            }
            UpdateHeader();
            bool choose = phase is "aim" or "rail";
            modes.gameObject.SetActive(choose);
            if (choose)
            {
                openBtn.targetGraphic.color = Open ? Yellow : Color.clear;
                shutBtn.targetGraphic.color = Open ? Color.clear : Yellow;
                // 12-13 (QX-A r3): Overrides do not move the recommendation. 建议
                openHint.text = Gale.ModeHint(g, true, foe);
                shutHint.text = Gale.ModeHint(g, false, foe);
                recommendation.TopL((Gale.AutoOpen(g, foe) ? 19 : 48) * U, .5f * U, 9 * U, 4 * U);
            }
            if (!showingVeils) arena.Intent(g, choose, aimOk ? prediction : null);
            // 12-13 (QX-U, battle HUD): WildActs 已结算整轮，回放中不能用下一轮的倒数覆盖本次动作。
            if (phase == "wild") return;
            for (int i = 0; i < intentWords.Length; i++)
            {
                var wild = i < g.foes.Count ? g.foes[i] : null;
                // 12-13 (QX-A r3): The guardian now advertises the next action on the same chip.
                if (wild == null || wild.fled || phase is "intro" or "done")
                {
                    intentWords[i].transform.parent.gameObject.SetActive(false);
                    continue;
                }
                var v = foeViews[i];
                int value = phase == "moving" ? v.revealedCalm : wild.calm;
                // 12-13 (QX-A r3): A friendly shy pet no longer flees. Warn before both final pulls. 建议
                if (phase == "aim")
                    v.ready = !g.Boss && !v.revealedDaze && value < Gale.CalmFriendly && wild.countdown == 1;
                bool warning = wild.temper == "shy" && value < Gale.CalmFriendly && wild.countdown <= 2;
                string words = v.revealedDaze ? "晕" : value >= Gale.CalmMax ? "♥" :
                    g.Boss ? $"{Gale.BossIntent(g)} {wild.countdown}" : value >= Gale.CalmFriendly ? "♥" :
                    warning ? $"快逃了 {wild.countdown}" : wild.temper == "shy" ? $"想逃 {wild.countdown}" : $"冲撞 {wild.countdown}";
                SetBubble(intentWords[i], words, v.revealedDaze || warning || wild.countdown == 1 ? Picked : Ivory);
            }
        }

        // 12-13 (QX-U, battle HUD): 相同字号、留白及短弹入，只有内容变化才重测宽度。 建议
        readonly Dictionary<RectTransform, float> bubbleBirth = new Dictionary<RectTransform, float>();
        TextMeshProUGUI Bubble(string key, out RectTransform rect)
        {
            rect = Panel(hud, key, WoodMid, Capsule, false).Middle(0, 0, 14 * U, 6 * U);
            var words = Single(Label(rect, "", FsSub, Ivory, true));
            words.Pad(1.5f * U, 0, 1.5f * U, 0);
            return words;
        }

        void SetBubble(TextMeshProUGUI label, string value, Color color)
        {
            var box = (RectTransform)label.transform.parent;
            label.color = color;
            if (label.text == value && box.gameObject.activeSelf && bubbleBirth.ContainsKey(box)) return;
            label.text = value;
            // 12-13 (QX-U, battle HUD): 读数宽度按整格向上取整，不让标点贴边。 建议
            box.sizeDelta = new Vector2(Mathf.Max(7 * U, GridCeil(label.GetPreferredValues(value).x + 4 * U)), 6 * U);
            bubbleBirth[box] = arena.fx.Beat;
            box.gameObject.SetActive(true);
        }

        // 12-13 (QX-U, battle HUD): 为卡片、所有宠物和并发飘字预留固定空间，重排不分配列表。 建议
        readonly Rect[] occupied = new Rect[40];
        int occupiedCount;
        RectTransform stamp;
        readonly Vector3[] hudCorners = new Vector3[4];

        void Reserve(Transform control)
        {
            if (!control || !control.gameObject.activeInHierarchy) return;
            ((RectTransform)control).GetWorldCorners(hudCorners);
            var lo = Vector2.positiveInfinity;
            var hi = Vector2.negativeInfinity;
            foreach (var corner in hudCorners)
            {
                Vector2 xy = hud.InverseTransformPoint(corner);
                lo = Vector2.Min(lo, xy);
                hi = Vector2.Max(hi, xy);
            }
            occupied[occupiedCount++] = new Rect(lo, hi - lo);
        }

        // 12-13 (QX-U, battle HUD): 用实机镜头投影头顶、脚底和身体宽度，连队友及首领一起避开。 建议
        void ReservePet(GaleArena.PetView pet)
        {
            if (pet == null || !pet.holder.gameObject.activeInHierarchy) return;
            Vector2 top = HudPoint(pet.Head), foot = HudPoint(pet.jelly.position);
            float width = Mathf.Abs(HudPoint(pet.jelly.position + cam.transform.right * pet.Footprint).x - foot.x);
            float radius = Mathf.Max(8 * U, width * 1.25f);
            occupied[occupiedCount++] = UnityEngine.Rect.MinMaxRect(Mathf.Min(top.x, foot.x) - radius, foot.y - 3 * U,
                Mathf.Max(top.x, foot.x) + radius, Mathf.Max(top.y, foot.y + radius) + 2 * U);
        }

        // 12-13 (QX-U, battle HUD): 搜索只在发生碰撞时扩展，最挤时宁可让次要读数短暂让位，绝不穿过脸或上一枚气泡。 建议
        void PlaceFree(RectTransform rect, Vector2 desired, float scale)
        {
            var bounds = hud.rect;
            Vector2 size = rect.rect.size * Mathf.Max(1, scale) + Vector2.one * U;
            Vector2 half = size * .5f;
            float left = bounds.xMin + half.x + U, right = bounds.xMax - half.x - U;
            float low = bounds.yMin + half.y + U, high = bounds.yMax - half.y - 11 * U;
            var start = new Vector2(Mathf.Clamp(desired.x, left, right), Mathf.Clamp(desired.y, low, high));
            for (int r = 0; r < 13; r++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    int dy = r - Mathf.Abs(dx);
                    for (int sign = 1; sign >= -1; sign -= 2)
                    {
                        var at = start + new Vector2(dx * size.x, sign * dy * size.y);
                        if (at.y >= low && at.y <= high && at.x >= left && at.x <= right)
                        {
                            var candidate = new Rect(at - half, size);
                            int i = 0;
                            while (i < occupiedCount && !occupied[i].Overlaps(candidate)) i++;
                            if (i == occupiedCount)
                            {
                                occupied[occupiedCount++] = candidate;
                                rect.anchoredPosition = at;
                                rect.localScale = Vector3.one * scale;
                                return;
                            }
                        }
                        if (dy == 0) break;
                    }
                }
            }
            rect.localScale = Vector3.zero;
        }

        // 12-13 (QX-U, battle HUD): 用战斗帧计时，双倍速和抓帧时同样可见。 建议
        void PlaceBubble(RectTransform box, Vector2 at)
        {
            if (!box.gameObject.activeSelf) return;
            bubbleBirth.TryGetValue(box, out float start);
            PlaceFree(box, at, Mathf.SmoothStep(.80f, 1, (arena.fx.Beat - start) / .14f));
        }

        void TickTinHud()
        {
            if (phase is "intro" or "done") return;
            // 12-13 (QX-U, battle HUD): 三条教学共用约两秒半，提示过期自动恢复目标。 建议
            // 12-13 (QX-A r3): A first lighthouse line stays until aim or dismissal, never advances into ordinary lessons. 建议
            ShowPull();
            if (!g.Boss && !Practice && coach.gameObject.activeSelf && arena.fx.Beat - lessonStart >= .84f)
            {
                lessonStart = arena.fx.Beat;
                if (++coachIndex == Lessons.Length) DismissCoach();
                else lesson.text = Lessons[coachIndex] + "　" + SmallRun("跳过 ›");
            }
            if (hintBox.gameObject.activeSelf && arena.fx.Beat >= hintUntil) Say("");
            occupiedCount = 0;
            Reserve(foeCard); Reserve(meCard); Reserve(coach); Reserve(tally);
            Reserve(goals); Reserve(hintBox);
            Reserve(windCard); Reserve(speedBtn.transform); Reserve(fleeBtn.transform);
            Reserve(snackPanel); Reserve(tipBox); Reserve(snackBtn.transform); Reserve(netBtn.transform);
            Reserve(letGoBtn.transform); Reserve(railBtn.transform); Reserve(quickBtn.transform);
            if (arena.fx.Stamping)
            {
                if (stamp) Reserve(stamp);
                else occupied[occupiedCount++] = new Rect(-40 * U, hud.rect.yMax - 42 * U, 80 * U, 32 * U);
            }
            foreach (var pet in teamViews) ReservePet(pet);
            foreach (var pet in foeViews) ReservePet(pet);

            // 12-13 (QX-U, battle HUD): 力度紧贴第一段预测线；未拉动时贴在罐子下方。 建议
            if (launch.gameObject.activeSelf)
            {
                // Keep the readout still while the finger moves. Leave the actual path clear.
                Vector2 at = aimOk ? new Vector2(0, hud.rect.yMin + 10 * U)
                    : HudPoint(meView.jelly.position) - Vector2.up * 8 * U;
                PlaceFree(launch, at, 1);
            }
            for (int i = 0; i < foeViews.Count; i++)
            {
                var bubble = (RectTransform)intentWords[i].transform.parent;
                if (!bubble.gameObject.activeSelf) continue;
                var pet = foeViews[i];
                bool marked = pet.aimMark && pet.aimMark.gameObject.activeSelf;
                PlaceBubble(bubble, HudPoint(pet.Head) + new Vector2(marked ? 14 * U : 0, 6 * U));
            }
            // Keep the two live counts together, clear of the contact and relay effects.
            var counts = new Vector2(hud.rect.xMax - 16 * U, 0);
            PlaceBubble(streak, counts);
            if (bankOwner != null) PlaceBubble(bankTag, counts - Vector2.up * 9 * U);
            foreach (var p in pops)
                if (p.label.gameObject.activeSelf && p.label.alpha > 0)
                    PlaceFree(p.label.rectTransform, p.desired, p.scale);
        }

        // 12-13 (QX, battle 2.0): Orb pickups and hits share a single monotonic replay counter. 建议
        void Contact(Vector3 at)
        {
            arena.fx.ComboTick(++combo, at);
            // 12-13 (QX-U, battle HUD): 连击沿用同一气泡与字号，按每次实际碰撞重新弹入。
            SetBubble(streakText, $"连击 {combo}", Picked);
        }

        // 12-13 (QX-U, battle HUD): 直接弹出已经结算的正数，不把零排成一行，落空时给下一次操作提示。 建议
        // 12-13 (QX-A r3): Pick exactly one instruction for the next input, accounting for the upcoming skipped turn. 建议
        string NextShot(GaleShot shot)
        {
            if (Gale.AllCalm(g)) return g.Boss || Gale.NetFor(g) != null
                ? "安心满了，围着它画圈" : "没有捕宠网，点「让它回去」";
            if (g.Boss)
            {
                if (g.fog.Count > 0)
                {
                    if (dryShots > 0 && shot.litAt[g.b.me.active] >= 0)
                        return shot.hits.Exists(h => h.by < 0 && h.kind == "fog")
                            ? "碰罩时还没光，下次先沾光" : "沾了光，没撞上雾罩";
                    return "下一弹重新沾光，再撞雾罩";
                }
                // A parked tin can prevent the refill. Do not announce it until the action resolves.
                if (!g.Foe.dazed && g.bossStep == 2 && g.refills < Gale.RefillMax) return "留意回补，有罩先沾光";
                if (!g.Foe.dazed && g.bossStep == 1) return "首领在招雾，开罐接住雾团";
                return "雾罩已破，开罐靠近它";
            }
            var foe = CurrentFoe();
            if (foe.Done) foe = g.Foe;
            if (g.foes.Exists(f => !f.Done && f.temper == "shy" && f.calm < Gale.CalmFriendly &&
                f.countdown <= (f.dazed ? 2 : 3))) return "它要逃了，先挡在它前面";
            if (foe.shell > 0) return $"雾壳还剩 {foe.shell} 片，关罐用力撞";
            return g.field.wisps.Count > 0 ? "雾已破，开罐擦过雾团，多攒安心" : "雾已破，开罐蹭蹭，多攒安心";
        }

        IEnumerator Tally(GaleShot shot)
        {
            skipTurn = false;
            handoffStart = arena.fx.Beat;
            Say("");
            notes.Clear();
            if (shot.combo > 0) notes.Add($"连击 {shot.combo}");
            if (shot.banks > 0) notes.Add($"反弹 {shot.banks}");
            if (shot.cracked > 0) notes.Add($"破雾 {shot.cracked} 块");
            // A hand-off does not necessarily land a hit. The hit itself shows the full multiplier.
            if (shot.relays > 0) notes.Add($"连携 {shot.relays} 次");
            if (g.Boss)
            {
                int broken = shot.hits.Count(h => h.kind == "fogbreak");
                if (broken > 0) notes.Add($"破罩 {broken} 层");
                dryShots = broken == 0 && shot.calmTotal == 0 ? dryShots + 1 : 0;
            }
            if (shot.calmTotal > 0) notes.Add($"安心 +{shot.calmTotal}");
            totals.text = notes.Count > 0 ? "这一弹  " + string.Join(" · ", notes) : "这一弹擦肩而过";
            nextShot.text = NextShot(shot);
            totals.rectTransform.localScale = Vector3.one;
            tally.gameObject.SetActive(true);
            FitHint();
            // 12-13 (QX-A r3): Give the two lines another beat inside the same hand-over budget. 建议
            while (!skipTurn && arena.fx.Beat - handoffStart < .62f)
            {
                float age = arena.fx.Beat - handoffStart;
                totals.rectTransform.localScale = Vector3.one * Mathf.SmoothStep(.82f, 1, age / .13f);
                TickTinHud();
                yield return null;
            }
            tally.gameObject.SetActive(false);
        }

        GaleFoe CurrentFoe()
        {
            if (g == null || g.foes.Count == 0) return null;
            targetIdx = Mathf.Clamp(targetIdx, 0, g.foes.Count - 1);
            if (g.foes[targetIdx].fled)
            {
                int alive = g.foes.FindIndex(f => !f.fled);
                if (alive >= 0) targetIdx = alive;
            }
            return g.foes[targetIdx];
        }

        void FocusFirstActive()
        {
            if (g == null || g.foes.Count == 0) return;
            int idx = g.foes.FindIndex(f => !f.Done);
            targetIdx = idx >= 0 ? idx : Mathf.Max(0, g.foes.FindIndex(f => !f.fled));
        }

        void CycleTarget()
        {
            if (g == null || g.foes.Count <= 1) return;
            for (int step = 1; step <= g.foes.Count; step++)
            {
                int i = (targetIdx + step) % g.foes.Count;
                if (!g.foes[i].fled) { targetIdx = i; break; }
            }
            snackPanel.gameObject.SetActive(false);
            // 12-13 (QX, battle 2.0): Auto mode follows the selected wild pet.
            Refresh();
            Reaim();
        }

        void ToggleSpeed()
        {
            // 12-13 (QX-U, battle HUD): 改速时不重新读取已经结算的对手信息。
            float previous = Speed;
            fast = !fast;
            GameAudio.RetimeLayers(Speed / previous);
            SpeedFace();
        }

        void Refresh()
        {
            if (g == null) return;
            var foe = CurrentFoe(); var m = foe.mon; var pet = g.Pet;
            // 12-13 (QX-U, battle HUD): 性格独立成签。只在选目标阶段提供切换，编号只统计留场的对手。 建议
            foeName.text = $"{m.name}  {SmallRun($"Lv.{m.level}")}";
            foeBadge.sprite = Kit(ElementBadge(m.element)); foeBadge.enabled = foeBadge.sprite;
            int alive = g.foes.Count(f => !f.fled);
            foeSwitchBtn.gameObject.SetActive(alive > 1 && (phase is "aim" or "rail" or "circle"));
            if (foeSwitchBtn.gameObject.activeSelf)
                foeSwitchText.text = $"{g.foes.Take(targetIdx + 1).Count(f => !f.fled)}/{alive} ›";
            int calm = phase == "moving" ? foeViews[targetIdx].revealedCalm : foe.calm;
            SetBar(calmBar, calm / (float)Gale.CalmMax, ""); calmText.text = $"安心 {calm}";
            // 12-13 (QX, battle 2.0): One revealed shell row for both encounters.
            RefreshTinHud(foe, calm);
            // 12-12 (QT, precision round): Switch the actual matte fill without multiplying two pigments.
            calmBar.Tint(calm == Gale.CalmMax ? Yellow : Red);
            // 12-13 (QW, owner feedback): 战斗标签和飘字套用字阶，保留原效果调用和时机。 建议
            meName.text = $"{pet.name}  {SmallRun($"Lv.{pet.level}")}";
            // 12-12 (QQ, Antigravity round 8 #8): 换目标或换伙伴时，按当前字号重新留白。
            LayoutCards();
            meBadge.sprite = Kit(ElementBadge(pet.element)); meBadge.enabled = meBadge.sprite;
            float f = pet.hp / (float)Mathf.Max(1, pet.maxHp);
            // 12-12 (QT, precision round): Match life and bond to the field palette, using unchanged thresholds. 建议
            SetBar(vigorBar, f, ""); vigorText.text = $"{pet.hp}/{pet.maxHp}"; vigorBar.Tint(f > .5f ? Grass : f > .2f ? Orange : Red);
            for (int i = 0; i < bondPips.Length; i++) bondPips[i].color = i < g.bond ? Orange : Rule;
            // 12-13 (QX-U, battle HUD): 对方动作结束才切换下一轮的风向。
            if (phase != "wild") WindFace();
            SpeedFace();
            fleeBtn.interactable = !Busy;

            bool aimPhase = phase == "aim";
            if (aimPhase || phase == "rail") arena.SetShooter(meView);
            // 12-13 (QX-U, battle HUD): 合计可喂库存。禁用时保留数量和原因，长按显示具体偏好。 建议
            int foodCount = g.b.inventory.Where(st => st.count > 0 && PetCare.IsPetFood(st.id)).Sum(st => st.count);
            snackBtn.gameObject.SetActive(aimPhase && !g.Boss);
            snackBtn.interactable = !foe.Calm && !foe.snacked && foodCount > 0;
            if (snackBtn.gameObject.activeSelf)
            {
                // The dex reveals favourite food for a caught species. A favourite tasted in this encounter is known too.
                var save = session.S;
                bool known = (save.dex != null && save.dex.TryGetValue(m.species, out var entry) && (entry.caught || entry.shiny)) ||
                    save.pets.Any(p => p.species == m.species) || (g.b.bait.TryGetValue(m.uid, out var bait) && bait >= 1.49);
                string foodId = known ? GameData.Species(m.species).food : null;
                string food = string.IsNullOrEmpty(foodId) ? null : GameData.Item(foodId)?.name;
                // 12-13 (QX-U, battle HUD): 副行按需查看；背包总数太长时用角标缩写。 建议
                snackText.text = Stock(foodCount);
                snackInfo = foe.Calm ? "已经安心了" : foe.snacked ? "已经喂过零食" :
                    foodCount == 0 ? "背包里没有零食" : food == null ? "选一种零食喂给它" : "最爱·" + food;
                snackBtn.transform.Find("disc/icon").GetComponent<Image>().color =
                    snackBtn.interactable ? Color.white : new Color(1, 1, 1, .55f);
            }

            int vines = Inventory.CountOf(g.b.inventory, "item_net_vine");
            bool drawingRail = phase == "rail";
            railShade.gameObject.SetActive(drawingRail);
            railBtn.gameObject.SetActive(drawingRail || (aimPhase && g.bond == Gale.BondMax));
            if (railBtn.gameObject.activeSelf)
            {
                railText.text = drawingRail ? "取消" : "风轨";
                // 12-13 (QX-U, battle HUD): 额外操作紧挨道具组，避免占用第二行。 建议
                railBtn.LowR(drawingRail || g.Boss ? 6 * U : 42 * U, 4 * U, 14 * U, 13 * U);
            }
            netBtn.gameObject.SetActive(aimPhase && !g.Boss && vines > 0);
            if (netBtn.gameObject.activeSelf)
            {
                // 12-13 (QX-U, battle HUD): 按住看还差多少安心，达到门槛才把数量变成嫩芽色。 建议
                bool ready = Gale.VineNetPercent(g, foe) > 0;
                netText.text = Stock(vines);
                netText.color = ready ? LeafTint : Ivory;
                netText.transform.parent.GetComponent<Image>().color = ready ? GrassDark : WoodMid;
                netInfo = ready ? "能收服" : $"安心 {Mathf.Min(foe.calm, Gale.CalmFriendly)}/{Gale.CalmFriendly}";
            }
            quickBtn.gameObject.SetActive(aimPhase && Gale.CanQuickCalm(g));
            // 12-13 (QX-U, battle HUD): 出手或进入画圈后，不残留菜单和长按说明。
            if (!aimPhase) { snackPanel.gameObject.SetActive(false); tipBox.gameObject.SetActive(false); }
            LaunchState(); Guide();
        }

        // 12-13 (QX-U, battle HUD): 最小字号下保留三位计数的宽度。 建议
        static string Stock(int count) => count > 99 ? "99+" : count.ToString();

        void SpeedFace()
        {
            // 12-13 (QX-U, battle HUD): 不变更点击区，用底色和勾同时标出倍速状态。
            speedBtn.targetGraphic.color = fast ? Picked : Color.white;
            speedText.text = fast ? "2× ✓" : "2×";
        }

        void WindFace()
        {
            // 12-13 (QX-U, battle HUD): 保留原风力分界，省去重复的“风”字。
            float s = g.field.wind.Len;
            windText.text = s < 2.5f ? "微风" : s < 3.0f ? "和风" : "大风";
            PointWindArrow();
        }

        // 12-13 (QX-U, battle HUD): 标题与羁绊永远分列；长名字和大字模式可以保留展开宽度。 建议
        void LayoutCards()
        {
            foeCard.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, (foeSwitchBtn.gameObject.activeSelf ? 67 : 52) * U);
            bool expanded = modes.gameObject.activeSelf;
            float width = expanded || meName.preferredWidth > 24 * U ? 62 * U : 56 * U;
            meCard.sizeDelta = new Vector2(width, (expanded ? 28 : 13) * U);
            meName.TopL(13 * U, U, width - 34 * U, 5 * U);
            vigorBar.root.TopL(20 * U, 8 * U, width - 36 * U, 2 * U);
            FitHint();
        }

        internal void Refit()
        {
            // 12-13 (QX-U, battle HUD): 沿用公共安全区，重排锚点和场上提示。
            FitSafe(hud);
            FitHint();
            if (arena) TickTinHud();
        }

        // 12-13 (QX-U, battle HUD): 单一顶部位置避开扩展的对手卡与右上角圆键。小结靠低位，窄屏下从伙伴卡右侧开始。 建议
        void FitHint()
        {
            float w = hud.rect.width;
            float left = (phase is "intro" or "done") ? 6 * U : foeCard.rect.width + 8 * U;
            float right = w - ((phase is "intro" or "done") ? 6 : 52) * U;
            void Centre(RectTransform box, float width, float height)
            {
                width = Mathf.Min(width, right - left);
                float centre = Mathf.Clamp(w / 2, left + width / 2, right - width / 2);
                box.Dock(0, 1, .5f, 1, centre, -3 * U, width, height);
            }
            Centre(goals, 64 * U, 8.5f * U);
            // Compact safe areas keep the three labels and reclaim the decorative icon column.
            bool icons = goals.rect.width >= 54 * U;
            for (int i = 0; i < steps.Length; i++)
            {
                goalIcons[i].enabled = icons;
                stepNames[i].Pad(icons ? 5.9f * U : .5f * U, 0, icons ? U : .5f * U, 0);
            }
            Centre(coach, (Practice ? 64 : 48) * U, 13 * U);
            if (hintBox.gameObject.activeSelf)
                Centre(hintBox, Mathf.Max(26 * U, GridCeil(hint.GetPreferredValues(hint.text).x + 6 * U)), 7 * U);
            if (tally.gameObject.activeSelf)
            {
                // 12-13 (QX-A r3): Both rows respect safe width and the two corner controls. 建议
                float textWidth = Mathf.Max(totals.GetPreferredValues(totals.text).x, nextShot.GetPreferredValues(nextShot.text).x);
                float cardLeft = meCard.rect.width + 9 * U, cardRight = w - 22 * U;
                float width = Mathf.Min(Mathf.Clamp(GridCeil(textWidth + 7 * U), 32 * U, 80 * U), cardRight - cardLeft);
                float x = Mathf.Clamp(w / 2, cardLeft + width / 2, cardRight - width / 2);
                tally.Dock(0, 0, .5f, 0, x, 3 * U, width, 13 * U);
            }
        }

        // 12-13 (QX-U, battle HUD): 同一次拉动的多帧采样只算一次。取消后恢复手势，第二次后只留实际力度。 建议
        void LaunchState()
        {
            bool show = phase == "aim" && (aimOk || aimCount < 2) && !snackPanel.gameObject.activeSelf;
            if (launch.gameObject.activeSelf != show) launch.gameObject.SetActive(show);
            if (!show) return;
            if (showingPower != aimOk || string.IsNullOrEmpty(launchText.text))
            {
                showingPower = aimOk;
                launch.sizeDelta = aimOk ? new Vector2(40 * U, 10 * U) : new Vector2(14 * U, 7 * U);
                powerMeter.root.gameObject.SetActive(aimOk);
                float arrowSize = (aimOk ? 4.5f : 3) * U;
                pullArrow.Middle((aimOk ? -14.5f : -4) * U, 0, arrowSize, arrowSize);
                launchText.Middle((aimOk ? 2.5f : 2) * U, aimOk ? 1.5f * U : 0, (aimOk ? 29 : 9) * U, 4.5f * U);
                if (!aimOk)
                {
                    pullArrow.rectTransform.localRotation = Quaternion.Euler(0, 0, 140);
                    launchPanel.color = PullBase;
                    launchText.text = "后拉";
                }
            }
        }
        void PointWindArrow()
        {
            if (!cam || arena == null) return;
            var d = g.field.wind.Norm;
            Vector2 a = cam.WorldToScreenPoint(arena.W(new GV(0, 0))), b = cam.WorldToScreenPoint(arena.W(d * 2));
            var v = b - a; windArrow.rectTransform.parent.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg);
        }

        // 12-13 (QX-U, battle HUD): 教学、事件和目标互斥。阶段结束后不再复活提示或目标。
        void UpdateHeader()
        {
            bool prompt = !coach.gameObject.activeSelf && !string.IsNullOrEmpty(hint.text);
            hintBox.gameObject.SetActive(prompt);
            goals.gameObject.SetActive(!prompt && !Practice && !coach.gameObject.activeSelf && phase != "intro" && phase != "done");
        }

        // 12-13 (QX-U, battle HUD): 走战斗时钟，抓帧和倍速不会造成常驻提示。 建议
        void Say(string text, float seconds = 2.5f)
        {
            hint.text = text;
            hintUntil = arena.fx.Beat + seconds;
            UpdateHeader();
            if (hintBox.gameObject.activeSelf) FitHint();
        }

        void Teach(string text)
        {
            if (learned.Add(text)) Say(text);
        }

        // ---------- start and end ----------
        public void Show(GameSession s, BattleState b, BattleOutcomeView result)
        {
            // 12-13 (QW, owner feedback): Reset only local feedback when reusing the battle view. 建议
            session = s; outcome = result; StopAllCoroutines();
            GameAudio.PrepareLayers(Layers);
            links = pullStep = 0;
            nextTick = 0;
            int seed = Gale.Seed(b.foe.mons[0].uid, s.S.day);
            g = Gale.IsBossBattle(b) ? Gale.CreateBoss(b, seed) : Gale.Create(b, seed);
            ClearOrbViews();
            // 12-13 (QX-U, battle HUD): 每场清除临时提示和旧动画，拖动教学按本次会话的有效拉动次数计算。 建议
            bubbleBirth.Clear();
            fast = dragging = aimOk = false; targetIdx = dryShots = 0; coached = false; if (arena) arena.Help(g, false);
            if (sessionKey != s.S.createdAt + "/" + s.S.seed)
            {
                sessionKey = s.S.createdAt + "/" + s.S.seed;
                aimCount = 0;
                learned.Clear();
            }
            stroke.Clear(); ClearStroke();
            // 12-12 (QT, precision round): Use the same inset canvas as the settlement without adding a hierarchy level.
            FitSafe(hud);
            gameObject.SetActive(true); foreach (Transform part in hud) part.gameObject.SetActive(true);
            letGoBtn.gameObject.SetActive(false); snackPanel.gameObject.SetActive(false); fleeBtn.gameObject.SetActive(true);
            leave.gameObject.SetActive(false); finger.gameObject.SetActive(false); trace.gameObject.SetActive(false);
            // the stage floats over the cloud sea, out beyond the island and behind the camera's back, so the island stays out of view
            // 12-13 (QX, battle 2.0): Reset all shot-only visuals on reuse.
            lidChoice = null; prediction = null;
            HideShotWidgets();
            var bd = FindAnyObjectByType<Backdrop>();
            var origin = bd ? bd.centre + new Vector3(0, 1.5f, bd.islandRadius + 80) : (s.player ? s.player.position : Vector3.zero) + new Vector3(0, 1.5f, 140);
            arena = GaleArena.Build(origin, g);
            // 12-12 (QR, review round 9): Park the two field lights under the arena so teardown also returns their renderers. 建议
            for (int i = 0; i < orbViews.Length; i++)
            {
                var orb = PropFx.Piece(arena.transform, "orb", Vector3.zero, Vector3.one * .3f,
                    new Color(1, .93f, .62f), PrimitiveType.Sphere);
                orb.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                orb.SetActive(false); orbViews[i] = orb.transform;
            }
            Backdrop.KeepClear = new Vector4(origin.x, origin.y, origin.z, 34);
            teamViews.Clear();
            for (int i = 0; i < g.team.Count; i++)
            {
                var pet = g.team[i];
                // 12-12 (QR, review round 9): Read the actual combatant's element once, including the partners that can relay. 建议
                // 12-13 (QW, owner feedback): Keep the combat species for motion; evolved party members show their evolved model.
                var mon = b.me.mons[i];
                var view = pet.r <= 0 ? null : arena.Spawn(mon.species, pet.p, pet == g.me ? new GV(0, 1) : g.Foe.body.p - pet.p,
                    skinKey: PetStage.KeyFor(mon.species, mon.src?.evolved == true, mon.form));
                // 12-13 (QX, battle 2.0): Only our healthy pets have tins. Evolution changes trim only.
                if (view != null)
                {
                    view.element = mon.element;
                    arena.Equip(view, mon.src?.evolved == true);
                }
                teamViews.Add(view);
            }
            foeViews.Clear();
            foreach (var foe in g.foes)
            {
                var v = arena.Spawn(foe.mon.species, foe.body.p, g.me.p - foe.body.p, g.Boss,
                    g.Boss ? null : PetStage.KeyFor(foe.mon.species, foe.mon.src?.evolved == true, foe.mon.form));
                // 12-12 (QQ, Antigravity round 8 #8): 标出野生侧，模型朝镜头右边错开。
                // 12-12 (QR, review round 9): Wild actions use the same element vocabulary as the player. 建议
                v.foe = true; v.element = foe.mon.element;
                // 12-13 (QX, battle 2.0): Shell presentation lags pure rules until contact.
                v.revealedShell = foe.shell;
                v.revealedCalm = foe.calm; foeViews.Add(v); arena.CalmRing(v, foe.calm);
            }
            // 12-12 (QR, review round 9): Allocate even the less common relay and circle markers once before a battle can be aimed. 建议
            TakeCamera();
            arena.PrepareMarks(teamViews, foeViews);
            // 12-12 (QS, review round 10): Tint the prewarmed backing only. Keep hollow predictions and element advantage colours intact. 建议
            arena.fx.Bind(arena, cam, foeViews[0]);
            // 12-13 (QX-U, battle HUD): 直接取得本场已建立的印章矩形，连倾斜和弹入幅度一起避开。
            stamp = strokeLayer.Find("gale break/title stamp") as RectTransform;
            foreach (var pet in foeViews)
            {
                var backing = pet.aimMark.transform.Find("ink backing");
                PropFx.Tint(backing.GetComponent<Renderer>(), new Color(.30f, .21f, .46f, .40f));
            }
            // 12-13 (QX, battle 2.0): Show shells only after the effects host has its camera.
            if (!g.Boss) for (int i = 0; i < foeViews.Count; i++)
                arena.fx.ShellShow(foeViews[i], g.foes[i].shell, g.foes[i].shellMax);
            phase = g.Boss ? "intro" : "aim";
            // 12-12 (QQ, Antigravity round 8 #8): 首次显示也按实际特性文字与切换钮排版。
            Refresh();
            if (g.Boss) StartCoroutine(BossIntro());
            // 12-13 (QX-U, battle HUD): 普通开场让出顶部给目标，偷袭和群体遭遇只报新信息。先落位再投影。
            else if (b.ambush) Say($"悄悄靠近，开局安心 +{Gale.AmbushCalm}");
            else if (g.foes.Count > 1) Say("点左上角切换对手");
            StartCoach();
            arena.PlacePets(cam);
            TickTinHud();
            UiMotion.PopIn(foeCard); UiMotion.PopIn(meCard);
            GameAudio.Play("send");
        }

        IEnumerator BossIntro()
        {
            var pet = foeViews[0]; var ground = pet.holder.position;
            // 12-13 (QV, review round 11): Centre the entrance on the whole guardian, including the wings on narrower tablets.
            var high = ground + Vector3.up * pet.height * .5f;
            var banner = hint.transform.parent;
            var battleEye = cam.transform.position; var battleRot = cam.transform.rotation;
            // 12-13 (QV, review round 11): Reserve roughly a tenth of the limiting dimension at each edge through the initial hover. 建议
            var focus = high + Vector3.up * (.5f * pet.height);
            float size = Mathf.Max(pet.height, GaleArena.GuardianSpan / cam.aspect);
            var eye = focus + (pet.holder.forward + Vector3.up * .28f).normalized * (size * cam.projectionMatrix.m11 / 1.56f);
            var rot = Quaternion.LookRotation(focus - eye);
            pet.holder.position = high; cam.transform.SetPositionAndRotation(eye, rot);
            arena.EntranceFog(high, cam.transform.forward, 0);
            foreach (Transform part in hud) part.gameObject.SetActive(part == banner);
            var plate = banner.GetComponent<Image>();
            var oldPaper = plate.sprite; var oldColor = plate.color;
            // 12-12 (QT, precision round): Keep high contrast on the temporary introductory banner.
            plate.sprite = FlatSmall; plate.color = WoodMid;
            // 12-13 (QX-U, battle HUD): 入场收字也走游戏时间，慢速抓图不会吞掉演出。 建议
            banner.localScale = Vector3.one; Say(Lighthouse.Text.boss_intro[0]);
            yield return Wait(2.5f);
            for (float t = 0; t < .25f && phase == "intro"; t += Time.deltaTime)
            {
                banner.localScale = new Vector3(1, 1 - Mathf.SmoothStep(0, 1, t / .25f), 1);
                yield return null;
            }
            if (phase != "intro") yield break;
            Say(""); banner.localScale = Vector3.one; plate.sprite = oldPaper; plate.color = oldColor;
            // 12-13 (QX-U, battle HUD): 登场移动同步到抓帧时钟，不改变镜头目标。 建议
            for (float t = 0; t < 1 && phase == "intro"; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t);
                pet.holder.position = Vector3.Lerp(high, ground, k);
                cam.transform.SetPositionAndRotation(Vector3.Lerp(eye, battleEye, k), Quaternion.Slerp(rot, battleRot, k));
                arena.EntranceFog(high, rot * Vector3.forward, k);
                // 12-12 (QR, review round 9): Update face-on mist when the entrance camera moves after Update. 建议
                arena.PlacePets(cam);
                yield return null;
            }
            if (phase != "intro") yield break;
            pet.holder.position = ground; cam.transform.SetPositionAndRotation(battleEye, battleRot);
            // 12-12 (QS, review round 10): Bind the shooter first so the painted ring is on the offset paws in the very first aim frame. 建议
            arena.EntranceFog(high, cam.transform.forward, 1);
            foreach (Transform part in hud) part.gameObject.SetActive(true);
            leave.gameObject.SetActive(false); finger.gameObject.SetActive(false); trace.gameObject.SetActive(false);      // 12-24: these three belong to the practice ride
            // 12-13 (QX, battle 2.0): Only restore widgets applicable at the start of a boss turn.
            HideShotWidgets();
            letGoBtn.gameObject.SetActive(false); snackPanel.gameObject.SetActive(false); Say(""); phase = "aim"; Refresh();
            // 12-13 (QX-A r3): Persist only a successfully previewed route. FinishBattle owns the normal save lock.
            if (!session.S.flags.galeRouteSeen && arena.ShowRoute(g))
            {
                session.S.flags.galeRouteSeen = true;
                lesson.text = "先擦过灯光，再撞雾罩";
                coach.gameObject.SetActive(true);
                UpdateHeader();
            }
            // 12-13 (QX-U, battle HUD): 首个可瞄准帧就定位提示。
            arena.PlacePets(cam);
            TickTinHud();
        }

        void TakeCamera()
        {
            cam = Camera.main; if (!cam) return;
            orbit = cam.GetComponent<OrbitCamera>(); orbitWas = orbit && orbit.enabled; if (orbit) orbit.enabled = false;
            camPos = cam.transform.position; camRot = cam.transform.rotation;
            camFov = cam.fieldOfView; camWasOrtho = cam.orthographic;
            cam.orthographic = false; cam.fieldOfView = 38f;
            // Look across the launch lane on wide screens. Fit the complete rim and headroom once before accepting input.
            float wide = Mathf.InverseLerp(1.1f, 1.8f, cam.aspect);
            float pitch = Mathf.Lerp(47, 32, wide) - 5 * Mathf.InverseLerp(1.8f, 2.35f, cam.aspect);
            // 12-13 (QV, review round 11): Lower the tower in projection instead of pushing the guardian below the card on wide phones. 建议
            if (g.Boss) pitch = Mathf.Max(36, pitch);
            float yawBoss = g.Boss ? Mathf.Lerp(-10, -22, Mathf.InverseLerp(3.2f, 3.8f, foeViews[0].height)) : 0;
            var rot = arena.transform.rotation * Quaternion.Euler(pitch, yawBoss, 0);
            var forward = rot * Vector3.forward;
            float near = g.Boss ? .55f : Mathf.Lerp(.6f, 1.45f, wide);
            var look = arena.transform.position + Vector3.up * .32f - new Vector3(forward.x, 0, forward.z) * near;
            bool Fits(Vector3 point)
            {
                var p = cam.WorldToViewportPoint(point);
                return p.z > 0 && p.x > .022f && p.x < .978f && p.y > .055f && p.y < .90f;   // 12-23 (Claude): closer, the pets are what one looks at
            }
            // 12-13 (QX-U, battle HUD): 灯塔避开实际卡片下沿，按同一安全区换算边距，不沿用旧卡高。 建议
            var tower = g.Boss ? arena.W(Gale.BeamApex, LighthouseView.ModelHeight) : default;
            var safe = UiKit.SafeArea;
            float cardRight = safe.xMin + (foeCard.rect.width + 8 * U) * safe.width / hud.rect.width;
            float cardBottom = safe.yMax - (foeCard.rect.height + 4 * U) * safe.height / hud.rect.height;
            for (float d = 7; d < 40; d += .15f)
            {
                cam.transform.SetPositionAndRotation(look - forward * d, rot);
                // 12-13 (QV, review round 11): Fit the ear line to the top margin and keep the lantern clear of the status card. 建议
                if (g.Boss)
                {
                    var boss = foeViews[0];
                    var ears = cam.WorldToViewportPoint(boss.holder.position + Vector3.up * boss.height);
                    var cap = cam.WorldToScreenPoint(tower);
                    float shift = (ears.y - .895f) * ears.z;
                    if (cap.x < cardRight) shift = Mathf.Max(shift, (cap.y - cardBottom) * cap.z / cam.pixelHeight);
                    // 12-13 (QV, review round 11): Keep the lantern roof inside the left edge on tablets, including the shorter fallback guardian. 建议
                    float left = Mathf.Min(0, cap.x / cam.pixelWidth - .10f) * cap.z;
                    cam.transform.position += cam.transform.up * (shift * 2 / cam.projectionMatrix.m11)
                        + cam.transform.right * (left * 2 / cam.projectionMatrix.m00);
                }
                bool fits = true;
                for (int i = 0; i < 48 && fits; i++)
                {
                    float a = i / 48f * Mathf.PI * 2;
                    fits = Fits(arena.W(new GV(Mathf.Cos(a), Mathf.Sin(a)) * (g.field.radius + .25f)));
                }
                // 12-13 (QV, review round 11): Check both wings and the feet in the same pass as the rim. Normal opponents retain the old clearance. 建议
                foreach (var pet in foeViews)
                {
                    if (!pet.boss) fits &= Fits(pet.holder.position + Vector3.up * (pet.height + .62f));
                    else
                    {
                        var mid = pet.holder.position + Vector3.up * (.5f * pet.height);
                        var wing = cam.transform.right * (.5f * GaleArena.GuardianSpan);
                        fits &= Fits(mid - wing) && Fits(mid + wing) && Fits(pet.holder.position);
                    }
                }
                foreach (var pet in teamViews) if (pet != null) fits &= Fits(pet.holder.position + Vector3.up * (pet.height + .62f));
                // 12-13 (QU, review round 10): Test the lens and rim together after any vertical shift.
                if (g.Boss) fits &= Fits(tower);
                if (fits) break;
            }
            // 12-13 (QU, review round 10): Maximise the closest opposing head pair before the first aim. Never turn the camera during play. 建议
            // 12-13 (QV, review round 11): Keep a complete front row broadside. All smaller parties retain the opposing-head search. 建议
            if (g.Boss || teamViews.Count(p => p != null) == 3) return;
            var pivot = arena.transform.position;
            var offset = cam.transform.position - pivot;
            var best = Quaternion.identity;
            float widest = -1;
            for (int i = 0; i < 3; i++)
            {
                var yaw = Quaternion.AngleAxis(i == 0 ? 0 : i == 1 ? -25 : 25, Vector3.up);
                cam.transform.SetPositionAndRotation(pivot + yaw * offset, yaw * rot);
                float gap = float.MaxValue;
                foreach (var pet in teamViews)
                {
                    if (pet == null) continue;
                    Vector2 head = cam.WorldToScreenPoint(arena.fx.HeadPoint(pet));
                    foreach (var foe in foeViews)
                    {
                        Vector2 other = cam.WorldToScreenPoint(arena.fx.HeadPoint(foe));
                        gap = Mathf.Min(gap, (head - other).sqrMagnitude);
                    }
                }
                if (gap > widest) { widest = gap; best = yaw; }
            }
            cam.transform.SetPositionAndRotation(pivot + best * offset, best * rot);
        }

        void Teardown()
        {
            if (g == null) return;
            StopAllCoroutines(); ClearOrbViews();
            // 12-13 (QW, owner feedback): A cancelled contact must not leave its tail ringing on the island.
            GameAudio.StopLayers();
            if (arena) Destroy(arena.gameObject);
            arena = null; teamViews.Clear(); foeViews.Clear(); WindField.Clear(); Backdrop.KeepClear = null;
            if (cam)
            {
                cam.fieldOfView = camFov; cam.orthographic = camWasOrtho;
                cam.transform.SetPositionAndRotation(camPos, camRot);
            }
            if (orbit) { orbit.enabled = orbitWas; orbit.Snap(); }
            // 12-12 (QR, review round 9): A reused HUD never inherits an unfinished flight or a reference to the old jelly. 建议
            foreach (var f in flights) f.icon.gameObject.SetActive(false);
            foreach (var pop in pops) { pop.label.gameObject.SetActive(false); pop.pet = null; }
            ClearStroke(); g = null; phase = null;
            if (gameObject.activeInHierarchy) gameObject.SetActive(false);
        }

        // audit #02: unloading with the result open must also clear the arena's camera and backdrop overrides.
        void OnDisable() => Teardown();

        void End(float wait = .7f)
        {
            if (phase == "done") return;
            phase = "done"; dragging = false; arena.HideAim();
            // 12-13 (QX, battle 2.0): No detached intent bubbles, preview or input after leaving.
            // 12-13 (QX-U, battle HUD): 清空教学后立即刷新最后一句，不留可交互的旧卡片。
            HideTinHud();
            UpdateHeader();
            leave.gameObject.SetActive(false);
            railShade.gameObject.SetActive(false); railBtn.gameObject.SetActive(false);
            foreach (var fv in foeViews) arena.CircleHint(fv, false);
            ClearStroke();
            letGoBtn.gameObject.SetActive(false); fleeBtn.gameObject.SetActive(false);
            snackBtn.gameObject.SetActive(false); netBtn.gameObject.SetActive(false); quickBtn.gameObject.SetActive(false);
            snackPanel.gameObject.SetActive(false);
            StartCoroutine(Outro(wait));
        }

        IEnumerator Outro(float wait)
        {
            var over = g.b.over;
            // 12-13 (QW, owner feedback): Win and catch share a short local slow motion before the existing result. 建议
            if (over is "win" or "caught")
            {
                arena.fx.Finish(meView);
                GaleArena.Act(meView, "happy"); GaleArena.Bump(meView, Vector3.zero, -.14f, .4f); GaleArena.Twirl(meView);
            }
            if (g.Boss && over == "win")
            {
                // 12-05 review: the writer's calm-down beat. The third boss_calm line is the guardian's own thanks; the town
                // ceremony gives it to the guardian's bubble. 建议：每句 2.2 秒。
                GaleArena.Act(foeViews[0], "calm");
                Say(Lighthouse.Text.boss_calm[0]);
                // 12-13 (QW, owner feedback): Let victory follow the replay speed and the captured game frames. 建议
                yield return Wait(1.5f);
                GaleArena.Act(foeViews[0], "sit_tame");
                yield return Wait(.7f);
                Say(Lighthouse.Text.boss_calm[1]);
                yield return Wait(2.2f);
                Say("");
            }
            else yield return Wait(wait);
            // hide the HUD's parts, not this object: disabling it tears the arena down (OnDisable), and the summary card
            // should sit over the arena until 继续
            foreach (Transform part in hud) part.gameObject.SetActive(false);
            outcome.ShowOutcome(session, g.b, Teardown);   // its 继续 closes the battle for GameUI
        }


        void Flee()
        {
            if (Busy || g == null) return;
            Gale.Flee(g); Say("悄悄溜走了"); GameAudio.Play("flee"); End(.3f);
        }

        void LetGo()
        {
            if (phase != "circle") return;
            if (!Gale.LetGo(g)) return;
            Say($"{(g.foes.Count(f => !f.fled) > 1 ? "野生伙伴们" : g.Foe.mon.name)}开开心心地回家了"); GameAudio.Play("happy");
            for (int i = 0; i < g.foes.Count && i < foeViews.Count; i++)
                if (!g.foes[i].fled)
                {
                    arena.HideCalmRing(foeViews[i]);
                    var from = g.foes[i].body.p;
                    StartCoroutine(HopOff(foeViews[i], from, (from - g.team[Gale.NearestPet(g, from)].p).Norm));
                }
            End(1.1f);
        }

        void ToggleSnacks()
        {
            if (phase != "aim" || g == null) return;
            var foe = CurrentFoe();
            if (foe.Calm) return;
            if (foe.snacked) { Say($"已经喂过{foe.mon.name}零食了"); return; }
            bool show = !snackPanel.gameObject.activeSelf;
            // 12-13 (QX-U, battle HUD): 固定菜单通道，不因风轨解锁而跳动。
            tipBox.gameObject.SetActive(false);
            snackPanel.gameObject.SetActive(show);
            LaunchState();
            if (!show) return;
            // 12-12 (QR, review round 9): Rebind the same four choices instead of destroying and recreating the menu. 建议
            var choices = g.b.inventory.Where(st => st.count > 0 && PetCare.IsPetFood(st.id))
                .OrderByDescending(st => PetMath.BaitMultiplier(foe.mon.species, st.id)).Take(foods.Length).ToList();
            if (choices.Count == 0) { snackPanel.gameObject.SetActive(false); Say("背包里没有可喂的零食"); return; }
            snackPanel.LowR(6 * U, 21 * U, (3 + 20 * choices.Count) * U, 17 * U);      // 12-24: no empty paper beside the last snack
            for (int i = 0; i < foods.Length; i++)
            {
                foods[i].gameObject.SetActive(i < choices.Count);
                if (i >= choices.Count) continue;
                var st = choices[i]; var def = GameData.Item(st.id);
                foodIds[i] = st.id;
                bool fav = PetMath.BaitMultiplier(foe.mon.species, st.id) >= 1.49;
                string caption = $"{(fav ? "★" : "")}{def?.name ?? st.id}×{st.count}";
                foods[i].name = "button " + caption;
                foods[i].SetLabel($"{def?.name ?? st.id} ×{st.count}");
                foodArt[i].sprite = Icon(st.id); foodArt[i].enabled = foodArt[i].sprite; foodLove[i].gameObject.SetActive(fav);
                // 12-12 (QT, precision round): The existing favourite star stays visible on a paper choice.
                foods[i].GetComponentInChildren<TextMeshProUGUI>().color = fav ? GrassDark : Ink;
            }
        }

        void UseSnack(string itemId)
        {
            snackPanel.gameObject.SetActive(false);
            if (phase != "aim" || g == null) return;
            var foe = CurrentFoe();
            int idx = targetIdx;
            var res = Gale.FeedSnack(g, foe, itemId);
            if (!res.ok)
            {
                Say(res.reason == "already" ? $"已经喂过{foe.mon.name}零食了" : "背包里没有这种零食");
                return;
            }
            var fv = foeViews[Mathf.Clamp(idx, 0, foeViews.Count - 1)];
            // 12-12 (QR, review round 9): The snack is already consumed. Only its arc and the pop wait for the bite, never the next input. 建议
            arena.fx.Snack(meView, fv, res.fav);
            GameAudio.Play("eat");
            SendHeart(fv.Head + Vector3.up * .2f, foe.calm);
            ShowPetText(fv, .45f, res.fav ? $"最爱！安心 +{res.calm}" : $"安心 +{res.calm}",
                res.fav ? Yellow : new Color(1, .71f, .76f), 3.6f, foe.Calm, GaleFx.SnackTime);
            if (foe.Calm) { fv.snackFriend = meView; GameAudio.Play("sparkle"); }
            // 12-13 (QX, battle 2.0): Explain truncated gains without losing the favourite bonus.
            DismissCoach();
            Say((res.halved ? "雾挡住了一半 · " : "") + (res.fav ? "最爱零食，捕获后初始好感 20" : $"{foe.mon.name}更安心了"));
            aimOk = false; arena.HideAim();
            Refresh();
            if (Gale.AllCalm(g)) BeginCircle();
        }

        void UseVineNet()
        {
            if (phase != "aim" || g == null) return;
            snackPanel.gameObject.SetActive(false);
            var foe = CurrentFoe();
            // 12-13 (QX-U, battle HUD): 门槛不足时只解释原因，保留库存。
            if (foe.calm < Gale.CalmFriendly) { DismissCoach(); Say($"安心达到 {Gale.CalmFriendly} 才能扔藤网"); return; }
            if (!Gale.ThrowVineNet(g, foe)) { Say("背包里没有藤编网了"); Refresh(); return; }
            var fv = foeViews[Mathf.Clamp(targetIdx, 0, foeViews.Count - 1)];
            StartCoroutine(NetClose(fv, foe));
        }

        void DoQuickCalm()
        {
            if (phase != "aim" || g == null) return;
            snackPanel.gameObject.SetActive(false);
            if (!Gale.QuickCalm(g)) return;
            for (int i = 0; i < g.foes.Count && i < foeViews.Count; i++)
                if (!g.foes[i].fled)
                {
                    var pet = foeViews[i];
                    if (pet.revealedCalm >= Gale.CalmMax) continue;
                    arena.fx.Finish(pet);
                    pet.revealedShell = 0;
                    arena.fx.ShellShow(pet, 0, g.foes[i].shellMax);
                    ShowPetText(pet, .25f, FriendTitle, Yellow, 3.9f);
                }
            Refresh();
            BeginCircle();
        }

        // ---------- every frame ----------
        void Update()
        {
            if (g == null || !arena) return;
            // 12-12 (QR, review round 9): Drive pooled text, heart flights and orb animation before the capture coroutine. 建议
            // 12-13 (QW, owner feedback): The arena and HUD lock to the same frame even during slow readback.
            arena.fx.Tick();
            // 12-13 (QX-U, battle HUD): 空地轻点跳过本次交接，切倍速不吞掉回合，抬手也不会误弹下一罐。
            var pointer = UnityEngine.InputSystem.Pointer.current;
            if ((tally.gameObject.activeSelf || phase == "wild") && pointer != null &&
                pointer.press.wasPressedThisFrame && !OverButton(pointer.position.ReadValue())) skipTurn = true;
            if (feedbackLayer.gameObject.activeInHierarchy) Feedback();
            FloatOrbs();
            for (int i = 0; i < g.foes.Count && i < foeViews.Count; i++)
            {
                var foe = g.foes[i]; var fv = foeViews[i];
                // 12-12 (QR, review round 9): Keep the ring parked while the catch or farewell animation shrinks the holder. 建议
                if (foe.fled || !fv.holder.gameObject.activeSelf || fv.holder.localScale.x < .99f)
                {
                    arena.HideCalmRing(fv); arena.CircleHint(fv, false);
                    continue;
                }
                if (phase == "intro") { arena.HideCalmRing(fv); continue; }
                if (phase != "moving") fv.revealedCalm = foe.calm;
                arena.CalmRing(fv, fv.revealedCalm);
                arena.CircleHint(fv, phase == "circle" && foe.Calm);
                if (fv.boss && fv.revealedCalm >= Gale.CalmMax && (tally.gameObject.activeSelf || phase == "circle"))
                {
                    // A tin can finish behind the guardian. Start the greeting during the final
                    // tally and let Stride ease the yaw, including when the player skips ahead.
                    var front = arena.transform.InverseTransformDirection(-cam.transform.forward);
                    GaleArena.Face(fv, new GV(front.x, front.z));
                    fv.facing = Quaternion.RotateTowards(fv.holder.localRotation, fv.facing, 24f);
                }
                else if (phase is "aim" or "circle")
                    GaleArena.Face(fv, g.team[Gale.NearestPet(g, foe.body.p)].p - foe.body.p);
            }
            // 12-12 (QT, precision round): Reuse the normal input path, then reflect its result before coroutine screenshots.
            if (phase == "aim") AimInput();
            else if (phase == "rail") RailInput();
            else if (phase == "circle") CircleInput();
            if (phase == "aim" || launch.gameObject.activeSelf) LaunchState();
            if (phase is "aim" or "circle")
            {
                var lookTarget = CurrentFoe()?.body.p ?? g.Foe.body.p;
                for (int i = 0; i < teamViews.Count; i++)
                {
                    if (g.team[i].r <= 0) continue;
                    GaleArena.Rest(teamViews[i]);
                    // 12-12 (QR, review round 9): Scripted preview and finger drag must lean in the same direction. 建议
                    GaleArena.Face(teamViews[i], i == g.b.me.active && phase == "aim" && aimOk ? aimDir : lookTarget - g.team[i].p);
                }
            }
            // 12-13 (QX-U, battle HUD): 先采手势和飘字，再把本帧全部位置一次排好。
            TickTinHud();
        }

        static bool OverButton(Vector2 p) => OrbitCamera.OverUi != null && OrbitCamera.OverUi(p);

        void AimInput()
        {
            var ptr = UnityEngine.InputSystem.Pointer.current; if (ptr == null) return;
            var pos = ptr.position.ReadValue();
            if (!dragging && ptr.press.wasPressedThisFrame && !OverButton(pos)) { dragging = true; anchor = pos; aimOk = false; snackPanel.gameObject.SetActive(false); }
            if (!dragging) return;
            var pull = anchor - pos;   // pull back from where you pressed; pull back near origin to cancel
            float cancelDist = Screen.height * .055f;
            if (pull.magnitude >= cancelDist) Aim(ScreenToField(pull), Mathf.Clamp01(pull.magnitude / (Screen.height * .26f)));
            // 12-13 (QW, owner feedback): Pulling back to cancel releases every detent. 建议
            // 12-13 (QX, battle 2.0): Cancelled pulls restore the current-position charge line.
            else
            {
                if (showingVeils) DismissCoach();
                else if (aimOk) arena.Intent(g, true);
                aimOk = false; pullStep = 0; arena.HideAim();
            }
            if (ptr.press.wasReleasedThisFrame || !ptr.press.isPressed)
            {
                dragging = false;
                if (aimOk) Fire(aimDir, aimPower); else arena.HideAim();
            }
        }

        // a direction on the screen → the same direction on the arena floor, through the camera's perspective
        GV ScreenToField(Vector2 screenDir)
        {
            Vector2 at = cam.WorldToScreenPoint(meView.holder.position);
            var to = at + screenDir.normalized * Screen.height * .12f;
            return FieldPoint(to, out var p) ? (p - g.me.p).Norm : new GV(screenDir.x, screenDir.y).Norm;
        }

        bool FieldPoint(Vector2 screen, out GV point)
        {
            var plane = new Plane(Vector3.up, arena.transform.position);
            var ray = cam.ScreenPointToRay(screen);
            if (plane.Raycast(ray, out var d)) { point = arena.F(ray.GetPoint(d)); return true; }
            point = default; return false;
        }

        void ToggleRail()
        {
            if (g == null || g.b.over != null || (phase != "aim" && phase != "rail") || g.bond != Gale.BondMax) return;
            phase = phase == "rail" ? "aim" : "rail";
            // 12-13 (QW, owner feedback): Switching input modes releases any partial detent. 建议
            pullStep = 0;
            dragging = aimOk = false; stroke.Clear(); arena.HideAim();
            // 12-13 (QX-U, battle HUD): 取消风轨时直接恢复目标。
            DismissCoach();
            Say(phase == "rail" ? "从伙伴脚下开始画" : ""); Refresh();
        }

        void RailInput()
        {
            var ptr = UnityEngine.InputSystem.Pointer.current; if (ptr == null) return;
            var pos = ptr.position.ReadValue();
            bool released = ptr.press.wasReleasedThisFrame || !ptr.press.isPressed;
            if (!dragging && ptr.press.wasPressedThisFrame && !OverButton(pos))
            {
                if (!FieldPoint(pos, out var start) || !Gale.RailStart(g, start)) { Say("从伙伴脚下开始画"); return; }
                dragging = true; railCapped = false; stroke.Clear(); stroke.Add(start);
            }
            if (!dragging) return;
            if (!railCapped && FieldPoint(pos, out var p))
            {
                float dist = (p - stroke[stroke.Count - 1]).Len;
                if (dist >= Gale.RailSpeed * Gale.Dt || (released && stroke.Count > 1 && dist > 0))
                {
                    stroke.Add(p); railCapped = Gale.TraceRail(g, stroke, railPath);
                    arena.ShowRail(railPath);
                }
            }
            if (!released) return;
            dragging = false; arena.HideAim();
            RememberCalm();
            // 12-13 (QX, battle 2.0): Rail and normal launch read the same switch.
            var shot = Gale.RideRail(g, stroke, Open);
            if (shot == null) { Say("从伙伴脚下开始画"); return; }
            session.RecordShellBreaks(g, shot); // 12-13 (QX-N, numbers/story): Count only a committed rail shot.
            // 12-13 (QW, owner feedback): A drawn rail gets a wind call even if it never touches a pet. 建议
            phase = "moving"; Refresh();
            StartCoroutine(MyShot(shot, 1, true));
        }

        // public so the tests can aim without a finger
        public void Aim(GV dir, float power)
        {
            if (phase != "aim") return;
            dir = dir.Norm;
            var wind = g.field.wind;
            // audit #23: the drawn path stays valid while the aim, wind and turn stay the same.
            if (aimOk && aimPower == power && aimDir.x == dir.x && aimDir.y == dir.y &&
                previewTurn == g.turn && previewWind.x == wind.x && previewWind.y == wind.y) return;
            // 12-13 (QX-U, battle HUD): 一次连续拖动只计一次。切换罐型触发的重算不消耗教学次数。 建议
            if (!aimOk && !reprojecting && aimCount < 2) aimCount++;
            if (coach.gameObject.activeSelf) DismissCoach();
            if (hintBox.gameObject.activeSelf) Say("");
            aimDir = dir; aimPower = power; aimOk = true; previewWind = wind; previewTurn = g.turn;
            // 12-13 (QW, owner feedback): Only the presentation samples detents. The full precision goes to preview.
            Tension(power);
            // 12-13 (QX, battle 2.0): A daze or a newly friendly foe cancels its predicted charge.
            var shot = prediction = Gale.Preview(g, aimDir, power, Open);
            if (!g.Boss) arena.Intent(g, true, shot);
            // 12-12 (QR, review round 9): Feed the preview value to the crouch and guide without changing the predicted shot. 建议
            arena.ShowAim(g, shot, teamViews, foeViews, arena.W(g.me.p - aimDir * (.55f + power * 1.25f)), power);
            LaunchState();
            var screenDir = HudPoint(arena.W(g.me.p + dir)) - HudPoint(arena.W(g.me.p));
            pullArrow.rectTransform.localRotation = Quaternion.Euler(0, 0, Vector2.SignedAngle(Vector2.up, screenDir));
            // Only predict the first contact of the launched tin. Later chain hits belong to the tally.
            var first = shot.hits.Find(h => h.by < 0 && h.kind != "wisp");
            string label = first?.kind switch
            {
                "mate" => "{0}%  伙伴接力",
                "rim" => "{0}%  撞边反弹",
                "rock" => "{0}%  撞石反弹",
                "bumper" => "{0}%  蘑菇反弹",
                "fogbreak" => "{0}%  驱散雾团",
                "fog" => "{0}%  雾团挡路",
                "body" when first.blocked => "{0}%  雾团挡路",
                "body" when first.broke => "{0}%  击破雾壳",
                "body" when first.cracked > 0 => "{0}%  破雾 ×{1}",
                "body" when first.calm > 0 => "{0}%  安心 +{1}",
                _ => "{0}%  滑行"
            };
            // Report what this exact preview does after a bank or relay, including transferred light.
            var panel = PullBase;
            if (g.Boss && g.fog.Count > 0)
            {
                var target = shot.hits.Find(h => h.kind == "fogbreak");
                // Once light reaches this partner, the remaining target is the veil.
                bool lit = shot.litAt[g.b.me.active] >= 0;
                bool late = target == null && lit && shot.hits.Exists(h => h.by < 0 && h.kind == "fog");
                bool guide = g.turn > 0 && target == null;
                if (guide) arena.ShowLampHint(g, !lit || late);
                else if (showingVeils) arena.HideRoute();
                showingVeils = guide;
                panel = target != null ? PullClear : PullVeil;
                if (target != null) label = target.by >= 0 ? "{0}%  ✓ 伙伴可破罩" : "{0}%  ✓ 可破雾罩";
                // An unlit bounce can collect light later. Distinguish that from missing the veil entirely.
                else if (lit)
                    label = late ? "{0}%  先沾光再撞" : "{0}%  有光·瞄罩";
                else if (Array.Exists(shot.litAt, t => t >= 0)) label = "{0}%  伙伴有光·瞄罩";
                else label = g.orbs.Count > 0 ? "{0}%  擦灯或拾光" : "{0}%  先擦灯光";
            }
            // Inspect the whole bank so a later hit or relay never looks like a miss.
            else if (!g.Boss && (first?.kind is "rock" or "bumper") &&
                     shot.calmTotal == 0 && shot.cracked == 0 && shot.relays == 0)
            {
                label = shot.orbs > 0 ? "{0}%  只拾光·未命中"
                    : first.kind == "rock" ? "{0}%  撞石·换角度" : "{0}%  撞菇·换角度";
                panel = PullVeil;
            }
            launchPanel.color = panel;
            launchText.SetText(label, Mathf.RoundToInt(aimPower * 100), first == null ? 0 : first.cracked > 0 ? first.cracked : first.calm);
            SetBar(powerMeter, aimPower, "");
            powerMeter.Tint(aimPower < .4f ? SeaTint : aimPower < .75f ? Yellow : Orange);
        }

        public void Fire(GV dir, float power)
        {
            if (phase != "aim" || g.b.over != null) return;
            arena.HideAim(); aimOk = false; phase = "moving";
            RememberCalm();
            // 12-13 (QX, battle 2.0): Commit the same choice as the dotted preview.
            var shot = Gale.Shoot(g, dir, power, Open);
            if (shot == null) { phase = "aim"; return; }
            session.RecordShellBreaks(g, shot); // 12-13 (QX-N, numbers/story): Never count aiming previews.
            Refresh();
            // 12-13 (QW, owner feedback): Use the released force, including a direct Fire without Aim.
            StartCoroutine(MyShot(shot, Mathf.Clamp01(power)));
        }

        void RememberCalm()
        {
            for (int i = 0; i < foeViews.Count; i++) foeViews[i].revealedCalm = g.foes[i].calm;
        }

        // 12-12 (QR, review round 9): Recycle the two light slots by rule identity, even when a pickup and a new bank share a shot. 建议
        void ClearOrbViews()
        {
            for (int i = 0; i < lights.Length; i++) { lights[i] = null; orbViews[i] = null; }
            orbCount = 0;
        }

        // 12-12 (QR, review round 9): New lights become visible only after replay, as before. 建议
        void SyncOrbs()
        {
            foreach (var orb in lights) if (orb != null && !g.orbs.Contains(orb)) RemoveOrb(orb);
            foreach (var orb in g.orbs)
            {
                if (Array.IndexOf(lights, orb) >= 0) continue;
                int i = Array.IndexOf(lights, null);
                if (i < 0) break;
                lights[i] = orb; orbCount++;
                lightBorn[i] = arena.fx.Clock; lightStar[i] = 1;
                var v = orbViews[i];
                v.position = arena.W(orb.p, .55f); v.localScale = Vector3.zero; v.gameObject.SetActive(true);
                arena.fx.Scatter(Brush.Star, v.position, 5, .21f, .82f, PropFx.Cream);
            }
        }

        // 12-12 (QR, review round 9): Animate active orbs together on the visual clock. A frozen frame cannot emit another twinkle. 建议
        void FloatOrbs()
        {
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] == null) continue;
                float t = arena.fx.Clock - lightBorn[i];
                var v = orbViews[i];
                v.localScale = Vector3.one * (.3f * Mathf.Clamp01(t / .25f));
                v.position = arena.W(lights[i].p, .55f + .06f * Mathf.Sin(t * Mathf.PI * 4));
                if (t < lightStar[i]) continue;
                arena.fx.Scatter(Brush.Star, v.position, 2, .19f, .64f, PropFx.Cream);
                lightStar[i] = t + 1;
            }
        }

        // 12-12 (QR, review round 9): Retain the visible pickup position before parking the sphere. 建议
        Vector3 RemoveOrb(GaleOrb orb)
        {
            int i = Array.IndexOf(lights, orb);
            if (i < 0) return arena.W(orb.p, .55f);
            lights[i] = null; orbCount--;
            var v = orbViews[i]; v.gameObject.SetActive(false);
            return v.position;
        }

        void BurstOrb(GaleOrbTake take, GaleArena.PetView pet)
        {
            // 12-13 (QX-U, battle HUD): 拾光说明随本次事件出现。
            var at = RemoveOrb(take.orb);
            Teach(g.Boss && arena.FogCount > 0 ? "拾到光点，再撞雾罩" : "拾到光点，下一撞更安心");
            // 12-12 (QR, review round 9): A short gold star spray follows precisely the pickup event. 建议
            arena.fx.Scatter(Brush.Star, at, 10, .29f, 1.75f, PropFx.Cream);
            GameAudio.Pickup();
            // 12-12 (QQ, Antigravity round 8 #8): 拾取恢复量从拾取者头顶外侧升起。
            if (take.heal > 0) ShowPetText(pet, .3f, $"活力 +{take.heal}", Grass, 3.4f);
            // 12-13 (QW, owner feedback): Show the mend effect only when the orb really restores vigour.
            arena.fx.OrbHeal(pet, take.heal);
            // 12-13 (QX merge): Let the collecting rider answer the pickup (QX-A).
            arena.Pickup(pet);
        }

        // ---------- playing a shot back ----------
        // 12-13 (QW, owner feedback): One release gesture sets the launch fan, breath, tick and chain origin. 建议
        IEnumerator MyShot(GaleShot shot, float power, bool rail = false)
        {
            // 12-13 (QX, battle 2.0): Hop and latch before moving. Do not debit the hop from the simulated path.
            DismissCoach(); Say("");
            lidChoice = null; prediction = null;
            // 12-13 (QX-U, battle HUD): 连击读数按本弹重置。
            combo = 0;
            for (float t = 0; t < GaleTin.HopTime; t += arena.fx.Delta)
            {
                meView.tin.Hop(t / GaleTin.HopTime, shot.open);
                yield return null;
            }
            meView.tin.Launch(shot.open, shot.path);
            links = pullStep = 0;
            if (shot.path.Count > 1)
            {
                var launch = shot.path[Mathf.Min(3, shot.path.Count - 1)] - shot.path[0];
                arena.LaunchFx(meView, launch, power);
                Sound(power < .55f ? Cue.Lift : Cue.Launch, .27f + .39f * power, .88f + .23f * power);
                Haptics.Pulse(Mathf.RoundToInt(11 + 7 * power), Mathf.RoundToInt(60 + 57 * power), Speed);
                // 12-12 (QR, review round 9): Spring out of the crouch instead of squashing again on release. 建议
                GaleArena.Bump(meView, arena.Dir(launch), -.13f);
            }
            // 12-13 (QW, owner feedback): Carry the route only to select its travelling wind sound.
            yield return Replay(shot, meView, foeViews, true, rail);
            // 12-13 (QX-U, battle HUD): 把飞心、首次提示与小结合并到同一段，不再额外停顿。交接开始后由同一时钟管理。
            bankOwner = null;
            streak.gameObject.SetActive(false); bankTag.gameObject.SetActive(false);
            yield return Tally(shot);
            SyncOrbs();
            FocusFirstActive();
            Refresh();
            if (g.b.over != null) { End(); yield break; }
            // A settled opponent still needs a choice. Save the capture cue for NetClose.
            if (Gale.AllCalm(g)) { BeginCircle(); yield break; }
            yield return WildTurn();
        }

        // 12-13 (QW, owner feedback): Do not infer a rail from the post-shot bond.
        IEnumerator Replay(GaleShot shot, GaleArena.PetView mover, List<GaleArena.PetView> others, bool mine, bool rail = false)
        {
            float t = 0, hold = 0, nextStar = 0, carry = 0; int next = 0, nextTake = 0; int n = shot.path.Count;
            int banksShown = 0;
            // 12-13 (QX-A r3): Advance anticipation once per recorded event, without looking at post-shot body positions.
            int warned = 0;
            // 12-13 (QX-U, battle HUD): 对手沿原轨迹重放，占用本次交接中分到的时间，不另起规则模拟。
            float replayStart = arena.fx.Beat;
            // 12-12 (QR, review round 9): A charging wild pet kicks up its own wind and carries its own element. 建议
            // 12-13 (QW, owner feedback): A wild charge has its own softer breath and no player release vibration. 建议
            bool gust = false;
            // 12-13 (QW, owner feedback): WildActs and the boss can already have chosen next turn's wind. Use the recorded stage direction.
            var shotWind = arena.fx.wind.normalized;
            if (!mine && n > 1)
            {
                arena.LaunchFx(mover, shot.path[1] - shot.path[0], Gale.ChargeSpeed / Gale.MaxLaunch);
                Sound(Cue.Lift, .39f);
            }
            arena.Trail(mover, true, Color.white);
            // 12-04 (WP-2C): one fast frame can cross both a pickup and the bump it helps.
            // 12-12 (QR, review round 9): Stable chronological order for the two possible takes, without changing the rule-owned list. 建议
            int takeCount = mine ? shot.orbsTaken.Count : 0;
            for (int index = 0; index < takeCount; index++)
            {
                var take = shot.orbsTaken[index]; int insert = index;
                while (insert > 0 && ordered[insert - 1].t > take.t)
                { ordered[insert] = ordered[insert - 1]; insert--; }
                ordered[insert] = take;
            }
            void TakesThrough(float until)
            {
                // 12-12 (QR, review round 9): Consume from the sorted scratch in the original contact loop. 建议
                while (nextTake < takeCount && ordered[nextTake].t <= until)
                {
                    // 12-13 (QX, battle 2.0): Pickups count at their own sample, even before a simultaneous hit.
                    var take = ordered[nextTake++];
                    Contact(arena.W(take.orb.p, .32f));
                    BurstOrb(take, take.by < 0 ? mover : teamViews[take.by]);
                }
            }
            while (true)
            {
                // 12-13 (QW, owner feedback): Slow only the playback of recorded samples during a finish.
                float dt = arena.fx.Delta;
                // 12-13 (QW, owner feedback): A slow aim readback predates Fire. Show at most one launch tick on entry,
                // then play the recorded samples normally with no catch-up debt. 建议
                if (mine && !rail && t == 0) dt = Mathf.Min(dt, arena.fx.Rate / 30f);
                // 12-13 (QW, owner feedback): Carry a fractional ricochet pause through a fast frame without spending a whole extra frame. 建议
                // 12-13 (QX-U, battle HUD): 玩家击停照旧，对方冲撞在本轮的截止帧采到末点。
                if (mine && hold > 0)
                {
                    float paused = Mathf.Min(dt, hold);
                    dt -= paused; hold -= paused;
                    if (dt <= 0) { yield return null; continue; }
                }
                // 12-13 (QX-U, battle HUD): 跳过只压缩演出。下方按原时间顺序逐个处理经过的碰撞，保留最终位置。 建议
                int contactFrame = -1;
                if (mine)
                {
                    // Sample the actual contact before hit-stop, even when 2x crosses several physics steps.
                    // Carry the unused interval into the next move. Same-time contacts still resolve together.
                    t += dt + carry;
                    carry = 0;
                    for (int k = next; k < shot.hits.Count && shot.hits[k].t <= t; k++)
                    {
                        var hit = shot.hits[k];
                        if (hit.kind is not ("body" or "mate" or "fogbreak")) continue;
                        carry = t - hit.t;
                        t = hit.t;
                        contactFrame = Mathf.RoundToInt(t / Gale.Dt);
                        break;
                    }
                }
                else
                {
                    float fraction = skipTurn || arena.fx.Beat >= actionEnd ? 1 :
                        Mathf.InverseLerp(replayStart, actionEnd, arena.fx.Beat);
                    t = fraction * (Mathf.Max(shot.duration, n * Gale.Dt) + Gale.Dt);
                }
                int i = Mathf.Min(n - 1, contactFrame >= 0 ? contactFrame : (int)(t / Gale.Dt));
                int j = Mathf.Max(0, i - 2);
                var v = (shot.path[i] - shot.path[j]) * (1f / Mathf.Max(Gale.Dt, (i - j) * Gale.Dt));
                // 12-13 (QW, owner feedback): Let launch air clear before sounding the first rail or tailwind segment. 建议
                if (!gust && t >= .10f && (rail || (v.Len >= Gale.WindFade && Vector3.Dot(arena.Dir(v), shotWind) > .3f)))
                {
                    gust = true;
                    Sound(Cue.Wind, rail ? .42f : .28f);
                }
                arena.Move(mover, shot.path[i], v.Len, v);
                void Slide(GaleArena.PetView pet, List<GV> path, bool partner)
                {
                    if (pet == null || pet == mover || !pet.holder.gameObject.activeSelf) return;
                    var ov = (path[i] - path[j]) * (1f / Mathf.Max(Gale.Dt, (i - j) * Gale.Dt));
                    arena.Move(pet, path[i], ov.Len, partner ? ov : ov.Len > .3f ? -ov : new GV(0, 0));
                }
                for (int k = 0; k < others.Count; k++) Slide(others[k], shot.others[k], false);
                for (int k = 0; k < shot.partners.Count; k++) Slide(teamViews[k], shot.partners[k], true);
                if (shot.litAt != null && t >= nextStar)
                {
                    for (int k = 0; k < shot.litAt.Length; k++)
                        if (shot.litAt[k] >= 0 && shot.litAt[k] <= t && (shot.partners[k][i] - shot.partners[k][j]).Len2 > .00001f)
                            arena.LitTrail(teamViews[k]);
                    // 12-12 (QS, review round 10): Leave the path legible between lamp glints. 建议
                    nextStar = t + .24f;
                }
                // 12-13 (QX-A r3): Let the approaching tin catch the target's eye just before hit-stop. 建议
                if (mine) while (warned < shot.hits.Count && shot.hits[warned].t <= t + .16f)
                {
                    var upcoming = shot.hits[warned++];
                    if (upcoming.t > t && upcoming.kind == "body") GaleArena.Startle(others[upcoming.index]);
                }
                while (next < shot.hits.Count && shot.hits[next].t <= t)
                {
                    var h = shot.hits[next++];
                    // 12-13 (QX, battle 2.0): A relay uses its own tin and element at the recorded contact point.
                    TakesThrough(h.t);
                    if (mine)
                    {
                        Contact(arena.W(h.at, .35f));
                        var source = h.by < 0 ? mover : teamViews[h.by];
                        if (h.kind is "rock" or "rim" or "bumper" or "fog")
                        {
                            bankOwner = source;
                            // The HUD counts the entire shot, while glow and damage belong to the current rider.
                            SetBubble(bankText, $"反弹 {++banksShown} 次", Ivory);
                            arena.fx.BankGlow(source, h.banks + 1);
                        }
                        if (h.kind == "mate")
                        {
                            var mate = teamViews[h.index];
                            if (!mate.tail.live) mate.tin.Launch(shot.open, shot.partners[h.index]);
                            arena.fx.MateBurst(mate, h.element, arena.W(h.centre), h.radius);
                            // Report the recipient's actual light at this contact, never a later pickup.
                            if (arena.FogCount > 0 && shot.litAt != null && shot.litAt[h.index] == h.t)
                            {
                                arena.LitTrail(mate);
                                Teach("接力伙伴沾光了，还要撞罩");
                            }
                            else Teach("撞到伙伴，接力出击");
                        }
                        if (h.kind != "wisp") source.tin.Contact(h.kind == "body");
                    }
                    hold = Mathf.Max(hold, Hit(h, mover, others, mine));
                }
                TakesThrough(t);
                // 12-13 (QX, battle 2.0): Release the carried layers when each tin stops, even if its teammate is still travelling. 建议
                if (mine) foreach (var view in teamViews)
                {
                    if (view == null || !view.tin.StoppedAt(i)) continue;
                    arena.fx.BankGlow(view, 0);
                    view.tin.Stop();
                    if (bankOwner == view) { bankOwner = null; bankTag.gameObject.SetActive(false); }
                }
                arena.PlacePets(cam);
                TickTinHud();

                bool done = i >= n - 1 && next == shot.hits.Count && nextTake == takeCount;
                // 12-13 (QX-U, battle HUD): 对方动作和特效同步进行，击停不能再延长交接。
                if (mine && arena.fx.Beat < arena.fx.ContactUntil)
                {
                    hold = 0;
                    while (arena.fx.Beat < arena.fx.ContactUntil) yield return null;
                }
                else if (!done) yield return null;
                if (done) break;
            }
            arena.Trail(mover, false, Color.white);
            GaleArena.Rest(mover); foreach (var o in others) if (o != null && o.holder.gameObject.activeSelf) GaleArena.Rest(o);
            // 12-12 (QR, review round 9): End relay wakes with the original shot. Existing sections still taper away. 建议
            if (mine) foreach (var v in teamViews) if (v != null && v != mover && v.holder.gameObject.activeSelf)
            { arena.Trail(v, false, Color.white); GaleArena.Rest(v); }
            if (!shot.hits.Exists(h => h.kind is "body" or "mate" or "fog" or "fogbreak") && shot.orbsTaken.Count == 0)
            {
                // 12-12 (QR, review round 9): End an uneventful slide with a light skid. 建议
                arena.fx.Scatter(Brush.Leaf, arena.W(shot.end, .11f), 3, .25f, .83f, Color.white);
                arena.fx.Ring(arena.W(shot.end), new Color(1, 1, 1, .54f), 1.56f, .32f);
            }
        }

        // effects of one contact; returns a short hit-stop
        float Hit(GaleHit h, GaleArena.PetView mover, List<GaleArena.PetView> others, bool mine)
        {
            var hitter = h.by >= 0 ? teamViews[h.by] : mover;
            // 12-06 (QB-3, owner: "软绵绵的回弹 弹性足"): every contact squashes the body along the contact and lets it
            // ring back, harder the faster it came in; QB-4: fast bounces twirl, a charge leaves my pet dizzy
            var along = arena.Dir(h.normal);
            float hard = Mathf.Clamp01(h.speed / 6f);
            // 12-13 (QX, battle 2.0): A popped wisp is a pickup, with no recoil or body bonk. 建议
            if (h.kind == "wisp")
            {
                arena.PopWisp(h.at);
                arena.fx.WispPop(arena.W(h.at, .31f));
                // 12-13 (QX merge): Answer the wisp without physical recoil (QX-A).
                arena.Pickup(hitter);
                if (h.calm > 0)
                {
                    targetIdx = h.index;
                    var recipient = others[h.index];
                    recipient.revealedCalm += h.calm;
                    SendHeart(recipient.Head, recipient.revealedCalm);
                    ShowPetText(recipient, .28f, $"安心 +{h.calm}", Picked, 3.4f);
                    // 12-13 (QX-U, battle HUD): 遮雾教学仅首次显示。
                    if (h.halved) Teach("雾挡住了一半");
                    if (h.calmed) arena.fx.Finish(recipient);
                    Refresh();
                }
                return 0;
            }
            if (h.kind == "fogbreak")
            {
                arena.BreakFog(h.fog);
                var puff = arena.W(h.fog.p, .55f);
                // 12-12 (QR, review round 9): The last lit contact clears the actual wreath, with a contrasting gold wash. 建议
                arena.fx.Ring(puff, new Color(1, .95f, .75f, .88f), 3.7f, .55f);
                // 12-12 (QT, precision round): Route the fog impulse through the same capped motion preference. 建议
                arena.fx.Shake(.06f, -along);
                // 12-12 (QS, review round 10): Open the star fan after the fog starts to break. 建议
                arena.fx.Scatter(Brush.Star, puff, 9, .38f, 1.85f, Color.white, .09f);
                ShowPop(null, puff + Vector3.up * .4f, arena.FogCount > 0 ? $"雾罩剩 {arena.FogCount}" : "雾罩全破！", Yellow, 4f); GameAudio.Play("sparkle", .55f);
                if (arena.FogCount == 0) { arena.SetWind(g.field.wind); Say("雾散了，风在帮你"); }
                Refresh(); return .04f;
            }
            if (h.kind == "fog")
            {
                // 12-13 (QX-U, battle HUD): 反弹层由气泡与小结直接反馈。
                GaleArena.Bump(hitter, along, .08f);
                // 12-12 (QR, review round 9): An unlit bounce leaves cool wisps, without a friendship cue. 建议
                arena.fx.Scatter(Brush.Mist, arena.W(h.at, .55f), 5, .62f, 1.26f, Color.white);
                GameAudio.Play("hit_weak", .4f); return 0;
            }
            if (h.kind == "mate")
            {
                var mate = teamViews[h.index];
                // 12-13 (QW, owner feedback): Resolve the two visible bodies together in PlacePets after sampling.
                GaleArena.Bump(hitter, along, .14f + .12f * hard);
                // 12-12 (QT, precision round): Preserve the hand-off hop and twirl, and let the short visual pulse own compression. 建议
                GaleArena.Bump(mate, along, 0, .28f); GaleArena.Twirl(mate);
                // 12-12 (QT, precision round): Only connect the two partners that actually touched on this sample.
                // 12-13 (QW, owner feedback): Count the real hand-off once, before subsequent assisted hits.
                var relay = arena.fx.Bonk(hitter, mate, h, along, mate);
                // 12-13 (QW, owner feedback): The hand-off advances the card counter once.
                ContactCue(hitter, relay, true);
                // 12-12 (QR, review round 9): The new runner inherits the motion but keeps its own elemental wake. 建议
                if (!mate.tail.live) arena.Trail(mate, true, Color.white);
                return 0;
            }
            if (h.kind != "body")
            {
                // 12-13 (QX-U, battle HUD): 反弹提示不再占据顶部。
                // 12-06 (GaleFx): a bounce off a rock or the rim used to show nothing; now a ring, a fan of sparks
                // off the surface and a kick that grows with the speed of the contact
                // 12-13 (QX, battle 2.0): Spring the cap as the tin changes direction.
                if (h.kind is "rock" or "rim" or "bumper")
                {
                    float k = hard;
                    // 12-12 (QR, review round 9): Strengthen the visual boing and react at the recorded rock or rim. 建议
                    GaleArena.Bump(hitter, along, .15f + .24f * k, .06f + .13f * k);
                    if (h.speed >= 4f) GaleArena.Twirl(hitter);
                    arena.Bank(h, k);
                    // 12-13 (QW, owner feedback): Hollow wood on the rim, lower resonant stone on a rock. 建议
                    Sound(h.kind == "rock" ? Cue.Rock : Cue.Rim, .22f + .20f * k, .91f + .16f * k);
                    return .025f * k;
                }
                return 0;
            }
            var other = others[h.index];
            // 12-13 (QX, battle 2.0): Crack, break and update the visible pieces together before the hit hold.
            if (mine && h.cracked > 0)
            {
                arena.fx.ShellCrack(other, h.cracked, hitter.Torso);
                other.revealedShell = h.shellLeft;
                if (h.broke)
                {
                    other.revealedDaze = true;
                    arena.fx.ShellBreak(other);
                }
                arena.fx.ShellShow(other, h.shellLeft, g.foes[h.index].shellMax);
            }
            // 12-13 (QW, owner feedback): Remove the early sideways separation, including a blocked touch.
            GaleArena.Bump(hitter, along, .16f + .16f * hard);
            // 12-12 (QR, review round 9): A shielded bump rolls off in violet mist, never a false gain or a new turn. 建议
            // 12-12 (QT, precision round): Keep the shield response and hop, without ringing a second spring after the contact pulse. 建议
            GaleArena.Bump(other, along, h.blocked ? .20f + .18f * hard : 0, .09f + .14f * hard);
            if (h.blocked)
            {
                // 12-13 (QW, owner feedback): A blocked hit uses the same pose clock, without a reward.
                if (other.boss) arena.Soothe(other);
                arena.fx.Scatter(Brush.Mist, arena.W(h.at, .72f), 6, .72f, 1.64f, new Color(.8f, .72f, .95f));
                // 12-13 (QX-U, battle HUD): 首领受阻时给出具体解法。
                    // 12-13 (QX-A r3): The light breaks veils. Collectible puffs are a different object.
                Teach("先擦过灯光，再撞雾罩"); GameAudio.Play("hit_weak", .5f); return .04f;
            }
            // 12-12 (QT, precision round): Read only this replay hit. A shielded touch never starts a successful impact.
            var partner = h.combo && h.calm > 0 ? hitter.relayFrom ?? mover : null;
            // 12-13 (QW, owner feedback): Share the tier with sound, fingers, numbers and hearts. No false bonus on a settled tap. 建议
            var tier = arena.fx.Bonk(hitter, other, h, along, partner);
            float delay = GaleFx.Reveal(tier);
            // 12-13 (QW, owner feedback): Keep the same assisted-hit predicate for the anchored counter. 建议
            if (!mine || h.calm > 0) ContactCue(hitter, tier, partner != null);
            if (mine)
            {
                // 12-12 (QQ, Antigravity round 8 #8): 让安心反馈对准被撞宠物的可见头顶。
                var top = other.Head + Vector3.up * .1f;
                if (h.calm > 0)
                {
                    targetIdx = h.index;
                    int gained = Mathf.Min(h.calm, Gale.CalmMax - other.revealedCalm);
                    other.revealedCalm += gained;
                    // 12-13 (QW, owner feedback): Reserve the flight now, reveal it after the element accent.
                    arena.Soothe(other);
                    SendHeart(top, other.revealedCalm, delay);
                    // 12-12 (QT, precision round): The skin and the four layers already started with this contact. 建议
                    // 12-12 (QR, review round 9): Celebrate intermediate friends at contact. Only the last revealed one waits for the circle, keeping its immediate gain. 建议
                    bool celebrateHere = h.calmed && others.Exists(p => p.holder.gameObject.activeSelf && p.revealedCalm < Gale.CalmMax);
                    if (celebrateHere) arena.fx.Celebrate(other, hitter);
                    // 12-13 (QW, owner feedback): The visible gain still stops at the calm cap.
                    // 12-13 (QX review): On a break the stamp owns the first beat. The number lands as the stamp starts to lift. 建议
                    ImpactNumber(other, tier, gained, true, celebrateHere, h.broke ? BreakNumberLag : 0);
                    // 12-13 (QX-U, battle HUD): 每次只提示一条新机制。破雾交给印章、晕眩气泡和结算，避免满屏重复算式。
                    if (!h.broke)
                    {
                        if (h.halved) Teach("雾挡住了一半");
                        else if (h.combo) Teach($"接力命中 ×{Gale.ComboBonus:0.00}");
                        else if (h.downwind) Teach($"顺风 ×{Gale.DownwindBonus:0.0}");
                        else if (h.banks > 0) Teach("先反弹，撞得更有力");
                    }
                    // 12-12 (QQ, Antigravity round 8 #8): 技能回血飘字跟随出手的宠物。
                    if (h.heal > 0) ShowPetText(hitter, .3f, $"{h.skillNote} +{h.heal}", Grass, 3.4f);
                    Refresh();
                    // 12-13 (QV, review round 11): Bonk owns both the pose and replay hold. Do not stack a second calm pause. 建议
                    return 0;
                }
                // 12-12 (QR, review round 9): A settled friend still acknowledges a tap but never shows a second reward. 建议
                if (other.reaction <= 0) GaleArena.Act(other, "happy");
                // 12-12 (QT, precision round): A settled pet receives the graze without a second ring or reward.
                return 0;
            }
            // a wild pet's charge reached my pet
            // 12-13 (QW, owner feedback): The tiered impact already supplied the attack.
            GaleArena.Act(other, "hit");
            GaleArena.Dizzy(other, h.bondSaved ? 1.6f : .6f + .7f * hard);   // 建议: seconds of woozy sway
            // 12-12 (QT, precision round): The same contact dispatch above selects star flecks for a wild charge.
            // 12-12 (QQ, Antigravity round 8 #8): 挡下冲撞和损失活力的提示都避开脸。
            // 12-13 (QW, owner feedback): A saved bond and a vitality loss share the same reveal delay. 建议
            if (h.bondSaved) ShowPetText(other, .25f, "羁绊撑住了！", Yellow, 3.6f, delay: delay);
            else if (h.vigor > 0) ImpactNumber(other, tier, h.vigor, false, false);
            Refresh();
            // 12-13 (QW, owner feedback): The pair deadline also owns incoming charge timing.
            return 0;
        }

        // 12-12 (QR, review round 9): All feedback shares the existing HUD layer. Use screen sizes so distant pets get the same legibility. 建议
        sealed class Pop
        {
            public TextMeshProUGUI label;
            public GaleArena.PetView pet;
            public Vector2 start;
            public float born, side, top;
            // 12-13 (QX-U, battle HUD): 保留原飘动目标，避让偏移不累积到下一帧。
            public Vector2 desired;
            public float scale;
            public float peak, margin;
            // 12-12 (QR, review round 9): Distinguish a gain awaiting its title from the title that is already bouncing. 建议
            public bool friend, cheering;
        }

        sealed class Flight
        {
            public Image icon;
            public Vector2 from, to;
            public int target;
            public float progress;
            // 12-13 (QW, owner feedback): Keep the original arrival deadline even if speed changes during the delay.
            // 12-13 (QW, owner feedback): Both endpoints use the same beat as the floating value.
            public float born, ready;
        }

        // 12-12 (QR, review round 9): Convert through the actual canvas, including the camera-backed test canvas. 建议
        Vector2 HudPoint(Vector3 at)
        {
            var canvas = calmText.canvas.rootCanvas;
            var uiCam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(feedbackLayer, cam.WorldToScreenPoint(at), uiCam, out var local);
            return local;
        }

        // 12-12 (QR, review round 9): Project above the head at the contact frame, then drift outward rather than following the retreat. 建议
        void ShowPetText(GaleArena.PetView pet, float headroom, string words, Color color, float size, bool friend = false, float delay = 0)
            => ShowPop(pet, pet.Head + Vector3.up * headroom, words, color, size, friend, delay);

        // 12-12 (QR, review round 9): Use the same title for a final landing, a snack and an earlier friend in a group. 建议
        const string FriendTitle = "安心满了";

        // 12-13 (QW, owner feedback): A large tiered gain is separate from ordinary hints and snack labels. 建议
        const float BreakNumberLag = .45f;
        void ImpactNumber(GaleArena.PetView pet, GaleFx.Weight tier, int value, bool calm, bool friend, float lag = 0)
        {
            var feel = GaleFx.Feel[(int)tier];
            var tint = calm ? feel.text : Color.Lerp(feel.text, new Color(1, .57f, .43f), .56f);
            ShowPop(pet, pet.Head + Vector3.up * .1f, calm ? "安心 +{0}" : "活力 -{0}", tint,
                feel.size, friend, GaleFx.Reveal(tier) + lag, value: value);
        }

        // Relay totals belong to the shot summary. Only world feedback uses a floating label.
        void ShowPop(GaleArena.PetView pet, Vector3 at, string words, Color color, float size, bool friend = false,
            float delay = 0, int value = 0)
        {
            var p = pops[0]; var start = HudPoint(at);
            foreach (var other in pops)
            {
                if (other.label.gameObject.activeSelf && words == FriendTitle && other.pet == pet) { p = other; break; }
                if (!other.label.gameObject.activeSelf || (p.label.gameObject.activeSelf && other.born < p.born)) p = other;
            }
            p.cheering = words == FriendTitle;
            p.pet = pet; p.side = start.x < 0 ? -1 : 1;
            // 12-13 (QW, owner feedback): Only world numbers need a side lane or a stagger. 建议
            if (value > 0) p.side = start.x > feedbackLayer.rect.xMax - 360 ? -1 : 1;
            p.start = start + (p.cheering ? Vector2.up * 66 : new Vector2(p.side * 78, 55));
            foreach (var other in pops)
                if (other != p && other.label.gameObject.activeSelf && (other.start - p.start).sqrMagnitude < 145 * 145)
                    p.start.x += p.side * 135;
            // 12-13 (QW, owner feedback): Reuse TMP numeric buffers. Cap growth before the counter reaches the side controls. 建议
            p.top = p.start.y; p.born = arena.fx.Beat + delay; p.friend = friend;
            float font = size >= 4 ? FsTitle : FsHeading;
            p.peak = 1.23f;
            if (value > 0)
            {
                p.label.SetText(words, (float)value);
                font = size;
                p.peak = Mathf.Lerp(1.14f, 1.40f, Mathf.InverseLerp(28, 44, size));
            }
            else p.label.text = words;
            p.label.color = color;
            p.label.fontSizeMax = font * TextScale;
            // 12-13 (QX-U, battle HUD): 框宽随实际内容，避免多个空白大字框彼此穿插。
            FitPop(p);
            p.label.gameObject.SetActive(true);
            FloatPop(p);
        }

        // 12-13 (QX-U, battle HUD): 只在换字时量一次，留出描边与放大余量。 建议
        void FitPop(Pop p)
        {
            float width = GridCeil(p.label.GetPreferredValues(p.label.text).x + 3 * U);
            p.label.rectTransform.sizeDelta = new Vector2(Mathf.Clamp(width, 7 * U, 54 * U), 8 * U);
            p.margin = p.label.rectTransform.sizeDelta.x * .5f * p.peak;
        }

        // 12-13 (QW, owner feedback): Drift clear of the head and clamp to the safe HUD below the top controls.
        void FloatPop(Pop p)
        {
            // 12-13 (QW, owner feedback): A small tolerance keeps exact 30 Hz boundaries from slipping a frame. 建议
            float age = arena.fx.Beat - p.born;
            if (age < -.0001f) { p.label.alpha = 0; return; }
            if (p.friend && age >= .61f)
            {
                // 12-12 (QR, review round 9): Give the title its own bounce after the number, also on quick calm and feeding. 建议
                // 12-13 (QW, owner feedback): 战斗标签和飘字套用字阶，保留原效果调用和时机。 建议
                p.label.text = FriendTitle; p.label.color = Yellow; p.label.fontSizeMax = FsTitle * TextScale;
                // 12-13 (QX-U, battle HUD): 数字切换成较长的交友标题后重新量字。
                FitPop(p);
                // 12-13 (QW, owner feedback): Restart the title in the label's time domain. 建议
                // 12-13 (QW, owner feedback): Reuse the same slot on the live clock. 建议
                p.born = arena.fx.Beat; p.friend = false; p.cheering = true; age = 0;
            }
            if (age >= 1.25f) { p.label.gameObject.SetActive(false); p.pet = null; return; }
            float rise = 1 - Mathf.Pow(1 - age / 1.25f, 2);
            // 12-13 (QW, owner feedback): Peak in two frames, dip, then land once. No repeating pulse. 建议
            float scale = age < .067f ? Mathf.SmoothStep(.72f, p.peak, age / .067f) :
                age < .18f ? Mathf.SmoothStep(p.peak, .95f, (age - .067f) / .113f) :
                Mathf.SmoothStep(.95f, 1, (age - .18f) / .105f);
            // 12-12 (QR, review round 9): Overshoot, dip and settle above this pet. Other feedback keeps its current scale and outward drift. 建议
            if (p.cheering)
            {
                float sincePeak = age - .12f;
                scale = sincePeak < 0 ? Mathf.SmoothStep(.68f, 1.34f, age / .12f)
                    : 1 + .34f * Mathf.Exp(-7.2f * sincePeak) * Mathf.Cos(25 * sincePeak);
            }
            var box = feedbackLayer.rect;
            var pos = p.start + new Vector2(p.cheering ? 0 : p.side * 70, 82) * rise;
            if (p.pet != null && p.pet.jelly && p.pet.holder.gameObject.activeSelf)
                p.top = Mathf.Max(p.top, HudPoint(p.pet.Head).y + 45);
            pos.y = Mathf.Max(pos.y, p.top);
            // 12-13 (QX-U, battle HUD): 给顶部短提示留一整行及标题峰值的半高，之后还要走矩形避让。 建议
            float cap = box.yMax - 11 * U - p.label.rectTransform.rect.height * scale * .5f;
            pos.x += p.side * (Mathf.SmoothStep(0, 108, (pos.y - cap + 88) / 88) + Mathf.Max(0, pos.y - cap));
            pos.y = Mathf.Min(pos.y, cap);
            // 12-13 (QW, owner feedback): Reserve space for the largest digit run, including accessibility text.
            pos.x = Mathf.Clamp(pos.x, box.xMin + p.margin, box.xMax - p.margin);
            // 12-13 (QX-U, battle HUD): 统一在 TickTinHud 安排顺序，避免先画的数字挤走后到的倒数。
            p.desired = pos;
            p.scale = scale;
            p.label.rectTransform.anchoredPosition = pos;
            p.label.rectTransform.localScale = Vector3.one * scale;
            p.label.alpha = Mathf.Clamp01((1.25f - age) / .36f);
        }

        // 12-13 (QW, owner feedback): Snacks still fly immediately. A delayed heart keeps its existing pooled slot.
        // 12-13 (QW, owner feedback): Use the tier delay without extending the original flight. 建议
        void SendHeart(Vector3 at, int calm, float delay = 0)
        {
            var selected = flights[0];
            foreach (var f in flights)
            {
                if (!f.icon.gameObject.activeSelf) { selected = f; break; }
                if (f.progress > selected.progress) selected = f;
            }
            var bar = calmBar.root;
            selected.from = HudPoint(at);
            selected.to = feedbackLayer.InverseTransformPoint(bar.TransformPoint(new Vector3(
                Mathf.Lerp(bar.rect.xMin, bar.rect.xMax, calm / (float)Gale.CalmMax), bar.rect.center.y)));
            selected.progress = 0; selected.target = targetIdx;
            // 12-13 (QW, owner feedback): Reserve the slot before its delayed reveal, including at double speed. 建议
            selected.born = arena.fx.Beat;
            selected.ready = selected.born + delay;
            selected.icon.enabled = delay <= 0;
            selected.icon.rectTransform.anchoredPosition = selected.from;
            selected.icon.rectTransform.localScale = Vector3.one;
            selected.icon.gameObject.SetActive(true);
        }

        // 12-13 (QX-U, battle HUD): 飞心与小结并行；目标换位时仍以飞出当时的目标为准。
        // 12-13 (QW, owner feedback): A heart lands on its original beat even when the pet slows down.
        void Feedback()
        {
            foreach (var p in pops) if (p.label.gameObject.activeSelf) FloatPop(p);
            foreach (var f in flights)
            {
                if (!f.icon.gameObject.activeSelf) continue;
                // 12-13 (QW, owner feedback): Derive progress from the contact, independent of Update order. 建议
                f.progress = (arena.fx.Beat - f.born) / .68f;
                if (f.progress >= 1)
                {
                    f.icon.gameObject.SetActive(false);
                    if (phase == "aim" && targetIdx == f.target && g.foes[f.target].Calm) { FocusFirstActive(); Refresh(); }
                    continue;
                }
                // 12-13 (QW, owner feedback): Separate the number and the heart by starting the arc toward the bar immediately. 建议
                if (arena.fx.Beat + .0001f < f.ready) continue;
                // 12-13 (QW, owner feedback): Reproject the head once after the punch, then keep the flight independent of the camera. 建议
                if (!f.icon.enabled && f.target >= 0 && f.target < foeViews.Count)
                    f.from = HudPoint(foeViews[f.target].Head) + Vector2.up * 12;
                f.icon.enabled = true;
                float k = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(f.ready, f.born + .68f, arena.fx.Beat));
                f.icon.rectTransform.anchoredPosition = Vector2.Lerp(f.from, f.to, k) + Vector2.up * (Mathf.Sin(Mathf.PI * k) * 65);
                f.icon.rectTransform.localScale = Vector3.one * Mathf.Lerp(1, .58f, k);
            }
        }

        // 12-13 (QX-U, battle HUD): 结算只调用一次。先同时亮出本回合的意图，再按规则顺序演出，避免提前显示重置的倒数。 建议
        IEnumerator WildTurn()
        {
            phase = "wild";
            var acts = Gale.WildActs(g);
            Say(!Practice ? "对方行动" : g.turn == 1 && acts[0].act != "timid" ? "撞得真准！" : "");
            foreach (var a in acts)
            {
                int idx = g.foes.IndexOf(a.foe);
                string words = a.act switch
                {
                    "timid" => "有点怕",
                    "dazed" => Practice ? "雾散了些" : "晕住了，跳过",
                    "charge" => "冲撞 0",
                    "ready" => $"冲撞 {a.foe.countdown}",
                    "run" => "想逃 0",
                    // 12-13 (QX-A r3): Match the intent on the taking and receiving beats. 建议
                    "hop" when a.foe.countdown <= 2 => $"快逃了 {a.foe.countdown}",
                    "hop" => $"想逃 {a.foe.countdown}",
                    "雾罩回补" => a.veil != null ? "雾罩 +1" : "雾罩未变",
                    "起风" or "招雾" => a.act,
                    _ => "♥"
                };
                SetBubble(intentWords[idx], words, a.act is "charge" or "run" or "dazed" && !Practice ? Picked : Ivory);
            }
            TickTinHud();
            // 12-13 (QX-U, battle HUD): 交接共用一个截止时间，包含小结。倍速用 Beat 一次换算，点跳过只结清余下动画。 建议
            float start = arena.fx.Beat;
            float duration = Mathf.Max(0, handoffStart + 1.16f - start);
            int order = 0;
            foreach (var a in acts)
            {
                int idx = g.foes.IndexOf(a.foe);
                var fv = foeViews[idx];
                float begin = arena.fx.Beat;
                // 12-13 (QX-U, battle HUD): 伙伴疲惫时把这一段末尾留给退场，避免同一帧播放和隐藏。 建议
                float slotEnd = start + duration * ++order / acts.Count;
                actionEnd = a.tired ? Mathf.Lerp(begin, slotEnd, .72f) : slotEnd;
                switch (a.act)
                {
                    // 12-13 (QX-A r3): Animate recorded origins only. A skip lands every tin and refreshes the same field. 建议
                    case "ready":
                        if (!skipTurn) fv.gather = 1;
                        break;
                    case "雾罩回补":
                    case "起风":
                    case "招雾":
                        GaleArena.Act(fv, "attack"); arena.fx.Cast(fv);
                        arena.BossField(g, a);
                        if (a.origins != null)
                        {
                            while (!skipTurn && arena.fx.Beat < actionEnd)
                            {
                                float k = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(begin, actionEnd, arena.fx.Beat));
                                for (int i = 0; i < teamViews.Count; i++)
                                    if (teamViews[i] != null) arena.Move(teamViews[i], a.origins[i] + (g.team[i].p - a.origins[i]) * k, 0, default);
                                arena.PlacePets(cam);
                                yield return null;
                            }
                            for (int i = 0; i < teamViews.Count; i++)
                                if (teamViews[i] != null) arena.Move(teamViews[i], g.team[i].p, 0, default);
                        }
                        arena.PlacePets(cam);
                        break;
                    case "dazed":
                        GaleArena.Dizzy(fv, 1.1f);
                        break;
                    case "charge":
                        GaleArena.Face(fv, a.shot.others[a.target][0] - a.from, true);
                        GaleArena.Act(fv, "attack");
                        while (!skipTurn && arena.fx.Beat < Mathf.Lerp(begin, actionEnd, .18f)) yield return null;
                        GaleArena.BackToMove(fv);
                        yield return Replay(a.shot, fv, teamViews, false);
                        break;
                    case "hop":
                        arena.fx.Scatter(Brush.Leaf, fv.jelly.position, 5, .25f, 1.22f, Color.white);
                        GaleArena.Act(fv, "happy");
                        while (!skipTurn && arena.fx.Beat < actionEnd)
                        {
                            float k = Mathf.InverseLerp(begin, actionEnd, arena.fx.Beat);
                            var p = a.from + (a.to - a.from) * k;
                            arena.Move(fv, p, 3, a.to - a.from);
                            fv.holder.position += Vector3.up * (Mathf.Sin(k * Mathf.PI) * .55f);
                            arena.PlacePets(cam);
                            TickTinHud();
                            yield return null;
                        }
                        arena.Move(fv, a.to, 0, a.to - a.from);
                        GaleArena.Rest(fv); GaleArena.BackToMove(fv);
                        GaleArena.Bump(fv, Vector3.zero, .22f);
                        break;
                    case "run":
                        arena.fx.ShellShow(fv, 0, a.foe.shellMax);
                        arena.HideCalmRing(fv);
                        arena.fx.Scatter(Brush.Puff, fv.jelly.position, 5, .39f, .93f, Color.white);
                        yield return HopOff(fv, a.from, (a.from - arena.F(teamViews[a.target].holder.position)).Norm);
                        intentWords[idx].transform.parent.gameObject.SetActive(false);
                        break;
                    case "timid": GaleArena.Bump(fv, Vector3.zero, -.10f); break;
                    case "wait":
                        ShowPetText(fv, .3f, "♪", new Color(1, .75f, .8f), 4f);
                        GaleArena.Act(fv, "eat");
                        // 12-13 (QX-U, battle HUD): 音符出现的第一帧也参与脸部避让。
                        TickTinHud();
                        break;
                }
                while (!skipTurn && arena.fx.Beat < actionEnd) yield return null;
                if (a.act == "dazed") fv.revealedDaze = false;
                if (a.act == "wait" || g.Boss) GaleArena.BackToMove(fv);
                if (a.tired)
                {
                    var tired = teamViews[a.target];
                    GaleArena.Act(tired, "faint");
                    // 12-13 (QX-U, battle HUD): 主动跳过照常完成换人。
                    while (!skipTurn && arena.fx.Beat < slotEnd) yield return null;
                    tired.holder.gameObject.SetActive(false);
                    if (a.swapped) GameAudio.Play("send");
                }
            }

            // 12-13 (QX-U, battle HUD): 野生侧完成行动才换风和操作权；画圈、战败及逃跑不再闪一次瞄准控件。 建议
            FocusFirstActive();
            if (g.b.over != null)
            {
                Say(g.b.over == "lose" ? "伙伴们都玩累了" : "野生伙伴跑远了");
                End(); yield break;
            }
            if (Gale.AllCalm(g)) { BeginCircle(); yield break; }
            arena.SetWind(g.field.wind);
            phase = "aim";
            Refresh();
            if (Practice) { Say(""); Guide(); TickTinHud(); yield break; }
            // 2026-12-23 (Claude): once somebody needed the dots they stay for the rest of the fight. A spark from the lighthouse means there was no way at all.
            coached |= dryShots >= Gale.HelpAfter;
            bool stuck = g.Boss && g.fog.Count > 0 && coached, spark = acts.Exists(a => a.spark != null);
            if (spark) SyncOrbs();
            if (arena.Help(g, stuck))
            {
                lesson.text = !arena.HelpBreaks ? "这边打不到，先绕到雾罩那一侧" : spark ? "灯塔抛来一颗光，擦着它去撞罩" : "跟着光点拉满：先沾光，再撞罩";
                coach.gameObject.SetActive(true);
                Say("");
            }
            else if (stuck)
            {
                // Mark only the actual sector and remaining targets. Never aim or spend a turn for the player.
                arena.ShowLampHint(g);
                lesson.text = "先过金线，再碰紫圈里的雾罩";
                coach.gameObject.SetActive(true);
                Say("");
            }
            else
            {
                string next = "轮到你了";
                if (g.Boss && acts.Exists(a => a.veil != null)) next = $"雾罩回补到 {g.fog.Count} 层，重新沾光";
                else if (spark) next = "灯塔抛来一颗光，擦着它去撞罩";
                else if (acts.Exists(a => a.swapped)) next += $" · 换{g.Pet.name}上场";
                else if (g.Boss && g.fog.Count > 0 && g.turn == 1) next = "重新沾光，瞄到 ✓ 再松手";
                else if (g.bond == Gale.BondMax && learned.Add("风轨")) next += " · 羁绊满了，试试风轨";
                else if (orbCount > 0 && learned.Add("拾光")) next += " · 撞光点可恢复活力";
                Say(next, next == "轮到你了" ? .7f : 2.5f);
            }
            TickTinHud();
        }

        IEnumerator HopOff(GaleArena.PetView v, GV from, GV dir)
        {
            var to = from + dir * 4;
            // 12-13 (QX-U, battle HUD): 逃走占用自己的动作时间，主动放生保留原来的告别时长。 建议
            bool fleeing = phase == "wild";
            float begin = arena.fx.Beat;
            float duration = fleeing ? actionEnd - begin : .8f;
            for (float t = 0; t < duration && !(fleeing && skipTurn); t += fleeing ? Time.deltaTime * Speed : arena.fx.Delta)
            {
                float k = t / duration; arena.Move(v, from + (to - from) * k, 5, dir);
                v.holder.position += Vector3.up * (Mathf.Abs(Mathf.Sin(k * Mathf.PI * 2)) * .4f);
                v.holder.localScale = Vector3.one * (1 - k);
                // 12-12 (QR, review round 9): Refresh the shrinking silhouette before this frame is sampled.
                // 12-13 (QX-U, battle HUD): 跳起后跟随真实头顶。
                arena.PlacePets(cam);
                if (fleeing) TickTinHud();
                yield return null;
            }
            v.holder.gameObject.SetActive(false);
        }

        // ---------- calm: draw a circle round it ----------
        void BeginCircle()
        {
            // 12-13 (QX, battle 2.0): Quick calm or a snack may reach the last step while the lesson is active.
            DismissCoach();
            phase = "circle"; aimOk = dragging = false; arena.HideAim();
            for (int i = 0; i < g.foes.Count && i < foeViews.Count; i++)
                if (!g.foes[i].fled && !g.Boss) GaleArena.Act(foeViews[i], "happy");
            letGoBtn.gameObject.SetActive(!g.Boss);
            Refresh();
            if (Practice) { Say(""); Guide(); TickTinHud(); GameAudio.Play("sparkle"); StartCoroutine(Hug()); return; }
            // 12-13 (QX-U, battle HUD): 只解释当前可行动作，画圈提示收起后保留第三步。
            bool net = Gale.NetFor(g) != null;
            int calmCount = g.foes.Count(f => !f.fled && f.Calm);
            Say(g.Boss ? "围着雾林之主画一圈" : !net ? "没有捕宠网，点「让它回去」" :
                calmCount > 1 ? "画圈选一只带回家" : "画圈带它回家");
            TickTinHud();
            GameAudio.Play("sparkle");
        }

        void CircleInput()
        {
            var ptr = UnityEngine.InputSystem.Pointer.current; if (ptr == null) return;
            var pos = ptr.position.ReadValue();
            // 12-12 (QR, review round 9): Check the bag on touch-down. CloseCircle still validates the entire gesture and the selected net. 建议
            if (ptr.press.wasPressedThisFrame && !OverButton(pos))
            {
                if (!g.Boss && !Practice && Gale.NetFor(g) == null) { Say("没有捕宠网，点「让它回去」"); return; }
                dragging = true; stroke.Clear(); ClearStroke();
            }
            if (!dragging) return;
            if (stroke.Count == 0 || (stroke[stroke.Count - 1] - new GV(pos.x, pos.y)).Len > Screen.height * .012f) { stroke.Add(new GV(pos.x, pos.y)); StrokeDot(pos); }
            if (ptr.press.wasReleasedThisFrame || !ptr.press.isPressed)
            {
                dragging = false;
                if (!TryCircle(stroke)) ClearStroke();
            }
        }

        // public so the tests can draw the circle: screen points of a stroke
        public bool TryCircle(IList<GV> pts)
        {
            if (phase != "circle" || g.b.over != null) return false;
            var reason = Gale.CircleStatus.TooShort;
            for (int i = 0; i < g.foes.Count && i < foeViews.Count; i++)
            {
                var foe = g.foes[i]; if (foe.fled || !foe.Calm) continue;
                var fv = foeViews[i];
                Vector2 c = cam.WorldToScreenPoint((fv.jelly ? fv.jelly.position : fv.holder.position) + Vector3.up * fv.height * .45f);   // QT F4c: the visible (separated) pet
                var centre = new GV(c.x, c.y);
                float minRadius = Screen.height * .045f;
                var status = Gale.CheckCircle(pts, centre, minRadius);
                if ((int)status > (int)reason) reason = status;
                if (status != Gale.CircleStatus.Complete || !Gale.CloseCircle(g, foe, pts, centre, minRadius)) continue;
                if (g.Boss || Practice)
                {
                    // 12-05 (WP-3B): closing the same gesture leaves the guardian at its lighthouse.
                    if (Practice) GaleArena.Act(fv, "happy");
                    GameAudio.Play("happy"); End(Practice ? 1.3f : .7f); return true;
                }
                StartCoroutine(NetClose(fv, foe));
                return true;
            }
            // In a crowd, a closed but small loop is more informative than the misses on its neighbours.
            Say(reason switch
            {
                Gale.CircleStatus.TooShort => "慢一点，按住绕它画一圈",
                Gale.CircleStatus.TooSmall => "圈太小了，沿外圈再画一次",
                Gale.CircleStatus.Complete => "没有捕宠网，点「让它回去」",
                _ => "围着它画，绕回起点再松手"
            });
            return false;
        }

        // the screen points of a loop round the wild pet (tests; also a fallback for players who can't draw one)
        public List<GV> CircleAroundFoe()
        {
            int idx = g.foes.FindIndex(f => !f.fled && f.Calm);
            if (idx < 0) idx = Mathf.Clamp(targetIdx, 0, foeViews.Count - 1);
            var fv = foeViews[idx];
            Vector2 c = cam.WorldToScreenPoint((fv.jelly ? fv.jelly.position : fv.holder.position) + Vector3.up * fv.height * .45f);   // QT F4c: the visible (separated) pet
            float r = Screen.height * .12f; var list = new List<GV>();
            for (int i = 0; i <= 40; i++) { float a = i / 40f * Mathf.PI * 2; list.Add(new GV(c.x + Mathf.Cos(a) * r, c.y + Mathf.Sin(a) * r * .8f)); }
            return list;
        }

        IEnumerator NetClose(GaleArena.PetView fv, GaleFoe foe)
        {
            // 12-13 (QX, battle 2.0): The net can be used before a wild pet has exhausted its shell.
            HideTinHud();
            phase = "done"; dragging = false; letGoBtn.gameObject.SetActive(false); fleeBtn.gameObject.SetActive(false);
            arena.HideAim();
            railBtn.gameObject.SetActive(false);
            snackBtn.gameObject.SetActive(false); netBtn.gameObject.SetActive(false); quickBtn.gameObject.SetActive(false);
            snackPanel.gameObject.SetActive(false);
            Say($"带{foe.mon.name}回家啦！"); GameAudio.Play("catch");
            arena.HideCalmRing(fv);
            foreach (var v in foeViews) arena.CircleHint(v, false);
            ClearStroke();
            // 12-12 (QR, review round 9): Circle capture can spend a grass net first. Match the art to the item already spent by the rules. 建议
            bool vine = g.b.used.TryGetValue("item_net_vine", out int used) && used > 0;
            // 12-13 (QW, owner feedback): The FX clock already applies Speed to the vine. 建议
            arena.fx.Catch(fv, .55f, vine);
            var start = fv.holder.localScale;
            for (float t = 0; t < .55f; t += arena.fx.Delta)
            { fv.holder.localScale = start * (1 - t / .55f); yield return null; }
            fv.holder.gameObject.SetActive(false);
            // 12-12 (QR, review round 9): Let the last twining leaves fan outward into the existing outro. 建议
            arena.fx.Dissolve();
            phase = null; End(.8f);
        }

        // the finger's stroke, drawn as small dots on the HUD
        void StrokeDot(Vector2 screen)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(strokeLayer, screen, null, out var local)) return;
            // 12-12 (QR, review round 9): Recycle only the oldest visual point, keeping all input samples intact. 建议
            var dot = strokeDots[(stroke.Count - 1) % strokeDots.Length];
            dot.gameObject.SetActive(true); dot.rectTransform.Place(new Vector2(.5f, .5f), new Vector2(.5f, .5f), local, new Vector2(22, 22));
        }

        void ClearStroke() { foreach (var d in strokeDots) if (d) d.gameObject.SetActive(false); }
    }

    // 12-13 (QX-U, battle HUD): 长按只读说明，显式取消本次点击，移出、抬手和禁用都收起提示。 建议
    internal sealed class GaleItemHold : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        internal Action<bool> show;
        PointerEventData press;
        float deadline;
        bool held;

        public void OnPointerDown(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left || press != null) return;
            press = e;
            deadline = Time.time + .38f;
        }

        void Update()
        {
            if (press == null || held || Time.time < deadline) return;
            held = true;
            press.eligibleForClick = false;
            show(true);
        }

        void Release()
        {
            if (held)
            {
                press.eligibleForClick = false;
                show(false);
            }
            held = false;
            press = null;
        }

        public void OnPointerUp(PointerEventData e) { if (e == press) Release(); }
        public void OnPointerExit(PointerEventData e) { if (e == press) Release(); }
        void OnDisable() => Release();
    }
}
