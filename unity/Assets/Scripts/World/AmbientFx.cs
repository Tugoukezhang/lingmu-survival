// 12-12 (QS, review round 10): Bind to a playable island after the scene's own builders. Keep the clock, fuel, AI and encounters read-only.
using System.Collections.Generic;
using Lingmu.Game;
using Lingmu.Rules;
using UnityEngine;
using UnityEngine.SceneManagement;
using Cell = Lingmu.World.AmbientFxPool.Cell;

namespace Lingmu.World
{
    // 12-12 (QT, precision round): Include UI camp placements and weather in the same Update, ahead of screenshot coroutines. 建议
    [DisallowMultipleComponent, DefaultExecutionOrder(260)]
    public sealed class AmbientFx : MonoBehaviour
    {
        const float Tau = 2 * Mathf.PI;
        static readonly int WindId = Shader.PropertyToID("_LingmuWind");
        GameSession session;
        IslandTerrain land;
        IslandWalkMap walk;
        Transform props, flock;
        // 12-13 (QV, review round 11): The shared card batch is the only visible firefly source.
        AmbientFxPool pool;
        GameObject oldDust;
        readonly List<Renderer> hidden = new();
        // 12-12 (QT, precision round): Keep the fuel switch and both legacy emitters so they can be restored together.
        RibbonSmoke smoke;
        // 12-12 (QT, precision round): Lamps and lit fires compete for the same local point light.
        NightLightPools lights;
        readonly List<(FxEmitter fire, Light source, ParticleSystem sparks, ParticleSystem puffs)> fires = new();
        // 12-13 (QV, review round 11): Fireflies use the cached sites directly, with no second swarm buffer.
        readonly List<Vector3> flues = new(), banks = new(), ponds = new(), clouds = new();
        int fireCount, day, seed;
        string weather;
        float time;
        Vector3 focus, wind;
        bool rain, night, dusk;

        // 12-12 (QS, review round 10): Cover direct scene play, normal travel and a disabled domain reload without duplicate drivers.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            SceneManager.sceneLoaded -= Install;
            SceneManager.sceneLoaded += Install;
            Install(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }

        // 12-12 (QS, review round 10): Exclude indoor, title and non-playable preview terrain even when scenes are loaded additively.
        static void Install(Scene scene, LoadSceneMode mode)
        {
            var game = GameSession.I;
            // 12-12 (QT, precision round): Only steam runs indoors. The rest of the island layer stays outside.
            if (!game || game.gameObject.scene != scene) return;
            if (game.Area is HouseArea house) { RibbonSmoke.Tea(house); return; }
            if (game.indoor || !(game.Area is HomeArea or TownArea or ExpeditionArea)) return;
            // 12-12 (QT, precision round): Allocate the action batch at scene load so first contact can be drawn in this frame's Update.
            GameplayFx.Get();
            foreach (var terrain in FindObjectsByType<IslandTerrain>(FindObjectsSortMode.None))
                if (terrain.gameObject.scene == scene && !terrain.TryGetComponent<AmbientFx>(out _))
                {
                    var layer = terrain.gameObject.AddComponent<AmbientFx>();
                    layer.land = terrain; layer.session = game;
                    break;
                }
        }

        // 12-12 (QS, review round 10): Take over only the matching legacy draws, and only once the new texture and shader are present. 建议
        void Setup()
        {
            var atlas = Resources.Load<Texture2D>("Textures/Fx/AmbientFx");
            var shader = Resources.Load<Shader>("Shaders/LingmuAmbientFx");
            if (!land || !session || !atlas || !shader || !shader.isSupported) { enabled = false; return; }
            walk = GetComponent<IslandWalkMap>();
            foreach (var root in gameObject.scene.GetRootGameObjects())
                if (root.name == "Props") { props = root.transform; break; }
            pool = new AmbientFxPool(land, shader, atlas);
            // 12-12 (QT, precision round): Flues and active hearths share a single strip draw.
            smoke = gameObject.AddComponent<RibbonSmoke>();
            smoke.Init(transform, shader, atlas);
            // 12-12 (QT, precision round): Bind once after outdoor fixtures have placed their receivers.
            lights = new NightLightPools(session, land, props, shader, atlas);
            if (props)
            {
                Chimney("C01_bld_cottage", .22f, 1f);
                Chimney("C02_bld_shop_granny", .25f, .97f);
                Chimney("C03_bld_workshop", .30f, .94f);
                // 12-12 (QT, precision round): Include a named lab flue only if the imported roof actually supplies one.
                Chimney("C04_bld_lab", 0, 0);
            }
            FindSites();
            var dust = session.player ? session.player.Find("motes") : null;
            if (dust && dust.gameObject.activeSelf && dust.TryGetComponent<FxEmitter>(out var emitter) && emitter.kind == "motes")
            {
                oldDust = dust.gameObject;
                oldDust.SetActive(false);
            }
            fireCount = -1;
        }

