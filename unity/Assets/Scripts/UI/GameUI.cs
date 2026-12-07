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
        RectTransform joyBase, joyKnob, toastRoot, modal, box;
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
            OrbitCamera.Close = false; SetTalkBlur(false);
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

            var status = Panel(hudRoot, "status", Color.white, DarkGlass, true).TopL(204, 24, 344, 96);
            statusRt = status;
            status.gameObject.AddComponent<Button>().onClick.AddListener(() => { peekUntil = Time.unscaledTime + 3; UpdateBarLabels(); });
            phaseIcon = KitImage(status, "sun", 30); phaseIcon.TopL(14, 10, 30, 30);
            clockText = Label(status, "", 30, WoodDark, true, TextAlignmentOptions.Left); clockText.TopL(50, 2, 96, 46);
            dayText = Single(Label(status, "", FsMin, Ink, true)); dayText.TopL(146, 2, 114, 46);
            Panel(status, "rule", Rule, FlatSmall, false).TopL(264, 14, 1.5f, 20);
            phaseText = Single(Label(status, "", FsMin, Muted, true)); phaseText.TopL(268, 2, 68, 46);
            Panel(status, "row rule", Rule, FlatSmall, false).TopL(14, 48, 316, 1.5f);
            KitImage(status, "heart", 26).TopL(14, 57, 26, 26);
            hpBar = MakeBar(status, "hp", Red); hpBar.root.TopL(44, 60, 118, 20);
            KitGlyph(status, "food", Icon("item_berry")).TopL(174, 56, 28, 28);
            hungerBar = MakeBar(status, "hunger", Orange); hungerBar.root.TopL(206, 60, 118, 20);
            foreach (var bar in new[] { hpBar, hungerBar })
            {
                var peek = Panel(bar.root, "reading", Color.white, DarkGlass, false).Dock(.5f, 0, .5f, 1, 0, -6, 128, 38);
                bar.value.rectTransform.SetParent(peek, false); bar.value.rectTransform.Fill(); bar.value.color = WoodDark;
            }
            // 12-05 (polish): stay under the clock when it slides left indoors, below the bar readings.
            dreamChip = Chip(status, "好梦", Cream, 238, 38).TopL(0, 130, 238, 38);
            dreamText = dreamChip.GetComponentInChildren<TextMeshProUGUI>(); dreamChip.gameObject.SetActive(false);

            goalCard = Panel(hudRoot, "goal", Color.white, GoalWash, true).TopL(28, 197, 506, 64);
            KitImage(goalCard, "quest_mark", 38).TopL(12, 13, 38, 38);
            goalText = Label(goalCard, "", FsSub, WoodDark, true, TextAlignmentOptions.Left);
            goalText.Pad(58, 2, 14, 2); goalText.lineSpacing = -8; goalText.overflowMode = TextOverflowModes.Ellipsis;
            // a guide line must never end in "…" (11-27 review): shrink a little and wrap to a second line first
            // (TMP's auto-size counts an ellipsis as "fits", so the overflow mode must be Overflow for it to shrink at all)
            goalText.overflowMode = TextOverflowModes.Overflow;
            goalText.textWrappingMode = TextWrappingModes.Normal; goalText.enableAutoSizing = true;
            goalText.fontSizeMax = FsSub; goalText.fontSizeMin = 22;

            var tray = Rect("menu", hudRoot).TopR(22, 20, 282, 108);
            MenuCell(tray, "hud_map", "地图", () => Open("map"), 0);
            bagCell = MenuCell(tray, "hud_bag", "背包", () => Open("bag"), 1);
            MenuCell(tray, "hud_more", "更多", () =>
            {
                moreTray.gameObject.SetActive(!moreTray.gameObject.activeSelf);
                if (moreTray.gameObject.activeSelf) UiMotion.PopIn(moreTray);
            }, 2);
            var clover = Panel(hudRoot, "clover", Color.white, DarkGlass, false).TopR(28, 134, 168, 46);
            cloverIcon = Clover(clover, 32).TopL(13, 7, 32, 32);
            cloverText = Single(Label(clover, "", FsSub, WoodDark, true, TextAlignmentOptions.Right)); cloverText.Pad(50, 0, 18, 0);
            moreTray = Panel(hudRoot, "more", Cream, FlatSmall).TopR(24, 190, 476, 116);
            MenuCell(moreTray, "hud_quest", "任务", () => Open("daily"), 0);
            var pets = MenuCell(moreTray, "hud_pets", "伙伴", () => OpenParty("care"), 1);
            partyDot = Panel(pets, "dot", Red, FlatCircle, false).TopR(8, 3, 18, 18).gameObject;
            MenuCell(moreTray, "hud_craft", "制作", () => Open("craft"), 2);
            MenuCell(moreTray, "hud_dex", "图鉴", () => Open("dex"), 3);
            MenuCell(moreTray, "hud_settings", "设置", () => Open("settings"), 4);
            moreTray.gameObject.SetActive(false);

            joyRest = new Vector2(224, 205);
            joyBaseImg = Panel(hudRoot, "joystick", new Color(1, 1, 1, .62f), JoyDisc, false);
            joyBase = joyBaseImg.Dock(0, 0, .5f, .5f, joyRest.x, joyRest.y, 232, 232);
            joyKnob = Panel(joyBase, "knob", Color.white, Kit5("circle_cream") ?? FlatCircle, false).Middle(0, 0, 82, 82);
            joyKnobGroup = joyKnob.gameObject.AddComponent<CanvasGroup>();
            joyKnobGroup.alpha = .55f;

            actionBtn = Button(hudRoot, "互动", Color.white, WoodDark, FsBody, ClickAction, Kit5("circle_cream") ?? FlatCircle);
            actionHold = actionBtn.gameObject.AddComponent<HoldButton>(); actionHold.Down = OnActionDown;
            actionBtn.Dock(1, 0, .5f, .5f, -150, 145, 162, 162);
            actionText = actionBtn.GetComponentInChildren<TextMeshProUGUI>();
            actionIcon = KitImage(actionBtn.transform, "act_pick", 68); actionIcon.Middle(0, 18, 68, 68);

            actionHint = Panel(actionBtn.transform, "action detail", Cream, Capsule, false).Dock(1, 1, 1, 0, 12, 10, 220, 42);
            actionHintText = Single(Label(actionHint, "", FsMin, WoodDark, true)); actionHintText.Pad(14, 0, 14, 0);
            actionHint.gameObject.SetActive(false); actionBtn.gameObject.SetActive(false);

            modal = Rect("modal", transform).Fill();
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
            TickToasts();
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
            var cell = hit.TopL(i * 94, 2, 94, 108);
            KitClick(hit, act);
            var disc = Panel(cell, "disc", Cream, FlatCircle, false).Dock(.5f, 1, .5f, 1, 0, -1, 68, 68);
            KitImage(disc, icon, 44).Middle(0, 0, 44, 44);
            var pill = Panel(cell, "tag", Cream, Capsule, false).Dock(.5f, 0, .5f, 0, 0, 2, 78, 30);
            var c = Single(Label(pill, caption, 24, WoodDark, true)); c.Pad(4, 0, 4, 0);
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
            var r = Panel(toastRoot, "toast", Cream, Capsule, false).rectTransform;
            var t = Single(Label(r, text, 26, WoodDark, true)); t.richText = false;
            t.Pad(18, 0, 18, 0);
            float w = Mathf.Clamp(t.GetPreferredValues(text).x + 42, 140, Mathf.Max(140, Mathf.Min(880, safe.rect.width - 40)));
            r.Dock(.5f, 1, .5f, 1, 0, -6, w, 52);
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
                float left = until - Time.unscaledTime, enter = Mathf.Clamp01((ToastLife - left) / .17f), exit = Mathf.Clamp01(left / .30f);
                g.alpha = Mathf.SmoothStep(0, 1, Mathf.Min(enter, exit));
                float y = -56 * i - (1 - enter) * 6 + (1 - exit) * 10;
                r.anchoredPosition = Vector2.Lerp(r.anchoredPosition, new Vector2(0, y), 1 - Mathf.Exp(-20 * Time.unscaledDeltaTime));
            }
        }

        public void Open(string panel)
        {
            if ((openPanel is "report" or "battle" or "ending") && openPanel != panel) return;
            if (panel == "endingPhoto" && session.S.world?.endingPhotoJpeg == null) return;
            if (openPanel == "endingPhoto" && panel != openPanel) ReleaseEndingPrint();
            if (openPanel == null) GameAudio.Play("open", .7f);
            moreTray.gameObject.SetActive(false);
            if (panel != openPanel)
            {
                itemTab = "all"; qty = 1; selectedShop = selectedShip = null; scrollAt.Clear();
                if (panel == "bag") selectedItem = session.S.inventory.FirstOrDefault()?.id;
            }
            openPanel = panel; modal.gameObject.SetActive(true); session.PauseFor("menu");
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
            OrbitCamera.Close = false; SetTalkBlur(false); poppedFor = null; SetHud(true);
            bool report = openPanel == "report"; openPanel = null; modal.gameObject.SetActive(false);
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
            box = Framed(modal, "panel").Middle(0, -6, size.x, size.y);
            if (Kit5("deco_cloud_sprout") is Sprite sprout)
                KitGlyph(box, "corner sprout", sprout).LowR(18, 14, 52, 54);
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
            if (!panel.StartsWith("npc:")) { OrbitCamera.Close = false; SetTalkBlur(false); }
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
            var r = SubPanel(list, "row").rectTransform; r.sizeDelta = new Vector2(0, 120);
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
