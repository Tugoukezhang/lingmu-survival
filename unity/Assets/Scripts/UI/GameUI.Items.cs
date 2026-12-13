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
        // 12-12 (QR, review round 9): Leave a full thumb row between the header and stock, with a separate footer for quantity controls. 建议
        // 12-13 (QW, owner feedback): 分类共用分段键，六个页签与五列物品共用同一列宽。 建议
        static readonly Vector2 ItemBox = new Vector2(168 * GridStep, 98 * GridStep), DetailAt = new Vector2(-4 * GridStep, -12 * GridStep),
            DetailSize = new Vector2(60 * GridStep, 82 * GridStep);
        // 12-12 (QR, review round 9): Use the category's own wash for the tab, without loading a second skin. 建议
        static readonly (string key, string label, string icon)[] ItemTabs =
        {
            ("all","全部","hud_bag"), ("tool","工具","act_axe"), ("food","吃的","heart"),
            ("mat","材料","act_build"), ("seed","种子","act_seed"), ("other","其他","sparkle")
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
        // 12-12 (QR, review round 9): There is no item rarity field. Use existing special items and types for soft washes, without assigning gameplay tiers. 建议
        static Color ItemWash(string id)
        {
            var def = GameData.Item(id);
            if (id is "item_fish_gold" or "item_fox_bell" or "item_foxwick") return Hex("fff0ce");
            if (def?.tag == "进化石" || def?.book != null) return Hex("f4ecfa");
            if (id is "item_crystal" or "item_bottle" || def?.netMult > 1) return Hex("e5f3f5");
            return Color.Lerp(Milk, TabColor(TabOf(id)), .16f);
        }

        void ItemTabsRow(RectTransform parent, Vector2 pos, IEnumerable<string> ids)
        {
            var have = new HashSet<string>(ids.Select(TabOf));
            if (itemTab != "all" && !have.Contains(itemTab)) itemTab = "all";
            float x = pos.x;
            // 12-12 (QR, review round 9): Keep icon and label together across inventory and store. 建议
            foreach (var (key, label, icon) in ItemTabs)
            {
                if (key != "all" && !have.Contains(key)) continue;
                var k = key;
                bool on = key == itemTab;
                // 12-13 (QW, owner feedback): 分类共用分段键，六个页签与五列物品共用同一列宽。 建议
                Segment(parent, "tab " + label, label, on, () =>
                {
                    if (itemTab != k) { itemTab = k; qty = 1; Fill(openPanel); }
                }, x, -pos.y, 16 * GridStep, Target, Kit(icon) ?? Icon(icon));
                x += 16 * GridStep;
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
            // 12-12 (QR, review round 9): Fit interactive cells to the settled canvas so the opening tween cannot change column count. 建议
            if (key != "materials")
            {
                float tap = UiPress.TapSize(modalSafe);
                // 12-13 (QW, owner feedback): 背包先把格间留白分给两侧触区，高密度屏也能完整显示四行。
                if (openPanel == "bag" && key == "bag") tap -= gap;
                cell = Vector2.Max(cell, Vector2.one * tap);
                if (!horizontal) cols = Mathf.Clamp(Mathf.FloorToInt((size.x + gap) / (cell.x + gap)), 1, cols);
            }
            grid.childAlignment = horizontal ? TextAnchor.MiddleLeft : TextAnchor.UpperCenter;
            grid.cellSize = cell; grid.spacing = Vector2.one * gap;
            grid.constraint = horizontal ? GridLayoutGroup.Constraint.FixedRowCount : GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = horizontal ? 1 : cols;
            var fit = content.gameObject.AddComponent<ContentSizeFitter>();
            if (horizontal) fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            else fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var sr = view.gameObject.AddComponent<ScrollRect>(); sr.viewport = view; sr.content = content;
            sr.horizontal = horizontal; sr.vertical = !horizontal; sr.movementType = ScrollRect.MovementType.Clamped; sr.scrollSensitivity = 40;
            scrollPending.Add((sr, openPanel + "/" + key, horizontal));
            // 12-12 (QT, precision round): Reserve an undimmed price baseline and a little overscan for the seal. 建议
            if (key == "shop") grid.padding = new RectOffset(0, 0, 6, 8);
            // 12-12 (QT, precision round): Fade into the actual backing. Keep the last full row legible. 建议
            if (!horizontal)
            {
                bool oat = key is "shop" or "chest" or "sell";
                ScrollFade.Add(sr, oat ? CreamDark : Cream, oat || key == "craft" ? 24 : 72);
            }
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
            // 12-12 (QT, precision round): Recess occupied slots without multiplying the tint into the gold ring. 建议
            var spr = selected ? SlotActive : filled ? SlotFilled : SlotIdle;
            var im = Panel(parent, name, filled && !selected ? Color.Lerp(Color.white, fill, .10f) : Color.white, spr, onClick != null);
            if (onClick != null) KitClick(im, onClick);
            return im;
        }
        RectTransform Slot(RectTransform grid, string id, int count, bool selected, Action onClick, Color? fill = null)
        {
            // 12-12 (QR, review round 9): Keep stack counts off the illustration and show selection with both colour and shape. 建议
            var cell = Cell(grid, id == null ? "slot" : "slot " + id, id == null ? Color.white : fill ?? ItemWash(id),
                selected, id == null ? null : onClick, id != null).rectTransform;
            // 12-12 (QT, precision round): Use the existing stitched slice for empty shipping and furniture places only. 建议
            if (id == null)
            {
                if (openPanel is "ship" or "decorate")
                {
                    Panel(cell, "stitches", new Color(1, 1, 1, .42f), Kit5("panel_card_dashed") ?? SlotIdle, false).rectTransform.Fill(4);
                    var trace = KitGlyph(cell, "trace", openPanel == "ship" ? Kit("act_ship") : Icon("item_furn_chair"));
                    trace.rectTransform.Fill(32); trace.color = Hex("866443", .14f);
                }
                return cell;
            }
            // 12-12 (QT, precision round): Let each object sit on a soft contact shadow inside its well. 建议
            Panel(cell, "contact", Hex("C4B297", .28f), FlatCircle, false).Dock(.5f, 0, .5f, 0, 0, 16, 82, 16);
            var im = KitGlyph(cell, "icon", Icon(id)); im.rectTransform.Fill(18);
            if (!im.enabled) Single(Label(cell, ShortName(id), FsMin, Ink)).rectTransform.Fill(6);
            if (selected) SelectionMark(cell);
            if (count > 1)
            {
                string value = count.ToString();
                // 12-12 (QT, precision round): A cocoa count stays readable over pale items. 建议
                // 12-13 (QW, owner feedback): 分类共用分段键，六个页签与五列物品共用同一列宽。 建议
                var badge = Panel(cell, "count", WoodMid, Capsule, false).LowR(GridStep, GridStep, GridCeil(2 * GridStep + FsMin * value.Length), 4 * GridStep);
                Single(Label(badge, value, FsMin, Ivory, true)).rectTransform.Fill();
            }
            return cell;
        }
        void ProductCard(RectTransform grid, string id, int price, bool selected, bool affordable, string badge, Action onClick)
        {
            // 12-12 (QT, precision round): Stack a milk card, a recessed selection and an independent bottom-anchored price. 建议
            bool seeds = openPanel == "seeds";
            var card = Panel(grid, "card " + id, Color.white, MilkCard);
            var r = card.rectTransform;
            KitClick(card, onClick);
            if (selected) Panel(r, "recess", Color.white, SlotActive, false).rectTransform.Fill(3);
            float d = seeds ? 132 : 104;
            var picture = Rect("picture", r).Dock(.5f, 1, .5f, 1, seeds ? -36 : 0, -9, d, d);
            Panel(picture, "contact", Hex("C4B297", .28f), FlatCircle, false).LowL(2, 0, d - 4, 16);
            KitGlyph(picture, "icon", Icon(id)).rectTransform.Fill();
            var name = Single(Label(r, ShortName(id), FsMin, WoodDark, true));
            name.Dock(.5f, 0, .5f, 0, 0, 59, seeds ? 270 : 188, 38);
            // 12-13 (QW, owner feedback): 商品价格收成浅色小签，余额不足用浅红底和深红字。 建议
            // 12-13 (QW, owner feedback): 区分图案区和价签，持有不足保留警示色。 建议
            var priceTag = Panel(r, "price", affordable ? WoodMid : RoseTint, Capsule, false)
                .Dock(.5f, 0, .5f, 0, 0, GridStep, 15 * GridStep, 5 * GridStep);
            string digits = price.ToString();
            // 12-13 (QW, owner feedback): 深底价签用反白数字。 建议
            var amount = Single(Label(priceTag, digits, FsBody, affordable ? Ivory : Hex("994736"), true));
            float run = Mathf.Min(9 * GridStep, amount.GetPreferredValues(digits).x + GridStep);
            Clover(priceTag, 36).Middle(-run * .5f, 0, 36, 36);
            amount.Middle(18, 0, run, 44);
            if (seeds)
            {
                var crop = GameData.CropBySeed(id);
                if (crop != null) Chip(r, $"{crop.days}天", LeafTint, 88, 42).TopR(16, 60, 88, 42);
            }
            if (badge != null) Chip(r, badge, LeafTint, 76, 36).TopL(2, 4, 76, 36);
            if (selected) SelectionMark(r, 50);
        }

        void SplitCards(RectTransform b)
        {
            // Unified single big panel with internal right detail sub-card (no 16px scene gap or corner-riding close button)
            // 12-12 (QR, review round 9): Align the column rule with the detail sheet. 建议
            // 12-13 (QW, owner feedback): 分类共用分段键，六个页签与五列物品共用同一列宽。 建议
            Panel(b, "split rule", Rule, FlatSmall, false).TopL(102 * GridStep, -DetailAt.y, 2, DetailSize.y);
        }
        static void DashedLine(RectTransform parent, float y, float width)
        {
            // 12-12 (QT, precision round): One existing dotted artwork replaces dozens of separate images and layout objects. 建议
            var divider = KitGlyph(parent, "divider", Kit5("deco_rule_dots"));
            divider.preserveAspect = false; divider.color = new Color(1, 1, 1, .55f);
            divider.Dock(.5f, 1, .5f, .5f, 0, y, width, 30);
        }
        // 12-12 (QT, precision round): The seed counter is a narrower two-column stall with the same purchasing controls. 建议
        // 12-13 (QW, owner feedback): 种子详情给长说明和数量操作各留一行。 建议
        RectTransform ItemDetailSurface(RectTransform p) => SubPanel(p, "detail", Color.white, false).rectTransform
            .Place(Vector2.one, Vector2.one, DetailAt, openPanel == "seeds" ? new Vector2(DetailSize.x, 79 * GridStep) : DetailSize);

        // 12-13 (QW, owner feedback): 背包只为确有操作的物品留按钮位置。
        RectTransform DetailCard(RectTransform parent, string id, string extra, bool compact = false, string useHint = null, bool hasAction = false)
        {
            var card = ItemDetailSurface(parent);
            var def = GameData.Item(id);
            if (def == null) return card;
            // 12-12 (QT, precision round): Pull the preview medallion over the seam. Keep the existing description and item data. 建议
            bool store = openPanel is "seeds" or "shop";
            // 12-13 (QW, owner feedback): 配方和出货的预览与标题并排，给材料、说明留足行高，商店小图放回卡内。 建议
            bool side = compact && !store;
            float well = side ? 126 : store ? 158 : 168;
            float width = DetailSize.x - 56;
            var w = Medal(card, "well", well, TabColor(TabOf(id)));
            if (side) w.TopL(24, 16, well, well);
            else w.Dock(.5f, 1, .5f, 1, 0, -16, well, well);
            KitGlyph(w, "art", Icon(id)).rectTransform.Fill(well * .11f);
            if (store)
            {
                KitImage(card, "deco_sprout_twin", 48).TopL(102, 78, 48, 38);
                KitImage(card, "orn_cloud", 54).TopR(94, 64, 54, 42);
            }
            float x = side ? 72 : 0, y = side ? 30 : well + 24;
            Single(Label(card, def.name, FsHeading, WoodDark, true)).Dock(.5f, 1, .5f, 1, x, -y, width - 2 * x, 48);
            Chip(card, def.tag ?? "", TabColor(TabOf(id)), 128, 40).Dock(.5f, 1, .5f, 1, x, -y - 52, 128, 40);
            y = side ? 146 : y + 104;
            if (!store) { y += 16; DashedLine(card, -y, width); y += 27; }
            else y += 8;
            // 12-13 (QW, owner feedback): 让使用提示以句号收尾，和下一行物品描述分开。
            string text = (useHint == null ? "" : useHint.Replace("\n", "，") + "。\n") + (def.desc ?? "") + (string.IsNullOrWhiteSpace(extra) ? "" : "\n" + extra);
            // 12-12 (QR, review round 9): Fit real copy above the controls and give a two-line aside its own space, including at large type. 建议
            var desc = Label(card, text, FsSub, Ink, false, TextAlignmentOptions.TopLeft);
            // 12-12 (QT, precision round): Reserve a full four-line block for the longest skill book. 建议
            // 12-13 (QW, owner feedback): 为总价、材料和计数器保留独立空间，背包另留引言框。 建议
            // 12-13 (QW, owner feedback): 先预留引言与操作的实际高度，再按说明行数收紧纸卡。 建议
            bool quoteShown = !compact && !string.IsNullOrEmpty(def.quip);
            const float quoteGap = 12, quoteHeight = 86;
            float footer = (quoteShown ? quoteGap + quoteHeight : 0) + (hasAction ? 16 : 2) * GridStep;
            float end = !compact ? card.sizeDelta.y - footer : openPanel == "craft" ? 38 * GridStep : card.sizeDelta.y - 37 * GridStep;
            // 12-13 (QW, owner feedback): 分类共用分段键，六个页签与五列物品共用同一列宽。 建议
            if (store) desc.alignment = TextAlignmentOptions.Top;
            float h = Mathf.Clamp(GridCeil(desc.GetPreferredValues(text, width, 0).y + GridStep), 5 * GridStep, end - y);
            desc.Dock(.5f, 1, .5f, 1, 0, -y, width, h);
            desc.enableAutoSizing = true; desc.fontSizeMin = FsMin; desc.fontSizeMax = FsSub * TextScale;
            // 12-13 (QW, owner feedback): 引言紧随正文，顶锚固定，商店、出货和制作保留原卡高。
            if (!compact) card.sizeDelta = new Vector2(DetailSize.x, Mathf.Min(DetailSize.y, GridCeil(y + h + footer)));
            if (quoteShown)
            {
                // 12-13 (QW, owner feedback): 引语用内凹纸条，与物品说明分层。 建议
                var q = Panel(card, "quip box", Color.white, QuoteCard, false).Dock(.5f, 1, .5f, 1, 0, -y - h - quoteGap, width, quoteHeight);
                var quote = Label(q, "「" + def.quip + "」", FsMin, Muted, false, TextAlignmentOptions.Left);
                // 12-13 (QW, owner feedback): 分类共用分段键，六个页签与五列物品共用同一列宽。 建议
                // 12-13 (QW, owner feedback): 给引语两边留出完整纸边。 建议
                quote.Pad(2 * GridStep, 4, 2 * GridStep, 4);
            }
            return card;
        }
        // 12-13 (QW, owner feedback): 商店、出货和制作共用同一条数量行。
        void Stepper(RectTransform parent, int max)
        {
            // 12-13 (QW, owner feedback): 最多显示真实可选数，零库存或余额不足仍保留一件的预览。 建议
            int available = Mathf.Max(0, max);
            max = Mathf.Max(1, max); qty = Mathf.Clamp(qty, 1, max);
            // 12-13 (QW, owner feedback): 四格等高等圆角，加号与最多之间多留一格，容纳向外扩展的实际触区。 建议
            const float height = 10 * GridStep;
            var row = Rect("stepper", parent).Dock(.5f, 0, .5f, 0, 0, 20 * GridStep, 56 * GridStep, height);
            void Change(int n) { qty = Mathf.Clamp(n, 1, max); Fill(openPanel); }
            var minus = Button(row, "−", Cream, Ink, FsHeading, () => Change(qty - 1), tab: true);
            minus.LowL(0, 0, Target, height); minus.interactable = qty > 1;
            var value = Panel(row, "amount", Color.white, SlotFilled, false).LowL(13 * GridStep, 0, 10 * GridStep, height);
            Single(Label(value, qty.ToString(), FsHeading, WoodDark, true)).Pad(0, 6, 0, 2);
            var plus = Button(row, "+", Cream, Ink, FsHeading, () => Change(qty + 1), tab: true);
            plus.LowL(25 * GridStep, 0, Target, height); plus.interactable = qty < max;
            var most = Button(row, $"最多 {available}", Cream, Ink, FsSub, () => Change(max), tab: true);
            most.LowR(0, 0, 17 * GridStep, height); most.interactable = qty < max;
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
            // 12-12 (QT, precision round): Hold the same high-contrast balance over the awning and on plain sheets. 建议
            // 12-13 (QW, owner feedback): 数量控件对齐底部操作，减、加和最多保持独立触区。 建议
            var c = Panel(box, "clover chip", WoodMid, Capsule, false, true).TopR(14 * GridStep, 2 * GridStep, 24 * GridStep, 6 * GridStep);
            // 12-13 (QW, owner feedback): 货币角标完整留在色条内。 建议
            Clover(c, 50).TopL(6, 4, 50, 50);
            // 12-13 (QW, owner feedback): 数量控件对齐底部操作，减、加和最多保持独立触区。 建议
            Single(Label(c, session.S.clover.ToString(), FsBody, Ivory, true, TextAlignmentOptions.Right)).Pad(66, 0, 22, 0);
        }
        Button MainButton(RectTransform card, string label, Action act)
        {
            bool use = openPanel == "bag";
            // 12-13 (QT, G3 review): Give the purchase the widest, only saturated action. Its label at body size filled only
            // ~29% of the 110-unit key (the styleframes read ~45%), so primary keys use the title size. 建议
            bool store = openPanel is "shop" or "seeds";
            // 12-13 (QW, owner feedback): 数量控件对齐底部操作，减、加和最多保持独立触区。 建议
            var b = Button(card, label, use ? Grass : Yellow, WoodDark, FsHeading, act);
            // 12-12 (QT, precision round): Keep all primary labels clear of the lower lip. 建议
            // 12-13 (QW, owner feedback): 数量控件对齐底部操作，减、加和最多保持独立触区。 建议
            b.Dock(.5f, 0, .5f, 0, 0, 2 * GridStep, (store ? 48 : 42) * GridStep, 12 * GridStep);
            return b;
        }
        void Hint(RectTransform parent, string text, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            Label(parent, text, FsSub, Muted).rectTransform.Place(anchor, new Vector2(.5f, .5f), pos, size);
        }
        void FillBag()
        {
            var s = session.S; int slots = Crafting.BagSlots(s);
            var b = NewBox($"背包   {s.inventory.Count}/{slots}", ItemBox); SplitCards(b);
            // 12-13 (QW, owner feedback): 统一双栏间隔，容纳背包四排、仓库三排及出货明细。 建议
            ItemTabsRow(b, new Vector2(4 * GridStep, -10 * GridStep), s.inventory.Select(st => st.id));
            var shown = s.inventory.Where(st => itemTab == "all" || TabOf(st.id) == itemTab).ToList();
            if (!shown.Any(st => st.id == selectedItem)) selectedItem = shown.FirstOrDefault()?.id;
            // 12-12 (QR, review round 9): Centre the five-column grid under the filters with four fully visible rows. 建议
            // 12-13 (QW, owner feedback): 统一双栏间隔，容纳背包四排、仓库三排及出货明细。 建议
            var grid = SlotGrid(b, "bag", new Vector2(4 * GridStep, -23 * GridStep), new Vector2(96 * GridStep, 71 * GridStep), Vector2.one * (16 * GridStep), 2 * GridStep, 5);
            foreach (var st in shown)
            {
                var id = st.id;
                Slot(grid, id, st.count, selectedItem == id, () => { selectedItem = id; Fill("bag"); });
            }
            // 12-13 (QW, owner feedback): 全部页补足当前容量，筛选时不把其他类别误画成空位。 建议
            if (itemTab == "all")
                for (int i = shown.Count; i < slots; i++) Panel(grid, "slot", new Color(1, 1, 1, .45f), SlotIdle, false);
            var def = selectedItem == null ? null : GameData.Item(selectedItem);
            if (def == null)
            {
                // 12-13 (QW, owner feedback): 空背包只留提示卡，不预留操作区。 建议
                var empty = ItemDetailSurface(b);
                empty.sizeDelta = new Vector2(DetailSize.x, 16 * GridStep);
                Hint(empty, "背包是空的", Vector2.one * .5f, Vector2.zero, new Vector2(460, 60)); return;
            }
            var (label, act, hint) = BagAction(selectedItem);
            string extra = $"持有 {Inventory.CountOf(s.inventory, selectedItem)}" + (Farm.PriceOf(selectedItem) is int price ? $"　出货价 {price}" : "");
            // 12-13 (QW, owner feedback): 使用原有动作决定卡片底边。
            var card = DetailCard(b, selectedItem, extra, useHint: hint, hasAction: act != null);
            if (act != null) MainButton(card, label, act);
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
            // 12-13 (QW, owner feedback): 统一双栏间隔，容纳背包四排、仓库三排及出货明细。 建议
            ItemTabsRow(b, new Vector2(4 * GridStep, -10 * GridStep), s.inventory.Concat(store).Select(st => st.id));
            void Column(float x, string head, string tip, List<ItemStack> list, int cap, string key, Action<string> move)
            {
                // 12-12 (QT, precision round): Separate canvas and chest shelves. Five 132-unit cells plus gutters fit each scroller. 建议
                bool chest = key == "chest";
                // 12-13 (QW, owner feedback): 统一双栏间隔，容纳背包四排、仓库三排及出货明细。 建议
                var shelf = Panel(b, "shelf " + key, Color.white, chest ? SubCard : MilkCard, false).TopL(x - GridStep, 22 * GridStep, 77 * GridStep, 58 * GridStep);
                if (chest) Paper(shelf, inset: 12, checks: true);
                // 12-13 (QW, owner feedback): 仓库印章回到卡片内。 建议
                // 12-13 (QW, owner feedback): 列标题直接使用绘本图标，去掉背包和仓库图标后的小圆底。 建议
                KitImage(shelf, chest ? "act_chest" : "hud_bag", 60).TopL(20, 8, 60, 60);
                Single(Label(shelf, head, FsBody, WoodDark, true, TextAlignmentOptions.Left)).TopL(98, 6, 276, 52);
                Single(Label(shelf, tip, FsMin, Muted, false, TextAlignmentOptions.Right)).TopR(18, 8, 344, 48);
                // 12-13 (QW, owner feedback): 统一双栏间隔，容纳背包四排、仓库三排及出货明细。 建议
                var grid = SlotGrid(b, key, new Vector2(x, -30 * GridStep), new Vector2(75 * GridStep, 48 * GridStep), Vector2.one * (14 * GridStep), GridStep, 5);
                foreach (var st in list)
                {
                    var id = st.id;
                    if (itemTab == "all" || itemTab == TabOf(id)) Slot(grid, id, st.count, false, () => move(id));
                }
                if (itemTab == "all") for (int i = list.Count; i < cap; i++) Slot(grid, null, 0, false, null);
            }
            // 12-12 (QT, precision round): Put bulk actions under their source columns and keep the tool exception on a separate strip. 建议
            // 12-13 (QW, owner feedback): 统一双栏间隔，容纳背包四排、仓库三排及出货明细。 建议
            Column(4 * GridStep, $"背包  {s.inventory.Count}/{slots}", "点一格，整堆存入 →", s.inventory, slots, "bag", id => session.Deposit(id));
            Column(89 * GridStep, $"仓库  {store.Count} 种", "← 点一格，整堆取回", store, Mathf.Max(20, (store.Count + 4) / 5 * 5), "chest", id => session.Withdraw(id));
            // 12-13 (QW, owner feedback): 双向箭头各占半个分隔章，按字高留出行距，保持列间空隙。 建议
            const float divider = 7.5f * GridStep;
            var swap = Medal(b, "divider", divider, Picked).Middle(0, -2 * GridStep, divider, divider);
            Single(Label(swap, "→", FsSub, WoodMid, true)).Middle(0, divider / 4, divider, 3.5f * GridStep);
            Single(Label(swap, "←", FsSub, WoodMid, true)).Middle(0, -divider / 4, divider, 3.5f * GridStep);
            var put = IconPill(b, "全部存入", Kit("act_chest"), Yellow, true, () => session.DepositAll(), 366);
            // 12-13 (QW, owner feedback): 统一双栏间隔，容纳背包四排、仓库三排及出货明细。 建议
            put.LowL(23 * GridStep, 3 * GridStep, 38 * GridStep, Target);
            var take = IconPill(b, "全部取回", Kit("hud_bag"), Grass, true, () => session.WithdrawAll(), 366);
            // 12-13 (QW, owner feedback): 统一双栏间隔，容纳背包四排、仓库三排及出货明细。 建议
            take.LowR(23 * GridStep, 3 * GridStep, 38 * GridStep, Target);
            Chip(b, "工具和食物会留在身上", CreamDark, 380, 56).LowL(64 * GridStep, 6 * GridStep, 40 * GridStep, 5 * GridStep);
            put.interactable = s.inventory.Count != 0; take.interactable = store.Count != 0;
        }

        void FillShip()
        {
            var s = session.S; var shipping = Farm.Of(s).shipping;
            var b = NewBox("出货箱", ItemBox); SplitCards(b);
            var sell = s.inventory.Where(st => Farm.Shippable(st.id)).ToList();
            if (!sell.Any(st => st.id == selectedShip)) { selectedShip = sell.FirstOrDefault()?.id; qty = 1; }
            // 12-12 (QT, precision round): Provide a four by three tray with independent vertical overflow for additional stock. 建议
            // 12-13 (QW, owner feedback): 统一双栏间隔，容纳背包四排、仓库三排及出货明细。 建议
            Label(b, "背包里能卖的", FsBody, WoodDark, true, TextAlignmentOptions.Left).TopL(5 * GridStep, 11 * GridStep, 56 * GridStep, 5 * GridStep);
            var counter = SubPanel(b, "packing shelf").TopL(4 * GridStep, 17 * GridStep, 96 * GridStep, 46 * GridStep);
            Paper(counter, true, 10);
            // 12-13 (QW, owner feedback): 统一双栏间隔，容纳背包四排、仓库三排及出货明细。 建议
            var grid = SlotGrid(b, "sell", new Vector2(5 * GridStep, -18 * GridStep), new Vector2(94 * GridStep, 44 * GridStep), new Vector2(22 * GridStep, 14 * GridStep), GridStep, 4);
            foreach (var st in sell)
            {
                var id = st.id;
                Slot(grid, id, st.count, selectedShip == id, () => { if (id != selectedShip) qty = 1; selectedShip = id; Fill("ship"); });
            }
            // 12-12 (QT, precision round): Fill unused cells visually without changing inventory, then separate tomorrow's credit from removable stacks. 建议
            for (int i = sell.Count; i < 12; i++) Slot(grid, null, 0, false, null);
            if (sell.Count == 0) Chip(b, "作物、浆果、鱼和雾晶都能出货", Milk, 560, 68).TopL(212, 344, 560, 68);
            // 12-13 (QW, owner feedback): 统一双栏间隔，容纳背包四排、仓库三排及出货明细。 建议
            var tray = SubPanel(b, "box").LowL(4 * GridStep, 4 * GridStep, 96 * GridStep, 28 * GridStep);
            KitGlyph(tray, "fold", Kit5("deco_corner_fold")).TopR(2, 2, 46, 46);
            // 12-13 (QW, owner feedback): 出货箱小图不压纸边。 建议
            KitImage(tray, "act_ship", 78).TopL(12, 4, 66, 66);
            Single(Label(tray, $"已装箱 {shipping.Sum(st => st.count)} 件 · 明早到账", FsSub, Ink, true, TextAlignmentOptions.Left)).TopL(94, 16, 398, 54);
            var due = Panel(tray, "credit", LeafTint, Capsule, false).TopL(498, 14, 202, 56);
            Clover(due, 48).TopL(6, 4, 48, 48);
            Single(Label(due, "+" + Farm.ShippingValue(s), FsBody, GrassDark, true)).Pad(56, 0, 10, 0);
            // 12-13 (QW, owner feedback): 取回提示让出右侧折角。 建议
            if (shipping.Count > 0) Label(tray, "点一格取回", FsMin, Muted).TopR(52, 20, 156, 46);
            DashedLine(tray, -85, 824);
            // 12-12 (QR, review round 9): Avoid clipping enlarged horizontal targets. 建议
            // 12-12 (QT, precision round): Keep shipped stack badges below the divider. 建议
            // 12-13 (QW, owner feedback): 统一双栏间隔，容纳背包四排、仓库三排及出货明细。 建议
            var row = SlotGrid(tray, "box", new Vector2(2 * GridStep, -10 * GridStep), new Vector2(92 * GridStep, 16 * GridStep), Vector2.one * (14 * GridStep), GridStep, 1, true);
            foreach (var st in shipping) { var id = st.id; Slot(row, id, st.count, false, () => session.Unship(id)); }
            if (shipping.Count == 0) Hint(tray, "放进去的东西，明早 6 点换成四叶草", Vector2.one * .5f, new Vector2(0, -18), new Vector2(822, 60));
            if (selectedShip == null)
            {
                Hint(ItemDetailSurface(b), "去远征岛采集，或在农田种点东西吧", Vector2.one * .5f, Vector2.zero, new Vector2(480, 90)); return;
            }
            var sel = selectedShip; int have = Inventory.CountOf(s.inventory, sel), each = Farm.PriceOf(sel) ?? 0;
            var card = DetailCard(b, sel, $"背包里有 {have}", true);
            // 12-12 (QR, review round 9): Separate quantity, total and primary action. 建议
            // 12-12 (QT, precision round): Reserve a full-height quantity row above the delivery action. 建议
            // 12-13 (QW, owner feedback): 统一双栏间隔，容纳背包四排、仓库三排及出货明细。 建议
            // 12-13 (QW, owner feedback): 出货沿用统一数量行，不动可出货上限。
            Stepper(card, have);
            CloverLine(card, new Vector2(0, 31 * GridStep), $"放入 {qty} 个，值", "+" + each * qty, GrassDark);
            MainButton(card, $"放入 {qty} 个", () => { int n = qty; qty = 1; session.Ship(sel, n); });
        }

        static int Makeable(GameState s, RecipeDef r) => r.cost.Count == 0 ? 99 :
            r.cost.Min(kv => Inventory.CountOf(s.inventory, kv.Key) / Math.Max(1, kv.Value));

        void FillCraft()
        {
            var s = session.S;
            var recipes = GameData.Recipes.Where(r => Crafting.Unlocked(s, r.id)).ToList();
            var b = NewBox("制作", ItemBox); SplitCards(b);
            // 12-13 (QW, owner feedback): 制作和商店共用主栏边界，材料、价格和种子货架互不遮盖。 建议
            ItemTabsRow(b, new Vector2(4 * GridStep, -10 * GridStep), recipes.Select(r => r.@out));
            var shown = recipes.Where(r => itemTab == "all" || TabOf(r.@out) == itemTab)
                .OrderByDescending(r => Makeable(s, r) > 0 && Crafting.StationOk(s, r.id)).ToList();
            if (!shown.Any(r => r.id == selectedRecipe)) { selectedRecipe = shown.FirstOrDefault()?.id; qty = 1; }
            // 12-12 (QR, review round 9): Align recipe and shop grids under the shared filters. 建议
            // 12-12 (QT, precision round): Leave enough width for five columns and inset paper shadows. 建议
            // 12-13 (QW, owner feedback): 制作和商店共用主栏边界，材料、价格和种子货架互不遮盖。 建议
            var grid = SlotGrid(b, "craft", new Vector2(4 * GridStep, -23 * GridStep), new Vector2(96 * GridStep, 71 * GridStep), new Vector2(17 * GridStep, 22 * GridStep), 2 * GridStep, 5);
            foreach (var r in shown)
            {
                var id = r.id; bool here = Crafting.StationOk(s, id), can = Makeable(s, r) > 0;
                // 12-12 (QT, precision round): Separate ready recipes from shortages with paper value, a caption band and an independent selection check. 建议
                bool ready = here && can;
                var face = Panel(grid, "recipe " + id, Color.white, ready ? MilkCard : SlotIdle);
                KitClick(face, () => { if (selectedRecipe != id) qty = 1; selectedRecipe = id; Fill("craft"); });
                var c = face.rectTransform;
                if (!ready) Paper(c, inset: 6, checks: true);
                if (selectedRecipe == id)
                {
                    Panel(c, "rim", Color.white, SlotActive, false).rectTransform.Fill();
                    Panel(c, "stock", ready ? Milk : Hex("E6DEC9"), FlatSmall, false).rectTransform.Fill(6);
                }
                var icon = KitGlyph(c, "icon", Icon(r.@out)); icon.TopL(35, 9, 94, 94);
                if (selectedRecipe == id) SelectionMark(c);
                if (!ready) icon.color = new Color(1, 1, 1, .55f);
                Single(Label(c, ShortName(r.@out) + (r.n > 1 ? $" ×{r.n}" : ""), FsMin, Ink, true)).LowL(4, 57, 156, 40);
                Chip(c, !here ? "回家做" : can ? "能做" : "缺材料", ready ? LeafTint : !can ? RoseTint : CreamDark, 142, 42).LowL(11, 12, 142, 42);
                if (r.station == "workbench")
                {
                    // 11-28 review: a cocoa tint and a little more inset make the hammer easier to recognize.
                    // 12-12 (QR, review round 9): Do not cover the selection stamp with the station badge. 建议
                    var badge = KitImage(c, "act_build", 30); badge.color = new Color(1, 1, 1, .6f); badge.TopL(9, 9, 30, 30);   // (a tint would only darken the cocoa glyph; softening it with alpha lightens it)
                }
            }
            var sel = selectedRecipe == null ? null : GameData.Recipe(selectedRecipe);
            if (sel == null) return;
            int most = Makeable(s, sel); bool station = Crafting.StationOk(s, sel.id);
            var card = DetailCard(b, sel.@out, (sel.n > 1 ? $"一次做 {sel.n} 个　" : "") + (sel.station == "workbench" ? "在家园工作台制作" : ""), true);
            // 12-12 (QR, review round 9): Reserve a clear band above the quantity row for cost samples. 建议
            // 12-12 (QT, precision round): Stop the quantity target before the cost rail. 建议
            // 12-13 (QW, owner feedback): 制作和商店共用主栏边界，材料、价格和种子货架互不遮盖。 建议
            // 12-13 (QW, owner feedback): 制作沿用统一数量行，不动原制作上限。
            Stepper(card, Math.Min(20, most));
            var mats = sel.cost.ToList();
            // 12-13 (QW, owner feedback): 制作和商店共用主栏边界，材料、价格和种子货架互不遮盖。 建议
            var materials = SlotGrid(card, "materials", new Vector2(3 * GridStep, -39 * GridStep), new Vector2(54 * GridStep, 11 * GridStep), new Vector2(12 * GridStep, 11 * GridStep), GridStep, 1, true);
            foreach (var kv in mats)
            {
                int have = Inventory.CountOf(s.inventory, kv.Key), use = kv.Value * qty;
                // 12-12 (QT, precision round): Pair each real ingredient count with a status tint and an independent check. 建议
                bool enough = have >= use;
                var m = Panel(materials, "material", Color.white, SlotFilled, false).rectTransform;
                Panel(m, "stock", enough ? LeafTint : RoseTint, FlatSmall, false).rectTransform.Fill(5);
                KitGlyph(m, "icon", Icon(kv.Key)).TopL(6, 8, 43, 43);
                if (enough) KitImage(m, "badge_check_yellow", 32).TopL(0, -2, 32, 32);
                Single(Label(m, $"×{use}", FsMin, Ink, true)).TopL(48, 9, 66, 41);
                Single(Label(m, $"有 {have}", FsMin, enough ? GrassDark : Hex("994736"), true)).LowL(4, 5, 109, 37);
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
            // 12-12 (QT, precision round): Replace the nearly empty seed shelf with a 1120 px counter. 建议
            // 12-13 (QW, owner feedback): 制作和商店共用主栏边界，材料、价格和种子货架互不遮盖。 建议
            var b = NewBox(seeds ? "种子摊" : "杂货铺", seeds ? new Vector2(140 * GridStep, 93 * GridStep) : ItemBox);
            CloverChip(b);
            // 12-13 (QW, owner feedback): 制作和商店共用主栏边界，材料、价格和种子货架互不遮盖。 建议
            if (!seeds) ItemTabsRow(b, new Vector2(4 * GridStep, -10 * GridStep), stock.Select(e => e.id));
            var shown = stock.Where(e => seeds || itemTab == "all" || TabOf(e.id) == itemTab).ToList();
            if (!shown.Any(e => e.id == selectedShop)) { selectedShop = shown.FirstOrDefault().id; qty = 1; }
            // 12-12 (QT, precision round): Oat under milk keeps the shelf above the eight percent luminance step without changing either paper. 建议
            var shelf = Panel(b, "shelf", CreamDark, FlatSmall, false);
            // 12-13 (QW, owner feedback): 制作和商店共用主栏边界，材料、价格和种子货架互不遮盖。 建议
            if (seeds) shelf.TopL(3 * GridStep, 11 * GridStep, 71 * GridStep, 79 * GridStep);
            else shelf.TopL(3 * GridStep, 22 * GridStep, 98 * GridStep, 73 * GridStep);
            Paper(shelf.transform, inset: 8);
            // 12-12 (QT, precision round): Four broad cards per shelf, or two larger seed packets. Keep scrolling for daily stock. 建议
            // 12-13 (QW, owner feedback): 制作和商店共用主栏边界，材料、价格和种子货架互不遮盖。 建议
            var grid = seeds
                ? SlotGrid(b, "shop", new Vector2(4 * GridStep, -11 * GridStep), new Vector2(69 * GridStep, 79 * GridStep), new Vector2(33 * GridStep, 25 * GridStep), GridStep, 2)
                : SlotGrid(b, "shop", new Vector2(4 * GridStep, -22 * GridStep), new Vector2(96 * GridStep, 73 * GridStep), new Vector2(22 * GridStep, 22 * GridStep), 2 * GridStep, 4);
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
            // 12-12 (QT, precision round): Separate the two rows even with the 44 dp desktop fallback. 建议
            // 12-13 (QW, owner feedback): 制作和商店共用主栏边界，材料、价格和种子货架互不遮盖。 建议
            // 12-13 (QW, owner feedback): 商店沿用统一数量行，不动购买上限和计价。
            Stepper(card, Mathf.Min(99, s.clover / Mathf.Max(1, sel.price)));
            int cost = qty * sel.price;
            // 12-12 (QT, precision round): Total sits just above the quantity dial. 建议
            // 12-13 (QW, owner feedback): 制作和商店共用主栏边界，材料、价格和种子货架互不遮盖。 建议
            CloverLine(card, new Vector2(0, 31 * GridStep), "共", cost.ToString(), cost <= s.clover ? Ink : Hex("A34836"));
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
            // 12-12 (QR, review round 9): Leave room for the close key and the longest last-used crop name beside its check. 建议
            // 12-13 (QW, owner feedback): 制作和商店共用主栏边界，材料、价格和种子货架互不遮盖。 建议
            float cellW = Mathf.Max(23 * GridStep, UiPress.TapSize(hudRoot)), gap = 2 * GridStep, pad = 2 * GridStep;
            float width = Mathf.Max(340, pad * 2 + ordered.Count * cellW + (ordered.Count - 1) * gap);
            // 12-13 (QW, owner feedback): 制作和商店共用主栏边界，材料、价格和种子货架互不遮盖。 建议
            seedPicker.Dock(.5f, 0, .5f, 0, 0, 6 * GridStep, width, cellW + 15 * GridStep);
            seedPicker.gameObject.SetActive(true);
            Label(seedPicker, "选要播的种子", FsSub, WoodDark, true, TextAlignmentOptions.Left).TopL(28, 26, 240, 58);
            // 12-13 (QW, owner feedback): 制作和商店共用主栏边界，材料、价格和种子货架互不遮盖。 建议
            var xBtn = CloseButton(seedPicker, HideSeedPicker);
            xBtn.name = "button ×";
            xBtn.TopR(2 * GridStep, GridStep, Target, Target);
            for (int i = 0; i < ordered.Count; i++)
            {
                var st = ordered[i]; string seedId = st.id;
                bool last = seedId == HomeArea.LastSeed;
                // 12-12 (QR, review round 9): Keep the crop line clear of the art and last-used marker. 建议
                var cell = Slot(seedPicker, seedId, st.count, last, () => PickSeedAndPlant(home, plot, seedId), Cream);
                cell.LowL(pad + i * (cellW + gap), 20, cellW, cellW);
                cell.Find("icon").Pad(24, 24, 24, 48);
                var crop = GameData.CropBySeed(seedId);
                if (crop != null)
                {
                    // 12-12 (QR, review round 9): Use the actual caption size when fitting the seed label. 建议
                    var tag = Single(Label(cell, last ? "上次·" + crop.name : crop.name, FsMin, last ? goldDistance : Ink, true));
                    // 12-13 (QW, owner feedback): 上次播种的文字从勾选章左边收口，包含章的外边距和字间留白。 建议
                    float right = last ? SelectionSize + 2 * SelectionInset : 4;
                    tag.TopL(4, 2, cellW - 4 - right, 40);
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
            // 12-12 (QR, review round 9): Release picker hits immediately and ease out before reuse. 建议
            if (seedPicker && seedPicker.gameObject.activeSelf && seedPicker.GetComponent<CanvasGroup>().blocksRaycasts)
                UiMotion.PopOut(seedPicker, seedPicker);
        }

        void UpdateSeedPicker()
        {
            if (!seedPicker || !seedPicker.gameObject.activeSelf) return;
            if (openPanel != null || !(session?.Area is HomeArea) || (session.player && Vector3.Distance(session.player.position, seedPlotPos) > 2.4f))
                HideSeedPicker();
        }
    }
}
