using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Lingmu.Game;
using Lingmu.Player;
using Lingmu.Rules;
using TMPro;
using UnityEngine;
// 12-12 (QR, review round 9): Conversation focus uses the UI dimmer and the existing close camera, with no post-processing volume. 建议
using UnityEngine.UI;
using static Lingmu.UI.UiKit;

namespace Lingmu.UI
{
    public partial class GameUI
    {
        string typedFor, selectedGift, subFor, questPage;
        // 12-13 (QU, review round 10): Keep the daily pulse local to one opening and reuse the resident list across page changes. 建议
        int pendingTalkGain;
        NpcIdle[] talkResidents;
        // 12-13 (QX-H, characters): Reuse the current interaction, without another allocating area scan.
        internal Spot CharacterPrompt => openPanel == null ? spot : null;

        // 12-12 (QR, review round 9): Keep the world sharp and place dialogue, map and their controls inside the same safe bounds. 建议
        RectTransform NewScreen()
        {
            RetireBox(); dim.color = new Color(.14f, .12f, .10f, .22f);
            box = Rect("screen", modalSafe).Fill(); return box;
        }
        void FillNpc(string npc)
        {
            // 12-12 (QR, review round 9): Preserve close framing without full-screen depth of field. 建议
            OrbitCamera.Close = true;
            var s = session.S; var n = GameData.Npcs[npc];
            bool first = poppedFor != openPanel; poppedFor = openPanel;
            // 12-12 (QT, precision round): Dim only when reading a request or choosing a gift. 建议
            var scr = NewScreen();
            if (npcTab != "talk") dim.color = Scrim;
            // 12-13 (QU, review round 10): Reserve the same left edge during errands so a covered pet never peeks out on a page switch. 建议
            // 12-13 (QW, owner feedback): 送礼时按面板左侧余宽收拢立绘，窄安全区也留出间隙。 建议
            float portraitW = 54 * GridStep;
            if (npcTab == "gift") portraitW = Mathf.Min(portraitW, scr.rect.width - GiftRight - GiftWidth - 6 * GridStep);
            var area = Rect("portrait area", scr).LowL(4 * GridStep, 0, portraitW, portraitW * 1.58f);
            var focus = area.gameObject.AddComponent<TalkFocus>();
            talkResidents ??= FindObjectsByType<NpcIdle>(FindObjectsSortMode.None);
            if (npcTab == "quest")
            {
                // 12-13 (QV, review round 11): Keep the portrait exclusion on subpages without taking over the camera.
                focus.Bind(session, talkResidents, null);
                QuestBox(scr, s, npc, n); subFor = npcTab; return;
            }
            // 12-13 (QU, review round 10): Anchor the painting and contact shadow to the protected rectangle. 建议
            var portrait = Kit6("npc_" + npc) ?? Resources.Load<Sprite>("UI/Portraits/npc_" + npc) ?? Resources.Load<Sprite>("Icons/Npcs/npc_" + npc);
            Panel(area, "contact", Hex("3E2F26", .24f), SoftBlob, false).LowL(0, 0, portraitW, 96);
            var art = KitGlyph(area, "portrait", portrait);
            art.rectTransform.Fill(); UiMotion.Bob(art, 3, .35f);
            if (npcTab == "talk")
            {
                // 12-13 (QW, owner feedback): 对话底纸让出场景高度，名牌、好感和正文分层排列。 建议
                // 12-13 (QW, owner feedback): 顶行专放说话人信息，正文和翻页星分开。 建议
                var note = Panel(scr, "note", Color.white, SpeechCard).LowR(6 * GridStep, 5 * GridStep, Mathf.Min(scr.rect.width - 64 * GridStep, 140 * GridStep), 30 * GridStep);
                if (first) UiMotion.PopIn(note);
                // 12-13 (QW, owner feedback): 对话底纸让出场景高度，名牌、好感和正文分层排列。 建议
                // 12-13 (QW, owner feedback): 姓名签锚在纸边，只向外露出上沿，底部与身份标签对齐。 建议
                var plate = Panel(note, "name", Color.white, NameTab, false).TopL(4 * GridStep, -12, 28 * GridStep, 82);
                // 12-13 (QV, review round 11): Include the raised nameplate in the protected dialogue area.
                focus.cardTop = plate;
                // 12-13 (QW, owner feedback): 云朵与姓名不共列，职业完全收进纸内。 建议
                KitImage(plate, "orn_cloud", 52).TopL(18, 15, 52, 48);
                Single(Label(plate, n.name, FsHeading, WoodDark, true)).Pad(78, 6, 18, 0);
                Chip(note, n.role, LeafTint, 192, 48).TopL(34 * GridStep, 22, 20 * GridStep, 48);
                int f = Town.FriendOf(s, npc), hearts = Town.Hearts(f);
                // 12-13 (QW, owner feedback): 对话底纸让出场景高度，名牌、好感和正文分层排列。 建议
                // 12-13 (QW, owner feedback): 好感标签与职业标签共用基线。 建议
                var row = Panel(note, "hearts", CreamDark, Capsule, false).TopL(56 * GridStep, 22, 43 * GridStep, 48);
                // 12-13 (QU, review round 10): Keep the maximum value on the same line as the pulsing heart. 建议
                // 12-13 (QW, owner feedback): 数值上下收在标签内。 建议
                Single(Label(row, $"好感 {f}/100", FsMin, Ink, true, TextAlignmentOptions.Right)).TopL(12, 2, 172, 44);
                for (int i = 0; i < 5; i++)
                {
                    // 12-13 (QU, review round 10): Centre the pulse on the heart receiving this point, including a newly completed heart. 建议
                    var h = KitImage(row, "heart", 40); h.Dock(0, .5f, .5f, .5f, 210 + i * 42, 0, 40, 40);
                    if (i >= hearts) h.color = new Color(.85f, .72f, .67f, .43f);
                    if (pendingTalkGain > 0 && i == Town.Hearts(f - 1) && row.gameObject.activeInHierarchy && canvas.isActiveAndEnabled)
                    {
                        focus.Pulse(h, pendingTalkGain);
                        pendingTalkGain = 0;
                    }
                }
                // 12-13 (QW, owner feedback): 对话底纸让出场景高度，名牌、好感和正文分层排列。 建议
                // 12-13 (QW, owner feedback): 把引号收进上方装饰行。 建议
                // 12-13 (QW, owner feedback): 引号与正文分行，保留足够字高。 建议
                Single(Label(note, "”", FsDisplay, Hex("BD986E"), true)).TopR(3 * GridStep, 12, 6 * GridStep, 7 * GridStep);
                Panel(note, "speaker rule", Rule, FlatSmall, false).Pad(44, 200, 44, 86);
                KitImage(note, "deco_rule_wave_dots", 200).LowL(62, 12, 200, 36);
                string line = talkNpc == npc ? talkLine : "";
                // 12-13 (QW, owner feedback): 对话底纸让出场景高度，名牌、好感和正文分层排列。 建议
                var text = Label(note, "「" + line + "」", FsBody, Ink, false, TextAlignmentOptions.TopLeft);
                // 12-13 (QW, owner feedback): 正文避开首行、下方装饰线与翻页星。 建议
                text.Pad(5 * GridStep, 5 * GridStep, 11 * GridStep, 10 * GridStep); text.lineSpacing = 18;
                text.enableAutoSizing = true; text.fontSizeMin = FsMin; text.fontSizeMax = FsBody * TextScale;
                if (first || typedFor != line) { typedFor = line; StartCoroutine(TypeOut(text)); }
                // 12-13 (QW, owner feedback): 对话底纸让出场景高度，名牌、好感和正文分层排列。 建议
                var skip = TapSurface(note);
                skip.onClick.AddListener(() => text.maxVisibleCharacters = int.MaxValue);
                var more = KitImage(note, "badge_star_gold", 62); more.LowR(32, 18, 62, 62); UiMotion.Bob(more, 4, .55f);
            }
            var errand = Errands.Today(s, npc);
            // 12-12 (QT, precision round): Preview today's actual request on the conversation screen without changing availability. 建议
            bool ready = Town.Offers(s, npc).Any() || Town.ActiveOf(s, npc).Any(q => Town.Missing(s, q.id).Count == 0)
                || errand != null && !errand.done && Inventory.CountOf(s.inventory, errand.item) >= errand.n;
            if (npcTab == "talk" && errand != null && !errand.done)
            {
                // 12-13 (QW, owner feedback): 对话底纸让出场景高度，名牌、好感和正文分层排列。 建议
                // 12-13 (QW, owner feedback): 使用折角委托纸，和对话框的纸色分层。 建议
                var slip = Panel(scr, "request slip", Color.white, RequestCard, false).Dock(.5f, 1, .5f, 1, 0, -10 * GridStep, 52 * GridStep, 15 * GridStep);
                // 12-13 (QV, review round 11): The optional request defines the upper edge of the stage.
                focus.request = slip;
                // 12-13 (QW, owner feedback): 物品槽随分类取色，图、标题和数量的基线对齐。 建议
                var token = Medal(slip, "sample", 104, TabColor(TabOf(errand.item))).TopL(20, 20, 104, 104);
                KitGlyph(token, "item", Icon(errand.item)).rectTransform.Fill(10);
                Label(slip, "委托", FsBody, WoodDark, true, TextAlignmentOptions.Left).TopL(146, 20, 242, 50);
                Single(Label(slip, $"{Name(errand.item)} ×{errand.n}", FsSub, Ink, false, TextAlignmentOptions.Left)).TopL(146, 74, 324, 46);
                KitGlyph(slip, "fold", Kit5("deco_corner_fold")).TopR(5, 4, 46, 46);
            }
            var acts = new List<(string key, string label)>
            {
                ("gift", $"送礼（剩 {Town.GiftsLeft(s, npc)} 次）"), ("quest", "委托")
            };
            if (n.shop) acts.Add(("shop", "杂货铺")); acts.Add(("bye", "再见"));
            // 12-13 (QW, owner feedback): 高密度屏按真实触区拉开相邻选项，上缘仍留在安全区。 建议
            float pitch = Mathf.Clamp(UiPress.TapSize(modalSafe), 16 * GridStep, 17 * GridStep);
            for (int i = 0; i < acts.Count; i++)
            {
                var (key, label) = acts[i]; bool on = npcTab == key;
                // 12-13 (QW, owner feedback): 普通分支使用浅纸卡片，深色只表示当前分支或按下。
                var bt = Button(scr, label, Cream, Ink, KeyType, () =>
                {
                    if (key == "bye") { Close(); return; }
                    if (key == "shop") { Open("shop"); return; }
                    npcTab = npcTab == key ? "talk" : key; selectedGift = null; questPage = null; Fill(openPanel);
                }, tab: true);

                // 12-13 (QW, owner feedback): 最后一张卡与对白的间隔固定。 建议
                bt.LowR(6 * GridStep, 40 * GridStep + (acts.Count - 1 - i) * pitch, 37 * GridStep, Target);
                // 12-13 (QV, review round 11): The first option reaches furthest towards the speaker.
                if (i == 0) focus.choices = (RectTransform)bt.transform;
                // 12-13 (QW, owner feedback): 去掉尾巴，图标左距为参考屏的 16 像素，文字按同一列起排。 建议
                var ico = KitImage(bt.transform, key switch { "gift" => "heart", "quest" => "hud_quest", "shop" => "hud_shop", _ => "act_door" }, 54);
                ico.Dock(0, .5f, 0, .5f, 2 * GridStep, 0, 54, 54);
                var caption = bt.GetComponentInChildren<TextMeshProUGUI>();
                caption.alignment = TextAlignmentOptions.Left;
                // 12-13 (QW, owner feedback): 给委托红点留独立空间。 建议
                caption.Pad(9 * GridStep, 0, key == "quest" ? 54 : 2 * GridStep, 0);
                var press = bt.GetComponent<UiPress>();
                press.Icon(ico); press.Choice(on);
                // 12-13 (QW, owner feedback): 对话底纸让出场景高度，名牌、好感和正文分层排列。 建议
                if (key == "quest" && ready) Badge(bt.transform, GridStep, GridStep);
            }
            if (npcTab == "gift") GiftBox(scr, s, npc, n);
            // 12-13 (QV, review round 11): All safe-area anchors exist before the first projection.
            focus.Bind(session, talkResidents, npcTab == "talk" ? npc : null);
            subFor = npcTab;
        }
        // 12-12 (QT, precision round): Option text now uses the shared Ivory ink. Preserve the original typewriter timing. 建议
        IEnumerator TypeOut(TextMeshProUGUI t)
        {
            t.maxVisibleCharacters = 0; t.ForceMeshUpdate();
            int total = t.textInfo.characterCount;
            for (float k = 0; t && t.isActiveAndEnabled && t.maxVisibleCharacters < total; k += Time.unscaledDeltaTime)
            { t.maxVisibleCharacters = Mathf.Max(t.maxVisibleCharacters, Mathf.FloorToInt(k * 32)); yield return null; }
        }
        // 12-13 (QW, owner feedback): 送礼面板和立绘共用右侧预留宽度。 建议
        const float GiftRight = 46 * GridStep, GiftWidth = 95 * GridStep;
        RectTransform SubBox(RectTransform scr, string title)
        {
            // 12-12 (QT, precision round): Center the gift page in the gap between character and choices. 建议
            // 12-13 (QW, owner feedback): 送礼与委托使用一致的外边距，奖励和提交操作分区。 建议
            var r = Panel(scr, "sub", Color.white, PanelFrame).Dock(1, .5f, 1, .5f, -GiftRight, 2 * GridStep, GiftWidth, 73 * GridStep);
            if (subFor != npcTab) UiMotion.PopIn(r);
            Ribbon(r, title, "heart", 640, false);
            CloseButton(r, () => { npcTab = "talk"; Fill(openPanel); }, Target).TopR(8, 0, Target, Target);
            return r;
        }
        void GiftBox(RectTransform scr, GameState s, string npc, NpcDef n)
        {
            var bx = SubBox(scr, $"送{n.name}一件礼物");
            // 12-12 (QT, precision round): Group the preference stickers above the gift scroll. 建议
            // 12-13 (QW, owner feedback): 送礼与委托使用一致的外边距，奖励和提交操作分区。 建议
            Panel(bx, "preferences", CreamDark, Capsule, false).TopL(3 * GridStep, 10 * GridStep, 89 * GridStep, 7 * GridStep);
            float x = 40;
            void Likes(string word, Color c, IEnumerable<string> ids)
            {
                Chip(bx, word, c, 90, 38).TopL(x, 102, 90, 38); x += 100;
                foreach (var id in ids)
                {
                    var mini = Panel(bx, "like slot", Color.white, SlotFilled, false).TopL(x, 96, 50, 50);
                    KitGlyph(mini, "like", Icon(id)).rectTransform.Fill(6);
                    x += 56;
                }
                x += 15;
            }
            Likes("最爱", Hex("f2c8ca"), n.loves); Likes("喜欢", Picked, n.likes);
            bool today = s.town?.giftDay != null && s.town.giftDay.TryGetValue(npc, out var day) && day == s.day;
            bool can = !today && Town.GiftsLeft(s, npc) > 0;
            // 12-13 (QX-S, save/flow): Hide bound rewards and clear a stale selection before enabling the gift button.
            var items = s.inventory.Where(st => Town.Giftable(st.id)).ToList();
            if (!items.Any(st => st.id == selectedGift)) selectedGift = null;
            // 12-12 (QR, review round 9): Keep the gift list below the close hit area and show two full thumb rows. 建议
            // 12-13 (QW, owner feedback): 送礼与委托使用一致的外边距，奖励和提交操作分区。 建议
            var grid = SlotGrid(bx, "gift", new Vector2(4 * GridStep, -19 * GridStep), new Vector2(87 * GridStep, 35 * GridStep), Vector2.one * (16 * GridStep), GridStep, 5);
            foreach (var st in items)
            {
                var id = st.id; string taste = Town.GiftTaste(npc, id);
                var cell = Slot(grid, id, st.count, id == selectedGift, () => { selectedGift = id; Fill(openPanel); });
                // 12-12 (QT, precision round): Mark favourites independently of the selected check. 建议
                if (taste == "love")
                {
                    Chip(cell, "最爱", RoseTint, 84, 38).TopL(10, 4, 84, 38);
                    // 12-13 (QW, owner feedback): 送礼偏好角标收进物品格。 建议
                    KitImage(cell, "heart", 34).TopL(3, 30, 34, 34);
                }
                else if (taste == "like") Chip(cell, "喜欢", Picked, 78, 38).TopL(4, 4, 78, 38);
            }
            if (items.Count == 0) Hint(bx, "背包里没有能送的东西", Vector2.one * .5f, Vector2.zero, new Vector2(640, 60));
            string status = !can ? (today ? "今天已经送过了，明天再来吧" : "这周已经送了 2 次") : selectedGift == null ? "选一件礼物" : GiftLine(npc, selectedGift);
            // 12-12 (QR, review round 9): Allow a two-line gift explanation at the larger text setting. 建议
            // 12-13 (QW, owner feedback): 送礼与委托使用一致的外边距，奖励和提交操作分区。 建议
            Label(bx, status, FsSub, Ink, false, TextAlignmentOptions.Left).LowL(4 * GridStep, 3 * GridStep, 55 * GridStep, Target);

            // 12-13 (QW, owner feedback): 送礼与委托使用一致的外边距，奖励和提交操作分区。 建议
            var give = Button(bx, "送给" + n.name, Yellow, Ink, FsHeading, () =>
            {
                if (selectedGift == null) return;
                // 12-13 (QX-S, save/flow): Include the actual item, capped gain and daily credits on the same receipt.
                var item = selectedGift;
                int before = Town.FriendOf(s, npc);
                var r = Town.Gift(s, npc, item);
                if (r.ok) GameAudio.Play(r.taste == "love" || r.taste == "like" ? "happy" : "pick");
                string mood = r.taste == "love" ? "非常开心！" : r.taste == "like" ? "很高兴" : r.taste == "dislike" ? "不太喜欢……" : "收下了";
                selectedGift = null;
                session.AfterAction(r.ok ? ResidentReceipt(s, npc, before, $"送出{Name(item)}，{n.name}{mood}") :
                    r.reason == "gifted" ? "今天已经送过了" : r.reason == "week" ? "这周已经送了 2 次" : "这件物品不能送");
                if (r.ok && r.gain > 0 && toasts.Count > 0) Lingmu.World.GameplayFx.Celebrate(toasts[toasts.Count - 1].r);
            });
            // 12-12 (QT, precision round): Keep a full thumb target and space for long names. 建议
            // 12-13 (QW, owner feedback): 送礼与委托使用一致的外边距，奖励和提交操作分区。 建议
            give.LowR(4 * GridStep, 3 * GridStep, 30 * GridStep, Target); give.interactable = can && selectedGift != null;
        }
        static string GiftLine(string npc, string id) => $"送出{Name(id)}：" + (Town.GiftTaste(npc, id) switch
        { "love" => "最喜欢！好感 +10", "like" => "喜欢，好感 +5", "dislike" => "不太喜欢，好感 −3", _ => "好感 +2" });

