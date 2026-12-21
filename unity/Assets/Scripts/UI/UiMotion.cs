// Small UI motions (docs/19 第四节 5 动效和手感), all in unscaled time so they keep moving while the game is paused:
//   Bob    — floats up and down (title logo, island, airship, pets)
//   Drift  — slides sideways and wraps around (clouds)
//   Pulse  — breathes in scale (red dots, the start button, the action button when it can be used)
// 12-12 (QR, review round 9): Short unscaled panel transitions also run while gameplay is paused. 建议
//   PopIn  — ease a readable panel into place
//   Spin   — turns slowly (the rays behind a celebration)
//   Press  — a button shrinks a little while held and springs back
using UnityEngine;
using UnityEngine.EventSystems;
// 12-12 (QR, review round 9): Use native graphic hit padding so extending a target adds no draw calls. 建议
using UnityEngine.UI;

namespace Lingmu.UI
{
    public class UiMotion : MonoBehaviour
    {
        public enum Kind { Bob, Drift, Pulse, PopIn, Spin }
        public Kind kind;
        public float amount = 8, speed = 1, phase;   // Bob: px; Drift: px per second (wraps over `range`); Pulse: scale (0.06 = ±6 %)
        public float range = 2400;
        RectTransform rt; Vector2 home; float t0; CanvasGroup group;

        public static UiMotion Add(Component c, Kind kind, float amount, float speed = 1, float phase = 0)
        {
            var m = c.gameObject.AddComponent<UiMotion>();
            m.kind = kind; m.amount = amount; m.speed = speed; m.phase = phase;
            return m;
        }
        public static void Bob(Component c, float px, float speed = 1, float phase = 0) => Add(c, Kind.Bob, px, speed, phase);
        public static void Pulse(Component c, float scale = 0.06f, float speed = 1.6f) => Add(c, Kind.Pulse, scale, speed);
        public static void Drift(Component c, float pxPerSecond, float range) { var m = Add(c, Kind.Drift, pxPerSecond); m.range = range; }
        // 12-12 (QR, review round 9): Start during construction, keep the first frame legible, and reuse a running tween on rapid taps. 建议
        bool closing, discard;
        float initialAlpha, initialScale;
        // 12-12 (QR, review round 9): Keep the transition local to its owning overlay. 建议
        static void Transition(Component layer, RectTransform face, bool close, bool remove)
        {
            var m = layer.GetComponent<UiMotion>();
            if (!m || m.kind != Kind.PopIn) m = Add(layer, Kind.PopIn, 0);
            m.rt = face; m.t0 = Time.unscaledTime;
            m.group = m.GetComponent<CanvasGroup>();
            if (!m.group) m.group = m.gameObject.AddComponent<CanvasGroup>();
            m.closing = close; m.discard = remove;
            m.initialAlpha = close ? m.group.alpha : .72f;
            m.initialScale = close ? face.localScale.x : .965f;
            m.group.blocksRaycasts = m.group.interactable = !close;
            m.enabled = true;
            // 12-12 (QR, review round 9): Apply the initial pose before the next Update. 建议
            m.Step();
        }
        public static void PopIn(Component c) => Transition(c, (RectTransform)c.transform, false, false);

        // 12-12 (QR, review round 9): Fade the full dimmer but shrink only its contents. Release input on the closing frame. 建议
        internal static void PopOut(RectTransform layer, RectTransform face, bool remove = false)
        {
            if (!face || !layer.gameObject.activeInHierarchy) { layer.gameObject.SetActive(false); return; }
            if (face.TryGetComponent<UiMotion>(out var enter) && enter.kind == Kind.PopIn) enter.enabled = false;
            Transition(layer, face, true, remove);
        }
        internal static void Reveal(RectTransform layer)
        {
            if (layer.TryGetComponent<UiMotion>(out var m) && m.closing)
            {
                m.enabled = false; m.closing = false;
                m.group.alpha = 1; m.group.blocksRaycasts = m.group.interactable = true;
            }
            layer.gameObject.SetActive(true);
        }

        void Start()
        {
            // 12-12 (QR, review round 9): Keep the original Add entry point, without resetting a transition already started during layout. 建议
            if (kind == Kind.PopIn) { if (!group) PopIn(this); return; }
            rt = (RectTransform)transform; home = rt.anchoredPosition; t0 = Time.unscaledTime;
        }

        void Update() => Step();

