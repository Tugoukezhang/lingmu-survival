// The partner panel (伙伴) with three tabs — 照顾 (care, party, work), 技能 (skills and skill books) and 养成
// (evolution, stars, human form) — and the pet dex (图鉴).
// Transparent full-body portraits share a single painted landscape with the roster.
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
        // 12-13 (QX-U r2): 食物按伙伴独立选择，默认优先最爱。
        string pendingBook, selectedFood;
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

        void PartyPortrait(RectTransform info, PetInstance pet)
        {
            const float g = GridStep;
            // Hang the painting from its foot line. Taller touch targets leave more sky above the controls.
            const float size = 45 * g; // Leave one grid cell before the name at x = 44g.
            var stage = Rect("portrait stage", info).TopL(-2*g, 24*g + ControlSize - size, size, size);
            Panel(stage, "ground shadow", Hex("51442B", .31f), SoftBlob, false).LowL((size - 33*g) * .5f, g, 33*g, 4*g);
            var portrait = Portrait(pet.species, pet.evolved, pet.form);
            if (portrait)
            {
                var feet = new Vector2(.5f, 0);
                Art(stage, portrait, feet, feet, new Vector2(0, g), Vector2.one * (size - g));
                return;
            }
            var model = PetStage.Create(stage, "pet3d"); model.Turnable = true;
            // 12-13 (QV, review round 11): Give the model fallback the same clearance. 建议
            model.Dock(.5f, 0, .5f, 0, 0, g, 41*g, 41*g);
            if (model.Show(PetStage.KeyFor(pet.species, pet.evolved, pet.form), -22)) return;
            Destroy(model.gameObject);
            Art(stage, PetSprite(pet), Vector2.one * .5f, Vector2.one * .5f, Vector2.zero, Vector2.one * 310);
        }

        public void OpenParty(string tab, string uid = null)
        {
            // 12-13 (QX-U r2): 外部打开时清除旧选择。
            partyTab = tab; pendingBook = selectedFood = null;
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

        // 12-13 (QX-U r3): Cards ending in actions use a shorter fade than long reading lists. 建议
        RectTransform ScrollList(RectTransform parent, Vector2 pos, Vector2 size, float spacing = 10, float fadeHeight = 72)
        {
            var view = Rect("list", parent); view.Place(new Vector2(0, 1), new Vector2(0, 1), pos, size); view.gameObject.AddComponent<RectMask2D>();
            var content = Rect("content", view); content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1); content.pivot = new Vector2(0.5f, 1); content.offsetMin = content.offsetMax = Vector2.zero;
            var vl = content.gameObject.AddComponent<VerticalLayoutGroup>(); vl.spacing = spacing; vl.childControlHeight = false; vl.childControlWidth = true; vl.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            // 12-13 (QX-U r2): 滚动与命中检测共用同一裁切边界。
            var sr = view.gameObject.AddComponent<ScrollRect>(); sr.viewport = view; sr.content = content; sr.horizontal = false; sr.movementType = ScrollRect.MovementType.Clamped; sr.scrollSensitivity = 40;
            view.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0);
            // 12-13 (QW, owner feedback): 列表滚动渐隐沿用底纸颜色，避免近白色带盖在图标上。 建议
            ScrollFade.Add(sr, Milk, fadeHeight);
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
            // At phone densities the heading can sit beside the dex. Keep both hit areas full size.
            bool compact = ControlSize > 12 * GridStep;
            float dexInset = Mathf.Max(20 * GridStep, ControlSize + 3 * GridStep);
            float dexWidth = (compact ? 25 : 32) * GridStep;
            var dex = IconPill(b, $"图鉴 {Growth.DexCount(s)}/{GameData.Pets.Count}", Kit("hud_dex"), Cream, true, () => Open("dex"), dexWidth);
            dex.TopR(dexInset, 0, dexWidth, ControlSize);

            const float inset = 3 * GridStep, rosterWidth = 45 * GridStep;
            var roster = Rect("roster", b).TopL(inset, 12 * GridStep, rosterWidth, b.rect.height - 12 * GridStep - inset);
            var list = ScrollList(roster, new Vector2(1.5f * GridStep, -1.5f * GridStep),
                new Vector2(rosterWidth - 3 * GridStep, roster.rect.height - 3 * GridStep), 2 * GridStep);
            scrollPending.Add((list.GetComponentInParent<ScrollRect>(), "party/roster", false));
            void Header(string text)
            {
                // 12-12 (QT, precision round): A compact labelled tab anchors each group, including companions at home. 建议
                var h = Rect("header", list); h.sizeDelta = new Vector2(0, 56);
                // 12-13 (QX-U r3): Pair the roster count with its sprout markers. 建议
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
            float infoTop = Mathf.Max(12 * GridStep, ControlSize - 7 * GridStep);
            var info = Rect("info", b).TopL(infoX, infoTop, b.rect.width - infoX - inset, b.rect.height - inset - infoTop);
            PartyPortrait(info, pet);
            // 12-13 (QW, owner feedback): 收拢立绘和头部，保证草垫、属性和页签之间的留白。 建议
            const float px = 44 * GridStep;
            var name = Single(Label(info, $"{PetMath.DisplayName(pet)}  {SmallRun($"Lv.{pet.level}")}", FsTitle, WoodDark, true, TextAlignmentOptions.Left));
            float nameEnd = compact ? b.rect.width - dexInset - dexWidth - infoX - GridStep : info.rect.width - 2 * GridStep;
            name.TopL(px, GridStep, nameEnd - px, 6 * GridStep);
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
            // 12-13 (QX-U r2): 高密度页签占用可滚动区上方空间，绝不压住首行。 建议
            // 12-13 (QX-U r3): Keep the adjustable height inside the original paper frame. 建议
            var tabBody = Panel(info, "tab body", Hex("FFF7E5", .96f), FlatSmall, false).LowL(0, 0, info.rect.width, info.rect.height - 24 * GridStep - ControlSize);
            var tabs = new[] { ("care", "照顾", "heart"), ("skills", "技能", "sparkle"), ("growth", "养成", "orn_sprout") };
            for (int i = 0; i < tabs.Length; i++)
            {
                var (key, label, icon) = tabs[i];
                bool active = partyTab == key;
                // 12-13 (QW, owner feedback): 收拢立绘和头部，保证草垫、属性和页签之间的留白。 建议
                var face = Segment(info, "tab " + key, label, active,
                    () => { partyTab = key; pendingBook = null; Fill("party"); },
                    // 12-13 (QX-U r2): 页签统一行高。 建议
                    px + i * 25 * GridStep, 24 * GridStep, 25 * GridStep, ControlSize, Kit(icon));
                var fill = face.GetComponent<Image>();
                fill.sprite = Capsule;
                fill.color = active ? Hex("FFDA79") : Hex("FFFAEA", .84f);
                float faceH = Mathf.Min(ControlSize - 2*GridStep, 10*GridStep);
                face.Middle(0, 0, 24 * GridStep, faceH);
                bool dot = key == "skills" ? CanLearnAny(s, pet) : key == "growth" && GrowthReady(s, pet);
                // 12-13 (QW, owner feedback): 技能提醒不压住页签文字。 建议
                // 12-13 (QX-U r3): Keep the notification beside the tick and clear both marks with the text inset. 建议
                if (dot)
                {
                    float offset = active ? 4 * GridStep : GridStep;
                    face.GetComponentInChildren<TextMeshProUGUI>().Pad(5 * GridStep, 4, offset + 3 * GridStep, 0);
                    Badge(face, offset, GridStep);
                }
            }
            tabBody.SetAsLastSibling();
            // Keep all three growth requirements in the initial viewport.
            float verticalPad = compact ? GridStep : pad;
            var area = Rect("tab", tabBody).Pad(pad, verticalPad, pad, verticalPad);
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
            var invite = Panel(row, "invitation", Hex("26483F", .88f), Capsule, false).rectTransform.Pad(0, 0, 0, 106);
            Single(Label(invite, anyoneHome ? "从「在家」选伙伴加入队伍" : "去远征岛结识更多伙伴吧", FsMin, Ivory)).rectTransform.Fill();
        }

        void PetRow(RectTransform list, GameState s, PetInstance p)
        {
            var uid = p.uid; bool sel = uid == selectedPet, inParty = s.party.Contains(uid);
            var sp = GameData.Species(p.species);
            // 12-12 (QT, precision round): Lift the selected roster card and reserve the upper corner for the leader's crown. 建议
            var row = Cell(list, "row " + uid, Color.white, sel, () =>
            {
                if (selectedPet != uid) pendingBook = selectedFood = null;
                selectedPet = uid; Fill("party");
            }).rectTransform;
            float g = GridStep;
            row.sizeDelta = new Vector2(0, Mathf.Max(22*g, ControlSize));
            // 12-13 (QX-U r3): Keep crown and selection in separate corners and reserve space for the elemental seal. 建议
            var background = row.GetComponent<Image>();
            background.sprite = FlatSmall;
            background.color = sel ? Hex("245950", .95f) : Hex("FFF9E9", .87f);
            var paper = Rect("paper", row).Fill(4);
            var portrait = Medal(paper, "portrait", 14*g, Color.Lerp(ElementColor(sp.element), Milk, .60f)).TopL(g, .5f*g, 14*g, 14*g);
            KitGlyph(portrait, "bust", Bust(p.species, p.evolved, p.form) ?? PetSprite(p)).rectTransform.Fill(2);
            Single(Label(paper, PetMath.DisplayName(p), FsBody, sel ? Ivory : WoodDark, true, TextAlignmentOptions.Left)).TopL(16*g, g, 19*g, 6*g);
            Single(Label(paper, $"Lv.{p.level}", FsSub, sel ? Ivory : Ink, true, TextAlignmentOptions.Left)).TopL(16*g, 8*g, 9*g, 5*g);
            KitImage(paper, ElementBadge(sp.element), 5*g).TopL(25*g, 8*g, 5*g, 5*g);
            if (p.shiny) Chip(paper, "异色", Hex("b9a0d0"), 9*g, 5*g).TopR(g, 8*g, 9*g, 5*g);
            if (inParty && s.party[0] == uid) KitImage(paper, "badge_leader_crown", 5*g).TopL(g, 0, 5*g, 5*g);
            string state = inParty ? (s.party[0] == uid ? "领队" : "队伍中") : p.job ? "打工中" : "在家";
            Chip(paper, state, inParty ? LeafTint : p.job ? Picked : CreamDark, 14*g, 5*g).LowL(g, g, 14*g, 5*g);
            Stars(paper, p.stars, 28).LowL(16*g, 2*g, 140, 28);
            if (sel) SelectionMark(row);
            // 12-13 (QX-U r3): The crown, notification and selection tick have separate positions. 建议
            if (Attention(s, p)) Badge(row, 26*g, g);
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

        // 12-13 (QX-U r2): 三页共用可滚动区域，切换伙伴时不带入另一只的阅读位置。
        RectTransform PartyList(RectTransform area, string uid)
        {
            // 12-13 (QX-U r3): Do not fade over the growth actions when more details follow. 建议
            var list = ScrollList(area, Vector2.zero, area.rect.size, GridStep, 2 * GridStep);
            scrollPending.Add((list.GetComponentInParent<ScrollRect>(), "party/" + uid + "/" + partyTab + "/" + pendingBook, false));
            return list;
        }

        // 12-13 (QX-U r2): 明示当前食物、数量、好感与实际可获得经验，每个动作独立说明条件。 建议
        void PartyCare(RectTransform area, GameState s, PetInstance pet)
        {
            var sp = GameData.Species(pet.species);
            var st = PetMath.CalcStats(pet);
            var (fed, petted) = PetCare.CaredToday(s, pet);
            bool inP = s.party.Contains(pet.uid), home = s.player.area == "home";
            var uid = pet.uid;
            var list = PartyList(area, uid);
            // Do not include elemental treats in automatic feeding or wild pet bait.
            var foods = s.inventory.Where(x => PetCare.IsPetFood(x.id) || GameData.Item(x.id)?.element == sp.element)
                .OrderByDescending(x => x.id == sp.food).ThenBy(x => GameData.Item(x.id)?.element != null).ToList();
            var food = foods.FirstOrDefault(x => x.id == selectedFood) ?? foods.FirstOrDefault();
            bool canFeed = !fed && food != null;
            bool fav = food != null && food.id == sp.food;
            var (gain, exp) = food == null ? (0, 0) : PetCare.FeedGain(pet, food.id);
            void CelebrateCare(bool ok)
            {
                if (ok && toasts.Count > 0) Lingmu.World.GameplayFx.Celebrate(toasts[toasts.Count - 1].r);
            }
            // 12-13 (QX-U r3): Restore four gauges and the trait sheet. The number leads each gauge. 建议
            float g = GridStep, h = ControlSize;
            var profile = Rect("care profile", list);
            profile.sizeDelta = new Vector2(0, 20*g);
            var stats = new (string label, int v, int cap, Color c)[] { ("生命", st.hp, 200, Red), ("攻击", st.atk, 100, Orange), ("防御", st.def, 100, Sky), ("速度", st.spd, 100, Grass) };
            for (int i = 0; i < stats.Length; i++)
            {
                var (label, v, cap, c) = stats[i];
                // 12-13 (QW, owner feedback): 属性共用短条，右侧偏好单独成卡，等分底部操作。 建议
                Single(Label(profile, v.ToString(), FsBody, WoodDark, true, TextAlignmentOptions.Right)).TopL(0, i*5*g, 8*g, 5*g);
                Single(Label(profile, label, FsSub, Ink, true)).TopL(9*g, i*5*g, 8*g, 5*g);
                var gauge = MakeBar(profile, label, c);
                gauge.root.TopL(18*g, (i*5 + 1.5f)*g, 46*g, 2*g);
                SetBar(gauge, v / (float)cap, "");
            }
            var factsCard = SubPanel(profile, "facts card").TopR(0, 0, 48*g, 20*g);
            var facts = new (string key, string value, string icon)[]
            {
                ("探索", Explore.SkillNames.GetValueOrDefault(sp.explore, sp.explore), null),
                ("打工", PetCare.Work.GetValueOrDefault(sp.work)?.name ?? sp.work, null),
                ("最爱吃", GameData.Item(sp.food)?.name, sp.food),
            };
            for (int i = 0; i < facts.Length; i++)
            {
                var (key, value, icon) = facts[i];
                float y = -(1.5f + i * 6) * g;
                Chip(factsCard, key, i == 0 ? SeaTint : i == 1 ? Picked : RoseTint, 108, 42).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(18, y), new Vector2(108, 42));
                float x = 142;
                if (icon != null && Icon(icon)) { Art(factsCard, Icon(icon), new Vector2(0, 1), new Vector2(0, 1), new Vector2(x, y + 4), new Vector2(48, 48)); x += 56; }
                // 12-13 (QU, review round 10): Use the full remaining line after the food icon. 建议
                Single(Label(factsCard, value, FsSub, WoodDark, true, TextAlignmentOptions.Left)).TopL(x, -y, factsCard.rect.width - x - 18, 42);
            }

            // 12-13 (QX-U r3): Fit the selected snack, actual gains and next choice above the original icon keys. 建议
            var preview = ListRow(list, "food preview", h, false);
            ItemGlyph(preview, "snack", food?.id ?? sp.food).Dock(0, .5f, 0, .5f, g, 0, 9*g, 9*g);
            bool swap = foods.Count > 1 && !fed;
            string meal = food == null ? "最爱 · " + Name(sp.food) : $"{Name(food.id)} ×{food.count}" + (fav ? " · 最爱" : GameData.Item(food.id)?.element != null ? " · 同系" : "");
            string gainText = fed ? "今天喂过了 · 明天再来" : food == null ? "没有食物 · 去采浆果" : $"好感 +{gain}　经验 +{exp}";
            Single(Label(preview, meal, FsBody, WoodDark, true, TextAlignmentOptions.Left)).TopL(11*g, 0, 38*g, h);
            Single(Label(preview, gainText, FsSub, Ink, true)).TopL(50*g, 0, 38*g, h);
            if (swap)
            {
                var next = foods[(foods.IndexOf(food) + 1) % foods.Count];
                var change = Button(preview, "换食物", Cream, Ink, FsBody, () => { selectedFood = next.id; Fill("party"); });
                change.SetLabel("换食物\n" + SmallRun($"{Name(next.id)} ×{next.count}"));
                change.TopR(g, 0, 25*g, h);
            }
            var keys = Rect("care actions", list);
            keys.sizeDelta = new Vector2(0, h);
            int index = 0;
            float pitch = (area.rect.width + g) / (inP && s.party[0] == uid ? 3 : 4);
            void Key(string name, Sprite icon, Action act, string why = null, bool primary = false, string hint = null)
            {
                var key = IconPill(keys, name, icon, primary ? Yellow : Cream, why == null, act, pitch-g);
                key.TopL(index++ * pitch, 0, pitch-g, h);
                key.interactable = why == null;
                if (why != null || hint != null) key.SetLabel(name + "\n" + SmallRun(why ?? hint));
            }
            Key("摸摸", Kit("heart"), () => CelebrateCare(session.PetPet(uid)), petted ? "明天再来" : null,
                !canFeed, $"好感 +{Mathf.Min(PetCare.PetGain, PetCare.AffectionMax - pet.affection)}");
            Key("喂食", Icon(food?.id ?? sp.food), () => CelebrateCare(session.Feed(uid, food.id)),
                fed ? "明天再来" : food == null ? "先采浆果" : null, canFeed);
            if (inP)
            {
                if (s.party[0] != uid) Key("设为领队", Kit("star"), () => session.SetLead(uid));
                Key("回家休息", Kit("act_door"), () => session.LeaveParty(uid),
                    !home ? "请先回家" : s.party.Count <= 1 ? "先加入一只伙伴" : null);
            }
            else
            {
                Key("加入队伍", Kit("hud_pets"), () => session.JoinParty(uid),
                    !home ? "请先回家" : s.party.Count >= SaveRules.PartyMax ? "先空出一格" : null);
                Key(pet.job ? "停止打工" : "在家打工", Kit("act_pickaxe"), () => session.SetJob(uid, !pet.job), home ? null : "请先回家");
            }
        }

        // 12-13 (QX-U r2): 当前技能和候选书共用说明，替换前并排写明得失，进化招式不参与替换。 建议
        void PartySkills(RectTransform area, GameState s, PetInstance pet)
        {
            string uid = pet.uid;
            // 12-13 (QX-U r3): Slot lines and book comparisons share the same effects without parsing a displayed sentence.
            string Effect(SkillDef skill, bool slot = false, bool evolution = false)
            {
                var effects = new List<string>();
                if (skill.power >= 70 && (string.IsNullOrEmpty(skill.element) || skill.element == GameData.Species(pet.species).element))
                    effects.Add("提升安心");
                if (skill.effects?.Any(e => e.type == "heal") == true) effects.Add("命中回复");
                if (skill.effects?.Any(e => e.type == "stat") == true) effects.Add("减少受伤");
                // 12-13 (QX-U r3): A dual passive needs its own fourth line in a narrow skill card. 建议
                string power = skill.power > 0 ? $"威力 {skill.power}" : "状态技能";
                string uses = skill.uses.HasValue ? $"每场 {skill.uses} 次" : "次数不限";
                if (evolution) power += " · 进化";
                return power + (slot ? "\n" : " · ") + uses + (effects.Count == 0 ? "" :
                    (slot ? "\n" : "　") + "乘风 · " + string.Join(slot ? "\n" : "、", effects));
            }
            if (pendingBook != null && Inventory.CountOf(s.inventory, pendingBook) == 0) pendingBook = null;
            var list = PartyList(area, uid);
            if (pendingBook != null)
            {
                var book = pendingBook;
                var skill = GameData.Skill(Growth.BookSkill(book));
                // 12-13 (QX-U r3): Use an illustrated comparison card for the book and each eligible old skill.
                ActionLine(list, "将学会 · " + skill.name, Effect(skill) + "\n选一招替换 · 进化技能保留，消耗一本技能书",
                    "取消", () => { pendingBook = null; Fill("party"); }, icon: Icon(book));
                for (int i = 0; i < pet.skills.Count && i < PetMath.RegularSlots; i++)
                {
                    int slot = i;
                    var old = GameData.Skill(pet.skills[slot]);
                    ActionLine(list, old.name + " → " + skill.name, "失去 · " + Effect(old), "确认替换",
                        // 12-13 (QX-U r3): Retain the element badge when comparing skills.
                        () => { pendingBook = null; session.LearnSkill(uid, book, slot); }, danger: true, icon: Kit(ElementBadge(old.element)));
                }
                return;
            }
            var all = PetMath.BattleSkills(pet);
            // 12-13 (QX-U r3): Allow room for the evolved skill, retain the dashed placeholders and the book shelf. 建议
            float g = GridStep;
            var slots = Rect("skill slots", list);
            slots.sizeDelta = new Vector2(0, 23*g);
            float w = (area.rect.width - 6*g)/4;
            for (int i = 0; i < 4; i++)
            {
                float x = i*(w + 2*g);
                if (i >= all.Count)
                {
                    var empty = Panel(slots, "empty skill", Color.white, SubCardDashed, false).TopL(x, 0, w, 23*g);
                    Panel(empty, "stitches", new Color(1, 1, 1, .55f), Kit5("panel_card_dashed") ?? SlotIdle, false).rectTransform.Fill(4);
                    Single(Label(empty, "+", FsTitle, Rule, true)).TopR(g, g, 5*g, 6*g);
                    Single(Label(empty, "空技能格", FsBody, Ink, true)).TopL(g, g, w-7*g, 6*g);
                    Label(empty, "升级或用技能书\n学会新招", FsMin, Muted, false, TextAlignmentOptions.Left).Pad(2*g, 2*g, g, 7*g);
                    continue;
                }
                var id = all[i];
                var skill = GameData.Skill(id);
                bool evo = pet.evolved && id == GameData.Species(pet.species).evolution.skill;
                var card = Panel(slots, "skill " + id, Color.white, MilkCard, false).TopL(x, 0, w, 23*g);
                Panel(card, "strip", Color.Lerp(ElementColor(skill.element), Milk, .68f), FlatSmall, false).rectTransform.Fill(6);
                KitImage(card, ElementBadge(skill.element), 5*g).TopR(g, g, 5*g, 5*g);
                Single(Label(card, skill.name, FsSub, WoodDark, true, TextAlignmentOptions.Left)).TopL(2*g, g, w-9*g, 5*g);
                // 12-13 (QX-U r3): Retain the battle context and both passives at the normal type floor. 建议
                var lines = Effect(skill, true, evo).Split('\n');
                float step = (lines.Length > 3 ? 4 : 5)*g;
                for (int j = 0; j < lines.Length; j++)
                    Single(Label(card, lines[j], FsMin, Ink, false, TextAlignmentOptions.Left)).TopL(2*g, 6*g+j*step, w-3*g, step);
            }
            var books = s.inventory.Where(x => GameData.Item(x.id)?.book != null).ToList();
            if (books.Count == 0)
                ActionLine(list, "还没有技能书", "去小镇杂货铺或找远征宝箱", null, null, icon: Icon("item_book_puff"));
            bool first = true;
            foreach (var stack in books)
            {
                var id = stack.id; var skill = GameData.Skill(Growth.BookSkill(id));
                var chk = Growth.CanLearn(s, uid, id);
                string why = chk.ok ? Effect(skill) : chk.reason == "known" ? "已学会 · 换一本书" : "属性不合 · 请选择普通或同属性技能";
                ActionLine(list, Name(id) + $" ×{stack.count}", why, pet.skills.Count < PetMath.RegularSlots ? "学这个" : "选择替换", () =>
                {
                    if (pet.skills.Count < PetMath.RegularSlots) session.LearnSkill(uid, id, pet.skills.Count);
                    else { pendingBook = id; Fill("party"); }
                }, chk.ok, first, icon: Icon(id));
                if (chk.ok) first = false;
            }
        }

        // 12-13 (QX-S, save/flow): Separate the two confirmations spatially. A repeated press hits cancel, never the final action. 建议
        void ReviewRelease(string uid, Growth.ReleaseReview review, bool final)
        {
            // 12-13 (QX-U r2): 保持两次核对和互换热区，完整保留投入明细与唯一物品声明。 建议
            var card = NewBox(final ? "最后确认" : "核对伙伴", new Vector2(112 * GridStep, 94 * GridStep));
            float h = ControlSize;
            var list = List(card, Mathf.Max(h, 12 * GridStep));
            ((RectTransform)list.parent).Pad(5 * GridStep, h + 8 * GridStep, 5 * GridStep, Mathf.Max(h, 12 * GridStep));
            Note(list, review.Summary, FsBody);
            Note(list, "唯一物品 · 未绑定化形铃，绑定后不可转换", FsSub, true);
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
            // 12-13 (QX-U r2): 不将转结晶作为主操作。 建议
            var next = Button(card, final ? "确认转为结晶" : "继续核对", RoseTint, WoodDark, FsBody, Next);
            (final ? next : back).LowL(12 * GridStep, 5 * GridStep, 38 * GridStep, h);
            (final ? back : next).LowR(12 * GridStep, 5 * GridStep, 38 * GridStep, h);
        }

        // 12-13 (QX-U r2): 先展示能直接完成的一步，否则按未满足条件数排序，同数时优先进化。 建议
        void PartyGrowth(RectTransform area, GameState s, PetInstance pet)
        {
            var sp = GameData.Species(pet.species);
            var uid = pet.uid;
            bool inP = s.party.Contains(uid);
            var list = PartyList(area, uid);
            var evolution = Growth.EvolveCheck(s, uid);
            var form = Growth.FormCheck(s, uid);
            int stones = Inventory.CountOf(s.inventory, sp.evolution.stone);
            int crystals = Growth.CrystalsOf(s, pet.species), need = Growth.StarCost(pet.stars);
            // 12-13 (QX-U r3): Keep the next recommendation and original rule callbacks on the three growth cards. 建议
            float g = GridStep, h = ControlSize;
            int missing = (pet.level < PetMath.EvolveLevel ? 1 : 0) + (pet.affection < PetMath.EvolveAffection ? 1 : 0) + (stones == 0 ? 1 : 0);
            var choices = new List<(int rank, int column)>();
            if (!pet.evolved) choices.Add((evolution.ok ? 0 : Mathf.Max(1, missing), 0));
            if (pet.stars < 5) choices.Add((crystals >= need ? 0 : 1, 1));
            if (!string.IsNullOrEmpty(sp.humanForm) && !form.unlocked) choices.Add((form.missing.Count, 2));
            int next = choices.Count == 0 ? -1 : choices.OrderBy(x => x.rank).First().column;
            var stages = Rect("growth stages", list);
            // Keep the three conditions and their tap targets in separate rows. Short screens
            // scroll the stack with PartyList, with a smaller card around each illustration.
            float colH = 33*g + h, rowPitch = 5*g, rowH = 4.5f*g;
            bool split = colH > area.rect.height + .01f;
            stages.sizeDelta = new Vector2(0, colH);
            float pitch = (area.rect.width + 2*g)/3, width = pitch - 2*g;
            (RectTransform col, RectTransform head) Column(int i, string title)
            {
                var col = (split ? Rect("column", stages) : SubPanel(stages, "column").rectTransform)
                    .TopL(i*pitch, 0, width, colH);
                var head = split ? SubPanel(col, "stage card").TopL(0, 0, width, i == 1 ? 18*g : 16*g) : col;
                Chip(head, (next == i ? "下一步 · " : "") + title,
                    next == i ? Picked : CreamDark, width-2*g, 5*g).TopL(g, g, width-2*g, 5*g);
                return (col, head);
            }
            void Requirement(RectTransform col, int line, bool ok, string text)
            {
                var pill = Panel(col, "condition", ok ? LeafTint : RoseTint, Capsule, false).TopL(g, 16.5f*g + line*rowPitch, width-2*g, rowH);
                float mark = Mathf.Min(4*g, rowH - .5f*g);
                KitImage(pill, ok ? "badge_check_yellow" : "badge_lock_circle", mark).TopL(.5f*g, (rowH - mark)/2, mark, mark);
                Single(Label(pill, text, FsSub, ok ? Hex("3E6033") : Hex("863524"), true, TextAlignmentOptions.Left)).Pad(5*g, 0, g, 0);
            }
            void Act(RectTransform col, int i, string label, bool enabled, Action action, float offset = 0)
            {
                var key = Button(col, label, enabled && next == i ? Yellow : Cream, WoodDark, FsBody, action);
                key.LowL(g + offset, g, width - 2*g - offset, h);
                key.interactable = enabled;
            }
            var (evo, evoHead) = Column(0, pet.evolved ? "已进化" : "进化 → " + sp.evolution.name);
            KitGlyph(evoHead, "before", SpeciesSprite(pet.species)).TopL(4*g, 6*g, 10*g, 10*g);
            Single(Label(evoHead, "→", FsHeading, Ink)).TopL(15*g, 6*g, 6*g, 10*g);
            var silhouette = KitGlyph(evoHead, "after", Resources.Load<Sprite>($"UI/Portraits/portrait_{pet.species}_evo") ??
                Resources.Load<Sprite>($"Icons/Pets/pet_{pet.species}_evo"));
            if (!pet.evolved) silhouette.color = Hex("6B5140", .68f);
            silhouette.TopR(4*g, 6*g, 10*g, 10*g);
            if (!pet.evolved)
            {
                Requirement(evo, 0, pet.level >= PetMath.EvolveLevel, $"等级 {pet.level}/{PetMath.EvolveLevel} · 对战");
                Requirement(evo, 1, pet.affection >= PetMath.EvolveAffection, $"好感 {pet.affection}/{PetMath.EvolveAffection} · 照顾");
                Requirement(evo, 2, stones > 0, $"{Name(sp.evolution.stone)} {stones}/1");
                void Back() => OpenParty("growth", uid);
                void Source() => Ask(Name(sp.evolution.stone), "从家园码头出发，去远征岛找宝箱。开出的进化石种类不固定。", "知道了", Back, Back);
                float offset = stones == 0 && h <= 17*g ? (width-g)/2 : 0;
                if (offset > 0) Button(evo, "进化石来源", Cream, WoodDark, FsSub, Source).LowL(g, g, offset-g, h);
                else if (stones == 0) ActionLine(list, Name(sp.evolution.stone), "远征岛宝箱", "进化石来源", Source, icon: Icon(sp.evolution.stone));
                Act(evo, 0, "进化", evolution.ok, () =>
                {
                    int oldHP = PetMath.CalcStats(pet).hp;
                    session.Evolve(uid); var p = s.Pet(uid);
                    if (p != null && p.evolved) EvolveCeremony.Play(transform, p, () =>
                    {
                        if (this) Celebrate(PetSprite(p), "进化成功！", $"{PetMath.DisplayName(p)}学会了「{GameData.Skill(sp.evolution.skill).name}」\n生命上限 {oldHP} → {PetMath.CalcStats(p).hp}");
                    });
                }, offset);
            }
            else Label(evo, sp.evolution.name + "\n学会了「" + GameData.Skill(sp.evolution.skill).name + "」", FsBody, Ink, true).TopL(g, 17*g, width-2*g, 14*g);

            // 12-13 (QX-U r3): Crystals belong with the star bar. Conversion remains a separate reviewed transaction. 建议
            var (star, starHead) = Column(1, "星级");
            Stars(starHead, pet.stars, 5*g).Dock(.5f, 1, .5f, 1, 0, -7*g, 25*g, 5*g);
            if (pet.stars < 5)
            {
                Single(Label(starHead, "结晶", FsMin, Ink, true)).TopL(g, 13*g, 7*g, 5*g);
                var bar = MakeBar(starHead, "crystals", Hex("b9a0d0"));
                bar.root.TopL(8*g, 14*g, width - 21*g, 3*g);
                SetBar(bar, crystals / (float)need, "");
                Single(Label(starHead, $"{crystals}/{need}", FsSub, Ink, true)).TopR(g, 13*g, 11*g, 5*g);
                var detail = crystals >= need ? $"消耗 {need} 颗结晶\n伙伴会留在身边" : $"还差 {need-crystals} 颗结晶\n结识同种伙伴可得";
                Label(star, detail, FsSub, WoodDark, true).TopL(g, 19*g, width-2*g, 11*g);
                Act(star, 1, $"升至 {pet.stars+1} 星", crystals >= need, () =>
                {
                    if (!Growth.StarUp(s, uid).ok) return;
                    session.AfterAction(); Celebrate(PetSprite(pet), $"升到 {pet.stars} 星！", $"{PetMath.DisplayName(pet)}成长得更快了");
                });
            }
            else Label(star, "星级已满", FsBody, Ink, true).TopL(g, 19*g, width-2*g, 11*g);

            // 12-13 (QX-U r3): Put the unique bell and the quest source inside the transformation panel. 建议
            var (formCard, formHead) = Column(2, "化形");
            if (string.IsNullOrEmpty(sp.humanForm))
                Label(formHead, "这只伙伴不会化形哦。\n焰尾狐可以学习化形。", FsSub, WoodDark).Pad(g, g, g, 7*g);
            else if (form.unlocked)
            {
                Label(formHead, "化形铃已绑定\n变身不改变属性", FsSub, Ink, true).TopL(g, split ? 6*g : 10*g, width-2*g, split ? 10*g : 16*g);
                Act(formCard, 2, pet.form == "human" ? "变回原形" : "变成人形", true, () => session.ToggleForm(uid));
            }
            else
            {
                int bells = Inventory.CountOf(s.inventory, "item_fox_bell");
                Label(formHead, form.ok ? "消耗并绑定唯一化形铃" : "露米的委托\n「焰尾狐的心愿」", FsSub, WoodDark, true)
                    .TopL(g, 6*g, width-2*g, 10*g);
                Requirement(formCard, 0, pet.evolved, pet.evolved ? "已经进化" : "先完成进化");
                Requirement(formCard, 1, pet.affection >= 100, $"好感 {pet.affection}/100");
                Requirement(formCard, 2, bells > 0, $"化形铃 {bells}/1");
                Act(formCard, 2, "学会化形", form.ok, () =>
                {
                    session.UnlockForm(uid);
                    if (Growth.FormCheck(s, uid).unlocked) Celebrate(Portrait(pet.species, true, "human") ??
                        Resources.Load<Sprite>($"Icons/Pets/pet_{pet.species}_human") ?? PetSprite(pet), "学会化形了！", "叮铃——在「养成」页可以随时变身");
                });
            }
            // 12-13 (QX-U r3): Keep the learned move and actual consumption below the comparison. 建议
            if (!pet.evolved) ActionLine(list, "进化后学会 · " + GameData.Skill(sp.evolution.skill).name,
                "进化消耗 " + Name(sp.evolution.stone) + " ×1", null, null, icon: Icon(sp.evolution.stone));

            // 12-13 (QX-U r2): 转结晶单列，保留绑定、队伍限制及原有双确认，不占升星键。 建议
            if (s.pets.Count(x => x.species == pet.species) > 1 || pet.canTransform || pet.form == "human")
            {
                Panel(list, "rule", Rule, FlatSmall, false).rectTransform.sizeDelta = new Vector2(0, 2);
                string block = pet.canTransform || pet.form == "human" ? "绑定了唯一化形铃 · 不可转换，请保留" :
                    inP && s.player.area != "home" ? "请先回家" : inP && s.party.Count <= 1 ? "请先加入另一只伙伴" : null;
                var review = new Growth.ReleaseReview(s, uid);
                ActionLine(list, "不可恢复 · " + PetMath.DisplayName(pet), block ?? "失去伙伴与养成投入 · 先核对下方清单",
                    "核对转结晶", () => ReviewRelease(uid, review, false), block == null, danger: true);
                if (block == null) Note(list, review.Summary + "\n唯一物品 · 未绑定化形铃");
            }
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

        static string NextFieldStudy(GameState s, string species)
        {
            foreach (var task in GameData.Tasks)
            {
                if (task.id == "dex_fav_feed") continue;
                var (count, claimed) = Growth.Research(s, species, task.id);
                if (count == 0 && !claimed) return task.desc;
            }
            return null;
        }
        void FillResearch()
        {
            var s = session.S;
            var species = selectedDex;
            string shard = Name(Growth.Shard(species));
            float g = GridStep;
            var b = NewBox(GameData.Species(species).name + " · 研究", new Vector2(144*g, 98*g));
            Button(b, "返回图鉴", Cream, WoodDark, FsBody, () => Open("dex")).TopR(ControlSize + 3*g, 0, 25*g, ControlSize);
            var list = List(b, Mathf.Max(ControlSize, 12*g));
            scrollPending.Add((list.GetComponentInParent<ScrollRect>(), "research", false));
            var next = NextFieldStudy(s, species);
            if (next != null) Note(list, "下次远征 · " + next, FsBody);
            bool primary = true;
            foreach (var task in GameData.Tasks)
            {
                var (count, claimed) = Growth.Research(s, species, task.id);
                bool ready = count > 0 && !claimed;
                string title = $"{task.label}　{Math.Min(1, count)}/1　·　{shard} ×{task.shards}";
                ActionLine(list, title, task.desc, claimed ? "已领取" : ready ? "领取" : "未完成", () =>
                {
                    if (!Growth.ClaimResearch(s, species, task.id).ok) return;
                    GameAudio.Play("quest");
                    session.AfterAction($"{shard} ×{task.shards} 已存入家园仓库");
                    session.Save();
                }, ready, ready && primary, icon: claimed ? Kit("badge_check_yellow") : Icon(Growth.Shard(species)));
                if (ready) primary = false;
            }
            Note(list, "碎片存进家园仓库，在家园制作页合成进化石。");
        }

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
            if (dSeen)
            {
                int ready = GameData.Tasks.Count(task => Growth.Research(s, d.id, task.id) is (> 0, false));
                var research = Button(b, ready > 0 ? $"研究 · {ready} 项可领" : "查看研究", ready > 0 ? Yellow : Cream,
                    WoodDark, FsBody, () => Open("research"));
                research.TopR(Target + 3*GridStep, 0, 36*GridStep, Target);
            }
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
            if (dSeen && NextFieldStudy(s, d.id) is string study)
                text = $"<color=#315E48>下次远征 · {study}</color>\n" + text.Replace("\n\n", "\n");
            var t = Label(info, text, FsSub, Ink, false, TextAlignmentOptions.TopLeft);
            // 12-13 (QW, owner feedback): 图鉴与队伍等宽，三列卡片和资料栏留出固定间隙。 建议
            t.Dock(.5f, 1, .5f, 1, 0, ty, info.rect.width - 6 * GridStep, info.rect.height - 3 * GridStep + ty); t.richText = true;
            t.enableAutoSizing = true; t.fontSizeMin = FsMin; t.fontSizeMax = FsSub * TextScale;
        }
    }

    // Both cards use a foot pivot. The same slow pulse survives a tab switch
    // without distorting the illustration or advancing the game's random stream.
    public class PortraitBreath : MonoBehaviour
    {
        void Update()
        {
            transform.localScale = Vector3.one * (1 + .009f * Mathf.Sin(Time.unscaledTime * 1.9f));
        }
    }
}
