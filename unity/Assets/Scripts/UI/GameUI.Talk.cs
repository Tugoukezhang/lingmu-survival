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
        // 12-23 (Claude, owner: faces and UI first): The resident stands in the scene, close enough to read the face. The painted bust beside
        // the same person in the round is gone, the sheet is slim, and the choices are as light as the rest of the game. 建议
        const float TalkSheet = 22 * GridStep, ChoiceWidth = 36 * GridStep, ChoiceHeight = 10 * GridStep;
        string giftReply;
        void FillNpc(string npc)
        {
            // 12-12 (QR, review round 9): Preserve close framing without full-screen depth of field. 建议
            OrbitCamera.Close = true;
            var s = session.S; var n = GameData.Npcs[npc];
            bool first = poppedFor != openPanel; poppedFor = openPanel;
            var scr = NewScreen();
            // A request is read on a sheet of its own. The other two pages are played in the scene.
            dim.color = npcTab != "quest" ? new Color(.14f, .12f, .10f, .05f) : haze.Show() ? Color.clear : Scrim;
            var focus = Rect("stage", scr).LowL(0, 0, 1, 1).gameObject.AddComponent<TalkFocus>();
            if (talkResidents == null || talkResidents.Length == 0 || System.Array.Exists(talkResidents, r => !r)) talkResidents = FindObjectsByType<NpcIdle>(FindObjectsSortMode.None);
            if (npcTab == "quest")
            {
                // 12-13 (QV, review round 11): Keep the portrait exclusion on subpages without taking over the camera.
                focus.Bind(session, talkResidents, null);
                QuestBox(scr, s, npc, n); subFor = npcTab; return;
            }
            string spoken = null;
            if (npcTab == "talk")
            {
                var note = Panel(scr, "note", Color.white, SpeechCard)
                    .Dock(.5f, 0, .5f, 0, 0, 4 * GridStep, Mathf.Min(scr.rect.width - 10 * GridStep, 132 * GridStep), TalkSheet);
                if (first) UiMotion.PopIn(note);
                // 12-13 (QW, owner feedback): 姓名签锚在纸边，只向外露出上沿。 建议
                float tab = 7 * GridStep + n.name.Length * FsHeading * TextScale;
                var plate = Panel(note, "name", Color.white, NameTab, false).TopL(4 * GridStep, -3.6f * GridStep, tab, 7 * GridStep);
                // 12-13 (QV, review round 11): Include the raised nameplate in the protected dialogue area.
                focus.cardTop = plate;
                Single(Label(plate, n.name, FsHeading, WoodDark, true)).Pad(1.5f * GridStep, .4f * GridStep, 1.5f * GridStep, 0);
                Single(Label(note, n.role, FsMin, Muted, true, TextAlignmentOptions.Left)).TopL(6 * GridStep + tab, GridStep, 30 * GridStep, 4 * GridStep);
                int f = Town.FriendOf(s, npc), hearts = Town.Hearts(f);
                var row = Rect("hearts", note).TopR(4 * GridStep, GridStep, 40 * GridStep, 4 * GridStep);
                Single(Label(row, $"好感 {f}/100", FsMin, Muted, true, TextAlignmentOptions.Right)).Pad(0, 0, 18 * GridStep + 6, 0);
                for (int i = 0; i < 5; i++)
                {
                    // 12-13 (QU, review round 10): Centre the pulse on the heart receiving this point, including a newly completed heart. 建议
                    var h = KitImage(row, "heart", 34); h.Dock(1, .5f, .5f, .5f, (i - 4.5f) * 3.6f * GridStep, 0, 34, 34);
                    if (i >= hearts) h.color = new Color(.85f, .72f, .67f, .40f);
                    if (pendingTalkGain > 0 && i == Town.Hearts(f - 1) && row.gameObject.activeInHierarchy && canvas.isActiveAndEnabled)
                    {
                        focus.Pulse(h, pendingTalkGain);
                        pendingTalkGain = 0;
                    }
                }
                string line = talkNpc == npc ? talkLine : "";
                var text = Label(note, line, FsHeading, Ink, false, TextAlignmentOptions.TopLeft);
                text.Pad(5 * GridStep, 2 * GridStep, 10 * GridStep, 6.6f * GridStep); text.lineSpacing = 10;
                text.enableAutoSizing = true; text.fontSizeMin = FsMin; text.fontSizeMax = FsHeading * TextScale;
                if (first || typedFor != line) { typedFor = spoken = line; StartCoroutine(TypeOut(text)); }
                // 12-13 (QW, owner feedback): 对话底纸让出场景高度，名牌、好感和正文分层排列。 建议
                var skip = TapSurface(note);
                skip.onClick.AddListener(() => text.maxVisibleCharacters = int.MaxValue);
                var more = KitImage(note, "badge_star_gold", 44); more.LowR(3 * GridStep, 2 * GridStep, 44, 44); UiMotion.Bob(more, 4, .55f);
            }
            var errand = Errands.Today(s, npc);
            // 12-13 (QX-N, numbers/story): Replies can be made immediately in the resident's own card.
            bool handIn = errand != null && !errand.done && Inventory.CountOf(s.inventory, errand.item) >= errand.n;
            bool offered = Town.Offers(s, npc).Any(), active = Town.ActiveOf(s, npc).Any();
            bool ready = offered || handIn || Town.ActiveOf(s, npc).Any(q => (q.type == "reply" && !Town.Legacy(s, q)) || Town.Missing(s, q.id).Count == 0);
            // 12-23 (Claude): What a choice leads to is written on the choice. The slip that hung over the resident's head is gone.
            string wish = errand != null && !errand.done ? $"想要{Name(errand.item)} ×{errand.n}" : offered ? "有新的事拜托你" : active ? "进行中" : "今天没有别的事";
            bool given = s.town?.giftDay != null && s.town.giftDay.TryGetValue(npc, out var day) && day == s.day;
            int left = Town.GiftsLeft(s, npc);
            var acts = new List<(string key, string label, string note)>
            {
                ("gift", "送礼", given ? "今天已经送过了" : left > 0 ? $"这周还能送 {left} 次" : "这周已经送满了"), ("quest", "委托", wish)
            };
            // 12-13 (QX-N, numbers/story): Give Ali the same spare choice slot as the shopkeeper after the lighthouse.
            if (n.shop) acts.Add(("shop", "杂货铺", "种子、工具和点心"));
            else if (npc == "ali" && !GameSession.Store.ReadOnly && Irrigation.Offered(s)) acts.Add(("irrigate", "铺灌溉管", "早上浇水更省力"));
            acts.Add(("bye", "再见", null));
            // 12-13 (QW, owner feedback): 高密度屏按真实触区拉开相邻选项，上缘仍留在安全区。 建议
            float pitch = Mathf.Clamp(UiPress.TapSize(modalSafe), 11.5f * GridStep, 17 * GridStep), foot = TalkSheet + 9 * GridStep;
            for (int i = 0; i < acts.Count; i++)
            {
                var (key, label, about) = acts[i]; bool on = npcTab == key;
                var bt = Button(scr, label, Cream, Ink, KeyType, () =>
                {
                    if (key == "bye") { Close(); return; }
                    if (key == "shop") { Open("shop"); return; }
                    // 12-13 (QX-N, numbers/story): Confirm the quoted section and its exact benefit before a permanent purchase.
                    if (key == "irrigate")
                    {
                        int level = Irrigation.Level(s), price = Irrigation.Price(level);
                        Ask("阿栗的灌溉管", $"每天头一次用铜水壶，连浇最多 {Irrigation.Capacity(level + 1)} 格。\n这段要 {price} 四叶草，你有 {s.clover}。", "铺设", () =>
                        {
                            var result = Irrigation.Buy(session.S, level);
                            if (!result.ok) { session.Say(result.reason == "clover" ? "四叶草不够" : "这段已经铺好了"); return; }
                            session.AfterAction($"灌溉管铺好了 · 四叶草 −{price}");
                            session.Save();
                        });
                        return;
                    }
                    npcTab = npcTab == key ? "talk" : key; selectedGift = null; questPage = null; Fill(openPanel);
                });
                bt.LowR(5 * GridStep, foot + (acts.Count - 1 - i) * pitch, ChoiceWidth, ChoiceHeight);
                // 12-13 (QV, review round 11): The first option reaches furthest towards the speaker.
                if (i == 0) focus.choices = (RectTransform)bt.transform;
                var ico = KitImage(bt.transform, key switch { "gift" => "heart", "quest" => "hud_quest", "shop" => "hud_shop", "irrigate" => "act_water", _ => "act_door" }, 56);
                ico.Dock(0, .5f, 0, .5f, 2 * GridStep, 2, 56, 56);
                var caption = bt.GetComponentInChildren<TextMeshProUGUI>();
                caption.alignment = TextAlignmentOptions.Left;
                // 12-13 (QW, owner feedback): 给委托红点留独立空间。 建议
                caption.Pad(9.5f * GridStep, about == null ? .6f * GridStep : 4.4f * GridStep, key == "quest" && ready ? 4.5f * GridStep : 2 * GridStep, about == null ? 0 : .7f * GridStep);
                if (about != null)
                    Single(Label(bt.transform, about, FsMin, Muted, false, TextAlignmentOptions.Left)).Pad(9.5f * GridStep, .8f * GridStep, 1.5f * GridStep, 5.7f * GridStep);
                var press = bt.GetComponent<UiPress>();
                press.Icon(ico); press.Choice(on);
                // 12-13 (QW, owner feedback): 对话底纸让出场景高度，名牌、好感和正文分层排列。 建议
                if (key == "quest" && ready) Badge(bt.transform, GridStep, GridStep);
            }
            if (npcTab == "gift")
            {
                focus.choices = GiftBox(scr, s, npc, n);
                // The resident answers a present in person, not only on the receipt.
                if (!string.IsNullOrEmpty(giftReply))
                {
                    spoken = giftReply; giftReply = null;
                    float wide = Mathf.Min(50 * GridStep, scr.rect.width - GiftRight - GiftWidth - 6 * GridStep);
                    var reply = Panel(scr, "note", Color.white, SpeechCard, false).LowL(3 * GridStep, 4 * GridStep, wide, 14 * GridStep);
                    UiMotion.PopIn(reply); focus.cardTop = reply;
                    Label(reply, spoken, FsBody, Ink).Pad(2.5f * GridStep, 1.5f * GridStep, 2.5f * GridStep, GridStep);
                }
            }
            // 12-13 (QV, review round 11): All safe-area anchors exist before the first projection.
            focus.Bind(session, talkResidents, npc, spoken);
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
        RectTransform GiftBox(RectTransform scr, GameState s, string npc, NpcDef n)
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
            if (can && WickWarning(s, selectedGift, 1) is string warning) status += "\n" + warning;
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
                if (r.ok && mover) mover.HandedIn();
                if (r.ok) GameAudio.Play(r.taste == "love" || r.taste == "like" ? "happy" : "pick");
                string mood = r.taste == "love" ? "非常开心！" : r.taste == "like" ? "很高兴" : r.taste == "dislike" ? "不太喜欢……" : "收下了";
                selectedGift = null;
                if (r.ok) giftReply = r.taste switch { "love" => "哇！这正是我最喜欢的！", "like" => "真好呀，谢谢你！", "dislike" => "唔……你的心意我收下了。", _ => "谢谢你，还惦记着我。" };
                session.AfterAction(r.ok ? ResidentReceipt(s, npc, before, $"送出{Name(item)}，{n.name}{mood}") :
                    r.reason == "gifted" ? "今天已经送过了" : r.reason == "week" ? "这周已经送了 2 次" : "这件物品不能送");
                if (r.ok && r.gain > 0 && toasts.Count > 0) Lingmu.World.GameplayFx.Celebrate(toasts[toasts.Count - 1].r);
            });
            // 12-12 (QT, precision round): Keep a full thumb target and space for long names. 建议
            // 12-13 (QW, owner feedback): 送礼与委托使用一致的外边距，奖励和提交操作分区。 建议
            give.LowR(4 * GridStep, 3 * GridStep, 30 * GridStep, Target); give.interactable = can && selectedGift != null;
            return bx;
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
            if (portrait) { var face = (RectTransform)heading.Find("emblem/icon"); face.GetComponent<Image>().sprite = portrait; face.Fill(4); }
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
            // 12-13 (QX-N, numbers/story): The quest itself now supplies the interaction and speaker.
            else if (questPage != null) QuestCard(card, s, GameData.Quest(questPage), Town.QuestState(s, questPage) == "active");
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

        static string WickWarning(GameState s, string item, int count)
        {
            if (item != "item_foxwick" || s.world?.lighthouseLit == true || s.world?.lighthouseBossDone == true) return null;
            int left = Inventory.CountOf(s.inventory, item) - count;
            if (left < 0) return null;
            int need = Lighthouse.Estimate(s, Lighthouse.StepCount - 1).First(m => m.id == item).need;
            return left < need ? $"交后背包余 {left} · 点灯还差 {need - left}" : null;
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
            string stock = e.done ? "今日已交付" : WickWarning(s, e.item, e.n) ?? $"背包里有 {have} 件";
            Label(c, stock, FsSub, Ink, true, TextAlignmentOptions.Left).TopL(4 * GridStep, 18 * GridStep, 60 * GridStep, 5 * GridStep);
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

        // 12-13 (QX-N, numbers/story): A saved material request must name the old goods, even if the new offer asks for a walk.
        void QuestCard(RectTransform list, GameState s, QuestDef q, bool active)
        {
            var c = Rect("quest " + q.id, list).Fill();
            string id = q.id;
            bool old = active && Town.Legacy(s, q);
            string type = old ? "deliver" : q.type;
            var needs = old ? q.legacyNeed : q.need;
            string kind = type switch { "look" => "观察", "reply" => "回信", "accompany" => "陪走", _ => "交付" };
            string title = Goals.QuestTitle(s, q);
            KitImage(c, active ? "quest_mark" : "sparkle", 44).TopL(32, 20, 44, 44);
            Single(Label(c, $"{(active ? kind : "新委托")} · {title}", FsBody, WoodDark, true, TextAlignmentOptions.Left)).TopL(88, 12, 660, 52);
            RewardSlip(c, "奖励　" + QuestRewards(q.reward, true) + (id == "lumi_wish" ? " · 铃仅焰尾狐可用" : ""));

            // 12-13 (QX-N, numbers/story): Consume the committed result once, before refreshing the panel or handling another tap.
            void Finish(string choice)
            {
                if (Town.QuestState(s, id) != "active") return;
                int before = Town.FriendOf(s, q.npc);
                var r = choice == null ? Town.Complete(s, id) : Town.Reply(s, id, choice);
                if (!r.ok) { session.AfterAction(r.reason == "full" ? "背包满了" : "还没完成委托"); return; }
                if (mover) mover.HandedIn();
                GameAudio.Play("quest");
                talkLine = r.reaction ?? (old ? "谢谢你，这下就齐了！" : q.thanks);
                npcTab = "talk"; questPage = null;
                session.AfterAction(ResidentReceipt(s, q.npc, before, $"完成「{title}」 " + QuestRewards(r.reward, false)));
                session.Save();
                if (toasts.Count > 0) Lingmu.World.GameplayFx.Celebrate(toasts[toasts.Count - 1].r);
            }

            // 12-13 (QX-N, numbers/story): Three complete answers in distinct touch targets. Wrap at a natural phrase, never ellipsize. 建议
            if (active && type == "reply")
            {
                float width = 31 * GridStep;
                for (int i = 0; i < q.choices.Length; i++)
                {
                    var answer = q.choices[i];
                    var option = Button(c, answer.label, Cream, Ink, FsMin, () => Finish(answer.key));
                    option.TopL((3 + 32 * i) * GridStep, 8 * GridStep, width, 14 * GridStep);
                    var text = option.GetComponentInChildren<TextMeshProUGUI>();
                    text.textWrappingMode = TextWrappingModes.Normal;
                    text.overflowMode = TextOverflowModes.Overflow;
                    text.text = answer.label.Replace("，", "，\n").Replace("萝卜叶的", "萝卜叶的\n");
                    text.Pad(10, 6, 10, 6);
                }
                return;
            }

            // 12-13 (QX-N, numbers/story): The current step replaces the generic missing-item badge. Keep the reward strip and button separate. 建议
            var missing = Town.Missing(s, id);
            bool ready = active && missing.Count == 0;
            bool travel = active && !ready && (type == "look" || type == "accompany");
            string ask = old ? "之前约好的东西，照原来的交给我就好。" : q.ask;
            if (active && type == "look") ask = ready ? q.steps.Last() :
                q.look.place == "dock" ? "去家园码头，朝飞艇点「看一眼」。" : q.steps.First();
            if (active && type == "accompany") ask = $"陪阿栗走到北桥，已听 {Town.QuestStep(s, id)}/{q.accompany.lines.Length} 句。";
            Label(c, ask, FsMin, Ink, false, TextAlignmentOptions.Left).TopL(4 * GridStep, 7 * GridStep, 68 * GridStep, 9 * GridStep);
            if (type == "deliver")
            {
                float x = 4 * GridStep;
                foreach (var kv in needs)
                {
                    bool party = kv.Key == "party";
                    string sp = party ? (string)kv.Value : null;
                    int have = party ? 0 : GameData.Item(kv.Key)?.unique == true ? 0 : Inventory.CountOf(s.inventory, kv.Key);
                    bool enough = party ? s.party.Any(u => s.Pet(u)?.species == sp) : have >= (int)kv.Value;
                    if (q.id == "lumi_wish" && kv.Key == "item_foxwick")
                    {
                        int left = Mathf.Max(0, have - (int)kv.Value);
                        int stored = s.storage == null ? 0 : Inventory.CountOf(s.storage, kv.Key);
                        string preview = enough ? $"交后余 {left}" : $"还缺 {(int)kv.Value - have}";
                        if (s.world?.lighthouseLit != true && s.world?.lighthouseBossDone != true)
                        {
                            int keep = Lighthouse.Estimate(s, Lighthouse.StepCount - 1).First(m => m.id == kv.Key).need;
                            preview += left < keep ? $" · 点灯另缺 {keep - left}" : " · 点灯够用";
                        }
                        KitGlyph(c, "wick", Icon(kv.Key)).TopL(x, 162, 48, 48);
                        Single(Label(c, $"灯芯 {have}/{(int)kv.Value} · 仓库 {stored}  {preview}", FsMin, WoodDark, true, TextAlignmentOptions.Left))
                            .TopL(x + 54, 160, 66 * GridStep, 49);
                        break;
                    }
                    string label = party ? "带上" + GameData.Species(sp).name : $"{Name(kv.Key)} {have}/{(int)kv.Value}";
                    KitGlyph(c, "need", party ? Portrait(sp) ?? Resources.Load<Sprite>("Icons/Pets/pet_" + sp) : Icon(kv.Key)).TopL(x, 166, 48, 48);
                    Label(c, label, FsMin, enough ? Ink : WoodMid, true, TextAlignmentOptions.Left).TopL(x + 52, 166, 246, 48);
                    x += 312;
                }
            }
            string action = !active ? "接受" : travel ? (type == "look" ? "去看看" : "一起走") : ready ? "交委托" : needs.ContainsKey("party") ? "未带上" : "还缺材料";
            var bt = Button(c, action, active ? Yellow : Grass, Ink, FsHeading, () =>
            {
                if (!active)
                {
                    if (!Town.Accept(s, id).ok) return;
                    talkLine = q.ask;
                    session.AfterAction(); session.Save();
                    if (type == "accompany") Close();
                    return;
                }
                if (travel) { Close(); return; }
                Finish(null);
            });
            bt.TopR(3 * GridStep, 10 * GridStep, 22 * GridStep, Target);
            bt.interactable = !active || ready || travel;
        }
    }

    // 12-13 (QU, review round 10): Check the camera, safe area and foot shadows after their Updates and before coroutine captures. 建议
    // 12-23 (Claude): Over the hero's shoulder, waist up, on whichever side is clear. The old two-shot from the side left both faces the
    // size of a coin. Whatever small thing stands between the lens and the speaker steps out of the picture until the talk is over. 建议
    // 12-24 (Claude, owner: "人物面部…尤其是npc"): the shoulder filled a sixth of the picture and the face still a fifth of its height. Now a portrait: a longer lens, waist up,
    // the hero on our side of it, and eyes that look through the glass. 建议
    [DefaultExecutionOrder(190)]
    internal sealed class TalkFocus : MonoBehaviour
    {
        // 12-13 (QV, review round 11): Keep identity with each group so the portrait mask cannot hide the speaker.
        readonly List<(Transform root, Renderer[] parts)> actors = new List<(Transform, Renderer[])>();
        readonly HashSet<Renderer[]> hidden = new HashSet<Renderer[]>();
        readonly List<Renderer> cleared = new List<Renderer>();
        // 12-13 (QV, review round 11): Keep the camera, hero visual and instance tints local to this conversation.
        internal RectTransform cardTop, choices;
        // 12-13 (QX-H, characters): Keep gaze on the staged speaker even if another prompt is closer.
        PlayerMover listener;
        Transform speaker, hero, model, shadow;
        Vector3 modelHome, shadowHome, eye, framedEye, aside, along;
        Quaternion modelTurn, view, framedView;
        float side, separation, started0;
        bool framed;
        // The page is rebuilt when a tab changes. The next one takes the lens over where this one left it.
        static Vector3 leftEye; static Quaternion leftView; static float leftFov; static int leftAt = -10;
        Vector3 fromEye; Quaternion fromView; float fromFov; bool resumed;
        const float Swing = .62f, Ease = .62f, Close = .80f, Glass = 32;    // radians off the line of the talk; seconds; screen heights per metre; degrees
        static readonly float Spread = 2 * Mathf.Tan(Glass * .5f * Mathf.Deg2Rad);
        readonly Vector3[] corners = new Vector3[4];
        Camera cam;
        OrbitCamera orbit;
        Image heart;
        TextMeshProUGUI amount;
        Color rest;
        float started;

        // 12-13 (QV, review round 11): Match TownArea's resident key. The two principals reserve their silhouettes before bystanders.
        internal void Bind(GameSession session, NpcIdle[] residents, string npc, string spoken = null)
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
                orbit = cam.GetComponent<OrbitCamera>();
                // 12-13 (QX-H, characters): The lifetime of this visible conversation owns the gaze target.
                listener = mover; listener.Speaker = speaker;
                if (!string.IsNullOrEmpty(spoken))
                {
                    var actor = speaker.GetComponentInChildren<Lingmu.World.CharacterLife>();
                    if (actor) actor.SpeakLine(spoken);
                }
                model = mover.model; modelHome = model.localPosition; modelTurn = model.localRotation;
                shadow = hero.Find("contact shadow");
                if (shadow) shadowHome = shadow.localPosition;
                var delta = Vector3.ProjectOnPlane(speaker.position - hero.position, Vector3.up);
                along = delta == Vector3.zero ? mover.Facing : delta.normalized;
                separation = Mathf.Clamp(delta.magnitude, 1.12f, 1.6f);
                aside = hero.InverseTransformVector(delta - along * separation);
                model.rotation = Quaternion.FromToRotation(mover.Facing, along) * model.rotation;
                resumed = Time.frameCount - leftAt <= 1;
                fromEye = leftEye; fromView = leftView; fromFov = leftFov; started0 = Time.unscaledTime;
            }
            void Track(Transform actor)
            {
                if (!actor || actor.gameObject.scene != gameObject.scene) return;
                var parts = actor.GetComponentsInChildren<Renderer>(true)
                    .Where(r => !r.forceRenderingOff && !r.GetComponentInParent<WorldTag>(true)).ToArray();
                if (parts.Length > 0) actors.Add((actor, parts));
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
            amount = Single(Label(heart.transform.parent, $"+{gain}", FsMin, Hex("C4593F"), true));
            amount.Dock(0, .5f, 0, .5f, 0, 0, 60, 4 * GridStep);
            AnimateHeart();
        }

        // 12-13 (QU, review round 10): One short beat even while the clock is paused, then return to the earned heart count. 建议
        void AnimateHeart()
        {
            // 12-13 (QW, owner feedback): 慢速抓帧保留好感反馈。 建议
            float t = Time.time - started;
            float beat = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / .64f));
            heart.rectTransform.localScale = Vector3.one * (1 + .28f * beat);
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

        // Where the lens has to stand so that the face falls on `target`.
        Vector3 Lens(Quaternion look, Vector2 target, float depth)
        {
            var face = speaker.position + Vector3.up * (GameSession.HeroHeight * .72f);
            float perPixel = depth * Spread / cam.pixelHeight;
            var off = new Vector3((target.x - cam.pixelRect.center.x) * perPixel, (target.y - cam.pixelRect.center.y) * perPixel, depth);
            var at = face - look * off;
            // A step up behind the hero must not swallow the lens.
            if (orbit && Physics.Raycast(at + Vector3.up * 2, Vector3.down, out var ground, 3, orbit.groundMask, QueryTriggerInteraction.Ignore))
                at.y = Mathf.Max(at.y, ground.point.y + .45f);
            return at;
        }
        Quaternion Look(float to)
        {
            var across = Vector3.Cross(along, Vector3.up) * to;
            return Quaternion.LookRotation(along * Mathf.Cos(Swing) + across * Mathf.Sin(Swing) + Vector3.down * .10f);
        }
        List<Renderer> InTheWay(Vector3 at) => StoryView.InTheWay(at, speaker.position + Vector3.up * (GameSession.HeroHeight * .62f), speaker, hero);

        // 12-13 (QV, review round 11): Move only the disabled mover's art and foot decal. Leave both gameplay roots on their tiles. 建议
        void FrameSpeaker(UnityEngine.Rect stage)
        {
            model.localPosition = new Vector3(modelHome.x + aside.x, model.localPosition.y, modelHome.z + aside.z);
            if (shadow) shadow.localPosition = new Vector3(shadowHome.x + aside.x, shadow.localPosition.y, shadowHome.z + aside.z);

            var lens = cam.transform;
            if (!framed || lens.position != framedEye) { eye = lens.position; view = lens.rotation; }
            float depth = 1 / (Spread * Close);
            var target = new Vector2(Mathf.Lerp(stage.xMin, stage.xMax, .56f), Mathf.Lerp(stage.yMin, stage.yMax, .54f));
            if (side == 0)
            {
                // The hero's shoulder belongs on the left, away from the choices. Take the other side only when it is clearer.
                var a = InTheWay(Lens(Look(1), target, depth));
                var b = a.Count == 0 ? a : InTheWay(Lens(Look(-1), target, depth));
                side = a.Count <= b.Count ? 1 : -1;
                foreach (var r in side > 0 ? a : b) { r.forceRenderingOff = true; cleared.Add(r); }
            }
            float t = Time.unscaledTime - started0;
            // Come closer by a hand's breadth while the line is spoken. It keeps a still picture alive.
            var look = Look(side);
            var goal = Lens(look, target, depth + .16f * Mathf.Exp(-t * .55f));
            float u = 1 - Mathf.Pow(1 - Mathf.Clamp01(t / Ease), 3);
            lens.SetPositionAndRotation(Vector3.Lerp(resumed ? fromEye : eye, goal, u), Quaternion.Slerp(resumed ? fromView : view, look, u));
            if (orbit) cam.fieldOfView = Mathf.Lerp(resumed ? fromFov : orbit.PlayFov, Glass, u);
            framedEye = lens.position; framedView = lens.rotation;
            framed = true; Lingmu.World.CharacterLife.Lens = goal + Vector3.down * .06f;
            Lingmu.World.FaceBoard.Hold(Vector3.Lerp(speaker.position + Vector3.up * (GameSession.HeroHeight * .72f), lens.position, .6f) + Vector3.up * .35f);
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
            var screen = ScreenBox((RectTransform)transform.parent);
            if (model && speaker && hero && choices)
            {
                var stage = UnityEngine.Rect.MinMaxRect(screen.xMin, cardTop ? ScreenBox(cardTop).yMax : screen.yMin, ScreenBox(choices).xMin, screen.yMax);
                if (stage.width > 0 && stage.height > 0) FrameSpeaker(stage);
            }
            if (!framed) return;
            // Whoever stands in front of the speaker waits outside the picture. Behind the speaker is where townsfolk belong.
            float front = cam.WorldToScreenPoint(speaker.position).z + .30f;
            UnityEngine.Rect reserved = default;
            foreach (var actor in actors)
            {
                var parts = actor.parts;
                bool covered = false;
                if (Silhouette(parts, out var bounds))
                {
                    if (actor.root == speaker) reserved = bounds;
                    // the hero's back leaves the picture while the lens is still under way
                    else if (actor.root == hero) covered = Time.unscaledTime - started0 > Ease * .3f;
                    else
                        covered = cam.WorldToScreenPoint(actor.root.position).z < front && (bounds.Overlaps(reserved) || bounds.height > cam.pixelHeight * .55f);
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
            listener = null; if (framed) { Lingmu.World.FaceBoard.Away(); Lingmu.World.CharacterLife.Lens = null; }
            if (framed && cam && cam.transform.position == framedEye)
            {
                leftEye = framedEye; leftView = framedView; leftFov = cam.fieldOfView; leftAt = Time.frameCount;
                cam.transform.SetPositionAndRotation(eye, view);
                if (orbit) orbit.GlideFrom(framedEye, framedView, .5f, leftFov);
            }
            framed = false;
            if (model) { model.localPosition = modelHome; model.localRotation = modelTurn; model = null; }
            if (shadow) { shadow.localPosition = shadowHome; shadow = null; }
            foreach (var r in cleared) if (r) r.forceRenderingOff = false;
            cleared.Clear();
            foreach (var parts in hidden)
                foreach (var r in parts) if (r) r.forceRenderingOff = false;
            hidden.Clear();
        }
    }
}