        void Step()
        {
            float t = Time.unscaledTime - t0;
            switch (kind)
            {
                case Kind.Bob: rt.anchoredPosition = home + new Vector2(0, Mathf.Sin((t * speed + phase) * Mathf.PI) * amount); break;
                case Kind.Drift:
                    float x = Mathf.Repeat(home.x + t * amount + range * 0.5f, range) - range * 0.5f;
                    rt.anchoredPosition = new Vector2(x, home.y); break;
                case Kind.Pulse: rt.localScale = Vector3.one * (1 + Mathf.Sin(t * speed * Mathf.PI * 2) * amount); break;
                case Kind.Spin: rt.localEulerAngles = new Vector3(0, 0, -t * amount); break;   // degrees per second
                case Kind.PopIn:
                    // 12-12 (QR, review round 9): Ease out for entry and in for dismissal, both within a fifth of a second. 建议
                    if (!rt) { enabled = false; break; }
                    float k = Mathf.Clamp01(t / (closing ? .12f : .16f));
                    float e = closing ? k * k : 1 - (1 - k) * (1 - k) * (1 - k);
                    rt.localScale = Vector3.one * Mathf.Lerp(initialScale, closing ? .96f : 1, e);
                    group.alpha = Mathf.Lerp(initialAlpha, closing ? 0 : 1, e);
                    if (k >= 1)
                    {
                        enabled = false;
                        // 12-13 (QX-U r2): 入场动画结束后按最终缩放重算一次，避免留下放大的热区。
                        if (!closing)
                        {
                            foreach (var key in rt.GetComponentsInChildren<UiPress>()) key.Fit();
                            foreach (var slider in rt.GetComponentsInChildren<VolumeGrip>()) slider.Fit();
                        }
                        if (closing) { gameObject.SetActive(false); if (discard) Destroy(gameObject); }
                    }
                    break;
            }
        }
    }

    // 12-12 (QT, precision round): Keep the logical hit area fixed while the key compresses. Selection belongs to the view. 建议
    // 12-13 (QX-U r2): 旧布局扩大的相邻热区在中线分开，真实图面优先。
    public class UiPress : UIBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler, ICanvasRaycastFilter
    {
        Button button;
        Graphic hit;
        Image face, shade, glyph;
        TMPro.TextMeshProUGUI label;
        Color normal, ink;
        bool tab, selected, down, disabled;
        float s = 1;
        Vector2 displacement;

