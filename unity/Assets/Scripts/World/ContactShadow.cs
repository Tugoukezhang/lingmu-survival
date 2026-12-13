// 12-12 (QT, precision round): Dynamic feet follow the movers in Update before captures. Static props build their blob once at runtime.
using UnityEngine;
using Lingmu.Game;

namespace Lingmu.World
{
    [DefaultExecutionOrder(180)]
    public class ContactShadow : MonoBehaviour
    {
        static Material roundShadow, boxShadow, roundCore, boxCore;

        public bool staticProp;
        public float scaleMult = 0.85f;
        Transform quad, feet;
        static IslandTerrain island;
        OutdoorWeather weather;
        float lift;
        // 12-13 (QU, review round 10): Retain just the solid footprint measured before attaching any blob or light.
        Bounds bakedFoot;

        public static ContactShadow Add(GameObject model)
        {
            if (!model) return null;
            // SwapHero places a rig inside a player that already owns a foot shadow.
            var mover = model.GetComponentInParent<Player.PlayerMover>();
            if (mover && mover.gameObject != model && mover.TryGetComponent<ContactShadow>(out var playerShadow))
                return playerShadow;
            var cs = model.GetComponent<ContactShadow>() ?? model.AddComponent<ContactShadow>();
            cs.staticProp = false; cs.scaleMult = 0.85f;
            if (Application.isPlaying) cs.EnsureQuad();
            return cs;
        }

        public static ContactShadow AddStatic(GameObject model, float mult = 0.82f)
        {
            if (!model) return null;
            var cs = model.GetComponent<ContactShadow>() ?? model.AddComponent<ContactShadow>();
            cs.staticProp = true; cs.scaleMult = mult;
            if (Application.isPlaying) cs.EnsureQuad();
            return cs;
        }

        void Start() => EnsureQuad();

