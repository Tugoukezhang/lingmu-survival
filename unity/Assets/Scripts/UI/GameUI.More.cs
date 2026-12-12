// HUD panels ported from the web version's top-right buttons: daily tasks (任务), the island map (地图) and settings (设置).
using System.Collections.Generic;
using System.Linq;
using Lingmu.Game;
using Lingmu.Player;
using Lingmu.Rules;
using Lingmu.World;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Lingmu.UI.UiKit;

namespace Lingmu.UI
{
    public partial class GameUI
    {
        // ---------- settings ----------
        void FillSettings()
        {
            var s = session.S;
            var b = NewBox("设置", new Vector2(1180, 1016));
            var when = s.savedAt > 0 ? System.DateTimeOffset.FromUnixTimeMilliseconds(s.savedAt).ToLocalTime().ToString("HH:mm") : "--:--";
            // 12-12 (QT, precision round): Keep saved-at information on a separate, readable capsule in the cocoa cover. 建议
            var saved = Panel(b, "save stamp", CreamDark, Capsule, false).TopR(138, 18, 524, 60);
            KitImage(saved, "orn_cloud", 66).TopL(-8, 2, 66, 52);
            Single(Label(saved, $"进度会自动保存（上次 {when}）", FsSub, Ink, true)).Pad(54, 2, 10, 0);
            float y = -114;
            int stripe = 0;
            RectTransform Row(string label)
            {
                // 12-12 (QT, precision round): Alternate milk and oat leaves with related feature seals. 建议
                var row = Panel(b, "row " + label, Color.white, stripe++ % 2 == 0 ? SubCard : MilkCard, false)
                    .Dock(.5f, 1, .5f, 1, 0, y, 1080, 124);
                var seal = Medal(row, "option", 82, label is "音乐" or "音效" ? LeafTint : SeaTint).TopL(20, 18, 82, 82);
                KitGlyph(seal, "icon", label switch {
                    "字号" => Kit("hud_dex"), "画质" => Kit("hud_camera"), "帧率" => Kit("icon_wind_gale"),
                    "音乐" => Kit5("icon_music"), _ => Kit("hud_settings")
                }).rectTransform.Fill(10);
                Label(row, label, FsBody, WoodDark, true, TextAlignmentOptions.Left).TopL(122, 27, 220, 62);
                y -= 146;
                return row;
            }
            void Choice(RectTransform row, string[] options, int current, System.Action<int> pick)
            {
                // 12-12 (QT, precision round): Anchor the two explicit selections in the same recessed switch as the drawer. 建议
                Panel(row, "well", Color.white, SlotFilled, false).TopR(36, 6, 556, 110);
                for (int i = 0; i < options.Length; i++)
                {
                    int k = i;
                    Segment(row, "button " + options[i], options[i], i == current, () => { pick(k); Fill("settings"); }, 488 + i * 278, 6, 278, 110);
                }
            }
            void Volume(RectTransform row, float value, System.Action<float> set)
            {
                // 12-12 (QR, review round 9): Let a finger grab the full slider height without inflating the painted track. Leave space beside minus. 建议
                var trackImage = Panel(row, "slider", Color.white, BarTrack, true);
                // 12-12 (QT, precision round): Draw a 14-pixel groove without reducing the drag target. 建议
                const float height = 14 * Unit;
                var track = trackImage.Dock(1, .5f, 1, .5f, -160, 0, 340, height);
                float pad = (height - UiPress.TapSize(modalSafe)) * .5f;
                trackImage.raycastPadding = new Vector4(0, pad, 0, pad);
                var fillArea = Rect("fill area", track).Fill(3);
                var fillImg = Panel(fillArea, "fill", Grass, BarFill, false); fillImg.rectTransform.Fill();
                var handleArea = Rect("handle area", track).Fill();
                var knobImg = Panel(handleArea, "knob", Color.white, Kit5("slider_knob_cloud") ?? Kit5("slider_knob") ?? FlatCircle, false);
                // 12-12 (QT, precision round): Make the cloud easy to see under a fingertip. 建议
                knobImg.rectTransform.sizeDelta = new Vector2(76, 62);
                track.gameObject.AddComponent<VolumeGrip>().handle = knobImg.rectTransform;
                var sl = track.gameObject.AddComponent<Slider>();
                sl.fillRect = fillImg.rectTransform; sl.handleRect = knobImg.rectTransform; sl.targetGraphic = knobImg;
                sl.minValue = 0f; sl.maxValue = 1f; sl.value = value;
                var pct = Single(Label(row, Mathf.RoundToInt(value * 100) + "%", FsSub, WoodDark, true, TextAlignmentOptions.Right));
                pct.rectTransform.Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-24, 0), new Vector2(90, 44));
                // 12-12 (QT, precision round): Refresh percentage only on a new step; leave value persistence with the existing callback. 建议
                int percent = Mathf.RoundToInt(value * 100);
                sl.onValueChanged.AddListener(v =>
                {
                    float q = Mathf.Round(v * 20f) / 20f;
                    int next = Mathf.RoundToInt(q * 100);
                    if (next == percent) return;
                    percent = next; pct.SetText("{0}%", (float)next); set(q);
                });
                // 12-12 (QR, review round 9): Share the stepper's matte minus and avoid the oversized painted rim. 建议
                // 12-12 (QT, precision round): Continue from the value the thumb shows after a drag. 建议
                var minus = Button(row, "−", Milk, WoodDark, FsTitle, () => { set(Mathf.Max(0, Mathf.Round(sl.value * 10 - 1) / 10)); Fill("settings"); }, HudFrost);
                // 12-12 (QT, precision round): Leave room for the cloud even when volume is zero. 建议
                minus.Dock(1, .5f, 1, .5f, -562, 0, Target, Target);
            }
            Choice(Row("字号"), new[] { "标准", "大" }, Prefs.LargeText ? 1 : 0, k => { Prefs.LargeText = k == 1; ApplyTextScale(transform); });
            Choice(Row("画质"), new[] { "流畅", "精美" }, Prefs.Quality, k => Prefs.Quality = k);
            Choice(Row("帧率"), new[] { "省电 30", "流畅 60" }, Prefs.Fps60 ? 1 : 0, k => Prefs.Fps60 = k == 1);
            Volume(Row("音乐"), Prefs.Music, v => { Prefs.Music = v; GameAudio.Refresh(); });
            Volume(Row("音效"), Prefs.Sfx, v => { Prefs.Sfx = v; GameAudio.Refresh(); });

