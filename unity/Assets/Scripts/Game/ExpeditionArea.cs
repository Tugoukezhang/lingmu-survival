using System.Collections.Generic;
using System.Linq;
using Lingmu.Core;
using Lingmu.Rules;
using Lingmu.World;
using UnityEngine;

namespace Lingmu.Game
{
    public class ExpeditionArea : Area
    {
        public override string Id => "expedition";
        const float InteractRange = 70f / GameSession.PxPerMeter;
        const float DispelRange = 2f;
        static float Px(float m) => m * GameSession.PxPerMeter;
        public IslandMap Island { get; private set; }
        public Transform Player => Session.player;
        public IslandWalkMap walk;
        public GameObject dockPrefab;
        IslandTerrain terrain;
        // 12-12 (QT, precision round): Night pickups and new fires can hide verge cards without changing the island.
        GrassField grass;
        Player.PlayerMover mover;
        GroundMist mist;
        Transform props;
        IslandThing[] chestPlacements;
        HashSet<(int, int)> landingPath;
        HashSet<(int x, int y)> arrivalMainland;
        readonly Dictionary<string, GameObject> things = new Dictionary<string, GameObject>();
        readonly List<WildPet> wild = new List<WildPet>();
        readonly Dictionary<string, (GameObject go, Light light)> fireViews = new Dictionary<string, (GameObject, Light)>();
        GameObject lostBagView;
        Light playerLight;
        bool wading;
        int coveredFrame = -1; bool covered;
        const float ChartRadius = 6f, ChimeInterval = 2f; // 建议：沿足迹清开 6 米，一次行走最多每 2 秒叮一次
        float[] chartFade;
        Vector2 lastChartPosition;
        bool hasChartPosition;
        float nextChime;
        public int ChartRevision { get; private set; }
        bool showLandingWildlife;
        Camera landingCamera;

        void Awake()
        {
            var s = GameSession.I.S;
            var ex = s.expedition ?? (s.expedition = new ExpeditionState { seed = Travel.NewIslandSeed(s) });
            var original = IslandGen.Generate(ex.seed);
            landingPath = IslandGen.LandingPath(original);
            chestPlacements = original.chests.ToArray(); // geometry only; never put a used chest back into Island.chests
            Island = IslandGen.ApplyChanges(original, ex.changes);
            var isl = Island;
            int cells = isl.cols * isl.rows, bytes = (cells + 7) / 8;
            int trip = s.flags.trips ?? 0;
            showLandingWildlife = s.player.x == null && s.player.y == null;
            if (ex.chartedTrip != trip || ex.chartedCells?.Length != bytes)
            { ex.chartedCells = new byte[bytes]; ex.chartedTrip = trip; }
            chartFade = new float[cells];
            var shape = new IslandShape { cols = isl.cols, rows = isl.rows, seed = isl.seed,
                land = (x, y) => In(x, y) && isl.walk[y][x], water = (x, y) => In(x, y) && isl.water[y][x] };
            var landing = new Vector2(isl.landing.tx + .5f, isl.landing.ty + .5f);
            shape.curves.Add((landing + new Vector2(-.9f, .4f), landing + new Vector2(.9f, .4f), 0, -1.4f));
            foreach (var c in isl.camps) shape.curves.Add((landing, new Vector2(c.tx + .5f, c.ty + .5f), (c.tx % 3 - 1) * .08f, .7f));
            // 12-12 (QT, precision round): Share the existing visual reservations, including the dry boarding route and the saved bag.
            var clear = new HashSet<(int, int)>(landingPath);
            shape.edgePlants = EdgePlants(shape, clear);
            var ground = new GameObject("Island"); ground.SetActive(false);
            terrain = ground.AddComponent<IslandTerrain>(); terrain.shape = shape; ground.SetActive(true);
            walk = ground.AddComponent<IslandWalkMap>(); walk.Init(isl.cols, isl.rows, (x, y) => isl.walk[y][x]);
            var bounds = new Bounds(W(-.5f, -.5f), Vector3.zero);
            bounds.Encapsulate(W(walk.Cols - .5f, walk.Rows - .5f));
            mist = GroundMist.Create(ground.transform, bounds);
            props = new GameObject("Props").transform;
            BuildProps(); RefreshBlocking();
            // 12-12 (QT, precision round): Keep even harvested cells clear on return. Use the original seed layout, including nonblocking pickups.
            grass = ground.AddComponent<GrassField>(); grass.seed = isl.seed; grass.flowersPerTile = .12f; grass.quietOpenTurf = true;
            grass.keepClear.UnionWith(clear);
            foreach (var o in original.resources.Concat(original.pets).Concat(original.thorns))
            {
                grass.keepClear.Add((o.tx, o.ty));
                if (o.type is "tree" or "rock") grass.vergeProps.Add((new Vector2(o.tx + .5f, o.ty + .5f), o.type == "tree"));
            }
            mover = FindAnyObjectByType<Player.PlayerMover>(); if (mover) mover.map = walk;
            Session.Changed += InventoryChanged;
        }
        void OnDestroy() { if (Session) Session.Changed -= InventoryChanged; }
        bool In(int x, int y) => x >= 0 && y >= 0 && x < Island.cols && y < Island.rows;
        static Vector3 W(float x, float y) => HomeIslandLayout.TileToWorld(x, y);
        static int Hash(string id, int seed)
        { unchecked { int h = seed * 31; foreach (char c in id) h = h * 131 + c; return h & 0x7fffffff; } }
        static float D(Vector3 a, Vector3 b) { float x = a.x - b.x, z = a.z - b.z; return Mathf.Sqrt(x * x + z * z); }

        // 12-07 night (GPT review 5: "isolated copies at similar intervals read as spawn positions rather than a glade"): the
        // tiles stay IslandGen's (gathering, cover and reach still use the tile centre); only the look gathers. A shrub leans
        // toward the nearest tree, rock or bush within two tiles, and shrubs and bushes each take their own size. 建议
        Vector3 Gathered(Vector3 at)
        {
            Vector3 anchor = at; float best = 2.2f;
            foreach (var o in Island.resources)
            {
                if (o.type is not ("tree" or "rock" or "bush")) continue;
                var w = W(o.tx, o.ty); float d = D(w, at);
                if (d > .1f && d < best) { best = d; anchor = w; }
            }
            if (best >= 2.2f) return at;
            var lean = anchor - at; lean.y = 0;
            return at + lean.normalized * Mathf.Clamp(best - .8f, 0, .34f);
        }

