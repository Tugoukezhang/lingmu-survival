using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Lingmu.Game;
using Lingmu.Player;
using Lingmu.Rules;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using static Lingmu.UI.UiKit;

namespace Lingmu.UI
{
    public partial class GameUI
    {
        string typedFor, selectedGift, subFor, questPage;
        Volume talkVol;
        VolumeProfile talkBlurProfile;

        void SetTalkBlur(bool on)
        {
            if (on)
            {
                if (talkVol) return;
                var sceneVol = FindAnyObjectByType<Volume>();
                if (!sceneVol) return;
                // An override volume, not an edit to the island's shared profile.
                var go = new GameObject("conversation focus");
                go.transform.SetParent(transform, false); go.layer = sceneVol.gameObject.layer;
                talkVol = go.AddComponent<Volume>(); talkVol.isGlobal = true; talkVol.priority = sceneVol.priority + 10;
                talkBlurProfile = ScriptableObject.CreateInstance<VolumeProfile>();
                var dof = talkBlurProfile.Add<DepthOfField>();
                dof.mode.Override(DepthOfFieldMode.Gaussian); dof.gaussianStart.Override(2.6f);
                dof.gaussianEnd.Override(9.5f); dof.gaussianMaxRadius.Override(.48f);
                talkVol.sharedProfile = talkBlurProfile;
            }
            else
            {
                if (talkVol) { talkVol.enabled = false; talkVol.sharedProfile = null; Destroy(talkVol.gameObject); }
                if (talkBlurProfile)
                {
                    foreach (var c in talkBlurProfile.components) if (c) Destroy(c);
                    talkBlurProfile.components.Clear(); Destroy(talkBlurProfile);
                }
                talkVol = null; talkBlurProfile = null;
            }
        }
        RectTransform NewScreen()
        {
            RetireBox(); dim.color = new Color(.14f, .12f, .10f, .25f);
            box = Rect("screen", modal).Fill(); return box;
        }
        void FillNpc(string npc)
        {
            OrbitCamera.Close = true; SetTalkBlur(true);
            var s = session.S; var n = GameData.Npcs[npc];
            bool first = poppedFor != openPanel; poppedFor = openPanel;
            var scr = NewScreen();
            if (npcTab == "quest")
            {
                QuestBox(scr, s, npc, n); subFor = npcTab; return;
            }
            var portrait = Resources.Load<Sprite>("UI/Portraits/npc_" + npc) ?? Resources.Load<Sprite>("Icons/Npcs/npc_" + npc);
            var art = KitGlyph(scr, "portrait", portrait); art.LowL(44, 0, 536, 818); UiMotion.Bob(art, 3, .35f);

            var note = Panel(scr, "note", Color.white, SpeechCard, true).Dock(.56f, 0, .5f, 0, 0, 32, 994, 244);
            if (first) UiMotion.PopIn(note);
            var plate = Panel(note, "name", Color.white, Kit5("nameplate") ?? Capsule, false).TopL(32, -16, 212, 58);
            if (!Kit5("nameplate")) plate.GetComponent<Image>().color = Yellow;
            plate.localEulerAngles = new Vector3(0, 0, 2);
            Single(Label(plate, n.name, FsBody, WoodDark, true)).Pad(24, 0, 24, 4);
            Chip(note, n.role, Hex("eee5d7"), 156, 38).TopL(254, 25, 156, 38);

            int f = Town.FriendOf(s, npc), hearts = Town.Hearts(f);
            var row = Rect("hearts", note).TopR(38, 27, 146, 33);
            for (int i = 0; i < 5; i++)
            {
                var h = KitImage(row, "heart", 26); h.TopL(i * 29, 3, 26, 26);
                if (i >= hearts) h.color = new Color(.72f, .65f, .61f, .29f);
            }
            Label(note, $"好感 {f}/100", FsMin, Muted, false, TextAlignmentOptions.Right).TopR(196, 22, 176, 42);
            string line = talkNpc == npc ? talkLine : "";
            var text = Label(note, "「" + line + "」", 34, Ink, false, TextAlignmentOptions.TopLeft);
            text.Pad(46, 32, 46, 82); text.lineSpacing = 3;
            if (first || typedFor != line) { typedFor = line; StartCoroutine(TypeOut(text)); }
            var skip = note.gameObject.AddComponent<Button>(); skip.transition = Selectable.Transition.None;
            skip.onClick.AddListener(() => text.maxVisibleCharacters = int.MaxValue);
            // the little "there's more / your turn" sparkle every cosy talk box has, bobbing in the corner
            var more = KitImage(note, "sparkle", 30); more.LowR(34, 26, 30, 30); more.raycastTarget = false; UiMotion.Bob(more, 4, .55f);

            var errand = Errands.Today(s, npc);
            bool ready = Town.Offers(s, npc).Any() || Town.ActiveOf(s, npc).Any(q => Town.Missing(s, q.id).Count == 0)
                || errand != null && !errand.done && Inventory.CountOf(s.inventory, errand.item) >= errand.n;
            var acts = new List<(string key, string label)>
            {
                ("gift", $"送礼（剩 {Town.GiftsLeft(s, npc)} 次）"), ("quest", "委托")
            };
            if (n.shop) acts.Add(("shop", "杂货铺")); acts.Add(("bye", "再见"));
            for (int i = 0; i < acts.Count; i++)
            {
                var (key, label) = acts[i]; bool on = npcTab == key;
                var tabSpr = on ? (Kit5("sidetab_on") ?? BtnYellow) : (Kit5("sidetab_off") ?? BtnCream);
                var bt = Button(scr, label, Color.white, WoodDark, FsMin, () =>
                {
                    if (key == "bye") { Close(); return; }
                    if (key == "shop") { Open("shop"); return; }
                    npcTab = npcTab == key ? "talk" : key; selectedGift = null; questPage = null; Fill(openPanel);
                }, tabSpr);
                bt.LowR(32, 304 + (acts.Count - 1 - i) * 96, 296, TouchMin);
                var ico = KitImage(bt.transform, key switch { "gift" => "heart", "quest" => "hud_quest", "shop" => "hud_shop", _ => "act_door" }, 34);
                ico.Dock(0, .5f, 0, .5f, 24, 0, 34, 34); ico.raycastTarget = false;
                bt.GetComponentInChildren<TextMeshProUGUI>().Pad(64, 2, 12, 2);
                if (key == "quest" && ready)
                {
                    var d = Panel(bt.transform, "dot", Color.white, Kit5("dot_red") ?? Circle, false).TopR(12, 8, 18, 18);
                    if (!Kit5("dot_red")) d.GetComponent<Image>().color = Red;
                }
            }
            if (npcTab == "gift") GiftBox(scr, s, npc, n);
            subFor = npcTab;
        }
        static readonly Color ivoryOption = Hex("fcf8ef");
        IEnumerator TypeOut(TextMeshProUGUI t)
        {
            t.maxVisibleCharacters = 0; t.ForceMeshUpdate();
            int total = t.textInfo.characterCount;
            for (float k = 0; t && t.isActiveAndEnabled && t.maxVisibleCharacters < total; k += Time.unscaledDeltaTime)
            { t.maxVisibleCharacters = Mathf.Max(t.maxVisibleCharacters, Mathf.FloorToInt(k * 32)); yield return null; }
        }
        RectTransform SubBox(RectTransform scr, string title)
        {
            var r = Panel(scr, "sub", Color.white, PanelFrame).LowR(344, 304, 912, 668);
            if (subFor != npcTab) UiMotion.PopIn(r);
            KitHeading(r, title, 912);
            CloseButton(r, () => { npcTab = "talk"; Fill(openPanel); }, 92).TopR(14, 6, 92, 92);
            return r;
        }
        void GiftBox(RectTransform scr, GameState s, string npc, NpcDef n)
        {
            var bx = SubBox(scr, $"送{n.name}一件礼物");
            float x = 34;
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
            var items = s.inventory.Where(st => !(GameData.Item(st.id)?.tool ?? true)).ToList();
            if (!items.Any(st => st.id == selectedGift)) selectedGift = null;
            var grid = SlotGrid(bx, "gift", new Vector2(34, -164), new Vector2(844, 348), Vector2.one * 110, 12, 7);
            foreach (var st in items)
            {
                var id = st.id; string taste = Town.GiftTaste(npc, id);
                var cell = Slot(grid, id, st.count, id == selectedGift, () => { selectedGift = id; Fill(openPanel); });
                if (taste == "love" || taste == "like")
                    Chip(cell, taste == "love" ? "最爱" : "喜欢", taste == "love" ? Hex("f2c8ca") : Picked, 66, 34).TopL(2, 2, 66, 34);
            }
            if (items.Count == 0) Hint(bx, "背包里没有能送的东西", Vector2.one * .5f, Vector2.zero, new Vector2(640, 60));
            string status = !can ? (today ? "今天已经送过了，明天再来吧" : "这周已经送了 2 次") : selectedGift == null ? "选一件礼物" : GiftLine(npc, selectedGift);
            Label(bx, status, FsSub, Ink, false, TextAlignmentOptions.Left).LowL(38, 37, 542, 80);
            var give = Button(bx, "送给" + n.name, Yellow, Ink, FsBody, () =>
            {
                if (selectedGift == null) return;
                var r = Town.Gift(s, npc, selectedGift);
                if (r.ok) GameAudio.Play(r.taste == "love" || r.taste == "like" ? "happy" : "pick");
                string mood = r.taste == "love" ? "非常开心！" : r.taste == "like" ? "很高兴" : r.taste == "dislike" ? "不太喜欢……" : "收下了";
                session.Say(r.ok ? $"{n.name}{mood}（好感 {(r.gain >= 0 ? "+" : "")}{r.gain}）" : r.reason == "gifted" ? "今天已经送过了" : "这周已经送了 2 次");
                selectedGift = null; session.AfterAction();
            });
            give.LowR(38, 30, 250, TouchMin); give.interactable = can && selectedGift != null;
        }
        static string GiftLine(string npc, string id) => $"送出{Name(id)}：" + (Town.GiftTaste(npc, id) switch
        { "love" => "最喜欢！好感 +10", "like" => "喜欢，好感 +5", "dislike" => "不太喜欢，好感 −3", _ => "好感 +2" });

