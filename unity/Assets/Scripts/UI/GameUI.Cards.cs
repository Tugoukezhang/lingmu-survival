// Card-style panels (docs/19 第二节): the airship dock as route cards, the campfire with a burn bar, daily tasks as
// task cards with the all-done reward, the end-of-day diary, a general confirm box (used before leaving a lost bag
// behind) and the full-screen celebration card (evolution, a new star, the human form).
using System;
using System.Collections.Generic;
using System.Linq;
using Lingmu.Game;
using Lingmu.Player;
using Lingmu.Rules;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Lingmu.UI.UiKit;

namespace Lingmu.UI
{
    public partial class GameUI
    {
        static readonly Color Note = Hex("75604d");

        // a small chip with an icon and a few words (info strips)
        RectTransform IconChip(RectTransform parent, Sprite icon, string text, float width)
        {
            // 12-12 (QR, review round 9): Use the softer neutral card under travel status. 建议
            // 12-13 (QW, owner feedback): 码头单航线收窄，双航线等分，营火状态与操作分行。 建议
            var c = Chip(parent, text, CreamDark, width, 6 * GridStep);
            if (icon) KitGlyph(c, "icon", icon).TopL(GridStep, GridStep, 4 * GridStep, 4 * GridStep);
            var t = c.GetComponentInChildren<TextMeshProUGUI>();
            t.alignment = TextAlignmentOptions.Left; t.Pad(icon ? 6 * GridStep : GridStep, 0, GridStep, 0);
            return c;
        }

        // ---------- confirm box ----------
        string askTitle, askText, askOk; Action askAct, askBack;

        // "are you sure?" before something you cannot undo; back = where 再想想 goes (default: close)
        public void Ask(string title, string text, string ok, Action act, Action back = null)
        {
            askTitle = title; askText = text; askOk = ok; askAct = act; askBack = back;
            Open("confirm");
        }

        void FillConfirm()
        {
            // 12-12 (QT, precision round): The warning is part of the ribbon. Measure the actual mail or warning above two separate keys. 建议
            // 12-13 (QW, owner feedback): 确认框按正文实高扩展，左右按钮对称。 建议
            var b = NewBox(askTitle, new Vector2(108 * GridStep, 46 * GridStep));
            var body = Panel(b, "message", Color.white, SubCard, false).rectTransform;
            var t = Label(body, askText, FsBody, Ink);
            float height = Mathf.Clamp(GridCeil(t.GetPreferredValues(askText, 92 * GridStep, 0).y + 6 * GridStep), 16 * GridStep, 64 * GridStep);
            b.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height + 30 * GridStep);
            body.TopL(4 * GridStep, 11 * GridStep, 100 * GridStep, height);
            t.Pad(4 * GridStep, 2 * GridStep, 4 * GridStep, 2 * GridStep);

            // 12-13 (QW, owner feedback): 确认框按正文实高扩展，左右按钮对称。 建议
            var back = Button(b, "再想想", CreamDark, WoodDark, FsBody, () => { var a = askBack; if (a != null) a(); else Close(); });
            back.Dock(.5f, 0, 1, 0, -GridStep, 4 * GridStep, 36 * GridStep, Target);
            var ok = Button(b, askOk, Yellow, WoodDark, FsHeading, () => { var a = askAct; Close(); a?.Invoke(); });
            ok.Dock(.5f, 0, 0, 0, GridStep, 4 * GridStep, 36 * GridStep, Target);
        }

        // the expedition airship when the lost bag is still on the island (ExpeditionArea returns "leave")
        void FillLeave()
        {
            int lost = Travel.LostBagCount(session.S);
            askTitle = "现在回家？"; askOk = "回家"; askBack = null;
            askText = $"岛上还有你的失物包（{lost} 件）。\n下次在码头选「上次的岛」还能捡回来。";
            askAct = () => session.GoTo("home");
            FillConfirm();
        }