        void EnsureQuad()
        {
            if (quad) return;
            var session = GameSession.I;
            if (session && !session.indoor && session.gameObject.scene == gameObject.scene)
            {
                weather = session.GetComponent<OutdoorWeather>();
                if (!island || island.gameObject.scene != gameObject.scene) island = FindAnyObjectByType<IslandTerrain>();
            }
            // 12-12 (QR, review round 9): Measure the planted C41 mesh. The replacement crown's billboard padding reaches below the turf.
            // 12-13 (QW, owner feedback): Size tree contact from the planted trunk, independent of billboard padding and yaw.
            string plant = staticProp ? Foliage.KindOf(name) : null;
            bool bush = plant == "bush", tree = plant is "tree" or "pine";
            // 12-12 (QT, precision round): StoneKit puts the large stone first. Outlying chips must not pull its contact off centre. 建议
            var boulder = staticProp && name == "rock" && transform.childCount > 0 ? transform.GetChild(0) : null;
            var b = new Bounds(); bool found = false;
            foreach (var r in GetComponentsInChildren<Renderer>(bush))
            {
                if (!(r is MeshRenderer || r is SkinnedMeshRenderer) || r.name == "contact shadow" ||
                    r.GetComponentInParent<FxEmitter>() || r.GetComponentInParent<WorldTag>()) continue;
                // 12-12 (QT, precision round): Pools, foam, spray and lantern light are wider than the solid foot.
                if (boulder && r.transform != boulder) continue;
                if (staticProp && (r.GetComponentInParent<WaterDisc>() || r.name is "lantern pool" or "fire pool" or "crystal glow pool" or "crystal contact foam")) continue;
                // 12-12 (QR, review round 9): The original renderer is still present when its leaves are hidden.
                if (bush && r.name == "crown") continue;
                if (found) b.Encapsulate(r.bounds); else { b = r.bounds; found = true; }
            }
            float wx = b.size.x * scaleMult, wz = b.size.z * scaleMult;
            if (wx < 0.05f || wz < 0.05f) { enabled = false; return; }
            if (staticProp)
            {
                // 12-12 (QT, precision round): A stone's lowest ring is underground. Start at the planted pivot even before weather starts.
                var centre = b.center; centre.y = boulder ? boulder.position.y : b.min.y;
                // 12-12 (QT, precision round): Both baked scene models and runtime props pass here. Keep special window, fire and foliage materials. 建议
                bool fence = name is "C29_fence" or "expansion gate";
                bool house = name.StartsWith("bld_") || (name.StartsWith("C0") && name.Contains("_bld_"));
                bool crate = name is "C07_tent" or "C08_chest" or "C09_chest_open" or "C10_storage" or "C11_shipbox" or "C12_seedstand" or "tent" or "chest" or "chest_open";
                if (fence || crate || name == "stump")
                    OutdoorFixture.GroundProp(fence && transform.parent && transform.parent.name == "expansion fence" ? transform.parent : transform, b);
                bool shaded = fence || crate || house || GetComponent<OutdoorFixture>() ||
                    name is "rock" or "crystal" or "thorn" or "C06_fountain" or "C14_lamp" or "C15_campfire_lit" or "lamp" or "campfire" or "lighthouse";

                // 12-13 (QU, review round 10): Use the original wall setback. Fences and the round basin meet the ground at full width.
                // 12-13 (QW, owner feedback): Keep the lab's live footprint so the whole-building cut can lift it off the lawn.
                if (weather && name is not ("C04_bld_lab" or "bld_lab") && (house || fence || name is "C07_tent" or "tent" or "C06_fountain" or "fountain"))
                    bakedFoot = new Bounds(b.center, b.size * (house ? scaleMult : 1));

                // 12-12 (QT, precision round): C29 starts at the post, not the rail midpoint. Use one soft spot per joint. 建议
                bool box = crate || house;
                float spread = house ? 1.36f : boulder ? 1.64f : weather || bush || shaded ? 1.48f : 1;
                var size = new Vector2(wx, wz) * spread;
                // 12-13 (QW, owner feedback): One feathered patch at the root replaces the stacked black discs. Match BuildWood's pine girth. 建议
                if (tree)
                {
                    // 12-13 (QW, owner feedback): Undo the round tree's planted offset on stages without a weather height query. 建议
                    float height = Mathf.Abs(transform.lossyScale.x);
                    centre = transform.position + Vector3.up * (plant == "pine" ? 0 : .052f * height);
                    size = Vector2.one * (height * (plant == "pine" ? .38f : .50f));
                    shaded = true;
                }
                if (fence)
                {
                    centre = transform.position; centre.y = b.min.y;
                    size = Vector2.one * (Mathf.Min(b.size.x, b.size.z) * 2.2f);
                }
                // 12-12 (QT, precision round): A shaded wall or rock supplies the tight contact. Retain the old core only on unshaded scenery. 建议
                var at = Ground(centre);
                quad = OutdoorFixture.GroundQuad(transform, "contact shadow", at, size, shaded ? Halo(box) : Shared(box)).transform;
                if (weather && !bush && !shaded)
                    OutdoorFixture.GroundQuad(transform, "contact shadow", at + Vector3.up * .002f,
                        new Vector2(wx * .9f, wz * .9f), Shared(box, core: true));
                enabled = false;   // zero per-frame cost on non-moving scenery
            }
            else
            {
                var pet = GetComponentInParent<CompanionActor>();
                var wild = GetComponentInParent<WildPet>();
                feet = pet ? pet.transform : wild ? wild.transform : transform;
                // 12-13 (QW, owner feedback): Standalone lineup pets have no actor parent. Their padded rig bounds can bury the quad.
                bool paws = pet || wild || name.StartsWith("pet_", System.StringComparison.Ordinal);
                lift = paws || GetComponent<Player.PlayerMover>() ? 0 : b.min.y - feet.position.y;
                float shortSide = Mathf.Clamp(Mathf.Min(wx,wz), b.size.y * .32f, b.size.y * .67f);
                float longSide = Mathf.Clamp(Mathf.Max(wx,wz), shortSide, shortSide * 1.4f);
                // 12-13 (QW, owner feedback): Tighten the pet footprint without shrinking the player's or residents' shadows. 建议
                var footprint = new Vector2(shortSide, longSide) * (paws ? .75f : 1f);
                quad = OutdoorFixture.GroundQuad(transform, "contact shadow", Ground(feet.position + Vector3.up * lift),
                    footprint, paws ? Paws() : Feet()).transform;
                // 12-12 (QT, precision round): Spawned actors already have a correctly oriented footprint before the first capture.
                Update();
            }
        }

