// 12-12 (QS, review round 10): Test visual bounds without adding colliders or changing walkable space.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Lingmu.World
{
    internal sealed class PropOcclusion
    {
        // 12-12 (QS, review round 10): Keep the original slots and property block for a full return to batching.
        sealed class Part
        {
            public MeshRenderer renderer;
            public Material[] solid, cutout;
            public MaterialPropertyBlock previous;
            public float coverage = 1;
        }
        readonly List<Part> parts = new List<Part>();
        readonly Dictionary<Material, Material> copies = new Dictionary<Material, Material>();
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        readonly Shader shader = Resources.Load<Shader>("LingmuPropFade");
        static readonly int Coverage = Shader.PropertyToID("_LingmuPropCoverage");
        // 12-12 (QT, precision round): Send the two silhouettes once per camera update, including when coverage has settled.
        readonly Camera orbit = Camera.main;
        static readonly int HeroView = Shader.PropertyToID("_LingmuHeroView"), PetView = Shader.PropertyToID("_LingmuPetView");

        // 12-12 (QT, precision round): Camera-local metres and inverse radius keep the feather the same width through zoom. 建议
        Vector4 Subject(Vector3 centre, float radius)
        {
            if (!orbit) return Vector4.zero;
            var p = orbit.transform.InverseTransformPoint(centre);
            return p.z > 0 ? new Vector4(p.x, p.y, p.z, 1 / radius) : Vector4.zero;
        }

        // 12-12 (QS, review round 10): Cache large opaque meshes once. Exclude actors, the existing ship fade, wet ground and merged street meshes. 建议
        public PropOcclusion(Scene scene)
        {
            var root = GameObject.Find("Props");
            if (!shader || !root || root.scene != scene) return;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                var size = r.bounds.size;
                float width = Mathf.Max(size.x, size.z);
                if (size.y < .8f || width < .75f || width > 9f) continue;
                var m = r.sharedMaterial;
                if (!m || m.renderQueue > 2500 || r.transform == root.transform) continue;
                var owner = r.transform;
                while (owner.parent != root.transform) owner = owner.parent;
                if (owner.name is "airship" or "C05_airship" or "C13_dock" or "dock" ||
                    r.GetComponentInParent<Animator>() || r.GetComponentInParent<FxEmitter>()) continue;
                if (m.shader.name == "Lingmu/Outdoor Surface")
                {
                    if (m.GetFloat("_Role") != (int)OutdoorFixture.Surface.Windows) continue;
                }
                // 12-12 (QS, review round 10): Embedded tent materials can vary with the FBX importer.
                else if (owner.name is not ("C07_tent" or "tent") &&
                    m.shader.name is not ("Universal Render Pipeline/Lit" or "Universal Render Pipeline/Simple Lit")) continue;
                parts.Add(new Part { renderer = r });
            }
        }

        // 12-12 (QS, review round 10): Share opaque variants. Only touched renderers leave their normal material path.
        Material Cutout(Material source)
        {
            if (!source) return null;
            if (copies.TryGetValue(source, out var copy)) return copy;
            copy = new Material(shader);
            copy.CopyPropertiesFromMaterial(source);
            // 12-12 (QS, review round 10): Preserve legacy imported tent paint when its albedo still uses MainTex.
            if (!source.HasProperty("_BaseMap") && source.HasProperty("_MainTex"))
            {
                copy.SetTexture("_BaseMap", source.GetTexture("_MainTex"));
                copy.SetTextureScale("_BaseMap", source.GetTextureScale("_MainTex"));
                copy.SetTextureOffset("_BaseMap", source.GetTextureOffset("_MainTex"));
                if (source.HasProperty("_Color")) copy.SetColor("_BaseColor", source.GetColor("_Color"));
            }
            copies.Add(source, copy);
            return copy;
        }

        // 12-12 (QS, review round 10): A padded segment catches a grazing roof and handles an eye already inside it. Stop short of the subject. 建议
        static bool Between(Bounds bounds, Ray ray, float length) =>
            length > 0 && (bounds.Contains(ray.origin) || bounds.IntersectRay(ray, out float hit) && hit < length);

        // 12-12 (QS, review round 10): Cover head, lower body and the current pet with shared rays. Keep 30% of the pixels after .20 s. 建议
        public void Update(Vector3 eye, Vector3 feet, Game.CompanionActor pet, float dt)
        {
            const float padding = .24f, minimum = .30f, duration = .20f;
            Vector3 head = feet + Vector3.up * 1.12f - eye, body = feet + Vector3.up * .40f - eye;
            var coat = pet && pet.isActiveAndEnabled ? pet.transform.position + Vector3.up * (.5f * pet.BodySize.y) - eye : Vector3.zero;
            // 12-12 (QT, precision round): Share the actual off-centre hero and lead with rain, roof and leaf passes. 建议
            Shader.SetGlobalVector(HeroView, Subject(feet + Vector3.up * (Game.GameSession.HeroHeight * .54f), .48f));
            Shader.SetGlobalVector(PetView, coat == Vector3.zero ? Vector4.zero :
                Subject(eye + coat, Mathf.Max(.34f, .58f * Mathf.Max(pet.BodySize.x, pet.BodySize.y))));
            var headRay = new Ray(eye, head); var bodyRay = new Ray(eye, body); var petRay = new Ray(eye, coat);
            float high = head.magnitude - padding, low = body.magnitude - padding, lead = coat.magnitude - padding;
            float reach = Mathf.Max(low, lead) + padding;
            foreach (var part in parts)
            {
                var r = part.renderer;
                if (!r) continue;
                var b = r.bounds;
                bool blocked = false;
                if (r.enabled && r.gameObject.activeInHierarchy && b.SqrDistance(eye) <= reach * reach)
                {
                    b.Expand(2 * padding);
                    blocked = Between(b, headRay, high) || Between(b, bodyRay, low) || Between(b, petRay, lead);
                }
                float next = Mathf.MoveTowards(part.coverage, blocked ? minimum : 1, dt * ((1 - minimum) / duration));
                if (part.coverage == next) continue;
                if (part.coverage == 1)
                {
                    if (part.solid == null || part.solid[0] != r.sharedMaterial)
                    {
                        part.solid = r.sharedMaterials;
                        part.cutout = System.Array.ConvertAll(part.solid, Cutout);
                    }
                    if (r.HasPropertyBlock())
                    {
                        part.previous ??= new MaterialPropertyBlock();
                        r.GetPropertyBlock(part.previous);
                    }
                    else part.previous = null;
                    r.sharedMaterials = part.cutout;
                }
                part.coverage = next;
                if (next == 1) { Restore(part); continue; }
                r.GetPropertyBlock(block);
                block.SetFloat(Coverage, next);
                r.SetPropertyBlock(block);
            }
        }

        // 12-12 (QS, review round 10): Never leave a cutout on a disabled camera or destroy shared source assets.
        static void Restore(Part part)
        {
            part.renderer.sharedMaterials = part.solid;
            part.renderer.SetPropertyBlock(part.previous);
        }
        public void Dispose()
        {
            // 12-12 (QT, precision round): A photo camera must not inherit the previous orbit's face positions.
            Shader.SetGlobalVector(HeroView, Vector4.zero);
            Shader.SetGlobalVector(PetView, Vector4.zero);
            foreach (var part in parts)
                if (part.renderer && part.coverage < 1) Restore(part);
            foreach (var copy in copies.Values) Object.Destroy(copy);
        }
    }
}
