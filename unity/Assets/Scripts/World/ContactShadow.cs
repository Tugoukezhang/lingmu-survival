// A soft dark patch on the ground right under a character, pet, building, tree or prop: ambient occlusion where it
// meets the grass so objects feel planted on the island. Dynamic characters keep LateUpdate enabled; static props build
// their blob once in Start() at runtime (avoiding unsaved Editor material references) and then disable Update.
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
            bool bush = staticProp && Foliage.KindOf(name) == "bush";
            var b = new Bounds(); bool found = false;
            foreach (var r in GetComponentsInChildren<Renderer>(bush))
            {
                if (!(r is MeshRenderer || r is SkinnedMeshRenderer) || r.name == "contact shadow" ||
                    r.GetComponentInParent<FxEmitter>() || r.GetComponentInParent<WorldTag>()) continue;
                // 12-12 (QR, review round 9): The original renderer is still present when its leaves are hidden.
                if (bush && r.name == "crown") continue;
                if (found) b.Encapsulate(r.bounds); else { b = r.bounds; found = true; }
            }
            float wx = b.size.x * scaleMult, wz = b.size.z * scaleMult;
            if (wx < 0.05f || wz < 0.05f) { enabled = false; return; }
            if (staticProp)
            {
                var centre = b.center; centre.y = b.min.y;
                // 12-12 (QR, review round 9): Keep a soft margin around the bush even on islets without weather.
                float spread = weather || bush ? 1.48f : 1;
                bool box = name is "C07_tent" or "C10_storage" or "tent" or "chest";
                quad = OutdoorFixture.GroundQuad(transform, "contact shadow", Ground(centre),
                    new Vector2(wx * spread, wz * spread), Shared(box)).transform;
                // 12-07 (GPT review: "dark painted undersides meet almost unchanged grass, so the props lack weight"): outdoors a
                // tight olive-brown core sits right under the footprint, inside the wide soft blob. Same name, so everything
                // that skips contact shadows skips it too.
                // 12-12 (QR, review round 9): Bushes have a shaded base in the leaf shader and need just the outer ellipse.
                if (weather && !bush)
                    OutdoorFixture.GroundQuad(transform, "contact shadow", Ground(centre) + Vector3.up * .002f,
                        new Vector2(wx * .9f, wz * .9f), Shared(box, core: true));
                enabled = false;   // zero per-frame cost on non-moving scenery
            }
            else
            {
                var pet = GetComponentInParent<CompanionActor>();
                var wild = GetComponentInParent<WildPet>();
                feet = pet ? pet.transform : wild ? wild.transform : transform;
                lift = pet || wild || GetComponent<Player.PlayerMover>() ? 0 : b.min.y - feet.position.y;
                float shortSide = Mathf.Clamp(Mathf.Min(wx,wz), b.size.y * .32f, b.size.y * .67f);
                float longSide = Mathf.Clamp(Mathf.Max(wx,wz), shortSide, shortSide * 1.4f);
                quad = OutdoorFixture.GroundQuad(transform, "contact shadow", Ground(feet.position + Vector3.up * lift),
                    new Vector2(shortSide, longSide), Feet()).transform;
                LateUpdate();
            }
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

        void LateUpdate()
        {
            if (!quad || staticProp) return;
            quad.SetPositionAndRotation(Ground(feet.position + Vector3.up * lift), Quaternion.Euler(90, feet.eulerAngles.y, 0));
        }

        // 12-06 (质感大修, GPT review: "the boots and paws lack a dark contact point"): characters get a tight, darker core
        // right under the feet inside the same feathered blob
        static Material feetShadow;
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
