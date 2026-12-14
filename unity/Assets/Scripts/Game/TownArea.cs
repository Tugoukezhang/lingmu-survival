// 风铃小镇 (web scenes/play/town.js): an oval island 34×22 tiles, three residents and their houses,
// a fountain and four street lamps on the plaza, the rope bridge home on the east edge, the broken bridge north.
// 11-29 (WP-2A): the scenery that was only to look at now does something - Granny's produce crates buy one crop a day
// at 1.3x, the fountain takes one wish a day, Ali's workbench shows the town works, Lumi's telescope opens the dex.
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Lingmu.Rules;
using Lingmu.World;
using UnityEngine;

namespace Lingmu.Game
{
    public partial class TownArea : Area
    {
        public override string Id => "town";
        public const int W = 34, H = 22;
        public const float StreetWidth = 2.5f;
        const float InteractRange = 70f / GameSession.PxPerMeter;

        public struct House { public string npc, model, sign; public int x, y, w, h, sx, sy; public float yaw; }
        public static readonly House[] Houses =
        {
            new House { npc = "granny", model = "bld_shop_granny", sign = "铃奶奶杂货铺", x = 7, y = 4, w = 5, h = 3, sx = 9, sy = 8, yaw = 90 },
            new House { npc = "ali", model = "bld_workshop", sign = "阿栗木工坊", x = 21, y = 4, w = 5, h = 3, sx = 23, sy = 8, yaw = 90 },
            new House { npc = "lumi", model = "bld_lab", sign = "露米宠物研究所", x = 14, y = 15, w = 5, h = 3, sx = 16, sy = 13, yaw = 270 },
        };

        public IslandWalkMap walk;
        public Transform bridgeChime, noticeBoard;
        Transform bridgePennant, lighthousePennant;
        readonly List<Spot> spots = new List<Spot>();
        readonly List<Transform> chimes = new List<Transform>(8);
        // 12-13 (QW, owner feedback): Keep the swinging hinges under Town for sound, but let their roofs own visibility.
        internal readonly List<(string model, Transform hinge)> EaveChimes = new();
        static readonly ConditionalWeakTable<GameState, Dictionary<string, float>> cooldowns = new();
        int nearChimes = -1, windDay;
        float sway;
        Vector2Int bridgeTile, northTile;
        Spot lighthouse;
        LighthouseView tower;
        int shownStep = -1;
        bool telling, windowLit;
        readonly Transform[] residents = new Transform[4];

        public static bool Land(int x, int y) { float cx = W / 2f, cy = H / 2f; return x >= 0 && y >= 0 && x < W && y < H && Mathf.Pow((x + 0.5f - cx) / 15.6f, 2) + Mathf.Pow((y + 0.5f - cy) / 9.6f, 2) < 1; }

        // the town's ground: an oval meadow, a paved plaza, paths to the bridges and to each house's door
        public static IslandShape Shape()
        {
            var (east, north) = Bridges();
            var plaza = new Vector2(W / 2f, H / 2f);
            var shape = new IslandShape { cols = W, rows = H, seed = 777, land = Land, meadow = plaza - new Vector2(0.5f, 0.5f) };
            shape.curves.Add((new Vector2(east.x + 0.5f, east.y + 0.5f), plaza, 0.04f, 1.0f));
            shape.curves.Add((plaza + new Vector2(-2.2f, 0), plaza + new Vector2(2.2f, 0), 0, -3.6f));
            shape.curves.Add((plaza, new Vector2(north.x + .5f, north.y + .5f), 0, StreetWidth));
            foreach (var h in Houses)
            {
                // Swing south of the lamp tile (11,8) on the approach to Granny's door.
                bool shop = h.npc == "granny";
                shape.curves.Add((plaza, new Vector2(h.sx + .5f, h.sy + .5f), shop ? -.15f : .1f, shop ? StreetWidth : .9f));
            }
            return shape;
        }

        public static (Vector2Int east, Vector2Int north) Bridges()
        {
            int row = H / 2, ex = W - 1; while (!Land(ex, row)) ex--;
            int bx = W / 2, by = 0; while (!Land(bx, by)) by++;
            return (new Vector2Int(ex, row), new Vector2Int(bx, by));
        }

        public static string ScheduledPlace(string npc, int clock) => (npc, TownLines.Period(clock)) switch
        {
            ("granny", "morning") => "basket", ("granny", "evening") => "fountain",
            ("ali", "morning") => "works", ("ali", "day") => "north", ("ali", "evening") => "plaza",
            ("lumi", "morning") => "fountain", ("lumi", "evening") => "telescope", _ => "porch"
        };

