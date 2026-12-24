// 2026-12-24 (Claude, owner: "最为重要的 UI 方面，对比参考还是有小瑕疵"): behind a page lies a soft, light picture of the place, taken once
// when the page opens. The sharp meadow under a grey sheet competed with every card on top of it.
// The world is drawn one more time, small (a few hundred pixels), halved three times and doubled back: no cost while the page stays open.
using UnityEngine;
using UnityEngine.UI;

namespace Lingmu.UI
{
    public class PageHaze : MonoBehaviour
    {
        const float FadeIn = .16f;
        static readonly Color Paper = UiKit.Hex("FFF3DE", .28f);
        static Material ink;
        RawImage view;
        Image wash;
        RenderTexture picture;
        int seen = -9;
        float born;

        internal static PageHaze On(RectTransform layer)
        {
            var r = UiKit.Rect("haze", layer).Fill();
            r.SetAsFirstSibling();
            var h = r.gameObject.AddComponent<PageHaze>();
            h.view = r.gameObject.AddComponent<RawImage>(); h.view.raycastTarget = false; h.view.material = UiKit.Film; h.view.enabled = false;
            h.wash = UiKit.Rect("wash", r).Fill().gameObject.AddComponent<Image>(); h.wash.raycastTarget = false; h.wash.enabled = false;
            return h;
        }

        // A page that brings its own ground (talk, map, furniture, ending) takes the picture away again.
        internal void Hide() { view.enabled = wash.enabled = false; }

        // The companion page adds a breath of the companion's own colour.
        internal void Tint(Color c) { wash.color = c; wash.enabled = view.enabled; }

        // true when there is a picture to lie on
        internal bool Show()
        {
            if (!picture || Time.frameCount - seen > 1)
            {
                if (!Take()) return false;
                born = Time.unscaledTime;
            }
            seen = Time.frameCount;
            view.texture = picture; view.enabled = true;
            Fade();
            return true;
        }

        bool Take()
        {
            var cam = Camera.main;
            if (!ink && Resources.Load<Shader>("Shaders/SoftVeil") is Shader s) ink = new Material(s) { name = "soft veil", hideFlags = HideFlags.HideAndDontSave };
            if (!cam || !cam.isActiveAndEnabled || !ink || Screen.width < 16 || Screen.height < 16) return false;
            const int high = 288;
            int wide = Mathf.Clamp(Mathf.RoundToInt(high * Screen.width / (float)Screen.height), 64, 1024);
            if (!picture || picture.width != wide / 2)
            {
                Release();
                picture = new RenderTexture(wide / 2, high / 2, 0, RenderTextureFormat.ARGB32) { name = "page haze", wrapMode = TextureWrapMode.Clamp };
            }
            var target = cam.targetTexture; var active = RenderTexture.active;
            var shot = RenderTexture.GetTemporary(wide, high, 24, RenderTextureFormat.ARGB32);
            RenderTexture a = Half(wide, high, 2), b = Half(wide, high, 4), c = Half(wide, high, 8);
            ink.SetColor("_Veil", Paper);
            try
            {
                cam.targetTexture = shot; cam.Render(); cam.targetTexture = target;
                Graphics.Blit(shot, a, ink, 0); Graphics.Blit(a, b, ink, 0); Graphics.Blit(b, c, ink, 0);
                Graphics.Blit(c, b, ink, 1); Graphics.Blit(b, a, ink, 1); Graphics.Blit(a, picture, ink, 2);
            }
            finally
            {
                cam.targetTexture = target; RenderTexture.active = active;
                foreach (var t in new[] { shot, a, b, c }) RenderTexture.ReleaseTemporary(t);
            }
            return true;
        }
        static RenderTexture Half(int w, int h, int by)
        {
            var t = RenderTexture.GetTemporary(w / by, h / by, 0, RenderTextureFormat.ARGB32);
            t.filterMode = FilterMode.Bilinear; t.wrapMode = TextureWrapMode.Clamp;
            return t;
        }

        void Fade()
        {
            float k = Mathf.Clamp01((Time.unscaledTime - born) / FadeIn);
            view.color = new Color(1, 1, 1, k * (2 - k));
        }
        void Update()
        {
            if (!view.enabled) return;
            seen = Time.frameCount;
            Fade();
        }
        void Release()
        {
            if (!picture) return;
            picture.Release(); Destroy(picture); picture = null;
        }
        void OnDestroy() => Release();
    }
}
