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
        float sway, bellImpulse;
        Vector2Int bridgeTile, northTile;
        Spot lighthouse;
        LighthouseView tower;
        int shownStep = -1;
        bool telling, windowLit;
        internal bool ReadingLampIntro { get; private set; }
        // 12-13 (QX-N, numbers/story): Only the residents with patrols have marks, speech bubbles and photo seats.
        readonly Transform[] residents = new Transform[ResidentKeys.Length];
        readonly WorldTag[] chatter = new WorldTag[ResidentKeys.Length];
        readonly float[] hushAt = new float[ResidentKeys.Length];
        Spot north, observation, carpenter;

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
            HouseKit.Town();      // 12-23 (Claude): the three houses, the fountain and the lamps of the prop kit
            var ways = GameObject.Find("Props");
            if (ways)
            {
                HouseKit.Span(ways.transform.Find("rope bridge"), HomeIslandLayout.TileToWorld(bridgeTile.x + .5f, bridgeTile.y), Vector3.right, false);
                HouseKit.Span(ways.transform.Find("broken bridge"), HomeIslandLayout.TileToWorld(northTile.x, northTile.y - .5f), Vector3.forward, true);
            }
            HouseKit.Grove(walk);
            // The old upright mist cards cut through the grass. Leave the moving cloud layer below the cliff.
            var bank = GameObject.Find("北桥对岸");
            if (bank && bank.scene == gameObject.scene)
            {
                northBank = bank.transform;
                foreach (Transform piece in northBank.parent)
                    if (piece.name == "bridgehead mist") piece.gameObject.SetActive(false);
            }
            spots.Add(new Spot { kind = "home", verb = "回家", label = "吊桥 · 过桥回家", pos = HomeIslandLayout.TileToWorld(bridgeTile.x + 0.55f, bridgeTile.y) });
            var people = FindObjectsByType<NpcIdle>(FindObjectsSortMode.None);
            foreach (var h in Houses)
            {
                var n = GameData.Npcs[h.npc];
                var spot = new Spot { kind = "npc", key = h.npc, verb = "聊天", label = $"{n.name} · {n.role}", pos = HomeIslandLayout.TileToWorld(h.sx, h.sy) };
                spots.Add(spot);
                // 12-13 (QX-N, numbers/story): Keep Ali's interaction anchored to the escorted actor while patrol is suspended.
                if (h.npc == "ali") carpenter = spot;
                var actor = System.Array.Find(people, p => p.gameObject.scene == gameObject.scene && p.name.EndsWith("_" + h.npc, System.StringComparison.Ordinal));
                int seat = System.Array.IndexOf(ResidentKeys, h.npc);
                if (seat >= 0 && actor) residents[seat] = actor.transform;
                if (!actor || !walk) continue;
                // 12-05 (polish): the baked obstacle was the stationary resident. SolidBody now follows their feet.
                walk.Unblock(h.sx, h.sy);
                actor.SetRoute(spot, this, Route(h));
            }
            // 12-13 (QX-N, numbers/story): Use the existing reachable shore, not a point across the broken bridge.
            north = new Spot { kind = "north", verb = "修桥", label = "断桥 · 需要修理", pos = HomeIslandLayout.TileToWorld(northTile.x, northTile.y) };
            spots.Add(north);
            observation = new Spot { kind = "look", verb = "看一眼", label = "雾里的微光", key = "lumi_shadecat", pos = north.pos };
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
                    var hook = HouseKit.Hooks(h.model);
                    var hinge = AddChime(hook != null ? hook[side < 0 ? 0 : 1] : HomeIslandLayout.TileToWorld(h.sx + side * 1.05f, h.y + (h.h - 1) * .5f + depth) + Vector3.up * height);
                    EaveChimes.Add((h.model, hinge));
                }
            foreach (int side in new[] { -1, 1 })
            {
                var post = HomeIslandLayout.TileToWorld(W / 2f - .5f + side * 5.5f, H / 2f - .5f - side * 3) + Vector3.up * 1.48f;
                var arm = Vector3.right * (-side * .30f);
                // 12-23 (Claude): the arm of the kit reaches away from the lantern, which hangs on the side of the plaza
                if (KitMesh.Has("chime_arm"))
                {
                    var foot = HomeIslandLayout.TileToWorld(W / 2f - .5f + side * 5.5f, H / 2f - .5f - side * 3) + Vector3.up * 1.40f;
                    var beam = KitMesh.Place("chime_arm", transform, foot, side > 0 ? 180 : 0, 1, "风铃挂臂").transform; AddChime(beam.TransformPoint(new Vector3(-.34f, -.02f, 0))); continue;
                }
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
            // 12-23 (Claude): the small brother of the big chime under the north gate
            if (KitMesh.Has("chime_0")) { KitMesh.Place("chime_0", pivot, pivot.position, 0, .62f, "bells"); return pivot; }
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
            // 12-13 (QX-N, numbers/story): Both scene routines yield only whole frames. Stage roots and camera before any screenshot coroutine.
            if (endingRoutine != null) endingRoutine.MoveNext();
            else if (storyRoutine != null) storyRoutine.MoveNext();
            if (!Session || !Session.player) return;
            if (guardian && !posing) RestGuardian();
            // 12-13 (QX-N, numbers/story): Stage movements before camera capture and never compete with the result or a menu.
            for (int i = 0; i < chatter.Length; i++)
                if (chatter[i] && hushAt[i] > 0 && Time.time >= hushAt[i]) Silence(i);
            if (!Session.Clock.Paused && !telling && !posing && endingRoutine == null && storyRoutine == null &&
                Session.Area == this && !GameSession.Store.ReadOnly) TownStep();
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
                // 12-13 (QX-N, numbers/story): The bridge bell cannot sound while the player is still hanging it.
                if (!hinge || !hinge.gameObject.activeInHierarchy) continue;
                float phase = Time.time * 1.7f + i * 1.39f;
                float kick = hinge == bridgeChime ? bellImpulse : 0;
                hinge.localRotation = Quaternion.Euler(.35f * sway * Mathf.Cos(phase), 0, sway * Mathf.Sin(phase) + kick);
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
            // 12-13 (QX-N, numbers/story): Reuse patrol entry and cooldown. Suppress the ordinary bubble for this one greeting.
            int index = System.Array.IndexOf(ResidentKeys, key);
            if (index < 0 || !residents[index]) return true;
            // 12-23 (Claude): first a memory at two and four hearts, then whatever the player has just done, then the lines of the hour
            if (escort == null && storyRoutine == null && TownMoments.Say(S, key) is { } seen) { Speak(index, seen); return false; }
            if (escort == null && storyRoutine == null && TownMoments.Memory(S, key) is { } memory) { StartCoroutine(Tell(index, memory)); return false; }
            if (Town.Greeting(S, key, null) is string line)
            {
                Speak(index, line);
                return false;
            }
            return true;
        }

        void OnDestroy() { if (Session) Session.Changed -= RefreshTower; if (boardFace) Destroy(boardFace); }
        Material boardFace;

        Transform northBank;
        internal Vector3 BridgeApproach => north.pos + Vector3.forward * .2f;
        internal Vector3 TowerFoot => tower ? tower.transform.position : lighthouse.pos;
        internal Vector3 GuardianAt => guardian ? guardian.position : north.pos;

        // Keep the reachable repair prompt at the gate. Only the tower and its perch belong on the far bank.
        Vector3 RestoreSpan()
        {
            var start = north.pos + Vector3.forward * .5f;
            var landing = northBank ? northBank.position : start + Vector3.forward * 4.325f;
            var intact = GameObject.Find("Props/rope bridge");
            var broken = GameObject.Find("Props/broken bridge");
            if (intact && broken && northBank)
            {
                if (!HouseKit.Restored(broken.transform.parent, start))
                {
                    var span = Instantiate(intact, broken.transform.parent);
                    span.name = "北桥 · 已修复";
                    span.transform.rotation = Quaternion.Euler(0, -90, 0) * intact.transform.rotation;
                    var hull = ModelLibrary.Bounds(span);
                    var middle = (start + landing) * .5f;
                    span.transform.position += new Vector3(middle.x - hull.center.x, -.26f - hull.min.y, middle.z - hull.center.z);
                }
                broken.SetActive(false);
                foreach (Transform piece in northBank.parent)
                    if (piece.name is "broken stringer" or "far broken plank") piece.gameObject.SetActive(false);
            }
            return landing + Vector3.forward * LighthouseView.BankInset;
        }

        void RefreshTower()
        {
            var w = Progress.Of(S);
            // 12-13 (QX-N, numbers/story): Hide the whole hanging assembly during the twist, retaining repaired legacy bridges.
            if (bridgeChime) bridgeChime.gameObject.SetActive(Guide.Stat(S, "bridgePending") == 0);
            if (bridgePennant) bridgePennant.gameObject.SetActive(w.bridge);
            if (lighthousePennant) lighthousePennant.gameObject.SetActive(w.lighthouseLit);
            if (!w.bridge && !w.lighthouseBossDone) return;
            if (!tower)
            {
                north.verb = "祈愿";
                north.label = "星光之桥 · 每天一次祈愿";
                var root = PropFx.Child(transform, "雾林灯塔", transform.InverseTransformPoint(RestoreSpan()));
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
            // 12-13 (QX-N, numbers/story): Keep old party orders intact and let the nearest target win in the overlap by the guardian.
            if (!telling && Goals.CanObserve(S, observation.key, north.kind, FlatDistance(p, north.pos))
                && (!guardian || FlatDistance(p, north.pos) <= FlatDistance(p, guardianSpot.pos))) return observation;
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
                // 12-13 (QX-N, numbers/story): Revalidate distance and time on the tap, not just when the hint appeared.
                case "look":
                    if (s != observation || !Session.player || CurrentSpot(Session.player.position) != observation) return null;
                    var caption = Town.Look(S, observation.key, north.kind, FlatDistance(Session.player.position, north.pos));
                    if (caption != null) { Session.Save(); StartCoroutine(Tell(caption.Split('\n'))); }
                    return null;
                case "guardian": GreetGuardian(); return null;
                case "lighthouse":
                {
                    var w = Progress.Of(S);
                    if (telling || !w.bridge || w.lighthouseBossDone) return null;
                    if (w.lighthouseLit) { if (Lighthouse.CanStart(S)) Session.StartBossBattle(); return null; }
                    bool delivered = Lighthouse.TryDeliver(S, out var line);
                    if (delivered) { Session.Save(); UI.GameAudio.Play(w.lighthouseLit ? "sparkle" : "craft"); }
                    if (line != null)
                    {
                        ReadingLampIntro = delivered && w.lighthouseLit;
                        StartCoroutine(Tell(ReadingLampIntro ? new[] { line }.Concat(Lighthouse.Text.intro) : new[] { line }));
                    }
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

        // 12-13 (QX-N, numbers/story): Keep short loose dialogue in world space. The same bubble is cleared on interruption. 建议
        static float FlatDistance(Vector3 a, Vector3 b) => Vector3.ProjectOnPlane(a - b, Vector3.up).magnitude;
        string PetLine(string text)
        {
            var lead = S.party.Count > 0 ? S.Pet(S.party[0]) : null;
            return text.Replace("{pet}", lead == null ? "小伙伴" : PetMath.DisplayName(lead));
        }
        void Speak(int i, string text)
        {
            if (!chatter[i]) chatter[i] = WorldTag.Bubble(residents[i], 1.30f);
            chatter[i].SetMood(text, PropFx.Cream);
            hushAt[i] = Time.time + Beat;
            var life = residents[i].GetComponentInChildren<CharacterLife>();
            if (!life || string.IsNullOrEmpty(text)) return;
            if (i == Ali && escort != null)
            {
                // The last receipt holds the walk on the next frame, so start the line here.
                if (GaleFx.MotionReduced()) return;
                life.StoryLook(Session.player.position + Vector3.up, true);
                life.SpeakLine(text);
            }
            else life.Greet(text, hushAt[i]);
        }
        // Three lines one after another over the resident's head, for as long as the player stays to listen.
        System.Collections.IEnumerator Tell(int i, string[] lines)
        {
            foreach (var line in lines)
            {
                if (storyRoutine != null || escort != null || !residents[i]) yield break;
                Speak(i, line);
                float until = Time.time + Beat + .15f;
                while (Time.time < until) yield return null;
            }
        }
        void Silence(int i)
        {
            if (chatter[i]) chatter[i].SetMood(null, PropFx.Cream);
            hushAt[i] = 0;
        }

        // 12-13 (QX-N, numbers/story): Resume an interrupted walk from the next unsaid line. Use a short trail of walkable player positions. 建议
        Guest escort;
        readonly Queue<Vector3> trail = new();
        Vector3 lastTrail;
        float walkStart;
        bool approachingBridge;
        const int Ali = 1;
        void EndEscort()
        {
            if (escort == null) return;
            Silence(Ali);
            escort.Restore();
            carpenter.pos = escort.origin;
            escort = null;
            trail.Clear();
        }
        // 12-13 (QX-N, numbers/story): Rejoin the player via free tile centres when a sampled trail clips the fountain corner.
        void RouteEscort(Vector3 destination)
        {
            trail.Clear();
            var here = escort.actor.position;
            var tile = IslandWalkMap.TileAt(here);
            var centre = HomeIslandLayout.TileToWorld(tile.x, tile.y);
            if (CanStand(centre)) trail.Enqueue(centre);
            foreach (var p in Approach(centre, destination).Skip(1)) trail.Enqueue(p);
            lastTrail = destination;
        }

        void Escort()
        {
            var hero = Session.player.position;
            if (escort == null)
            {
                var actor = residents[Ali];
                if (!actor) return;
                escort = new Guest { actor = actor, key = "ali", path = new List<Vector3>() };
                escort.Begin();
                // 12-13 (QX-N, numbers/story): If Ali is at his noon stop, invite a short detour instead of handing out a stationary trial.
                walkStart = FlatDistance(hero, north.pos);
                approachingBridge = false;
                // 12-13 (QX-N, numbers/story): Noon starts right beside the destination. Recompute this hint on each arrival. 建议
                Guide.Stats(S).Remove("aliWalkOut");
                if (Town.QuestStep(S, "ali_bag") == 0 && walkStart < Town.WalkOut)
                {
                    Guide.Stats(S)["aliWalkOut"] = 1;
                    Speak(Ali, "先陪我往广场走几步，再折回桥头吧！");
                }
                RouteEscort(hero);
            }
            var body = escort.actor;
            bool finished = Town.QuestState(S, "ali_bag") == "done";
            if (finished && hushAt[Ali] > 0) return;
            if (finished && trail.Count == 0) { EndEscort(); return; }
            if (!finished && FlatDistance(lastTrail, hero) >= .3f) { trail.Enqueue(hero); lastTrail = hero; }
            float remaining = FlatDistance(hero, north.pos);
            var from = body.position;
            // 12-13 (QX-N, numbers/story): Point back to the bridge as soon as the outward leg is long enough.
            if (walkStart < Town.WalkOut && remaining >= Town.WalkOut) Guide.Stats(S).Remove("aliWalkOut");
            walkStart = Mathf.Max(walkStart, remaining);
            bool near = remaining <= Town.QuestRadius;
            if (!near || finished) approachingBridge = false;
            if (near && !finished && !approachingBridge && FlatDistance(from, hero) <= 1.25f && FlatDistance(from, north.pos) > Town.QuestRadius)
            {
                // 12-13 (QX-N, numbers/story): Approach an unoccupied side of the ring rather than getting stuck behind a stationary player. 建议
                var side = north.pos + Vector3.right * (hero.x < north.pos.x ? .85f : -.85f);
                var goal = CanStand(side) ? side : north.pos;
                if (CanStand(goal))
                {
                    trail.Clear(); trail.Enqueue(goal);
                    approachingBridge = true;
                }
            }
            float gap = near ? .75f : 1.15f;
            // 12-22 (Claude): Fall in at the hero's own pace. A fixed 3.4 m/s made him lunge a step and wait, every other frame.
            float travel = Time.deltaTime * (finished || approachingBridge ? 2.4f : Mathf.Clamp((FlatDistance(body.position, hero) - gap) * 5, .6f, 3.4f));
            while (trail.Count > 0 && travel > 0 && (finished || approachingBridge || FlatDistance(body.position, hero) > gap))
            {
                var point = trail.Peek(); point.y = from.y;
                var next = Vector3.MoveTowards(body.position, point, travel);
                // 12-13 (QX-N, numbers/story): Never discard the last reachable waypoint or spend a frame retrying the same blocked step.
                if (!CanStand(next))
                {
                    RouteEscort(finished ? escort.origin : hero);
                    approachingBridge = false;
                    break;
                }
                travel -= Vector3.Distance(next, body.position);
                body.position = next;
                // MoveTowards spends the frame's remaining distance on a partial step.
                // A rounding residue can be too small to change the position again.
                if (next != point) break;
                trail.Dequeue();
                approachingBridge = false;
            }
            carpenter.pos = body.position;
            var delta = body.position - from;
            // Keep the same path and speed. Follow a corner with the shoulders, and face the player at a stop.
            bool moving = delta.sqrMagnitude > .000001f;
            var face = moving ? delta : Vector3.ProjectOnPlane(hero - body.position, Vector3.up);
            if (face.sqrMagnitude > .000001f)
                body.rotation = Quaternion.RotateTowards(body.rotation, Quaternion.LookRotation(face), (moving ? 540 : 210) * Time.deltaTime);
            if (escort.life) escort.life.StoryLook((moving ? body.position + face.normalized : hero) + Vector3.up, hushAt[Ali] > 0);
            if (escort.striding) NpcIdle.SetPace(escort.anim, "ali", delta.magnitude / Mathf.Max(Time.deltaTime, .001f), true);
            // 12-13 (QX-N, numbers/story): Include the actual heart change in the same single receipt as the recipe.
            if (finished || hushAt[Ali] > 0) return;
            // 12-13 (QX-N, numbers/story): Don't allocate quest results or scan the quest table at walking speed between milestones.
            float npcDistance = FlatDistance(body.position, north.pos);
            if (!Town.WalkReached(Guide.Stat(S, "step.ali_bag"), walkStart, remaining, npcDistance)) return;
            int before = Town.FriendOf(S, "ali");
            var result = Town.Accompany(S, "ali_bag", north.kind, walkStart, remaining, npcDistance);
            if (!result.ok) return;
            Speak(Ali, result.reaction);
            if (result.reward != null)
            {
                // 12-13 (QX-N, numbers/story): Return around the same obstacles and keep the hand-in gesture for the automatic receipt.
                RouteEscort(escort.origin);
                Session.player.GetComponent<Lingmu.Player.PlayerMover>()?.HandedIn();
                UI.GameAudio.Play("quest");
                var line = "完成「" + GameData.Quest("ali_bag").title + "」 " + UI.GameUI.QuestRewards(result.reward, false);
                Session.AfterAction(UI.GameUI.ResidentReceipt(S, "ali", before, line));
            }
            Session.Save();
        }

        // 12-13 (QX-N, numbers/story): Story and escort share residents. Never run two at once, or replay stale events in a cleared town. 建议
        IEnumerator storyRoutine;
        UI.GameUI storyUI;
        readonly List<Guest> visitors = new();
        bool storySkip, hanging, quietStory;
        void TownStep()
        {
            string key = null;
            Lighthouse.Beat[] beats = null;
            if (Guide.Stat(S, "bridgePending") > 0) { key = "bridgePending"; beats = Lighthouse.Text.bridge; }
            else if (Guide.Stat(S, "soupPending") > 0) { key = "soupPending"; beats = Lighthouse.Text.soup; }
            else if (Town.PrologueDue(S)) { key = "prologue"; beats = Lighthouse.Text.day2_town_prologue; }
            // 12-13 (QX-N, numbers/story): A v5 stone-and-crystal order never starts an automatic escort.
            else if (escort != null || (Town.QuestState(S, "ali_bag") == "active" && !Town.Legacy(S, GameData.Quest("ali_bag"))))
            { Escort(); return; }
            // 12-13 (QX-N, numbers/story): A cleared save without a dated victory has no next morning. Never take over an active pet greeting.
            else if (S.world.lighthouseBossDone && S.world.endingPhotoDay > 0 && S.day > S.world.endingPhotoDay &&
                guardian && Time.time >= happyUntil)
            {
                // 12-13 (QX-N, numbers/story): Let the first direct guardian tap speak before the sketch. Lumi can still invite the player herself.
                var p = Session.player.position;
                key = Town.EchoScene(S, FlatDistance(p, north.pos), greetings > 0 ? FlatDistance(p, guardianSpot.pos) : float.PositiveInfinity,
                    residents[2] ? FlatDistance(p, residents[2].position) : float.PositiveInfinity);
                if (key == "seaWatch") beats = Lighthouse.Text.granny_night_sea_watch;
                if (key == "sketch") beats = Lighthouse.Text.lumi_guardian_perch_sketch;
            }
            if (beats == null || !Camera.main) return;
            storyUI = FindAnyObjectByType<UI.GameUI>();
            if (storyUI && storyUI.isActiveAndEnabled) storyRoutine = TownStory(key, beats);
        }

        // 12-13 (QX-N, numbers/story): Frame the plaza or shore with the existing camera, leaving the actual player and save coordinates alone. 建议
        void GatherForStory(string key)
        {
            quietStory = GaleFx.MotionReduced();
            EndEscort();
            for (int i = 0; i < residents.Length; i++) Silence(i);
            bool soup = key == "soupPending";
            bool plaza = key == "prologue";
            Vector3 centre = plaza ? HomeIslandLayout.TileToWorld(W / 2f - .5f, H / 2f - .5f) : north.pos;
            ceremonyCamera = Camera.main;
            ceremonyOrbit = ceremonyCamera.GetComponent<Lingmu.Player.OrbitCamera>();
            orbitWasEnabled = ceremonyOrbit && ceremonyOrbit.enabled;
            if (ceremonyOrbit) ceremonyOrbit.enabled = false;
            var cameraTransform = ceremonyCamera.transform;
            startEye = cameraTransform.position; startRotation = cameraTransform.rotation;
            if (soup)
            {
                // Soup is served wherever the hand-in happened. Preserve the live trio and the player's camera side.
                soupHero = Session.player.GetComponentInChildren<CharacterLife>();
                soupGranny = residents[0] ? residents[0].GetComponentInChildren<CharacterLife>() : null;
                soupPet = Session.GetComponent<LeadPetFollower>()?.Actor;
                // Fix the left/right order at hand-off. A full swing toward the pet puts the cap
                // directly over Granny twice. Walk the pet onto the open side of this shot instead.
                var hero = Session.player.position;
                var across = residents[0] ? Vector3.ProjectOnPlane(residents[0].position - hero, Vector3.up).normalized : Vector3.zero;
                if (across.sqrMagnitude < .01f) across = cameraTransform.right;
                float side = Vector3.Dot(cameraTransform.right, across);
                var open = -Mathf.Sign(side) * cameraTransform.right;
                var mark = hero + open * 1.03f;
                if (quietStory)
                {
                    float arc = Mathf.Sign(side) * Mathf.Lerp(0, -58, Mathf.InverseLerp(.82f, 0, Mathf.Abs(side)));
                    soupOffset = Quaternion.Euler(0, arc, 0) * (startRotation * Vector3.back) * 4.35f;
                }
                else
                {
                    var back = Vector3.Cross(Vector3.up, across) * Mathf.Sign(side);
                    // Three-quarter view of the speaker. Bring the companion slightly forward
                    // so the traveller can look at it without turning away from the audience.
                    var lens = back * .90f - across * .436f;
                    soupOffset = lens * 3.64f + Vector3.up * 1.34f;
                    // Approach the bowl from the side facing the camera, within a head turn.
                    mark = hero + back * .70f + across * .77f;
                }
                if (soupPet) soupMark = soupPet.SafeNear(mark, soupPet.transform.position);
                return;
            }
            // Film the opening from the north side of the fountain. The lab occupies the entire southern sightline.
            cameraTransform.position = centre + new Vector3(0, 2.7f, plaza ? 7.15f : -7.6f);
            cameraTransform.LookAt(centre + Vector3.up * (plaza ? .8f : 1.33f));
            for (int i = 0; i < residents.Length; i++)
            {
                if (!residents[i] || (key == "sketch" && i != 2) || (key == "seaWatch" && i != 0) ||
                    (key == "bridgePending" && i == 0)) continue;
                var mark = centre + (plaza ? new Vector3((1 - i) * 1.65f, 0, 1.85f) :
                    new Vector3(i == Ali ? 1.4f : -1.4f, 0, -1.35f));
                var visitor = new Guest { key = ResidentKeys[i], actor = residents[i], path = new List<Vector3> { mark } };
                visitor.Begin(); visitors.Add(visitor);
                visitor.Walk(1.2f, key == "seaWatch" && tower ? Lantern : cameraTransform.position);
            }
        }

        CharacterLife soupHero, soupGranny;
        CompanionActor soupPet;
        Vector3 soupMark, soupOffset;
        internal Vector3? StoryLight { get; private set; }

        void SpeakLine(Transform speaker, string text)
        {
            if (!speaker || quietStory) return;
            var life = speaker.GetComponentInChildren<CharacterLife>();
            if (life) life.SpeakLine(text);
        }

        // Work in world space with the actual actors. The bell insert starts on the player's tap.
        void StageLine(string key, int line, Transform speaker, float t, Vector3 eye, Quaternion rotation)
        {
            var cam = ceremonyCamera.transform;
            bool plaza = key == "prologue", soup = key == "soupPending";
            bool insert = key == "bridgePending" && line == 2 && bridgeChime;
            bool reveal = key == "bridgePending" && line == 3;
            var centre = plaza ? HomeIslandLayout.TileToWorld(W / 2f - .5f, H / 2f - .5f) : north.pos;
            var point = speaker ? speaker.position + Vector3.up : centre + Vector3.up;
            float u = Mathf.SmoothStep(0, 1, t / Beat);
            var focus = centre + Vector3.up * (plaza ? .72f : 1.26f);
            var offset = new Vector3(0, 1.55f, plaza ? 6.55f : -6.72f);
            if (soup)
            {
                var hero = Session.player.position;
                if (soupPet)
                {
                    soupPet.Walk(soupMark, 2.35f, Time.deltaTime);
                    if ((soupPet.transform.position - soupMark).sqrMagnitude < .09f)
                        soupPet.Look(hero + Vector3.up, Time.deltaTime);
                }
                if (soupPet && line == 1) point = soupPet.transform.position + Vector3.up * .4f;
                else if (!speaker) point = hero + Vector3.up;
                // The first line holds the hand-off. Finish it before the pet turns up to sniff.
                float offer = line == 0 ? Mathf.SmoothStep(0, 1, t / .57f) * Mathf.SmoothStep(1, 0, (t - 1.02f) / .60f) : 0;
                float sip = line == 0 ? Mathf.SmoothStep(0, 1, (t - .49f) / .78f) * Mathf.SmoothStep(1, 0, (t - 1.69f) / .74f) : 0;
                if (soupGranny)
                {
                    // Follow the traveller's turn, then meet their eyes before speaking again.
                    float glance = line == 1 && soupPet ? 1 : 0;
                    if (!quietStory && glance > 0)
                        glance = Mathf.SmoothStep(0, 1, (t - .34f) / .39f) * Mathf.SmoothStep(1, 0, (t - 1.91f) / .54f);
                    soupGranny.StoryLook(Vector3.Lerp(hero + Vector3.up, point, glance), speaker == residents[0], offer);
                }
                if (soupHero)
                {
                    // A warm first sip, the pet's interruption, then a smile back at Granny.
                    var face = line == 1 && t < 1.36f ? CharacterLife.Reaction.Surprise
                        : line == 0 ? CharacterLife.Reaction.Neutral : CharacterLife.Reaction.Smile;
                    // Release the lip only after the rim starts descending. Use the same clock as the bowl.
                    float afterSip = line == 0 ? Mathf.Max(0, t - 1.94f) : 0;
                    soupHero.StoryLook(point, false, .08f + .92f * sip, face, afterSip);
                }
                var toward = Vector3.ProjectOnPlane(point - hero, Vector3.up);
                if (toward.sqrMagnitude > .01f && Session.player.TryGetComponent(out Lingmu.Player.PlayerMover mover))
                {
                    float speed = 3.8f;
                    if (!quietStory && line == 1 && soupPet)
                    {
                        // Only turn the feet if SafeNear had to put the pet beyond the neck's range.
                        float excess = Mathf.Max(0, Vector3.Angle(mover.Facing, toward) - 46);
                        speed = Mathf.Min(2.7f, 6 * Mathf.Deg2Rad * excess) * Mathf.SmoothStep(0, 1, t / .26f);
                    }
                    mover.FaceTowards(hero + Vector3.RotateTowards(mover.Facing, toward.normalized, speed * Time.deltaTime, 0), true);
                }
                var eyes = hero + Vector3.up * .86f;
                focus = Vector3.MoveTowards(eyes, Vector3.Lerp(eyes, point, .4f), .78f);
                offset = soupOffset;
                if (!quietStory && line != 1) focus.y -= .075f;
                if (!quietStory && line == 1 && soupPet)
                {
                    // Keep the cap and Granny separated even if SafeNear had to move the pet.
                    // A small push and tilt clear the lower caption without orbiting the cast.
                    var reach = Vector3.ClampMagnitude(toward, 1.1f);
                    focus = hero + Vector3.up * .63f + reach * .045f;
                    offset += reach * .23f;
                    offset.y = .89f;
                }
            }
            else if (insert)
            {
                // A damped first swing decays into the existing ambient wind on the same hinge.
                bellImpulse = 27f * Mathf.Exp(-1.65f * t) * Mathf.Sin(6.4f * t);
                point = focus = bridgeChime.position - Vector3.up * .54f;
                offset = Vector3.Lerp(new Vector3(-.45f, -.28f, -2.25f), new Vector3(.28f, -.24f, -2.85f), u);
            }
            else if (reveal || key == "seaWatch" || key == "sketch")
            {
                point = key == "sketch" && guardian ? guardian.position + Vector3.up : tower ? Lantern : centre + Vector3.up * 2.8f;
                // The speaker points beyond the arch. Separate the chime, doorway and lantern in projection.
                focus = centre + new Vector3(0, 1.32f, reveal ? 1.18f : .56f);
                offset = reveal ? new Vector3(-5.63f, 2.43f, -6.01f - .48f * u)
                    : key == "seaWatch" ? new Vector3(2.8f, 3.14f, -7.36f) : new Vector3(-1.08f, 2.68f, -7.58f);
            }
            else
            {
                // Let the framing follow the voice without panning all the way between the actors.
                focus.x += (point.x - centre.x) * .28f;
                offset.x = (centre.x - point.x) * .63f;
                if (plaza && !quietStory)
                {
                    offset.y = 1.28f;
                    offset.z = 5.72f;
                }
            }
            StoryLight = focus + new Vector3(.42f, 1.05f, plaza ? 3.12f : insert ? -1.45f : -3.12f);
            float blend = insert || reveal ? 1 : Mathf.SmoothStep(0, 1, t / (soup ? 1.16f : 1.68f));
            var facing = Quaternion.LookRotation(-offset);
            cam.SetPositionAndRotation(Vector3.Lerp(eye, focus + offset, blend), Quaternion.Slerp(rotation, facing, blend));

            foreach (var guest in visitors)
            {
                bool speaking = guest.actor == speaker;
                var at = guest.actor.position;
                var interest = speaking && !reveal && key != "seaWatch" && key != "sketch" ? cam.position : point;
                // Address the traveller first, glance toward the neighbour, then return to the group.
                if (plaza && speaking && !quietStory)
                {
                    var peer = guest.key == "ali" ? residents[2] : residents[Ali];
                    if (peer)
                    {
                        float aside = Mathf.SmoothStep(0, .49f, (t - .54f) / .71f)
                            * Mathf.SmoothStep(1, 0, (t - 1.74f) / .75f);
                        var head = at + Vector3.up;
                        interest = head + Vector3.Slerp((interest - head).normalized, (peer.position - at).normalized, aside);
                    }
                }
                if (guest.life) guest.life.StoryLook(interest, speaking);
                // The eyes lead. Keep the faces in three-quarter view while listening.
                var toward = Vector3.ProjectOnPlane(interest - at, Vector3.up);
                var front = Vector3.ProjectOnPlane(cam.position - at, Vector3.up);
                var heading = Vector3.Slerp(front.normalized, toward.normalized, speaking ? .32f : .50f);
                float rate = 92;
                if (plaza && !speaking && !quietStory)
                {
                    // Let the closer listener pick up a change of voice first. Eyes lead the shoulders.
                    float delay = Mathf.Min(.33f, .08f + .06f * Mathf.Abs(point.x - at.x));
                    rate *= Mathf.SmoothStep(0, 1, (t - delay) / .22f);
                }
                if (heading.sqrMagnitude > .001f)
                    guest.actor.rotation = Quaternion.RotateTowards(guest.actor.rotation, Quaternion.LookRotation(heading), Time.deltaTime * rate);
            }
        }

        // 12-13 (QX-N, numbers/story): Use the skippable caption UI and its normal close path. A skipped scene never repeats payment.
        IEnumerator TownStory(string key, Lighthouse.Beat[] beats)
        {
            try
            {
                if (!storyUI || Session.Clock.Paused || !Camera.main) yield break;
                storySkip = false;
                GatherForStory(key);
                storyUI.BeginEnding(() => storySkip = true);
                for (int i = 0; i < beats.Length && !storySkip; i++)
                {
                    // 12-13 (QX-N, numbers/story): The third bridge beat is an explicit tap. Back skips the flourish, never the paid repair. 建议
                    if (key == "bridgePending" && i == 2)
                    {
                        storyUI.CloseEnding();
                        bool hung = false;
                        hanging = true;
                        storyUI.Ask("北桥的风铃", "把铜风铃挂在桥柱上吧。", "挂上风铃", () => hung = true);
                        while (storyUI && storyUI.isActiveAndEnabled && Session.Clock.Paused) yield return null;
                        if (!storyUI || !storyUI.isActiveAndEnabled) yield break;
                        hanging = false;
                        if (!hung) break;
                        storyUI.BeginEnding(() => storySkip = true);
                        if (bridgeChime) bridgeChime.gameObject.SetActive(true);
                        UI.GameAudio.Play("chime");
                        Impact.Puff(bridgeChime ? bridgeChime.position - Vector3.up * .55f : north.pos + Vector3.up, "crystal", .45f);
                    }
                    if (!storyUI || !storyUI.isActiveAndEnabled) yield break;
                    var beat = beats[i];
                    int index = System.Array.IndexOf(ResidentKeys, beat.who);
                    var speaker = index >= 0 ? residents[index] : null;
                    if (!ceremonyCamera) yield break;
                    var eye = ceremonyCamera.transform.position;
                    var rotation = ceremonyCamera.transform.rotation;
                    if ((key == "prologue" && i == 0) || (key == "bridgePending" && i == 3))
                        foreach (var guest in visitors)
                            if (guest.actor == speaker && guest.anim && guest.anim.runtimeAnimatorController)
                                guest.anim.CrossFadeInFixedTime("happy", .16f, 0, 0);
                    SpeakLine(speaker, beat.text);
                    // The companion lifts its nose towards the bowl before the traveller notices.
                    bool sniffing = soupPet && i == 1 && !quietStory;
                    if (sniffing) soupPet.Gesture("stretch", .62f);
                    else if (soupPet && i == 1) soupPet.Love();
                    if (key == "sketch" && i == 1)
                    {
                        resting = null; happyUntil = Time.time + Beat;
                        PetClips.Guardian(guardianAnimator, "happy"); UI.GameAudio.Play("chime");
                    }
                    for (float t = 0; t < Beat && !storySkip; t += Time.deltaTime)
                    {
                        if (!storyUI || !storyUI.isActiveAndEnabled || !ceremonyCamera) yield break;
                        if (sniffing && t >= .70f)
                        {
                            sniffing = false;
                            if (soupPet) soupPet.Love();
                        }
                        StageLine(key, i, speaker, t, eye, rotation);
                        if (t == 0) storyUI.EndingCaption(PetLine(beat.text), speaker);
                        yield return null;
                    }
                }
                if (key == "bridgePending" || key == "soupPending") Guide.Stats(S).Remove(key);
                else Guide.Bump(S, key);
                RefreshTower();
                Session.Save();
            }
            finally { ReleaseStory(); }
        }
        // 12-13 (QX-N, numbers/story): Release the camera, actors and menu even if Unity stops the coroutine during a scene change.
        void ReleaseStory()
        {
            StoryLight = null;
            bellImpulse = 0;
            if (soupHero) soupHero.StoryLook(null, false);
            if (soupGranny) soupGranny.StoryLook(null, false);
            soupHero = null; soupGranny = null; soupPet = null;
            foreach (var guest in visitors) guest.Restore();
            visitors.Clear();
            if (ceremonyCamera)
            {
                ceremonyCamera.transform.SetPositionAndRotation(startEye, startRotation);
                if (ceremonyOrbit && orbitWasEnabled) { ceremonyOrbit.enabled = true; ceremonyOrbit.Snap(); }
            }
            ceremonyCamera = null; ceremonyOrbit = null;
            // 12-13 (QX-N, numbers/story): The bridge confirmation owns a different panel from the dialogue overlay.
            if (storyUI && Session && Session.Area == this)
            {
                if (hanging) storyUI.Close();
                else storyUI.CloseEnding();
            }
            hanging = false;
            storyUI = null; storyRoutine = null;
        }
        void StopTownStory()
        {
            // 12-13 (QX-N, numbers/story): ReleaseStory clears the iterator even when the trigger raced a scene change.
            if (storyRoutine != null) ReleaseStory();
            for (int i = 0; i < chatter.Length; i++) Silence(i);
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
                    // 12-13 (QX-N, numbers/story): Captured frames must retain the full caption.
                    yield return new WaitForSeconds(1.95f);
                }
            }
            telling = ReadingLampIntro = false;
        }
    }
}
