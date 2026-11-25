// The in-game screen, built in code (landscape phone layout, 1920×1080 reference, safe area respected):
//   top left  — circular hand-painted minimap, compact day/clock & HP/hunger pill, frameless outlined quest tracker
//   top right — painted round menu badges (地图 任务 伙伴 制作 背包 更多) and clover pill
//   left 45 % — floating joystick (nearly invisible at rest, clear when touched)
//   bottom right — the hand-drawn action button with the verb of the spot you stand at (睡觉 / 浇水 / 出货 …)
//   panels — bag, crafting, seed stand, shipping box, storage, map, party, talk, report; open panels hide the HUD cleanly
using System;
using System.Collections.Generic;
using System.Linq;
using Lingmu.Game;
using Lingmu.Player;
using Lingmu.Rules;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using static Lingmu.UI.UiKit;

namespace Lingmu.UI
{
    public partial class GameUI : MonoBehaviour
    {
        public const float JoyZone = 0.45f;      // same split as OrbitCamera.dragZone
        const float JoyRadius = 110;

        GameSession session;
        PlayerMover mover;
        public Canvas canvas;
        RectTransform safe, hudRoot;
        RectTransform miniRoot, miniMe, miniGoal;
        RenderTexture miniRt, miniPaintRt;
        Camera miniCam;
        float nextMini;

        TextMeshProUGUI dayText, clockText, phaseText, goalText, cloverText, spotText, actionText;
        Image phaseIcon, actionIcon, joyBaseImg; Outline joyRing; string shownVerb = "?", shownSpot;
        RectTransform moreTray, spotChip, cloverIcon; CanvasGroup joyKnobGroup;
        float peekUntil, wiggleUntil; int lastClover = -1;
        Bar hpBar, hungerBar;
        RectTransform goalCard; GameObject partyDot;
        Button actionBtn;
        RectTransform joyBase, joyKnob; Vector2 joyRest;
        RectTransform toastRoot;
        readonly List<(RectTransform r, CanvasGroup g, float until)> toasts = new List<(RectTransform, CanvasGroup, float)>();

        RectTransform modal; Image dim;
        string openPanel; string selectedItem;
        Spot spot;

        int joyTouch = -1; bool joyMouse; Vector2 joyOrigin;

        void Start()
        {
            session = GameSession.I;
            mover = session.player ? session.player.GetComponent<PlayerMover>() : null;
            Build();
            session.Changed += RefreshHud;
            session.Toast += ShowToast;
            session.Hurt += HurtFlash;
            session.DayEnded += ShowReport;
            session.BattleStarted += ShowBattle;
            OrbitCamera.OverUi = OverUi;
            BuildGuide();
            RefreshHud();
        }

        void OnDestroy()
        {
            SetTalkBlur(false);
            if (ring) Destroy(ring.gameObject);
            if (miniCam) Destroy(miniCam.gameObject);
            if (miniRt) { miniRt.Release(); Destroy(miniRt); }
            if (miniPaintRt) { miniPaintRt.Release(); Destroy(miniPaintRt); }
            if (mapPhoto) { mapPhoto.Release(); Destroy(mapPhoto); }
            if (mapPainted) { mapPainted.Release(); Destroy(mapPainted); }
            if (session != null) { session.Changed -= RefreshHud; session.Toast -= ShowToast; session.Hurt -= HurtFlash; session.DayEnded -= ShowReport; session.BattleStarted -= ShowBattle; session.ItemGained -= FlyToBag; }
            if (OrbitCamera.OverUi == (Func<Vector2, bool>)OverUi) OrbitCamera.OverUi = null;
        }

