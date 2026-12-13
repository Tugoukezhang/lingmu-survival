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
        // 12-12 (QR, review round 9): Reuse the bounded pickup ordering scratch and contact note list. 建议
        readonly GaleOrbTake[] ordered = new GaleOrbTake[Gale.OrbMax];
        readonly List<string> notes = new List<string>(6);
        int targetIdx;
        string phase;                       // intro | aim | rail | moving | wild | circle | done

        // camera handed back when the battle ends
        Camera cam; OrbitCamera orbit; bool orbitWas; Vector3 camPos; Quaternion camRot;
        float camFov; bool camWasOrtho;

        // HUD
        RectTransform hud, strokeLayer, foeCard, meCard, snackPanel, feedbackLayer;
        // 12-12 (QQ, Antigravity round 8 #8): 羁绊行随当前伙伴的名字排在卡内。
        RectTransform bond;
        TextMeshProUGUI hint, foeName, meName, windText, calmText, vigorText, speedText, netText, foeSwitchText;
        Bar calmBar, vigorBar; Image windArrow, foeBadge, meBadge;
        // 12-13 (QU, review round 10): Keep the three replay shields separate from the calm meter. 建议
        readonly Image[] shields = new Image[3];
        const float BossCardHeight = 188;
        RectTransform shieldRow;
        TextMeshProUGUI shieldText;
        Button fleeBtn, letGoBtn, snackBtn, netBtn, speedBtn, quickBtn, foeSwitchBtn, railBtn;
        TextMeshProUGUI railText, snackText;
        // 12-12 (QT, precision round): This face reports the existing drag, never takes ownership of it.
        Image railShade;
        RectTransform launch, windCard;
        TextMeshProUGUI launchText;
        Bar powerMeter;
        bool showingPower;
        readonly Image[] bondPips = new Image[Gale.BondMax];
        // 12-12 (QR, review round 9): A ring of dots covers the usual finger loop without adding UI objects while drawing. 建议
        readonly Image[] strokeDots = new Image[80];
        // 12-12 (QR, review round 9): Reuse eight paired HUD slots across matches, including a full party chain and its pickups. 建议
        const int FeedbackCount = 8;
        readonly Pop[] pops = new Pop[FeedbackCount];
        readonly Flight[] flights = new Flight[FeedbackCount];
        readonly Button[] foods = new Button[4];
        readonly string[] foodIds = new string[4];

        // input & options
        bool dragging; Vector2 anchor; GV aimDir; float aimPower; bool aimOk;
        GV previewWind; int previewTurn;
        // 12-12 (QR, review round 9): Reserve the gesture samples independently of visible ink. Long loops still reach the rules in full. 建议
        readonly List<GV> stroke = new List<GV>(128);
        readonly List<GV> railPath = new List<GV>();
        bool railCapped, sawFullBond;
        bool usedWind, usedBank, usedOrb, sawOrb, usedCombo, fast;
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
            // 12-13 (QW, owner feedback): A chain has a stable HUD slot and no world-space owner. 建议
            ShowPop(null, default, null, GaleFx.Feel[(int)GaleFx.Weight.Combo].text, 0, link: links);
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
            // 12-12 (QT, precision round): Element medallions, one coloured spine per side, and broad recessed meters. 建议
            RectTransform Combatant(string name, Color spine, Color tint, out Image badge)
            {
                var card = Panel(root, name, Color.white, MilkCard, false).rectTransform;
                Panel(card, "spine", spine, Capsule, false).Dock(0, .5f, 0, .5f, 7, 0, 14, 116);
                var medallion = Medal(card, "element", 94, tint).TopL(24, 25, 94, 94);
                badge = KitImage(medallion, "el_normal", 84);
                badge.rectTransform.Fill(7);
                return card;
            }
            foeCard = Combatant("foe card", Red, RoseTint, out foeBadge);
            // 12-13 (QW, owner feedback): 敌我读数对齐，切换、倍速留出完整触区。 建议
            foeCard.TopL(6 * GridStep, 3 * GridStep, 59 * GridStep, 16 * GridStep);
            foeName = Single(Label(foeCard, "", FsBody, WoodDark, true, TextAlignmentOptions.Left));
            foeSwitchBtn = Button(foeCard, "1/2", CreamDark, WoodDark, KeyType, CycleTarget);
            // 12-13 (QW, owner feedback): 敌我读数对齐，切换、倍速留出完整触区。 建议
            foeSwitchBtn.TopR(2 * GridStep, GridStep, 13 * GridStep, 7 * GridStep);
            foeSwitchText = Single(foeSwitchBtn.GetComponentInChildren<TextMeshProUGUI>());
            foeSwitchBtn.gameObject.SetActive(false);
            KitImage(foeCard, "heart", 36).LowL(126, 26, 36, 36);
            // 12-13 (QW, owner feedback): 敌我读数对齐，切换、倍速留出完整触区。 建议
            calmBar = MakeBar(foeCard, "calm", Red); calmBar.root.LowL(18 * GridStep, 3.5f * GridStep, 23 * GridStep, 2 * GridStep);
            calmBar.value.gameObject.SetActive(false);
            calmText = Single(Label(foeCard, "", FsMin, WoodDark, true, TextAlignmentOptions.Left));
            // 12-13 (QW, owner feedback): 敌我读数对齐，切换、倍速留出完整触区。 建议
            calmText.LowL(43 * GridStep, 2 * GridStep, 15 * GridStep, 5 * GridStep);
            // 12-13 (QU, review round 10): Recessed sockets stay visible as the lavender fills break. Keep the heart destination intact. 建议
            shieldRow = Rect("fog shields", foeCard).LowL(132, 68, 412, 48);
            for (int i = 0; i < shields.Length; i++)
            {
                var socket = Panel(shieldRow, "socket", Color.white, BarTrack, false).LowL(i * 92, 9, 82, 30);
                shields[i] = Panel(socket, "shield", Hex("9883BF"), BarFill, false);
                shields[i].rectTransform.Fill(3);
            }
            shieldText = Single(Label(shieldRow, "", FsMin, WoodDark, true, TextAlignmentOptions.Left));
            shieldText.LowL(284, 0, 128, 48);
            meCard = Combatant("me card", Yellow, Picked, out meBadge);
            // 12-13 (QW, owner feedback): 敌我读数对齐，切换、倍速留出完整触区。 建议
            meCard.LowL(6 * GridStep, 3 * GridStep, 58 * GridStep, 16 * GridStep);
            meName = Single(Label(meCard, "", FsBody, WoodDark, true, TextAlignmentOptions.Left)); meName.TopL(132, 15, 390, 48);
            // 12-13 (QW, owner feedback): 活力说明跟随相邻数值的深墨色。
            // 12-13 (QX, battle 2.0): Reserve a full separate row for the tin switch.
            vigorLabel = Single(Label(meCard, "活力", FsMin, WoodDark, true, TextAlignmentOptions.Left));
            // 12-13 (QW, owner feedback): 敌我读数对齐，切换、倍速留出完整触区。 建议
            vigorBar = MakeBar(meCard, "vigor", Grass); vigorBar.root.LowL(20.5f * GridStep, 3.5f * GridStep, 21 * GridStep, 2 * GridStep);
            vigorBar.value.gameObject.SetActive(false);
            // 12-13 (QW, owner feedback): 敌我读数对齐，切换、倍速留出完整触区。 建议
            vigorText = Single(Label(meCard, "", FsMin, WoodDark, true, TextAlignmentOptions.Left)); vigorText.LowL(43 * GridStep, 2 * GridStep, 14 * GridStep, 5 * GridStep);
            bond = Panel(meCard, "bond", Color.white, SlotFilled, false).rectTransform;
            // 12-13 (QW, owner feedback): 压暗浅槽上的羁绊文字，不动字号与战斗反馈。
            Single(Label(bond, "羁绊", FsMin, WoodDark, true)).LowL(6, 0, 62, 50);
            for (int i = 0; i < bondPips.Length; i++)
            {
                var socket = Panel(bond, "socket", Milk, FlatCircle, false).LowL(72 + i * 32, 11, 28, 28);
                bondPips[i] = Panel(socket, "pip", Rule, FlatCircle, false);
                bondPips[i].rectTransform.Fill(3);
            }
            // 12-12 (QT, precision round): A stationary compass surrounds the original screen-space wind arrow. 建议
            // 12-13 (QW, owner feedback): 敌我读数对齐，切换、倍速留出完整触区。 建议
            windCard = Panel(root, "wind", Color.white, MilkCard, false).TopR(6 * GridStep, 5 * GridStep, 30 * GridStep, Target);
            // 12-13 (QW, owner feedback): 风向盘完整放在信息卡内。 建议
            var dial = Medal(windCard, "compass", 96, SeaTint).TopL(12, 5, 96, 96);
            Panel(dial, "ticks", Hex("5F95AB"), CompassTicks, false).rectTransform.Fill(4);
            var arrow = Rect("arrow", dial).Middle(0, 0, 78, 78);
            windArrow = Panel(arrow, "shaft", Hex("457F99"), Capsule, false);
            windArrow.Middle(-4, 0, 68, 10);
            Panel(arrow, "head", Hex("457F99"), Direction, false).Middle(24, 0, 40, 38).localRotation = Quaternion.Euler(0, 0, -90);
            Panel(arrow, "hub", Milk, FlatCircle, false).Middle(0, 0, 8, 8);
            windText = Single(Label(windCard, "", FsSub, WoodDark, true)); windText.Pad(124, 4, 12, 0);
            // 12-13 (QW, owner feedback): 敌我读数对齐，切换、倍速留出完整触区。 建议
            speedBtn = Button(root, "2倍速", WoodMid, Ivory, KeyType, ToggleSpeed); speedBtn.TopR(6 * GridStep, 19 * GridStep, 19 * GridStep, 8 * GridStep);
            speedText = speedBtn.GetComponentInChildren<TextMeshProUGUI>();
            // 12-13 (QW, owner feedback): 战斗提示仅换纸签底图，反馈和时序保持原样。 建议
            var hintBox = Panel(root, "hint", Color.white, TipCard, false).rectTransform;
            hint = Label(hintBox, "", FsSub, Ivory, true); hint.Pad(38, 4, 38, 4);

            // 12-12 (QT, precision round): Pull and release remain field gestures. This gold action zone passes all touches straight through. 建议
            // 12-13 (QW, owner feedback): 藤网、喂食、离开分级，食物栏避开风轨和安抚。 建议
            launch = Panel(root, "launch gesture", Color.white, BtnCream, false, true).rectTransform;
            KitImage(launch, "icon_wind_gale", 86).Dock(0, .5f, 0, .5f, 22, 3, 86, 86);
            // 12-13 (QW, owner feedback): 藤网、喂食、离开分级，食物栏避开风轨和安抚。 建议
            launchText = Single(Label(launch, "后拉瞄准", FsBody, WoodDark, true)); launchText.Pad(112, 8, 26, 0);
            powerMeter = MakeBar(launch, "power", Sky);
            powerMeter.root.Pad(118, 22, 36, 84);
            powerMeter.root.gameObject.SetActive(false);
            // 12-13 (QW, owner feedback): 藤网、喂食、离开分级，食物栏避开风轨和安抚。 建议
            fleeBtn = Button(root, "溜走", Cream, Muted, FsSub, Flee); fleeBtn.LowR(6 * GridStep, 5 * GridStep, 14 * GridStep, Target);
            letGoBtn = Button(root, "让它回去", CreamDark, WoodDark, KeyType, LetGo); letGoBtn.LowR(22 * GridStep, 5 * GridStep, 24 * GridStep, Target);
            letGoBtn.gameObject.SetActive(false);
            TextMeshProUGUI ItemLabel(Button button, string icon)
            {
                var art = KitImage(button.transform, icon, 60);
                art.Dock(0, .5f, 0, .5f, 14, 2, 60, 60);
                button.GetComponent<UiPress>().Icon(art);
                var caption = button.GetComponentInChildren<TextMeshProUGUI>();
                caption.Pad(76, 6, 12, 2);
                return caption;
            }
            // 12-13 (QW, owner feedback): 藤网、喂食、离开分级，食物栏避开风轨和安抚。 建议
            snackBtn = Button(root, "喂零食", Grass, WoodDark, KeyType, ToggleSnacks); snackBtn.LowR(22 * GridStep, 4 * GridStep, 27 * GridStep, 13 * GridStep);
            snackText = ItemLabel(snackBtn, "item_berry");
            // 12-13 (QW, owner feedback): 藤网、喂食、离开分级，食物栏避开风轨和安抚。 建议
            netBtn = Button(root, "藤网", Yellow, WoodDark, FsHeading, UseVineNet); netBtn.LowR(51 * GridStep, 3 * GridStep, 27 * GridStep, 15 * GridStep);
            netText = ItemLabel(netBtn, "item_net_vine");
            railBtn = Button(root, "风轨", CreamDark, WoodDark, KeyType, ToggleRail);
            railText = railBtn.GetComponentInChildren<TextMeshProUGUI>();
            // 12-13 (QW, owner feedback): 藤网、喂食、离开分级，食物栏避开风轨和安抚。 建议
            quickBtn = Button(root, "一键安抚", CreamDark, WoodDark, KeyType, DoQuickCalm); quickBtn.LowR(6 * GridStep, 20 * GridStep, 22 * GridStep, Target);
            snackPanel = Panel(root, "snack panel", Color.white, SubCardSprite, false, true).rectTransform;
            // 12-13 (QW, owner feedback): 藤网、喂食、离开分级，食物栏避开风轨和安抚。 建议
            snackPanel.LowR(6 * GridStep, 20 * GridStep, 90 * GridStep, 14 * GridStep);
            snackPanel.gameObject.SetActive(false);
            for (int i = 0; i < foods.Length; i++)
            {
                int slot = i;
                foods[i] = Button(snackPanel, "零食", Cream, WoodDark, FsMin, () => UseSnack(foodIds[slot]));
                // 12-13 (QW, owner feedback): 藤网、喂食、离开分级，食物栏避开风轨和安抚。 建议
                foods[i].LowL((2 + i * 22) * GridStep, 1.5f * GridStep, 20 * GridStep, Target);
            }
            // 12-13 (QX, battle 2.0): Build the new HUD once. Existing heart flights render above it.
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

        // 12-13 (QX, battle 2.0): Stable lanes for the goal, tin controls and animated readouts on both phone aspects. 建议
        RectTransform goals, streak, bankTag, tally, coach;
        readonly Image[] steps = new Image[3];
        readonly TextMeshProUGUI[] stepNames = new TextMeshProUGUI[3], intentWords = new TextMeshProUGUI[3];
        static readonly string[] Goals = { "破雾", "安抚", "画圈" };
        static readonly string[] Lessons = { "拉开罐子瞄准", "先关罐把雾壳撞碎", "安心满了画个圈" };
        const string CoachKey = "lm_gale_coach";
        TextMeshProUGUI modeText, modeHint, streakText, bankText, totals, lesson, vigorLabel;
        Image veil;
        Button mode;
        int step, combo, coachIndex;
        float lessonStart;
        bool skipTally, replayOpen;
        bool? lidChoice;
        bool Open => lidChoice ?? Gale.AutoOpen(CurrentFoe());
        GaleArena.PetView bankOwner;
        GaleShot prediction;

        // 12-13 (QX, battle 2.0): All dynamic labels are normal TMP children, visible to UiLayoutAuditTests. 建议
        void BuildTinHud()
        {
            goals = Panel(hud, "goals", WoodMid, Capsule, false).Dock(.5f, 1, .5f, 1, 0, -24, 474, 70);
            for (int i = 0; i < steps.Length; i++)
            {
                steps[i] = Panel(goals, "step " + (i + 1), Yellow, Capsule, false);
                steps[i].TopL(7 + 155 * i, 7, 150, 56);
                stepNames[i] = Single(Label(steps[i].transform, "", FsSub, Ink, true));
                stepNames[i].rectTransform.Fill(3);
                var bubble = Panel(hud, "intent " + i, WoodMid, Capsule, false);
                bubble.Middle(0, 0, 138, 54);
                intentWords[i] = Single(Label(bubble.transform, "", FsMin, Ivory, true));
                intentWords[i].rectTransform.Fill(4);
            }
            veil = Panel(calmBar.root, "fog veil", Hex("9989B8", .52f), Capsule, false);
            veil.rectTransform.Fill();
            mode = Button(meCard, "关罐·冲撞", Yellow, Ink, FsSub, ToggleMode);
            mode.LowL(14, 12, 58 * GridStep - 28, 78);
            modeText = mode.GetComponentInChildren<TextMeshProUGUI>();
            modeText.LowL(8, 6, 244, 66);
            modeHint = Single(Label(mode.transform, "", FsMin, WoodDark, true));
            modeHint.LowR(9, 6, 264, 66);

            TextMeshProUGUI Chip(string key, float width, float height, float size, out RectTransform rect, Action skip = null)
            {
                var face = Panel(hud, key, WoodMid, Capsule, skip != null);
                rect = face.Middle(0, 0, width, height);
                var words = Single(Label(rect, "", size, Ivory, true));
                words.Pad(14, 4, 14, 4);
                if (skip != null) KitClick(face, skip);
                return words;
            }
            streakText = Chip("combo", 280, 94, FsTitle, out streak);
            // 12-13 (QX, battle 2.0): Combo growth owns the font size. TMP auto-sizing would restore the same maximum every tick.
            streakText.enableAutoSizing = false;
            // 12-13 (QX review): The centre slot collided with the break stamp and calm numbers above the foe. Use the free right edge. 建议
            streak.Dock(1, .5f, 1, .5f, -56, 70, 280, 94);
            bankText = Chip("bank", 174, 56, FsMin, out bankTag);
            totals = Chip("shot tally", 1080, 86, FsSub, out tally, () => skipTally = true);
            totals.color = Picked;
            lesson = Chip("coach", 490, 76, FsSub, out coach, DismissCoach);
            coach.Dock(.5f, 1, .5f, 1, 0, -106, 490, 76);
        }

        // 12-13 (QX, battle 2.0): A save has a creation timestamp and seed. Switching between saves must not reset either lesson.
        void StartCoach()
        {
            DismissCoach();
            if (g.Boss) return;
            string key = $"|{session.S.createdAt}/{session.S.seed}|";
            string seen = PlayerPrefs.GetString(CoachKey, "");
            if (seen.Contains(key)) return;
            PlayerPrefs.SetString(CoachKey, seen + key);
            coachIndex = 0;
            lessonStart = arena.fx.Beat;
            lesson.text = Lessons[0] + "　" + SmallRun("跳过 ›");
            coach.gameObject.SetActive(true);
            hint.transform.parent.gameObject.SetActive(false);
        }

        // 12-13 (QX, battle 2.0): Bulk activation during the boss introduction must not revive an old tally or an empty lesson.
        void HideShotWidgets()
        {
            streak.gameObject.SetActive(false);
            bankTag.gameObject.SetActive(false);
            tally.gameObject.SetActive(false);
            coach.gameObject.SetActive(false);
            bankOwner = null;
        }

        // 12-13 (QX, battle 2.0): Clear markers before the capture shrink, retreat, or result beats.
        void HideTinHud()
        {
            HideShotWidgets();
            goals.gameObject.SetActive(false); mode.gameObject.SetActive(false);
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

        // 12-13 (QX, battle 2.0): Restore the pending world hint after the last bubble.
        void DismissCoach()
        {
            coach.gameObject.SetActive(false);
            hint.transform.parent.gameObject.SetActive(!string.IsNullOrEmpty(hint.text));
        }

        // 12-13 (QX, battle 2.0): The toggle lasts one shot. Invalidate the cached trajectory even when the pointer stays still.
        void ToggleMode()
        {
            if (phase != "aim" && phase != "rail") return;
            DismissCoach();
            lidChoice = !Open;
            Refresh();
            Reaim();
        }

        void Reaim()
        {
            if (!aimOk || phase != "aim") return;
            aimOk = false;
            Aim(aimDir, aimPower);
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
            goals.gameObject.SetActive(phase != "intro" && phase != "done");
            for (int i = 0; i < steps.Length; i++)
            {
                steps[i].color = i < step ? Grass : i == step ? Yellow : WoodMid;
                stepNames[i].color = i > step ? CreamDark : WoodDark;
                stepNames[i].text = (i < step ? "✓ " : "①②③"[i] + " ") + Goals[i];
            }
            bool choose = phase is "aim" or "rail";
            mode.gameObject.SetActive(choose);
            if (choose)
            {
                modeText.text = (lidChoice.HasValue ? "" : SmallRun("自动 ") ) + (Open ? "开罐·蹭蹭" : "关罐·冲撞");
                modeHint.text = Open ? "安心 ×1.3 · 不破雾" : "弹得远 · 能破雾";
                mode.GetComponent<UiPress>().Select(Open);
            }
            arena.Intent(g, choose, aimOk ? prediction : null);
            for (int i = 0; i < intentWords.Length; i++)
            {
                var label = intentWords[i];
                var wild = i < g.foes.Count ? g.foes[i] : null;
                bool show = wild != null && !wild.fled && !g.Boss && phase != "done";
                label.transform.parent.gameObject.SetActive(show);
                if (!show) continue;
                var v = foeViews[i];
                int value = phase == "moving" ? v.revealedCalm : wild.calm;
                bool dizzy = v.revealedDaze;
                // 12-13 (QX, battle 2.0): Feeding alone does not stop a shy animal from fleeing below the friendly threshold.
                label.text = dizzy ? "晕" : value >= Gale.CalmFriendly ? "♥" :
                    wild.temper == "shy" ? $"想逃 {wild.countdown}" : $"冲撞 {wild.countdown}";
                label.color = dizzy ? Yellow : wild.countdown == 1 ? Hex("FFC8A8") : Ivory;
            }
        }

        // 12-13 (QX, battle 2.0): Follow the visible pose and keep numbers out of the header and off the aim hearts. 建议
        void TickTinHud()
        {
            if (goals.gameObject.activeSelf)
                steps[step].color = Color.Lerp(Yellow, Picked, .18f + .14f * Mathf.Sin(arena.fx.Clock * 5));
            if (coach.gameObject.activeSelf && arena.fx.Beat - lessonStart >= .96f)
            {
                lessonStart = arena.fx.Beat;
                if (++coachIndex == Lessons.Length) DismissCoach();
                else lesson.text = Lessons[coachIndex] + "　" + SmallRun("跳过 ›");
            }
            var half = hud.rect.size * .5f;
            if (bankOwner != null && bankTag.gameObject.activeSelf)
            {
                var at = HudPoint(bankOwner.jelly.position) - Vector2.up * 58;
                bankTag.anchoredPosition = new Vector2(Mathf.Clamp(at.x, 96 - half.x, half.x - 96),
                    Mathf.Clamp(at.y, 184 - half.y, half.y - 220));
            }
            for (int i = 0; i < foeViews.Count; i++)
            {
                var bubble = (RectTransform)intentWords[i].transform.parent;
                if (!bubble.gameObject.activeSelf) continue;
                var pet = foeViews[i];
                bool marked = pet.aimMark && pet.aimMark.gameObject.activeSelf;
                var at = HudPoint(pet.Head) + new Vector2(marked ? 115 : 0, 46);
                at.x = Mathf.Clamp(at.x, 80 - half.x, half.x - 80);
                // 12-13 (QX, battle 2.0): Keep intent readable when the tin passes beneath the counter or the end strip. 建议
                float bottom = (tally.gameObject.activeSelf ? 320 : 206) - half.y;
                at.y = Mathf.Clamp(at.y, bottom, half.y - 242);
                // 12-13 (QX review): The combo chip now sits on the right edge. Keep bubbles left of it. 建议
                float chipLeft = half.x + streak.anchoredPosition.x - streak.sizeDelta.x;
                if (streak.gameObject.activeSelf && Mathf.Abs(at.y - streak.anchoredPosition.y) < 80 && at.x > chipLeft - 74)
                    at.x = chipLeft - 74;
                for (int j = 0; j < i; j++)
                {
                    var other = (RectTransform)intentWords[j].transform.parent;
                    if (!other.gameObject.activeSelf) continue;
                    if (Mathf.Abs(at.x - other.anchoredPosition.x) < 144 && Mathf.Abs(at.y - other.anchoredPosition.y) < 58)
                    {
                        var prev = other.anchoredPosition;
                        if (prev.y - 60 >= bottom) at.y = prev.y - 60;
                        else at.x = prev.x + (prev.x > 0 ? -146 : 146);
                    }
                }
                bubble.anchoredPosition = at;
                // 12-13 (QX review): The 「破雾！」 stamp owns the top centre for its 0.73 s. Bubbles return when it lifts.
                bubble.localScale = arena.fx.Stamping ? Vector3.zero : Vector3.one;
            }
        }

        // 12-13 (QX, battle 2.0): Orb pickups and hits share a single monotonic replay counter. 建议
        void Contact(Vector3 at)
        {
            arena.fx.ComboTick(++combo, at);
            streak.gameObject.SetActive(true);
            streakText.SetText("连击 {0}", combo);
            streakText.fontSize = Mathf.Min(FsDisplay * 1.18f, FsBody + combo * 3) * TextScale;
            streakText.color = Color.Lerp(Ivory, Yellow, Mathf.Clamp01(combo / 7f));
        }

        // 12-13 (QX, battle 2.0): Keep the tally tappable while any last hearts travel to the card. 建议
        IEnumerator Tally(GaleShot shot)
        {
            skipTally = false;
            tally.gameObject.SetActive(true);
            int last = -1;
            for (float time = 0; time < .9f && !skipTally; time += arena.fx.Delta)
            {
                float f = Mathf.SmoothStep(0, 1, time / .33f);
                int N(int n) => Mathf.RoundToInt(f * n);
                if (last != N(shot.calmTotal + shot.combo))
                {
                    last = N(shot.calmTotal + shot.combo);
                    totals.text = $"这一弹：连击 {N(shot.combo)} · 反弹 {N(shot.banks)} · 破雾 {N(shot.cracked)} 块 · 连携 {N(shot.relays)} → 安心 +{N(shot.calmTotal)}";
                }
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
            // 12-13 (QW, owner feedback): Scale the short tails already playing, too.
            float previous = Speed;
            fast = !fast;
            GameAudio.RetimeLayers(Speed / previous);
            Refresh();
        }

        void Refresh()
        {
            if (g == null) return;
            var foe = CurrentFoe(); var m = foe.mon; var pet = g.Pet;
            // 12-12 (QT, precision round): Match the reference minimum on the level and temperament. 建议
            // 12-13 (QW, owner feedback): 战斗标签和飘字套用字阶，保留原效果调用和时机。 建议
            string temper = g.Boss ? "灯塔破雾" : foe.temper == "bold" ? "好斗" : "胆小";
            foeName.text = $"{m.name}  {SmallRun($"Lv.{m.level} · {temper}")}";
            foeBadge.sprite = Kit(ElementBadge(m.element)); foeBadge.enabled = foeBadge.sprite;
            foeSwitchBtn.gameObject.SetActive(g.foes.Count(f => !f.fled) > 1);
            // 12-04: "1/2 切换" wrapped onto two lines inside the 84 px chip; the arrow says "switch" on one line
            if (foeSwitchBtn.gameObject.activeSelf) foeSwitchText.text = $"{targetIdx + 1}/{g.foes.Count} ›";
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
            float s = g.field.wind.Len;
            windText.text = s < 2.5f ? "风：微风" : s < 3.0f ? "风：和风" : "风：大风";
            PointWindArrow();

            speedText.text = fast ? "2倍速 ✓" : "2倍速";
            // 12-12 (QT, precision round): Preserve the speed checkmark without competing with the launch colour.
            speedBtn.GetComponent<UiPress>().Select(fast);

            bool aimPhase = phase == "aim";
            if (aimPhase || phase == "rail") arena.SetShooter(meView);
            bool hasFood = g.b.inventory.Any(st => st.count > 0 && PetCare.IsPetFood(st.id));
            snackBtn.gameObject.SetActive(aimPhase && !g.Boss);
            snackBtn.interactable = !foe.Calm && !foe.snacked && hasFood;
            if (snackBtn.gameObject.activeSelf)
            {
                // The dex reveals favourite food for a caught species. A favourite tasted in this encounter is known too.
                var save = session.S;
                bool known = (save.dex != null && save.dex.TryGetValue(m.species, out var entry) && (entry.caught || entry.shiny)) ||
                    save.pets.Any(p => p.species == m.species) || (g.b.bait.TryGetValue(m.uid, out var bait) && bait >= 1.49);
                string foodId = known ? GameData.Species(m.species).food : null;
                string food = string.IsNullOrEmpty(foodId) ? null : GameData.Item(foodId)?.name;
                // 12-12 (QT, precision round): Keep favourite food legible under the unchanged action caption. 建议
                // 12-13 (QW, owner feedback): 战斗标签和飘字套用字阶，保留原效果调用和时机。 建议
                snackText.text = food == null ? "喂零食" : $"喂零食\n{SmallRun("最爱·" + food)}";
            }

            int vines = Inventory.CountOf(g.b.inventory, "item_net_vine");
            bool drawingRail = phase == "rail";
            railShade.gameObject.SetActive(drawingRail);
            railBtn.gameObject.SetActive(drawingRail || (aimPhase && g.bond == Gale.BondMax));
            if (railBtn.gameObject.activeSelf)
            {
                railText.text = drawingRail ? "取消" : "风轨";
                // 12-12 (QT, precision round): Extra utilities share a second row, above the item controls. 建议
                // 12-13 (QW, owner feedback): 藤网、喂食、离开分级，食物栏避开风轨和安抚。 建议
                railBtn.LowR(30 * GridStep, 20 * GridStep, 17 * GridStep, Target);
            }
            netBtn.gameObject.SetActive(aimPhase && !g.Boss && vines > 0);
            if (netBtn.gameObject.activeSelf)
            {
                // 12-05 review: the net is deterministic, so show the calm still missing instead of a bare 0% / 100%.
                int percent = Gale.VineNetPercent(g, foe);
                string odds = percent > 0 ? "能收服" : foe == null ? "" : $"安心 {Mathf.Min(foe.calm, Gale.CalmFriendly)}/{Gale.CalmFriendly}";
                // 12-12 (QT, precision round): Respect the body minimum for the existing calm requirement. 建议
                // 12-13 (QW, owner feedback): 战斗标签和飘字套用字阶，保留原效果调用和时机。 建议
                netText.text = $"藤网×{vines}\n{SmallRun(odds)}";
                // 12-12 (QT, precision round): Indicate readiness in the ink only. The net remains secondary.
                netText.color = percent > 0 ? GrassDark : WoodDark;
            }
            quickBtn.gameObject.SetActive(aimPhase && Gale.CanQuickCalm(g));
            // 12-12 (QT, precision round): Only draw the gesture while it can be used.
            if (!aimPhase) snackPanel.gameObject.SetActive(false);
            LaunchState();
        }

        // 12-12 (QT, precision round): Keep the title, switch and tutorial in disjoint regions, even with large text. 建议
        void LayoutCards()
        {
            bool switching = foeSwitchBtn.gameObject.activeSelf;
            // 12-13 (QW, owner feedback): 按安全区剩余宽度放瞄准提示，避开底部两组按钮。 建议
            float room = Mathf.Max(59 * GridStep, GridCeil(foeName.preferredWidth + (switching ? 31 : 17) * GridStep));
            foeCard.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, room);
            // 12-13 (QU, review round 10): Reserve the middle row only for the guardian, including when the HUD is reused. 建议
            // 12-13 (QW, owner feedback): 按安全区剩余宽度放瞄准提示，避开底部两组按钮。 建议
            // 12-13 (QX, battle 2.0): Leave a full line for shell pips and a separate line for calm.
            foeCard.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, BossCardHeight);
            foeName.TopL(14 * GridStep, 1.5f * GridStep, room - (switching ? 31 : 17) * GridStep, 5 * GridStep);
            // 12-13 (QW, owner feedback): 两列显示时姓名矩形止于羁绊槽之前。 建议
            bool beside = meName.preferredWidth < 212;
            meName.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, beside ? 218 : 390);
            // 12-13 (QW, owner feedback): 按安全区剩余宽度放瞄准提示，避开底部两组按钮。 建议
            // 12-13 (QX, battle 2.0): Collapse the switch while moving. Keep vigor above its touch area. 建议
            float extra = mode.gameObject.activeSelf ? 85 : 0;
            meCard.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, (beside ? 16 : 21) * GridStep + extra);
            vigorLabel.LowL(132, 20 + extra, 64, 48);
            vigorBar.root.LowL(20.5f * GridStep, 3.5f * GridStep + extra, 21 * GridStep, 2 * GridStep);
            vigorText.LowL(43 * GridStep, 2 * GridStep + extra, 14 * GridStep, 5 * GridStep);
            if (beside) bond.TopR(18, 14, 176, 50);
            else bond.LowL(132, 70 + extra, 176, 50);
            // 12-13 (QW, owner feedback): 按安全区剩余宽度放瞄准提示，避开底部两组按钮。 建议
            FitLaunch();
            FitHint();
        }

        // 12-12 (QT, precision round): Reflow the same HUD when the inset area changes during play.
        internal void Refit()
        {
            FitSafe(hud);
            // 12-13 (QW, owner feedback): 按安全区剩余宽度放瞄准提示，避开底部两组按钮。 建议
            FitLaunch();
            FitHint();
        }

        // 12-12 (QT, precision round): A long ambush instruction can use two or three lines without reducing type. 建议
        // 12-13 (QW, owner feedback): 按安全区剩余宽度放瞄准提示，避开底部两组按钮。 建议
        void FitLaunch()
        {
            const float left = 66 * GridStep, right = 80 * GridStep;
            float centre = (hud.rect.width + left - right) * .5f;
            launch.Dock(0, 0, .5f, 0, centre, 4 * GridStep, Mathf.Min(34 * GridStep, hud.rect.width - left - right), 14 * GridStep);
        }

        void FitHint()
        {
            var box = (RectTransform)hint.transform.parent;
            float left = foeCard.rect.width + 78, right = windCard.rect.width + 88;
            float available = Mathf.Max(360, hud.rect.width - left - right);
            float width = Mathf.Clamp(hint.GetPreferredValues(hint.text).x + 84, 240, Mathf.Min(920, available));
            float height = Mathf.Max(84, hint.GetPreferredValues(hint.text, width - 76, 0).y + 28);
            float centre = Mathf.Clamp(hud.rect.width * .5f, left + width * .5f, hud.rect.width - right - width * .5f);
            // 12-13 (QX, battle 2.0): Stack the hint below the goal strip. Tally sits between the lower cards. 建议
            float header = Mathf.Clamp(hud.rect.width / 2, left + 240, hud.rect.width - right - 240);
            goals.Dock(0, 1, .5f, 1, header, -24, 474, 70);
            coach.Dock(0, 1, .5f, 1, header, -106, 490, 76);
            box.Dock(0, 1, .5f, 1, centre, phase is "intro" or "done" ? -36 : -104, width, height);
            tally.Dock(.5f, 0, .5f, 0, 0, 198, Mathf.Min(1120, hud.rect.width - 120), 86);
        }

        // 12-12 (QT, precision round): Reflect the exact preview power in Update. No new gesture, timer or shot path. 建议
        void LaunchState()
        {
            bool aiming = phase == "aim";
            if (launch.gameObject.activeSelf != aiming) launch.gameObject.SetActive(aiming);
            if (!aiming) return;
            if (showingPower != aimOk)
            {
                showingPower = aimOk;
                launchText.text = aimOk ? "松手弹出" : "后拉瞄准";
                launchText.Pad(112, aimOk ? 38 : 8, 26, 0);
                powerMeter.root.gameObject.SetActive(aimOk);
            }
            if (aimOk) SetBar(powerMeter, aimPower, "");
        }

        void PointWindArrow()
        {
            if (!cam || arena == null) return;
            var d = g.field.wind.Norm;
            Vector2 a = cam.WorldToScreenPoint(arena.W(new GV(0, 0))), b = cam.WorldToScreenPoint(arena.W(d * 2));
            var v = b - a; windArrow.rectTransform.parent.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg);
        }

        void Say(string text)
        {
            hint.text = text;
            // 12-13 (QX, battle 2.0): Only one text bubble owns this lane.
            hint.transform.parent.gameObject.SetActive(!coach.gameObject.activeSelf && !string.IsNullOrEmpty(text));
            // 12-12 (QT, precision round): Measure against the live cards each time the tutorial copy changes.
            if (!string.IsNullOrEmpty(text)) FitHint();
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
            usedWind = usedBank = usedOrb = sawOrb = usedCombo = sawFullBond = fast = false; dragging = aimOk = false; targetIdx = 0;
            stroke.Clear(); ClearStroke();
            // 12-12 (QT, precision round): Use the same inset canvas as the settlement without adding a hierarchy level.
            FitSafe(hud);
            gameObject.SetActive(true); foreach (Transform part in hud) part.gameObject.SetActive(true);
            letGoBtn.gameObject.SetActive(false); snackPanel.gameObject.SetActive(false); fleeBtn.gameObject.SetActive(true);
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
            // 12-13 (QX, battle 2.0): The bottom gesture already explains pulling. Preserve approach and group hints.
            else Say(b.ambush ? $"悄悄靠近，开局安心 +{Gale.AmbushCalm}" :
                g.foes.Count > 1 ? $"前方有 {g.foes.Count} 只野生宠物，顺风弹出" : "顺着风弹，撞碎雾壳");
            StartCoach();
            TickTinHud();
            arena.PlacePets(cam);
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
            banner.localScale = Vector3.one; Say(Lighthouse.Text.boss_intro[0]);
            yield return new WaitForSecondsRealtime(2.8f);
            // 建议：收字 0.25 秒，再用 1 秒落地；雾环这时才回到规则判定点。
            for (float t = 0; t < .25f && phase == "intro"; t += Time.unscaledDeltaTime)
            {
                banner.localScale = new Vector3(1, 1 - Mathf.SmoothStep(0, 1, t / .25f), 1);
                yield return null;
            }
            if (phase != "intro") yield break;
            Say(""); banner.localScale = Vector3.one; plate.sprite = oldPaper; plate.color = oldColor;
            for (float t = 0; t < 1 && phase == "intro"; t += Time.unscaledDeltaTime)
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
            // 12-13 (QX, battle 2.0): Only restore widgets applicable at the start of a boss turn.
            HideShotWidgets();
            letGoBtn.gameObject.SetActive(false); snackPanel.gameObject.SetActive(false); Say(""); phase = "aim"; Refresh();
            arena.PlacePets(cam);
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
                return p.z > 0 && p.x > .045f && p.x < .955f && p.y > .068f && p.y < .89f;
            }
            // 12-13 (QU, review round 10): Match the safe-area card edges before fitting the guardian and the rim. 建议
            var tower = g.Boss ? arena.W(Gale.BeamApex, LighthouseView.ModelHeight) : default;
            var safe = Screen.safeArea;
            float cardRight = safe.xMin + (foeCard.rect.width + 78) * safe.width / hud.rect.width;
            float cardBottom = safe.yMax - (BossCardHeight + 40) * safe.height / hud.rect.height;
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
                    fits = Fits(arena.W(new GV(Mathf.Cos(a), Mathf.Sin(a)) * (g.field.radius + .5f)));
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
            HideTinHud();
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
            // 12-12 (QS, review round 10): The shared card builds its rows synchronously. Replace only its pet art before the first visible frame.
            ResultPortraits();
        }

        // 12-12 (QS, review round 10): Preserve the card's base/evolved selection and original icon fallback. Run once per settlement. 建议
        void ResultPortraits()
        {
            var summary = outcome.GetComponentInChildren<ScrollRect>();
            if (!summary || !summary.content) return;
            foreach (Transform row in summary.content)
            {
                var art = row.Find("art");
                if (!art || !art.TryGetComponent<Image>(out var image) || !image.sprite) continue;
                string pet = image.sprite.texture.name;
                if (!pet.StartsWith("pet_", StringComparison.Ordinal)) continue;
                // 12-12 (QT, precision round): Prefer complete silhouettes on the grass stamp. Cropped busts are a fallback.
                var bust = Kit6(pet) ?? Resources.Load<Sprite>("Gale/bust_" + pet.Substring("pet_".Length));
                if (bust) image.sprite = bust;
            }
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
            // 12-13 (QW, owner feedback): 藤网、喂食、离开分级，食物栏避开风轨和安抚。 建议
            snackPanel.gameObject.SetActive(show);
            if (show) snackPanel.anchoredPosition = new Vector2(-6 * GridStep,
                (quickBtn.gameObject.activeSelf || railBtn.gameObject.activeSelf ? 33 : 20) * GridStep);
            if (!show) return;
            // 12-12 (QR, review round 9): Rebind the same four choices instead of destroying and recreating the menu. 建议
            var choices = g.b.inventory.Where(st => st.count > 0 && PetCare.IsPetFood(st.id))
                .OrderByDescending(st => PetMath.BaitMultiplier(foe.mon.species, st.id)).Take(foods.Length).ToList();
            if (choices.Count == 0) { snackPanel.gameObject.SetActive(false); Say("背包里没有可喂的零食"); return; }
            for (int i = 0; i < foods.Length; i++)
            {
                foods[i].gameObject.SetActive(i < choices.Count);
                if (i >= choices.Count) continue;
                var st = choices[i]; var def = GameData.Item(st.id);
                foodIds[i] = st.id;
                bool fav = PetMath.BaitMultiplier(foe.mon.species, st.id) >= 1.49;
                string caption = $"{(fav ? "★" : "")}{def?.name ?? st.id}×{st.count}";
                foods[i].name = "button " + caption;
                foods[i].SetLabel(caption);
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
            if (foe.calm < Gale.CalmFriendly) { Say($"需要安心 {Gale.CalmFriendly} 以上才能扔藤网"); return; }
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
                    // 12-12 (QR, review round 9): Only newly befriended pets celebrate, even when the whole group settles together. 建议
                    var pet = foeViews[i];
                    if (pet.revealedCalm >= Gale.CalmMax) continue;
                    // 12-13 (QW, owner feedback): Quick calm shares one finish cue even when several pets settle together.
                arena.fx.Finish(pet);
                // 12-13 (QX, battle 2.0): Quick calm bypasses contacts. Clear the corresponding shell directly.
                pet.revealedShell = 0;
                arena.fx.ShellShow(pet, 0, g.foes[i].shellMax);
                arena.fx.Celebrate(pet, meView);
                    ShowPetText(pet, .25f, "安心 +满", Yellow, 3.9f, true);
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
            // 12-13 (QX, battle 2.0): Move overlay anchors before screenshot coroutines.
            TickTinHud();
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
                if (phase is "aim" or "circle") GaleArena.Face(fv, g.team[Gale.NearestPet(g, foe.body.p)].p - foe.body.p);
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
                if (aimOk) arena.Intent(g, true);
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
            Say(phase == "rail" ? "从伙伴脚下开始画" : TipLine()); Refresh();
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
            aimDir = dir; aimPower = power; aimOk = true; previewWind = wind; previewTurn = g.turn;
            // 12-13 (QW, owner feedback): Only the presentation samples detents. The full precision goes to preview.
            Tension(power);
            // 12-13 (QX, battle 2.0): A daze or a newly friendly foe cancels its predicted charge.
            var shot = prediction = Gale.Preview(g, aimDir, power, Open);
            arena.Intent(g, true, shot);
            // 12-12 (QR, review round 9): Feed the preview value to the crouch and guide without changing the predicted shot. 建议
            arena.ShowAim(g, shot, teamViews, foeViews, arena.W(g.me.p - aimDir * (.55f + power * 1.25f)), power);
        }

        public void Fire(GV dir, float power)
        {
            if (phase != "aim" || g.b.over != null) return;
            arena.HideAim(); aimOk = false; phase = "moving";
            RememberCalm();
            // 12-13 (QX, battle 2.0): Commit the same choice as the dotted preview.
            var shot = Gale.Shoot(g, dir, power, Open);
            if (shot == null) { phase = "aim"; return; }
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
            var at = RemoveOrb(take.orb); usedOrb = true;
            // 12-12 (QR, review round 9): A short gold star spray follows precisely the pickup event. 建议
            arena.fx.Scatter(Brush.Star, at, 10, .29f, 1.75f, PropFx.Cream);
            GameAudio.Pickup();
            // 12-12 (QQ, Antigravity round 8 #8): 拾取恢复量从拾取者头顶外侧升起。
            if (take.heal > 0) ShowPetText(pet, .3f, $"活力 +{take.heal}", Grass, 3.4f);
            // 12-13 (QW, owner feedback): Show the mend effect only when the orb really restores vigour.
            arena.fx.OrbHeal(pet, take.heal);
        }

        // ---------- playing a shot back ----------
        // 12-13 (QW, owner feedback): One release gesture sets the launch fan, breath, tick and chain origin. 建议
        IEnumerator MyShot(GaleShot shot, float power, bool rail = false)
        {
            // 12-13 (QX, battle 2.0): Hop and latch before moving. Do not debit the hop from the simulated path.
            DismissCoach(); Say("");
            lidChoice = null; prediction = null;
            combo = 0; replayOpen = shot.open;
            for (float t = 0; t < GaleTin.HopTime; t += arena.fx.Delta)
            {
                meView.tin.Hop(t / GaleTin.HopTime, shot.open);
                yield return null;
            }
            meView.tin.Launch(shot.open, shot.path);
            links = pullStep = 0;
            foreach (var pop in pops) if (pop.link > 0) pop.label.gameObject.SetActive(false);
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
            // 12-12 (QS, review round 10): Retire a relay-only note before pickup tips or the wild turn.
            // 12-13 (QX, battle 2.0): The tally covers the whole shot, including the last relay.
            bankOwner = null;
            streak.gameObject.SetActive(false); bankTag.gameObject.SetActive(false);
            if (hint.text == "伙伴接力中") Say("");
            yield return Tally(shot);
            SyncOrbs();
            // 12-12 (QR, review round 9): Preserve the wait for the final HUD flight. 建议
            while (HeartsFlying()) yield return null;
            FocusFirstActive();
            Refresh();
            if (g.Boss && shot.hits.Any(h => h.blocked || (h.kind == "fogbreak" && arena.FogCount == 0)))
                // 12-13 (QW, owner feedback): Hold the fog-break hint in game time so capture readback cannot consume it. 建议
                yield return Wait(1.6f);
            // 12-12 (QR, review round 9): Use only visible lights to decide when to show the existing first-bank hint. 建议
            else if (!g.Boss && !sawOrb && orbCount > 0)
            {
                sawOrb = true; Say("撞石头留下了光点：穿过它，下一下更安心，还能回点活力");
                yield return new WaitForSeconds(1.6f);   // 12-04 (WP-2C): keep the first hint readable even at 2×.
            }
            if (g.b.over != null) { End(); yield break; }
            // 12-12 (QR, review round 9): The last friend gets its own beat when the party stops. Long replays and first-bank hints cannot spend it early. 建议
            if (Gale.AllCalm(g))
            {
                BeginCircle();
                var last = shot.hits.FindLast(h => h.calmed);
                if (last != null)
                {
                    var pet = foeViews[last.index];
                    arena.fx.Celebrate(pet, last.by < 0 ? meView : teamViews[last.by]);
                    ShowPetText(pet, .2f, FriendTitle, Yellow, 4.3f);
                }
                yield break;
            }
            yield return WildTurn();
        }

        // 12-13 (QW, owner feedback): Do not infer a rail from the post-shot bond.
        IEnumerator Replay(GaleShot shot, GaleArena.PetView mover, List<GaleArena.PetView> others, bool mine, bool rail = false)
        {
            float t = 0, hold = 0, nextStar = 0; int next = 0, nextTake = 0; int n = shot.path.Count;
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
                if (hold > 0)
                {
                    float paused = Mathf.Min(dt, hold);
                    dt -= paused; hold -= paused;
                    if (dt <= 0) { yield return null; continue; }
                }
                t += dt;
                int i = Mathf.Min(n - 1, (int)(t / Gale.Dt)); int j = Mathf.Max(0, i - 2);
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
                            int banks = h.banks + 1;
                            bankOwner = source;
                            bankText.SetText("反弹 ×{0}", banks);
                            bankTag.gameObject.SetActive(true);
                            arena.fx.BankGlow(source, banks);
                        }
                        if (h.kind == "mate")
                        {
                            var mate = teamViews[h.index];
                            if (!mate.tail.live) mate.tin.Launch(shot.open, shot.partners[h.index]);
                            arena.fx.MateBurst(mate, h.element, arena.W(h.centre), h.radius);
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
                if (arena.fx.Beat < arena.fx.ContactUntil)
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
                if (h.calm > 0)
                {
                    targetIdx = h.index;
                    var recipient = others[h.index];
                    recipient.revealedCalm += h.calm;
                    SendHeart(recipient.Head, recipient.revealedCalm);
                    ShowPetText(recipient, .28f, $"安心 +{h.calm}", Picked, 3.4f);
                    if (h.halved) Say("雾挡住了一半");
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
                ShowPop(null, puff + Vector3.up * .4f, "雾散了！", Yellow, 4f); GameAudio.Play("sparkle", .55f);
                if (arena.FogCount == 0) { arena.SetWind(g.field.wind); Say("雾散了，风在帮你"); }
                Refresh(); return .04f;
            }
            if (h.kind == "fog")
            {
                usedBank = true;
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
                // 12-12 (QS, review round 10): Show the relay only after contact and never overwrite an earlier hit multiplier.
                if (string.IsNullOrEmpty(hint.text)) Say("伙伴接力中");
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
                if (mine) usedBank = true;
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
                Say("浓雾挡住了，先驱散它"); GameAudio.Play("hit_weak", .5f); return .04f;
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
                    // Keep the animal's face clear; optional arithmetic fits on the existing hint strip.
                    // 12-12 (QR, review round 9): Reuse the multiplier list across all contacts. 建议
                    notes.Clear();
                    // 12-13 (QX, battle 2.0): State the loss or bonus only on the hit that earned it.
                    if (h.broke) notes.Add($"破雾！安心 +{Gale.BreakCalm} · 晕一回合");
                    else if (h.halved) notes.Add("雾挡住了一半");
                    else if (hitter.tin != null && replayOpen) notes.Add($"蹭蹭 ×{Gale.OpenCalm:0.0}");
                    // 12-13 (QW, owner feedback): Keep the fixed bonus distinct from the growing link count. 建议
                    if (h.combo) { notes.Add($"伙伴加成 ×{Gale.ComboBonus:0.00}"); usedCombo = true; }
                    if (h.rail) notes.Add($"风轨 ×{Gale.RailBonus:0.0}");
                    if (h.eff != 1) notes.Add($"{(h.eff > 1 ? "克制" : "微弱")} ×{h.eff:0.00}");
                    if (h.banks > 0) { notes.Add($"反弹 ×{1 + Gale.BankBonus * Mathf.Min(h.banks, Gale.BankCap):0.0}"); usedBank = true; }
                    if (h.downwind) { notes.Add($"顺风 ×{Gale.DownwindBonus:0.0}"); usedWind = true; }
                    if (h.orb > 0) notes.Add($"光点 +{h.orb}");
                    Say(string.Join("　", notes));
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
            // 12-13 (QW, owner feedback): One recycled label carries the current chain. Each gain has its own bounce.
            public int link;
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
        const string FriendTitle = "交到朋友啦！";

        // 12-13 (QW, owner feedback): A large tiered gain is separate from ordinary hints and snack labels. 建议
        const float BreakNumberLag = .45f;
        void ImpactNumber(GaleArena.PetView pet, GaleFx.Weight tier, int value, bool calm, bool friend, float lag = 0)
        {
            var feel = GaleFx.Feel[(int)tier];
            var tint = calm ? feel.text : Color.Lerp(feel.text, new Color(1, .57f, .43f), .56f);
            ShowPop(pet, pet.Head + Vector3.up * .1f, calm ? "安心 +{0}" : "活力 -{0}", tint,
                feel.size, friend, GaleFx.Reveal(tier) + lag, value: value);
        }

        // 12-13 (QW, owner feedback): Update the previous link in place. Keep simultaneous gains in separate slots. 建议
        void ShowPop(GaleArena.PetView pet, Vector3 at, string words, Color color, float size, bool friend = false,
            float delay = 0, int link = 0, int value = 0)
        {
            // 12-13 (QW, owner feedback): Never sample a moving camera for the card counter. 建议
            var p = pops[0]; var start = link > 0 ? Vector2.zero : HudPoint(at);
            foreach (var other in pops)
            {
                if (other.label.gameObject.activeSelf && ((link > 0 && other.link > 0) ||
                    (words == FriendTitle && other.pet == pet && other.link == 0))) { p = other; break; }
                if (!other.label.gameObject.activeSelf || (p.label.gameObject.activeSelf && other.born < p.born)) p = other;
            }
            p.link = link;
            p.cheering = words == FriendTitle;
            p.pet = pet; p.side = start.x < 0 ? -1 : 1;
            // 12-13 (QW, owner feedback): Only world numbers need a side lane or a stagger. 建议
            if (value > 0) p.side = start.x > feedbackLayer.rect.xMax - 360 ? -1 : 1;
            if (link == 0)
            {
                p.start = start + (p.cheering ? Vector2.up * 66 : new Vector2(p.side * 78, 55));
                foreach (var other in pops)
                    if (other != p && other.label.gameObject.activeSelf && (other.start - p.start).sqrMagnitude < 145 * 145)
                        p.start.x += p.side * 135;
            }
            // 12-13 (QW, owner feedback): Reuse TMP numeric buffers. Cap growth before the counter reaches the side controls. 建议
            p.top = p.start.y; p.born = arena.fx.Beat + delay; p.friend = friend;
            float font = size >= 4 ? FsTitle : FsHeading;
            p.peak = 1.23f;
            if (link > 0)
            {
                p.label.SetText("连携 ×{0}", (float)link);
                font = Mathf.Min(46, 30 + 3 * link);
                p.peak = Mathf.Min(1.42f, 1.20f + .04f * link);
            }
            else if (value > 0)
            {
                p.label.SetText(words, (float)value);
                font = size;
                p.peak = Mathf.Lerp(1.14f, 1.40f, Mathf.InverseLerp(28, 44, size));
            }
            else p.label.text = words;
            p.label.color = color;
            p.label.fontSizeMax = font * TextScale;
            p.margin = Mathf.Max(185, 3.2f * p.label.fontSizeMax * p.peak);
            p.label.gameObject.SetActive(true);
            FloatPop(p);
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
            // 12-13 (QW, owner feedback): Keep the growing counter centred above the actual card inside FitSafe,
            // including its taller accessibility layout. Reuse the scale pulse but skip world drift. 建议
            Vector2 pos;
            if (p.link > 0)
            {
                var card = meCard.rect;
                pos = feedbackLayer.InverseTransformPoint(meCard.TransformPoint(new Vector3(card.center.x, card.yMax, 0)));
                pos.y = Mathf.Clamp(pos.y + 64, box.yMin + 64, box.yMax - 64);
                p.start = pos;
            }
            else
            {
                pos = p.start + new Vector2(p.cheering ? 0 : p.side * 70, 82) * rise;
                if (p.pet != null && p.pet.jelly && p.pet.holder.gameObject.activeSelf)
                    p.top = Mathf.Max(p.top, HudPoint(p.pet.Head).y + 45);
                pos.y = Mathf.Max(pos.y, p.top);
                float cap = box.yMax - 203;
                pos.x += p.side * (Mathf.SmoothStep(0, 108, (pos.y - cap + 88) / 88) + Mathf.Max(0, pos.y - cap));
                pos.y = Mathf.Min(pos.y, cap);
            }
            // 12-13 (QW, owner feedback): Reserve space for the largest digit run, including accessibility text.
            pos.x = Mathf.Clamp(pos.x, box.xMin + p.margin, box.xMax - p.margin);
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

        // 12-12 (QR, review round 9): Wait on the existing visual cue without allocating another enumerator per hit. 建议
        bool HeartsFlying()
        {
            foreach (var f in flights) if (f.icon.gameObject.activeSelf) return true;
            return false;
        }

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

        // ---------- the wild pet's turn ----------
        IEnumerator WildTurn()
        {
            phase = "wild";
            yield return Wait(.22f);   // 12-13 (QT, F4c pacing): .35 -> .22, the hand-over no longer drags 建议
            var acts = Gale.WildActs(g);
            foreach (var a in acts)
            {
                int idx = Mathf.Max(0, g.foes.IndexOf(a.foe));
                var fv = foeViews[Mathf.Clamp(idx, 0, foeViews.Count - 1)];
                switch (a.act)
                {
                    case "sit" when g.Boss:
                        // 12-12 (QR, review round 9): The guardian's recorded sit action plays its authored fog cast. 建议
                        GaleArena.Act(fv, "attack"); arena.fx.Cast(fv);
                        arena.PlacePets(cam);
                        // 12-13 (QW, owner feedback): End the cast with the repainted fog at either speed. 建议
                        yield return Wait(1.2f);
                        GaleArena.BackToMove(fv);
                        break;
                    // 12-13 (QX, battle 2.0): Daze consumes an action without consuming a countdown step. 建议
                    case "dazed":
                        Say($"{a.foe.mon.name}晕乎乎的，跳过这回合");
                        GaleArena.Dizzy(fv, 1.1f);
                        yield return Wait(.66f);
                        fv.revealedDaze = false;
                        break;
                    case "ready":
                        Say($"{a.foe.mon.name}准备冲撞，破雾能让它停下");
                        yield return Wait(.35f);
                        break;
                    case "charge":
                        Say($"野生{a.foe.mon.name}扑过来了！");
                        // 12-04 (WP-2C): a later charge may already have changed the active pet.
                        GaleArena.Face(fv, a.shot.others[a.target][0] - a.from, true); GaleArena.Act(fv, "attack");
                        yield return Wait(.35f);
                        GaleArena.BackToMove(fv);
                        yield return Replay(a.shot, fv, teamViews, false);
                        break;
                    case "hop":
                        Say($"{a.foe.mon.name}有点害怕，跳开了");
                        // 12-12 (QR, review round 9): A shy hop lifts a little leaf scatter, without a charge flash. 建议
                        arena.fx.Scatter(Brush.Leaf, fv.jelly.position, 5, .25f, 1.22f, Color.white);
                        yield return Hop(fv, a.from, a.to);
                        break;
                    case "run":
                        Say($"{a.foe.mon.name}吓跑了……下次悄悄靠近试试");
                        // 12-13 (QX, battle 2.0): Remove any remaining shell with its owner.
                        arena.fx.ShellShow(fv, 0, a.foe.shellMax);
                        intentWords[idx].transform.parent.gameObject.SetActive(false);
                        arena.HideCalmRing(fv);
                        // 12-12 (QR, review round 9): A fleeing pet leaves a fading puff rather than an attack marker. 建议
                        arena.fx.Scatter(Brush.Puff, fv.jelly.position, 5, .39f, .93f, Color.white);
                        yield return HopOff(fv, a.from, (a.from - arena.F(teamViews[a.target].holder.position)).Norm);
                        break;
                    case "wait":
                        // 12-12 (QQ, Antigravity round 8 #8): 等待动作的音符也从脸旁移开。
                        ShowPetText(fv, .3f, "♪", new Color(1, .75f, .8f), 4f);
                        GaleArena.Act(fv, "eat");
                        Say($"{a.foe.mon.name}好像不那么怕你了");
                        yield return Wait(.6f);
                        GaleArena.BackToMove(fv);
                        break;
                }
                if (a.tired)
                {
                    var tired = teamViews[a.target];
                    GaleArena.Act(tired, "faint");
                    Say(a.swapped ? $"伙伴玩累了，接下来看{a.swapName}的" : $"{g.b.me.mons[a.target].name}玩累了，休息一下");
                    yield return Wait(.6f);
                    tired.holder.gameObject.SetActive(false);
                    if (a.swapped) GameAudio.Play("send");
                }
            }
            FocusFirstActive();
            Refresh();
            if (g.b.over != null) { if (g.b.over == "lose") Say("伙伴们都玩累了"); End(); yield break; }
            if (Gale.AllCalm(g)) { BeginCircle(); yield break; }
            arena.SetWind(g.field.wind); PointWindArrow();
            yield return Wait(.15f);   // 12-13 (QT, F4c pacing): .25 -> .15 back to aiming 建议
            phase = "aim";
            Refresh();
            // 12-05 (WP-2C): wait for the button so the wild turn cannot overwrite the first full-gauge hint.
            if (!sawFullBond && g.bond == Gale.BondMax) { sawFullBond = true; Say("羁绊满了！点「风轨」，用手指画出伙伴的路线"); }
            else Say(TipLine());
        }

        string TipLine()
        {
            if (g.Boss) return g.fog.Count > 0 ? "穿过金色灯光或光点，再用发亮的伙伴撞散雾团" : "雾散了，风在帮你";
            if (g.turn >= 2 && !usedCombo && g.team.Any(p => p != g.me && p.r > 0))
                return "小窍门：撞一下队友，它会滑出去帮你撞野生宠物（连携 ×1.25）";
            if (g.note == "restless") return $"{g.Foe.mon.name}有点想逃了，快让它安心";
            if (g.turn >= 1 && !usedWind) return "小窍门：顺着风弹（看草往哪边倒），安心涨得多";
            if (g.turn >= 2 && !usedBank) return "小窍门：先撞石头或石边再撞它，反弹越多安心越多";
            if (g.orbs.Count > 0 && !usedOrb) return "小窍门：穿过石头边的光点，下一下更安心";
            // 12-13 (QX, battle 2.0): The bubble counts turns. Explain the two different actions the player can take in response.
            if (g.Foe.temper == "bold" && g.Foe.calm < Gale.CalmFriendly && g.Foe.countdown == 1)
                return g.Foe.shell > 0 ? "沿虚线冲撞前，先破雾让它晕一回合" : "避开虚线，开罐蹭蹭让它安心";
            return "风向变了，看看草再弹";
        }

        IEnumerator Hop(GaleArena.PetView v, GV from, GV to)
        {
            GaleArena.Act(v, "happy");
            for (float t = 0; t < .5f; t += Time.deltaTime * Speed)
            {
                float k = t / .5f; var p = from + (to - from) * k;
                arena.Move(v, p, 3, to - from); v.holder.position += Vector3.up * (Mathf.Sin(k * Mathf.PI) * .55f);
                // 12-12 (QR, review round 9): Project at the actual hop height when the coroutine moves after Update.
                arena.PlacePets(cam);
                yield return null;
            }
            arena.Move(v, to, 0, to - from); GaleArena.Rest(v); GaleArena.BackToMove(v);
            GaleArena.Bump(v, Vector3.zero, .22f);   // 12-06 (QB-3): lands soft and squishes
        }

        IEnumerator HopOff(GaleArena.PetView v, GV from, GV dir)
        {
            var to = from + dir * 4;
            // 12-13 (QW, owner feedback): A farewell hop follows the win slowdown as well as replay speed. 建议
            for (float t = 0; t < .8f; t += arena.fx.Delta)
            {
                float k = t / .8f; arena.Move(v, from + (to - from) * k, 5, dir);
                v.holder.position += Vector3.up * (Mathf.Abs(Mathf.Sin(k * Mathf.PI * 2)) * .4f);
                v.holder.localScale = Vector3.one * (1 - k);
                // 12-12 (QR, review round 9): Refresh the shrinking silhouette before this frame is sampled.
                arena.PlacePets(cam);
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
            if (g.Boss) { Say("它安心了！用手指围着雾林之主画一个圈"); GameAudio.Play("sparkle"); return; }
            bool net = Gale.NetFor(g) != null;
            int calmCount = g.foes.Count(f => !f.fled && f.Calm);
            Say(net ? (calmCount > 1 ? "全部安心了！用手指画圈选一只带回家，或点「让它回去」" : $"{g.Foe.mon.name}安心了！用手指画个圈把它圈住，带它回家")
                : "没有捕宠网了：让它自己回家吧（网在「制作」里用草编）");
            GameAudio.Play("sparkle");
        }

        void CircleInput()
        {
            var ptr = UnityEngine.InputSystem.Pointer.current; if (ptr == null) return;
            var pos = ptr.position.ReadValue();
            // 12-12 (QR, review round 9): Check the bag on touch-down. CloseCircle still validates the entire gesture and the selected net. 建议
            if (ptr.press.wasPressedThisFrame && !OverButton(pos))
            {
                if (!g.Boss && Gale.NetFor(g) == null) return;
                dragging = true; stroke.Clear(); ClearStroke();
            }
            if (!dragging) return;
            if (stroke.Count == 0 || (stroke[stroke.Count - 1] - new GV(pos.x, pos.y)).Len > Screen.height * .012f) { stroke.Add(new GV(pos.x, pos.y)); StrokeDot(pos); }
            if (ptr.press.wasReleasedThisFrame || !ptr.press.isPressed)
            {
                dragging = false;
                if (!TryCircle(stroke)) { Say("再画圆一点，把它整个圈住"); ClearStroke(); }
            }
        }

        // public so the tests can draw the circle: screen points of a stroke
        public bool TryCircle(IList<GV> pts)
        {
            if (phase != "circle" || g.b.over != null) return false;
            for (int i = 0; i < g.foes.Count && i < foeViews.Count; i++)
            {
                var foe = g.foes[i]; if (foe.fled || !foe.Calm) continue;
                var fv = foeViews[i];
                Vector2 c = cam.WorldToScreenPoint((fv.jelly ? fv.jelly.position : fv.holder.position) + Vector3.up * fv.height * .45f);   // QT F4c: the visible (separated) pet
                if (!Gale.CloseCircle(g, foe, pts, new GV(c.x, c.y), Screen.height * .045f)) continue;
                if (g.Boss)
                {
                    // 12-05 (WP-3B): closing the same gesture leaves the guardian at its lighthouse.
                    GameAudio.Play("happy"); End(); return true;
                }
                StartCoroutine(NetClose(fv, foe));
                return true;
            }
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
}