        void QuestBox(RectTransform scr, GameState s, string npc, NpcDef n)
        {
            // 12-13 (QW, owner feedback): 送礼与委托使用一致的外边距，奖励和提交操作分区。 建议
            var bx = Framed(scr, "errand panel").Middle(0, 0, 110 * GridStep, 67 * GridStep);
            if (subFor != npcTab) UiMotion.PopIn(bx);
            // 12-12 (QT, precision round): Pin the resident and folded note to a single commission page. 建议
            var portrait = Kit6("npc_" + npc) ?? Resources.Load<Sprite>("Icons/Npcs/npc_" + npc) ?? Resources.Load<Sprite>("UI/Portraits/npc_" + npc);
            var heading = Ribbon(bx, $"{n.name}的委托", "hud_quest", 580, false);
            if (portrait) heading.Find("emblem/icon").GetComponent<Image>().sprite = portrait;
            CloseButton(bx, () => { npcTab = "talk"; Fill(openPanel); }, Target).TopR(12, 2, Target, Target);

            var pages = new List<string>();
            var today = Errands.Today(s, npc);
            if (today != null) pages.Add("daily");
            pages.AddRange(Town.ActiveOf(s, npc).Select(q => q.id));
            pages.AddRange(Town.Offers(s, npc).Select(q => q.id));
            var locked = Town.HeartLocked(s, npc);
            if (locked != null) pages.Add("locked");
            int index = Mathf.Max(0, pages.IndexOf(questPage));
            // 12-12 (QT, precision round): The request paper owns the fold and blank states as well as active tasks. 建议
            // 12-13 (QW, owner feedback): 送礼与委托使用一致的外边距，奖励和提交操作分区。 建议
            // 12-13 (QW, owner feedback): 委托页沿用暖色任务纸。 建议
            var card = Panel(bx, "current task", Color.white, RequestCard, false).TopL(4 * GridStep, 12 * GridStep, 102 * GridStep, 37 * GridStep);
            KitGlyph(card, "fold", Kit5("deco_corner_fold")).TopR(4, 4, 46, 46);
            questPage = pages.Count > 0 ? pages[index] : null;
            if (questPage == "daily") ErrandCard(card, s, npc, n);
            else if (questPage == "locked")
                Hint(card, $"好感达到 {locked.hearts} 颗心后，{n.name}会有新的委托", Vector2.one * .5f, Vector2.zero, new Vector2(850, 80));
            else if (questPage != null) QuestCard(card, s, GameData.Quest(questPage), Town.QuestState(s, questPage) == "active", n);
            else Hint(card, "今天没有委托", Vector2.one * .5f, Vector2.zero, new Vector2(800, 60));

            // 12-12 (QT, precision round): Keep all pager keys above the minimum hit size. 建议
            Button(bx, "送礼", CreamDark, Ink, FsSub, () => { npcTab = "gift"; Fill(openPanel); }).LowL(34, 34, 166, Target);
            if (pages.Count < 2) return;
            void Turn(int delta) { questPage = pages[index + delta]; Fill(openPanel); }
            var prev = Button(bx, "上一张", CreamDark, Ink, FsSub, () => Turn(-1));
            prev.LowR(374, 34, 168, Target); prev.interactable = index > 0;
            Label(bx, $"{index + 1} / {pages.Count}", FsSub, WoodDark, true).LowR(216, 42, 146, Target - 16);
            var next = Button(bx, "下一张", CreamDark, Ink, FsSub, () => Turn(1));
            next.LowR(34, 34, 168, Target); next.interactable = index + 1 < pages.Count;
        }