        internal readonly struct Waypoint
        {
            public readonly string place;
            public readonly Vector3 pos;
            public readonly Quaternion facing;
            public Waypoint(float x, float y, string place = null, float yaw = 0)
            {
                pos = HomeIslandLayout.TileToWorld(x, y); this.place = place; facing = Quaternion.Euler(0, yaw, 0);
            }
        }

        // 12-05 (polish): adjoining points share a clear stretch of path. Leave room beside each prop for its own action.
        Waypoint[] Route(House h)
        {
            if (h.npc == "granny") return new Waypoint[] {
                new(h.sx - 1.35f, h.sy, "porch", 112), new(h.sx + .45f, h.sy + .68f, "basket", 37),
                new(11.5f, 10), new(14.45f, 10.65f, "fountain", 86) };
            if (h.npc == "ali") return new Waypoint[] {
                // 12-05 R9 (review: "Ali stands with his back to us, nose to his door"): at his post he faces down the path the
                // visitors come up, a little to the right: face to the camera, smiling at whoever arrives.
                new(h.sx + 2.4f, h.sy + .5f, "works", 160), new(24, 9.8f), new(19.2f, 9.5f, "plaza", -111),   // 建议
                new(19, 7), new(northTile.x + 1.5f, northTile.y + 1.2f, "north", -51) };
            return new Waypoint[] {
                new(h.sx + 1.45f, h.sy + .15f, "porch", -20), new(h.sx - 2, h.sy + .5f, "telescope", 107),
                new(14.75f, 11.4f, "fountain", 62) };
        }

        void Awake()
        {
            (bridgeTile, northTile) = Bridges();
            spots.Add(new Spot { kind = "home", verb = "回家", label = "吊桥 · 过桥回家", pos = HomeIslandLayout.TileToWorld(bridgeTile.x + 0.55f, bridgeTile.y) });
            var people = FindObjectsByType<NpcIdle>(FindObjectsSortMode.None);
            foreach (var h in Houses)
            {
                var n = GameData.Npcs[h.npc];
                var spot = new Spot { kind = "npc", key = h.npc, verb = "聊天", label = $"{n.name} · {n.role}", pos = HomeIslandLayout.TileToWorld(h.sx, h.sy) };
                spots.Add(spot);
                var actor = System.Array.Find(people, p => p.gameObject.scene == gameObject.scene && p.name.EndsWith("_" + h.npc, System.StringComparison.Ordinal));
                int seat = System.Array.IndexOf(ResidentKeys, h.npc);
                if (seat >= 0 && actor) residents[seat] = actor.transform;
                if (!actor || !walk) continue;
                // 12-05 (polish): the baked obstacle was the stationary resident. SolidBody now follows their feet.
                walk.Unblock(h.sx, h.sy);
                actor.SetRoute(spot, this, Route(h));
            }
            spots.Add(new Spot { kind = "north", verb = "修桥", label = "断桥 · 需要修理", pos = HomeIslandLayout.TileToWorld(northTile.x, northTile.y) });
            lighthouse = new Spot { kind = "lighthouse", pos = HomeIslandLayout.TileToWorld(northTile.x, northTile.y - 1.5f) };
            // the crates right of Granny's door, the workbench right of Ali's, the telescope on Lumi's porch (models' own props)
            var g = Houses[0]; var a = Houses[1]; var l = Houses[2];
            spots.Add(new Spot { kind = "basket", verb = "卖菜", label = "果蔬筐", pos = HomeIslandLayout.TileToWorld(g.sx + 1.4f, g.sy - .6f) });
            spots.Add(new Spot { kind = "fountain", verb = "许愿", label = "喷泉 · 每天许一个愿", pos = HomeIslandLayout.TileToWorld(W / 2f - .5f, H / 2f - .5f) });
            spots.Add(new Spot { kind = "works", verb = "看工程", label = "阿栗的工作台 · 小镇工程和工具升级", pos = HomeIslandLayout.TileToWorld(a.sx + 1.4f, a.sy - .6f) });
            spots.Add(new Spot { kind = "telescope", verb = "观察", label = "露米的望远镜 · 宠物图鉴", pos = HomeIslandLayout.TileToWorld(l.sx - 1f, l.sy + .8f) });
            if (noticeBoard)
            {
                spots.Add(new Spot { kind = "notice", verb = "看工程", label = "广场告示板 · 小镇重建", pos = noticeBoard.position });
                bridgePennant = noticeBoard.Find("桥旗");
                lighthousePennant = noticeBoard.Find("灯塔旗");
                // 12-05 (GPT prop review #11: "its little beige notices merge into the backing"): the face reused the
                // cottage's furniture-sketch board, squashed onto the wider card. It gets its own picture: two big ivory
                // plans (the bridge, the lighthouse) and a red seal that read from across the plaza.
                var face = Resources.Load<Texture2D>("Textures/Town/rebuild_board");
                if (face)
                    foreach (var r in noticeBoard.GetComponentsInChildren<MeshRenderer>(true))
                        if (r.sharedMaterial && r.sharedMaterial.name.StartsWith("BoardMat"))
                        {
                            boardFace = new Material(r.sharedMaterial) { name = "Town board face" };
                            boardFace.SetTexture("_BaseMap", face); r.sharedMaterial = boardFace;
                        }
            }
        }

