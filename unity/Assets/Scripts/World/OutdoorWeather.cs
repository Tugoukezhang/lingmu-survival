using System.Collections.Generic;
using Lingmu.Game;
using Lingmu.Rules;
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    [DefaultExecutionOrder(250)] // after the gameplay camera and the HUD have positioned their existing effects
    public sealed class OutdoorWeather : MonoBehaviour
    {
        GameSession session;
        Camera eye;
        IslandTerrain terrain;
        IslandShape shape;
        OutdoorFixture pier;
        ParticleSystem rings;
        // 12-12 (QS, review round 10): Cache the runtime pond material and existing waterline markers once.
        static readonly int Contact = Shader.PropertyToID("_Contact");
        readonly List<Transform> pads = new List<Transform>();
        Material pond;
        int padIndex;
        Vector4 contact;
        Vector3 lastStep;
        float contactStart, nextStep, nextPad;
        MeshRenderer pathFilm;
        Mesh pathMesh;
        Material filmMaterial;
        float wetness, lamplight, nextSplash, nextLeaves, nextBubble;
        float leafWet = -1, leafNight = -1;
        readonly System.Random drops = new System.Random(717);
        readonly List<(Vector2 a, Vector2 b, float w)> paths = new List<(Vector2, Vector2, float)>();
        readonly List<MeshRenderer> crowns = new List<MeshRenderer>();
        readonly Dictionary<Material, Material> wetStone = new Dictionary<Material, Material>();
        readonly Dictionary<Material, LeafPalette> leaves = new Dictionary<Material, LeafPalette>();
        readonly List<LeafPalette> palettes = new List<LeafPalette>();
        SpriteRenderer actionRing;
        Color ordinaryRing;
        Vector3 lastRing;
        bool ringWasActive, atFire, pathChecked;

        void Start()
        {
            session = GetComponent<GameSession>(); eye = Camera.main;
            terrain = FindAnyObjectByType<IslandTerrain>();
            if (session.Area is HomeArea home)
            {
                var dock = GameObject.Find("Props/C13_dock");
                if (dock) pier = OutdoorFixture.Attach(dock, OutdoorFixture.Surface.Dock);
                shape = IslandShape.Home(home.Layout);
            }
            else if (session.Area is ExpeditionArea && terrain)
            {
                shape = terrain.shape;
                // 12-12 (QS, review round 10): IslandTerrain already owns a per-island clone of Water.
                pond = terrain.transform.Find("Water")?.GetComponent<MeshRenderer>()?.sharedMaterial;
                var dock = GameObject.Find("Props/dock");
                if (dock) pier = dock.GetComponentInChildren<OutdoorFixture>();
            }
            if (shape != null) paths.AddRange(shape.PathSegments());
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (r.gameObject.scene != gameObject.scene) continue;
                // 12-12 (QS, review round 10): Only submerged crystals have a foam skirt.
                if (pond && (r.name == "lily pad" || r.name == "crystal contact foam")) pads.Add(r.transform);
                if (r.name == "crown") crowns.Add(r);
                if (shape != null && (r.name == "Stepping stones" || r.name.EndsWith("stepping stone") ||
                    r.name.StartsWith("cedar plank") || r.name == "plank" || (r.sharedMaterial && r.sharedMaterial.name is "Stone" or
                    // 12-05 (R3): the baked trim stones (farm edging, lot stones, bridge stones) too, so no stone turns navy at dusk
                    "Warm river stone" or "River slate" or "Islet moss" or "Dressed sandstone")))
                {
                    var source = r.sharedMaterial;
                    if (!source) continue;
                    if (!wetStone.TryGetValue(source, out var painted))
                        wetStone[source] = painted = OutdoorFixture.Painted(source, OutdoorFixture.Surface.Stone, default);
                    if (painted) r.sharedMaterial = painted;
                }
                PaintedTimber.ApplyTo(r);   // 12-08 (QO): flat timber colours get a painted grain
            }
            // 12-12 (QS, review round 10): The expedition owns this runtime mesh. Leave the town disc untouched.
            if (pond) BakePond(terrain.transform.Find("Water").GetComponent<MeshFilter>().sharedMesh);
            var props = GameObject.Find("Props");
            if (props) foreach (Transform prop in props.transform)
                if (prop.name is "C01_bld_cottage" or "C02_bld_shop_granny" or "C03_bld_workshop" or "C04_bld_lab")
                    OutdoorFixture.Attach(prop.gameObject, OutdoorFixture.Surface.Windows);
            nextBubble = Time.time + 8;
        }

        internal void SetLight(float wet, float lamps) { wetness = wet; lamplight = lamps; }

        internal void BindSplashes(ParticleSystem rain)
        {
            if (rings) return;
            var t = rain.transform.Find("rain splashes");
            if (!t || !t.TryGetComponent(out rings)) return;
            // Reuse the authored ring stamp and its fade. Place each impact on a receiver.
            var emission = rings.emission; emission.rateOverTime = 0;
            var area = rings.shape; area.enabled = false;
            var main = rings.main; main.maxParticles = 8;
            rings.Clear();
        }

        internal bool OnDeck(Vector3 p, out float y)
        {
            var deck = pier ? pier.Deck : default;
            y = pier ? pier.DeckHeight(p.z) : 0;
            return deck.size.z > 0 && Mathf.Abs(p.x - deck.center.x) < deck.extents.x &&
                Mathf.Abs(p.z - deck.center.z) < deck.extents.z;
        }

        static float AxisDistanceSq(Vector2 p, Vector2 a, Vector2 b)
        {
            var d = b - a;
            return (p - a - d * Mathf.Clamp01(Vector2.Dot(p-a, d) / Mathf.Max(.0001f, d.sqrMagnitude))).sqrMagnitude;
        }

        // Only tiles touching a path get a quad. The same splat texture that paints the path cuts its wet edge.
        void MakePathFilm()
        {
            pathChecked = true;
            var top = terrain.transform.Find("Top")?.GetComponent<MeshRenderer>();
            var shader = Resources.Load<Shader>("Shaders/OutdoorGround");
            if (!top || !shader || !top.sharedMaterial.HasProperty("_SplatMap")) return;
            var tiles = new HashSet<Vector2Int>();
            foreach (var (a, b, w) in paths)
            {
                float reach = w * .5f + 1.15f;
                for (int z = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y,b.y)-reach)); z < Mathf.Min(shape.rows, Mathf.Max(a.y,b.y)+reach); z++)
                    for (int x = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x,b.x)-reach)); x < Mathf.Min(shape.cols, Mathf.Max(a.x,b.x)+reach); x++)
                        if (shape.land(x,z) && AxisDistanceSq(new Vector2(x+.5f,z+.5f),a,b) <= reach*reach)
                            tiles.Add(new Vector2Int(x,z));
            }
            var vertices = new List<Vector3>(); var uv = new List<Vector2>(); var indices = new List<int>();
            void Corner(int x, int z)
            {
                vertices.Add(new Vector3(x, terrain.SurfaceHeightAt(x,z) + .004f, -z));
                uv.Add(new Vector2(x/(float)shape.cols, 1-z/(float)shape.rows));
            }
            foreach (var tile in tiles)
            {
                int k = vertices.Count, x = tile.x, z = tile.y;
                Corner(x,z); Corner(x+1,z); Corner(x,z+1); Corner(x+1,z+1);
                indices.Add(k); indices.Add(k+1); indices.Add(k+2);
                indices.Add(k+1); indices.Add(k+3); indices.Add(k+2);
            }
            pathMesh = new Mesh { name = "wet path tiles" };
            pathMesh.SetVertices(vertices); pathMesh.SetUVs(0,uv); pathMesh.SetTriangles(indices,0); pathMesh.RecalculateBounds();
            pathMesh.UploadMeshData(true);
            var go = new GameObject("wet dirt path"); go.transform.SetParent(terrain.transform,false);
            go.AddComponent<MeshFilter>().sharedMesh = pathMesh;
            filmMaterial = new Material(shader); filmMaterial.SetTexture("_SplatMap",top.sharedMaterial.GetTexture("_SplatMap"));
            pathFilm = go.AddComponent<MeshRenderer>(); pathFilm.sharedMaterial = filmMaterial;
            pathFilm.shadowCastingMode = ShadowCastingMode.Off; pathFilm.receiveShadows = false;
        }

        // 12-12 (QS, review round 10): Red measures tile coverage, which saturates well before the centre.
        // Measure the two bank crossings on each axis once, interpolating across the .28 waterline. 建议
        float PondSpan(Vector2 p, Vector2 axis, float depth)
        {
            const float shore = .28f, step = .5f;
            float Reach(Vector2 direction)
            {
                float previous = depth;
                for (float run = step; run <= Mathf.Max(terrain.Cols, terrain.Rows); run += step)
                {
                    var q = p + direction * run;
                    float next = terrain.WaterDepthAt(q.x, q.y);
                    if (next <= shore) return run - step * Mathf.InverseLerp(next, previous, shore);
                    previous = next;
                }
                return 0;
            }
            float a = Reach(axis), b = Reach(-axis);
            float offset = (a - b) / Mathf.Max(.001f, a + b);
            return 1 - offset * offset;
        }

        // 12-12 (QS, review round 10): Green stores the inward fraction (zero reserved for the fountain).
        // Blue stores squared distance minus squared rim radius, biased to fit both sides in a byte. 建议
        void BakePond(Mesh mesh)
        {
            var lilies = new List<(Vector3 centre, float radiusSq)>();
            foreach (var pad in pads)
                if (pad.name == "lily pad" && pad.gameObject.activeInHierarchy)
                {
                    float radius = .56f * pad.lossyScale.x;
                    lilies.Add((pad.position, radius * radius));
                }
            var vertices = mesh.vertices;
            var ink = mesh.colors32;
            for (int i = 0; i < vertices.Length; i++)
            {
                var v = vertices[i];
                var p = new Vector2(v.x, -v.z);
                float depth = ink[i].r / 255f;
                float span = depth <= .28f ? 0 : PondSpan(p, Vector2.right, depth) * PondSpan(p, Vector2.up, depth);
                ink[i].g = (byte)(1 + 254 * (1 - Mathf.Sqrt(1 - span)));
                var world = terrain.transform.TransformPoint(v);
                // 12-12 (QS, review round 10): Share one contact edge where groups of leaves touch. 建议
                float nearest = .6f;
                foreach (var (centre, radiusSq) in lilies)
                    nearest = Mathf.Min(nearest, (world - centre).sqrMagnitude - radiusSq);
                ink[i].b = (byte)Mathf.RoundToInt(255 * Mathf.Clamp01(.4f + nearest));
            }
            mesh.colors32 = ink;
        }

        // 12-12 (QS, review round 10): A cast or step can interrupt an idle ripple. Freeze the centre at
        // impact and send normalised age, avoiding a dependency on the shader's clock origin. 建议
        internal void PondSplash(Vector3 p, float radius)
        {
            contact = new Vector4(p.x, p.z, 0, radius);
            contactStart = Time.time;
        }

        // 12-12 (QS, review round 10): Reuse the pond pass for one short wake. Alternate visible pads and
        // submerged crystal skirts when the player is not moving through water. 建议
        void PondRipples()
        {
            if (session.player && session.Battle == null && Time.time >= nextStep)
            {
                var p = session.player.position;
                if ((p - lastStep).sqrMagnitude > .16f && terrain.WaterDepthAt(p.x,-p.z) > .30f &&
                    terrain.SurfaceHeightAt(p.x,-p.z) < IslandTerrain.PondY)
                {
                    PondSplash(p, .10f);
                    lastStep = p; nextStep = Time.time + .64f;
                }
            }
            if (contact.w <= 0 && Time.time >= nextPad)
            {
                nextPad = Time.time + 1.45f;
                for (int i = 0; i < pads.Count; i++)
                {
                    var pad = pads[padIndex];
                    padIndex = (padIndex + 1) % pads.Count;
                    if (!pad || !pad.gameObject.activeInHierarchy) continue;
                    var view = eye.WorldToViewportPoint(pad.position);
                    if (view.z <= 0 || view.x < 0 || view.x > 1 || view.y < 0 || view.y > 1) continue;
                    // 12-12 (QS, review round 10): Start outside the leaves instead of under their opaque centres. 建议
                    PondSplash(pad.position, pad.lossyScale.x * (pad.name == "lily pad" ? .52f : 1.12f));
                    break;
                }
            }
            if (contact.w <= 0) return;
            contact.z = Mathf.Clamp01((Time.time - contactStart) / .86f);
            if (contact.z >= 1) contact = Vector4.zero;
            pond.SetVector(Contact, contact);
        }

        float Range(float a, float b) => Mathf.Lerp(a,b,(float)drops.NextDouble());
        void Splash()
        {
            // RainSplashPlane already tracks the camera ray's intersection with the ground.
            var focus = rings.transform.position;
            var deck = pier ? pier.Deck : default;
            for (int i = 0; i < 5; i++)
            {
                var p = focus + new Vector3(Range(-3,3),0,Range(-2.5f,2.5f));
                if (i == 0 && deck.size.z > 0 && deck.SqrDistance(focus) < 25 && drops.NextDouble() < .65)
                    p = deck.center + new Vector3(Range(-.84f,.84f)*deck.extents.x,0,Range(-.86f,.86f)*deck.extents.z);
                // 12-12 (QS, review round 10): Leave the outer radius on the planks, above the sloping deck. 建议
                float size = Range(.20f,.30f);
                if (OnDeck(p, out float deckY))
                {
                    if (Mathf.Abs(p.x - deck.center.x) + size * .5f > deck.extents.x ||
                        Mathf.Abs(p.z - deck.center.z) + size * .5f > deck.extents.z) continue;
                    p.y = deckY + .023f;
                }
                else
                {
                    int x = Mathf.FloorToInt(p.x), z = Mathf.FloorToInt(-p.z);
                    if (x < 0 || z < 0 || x >= shape.cols || z >= shape.rows || !shape.land(x,z) || terrain.WaterDepthAt(p.x,-p.z) > .03f) continue;
                    bool hard = false;
                    foreach (var (a,b,w) in paths)
                        if (AxisDistanceSq(new Vector2(p.x,-p.z),a,b) < w*w*.23f) { hard = true; break; }
                    if (!hard) continue;
                    // 12-12 (QS, review round 10): Stone tops stand above the underlying path. 建议
                    p.y = terrain.FootHeightAt(p.x,-p.z) + .014f;
                }
                var view = eye.WorldToViewportPoint(p);
                if (view.z <= 0 || view.x < 0 || view.x > 1 || view.y < 0 || view.y > 1) continue;
                // 12-12 (QS, review round 10): Keep small expanding rings legible without lighting up dark wood at night. 建议
                PropFx.Emit(rings,p,Vector3.zero,new Color(.88f,.93f,.96f,.68f - .28f * lamplight),size,Range(.42f,.60f));
                break;
            }
        }

        // Share two palettes per crown material, including the camera's occlusion variant.
        sealed class LeafPalette
        {
            static readonly string[] Names = { "_LitColor","_MidColor","_ShadeColor","_DeepColor" };
            readonly Color[] dry = new Color[4];
            public readonly Material near, far;
            public LeafPalette(Material source)
            {
                near = new Material(source); far = new Material(source);
                for (int i = 0; i < dry.Length; i++) dry[i] = source.GetColor(Names[i]);
            }
            public void Apply(float wet, float lamps)
            {
                float value = (1-.17f*wet)*(1-.57f*lamps);
                for (int i = 0; i < dry.Length; i++)
                {
                    near.SetColor(Names[i],dry[i]*value);
                    far.SetColor(Names[i],Color.Lerp(dry[i],dry[1],.22f)*value);
                }
            }
        }
        void UpdateCrowns()
        {
            if (Mathf.Abs(wetness-leafWet) > .005f || Mathf.Abs(lamplight-leafNight) > .005f)
            {
                leafWet = wetness; leafNight = lamplight;
                foreach (var p in palettes) p.Apply(wetness,lamplight);
            }
            foreach (var r in crowns)
            {
                if (!r || !r.sharedMaterial) continue;
                var source = r.sharedMaterial;
                if (!leaves.TryGetValue(source,out var p))
                {
                    if (!source.HasProperty("_LitColor")) continue;
                    p = new LeafPalette(source); p.Apply(wetness,lamplight); palettes.Add(p);
                    leaves[source] = leaves[p.near] = leaves[p.far] = p;
                }
                float distance = (r.transform.position-eye.transform.position).sqrMagnitude;
                var chosen = distance > (source == p.far ? 13*13 : 15*15) ? p.far : p.near;
                if (source != chosen) r.sharedMaterial = chosen;
            }
        }

        bool FireAt(Vector3 target)
        {
            bool Matches(int x, int y) =>
                (target - HomeIslandLayout.TileToWorld(x, y)).sqrMagnitude < .035f;
            if (session.Area is HomeArea home)
                return Matches(home.Layout.Campfire.x, home.Layout.Campfire.y);
            if (session.Area is ExpeditionArea && session.S.expedition?.fires != null)
                foreach (var fire in session.S.expedition.fires)
                    if (Matches(fire.tx, fire.ty)) return true;
            return false;
        }

        // GameUI builds the ring (and sets its quiet cream tint) in its own Start, which can run after ours: look it up
        // until it exists instead of once.
        float nextRingLookup;
        void FindActionRing()
        {
            if (actionRing || Time.unscaledTime < nextRingLookup) return;
            nextRingLookup = Time.unscaledTime + .5f;
            foreach (var root in gameObject.scene.GetRootGameObjects())
                if (root.name == "action ring") { actionRing = root.GetComponent<SpriteRenderer>(); break; }
            if (actionRing) { ordinaryRing = actionRing.color; ringWasActive = false; }
        }

        void UpdateFireRing()
        {
            FindActionRing();
            if (!actionRing || !session.player) return;
            if (!actionRing.gameObject.activeInHierarchy) { ringWasActive = false; return; }
            var target = actionRing.transform.position;
            if (!ringWasActive || (target-lastRing).sqrMagnitude > .0001f)
            {
                atFire = FireAt(target);
                ringWasActive = true; lastRing = target;
                if (!atFire) { actionRing.color = ordinaryRing; actionRing.forceRenderingOff = false; }
            }
            if (!atFire) return;
            float distance = Vector3.ProjectOnPlane(target-session.player.position,Vector3.up).magnitude;
            // 12-08 (QL): the ring's ordinary alpha went .52 → .74 (honey gold); at the fire it stays as faint as before (~.23)
            var c = ordinaryRing; c.a *= .31f * (1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.83f,1.26f,distance)));
            actionRing.color = c; actionRing.forceRenderingOff = c.a < .005f;
        }

        // 12-12 (QS, review round 10): Place wet surfaces and impacts before the capture coroutine. 建议
        void Update()
        {
            if (!session || !eye || !terrain || shape == null) return;
            if (pond) PondRipples();
            if (wetness > 0 && !pathChecked) MakePathFilm();
            if (pathFilm) pathFilm.enabled = wetness > 0;
            if (rings && rings.gameObject.activeInHierarchy && Time.time >= nextSplash)
            {
                nextSplash = Time.time + .08f; Splash();
            }
        }

        // 12-12 (QS, review round 10): Leave the unrelated camera and pet effects in their original phase.
        void LateUpdate()
        {
            if (!session || !eye) return;
            UpdateFireRing();
            if (Time.time >= nextLeaves) { nextLeaves = Time.time + .35f; UpdateCrowns(); }
            if (!rings || !rings.gameObject.activeInHierarchy || !terrain || shape == null) return;
            if (Time.time >= nextBubble)
            {
                nextBubble = Time.time + 14;
                var actor = session.GetComponent<LeadPetFollower>()?.Actor;
                if (actor && actor.Pet != null && GameData.Species(actor.Pet.species)?.element == "水" &&
                    session.Battle == null && !session.Clock.Paused && actor.transform.Find("mood/text") is Transform mark && !mark.gameObject.activeSelf)
                    actor.Mark("♡",new Color(.63f,.89f,1),1.1f);
            }
        }
        void OnDestroy()
        {
            if (pathMesh) Destroy(pathMesh);
            if (filmMaterial) Destroy(filmMaterial);
            foreach (var m in wetStone.Values) if (m) Destroy(m);
            foreach (var p in palettes) { Destroy(p.near); Destroy(p.far); }
        }
    }
}
