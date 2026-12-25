using System;
using System.Collections.Generic;
using System.Linq;
using Lingmu.Player;
using Lingmu.Rules;
using Lingmu.World;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Lingmu.Game
{
    public partial class HomeArea : Area
    {
        public override string Id => "home";
        const float InteractRange = 70f / GameSession.PxPerMeter;
        public static string LastSeed;
        public static Action<HomeArea, Spot> SeedPickRequested;
        public string PickedSeed { get; set; }
        public IslandWalkMap walk;
        public HomeIslandLayout Layout { get; private set; }
        Spot dockFishing, tipFishing, boarding;
        Vector3 pierCentre, plankApproach;
        PlayerMover mover;
        IslandShape shape;
        IslandTerrain terrain;
        // 12-12 (QT, precision round): Keep daily dig spots legible even after the lawn has been built.
        GrassField grass;
        readonly Dictionary<Spot, GameObject> mounds = new Dictionary<Spot, GameObject>();
        sealed class YardPet
        {
            public CompanionActor actor;
            public Vector3 den, seat, goal;
            public Core.Mulberry32 rng;
            public int day;
            public bool night, worked;
            public float chooseAt, greetAt, bestDistance, stalled;
        }
        // The shared model and particle helpers use Unity's global random state, also used for field catches.
        readonly struct PetVisualRandom : IDisposable
        {
            readonly UnityEngine.Random.State previous;
            public PetVisualRandom(int seed) { previous = UnityEngine.Random.state; UnityEngine.Random.InitState(seed); }
            public void Dispose() => UnityEngine.Random.state = previous;
        }
        readonly Dictionary<string, YardPet> yard = new Dictionary<string, YardPet>();
        readonly Dictionary<string, (int? fed, int? petted)> lastCare = new Dictionary<string, (int?, int?)>();
        GameSession yardSession;
        internal bool TracksCare => yardSession;
        bool careAfterMenu;
        LeadPetFollower lead;
        readonly List<Spot> spots = new List<Spot>();
        // 12-13 (QX-N, numbers/story): Reuse the HUD's single touch action on the gangplank, never add an overlapping button.
        readonly Spot windFlag = new Spot { kind = "look", key = "ali_wood", verb = "看一眼", label = "码头风旗" };
        // 11-29 WP-2B: the trees and rocks round the island (placed by Editor/HomeIslandBuilder); kept out of MapSpots so
        // fifty trees don't crowd the map, and checked after the facilities so a tree never steals the tent's prompt
        readonly List<Spot> wildSpots = new List<Spot>();
        readonly Dictionary<string, GameObject> wild = new Dictionary<string, GameObject>(), stumps = new Dictionary<string, GameObject>();
        bool lotBlocked;

        void Awake()
        {
            Layout = HomeIslandLayout.Generate(); var L = Layout;
            shape = IslandShape.Home(L);
            void Add(string kind, string verb, string label, float x, float y) =>
                spots.Add(new Spot { kind = kind, verb = verb, label = label, pos = HomeIslandLayout.TileToWorld(x, y) });
            Add("tent", "睡觉", "帐篷 · 睡到明天早上", L.Tent.x, L.Tent.y - .15f);
            Add("ship", "出货", "出货箱 · 放进去明早换四叶草", L.ShipBox.x, L.ShipBox.y);
            Add("seeds", "买种子", "种子摊 · 买种子", L.SeedStand.x, L.SeedStand.y);
            Add("storage", "仓库", "仓库 · 点互动打开", L.Storage.x + .35f, L.Storage.y - .35f);
            pierCentre = HomeIslandLayout.TileToWorld(L.DockTile.x, L.DockTile.y);
            var fishingFeet = pierCentre + new Vector3(-.22f, 0, -.36f);
            plankApproach = pierCentre + new Vector3(.26f, 0, .18f);
            boarding = new Spot { kind = "dock", verb = "出发", label = "飞艇码头 · 登艇",
                pos = plankApproach };
            spots.Add(boarding);
            // 12-05 (WP-3C): the cloud sea lies below the pier, and the airship is moored on its east side.
            // 12-25 (Claude): the sea is nine metres down and the float fell out of the picture. A patch of cloud beside the planks carries it now (FishShadow). 建议
            var water = pierCentre + new Vector3(-1.75f, CloudTop, -2.6f);
            // Keep the fishing label on the planks. Only the float belongs out over the cloud sea.
            dockFishing = FishingLine.SpotAt(fishingFeet);
            dockFishing.key = "pier"; dockFishing.data = water;
            OpenPier();
            // 12-13 (QX-N, numbers/story): Anchor the ring after OpenPier has moved the boarding mark onto the extended deck.
            windFlag.pos = boarding.pos;
            Add("door", "进屋", "小屋 · 进屋", L.CottageRect.x + L.CottageRect.w / 2f - .5f, L.CottageRect.y + L.CottageRect.h);
            // 12-05 (WP-3C): the reserved tile beside the cottage steps leaves the doorway clear.
            int mailX = L.CottageRect.x + L.CottageRect.w - 1, mailY = L.CottageRect.y + L.CottageRect.h;
            Add("mail", "看信", "信箱 · 看信和明天的天气", mailX, mailY);
            var mailbox = PropFx.Child(transform, "mailbox", Vector3.zero);
            mailbox.position = HomeIslandLayout.TileToWorld(mailX, mailY);
            CampKit.LetterBox(mailbox).waiting = () => Session && Mailbox.Waiting(S, IslandNotes.Letters);
            CampKit.Home();      // before the footprints below: the pieces of the prop kit take the imported props' places
            HouseKit.Cottage(L); HouseKit.Lamps();
            var ways = GameObject.Find("Props"); if (ways) HouseKit.Span(ways.transform.Find("rope bridge"), HomeIslandLayout.TileToWorld(L.BridgeTile.x - .5f, L.BridgeTile.y), Vector3.left, false);
            SolidBody.Add(mailbox.gameObject, .22f);
            DressFarmCorners();
            LetterLotSign();
            // 12-06 (质感大修, owner: "碰撞也有问题"; 碰撞探针: the hero could stand inside 58 % of the tent, 80 % of the chest,
            // 42 % of the campfire): each blocks one walk tile, but the models are wider or sit between tiles
            var props = GameObject.Find("Props");
            if (props)
            {
                SolidBody.Footprint(props.transform.Find("C07_tent"), .80f);            // 建议
                SolidBody.Footprint(props.transform.Find("C10_storage"), .80f);         // 建议
                SolidBody.Footprint(props.transform.Find("C15_campfire_lit"), .70f);    // 建议
            }
            // 12-12 (QT, owner: "碰撞等等"): the four billets beside the campfire (IslandTerrain's camp mesh, a 0.6 m square
            // centred on the same point) blocked nothing, so the hero's feet sank into the logs. One prop circle covers the pile. 建议
            var woodpile = new GameObject("woodpile footprint").transform; woodpile.SetParent(transform, false);
            woodpile.position = new Vector3(L.Campfire.x - .26f, 0, -(L.Campfire.y + .24f));
            SolidBody.Add(woodpile.gameObject, .30f).prop = true;
            Add("bridge", "过桥", "吊桥 · 去风铃小镇（10 分钟）", L.BridgeTile.x, L.BridgeTile.y + .5f);
            Add("campfire", "制作", "营火 · 在这儿制作工具和食物", L.Campfire.x, L.Campfire.y);
            Add("expand", "扩建", "扩建用地 · 买下变成第二块农田", L.ExpandRect.x + L.ExpandRect.w / 2f - .5f, L.ExpandRect.y + L.ExpandRect.h);
            // 12-12 (QT, precision round): Protect arrivals, facilities and both plots before GrassField.Start. Match HomeIslandBuilder's path exclusion. 建议
            grass = walk ? walk.GetComponent<GrassField>() : null;
            if (grass)
            {
                void Reserve(Vector3 at)
                {
                    var t = IslandWalkMap.TileAt(at);
                    grass.keepClear.Add((t.x, t.y));
                }
                foreach (var spot in spots) Reserve(spot.pos);
                foreach (var rect in shape.levelGround) foreach (var t in rect.allPositionsWithin) grass.keepClear.Add((t.x, t.y));
                foreach (var t in shape.field.Value.allPositionsWithin) grass.keepClear.Add((t.x, t.y));
                grass.keepClear.Add((L.Spawn.x, L.Spawn.y));
                Reserve(HomeIslandLayout.TileToWorld(L.Tent.x, L.Tent.y + 1.2f));
                Reserve(HomeIslandLayout.TileToWorld(L.DockTile.x, L.DockTile.y - .6f));
                Reserve(HomeIslandLayout.TileToWorld(L.BridgeTile.x + .7f, L.BridgeTile.y + .2f));
                Reserve(HomeIslandLayout.TileToWorld(L.CottageRect.x + L.CottageRect.w / 2f - .5f, L.CottageRect.y + L.CottageRect.h + .6f));
                var bowl = IslandShape.HomeBowlCentre(L);
                grass.keepClear.Add(((int)bowl.x, (int)bowl.y));
                var segments = shape.PathSegments();
                void Anchor(PlacedProp prop, bool tree)
                {
                    var p = new Vector2(prop.x + .5f, prop.y + .5f);
                    if (IslandShape.PathClearance(p, segments) > .9f) grass.vergeProps.Add((p, tree));
                }
                foreach (var t in L.Trees) Anchor(t, true);
                foreach (var r in L.Rocks) Anchor(r, false);
            }
            // 12-05 (WP-3C): a dawn flight or faint brings its overnight report here before the HUD opens it.
            if (GameSession.PendingReport != null)
            {
                Fishing.NewDay(S);
                Weather.AfterSettlement(S, GameSession.PendingReport);
                GameSession.Store.Save(S);
            }
        }

        const float CloudTop = -.62f;
        void OpenPier()
        {
            var old = GameObject.Find("Props/C13_dock");
            if (!old || !walk) return;
            var dock = Layout.DockTile;
            // 12-23 (Claude): pier and ship are pieces of the prop kit under the names the scene has for them. The boards start .3 m behind the last land centre.
            var props = old.transform.parent; DestroyImmediate(old); var passing = props.Find("C05_airship"); if (passing) DestroyImmediate(passing.gameObject);
            var deck = HarbourKit.Pier(props, "C13_dock", pierCentre + Vector3.back * 1.9f);
            AirshipMooring.Attach(HarbourKit.Ship(props, "C05_airship", deck.transform), deck);
            int cols = walk.Cols, rows = walk.Rows;
            var land = new bool[rows, cols];
            var blocked = new List<Vector2Int>();
            for (int y = 0; y < rows; y++) for (int x = 0; x < cols; x++)
            {
                land[y, x] = walk.IsLand(x, y);
                if (land[y, x] && !walk.IsFree(x, y)) blocked.Add(new Vector2Int(x, y));
            }
            // Extend only the scene's foot map. Keep the generated land, shoreline and every existing blocker.
            walk.Init(cols, rows, (x, y) => land[y, x] || (x == dock.x && y > dock.y && y <= dock.y + 3));
            foreach (var cell in blocked) walk.Block(cell.x, cell.y);
            boarding.pos = pierCentre + new Vector3(.25f, 0, -1.9f);
            tipFishing = FishingLine.SpotAt(pierCentre + new Vector3(-.18f, 0, -3.18f));
            tipFishing.key = "pier tip";
            tipFishing.data = new Vector3(tipFishing.pos.x - .75f, CloudTop, tipFishing.pos.z - 1.6f);

            // 12-07 night: the short west ledge that marked the shore fishing tile is gone. Two review rounds read it as clutter:
            // first "an untextured flat brown board stuck into the grass", then (as three boards) "two flat boards hovering
            // beside the lamp post". It was not part of the dock's structure; the fishing spot is unchanged.
        }
        // 12-23 (Claude, owner: "各个模型的精细度"): the raised bed is framed by the prop kit's rough logs with rope-bound stumps at the
        // corners (tools/kit/timber.py), welded into one mesh; flowers and tall grass grow against them. The plain cylinders and
        // pebbles that the editor baked into the scene stay hidden.
        void DressFarmCorners()
        {
            var edging = GameObject.Find("farm edging");
            if (!edging) return;
            foreach (Transform old in edging.transform) old.gameObject.SetActive(false);
            var f = Layout.FarmRect; var rnd = new System.Random(Layout.Seed ^ 4071); float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
            var frame = PropFx.Child(edging.transform, "log frame", Vector3.zero); frame.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var parts = new List<(string, Matrix4x4)>();
            Vector3 nw = HomeIslandLayout.TileToWorld(f.x - .5f, f.y - .5f), se = HomeIslandLayout.TileToWorld(f.x + f.w - .5f, f.y + f.h - .5f);
            var corners = new[] { nw, new Vector3(se.x, 0, nw.z), se, new Vector3(nw.x, 0, se.z) };
            for (int side = 0; side < 4; side++)
            {
                Vector3 a = corners[side], b = corners[(side + 1) % 4], way = (b - a).normalized; float run = Vector3.Distance(a, b); int n = Mathf.Max(1, Mathf.RoundToInt(run / .99f));
                float yaw = -Mathf.Atan2(way.z, way.x) * Mathf.Rad2Deg, size = run / n / .97f;
                for (int i = 0; i < n; i++)     // every log a little askew, as many butt ends to the left as to the right
                    parts.Add(("log_" + (i * 2 + side) % 3, Matrix4x4.TRS(a + way * (run * (i + .5f) / n) + Vector3.up * R(-.012f, .006f) + Vector3.Cross(way, Vector3.up) * R(-.012f, .012f),
                        Quaternion.Euler(0, yaw + (rnd.Next(2) * 180) + R(-1.2f, 1.2f), 0), Vector3.one * size)));
                parts.Add(("stump_" + side % 2, Matrix4x4.TRS(a, Quaternion.Euler(0, R(0, 360), 0), Vector3.one * R(.92f, 1.04f))));
            }
            KitMesh.Weld(frame.gameObject, parts.ToArray());

            // out of the planting grid and the centre path
            var green = PropFx.Child(edging.transform, "flowers by the logs", Vector3.zero); green.SetPositionAndRotation(Vector3.zero, Quaternion.identity); parts.Clear();
            void Grow(string piece, float x, float y, float size, float yaw) => parts.Add((piece, Matrix4x4.TRS(HomeIslandLayout.TileToWorld(x, y), Quaternion.Euler(0, yaw, 0), Vector3.one * size)));
            Grow("bush_2", f.x - .92f, f.y + .10f, .46f, 28); Grow("tuft_1", f.x - .76f, f.y + .62f, .95f, 80);
            Grow("bush_1", f.x - .90f, f.y + f.h - .78f, .52f, 106); Grow("tuft_3", f.x - .74f, f.y + f.h - .28f, .85f, 200); Grow("tuft_0", f.x - .20f, f.y + f.h - .16f, .90f, 237);
            Grow("bush_0", Layout.Tent.x - .98f, Layout.Tent.y + .20f, .44f, 204); Grow("tuft_4", Layout.Tent.x - .70f, Layout.Tent.y + .60f, .85f, 31);
            KitMesh.Weld(green.gameObject, parts.ToArray());
        }

        // 12-08 (QP, Antigravity round 8 #7: "a blank white board stands in the middle of the empty fenced lot, it reads as
        // unfinished"): the expansion lot's sign says what it is, painted in the HUD's dark wood ink beside its sprout 建议
        static void LetterLotSign()
        {
            var props = GameObject.Find("expansion props");
            var face = props ? props.transform.Find("sign face") : null;
            if (!face || props.transform.Find("sign words")) return;
            var words = new GameObject("sign words").transform; words.SetParent(props.transform, true);
            words.rotation = Quaternion.identity;      // 12-23 (Claude): the kit's board stands upright (CampKit.Lot)
            words.position = face.position + new Vector3(0, .002f, -.030f);
            var text = words.gameObject.AddComponent<TMPro.TextMeshPro>();
            // 12-13 (QW, owner feedback): TMP swaps the Transform for a RectTransform; the old reference is destroyed.
            words = text.transform;
            text.font = Lingmu.UI.UiKit.Bold; text.text = "待开垦"; text.fontSize = 1.7f; text.fontStyle = TMPro.FontStyles.Bold;
            text.color = Lingmu.UI.UiKit.WoodDark; text.alignment = TMPro.TextAlignmentOptions.Center;
            text.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
            // 12-13 (QW, owner feedback): 用实际 TMP 字形宽高限制物理牌面尺寸，字号和字库保持原样。 建议
            var extent = text.GetPreferredValues(text.text);
            text.rectTransform.sizeDelta = extent + new Vector2(.04f, .03f);
            // 12-13 (QW, owner feedback): 保留父节点缩放补偿，按实测字宽和字高适配牌面。 建议
            words.localScale *= Mathf.Min(1, .46f / Mathf.Max(.01f, extent.x), .22f / Mathf.Max(.01f, extent.y));
        }

        void Start()
        {
            mover = Session.player ? Session.player.GetComponent<PlayerMover>() : null;
            terrain = walk ? walk.GetComponent<IslandTerrain>() : null;
            bool expanded = S.world?.expanded ?? false;
            if (walk && !expanded) { walk.Block(Layout.ExpandRect); lotBlocked = true; }
            if (expanded) ClearExpansionLot();
            if (Session.player)
            {
                yardSession = Session;
                lead = Session.GetComponent<LeadPetFollower>();
                yardSession.Changed += SyncYard;
                SyncYard();
            }
            FindWild();
            ShowDigSpots();
        }

        bool FreeDigTile(int x, int y)
        {
            var l = Layout;
            if (!l.IsLand(x, y) || !l.IsLand(x - 1, y) || !l.IsLand(x + 1, y) ||
                !l.IsLand(x, y - 1) || !l.IsLand(x, y + 1) || (walk && !walk.IsFree(x, y))) return false;
            var cell = new Vector2Int(x, y);
            if (shape.field.Value.Contains(cell) || shape.levelGround.Exists(r => r.Contains(cell))) return false;
            var at = HomeIslandLayout.TileToWorld(x, y);
            // Keep the whole mound off paths and clear of doors, the bowl and both ends of the pier.
            var ground = new Vector2(at.x, -at.z);
            if ((ground - IslandShape.HomeBowlCentre(l)).sqrMagnitude < 1f || shape.PathClearance(ground) < .8f) return false;
            foreach (var facility in spots)
                if ((facility.pos - at).sqrMagnitude < InteractRange * InteractRange) return false;
            return true;
        }

        void ShowDigSpots()
        {
            foreach (var mound in mounds.Values) { mound.SetActive(false); Destroy(mound); }
            mounds.Clear();
            foreach (int tile in DigSpots.ForDay(S, HomeIslandLayout.Cols, HomeIslandLayout.Rows, FreeDigTile))
            {
                var at = HomeIslandLayout.TileToWorld(tile % HomeIslandLayout.Cols, tile / HomeIslandLayout.Cols);
                if (terrain) at.y = terrain.SurfaceHeightAt(at.x, -at.z);
                var spot = new Spot { kind = "dig", verb = "开垦", label = "闪光土堆 · 用锄头挖一挖", pos = at, data = (S.day, tile) };
                var root = PropFx.Child(transform, "glint mound " + tile, Vector3.zero); root.position = at;
                // 12-23 (Claude): two brown spheres until now; a heap of dug earth that has cracked open, amber looking out (tools/kit/farm.py)
                var heap = Lingmu.World.KitMesh.Place("soil_heap_" + tile % 3, root, at, tile * 47 % 50 - 25, .96f + .02f * (tile % 5), "loose earth");
                heap.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var glint = PropFx.Emitter(root, "star", 0); glint.transform.localPosition = new Vector3(.02f, .27f, -.06f);
                var main = glint.main; main.maxParticles = 2; main.startLifetime = .9f; main.startSpeed = 0;
                main.startColor = PropFx.Gold; main.startSize = .24f;
                var emission = glint.emission; emission.enabled = true; emission.rateOverTime = 1.35f;
                glint.Emit(1);
                mounds.Add(spot, root.gameObject);
            }
            // 12-12 (QT, precision round): Mask today's actual mound tiles, leaving the daily roll and walk grid alone.
            RefreshYardGrass();
        }

        // 12-12 (QT, precision round): Reserve both possible arrival points the pet actor found, including a fallback away from the bowl.
        void RefreshYardGrass()
        {
            if (!grass) return;
            grass.temporaryClear.Clear();
            void Reserve(Vector3 at)
            {
                var t = IslandWalkMap.TileAt(at);
                grass.temporaryClear.Add((t.x, t.y));
            }
            foreach (var mound in mounds.Keys) Reserve(mound.pos);
            foreach (var pet in yard.Values) { Reserve(pet.den); Reserve(pet.seat); }
            grass.RefreshDetails();
        }
        void FindWild()
        {
            var props = GameObject.Find("Props"); if (!props) return;
            foreach (Transform t in props.transform)
            {
                bool tree = t.name.StartsWith("C38-C40_tree_round") || t.name.StartsWith("C39_tree_b");
                bool rock = !tree && t.GetComponent<RockView>() is RockView rv && !rv.crystal && !rv.rare;
                if (!tree && !rock) continue;
                int tx = Mathf.FloorToInt(t.position.x / HomeIslandLayout.TileSize), ty = Mathf.FloorToInt(-t.position.z / HomeIslandLayout.TileSize);
                string key = HomeWild.Key(tree, tx, ty);
                if (wild.ContainsKey(key)) continue;
                wild[key] = t.gameObject;
                if (!t.GetComponent<Regrows>()) t.gameObject.AddComponent<Regrows>();
                wildSpots.Add(new Spot { kind = "wild", key = key, verb = tree ? "砍树" : "敲石头", pos = HomeIslandLayout.TileToWorld(tx, ty) });
                if (HomeWild.Standing(S, key)) continue;
                t.gameObject.SetActive(false);
                if (tree) stumps[key] = Stump(HomeIslandLayout.TileToWorld(tx, ty)); else if (walk) walk.Unblock(tx, ty);
            }
        }
        // 12-04: what was felled three nights ago stands again in the morning, also when the hero never left the island
        // (before, the rules said it stood while the scene still showed the stump, and offered an invisible tree)
        public override void OnDayEnded()
        {
            SeeOff();
            foreach (var kv in wild)
            {
                if (!kv.Value || kv.Value.activeSelf || !HomeWild.Standing(S, kv.Key)) continue;
                kv.Value.SetActive(true);
                if (stumps.TryGetValue(kv.Key, out var st)) { if (st) Destroy(st); stumps.Remove(kv.Key); }
                var xy = kv.Key.Substring(5).Split(',');
                if (kv.Key.StartsWith("rock:") && walk) walk.Block(int.Parse(xy[0]), int.Parse(xy[1]));
            }
            ShowDigSpots();
        }
        // what a felled tree leaves. 12-23 (Claude): the foot of the same trunk with its toes, year rings and a fresh sprout (tools/kit/trees.py)
        GameObject Stump(Vector3 at)
        {
            var root = new GameObject("stump"); root.transform.SetParent(transform, false); root.transform.position = at;
            var foot = KitMesh.Place("felled_0", root.transform, at, (at.x * 97 + at.z * 61) % 360, .92f); KitMesh.Place("crown_felled_0", foot.transform, at, foot.transform.eulerAngles.y);
            ContactShadow.AddStatic(root, .9f);
            return root;
        }
        public override GameObject ViewOf(Spot s) =>
            s?.kind == "wild" && s.key != null && HomeWild.Standing(S, s.key) && wild.TryGetValue(s.key, out var g) && g && g.activeSelf ? g : null;
        LidSwing store; UI.GameUI panels;
        void Update()
        {
            if (careAfterMenu && !Session.Clock.Paused && Session.Battle == null)
            {
                careAfterMenu = false;
                SyncYard();
            }
            if (yard.Count > 0 && !Session.Clock.Paused && Session.Battle == null) WalkYard();
            TendVisit();
            // 12-23 (Claude): the store chest stands open while the hero looks into it
            if (store || (store = GameObject.Find("Props/C10_storage")?.GetComponent<LidSwing>()))
            {
                if (!panels) panels = FindAnyObjectByType<UI.GameUI>();
                store.open = panels && panels.OpenPanel == "storage";
            }
            if (!lotBlocked || !(S.world?.expanded ?? false)) return;
            var r = Layout.ExpandRect;
            for (int y = r.y; y < r.y + r.h; y++) for (int x = r.x; x < r.x + r.w; x++) walk.Unblock(x, y);
            lotBlocked = false;
            ClearExpansionLot();
        }
        static void ClearExpansionLot()
        {
            var props = GameObject.Find("expansion props"); if (props) props.SetActive(false);
            var gate = GameObject.Find("expansion gate"); if (gate) gate.SetActive(false);
        }
        public override bool CanStand(Vector3 p) => !walk || walk.FootFits(p);
        public override Vector3 ArrivePoint(GameState s)
        {
            var L = Layout;
            return s.flags.arriveAt switch
            {
                "dock" => HomeIslandLayout.TileToWorld(L.DockTile.x, L.DockTile.y - .6f),
                // 11-28 owner: coming home over the bridge the hero was stuck. BridgeTile is the island's last land tile on the
                // west edge, so "x - .8" put the hero's feet over the void; step onto the island side instead.
                "bridge" => HomeIslandLayout.TileToWorld(L.BridgeTile.x + .7f, L.BridgeTile.y + .2f),
                "house" => HomeIslandLayout.TileToWorld(L.CottageRect.x + L.CottageRect.w / 2f - .5f, L.CottageRect.y + L.CottageRect.h + .6f),
                _ => HomeIslandLayout.TileToWorld(L.Tent.x, L.Tent.y + 1.2f)
            };
        }
        public bool IsPlot(int tx, int ty)
        {
            bool In(TileRect r) => tx >= r.x && tx < r.x + r.w && ty >= r.y && ty < r.y + r.h;
            return In(Layout.FarmRect) || ((S.world?.expanded ?? false) && In(Layout.ExpandRect));
        }
        public override IEnumerable<Spot> MapSpots()
        {
            foreach (var spot in spots) yield return spot;
            if (!mover) yield break;
            var range = PierRange(mover.transform.position);
            if (range.fish != null && range.plank) yield return range.fish;
        }
        public override Vector3? FindPlace(string place, Vector3 from)
        {
            if (!place.StartsWith("plot")) return base.FindPlace(place, from);
            string want = place.Length > 5 ? place.Substring(5) : null; Vector3? best = null; float bd = float.MaxValue;
            void Scan(TileRect r)
            {
                for (int y = r.y; y < r.y + r.h; y++) for (int x = r.x; x < r.x + r.w; x++)
                {
                    var act = Farm.PlotAction(S, Farm.PlotKey(x, y));
                    if (want != null && act != want && !(want == "plant" && act == "till")) continue;
                    var w = HomeIslandLayout.TileToWorld(x, y); float d = (w - from).sqrMagnitude;
                    if (d < bd) { bd = d; best = w; }
                }
            }
            Scan(Layout.FarmRect); if (S.world?.expanded ?? false) Scan(Layout.ExpandRect);
            var f = Layout.FarmRect; return best ?? HomeIslandLayout.TileToWorld(f.x + f.w / 2f, f.y + f.h / 2f);
        }
        public override Spot CurrentSpot(Vector3 p)
        {
            int tx = Mathf.FloorToInt(p.x / HomeIslandLayout.TileSize), ty = Mathf.FloorToInt(-p.z / HomeIslandLayout.TileSize);
            var pier = PierSpot(p);
            if (pier != null) return pier;
            if (IsPlot(tx, ty))
            {
                var key = Farm.PlotKey(tx, ty); var plot = Farm.PlotOf(S, key);
                string crop = plot.crop != null ? GameData.Crops[plot.crop].name : null;
                var (verb, label) = Farm.PlotAction(S, key) switch
                {
                    "till" => ("开垦", "农田 · 用锄头开垦"), "plant" => ("播种", "农田 · 播下背包里的种子"),
                    "water" => ("浇水", $"{crop} · {plot.days}/{GameData.Crops[plot.crop].days} 天，还没浇水"),
                    "harvest" => ("收获", $"{crop} · 成熟了！"), _ => ("等待", $"{crop} · 浇过水啦，明天再长")
                };
                return new Spot { kind = "plot", verb = verb, label = label, key = key, pos = HomeIslandLayout.TileToWorld(tx, ty) };
            }
            Spot best = null; float bd = InteractRange;
            foreach (var s in spots)
            {
                if (s == boarding || (s.kind == "expand" && (S.world?.expanded ?? false))) continue;
                float d = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(s.pos.x, s.pos.z)) - (s.kind == "npc" ? .35f : 0);      // who waits by the fire comes before the fire
                if (d < bd) { bd = d; best = s; }
            }
            if (best == null)
            {
                float nearest = 1.05f * 1.05f;
                foreach (var mound in mounds.Keys)
                {
                    var offset = mound.pos - p;
                    float d = offset.x * offset.x + offset.z * offset.z;
                    if (d < nearest) { nearest = d; best = mound; }
                }
            }
            // Strict tiers, not distance weighting: neither a greeter nor the leader can steal a facility prompt.
            if (best == null)
            {
                foreach (var s in wildSpots)
                {
                    if (!HomeWild.Standing(S, s.key) || !wild.TryGetValue(s.key, out var view) || !view || !view.activeSelf) continue;
                    float d = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(s.pos.x, s.pos.z));
                    if (d < bd) { bd = d; best = s; }
                }
                if (best != null)
                {
                    bool tree = best.key.StartsWith("tree:");
                    int left = (tree ? HomeWild.TreeHits : HomeWild.RockHits) - HomeWild.HitsSoFar(S, best.key);
                    best.label = (tree ? "树" : "石头") + (left < (tree ? HomeWild.TreeHits : HomeWild.RockHits) ? $" · 再{(tree ? "砍" : "敲")} {left} 下"
                        : tree ? " · 用石斧砍 3 下，三天后长回来" : " · 用石镐敲 2 下，三天后长回来");
                }
            }
            return best ?? NearestPet(p);
        }

        // 12-05 P14: the pier is planks from its centre out to sea (the painted ground runs under its first boards)
        public override string Ground(Vector3 p)
        {
            if (Layout != null && IslandWalkMap.TileAt(p).x == Layout.DockTile.x && pierCentre.z - p.z >= -.1f) return "wood";
            return base.Ground(p);
        }

        (Spot fish, bool plank, float distance) PierRange(Vector3 p)
        {
            p.y = 0;
            float toPlank = Mathf.Min(Vector3.Distance(p, boarding.pos), Vector3.Distance(p, plankApproach));
            var dock = Layout.DockTile;
            var tile = IslandWalkMap.TileAt(p);
            float south = pierCentre.z - p.z;
            bool column = tile.x == dock.x;
            var fish = column && tile.y == dock.y && south >= 0 ? dockFishing :
                column && south >= 2.7f && south <= 3.5f ? tipFishing : null;
            bool deck = column && south >= 0 && south <= (tipFishing != null ? 3.5f : .5f);
            bool onPlank = toPlank < InteractRange && (south <= 0 || (deck && p.x >= pierCentre.x - .25f));
            return (fish, onPlank, toPlank);
        }

        Spot PierSpot(Vector3 p)
        {
            var (fish, plank, distance) = PierRange(p);
            boarding.label = fish != null && plank ? "登艇 · 朝海可钓鱼" : "飞艇码头 · 登艇";
            // 12-13 (QX-N, numbers/story): The alternative to fishing is observation until this order is recorded.
            bool observe = plank && Goals.CanObserve(S, windFlag.key, "dock", distance);
            if (fish != null && mover)
            {
                fish.label = observe ? "钓鱼 · 面向飞艇看风旗" : plank ? "钓鱼 · 朝艇可登艇" : "钓鱼 · 看到叹号就收竿";
                var facing = mover.Facing;
                // South looks out to sea, east towards the moored airship. At a diagonal the nearer mark wins.
                p.y = 0;
                float toSea = Vector3.Distance(p, fish.pos);
                if (facing.z < -.45f && (!plank || toSea + facing.z < distance - facing.x))
                    return fish;
            }
            // 12-13 (QX-N, numbers/story): Fishing facing the sea wins. Observe once facing the ship, then immediately offer boarding again.
            if (!observe) return plank ? boarding : null;
            windFlag.label = fish == null ? "码头风旗 · 看完可登艇" : "风旗 · 朝海可钓鱼";
            return windFlag;
        }

        public List<ItemStack> AvailableSeeds() =>
            S.inventory.Where(x => x.count > 0 && GameData.CropBySeed(x.id) != null).ToList();

        public override string Act(Spot s) => Act(s, out _);
        public override string Act(Spot s, out bool ok)
        {
            ok = true;
            if (s.kind == "wild")
            {
                var r = HomeWild.Hit(S, s.key);
                if (!r.ok)
                {
                    ok = false;
                    Session.Say(r.reason == "need-tool" ? $"要{GameData.Item(r.tool).name}才行" : r.reason == "full" ? "背包满了" : "已经没有了");
                    return null;
                }
                foreach (var kv in r.gains) Session.Gained(kv.Key, s.pos, kv.Value);
                if (r.felled)
                {
                    var xy = s.key.Substring(5).Split(',');
                    if (s.key.StartsWith("tree:")) stumps[s.key] = Stump(s.pos); else if (walk) walk.Unblock(int.Parse(xy[0]), int.Parse(xy[1]));
                    if (r.gains.ContainsKey("item_crystal")) Session.Say("石头里藏着一块雾晶！");
                }
                Session.Save();
                return null;
            }
            switch (s.kind)
            {
                case "dig":
                    if (!mounds.TryGetValue(s, out var mound)) { ok = false; break; }
                    var (issuedDay, tile) = ((int, int))s.data;
                    var (reward, reason) = DigSpots.Dig(S, issuedDay, tile);
                    ok = reward != null;
                    if (!ok) { Session.Say(reason == "full" ? "背包满了，土堆还在" : reason == "no-hoe" ? "需要一把锄头" : null); break; }
                    mounds.Remove(s);
                    // Match the existing hoe's impact beat; a second press already sees the spot as spent.
                    Destroy(mound, GameSession.ActionClip(s.verb).impact);
                    Session.Gained(reward.id, s.pos, reward.count);
                    Session.Say($"挖到了{GameData.Item(reward.id).name} ×{reward.count}"); Session.Save();
                    break;
                case "npc": return "talk:" + s.key;
                case "tent": Session.EndDay(true); break;
                case "plot": ok = FarmAt(s); break;
                case "ship": return "ship";
                case "seeds": return "seeds";
                case "storage": return "storage";
                case "campfire": return "craft";
                // 12-13 (QX-N, numbers/story): A stale tap cannot observe off the pier or accidentally board after observing.
                case "look":
                    if (s != windFlag || !Session.player || PierSpot(Session.player.position) != windFlag) { ok = false; break; }
                    string flag = Town.Look(S, windFlag.key, "dock", PierRange(Session.player.position).distance);
                    ok = flag != null;
                    if (ok) { Session.Save(); Session.Say(flag); }
                    break;
                case "dock":
                    if (Session.player && PierSpot(Session.player.position) == boarding) return "dock";
                    ok = false; break;
                case "mail":
                    string mail = Mailbox.Read(S, IslandNotes.Letters);
                    if (mail == null) { Session.Say("今天的信已经看过了"); break; }
                    Session.Save();
                    var ui = FindAnyObjectByType<UI.GameUI>();
                    int split = mail.IndexOf('\n');
                    if (ui && split >= 0) ui.Ask("信箱 · " + mail.Substring(0, split), mail.Substring(split + 1), "收好", null);
                    else Session.Say(mail);
                    break;
                case "expand": return "expand";
                case "door": Session.GoTo("house"); break;
                case "bridge": Session.GoTo("town"); break;
                case "companion":
                    var now = NearestPet(Session.player.position);
                    ok = now != null && now.key == s.key && now.verb == s.verb &&
                        (now.verb == "摸摸" ? Session.PetPet(now.key) : Session.Feed(now.key, (string)now.data));
                    break;
            }
            return null;
        }

        void OnDestroy() { if (yardSession) yardSession.Changed -= SyncYard; }

        void SyncYard()
        {
            // 12-12 (QT, precision round): Refresh the decoration only when the roster changes, never on each step or inventory update.
            bool yardChanged = false;
            string leader = S.party.Count > 0 ? S.party[0] : null;
            foreach (string uid in yard.Keys.Where(id => id == leader || S.Pet(id) == null).ToArray())
            {
                var actor = yard[uid].actor.gameObject;
                actor.SetActive(false); Destroy(actor); yard.Remove(uid);
                // 12-12 (QT, precision round): Release the departed pet's tiles.
                yardChanged = true;
            }
            var l = Layout;
            var bowl = IslandShape.HomeBowlCentre(l);
            var tent = HomeIslandLayout.TileToWorld(l.Tent.x, l.Tent.y);
            var fire = HomeIslandLayout.TileToWorld(l.Campfire.x, l.Campfire.y);
            for (int i = 0; i < S.pets.Count; i++)
            {
                var pet = S.pets[i];
                int seed = unchecked(S.seed * 31 + S.day * 1000003 + i * 7919 + 33107);
                CompanionActor actor = lead ? lead.Actor : null;
                if (pet.uid != leader)
                {
                    if (!yard.TryGetValue(pet.uid, out var r))
                    {
                        var home = Vector3.Lerp(tent, new Vector3(bowl.x, 0, -bowl.y), i % 2 == 0 ? .25f : .78f) + Vector3.back * 1.12f;
                        using (new PetVisualRandom(seed))
                            actor = CompanionActor.Make(Session, transform, pet, Session.player.position);
                        var dir = Quaternion.Euler(0, i * 137.5f, 0) * Vector3.forward;
                        r = new YardPet { actor = actor, den = actor.SafeNear(home + dir * .38f, Session.player.position) };
                        r.seat = actor.SafeNear(fire + dir * (1.45f + .55f * (i / 8)), r.den);
                        r.goal = r.den;
                        actor.Warp(GameTime.PhaseAt(S.clock) == "night" ? r.seat : r.den);
                        yard.Add(pet.uid, r);
                        // 12-12 (QT, precision round): Protect this arrival before the next grass draw.
                        yardChanged = true;
                    }
                    else { actor = r.actor; actor.Bind(pet); }
                    if (r.rng == null || r.day != S.day)
                    {
                        r.day = S.day;
                        r.rng = new Core.Mulberry32(seed);
                        r.chooseAt = 0;
                    }
                }
                // Care can also come from the party panel. Play the same reaction once for either entry point.
                if (lastCare.TryGetValue(pet.uid, out var prev) && actor && actor.Uid == pet.uid &&
                    ((pet.fedDay == S.day && prev.fed != pet.fedDay) || (pet.pettedDay == S.day && prev.petted != pet.pettedDay)))
                {
                    // Keep the previous care dates while the party panel covers the world.
                    if (Session.Clock.Paused) { careAfterMenu = true; continue; }
                    bool feeding = pet.fedDay == S.day && prev.fed != pet.fedDay;
                    using (new PetVisualRandom(seed + (feeding ? 1 : 2))) actor.RespondToCare(feeding);
                    if (yard.TryGetValue(pet.uid, out var r)) r.chooseAt = Time.time + 1.5f;
                }
                lastCare[pet.uid] = (pet.fedDay, pet.pettedDay);
            }
            // 12-12 (QT, precision round): Apply all changed pet reservations in one index update.
            if (yardChanged) RefreshYardGrass();
        }

        void WalkYard()
        {
            bool night = GameTime.PhaseAt(S.clock) == "night";
            float dt = Mathf.Min(Time.deltaTime, .08f);
            var hero = Session.player.position;
            var fire = HomeIslandLayout.TileToWorld(Layout.Campfire.x, Layout.Campfire.y);
            foreach (var r in yard.Values)
            {
                var a = r.actor;
                if (a.Caring) { a.CareStep(hero, dt); continue; }
                if (r.night != night)
                {
                    a.Sleep(false); r.night = night; r.chooseAt = r.stalled = 0; r.bestDistance = float.MaxValue;
                    r.goal = night ? r.seat : r.den;
                }
                float toHero = Vector3.Distance(a.transform.position, hero);
                if (!night && Time.time >= r.chooseAt)
                {
                    r.worked = false;
                    if (a.Pet.affection >= 40 && toHero < 3.6f && Time.time >= r.greetAt)
                    {
                        var away = Vector3.ProjectOnPlane(a.transform.position - hero, Vector3.up).normalized;
                        r.goal = a.SafeNear(hero + away * .8f, r.den);
                        a.Gesture("hop"); a.Mark("♪", PropFx.Cream, 1.2f); r.greetAt = Time.time + 13;
                    }
                    else
                    {
                        float angle = (float)r.rng.Next() * 2 * Mathf.PI;
                        var offset = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * (.65f + (float)r.rng.Next() * .80f);
                        r.goal = a.SafeNear(r.den + offset, r.den);
                    }
                    r.chooseAt = Time.time + 2.4f + 2f * (float)r.rng.Next();
                }
                float distance = Vector3.Distance(a.transform.position, r.goal);
                if (distance > .16f)
                {
                    a.Walk(r.goal, night ? 1.12f : .72f, dt);
                    // The fenced lot can interrupt a direct route at dusk. Recover only after forward progress stops.
                    if (night)
                    {
                        if (distance < r.bestDistance - .06f) { r.bestDistance = distance; r.stalled = 0; }
                        else if ((r.stalled += dt) > 2.5f) { a.Warp(a.SafeNear(r.goal, a.transform.position)); r.stalled = 0; }
                    }
                    continue;
                }
                a.Stop(dt);
                if (night)
                {
                    a.Face(fire, dt, 3); if (Time.time >= r.chooseAt) a.Sleep(true);
                }
                else if (a.Pet.job && !r.worked)
                {
                    r.worked = true; a.Gesture("work", 1.35f);
                    using (new PetVisualRandom((int)(r.rng.Next() * int.MaxValue)))
                        PropFx.Bits(a.transform.position + Vector3.up * .25f, "leaf", PropFx.Green, PropFx.Cream, 6, .55f, .3f, .06f, .7f);
                }
                else if (toHero < 1.6f) a.Face(hero, dt);
            }
        }

        Spot NearestPet(Vector3 p)
        {
            if (!yardSession || Session.Battle != null) return null;
            Spot best = null; float nearest = InteractRange * InteractRange;
            void Check(CompanionActor actor)
            {
                if (!actor) return;
                var offset = actor.transform.position - p;
                float d = offset.x * offset.x + offset.z * offset.z;
                if (d > nearest) return;
                var pet = actor.Pet;
                string food = null, verb = "摸摸";
                if (pet.pettedDay == S.day)
                {
                    if (pet.fedDay == S.day) return;
                    food = S.inventory.Find(it => it.count > 0 && GameData.Item(it.id)?.food != null)?.id;
                    if (food == null) return;
                    verb = "喂食";
                }
                nearest = d;
                best = new Spot { kind = "companion", key = pet.uid, verb = verb, pos = actor.transform.position,
                    label = PetMath.DisplayName(pet) + " · " + verb, data = food };
            }
            foreach (var r in yard.Values) Check(r.actor);
            if (lead && lead.Actor && S.party.Count > 0 && lead.Actor.Uid == S.party[0]) Check(lead.Actor);
            return best;
        }
        // WP-2B copper tools: the plots on either side of the one in front, across the hero's facing, if they want the same
        int Row(Spot s, string action, Func<string, bool> act, string puff)
        {
            var xy = s.key.Split(','); int tx = int.Parse(xy[0]), ty = int.Parse(xy[1]);
            var facing = Session.player ? s.pos - Session.player.position : Vector3.forward;
            bool eastWest = Mathf.Abs(facing.x) > Mathf.Abs(facing.z);
            int done = 0;
            foreach (int d in new[] { -1, 1 })
            {
                int x = eastWest ? tx : tx + d, y = eastWest ? ty + d : ty;
                if (!IsPlot(x, y)) continue;
                string k = Farm.PlotKey(x, y);
                if (Farm.PlotAction(S, k) != action || !act(k)) continue;
                done++;
                var at = HomeIslandLayout.TileToWorld(x, y);
                // 12-12 (QT, F5 wiring): side plots land just after the centre pour/strike touches the soil 建议
                StartCoroutine(PuffLater(at, puff, (puff == "water" ? .84f : .40f) + .02f * done));
            }
            return done;
        }
        System.Collections.IEnumerator PuffLater(Vector3 at, string kind, float t) { yield return new WaitForSeconds(t); GameplayFx.RowImpact(at, kind); }
        bool FarmAt(Spot s)
        {
            var g = Session; string key = s.key;
            switch (Farm.PlotAction(S, key))
            {
                case "till":
                {
                    var r = Farm.Till(S, key);
                    int more = r.ok && ToolUpgrades.Has(S, "hoe") ? Row(s, "till", k => Farm.Till(S, k).ok, "dirt") : 0;
                    g.Say(r.ok ? (more > 0 ? $"铜锄头一下开垦了 {more + 1} 格" : "开垦好了，可以播种") : "要有锄头才能开垦"); return r.ok;
                }
                case "plant":
                {
                    var seeds = AvailableSeeds();
                    if (seeds.Count == 0) { g.Say("背包里没种子，去种子摊买吧"); return false; }
                    string seed = null;
                    if (!string.IsNullOrEmpty(PickedSeed))
                    {
                        if (Inventory.CountOf(S.inventory, PickedSeed) > 0 && GameData.CropBySeed(PickedSeed) != null)
                            seed = PickedSeed;
                        PickedSeed = null;
                    }
                    else if (seeds.Count == 1)
                    {
                        seed = seeds[0].id;
                    }
                    else if (SeedPickRequested != null)
                    {
                        SeedPickRequested(this, s);
                        return false;
                    }
                    else
                    {
                        seed = !string.IsNullOrEmpty(LastSeed) && seeds.Any(x => x.id == LastSeed) ? LastSeed : seeds[0].id;
                    }
                    if (seed == null) return false;
                    var r = Farm.Plant(S, key, seed);
                    if (!r.ok) return false;
                    LastSeed = seed;
                    // 12-25 (Claude): players of the big farm games complain first about sowing and picking plot by plot. The copper hoe draws a furrow of three. 建议
                    int more = ToolUpgrades.Has(S, "hoe") ? Row(s, "plant", k => Farm.Plant(S, k, seed).ok, "dirt") : 0;
                    g.Say(more > 0 ? $"一排种下了 {more + 1} 株{GameData.Crops[r.crop].name}" : $"种下了{GameData.Crops[r.crop].name}，记得每天浇水");
                    return true;
                }
                case "water":
                {
                    var r = Farm.Water(S, key);
                    int more = r.ok && ToolUpgrades.Has(S, "can") ? Row(s, "water", k => Farm.Water(S, k).ok, "water") : 0;
                    // 12-13 (QX-N, numbers/story): Preserve the ordinary copper stroke and count only plots actually watered by the extension.
                    int extra = r.ok ? Irrigation.Run(S, more + 1) : 0;
                    if (extra > 0) { g.Say($"水管又浇了 {extra} 格，共 {extra + more + 1} 格"); return true; }
                    g.Say(r.ok ? (more > 0 ? $"铜水壶一下浇了 {more + 1} 格" : "浇好水了") : "要有水壶才能浇水"); return r.ok;
                }
                case "harvest":
                {
                    void Pop(string item, string k) { var xy = k.Split(','); g.Gained(item, HomeIslandLayout.TileToWorld(int.Parse(xy[0]), int.Parse(xy[1]))); }
                    var r = Farm.Harvest(S, key);
                    if (!r.ok) { g.Say("背包满了"); return false; }
                    Pop(r.item, key);
                    // 12-25 (Claude): one sweep of the arms takes the ripe neighbours along, with bare hands and from the first harvest on. 建议
                    int more = Row(s, "harvest", k => { var x = Farm.Harvest(S, k); if (x.ok) Pop(x.item, k); return x.ok; }, "leaf");
                    g.Say(more > 0 ? $"一把收了 {more + 1} 棵" : $"收获了{GameData.Item(r.item).name}！");
                    return true;
                }
                default: g.Say("今天浇过水了，睡一觉它就会长"); return false;
            }
        }
    }

    // 12-05: camera pitch and zoom should move the splash patch across the ground, never lift it.
    [DefaultExecutionOrder(200)]
    sealed class RainSplashPlane : MonoBehaviour
    {
        Transform eye;
        void Awake() => eye = GetComponentInParent<Camera>().transform;
        // 12-12 (QS, review round 10): Project the impact patch before OutdoorWeather emits in Update.
        void OnEnable() => Update();
        void Update()
        {
            var at = eye.position; var dir = eye.forward;
            at += dir * (at.y > 0 && dir.y < -.01f ? -at.y / dir.y : 6f);
            at.y = 0;
            transform.SetPositionAndRotation(at, Quaternion.Euler(90, eye.eulerAngles.y, 0));
        }
    }

    // 12-05 (WP-3C): a camera-sized shower covers either island without simulating rain across the whole map.
    static class IslandRain
    {
        // 12-12 (QS, review round 10): Reuse the round ring stamp. Horizontal billboards already foreshorten
        // in perspective and OutdoorWeather emits only on confirmed receivers. 建议
        static void AddSplashes(Transform parent)
        {
            var rings = PropFx.Emitter(parent, "ring", 0);
            rings.gameObject.name = "rain splashes"; rings.gameObject.AddComponent<RainSplashPlane>();
            var size = rings.sizeOverLifetime;
            size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, .32f, 1, 1));
            rings.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.HorizontalBillboard;
        }

        public static void Show(ref ParticleSystem rain, bool raining)
        {
            if (raining && !rain)
            {
                var camera = Camera.main; if (!camera) return;
                rain = PropFx.Emitter(camera.transform, "dot", 0);
                rain.transform.localPosition = new Vector3(0, 2, 6);
                var main = rain.main; main.maxParticles = 110; main.startLifetime = .8f; main.startSpeed = 0;
                // 12-05 (R6 review: near streaks too long and strong): thinner, fainter, shorter
                main.startSize = .05f; main.startColor = new Color(.84f, .92f, 1, .30f);   // 建议
                var size = rain.sizeOverLifetime; size.enabled = false;
                var shape = rain.shape; shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = new Vector3(10, 3, 6);
                var velocity = rain.velocityOverLifetime; velocity.enabled = true; velocity.space = ParticleSystemSimulationSpace.World;
                velocity.x = .6f; velocity.y = -9f;
                var emission = rain.emission; emission.enabled = true; emission.rateOverTime = 110;
                var drops = rain.GetComponent<ParticleSystemRenderer>(); drops.renderMode = ParticleSystemRenderMode.Stretch;
                drops.lengthScale = 5.5f; drops.velocityScale = .025f;   // 建议
                AddSplashes(rain.transform);
            }
            if (rain && rain.gameObject.activeSelf != raining)
            {
                if (!raining) rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                rain.gameObject.SetActive(raining);
                if (raining) rain.Play(true);
            }
        }
    }

    // 12-05 (WP-3C): optional writing stays outside the rules, so absent resources and old saves work on day one.
    static class IslandNotes
    {
        static Mailbox.Letter[] letters;
        static string[] bottles;
        public static Mailbox.Letter[] Letters => letters ??= Read<Mailbox.Letter>("letters", "letters");
        public static string[] Bottles => bottles ??= Read<string>("bottles", "messages");

        static T[] Read<T>(string file, string key)
        {
            var asset = Resources.Load<TextAsset>("Data/" + file);
            return asset && JObject.Parse(asset.text)[key] is JArray rows ? rows.ToObject<T[]>() : Array.Empty<T>();
        }
    }

    // 12-05 (WP-3C): both shores share one float and one press window for the duration of a cast.
    class FishingLine
    {
        readonly GameSession session;
        readonly PlayerMover mover;
        Transform rig, bobber; LineRenderer line; static Material thread;
        Vector3 feet;
        int day, attempt;
        float splashAt, biteAt, reelUntil;
        FishShadow shadow; bool swims; float metres;
        public Spot Prompt { get; private set; }

        public FishingLine(GameSession session)
        {
            this.session = session;
            mover = session.player.GetComponent<PlayerMover>();
        }

        public static Spot SpotAt(Vector3 water) => new Spot { kind = "fish", verb = "钓鱼", label = "钓鱼 · 看到叹号就收竿", pos = water };

        bool StillHere => !session.Clock.Paused && session.Battle == null && day == session.S.day &&
            (session.player.position - feet).sqrMagnitude < .36f;

        public void Press(Spot spot)
        {
            var s = session.S;
            if (Prompt != null)
            {
                string message = "鱼跑了"; bool reeled = false;
                if (StillHere && reelUntil > 0 && Time.unscaledTime < reelUntil)
                {
                    var catchResult = Fishing.Catch(s, session.Area.Id, attempt);
                    message = catchResult.error;
                    if (catchResult.item != null)
                    {
                        var shore = new Vector3(Prompt.pos.x, feet.y, Prompt.pos.z);
                        var at = Vector3.MoveTowards(feet, shore, 1.4f);
                        // 12-05 (WP-3C): a fallback sprite keeps the catch visible while its item art is missing.
                        if (!UI.UiKit.Icon(catchResult.item))
                        {
                            var icon = catchResult.item == "item_bottle" ? UI.UiKit.Kit("quest_mark") : UI.UiKit.Icon("item_fish");
                            if (icon) WorldDrop.Spawn(icon, at + Vector3.up * .5f, (feet + at) * .5f, session.player, 0, null);
                        }
                        // 12-12 (QT, F5 wiring): the catch breaks the surface before the fish flies to the bag
                        var surface = session.Area is ExpeditionArea ? new Vector3(Prompt.pos.x, IslandTerrain.PondY, Prompt.pos.z) : Prompt.pos;
                        GameplayFx.Splash(surface, GameplayFx.Fishing.Catch);
                        // 12-25 (Claude): every fish is somebody. A new kind or a new record is held up for the lens before it goes into the bag.
                        string item = catchResult.item; var fish = FishBook.Land(s, session.Area.Id, item, attempt); var look = fish != null ? UI.GameUI.FishArt(fish.kind.id) : null;
                        session.Save();
                        if (fish != null && (fish.first || fish.record))
                            CatchShow.Play(session, mover, look, Mathf.Lerp(.34f, .62f, Mathf.InverseLerp(45, 720, fish.length)), surface,
                                () => { session.Landed(fish); UI.GameAudio.Play(fish.first ? "chime" : "sparkle", .8f); },
                                from => { session.Gained(item, from + Vector3.down * .6f, 1, look); session.AfterAction(); });
                        else
                        {
                            session.Gained(item, at, 1, look); session.AfterAction(); session.Landed(fish);
                        }
                        reeled = true;
                    }
                }
                Finish(reeled); session.Say(message);
                return;
            }
            // 12-05 (WP-3C): a late tap on the old reel prompt cannot start another cast.
            if (spot.verb != "钓鱼" || session.Clock.Paused || session.Battle != null) return;
            spot = session.Area.CurrentSpot(session.player.position);
            if (spot?.kind != "fish") return;
            string blocked = Fishing.Blocked(s, session.Area.Id);
            if (blocked != null) { session.Say(blocked); return; }
            day = s.day; attempt = ++s.fishingAttempts; feet = session.player.position;
            var water = spot.data is Vector3 castAt ? castAt : spot.pos;
            splashAt = Time.unscaledTime + .24f;
            float wait = Fishing.BiteDelay(s, attempt);
            biteAt = splashAt + wait;
            reelUntil = 0;
            if (mover)
            {
                mover.FaceTowards(water, true);
                float total = .24f + wait + Fishing.ReelWindow;
                if (!mover.PlayAction("fish_cast", .35f, .65f, "fish_wait", 0, Mathf.Max(.3f, total - .65f), "tool_rod"))
                    mover.PlayAction("water", 0, total, tool: "tool_rod");
            }
            // 12-25 (Claude): the shadow that comes to the float is as long as whoever hangs on this cast
            string prey = Fishing.Draw(s, session.Area.Id, attempt); swims = prey != "item_bottle";
            metres = swims ? Mathf.Clamp(.20f + FishBook.Ask(s, session.Area.Id, prey == "item_fish_gold", attempt).length * .00075f, .24f, .72f) : .26f;
            rig = PropFx.Child(session.transform, "fishing tackle", Vector3.zero);
            // 12-25 (Claude): a red and white float instead of a ball, and a thread that hangs instead of a bar
            bobber = KitMesh.Place("float_0", rig, Vector3.zero, 0, 1.2f, "float").transform;
            if (!thread) { thread = new Material(Resources.Load<Material>("Materials/TransparentUnlit")) { name = "fishing thread", hideFlags = HideFlags.DontSave }; thread.SetColor("_BaseColor", new Color(1, .985f, .93f, .92f)); }
            line = PropFx.Child(rig, "line", Vector3.zero).gameObject.AddComponent<LineRenderer>(); line.sharedMaterial = thread; line.positionCount = 14; line.startWidth = .009f; line.endWidth = .011f;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; line.receiveShadows = false; line.numCornerVertices = 1;
            Prompt = new Spot { kind = "fish", key = spot.key, verb = "收竿", label = "等鱼咬钩", pos = water };
            session.StartCoroutine(Bob(Prompt));
        }

        System.Collections.IEnumerator Bob(Spot cast)
        {
            // 12-12 (QS, review round 10): The expedition's interaction point sits above the visible pond.
            // Lower only the float and retain the home pier's cloud-sea height.
            var pond = session.Area is ExpeditionArea ? session.GetComponent<OutdoorWeather>() : null;
            var water = cast.pos;
            if (pond) water.y = IslandTerrain.PondY;
            bool landed = false;
            while (Prompt == cast)
            {
                float now = Time.unscaledTime;
                if (!StillHere || (reelUntil > 0 && now >= reelUntil))
                {
                    Finish();
                    if (!session.Clock.Paused && day == session.S.day) session.Say("鱼跑了");
                    yield break;
                }
                if (reelUntil == 0 && now >= biteAt)
                {
                    cast.label = "!";
                    reelUntil = now + Fishing.ReelWindow;
                    if (shadow) shadow.Bite();
                    GameplayFx.Splash(water, GameplayFx.Fishing.Bite);   // 12-12 (QT, F5 wiring): the float dips
                }
                OrbitCamera.Watch(water);
                if (!mover || !mover.TryWorkingTip(out var tip)) tip = feet + Vector3.up * .9f;
                float t = Mathf.Clamp01(1 + (now - splashAt) / .24f);
                // 12-12 (QS, review round 10): Anchor the splash on touchdown, without changing the cast or bite timers. 建议
                if (!landed && t >= 1) { if (pond) pond.PondSplash(water, .08f); GameplayFx.Splash(water); landed = true; shadow = FishShadow.Come(session.transform, water, feet, metres, biteAt - now - .15f, swims, !pond, attempt); }   // + F5 cast rings
                bool bites = reelUntil > 0; float swing = now - splashAt;
                var surface = water + Vector3.up * (.012f + .016f * Mathf.Sin(swing * 3.4f) - (bites ? .085f + .03f * Mathf.Sin(swing * 27) : 0));
                bobber.position = Vector3.Lerp(tip, surface, t) + Vector3.up * (1.2f * t * (1 - t));
                bobber.rotation = t < 1 ? Quaternion.Euler(0, 0, 300 * t) : Quaternion.Euler(bites ? 24 : 5 * Mathf.Sin(swing * 2.1f), 0, bites ? 14 * Mathf.Sin(swing * 21) : 7 * Mathf.Cos(swing * 1.7f));
                if (FishingRod.Held) FishingRod.Held.Pull(bobber.position, t < 1 ? .30f : bites ? .72f + .16f * Mathf.Sin(swing * 23) : .13f);
                var tied = bobber.TransformPoint(Vector3.up * .21f); float slack = Vector3.Distance(tip, tied) * (bites ? .01f : t < 1 ? .05f : .075f);
                for (int i = 0; i < line.positionCount; i++) { float k = i / (line.positionCount - 1f); line.SetPosition(i, Vector3.Lerp(tip, tied, k) + Vector3.down * (4 * slack * k * (1 - k))); }
                yield return null;
            }
        }

        void Finish(bool reeled = false)
        {
            Prompt = null;
            if (shadow) { if (reeled) UnityEngine.Object.Destroy(shadow.gameObject); else shadow.Leave(); shadow = null; }
            if (rig) { rig.gameObject.SetActive(false); UnityEngine.Object.Destroy(rig.gameObject); }
            if (mover && reeled && mover.PlayAction("fish_reel", 0, .8f, tool: "tool_rod")) { if (FishingRod.Held) FishingRod.Held.Reel(); return; }
            if (mover && mover.HeldTool == "tool_rod") mover.PlayAction("Move", 0, .1f);
        }
    }
}