        // 12-12 (QT, precision round): Populate the shared visual copy only. LandingPath remains unchanged for the camp rules.
        List<(Vector2 at, bool floating)> EdgePlants(IslandShape shape, HashSet<(int, int)> clear)
        {
            var isl = Island;
            void Reserve(int x, int y, int r)
            {
                for (int j = y - r; j <= y + r; j++) for (int i = x - r; i <= x + r; i++) clear.Add((i, j));
            }
            Reserve(isl.landing.tx, isl.landing.ty, 2);
            foreach (var c in isl.camps) Reserve(c.tx, c.ty, 1);
            foreach (var o in isl.resources.Concat(isl.pets).Concat(isl.thorns).Concat(chestPlacements)) clear.Add((o.tx, o.ty));
            foreach (var f in Camp.Fires(S)) clear.Add((f.tx, f.ty));
            if (S.player.x is double px && S.player.y is double py)
                clear.Add(((int)(px / GameSession.PxPerMeter), (int)(py / GameSession.PxPerMeter)));
            if (S.expedition.lostBag is LostBag bag)
                clear.Add(((int)(bag.x / GameSession.PxPerMeter), (int)(bag.y / GameSession.PxPerMeter)));

            // 12-12 (QS, review round 10): At most 60 pairs of 12-triangle tufts. Keep their spread off both the painted curves and the dry route. 建议
            const int limit = 60;
            var beds = new List<(Vector2 at, bool floating)>(limit);
            var paths = shape.PathSegments();
            bool Plant(Vector2 p, bool floating = false)
            {
                if (beds.Count >= limit) return false;
                for (int j = Mathf.FloorToInt(p.y - .38f); j <= p.y + .38f; j++)
                    for (int i = Mathf.FloorToInt(p.x - .38f); i <= p.x + .38f; i++)
                        if (!shape.land(i, j) || clear.Contains((i, j)) || isl.water[j][i] != floating) return false;
                if (IslandShape.PathClearance(p, paths) < .45f) return false;
                foreach (var bed in beds) if ((bed.at - p).sqrMagnitude < .72f) return false;
                beds.Add((p, floating)); return true;
            }

            // 12-12 (QS, review round 10): Break the bank into pockets, leaving gaps for fishing. No draws from the island or prop RNG. 建议
            for (int y = 1; y < isl.rows - 1; y++) for (int x = 1; x < isl.cols - 1; x++)
            {
                if (!isl.water[y][x]) continue;
                foreach (var d in Banks)
                {
                    if (isl.water[y + d.y][x + d.x]) continue;
                    float h = IslandTerrain.Hash(x + d.x, y + d.y, isl.seed);
                    if (h < .22f) continue;
                    // 12-12 (QS, review round 10): Stagger the fans along the bank. Try closer to shore when a narrow strip backs onto a reserved tile. 建议
                    var from = new Vector2(x + .5f, y + .5f);
                    var offset = new Vector2(d.y, -d.x) * ((h - .60f) * .55f);
                    if (!Plant(from + (Vector2)d * (1.18f + .23f * h) + offset)) Plant(from + (Vector2)d * 1.10f);
                }
            }
            // 12-12 (QS, review round 10): Give pond crystals first pick of the remaining pairs. Check the water itself before placing floating leaves. 建议
            foreach (var r in isl.resources.OrderByDescending(o => o.rare))
            {
                if (beds.Count >= limit) break;
                if (r.type is not ("tree" or "rock" or "crystal")) continue;
                var at = new Vector2(r.tx + .5f, r.ty + .5f);
                bool pond = r.type == "crystal" && Banks.Any(d => shape.water(r.tx + d.x, r.ty + d.y));
                float phase = IslandTerrain.Hash(r.tx, r.ty, isl.seed) * 2 * Mathf.PI;
                for (int i = 0; i < 8; i++)
                {
                    float a = phase + i * 2.40f;
                    if (Plant(at + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (pond ? 1.08f : 1.02f), pond)) break;
                }
            }
            return beds;
        }

        void BuildProps()
        {
            var isl = Island;
            // 12-12 (QQ, Antigravity round 8 #6): W is the placement anchor, not the lowered pond bed. Check the terrain at the same tile centres as the shore stones against the lily pads' water plane.
            float? PondAtFoot(IslandThing item)
            {
                float x = item.tx + .5f, y = item.ty + .5f;
                if (terrain.WaterDepthAt(x, y) > 0f && terrain.SurfaceHeightAt(x, y) < IslandTerrain.PondY)
                    return IslandTerrain.PondY;
                return null;
            }

            foreach (var r in isl.resources)
            {
                var at = W(r.tx, r.ty); int h = Hash(r.id, isl.seed);
                things[r.id] = r.type switch
                {
                    "tree" => ModelLibrary.Place(h % 3 == 0 ? "pine" : "tree", props, at, (h % 3 == 0 ? 3.4f : 2.8f) * (.85f + h % 30 / 100f), true, h % 360),
                    "bush" => ModelLibrary.Place("bush", props, at, .95f * (.82f + h % 29 / 80f), true, h % 360),
                    "grass" => ModelLibrary.Place("shrub", props, Gathered(at), .55f * (.8f + h % 41 / 82f), true, h % 360),
                    "rock" => StoneKit.Rock(props, at, h, .85f + h % 25 / 100f, harvest: true),
                    // 12-12 (QQ, Antigravity round 8 #6): Water contact depends on the submerged footprint, not crystal rarity; keep the original placement and seed.
                    _ => StoneKit.Crystal(props, at, h, r.rare, PondAtFoot(r))
                };
            }
            foreach (var c in chestPlacements)
            {
                var model = ModelLibrary.Place("chest", props, W(c.tx, c.ty), c.bonus ? 1.05f : .85f, false, 90);
                // 12-05 (R8 review: "a board stands beside the chest"): the imported root carries the FBX axis turn (X 90)
                // and ChestProp splits and hinges along its own up, so it lives on an upright holder with the model inside.
                var go = new GameObject("chest"); go.transform.SetParent(props, false);
                go.transform.SetPositionAndRotation(W(c.tx, c.ty), Quaternion.Euler(0, 90, 0));
                model.transform.SetParent(go.transform, true);
                var chest = go.AddComponent<ChestProp>();
                things[c.id] = go;
                if (S.expedition.changes.chests.Contains(c.id)) chest.SetOpened();
            }
            // 12-12 (QR, review round 9): ModelLibrary shares the outdoor stone paint directly. Attaching a fixture would clone it for every tile. 建议
            foreach (var t in isl.thorns)
            {
                var thorn = ModelLibrary.Place("thorn", props, W(t.tx, t.ty), .95f, true, Hash(t.id, isl.seed) % 360);
                // 12-12 (QT collision audit): fitted by its height the bramble spread ~3 m over the one tile it blocks, so the
                // hero could stand inside the thorns. Pull the spread in to 1.25 m on the model's two level axes (height kept),
                // then re-centre it on its tile: it now looks exactly as wide as what stops you. 建议
                var b = ModelLibrary.Bounds(thorn); float spread = Mathf.Max(b.size.x, b.size.z);
                if (spread > 1.25f)
                {
                    var tf = thorn.transform; var up = tf.InverseTransformDirection(Vector3.up);
                    int axis = Mathf.Abs(up.x) > Mathf.Abs(up.y) ? (Mathf.Abs(up.x) > Mathf.Abs(up.z) ? 0 : 2) : (Mathf.Abs(up.y) > Mathf.Abs(up.z) ? 1 : 2);
                    var s = tf.localScale; float k = 1.25f / spread;
                    tf.localScale = new Vector3(axis == 0 ? s.x : s.x * k, axis == 1 ? s.y : s.y * k, axis == 2 ? s.z : s.z * k);
                    var nb = ModelLibrary.Bounds(thorn); var at = W(t.tx, t.ty);
                    tf.position += new Vector3(at.x - nb.center.x, b.min.y - nb.min.y, at.z - nb.center.z);
                }
                things[t.id] = thorn;
            }
            var lily = Resources.Load<Material>("Materials/LilyPad");
            // 12-13 (QU, review round 10): Keep the actual stone centres for the shoreline pass without another random draw.
            var shoreStones = new List<Vector2>();
            var rng = new System.Random(isl.seed * 17 + 9);
            for (int y = 1; y < isl.rows - 1; y++)
                for (int x = 1; x < isl.cols - 1; x++)
                {
                    float wd = terrain.WaterDepthAt(x + .5f, y + .5f);
                    if (isl.walk[y][x] && wd > .18f && wd < .44f && rng.NextDouble() < .34)
                    {
                        float ox = ((float)rng.NextDouble() - .5f) * .4f, oy = ((float)rng.NextDouble() - .5f) * .4f;
                        // 12-06: on the pond's sloping bank (IslandTerrain.PondBank), not at turf height above it
                        var shore = W(x + ox, y + oy); shore.y = terrain.SurfaceHeightAt(x + ox + .5f, y + oy + .5f);
                        StoneKit.ShoreStones(props, shore, isl.seed * 73 + y * 97 + x);
                        // 12-13 (QU, review round 10): Use terrain metres, including the existing scatter offset.
                        shoreStones.Add(new Vector2(shore.x, -shore.z));
                    }
                    else if (lily && wd > .52f && rng.NextDouble() < .24)
                    {
                        var q = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(q.GetComponent<Collider>());
                        q.name = "lily pad"; q.transform.SetParent(props, false);
                        float ox = ((float)rng.NextDouble() - .5f) * .35f, oy = ((float)rng.NextDouble() - .5f) * .35f;
                        float sz = .72f + (float)rng.NextDouble() * .34f;
                        var pad = W(x + ox, y + oy); pad.y = IslandTerrain.PondY + .006f; q.transform.position = pad;   // 12-06: on the lowered water
                        q.transform.rotation = Quaternion.Euler(90, (float)rng.NextDouble() * 360, 0); q.transform.localScale = new Vector3(sz, sz, 1);
                        var qr = q.GetComponent<Renderer>(); qr.sharedMaterial = lily; qr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    }
                }
            // 12-13 (QU, review round 10): Finish the water mesh once the shoreline dressing exists.
            terrain.BakePondShore(shoreStones);
            PlaceLandingDock(isl);
            // 12-07 night (Antigravity round 4: "the expedition airship sits by the cliff, not moored"): the home berth, beside the
            // outer planks (the dock's centre is .9 tile out, the home ship 1.25 beyond its dock's centre), and the same line 建议
            var ship = ModelLibrary.Place("airship", props, W(isl.airship.tx + 2.35f, isl.airship.ty + 2.1f) + Vector3.up * .35f, 3.2f, false, 90);
            AirshipMooring.Attach(ship, props.Find("dock") ? props.Find("dock").gameObject : null);
            for (int i = 0; i < isl.pets.Count; i++)
            {
                var w = isl.pets[i]; int lv = PetMath.WildLevel(S.day, new Mulberry32((long)isl.seed * 31 + i).Next);
                // 11-29 review (E-04): a wild pet a few steps from the airship spotted the player the moment they landed;
                // none appears within 4 tiles of the landing (the island layout itself is unchanged)
                if (Mathf.Abs(w.tx - isl.airship.tx) + Mathf.Abs(w.ty - isl.airship.ty) < 4.5f) continue;
                var pet = new GameObject("wild " + w.id).AddComponent<WildPet>();
                pet.Init(this, w.id, w.species, lv, W(w.tx, w.ty)); wild.Add(pet);
            }
            foreach (var f in Camp.Fires(S)) AddFireView(f);
            RefreshLostBag();
            playerLight = new GameObject("player light").AddComponent<Light>(); playerLight.type = LightType.Point;
            playerLight.color = new Color(1, .8f, .55f); playerLight.shadows = LightShadows.None;
        }