        // 11-29 (WP-2A): the resident's small request of the day, on top of the story quests; new every morning.
        // 12-04: the lines and measure words come from Resources/Data/town_lines.json (Rules/TownLines)
        string ErrandAsk(string npc, Errands.Errand e) =>
            TownLines.Fill(TownLines.Pick(session.S, $"errands.{npc}.ask", "今天想要 {n}{unit}{item}。", npc.Length), e.item, e.n);
        // 12-12 (QT, precision round): Use a single dotted divider and a separate green reward strip on both kinds of commission. 建议
        static void RewardSlip(RectTransform c, string text)
        {
            // 12-13 (QW, owner feedback): 送礼与委托使用一致的外边距，奖励和提交操作分区。 建议
            KitGlyph(c, "reward rule", Kit5("deco_rule_dots")).TopL(3 * GridStep, 23 * GridStep, 65 * GridStep, 3 * GridStep);
            var strip = Panel(c, "reward strip", LeafTint, FlatSmall, false).LowL(2 * GridStep, 2 * GridStep, 98 * GridStep, 9 * GridStep);
            KitImage(strip, "clover", 56).TopL(12, 16, 56, 56);
            KitImage(strip, "heart", 44).TopR(14, 22, 44, 44);
            var caption = Label(strip, text, FsSub, GrassDark, true, TextAlignmentOptions.Left);
            caption.Pad(80, 2, 66, 2); caption.enableAutoSizing = true;
            // 12-13 (QW, owner feedback): 奖励条随大字设置缩放。
            caption.fontSizeMin = FsMin; caption.fontSizeMax = FsSub * TextScale;
        }