        public override bool CanStand(Vector3 p) => !walk || walk.FootFits(p);
        public override Vector3 ArrivePoint(GameState s) => HomeIslandLayout.TileToWorld(bridgeTile.x - 1.35f, bridgeTile.y);

        public override IEnumerable<Spot> MapSpots()
        {
            foreach (var s in spots) yield return s;
            if (Progress.Of(S).bridge) yield return LighthouseSpot();
            if (guardian) yield return guardianSpot;
        }

        void Start()
        {
            Session.Changed += RefreshTower; RefreshTower();
            HangChimes();
            // 12-13 (QX-S, save/flow): A read-only preview must not start a photo checkpoint that can never be saved.
            if (!GameSession.Store.ReadOnly && S.world.lighthouseBossDone && S.world.endingPhotoDay > 0 && S.world.endingPhotoJpeg == null) ShowEnding(true);
        }

        void HangChimes()
        {
            foreach (var h in Houses)
                foreach (int side in new[] { -1, 1 })
                {
                    // 12-05 (polish): the three models have different overhangs; the lab faces north.
                    float depth = h.npc switch { "granny" => 1.91f, "ali" => 1.36f, _ => side < 0 ? -1.56f : -1.05f };
                    float height = h.npc switch { "granny" => 2.05f, "ali" => 2.78f, _ => 1.91f };
                    // 12-13 (QW, owner feedback): Register only the eaves. The two street lamps have independent supports.
                    var hinge = AddChime(HomeIslandLayout.TileToWorld(h.sx + side * 1.05f, h.y + (h.h - 1) * .5f + depth) + Vector3.up * height);
                    EaveChimes.Add((h.model, hinge));
                }
            foreach (int side in new[] { -1, 1 })
            {
                var post = HomeIslandLayout.TileToWorld(W / 2f - .5f + side * 5.5f, H / 2f - .5f - side * 3) + Vector3.up * 1.48f;
                var arm = Vector3.right * (-side * .30f);
                PropFx.Piece(transform, "风铃挂臂", transform.InverseTransformPoint(post + arm * .5f), new Vector3(.35f, .05f, .06f), new Color(.56f, .38f, .24f));
                AddChime(post + arm);
            }
            if (bridgeChime) chimes.Add(bridgeChime);
        }

        // 12-13 (QW, owner feedback): Return the existing pivot so a cut takes every piece with it.
        Transform AddChime(Vector3 hook)
        {
            var pivot = PropFx.Child(transform, "风铃", transform.InverseTransformPoint(hook));
            chimes.Add(pivot);
            var brass = new Color(.86f, .67f, .34f);
            // 12-13 (QW, owner feedback): Follow the bridge bell's brass rail and row of tubes. Keep the existing cheap cylinders. 建议
            PropFx.Piece(pivot, "吊线", Vector3.down * .23f, new Vector3(.014f, .46f, .014f), brass);
            PropFx.Piece(pivot, "铜盖", Vector3.down * .12f, new Vector3(.28f, .045f, .135f), brass, PrimitiveType.Cylinder);
            for (int i = 0; i < 4; i++)
            {
                float length = .21f + i * .036f;
                var at = new Vector3((i - 1.5f) * .06f, -.15f - length * .5f, 0);
                PropFx.Piece(pivot, "黄铜管", at, new Vector3(.037f, length * .5f, .037f), brass, PrimitiveType.Cylinder);
            }
            // 12-13 (QW, owner feedback): Match the bridge's warm paper and keep the upper end on the cord. 建议
            PropFx.Piece(pivot, "纸签", Vector3.down * .52f, new Vector3(.081f, .14f, .012f), new Color(.81f, .46f, .35f));
            return pivot;
        }