        // ---------- building ----------
        void Build()
        {
            if (!FindAnyObjectByType<EventSystem>())
            {
                var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                es.transform.SetParent(transform, false);
            }
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 10;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight; scaler.matchWidthOrHeight = 1;
            gameObject.AddComponent<GraphicRaycaster>();
            gameObject.layer = 5;

            safe = Rect("safe area", transform).Fill();
            ApplySafeArea();
            hudRoot = Rect("hud", safe).Fill();

            // ---- HUD v3 (owner ref 05_游戏内HUD.jpg): circular minimap top-left + compact clock/bars + frameless outlined quest ----
            miniRoot = Rect("minimap", hudRoot).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(28, -22), new Vector2(168, 168));
            var miniTap = miniRoot.gameObject.AddComponent<Image>(); miniTap.sprite = FlatCircle; miniTap.color = new Color(1, 1, 1, 0.01f);
            var miniBtn = miniRoot.gameObject.AddComponent<Button>(); miniBtn.transition = Selectable.Transition.None;
            miniBtn.onClick.AddListener(() => { GameAudio.Play("click", 0.8f); Open("map"); });
            miniRoot.gameObject.AddComponent<UiPress>();
            var miniMask = Panel(miniRoot, "mask", Color.white, FlatCircle, false).rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(138, 138));
            miniMask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            miniRt = new RenderTexture(192, 192, 16) { name = "minimap rt" };
            var miniRaw = Rect("photo", miniMask).Fill().gameObject.AddComponent<RawImage>(); miniRaw.texture = miniRt; miniRaw.raycastTarget = false;
            if (Resources.Load<Material>("Materials/MapPaint")) { miniPaintRt = new RenderTexture(192, 192, 0) { name = "minimap paint" }; miniRaw.texture = miniPaintRt; }
            var bezelSp = FrameArt("minimap_ring");
            if (bezelSp)
            {
                var bz = Rect("ring", miniRoot).Fill().gameObject.AddComponent<Image>();
                bz.sprite = bezelSp; bz.preserveAspect = true; bz.raycastTarget = false;
            }
            else Panel(miniRoot, "ring", WoodMid, Circle, false).rectTransform.Fill();
            miniGoal = Rect("mini goal", miniRoot).Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(28, 28));
            KitImage(miniGoal, "quest_mark", 28).rectTransform.Fill();
            miniGoal.gameObject.SetActive(false);
            miniMe = Rect("mini me", miniRoot).Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(28, 28));
            var meAr = miniMe.gameObject.AddComponent<Image>(); meAr.sprite = UiKit.Pointer; meAr.color = Yellow; meAr.raycastTarget = false;
            var nTag = Panel(miniRoot, "north", WoodDark, Circle, false).rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, -6), new Vector2(28, 28));
            var nLbl = Label(nTag, "N", FsMin, Cream, true); nLbl.enableAutoSizing = true; nLbl.fontSizeMin = 16; nLbl.fontSizeMax = 20; nLbl.rectTransform.Fill();

            // compact status pill & slim dual bars beside the minimap
            var card = Panel(hudRoot, "status", new Color(0.99f, 0.965f, 0.91f, 0.82f), RoundSmall, true, false).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(208, -28), new Vector2(320, 108));
            card.gameObject.AddComponent<Button>().onClick.AddListener(() => { peekUntil = Time.unscaledTime + 3; UpdateBarLabels(); });
            phaseIcon = KitImage(card, "sun", 34); phaseIcon.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(12, -12), new Vector2(34, 34));
            clockText = Label(card, "", 34, WoodDark, true, TextAlignmentOptions.Left); clockText.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(52, -8), new Vector2(106, 44));
            dayText = Label(card, "", FsMin, Ink, true, TextAlignmentOptions.Left); dayText.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(160, -12), new Vector2(92, 38));
            var chip = Panel(card, "phase", Picked, RoundSmall, false).rectTransform.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-10, -11), new Vector2(68, 36));
            phaseText = Label(chip, "", FsMin, WoodDark, true); phaseText.rectTransform.Fill();
            var heart = KitImage(card, "heart", 32); heart.rectTransform.Place(Vector2.zero, Vector2.zero, new Vector2(12, 13), new Vector2(32, 32));
            hpBar = MakeBar(card, "hp", Red); hpBar.root.Place(Vector2.zero, Vector2.zero, new Vector2(48, 16), new Vector2(106, 24));
            var food = Rect("food", card).Place(Vector2.zero, Vector2.zero, new Vector2(162, 11), new Vector2(36, 36)).gameObject.AddComponent<Image>(); food.sprite = Icon("item_berry"); food.preserveAspect = true; food.raycastTarget = false; food.enabled = food.sprite;
            hungerBar = MakeBar(card, "hunger", Orange); hungerBar.root.Place(Vector2.zero, Vector2.zero, new Vector2(202, 16), new Vector2(106, 24));

            // today's goal: frameless outlined text floating lightly under the minimap (keeps exact name "goal" for tests)
            goalCard = Panel(hudRoot, "goal", new Color(0.18f, 0.12f, 0.07f, 0.18f), FlatSmall, false, false).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(28, -200), new Vector2(496, 74));
            var mark = KitImage(goalCard, "quest_mark", 46); mark.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(10, 0), new Vector2(46, 46));
            goalText = Label(goalCard, "", FsSub, Hex("fffaf0"), true, TextAlignmentOptions.Left); goalText.rectTransform.Fill(); goalText.rectTransform.offsetMin = new Vector2(mark.enabled ? 64 : 14, 6); goalText.rectTransform.offsetMax = new Vector2(-12, -6);
            goalText.lineSpacing = -10; goalText.overflowMode = TextOverflowModes.Ellipsis;
            goalText.outlineWidth = 0.28f; goalText.outlineColor = new Color32(68, 46, 32, 245);

            // top right: small round painted badges with captions over the scene (地图 任务 伙伴 制作 背包 更多)
            const float CellW = 98, CellH = 116;
            var tray = Panel(hudRoot, "menu", new Color(1, 1, 1, 0), FlatRound, false, false).rectTransform.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-28, -24), new Vector2(CellW * 6 + 20, CellH + 10));
            MenuCell(tray, "hud_map", "地图", () => Open("map"), 0);
            MenuCell(tray, "hud_quest", "任务", () => Open("daily"), 1);
            var pets = MenuCell(tray, "hud_pets", "伙伴", () => OpenParty("care"), 2);
            partyDot = Panel(pets, "dot", Red, Circle, false).rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(28, -10), new Vector2(26, 26)).gameObject;
            UiMotion.Pulse(partyDot.transform, 0.12f, 1.1f);
            MenuCell(tray, "hud_craft", "制作", () => Open("craft"), 3);
            bagCell = MenuCell(tray, "hud_bag", "背包", () => Open("bag"), 4);
            MenuCell(tray, "hud_more", "更多", () => { moreTray.gameObject.SetActive(!moreTray.gameObject.activeSelf); if (moreTray.gameObject.activeSelf) UiMotion.PopIn(moreTray); }, 5);
            moreTray = Framed(hudRoot, "more", true).rectTransform.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-28, -24 - CellH - 18), new Vector2(CellW * 2 + 28, CellH + 20));
            MenuCell(moreTray, "hud_dex", "图鉴", () => Open("dex"), 0);
            MenuCell(moreTray, "hud_settings", "设置", () => Open("settings"), 1);
            moreTray.gameObject.SetActive(false);

            var clover = Panel(hudRoot, "clover", new Color(0.99f, 0.965f, 0.91f, 0.82f), RoundSmall, true, false).rectTransform.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-28, -24 - CellH - 16), new Vector2(188, 54));
            cloverIcon = Clover(clover, 40).Place(new Vector2(0, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(30, 0), new Vector2(40, 40));
            cloverText = Label(clover, "", FsBody, WoodDark, true, TextAlignmentOptions.Right); cloverText.rectTransform.Fill(); cloverText.rectTransform.offsetMin = new Vector2(54, 0); cloverText.rectTransform.offsetMax = new Vector2(-18, 0);
            moreTray.SetAsLastSibling();

            // joystick: nearly invisible when idle, clear while used
            joyRest = new Vector2(228, 216);
            var jb = Panel(hudRoot, "joystick", new Color(1, 1, 1, 0.05f), Circle, false); joyBaseImg = jb;
            joyBase = jb.rectTransform.Place(Vector2.zero, new Vector2(0.5f, 0.5f), joyRest, new Vector2(JoyRadius * 2 + 16, JoyRadius * 2 + 16));
            joyRing = joyBase.gameObject.AddComponent<Outline>(); joyRing.effectColor = new Color(0.38f, 0.29f, 0.21f, 0.10f); joyRing.effectDistance = new Vector2(2, -2);
            joyKnob = Panel(joyBase, "knob", Cream, Circle, false, false).rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(84, 84));
            joyKnobGroup = joyKnob.gameObject.AddComponent<CanvasGroup>(); joyKnobGroup.alpha = 0.20f;

            // action button
            actionBtn = Button(hudRoot, "互动", Yellow, WoodDark, FsBody, DoAction, Circle);
            ((RectTransform)actionBtn.transform).Place(new Vector2(1, 0), new Vector2(0.5f, 0.5f), new Vector2(-188, 178), new Vector2(192, 192));
            { var ai = actionBtn.GetComponent<Image>(); var rb = FrameArt("round_button"); if (rb) { ai.sprite = rb; ai.type = Image.Type.Simple; ai.color = Color.white; ai.preserveAspect = true; } }
            actionText = actionBtn.GetComponentInChildren<TextMeshProUGUI>();
            actionIcon = KitImage(actionBtn.transform, "act_pick", 90); actionIcon.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 24), new Vector2(90, 90));
            UiMotion.Bob(actionIcon, 4, 0.9f);
            spotChip = SubPanel(hudRoot, "spot", Color.white, false, true).rectTransform.Place(new Vector2(1, 0), new Vector2(1, 0), new Vector2(-44, 290), new Vector2(520, 56));
            spotText = Label(spotChip, "", FsMin, Ink, true); spotText.rectTransform.Fill(); spotText.rectTransform.offsetMin = new Vector2(20, 4); spotText.rectTransform.offsetMax = new Vector2(-20, -4);
            spotText.textWrappingMode = TextWrappingModes.NoWrap; spotText.overflowMode = TextOverflowModes.Ellipsis;

            // modal layer
            modal = Rect("modal", transform).Fill();
            dim = modal.gameObject.AddComponent<Image>(); dim.color = new Color(0.16f, 0.11f, 0.07f, 0.24f);
            modal.gameObject.SetActive(false);
            battleView = BattleView.Create(transform);
            battleView.Closed = () => { openPanel = null; SetHud(true); RefreshHud(); };

            toastRoot = Rect("toasts", transform).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-30, -28), new Vector2(620, 400));
            var vl = toastRoot.gameObject.AddComponent<VerticalLayoutGroup>(); vl.spacing = 10; vl.childAlignment = TextAnchor.UpperCenter; vl.childControlHeight = true; vl.childControlWidth = false; vl.childForceExpandHeight = false;
        }

        void ApplySafeArea()
        {
            var a = Screen.safeArea; float w = Mathf.Max(1, Screen.width), h = Mathf.Max(1, Screen.height);
            safe.anchorMin = new Vector2(a.xMin / w, a.yMin / h); safe.anchorMax = new Vector2(a.xMax / w, a.yMax / h);
            safe.offsetMin = safe.offsetMax = Vector2.zero;
        }

        // ---------- every frame ----------
        float nextHud;
        void Update()
        {
            ReadJoystick();
            ReadKeys();
            if (openPanel == null)
            {
                spot = session.CurrentSpot();
                actionBtn.interactable = spot != null && spot.verb != "等待";
                ShowVerb(spot?.verb ?? "互动");
                ShowSpot(spot?.label);
                UpdateMinimapPins();
                if (Time.unscaledTime >= nextMini) { nextMini = Time.unscaledTime + 0.25f; RenderMinimap(); }
            }
            if (Time.unscaledTime >= nextHud) { nextHud = Time.unscaledTime + 0.2f; RefreshClock(); UpdateBarLabels(); RefreshGoal(); CheckFog(); }
            UpdateGuide();
            UpdateFlying();
            if (cloverIcon) cloverIcon.localRotation = Quaternion.Euler(0, 0, Time.unscaledTime < wiggleUntil ? Mathf.Sin((wiggleUntil - Time.unscaledTime) / 0.35f * Mathf.PI * 3) * 6 : 0);
            for (int i = toasts.Count - 1; i >= 0; i--)
            {
                var (r, g, until) = toasts[i];
                float left = until - Time.unscaledTime;
                g.alpha = Mathf.Clamp01(left / 0.4f);
                if (left <= 0) { Destroy(r.gameObject); toasts.RemoveAt(i); }
            }
        }

        bool OverUi(Vector2 screen)
        {
            if (!EventSystem.current) return false;
            var data = new PointerEventData(EventSystem.current) { position = screen };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(data, hits);
            return hits.Count > 0;
        }

        void ReadJoystick()
        {
            Vector2 stick = Vector2.zero; bool active = false; Vector2 pos = default;
            if (openPanel == null)
            {
                var ts = Touchscreen.current;
                if (ts != null)
                    foreach (var t in ts.touches)
                    {
                        int id = t.touchId.ReadValue();
                        if (!t.press.isPressed) { if (id == joyTouch) joyTouch = -1; continue; }
                        var start = t.startPosition.ReadValue();
                        if (joyTouch == -1 && t.press.wasPressedThisFrame && start.x < Screen.width * JoyZone && !OverUi(start)) { joyTouch = id; joyOrigin = start; }
                        if (id == joyTouch) { active = true; pos = t.position.ReadValue(); }
                    }
                var m = Mouse.current;
                if (!active && m != null)
                {
                    var mp = m.position.ReadValue();
                    if (m.leftButton.wasPressedThisFrame && mp.x < Screen.width * JoyZone && !OverUi(mp)) { joyMouse = true; joyOrigin = mp; }
                    if (!m.leftButton.isPressed) joyMouse = false;
                    if (joyMouse) { active = true; pos = mp; }
                }
            }
            else { joyTouch = -1; joyMouse = false; }
            float scale = canvas.scaleFactor > 0 ? canvas.scaleFactor : 1;
            if (active)
            {
                var d = (pos - joyOrigin) / scale;
                stick = Vector2.ClampMagnitude(d / JoyRadius, 1);
                joyBase.anchoredPosition = (joyOrigin - Screen.safeArea.min) / scale;
                joyKnob.anchoredPosition = stick * JoyRadius;
            }
            else { joyBase.anchoredPosition = joyRest; joyKnob.anchoredPosition = Vector2.zero; }
            joyBaseImg.color = new Color(1, 1, 1, active ? 0.28f : 0.05f);
            if (joyRing) joyRing.effectColor = new Color(0.38f, 0.29f, 0.21f, active ? 0.42f : 0.10f);
            joyKnobGroup.alpha = active ? 0.95f : 0.20f;
            PlayerMover.Stick = stick;
        }

        void RenderMinimap()
        {
            if (!session.player || !miniRt) return;
            if (!miniCam)
            {
                var cg = new GameObject("minimap camera");
                miniCam = cg.AddComponent<Camera>();
                miniCam.enabled = false; miniCam.orthographic = true; miniCam.orthographicSize = 11f; miniCam.aspect = 1f;
                miniCam.nearClipPlane = 1f; miniCam.farClipPlane = 180f;
                miniCam.clearFlags = CameraClearFlags.SolidColor; miniCam.backgroundColor = Hex("a9d8e8");
                miniCam.cullingMask = ~(1 << 5) & ~(1 << PetStage.Layer);
            }
            var p = session.player.position;
            miniCam.transform.SetPositionAndRotation(new Vector3(p.x, 60f, p.z), Quaternion.Euler(90, 0, 0));
            bool fog = RenderSettings.fog; RenderSettings.fog = false;
            miniCam.targetTexture = miniRt; miniCam.Render(); miniCam.targetTexture = null;
            RenderSettings.fog = fog;
            var paint = Resources.Load<Material>("Materials/MapPaint");
            if (paint && miniPaintRt) Graphics.Blit(miniRt, miniPaintRt, paint);
        }

        void UpdateMinimapPins()
        {
            if (!session.player || !miniRoot) return;
            if (mover)
            {
                var f = mover.Facing;
                miniMe.localEulerAngles = new Vector3(0, 0, Mathf.Atan2(f.z, f.x) * Mathf.Rad2Deg);
            }
            if (goalAt.HasValue)
            {
                var d = new Vector2(goalAt.Value.x - session.player.position.x, goalAt.Value.z - session.player.position.z);
                miniGoal.gameObject.SetActive(d.sqrMagnitude > 1.5f);
                var px = d / 11f * 64f;
                if (px.magnitude > 56f) px = px.normalized * 56f;
                miniGoal.anchoredPosition = px;
            }
            else miniGoal.gameObject.SetActive(false);
        }

        void ReadKeys()
        {
            var k = Keyboard.current;
            if (k == null) return;
            if (openPanel != null) { if (k.escapeKey.wasPressedThisFrame) Close(); return; }
            if (k.eKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame) DoAction();
            if (k.bKey.wasPressedThisFrame) Open("bag");
            if (k.cKey.wasPressedThisFrame && !k.zKey.isPressed) Open("craft");
            if (k.mKey.wasPressedThisFrame) Open("map");
        }

        void DoAction()
        {
            if (openPanel != null || spot == null) return;
            var panel = session.Act(spot);
            if (panel == null || session.Area == null) return;
            if (panel.StartsWith("talk:")) OpenNpc(panel.Substring(5)); else Open(panel);
        }

        // ---------- HUD ----------
        void RefreshClock()
        {
            var s = session.S;
            dayText.text = $"第 {s.day} 天";
            clockText.text = GameTime.Format(s.clock);
            var phase = GameTime.PhaseAt(s.clock);
            phaseText.text = GameTime.PhaseNames[phase];
            var ps = Kit(phase == "night" ? "moon" : "sun"); if (ps && phaseIcon.sprite != ps) phaseIcon.sprite = ps;
        }

        RectTransform MenuCell(RectTransform tray, string icon, string caption, Action act, int i)
        {
            var cell = Panel(tray, "button " + caption, new Color(1, 1, 1, 0), FlatRound, true).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(10 + i * 98, -6), new Vector2(98, 116));
            var b = cell.gameObject.AddComponent<Button>(); b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() => GameAudio.Play("click", 0.8f));
            b.onClick.AddListener(() => act());
            cell.gameObject.AddComponent<UiPress>();
            var disc = Panel(cell, "disc", HudGlass, FlatCircle, false).rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -4), new Vector2(78, 78));
            { var di = disc.GetComponent<Image>(); var rb = FrameArt("round_button"); if (rb) { di.sprite = rb; di.type = Image.Type.Simple; di.color = Color.white; } }
            var img = KitImage(disc, icon, 52); img.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(52, 52));
            var c = Label(cell, caption, FsMin, Hex("fffaf0"), true); c.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 2), new Vector2(98, 34));
            c.outlineWidth = 0.28f; c.outlineColor = new Color32(82, 56, 38, 245);
            return cell;
        }

        void ShowSpot(string label)
        {
            if (label == shownSpot) return;
            shownSpot = label;
            spotChip.gameObject.SetActive(!string.IsNullOrEmpty(label));
            if (string.IsNullOrEmpty(label)) return;
            int dot = label.IndexOf(" · 点互动");
            if (dot > 0) label = label.Substring(0, dot);
            spotText.text = label;
            spotChip.sizeDelta = new Vector2(Mathf.Min(520, spotText.GetPreferredValues(label).x + 48), 56);
            UiMotion.PopIn(spotChip);
        }

        void UpdateBarLabels()
        {
            var p = session.S.player; bool peek = Time.unscaledTime < peekUntil;
            hpBar.value.enabled = peek || p.hp < p.hpMax * 0.25f;
            hungerBar.value.enabled = peek || p.hunger < p.hungerMax * 0.25f;
        }

        void ShowVerb(string verb)
        {
            if (verb == shownVerb) return;
            shownVerb = verb;
            actionText.text = verb;
            var ic = Kit(ActionIcon(verb));
            actionIcon.sprite = ic; actionIcon.enabled = ic;
            var r = actionText.rectTransform;
            if (ic) { r.offsetMin = new Vector2(10, 20); r.offsetMax = new Vector2(-10, -120); actionText.fontSize = FsBody - 2; }
            else { r.offsetMin = new Vector2(6, 10); r.offsetMax = new Vector2(-6, -6); actionText.fontSize = FsBody + 8; }
        }

        void RefreshHud()
        {
            var s = session.S;
            RefreshClock();
            SetBar(hpBar, s.player.hp / (float)s.player.hpMax, $"{s.player.hp}/{s.player.hpMax}");
            SetBar(hungerBar, s.player.hunger / (float)s.player.hungerMax, $"{s.player.hunger}/{s.player.hungerMax}");
            cloverText.text = s.clover.ToString();
            if (lastClover >= 0 && s.clover > lastClover) wiggleUntil = Time.unscaledTime + 0.35f;
            lastClover = s.clover;
            UpdateBarLabels();
            partyDot.SetActive(s.pets.Any(p => Attention(s, p)));
            RefreshGoal();
            if (openPanel != null && openPanel != "report" && openPanel != "battle") Fill(openPanel);
        }

        void ShowToast(string text)
        {
            toastRoot.SetAsLastSibling();
            var bg = SubPanel(toastRoot, "toast", Color.white, false, true);
            var t = Label(bg.transform, text, FsSub, Ink); t.rectTransform.Fill(); t.margin = new Vector4(26, 10, 26, 10);
            var fit = bg.gameObject.AddComponent<LayoutElement>();
            t.ForceMeshUpdate();
            float w = Mathf.Min(620, t.preferredWidth + 60);
            bg.rectTransform.sizeDelta = new Vector2(w, 0);
            fit.preferredHeight = Mathf.Max(60, t.GetPreferredValues(text, w - 52, 0).y + 22); fit.preferredWidth = w;
            var g = bg.gameObject.AddComponent<CanvasGroup>();
            toasts.Add((bg.rectTransform, g, Time.unscaledTime + 3.2f));
            while (toasts.Count > 4) { Destroy(toasts[0].r.gameObject); toasts.RemoveAt(0); }
        }

        // ---------- panels ----------
        RectTransform box;

        public void Open(string panel)
        {
            if ((openPanel == "report" || openPanel == "battle") && panel != openPanel) return;
            if (openPanel == null) GameAudio.Play("open", 0.7f);
            moreTray.gameObject.SetActive(false);
            if (panel != openPanel)
            {
                itemTab = "all"; qty = 1; selectedShop = selectedShip = null; scrollAt.Clear();
                if (panel == "bag") selectedItem = session.S.inventory.FirstOrDefault()?.id;
            }
            openPanel = panel;
            modal.gameObject.SetActive(true);
            session.PauseFor("menu");
            if (mover) mover.enabled = false;
            PlayerMover.Stick = Vector2.zero;
            Fill(panel);
        }

        public void Close()
        {
            if (openPanel == "battle") return;
            if (session.Area is HouseArea ha) ha.HighlightPlaced(-1);
            OrbitCamera.Close = false;
            SetTalkBlur(false);
            poppedFor = null;
            SetHud(true);
            if (openPanel == "report") { openPanel = null; modal.gameObject.SetActive(false); session.StartNewDay(); if (mover) mover.enabled = true; return; }
            openPanel = null;
            modal.gameObject.SetActive(false);
            session.ResumeFor("menu");
            if (mover) mover.enabled = true;
            GameAudio.Play("close", 0.6f);
        }

        Image hurt;
        void HurtFlash()
        {
            if (!hurt)
            {
                const int n = 64; var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[n * n];
                for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2 - 1, dy = (y + 0.5f) / n * 2 - 1, d = Mathf.Clamp01((Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) - 0.55f) / 0.45f);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(d * d * 255));
                }
                t.SetPixels32(px); t.Apply();
                hurt = Rect("hurt", canvas.transform).Fill().gameObject.AddComponent<Image>();
                hurt.sprite = Sprite.Create(t, new UnityEngine.Rect(0, 0, n, n), new Vector2(0.5f, 0.5f)); hurt.raycastTarget = false;
            }
            hurt.transform.SetAsLastSibling();
            StopCoroutine(nameof(HurtFade)); StartCoroutine(nameof(HurtFade));
        }

        System.Collections.IEnumerator HurtFade()
        {
            for (float t = 0; t < 0.5f; t += Time.unscaledDeltaTime) { hurt.color = new Color(0.9f, 0.18f, 0.12f, 0.55f * (1 - t / 0.5f)); yield return null; }
            hurt.color = Color.clear;
        }

        RectTransform NewBox(string title, Vector2 size)
        {
            if (box) Destroy(box.gameObject);
            dim.color = new Color(0.16f, 0.11f, 0.07f, 0.26f);
            box = Framed(modal, "panel").rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -10), size);
            Decorate(box);
            if (poppedFor != openPanel) { UiMotion.PopIn(box); poppedFor = openPanel; }
            RectTransform head;
            if (HeaderRibbon is Sprite rib)
            {
                var hi = Rect("title", box).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, 2), new Vector2(Mathf.Clamp(size.x * 0.38f, 420, 580), 86)).gameObject.AddComponent<Image>();
                hi.sprite = rib; hi.type = Image.Type.Sliced; hi.pixelsPerUnitMultiplier = 1.6f; hi.color = Color.white; hi.raycastTarget = false;
                var sh = hi.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0.25f, 0.17f, 0.1f, 0.18f); sh.effectDistance = new Vector2(0, -5);
                head = hi.rectTransform;
            }
            else head = Panel(box, "title", Yellow, null, false, true).rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, -6), new Vector2(Mathf.Min(520, size.x - 160), 76));
            var t = Label(head, title, FsTitle, WoodDark, true); t.rectTransform.Fill(); t.rectTransform.offsetMin = new Vector2(36, 4); t.rectTransform.offsetMax = new Vector2(-36, -4);
            if (openPanel != "report") ((RectTransform)CloseButton(box, Close).transform).Place(new Vector2(1, 1), new Vector2(0.5f, 0.5f), new Vector2(-16, -16), new Vector2(104, 104));
            return box;
        }

        public static void Decorate(RectTransform panel)
        {
            void Orn(string art, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
            {
                var sp = FrameArt(art); if (!sp) return;
                var im = Rect(art, panel).Place(anchor, pivot, pos, size).gameObject.AddComponent<Image>(); im.sprite = sp; im.preserveAspect = true; im.raycastTarget = false;
            }
            Orn("orn_vine", new Vector2(0, 1), new Vector2(0, 1), new Vector2(-18, 18), new Vector2(170, 180));
            Orn("orn_flowers", new Vector2(1, 0), new Vector2(1, 0), new Vector2(18, -16), new Vector2(150, 135));
        }

        void SetHud(bool on)
        {
            if (hudRoot) hudRoot.gameObject.SetActive(on);
            if (!on && ring) ring.gameObject.SetActive(false);
        }

        void Fill(string panel)
        {
            scrollPending.Clear();
            SetHud(false);
            if (!panel.StartsWith("npc:")) SetTalkBlur(false);
            switch (panel)
            {
                case "bag": FillBag(); break;
                case "craft": FillCraft(); break;
                case "seeds": FillStore("seeds"); break;
                case "ship": FillShip(); break;
                case "storage": FillStorage(); break;
                default: FillMore(panel); break;
            }
            ApplyScrolls();
        }

        RectTransform List(RectTransform b, float top = 100)
        {
            var view = Rect("list", b); view.Fill(); view.offsetMin = new Vector2(40, 36); view.offsetMax = new Vector2(-40, -top);
            view.gameObject.AddComponent<RectMask2D>();
            var content = Rect("content", view); content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1); content.pivot = new Vector2(0.5f, 1); content.offsetMin = content.offsetMax = Vector2.zero;
            var vl = content.gameObject.AddComponent<VerticalLayoutGroup>(); vl.spacing = 12; vl.childControlHeight = false; vl.childControlWidth = true; vl.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var sr = view.gameObject.AddComponent<ScrollRect>(); sr.content = content; sr.horizontal = false; sr.movementType = ScrollRect.MovementType.Clamped; sr.scrollSensitivity = 40;
            view.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0);
            return content;
        }

        void Row(RectTransform list, string icon, string name, string detail, string button, bool enabled, Action onClick)
        {
            var row = SubPanel(list, "row", Color.white, false).rectTransform; row.sizeDelta = new Vector2(0, 120);
            var img = Rect("icon", row).Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(18, 0), new Vector2(92, 92)).gameObject.AddComponent<Image>(); img.sprite = Icon(icon); img.preserveAspect = true; img.raycastTarget = false; img.enabled = img.sprite;
            var n = Label(row, name, FsBody, WoodDark, true, TextAlignmentOptions.Left); n.rectTransform.Fill(); n.rectTransform.offsetMin = new Vector2(130, 58); n.rectTransform.offsetMax = new Vector2(-250, -6);
            var d = Label(row, detail, FsMin, Ink, false, TextAlignmentOptions.Left); d.rectTransform.Fill(); d.rectTransform.offsetMin = new Vector2(130, 6); d.rectTransform.offsetMax = new Vector2(-250, -60);
            if (button == null) return;
            var b = Button(row, button, enabled ? Yellow : CreamDark, WoodDark, FsSub, onClick); b.interactable = enabled;
            ((RectTransform)b.transform).Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-16, 0), new Vector2(216, TouchMin));
        }

        static string Name(string id) => GameData.Item(id)?.name ?? id;
    }
}