        void ErrandCard(RectTransform list, GameState s, string npc, NpcDef n)
        {
            var e = Errands.Today(s, npc);
            if (e == null) return;
            // 12-13 (QX-S, save/flow): Count only items that can actually be handed in.
            int have = GameData.Item(e.item)?.unique == true ? 0 : Inventory.CountOf(s.inventory, e.item);
            // 12-12 (QT, precision round): Raise the requested item inside a sky seal above its progress. 建议
            var c = Rect("errand " + npc, list).Fill();
            // 12-13 (QW, owner feedback): 委托样品色随类别走，避免穿到说明行。 建议
            var token = Medal(c, "sample", 68, TabColor(TabOf(e.item))).TopL(26, 14, 68, 68);
            KitGlyph(token, "request", Icon(e.item)).rectTransform.Fill(7);
            Single(Label(c, $"{Name(e.item)} ×{e.n}", FsBody, WoodDark, true, TextAlignmentOptions.Left)).TopL(112, 14, 570, 64);
            // 12-13 (QW, owner feedback): 送礼与委托使用一致的外边距，奖励和提交操作分区。 建议
            Label(c, e.done ? TownLines.Pick(s, $"errands.{npc}.done", "谢谢你！明天还会有新的小委托。", npc.Length) : ErrandAsk(npc, e),
                FsSub, Ink, false, TextAlignmentOptions.Left).TopL(4 * GridStep, 9 * GridStep, 68 * GridStep, 9 * GridStep);
            // 12-12 (QT, precision round): Keep the count clear of the sprout divider. 建议
            // 12-13 (QW, owner feedback): 送礼与委托使用一致的外边距，奖励和提交操作分区。 建议
            Label(c, e.done ? "今日已交付" : $"背包里有 {have} 件", FsSub, Ink, true, TextAlignmentOptions.Left).TopL(4 * GridStep, 18 * GridStep, 60 * GridStep, 5 * GridStep);
            string status = e.done ? "已完成" : have >= e.n ? "可以交付" : $"还差 {e.n - have} 件";
            // 12-12 (QT, precision round): Stack amount and delivery tightly over the reward. 建议
            Chip(c, status, e.done || have >= e.n ? Hex("dae9cd") : Hex("f6ddd3"), 202, 48).TopR(34, 44, 202, 48);
            RewardSlip(c, $"奖励　四叶草 +{e.clover}　好感 +{e.friend}");
            // 12-13 (QW, owner feedback): 送礼与委托使用一致的外边距，奖励和提交操作分区。 建议
            var bt = Button(c, e.done ? "明天再来" : "交付", e.done ? CreamDark : Yellow, Ink, FsHeading, () =>
            {
                // 12-13 (QX-S, save/flow): Keep thanks in the dialogue. Save after including the actual hand-in and daily rewards.
                int before = Town.FriendOf(s, npc);
                var r = Errands.Fulfil(s, npc);
                // 12-13 (QX-H, characters, merged with QX-S): A successful daily hand-in also cues the hero's smile.
                if (r.ok) { if (mover) mover.HandedIn(); GameAudio.Play("quest"); talkLine = TownLines.Pick(s, $"errands.{npc}.thanks", "太好了，帮大忙了！", npc.Length); }
                session.AfterAction(r.ok ? ResidentReceipt(s, npc, before, $"交付{Name(e.item)} ×{e.n}，四叶草 +{r.errand.clover}") :
                    r.reason == "done" ? "今天的小委托已经完成啦" : "东西还不够");
                if (r.ok) session.Save();
                if (r.ok && toasts.Count > 0) Lingmu.World.GameplayFx.Celebrate(toasts[toasts.Count - 1].r);
            });
            // 12-12 (QT, precision round): Align the request action with the story action. 建议
            // 12-13 (QW, owner feedback): 送礼与委托使用一致的外边距，奖励和提交操作分区。 建议
            bt.Dock(1, .5f, 1, .5f, -3 * GridStep, 2 * GridStep, 22 * GridStep, Target); bt.interactable = !e.done && have >= e.n;
        }
        void QuestCard(RectTransform list, GameState s, QuestDef q, bool active, NpcDef n)
        {
            // 12-12 (QT, precision round): Use the existing milk sheet instead of covering the fold. 建议
            var c = Rect("quest " + q.id, list).Fill();
            // 12-12 (QR, review round 9): Align the story request with the daily card and leave two full lines for long requests. 建议
            KitImage(c, active ? "quest_mark" : "sparkle", 44).TopL(32, 20, 44, 44);
            Single(Label(c, (active ? "进行中 · " : "新委托 · ") + q.title, FsBody, WoodDark, true, TextAlignmentOptions.Left)).TopL(88, 16, 608, 52);
            // 12-13 (QW, owner feedback): 送礼与委托使用一致的外边距，奖励和提交操作分区。 建议
            Label(c, q.ask, FsMin, Ink, false, TextAlignmentOptions.Left).TopL(4 * GridStep, 7.5f * GridStep, 68 * GridStep, 10 * GridStep);
            float x = 36;
            foreach (var kv in q.need)
            {
                if (kv.Key == "party")
                {
                    string sp = (string)kv.Value;
                    // 12-12 (QR, review round 9): Keep the companion requirement below the request. 建议
                    // 12-12 (QT, precision round): Match the party portrait on companion requirements while retaining the species icon fallback. 建议
                    // 12-13 (QW, owner feedback): 委托同行伙伴显示完整轮廓。 建议
                    KitGlyph(c, "pet", Portrait(sp) ?? Resources.Load<Sprite>("Icons/Pets/pet_" + sp)).TopL(x, 174, 48, 48);
                    Label(c, "带上" + GameData.Species(sp).name, FsMin, s.party.Any(u => s.Pet(u)?.species == sp) ? Ink : WoodMid,
                        true, TextAlignmentOptions.Left).TopL(x + 52, 177, 192, 42);
                    x += 248;
                }
                else
                {
                    // 12-13 (QX-S, save/flow): Match the protected-item check in Town.Missing.
                    int need = (int)kv.Value, have = GameData.Item(kv.Key)?.unique == true ? 0 : Inventory.CountOf(s.inventory, kv.Key);
                    // 12-12 (QR, review round 9): Align resource progress with the companion requirement. 建议
                    KitGlyph(c, "need", Icon(kv.Key)).TopL(x, 174, 48, 48);
                    Label(c, $"{have}/{need}", FsMin, have >= need ? Ink : WoodMid, true, TextAlignmentOptions.Left).TopL(x + 52, 177, 96, 42);
                    x += 148;
                }
            }
            // 12-13 (QX-S, save/flow): Keep the pre-delivery item list consistent with the actual hand-in receipt.
            RewardSlip(c, "奖励　" + QuestRewards(q.reward, true));
            string id = q.id; var missing = Town.Missing(s, id); bool ready = !active || missing.Count == 0;
            if (active && missing.Count > 0)
            {
                var m = missing[0];
                string reason = m.party != null ? "需要" + GameData.Species(m.party).name : $"{Name(m.id)}还差 {m.need - m.have}";
                // 12-12 (QR, review round 9): Use a pastel shortage tag directly above the disabled action. 建议
                // 12-12 (QT, precision round): Leave room for the accept button. 建议
                Chip(c, reason, Hex("f6ddd3"), 250, 48).TopR(10, 44, 250, 48);
            }
            // 12-12 (QT, precision round): Keep one large action for an available story. 建议
            // 12-13 (QW, owner feedback): 送礼与委托使用一致的外边距，奖励和提交操作分区。 建议
            var bt = Button(c, active ? "交委托" : "接受", active ? Yellow : Grass, active ? Ink : Color.white, FsHeading, () =>
            {
                // 12-13 (QX-S, save/flow): The preview shows nominal friendship. The receipt uses the real delta and item or recipe unlocks.
                if (!active) { Town.Accept(s, id); talkLine = q.ask; session.AfterAction(); return; }
                // 12-13 (Claude, batch 10 merge): QuestCard is its own method here, so take the resident from the quest.
                int before = Town.FriendOf(s, q.npc);
                var r = Town.Complete(s, id);
                if (!r.ok) { session.AfterAction(r.reason == "full" ? "背包满了" : "东西还不够"); return; }
                // 12-13 (QX-H, characters, merged with QX-S): A completed story request uses the same expression as a daily hand-in.
                if (mover) mover.HandedIn();
                GameAudio.Play("quest"); talkLine = q.thanks;
                // 12-13 (QX-S, save/flow): Show the actual returned reward and apply the friendship cap only once.
                session.AfterAction(ResidentReceipt(s, q.npc, before, $"完成「{q.title}」 " + QuestRewards(r.reward, false)));
                session.Save();
                if (toasts.Count > 0) Lingmu.World.GameplayFx.Celebrate(toasts[toasts.Count - 1].r);
            });
            // 12-12 (QT, precision round): Match the daily request target. 建议
            // 12-13 (QW, owner feedback): 送礼与委托使用一致的外边距，奖励和提交操作分区。 建议
            bt.Dock(1, .5f, 1, .5f, -3 * GridStep, 2 * GridStep, 22 * GridStep, Target); bt.interactable = ready;
        }
    }