        internal void Bind(Image surface, Image shadow, TMPro.TextMeshProUGUI caption, Color bg, bool isTab, bool on)
        {
            // 12-12 (QT, precision round): Pooled snack keys bind while their parent is inactive, before OnEnable.
            button = GetComponent<Button>(); hit = GetComponent<Graphic>();
            face = surface; shade = shadow; label = caption; normal = bg; ink = caption.color;
            tab = isTab; selected = on;
            Paint();
        }
        internal void Select(bool on)
        {
            if (selected == on) return;
            selected = on; Paint();
        }
        internal void Icon(Image art) { glyph = art; Paint(); }
        // 12-13 (QW, owner feedback): 对话卡只在按住或打开分支时反色，移出也恢复。
        bool choice;
        internal void Choice(bool current) { choice = true; selected = current; Paint(); }
        protected override void OnEnable()
        {
            base.OnEnable();
            button = GetComponent<Button>(); hit = GetComponent<Graphic>();
            // 12-12 (QT, precision round): Reconcile a reused battle control before the first render.
            if (face) Paint(); else Fit();
        }
        protected override void Start() { base.Start(); Fit(); }
        protected override void OnRectTransformDimensionsChange() { base.OnRectTransformDimensionsChange(); Fit(); }
        // 12-13 (QX-U r2): 用设备密度及实际父级缩放换算射线，按压位移仍由 Fit 抵消。 建议
        public bool IsPrimary => !tab && !choice && normal.a > 0 && UiKit.Same(normal, UiKit.Yellow);
        internal static float TapSize(Transform parent) =>
            // Round outward in canvas units so subpixel projection cannot shrink the hit box.
            Mathf.Max(UiKit.Target, Mathf.Ceil(UiKit.TapPixels / Mathf.Max(.001f, parent.lossyScale.x)));
        // 12-13 (QX-U r2): 只在图面外的补边命中时比较同级控件，无需逐帧搜集按钮。 建议
        public bool IsRaycastLocationValid(Vector2 point, Camera camera)
        {
            if (!hit || !transform.parent || !isActiveAndEnabled) return true;
            var rect = hit.rectTransform;
            if (RectTransformUtility.RectangleContainsScreenPoint(rect, point, camera)) return true;
            Vector2 centre = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center));
            float distance = (centre - point).sqrMagnitude;
            var parent = transform.parent;
            for (int i = 0; i < parent.childCount; i++)
            {
                var child = parent.GetChild(i);
                if (child == transform || !child.gameObject.activeInHierarchy || !child.TryGetComponent<Selectable>(out var other)
                    || !other.enabled || !child.TryGetComponent<Graphic>(out var g) || !g.enabled || !g.raycastTarget) continue;
                var r = g.rectTransform;
                if (!RectTransformUtility.RectangleContainsScreenPoint(r, point, camera, g.raycastPadding)) continue;
                if (RectTransformUtility.RectangleContainsScreenPoint(r, point, camera)) return false;
                var target = RectTransformUtility.WorldToScreenPoint(camera, r.TransformPoint(r.rect.center));
                float d = (target - point).sqrMagnitude;
                if (d < distance || (Mathf.Approximately(d, distance) && i < transform.GetSiblingIndex())) return false;
            }
            return true;
        }
        internal void Fit()
        {
            if (!hit || !transform.parent || !hit.canvas || hit.canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay) return;
            var r = hit.rectTransform.rect;
            float min = TapSize(transform.parent);
            float x = Mathf.Max(0, min - r.width) * .5f, y = Mathf.Max(0, min - r.height) * .5f;
            // 12-12 (QT, precision round): Invert scale and movement in the raycast padding so a held edge never slips away.
            hit.raycastPadding = new Vector4(r.xMin * (1 - s) - x - displacement.x, r.yMin * (1 - s) - y - displacement.y,
                -r.xMax * (1 - s) - x + displacement.x, -r.yMax * (1 - s) - y + displacement.y) / s;
        }

        // 12-12 (QT, precision round): Shift around the visual centre even for corner-anchored keys. Repaint only on state changes. 建议
        void Paint()
        {
            disabled = button && !button.interactable;
            if (disabled) down = false;
            bool on = selected && !disabled;
            var r = hit.rectTransform;
            // 12-13 (QW, owner feedback): 按下时回弹，选中状态不再挤占相邻触区。 建议
            s = down ? .97f : 1;
            var shift = r.rect.center * (1 - s);
            if (down) shift.y -= 2 * UiKit.Unit;
            r.anchoredPosition += shift - displacement;
            displacement = shift;
            r.localScale = Vector3.one * s;
            Fit();
            if (!face) return;
            // 12-13 (QW, owner feedback): 默认用有细边的奶油纸，深底与浅色文字一起切换。
            // 12-13 (QW, owner feedback): 对话用暖可可选项，按下有压边，已选改为嫩芽色。 建议
            bool dark = choice && !on && !disabled;
            face.sprite = choice && !disabled
                ? UiKit.KeyFace(UiKit.WoodMid, down, on, tab: true)
                : UiKit.KeyFace(normal, down, on, disabled, tab);
            shade.enabled = !disabled;
            // 12-12 (QT, precision round): Pressing softens the halo without shifting the hollow shadow across the face. 建议
            shade.sprite = UiKit.KeyShadow(tab, down);
            // 12-13 (QW, owner feedback): 按下时回弹，选中状态不再挤占相邻触区。 建议
            var tint = shade.color; tint.a = down ? .06f : .12f; shade.color = tint;
            // 12-13 (QW, owner feedback): 深底文字反白，保留其它页签的选中态。
            label.color = disabled ? UiKit.DisabledInk : dark ? UiKit.Ivory : on && tab ? UiKit.WoodDark : ink;
            if (glyph) glyph.color = new Color(1, 1, 1, disabled ? .55f : 1);
        }
        public void OnPointerDown(PointerEventData e)
        {
            if (button && button.IsInteractable() && e.button == PointerEventData.InputButton.Left)
            { down = true; Paint(); }
        }
        public void OnPointerUp(PointerEventData e) => Release();
        public void OnPointerExit(PointerEventData e) => Release();
        void Release() { if (down) { down = false; Paint(); } }
        protected override void OnDisable()
        {
            Release();
            base.OnDisable();
        }
        void Update()
        {
            if (face && disabled == button.interactable) Paint();
        }
    }
}
