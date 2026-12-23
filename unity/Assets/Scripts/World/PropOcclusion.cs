// 12-13 (QU, review round 10): Use visual bounds for scenery that has walk footprints but no physics colliders.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Lingmu.World
{
    internal sealed class PropOcclusion
    {
        // 12-13 (QU, review round 10): Require two confirmed samples to open. Time the return between samples too. 建议
        internal const double Interval = .1;
        internal struct Hold
        {
            bool hit, open;
            double since;

            public void Sample(bool blocked, double now, bool instant = false)
            {
                if (instant) { hit = open = blocked; since = now; return; }
                if (blocked != hit) { hit = blocked; since = now; }
                else if (hit && now >= since + Interval) open = true;
            }

            public bool Active(double now)
            {
                if (!hit && now >= since + .25) open = false;
                return open;
            }
        }

        // 12-13 (QU, review round 10): One finite, padded segment per subject point, shared by props, wood, leaves and the ship. 建议
        const float H = Game.GameSession.HeroHeight, Radius = .15f * H, Lens = .5f * H;
        readonly struct Sight
        {
            readonly Ray ray;
            readonly float length;

            public Sight(Vector3 eye, Vector3 end)
            {
                Vector3 delta = end - eye;
                ray = new Ray(eye, delta);
                length = delta.magnitude - Radius;
            }

            public bool Hits(Bounds box) => length > 0 && (box.Contains(ray.origin) ||
                box.IntersectRay(ray, out float entry) && entry < length);

            // 12-13 (QU merge review): A crown fills the ellipsoid inside its box. Box corners beside the hero stripped trees that hid nothing. 建议
            public bool HitsBlob(Bounds box)
            {
                if (length <= 0) return false;
                var e = box.extents + Vector3.one * Radius;
                var o = Vector3.Scale(ray.origin - box.center, new Vector3(1 / e.x, 1 / e.y, 1 / e.z));
                var d = Vector3.Scale(ray.direction, new Vector3(1 / e.x, 1 / e.y, 1 / e.z));
                float a = Vector3.Dot(d, d), b = Vector3.Dot(o, d), c = Vector3.Dot(o, o) - 1;
                if (c <= 0) return true;
                float disc = b * b - a * c;
                if (disc < 0 || b > 0) return false;
                return (-b - Mathf.Sqrt(disc)) / a < length;
            }
        }

        // 12-13 (QU, review round 10): Share a level sill across a fused house, its wall liner and any separate roof pieces.
        sealed class Section
        {
            public Bounds bounds;
            public bool frame;
            // 12-13 (QW, owner feedback): The lab has scattered ornaments below the sill and no continuous foundation.
            public bool whole;
            public List<MeshRenderer> hangers;
            public float CutY => bounds.min.y + Radius;
        }

        // 12-13 (QU, review round 10): Swap only on a state change. Preserve cast shadows, property blocks and the original material slots.
        sealed class Part
        {
            public MeshRenderer renderer, trunk;
            // 12-13 (QW, owner feedback): A separate ground quad must follow the same held state, including map restores.
            public ContactShadow contact;
            public Section section;
            public List<Material> solid;
            public Material[] cut;
            public ShadowCastingMode shadows;
            public bool tree, crown, glass, hidden;
            public Hold hold;

            public void ShowCut(bool on)
            {
                if (hidden == on || !renderer) return;
                hidden = on;
                // 12-13 (QU, review round 10): OutdoorFixture may finish painting after registration. Fall back to a whole part if slots changed. 建议
                if (on && cut != null && (solid.Count == 0 || renderer.sharedMaterial != solid[0]))
                {
                    renderer.GetSharedMaterials(solid);
                    if (solid.Count == cut.Length)
                        for (int i = 0; i < cut.Length; ++i) Paint(cut[i], solid[i], section.CutY);
                }
                if (cut != null && solid.Count == cut.Length)
                {
                    if (on) renderer.sharedMaterials = cut;
                    else renderer.SetSharedMaterials(solid);
                }
                // 12-13 (QV, review round 11): A crown that stepped aside left its full ground shadow, a dark blob with nothing
                // above it (worst at night). Vegetation now leaves with its shadow; roofs keep theirs over the cut house.
                // 12-13 (QW, owner feedback): Take the entire lab out of the orbit view, including its low trim and cast shadow.
                else if (shadows == ShadowCastingMode.Off || crown || section?.whole == true) renderer.forceRenderingOff = on;
                else renderer.shadowCastingMode = on ? ShadowCastingMode.ShadowsOnly : shadows;
                // 12-13 (QW, owner feedback): The bells are siblings of Props. Hide their renderers without stopping the hinges or cues.
                if (section?.hangers != null)
                    foreach (var piece in section.hangers) if (piece) piece.forceRenderingOff = on;
                if (contact) contact.HideWithProp(on);
                // 12-13 (QU merge review): A bare trunk shows the branch stubs that sit inside the crown and reads as a dead tree.
                // The whole tree steps aside together. 建议
                if (trunk) trunk.forceRenderingOff = on;
            }
        }

        // 12-13 (QU, review round 10): Allocate the sight list and material copies at scene entry, never on a turn or a zoom. 建议
        readonly List<Part> parts = new List<Part>();
        readonly Dictionary<Renderer, Part> sections = new Dictionary<Renderer, Part>();
        // 12-13 (QW, owner feedback): The telescope is part of the lab mesh. Its anchor follows that mesh through cuts and restores.
        readonly (Game.Spot spot, Part owner) telescope;
        readonly List<Sight> sights;
        Bounds swept;
        readonly Game.HomeArea home;
        readonly Game.WildPet[] wild;
        readonly Camera orbit;
        Hold framing;
        public bool Nudge { get; private set; }

        // 12-13 (QU, review round 10): Use the actual camera for off-centre rain masks even while the sight samples are held.
        static readonly int HeroView = Shader.PropertyToID("_LingmuHeroView"), PetView = Shader.PropertyToID("_LingmuPetView");
        Vector4 Subject(Vector3 centre, float radius)
        {
            var p = orbit.transform.InverseTransformPoint(centre);
            return p.z > 0 ? new Vector4(p.x, p.y, p.z, 1 / radius) : Vector4.zero;
        }

        // 12-13 (QU, review round 10): Group the roof and walls even when a thin awning would fail the generic prop size test.
        static Transform Structure(Transform owner, Transform part)
        {
            string name = owner.name;
            if (name.Contains("_bld_") || name.StartsWith("bld_", System.StringComparison.Ordinal) ||
                name is "C07_tent" or "tent" or "C12_seedstand" or "seedstand") return owner;
            if (part.parent.name == "杂货铺遮阳货摊") return part.parent;
            return null;
        }

        // 12-13 (QU, review round 10): Scene trees already have a separate crown. Keep dock, actors, FX, paving and the ship on their own paths. 建议
        public PropOcclusion(Scene scene, Camera camera)
        {
            orbit = camera;
            var session = Game.GameSession.I;
            if (session && session.gameObject.scene == scene) home = session.Area as Game.HomeArea;
            wild = session && session.Area is Game.ExpeditionArea
                ? Object.FindObjectsByType<Game.WildPet>(FindObjectsSortMode.None) : System.Array.Empty<Game.WildPet>();
            sights = new List<Sight>(3 + (home ? home.transform.childCount : 0) + wild.Length);
            var root = GameObject.Find("Props");
            if (!root || root.scene != scene) return;
            var groups = new Dictionary<Transform, Section>();
            var pending = new List<(Part part, Transform structure)>();
            var shader = Resources.Load<Shader>("LingmuPropFade");
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                var m = r.sharedMaterial;
                if (!m || r.transform == root.transform ||
                    r.forceRenderingOff || r.shadowCastingMode == ShadowCastingMode.ShadowsOnly ||
                    r.name == "contact shadow" || r.GetComponentInParent<Animator>() || r.GetComponentInParent<FxEmitter>() ||
                    r.GetComponentInParent<Game.WorldTag>()) continue;
                // The paired columns are a single mesh. Their combined bounds include the empty doorway.
                if (r.transform.parent.name == "北桥风铃门") continue;
                var owner = r.transform;
                while (owner.parent != root.transform) owner = owner.parent;
                if (owner.name is "airship" or "C05_airship" or "C13_dock" or "dock") continue;
                // 12-13 (QV, review round 11): The lab's glowing crystals are transparent and stayed behind as floating shards
                // over the cut walls. Transparent pieces of a building now leave with it; free-standing ones are still ignored.
                bool glass = m.renderQueue > (int)RenderQueue.GeometryLast;
                if (glass && Structure(owner, r.transform) == null) continue;
                // 12-13 (QU merge review): The crown part owns its trunk. A second part on the same renderer would restore it alone.
                if (r.name != "crown" && r.transform.Find("crown")) continue;
                string paint = m.shader.name;
                bool crown = !glass && r.name == "crown" && (paint is "Lingmu/Leaves" or "Lingmu/SightlineLeaves" or "Lingmu/Kit Paint");
                bool foliage = crown || !glass && paint == "Lingmu/Foliage";
                var structure = foliage ? null : Structure(owner, r.transform);
                var b = r.bounds;
                if (!structure && !foliage)
                {
                    float width = Mathf.Max(b.size.x, b.size.z);
                    if (b.size.y < .8f || width < .75f || width > 9f) continue;
                    if (paint == "Lingmu/Outdoor Surface")
                    {
                        if (m.GetFloat("_Role") != (int)OutdoorFixture.Surface.Windows) continue;
                    }
                    else if (paint is not ("Universal Render Pipeline/Lit" or "Universal Render Pipeline/Simple Lit")) continue;
                }

                // 12-13 (QU, review round 10): Open the crown with its supporting wood. 12-13 (merge review): the trunk now goes with it. 建议
                var part = new Part { renderer = r, shadows = r.shadowCastingMode, crown = foliage, glass = glass };
                if (crown)
                {
                    part.tree = !m.HasProperty("_Bush") || m.GetFloat("_Bush") < .5f;
                    part.trunk = r.transform.parent.GetComponent<MeshRenderer>();
                    // 12-13 (QW, owner feedback): A hidden tree or bush must not leave its unlit root decal on the lawn.
                    part.contact = r.GetComponentInParent<ContactShadow>(true);
                }
                // 12-13 (QV, review round 11): Glow shards must not widen the building's sight box or move its sill.
                if (glass) { pending.Add((part, structure)); continue; }
                if (structure)
                {
                    if (!groups.TryGetValue(structure, out var group))
                    {
                        // 12-13 (QW, owner feedback): Keep the existing camera lift. Only the fused lab lacks a viable cut plane.
                        bool lab = structure.name is "C04_bld_lab" or "bld_lab";
                        group = new Section { bounds = b, whole = lab, frame = lab || (structure.name is "C12_seedstand" or "seedstand") };
                        if (lab) part.contact = structure.GetComponent<ContactShadow>();
                        if (session && session.Area is Game.TownArea town)
                        {
                            // 12-13 (QW, owner feedback): Read the existing point once. The interaction and its position stay with TownArea.
                            if (lab)
                                foreach (var spot in town.MapSpots())
                                    if (spot.kind == "telescope") { telescope = (spot, part); break; }
                            foreach (var (model, hinge) in town.EaveChimes)
                                if (structure.name.EndsWith(model, System.StringComparison.Ordinal))
                                    (group.hangers ??= new List<MeshRenderer>()).AddRange(hinge.GetComponentsInChildren<MeshRenderer>());
                        }
                        groups.Add(structure, group);
                    }
                    else group.bounds.Encapsulate(b);
                    part.section = group;
                    sections.Add(r, part);
                }
                parts.Add(part);
            }
            // 12-13 (QV, review round 11): A transparent piece wholly below the sill stays; one reaching above it leaves whole.
            foreach (var (part, structure) in pending)
            {
                // 12-13 (QW, owner feedback): A whole-building cut includes low glass as well.
                if (!groups.TryGetValue(structure, out var group) || (!group.whole && part.renderer.bounds.max.y <= group.CutY)) continue;
                part.section = group;
                sections.Add(part.renderer, part);
                parts.Add(part);
            }
            // 12-13 (QU, review round 10): Only pieces crossing the cut need a replacement. Pure roof parts use ShadowsOnly. 建议
            if (!shader) return;
            foreach (var part in parts)
            {
                // 12-13 (QW, owner feedback): Skip cut material allocation when no sill is drawn.
                if (part.section == null || part.section.whole || part.glass || part.renderer.bounds.min.y >= part.section.CutY) continue;
                part.solid = new List<Material>();
                part.renderer.GetSharedMaterials(part.solid);
                part.cut = new Material[part.solid.Count];
                for (int i = 0; i < part.cut.Length; ++i)
                {
                    if (!part.solid[i]) continue;
                    part.cut[i] = new Material(shader);
                    Paint(part.cut[i], part.solid[i], part.section.CutY);
                }
            }
        }

        // 12-13 (QU, review round 10): Keep legacy tent albedo and local surface settings on the low section.
        static void Paint(Material copy, Material source, float height)
        {
            if (!copy || !source) return;
            // 12-23 (Claude): a piece of the prop kit keeps its own paint; its shader knows the same cut.
            bool kit = source.shader.name == "Lingmu/Kit Paint";
            if (kit) copy.shader = source.shader;
            copy.CopyPropertiesFromMaterial(source);
            if (kit) copy.EnableKeyword("_SLICE");
            if (!source.HasProperty("_BaseMap") && source.HasProperty("_MainTex"))
            {
                copy.SetTexture("_BaseMap", source.GetTexture("_MainTex"));
                copy.SetTextureScale("_BaseMap", source.GetTextureScale("_MainTex"));
                copy.SetTextureOffset("_BaseMap", source.GetTextureOffset("_MainTex"));
                if (source.HasProperty("_Color")) copy.SetColor("_BaseColor", source.GetColor("_Color"));
            }
            copy.SetFloat("_LingmuCutY", height);
            // 12-13 (QV, review round 11): Single-sided walls left an empty shell once the roof went. The cut copy draws its
            // inner faces as a dim interior (LingmuPropFade back-face branch), like a dollhouse section. 建议
            copy.SetFloat("_Cull", 0);
        }

        // 12-13 (QU, review round 10): The head and chest rays sweep the same clearance through collider-free render bounds. 建议
        void Aim(Vector3 eye, Vector3 end)
        {
            swept.Encapsulate(end);
            sights.Add(new Sight(eye, end));
        }

        internal bool Blocks(Bounds b) => Blocks(b, sights.Count);

        // 12-13 (QU merge review): Trees answer only to the hero and the lead. Yard and wild pets behind a crown stripped whole groves. 建议
        bool Blocks(Bounds b, int count)
        {
            if (!swept.Intersects(b)) return false;
            b.Expand(2 * Radius);
            for (int i = 0; i < count; ++i) if (sights[i].Hits(b)) return true;
            return false;
        }
        int core;

        bool BlocksBlob(Bounds b)
        {
            if (!swept.Intersects(b)) return false;
            for (int i = 0; i < core; ++i) if (sights[i].HitsBlob(b)) return true;
            return false;
        }

        // 12-13 (QU, review round 10): Protect only nearby, on-screen pets. A distant encounter must not strip a whole path of trees. 建议
        void Pet(Vector3 eye, Vector3 centre, bool lead = false)
        {
            var view = orbit.WorldToViewportPoint(centre);
            if (view.z > 0 && (lead || view.z <= 4 * H) && view.x >= 0 && view.x <= 1 && view.y >= 0 && view.y <= 1)
                Aim(eye, centre);
        }

        // 12-13 (QU, review round 10): Test the unadjusted boom to prevent hunting. Ignore roofs already below the boots at steep pitches. 建议
        static bool Crowds(Bounds b, Vector3 feet, Vector3 back, float reach, float rise)
        {
            var d = b.center - feet;
            float along = Vector3.Dot(d, back);
            float half = Mathf.Max(b.extents.x, b.extents.z);
            float side = Mathf.Abs(d.x * back.z - d.z * back.x);
            return along > reach * .3f && along < reach + half &&
                (b.max.y + Radius - feet.y) * reach >= rise * Mathf.Max(0, along - half) &&
                side < half + Mathf.Max(Radius, (reach - along) * .5f);
        }

        // 12-13 (QU, review round 10): Restrict the farm trigger to its actual layout, including the near edge where the player waters the field. 建议
        bool ByField(Vector3 feet)
        {
            if (!home || home.Layout == null) return false;
            var f = home.Layout.FarmRect;
            return feet.x >= f.x - H && feet.x <= f.x + f.w + H && -feet.z >= f.y - H && -feet.z <= f.y + f.h + H;
        }

        // 12-13 (QU, review round 10): Sample after camera placement. Keep the rain uniforms current between ten-hertz samples. 建议
        public void Update(Vector3 feet, Vector3 originalEye, Game.CompanionActor pet, bool sample, double now, bool instant = false)
        {
            Vector3 eye = orbit.transform.position;
            bool lead = pet && pet.isActiveAndEnabled;
            Vector3 coat = lead ? pet.transform.position + Vector3.up * (.5f * pet.BodySize.y) : Vector3.zero;
            Shader.SetGlobalVector(HeroView, Subject(feet + Vector3.up * (H * .54f), .48f));
            Shader.SetGlobalVector(PetView, lead ? Subject(coat, Mathf.Max(.34f, .58f * Mathf.Max(pet.BodySize.x, pet.BodySize.y))) : Vector4.zero);
            if (sample)
            {
                sights.Clear();
                swept = new Bounds(eye, Vector3.zero);
                Aim(eye, feet + Vector3.up * (.84f * H));
                Aim(eye, feet + Vector3.up * (.55f * H));
                if (lead) Pet(eye, coat, true);
                core = sights.Count;

                // 12-13 (QU, review round 10): Yard actors can be replaced on a lead swap. Read the current direct children only in close-ups. 建议
                if ((eye - feet).sqrMagnitude < 16 * H * H)
                {
                    if (home)
                    {
                        var yard = home.transform;
                        for (int i = 0; i < yard.childCount; ++i)
                            if (yard.GetChild(i).TryGetComponent<Game.CompanionActor>(out var a) && a != pet && a.isActiveAndEnabled)
                                Pet(eye, a.transform.position + Vector3.up * (.5f * a.BodySize.y));
                    }
                    foreach (var animal in wild)
                        if (animal && animal.isActiveAndEnabled && animal.gameObject.scene == orbit.gameObject.scene)
                            Pet(eye, animal.transform.position + Vector3.up * .32f);
                }
                swept.Expand(2 * Radius);

                // 12-13 (QU, review round 10): Catch the lab at the shoulder and the seed-stand beam at the boots before they cover a face.
                Vector3 chest = feet + Vector3.up * (.55f * H);
                Vector3 back = originalEye - feet;
                float rise = back.y; back.y = 0;
                float reach = back.magnitude;
                back.Normalize();
                bool field = ByField(feet), lift = false;
                // 12-13 (QV, review round 11): The tree or rock the hero is about to work stays in view; an axe swung at an
                // empty spot read as a bug. 建议
                var session = Game.GameSession.I;
                var spot = session && session.Area != null ? session.CurrentSpot() : null;
                var work = spot != null ? session.Area.ViewOf(spot) : null;
                foreach (var part in parts)
                {
                    var r = part.renderer;
                    bool hit = false;
                    if (r && r.enabled && r.gameObject.activeInHierarchy)
                    {
                        var b = part.section != null ? part.section.bounds : r.bounds;
                        bool crowded = (part.section?.frame == true || field && part.tree) && Crowds(b, feet, back, reach, rise);
                        lift |= crowded;
                        // 12-13 (QU merge review): A crown or trunk the boom brushes past filled a frame corner with flat blocks.
                        // Open scenery within half a hero height of the lens as well. 建议
                        hit = (crowded && part.section != null) || b.SqrDistance(eye) < Lens * Lens ||
                            (part.tree ? BlocksBlob(b) || part.trunk && part.trunk.enabled && BlocksBlob(part.trunk.bounds) : Blocks(b) ||
                            part.trunk && part.trunk.enabled && Blocks(part.trunk.bounds));
                        // 12-13 (QU merge review): The hero inside a merged frame (the north chime gate's two posts) is passing through it.
                        // Its box held the sightline, so the posts vanished under a floating beam. Frames the hero stands in stay. 建议
                        if (hit && part.section == null && !part.tree)
                        {
                            var frame = b; frame.Expand(2 * Radius);
                            if (frame.Contains(chest)) hit = false;
                        }
                        // The final hit loses its prompt before the axe lands. Keep the reacting
                        // trunk and crown together, including the last swing and the whole fall.
                        if (hit && ((work && r.transform.IsChildOf(work.transform)) || r.GetComponentInParent<HitReaction>()))
                        {
                            part.hold.Sample(false, now, true);
                            continue;
                        }
                    }
                    part.hold.Sample(hit, now, instant);
                }
                framing.Sample(lift, now, instant);
            }
            Nudge = framing.Active(now);
            foreach (var part in parts) part.ShowCut(part.hold.Active(now));
        }

        // 12-13 (QW, owner feedback): The facility anchor adds only height to the original point. Do not mask neighbouring actors.
        public bool HidesTelescope(Vector3 anchor) => telescope.spot != null && telescope.owner.hidden &&
            anchor.x == telescope.spot.pos.x && anchor.z == telescope.spot.pos.z;

        // 12-13 (QU, review round 10): A remaining sill can only hide a low label. A shadow-only crown never hides one.
        public bool VisibleBounds(Renderer r, ref Bounds bounds)
        {
            if (r.forceRenderingOff || r.shadowCastingMode == ShadowCastingMode.ShadowsOnly) return false;
            if (sections.TryGetValue(r, out var part) && part.hidden)
            {
                var top = bounds.max; top.y = part.section.CutY;
                if (top.y <= bounds.min.y) return false;
                bounds.max = top;
            }
            return true;
        }

        // 12-13 (QU, review round 10): The map uses the whole scene, including the correct original shadow flags.
        public void MapCapture(bool takingPhoto)
        {
            double now = Time.unscaledTimeAsDouble;
            foreach (var part in parts) part.ShowCut(!takingPhoto && part.hold.Active(now));
        }

        // 12-13 (QU, review round 10): Restore on camera loss without overwriting any live actor or weather overrides.
        public void Dispose()
        {
            Shader.SetGlobalVector(HeroView, Vector4.zero);
            Shader.SetGlobalVector(PetView, Vector4.zero);
            foreach (var part in parts)
            {
                part.ShowCut(false);
                if (part.cut != null) foreach (var m in part.cut) if (m) Object.Destroy(m);
            }
        }
    }
}