    // 12-13 (QU, review round 10): Check the camera, safe area and foot shadows after their Updates and before coroutine captures. 建议
    [DefaultExecutionOrder(190)]
    internal sealed class TalkFocus : MonoBehaviour
    {
        // 12-13 (QV, review round 11): Keep identity with each group so the portrait mask cannot hide the speaker.
        readonly List<(Transform root, Renderer[] parts)> actors = new List<(Transform, Renderer[])>();
        readonly HashSet<Renderer[]> hidden = new HashSet<Renderer[]>();
        // 12-13 (QV, review round 11): Keep the camera, hero visual and instance tints local to this conversation.
        internal RectTransform cardTop, request, choices;
        static readonly int BaseTint = Shader.PropertyToID("_BaseColor");
        readonly List<(Renderer part, MaterialPropertyBlock original)> tints = new List<(Renderer, MaterialPropertyBlock)>();
        readonly List<UnityEngine.Rect> occupied = new List<UnityEngine.Rect>();
        // 12-13 (QX-H, characters): Keep gaze on the staged speaker even if another prompt is closer.
        PlayerMover listener;
        Transform speaker, hero, model, shadow;
        Vector3 modelHome, shadowHome, eye, framedEye, aside;
        Quaternion modelTurn, view, angle;
        float side, separation;
        bool framed;
        readonly Vector3[] corners = new Vector3[4];
        Camera cam;
        Image heart;
        TextMeshProUGUI amount;
        Color rest;
        float started;