        // 12-12 (QS, review round 10): Restore borrowed visual sources if the layer is removed on a live island.
        void OnDisable()
        {
            if (oldDust && gameObject.scene.isLoaded) oldDust.SetActive(true);
            foreach (var r in hidden) if (r) r.forceRenderingOff = false;
            // 12-12 (QT, precision round): Return both effects to FxEmitter if the ambient layer leaves a live island.
            foreach (var f in fires) { Legacy(f.sparks, true); Legacy(f.puffs, true); }
            if (smoke) { smoke.Flush(); Destroy(smoke); }
            // 12-12 (QT, precision round): Restore the borrowed scene lights and fitted decals.
            lights?.Release(); lights = null;
            hidden.Clear(); fires.Clear(); flues.Clear(); banks.Clear(); ponds.Clear(); clouds.Clear();
            // 12-13 (QV, review round 11): The legacy swarm stays owned by AmbientCritters.
            props = null; flock = null; oldDust = null;
            pool?.Release(); pool = null;
        }

        // 12-12 (QS, review round 10): Weather.Of constructs a seeded stream, so only sample on a date or save change. Town has cloud cover but no IslandRain. 建议
        void Update()
        {
            if (pool == null) Setup();
            if (pool == null) return;
            if (!session || session.S == null || !session.player || session.Battle != null)
            {
                // 12-12 (QT, precision round): Empty the same frame's ribbons on a cut to battle.
                smoke.Flush();
                // 12-12 (QT, precision round): Do not carry the last pool light into a battle.
                lights.Hide();
                pool.Flush();
                return;
            }
            var state = session.S;
            if (weather == null || day != state.day || seed != state.seed)
            {
                day = state.day; seed = state.seed;
                weather = Weather.Of(state, day);
            }
            string phase = GameTime.PhaseAt(state.clock);
            night = phase == "night"; dusk = phase == "dusk";
            rain = weather == "rain" && !(session.Area is TownArea);
            time = Time.timeSinceLevelLoad;
            focus = session.player.position;
            var breeze = Shader.GetGlobalVector(WindId);
            wind = new Vector3(breeze.x, 0, breeze.y);
            wind = wind.sqrMagnitude > .01f ? wind.normalized : new Vector3(.912f, 0, .41f);

            if (!flock) BindCritters();
            int camps = state.expedition?.fires?.Count ?? 0;
            if (fireCount != camps) { fireCount = camps; FindFires(); }
            // 12-12 (QT, precision round): Give the lamps first claim on atlas slots and rank pools before capture.
            lights.Begin(focus, pool);
            Drift();
            // 12-12 (QT, precision round): Keep the original chimney height but give each mouth a continuous plume. 建议
            foreach (var mouth in flues) smoke.Add(mouth, 1.8f);
            Water();
            RipeCrops();
            Hearths();
            smoke.Flush();
            // 12-12 (QT, precision round): Commit the nearest light after all lit hearths have been considered.
            lights.Finish();
            if (!rain && !night) Air();
            if (!rain && phase == "day" && session.Area is HomeArea or TownArea) Butterflies();
            if (!rain && (night || dusk)) Fireflies();
            if (!rain && !night && weather == "sunny") CanopyLight();
            pool.Flush();
        }

