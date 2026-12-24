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
        RectTransform result, safe; Image scrim; PageHaze haze;
        public Action Closed;
        // 12-12 (QT, precision round): Retain the full-bleed scrim when a notch or window size changes.
        internal void Refit() => FitSafe(safe);

        public static BattleOutcomeView Create(Transform parent)
        {
            var root = Rect("battle outcome", parent).Fill();
            // 12-12 (QT, precision round): Keep the real arena behind a full-screen, input-blocking scrim. Fit only the sheet.
            var v = root.gameObject.AddComponent<BattleOutcomeView>();
            v.scrim = root.gameObject.AddComponent<Image>(); v.scrim.color = Scrim; v.haze = PageHaze.On(root);      // 12-24 (Claude): the same soft picture as behind every page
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
            sr.movementType = ScrollRect.MovementType.Clamped; sr.scrollSensitivity = 40; ScrollFade.Add(sr, 4 * GridStep);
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
        // 12-24 (Claude, owner: "结算那个小云彩……边缘被裁切"): the clouds, stars, sprouts and printed washes round this sheet are gone. One heading, then
        // who grew, what came home and what is next, in the rows of every other page. 建议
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
            scrim.color = haze.Show() ? Color.clear : Scrim;
            result = Framed(safe, "result").Middle(0, -2*g, 108*g, 96*g);
            UiMotion.PopIn(result);
            string title = over switch { "win" when b.practice => "它安心啦！", "win" => "胜利！", "caught" => "抓到啦！", "flee" => "溜走了", _ => "伙伴们累倒了" };
            Ribbon(result, title, over switch { "win" => "badge_star_gold", "caught" => "heart", "flee" => "hud_pets", _ => "act_sleep" },
                Mathf.Max(48*g, GridCeil(27*g + title.Length * (FsTitle * TextScale + 1))), true);
            var content = ScrollContent(result, "summary", 11*g, h + 4*g);
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = .9f*g; layout.childControlHeight = false; layout.childControlWidth = true; layout.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            int index = 0;
            const TextAlignmentOptions L = TextAlignmentOptions.Left, R = TextAlignmentOptions.Right;
            // a companion in its round window, as in the team list
            void Face(RectTransform row, PetInstance pet)
            {
                Medal(row, "window", 10.6f*g, Color.Lerp(ElementColor(GameData.Species(pet.species).element), Milk, .60f)).Dock(0, .5f, 0, .5f, 1.4f*g, 0, 10.6f*g, 10.6f*g);
                // 12-12 (QT, precision round): Keep art as a direct row child; the level-up burst starts there. 建议
                KitGlyph(row, "art", GameUI.Bust(pet.species, pet.evolved, pet.form) ?? Resources.Load<Sprite>("Icons/Pets/pet_" + pet.species)).Dock(0, .5f, 0, .5f, 1.6f*g, 0, 10.2f*g, 10.2f*g);
            }
            RectTransform Line(string name, string icon, string text, string value = null)
            {
                var row = ListRow(content, name, 8.6f*g, false);
                if (icon != null) KitImage(row, icon, 5.4f*g).Dock(0, .5f, 0, .5f, 2.4f*g, 0, 5.4f*g, 5.4f*g);
                Single(Label(row, text, FsBody, Ink, true, L)).Pad(9.8f*g, 0, value == null ? 2.4f*g : 32*g, 0);
                if (value != null) Single(Label(row, value, FsSub, UiKit.Muted, true, R)).Dock(1, .5f, 1, .5f, -2.4f*g, 0, 28*g, 6*g);
                return row;
            }
            if (summary.firstWin)
            {
                var lane = Rect("first win", content);
                lane.sizeDelta = new Vector2(0, 7*g);
                string told = $"今日首胜 · 经验 ×{PetMath.FirstWinExpMult}";
                var first = Panel(lane, "seal", Picked, Capsule, false).Middle(0, 0, 46*g, 6.6f*g);
                var words = Single(Label(first, told, FsSub, WoodDark, true)); float w = GridCeil(words.GetPreferredValues(told).x * TextScale + g);
                words.Dock(.5f, .5f, .5f, .5f, 3*g, 0, w, 5.4f*g); KitImage(first, "badge_star_gold", 4.6f*g).Dock(.5f, .5f, 1, .5f, 2.4f*g - w * .5f, 0, 4.6f*g, 4.6f*g);
            }
            foreach (var pair in before)
            {
                var pet = s.Pet(pair.Key); var old = pair.Value;
                if (pet == null) continue;
                int amount = pet.exp - old.exp, bond = pet.affection - old.affection;
                for (int i = old.level; i < pet.level; i++) amount += PetMath.ExpToNext(i);
                if (amount <= 0 && bond <= 0) continue;
                // 12-13 (QX-U r3): Preserve the reward name for the per-pet audit. 建议
                var row = ListRow(content, "reward " + pair.Key, 13*g, true);
                Face(row, pet);
                var gains = new List<string>();
                if (amount > 0) gains.Add($"经验 +{amount}");
                if (bond > 0) gains.Add($"好感 +{bond}");
                bool up = pet.level > old.level;
                Single(Label(row, PetMath.DisplayName(pet), FsBody, WoodDark, true, L)).TopL(14*g, 1.7f*g, 24*g, 5*g);
                if (up)
                {
                    Chip(row, $"升级！Lv.{pet.level}", Picked, 20*g, 5*g).TopL(39*g, 1.7f*g, 20*g, 5*g);
                    Lingmu.World.GameplayFx.Celebrate((RectTransform)row.Find("art"));
                }
                else Single(Label(row, $"Lv.{pet.level}", FsSub, UiKit.Muted, true, L)).TopL(39*g, 1.7f*g, 12*g, 5*g);
                Single(Label(row, string.Join("　", gains), FsSub, GrassDark, true, R)).TopR(2.4f*g, 1.7f*g, 36*g, 5*g);
                var bar = MakeBar(row, "exp", Sky); bar.root.TopL(14*g, 8.4f*g, 66*g, 2*g);
                bar.value.rectTransform.SetParent(row, false); bar.value.alignment = R; bar.value.TopR(2.4f*g, 7.1f*g, 17*g, 4.6f*g);
                bool max = pet.level >= PetMath.MaxLevel;
                int next = max ? 1 : Mathf.Max(1, PetMath.ExpToNext(pet.level));
                float from = max ? 1 : up ? 0 : old.exp / (float)next;
                StartCoroutine(GrowBar(bar, from, max ? 1 : pet.exp / (float)next,
                    max ? "满级" : $"{pet.exp}/{next}", .18f + index++ * .14f));
            }
            // 12-13 (QX-U r2): 捕获、余额和首领奖励各列实际去向。 建议
            if (summary.caught != null)
            {
                var row = ListRow(content, "recruit", 13*g, true);
                var caught = s.Pet(summary.caught.uid) ?? s.pets.LastOrDefault(p => PetMath.DisplayName(p) == summary.caught.name);
                if (caught != null) Face(row, caught);
                string to = summary.caught.joined ? " 加入了队伍" : " 去家园等你了";
                Single(Label(row, summary.caught.name + to, FsBody, WoodDark, true, L)).TopL(14*g, 1.7f*g, 84*g, 5*g);
                KitImage(row, "heart", 4*g).TopL(14*g, 7.1f*g, 4*g, 4*g);
                Single(Label(row, $"好感 {summary.caught.affection}", FsSub, UiKit.Muted, true, L)).TopL(19*g, 6.8f*g, 30*g, 4.8f*g);
            }
            if (s.clover > coins) Line("wallet", "clover", $"四叶草 +{s.clover - coins}", $"现在有 {s.clover}");
            void Reward(string key, string item, string text)
            {
                if (string.IsNullOrEmpty(text)) return;
                ItemGlyph(Line(key, null, text), "reward", item).Dock(0, .5f, 0, .5f, 2.1f*g, 0, 6*g, 6*g);
            }
            Reward("ending", Lighthouse.RewardItem, session.EndingReward);
            var (shard, count) = session.ShardReward;
            if (count > 0) Reward("shards", shard, $"{GameData.Item(shard).name} ×{count}（已存入家园仓库）");
            if (over == "lose") Line("rest", "heart", "野生宠物跑开了，带伙伴们回家歇一歇吧");
            // 12-13 (QX-U r2): 主线独占一行，每日与全勤合并为明细，保留奖励落点。
            // 12-13 (QX-U r3): Measure one shared receipt, with a separate row for the main goal and merged dailies. 建议
            RectTransform progress = null;
            float y = 1.4f*g;
            void Entry(string text, string icon, bool heading = false)
            {
                if (!progress) progress = ListRow(content, "progress", 0, false);
                var caption = Label(progress, text, heading ? FsBody : FsSub, Ink, heading, L);
                float width = content.rect.width - 12.2f*g;
                float height = Mathf.Max(5.4f*g, GridCeil(caption.GetPreferredValues(text, width, 0).y * TextScale + g/2));
                KitImage(progress, icon, 4*g).TopL(3.1f*g, y + (height - 4*g) * .5f, 4*g, 4*g);
                caption.TopL(9.8f*g, y, width, height);
                y += height;
                progress.sizeDelta = new Vector2(0, y + 1.4f*g);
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
            if (content.childCount == 0) Line("quiet", "heart", title);
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            result.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,
                Mathf.Min(96*g, LayoutUtility.GetPreferredHeight(content) + h + 16*g));
            Button(result, "继续", Yellow, WoodDark, FsHeading, () =>
            {
                gameObject.SetActive(false); var after = outcomeAfter; outcomeAfter = null;
                after?.Invoke(); session.CloseBattleResult(); Closed?.Invoke();
            }).Dock(.5f, 0, .5f, 0, 0, 2*g, 46*g, h).Slim(KeySeen + g);
        }
    }
}
