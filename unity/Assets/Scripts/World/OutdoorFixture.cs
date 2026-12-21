using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    // C13, C14 and the cottages each have one painted atlas. Light the glass on the original mesh.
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
        const float BoardSlope = .027f; // rise per metre along the imported C13 boards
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
                at.y = Mathf.Max(at.y, f.DeckHeight(at.z) + .05f);   // on the boards, not under the first plank
                return;
            }
        }
        internal float DeckHeight(float z) => Deck.center.y +
            (surface == Surface.Dock ? BoardSlope * (z - Deck.center.z) : 0);

        public static OutdoorFixture Attach(GameObject root, Surface kind)
        {
            var fixture = root.GetComponent<OutdoorFixture>() ?? root.AddComponent<OutdoorFixture>();
            fixture.surface = kind;
            return fixture;
        }

        internal static Material Painted(Material original, Surface kind, Bounds bounds)
        {
            var shader = Resources.Load<Shader>("Shaders/OutdoorSurface");
            if (!original || !shader) return null;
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
                // C13's boards climb slightly towards the shore. Both scenes place its long axis north–south.
                p.y += .1955f * bounds.size.z;
                Deck = new Bounds(p, new Vector3(bounds.size.x * .63f, .04f, bounds.size.z * .90f));
                p.x += bounds.size.x * .14f;
                p.z += bounds.size.z * .17f;
                p.y = DeckHeight(p.z);
                diameter = new Vector2(Deck.size.x, bounds.size.z * .43f);
                decks.Add(this); LanternBracket();
            }
            else if (surface == Surface.Lamp && Deck.size.z > 0)
            {
                // The unbound expedition dock uses six flat planks and a single mooring lamp.
                diameter = new Vector2(Deck.size.x * .88f, Deck.size.z * .46f);
                p.x = Mathf.Clamp(p.x, Deck.min.x + diameter.x * .5f, Deck.max.x - diameter.x * .5f);
                p.z = Mathf.Clamp(p.z, Deck.min.z + diameter.y * .5f, Deck.max.z - diameter.y * .5f);
                p.y = Deck.center.y;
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
                        p + Vector3.up * .018f, diameter, poolMaterial, surface == Surface.Dock ? BoardSlope : 0);
                    if (shop) pool.enabled = false;
                    if (surface == Surface.Lamp)
                        pool.transform.rotation = Quaternion.FromToRotation(Vector3.up, lampGroundNormal) * pool.transform.rotation;
                    if (surface == Surface.Dock)
                    {
                        var shore = Deck.center + new Vector3(-bounds.size.x * .12f, 0, bounds.size.z * .42f);
                        shore.y = DeckHeight(shore.z) + .018f;
                        shorePool = GroundQuad(transform, "shore lantern pool", shore,
                            new Vector2(Deck.size.x * .83f, bounds.size.z * .18f), poolMaterial, BoardSlope);
                        // 12-07 night (GPT round 4 #6: "the lantern panes glow, but the boards beneath stay cool; distant crystals
                        // make a stronger beacon than the return dock"): one feathered patch across the path-to-plank join, on the
                        // ground just shoreward of the first boards, so the way back reads lit from the path 建议
                        var land = new Vector3(shore.x, 0, Deck.max.z + bounds.size.z * .09f);
                        var ground = FindAnyObjectByType<IslandTerrain>();
                        land.y = (ground ? ground.SurfaceHeightAt(land.x, -land.z) : DeckHeight(Deck.max.z)) + .02f;
                        landPool = GroundQuad(transform, "landing lantern pool", land,
                            new Vector2(Deck.size.x * 1.3f, bounds.size.z * .26f), poolMaterial);
                    }
                }
            }
            ready = true;
            SetBurning(burning);
            // 12-12 (QR, review round 9): Keep the shop's single pool on the same light clock as the lanterns.
            enabled = shop || surface is Surface.Dock or Surface.Lamp;
        }

        internal static MeshRenderer GroundQuad(Transform parent, string label, Vector3 at, Vector2 size, Material material, float slope = 0)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var collider = go.GetComponent<Collider>(); collider.enabled = false; Destroy(collider);
            go.name = label;
            go.transform.SetPositionAndRotation(at, Quaternion.Euler(90 - Mathf.Atan(slope) * Mathf.Rad2Deg, 0, 0));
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
            // 12-12 (QR, review round 9): ContactShadow measures the original footprint in Start. Double only the light afterwards (3.89 m diameter) 建议
            if (streetLamp && pool && !widened)
            {
                pool.transform.localScale *= 2;
                widened = true;
            }
            if (shop && pool && pool.enabled != visible) ShopLight(visible);
            if (pool) pool.enabled = visible;
            if (shorePool) shorePool.enabled = visible;
            if (landPool) landPool.enabled = visible;
        }
        // 12-07 (GPT review: "the left lantern has no visible support"): C13's second lantern hangs in the air beside the
        // mooring post. A short side arm off the post, a brace under it and a hook carry it. Points are fractions of the
        // model's own box (Blender listing of C13's parts: post centre .07 along / .645 across, the loose lantern's loop top
        // .035 / .365 / .75 up). The mesh keeps Blender's axes under a turned node: along = x, across = y, up = -z
        // (checked against the two lamp pools below, which sit under the lanterns).
        void LanternBracket()
        {
            MeshFilter body = null;
            foreach (var mf in GetComponentsInChildren<MeshFilter>())
                if (mf.sharedMesh && (!body || mf.sharedMesh.vertexCount > body.sharedMesh.vertexCount)) body = mf;
            if (!body) return;
            var mb = body.sharedMesh.bounds;
            Vector3 At(float along, float across, float up) => body.transform.TransformPoint(new Vector3(
                Mathf.Lerp(mb.min.x, mb.max.x, along), Mathf.Lerp(mb.min.y, mb.max.y, across), Mathf.Lerp(mb.max.z, mb.min.z, up)));
            Vector3 post = At(.07f, .645f, .775f), loop = At(.035f, .365f, .75f), tip = new Vector3(loop.x, post.y, loop.z);
            var flat = tip - post; float reach = flat.magnitude;
            if (reach < .05f) return;
            var dir = flat / reach;
            var holder = new GameObject("lantern bracket").transform;   // world-aligned, so the bars are sized in metres
            holder.SetParent(transform, true);
            var wood = new Color(.40f, .27f, .18f);   // 建议: the post's dark cedar
            Bar(holder, "arm", post - dir * .04f, tip + dir * .05f, .065f, wood);
            Bar(holder, "brace", post + Vector3.down * .20f, post + dir * (reach * .45f) + Vector3.down * .02f, .045f, wood);
            // 12-07 (GPT re-review "the hoop still reads detached beneath the new arm"): the arm sits just above the hoop and a
            // stout hook reaches into it
            Bar(holder, "hook", tip, loop + Vector3.down * .02f, .028f, new Color(.24f, .21f, .19f));
        }
        static void Bar(Transform parent, string name, Vector3 a, Vector3 b, float thick, Color c)
        {
            var g = PropFx.Piece(parent, name, (a + b) * .5f, new Vector3(thick, thick, (b - a).magnitude), c);
            g.transform.rotation = Quaternion.LookRotation(b - a, Mathf.Abs((b - a).normalized.y) > .9f ? Vector3.forward : Vector3.up);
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
