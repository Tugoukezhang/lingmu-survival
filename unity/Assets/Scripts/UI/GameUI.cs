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
        // 12-12 (QT, precision round): Fade the stick as a group. The context plate changes with the current verb.
        // 12-12 (QT, precision round): Keep one bite alert and ring for the lifetime of the HUD. 建议
        Image phaseIcon, actionIcon, actionPlate;
        RectTransform biteAlert, biteRing;
        string shownVerb, shownKind, shownDetail, shownFood;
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
        // 12-13 (QW, owner feedback): 小圆片保留独立触区，在 320 dp 屏高下也能并排点按。 建议
        const float MenuPitch = 16 * GridStep;
        static readonly Color FieldGlass = Hex("203F39", .80f);
        Vector2 joyRest, joyOrigin;
        readonly List<(RectTransform r, CanvasGroup g, float until)> toasts = new List<(RectTransform, CanvasGroup, float)>();
        readonly List<RaycastResult> uiHits = new List<RaycastResult>();
        Image dim, hurt;
        PageHaze haze;
        string openPanel, selectedItem;
        public string OpenPanel => openPanel;
        Spot spot;
        int joyTouch = -1;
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
            // 12-12 (QT, precision round): Spread the shared slice cache across idle HUD frames. 建议
            BuildWorldLabels();
            StartCoroutine(WarmPaper());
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
                session.DayEnded -= ShowReport; session.BattleStarted -= ShowBattle; session.ItemGained -= OnItemGained; session.FishLanded -= OnFishLanded;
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
            // 12-23 (Claude): A quiet fall of shade from the upper edge, so white figures hold on a bright cloud without a plate behind them. 建议
            var shade = Panel(hudRoot, DecorationPrefix + "top shade", Hex("22424E", .34f), TopShade, false).rectTransform;
            shade.anchorMin = new Vector2(0, 1); shade.anchorMax = Vector2.one; shade.pivot = new Vector2(.5f, 1);
            shade.sizeDelta = new Vector2(600, 24 * GridStep); shade.anchoredPosition = new Vector2(0, 5 * GridStep);

            // 12-12 (QT, precision round): A double bezel overlaps the left end of the status sheet. Keep the original camera and mask. 建议
            miniRoot = Rect("minimap", hudRoot).TopL(54, 35, 178, 178);
            var miniTap = miniRoot.gameObject.AddComponent<Image>(); miniTap.sprite = FlatCircle; miniTap.color = Cream;
            KitClick(miniTap, () => Open("map"));
            Panel(miniRoot, "inner ring", WoodMid, FlatCircle, false).rectTransform.Fill(10);
            var mask = Panel(miniRoot, "mask", Color.white, FlatCircle, false).rectTransform.Fill(13);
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
            // 12-13 (QW, owner feedback): 压缩状态和菜单，按安全区网格留出世界视野。 建议
            var north = Panel(miniRoot, "north", WoodDark, FlatCircle, false).Dock(.5f, 1, .5f, .5f, 0, -GridStep, 4 * GridStep, 4 * GridStep);
            Single(Label(north, "N", FsMin, Cream, true)).rectTransform.Fill();

            // A transparent target still owns tap-to-peek. The clock, gauges and paper map read as one group.
            var status = Panel(hudRoot, "status", Color.clear, FlatSmall).TopL(21 * GridStep, 4 * GridStep, 44 * GridStep, 13 * GridStep);
            statusRt = status;
            miniRoot.SetAsLastSibling();
            // 12-13 (QW, owner feedback): 查看数值时按游戏帧计时，慢速截图不会跳过提示。 建议
            KitClick(status.GetComponent<Image>(), () => { peekUntil = Time.time + 3; UpdateBarLabels(); });
            // 12-13 (QW, owner feedback): 压缩状态和菜单，按安全区网格留出世界视野。 建议
            phaseIcon = KitImage(status, "sun", 5 * GridStep); phaseIcon.TopL(5 * GridStep, GridStep, 5 * GridStep, 5 * GridStep);
            // 12-13 (QW, owner feedback): 正文字体等宽数字避免时间跳动。
            clockText = Single(Label(status, "", FsHeading, WoodDark, false, TextAlignmentOptions.Left));
            clockText.TopL(11 * GridStep, GridStep, 11 * GridStep, 5 * GridStep);
            dayText = Single(Label(status, "", FsSub, Ink, true)); dayText.TopL(22 * GridStep, GridStep, 12 * GridStep, 5 * GridStep);
            Panel(status, "rule", Hex("FFF4CC", .72f), FlatSmall, false).TopL(34 * GridStep, 2 * GridStep, 2, 3 * GridStep);
            phaseText = Single(Label(status, "", FsMin, Muted, true)); phaseText.TopL(35 * GridStep, GridStep, 8 * GridStep, 5 * GridStep);
            FieldInk(clockText); FieldInk(dayText); FieldInk(phaseText);
            KitImage(status, "heart", 4 * GridStep).TopL(5 * GridStep, 7 * GridStep, 4 * GridStep, 4 * GridStep);
            hpBar = MakeBar(status, "hp", Red); hpBar.root.TopL(10 * GridStep, 8 * GridStep, 12 * GridStep, 2 * GridStep);
            KitGlyph(status, "food", Icon("item_berry")).TopL(24 * GridStep, 7 * GridStep, 4 * GridStep, 4 * GridStep);
            hungerBar = MakeBar(status, "hunger", Orange); hungerBar.root.TopL(29 * GridStep, 8 * GridStep, 12 * GridStep, 2 * GridStep);
            foreach (var bar in new[] { hpBar, hungerBar })
            {
                // 12-13 (QW, owner feedback): 仪表读数用高对比短提示，不和明亮场景混在一起。 建议
                var peek = Panel(bar.root, "reading", FieldGlass, Capsule, false).Dock(.5f, 0, .5f, 1, 0, -6, 128, 38);
                bar.value.rectTransform.SetParent(peek, false); bar.value.rectTransform.Fill(); bar.value.color = Ivory;
            }
            // 12-12 (QT, precision round): Hold a separate strip for dream and tap-to-peek values. 建议
            // 12-13 (QW, owner feedback): 压缩状态和菜单，按安全区网格留出世界视野。 建议
            dreamChip = Chip(status, "好梦", Cream, 26 * GridStep, 4 * GridStep).TopL(0, 16 * GridStep, 26 * GridStep, 4 * GridStep);
            dreamText = dreamChip.GetComponentInChildren<TextMeshProUGUI>(); dreamChip.gameObject.SetActive(false);

            // The seal and the route line float directly over the scenery. Keep the full tracker clickable.
            // 12-23 (Claude): white words over a roof or a crown were hard to read, so the line gets the soft glass of the other field readings
            goalCard = Panel(hudRoot, "goal", new Color(FieldGlass.r, FieldGlass.g, FieldGlass.b, .56f), Capsule).TopL(65, 235, 536, 88);
            KitImage(goalCard, "badge_exclaim_circle", 6 * GridStep).Dock(0, .5f, .5f, .5f, 4 * GridStep, 0, 6 * GridStep, 6 * GridStep);
            goalText = Label(goalCard, "", FsSub, Ivory, true, TextAlignmentOptions.Left);
            FieldInk(goalText);
            goalText.Pad(8 * GridStep, GridStep * .5f, 2 * GridStep, GridStep * .5f);
            // a guide line must never end in "…" (11-27 review): shrink a little and wrap to a second line first
            // (TMP's auto-size counts an ellipsis as "fits", so the overflow mode must be Overflow for it to shrink at all)
            goalText.overflowMode = TextOverflowModes.Overflow;
            goalText.textWrappingMode = TextWrappingModes.Normal; goalText.enableAutoSizing = true;
            // 12-12 (QR, review round 9): Allow two readable lines and reserve separate thumb targets across the menu. 建议
            goalText.fontSizeMax = FsSub * TextScale; goalText.fontSizeMin = FsMin;

            // 12-12 (QT, precision round): Keep the full invisible thumb pads while reducing painted sky coverage. 建议
            // 12-13 (QW, owner feedback): 压缩状态和菜单，按安全区网格留出世界视野。 建议
            var tray = Rect("menu", hudRoot).TopR(4 * GridStep, 2 * GridStep, MenuPitch * 3, MenuPitch);
            MenuCell(tray, "hud_map", "地图", () => Open("map"), 0);
            bagCell = MenuCell(tray, "hud_bag", "背包", () => Open("bag"), 1);
            MenuCell(tray, "hud_more", "更多", () =>
            {
                // 12-12 (QR, review round 9): Reverse a quick retap cleanly and leave room under the captions for the balance. 建议
                if (moreTray.gameObject.activeSelf && moreTray.GetComponent<CanvasGroup>().blocksRaycasts)
                    UiMotion.PopOut(moreTray, moreTray);
                else { moreTray.gameObject.SetActive(true); UiMotion.PopIn(moreTray); }
            }, 2);
            // Keep the balance and its coin together as digit count changes.
            var clover = Rect("clover", hudRoot).TopR(6 * GridStep, 18 * GridStep, 20 * GridStep, 6 * GridStep);
            cloverIcon = Clover(clover, 5 * GridStep).TopL(0, GridStep * .5f, 5 * GridStep, 5 * GridStep);
            cloverText = Single(Label(clover, "", FsBody, Ivory, true, TextAlignmentOptions.Right));
            FieldInk(cloverText);
            cloverText.Pad(6 * GridStep, 0, 0, 0);
            moreTray = Panel(hudRoot, "more", FieldGlass, Capsule).TopR(4 * GridStep, 26 * GridStep, MenuPitch * 5, MenuPitch);
            Panel(moreTray, "menu pointer", FieldGlass, Direction, false).TopR(MenuPitch * .5f - 21, -13, 42, 22);
            MenuCell(moreTray, "hud_quest", "任务", () => Open("daily"), 0);
            var pets = MenuCell(moreTray, "hud_pets", "伙伴", () => OpenParty("care"), 1);
            // 12-12 (QT, precision round): A tiny cream rim keeps the coral alert legible. 建议
            // 12-13 (QW, owner feedback): 压缩状态和菜单，按安全区网格留出世界视野。 建议
            partyDot = Badge(pets, GridStep, 2 * GridStep).gameObject;
            MenuCell(moreTray, "hud_craft", "制作", () => Open("craft"), 2);
            MenuCell(moreTray, "hud_dex", "图鉴", () => Open("dex"), 3);
            MenuCell(moreTray, "hud_settings", "设置", () => Open("settings"), 4);
            moreTray.gameObject.SetActive(false);

            // 12-12 (QT, precision round): Non-intercepting compass marks and a painted cloud move with the existing analogue input. 建议
            // 12-13 (QW, owner feedback): 压缩状态和菜单，按安全区网格留出世界视野。 建议
            joyRest = new Vector2(23 * GridStep, 21 * GridStep);
            joyBase = Panel(hudRoot, "joystick", Color.white, JoyDisc, false).Dock(0, 0, .5f, .5f, joyRest.x, joyRest.y, 254, 254);
            Panel(joyBase, "ticks", Milk, CompassTicks, false).rectTransform.Fill(-4);
            for (int i = 0; i < 4; i++)
            {
                var tick = Panel(joyBase, "anchor", Cream, Direction, false).Middle(0, 0, 20, 15);
                tick.localRotation = Quaternion.Euler(0, 0, 90 * i);
                tick.anchoredPosition = tick.localRotation * Vector3.up * 104;
            }
            joyKnob = Rect("knob", joyBase).Middle(0, 0, 112, 90);
            Panel(joyKnob, "shadow", Hex("3E2F26", .35f), SoftBlob, false).Middle(0, -16, 140, 92);
            KitImage(joyKnob, "orn_cloud", 112).rectTransform.Fill();
            joyKnobGroup = joyBase.gameObject.AddComponent<CanvasGroup>();
            joyKnobGroup.alpha = .38f;

            // The smaller illustrated face sits within the original touch rectangle. Only the parent takes input.
            actionBtn = Button(hudRoot, "互动", Color.clear, Ivory, KeyType, ClickAction, FlatCircle);
            actionHold = actionBtn.gameObject.AddComponent<HoldButton>(); actionHold.Down = OnActionDown;
            actionBtn.Dock(1, 0, .5f, .5f, -17 * GridStep, 16 * GridStep, 19 * GridStep, 19 * GridStep);
            actionText = actionBtn.GetComponentInChildren<TextMeshProUGUI>();
            FieldInk(actionText);
            actionPlate = ActionFace(actionBtn.transform, "action disc", Sky);
            actionBtn.targetGraphic = actionPlate;
            actionIcon = KitImage(actionBtn.transform, "act_pick", 10 * GridStep);
            actionIcon.Middle(0, 2.5f * GridStep, 10 * GridStep, 10 * GridStep);
            actionHint = Panel(actionBtn.transform, "action detail", FieldGlass, Capsule, false).Dock(1, 1, 1, 0, GridStep, 3 * GridStep, 23 * GridStep, 5 * GridStep);
            actionHintText = Single(Label(actionHint, "", FsMin, Ivory, true)); actionHintText.Pad(18, 0, 18, 0);
            // 12-12 (QT, precision round): The rod operates on pointer down. Keep the hint and moving water clear of the hit surface. 建议
            actionHint.gameObject.SetActive(false); actionBtn.gameObject.SetActive(false);
            biteRing = Panel(actionBtn.transform, "ripple", SeaTint, GroundRing, false).Middle(0, 0, 244, 244);
            UiMotion.Pulse(biteRing, .055f, 1.6f);
            biteRing.gameObject.SetActive(false);
            biteAlert = Panel(hudRoot, "bite alert", Color.white, BtnYellow, false, true).Dock(.5f, 1, .5f, 1, 56, -122, 484, 86);
            KitGlyph(biteAlert, "hook", Icon("item_rod") ?? Icon("item_fish")).TopL(12, 6, 70, 70);
            Single(Label(biteAlert, "鱼儿咬钩啦！现在收竿", FsBody, WoodDark, true)).Pad(82, 4, 18, 0);
            biteAlert.gameObject.SetActive(false);

            modal = Rect("modal", transform).Fill();
            // 12-12 (QR, review round 9): Keep gameplay overlays on the usable part of notched screens. 建议
            modalSafe = Rect("panel safe area", modal);
            dim = modal.gameObject.AddComponent<Image>(); haze = PageHaze.On(modal); modal.gameObject.SetActive(false);
            battleView = BattleOutcomeView.Create(transform);
            battleView.Closed = () => { openPanel = null; SetHud(true); RefreshHud(); };
            galeView = GaleView.Create(transform);
            // 12-13 (QW, owner feedback): 通知从安全区顶端起排，不覆盖面板顶沿。 建议
            toastRoot = Rect("toasts", transform).Dock(.5f, 1, .5f, 1, 0, -6, 660, 112);
            ApplySafeArea();
        }

        void ApplySafeArea()
        {
            float w = Mathf.Max(1, Screen.width), h = Mathf.Max(1, Screen.height);
            // 12-13 (QW, owner feedback): 读取与版面测试一致的设备安全区。 建议
            lastScreen = new Vector2Int(Screen.width, Screen.height); lastSafe = SafeArea;
            var a = lastSafe.width > 0 && lastSafe.height > 0 ? lastSafe : new UnityEngine.Rect(0, 0, w, h);
            safe.anchorMin = new Vector2(a.xMin / w, a.yMin / h); safe.anchorMax = new Vector2(a.xMax / w, a.yMax / h);
            safe.offsetMin = safe.offsetMax = Vector2.zero;
            // 12-12 (QR, review round 9): Re-fit open panels on inset and orientation changes. 建议
            // 12-13 (QW, owner feedback): 横屏尺寸变化时重新预留多行通知的空间。 建议
            FitModal();
            // 12-12 (QT, precision round): Follow safe-area changes in an open battle or settlement too.
            if (galeView && galeView.isActiveAndEnabled) galeView.Refit();
            if (battleView && battleView.isActiveAndEnabled) battleView.Refit();
            // 12-13 (QW, owner feedback): 刘海方向改变时同时重排章末与庆祝层。
            if (endingSafe) FitSafe(endingSafe);
            if (celebration && celebration.Find("safe") is RectTransform content) FitSafe(content);
            if (toastRoot) toastRoot.anchorMin = toastRoot.anchorMax = new Vector2(a.center.x / w, a.yMax / h);
        }

        void Update()
        {
            if (!canvas) return;
            // 12-13 (QW, owner feedback): 在捕获前更新安全区布局。 建议
            // 12-13 (QX-U r2): 刘海方向或尺寸变化时按新的物理触控尺寸重新分栏。
            if (SafeArea != lastSafe || lastScreen.x != Screen.width || lastScreen.y != Screen.height)
            {
                ApplySafeArea();
                if (openPanel is "bag" or "storage" or "shop" or "seeds" or "ship" or "craft" or "settings" or "works" or "repair" or "expand"
                    || (openPanel == "party" && box && box.Find("info"))) Fill(openPanel);
            }
            ReadJoystick(); ReadKeys(); UpdateHold();
            if (openPanel == "map" && session.Area is ExpeditionArea mapIsland) UpdateMapClouds(mapIsland);
            if (openPanel == null)
            {
                if (session.Area is TownArea town) ReadGuardianTap(town);
                spot = session.CurrentSpot();
                actionBtn.interactable = spot != null && spot.verb != "等待";
                actionBtn.gameObject.SetActive(actionBtn.interactable);
                if (actionBtn.interactable) ShowVerb(spot.verb);
                // 12-12 (QT, precision round): Retire the banner if the player moves off the fishing spot. 建议
                else
                {
                    holdPress = fishingPress = false;
                    if (biteAlert.gameObject.activeSelf) biteAlert.gameObject.SetActive(false);
                }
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
                        : spot.pos + new Vector3(1.7f, 0, -1.0f);
                orbit.FrameDock(point);
            }
            if (Time.unscaledTime >= nextHud)
            {
                nextHud = Time.unscaledTime + .2f;
                RefreshClock(); UpdateBarLabels(); RefreshGoal(); CheckFog(); CheckNightBeam();
            }
            UpdateFlying();
            // 12-13 (QW, owner feedback): 金币变化的摇动按游戏帧播放。 建议
            cloverIcon.localRotation = Quaternion.Euler(0, 0, Time.time < wiggleUntil ?
                Mathf.Sin((wiggleUntil - Time.time) * 27) * 5 : 0);
            // 12-12 (QR, review round 9): Size the objective before coroutine screenshots and label avoidance. 建议
            // 12-12 (QT, precision round): Let dusk controls and the more tray keep their tap area during a bite. 建议
            if (biteAlert.gameObject.activeInHierarchy)
                biteAlert.anchoredPosition = duskActions.gameObject.activeInHierarchy
                    ? new Vector2(moreTray.gameObject.activeSelf ? -100 : 0, -218) : new Vector2(56, -122);
            FitGoalCard(); TickToasts();
            // 12-12 (QT, precision round): Project all UI before the screenshot coroutine, after the input and camera updates.
            if (labelLayer) { UpdateGoalMarker(); UpdateGuide(); LayoutWorldLabels(); }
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
                // 12-13 (QW, owner feedback): 摇杆和控制层使用相同坐标原点。 建议
                joyBase.anchoredPosition = (joyOrigin - SafeArea.min) / scale;
            }
            else joyBase.anchoredPosition = joyRest;
            joyKnob.anchoredPosition = stick * JoyRadius; PlayerMover.Stick = stick;
            // 12-12 (QT, precision round): Constant unscaled 120 ms transition in both directions. 建议
            joyKnobGroup.alpha = Mathf.MoveTowards(joyKnobGroup.alpha, active ? .75f : .38f,
                (.75f - .38f) * Time.unscaledDeltaTime / .12f);
        }

        void RenderMinimap()
        {
            // indoors a map of one room says nothing (Animal Crossing hides it too): drop it and slide the clock left
            bool indoor = session.Area?.Id == "house";
            if (miniRoot && miniRoot.gameObject.activeSelf == indoor)
            {
                miniRoot.gameObject.SetActive(!indoor);
                // 12-13 (QW, owner feedback): 压缩状态和菜单，按安全区网格留出世界视野。 建议
                if (statusRt) statusRt.anchoredPosition = new Vector2(indoor ? 3 * GridStep : 21 * GridStep, statusRt.anchoredPosition.y);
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
            // 12-13 (QW, owner feedback): 压缩状态和菜单，按安全区网格留出世界视野。 建议
            return RoundKey(tray, "button " + caption, Kit(icon), caption, act, i * MenuPitch, 0, MenuPitch, floating: true);
        }
        static Color ActionTint(Color tint) => Color.Lerp(tint, Hex("FFF5DB", .76f), .61f);
        static Image ActionFace(Transform parent, string name, Color tint)
        {
            var rim = Panel(parent, "action rim", Hex("FFF6DF", .78f), FlatCircle, false)
                .Middle(0, 2.5f * GridStep, 13.5f * GridStep, 13.5f * GridStep);
            var plate = Panel(rim, name, ActionTint(tint), FlatCircle, false);
            plate.rectTransform.Fill(5);
            return plate;
        }

        void ShowVerb(string verb)
        {
            // 12-12 (QT, precision round): Clear stale pulses on a lost prompt even if the last matching spot is shown again. 建议
            bool bite = spot.kind == "fish" && verb == "收竿" && spot.label == "!";
            if (biteAlert.gameObject.activeSelf != bite || biteRing.gameObject.activeSelf != bite)
            {
                biteAlert.gameObject.SetActive(bite); biteRing.gameObject.SetActive(bite);
            }
            if (shownKind != spot.kind || shownDetail != spot.label || shownVerb != verb)
            {
                shownDetail = spot.label;
                string hint = ActionDetail(spot);
                actionHint.gameObject.SetActive(!string.IsNullOrEmpty(hint));
                if (!string.IsNullOrEmpty(hint))
                {
                    actionHintText.text = hint;
                    // 12-13 (QW, owner feedback): 压缩状态和菜单，按安全区网格留出世界视野。 建议
                    actionHint.sizeDelta = new Vector2(Mathf.Clamp(GridCeil(actionHintText.GetPreferredValues(hint).x + 4 * GridStep), 11 * GridStep, 56 * GridStep), 5 * GridStep);
                }
            }
            // Nearby companions can offer different foods under the same verb.
            string food = verb == "喂食" ? spot.data as string : null;
            if (shownVerb == verb && shownKind == spot.kind && shownFood == food) return;
            shownFood = food;
            shownKind = spot.kind;
            shownVerb = verb; actionText.text = verb;
            var s = verb switch
            {
                "喝茶" => Kit("act_tea"),
                "摸摸" => Kit("hud_pets"),
                "喂食" => Icon(food) ?? Icon("item_berry"),
                "陪它休息" or "起身" => Icon("item_furn_petbed"),
                "看一眼" => Kit5("icon_compass"),
                "看信" => Kit("hud_mail") ?? Icon("item_letter"),
                "看手记" => Kit5("icon_book_open"),
                "收下礼物" => Kit5("icon_gift"),
                "开灯" or "关灯" => Icon("item_furn_lamp"),
                "驱散" or "驱散浓雾" => Kit("sparkle"),
                _ when spot.kind == "fish" => Icon("item_rod") ?? Icon("item_fish"),
                _ when spot.kind is "home" or "bridge" => Kit("act_build"),
                _ => Kit(ActionIcon(verb))
            };
            actionIcon.sprite = s; actionIcon.enabled = s;
            actionPlate.color = ActionTint(spot.kind == "fish" || verb.Contains("睡") ? Sky :
                verb.Contains("砍") || verb.Contains("敲") ? Hex("EAB477") : Hex("BBD99E"));
            // A label-only action uses the centre of the key rather than leaving an empty picture above it.
            ((RectTransform)actionPlate.transform.parent).anchoredPosition = s ? Vector2.up * (2.5f * GridStep) : Vector2.zero;
            actionText.Pad(GridStep, s ? 0 : GridStep, GridStep, s ? 14 * GridStep : GridStep);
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
            if (s.kind == "lighthouse" && s.verb == "驱散浓雾") return "每弹先沾光，再撞雾罩";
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
            // 12-13 (QW, owner feedback): 生命和饥饿值共用查看时间。 建议
            hpBar.value.transform.parent.gameObject.SetActive(Time.time < peekUntil || p.hp < p.hpMax * .25f);
            hungerBar.value.transform.parent.gameObject.SetActive(Time.time < peekUntil || p.hunger < p.hungerMax * .25f);
        }
        void RefreshHud()
        {
            var s = session.S; RefreshClock();
            SetBar(hpBar, s.player.hp / (float)Mathf.Max(1, s.player.hpMax), $"{s.player.hp}/{s.player.hpMax}");
            SetBar(hungerBar, s.player.hunger / (float)Mathf.Max(1, s.player.hungerMax), $"{s.player.hunger}/{s.player.hungerMax}");
            if (lastClover != s.clover)
            {
                cloverText.text = s.clover.ToString();
                float width = Mathf.Clamp(GridCeil(cloverText.GetPreferredValues().x) + 7 * GridStep, 12 * GridStep, 20 * GridStep);
                ((RectTransform)cloverText.transform.parent).SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            }
            // 12-13 (QW, owner feedback): 余额变化采用与 HUD 动画一致的游戏时间。 建议
            if (lastClover >= 0 && s.clover > lastClover) wiggleUntil = Time.time + .35f;
            lastClover = s.clover; UpdateBarLabels();
            partyDot.SetActive(s.pets.Any(p => Attention(s, p))); RefreshGoal();
            if (openPanel != null && !(openPanel is "report" or "battle" or "ending" or "endingPhoto")) Fill(openPanel);
        }

        // 12-13 (QW, owner feedback): 短通知使用面板原有顶距，长通知才为额外的行让位。 建议
        void FitModal()
        {
            if (!modalSafe) return;
            // 12-13 (QX-U r2): 优先利用上下余量平移面板，长回执才缩放安全区。 建议
            FitSafe(modalSafe);
            if (toasts.Count == 0) return;
            float height = box && box.parent == modalSafe && box.name == "panel" ? box.rect.height : 98 * GridStep;
            float gap = Mathf.Max(0, safe.rect.height - height * modalSafe.localScale.y) * .5f;
            float extra = Mathf.Max(0, toasts[0].r.rect.height + 12 - gap);
            if (extra <= gap) modalSafe.anchoredPosition = Vector2.down * extra;
            else FitSafe(modalSafe, extra * 1.1f);
        }
        // 12-13 (QX-U r2): 同页同帧的操作和奖励合并，跨页或切场清除旧提示。 建议
        string toastPage, toastArea, toastText;
        int toastFrame = -1; float toastBorn;
        void RetireToasts()
        {
            while (toasts.Count > 0) RemoveToast(0);
            toastFrame = -1;
        }
        void ShowToast(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            // 12-13 (QX-U r2): 结算同步回执由结果列表接住，避免重复浮层遮挡目标。
            if (battleView && battleView.CollectReceipt(text)) return;
            // 12-13 (QX-U r2): 保留同一操作的奖励回执，去除重复消息。 建议
            text = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (toastFrame == Time.frameCount && toastPage == openPanel && toastArea == session.Area?.Id)
                text = toastText == text ? text : toastText + " · " + text;
            toastText = text; toastPage = openPanel; toastArea = session.Area?.Id; toastFrame = Time.frameCount;
            while (toasts.Count > 0) RemoveToast(0);
            toastRoot.SetAsLastSibling();
            // 12-12 (QT, precision round): Separate the reward seal from the paper and highlight friendship gains without altering toast copy. 建议
            bool bond = text.Contains("好感 +");
            // 12-13 (QW, owner feedback): 图标完全收进短纸签，按实际文本宽度和行高测量。 建议
            var r = Panel(toastRoot, "toast", Color.white, bond ? RequestCard : GoalWash, false).rectTransform;
            var stamp = Rect("medallion", r).Dock(0, .5f, 0, .5f, 14, 0, 42, 42);
            if (toastLook) KitGlyph(stamp, "look", toastLook).rectTransform.Fill(-3);
            else KitImage(stamp, bond ? "heart" : text.Contains("四叶草") ? "clover" : "orn_sprout", 42).rectTransform.Fill();
            var t = Label(r, text, FsSub, bond ? Hex("925414") : WoodDark, true); t.richText = false;
            t.Pad(66, 6, 22, 4);
            float preferred = GridCeil(t.GetPreferredValues(text).x + 96);
            float w = Mathf.Clamp(preferred, 19 * GridStep, Mathf.Min(96 * GridStep, safe.rect.width - 8 * GridStep));
            float h = Mathf.Max(54, Mathf.Ceil(t.GetPreferredValues(text, w - 88, 0).y + 12));
            r.Dock(.5f, 1, .5f, 1, 0, 0, w, h);
            var g = r.gameObject.AddComponent<CanvasGroup>(); g.alpha = 0; g.interactable = g.blocksRaycasts = false;
            // 12-13 (QW, owner feedback): 按游戏帧计时，慢速截屏不跳过提示。 建议
            toastBorn = Time.time; toasts.Add((r, g, Time.time + ToastLife));
            FitModal();
        }
        void RemoveToast(int i)
        {
            var r = toasts[i].r; toasts.RemoveAt(i);
            // 12-13 (QW, owner feedback): 移除提示后同步还原面板区域。 建议
            if (r) { r.gameObject.SetActive(false); Destroy(r.gameObject); }
            FitModal();
        }
        void TickToasts()
        {
            // 12-13 (QX-U r2): 场景跳转不延用旧区域的回执。
            if (toasts.Count > 0 && toastArea != session.Area?.Id) RetireToasts();
            for (int i = toasts.Count - 1; i >= 0; i--)
                // 12-13 (QW, owner feedback): 生命周期与淡入淡出使用同一时钟。 建议
                if (Time.time >= toasts[i].until) RemoveToast(i);
            for (int i = 0; i < toasts.Count; i++)
            {
                var (r, g, until) = toasts[i];
                // 12-12 (QR, review round 9): Fit between the clock or fog warning and menu, falling below the row when a long message cannot fit. 建议
                // 12-13 (QW, owner feedback): 淡出与慢速帧同步。 建议
                float left = until - Time.time, enter = Mathf.Clamp01((Time.time - toastBorn) / .16f), exit = Mathf.Clamp01(left / .18f);
                g.alpha = Mathf.SmoothStep(0, 1, Mathf.Min(enter, exit));
                r.localScale = Vector3.one * Mathf.Lerp(.96f, 1, g.alpha);
                float x = 0, y = 0;
                if (hudRoot.gameObject.activeSelf)
                {
                    float room = (safe.rect.width - r.rect.width) * .5f;
                    float min = statusRt.anchoredPosition.x + statusRt.rect.width + (nightStrip.gameObject.activeSelf ? 352 : 0) + 16 - room;
                    // 12-12 (QT, precision round): Respect the new outer inset and the entire right-hand button row. 建议
                    float max = room - MenuPitch * 3 - 42;
                    // 12-12 (QR, review round 9): Avoid the expanded tray and the goal even when long toast text needs the next row. 建议
                    if (min <= max) x = Mathf.Clamp(0, min, max);
                    else
                    {
                        // 12-12 (QT, precision round): Leave a gap beside the objective and the wider currency pill. 建议
                        float inset = goalCard.gameObject.activeSelf ? goalCard.rect.width + 76 : 28;
                        float right = moreTray.gameObject.activeSelf ? MenuPitch * 5 + 46 : 266;
                        if (inset + right <= room * 2) { x = Mathf.Clamp(0, inset - room, room - right); y = -168; }
                        else y = moreTray.gameObject.activeSelf ? -378 : -334;
                    }
                }
                // 12-12 (QT, precision round): Avoid stacking the fishing instruction underneath an incoming reward. 建议
                if (hudRoot.gameObject.activeSelf && biteAlert.gameObject.activeSelf && y < 0) y = Mathf.Min(moreTray.gameObject.activeSelf ? -404 : -326, y);
                // 12-13 (QW, owner feedback): 入场只在 HUD 上滑动，弹窗通知固定在预留行。 建议
                r.anchoredPosition = new Vector2(x, y - (hudRoot.gameObject.activeSelf ? (1 - enter) * 8 : 0));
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
                // 12-13 (QX-U r2): 新页面重新建立选择和撤销范围。
            // 12-13 (QX-U r3): A reopened storage sheet starts at the first visible item.
            RetireToasts(); undoMove = null; moveEcho = storagePreview = null; onlyReady = false; selectedFood = null;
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
            // 12-13 (QX-U r2): 本帧完成的操作回执保留，旧页面提示退出。
            if (toastFrame != Time.frameCount) RetireToasts();
            undoMove = null;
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
            haze.Hide();
            if (box) { box.gameObject.SetActive(false); Destroy(box.gameObject); }
            box = null;
        }
        RectTransform NewBox(string title, Vector2 size)
        {
            // 12-12 (QT, precision round): Use one full-bleed dimmer, a separate sheet and one break-out heading. Keep legacy tab headers clear. 建议
            RetireBox();
            dim.color = haze.Show() ? Color.clear : Scrim;      // 12-24 (Claude): a soft picture of the place, not the sharp world under a grey sheet
            // 12-13 (QW, owner feedback): 统一弹窗边距、标题与列表纵向节奏。 建议
            size = new Vector2(GridCeil(size.x), GridCeil(size.y));
            // 12-13 (QW, owner feedback): 通知还在显示时，切换页面也重新计算留白。 建议
            // 12-24 (Claude): the companion page keeps its open layout without a sheet, on the soft picture of the place. The bright painted meadow
            // was louder than the companion in front of it. 建议
            bool meadow = openPanel == "party";
            var sheet = meadow ? Panel(modalSafe, "panel", Color.clear, FlatSmall) : Framed(modalSafe, "panel");
            box = sheet.Middle(0, 0, size.x, size.y);
            if (toasts.Count > 0) FitModal();
            bool store = openPanel is "shop" or "seeds";
            if (store)
            {
                int n = openPanel == "shop" ? 18 : 16;
                // 12-13 (QX-U r3): End the awning before the wallet and close key, even at high dpi. 建议
                float w = (size.x - 28 - ControlSize - 30 * GridStep) / n;
                for (int i = 0; i < n; i++)
                    Panel(box, "canopy", i % 2 == 0 ? Hex("EEAA98") : Milk, Awning, false).TopL(28 + i * w, 1, w, 68);
            }
            {
                bool centre = openPanel is "confirm" or "leave";
                string icon = store ? "hud_shop" : openPanel switch
                {
                    // 12-12 (QT, precision round): Give each remaining sheet its own existing action seal. 建议
                    // 12-13 (QW, owner feedback): 飘带用菜单里的伙伴爪印。
                    "bag" => "hud_bag", "goals" => "hud_quest", "daily" => "hud_daily", "craft" => "hud_craft",
                    "storage" => "act_chest", "ship" => "act_ship", "camp" => "act_fire", "works" => "act_build",
                    // 12-24 (Claude): the sprout stood for four pages that have a sign of their own
                    "party" => "hud_pets", "dock" => "act_airship", "repair" => "act_build", "expand" => "act_hoe", "research" or "dex" or "fish" => "hud_dex", "settings" => "hud_settings",
                    "report" => "hud_daily",
                    "confirm" or "leave" => "badge_exclaim_circle", _ => "orn_sprout"
                };
                // 12-12 (QT, precision round): Use the resident portrait on the workbench with the hammer as fallback. 建议
                // 12-13 (QW, owner feedback): 统一弹窗边距、标题与列表纵向节奏。 建议
                var header = Ribbon(box, title, icon, Mathf.Clamp(GridCeil(27 * GridStep + title.Length * (FsTitle * TextScale + 1)), 40 * GridStep, size.x - 24 * GridStep), centre);
                if (openPanel == "works" && header.Find("emblem/icon") is RectTransform stamp)
                {
                    var img = stamp.GetComponent<Image>();
                    img.sprite = Kit6("npc_ali") ?? Resources.Load<Sprite>("Icons/Npcs/npc_ali") ?? img.sprite; stamp.Fill(4);      // his face, not a tiny standing figure
                }
            }
            // 12-13 (QW, owner feedback): 统一弹窗边距、标题与列表纵向节奏。 建议
            // 12-13 (QX-U r2): 关闭热区与表单共用行高，其他旧页面保留原有锚点。 建议
            float closeSize = openPanel is "party" or "bag" or "storage" or "shop" or "craft" or "ship" or "seeds" or "settings" or "works" or "research" or "confirm" or "expand" or "repair"
                ? ControlSize : Target;
            if (openPanel != "report") CloseButton(box, Close, closeSize).TopR(GridStep, 0, closeSize, closeSize);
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
            // 12-13 (QW, owner feedback): 统一弹窗边距、标题与列表纵向节奏。 建议
            var view = Rect("list", b).Pad(4 * GridStep, 4 * GridStep, 4 * GridStep, top);
            view.gameObject.AddComponent<RectMask2D>(); view.gameObject.AddComponent<Image>().color = Color.clear;
            var content = Rect("content", view);
            content.anchorMin = new Vector2(0, 1); content.anchorMax = Vector2.one; content.pivot = new Vector2(.5f, 1);
            content.offsetMin = content.offsetMax = Vector2.zero;
            var vl = content.gameObject.AddComponent<VerticalLayoutGroup>();
            // 12-13 (QW, owner feedback): 统一弹窗边距、标题与列表纵向节奏。 建议
            vl.spacing = GridStep; vl.childControlHeight = false; vl.childControlWidth = true; vl.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var sr = view.gameObject.AddComponent<ScrollRect>();
            sr.viewport = view; sr.content = content; sr.horizontal = false; sr.movementType = ScrollRect.MovementType.Clamped; sr.scrollSensitivity = 40;
            ScrollFade.Add(sr, 4 * GridStep);
            return content;
        }
        // 12-12 (QT, precision round): Split workbench costs into measured material chips, reusing live counts and eligibility. 建议
        // 12-13 (QX-U r2): 工程按原成本给出持有量与差额，未完成的前提优先显示。 建议
        // 12-13 (QX-U r3): Each cost carries the stock, deficit and its own item or currency art. 建议
        void ProjectRow(RectTransform list, string icon, string title, string detail, Progress.Cost cost,
            string verb, Action act, bool enabled, bool primary = false)
        {
            // 12-24 (Claude): one line per cost: picture, name, have/need. Only the figure that is short is red, and the store at home is named
            // only where it can help. Every chip used to carry a second line with a verdict, eleven times on one page. 建议
            var s = session.S;
            float g = GridStep, h = ControlSize, width = list.rect.width - 43*g;
            var costs = new List<(string id, int have, int need, int stored)>();
            if (cost != null)
            {
                if (cost.clover > 0) costs.Add((null, s.clover, cost.clover, 0));
                foreach (var kv in cost.items)
                {
                    int have = Inventory.CountOf(s.inventory, kv.Key);
                    costs.Add((kv.Key, have, kv.Value, have >= kv.Value ? 0 : Goals.SupplyGap(s, kv.Key, have, kv.Value).stored));
                }
            }
            bool shelf = costs.Any(c => c.stored > 0);
            float block = costs.Count == 0 ? 6*g : shelf ? 18*g : 14*g;
            var row = ListRow(list, "project " + title, Mathf.Max(block + 4*g, h), enabled);
            KitGlyph(row, "icon", Icon(icon)).Dock(0, .5f, 0, .5f, 2*g, 0, 10*g, 10*g);
            float y = (row.sizeDelta.y - block)*.5f;
            string line = string.IsNullOrEmpty(detail) ? title : $"{title}　<color=#{ColorUtility.ToHtmlStringRGB(Muted)}>{SmallRun(detail)}</color>";
            Single(Label(row, line, FsBody, WoodDark, true, TextAlignmentOptions.Left)).TopL(15*g, y, width, 6*g);
            float pitch = Mathf.Min(27*g, width / Mathf.Max(1, costs.Count)), wide = pitch - g, art = 5*g;
            for (int i = 0; i < costs.Count; i++)
            {
                var (id, have, need, stored) = costs[i];
                float x = 15*g + i*pitch;
                var chip = Panel(row, "cost", enabled ? CreamDark : Milk, Capsule, false).TopL(x, y + 7.4f*g, wide, 6.6f*g);
                string figure = $"<color=#{(have >= need ? "507341" : "A8452F")}>{have}</color>/{need}";
                var text = Single(Label(chip, (id == null ? "" : Name(id) + " ") + figure, FsSub, WoodDark, true, TextAlignmentOptions.Left));
                float run = Mathf.Min(wide - art - 2.6f*g, Mathf.Ceil(text.GetPreferredValues(text.text).x) + 4), start = (wide - art - .8f*g - run)*.5f;
                var picture = id == null ? Clover(chip, art) : KitGlyph(chip, "material", Icon(id)).rectTransform;
                picture.Dock(0, .5f, 0, .5f, start, 0, art, art);
                text.Dock(0, .5f, 0, .5f, start + art + .8f*g, 0, run, 5*g);
                if (stored > 0) Single(Label(row, $"仓库有 {stored}", FsMin, Muted)).TopL(x, y + 14.2f*g, wide, 3.8f*g);
            }
            if (verb == null) return;
            var key = Button(row, verb, primary && enabled ? Yellow : enabled ? Grass : Cream, WoodDark, FsBody, act);
            key.Dock(1, .5f, 1, .5f, -2*g, 0, 25*g, h).Slim();
            key.interactable = enabled;
        }
        static string Name(string id) => GameData.Item(id)?.name ?? id;
    }
}
