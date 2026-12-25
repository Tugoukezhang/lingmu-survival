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
        // 12-13 (QW, owner feedback): 按实际屏高统一六档字号，网格、触区与字级分离。 建议
        internal const float Unit = 1.2f, GridStep = 8 * Unit, Target = 11 * GridStep;
        public const float FsMin = 19 * Unit, FsSub = 21 * Unit, FsBody = 24 * Unit,
            FsHeading = 27 * Unit, FsTitle = 32 * Unit, FsDisplay = 38 * Unit, TouchMin = Target;
        internal const float KeyType = FsBody;
        internal static float GridCeil(float size) => Mathf.Ceil(size / GridStep) * GridStep;
        internal static string SmallRun(string text) => $"<size={Mathf.RoundToInt(FsMin * TextScale)}>{text}</size>";
        public static float TextScale => Prefs.LargeText ? 1.15f : 1f;

        public static Color Hex(string h, float a = 1)
        {
            ColorUtility.TryParseHtmlString("#" + h, out var c);
            c.a = a;
            return c;
        }

        // 12-13 (QW, owner feedback): 雾面玻璃沿用燕麦色，避免晴天透出冷白。 建议
        public static readonly Color HudGlass = Hex("F2E7D1", .28f);
        // 12-12 (QT, precision round): Use the paper palette directly, including the actual modal and floating type contrasts. 建议
        public static readonly Color WoodDark = Hex("4A372B"), WoodMid = Hex("6B5140"),
            // 12-23 (Claude, owner: "UI 对比参考还是有小瑕疵"): clean paper in three steps (well, sheet, card). The old yellow-grey with a
            // printed fibre over it read as dirt. 建议
            Cream = Hex("FBF3E2"), CreamDark = Hex("F5EAD5"), Grass = Hex("9CCB78"),
            GrassDark = Hex("507341"), Yellow = Hex("F6C856"), Ink = WoodDark,
            Red = Hex("E88B7A"), Orange = Hex("F2B449"), Sky = Hex("84BBD0");
        public static readonly Color Edge = Hex("694C38"), Picked = Hex("FDF0C4");
        // 12-13 (QW, owner feedback): 卡片用浅麦纸，反白字仍独立用 Ivory。 建议
        internal static readonly Color Milk = Hex("FFFCF4"), Muted = Hex("7D6757"), Rule = Hex("E6D7BD"),
            Ivory = Hex("FFFDF5"), Scrim = Hex("2B2D3A", .46f), FloatInk = Hex("4A372B", .72f),
            SeaTint = Hex("DCEEF4"), LeafTint = Hex("E2F0D4"), RoseTint = Hex("FCE5DF"),
            // 12-13 (QX-U r2): 禁用仍保留深色字，靠底色和旁注解释原因。
            DisabledInk = Hex("7A6855"), SelectedEdge = Hex("EEA93A");
        // 12-13 (QW, owner feedback): 降低卡片和标签的圆角，缩小纸面压边。 建议
        const float Stroke = 2, Corner = 20, SheetCorner = 30;
        static readonly Color rim = Hex("DEC9A6"), seam = Hex("E9DBC1"), recess = Hex("F2E7D0"), empty = Hex("EDE1C9");
        static readonly Dictionary<string, Sprite> shapes = new Dictionary<string, Sprite>();
        static readonly HashSet<Sprite> capsules = new HashSet<Sprite>();

        // A 128-unit design square at two texels per canvas unit. Only edge texels need
        // the 4 x 4 integration. Integrate premultiplied colour, store straight RGBA.
        const int N = 256;
        // 12-12 (QT, precision round): Raster only geometry. Paper fibre and cast shadows have independent layers.
        enum Finish { Flat, Raised, Stroke, Inset, Meter, Awning, Cover }
        delegate Color InkAt(float x, float y, out float nearestEdge);

        static Sprite TextureSprite(string key, Color32[] pixels, Vector4 border, float ppu)
        {
            // 12-24 (Claude, owner: "UI 还是有小瑕疵"): these shapes are shown two to eight times smaller than they are drawn. Without smaller
            // copies their edges came out as steps (count badges, the arrow on the small map). A stretched slice keeps three sizes only:
            // further down its outline would melt into the middle. 建议
            bool sliced = border.x > 0 && border.x < 120;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, sliced ? 3 : 7, false)
            {
                name = key, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, mipMapBias = -.4f
            };
            tex.SetPixels32(pixels);
            tex.Apply(true, true);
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
                // 12-12 (QT, precision round): Surface and shadow contours mirror horizontally, so sample each pair once. 建议
            for (int i = 0; i < N / 2; i++)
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
                    // 12-12 (QT, precision round): Keep both gutter edges identical for stretched slices. 建议
                px[j * N + i] = px[j * N + N - 1 - i] = c;
                }
            return TextureSprite(key, px, border, ppu);
        }

        // 12-12 (QT, precision round): Signed distance in reference pixels. A displaced second contour gives a bottom-only lip. 建议
        static float Contour(float x, float y, float radius, float pad = 0)
        {
            float a = Mathf.Abs(x - 64) - (64 - pad - radius), b = Mathf.Abs(y - 64) - (64 - pad - radius);
            float dx = Mathf.Max(a, 0), dy = Mathf.Max(b, 0);
            return Mathf.Sqrt(dx * dx + dy * dy) + Mathf.Min(Mathf.Max(a, b), 0) - radius;
        }

        static Sprite Surface(string key, float radius, Color fill, Finish mode = Finish.Flat,
            Color stroke = default, float line = 0, bool capsule = false, bool whole = false,
            float lip = 0, Color baseInk = default, bool keyLight = false)
        {
            if (shapes.TryGetValue(key, out var cached) && cached) return cached;
            // 12-12 (QT, precision round): Keep the top highlight matte and the well shadow inside the rim. 建议
            Color light = Color.Lerp(fill, Milk, mode == Finish.Meter ? .12f : .40f);
            Color Sample(float x, float y, out float e)
            {
                float d = Contour(x, y, radius);
                if (mode == Finish.Awning && y > radius) d = Mathf.Max(Mathf.Abs(x - 64) - 64, y - 128);
                if (mode == Finish.Cover && y < 64) d = Mathf.Max(Mathf.Abs(x - 64) - 64, -y);   // round above, straight below
                e = Mathf.Abs(d);
                if (d > 0) { var outside = line > 0 ? stroke : fill; outside.a = 0; return outside; }
                if (mode == Finish.Flat) return fill;
                if (lip > 0 && y < 64)
                {
                    float lower = Contour(x, y - lip, radius);
                    e = Mathf.Min(e, Mathf.Abs(lower));
                    if (lower > 0) return baseInk;
                    d = lower;
                }
                e = Mathf.Min(e, Mathf.Abs(d + line));
                if (-d < line) return stroke;
                if (mode == Finish.Inset)
                {
                    float inner = Contour(x, y + (y > 64 ? 2 : -1), radius) + line;
                    e = Mathf.Min(e, Mathf.Abs(inner));
                    if (inner > 0) return y > 64 ? baseInk : Milk;
                }
                if ((keyLight || mode == Finish.Meter) && y > 64)
                {
                    float upper = Contour(x, y + (keyLight ? 1 : 3), radius) + line;
                    e = Mathf.Min(e, Mathf.Abs(upper));
                    if (upper > 0) return light;
                }
                return fill;
            }
            float B(float n) => Mathf.Min(127, Mathf.Ceil((radius + n + 1) * 2));
            var border = whole ? Vector4.zero : new Vector4(B(0), B(lip), B(0), B(0));
            var result = Raster(key, Sample, border, 200 / Unit);
            if (capsule) capsules.Add(result);
            return result;
        }

        // 12-12 (QT, precision round): The hollow child leaves the face untouched and follows its host through layout and scrolling. 建议
        static Sprite ShadowShape(float r, float drop, float blur, float pad)
        {
            string key = $"shade {r} {drop} {blur} {pad}";
            if (!shapes.TryGetValue(key, out var s) || !s)
            {
                Color Sample(float x, float y, out float e)
                {
                    float cut = Contour(x, y, r, pad);
                    e = Mathf.Abs(cut);
                    float a = cut < 0 ? 0 : 1 - Mathf.SmoothStep(0, 1, Contour(x, y + drop, r, pad) / blur);
                    return new Color(1, 1, 1, a);
                }
                s = Raster(key, Sample, Vector4.one * Mathf.Min(127, (r + pad + 1) * 2), 200 / Unit);
            }
            return s;
        }

        // 12-12 (QT, precision round): Keep a constant cutout as the drop contracts from four pixels to one. 建议
        internal static Sprite KeyShadow(bool tab, bool down) => ShadowShape(tab ? 18 : 42, down ? 1 : 4, down ? 4 : 8, 12);
        static Image Cast(Image face, float r, float drop, float blur, float opacity)
        {
            float pad = drop + blur;
            // 12-13 (QW, owner feedback): 摇杆也用中空圆影，避免四角在浅石板上露出来。
            // 12-13 (QW, owner feedback): 圆形按键和凹槽共用圆投影。 建议
            bool circle = face.sprite.name is "disc" or "medal" or "joy disc" or "button disc" or "tinted well";
            if (circle || capsules.Contains(face.sprite)) r = 64 - pad;      // 12-24: round ends cast a round shadow
            var sh = Panel(face.transform, "soft shadow", Hex("3E2F26", opacity), ShadowShape(r, drop, blur, pad), false);
            // 12-12 (QT, precision round): Scale a round halo proportionally. A stretched corner leaves visible square patches on large medals. 建议
            if (circle)
            {
                sh.type = Image.Type.Simple;
                var rt = sh.rectTransform.Fill();
                rt.anchorMin = -Vector2.one * (pad / (2 * r));
                rt.anchorMax = Vector2.one - rt.anchorMin;
                rt.sizeDelta = rt.anchoredPosition = Vector2.zero;
            }
            else
            {
                sh.rectTransform.Fill(-pad * Unit);
                if (face.TryGetComponent<UiKitCapsuleFit>(out var fit)) fit.Shade(sh, r, pad);
            }
            return sh;
        }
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
        // 12-12 (QT, precision round): Named cuts keep all panels, stock, slots and controls on the same small set of cached sprites. 建议
        // 12-13 (QW, owner feedback): 降低卡片和标签的圆角，缩小纸面压边。 建议
        public static Sprite PanelFrame => Surface("panel", SheetCorner, Cream, Finish.Raised, rim, 2, lip: 4, baseInk: Rule);
        public static Sprite Frame => PanelFrame;
        // 12-13 (QW, owner feedback): 降低卡片和标签的圆角，缩小纸面压边。 建议
        static Sprite Card(string name, Color paper) => Surface(name, Corner, paper, Finish.Raised, seam, Stroke, lip: 2, baseInk: Hex("E3D3B5"));
        public static Sprite SubCardSprite => Card("paper", CreamDark);
        internal static Sprite MilkCard => Card("milk card", Milk);
        public static Sprite SubCard => SubCardSprite;
        public static Sprite SubCardDashed => SlotIdle;
        static Sprite Well(string key, Color fill, bool on = false) => Surface(key, 16, fill, Finish.Inset,
            on ? SelectedEdge : seam, on ? 3 : 0, baseInk: Hex("E0D0B2"));
        public static Sprite SlotIdle => Well("empty", empty);
        public static Sprite SlotFilled => Well("slot", recess);
        public static Sprite SlotActive => Well("selected", Picked, true);
        // 12-24 (Claude): the washes behind items were multiplied with yellow paper: blue tools stood on olive. This one is white. 建议
        internal static Sprite SlotWash => Surface("slot wash", 16, Color.white, Finish.Inset, seam, 0, baseInk: Hex("DDD5C8"));
        public static Sprite SlotEmpty => SlotIdle;
        public static Sprite SlotSelected => SlotActive;
        public static Sprite TabOff => KeyFace(CreamDark, false, false, false, true);
        public static Sprite TabOn => KeyFace(CreamDark, false, true, false, true);
        internal static Sprite Capsule => Surface("capsule", 63, Color.white, capsule: true);
        public static Sprite MattePill => BtnCream;
        public static Sprite BtnYellow => KeyFace(Yellow);
        public static Sprite BtnGreen => KeyFace(Grass);
        public static Sprite BtnCream => KeyFace(CreamDark);
        public static Sprite BtnRed => KeyFace(Red);
        // 12-13 (QW, owner feedback): 工具底用暖边，压住场景的亮部。 建议
        public static Sprite HudFrost => Surface("frost cream", 63, Cream, Finish.Stroke, rim, 2, capsule: true);
        public static Sprite DarkGlass => Surface("hud cream", Corner, Cream, Finish.Stroke, rim, Stroke);
        // 12-12 (QT, precision round): Reserve a rounder top edge for the raised speaker tab. 建议
        // 12-13 (QW, owner feedback): 对话、委托、提示和引语分开缓存，复用切片与纸纹。 建议
        public static Sprite SpeechCard => Surface("speech", 36, Milk, Finish.Raised, rim, 2, lip: 4, baseInk: Hex("E3CFAB"));
        internal static Sprite NameTab => Surface("speaker tab", 26, Hex("FACF72"), Finish.Raised, Hex("E3A63F"), 2, lip: 3, baseInk: Hex("E09F38"));
        internal static Sprite RequestCard => Card("request", Hex("FFF5DD"));
        internal static Sprite QuoteCard => Surface("quote", Corner, Hex("FFFAEE"), Finish.Inset, seam, Stroke, baseInk: Rule);
        internal static Sprite TipCard => Surface("tip card", Corner, Hex("624938", .93f), Finish.Stroke, Hex("987960"), 1.5f);
        // 12-13 (QW, owner feedback): 避免世界对象 WorldTag 和名签纸面同名。 建议
        internal static Sprite WorldTagCard => Surface("world tag", Corner, Color.white, Finish.Stroke, Hex("E3CFAA"), 2);
        internal static Sprite TrackedCard => Card("tracked", Hex("EAF5D9"));
        public static Sprite HeaderRibbon => Kit6("header_ribbon_honey") ?? Kit5("nameplate") ?? SubCardSprite;
        public static Sprite BarTrack => Surface("bar track", 11.5f, empty, Finish.Inset, Hex("D8C5A2"), 1.5f, true, baseInk: Hex("D9C9A9"));
        public static Sprite BarFill => Surface("bar fill", 9, Color.white, capsule: true);
        public static Sprite SignTag => Surface("map sign", 14, Cream, Finish.Stroke, rim, Stroke);
        internal static Sprite MiniRing => Surface("map bezel", 64, Color.clear, Finish.Stroke, WoodMid, 2, whole: true);
        internal static Sprite JoyDisc => Surface("joy disc", 64, Hex("FBF5E6", .28f), Finish.Stroke, Cream, 1.6f, whole: true);
        // 12-13 (QW, owner feedback): 将小标、分类凹槽和交互圆键分层，图标不再叠白盘。 建议
        internal static Sprite GoalWash => Card("toast", Hex("FFF8E7"));
        static Sprite Cover => Surface("cover", SheetCorner - 2, Hex("FCE3A8"), Finish.Cover);
        internal static Sprite Disc => Surface("medal", 64, CreamDark, Finish.Stroke, rim, 2, whole: true);
        static Sprite ButtonDisc => Surface("button disc", 64, Hex("FFF8E7"), Finish.Raised, Hex("E6CD9C"), 2.5f, whole: true, lip: 4, baseInk: Hex("DFC086"));
        static Sprite TintedWell => Surface("tinted well", 64, Color.white, Finish.Inset, Hex("E6D3B2"), 2, whole: true, baseInk: Hex("EBDCC0"));
        internal static Sprite Awning => Surface("shop scallop", 61, Color.white, Finish.Awning, lip: 7, baseInk: Hex("E0C9B8"));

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
        internal static Sprite TopShade => Field("top shade", (x, y) => new Color(1, 1, 1, Mathf.SmoothStep(0, 1, (y + 1) * .5f)));
        internal static Sprite Vignette => Field("vignette", (x, y) =>
            new Color(1, 1, 1, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.48f, 1.23f, Mathf.Sqrt(x * x + y * y)))));
        // a feathered blob for shadows and light pools under characters on 2D backdrops (no hard disc edge)
        public static Sprite SoftBlob => Field("soft blob", (x, y) =>
        {
            float r = Mathf.Sqrt(x * x + y * y);
            float a = Mathf.Clamp01(1 - r); return new Color(1, 1, 1, a * a * (3 - 2 * a));
        });
        // 12-12 (QT, precision round): Narrow HUD graduations are independent of the existing ground indicator. 建议
        internal static Sprite CompassTicks => Field("compass ticks", (x, y) =>
        {
            float r = Mathf.Sqrt(x * x + y * y);
            float dash = Mathf.SmoothStep(0, 1, .5f + 2.2f * Mathf.Cos(Mathf.Atan2(y, x) * 20));
            return new Color(1, 1, 1, Mathf.SmoothStep(1, 0, Mathf.Abs(r - .87f) / .02f) * dash);
        });
        public static Sprite GroundRing => Field("ground ring", (x, y) =>
        {
            float r = Mathf.Sqrt(x * x + y * y);
            // 11-28 review: feather both sides of a wider band so the spot reads softly on the ground.
            // 12-08 (QL, Antigravity round 6 #3: "a thin pure-white ring like a debug collider"): dashes instead of a line 建议
            // 12-25 (Claude): the twenty dashes were square blocks. Now a sewn ring: ten round-ended stitches with a knot between them. 建议
            const float pitch = Mathf.PI / 5; float turn = Mathf.Repeat(Mathf.Atan2(y, x), pitch) - pitch * .5f, off = r - .87f;
            float along = Mathf.Max(0, Mathf.Abs(turn) * .87f - .145f), knot = (pitch * .5f - Mathf.Abs(turn)) * .87f;
            float stitch = .031f - Mathf.Sqrt(along * along + off * off), dot = .026f - Mathf.Sqrt(knot * knot + off * off);
            return new Color(1, 1, 1, Mathf.Clamp01(.5f + Mathf.Max(stitch, dot) / .016f));
        }, N);
        // 12-12 (QT, precision round): Reuse a small compass triangle for the stick and a label tail. 建议
        internal static Sprite Direction => Field("direction", (x, y) =>
            new Color(1, 1, 1, Mathf.Clamp01((1 - y - Mathf.Abs(x) * 2) * 64)));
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
            // 12-12 (QT, precision round): Reuse the grass mat without reloading it for each portrait. 建议
            "pet_turf_pad" => Load(kit, "UI/Frame/", name), _ => null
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
        // 12-12 (QT, precision round): Use the approved cuts where supplied, retaining legacy art for all other IDs.
        static readonly Dictionary<string, Sprite> kit6 = new Dictionary<string, Sprite>();
        internal static Sprite Kit6(string name)
        {
            if (kit6.Count == 0)
                foreach (var badge in Resources.LoadAll<Sprite>("UI/Waymarks")) kit6[badge.name] = badge;
            if (name == "item_furn_rug") return Load(icons, "Icons/Items/", name);
            return Load(kit6, "UI/Kit6/", name switch
            {
                "hud_bag" => "hud_fieldbag", "hud_map" => "hud_trailmap", _ => name
            });
        }
        public static Sprite Icon(string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return null;
            var art = Kit6(itemId) ?? Load(icons, "Icons/Items/", itemId);
            if (art) return art;
            var key = Rules.GameData.Item(itemId)?.icon;
            return Kit6(key) ?? Load(icons, "Icons/Items/", key);
        }

        // Shared snack and crystal art needs the element as well as the item silhouette.
        internal static Image ItemGlyph(Transform parent, string name, string id)
        {
            var art = KitGlyph(parent, name, Icon(id));
            if (id != null && (id.StartsWith("item_treat_") || id.StartsWith("item_evo_shard_")))
            {
                var badge = KitGlyph(art.transform, "element", Kit("el_" + id.Substring(id.LastIndexOf('_') + 1)));
                var r = badge.rectTransform;
                r.anchorMin = new Vector2(.56f, 0); r.anchorMax = new Vector2(1, .44f);
                r.offsetMin = r.offsetMax = Vector2.zero;
            }
            return art;
        }
        public static Sprite Kit(string name) => Kit6(name) ?? Load(kit, "UI/Kit/", name);

        // 12-13 (QW, owner feedback): 种子标题和选中章共用边距与默认直径，避免各自估算。 建议
        internal const float SelectionSize = 3.4f * GridStep, SelectionInset = 3;
        internal static void SelectionMark(Transform parent, float size = SelectionSize)
        {
            KitGlyph(parent, "selection", Kit6("badge_check_yellow") ?? Kit("tick")).TopR(SelectionInset, SelectionInset, size, size);
        }

        // 12-12 (QT, precision round): Tile the approved gingham at its native repeat on textile panels. 建议
        // 12-23 (Claude): a sheet carries a quiet print or nothing at all. The fibre that lay under every card was the "noise". 建议
        internal static void Paper(Transform parent, bool pattern = false, float inset = 0, bool checks = false)
        {
            if (!pattern && !checks) return;
            var art = Kit6(checks ? "pattern_oat_check" : "pattern_clouds_sprouts_cream");
            if (!art) return;
            var t = Rect(pattern ? "pattern" : "fibre", parent).Fill(inset).gameObject.AddComponent<UiPaperTile>();
            t.raycastTarget = false;
            t.texture = art.texture;
            t.texture.wrapMode = TextureWrapMode.Repeat;
            // 12-12 (QT, precision round): Keep the gingham subordinate to overlaid type and element washes. 建议
            t.color = checks ? new Color(1, 1, 1, .55f) : Hex("B98E4E", .085f);
            t.Fit();
        }

        // 12-13 (QW, owner feedback): 用可染色单层凹槽代替双盘，浅边也随类别变色。 建议
        internal static RectTransform Medal(Transform p, string name, float size, Color tint)
        {
            var baseDisc = Panel(p, name, Color.Lerp(tint, CreamDark, .18f), TintedWell, false, true);
            baseDisc.rectTransform.sizeDelta = Vector2.one * size;
            return baseDisc.rectTransform;
        }

        // 12-12 (QT, precision round): Slice the hand-painted tails once. Only the central cloth spans a longer TMP caption. 建议
        static Sprite ribbon;
        internal static RectTransform Ribbon(RectTransform panel, string title, string icon, float width, bool centre)
        {
            var art = HeaderRibbon;
            if (!ribbon)
            {
                var tex = art.texture;
                int cap = Mathf.RoundToInt(tex.width * .40f);
                ribbon = Sprite.Create(tex, new UnityEngine.Rect(0, 0, tex.width, tex.height), Vector2.one * .5f,
                    100 * tex.width / 220f, 0, SpriteMeshType.FullRect, new Vector4(cap, 0, cap, 0));
            }
            var band = Panel(panel, "title", Color.white, ribbon, false);
            var h = centre ? band.Dock(.5f, 1, .5f, .5f, 0, -30, width, 132) : band.TopL(12, -34, width, 132);
            // 12-13 (QW, owner feedback): 蜂蜜色纸带采用深墨，去掉逐标题生成的描边材质。 建议
            var text = Single(Label(h, title, FsTitle, Ink, true));
            text.Pad(string.IsNullOrEmpty(icon) ? 8 * GridStep : 12 * GridStep, GridStep, 8 * GridStep, 0);
            if (!string.IsNullOrEmpty(icon))
            {
                var badge = Medal(h, "emblem", 102, Picked).TopL(12, 10, 102, 102);
                KitGlyph(badge, "icon", Kit(icon)).rectTransform.Fill(9);
            }
            return h;
        }

        // 12-12 (QR, review round 9): Fit interactive content within the usable landscape area while keeping the dimmer full bleed. Both canvases use Expand. 建议
        // 12-13 (QW, owner feedback): 让编辑器实测刘海时使用和设备一致的布局路径。 建议
        #if UNITY_EDITOR
        public static UnityEngine.Rect? AuditSafeArea;
        // 12-13 (QX-U r2): 编辑器按设备密度重放，不改系统设置。
        public static float? AuditDpi;
        #endif
        internal static UnityEngine.Rect SafeArea
        {
            get
            {
        #if UNITY_EDITOR
                if (AuditSafeArea.HasValue) return AuditSafeArea.Value;
        #endif
                return Screen.safeArea;
            }
        }

        // 12-13 (QW, owner feedback): 长通知多出来的行高单独从安全区顶部扣除。 建议
        // 12-13 (QX-U r2): 未报告密度时仍保留物理像素底线，布局与射线共用同一门槛。 建议
        public static float TapPixels
        {
            get
            {
                float dpi = Screen.dpi;
#if UNITY_EDITOR
                dpi = AuditDpi ?? dpi;
#endif
                return Mathf.Max(88, 48 * dpi / 160f);
            }
        }
        internal static float ControlSize
        {
            get
            {
                var a = SafeArea;
                float scale = Mathf.Min(Screen.width / 1920f, Screen.height / 1080f);
                if (a.width > 0 && a.height > 0) scale = Mathf.Min(scale, Mathf.Min(a.width / 1720f, a.height / 1080f));
                return GridCeil(Mathf.Max(Target, TapPixels / Mathf.Max(.001f, scale)) - .001f);
            }
        }

        internal static void FitSafe(RectTransform content, float topInset = 0)
        {
            float w = Mathf.Max(1, Screen.width), h = Mathf.Max(1, Screen.height);
            // 12-13 (QW, owner feedback): 所有弹层读取同一安全区。 建议
            var a = SafeArea;
            if (a.width <= 0 || a.height <= 0) a = new UnityEngine.Rect(0, 0, w, h);
            // 12-13 (QW, owner feedback): 先按设备比例换算，再计算缩放，保持单行通知时布局稳定。 建议
            float scale = Mathf.Min(w / 1920, h / 1080);
            a.yMax -= Mathf.Min(a.height * .25f, topInset * scale);
            var size = a.size / scale;
            // 12-13 (QW, owner feedback): 保证窄安全区也给面板上方留出一行通知。 建议
            float fit = Mathf.Min(1, Mathf.Min(size.x / 1720, size.y / 1080));
            content.anchorMin = content.anchorMax = new Vector2(a.center.x / w, a.center.y / h);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = size / fit;
            content.localScale = Vector3.one * fit;
            // Rect callbacks can run before the final safe-area scale is applied.
            foreach (var key in content.GetComponentsInChildren<UiPress>()) key.Fit();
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
        // 12-13 (QW, owner feedback): 只有装饰图层加前缀，资源别名也沿用标记，功能图标保持原名。 建议
        public const string DecorationPrefix = "deco_";
        internal static Image KitGlyph(Transform p, string n, Sprite s)
        {
            if (s && s.name.StartsWith(DecorationPrefix, StringComparison.Ordinal) && !n.StartsWith(DecorationPrefix, StringComparison.Ordinal))
                n = DecorationPrefix + n;
            var im = Rect(n, p).gameObject.AddComponent<Image>();
            // 12-13 (QW, owner feedback): 裸放的小图标只加向下的薄影，保留原画轮廓。 建议
            im.sprite = s; im.enabled = s; im.raycastTarget = false; im.preserveAspect = true;
            if (s && (s.name.StartsWith("hud_", StringComparison.Ordinal) || s.name.StartsWith("act_", StringComparison.Ordinal)
                || s.name is "heart" or "sparkle" or "orn_sprout" or "orn_cloud"))
            {
                var shade = im.gameObject.AddComponent<Shadow>();
                shade.effectColor = new Color(.24f, .16f, .10f, .21f);
                shade.effectDistance = new Vector2(0, -1.6f);
            }
            return im;
        }
        public static Image KitImage(Transform parent, string name, float size)
        {
            var im = KitGlyph(parent, name, Kit(name));
            im.rectTransform.sizeDelta = Vector2.one * size;
            return im;
        }

        // Only the middle of the painting carries pigment. Keep its transparent feather on every side.

        // 12-24 (Claude): for pictures from a second camera: opaque whatever their alpha says (Resources/Shaders/UiFilm).
        static Material film;
        internal static Material Film => film ? film : film = new Material(Resources.Load<Shader>("Shaders/UiFilm")) { name = "ui film", hideFlags = HideFlags.HideAndDontSave };

        public static Image Panel(Transform parent, string name, Color color, Sprite sprite = null, bool raycast = true, bool shadow = false)
        {
            var im = Rect(name, parent).gameObject.AddComponent<Image>();
            // 12-12 (QT, precision round): Keep shadows and fibre out of the hit area and outside layout groups. 建议
            im.sprite = sprite ? sprite : FlatRound;
            im.type = im.sprite.border == Vector4.zero ? Image.Type.Simple : Image.Type.Sliced;
            im.color = color; im.raycastTarget = raycast;
            if (capsules.Contains(im.sprite)) im.gameObject.AddComponent<UiKitCapsuleFit>().Bind(im);
            // 12-24 (Claude): plates and keys lower than two corners: the slice alone presses the corners into ovals
            else if (im.sprite.name == "small" || im.sprite.name.Contains(" key")) im.gameObject.AddComponent<UiKitCapsuleFit>().Bind(im, false);
            switch (im.sprite.name)
            {
                // 12-12 (QT, precision round): Match the bubble's shadow to its rim and inset the grain from the corners. 建议
                case "panel":
                    Cast(im, SheetCorner, 8, 22, .20f);      // 12-24 (Claude): plain paper; the print showed as scraps between the cards
                    break;
                // 12-13 (QW, owner feedback): 姓名签投影与纸面圆角对齐，提示条用轻投影。 建议
                case "speech": Cast(im, 36, 6, 10, .18f); Paper(im.transform, inset: 16); break;
                case "speaker tab": Cast(im, 26, 3, 6, .16f); break;
                case "tip card": case "world tag": Cast(im, Corner, 2, 4, .14f); break;
                case "quote": Paper(im.transform, inset: 8); break;
                // 12-13 (QW, owner feedback): 细暗环随摇杆一起淡出，中心保留原透光度。 建议
                // 12-13 (QW, owner feedback): 使用环形外投影，避免底部阴影覆盖交互图案。 建议
                case "medal": Cast(im, 0, 4, 8, .15f); break;
                case "joy disc": Cast(im, 0, 1, 5, .82f); break;
                // 12-13 (QW, owner feedback): 任务和当前指引复用卡片纸纹。 建议
                case "paper": case "milk card": case "toast": case "tracked": case "request":
                    Cast(im, Corner, 3, 8, .10f); Paper(im.transform, inset: 8); break;
                case "empty":
                    // 12-13 (QW, owner feedback): 空槽水印是印在正文下方的底纹。 建议
                    var cloud = KitGlyph(im.transform, DecorationPrefix + "watermark", Kit6("orn_cloud"));
                    cloud.rectTransform.Fill(32); cloud.color = new Color(1, .94f, .82f, .18f);
                    break;
                default:
                    // 12-12 (QT, precision round): Match the non-intercepting launch plate to a real key. 建议
                    if (shadow && im.sprite.name.EndsWith(" key", StringComparison.Ordinal)) Cast(im, 42, 4, 8, .16f);
                    else if (shadow) Cast(im, Corner, 3, 6, .16f);
                    break;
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
            // 12-13 (QW, owner feedback): 单行标签用完整字框，字号设置沿用原始上限，避免省略号吞字和切换时累积缩放。 建议
            bool display = isBold && size >= FsBody;
            t.font = display ? Bold : Font; t.fontSharedMaterial = Firm(display); t.fontSize = size; t.color = color; t.alignment = align;
            t.text = text; t.characterSpacing = display ? 1f : .35f; t.lineSpacing = display ? 16 : 12;
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.Normal; t.overflowMode = TextOverflowModes.Overflow;
            t.fontSizeMin = size; t.fontSizeMax = size * TextScale; t.enableAutoSizing = TextScale > 1;
            return t;
        }
        // 12-23 (Claude): both faces are written with a thin pen. On a phone the strokes sank into the paper, so the shared ink is a little
        // broader; the shapes and widths stay as they are. 建议
        static readonly Material[] firm = new Material[2];
        static Material Firm(bool display)
        {
            int i = display ? 1 : 0;
            if (firm[i]) return firm[i];
            var face = display ? Bold : Font;
            firm[i] = new Material(face.material) { name = face.material.name + " firm", hideFlags = HideFlags.HideAndDontSave };
            firm[i].SetFloat(ShaderUtilities.ID_FaceDilate, display ? .10f : .16f);
            return firm[i];
        }
        internal static TextMeshProUGUI Single(TextMeshProUGUI t)
        {
            // 12-13 (QW, owner feedback): 单行标签用完整字框，字号设置沿用原始上限，避免省略号吞字和切换时累积缩放。 建议
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Overflow;
            // 12-13 (QX-U r2): 明确单行缩放下限，保留原有小型标注字号。 建议
            t.fontSizeMin = Mathf.Min(t.fontSize, 20 * Unit);
            t.enableAutoSizing = t.fontSizeMax > t.fontSizeMin;
            return t;
        }
        // The field and title menus share one outlined atlas across both light skies and dark foliage.
        static Material fieldInk;
        internal static void FieldInk(TextMeshProUGUI t)
        {
            t.font = Bold;
            t.color = Ivory;
            // The damage-number outline swallows the strokes of small HUD text. Share a lighter variant.
            if (!fieldInk && Resources.Load<Material>("Materials/FloatTextBold") is Material source)
            {
                fieldInk = new Material(source) { hideFlags = HideFlags.HideAndDontSave };
                fieldInk.SetFloat(ShaderUtilities.ID_FaceDilate, .36f);
                fieldInk.SetFloat(ShaderUtilities.ID_OutlineWidth, .24f);
                fieldInk.renderQueue = 3000;   // drawn in the order of the canvas, never over a page that covers the HUD
            }
            if (fieldInk) t.fontSharedMaterial = fieldInk;
            else FineEdge(t);
        }
        internal static void FineEdge(TextMeshProUGUI t)
        {
            t.outlineWidth = .12f; t.outlineColor = new Color32(51, 46, 38, 212);
        }
        // 12-13 (QW, owner feedback): 单行标签用完整字框，字号设置沿用原始上限，避免省略号吞字和切换时累积缩放。 建议
        public static void ApplyTextScale(Transform root, float previousScale)
        {
            foreach (var t in root.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                // 12-13 (QW, owner feedback): 单行标签用完整字框，字号设置沿用原始上限，避免省略号吞字和切换时累积缩放。 建议
                float size = t.fontSizeMax / previousScale;
                t.fontSizeMax = size * TextScale;
                t.fontSize = size;
                t.enableAutoSizing = t.fontSizeMax > t.fontSizeMin;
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

        // 12-12 (QT, precision round): Separate native hit handling from pressed/selected paper geometry.
        // 12-13 (QW, owner feedback): 共用触摸层、圆形快捷键与计量控件，滑轨和图标保持轻量。 建议
        internal static Button TapSurface(RectTransform host)
        {
            var tap = host.gameObject.AddComponent<Button>();
            tap.transition = Selectable.Transition.None;
            return tap;
        }

        // 12-13 (QW, owner feedback): 快捷键外部接收触摸，图标和名称在圆片内分行。 建议
        internal static RectTransform RoundKey(RectTransform parent, string name, Sprite sprite, string caption, Action click,
            float x, float y, float pitch, bool right = false, bool floating = false)
        {
            var hit = Panel(parent, name, Color.clear, FlatSmall);
            var cell = right ? hit.TopR(x, y, pitch, pitch) : hit.TopL(x, y, pitch, pitch);
            // 12-13 (QW, owner feedback): 放大圆键图案，标题和图案在各自的行内。 建议
            float diameter = Mathf.Min(pitch - GridStep, 13 * GridStep);
            if (floating)
            {
                // Keep the bag pickup animation on its own pivot, separate from the thumb target.
                var face = Rect("disc", cell).Middle(0, 0, diameter, diameter);
                var icon = KitGlyph(face, "icon", sprite);
                icon.Middle(0, 2.25f * GridStep, 8.25f * GridStep, 8.25f * GridStep);
                var shade = icon.GetComponent<Shadow>() ?? icon.gameObject.AddComponent<Shadow>();
                shade.effectColor = Hex("3B271B", .44f);
                shade.effectDistance = new Vector2(1, -3);
                var title = Single(Label(face, caption, FsSub, Ivory, true));
                FieldInk(title);
                title.Middle(0, -4 * GridStep, diameter - GridStep, 3.75f * GridStep);
                KitClick(hit, click, icon);
                return cell;
            }
            var disc = Panel(cell, "disc", Color.white, ButtonDisc, false, true).Middle(0, 0, diameter, diameter);
            KitClick(hit, click, disc.GetComponent<Image>());
            KitGlyph(disc, "icon", sprite).Middle(0, 1.8f * GridStep, 7 * GridStep, 7 * GridStep);
            if (right)
            {
                var tab = Panel(disc, "caption", WoodMid, Capsule, false).Middle(0, -3.5f * GridStep, diameter - 24, 4 * GridStep);
                Single(Label(tab, caption, FsMin, Ivory, true)).rectTransform.Fill(1);
            }
            else Single(Label(disc, caption, FsMin, WoodDark, true)).Middle(0, -3.5f * GridStep, diameter - 22, 3.5f * GridStep);
            return cell;
        }
        // 12-13 (QX-U, battle HUD): 战斗圆键把触区与圆纸面分开，图标和短名沿用 Kit6 的字号与按压反馈。 建议
        internal static Button BattleKey(RectTransform parent, string name, string icon, Action click, float cells)
        {
            float d = cells * GridStep;
            var hit = Panel(parent, "button " + name, Color.clear, FlatSmall);
            hit.rectTransform.sizeDelta = Vector2.one * d;
            var face = Panel(hit.transform, "disc", Color.white, ButtonDisc, false, true);
            face.rectTransform.Fill(GridStep * .5f);
            var button = KitClick(hit, click, face);
            if (icon != null)
                KitGlyph(face.transform, "icon", Kit(icon)).Middle(0, d * .14f, d * .5f, d * .5f);
            var caption = Single(Label(face.transform, name, FsMin, Ink, true));
            caption.name = "label";
            caption.Middle(0, -d * .23f, d * .70f, GridStep * 3.5f);
            return button;
        }

        // 12-24 (Claude, owner: "UI 对比参考还是有小瑕疵"): keys are seen smaller than they are touched. UiPress keeps the whole cell for the thumb;
        // what is drawn is a calmer key in the middle of it. 建议
        internal static float KeySeen => Mathf.Max(8.5f * GridStep, ControlSize * .78f);
        internal static T Slim<T>(this T key, float high = 0, float wide = 0) where T : Component
        {
            var r = (RectTransform)key.transform;
            var size = r.sizeDelta;
            var cut = new Vector2(wide > 0 ? Mathf.Max(0, size.x - wide) : 0, Mathf.Max(0, size.y - (high > 0 ? high : KeySeen)));
            r.sizeDelta = size - cut;
            r.anchoredPosition += new Vector2((.5f - r.pivot.x) * cut.x, (.5f - r.pivot.y) * cut.y);
            return key;
        }

        // 12-13 (QW, owner feedback): 开关沿用按键反馈，用滑块位置同时表达状态。 建议
        internal static Button ToggleKey(RectTransform parent, string text, bool on, Action click)
        {
            // 12-24 (Claude): the switch itself is the key. The white plate behind it was one more shape on a full row. 建议
            var hit = Panel(parent, "button " + text, Color.clear, FlatSmall);
            var track = Panel(hit.transform, "switch", on ? Grass : Hex("DACBAF"), Capsule, false);
            var key = KitClick(hit, click, track);
            track.Dock(1, .5f, 1, .5f, -GridStep, 0, 9 * GridStep, 5 * GridStep);
            Panel(track.transform, "thumb", Milk, FlatCircle, false, true).Middle((on ? 2 : -2) * GridStep, 0, 4 * GridStep, 4 * GridStep);
            Single(Label(hit.transform, text, FsBody, WoodDark, true, TextAlignmentOptions.Right)).Pad(GridStep, 0, 11.5f * GridStep, 0);
            return key;
        }

        // 12-13 (QX-U r2): 操作与原因保持同一行，长文按实际宽度换行，行高包含热区。 建议
        internal static RectTransform ActionLine(RectTransform list, string title, string detail, string label,
            Action click, bool enabled = true, bool primary = false, bool danger = false, Sprite icon = null)
        {
            float g = GridStep, h = ControlSize, right = label == null ? g : Mathf.Max(h, 30*g) + 3*g;
            float left = icon ? 13*g : g;
            // 12-13 (QX-U r3): The whole action, its reason and its art share one paper row.
            var row = ListRow(list, "row " + title, h, !danger && enabled);
            var t = Label(row, title, FsBody, WoodDark, true, TextAlignmentOptions.Left);
            float width = Mathf.Max(g, list.rect.width - left - right);
            float th = GridCeil(t.GetPreferredValues(title, width, 0).y * TextScale + .5f*g);
            // 12-13 (QX-U r3): Position the detail only after measuring both lines. 建议
            TextMeshProUGUI d = null;
            float dh = 0;
            if (!string.IsNullOrEmpty(detail))
            {
                d = Label(row, detail, FsSub, Ink, false, TextAlignmentOptions.Left);
                dh = GridCeil(d.GetPreferredValues(detail, width, 0).y * TextScale + .5f*g);
            }
            // 12-13 (QX-U r3): Give multi-line actions the same padding as a skill book. 建议
            float height = Mathf.Max(label != null ? h : 0, Mathf.Max(icon ? 15*g : 0, th + dh + 2*g));
            row.sizeDelta = new Vector2(0, height);
            if (dh > 0)
            {
                float y = (height - th - dh)/2;
                d.TopL(left, y + th, width, dh);
                t.TopL(left, y, width, th);
            }
            else t.TopL(left, 0, width, height);
            if (icon) KitGlyph(row, "icon", icon).Dock(0, .5f, 0, .5f, g, 0, 10*g, 10*g);
            if (label != null)
            {
                var key = Button(row, label, danger ? RoseTint : primary && enabled ? Yellow : Cream, WoodDark, FsBody, click);
                key.Dock(1, .5f, 1, .5f, -2*g, 0, right - 3*g, h).Slim();
                key.interactable = enabled;
            }
            return row;
        }
        // 12-13 (QW, owner feedback): 加减键沿用一致的加减符号尺寸。
        // 12-13 (QX-U r2): 数量使用同一组端点、步长和最多键，单件无需操作。 建议
        internal static void Quantity(RectTransform list, int n, int max, Action<int> change)
        {
            if (max <= 1) return;
            float h = ControlSize;
            var row = Rect("stepper", list);
            row.sizeDelta = new Vector2(0, h);
            var minus = StepKey(row, "−", () => change(n - 1));
            minus.TopL(0, 0, h, h).Slim(0, KeySeen); minus.interactable = n > 1;
            // 12-13 (QX-U r3): Keep the editable count visually between the two keys. 建议
            var value = Panel(row, "amount", Color.white, SlotFilled, false).TopL(h, 0, 10 * GridStep, h).Slim();
            Single(Label(value, n.ToString(), FsHeading, WoodDark, true)).rectTransform.Fill(4);
            var plus = StepKey(row, "+", () => change(n + 1));
            plus.TopL(h + 10 * GridStep, 0, h, h).Slim(0, KeySeen); plus.interactable = n < max;
            // 12-13 (QX-U r2): 端点显示当前上限，最小值从一件起。 建议
            var most = Button(row, $"最多 {max}", Cream, Ink, FsSub, () => change(max));
            most.TopR(0, 0, Mathf.Max(14 * GridStep, h), h).Slim(); most.interactable = n < max;
        }

        // 12-13 (QX-U r2): 短信息按字形实高排版，长说明两行后点开原文，正文不缩小。 建议
        internal static void Note(RectTransform list, string text, float size = FsSub, bool strong = false, bool fold = false)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            float w = Mathf.Max(GridStep, list.rect.width - 2 * GridStep);
            var row = Rect("note", list);
            var t = Label(row, text, size, strong ? WoodDark : Ink, strong, TextAlignmentOptions.Left);
            t.Pad(GridStep, 0, GridStep, 0);
            // 12-13 (QX-U r2): 按实际字号测量两行并生成完整省略文本，展开后保留原文。 建议
            t.enableAutoSizing = false;
            t.fontSize = size * TextScale;
            float full = t.GetPreferredValues(text, w, 0).y;
            row.sizeDelta = new Vector2(0, GridCeil(full + GridStep));
            float twoLines = t.GetPreferredValues("云\n云", w, 0).y;
            if (!fold || full <= twoLines + 1) return;
            float h = Mathf.Max(ControlSize, GridCeil(twoLines + GridStep));
            t.Pad(GridStep, 0, 10 * GridStep, 0);
            float width = w - 9 * GridStep;
            int lo = 0, hi = text.Length;
            while (lo + 1 < hi)
            {
                int mid = (lo + hi) / 2;
                if (t.GetPreferredValues(text.Substring(0, mid) + "…", width, 0).y <= twoLines + 1) lo = mid;
                else hi = mid;
            }
            if (lo > 0 && char.IsHighSurrogate(text[lo - 1])) lo--;
            string preview = text.Substring(0, lo).TrimEnd() + "…";
            var more = Single(Label(row, "详情", FsSub, WoodDark, true));
            more.TopR(0, 0, 9 * GridStep, h);
            bool expanded = false;
            void Show(bool all)
            {
                expanded = all;
                more.text = all ? "收起" : "详情";
                t.text = all ? text : preview;
                float height = all ? GridCeil(t.GetPreferredValues(text, width, 0).y + GridStep) : h;
                row.sizeDelta = new Vector2(0, Mathf.Max(h, height));
            }
            var hit = row.gameObject.AddComponent<Image>(); hit.color = Color.clear;
            KitClick(hit, () => Show(!expanded));
            Show(false);
        }

        // 12-13 (QX-U r2): 计数只占右下角，右上角留给选中勾。 建议
        internal static void CountBadge(RectTransform cell, int count)
        {
            string value = count.ToString();
            var badge = Panel(cell, "count", WoodMid, Capsule, false)
                .LowR(GridStep, GridStep, GridCeil(2 * GridStep + FsMin * value.Length), 4 * GridStep);
            Single(Label(badge, value, FsSub, Ivory, true)).rectTransform.Fill();
        }

        internal static Button StepKey(RectTransform parent, string symbol, Action change)
        {
            var key = Button(parent, symbol, Cream, Ink, FsHeading, change);      // 12-24: a key like the others (it was tinted twice, khaki when idle)
            var sign = key.GetComponentInChildren<TextMeshProUGUI>();
            sign.fontStyle |= FontStyles.Bold; sign.fontSize = FsDisplay; sign.fontSizeMax = FsDisplay * 1.35f; sign.enableAutoSizing = true;
            return key;
        }

        // 12-13 (QW, owner feedback): 共用细滑轨，拖动范围覆盖滑块。 建议
        internal static Slider SliderRow(RectTransform row, float value)
        {
            var trackImage = Panel(row, "slider", Color.white, BarTrack);
            var track = trackImage.Dock(1, .5f, 1, .5f, -16 * GridStep, 0, 36 * GridStep, 2 * GridStep);
            var fillArea = Rect("fill area", track).Fill(3);
            var fill = Panel(fillArea, "fill", Grass, BarFill, false).rectTransform.Fill();
            var area = Rect("handle area", track).Fill();
            // 12-25 (Claude): 滑块是我们的小飞艇，拖到哪儿就飞到哪儿（UI/FlyingKnob）。缺图时仍是奶纸色圆钮。 建议
            var ship = Kit6("act_airship"); var knob = Panel(area, "knob", ship ? Color.white : Cream, ship ? ship : FlatCircle, false);
            knob.rectTransform.sizeDelta = new Vector2(7.8f * GridStep, 7.6f * GridStep);
            track.gameObject.AddComponent<VolumeGrip>().handle = knob.rectTransform;
            var slider = track.gameObject.AddComponent<Slider>();
            slider.fillRect = fill; slider.handleRect = knob.rectTransform; slider.targetGraphic = knob;
            slider.value = value;
            track.gameObject.AddComponent<FlyingKnob>().Bind(slider, knob.rectTransform);
            return slider;
        }

        // 12-13 (QW, owner feedback): 列表共用纸卡与行高，亮底突出当前项。
        internal static RectTransform ListRow(RectTransform parent, string name, float height, bool bright)
        {
            var row = Panel(parent, name, Color.white, bright ? MilkCard : SubCard, false).rectTransform;
            row.sizeDelta = new Vector2(0, height);
            return row;
        }

        internal static Button KitClick(Image im, Action click, Graphic face = null)
        {
            var b = im.gameObject.AddComponent<Button>();
            b.targetGraphic = face ? face : im;
            var cs = b.colors;
            cs.highlightedColor = cs.selectedColor = Color.white;
            cs.pressedColor = new Color(.88f, .85f, .80f, 1);
            // 12-13 (QX-U r2): 禁用态不用透明度冲淡物品和标题。 建议
            cs.disabledColor = new Color(.83f, .82f, .80f, 1); cs.fadeDuration = .045f;
            b.colors = cs;
            im.gameObject.AddComponent<UiPress>();
            b.onClick.AddListener(() => { GameAudio.Play("click", .7f); click?.Invoke(); });
            return b;
        }
        // 12-12 (QT, precision round): Four states share the same outline. Selection is explicit, never inferred from keyboard focus. 建议
        internal static Sprite KeyFace(Color bg, bool down = false, bool selected = false, bool disabled = false, bool tab = false)
        {
            Color fill, lip, line;
            string family;
            if (disabled) { family = "ash"; fill = Hex("F3EBDC"); lip = line = Hex("E3D7C1"); }      // 12-24: pale paper; the grey of before looked dusty

            // 12-13 (QW, owner feedback): 选择态用芽绿，鹅黄留给主行动，弱操作用浅纸色。 建议
            else if (tab && selected) { family = "sprout"; fill = Hex("E6F5D6"); lip = Grass; line = Hex("8ABB66"); }
            else if (Same(bg, Yellow)) { family = "honey"; fill = Hex("FBD063"); lip = Hex("E4A53A"); line = Hex("EBB148"); }
            else if (Same(bg, Grass)) { family = "leaf"; fill = Grass; lip = Hex("78A957"); line = Hex("84B662"); }
            else if (Same(bg, WoodMid)) { family = "cocoa"; fill = WoodMid; lip = Hex("4E392C"); line = Hex("5A4334"); }
            // 12-12 (QT, precision round): Offer a soft blush family for pet care distinct from the coral danger key. 建议
            else if (Same(bg, Red)) { family = "coral"; fill = Hex("F09A88"); lip = Hex("D2705F"); line = Hex("DB7E6D"); }
            else if (Same(bg, RoseTint)) { family = "blush"; fill = Hex("F9CABF"); lip = Hex("E09D8D"); line = Hex("E7AB9C"); }
            // 12-13 (QW, owner feedback): 选择态用芽绿，鹅黄留给主行动，弱操作用浅纸色。 建议
            else if (Same(bg, Cream)) { family = "quiet"; fill = Milk; lip = Hex("E2D0AF"); line = Hex("E8D9BC"); }
            else { family = "oat"; fill = Hex("F8EEDB"); lip = Hex("DCC7A1"); line = Hex("E1CFAD"); }
            if (selected && !disabled && !tab) line = SelectedEdge;
            string key = family + (tab ? " tab" : " key") + (down ? " down" : "") + (selected ? " on" : "");
            if (down) fill *= new Color(.92f, .92f, .92f, 1);
            // 12-13 (QW, owner feedback): 选择态用芽绿，鹅黄留给主行动，弱操作用浅纸色。 建议
            return Surface(key, tab ? 16 : 42, fill, Finish.Raised, line, Stroke,
                lip: down || disabled ? 1 : 3, baseInk: lip);
        }

        // What the player can answer in a conversation: a light pill, leaf green while its page is open.
        internal static Sprite ChoiceFace(bool down, bool on) => Surface("choice" + (on ? " on" : "") + (down ? " down" : ""), 42,
            (on ? Hex("E6F5D6") : Milk) * (down ? new Color(.94f, .94f, .94f, 1) : Color.white), Finish.Raised,
            on ? Hex("8ABB66") : Hex("E8D9BC"), Stroke, lip: down ? 1 : 3, baseInk: on ? Grass : Hex("E2D0AF"));

        // 12-12 (QT, precision round): Attach the key skin to the visible face even when the tap area is larger. 建议
        internal static void Dress(Button b, Image face, TextMeshProUGUI label, Color bg, bool tab = false, bool selected = false)
        {
            b.transition = Selectable.Transition.None;
            var shade = Cast(face, tab ? 18 : 42, 4, 8, .16f);
            shade.transform.SetAsFirstSibling();
            b.GetComponent<UiPress>().Bind(face, shade, label, bg, tab, selected);
        }

        // 12-13 (QW, owner feedback): 选项卡和步进器复用分段键的小圆角与按压反馈。
        public static Button Button(Transform parent, string text, Color bg, Color fg, float size, Action onClick, Sprite sprite = null, bool tab = false)
        {
            // 12-12 (QT, precision round): Standard action labels are 24 px bold. Preserve custom icon buttons and rich captions. 建议
            bool key = bg.a >= .9f && (!sprite || sprite == Capsule || sprite == HudFrost || sprite == FlatRound || sprite == FlatSmall);
            // 12-13 (QW, owner feedback): 初始外形与后续按压态一致。
            var im = Panel(parent, "button " + text, key ? Color.white : bg, key ? KeyFace(bg, tab: tab) : sprite);
            var b = KitClick(im, onClick);
            // 12-13 (QW, owner feedback): 控件保留一行自适应空间，多行说明仅在显式换行处折行。 建议
            var ink = Same(bg, WoodMid) ? Ivory : Same(bg, Yellow) || Same(bg, Grass) ? Hex("453022") : fg == Muted ? Muted : WoodDark;
            // 12-13 (QX-U r2): 主操作独占标题字号，次操作保持正文字号。
            // 12-13 (QX-U r2): 主按钮正常字号和窄屏下限均在行动字号范围内。 建议
            bool primary = key && !tab && Same(bg, Yellow) && size >= FsBody;
            float type = primary ? FsHeading : key ? Mathf.Min(size, FsHeading) : size;
            var l = Single(Label(im.transform, text, type, key ? ink : Readable(bg, fg == Color.white ? WoodDark : fg), true));
            if (primary) l.fontSizeMin = 26 * Unit;
            l.name = "label"; l.Pad(key ? 10 : 6, key ? 6 : 2, key ? 10 : 6, 2);
            // 12-13 (QW, owner feedback): 让阴影和禁用态使用同一圆角。
            if (key) Dress(b, im, l, bg, tab);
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
            // 12-12 (QT, precision round): Keep the artwork small while retaining a full-size touch target. 建议
            size = Mathf.Max(Target, size);
            var hit = Panel(p, back ? "back" : "close", Color.clear, FlatSmall);
            hit.rectTransform.sizeDelta = Vector2.one * size;
            var b = KitClick(hit, a);
            float d = Mathf.Clamp(size * .72f, 52, 74);
            string key5 = back ? "btn_back" : "btn_close";
            // 12-12 (QT, precision round): Give cloud navigation the same soft contact shadow as the header badge. 建议
            Panel(hit.transform, "cloud shadow", Hex("3E2F26", .23f), SoftBlob, false).Middle(0, -8, d * 1.6f, d * 1.25f);
            var sp5 = Kit5(key5);
            if (sp5)
            {
                // 12-13 (QW, owner feedback): 返回与关闭云扣压低亮度，消除白底感。 建议
                var key = KitGlyph(hit.transform, "paper " + key5, sp5);
                key.color = Cream;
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
        // 12-12 (QT, precision round): Bind a shared cocoa cover, with a separate title so tabs and back buttons can move independently. 建议

        // 12-12 (QT, precision round): The visible switch floats inside the well while its hit area keeps the whole segment. 建议
        // 12-13 (QW, owner feedback): 统一分段按钮、标签和提示点，留整行汉字空间。 建议
        internal static RectTransform Segment(RectTransform p, string name, string text, bool on, Action click, float x, float y, float width, float height, Sprite icon = null)
        {
            const float g = GridStep;
            var hit = Panel(p, name, Color.clear, FlatSmall);
            hit.TopL(x, y, width, height);
            var face = Panel(hit.transform, "face", Color.white, on ? TabOn : TabOff, false);
            float margin = Mathf.Max(g, (height - KeySeen) * .5f);
            face.Pad(g * .5f, margin, g * .5f, margin);
            var key = KitClick(hit, click, face);
            var label = Single(Label(face.transform, text, FsSub, on ? WoodDark : Muted, true));
            // 12-24 (Claude): picture and word stand in the middle as one, chosen or not. The tick is a seal on the corner and moves nothing. 建议
            float room = width - g, art = 4.5f * g, gap = .6f * g, run = Mathf.Ceil(label.GetPreferredValues(text).x) + 2;
            bool stacked = icon && art + gap + run > room - g;
            float start = (room - art - gap - run) * .5f;
            if (!icon) label.Middle(0, 0, Mathf.Min(run, room - g), 4.4f * g);
            else if (stacked) label.Pad(4, 3, 4, 4.5f * g);
            else label.Dock(0, .5f, 0, .5f, start + art + gap, 1, run, 4.4f * g);
            Dress(key, face, label, CreamDark, true, on);
            if (icon)
            {
                var glyph = KitGlyph(face.transform, "icon", icon);
                if (stacked) glyph.Dock(.5f, 1, .5f, 1, 0, -4, 4 * g, 4 * g);
                else glyph.Dock(0, .5f, 0, .5f, start, 1, art, art);
                key.GetComponent<UiPress>().Icon(glyph);
            }
            if (on) KitGlyph(face.transform, "selection", Kit6("badge_check_yellow") ?? Kit("tick")).TopR(-.5f * g, -.9f * g, 2.8f * g, 2.8f * g);
            return face.rectTransform;
        }

        // 12-12 (QT, precision round): Reuse the HUD triangle for decorative tails, never for input. 建议
        internal static void Tail(RectTransform parent, float x, Color fill, Color rimColor)
        {
            Panel(parent, "tail edge", rimColor, Direction, false).Dock(0, 0, .5f, .5f, x, -3, 52, 25).localRotation = Quaternion.Euler(0, 0, 180);
            Panel(parent, "tail", fill, Direction, false).Dock(0, 0, .5f, .5f, x, 0, 40, 21).localRotation = Quaternion.Euler(0, 0, 180);
        }

        // 12-12 (QT, precision round): Warm at most one shared cut per frame between interactions, including first presses. 建议
        static bool paperReady;
        internal static System.Collections.IEnumerator WarmPaper()
        {
            if (paperReady) yield break;
            yield return null;
            _ = PanelFrame; yield return null;
            _ = ShadowShape(SheetCorner, 8, 22, 30); yield return null;
            _ = ShadowShape(Corner, 3, 8, 11); yield return null;
            _ = SlotIdle; yield return null;
            _ = SlotFilled; yield return null;
            _ = SlotWash; yield return null;
            _ = SlotActive; yield return null;
            _ = MilkCard; yield return null;
            _ = SubCard; yield return null;
            _ = TabOn; yield return null;
            _ = TabOff; yield return null;
            _ = SpeechCard; yield return null;
            // 12-13 (QW, owner feedback): 预热实际使用的对话纸影和常用切片。 建议
            _ = ShadowShape(36, 6, 10, 16); yield return null;
            _ = NameTab; yield return null;
            _ = RequestCard; yield return null;
            _ = TrackedCard; yield return null;
            _ = QuoteCard; yield return null;
            _ = TipCard; yield return null;
            _ = KeyFace(CreamDark, disabled: true); yield return null;
            _ = KeyShadow(false, true); yield return null;
            _ = KeyShadow(true, false); yield return null;
            _ = KeyShadow(true, true); yield return null;
            _ = KeyFace(CreamDark, true, tab: true); yield return null;
            _ = KeyFace(CreamDark, true, true, tab: true); yield return null;
            // 12-13 (QW, owner feedback): 选择态用芽绿，鹅黄留给主行动，弱操作用浅纸色。 建议
            _ = Cover; yield return null;
            foreach (var color in new[] { Yellow, Cream, CreamDark, WoodMid, Grass, Red, RoseTint })
            {
                _ = KeyFace(color); yield return null;
                _ = KeyFace(color, true); yield return null;
            }
            _ = Kit6("pattern_oat_check"); yield return null;
            _ = Vignette; yield return null;
            _ = Pointer; yield return null;
            _ = MapWash; yield return null;
            foreach (var tint in new[] { Sky, Grass, Red, Orange, Hex("B9A0D0") })
            {
                _ = MeterFill(tint); yield return null;
            }
            paperReady = true;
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
        // 12-13 (QW, owner feedback): 贴在角上的提示点允许叠放，勾选和锁定图标仍参与布局检查。 建议
        internal static RectTransform Badge(Transform parent, float x = 8, float y = 8)
            => KitGlyph(parent, DecorationPrefix + "dot_red_sticker", Kit("dot_red_sticker")).TopR(x, y, 3 * GridStep, 3 * GridStep);

        public static RectTransform Chip(Transform parent, string text, Color color, float width = 96, float height = 46)
        {
            // 12-13 (QW, owner feedback): 统一分段按钮、标签和提示点，留整行汉字空间。 建议
            height = Mathf.Max(4 * GridStep, height);
            width = Mathf.Max(width, FsMin + 12);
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
// 12-12 (QT, precision round): Share the same cached colour key in warm-up and during bar updates. 建议
        static Sprite MeterFill(Color c)
        {
            var ink = Same(c, Sky) ? Hex("6FB9CE") : Same(c, Grass) ? Hex("8BC06A") : c;
            return Surface("meter " + ColorUtility.ToHtmlStringRGB(ink), 9, ink, Finish.Meter, capsule: true);
        }


        // 12-12 (QT, precision round): Keep the real fill transform for tests and animations. The end sticker rides it. 建议
        public class Bar
        {
            public Image fill, tip;
            public TextMeshProUGUI value;
            public RectTransform root;
            // 12-12 (QT, precision round): Skip string conversions on repeated calm and life refreshes.
            Color lastTint;
            bool tinted;
            public void Tint(Color c)
            {
                if (tinted && c == lastTint) return;
                tinted = true; lastTint = c;
                // 12-12 (QT, precision round): Use the prewarmed meter cut only on tint changes. 建议
                fill.sprite = MeterFill(c);
            }
        }
        // 12-13 (QW, owner feedback): 属性行共用文字基线，进度条和末尾数值分别占列。 建议
        internal static void StatRow(Transform parent, string label, float x, float y, float length, float valueWidth,
            Color tint, float fraction, string value, string icon = null)
        {
            if (icon != null)
            {
                KitImage(parent, icon, 3 * GridStep).TopL(x, y + GridStep * .5f, 3 * GridStep, 3 * GridStep);
                x += 4 * GridStep;
            }
            Single(Label(parent, label, FsSub, Ink, true, TextAlignmentOptions.Left)).TopL(x, y, 7 * GridStep, 4 * GridStep);
            x += 8 * GridStep;
            var bar = MakeBar(parent, label, tint);
            bar.root.TopL(x, y + GridStep, length, 2 * GridStep);
            SetBar(bar, fraction, "");
            Single(Label(parent, value, FsMin, WoodDark, true, TextAlignmentOptions.Left))
                .TopL(x + length + 2 * GridStep, y, valueWidth, 4 * GridStep);
        }

        public static Bar MakeBar(Transform parent, string name, Color fillColor)
        {
            var root = Panel(parent, name, Color.white, BarTrack, false).rectTransform;
            var f = Panel(root, "fill", Color.white, BarFill, false);
            // 12-12 (QR, review round 9): Keep round ends and restore the left inset after moving the pivot. 建议
            f.rectTransform.Fill(3); f.rectTransform.pivot = new Vector2(0, .5f);
            f.rectTransform.offsetMin = new Vector2(3, 3);
            var t = Label(root, "", FsMin, WoodDark, true); t.rectTransform.Fill();
            // 12-12 (QT, precision round): Give the larger partner meters the same moving endpoint as the HUD. 建议
            var bar = new Bar { root = root, fill = f, value = t };
            bar.Tint(fillColor);
            // 12-13 (QW, owner feedback): 共用触摸层、圆形快捷键与计量控件，滑轨和图标保持轻量。 建议
            if (name is "hp" or "hunger" or "exp" or "calm" or "vigor" or "经验" or "好感" or "caught" or "fuel")
            {
                bar.tip = KitGlyph(f.transform, "tip", Kit6("badge_star_gold"));
                // 12-13 (QW, owner feedback): 窄条内高扣去上下描边，星尖退进填充区，低值仍随填充隐藏。 建议
                bool slim = name is "hp" or "hunger" or "calm" or "vigor";
                float size = (slim ? 1.25f : 2) * GridStep;
                bar.tip.Dock(1, .5f, .5f, .5f, slim ? -.75f * GridStep : -3, 0, size, size);
            }
            return bar;
        }
        public static void SetBar(Bar b, float frac, string text)
        {
            frac = Mathf.Clamp01(frac);
            // 12-12 (QR, review round 9): Scale the inset along with the usable length so a nearly empty bar cannot flip. 建议
            b.fill.rectTransform.anchorMax = new Vector2(frac, 1);
            b.fill.rectTransform.offsetMax = new Vector2(3 - 6 * frac, -3);
            // 12-12 (QT, precision round): A zero fill must leave no floating star behind. 建议
            b.fill.enabled = frac > 0; b.value.text = text;
            if (b.tip) b.tip.enabled = frac > 0 && frac * b.root.rect.width >= 16;
        }
    }

    // 12-12 (QT, precision round): A single repeating quad keeps the paper weave at constant scale as the sheet resizes. 建议
    internal sealed class UiPaperTile : RawImage
    {
        protected override void OnRectTransformDimensionsChange() { base.OnRectTransformDimensionsChange(); Fit(); }
        internal void Fit()
        {
            if (!texture) return;
            var r = rectTransform.rect;
            uvRect = new UnityEngine.Rect(0, 0, r.width / (texture.width * UiKit.Unit), r.height / (texture.height * UiKit.Unit));
        }
    }
    // Preserve *circular* caps on a 12-unit meter as well as a 96-unit key.
    // Sliced Image alone compresses the two axes of its corners independently.
    internal sealed class UiKitCapsuleFit : UIBehaviour
    {
        Image image, shade;
        bool round;
        float radius, pad;
        // 12-12 (QR, review round 9): Only the capsule's slice density depends on its height. 建议
        // 12-24 (Claude): other plates keep their own corner and only shrink it when they are lower than two of them.
        internal void Bind(Image target, bool capsule = true) { image = target; round = capsule; Fit(); }
        // The shadow keeps to the shape of its face: r and margin in the 128-unit drawing.
        internal void Shade(Image shadow, float r, float margin) { shade = shadow; radius = r; pad = margin; Fit(); }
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
            var cut = image.sprite.border;
            float m = (round ? cut.x * 2 : Mathf.Max(cut.x + cut.z, cut.y + cut.w)) * reference / (image.sprite.pixelsPerUnit * d);
            // 12-24 (Claude): a key is a capsule at every height; upright and squarish plates keep their own corner. 建议
            bool pill = image.sprite.name.EndsWith(" key", StringComparison.Ordinal) || image.sprite.name.Contains(" key ");
            if (!round) m = Mathf.Max(pill && (rect.width > rect.height * 1.6f || Mathf.Abs(rect.width - rect.height) < 3) ? .62f : 1, m);
            if (m > 0 && !Mathf.Approximately(m, image.pixelsPerUnitMultiplier)) image.pixelsPerUnitMultiplier = m;
            if (!shade) return;
            float unit = round ? d / (2 * radius) : UiKit.Unit / m, k = UiKit.Unit / unit;      // canvas units per unit of the drawing
            if (!Mathf.Approximately(k, shade.pixelsPerUnitMultiplier)) shade.pixelsPerUnitMultiplier = k;
            shade.rectTransform.Fill(-pad * unit);
        }
    }
}
