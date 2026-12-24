// 2026-12-24 (Claude, owner: "宠物本身的那个毛发精细度和特效还不够"): what a companion is made of shows around it. Now and then a small flame, a drop, a leaf,
// a star or a flake comes out of its coat, floats up and is gone; when something good happens a handful of them flies out at once.
// They are drawn by the shader of the evolution show (Resources/Shaders/EvolveShow, job 3): computed shapes, no picture, so nothing can look grainy.
// Few and small on purpose (three or four in the air, each about a twentieth of the body): a breath, not confetti. 建议
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    [DefaultExecutionOrder(215)]      // after every pose, right before the picture
    public sealed class ElementSigns : MonoBehaviour
    {
        // the shapes of job 3
        const int Round = 0, Leaf = 1, Drop = 2, Flame = 3, Flake = 4, Star = 5, Hoop = 7;
        const int Most = 24;
        const float Far = 15;      // beyond it one of them would be two pixels wide
        struct Mote { public Vector3 at, way; public float born, life, size, roll, spin; }

        static Material ink;
        readonly List<Mote> motes = new(Most);
        readonly List<Vector3> pos = new(); readonly List<Vector2> uv = new(); readonly List<Color> col = new(); readonly List<int> idx = new();
        Mesh mesh; GameObject sheet; Transform body; int school; float tall, next, ringAt = -9; Vector3 ringFoot;

        internal string Told => $"{motes.Count} motes, sheet {(sheet ? sheet.activeSelf ? "on" : "off" : "none")}, corners {(mesh ? mesh.vertexCount : 0)}, box {(mesh ? mesh.bounds.ToString() : "-")}, tall {tall}, next {next:0.00} at {Time.time:0.00}";   // for tests
        // How often one of them leaves the coat, seconds between two. 0 = only when asked (Burst).
        public float Every = .75f;

        internal static int SchoolOf(string element) => element switch { "火" => 0, "水" => 1, "光" => 2, "暗" => 3, "森" => 4, _ => 2 };
        // The frost pup is a child of the water school, but its sign is the flake.
        internal static int SchoolOfPet(string species) =>
            species == "pup" ? 5 : Rules.GameData.Species(species) is { } def ? SchoolOf(def.element) : 2;

        public static ElementSigns On(Transform body, int school, float tall)
        {
            var s = body.GetComponent<ElementSigns>() ?? body.gameObject.AddComponent<ElementSigns>();
            s.body = body; s.school = school; s.tall = Mathf.Max(.1f, tall); s.next = Time.time + Random.Range(.2f, 1.4f);
            return s;
        }

        static Color Ink(int school) => school switch
        {
            0 => new Color(1, .50f, .18f), 1 => new Color(.27f, .64f, .96f), 2 => new Color(1, .76f, .24f), 3 => new Color(.60f, .45f, .90f),
            4 => new Color(.40f, .72f, .28f), 5 => new Color(.52f, .79f, .98f), _ => new Color(1, .77f, .32f)
        };
        int Sign => school switch { 0 => Flame, 1 => Drop, 4 => Leaf, 5 => Flake, _ => Star };
        bool Turns => Sign is Leaf or Star or Flake;

        // A happy moment: `n` of them fly out all round, a ring of light runs over the ground.
        public void Burst(int n = 12)
        {
            if (!body) return;
            for (int i = 0; i < n && motes.Count < Most; i++)
            {
                float a = (i + Random.value * .5f) * 6.2832f / n, up = Random.Range(.35f, 1.05f);
                var out_ = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                Add(body.position + Vector3.up * (tall * .46f) + out_ * (tall * .22f), (out_ * Random.Range(.75f, 1.15f) + Vector3.up * up) * (1.35f * tall), Random.Range(.9f, 1.5f), tall * Random.Range(.060f, .092f), i * .02f);
            }
            ringAt = Time.time; ringFoot = body.position;
        }

        void Add(Vector3 at, Vector3 way, float life, float size, float wait = 0) => motes.Add(new Mote
        {
            at = at, way = way, born = Time.time + wait, life = life, size = size,
            roll = Turns ? Random.Range(0, 6.28f) : Random.Range(-.3f, .3f), spin = Turns ? Random.Range(-1.6f, 1.6f) : 0
        });

        void LateUpdate()
        {
            var cam = Camera.main; if (!cam || !body) return;
            float now = Time.time;
            if (Every > 0 && now > next)
            {
                next = now + Every * Random.Range(.6f, 1.5f);
                if (motes.Count < Most - 12 && (cam.transform.position - body.position).sqrMagnitude < Far * Far)
                {
                    float a = Random.value * 6.2832f; var side = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    Add(body.position + Vector3.up * (tall * Random.Range(.25f, .85f)) + side * (tall * Random.Range(.30f, .44f)), (side * .16f + Vector3.up * Random.Range(.22f, .36f)) * tall, Random.Range(1.7f, 2.5f), tall * Random.Range(.040f, .062f));
                }
            }
            bool ring = now - ringAt < .7f;
            if (motes.Count == 0 && !ring) { Rest(); return; }

            pos.Clear(); uv.Clear(); col.Clear(); idx.Clear();
            Vector3 right = cam.transform.right, over = cam.transform.up; Color c = Ink(school);
            if (ring)
            {
                float u = (now - ringAt) / .7f, r = tall * Mathf.Lerp(.35f, 1.25f, 1 - (1 - u) * (1 - u)); var pale = Color.Lerp(c, Color.white, .5f); pale.a = .75f * (1 - u) * (1 - u);
                Quad(ringFoot + Vector3.up * (.03f * tall), Vector3.right * r, Vector3.forward * r, Hoop, pale);
            }
            for (int i = motes.Count - 1; i >= 0; i--)
            {
                var m = motes[i]; float age = now - m.born; if (age < 0) continue;
                float u = age / m.life; if (u >= 1) { motes.RemoveAt(i); continue; }
                // the push dies away, then the air carries it
                float run = (1 - Mathf.Exp(-2.4f * age)) / 2.4f;
                var at = m.at + m.way * run * 1.6f + new Vector3(Mathf.Sin(now * 1.7f + i), 0, Mathf.Cos(now * 1.3f + i)) * (.035f * tall * u) + Vector3.up * (.10f * tall * u);
                float there = Mathf.SmoothStep(0, 1, Mathf.Clamp01(u * 6)) * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.55f, 1, u))), size = m.size * Mathf.Lerp(.6f, 1, Mathf.Clamp01(u * 5)), roll = m.roll + m.spin * age;
                var halo = c; halo.a = .30f * there; Quad(at, right * (size * 2.4f), over * (size * 2.4f), Round, halo);
                var full = Color.Lerp(c, Color.white, .06f); full.a = there; float k = Mathf.Cos(roll), z = Mathf.Sin(roll);
                Quad(at, (right * k + over * z) * size, (over * k - right * z) * size, Sign, full);
            }
            if (pos.Count == 0 || !Sheet()) { Rest(); return; }
            mesh.Clear(); mesh.SetVertices(pos); mesh.SetUVs(0, uv); mesh.SetColors(col); mesh.SetTriangles(idx, 0); mesh.RecalculateBounds();
            sheet.layer = body.gameObject.layer; if (!sheet.activeSelf) sheet.SetActive(true);
        }

        // A renderer of its own in the world, not Graphics.DrawMesh: what is handed over in LateUpdate is missing in every picture that a camera takes by itself
        // (the photo of the ending, the soft picture behind a page).
        bool Sheet()
        {
            if (sheet) return true;
            if (!Paint()) return false;
            if (!mesh) { mesh = new Mesh { name = "element signs", hideFlags = HideFlags.DontSave }; mesh.MarkDynamic(); }
            sheet = new GameObject("element signs"); sheet.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = sheet.AddComponent<MeshRenderer>(); r.sharedMaterial = ink; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off; r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            return true;
        }
        void Rest() { if (sheet && sheet.activeSelf) sheet.SetActive(false); }

        static bool Paint()
        {
            if (ink) return true;
            var shader = Resources.Load<Shader>("Shaders/EvolveShow"); if (!shader) return false;
            ink = new Material(shader) { name = "element signs", hideFlags = HideFlags.DontSave, renderQueue = 3005 };
            ink.SetFloat("_Job", 3); ink.SetFloat("_Src", (float)BlendMode.One); ink.SetFloat("_Dst", (float)BlendMode.OneMinusSrcAlpha); ink.SetFloat("_Z", 0); ink.SetFloat("_Cull", 0);
            ink.SetFloat("_Test", (float)CompareFunction.LessEqual);
            return true;
        }

        void Quad(Vector3 at, Vector3 x, Vector3 y, int shape, Color c)
        {
            int v = pos.Count; float u = shape * 4; pos.Add(at - x - y); pos.Add(at - x + y); pos.Add(at + x + y); pos.Add(at + x - y);
            uv.Add(new Vector2(u, 0)); uv.Add(new Vector2(u, 1)); uv.Add(new Vector2(u + 1, 1)); uv.Add(new Vector2(u + 1, 0));
            for (int k = 0; k < 4; k++) col.Add(c);
            idx.Add(v); idx.Add(v + 1); idx.Add(v + 2); idx.Add(v); idx.Add(v + 2); idx.Add(v + 3);
        }

        void OnDisable() { motes.Clear(); Rest(); }
        void OnDestroy() { if (sheet) Destroy(sheet); if (mesh) Destroy(mesh); }
    }
}
