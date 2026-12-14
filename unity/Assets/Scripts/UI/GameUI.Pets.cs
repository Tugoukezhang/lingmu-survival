// The partner panel (伙伴) with three tabs — 照顾 (care, party, work), 技能 (skills and skill books) and 养成
// (evolution, stars, human form) — and the pet dex (图鉴).
// 3D pets stand on a painted meadow daisy-clover turf pad inside a storybook stage box.
using System;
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
    public partial class GameUI
    {
        string partyTab = "care";
        string pendingBook;
        string selectedDex;

        // panels show the v4 portraits everywhere (list rows, dex cells, celebrations, HUD party cards) so one screen never mixes
        // two painting styles; the older icons are the fallback
        // 12-13 (QW, owner feedback): 庆祝和日报优先显示完整形态。 建议
        static Sprite PetSprite(PetInstance p) => Portrait(p.species, p.evolved, p.form)
            ?? Resources.Load<Sprite>("Icons/Pets/pet_" + p.species + (p.form == "human" ? "_human" : p.evolved ? "_evo" : "")) ?? Resources.Load<Sprite>("Icons/Pets/pet_" + p.species);
        // 12-13 (QW, owner feedback): 图鉴格和剪影都按全身图比例展示。 建议
        static Sprite SpeciesSprite(string sp, bool evolved = false) => Portrait(sp, evolved)
            ?? (evolved ? Resources.Load<Sprite>($"Icons/Pets/pet_{sp}_evo") : null) ?? Resources.Load<Sprite>("Icons/Pets/pet_" + sp);
        // 12-13 (QW, owner feedback): 半身像只给圆形队伍头像槽使用。 建议
        static Sprite Bust(string sp, bool evolved = false, string form = null) =>
            Kit6("pet_" + sp + (form == "human" ? "_human" : evolved ? "_evo" : "")) ?? Portrait(sp, evolved, form);
        // 11-28 owner: the partner panel looked cheapest, the 3D model "在那个面板里非常突兀". Hand-painted portraits (Codex, in
        // the v4 UI style, checked against each pet's original art) stand large on the card instead; the 3D stage stays only
        // as a fallback for a pet without one.
        // 12-13 (QW, owner feedback): 选宠和结算与伙伴页使用相同全身资源。 建议
        internal static Sprite Portrait(string sp, bool evolved = false, string form = null) =>
            Resources.Load<Sprite>("UI/Portraits/portrait_" + sp + (form == "human" ? "_human" : evolved ? "_evo" : ""))   // the human form needs the evolution: check it first (audit #27)
            ?? Resources.Load<Sprite>("UI/Portraits/portrait_" + sp);

        // 12-13 (QU, review round 10): Give the full body its own meadow beside the tabs, including the live model fallback. 建议
        void PartyPortrait(RectTransform info, PetInstance pet, Color tint)
        {
            // 12-13 (QV, review round 11): Keep the meadow clear of the taller paper card and centre the wash behind the painting. 建议
            // 12-13 (QW, owner feedback): 收拢立绘和头部，保证草垫、属性和页签之间的留白。 建议
            var stage = Rect("portrait stage", info).TopL(0, 0, 42 * GridStep, 32 * GridStep);
            var well = Medal(stage, "well", 28 * GridStep, Color.Lerp(tint, Milk, .66f)).Middle(0, GridStep, 28 * GridStep, 28 * GridStep);
            KitImage(well, "orn_cloud", 108).TopL(-42, 46, 108, 80);
            KitImage(well, "orn_cloud", 90).TopR(-40, 120, 90, 66);
            // 12-13 (QV, review round 11): The turf and its shadow end on the same baseline. 建议
            // 12-13 (QW, owner feedback): 收拢立绘和头部，保证草垫、属性和页签之间的留白。 建议
            Panel(stage, "ground shadow", Hex("6B5140", .24f), SoftBlob, false).Middle(0, -13 * GridStep, 34 * GridStep, 4 * GridStep);
            var turf = KitGlyph(stage, "turf", FrameArt("pet_turf_pad"));
            turf.preserveAspect = false;
            // 12-13 (QW, owner feedback): 收拢立绘和头部，保证草垫、属性和页签之间的留白。 建议
            turf.Middle(0, -8 * GridStep, 34 * GridStep, 14 * GridStep);
            var portrait = Portrait(pet.species, pet.evolved, pet.form);
            if (portrait)
            {
                // 12-13 (QV, review round 11): Preserve the painting's aspect and foot pivot inside the shorter meadow. 建议
                Panel(stage, "portrait shadow", Hex("6b5a44", .22f), SoftBlob, false).Middle(0, -122, 244, 40);
                var feet = new Vector2(.5f, 0);
                // 12-13 (QW, owner feedback): 收拢立绘和头部，保证草垫、属性和页签之间的留白。 建议
                // 12-13 (QW, owner feedback): 保留呼吸动画的顶部余量。 建议
                Art(stage, portrait, feet, feet, new Vector2(0, GridStep), Vector2.one * (30 * GridStep)).gameObject.AddComponent<PortraitBreath>();
                return;
            }
            var model = PetStage.Create(stage, "pet3d"); model.Turnable = true;
            // 12-13 (QV, review round 11): Give the model fallback the same clearance. 建议
            model.Dock(.5f, 0, .5f, 0, 0, 14, 300, 300);
            if (model.Show(PetStage.KeyFor(pet.species, pet.evolved, pet.form), -22)) return;
            Destroy(model.gameObject);
            Art(stage, PetSprite(pet), Vector2.one * .5f, Vector2.one * .5f, Vector2.zero, Vector2.one * 310);
        }

        public void OpenParty(string tab, string uid = null)
        {
            partyTab = tab; pendingBook = null;
            if (uid != null) selectedPet = uid;
            Open("party");
        }

        // 12-12 (QR, review round 9): Use the same caption ink on partner, inventory and HUD panels. 建议
        static readonly Color Muted = UiKit.Muted;

        Image Art(RectTransform parent, Sprite sprite, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var img = Rect("art", parent).Place(anchor, pivot, pos, size).gameObject.AddComponent<Image>();
            img.sprite = sprite; img.preserveAspect = true; img.raycastTarget = false; img.enabled = sprite;
            return img;
        }

        RectTransform ScrollList(RectTransform parent, Vector2 pos, Vector2 size, float spacing = 10)
        {
            var view = Rect("list", parent); view.Place(new Vector2(0, 1), new Vector2(0, 1), pos, size); view.gameObject.AddComponent<RectMask2D>();
            var content = Rect("content", view); content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1); content.pivot = new Vector2(0.5f, 1); content.offsetMin = content.offsetMax = Vector2.zero;
            var vl = content.gameObject.AddComponent<VerticalLayoutGroup>(); vl.spacing = spacing; vl.childControlHeight = false; vl.childControlWidth = true; vl.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var sr = view.gameObject.AddComponent<ScrollRect>(); sr.content = content; sr.horizontal = false; sr.movementType = ScrollRect.MovementType.Clamped; sr.scrollSensitivity = 40;
            view.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0);
            // 12-13 (QW, owner feedback): 列表滚动渐隐沿用底纸颜色，避免近白色带盖在图标上。 建议
            ScrollFade.Add(sr, Milk);
            return content;
        }

        Button IconPill(RectTransform parent, string label, Sprite icon, Color bg, bool on, Action act, float width)
        {
            // 12-12 (QT, precision round): Keep a full-height target, mute disabled icons, and fit longer care verbs at body size or above. 建议
            bool main = on && Same(bg, Yellow);
            // 12-13 (QW, owner feedback): 收拢立绘和头部，保证草垫、属性和页签之间的留白。 建议
            var b = Button(parent, label, on ? bg : Cream, WoodDark, main ? FsHeading : FsBody, act);
            ((RectTransform)b.transform).sizeDelta = new Vector2(width, Target);
            if (icon)
            {
                var img = KitGlyph(b.transform, "icon", icon);
                img.Dock(0, .5f, 0, .5f, 15, 2, 52, 52);
                b.GetComponent<UiPress>().Icon(img);
            }
            var labelText = Single(b.GetComponentInChildren<TextMeshProUGUI>());
            // 12-13 (QW, owner feedback): 收拢立绘和头部，保证草垫、属性和页签之间的留白。 建议
            labelText.Pad(icon ? 7 * GridStep : GridStep, GridStep * .5f, GridStep, 0);
            return b;
        }

        // ---------- partners ----------
        void FillParty()
        {
            var s = session.S;
            // 12-13 (QW, owner feedback): 收拢立绘和头部，保证草垫、属性和页签之间的留白。 建议
            var b = NewBox("伙伴", new Vector2(174 * GridStep, 98 * GridStep));
            if (selectedPet == null || s.Pet(selectedPet) == null) { selectedPet = s.party.FirstOrDefault() ?? s.pets.FirstOrDefault()?.uid; pendingBook = null; }
            // 12-13 (QV, review round 11): Keep navigation neutral so the active page owns the honey key.
            // 12-13 (QW, owner feedback): 收拢立绘和头部，保证草垫、属性和页签之间的留白。 建议
            var dex = IconPill(b, $"图鉴 {Growth.DexCount(s)}/{GameData.Pets.Count}", Kit("hud_dex"), Cream, true, () => Open("dex"), 30 * GridStep);
            // 12-13 (QW, owner feedback): 左侧爪印已随飘带生成，撤掉原通栏的云饰。
            dex.TopR(14 * GridStep, GridStep, 30 * GridStep, 8 * GridStep);

            // 12-13 (QW, owner feedback): 收拢立绘和头部，保证草垫、属性和页签之间的留白。 建议
            const float inset = 3 * GridStep, rosterWidth = 45 * GridStep;
            var roster = SubPanel(b, "roster").TopL(inset, 12 * GridStep, rosterWidth, b.rect.height - 12 * GridStep - inset);
            Paper(roster, true, GridStep);
            var list = ScrollList(b, new Vector2(inset + 1.5f * GridStep, -13.5f * GridStep),
                new Vector2(rosterWidth - 3 * GridStep, roster.rect.height - 3 * GridStep), 2 * GridStep);
            void Header(string text)
            {
                // 12-12 (QT, precision round): A compact labelled tab anchors each group, including companions at home. 建议
                var h = Rect("header", list); h.sizeDelta = new Vector2(0, 56);
                // 12-13 (QW, owner feedback): 队伍分组签使用淡叶色。 建议
                Chip(h, text, LeafTint, 254, 52).Middle(0, 0, 254, 52);
                KitImage(h, "orn_sprout", 42).Middle(-164, 0, 42, 42);
                KitImage(h, "orn_sprout", 42).Middle(164, 0, 42, 42);
            }
            var party = s.party.Select(s.Pet).Where(p => p != null).ToList();
            var home = s.pets.Where(p => !s.party.Contains(p.uid)).ToList();
            Header($"队伍 {party.Count}/{SaveRules.PartyMax}");
            foreach (var p in party) PetRow(list, s, p);
            // 12-13 (QU, review round 10): A full team needs no recruitment hint. 建议
            if (party.Count < SaveRules.PartyMax) EmptyPartyRow(list, SaveRules.PartyMax - party.Count, home.Count > 0);
            if (home.Count > 0) { Header($"在家 {home.Count}"); foreach (var p in home) PetRow(list, s, p); }

            var pet = s.Pet(selectedPet);
            if (pet == null) return;
            var sp = GameData.Species(pet.species);
            // 12-13 (QV, review round 11): Use one gutter between the columns and the same bottom edge. 建议
            float infoX = rosterWidth + 2 * inset;
            // 12-13 (QW, owner feedback): 收拢立绘和头部，保证草垫、属性和页签之间的留白。 建议
            var info = Rect("info", b).TopL(infoX, 12 * GridStep, b.rect.width - infoX - inset, roster.rect.height);
            PartyPortrait(info, pet, ElementColor(sp.element));
            // 12-13 (QW, owner feedback): 收拢立绘和头部，保证草垫、属性和页签之间的留白。 建议
            const float px = 44 * GridStep;
            var name = Single(Label(info, $"{PetMath.DisplayName(pet)}  {SmallRun($"Lv.{pet.level}")}", FsTitle, WoodDark, true, TextAlignmentOptions.Left));
            name.TopL(px, GridStep, info.rect.width - px - 2 * GridStep, 6 * GridStep);
            KitImage(info, ElementBadge(sp.element), 46).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(px, -74), new Vector2(46, 46));
            // 12-12 (QR, review round 9): Match the starter's light element chip. 建议
            Chip(info, sp.element + "属性", Color.Lerp(ElementColor(sp.element), Milk, .56f), 112, 42).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(px + 54, -76), new Vector2(112, 42));
            var nat = GameData.Natures.TryGetValue(pet.nature ?? "gentle", out var nd) ? nd : null;
            // 12-12 (QT, precision round): Code temperament with the soft leaf swatch. 建议
            if (nat != null) Chip(info, nat.name, LeafTint, 96, 42).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(px + 178, -76), new Vector2(96, 42));
            Stars(info, pet.stars, 36).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(px + 290, -80), new Vector2(180, 36));
            if (pet.shiny) Chip(info, "异色", Hex("b9a0d0"), 80, 40).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(px + 484, -78), new Vector2(80, 40));
            bool max = pet.level >= PetMath.MaxLevel;
            // 12-13 (QW, owner feedback): 收拢立绘和头部，保证草垫、属性和页签之间的留白。 建议
            void BarRow(float y, string icon, string label, Color c, float frac, string text) =>
                StatRow(info, label, px, y, 44 * GridStep, 16 * GridStep, c, frac, text, icon);
            // 12-13 (QV, review round 11): Keep the two gauges clear of the raised selection without crowding the element row. 建议
            // 12-13 (QW, owner feedback): 收拢立绘和头部，保证草垫、属性和页签之间的留白。 建议
            BarRow(14 * GridStep, "sparkle", "经验", Sky, max ? 1 : pet.exp / (float)PetMath.ExpToNext(pet.level), max ? "满级" : $"{pet.exp}/{PetMath.ExpToNext(pet.level)}");
            BarRow(19 * GridStep, "heart", "好感", Red, pet.affection / 100f, $"{pet.affection}/100");


            // 12-13 (QW, owner feedback): 收拢立绘和头部，保证草垫、属性和页签之间的留白。 建议
            const float pad = 2 * GridStep;
            var tabBody = Panel(info, "tab body", Color.white, MilkCard, false).LowL(0, 0, info.rect.width, 43 * GridStep + 2 * pad);
            var tabs = new[] { ("care", "照顾", "heart"), ("skills", "技能", "sparkle"), ("growth", "养成", "orn_sprout") };
            for (int i = 0; i < tabs.Length; i++)
            {
                var (key, label, icon) = tabs[i];
                bool active = partyTab == key;
                // 12-13 (QW, owner feedback): 收拢立绘和头部，保证草垫、属性和页签之间的留白。 建议
                var face = Segment(info, "tab " + key, label, active,
                    () => { partyTab = key; pendingBook = null; Fill("party"); },
                    px + i * 25 * GridStep, info.rect.height - tabBody.rect.height - Target, 25 * GridStep, Target, Kit(icon));
                bool dot = key == "skills" ? CanLearnAny(s, pet) : key == "growth" && GrowthReady(s, pet);
                // 12-13 (QW, owner feedback): 技能提醒不压住页签文字。 建议
                if (dot)
                {
                    face.GetComponentInChildren<TextMeshProUGUI>().Pad(5 * GridStep, 4, 4 * GridStep, 0);
                    Badge(face, GridStep, GridStep);
                }
            }
            tabBody.SetAsLastSibling();
            // 12-13 (QV, review round 11): All three tabs share the same inner margin.
            var area = Rect("tab", tabBody).Fill(pad);
            switch (partyTab)
            {
                case "skills": PartySkills(area, s, pet); break;
                case "growth": PartyGrowth(area, s, pet); break;
                default: PartyCare(area, s, pet); break;
            }
        }

        // 12-13 (QU, review round 10): Pair the vacancies, centre a lone vacancy and share one recruit line. 建议
        void EmptyPartyRow(RectTransform list, int count, bool anyoneHome)
        {
            var row = Rect("vacancies", list); row.sizeDelta = new Vector2(0, 154);
            float pitch = (list.rect.width + 12) / Mathf.Max(2, count);
            for (int i = 0; i < count; i++)
            {
                var slot = Panel(row, "empty slot", Color.white, SubCardDashed, false)
                    .Dock(.5f, 1, .5f, 1, (i - (count - 1) * .5f) * pitch, 0, pitch - 12, 100);
                Panel(slot, "stitches", new Color(1, 1, 1, .64f), Kit5("panel_card_dashed") ?? SlotIdle, false).rectTransform.Fill(5);
                // 12-13 (QW, owner feedback): 空位爪印直接落在虚线槽内。 建议
                KitImage(slot, "hud_pets", 44).Middle(-42, 0, 44, 44);
                Single(Label(slot, "空位", FsSub, Muted, true)).Middle(26, 0, 76, 48);
            }
            // 12-13 (QU, review round 10): Refer to the home section in one line even at the larger text setting. 建议
            Single(Label(row, anyoneHome ? "从「在家」选伙伴加入队伍" : "去远征岛结识更多伙伴吧", FsMin, Muted)).Pad(0, 0, 0, 106);
        }

        void PetRow(RectTransform list, GameState s, PetInstance p)
        {
            var uid = p.uid; bool sel = uid == selectedPet, inParty = s.party.Contains(uid);
            var sp = GameData.Species(p.species);
            // 12-12 (QT, precision round): Lift the selected roster card and reserve the upper corner for the leader's crown. 建议
            var row = Cell(list, "row " + uid, Color.white, sel, () => { if (selectedPet != uid) pendingBook = null; selectedPet = uid; Fill("party"); }).rectTransform;
            row.sizeDelta = new Vector2(0, 182);
            Panel(row, "paper", Color.white, MilkCard, false).rectTransform.Fill(sel ? 6 : 2);
            // 12-13 (QW, owner feedback): 金框标记选中，皇冠标记领队，去掉重复的绿边。
            // 12-13 (QU, review round 10): Fit four-character names beside the crown and move shiny off the five-star line. 建议
            var portrait = Medal(row, "portrait", 124, Color.Lerp(ElementColor(sp.element), Milk, .68f)).TopL(22, 26, 124, 124);
            // 12-13 (QW, owner feedback): 仅队列用圆形半身头像，留出圆框边距。 建议
            Art(portrait, Bust(p.species, p.evolved, p.form) ?? PetSprite(p), Vector2.one * .5f, Vector2.one * .5f, Vector2.zero, Vector2.one * 112);
            Single(Label(row, PetMath.DisplayName(p), FsBody, WoodDark, true, TextAlignmentOptions.Left)).TopL(158, 12, 174, 54);
            Label(row, $"Lv.{p.level}", FsSub, Ink, true, TextAlignmentOptions.Left).TopL(158, 66, 100, 40);
            KitImage(row, ElementBadge(sp.element), 42).TopL(260, 64, 42, 42);
            if (inParty && s.party[0] == uid) KitImage(row, "badge_leader_crown", 54).TopR(12, 12, 54, 46);
            if (p.shiny) Chip(row, "异色", Hex("b9a0d0"), 80, 40).TopR(14, 66, 80, 40);
            string state = inParty ? (s.party[0] == uid ? "领队" : "队伍中") : p.job ? "打工中" : "在家";
            Chip(row, state, inParty ? Hex("dceacb") : p.job ? Picked : CreamDark, 108, 40).LowL(152, 22, 108, 40);
            Stars(row, p.stars, 24).LowL(268, 30, 120, 24);
            // 12-13 (QW, owner feedback): 收拢立绘和头部，保证草垫、属性和页签之间的留白。 建议
            if (Attention(s, p)) Badge(row, 37 * GridStep, GridStep);
        }

        static bool Attention(GameState s, PetInstance p) => CanLearnAny(s, p) || GrowthReady(s, p);
        static bool CanLearnAny(GameState s, PetInstance p) => s.inventory.Any(st => GameData.Item(st.id)?.book != null && Growth.CanLearn(s, p.uid, st.id).ok);
        static bool GrowthReady(GameState s, PetInstance p)
        {
            if (!p.evolved && Growth.EvolveCheck(s, p.uid).ok) return true;
            if (p.stars < 5 && Growth.CrystalsOf(s, p.species) >= Growth.StarCost(p.stars)) return true;
            var f = Growth.FormCheck(s, p.uid);
            return f.ok && !f.unlocked;
        }

        void PartyCare(RectTransform area, GameState s, PetInstance pet)
        {
            var sp = GameData.Species(pet.species);
            var st = PetMath.CalcStats(pet);
            // 12-12 (QT, precision round): Match the health meter to the shared palette without changing stat scales. 建议
            var stats = new (string label, int v, int cap, Color c)[] { ("生命", st.hp, 200, Red), ("攻击", st.atk, 100, Orange), ("防御", st.def, 100, Sky), ("速度", st.spd, 100, Grass) };
            for (int i = 0; i < stats.Length; i++)
            {
                var (label, v, cap, c) = stats[i];
                // 12-13 (QW, owner feedback): 属性共用短条，右侧偏好单独成卡，等分底部操作。 建议
                StatRow(area, label, 0, (1 + i * 5) * GridStep, 46 * GridStep, 8 * GridStep, c, v / (float)cap, v.ToString());
            }
            // 12-13 (QV, review round 11): The shared inset already clears the rim. 建议
            // 12-13 (QW, owner feedback): 属性共用短条，右侧偏好单独成卡，等分底部操作。 建议
            var factsCard = SubPanel(area, "facts card", Color.white, false).TopR(0, 0, 46 * GridStep, 22 * GridStep);
            var facts = new (string key, string value, string icon)[]
            {
                ("探索", Explore.SkillNames.GetValueOrDefault(sp.explore, sp.explore), null),
                ("打工", PetCare.Work.GetValueOrDefault(sp.work)?.name ?? sp.work, null),
                ("最爱吃", GameData.Item(sp.food)?.name, sp.food),
            };
            for (int i = 0; i < facts.Length; i++)
            {
                var (key, value, icon) = facts[i];
                // 12-13 (QW, owner feedback): 属性共用短条，右侧偏好单独成卡，等分底部操作。 建议
                float y = -(2 + i * 6) * GridStep;
                // 12-12 (QT, precision round): Use navigation, work and food tints for the trait keys. 建议
                Chip(factsCard, key, i == 0 ? SeaTint : i == 1 ? Picked : RoseTint, 108, 42).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(18, y), new Vector2(108, 42));
                float x = 142;
                if (icon != null && Icon(icon)) { Art(factsCard, Icon(icon), new Vector2(0, 1), new Vector2(0, 1), new Vector2(x, y + 4), new Vector2(48, 48)); x += 56; }
                // 12-13 (QU, review round 10): Use the full remaining line after the food icon. 建议
                Single(Label(factsCard, value, FsSub, WoodDark, true, TextAlignmentOptions.Left)).TopL(x, -y, factsCard.rect.width - x - 18, 42);
            }

            var (fed, petted) = PetCare.CaredToday(s, pet);
            bool inP = s.party.Contains(pet.uid), home = s.player.area == "home";
            var uid = pet.uid;
            // 12-13 (QW, owner feedback): 在原字号下加深照顾说明。
            var tip = Label(area, (petted ? "" : "摸摸：好感 +2。") + (fed ? "喂食、打工都会给一点经验" : "每天喂一次涨好感，还能加经验"), FsMin, WoodMid, false, TextAlignmentOptions.Left);
            // 12-13 (QV, review round 11): Keep gaps between the keys only. Both outer keys align with the facts and stats. 建议
            // 12-13 (QW, owner feedback): 属性共用短条，右侧偏好单独成卡，等分底部操作。 建议
            tip.LowL(0, 14 * GridStep, area.rect.width, 5 * GridStep);
            int k = 0;
            // 12-13 (QW, owner feedback): 属性共用短条，右侧偏好单独成卡，等分底部操作。 建议
            float pitch = (area.rect.width + 2 * GridStep) / (inP && s.party[0] == pet.uid ? 3 : 4);
            void B(string label, Sprite icon, bool on, Action a, bool primary = false)
            {
                // 12-13 (QW, owner feedback): 属性共用短条，右侧偏好单独成卡，等分底部操作。 建议
                var x = IconPill(area, label, icon, primary ? Yellow : Cream, on, a, pitch - 2 * GridStep); x.interactable = on;
                x.LowL(k++ * pitch, 0, pitch - 2 * GridStep, 12 * GridStep);
            }
            // 12-13 (QV, review round 11): Highlight feeding first, then petting when food is unavailable. Keep roster actions secondary.
            var food = PetCare.FoodsInBag(s).OrderByDescending(x => x.id == sp.food).FirstOrDefault();
            bool canFeed = !fed && food != null;
            B(petted ? "今天摸过了" : "摸摸", Kit("heart"), !petted, () => { if (session.PetPet(uid) && toasts.Count > 0) Lingmu.World.GameplayFx.Celebrate(toasts[toasts.Count - 1].r); }, !canFeed);
            B(fed ? "今天喂过了" : food == null ? "没有食物" : $"喂{GameData.Item(food.id).name}", food != null ? Icon(food.id) : Icon(sp.food), canFeed, () => { if (session.Feed(uid, food.id) && toasts.Count > 0) Lingmu.World.GameplayFx.Celebrate(toasts[toasts.Count - 1].r); }, canFeed);
            if (inP) { if (s.party[0] != pet.uid) B("设为领队", Kit("star"), true, () => session.SetLead(uid)); }
            else B("加入队伍", Kit("hud_pets"), home && s.party.Count < SaveRules.PartyMax, () => session.JoinParty(uid));
            if (inP) B("回家休息", Kit("act_door"), home && s.party.Count > 1, () => session.LeaveParty(uid));
            else B(pet.job ? "停止打工" : "在家打工", Kit("act_pickaxe"), home, () => session.SetJob(uid, !pet.job));
        }

        void SkillCard(RectTransform parent, string skillId, Vector2 pos, float width, string tag, string button = null, Action onClick = null)
        {
            var sk = GameData.Skill(skillId);
            // 12-12 (QT, precision round): Give learned skills an element wash and a raised corner seal. 建议
            var card = Panel(parent, "skill " + skillId, Color.white, MilkCard, false).rectTransform;
            card.TopL(pos.x, -pos.y, width, button != null ? 278 : 170);
            Panel(card, "strip", Color.Lerp(ElementColor(sk.element), Milk, .68f), FlatSmall, false).rectTransform.Fill(6);
            // 12-13 (QW, owner feedback): 属性徽章自带底色，取消叠盘并留出标题间距。 建议
            KitImage(card, ElementBadge(sk.element), 46).TopR(10, 8, 46, 46);
            Single(Label(card, sk.name, FsSub, WoodDark, true, TextAlignmentOptions.Left)).TopL(14, 8, width - 78, 42);
            string power = sk.power > 0 ? $"威力 <b>{sk.power}</b>" : "状态技能";
            // 12-12 (QT, precision round): Give evolved skills an extra line instead of shrinking usage text below the minimum. 建议
            // 12-13 (QW, owner feedback): 技能说明沿用小字档和大字设置，换行空间不足时回到小字档。
            var d = Label(card, power + "\n" + (sk.uses == null ? "次数不限" : $"每场 {sk.uses} 次") + (tag != null ? $"\n<color=#87501F>{tag}</color>" : ""), FsMin, Ink, false, TextAlignmentOptions.TopLeft);
            // 12-13 (QW, owner feedback): 技能正文不碰右上角属性章和底部按钮。 建议
            d.TopL(14, 56, width - 26, 104); d.richText = true;
            if (button == null) return;
            // 12-12 (QT, precision round): Keep replacement actions neutral until the player chooses the one to forget. 建议
            var bt = Button(card, button, CreamDark, WoodDark, FsSub, onClick); ((RectTransform)bt.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 10), new Vector2(width - 30, Target));
        }

        void PartySkills(RectTransform area, GameState s, PetInstance pet)
        {
            // 12-13 (QU, review round 10): Share the page width between replacement cards and keep cancel at full touch height. 建议
            var uid = pet.uid;
            float width = area.rect.width;
            if (pendingBook != null && Inventory.CountOf(s.inventory, pendingBook) > 0)
            {
                var newSkill = GameData.Skill(Growth.BookSkill(pendingBook));
                var ask = Label(area, $"学会「{newSkill.name}」，要忘掉哪个技能？", FsBody, WoodDark, true, TextAlignmentOptions.Left);
                ask.TopL(6, 0, width - 206, 96);
                Button(area, "取消", Cream, WoodDark, FsSub, () => { pendingBook = null; Fill("party"); }).TopR(0, 0, 180, Target);
                float pitch = (width + 12) / PetMath.RegularSlots;
                for (int i = 0; i < pet.skills.Count && i < PetMath.RegularSlots; i++)
                {
                    int slot = i; var book = pendingBook;
                    SkillCard(area, pet.skills[i], new Vector2(i * pitch, -120), pitch - 12, null, "忘掉它", () => { pendingBook = null; session.LearnSkill(uid, book, slot); });
                }
                return;
            }
            pendingBook = null;
            var all = PetMath.BattleSkills(pet);
            // 12-13 (QU, review round 10): Align learned and empty slots to the same four columns. 建议
            // 12-13 (QW, owner feedback): 已学与空技能同宽，养成三列和技能书列表复用行距。 建议
            float w = (width - 6 * GridStep) / 4;
            for (int i = 0; i < all.Count; i++) SkillCard(area, all[i], new Vector2(i * (w + 2 * GridStep), 0), w, pet.evolved && i == all.Count - 1 ? "进化技能" : null);
            for (int i = all.Count; i < 4; i++)
            {
                // 12-12 (QT, precision round): Show a quiet plus and stitches in each unlearned slot. 建议
                var slot = Panel(area, "empty skill", Color.white, SubCardDashed, false).rectTransform;
                // 12-13 (QU, review round 10): Continue the skill-card gutter through empty slots. 建议
                // 12-13 (QW, owner feedback): 已学与空技能同宽，养成三列和技能书列表复用行距。 建议
                slot.TopL(i * (w + 2 * GridStep), 0, w, 170);
                Panel(slot, "stitches", new Color(1, 1, 1, .55f), Kit5("panel_card_dashed") ?? SlotIdle, false).rectTransform.Fill(4);
                // 12-13 (QW, owner feedback): 空技能格加号保持单行。 建议
                Single(Label(slot, "+", FsTitle, Rule, true)).TopR(10, 4, 46, 52);
                // 12-13 (QW, owner feedback): 标题和加号分别使用独立列。 建议
                Label(slot, "空技能格", FsBody, Ink, true, TextAlignmentOptions.Left).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(20, -14), new Vector2(w - 82, 44));
                Label(slot, "升级或用技能书\n学会新招", FsMin, Muted, false, TextAlignmentOptions.TopLeft).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(20, -60), new Vector2(w - 24, 84));
            }
            var books = s.inventory.Where(x => GameData.Item(x.id)?.book != null).ToList();
            if (books.Count == 0)
            {
                // 12-13 (QU, review round 10): Fit the empty shelf to both page edges. 建议
                Panel(area, "book note", CreamDark, FlatSmall, false).TopL(0, 192, width, 170);
                var none = Label(area, "背包里没有技能书。\n小镇杂货铺每天卖 2 本，远征的宝箱也能开出来。", FsSub, Muted, false, TextAlignmentOptions.TopLeft);
                none.TopL(24, 220, width - 48, 120);
                return;
            }
            // 12-13 (QU, review round 10): Use the full shelf for restrictions and the learn action. 建议
            // 12-13 (QW, owner feedback): 已学与空技能同宽，养成三列和技能书列表复用行距。 建议
            var list = ScrollList(area, new Vector2(0, -20 * GridStep), new Vector2(width, area.rect.height - 20 * GridStep), GridStep);
            // 12-13 (QV, review round 11): Multiple usable books share one primary action.
            bool primarySet = false;
            foreach (var st in books)
            {
                var id = st.id; var sk = GameData.Skill(Growth.BookSkill(id));
                var chk = Growth.CanLearn(s, uid, id);
                string why = chk.ok ? (sk.power > 0 ? $"{sk.element} · 威力 {sk.power}" : "状态技能") : chk.reason switch { "element" => $"属性不合：{GameData.Species(pet.species).element}属性只能学{GameData.Species(pet.species).element}、普通或状态技能", "known" => "已经会了", _ => "学不了" };
                // 12-12 (QR, review round 9): Separate learn buttons vertically and give long skill restrictions a distinct line. 建议
                // 12-13 (QW, owner feedback): 已学与空技能同宽，养成三列和技能书列表复用行距。 建议
                var row = ListRow(list, "book", 15 * GridStep, chk.ok);
                // 12-13 (QW, owner feedback): 技能书沿用原尺寸，直接显示封面，去掉书后的圆片。 建议
                KitGlyph(row, "icon", Icon(id)).TopL(18, 32, 76, 76);
                // 12-13 (QW, owner feedback): 已学与空技能同宽，养成三列和技能书列表复用行距。 建议
                var n = Label(row, $"{GameData.Item(id).name} ×{st.count}", FsBody, WoodDark, true, TextAlignmentOptions.Left); n.rectTransform.Fill(); n.rectTransform.offsetMin = new Vector2(110, 82); n.rectTransform.offsetMax = new Vector2(-230, -6);
                var d = Label(row, why, FsMin, chk.ok ? Ink : Hex("b0543f"), false, TextAlignmentOptions.Left); d.rectTransform.Fill(); d.rectTransform.offsetMin = new Vector2(110, 8); d.rectTransform.offsetMax = new Vector2(-230, -62);
                // 12-13 (QV, review round 11): Only the first learnable book takes the honey key.
                bool primary = chk.ok && !primarySet;
                primarySet |= primary;
                // 12-13 (QW, owner feedback): 已学与空技能同宽，养成三列和技能书列表复用行距。 建议
                var bt = Button(row, "学这个", primary ? Yellow : Cream, WoodDark, primary ? FsHeading : FsBody, () =>
                {
                    if (pet.skills.Count < PetMath.RegularSlots) session.LearnSkill(uid, id, pet.skills.Count);
                    else { pendingBook = id; Fill("party"); }
                });
                bt.interactable = chk.ok;
                // 12-12 (QT, precision round): Maintain a full-height learn target. 建议
                ((RectTransform)bt.transform).Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-12, 0), new Vector2(200, Target));
            }
        }

        // 12-13 (QX-S, save/flow): Separate the two confirmations spatially. A repeated press hits cancel, never the final action. 建议
        void ReviewRelease(string uid, Growth.ReleaseReview review, bool final)
        {
            var card = NewBox(final ? "最后确认" : "核对伙伴", new Vector2(112 * GridStep, 68 * GridStep));
            // 12-13 (QX-S, save/flow): A saved id is text, never a formatting instruction. 建议
            var summary = Label(card, review.Summary, FsBody, Ink);
            summary.richText = false;
            summary.Pad(5 * GridStep, 19 * GridStep, 5 * GridStep, 12 * GridStep);
            bool Current() => openPanel == "party" && box == card && selectedPet == uid && card.gameObject.activeInHierarchy;
            void Cancel()
            {
                if (!Current()) return;
                review.Cancel(); Fill("party");
            }
            void Next()
            {
                if (!Current()) return;
                if (!final) { review.Review(); ReviewRelease(uid, review, true); return; }
                var r = review.Confirm(session.S);
                if (!r.ok)
                {
                    session.Say(r.reason switch { "away" => "请回家后再转换随队伙伴", "last" => "队伍里至少留 1 只", _ => "伙伴状态已变化，请重新核对" });
                    Cancel(); return;
                }
                selectedPet = null; session.Say($"转成了 {r.gained} 颗结晶"); session.AfterAction();
            }
            var back = Button(card, "保留伙伴", Cream, Ink, FsBody, Cancel);
            var next = Button(card, final ? "确认转为结晶" : "继续核对", final ? Red : Yellow, WoodDark, FsBody, Next);
            (final ? next : back).LowL(12 * GridStep, 5 * GridStep, 38 * GridStep, Target);
            (final ? back : next).LowR(12 * GridStep, 5 * GridStep, 38 * GridStep, Target);
        }

        void PartyGrowth(RectTransform area, GameState s, PetInstance pet)
        {
            var sp = GameData.Species(pet.species);
            var uid = pet.uid;
            bool inP = s.party.Contains(uid);
            // 12-13 (QU, review round 10): Give each stage an equal share of the wider page, with matching insets. 建议
            // 12-13 (QW, owner feedback): 已学与空技能同宽，养成三列和技能书列表复用行距。 建议
            float pitch = (area.rect.width + 2 * GridStep) / 3, width = pitch - 2 * GridStep;
            RectTransform Column(int i, string title)
            {
                // 12-13 (QW, owner feedback): 已学与空技能同宽，养成三列和技能书列表复用行距。 建议
                var col = Panel(area, "column", Color.white, SubCard, false).TopL(i * pitch, 0, width, area.rect.height);
                var cap = Panel(col, "stage", i == 0 ? Hex("F5CFAC") : i == 1 ? Picked : Hex("E4D7F1"), Capsule, false).TopL(6, 4, width - 12, 58);
                Single(Label(cap, title, FsSub, WoodDark, true)).Pad(8, 0, 8, 0);
                return col;
            }
            // 12-12 (QT, precision round): Give each live prerequisite a check or a lock, independent of colour. 建议
            void Checks(RectTransform col, params (bool ok, string text)[] lines)
            {
                for (int i = 0; i < lines.Length; i++)
                {
                    var (ok, text) = lines[i];
                    // 12-13 (QU, review round 10): Keep requirement counts inside the wider strip. 建议
                    var r = Panel(col, "condition", ok ? LeafTint : RoseTint, Capsule, false).TopL(10, 69 + i * 45, width - 20, 42);
                    KitImage(r, ok ? "badge_check_yellow" : "badge_lock_circle", 36).TopL(6, 3, 36, 36);
                    Single(Label(r, text, FsMin, ok ? GrassDark : Hex("944330"), true, TextAlignmentOptions.Left)).Pad(48, 0, 4, 0);
                }
            }
            void Note(RectTransform col, string text, float y)
            {
                // 12-13 (QU, review round 10): Leave two lines above the action for the longest unlock hint. 建议
                var t = Label(col, text, FsMin, Muted, false, TextAlignmentOptions.TopLeft);
                // 12-13 (QW, owner feedback): 已学与空技能同宽，养成三列和技能书列表复用行距。 建议
                // 12-13 (QW, owner feedback): 说明区离开描边，并给底部按钮留出独立间隔。 建议
                t.TopL(2 * GridStep, 6 - y, width - 4 * GridStep, area.rect.height - Target - 3 * GridStep + y);
                t.enableAutoSizing = true; t.fontSizeMin = FsMin; t.fontSizeMax = FsMin * TextScale;
            }
            // 12-13 (QV, review round 11): Reserve gold for one available upgrade. Never promote conversion of a companion.
            bool primarySet = false;
            Button Act(RectTransform col, string label, bool on, Action a, bool upgrade = true)
            {
                bool primary = on && upgrade && !primarySet;
                primarySet |= primary;
                // 12-13 (QW, owner feedback): 已学与空技能同宽，养成三列和技能书列表复用行距。 建议
                var bt = Button(col, label, primary ? Yellow : Cream, WoodDark, primary ? FsHeading : KeyType, a); bt.interactable = on;
                // 12-13 (QU, review round 10): Use all available space for conversion and form labels. 建议
                // 12-13 (QW, owner feedback): 已学与空技能同宽，养成三列和技能书列表复用行距。 建议
                bt.Dock(.5f, 0, .5f, 0, 0, 1.5f * GridStep, width - 2 * GridStep, Target);
                return bt;
            }

            var evo = Column(0, pet.evolved ? "已进化" : $"进化 → {sp.evolution.name}");
            if (pet.evolved) Note(evo, $"已经是{sp.evolution.name}了！\n学会了进化技能「{GameData.Skill(sp.evolution.skill).name}」，属性也变强了。", -66);
            else
            {
                int stones = Inventory.CountOf(s.inventory, sp.evolution.stone);
                Checks(evo, (pet.level >= PetMath.EvolveLevel, $"等级 {pet.level}/{PetMath.EvolveLevel}"),
                    (pet.affection >= PetMath.EvolveAffection, $"好感 {pet.affection}/{PetMath.EvolveAffection}"),
                    (stones > 0, $"{GameData.Item(sp.evolution.stone)?.name} {stones}/1"));
                Note(evo, "进化石在远征的宝箱里", -206);
                // 12-13 (QW, owner feedback): The evolution ceremony (glow, pulses, model swap) plays first, then the skill card.
                Act(evo, "进化", Growth.EvolveCheck(s, uid).ok, () => { bool before = pet.evolved; session.Evolve(uid); var p = s.Pet(uid);
                    if (!before && p != null && p.evolved) EvolveCeremony.Play(transform, p, () => { if (this) Celebrate(PetSprite(p), "进化成功！", $"{PetMath.DisplayName(p)}学会了「{GameData.Skill(sp.evolution.skill).name}」，属性也变强了"); }); });
            }

            int crystals = Growth.CrystalsOf(s, pet.species), need = Growth.StarCost(pet.stars);
            var star = Column(1, "星级");
            Stars(star, pet.stars, 46).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -66), new Vector2(230, 46));
            if (pet.stars < 5)
            {
                Label(star, "结晶", FsMin, Ink, true, TextAlignmentOptions.Left).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(18, -124), new Vector2(68, 36));
                // 12-13 (QU, review round 10): Extend only the meter between the label and the crystal count. 建议
                var bar = MakeBar(star, "crystals", Hex("b9a0d0")); bar.root.TopL(88, 128, width - 204, 26);
                SetBar(bar, crystals / (float)need, "");
                Single(Label(star, $"{crystals}/{need}", FsMin, crystals >= need ? GrassDark : Hex("944330"), true, TextAlignmentOptions.Left)).TopR(6, 124, 100, 36);
            }
            // 12-12 (QT, precision round): Leave room for the longest repeated-capture hint. 建议
            // 12-13 (QW, owner feedback): 按语义断行，重复捕捉的说明保持整行。 建议
            Note(star, pet.stars >= 5 ? "已经满星了" : crystals >= need ? "结晶够了，可以升星！" : $"还差 {need - crystals} 颗结晶升到 {pet.stars + 1} 星\n再抓同种伙伴可换结晶", -160);
            bool dup = s.pets.Count(x => x.species == pet.species) > 1;
            // 12-13 (QX-S, save/flow): Review every conversion, including older partners whose training history predates the flag.
            if (dup && !(pet.stars < 5 && crystals >= need))
            {
                bool bound = pet.canTransform || pet.form == "human";
                Act(star, bound ? "已绑定化形铃" : "核对转结晶", !bound && (!inP || s.party.Count > 1),
                    () => ReviewRelease(uid, new Growth.ReleaseReview(s, uid), false), upgrade: false);
            }
            // 12-13 (QV, review round 11): Share the page's upgrade priority.
            else Act(star, pet.stars >= 5 ? "已满星" : "升星", pet.stars < 5 && crystals >= need, () => { Growth.StarUp(s, uid); session.AfterAction(); Celebrate(PetSprite(pet), $"升到 {pet.stars} 星！", $"{PetMath.DisplayName(pet)}成长得更快了"); });

            var form = Column(2, "化形");
            if (string.IsNullOrEmpty(sp.humanForm)) { Note(form, "这只伙伴不会化形哦。\n只有焰尾狐才有化形的本领。", -66); return; }
            var fc = Growth.FormCheck(s, uid);
            if (fc.unlocked)
            {
                Note(form, pet.form == "human" ? "现在是人形。\n变身不会改变属性。" : "已经学会化形了。\n变身不会改变属性。", -66);
                // 12-13 (QV, review round 11): Switching forms stays a secondary choice.
                Act(form, pet.form == "human" ? "变回原形" : "变成人形", true, () => session.ToggleForm(uid), upgrade: false);
                return;
            }
            int bells = Inventory.CountOf(s.inventory, "item_fox_bell");
            Checks(form, (pet.evolved, pet.evolved ? "已经进化" : "先完成进化"), (pet.affection >= 100, $"好感 {pet.affection}/100"), (bells > 0, $"化形铃 {bells}/1"));
            // 12-13 (QW, owner feedback): 保留完整任务名，避免两字孤行。 建议
            Note(form, "化形铃来自露米的委托\n「焰尾狐的心愿」", -206);
            // 12-12 (QT, precision round): Use the replacement human form before falling back to the original icon. 建议
            // 12-13 (QV, review round 11): Highlight only the first available upgrade.
            // 12-13 (QW, owner feedback): 庆祝展示实际的人形全身图。 建议
            Act(form, "学会化形", fc.ok, () => { session.UnlockForm(uid); if (Growth.FormCheck(s, uid).unlocked) Celebrate(Portrait(pet.species, true, "human") ?? Resources.Load<Sprite>($"Icons/Pets/pet_{pet.species}_human") ?? PetSprite(pet), "学会化形了！", "叮铃——在「养成」页可以随时变身"); });
        }

        // ---------- the pet dex ----------
        static readonly Dictionary<string, string> PetLore = new Dictionary<string, string>
        {
            { "acorn", "把橡果顶在背上的小刺猬。遇到危险就缩成一团，其实背上的刺软乎乎的。" },
            { "shark", "梦想开着飞艇横渡云海的小鲨鱼，总是一副要出海的样子。" },
            { "pup", "毛尖结着薄霜的小狼，跑过的地方会留下一串凉凉的脚印。" },
            { "fox", "尾巴尖燃着不烫手的火苗。和主人足够亲近时，能化成人形。" },
            { "starbear", "胸口有星星图案的熊宝宝，夜里会微微发光，最爱星光麦。" },
            { "shadecat", "只有在月光下才看得清的狐猫，喜欢把亮晶晶的东西藏起来。" },
        };

        void FillDex()
        {
            var s = session.S;
            // 12-13 (QW, owner feedback): 图鉴与队伍等宽，三列卡片和资料栏留出固定间隙。 建议
            var b = NewBox("宠物图鉴", new Vector2(174 * GridStep, 98 * GridStep));
            DexEntry E(string sp) => s.dex != null && s.dex.TryGetValue(sp, out var e) ? e : null;
            bool Owned(string sp) => s.pets.Any(p => p.species == sp);
            bool Caught(string sp) => (E(sp)?.caught ?? false) || (E(sp)?.shiny ?? false) || Owned(sp);
            bool Seen(string sp) => (E(sp)?.seen ?? false) || Caught(sp);
            int seen = GameData.Pets.Count(p => Seen(p.id)), caught = Growth.DexCount(s), total = GameData.Pets.Count;
            // 12-12 (QR, review round 9): Align the back key with the title baseline and keep its divider out of the close key. 建议
            // 12-12 (QT, precision round): Keep the cover fixed, with a separate back target, star milestones and a clear numeric count. 建议
            // 12-13 (QW, owner feedback): 图鉴与队伍等宽，三列卡片和资料栏留出固定间隙。 建议
            BackButton(b, () => Open("party")).TopL(GridStep, 0, Target, Target);
            if (b.Find("title") is RectTransform heading) heading.anchoredPosition += new Vector2(10 * GridStep, 0);
            Label(b, "已捕获", FsBody, WoodDark, true, TextAlignmentOptions.Left).TopL(5 * GridStep, 12 * GridStep, 13 * GridStep, 5 * GridStep);
            var bar = MakeBar(b, "caught", Grass); bar.root.TopL(19 * GridStep, 13 * GridStep, 40 * GridStep, 3 * GridStep);
            SetBar(bar, caught / (float)total, $"{caught} / {total}");
            bar.value.rectTransform.SetParent(b, false); bar.value.TopL(574, 108, 124, 50);
            for (int i = 1; i <= total; i++)
                if (i != caught) KitImage(bar.root, i < caught ? "badge_star_gold" : "star_empty", 26).Dock(i / (float)total, .5f, .5f, .5f, -4, 0, 26, 26);
            Chip(b, $"已见 {seen} / {total}", SeaTint, 206, 50).TopL(746, 108, 206, 50);
            if (selectedDex == null || GameData.Pets.All(p => p.id != selectedDex)) selectedDex = (GameData.Pets.FirstOrDefault(p => Caught(p.id)) ?? GameData.Pets[0]).id;

            // 12-13 (QW, owner feedback): 图鉴与队伍等宽，三列卡片和资料栏留出固定间隙。 建议
            var grid = Rect("grid", b).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(4 * GridStep, -19 * GridStep), new Vector2(100 * GridStep, 74 * GridStep));
            var gl = grid.gameObject.AddComponent<GridLayoutGroup>(); gl.cellSize = new Vector2(32 * GridStep, 36 * GridStep); gl.spacing = Vector2.one * (2 * GridStep); gl.constraint = GridLayoutGroup.Constraint.FixedColumnCount; gl.constraintCount = 3;
            foreach (var p in GameData.Pets)
            {
                var id = p.id; bool sn = Seen(id), ct = Caught(id), sel = id == selectedDex;
                // 12-12 (QT, precision round): Distinguish undiscovered silhouettes, sightings and captures with separate paper and turf. 建议
                var card = Cell(grid, "card " + id, Milk, sel, () => { selectedDex = id; Fill("dex"); }, sn);
                if (sn) Panel(card.transform, "paper", Color.white, MilkCard, false).rectTransform.Fill(sel ? 6 : 2);
                else Paper(card.transform, inset: 8, checks: true);
                var well = Panel(card.transform, "well", sn ? Color.Lerp(ElementColor(p.element), Milk, .74f) : Hex("E0D4C0"), FlatCircle, false)
                    .Dock(.5f, 1, .5f, 1, 0, -12, 208, 208);
                if (ct) KitGlyph(well, "turf", FrameArt("pet_turf_pad")).Middle(0, -64, 206, 96);
                var art = Art(well, SpeciesSprite(id), Vector2.one * .5f, Vector2.one * .5f, Vector2.zero, Vector2.one * 188);
                if (!sn) art.color = Hex("6B5140", .46f);
                var n = Label(card.transform, sn ? p.name : "？？？", FsBody, WoodDark, true); n.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 60), new Vector2(290, 48));
                var state = ct ? ("已抓到", Grass) : sn ? ("见过", Sky) : ("未发现", Hex("cdb894"));
                // 12-12 (QT, precision round): Seat the state on a full-width strip with a padlock on undiscovered cards. 建议
                var stateBar = Chip(card.transform, state.Item1, state.Item2, 268, 46).LowL(19, 13, 268, 46);
                if (sn)
                {
                    // 12-13 (QW, owner feedback): 图鉴属性已有彩色圆底，避免套白圈。 建议
                    KitImage(card.transform, ElementBadge(p.element), 50).TopL(12, 10, 50, 50);
                }
                // 12-13 (QW, owner feedback): 锁图与未发现文字各占一列。 建议
                else
                {
                    KitImage(stateBar, "badge_lock_circle", 40).TopL(24, 3, 40, 40);
                    stateBar.GetComponentInChildren<TextMeshProUGUI>().Pad(68, 0, 18, 0);
                }
                // 12-12 (QR, review round 9): Keep the shiny badge and selection check from occupying the same corner. 建议
                if (E(id)?.shiny ?? false) Chip(card.transform, "异色", Hex("b9a0d0"), 80, 40).Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-10, sel ? -58 : -10), new Vector2(80, 40));
                if (sel) SelectionMark(card.transform);
            }

            var d = GameData.Species(selectedDex);
            bool dSeen = Seen(d.id), dCaught = Caught(d.id);
            // 12-12 (QT, precision round): Give the dex page a raised info card and consistent portrait disc. 建议
            // 12-13 (QW, owner feedback): 图鉴与队伍等宽，三列卡片和资料栏留出固定间隙。 建议
            var info = SubPanel(b, "info").TopR(4 * GridStep, 12 * GridStep, 64 * GridStep, 82 * GridStep);
            var bw = Medal(info, "well", 276, dSeen ? Color.Lerp(ElementColor(d.element), Milk, .68f) : Cream).Dock(.5f, 1, .5f, 1, 0, -2 * GridStep, 276, 276);
            if (dSeen && FrameArt("pet_turf_pad") is Sprite turf2)
            {
                var tf = Rect("turf", bw).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 10), new Vector2(250, 150)).gameObject.AddComponent<Image>();
                tf.sprite = turf2; tf.preserveAspect = true; tf.raycastTarget = false;
            }
            var dexArt = dSeen ? Portrait(d.id) : null;
            if (dexArt)
            {
                // 12-12 (QT, precision round): Leave the medal visible behind the portrait and the turf. 建议
                var shadow = Panel(bw, "portrait shadow", Hex("6b5a44", .22f), SoftBlob, false).rectTransform;
                shadow.Place(new Vector2(.5f, 0), new Vector2(.5f, .5f), new Vector2(0, 20), new Vector2(220, 36));
                // 12-12 (QT, precision round): Leave the title cover clear of the ear tips. 建议
                // 12-13 (QW, owner feedback): 呼吸峰值也不越过圆形展示窗。 建议
                Art(bw, dexArt, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 8), new Vector2(260, 260)).gameObject.AddComponent<PortraitBreath>();
            }
            else if (dSeen)
            {
                var stg = PetStage.Create(bw, "pet3d"); stg.Turnable = true;
                // 12-13 (QW, owner feedback): 缺少立绘时，模型也放在相同的安全框内。 建议
                ((RectTransform)stg.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 8), new Vector2(260, 260));
                if (!stg.Show("pet_" + d.id, -18)) { Destroy(stg.gameObject); Art(bw, SpeciesSprite(d.id), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(246, 246)); }
            }
            else
            {
                var big = Art(bw, SpeciesSprite(d.id), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(246, 246));
                // 12-12 (QT, precision round): Match the grid's silhouette ink. 建议
                big.color = Hex("6B5140", .46f);
            }
            // 12-12 (QR, review round 9): Use the standard title size in the dex too. 建议
            var nm = Label(info, dSeen ? d.name : "？？？", FsTitle, WoodDark, true); nm.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -304), new Vector2(580, 62));
            float ty = -376;
            if (dSeen)
            {
                KitImage(info, ElementBadge(d.element), 44).rectTransform.Place(new Vector2(0.5f, 1), new Vector2(1, 1), new Vector2(-8, -372), new Vector2(44, 44));
                Chip(info, d.element + "属性", ElementColor(d.element), 112, 44).Place(new Vector2(0.5f, 1), new Vector2(0, 1), new Vector2(0, -372), new Vector2(112, 44));
                ty = -430;
            }
            string text;
            if (!dSeen) text = "还没遇到过。\n去远征的浮岛上找找看吧。";
            else if (!dCaught) text = $"{PetLore.GetValueOrDefault(d.id, "")}\n\n<color=#75604d>抓到后能看到更多资料</color>";
            else
            {
                var bs = d.baseStats;
                bool evoOwned = s.pets.Any(p => p.species == d.id && p.evolved);
                text = $"{PetLore.GetValueOrDefault(d.id, "")}\n\n" +
                    $"基础　生命 {bs.hp}　攻击 {bs.atk}　防御 {bs.def}　速度 {bs.spd}\n" +
                    $"探索：{Explore.SkillNames.GetValueOrDefault(d.explore, d.explore)}　打工：{PetCare.Work.GetValueOrDefault(d.work)?.name}\n最爱吃：{GameData.Item(d.food)?.name}\n" +
                    $"进化后：{(evoOwned ? d.evolution.name : "？？？")}";
            }
            // 12-12 (QR, review round 9): Keep the final dex lines above the lower rim, including when large type is enabled. 建议
            var t = Label(info, text, FsSub, Ink, false, TextAlignmentOptions.TopLeft);
            // 12-13 (QW, owner feedback): 图鉴与队伍等宽，三列卡片和资料栏留出固定间隙。 建议
            t.Dock(.5f, 1, .5f, 1, 0, ty, info.rect.width - 6 * GridStep, info.rect.height - 3 * GridStep + ty); t.richText = true;
            t.enableAutoSizing = true; t.fontSizeMin = FsMin; t.fontSizeMax = FsSub * TextScale;
        }
    }

    // a painted portrait that breathes: a slow squash and stretch from its feet, so the card feels alive without a 3D model
    public class PortraitBreath : MonoBehaviour
    {
        float phase;
        void OnEnable() { phase = UnityEngine.Random.value * 6.28f; var r = (RectTransform)transform; r.pivot = new Vector2(.5f, 0); }
        void Update()
        {
            float t = Time.unscaledTime * 1.9f + phase;
            transform.localScale = new Vector3(1 - .012f * Mathf.Sin(t), 1 + .018f * Mathf.Sin(t), 1);
        }
    }
}
