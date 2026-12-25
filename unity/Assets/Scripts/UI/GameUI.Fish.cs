// 2026-12-25 (Claude): the slip that names a catch, and the fish album: one shelf of twelve, white paper for those who have been met, quiet paper with a
// shape for those who have not, and a sheet that says where and when. Rules in Rules/FishBook.cs. 建议
using System.Collections.Generic;
using System.Linq;
using Lingmu.Rules;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Lingmu.UI.UiKit;

namespace Lingmu.UI
{
    public partial class GameUI
    {
        static readonly Dictionary<string, Sprite> fishArt = new Dictionary<string, Sprite>();
        internal static Sprite FishArt(string id)
        {
            if (fishArt.TryGetValue(id, out var s) && s) return s;
            s = id.StartsWith("fish_") ? Resources.Load<Sprite>("UI/Fish/" + id) : Icon(id);
            return fishArt[id] = s ? s : Icon("item_fish");
        }

        Sprite toastLook;
        void OnFishLanded(FishBook.Landed fish)
        {
            if (!this || fish == null) return;
            if (fish.first || fish.record) { ShowCatch(fish); return; }
            toastLook = FishArt(fish.kind.id); ShowToast($"{fish.kind.name}　{FishBook.Length(fish.length)}"); toastLook = null;
        }

        // A kind met for the first time or a new record: bigger than a notice, and it stays a little longer.
        const float CatchLife = 3.3f;
        void ShowCatch(FishBook.Landed fish)
        {
            float g = GridStep, w = 60*g, h = fish.mark != null ? 19*g : 13*g;
            while (toasts.Count > 0) RemoveToast(0);
            toastRoot.SetAsLastSibling(); toastText = null; toastPage = openPanel; toastArea = session.Area?.Id; toastFrame = -1;
            var r = Panel(toastRoot, "toast", Color.white, GoalWash, false).rectTransform; r.Dock(.5f, 1, .5f, 1, 0, 0, w, h);
            var well = Medal(r, "well", 10.6f*g, fish.first ? Hex("FBE3A6") : Hex("CFE3EE")).TopL(1.4f*g, 1.2f*g, 10.6f*g, 10.6f*g);
            Art(well, FishArt(fish.kind.id), Vector2.one * .5f, Vector2.one * .5f, Vector2.zero, Vector2.one * (9.6f*g));
            var name = Single(Label(r, fish.kind.name, FsHeading, WoodDark, true, TextAlignmentOptions.Left)); name.TopL(13.6f*g, 1.3f*g, 20*g, 5*g);
            float after = 13.6f*g + Mathf.Min(20*g, name.GetPreferredValues(fish.kind.name).x) + 1.2f*g;
            Chip(r, fish.first ? "新朋友" : "新纪录", fish.first ? Picked : SeaTint, 11*g, 4.2f*g).TopL(after, 1.7f*g, 11*g, 4.2f*g);
            Single(Label(r, $"{FishBook.Length(fish.length)}　·　鱼谱 {FishBook.Count(session.S)}/{FishBook.All.Length}", FsSub, Muted, false, TextAlignmentOptions.Left)).TopL(13.6f*g, 6.8f*g, 32*g, 4.6f*g);
            int alone = fish.clover - (fish.mark?.clover ?? 0);
            if (alone > 0)
            {
                KitImage(r, "clover", 4.4f*g).TopR(9.4f*g, 4.2f*g, 4.4f*g, 4.4f*g);
                Single(Label(r, "+" + alone, FsBody, Hex("4D7A3C"), true, TextAlignmentOptions.Left)).TopR(1.6f*g, 3.9f*g, 7.4f*g, 5*g);
            }
            if (fish.mark != null)
            {
                var strip = Panel(r, "mark", Hex("FDEDC2"), FlatSmall, false).TopL(1.4f*g, 12.8f*g, w - 2.8f*g, 5*g);
                Single(Label(strip, $"认识 {fish.mark.kinds} 种鱼了：{Gifts(fish.mark)}{(fish.stored ? "，放进仓库了" : "")}", FsSub, WoodDark, true)).Pad(g, 0, g, 0);
            }
            var cg = r.gameObject.AddComponent<CanvasGroup>(); cg.alpha = 0; cg.interactable = cg.blocksRaycasts = false;
            toastBorn = Time.time; toasts.Add((r, cg, Time.time + CatchLife)); FitModal();
        }
        static string Gifts(FishBook.Mark m) => $"四叶草 +{m.clover}、" + string.Join("、", m.items.Select(i => $"{GameData.Item(i.id)?.name} ×{i.n}"));

