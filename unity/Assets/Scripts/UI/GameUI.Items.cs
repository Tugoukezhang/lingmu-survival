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
        string itemTab = "all", selectedShop, selectedShip, selectedRecipe, poppedFor;
        int qty = 1;
        readonly Dictionary<string, float> scrollAt = new Dictionary<string, float>();
        readonly List<(ScrollRect sr, string key, bool horizontal)> scrollPending = new List<(ScrollRect, string, bool)>();
        static readonly Vector2 ItemBox = new Vector2(1600, 900), DetailAt = new Vector2(-32, -104), DetailSize = new Vector2(578, 768);
        static readonly (string key, string label, string icon, string pill)[] ItemTabs =
        {
            ("all","全部","hud_bag","pill_green"), ("tool","工具","act_axe","pill_blue"), ("food","吃的","heart","pill_coral"),
            ("mat","材料","act_build","pill_yellow"), ("seed","种子","act_seed","pill_green"), ("other","其他","sparkle","pill_purple")
        };
        static string TabOf(string id) => GameData.Item(id)?.tag switch
        {
            "工具" or "捕捉" or "装置" or "照明" or "道具" => "tool", "食物" or "作物" => "food",
            "材料" or "进化石" => "mat", "种子" => "seed", _ => "other"
        };
        static Color TabColor(string tab) => tab switch
        {
            "tool" => Hex("d1e3e8"), "food" => Hex("f4c9be"), "mat" => Hex("e5d5be"),
            "seed" => Hex("d4e4c8"), _ => Hex("e3d8e7")
        };
        static string ShortName(string id)
        {
            var n = Name(id); int dot = n.IndexOf('·'); return dot >= 0 ? n.Substring(dot + 1) : n;
        }
        void ItemTabsRow(RectTransform parent, Vector2 pos, IEnumerable<string> ids)
        {
            var have = new HashSet<string>(ids.Select(TabOf));
            if (itemTab != "all" && !have.Contains(itemTab)) itemTab = "all";
            float x = pos.x;
            foreach (var (key, label, icon, pill) in ItemTabs)
            {
                if (key != "all" && !have.Contains(key)) continue;
                var k = key;
                bool on = key == itemTab;
                var hit = Panel(parent, "tab " + label, Color.clear, FlatSmall);
                hit.TopL(x, -pos.y, 88, 88);
                KitClick(hit, () => { if (itemTab != k) { itemTab = k; qty = 1; Fill(openPanel); } });
                var spr = on ? (Kit5(pill) ?? TabOn) : (Kit5("slot_oat") ?? TabOff);
                var tile = Panel(hit.transform, "face", Color.white, spr, false).Middle(0, on ? 2 : 0, on ? 76 : 68, on ? 76 : 68);
                var im = KitGlyph(tile, "icon", Kit(icon) ?? Icon(icon));
                im.Middle(0, 0, 44, 44);
                if (!im.enabled) Label(tile, label.Substring(0, 1), FsSub, WoodDark, true).rectTransform.Fill();
                x += 92;
            }
        }
        RectTransform SlotGrid(RectTransform parent, string key, Vector2 pos, Vector2 size, Vector2 cell, float gap, int cols, bool horizontal = false)
        {
            var view = Rect("grid " + key, parent).Place(new Vector2(0, 1), new Vector2(0, 1), pos, size);
            view.gameObject.AddComponent<RectMask2D>();
            view.gameObject.AddComponent<Image>().color = Color.clear;
            var content = Rect("content", view);
            content.anchorMin = horizontal ? Vector2.zero : new Vector2(0, 1);
            content.anchorMax = horizontal ? new Vector2(0, 1) : Vector2.one;
            content.pivot = horizontal ? new Vector2(0, .5f) : new Vector2(.5f, 1);
            content.offsetMin = content.offsetMax = Vector2.zero;
            var grid = content.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = cell; grid.spacing = Vector2.one * gap;
            grid.constraint = horizontal ? GridLayoutGroup.Constraint.FixedRowCount : GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = horizontal ? 1 : cols;
            var fit = content.gameObject.AddComponent<ContentSizeFitter>();
            if (horizontal) fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            else fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var sr = view.gameObject.AddComponent<ScrollRect>(); sr.viewport = view; sr.content = content;
            sr.horizontal = horizontal; sr.vertical = !horizontal; sr.movementType = ScrollRect.MovementType.Clamped; sr.scrollSensitivity = 40;
            scrollPending.Add((sr, openPanel + "/" + key, horizontal));
            if (!horizontal) ScrollFade.Add(sr, Hex("fbf6ea"));
            return content;
        }
        void ApplyScrolls()
        {
            foreach (var (sr, key, hor) in scrollPending)
            {
                if (!sr) continue;
                LayoutRebuilder.ForceRebuildLayoutImmediate(sr.content);
                bool saved = scrollAt.TryGetValue(key, out var v);
                if (hor) sr.horizontalNormalizedPosition = saved ? v : 0;
                else sr.verticalNormalizedPosition = saved ? v : 1;
                sr.onValueChanged.AddListener(p => scrollAt[key] = hor ? p.x : p.y);
            }
            scrollPending.Clear();
        }
        Image Cell(RectTransform parent, string name, Color fill, bool selected, Action onClick, bool filled = true)
        {
            var spr = selected ? SlotActive : filled ? SlotFilled : SlotIdle;
            var im = Panel(parent, name, Color.white, spr, onClick != null);
            if (onClick != null) KitClick(im, onClick);
            return im;
        }
        RectTransform Slot(RectTransform grid, string id, int count, bool selected, Action onClick, Color? fill = null)
        {
            var cell = Cell(grid, id == null ? "slot" : "slot " + id, fill ?? CreamDark, selected, id == null ? null : onClick, id != null).rectTransform;
            if (id == null) return cell;
            var im = KitGlyph(cell, "icon", Icon(id)); im.rectTransform.Fill(13);
            if (!im.enabled) Single(Label(cell, ShortName(id), FsMin, Ink)).rectTransform.Fill(6);
            if (count > 1)
            {
                var c = Label(cell, count.ToString(), FsMin, Ink, true, TextAlignmentOptions.BottomRight);
                c.Pad(5, 5, 10, 5); c.outlineWidth = .12f; c.outlineColor = new Color32(255, 250, 238, 245);
            }
            return cell;
        }
        void ProductCard(RectTransform grid, string id, int price, bool selected, bool affordable, string badge, Action onClick)
        {
            var r = Cell(grid, "card " + id, Cream, selected, onClick).rectTransform;
            KitGlyph(r, "icon", Icon(id)).Dock(.5f, 1, .5f, 1, 0, -12, 94, 94);
            Single(Label(r, ShortName(id), FsMin, WoodDark, true)).LowL(6, 51, 156, 40);
            Clover(r, 30).LowL(28, 15, 30, 30);
            Label(r, price.ToString(), FsMin, affordable ? Ink : Red, true, TextAlignmentOptions.Left).LowL(66, 10, 90, 40);
            if (badge != null) Chip(r, badge, Hex("f4c9be"), 72, 36).TopL(4, 4, 72, 36);
        }

        void SplitCards(RectTransform b)
        {
            // Unified single big panel with internal right detail sub-card (no 16px scene gap or corner-riding close button)
            Panel(b, "split rule", Rule, FlatSmall, false).TopL(966, 108, 2f, 756);
        }
        static void DashedLine(RectTransform parent, float y, float width)
        {
            var row = Rect("divider", parent).Dock(.5f, 1, .5f, .5f, 0, y, width, 2);
            int n = Mathf.Max(1, Mathf.RoundToInt(width / 18));
            for (int i = 0; i < n; i++) Panel(row, "dash", Rule, FlatSmall, false).LowL(i * width / n, 0, width / n * .48f, 1.5f);
        }
        RectTransform ItemDetailSurface(RectTransform p) => SubPanel(p, "detail", Color.white, false).rectTransform
            .Place(Vector2.one, Vector2.one, DetailAt, DetailSize);

        RectTransform DetailCard(RectTransform parent, string id, string extra, bool compact = false)
        {
            var card = ItemDetailSurface(parent);
            var def = GameData.Item(id);
            if (def == null) return card;
            float well = compact ? 116 : 168, width = DetailSize.x - 92;
            var w = SubPanel(card, "well", Color.white, false).Dock(.5f, 1, .5f, 1, 0, -24, well + 34, well);
            KitGlyph(w, "art", Icon(id)).rectTransform.Fill(12);
            float y = 30 + well;
            Single(Label(card, def.name, FsTitle, WoodDark, true)).Dock(.5f, 1, .5f, 1, 0, -y, width, 60);
            y += 58;
            Chip(card, def.tag ?? "", TabColor(TabOf(id)), 124, 38).Dock(.5f, 1, .5f, 1, 0, -y, 124, 38);
            y += 52; DashedLine(card, -y, width); y += 16;
            string text = (def.desc ?? "") + (string.IsNullOrWhiteSpace(extra) ? "" : "\n" + extra);
            var desc = Label(card, text, FsSub, Ink, false, TextAlignmentOptions.TopLeft);
            float maxH = compact ? 404 - y : 515 - y;
            float h = Mathf.Clamp(desc.GetPreferredValues(text, width, 0).y + 6, 40, Mathf.Max(40, maxH));
            desc.Dock(.5f, 1, .5f, 1, 0, -y, width, h); desc.overflowMode = TextOverflowModes.Ellipsis;
            if (!compact && !string.IsNullOrEmpty(def.quip))
            {
                var q = Panel(card, "quip box", Hex("f3eee4"), FlatSmall, false).Dock(.5f, 1, .5f, 1, 0, -y - h - 14, width, 74);
                var quote = Label(q, "「" + def.quip + "」", FsMin, Muted, false, TextAlignmentOptions.Left);
                quote.Pad(14, 4, 14, 4); quote.overflowMode = TextOverflowModes.Ellipsis;
            }
            return card;
        }
        void Stepper(RectTransform parent, Vector2 pos, int max)
        {
            max = Mathf.Max(1, max); qty = Mathf.Clamp(qty, 1, max);
            var row = Rect("stepper", parent).Dock(.5f, 0, .5f, 0, pos.x, pos.y, 474, TouchMin);
            void Change(int n) { qty = Mathf.Clamp(n, 1, max); Fill(openPanel); }
            var minus = Button(row, "−", CreamDark, WoodDark, 40, () => Change(qty - 1), Kit5("btn_minus") ?? Circle);
            minus.LowL(0, 0, TouchMin, TouchMin); minus.interactable = qty > 1;
            minus.GetComponentInChildren<TextMeshProUGUI>().enabled = !Kit5("btn_minus");
            Label(row, qty.ToString(), FsTitle, WoodDark, true).LowL(90, 0, 114, TouchMin);
            var plus = Button(row, "+", CreamDark, WoodDark, 40, () => Change(qty + 1), Kit5("btn_plus") ?? Circle);
            plus.LowL(208, 0, TouchMin, TouchMin); plus.interactable = qty < max;
            plus.GetComponentInChildren<TextMeshProUGUI>().enabled = !Kit5("btn_plus");
            var most = Button(row, $"最多 {max}", CreamDark, Ink, FsMin, () => Change(max));
            most.LowR(0, 0, 162, TouchMin); most.interactable = qty < max;
        }
        void CloverLine(RectTransform parent, Vector2 pos, string label, string value, Color valueColor)
        {
            var row = Rect("clover line", parent).Dock(.5f, 0, .5f, 0, pos.x, pos.y, 490, 46);
            Label(row, label, FsSub, Ink, false, TextAlignmentOptions.Right).TopL(0, 0, 214, 46);
            Clover(row, 34).TopL(224, 6, 34, 34);
            Label(row, value, FsBody, valueColor, true, TextAlignmentOptions.Left).TopL(266, 0, 214, 46);
        }
        void CloverChip(RectTransform box)
        {
            var c = Panel(box, "clover chip", Color.white, DarkGlass, false).TopR(124, 22, 186, 52);
            Clover(c, 35).TopL(11, 8, 35, 35);
            Single(Label(c, session.S.clover.ToString(), FsSub, WoodDark, true, TextAlignmentOptions.Right)).Pad(48, 0, 16, 0);
        }
        Button MainButton(RectTransform card, string label, Action act)
        {
            bool use = openPanel == "bag";
            var b = Button(card, label, use ? Grass : Yellow, WoodDark, FsBody, act);
            b.Dock(.5f, 0, .5f, 0, 0, 28, 280, TouchMin);
            return b;
        }
        void Hint(RectTransform parent, string text, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            Label(parent, text, FsSub, Muted).rectTransform.Place(anchor, new Vector2(.5f, .5f), pos, size);
        }
        void HowTo(RectTransform card, string text)
        {
            var strip = SubPanel(card, "how to", Hex("f0eddf")).Dock(.5f, 0, .5f, 0, 0, 34, DetailSize.x - 88, 100);
            KitImage(strip, "quest_mark", 38).Dock(0, .5f, 0, .5f, 16, 0, 38, 38);
            Label(strip, text, FsMin, Ink, false, TextAlignmentOptions.Left).Pad(68, 6, 16, 6);
        }

        void FillBag()
        {
            var s = session.S; int slots = Crafting.BagSlots(s);
            var b = NewBox($"背包   {s.inventory.Count}/{slots}", ItemBox); SplitCards(b);
            ItemTabsRow(b, new Vector2(40, -89), s.inventory.Select(st => st.id));
            var shown = s.inventory.Where(st => itemTab == "all" || TabOf(st.id) == itemTab).ToList();
            if (!shown.Any(st => st.id == selectedItem)) selectedItem = shown.FirstOrDefault()?.id;
            var grid = SlotGrid(b, "bag", new Vector2(54, -196), new Vector2(880, 660), Vector2.one * 148, 14, 5);   // 4 rows fit inside the sheet with a margin (were clipped by 4 px)
            foreach (var st in shown)
            {
                var id = st.id;
                Slot(grid, id, st.count, selectedItem == id, () => { selectedItem = id; Fill("bag"); });
            }
            if (itemTab == "all") for (int i = shown.Count; i < slots; i++) Slot(grid, null, 0, false, null);
            var def = selectedItem == null ? null : GameData.Item(selectedItem);
            if (def == null)
            {
                Hint(ItemDetailSurface(b), "背包是空的", Vector2.one * .5f, Vector2.zero, new Vector2(460, 60)); return;
            }
            string extra = !(def.desc ?? "").Contains("出货") && Farm.PriceOf(selectedItem) is int price ? $"出货价 {price}" : null;
            var card = DetailCard(b, selectedItem, extra);
            var (label, act, hint) = BagAction(selectedItem);
            if (act != null) MainButton(card, label, act);
            else if (hint != null) HowTo(card, hint);
        }
        (string label, Action act, string hint) BagAction(string id)
        {
            var def = GameData.Item(id);
            if (def.food != null) return ("使用", () => session.Eat(id), null);
            // 12-05 (WP-3C): the bottle's note stays readable until the player puts it away.
            if (id == "item_bottle") return ("打开", () => {
                var bottle = Fishing.OpenBottle(session.S, IslandNotes.Bottles);
                if (bottle.clover == 0) return;
                session.Save(); session.AfterAction();
                Ask("漂流瓶", $"{bottle.message}\n四叶草 +{bottle.clover}", "收好", () => Open("bag"), () => Open("bag"));
            }, null);
            if (def.book != null) return ("去学技能", () => OpenParty("skills"), null);
            if (id == "item_fox_bell")
            {
                var fox = session.S.pets.FirstOrDefault(p => !string.IsNullOrEmpty(GameData.Species(p.species).humanForm))?.uid;
                return ("去化形", () => { if (fox != null) OpenParty("growth", fox); else session.Say("要先有一只焰尾狐"); }, null);
            }
            if (def.tag == "进化石") return ("去进化", () => OpenParty("growth"), null);
            if (id == "item_torch") return ("点亮", () => session.Use(id), null);
            if (id == "item_campfire")
                return session.Area is ExpeditionArea ? ("放下营火", () => { Close(); session.Use(id); }, null) : (null, null, "在远征岛放下：照明过夜，雾怪不敢靠近");
            if (id == "item_tent") return (null, null, "在点着的营火旁按「互动」，就能睡一晚");
            if (House.IsFurniture(id)) return session.Area is HouseArea ? ("去布置", () => Open("decorate"), null) : (null, null, "进小屋后，在「布置」里摆放");
            return def.tag switch
            {
                "捕捉" => (null, null, "靠近野生宠物按「扔网」\n对战里也能用"),
                "种子" => (null, null, "站在开垦好的农田上按「播种」"),
                "材料" => (null, null, "「制作」时用得上"), "作物" => (null, null, "放进出货箱，明早换成四叶草"),
                _ => (null, null, def.tool ? "带在身上就会自动用上" : null)
            };
        }

        void FillStorage()
        {
            var s = session.S; int slots = Crafting.BagSlots(s);
            var store = s.storage ?? new List<ItemStack>();
            var b = NewBox("仓库", ItemBox);
            ItemTabsRow(b, new Vector2(40, -88), s.inventory.Concat(store).Select(st => st.id));
            void Column(float x, string head, string tip, List<ItemStack> list, int cap, string key, Action<string> move)
            {
                Label(b, head, FsBody, WoodDark, true, TextAlignmentOptions.Left).TopL(x, 188, 340, 50);
                Label(b, tip, FsMin, Muted, false, TextAlignmentOptions.Right).TopL(x + 312, 190, 376, 48);
                var grid = SlotGrid(b, key, new Vector2(x, -248), new Vector2(688, 504), Vector2.one * 116, 12, 5);
                foreach (var st in list)
                {
                    var id = st.id;
                    if (itemTab == "all" || itemTab == TabOf(id)) Slot(grid, id, st.count, false, () => move(id));
                }
                if (itemTab == "all") for (int i = list.Count; i < cap; i++) Slot(grid, null, 0, false, null);
            }
            Column(52, $"背包  {s.inventory.Count}/{slots}", "点一格，整堆存入 →", s.inventory, slots, "bag", id => session.Deposit(id));
            Column(856, $"仓库  {store.Count} 种", "← 点一格，整堆取回", store, Mathf.Max(20, (store.Count + 4) / 5 * 5), "chest", id => session.Withdraw(id));
            Panel(b, "divider", Rule, FlatSmall, false).TopL(800, 196, 1.5f, 546);
            var put = Button(b, "全部存入", Yellow, Ink, FsBody, () => session.DepositAll()); put.LowL(48, 44, 254, 86);
            var take = Button(b, "全部取回", Grass, Color.white, FsBody, () => session.WithdrawAll()); take.LowR(48, 44, 254, 86);
            Label(b, "工具和食物会留在身上", FsMin, Muted, false, TextAlignmentOptions.Left).LowL(323, 58, 406, 54);
            put.interactable = s.inventory.Count != 0; take.interactable = store.Count != 0;
        }

        void FillShip()
        {
            var s = session.S; var shipping = Farm.Of(s).shipping;
            var b = NewBox("出货箱", ItemBox); SplitCards(b);
            var sell = s.inventory.Where(st => Farm.Shippable(st.id)).ToList();
            if (!sell.Any(st => st.id == selectedShip)) { selectedShip = sell.FirstOrDefault()?.id; qty = 1; }
            Label(b, "背包里能卖的", FsBody, WoodDark, true, TextAlignmentOptions.Left).TopL(46, 105, 540, 48);
            var grid = SlotGrid(b, "sell", new Vector2(44, -165), new Vector2(900, 385), Vector2.one * 118, 12, 7);
            foreach (var st in sell)
            {
                var id = st.id;
                Slot(grid, id, st.count, selectedShip == id, () => { if (id != selectedShip) qty = 1; selectedShip = id; Fill("ship"); });
            }
            if (sell.Count == 0) Hint(b, "作物、浆果、鱼和雾晶都能出货", new Vector2(0, 1), new Vector2(493, -340), new Vector2(836, 64));
            var tray = SubPanel(b, "box").LowL(44, 46, 900, 253);
            KitImage(tray, "act_ship", 44).TopL(20, 20, 44, 44);
            Label(tray, $"已装箱 {shipping.Sum(st => st.count)} 件 · 明早到账", FsSub, Ink, true, TextAlignmentOptions.Left).TopL(78, 15, 370, 54);
            Clover(tray, 34).TopL(461, 25, 34, 34);
            Label(tray, "+" + Farm.ShippingValue(s), FsBody, GrassDark, true, TextAlignmentOptions.Left).TopL(501, 16, 192, 52);
            if (shipping.Count > 0) Label(tray, "点一格取回", FsMin, Muted).TopR(12, 20, 182, 46);
            var row = SlotGrid(tray, "box", new Vector2(18, -89), new Vector2(864, 118), Vector2.one * 118, 12, 1, true);
            foreach (var st in shipping) { var id = st.id; Slot(row, id, st.count, false, () => session.Unship(id)); }
            if (shipping.Count == 0) Hint(tray, "放进去的东西，明早 6 点换成四叶草", Vector2.one * .5f, new Vector2(0, -18), new Vector2(822, 60));
            if (selectedShip == null)
            {
                Hint(ItemDetailSurface(b), "去远征岛采集，或在农田种点东西吧", Vector2.one * .5f, Vector2.zero, new Vector2(480, 90)); return;
            }
            var sel = selectedShip; int have = Inventory.CountOf(s.inventory, sel), each = Farm.PriceOf(sel) ?? 0;
            var card = DetailCard(b, sel, $"背包里有 {have}", true);
            Stepper(card, new Vector2(0, 128), have);
            CloverLine(card, new Vector2(0, 232), $"放入 {qty} 个，值", "+" + each * qty, GrassDark);
            MainButton(card, $"放入 {qty} 个", () => { int n = qty; qty = 1; session.Ship(sel, n); });
        }

        static int Makeable(GameState s, RecipeDef r) => r.cost.Count == 0 ? 99 :
            r.cost.Min(kv => Inventory.CountOf(s.inventory, kv.Key) / Math.Max(1, kv.Value));

        void FillCraft()
        {
            var s = session.S;
            var recipes = GameData.Recipes.Where(r => Crafting.Unlocked(s, r.id)).ToList();
            var b = NewBox("制作", ItemBox); SplitCards(b);
            ItemTabsRow(b, new Vector2(40, -89), recipes.Select(r => r.@out));
            var shown = recipes.Where(r => itemTab == "all" || TabOf(r.@out) == itemTab)
                .OrderByDescending(r => Makeable(s, r) > 0 && Crafting.StationOk(s, r.id)).ToList();
            if (!shown.Any(r => r.id == selectedRecipe)) { selectedRecipe = shown.FirstOrDefault()?.id; qty = 1; }
            var grid = SlotGrid(b, "craft", new Vector2(44, -192), new Vector2(900, 658), new Vector2(168, 198), 12, 5);
            foreach (var r in shown)
            {
                var id = r.id; bool here = Crafting.StationOk(s, id), can = Makeable(s, r) > 0;
                var c = Cell(grid, "recipe " + id, Cream, selectedRecipe == id, () =>
                { if (selectedRecipe != id) qty = 1; selectedRecipe = id; Fill("craft"); }).rectTransform;
                var icon = KitGlyph(c, "icon", Icon(r.@out)); icon.TopL(38, 12, 92, 92);
                if (!can) icon.color = new Color(1, 1, 1, .86f);
                Single(Label(c, ShortName(r.@out) + (r.n > 1 ? $" ×{r.n}" : ""), FsMin, Ink, true)).LowL(6, 50, 156, 40);
                Label(c, !here ? "回家做" : can ? "能做" : "缺材料", FsMin, here && can ? GrassDark : !can ? Red : Muted).LowL(6, 10, 156, 38);
                if (r.station == "workbench")
                {
                    // 11-28 review: a cocoa tint and a little more inset make the hammer easier to recognize.
                    var badge = KitImage(c, "act_build", 30); badge.color = new Color(1, 1, 1, .6f); badge.TopR(9, 9, 30, 30);   // (a tint would only darken the cocoa glyph; softening it with alpha lightens it)
                }
            }
            var sel = selectedRecipe == null ? null : GameData.Recipe(selectedRecipe);
            if (sel == null) return;
            int most = Makeable(s, sel); bool station = Crafting.StationOk(s, sel.id);
            var card = DetailCard(b, sel.@out, (sel.n > 1 ? $"一次做 {sel.n} 个　" : "") + (sel.station == "workbench" ? "在家园工作台制作" : ""), true);
            Stepper(card, new Vector2(0, 128), Math.Min(20, most));
            var mats = sel.cost.ToList();
            var materials = SlotGrid(card, "materials", new Vector2(36, -418), new Vector2(506, 102), new Vector2(117, 98), 10, 1, true);
            foreach (var kv in mats)
            {
                int have = Inventory.CountOf(s.inventory, kv.Key), use = kv.Value * qty;
                var m = SubPanel(materials, "material").rectTransform;
                KitGlyph(m, "icon", Icon(kv.Key)).TopL(6, 8, 43, 43);
                Single(Label(m, $"×{use}", FsMin, have >= use ? Ink : Red, true)).TopL(49, 9, 66, 41);
                Single(Label(m, $"有 {have}", FsMin, have >= use ? Muted : Red)).LowL(4, 5, 109, 37);
            }
            var make = MainButton(card, !station ? "回家园做" : most == 0 ? "材料不够" : $"制作 {qty} 个",
                () => { int n = qty; qty = 1; session.CraftMany(sel.id, n); });
            make.interactable = station && most > 0;
        }

        void FillStore(string panel)
        {
            var s = session.S; bool seeds = panel == "seeds";
            var stock = seeds ? GameData.CropIds.Select(c => (id: GameData.Crops[c].seed, price: GameData.Crops[c].seedPrice, crop: c)).ToList()
                : Town.Stock(s).Select(e => (id: e.id, price: e.price, crop: (string)null)).ToList();
            var today = seeds ? new HashSet<string>() : new HashSet<string>(stock.Skip(GameData.Shop.Count).Select(e => e.id));
            var b = NewBox(seeds ? "种子摊" : "杂货铺", ItemBox); SplitCards(b); CloverChip(b);
            if (!seeds) ItemTabsRow(b, new Vector2(40, -89), stock.Select(e => e.id));
            var shown = stock.Where(e => seeds || itemTab == "all" || TabOf(e.id) == itemTab).ToList();
            if (!shown.Any(e => e.id == selectedShop)) { selectedShop = shown.FirstOrDefault().id; qty = 1; }
            float top = seeds ? 105 : 192;
            var grid = SlotGrid(b, "shop", new Vector2(44, -top), new Vector2(900, 850 - top), new Vector2(168, 198), 12, 5);
            foreach (var e in shown)
            {
                var id = e.id;
                ProductCard(grid, id, e.price, id == selectedShop, s.clover >= e.price, today.Contains(id) ? "今日" : null,
                    () => { if (selectedShop != id) qty = 1; selectedShop = id; Fill(panel); });
            }
            var sel = shown.FirstOrDefault(e => e.id == selectedShop); if (sel.id == null) return;
            string extra = seeds ? $"果实出货价 {Farm.PriceOf(GameData.Crops[sel.crop].crop)}" : "";
            int have = Inventory.CountOf(s.inventory, sel.id);
            if (have > 0) extra += (extra.Length > 0 ? "　" : "") + $"背包里有 {have}";
            var card = DetailCard(b, sel.id, extra, true);
            Stepper(card, new Vector2(0, 128), Mathf.Min(99, s.clover / Mathf.Max(1, sel.price)));
            int cost = qty * sel.price;
            CloverLine(card, new Vector2(0, 232), "共", cost.ToString(), cost <= s.clover ? Ink : Red);
            var buy = MainButton(card, cost <= s.clover ? $"买 {qty} 个" : $"还差 {cost - s.clover}",
                () => { int n = qty; qty = 1; if (seeds) session.BuySeed(sel.crop, n); else session.Buy(sel.id, n); });
            buy.interactable = cost <= s.clover;
        }

        // ---------- lightweight farm seed picker strip ----------
        RectTransform seedPicker;
        Vector3 seedPlotPos;

        void ShowSeedPicker(HomeArea home, Spot plot)
        {
            if (home == null || plot == null || openPanel != null || !hudRoot) return;
            var seeds = home.AvailableSeeds();
            if (seeds.Count <= 1) return;
            if (!seedPicker)
                seedPicker = Panel(hudRoot, "seed picker", Color.white, SubCardSprite, false, true).rectTransform;
            foreach (Transform ch in seedPicker) Destroy(ch.gameObject);
            seedPlotPos = plot.pos;
            var ordered = seeds.OrderByDescending(st => st.id == HomeArea.LastSeed).ToList();
            float cellW = 108, gap = 12, pad = 22;
            float width = Mathf.Max(340, pad * 2 + ordered.Count * cellW + (ordered.Count - 1) * gap);
            seedPicker.Dock(.5f, 0, .5f, 0, 0, 56, width, 174);
            seedPicker.gameObject.SetActive(true);
            Label(seedPicker, "选要播的种子", FsMin, WoodDark, true, TextAlignmentOptions.Left).TopL(22, 10, 220, 34);
            var xBtn = Button(seedPicker, "×", CreamDark, WoodDark, FsSub, HideSeedPicker);
            xBtn.TopR(12, 8, 44, 38);
            for (int i = 0; i < ordered.Count; i++)
            {
                var st = ordered[i]; string seedId = st.id;
                bool last = seedId == HomeArea.LastSeed;
                var cell = Slot(seedPicker, seedId, st.count, last, () => PickSeedAndPlant(home, plot, seedId), Cream);
                cell.LowL(pad + i * (cellW + gap), 16, cellW, cellW);
                var crop = GameData.CropBySeed(seedId);
                if (crop != null)
                {
                    var tag = Single(Label(cell, last ? "上次·" + crop.name : crop.name, 18, last ? goldDistance : Ink, true));
                    tag.TopL(4, 2, cellW - 8, 26);
                }
            }
            UiMotion.PopIn(seedPicker);
        }

        void PickSeedAndPlant(HomeArea home, Spot plot, string seedId)
        {
            HideSeedPicker();
            if (home == null || plot == null || session == null || openPanel != null) return;
            HomeArea.LastSeed = seedId;
            home.PickedSeed = seedId;
            session.Act(plot);
        }

        void HideSeedPicker()
        {
            if (seedPicker) seedPicker.gameObject.SetActive(false);
        }

        void UpdateSeedPicker()
        {
            if (!seedPicker || !seedPicker.gameObject.activeSelf) return;
            if (openPanel != null || !(session?.Area is HomeArea) || (session.player && Vector3.Distance(session.player.position, seedPlotPos) > 2.4f))
                HideSeedPicker();
        }
    }
}
