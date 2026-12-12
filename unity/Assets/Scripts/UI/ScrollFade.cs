// A soft fade at the bottom of a vertical list that only shows while there is more to scroll (11-27 review: the shop's
// last row was cut by a hard edge and read as a layout bug). Sits over the list, never catches touches.
using UnityEngine;
using UnityEngine.UI;

namespace Lingmu.UI
{
    public class ScrollFade : MonoBehaviour
    {
        ScrollRect sr; Image fade; static Sprite ramp;

        public static void Add(ScrollRect sr, Color paper, float height = 72)
        {
            var go = new GameObject("scroll fade", typeof(RectTransform));
            var rt = (RectTransform)go.transform; rt.SetParent(sr.transform, false);
            rt.anchorMin = new Vector2(0, 0); rt.anchorMax = new Vector2(1, 0); rt.pivot = new Vector2(.5f, 0);
            rt.offsetMin = Vector2.zero; rt.offsetMax = new Vector2(0, height);
            var f = go.AddComponent<ScrollFade>(); f.sr = sr;
            f.fade = go.AddComponent<Image>(); f.fade.sprite = Ramp(); f.fade.color = paper; f.fade.raycastTarget = false;
            f.fade.enabled = false;
        }

        static Sprite Ramp()
        {
            if (ramp) return ramp;
            const int n = 32; var tex = new Texture2D(1, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            for (int y = 0; y < n; y++) { float t = 1 - (y + .5f) / n; tex.SetPixel(0, y, new Color(1, 1, 1, t * t * (3 - 2 * t))); }
            tex.Apply();
            return ramp = Sprite.Create(tex, new Rect(0, 0, 1, n), new Vector2(.5f, .5f), 100);
        }

        // 12-12 (QR, review round 9): Show the scroll cue before screenshots and avoid changing sibling order every frame. 建议
        void Update()
        {
            if (!sr || !sr.content) return;
            var view = (RectTransform)sr.transform;
            bool more = sr.content.rect.height > view.rect.height + 4 && sr.verticalNormalizedPosition > .02f;
            // 12-12 (QR, review round 9): The fade is added after the content and cannot intercept a tap. 建议
            if (fade.enabled != more) fade.enabled = more;
        }
    }
}
