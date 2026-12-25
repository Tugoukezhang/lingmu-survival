// 2026-12-25 (Claude, owner: "玩法和数值也需要优化"): waiting for a bite was a still float on still water. Now somebody comes: a soft shadow curls in under the
// surface, stops with its nose at the float, tugs, and darts off when the chance is missed. How long it is says a little about who it might be; a bottle
// only drifts. One strip of twenty points and one small material, there only while a line is out. 建议
using UnityEngine;

namespace Lingmu.World
{
    internal sealed class FishShadow : MonoBehaviour
    {
        const int Rings = 10;
        static Texture2D fish, drift, puff;
        MeshRenderer pool; Material cloud;      // over the cloud sea: the patch of white it swims under
        readonly Vector3[] v = new Vector3[Rings * 2];
        Mesh mesh; Material ink; Color tone;
        Vector3 centre, shore; float born, seconds, size, side, sweep, bite = -1, gone = -1, phase; bool swims;

        // `shore`: from the float towards the feet of whoever fishes. The shadow comes from the open water on the other side.
        public static FishShadow Come(Transform parent, Vector3 water, Vector3 feet, float metres, float seconds, bool swims, bool clouds, int salt)
        {
            var template = Resources.Load<Material>("Materials/TransparentUnlit"); if (!template) return null;
            var s = new GameObject("fish shadow").AddComponent<FishShadow>(); s.transform.SetParent(parent, false);
            s.centre = water + Vector3.up * .022f; var d = feet - water; d.y = 0; s.shore = d.sqrMagnitude > .001f ? d.normalized : Vector3.back;
            s.born = Time.unscaledTime; s.seconds = Mathf.Max(.6f, seconds); s.size = metres; s.swims = swims;
            s.side = (salt & 1) == 0 ? 1 : -1; s.sweep = .9f + .25f * (salt / 2 % 4); s.phase = salt % 7;
            s.tone = clouds ? new Color(.24f, .35f, .56f, .58f) : new Color(.04f, .15f, .25f, .60f);
            s.ink = new Material(template) { renderQueue = 3050, hideFlags = HideFlags.DontSave }; s.ink.SetTexture("_BaseMap", swims ? fish ? fish : fish = Shape(true) : drift ? drift : drift = Shape(false));
            if (clouds) s.Pool(template);
            s.Build(); s.Update(); return s;
        }

        void Build()
        {
            mesh = new Mesh { name = "fish shadow", hideFlags = HideFlags.DontSave }; mesh.MarkDynamic();
            var uv = new Vector2[Rings * 2]; var tri = new int[(Rings - 1) * 6];
            for (int i = 0; i < Rings; i++) { float s = i / (Rings - 1f); uv[i * 2] = new Vector2(0, s); uv[i * 2 + 1] = new Vector2(1, s); }
            for (int i = 0; i < Rings - 1; i++) { int a = i * 2, k = i * 6; tri[k] = a; tri[k + 1] = a + 1; tri[k + 2] = a + 2; tri[k + 3] = a + 1; tri[k + 4] = a + 3; tri[k + 5] = a + 2; }
            mesh.vertices = v; mesh.uv = uv; mesh.triangles = tri;
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh; var r = gameObject.AddComponent<MeshRenderer>(); r.sharedMaterial = ink;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        }