        // 12-12 (QS, review round 10): Prefer a named flue. For a fused south-facing shell use roof fractions estimated from the home and town views. 建议
        void Chimney(string name, float across, float up)
        {
            var house = props.Find(name);
            if (!house) return;
            foreach (var node in house.GetComponentsInChildren<Transform>())
                if (node.name.IndexOf("chimney", System.StringComparison.OrdinalIgnoreCase) >= 0 || node.name.Contains("烟囱"))
                {
                    var part = node.GetComponentInChildren<MeshRenderer>();
                    if (!part) flues.Add(node.position);
                    else flues.Add(part.bounds.center + Vector3.up * part.bounds.extents.y);
                    return;
                }
            // 12-12 (QT, precision round): Skip estimated smoke positions on roofs without a known chimney.
            if (up <= 0) return;
            var b = new Bounds();
            foreach (var r in house.GetComponentsInChildren<MeshRenderer>())
            {
                if (r.name == "contact shadow" || r.GetComponentInParent<FxEmitter>()) continue;
                if (b.size == Vector3.zero) b = r.bounds; else b.Encapsulate(r.bounds);
            }
            if (b.size.y > 0)
                flues.Add(new Vector3(b.center.x + across * b.size.x, b.min.y + up * b.size.y, b.center.z));
        }

        // 12-12 (QT, precision round): Suppress only the replaced particles. FxEmitter still owns Play/Stop and both flame cards.
        static void Legacy(ParticleSystem particles, bool on)
        {
            if (!particles) return;
            var emission = particles.emission;
            emission.enabled = on;
            if (!on) particles.Clear(false);
        }

        // 12-12 (QT, precision round): Retry new camps until FxEmitter.Start has built both emitters. 建议
        void FindFires()
        {
            if (!props) return;
            fires.Clear();
            foreach (var fx in props.GetComponentsInChildren<FxEmitter>())
                if (fx.kind == "fire" && fx.isActiveAndEnabled)
                {
                    var source = fx.transform.parent.GetComponentInChildren<Light>(true);
                    // 12-12 (QT, precision round): Retain the camp's fuel flag even when no real light is nearby.
                    lights.TrackFire(source);
                    var sparks = fx.transform.Find("embers")?.GetComponent<ParticleSystem>();
                    // 12-12 (QT, precision round): Never double up the round puffs with the strip. 建议
                    var puffs = fx.transform.Find("smoke")?.GetComponent<ParticleSystem>();
                    Legacy(sparks, false); Legacy(puffs, false);
                    if (!sparks || !puffs) fireCount = -1;
                    fires.Add((fx, source, sparks, puffs));
                }
        }

        // 12-13 (QV, review round 11): Keep butterfly poses and hide the legacy swarm while the firefly clusters are drawn.
        void BindCritters()
        {
            if (!walk || !TryGetComponent<AmbientCritters>(out var critters)) return;
            flock = transform.Find("ambient critters");
            if (!flock) return;
            // 12-13 (QV, review round 11): Keep the original renderer restorable without sampling its wandering particles.
            foreach (var r in flock.GetComponentsInChildren<Renderer>(true))
            {
                if (r.forceRenderingOff) continue;
                r.forceRenderingOff = true;
                hidden.Add(r);
            }
            for (int i = 0; i < Mathf.Min(4, critters.Count); ++i)
            {
                Vector3 site;
                if (session.Area is TownArea && props)
                {
                    string name = i switch { 0 => "西草坪花篱", 1 => "东草坪花篱", _ => "桥边矮花床" };
                    var bed = props.Find("示范街/" + name);
                    if (!bed) continue;
                    site = bed.TransformPoint(new Vector3(.52f, .04f, -.41f));
                }
                else if (session.Area is HomeArea home)
                {
                    var l = home.Layout;
                    site = i switch
                    {
                        0 => HomeIslandLayout.TileToWorld(l.Tent.x + 2, l.Tent.y + 1),
                        1 => HomeIslandLayout.TileToWorld(l.CottageRect.x, l.CottageRect.y + l.CottageRect.h + 1),
                        2 => HomeIslandLayout.TileToWorld(l.Meadow.x, l.Meadow.y),
                        _ => HomeIslandLayout.TileToWorld(l.Campfire.x - 2, l.Campfire.y + 1)
                    };
                }
                else continue;
                // 12-12 (QS, review round 10): The public relocator preserves the flyer's height and steering. Use GrassField.Colony's bloom mask on home lawns. 建议
                float best = float.NegativeInfinity;
                Vector3 anchor = site;
                for (int z = -2; z <= 2; ++z) for (int x = -2; x <= 2; ++x)
                {
                    Vector3 p = site + new Vector3(x, 0, z) * .7f;
                    if (land.GroundAt(p) != "grass" || !walk.IsFree((int)p.x, (int)-p.z)) continue;
                    float score = -x * x - z * z;
                    if (land.UsesGroundZones && land.GrassAt(p.x, -p.z) >= .44f &&
                        land.LongGrassAt(p.x, -p.z) > .43f && land.PlantCoverAt(p.x, -p.z) > .82f) score += 10;
                    if (score > best) { best = score; anchor = p; }
                }
                if (best > float.NegativeInfinity) critters.MoveHomeForTest(i, anchor);
            }
        }

