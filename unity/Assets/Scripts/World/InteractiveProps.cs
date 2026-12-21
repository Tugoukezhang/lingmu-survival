using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    // Shared, bounded set of runtime stamps. No per-particle GameObjects or material instances.
    public static class PropFx
    {
        static readonly Dictionary<string, Material> inks = new Dictionary<string, Material>();
        static readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        static Material solid;
        public static readonly Color Gold = new Color(1f, .81f, .36f);
        public static readonly Color Cream = new Color(1f, .97f, .82f);
        public static readonly Color Green = new Color(.54f, .83f, .35f);
        public static readonly Color Blue = new Color(.55f, .86f, 1f);

        public static Transform Child(Transform parent, string name, Vector3 pos)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = pos;
            return t;
        }

        public static void Tint(Renderer r, Color c)
        {
            r.GetPropertyBlock(block);
            block.SetColor("_BaseColor", c);
            block.SetColor("_Color", c);
            r.SetPropertyBlock(block);
            block.Clear();
        }

        public static GameObject Piece(Transform parent, string name, Vector3 pos, Vector3 size, Color tint,
            PrimitiveType type = PrimitiveType.Cube)
        {
            var g = GameObject.CreatePrimitive(type);
            g.name = name;
            var col = g.GetComponent<Collider>();
            if (col) { col.enabled = false; Object.Destroy(col); }
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localScale = size;
            var r = g.GetComponent<Renderer>();
            if (!solid)
            {
                var sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                if (sh) solid = new Material(sh) { name = "Prop wood and hardware" };
                // 12-07: matte like the painted props around them (URP Lit's default .5 put a white sheen streak on the
                // dock's fishing-ledge planks at noon) 建议
                if (solid && solid.HasProperty("_Smoothness")) solid.SetFloat("_Smoothness", .12f);
            }
            if (solid) r.sharedMaterial = solid;
            Tint(r, tint);
            return g;
        }

        public static Material Ink(string shape)
        {
            if (inks.TryGetValue(shape, out var old) && old) return old;
            var source = Resources.Load<Material>("Materials/FxAlpha");
            var mat = source ? new Material(source) :
                new Material(Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            mat.name = "World ink: " + shape;
            var tex = shape switch
            {
                "heart" => Resources.Load<Texture2D>("Vfx/PetBlush"),
                "heartline" => Resources.Load<Texture2D>("Vfx/AimHeart"),
                "gale mist" => Resources.Load<Texture2D>("Vfx/GaleMist"),
                "blade wake" => Resources.Load<Texture2D>("Vfx/ToolSweep"),
                _ => StampTexture(shape)
            };
            if (!tex) throw new System.InvalidOperationException($"Missing paint for {shape}");
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1);
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0);
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.DisableKeyword("_ALPHATEST_ON");
            mat.renderQueue = (int)RenderQueue.Transparent;
            inks[shape] = mat;
            return mat;
        }

        static Texture2D StampTexture(string shape)
        {
            const int n = 48;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) {
                name = shape, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + .5f) * 2 / n - 1, v = (y + .5f) * 2 / n - 1;
                    float a;
                    if (shape == "star")
                    {
                        float d = Mathf.Pow(Mathf.Abs(u), .62f) + Mathf.Pow(Mathf.Abs(v), .62f);
                        a = Mathf.Clamp01((1 - d) * 14);
                    }
                    else if (shape == "leaf") a = Mathf.Clamp01((1 - Mathf.Abs(v) - 1.8f * u * u) * 9);
                    else if (shape == "chip")   // docs/28 #4: a wood chip is a short slanted splinter, not a leaf
                    {
                        float len = .95f - Mathf.Abs(u), thick = .34f - Mathf.Abs(v + u * .16f) - u * u * .1f;
                        a = Mathf.Clamp01(Mathf.Min(len * 3, thick) * 16);
                    }
                    else if (shape == "white") a = 1;
                    // 12-06 (GaleFx): a soft annulus for ground rings; a band soft across, full along, for wind ribbons
                    else if (shape == "ring") { float d = Mathf.Sqrt(u * u + v * v); a = Mathf.Clamp01((1 - Mathf.Abs(d - .80f) / .17f) * 1.3f) * Mathf.Clamp01((1 - d) * 12); }
                    else if (shape == "band") a = Mathf.Pow(Mathf.Clamp01(1 - v * v), 1.6f);
                    else a = Mathf.Pow(Mathf.Clamp01(1 - u * u - v * v), shape == "mist" ? 2.4f : .65f);
                    pixels[y * n + x] = new Color(1, 1, 1, a);
                }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        public static ParticleSystem Emitter(Transform parent, string stamp, float gravity)
        {
            var go = Child(parent, stamp + " emitter", Vector3.zero).gameObject;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false; main.loop = true; main.maxParticles = 96;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Shape;
            main.gravityModifier = gravity;
            var em = ps.emission; em.enabled = false;
            var sh = ps.shape; sh.enabled = false;
            var sz = ps.sizeOverLifetime; sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, 1, 1, .12f));
            var fade = ps.colorOverLifetime;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(.9f, 0), new GradientAlphaKey(1, .25f), new GradientAlphaKey(0, 1) });
            fade.enabled = true; fade.color = grad;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = Ink(stamp); r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            ps.Play();
            return ps;
        }

        public static void Emit(ParticleSystem ps, Vector3 p, Vector3 v, Color c, float size, float life, float degrees = 0)
        {
            var e = new ParticleSystem.EmitParams {
                position = p, velocity = v, startColor = c, startSize = size, startLifetime = life, rotation = degrees
            };
            ps.Emit(e, 1);
        }

        public static void Bits(Vector3 p, string stamp, Color a, Color b, int count, float speed, float gravity,
            float size, float life, float spread = .05f, Vector3 bias = default)
        {
            var ps = Emitter(null, stamp, gravity);
            ps.transform.position = p;
            for (int i = 0; i < count; i++)
            {
                var d = Random.insideUnitCircle;
                var side = new Vector3(d.x, 0, d.y);
                Emit(ps, p + side * spread, bias + (side + Vector3.up * Random.Range(.55f, 1.35f)) * speed,
                    Color.Lerp(a, b, Random.value), size * Random.Range(.6f, 1.2f), life * Random.Range(.72f, 1),
                    stamp == "heart" ? Random.Range(-18, 18) : Random.Range(0, 360));
            }
            Object.Destroy(ps.gameObject, life + .15f);
        }
    }

    [DisallowMultipleComponent]
    public class ChestProp : MonoBehaviour
    {
        public bool IsOpen { get; private set; }
        Transform bottom, lid, shaft;
        Light glow;
        ParticleSystem hints;
        Renderer beamRenderer;
        Bounds box;
        float cut, elapsed = -1, hintAt;
        bool fallback, released;
        Vector3 restScale, restPos, towards;
        readonly List<Mesh> owned = new List<Mesh>();

        struct V
        {
            public int index;
            public Vector3 p, n;
            public Vector2 uv;
            public Color32 color;
            public static V Between(V a, V b, float k) => new V {
                index = -1, p = Vector3.LerpUnclamped(a.p, b.p, k), n = Vector3.Lerp(a.n, b.n, k).normalized,
                uv = Vector2.Lerp(a.uv, b.uv, k), color = Color32.Lerp(a.color, b.color, k)
            };
        }

        // A builder per half per input renderer. Keep UV seams, vertex colours and submesh/material assignments.
        sealed class Half
        {
            readonly int[] remap;
            readonly Vector3 origin;
            readonly List<Vector3> p = new List<Vector3>(), normals = new List<Vector3>();
            readonly List<Vector2> uv = new List<Vector2>();
            readonly List<Color32> colors = new List<Color32>();
            readonly List<int>[] faces;
            public Half(int count, int subs, Vector3 origin)
            {
                remap = new int[count]; this.origin = origin;
                faces = new List<int>[subs];
                for (int i = 0; i < subs; i++) faces[i] = new List<int>();
            }
            int Vertex(V v)
            {
                if (v.index >= 0 && remap[v.index] != 0) return remap[v.index] - 1;
                int i = p.Count;
                p.Add(v.p - origin); normals.Add(v.n); uv.Add(v.uv); colors.Add(v.color);
                if (v.index >= 0) remap[v.index] = i + 1;
                return i;
            }
            public void Tri(int sub, V a, V b, V c)
            {
                if (Vector3.Cross(b.p - a.p, c.p - a.p).sqrMagnitude <= 1e-20f) return;
                faces[sub].Add(Vertex(a)); faces[sub].Add(Vertex(b)); faces[sub].Add(Vertex(c));
            }
            public Mesh Bake(bool hasNormals)
            {
                if (p.Count == 0) return null;
                var mesh = new Mesh { name = "Chest shell", indexFormat = p.Count > 65534 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.SetVertices(p); mesh.SetUVs(0, uv); mesh.SetColors(colors);
                if (hasNormals) mesh.SetNormals(normals);
                mesh.subMeshCount = faces.Length;
                for (int i = 0; i < faces.Length; i++) mesh.SetTriangles(faces[i], i, false);
                if (!hasNormals) mesh.RecalculateNormals();
                mesh.RecalculateTangents(); mesh.RecalculateBounds();
                return mesh;
            }
        }

        static void Clip(V[] input, V[] poly, float y, bool upper, int sub, Half dest)
        {
            int n = 0;
            V a = input[2];
            bool inside = (a.p.y > y) == upper;
            for (int i = 0; i < 3; i++)
            {
                V b = input[i]; bool next = (b.p.y > y) == upper;
                if (inside != next) poly[n++] = V.Between(a, b, (y - a.p.y) / (b.p.y - a.p.y));
                if (next) poly[n++] = b;
                a = b; inside = next;
            }
            for (int i = 2; i < n; i++) dest.Tri(sub, poly[0], poly[i - 1], poly[i]);
        }

        void Awake()
        {
            restPos = transform.localPosition; restScale = transform.localScale;
            var sources = new List<Renderer>();
            bool any = false;
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer))) continue;
                sources.Add(r);
                var b = r.localBounds;
                var m = transform.worldToLocalMatrix * r.transform.localToWorldMatrix;
                for (int j = 0; j < 8; j++)
                {
                    var p = m.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents,
                        new Vector3((j & 1) == 0 ? -1 : 1, (j & 2) == 0 ? -1 : 1, (j & 4) == 0 ? -1 : 1)));
                    if (!any) { box = new Bounds(p, Vector3.zero); any = true; } else box.Encapsulate(p);
                }
            }
            if (!any || box.size.y < .0001f || box.size.x < .0001f || box.size.z < .0001f)
                box = new Bounds(Vector3.up * .32f, new Vector3(.84f, .64f, .63f));
            cut = box.min.y + box.size.y * .56f;
            bottom = PropFx.Child(transform, "base", Vector3.zero);
            lid = PropFx.Child(transform, "lid", Hinge());
            bool ok = false;
            try { ok = TrySplit(sources); }
            catch (UnityException) { ok = false; }
            catch (System.ArgumentException) { ok = false; }
            if (ok) foreach (var r in sources) r.enabled = false;
            else
            {
                // Atomic fallback: never leave half the imported chest missing. Use its intact body and add a real cap.
                fallback = true;
                bottom.gameObject.SetActive(false); lid.gameObject.SetActive(false);
                Destroy(bottom.gameObject); Destroy(lid.gameObject);
                bottom = PropFx.Child(transform, "base", Vector3.zero);
                if (!any) PropFx.Piece(bottom, "wooden box", box.center, box.size, new Color(.42f, .23f, .11f));
                cut = box.max.y - .025f * box.size.y;
                lid = PropFx.Child(transform, "lid", Hinge());
                var s = box.size;
                PropFx.Piece(lid, "oak cap", new Vector3(0, .055f * s.y, s.z * .5f),
                    new Vector3(s.x * 1.02f, s.y * .13f, s.z), new Color(.64f, .37f, .17f));
                foreach (int sign in new[] { -1, 1 })
                    PropFx.Piece(lid, "brass strap", new Vector3(sign * .32f * s.x, .063f * s.y, .5f * s.z),
                        new Vector3(.045f * s.x, .14f * s.y, s.z * 1.01f), PropFx.Gold);
            }
            var inset = new Vector3(box.size.x * .86f, box.size.y * .025f, box.size.z * .84f);
            PropFx.Piece(bottom, "velvet well", new Vector3(box.center.x, cut - inset.y, box.center.z), inset, new Color(.17f, .09f, .065f));
            PropFx.Piece(lid, "lid lining", new Vector3(0, inset.y * .4f, box.extents.z), inset, new Color(.43f, .23f, .12f));
            hints = PropFx.Emitter(transform, "star", 0);
            hintAt = Time.time + Random.value;
        }

        Vector3 Hinge() => new Vector3(box.center.x, cut, box.min.z);

        bool TrySplit(List<Renderer> sources)
        {
            if (sources.Count == 0 || GetComponentInChildren<LODGroup>()) return false;
            long total = 0;
            foreach (var r in sources)
            {
                var mf = r.GetComponent<MeshFilter>();
                if (!(r is MeshRenderer) || !mf || !mf.sharedMesh || !mf.sharedMesh.isReadable) return false;
                var m = mf.sharedMesh;
                total += m.vertexCount;
                if (total > 240000) return false;
                for (int j = 0; j < m.subMeshCount; j++) if (m.GetTopology(j) != MeshTopology.Triangles) return false;
            }
            bool loMade = false, hiMade = false;
            foreach (var r in sources)
            {
                var mesh = r.GetComponent<MeshFilter>().sharedMesh;
                var m = transform.worldToLocalMatrix * r.transform.localToWorldMatrix;
                var nm = m.inverse.transpose;
                var pts = mesh.vertices; var ns = mesh.normals; var cols = mesh.colors32; var uv = mesh.uv;
                bool normals = ns.Length == pts.Length;
                var verts = new V[pts.Length];
                for (int i = 0; i < pts.Length; i++)
                    verts[i] = new V { index = i, p = m.MultiplyPoint3x4(pts[i]),
                        n = normals ? nm.MultiplyVector(ns[i]).normalized : Vector3.up,
                        uv = uv.Length == pts.Length ? uv[i] : Vector2.zero, color = cols.Length == pts.Length ? cols[i] : (Color32)Color.white };
                var low = new Half(pts.Length, mesh.subMeshCount, Vector3.zero);
                var high = new Half(pts.Length, mesh.subMeshCount, lid.localPosition);
                var tri = new V[3]; var tmp = new V[4];
                bool flip = m.determinant < 0;
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    var indices = mesh.GetTriangles(sub);
                    for (int k = 0; k + 2 < indices.Length; k += 3)
                    {
                        tri[0] = verts[indices[k]]; tri[1] = verts[indices[k + (flip ? 2 : 1)]];
                        tri[2] = verts[indices[k + (flip ? 1 : 2)]];
                        Clip(tri, tmp, cut, false, sub, low);
                        Clip(tri, tmp, cut, true, sub, high);
                    }
                }
                bool Mount(Transform parent, Mesh part)
                {
                    if (!part) return false;
                    owned.Add(part);
                    var go = PropFx.Child(parent, r.name, Vector3.zero).gameObject;
                    go.layer = r.gameObject.layer;
                    go.AddComponent<MeshFilter>().sharedMesh = part;
                    var re = go.AddComponent<MeshRenderer>();
                    re.sharedMaterials = r.sharedMaterials; re.shadowCastingMode = r.shadowCastingMode; re.receiveShadows = r.receiveShadows;
                    var mpb = new MaterialPropertyBlock(); r.GetPropertyBlock(mpb); re.SetPropertyBlock(mpb);
                    return true;
                }
                loMade |= Mount(bottom, low.Bake(normals)); hiMade |= Mount(lid, high.Bake(normals));
            }
            return loMade && hiMade;
        }

        public void SetOpened()
        {
            IsOpen = true; elapsed = -1;
            transform.localPosition = restPos; transform.localScale = restScale;
            lid.localRotation = Quaternion.Euler(-108, 0, 0);
            if (shaft) shaft.gameObject.SetActive(false);
            if (hints) hints.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        public void Open(Vector3 heroPos)
        {
            if (IsOpen) return;
            IsOpen = true; elapsed = 0; released = false;
            towards = Vector3.ProjectOnPlane(heroPos - transform.position, Vector3.up).normalized;
            hints.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        void ReleaseLight()
        {
            Lingmu.UI.GameAudio.Play("sparkle");
            shaft = PropFx.Child(transform, "gold spilling out", new Vector3(box.center.x, cut, box.center.z));
            const int n = 24;
            var v = new Vector3[2 * n]; var colors = new Color[2 * n]; var tris = new int[n * 6];
            for (int i = 0; i < n; i++)
            {
                float a = i * 2 * Mathf.PI / n;
                var d = new Vector3(Mathf.Cos(a) * box.size.x, 0, Mathf.Sin(a) * box.size.z);
                v[2 * i] = d * .24f; v[2 * i + 1] = d * .37f + Vector3.up * box.size.y * 1.65f;
                colors[i * 2] = new Color(1, .79f, .34f, .64f); colors[i * 2 + 1] = new Color(1, .91f, .61f, 0);
                int j = 2 * ((i + 1) % n), k = 6 * i;
                tris[k] = i * 2; tris[k + 1] = i * 2 + 1; tris[k + 2] = j;
                tris[k + 3] = j; tris[k + 4] = i * 2 + 1; tris[k + 5] = j + 1;
            }
            var mesh = new Mesh { name = "Treasure rays", vertices = v, colors = colors, triangles = tris };
            owned.Add(mesh);
            shaft.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            beamRenderer = shaft.gameObject.AddComponent<MeshRenderer>(); beamRenderer.sharedMaterial = PropFx.Ink("white");
            beamRenderer.shadowCastingMode = ShadowCastingMode.Off; beamRenderer.receiveShadows = false;
            glow = shaft.gameObject.AddComponent<Light>(); glow.type = LightType.Point;
            glow.color = PropFx.Gold; glow.range = 2.4f; glow.shadows = LightShadows.None;
            GameplayFx.Chest(transform.position);   // 12-12 (QT, F5 wiring): a matte glow oval and rising motes replace the 27-star burst
        }

        void Update()
        {
            if (!IsOpen)
            {
                if (Time.time >= hintAt)
                {
                    float a = Time.time * 2.1f;
                    var p = transform.TransformPoint(box.center + new Vector3(Mathf.Sin(a) * box.extents.x * .78f,
                        box.extents.y * (1.06f + .16f * Mathf.Cos(a)), Mathf.Cos(a) * box.extents.z * .66f));
                    PropFx.Emit(hints, p, Vector3.up * .10f, PropFx.Gold, .06f + .024f * Mathf.Sin(a), .86f, a * 12);
                    hintAt = Time.time + .50f + .19f * Mathf.Cos(a);
                }
                return;
            }
            if (elapsed < 0) return;
            elapsed += Time.deltaTime;
            float down = elapsed < .09f ? Mathf.SmoothStep(0, 1, elapsed / .09f) :
                1 - Mathf.SmoothStep(0, 1, (elapsed - .09f) / .13f);
            transform.localScale = Vector3.Scale(restScale, Vector3.Lerp(Vector3.one, new Vector3(1.12f, .84f, 1.12f), down));
            float t = Mathf.Clamp01((elapsed - .09f) / .33f), x = t - 1;
            float swing = 1 + 2.8f * x * x * x + 1.8f * x * x;
            lid.localRotation = Quaternion.Euler(-108 * swing, 0, 0);
            if (fallback) transform.localPosition = restPos + Vector3.up * (.085f * Mathf.Sin(t * Mathf.PI));
            if (elapsed >= .09f && !released) { released = true; ReleaseLight(); }
            if (shaft)
            {
                float light = Mathf.SmoothStep(0, 1, (elapsed - .09f) / .10f) *
                    (1 - Mathf.SmoothStep(0, 1, (elapsed - .28f) / .36f));   // QT F5: the beam ends with the motes 建议
                shaft.localScale = new Vector3(1, .25f + .75f * light, 1);
                PropFx.Tint(beamRenderer, new Color(1, 1, 1, light)); glow.intensity = light * 2.5f;
            }
            if (elapsed >= .86f) SetOpened();
        }

        void OnDestroy() { foreach (var m in owned) if (m) Destroy(m); }
    }

    [DisallowMultipleComponent]
    public class DoorProp : MonoBehaviour
    {
        // For an authored door this is the hinged panel, NOT the centre of the doorway.
        public Transform panelHinge;
        static readonly List<DoorProp> live = new List<DoorProp>();
        Quaternion shut;
        Renderer spill;
        Light lamp;
        bool ready;
        float age = -1, angle, from;
        void OnEnable() => live.Add(this);
        void OnDisable() => live.Remove(this);

        public static DoorProp At(Transform parent, Vector3 threshold, Vector3 outward)
        {
            foreach (var d in live)
                if (d && d.gameObject.scene == parent.gameObject.scene && (d.transform.position - threshold).sqrMagnitude < 1.15f)
                    return d;
            var root = new GameObject("Doorway").transform;
            root.SetParent(parent, true);
            root.position = threshold - outward * .40f;
            root.rotation = Quaternion.LookRotation(outward, Vector3.up);
            return root.gameObject.AddComponent<DoorProp>();
        }

        void Start() => Build();
        void Build()
        {
            if (ready) return;
            ready = true;
            if (!panelHinge)
                panelHinge = PropFx.Child(transform, "hinge", Vector3.zero);
            shut = panelHinge.localRotation;
            var pool = PropFx.Piece(transform, "threshold light", new Vector3(0, .022f, .36f),
                new Vector3(1.28f, .96f, 1), Color.white, PrimitiveType.Quad);
            pool.transform.localRotation = Quaternion.Euler(90, 0, 0);
            spill = pool.GetComponent<Renderer>(); spill.sharedMaterial = PropFx.Ink("mist");
            spill.shadowCastingMode = ShadowCastingMode.Off; spill.receiveShadows = false;
            lamp = PropFx.Child(transform, "porch glow", new Vector3(0, .68f, .18f)).gameObject.AddComponent<Light>();
            lamp.type = LightType.Point; lamp.shadows = LightShadows.None; lamp.range = 1.8f; lamp.color = new Color(1, .74f, .44f);
            Draw(0);
        }

        public void SwingOpen()
        {
            Build(); from = angle; age = 0; Draw(Mathf.Max(angle, .05f));
            PropFx.Bits(transform.position + Vector3.up * .45f, "star", PropFx.Gold, PropFx.Cream, 8, .55f, -.03f, .075f, .65f, .18f);
        }
        void Draw(float a)
        {
            angle = a;
            if (panelHinge && panelHinge.childCount > 0) panelHinge.localRotation = shut * Quaternion.Euler(0, -84 * a, 0);
            PropFx.Tint(spill, new Color(1, .80f, .46f, .06f + .36f * a));
            lamp.intensity = .08f + a * 1.05f;
        }
        void Update()
        {
            if (age < 0) return;
            age += Time.deltaTime;
            if (age < .31f)
            {
                float x = age / .31f - 1;
                Draw(Mathf.LerpUnclamped(from, 1, 1 + 2.2f * x * x * x + 1.2f * x * x));
            }
            else Draw(1 - Mathf.SmoothStep(0, 1, (age - .82f) / .37f));
            if (age >= 1.19f) age = -1;
        }
    }

    // World samples, not baked-in arcs: the ribbon follows the animated head of this particular tool.
    [DefaultExecutionOrder(180)]
    public class ToolTrail : MonoBehaviour
    {
        struct Sample { public Vector3 tip, grip; public float at; }
        readonly List<Sample> path = new List<Sample>(32);
        readonly List<Vector3> vertices = new List<Vector3>(256);
        readonly List<Color32> colors = new List<Color32>(256);
        readonly List<int> indices = new List<int>(1024);
        Transform tool;
        Vector3 tipLocal, previous;
        bool havePrevious;
        float start, end, lastMotion;
        Mesh mesh;
        MeshRenderer draw;
        const float Life = .205f;
        readonly List<Vector2> uv = new List<Vector2>(288);

        public void Arm(Transform grip, Vector3 tip, float delay, float duration)
        {
            tool = grip; tipLocal = tip; start = Time.time + delay; end = start + duration;
            path.Clear(); havePrevious = false;
        }
        public void Release() { tool = null; havePrevious = false; }
        void Awake()
        {
            mesh = new Mesh { name = "Swing crescent" }; mesh.MarkDynamic();
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            draw = gameObject.AddComponent<MeshRenderer>(); draw.sharedMaterial = PropFx.Ink("blade wake");
            draw.shadowCastingMode = ShadowCastingMode.Off; draw.receiveShadows = false; draw.enabled = false;
        }
        static Vector3 Curve(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t) =>
            .5f * (2 * b + (-a + c) * t + (2 * a - 5 * b + 4 * c - d) * (t * t) + (-a + 3 * b - 3 * c + d) * (t * t * t));
        void LateUpdate()
        {
            float now = Time.time;
            while (path.Count > 0 && now - path[0].at > Life) path.RemoveAt(0);
            if (tool && now >= start && now <= end)
            {
                var tip = tool.TransformPoint(tipLocal);
                float travel = havePrevious ? Vector3.Distance(tip, previous) : 0;
                // A low frame rate can put consecutive samples far apart on an otherwise continuous swing.
                if (travel > Mathf.Max(.65f, Time.deltaTime * 18f) || now - lastMotion > .105f) path.Clear();
                if (!havePrevious || travel > Mathf.Max(.004f, Time.deltaTime * .22f))
                {
                    if (path.Count == 32) path.RemoveAt(0);
                    path.Add(new Sample { tip = tip, grip = tool.position, at = now }); lastMotion = now;
                }
                previous = tip; havePrevious = true;
            }
            if (path.Count < 2) { draw.enabled = false; return; }
            vertices.Clear(); indices.Clear(); colors.Clear(); uv.Clear();
            int sections = (path.Count - 1) * 3;
            for (int i = 0; i <= sections; i++)
            {
                int j = Mathf.Min(i / 3, path.Count - 2);
                float k = (i - j * 3) / 3f;
                var a = path[Mathf.Max(0, j - 1)]; var b = path[j]; var c = path[j + 1]; var d = path[Mathf.Min(path.Count - 1, j + 2)];
                var tip = Curve(a.tip, b.tip, c.tip, d.tip, k);
                var grip = Curve(a.grip, b.grip, c.grip, d.grip, k);
                float along = (float)i / sections, fresh = Mathf.Clamp01(1 - (now - Mathf.Lerp(b.at, c.at, k)) / Life);
                float belly = Mathf.Sqrt(Mathf.Max(0, Mathf.Sin(Mathf.PI * along)));
                // Keep the highlight on the moving tip and fade both margins into transparent paint.
                var radius = (tip - grip).normalized * (.022f + .20f * belly);
                vertices.Add(transform.InverseTransformPoint(tip - radius));
                vertices.Add(transform.InverseTransformPoint(tip));
                vertices.Add(transform.InverseTransformPoint(tip + radius));
                float u = along;
                uv.Add(new Vector2(u, .31f)); uv.Add(new Vector2(u, .49f)); uv.Add(new Vector2(u, .67f));
                var ink = new Color(1, 1, .96f, Mathf.Sqrt(fresh) * Mathf.Clamp01(2 * belly));
                colors.Add(ink); colors.Add(ink); colors.Add(ink);
                if (i == 0) continue;
                int h = (i - 1) * 3;
                for (int q = h; q < h + 2; q++)
                {
                    indices.Add(q); indices.Add(q + 3); indices.Add(q + 1);
                    indices.Add(q + 1); indices.Add(q + 3); indices.Add(q + 4);
                }
            }
            mesh.Clear(); mesh.SetVertices(vertices); mesh.SetColors(colors); mesh.SetUVs(0, uv); mesh.SetTriangles(indices, 0);
            draw.enabled = true;
        }
        void OnDestroy() { if (mesh) Destroy(mesh); }
    }
}
