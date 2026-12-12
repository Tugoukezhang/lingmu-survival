using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Lingmu.UI
{
    public static class UiKit
    {
        public const float FsTitle = 40, FsBody = 32, FsSub = 28, FsMin = 26, TouchMin = 88;
        public static float TextScale => Prefs.LargeText ? 1.15f : 1f;

        public static Color Hex(string h, float a = 1)
        {
            ColorUtility.TryParseHtmlString("#" + h, out var c);
            c.a = a;
            return c;
        }

        public static readonly Color HudGlass = new Color(1, 252f / 255, 245f / 255, .28f);
        public static readonly Color WoodDark = Hex("463931"), WoodMid = Hex("765a46"),
            Cream = Hex("fbf6ea"), CreamDark = Hex("ede5d3"), Grass = Hex("7da862"),
            GrassDark = Hex("507341"), Yellow = Hex("f3c950"), Ink = Hex("493e36"),
            Red = Hex("df6a53"), Orange = Hex("e7a162"), Sky = Hex("a4c7d5");
        public static readonly Color Edge = Hex("6b4e3d"), Picked = Hex("f7e6b6");
        internal static readonly Color Milk = Hex("fffaf2"), Muted = Hex("6c5d50"), Rule = Hex("ddd1bc");
        // 12-12 (QR, review round 9): Use a single fine warm line and related radii, leaving the strongest contrast for type. 建议
        const float Stroke = 2.4f, Corner = 22, SheetCorner = 30;
        static readonly Color rim = Hex("cbb298"), seam = Hex("dfcdb6"), paper = Hex("f6efdf"), oat = Hex("eee8dc");
        static readonly Dictionary<string, Sprite> shapes = new Dictionary<string, Sprite>();
        static readonly HashSet<Sprite> capsules = new HashSet<Sprite>();

        // A 128-unit design square at two texels per canvas unit. Only edge texels need
        // the 4 x 4 integration. Integrate premultiplied colour, store straight RGBA.
        const int N = 256;
        // 12-12 (QR, review round 9): Bake depth into the cached sheet slice only, with no button lip or bevel. 建议
        enum Finish { Flat, Frame, Stroke, Fade }
        delegate Color InkAt(float x, float y, out float nearestEdge);

        static Sprite TextureSprite(string key, Color32[] pixels, Vector4 border, float ppu)
        {
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false)
            {
                name = key, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
            };
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            var s = Sprite.Create(tex, new UnityEngine.Rect(0, 0, N, N), new Vector2(.5f, .5f),
                ppu, 0, SpriteMeshType.FullRect, border);
            s.name = key;
            shapes[key] = s;
            return s;
        }

        static Sprite Raster(string key, InkAt sample, Vector4 border, float ppu)
        {
            var px = new Color32[N * N];
            for (int j = 0; j < N; j++)
                for (int i = 0; i < N; i++)
                {
                    float x = (i + .5f) * .5f, y = (j + .5f) * .5f;
                    var c = sample(x, y, out float e);
                    if (e <= .36f)
                    {
                        float r = 0, g = 0, b = 0, a = 0;
                        for (int v = 0; v < 4; v++)
                            for (int u = 0; u < 4; u++)
                            {
                                var p = sample(x + (u - 1.5f) * .125f, y + (v - 1.5f) * .125f, out _);
                                a += p.a; r += p.r * p.a; g += p.g * p.a; b += p.b * p.a;
                            }
                        if (a > 0) c = new Color(r / a, g / a, b / a, a / 16);
                        else c.a = 0;
                    }
                    px[j * N + i] = c;
                }
            return TextureSprite(key, px, border, ppu);
        }

        static Sprite Surface(string key, float radius, Color fill, Finish mode = Finish.Flat,
            Color stroke = default, float line = 0, bool capsule = false, bool whole = false)
        {
            if (shapes.TryGetValue(key, out var cached) && cached) return cached;
            // 12-12 (QR, review round 9): Reserve one small shadow gutter, offset toward the floor. 建议
            bool frame = mode == Finish.Frame;
            float side = frame ? 6 : 0, bottom = frame ? 10 : 0, top = frame ? 2 : 0;
            float cy = (128 + bottom - top) * .5f;
            float kx = 64 - side - radius, ky = (128 - bottom - top) * .5f - radius;
            Color shade = new Color(.23f, .17f, .13f, 0);
            // 12-12 (QR, review round 9): Keep the falloff outside the face so the centre stays matte. 建议
            const float blur = 6, drop = 4;
            float D(float x, float y)
            {
                float a = Mathf.Abs(x - 64) - kx, b = Mathf.Abs(y - cy) - ky;
                float dx = Mathf.Max(a, 0), dy = Mathf.Max(b, 0);
                return Mathf.Sqrt(dx * dx + dy * dy) + Mathf.Min(Mathf.Max(a, b), 0) - radius;
            }

            Color Sample(float x, float y, out float e)
            {
                float d = D(x, y);
                e = Mathf.Abs(d);
                if (d > 0)
                {
                    // 12-12 (QR, review round 9): Sample one soft, warm shadow in the nine-slice, without a duplicate UI mesh. 建议
                    if (frame)
                    {
                        var sh = shade;
                        sh.a = .15f * (1 - Mathf.SmoothStep(0, 1, D(x, y + drop) / blur));
                        return sh;
                    }
                    var outside = mode == Finish.Stroke ? stroke : fill;
                    outside.a = 0;
                    return outside;
                }
                float depth = -d;
                switch (mode)
                {
                    // 12-12 (QR, review round 9): Use the same antialiased contour on panels, insets and keys. 建议
                    case Finish.Frame:
                    case Finish.Stroke:
                        e = Mathf.Min(e, Mathf.Abs(depth - line));
                        return depth < line ? stroke : fill;
                    case Finish.Fade:
                        var c = fill;
                        c.a *= Mathf.Lerp(1, .2f, Mathf.SmoothStep(0, 1, x / 128));
                        return c;
                    default: return fill;
                }
            }

            float B(float margin) => Mathf.Min(127, Mathf.Ceil((radius + margin + 1) * 2));
            var border = whole ? Vector4.zero : new Vector4(B(side), B(bottom), B(side), B(top));
            var result = Raster(key, Sample, border, 200);
            if (capsule) capsules.Add(result);
            return result;
        }

        // 12-12 (QR, review round 9): Tinted cards use the same profile as the neutral paper. 建议
        public static Sprite FlatRound => Surface("round", Corner, Color.white, Finish.Stroke, seam, Stroke);
        public static Sprite FlatSmall => Surface("small", 14, Color.white);
        public static Sprite FlatCircle => Surface("disc", 64, Color.white, whole: true);
        public static Sprite Round => FlatRound;
        public static Sprite RoundSmall => FlatSmall;
        public static Sprite Circle => FlatCircle;
        // 12-12 (QR, review round 9): Keep the hand-painted glyphs, with repeatable contours behind them. 建议
        // Shared art caches.
        static readonly Dictionary<string, Sprite> kit4 = new Dictionary<string, Sprite>();
        static readonly Dictionary<string, Sprite> kit5 = new Dictionary<string, Sprite>();
        internal static Sprite Kit4(string name) => Load(kit4, "UI/Kit4/", name);
        public static Sprite Kit5(string name) => Load(kit5, "UI/Kit5/", name);
        // 12-12 (QR, review round 9): Quiet inner cards, recessed empty slots and a honey selection share the same cut. Only floating sheets cast a shadow. 建议
        public static Sprite PanelFrame => Surface("panel", SheetCorner, Cream, Finish.Frame, rim, Stroke);
        public static Sprite Frame => PanelFrame;
        public static Sprite SubCardSprite => Surface("paper", Corner, paper, Finish.Stroke, seam, Stroke);
        public static Sprite SubCard => SubCardSprite;
        public static Sprite SubCardDashed => SlotIdle;
        public static Sprite SlotIdle => Surface("slot", Corner, oat, Finish.Stroke, Hex("e3d9c8"), Stroke);
        public static Sprite SlotFilled => FlatRound;
        public static Sprite SlotActive => Surface("selected", Corner, Milk, Finish.Stroke, Hex("c78b30"), Stroke);
        public static Sprite SlotEmpty => SlotIdle;
        public static Sprite SlotSelected => SlotActive;
        public static Sprite TabOff => SlotIdle;
        public static Sprite TabOn => Surface("tab picked", Corner, Hex("deebcf"), Finish.Stroke, Hex("94ac80"), Stroke);
        internal static Sprite Capsule => Surface("capsule", 63, Color.white, capsule: true);
        public static Sprite MattePill => Surface("matte", Corner, Color.white, Finish.Frame, Hex("cbb7a1"), Stroke);
        public static Sprite BtnYellow => Surface("honey", Corner, Yellow, Finish.Frame, rim, Stroke);
        public static Sprite BtnGreen => Surface("grass", Corner, Grass, Finish.Frame, rim, Stroke);
        public static Sprite BtnCream => Surface("linen", Corner, CreamDark, Finish.Frame, rim, Stroke);
        public static Sprite BtnRed => Surface("coral", Corner, Red, Finish.Frame, rim, Stroke);
        public static Sprite HudFrost => Surface("frost cream", 63, Hex("faf5ea", .94f), Finish.Stroke, rim, Stroke, capsule: true);
        public static Sprite DarkGlass => Surface("hud cream", Corner, Hex("faf5ea", .96f), Finish.Stroke, rim, Stroke);
        public static Sprite SpeechCard => PanelFrame;
        public static Sprite HeaderRibbon => Kit5("nameplate") ?? SubCardSprite;
        public static Sprite BarTrack => Surface("bar track", 63, Hex("e4dbc8"), capsule: true);
        public static Sprite BarFill => Capsule;
        public static Sprite SignTag => Surface("map sign", 14, Cream, Finish.Stroke, rim, Stroke);
        internal static Sprite MiniRing => Surface("map bezel", 64, Color.clear, Finish.Stroke, rim, Stroke, whole: true);
        // 12-08 (QL, Antigravity round 6 #6: "the joystick is a cold grey translucent disc, cut off from the warm cream-and-wood
        // UI"): a cream disc (55%) inside a soft light-wood rim; the Image alpha fades both when the stick is idle 建议
        internal static Sprite JoyDisc => Surface("joy disc", 64, Hex("fff6e4", .55f), Finish.Stroke, Hex("b8946e"), 3f, whole: true);
        // 12-12 (QR, review round 9): Give the tracker and toast the same paper and soft edge as other floating controls. 建议
        internal static Sprite GoalWash => Surface("goal cream", Corner, Hex("fff9ee", .97f), Finish.Frame, rim, Stroke);

        static Sprite Field(string key, Func<float, float, Color> pixel, float ppu = 100)
        {
            if (shapes.TryGetValue(key, out var s) && s) return s;
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                    px[y * N + x] = pixel((x + .5f) / N * 2 - 1, (y + .5f) / N * 2 - 1);
            return TextureSprite(key, px, Vector4.zero, ppu);
        }

        public static Sprite Rays => Field("rays", (x, y) =>
        {
            float r = Mathf.Sqrt(x * x + y * y);
            float a = Mathf.SmoothStep(0, 1, .5f + .5f * Mathf.Cos(Mathf.Atan2(y, x) * 14));
            return new Color(1, 1, 1, a * Mathf.Clamp01(1 - r) * Mathf.Clamp01(r * 4));
        });
        // 12-12 (QR, review round 9): Feather the map's repeating puff at all four edges. Keep its mean alpha near neutral for the coverage shader. 建议
        internal static Sprite MapWash => Field("map wash", (x, y) =>
        {
            float falloff = (1 - x * x) * (1 - y * y);
            float grain = Mathf.PerlinNoise(3 + x * 2.5f, 2 + y * 1.5f) - .5f;
            return new Color(1, 1, 1, .5f + grain * falloff * .68f);
        });
        internal static Sprite Vignette => Field("vignette", (x, y) =>
            new Color(1, 1, 1, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.48f, 1.23f, Mathf.Sqrt(x * x + y * y)))));
        // a feathered blob for shadows and light pools under characters on 2D backdrops (no hard disc edge)
        public static Sprite SoftBlob => Field("soft blob", (x, y) =>
        {
            float r = Mathf.Sqrt(x * x + y * y);
            float a = Mathf.Clamp01(1 - r); return new Color(1, 1, 1, a * a * (3 - 2 * a));
        });
        public static Sprite GroundRing => Field("ground ring", (x, y) =>
        {
            float r = Mathf.Sqrt(x * x + y * y);
            // 11-28 review: feather both sides of a wider band so the spot reads softly on the ground.
            // 12-08 (QL, Antigravity round 6 #3: "a thin pure-white ring like a debug collider"): 20 soft dashes 建议
            float dash = Mathf.SmoothStep(0, 1, Mathf.Clamp01(.5f + 2.2f * Mathf.Cos(Mathf.Atan2(y, x) * 20)));
            return new Color(1, 1, 1, Mathf.SmoothStep(1, 0, Mathf.Abs(r - .87f) / .09f) * dash);
        }, N);
        public static Sprite Pointer => Field("pointer", (x, y) =>
        {
            float dx = x + .23f;
            float d = Mathf.Sqrt(dx * dx + y * y) - .57f;
            if (x > -.23f) d = Mathf.Min(d, Mathf.Max(x - .93f, Mathf.Abs(y) * .87f + (x - .93f) * .49f));
            var c = Color.Lerp(Color.white, WoodMid, Mathf.Clamp01((d + .035f) * 90));
            if (dx * dx + y * y < .045f) c = Milk;
            c.a = Mathf.Clamp01(.5f - d * 128);
            return c;
        });

        // Compatibility dispatch, deliberately not a resource loader. Legacy slice
        // margins belong to the retired sheets and must not be applied to these sprites.
        public static Sprite FrameArt(string name) => name switch
        {
            "panel_frame" => Frame, "slot_empty" => SlotIdle, "slot_selected" => SlotActive,
            "tab_off" => TabOff, "tab_on" => TabOn, "header_ribbon" => HeaderRibbon,
            "sub_card" => SubCard, "bar_track" => BarTrack, "bar_fill" => BarFill,
            "btn_yellow" => BtnYellow, "btn_green" => BtnGreen, "btn_red" => BtnRed,
            "btn_cream" => BtnCream, "round_button" => FlatCircle, "minimap_ring" => MiniRing,
            "sign_tag" => SignTag, "npc_ribbon" => SubCard, "polaroid_card" => FlatSmall,
            "pet_turf_pad" => Resources.Load<Sprite>("UI/Frame/pet_turf_pad"), _ => null
        };
        public static Sprite SlicedFrame(string name, Vector4 border) => FrameArt(name);

        static TMP_FontAsset font, bold;
        public static TMP_FontAsset Font => font ? font : font = Resources.Load<TMP_FontAsset>("Fonts/WarmCloud-Regular SDF")
            ?? Resources.Load<TMP_FontAsset>("Fonts/NotoSansSC-Regular SDF") ?? TMP_Settings.defaultFontAsset;
        public static TMP_FontAsset Bold => bold ? bold : bold = Resources.Load<TMP_FontAsset>("Fonts/WarmCloud-Bold SDF")
            ?? Resources.Load<TMP_FontAsset>("Fonts/NotoSansSC-Bold SDF") ?? Font;
        static readonly Dictionary<string, Sprite> icons = new Dictionary<string, Sprite>(), kit = new Dictionary<string, Sprite>();
        static Sprite Load(Dictionary<string, Sprite> cache, string dir, string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (!cache.TryGetValue(key, out var s)) cache[key] = s = Resources.Load<Sprite>(dir + key);
            return s;
        }
        public static Sprite Icon(string itemId) => Load(icons, "Icons/Items/", itemId);
        public static Sprite Kit(string name) => Load(kit, "UI/Kit/", name);

        // 12-12 (QR, review round 9): Pair the honey border with a check for players who distinguish selections by shape. 建议
        internal static void SelectionMark(Transform parent, float size = 36)
        {
            var badge = Panel(parent, "selection", Picked, FlatCircle, false).TopR(8, 8, size, size);
            KitImage(badge, "tick", size).rectTransform.Fill(4);
        }

        // 12-12 (QR, review round 9): Fit interactive content within the usable landscape area while keeping the dimmer full bleed. Both canvases use Expand. 建议
        internal static void FitSafe(RectTransform content)
        {
            float w = Mathf.Max(1, Screen.width), h = Mathf.Max(1, Screen.height);
            var a = Screen.safeArea;
            if (a.width <= 0 || a.height <= 0) a = new UnityEngine.Rect(0, 0, w, h);
            var size = a.size / Mathf.Min(w / 1920, h / 1080);
            float fit = Mathf.Min(1, Mathf.Min(size.x / 1720, size.y / 1040));
            content.anchorMin = content.anchorMax = new Vector2(a.center.x / w, a.center.y / h);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = size / fit;
            content.localScale = Vector3.one * fit;
        }

        public static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5;
            var r = (RectTransform)go.transform;
            r.SetParent(parent, false);
            return r;
        }
        public static RectTransform Place(this RectTransform r, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            r.anchorMin = r.anchorMax = anchor; r.pivot = pivot; r.sizeDelta = size; r.anchoredPosition = pos;
            return r;
        }
        public static RectTransform Fill(this RectTransform r, float inset = 0)
        {
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.pivot = new Vector2(.5f, .5f);
            r.offsetMin = Vector2.one * inset; r.offsetMax = -Vector2.one * inset;
            return r;
        }
        internal static RectTransform Dock(this Component c, float ax, float ay, float px, float py, float x, float y, float w, float h)
            => ((RectTransform)c.transform).Place(new Vector2(ax, ay), new Vector2(px, py), new Vector2(x, y), new Vector2(w, h));
        internal static RectTransform TopL(this Component c, float x, float down, float w, float h) => c.Dock(0, 1, 0, 1, x, -down, w, h);
        internal static RectTransform TopR(this Component c, float x, float down, float w, float h) => c.Dock(1, 1, 1, 1, -x, -down, w, h);
        internal static RectTransform LowL(this Component c, float x, float y, float w, float h) => c.Dock(0, 0, 0, 0, x, y, w, h);
        internal static RectTransform LowR(this Component c, float x, float y, float w, float h) => c.Dock(1, 0, 1, 0, -x, y, w, h);
        internal static RectTransform Middle(this Component c, float x, float y, float w, float h) => c.Dock(.5f, .5f, .5f, .5f, x, y, w, h);
        internal static RectTransform Pad(this Component c, float left, float bottom, float right, float top)
        {
            var r = ((RectTransform)c.transform).Fill();
            r.offsetMin = new Vector2(left, bottom); r.offsetMax = new Vector2(-right, -top);
            return r;
        }
        internal static Image KitGlyph(Transform p, string n, Sprite s)
        {
            var im = Rect(n, p).gameObject.AddComponent<Image>();
            im.sprite = s; im.enabled = s; im.raycastTarget = false; im.preserveAspect = true;
            return im;
        }
        public static Image KitImage(Transform parent, string name, float size)
        {
            var im = KitGlyph(parent, name, Kit(name));
            im.rectTransform.sizeDelta = Vector2.one * size;
            return im;
        }

        public static Image Panel(Transform parent, string name, Color color, Sprite sprite = null, bool raycast = true, bool shadow = false)
        {
            var im = Rect(name, parent).gameObject.AddComponent<Image>();
            // 12-12 (QR, review round 9): Use the same baked soft shadow on raised cards, avoiding duplicated geometry. 建议
            im.sprite = shadow && (sprite == SubCardSprite || sprite == DarkGlass) ? GoalWash : sprite ? sprite : FlatRound;
            im.type = im.sprite.border == Vector4.zero ? Image.Type.Simple : Image.Type.Sliced;
            im.color = color; im.raycastTarget = raycast;
            // 12-12 (QR, review round 9): Meters resize without rerasterising a new face for every height. 建议
            if (capsules.Contains(im.sprite)) im.gameObject.AddComponent<UiKitCapsuleFit>().Bind(im);
            // 12-12 (QR, review round 9): Never double the shadow baked into a paper surface. 建议
            if (shadow && im.sprite != GoalWash && im.sprite != PanelFrame && im.sprite != MattePill)
            {
                var sh = im.gameObject.AddComponent<Shadow>();
                sh.effectDistance = new Vector2(0, -3); sh.effectColor = new Color(.23f, .17f, .13f, .085f);
            }
            return im;
        }
        public static Image Framed(Transform parent, string name, bool raycast = true) => Panel(parent, name, Color.white, Frame, raycast);
        public static Image SubPanel(Transform parent, string name, Color? tint = null, bool raycast = false, bool shadow = false)
        {
            var c = tint ?? Color.white;
            return Panel(parent, name, c, Same(c, Color.white) ? SubCardSprite : FlatRound, raycast, shadow);
        }
        public static bool Same(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) < .03f;
        public static TextMeshProUGUI Label(Transform parent, string text, float size, Color color, bool isBold = false, TextAlignmentOptions align = TextAlignmentOptions.Center)
        {
            var t = Rect("text", parent).gameObject.AddComponent<TextMeshProUGUI>();
            size = Mathf.Max(FsMin, size);
            t.font = isBold ? Bold : Font; t.fontSize = size; t.color = color; t.alignment = align;
            t.text = text; t.characterSpacing = isBold ? 1 : .5f; t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.Normal; t.overflowMode = TextOverflowModes.Overflow;
            if (TextScale > 1) { t.fontSizeMin = size; t.fontSizeMax = size * TextScale; t.enableAutoSizing = true; }
            return t;
        }
        internal static TextMeshProUGUI Single(TextMeshProUGUI t)
        {
            t.textWrappingMode = TextWrappingModes.NoWrap; t.overflowMode = TextOverflowModes.Ellipsis;
            t.margin = new Vector4(0, -10, 0, -10);
            return t;
        }
        internal static void FineEdge(TextMeshProUGUI t)
        {
            t.outlineWidth = .12f; t.outlineColor = new Color32(51, 46, 38, 212);
        }
        public static void ApplyTextScale(Transform root)
        {
            foreach (var t in root.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                float sz = t.enableAutoSizing ? t.fontSizeMin : t.fontSize;
                t.enableAutoSizing = TextScale > 1; t.fontSize = sz; t.fontSizeMin = sz; t.fontSizeMax = sz * TextScale;
            }
        }
        static float Lum(Color c)
        {
            float F(float v) => v <= .04045f ? v / 12.92f : Mathf.Pow((v + .055f) / 1.055f, 2.4f);
            return .2126f * F(c.r) + .7152f * F(c.g) + .0722f * F(c.b);
        }
        static float Contrast(Color a, Color b) => (Mathf.Max(Lum(a), Lum(b)) + .05f) / (Mathf.Min(Lum(a), Lum(b)) + .05f);
        public static Color Readable(Color bg, Color fg)
        {
            if (bg.a < .5f || Contrast(bg, fg) >= 4.5f) return fg;
            if (Contrast(bg, WoodDark) >= 4.5f) return WoodDark;
            if (Contrast(bg, Milk) >= 4.5f) return Milk;
            return Contrast(bg, Color.black) >= 4.5f ? Color.black : Color.white;
        }

        // 12-12 (QR, review round 9): Tint the visible graphic even on transparent touch pads. A disabled key recedes without dimming its text. 建议
        internal static Button KitClick(Image im, Action click, Graphic face = null)
        {
            var b = im.gameObject.AddComponent<Button>();
            b.targetGraphic = face ? face : im;
            var cs = b.colors;
            cs.highlightedColor = cs.selectedColor = Color.white;
            cs.pressedColor = new Color(.88f, .85f, .80f, 1);
            cs.disabledColor = new Color(.76f, .75f, .74f, .38f); cs.fadeDuration = .045f;
            b.colors = cs;
            im.gameObject.AddComponent<UiPress>();
            b.onClick.AddListener(() => { GameAudio.Play("click", .7f); click?.Invoke(); });
            return b;
        }
        // 12-12 (QR, review round 9): Use flat tinted keys for every action so native pressed and disabled colours also work on alternate palettes. 建议
        public static Button Button(Transform parent, string text, Color bg, Color fg, float size, Action onClick, Sprite sprite = null)
        {
            bool pill = !sprite || sprite == Round;
            if (pill && bg.a >= .9f) bg = Color.Lerp(bg, Milk, Same(bg, Yellow) ? .10f : .18f);
            var im = Panel(parent, "button " + text, bg, pill ? MattePill : sprite);
            var b = KitClick(im, onClick);
            var l = Label(im.transform, text, size, Readable(bg, fg == Color.white ? WoodDark : fg), true);
            l.name = "label"; l.Pad(pill ? 12 : 6, pill ? 8 : 2, pill ? 12 : 6, 2);
            return b;
        }
        public static void SetLabel(this Button b, string text) => b.GetComponentInChildren<TextMeshProUGUI>(true).text = text;

        public static Button IconButton(Transform parent, string icon, string caption, Action onClick, float size, Color? bg = null)
        {
            var b = Button(parent, "", bg ?? CreamDark, WoodDark, FsMin, onClick, FlatCircle);
            b.name = "button " + (caption ?? icon);
            KitImage(b.transform, icon, size * .56f).Middle(0, 0, size * .56f, size * .56f);
            if (caption != null)
            {
                var c = Label(b.transform, caption, FsMin, Milk, true); c.name = "caption"; FineEdge(c);
                c.Dock(.5f, 0, .5f, 1, 0, 0, size + 44, 36);
            }
            return b;
        }
        static Button NavButton(Transform p, Action a, float size, bool back)
        {
            size = Mathf.Max(TouchMin, size);
            var hit = Panel(p, back ? "back" : "close", Color.clear, FlatSmall);
            hit.rectTransform.sizeDelta = Vector2.one * size;
            var b = KitClick(hit, a);
            float d = Mathf.Clamp(size * .72f, 52, 74);
            string key5 = back ? "btn_back" : "btn_close";
            var sp5 = Kit5(key5);
            if (sp5)
            {
                var key = KitGlyph(hit.transform, "paper " + key5, sp5);
                key.rectTransform.Middle(0, 0, d * 1.15f, d * .95f);
                // 12-12 (QR, review round 9): Tint the cloud art on press instead of a clear parent. 建议
                b.targetGraphic = key;
                return b;
            }
            if (!back && Kit4("btn_close"))
            {
                var key = KitGlyph(hit.transform, "paper close", Kit4("btn_close")); key.rectTransform.Middle(0, 0, d * 1.15f, d * 1.15f);
                return b;
            }
            var plaque = Panel(hit.transform, "wood", Hex("8f6d52"), FlatCircle, false, true).Middle(0, 0, d, d);
            plaque.localEulerAngles = Vector3.zero;
            for (int i = 0; i < 2; i++)
            {
                var bar = Panel(plaque, "stroke", Milk, Capsule, false).Middle(0, back ? (i == 0 ? 1 : -1) * d * .082f : 0,
                    d * (back ? .30f : .48f), d * .081f);
                bar.localEulerAngles = new Vector3(0, 0, i == 0 ? 45 : -45);
            }
            return b;
        }
        public static Button CloseButton(Transform parent, Action onClick, float size = 96) => NavButton(parent, onClick, size, false);
        public static Button BackButton(Transform parent, Action onClick, float size = 96) => NavButton(parent, onClick, size, true);
        internal static RectTransform KitHeading(RectTransform p, string title, float width)
        {
            var h = Rect("title", p).TopL(40, 18, width - 80, 64);
            Single(Label(h, title, FsTitle, WoodDark, true, TextAlignmentOptions.Left)).Pad(2, 6, 92, 0);
            Panel(h, "rule", Rule, FlatSmall, false).LowL(0, 0, Mathf.Max(120, width - 172), 2f);
            return h;
        }
        public static RectTransform Stars(Transform parent, int n, float size, int total = 5)
        {
            var r = Rect("stars", parent); r.sizeDelta = new Vector2(total * size, size);
            for (int i = 0; i < total; i++) KitImage(r, i < n ? "star" : "star_empty", size).TopL(i * size, 0, size, size);
            return r;
        }
        public static void CheckLine(Transform parent, bool ok, string text, Vector2 pos, float width)
        {
            var i = KitImage(parent, ok ? "tick" : "lock", 34); i.TopL(pos.x, -pos.y + 4, 34, 34);
            if (!ok) i.color = new Color(1, 1, 1, .55f);
            Label(parent, text, FsMin, ok ? Ink : Muted, false, TextAlignmentOptions.Left).TopL(pos.x + 44, -pos.y, width - 44, 42);
        }
        public static RectTransform Clover(Transform parent, float size)
        {
            if (Kit("clover")) return KitImage(parent, "clover", size).rectTransform;
            var r = Rect("clover", parent); r.sizeDelta = Vector2.one * size;
            Panel(r, "stem", GrassDark, FlatSmall, false).Middle(size * .08f, -size * .20f, size * .07f, size * .45f).localEulerAngles = new Vector3(0, 0, 28);
            for (int i = 0; i < 4; i++) Panel(r, "leaf", Grass, FlatCircle, false).Middle((i % 2 - .5f) * size * .32f,
                (i / 2 - .5f) * size * .32f, size * .43f, size * .43f);
            return r;
        }
        public static RectTransform Chip(Transform parent, string text, Color color, float width = 96, float height = 46)
        {
            height = Mathf.Max(38, height);
            color.a = 1;
            var chip = Panel(parent, "chip " + text, color, Capsule, false).rectTransform;
            chip.sizeDelta = new Vector2(width, height);
            Single(Label(chip, text, FsMin, Readable(color, Milk), true)).Pad(6, 0, 6, 0);
            return chip;
        }
        public static Color ElementColor(string el) => el switch
        {
            "水" => Hex("78a5c5"), "火" => Hex("e58e79"), "森" => Hex("94b777"),
            "光" => Hex("eac264"), "暗" => Hex("ae99c7"), _ => Hex("afa498")
        };
        public static string ElementBadge(string el) => el switch
        {
            "水" => "el_water", "火" => "el_fire", "森" => "el_forest", "光" => "el_light", "暗" => "el_dark", _ => "el_normal"
        };
        public static string ActionIcon(string verb)
        {
            if (string.IsNullOrEmpty(verb)) return null;
            bool Has(params string[] words) { foreach (var w in words) if (verb.Contains(w)) return true; return false; }
            return Has("砍") ? "act_axe" : Has("敲", "挖") ? "act_pickaxe" : Has("浇") ? "act_water" : Has("播", "种子") ? "act_seed"
                : Has("收获", "割") ? "act_sickle" : Has("开垦") ? "act_hoe" : Has("摘", "捡") ? "act_pick" : Has("聊") ? "act_talk"
                : Has("睡") ? "act_sleep" : Has("网") ? "act_net" : Has("营地", "制作") ? "act_fire" : Has("进屋", "出门") ? "act_door"
                : Has("出发", "回家") ? "act_airship" : Has("打开", "仓库") ? "act_chest" : Has("出货") ? "act_ship"
                : Has("开路") ? (Kit("act_thorn") ? "act_thorn" : "act_build")   // 11-28: a bramble, not a hammer, for clearing thorns
                : Has("修", "扩建", "布置", "过桥", "工程") ? "act_build"
                : Has("卖") ? "act_ship" : Has("愿") ? "sparkle" : Has("观察") ? "hud_dex" : null;   // 11-29 WP-2A town spots
        }

        public class Bar { public Image fill; public TextMeshProUGUI value; public RectTransform root; }
        public static Bar MakeBar(Transform parent, string name, Color fillColor)
        {
            var root = Panel(parent, name, Color.white, BarTrack, false).rectTransform;
            var f = Panel(root, "fill", fillColor, BarFill, false);
            // 12-12 (QR, review round 9): Keep round ends and restore the left inset after moving the pivot. 建议
            f.rectTransform.Fill(3); f.rectTransform.pivot = new Vector2(0, .5f);
            f.rectTransform.offsetMin = new Vector2(3, 3);
            var t = Label(root, "", FsMin, WoodDark, true); t.rectTransform.Fill();
            return new Bar { root = root, fill = f, value = t };
        }
        public static void SetBar(Bar b, float frac, string text)
        {
            frac = Mathf.Clamp01(frac);
            // 12-12 (QR, review round 9): Scale the inset along with the usable length so a nearly empty bar cannot flip. 建议
            b.fill.rectTransform.anchorMax = new Vector2(frac, 1);
            b.fill.rectTransform.offsetMax = new Vector2(3 - 6 * frac, -3);
            b.fill.enabled = frac > 0; b.value.text = text;
        }
    }

    // Preserve *circular* caps on a 12-unit meter as well as a 96-unit key.
    // Sliced Image alone compresses the two axes of its corners independently.
    internal sealed class UiKitCapsuleFit : UIBehaviour
    {
        Image image;
        // 12-12 (QR, review round 9): Only the capsule's slice density depends on its height. 建议
        internal void Bind(Image target) { image = target; Fit(); }
        protected override void OnRectTransformDimensionsChange() { base.OnRectTransformDimensionsChange(); Fit(); }
        protected override void OnCanvasHierarchyChanged() { base.OnCanvasHierarchyChanged(); Fit(); }
        void Fit()
        {
            if (!image || !image.sprite) return;
            var rect = image.rectTransform.rect;
            float d = Mathf.Min(rect.width, rect.height);
            if (d < .01f) return;
            // 12-12 (QR, review round 9): Use the shared slice at any meter height. 建议
            float reference = image.canvas ? image.canvas.referencePixelsPerUnit : 100;
            float m = image.sprite.border.x * 2 * reference / (image.sprite.pixelsPerUnit * d);
            if (m > 0 && !Mathf.Approximately(m, image.pixelsPerUnitMultiplier)) image.pixelsPerUnitMultiplier = m;
        }
    }
}