        void PlaceLandingDock(IslandMap isl)
        {
            var dockAt = W(isl.airship.tx, isl.airship.ty + 0.9f) + Vector3.down * 0.35f;
            var libDock = ModelLibrary.Get ? ModelLibrary.Get.Find("dock") : null;
            if (libDock != null && libDock.model)
            {
                OutdoorFixture.Attach(ModelLibrary.Place("dock", props, dockAt, 3.1f, false, 90), OutdoorFixture.Surface.Dock);
                return;
            }
            if (dockPrefab)
            {
                var d = Instantiate(dockPrefab, props);
                d.name = "dock";
                d.transform.rotation = Quaternion.Euler(0, 90, 0) * dockPrefab.transform.rotation;
                var b = ModelLibrary.Bounds(d);
                float now = Mathf.Max(b.size.x, b.size.z, 1e-4f);
                d.transform.localScale = dockPrefab.transform.localScale * (3.1f / now);
                b = ModelLibrary.Bounds(d);
                d.transform.position += new Vector3(dockAt.x - b.center.x, dockAt.y - b.min.y, dockAt.z - b.center.z);
                OutdoorFixture.Attach(d, OutdoorFixture.Surface.Dock);
                return;
            }
            // Fallback timber pier + mooring posts + lantern if neither library entry nor prefab is bound
            var pier = new GameObject("dock").transform;
            pier.SetParent(props, false);
            pier.position = W(isl.airship.tx, isl.airship.ty - 0.3f);
            var cedar = new Color(0.68f, 0.50f, 0.34f);
            var postCol = new Color(0.54f, 0.38f, 0.25f);
            for (int i = 0; i < 6; i++)
                PropFx.Piece(pier, "plank", new Vector3(0, -0.02f, -0.35f - i * 0.42f), new Vector3(1.55f, 0.08f, 0.36f), cedar);
            foreach (float sx in new[] { -0.68f, 0.68f })
            {
                PropFx.Piece(pier, "stringer", new Vector3(sx, -0.08f, -1.4f), new Vector3(0.14f, 0.12f, 2.4f), postCol);
                PropFx.Piece(pier, "mooring post", new Vector3(sx, 0.22f, -2.35f), new Vector3(0.18f, 0.95f, 0.18f), postCol, PrimitiveType.Cylinder);
            }
            var lamp = ModelLibrary.Place("lamp", pier, pier.position + new Vector3(-.68f, .024f, -2.35f), 1.45f, true, 0);
            if (!lamp.GetComponentInChildren<MeshRenderer>())
            {
                var head = PropFx.Piece(lamp.transform, "lantern glass", Vector3.up * .76f, new Vector3(.14f, .20f, .14f), Color.white);
                head.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            var fixture = OutdoorFixture.Attach(lamp, OutdoorFixture.Surface.Lamp);
            fixture.Deck = new Bounds(pier.position + new Vector3(0, .02f, -1.4f), new Vector3(1.55f, .04f, 2.46f));
        }

        void RefreshBlocking()
        {
            var isl = Island; wading = Explore.CanWade(S);
            var blocked = IslandGen.BlockedGrid(isl);
            for (int y = 0; y < isl.rows; y++) for (int x = 0; x < isl.cols; x++)
            {
                if (blocked[y][x] || (!wading && isl.water[y][x])) walk.Block(x, y);
                else walk.Unblock(x, y);
            }
            foreach (var f in Camp.Fires(S)) walk.Block(f.tx, f.ty);
            // Audit #15: the lid opens but the chest still occupies its original prop tile, even after loading.
            foreach (var c in chestPlacements) walk.Block(c.tx, c.ty);
            coveredFrame = -1;
        }
        public bool Walkable(Vector3 p) => walk.FootFits(p);
        public override bool CanStand(Vector3 p) => Walkable(p);
        public override Vector3 ArrivePoint(GameState s)
        {
            var (lx, ly) = Island.landing;
            var landing = W(lx, ly);
            arrivalMainland = Camp.Fires(s).Count > 0 ? IslandGen.Mainland(walk.IsFree) : null;
            if (arrivalMainland == null || arrivalMainland.Count == 0 || arrivalMainland.Contains((lx, ly))) return landing;
            var nearest = arrivalMainland.OrderBy(t => (t.x - lx) * (t.x - lx) + (t.y - ly) * (t.y - ly))
                .ThenBy(t => t.y).ThenBy(t => t.x).First();
            return W(nearest.x, nearest.y);
        }

        public bool CanRestoreAt(Vector3 saved)
        {
            // audit #05: old fires can isolate either the landing or the saved position.
            var tile = IslandWalkMap.TileAt(saved);
            return Walkable(saved) && (arrivalMainland == null || arrivalMainland.Contains((tile.x, tile.y)));
        }

        public bool PlayerCovered()
        {
            if (coveredFrame == Time.frameCount) return covered;
            coveredFrame = Time.frameCount; covered = false; var p = Player.position;
            foreach (var r in Island.resources)
                if ((r.type is "grass" or "bush") && Px(D(p, W(r.tx, r.ty))) < Stealth.CoverRange) { covered = true; break; }
            return covered;
        }

        // Presentation-only habitat. Do not move generated entries, renumber pets, or consume the island RNG.
        public Vector3 RestPlace(string species, Vector3 home)
        {
            if (species != "shadecat") return home;
            var best = home; float bd = 6 * 6;
            foreach (var tree in Island.resources)
            {
                if (tree.type != "tree") continue;
                var trunk = W(tree.tx, tree.ty);
                if ((trunk - home).sqrMagnitude > 49) continue;
                for (int i = 0; i < 8; i++)
                {
                    float a = i * Mathf.PI * .25f;
                    var q = trunk + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 1.06f;
                    float d = (q - home).sqrMagnitude;
                    if (d < bd && Walkable(q)) { bd = d; best = q; }
                }
            }
            return best;
        }

        public string CompanionInterest(Vector3 p, float range, out Vector3 at)
        {
            float bd = range; string mark = null; at = p;
            foreach (var c in Island.chests)
            {
                var q = W(c.tx, c.ty); float d = D(q, p);
                if (d < bd) { at = q; bd = d; mark = "!"; }
            }
            foreach (var w in wild)
            {
                if (!w) continue;
                var q = w.transform.position; float d = D(q, p);
                if (d < bd) { at = q; bd = d; mark = "♪"; }
            }
            return mark;
        }

        static readonly Dictionary<string, string> GatherVerb = new Dictionary<string, string> {
            {"tree","砍树"}, {"rock","敲石头"}, {"bush","摘浆果"}, {"grass","割草"}, {"crystal","挖雾晶"}
        };
        string previewType, previewLabel;
        Dictionary<string, int> previewGains;
        Spot netPreview;
        WildPet thrownAt;
        public WildPet AimedPet => mover && mover.Acting && mover.HeldTool == "tool_net" ? thrownAt : null;
        string previewNet, previewStealth; int previewRate;
        string netInBag; bool netDirty = true;
        public override IEnumerable<Spot> MapSpots() => IslandSpots(false);
        public IEnumerable<Spot> ChartSpots()
        {
            int sense = Explore.TreasureSense(S);
            foreach (var spot in IslandSpots(true))
                if (IsCharted(spot.pos) || SensesMark(sense, spot.kind)) yield return spot;
        }
        public static bool SensesMark(int sense, string kind) => kind == "chest" && sense >= 1 || kind == "crystal" && sense >= 2;
        IEnumerable<Spot> IslandSpots(bool chart)
        {
            yield return new Spot { kind = "airship", pos = W(Island.airship.tx, Island.airship.ty) };
            var lb = S.expedition.lostBag;
            if (lb != null) yield return new Spot { kind = "lostbag", pos = new Vector3((float)lb.x / 48, 0, -(float)lb.y / 48) };
            foreach (var f in Camp.Fires(S)) yield return new Spot { kind = "fire", pos = W(f.tx, f.ty) };
            int sense = Explore.TreasureSense(S);
            if (chart || sense >= 1) foreach (var c in Island.chests) yield return new Spot { kind = "chest", pos = W(c.tx, c.ty) };
            // Audit #22: use remaining resources so collected rare crystals disappear from the map.
            if (chart || sense >= 2) foreach (var r in Island.resources)
                if (r.rare) yield return new Spot { kind = "crystal", pos = W(r.tx, r.ty) };
            foreach (var t in Island.thorns) yield return new Spot { kind = "thorn", pos = W(t.tx, t.ty) };
        }

        public override Spot CurrentSpot(Vector3 p)
        {
            foreach (var (_, go) in monsters) if (go && D(go.transform.position, p) < DispelRange)
                return new Spot { kind = "dispel", verb = "驱散", label = "雾怪 · 雾中来客", pos = go.transform.position, data = go };
            // Audit #24: compare positions first; only the winning prompt needs an object and formatted text.
            string kind = null; object target = null; Vector3 pos = default; float bd = InteractRange;
            void Consider(string candidate, Vector3 at, object data = null, float bias = 0)
            {
                float d = D(at, p) - bias;
                if (d < bd) { bd = d; kind = candidate; target = data; pos = at; }
            }
            var isl = Island;
            // 12-05 (WP-3C): face the pond to fish at a busy bank, or turn back toward the chest, pet or airship.
            var shore = ShoreSpot(p, out bool facingWater);
            if (facingWater) return shore;
            Consider("airship", W(isl.airship.tx, isl.airship.ty), bias: .6f);
            var lb = S.expedition.lostBag;
            if (lb != null) Consider("lostbag", new Vector3((float)lb.x / 48, 0, -(float)lb.y / 48));
            if (S.expedition.fires != null) foreach (var f in S.expedition.fires) Consider("fire", W(f.tx, f.ty), f);
            foreach (var c in isl.chests) Consider("chest", W(c.tx, c.ty), c, .6f);
            foreach (var t in isl.thorns) Consider("thorn", W(t.tx, t.ty), t);
            switch (kind)
            {
                case "airship": return new Spot { kind = kind, verb = "回家", label = "飞艇 · 坐飞艇回家（1 小时）", pos = pos };
                case "lostbag": return new Spot { kind = kind, verb = "捡回", label = $"失物包 · {Travel.LostBagCount(S)} 件东西", pos = pos };
                case "fire":
                    var fire = (Campfire)target; int left = Camp.FireLeft(S, fire);
                    return new Spot { kind = kind, verb = "营地", key = fire.id, pos = pos,
                        label = left > 0 ? $"营火 · 还能烧 {left / 60}:{left % 60:00}" : "营火 · 已熄灭（可以添柴）" };
                case "chest":
                    var chest = (IslandThing)target;
                    return new Spot { kind = kind, key = chest.id, verb = "打开", data = chest, pos = pos,
                        label = chest.bonus ? "秘密宝箱 · 点互动打开" : "宝箱 · 点互动打开" };
                case "thorn": return new Spot { kind = kind, key = ((IslandThing)target).id, verb = "开路", pos = pos,
                    label = Explore.CanClear(S) ? "荆棘丛 · 让橡果刺猬开路" : "荆棘丛 · 要橡果刺猬才能开路" };
            }

            float rd = InteractRange; IslandThing res = null;
            foreach (var r in isl.resources)
            {
                float d = D(W(r.tx, r.ty), p) - (IslandGen.Blocking[r.type] ? .45f : 0);
                if (d < rd) { rd = d; res = r; }
            }
            // A pet passing in throwing range shouldn't steal the prompt when you're standing against a resource.
            if (res == null || rd > .64f)
            {
                WildPet near = null; float nd = float.MaxValue;
                foreach (var w in wild)
                {
                    if (!w) continue;
                    float d = Px(D(w.transform.position, p));
                    if (d <= Stealth.ThrowRange && d < nd) { nd = d; near = w; }
                }
                if (near)
                {
                    if (netDirty) { netInBag = Stealth.PickNet(S.inventory); netDirty = false; }
                    var look = near.StealthTo(p); var net = netInBag;
                    int rate = net == null ? 0 : Mathf.RoundToInt((float)Rules.Battle.FieldRate(S, near.species, net, look.stealth) * 100);
                    if (netPreview?.data as WildPet != near || previewNet != net || previewStealth != look.stealth || previewRate != rate)
                    {
                        netPreview = new Spot { kind = "throw", verb = "扔网", data = near };
                        previewNet = net; previewStealth = look.stealth; previewRate = rate;
                        netPreview.label = net == null ? $"{near.DisplayName} · 在工作台编一张捕宠网" :
                            $"{near.DisplayName} · Lv.{near.level} · {Stealth.StealthNames[look.stealth]} · 成功率 {rate}%";
                    }
                    netPreview.pos = near.transform.position; return netPreview;
                }
            }
            if (res == null) return shore;
            var pv = Crafting.Preview(S, res.type);
            if (res.type != previewType || pv.gains != previewGains)
            {
                previewType = res.type; previewGains = pv.gains;
                string name = Crafting.Gather[res.type].name;
                previewLabel = pv.need != null ? $"{name} · 要{GameData.Item(pv.need).name}" :
                    $"{name} · " + string.Join("、", pv.gains.Select(kv => $"{GameData.Item(kv.Key).name} ×{kv.Value}"));
            }
            return new Spot { kind = "gather", verb = GatherVerb[res.type], key = res.id, data = res, pos = W(res.tx, res.ty), label = previewLabel };
        }

        static readonly Vector2Int[] Banks = { Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down };
        readonly Spot shoreFishing = FishingLine.SpotAt(Vector3.zero);
        Spot ShoreSpot(Vector3 p, out bool facingWater)
        {
            facingWater = false;
            var tile = IslandWalkMap.TileAt(p);
            if (!In(tile.x, tile.y) || !Island.walk[tile.y][tile.x] || Island.water[tile.y][tile.x]) return null;
            var water = default(Vector3); float best = float.NegativeInfinity;
            var facing = mover ? mover.Facing : Vector3.zero;
            foreach (var step in Banks)
            {
                var next = tile + step;
                if (!In(next.x, next.y) || !Island.water[next.y][next.x]) continue;
                var at = W(next.x, next.y);
                float score = Vector3.Dot(facing, (at - p).normalized);
                if (score > best) { best = score; water = at; }
            }
            if (float.IsNegativeInfinity(best)) return null;
            facingWater = best > .55f;
            shoreFishing.pos = water + Vector3.down * .04f;
            return shoreFishing;
        }

        public override Vector3? FindPlace(string place, Vector3 from)
        {
            Vector3? Nearest(IEnumerable<Vector3> set)
            {
                Vector3? best = null; float bd = float.MaxValue;
                foreach (var q in set) { float d = (q - from).sqrMagnitude; if (d < bd) { bd = d; best = q; } }
                return best;
            }
            switch (place)
            {
                case "airship": return W(Island.airship.tx, Island.airship.ty);
                case "gather": return Nearest(Island.resources.Select(r => W(r.tx, r.ty)));
                case "wild": return Nearest(wild.Where(w => w).Select(w => w.transform.position));
                case "chest": return Nearest(Island.chests.Select(c => W(c.tx, c.ty)));
                case "lostbag": var lb = S.expedition.lostBag; return lb == null ? (Vector3?)null : new Vector3((float)lb.x / 48, 0, -(float)lb.y / 48);
                default: return null;
            }
        }

        public string CampFireId { get; private set; }
        public override string Act(Spot s) => Act(s, out _);
        public override string Act(Spot s, out bool ok)
        {
            var g = Session;
            ok = true;
            switch (s.kind)
            {
                case "airship": if (Travel.LostBagCount(S) > 0) return "leave"; g.GoTo("home"); break;
                case "gather": ok = Gather((IslandThing)s.data); break;
                case "dispel": Dispel((GameObject)s.data); break;
                case "chest":
                    var chest = s.data as IslandThing ?? Island.chests.FirstOrDefault(x => x.id == s.key);
                    ok = chest != null && OpenChest(chest);
                    break;
                case "thorn":
                    var r = Explore.ClearThorn(S, s.key);
                    ok = r.ok;
                    if (!ok) { g.Say(r.reason == "need-clear" ? "要橡果刺猬在队伍里才能开路" : "已经清掉了"); break; }
                    Island = IslandGen.ApplyChanges(Island, S.expedition.changes); Remove(s.key); RefreshBlocking();
                    g.Say("橡果刺猬把荆棘清开了"); break;
                case "lostbag":
                    var (took, left) = Travel.PickUpLostBag(S);
                    ok = took.Count > 0;
                    g.Say(took.Count > 0 ? $"捡回了 {took.Sum(x => x.count)} 件东西" + (left.Count > 0 ? "，还有一些放不下" : "") : "背包满了");
                    RefreshLostBag(); g.Save(); break;
                case "fire": CampFireId = s.key; return "camp";
                case "throw": ThrowNet((WildPet)s.data); break;
            }
            return null;
        }
        void Remove(string id)
        {
            if (!things.TryGetValue(id, out var go)) return;
            if (go != keepView) Destroy(go);
            things.Remove(id);
        }
        public override GameObject ViewOf(Spot s) => s?.key != null && things.TryGetValue(s.key, out var g) ? g : null;
        bool CanReachGather(IslandThing r)
        {
            var at = W(r.tx, r.ty);
            var from = Player.position; from.y = at.y;
            float distance = D(from, at);
            if (distance - (IslandGen.Blocking[r.type] ? .45f : 0) >= InteractRange) return false;
            float reach = GameSession.ActionClip(GatherVerb[r.type]).reach;
            if (distance <= reach) return true;

            // Audit #10: sweep the hero's footprint to the tool stance before awarding loot. The gathered
            // prop itself is removed by the action, but a strip of water or another obstacle stays in the way.
            var direction = (at - from).normalized;
            var stance = from + direction * (distance - reach);
            var foot = IslandWalkMap.Foot;
            var corner = new Vector3(foot.x, 0, foot.y);
            var min = IslandWalkMap.TileAt(Vector3.Min(from, stance) - corner);
            var max = IslandWalkMap.TileAt(Vector3.Max(from, stance) + corner);
            var ray = new Ray(from, direction);
            float tile = HomeIslandLayout.TileSize;
            for (int y = max.y; y <= min.y; y++)
                for (int x = min.x; x <= max.x; x++)
                {
                    if ((x == r.tx && y == r.ty) || walk.IsFree(x, y)) continue;
                    var obstacle = new Bounds(W(x, y), new Vector3(tile + 2 * foot.x, 1, tile + 2 * foot.y));
                    if (obstacle.IntersectRay(ray, out float hit) && hit <= distance - reach) return false;
                }
            return true;
        }

        bool Gather(IslandThing r)
        {
            if (!CanReachGather(r)) { Session.Say("这里够不到，换个能靠近的位置"); return false; }
            var res = Crafting.GatherAt(S, r.id, r.type);
            var g = Session;
            if (!res.ok) { g.Say(res.reason switch { "need-tool" => $"要{GameData.Item(res.tool).name}才行", "full" => "背包满了", _ => "已经没有了" }); return false; }
            // docs/28 #3: no "得到…" toast any more; the items drop out and show in the pickup feed when they reach the hero
            foreach (var kv in res.gains) g.Gained(kv.Key, W(r.tx, r.ty), kv.Value);
            Island = IslandGen.ApplyChanges(Island, S.expedition.changes); Remove(r.id); RefreshBlocking();
            return true;
        }

        bool OpenChest(IslandThing c)
        {
            var g = Session;
            if (S.expedition.changes.chests.Contains(c.id)) { g.Say("已经打开过了"); return false; }
            // The economy transaction runs in Act's call stack, not an animation event or an Update callback.
            var r = Camp.OpenChest(S, c.id, c.bonus);
            if (!r.ok) { g.Say(r.reason == "full" ? "背包满了，先腾个空位再开" : "已经打开过了"); return false; }
            var changes = S.expedition.changes;
            if (!changes.chests.Contains(c.id)) changes.chests.Add(c.id);
            Island = IslandGen.ApplyChanges(Island, changes);
            RefreshBlocking(); g.Save();
            if (things.TryGetValue(c.id, out var go) && go)
                (go.GetComponent<ChestProp>() ?? go.AddComponent<ChestProp>()).Open(Player ? Player.position : W(c.tx, c.ty));
            g.Say("宝箱里有：" + string.Join("、", r.loot.items.Select(kv => $"{GameData.Item(kv.Key).name} ×{kv.Value}")) + $"，四叶草 +{r.loot.clover}");
            foreach (var kv in r.loot.items) g.Gained(kv.Key, W(c.tx, c.ty), kv.Value);
            return true;
        }

        List<PetInstance> WildGroup(WildPet w) => Rules.Battle.MakeWildGroup(w.species, w.level, Island.seed,
            int.Parse(w.id.Substring(1)), S.day, GameData.Pets.Select(x => x.id).ToList());
        // Audit #14: Destroy is deferred; capture and encounter must both see a removed pet as inactive immediately.
        bool ActivePet(WildPet w) => w && w.isActiveAndEnabled && wild.Contains(w) && !S.expedition.changes.pets.Contains(w.id);
        public bool Encounter(WildPet w, bool ambush) => ActivePet(w) && Session.StartBattle(WildGroup(w), w.id, ambush);
        void RemovePet(WildPet w)
        {
            w.enabled = false; wild.Remove(w); Destroy(w.gameObject);
            Island = IslandGen.ApplyChanges(Island, S.expedition.changes);
        }
        public override void OnBattleEnded(string wildId, string result)
        {
            var w = wild.Find(x => x.id == wildId); if (!w) return;
            if (result is "win" or "caught") RemovePet(w);
            else { w.AfterBattle(result); if (result == "lose") Session.Say("伙伴们玩累了，野生宠物跑开了"); }
            RefreshBlocking();
        }
        void ThrowNet(WildPet w)
        {
            if (!ActivePet(w)) return;
            var g = Session; var net = Stealth.PickNet(S.inventory);
            if (net == null) { g.Say("没有捕宠网了，在「制作」里用草编一张"); return; }
            var look = w.StealthTo(Player.position); var inst = WildGroup(w)[0];
            var r = Rules.Battle.FieldCatch(S, inst, net, look.stealth, Random.value, w.id);
            if (!r.ok) return;
            var m = Player.GetComponent<Player.PlayerMover>();
            if (m)
            {
                m.FaceTowards(w.transform.position);
                thrownAt = m.PlayAction("net_throw", 0, 1.5f, r.caught ? "cheer" : null, .3f, 1.8f, "tool_net") ? w : null;
            }
            string name = GameData.Species(w.species).name;
            if (r.caught)
            {
                var c = r.summary.caught;
                g.Say($"抓到了{name}！" + (c.joined ? "它加入了队伍" : "它去家园等你了") + (c.duplicate ? "（重复的可在伙伴页转结晶）" : ""));
                RemovePet(w); RefreshBlocking(); g.Save();
            }
            else { g.Say($"{name}挣脱了网！（成功率 {Mathf.RoundToInt((float)r.rate * 100)}%）"); w.Noticed(); }
        }

        public void PlaceCampfireNear()
        {
            var g = Session; var p = Player.position;
            int px = Mathf.FloorToInt(p.x), py = Mathf.FloorToInt(-p.z);
            var f = Player.GetComponent<Player.PlayerMover>()?.Facing ?? Vector3.forward;
            var tries = new[] { (Mathf.RoundToInt(f.x), Mathf.RoundToInt(-f.z)), (1,0), (-1,0), (0,1), (0,-1),
                (1,1), (-1,1), (1,-1), (-1,-1), (2,0), (-2,0), (0,2), (0,-2) };
            foreach (var (dx, dy) in tries)
            {
                if (dx == 0 && dy == 0) continue;
                int x = px + dx, y = py + dy; var c = W(x, y);
                // Audit #18: a shark makes water walkable for the party, but a campfire still needs dry land.
                if (landingPath.Contains((x, y)) || !walk.IsFree(x, y) || Island.water[y][x] || (Mathf.Abs(p.x - c.x) < .75f && Mathf.Abs(p.z - c.z) < .67f)) continue;
                var r = Camp.PlaceCampfire(S, x, y);
                if (!r.ok) { g.Say("这里放不下营火"); return; }
                // 12-08 (QP, GPT round 8 #8: the toast said "go close and press Interact" while the fire's panel, often opened
                // right away, already offers 添一根柴): it names the fire's need, not a control 建议
                AddFireView(r.fire); g.Save(); g.Say("营火生好啦！能烧 2 小时，柴快烧完时记得添"); return;
            }
            g.Say("附近没有空地放营火");
        }
        void AddFireView(Campfire f)
        {
            var go = ModelLibrary.Place("campfire", props, W(f.tx, f.ty), .9f, false, 0);
            var l = new GameObject("fire light").AddComponent<Light>(); l.transform.SetParent(go.transform, false);
            l.transform.position = W(f.tx, f.ty) + Vector3.up * .8f; l.type = LightType.Point; l.color = new Color(1, .66f, .35f);
            l.range = (float)Night.LightCampfire * 1.6f; l.intensity = 2.2f; l.shadows = LightShadows.None; fireViews[f.id] = (go, l);
            var b = ModelLibrary.Bounds(go); var fx = new GameObject("fire").AddComponent<FxEmitter>();
            fx.transform.SetParent(go.transform, true); fx.transform.position = new Vector3(b.center.x, b.min.y + .22f * b.size.y, b.center.z);
            fx.kind = "fire"; fx.size = .55f * b.size.y; fx.addLight = false; walk.Block(f.tx, f.ty);
            // 12-12 (QT, precision round): Read the new blocker after the camp has already been placed.
            if (grass) grass.RefreshDetails();
        }
        public void AddWood(string fireId)
        {
            var r = Camp.AddWood(S, fireId);
            if (!r.ok) { Session.Say("到树林采一根木材，就能给营火添柴"); return; }
            var f = Camp.Fires(S).Find(x => x.id == fireId); int wood = Camp.WoodToDawn(S, f);
            Session.Say($"添了一根柴：还能烧 {r.left / 60} 小时 {r.left % 60} 分" + (wood > 0 ? $"，撑到天亮还差 {wood} 根柴" : "，够烧到天亮了"));
            Session.Save(); Session.AfterAction();
        }
        public void CampSleep(string fireId)
        {
            var r = Camp.CanCampSleep(S, fireId);
            if (!r.ok) { Session.Say(r.reason == "no-tent" ? "在家园工作台做一顶帐篷" : $"往营火再添 {r.wood} 根木材"); return; }
            Guide.Bump(S, "campSleeps"); Session.EndDay(true);
        }
        void RefreshLostBag()
        {
            if (lostBagView) Destroy(lostBagView);
            var lb = S.expedition?.lostBag;
            if (lb != null) lostBagView = Placeholder.Sack(props, new Vector3((float)lb.x / 48, 0, -(float)lb.y / 48));
        }

        readonly List<(Night.Monster m, GameObject go)> monsters = new List<(Night.Monster, GameObject)>();
        readonly List<(Vector3 at, float landAt, ExpeditionRing ring)> warnings = new List<(Vector3, float, ExpeditionRing)>(Night.MonsterMax);
        readonly Stack<ExpeditionRing> spareRings = new Stack<ExpeditionRing>(Night.MonsterMax);
        readonly List<(GameObject view, int tile)> wicks = new List<(GameObject, int)>();
        bool wickBagFull;
        int? lastSpawn; int wicksNight = -1;
        bool dispelPending; int dispelled;
        float nightMs;

        ExpeditionRing MistAt(Vector3 at)
        {
            if (spareRings.Count == 0) return Placeholder.Warning(transform, at, (float)Night.WarnRadius / GameSession.PxPerMeter).GetComponent<ExpeditionRing>();
            var ring = spareRings.Pop(); ring.transform.position = at;
            ring.Show(1); ring.gameObject.SetActive(true); return ring;
        }
        void RetireMist(ExpeditionRing ring) { ring.gameObject.SetActive(false); spareRings.Push(ring); }

        void Dispel(GameObject go)
        {
            // audit #13: one wind-up owns one hit, even when the interaction button is tapped repeatedly.
            if (dispelPending || !go || Session.Clock.Paused) return;
            dispelPending = true;
            Player.GetComponent<Player.PlayerMover>()?.FaceTowards(go.transform.position);
            Session.HeroAction("axe_chop", .3f, .85f); StartCoroutine(DispelHit(go));
        }
        System.Collections.IEnumerator DispelHit(GameObject go)
        {
            yield return new WaitForSeconds(.32f);
            dispelPending = false;
            int i = monsters.FindIndex(x => x.go == go); if (i < 0 || !go || Session.Clock.Paused) yield break;
            var m = monsters[i].m; var p = Player.position; var at = go.transform.position;
            var direction = new Vector3(at.x - p.x, 0, at.z - p.z);
            var facing = Player.GetComponent<Player.PlayerMover>()?.Facing ?? Player.forward;
            if (direction.sqrMagnitude >= DispelRange * DispelRange || Vector3.Dot(facing, direction) < 0) yield break;
            m.hp--;
            var away = new Vector2(at.x - p.x, p.z - at.z); away = away.sqrMagnitude > .0001f ? away.normalized : Vector2.right;
            m.x += away.x * Night.DispelKnockPx; m.y += away.y * Night.DispelKnockPx;
            m.nextAttack = nightMs + Night.AttackEveryMs; monsters[i] = (m, go);
            Impact.Puff(at, "crystal", .25f); Lingmu.Player.OrbitCamera.Kick(.03f); UI.GameAudio.Play("hit");
            if (m.hp <= 0)
            {
                var loot = Night.DispelReward(S, ++dispelled);
                string got = loot.item != null ? $"{GameData.Item(loot.item).name} +1" : $"四叶草 +{loot.clover}";
                FloatText.Show(at + Vector3.up * .7f, "雾散了 · " + got, PropFx.Gold, 3.8f); Impact.Puff(at, "crystal", .6f);
                UI.GameAudio.Play("sparkle"); monsters.RemoveAt(i); Destroy(go); Session.Say($"雾怪散开了，留下了{got}"); yield break;
            }
            FloatText.Show(at + Vector3.up * .7f, $"驱散 {Night.MonsterHp - m.hp}/{Night.MonsterHp}", PropFx.Gold, 2.8f);
            for (float t = 0; t < .22f && go; t += Time.deltaTime) { go.transform.localScale = Vector3.one * (1 + .3f * (1 - t / .22f)); yield return null; }
            if (go) go.transform.localScale = Vector3.one;
        }
        List<NightLight> Lights()
        {
            var fs = Camp.Burning(S).Select(f => ((double)Px(W(f.tx, f.ty).x), (double)Px(-W(f.tx, f.ty).z)));
            return Night.Lights(S, Px(Player.position.x), Px(-Player.position.z), fs);
        }

        public bool IsCharted(Vector3 at)
        {
            var tile = IslandWalkMap.TileAt(at);
            return In(tile.x, tile.y) && ChartBit(tile.y * Island.cols + tile.x);
        }
        bool ChartBit(int i) => (S.expedition.chartedCells[i >> 3] & (1 << (i & 7))) != 0;

        bool InLandingView(Vector3 at)
        {
            var p = landingCamera.WorldToViewportPoint(at + Vector3.up * .32f);
            // 建议：距画面边缘留 8%，避免第一眼只见半只。
            return p.z > landingCamera.nearClipPlane && p.x > .08f && p.x < .92f && p.y > .08f && p.y < .92f;
        }

        void LandingWildlife()
        {
            landingCamera = Camera.main;
            if (!landingCamera) return;
            showLandingWildlife = false;
            var landing = Player.position;
            GameplayFx.Dust(landing, Vector3.zero, landing: true);   // 12-12 (QT, F5 wiring): the first step off the boat
            var orbit = landingCamera.GetComponent<Player.OrbitCamera>();
            // 12-05 review: only a real encounter near the landing plays the idle. A scenery-only stand-in could not be met
            // or caught, could look like the player's own fox and cost a whole pet mesh; spawns are rule-side, so none moves.
            foreach (var pet in wild)
                if (pet && pet.GroundDistanceSquared(landing) <= WildPet.RingRange * WildPet.RingRange &&
                    InLandingView(pet.transform.position) && (!orbit || !orbit.HidesAnchor(pet.transform.position + Vector3.up * .32f)) &&
                    pet.TryLandingIdle()) return;
        }

        void LateUpdate()
        {
            if (!Session || !Player || Session.Battle != null || Session.Clock.Paused || S.player.area != Id) return;
            // The orbit camera has framed the actual arrival position after the first scene frame.
            if (showLandingWildlife && hasChartPosition) LandingWildlife();
            var p = Player.position;
            var xy = new Vector2(p.x, -p.z);
            if (hasChartPosition && xy.Equals(lastChartPosition)) return;
            bool arrival = !hasChartPosition;
            // Cover the segment between movement samples, including its ends. A scene restore or a large warp
            // reveals only the destination, so a discontinuity cannot draw a trail across unseen ground.
            var from = !arrival && (xy - lastChartPosition).sqrMagnitude <= ChartRadius * ChartRadius ? lastChartPosition : xy;
            var segment = xy - from;
            float lengthSq = segment.sqrMagnitude;
            lastChartPosition = xy; hasChartPosition = true;
            float tile = HomeIslandLayout.TileSize;
            int left = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(from.x, xy.x) - ChartRadius) / tile));
            int right = Mathf.Min(Island.cols - 1, Mathf.FloorToInt((Mathf.Max(from.x, xy.x) + ChartRadius) / tile));
            int top = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(from.y, xy.y) - ChartRadius) / tile));
            int bottom = Mathf.Min(Island.rows - 1, Mathf.FloorToInt((Mathf.Max(from.y, xy.y) + ChartRadius) / tile));
            bool changed = false;
            for (int y = top; y <= bottom; y++)
                for (int x = left; x <= right; x++)
                {
                    int i = y * Island.cols + x;
                    if (ChartBit(i)) continue;
                    var delta = new Vector2((x + .5f) * tile, (y + .5f) * tile) - from;
                    float t = lengthSq > 0 ? Mathf.Clamp01(Vector2.Dot(delta, segment) / lengthSq) : 0;
                    if ((delta - t * segment).sqrMagnitude > ChartRadius * ChartRadius) continue;
                    S.expedition.chartedCells[i >> 3] |= (byte)(1 << (i & 7));
                    chartFade[i] = float.PositiveInfinity; changed = true;
                }
            if (!changed) return;
            ChartRevision++;
            if (Time.unscaledTime >= nextChime)
            {
                UI.GameAudio.Play("chime", .28f, 0); // 建议：28% 音量，固定音高
                nextChime = Time.unscaledTime + ChimeInterval;
            }
        }

        // Show fresh discoveries on the next opening. Reloaded cells are already clear; zooming never restarts a fade.
        public bool SampleMapClouds(byte[] opacity, float now)
        {
            const float duration = .55f; // 建议：云边在 0.55 秒内淡去，开着地图暂停游戏时也能看到
            bool fading = false;
            for (int i = 0; i < chartFade.Length; i++)
            {
                if (!ChartBit(i)) { opacity[i] = byte.MaxValue; continue; }
                if (float.IsPositiveInfinity(chartFade[i])) chartFade[i] = now + duration;
                float left = Mathf.Clamp01((chartFade[i] - now) / duration);
                opacity[i] = (byte)Mathf.RoundToInt(byte.MaxValue * left);
                fading |= left > 0;
            }
            return fading;
        }
        void Update()
        {
            if (!Session || !Player) return;
            float pr = (float)Night.PlayerLightTiles(S); bool dark = GameTime.TintAt(S.clock).dark > .05;
            playerLight.enabled = pr > 0 && dark; playerLight.transform.position = Player.position + Vector3.up * 1.78f;
            playerLight.range = pr * 1.85f; playerLight.intensity = 1.65f;
            StoneKit.NightGlow((float)GameTime.TintAt(S.clock).dark);
            foreach (var f in Camp.Fires(S)) if (fireViews.TryGetValue(f.id, out var v)) v.light.enabled = Camp.FireLeft(S, f) > 0;
            if (Explore.CanWade(S) != wading) RefreshBlocking();
            UpdateNight();
        }
        void UpdateNight()
        {
            var g = Session; bool foggy = Night.IsFoggy(S.clock);
            if (mist) mist.amount = Mathf.MoveTowards(mist.amount, foggy ? 1 : 0, Time.deltaTime * .5f);
            RenderSettings.fogEndDistance = Mathf.Lerp(RenderSettings.fogEndDistance, foggy ? 26 : 170, Time.deltaTime);
            RenderSettings.fogStartDistance = Mathf.Lerp(RenderSettings.fogStartDistance, foggy ? 6 : 45, Time.deltaTime);
            if (!foggy)
            {
                if (monsters.Count > 0 || warnings.Count > 0 || wicks.Count > 0) Dissolve();
                lastSpawn = null; return;
            }
            if (g.Clock.Paused) return;
            // audit #19: warning duration and attack cooldown advance only during active exploration.
            nightMs += Time.deltaTime * 1000;
            UpdateWicks(); var ls = Lights(); var p = Player.position;
            double px = Px(p.x), py = Px(-p.z);
            System.Func<double, double, bool> canStand = (x, y) => walk.IsLand((int)System.Math.Floor(x / 48), (int)System.Math.Floor(y / 48));
            if (Night.ShouldSpawn(S.clock, lastSpawn, monsters.Count))
            {
                lastSpawn = S.clock; var at = Night.PickSpawn(() => Random.value, px, py, ls, canStand);
                if (at != null)
                {
                    var m = new Night.Monster { x = at.Value.x, y = at.Value.y, nextAttack = nightMs + 2000 };
                    monsters.Add((m, Placeholder.FogMonster(transform)));
                    // 12-12 (QT, precision round): Clear the chosen spawn tile for the night, never influence the spawn roll.
                    if (grass && grass.temporaryClear.Add(((int)(m.x / Night.TilePx), (int)(m.y / Night.TilePx)))) grass.RefreshDetails();
                }
            }
            float dt = Mathf.Min(Time.deltaTime, .05f), now = nightMs;
            for (int i = 0; i < monsters.Count; i++)
            {
                var (m, go) = monsters[i]; var n = Night.MonsterStep(m, px, py, ls, dt, canStand); n.nextAttack = m.nextAttack;
                if (Night.CanAttack(n, px, py, ls, now))
                {
                    n.nextAttack = now + Night.AttackEveryMs; var at = new Vector3(p.x, ExpeditionRing.GroundLift, p.z);
                    warnings.Add((at, now + Night.WarnMs, MistAt(at)));
                }
                monsters[i] = (n, go);
                go.transform.position = new Vector3((float)n.x / 48, .9f + Mathf.Sin(Time.time * 3 + i) * .12f, -(float)n.y / 48);
                go.transform.LookAt(new Vector3(p.x, go.transform.position.y, p.z));
            }
            for (int i = warnings.Count - 1; i >= 0; i--)
            {
                var (at, landAt, ring) = warnings[i]; ring.Show(1, Mathf.Clamp01(1 - (landAt - now) / Night.WarnMs));
                if (now < landAt) continue;
                RetireMist(ring); warnings.RemoveAt(i);
                if (!Night.WarningHits(Px(at.x), Px(-at.z), Night.WarnRadius, px, py)) continue;
                var ev = Survival.ApplyDamage(S.player, Night.Damage, "expedition"); g.HeroAction("hit_to_body_01", 0, .9f);
                FloatText.Show(p + Vector3.up * 1.6f, $"-{Night.Damage}", new Color(1, .42f, .36f)); Lingmu.Player.OrbitCamera.Kick(.07f);
                var push = new Vector3(p.x - at.x, 0, p.z - at.z); if (push.sqrMagnitude < .01f) push = -Player.forward;
                var pushed = p + push.normalized * .6f; if (Walkable(pushed)) Player.position = pushed;
                g.HurtFlash(); g.Say($"雾气拂过 · 生命 −{Night.Damage}"); g.AfterAction();
                if (ev.Contains("faint")) { g.Faint(); return; }
            }
        }
        void InventoryChanged()
        {
            netDirty = true;
            if (wickBagFull && (S.inventory.Exists(it => it.id == "item_foxwick") || S.inventory.Count < Crafting.BagSlots(S))) wickBagFull = false;
        }

        void UpdateWicks()
        {
            if (wicksNight != S.day)
            {
                wicksNight = S.day;
                var tiles = Night.WickTiles(S, Island, (x, y) => walk.IsFree(x, y) && Vector3.Distance(W(x, y), Player.position) >= 4);
                // 12-12 (QT, precision round): Respect the already rolled pickup cells, including restored wicks.
                if (grass)
                {
                    foreach (int tile in tiles) grass.temporaryClear.Add((tile % Island.cols, tile / Island.cols));
                    grass.RefreshDetails();
                }
                foreach (int tile in tiles)
                    wicks.Add((Placeholder.Wick(transform, W(tile % Island.cols, tile / Island.cols)), tile));
            }
            bool nearWick = false;
            for (int i = wicks.Count - 1; i >= 0; i--)
            {
                var (wk, tile) = wicks[i]; var p = wk.transform.position; p.y = .6f + Mathf.Sin(Time.time * 2 + i) * .1f; wk.transform.position = p;
                if (Px(D(p, Player.position)) > 34) continue;
                nearWick = true;
                // Audit #21: retry only after leaving pickup range or an inventory/party change makes room.
                if (wickBagFull) continue;
                if (!Night.PickUpWick(S, tile, Crafting.BagSlots(S)))
                {
                    wickBagFull = true; Session.Say("背包满了，捡不了狐火灯芯"); continue;
                }
                Session.Gained("item_foxwick", p); Destroy(wk); wicks.RemoveAt(i);
                int held = Inventory.CountOf(S.inventory, "item_foxwick");
                bool tower = S.world?.lighthouseLit != true;
                bool wish = Town.QuestState(S, "lumi_wish") == "active";
                string target = tower && wish ? "灯塔和委托各需 3 枚" : tower ? "点灯需 3 枚" : wish ? "委托需 3 枚" : "已收进背包";
                Session.Say($"灯芯 ×{held} · {target}"); Session.AfterAction();
            }
            if (!nearWick) wickBagFull = false;
        }
        void Dissolve()
        {
            foreach (var (_, go) in monsters) World.FogSmoke.Retire(go);
            foreach (var (_, _, ring) in warnings) RetireMist(ring);
            foreach (var w in wicks) Destroy(w.view);
            wickBagFull = false;
            monsters.Clear(); warnings.Clear(); wicks.Clear();
            // 12-12 (QT, precision round): Reveal the same pockets when the night objects leave.
            if (grass) { grass.temporaryClear.Clear(); grass.RefreshDetails(); }
        }
        public override void OnDayEnded() { Dissolve(); lastSpawn = null; }
    }
}
