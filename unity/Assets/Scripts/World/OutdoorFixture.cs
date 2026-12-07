using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    // C13, C14 and the cottages each have one painted atlas. Light the glass on the original mesh.
    public sealed class OutdoorFixture : MonoBehaviour
    {
        public enum Surface { Stone, Dock, Lamp, Windows, Fire, Lighthouse }
        public Surface surface;
        [HideInInspector] public Vector3 lampGroundNormal = Vector3.up;
        readonly List<Material> owned = new List<Material>();
        Material poolMaterial;
        MeshRenderer pool, shorePool;
        bool ready, burning = true;
        internal Bounds Deck { get; set; }
        const float BoardSlope = .027f; // rise per metre along the imported C13 boards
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
            m.SetVector("_Foot", new Vector4(bounds.center.x, bounds.min.y, bounds.center.z, 0));
            m.SetVector("_InvSize", new Vector4(1/Mathf.Max(.01f,size.x), 1/Mathf.Max(.01f,size.y), 1/Mathf.Max(.01f,size.z), 0));
            m.SetFloat("_Role", (int)kind);
            // 12-06 (QB-9): houses are hollow; both sides drawn, the inside dim (Shaders/OutdoorSurface.shader)
            if (kind == Surface.Windows) m.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            return m;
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
            if (surface is Surface.Dock or Surface.Lamp or Surface.Fire)
            {
                var shader = Resources.Load<Shader>("Shaders/OutdoorGround");
                if (shader)
                {
                    bool fire = surface == Surface.Fire;
                    poolMaterial = new Material(shader) { name = fire ? "coal bed glow" : "lantern glow" };
                    poolMaterial.SetFloat("_Mode", fire ? 2 : 1);
                    // 12-06: the glow lights the boards and grass under it (multiply-add) instead of painting them orange
                    poolMaterial.SetFloat("_SrcBlend", (float)BlendMode.DstColor); poolMaterial.SetFloat("_DstBlend", (float)BlendMode.One);
                    if (Deck.size.z == 0 && !transform.GetComponentInParent<IslandTerrain>())
                    {
                        var terrain = FindAnyObjectByType<IslandTerrain>();
                        if (terrain && p.x >= 0 && p.x < terrain.Cols && -p.z >= 0 && -p.z < terrain.Rows)
                            p.y = Mathf.Max(p.y, terrain.SurfaceHeightAt(p.x, -p.z));
                    }
                    pool = GroundQuad(transform, fire ? "fire pool" : "lantern pool",
                        p + Vector3.up * .018f, diameter, poolMaterial, surface == Surface.Dock ? BoardSlope : 0);
                    if (surface == Surface.Lamp)
                        pool.transform.rotation = Quaternion.FromToRotation(Vector3.up, lampGroundNormal) * pool.transform.rotation;
                    if (surface == Surface.Dock)
                    {
                        var shore = Deck.center + new Vector3(-bounds.size.x * .12f, 0, bounds.size.z * .42f);
                        shore.y = DeckHeight(shore.z) + .018f;
                        shorePool = GroundQuad(transform, "shore lantern pool", shore,
                            new Vector2(Deck.size.x * .83f, bounds.size.z * .18f), poolMaterial, BoardSlope);
                    }
                }
            }
            ready = true;
            SetBurning(burning);
            enabled = surface is Surface.Dock or Surface.Lamp;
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

        internal void SetBurning(bool on)
        {
            burning = on;
            if (!ready || (surface != Surface.Fire && surface != Surface.Lighthouse)) return;
            foreach (var m in owned) m.SetFloat("_Burning", on ? 1 : 0);
            if (pool) pool.enabled = on;
        }

        void LateUpdate()
        {
            bool visible = Shader.GetGlobalFloat("_LingmuLamplight") > .005f;
            if (pool) pool.enabled = visible;
            if (shorePool) shorePool.enabled = visible;
        }
        void OnDestroy()
        {
            foreach (var m in owned) Destroy(m);
            if (poolMaterial) Destroy(poolMaterial);
        }
    }
}
