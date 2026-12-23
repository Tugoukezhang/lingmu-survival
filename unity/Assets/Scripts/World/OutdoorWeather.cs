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
        // 12-12 (QT, precision round): Keep the camera's shower and its pooled impacts, with a separate material for lens fade.
        ParticleSystem shower;
        Material rainPaint;
        Vector2 rainWind;
        static readonly int Wind = Shader.PropertyToID("_LingmuWind");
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
        // 12-13 (QU, review round 10): Repaint only when the diffuse swatches actually change. 建议
        float leafWet = -1, leafNight = -1, leafLamps = -1;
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
        // 12-13 (QU, review round 10): Expansion can retire one baked segment while the island remains loaded.
        Transform bakedGate;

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
            // 12-13 (QW, owner feedback): Collect waterline contacts in the existing scene visit, with no extra per-frame searches.
            var waterEdges = pond ? new List<(Vector2 centre, float radiusSq)>() : null;
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (r.gameObject.scene != gameObject.scene) continue;
                // 12-12 (QS, review round 10): Only submerged crystals have a foam skirt.
                if (pond && (r.name == "lily pad" || r.name == "crystal contact foam")) pads.Add(r.transform);
                // 12-13 (QW, owner feedback): Use the individual washed stones, excluding dry siblings and inland rocks. 建议
                if (pond && r.name == "pebble" && r.transform.parent && r.transform.parent.name == "shore stones" && r.gameObject.activeInHierarchy)
                {
                    var b = r.bounds;
                    if (b.min.y <= IslandTerrain.PondY && b.max.y >= IslandTerrain.PondY)
                    {
                        float radius = .86f * Mathf.Min(b.extents.x, b.extents.z);
                        waterEdges.Add((new Vector2(b.center.x, b.center.z), radius * radius));
                    }
                }
                if (r.name == "crown" && r.sharedMaterial && r.sharedMaterial.HasProperty("_LitColor")) crowns.Add(r);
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
            // 12-13 (QW, owner feedback): Share the existing lily distance channel with the wet cobbles.
            if (pond) BakePond(terrain.transform.Find("Water").GetComponent<MeshFilter>().sharedMesh, waterEdges);
            var props = GameObject.Find("Props");
            if (props) foreach (Transform prop in props.transform)
                if (prop.name is "C01_bld_cottage" or "C02_bld_shop_granny" or "C03_bld_workshop" or "C04_bld_lab")
                    OutdoorFixture.Attach(prop.gameObject, OutdoorFixture.Surface.Windows);
            // 12-13 (QU, review round 10): Static ContactShadow components have measured the props by this execution order.
            if (terrain && props && (session.Area is HomeArea or TownArea))
            {
                ContactShadow.BakeGround(terrain, props.transform);
                bakedGate = props.transform.Find("expansion fence/expansion gate");
                if (bakedGate && !bakedGate.gameObject.activeSelf) bakedGate = null;
            }
            nextBubble = Time.time + 8;
        }

        // 12-12 (QT, precision round): The active horizon already blends sky, cloud cover and dusk. Recolour only newly emitted drops. 建议
        internal void SetLight(float wet, float lamps)
        {
            wetness = wet; lamplight = lamps;
            if (!shower) return;
            var tint = Color.Lerp(new Color(.82f, .92f, 1), RenderSettings.fogColor, .52f);
            tint.a = .18f;
            var main = shower.main; main.startColor = tint;
        }

        // 12-12 (QT, precision round): Follow the grass breeze at about ten degrees off vertical, including its calm-weather default. 建议
        void DriftRain()
        {
            var v = Shader.GetGlobalVector(Wind);
            var direction = new Vector2(v.x, v.y);
            if (direction.sqrMagnitude <= .01f) direction = new Vector2(.912f, .41f);
            if (direction == rainWind) return;
            rainWind = direction;
            var drift = direction.normalized * 1.58f;
            var velocity = shower.velocityOverLifetime;
            velocity.x = drift.x; velocity.z = drift.y;
        }

        internal void BindSplashes(ParticleSystem rain)
        {
            // 12-12 (QT, precision round): Scale both stretch terms to a third, preserving fall speed and the original soft stamp. 建议
            if (shower == rain) return;
            shower = rain;
            var dropsView = rain.GetComponent<ParticleSystemRenderer>();
            var showerMain = rain.main; showerMain.startSize = .025f;
            dropsView.lengthScale = 3.67f; dropsView.velocityScale = .0083f;
            rainWind = default; DriftRain();
            SetLight(wetness, lamplight);
            var shader = Resources.Load<Shader>("Shaders/LingmuAmbientFx");
            if (shader && shader.isSupported)
            {
                if (rainPaint) Destroy(rainPaint);
                rainPaint = new Material(shader) { name = "sky rain", mainTexture = dropsView.sharedMaterial.mainTexture };
                rainPaint.EnableKeyword("LINGMU_RAIN");
                dropsView.sharedMaterial = rainPaint;
            }
            var t = rain.transform.Find("rain splashes");
            if (!t || !t.TryGetComponent(out rings)) return;
            // Reuse the authored ring stamp and its fade. Place each impact on a receiver.
            var emission = rings.emission; emission.rateOverTime = 0;
            var area = rings.shape; area.enabled = false;
            // 12-12 (QT, precision round): Bound the wider receiver set without allocating per impact. 建议
            var main = rings.main; main.maxParticles = 10;
            rings.Clear();
        }

        internal bool OnDeck(Vector3 p, out float y)
        {
            var deck = pier ? pier.Deck : default;
            y = pier ? deck.center.y : 0;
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
        // 12-13 (QW, owner feedback): Measure in the surface plane so stone height cannot shift the contact ring.
        void BakePond(Mesh mesh, List<(Vector2 centre, float radiusSq)> waterEdges)
        {
            foreach (var pad in pads)
                if (pad.name == "lily pad" && pad.gameObject.activeInHierarchy)
                {
                    float radius = .56f * pad.lossyScale.x;
                    // 12-13 (QW, owner feedback): Match the stones' world XZ convention.
                    waterEdges.Add((new Vector2(pad.position.x, pad.position.z), radius * radius));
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
                // 12-13 (QW, owner feedback): One union avoids bright double rings between adjacent stones and leaves.
                var at = new Vector2(world.x, world.z);
                foreach (var (centre, radiusSq) in waterEdges)
                    nearest = Mathf.Min(nearest, (at - centre).sqrMagnitude - radiusSq);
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
                // 12-12 (QT, precision round): Keep the expanding ring tiny, clear of plank ends and the shoreline. 建议
                float size = Range(.13f,.22f);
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
                    // 12-12 (QT, precision round): Accept the painted lawn as well as paths and raised stones. Skip unpainted cliff cutouts.
                    if (terrain.GroundAt(p) == null) continue;
                    p.y = terrain.FootHeightAt(p.x,-p.z) + .014f;
                }
                var view = eye.WorldToViewportPoint(p);
                if (view.z <= 0 || view.x < 0 || view.x > 1 || view.y < 0 || view.y > 1) continue;
                // 12-12 (QT, precision round): Let the small edges vanish quickly instead of whitening the grass. 建议
                PropFx.Emit(rings,p,Vector3.zero,new Color(.84f,.92f,.97f,.48f - .20f * lamplight),size,Range(.40f,.48f));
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
            // 12-13 (QU, review round 10): Only planted bushes still read these swatches. Compensate for underside and root shade in linear light. 建议
            public void Apply(float wet, float lamps, float night)
            {
                float value = (1-.17f*wet)*(1-.57f*lamps);
                bool bush = near.HasProperty("_Bush") && near.GetFloat("_Bush") > .5f;
                Color Paint(Color ink)
                {
                    ink *= value;
                    if (!bush || night <= 0) return ink;
                    var c = ink.linear;
                    float y = .2126f * c.r + .7152f * c.g + .0722f * c.b;
                    return (c + new Color(.86f, 1, 1.06f, 0) * Mathf.Max(0, .13f * night - .65f * y)).gamma;
                }
                for (int i = 0; i < dry.Length; i++)
                {
                    near.SetColor(Names[i], Paint(dry[i]));
                    far.SetColor(Names[i], Paint(Color.Lerp(dry[i],dry[1],.22f)));
                }
            }
        }
        void UpdateCrowns()
        {
            // 12-13 (QU, review round 10): Rain lamps must not lift shrubs at noon. Catch direct clock jumps before the shot. 建议
            float night = session.OutdoorNight;
            if (Mathf.Abs(wetness-leafWet) > .005f || Mathf.Abs(night-leafNight) > .005f || Mathf.Abs(lamplight-leafLamps) > .005f)
            {
                leafWet = wetness; leafNight = night; leafLamps = lamplight;
                foreach (var p in palettes) p.Apply(wetness,lamplight,night);
            }
            foreach (var r in crowns)
            {
                if (!r || !r.sharedMaterial) continue;
                var source = r.sharedMaterial;
                if (!leaves.TryGetValue(source,out var p))
                {
                    if (!source.HasProperty("_LitColor")) continue;
                    // 12-13 (QU, review round 10): The first visible frame already uses the current night palette.
                    p = new LeafPalette(source); p.Apply(wetness,lamplight,night); palettes.Add(p);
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
            // 12-13 (QU, review round 10): Town has no rain shape. Finish lighting before that early return and before the screenshot coroutine. 建议
            if (!session || !eye) return;
            if (Time.time >= nextLeaves || Mathf.Abs(session.OutdoorNight - leafNight) > .005f || Mathf.Abs(lamplight - leafLamps) > .005f)
            {
                UpdateCrowns(); nextLeaves = Time.time + .35f;
            }
            if (bakedGate && !bakedGate.gameObject.activeSelf)
            {
                ContactShadow.BakeGround(terrain, bakedGate.parent.parent);
                bakedGate = null;
            }
            if (!terrain || shape == null) return;
            if (pond) PondRipples();
            if (wetness > 0 && !pathChecked) MakePathFilm();
            if (pathFilm) pathFilm.enabled = wetness > 0;
            // 12-12 (QT, precision round): Follow changes in wind while the existing shower is active.
            if (shower && shower.gameObject.activeInHierarchy) DriftRain();
            if (rings && rings.gameObject.activeInHierarchy && Time.time >= nextSplash)
            {
                // 12-12 (QT, precision round): Maintain the impact rate at phone frame times without bursts after a pause. 建议
                nextSplash = Mathf.Max(Time.time, nextSplash + .05f); Splash();
            }
        }

        // 12-12 (QS, review round 10): Leave the unrelated camera and pet effects in their original phase.
        void LateUpdate()
        {
            if (!session || !eye) return;
            // 12-13 (QU, review round 10): Only the original interaction effect stays here.
            UpdateFireRing();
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
            // 12-12 (QT, precision round): The reused stamp belongs to PropFx, only the rain material is ours.
            if (rainPaint) Destroy(rainPaint);
            if (pathMesh) Destroy(pathMesh);
            if (filmMaterial) Destroy(filmMaterial);
            foreach (var m in wetStone.Values) if (m) Destroy(m);
            foreach (var p in palettes) { Destroy(p.near); Destroy(p.far); }
        }
    }
}
