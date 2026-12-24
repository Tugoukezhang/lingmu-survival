// 2026-12-23 (Claude, owner: "主界面暖云和主界面动画……噪点实在太多了"): the name of the game in five clean layers (tools/ui/wordmark.py) that
// come together: 暖 lands, the sun rises behind it, 云 follows, the little cloud drifts in; afterwards the sun breathes and the cloud rides
// the wind. Sizes and places are those of the picture it is cut from, 1774 x 887.
using UnityEngine;
using UnityEngine.UI;

namespace Lingmu.UI
{
    sealed class WordmarkShow : MonoBehaviour
    {
        const float W = 1774, H = 887;
        // layer, its window in the picture (x, y from above, w, h), when it comes in (s)
        static readonly (string name, float x, float y, float w, float h, float at)[] Layers =
        {
            ("Mark_rays", 227, -4, 268, 184, .74f), ("Mark_sun", 315, 73, 268, 204, .44f), ("Mark_warm", 60, 87, 892, 788, 0), ("Mark_cloudy", 866, 197, 860, 648, .16f), ("Mark_cloud", 1025, 40, 704, 232, .62f)
        };
        readonly RectTransform[] parts = new RectTransform[5]; readonly Image[] inks = new Image[5]; readonly Vector2[] seat = new Vector2[5];
        float t0, k;
        bool still;

        public static WordmarkShow Create(RectTransform parent, float width, bool arrive)
        {
            foreach (var l in Layers) if (!Resources.Load<Sprite>("UI/Title/" + l.name)) return null;
            var root = UiKit.Rect("title_logo", parent); root.sizeDelta = new Vector2(width, width * H / W);
            var s = root.gameObject.AddComponent<WordmarkShow>(); s.k = width / W; s.still = !arrive; s.t0 = Time.unscaledTime;
            for (int i = 0; i < Layers.Length; i++)
            {
                var l = Layers[i]; var r = s.parts[i] = UiKit.Rect(l.name, root); var im = s.inks[i] = r.gameObject.AddComponent<Image>();
                im.sprite = Resources.Load<Sprite>("UI/Title/" + l.name); im.raycastTarget = false; im.preserveAspect = false;
                r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(.5f, i == 1 || i == 0 ? 0 : .5f);
                r.sizeDelta = new Vector2(l.w, l.h) * s.k;
                r.anchoredPosition = s.seat[i] = new Vector2(l.x + l.w * .5f, -(l.y + l.h * (1 - r.pivot.y))) * s.k;
            }
            s.Pose();
            return s;
        }

        static float Out(float u) { u = Mathf.Clamp01(u); return 1 - (1 - u) * (1 - u) * (1 - u); }
        static float Back(float u) { u = Mathf.Clamp01(u) - 1; return 1 + 2.5f * u * u * u + 1.5f * u * u; }
        void Update() => Pose();
        void Pose()
        {
            float t = still ? 99 : Time.unscaledTime - t0 - .12f, now = Time.unscaledTime;
            for (int i = 0; i < parts.Length; i++)
            {
                float u = (t - Layers[i].at) / (i == 1 ? .85f : .55f); var off = Vector2.zero; float size = 1, ink = Out(u * 1.8f), turn = 0;
                switch (i)
                {
                    case 0: size = Back(u) * (1 + .035f * Mathf.Sin(now * 1.5f)); ink *= .90f + .10f * Mathf.Sin(now * 1.5f); break;      // the rays shoot up, then breathe
                    case 1: off.y = (1 - Out(u)) * -Layers[1].h * .8f + 3 * Mathf.Sin(now * .75f); break;                                   // the sun rises behind 暖
                    case 4: off.x = (1 - Out(u)) * 190 + 7 * Mathf.Sin(now * .52f); off.y = 3.5f * Mathf.Sin(now * .83f); break;              // the cloud rides the wind
                    default: size = u >= 1 ? 1 : .82f + .18f * Back(u); off.y = (1 - Out(u)) * 34; break;
                }
                parts[i].anchoredPosition = seat[i] + off * k; parts[i].localScale = new Vector3(size, size, 1); parts[i].localRotation = Quaternion.Euler(0, 0, turn);
                inks[i].color = new Color(1, 1, 1, ink);
            }
        }
    }
}
