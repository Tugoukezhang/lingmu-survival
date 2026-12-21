using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Lingmu.Game;
using Lingmu.Rules;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Lingmu.UI.UiKit;

namespace Lingmu.UI
{
    // Shared post-battle settlement card shown over the Gale arena until 「继续」.
    public class BattleOutcomeView : MonoBehaviour
    {
        GameSession session;
        BattleState b;
        Action outcomeAfter;
        // 12-12 (QT, precision round): Keep notches out of the Continue target.
        RectTransform result, safe;
        public Action Closed;
        // 12-12 (QT, precision round): Retain the full-bleed scrim when a notch or window size changes.
        internal void Refit() => FitSafe(safe);

        public static BattleOutcomeView Create(Transform parent)
        {
            var root = Rect("battle outcome", parent).Fill();
            // 12-12 (QT, precision round): Keep the real arena behind a full-screen, input-blocking scrim. Fit only the sheet.
            root.gameObject.AddComponent<Image>().color = Scrim;
            var v = root.gameObject.AddComponent<BattleOutcomeView>();
            v.safe = Rect("result safe area", root);
            root.gameObject.SetActive(false);
            return v;
        }

        static RectTransform ScrollContent(RectTransform p, string name, float top, float bottom)
        {
            var v = Rect(name, p).Pad(32, bottom, 32, top); v.gameObject.AddComponent<RectMask2D>();
            v.gameObject.AddComponent<Image>().color = Color.clear;
            var c = Rect("content", v);
            c.anchorMin = new Vector2(0, 1); c.anchorMax = Vector2.one; c.pivot = new Vector2(.5f, 1); c.offsetMin = c.offsetMax = Vector2.zero;
            var sr = v.gameObject.AddComponent<ScrollRect>(); sr.viewport = v; sr.content = c; sr.horizontal = false;
            sr.movementType = ScrollRect.MovementType.Clamped; sr.scrollSensitivity = 40;
            return c;
        }

        static void Remove(ref RectTransform r)
        {
            if (r) { r.gameObject.SetActive(false); Destroy(r.gameObject); }
            r = null;
        }

        public void ShowOutcome(GameSession g, BattleState battle, Action after)
        {
            session = g; b = battle;
            gameObject.SetActive(true); StopAllCoroutines();
            Remove(ref result); outcomeAfter = after;
            transform.SetAsLastSibling();
            ShowResult();
        }

        void OnDisable()
        {
            StopAllCoroutines();
            Remove(ref result);
        }

        IEnumerator GrowBar(Bar bar, float from, float to, string text, float delay)
        {
            for (float t = -delay; t < .8f; t += Time.unscaledDeltaTime)
            { SetBar(bar, Mathf.Lerp(from, to, t / .8f), text); yield return null; }
            SetBar(bar, to, text);
        }

        // 12-13 (QX-U r2): 只接管 FinishBattle 同步发出的本次回执，其余提示仍走普通队列。
        readonly List<string> receipts = new List<string>();
        bool collecting;
        internal bool CollectReceipt(string message)
        {
            if (!collecting) return false;
            receipts.AddRange(message.Split(new[] { "　·　" }, StringSplitOptions.RemoveEmptyEntries));
            return true;
        }