        // 12-13 (QU, review round 10): IslandTerrain.TopMesh is a runtime grid. Store contact in unused UV2, visiting only the cells near a foot. 建议
        internal static void BakeGround(IslandTerrain land, Transform props)
        {
            var top = land.transform.Find("Top")?.GetComponent<MeshFilter>();
            var mesh = top ? top.sharedMesh : null;
            // 12-13 (QU, review round 10): Match IslandTerrain.Sub and guard against a changed mesh layout. 建议
            const int sub = 4;
            int nx = land.Cols * sub, nz = land.Rows * sub;
            if (!mesh || !mesh.isReadable || mesh.vertexCount != (nx + 1) * (nz + 1)) return;
            var uv = new Vector2[mesh.vertexCount];
            const float fade = .20f * GameSession.HeroHeight;
            void Stamp(Vector3 centre, float rx, float rz, bool round, Vector3 right)
            {
                var p = land.transform.InverseTransformPoint(centre);
                float reach = rx + rz + fade;
                int x0 = Mathf.Max(0, Mathf.FloorToInt((p.x - reach) * sub));
                int z0 = Mathf.Max(0, Mathf.FloorToInt((-p.z - reach) * sub));
                int x1 = Mathf.Min(nx, Mathf.CeilToInt((p.x + reach) * sub));
                int z1 = Mathf.Min(nz, Mathf.CeilToInt((-p.z + reach) * sub));
                for (int z = z0; z <= z1; ++z) for (int x = x0; x <= x1; ++x)
                {
                    float dx = x / (float)sub - p.x, dz = -z / (float)sub - p.z;
                    float u = Mathf.Max(0, Mathf.Abs(dx * right.x + dz * right.z) - rx);
                    float v = Mathf.Max(0, Mathf.Abs(dz * right.x - dx * right.z) - rz);
                    float edge = round ? Mathf.Sqrt(dx * dx + dz * dz) - Mathf.Min(rx, rz) : Mathf.Sqrt(u * u + v * v);
                    int i = z * (nx + 1) + x;
                    // 12-13 (QW, owner feedback): Deepen the baked prop contact without stacking at joints or widening the apron. 建议
                    uv[i].x = Mathf.Max(uv[i].x, Mathf.SmoothStep(.22f, 0, edge / fade));
                }
            }

            // 12-13 (QU, review round 10): A maximum prevents dark joints at overlapping rails. Retain the named fallback for existing scene checks.
            foreach (var contact in props.GetComponentsInChildren<ContactShadow>())
            {
                var b = contact.bakedFoot;
                if (b.size.x <= 0 || !contact.quad) continue;
                Stamp(b.center, b.extents.x, b.extents.z, contact.name is "C06_fountain" or "fountain", Vector3.right);
                contact.quad.GetComponent<MeshRenderer>().enabled = false;
            }
            // 12-13 (QU, review round 10): Use LingmuScenes.Bench seat spans in plot space, excluding the offset lamp. 建议
            var street = props.Find("示范街");
            if (street) foreach (Transform plot in street)
                if (plot.name is "广场北长椅" or "广场南长椅") Stamp(plot.position, .78f, .24f, false, plot.right);
            mesh.uv2 = uv;
        }

        // 12-13 (QW, owner feedback): Only called on a visibility transition for a single live root or lab footprint.
        internal void HideWithProp(bool hidden)
        {
            if (quad) quad.GetComponent<MeshRenderer>().forceRenderingOff = hidden;
        }

        Vector3 Ground(Vector3 p)
        {
            if (weather && Mathf.Abs(p.y) < .45f)
            {
                if (weather.OnDeck(p, out var deckY)) p.y = deckY;
                else if (island && p.x >= 0 && p.x < island.Cols && -p.z >= 0 && -p.z < island.Rows)
                    p.y = island.FootHeightAt(p.x, -p.z);   // 12-06: on a stepping stone the blob lies on its top
            }
            p.y += .013f;
            return p;
        }