        // 12-12 (QS, review round 10): Sample the real water kernel once. A deep centre keeps even the widest ring inside the sandy lip. 建议
        void FindSites()
        {
            // 12-13 (QU, review round 10): Prefer quiet edges of actual paths. Cache the segments only while choosing firefly sites.
            if (!walk) return;
            var paths = land.Layout?.PathSegments();
            if (props)
                foreach (var t in props.GetComponentsInChildren<Transform>())
                    // 12-13 (QV, review round 11): An unlit grove needs fixed focal sites even where there is no path.
                    if (Foliage.KindOf(t.name) is "bush" or "shrub" or "tree" or "pine")
                        banks.Add(t.position + Vector3.right * .56f);
            for (int z = 0; z < land.Rows; ++z) for (int x = 0; x < land.Cols; ++x)
            {
                var p = HomeIslandLayout.TileToWorld(x, z);
                float d = land.WaterDepthAt(p.x, -p.z);
                if (d > .56f)
                {
                    p.y = IslandTerrain.PondY + .02f;
                    ponds.Add(p);
                }
                // 12-13 (QU, review round 10): Reduce empty grass from 11% to 2%, favouring verges and existing banks. 建议
                else if (walk.IsFree(x, z) && d < .25f)
                {
                    float pick = IslandTerrain.Hash(x, z, land.seed);
                    if (d <= .02f)
                    {
                        bool lawn = pick < .02f && land.GroundAt(p) == "grass";
                        if (!lawn && (pick >= .24f || paths == null ||
                            IslandShape.PathClearance(new Vector2(p.x, -p.z), paths) > .45f)) continue;
                    }
                    p.x += .62f * (Salt(x + z * land.Cols) - .5f);
                    p.z += .62f * (Salt(z + x * land.Rows) - .5f);
                    banks.Add(p);
                }
            }

            // 12-12 (QS, review round 10): Start at the pier side and walk inwards from open sky. This avoids putting coastal veils on interior ponds. 建议
            var centre = new Vector3(.5f * land.Cols, 0, -.5f * land.Rows);
            var dock = props ? props.Find(session.Area is HomeArea ? "C13_dock" : "dock") : null;
            float start = dock ? Mathf.Atan2(dock.position.z - centre.z, dock.position.x - centre.x) : 0;
            for (int i = 0; i < 12; i++)
            {
                float angle = start + (i + .23f) * Tau / 12;
                Vector3 dir = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                for (float r = centre.magnitude; r > 0; r -= .5f)
                {
                    Vector3 p = centre + dir * r;
                    var tile = IslandWalkMap.TileAt(p);
                    if (!walk.IsLand(tile.x, tile.y)) continue;
                    clouds.Add(p + dir * 2.2f);
                    break;
                }
            }
        }

        // 12-12 (QS, review round 10): Analytic ages give a populated first frame, including when the game clock is held for a photo. 建议
        static float Fade(float age) => 4 * age * (1 - age);
        static float Salt(int i) => IslandTerrain.Hash(i, 0, 1729);
        static float Wrap(float value, float origin) => Mathf.Repeat(value - origin + 6, 12) + origin - 6;

