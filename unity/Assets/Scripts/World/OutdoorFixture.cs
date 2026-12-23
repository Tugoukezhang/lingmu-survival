using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    // C14 and the cottages each have one painted atlas. Light the glass on the original mesh. The pier is a piece of the prop kit (HarbourKit).
    public sealed class OutdoorFixture : MonoBehaviour
    {
        // 12-12 (QT, precision round): Plain props need the wall lighting and camera fade without illuminated panes.
        public enum Surface { Stone, Dock, Lamp, Windows, Fire, Lighthouse, Prop }
        public Surface surface;
        [HideInInspector] public Vector3 lampGroundNormal = Vector3.up;
        // 12-12 (QR, review round 9): Only the street posts have room for a wide pool. Bridge and pier lamps keep their fitted patches.
        [HideInInspector] public bool streetLamp;
        bool widened, shop;
        // 12-12 (QR, review round 9): The window wash spans the porch and stall but fades before the lawn beyond them (8.2 × 4.8 m) 建议
        static readonly Vector2 ShopSize = new(8.2f, 4.8f);
        readonly List<Material> owned = new List<Material>();
        Material poolMaterial;
        MeshRenderer pool, shorePool, landPool;
        bool ready, burning = true;
        internal Bounds Deck { get; set; }
        static readonly List<OutdoorFixture> decks = new List<OutdoorFixture>();

        // 12-07 (GPT review: "a bright arc shows beneath the first planks"): a ground ring standing on a dock is narrowed
        // and centred so it stays on the boards. outer = the ring's outer radius per unit of scale.
        public static void FitDeck(ref Vector3 at, ref float scale, float outer)
        {
            foreach (var f in decks)
            {
                if (!f) continue;
                var d = f.Deck;
                if (at.x < d.min.x - .4f || at.x > d.max.x + .4f || at.z < d.min.z - .4f || at.z > d.max.z + .4f) continue;
                scale = Mathf.Min(scale, d.extents.x * .96f / outer);
                float r = outer * scale;
                at.x = d.center.x;
                at.z = Mathf.Clamp(at.z, d.min.z + r, d.max.z - r);
                at.y = Mathf.Max(at.y, d.center.y + .05f);   // on the boards, not under the first plank
                return;
            }
        }

        public static OutdoorFixture Attach(GameObject root, Surface kind)
        {
            var fixture = root.GetComponent<OutdoorFixture>() ?? root.AddComponent<OutdoorFixture>();
            fixture.surface = kind;
            return fixture;
        }

        internal static Material Painted(Material original, Surface kind, Bounds bounds)
        {
            var shader = Resources.Load<Shader>("Shaders/OutdoorSurface");
            if (!original || !shader || original.shader.name == "Lingmu/Kit Paint" || original == KitMesh.Lit) return null;      // the prop kit brings its own shading
            var m = new Material(shader) { name = original.name + " · " + kind };
            if (kind == Surface.Fire) m.SetTexture("_CoalGrain", Resources.Load<Texture2D>("Vfx/GaleGrain"));
            if (kind is Surface.Windows or Surface.Lighthouse)
                m.SetTexture("_EaveBrush", Resources.Load<Texture2D>("Textures/Town/EaveBrush"));
            string map = original.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex";
            if (original.HasProperty(map))
            {
                m.SetTexture("_BaseMap", original.GetTexture(map));
                m.SetTextureScale("_BaseMap", original.GetTextureScale(map));
                m.SetTextureOffset("_BaseMap", original.GetTextureOffset(map));
            }
            if (original.HasProperty("_BaseColor")) m.color = original.GetColor("_BaseColor");
            else if (original.HasProperty("_Color")) m.color = original.GetColor("_Color");
            if (original.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", original.GetFloat("_Smoothness"));
            else if (original.HasProperty("_Glossiness")) m.SetFloat("_Smoothness", original.GetFloat("_Glossiness"));
            if (original.HasProperty("_Metallic")) m.SetFloat("_Metallic", original.GetFloat("_Metallic"));
            if (original.HasProperty("_BumpMap") && original.GetTexture("_BumpMap"))
            {
                m.SetTexture("_BumpMap", original.GetTexture("_BumpMap")); m.EnableKeyword("_NORMALMAP");
                if (original.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", original.GetFloat("_BumpScale"));
            }
            var size = bounds.size;
            // 12-12 (QT, precision round): Zero-sized bounds denote shared paving. Fitted meshes use their measured world-space bottom. 建议
            m.SetVector("_Foot", new Vector4(bounds.center.x, bounds.min.y, bounds.center.z, size.y > 0 ? 1 : 0));
            // 12-12 (QT, precision round): PropOcclusion recognises the wall role. Zero local pane height keeps canvas and timber unlit at night.
            m.SetVector("_InvSize", kind == Surface.Prop ? Vector4.zero :
                new Vector4(1/Mathf.Max(.01f,size.x), 1/Mathf.Max(.01f,size.y), 1/Mathf.Max(.01f,size.z), 0));
            m.SetFloat("_Role", (int)(kind == Surface.Prop ? Surface.Windows : kind));
            // 12-06 (QB-9): houses are hollow; both sides drawn, the inside dim (Shaders/OutdoorSurface.shader)
            if (kind == Surface.Windows) m.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            return m;
        }

        // 12-12 (QT, precision round): Paint intact props before ChestProp splits them. One owner and one copy per source for the entire level fence.
        internal static void GroundProp(Transform root, Bounds bounds)
        {
            if (root.GetComponent<OutdoorFixture>()) return;
            var owner = Attach(root.gameObject, Surface.Prop);
            owner.enabled = false;
            var copies = new Dictionary<Material, Material>();
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.name == "contact shadow" || r.GetComponentInParent<FxEmitter>() || r.GetComponentInParent<Game.WorldTag>()) continue;
                var slots = r.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                {
                    var source = slots[i];
                    if (!source || source.renderQueue > (int)RenderQueue.GeometryLast || source.HasProperty("_Foot")) continue;
                    if (!copies.TryGetValue(source, out var coat))
                    {
                        coat = Painted(source, Surface.Prop, bounds);
                        if (!coat) continue;
                        copies.Add(source, coat);
                        owner.owned.Add(coat);
                    }
                    slots[i] = coat;
                }
                r.sharedMaterials = slots;
            }
        }

        void Start()
        {
            var parts = new List<MeshRenderer>();
            var bounds = new Bounds();
            foreach (var r in GetComponentsInChildren<MeshRenderer>())
            {
                if (r.name == "contact shadow" || r.GetComponentInParent<FxEmitter>()) continue;
                if (parts.Count == 0) bounds = r.bounds; else bounds.Encapsulate(r.bounds);
                parts.Add(r);
            }
            if (parts.Count == 0) return;
            if (parts.Count == 1 && parts[0].name == "lantern glass")
            {
                bounds.Encapsulate(transform.position);
                bounds.Encapsulate(transform.position + Vector3.up * 1.05f);
            }
            foreach (var r in parts)
            {
                var slots = r.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                {
                    var m = Painted(slots[i], surface, bounds);
                    if (m) { slots[i] = m; owned.Add(m); }
                }
                r.sharedMaterials = slots;
            }
            var p = bounds.center; p.y = bounds.min.y;
            var diameter = Vector2.one * Mathf.Clamp(bounds.size.y * 1.08f, 1, 2.1f);
            if (surface == Surface.Dock)
            {
                // 12-23 (Claude): the pier's boards are flat and its long axis runs north–south; the lantern hangs at the shore, west of them.
                p = transform.position;
                Deck = new Bounds(p, new Vector3(HarbourKit.Wide * .97f, .04f, HarbourKit.Long)); decks.Add(this);
                p += new Vector3(-.04f, 0, .74f); diameter = new Vector2(1.24f, 1.76f);
            }
            if (surface == Surface.Fire) diameter = Vector2.one * Mathf.Max(bounds.size.x, bounds.size.z) * 1.88f;
            // 12-12 (QR, review round 9): OutdoorWeather attaches the shop windows. Centre the pool between Granny and the stall (.65 m east, 2.90 m south) 建议
            shop = surface == Surface.Windows && name == "C02_bld_shop_granny";
            if (shop)
            {
                // 12-12 (QT, precision round): The baked street has no ContactShadow components. Preserve the timber grain and use each plot's planted origin.
                var street = transform.parent.Find("示范街");
                if (street) foreach (Transform plot in street)
                    foreach (Transform part in plot)
                    {
                        if (part.name is not ("Bridge cedar" or "Cedar bark") || !part.TryGetComponent<MeshRenderer>(out var timber)) continue;
                        PaintedTimber.ApplyTo(timber);
                        var box = timber.bounds;
                        box.center = new Vector3(box.center.x, plot.position.y + box.extents.y, box.center.z);
                        GroundProp(part, box);
                    }
                p += new Vector3(.65f, 0, -2.90f);
                diameter = ShopSize;
            }
            if (shop || surface is Surface.Dock or Surface.Lamp or Surface.Fire)
            {
                var shader = Resources.Load<Shader>("Shaders/OutdoorGround");
                if (shader)
                {
                    bool fire = surface == Surface.Fire;
                    poolMaterial = new Material(shader) { name = fire ? "coal bed glow" : "lantern glow" };
                    poolMaterial.SetFloat("_Mode", fire ? 2 : 1);
                    // 12-06: the glow lights the boards and grass under it (multiply-add) instead of painting them orange
                    poolMaterial.SetFloat("_SrcBlend", (float)BlendMode.DstColor); poolMaterial.SetFloat("_DstBlend", (float)BlendMode.One);
                    // 12-07: night planks are dark (sRGB ~65), so a multiply-add barely moved them (GPT round 5: "warmth reads on the
                    // last paving stone, much less on the boards"). The dock's pools screen their glow instead (One, OneMinusSrcColor):
                    // a light lifts dark wood the most and never blows out pale stone 建议
                    // 12-12 (QR, review round 9): Screen amber onto dark paving like the dock, softer over the broad shop frontage (.12 gain) 建议
                    if (surface == Surface.Dock || streetLamp || shop)
                    {
                        poolMaterial.SetFloat("_SrcBlend", (float)BlendMode.One); poolMaterial.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcColor);
                        poolMaterial.SetFloat("_Gain", shop ? .12f : .14f);
                    }
                    if (Deck.size.z == 0 && !transform.GetComponentInParent<IslandTerrain>())
                    {
                        var terrain = FindAnyObjectByType<IslandTerrain>();
                        if (terrain && p.x >= 0 && p.x < terrain.Cols && -p.z >= 0 && -p.z < terrain.Rows)
                            p.y = Mathf.Max(p.y, terrain.SurfaceHeightAt(p.x, -p.z));
                    }
                    // 12-12 (QR, review round 9): Keep the wide decal out of the shop bounds used for doorway framing and contact shadows.
                    pool = GroundQuad(shop ? transform.parent : transform, shop ? "shop window pool" : fire ? "fire pool" : "lantern pool",
                        p + Vector3.up * .018f, diameter, poolMaterial);
                    if (shop) pool.enabled = false;
                    if (surface == Surface.Lamp)
                        pool.transform.rotation = Quaternion.FromToRotation(Vector3.up, lampGroundNormal) * pool.transform.rotation;
                    if (surface == Surface.Dock)
                    {
                        // brightest right beside the lantern
                        shorePool = GroundQuad(transform, "shore lantern pool", Deck.center + new Vector3(-.25f, .020f, 1.20f), new Vector2(.80f, .88f), poolMaterial);
                        // 12-07 night (GPT round 4 #6: "the lantern panes glow, but the boards beneath stay cool; distant crystals
                        // make a stronger beacon than the return dock"): one feathered patch across the path-to-plank join, on the
                        // ground just shoreward of the first boards, so the way back reads lit from the path 建议
                        var land = new Vector3(Deck.center.x - .42f, 0, Deck.max.z + .46f);
                        var ground = FindAnyObjectByType<IslandTerrain>();
                        land.y = (ground ? ground.SurfaceHeightAt(land.x, -land.z) : Deck.center.y) + .02f;
                        landPool = GroundQuad(transform, "landing lantern pool", land, new Vector2(2.4f, 1.6f), poolMaterial);
                    }
                }
            }
            ready = true;
            SetBurning(burning);
            // 12-12 (QR, review round 9): Keep the shop's single pool on the same light clock as the lanterns.
            enabled = shop || surface is Surface.Dock or Surface.Lamp;
        }

        internal static MeshRenderer GroundQuad(Transform parent, string label, Vector3 at, Vector2 size, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var collider = go.GetComponent<Collider>(); collider.enabled = false; Destroy(collider);
            go.name = label;
            go.transform.SetPositionAndRotation(at, Quaternion.Euler(90, 0, 0));
            go.transform.localScale = new Vector3(size.x, size.y, 1);
            go.transform.SetParent(parent, true);
            var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            return r;
        }

        // The battle lamp receives its painted surfaces in Start, after the arena is built.
        internal void SetTinSight(Vector4 tin)
        {
            foreach (var m in owned) m.SetVector("_ArenaTin", tin);
        }

        internal void SetBurning(bool on)
        {
            burning = on;
            if (!ready || (surface != Surface.Fire && surface != Surface.Lighthouse)) return;
            foreach (var m in owned) m.SetFloat("_Burning", on ? 1 : 0);
            if (pool) pool.enabled = on;
        }

        // 12-12 (QR, review round 9): One soft ellipsoid for Toon and FurShell. Pack inverse squared radii in w, sharing the depth radius vertically (.85 m, linear amber) 建议
        void ShopLight(bool on)
        {
            if (!shop) return;
            if (on)
            {
                var p = pool.transform.position;
                Shader.SetGlobalVector("_LingmuShopLight", new Vector4(p.x, p.y + .85f, p.z, 4 / (ShopSize.x * ShopSize.x)));
                Shader.SetGlobalVector("_LingmuShopTint", new Vector4(.38f, .21f, .085f, 4 / (ShopSize.y * ShopSize.y)));
            }
            else
            {
                Shader.SetGlobalVector("_LingmuShopLight", Vector4.zero);
                Shader.SetGlobalVector("_LingmuShopTint", Vector4.zero);
            }
        }

        // 12-12 (QR, review round 9): The window quad is a sibling. Hide it and clear the global fill when leaving town.
        void OnDisable()
        {
            if (shop && pool) pool.enabled = false;
            ShopLight(false);
        }

        // 12-12 (QR, review round 9): GameSession sets lamplight in Update, before the screenshot coroutines. Publish only on visibility changes.
        void Update()
        {
            bool visible = Shader.GetGlobalFloat("_LingmuLamplight") > .005f;
            // 12-12 (QR, review round 9): ContactShadow measures the original footprint in Start. Widen only the light afterwards. 12-23 (Claude): 2 -> 2.7, 5.2 m across: at night the town lives by its lamps
            if (streetLamp && pool && !widened)
            {
                pool.transform.localScale *= 2.7f;
                widened = true;
            }
            if (shop && pool && pool.enabled != visible) ShopLight(visible);
            if (pool) pool.enabled = visible;
            if (shorePool) shorePool.enabled = visible;
            if (landPool) landPool.enabled = visible;
        }

        void OnDestroy()
        {
            // 12-12 (QR, review round 9): Remove the sibling decal with its owner even if just the shop is removed.
            if (shop && pool) Destroy(pool.gameObject);
            decks.Remove(this);
            foreach (var m in owned) Destroy(m);
            if (poolMaterial) Destroy(poolMaterial);
        }
    }
}
