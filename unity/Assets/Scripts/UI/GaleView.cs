// The 「乘风」 battle (docs/23, rules in Rules/Gale.cs, stage in World/GaleArena.cs).
// Press anywhere and pull back: tapered dashes show where your pet will fly, bent by the wind; let go and it bounces off
// rocks and the stone rim into 1–3 wild pets, raising their 安心 (calm). Elemental matchups (×1.35 / ×0.75) and learned
// skills boost your bumps; you can toss snacks, use a vine net from calm >= 60, toggle 2× speed, or quick-calm weak foes.
// When calm is full, draw a circle round a wild pet to take it home, or let them go via the shared BattleOutcomeView.
using System;
using System.Collections;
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
    public class GaleView : MonoBehaviour
    {
        GameSession session; BattleOutcomeView outcome;
        GaleState g; GaleArena arena;
        readonly List<GaleArena.PetView> teamViews = new List<GaleArena.PetView>();
        GaleArena.PetView meView => teamViews[g.b.me.active];
        readonly List<GaleArena.PetView> foeViews = new List<GaleArena.PetView>();
        readonly Dictionary<GaleOrb, Transform> orbViews = new Dictionary<GaleOrb, Transform>();
        int targetIdx;
        string phase;                       // intro | aim | rail | moving | wild | circle | done

        // camera handed back when the battle ends
        Camera cam; OrbitCamera orbit; bool orbitWas; Vector3 camPos; Quaternion camRot;
        float camFov; bool camWasOrtho;

        // HUD
        RectTransform hud, strokeLayer, foeCard, meCard, snackPanel, feedbackLayer;
        // 12-12 (QQ, Antigravity round 8 #8): 羁绊行随当前伙伴的名字排在卡内。
        RectTransform bond;
        TextMeshProUGUI hint, foeName, meName, windText, calmText, vigorText, speedText, netText, foeSwitchText;
        Bar calmBar, vigorBar; Image windArrow, foeBadge, meBadge;
        Button fleeBtn, letGoBtn, snackBtn, netBtn, speedBtn, quickBtn, foeSwitchBtn, railBtn;
        TextMeshProUGUI railText, snackText;
        Image railShade;
        readonly Image[] bondPips = new Image[Gale.BondMax];
        readonly List<Image> strokeDots = new List<Image>();
        readonly List<Image> flyingHearts = new List<Image>();

        // input & options
        bool dragging; Vector2 anchor; GV aimDir; float aimPower; bool aimOk;
        GV previewWind; int previewTurn;
        readonly List<GV> stroke = new List<GV>();
        readonly List<GV> railPath = new List<GV>();
        bool railCapped, sawFullBond;
        bool usedWind, usedBank, usedOrb, sawOrb, usedCombo, fast;
        float Speed => fast ? 2f : 1f;
        WaitForSeconds Wait(float sec) => new WaitForSeconds(sec / Speed);

        public bool Busy => phase is "moving" or "wild" or "done";
        public string Phase => phase;
        public GaleState State => g;

        public static GaleView Create(Transform parent)
        {
            var root = Rect("gale", parent).Fill();
            var v = root.gameObject.AddComponent<GaleView>(); v.Build(root); root.gameObject.SetActive(false); return v;
        }

        // ---------- HUD ----------
        void Build(RectTransform root)
        {
            hud = root;
            strokeLayer = Rect("stroke", root).Fill();
            railShade = Rect("rail shade", strokeLayer).Fill().gameObject.AddComponent<Image>();
            railShade.color = new Color(.12f, .18f, .19f, .16f); railShade.raycastTarget = false;
            // the wild pet: top left
            foeCard = Panel(root, "foe card", Color.white, SubCardSprite, false, true).rectTransform; foeCard.TopL(28, 24, 470, 128);
            foeBadge = KitImage(foeCard, "el_normal", 40); foeBadge.TopL(18, 14, 40, 40);
            foeName = Single(Label(foeCard, "", FsBody, WoodDark, true, TextAlignmentOptions.Left)); foeName.TopL(68, 8, 310, 48);
            foeSwitchBtn = Button(foeCard, "1/2", CreamDark, WoodDark, FsMin, CycleTarget); foeSwitchBtn.TopR(12, 10, 84, 42);
            foeSwitchText = Single(foeSwitchBtn.GetComponentInChildren<TextMeshProUGUI>());
            foeSwitchBtn.gameObject.SetActive(false);
            KitImage(foeCard, "heart", 28).LowL(18, 20, 28, 28);
            calmBar = MakeBar(foeCard, "calm", Hex("f2a3b3")); calmBar.root.LowL(54, 24, 250, 20);
            calmBar.value.gameObject.SetActive(false);
            calmText = Single(Label(foeCard, "", FsMin, WoodDark, true, TextAlignmentOptions.Left)); calmText.LowL(314, 12, 150, 48);
            // my pet: bottom left
            meCard = Panel(root, "me card", Color.white, SubCardSprite, false, true).rectTransform; meCard.LowL(28, 24, 470, 128);
            meBadge = KitImage(meCard, "el_normal", 40); meBadge.TopL(18, 14, 40, 40);
            meName = Single(Label(meCard, "", FsBody, WoodDark, true, TextAlignmentOptions.Left)); meName.TopL(68, 8, 390, 48);
            Single(Label(meCard, "活力", FsMin, Muted, true, TextAlignmentOptions.Left)).LowL(16, 12, 70, 48);
            vigorBar = MakeBar(meCard, "vigor", Grass); vigorBar.root.LowL(86, 24, 220, 20);
            vigorBar.value.gameObject.SetActive(false);
            vigorText = Single(Label(meCard, "", FsMin, WoodDark, true, TextAlignmentOptions.Left)); vigorText.LowL(316, 12, 150, 48);
            // 12-12 (QQ, Antigravity round 8 #8): 等名字填好再给整行定位，保留原尺寸和圆点。
            bond = Panel(meCard, "bond", Cream, FlatSmall, false).rectTransform;
            Single(Label(bond, "羁绊", FsMin, Muted, true)).LowL(8, 0, 66, 46);
            for (int i = 0; i < bondPips.Length; i++)
            {
                bondPips[i] = Panel(bond, "pip", Rule, FlatCircle, false);
                bondPips[i].LowL(78 + i * 22, 15, 16, 16);
            }
            // the wind: top right
            var wind = Panel(root, "wind", Color.white, DarkGlass, false, true).rectTransform; wind.TopR(28, 24, 250, 92);
            // an arrow drawn from three bars (shaft and a two-stroke head), turned to where the wind blows on screen
            var arrow = Rect("arrow", wind); arrow.Dock(0, .5f, .5f, .5f, 52, 0, 56, 56);
            windArrow = Panel(arrow, "shaft", Hex("5f93ad"), Capsule, false); windArrow.rectTransform.Middle(-3, 0, 40, 9);
            foreach (float a in new[] { 40f, -40f })
            {
                var head = Panel(arrow, "head", Hex("5f93ad"), Capsule, false).rectTransform;
                head.Place(new Vector2(.5f, .5f), new Vector2(1, .5f), new Vector2(19, 0), new Vector2(24, 9)); head.localRotation = Quaternion.Euler(0, 0, a);
            }
            windText = Single(Label(wind, "", FsSub, WoodDark, true, TextAlignmentOptions.Left)); windText.Pad(100, 0, 14, 0);
            speedBtn = Button(root, "2倍速", CreamDark, WoodDark, FsMin, ToggleSpeed); speedBtn.TopR(28, 128, 156, 68);
            speedText = speedBtn.GetComponentInChildren<TextMeshProUGUI>();
            // the hint line
            var hintBox = Panel(root, "hint", Color.white, DarkGlass, false).rectTransform; hintBox.Dock(.5f, 1, .5f, 1, 0, -30, 900, 80);
            hint = Label(hintBox, "", FsSub, WoodDark, true); hint.Pad(28, 2, 28, 2);
            fleeBtn = Button(root, "溜走", CreamDark, WoodDark, FsSub, Flee); fleeBtn.LowR(28, 24, 156, TouchMin);
            letGoBtn = Button(root, "让它回去", Grass, WoodDark, FsSub, LetGo); letGoBtn.LowR(198, 24, 226, TouchMin);
            letGoBtn.gameObject.SetActive(false);
            snackBtn = Button(root, "喂零食", Cream, WoodDark, FsSub, ToggleSnacks); snackBtn.LowR(198, 24, 174, TouchMin);
            snackText = snackBtn.GetComponentInChildren<TextMeshProUGUI>();
            netBtn = Button(root, "藤网", Grass, WoodDark, FsSub, UseVineNet); netBtn.LowR(386, 24, 166, TouchMin);
            netText = netBtn.GetComponentInChildren<TextMeshProUGUI>();
            railBtn = Button(root, "风轨", Grass, WoodDark, FsSub, ToggleRail);
            railText = railBtn.GetComponentInChildren<TextMeshProUGUI>();
            quickBtn = Button(root, "一键安抚", Yellow, WoodDark, FsSub, DoQuickCalm); quickBtn.LowR(28, 122, 200, TouchMin);
            snackPanel = Panel(root, "snack panel", Color.white, SubCardSprite, false, true).rectTransform;
            snackPanel.LowR(28, 122, 680, 110);
            snackPanel.gameObject.SetActive(false);
            feedbackLayer = Rect("calm feedback", root).Fill();
        }

        GaleFoe CurrentFoe()
        {
            if (g == null || g.foes.Count == 0) return null;
            targetIdx = Mathf.Clamp(targetIdx, 0, g.foes.Count - 1);
            if (g.foes[targetIdx].fled)
            {
                int alive = g.foes.FindIndex(f => !f.fled);
                if (alive >= 0) targetIdx = alive;
            }
            return g.foes[targetIdx];
        }

        void FocusFirstActive()
        {
            if (g == null || g.foes.Count == 0) return;
            int idx = g.foes.FindIndex(f => !f.Done);
            targetIdx = idx >= 0 ? idx : Mathf.Max(0, g.foes.FindIndex(f => !f.fled));
        }

        void CycleTarget()
        {
            if (g == null || g.foes.Count <= 1) return;
            for (int step = 1; step <= g.foes.Count; step++)
            {
                int i = (targetIdx + step) % g.foes.Count;
                if (!g.foes[i].fled) { targetIdx = i; break; }
            }
            snackPanel.gameObject.SetActive(false);
            Refresh();
        }

        void ToggleSpeed()
        {
            fast = !fast;
            Refresh();
        }

        void Refresh()
        {
            if (g == null) return;
            var foe = CurrentFoe(); var m = foe.mon; var pet = g.Pet;
            foeName.text = $"{m.name}  <size=26>Lv.{m.level} · {(g.Boss ? "灯塔破雾" : foe.temper == "bold" ? "好斗" : "胆小")}</size>";
            foeBadge.sprite = Kit(ElementBadge(m.element)); foeBadge.enabled = foeBadge.sprite;
            foeSwitchBtn.gameObject.SetActive(g.foes.Count(f => !f.fled) > 1);
            // 12-04: "1/2 切换" wrapped onto two lines inside the 84 px chip; the arrow says "switch" on one line
            if (foeSwitchBtn.gameObject.activeSelf) foeSwitchText.text = $"{targetIdx + 1}/{g.foes.Count} ›";
            int calm = phase == "moving" ? foeViews[targetIdx].revealedCalm : foe.calm;
            SetBar(calmBar, calm / (float)Gale.CalmMax, ""); calmText.text = $"安心 {calm}";
            if (g.Boss && arena.FogCount > 0) calmText.text = $"雾罩 ×{arena.FogCount}";
            calmBar.fill.color = calm == Gale.CalmMax ? Yellow : Hex("f2a3b3");
            meName.text = $"{pet.name}  <size=26>Lv.{pet.level}</size>";
            // 12-12 (QQ, Antigravity round 8 #8): 换目标或换伙伴时，按当前字号重新留白。
            LayoutCards();
            meBadge.sprite = Kit(ElementBadge(pet.element)); meBadge.enabled = meBadge.sprite;
            float f = pet.hp / (float)Mathf.Max(1, pet.maxHp);
            SetBar(vigorBar, f, ""); vigorText.text = $"{pet.hp}/{pet.maxHp}"; vigorBar.fill.color = f > .5f ? Grass : f > .2f ? Orange : Red;
            for (int i = 0; i < bondPips.Length; i++) bondPips[i].color = i < g.bond ? GrassDark : Rule;
            float s = g.field.wind.Len;
            windText.text = s < 2.5f ? "风：微风" : s < 3.0f ? "风：和风" : "风：大风";
            PointWindArrow();

            speedText.text = fast ? "2倍速 ✓" : "2倍速";
            speedBtn.image.color = fast ? Yellow : CreamDark;

            bool aimPhase = phase == "aim";
            if (aimPhase || phase == "rail") arena.SetShooter(meView);
            bool hasFood = g.b.inventory.Any(st => st.count > 0 && PetCare.IsPetFood(st.id));
            snackBtn.gameObject.SetActive(aimPhase && !g.Boss);
            snackBtn.interactable = !foe.Calm && !foe.snacked && hasFood;
            snackBtn.image.color = snackBtn.interactable ? Cream : CreamDark;
            if (snackBtn.gameObject.activeSelf)
            {
                // The dex reveals favourite food for a caught species. A favourite tasted in this encounter is known too.
                var save = session.S;
                bool known = (save.dex != null && save.dex.TryGetValue(m.species, out var entry) && (entry.caught || entry.shiny)) ||
                    save.pets.Any(p => p.species == m.species) || (g.b.bait.TryGetValue(m.uid, out var bait) && bait >= 1.49);
                string foodId = known ? GameData.Species(m.species).food : null;
                string food = string.IsNullOrEmpty(foodId) ? null : GameData.Item(foodId)?.name;
                snackText.text = food == null ? "喂零食" : $"喂零食\n<size=68%>最爱·{food}</size>";
            }

            int vines = Inventory.CountOf(g.b.inventory, "item_net_vine");
            bool drawingRail = phase == "rail";
            railShade.gameObject.SetActive(drawingRail);
            railBtn.gameObject.SetActive(drawingRail || (aimPhase && g.bond == Gale.BondMax));
            if (railBtn.gameObject.activeSelf)
            {
                railText.text = drawingRail ? "取消" : "风轨";
                railBtn.LowR(g.Boss ? 198 : vines > 0 ? 566 : 386, 24, 156, TouchMin);
            }
            netBtn.gameObject.SetActive(aimPhase && !g.Boss && vines > 0);
            if (netBtn.gameObject.activeSelf)
            {
                // 12-05 review: the net is deterministic, so show the calm still missing instead of a bare 0% / 100%.
                int percent = Gale.VineNetPercent(g, foe);
                string odds = percent > 0 ? "能收服" : foe == null ? "" : $"安心 {Mathf.Min(foe.calm, Gale.CalmFriendly)}/{Gale.CalmFriendly}";
                netText.text = $"藤网×{vines}\n<size=76%>{odds}</size>";
                netBtn.image.color = percent > 0 ? Grass : CreamDark;
            }
            quickBtn.gameObject.SetActive(aimPhase && Gale.CanQuickCalm(g));
            if (!aimPhase) snackPanel.gameObject.SetActive(false);
        }

        // 12-12 (QQ, Antigravity round 8 #8): 切换钮与完整特性之间至少留 12 屏幕像素 建议
        void LayoutCards()
        {
            bool switching = foeSwitchBtn.gameObject.activeSelf;
            float nameWidth = g.Boss ? 390 : 310;
            if (switching) nameWidth = Mathf.Max(nameWidth, Mathf.Ceil(foeName.preferredWidth));
            foeName.TopL(68, 8, nameWidth, 48);
            float scale = foeName.canvas ? foeName.canvas.rootCanvas.scaleFactor : 1f;
            float gap = scale > 0 ? Mathf.Max(12f, Mathf.Ceil(12f / scale)) : 12f;
            var chip = (RectTransform)foeSwitchBtn.transform;
            float width = foeName.rectTransform.offsetMax.x + gap - chip.offsetMin.x;
            foeCard.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, switching ? Mathf.Max(470, width) : 470);

            // 12-12 (QQ, Antigravity round 8 #8): 羁绊优先用标题右侧，长名字才增高一行，横边距 16、上边距 12、行间各 6 建议
            const float bondWidth = 148, bondHeight = 46;
            float room = meCard.rect.width - 16 - bondWidth - meName.rectTransform.offsetMin.x;
            bool besideName = meName.preferredWidth + gap <= room;
            meCard.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, besideName ? 128 : 128 + bondHeight);
            if (besideName) bond.TopR(16, 12, bondWidth, bondHeight);
            else bond.LowL(16, 66, bondWidth, bondHeight);
        }

        void PointWindArrow()
        {
            if (!cam || arena == null) return;
            var d = g.field.wind.Norm;
            Vector2 a = cam.WorldToScreenPoint(arena.W(new GV(0, 0))), b = cam.WorldToScreenPoint(arena.W(d * 2));
            var v = b - a; windArrow.rectTransform.parent.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg);
        }

        void Say(string text)
        {
            hint.text = text;
            hint.transform.parent.gameObject.SetActive(!string.IsNullOrEmpty(text));
            // 12-08 (QK, GPT + Antigravity round 6: "a passive 顺风 ×1.3 fills a half-width cream panel, heavier than the pets"):
            // the strip fits its words; a short hit note is a small capsule, long instructions still wrap at 900 建议
            if (!string.IsNullOrEmpty(text) && hint.transform.parent is RectTransform box)
                box.sizeDelta = new Vector2(Mathf.Clamp(hint.GetPreferredValues(text).x + 64, 240, 900), box.sizeDelta.y);
        }

        // ---------- start and end ----------
        public void Show(GameSession s, BattleState b, BattleOutcomeView result)
        {
            session = s; outcome = result; StopAllCoroutines();
            int seed = Gale.Seed(b.foe.mons[0].uid, s.S.day);
            g = Gale.IsBossBattle(b) ? Gale.CreateBoss(b, seed) : Gale.Create(b, seed);
            ClearOrbViews();
            usedWind = usedBank = usedOrb = sawOrb = usedCombo = sawFullBond = fast = false; dragging = aimOk = false; targetIdx = 0;
            stroke.Clear(); ClearStroke();
            gameObject.SetActive(true); foreach (Transform part in hud) part.gameObject.SetActive(true);
            letGoBtn.gameObject.SetActive(false); snackPanel.gameObject.SetActive(false); fleeBtn.gameObject.SetActive(true);
            // the stage floats over the cloud sea, out beyond the island and behind the camera's back, so the island stays out of view
            var bd = FindAnyObjectByType<Backdrop>();
            var origin = bd ? bd.centre + new Vector3(0, 1.5f, bd.islandRadius + 80) : (s.player ? s.player.position : Vector3.zero) + new Vector3(0, 1.5f, 140);
            arena = GaleArena.Build(origin, g);
            Backdrop.KeepClear = new Vector4(origin.x, origin.y, origin.z, 34);
            teamViews.Clear();
            for (int i = 0; i < g.team.Count; i++)
            {
                var pet = g.team[i];
                teamViews.Add(pet.r <= 0 ? null : arena.Spawn(b.me.mons[i].species, pet.p, pet == g.me ? new GV(0, 1) : g.Foe.body.p - pet.p));
            }
            foeViews.Clear();
            foreach (var foe in g.foes)
            {
                var v = arena.Spawn(foe.mon.species, foe.body.p, g.me.p - foe.body.p, g.Boss);
                // 12-12 (QQ, Antigravity round 8 #8): 标出野生侧，模型朝镜头右边错开。
                v.foe = true;
                v.revealedCalm = foe.calm; foeViews.Add(v); arena.CalmRing(v, foe.calm);
            }
            TakeCamera();
            phase = g.Boss ? "intro" : "aim";
            // 12-12 (QQ, Antigravity round 8 #8): 首次显示也按实际特性文字与切换钮排版。
            Refresh();
            if (g.Boss) StartCoroutine(BossIntro());
            else Say(b.ambush ? $"你悄悄靠近了野生{(g.foes.Count > 1 ? $"{g.Foe.mon.name}等 {g.foes.Count} 只" : g.Foe.mon.name)}，它们开局就安心了一些。按住屏幕往后拉，松手！"
                : g.foes.Count > 1 ? $"前方有 {g.foes.Count} 只野生宠物！按住屏幕往后拉，松手——顺风弹出"
                : "按住屏幕往后拉，松手——顺着风把伙伴弹过去");
            UiMotion.PopIn(foeCard); UiMotion.PopIn(meCard);
            GameAudio.Play("send");
        }

        IEnumerator BossIntro()
        {
            var pet = foeViews[0]; var ground = pet.holder.position;
            // 建议：先悬停半个身高，镜头对准身高 55% 处，取景仰偏比 0.28。
            var high = ground + Vector3.up * pet.height * .5f;
            var banner = hint.transform.parent;
            var battleEye = cam.transform.position; var battleRot = cam.transform.rotation;
            var focus = high + Vector3.up * (pet.height * .55f);
            var eye = focus + (pet.holder.forward + Vector3.up * .28f) * (pet.height + GaleArena.GuardianSpan);
            var rot = Quaternion.LookRotation(focus - eye);
            pet.holder.position = high; cam.transform.SetPositionAndRotation(eye, rot);
            arena.EntranceFog(high, cam.transform.forward, 0);
            foreach (Transform part in hud) part.gameObject.SetActive(part == banner);
            var plate = banner.GetComponent<Image>();
            var oldPaper = plate.sprite; var oldColor = plate.color;
            plate.sprite = FlatSmall; plate.color = Cream;
            banner.localScale = Vector3.one; Say(Lighthouse.Text.boss_intro[0]);
            yield return new WaitForSecondsRealtime(2.8f);
            // 建议：收字 0.25 秒，再用 1 秒落地；雾环这时才回到规则判定点。
            for (float t = 0; t < .25f && phase == "intro"; t += Time.unscaledDeltaTime)
            {
                banner.localScale = new Vector3(1, 1 - Mathf.SmoothStep(0, 1, t / .25f), 1);
                yield return null;
            }
            if (phase != "intro") yield break;
            Say(""); banner.localScale = Vector3.one; plate.sprite = oldPaper; plate.color = oldColor;
            for (float t = 0; t < 1 && phase == "intro"; t += Time.unscaledDeltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t);
                pet.holder.position = Vector3.Lerp(high, ground, k);
                cam.transform.SetPositionAndRotation(Vector3.Lerp(eye, battleEye, k), Quaternion.Slerp(rot, battleRot, k));
                arena.EntranceFog(high, rot * Vector3.forward, k);
                yield return null;
            }
            if (phase != "intro") yield break;
            pet.holder.position = ground; cam.transform.SetPositionAndRotation(battleEye, battleRot);
            arena.EntranceFog(high, cam.transform.forward, 1);
            foreach (Transform part in hud) part.gameObject.SetActive(true);
            letGoBtn.gameObject.SetActive(false); snackPanel.gameObject.SetActive(false); Say(""); phase = "aim"; Refresh();
        }

        void TakeCamera()
        {
            cam = Camera.main; if (!cam) return;
            orbit = cam.GetComponent<OrbitCamera>(); orbitWas = orbit && orbit.enabled; if (orbit) orbit.enabled = false;
            camPos = cam.transform.position; camRot = cam.transform.rotation;
            camFov = cam.fieldOfView; camWasOrtho = cam.orthographic;
            cam.orthographic = false; cam.fieldOfView = 38f;
            // Look across the launch lane on wide screens. Fit the complete rim and headroom once before accepting input.
            float wide = Mathf.InverseLerp(1.1f, 1.8f, cam.aspect);
            float pitch = Mathf.Lerp(47, 32, wide) - 5 * Mathf.InverseLerp(1.8f, 2.35f, cam.aspect);
            var rot = arena.transform.rotation * Quaternion.Euler(pitch, Mathf.Lerp(-20, -54, wide), 0);
            var forward = rot * Vector3.forward;
            float near = g.Boss ? .55f : Mathf.Lerp(.6f, 1.45f, wide);
            var look = arena.transform.position + Vector3.up * .32f - new Vector3(forward.x, 0, forward.z) * near;
            bool Fits(Vector3 point)
            {
                var p = cam.WorldToViewportPoint(point);
                return p.z > 0 && p.x > .045f && p.x < .955f && p.y > .068f && p.y < .89f;
            }
            for (float d = 7; d < 40; d += .15f)
            {
                cam.transform.SetPositionAndRotation(look - forward * d, rot);
                bool fits = true;
                for (int i = 0; i < 48 && fits; i++)
                {
                    float a = i / 48f * Mathf.PI * 2;
                    fits = Fits(arena.W(new GV(Mathf.Cos(a), Mathf.Sin(a)) * (g.field.radius + .5f)));
                }
                foreach (var pet in foeViews) fits &= Fits(pet.holder.position + Vector3.up * (pet.height + .62f));
                foreach (var pet in teamViews) if (pet != null) fits &= Fits(pet.holder.position + Vector3.up * (pet.height + .62f));
                if (g.Boss) fits &= Fits(arena.W(Gale.BeamApex, LighthouseView.ModelHeight));
                if (fits) break;
            }
        }

        void Teardown()
        {
            if (g == null) return;
            StopAllCoroutines(); ClearOrbViews();
            if (arena) Destroy(arena.gameObject);
            arena = null; teamViews.Clear(); foeViews.Clear(); WindField.Clear(); Backdrop.KeepClear = null;
            if (cam)
            {
                cam.fieldOfView = camFov; cam.orthographic = camWasOrtho;
                cam.transform.SetPositionAndRotation(camPos, camRot);
            }
            if (orbit) { orbit.enabled = orbitWas; orbit.Snap(); }
            foreach (var heart in flyingHearts) heart.gameObject.SetActive(false);
            ClearStroke(); g = null; phase = null;
            if (gameObject.activeInHierarchy) gameObject.SetActive(false);
        }

        // audit #02: unloading with the result open must also clear the arena's camera and backdrop overrides.
        void OnDisable() => Teardown();

        void End(float wait = .7f)
        {
            if (phase == "done") return;
            phase = "done"; dragging = false; arena.HideAim();
            railShade.gameObject.SetActive(false); railBtn.gameObject.SetActive(false);
            foreach (var fv in foeViews) arena.CircleHint(fv, false);
            ClearStroke();
            letGoBtn.gameObject.SetActive(false); fleeBtn.gameObject.SetActive(false);
            snackBtn.gameObject.SetActive(false); netBtn.gameObject.SetActive(false); quickBtn.gameObject.SetActive(false);
            snackPanel.gameObject.SetActive(false);
            StartCoroutine(Outro(wait));
        }

        IEnumerator Outro(float wait)
        {
            var over = g.b.over;
            if (over is "win" or "caught") { GaleArena.Act(meView, "happy"); GaleArena.Bump(meView, Vector3.zero, -.14f, .4f); GaleArena.Twirl(meView); }
            if (g.Boss && over == "win")
            {
                // 12-05 review: the writer's calm-down beat. The third boss_calm line is the guardian's own thanks; the town
                // ceremony gives it to the guardian's bubble. 建议：每句 2.2 秒。
                GaleArena.Act(foeViews[0], "calm");
                Say(Lighthouse.Text.boss_calm[0]);
                yield return new WaitForSecondsRealtime(1.5f);
                GaleArena.Act(foeViews[0], "sit_tame");
                yield return new WaitForSecondsRealtime(.7f);
                Say(Lighthouse.Text.boss_calm[1]);
                yield return new WaitForSecondsRealtime(2.2f);
                Say("");
            }
            else yield return Wait(wait);
            // hide the HUD's parts, not this object: disabling it tears the arena down (OnDisable), and the summary card
            // should sit over the arena until 继续
            foreach (Transform part in hud) part.gameObject.SetActive(false);
            outcome.ShowOutcome(session, g.b, Teardown);   // its 继续 closes the battle for GameUI
        }

        void Flee()
        {
            if (Busy || g == null) return;
            Gale.Flee(g); Say("悄悄溜走了"); GameAudio.Play("flee"); End(.3f);
        }

        void LetGo()
        {
            if (phase != "circle") return;
            if (!Gale.LetGo(g)) return;
            Say($"{(g.foes.Count(f => !f.fled) > 1 ? "野生伙伴们" : g.Foe.mon.name)}开开心心地回家了"); GameAudio.Play("happy");
            for (int i = 0; i < g.foes.Count && i < foeViews.Count; i++)
                if (!g.foes[i].fled)
                {
                    arena.HideCalmRing(foeViews[i]);
                    var from = g.foes[i].body.p;
                    StartCoroutine(HopOff(foeViews[i], from, (from - g.team[Gale.NearestPet(g, from)].p).Norm));
                }
            End(1.1f);
        }

        void ToggleSnacks()
        {
            if (phase != "aim" || g == null) return;
            var foe = CurrentFoe();
            if (foe.Calm) return;
            if (foe.snacked) { Say($"已经喂过{foe.mon.name}零食了"); return; }
            bool show = !snackPanel.gameObject.activeSelf;
            snackPanel.gameObject.SetActive(show);
            if (!show) return;
            foreach (Transform ch in snackPanel) Destroy(ch.gameObject);
            var foods = g.b.inventory.Where(st => st.count > 0 && PetCare.IsPetFood(st.id))
                .OrderByDescending(st => PetMath.BaitMultiplier(foe.mon.species, st.id)).Take(4).ToList();
            if (foods.Count == 0) { snackPanel.gameObject.SetActive(false); Say("背包里没有可喂的零食"); return; }
            float w = 156, gap = 10, x0 = 16;
            for (int i = 0; i < foods.Count; i++)
            {
                var st = foods[i]; var def = GameData.Item(st.id);
                bool fav = PetMath.BaitMultiplier(foe.mon.species, st.id) >= 1.49;
                string label = $"{(fav ? "★" : "")}{def?.name ?? st.id}×{st.count}";
                var btn = Button(snackPanel, label, fav ? Yellow : Cream, WoodDark, FsMin, () => UseSnack(st.id));
                btn.LowL(x0 + i * (w + gap), 14, w, 82);
            }
        }

        void UseSnack(string itemId)
        {
            snackPanel.gameObject.SetActive(false);
            if (phase != "aim" || g == null) return;
            var foe = CurrentFoe();
            int idx = targetIdx;
            var res = Gale.FeedSnack(g, foe, itemId);
            if (!res.ok)
            {
                Say(res.reason == "already" ? $"已经喂过{foe.mon.name}零食了" : "背包里没有这种零食");
                return;
            }
            var fv = foeViews[Mathf.Clamp(idx, 0, foeViews.Count - 1)];
            // 12-12 (QQ, Antigravity round 8 #8): 爱心从吃到零食的模型头顶飞出。
            var top = fv.Head + Vector3.up * .2f;
            GaleArena.Act(fv, "eat"); GameAudio.Play("eat");
            SendHeart(top, foe.calm);
            PropFx.Bits(top, "heart", new Color(1, .49f, .60f), new Color(1, .79f, .82f), res.fav ? 6 : 3, .6f, -.03f, .14f, .8f, .14f);
            // 12-12 (QQ, Antigravity round 8 #8): 喂食飘字也沿头顶外侧上浮。
            ShowPetText(fv, .2f + .25f, res.fav ? $"最爱！安心 +{res.calm}" : $"安心 +{res.calm}", res.fav ? Yellow : new Color(1, .52f, .64f), 4.2f);
            if (foe.Calm) { PropFx.Bits(top, "star", PropFx.Gold, PropFx.Cream, 5, .85f, .1f, .14f, .8f, .18f); GameAudio.Play("sparkle"); }
            Say(res.fav ? $"{foe.mon.name}超爱这份零食（捕获后初始好感 20）！" : $"喂了{foe.mon.name}一点零食，它更安心了");
            Refresh();
            if (Gale.AllCalm(g)) BeginCircle();
        }

        void UseVineNet()
        {
            if (phase != "aim" || g == null) return;
            snackPanel.gameObject.SetActive(false);
            var foe = CurrentFoe();
            if (foe.calm < Gale.CalmFriendly) { Say($"需要安心 {Gale.CalmFriendly} 以上才能扔藤网"); return; }
            if (!Gale.ThrowVineNet(g, foe)) { Say("背包里没有藤编网了"); Refresh(); return; }
            var fv = foeViews[Mathf.Clamp(targetIdx, 0, foeViews.Count - 1)];
            StartCoroutine(NetClose(fv, foe));
        }

        void DoQuickCalm()
        {
            if (phase != "aim" || g == null) return;
            snackPanel.gameObject.SetActive(false);
            if (!Gale.QuickCalm(g)) return;
            for (int i = 0; i < g.foes.Count && i < foeViews.Count; i++)
                if (!g.foes[i].fled)
                {
                    // 12-12 (QQ, Antigravity round 8 #8): 每只宠物的星星与飘字都从自己的模型取位。
                    var top = foeViews[i].Head + Vector3.up * .25f;
                    PropFx.Bits(top, "star", PropFx.Gold, PropFx.Cream, 14, 1.2f, .2f, .1f, .9f, .2f);
                    ShowPetText(foeViews[i], .25f, "安心 +满", Yellow, 4f);
                }
            Refresh();
            BeginCircle();
        }

        // ---------- every frame ----------
        void Update()
        {
            if (g == null || !arena) return;
            for (int i = 0; i < g.foes.Count && i < foeViews.Count; i++)
            {
                var foe = g.foes[i]; var fv = foeViews[i];
                if (foe.fled || !fv.holder.gameObject.activeSelf)
                {
                    arena.HideCalmRing(fv); arena.CircleHint(fv, false);
                    continue;
                }
                if (phase == "intro") { arena.HideCalmRing(fv); continue; }
                if (phase != "moving") fv.revealedCalm = foe.calm;
                arena.CalmRing(fv, fv.revealedCalm);
                arena.CircleHint(fv, phase == "circle" && foe.Calm);
                if (phase is "aim" or "circle") GaleArena.Face(fv, g.team[Gale.NearestPet(g, foe.body.p)].p - foe.body.p);
            }
            if (phase == "aim") AimInput();
            else if (phase == "rail") RailInput();
            else if (phase == "circle") CircleInput();
            if (phase is "aim" or "circle")
            {
                var lookTarget = CurrentFoe()?.body.p ?? g.Foe.body.p;
                for (int i = 0; i < teamViews.Count; i++)
                {
                    if (g.team[i].r <= 0) continue;
                    GaleArena.Rest(teamViews[i]);
                    GaleArena.Face(teamViews[i], i == g.b.me.active && phase == "aim" && dragging && aimOk ? aimDir : lookTarget - g.team[i].p);
                }
            }
        }

        static bool OverButton(Vector2 p) => OrbitCamera.OverUi != null && OrbitCamera.OverUi(p);

        void AimInput()
        {
            var ptr = UnityEngine.InputSystem.Pointer.current; if (ptr == null) return;
            var pos = ptr.position.ReadValue();
            if (!dragging && ptr.press.wasPressedThisFrame && !OverButton(pos)) { dragging = true; anchor = pos; aimOk = false; snackPanel.gameObject.SetActive(false); }
            if (!dragging) return;
            var pull = anchor - pos;   // pull back from where you pressed; pull back near origin to cancel
            float cancelDist = Screen.height * .055f;
            if (pull.magnitude >= cancelDist) Aim(ScreenToField(pull), Mathf.Clamp01(pull.magnitude / (Screen.height * .26f)));
            else { aimOk = false; arena.HideAim(); }
            if (ptr.press.wasReleasedThisFrame || !ptr.press.isPressed)
            {
                dragging = false;
                if (aimOk) Fire(aimDir, aimPower); else arena.HideAim();
            }
        }

        // a direction on the screen → the same direction on the arena floor, through the camera's perspective
        GV ScreenToField(Vector2 screenDir)
        {
            Vector2 at = cam.WorldToScreenPoint(meView.holder.position);
            var to = at + screenDir.normalized * Screen.height * .12f;
            return FieldPoint(to, out var p) ? (p - g.me.p).Norm : new GV(screenDir.x, screenDir.y).Norm;
        }

        bool FieldPoint(Vector2 screen, out GV point)
        {
            var plane = new Plane(Vector3.up, arena.transform.position);
            var ray = cam.ScreenPointToRay(screen);
            if (plane.Raycast(ray, out var d)) { point = arena.F(ray.GetPoint(d)); return true; }
            point = default; return false;
        }

        void ToggleRail()
        {
            if (g == null || g.b.over != null || (phase != "aim" && phase != "rail") || g.bond != Gale.BondMax) return;
            phase = phase == "rail" ? "aim" : "rail";
            dragging = aimOk = false; stroke.Clear(); arena.HideAim();
            Say(phase == "rail" ? "从伙伴脚下开始画" : TipLine()); Refresh();
        }

        void RailInput()
        {
            var ptr = UnityEngine.InputSystem.Pointer.current; if (ptr == null) return;
            var pos = ptr.position.ReadValue();
            bool released = ptr.press.wasReleasedThisFrame || !ptr.press.isPressed;
            if (!dragging && ptr.press.wasPressedThisFrame && !OverButton(pos))
            {
                if (!FieldPoint(pos, out var start) || !Gale.RailStart(g, start)) { Say("从伙伴脚下开始画"); return; }
                dragging = true; railCapped = false; stroke.Clear(); stroke.Add(start);
            }
            if (!dragging) return;
            if (!railCapped && FieldPoint(pos, out var p))
            {
                float dist = (p - stroke[stroke.Count - 1]).Len;
                if (dist >= Gale.RailSpeed * Gale.Dt || (released && stroke.Count > 1 && dist > 0))
                {
                    stroke.Add(p); railCapped = Gale.TraceRail(g, stroke, railPath);
                    arena.ShowRail(railPath);
                }
            }
            if (!released) return;
            dragging = false; arena.HideAim();
            RememberCalm();
            var shot = Gale.RideRail(g, stroke);
            if (shot == null) { Say("从伙伴脚下开始画"); return; }
            phase = "moving"; Refresh();
            StartCoroutine(MyShot(shot));
        }

        // public so the tests can aim without a finger
        public void Aim(GV dir, float power)
        {
            if (phase != "aim") return;
            dir = dir.Norm;
            var wind = g.field.wind;
            // audit #23: the drawn path stays valid while the aim, wind and turn stay the same.
            if (aimOk && aimPower == power && aimDir.x == dir.x && aimDir.y == dir.y &&
                previewTurn == g.turn && previewWind.x == wind.x && previewWind.y == wind.y) return;
            aimDir = dir; aimPower = power; aimOk = true; previewWind = wind; previewTurn = g.turn;
            var shot = Gale.Preview(g, aimDir, power);
            arena.ShowAim(g, shot, teamViews, foeViews, arena.W(g.me.p - aimDir * (.55f + power * 1.25f)));
        }

        public void Fire(GV dir, float power)
        {
            if (phase != "aim" || g.b.over != null) return;
            arena.HideAim(); aimOk = false; phase = "moving";
            RememberCalm();
            var shot = Gale.Shoot(g, dir, power);
            if (shot == null) { phase = "aim"; return; }
            Refresh();
            StartCoroutine(MyShot(shot));
        }

        void RememberCalm()
        {
            for (int i = 0; i < foeViews.Count; i++) foeViews[i].revealedCalm = g.foes[i].calm;
        }

        void ClearOrbViews()
        {
            foreach (var v in orbViews.Values) if (v) Destroy(v.gameObject);
            orbViews.Clear();
        }

        // 12-04 (WP-2C): the rules already know the ending; reveal new light only after replay.
        void SyncOrbs()
        {
            foreach (var orb in orbViews.Keys.ToArray()) if (!g.orbs.Contains(orb)) RemoveOrb(orb);
            foreach (var orb in g.orbs)
            {
                if (orbViews.ContainsKey(orb)) continue;
                var at = arena.W(orb.p, .55f);
                var v = PropFx.Piece(arena.transform, "orb", arena.transform.InverseTransformPoint(at),
                    Vector3.one * .3f, new Color(1, .93f, .62f), PrimitiveType.Sphere).transform;
                orbViews.Add(orb, v);
                PropFx.Bits(at, "star", PropFx.Gold, PropFx.Cream, 5, .7f, .1f, .08f, .6f);
                StartCoroutine(FloatOrb(v));
            }
        }

        IEnumerator FloatOrb(Transform v)
        {
            var rest = v.localPosition; var size = v.localScale; float star = 1;
            for (float t = 0; v; t += Time.deltaTime)
            {
                v.localScale = size * Mathf.Clamp01(t / .25f);
                v.localPosition = rest + Vector3.up * (.06f * Mathf.Sin(t * Mathf.PI * 4));
                if (t >= star)
                {
                    PropFx.Bits(v.position, "star", PropFx.Gold, PropFx.Cream, 2, .4f, .08f, .06f, .5f);
                    star = t + 1;
                }
                yield return null;
            }
        }

        Vector3 RemoveOrb(GaleOrb orb)
        {
            var at = arena.W(orb.p, .55f);
            if (orbViews.TryGetValue(orb, out var v))
            {
                orbViews.Remove(orb);
                if (v) { at = v.position; Destroy(v.gameObject); }
            }
            return at;
        }

        void BurstOrb(GaleOrbTake take, GaleArena.PetView pet)
        {
            var at = RemoveOrb(take.orb); usedOrb = true;
            PropFx.Bits(at, "star", PropFx.Gold, PropFx.Cream, 14, 1.2f, .2f, .1f, .8f, .12f);
            GameAudio.Pickup();
            // 12-12 (QQ, Antigravity round 8 #8): 拾取恢复量从拾取者头顶外侧升起。
            if (take.heal > 0) ShowPetText(pet, .3f, $"活力 +{take.heal}", Grass, 3.4f);
        }

        // ---------- playing a shot back ----------
        IEnumerator MyShot(GaleShot shot)
        {
            GameAudio.Play("swish");
            if (shot.path.Count > 1)
            {
                var launch = shot.path[Mathf.Min(3, shot.path.Count - 1)] - shot.path[0];
                arena.LaunchFx(meView, launch);
                GaleArena.Bump(meView, arena.Dir(launch), .30f);   // 12-06 (QB-3): crouches into the kick, then springs out
            }
            yield return Replay(shot, meView, foeViews, true);
            SyncOrbs();
            while (flyingHearts.Exists(heart => heart.gameObject.activeSelf)) yield return null;
            FocusFirstActive();
            Refresh();
            if (g.Boss && shot.hits.Any(h => h.blocked || (h.kind == "fogbreak" && arena.FogCount == 0)))
                yield return new WaitForSecondsRealtime(1.6f);
            else if (!g.Boss && !sawOrb && orbViews.Count > 0)
            {
                sawOrb = true; Say("撞石头留下了光点：穿过它，下一下更安心，还能回点活力");
                yield return new WaitForSeconds(1.6f);   // 12-04 (WP-2C): keep the first hint readable even at 2×.
            }
            if (g.b.over != null) { End(); yield break; }
            if (Gale.AllCalm(g)) { BeginCircle(); yield break; }
            yield return WildTurn();
        }

        IEnumerator Replay(GaleShot shot, GaleArena.PetView mover, List<GaleArena.PetView> others, bool mine)
        {
            float t = 0, hold = 0, nextStar = 0; int next = 0, nextTake = 0; int n = shot.path.Count;
            arena.Trail(mover, true, mine ? new Color(.86f, 1, .95f) : new Color(1, .86f, .72f));   // 12-06 (GaleFx)
            // 12-04 (WP-2C): one fast frame can cross both a pickup and the bump it helps.
            var takes = mine && shot.orbsTaken.Count > 0 ? shot.orbsTaken.OrderBy(o => o.t).ToArray() : Array.Empty<GaleOrbTake>();
            void TakesThrough(float until)
            {
                while (nextTake < takes.Length && takes[nextTake].t <= until)
                {
                    var take = takes[nextTake++]; BurstOrb(take, take.by < 0 ? mover : teamViews[take.by]);
                }
            }
            while (true)
            {
                float dt = Time.deltaTime * Speed;
                if (hold > 0) { hold -= dt; yield return null; continue; }
                t += dt;
                int i = Mathf.Min(n - 1, (int)(t / Gale.Dt)); int j = Mathf.Max(0, i - 2);
                var v = (shot.path[i] - shot.path[j]) * (1f / Mathf.Max(Gale.Dt, (i - j) * Gale.Dt));
                arena.Move(mover, shot.path[i], v.Len, v);
                void Slide(GaleArena.PetView pet, List<GV> path, bool partner)
                {
                    if (pet == null || pet == mover || !pet.holder.gameObject.activeSelf) return;
                    var ov = (path[i] - path[j]) * (1f / Mathf.Max(Gale.Dt, (i - j) * Gale.Dt));
                    arena.Move(pet, path[i], ov.Len, partner ? ov : ov.Len > .3f ? -ov : new GV(0, 0));
                }
                for (int k = 0; k < others.Count; k++) Slide(others[k], shot.others[k], false);
                for (int k = 0; k < shot.partners.Count; k++) Slide(teamViews[k], shot.partners[k], true);
                if (shot.litAt != null && t >= nextStar)
                {
                    for (int k = 0; k < shot.litAt.Length; k++)
                        if (shot.litAt[k] >= 0 && shot.litAt[k] <= t && (shot.partners[k][i] - shot.partners[k][j]).Len2 > .00001f)
                            arena.LitTrail(teamViews[k]);
                    nextStar = t + .16f;
                }
                while (next < shot.hits.Count && shot.hits[next].t <= t)
                {
                    var h = shot.hits[next++];
                    TakesThrough(h.t); hold = Mathf.Max(hold, Hit(h, mover, others, mine));
                }
                TakesThrough(t);
                // 12-12 (QR, review round 9): Resolve this replay sample and any new flash before a capture can see the moved holders.
                arena.PlacePets(cam);
                if (i >= n - 1 && next == shot.hits.Count && nextTake == takes.Length) break;
                yield return null;
            }
            arena.Trail(mover, false, Color.white);
            GaleArena.Rest(mover); foreach (var o in others) if (o != null && o.holder.gameObject.activeSelf) GaleArena.Rest(o);
            if (mine) foreach (var v in teamViews) if (v != null && v != mover && v.holder.gameObject.activeSelf) GaleArena.Rest(v);
            if (!shot.hits.Exists(h => h.kind is "body" or "mate" or "fog" or "fogbreak") && shot.orbsTaken.Count == 0)
            {
                PropFx.Bits(arena.W(shot.end, .11f), "leaf", PropFx.Green, new Color(.8f, .77f, .48f), 3, .54f, .18f, .12f, .46f);
                GaleFx.Ring(arena.W(shot.end, .05f), new Color(1, 1, 1, .42f), .12f, .62f, .32f);   // 12-06: it skids to a stop
            }
        }

        // effects of one contact; returns a short hit-stop
        float Hit(GaleHit h, GaleArena.PetView mover, List<GaleArena.PetView> others, bool mine)
        {
            var hitter = h.by >= 0 ? teamViews[h.by] : mover;
            // 12-06 (QB-3, owner: "软绵绵的回弹 弹性足"): every contact squashes the body along the contact and lets it
            // ring back, harder the faster it came in; QB-4: fast bounces twirl, a charge leaves my pet dizzy
            var along = arena.Dir(h.normal);
            float hard = Mathf.Clamp01(h.speed / 6f);
            if (h.kind == "fogbreak")
            {
                arena.BreakFog(h.fog);
                var puff = arena.W(h.fog.p, .55f);
                GaleFx.Ring(arena.W(h.fog.p, .06f), new Color(1, .95f, .75f, .8f), .3f, 1.6f, .5f); GaleFx.Shake(.06f, .2f);   // 建议
                PropFx.Bits(puff, "star", Color.white, PropFx.Gold, 7, .95f, .05f, .14f, .65f);
                FloatText.Show(puff + Vector3.up * .4f, "雾散了！", Yellow, 4f); GameAudio.Play("sparkle", .55f);
                if (arena.FogCount == 0) { arena.SetWind(g.field.wind); Say("雾散了，风在帮你"); }
                Refresh(); return .04f;
            }
            if (h.kind == "fog")
            {
                usedBank = true;
                GaleArena.Bump(hitter, along, .08f);
                PropFx.Bits(arena.W(h.at, .35f), "mist", Color.white, PropFx.Cream, 3, .45f, 0, .22f, .45f);
                GameAudio.Play("hit_weak", .4f); return 0;
            }
            if (h.kind == "mate")
            {
                var mate = teamViews[h.index];
                GaleArena.Bump(hitter, along, .14f + .12f * hard);
                GaleArena.Bump(mate, along, .22f, .28f); GaleArena.Twirl(mate);   // the partner pops up and spins: 连携!
                // 12-12 (QR, review round 9): Anchor the relay flash between the two participating models.
                arena.WindHit(hitter, mate);
                var at = mate.Head + Vector3.up * .2f;
                var link = ShowPetText(mate, .2f, "连携！", new Color(.79f, 1, .91f), 3.8f);
                link.GetComponent<TextMeshPro>().outlineColor = new Color32(36, 69, 65, 255);
                GameAudio.Play("happy", .45f);
                PropFx.Bits(at, "star", PropFx.Gold, PropFx.Cream, 4, .65f, .1f, .08f, .6f);
                GaleFx.Ring(mate.holder.position + Vector3.up * .05f, new Color(.72f, 1, .88f, .75f), .15f, .9f, .36f);   // 12-06
                return 0;
            }
            if (h.kind != "body")
            {
                if (mine) usedBank = true;
                // 12-06 (GaleFx): a bounce off a rock or the rim used to show nothing; now a ring, a fan of sparks
                // off the surface and a kick that grows with the speed of the contact
                if (h.kind is "rock" or "rim")
                {
                    float k = hard;
                    GaleArena.Bump(hitter, along, .10f + .22f * k, .04f + .10f * k);
                    if (h.speed >= 4f) GaleArena.Twirl(hitter);                       // 建议: a hard bank spins it round
                    if (h.kind == "rock") arena.KnockRock(h.index, .03f + .05f * k);
                    GaleFx.Ring(arena.W(h.at, .05f), new Color(1, 1, 1, .6f), .08f, .42f + .32f * k, .28f);   // 建议
                    GaleFx.Sparks(arena.W(h.at, .25f), arena.Dir(h.normal), PropFx.Cream, Color.white, 3 + (int)(5 * k), 1.3f + 1.7f * k);
                    GaleFx.Shake(.015f + .03f * k, .12f);
                    GameAudio.Play("hit_weak", .22f + .2f * k);
                    return .025f * k;
                }
                return 0;
            }
            var other = others[h.index];
            GaleArena.Bump(hitter, along, .16f + .16f * hard);
            GaleArena.Bump(other, along, .18f + .16f * hard, .05f + .08f * hard);
            if (h.blocked) { if (other.boss) arena.Soothe(other, Speed); Say("浓雾挡住了，先驱散它"); GameAudio.Play("hit_weak", .5f); return .04f; }
            // 12-12 (QR, review round 9): The partner may land this hit instead of the launching pet.
            arena.WindHit(hitter, other);
            if (mine)
            {
                // 12-12 (QQ, Antigravity round 8 #8): 让安心反馈对准被撞宠物的可见头顶。
                var top = other.Head + Vector3.up * .1f;
                if (h.calm > 0)
                {
                    targetIdx = h.index;
                    int gained = Mathf.Min(h.calm, Gale.CalmMax - other.revealedCalm);
                    other.revealedCalm += gained;
                    arena.Soothe(other, Speed);
                    if (h.calmed) { GaleArena.Bump(other, Vector3.zero, -.12f, .32f); GaleArena.Twirl(other); }   // a happy hop and spin
                    SendHeart(top, other.revealedCalm);
                    // 12-06 (GaleFx): the gentle bump lands with a warm ring and sparks; a calming one hits harder
                    GaleFx.Ring(arena.W(h.at, .05f), new Color(1, .86f, .55f, .8f), .15f, h.calmed ? 1.5f : 1.0f, h.calmed ? .5f : .38f);
                    GaleFx.Sparks(arena.W(h.at, .3f), arena.Dir(h.normal), PropFx.Gold, new Color(1, .8f, .86f), h.calmed ? 10 : 6, 2.2f);
                    GaleFx.Shake(h.calmed ? .09f : .05f, h.calmed ? .24f : .16f);   // 建议
                    PropFx.Bits(top, "heart", new Color(1, .51f, .64f), new Color(1, .82f, .84f), 3, .65f, -.04f, .22f, .85f, .16f);
                    PropFx.Bits(top, "star", PropFx.Gold, PropFx.Cream, h.calmed ? 6 : 3, .83f, -.04f, .15f, .72f, .18f);
                    // 12-12 (QQ, Antigravity round 8 #8): 安心数字向屏幕外侧上浮，给脸留空。
                    ShowPetText(other, .1f, $"安心 +{gained}", new Color(1, .68f, .74f), 3.2f);
                    // Keep the animal's face clear; optional arithmetic fits on the existing hint strip.
                    var notes = new List<string>();
                    if (h.combo) { notes.Add($"连携 ×{Gale.ComboBonus:0.00}"); usedCombo = true; }
                    if (h.rail) notes.Add($"风轨 ×{Gale.RailBonus:0.0}");
                    if (h.eff != 1) notes.Add($"{(h.eff > 1 ? "克制" : "微弱")} ×{h.eff:0.00}");
                    if (h.banks > 0) { notes.Add($"反弹 ×{1 + Gale.BankBonus * Mathf.Min(h.banks, Gale.BankCap):0.0}"); usedBank = true; }
                    if (h.downwind) { notes.Add($"顺风 ×{Gale.DownwindBonus:0.0}"); usedWind = true; }
                    if (h.orb > 0) notes.Add($"光点 +{h.orb}");
                    Say(string.Join("　", notes));
                    // 12-12 (QQ, Antigravity round 8 #8): 技能回血飘字跟随出手的宠物。
                    if (h.heal > 0) ShowPetText(hitter, .3f, $"{h.skillNote} +{h.heal}", Grass, 3.4f);
                    GameAudio.Play("happy", .55f);
                    if (h.calmed || h.eff > 1.05f) GameAudio.Play("sparkle", .55f);
                    Refresh();
                    return h.calmed ? .1f : .07f;   // 建议: a calming hit holds a beat longer
                }
                if (other.reaction == null) GaleArena.Act(other, "happy");
                GaleFx.Ring(arena.W(h.at, .05f), new Color(1, 1, 1, .5f), .1f, .6f, .3f);
                return 0;
            }
            // a wild pet's charge reached my pet
            GaleArena.Act(other, "hit"); GameAudio.Play("hit");
            GaleArena.Dizzy(other, h.bondSaved ? 1.6f : .6f + .7f * hard);   // 建议: seconds of woozy sway
            // 12-12 (QQ, Antigravity round 8 #8): 受击星星和飘字落在同一只可见宠物上。
            PropFx.Bits(other.Head + Vector3.up * .12f, "star", PropFx.Gold, PropFx.Cream, 4, .45f, -.02f, .11f, .9f, .22f);
            GaleFx.Ring(arena.W(h.at, .05f), new Color(1, .64f, .52f, .7f), .15f, 1.1f, .4f);   // 12-06 (GaleFx)
            GaleFx.Sparks(arena.W(h.at, .3f), arena.Dir(h.normal), new Color(1, .7f, .55f), Color.white, 7, 2f);
            GaleFx.Shake(.08f, .22f);
            // 12-12 (QQ, Antigravity round 8 #8): 挡下冲撞和损失活力的提示都避开脸。
            if (h.bondSaved) ShowPetText(other, .25f, "羁绊撑住了！", Yellow, 3.6f);
            else if (h.vigor > 0) ShowPetText(other, .2f, $"活力 -{h.vigor}", new Color(1, .62f, .5f), 3.2f);
            Refresh();
            return .06f;
        }

        // 12-12 (QQ, Antigravity round 8 #8): 在原起点上再抬高身高的 35%，向屏幕外侧让出身高的 18% 建议
        FloatText ShowPetText(GaleArena.PetView pet, float headroom, string words, Color color, float size)
        {
            var head = pet.Head;
            var outward = cam ? cam.transform.right : arena.transform.right;
            float screenX = cam ? cam.WorldToViewportPoint(head).x : .5f;
            if (screenX < .5f || (screenX == .5f && !pet.foe)) outward = -outward;
            float clearance = headroom + pet.height * .35f;
            var start = head + Vector3.up * clearance + outward * (pet.height * .18f);
            var label = FloatText.Show(start, words, color, size);
            label.transform.SetParent(arena.transform, true);
            // 12-12 (QQ review): the drift runs inside FloatText's own Update (its Adjust hook), not in a LateUpdate after it:
            // FloatText resets its position every Update, and anything rendered between the two (test captures) missed the drift
            var drift = new PetTextDrift { pet = pet, eye = cam, clearance = clearance, outward = outward, startY = label.transform.position.y };
            label.Adjust = drift.Apply;
            label.transform.position = drift.Apply(label.transform.position);
            return label;
        }

        // 12-12 (QQ, Antigravity round 8 #8): 在原飘字上升后叠加向外漂移 建议
        sealed class PetTextDrift
        {
            internal GaleArena.PetView pet;
            internal Camera eye;
            internal Vector3 outward;
            internal float startY, clearance;
            float highestY = float.NegativeInfinity;
            const float TopLimit = .78f;   // the label's pivot, so its glyphs (~.05 above it) stay under the top HUD row 建议

            internal Vector3 Apply(Vector3 at)
            {
                float rise = Mathf.Max(0, at.y - startY);
                at += outward * rise;
                // 12-12 (QQ, Antigravity round 8 #8): 宠物跃起或向远处滑时只补屏幕高度，文字仍朝原外侧漂。
                if (eye)
                {
                    var screen = eye.WorldToViewportPoint(at);
                    highestY = Mathf.Max(highestY, screen.y);
                    if (pet.jelly && pet.holder.gameObject.activeInHierarchy)
                        highestY = Mathf.Max(highestY, eye.WorldToViewportPoint(pet.Head + Vector3.up * clearance).y);
                    if (screen.y < highestY) { screen.y = highestY; at = eye.ViewportToWorldPoint(screen); }
                    // 12-12 (QQ review): a pet near the top of the frame pushed its text under the wind / tailwind capsules. Above
                    // TopLimit the text stops rising and slides outward instead, so it clears both the face and the HUD 建议
                    if (screen.y > TopLimit)
                    {
                        float side = Vector3.Dot(outward, eye.transform.right) >= 0 ? 1 : -1;
                        screen.x += side * (screen.y - TopLimit); screen.y = TopLimit;
                        at = eye.ViewportToWorldPoint(screen);
                    }
                }
                return at;
            }
        }

        void SendHeart(Vector3 at, int calm)
        {
            var canvas = feedbackLayer.GetComponentInParent<Canvas>().rootCanvas;
            var uiCam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(feedbackLayer, cam.WorldToScreenPoint(at), uiCam, out var from)) return;
            var heart = flyingHearts.Find(h => !h.gameObject.activeSelf);
            if (!heart)
            {
                heart = KitImage(feedbackLayer, "heart", 34); heart.name = "calm heart";
                heart.raycastTarget = false; heart.Middle(0, 0, 34, 34); flyingHearts.Add(heart);
            }
            var bar = calmBar.root;
            Vector2 end = feedbackLayer.InverseTransformPoint(bar.TransformPoint(new Vector3(
                Mathf.Lerp(bar.rect.xMin, bar.rect.xMax, calm / (float)Gale.CalmMax), bar.rect.center.y)));
            heart.gameObject.SetActive(true); StartCoroutine(FlyHeart(heart, from, end, targetIdx));
        }

        IEnumerator FlyHeart(Image heart, Vector2 from, Vector2 to, int foeIndex)
        {
            for (float t = 0; t < 1; t += Time.deltaTime * Speed / .68f)
            {
                float k = Mathf.SmoothStep(0, 1, t);
                heart.rectTransform.anchoredPosition = Vector2.Lerp(from, to, k) + Vector2.up * (Mathf.Sin(Mathf.PI * k) * 65);
                heart.rectTransform.localScale = Vector3.one * Mathf.Lerp(1, .58f, k);
                yield return null;
            }
            heart.gameObject.SetActive(false);
            if (phase == "aim" && targetIdx == foeIndex && g.foes[foeIndex].Calm) { FocusFirstActive(); Refresh(); }
        }

        // ---------- the wild pet's turn ----------
        IEnumerator WildTurn()
        {
            phase = "wild";
            yield return Wait(.35f);
            var acts = Gale.WildActs(g);
            foreach (var a in acts)
            {
                int idx = Mathf.Max(0, g.foes.IndexOf(a.foe));
                var fv = foeViews[Mathf.Clamp(idx, 0, foeViews.Count - 1)];
                switch (a.act)
                {
                    case "sit" when g.Boss:
                        GaleArena.Act(fv, "attack");
                        yield return new WaitForSecondsRealtime(1.2f);
                        GaleArena.BackToMove(fv);
                        break;
                    case "charge":
                        Say($"野生{a.foe.mon.name}扑过来了！");
                        // 12-04 (WP-2C): a later charge may already have changed the active pet.
                        GaleArena.Face(fv, a.shot.others[a.target][0] - a.from, true); GaleArena.Act(fv, "attack");
                        yield return Wait(.35f);
                        GaleArena.BackToMove(fv);
                        yield return Replay(a.shot, fv, teamViews, false);
                        break;
                    case "hop":
                        Say($"{a.foe.mon.name}有点害怕，跳开了");
                        yield return Hop(fv, a.from, a.to);
                        break;
                    case "run":
                        Say($"{a.foe.mon.name}吓跑了……下次悄悄靠近试试");
                        arena.HideCalmRing(fv);
                        yield return HopOff(fv, a.from, (a.from - arena.F(teamViews[a.target].holder.position)).Norm);
                        break;
                    case "wait":
                        // 12-12 (QQ, Antigravity round 8 #8): 等待动作的音符也从脸旁移开。
                        ShowPetText(fv, .3f, "♪", new Color(1, .75f, .8f), 4f);
                        GaleArena.Act(fv, "eat");
                        Say($"{a.foe.mon.name}好像不那么怕你了");
                        yield return Wait(.6f);
                        GaleArena.BackToMove(fv);
                        break;
                }
                if (a.tired)
                {
                    var tired = teamViews[a.target];
                    GaleArena.Act(tired, "faint");
                    Say(a.swapped ? $"伙伴玩累了，接下来看{a.swapName}的" : $"{g.b.me.mons[a.target].name}玩累了，休息一下");
                    yield return Wait(.6f);
                    tired.holder.gameObject.SetActive(false);
                    if (a.swapped) GameAudio.Play("send");
                }
            }
            FocusFirstActive();
            Refresh();
            if (g.b.over != null) { if (g.b.over == "lose") Say("伙伴们都玩累了"); End(); yield break; }
            if (Gale.AllCalm(g)) { BeginCircle(); yield break; }
            arena.SetWind(g.field.wind); PointWindArrow();
            yield return Wait(.25f);
            phase = "aim";
            Refresh();
            // 12-05 (WP-2C): wait for the button so the wild turn cannot overwrite the first full-gauge hint.
            if (!sawFullBond && g.bond == Gale.BondMax) { sawFullBond = true; Say("羁绊满了！点「风轨」，用手指画出伙伴的路线"); }
            else Say(TipLine());
        }

        string TipLine()
        {
            if (g.Boss) return g.fog.Count > 0 ? "穿过金色灯光或光点，再用发亮的伙伴撞散雾团" : "雾散了，风在帮你";
            if (g.turn >= 2 && !usedCombo && g.team.Any(p => p != g.me && p.r > 0))
                return "小窍门：撞一下队友，它会滑出去帮你撞野生宠物（连携 ×1.25）";
            if (g.note == "restless") return $"{g.Foe.mon.name}有点想逃了，快让它安心";
            if (g.turn >= 1 && !usedWind) return "小窍门：顺着风弹（看草往哪边倒），安心涨得多";
            if (g.turn >= 2 && !usedBank) return "小窍门：先撞石头或石边再撞它，反弹越多安心越多";
            if (g.orbs.Count > 0 && !usedOrb) return "小窍门：穿过石头边的光点，下一下更安心";
            if (g.Foe.temper == "bold" && g.Foe.calm < Gale.CalmFriendly) return $"好斗的{g.Foe.mon.name}会扑过来，小心活力";
            return "风向变了，看看草再弹";
        }

        IEnumerator Hop(GaleArena.PetView v, GV from, GV to)
        {
            GaleArena.Act(v, "happy");
            for (float t = 0; t < .5f; t += Time.deltaTime * Speed)
            {
                float k = t / .5f; var p = from + (to - from) * k;
                arena.Move(v, p, 3, to - from); v.holder.position += Vector3.up * (Mathf.Sin(k * Mathf.PI) * .55f);
                // 12-12 (QR, review round 9): Project at the actual hop height when the coroutine moves after Update.
                arena.PlacePets(cam);
                yield return null;
            }
            arena.Move(v, to, 0, to - from); GaleArena.Rest(v); GaleArena.BackToMove(v);
            GaleArena.Bump(v, Vector3.zero, .22f);   // 12-06 (QB-3): lands soft and squishes
        }

        IEnumerator HopOff(GaleArena.PetView v, GV from, GV dir)
        {
            var to = from + dir * 4;
            for (float t = 0; t < .8f; t += Time.deltaTime * Speed)
            {
                float k = t / .8f; arena.Move(v, from + (to - from) * k, 5, dir);
                v.holder.position += Vector3.up * (Mathf.Abs(Mathf.Sin(k * Mathf.PI * 2)) * .4f);
                v.holder.localScale = Vector3.one * (1 - k);
                // 12-12 (QR, review round 9): Refresh the shrinking silhouette before this frame is sampled.
                arena.PlacePets(cam);
                yield return null;
            }
            v.holder.gameObject.SetActive(false);
        }

        // ---------- calm: draw a circle round it ----------
        void BeginCircle()
        {
            phase = "circle"; aimOk = dragging = false; arena.HideAim();
            for (int i = 0; i < g.foes.Count && i < foeViews.Count; i++)
                if (!g.foes[i].fled && !g.Boss) GaleArena.Act(foeViews[i], "happy");
            letGoBtn.gameObject.SetActive(!g.Boss);
            Refresh();
            if (g.Boss) { Say("它安心了！用手指围着雾林之主画一个圈"); GameAudio.Play("sparkle"); return; }
            bool net = Gale.NetFor(g) != null;
            int calmCount = g.foes.Count(f => !f.fled && f.Calm);
            Say(net ? (calmCount > 1 ? "全部安心了！用手指画圈选一只带回家，或点「让它回去」" : $"{g.Foe.mon.name}安心了！用手指画个圈把它圈住，带它回家")
                : "没有捕宠网了：让它自己回家吧（网在「制作」里用草编）");
            GameAudio.Play("sparkle");
        }

        void CircleInput()
        {
            if (!g.Boss && Gale.NetFor(g) == null) return;
            var ptr = UnityEngine.InputSystem.Pointer.current; if (ptr == null) return;
            var pos = ptr.position.ReadValue();
            if (ptr.press.wasPressedThisFrame && !OverButton(pos)) { dragging = true; stroke.Clear(); ClearStroke(); }
            if (!dragging) return;
            if (stroke.Count == 0 || (stroke[stroke.Count - 1] - new GV(pos.x, pos.y)).Len > Screen.height * .012f) { stroke.Add(new GV(pos.x, pos.y)); StrokeDot(pos); }
            if (ptr.press.wasReleasedThisFrame || !ptr.press.isPressed)
            {
                dragging = false;
                if (!TryCircle(stroke)) { Say("再画圆一点，把它整个圈住"); ClearStroke(); }
            }
        }

        // public so the tests can draw the circle: screen points of a stroke
        public bool TryCircle(IList<GV> pts)
        {
            if (phase != "circle" || g.b.over != null) return false;
            for (int i = 0; i < g.foes.Count && i < foeViews.Count; i++)
            {
                var foe = g.foes[i]; if (foe.fled || !foe.Calm) continue;
                var fv = foeViews[i];
                Vector2 c = cam.WorldToScreenPoint(fv.holder.position + Vector3.up * fv.height * .45f);
                if (!Gale.CloseCircle(g, foe, pts, new GV(c.x, c.y), Screen.height * .045f)) continue;
                if (g.Boss)
                {
                    // 12-05 (WP-3B): closing the same gesture leaves the guardian at its lighthouse.
                    GameAudio.Play("happy"); End(); return true;
                }
                StartCoroutine(NetClose(fv, foe));
                return true;
            }
            return false;
        }

        // the screen points of a loop round the wild pet (tests; also a fallback for players who can't draw one)
        public List<GV> CircleAroundFoe()
        {
            int idx = g.foes.FindIndex(f => !f.fled && f.Calm);
            if (idx < 0) idx = Mathf.Clamp(targetIdx, 0, foeViews.Count - 1);
            var fv = foeViews[idx];
            Vector2 c = cam.WorldToScreenPoint(fv.holder.position + Vector3.up * fv.height * .45f);
            float r = Screen.height * .12f; var list = new List<GV>();
            for (int i = 0; i <= 40; i++) { float a = i / 40f * Mathf.PI * 2; list.Add(new GV(c.x + Mathf.Cos(a) * r, c.y + Mathf.Sin(a) * r * .8f)); }
            return list;
        }

        IEnumerator NetClose(GaleArena.PetView fv, GaleFoe foe)
        {
            phase = "done"; dragging = false; letGoBtn.gameObject.SetActive(false); fleeBtn.gameObject.SetActive(false);
            arena.HideAim();
            railBtn.gameObject.SetActive(false);
            snackBtn.gameObject.SetActive(false); netBtn.gameObject.SetActive(false); quickBtn.gameObject.SetActive(false);
            snackPanel.gameObject.SetActive(false);
            Say($"带{foe.mon.name}回家啦！"); GameAudio.Play("catch");
            arena.HideCalmRing(fv);
            foreach (var v in foeViews) arena.CircleHint(v, false);
            ClearStroke();
            var top = fv.holder.position + Vector3.up * fv.height * .5f;
            PropFx.Bits(top, "star", PropFx.Gold, PropFx.Cream, 22, 1.2f, .1f, .11f, 1f, .35f);
            var start = fv.holder.localScale;
            for (float t = 0; t < .55f; t += Time.deltaTime * Speed)
            { fv.holder.localScale = start * (1 - t / .55f); yield return null; }
            fv.holder.gameObject.SetActive(false);
            PropFx.Bits(top, "heart", new Color(1, .42f, .56f), new Color(1, .76f, .8f), 12, .9f, -.03f, .14f, 1.1f, .2f);
            phase = null; End(.8f);
        }

        // the finger's stroke, drawn as small dots on the HUD
        void StrokeDot(Vector2 screen)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(strokeLayer, screen, null, out var local)) return;
            var dot = strokeDots.FirstOrDefault(d => !d.gameObject.activeSelf);
            if (!dot) { dot = Panel(strokeLayer, "dot", new Color(1, .93f, .62f, .95f), FlatCircle, false); strokeDots.Add(dot); }
            dot.gameObject.SetActive(true); dot.rectTransform.Place(new Vector2(.5f, .5f), new Vector2(.5f, .5f), local, new Vector2(22, 22));
        }

        void ClearStroke() { foreach (var d in strokeDots) if (d) d.gameObject.SetActive(false); }
    }
}