        // 12-12 (QS, review round 10): World-space wrapping keeps the breeze independent of camera turns. Clear the player's face and soften both sides of a wrap. 建议
        // The tree anchors both the shafts and the moving flecks at their feet.
        void CanopyLight()
        {
            var cam = Camera.main;
            if (!cam) return;
            var ray = RenderSettings.sun ? RenderSettings.sun.transform.forward : new Vector3(.68f, -1, .2f);
            ray = Vector3.ProjectOnPlane(ray, Vector3.up).normalized;
            var side = Vector3.ProjectOnPlane(cam.transform.right, Vector3.up).normalized;
            float sun = dusk ? Mathf.InverseLerp(GameTime.NightStart, GameTime.DuskStart, session.S.clock) : 1;
            float range = DeviceTier.ReduceParticles ? 6 : 9;
            foreach (var tree in Foliage.Crowns)
            {
                if (!tree || tree.gameObject.scene != gameObject.scene || !tree.gameObject.activeInHierarchy) continue;
                var root = tree.position;
                if ((root - focus).sqrMagnitude > (range + 3) * (range + 3)) continue;
                float seed = Salt(Mathf.RoundToInt(root.x * 37 - root.z * 61));
                float sway = Mathf.Sin(.86f * time + seed * Tau);
                var p = root + ray * (1.12f + seed) + wind * (.12f * sway);
                float d = (p - focus).sqrMagnitude;
                float fade = sun * Mathf.InverseLerp(range * range, 14, d) * Mathf.InverseLerp(.5f, 3, d);
                if (fade < .02f || land.GroundAt(p) == null || land.WaterDepthAt(p.x, -p.z) > .02f) continue;
                p.y = land.FootHeightAt(p.x, -p.z) + .045f;
                var warm = new Color(1, dusk ? .66f : .89f, dusk ? .34f : .56f, fade * (.17f + .047f * sway));
                var across = Quaternion.AngleAxis(seed * 360 + 5 * sway, Vector3.up) * Vector3.right;
                pool.Plane(Cell.Fleck, p, across * 3.2f, Vector3.Cross(across, Vector3.up) * 2.6f, warm);
                if (DeviceTier.ReduceParticles) continue;
                var span = Vector3.up * (2.92f + .48f * seed) - ray * (1.12f + seed);
                warm.a *= .56f;
                pool.Plane(Cell.Ray, p + span * .5f, side * (1.34f + seed), span, warm);
                for (int j = 0; j < 2; j++)
                {
                    float t = Mathf.Repeat(.23f * time + seed + j * .47f, 1);
                    var mote = p + span * (.16f + .5f * t) + side * (.34f * Mathf.Sin(t * Tau + seed));
                    pool.Card(Cell.Seed, mote, .22f, .22f, new Color(1, .88f, .53f, fade * .68f * Mathf.Sin(t * Mathf.PI)));
                }
            }
        }

        void Air()
        {
            float sun = dusk ? Mathf.InverseLerp(GameTime.NightStart, GameTime.DuskStart, session.S.clock % GameTime.Bedtime) : 1;
            float light = sun * (weather == "sunny" ? 1 : .45f);
            // Keep the near field clear. Pairs of petals ride the same gust, then separate.
            // 12-25 (Claude): one that comes close to the lens was a big blurred smear across the picture. It is gone before that.
            var lens = Camera.main; var eye = lens ? lens.transform.position : focus + Vector3.up * 99;
            int leaves = dusk ? 0 : DeviceTier.ReduceParticles ? 3 : 6;
            for (int i = 0; i < 14 + leaves; i++)
            {
                bool dust = i < 14;
                int lane = dust || i < 17 ? i : i - 3;
                float r = Salt(i), w = Salt(lane + 21);
                float age = Mathf.Repeat(time / (5 + 3 * w) + Salt(lane) - (i == lane ? 0 : .084f), 1);
                float sway = Mathf.Sin(Tau * (age + w));
                Vector3 p = wind * (age * (dust ? 1.2f : 4.8f));
                if (!dust) p += Vector3.Cross(Vector3.up, wind) * (.57f * sway + .65f * r);
                p.x = Wrap(p.x + 12 * Salt(lane + 42), focus.x);
                p.z = Wrap(p.z + 12 * Salt(lane + 63) + .22f * sway, focus.z);
                Vector3 delta = p - focus;
                float edge = Mathf.Max(Mathf.Abs(delta.x), Mathf.Abs(delta.z));
                float near = Fade(age) * Mathf.Clamp01(6 - edge) * Mathf.InverseLerp(.7f, 1.6f, edge), a = light * near;
                p.y = focus.y + (dust ? .4f + 1.85f * w + .35f * age : 2.65f - 2.22f * age) + .16f * sway;
                float clear = Mathf.InverseLerp(4.4f, 6.6f, (p - eye).magnitude); near *= clear; a *= clear;
                if (dust)
                {
                    float d = .07f + r * .075f;
                    pool.Card(Cell.Glow, p, d, d, new Color(1, .88f, .54f, a * .56f));
                }
                else
                {
                    // 12-23 (Claude): a petal is a thing, not a veil. It comes and goes by growing and shrinking, never by turning transparent.
                    float size = (.115f + .060f * r) * Mathf.SmoothStep(0, 1, sun * near * 1.6f);
                    p.y += .25f * Mathf.Sin(age * Tau * 2 + r * Tau);
                    pool.Card(i % 3 == 0 ? Cell.Leaf : Cell.Petal, p, size * (.31f + .69f * Mathf.Abs(sway)), size,
                        new Color(1, 1, 1, size > .01f ? 1 : 0), Tau * (age + w) + .48f * sway);
                }
            }
        }