        void QuestBox(RectTransform scr, GameState s, string npc, NpcDef n)
        {
            var bx = Framed(scr, "errand panel").Middle(0, 0, 1050, 640);
            if (subFor != npcTab) UiMotion.PopIn(bx);
            var portrait = Resources.Load<Sprite>("Icons/Npcs/npc_" + npc) ?? Resources.Load<Sprite>("UI/Portraits/npc_" + npc);
            KitGlyph(bx, "resident", portrait).TopL(28, 16, 92, 88);
            Label(bx, $"{n.name}的委托", FsTitle, WoodDark, true, TextAlignmentOptions.Left).TopL(134, 24, 720, 64);
            CloseButton(bx, () => { npcTab = "talk"; Fill(openPanel); }, 92).TopR(18, 10, 92, 92);

            var pages = new List<string>();
            var today = Errands.Today(s, npc);
            if (today != null) pages.Add("daily");
            pages.AddRange(Town.ActiveOf(s, npc).Select(q => q.id));
            pages.AddRange(Town.Offers(s, npc).Select(q => q.id));
            var locked = Town.HeartLocked(s, npc);
            if (locked != null) pages.Add("locked");
            int index = Mathf.Max(0, pages.IndexOf(questPage));
            var card = Rect("current task", bx).TopL(32, 122, 986, 342);
            questPage = pages.Count > 0 ? pages[index] : null;
            if (questPage == "daily") ErrandCard(card, s, npc, n);
            else if (questPage == "locked")
                Hint(card, $"好感达到 {locked.hearts} 颗心后，{n.name}会有新的委托", Vector2.one * .5f, Vector2.zero, new Vector2(850, 80));
            else if (questPage != null) QuestCard(card, s, GameData.Quest(questPage), Town.QuestState(s, questPage) == "active", n);
            else Hint(card, "今天没有委托", Vector2.one * .5f, Vector2.zero, new Vector2(800, 60));

            Button(bx, "送礼", CreamDark, Ink, FsSub, () => { npcTab = "gift"; Fill(openPanel); }).LowL(34, 44, 166, TouchMin);
            if (pages.Count < 2) return;
            void Turn(int delta) { questPage = pages[index + delta]; Fill(openPanel); }
            var prev = Button(bx, "上一张", CreamDark, Ink, FsSub, () => Turn(-1));
            prev.LowR(374, 44, 168, TouchMin); prev.interactable = index > 0;
            Label(bx, $"{index + 1} / {pages.Count}", FsSub, WoodDark, true).LowR(216, 52, 146, TouchMin - 16);
            var next = Button(bx, "下一张", CreamDark, Ink, FsSub, () => Turn(1));
            next.LowR(34, 44, 168, TouchMin); next.interactable = index + 1 < pages.Count;
        }