        // a model taken off the island ground (pet stage, placeholder swap) also stops following its height
        public void Remove()
        {
            if (quad) { quad.gameObject.SetActive(false); Destroy(quad.gameObject); }
            if (TryGetComponent<GroundContact>(out var feet)) Destroy(feet);
            Destroy(this);
        }

        // 12-12 (QT, precision round): Run after movement at the existing execution order and before screenshot coroutines.
        void Update()
        {
            if (!quad || staticProp) return;
            quad.SetPositionAndRotation(Ground(feet.position + Vector3.up * lift), Quaternion.Euler(90, feet.eulerAngles.y, 0));
        }

        // 12-06 (质感大修, GPT review: "the boots and paws lack a dark contact point"): characters get a tight, darker core
        // right under the feet inside the same feathered blob
        // 12-13 (QW, owner feedback): Share the original falloff. Raise peak opacity by ten percent for paws only. 建议
        static Material feetShadow, pawShadow;
        static Material Paws()
        {
            if (pawShadow) return pawShadow;
            pawShadow = new Material(Feet()) { name = "Paw shadow" };
            var ink = pawShadow.GetColor("_BaseColor");
            ink.a *= 1.10f;
            pawShadow.SetColor("_BaseColor", ink);
            return pawShadow;
        }

        static Material Feet()
        {
            if (feetShadow) return feetShadow;
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "foot shadow" };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + .5f) / n * 2 - 1, dy = (y + .5f) / n * 2 - 1, d = Mathf.Sqrt(dx * dx + dy * dy);
                    float rim = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.18f, 1, d));
                    float core = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.10f, .46f, d));
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(rim * .78f + core * .5f) * 255));   // 建议
                }
            tex.SetPixels32(px); tex.Apply(false, true);
            var tpl = Resources.Load<Material>("Materials/TransparentUnlit");
            feetShadow = tpl ? new Material(tpl) : new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            feetShadow.name = "Foot shadow";
            feetShadow.SetTexture("_BaseMap", tex); feetShadow.SetColor("_BaseColor", new Color(.10f, .10f, .12f, .62f));   // 建议
            return feetShadow;
        }

        // 12-12 (QT, precision round): Reuse the feathered textures with a quieter cool tint where the mesh supplies the dark band. 建议
        static Material roundHalo, boxHalo;
        static Material Halo(bool box)
        {
            var mat = box ? boxHalo : roundHalo;
            if (mat) return mat;
            mat = new Material(Shared(box)) { name = "Soft ground contact" };
            mat.SetColor("_BaseColor", new Color(.16f, .19f, .24f, box ? .32f : .38f));
            if (box) boxHalo = mat; else roundHalo = mat;
            return mat;
        }

        static Material Shared(bool box, bool core = false)
        {
            var mat = core ? (box ? boxCore : roundCore) : box ? boxShadow : roundShadow;
            if (mat) return mat;
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = core ? "contact core" : "contact shadow" };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + .5f) / n * 2 - 1, dy = (y + .5f) / n * 2 - 1;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    // The four tent poles and the chest corners stand outside an inscribed ellipse.
                    if (box) d = Mathf.Lerp(Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)), d, .16f);
                    float a = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(box ? (core ? .62f : .53f) : core ? .30f : .18f, 1, d));
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            }
            tex.SetPixels32(px); tex.Apply(false, true);
            var tpl = Resources.Load<Material>("Materials/TransparentUnlit");
            mat = tpl ? new Material(tpl) : new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            mat.name = core ? "Contact core" : "Contact shadow";
            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", core ? new Color(.19f, .15f, .06f, .34f) : new Color(.12f,.115f,.13f,.52f));   // 建议 core
            if (core) { if (box) boxCore = mat; else roundCore = mat; }
            else if (box) boxShadow = mat; else roundShadow = mat;
            return mat;
        }
    }
}
