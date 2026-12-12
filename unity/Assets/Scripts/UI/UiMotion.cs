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
                        if (closing) { gameObject.SetActive(false); if (discard) Destroy(gameObject); }
                    }
                    break;
            }
        }
    }

    // a button shrinks to 94 % while held (tap feedback on phones, docs/18 动效和手感)
    // 12-12 (QR, review round 9): Keep a 44 dp pad through the press. Use a 360 dp landscape height if hardware density is unavailable. 建议
    public class UiPress : UIBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        Button button;
        Graphic hit;
        float target = 1, s = 1;
        protected override void OnEnable()
        {
            base.OnEnable();
            button = GetComponent<Button>(); hit = GetComponent<Graphic>();
            Fit();
        }
        protected override void Start() { base.Start(); Fit(); }
        protected override void OnRectTransformDimensionsChange() { base.OnRectTransformDimensionsChange(); Fit(); }
        internal static float TapSize(Transform parent)
        {
            float scale = Mathf.Max(.001f, parent.lossyScale.x);
            float dpi = Application.isMobilePlatform ? Screen.dpi : 0;
            return Mathf.Max(UiKit.TouchMin, 44 * (dpi > 0 ? dpi / 160 : Screen.height / 360f) / scale);
        }
        void Fit()
        {
            if (!hit || !transform.parent || !hit.canvas || hit.canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay) return;
            var r = hit.rectTransform.rect;
            float min = TapSize(transform.parent);
            float x = Mathf.Max(0, min - r.width) * .5f, y = Mathf.Max(0, min - r.height) * .5f;
            hit.raycastPadding = new Vector4(r.xMin * (1 - s) - x, r.yMin * (1 - s) - y,
                -r.xMax * (1 - s) - x, -r.yMax * (1 - s) - y) / s;
        }
        // 12-12 (QR, review round 9): Give even a fast tap a down frame, ignore disabled keys and reset recycled controls. 建议
        public void OnPointerDown(PointerEventData e)
        {
            if (button && button.IsInteractable() && e.button == PointerEventData.InputButton.Left)
            {
                target = s = .94f; transform.localScale = Vector3.one * s; Fit();
            }
        }
        public void OnPointerUp(PointerEventData e) => target = 1;
        public void OnPointerExit(PointerEventData e) => target = 1;
        protected override void OnDisable()
        {
            if (s != 1) transform.localScale = Vector3.one;
            target = s = 1;
            base.OnDisable();
        }
        void Update()
        {
            if (s == target) return;
            s = Mathf.MoveTowards(s, target, Time.unscaledDeltaTime * .85f);
            transform.localScale = Vector3.one * s; Fit();
        }
    }
}
