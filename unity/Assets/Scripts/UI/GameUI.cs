using System;
using System.Collections;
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
    [DefaultExecutionOrder(100)]
    public partial class GameUI : MonoBehaviour
    {
        public const float JoyZone = .45f;
        const float JoyRadius = 110, ToastLife = 2.5f;
        GameSession session;
        PlayerMover mover;
        OrbitCamera orbit;
        public Canvas canvas;
        RectTransform safe, hudRoot, miniRoot, miniMe, miniGoal, statusRt;
        RenderTexture miniRt, miniPaintRt;
        Camera miniCam;
        Material mapPaint;
        float nextMini, nextHud;
        TextMeshProUGUI dayText, clockText, phaseText, goalText, cloverText, actionText;
        RectTransform dreamChip;
        TextMeshProUGUI dreamText;
        Image phaseIcon, actionIcon, joyBaseImg;
        string shownVerb, shownKind, shownDetail;
        RectTransform actionHint;
        TextMeshProUGUI actionHintText;
        RectTransform moreTray, cloverIcon, goalCard;
        CanvasGroup joyKnobGroup;
        float peekUntil, wiggleUntil;
        int lastClover = -1;
        Bar hpBar, hungerBar;
        GameObject partyDot;
        Button actionBtn;
        // 12-12 (QR, review round 9): Keep an inset workspace separate from the edge-to-edge dimmer. 建议
        RectTransform joyBase, joyKnob, toastRoot, modal, modalSafe, box;
        // 12-12 (QR, review round 9): Space adjacent targets for a 320 dp landscape height. 建议
        const float MenuPitch = 152;
        Vector2 joyRest, joyOrigin;
        readonly List<(RectTransform r, CanvasGroup g, float until)> toasts = new List<(RectTransform, CanvasGroup, float)>();
        readonly List<RaycastResult> uiHits = new List<RaycastResult>();
        Image dim, hurt;
        string openPanel, selectedItem;
        Spot spot;
        int joyTouch = -1;
        static readonly int Lamplight = Shader.PropertyToID("_LingmuLamplight");
        bool joyMouse;
        UnityEngine.Rect lastSafe;
        Vector2Int lastScreen;

        void Start()
        {
            session = GameSession.I;
            mover = session.player ? session.player.GetComponent<PlayerMover>() : null;
            orbit = Camera.main ? Camera.main.GetComponent<OrbitCamera>() : null;
            Build();
            BuildGuide();
            BuildWorldLabels();
            // 11-28 review: a translucent cream tint keeps the interaction cue quiet against the ground.
            // 12-08 (QL, Antigravity round 6 #3: the cream read pure white on pale dirt and boards): a warm honey-gold 建议
            ring.color = Hex("f6cf78", .74f);
            session.Changed += RefreshHud; session.Toast += ShowToast; session.Hurt += HurtFlash;
            session.DayEnded += ShowReport; session.BattleStarted += ShowBattle;
            OrbitCamera.OverUi = OverUi;
            RefreshHud();
            // audit #01: the home HUD must be ready before it consumes the diary from the previous scene.
            if (GameSession.PendingReport != null)
            {
                session.PauseFor("report");
                ShowReport(GameSession.PendingReport);
                GameSession.PendingReport = null;
            }
        }

        static void ReleasePhoto(ref RenderTexture t)
        {
            if (t) { t.Release(); Destroy(t); }
            t = null;
        }

        void OnDestroy()
        {
            ReleaseEndingPrint();
            ReleaseWorldLabels();
            // 12-12 (QR, review round 9): The UI no longer owns a temporary camera blur volume. 建议
            OrbitCamera.Close = false;
            if (ring) Destroy(ring.gameObject);
            if (miniCam) Destroy(miniCam.gameObject);
            ReleasePhoto(ref miniRt); ReleasePhoto(ref miniPaintRt);
            ReleasePhoto(ref mapPhoto); ReleasePhoto(ref mapPainted);
            if (cloudMask) Destroy(cloudMask);
            if (mapCloudInk) Destroy(mapCloudInk);
            if (session != null)
            {
                session.Changed -= RefreshHud; session.Toast -= ShowToast; session.Hurt -= HurtFlash;
                session.DayEnded -= ShowReport; session.BattleStarted -= ShowBattle; session.ItemGained -= OnItemGained;
            }
            if (OrbitCamera.OverUi == (Func<Vector2, bool>)OverUi) OrbitCamera.OverUi = null;
            PlayerMover.Stick = Vector2.zero;
        }

        void Build()
        {
            if (!FindAnyObjectByType<EventSystem>())
                new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule)).transform.SetParent(transform, false);
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 10;
            var sc = gameObject.AddComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            sc.referenceResolution = new Vector2(1920, 1080); sc.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            gameObject.AddComponent<GraphicRaycaster>(); gameObject.layer = 5;
            safe = Rect("safe area", transform).Fill(); ApplySafeArea();
            hudRoot = Rect("hud", safe).Fill();

            miniRoot = Rect("minimap", hudRoot).TopL(28, 24, 160, 160);
            var miniTap = miniRoot.gameObject.AddComponent<Image>(); miniTap.sprite = FlatCircle; miniTap.color = WoodMid;
            KitClick(miniTap, () => Open("map"));
            var mask = Panel(miniRoot, "mask", Color.white, FlatCircle, false).rectTransform.Fill(7);
            mask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            mapPaint = Resources.Load<Material>("Materials/MapPaint");
            miniRt = new RenderTexture(192, 192, 24) { name = "minimap rt" };
            if (mapPaint) miniPaintRt = new RenderTexture(192, 192, 0) { name = "minimap paint" };
            var raw = Rect("photo", mask).Fill().gameObject.AddComponent<RawImage>();
            raw.texture = miniPaintRt ? miniPaintRt : miniRt; raw.raycastTarget = false;
            Panel(miniRoot, "ring", Color.white, MiniRing, false).rectTransform.Fill();
            miniGoal = Rect("mini goal", miniRoot).Middle(0, 0, 26, 26);
            KitImage(miniGoal, "quest_mark", 26).rectTransform.Fill(); miniGoal.gameObject.SetActive(false);
            miniMe = Panel(miniRoot, "mini me", Yellow, UiKit.Pointer, false).Middle(0, 0, 30, 30);
            var north = Panel(miniRoot, "north", WoodDark, FlatCircle, false).Dock(.5f, 1, .5f, .5f, 0, -3, 27, 27);
            var nl = Label(north, "N", FsMin, Cream, true); nl.enableAutoSizing = true; nl.fontSizeMin = 16; nl.fontSizeMax = 20; nl.rectTransform.Fill();

            // 12-12 (QR, review round 9): Give the clock and paired meters independent baselines and a common icon size. 建议
            var status = Panel(hudRoot, "status", Color.white, GoalWash, true).TopL(204, 24, 388, 116);
            statusRt = status;
            KitClick(status.GetComponent<Image>(), () => { peekUntil = Time.unscaledTime + 3; UpdateBarLabels(); });
            phaseIcon = KitImage(status, "sun", 34); phaseIcon.TopL(22, 14, 34, 34);
            clockText = Single(Label(status, "", FsBody, WoodDark, true, TextAlignmentOptions.Left)); clockText.TopL(62, 7, 108, 46);
            dayText = Single(Label(status, "", FsMin, Ink, true)); dayText.TopL(172, 7, 112, 46);
            Panel(status, "rule", Rule, FlatSmall, false).TopL(290, 18, 2, 24);
            phaseText = Single(Label(status, "", FsMin, Muted, true)); phaseText.TopL(296, 7, 72, 46);
            Panel(status, "row rule", Rule, FlatSmall, false).TopL(24, 56, 340, 2);
            KitImage(status, "heart", 34).TopL(22, 64, 34, 34);
            hpBar = MakeBar(status, "hp", Red); hpBar.root.TopL(62, 70, 120, 22);
            KitGlyph(status, "food", Icon("item_berry")).TopL(202, 64, 34, 34);
            hungerBar = MakeBar(status, "hunger", Orange); hungerBar.root.TopL(242, 70, 120, 22);
            foreach (var bar in new[] { hpBar, hungerBar })
            {
                var peek = Panel(bar.root, "reading", Color.white, DarkGlass, false).Dock(.5f, 0, .5f, 1, 0, -6, 128, 38);
                bar.value.rectTransform.SetParent(peek, false); bar.value.rectTransform.Fill(); bar.value.color = WoodDark;
            }
            // 12-05 (polish): stay under the clock when it slides left indoors, below the bar readings.
            // 12-12 (QR, review round 9): Clear the meter readings before the dream line. 建议
            dreamChip = Chip(status, "好梦", Cream, 238, 38).TopL(0, 142, 238, 38);
            dreamText = dreamChip.GetComponentInChildren<TextMeshProUGUI>(); dreamChip.gameObject.SetActive(false);

            // 12-12 (QR, review round 9): Separate the objective from the clock and give its marker a recognisable pastel anchor. 建议
            goalCard = Panel(hudRoot, "goal", Color.white, GoalWash, true).TopL(28, 220, 536, 88);
            Panel(goalCard, "marker wash", Picked, FlatCircle, false).TopL(22, 16, 48, 48);
            KitImage(goalCard, "quest_mark", 40).TopL(26, 20, 40, 40);
            goalText = Label(goalCard, "", FsSub, WoodDark, true, TextAlignmentOptions.Left);
            goalText.Pad(82, 12, 24, 4); goalText.lineSpacing = -5;
            // a guide line must never end in "…" (11-27 review): shrink a little and wrap to a second line first
            // (TMP's auto-size counts an ellipsis as "fits", so the overflow mode must be Overflow for it to shrink at all)
            goalText.overflowMode = TextOverflowModes.Overflow;
            goalText.textWrappingMode = TextWrappingModes.Normal; goalText.enableAutoSizing = true;
            // 12-12 (QR, review round 9): Allow two readable lines and reserve separate thumb targets across the menu. 建议
            goalText.fontSizeMax = FsSub * TextScale; goalText.fontSizeMin = FsMin;

            var tray = Rect("menu", hudRoot).TopR(10, 12, MenuPitch * 3, MenuPitch);
            MenuCell(tray, "hud_map", "地图", () => Open("map"), 0);
            bagCell = MenuCell(tray, "hud_bag", "背包", () => Open("bag"), 1);
            MenuCell(tray, "hud_more", "更多", () =>
            {
                // 12-12 (QR, review round 9): Reverse a quick retap cleanly and leave room under the captions for the balance. 建议
                if (moreTray.gameObject.activeSelf && moreTray.GetComponent<CanvasGroup>().blocksRaycasts)
                    UiMotion.PopOut(moreTray, moreTray);
                else { moreTray.gameObject.SetActive(true); UiMotion.PopIn(moreTray); }
            }, 2);
            var clover = Panel(hudRoot, "clover", Color.white, DarkGlass, false).TopR(28, 164, 184, 52);
            cloverIcon = Clover(clover, 36).TopL(14, 8, 36, 36);
            cloverText = Single(Label(clover, "", FsSub, WoodDark, true, TextAlignmentOptions.Right)); cloverText.Pad(54, 0, 18, 0);
            moreTray = Panel(hudRoot, "more", Color.white, PanelFrame).TopR(10, 228, MenuPitch * 5, MenuPitch);
            MenuCell(moreTray, "hud_quest", "任务", () => Open("daily"), 0);
            var pets = MenuCell(moreTray, "hud_pets", "伙伴", () => OpenParty("care"), 1);
            // 12-12 (QR, review round 9): Keep the reminder dot inside the tile. 建议
            partyDot = Panel(pets, "dot", Red, FlatCircle, false).TopR(22, 14, 20, 20).gameObject;
            MenuCell(moreTray, "hud_craft", "制作", () => Open("craft"), 2);
            MenuCell(moreTray, "hud_dex", "图鉴", () => Open("dex"), 3);
            MenuCell(moreTray, "hud_settings", "设置", () => Open("settings"), 4);
            moreTray.gameObject.SetActive(false);

            joyRest = new Vector2(224, 205);
            joyBaseImg = Panel(hudRoot, "joystick", new Color(1, 1, 1, .62f), JoyDisc, false);
            joyBase = joyBaseImg.Dock(0, 0, .5f, .5f, joyRest.x, joyRest.y, 232, 232);
            // 12-12 (QR, review round 9): Use a thin warm rim on the stick. 建议
            joyKnob = Panel(joyBase, "knob", Color.white, HudFrost, false).Middle(0, 0, 82, 82);
            joyKnobGroup = joyKnob.gameObject.AddComponent<CanvasGroup>();
            joyKnobGroup.alpha = .55f;

            // 12-12 (QR, review round 9): Match the action key rim to the stick and let the icon lead. 建议
            actionBtn = Button(hudRoot, "互动", Color.white, WoodDark, FsBody, ClickAction, HudFrost);
            actionHold = actionBtn.gameObject.AddComponent<HoldButton>(); actionHold.Down = OnActionDown;
            actionBtn.Dock(1, 0, .5f, .5f, -150, 145, 162, 162);
            actionText = actionBtn.GetComponentInChildren<TextMeshProUGUI>();
            // 12-12 (QR, review round 9): Lift the glyph off the action label. 建议
            actionIcon = KitImage(actionBtn.transform, "act_pick", 72); actionIcon.Middle(0, 23, 72, 72);

            actionHint = Panel(actionBtn.transform, "action detail", Cream, Capsule, false).Dock(1, 1, 1, 0, 12, 10, 220, 42);
            actionHintText = Single(Label(actionHint, "", FsMin, WoodDark, true)); actionHintText.Pad(14, 0, 14, 0);
            actionHint.gameObject.SetActive(false); actionBtn.gameObject.SetActive(false);

            modal = Rect("modal", transform).Fill();
            // 12-12 (QR, review round 9): Keep gameplay overlays on the usable part of notched screens. 建议
            modalSafe = Rect("panel safe area", modal);
            dim = modal.gameObject.AddComponent<Image>(); modal.gameObject.SetActive(false);
            battleView = BattleOutcomeView.Create(transform);
            battleView.Closed = () => { openPanel = null; SetHud(true); RefreshHud(); };
            galeView = GaleView.Create(transform);
            toastRoot = Rect("toasts", transform).Dock(.5f, 1, .5f, 1, 0, -22, 660, 112);
            ApplySafeArea();
        }

        void ApplySafeArea()
        {
            float w = Mathf.Max(1, Screen.width), h = Mathf.Max(1, Screen.height);
            lastScreen = new Vector2Int(Screen.width, Screen.height); lastSafe = Screen.safeArea;
            var a = lastSafe.width > 0 && lastSafe.height > 0 ? lastSafe : new UnityEngine.Rect(0, 0, w, h);
            safe.anchorMin = new Vector2(a.xMin / w, a.yMin / h); safe.anchorMax = new Vector2(a.xMax / w, a.yMax / h);
            safe.offsetMin = safe.offsetMax = Vector2.zero;
            // 12-12 (QR, review round 9): Re-fit open panels on inset and orientation changes. 建议
            if (modalSafe) FitSafe(modalSafe);
            if (endingSafe) { endingSafe.anchorMin = safe.anchorMin; endingSafe.anchorMax = safe.anchorMax; }
            if (toastRoot) toastRoot.anchorMin = toastRoot.anchorMax = new Vector2(a.center.x / w, a.yMax / h);
        }

        void Update()
        {
            if (!canvas) return;
            if (Screen.safeArea != lastSafe || lastScreen.x != Screen.width || lastScreen.y != Screen.height) ApplySafeArea();
            ReadJoystick(); ReadKeys(); UpdateHold();
            if (openPanel == "map" && session.Area is ExpeditionArea mapIsland) UpdateMapClouds(mapIsland);
            if (openPanel == null)
            {
                if (session.Area is TownArea town) ReadGuardianTap(town);
                spot = session.CurrentSpot();
                actionBtn.interactable = spot != null && spot.verb != "等待";
                actionBtn.gameObject.SetActive(actionBtn.interactable);
                if (actionBtn.interactable) ShowVerb(spot.verb);
                else holdPress = fishingPress = false;
                UpdateMinimapPins();
                if (Time.unscaledTime >= nextMini) { nextMini = Time.unscaledTime + .25f; RenderMinimap(); }
            }
            if (orbit)
            {
                bool dock = spot?.kind is "dock" or "airship" || spot?.kind == "fish" && spot.key == "pier";
                bool frame = dock && session.Battle == null && (openPanel == null || openPanel is "dock" or "leave");
                Vector3? point = null;
                if (frame)
                    point = spot.kind == "fish" ? (spot.data is Vector3 water ? water : spot.pos)
                        : spot.pos + new Vector3(1.1f, 0, -.85f);
                orbit.FrameDock(point);
            }
            if (Time.unscaledTime >= nextHud)
            {
                nextHud = Time.unscaledTime + .2f;
                RefreshClock(); UpdateBarLabels(); RefreshGoal(); CheckFog(); CheckNightBeam();
            }
            UpdateFlying();
            cloverIcon.localRotation = Quaternion.Euler(0, 0, Time.unscaledTime < wiggleUntil ?
                Mathf.Sin((wiggleUntil - Time.unscaledTime) * 27) * 5 : 0);
            // 12-12 (QR, review round 9): Size the objective before coroutine screenshots and label avoidance. 建议
            FitGoalCard(); TickToasts();
            // 12-12 (QS, review round 10): The stick, action hint and orbit are current before coroutine captures.
            if (labelLayer) UpdateGoalMarker();
        }

        void LateUpdate()
        {
            if (!canvas || !labelLayer) return;
            UpdateGuide(); LayoutWorldLabels();
        }

        bool OverUi(Vector2 screen)
        {
            if (!EventSystem.current) return false;
            uiHits.Clear();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = screen }, uiHits);
            return uiHits.Count > 0;
        }

        void ReadJoystick()
        {
            bool active = false; Vector2 pos = default, stick = default;
            if (openPanel == null)
            {
                var ts = Touchscreen.current;
                if (ts != null)
                    foreach (var t in ts.touches)
                    {
                        int id = t.touchId.ReadValue();
                        if (!t.press.isPressed) { if (joyTouch == id) joyTouch = -1; continue; }
                        var p = t.startPosition.ReadValue();
                        if (joyTouch < 0 && t.press.wasPressedThisFrame && p.x < Screen.width * JoyZone && !OverUi(p))
                        { joyOrigin = p; joyTouch = id; }
                        if (id == joyTouch) { active = true; pos = t.position.ReadValue(); }
                    }
                var m = Mouse.current;
                if (!active && m != null)
                {
                    pos = m.position.ReadValue();
                    if (m.leftButton.wasPressedThisFrame && pos.x < Screen.width * JoyZone && !OverUi(pos)) { joyMouse = true; joyOrigin = pos; }
                    if (!m.leftButton.isPressed) joyMouse = false;
                    active = joyMouse;
                }
            }
            else { joyMouse = false; joyTouch = -1; }
            if (active)
            {
                float scale = Mathf.Max(.001f, canvas.scaleFactor);
                stick = Vector2.ClampMagnitude((pos - joyOrigin) / (scale * JoyRadius), 1);
                joyBase.anchoredPosition = (joyOrigin - Screen.safeArea.min) / scale;
            }
            else joyBase.anchoredPosition = joyRest;
            joyKnob.anchoredPosition = stick * JoyRadius; PlayerMover.Stick = stick;
            joyKnobGroup.alpha = active ? .92f : .55f;
            // 12-08 (QL): the rim is in the sprite (UiKit.JoyDisc). QM (GPT round 7: "the idle disc is conspicuously bright at
            // 22:00"): idle it fades with the lamplight, .62 by day to .42 at night 建议
            joyBaseImg.color = new Color(1, 1, 1, active ? 1f : Mathf.Lerp(.62f, .42f, Shader.GetGlobalFloat(Lamplight)));
        }

        void RenderMinimap()
        {
            // indoors a map of one room says nothing (Animal Crossing hides it too): drop it and slide the clock left
            bool indoor = session.Area?.Id == "house";
            if (miniRoot && miniRoot.gameObject.activeSelf == indoor)
            {
                miniRoot.gameObject.SetActive(!indoor);
                if (statusRt) statusRt.anchoredPosition = new Vector2(indoor ? 28 : 204, statusRt.anchoredPosition.y);
            }
            if (indoor || !session.player || !miniRt) return;
            if (!miniCam)
            {
                miniCam = new GameObject("minimap camera").AddComponent<Camera>();
                miniCam.enabled = false; miniCam.orthographic = true; miniCam.orthographicSize = 10.5f; miniCam.aspect = 1;
                miniCam.nearClipPlane = 1; miniCam.farClipPlane = 220;
                miniCam.clearFlags = CameraClearFlags.SolidColor; miniCam.backgroundColor = new Color(.24f, .64f, .78f, 0f);
                miniCam.cullingMask = ~(1 << 5) & ~(1 << PetStage.Layer);
            }
            var p = session.player.position;
            miniCam.transform.SetPositionAndRotation(new Vector3(p.x, 60, p.z), Quaternion.Euler(90, 0, 0));
            CaptureMapCamera(miniCam, miniRt, miniPaintRt, session.Area?.Id == "house");
        }

        void CaptureMapCamera(Camera cam, RenderTexture photo, RenderTexture painted, bool indoor = false)
        {
            bool fog = RenderSettings.fog; var active = RenderTexture.active; var target = cam.targetTexture;
            var backdrop = FindAnyObjectByType<Lingmu.World.Backdrop>();
            bool hadBackdrop = backdrop && backdrop.gameObject.activeSelf;
            if (hadBackdrop) backdrop.gameObject.SetActive(false);
            try
            {
                if (orbit) orbit.MapCapture(true);
                RenderSettings.fog = false; cam.targetTexture = photo; cam.Render();
                if (painted && mapPaint)
                {
                    mapPaint.SetFloat("_Indoor", indoor ? 1f : 0f);
                    Graphics.Blit(photo, painted, mapPaint);
                }
            }
            finally
            {
                if (orbit) orbit.MapCapture(false);
                if (hadBackdrop && backdrop) backdrop.gameObject.SetActive(true);
                cam.targetTexture = target; RenderTexture.active = active; RenderSettings.fog = fog;
            }
        }

        void UpdateMinimapPins()
        {
            if (!session.player) return;
            if (mover) miniMe.localEulerAngles = new Vector3(0, 0, Mathf.Atan2(mover.Facing.z, mover.Facing.x) * Mathf.Rad2Deg);
            if (!goalAt.HasValue) { miniGoal.gameObject.SetActive(false); return; }
            var d = goalAt.Value - session.player.position;
            var delta = new Vector2(d.x, d.z);
            miniGoal.gameObject.SetActive(delta.sqrMagnitude > 1.5f);
            miniGoal.anchoredPosition = Vector2.ClampMagnitude(delta * (72f / 11), 61);
        }

        void ReadKeys()
        {
            var k = Keyboard.current;
            if (k == null) return;
            if (openPanel != null) { if (k.escapeKey.wasPressedThisFrame) Close(); return; }
            if (k.eKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame) DoAction();
            else if (k.bKey.wasPressedThisFrame) Open("bag");
            else if (k.cKey.wasPressedThisFrame && !k.zKey.isPressed) Open("craft");
            else if (k.mKey.wasPressedThisFrame) Open("map");
        }
        // docs/28 #1 (Luma Island ≈0.6 s): hold the button to keep chopping or mining, a swing every 0.66 s. The first
        // swing starts on touch-down; a swing that didn't happen (no tool, bag full) stops the repeat instead of nagging.
        const float RepeatGap = .66f;
        HoldButton actionHold; bool holdPress, fishingPress; float nextRepeat;
        static bool Repeats(Spot s) => s != null && s.verb is "砍树" or "开路" or "敲石头" or "挖雾晶";
        void OnActionDown()
        {
            // 12-05 (WP-3C): judge the tap on touch-down so a held finger cannot hook a later bite on release.
            fishingPress = openPanel == null && actionBtn.interactable && spot?.kind == "fish";
            if (fishingPress) { holdPress = false; DoAction(); return; }
            holdPress = openPanel == null && actionBtn.interactable && Repeats(spot);
            if (holdPress) { DoAction(); nextRepeat = Time.unscaledTime + RepeatGap; }
        }
        void ClickAction() { if (holdPress || fishingPress) { holdPress = fishingPress = false; return; } DoAction(); }
        void UpdateHold()
        {
            if (!holdPress || !actionHold || !actionHold.Held || openPanel != null || Time.unscaledTime < nextRepeat) return;
            var mover = session.player ? session.player.GetComponent<PlayerMover>() : null;
            if (!Repeats(spot) || !mover || !mover.Acting) return;
            DoAction(); nextRepeat = Time.unscaledTime + RepeatGap;
        }
        void DoAction()
        {
            if (openPanel != null || spot == null || spot.verb == "等待") return;
            var panel = session.Act(spot);
            if (panel == null || session.Area == null) return;
            if (panel.StartsWith("talk:")) OpenNpc(panel.Substring(5)); else Open(panel);
        }
        void RefreshClock()
        {
            var s = session.S; var phase = GameTime.PhaseAt(s.clock);
            dayText.text = $"第 {s.day} 天"; clockText.text = GameTime.Format(s.clock); phaseText.text = GameTime.PhaseNames[phase];
            phaseIcon.sprite = Kit(phase == "night" ? "moon" : "sun"); phaseIcon.enabled = phaseIcon.sprite;
            float speed = PlayerMover.SpeedMultiplier;
            bool dream = speed > 1f;
            dreamChip.gameObject.SetActive(dream);
            if (dream) dreamText.text = $"好梦 · 走路 +{Mathf.RoundToInt((speed - 1f) * 100)}%";
        }
        RectTransform MenuCell(RectTransform tray, string icon, string caption, Action act, int i)
        {
            var hit = Panel(tray, "button " + caption, Color.clear, FlatSmall);
            // 12-12 (QR, review round 9): Unite the icon and caption on one quiet tap surface. The transparent margin remains clickable. 建议
            var cell = hit.TopL(i * MenuPitch, 0, MenuPitch, MenuPitch);
            var disc = Panel(cell, "disc", Color.white, tray == moreTray ? DarkGlass : GoalWash, false);
            disc.Middle(0, 0, 118, 130);
            KitClick(hit, act, disc);
            // 12-12 (QR, review round 9): Pulse the glyph with its backing while leaving the actual hit area fixed. 建议
            KitImage(disc.transform, icon, 54).Middle(0, 22, 54, 54);
            var pill = Rect("tag", cell).Middle(0, -29, 108, 40);
            var c = Single(Label(pill, caption, FsMin, WoodDark, true)); c.Pad(4, 0, 4, 0);
            return cell;
        }
        void ShowVerb(string verb)
        {
            if (shownKind != spot.kind || shownDetail != spot.label || shownVerb != verb)
            {
                shownDetail = spot.label;
                string hint = ActionDetail(spot);
                actionHint.gameObject.SetActive(!string.IsNullOrEmpty(hint));
                if (!string.IsNullOrEmpty(hint))
                {
                    actionHintText.text = hint;
                    actionHint.sizeDelta = new Vector2(Mathf.Clamp(actionHintText.GetPreferredValues(hint).x + 34, 100, 540), 42);
                }
            }
            if (shownVerb == verb && shownKind == spot.kind) return;
            shownKind = spot.kind;
            shownVerb = verb; actionText.text = verb;
            bool bridge = spot?.kind is "home" or "bridge" or "north";
            var s = Kit(bridge ? "act_build" : ActionIcon(verb)); actionIcon.sprite = s; actionIcon.enabled = s;
            actionText.Pad(12, s ? 16 : 8, 12, s ? 97 : 8);
        }
        static string ActionDetail(Spot s)
        {
            if (s.kind is "dock" or "airship")
                // 12-05 (review): the other action on the same planks is an alternative, not part of this one: "转身…"
                return s.label?.Contains("朝海") == true ? $"航程 {Travel.TravelMin} 分钟 · 转身朝海可钓鱼" : $"航程 {Travel.TravelMin} 分钟";
            if (s.kind is "bridge" or "home") return $"步行 {Travel.BridgeMin} 分钟";
            if (s.kind == "fish")
            {
                if (s.verb == "收竿") return s.label == "!" ? "现在收竿" : "等鱼咬钩";
                return s.label?.Contains("朝艇") == true ? "转身朝飞艇可登艇" : "看到叹号时收竿";
            }
            string line = s.label;
            if (string.IsNullOrEmpty(line)) return null;
            int sep = line.IndexOf(" · ", StringComparison.Ordinal);
            if (sep < 0) return null;
            string detail = line.Substring(sep + 3);
            if (s.kind is "gather" or "wild") return detail.StartsWith("要") || detail.StartsWith("再") ? detail : null;
            return s.kind is "throw" or "plot" or "basket" or "fire" or "lighthouse" or "thorn" or "lostbag" ? detail : null;
        }

        void UpdateBarLabels()
        {
            var p = session.S.player;
            hpBar.value.transform.parent.gameObject.SetActive(Time.unscaledTime < peekUntil || p.hp < p.hpMax * .25f);
            hungerBar.value.transform.parent.gameObject.SetActive(Time.unscaledTime < peekUntil || p.hunger < p.hungerMax * .25f);
        }
        void RefreshHud()
        {
            var s = session.S; RefreshClock();
            SetBar(hpBar, s.player.hp / (float)Mathf.Max(1, s.player.hpMax), $"{s.player.hp}/{s.player.hpMax}");
            SetBar(hungerBar, s.player.hunger / (float)Mathf.Max(1, s.player.hungerMax), $"{s.player.hunger}/{s.player.hungerMax}");
            cloverText.text = s.clover.ToString();
            if (lastClover >= 0 && s.clover > lastClover) wiggleUntil = Time.unscaledTime + .35f;
            lastClover = s.clover; UpdateBarLabels();
            partyDot.SetActive(s.pets.Any(p => Attention(s, p))); RefreshGoal();
            if (openPanel != null && !(openPanel is "report" or "battle" or "ending" or "endingPhoto")) Fill(openPanel);
        }

        void ShowToast(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            while (toasts.Count >= 1) RemoveToast(0);
            text = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
            toastRoot.SetAsLastSibling();
            // 12-12 (QR, review round 9): Measure a padded paper toast with enough width for large text and no touch interception. 建议
            var r = Panel(toastRoot, "toast", Color.white, GoalWash, false).rectTransform;
            // 12-12 (QR, review round 9): Long feedback can use a second line without reducing the caption size. 建议
            var t = Label(r, text, FsSub, WoodDark, true); t.richText = false;
            t.Pad(30, 12, 30, 4);
            float preferred = t.GetPreferredValues(text).x + 64;
            float w = Mathf.Clamp(preferred, 176, Mathf.Max(176, Mathf.Min(920, safe.rect.width - 80)));
            t.overflowMode = TextOverflowModes.Ellipsis;
            r.Dock(.5f, 1, .5f, 1, 0, -6, w, preferred > w ? 116 : 76);
            var g = r.gameObject.AddComponent<CanvasGroup>(); g.alpha = 0; g.interactable = g.blocksRaycasts = false;
            toasts.Add((r, g, Time.unscaledTime + ToastLife));
        }
        void RemoveToast(int i)
        {
            var r = toasts[i].r; toasts.RemoveAt(i);
            if (r) { r.gameObject.SetActive(false); Destroy(r.gameObject); }
        }
        void TickToasts()
        {
            for (int i = toasts.Count - 1; i >= 0; i--)
                if (Time.unscaledTime >= toasts[i].until) RemoveToast(i);
            for (int i = 0; i < toasts.Count; i++)
            {
                var (r, g, until) = toasts[i];
                // 12-12 (QR, review round 9): Fit between the clock or fog warning and menu, falling below the row when a long message cannot fit. 建议
                float left = until - Time.unscaledTime, enter = Mathf.Clamp01((ToastLife - left) / .16f), exit = Mathf.Clamp01(left / .18f);
                g.alpha = Mathf.SmoothStep(0, 1, Mathf.Min(enter, exit));
                r.localScale = Vector3.one * Mathf.Lerp(.96f, 1, g.alpha);
                float x = 0, y = 0;
                if (hudRoot.gameObject.activeSelf)
                {
                    float room = (safe.rect.width - r.rect.width) * .5f;
                    float min = statusRt.anchoredPosition.x + statusRt.rect.width + (nightStrip.gameObject.activeSelf ? 352 : 0) + 16 - room;
                    float max = room - MenuPitch * 3 - 26;
                    // 12-12 (QR, review round 9): Avoid the expanded tray and the goal even when long toast text needs the next row. 建议
                    if (min <= max) x = Mathf.Clamp(0, min, max);
                    else
                    {
                        float inset = goalCard.gameObject.activeSelf ? goalCard.rect.width + 44 : 28;
                        float right = moreTray.gameObject.activeSelf ? MenuPitch * 5 + 24 : 228;
                        if (inset + right <= room * 2) { x = Mathf.Clamp(0, inset - room, room - right); y = -168; }
                        else y = moreTray.gameObject.activeSelf ? -378 : -334;
                    }
                }
                r.anchoredPosition = new Vector2(x, y - (1 - enter) * 8 + (1 - exit) * 6);
            }
        }

        public void Open(string panel)
        {
            if ((openPanel is "report" or "battle" or "ending") && openPanel != panel) return;
            if (panel == "endingPhoto" && session.S.world?.endingPhotoJpeg == null) return;
            if (openPanel == "endingPhoto" && panel != openPanel) ReleaseEndingPrint();
            if (openPanel == null) GameAudio.Play("open", .7f);
            // 12-12 (QR, review round 9): Discard a fading celebration before the next modal can be covered by it. 建议
            moreTray.gameObject.SetActive(false);
            if (celebration && celebration.TryGetComponent<CanvasGroup>(out var fading) && !fading.blocksRaycasts)
            {
                celebration.gameObject.SetActive(false); Destroy(celebration.gameObject);
            }
            if (panel != openPanel)
            {
                itemTab = "all"; qty = 1; selectedShop = selectedShip = null; scrollAt.Clear();
                if (panel == "bag") selectedItem = session.S.inventory.FirstOrDefault()?.id;
            }
            // 12-12 (QR, review round 9): Cancel a pending dismissal before rebuilding the next panel. 建议
            openPanel = panel; UiMotion.Reveal(modal); session.PauseFor("menu");
            if (mover) mover.enabled = false;
            PlayerMover.Stick = Vector2.zero;
            Fill(panel);
        }
        public void Close()
        {
            if (openPanel == "battle") return;
            if (openPanel == "ending") { endingTap?.Invoke(); return; }
            if (openPanel == "endingPhoto") ReleaseEndingPrint();
            if (session.Area is HouseArea ha) ha.HighlightPlaced(-1);
            // 12-12 (QR, review round 9): Dismiss only the visual layer. Restore play, clock and controls on the same frame as before. 建议
            OrbitCamera.Close = false; poppedFor = null; SetHud(true);
            bool report = openPanel == "report";
            // 12-12 (QR, review round 9): Share the day report exit. A released ending photo cannot remain visible during a fade. 建议
            if (box && openPanel != "endingPhoto") UiMotion.PopOut(modal, box);
            else modal.gameObject.SetActive(false);
            openPanel = null;
            if (report) session.StartNewDay(); else session.ResumeFor("menu");
            if (mover) mover.enabled = true;
            if (!report) GameAudio.Play("close", .6f);
        }
        void HurtFlash()
        {
            if (!hurt) hurt = Panel(canvas.transform, "hurt", Color.clear, Vignette, false);
            hurt.rectTransform.Fill(); hurt.transform.SetAsLastSibling();
            StopCoroutine(nameof(HurtFade)); StartCoroutine(nameof(HurtFade));
        }
        IEnumerator HurtFade()
        {
            for (float t = 0; t < .5f; t += Time.unscaledDeltaTime)
            { hurt.color = new Color(.9f, .18f, .12f, .52f * (1 - t / .5f)); yield return null; }
            hurt.color = Color.clear;
        }

        void RetireBox()
        {
            if (box) { box.gameObject.SetActive(false); Destroy(box.gameObject); }
            box = null;
        }
        RectTransform NewBox(string title, Vector2 size)
        {
            RetireBox(); dim.color = new Color(.14f, .12f, .10f, .23f);
            // 12-12 (QR, review round 9): Leave the detail corner clear by placing the sprout on the title line beside the close key. 建议
            box = Framed(modalSafe, "panel").Middle(0, 0, size.x, size.y);
            if (Kit5("deco_cloud_sprout") is Sprite sprout)
                KitGlyph(box, "corner sprout", sprout).TopR(openPanel is "shop" or "seeds" ? 328 : 118, 24, 44, 44);
            KitHeading(box, title, size.x);
            if (openPanel != "report") CloseButton(box, Close, 92).TopR(14, 6, 92, 92);
            if (poppedFor != openPanel) { UiMotion.PopIn(box); poppedFor = openPanel; }
            return box;
        }
        public static void Decorate(RectTransform panel) { }
        void SetHud(bool on)
        {
            if (hudRoot) hudRoot.gameObject.SetActive(on);
            if (!on && moreTray) moreTray.gameObject.SetActive(false);
            if (!on && ring) ring.gameObject.SetActive(false);
        }
        void Fill(string panel)
        {
            scrollPending.Clear(); SetHud(false);
            // 12-12 (QR, review round 9): Release the close camera without adding a depth pass. 建议
            if (!panel.StartsWith("npc:")) OrbitCamera.Close = false;
            switch (panel)
            {
                case "ending": break; // TownArea owns the timed pages.
                case "endingPhoto": ShowEndingPhoto(() => Open("goals"), true); break;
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
            var view = Rect("list", b).Pad(40, 36, 40, top);
            view.gameObject.AddComponent<RectMask2D>(); view.gameObject.AddComponent<Image>().color = Color.clear;
            var content = Rect("content", view);
            content.anchorMin = new Vector2(0, 1); content.anchorMax = Vector2.one; content.pivot = new Vector2(.5f, 1);
            content.offsetMin = content.offsetMax = Vector2.zero;
            var vl = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.spacing = 12; vl.childControlHeight = false; vl.childControlWidth = true; vl.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var sr = view.gameObject.AddComponent<ScrollRect>();
            sr.viewport = view; sr.content = content; sr.horizontal = false; sr.movementType = ScrollRect.MovementType.Clamped; sr.scrollSensitivity = 40;
            return content;
        }
        void Row(RectTransform list, string icon, string name, string detail, string button, bool enabled, Action onClick)
        {
            // 12-12 (QR, review round 9): Give consecutive action rows room for padded hits. 建议
            var r = SubPanel(list, "row").rectTransform; r.sizeDelta = new Vector2(0, 142);
            KitGlyph(r, "icon", Icon(icon)).TopL(18, 14, 92, 92);
            Label(r, name, FsBody, WoodDark, true, TextAlignmentOptions.Left).Pad(128, 56, button == null ? 20 : 250, 8);
            Label(r, detail, FsMin, Ink, false, TextAlignmentOptions.Left).Pad(128, 8, button == null ? 20 : 250, 62);
            if (button == null) return;
            var bt = Button(r, button, enabled ? Yellow : CreamDark, WoodDark, FsSub, onClick);
            bt.Dock(1, .5f, 1, .5f, -16, 0, 216, TouchMin); bt.interactable = enabled;
        }
        static string Name(string id) => GameData.Item(id)?.name ?? id;
    }
}
