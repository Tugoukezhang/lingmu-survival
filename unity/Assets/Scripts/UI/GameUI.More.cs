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
            // 12-13 (QW, owner feedback): 设置行共用网格，滑杆与分段键右对齐。 建议
            // 12-13 (QW, owner feedback): 设置标题不穿过存档状态签。 建议
            var b = NewBox("设置", new Vector2(124 * GridStep, 104 * GridStep));
            ((RectTransform)b.Find("title")).SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 44 * GridStep);
            // 12-13 (QX-S, save/flow): A malformed historical timestamp must not prevent opening settings.
            var when = s.savedAt > 0 && s.savedAt <= System.DateTimeOffset.MaxValue.ToUnixTimeMilliseconds()
                ? System.DateTimeOffset.FromUnixTimeMilliseconds(s.savedAt).ToLocalTime().ToString("HH:mm") : "--:--";
            // 12-12 (QT, precision round): Keep saved-at information on a separate, readable capsule in the cocoa cover. 建议
            // 12-13 (QW, owner feedback): 设置行共用网格，滑杆与分段键右对齐。 建议
            var saved = Panel(b, "save stamp", CreamDark, Capsule, false).TopR(14 * GridStep, 2 * GridStep, 52 * GridStep, 6 * GridStep);
            // 12-13 (QW, owner feedback): 存档状态图文分列。 建议
            KitImage(saved, "orn_cloud", 56).TopL(8, 4, 56, 48);
            // 12-13 (QX-S, save/flow): Never promise automatic saving in a protected slot.
            var store = GameSession.Store;
            string status = store.ReadOnly ? "只读 · 不保存进度" : store.lastError != null ? $"保存异常 · 上次 {when}" : $"进度会自动保存（上次 {when}）";
            Single(Label(saved, status, FsSub, Ink, true)).Pad(72, 2, 10, 0);
            // 12-13 (QW, owner feedback): 在音效下加一行，保留原按钮热区、字号和底部操作栏。 建议
            const float rowHeight = 12 * GridStep, keyTop = (rowHeight - Target) / 2;
            float y = -11 * GridStep;
            int stripe = 0;
            RectTransform Row(string label)
            {
                // 12-13 (QW, owner feedback): 六行采用同一中线，图标直接贴在交替色纸面上。 建议
                var row = ListRow(b, "row " + label, rowHeight, stripe++ % 2 != 0);
                row.Dock(.5f, 1, .5f, 1, 0, y, 116 * GridStep, rowHeight);
                KitGlyph(row, "icon", label switch {
                    "字号" => Kit("hud_dex"), "画质" => Kit("hud_camera"), "帧率" => Kit("icon_wind_gale"),
                    "音乐" => Kit5("icon_music"), "震动" => Kit("sparkle"), _ => Kit("hud_settings")
                }).Dock(0, .5f, 0, .5f, 3 * GridStep, 0, 7 * GridStep, 7 * GridStep);
                Label(row, label, FsBody, WoodDark, true, TextAlignmentOptions.Left)
                    .Dock(0, .5f, 0, .5f, 13 * GridStep, 0, 22 * GridStep, 7 * GridStep);
                y -= rowHeight + GridStep;
                return row;
            }
            void Choice(RectTransform row, string[] options, int current, System.Action<int> pick)
            {
                // 12-13 (QW, owner feedback): 分段键和凹槽在新行高内共用上边距。 建议
                Panel(row, "well", Color.white, SlotFilled, false).TopR(3 * GridStep, keyTop, 60 * GridStep, Target);
                for (int i = 0; i < options.Length; i++)
                {
                    int k = i;
                    // 12-13 (QW, owner feedback): 保持分段按钮与凹槽同心。 建议
                    Segment(row, "button " + options[i], options[i], i == current, () => { pick(k); Fill("settings"); }, (53 + i * 30) * GridStep, keyTop, 30 * GridStep, Target);
                }
            }
            void Volume(RectTransform row, float value, System.Action<float> set)
            {
                // 12-13 (QW, owner feedback): 设置行共用网格，滑杆与分段键右对齐。 建议
                var sl = SliderRow(row, value);
                var pct = Single(Label(row, Mathf.RoundToInt(value * 100) + "%", FsSub, WoodDark, true, TextAlignmentOptions.Right));
                // 12-13 (QW, owner feedback): 设置行共用网格，滑杆与分段键右对齐。 建议
                pct.Dock(1, .5f, 1, .5f, -3 * GridStep, 0, 10 * GridStep, 5 * GridStep);
                // 12-12 (QT, precision round): Refresh percentage only on a new step; leave value persistence with the existing callback. 建议
                int percent = Mathf.RoundToInt(value * 100);
                sl.onValueChanged.AddListener(v =>
                {
                    float q = Mathf.Round(v * 20f) / 20f;
                    int next = Mathf.RoundToInt(q * 100);
                    if (next == percent) return;
                    percent = next; pct.SetText("{0}%", (float)next); set(q);
                });
                // 12-13 (QW, owner feedback): 设置行共用网格，滑杆与分段键右对齐。 建议
                var minus = StepKey(row, "−", () => { set(Mathf.Max(0, Mathf.Round(sl.value * 10 - 1) / 10)); Fill("settings"); });
                minus.Dock(1, .5f, 1, .5f, -59 * GridStep, 0, Target, Target);
            }
            // 12-13 (QW, owner feedback): 切换字号时重算浮标宽度，避免沿用小字时的短底板。 建议
            Choice(Row("字号"), new[] { "标准", "大" }, Prefs.LargeText ? 1 : 0, k =>
            {
                float previous = TextScale;
                Prefs.LargeText = k == 1;
                ApplyTextScale(transform, previous);
                labelLooks.Clear();
            });
            Choice(Row("画质"), new[] { "流畅", "精美" }, Prefs.Quality, k => Prefs.Quality = k);
            Choice(Row("帧率"), new[] { "省电 30", "流畅 60" }, Prefs.Fps60 ? 1 : 0, k => Prefs.Fps60 = k == 1);
            Volume(Row("音乐"), Prefs.Music, v => { Prefs.Music = v; GameAudio.Refresh(); });
            Volume(Row("音效"), Prefs.Sfx, v => { Prefs.Sfx = v; GameAudio.Refresh(); });
            // 12-13 (QW, owner feedback): 震动单独开关，点击后立即回显，与音量互不影响。 建议
            bool vibration = Prefs.Haptics;
            var toggle = ToggleKey(Row("震动"), vibration ? "已开启" : "已关闭", vibration,
                () => { Prefs.Haptics = !vibration; Fill("settings"); });
            toggle.name = "button 震动";
            toggle.TopR(3 * GridStep, keyTop, 30 * GridStep, Target);

            bool guideLeft = !Guide.Done(s);
            if (guideLeft)
            {
                bool off = Guide.State(s).off;
                // 12-13 (QW, owner feedback): 目标开关显示当前状态，离开页面保持次要。 建议
                var g = ToggleKey(b, off ? "打开新手目标" : "关闭新手目标", !off,
                    () => { Guide.SetOff(s, !off); session.Save(); RefreshHud(); Fill("settings"); });
                g.Dock(.5f, 0, 1, 0, -GridStep, 1.5f * GridStep, 38 * GridStep, Target);
            }
            // 12-13 (QW, owner feedback): 设置行共用网格，滑杆与分段键右对齐。 建议
            var title = Button(b, "回到标题页", CreamDark, WoodDark, FsBody, () => { session.ReturnToTitle(); Close(); });
            title.Dock(.5f, 0, guideLeft ? 0 : .5f, 0, guideLeft ? GridStep : 0, 1.5f * GridStep, 38 * GridStep, Target);
        }
    }
    // 12-12 (QT, precision round): Respond to pointer events without a per-frame slider polling loop. 建议
    // 12-13 (QW, owner feedback): 轨道只占两格，手指可在滑块边缘按下，安全区变动时重算。 建议
    internal sealed class VolumeGrip : UnityEngine.EventSystems.UIBehaviour, UnityEngine.EventSystems.IPointerDownHandler, UnityEngine.EventSystems.IPointerUpHandler
    {
        // 12-13 (QW, owner feedback): 轨道只占两格，手指可在滑块边缘按下，安全区变动时重算。 建议
        internal RectTransform handle;
        protected override void OnEnable() { base.OnEnable(); Fit(); }
        protected override void OnRectTransformDimensionsChange() { base.OnRectTransformDimensionsChange(); Fit(); }
        void Fit()
        {
            var track = GetComponent<Image>();
            if (!track || !transform.parent) return;
            float y = Mathf.Min(0, (track.rectTransform.rect.height - UiPress.TapSize(transform.parent)) * .5f);
            track.raycastPadding = new Vector4(-4 * GridStep, y, -4 * GridStep, y);
        }
        public void OnPointerDown(UnityEngine.EventSystems.PointerEventData e) => handle.localScale = Vector3.one * 1.12f;
        public void OnPointerUp(UnityEngine.EventSystems.PointerEventData e) => handle.localScale = Vector3.one;
    }
}
