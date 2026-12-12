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
        static Sprite PetSprite(PetInstance p) => Portrait(p.species, p.evolved, p.form)
            ?? Resources.Load<Sprite>("Icons/Pets/pet_" + p.species + (p.form == "human" ? "_human" : p.evolved ? "_evo" : "")) ?? Resources.Load<Sprite>("Icons/Pets/pet_" + p.species);
        static Sprite SpeciesSprite(string sp, bool evolved = false) => Portrait(sp, evolved)
            ?? (evolved ? Resources.Load<Sprite>($"Icons/Pets/pet_{sp}_evo") : null) ?? Resources.Load<Sprite>("Icons/Pets/pet_" + sp);
        // 11-28 owner: the partner panel looked cheapest, the 3D model "在那个面板里非常突兀". Hand-painted portraits (Codex, in
        // the v4 UI style, checked against each pet's original art) stand large on the card instead; the 3D stage stays only
        // as a fallback for a pet without one.
        static Sprite Portrait(string sp, bool evolved = false, string form = null) =>
            Resources.Load<Sprite>("UI/Portraits/portrait_" + sp + (form == "human" ? "_human" : evolved ? "_evo" : ""))   // the human form needs the evolution: check it first (audit #27)
            ?? Resources.Load<Sprite>("UI/Portraits/portrait_" + sp);

        // a portrait standing on a soft shadow, breathing a little, a touch out of the card's top-left corner
        Image StandingPortrait(RectTransform info, Sprite art, Vector2 pos, float size)
        {
            var shadow = Panel(info, "portrait shadow", Hex("6b5a44", .22f), SoftBlob, false).rectTransform;
            shadow.Place(new Vector2(0, 1), new Vector2(.5f, .5f), pos + new Vector2(size * .5f, -size * .93f), new Vector2(size * .7f, size * .12f));
            var img = Art(info, art, new Vector2(0, 1), new Vector2(.5f, 0), pos + new Vector2(size * .5f, -size * .97f), Vector2.one * size);
            img.gameObject.AddComponent<PortraitBreath>();
            return img;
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
            ScrollFade.Add(sr, Hex("fbf6ea"));
            return content;
        }

        Button IconPill(RectTransform parent, string label, Sprite icon, Color bg, bool on, Action act, float width)
        {
            var b = Button(parent, label, on ? bg : Cream, WoodDark, FsSub, act);
            ((RectTransform)b.transform).sizeDelta = new Vector2(width, TouchMin);
            if (icon)
            {
                var img = Rect("icon", b.transform).Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(18, 2), new Vector2(44, 44)).gameObject.AddComponent<Image>();
                img.sprite = icon; img.preserveAspect = true; img.raycastTarget = false;
                // 12-12 (QR, review round 9): Protect the five-character care labels from wrapping into the icon gutter. 建议
                var labelText = b.GetComponentInChildren<TextMeshProUGUI>();
                labelText.Pad(64, 10, 10, 2);
                labelText.enableAutoSizing = true; labelText.fontSizeMin = FsMin; labelText.fontSizeMax = FsSub * TextScale;
            }
            return b;
        }

        // ---------- partners ----------
        void FillParty()
        {
            var s = session.S;
            var b = NewBox("伙伴", new Vector2(1660, 920));
            if (selectedPet == null || s.Pet(selectedPet) == null) { selectedPet = s.party.FirstOrDefault() ?? s.pets.FirstOrDefault()?.uid; pendingBook = null; }
            // 12-12 (QR, review round 9): Keep the dex action in the header clear of the roster and align it with the title. 建议
            var dex = IconPill(b, $"图鉴 {Growth.DexCount(s)}/{GameData.Pets.Count}", Kit("hud_dex"), Cream, true, () => Open("dex"), 282);
            dex.TopL(190, 4, 282, TouchMin);

            var list = ScrollList(b, new Vector2(36, -112), new Vector2(540, 774));
            void Header(string text)
            {
                var h = Rect("header", list); h.sizeDelta = new Vector2(0, 44);
                var t = Label(h, text, FsSub, Muted, true, TextAlignmentOptions.BottomLeft); t.rectTransform.Fill(); t.rectTransform.offsetMin = new Vector2(10, 4);
            }
            var party = s.party.Select(s.Pet).Where(p => p != null).ToList();
            var home = s.pets.Where(p => !s.party.Contains(p.uid)).ToList();
            Header($"队伍 {party.Count}/{SaveRules.PartyMax}");
            foreach (var p in party) PetRow(list, s, p);
            for (int i = party.Count; i < SaveRules.PartyMax; i++) EmptyPartyRow(list, home.Count > 0);
            if (home.Count > 0) { Header($"在家 {home.Count}"); foreach (var p in home) PetRow(list, s, p); }

            var pet = s.Pet(selectedPet);
            if (pet == null) return;
            var sp = GameData.Species(pet.species);
            var info = SubPanel(b, "info", Color.white, false).rectTransform.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-36, -112), new Vector2(1028, 774));

            var portrait = Portrait(pet.species, pet.evolved, pet.form);
            // storybook open meadow stage with painted turf pad under 2D portrait (or 3D fallback)
            var well = SubPanel(info, "well", Color.Lerp(ElementColor(sp.element), Cream, 0.72f), false).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(18, -10), new Vector2(272, 232));
            if (portrait)
            {
                well.GetComponent<Image>().enabled = false;
                var aura = Panel(well, "aura", Color.Lerp(ElementColor(sp.element), Color.white, 0.62f), SoftBlob, false).rectTransform;
                aura.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 8), new Vector2(266, 224));
            }
            if (FrameArt("pet_turf_pad") is Sprite turf)
            {
                var tf = Rect("turf", well).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 2), new Vector2(262, 146)).gameObject.AddComponent<Image>();
                tf.sprite = turf; tf.preserveAspect = true; tf.raycastTarget = false;
            }
            // 12-12 (QR, review round 9): Keep the portrait inside the card and land its feet on the pad. 建议
            if (portrait) StandingPortrait(info, portrait, new Vector2(22, 12), 246);
            else
            {
                var stage = PetStage.Create(well, "pet3d"); stage.Turnable = true;
                ((RectTransform)stage.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 12), new Vector2(260, 270));
                if (!stage.Show(PetStage.KeyFor(pet.species, pet.evolved, pet.form), -22)) { Destroy(stage.gameObject); Art(well, PetSprite(pet), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 10), new Vector2(204, 204)); }
            }

            float px = 298;
            // 12-12 (QR, review round 9): Distinguish the pet name from level, using the standard heading size. 建议
            var name = Label(info, $"{PetMath.DisplayName(pet)}  <size=32>Lv.{pet.level}</size>", FsTitle, WoodDark, true, TextAlignmentOptions.Left);
            name.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(px, -14), new Vector2(1004 - px, 56));
            KitImage(info, ElementBadge(sp.element), 46).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(px, -74), new Vector2(46, 46));
            // 12-12 (QR, review round 9): Match the starter's light element chip. 建议
            Chip(info, sp.element + "属性", Color.Lerp(ElementColor(sp.element), Milk, .56f), 112, 42).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(px + 54, -76), new Vector2(112, 42));
            var nat = GameData.Natures.TryGetValue(pet.nature ?? "gentle", out var nd) ? nd : null;
            if (nat != null) Chip(info, nat.name, Hex("e4d6bb"), 96, 42).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(px + 178, -76), new Vector2(96, 42));
            Stars(info, pet.stars, 36).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(px + 290, -80), new Vector2(180, 36));
            if (pet.shiny) Chip(info, "异色", Hex("b9a0d0"), 80, 40).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(px + 484, -78), new Vector2(80, 40));
            bool max = pet.level >= PetMath.MaxLevel;
            void BarRow(float y, string icon, string label, Color c, float frac, string text)
            {
                KitImage(info, icon, 32).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(px, y + 2), new Vector2(32, 32));
                Label(info, label, FsSub, Ink, true, TextAlignmentOptions.Left).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(px + 40, y + 4), new Vector2(76, 36));
                var bar = MakeBar(info, label, c); bar.root.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(px + 116, y + 4), new Vector2(468, 26));
                SetBar(bar, frac, "");
                var val = Single(Label(info, text, FsMin, WoodDark, true, TextAlignmentOptions.Left));
                val.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(px + 596, y + 4), new Vector2(118, 34));
            }
            BarRow(-136, "sparkle", "经验", Sky, max ? 1 : pet.exp / (float)PetMath.ExpToNext(pet.level), max ? "满级" : $"{pet.exp}/{PetMath.ExpToNext(pet.level)}");
            BarRow(-184, "heart", "好感", Hex("f08aa0"), pet.affection / 100f, $"{pet.affection}/100");

            // 12-12 (QR, review round 9): Spread the three tabs evenly across the panel and tint the visible face when pressed. 建议
            var tabBody = SubPanel(info, "tab body", Cream, false).TopL(20, 322, 988, 434);
            var tabs = new[] { ("care", "照顾", "heart"), ("skills", "技能", "sparkle"), ("growth", "养成", "orn_sprout") };
            for (int i = 0; i < tabs.Length; i++)
            {
                var (key, label, icon) = tabs[i];
                bool active = partyTab == key;
                var hit = Panel(info, "tab " + key, Color.clear, FlatSmall);
                hit.TopL(26 + i * 328, 222, 320, 104);
                var face = Panel(hit.transform, "face", Color.white, active ? TabOn : TabOff, false);
                face.Middle(0, active ? 2 : -4, 306, active ? 88 : 76);
                KitClick(hit, () => { partyTab = key; pendingBook = null; Fill("party"); }, face);
                KitImage(face.transform, icon, 42).Middle(-46, 0, 42, 42);
                Single(Label(face.transform, label, FsSub, active ? WoodDark : Muted, active)).Middle(30, 0, 112, 44);
                bool dot = key == "skills" ? CanLearnAny(s, pet) : key == "growth" && GrowthReady(s, pet);
                if (dot) { var d = Panel(hit.transform, "dot", Color.white, Kit5("dot_red") ?? Circle, false).rectTransform.Place(new Vector2(1, 1), new Vector2(0.5f, 0.5f), new Vector2(-12, active ? -10 : -20), new Vector2(24, 24)); if (!Kit5("dot_red")) d.GetComponent<Image>().color = Red; UiMotion.Pulse(d, 0.12f); }
            }
            tabBody.SetAsLastSibling();
            var area = Rect("tab", tabBody); area.Fill(); area.offsetMin = new Vector2(18, 16); area.offsetMax = new Vector2(-18, -16);
            switch (partyTab)
            {
                case "skills": PartySkills(area, s, pet); break;
                case "growth": PartyGrowth(area, s, pet); break;
                default: PartyCare(area, s, pet); break;
            }
        }

        // 12-12 (QR, review round 9): Use quiet recessed rows for vacancies. Give the complete join hint two lines when needed. 建议
        void EmptyPartyRow(RectTransform list, bool anyoneHome)
        {
            var row = Panel(list, "empty slot", Color.white, SubCardDashed, false).rectTransform;
            row.sizeDelta = new Vector2(0, 146);
            var ring = Panel(row, "paw well", Milk, FlatCircle, false).Dock(0, .5f, 0, .5f, 22, 0, 80, 80);
            KitImage(ring, "hud_pets", 44).Middle(0, 0, 44, 44);
            Label(row, "空位", FsBody, Ink, true, TextAlignmentOptions.Left).TopL(124, 10, 394, 46);
            Label(row, anyoneHome ? "选一只在家的伙伴，点「加入队伍」" : "去远征岛结识更多伙伴吧", FsMin, Muted, false, TextAlignmentOptions.Left)
                .TopL(124, 54, 394, 82);
        }

        void PetRow(RectTransform list, GameState s, PetInstance p)
        {
            var uid = p.uid; bool sel = uid == selectedPet, inParty = s.party.Contains(uid);
            var sp = GameData.Species(p.species);
            // 12-12 (QR, review round 9): Use subtle elemental paper and roomier portrait rows for actual pets. 建议
            var row = Cell(list, "row " + uid, Color.Lerp(ElementColor(sp.element), Milk, .90f), sel, () => { if (selectedPet != uid) pendingBook = null; selectedPet = uid; Fill("party"); }).rectTransform;
            row.sizeDelta = new Vector2(0, 146);
            Art(row, PetSprite(p), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(14, 0), new Vector2(110, 110));
            var n = Label(row, PetMath.DisplayName(p), FsBody, WoodDark, true, TextAlignmentOptions.Left); n.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(132, -18), new Vector2(230, 50));
            n.textWrappingMode = TextWrappingModes.NoWrap; n.overflowMode = TextOverflowModes.Ellipsis;
            // 12-12 (QR, review round 9): Align the level and attribute with the name centre. 建议
            var lv = Label(row, $"Lv.{p.level}", FsSub, Ink, true, TextAlignmentOptions.Right); lv.rectTransform.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-64, -20), new Vector2(110, 44));
            KitImage(row, ElementBadge(sp.element), 42).rectTransform.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-14, -20), new Vector2(42, 42));
            string state = inParty ? (s.party[0] == uid ? "领队" : "队伍中") : p.job ? "打工中" : "在家";
            // 12-12 (QR, review round 9): Keep role chips soft and leave the strongest accent for selection. 建议
            Chip(row, state, inParty ? Hex("dceacb") : p.job ? Picked : CreamDark, 100, 40).Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(132, 16), new Vector2(100, 40));
            Stars(row, p.stars, 28).Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(246, 22), new Vector2(140, 28));
            if (p.shiny) Chip(row, "异色", Hex("b9a0d0"), 72, 38).Place(new Vector2(1, 0), new Vector2(1, 0), new Vector2(-14, 16), new Vector2(72, 38));
            if (Attention(s, p)) { var d = Panel(row, "dot", Color.white, Kit5("dot_red") ?? Circle, false).rectTransform.Place(new Vector2(0, 1), new Vector2(0.5f, 0.5f), new Vector2(20, -20), new Vector2(24, 24)); if (!Kit5("dot_red")) d.GetComponent<Image>().color = Red; UiMotion.Pulse(d, 0.12f); }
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
            var stats = new (string label, int v, int cap, Color c)[] { ("生命", st.hp, 200, Hex("e5806a")), ("攻击", st.atk, 100, Orange), ("防御", st.def, 100, Sky), ("速度", st.spd, 100, Grass) };
            for (int i = 0; i < stats.Length; i++)
            {
                var (label, v, cap, c) = stats[i];
                float y = -8 - i * 48;
                Label(area, label, FsSub, Ink, true, TextAlignmentOptions.Left).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(12, y), new Vector2(76, 38));
                var bar = MakeBar(area, label, c); bar.root.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(92, y - 6), new Vector2(290, 26));
                SetBar(bar, v / (float)cap, "");
                var num = Single(Label(area, v.ToString(), FsSub, WoodDark, true, TextAlignmentOptions.Left));
                num.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(396, y), new Vector2(72, 38));
            }
            var factsCard = SubPanel(area, "facts card", Color.white, false).rectTransform.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-4, -4), new Vector2(458, 198));
            var facts = new (string key, string value, string icon)[]
            {
                ("探索", Explore.SkillNames.GetValueOrDefault(sp.explore, sp.explore), null),
                ("打工", PetCare.Work.GetValueOrDefault(sp.work)?.name ?? sp.work, null),
                ("最爱吃", GameData.Item(sp.food)?.name, sp.food),
            };
            for (int i = 0; i < facts.Length; i++)
            {
                var (key, value, icon) = facts[i];
                float y = -16 - i * 58;
                Chip(factsCard, key, Hex("e4d6bb"), 108, 42).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(18, y), new Vector2(108, 42));
                float x = 142;
                if (icon != null && Icon(icon)) { Art(factsCard, Icon(icon), new Vector2(0, 1), new Vector2(0, 1), new Vector2(x, y + 4), new Vector2(48, 48)); x += 56; }
                Single(Label(factsCard, value, FsSub, WoodDark, true, TextAlignmentOptions.Left)).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(x, y), new Vector2(440 - x, 42));
            }

            var (fed, petted) = PetCare.CaredToday(s, pet);
            bool inP = s.party.Contains(pet.uid), home = s.player.area == "home";
            var uid = pet.uid;
            var tip = Label(area, (petted ? "" : "摸摸：好感 +2。") + (fed ? "喂食、打工都会给一点经验" : "每天喂一次涨好感，还能加经验"), FsMin, Muted, false, TextAlignmentOptions.Left);
            tip.rectTransform.Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(10, 102), new Vector2(930, 38));
            int k = 0;
            void B(string label, Sprite icon, bool on, Action a, Color bg)
            {
                var x = IconPill(area, label, icon, bg, on, a, 224); x.interactable = on;
                ((RectTransform)x.transform).Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(6 + k++ * 236, 4), new Vector2(224, TouchMin));
            }
            B(petted ? "今天摸过了" : "摸摸", Kit("heart"), !petted, () => { if (session.PetPet(uid) && toasts.Count > 0) Lingmu.World.GameplayFx.Celebrate(toasts[toasts.Count - 1].r); }, Hex("f6c9cf"));   // + F5 celebration
            var food = PetCare.FoodsInBag(s).OrderByDescending(x => x.id == sp.food).FirstOrDefault();
            B(fed ? "今天喂过了" : food == null ? "没有食物" : $"喂{GameData.Item(food.id).name}", food != null ? Icon(food.id) : Icon(sp.food), !fed && food != null, () => { if (session.Feed(uid, food.id) && toasts.Count > 0) Lingmu.World.GameplayFx.Celebrate(toasts[toasts.Count - 1].r); }, Yellow);   // + F5 celebration (once, even with a level-up)
            if (inP) { if (s.party[0] != pet.uid) B("设为领队", Kit("star"), true, () => session.SetLead(uid), Grass); }
            else B("加入队伍", Kit("hud_pets"), home && s.party.Count < SaveRules.PartyMax, () => session.JoinParty(uid), Grass);
            if (inP) B("回家休息", Kit("act_door"), home && s.party.Count > 1, () => session.LeaveParty(uid), CreamDark);
            else B(pet.job ? "停止打工" : "在家打工", Kit("act_pickaxe"), home, () => session.SetJob(uid, !pet.job), CreamDark);
        }

        void SkillCard(RectTransform parent, string skillId, Vector2 pos, float width, string tag, string button = null, Action onClick = null)
        {
            var sk = GameData.Skill(skillId);
            // 12-12 (QR, review round 9): Use pale elemental washes on the shared card surface. 建议
            var card = Panel(parent, "skill " + skillId, Color.Lerp(ElementColor(sk.element), Milk, .84f), FlatRound, false).rectTransform;
            card.Place(new Vector2(0, 1), new Vector2(0, 1), pos, new Vector2(width, button != null ? 240 : 152));
            Panel(card, "strip", ElementColor(sk.element), FlatSmall, false).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(10, -12), new Vector2(9, button != null ? 120 : 128));
            KitImage(card, ElementBadge(sk.element), 40).rectTransform.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-12, -12), new Vector2(40, 40));
            var n = Single(Label(card, sk.name, FsBody, WoodDark, true, TextAlignmentOptions.Left)); n.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(28, -10), new Vector2(width - 84, 48));
            string power = sk.power > 0 ? $"威力 <b>{sk.power}</b>" : "状态技能";
            // 12-12 (QR, review round 9): Fit the original usage and evolution text on one line below power. 建议
            var d = Label(card, power + "\n" + (sk.uses == null ? "次数不限" : $"每场 {sk.uses} 次") + (tag != null ? $"　<color=#b07a2a>{tag}</color>" : ""), FsMin, Ink, false, TextAlignmentOptions.TopLeft);
            d.TopL(22, 56, width - 28, 88); d.richText = true;
            d.enableAutoSizing = true; d.fontSizeMin = 22; d.fontSizeMax = FsMin;
            if (button == null) return;
            // 12-12 (QR, review round 9): Keep the replacement action as tall as other skill controls. 建议
            var bt = Button(card, button, Yellow, WoodDark, FsSub, onClick); ((RectTransform)bt.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 10), new Vector2(width - 30, TouchMin));
        }

        void PartySkills(RectTransform area, GameState s, PetInstance pet)
        {
            var uid = pet.uid;
            if (pendingBook != null && Inventory.CountOf(s.inventory, pendingBook) > 0)
            {
                var newSkill = GameData.Skill(Growth.BookSkill(pendingBook));
                var ask = Label(area, $"学会「{newSkill.name}」，要忘掉哪个技能？", FsBody, WoodDark, true, TextAlignmentOptions.Left); ask.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(6, 0), new Vector2(740, 48));
                var cancel = Button(area, "取消", Cream, WoodDark, FsSub, () => { pendingBook = null; Fill("party"); }); ((RectTransform)cancel.transform).Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(0, 6), new Vector2(180, TouchMin));
                for (int i = 0; i < pet.skills.Count && i < PetMath.RegularSlots; i++)
                {
                    int slot = i; var book = pendingBook;
                    SkillCard(area, pet.skills[i], new Vector2(i * 318, -110), 304, null, "忘掉它", () => { pendingBook = null; session.LearnSkill(uid, book, slot); });
                }
                return;
            }
            pendingBook = null;
            var all = PetMath.BattleSkills(pet);
            float w = 228;
            for (int i = 0; i < all.Count; i++) SkillCard(area, all[i], new Vector2(i * (w + 13), 0), w, pet.evolved && i == all.Count - 1 ? "进化技能" : null);
            for (int i = all.Count; i < 4; i++)
            {
                var slot = Panel(area, "empty skill", Color.white, SubCardDashed, false).rectTransform;
                slot.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(i * (w + 13), 0), new Vector2(w, 152));
                Label(slot, "空技能格", FsBody, Ink, true, TextAlignmentOptions.Left).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(20, -14), new Vector2(w - 30, 44));
                Label(slot, "升级或用技能书\n学会新招", FsMin, Muted, false, TextAlignmentOptions.TopLeft).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(20, -60), new Vector2(w - 24, 84));
            }
            var books = s.inventory.Where(x => GameData.Item(x.id)?.book != null).ToList();
            if (books.Count == 0)
            {
                var none = Label(area, "背包里没有技能书。\n小镇杂货铺每天卖 2 本，远征的宝箱也能开出来。", FsSub, Muted, false, TextAlignmentOptions.TopLeft);
                none.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(6, -174), new Vector2(930, 120));
                return;
            }
            var list = ScrollList(area, new Vector2(0, -166), new Vector2(952, 234), 8);
            foreach (var st in books)
            {
                var id = st.id; var sk = GameData.Skill(Growth.BookSkill(id));
                var chk = Growth.CanLearn(s, uid, id);
                string why = chk.ok ? (sk.power > 0 ? $"{sk.element} · 威力 {sk.power}" : "状态技能") : chk.reason switch { "element" => $"属性不合：{GameData.Species(pet.species).element}属性只能学{GameData.Species(pet.species).element}、普通或状态技能", "known" => "已经会了", _ => "学不了" };
                // 12-12 (QR, review round 9): Separate learn buttons vertically and give long skill restrictions a distinct line. 建议
                var row = SubPanel(list, "book", Color.white, false).rectTransform; row.sizeDelta = new Vector2(0, 146);
                var icon = Rect("icon", row).Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(14, 0), new Vector2(82, 82)).gameObject.AddComponent<Image>(); icon.sprite = Icon(id); icon.preserveAspect = true; icon.raycastTarget = false; icon.enabled = icon.sprite;
                var n = Label(row, $"{GameData.Item(id).name} ×{st.count}", FsBody - 2, WoodDark, true, TextAlignmentOptions.Left); n.rectTransform.Fill(); n.rectTransform.offsetMin = new Vector2(110, 82); n.rectTransform.offsetMax = new Vector2(-230, -6);
                var d = Label(row, why, FsMin, chk.ok ? Ink : Hex("b0543f"), false, TextAlignmentOptions.Left); d.rectTransform.Fill(); d.rectTransform.offsetMin = new Vector2(110, 8); d.rectTransform.offsetMax = new Vector2(-230, -62);
                var bt = Button(row, "学这个", chk.ok ? Yellow : Cream, WoodDark, FsSub, () =>
                {
                    if (pet.skills.Count < PetMath.RegularSlots) session.LearnSkill(uid, id, pet.skills.Count);
                    else { pendingBook = id; Fill("party"); }
                });
                bt.interactable = chk.ok;
                ((RectTransform)bt.transform).Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-12, 0), new Vector2(200, TouchMin));
            }
        }

        void PartyGrowth(RectTransform area, GameState s, PetInstance pet)
        {
            var sp = GameData.Species(pet.species);
            var uid = pet.uid;
            bool inP = s.party.Contains(uid);
            RectTransform Column(int i, string title)
            {
                var col = SubPanel(area, "column", Color.white, false).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(i * 320, 0), new Vector2(308, 396));
                var t = Label(col, title, FsBody, WoodDark, true); t.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -10), new Vector2(292, 50));
                return col;
            }
            void Checks(RectTransform col, params (bool ok, string text)[] lines) { for (int i = 0; i < lines.Length; i++) CheckLine(col, lines[i].ok, lines[i].text, new Vector2(18, -66 - i * 46), 290); }
            void Note(RectTransform col, string text, float y)
            {
                var t = Label(col, text, FsMin, Muted, false, TextAlignmentOptions.TopLeft); t.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(18, y), new Vector2(286, 110));
            }
            Button Act(RectTransform col, string label, bool on, Action a, Color? bg = null)
            {
                var bt = Button(col, label, on ? (bg ?? Grass) : CreamDark, on ? Color.white : WoodDark, FsSub, a); bt.interactable = on;
                ((RectTransform)bt.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 14), new Vector2(286, TouchMin));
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
                Act(evo, "进化", Growth.EvolveCheck(s, uid).ok, () => { session.Evolve(uid); var p = s.Pet(uid); if (p != null && p.evolved) Celebrate(PetSprite(p), "进化成功！", $"{PetMath.DisplayName(p)}学会了「{GameData.Skill(sp.evolution.skill).name}」，属性也变强了"); });
            }

            int crystals = Growth.CrystalsOf(s, pet.species), need = Growth.StarCost(pet.stars);
            var star = Column(1, "星级");
            Stars(star, pet.stars, 46).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -66), new Vector2(230, 46));
            if (pet.stars < 5)
            {
                Label(star, "结晶", FsMin, Ink, true, TextAlignmentOptions.Left).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(18, -124), new Vector2(68, 36));
                var bar = MakeBar(star, "crystals", Hex("b9a0d0")); bar.root.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(88, -128), new Vector2(142, 26));
                SetBar(bar, crystals / (float)need, "");
                Single(Label(star, $"{crystals}/{need}", FsMin, WoodDark, true, TextAlignmentOptions.Left)).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(238, -124), new Vector2(62, 36));
            }
            Note(star, pet.stars >= 5 ? "已经满星了" : crystals >= need ? "结晶够了，可以升星！" : $"再得 {need - crystals} 颗结晶升到 {pet.stars + 1} 星\n重复抓到同种宠物能换结晶", -180);
            bool dup = s.pets.Count(x => x.species == pet.species) > 1;
            if (dup && !(pet.stars < 5 && crystals >= need)) Act(star, $"把它转成结晶 +{pet.stars}", !inP || s.party.Count > 1, () =>
            {
                var r = Growth.ConvertToCrystal(s, uid);
                if (!r.ok) { session.Say(r.reason switch { "away" => "请回家后再转换随队伙伴", "last" => "队伍里至少留 1 只", _ => "无法转成结晶" }); return; }
                selectedPet = null; session.Say($"转成了 {r.gained} 颗结晶"); session.AfterAction();
            }, Orange);
            else Act(star, pet.stars >= 5 ? "已满星" : "升星", pet.stars < 5 && crystals >= need, () => { Growth.StarUp(s, uid); session.AfterAction(); Celebrate(PetSprite(pet), $"升到 {pet.stars} 星！", $"{PetMath.DisplayName(pet)}成长得更快了"); }, Yellow);

            var form = Column(2, "化形");
            if (string.IsNullOrEmpty(sp.humanForm)) { Note(form, "这只伙伴不会化形哦。\n只有焰尾狐才有化形的本领。", -66); return; }
            var fc = Growth.FormCheck(s, uid);
            if (fc.unlocked)
            {
                Note(form, pet.form == "human" ? "现在是人形。\n变身不会改变属性。" : "已经学会化形了。\n变身不会改变属性。", -66);
                Act(form, pet.form == "human" ? "变回原形" : "变成人形", true, () => session.ToggleForm(uid), Sky);
                return;
            }
            int bells = Inventory.CountOf(s.inventory, "item_fox_bell");
            Checks(form, (pet.evolved, pet.evolved ? "已经进化" : "先完成进化"), (pet.affection >= 100, $"好感 {pet.affection}/100"), (bells > 0, $"化形铃 {bells}/1"));
            Note(form, "化形铃：完成露米的「焰尾狐的心愿」", -206);
            Act(form, "学会化形", fc.ok, () => { session.UnlockForm(uid); if (Growth.FormCheck(s, uid).unlocked) Celebrate(Resources.Load<Sprite>($"Icons/Pets/pet_{pet.species}_human") ?? PetSprite(pet), "学会化形了！", "叮铃——在「养成」页可以随时变身"); }, Sky);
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
            var b = NewBox("宠物图鉴", new Vector2(1660, 920));
            DexEntry E(string sp) => s.dex != null && s.dex.TryGetValue(sp, out var e) ? e : null;
            bool Owned(string sp) => s.pets.Any(p => p.species == sp);
            bool Caught(string sp) => (E(sp)?.caught ?? false) || (E(sp)?.shiny ?? false) || Owned(sp);
            bool Seen(string sp) => (E(sp)?.seen ?? false) || Caught(sp);
            int seen = GameData.Pets.Count(p => Seen(p.id)), caught = Growth.DexCount(s), total = GameData.Pets.Count;
            // 12-12 (QR, review round 9): Align the back key with the title baseline and keep its divider out of the close key. 建议
            BackButton(b, () => Open("party")).TopL(24, 6, 96, 96);
            if (b.Find("title") is RectTransform heading)
            {
                heading.anchoredPosition += new Vector2(92, 0);
                if (heading.Find("rule") is RectTransform line) line.sizeDelta -= new Vector2(92, 0);
            }
            Label(b, "已捕获", FsBody, WoodDark, true, TextAlignmentOptions.Left).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(140, -106), new Vector2(110, 50));
            var bar = MakeBar(b, "caught", Grass); bar.root.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(252, -112), new Vector2(380, 38));
            SetBar(bar, caught / (float)total, $"{caught} / {total}");
            Label(b, $"已见 {seen} / {total}", FsSub, Muted, true, TextAlignmentOptions.Left).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(640, -108), new Vector2(300, 46));
            if (selectedDex == null || GameData.Pets.All(p => p.id != selectedDex)) selectedDex = (GameData.Pets.FirstOrDefault(p => Caught(p.id)) ?? GameData.Pets[0]).id;

            var grid = Rect("grid", b).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(36, -176), new Vector2(950, 710));
            var gl = grid.gameObject.AddComponent<GridLayoutGroup>(); gl.cellSize = new Vector2(306, 340); gl.spacing = new Vector2(16, 16); gl.constraint = GridLayoutGroup.Constraint.FixedColumnCount; gl.constraintCount = 3;
            foreach (var p in GameData.Pets)
            {
                var id = p.id; bool sn = Seen(id), ct = Caught(id), sel = id == selectedDex;
                // 12-12 (QR, review round 9): Keep unrevealed entries neutral and avoid an extra frame around the portrait. 建议
                var card = Cell(grid, "card " + id, sn ? Milk : CreamDark, sel, () => { selectedDex = id; Fill("dex"); });
                var well = Panel(card.transform, "well", sn ? Color.Lerp(ElementColor(p.element), Milk, .78f) : Hex("e6dac4"), FlatSmall, false)
                    .Dock(.5f, 1, .5f, 1, 0, -14, 216, 206);
                var art = Art(well, SpeciesSprite(id), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(190, 190));
                if (!sn) art.color = new Color(0, 0, 0, 0.42f);
                var n = Label(card.transform, sn ? p.name : "？？？", FsBody, WoodDark, true); n.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 60), new Vector2(290, 48));
                var state = ct ? ("已抓到", Grass) : sn ? ("见过", Sky) : ("未发现", Hex("cdb894"));
                Chip(card.transform, state.Item1, state.Item2, 120, 40).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 14), new Vector2(120, 40));
                if (sn) KitImage(card.transform, ElementBadge(p.element), 46).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(12, -12), new Vector2(46, 46));
                // 12-12 (QR, review round 9): Keep the shiny badge and selection check from occupying the same corner. 建议
                if (E(id)?.shiny ?? false) Chip(card.transform, "异色", Hex("b9a0d0"), 80, 40).Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-10, sel ? -58 : -10), new Vector2(80, 40));
                if (sel) SelectionMark(card.transform);
            }

            var d = GameData.Species(selectedDex);
            bool dSeen = Seen(d.id), dCaught = Caught(d.id);
            var info = SubPanel(b, "info", Hex("f8f1e2"), false).rectTransform.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-36, -110), new Vector2(620, 776));
            var bw = SubPanel(info, "well", dSeen ? Color.Lerp(ElementColor(d.element), Color.white, 0.80f) : Hex("e6dac4"), false).rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -16), new Vector2(300, 280));
            if (dSeen && FrameArt("pet_turf_pad") is Sprite turf2)
            {
                var tf = Rect("turf", bw).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 10), new Vector2(250, 150)).gameObject.AddComponent<Image>();
                tf.sprite = turf2; tf.preserveAspect = true; tf.raycastTarget = false;
            }
            var dexArt = dSeen ? Portrait(d.id) : null;
            if (dexArt)
            {
                bw.GetComponent<Image>().enabled = false;
                var shadow = Panel(bw, "portrait shadow", Hex("6b5a44", .22f), SoftBlob, false).rectTransform;
                shadow.Place(new Vector2(.5f, 0), new Vector2(.5f, .5f), new Vector2(0, 20), new Vector2(220, 36));
                Art(bw, dexArt, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 8), new Vector2(320, 320)).gameObject.AddComponent<PortraitBreath>();
            }
            else if (dSeen)
            {
                var stg = PetStage.Create(bw, "pet3d"); stg.Turnable = true;
                ((RectTransform)stg.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 22), new Vector2(270, 280));
                if (!stg.Show("pet_" + d.id, -18)) { Destroy(stg.gameObject); Art(bw, SpeciesSprite(d.id), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(246, 246)); }
            }
            else
            {
                var big = Art(bw, SpeciesSprite(d.id), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(246, 246));
                big.color = new Color(0, 0, 0, 0.42f);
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
            t.Dock(.5f, 1, .5f, 1, 0, ty, 564, 750 + ty); t.richText = true;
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