        void Update()
        {
            if (!Session || !Session.player) return;
            if (guardian && !posing) RestGuardian();
            if (windDay != S.day)
            {
                windDay = S.day;
                sway = Weather.Of(S, windDay) switch { "rain" => 13f, "cloudy" => 9f, _ => 5f };
            }
            int nearby = 0;
            var player = Session.player.position;
            for (int i = 0; i < chimes.Count; i++)
            {
                var hinge = chimes[i];
                float phase = Time.time * 1.7f + i * 1.39f;
                hinge.localRotation = Quaternion.Euler(.35f * sway * Mathf.Cos(phase), 0, sway * Mathf.Sin(phase));
                var d = player - hinge.position;
                if (d.x * d.x + d.z * d.z <= 4f) nearby |= 1 << i;
            }
            // 12-05 (polish): one passing sound for the whole plaza; standing below a bell doesn't keep ringing it.
            if ((nearby & ~nearChimes) != 0 && !Session.Clock.Paused && TryCue("chime", 6f)) UI.GameAudio.Play("chime", .35f);
            nearChimes = nearby;
        }

        // 12-05 (polish): a quick trip over the bridge mustn't reset the bells or the residents' greetings.
        internal bool TryCue(string key, float seconds)
        {
            var due = cooldowns.GetOrCreateValue(S);
            if (due.TryGetValue(key, out float until) && Time.unscaledTime < until) return false;
            due[key] = Time.unscaledTime + seconds;
            return true;
        }

        void OnDestroy() { if (Session) Session.Changed -= RefreshTower; if (boardFace) Destroy(boardFace); }
        Material boardFace;

        void RefreshTower()
        {
            var w = Progress.Of(S);
            if (bridgePennant) bridgePennant.gameObject.SetActive(w.bridge);
            if (lighthousePennant) lighthousePennant.gameObject.SetActive(w.lighthouseLit);
            if (!w.bridge && !w.lighthouseBossDone) return;
            if (!tower)
            {
                var root = PropFx.Child(transform, "雾林灯塔", transform.InverseTransformPoint(lighthouse.pos));
                tower = LighthouseView.Place(root, w.lighthouseLit);
            }
            else if (windowLit != w.lighthouseLit) tower.SetLit(w.lighthouseLit);
            windowLit = w.lighthouseLit;
            if (w.lighthouseBossDone && !guardian) PlaceGuardian();
        }

        Spot LighthouseSpot()
        {
            var w = Progress.Of(S);
            if (shownStep != w.lighthouseStep)
            {
                shownStep = w.lighthouseStep;
                // 12-13 (QX-S, save/flow): Keep even an inconsistent live state from indexing past the repair captions.
                if (!w.lighthouseLit)
                {
                    var steps = Lighthouse.Text.repair_steps;
                    lighthouse.label = shownStep >= 0 && shownStep < steps.Length ? "雾林灯塔 · " + steps[shownStep].title : "雾林灯塔";
                }
            }
            if (w.lighthouseBossDone) { lighthouse.label = "灯塔 · 灯光温暖"; lighthouse.verb = "等待"; }
            else if (w.lighthouseLit)
            {
                bool night = Lighthouse.CanStart(S);
                lighthouse.label = night ? "雾林灯塔 · 灯塔破雾" : "等天黑再来，灯光才看得见";
                lighthouse.verb = night && !telling ? "驱散浓雾" : "等待";
            }
            else lighthouse.verb = telling ? "等待" : "修灯塔";
            return lighthouse;
        }

        public override Spot CurrentSpot(Vector3 p)
        {
            if (guardian && Vector2.Distance(new Vector2(p.x, p.z), new Vector2(guardianSpot.pos.x, guardianSpot.pos.z)) < InteractRange &&
                (p - guardianSpot.pos).sqrMagnitude < (p - lighthouse.pos).sqrMagnitude) return guardianSpot;
            Spot best = null; float bestD = InteractRange;
            foreach (var s in spots)
            {
                // the fountain's basin keeps the hero ~1.2 m from its centre, and Lumi stands just south of it
                float d = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(s.pos.x, s.pos.z)) - (s.kind == "npc" ? 0.25f : s.kind == "fountain" ? 0.5f : 0);
                if (s.kind == "home" && d > 1.12f) continue;
                if (d < bestD) { bestD = d; best = s; }
            }
            if (best?.kind == "north" && (S.world?.bridge ?? false)) { best.verb = "祈愿"; best.label = "星光之桥 · 每天一次祈愿"; }
            // 12-05 (WP-3B): the walk mesh ends at the shore. The tower is in reach only on the north lip of the wish spot.
            if (Progress.Of(S).bridge && (best == null || best.kind == "north") &&
                Vector2.Distance(new Vector2(p.x, p.z), new Vector2(lighthouse.pos.x, lighthouse.pos.z)) < InteractRange)
                return LighthouseSpot();
            if (best?.kind == "basket")
            {
                string crop = Errands.BasketCrop(S); int left = Errands.BasketLeft(S);
                best.label = crop == null ? "果蔬筐" : left <= 0 ? "果蔬筐 · 今天收满了，明天再来"
                    : $"果蔬筐 · 今天收{GameData.Item(crop).name} {Errands.BasketPrice(S)}/个（还收 {left} 个）";
            }
            if (best?.kind == "fountain") best.label = Errands.WishedToday(S) ? "喷泉 · 今天许过愿了" : "喷泉 · 每天许一个愿";
            return best;
        }