        // 12-12 (QS, review round 10): Sample both flapping transforms about their real hinge, keeping the original 0.4 m open span and the player's shy response. 建议
        // 12-23 (Claude): the painted wings are grey now (tools/vfx/critters.py) and every butterfly has its own colour; .30 m across instead of .45.
        static readonly Color[] Wings = { new(1, .74f, .26f), new(1, .56f, .70f), new(.50f, .76f, 1), new(1, .97f, .84f) };
        void Butterflies()
        {
            if (!flock) return;
            int count = Mathf.Min(4, flock.childCount);
            for (int i = 0; i < count; i++)
            {
                var body = flock.GetChild(i);
                if (body.childCount < 2 || !body.gameObject.activeInHierarchy) continue;
                for (int j = 0; j < 2; j++)
                {
                    var wing = body.GetChild(j);
                    int sign = j == 0 ? -1 : 1;
                    var span = wing.right * .150f;
                    pool.Plane(Cell.Butterfly, body.position + span * (.5f * sign), span, wing.forward * .27f, Wings[i % Wings.Length], sign);
                }
            }
        }

        // 12-13 (QV, review round 11): Keep two nearby groups. Rank live lights ahead of equally close verges without sorting or copying the swarm. 建议
        void Fireflies()
        {
            var cam = Camera.main;
            if (!cam) return;
            // Anchor thin, slowly moving wisps to the middle distance, behind the party.
            if (night && !DeviceTier.ReduceParticles)
            {
                foreach (var tree in Foliage.Crowns)
                {
                    if (!tree || tree.gameObject.scene != gameObject.scene || !tree.gameObject.activeInHierarchy) continue;
                    var p = tree.position;
                    float d = (p - focus).sqrMagnitude;
                    if (d <= 10 || d >= 160 || Vector3.Dot(p - focus, cam.transform.forward) < 1) continue;
                    float phase = .26f * time + p.x * 3 + p.z;
                    p += wind * (.46f * Mathf.Sin(phase)) + Vector3.up * .92f;
                    float a = Mathf.InverseLerp(10, 32, d) * Mathf.InverseLerp(160, 70, d);
                    // 12-23 (Claude): lower and thinner, and the night's own violet. It used to dye the lawn turquoise and was cut off along the ground.
                    pool.Card(Cell.DriftLight, p, 5.4f, 1.75f, new Color(.56f, .60f, 1, a * (.105f + .025f * Mathf.Sin(phase))));
                }
            }

            Vector3 first = default, second = default;
            float best = float.MaxValue, next = float.MaxValue, cutoff = float.MaxValue;
            void Offer(Vector3 centre, bool lit)
            {
                centre.y = focus.y;
                float sq = (centre - focus).sqrMagnitude;
                if (sq >= 49) return;
                var screen = cam.WorldToViewportPoint(centre + Vector3.up * .70f);
                if (screen.z <= 0) return;
                // Prefer a pool of warm light to either side of the hero, within the camera frame.
                float score = sq - (lit ? 4 : 0) + Mathf.Abs(screen.y - .52f) * 16
                    + Mathf.Abs(Mathf.Abs(screen.x - .5f) - .27f) * 21;
                if (score >= next) { cutoff = Mathf.Min(cutoff, score); return; }
                cutoff = next;
                if (score < best)
                {
                    second = first; next = best;
                    first = centre; best = score;
                }
                else { second = centre; next = score; }
            }
            foreach (var f in fires)
                if (f.fire && f.fire.isActiveAndEnabled && (f.source ? f.source.enabled : f.fire.addLight))
                    Offer(f.fire.transform.position, true);
            for (int i = 0; i < lights.Lamps.Count; ++i)
            {
                var lamp = lights.Lamps[i];
                if (lamp.owner && lamp.owner.gameObject.activeInHierarchy) Offer(lamp.glass, true);
            }
            foreach (var site in banks) Offer(site, false);

            // 12-13 (QV, review round 11): Use the same seeded orbit in both slots so changing rank cannot move a group. 建议
            int count = DeviceTier.ReduceParticles ? 3 : 5;
            void Cluster(Vector3 centre, float score)
            {
                float weight = Mathf.InverseLerp(49, 14, (centre - focus).sqrMagnitude);
                // 12-13 (QV, review round 11): Fade a group as the next site catches up to avoid popping while walking. 建议
                weight *= Mathf.SmoothStep(0, 1, (cutoff - score) * .84f);
                int seedAt = Mathf.RoundToInt(centre.x * 31 - centre.z * 73);
                for (int i = 0; i < count; i++)
                {
                    float r = Salt(seedAt + i), angle = Tau * (i / (float)count + .18f * r);
                    var p = centre + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * (.77f + .66f * r);
                    Blink(p, r, weight);
                }
            }
            if (best < float.MaxValue) Cluster(first, best);
            if (next < float.MaxValue) Cluster(second, next);
        }

