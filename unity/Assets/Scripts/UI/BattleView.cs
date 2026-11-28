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
    public class BattleView : MonoBehaviour
    {
        class Side
        {
            public RectTransform root, portrait, card;
            public Image art, badge, shadow, turf;
            public TextMeshProUGUI name;
            public Bar hp;
            public bool foe, three;
            public PetStage stage;
        }
        GameSession session;
        BattleState b;
        Side me, foe;
        Image backdrop, sky;
        Action outcomeAfter;   // ShowOutcome: what the 「乘风」 battle does when its summary closes
        TextMeshProUGUI log;
        RectTransform actions, sub, result;
        readonly List<Button> skillButtons = new List<Button>();
        readonly List<Image> skillBadges = new List<Image>();
        Button snackBtn, netBtn, switchBtn, autoBtn, quickBtn, fleeBtn;
        bool playing;
        public Action Closed;

        public static BattleView Create(Transform parent)
        {
            var root = Rect("battle", parent).Fill();
            var v = root.gameObject.AddComponent<BattleView>(); v.Build(root); root.gameObject.SetActive(false); return v;
        }
        static Sprite PetArt(Mon m)
        {
            string key = m.src != null && m.src.evolved ? $"pet_{m.species}_evo" : m.form == "human" ? $"pet_{m.species}_human" : $"pet_{m.species}";
            return Resources.Load<Sprite>("Icons/Pets/" + key) ?? Resources.Load<Sprite>("Icons/Pets/pet_" + m.species);
        }
        void Build(RectTransform root)
        {
            var bg = Resources.Load<Sprite>("UI/Battle/battle_bg");
            sky = root.gameObject.AddComponent<Image>(); sky.color = Hex("cfe6ec");
            if (bg)
            {
                backdrop = KitGlyph(root, "backdrop", bg); backdrop.preserveAspect = false; backdrop.rectTransform.Fill();
                var fit = backdrop.gameObject.AddComponent<AspectRatioFitter>();
                fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent; fit.aspectRatio = bg.rect.width / bg.rect.height;
            }
            else
            {
                var hill = Panel(root, "hill", Hex("bbd79d"), FlatCircle, false).rectTransform;
                hill.anchorMin = new Vector2(-.4f, -.85f); hill.anchorMax = new Vector2(1.4f, .62f); hill.offsetMin = hill.offsetMax = Vector2.zero;
            }
            foe = MakeSide(root, new Vector2(.74f, .61f), 340, true); me = MakeSide(root, new Vector2(.25f, .39f), 420, false);
            var logBox = Panel(root, "log", Hex("34372e", .77f), Capsule, false).Dock(.5f, 1, .5f, 1, 0, -24, 1060, 72);
            log = Label(logBox, "", FsSub, Milk, true); log.Pad(26, 2, 26, 2);

            actions = Panel(root, "actions", Cream, FlatRound, true, true).LowR(28, 24, 856, 358);
            for (int i = 0; i < 4; i++)
            {
                int k = i; var bt = Button(actions, "", CreamDark, WoodDark, 30, () => UseSkill(k), FlatSmall);
                bt.TopL(20 + i % 2 * 412, 18 + i / 2 * 116, 402, 104);
                var lbl = bt.GetComponentInChildren<TextMeshProUGUI>(); lbl.alignment = TextAlignmentOptions.Left; lbl.Pad(76, 4, 8, 4);
                var badge = KitImage(bt.transform, "el_normal", 46); badge.Dock(0, .5f, 0, .5f, 16, 0, 46, 46);
                skillButtons.Add(bt); skillBadges.Add(badge);
            }
            Button Small(string text, Sprite sprite, Color color, int index, Action click)
            {
                var bt = Button(actions, text, color, Ink, FsMin, click);
                bt.LowL(19 + index * 165, 18, 156, 78);
                if (sprite)
                {
                    KitGlyph(bt.transform, "icon", sprite).Dock(0, .5f, 0, .5f, 11, 0, 34, 34);
                    bt.GetComponentInChildren<TextMeshProUGUI>().Pad(45, 3, 6, 2);
                }
                return bt;
            }
            snackBtn = Small("零食", Icon("item_berry"), CreamDark, 0, () => OpenSub("snack"));
            netBtn = Small("扔网", Kit("act_net"), Hex("cfe3b4"), 1, () => OpenSub("net"));   // catching is the point of a wild battle: the net stands out
            switchBtn = Small("换伙伴", Kit("hud_pets"), CreamDark, 2, () => OpenSub("switch"));
            autoBtn = Small("自动", Kit("sparkle"), CreamDark, 3, () => Do(Rules.Battle.AutoAction(b)));   // a quiet helper, not the loudest button
            fleeBtn = Small("溜走", null, CreamDark, 4, () => Do(BattleAction.Flee()));
            quickBtn = Button(root, "一键结算", Grass, Color.white, FsSub, QuickResolve); quickBtn.LowR(28, 396, 218, 76);
        }
        Side MakeSide(RectTransform root, Vector2 anchor, float size, bool isFoe)
        {
            var s = new Side { foe = isFoe };
            s.root = Rect(isFoe ? "foe" : "me", root).Place(anchor, Vector2.one * .5f, Vector2.zero, Vector2.one * size);
            // 11-27 review: the hard olive discs read as placeholders on the painted meadow; soft light + soft shadow instead
            s.turf = Panel(s.root, "turf", Hex("f3e9c2", .42f), SoftBlob, false);
            s.turf.Dock(.5f, 0, .5f, .5f, 0, 20, size * .86f, size * .22f);
            s.shadow = Panel(s.root, "shadow", Hex("3b4630", .5f), SoftBlob, false);
            s.shadow.Dock(.5f, 0, .5f, .5f, 0, 20, size * .57f, size * .13f);
            s.portrait = Rect("portrait", s.root).Fill();
            s.art = s.portrait.gameObject.AddComponent<Image>(); s.art.preserveAspect = true; s.art.raycastTarget = false;
            if (isFoe) s.portrait.localScale = new Vector3(-1, 1, 1);
            s.stage = PetStage.Create(s.portrait, "pet3d");
            var sr = (RectTransform)s.stage.transform;
            sr.anchorMin = new Vector2(-.15f, 0); sr.anchorMax = new Vector2(1.15f, 1.15f);
            sr.offsetMin = sr.offsetMax = new Vector2(0, isFoe ? -42 : -48);
            s.card = Panel(root, "card", Hex("fcf8ef", .95f), FlatRound, false, true).rectTransform.Place(anchor, Vector2.one * .5f,
                isFoe ? new Vector2(-434, 110) : new Vector2(0, -276), new Vector2(428, 108));
            s.badge = KitImage(s.card, "el_normal", 39); s.badge.TopL(16, 13, 39, 39);
            s.name = Single(Label(s.card, "", FsBody, Ink, true, TextAlignmentOptions.Left)); s.name.TopL(65, 8, 347, 47);
            KitImage(s.card, "heart", 26).LowL(16, 21, 26, 26);
            s.hp = MakeBar(s.card, "hp", Grass); s.hp.root.LowL(50, 28, 222, 12);
            s.hp.value.rectTransform.SetParent(s.card, false); s.hp.value.LowR(12, 12, 137, 44);
            s.hp.value.color = Ink;
            return s;
        }
        static void Remove(ref RectTransform r)
        {
            if (r) { r.gameObject.SetActive(false); Destroy(r.gameObject); }
            r = null;
        }
        public void Show(GameSession g, BattleState battle)
        {
            session = g; b = battle; playing = false; gameObject.SetActive(true); StopAllCoroutines(); Scenery(true); outcomeAfter = null;
            Remove(ref result); Remove(ref sub); actions.gameObject.SetActive(true); log.transform.parent.gameObject.SetActive(true);
            int clock = g.S.clock;
            var tint = clock >= 19 * 60 || clock < 6 * 60 ? Hex("abb9d8") : clock >= 17 * 60 ? Hex("ffe4ca") : Color.white;
            if (backdrop) backdrop.color = tint;
            me.turf.color = foe.turf.color = Hex("f3e9c2", .42f) * tint;
            me.card.gameObject.SetActive(true); foe.card.gameObject.SetActive(true);
            me.portrait.localScale = Vector3.one; foe.portrait.localScale = new Vector3(-1, 1, 1);
            var f = Rules.Battle.Active(b, "foe");
            log.text = b.ambush ? $"你悄悄靠近了野生{f.name}！趁它没防备，先出一招吧" : $"野生的{f.name}（Lv.{f.level}）蹦出来了！选个技能吧";
            Refresh(); StartCoroutine(Enter(me, -520)); StartCoroutine(Enter(foe, 520)); UiMotion.PopIn(actions);
        }
        // the 「乘风」 battle (GaleView) ends with the same summary card, over its own arena instead of the painted meadow
        public void ShowOutcome(GameSession g, BattleState battle, Action after)
        {
            session = g; b = battle; playing = false; gameObject.SetActive(true); StopAllCoroutines();
            Remove(ref result); Remove(ref sub); Scenery(false); outcomeAfter = after;
            transform.SetAsLastSibling(); ShowResult();
        }
        void Scenery(bool on)
        {
            sky.enabled = on; if (backdrop) backdrop.enabled = on;
            me.root.gameObject.SetActive(on); foe.root.gameObject.SetActive(on);
        }
        void Refresh()
        {
            var m = Rules.Battle.Active(b, "me"); var target = Rules.Battle.Active(b, "foe");
            Fill(me, m); Fill(foe, target);
            bool can = !playing && b.over == null;
            for (int i = 0; i < skillButtons.Count; i++)
            {
                var bt = skillButtons[i]; bt.gameObject.SetActive(true);
                if (i >= m.skills.Count)
                {
                    // an empty slot keeps the 2x2 grid whole (no hole in the panel) and says how slots fill up
                    bt.SetLabel("<color=#a99c88>空技能格</color>\n<size=24><color=#b9ad9a>升级或在伙伴页学新技能</color></size>");
                    bt.GetComponent<Image>().color = Hex("f1eadc", .75f); skillBadges[i].enabled = false; bt.interactable = false;
                    continue;
                }
                var s = GameData.Skill(m.skills[i]); int uses = m.uses[m.skills[i]];
                string use = uses == int.MaxValue ? "" : $"  <size=26>{uses}/{s.uses}</size>";
                double mult = s.power > 0 ? Elements.Multiplier(s.element, target.element) : 1;
                string hint = mult > 1 ? "　<color=#406b38>拔群</color>" : mult < 1 ? "　<color=#995440>微弱</color>" : "";
                bt.SetLabel($"{s.name}{use}\n<size=26>{(s.power > 0 ? $"威力 {s.power}{hint}" : "状态技能")}</size>");
                bt.GetComponent<Image>().color = string.IsNullOrEmpty(s.element) || s.element == Elements.Normal ? CreamDark :
                    Color.Lerp(ElementColor(s.element), Cream, .65f);
                skillBadges[i].sprite = Kit(ElementBadge(s.element)); skillBadges[i].enabled = skillBadges[i].sprite;
                bt.interactable = can && !b.needSwitch && uses > 0;
            }
            snackBtn.interactable = can && !b.needSwitch && b.inventory.Any(st => GameData.Item(st.id)?.food != null);
            netBtn.interactable = can && !b.needSwitch && b.inventory.Any(st => GameData.Item(st.id)?.netMult != null);
            switchBtn.interactable = can && b.me.mons.Count(x => x.hp > 0) > (b.needSwitch ? 0 : 1);
            autoBtn.interactable = can; fleeBtn.interactable = can && !b.needSwitch;
            quickBtn.gameObject.SetActive(can && Rules.Battle.CanQuickResolve(b));
        }
        void Fill(Side s, Mon m)
        {
            s.art.sprite = PetArt(m); s.three = s.stage.Show(PetStage.KeyFor(m.species, m.src != null && m.src.evolved, m.form), -38);
            if (s.three && m.hp <= 0) s.stage.Down();
            s.art.enabled = !s.three && s.art.sprite; s.shadow.enabled = true;   // the 3D stage has no shadow of its own
            s.name.text = $"{m.name}  <size=26>Lv.{m.level}</size>";
            s.badge.sprite = Kit(ElementBadge(m.element)); s.badge.enabled = s.badge.sprite; SetHp(s, m.hp, m.maxHp);
        }
        static void SetHp(Side s, int hp, int max)
        {
            float f = hp / (float)Mathf.Max(1, max);
            SetBar(s.hp, f, $"{hp}/{max}"); s.hp.fill.color = f > .5f ? Grass : f > .2f ? Orange : Red;
        }
        void UseSkill(int i)
        {
            var m = Rules.Battle.Active(b, "me"); if (i >= 0 && i < m.skills.Count) Do(BattleAction.Skill(m.skills[i]));
        }
        void Do(BattleAction a)
        {
            if (playing || b.over != null) return;
            Remove(ref sub); var r = Rules.Battle.ResolveTurn(b, a);
            if (!r.ok)
            {
                log.text = r.reason switch { "no-uses" => "这个技能用完了", "must-switch" => "先换上一只伙伴",
                    "no-net" => "没有捕宠网了", "fainted" => "倒下的宠物不能捕捉", _ => "现在不能这样做" }; return;
            }
            StartCoroutine(Play(r.events));
        }
        void QuickResolve()
        {
            if (playing || b.over != null || !Rules.Battle.CanQuickResolve(b)) return;
            Remove(ref sub); Rules.Battle.QuickResolve(b);
            StartCoroutine(Play(new List<BattleEvent> { new BattleEvent { t = "end", result = b.over } }));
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
        void OpenSub(string kind)
        {
            Remove(ref sub); if (playing) return;
            sub = Framed(transform, "sub").LowR(28, 396, 856, 444);
            UiMotion.PopIn(sub);
            KitHeading(sub, kind == "snack" ? "喂零食 · 最爱捕捉率 ×1.5" : kind == "net" ? "扔网" : "换上哪只伙伴？", 856);
            CloseButton(sub, () => Remove(ref sub), 84).TopR(12, 5, 84, 84);
            var grid = ScrollContent(sub, "grid", 96, 32);
            var gl = grid.gameObject.AddComponent<GridLayoutGroup>(); gl.cellSize = new Vector2(190, 148); gl.spacing = Vector2.one * 10;
            gl.constraint = GridLayoutGroup.Constraint.FixedColumnCount; gl.constraintCount = 4;
            grid.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            void Cell(string text, Sprite icon, bool enabled, Action click)
            {
                var bt = Button(grid, text, CreamDark, Ink, FsMin, click, FlatSmall); bt.interactable = enabled;
                var art = KitGlyph(bt.transform, "art", icon); art.Dock(.5f, 1, .5f, 1, 0, -5, 68, 68);
                if (!enabled) art.color = new Color(1, 1, 1, .5f);
                bt.GetComponentInChildren<TextMeshProUGUI>().Pad(3, 3, 3, 72);
            }
            if (kind == "switch")
            {
                for (int i = 0; i < b.me.mons.Count; i++)
                {
                    int idx = i; var m = b.me.mons[i];
                    Cell($"{m.name}\n{m.hp}/{m.maxHp}", PetArt(m), m.hp > 0 && (idx != b.me.active || b.needSwitch), () => Do(BattleAction.Switch(idx)));
                }
            }
            else
            {
                var target = Rules.Battle.Active(b, "foe");
                foreach (var st in b.inventory.Where(x => kind == "snack" ? GameData.Item(x.id)?.food != null : GameData.Item(x.id)?.netMult != null))
                {
                    var id = st.id;
                    string extra = kind == "net" ? $"成功率 {Mathf.RoundToInt((float)Rules.Battle.CatchChance(b, id) * 100)}%" :
                        PetMath.BaitMultiplier(target.species, id) == 1.5 ? "<color=#406b38>最爱吃！</color>" : "×1.2";
                    Cell($"{GameData.Item(id).name} ×{st.count}\n{extra}", Icon(id), true,
                        () => Do(kind == "snack" ? BattleAction.Snack(id) : BattleAction.Catch(id)));
                }
            }
        }
        IEnumerator Play(List<BattleEvent> events)
        {
            playing = true; Refresh();
            foreach (var e in events)
            {
                var side = e.side == "me" ? me : foe;
                string text = Describe(e); if (text != null) log.text = text;
                PlaySound(e);
                switch (e.t)
                {
                    case "use":
                        StartCoroutine(Lunge(side)); if (side.three) side.stage.Act((GameData.Skill(e.skill)?.power ?? 1) > 0 ? "attack" : "skill"); break;
                    case "damage":
                        SetHp(side, e.hp, e.maxHp); StartCoroutine(Shake(side));
                        StartCoroutine(Popup(side, $"-{e.amount}" + (e.eff == "super" ? "!" : ""), e.eff == "super" ? Yellow : Milk,
                            e.eff == "super" ? 66 : e.eff == "weak" ? 40 : 54)); break;
                    case "heal": SetHp(side, e.hp, e.maxHp); StartCoroutine(Popup(side, $"+{e.amount}", Hex("c5e89e"), 50)); break;
                    case "send":
                        Fill(side, Rules.Battle.Active(b, e.side)); side.portrait.localScale = new Vector3(side.foe ? -1 : 1, 1, 1);
                        StartCoroutine(Enter(side, side.foe ? 420 : -420)); break;
                    case "faint": if (side.three) side.stage.Faint(); else StartCoroutine(Faint(side)); break;
                    case "caught": StartCoroutine(Faint(foe)); break;
                }
                if (text != null || e.t == "damage" || e.t == "end") yield return new WaitForSecondsRealtime(e.t == "end" ? .35f : .72f);
            }
            playing = false; me.portrait.localScale = Vector3.one; foe.portrait.localScale = new Vector3(-1, 1, 1);
            me.portrait.anchoredPosition = foe.portrait.anchoredPosition = Vector2.zero; Refresh();
            if ((b.over == "win" || b.over == "caught") && me.three) me.stage.Act("happy");
            if (b.over != null) ShowResult(); else if (b.needSwitch) OpenSub("switch");
        }
        static void PlaySound(BattleEvent e)
        {
            string n = e.t switch
            {
                "use" => "swish", "damage" => e.eff == "super" ? "hit_super" : e.eff == "weak" ? "hit_weak" : "hit",
                "heal" => "heal", "stat" => e.up ? "buff" : "debuff", "faint" => "faint", "throw" => "throw",
                "escape" => "escape", "caught" => "catch", "send" => "send", "snack" => "eat", "flee" => "flee", _ => null
            };
            if (n != null) GameAudio.Play(n);
        }
        string Describe(BattleEvent e)
        {
            string who = e.side == "me" ? "" : "野生的";
            return e.t switch
            {
                "use" => $"{who}{e.name}使用了{e.skillName}！",
                "damage" => e.eff == "super" ? "效果拔群！" : e.eff == "weak" ? "效果不太好……" : null,
                "bond" => $"{e.name}为了你咬牙坚持住了！", "heal" => $"恢复了 {e.amount} 点体力",
                "stat" => $"{e.name}的{(e.stat == "atk" ? "攻击" : e.stat == "def" ? "防御" : "速度")}{(e.up ? "提高了" : "降低了")}",
                "faint" => $"{who}{e.name}倒下了", "exp" => $"{e.name}得到 {e.amount} 点经验",
                "send" => e.side == "me" ? $"上吧，{e.name}！" : $"野生的{e.name}上场了",
                "snack" => e.favourite ? $"{e.name}很喜欢{e.itemName}！（捕捉率 ×1.5）" : $"{e.name}吃了{e.itemName}",
                "throw" => $"扔出了{e.itemName}……（成功率 {Mathf.RoundToInt((float)e.rate * 100)}%）",
                "escape" => $"{e.name}挣脱了网！", "caught" => $"抓到了{e.name}！", "surprised" => $"{e.name}吓了一跳，没能行动",
                "flee" => "溜走了", "need-switch" => "换上一只伙伴吧", _ => null
            };
        }
        IEnumerator Enter(Side s, float from)
        {
            for (float t = 0; t < .35f; t += Time.unscaledDeltaTime)
            { s.portrait.anchoredPosition = new Vector2(from * Mathf.Pow(1 - t / .35f, 3), 0); yield return null; }
            s.portrait.anchoredPosition = Vector2.zero;
        }
        IEnumerator Lunge(Side s)
        {
            var d = s.foe ? new Vector2(-60, -24) : new Vector2(60, 24);
            for (float t = 0; t < .26f; t += Time.unscaledDeltaTime)
            { s.portrait.anchoredPosition = d * Mathf.Sin(t / .26f * Mathf.PI); yield return null; }
            s.portrait.anchoredPosition = Vector2.zero;
        }
        IEnumerator Shake(Side s)
        {
            if (s.three) s.stage.Act("hit");
            for (float t = 0; t < .3f; t += Time.unscaledDeltaTime)
            {
                s.portrait.anchoredPosition = new Vector2(Mathf.Sin(t * 70) * (s.three ? 8 : 14), 0);
                var color = t < .14f ? new Color(1, .67f, .60f) : Color.white;
                s.art.color = color; s.stage.Tint(color); yield return null;
            }
            s.portrait.anchoredPosition = Vector2.zero; s.art.color = Color.white; s.stage.Tint(Color.white);
        }
        IEnumerator Popup(Side s, string text, Color color, float size)
        {
            var t = Label(transform, text, size, color, true); FineEdge(t);
            var start = new Vector2(s.foe ? -40 : 40, s.root.sizeDelta.y * .32f);
            var r = t.rectTransform.Place(s.root.anchorMin, Vector2.one * .5f, start, new Vector2(320, 100));
            for (float k = 0; k < .88f; k += Time.unscaledDeltaTime)
            {
                r.anchoredPosition = start + Vector2.up * (82 * k); r.localScale = Vector3.one * Mathf.Lerp(1.22f, 1, k / .12f);
                t.alpha = 1 - Mathf.Clamp01((k - .48f) / .4f); yield return null;
            }
            Destroy(t.gameObject);
        }
        IEnumerator Faint(Side s)
        {
            var scale = s.portrait.localScale;
            for (float k = 0; k < .4f; k += Time.unscaledDeltaTime)
            { s.portrait.localScale = scale * (1 - k / .4f); yield return null; }
            s.portrait.localScale = Vector3.zero;
        }
        IEnumerator GrowBar(Bar bar, float from, float to, string text, float delay)
        {
            for (float t = -delay; t < .8f; t += Time.unscaledDeltaTime)
            { SetBar(bar, Mathf.Lerp(from, to, t / .8f), text); yield return null; }
            SetBar(bar, to, text);
        }
        void ShowResult()
        {
            actions.gameObject.SetActive(false); quickBtn.gameObject.SetActive(false); log.transform.parent.gameObject.SetActive(false);
            me.card.gameObject.SetActive(false); foe.card.gameObject.SetActive(false);   // the result card stands alone (HP plates peeked out behind it)
            string over = b.over; var summary = session.FinishBattle(); var s = session.S;
            GameAudio.Play(over == "win" || over == "caught" ? "win" : over == "lose" ? "lose" : "flee");
            if (summary.levelUps.Count > 0) GameAudio.Play("levelup", .8f);
            float bodyH = summary.exp.Count * 94 + (summary.firstWin ? 66 : 0) + (summary.clover > 0 ? 68 : 0)
                + (summary.caught != null ? 94 : 0) + (over == "lose" ? 70 : 0);
            result = Framed(transform, "result").Middle(0, 0, 900, Mathf.Clamp(bodyH + 248, 414, 920)); UiMotion.PopIn(result);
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
            foreach (var (name, amount) in summary.exp)
            {
                var row = Row(94); var pet = s.pets.FirstOrDefault(p => PetMath.DisplayName(p) == name);
                if (pet != null)
                {
                    var art = Resources.Load<Sprite>("Icons/Pets/pet_" + pet.species + (pet.evolved ? "_evo" : ""))
                        ?? Resources.Load<Sprite>("Icons/Pets/pet_" + pet.species);
                    KitGlyph(row, "art", art).TopL(8, 4, 76, 76);
                }
                Label(row, $"{name}  <size=26>经验 +{amount}</size>", FsSub, Ink, true, TextAlignmentOptions.Left).TopL(98, 0, 450, 44);
                var up = summary.levelUps.FirstOrDefault(u => u.name == name);
                if (up.name != null) Chip(row, $"升级！Lv.{up.level}", Yellow, 168, 39).TopR(8, 2, 168, 39);
                var bar = MakeBar(row, "exp", Sky); bar.root.TopL(98, 54, 500, 14);
                bar.value.rectTransform.SetParent(row, false); bar.value.TopR(6, 42, 186, 40);
                if (pet != null)
                {
                    int next = Mathf.Max(1, PetMath.ExpToNext(pet.level)); bool max = pet.level >= PetMath.MaxLevel;
                    float to = max ? 1 : pet.exp / (float)next;
                    float from = max || up.name != null ? 0 : Mathf.Max(0, pet.exp - amount) / (float)next;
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
                var row = Row(94); var caught = s.pets.LastOrDefault(p => PetMath.DisplayName(p) == summary.caught.name);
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
}
