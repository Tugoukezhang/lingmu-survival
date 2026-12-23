// 12-12 (QT, precision round): Keep the fitted outdoor receivers and share a single unshadowed light among nearby pools.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    internal sealed class NightLightPools
    {
        // 12-12 (QT, precision round): Cache the fixed glass centres and the original receiver materials once per island.
        readonly List<(Transform owner, Vector3 glass, float width)> lamps = new();
        readonly List<(MeshRenderer quad, Material original)> receivers = new();
        // 12-12 (QT, precision round): The dock fixture can be attached in OutdoorWeather.Start before its own Start has run.
        readonly List<(Transform owner, string name)> pending = new();
        readonly List<Light> fuel = new(), accents = new(), nearby = new();
        readonly List<ChestProp> chests = new();
        readonly Transform area;
        readonly Game.TownArea town;
        readonly IslandTerrain land;
        readonly Camera eye;
        readonly Material wash;
        readonly Light point, carried;
        // 12-13 (QU, review round 10): Both tiers use the same two-height reach and the same 2850 K chromaticity. 建议
        const float Reach = 2 * Game.GameSession.HeroHeight, Kelvin = 2850;
        static readonly int FireLight = Shader.PropertyToID("_LingmuFireLight"), PoolTint = Shader.PropertyToID("_LingmuPoolTint");
        readonly Color warm = Mathf.CorrelatedColorTemperatureToRGB(Kelvin);
        // 12-13 (QU, review round 10): Fireflies use stable glass positions even while the one point switches between lamps.
        internal IReadOnlyList<(Transform owner, Vector3 glass, float width)> Lamps => lamps;
        static readonly int Lamplight = Shader.PropertyToID("_LingmuLamplight"), Wetness = Shader.PropertyToID("_LingmuWetness");
        Vector3 hero, nearest;
        float dusk, best, gain;
        // 12-12 (QT, precision round): Track the overhanging gondola separately, its pane is already lit by AirshipMooring. 建议
        OutdoorFixture pier;
        Transform gondola;
        int children = -1;

        // 12-12 (QT, precision round): Use the existing glow brush, below action rings. Never parent a point light to the street or a fuel-controlled prop. 建议
        internal NightLightPools(Game.GameSession game, IslandTerrain island, Transform props, Shader shader, Texture2D atlas)
        {
            town = game.Area as Game.TownArea;
            area = game.Area.transform; land = island; eye = Camera.main;
            // 12-13 (QV, review round 11): Route fitted pools through the ground shader to replace more of the lawn. Keep the original brush and fallback. 建议
            var ground = Resources.Load<Shader>("Shaders/OutdoorGround");
            bool fitted = ground && ground.isSupported;
            wash = new Material(fitted ? ground : shader) { name = "matte lantern wash", renderQueue = (int)RenderQueue.Transparent - 5 };
            if (fitted)
            {
                wash.SetTexture("_SplatMap", atlas);
                wash.SetFloat("_Mode", 3);
                wash.SetFloat("_SrcBlend", (float)BlendMode.One);
                wash.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            }
            else { wash.mainTexture = atlas; wash.EnableKeyword("LINGMU_POOL"); }
            // 12-13 (QU, review round 10): Low uses just the analytic falloff. Leave every distant receiver on its painted pool. 建议
            if (DeviceTier.Current != DeviceTier.Level.Low)
            {
                point = new GameObject("nearest outdoor pool").AddComponent<Light>();
                point.transform.SetParent(land.transform, false);
                point.enabled = false; point.type = LightType.Point; point.shadows = LightShadows.None;
                point.useColorTemperature = true; point.colorTemperature = Kelvin;
                point.range = Reach;
            }
            if (game.Area is Game.ExpeditionArea)
            {
                var torch = GameObject.Find("player light");
                if (torch && torch.scene == game.gameObject.scene) carried = torch.GetComponent<Light>();
                if (props) foreach (var chest in props.GetComponentsInChildren<ChestProp>())
                    if (!chest.IsOpen) chests.Add(chest);
            }
            if (!props) return;
            foreach (var fixture in props.GetComponentsInChildren<OutdoorFixture>())
            {
                if (fixture.surface == OutdoorFixture.Surface.Dock) Dock(fixture);
                else if (fixture.surface == OutdoorFixture.Surface.Lamp) Post(fixture);
            }
            // 12-12 (QT, precision round): Both bench renderers are named for the glass material. Only their Mesh assets include a bench prefix.
            var street = props.Find("示范街");
            if (street) foreach (var r in street.GetComponentsInChildren<MeshRenderer>())
                if (r.name == "广场灯玻璃") Bench(r);
            // 12-23 (Claude): the lanterns on the houses of the prop kit
            foreach (Transform house in props)
            {
                    bool post = house.name is "rope bridge" or "broken bridge";      // at the edge of the island, so a small pool
                    if (post || house.name.Contains("_bld_")) foreach (var r in house.GetComponentsInChildren<MeshRenderer>())
                        if (r.name == "lantern glass") Bench(r, post ? 1.9f : 4.6f);
            }
            var ship = props.Find(game.Area is Game.HomeArea ? "C05_airship" : "airship");
            if (ship) foreach (var r in ship.GetComponentsInChildren<MeshRenderer>(true))
                if (r.name == "gondola lantern glow") { gondola = r.transform; break; }
        }

        // 12-12 (QT, precision round): Bind each fitted quad as soon as it exists, keeping the original slope, scale and visibility clock.
        void BindReceivers()
        {
            for (int i = pending.Count - 1; i >= 0; --i)
            {
                var (owner, name) = pending[i];
                if (!owner) { pending.RemoveAt(i); continue; }
                var t = owner.Find(name);
                if (!t || !t.TryGetComponent<MeshRenderer>(out var r)) continue;
                receivers.Add((r, r.sharedMaterial));
                r.sharedMaterial = wash;
                pending.RemoveAt(i);
            }
        }

        // 12-23 (Claude): the kit's pier has one lantern, at the shore; the ship brings its own.
        void Dock(OutdoorFixture dock)
        {
            // 12-12 (QT, precision round): The shore and the airborne lantern share the same sloping deck receiver.
            pier = dock;
            lamps.Add((dock.transform, dock.transform.TransformPoint(HarbourKit.PierLamp), .62f));
            // 12-12 (QT, precision round): Reuse the separate board, shore and landing patches.
            pending.Add((dock.transform, "lantern pool"));
            pending.Add((dock.transform, "shore lantern pool"));
            pending.Add((dock.transform, "landing lantern pool"));
        }

        // 12-12 (QT, precision round): Centre on OutdoorSurface's C14 glass band or on the literal glass of the fallback expedition lamp. 建议
        void Post(OutdoorFixture lamp)
        {
            // 12-12 (QT, precision round): Ignore child shadows and horizontal quads, even when their transforms appear before the post.
            MeshRenderer r = null;
            foreach (var part in lamp.GetComponentsInChildren<MeshRenderer>())
                if (part.name != "contact shadow" && part.name != "lantern pool" && (!r || part.bounds.size.y > r.bounds.size.y))
                    r = part;
            // 12-23 (Claude): the kit's lamp post carries its lantern on an arm
            foreach (var part in lamp.GetComponentsInChildren<MeshRenderer>()) if (part.name == "lantern glass") r = part;
            if (!r) return;
            var b = r.bounds;
            var glass = b.center;
            if (r.name != "lantern glass") glass.y = b.min.y + .754f * b.size.y;
            lamps.Add((lamp.transform, glass, .66f));
            // 12-12 (QT, precision round): Preserve the widened street patch and the narrower bridge patch.
            pending.Add((lamp.transform, "lantern pool"));
        }

        // 12-12 (QT, precision round): Each bench bakes its own glass mesh but has no fixture. Put a single warm patch just over the stone tops. 建议
        void Bench(MeshRenderer pane, float wide = 4.6f)
        {
            var p = pane.bounds.center;
            lamps.Add((pane.transform, p, .54f));
            p.y = land.FootHeightAt(p.x, -p.z) + .028f;
            var quad = OutdoorFixture.GroundQuad(land.transform, "bench lantern pool", p, Vector2.one * wide, wash);
            receivers.Add((quad, null));
        }

        // 12-12 (QT, precision round): Park only the dedicated Light child. Its enabled flag remains the fuel signal read and written by the camp and FxEmitter.
        internal void TrackFire(Light light)
        {
            if (!light || light.name != "fire light" || !light.gameObject.activeSelf) return;
            fuel.Add(light);
            light.gameObject.SetActive(false);
        }

        // 12-12 (QT, precision round): Rank by distance on the ground so a low flame does not win over a closer tall lantern. 建议
        internal void Consider(Vector3 glass, float strength)
        {
            Vector3 d = glass - hero;
            float sq = d.x * d.x + d.z * d.z;
            if (sq >= best) return;
            best = sq; nearest = glass; gain = strength;
        }

        // 12-12 (QT, precision round): Remove the wet-day floor like AirshipMooring. Place the subtle halo just in front of the opaque pane. 建议
        internal void Begin(Vector3 focus, AmbientFxPool pool)
        {
            // 12-12 (QT, precision round): Resolve only outstanding quads, with no hierarchy scans once bound.
            if (pending.Count > 0) BindReceivers();
            // 12-13 (QU, review round 10): Rank the same candidates even without a Light component.
            hero = focus; best = Reach * Reach; gain = 0;
            dusk = Mathf.InverseLerp(.34f * Shader.GetGlobalFloat(Wetness), 1, Shader.GetGlobalFloat(Lamplight));
            foreach (var (r, original) in receivers)
                if (!original && r) r.enabled = dusk > 0;
            if (dusk <= 0) return;
            // 12-12 (QT, precision round): Spill only onto solid boards near the gondola, never onto the void below the boat. 建议
            if (gondola && gondola.gameObject.activeInHierarchy && pier && pier.Deck.size.z > 0)
            {
                var d = pier.Deck;
                var p = gondola.position;
                float r = Mathf.Min(.52f, Mathf.Min(d.extents.x, d.extents.z));
                p.x = Mathf.Clamp(p.x, d.min.x + r, d.max.x - r);
                p.z = Mathf.Clamp(p.z, d.min.z + r, d.max.z - r);
                p.y = d.center.y + .018f;
                pool.Plane(AmbientFxPool.Cell.Glow, p, Vector3.right * (2 * r), Vector3.forward * (2 * r),
                    new Color(1, .70f, .39f, .10f * dusk));
                Consider(new Vector3(p.x, gondola.position.y, p.z), .74f);
            }
            foreach (var (owner, glass, width) in lamps)
            {
                if (!owner || !owner.gameObject.activeInHierarchy) continue;
                Consider(glass, 1.25f);
                if (!eye) continue;
                var toEye = eye.transform.position - glass;
                if (toEye.sqrMagnitude > 26 * 26) continue;
                pool.Card(AmbientFxPool.Cell.Glow, glass + toEye.normalized * (width * .22f), width * 1.9f, width * 1.9f,
                    new Color(1, .74f, .40f, dusk * .42f));
            }
        }

        // 12-12 (QT, precision round): Doors and wick pickups spawn after scene load. Cache only their lights on hierarchy changes, leaving gameplay objects active.
        void RefreshAccents()
        {
            if (children != area.childCount)
            {
                children = area.childCount;
                area.GetComponentsInChildren(true, nearby);
                foreach (var l in nearby)
                    if (l.type == LightType.Point && (l.name is "porch glow" or "foxwick") && !accents.Contains(l))
                        accents.Add(l);
            }
            for (int i = chests.Count - 1; i >= 0; --i)
            {
                var chest = chests[i];
                if (!chest) { chests.RemoveAt(i); continue; }
                if (!chest.IsOpen) continue;
                var spill = chest.transform.Find("gold spilling out");
                if (!spill || !spill.TryGetComponent<Light>(out var light)) continue;
                accents.Add(light); chests.RemoveAt(i);
            }
        }

        // 12-13 (QU, review round 10): A zero inverse radius skips the local branch on every receiver.
        internal static void ClearLight()
        {
            Shader.SetGlobalVector(FireLight, Vector4.zero);
            Shader.SetGlobalVector(PoolTint, Vector4.zero);
        }

        // 12-13 (QU, review round 10): Unit-luminance colour makes stop gains independent of temperature. Negative w marks shader-only light. 建议
        void Publish(Vector3 p, float range, Color tint, float weight)
        {
            if (range <= 0 || weight <= 0) { ClearLight(); return; }
            float y = .2126f * tint.r + .7152f * tint.g + .0722f * tint.b;
            var c = tint * (weight / Mathf.Max(y, .001f));
            Shader.SetGlobalVector(FireLight, new Vector4(p.x, p.y, p.z, 1 / (range * range)));
            Shader.SetGlobalVector(PoolTint, new Vector4(c.r, c.g, c.b, point ? weight : -weight));
        }

        // 12-13 (QU, review round 10): Reserve the slot before considering a torch or accent. Fuel and torch enabled flags remain gameplay-owned. 建议
        internal void Finish()
        {
            RefreshAccents();
            // During an evening dialogue the actors take the existing light slot, even off the player's route.
            bool stage = town && town.StoryLight.HasValue && dusk > 0;
            bool local = stage || (gain > 0 && dusk > 0);
            bool torch = !local && carried && carried.enabled;
            if (point && point.enabled != local) point.enabled = local;
            bool allowCarried = point && !local;
            if (carried && carried.gameObject.activeSelf != allowCarried) carried.gameObject.SetActive(allowCarried);
            if (local)
            {
                float weight = dusk * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.36f, 1, best / (Reach * Reach))));
                if (stage)
                {
                    nearest = town.StoryLight.Value;
                    weight = .94f * dusk;
                    Publish(nearest, 5.6f, new Color(1, .79f, .62f), weight);
                }
                else Publish(nearest, Reach, warm, weight);
                if (point)
                {
                    point.transform.position = nearest;
                    point.intensity = (stage ? .62f : gain) * weight;
                }
            }
            // 12-13 (QU, review round 10): The carried light already yielded its slot, including when Low has no point.
            Light accent = null;
            for (int i = accents.Count - 1; i >= 0; --i)
            {
                var l = accents[i];
                if (!l) { accents.RemoveAt(i); continue; }
                // 12-13 (QU, review round 10): A shader-only hearth also consumes the one available slot.
                if (local || torch || !l.gameObject.activeInHierarchy || l.intensity <= 0) continue;
                float d = (l.transform.position - hero).sqrMagnitude;
                if (d < best) { best = d; accent = l; }
            }
            // 12-13 (QU, review round 10): Low keeps the existing carried/porch cues as a wash, without enabling any extra pixel lights. 建议
            foreach (var l in accents) if (l.enabled != (point && l == accent)) l.enabled = point && l == accent;
            if (local) return;
            var fallback = torch ? carried : accent;
            if (!point && fallback)
                Publish(fallback.transform.position, fallback.range, fallback.color.linear, Mathf.Clamp01(fallback.intensity));
            else ClearLight();
        }

        // 12-12 (QT, precision round): Battle and cutaway cameras do not borrow an outdoor point light.
        internal void Hide()
        {
            // 12-13 (QU, review round 10): Release the shader slot and parked torch on the same frame as the camera cut.
            ClearLight();
            if (carried && carried.gameObject.activeSelf) carried.gameObject.SetActive(false);
            if (point) point.enabled = false;
            foreach (var l in accents) if (l && l.enabled) l.enabled = false;
        }

        // 12-12 (QT, precision round): Return borrowed emitters and receivers if the layer is removed before scene unload.
        internal void Release()
        {
            // 12-13 (QU, review round 10): An old island unloading additively cannot clear the new island's selection.
            if (land && Game.GameSession.I && Game.GameSession.I.gameObject.scene == land.gameObject.scene) ClearLight();
            if (point) { point.enabled = false; Object.Destroy(point.gameObject); }
            if (carried) carried.gameObject.SetActive(true);
            foreach (var l in fuel) if (l) l.gameObject.SetActive(true);
            foreach (var l in accents) if (l) l.enabled = true;
            foreach (var (quad, original) in receivers)
                if (quad)
                {
                    if (original) quad.sharedMaterial = original;
                    else { quad.enabled = false; Object.Destroy(quad.gameObject); }
                }
            Object.Destroy(wash);
        }
    }
}