        string selectedFish;
        void FillFish()
        {
            var s = session.S; float g = GridStep;
            var b = NewBox("鱼谱", new Vector2(174*g, 98*g));
            string here = session.Area?.Id; int have = FishBook.Count(s), total = FishBook.All.Length;
            bool Met(FishBook.Kind k) => FishBook.Note(s, k.id) != null;
            bool Now(FishBook.Kind k) => here is "home" or "expedition" && FishBook.Bites(s, k, here);
            if (FishBook.Of(selectedFish) == null) selectedFish = (FishBook.All.Where(Met).OrderBy(k => FishBook.Note(s, k.id).day).LastOrDefault() ?? FishBook.All[0]).id;
            var d = FishBook.Of(selectedFish); var note = FishBook.Note(s, d.id);

            Button(b, "宠物图鉴", Cream, WoodDark, FsBody, () => Open("dex")).TopR(Target + 3*g, 0, 23*g, Target).Slim(8.5f*g);
            Single(Label(b, "认识了", FsBody, WoodDark, true, TextAlignmentOptions.Left)).TopL(5*g, 12*g, 12*g, 5*g);
            var bar = MakeBar(b, "caught", Sky); bar.root.TopL(18*g, 13.2f*g, 30*g, 2.6f*g); SetBar(bar, have / (float)total, "");
            Single(Label(b, $"{have}/{total}", FsBody, WoodDark, true, TextAlignmentOptions.Left)).TopL(50*g, 12*g, 9*g, 5*g);
            var next = FishBook.Next(s);
            Single(Label(b, next == null ? "全都认识了" : $"满 {next.kinds} 种送 {Gifts(next)}", FsSub, Muted, false, TextAlignmentOptions.Right)).TopL(58*g, 12*g, 45*g, 5*g);

            var grid = Rect("grid", b).TopL(4*g, 19*g, 100*g, 74*g);
            var gl = grid.gameObject.AddComponent<GridLayoutGroup>(); gl.cellSize = new Vector2(23.5f*g, 23.3f*g); gl.spacing = Vector2.one * (2*g); gl.constraint = GridLayoutGroup.Constraint.FixedColumnCount; gl.constraintCount = 4;
            foreach (var k in FishBook.All)
            {
                string id = k.id; bool met = Met(k), sel = id == selectedFish;
                var card = Panel(grid, "card " + id, Color.white, sel ? SlotActive : met ? MilkCard : SlotFilled);
                KitClick(card, () => { selectedFish = id; Fill("fish"); });
                var art = Art(card.rectTransform, FishArt(id), new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, met ? -1.1f*g : -1.3f*g), Vector2.one * (met ? 13.6f*g : 11.2f*g));
                if (!met) art.color = Hex("8A7460", .34f);
                Single(Label(card.rectTransform, met ? k.name : "？？？", FsSub, met ? WoodDark : Muted, true)).Dock(.5f, 0, .5f, 0, 0, met ? 2.6f*g : 5.4f*g, 22*g, 4.6f*g);
                if (!met) Chip(card.rectTransform, Now(k) ? "现在能钓" : k.sky == "rain" ? FishBook.Sky(k) : FishBook.When(k), Now(k) ? LeafTint : Hex("E9DCC3"), 14*g, 4*g).Dock(.5f, 0, .5f, 0, 0, 1.1f*g, 14*g, 4*g);
                if (sel) SelectionMark(card.rectTransform);
            }

            var info = SubPanel(b, "info").TopR(4*g, 12*g, 64*g, 81*g);
            float drop = note == null ? 10*g : 0;       // a stranger has no list below: the page keeps its middle
            var medal = Medal(info, "well", 26*g, note != null ? (d.rare ? Hex("FBE3A6") : Hex("CFE3EE")) : Cream).Dock(.5f, 1, .5f, 1, 0, -2*g - drop, 26*g, 26*g);
            var big = Art(medal, FishArt(d.id), Vector2.one * .5f, Vector2.one * .5f, Vector2.zero, Vector2.one * (24.5f*g)); if (note == null) big.color = Hex("8A7460", .34f);
            Single(Label(info, note != null ? d.name : "？？？", FsTitle, WoodDark, true)).Dock(.5f, 1, .5f, 1, 0, -29.4f*g - drop, 58*g, 6*g);
            // where, when and under which sky: the same three words for a stranger, so there is something to go by
            var tags = new List<(string text, Color tint)> { (FishBook.Where(d), SeaTint), (FishBook.When(d), Hex("FBE3A6")) }; if (FishBook.Sky(d) is string sky) tags.Add((sky, Hex("DDE6EE")));
            float Wide(string t) => (t.Length * 2.6f + 3)*g; float x = -(tags.Sum(t => Wide(t.text)) + (tags.Count - 1)*g) * .5f;
            foreach (var (text, tint) in tags) { Chip(info, text, tint, Wide(text), 4.6f*g).Dock(.5f, 1, 0, 1, x, -37*g - drop, Wide(text), 4.6f*g); x += Wide(text) + g; }
            Label(info, note != null ? d.about : Now(d) ? "它现在就在附近的水里。\n甩一竿试试吧。" : "还没见过它。\n到时候去水边等等看。", FsSub, Ink).Dock(.5f, 1, .5f, 1, 0, -44.6f*g - drop, 56*g, 14*g);
            if (note == null) return;
            float y = 61*g; int n = 0;
            void Fact(string label, string value)
            {
                var cell = Panel(info, "fact", Hex("FFFCF4", .8f), FlatSmall, false).TopL(3*g, y + n++ * 6.2f*g, 58*g, 5.4f*g);
                Single(Label(cell, label, FsMin, Muted, false, TextAlignmentOptions.Left)).TopL(2*g, 0, 20*g, 5.4f*g);
                Single(Label(cell, value, FsSub, WoodDark, true, TextAlignmentOptions.Right)).TopR(2*g, 0, 32*g, 5.4f*g);
            }
            Fact("最长的一条", FishBook.Length(note.best)); Fact("一共钓到", $"{note.n} 条"); Fact("第一次见面", $"第 {note.day} 天");
        }
    }
}
