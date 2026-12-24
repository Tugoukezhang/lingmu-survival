// 2026-12-23 (Claude): the clouds that can be stood on, flown through and closed round a pet: cards that face the lens (Resources/Shaders/SoftCloudCard)
// with pictures of real, soft, grainless clouds (tools/art/cloud_art.py). Used by the title, the first flight and the evolution.
// A card is a Transform: its scale x and y are its size in metres, its scale z how much of it is there (0..1).
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    public static class SoftCloud
    {
        // Above 1: the white of a cloud in the sun has to survive the tone curve of the picture. 建议
        public static readonly Color White = new Color(1.20f, 1.16f, 1.09f), Shade = new Color(.60f, .76f, .98f);              // a cloud of the morning
        public static readonly Color MistWhite = new Color(.90f, .87f, 1.00f), MistShade = new Color(.50f, .48f, .70f);         // the mist that muddles pets
        static readonly int WhiteId = Shader.PropertyToID("_White"), ShadeId = Shader.PropertyToID("_Shade"), CentreId = Shader.PropertyToID("_Centre");

        // The sheet of cloud_art.py, pixels of 2048 from the upper left corner. `foot`: where the cloud ends below, shares of its height.
        static readonly (int x, int y, int w, int h, float foot)[] Cells =
        {
            (0, 0, 1024, 640, .055f), (1024, 0, 1024, 640, .055f), (0, 640, 1024, 640, .055f), (1024, 640, 1024, 640, .055f),
            (0, 1280, 1024, 256, .12f), (1024, 1280, 1024, 256, .12f),
            (0, 1536, 512, 512, .5f), (512, 1536, 512, 512, .5f), (1024, 1536, 512, 512, .5f), (1536, 1536, 512, 512, .5f)
        };
        static readonly Mesh[] cards = new Mesh[20];
        // One metre wide; a heap and a bank stand on their foot, a puff has its middle at the origin.
        static Mesh Card(int cell, bool mirrored)
        {
            int key = cell * 2 + (mirrored ? 1 : 0); if (cards[key]) return cards[key];
            var c = Cells[cell]; float high = c.h / (float)c.w, low = -c.foot * high, u0 = c.x / 2048f, u1 = (c.x + c.w) / 2048f, v1 = 1 - c.y / 2048f, v0 = 1 - (c.y + c.h) / 2048f;
            if (mirrored) (u0, u1) = (u1, u0);
            var m = new Mesh { name = "cloud " + key, hideFlags = HideFlags.DontSave };
            m.vertices = new[] { new Vector3(-.5f, low), new Vector3(-.5f, low + high), new Vector3(.5f, low + high), new Vector3(.5f, low) };
            m.uv = new[] { new Vector2(u0, v0), new Vector2(u0, v1), new Vector2(u1, v1), new Vector2(u1, v0) };
            m.triangles = new[] { 0, 1, 2, 0, 2, 3 }; m.bounds = new Bounds(new Vector3(0, low + high * .5f), Vector3.one * 1.1f); return cards[key] = m;
        }

        // foot: how much of a heap's height dissolves at the bottom: mist lies on the sea, a cloud has an underside.
        public static Material Paint(Color white, Color shade, int queue = 3000, float haze = .5f, float foot = 0)
        {
            var m = new Material(Resources.Load<Shader>("Shaders/SoftCloudCard")) { name = "soft cloud", hideFlags = HideFlags.DontSave, renderQueue = queue };
            m.SetTexture("_Sheet", Resources.Load<Texture2D>("Textures/CloudSheet")); m.SetFloat("_Haze", haze); m.SetFloat("_Foot", foot); Tone(m, white, shade); return m;
        }
        public static void Tone(Material m, Color white, Color shade) { m.SetColor(WhiteId, white); m.SetColor(ShadeId, shade); }
        // Light falls on a pile of cards as a whole: its middle in the world and its radius.
        public static void Lit(Material m, Vector3 centre, float radius) => m.SetVector(CentreId, new Vector4(centre.x, centre.y, centre.z, radius));

        static Transform Put(string name, int cell, bool mirrored, Transform parent, Vector3 at, float wide, float high, Material m, int layer)
        {
            var g = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)) { layer = layer }; g.transform.SetParent(parent, false); g.GetComponent<MeshFilter>().sharedMesh = Card(cell, mirrored);
            var r = g.GetComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            g.transform.localPosition = at; g.transform.localScale = new Vector3(wide, wide * high, 1); return g.transform;
        }
        // kind: any number; the picture and its mirror follow from it.
        public static Transform Puff(Transform parent, Vector3 at, float size, Material m, int kind = 0, int layer = 0) => Put("puff", 6 + (kind & 3), (kind & 4) != 0, parent, at, size, 1, m, layer);
        public static Transform Heap(Transform parent, Vector3 at, float wide, Material m, int kind = 0, float high = 1, int layer = 0) => Put("heap", kind & 3, (kind & 4) != 0, parent, at, wide, high, m, layer);
        public static Transform Bank(Transform parent, Vector3 at, float wide, Material m, int kind = 0, float high = 1, int layer = 0) => Put("bank", 4 + (kind & 1), (kind & 2) != 0, parent, at, wide, high, m, layer);

        // A cloud to sit on, seen from -z of the parent: paws at the parent's origin, sunk a little into the soft top.
        public static Transform Cushion(Transform parent, float wide, int seed, Material m, int layer = 0)
        {
            var t = new GameObject("cushion").transform; t.SetParent(parent, false); t.gameObject.layer = layer;
            // bank 0 has its dome in the middle: once behind the paws, once, lower, before them; a round head at each shoulder
            int k = (seed & 1) * 2; Vector3 P(float x, float y, float z) => new Vector3(x, y, z) * wide;
            Bank(t, P(0, -.30f, .30f), wide * 1.16f, m, k, 1.78f, layer); Puff(t, P(.33f, -.15f, .22f), wide * .50f, m, seed + 1, layer); Puff(t, P(-.35f, -.17f, .16f), wide * .46f, m, seed + 2, layer);
            Bank(t, P(.02f, -.30f, -.18f), wide * 1.12f, m, k ^ 2, 1.24f, layer); Puff(t, P(.27f, -.24f, -.24f), wide * .36f, m, seed + 5, layer); Puff(t, P(-.24f, -.27f, -.22f), wide * .32f, m, seed + 4, layer); return t;
        }
    }
}