        public override string Act(Spot s)
        {
            switch (s.kind)
            {
                case "home": Session.GoTo("home"); return null;
                case "npc": return "talk:" + s.key;
                case "guardian": GreetGuardian(); return null;
                case "lighthouse":
                {
                    var w = Progress.Of(S);
                    if (telling || !w.bridge || w.lighthouseBossDone) return null;
                    if (w.lighthouseLit) { if (Lighthouse.CanStart(S)) Session.StartBossBattle(); return null; }
                    bool delivered = Lighthouse.TryDeliver(S, out var line);
                    if (delivered) { Session.Save(); UI.GameAudio.Play(w.lighthouseLit ? "sparkle" : "craft"); }
                    if (line != null) StartCoroutine(Tell(delivered && w.lighthouseLit ? new[] { line }.Concat(Lighthouse.Text.intro) : new[] { line }));
                    return null;
                }
                case "north":
                    if (!(S.world?.bridge ?? false)) return "repair";
                    var gift = Progress.ClaimBridgeGift(S);
                    // 12-13 (QX-S, save/flow): The bridge reward can also go directly to home storage.
                    Session.Say(gift == null ? "今天已经许过愿啦，明天再来吧" : $"星光祈愿：四叶草 +{gift.clover}" +
                        (gift.seed != null ? $"，{GameData.Item(gift.seed).name} ×1" : "") + (gift.stored ? "（已送至家园仓库）" : ""));
                    return null;
                case "basket":
                {
                    var r = Errands.SellToBasket(S);
                    string name = r.crop != null ? GameData.Item(r.crop).name : "作物";
                    if (r.ok) { Session.Say("铃奶奶：" + TownLines.Fill(TownLines.Pick(S, "basket.sold", "收下 {n}{unit}{item}：四叶草 +{clover}"), r.crop, r.n, r.clover)); UI.GameAudio.Play("coin"); Session.Save(); }
                    else Session.Say(r.reason == "full" ? TownLines.Pick(S, "basket.full", "今天的果蔬筐收满啦，明天再来")
                        : TownLines.Fill(TownLines.Pick(S, "basket.none", "今天收{item}，背包里还没有哦"), r.crop));
                    return null;
                }
                case "fountain":
                {
                    var w = Errands.MakeWish(S);
                    if (w == null) { Session.Say("今天已经许过愿了，明天再来吧"); return null; }
                    UI.GameAudio.Play("sparkle"); Impact.Puff(s.pos + Vector3.up * .9f, "crystal", .35f);
                    Session.Say(w.item != null ? TownLines.Fill(TownLines.Pick(S, "wish.item", "你许了个愿……{item} ×{n}"), w.item, w.n)
                        : TownLines.Fill(TownLines.Pick(S, "wish.clover", "你许了个愿……四叶草 +{n}"), null, w.clover));
                    Session.Save();
                    return null;
                }
                case "notice":
                case "works": return "works";
                case "telescope": return "dex";
            }
            return null;
        }

        IEnumerator Tell(IEnumerable<string> lines)
        {
            telling = true;
            yield return null;   // 12-05 (WP-3B): let action notifications and the result card finish before the story.
            foreach (var line in lines)
            {
                for (int start = 0; start < line.Length;)
                {
                    while (Session.Clock.Paused) yield return null;
                    // 12-05 (WP-3B): the shared toast fits one line. Keep every word, breaking at punctuation if possible.
                    int count = System.Math.Min(20, line.Length - start);
                    if (start + count < line.Length)
                        for (int i = count - 1; i >= 6; i--)
                            if ("，。！？；：、".Contains(line[start + i])) { count = i + 1; break; }
                    Session.Say(line.Substring(start, count)); start += count;
                    yield return new WaitForSecondsRealtime(1.95f);
                }
            }
            telling = false;
        }
    }
}
