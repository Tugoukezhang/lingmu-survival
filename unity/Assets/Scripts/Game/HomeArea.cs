using System;
using System.Collections.Generic;
using System.Linq;
using Lingmu.Rules;
using Lingmu.World;
using UnityEngine;

namespace Lingmu.Game
{
    public class HomeArea : Area
    {
        public override string Id => "home";
        const float InteractRange = 70f / GameSession.PxPerMeter;
        public static string LastSeed;
        public static Action<HomeArea, Spot> SeedPickRequested;
        public string PickedSeed { get; set; }
        public IslandWalkMap walk;
        public HomeIslandLayout Layout { get; private set; }
        readonly List<Spot> spots = new List<Spot>();
        // 11-29 WP-2B: the trees and rocks round the island (placed by Editor/HomeIslandBuilder); kept out of MapSpots so
        // fifty trees don't crowd the map, and checked after the facilities so a tree never steals the tent's prompt
        readonly List<Spot> wildSpots = new List<Spot>();
        readonly Dictionary<string, GameObject> wild = new Dictionary<string, GameObject>(), stumps = new Dictionary<string, GameObject>();
        bool lotBlocked;

        void Awake()
        {
            Layout = HomeIslandLayout.Generate(); var L = Layout;
            void Add(string kind, string verb, string label, float x, float y) =>
                spots.Add(new Spot { kind = kind, verb = verb, label = label, pos = HomeIslandLayout.TileToWorld(x, y) });
            Add("tent", "睡觉", "帐篷 · 点互动睡觉", L.Tent.x, L.Tent.y - .15f);
            Add("ship", "出货", "出货箱 · 放进去明早换四叶草", L.ShipBox.x, L.ShipBox.y);
            Add("seeds", "买种子", "种子摊 · 买种子", L.SeedStand.x, L.SeedStand.y);
            Add("storage", "仓库", "仓库 · 点互动打开", L.Storage.x + .35f, L.Storage.y - .35f);
            Add("dock", "出发", "飞艇码头 · 坐飞艇去远征岛", L.DockTile.x, L.DockTile.y + .5f);
            Add("door", "进屋", "小屋 · 进屋", L.CottageRect.x + L.CottageRect.w / 2f - .5f, L.CottageRect.y + L.CottageRect.h);
            Add("bridge", "过桥", "吊桥 · 去风铃小镇（10 分钟）", L.BridgeTile.x, L.BridgeTile.y + .5f);
            Add("campfire", "制作", "营火 · 在这儿制作工具和食物", L.Campfire.x, L.Campfire.y);
            Add("expand", "扩建", "扩建用地 · 买下变成第二块农田", L.ExpandRect.x + L.ExpandRect.w / 2f - .5f, L.ExpandRect.y + L.ExpandRect.h);
        }
        void Start()
        {
            bool expanded = S.world?.expanded ?? false;
            if (walk && !expanded) { walk.Block(Layout.ExpandRect); lotBlocked = true; }
            if (expanded) ClearExpansionLot();
            if (Session.player)
            {
                var roamer = GetComponent<HomePetRoamer>() ?? gameObject.AddComponent<HomePetRoamer>();
                roamer.Init(this, Session);
            }
            FindWild();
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
            foreach (var kv in wild)
            {
                if (!kv.Value || kv.Value.activeSelf || !HomeWild.Standing(S, kv.Key)) continue;
                kv.Value.SetActive(true);
                if (stumps.TryGetValue(kv.Key, out var st)) { if (st) Destroy(st); stumps.Remove(kv.Key); }
                var xy = kv.Key.Substring(5).Split(',');
                if (kv.Key.StartsWith("rock:") && walk) walk.Block(int.Parse(xy[0]), int.Parse(xy[1]));
            }
        }
        // what a felled tree leaves: a low bark cylinder with pale rings on top (flat colours, no texture)
        GameObject Stump(Vector3 at)
        {
            var root = new GameObject("stump"); root.transform.SetParent(transform, false); root.transform.position = at;
            PropFx.Piece(root.transform, "bark", Vector3.up * .09f, new Vector3(.38f, .09f, .38f), new Color(.47f, .31f, .19f), PrimitiveType.Cylinder);
            PropFx.Piece(root.transform, "rings", Vector3.up * .182f, new Vector3(.32f, .004f, .32f), new Color(.88f, .72f, .48f), PrimitiveType.Cylinder);
            ContactShadow.AddStatic(root, .9f);
            return root;
        }
        public override GameObject ViewOf(Spot s) =>
            s?.kind == "wild" && s.key != null && HomeWild.Standing(S, s.key) && wild.TryGetValue(s.key, out var g) && g && g.activeSelf ? g : null;
        void Update()
        {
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
        public override IEnumerable<Spot> MapSpots() => spots;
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
                if (s.kind == "expand" && (S.world?.expanded ?? false)) continue;
                float d = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(s.pos.x, s.pos.z));
                if (d < bd) { bd = d; best = s; }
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
            return best ?? HomePetRoamer.NearestInteractable(p, InteractRange);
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
                case "tent": Session.EndDay(true); break;
                case "plot": ok = FarmAt(s); break;
                case "ship": return "ship";
                case "seeds": return "seeds";
                case "storage": return "storage";
                case "campfire": return "craft";
                case "dock": return "dock";
                case "expand": return "expand";
                case "door": Session.GoTo("house"); break;
                case "bridge": Session.GoTo("town"); break;
                case "companion": ok = HomePetRoamer.Interact(s); break;
            }
            return null;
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
                StartCoroutine(PuffLater(at, puff, .45f + .08f * done));
            }
            return done;
        }
        System.Collections.IEnumerator PuffLater(Vector3 at, string kind, float t) { yield return new WaitForSeconds(t); Impact.Puff(at, kind, .14f); }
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
                    if (r.ok) { LastSeed = seed; g.Say($"种下了{GameData.Crops[r.crop].name}，记得每天浇水"); }
                    return r.ok;
                }
                case "water":
                {
                    var r = Farm.Water(S, key);
                    int more = r.ok && ToolUpgrades.Has(S, "can") ? Row(s, "water", k => Farm.Water(S, k).ok, "water") : 0;
                    g.Say(r.ok ? (more > 0 ? $"铜水壶一下浇了 {more + 1} 格" : "浇好水了") : "要有水壶才能浇水"); return r.ok;
                }
                case "harvest":
                {
                    var r = Farm.Harvest(S, key); g.Say(r.ok ? $"收获了{GameData.Item(r.item).name}！" : "背包满了");
                    if (r.ok) { var xy = key.Split(','); g.Gained(r.item, HomeIslandLayout.TileToWorld(int.Parse(xy[0]), int.Parse(xy[1]))); }
                    return r.ok;
                }
                default: g.Say("今天浇过水了，睡一觉它就会长"); return false;
            }
        }
    }
}