        // A soft round bank, denser towards the middle, a little uneven at the rim.
        void Pool(Material template)
        {
            if (!puff)
            {
                const int n = 96; var px = new Color32[n * n];
                for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
                {
                    float dx = (x + .5f) / n * 2 - 1, dy = (y + .5f) / n * 2 - 1, r = Mathf.Sqrt(dx * dx + dy * dy), w = Mathf.Atan2(dy, dx);
                    float rim = .80f + .055f * Mathf.Sin(w * 5 + .6f) + .040f * Mathf.Sin(w * 8 + 2.1f);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.SmoothStep(0, 1, (rim - r) / .46f)));
                }
                puff = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "cloud patch", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave }; puff.SetPixels32(px); puff.Apply(true, true);
            }
            cloud = new Material(template) { renderQueue = 3040, hideFlags = HideFlags.DontSave }; cloud.SetTexture("_BaseMap", puff);
            var g = GameObject.CreatePrimitive(PrimitiveType.Quad); g.name = "cloud patch"; Destroy(g.GetComponent<Collider>()); g.transform.SetParent(transform.parent, false);
            g.transform.SetPositionAndRotation(centre + Vector3.down * .012f - shore * .25f, Quaternion.Euler(90, 0, 0)); g.transform.localScale = new Vector3(4.6f, 3.8f, 1);
            pool = g.GetComponent<MeshRenderer>(); pool.sharedMaterial = cloud; pool.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; pool.receiveShadows = false;
        }

        // Nose at the origin of the drawing (v = 0), tail at 1. White with a soft edge; the colour is the material's.
        static Texture2D Shape(bool fins)
        {
            const int w = 48, h = 96; var px = new Color32[w * h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                float s = (y + .5f) / h, u = Mathf.Abs((x + .5f) / w * 2 - 1), half;
                if (!fins) half = .62f * Mathf.Sqrt(Mathf.Max(0, 1 - Mathf.Pow(Mathf.Abs(s * 2 - 1), 2.6f)));
                else
                {
                    half = s < .78f ? .54f * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Pow(Mathf.Clamp01((s - .03f) / .77f), .66f)), .82f) : 0;
                    if (s > .70f) half = Mathf.Max(half, Mathf.Lerp(.05f, .62f, Mathf.InverseLerp(.72f, .97f, s)) * (s < .97f ? 1 : 0));      // tail
                    if (s > .72f && u < Mathf.InverseLerp(.86f, 1.02f, s) * .55f) half = 0;                                                     // its notch
                    float fin = Mathf.InverseLerp(.30f, .38f, s) * Mathf.InverseLerp(.56f, .44f, s); half = Mathf.Max(half, .92f * fin);        // the pair behind the head
                }
                float a = half <= 0 ? 0 : Mathf.SmoothStep(0, 1, (half - u) / .20f + .35f);
                px[y * w + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01(a)));
            }
            var blur = new Color32[w * h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                int sum = 0, n = 0;
                for (int j = -2; j <= 2; j++) for (int i = -2; i <= 2; i++) { n++; if (x + i >= 0 && x + i < w && y + j >= 0 && y + j < h) sum += px[(y + j) * w + x + i].a; }
                blur[y * w + x] = new Color32(255, 255, 255, (byte)(x == 0 || y == 0 || x == w - 1 || y == h - 1 ? 0 : sum / n));
            }
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "fish shadow", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            t.SetPixels32(blur); t.Apply(true, true); return t;
        }

        public void Bite() { if (bite < 0) bite = Time.unscaledTime; }
        public void Leave() { if (gone < 0) { gone = Time.unscaledTime; Destroy(gameObject, .75f); } }

        void Update()
        {
            float now = Time.unscaledTime, u = Mathf.Clamp01((now - born) / seconds), e = u * u * (3 - 2 * u), nose = .07f;
            // a curl that ends pointing straight at the float
            float open = Mathf.Atan2(-shore.x, -shore.z), a = open + side * sweep * (1 - u) * (1 - u) * 1.5f, r = Mathf.Lerp(swims ? 1.35f : 1.0f, nose, swims ? e : u);
            var outward = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)); var at = centre + outward * r;
            var next = Mathf.Clamp01(u + .04f); float a2 = open + side * sweep * (1 - next) * (1 - next) * 1.5f, r2 = Mathf.Lerp(swims ? 1.35f : 1.0f, nose, swims ? next * next * (3 - 2 * next) : next);
            var way = centre + new Vector3(Mathf.Sin(a2), 0, Mathf.Cos(a2)) * r2 - at; way = way.sqrMagnitude > .000004f && u < .97f ? way.normalized : -outward;
            float speed = u < 1 ? 1 : .28f, clear = Mathf.Clamp01((now - born) / .5f);
            if (swims && bite < 0 && u >= 1) at += way * (.018f * Mathf.Sin((now - born) * 3.1f));
            if (bite >= 0) { float b = now - bite; at += way * (.05f * Mathf.Sin(Mathf.Min(1, b / .12f) * Mathf.PI * .5f)) + Vector3.Cross(Vector3.up, way) * (.018f * Mathf.Sin(b * 34)); speed = 2.2f; }
            if (gone >= 0)
            {
                // round on the spot, then off with a flick
                float g = now - gone, turn = Mathf.SmoothStep(0, 1, g / .16f) * 150 * side; way = Quaternion.Euler(0, turn, 0) * way; at += way * (3.4f * Mathf.Max(0, g - .06f) * (swims ? 1 : .1f));
                clear = 1 - Mathf.Clamp01((g - .10f) / .5f); speed = 3;
            }
            phase += Time.unscaledDeltaTime * 7.5f * speed;
            var across = Vector3.Cross(Vector3.up, way); float half = size * (swims ? .27f : .30f);
            for (int i = 0; i < Rings; i++)
            {
                float s = i / (Rings - 1f), sway = swims ? size * .11f * (.18f + s * s) * Mathf.Sin(phase - s * 3.6f) : 0;
                var p = at - way * (size * s) + across * sway; v[i * 2] = p - across * half; v[i * 2 + 1] = p + across * half;
            }
            transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); mesh.vertices = v; mesh.RecalculateBounds();
            if (cloud) { var w = new Color(.95f, .97f, 1f, .82f * (gone >= 0 ? 1 - Mathf.Clamp01((now - gone) / .7f) : Mathf.Clamp01((now - born) / .45f))); cloud.SetColor("_BaseColor", w); }
            var c = tone; c.a *= clear * (bite >= 0 && gone < 0 ? 1.2f : 1); ink.SetColor("_BaseColor", c);
        }

        void OnDestroy() { if (mesh) Destroy(mesh); if (ink) Destroy(ink); if (cloud) Destroy(cloud); if (pool) Destroy(pool.gameObject); }
    }
}