        // 11-29 (WP-2A): the resident's small request of the day, on top of the story quests; new every morning.
        // 12-04: the lines and measure words come from Resources/Data/town_lines.json (Rules/TownLines)
        string ErrandAsk(string npc, Errands.Errand e) =>
            TownLines.Fill(TownLines.Pick(session.S, $"errands.{npc}.ask", "今天想要 {n}{unit}{item}。", npc.Length), e.item, e.n);
        void ErrandCard(RectTransform list, GameState s, string npc, NpcDef n)
        {
            var e = Errands.Today(s, npc);
            if (e == null) return;
            int have = Inventory.CountOf(s.inventory, e.item);
            var c = SubPanel(list, "errand " + npc).rectTransform.Fill();
            KitGlyph(c, "request", Icon(e.item)).TopL(24, 20, 64, 64);
            Single(Label(c, $"{Name(e.item)} ×{e.n}", FsTitle, WoodDark, true, TextAlignmentOptions.Left)).TopL(108, 20, 628, 64);
            Label(c, e.done ? TownLines.Pick(s, $"errands.{npc}.done", "谢谢你！明天还会有新的小委托。", npc.Length) : ErrandAsk(npc, e),
                FsSub, Ink, false, TextAlignmentOptions.Left).TopL(34, 94, 654, 80);
            Label(c, e.done ? "今日已交付" : $"背包里有 {have} 件", FsSub, Ink, true, TextAlignmentOptions.Left).TopL(34, 184, 528, 50);
            string status = e.done ? "已完成" : have >= e.n ? "可以交付" : $"还差 {e.n - have} 件";
            Label(c, status, FsMin, WoodDark, true).TopR(18, 62, 208, 46);
            Label(c, $"奖励　四叶草 +{e.clover}　好感 +{e.friend}", FsBody, WoodDark, true, TextAlignmentOptions.Left).LowL(34, 18, 902, 64);
            var bt = Button(c, e.done ? "明天再来" : "交付", e.done ? CreamDark : Yellow, Ink, FsSub, () =>
            {
                var r = Errands.Fulfil(s, npc);
                string thanks = TownLines.Pick(s, $"errands.{npc}.thanks", "太好了，帮大忙了！", npc.Length);
                if (r.ok) { GameAudio.Play("quest"); talkLine = thanks; session.Save(); }
                session.Say(r.ok ? $"{n.name}：{thanks}（四叶草 +{r.errand.clover}）" : r.reason == "done" ? "今天的小委托已经完成啦" : "东西还不够");
                session.AfterAction();
            });
            bt.Dock(1, .5f, 1, .5f, -16, 0, 168, TouchMin); bt.interactable = !e.done && have >= e.n;
        }
        void QuestCard(RectTransform list, GameState s, QuestDef q, bool active, NpcDef n)
        {
            var c = SubPanel(list, "quest " + q.id).rectTransform.Fill();
            KitImage(c, active ? "quest_mark" : "sparkle", 40).TopL(14, 18, 40, 40);
            Single(Label(c, (active ? "进行中 · " : "新委托 · ") + q.title, FsBody, WoodDark, true, TextAlignmentOptions.Left)).TopL(68, 10, 564, 50);
            // audit #30: leave two lines for the full request before the player accepts it.
            Label(c, q.ask, FsMin, Ink, false, TextAlignmentOptions.Left).TopL(68, 60, 564, 84);
            float x = 68;
            foreach (var kv in q.need)
            {
                if (kv.Key == "party")
                {
                    string sp = (string)kv.Value;
                    KitGlyph(c, "pet", Resources.Load<Sprite>("Icons/Pets/pet_" + sp)).TopL(x, 148, 48, 48);
                    Label(c, "带上" + GameData.Species(sp).name, FsMin, s.party.Any(u => s.Pet(u)?.species == sp) ? Ink : WoodMid,
                        true, TextAlignmentOptions.Left).TopL(x + 52, 151, 180, 42);
                    x += 236;
                }
                else
                {
                    int need = (int)kv.Value, have = Inventory.CountOf(s.inventory, kv.Key);
                    KitGlyph(c, "need", Icon(kv.Key)).TopL(x, 148, 48, 48);
                    Label(c, $"{have}/{need}", FsMin, have >= need ? Ink : WoodMid, true, TextAlignmentOptions.Left).TopL(x + 52, 151, 96, 42);
                    x += 148;
                }
            }
            var parts = new List<string>();
            if (q.reward?.clover != null) parts.Add($"四叶草 {q.reward.clover}");
            if (q.reward?.items != null) parts.AddRange(q.reward.items.Select(kv => $"{Name(kv.Key)} ×{kv.Value}"));
            if (q.reward?.recipe != null) parts.Add("配方：" + (GameData.Recipe(q.reward.recipe) is RecipeDef rd ? Name(rd.@out) : q.reward.recipe));
            if (q.reward?.friend != null) parts.Add($"好感 +{q.reward.friend}");
            Label(c, "奖励　" + string.Join("　", parts), FsBody, WoodDark, true, TextAlignmentOptions.Left).LowL(34, 12, 914, 88);
            string id = q.id; var missing = Town.Missing(s, id); bool ready = !active || missing.Count == 0;
            if (active && missing.Count > 0)
            {
                var m = missing[0];
                string reason = m.party != null ? "需要" + GameData.Species(m.party).name : $"{Name(m.id)}还差 {m.need - m.have}";
                Label(c, reason, FsMin, WoodDark, true).TopR(12, 62, 222, 48);
            }
            var bt = Button(c, active ? "交委托" : "接受", active ? Yellow : Grass, active ? Ink : Color.white, FsSub, () =>
            {
                if (active)
                {
                    var r = Town.Complete(s, id);
                    if (r.ok) { GameAudio.Play("quest"); talkLine = q.thanks; }
                    session.Say(r.ok ? $"{n.name}：{q.thanks}" : r.reason == "full" ? "背包满了" : "东西还不够");
                }
                else { Town.Accept(s, id); talkLine = q.ask; }
                session.AfterAction();
            });
            bt.Dock(1, .5f, 1, .5f, -16, 0, 168, TouchMin); bt.interactable = ready;
        }
    }
}
