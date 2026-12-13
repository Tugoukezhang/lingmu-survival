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

        void ShowResult()
        {
            string over = b.over;
            var summary = session.FinishBattle();
            var s = session.S;
            GameAudio.Play(over == "win" || over == "caught" ? "win" : over == "lose" ? "lose" : "flee");
            if (summary.levelUps.Count > 0) GameAudio.Play("levelup", .8f);
            // 12-12 (QT, precision round): Measure only rows the settlement actually awarded. Long parties scroll above a fixed footer. 建议
            // 12-13 (QW, owner feedback): 奖励行按实际条数累加高度，长列表保留固定操作。 建议
            const float firstH = 11 * GridStep, expH = 17 * GridStep, coinsH = 13 * GridStep, catchH = 16 * GridStep,
                noteH = 13 * GridStep, sheetW = 114 * GridStep;
            float bodyH = summary.exp.Count * expH + (summary.firstWin ? firstH : 0) + (summary.clover > 0 ? coinsH : 0)
                + (summary.caught != null ? catchH : 0) + (over == "lose" ? noteH : 0);
            if (session.EndingReward != null) bodyH += noteH;
            Refit();
            // 12-13 (QW, owner feedback): 奖励行按实际条数累加高度，长列表保留固定操作。 建议
            result = Framed(safe, "result").Middle(0, -2 * GridStep, sheetW, Mathf.Clamp(bodyH + 26 * GridStep, 42 * GridStep, 96 * GridStep));
            UiMotion.PopIn(result);
            string title = over switch { "win" => "胜利！", "caught" => "抓到啦！", "flee" => "溜走了", _ => "伙伴们累倒了" };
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
            // 12-13 (QW, owner feedback): 奖励行按实际条数累加高度，长列表保留固定操作。 建议
            var content = ScrollContent(result, "summary", 10 * GridStep, 16 * GridStep);
            content.sizeDelta = new Vector2(0, bodyH);
            float y = 0;
            // 12-13 (QW, owner feedback): 奖励行按实际条数累加高度，长列表保留固定操作。 建议
            RectTransform Row(float h, Color tint, float width = 104 * GridStep)
            {
                // 12-12 (QT, precision round): An oatmeal edge separates every award from the cream sheet.
                // 12-13 (QW, owner feedback): 奖励行按实际条数累加高度，长列表保留固定操作。 建议
                var row = Panel(content, "row", Color.white, SubCard, false)
                    .Dock(.5f, 1, .5f, 1, 0, -y - GridStep, width, h - 2 * GridStep);
                if (tint != Milk) Panel(row, "wash", tint, FlatSmall, false).Pad(5, 8, 5, 5);
                y += h;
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
            if (bodyH == 0) KitImage(result, "orn_cloud", 136).Middle(0, 20, 136, 110);
            if (summary.firstWin)
            {
                var first = Row(firstH, Picked, 584);
                // 12-12 (QT, precision round): Distinguish the daily seal from regular experience rows. 建议
                Paper(first, inset: 10, checks: true);
                // 12-13 (QW, owner feedback): 首胜印章上下都留出纸边。 建议
                KitImage(first, "badge_first_win_seal", 78).Middle(-232, 0, 78, 78);
                // 12-13 (QW, owner feedback): 奖励行按实际条数累加高度，长列表保留固定操作。 建议
                // 12-13 (QW, owner feedback): 首胜文案避开纪念章。 建议
                Label(first, "今日首胜：经验 ×2！", FsBody, Ink, true).Pad(120, 4, 24, 0);
            }
            int index = 0;
            foreach (var (uid, name, amount) in summary.exp)
            {
                // 12-12 (QT, precision round): Put the XP line on its own card. 建议
                var row = Row(expH, Milk); var pet = s.Pet(uid);
                if (pet != null)
                {
                    // 12-13 (QW, owner feedback): 优先使用全身立绘，仅在缺图时加载备用图标。 建议
                    Portrait(row, GameUI.Portrait(pet.species, pet.evolved, pet.form)
                        ?? Resources.Load<Sprite>("Icons/Pets/pet_" + pet.species + (pet.evolved ? "_evo" : ""))
                        ?? Resources.Load<Sprite>("Icons/Pets/pet_" + pet.species));
                }
                // 12-12 (QT, precision round): Round the XP caption up to the director's minimum. 建议
                // 12-13 (QW, owner feedback): 奖励行按实际条数累加高度，长列表保留固定操作。 建议
                Single(Label(row, $"{name}  {SmallRun($"经验 +{amount}")}", FsBody, Ink, true, TextAlignmentOptions.Left))
                    // 12-13 (QW, owner feedback): 经验文字右侧留出升级角标。 建议
                    .TopL(18 * GridStep, 1.5f * GridStep, 58 * GridStep, 5 * GridStep);
                var up = summary.levelUps.FirstOrDefault(u => u.uid == uid);
                if (up.uid != null) Chip(row, $"升级！Lv.{up.level}", Picked, 196, 44).TopR(26, 14, 196, 44);
                // 12-12 (QT, F5 wiring): each levelled pet gets its own burst on its portrait
                if (up.uid != null && row.Find("art") is RectTransform portraitArt) Lingmu.World.GameplayFx.Celebrate(portraitArt);
                // 12-13 (QW, owner feedback): 奖励行按实际条数累加高度，长列表保留固定操作。 建议
                var bar = MakeBar(row, "exp", Sky); bar.root.TopL(18 * GridStep, 9 * GridStep, 62 * GridStep, 2 * GridStep);
                bar.value.rectTransform.SetParent(row, false); bar.value.TopR(3 * GridStep, 7.5f * GridStep, 18 * GridStep, 5 * GridStep);
                if (pet != null)
                {
                    int next = Mathf.Max(1, PetMath.ExpToNext(pet.level)); bool max = pet.level >= PetMath.MaxLevel;
                    float to = max ? 1 : pet.exp / (float)next;
                    float from = max || up.uid != null ? 0 : Mathf.Max(0, pet.exp - amount) / (float)next;
                    StartCoroutine(GrowBar(bar, from, to, max ? "满级" : $"{pet.exp}/{next}", .18f + index * .14f));
                }
                index++;
            }
            // 12-12 (QT, precision round): The new friend precedes currency. Never infer rewards from the outcome heading. 建议
            if (summary.caught != null)
            {
                // 12-12 (QT, precision round): Make the capture the hero row while leaving the direct art child for GaleView's replacement pass. 建议
                var row = Row(catchH, RoseTint);
                KitImage(row, "orn_cloud", 112).TopR(32, 26, 112, 76);
                KitImage(row, "badge_star_gold", 54).TopR(22, 8, 54, 54);
                var caught = s.Pet(summary.caught.uid) ?? s.pets.LastOrDefault(p => PetMath.DisplayName(p) == summary.caught.name);
                // 12-13 (QW, owner feedback): 捕获结果和图鉴共用全身图。 建议
                if (caught != null) Portrait(row, GameUI.Portrait(caught.species) ?? Resources.Load<Sprite>("Icons/Pets/pet_" + caught.species));
                Label(row, summary.caught.joined ? $"{summary.caught.name} 加入了队伍（好感 {summary.caught.affection}）" :
                    // 12-12 (QT, precision round): Leave a safe gutter for the new companion's sticker. 建议
                    $"{summary.caught.name} 去家园等你了", FsBody, Ink, true, TextAlignmentOptions.Left).Pad(174, 4, 154, 0);
            }
            if (summary.clover > 0)
            {
                var row = Row(coinsH, LeafTint);
                // 12-12 (QT, precision round): Balance the pile against a low-contrast sprout on the unoccupied side. 建议
                Stamp(row, "icon_currency_clover_pile", Picked);
                KitImage(row, "deco_rule_wave_dots", 144).TopR(42, 26, 144, 48);
                // 12-13 (QW, owner feedback): 奖励行按实际条数累加高度，长列表保留固定操作。 建议
                // 12-13 (QW, owner feedback): 奖励文案与装饰线分开。 建议
                Label(row, $"四叶草 +{summary.clover}", FsBody, Ink, true, TextAlignmentOptions.Left).Pad(174, 4, 196, 0);
            }
            if (session.EndingReward != null)
            {
                var row = Row(noteH, SeaTint);
                Stamp(row, "icon_trophy", Picked);
                Label(row, session.EndingReward, FsBody, WoodDark, true, TextAlignmentOptions.Left).Pad(174, 4, 24, 0);
            }
            if (over == "lose")
            {
                var row = Row(noteH, Milk);
                Stamp(row, "heart", RoseTint);
                Label(row, "野生宠物跑开了。回家让伙伴们休息一下吧", FsSub, Ink).Pad(144, 4, 26, 0);
            }
            // 12-13 (QW, owner feedback): 奖励行按实际条数累加高度，长列表保留固定操作。 建议
            Button(result, "继续", Yellow, WoodDark, FsHeading, () =>
            {
                gameObject.SetActive(false); var after = outcomeAfter; outcomeAfter = null;
                after?.Invoke(); session.CloseBattleResult(); Closed?.Invoke();
            }).Dock(.5f, 0, .5f, 0, 0, 2 * GridStep, 46 * GridStep, 12 * GridStep);
        }
    }
}