        // 12-12 (QS, review round 10): Independent two-to-four-second breaths. Keep the darkest part of the pulse visible and the highest point below the low branches. 建议
        void Blink(Vector3 p, float r, float strength)
        {
            // Vary wing speed by insect and let the turns drift in and out of phase.
            float phase = Tau * r, t = time * (.76f + .47f * r);
            Vector3 Offset(float u) => new Vector3(
                .33f * Mathf.Sin(.83f * u + phase) + .09f * Mathf.Sin(2.2f * u - phase),
                .13f * Mathf.Sin(1.3f * u + phase) + .045f * Mathf.Sin(2.6f * u),
                .25f * Mathf.Cos(.59f * u + phase) + .11f * Mathf.Sin(1.63f * u));
            var offset = Offset(t);
            p.x += offset.x; p.z += offset.z;
            if (land.GroundAt(p) == null) return;
            strength *= Mathf.InverseLerp(.36f, .81f, (p - focus).sqrMagnitude);
            p.y = land.FootHeightAt(p.x, -p.z) + .37f + .61f * r + offset.y;
            float pulse = .5f + .5f * Mathf.Sin(time * (1.65f + 1.4f * r) + phase);
            pulse *= pulse;
            float a = (.31f + .69f * pulse) * strength * (dusk ? .77f : 1);
            float size = .053f + .03f * pulse;
            float halo = (.22f + .23f * pulse) * (.83f + .34f * r);
            if (!DeviceTier.ReduceParticles && pulse > .28f)
                pool.Card(Cell.Firefly, p + Offset(t - .20f) - offset, size * .7f, size * .7f,
                    new Color(.89f, .95f, .38f, a * (pulse - .28f) * .54f));
            pool.Card(Cell.Seed, p, halo, halo, new Color(.94f, 1, .77f, .77f * a), .6f * Mathf.Sin(time + phase));
            pool.Card(Cell.Firefly, p, size, size, new Color(1, 1, .71f, a));
        }

        // 12-12 (QT, precision round): Ribbons replace the old Smoke cards. The fire switch drives the plume, embers and shared light together.
        void Hearths()
        {
            foreach (var f in fires)
            {
                if (!f.fire || !f.fire.isActiveAndEnabled || !(f.source ? f.source.enabled : f.fire.addLight)) continue;
                Vector3 basePoint = f.fire.transform.position;
                if ((basePoint - focus).sqrMagnitude > 22 * 22) continue;
                float s = f.fire.size, t = time + basePoint.x;
                // 12-12 (QT, precision round): Start inside the flame tip so the smoke stays attached on small campfires. 建议
                smoke.Add(basePoint + Vector3.up * (.59f * s), 2.96f * s);
                float flicker = .88f + .08f * Mathf.Sin(t * 6.2f) + .04f * Mathf.Sin(t * 11.5f);
                // 12-12 (QT, precision round): The existing coal-bed decal and actor fill only need a restrained flickering side light. 建议
                lights.Consider(basePoint + Vector3.up * s, .84f * flicker);
                float level = (night ? .33f : dusk ? .23f : .14f) * (rain ? .68f : 1);
                pool.Card(Cell.Glow, basePoint + Vector3.up * (.62f * s), 3.1f * s, 2.85f * s * flicker,
                    new Color(1, .38f, .085f, level * flicker));
                for (int i = 0; i < (rain ? 3 : 6); ++i)
                {
                    float r = Salt(i), age = Mathf.Repeat(t / (1.35f + r * .6f) + i / 6f, 1);
                    Vector3 p = basePoint + s * (Vector3.up * (.55f + age * (1.48f + r)) + wind * (.68f * age * age));
                    p.x += s * (.27f * Mathf.Sin(i * 4 + age * 7) + .6f * (r - .5f));
                    p.z += s * .32f * Mathf.Cos(i + age * 4);
                    float d = s * (.075f + .04f * r) * (1 - .61f * age);
                    pool.Card(Cell.Glow, p, d, d * 1.68f, new Color(1, .72f - .46f * age, .12f, Fade(age)),
                        -.36f + .24f * Mathf.Sin(age * 7 + i));
                }
            }
        }

