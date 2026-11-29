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
            var saved = Label(b, $"进度会自动保存（上次 {when}）", FsSub, Hex("75604d"));
            saved.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -96), new Vector2(1000, 44));
            float y = -156;
            RectTransform Row(string label)
            {
                var row = SubPanel(b, "row " + label, Color.white, false).rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, y), new Vector2(1060, 108));
                var t = Label(row, label, FsBody, WoodDark, true, TextAlignmentOptions.Left); t.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(30, 0), new Vector2(300, 60));
                y -= 120;
                return row;
            }
            void Choice(RectTransform row, string[] options, int current, System.Action<int> pick)
            {
                for (int i = 0; i < options.Length; i++)
                {
                    int k = i; bool sel = i == current;
                    var spr = sel ? (Kit5("btn_primary") ?? BtnYellow) : (Kit5("slot_oat") ?? FlatRound);
                    var bt = Button(row, options[i], Color.white, sel ? WoodDark : Muted, FsSub, () => { pick(k); Fill("settings"); }, spr);
                    bt.GetComponentInChildren<TextMeshProUGUI>().color = sel ? WoodDark : Muted;
                    ((RectTransform)bt.transform).Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-20 - (options.Length - 1 - i) * 232, 0), new Vector2(220, TouchMin));
                }
            }
            void Volume(RectTransform row, float value, System.Action<float> set)
            {
                var track = Panel(row, "slider", Color.white, Kit5("slider_track") ?? BarTrack, true).rectTransform;
                track.Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-128, 0), new Vector2(360, 26));
                var fillArea = Rect("fill area", track).Fill(3);
                var fillImg = Panel(fillArea, "fill", Grass, BarFill, false); fillImg.rectTransform.Fill();
                var handleArea = Rect("handle area", track).Fill();
                var knobImg = Panel(handleArea, "knob", Color.white, Kit5("slider_knob_cloud") ?? Kit5("slider_knob") ?? FlatCircle, false);
                knobImg.rectTransform.sizeDelta = new Vector2(54, 46);
                var sl = track.gameObject.AddComponent<Slider>();
                sl.fillRect = fillImg.rectTransform; sl.handleRect = knobImg.rectTransform; sl.targetGraphic = knobImg;
                sl.minValue = 0f; sl.maxValue = 1f; sl.value = value;
                var pct = Single(Label(row, Mathf.RoundToInt(value * 100) + "%", FsSub, WoodDark, true, TextAlignmentOptions.Right));
                pct.rectTransform.Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-24, 0), new Vector2(90, 44));
                sl.onValueChanged.AddListener(v => { float q = Mathf.Round(v * 20f) / 20f; pct.text = Mathf.RoundToInt(q * 100) + "%"; set(q); });
                var minus = Button(row, "−", Cream, WoodDark, 40, () => { set(Mathf.Max(0, Mathf.Round(value * 10 - 1) / 10)); Fill("settings"); }, Kit5("btn_minus") ?? Circle);
                ((RectTransform)minus.transform).Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-504, 0), new Vector2(TouchMin, TouchMin));
                minus.GetComponentInChildren<TextMeshProUGUI>().enabled = !Kit5("btn_minus");
            }
            Choice(Row("字号"), new[] { "标准", "大" }, Prefs.LargeText ? 1 : 0, k => { Prefs.LargeText = k == 1; ApplyTextScale(transform); });
            Choice(Row("画质"), new[] { "流畅", "精美" }, Prefs.Quality, k => Prefs.Quality = k);
            Choice(Row("帧率"), new[] { "省电 30", "流畅 60" }, Prefs.Fps60 ? 1 : 0, k => Prefs.Fps60 = k == 1);
            Volume(Row("音乐"), Prefs.Music, v => { Prefs.Music = v; GameAudio.Refresh(); });
            Volume(Row("音效"), Prefs.Sfx, v => { Prefs.Sfx = v; GameAudio.Refresh(); });
            Choice(Row("对战玩法"), new[] { "回合菜单", "乘风弹射" }, Prefs.GaleBattle ? 1 : 0, k => Prefs.GaleBattle = k == 1);   // docs/23: the old battle stays as the control

            bool guideLeft = !Guide.Done(s);
            if (guideLeft)
            {
                bool off = Guide.State(s).off;
                var g = Button(b, off ? "打开新手目标" : "关闭新手目标", Cream, WoodDark, FsBody, () => { Guide.SetOff(s, !off); session.Save(); RefreshHud(); Fill("settings"); });
                ((RectTransform)g.transform).Place(new Vector2(0.5f, 0), new Vector2(1, 0), new Vector2(-14, 40), new Vector2(340, 96));
            }
            var title = Button(b, "回到标题页", Yellow, WoodDark, FsBody, () => { session.ReturnToTitle(); Close(); });
            ((RectTransform)title.transform).Place(new Vector2(0.5f, 0), new Vector2(guideLeft ? 0 : 0.5f, 0), new Vector2(guideLeft ? 14 : 0, 40), new Vector2(340, 96));
        }
    }
}