        // 12-13 (QV, review round 11): Match TownArea's resident key. The two principals reserve their silhouettes before bystanders.
        internal void Bind(GameSession session, NpcIdle[] residents, string npc)
        {
            cam = Camera.main;
            hero = session.player;
            if (npc != null && cam && hero)
            {
                string suffix = "_" + npc;
                foreach (var resident in residents)
                    if (resident && resident.gameObject.scene == gameObject.scene && resident.name.EndsWith(suffix, System.StringComparison.Ordinal))
                    { speaker = resident.transform; break; }
            }
            if (speaker && hero.TryGetComponent(out PlayerMover mover) && mover.model)
            {
                // 12-13 (QX-H, characters): The lifetime of this visible conversation owns the gaze target.
                listener = mover; listener.Speaker = speaker;
                model = mover.model; modelHome = model.localPosition; modelTurn = model.localRotation;
                shadow = hero.Find("contact shadow");
                if (shadow) shadowHome = shadow.localPosition;
                // 12-13 (QV, review round 11): Keep the camera on the approach side of the pair and give the speaker a three-quarter view. 建议
                var delta = Vector3.ProjectOnPlane(speaker.position - hero.position, Vector3.up);
                var line = delta == Vector3.zero ? mover.Facing : delta.normalized;
                separation = Mathf.Clamp(delta.magnitude, 1.12f, 1.6f);
                aside = hero.InverseTransformVector(delta - line * separation);
                var across = Vector3.Cross(line, Vector3.up);
                side = Mathf.Sign(Vector3.Dot(across, cam.transform.forward));
                angle = Quaternion.LookRotation((across * side + line * .55f).normalized + Vector3.down * .22f);
                model.rotation = Quaternion.FromToRotation(mover.Facing, line) * model.rotation;
            }
            // 12-13 (QV, review round 11): Only the visible character skins get the quieter background tint.
            var paint = new MaterialPropertyBlock();
            void Track(Transform actor)
            {
                if (!actor || actor.gameObject.scene != gameObject.scene) return;
                var parts = actor.GetComponentsInChildren<Renderer>(true)
                    .Where(r => !r.forceRenderingOff && !r.GetComponentInParent<WorldTag>(true)).ToArray();
                if (parts.Length > 0) actors.Add((actor, parts));
                if (!speaker || actor == speaker) return;
                foreach (var r in parts)
                {
                    if (!(r is MeshRenderer or SkinnedMeshRenderer) || r.name == "contact shadow") continue;
                    var mat = r.sharedMaterial;
                    if (!mat || !mat.HasProperty(BaseTint)) continue;
                    // 12-13 (QV, review round 11): Retain alpha and existing overrides, dim RGB by 20% without cloning the material. 建议
                    var original = new MaterialPropertyBlock();
                    r.GetPropertyBlock(original); r.GetPropertyBlock(paint);
                    var tint = paint.HasColor(BaseTint) ? paint.GetColor(BaseTint) : mat.GetColor(BaseTint);
                    paint.SetColor(BaseTint, tint * new Color(.8f, .8f, .8f, 1));
                    r.SetPropertyBlock(paint);
                    tints.Add((r, original.isEmpty ? null : original));
                }
            }
            // 12-13 (QV, review round 11): The speaker has first priority even when a resident was closer to the camera.
            Track(speaker);
            Track(hero);
            foreach (var resident in residents) if (resident && resident.transform != speaker) Track(resident.transform);
            if (session.Area)
            {
                foreach (var pet in session.Area.GetComponentsInChildren<CompanionActor>()) Track(pet.transform);
                if (session.Area is TownArea) Track(session.Area.transform.Find("守灯伙伴"));
            }
            Update();
        }

