// The basin uses the same rippling material as the island ponds. Fountain threads, drops and
// impact rings share meshes and loop in place. All distances are local metres from the waterline.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    [ExecuteAlways]
    public class WaterDisc : MonoBehaviour
    {
        public float radius = 1f;
        [Range(0, 1)] public float rimDepth = .4f;
        public float spoutHeight;
        public Material streamMaterial;

        const int Jets = 2, Beads = 3, Waves = 2;
        static readonly Vector3[] Directions = { new(-.87f, 0, -.49f), new(.70f, 0, .71f) };
        Mesh mesh, streams, bead;
        Material mat;
        Transform effects;
        readonly Transform[,] drops = new Transform[Jets, Beads];
        readonly MeshRenderer[,] rings = new MeshRenderer[Jets, Waves];

        void OnEnable()
        {
            var tpl = Resources.Load<Material>("Materials/Water");
            if (!tpl) return;
            mesh = Disc(radius, rimDepth);
            mat = new Material(tpl) { name = "Water (basin)", hideFlags = HideFlags.DontSave };
            var mf = GetComponent<MeshFilter>(); if (!mf) mf = gameObject.AddComponent<MeshFilter>();
            var mr = GetComponent<MeshRenderer>(); if (!mr) mr = gameObject.AddComponent<MeshRenderer>();
            mf.hideFlags = mr.hideFlags = HideFlags.DontSave;
            mf.sharedMesh = mesh; mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = true;
            if (!streamMaterial || spoutHeight <= 0) return;

            mat.SetFloat("_Rings", .12f);
            mat.SetFloat("_RippleStrength", .40f);
            mat.SetColor("_Foam", new Color(.72f, .88f, .85f));
            effects = PropFx.Child(transform, "落水", Vector3.zero);
            effects.gameObject.hideFlags = HideFlags.DontSave;
            streams = MakeStreams();
            Part("细喷流", streams, streamMaterial);
            bead = new Mesh { name = "水珠", hideFlags = HideFlags.DontSave };
            bead.vertices = new[] { Vector3.up, Vector3.right, Vector3.forward, Vector3.left, Vector3.back, Vector3.down };
            bead.triangles = new[] { 0,2,1, 0,3,2, 0,4,3, 0,1,4, 5,1,2, 5,2,3, 5,3,4, 5,4,1 };
            bead.RecalculateNormals(); bead.RecalculateBounds();
            var quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            var ring = Resources.Load<Material>("Materials/FxRing");
            for (int j = 0; j < Jets; j++)
            {
                for (int i = 0; i < Beads; i++) drops[j, i] = Part("水珠", bead, streamMaterial).transform;
                for (int i = 0; i < Waves; i++)
                {
                    var r = Part("落点波纹", quad, ring);
                    r.transform.localRotation = Quaternion.Euler(90, 0, 0);
                    r.transform.localPosition = StreamPoint(j, 1) + Vector3.up * (.012f + .003f * i);
                    rings[j, i] = r;
                }
            }
            AnimateWater(0);
        }

        MeshRenderer Part(string label, Mesh shape, Material material)
        {
            var g = PropFx.Child(effects, label, Vector3.zero).gameObject;
            g.hideFlags = HideFlags.DontSave;
            g.AddComponent<MeshFilter>().sharedMesh = shape;
            var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            return r;
        }

        Vector3 StreamPoint(int jet, float t)
        {
            float reach = radius * (jet == 0 ? .53f : .62f);
            float height = (.12f + 4f * spoutHeight * t) * (1 - t);
            return Directions[jet] * (.035f + reach * t) + Vector3.up * height;
        }

        Mesh MakeStreams()
        {
            const int steps = 8, sides = 5;
            var v = new List<Vector3>(); var normals = new List<Vector3>();
            var uv = new List<Vector2>(); var tri = new List<int>();
            for (int j = 0; j < Jets; j++)
            {
                var side = Vector3.Cross(Vector3.up, Directions[j]).normalized;
                int start = v.Count;
                for (int k = 0; k <= steps; k++)
                {
                    float t = .73f * k / steps;
                    var p = StreamPoint(j, t);
                    var up = Vector3.Cross(side, StreamPoint(j, t + .001f) - p).normalized;
                    for (int i = 0; i <= sides; i++)
                    {
                        float angle = 2 * Mathf.PI * i / sides;
                        var n = side * Mathf.Cos(angle) + up * Mathf.Sin(angle);
                        v.Add(p + n * Mathf.Lerp(.032f, .015f, t / .73f)); normals.Add(n); uv.Add(new(i / (float)sides, t));
                        if (k == 0 || i == sides) continue;
                        int a = start + (k - 1) * (sides + 1) + i, b = a + sides + 1;
                        tri.AddRange(new[] { a, a + 1, b, b, a + 1, b + 1 });
                    }
                }
            }
            var m = new Mesh { name = "两股细水", hideFlags = HideFlags.DontSave };
            m.SetVertices(v); m.SetNormals(normals); m.SetUVs(0, uv); m.SetTriangles(tri, 0); m.RecalculateBounds();
            return m;
        }

        void Update() { if (effects && Application.isPlaying) AnimateWater(Time.time); }

        void AnimateWater(float seconds)
        {
            for (int j = 0; j < Jets; j++)
            {
                float clock = seconds * 1.15f + j * .39f;
                var landing = StreamPoint(j, 1);
                for (int i = 0; i < Beads - 1; i++)
                {
                    float t = Mathf.Repeat(clock + i * .5f, 1);
                    var drop = drops[j, i];
                    drop.localPosition = StreamPoint(j, Mathf.Lerp(.77f, 1f, t));
                    drop.localScale = new Vector3(.021f, .039f, .021f);
                }
                float bounce = Mathf.Repeat(2 * clock, 1);
                var splash = drops[j, Beads - 1];
                splash.localPosition = landing + Directions[j] * (.08f * bounce)
                    + Vector3.up * (.013f + .34f * bounce * (1 - bounce));
                splash.localScale = Vector3.one * (.027f * (1 - bounce));
                for (int i = 0; i < Waves; i++)
                {
                    float t = Mathf.Repeat(clock + i * .5f, 1);
                    float size = radius * Mathf.Lerp(.07f, .50f, t);
                    var r = rings[j, i]; r.transform.localScale = new Vector3(size, size, 1);
                    PropFx.Tint(r, new Color(.77f, .94f, .94f, .58f * Mathf.Sin(Mathf.PI * t)));
                }
            }
        }

        void OnDisable()
        {
            if (effects) { effects.gameObject.SetActive(false); Release(effects.gameObject); effects = null; }
            Release(mesh); Release(mat); Release(streams); Release(bead);
        }

        static void Release(Object o)
        {
            if (!o) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        static Mesh Disc(float r, float rim)
        {
            const int sides = 32;
            var v = new List<Vector3> { Vector3.zero }; var c = new List<Color32> { new(255, 0, 0, 255) };
            var tri = new List<int>();
            foreach (float f in new[] { .62f, .85f, .95f, 1f })
            {
                int start = v.Count;
                for (int i = 0; i < sides; i++)
                {
                    float a = i * Mathf.PI * 2 / sides;
                    v.Add(new Vector3(Mathf.Cos(a) * r * f, 0, Mathf.Sin(a) * r * f));
                    // Only a few arcs of the rim enter the shader's foaming depth band (~.4).
                    float edge = rim + .19f * (.5f + .5f * Mathf.Sin(3 * a + .7f * Mathf.Sin(a)));
                    float d = Mathf.SmoothStep(1, edge, Mathf.InverseLerp(.62f, 1, f));
                    c.Add(new Color32((byte)(Mathf.Clamp01(d) * 255), 0, 0, 255));
                    int x = start + i, y = start + (i + 1) % sides;
                    if (start == 1) tri.AddRange(new[] { 0, y, x });
                    else tri.AddRange(new[] { x - sides, y - sides, x, y - sides, y, x });
                }
            }
            var m = new Mesh { name = "water disc", hideFlags = HideFlags.DontSave };
            m.SetVertices(v); m.SetColors(c); m.SetTriangles(tri, 0); m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }
    }
}