            bool guideLeft = !Guide.Done(s);
            if (guideLeft)
            {
                bool off = Guide.State(s).off;
                var g = Button(b, off ? "打开新手目标" : "关闭新手目标", Cream, WoodDark, FsBody, () => { Guide.SetOff(s, !off); session.Save(); RefreshHud(); Fill("settings"); });
                // 12-12 (QT, precision round): Match both footer hit areas and the single primary label. 建议
                ((RectTransform)g.transform).Place(new Vector2(0.5f, 0), new Vector2(1, 0), new Vector2(-14, 40), new Vector2(360, 110));
            }
            var title = Button(b, "回到标题页", Yellow, WoodDark, FsTitle, () => { session.ReturnToTitle(); Close(); });
            ((RectTransform)title.transform).Place(new Vector2(0.5f, 0), new Vector2(guideLeft ? 0 : 0.5f, 0), new Vector2(guideLeft ? 14 : 0, 40), new Vector2(360, 110));
        }
    }
    // 12-12 (QT, precision round): Respond to pointer events without a per-frame slider polling loop. 建议
    internal sealed class VolumeGrip : MonoBehaviour, UnityEngine.EventSystems.IPointerDownHandler, UnityEngine.EventSystems.IPointerUpHandler
    {
        internal RectTransform handle;
        public void OnPointerDown(UnityEngine.EventSystems.PointerEventData e) => handle.localScale = Vector3.one * 1.12f;
        public void OnPointerUp(UnityEngine.EventSystems.PointerEventData e) => handle.localScale = Vector3.one;
    }
}
