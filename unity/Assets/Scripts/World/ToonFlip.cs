// 2026-12-23 (Claude, owner: "特别敷衍的场景特效和战斗特效"): plays the drawn effects of tools/vfx (Resources/Flip): sixteen frames each, laid out four
// by four. The battle owns one table that follows its own clock (freeze and slow motion included); the islands share another, ToonFlip.World.
// One mesh and one draw per sheet in use. Recipes that put several sheets together are in ToonFx.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    public enum Flip { Wisp, Ring, Puff, Water, Fire, Forest, Ice, Dark, Light, Hearts, Slash, Charge, Hit, Clods, Leafpop, Glint, Chips, Mown }           // also the order in which they lie over each other
    public enum FlipInk { Smoke, Blow, Air, Fire, Water, Wood, Glow, Night, Frost, Love, Soil, Leaf, Rose, Mist, Chip, Stone, Gold }

    public sealed class ToonFlip
    {
        const int Kinds = 18, Frames = 16, Rows = 32;
        // outline, dark, middle, light, glow
        static readonly uint[][] Inks =
        {
            new uint[] { 0xc4a68a, 0xdcc6aa, 0xefe0c6, 0xfbf3e0, 0xfffaec }, new uint[] { 0xd64e1e, 0xf68a2c, 0xffd05c, 0xfff0b0, 0xfffcec }, new uint[] { 0x7ab0c4, 0xb0dee2, 0xe4f8f4, 0xfffffa, 0xffffff },
            new uint[] { 0xaa2818, 0xe8541e, 0xffa234, 0xffe88c, 0xfffadc }, new uint[] { 0x1a5498, 0x3a92d6, 0x86d4f2, 0xe2faff, 0xffffff }, new uint[] { 0x306432, 0x6ca83e, 0xb6de66, 0xf4fcc4, 0xffffe0 },
            new uint[] { 0xde8a28, 0xffc44c, 0xffea96, 0xfffce4, 0xfffff6 }, new uint[] { 0x301c54, 0x6842a0, 0xb284e0, 0xf0d6ff, 0xfff0ff }, new uint[] { 0x3e6eb2, 0x86bae8, 0xccecfa, 0xffffff, 0xffffff },
            new uint[] { 0xbe3a60, 0xf47692, 0xffb0be, 0xffecec, 0xfffffa }, new uint[] { 0x5e3a28, 0x94603e, 0xc08a5c, 0xe4bc88, 0xf4d8ac }, new uint[] { 0x2c6a4e, 0x589e5a, 0xa0ce64, 0xe0f09c, 0xffffe0 },
            new uint[] { 0xb04a6c, 0xf08aa6, 0xffc4ce, 0xfff2ee, 0xffffff }, new uint[] { 0x7a62b0, 0xa88fd6, 0xd3c2f2, 0xf4ecff, 0xffb4d2 },
            new uint[] { 0x8c5a32, 0xc48c50, 0xecc080, 0xffe8b8, 0xfff4d8 }, new uint[] { 0x565c70, 0x868fa4, 0xb4bcca, 0xe6eaee, 0xffffff },
            new uint[] { 0xc4741c, 0xf2a430, 0xffce5c, 0xffe89e, 0xfff4c8 }
        };
        // where the drawing touches the ground (or its middle), in half sizes
        static float Foot(Flip k) => k switch { Flip.Water => -.62f, Flip.Fire => -.34f, Flip.Ice => -.42f, Flip.Clods => -.56f, Flip.Mown => -.50f, _ => 0 };

        struct Shot
        {
            public Flip kind; public FlipInk ink; public Vector3 at, drift; public Color32 tint;
            public float size, end, born, rate, turn, lift, hold, drag; public int from, to; public bool flat, mirror, loop, breathe; public int id;
        }
        readonly List<Shot> shots = new List<Shot>(64);
        readonly Mesh[] meshes = new Mesh[Kinds];
        readonly MeshRenderer[] views = new MeshRenderer[Kinds];
        readonly Transform root;
        readonly List<Vector3> pos = new List<Vector3>(256), uv = new List<Vector3>(256);
        readonly List<Color32> tint = new List<Color32>(256);
        readonly List<int> index = new List<int>(384);
        static readonly Material[] inks = new Material[Kinds];
        static Texture2D table;
        int next = 1;
        public int Count => shots.Count;

        public ToonFlip(Transform parent) { root = new GameObject("drawn effects").transform; root.SetParent(parent, false); root.gameObject.hideFlags = HideFlags.DontSave; root.gameObject.AddComponent<Keeper>().flips = this; }
        sealed class Keeper : MonoBehaviour { public ToonFlip flips; void OnDestroy() { foreach (var m in flips.meshes) if (m) Object.Destroy(m); } }

        static Material Sheet(Flip kind)
        {
            int k = (int)kind; if (inks[k]) return inks[k];
            if (!table)
            {
                table = new Texture2D(8, Rows, TextureFormat.RGBA32, false) { name = "flip inks", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
                var px = new Color32[8 * Rows];
                for (int r = 0; r < Inks.Length; r++) for (int c = 0; c < 8; c++) { uint v = Inks[r][Mathf.Min(c, 4)]; px[r * 8 + c] = new Color32((byte)(v >> 16), (byte)(v >> 8), (byte)v, 255); }
                table.SetPixels32(px); table.Apply(false, true);
            }
            var m = new Material(Resources.Load<Shader>("Shaders/ToonFlip")) { name = "flip " + kind, hideFlags = HideFlags.DontSave };
            m.SetTexture("_BaseMap", Resources.Load<Texture2D>("Flip/" + kind.ToString().ToLowerInvariant())); m.SetTexture("_Inks", table);
            return inks[k] = m;
        }
        public void Prewarm(params Flip[] kinds) { foreach (var k in kinds) View((int)k); }
        MeshRenderer View(int k)
        {
            if (views[k]) return views[k];
            var g = new GameObject(((Flip)k).ToString()) { hideFlags = HideFlags.DontSave, layer = root.gameObject.layer }; g.transform.SetParent(root, false);
            meshes[k] = new Mesh { name = "flip " + (Flip)k, hideFlags = HideFlags.DontSave }; meshes[k].MarkDynamic(); g.AddComponent<MeshFilter>().sharedMesh = meshes[k];
            var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = Sheet((Flip)k); r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.sortingOrder = 20 + k; r.enabled = false; return views[k] = r;
        }

        // size: how wide the whole picture is in metres; seconds: how long the sixteen frames take; hold: how long the second frame (the largest star)
        // stands still; end: size at the end; drift: metres a second, braked by drag; lift: metres towards the camera; breathe: one drawing that swells
        // up, lives and shrinks away by itself.
        public int Play(Flip kind, FlipInk ink, Vector3 at, float size, float seconds, float now, float delay = 0, float turn = 0, bool flat = false, bool mirror = false,
            Vector3 drift = default, float drag = 3, float end = 0, float hold = 0, float lift = -1, float alpha = 1, bool loop = false, int from = 0, int to = Frames, bool breathe = false)
        {
            if (shots.Count > 220) shots.RemoveAt(0);
            shots.Add(new Shot
            {
                kind = kind, ink = ink, at = at, size = size, end = end > 0 ? end : size, born = now + delay, rate = (to - from) / Mathf.Max(.02f, seconds), turn = turn, flat = flat, mirror = mirror, drift = drift, drag = drag,
                hold = hold, lift = lift >= 0 ? lift : flat ? 0 : size * .30f, tint = new Color32(255, 0, 255, (byte)(255 * Mathf.Clamp01(alpha))), loop = loop, from = from, to = to, breathe = breathe, id = next
            });
            return next++;
        }
        static float Breath(float u) { float a = Mathf.Clamp01(u / .20f) - 1; return (1 + 2.7f * a * a * a + 1.7f * a * a) * (1 + .05f * Mathf.Sin(u * 12.6f)) * (1 - Mathf.SmoothStep(0, 1, (u - .62f) / .38f)); }
        public void Move(int id, Vector3 at, float size = 0, float alpha = -1)
        {
            for (int i = shots.Count - 1; i >= 0; i--)
                if (shots[i].id == id) { var s = shots[i]; s.at = at; if (size > 0) s.size = s.end = size; if (alpha >= 0) s.tint.a = (byte)(255 * Mathf.Clamp01(alpha)); shots[i] = s; return; }
        }
        public bool Alive(int id) { foreach (var s in shots) if (s.id == id) return true; return false; }
        public void Stop(int id) { for (int i = shots.Count - 1; i >= 0; i--) if (shots[i].id == id) shots.RemoveAt(i); }
        public void Clear() => shots.Clear();

        public void Draw(Camera cam, float now)
        {
            if (!cam) return;
            for (int i = shots.Count - 1; i >= 0; i--) { var s = shots[i]; if (!s.loop && now - s.born - s.hold >= (s.to - s.from) / s.rate) shots.RemoveAt(i); }
            var t = cam.transform; Vector3 right = t.right, up = t.up, eye = t.position, ahead = t.forward;
            for (int k = 0; k < Kinds; k++)
            {
                bool any = false; foreach (var s in shots) if ((int)s.kind == k && now >= s.born) { any = true; break; }
                if (!any) { if (views[k]) views[k].enabled = false; continue; }
                var view = View(k); pos.Clear(); uv.Clear(); tint.Clear(); index.Clear();
                foreach (var s in shots)
                {
                    if ((int)s.kind != k || now < s.born) continue;
                    float age = now - s.born, second = 2 / s.rate, played = age < second ? age : age < second + s.hold ? second - 1e-4f : age - s.hold;
                    int count = s.to - s.from, step = (int)(played * s.rate), frame = s.from + (s.loop ? step % count : Mathf.Min(step, count - 1)); float u = Mathf.Clamp01(played * s.rate / count);
                    var at = s.at + s.drift * (s.drag > 0 ? (1 - Mathf.Exp(-s.drag * age)) / s.drag : age); float half = .5f * Mathf.Lerp(s.size, s.end, 1 - (1 - u) * (1 - u)) * (s.breathe ? Breath(u) : 1);
                    float a = s.turn * Mathf.Deg2Rad, c = Mathf.Cos(a), w = Mathf.Sin(a); Vector3 x, y;
                    if (s.flat) { x = new Vector3(c, 0, w); y = new Vector3(-w, 0, c); }
                    else
                    {
                        x = right * c + up * w; y = up * c - right * w;
                        var way = eye - at; float far = way.magnitude, near = Mathf.Min(s.lift, far * .6f); at += way * (near / Mathf.Max(.01f, far)); half *= (far - near) / Mathf.Max(.01f, far);    // nearer to the lens at the same size on screen
                        at -= y * (Foot(s.kind) * half);
                    }
                    if (s.mirror) x = -x;
                    x *= half; y *= half; int v = pos.Count; float u0 = (frame % 4) * .25f + .0015f, v1 = 1 - (frame / 4) * .25f - .0015f, u1 = u0 + .247f, v0 = v1 - .247f, row = ((int)s.ink + .5f) / Rows;
                    pos.Add(at - x - y); pos.Add(at - x + y); pos.Add(at + x + y); pos.Add(at + x - y);
                    uv.Add(new Vector3(u0, v0, row)); uv.Add(new Vector3(u0, v1, row)); uv.Add(new Vector3(u1, v1, row)); uv.Add(new Vector3(u1, v0, row));
                    tint.Add(s.tint); tint.Add(s.tint); tint.Add(s.tint); tint.Add(s.tint);
                    index.Add(v); index.Add(v + 1); index.Add(v + 2); index.Add(v); index.Add(v + 2); index.Add(v + 3);
                }
                var mesh = meshes[k]; mesh.Clear(true); mesh.SetVertices(pos); mesh.SetUVs(0, uv); mesh.SetColors(tint); mesh.SetTriangles(index, 0, false); mesh.bounds = new Bounds(eye + ahead * 20, Vector3.one * 400);
                view.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); view.enabled = true;
            }
        }

        // The table of the island one stands on. It goes with its scene.
        static Stage stage;
        public static ToonFlip World { get { if (!stage) stage = new GameObject("toon flips").AddComponent<Stage>(); return stage.flips; } }
        public static float Now => Time.time;
        sealed class Stage : MonoBehaviour
        {
            public ToonFlip flips; Camera cam;
            void Awake() => flips = new ToonFlip(transform);
            void LateUpdate() { if (flips.Count == 0 && !flips.shown) return; if (!cam || !cam.isActiveAndEnabled) cam = Camera.main; flips.Draw(cam, Now); flips.shown = flips.Count > 0; }
        }
        bool shown;
    }
}