        // 12-13 (QU, review round 10): Show the exact gain by the hearts without taking the errand's space or covering a gift message. 建议
        internal void Pulse(Image target, int gain)
        {
            // 12-13 (QW, owner feedback): 对话的好感动画按游戏时间开始。 建议
            heart = target; rest = heart.color; started = Time.time;
            amount = Single(Label(heart.transform.parent, $"+{gain}", FsSub, Hex("944330"), true));
            amount.Dock(1, .5f, 0, .5f, 6, 0, 64, 50);
            AnimateHeart();
        }

        // 12-13 (QU, review round 10): One short beat even while the clock is paused, then return to the earned heart count. 建议
        void AnimateHeart()
        {
            // 12-13 (QW, owner feedback): 慢速抓帧保留好感反馈。 建议
            float t = Time.time - started;
            float beat = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / .64f));
            heart.rectTransform.localScale = Vector3.one * (1 + .16f * beat);
            heart.color = Color.Lerp(rest, Color.white, beat);
            amount.alpha = Mathf.Clamp01((1.2f - t) / .3f);
            if (t < 1.2f) return;
            heart.rectTransform.localScale = Vector3.one; heart.color = rest; heart = null;
            Destroy(amount.gameObject);
        }

        // 12-13 (QV, review round 11): Read the scaled overlay in physical pixels, including asymmetric safe insets.
        UnityEngine.Rect ScreenBox(RectTransform r)
        {
            r.GetWorldCorners(corners);
            return UnityEngine.Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
        }

        // 12-13 (QV, review round 11): Move only the disabled mover's art and foot decal. Leave both gameplay roots on their tiles. 建议
        void FramePair(UnityEngine.Rect stage)
        {
            model.localPosition = new Vector3(modelHome.x + aside.x, model.localPosition.y, modelHome.z + aside.z);
            if (shadow) shadow.localPosition = new Vector3(shadowHome.x + aside.x, shadow.localPosition.y, shadowHome.z + aside.z);

            // 12-13 (QV, review round 11): Fit both heads in the opening between portrait, request, options and raised name. 建议
            var lens = cam.transform;
            if (!framed || lens.position != framedEye) { eye = lens.position; view = lens.rotation; }
            // 12-13 (QV, review round 11): Allow extra width for the nearer cap at the edge of a 4:3 safe area. 建议
            float scale = Mathf.Min(cam.pixelHeight * .25f, Mathf.Min(stage.width / 3.2f, stage.height / 1.6f));
            float depth = cam.pixelHeight * cam.projectionMatrix.m11 * .5f / scale;
            var target = stage.center + Vector2.right * (side * separation * scale * .45f);
            var face = speaker.position + Vector3.up * (GameSession.HeroHeight * .72f);
            lens.rotation = angle;
            framedEye = lens.position + (face - cam.ScreenToWorldPoint(new Vector3(target.x, target.y, depth)));
            lens.position = framedEye;
            framed = true;
        }

        // 12-13 (QV, review round 11): Reserve the full projected silhouette. A mesh behind the camera never occupies the opposite side. 建议
        bool Silhouette(Renderer[] parts, out UnityEngine.Rect rect)
        {
            Bounds body = default;
            bool any = false;
            foreach (var r in parts)
            {
                // 12-13 (QV, review round 11): Include the shadow footprint in the crop, without reading names per frame.
                if (!r || !r.enabled || !r.gameObject.activeInHierarchy ||
                    !(r is MeshRenderer or SkinnedMeshRenderer or SpriteRenderer)) continue;
                if (any) body.Encapsulate(r.bounds); else { body = r.bounds; any = true; }
            }
            rect = default;
            if (!any) return false;
            Vector3 lo = body.min, hi = body.max;
            bool visible = false;
            for (int i = 0; i < 8; i++)
            {
                var p = cam.WorldToScreenPoint(new Vector3((i & 1) == 0 ? lo.x : hi.x,
                    (i & 2) == 0 ? lo.y : hi.y, (i & 4) == 0 ? lo.z : hi.z));
                if (p.z < cam.nearClipPlane) continue;
                if (!visible) { rect = new UnityEngine.Rect(p, Vector2.zero); visible = true; }
                else { rect.min = Vector2.Min(rect.min, p); rect.max = Vector2.Max(rect.max, p); }
            }
            return visible && rect.Overlaps(cam.pixelRect);
        }

        // 12-13 (QV, review round 11): Resolve the pair before reserving space for others. Retire an entire obstructing actor including shadows.
        void Update()
        {
            if (heart) AnimateHeart();
            if (!cam || !OrbitCamera.Close) { RestoreActors(); return; }
            var portrait = ScreenBox((RectTransform)transform);
            var screen = ScreenBox((RectTransform)transform.parent);
            if (model && speaker && hero && choices && cardTop)
            {
                var stage = UnityEngine.Rect.MinMaxRect(portrait.xMax, ScreenBox(cardTop).yMax, ScreenBox(choices).xMin,
                    request ? ScreenBox(request).yMin : screen.yMax);
                if (stage.width > 0 && stage.height > 0) FramePair(stage);
            }
            occupied.Clear();
            foreach (var actor in actors)
            {
                var parts = actor.parts;
                bool covered = false;
                if (Silhouette(parts, out var bounds))
                {
                    bool principal = framed && (actor.root == speaker || actor.root == hero);
                    if (!principal)
                    {
                        covered = bounds.Overlaps(portrait);
                        foreach (var reserved in occupied)
                            if (bounds.Overlaps(reserved)) { covered = true; break; }
                    }
                    if (!covered && framed) occupied.Add(bounds);
                }
                if (covered ? hidden.Add(parts) : hidden.Remove(parts))
                    foreach (var r in parts) if (r) r.forceRenderingOff = covered;
            }
        }

        // 12-13 (QV, review round 11): Release only this page's changes, including on a synchronous gift, shop or quest switch.
        void OnDisable() => RestoreActors();
        void RestoreActors()
        {
            // 12-13 (QX-H, characters): Release the speaker on a page change or close, including interrupted talks.
            if (listener && listener.Speaker == speaker) listener.Speaker = null;
            listener = null;
            if (framed && cam && cam.transform.position == framedEye) cam.transform.SetPositionAndRotation(eye, view);
            framed = false;
            if (model) { model.localPosition = modelHome; model.localRotation = modelTurn; model = null; }
            if (shadow) { shadow.localPosition = shadowHome; shadow = null; }
            foreach (var (part, original) in tints) if (part) part.SetPropertyBlock(original);
            tints.Clear();
            foreach (var parts in hidden)
                foreach (var r in parts) if (r) r.forceRenderingOff = false;
            hidden.Clear();
        }
    }
}
