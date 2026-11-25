// The item screens (docs/19 背包 / 仓库 / 出货箱 / 种子摊 / 杂货铺 / 制作) share one cozy hand-drawn layout (owner ref 04_背包.jpg):
// docked folder-style category tabs along the top, recessed cushion slots on the left sheet, and a standalone journal
// detail card on the right with dashed divider, quip note strip and main honey action button.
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
        string itemTab = "all", selectedShop, selectedShip;
        int qty = 1;
        string poppedFor;
        readonly Dictionary<string, float> scrollAt = new Dictionary<string, float>();
        readonly List<(ScrollRect sr, string key, bool horizontal)> scrollPending = new List<(ScrollRect, string, bool)>();

        static readonly Vector2 ItemBox = new Vector2(1600, 900);
        static readonly Vector2 DetailAt = new Vector2(0, -60), DetailSize = new Vector2(560, 800);

        static readonly (string key, string label, string icon)[] ItemTabs =
        {
            ("all", "全部", null), ("tool", "工具", "item_axe"), ("food", "吃的", "item_berry"),
            ("mat", "材料", "item_wood"), ("seed", "种子", "item_seed_carrot"), ("other", "其他", "item_book_heal"),
        };

        static string TabOf(string id) => GameData.Item(id)?.tag switch
        {
            "工具" or "捕捉" or "装置" or "照明" or "道具" => "tool",
            "食物" or "作物" => "food",
            "材料" or "进化石" => "mat",
            "种子" => "seed",
            _ => "other",
        };

        static Color TabColor(string tab) => tab switch
        {
            "tool" => Sky, "food" => Orange, "mat" => Hex("c9a27e"), "seed" => Grass, _ => Hex("b9a0d0"),
        };

        static string ShortName(string id) { var n = Name(id); int dot = n.IndexOf('·'); return dot >= 0 ? n.Substring(dot + 1) : n; }

        // docked folder-style category tabs (owner ref 04_背包.jpg): TabOn / TabOff sprites
        void ItemTabsRow(RectTransform parent, Vector2 pos, IEnumerable<string> ids)
        {
            var have = new HashSet<string>(ids.Select(TabOf));
            if (itemTab != "all" && !have.Contains(itemTab)) itemTab = "all";
            float x = pos.x;
            foreach (var (key, label, icon) in ItemTabs)
            {
                if (key != "all" && !have.Contains(key)) continue;
                var k = key;
                bool active = key == itemTab;
                var tabSp = active ? TabOn : TabOff;
                Button tab;
                if (tabSp)
                {
                    var ti = Rect("tab " + label, parent).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(x, pos.y + (active ? 6 : 0)), new Vector2(128, active ? 104 : 98)).gameObject.AddComponent<Image>();
                    ti.sprite = tabSp; ti.type = Image.Type.Sliced; ti.pixelsPerUnitMultiplier = 1.75f; ti.color = Color.white;
                    tab = ti.gameObject.AddComponent<Button>(); tab.transition = Selectable.Transition.None;
                    tab.onClick.AddListener(() => { GameAudio.Play("click", 0.7f); if (itemTab == k) return; itemTab = k; Fill(openPanel); });
                    ti.gameObject.AddComponent<UiPress>();
                }
                else
                {
                    tab = Button(parent, "", active ? Picked : Cream, WoodDark, FsMin, () => { if (itemTab == k) return; itemTab = k; Fill(openPanel); });
                    tab.name = "tab " + label;
                    ((RectTransform)tab.transform).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(x, pos.y), new Vector2(124, 100));
                }
                var img = Rect("icon", tab.transform).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -10), new Vector2(48, 48)).gameObject.AddComponent<Image>();
                img.sprite = icon == null ? Kit("hud_bag") : Icon(icon); img.preserveAspect = true; img.raycastTarget = false;
                var t = Label(tab.transform, label, FsMin, active ? WoodDark : WoodMid, true); t.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 10), new Vector2(120, 32));
                x += 134;
            }
        }

        RectTransform SlotGrid(RectTransform parent, string key, Vector2 pos, Vector2 size, Vector2 cell, float gap, int cols, bool horizontal = false)
        {
            var view = Rect("grid " + key, parent).Place(new Vector2(0, 1), new Vector2(0, 1), pos, size);
            view.gameObject.AddComponent<RectMask2D>();
            view.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0);
            var content = Rect("content", view);
            if (horizontal) { content.anchorMin = new Vector2(0, 0); content.anchorMax = new Vector2(0, 1); content.pivot = new Vector2(0, 0.5f); }
            else { content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1); content.pivot = new Vector2(0.5f, 1); }
            content.offsetMin = content.offsetMax = Vector2.zero;
            var g = content.gameObject.AddComponent<GridLayoutGroup>(); g.cellSize = cell; g.spacing = new Vector2(gap, gap);
            g.constraint = horizontal ? GridLayoutGroup.Constraint.FixedRowCount : GridLayoutGroup.Constraint.FixedColumnCount; g.constraintCount = horizontal ? 1 : cols;
            var fit = content.gameObject.AddComponent<ContentSizeFitter>();
            if (horizontal) fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize; else fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var sr = view.gameObject.AddComponent<ScrollRect>(); sr.content = content; sr.horizontal = horizontal; sr.vertical = !horizontal;
            sr.movementType = ScrollRect.MovementType.Clamped; sr.scrollSensitivity = 40;
            scrollPending.Add((sr, openPanel + "/" + key, horizontal));
            return content;
        }

        void ApplyScrolls()
        {
            foreach (var (sr, key, hor) in scrollPending)
            {
                if (!sr) continue;
                LayoutRebuilder.ForceRebuildLayoutImmediate(sr.content);
                if (scrollAt.TryGetValue(key, out var v)) { if (hor) sr.horizontalNormalizedPosition = v; else sr.verticalNormalizedPosition = v; }
                var k = key; var h = hor;
                sr.onValueChanged.AddListener(p => scrollAt[k] = h ? p.x : p.y);
            }
            scrollPending.Clear();
        }

        // hand-drawn recessed cushion cell when idle, golden honey frame when selected (owner ref 04_背包.jpg)
        Image Cell(RectTransform parent, string name, Color fill, bool selected, Action onClick)
        {
            Image cell;
            var sp = selected ? SlotSelected : SlotEmpty;
            if (sp)
            {
                cell = Rect(name, parent).gameObject.AddComponent<Image>();
                cell.sprite = sp; cell.type = Image.Type.Sliced; cell.pixelsPerUnitMultiplier = 2.0f;
                cell.color = !selected && Same(fill, Cream) ? Hex("fffcf5") : Color.white;
                cell.raycastTarget = onClick != null;
            }
            else
            {
                cell = Panel(parent, name, selected ? Yellow : fill, RoundSmall, onClick != null);
                if (selected) Panel(cell.transform, "inner", Hex("fff7e2"), FlatSmall, false).rectTransform.Fill(7);
            }
            if (onClick == null) return cell;
            var b = cell.gameObject.AddComponent<Button>(); b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() => { GameAudio.Play("click", 0.5f); onClick(); });
            cell.gameObject.AddComponent<UiPress>();
            return cell;
        }

        RectTransform Slot(RectTransform grid, string id, int count, bool selected, Action onClick, Color? fill = null)
        {
            var cell = Cell(grid, id == null ? "slot" : "slot " + id, fill ?? CreamDark, selected, id == null ? null : onClick);
            if (id == null) return cell.rectTransform;
            var icon = Rect("icon", cell.transform).Fill(14).gameObject.AddComponent<Image>(); icon.sprite = Icon(id); icon.preserveAspect = true; icon.raycastTarget = false;
            if (!icon.sprite) { icon.enabled = false; var n = Label(cell.transform, Name(id), FsMin, Ink); n.rectTransform.Fill(8); }
            if (count > 1)
            {
                var c = Label(cell.transform, count.ToString(), FsSub, WoodDark, true, TextAlignmentOptions.BottomRight);
                c.rectTransform.Fill(10);
                c.outlineWidth = 0.30f; c.outlineColor = new Color32(253, 248, 236, 255);
            }
            return cell.rectTransform;
        }

        void ProductCard(RectTransform grid, string id, int price, bool selected, bool affordable, string badge, Action onClick)
        {
            var card = Cell(grid, "card " + id, Cream, selected, onClick).rectTransform;
            var icon = Rect("icon", card).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -14), new Vector2(96, 96)).gameObject.AddComponent<Image>();
            icon.sprite = Icon(id); icon.preserveAspect = true; icon.raycastTarget = false;
            var n = Label(card, ShortName(id), FsMin, WoodDark, true); n.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 50), new Vector2(150, 40));
            n.textWrappingMode = TextWrappingModes.NoWrap; n.overflowMode = TextOverflowModes.Ellipsis;
            var row = Rect("price", card).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 14), new Vector2(138, 38));
            Clover(row, 32).Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(12, 0), new Vector2(32, 32));
            var p = Label(row, price.ToString(), FsSub, affordable ? WoodDark : Red, true, TextAlignmentOptions.Left); p.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(50, 0), new Vector2(86, 38));
            if (badge != null) Chip(card, badge, Red, 76, 38).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(-4, 6), new Vector2(76, 38));
        }

        void SplitCards(RectTransform b)
        {
            var img = b.GetComponent<Image>(); if (img) img.color = new Color(1, 1, 1, 0);
            var sh = b.GetComponent<Shadow>(); if (sh) Destroy(sh);
            var sheet = Framed(b, "sheet", false).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, -40), new Vector2(980, 860));
            sheet.SetAsFirstSibling();
        }

        static void DashedLine(RectTransform parent, float y, float width)
        {
            var row = Rect("divider", parent).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, y), new Vector2(width, 4));
            int dashes = Mathf.Max(6, Mathf.RoundToInt(width / 24f));
            float step = width / dashes;
            for (int i = 0; i < dashes; i++)
                Panel(row, "d", new Color(0.55f, 0.42f, 0.32f, 0.28f), FlatSmall, false).rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(i * step + 3, 0), new Vector2(step * 0.58f, 3));
        }

        RectTransform DetailCard(RectTransform parent, string id, string extra, bool compact = false)
        {
            var card = Framed(parent, "detail", false).rectTransform.Place(new Vector2(1, 1), new Vector2(1, 1), DetailAt, DetailSize);
            var def = GameData.Item(id);
            if (def == null) return card;
            float well = compact ? 148 : 182, y = compact ? -22 : -28;
            var w = SubPanel(card, "well", Hex("f8f1e2"), false).rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, y), new Vector2(well + 20, well));
            var art = Rect("art", w).Fill(well * 0.10f).gameObject.AddComponent<Image>(); art.sprite = Icon(id); art.preserveAspect = true; art.raycastTarget = false;
            y -= well + 8;
            var name = Label(card, def.name, FsTitle, WoodDark, true); name.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, y), new Vector2(DetailSize.x - 48, 60));
            name.textWrappingMode = TextWrappingModes.NoWrap; name.overflowMode = TextOverflowModes.Ellipsis;
            y -= 58;
            Chip(card, def.tag ?? "", TabColor(TabOf(id)), 132, 42).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, y), new Vector2(132, 42));
            y -= 54;
            float width = DetailSize.x - 72;
            DashedLine(card, y, width);
            y -= 16;
            string text = (def.desc ?? "") + (string.IsNullOrEmpty(extra) ? "" : "\n" + extra);
            var desc = Label(card, text, FsSub, Ink, false, TextAlignmentOptions.TopLeft); desc.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, y), new Vector2(width, 190));
            desc.lineSpacing = -2;
            if (!compact && !string.IsNullOrEmpty(def.quip))
            {
                y -= desc.GetPreferredValues(text, width, 0).y + 18;
                var qBox = SubPanel(card, "quip box", Hex("faf4e6"), false).rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, y), new Vector2(width + 12, 74));
                var q = Label(qBox, "「" + def.quip + "」", FsMin, Hex("8c7258"), false, TextAlignmentOptions.Left);
                q.rectTransform.Fill(); q.rectTransform.offsetMin = new Vector2(18, 6); q.rectTransform.offsetMax = new Vector2(-18, -6);
            }
            return card;
        }

        void Stepper(RectTransform parent, Vector2 pos, int max)
        {
            max = Mathf.Max(1, max);
            qty = Mathf.Clamp(qty, 1, max);
            var row = Rect("stepper", parent).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), pos, new Vector2(476, TouchMin));
            var minus = Button(row, "−", Cream, WoodDark, 44, () => { qty = Mathf.Max(1, qty - 1); Fill(openPanel); }, Circle);
            ((RectTransform)minus.transform).Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), Vector2.zero, new Vector2(TouchMin, TouchMin));
            minus.interactable = qty > 1;
            var amount = SubPanel(row, "amount", Color.white, false).rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(98, 0), new Vector2(140, 76));
            var t = Label(amount, qty.ToString(), FsTitle, WoodDark, true); t.rectTransform.Fill();
            var plus = Button(row, "+", Cream, WoodDark, 44, () => { qty = Mathf.Min(max, qty + 1); Fill(openPanel); }, Circle);
            ((RectTransform)plus.transform).Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(248, 0), new Vector2(TouchMin, TouchMin));
            plus.interactable = qty < max;
            var most = Button(row, $"最多 {max}", Cream, WoodDark, FsSub, () => { qty = max; Fill(openPanel); });
            ((RectTransform)most.transform).Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), Vector2.zero, new Vector2(128, TouchMin));
            most.interactable = qty < max;
        }

        void CloverLine(RectTransform parent, Vector2 pos, string label, string value, Color valueColor)
        {
            var row = Rect("clover line", parent).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), pos, new Vector2(500, 44));
            var l = Label(row, label, FsSub, Ink, false, TextAlignmentOptions.Right); l.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(1, 0.5f), new Vector2(-30, 0), new Vector2(220, 44));
            Clover(row, 38).Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-6, 0), new Vector2(38, 38));
            var v = Label(row, value, FsBody, valueColor, true, TextAlignmentOptions.Left); v.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0, 0.5f), new Vector2(20, 0), new Vector2(220, 44));
        }

        void CloverChip(RectTransform box)
        {
            var chip = SubPanel(box, "clover chip", Color.white, false, true).rectTransform.Place(new Vector2(1, 1), new Vector2(1, 0.5f), new Vector2(-118, -6), new Vector2(204, 64));
            Clover(chip, 42).Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(14, 0), new Vector2(42, 42));
            var t = Label(chip, session.S.clover.ToString(), FsBody, WoodDark, true, TextAlignmentOptions.Right); t.rectTransform.Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-20, 0), new Vector2(124, 50));
        }

        Button MainButton(RectTransform card, string label, Action act)
        {
            var b = Button(card, label, Yellow, WoodDark, FsBody + 2, act);
            ((RectTransform)b.transform).Place(new Vector2(1, 0), new Vector2(1, 0), new Vector2(-28, 26), new Vector2(276, 96));
            return b;
        }

        void Hint(RectTransform parent, string text, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var h = Label(parent, text, FsSub, Hex("75604d"), false); h.rectTransform.Place(anchor, new Vector2(0.5f, 0.5f), pos, size);
        }

        void HowTo(RectTransform card, string text)
        {
            var strip = SubPanel(card, "how to", Hex("f8f1e2"), false).rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 26), new Vector2(DetailSize.x - 56, 108));
            KitImage(strip, "quest_mark", 50).rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(16, 0), new Vector2(50, 50));
            var t = Label(strip, text, FsSub, Hex("705541"), false, TextAlignmentOptions.Left); t.rectTransform.Fill(); t.rectTransform.offsetMin = new Vector2(78, 8); t.rectTransform.offsetMax = new Vector2(-18, -8);
        }

        // ---------- 背包 ----------
        void FillBag()
        {
            var s = session.S;
            int slots = Crafting.BagSlots(s);
            var b = NewBox($"背包  {s.inventory.Count}/{slots}", ItemBox); SplitCards(b);
            ItemTabsRow(b, new Vector2(44, -92), s.inventory.Select(x => x.id));
            var shown = s.inventory.Where(x => itemTab == "all" || TabOf(x.id) == itemTab).ToList();
            if (selectedItem == null || !shown.Any(x => x.id == selectedItem)) selectedItem = shown.FirstOrDefault()?.id;
            var grid = SlotGrid(b, "bag", new Vector2(44, -206), new Vector2(904, 652), new Vector2(118, 118), 12, 7);
            foreach (var st in shown) { var id = st.id; Slot(grid, id, st.count, id == selectedItem, () => { selectedItem = id; Fill("bag"); }); }
            if (itemTab == "all") for (int i = shown.Count; i < slots; i++) Slot(grid, null, 0, false, null);

            var def = GameData.Item(selectedItem);
            if (def == null)
            {
                var empty = Framed(b, "detail", false).rectTransform.Place(new Vector2(1, 1), new Vector2(1, 1), DetailAt, DetailSize);
                Hint(empty, s.inventory.Count == 0 ? "背包是空的" : "这一类还没有东西", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(480, 60));
                return;
            }
            string extra = !(def.desc ?? "").Contains("出货") && Farm.PriceOf(selectedItem) is int price ? $"出货价 {price}" : null;
            var card = DetailCard(b, selectedItem, extra);
            var (label, act, hint) = BagAction(selectedItem);
            if (act != null) MainButton(card, label, act);
            else if (hint != null) HowTo(card, hint);
        }

        (string label, Action act, string hint) BagAction(string id)
        {
            var def = GameData.Item(id); var s = session.S;
            if (def.food != null) return ("吃掉", () => session.Eat(id), null);
            if (def.book != null) return ("去学技能", () => OpenParty("skills"), null);
            if (id == "item_fox_bell")
            {
                var fox = s.pets.FirstOrDefault(p => !string.IsNullOrEmpty(GameData.Species(p.species).humanForm))?.uid;
                return ("去化形", () => { if (fox != null) OpenParty("growth", fox); else session.Say("要先有一只焰尾狐"); }, null);
            }
            if (def.tag == "进化石") return ("去进化", () => OpenParty("growth"), null);
            if (id == "item_torch") return ("点亮", () => session.Use(id), null);
            if (id == "item_campfire")
                return session.Area is ExpeditionArea ? ("放下营火", () => { Close(); session.Use(id); }, null) : (null, null, "在远征岛上放下：取暖、烤东西，雾怪不敢靠近");
            if (id == "item_tent") return (null, null, "在点着的营火旁按「互动」，就能睡一晚");
            if (House.IsFurniture(id)) return session.Area is HouseArea ? ("去布置", () => Open("decorate"), null) : (null, null, "进小屋后，在「布置」里摆放");
            return def.tag switch
            {
                "捕捉" => (null, null, "靠近野生宠物按「扔网」\n对战里也能用"),
                "种子" => (null, null, "站在开垦好的农田上按「播种」"),
                "材料" => (null, null, "「制作」时用得上"),
                "作物" => (null, null, "放进出货箱，明早换成四叶草"),
                _ => (null, null, def.tool ? "带在身上就会自动用上" : null),
            };
        }

        // ---------- 仓库 ----------
        void FillStorage()
        {
            var s = session.S; int slots = Crafting.BagSlots(s);
            var store = s.storage ?? new List<ItemStack>();
            var b = NewBox("仓库", ItemBox);
            const float colW = 698, top = -160, height = 590;
            void Column(float x, string head, string tip, List<ItemStack> list, int cap, string key, Action<string> move)
            {
                var h = Label(b, head, FsBody, WoodDark, true, TextAlignmentOptions.Left); h.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(x + 4, -104), new Vector2(colW, 48));
                var t = Label(b, tip, FsMin, Hex("75604d"), false, TextAlignmentOptions.Right); t.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(x, -108), new Vector2(colW - 4, 44));
                var grid = SlotGrid(b, key, new Vector2(x, top), new Vector2(colW, height), new Vector2(108, 108), 10, 6);
                foreach (var st in list) { var id = st.id; Slot(grid, id, st.count, false, () => move(id)); }
                for (int i = list.Count; i < cap; i++) Slot(grid, null, 0, false, null);
            }
            Column(44, $"背包  {s.inventory.Count}/{slots}", "点一格，整堆存入 →", s.inventory, slots, "bag", id => session.Deposit(id));
            Column(ItemBox.x - 44 - colW, $"仓库  {store.Count} 种", "← 点一格，整堆取回", store, Mathf.Max(24, (store.Count + 5) / 6 * 6), "chest", id => session.Withdraw(id));
            Panel(b, "divider", Hex("e2d4bc"), FlatSmall, false).rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, top), new Vector2(6, height));
            var put = Button(b, "全部存入", Yellow, WoodDark, FsBody, () => session.DepositAll()); ((RectTransform)put.transform).Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(44, 40), new Vector2(280, 96));
            var note = Label(b, "工具和食物会留在身上", FsMin, Hex("75604d"), false, TextAlignmentOptions.Left); note.rectTransform.Place(new Vector2(0, 0), new Vector2(0, 0.5f), new Vector2(344, 88), new Vector2(400, 40));
            var take = Button(b, "全部取回", Grass, Color.white, FsBody, () => session.WithdrawAll()); ((RectTransform)take.transform).Place(new Vector2(1, 0), new Vector2(1, 0), new Vector2(-44, 40), new Vector2(280, 96));
            take.interactable = store.Count > 0;
            put.interactable = s.inventory.Count > 0;
        }

        // ---------- 出货箱 ----------
        void FillShip()
        {
            var s = session.S; var box = Farm.Of(s).shipping;
            var b = NewBox("出货箱", ItemBox); SplitCards(b);
            var sell = s.inventory.Where(x => Farm.PriceOf(x.id) != null).ToList();
            if (selectedShip == null || !sell.Any(x => x.id == selectedShip)) { selectedShip = sell.FirstOrDefault()?.id; qty = 1; }
            var h = Label(b, "背包里能卖的", FsBody, WoodDark, true, TextAlignmentOptions.Left); h.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(48, -96), new Vector2(600, 48));
            var grid = SlotGrid(b, "sell", new Vector2(44, -150), new Vector2(904, 380), new Vector2(118, 118), 12, 7);
            foreach (var st in sell) { var id = st.id; Slot(grid, id, st.count, id == selectedShip, () => { if (selectedShip != id) qty = 1; selectedShip = id; Fill("ship"); }); }
            if (sell.Count == 0) Hint(b, "没有能出货的东西：作物、浆果、鱼、雾晶都能卖", new Vector2(0, 1), new Vector2(496, -330), new Vector2(860, 60));

            var tray = SubPanel(b, "box", Hex("f5ebd6"), false).rectTransform.Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(44, 40), new Vector2(904, 270));
            KitImage(tray, "act_ship", 60).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(18, -10), new Vector2(60, 60));
            var th = Label(tray, $"已装箱 {box.Sum(x => x.count)} 件　明早到账", FsBody, WoodDark, true, TextAlignmentOptions.Left); th.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(90, -14), new Vector2(420, 52));
            Clover(tray, 40).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(472, -20), new Vector2(40, 40));
            var tv = Label(tray, "+" + Farm.ShippingValue(s), FsTitle, GrassDark, true, TextAlignmentOptions.Left); tv.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(520, -12), new Vector2(200, 56));
            if (box.Count > 0) { var tip = Label(tray, "点一格取回", FsMin, Hex("75604d"), false, TextAlignmentOptions.Right); tip.rectTransform.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-20, -20), new Vector2(200, 40)); }
            var row = SlotGrid(tray, "box", new Vector2(20, -84), new Vector2(864, 118), new Vector2(118, 118), 12, 1, true);
            foreach (var st in box) { var id = st.id; Slot(row, id, st.count, false, () => session.Unship(id), Cream); }
            if (box.Count == 0) Hint(tray, "还是空的。放进去的东西，明早 6 点换成四叶草", new Vector2(0.5f, 0), new Vector2(0, 86), new Vector2(840, 50));

            if (selectedShip == null)
            {
                var empty = Framed(b, "detail", false).rectTransform.Place(new Vector2(1, 1), new Vector2(1, 1), DetailAt, DetailSize);
                Hint(empty, "去远征岛采集、在农田种点东西吧", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(480, 80));
                return;
            }
            var sel = selectedShip;
            int have = Inventory.CountOf(s.inventory, sel), each = Farm.PriceOf(sel) ?? 0;
            var card = DetailCard(b, sel, $"背包里有 {have}", true);
            Stepper(card, new Vector2(0, 136), have);
            CloverLine(card, new Vector2(0, 238), $"放入 {qty} 个，值", "+" + each * qty, GrassDark);
            MainButton(card, $"放入 {qty} 个", () => { session.Ship(sel, qty); qty = 1; });
        }

        // ---------- 制作 ----------
        string selectedRecipe;

        static int Makeable(GameState s, RecipeDef r) => r.cost.Count == 0 ? 99 : r.cost.Min(kv => Inventory.CountOf(s.inventory, kv.Key) / Math.Max(1, kv.Value));

        void FillCraft()
        {
            var s = session.S;
            var recipes = GameData.Recipes.Where(r => Crafting.Unlocked(s, r.id)).ToList();
            var b = NewBox("制作", ItemBox); SplitCards(b);
            ItemTabsRow(b, new Vector2(44, -92), recipes.Select(r => r.@out));
            var shown = recipes.Where(r => itemTab == "all" || TabOf(r.@out) == itemTab)
                .OrderByDescending(r => Makeable(s, r) > 0 && Crafting.StationOk(s, r.id)).ToList();
            if (selectedRecipe == null || !shown.Any(r => r.id == selectedRecipe)) { selectedRecipe = shown.FirstOrDefault()?.id; qty = 1; }
            var grid = SlotGrid(b, "craft", new Vector2(44, -206), new Vector2(904, 652), new Vector2(168, 204), 12, 5);
            foreach (var r in shown)
            {
                var id = r.id; bool here = Crafting.StationOk(s, id); int can = Makeable(s, r);
                var card = Cell(grid, "recipe " + id, Cream, id == selectedRecipe, () => { if (selectedRecipe != id) qty = 1; selectedRecipe = id; Fill("craft"); }).rectTransform;
                var icon = Rect("icon", card).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -14), new Vector2(96, 96)).gameObject.AddComponent<Image>();
                icon.sprite = Icon(r.@out); icon.preserveAspect = true; icon.raycastTarget = false;
                if (can == 0) icon.color = new Color(1, 1, 1, 0.55f);
                var n = Label(card, ShortName(r.@out) + (r.n > 1 ? $" ×{r.n}" : ""), FsMin, WoodDark, true); n.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 50), new Vector2(150, 42));
                n.textWrappingMode = TextWrappingModes.NoWrap; n.overflowMode = TextOverflowModes.Ellipsis;
                string state = !here ? "回家做" : can > 0 ? "能做" : "缺材料";
                var st = Label(card, state, FsMin, can > 0 && here ? GrassDark : Hex("a08a70"), can > 0 && here); st.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(can > 0 && here ? 14 : 0, 12), new Vector2(140, 40));
                if (can > 0 && here) KitImage(card, "tick", 32).rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0.5f), new Vector2(-40, 32), new Vector2(32, 32));
                if (r.station == "workbench") KitImage(card, "act_build", 38).rectTransform.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-10, -10), new Vector2(38, 38));
            }
            var sel = GameData.Recipe(selectedRecipe);
            if (sel == null) return;
            bool atStation = Crafting.StationOk(s, sel.id); int most = Makeable(s, sel);
            var card2 = DetailCard(b, sel.@out, (sel.n > 1 ? $"一次做 {sel.n} 个　" : "") + (sel.station == "workbench" ? "在家园的工作台做" : ""), true);
            var mats = sel.cost.ToList();
            float w = 116, x0 = -(mats.Count - 1) * w / 2;
            for (int i = 0; i < mats.Count; i++)
            {
                var (mid, need) = (mats[i].Key, mats[i].Value);
                int have = Inventory.CountOf(s.inventory, mid);
                int use = need * Math.Max(1, qty);
                var slot = SubPanel(card2, "material", Hex("faf4e6"), false).rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(x0 + i * w, 232), new Vector2(108, 118));
                var mi = Rect("icon", slot).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(8, -8), new Vector2(46, 46)).gameObject.AddComponent<Image>(); mi.sprite = Icon(mid); mi.preserveAspect = true; mi.raycastTarget = false;
                var c = Label(slot, $"×{use}", FsSub, have >= use ? WoodDark : Red, true, TextAlignmentOptions.Left); c.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(56, -12), new Vector2(48, 38));
                var hv = Label(slot, $"有 {have}", FsMin, have >= use ? Hex("75604d") : Red, false); hv.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 8), new Vector2(100, 36));
            }
            Stepper(card2, new Vector2(0, 136), Math.Min(20, most));
            var make = MainButton(card2, !atStation ? "回家园做" : most == 0 ? "材料不够" : $"制作 {qty} 个", () => { if (session.CraftMany(sel.id, qty) > 0) qty = 1; });
            make.interactable = atStation && most > 0;
        }

        // ---------- 种子摊 & 杂货铺 ----------
        void FillStore(string panel)
        {
            var s = session.S;
            bool seeds = panel == "seeds";
            var stock = seeds
                ? GameData.CropIds.Select(c => (id: GameData.Crops[c].seed, price: GameData.Crops[c].seedPrice, crop: c)).ToList()
                : Town.Stock(s).Select(e => (id: e.id, price: e.price, crop: (string)null)).ToList();
            var today = seeds ? new HashSet<string>() : new HashSet<string>(stock.Skip(GameData.Shop.Count).Select(e => e.id));
            var b = NewBox(seeds ? "种子摊" : "杂货铺", ItemBox); SplitCards(b);
            CloverChip(b);
            float top = -92;
            if (!seeds) { ItemTabsRow(b, new Vector2(44, -92), stock.Select(x => x.id)); top = -206; }
            var shown = stock.Where(x => itemTab == "all" || TabOf(x.id) == itemTab).ToList();
            if (selectedShop == null || !shown.Any(x => x.id == selectedShop)) { selectedShop = shown.FirstOrDefault().id; qty = 1; }
            var grid = SlotGrid(b, "shop", new Vector2(44, top), new Vector2(904, ItemBox.y - 40 + top), new Vector2(168, 204), 12, 5);
            foreach (var e in shown)
            {
                var id = e.id;
                ProductCard(grid, id, e.price, id == selectedShop, s.clover >= e.price, today.Contains(id) ? "今日" : null, () => { if (selectedShop != id) qty = 1; selectedShop = id; Fill(panel); });
            }
            var sel = shown.FirstOrDefault(x => x.id == selectedShop);
            if (sel.id == null) return;
            string extra = seeds ? $"果实出货价 {Farm.PriceOf(GameData.Crops[sel.crop].crop)}" : null;
            int have = Inventory.CountOf(s.inventory, sel.id);
            if (have > 0) extra = (extra == null ? "" : extra + "　") + $"背包里有 {have}";
            var card = DetailCard(b, sel.id, extra, true);
            Stepper(card, new Vector2(0, 136), Mathf.Min(99, s.clover / Mathf.Max(1, sel.price)));
            int cost = qty * sel.price;
            CloverLine(card, new Vector2(0, 238), "共", cost.ToString(), cost <= s.clover ? WoodDark : Red);
            var buy = MainButton(card, cost <= s.clover ? $"买 {qty} 个" : $"还差 {cost - s.clover}", () => { bool ok = seeds ? session.BuySeed(sel.crop, qty) : session.Buy(sel.id, qty); if (ok) qty = 1; });
            buy.interactable = cost <= s.clover;
        }
    }
}
