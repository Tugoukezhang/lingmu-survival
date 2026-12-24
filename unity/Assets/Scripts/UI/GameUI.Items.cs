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
        // 12-13 (QX-U r2): 密度升高时优先给步进器留宽，货架自动减列。 建议
        // 12-24 (Claude): eight cells narrower, so tabs, shelf and details end on the same lines. Dense phones keep the wide sheet for their larger keys. 建议
        static Vector2 ItemBox => new Vector2((ControlSize > Target ? 170 : 160) * GridStep, 98 * GridStep);
        static float DetailWidth => Mathf.Max(60 * GridStep, 3 * ControlSize + 18 * GridStep);
        static float ShelfWidth => ItemBox.x - 12 * GridStep - DetailWidth;
        static float GridTop => 12 * GridStep + ControlSize;
        static float Across(int n, float gap) => (ShelfWidth - (n - 1) * gap) / n;      // cells that fill the shelf from edge to edge
        bool onlyReady;
        Action undoMove;
        string moveEcho;
        // 12-12 (QR, review round 9): Use the category's own wash for the tab, without loading a second skin. 建议
        static readonly (string key, string label, string icon)[] ItemTabs =
        {
            ("all","全部","hud_bag"), ("tool","工具","act_axe"), ("food","吃的","heart"),
            ("mat","材料","act_build"), ("seed","种子","act_seed"), ("other","其他","sparkle")
        };
        static string TabOf(string id) => GameData.Item(id)?.tag switch
        {
            "工具" or "捕捉" or "装置" or "照明" or "道具" => "tool", "食物" or "作物" or "零食" => "food",
            "材料" or "进化石" or "碎片" => "mat", "种子" => "seed", _ => "other"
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
            return Color.Lerp(Milk, TabColor(TabOf(id)), .73f);
        }

        // 12-13 (QX-U r2): 空分类原位禁用，宽度不够时横向滚动，不压缩水平方向热区。 建议
        void ItemTabsRow(RectTransform parent, IEnumerable<string> ids)
        {
            var have = new HashSet<string>(ids.Select(TabOf));
            if (itemTab != "all" && itemTab != "books" && !have.Contains(itemTab)) itemTab = "all";
            // 12-13 (QX-U r3): The book shortcut belongs to the shelf. Empty categories stay in place with muted art. 建议
            bool shop = openPanel == "shop";
            float w = openPanel == "storage" ? 106 * GridStep : ShelfWidth;
            float pitch = Mathf.Max(shop ? 12.5f * GridStep : 14.5f * GridStep, Mathf.Max(ControlSize, w / (ItemTabs.Length + (shop ? 1 : 0))));
            var row = SlotGrid(parent, "categories", new Vector2(4 * GridStep, -11 * GridStep),
                new Vector2(w, ControlSize), new Vector2(pitch, ControlSize), 0, 1, true);
            foreach (var (key, label, icon) in ItemTabs)
            {
                bool available = key == "all" || have.Contains(key);
                // 12-13 (QX-U r3): Disable the key itself so UiPress dims both the label and its icon.
                var face = Segment(row, "tab " + label, label, key == itemTab, () =>
                {
                    if (itemTab == key) return;
                    itemTab = key; qty = 1;
                    if (openPanel == "storage")
                    {
                        scrollAt.Remove("storage/bag");
                        scrollAt.Remove("storage/chest");
                    }
                    else scrollAt.Remove(openPanel + "/" + (openPanel == "seeds" ? "shop" : openPanel));
                    Fill(openPanel);
                }, 0, 0, pitch, ControlSize, Kit(icon) ?? Icon(icon));
                face.parent.GetComponent<Button>().interactable = available;
            }
            // 12-13 (QX-U r3): Use the same scrolling header on narrow screens. 建议
            if (shop)
            {
                var books = Segment(row, "tab 技能书", "技能书", itemTab == "books", () =>
                {
                    // 12-13 (QX-U r3): Select the first book when landing on its section. 建议
                    itemTab = "books"; selectedShop = null; qty = 1; scrollAt.Remove("shop/shop"); Fill("shop");
                }, 0, 0, pitch, ControlSize, Kit5("icon_book_open") ?? Icon("item_book_puff"));
                books.parent.GetComponent<Button>().interactable = ids.Any(id => GameData.Item(id).book != null);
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
                // 12-13 (QX-U r2): 间隔不能抵扣实际命中尺寸。
                float tap = ControlSize;
                cell = Vector2.Max(cell, Vector2.one * tap);
                if (!horizontal) cols = Mathf.Clamp(Mathf.FloorToInt((size.x + gap) / (cell.x + gap) + .01f), 1, cols);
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
                ScrollFade.Add(sr, key is "shop" or "chest" or "sell" or "craft" ? 24 : 72);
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
            var spr = selected ? SlotActive : filled ? SlotWash : SlotIdle;
            var im = Panel(parent, name, filled && !selected ? fill : Color.white, spr, onClick != null);
            if (onClick != null) KitClick(im, onClick);
            return im;
        }
        const float SlotMarkSize = 3.8f * GridStep;
        RectTransform Slot(RectTransform grid, string id, int count, bool selected, Action onClick, Color? fill = null)
        {
            // 12-12 (QR, review round 9): Keep stack counts off the illustration and show selection with both colour and shape. 建议
            var cell = Cell(grid, id == null ? "slot" : "slot " + id, id == null ? Color.white : fill ?? ItemWash(id),
                selected, id == null ? null : onClick, id != null).rectTransform;
            // 12-24 (Claude): an empty place is empty on every page. Sixteen dashed frames with a blurred chair in each were louder than the furniture. 建议
            if (id == null) return cell;
            // 12-12 (QT, precision round): Let each object sit on a soft contact shadow inside its well. 建议
            // 12-13 (QX-U r2): 共用物品格，任务用途和数量分居两角，保留单件的完整图案。 建议
            // 12-13 (QX-U r3): Ground the art on the item cell. 建议
            Panel(cell, "contact", Hex("9C8462", .34f), SoftBlob, false).Dock(.5f, 0, .5f, 0, 0, 10, 104, 26);
            var im = ItemGlyph(cell, "icon", id); im.rectTransform.Fill(15);
            if (!im.enabled) Single(Label(cell, ShortName(id), FsSub, Ink)).rectTransform.Fill(6);
            if (selected) SelectionMark(cell, SlotMarkSize);
            // 12-13 (QX-U r2): 数量角标和委托标记互不占位，满包时仍可辨别用途。 建议
            if (count > 1) CountBadge(cell, count);
            if ((openPanel is "bag" or "storage") && Reserved(id))
                Chip(cell, "任务", LeafTint, 8 * GridStep, 4 * GridStep).TopL(2, 2, 8 * GridStep, 4 * GridStep);
            return cell;
        }
        // 12-13 (QX-U r2): 标记只说明用途，任务和唯一物品规则仍由原逻辑判定。
        bool Reserved(string id) => GameData.Item(id)?.unique == true || session.S.town?.quests?.Any(q =>
            q.Value == "active" && GameData.Quest(q.Key)?.need?.ContainsKey(id) == true) == true;

        // 12-13 (QX-U r2): 直接使用库存里的种子和作物图，品名与价款各占一行。 建议
        void ProductCard(RectTransform grid, string id, int price, bool selected, bool affordable, string badge, Action onClick)
        {
            // 12-13 (QX-U r3): Use the original paper, recess, contact and price capsule. Keep the crop alongside its packet. 建议
            bool seeds = openPanel == "seeds";
            var card = Panel(grid, "card " + id, Color.white, MilkCard);
            var r = card.rectTransform;
            KitClick(card, onClick);
            // 12-13 (QX-U r3): Keep product text inside its selected frame, with the tap handler on the outer card.
            if (selected) r = Panel(r, "recess", Color.white, SlotActive, false).rectTransform.Fill();
            float g = GridStep;
            var crop = GameData.CropBySeed(id);
            // 12-24 (Claude): the packet fills its card; name and price belong together below it, and the days stay inside the frame. 建议
            float d = (seeds ? 17.5f : 10.5f)*g;
            var picture = Rect("picture", r).Dock(.5f, 1, .5f, 1, crop == null ? 0 : -(seeds ? 2 : 1.4f)*g, -(seeds ? 1.4f : .8f)*g, d, d);
            Panel(picture, "contact", Hex("9C8462", .34f), SoftBlob, false).LowL(-4, -6, d + 8, 28);
            KitGlyph(picture, "icon", Icon(id)).rectTransform.Fill();
            if (crop != null)
                KitGlyph(picture, "crop", Icon(crop.crop)).LowR(-2*g, 0, d*.62f, d*.62f);
            Single(Label(r, Name(id), FsSub, WoodDark, true)).Dock(.5f, 0, .5f, 0, 0, 6.2f*g, (seeds ? 26 : 19)*g, 4.6f*g);
            var priceTag = Panel(r, "price", selected ? Milk : CreamDark, Capsule, false).Dock(.5f, 0, .5f, 0, 0, 1.2f*g, 13*g, 4.8f*g);
            string digits = price.ToString();
            var amount = Single(Label(priceTag, digits, FsBody, affordable ? WoodDark : Hex("913E2E"), true));
            float run = Mathf.Min(7.5f*g, amount.GetPreferredValues(digits).x + 4), coin = 3.6f*g, x = -(coin + .6f*g + run)*.5f;
            Clover(priceTag, coin).Middle(x + coin*.5f, 0, coin, coin);
            amount.Middle(x + coin + .6f*g + run*.5f, 0, run, 4.6f*g);
            if (seeds && crop != null) Chip(r, $"{crop.days}天", LeafTint, 6.5f*g, 4*g).TopL(g, g, 6.5f*g, 4*g);
            if (badge != null) Chip(r, badge, LeafTint, 7*g, 4*g).TopL(.8f*g, .8f*g, 7*g, 4*g);
            if (selected) SelectionMark(r);
        }

        static void DashedLine(RectTransform parent, float y, float width)
        {
            // 12-12 (QT, precision round): One existing dotted artwork replaces dozens of separate images and layout objects. 建议
            var divider = KitGlyph(parent, "divider", Kit5("deco_rule_dots"));
            divider.preserveAspect = false; divider.color = new Color(1, 1, 1, .55f);
            divider.Dock(.5f, 1, .5f, .5f, 0, y, width, 30);
        }
        // 12-13 (QX-U r2): 图文独立滚动，按钮与禁用原因固定相邻。 建议
        RectTransform ItemDetailSurface(RectTransform p)
        {
            float top = Mathf.Max(12 * GridStep, ControlSize);
            // 12-13 (QX-U r3): Frame both the scrolling information and the pinned action. 建议
            return SubPanel(p, "detail").TopR(4 * GridStep, top, DetailWidth, p.rect.height - 4 * GridStep - top);
        }
        RectTransform Details(RectTransform card, string id, bool action = true, string reason = null)
        {
            float g = GridStep, bottom = action ? ControlSize + 2*g : g;
            if (!string.IsNullOrEmpty(reason))
            {
                // 12-24 (Claude): what is still missing stands right above the key it blocks, in the ink of a gap. 建议
                Single(Label(card, reason, FsSub, Hex("994736"), true)).LowL(g, bottom - .6f*g, DetailWidth - 2*g, 5*g);
                bottom += 6*g;
            }
            // 12-13 (QX-U r3): The bag gets a hero portrait. Commerce and crafting keep the totals and materials in view. 建议
            float width = DetailWidth - 4*g;
            bool store = openPanel is "seeds" or "shop";
            var list = ScrollList(card, new Vector2(2*g, -2*g), new Vector2(width, card.rect.height - bottom - 2*g), store ? g/2 : g, 2*g);
            scrollPending.Add((list.GetComponentInParent<ScrollRect>(), openPanel + "/detail/" + id, false));
            bool hero = openPanel == "bag" || ControlSize <= Target && (store && reason == null || openPanel == "ship");
            var head = Rect("heading", list);
            float d = (hero ? openPanel == "bag" ? 20 : 14 : 12)*g;
            // 12-13 (QX-U r3): Centre the seed portrait above one name-and-category line. 建议
            bool seedHeader = hero && GameData.CropBySeed(id) != null;
            head.sizeDelta = new Vector2(0, d + (seedHeader ? 8.6f : hero ? 14 : 2)*g);
            // A low, tinted watercolour wash leaves the item's silhouette intact.
            var well = Panel(head, "well", TabColor(TabOf(id)), SoftBlob, false).rectTransform;
            Panel(well, DecorationPrefix + "contact", Hex("806044", .22f), SoftBlob, false)
                .Middle(0, -d * .36f, d * .81f, d * .17f);
            if (hero) well.Dock(.5f, 1, .5f, 1, 0, 0, d, d);
            else well.TopL(g, 0, d, d);
            ItemGlyph(well, "art", id).rectTransform.Fill(d*.065f);
            float x = hero ? 0 : 7*g, y = hero ? d : 0;
            // 12-13 (QX-U r3): Keep a full line for longer non-seed names. 建议
            var tool = openPanel == "bag" ? Array.Find(ToolUpgrades.All, u => u.tool == id) : null;
            string title = tool != null && ToolUpgrades.Has(session.S, tool.id) ? tool.name : Name(id);
            var name = Single(Label(head, title, FsHeading, WoodDark, true));
            var tag = Chip(head, GameData.Item(id).tag ?? "其他", TabColor(TabOf(id)), 12*g, 4.6f*g);
            if (seedHeader)
            {
                name.TopL(4*g, y, width - 25*g, 6*g);
                tag.TopR(5*g, y + .7f*g, 12*g, 4.6f*g);
            }
            else
            {
                name.Dock(.5f, 1, .5f, 1, x, -y, width - 2*x - 2*g, 6*g);
                tag.Dock(.5f, 1, .5f, 1, x, -y-6.2f*g, 12*g, 4.6f*g);
            }
            DashedLine(head, -head.sizeDelta.y + g*.5f, width - 2*g);
            return list;
        }

        // 12-13 (QX-U r3): Keep flavour text distinct from the functional description. 建议
        void Quip(RectTransform list, string id)
        {
            string line = GameData.Item(id).quip;
            if (string.IsNullOrWhiteSpace(line)) return;
            // 12-24 (Claude): a remark, not a field: one soft slip without a frame. 建议
            var box = Panel(list, "quip box", Hex("FFFCF4", .62f), Capsule, false).rectTransform;
            box.sizeDelta = new Vector2(0, 6*GridStep);
            Single(Label(box, "「" + line + "」", FsSub, WoodMid)).Pad(2*GridStep, 0, 2*GridStep, 0);
        }
        // 12-13 (QX-U r2): 同类叠放保持可用，按钮文案按实际选择数刷新。 建议
        static bool CanFit(GameState s, string id) =>
            s.inventory.Count < Crafting.BagSlots(s) || Inventory.CountOf(s.inventory, id) > 0;
        void Stepper(RectTransform list, int max)
        {
            qty = Mathf.Clamp(qty, 1, Mathf.Max(1, max));
            Quantity(list, qty, max, n => { qty = n; Fill(openPanel); });
        }
        Button MainButton(RectTransform card, string label, Action act)
        {
            var b = Button(card, label, Yellow, WoodDark, FsHeading, act);
            b.LowL(1.5f*GridStep, GridStep, DetailWidth - 3 * GridStep, ControlSize).Slim(KeySeen + GridStep);
            return b;
        }

        // 12-13 (QX-U r3): The capacity bar includes all categories, including when the grid is filtered.
        void Capacity(RectTransform b, int used, int slots, float x, float y, float width)
        {
            // 12-24 (Claude): thin round links with the count at their end; the title no longer carries the figures. 建议
            float g = GridStep, run = width - 13*g, pitch = run / Mathf.Max(1, slots), high = 1.2f*g;
            for (int i = 0; i < slots; i++)
                // 12-13 (QX-U r3): Reserve the slot name for real cloud cells.
                Panel(b, i < used ? "used" : "free capacity", i < used ? Grass : Hex("E3D5BB"), Capsule, false)
                    .LowL(x + pitch*i, y + (2*g - high)*.5f, pitch - 4, high);
            Single(Label(b, $"{used}/{slots} 格", FsSub, Ink, true, TextAlignmentOptions.Right)).LowL(x + run, y - 1.4f*g, 13*g, 4.8f*g);
        }
        void Hint(RectTransform parent, string text, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            Label(parent, text, FsSub, Muted).rectTransform.Place(anchor, new Vector2(.5f, .5f), pos, size);
        }
        void FillBag()
        {
            var s = session.S; int slots = Crafting.BagSlots(s);
            // 12-13 (QX-U r3): Make room for the capacity gauge below all four standard rows. 建议
            var b = NewBox("背包", ItemBox + Vector2.up * (6 * GridStep));
            // 12-13 (QX-U r2): 固定分类顺序，切换时只保留实际条目。
            ItemTabsRow(b, s.inventory.Select(st => st.id));
            var shown = s.inventory.Where(st => itemTab == "all" || TabOf(st.id) == itemTab).ToList();
            if (!shown.Any(st => st.id == selectedItem)) selectedItem = shown.FirstOrDefault()?.id;
            // 12-13 (QX-U r3): The four complete rows end above the gauge. 建议
            var grid = SlotGrid(b, "bag", new Vector2(4 * GridStep, -GridTop), new Vector2(ShelfWidth, b.rect.height - 10 * GridStep - GridTop),
                Vector2.one * Across(5, 2 * GridStep), 2 * GridStep, 5);
            foreach (var st in shown)
            {
                var id = st.id;
                Slot(grid, id, st.count, selectedItem == id, () => { selectedItem = id; Fill("bag"); });
            }
            // 12-13 (QX-U r3): Restore the cloud grid alongside the compact capacity gauge. 建议
            if (itemTab == "all")
                for (int i = shown.Count; i < slots; i++) Panel(grid, "slot", new Color(1, 1, 1, .45f), SlotIdle, false);
            Capacity(b, s.inventory.Count, slots, 4 * GridStep, 4 * GridStep, ShelfWidth);
            var card = ItemDetailSurface(b);
            if (selectedItem == null)
            {
                // 12-13 (QX-U r3): Keep a recognisable detail card with no selected item. 建议
                var bag = Medal(card, "well", 19*GridStep, Picked).Middle(0, 10*GridStep, 19*GridStep, 19*GridStep);
                KitImage(bag, "hud_bag", 14*GridStep).rectTransform.Fill(2*GridStep);
                Hint(card, "背包是空的", Vector2.one * .5f, Vector2.down * (6 * GridStep), new Vector2(460, 60)); return;
            }
            var def = GameData.Item(selectedItem);
            var (label, act, hint) = BagAction(selectedItem);
            var list = Details(card, selectedItem, act != null);
            var tool = Array.Find(ToolUpgrades.All, u => u.tool == selectedItem);
            bool upgraded = tool != null && ToolUpgrades.Has(s, tool.id);
            bool wick = selectedItem == "item_foxwick";
            int have = Inventory.CountOf(s.inventory, selectedItem);
            int stored = s.storage == null ? 0 : Inventory.CountOf(s.storage, selectedItem);
            string trade = Farm.Shippable(selectedItem) ? $"出货价 {Farm.PriceOf(selectedItem)}" : "不可出货";
            Note(list, upgraded ? tool.about : wick ? "起雾的夜里可以找到" : hint ?? def.desc, FsBody, true, true);
            Note(list, $"背包 {have} · 仓库 {stored} · {trade}", FsSub, true, true);
            if (wick)
            {
                int wish = s.town == null || Town.QuestState(s, "lumi_wish") != "done"
                    ? (int)GameData.Quest("lumi_wish").need[selectedItem] : 0;
                if (wish > 0) Note(list, $"露米委托 · 需要 {wish} 个", FsSub, true);
                if (s.world?.lighthouseLit != true && s.world?.lighthouseBossDone != true)
                {
                    var oil = Lighthouse.Estimate(s, Lighthouse.StepCount - 1).First(m => m.id == selectedItem);
                    int missing = wish + oil.need - have - stored;
                    string reserve = wish > 0 ? "另留" : "需要";
                    Note(list, $"灯塔点灯 · {reserve} {oil.need} 个", FsSub, true);
                    if (missing > 0)
                        Note(list, (wish > 0 ? "两项合计" : "点灯") + $"还缺 {missing} 个", FsSub, true);
                }
            }
            else
            {
                var project = Goals.ProjectMaterials(s).FirstOrDefault(m => m.id == selectedItem);
                if (project != null) Note(list, (s.world?.bridge == true ? "灯塔" : "修桥") + $" · 请留 {project.need} 个", FsSub, true);
                if (Reserved(selectedItem)) Note(list, def.unique ? "唯一物品 · 请保留" : "委托需要 · 请预留", FsSub, true);
                if (hint != null && !upgraded) Note(list, def.desc, fold: true);
            }
            // 12-13 (QX-U r3): Anchor the original quote in its own paper well.
            Quip(list, selectedItem);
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
                return session.Area is ExpeditionArea ? ("放下营火", () => { Close(); session.Use(id); }, null) : (null, null, "在远征岛放下营火：照明过夜，雾怪不敢靠近");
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

        // 12-13 (QX-U r2): 只预演两份物品清单，调用原有搬运规则，不运行任务或存档。
        static GameState StorageCopy(GameState s) => new GameState
        {
            // Read the same carrier bonus as the live transfer. Only item lists are mutated.
            party = s.party, pets = s.pets,
            inventory = s.inventory.Select(x => x.Clone()).ToList(),
            storage = s.storage?.Select(x => x.Clone()).ToList() ?? new List<ItemStack>()
        };
        static bool KeepInBag(string id) => GameData.Item(id)?.tool == true || GameData.Item(id)?.food != null;
        static bool SameStacks(List<ItemStack> a, List<ItemStack> b) =>
            a.Count == b.Count && a.Select(x => (x.id, x.count)).SequenceEqual(b.Select(x => (x.id, x.count)));

        // 12-13 (QX-U r2): 只撤销最近一次纯搬运，奖励、跨天或清单有变时拒绝覆盖。 建议
        void Transfer(bool put, string id)
        {
            var s = session.S;
            int day = s.day, slots = Crafting.BagSlots(s);
            var before = StorageCopy(s);
            var after = StorageCopy(s);
            if (put)
            {
                if (id == null) Explore.DepositAll(after, KeepInBag);
                else if (!Explore.Deposit(after, id, out int overflow).ok)
                {
                    if (overflow > 0) session.Say($"先腾出 {overflow} 格，再存入大背包");
                    return;
                }
            }
            else if (id == null) Explore.WithdrawAll(after, slots); else Explore.Withdraw(after, id, slots);
            int kept = (put ? after.inventory : after.storage).Count;
            int moved = (put ? before.inventory : before.storage).Count - kept;
            if (moved == 0) return;
            bool Unchanged() => session.S == s && day == s.day && s.storage != null &&
                SameStacks(s.inventory, after.inventory) && SameStacks(s.storage, after.storage);
            // 12-13 (QX-U r3): Preview the last transferred stack without changing the one-tap transfer.
            if (id != null) storagePreview = id;
            moveEcho = $"已{(put ? "存入" : "取回")} {moved} 格 · 原处保留 {kept} 格";
            undoMove = () =>
            {
                undoMove = null;
                if (!Unchanged()) { moveEcho = "物品有变，已保留现状"; Fill("storage"); return; }
                s.inventory = before.inventory; s.storage = before.storage;
                moveEcho = "已撤销搬运"; session.AfterAction();
            };
            if (put) { if (id == null) session.DepositAll(); else session.Deposit(id); }
            else if (id == null) session.WithdrawAll(); else session.Withdraw(id);
            if (!Unchanged()) { undoMove = null; Fill("storage"); }
        }

        // 12-13 (QX-U r2): 成对展示整堆搬运，批量键按可搬数量启用。 建议
        // 12-13 (QX-U r3): The preview follows the active shelf filter.
        string storagePreview;
        void FillStorage()
        {
            var s = session.S; int slots = Crafting.BagSlots(s);
            var store = s.storage ?? new List<ItemStack>();
            var toCollect = Goals.ProjectMaterials(s).Where(m => m.have < m.need).ToList();
            float g = GridStep, h = ControlSize, foot = 2.8f*g;
            var b = NewBox("仓库", new Vector2(168*g, 98*g));
            ItemTabsRow(b, s.inventory.Concat(store).Select(st => st.id));
            // 12-24 (Claude): one quiet line says what a tap does. The three plates with rules around the keys are gone; a shelf speaks
            // up only when there is something to know (a full bag, something the bridge or the tower waits for). 建议
            Single(Label(b, "点一格，整叠搬过去", FsSub, Muted)).TopL(62*g, 2*g, 73*g, 6*g);
            var undo = Button(b, "撤销", undoMove != null ? Yellow : Cream, WoodDark, FsBody, () => undoMove?.Invoke());
            // Reserve the full tap width before laying out Withdraw, keeping one grid step between keys.
            float undoWidth = Mathf.Clamp(h, 19*g, 30*g);
            undo.LowL(103*g, foot, undoWidth, h).Slim(); undo.interactable = undoMove != null;
            float height = 98*g - GridTop - foot - h - 1.2f*g;
            void Column(float x, string head, List<ItemStack> list, bool put)
            {
                var shelf = Panel(b, put ? "shelf bag" : "shelf chest", Color.white, put ? MilkCard : SubCard, false)
                    .TopL(x - g, GridTop, 77*g, height);
                KitImage(shelf, put ? "hud_bag" : "act_chest", 6*g).TopL(1.6f*g, 1.2f*g, 6*g, 6*g);
                Single(Label(shelf, head, FsBody, WoodDark, true, TextAlignmentOptions.Left)).TopL(8.6f*g, 1.2f*g, 26*g, 6*g);
                var grid = SlotGrid(shelf, put ? "bag" : "chest", new Vector2(g, -8.4f*g),
                    new Vector2(75*g, height - 9.6f*g), Vector2.one * (14*g), g, 5);
                foreach (var st in list)
                {
                    var id = st.id;
                    if (itemTab != "all" && itemTab != TabOf(id)) continue;
                    var cell = Slot(grid, id, st.count, false, () => Transfer(put, id));
                    if (!put && toCollect.Any(m => m.id == id) && !Reserved(id))
                        Chip(cell, s.world?.bridge == true ? "灯塔" : "修桥", LeafTint, 8*g, 4*g).TopL(2, 2, 8*g, 4*g);
                    if (!put && !CanFit(s, id)) cell.GetComponent<Button>().interactable = false;
                }
                // 12-13 (QX-U r3): Keep the original cloud cells for unused storage. 建议
                int cap = put ? slots : Mathf.Max(20, (store.Count + 4) / 5 * 5);
                if (itemTab == "all") for (int i = list.Count; i < cap; i++) Slot(grid, null, 0, false, null);
                int n = put ? Explore.DepositAll(StorageCopy(s), KeepInBag) : Explore.WithdrawAll(StorageCopy(s), slots).took;
                int free = slots - s.inventory.Count;
                string note = put ? free >= 0 ? $"还有 {free} 个空位" : $"超出 {-free} 格" : null;
                if (!put && store.Count > 0)
                {
                    var item = toCollect.FirstOrDefault(m => (itemTab == "all" || TabOf(m.id) == itemTab) &&
                        Inventory.CountOf(store, m.id) > 0);
                    if (n < store.Count) note = "背包满了，先存一格";
                    else if (item != null) note = (s.world?.bridge == true ? "灯塔要用" : "修桥要用") + $" · {item.name} {item.have}/{item.need}";
                }
                if (note != null) Single(Label(shelf, note, FsSub, Muted, false, TextAlignmentOptions.Right)).TopR(2*g, 1.2f*g, 39*g, 6*g);
                float buttonWidth = put ? 41*g : 60*g - undoWidth;
                var btn = IconPill(b, (put ? "全部存入" : "全部取回") + $" · {n} 格", Kit(put ? "act_chest" : "hud_bag"),
                    put ? Yellow : Grass, n > 0, () => Transfer(put, null), buttonWidth);
                btn.LowL(put ? 4*g : 164*g - buttonWidth, foot, buttonWidth, h).Slim(); btn.interactable = n > 0;
                if (put && n > 0) btn.SetLabel($"全部存入 · {n} 格\n" + SmallRun("工具和食物留在身上"));
            }
            Column(4*g, $"背包 {s.inventory.Count}/{slots}", s.inventory, true);
            Column(89*g, $"仓库 {store.Count} 种", store, false);
            const float divider = 7.5f * GridStep;
            var swap = Medal(b, "divider", divider, Picked).TopL(84*g - divider*.5f, GridTop + height*.5f - divider*.5f, divider, divider);
            Single(Label(swap, "→", FsSub, WoodMid, true)).Middle(0, divider / 4, divider, 3.5f * GridStep);
            Single(Label(swap, "←", FsSub, WoodMid, true)).Middle(0, -divider / 4, divider, 3.5f * GridStep);
            var ids = s.inventory.Concat(store).Select(st => st.id).Where(id => itemTab == "all" || itemTab == TabOf(id));
            if (!ids.Contains(storagePreview)) storagePreview = ids.FirstOrDefault();
            if (storagePreview == null && moveEcho == null) return;
            var info = Panel(b, "detail", Hex("F5EAD5"), Capsule, false).LowL(47*g, foot, 54*g, h).Slim();
            float line = info.rect.height;
            if (storagePreview != null)
            {
                var well = Panel(info, "well", TabColor(TabOf(storagePreview)), SoftBlob, false).Dock(0, .5f, 0, .5f, 2*g, 0, 6.6f*g, 6.6f*g);
                ItemGlyph(well, "art", storagePreview).rectTransform.Fill(.3f*g);
                int carried = Inventory.CountOf(s.inventory, storagePreview);
                int stored = Inventory.CountOf(store, storagePreview);
                Single(Label(info, $"{ShortName(storagePreview)} · 背包 {carried}　仓库 {stored}", FsSub, WoodDark, true))
                    .TopL(9*g, moveEcho == null ? 0 : .4f*g, 43*g, moveEcho == null ? line : (line - .8f*g)*.54f);
            }
            if (moveEcho != null)
                Single(Label(info, moveEcho, FsMin, GrassDark, true)).LowL(storagePreview == null ? 2*g : 9*g, .4f*g, storagePreview == null ? 50*g : 43*g,
                    storagePreview == null ? line - .8f*g : (line - .8f*g)*.46f);
        }

        // 12-13 (QX-U r2): 出货沿用同一数量控件，只调用原有出货及退回接口。 建议
        void FillShip()
        {
            var s = session.S; var shipping = Farm.Of(s).shipping;
            var b = NewBox("出货箱", ItemBox);
            var sell = s.inventory.Where(st => Farm.Shippable(st.id)).ToList();
            if (!sell.Any(st => st.id == selectedShip)) { selectedShip = sell.FirstOrDefault()?.id; qty = 1; }
            // 12-24 (Claude): what can go lies on a full shelf; the crate below shows what leaves tonight and what it brings in the morning.
            // Before, three things floated on an empty half page. 建议
            float g = GridStep, gap = 2*g, cell = Mathf.Max(Across(5, gap), ControlSize), top = 13*g;
            int places = Mathf.Max(1, Mathf.FloorToInt((ShelfWidth - 2*g) / (Mathf.Max(13*g, ControlSize) + g) + .01f));
            float box = (ShelfWidth - 2*g) / places - g, trayH = box + 10*g;
            float shelfH = 94*g - trayH - 2*g - top;
            var grid = SlotGrid(b, "sell", new Vector2(4*g, -top), new Vector2(ShelfWidth, shelfH), Vector2.one * cell, gap, 5);
            foreach (var st in sell)
            {
                var id = st.id;
                Slot(grid, id, st.count, selectedShip == id, () => { if (id != selectedShip) qty = 1; selectedShip = id; Fill("ship"); });
            }
            int cols = grid.GetComponent<GridLayoutGroup>().constraintCount, rows = Mathf.Max(1, Mathf.FloorToInt((shelfH + gap) / (cell + gap) + .01f));
            for (int i = sell.Count; i < cols*rows; i++) Slot(grid, null, 0, false, null);
            var tray = SubPanel(b, "tray").LowL(4*g, 4*g, ShelfWidth, trayH);
            int inside = shipping.Sum(st => st.count);
            KitImage(tray, "act_ship", 6*g).TopL(1.6f*g, 1.2f*g, 6*g, 6*g);
            Single(Label(tray, inside == 0 ? "箱子还空着" : $"今晚装走 {inside} 件", FsBody, WoodDark, true, TextAlignmentOptions.Left)).TopL(8.6f*g, 1.2f*g, 28*g, 6*g);
            if (inside > 0) Single(Label(tray, "点一格取回", FsSub, Muted)).TopL(37*g, 1.2f*g, ShelfWidth - 63*g, 6*g);
            var gain = Single(Label(tray, $"明早 +{Farm.ShippingValue(s)}", FsBody, inside > 0 ? GrassDark : Muted, true, TextAlignmentOptions.Right));
            gain.TopR(6.6f*g, 1.2f*g, 18*g, 6*g);
            Clover(tray, 4.4f*g).TopR(1.6f*g, 2*g, 4.4f*g, 4.4f*g);
            var row = SlotGrid(tray, "box", new Vector2(1.5f*g, -8.4f*g), new Vector2(ShelfWidth - 3*g, box), Vector2.one * box, g, 1, true);
            foreach (var st in shipping) { var id = st.id; Slot(row, id, st.count, false, () => session.Unship(id)); }
            for (int i = shipping.Count; i < places; i++) Slot(row, null, 0, false, null);
            var card = ItemDetailSurface(b);
            if (selectedShip == null)
            {
                Hint(card, "去远征岛采集，\n或在农田种点东西吧", Vector2.one * .5f, Vector2.zero, new Vector2(DetailWidth - 6*g, 12*g)); return;
            }
            var sel = selectedShip; int have = Inventory.CountOf(s.inventory, sel), each = Farm.PriceOf(sel) ?? 0;
            var project = Goals.ProjectMaterials(s).FirstOrDefault(m => m.id == sel);
            int left = have - Mathf.Clamp(qty, 1, have);
            string warning = project != null && left < project.need
                ? (s.world?.bridge == true ? "灯塔" : "修桥") + $"需 {project.need} · 装箱后背包剩 {left}"
                : Reserved(sel) ? "委托需要 · 请预留" : null;
            var list = Details(card, sel, true, warning);
            Note(list, $"持有 {have}　·　一个卖 {each}", FsBody);
            Stepper(list, have);
            Note(list, GameData.Item(sel).desc, fold: true);
            Quip(list, sel);
            MainButton(card, $"放入 {qty} 个 · +{each * qty}", () => { int n = qty; qty = 1; session.Ship(sel, n); });
        }

        static string MaterialSource(string id) => id switch
        {
            _ when id.StartsWith("item_evo_shard_") => "图鉴研究或对战",
            "item_wood" => "去砍树", "item_stone" => "去敲石头", "item_grass" => "去割草",
            "item_crystal" => "带镐采雾晶", "item_berry" => "去采浆果", "item_fish" => "去钓鱼",
            "item_carrot" or "item_pumpkin" => "回农田种植",
            _ => GameData.Recipes.Any(r => r.@out == id) ? "先制作" + Name(id) : "查看背包"
        };

        // 12-13 (QX-U r2): 与制作规则一致，材料恰好用尽时可腾出一格。 建议
        void FillCraft()
        {
            var s = session.S;
            var recipes = GameData.Recipes.Concat(GameData.PetRecipes).Where(r => Crafting.Unlocked(s, r.id)).ToList();
            var b = NewBox("制作", ItemBox);
            float g = GridStep;
            ItemTabsRow(b, recipes.Select(r => r.@out));
            bool Ready(RecipeDef r) => Crafting.StationOk(s, r.id) && Crafting.Makeable(s, r) > 0 && Crafting.FitsRecipe(s, r);
            var filter = ToggleKey(b, "只看能做", onlyReady, () =>
            {
                onlyReady = !onlyReady; scrollAt.Remove("craft/craft"); qty = 1; Fill("craft");
            });
            filter.TopR(ControlSize + 3*g, 0, 32*g, ControlSize);
            var shown = recipes.Where(r => (itemTab == "all" || TabOf(r.@out) == itemTab) && (!onlyReady || Ready(r)))
                .OrderByDescending(Ready).ToList();
            if (!shown.Any(r => r.id == selectedRecipe)) { selectedRecipe = shown.FirstOrDefault()?.id; qty = 1; }
            var grid = SlotGrid(b, "craft", new Vector2(4*g, -GridTop), new Vector2(ShelfWidth, 94*g - GridTop),
                // 12-13 (QX-U r3): Restore five recipe columns where tap size permits. 建议
                new Vector2(Across(5, 1.6f*g), 21.6f*g), 1.6f*g, 5);
            foreach (var r in shown)
            {
                var id = r.id;
                // 12-24 (Claude): white and marked = can be made now. The others are quiet paper; why not is said once, beside the key.
                // "缺材料" stood on fifteen cards, on a woven print. 建议
                bool ready = Ready(r), chosen = selectedRecipe == id;
                var cell = Panel(grid, "recipe " + id, Color.white, chosen ? SlotActive : ready ? MilkCard : SlotFilled);
                KitClick(cell, () => { if (selectedRecipe != id) qty = 1; selectedRecipe = id; Fill("craft"); });
                var face = cell.rectTransform;
                Panel(face, "contact", Hex("9C8462", .34f), SoftBlob, false).Dock(.5f, 1, .5f, .5f, 0, -13.6f*g, 11*g, 2.6f*g);
                ItemGlyph(face, "icon", r.@out).Dock(.5f, 1, .5f, 1, 0, -2.2f*g, 12*g, 12*g);
                Single(Label(face, ShortName(r.@out) + (r.n > 1 ? $" ×{r.n}" : ""), FsSub, ready || chosen ? WoodDark : Hex("6B5747"), true))
                    .Dock(.5f, 0, .5f, 0, 0, 1.2f*g, 15*g, 5*g);
                string tag = ready ? "能做" : Crafting.Makeable(s, r) == 0 ? null : !Crafting.StationOk(s, id) ? "回家做" : s.clover < r.fee ? null : "满包";
                if (tag != null) Chip(face, tag, ready ? Hex("CFE8B4") : CreamDark, 7.4f*g, 4*g).TopL(.7f*g, .7f*g, 7.4f*g, 4*g);
                if (chosen) SelectionMark(face);
            }
            var sel = selectedRecipe == null ? null : GameData.Recipe(selectedRecipe);
            var card = ItemDetailSurface(b);
            if (sel == null)
            {
                Hint(card, onlyReady ? "还没有能做的\n关掉「只看能做」看看缺什么" : "选择其他分类", Vector2.one * .5f,
                    Vector2.zero, new Vector2(48*g, 12*g)); return;
            }
            int most = Mathf.Min(20, Crafting.Makeable(s, sel));
            var missing = Crafting.CanCraft(s, sel.id).missing.FirstOrDefault();
            int stored = missing == null || missing.id == "clover" || s.storage == null ||
                (s.player.area == "home" && GameData.PetRecipes.Contains(sel)) ? 0 : Inventory.CountOf(s.storage, missing.id);
            string reason = !Crafting.StationOk(s, sel.id) ? "回家园 · 在工作台制作" :
                stored > 0 ? $"{Name(missing.id)}差 {missing.need - missing.have} · 仓库有 {stored}" :
                missing?.id == "clover" ? $"手续费还差 {missing.need - missing.have} 四叶草" :
                missing != null ? $"还差 {missing.need - missing.have} {Name(missing.id)} · {MaterialSource(missing.id)}" :
                !Crafting.FitsRecipe(s, sel) ? "背包满了 · 先存一格" : null;
            var list = Details(card, sel.@out, true, reason);
            Note(list, GameData.Item(sel.@out).desc, FsBody, true, true);
            Stepper(list, most);
            // 12-24 (Claude): name and have/need in one well; only the figure that is short turns red. 建议
            var mats = Rect("materials", list);
            mats.sizeDelta = new Vector2(0, 10*g);
            float pitch = Mathf.Min(26*g, list.rect.width / Mathf.Max(1, sel.cost.Count));
            float art = pitch < 21*g ? 5*g : 7*g, tx = art + 1.6f*g;
            int index = 0;
            foreach (var kv in sel.cost)
            {
                int have = Crafting.IngredientCount(s, sel, kv.Key), need = kv.Value * qty;
                bool ok = have >= need;
                var m = Panel(mats, "material", Color.white, SlotFilled, false).TopL(index++ * pitch, 0, pitch - .8f*g, 10*g);
                ItemGlyph(m, "icon", kv.Key).Dock(0, .5f, 0, .5f, .8f*g, 0, art, art);
                Single(Label(m, Name(kv.Key), FsMin, Ink, false, TextAlignmentOptions.Left)).TopL(tx, .7f*g, pitch - tx - 1.2f*g, 4.1f*g);
                Single(Label(m, $"<color=#{(ok ? "507341" : "A8452F")}>{have}</color>/{need}", FsSub, Ink, true, TextAlignmentOptions.Left)).LowL(tx, .5f*g, pitch - tx - 1.2f*g, 4.5f*g);
                if (ok) KitImage(m, "badge_check_yellow", 2.8f*g).LowL(.3f*g, .4f*g, 2.8f*g, 2.8f*g);
            }
            if (sel.fee > 0) Note(list, $"手续费 {sel.fee * qty} 四叶草 · 持有 {s.clover}", FsSub, true);
            if (GameData.PetRecipes.Contains(sel))
            {
                var names = string.Join("、", sel.cost.Keys.Select(Name));
                Note(list, names + (s.player.area == "home" ? " · 先用背包，再用家园仓库" : " · 当前只计背包"));
            }
            Note(list, "来源 · " + string.Join("、", sel.cost.Keys.Select(MaterialSource).Distinct()));
            Note(list, sel.station == "workbench" ? "地点 · 家园工作台" : "地点 · 随身制作");
            Quip(list, sel.@out);
            var make = MainButton(card, $"制作 {qty} 次 · 得 {qty * Mathf.Max(1, sel.n)} 个",
                () => { int n = qty; qty = 1; session.CraftMany(sel.id, n); });
            make.interactable = reason == null;
        }

        // 12-13 (QX-U r2): 两处商店共用购买预览，书签直达技能书，余额预扣只作显示。 建议
        void FillStore(string panel)
        {
            var s = session.S; bool seeds = panel == "seeds";
            var stock = seeds ? GameData.CropIds.Select(c => (id: GameData.Crops[c].seed, price: GameData.Crops[c].seedPrice, crop: c)).ToList()
                : Town.Stock(s).Select(e => (id: e.id, price: e.price, crop: (string)null)).ToList();
            var today = seeds ? new HashSet<string>() : new HashSet<string>(stock.Skip(GameData.Shop.Count).Select(e => e.id));
            float g = GridStep;
            var b = NewBox(seeds ? "种子摊" : "杂货铺", ItemBox);
            // 12-13 (QX-U r3): Reserve a full header cell for the wallet after the awning. 建议
            var wallet = Panel(b, "clover chip", WoodMid, Capsule, false, true).TopR(ControlSize + 3*g, 2*g, 24*g, 7*g);
            Clover(wallet, 5*g).TopL(g, g, 5*g, 5*g);
            Single(Label(wallet, s.clover.ToString(), FsBody, Ivory, true)).Pad(6*g, 0, 2*g, 0);
            if (!stock.Any(e => GameData.Item(e.id).book != null) && itemTab == "books") itemTab = "all";
            ItemTabsRow(b, stock.Select(e => e.id));
            // 12-13 (QX-U r3): The book shortcut goes to the book section while leaving the rest of the shelf populated.
            var shown = itemTab == "books" ? stock.OrderByDescending(e => GameData.Item(e.id).book != null).ToList() :
                stock.Where(e => itemTab == "all" || TabOf(e.id) == itemTab).ToList();
            if (!shown.Any(e => e.id == selectedShop)) { selectedShop = shown.FirstOrDefault().id; qty = 1; }
            // 12-13 (QX-U r3): Keep the warm paper shelf behind the selectable cards. 建议
            Panel(b, "shelf", CreamDark, FlatSmall, false).TopL(3*g, GridTop, ShelfWidth+2*g, 95*g-GridTop);
            var grid = SlotGrid(b, "shop", new Vector2(4*g, -GridTop), new Vector2(ShelfWidth, 94*g - GridTop),
                seeds ? new Vector2(Across(3, 1.5f*g), 31*g) : new Vector2(Across(4, 1.5f*g), 21.6f*g), 1.5f*g, seeds ? 3 : 4);
            foreach (var e in shown)
            {
                var id = e.id;
                ProductCard(grid, id, e.price, id == selectedShop, s.clover >= e.price, today.Contains(id) ? "今日" : null,
                    () => { if (selectedShop != id) qty = 1; selectedShop = id; Fill(panel); });
            }
            var sel = shown.FirstOrDefault(e => e.id == selectedShop); if (sel.id == null) return;
            int have = Inventory.CountOf(s.inventory, sel.id);
            string reason = !CanFit(s, sel.id) ? "背包已满 · 去仓库存一格" :
                s.clover < sel.price ? $"还差 {sel.price - s.clover} 四叶草 · 去出货" : null;
            var card = ItemDetailSurface(b);
            var list = Details(card, sel.id, true, reason);
            Note(list, $"持有 {have}　·　一个 {sel.price}", FsBody);
            Stepper(list, reason == null ? Mathf.Min(99, s.clover / Mathf.Max(1, sel.price)) : 0);
            int cost = qty * sel.price;
            // 12-13 (QX-U r3): Present the actual cost and the remaining wallet together, outside the short action label. 建议
            var total = ListRow(list, "purchase total", 7*g, true);
            Clover(total, 4*g).TopL(g, 1.5f*g, 4*g, 4*g);
            Single(Label(total, $"合计 {cost}" + (reason == null ? $"　购买后余额 {s.clover - cost}" : ""), FsBody, Ink, true)).Pad(6*g, 0, g, 0);
            var crop = GameData.CropBySeed(sel.id);
            // 12-13 (QX-U r3): Display days once and retain the packet's extra planting information. 建议
            string description = GameData.Item(sel.id).desc;
            if (crop != null)
            {
                string line = $"浇水 {crop.days} 天成熟。";
                string note = (description ?? "").Replace(line, "").Trim();
                description = $"浇水 {crop.days} 天成熟　果实出货价 {Farm.PriceOf(crop.crop)}" +
                    (note.Length > 0 ? "\n" + note : "");
            }
            Note(list, description, fold: true);
            Quip(list, sel.id);
            var buy = MainButton(card, $"买 {qty} 个",
                () => { int n = qty; qty = 1; if (seeds) session.BuySeed(sel.crop, n); else session.Buy(sel.id, n); });
            buy.interactable = reason == null;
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
            // 12-13 (QX-U r2): 选种条也要为关闭键留完整一行。 建议
            float close = ControlSize;
            seedPicker.Dock(.5f, 0, .5f, 0, 0, 6 * GridStep, width, cellW + close + 4 * GridStep);
            seedPicker.gameObject.SetActive(true);
            Label(seedPicker, "选要播的种子", FsSub, WoodDark, true, TextAlignmentOptions.Left).TopL(28, 26, 240, 58);
            // 12-13 (QW, owner feedback): 制作和商店共用主栏边界，材料、价格和种子货架互不遮盖。 建议
            var xBtn = CloseButton(seedPicker, HideSeedPicker);
            xBtn.name = "button ×";
            // 12-13 (QX-U r2): 关闭与第一排种子热区不相交。 建议
            xBtn.TopR(2 * GridStep, GridStep, close, close);
            for (int i = 0; i < ordered.Count; i++)
            {
                var st = ordered[i]; string seedId = st.id;
                bool last = seedId == HomeArea.LastSeed;
                // 12-12 (QR, review round 9): Keep the crop line clear of the art and last-used marker. 建议
                var cell = Slot(seedPicker, seedId, st.count, last, () => PickSeedAndPlant(home, plot, seedId), Cream);
                // 12-13 (QX-U r2): 选种时展示果实，沿用同一张物品原画。 建议
                cell.LowL(pad + i * (cellW + gap), 20, cellW, cellW);
                cell.Find("icon").GetComponent<RectTransform>().Pad(8, 28, 6 * GridStep, 48);
                var crop = GameData.CropBySeed(seedId);
                if (crop != null)
                {
                    // 12-13 (QX-U r2): 保留果实名与上次选择勾的独立空间。 建议
                    KitGlyph(cell, "crop", Icon(crop.crop)).TopR(GridStep, 6*GridStep, 9*GridStep, 9*GridStep);
                    // 12-12 (QR, review round 9): Use the actual caption size when fitting the seed label. 建议
                    var tag = Single(Label(cell, last ? "上次·" + crop.name : crop.name, FsMin, last ? goldDistance : Ink, true));
                    // 12-13 (QW, owner feedback): 上次播种的文字从勾选章左边收口，包含章的外边距和字间留白。 建议
                    float right = last ? SlotMarkSize + 2 * SelectionInset : 4;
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
