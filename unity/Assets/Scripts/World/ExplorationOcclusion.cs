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
        readonly List<Renderer> blockers = new List<Renderer>();
        readonly List<(Renderer renderer, Material[] original, Material[] faded)> ships = new List<(Renderer, Material[], Material[])>();
        readonly List<(Renderer renderer, Material original)> crowns = new List<(Renderer, Material)>();
        readonly Dictionary<Material, Material> leafMaterials = new Dictionary<Material, Material>();
        readonly Dictionary<Material, Color> hullColours = new Dictionary<Material, Color>();
        readonly List<(Renderer renderer, Bounds bounds)> nearby = new List<(Renderer, Bounds)>();
        Vector3 lastSample; float sampleIn;
        Ray sight; float sightLength;
        readonly HashSet<Renderer> crownSet = new HashSet<Renderer>();
        readonly RaycastHit[] hits = new RaycastHit[16];
        // 12-12 (QT, precision round): PropOcclusion supplies both actor planes. Retain the camera identity for map and cutaway guards.
        static readonly int Eye = Shader.PropertyToID("_LingmuOrbitEye");
        float opacity = 1;
        const float MaxBlockerWidth = 9f;
        bool fadedShip;

        public ExplorationOcclusion(Scene scene)
        {
            var leaves = Resources.Load<Shader>("SightlineLeaves");
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (r.gameObject.scene != scene || !(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
                if (r.name == "crown" && r.sharedMaterial && r.sharedMaterial.shader.name == "Lingmu/Leaves")
                {
                    blockers.Add(r); crownSet.Add(r);
                    if (!leaves) continue;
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
        }

        Material FadeMaterial(Material original)
        {
            if (!original) return null;
            var m = new Material(original);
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

        static bool Between(Renderer r, Ray ray, float distance, float padding)
        {
            if (!r || !r.enabled || !r.gameObject.activeInHierarchy) return false;
            var bounds = r.bounds; bounds.Expand(2 * padding);
            if (!bounds.IntersectRay(ray, out float entry) || entry >= distance) return false;
            if (padding > 0) return true;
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
            var delta = anchor - eye; float length = delta.magnitude - .18f;
            if (length <= 0) return false;
            var ray = new Ray(eye, delta);
            foreach (var part in nearby)
            {
                if (!part.renderer) continue;   // chopped since the last sample
                // 12-05 review: a crown across the hero's sightline is dithered open, so it cannot hide a label behind it.
                if (crownSet.Contains(part.renderer) && part.bounds.IntersectRay(sight, out float open) && open < sightLength) continue;
                if (part.bounds.IntersectRay(ray, out float d) && d < length && Between(part.renderer, ray, length, 0)) return true;
            }
            int count = Physics.RaycastNonAlloc(ray, hits, length, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var b = hits[i].collider.bounds;
                if (b.size.y >= .8f && Mathf.Max(b.size.x, b.size.z) >= .8f) return true;
            }
            return false;
        }

        public void Update(Vector3 eye, Vector3 hero, float dt)
        {
            sampleIn -= dt;
            if (sampleIn <= 0 || (hero - lastSample).sqrMagnitude > 1)
            {
                nearby.Clear(); lastSample = hero; sampleIn = .25f;
                foreach (var r in blockers)
                {
                    if (!r || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                    var bounds = r.bounds;
                    if (bounds.SqrDistance(hero) > 16 * 16) continue;
                    bounds.Expand(.35f); nearby.Add((r, bounds));
                }
            }
            Shader.SetGlobalVector(Eye, new Vector4(eye.x, eye.y, eye.z, 1));
            var line = hero - eye; var ray = new Ray(eye, line); float length = line.magnitude;
            // 12-12 (QT, precision round): Keep the original CPU ray for labels and the ship without publishing a second shader aim.
            sight = ray; sightLength = length;
            bool blocked = false;
            foreach (var ship in ships)
                if (Between(ship.renderer, ray, length, .32f)) { blocked = true; break; }
            float next = Mathf.MoveTowards(opacity, blocked ? .35f : 1, Mathf.Min(dt, .07f) * 2.6f);
            if (next == opacity) return;
            opacity = next; UseFadedShip(opacity < 1);
            foreach (var pair in hullColours)
            {
                var c = pair.Value; c.a *= opacity; pair.Key.color = c;
            }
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
        }
    }
}
