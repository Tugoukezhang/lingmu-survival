// TEMPORARY stand-ins for things that have no model yet (rocks C33/C34, the mist crystal, the lost bag, fog monsters,
// fox-fire wicks). Mist warnings use the shared expedition ring.
using System.Collections.Generic;
using UnityEngine;

namespace Lingmu.Game
{
    public static class Placeholder
    {
        static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();

        static Material Lit(string key, Color c, float smooth = 0.15f, Color? emit = null)
        {
            if (mats.TryGetValue(key, out var m) && m) return m;
            // glowing ones start from the emissive template in Resources, so the emission variant is in the build
            var tpl = emit != null ? Resources.Load<Material>("Materials/LitEmissive") : null;
            m = tpl ? new Material(tpl) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.name = key;
            m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth);
            if (emit != null) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emit.Value); }
            return mats[key] = m;
        }

        public static Material Transparent(Color c, bool unlit = true)
        {
            var tpl = unlit ? Resources.Load<Material>("Materials/TransparentUnlit") : null;   // transparent variant guaranteed in builds
            if (tpl) { var t = new Material(tpl); t.SetColor("_BaseColor", c); return t; }
            var m = new Material(Shader.Find(unlit ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit"));
            m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0);
            m.SetOverrideTag("RenderType", "Transparent"); m.renderQueue = 3000;
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha); m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha); m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetColor("_BaseColor", c);
            return m;
        }

        static GameObject Prim(PrimitiveType t, Transform parent, string name, Material m)
        {
            var g = GameObject.CreatePrimitive(t); g.name = name;
            Object.Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(parent, false);
            g.GetComponent<Renderer>().sharedMaterial = m;
            return g;
        }

        public static GameObject Rock(Transform parent, Vector3 at, int hash)
        {
            var root = new GameObject("rock"); root.transform.SetParent(parent, false); root.transform.position = at;
            var grey = Lit("rock", new Color(0.62f, 0.6f, 0.58f), 0.1f); var dark = Lit("rock2", new Color(0.5f, 0.49f, 0.5f), 0.1f);
            var a = Prim(PrimitiveType.Sphere, root.transform, "a", grey); a.transform.localScale = new Vector3(0.85f, 0.55f, 0.75f); a.transform.localPosition = new Vector3(0, 0.22f, 0);
            var b = Prim(PrimitiveType.Sphere, root.transform, "b", dark); b.transform.localScale = new Vector3(0.45f, 0.38f, 0.42f); b.transform.localPosition = new Vector3(0.3f, 0.15f, -0.18f);
            root.transform.rotation = Quaternion.Euler(0, hash % 360, 0);
            return root;
        }

        public static GameObject Crystal(Transform parent, Vector3 at, bool rare)
        {
            var root = new GameObject("crystal"); root.transform.SetParent(parent, false); root.transform.position = at;
            var m = Lit(rare ? "crystal-rare" : "crystal", rare ? new Color(0.75f, 0.6f, 1f) : new Color(0.55f, 0.85f, 0.95f), 0.85f, rare ? new Color(0.4f, 0.25f, 0.7f) : new Color(0.15f, 0.45f, 0.55f));
            for (int i = 0; i < 3; i++)
            {
                var c = Prim(PrimitiveType.Cube, root.transform, "shard", m);
                float h = i == 0 ? 0.8f : 0.5f;
                c.transform.localScale = new Vector3(0.22f, h, 0.22f);
                c.transform.localRotation = Quaternion.Euler(i == 0 ? 0 : 25, i * 120 + 20, i == 0 ? 0 : 15);
                c.transform.localPosition = new Vector3(i == 0 ? 0 : Mathf.Cos(i * 2.1f) * 0.18f, h * 0.45f, i == 0 ? 0 : Mathf.Sin(i * 2.1f) * 0.18f);
            }
            return root;
        }

        public static GameObject Sack(Transform parent, Vector3 at)
        {
            var root = new GameObject("lost bag"); root.transform.SetParent(parent, false); root.transform.position = at;
            var s = Prim(PrimitiveType.Sphere, root.transform, "sack", Lit("sack", new Color(0.78f, 0.6f, 0.38f), 0.1f)); s.transform.localScale = new Vector3(0.55f, 0.5f, 0.55f); s.transform.localPosition = new Vector3(0, 0.25f, 0);
            var t = Prim(PrimitiveType.Cylinder, root.transform, "tie", Lit("tie", new Color(0.85f, 0.3f, 0.25f))); t.transform.localScale = new Vector3(0.18f, 0.05f, 0.18f); t.transform.localPosition = new Vector3(0, 0.52f, 0);
            return root;
        }

        // 12-06 (质感大修 2, owner: "我看都是实体"): build the silhouette out of puffs; keep the card only for missing FX.
        public static GameObject FogMonster(Transform parent)
        {
            var root = new GameObject("fog monster"); root.transform.SetParent(parent, false);
            var smoke = World.FogSmoke.Available;
            var tex = smoke ? null : Resources.Load<Texture2D>("UI/Fx/fog_spirit");
            var tpl = tex ? Resources.Load<Material>("Materials/TransparentUnlit") : null;
            if (smoke) root.AddComponent<World.FogSmoke>().Build();
            else if (tex && tpl)
            {
                if (!mats.TryGetValue("fog-spirit-card", out var cardMat) || !cardMat)
                {
                    cardMat = new Material(tpl) { name = "fog spirit" };
                    cardMat.SetTexture("_BaseMap", tex); cardMat.SetColor("_BaseColor", new Color(1, 1, 1, 0.92f));
                    mats["fog-spirit-card"] = cardMat;
                }
                var card = World.FogSmoke.Quad(root.transform, "spirit", cardMat);
                card.transform.localScale = Vector3.one * 1.25f; card.gameObject.AddComponent<World.FaceCamera>();
            }
            // Lightweight ground aura decal (replaces per-monster realtime PointLight for mobile performance)
            var fxAdd = Resources.Load<Material>("Materials/FxAdd");
            if (fxAdd)
            {
                if (!mats.TryGetValue("fog-spirit-aura", out var auraMat) || !auraMat)
                {
                    auraMat = new Material(fxAdd) { name = "fog spirit aura" };
                    if (auraMat.HasProperty("_BaseColor")) auraMat.SetColor("_BaseColor", new Color(0.46f, 0.50f, 0.92f, 0.30f));
                    mats["fog-spirit-aura"] = auraMat;
                }
                var aura = World.FogSmoke.Quad(root.transform, "spirit aura", auraMat);
                aura.transform.localPosition = new Vector3(0, -0.78f, 0);
                aura.transform.localRotation = Quaternion.Euler(90, 0, 0);
                aura.transform.localScale = new Vector3(1.9f, 1.9f, 1);
            }
            return root;
        }

        public static GameObject Warning(Transform parent, Vector3 at, float radius) =>
            Lingmu.World.ExpeditionRing.Create(parent, "warning", at, radius, true).gameObject;
        public static void SetWarning(GameObject warning, float progress) =>
            warning.GetComponent<Lingmu.World.ExpeditionRing>().Show(1, progress);

        public static GameObject Wick(Transform parent, Vector3 at)
        {
            var g = Prim(PrimitiveType.Sphere, parent, "foxwick", Lit("wick", new Color(1f, 0.6f, 0.3f), 0.6f, new Color(2.2f, 0.9f, 0.3f)));
            g.transform.position = at + Vector3.up * 0.6f; g.transform.localScale = Vector3.one * 0.22f;
            var l = g.AddComponent<Light>(); l.type = LightType.Point; l.color = new Color(1f, 0.6f, 0.3f); l.range = 2; l.intensity = 1.2f; l.shadows = LightShadows.None;
            return g;
        }
    }
}
