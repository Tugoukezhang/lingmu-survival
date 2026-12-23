using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Lingmu.World
{
    // Most imported island props only block the walk map. Their visual bounds also work without physics colliders.
    internal sealed class ExplorationOcclusion
    {
        // 12-13 (QU, review round 10): Share the actor segments and actual visible sections with ship and label checks.
        readonly PropOcclusion props;
        PropOcclusion.Hold hull;
        readonly List<Renderer> blockers = new List<Renderer>();
        readonly List<(Renderer renderer, Material[] original, Material[] faded)> ships = new List<(Renderer, Material[], Material[])>();
        readonly List<(Renderer renderer, Material original)> crowns = new List<(Renderer, Material)>();
        readonly Dictionary<Material, Material> leafMaterials = new Dictionary<Material, Material>();
        readonly Dictionary<Material, Color> hullColours = new Dictionary<Material, Color>();
        readonly List<Material> dotted = new List<Material>();                    // 12-23 (Claude): the kit's paint thins out in dots, its depth stays right
        static readonly int Fade = Shader.PropertyToID("_Fade");
        // 12-13 (QU, review round 10): Reuse one broad phase across all labels, including newly placed colliders. 建议
        readonly List<(Renderer renderer, Bounds bounds)> nearby;
        readonly Collider[] colliders = new Collider[16];
        int colliderFrame = -1, colliderCount;
        static readonly int Eye = Shader.PropertyToID("_LingmuOrbitEye");
        float opacity = 1;
        const float MaxBlockerWidth = 9f;
        bool fadedShip;

        // 12-13 (QU, review round 10): Keep the crown's existing weather shader swap independent of its visibility.
        public ExplorationOcclusion(Scene scene, PropOcclusion props)
        {
            this.props = props;
            var leaves = Resources.Load<Shader>("SightlineLeaves");
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (r.gameObject.scene != scene || !(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
                if (r.name == "crown" && r.sharedMaterial && r.sharedMaterial.shader.name is "Lingmu/Leaves" or "Lingmu/Kit Paint")
                {
                    // 12-13 (QU, review round 10): Shadow-only crowns drop out of the same visibility check as wood.
                    blockers.Add(r);
                    if (!leaves || r.sharedMaterial.shader.name != "Lingmu/Leaves") continue;     // the kit's crowns keep the paint they share
                    var original = r.sharedMaterial;
                    if (!leafMaterials.TryGetValue(original, out var mat))
                    {
                        mat = new Material(original) { shader = leaves };
                        leafMaterials.Add(original, mat);
                    }
                    crowns.Add((r, original)); r.sharedMaterial = mat;
                    continue;
                }
                bool ship = false, scenery = false;
                for (var t = r.transform; t; t = t.parent)
                {
                    string name = t.name;
                    if (name == "airship" || name == "C05_airship")
                    {
                        ship = true; break;
                    }
                    scenery |= name is "Props" or "Room" or "Furniture" || name.StartsWith("C0", StringComparison.Ordinal) || name.Contains("_bld_");
                }
                if (ship)
                {
                    var originals = r.sharedMaterials;
                    ships.Add((r, originals, Array.ConvertAll(originals, FadeMaterial)));
                    blockers.Add(r);
                }
                else
                {
                    // Merged dressing (the town street bakes one mesh per material) and ground-sized pieces span the
                    // whole area, so a bounds test would hide every label. Only house-sized props block.
                    // Town residents are placed under "Props" too; a body must never hide its own name.
                    var size = r.bounds.size; float wide = Mathf.Max(size.x, size.z);
                    // A canopy tree's trunk (it carries the "crown" child) is mostly air between bare branches; its crown blocks instead.
                    if (scenery && r is MeshRenderer && !r.GetComponentInParent<Animator>() && !r.transform.Find("crown") &&
                        size.y > .8f && wide > .75f && wide < MaxBlockerWidth) blockers.Add(r);
                }
            }
            // 12-13 (QU, review round 10): Reserve the largest possible neighbourhood once.
            nearby = new List<(Renderer, Bounds)>(blockers.Count);
        }

        Material FadeMaterial(Material original)
        {
            if (!original) return null;
            var m = new Material(original);
            if (original.shader.name == "Lingmu/Kit Paint") { m.EnableKeyword("_FADE"); dotted.Add(m); return m; }
            if (!m.HasProperty("_Surface"))
            {
                var template = Resources.Load<Material>("Materials/LitEmissive");
                if (template) m.shader = template.shader;
                m.mainTexture = original.mainTexture; m.color = original.color;
            }
            m.SetFloat("_Surface", 1); m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha); m.SetFloat("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.SetOverrideTag("RenderType", "Transparent"); m.renderQueue = (int)RenderQueue.Transparent;
            m.SetShaderPassEnabled("DepthOnly", false); m.SetShaderPassEnabled("DepthNormals", false);
            hullColours.Add(m, m.color);
            return m;
        }

        // 12-13 (QU, review round 10): Reject hidden renderers and shorten the box to the still-visible foundation before the local test.
        bool Between(Renderer r, Ray ray, float distance)
        {
            if (!r || !r.enabled || !r.gameObject.activeInHierarchy) return false;
            var bounds = r.bounds;
            if (!props.VisibleBounds(r, ref bounds) || !bounds.IntersectRay(ray, out float entry) || entry >= distance) return false;
            // Re-test in model space so a turned house or balloon does not hide labels in its AABB corners.
            var inverse = r.worldToLocalMatrix;
            var local = new Ray(inverse.MultiplyPoint3x4(ray.origin), inverse.MultiplyVector(ray.direction));
            // An eye inside the box (under eaves, or the camera grazing a wall) sees through its culled back faces.
            if (r.localBounds.Contains(local.origin)) return false;
            return r.localBounds.IntersectRay(local, out float localHit) &&
                (r.localToWorldMatrix.MultiplyPoint3x4(local.GetPoint(localHit)) - ray.origin).sqrMagnitude < distance * distance;
        }

        public bool Blocks(Vector3 eye, Vector3 anchor)
        {
            // 12-13 (QW, owner feedback): A hidden lab no longer blocks rays, but its own telescope must not float in empty space.
            if (props.HidesTelescope(anchor)) return true;
            var delta = anchor - eye; float length = delta.magnitude - .18f;
            if (length <= 0) return false;
            var ray = new Ray(eye, delta);
            // 12-13 (QU, review round 10): Use what the player actually sees throughout the clear delay, including the original ship label blocker.
            foreach (var part in nearby)
                if (part.bounds.IntersectRay(ray, out float d) && d < length && Between(part.renderer, ray, length)) return true;

            // 12-13 (QU, review round 10): Dynamic box blockers can appear between samples. One non-allocating overlap replaces every label raycast. 建议
            if (colliderFrame != Time.frameCount)
            {
                colliderFrame = Time.frameCount;
                colliderCount = Physics.OverlapSphereNonAlloc(eye, 16, colliders, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            }
            for (int i = 0; i < colliderCount; ++i)
            {
                var c = colliders[i];
                if (!c || !c.enabled || !c.gameObject.activeInHierarchy) continue;
                var b = c.bounds;
                float wide = Mathf.Max(b.size.x, b.size.z);
                if (b.size.y >= .8f && wide >= .8f && wide < MaxBlockerWidth && !b.Contains(eye) &&
                    b.IntersectRay(ray, out float hit) && hit < length) return true;
            }
            return false;
        }

        // 12-13 (QU, review round 10): Use the same confirmed sightlines for the whole airship. Keep the existing transparent hull and smooth alpha. 建议
        public void Update(Vector3 eye, Vector3 hero, bool sample, double now, float dt)
        {
            if (sample)
            {
                nearby.Clear();
                foreach (var r in blockers)
                {
                    if (!r || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                    var bounds = r.bounds;
                    if (bounds.SqrDistance(hero) > 16 * 16) continue;
                    bounds.Expand(.35f); nearby.Add((r, bounds));
                }
                bool blocked = false;
                foreach (var ship in ships)
                {
                    var r = ship.renderer;
                    if (r && r.enabled && r.gameObject.activeInHierarchy && props.Blocks(r.bounds)) { blocked = true; break; }
                }
                hull.Sample(blocked, now);
            }
            Shader.SetGlobalVector(Eye, new Vector4(eye.x, eye.y, eye.z, 1));
            float next = Mathf.MoveTowards(opacity, hull.Active(now) ? .26f : 1, Mathf.Min(dt, .07f) * 2.6f);
            if (next == opacity) return;
            opacity = next; UseFadedShip(opacity < 1);
            foreach (var pair in hullColours)
            {
                var c = pair.Value; c.a *= opacity; pair.Key.color = c;
            }
            foreach (var m in dotted) m.SetFloat(Fade, opacity);
        }

        public void UseFadedShip(bool on)
        {
            on &= opacity < 1;
            if (on == fadedShip) return;
            fadedShip = on;
            foreach (var ship in ships)
                if (ship.renderer) ship.renderer.sharedMaterials = on ? ship.faded : ship.original;
        }

        public void Dispose()
        {
            Shader.SetGlobalVector(Eye, Vector4.zero);
            UseFadedShip(false);
            foreach (var crown in crowns) if (crown.renderer) crown.renderer.sharedMaterial = crown.original;
            foreach (var mat in leafMaterials.Values) Object.Destroy(mat);
            foreach (var mat in hullColours.Keys) Object.Destroy(mat);
            foreach (var mat in dotted) Object.Destroy(mat);
        }
    }
}
