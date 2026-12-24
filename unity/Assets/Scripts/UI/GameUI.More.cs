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
        // 12-13 (QX-U r3): Keep every setting and the footer visible together.
        void FillSettings()
        {
            var s = session.S;
            // 12-13 (QX-U r3): Fixed rows for the whole page. Two columns leave room for larger physical targets. 建议
            float h = ControlSize, g = GridStep;
            bool paired = h > Target;
            bool even = paired && h <= 15*g;      // 12-24: room for the close key above the rows, so that all rows are equally wide
            float top = !paired ? 12*g : even ? h + .5f*g : 11*g;
            float rowHeight = paired ? Mathf.Max(h, 17*g) : 12*g;
            float foot = top + (paired ? 3*rowHeight + 10*g : 6*(rowHeight + g));
            var b = NewBox("设置", new Vector2((paired ? 174 : 132)*g, foot + h + 3*g));
            var when = s.savedAt > 0 && s.savedAt <= System.DateTimeOffset.MaxValue.ToUnixTimeMilliseconds()
                // 12-13 (QX-U r2): 跨日存档也能核对日期，避免只看时分误判。
                ? System.DateTimeOffset.FromUnixTimeMilliseconds(s.savedAt).ToLocalTime().ToString("MM-dd HH:mm") : null;
            var store = GameSession.Store;
            string status = store.ReadOnly ? "只读 · 不保存进度" : store.lastError != null ? "保存异常" + (when == null ? "" : $" · 上次 {when}") :
                "进度会自动保存" + (when == null ? "" : $"（上次 {when}）");
            // 12-13 (QX-U r3): Keep the timestamp on a light cloud stamp and alternate the two paper tints. 建议
            var saved = Panel(b, "save stamp", CreamDark, Capsule, false).TopR(h + 2*g, 1.5f*g, 68*g, 7*g);
            KitImage(saved, "orn_cloud", 6*g).TopL(g, g, 6*g, 5*g);
            Single(Label(saved, status, FsSub, Ink, true)).Pad(8*g, 0, 2*g, 0);
            int stripe = 0;
            float width = b.rect.width - 8*g;
            float keyTop = (rowHeight - h)/2;
            RectTransform Row(string label)
            {
                int index = stripe++;
                bool volume = label == "音乐" || label == "音效";
                float span = paired ? (width - 2*g - (index < 2 && !even ? h : 0))/2 : width;
                float y = top + (paired ? index / 2 : index)*(rowHeight + g);
                var row = ListRow(b, "row " + label, rowHeight, index % 2 != 0);
                row.TopL(4*g + (paired ? index % 2 * (span + 2*g) : 0), y, span, rowHeight + (paired && volume ? 7*g : 0));
                float mid = paired && volume ? 3.5f*g : rowHeight/2;
                KitGlyph(row, "icon", label switch {
                    "字号" => Kit("hud_dex"), "画质" => Kit("hud_camera"), "帧率" => Kit("icon_wind_gale"),
                    "音乐" => Kit5("icon_music"), "震动" => Kit6("set_shake") ?? Kit("sparkle"), _ => Kit6("set_sound") ?? Kit("hud_settings")
                }).TopL(2*g, mid-3*g, 6*g, 6*g);
                Single(Label(row, label, FsBody, WoodDark, true, TextAlignmentOptions.Left)).TopL(9*g, mid-3*g, 12*g, 6*g);
                return row;
            }
            void Choice(RectTransform row, string[] options, int current, System.Action<int> pick)
            {
                float span = paired ? Mathf.Max(22*g, h) : 30*g;
                float x = row.rect.width - 2*g - 2*span;
                // 12-13 (QX-U r3): The two labels belong to the shared well, clear of neighbouring frames. 建议
                var well = Panel(row, "well", Color.white, SlotFilled, false).TopL(x, keyTop, 2*span, h);
                for (int i = 0; i < options.Length; i++)
                {
                    int k = i;
                    Segment(well, "button " + options[i], options[i], i == current, () => { pick(k); Fill("settings"); },
                        i * span, 0, span, h);
                }
            }
            // 12-13 (QX-U r2): 滑动、轻点统一每步百分之五，两端停用对应按键。 建议
            void Volume(RectTransform row, float value, System.Action<float> set)
            {
                var sl = SliderRow(row, value);
                sl.maxValue = 20; sl.wholeNumbers = true;
                sl.SetValueWithoutNotify(Mathf.Round(value * 20));
                // 12-13 (QX-U r3): Leave the four-grid slider grab margin on both sides clear of the step keys. 建议
                float x = (paired ? 2 : 25)*g, y = keyTop + (paired ? 7*g : 0);
                float end = row.rect.width - (paired ? 2 : 17)*g;
                sl.TopL(x + h + 5*g, y + h/2 - g, end - x - 2*h - 10*g, 2*g);
                var minus = StepKey(row, "−", () => sl.value--);
                minus.TopL(x, y, h, h).Slim(KeySeen, KeySeen);
                var plus = StepKey(row, "+", () => sl.value++);
                plus.TopL(end - h, y, h, h).Slim(KeySeen, KeySeen);
                var pct = Single(Label(row, "", FsBody, WoodDark, true));
                pct.TopR(g, 0, 14*g, paired ? 7*g : rowHeight);
                void Display(float step)
                {
                    pct.text = Mathf.RoundToInt(step * 5) + "%";
                    minus.interactable = step > 0; plus.interactable = step < 20;
                }
                Display(sl.value);
                sl.onValueChanged.AddListener(n => { Display(n); set(n / 20f); });
            }
            Choice(Row("字号"), new[] { "标准", "大" }, Prefs.LargeText ? 1 : 0, k =>
            {
                float previous = TextScale;
                Prefs.LargeText = k == 1;
                ApplyTextScale(transform, previous);
                labelLooks.Clear();
            });
            Choice(Row("画质"), new[] { "标准", "精美" }, Prefs.Quality, k => Prefs.Quality = k);
            var frame = Row("帧率");
            // 12-13 (QX-U r3): In a paired row put the battery note under the frame label. 建议
            var frameLabel = frame.GetComponentInChildren<TextMeshProUGUI>();
            frameLabel.text = "目标帧率";
            if (paired) frameLabel.TopL(9*g, 2*g, 20*g, 6*g);
            Single(Label(frame, "30 省电 · 60 更流畅", FsSub, Ink)).TopL(paired ? 9*g : 21*g, paired ? 8*g : 0, paired ? 26*g : 40*g, paired ? 6*g : rowHeight);
            Choice(frame, new[] { "30", "60" }, Prefs.Fps60 ? 1 : 0, k => Prefs.Fps60 = k == 1);
            // 12-13 (QX-U r3): Keep both switches positive and reserve a separate footer for confirmed exit. 建议
            void Switch(RectTransform row, string name, bool on, System.Action change)
            {
                var toggle = ToggleKey(row, on ? "已开启" : "已关闭", on, change);
                toggle.name = "button " + name;
                toggle.TopR(2*g, (row.rect.height - h)/2, 33*g, h);
            }
            void Haptics() => Switch(Row("震动"), "震动", Prefs.Haptics, () => { Prefs.Haptics = !Prefs.Haptics; Fill("settings"); });
            if (paired) Haptics();
            Volume(Row("音乐"), Prefs.Music, v => { Prefs.Music = v; GameAudio.Refresh(); });
            Volume(Row("音效"), Prefs.Sfx, v => { Prefs.Sfx = v; GameAudio.Refresh(); });
            if (!paired) Haptics();
            if (!Guide.Done(s))
            {
                bool off = Guide.State(s).off;
                var guide = ListRow(b, "guide", h, false).TopL(4*g, foot, width - 43*g, h);
                KitImage(guide, "hud_quest", 6*g).TopL(2*g, h/2-3*g, 6*g, 6*g);
                Single(Label(guide, "显示新手目标", FsBody, Ink, true, TextAlignmentOptions.Left)).TopL(9*g, 0, 32*g, h);
                Switch(guide, "显示新手目标", !off, () => { Guide.SetOff(s, !off); session.Save(); RefreshHud(); Fill("settings"); });
            }
            var title = Button(b, "回到标题页", CreamDark, WoodDark, FsBody, () =>
                Ask("回到标题页", store.ReadOnly ? "只读模式不会保存这次进度。仍要返回吗？" : "保存当前进度并返回标题页吗？",
                    "返回标题", session.ReturnToTitle, () => Open("settings")));
            title.TopR(4*g, foot, 40*g, h).Slim();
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
        // 12-13 (QX-U r2): 弹窗回到最终尺寸后同步重算滑轨。
        internal void Fit()
        {
            var track = GetComponent<Image>();
            if (!track || !transform.parent) return;
            // 12-13 (QX-U r2): 填满本行的可触高度，端点与加减键之间留出间隔。 建议
            float y = Mathf.Min(0, (track.rectTransform.rect.height - Mathf.Max(ControlSize, UiPress.TapSize(transform.parent))) * .5f);
            track.raycastPadding = new Vector4(-4 * GridStep, y, -4 * GridStep, y);
        }
        public void OnPointerDown(UnityEngine.EventSystems.PointerEventData e) => handle.localScale = Vector3.one * 1.12f;
        public void OnPointerUp(UnityEngine.EventSystems.PointerEventData e) => handle.localScale = Vector3.one;
    }
}