        // ---------- the airship dock: route cards ----------
        void FillDock()
        {
            var s = session.S;
            int lost = Travel.LostBagCount(s);
            bool hasLast = s.expedition != null;
            // one route -> a narrow ticket, two routes -> side by side (11-27 review: one card floated in a 1400-wide box)
            // 12-13 (QW, owner feedback): 码头单航线收窄，双航线等分，营火状态与操作分行。 建议
            var b = NewBox("飞艇码头", new Vector2((hasLast ? 132 : 82) * GridStep, 88 * GridStep));
            var strip = Rect("info", b).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -11 * GridStep), new Vector2(b.rect.width - 6 * GridStep, 6 * GridStep));
            var hl = strip.gameObject.AddComponent<HorizontalLayoutGroup>(); hl.spacing = 2 * GridStep; hl.childAlignment = TextAnchor.MiddleCenter; hl.childControlWidth = false; hl.childControlHeight = false; hl.childForceExpandWidth = false;
            // Audit #29: the flight keeps its full duration across midnight; Format wraps the display clock.
            IconChip(strip, Kit("act_airship"), $"{GameTime.Format(s.clock)} 出发 → {GameTime.Format(s.clock + Travel.TravelMin)} 抵达", 430);
            IconChip(strip, Kit("fog"), "20:00 起雾", 240);

            var island = Resources.Load<Sprite>("UI/Title/title_island");
            void Route(float x, string title, string text, bool warn, string button, Color bg, Color fg, Action act)
            {
                // 12-13 (QW, owner feedback): 码头单航线收窄，双航线等分，营火状态与操作分行。 建议
                var card = Panel(b, "route " + title, Color.white, SubCardSprite, false, true).rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(x, -19 * GridStep), new Vector2(60 * GridStep, 58 * GridStep));
                var art = Rect("art", card).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -12), new Vector2(260, 230)).gameObject.AddComponent<Image>();
                art.sprite = island ? island : Kit("act_airship"); art.preserveAspect = true; art.raycastTarget = false;
                UiMotion.Bob(art, 6, 0.5f, x > 0 ? 0.5f : 0);
                if (warn) { var bag = KitImage(card, "act_chest", 70); bag.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(110, -170), new Vector2(70, 70)); UiMotion.Pulse(bag, 0.08f); }
                // 12-13 (QW, owner feedback): 码头单航线收窄，双航线等分，营火状态与操作分行。 建议
                var t = Label(card, title, FsHeading, WoodDark, true); t.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -250), new Vector2(520, 60));
                var d = Label(card, text, FsSub, warn ? Hex("a8503c") : Ink); d.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -318), new Vector2(500, 110));
                var go = Button(card, button, bg, fg, FsBody, act);
                ((RectTransform)go.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 2 * GridStep), new Vector2(34 * GridStep, Target));
            }
            void GoNew() => session.GoTo("expedition", "new");
            Action newAct = hasLast && lost > 0
                ? () => Ask("去新的浮岛？", $"上次的岛上还有失物包（{lost} 件）。\n去新的岛，失物包就找不回来了。", "还是去新的", GoNew, () => Open("dock"))
                : (Action)GoNew;
            if (hasLast)
            {
                // 12-13 (QW, owner feedback): 码头单航线收窄，双航线等分，营火状态与操作分行。 建议
                Route(-32 * GridStep, "新的浮岛", "随机的雾林浮岛\n资源、宝箱、野生宠物都是新的", false, "出发", Yellow, WoodDark, newAct);
                Route(32 * GridStep, "上次的岛", lost > 0 ? $"失物包还在岛上（{lost} 件）\n回去就能捡回来" : "接着探索上次的岛\n采过的地方还没长回来", lost > 0, "回去", Grass, WoodDark, () => session.GoTo("expedition", "last"));
            }
            else Route(0, "新的浮岛", "随机的雾林浮岛\n资源、宝箱、野生宠物都是新的", false, "出发", Yellow, WoodDark, newAct);
            var tip = Label(b, "带上木材和帐篷，也可以在岛上过夜", FsSub, Note); tip.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 40), new Vector2(hasLast ? 1000 : 780, 50));
        }

        // ---------- campfire on an expedition island ----------
        void FillCamp()
        {
            var ex = session.Area as ExpeditionArea;
            var s = session.S;
            var f = Camp.Fires(s).Find(x => x.id == ex?.CampFireId);
            if (f == null) { Close(); return; }

            // 12-13 (QW, owner feedback): 码头单航线收窄，双航线等分，营火状态与操作分行。 建议
            var b = NewBox("营火", new Vector2(96 * GridStep, 50 * GridStep));
            int left = Camp.FireLeft(s, f), wood = Camp.WoodToDawn(s, f), have = Inventory.CountOf(s.inventory, "item_wood");
            // 12-12 (QT, precision round): Group the painted campfire with a honey medal. 建议
            // 12-13 (QW, owner feedback): 码头单航线收窄，双航线等分，营火状态与操作分行。 建议
            var stamp = Medal(b, "embers", 204, Picked).TopL(3 * GridStep, 11 * GridStep, 21 * GridStep, 21 * GridStep);
            var fire = Art(stamp, Icon("item_campfire"), Vector2.one * .5f, Vector2.one * .5f, Vector2.zero, Vector2.one * 182);
            if (left > 0) UiMotion.Pulse(fire, 0.04f, 1.3f); else fire.color = new Color(1, 1, 1, 0.45f);
            string fuel = wood == 0 ? $"营火够烧到 6:00（持有 {have} 根木材）" : $"撑到 6:00 还需 {wood} 根木材（持有 {have}）";
            // 12-12 (QT, precision round): Read the real fire-to-dawn ratio, preserving both tested fuel strings. Fit the long primary verb to the available width. 建议
            // 12-13 (QW, owner feedback): 码头单航线收窄，双航线等分，营火状态与操作分行。 建议
            var status = Panel(b, "fuel status", wood == 0 ? LeafTint : CreamDark, Capsule, false).TopL(26 * GridStep, 11 * GridStep, 67 * GridStep, 7 * GridStep);
            var fuelText = Single(Label(status, fuel, FsSub, WoodDark, true));
            // 12-13 (QW, owner feedback): 营火提示使用次级字号和大字设置。 建议
            fuelText.Pad(12, 0, 12, 0);
            // 12-13 (QW, owner feedback): 码头单航线收窄，双航线等分，营火状态与操作分行。 建议
            var bar = MakeBar(b, "fuel", Orange); bar.root.TopL(28 * GridStep, 20 * GridStep, 61 * GridStep, 3 * GridStep);
            SetBar(bar, left / (float)Mathf.Max(1, Camp.NextDawn(s) - Night.AbsMinute(s)), "");
            bar.tip.sprite = Kit("act_fire"); bar.tip.rectTransform.sizeDelta = Vector2.one * 50;
            UiMotion.Pulse(bar.tip, .06f, 1.3f);
            // 12-13 (QW, owner feedback): 码头单航线收窄，双航线等分，营火状态与操作分行。 建议
            Label(b, left > 0 ? $"余火还能烧 {left / 60} 小时 {left % 60} 分" : "添一根柴就能重新点火",
                FsSub, Muted, false, TextAlignmentOptions.Left).TopL(28 * GridStep, 25 * GridStep, 61 * GridStep, 6 * GridStep);
            var id = f.id;
            // 12-13 (QW, owner feedback): 码头单航线收窄，双航线等分，营火状态与操作分行。 建议
            var add = Button(b, $"添一根柴 · 多烧 {Camp.FirePerWood / 60} 小时", Yellow, WoodDark, FsHeading, () => ex.AddWood(id), Capsule);
            add.LowL(3 * GridStep, 3 * GridStep, 46 * GridStep, 12 * GridStep);
            var caption = Single(add.GetComponentInChildren<TextMeshProUGUI>());
            caption.enableAutoSizing = true; caption.fontSizeMax = FsHeading * TextScale; caption.fontSizeMin = FsSub;
            caption.margin = new Vector4(28, 0, 28, 0);   // 12-13 (G4 merge): the auto-sized caption ran into the capsule ends 建议
            add.interactable = have > 0;
            // 12-12 (QT, precision round): Keep tent eligibility and disabled explanations on the original button. 建议
            var sleep = Button(b, "在帐篷里睡到天亮", Grass, WoodDark, FsBody, () => { var c = Camp.CanCampSleep(s, id); if (c.ok) { openPanel = null; poppedFor = null; modal.gameObject.SetActive(false); SetHud(true); session.ResumeFor("menu"); if (mover) mover.enabled = true; } ex.CampSleep(id); }, Capsule);
            // 12-13 (QW, owner feedback): 码头单航线收窄，双航线等分，营火状态与操作分行。 建议
            sleep.LowR(3 * GridStep, 3 * GridStep, 42 * GridStep, 12 * GridStep);
            var eligibility = Camp.CanCampSleep(s, id); sleep.interactable = eligibility.ok;
            // 12-07 night (GPT round 4 #8: "disabled Sleep has larger, heavier type than the available Add wood, so the
            // unavailable choice looks primary"): both buttons in the same small type; a button that can't be used now has
            // its label muted and moved up, and what it needs written inside it (was a line floating above it)
            void Hint(Button button, string text)
            {
                var main = button.GetComponentInChildren<TMP_Text>();
                if (main)
                {
                    // 12-13 (QW, owner feedback): 营火禁用说明独占底行。 建议
                    var rt = main.rectTransform; rt.anchorMin = new Vector2(0, .50f); rt.anchorMax = Vector2.one;
                    rt.offsetMin = rt.offsetMax = Vector2.zero; main.color = Muted;
                }
                // 12-12 (QT, precision round): Leave padding on the narrower tent action. 建议
                Single(Label(button.transform, text, FsMin, Muted)).Dock(.5f, 0, .5f, 0, 0, 8, 366, 42);
            }
            if (!add.interactable) Hint(add, "到树林采一根木材");
            if (!sleep.interactable) Hint(sleep, eligibility.reason == "no-tent" ? "在家园工作台做一顶帐篷" : $"往营火再添 {wood} 根木材");
        }

        // ---------- daily tasks: three a day, +20 clover each, +30 and a seed packet for all three ----------
        static string TaskIcon(string stat) => stat switch
        {
            "water" => "act_water", "feed" => "item_berry", "pet" => "heart", "gather" => "act_pick", "plant" => "act_seed", "craft" => "hud_craft",
            "wins" => "sparkle", "chests" => "act_chest", "shipped" => "act_ship", "harvest" => "act_sickle", "catches" => "act_net", "talk" => "act_talk", _ => "quest_mark",
        };

        void FillDaily()
        {
            var s = session.S;
            var d = Daily.Ensure(s);
            // 12-13 (QW, owner feedback): 每日任务等高分行，数量移到进度条右侧，日记按行高排版。 建议
            var b = NewBox($"每日任务 · 第 {s.day} 天", new Vector2(128 * GridStep, 84 * GridStep));
            for (int i = 0; i < d.tasks.Count; i++)
            {
                var t = d.tasks[i];
                int prog = Mathf.Max(0, Daily.Progress(s, t));
                // 12-12 (QT, precision round): Reuse the reward-row medallion without changing how tasks pay out. 建议
                // 12-13 (QW, owner feedback): 每日任务等高分行，数量移到进度条右侧，日记按行高排版。 建议
                var row = ListRow(b, "task", 15 * GridStep, t.done);
                row.Dock(.5f, 1, .5f, 1, 0, -(12 + i * 17) * GridStep, 120 * GridStep, 15 * GridStep);
                var well = Medal(row, "well", 104, t.done ? LeafTint : SeaTint).Dock(0, .5f, 0, .5f, 20, 0, 104, 104);
                var ic = TaskIcon(t.stat);
                var img = Rect("icon", well).Fill(14).gameObject.AddComponent<Image>(); img.sprite = ic.StartsWith("item_") ? Icon(ic) : Kit(ic); img.preserveAspect = true; img.raycastTarget = false;
                // 12-13 (QW, owner feedback): 每日任务等高分行，数量移到进度条右侧，日记按行高排版。 建议
                Single(Label(row, t.text, FsBody, WoodDark, true, TextAlignmentOptions.Left)).TopL(16 * GridStep, 2 * GridStep, 72 * GridStep, 5 * GridStep);
                var bar = MakeBar(row, "progress", t.done ? Grass : Orange);
                bar.root.LowL(16 * GridStep, 4 * GridStep, 54 * GridStep, 2 * GridStep);
                bar.value.rectTransform.SetParent(row, false);
                bar.value.LowL(71 * GridStep, 2.5f * GridStep, 13 * GridStep, 5 * GridStep);
                SetBar(bar, prog / (float)t.n, $"{Mathf.Min(prog, t.n)}/{t.n}");
                if (t.done)
                {
                    KitImage(row, "tick", 64).rectTransform.Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-150, 0), new Vector2(64, 64));
                    Label(row, "已到账", FsBody, GrassDark, true, TextAlignmentOptions.Left).rectTransform.Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-20, 0), new Vector2(120, 50));
                }
                else
                {
                    Clover(row, 52).Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-150, 0), new Vector2(52, 52));
                    // 12-12 (QR, review round 9): Keep reward digits legible on pale paper. 建议
                    Label(row, $"+{Daily.TaskReward}", FsBody, goldDistance, true, TextAlignmentOptions.Left).rectTransform.Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-30, 0), new Vector2(110, 56));
                }
            }
            // all three: the bonus
            int done = d.tasks.Count(x => x.done);
            // 12-12 (QT, precision round): Separate the cumulative prize from the three tasks. 建议
            // 12-13 (QW, owner feedback): 每日任务等高分行，数量移到进度条右侧，日记按行高排版。 建议
            var bonus = Panel(b, "bonus", Color.white, SubCard, false).Dock(.5f, 0, .5f, 0, 0, 4 * GridStep, 120 * GridStep, 14 * GridStep);
            Panel(bonus, "wash", d.bonus ? LeafTint : Picked, FlatSmall, false).Pad(5, 8, 5, 5);
            // 12-12 (QR, review round 9): Leave the full reward caption clear of the progress markers. 建议
            var bt = Label(bonus, d.bonus ? "今天的奖励都领完了，明天再来！" : $"额外奖励 · 完成 {done}/3", FsBody, WoodDark, true, TextAlignmentOptions.Left); bt.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(30, 0), new Vector2(520, 56));
            for (int i = 0; i < 3; i++)
            {
                // 12-12 (QT, precision round): Use real locked and achieved stickers at each existing milestone. 建议
                var dot = KitImage(bonus, i < done ? "badge_check_yellow" : "badge_lock_circle", 56);
                dot.Dock(0, .5f, .5f, .5f, 498 + i * 74, 0, 56, 56);
                if (d.bonus) dot.gameObject.SetActive(false);
            }
            if (!d.bonus)
            {
                Clover(bonus, 52).Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-330, 0), new Vector2(52, 52));
                // 12-12 (QR, review round 9): Match the individual reward ink and weight. 建议
                // 12-13 (QW, owner feedback): 奖励数值和种子图标之间留白。 建议
                Label(bonus, $"+{Daily.AllBonus}", FsBody, goldDistance, true, TextAlignmentOptions.Left).rectTransform.Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-210, 0), new Vector2(98, 56));
                var seed = Rect("seed", bonus).Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-150, 0), new Vector2(64, 64)).gameObject.AddComponent<Image>(); seed.sprite = Icon("item_seed_carrot"); seed.preserveAspect = true; seed.raycastTarget = false;
                Label(bonus, "种子", FsSub, WoodDark, true, TextAlignmentOptions.Left).rectTransform.Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-30, 0), new Vector2(110, 50));
            }
        }

        // ---------- the end-of-day diary ----------
        static string ReportIcon(string line)
        {
            bool Has(params string[] ks) => ks.Any(line.Contains);
            return Has("睡") ? "act_sleep" : Has("出货") ? "act_ship" : Has("作物", "长大", "成熟") ? "act_seed" : Has("打工") ? "act_pickaxe"
                : Has("宠物", "伙伴") ? "hud_pets" : Has("饿", "生命") ? "heart" : Has("雾", "晕") ? "fog" : Has("任务") ? "hud_daily" : Has("四叶草") ? "clover" : "sparkle";
        }

        void ShowReport(SettlementReport r)
        {
            openPanel = "report";
            SetHud(false);
            GameAudio.Play("dayend");
            // 12-12 (QR, review round 9): A same-frame day change must cancel the previous panel fade. 建议
            UiMotion.Reveal(modal);
            if (mover) mover.enabled = false;
            PlayerMover.Stick = Vector2.zero;
            var b = NewBox($"第 {r.endedDay} 天的日记", new Vector2(1440, 840));
            var s = session.S;
            // a notebook: the left page is the day, the right page what happened
            // 12-12 (QT, precision round): Bind two pages over a linen cover with a calendar leaf and opposite index tabs. 建议
            var cloth = Panel(b, "cover", Hex("DFCFB6"), FlatSmall, false).rectTransform.Fill(10);
            Paper(cloth, inset: 8, checks: true);
            var left = Panel(b, "calendar page", Color.white, MilkCard, false).TopL(28, 34, 604, 762);
            var right = Panel(b, "journal page", Color.white, MilkCard, false).TopR(28, 34, 768, 762);
            Paper(left, true, 14); Paper(right, true, 14);
            Panel(b, "spine", Rule, Capsule, false).TopL(629, 58, 18, 714);
            // 12-13 (G4 merge): the tabs sat on top of the pages and read as stray blocks; tuck them under the pages so only
            // ~22 px peeks out above the page edge, like real index tabs 建议
            var bookmark = Panel(b, "bookmark", Red, FlatSmall, false).TopL(550, 12, 50, 60);
            var index = Panel(b, "index", Sky, FlatSmall, false).TopR(76, 12, 100, 54);
            index.SetSiblingIndex(cloth.GetSiblingIndex() + 1); bookmark.SetSiblingIndex(cloth.GetSiblingIndex() + 1);
            b.Find("title").SetAsLastSibling();
            var leaf = SubPanel(left, "day leaf").TopL(78, 86, 448, 270);
            // 12-13 (QW, owner feedback): 每日任务等高分行，数量移到进度条右侧，日记按行高排版。 建议
            Label(b, $"第 {r.endedDay} 天", FsDisplay, WoodDark, true).TopL(96, 130, 460, 78);
            DashedLine(leaf, -100, 392);
            KitImage(leaf, "orn_cloud", 138).LowL(72, 18, 138, 92);
            var sun = KitImage(b, "sun", 144); sun.TopL(256, 230, 144, 144);
            UiMotion.Bob(sun, 4, .6f);
            Label(b, "辛苦啦，今天也过得很充实！", FsSub, Note).TopL(60, 402, 534, 50);
            // the party, asleep in a row
            var party = s.party.Select(s.Pet).Where(p => p != null).ToList();
            var turf = FrameArt("pet_turf_pad") ?? Resources.Load<Sprite>("UI/Frame/pet_turf_pad");   // 11-28 review: the painted pad is a resource outside the frame lookup.
            for (int i = 0; i < party.Count; i++)
            {
                // 12-12 (QT, precision round): Seat the day's party between the calendar and balance stamp. 建议
                float x = 328 + (i - (party.Count - 1) / 2f) * 130;
                if (turf) KitGlyph(b, "turf", turf).Dock(0, 1, .5f, 1, x, -518, 168, 92);   // ends above the "四叶草余额" caption   // 11-28 review: ground each bobbing portrait on its own stationary pad.
                var a = Rect("pet", b).Place(new Vector2(0, 1), new Vector2(0.5f, 1), new Vector2(x, -461), new Vector2(138, 138)).gameObject.AddComponent<Image>();
                a.sprite = PetSprite(party[i]); a.preserveAspect = true; a.raycastTarget = false;
                UiMotion.Bob(a, 3, 0.4f, i * 0.3f);
            }
            // 12-12 (QT, precision round): Present the actual balance on a leaf-green stamp. 建议
            var cl = Panel(b, "clover", LeafTint, Capsule, false).TopL(88, 650, 478, 98);
            // 12-13 (QW, owner feedback): 日记余额小图留在条内，避免冒出两边。 建议
            var coin = Medal(cl, "stamp", 90, Picked).TopL(4, 4, 90, 90);
            Clover(coin, 88).Fill(9);
            Label(cl, "四叶草余额", FsMin, Note, true).TopL(100, 24, 156, 52);
            // 12-13 (QW, owner feedback): 每日任务等高分行，数量移到进度条右侧，日记按行高排版。 建议
            Single(Label(cl, s.clover.ToString(), FsHeading, WoodDark, true)).TopR(12, 14, 206, 68);
            // the right page: one line per thing that happened, with an icon
            // 12-12 (QT, precision round): Keep scrolling below the index and above the new-day action. 建议
            // 12-13 (QW, owner feedback): 每日任务等高分行，数量移到进度条右侧，日记按行高排版。 建议
            var page = ScrollList(b, new Vector2(71 * GridStep, -10 * GridStep), new Vector2(72 * GridStep, 56 * GridStep), GridStep);
            foreach (var line in r.lines)
            {
                // 12-12 (QT, precision round): Measure each event at the chosen font scale and separate entries with one dotted sprite. 建议
                var row = Rect("line", page);
                var seal = Medal(row, "event", 78, CreamDark).TopL(8, 8, 78, 78);
                KitImage(seal, ReportIcon(line), 62).rectTransform.Fill(8);
                // 12-13 (QW, owner feedback): 每日任务等高分行，数量移到进度条右侧，日记按行高排版。 建议
                var t = Label(row, line, FsSub, Ink, false, TextAlignmentOptions.Left);
                float height = GridCeil(Mathf.Max(11 * GridStep, t.GetPreferredValues(line, 60 * GridStep, 0).y + 5 * GridStep));
                row.sizeDelta = new Vector2(0, height); t.Pad(11 * GridStep, 3 * GridStep, GridStep, GridStep);
                DashedLine(row, -height + 14, 658);
            }
            if (r.lines.Count == 0) { var row = Rect("line", page); row.sizeDelta = new Vector2(0, 76); Label(row, "平平静静的一天。", FsSub, Ink).rectTransform.Fill(); }
            // 12-12 (QT, precision round): Put the next-day key on the right-hand page. 建议
            // 12-13 (QW, owner feedback): 每日任务等高分行，数量移到进度条右侧，日记按行高排版。 建议
            Button(b, $"开始第 {r.day} 天", Yellow, WoodDark, FsHeading, Close).LowR(11 * GridStep, 7 * GridStep, 46 * GridStep, 12 * GridStep);
        }

        // ---------- the celebration card ----------
        RectTransform celebration;

        // full screen: soft turning rays behind the pet, a honey title, one line, 继续
        public void Celebrate(Sprite art, string title, string line)
        {
            if (celebration) Destroy(celebration.gameObject);
            celebration = Rect("celebration", transform).Fill();
            // 12-12 (QT, precision round): Replace hard rotating rays with stationary, layered painted clouds and a warm feathered centre. 建议
            var dimC = celebration.gameObject.AddComponent<Image>(); dimC.color = Scrim;
            Panel(celebration, "gold wash", Hex("F5CE80", .16f), Vignette, false).rectTransform.Fill();
            // 12-13 (QW, owner feedback): 庆祝动效沿用全屏背景，立绘和操作移入安全区。 建议
            var content = Rect("safe", celebration);
            FitSafe(content);
            var halo = Rect("rays", content).Dock(.5f, .56f, .5f, .5f, 0, 3 * GridStep, 84 * GridStep, 84 * GridStep);
            Panel(halo, "glow", Hex("FFF1C9", .88f), SoftBlob, false).rectTransform.Fill();
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI * .25f;
                var cloud = KitImage(halo, "orn_cloud", 246);
                cloud.Middle(Mathf.Cos(angle) * 236, Mathf.Sin(angle) * 196, 246, 154);
                cloud.color = new Color(1, 1, 1, .64f);
            }
            // 12-13 (QW, owner feedback): 庆祝动效沿用全屏背景，立绘和操作移入安全区。 建议
            var pet = Rect("art", content).Place(new Vector2(0.5f, 0.56f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(440, 440)).gameObject.AddComponent<Image>();
            pet.sprite = art; pet.preserveAspect = true; pet.raycastTarget = false;
            UiMotion.PopIn(pet); UiMotion.Bob(pet, 10, 0.6f);
            for (int i = 0; i < 3; i++)
            {
                // 12-13 (QW, owner feedback): 庆祝动效沿用全屏背景，立绘和操作移入安全区。 建议
                var sp = KitImage(content, "sparkle", 64 - i * 10); sp.rectTransform.Place(new Vector2(0.5f, 0.56f), new Vector2(0.5f, 0.5f), new Vector2(new[] { -260f, 250f, 200f }[i], new[] { 140f, 180f, -150f }[i]), new Vector2(64 - i * 10, 64 - i * 10));
                UiMotion.Bob(sp, 9, 1.2f, i * 0.4f);
            }
            // 12-12 (QT, precision round): Reuse the reward ribbon and keep its subheading legible over pale grass. 建议
            // 12-12 (QT, precision round): Keep the star caption clear of the title and the continue target on shorter screens. 建议
            // 12-13 (QW, owner feedback): 庆祝动效沿用全屏背景，立绘和操作移入安全区。 建议
            var crown = Rect("crown", content).Dock(.5f, .56f, .5f, 1, 0, -210, 800, 132);
            var plate = Ribbon(crown, title, null, 560, true);
            UiMotion.PopIn(plate);
            // 12-13 (QW, owner feedback): 庆祝动效沿用全屏背景，立绘和操作移入安全区。 建议
            var linePlate = Panel(content, "caption", Hex("4A372B", .78f), Capsule, false).Dock(.5f, .56f, .5f, .5f, 0, -36 * GridStep, 114 * GridStep, 9 * GridStep);
            var stitch = KitGlyph(linePlate, "stitches", Kit5("deco_rule_dots"));
            stitch.preserveAspect = false; stitch.Middle(0, -31, 882, 20);
            // 12-13 (QW, owner feedback): 庆祝动效沿用全屏背景，立绘和操作移入安全区。 建议
            // 12-13 (QW, owner feedback): 奖励文案留出底部缝线和两侧星星的位置。 建议
            Single(Label(linePlate, line, FsSub, Ivory, true)).Pad(82, 38, 82, 4);
            KitImage(linePlate, "badge_star_gold", 54).Middle(-498, 0, 54, 54);
            KitImage(linePlate, "badge_star_gold", 54).Middle(498, 0, 54, 54);
            // 12-12 (QR, review round 9): Let the celebration clear with the shared fade and release input immediately. 建议
            var sheet = celebration;
            // 12-13 (QW, owner feedback): 庆祝动效沿用全屏背景，立绘和操作移入安全区。 建议
            var ok = Button(content, "继续", Yellow, WoodDark, FsHeading, () => { if (sheet) UiMotion.PopOut(sheet, sheet, true); });
            ok.Dock(.5f, 0, .5f, 0, 0, 4 * GridStep, 42 * GridStep, 12 * GridStep);
            GameAudio.Play("levelup", 0.9f);
        }
    }
}
