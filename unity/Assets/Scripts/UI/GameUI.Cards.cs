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
        // 12-13 (QX-U r2): 避开共用消息行的名称。
        // The old letter and tower captions stay readable even if the night was interrupted.
        // Read the source text directly. Reopening a page never runs mail or delivery.
        static void LampNotes(RectTransform list)
        {
            var letter = IslandNotes.Letters.FirstOrDefault(l => l.trigger == "first_return");
            string intro = string.Join("\n", Lighthouse.Text.intro);
            Note(list, "灯塔旧笔记\n" + (letter == null ? "" : letter.text + "\n") + intro, fold: true);
        }

        static readonly Color NoteInk = Hex("75604d");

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
            // 12-13 (QX-U r2): 长警告单独滚动，变换、返回等不可逆操作保留次级样式。 建议
            float h = ControlSize, g = GridStep, top = Mathf.Max(12*g, h);
            var b = NewBox(askTitle, new Vector2(108*g, 62*g));
            var body = List(b, top);
            ((RectTransform)body.parent).Pad(5*g, h + 6*g, 5*g, top);
            Note(body, askText, FsBody);
            float height = Mathf.Clamp((body.childCount > 0 ? ((RectTransform)body.GetChild(0)).sizeDelta.y : 0) + 3*g, 16*g, 98*g - top - h - 6*g);
            b.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height + top + h + 6*g);
            var back = Button(b, "再想想", CreamDark, WoodDark, FsBody, () => { var a = askBack; if (a != null) a(); else Close(); });
            back.Dock(.5f, 0, 1, 0, -g, 4*g, 36*g, h);
            bool risk = askOk.Contains("转化") || askOk.Contains("放生") || askOk.Contains("标题");
            var ok = Button(b, askOk, risk ? RoseTint : Yellow, WoodDark, FsHeading, () => { var a = askAct; Close(); a?.Invoke(); });
            ok.Dock(.5f, 0, 0, 0, g, 4*g, 36*g, h);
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
            var b = NewBox("飞艇码头", new Vector2((hasLast ? 132 : 82) * GridStep, 98 * GridStep));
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
            // 12-13 (QX-U r2): 沿用原来的提示色。
            var wind = ExpeditionWind.Today(s);
            float g = GridStep;
            var weather = Panel(b, "daily wind", SeaTint, FlatSmall, false).LowL(3*g, 8*g, b.rect.width - 6*g, 11*g);
            KitImage(weather, "act_airship", 7*g).Middle(-32*g, 0, 7*g, 7*g);
            Single(Label(weather, $"今日风向 · {wind.name}", FsBody, WoodDark, true)).Middle(4*g, 2.5f*g, 64*g, 5*g);
            Single(Label(weather, wind.desc, FsSub, Ink)).Middle(4*g, -2.5f*g, 64*g, 5*g);
            bool needWicks = (s.world?.bridge == true && !s.world.lighthouseLit) || Town.QuestState(s, "lumi_wish") == "active";
            string tip = needWicks ? "夜雾里找灯芯，带木材给营火添柴" : "带上木材和帐篷，也可以在岛上过夜";
            Single(Label(b, tip, FsSub, NoteInk)).LowL(3*g, 2*g, b.rect.width - 6*g, 5*g);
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
                var row = ListRow(b, "task", 15 * GridStep, t.done);
                row.Dock(.5f, 1, .5f, 1, 0, -(12 + i * 17) * GridStep, 120 * GridStep, 15 * GridStep);
                // 12-13 (QW, owner feedback): 沿用原任务图标的中心和尺寸，去掉近白圆底。 建议
                var ic = TaskIcon(t.stat);
                KitGlyph(row, "icon", ic.StartsWith("item_") ? Icon(ic) : Kit(ic))
                    .Dock(0, .5f, 0, .5f, 34, 0, 76, 76);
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
            // 12-13 (QW, owner feedback): 进度文案在首枚徽章前收口，领完后才使用整行。 建议
            var bt = Single(Label(bonus, d.bonus ? "今天的奖励都领完了，明天再来！" : $"额外奖励 · 完成 {done}/3",
                FsBody, WoodDark, true, TextAlignmentOptions.Left));
            bt.Dock(0, .5f, 0, .5f, 30, 0, d.bonus ? bonus.rect.width - 60 : 416, 56);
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
                // 12-13 (QW, owner feedback): 奖励数值两侧分别留出四叶草和种子图标的位置。 建议
                Label(bonus, $"+{Daily.AllBonus}", FsBody, goldDistance, true, TextAlignmentOptions.Left)
                    .Dock(1, .5f, 1, .5f, -226, 0, 94, 56);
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
            // 12-13 (QX-U r2): 当天结算的提示并入日记，清除上一页通知。
            string receipt = toastFrame == Time.frameCount ? toastText : null;
            RetireToasts();
            openPanel = "report";
            SetHud(false);
            GameAudio.Play("dayend");
            // 12-12 (QR, review round 9): A same-frame day change must cancel the previous panel fade. 建议
            UiMotion.Reveal(modal);
            if (mover) mover.enabled = false;
            PlayerMover.Stick = Vector2.zero;
            // 12-13 (QX-U r2): 首行按真实回执汇总，出货金额、工作份数与床边礼物分开，不把存量算作收入。 建议
            float g = GridStep, h = Mathf.Max(ControlSize, 12*g);
            // 12-13 (QX-U r3): Open the original linen journal with a wider right leaf for the daily summary. 建议
            var b = NewBox($"第 {r.endedDay} 天的日记", new Vector2(166*g, 88*g));
            var s = session.S;
            var shipping = r.lines.FirstOrDefault(x => x.StartsWith("出货 "));
            string coins = shipping != null && shipping.Contains("+") ? shipping.Substring(shipping.LastIndexOf('+')) : "无";
            int jobs = r.lines.Count(x => x.Contains("：经验 +"));
            var gift = r.lines.Any(x => x.Contains("床边有份小礼物")) ? s.bedsideGift : null;
            // 12-13 (QX-U r2): 夜间出货触发全勤时，种子礼包也在首行计入。 建议
            var gifts = new List<string>();
            if (gift != null) gifts.Add($"{Name(gift.id)} ×{gift.count}");
            if (r.lines.Any(x => x.StartsWith("全勤 · "))) gifts.Add("全勤种子 ×1");
            string giftText = gifts.Count == 0 ? "无" : string.Join("、", gifts);
            // 12-13 (QX-U r3): Restore the calendar, tucked bookmarks, sun, team and wallet on the facing page. 建议
            var cloth = Panel(b, "cover", Hex("DFCFB6"), FlatSmall, false).rectTransform.Fill(10);
            Paper(cloth, inset: 8, checks: true);
            // 12-13 (QX-U r3): Both leaves start below the title lettering, with their captions nested inside. 建议
            var left = Panel(b, "calendar page", Color.white, MilkCard, false).TopL(28, 68, 604, 728);
            var right = Panel(b, "journal page", Color.white, MilkCard, false).TopR(28, 68, b.rect.width-672, 728);
            Paper(left, true, 14); Paper(right, true, 14);
            Panel(b, "spine", Rule, Capsule, false).TopL(629, 92, 18, 680);
            // 12-13 (G4 merge): the tabs sat on top of the pages and read as stray blocks; tuck them under the pages so only
            // ~22 px peeks out above the page edge, like real index tabs 建议
            var bookmark = Panel(b, "bookmark", Red, FlatSmall, false).TopL(550, 46, 50, 60);
            var index = Panel(b, "index", Sky, FlatSmall, false).TopR(76, 46, 100, 54);
            index.SetSiblingIndex(cloth.GetSiblingIndex() + 1); bookmark.SetSiblingIndex(cloth.GetSiblingIndex() + 1);
            b.Find("title").SetAsLastSibling();
            var leaf = SubPanel(left, "day leaf").TopL(78, 52, 448, 270);
            // 12-13 (QW, owner feedback): 每日任务等高分行，数量移到进度条右侧，日记按行高排版。 建议
            Single(Label(leaf, $"第 {r.endedDay} 天", FsDisplay, WoodDark, true)).TopL(8, 10, 432, 78);
            DashedLine(leaf, -100, 392);
            KitImage(leaf, "orn_cloud", 138).LowL(72, 18, 138, 92);
            var sun = KitImage(leaf, "sun", 144); sun.TopL(150, 110, 144, 144);
            UiMotion.Bob(sun, 4, .6f);
            Single(Label(left, "辛苦啦，今天也过得很充实！", FsSub, WoodMid)).TopL(32, 334, 534, 50);
            // the party, asleep in a row
            var party = s.party.Select(s.Pet).Where(p => p != null).ToList();
            var turf = FrameArt("pet_turf_pad") ?? Resources.Load<Sprite>("UI/Frame/pet_turf_pad");   // 11-28 review: the painted pad is a resource outside the frame lookup.
            for (int i = 0; i < party.Count; i++)
            {
                // 12-12 (QT, precision round): Seat the day's party between the calendar and balance stamp. 建议
                // 12-13 (QX-U r3): Keep portraits and turf relative to the calendar leaf. 建议
                float x = 300 + (i - (party.Count - 1) / 2f) * 130;
                if (turf) KitGlyph(left, "turf", turf).Dock(0, 1, .5f, 1, x, -450, 168, 92);
                var a = Rect("pet", left).Place(new Vector2(0, 1), new Vector2(0.5f, 1), new Vector2(x, -393), new Vector2(138, 138)).gameObject.AddComponent<Image>();
                a.sprite = PetSprite(party[i]); a.preserveAspect = true; a.raycastTarget = false;
                UiMotion.Bob(a, 3, 0.4f, i * 0.3f);
            }
            // 12-12 (QT, precision round): Present the actual balance on a leaf-green stamp. 建议
            // 12-13 (QX-U r3): Keep the balance within the same leaf. 建议
            var cl = Panel(left, "clover", LeafTint, Capsule, false).TopL(60, 582, 478, 98);
            // 12-13 (QW, owner feedback): 四叶草本身带币缘，去掉第二层圆底。 建议
            Clover(cl, 72).TopL(13, 13, 72, 72);
            Label(cl, "四叶草余额", FsMin, WoodMid, true).TopL(100, 24, 156, 52);
            // 12-13 (QW, owner feedback): 每日任务等高分行，数量移到进度条右侧，日记按行高排版。 建议
            Single(Label(cl, s.clover.ToString(), FsHeading, WoodDark, true)).TopR(12, 14, 206, 68);

            // 12-13 (QX-U r3): The three summary chips and new-day key stay put while long entries scroll. 建议
            float width = right.rect.width;
            Chip(right, $"昨日出货 {coins}", LeafTint, 26*g, 7*g).TopL(3*g, 4*g, 26*g, 7*g);
            Chip(right, $"打工 {jobs} 份", Picked, 20*g, 7*g).TopL(30*g, 4*g, 20*g, 7*g);
            var present = Panel(right, "gift", RoseTint, Capsule, false).TopL(51*g, 4*g, width-54*g, 7*g);
            Single(Label(present, "礼物 " + giftText, FsMin, WoodDark, true)).rectTransform.Fill(6);
            var page = ScrollList(right, new Vector2(3*g, -13*g), new Vector2(width-6*g, right.rect.height-19*g-h), g);
            void Entry(string line, bool strong = false)
            {
                var row = Rect("line", page);
                KitImage(row, ReportIcon(line), 62).TopL(16, 16, 62, 62);
                var t = Label(row, line, FsSub, Ink, strong, TextAlignmentOptions.Left);
                float height = GridCeil(Mathf.Max(11*g, t.GetPreferredValues(line, width-18*g, 0).y*TextScale + 5*g));
                row.sizeDelta = new Vector2(0, height);
                t.Pad(11*g, 3*g, g, g);
                DashedLine(row, -height + 14, width-8*g);
            }
            if (!string.IsNullOrEmpty(receipt)) Entry(receipt, true);
            foreach (var line in r.lines) Entry(line);
            if (r.lines.Count == 0) Entry("平平静静的一天。");
            Button(right, $"开始第 {r.day} 天", Yellow, WoodDark, FsHeading, Close)
                .Dock(.5f, 0, .5f, 0, 0, 4*g, 46*g, h);
        }

        // ---------- the celebration card ----------
        RectTransform celebration;

        public void Celebrate(Sprite art, string title, string line)
        {
            if (celebration) Destroy(celebration.gameObject);
            celebration = Rect("celebration", transform).Fill();
            CloudSea(celebration, new Color(.85f, .91f, 1));
            var content = Rect("safe", celebration);
            FitSafe(content);
            var halo = Rect("rays", content).Dock(.5f, .56f, .5f, .5f, 0, 3 * GridStep, 84 * GridStep, 84 * GridStep);
            Panel(halo, "glow", Hex("FFF1C9", .88f), SoftBlob, false).rectTransform.Fill();
            var nest = DawnMist(halo, 880, -162);
            UiMotion.Bob(nest, 7, .6f);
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
