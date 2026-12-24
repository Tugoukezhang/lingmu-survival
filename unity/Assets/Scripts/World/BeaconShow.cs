// 2026-12-24 (Claude): "灯光扫过云海，浓雾退向远方", the last picture of chapter one. Banks of the violet mist lie on the sea round the lighthouse; then the
// lamp turns once, its light reaches from shore to shore, and every bank it touches glows, comes apart and is gone. Stars come out behind it.
// Built when the ceremony is staged, taken down with it. One strip for the light, cards for the rest (Shaders/EvolveShow job 3, World/SoftCloud).
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    public sealed class BeaconShow : MonoBehaviour
    {
        const int Stations = 22, Stars = 16;
        const float Reach = 60, From = -112, To = 118;                                     // metres; degrees from north, clockwise
        static readonly Color LitWhite = new Color(1.30f, 1.13f, .86f), LitShade = new Color(.66f, .55f, .62f);
        // bearing from the lamp, distance, foot over the lawn, width, height share, picture
        internal static readonly (float turn, float far, float foot, float wide, float high, int kind)[] Mist =
        {
            (-88, 24, -3.4f, 19, .40f, 2), (-66, 30, -3.4f, 25, .42f, 5), (-47, 22, -3.6f, 18, .38f, 1), (-33, 36, -3.4f, 29, .40f, 6), (-17, 25, -3.7f, 20, .36f, 3),
            (0, 40, -3.4f, 33, .39f, 0), (15, 27, -3.7f, 22, .36f, 4), (31, 36, -3.4f, 29, .41f, 7), (47, 23, -3.6f, 19, .38f, 2), (66, 31, -3.4f, 26, .42f, 1), (88, 25, -3.4f, 20, .40f, 5)
        };
        static readonly int WhiteId = Shader.PropertyToID("_White"), ShadeId = Shader.PropertyToID("_Shade");

        Material light, mist; Mesh beam, sky; MeshRenderer beamView, skyView;
        readonly Vector3[] ray = new Vector3[Stations * 4 + 4]; readonly Color[] glow = new Color[Stations * 4 + 4];
        readonly Vector3[] gems = new Vector3[Stars * 4]; readonly Color[] gemInk = new Color[Stars * 4];
        readonly Vector3[] star = new Vector3[Stars]; readonly float[] starTurn = new float[Stars], starSize = new float[Stars];
        Transform[] banks; Vector3[] home; MaterialPropertyBlock ink; Vector3 lamp;

        public static BeaconShow Begin(Vector3 lamp, float lawn)
        {
            var show = new GameObject("beacon show").AddComponent<BeaconShow>(); show.lamp = lamp; show.Build(lawn); show.Show(0, false, lamp + Vector3.back * 10); return show;
        }

        void Build(float lawn)
        {
            ink = new MaterialPropertyBlock();
            light = new Material(Resources.Load<Shader>("Shaders/EvolveShow")) { name = "beacon", hideFlags = HideFlags.DontSave, renderQueue = 3120 };
            light.SetFloat("_Job", 3); light.SetFloat("_Src", (float)BlendMode.One); light.SetFloat("_Dst", (float)BlendMode.OneMinusSrcAlpha); light.SetFloat("_Z", 0); light.SetFloat("_Cull", 0);
            mist = SoftCloud.Paint(Color.white, Color.gray, 2992, .2f, .60f);
            banks = new Transform[Mist.Length]; home = new Vector3[Mist.Length];
            for (int i = 0; i < Mist.Length; i++)
            {
                var m = Mist[i]; home[i] = lamp + Heading(m.turn) * m.far; home[i].y = lawn + m.foot;
                banks[i] = SoftCloud.Heap(transform, home[i], m.wide, mist, m.kind, m.high);
            }
            // two strips, a wide pale one and a narrow bright one, and the round glow of the lamp
            var uv = new Vector2[ray.Length]; var tri = new int[(Stations - 1) * 12 + 6];
            for (int k = 0, t = 0; k < Stations; k++)
                for (int s = 0; s < 2; s++)
                {
                    int a = (k * 2 + s) * 2; uv[a] = new Vector2(2, 0); uv[a + 1] = new Vector2(2, 1);
                    if (k + 1 == Stations) continue;
                    int b = a + 4; tri[t++] = a; tri[t++] = b; tri[t++] = a + 1; tri[t++] = a + 1; tri[t++] = b; tri[t++] = b + 1;
                }
            int h = Stations * 4; uv[h] = new Vector2(0, 0); uv[h + 1] = new Vector2(0, 1); uv[h + 2] = new Vector2(1, 1); uv[h + 3] = new Vector2(1, 0);
            int n = tri.Length - 6; tri[n] = h; tri[n + 1] = h + 1; tri[n + 2] = h + 2; tri[n + 3] = h; tri[n + 4] = h + 2; tri[n + 5] = h + 3;
            beam = Card("beam", ray, glow, uv, tri, out beamView);
            // stars of four points, low over the sea where the mist was
            var rnd = new System.Random(24); float R() => (float)rnd.NextDouble(); uv = new Vector2[gems.Length]; tri = new int[Stars * 6];
            for (int i = 0; i < Stars; i++)
            {
                float turn = Mathf.Lerp(-62, 62, (i + .5f + (R() - .5f) * .7f) / Stars); starTurn[i] = turn; starSize[i] = .55f + .85f * R() * R();
                star[i] = lamp + Quaternion.Euler(0, turn, 0) * new Vector3(0, 6.5f + 13 * R(), 46); int a = i * 4, t = i * 6;
                uv[a] = new Vector2(20, 0); uv[a + 1] = new Vector2(20, 1); uv[a + 2] = new Vector2(21, 1); uv[a + 3] = new Vector2(21, 0);
                tri[t] = a; tri[t + 1] = a + 1; tri[t + 2] = a + 2; tri[t + 3] = a; tri[t + 4] = a + 2; tri[t + 5] = a + 3;
            }
            sky = Card("stars", gems, gemInk, uv, tri, out skyView);
        }

        Mesh Card(string name, Vector3[] points, Color[] inks, Vector2[] uv, int[] tri, out MeshRenderer view)
        {
            var g = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)); g.transform.SetParent(transform, false);
            var m = new Mesh { name = name, hideFlags = HideFlags.DontSave }; m.MarkDynamic(); m.vertices = points; m.colors = inks; m.uv = uv; m.triangles = tri; m.bounds = new Bounds(lamp, Vector3.one * 400);
            g.GetComponent<MeshFilter>().sharedMesh = m; view = g.GetComponent<MeshRenderer>(); view.sharedMaterial = light;
            view.shadowCastingMode = ShadowCastingMode.Off; view.receiveShadows = false; view.lightProbeUsage = LightProbeUsage.Off; view.reflectionProbeUsage = ReflectionProbeUsage.Off; return m;
        }

        static Vector3 Heading(float degrees) => Quaternion.Euler(0, degrees, 0) * Vector3.forward;

        // phase 0: the lamp only glows, mist on the sea. 0..1: the light turns once. `after`: it keeps turning, slowly, over a clear sea.
        public void Show(float phase, bool after, Vector3 eye)
        {
            float now = Time.time, turn = after ? Mathf.Repeat(now * 26 - 180, 360) - 180 : Mathf.Lerp(From, To, phase), on = after ? .62f : Mathf.SmoothStep(0, 1, phase * 7) * Mathf.SmoothStep(0, 1, (1 - phase) * 5 + .35f);
            Vector3 way = Quaternion.Euler(-2.5f, turn, 0) * Vector3.forward, look = (eye - lamp).normalized; float toLens = Mathf.Pow(Mathf.Max(0, Vector3.Dot(way, look)), 20);
            var gold = new Color(1, .84f, .52f);
            for (int k = 0; k < Stations; k++)
            {
                float s = Reach * Mathf.Pow(k / (Stations - 1f), 1.55f); var p = lamp + way * s; var side = Vector3.Cross(way, eye - p); side = side.sqrMagnitude > 1e-4f ? side.normalized : Vector3.up;
                float fade = Mathf.Pow(1 - s / Reach, 1.15f) * Mathf.Clamp01(Vector3.Distance(eye, p) / 5 - .3f), wide = .20f + .098f * s;
                for (int c = 0; c < 2; c++)
                {
                    int a = (k * 2 + c) * 2; float w = c == 0 ? wide : wide * .40f; ray[a] = p - side * w; ray[a + 1] = p + side * w;
                    var col = c == 0 ? gold : new Color(1, .95f, .78f); col.a = on * fade * (c == 0 ? .44f : .40f); glow[a] = glow[a + 1] = col;
                }
            }
            var right = Vector3.Cross(Vector3.up, look).normalized; var up = Vector3.Cross(look, right); float r = 1.9f + 1.1f * on + 7 * toLens * on; int h = Stations * 4; var at = lamp + look * .5f;
            ray[h] = at - (right + up) * r; ray[h + 1] = at + (up - right) * r; ray[h + 2] = at + (right + up) * r; ray[h + 3] = at + (right - up) * r;
            for (int i = 0; i < 4; i++) glow[h + i] = new Color(1, .82f, .50f, .50f + .22f * on + .25f * toLens * on);
            beam.vertices = ray; beam.colors = glow;

            NorthMist.Tones(out var white, out var shade);
            for (int i = 0; i < banks.Length; i++)
            {
                float past = after ? 90 : phase <= 0 ? -90 : turn - Mist[i].turn, lit = after ? 0 : Mathf.Exp(-past * past / 420) + .45f * Mathf.Clamp01(1 - past / 60) * (past > 0 ? 1 : 0), gone = Mathf.SmoothStep(0, 1, (past - 3) / 58);
                bool there = gone < .985f; if (banks[i].gameObject.activeSelf != there) banks[i].gameObject.SetActive(there); if (!there) continue;
                var drift = Heading(Mist[i].turn + 90) * (.55f * Mathf.Sin(now * .16f + i * 1.7f)); lit = Mathf.Clamp01(lit);
                banks[i].position = home[i] + drift + Heading(Mist[i].turn) * (9 * gone) + Vector3.up * (.8f * gone);
                var size = banks[i].localScale; size.x = Mist[i].wide * (1 + .10f * gone); size.z = 1 - gone; banks[i].localScale = size;
                ink.Clear(); ink.SetColor(WhiteId, Color.Lerp(white, LitWhite, lit)); ink.SetColor(ShadeId, Color.Lerp(shade, LitShade, lit)); banks[i].GetComponent<MeshRenderer>().SetPropertyBlock(ink);
            }
            for (int i = 0; i < Stars; i++)
            {
                float born = after ? 1 : phase <= 0 ? 0 : Mathf.SmoothStep(0, 1, (turn - starTurn[i] - 16) / 26), beat = .72f + .28f * Mathf.Sin(now * (1.5f + .13f * i) + i * 2.1f), z = starSize[i] * born * beat;
                var toEye = (eye - star[i]).normalized; var x = Vector3.Cross(Vector3.up, toEye).normalized * z; var y = Vector3.up * z; int a = i * 4;
                gems[a] = star[i] - x - y; gems[a + 1] = star[i] - x + y; gems[a + 2] = star[i] + x + y; gems[a + 3] = star[i] + x - y;
                for (int c = 0; c < 4; c++) gemInk[a + c] = new Color(1, .95f, .80f, .92f * born);
            }
            sky.vertices = gems; sky.colors = gemInk; skyView.enabled = after || phase > .02f;
        }

        void OnDestroy() { if (light) Destroy(light); if (mist) Destroy(mist); if (beam) Destroy(beam); if (sky) Destroy(sky); }
    }
}
