// Sculpted 3D Studio Ghibli cottage furniture for HouseArea (replaces flat 2D billboard cutouts).
// Covers all 9 craftable furniture items in Rules.House.Furniture with warm matte gouache materials,
// soft bevelled wood/ceramic/fabric forms, and contact shadows.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    public static class FurnitureKit
    {
        static readonly Dictionary<int, Material> mats = new Dictionary<int, Material>();
        static Mesh sphereMesh, cubeMesh, cylMesh;

        static Color Hex(int rgb, float a = 1f) =>
            new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, a);

        static Material Mat(int rgb, int smoothPct = 12, bool emissive = false)
        {
            int key = (rgb << 8) | (smoothPct & 127) | (emissive ? 128 : 0);
            if (mats.TryGetValue(key, out var m) && m) return m;
            var tpl = Resources.Load<Material>(emissive ? "Materials/LitEmissive" : "Materials/Produce");
            var sh = tpl ? tpl.shader : Shader.Find("Universal Render Pipeline/Lit");
            m = new Material(sh) { name = $"Furn_{rgb:x6}", hideFlags = HideFlags.DontSave };
            var col = Hex(rgb);
            m.SetColor("_BaseColor", col);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothPct / 100f);
            if (emissive)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", col * 0.85f);
            }
            return mats[key] = m;
        }

        static Mesh Prim(PrimitiveType t)
        {
            if (t == PrimitiveType.Cube && cubeMesh) return cubeMesh;
            if (t == PrimitiveType.Sphere && sphereMesh) return sphereMesh;
            if (t == PrimitiveType.Cylinder && cylMesh) return cylMesh;
            var g = GameObject.CreatePrimitive(t);
            var m = g.GetComponent<MeshFilter>().sharedMesh;
            if (Application.isPlaying) Object.Destroy(g); else Object.DestroyImmediate(g);
            if (t == PrimitiveType.Cube) cubeMesh = m;
            else if (t == PrimitiveType.Sphere) sphereMesh = m;
            else if (t == PrimitiveType.Cylinder) cylMesh = m;
            return m;
        }

        static GameObject Part(Transform parent, string name, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat, Vector3 euler = default, bool shadow = true)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localEulerAngles = euler;
            g.transform.localScale = scale;
            g.AddComponent<MeshFilter>().sharedMesh = Prim(type);
            var r = g.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = shadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            r.receiveShadows = true;
            return g;
        }

        static void strut(Transform parent, string name, Vector3 a, Vector3 b, float dia, Material mat)
        {
            var d = b - a;
            if (d.sqrMagnitude < 1e-6f) return;
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            g.transform.localPosition = (a + b) * 0.5f;
            g.transform.localRotation = Quaternion.FromToRotation(Vector3.up, d.normalized);
            g.transform.localScale = new Vector3(dia, d.magnitude * 0.5f, dia);
            g.AddComponent<MeshFilter>().sharedMesh = Prim(PrimitiveType.Cylinder);
            var r = g.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
        }

        // model key, size in metres (height, or the longest side when fitHeight is false), turn: the models face +X,
        // so 90 turns them to face the camera (south); the rocking horse stays side-on so its rockers read
        static readonly Dictionary<string, (string key, float size, bool fitHeight, float yaw)> Models = new Dictionary<string, (string, float, bool, float)>
        {
            { "item_furn_chair", ("furn_chair", .95f, true, 90) },
            { "item_furn_table", ("furn_table", 1.6f, false, 90) },
            { "item_furn_plant", ("furn_plant", .9f, true, 90) },
            { "item_furn_shelf", ("furn_shelf", 1.65f, true, 90) },
            { "item_furn_lamp", ("furn_lamp", 1.6f, true, 90) },
            { "item_furn_chime", ("furn_chime", 1.45f, true, 90) },
            { "item_furn_horse", ("furn_horse", .92f, false, 0) },
            { "item_furn_petbed", ("furn_petbed", 1.05f, false, 90) },
        };

        static Material rugMat;
        static bool RugDecal(GameObject root)
        {
            if (!rugMat)
            {
                var tex = Resources.Load<Texture2D>("Furniture/rug_round");
                var tpl = Resources.Load<Material>("Materials/Produce");
                if (!tex) return false;
                rugMat = new Material(tpl ? tpl.shader : Shader.Find("Universal Render Pipeline/Lit")) { name = "Rug felt", hideFlags = HideFlags.DontSave };
                rugMat.SetTexture("_BaseMap", tex); rugMat.SetColor("_BaseColor", Color.white);
                rugMat.SetFloat("_AlphaClip", 1); rugMat.SetFloat("_Cutoff", .5f); rugMat.EnableKeyword("_ALPHATEST_ON");
                if (rugMat.HasProperty("_Smoothness")) rugMat.SetFloat("_Smoothness", 0f);
                rugMat.SetOverrideTag("RenderType", "TransparentCutout"); rugMat.renderQueue = 2450;
            }
            var q = Part(root.transform, "felt rug", PrimitiveType.Quad, new Vector3(0, .012f, 0), new Vector3(1.9f, 1.9f, 1f), rugMat, new Vector3(90, 0, 0), shadow: false);
            q.GetComponent<MeshRenderer>().receiveShadows = true;
            return true;
        }

        public static GameObject Build(Transform parent, string id, Vector3 centre, int rot)
        {
            var root = new GameObject(id);
            root.transform.SetParent(parent, false);
            root.transform.position = centre;
            root.transform.rotation = Quaternion.Euler(0, rot != 0 ? 90f : 0f, 0);

            if (RoomKit.Furnish(root, id)) return root;                       // 12-23 (Claude): the prop kit, tools/kit/rooms.py

            // Tripo models (11-27: Codex four-view sheets -> Tripo smart mesh, decimated to 5-8k triangles) replace the
            // primitive stand-ins below whenever the library has them; the rug is a painted felt decal.
            if (Models.TryGetValue(id, out var md) && ModelLibrary.Get && ModelLibrary.Get.Find(md.key)?.model)
            {
                var g = ModelLibrary.Place(md.key, root.transform, centre, md.size, md.fitHeight, md.yaw + root.transform.eulerAngles.y);
                g.transform.SetParent(root.transform, true);
                return root;
            }
            if (id == "item_furn_rug" && RugDecal(root)) return root;

            var oak = Mat(0xc9935b, 16);
            var oakDark = Mat(0x9b6b3e, 14);
            var oakLight = Mat(0xdfb27c, 15);
            var cream = Mat(0xf5ebd6, 8);
            var sage = Mat(0x7ca668, 10);
            var sageDark = Mat(0x527d47, 10);
            var coral = Mat(0xd96b59, 10);
            var mustard = Mat(0xe6b54c, 12);
            var terra = Mat(0xc66d47, 14);
            var brass = Mat(0xd8b25c, 38);

            switch (id)
            {
                case "item_furn_table":
                {
                    // 2x1 Ghibli carved country tea table with cream lace runner, teapot & twin teacups
                    foreach (float sx in new[] { -0.74f, 0.74f })
                        foreach (float sz in new[] { -0.32f, 0.32f })
                        {
                            strut(root.transform, "leg", new Vector3(sx, 0, sz), new Vector3(sx * 0.96f, 0.66f, sz * 0.96f), 0.085f, oakDark);
                            Part(root.transform, "foot", PrimitiveType.Sphere, new Vector3(sx, 0.04f, sz), new Vector3(0.095f, 0.07f, 0.095f), oak);
                        }
                    Part(root.transform, "apron", PrimitiveType.Cube, new Vector3(0, 0.61f, 0), new Vector3(1.56f, 0.09f, 0.70f), oakDark);
                    Part(root.transform, "top", PrimitiveType.Cube, new Vector3(0, 0.69f, 0), new Vector3(1.74f, 0.075f, 0.86f), oak);
                    Part(root.transform, "top bevel", PrimitiveType.Cube, new Vector3(0, 0.728f, 0), new Vector3(1.68f, 0.02f, 0.80f), oakLight);
                    // Cream linen runner
                    Part(root.transform, "runner", PrimitiveType.Cube, new Vector3(0, 0.742f, 0), new Vector3(0.54f, 0.014f, 0.88f), cream);
                    Part(root.transform, "runner trim", PrimitiveType.Cube, new Vector3(0, 0.746f, 0), new Vector3(0.42f, 0.012f, 0.86f), Mat(0xe6d4b3, 8));
                    // Porcelain teapot & two cups
                    var porcelain = Mat(0xfbf6ea, 32);
                    Part(root.transform, "tray", PrimitiveType.Cylinder, new Vector3(-0.06f, 0.758f, 0.02f), new Vector3(0.36f, 0.012f, 0.28f), oakDark);
                    Part(root.transform, "teapot", PrimitiveType.Sphere, new Vector3(-0.10f, 0.84f, 0.02f), new Vector3(0.18f, 0.16f, 0.18f), porcelain);
                    Part(root.transform, "lid", PrimitiveType.Cylinder, new Vector3(-0.10f, 0.92f, 0.02f), new Vector3(0.09f, 0.015f, 0.09f), coral);
                    Part(root.transform, "knob", PrimitiveType.Sphere, new Vector3(-0.10f, 0.945f, 0.02f), Vector3.one * 0.035f, brass);
                    strut(root.transform, "spout", new Vector3(-0.02f, 0.83f, 0.02f), new Vector3(0.05f, 0.89f, 0.02f), 0.028f, porcelain);
                    Part(root.transform, "cup 1", PrimitiveType.Cylinder, new Vector3(0.16f, 0.79f, -0.09f), new Vector3(0.075f, 0.038f, 0.075f), porcelain);
                    Part(root.transform, "cup 2", PrimitiveType.Cylinder, new Vector3(0.22f, 0.79f, 0.10f), new Vector3(0.075f, 0.038f, 0.075f), porcelain);
                    // Small vase with wildflower on left side
                    Part(root.transform, "vase", PrimitiveType.Cylinder, new Vector3(-0.52f, 0.81f, -0.08f), new Vector3(0.10f, 0.065f, 0.10f), Mat(0x78a8b8, 28));
                    Part(root.transform, "leaf", PrimitiveType.Sphere, new Vector3(-0.55f, 0.91f, -0.08f), new Vector3(0.11f, 0.05f, 0.06f), sage, new Vector3(0, 20, 28));
                    Part(root.transform, "bloom", PrimitiveType.Sphere, new Vector3(-0.50f, 0.95f, -0.07f), new Vector3(0.09f, 0.07f, 0.09f), mustard);
                    ContactShadow.AddStatic(root, 0.92f);
                    break;
                }
                case "item_furn_chair":
                {
                    // 1x1 Ghibli country armchair / cottage chair with sage cushion
                    foreach (float sx in new[] { -0.24f, 0.24f })
                        foreach (float sz in new[] { -0.23f, 0.23f })
                            strut(root.transform, "leg", new Vector3(sx, 0, sz), new Vector3(sx * 0.94f, 0.43f, sz * 0.94f), 0.062f, oakDark);
                    Part(root.transform, "seat frame", PrimitiveType.Cube, new Vector3(0, 0.44f, 0), new Vector3(0.58f, 0.065f, 0.56f), oak);
                    Part(root.transform, "cushion", PrimitiveType.Sphere, new Vector3(0, 0.49f, 0.01f), new Vector3(0.54f, 0.11f, 0.52f), sage);
                    foreach (float sx in new[] { -0.23f, 0.23f })
                        strut(root.transform, "post", new Vector3(sx, 0.45f, 0.22f), new Vector3(sx * 1.04f, 0.96f, 0.26f), 0.062f, oakDark);
                    Part(root.transform, "crest rail", PrimitiveType.Cube, new Vector3(0, 0.90f, 0.25f), new Vector3(0.54f, 0.13f, 0.055f), oak, new Vector3(-6, 0, 0));
                    Part(root.transform, "mid rail", PrimitiveType.Cube, new Vector3(0, 0.69f, 0.235f), new Vector3(0.46f, 0.08f, 0.045f), oakLight, new Vector3(-6, 0, 0));
                    Part(root.transform, "motif", PrimitiveType.Sphere, new Vector3(0, 0.90f, 0.22f), new Vector3(0.09f, 0.09f, 0.03f), mustard);
                    ContactShadow.AddStatic(root, 0.85f);
                    break;
                }
                case "item_furn_plant":
                {
                    // 1x1 Terracotta potted lush Ghibli broadleaf monstera/ficus
                    Part(root.transform, "saucer", PrimitiveType.Cylinder, new Vector3(0, 0.022f, 0), new Vector3(0.44f, 0.022f, 0.44f), Mat(0xab5838, 12));
                    Part(root.transform, "pot base", PrimitiveType.Cylinder, new Vector3(0, 0.19f, 0), new Vector3(0.36f, 0.17f, 0.36f), terra);
                    Part(root.transform, "pot rim", PrimitiveType.Cylinder, new Vector3(0, 0.35f, 0), new Vector3(0.42f, 0.042f, 0.42f), Mat(0xd47c54, 14));
                    Part(root.transform, "soil", PrimitiveType.Cylinder, new Vector3(0, 0.365f, 0), new Vector3(0.36f, 0.018f, 0.36f), Mat(0x5d402c, 6));
                    var leafSun = Mat(0x95c753, 12);
                    for (int i = 0; i < 9; i++)
                    {
                        float a = i * 2.399f + 0.4f;
                        float h = 0.48f + (i % 3) * 0.16f + i * 0.028f;
                        float rad = 0.12f + (i % 3) * 0.06f;
                        var tip = new Vector3(Mathf.Cos(a) * rad, h, Mathf.Sin(a) * rad);
                        strut(root.transform, "stem", new Vector3(0, 0.35f, 0), tip, 0.026f, sageDark);
                        var m = i % 3 == 0 ? leafSun : i % 2 == 0 ? sage : sageDark;
                        Part(root.transform, "leaf", PrimitiveType.Sphere, tip + new Vector3(Mathf.Cos(a) * 0.08f, 0.02f, Mathf.Sin(a) * 0.08f),
                            new Vector3(0.24f, 0.055f, 0.18f), m, new Vector3(18 + (i % 3) * 8, -a * Mathf.Rad2Deg, 12));
                    }
                    ContactShadow.AddStatic(root, 0.80f);
                    break;
                }
                case "item_furn_rug":
                {
                    // 2x2 Woven braided cottage rug lying flat on the floor (floor = true, non-blocking)
                    Part(root.transform, "fringe w", PrimitiveType.Cube, new Vector3(0, 0.006f, 0), new Vector3(1.90f, 0.008f, 1.66f), cream, shadow: false);
                    Part(root.transform, "fringe n", PrimitiveType.Cube, new Vector3(0, 0.006f, 0), new Vector3(1.66f, 0.008f, 1.90f), cream, shadow: false);
                    Part(root.transform, "outer weave", PrimitiveType.Cylinder, new Vector3(0, 0.011f, 0), new Vector3(1.82f, 0.009f, 1.82f), coral, shadow: false);
                    Part(root.transform, "sage band", PrimitiveType.Cylinder, new Vector3(0, 0.014f, 0), new Vector3(1.54f, 0.009f, 1.54f), sage, shadow: false);
                    Part(root.transform, "cream centre", PrimitiveType.Cylinder, new Vector3(0, 0.017f, 0), new Vector3(1.22f, 0.009f, 1.22f), Mat(0xf5e8cb, 6), shadow: false);
                    Part(root.transform, "gold medallion", PrimitiveType.Cylinder, new Vector3(0, 0.020f, 0), new Vector3(0.56f, 0.009f, 0.56f), mustard, shadow: false);
                    break;
                }
                case "item_furn_shelf":
                {
                    // 2x1 Storybook bookcase filled with colourful books, jars & trailing ivy
                    Part(root.transform, "plinth", PrimitiveType.Cube, new Vector3(0, 0.06f, 0), new Vector3(1.72f, 0.12f, 0.52f), oakDark);
                    Part(root.transform, "backboard", PrimitiveType.Cube, new Vector3(0, 0.74f, 0.21f), new Vector3(1.66f, 1.32f, 0.05f), Mat(0xb6824f, 12));
                    foreach (float sx in new[] { -0.82f, 0.82f })
                        Part(root.transform, "side", PrimitiveType.Cube, new Vector3(sx, 0.74f, 0), new Vector3(0.075f, 1.34f, 0.48f), oak);
                    foreach (float y in new[] { 0.48f, 0.92f, 1.38f })
                        Part(root.transform, "shelf", PrimitiveType.Cube, new Vector3(0, y, -0.01f), new Vector3(1.74f, 0.055f, 0.52f), y > 1.3f ? oakLight : oak);
                    int[] bookCols = { 0xc95b54, 0x5c8ab8, 0x7aa45b, 0xe0a947, 0x8d63a6, 0xd47c54, 0x4f8987 };
                    for (int row = 0; row < 2; row++)
                    {
                        float by = row == 0 ? 0.12f : 0.51f;
                        float x = -0.68f;
                        for (int b = 0; b < 9; b++)
                        {
                            float bw = 0.075f + (b % 3) * 0.018f, bh = 0.26f + ((b + row) % 3) * 0.045f;
                            float lean = b == 8 ? 14f : 0f;
                            Part(root.transform, "book", PrimitiveType.Cube, new Vector3(x + (b == 8 ? 0.05f : 0), by + bh * 0.5f, 0.02f),
                                new Vector3(bw, bh, 0.28f), Mat(bookCols[(b + row * 3) % bookCols.Length], 14), new Vector3(0, 0, lean));
                            x += bw + 0.016f;
                        }
                    }
                    // Top-shelf curios: glowing jar + potted ivy
                    Part(root.transform, "jar", PrimitiveType.Cylinder, new Vector3(0.38f, 1.04f, 0.01f), new Vector3(0.16f, 0.10f, 0.16f), Mat(0xffebb3, 40, true));
                    Part(root.transform, "cork", PrimitiveType.Cylinder, new Vector3(0.38f, 1.15f, 0.01f), new Vector3(0.11f, 0.025f, 0.11f), oakDark);
                    Part(root.transform, "ivy pot", PrimitiveType.Cylinder, new Vector3(-0.48f, 1.50f, 0), new Vector3(0.22f, 0.09f, 0.22f), terra);
                    for (int k = 0; k < 5; k++)
                        Part(root.transform, "ivy", PrimitiveType.Sphere, new Vector3(-0.62f - k * 0.05f, 1.54f - k * 0.11f, -0.16f),
                            new Vector3(0.15f, 0.09f, 0.12f), k % 2 == 0 ? sage : Mat(0x95c753, 12));
                    ContactShadow.AddStatic(root, 0.94f);
                    break;
                }
                case "item_furn_lamp":
                {
                    // 1x1 Warm glowing pleated cottage floor lamp
                    Part(root.transform, "base", PrimitiveType.Cylinder, new Vector3(0, 0.035f, 0), new Vector3(0.42f, 0.035f, 0.42f), oakDark);
                    Part(root.transform, "collar", PrimitiveType.Sphere, new Vector3(0, 0.09f, 0), new Vector3(0.18f, 0.10f, 0.18f), oak);
                    strut(root.transform, "post", new Vector3(0, 0.08f, 0), new Vector3(0, 1.18f, 0), 0.065f, oakDark);
                    Part(root.transform, "brass ring", PrimitiveType.Sphere, new Vector3(0, 0.72f, 0), new Vector3(0.11f, 0.07f, 0.11f), brass);
                    // Glowing warm pleated shade
                    var glowShade = Mat(0xffe9b5, 10, true);
                    Part(root.transform, "shade lower", PrimitiveType.Cylinder, new Vector3(0, 1.20f, 0), new Vector3(0.50f, 0.16f, 0.50f), glowShade);
                    Part(root.transform, "shade upper", PrimitiveType.Cylinder, new Vector3(0, 1.32f, 0), new Vector3(0.36f, 0.08f, 0.36f), glowShade);
                    Part(root.transform, "shade trim", PrimitiveType.Cylinder, new Vector3(0, 1.05f, 0), new Vector3(0.52f, 0.018f, 0.52f), coral);
                    Part(root.transform, "finial", PrimitiveType.Sphere, new Vector3(0, 1.43f, 0), Vector3.one * 0.065f, brass);
                    strut(root.transform, "pull cord", new Vector3(0.11f, 1.05f, -0.04f), new Vector3(0.11f, 0.88f, -0.04f), 0.014f, brass);
                    Part(root.transform, "pull bead", PrimitiveType.Sphere, new Vector3(0.11f, 0.87f, -0.04f), Vector3.one * 0.035f, brass);
                    ContactShadow.AddStatic(root, 0.72f);
                    break;
                }
                case "item_furn_chime":
                {
                    // 1x1 Wooden cottage wind-chime stand with glass bell & tanzaku slip
                    Part(root.transform, "base", PrimitiveType.Cylinder, new Vector3(0, 0.03f, 0), new Vector3(0.38f, 0.03f, 0.38f), oakDark);
                    strut(root.transform, "stand", new Vector3(-0.10f, 0.04f, 0), new Vector3(-0.06f, 1.24f, 0), 0.055f, oak);
                    strut(root.transform, "arm", new Vector3(-0.08f, 1.22f, 0), new Vector3(0.18f, 1.26f, 0), 0.045f, oak);
                    strut(root.transform, "cord", new Vector3(0.14f, 1.25f, 0), new Vector3(0.14f, 0.72f, 0), 0.012f, cream);
                    Part(root.transform, "glass dome", PrimitiveType.Sphere, new Vector3(0.14f, 1.06f, 0), new Vector3(0.20f, 0.18f, 0.20f), Mat(0xa6dce6, 55, true));
                    Part(root.transform, "clapper", PrimitiveType.Sphere, new Vector3(0.14f, 0.98f, 0), Vector3.one * 0.045f, coral);
                    Part(root.transform, "tanzaku", PrimitiveType.Cube, new Vector3(0.14f, 0.76f, 0), new Vector3(0.08f, 0.22f, 0.01f), cream, new Vector3(0, 18, 6));
                    Part(root.transform, "tanzaku motif", PrimitiveType.Cube, new Vector3(0.14f, 0.70f, -0.006f), new Vector3(0.078f, 0.06f, 0.012f), sage, new Vector3(0, 18, 6));
                    ContactShadow.AddStatic(root, 0.70f);
                    break;
                }
                case "item_furn_horse":
                {
                    // 1x1 Hand-carved wooden rocking horse
                    foreach (float sz in new[] { -0.18f, 0.18f })
                    {
                        Part(root.transform, "rocker", PrimitiveType.Cube, new Vector3(0, 0.045f, sz), new Vector3(0.76f, 0.045f, 0.055f), oakDark);
                        Part(root.transform, "rocker tip f", PrimitiveType.Sphere, new Vector3(-0.37f, 0.08f, sz), new Vector3(0.10f, 0.07f, 0.06f), oakDark);
                        Part(root.transform, "rocker tip b", PrimitiveType.Sphere, new Vector3(0.37f, 0.08f, sz), new Vector3(0.10f, 0.07f, 0.06f), oakDark);
                        strut(root.transform, "leg f", new Vector3(-0.22f, 0.05f, sz), new Vector3(-0.14f, 0.44f, sz * 0.6f), 0.05f, oak);
                        strut(root.transform, "leg b", new Vector3(0.22f, 0.05f, sz), new Vector3(0.14f, 0.44f, sz * 0.6f), 0.05f, oak);
                    }
                    Part(root.transform, "body", PrimitiveType.Cylinder, new Vector3(0, 0.46f, 0), new Vector3(0.22f, 0.24f, 0.22f), oakLight, new Vector3(0, 0, 90));
                    Part(root.transform, "saddle", PrimitiveType.Cube, new Vector3(0.02f, 0.56f, 0), new Vector3(0.22f, 0.06f, 0.24f), coral);
                    strut(root.transform, "neck", new Vector3(-0.16f, 0.48f, 0), new Vector3(-0.28f, 0.74f, 0), 0.13f, oakLight);
                    Part(root.transform, "head", PrimitiveType.Sphere, new Vector3(-0.34f, 0.76f, 0), new Vector3(0.22f, 0.15f, 0.14f), oakLight, new Vector3(0, 0, 18));
                    Part(root.transform, "mane", PrimitiveType.Cube, new Vector3(-0.21f, 0.66f, 0), new Vector3(0.06f, 0.24f, 0.04f), cream, new Vector3(0, 0, -24));
                    Part(root.transform, "tail", PrimitiveType.Sphere, new Vector3(0.30f, 0.48f, 0), new Vector3(0.18f, 0.10f, 0.08f), cream, new Vector3(0, 0, -28));
                    ContactShadow.AddStatic(root, 0.80f);
                    break;
                }
                default: // item_furn_petbed (2x1 woven basket bed with fluffy cream cushion)
                {
                    Part(root.transform, "basket Rim", PrimitiveType.Cylinder, new Vector3(0, 0.16f, 0), new Vector3(1.48f, 0.16f, 0.86f), oak);
                    Part(root.transform, "basket Lip", PrimitiveType.Cylinder, new Vector3(0, 0.30f, 0), new Vector3(1.54f, 0.04f, 0.90f), oakDark);
                    Part(root.transform, "cushion", PrimitiveType.Sphere, new Vector3(0, 0.24f, -0.02f), new Vector3(1.34f, 0.26f, 0.76f), cream);
                    Part(root.transform, "blanket", PrimitiveType.Sphere, new Vector3(0.32f, 0.28f, -0.04f), new Vector3(0.62f, 0.22f, 0.72f), mustard);
                    Part(root.transform, "pillow", PrimitiveType.Sphere, new Vector3(-0.42f, 0.35f, 0.06f), new Vector3(0.36f, 0.16f, 0.28f), coral, new Vector3(8, 16, -10));
                    ContactShadow.AddStatic(root, 0.92f);
                    break;
                }
            }
            return root;
        }
    }
}
