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
        RectTransform result;
        public Action Closed;

        public static BattleOutcomeView Create(Transform parent)
        {
            var root = Rect("battle outcome", parent).Fill();
            var v = root.gameObject.AddComponent<BattleOutcomeView>();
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
            float bodyH = summary.exp.Count * 94 + (summary.firstWin ? 66 : 0) + (summary.clover > 0 ? 68 : 0)
                + (summary.caught != null ? 94 : 0) + (over == "lose" ? 70 : 0);
            result = Framed(transform, "result").Middle(0, 0, 900, Mathf.Clamp(bodyH + 248, 414, 920));
            UiMotion.PopIn(result);
            KitHeading(result, over switch { "win" => "胜利！", "caught" => "抓到啦！", "flee" => "溜走了", _ => "伙伴们累倒了" }, 900);
            var content = ScrollContent(result, "summary", 102, 128);
            content.sizeDelta = new Vector2(0, bodyH);
            float y = 0;
            RectTransform Row(float h)
            {
                var row = Rect("row", content).TopL(8, y, 808, h - 6); y += h; return row;
            }
            if (summary.firstWin)
                Chip(Row(66), "今日首胜：经验 ×2！", Picked, 426, 44).TopL(10, 5, 426, 44);
            int index = 0;
            foreach (var (uid, name, amount) in summary.exp)
            {
                var row = Row(94); var pet = s.Pet(uid);
                if (pet != null)
                {
                    var art = Resources.Load<Sprite>("Icons/Pets/pet_" + pet.species + (pet.evolved ? "_evo" : ""))
                        ?? Resources.Load<Sprite>("Icons/Pets/pet_" + pet.species);
                    KitGlyph(row, "art", art).TopL(8, 4, 76, 76);
                }
                Label(row, $"{name}  <size=26>经验 +{amount}</size>", FsSub, Ink, true, TextAlignmentOptions.Left).TopL(98, 0, 450, 44);
                var up = summary.levelUps.FirstOrDefault(u => u.uid == uid);
                if (up.uid != null) Chip(row, $"升级！Lv.{up.level}", Yellow, 168, 39).TopR(8, 2, 168, 39);
                var bar = MakeBar(row, "exp", Sky); bar.root.TopL(98, 54, 500, 14);
                bar.value.rectTransform.SetParent(row, false); bar.value.TopR(6, 42, 186, 40);
                if (pet != null)
                {
                    int next = Mathf.Max(1, PetMath.ExpToNext(pet.level)); bool max = pet.level >= PetMath.MaxLevel;
                    float to = max ? 1 : pet.exp / (float)next;
                    float from = max || up.uid != null ? 0 : Mathf.Max(0, pet.exp - amount) / (float)next;
                    StartCoroutine(GrowBar(bar, from, to, max ? "满级" : $"{pet.exp}/{next}", .18f + index * .14f));
                }
                index++;
            }
            if (summary.clover > 0)
            {
                var row = Row(68); Clover(row, 42).TopL(20, 8, 42, 42);
                Label(row, $"四叶草 +{summary.clover}", FsBody, Ink, true, TextAlignmentOptions.Left).Pad(98, 0, 12, 0);
            }
            if (summary.caught != null)
            {
                var row = Row(94); var caught = s.Pet(summary.caught.uid) ?? s.pets.LastOrDefault(p => PetMath.DisplayName(p) == summary.caught.name);
                if (caught != null) KitGlyph(row, "art", Resources.Load<Sprite>("Icons/Pets/pet_" + caught.species)).TopL(5, 0, 80, 80);
                Label(row, summary.caught.joined ? $"{summary.caught.name} 加入了队伍（好感 {summary.caught.affection}）" :
                    $"{summary.caught.name} 去家园等你了", FsSub, Ink, true, TextAlignmentOptions.Left).Pad(98, 0, 8, 0);
            }
            if (over == "lose") Label(Row(70), "野生宠物跑开了。回家让伙伴们休息一下吧", FsSub, Ink).rectTransform.Fill();
            Button(result, "继续", Yellow, WoodDark, FsBody, () =>
            {
                gameObject.SetActive(false); var after = outcomeAfter; outcomeAfter = null;
                after?.Invoke(); session.CloseBattleResult(); Closed?.Invoke();
            })
                .Dock(.5f, 0, .5f, 0, 0, 30, 288, 82);
        }
    }

    // TODO(WP-1B): remove once GaleView switches its parameter type from BattleView to BattleOutcomeView.
    public class BattleView : BattleOutcomeView
    {
        public new static BattleView Create(Transform parent)
        {
            var root = Rect("battle outcome", parent).Fill();
            var v = root.gameObject.AddComponent<BattleView>();
            root.gameObject.SetActive(false);
            return v;
        }
    }
}
