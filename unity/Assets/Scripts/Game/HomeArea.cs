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
    public class HomeArea : Area
    {
        public override string Id => "home";
        const float InteractRange = 70f / GameSession.PxPerMeter;
        public static string LastSeed;
        public static Action<HomeArea, Spot> SeedPickRequested;
        public string PickedSeed { get; set; }
        public IslandWalkMap walk;
        public HomeIslandLayout Layout { get; private set; }
        Spot dockFishing;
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
            // 12-05 (WP-3C): the cloud sea lies below the pier, and the airship is moored on its east side.
            var sea = FindAnyObjectByType<Backdrop>();
            var water = HomeIslandLayout.TileToWorld(L.DockTile.x - 1.5f, L.DockTile.y + 1.65f);
            water.y = sea ? sea.seaHeight : -.38f;
            dockFishing = FishingLine.SpotAt(water);
            Add("door", "进屋", "小屋 · 进屋", L.CottageRect.x + L.CottageRect.w / 2f - .5f, L.CottageRect.y + L.CottageRect.h);
            // 12-05 (WP-3C): the reserved tile beside the cottage steps leaves the doorway clear.
            int mailX = L.CottageRect.x + L.CottageRect.w - 1, mailY = L.CottageRect.y + L.CottageRect.h;
            Add("mail", "看信", "信箱 · 看信和明天的天气", mailX, mailY);
            var mailbox = PropFx.Child(transform, "mailbox", Vector3.zero);
            mailbox.position = HomeIslandLayout.TileToWorld(mailX, mailY);
            PropFx.Piece(mailbox, "post", Vector3.up * .31f, new Vector3(.12f, .62f, .12f), new Color(.49f, .31f, .18f));
            PropFx.Piece(mailbox, "box", Vector3.up * .72f, new Vector3(.49f, .32f, .38f), new Color(.77f, .47f, .27f));
            PropFx.Piece(mailbox, "letter slot", new Vector3(0, .76f, -.194f), new Vector3(.32f, .035f, .014f), new Color(.31f, .19f, .13f));
            SolidBody.Add(mailbox.gameObject, .22f);
            Add("bridge", "过桥", "吊桥 · 去风铃小镇（10 分钟）", L.BridgeTile.x, L.BridgeTile.y + .5f);
            Add("campfire", "制作", "营火 · 在这儿制作工具和食物", L.Campfire.x, L.Campfire.y);
            Add("expand", "扩建", "扩建用地 · 买下变成第二块农田", L.ExpandRect.x + L.ExpandRect.w / 2f - .5f, L.ExpandRect.y + L.ExpandRect.h);
            // 12-05 (WP-3C): a dawn flight or faint brings its overnight report here before the HUD opens it.
            if (GameSession.PendingReport != null)
            {
                Fishing.NewDay(S);
                Weather.AfterSettlement(S, GameSession.PendingReport);
                GameSession.Store.Save(S);
            }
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
            var dock = Layout.DockTile;
            if (tx == dock.x && ty == dock.y && Session.player)
            {
                var mover = Session.player.GetComponent<PlayerMover>();
                var edge = HomeIslandLayout.TileToWorld(dock.x, dock.y);
                if (p.z <= edge.z && mover && mover.Facing.z < -.45f)
                    return dockFishing;
            }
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

    // 12-05: camera pitch and zoom should move the splash patch across the ground, never lift it.
    [DefaultExecutionOrder(200)]
    sealed class RainSplashPlane : MonoBehaviour
    {
        Transform eye;
        void Awake() => eye = GetComponentInParent<Camera>().transform;
        void OnEnable() => LateUpdate();
        void LateUpdate()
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
        static Texture2D ring;

        static Texture2D RingStamp()
        {
            if (ring) return ring;
            const int n = 32;
            ring = new Texture2D(n, n, TextureFormat.RGBA32, false) {
                name = "rain ripple", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[n * n];
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                float u = (x + .5f) * 2 / n - 1, v = (y + .5f) * 2 / n - 1;
                float r = Mathf.Sqrt(u * u + 1.9f * v * v);
                pixels[y * n + x] = new Color(1, 1, 1, 1 - Mathf.SmoothStep(0, 1, Mathf.Abs(r - .81f) / .17f));
            }
            ring.SetPixels32(pixels); ring.Apply(false, true);
            return ring;
        }

        static void AddSplashes(Transform parent)
        {
            var rings = PropFx.Emitter(parent, "white", 0);
            rings.gameObject.name = "rain splashes"; rings.gameObject.AddComponent<RainSplashPlane>();
            var main = rings.main; main.maxParticles = 25; main.startLifetime = .35f; main.startSpeed = 0;
            main.startSize = .18f; main.startColor = new Color(.85f, .94f, 1, .66f);
            var shape = rings.shape; shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Rectangle;
            shape.scale = new Vector3(8, 5, 1);
            // 12-05: keep the ink emitter's alpha fade, but let the ripple spread instead of shrinking.
            var size = rings.sizeOverLifetime; size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, .05f / .18f, 1, 1));
            var emission = rings.emission; emission.enabled = true; emission.rateOverTime = 70;
            var r = rings.GetComponent<ParticleSystemRenderer>(); r.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            var ink = new MaterialPropertyBlock(); var stamp = RingStamp();
            ink.SetTexture("_BaseMap", stamp); ink.SetTexture("_MainTex", stamp); r.SetPropertyBlock(ink);
        }

        public static void Show(ref ParticleSystem rain, bool raining)
        {
            if (raining && !rain)
            {
                var camera = Camera.main; if (!camera) return;
                rain = PropFx.Emitter(camera.transform, "dot", 0);
                rain.transform.localPosition = new Vector3(0, 2, 6);
                var main = rain.main; main.maxParticles = 110; main.startLifetime = .8f; main.startSpeed = 0;
                main.startSize = .064f; main.startColor = new Color(.84f, .92f, 1, .45f);
                var size = rain.sizeOverLifetime; size.enabled = false;
                var shape = rain.shape; shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = new Vector3(10, 3, 6);
                var velocity = rain.velocityOverLifetime; velocity.enabled = true; velocity.space = ParticleSystemSimulationSpace.World;
                velocity.x = .6f; velocity.y = -9f;
                var emission = rain.emission; emission.enabled = true; emission.rateOverTime = 110;
                var drops = rain.GetComponent<ParticleSystemRenderer>(); drops.renderMode = ParticleSystemRenderMode.Stretch;
                drops.lengthScale = 8f; drops.velocityScale = .025f;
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
        Transform rig, bobber, line;
        Vector3 feet;
        int day, attempt;
        float splashAt, biteAt, reelUntil;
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
                        session.Gained(catchResult.item, at, 1);
                        session.Save(); session.AfterAction();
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
            splashAt = Time.unscaledTime + .24f;
            float wait = Fishing.BiteDelay(s, attempt);
            biteAt = splashAt + wait;
            reelUntil = 0;
            if (mover)
            {
                mover.FaceTowards(spot.pos, true);
                float total = .24f + wait + Fishing.ReelWindow;
                if (!mover.PlayAction("fish_cast", .35f, .65f, "fish_wait", 0, Mathf.Max(.3f, total - .65f), "tool_net"))
                    mover.PlayAction("water", 0, total, tool: "tool_net");
            }
            rig = PropFx.Child(session.transform, "fishing tackle", Vector3.zero);
            bobber = PropFx.Piece(rig, "float", Vector3.zero, Vector3.one * .19f, new Color(1f, .40f, .22f), PrimitiveType.Sphere).transform;
            line = PropFx.Piece(rig, "line", Vector3.zero, Vector3.one, PropFx.Cream).transform;
            Prompt = new Spot { kind = "fish", verb = "收竿", label = "等鱼咬钩", pos = spot.pos };
            session.StartCoroutine(Bob(Prompt));
        }

        System.Collections.IEnumerator Bob(Spot cast)
        {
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
                }
                if (!mover || !mover.TryWorkingTip(out var tip)) tip = feet + Vector3.up * .9f;
                float t = Mathf.Clamp01(1 + (now - splashAt) / .24f);
                var surface = cast.pos + Vector3.up * (.075f + .035f * Mathf.Sin((now - splashAt) * 6) - (reelUntil > 0 ? .075f : 0));
                bobber.position = Vector3.Lerp(tip, surface, t) + Vector3.up * (1.2f * t * (1 - t));
                var span = bobber.position - tip;
                line.position = (tip + bobber.position) * .5f;
                if (span.sqrMagnitude > .00001f) line.rotation = Quaternion.LookRotation(span);
                line.localScale = new Vector3(.016f, .016f, span.magnitude);
                yield return null;
            }
        }

        void Finish(bool reeled = false)
        {
            Prompt = null;
            if (rig) { rig.gameObject.SetActive(false); UnityEngine.Object.Destroy(rig.gameObject); }
            if (mover && reeled && mover.PlayAction("fish_reel", 0, .8f, tool: "tool_net")) return;
            if (mover && mover.HeldTool == "tool_net") mover.PlayAction("Move", 0, .1f);
        }
    }
}