        // 12-12 (QS, review round 10): Drift below the cliff lip rather than adding more fog over the path. Keep rain wisps cool against the bright sea. 建议
        void Drift()
        {
            for (int i = 0; i < clouds.Count; ++i)
            {
                float r = Salt(i), age = Mathf.Repeat(time / (14 + r * 6) + r, 1);
                Vector3 p = clouds[i] + wind * ((age - .5f) * 4.2f);
                p.y = -.47f - .44f * r + .11f * Mathf.Sin(Tau * age);
                Color c = night ? new Color(.17f, .23f, .47f) : dusk ? new Color(1, .85f, .82f) : Color.white;
                c.a = Fade(age) * (rain ? .40f : .32f);
                float w = 3.4f + 1.6f * r;
                pool.Card(Cell.Cloud, p, w, w * .30f, c);
            }
        }

        // 12-12 (QS, review round 10): Pick a new wet tile only between pops, and suppress sun glints in rain. 建议
        // 12-23 (Claude): a ripe crop shows a small star now and then, never two neighbours at once: from across the yard the player sees what is ready.
        void RipeCrops()
        {
            var ripe = Game.FarmField.RipeAt; int shown = 0;
            for (int i = 0; i < ripe.Count && shown < 10; ++i)
            {
                float r = Salt(i + 11), t = time / (2.6f + r) + r * 5; int cycle = Mathf.FloorToInt(t); float age = (t - cycle) / .30f;
                if (age >= 1 || (ripe[i] - focus).sqrMagnitude > 14 * 14) continue;
                float flash = Fade(age), side = Salt(i * 7 + cycle % 13) - .5f; ++shown;
                pool.Card(Cell.Glint, ripe[i] + new Vector3(side * .5f, .34f + .20f * r + .05f * age, -.16f), .24f * flash, .30f * flash, new Color(1, .93f, .62f, .95f * flash), side * .5f);
            }
        }

        void Water()
        {
            int groups = Mathf.Min(6, ponds.Count);
            for (int i = 0; i < groups; ++i)
            {
                float r = Salt(i), t = time / ((rain ? 1.6f : 3.3f) + r) + r;
                int cycle = Mathf.FloorToInt(t);
                int first = i * ponds.Count / groups, next = (i + 1) * ponds.Count / groups;
                Vector3 p = ponds[first + cycle % (next - first)];
                float age = t - cycle;
                if (!rain && !night && age < .38f)
                {
                    float flash = Fade(age / .38f);
                    float d = .15f * flash;
                    pool.Card(Cell.Glint, p + Vector3.up * .035f, d, d * 1.23f,
                        new Color(1, .97f, .83f, flash * (weather == "sunny" ? .89f : .48f)));
                }
                float f = Mathf.Clamp01((age - .12f) / .65f);
                float diameter = .12f + .61f * (1 - (1 - f) * (1 - f));
                float alpha = Fade(f) * (night ? .22f : rain ? .34f : .48f);
                pool.Plane(Cell.Ring, p, Vector3.right * diameter, Vector3.forward * diameter, new Color(.9f, 1, 1, alpha));
                if (!DeviceTier.ReduceParticles && age > .26f && age < .84f)
                {
                    float inner = (age - .26f) / .58f;
                    float span = .08f + .49f * inner;
                    pool.Plane(Cell.Ring, p, Vector3.right * span, Vector3.forward * span,
                        new Color(.76f, .93f, 1, Fade(inner) * (night ? .12f : .26f)));
                }
            }
        }
    }
}