        // 12-13 (QX-U r2): 对比真实等级、经验和好感，满级溢出的经验不重复计入。 建议
        void ShowResult()
        {
            string over = b.over;
            var s = session.S;
            var before = s.party.Select(s.Pet).Where(p => p != null)
                .ToDictionary(p => p.uid, p => (p.level, p.exp, p.affection));
            int coins = s.clover;
            receipts.Clear();
            BattleSummary summary;
            collecting = true;
            try { summary = session.FinishBattle(); }
            finally { collecting = false; }
            GameAudio.Play(over == "win" || over == "caught" ? "win" : over == "lose" ? "lose" : "flee");
            if (summary.levelUps.Count > 0) GameAudio.Play("levelup", .8f);
            float g = GridStep, h = Mathf.Max(ControlSize, 12*g);
            Refit();
            // 12-13 (QX-U r3): Leave the same crown clearance as the original long result. 建议
            result = Framed(safe, "result").Middle(0, -2*g, 120*g, 96*g);
            UiMotion.PopIn(result);
            string title = over switch { "win" => "胜利！", "caught" => "抓到啦！", "flee" => "溜走了", _ => "伙伴们累倒了" };
            // 12-13 (QX-U r3): Restore the star ribbon and cloud accents above the scroll viewport. 建议
            var band = Ribbon(result, title, null, 552, true);
            foreach (bool right in new[] { false, true })
            {
                float side = right ? 1 : -1;
                KitImage(band, over is "win" or "caught" ? "badge_star_gold" : "orn_cloud", 74).Middle(side * 260, 22, 74, 74);
                KitImage(band, "deco_sprout_twin", 48).Middle(side * 301, -14, 48, 38);
            }
            // 12-12 (QT, precision round): Small painted clouds bracket the crown, clear of the measured list and labels. 建议
            KitImage(result, "orn_cloud", 92).TopL(72, 20, 92, 64);
            KitImage(result, "orn_cloud", 92).TopR(72, 20, 92, 64);
            // 12-13 (QX-U r3): Leave room for the whole one-pet receipt above Continue. 建议
            var content = ScrollContent(result, "summary", 10*g, h + 4*g);
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = .75f*g; layout.childControlHeight = false; layout.childControlWidth = true; layout.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            int index = 0;
            // 12-13 (QX-U r3): Coloured row washes share the original medal, turf and direct art child. 建议
            RectTransform Row(string name, float height, Color wash)
            {
                var row = ListRow(content, name, height, wash == Milk);
                if (wash != Milk) Panel(row, "wash", wash, FlatSmall, false).Pad(5, 8, 5, 5);
                return row;
            }
            void Stamp(RectTransform row, string icon, Color tint)
            {
                var med = Medal(row, "medallion", 92, tint).Dock(0, .5f, .5f, .5f, 75, 2, 92, 92);
                KitImage(med, icon, 82).rectTransform.Fill(6);
            }
            // 12-12 (QT, precision round): Keep art as a direct row child for the existing Gale bust pass. 建议
            void Portrait(RectTransform row, Sprite portrait)
            {
                var turf = Medal(row, "meadow", 118, LeafTint).Dock(0, .5f, .5f, .5f, 86, 2, 118, 118);
                KitGlyph(turf, "turf", FrameArt("pet_turf_pad")).LowL(6, 6, 106, 48);
                KitGlyph(row, "art", portrait).Dock(0, .5f, .5f, .5f, 86, 9, 108, 108);
            }
            if (summary.firstWin)
            {
                var lane = Rect("first win", content);
                lane.sizeDelta = new Vector2(0, 9*g);
                var first = Panel(lane, "seal", Picked, Capsule, false).Middle(0, 0, 62*g, 9*g);
                Paper(first, inset: 10, checks: true);
                KitImage(first, "badge_first_win_seal", 78).Middle(-232, 0, 78, 78);
                Single(Label(first, $"今日首胜：经验 ×{PetMath.FirstWinExpMult}！", FsBody, Ink, true)).Pad(120, 4, 24, 0);
            }
            foreach (var pair in before)
            {
                var pet = s.Pet(pair.Key); var old = pair.Value;
                if (pet == null) continue;
                int amount = pet.exp - old.exp, bond = pet.affection - old.affection;
                for (int i = old.level; i < pet.level; i++) amount += PetMath.ExpToNext(i);
                if (amount <= 0 && bond <= 0) continue;
                // 12-13 (QX-U r3): Preserve the reward name for the per-pet audit. 建议
                var row = Row("reward " + pair.Key, 15*g, Milk);
                Portrait(row, GameUI.Portrait(pet.species, pet.evolved, pet.form)
                    ?? Resources.Load<Sprite>("Icons/Pets/pet_" + pet.species + (pet.evolved ? "_evo" : ""))
                    ?? Resources.Load<Sprite>("Icons/Pets/pet_" + pet.species));
                var gains = new List<string>();
                if (amount > 0) gains.Add($"经验 +{amount}");
                if (bond > 0) gains.Add($"好感 +{bond}");
                if (pet.level > old.level)
                {
                    // 12-13 (QX-U r3): Give the new level its own chip clear of the actual experience and bond deltas. 建议
                    Chip(row, $"升级！Lv.{pet.level}", Picked, 23*g, 5*g).TopR(2*g, g, 23*g, 5*g);
                    Lingmu.World.GameplayFx.Celebrate((RectTransform)row.Find("art"));
                }
                Single(Label(row, PetMath.DisplayName(pet) + "　" + string.Join("　", gains), FsBody, Ink, true, TextAlignmentOptions.Left))
                    // 12-13 (QX-U r3): Reserve a column for the level chip. 建议
                    .TopL(16*g, g, 70*g, 6*g);
                var bar = MakeBar(row, "exp", Sky); bar.root.TopL(16*g, 9*g, 68*g, 2*g);
                bar.value.rectTransform.SetParent(row, false); bar.value.TopR(3*g, 7*g, 22*g, 6*g);
                bool max = pet.level >= PetMath.MaxLevel;
                int next = max ? 1 : Mathf.Max(1, PetMath.ExpToNext(pet.level));
                float from = max ? 1 : pet.level > old.level ? 0 : old.exp / (float)next;
                StartCoroutine(GrowBar(bar, from, max ? 1 : pet.exp / (float)next,
                    max ? "满级" : $"{pet.exp}/{next}", .18f + index++ * .14f));
            }
            // 12-13 (QX-U r2): 捕获、余额和首领奖励各列实际去向。 建议
            if (summary.caught != null)
            {
                // 12-13 (QX-U r3): The recruit, wallet and bonus each have a separate illustrated receipt. 建议
                var row = Row("recruit", 14*g, RoseTint);
                KitImage(row, "orn_cloud", 112).TopR(32, 26, 112, 76);
                KitImage(row, "badge_star_gold", 54).TopR(22, 8, 54, 54);
                var caught = s.Pet(summary.caught.uid) ?? s.pets.LastOrDefault(p => PetMath.DisplayName(p) == summary.caught.name);
                if (caught != null) Portrait(row, GameUI.Portrait(caught.species) ?? Resources.Load<Sprite>("Icons/Pets/pet_" + caught.species));
                string to = summary.caught.joined ? " 加入了队伍" : " 去家园等你了";
                Single(Label(row, $"{summary.caught.name}{to}（好感 {summary.caught.affection}）", FsBody, Ink, true, TextAlignmentOptions.Left))
                    .Pad(174, 4, 154, 0);
            }
            if (s.clover > coins)
            {
                var row = Row("wallet", 11*g, LeafTint);
                Stamp(row, "icon_currency_clover_pile", Picked);
                KitImage(row, "deco_rule_wave_dots", 144).TopR(42, 26, 144, 48);
                Single(Label(row, $"四叶草合计 +{s.clover - coins}　余额 {s.clover}", FsBody, Ink, true, TextAlignmentOptions.Left))
                    .Pad(174, 4, 196, 0);
            }
            void Reward(string key, string item, string text)
            {
                if (string.IsNullOrEmpty(text)) return;
                var row = Row(key, 12*g, SeaTint);
                var med = Medal(row, "medallion", 92, Picked).Dock(0, .5f, .5f, .5f, 75, 2, 92, 92);
                ItemGlyph(med, "reward", item).rectTransform.Fill(6);
                Label(row, text, FsBody, WoodDark, true, TextAlignmentOptions.Left).Pad(174, 4, 24, 0);
            }
            Reward("ending", Lighthouse.RewardItem, session.EndingReward);
            var (shard, count) = session.ShardReward;
            if (count > 0) Reward("shards", shard, $"{GameData.Item(shard).name} ×{count}（已存入家园仓库）");
            if (over == "lose")
            {
                var row = Row("rest", 13*g, Milk);
                Stamp(row, "heart", RoseTint);
                Label(row, "野生宠物跑开了。回家让伙伴们休息一下吧", FsSub, Ink).Pad(144, 4, 26, 0);
            }
            // 12-13 (QX-U r2): 主线独占一行，每日与全勤合并为明细，保留奖励落点。
            // 12-13 (QX-U r3): Measure one shared receipt, with a separate row for the main goal and merged dailies. 建议
            RectTransform progress = null;
            float y = g;
            void Entry(string text, string icon, bool heading = false)
            {
                if (!progress) progress = ListRow(content, "progress", 0, false);
                var caption = Label(progress, text, heading ? FsBody : FsSub, Ink, heading, TextAlignmentOptions.Left);
                float width = content.rect.width - 11*g;
                float height = Mathf.Max(5*g, GridCeil(caption.GetPreferredValues(text, width, 0).y * TextScale + g/2));
                KitImage(progress, icon, 4*g).TopL(2*g, y + g/2, 4*g, 4*g);
                caption.TopL(8*g, y, width, height);
                y += height;
                progress.sizeDelta = new Vector2(0, y + g);
            }
            if (session.EndingReward != null)
                Entry("灯塔亮了 · 大家在塔下等你合影", "hud_quest", true);
            else
            {
                var main = Goals.All(s).FirstOrDefault(x => x.line == "guide" || x.line == "main");
                if (main != null) Entry("主线 · " + main.text, "hud_quest", true);
            }
            bool DailyLine(string item) => item.StartsWith("每日完成") || item.StartsWith("全勤");
            foreach (var msg in receipts.Where(x => !DailyLine(x) && !x.StartsWith("接下来 ")).Distinct())
                Entry(msg, "sparkle");
            var daily = receipts.Where(DailyLine).Select(x => x.Replace("每日完成 · ", "")).Distinct().ToList();
            if (daily.Count > 0) Entry("每日明细 · " + string.Join("　/　", daily), "hud_daily");
            if (content.childCount == 0) ActionLine(content, title, null, null, null, icon: Kit("orn_cloud"));
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            result.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,
                Mathf.Min(96*g, LayoutUtility.GetPreferredHeight(content) + h + 15*g));
            Button(result, "继续", Yellow, WoodDark, FsHeading, () =>
            {
                gameObject.SetActive(false); var after = outcomeAfter; outcomeAfter = null;
                after?.Invoke(); session.CloseBattleResult(); Closed?.Invoke();
            }).Dock(.5f, 0, .5f, 0, 0, 2*g, 46*g, h);
        }
    }
}
