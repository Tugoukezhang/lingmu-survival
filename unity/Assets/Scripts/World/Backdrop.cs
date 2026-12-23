using System.Collections.Generic;
using Lingmu.Rules;
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    // 12-12 (QS, review round 10): Face the settled orbit camera before coroutine screenshots. 建议
    [DefaultExecutionOrder(90)]
    public class Backdrop : MonoBehaviour
    {
        public Vector3 centre;
        public float seaHeight = -9f, islandRadius = 22f;
        public int seed = 3;
        public IslandWalkMap outline;
        // 「乘风」 battle (UI/GaleView): no cloud or painted card inside this sphere (xyz centre, w radius), so none cuts
        // through the arena floating out over the cloud sea. Null = everything shows.
        public static Vector4? KeepClear;

        class Cloud
        {
            public Transform t;
            public MeshRenderer r;
            public Color ink;
            // 12-12 (QS, review round 10): Only island cards use distance haze. Cloud strokes keep their authored values.
            public float angle, radius, y, speed, phase, width, halfDiagonal, opacity, bob;
            public float? haze;
            public bool sky, hasHaze;
        }

        readonly List<Cloud> clouds = new List<Cloud>();
        readonly List<(Transform t, MeshRenderer r, float phase)> beams = new List<(Transform, MeshRenderer, float)>();
        readonly List<Object> owned = new List<Object>();
        static readonly int Base = Shader.PropertyToID("_BaseColor"), Map = Shader.PropertyToID("_BaseMap"), Haze = Shader.PropertyToID("_Haze");
        const float HorizonDrift = .035f;   // degrees per second, shared by the far cumulus and high streaks
        // 12-12 (QS, review round 10): Reduce the chalk-white step from the sky to the painted sea. 建议
        const float SeaLift = 1.03f;
        Material isles;
        static readonly int SeaTone = Shader.PropertyToID("_LingmuSeaTone");
        static Color Lift(Color c, float k, float alpha = 1) => new Color(c.r * k, c.g * k, c.b * k, c.a * alpha);
        // 12-12 (QR, review round 9): Borrow the cool end of the horizon shelf's palette for the atmospheric wash, capped at 15% opacity. 建议
        static readonly Color ShadeInk = new Color(.76f, .81f, .89f, .15f);
        Material sea, layer, ridge, sky, oldSky, wisps, shade;
        Color seaInk, layerInk;
        float initialTurn, cloudStart;
        Transform root;
        Mesh[] quads;
        Material beamWash, cumulus;
        MeshRenderer townBeam, farBank;
        static readonly int Sweep = Shader.PropertyToID("_LingmuBeacon");
        MaterialPropertyBlock block;

        static float E(float lo, float hi, float x)
        {
            float t = Mathf.InverseLerp(lo, hi, x); return t * t * (3 - 2 * t);
        }
        T Own<T>(T o) where T : Object { o.hideFlags = HideFlags.DontSave; owned.Add(o); return o; }
        Material Template(string key)
        {
            var m = Resources.Load<Material>("Materials/" + key);
            return m ? Own(new Material(m)) : null;
        }
        Material Soft(Texture tex)
        {
            var m = Own(new Material(Shader.Find("Universal Render Pipeline/Unlit")));
            m.SetTexture(Map, tex); m.SetColor(Base, Color.white);
            m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0); m.SetFloat("_ZWrite", 0);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_Cull", (float)CullMode.Off); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent"); m.renderQueue = 3000;
            return m;
        }
        // the drifting cloud cards: Lingmu/SkyCard with the scene fog (as the URP Unlit they were) and melting into the
        // cloud sea over their last metres above it, so no straight cut shows where a bank dips under the plane (M-04)
        Material CloudCard(Texture tex)
        {
            var sh = Shader.Find("Lingmu/SkyCard"); if (!sh) return Soft(tex);
            var m = Own(new Material(sh)); m.SetTexture(Map, tex); m.SetColor(Base, Color.white);
            m.SetFloat("_UseFog", 1); Melt(m); m.renderQueue = 3000; return m;
        }
        // 12-12 (QS, review round 10): Spread the lower edges of low clouds across 6 m of mist. 建议
        void Melt(Material m) { if (m && m.HasProperty("_SeaFade")) { m.SetFloat("_SeaY", seaHeight); m.SetFloat("_SeaFade", 6f); } }
        static void Unshadow(Renderer r) { r.receiveShadows = false; r.shadowCastingMode = ShadowCastingMode.Off; }

        Texture2D Picture(string label, int w, int h, System.Func<float, float, Color> paint, bool repeat = false)
        {
            var pix = new Color32[w * h];
            for (int y = 0; y < h; ++y) for (int x = 0; x < w; ++x)
                pix[y * w + x] = paint((x + .5f) / w, (y + .5f) / h);
            var tex = Own(new Texture2D(w, h, TextureFormat.RGBA32, true));
            tex.name = label; tex.wrapModeU = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            tex.wrapModeV = TextureWrapMode.Clamp; tex.SetPixels32(pix); tex.Apply(true, true); return tex;
        }

        void Start()
        {
            // 12-12 (QT, precision round): GrassField now trims its own atlas clones, including those built after the sky starts.
            cloudStart = Time.time;
            root = new GameObject("cloud banks").transform; root.SetParent(transform, false);
            block = new MaterialPropertyBlock();
            quads = new Mesh[5];
            for (int k = 0; k < quads.Length; ++k) quads[k] = MakeQuad(k);
            sea = Template("CloudSea"); layer = Template("CloudLayer");
            var mistSource = Resources.Load<Material>("Materials/MistCard");
            if (!mistSource) mistSource = Resources.Load<Material>("Materials/CloudCard");
            Texture mistTexture = mistSource ? mistSource.GetTexture(Map) : null;
            if (!mistTexture)
                mistTexture = Picture("pearl cloud atlas", 256, 256, (u, v) =>
                {
                    float x = Mathf.Repeat(u * 2, 1) * 2 - 1, y = Mathf.Repeat(v * 2, 1) * 2 - 1;
                    float n = Mathf.PerlinNoise(u * 21, v * 21);
                    float d = x * x + (y + .12f * Mathf.Cos(7 * x)) * (y + .12f * Mathf.Cos(7 * x)) * 1.7f;
                    var c = Color.Lerp(new Color(.78f, .83f, .91f), new Color(1, .97f, .87f), E(-.6f, .5f, y + n * .35f));
                    c.a = 1 - E(.40f, .91f, d + .21f * (n - .5f)); return c;
                });
            var veil = CloudCard(mistTexture);
            if (mistSource) veil.SetColor(Base, mistSource.GetColor(Base));
            if (sea) { seaInk = sea.GetColor(Base); Plane("cloud sea", seaHeight, sea); }
            if (layer)
            {
                // 11-28 review: draw below the sky cards (2950) so the grazing plane's tiled alpha cannot stripe the painted clouds.
                layer.renderQueue = 2949;
                layerInk = layer.GetColor(Base); Plane("cloud layer", seaHeight + 1f, layer);
            }
            // 12-12 (QR, review round 9): Keep the depth cue between the sea and its drifting veil as a broad pocket of cooler air, not a cast shadow.
            {
                var shadeTex = Picture("island shade", 64, 64, (u, v) =>
                {
                    // 12-12 (QR, review round 9): A broad exp(-2r²) falloff with its outer half feathered reaches zero with no slope at the rim. 建议
                    float x = u * 2 - 1, y = v * 2 - 1, d = x * x + y * y;
                    float a = Mathf.Exp(-2f * d) * (1 - E(.25f, 1f, d));
                    return new Color(1, 1, 1, a);
                });
                shade = Soft(shadeTex); shade.SetColor(Base, ShadeInk); shade.renderQueue = 2948;
                var go = GameObject.CreatePrimitive(PrimitiveType.Quad); go.name = "island shade";
                Destroy(go.GetComponent<Collider>()); go.transform.SetParent(root, false);
                go.transform.SetPositionAndRotation(new Vector3(centre.x, seaHeight + .5f, centre.z), Quaternion.Euler(90, 0, 0));
                // 12-12 (QR, review round 9): Spread the wash across 3.4 island radii so it extends gently beyond the hull and cliff. 建议
                float across = LandRadius() * 3.4f; go.transform.localScale = new Vector3(across, across, 1);
                var r = go.GetComponent<Renderer>(); r.sharedMaterial = shade; Unshadow(r);
            }

            var cumTex = Resources.Load<Texture2D>("Sky/cumulus_sheet");
            var isleTex = Resources.Load<Texture2D>("Sky/islands_sheet");
            Material Sheet(Texture2D tex)
            {
                if (!tex) return null;
                var m = Template("SkyCard"); if (!m) return Soft(tex);
                m.SetTexture(Map, tex); Melt(m); return m;
            }
            // 12-12 (QS, review round 10): Keep the island sheet so its air colour can track weather and time.
            cumulus = Sheet(cumTex); isles = Sheet(isleTex);
            if (!cumulus) cumulus = Own(new Material(veil));
            cumulus.renderQueue = 2950;
            if (cumulus.HasProperty("_Billow")) cumulus.SetFloat("_Billow", .65f);
            if (cumulus.HasProperty("_UseFog")) cumulus.SetFloat("_UseFog", 0);
            if (isles) isles.renderQueue = 2951;
            var rnd = new System.Random(seed ^ 27011 ^ (Mathf.RoundToInt(centre.x) * 397) ^ Mathf.RoundToInt(centre.z));
            float R() => (float)rnd.NextDouble();

            BuildRidge();
            float mid = Mathf.Max(64, LandRadius() + 36), bearing = 56 + R() * 15;
            // Every fourth wisp begins in front of a neighbour. Its narrow painted centre crosses the rock
            // below the grass shelf. The world-space radii also give parallax when the player walks.
            for (int i = 0; i < 12; ++i)
            {
                float angle = bearing + i * 30 + (i % 4 == 0 ? 0 : (R() - .5f) * 9);
                Add("cliff mist", veil, i % 4, angle, mid + R() * 4, seaHeight + 9.5f + (R() - .5f),
                    28 + R() * 8, 8 + R() * 2, .12f, R(), .34f, .22f, false, .56f);
            }
            for (int i = 0; i < 10; ++i)
                Add("horizon cloud", cumulus, i % 4, bearing + 18 + i * 36 + (R() - .5f) * 11,
                    mid + 172 + R() * 14, seaHeight + 16 + R() * 12, 63 + R() * 26, 39 + R() * 13,
                    HorizonDrift, R(), .74f, .45f, true, .40f);
            if (isles)
            {
                for (int i = 0; i < 3; ++i)
                {
                    float w = 27 + R() * 4;
                    // 12-12 (QS, review round 10): Replace fixed neighbour haze with actual camera range.
                    Add("neighbour island", isles, i == 2 ? 3 : i, bearing + i * 120, mid + 31 + R() * 5,
                        seaHeight + 12.5f, w, w, 0, 0, .94f, 0, true, null);
                }
                // Cell 2 is the windmill. It stays fixed in a break between neighbouring islands.
                // 12-12 (QS, review round 10): The windmill recedes on the same continuous curve.
                Add("windmill island", isles, 2, bearing + 52, mid + 122, seaHeight + 16,
                    44, 44, 0, 0, .93f, 0, true, null);
            }
            // 12-07 (QI, GPT round 5 #3 + Antigravity #2: "a white sheet with a blue crease; a wall meeting a floor"): low cumulus
            // tops sitting in the cloud sea between the island and the horizon, their feet melting into it (SeaFade), so the sea
            // has rounded masses at middle distance. Low contrast, some haze, a slow drift; drawn after the islands so their
            // random draws (and places) stay as they were 建议
            for (int i = 0; i < 14; ++i)
            {
                float w = 22 + R() * 14, h = w * (.42f + R() * .1f);
                // 12-12 (QS, review round 10): Stagger cloud heads across the seam without changing the seeded placements. 建议
                Add("sea puff", cumulus, i % 4, bearing + 9 + i * (360f / 14) + (R() - .5f) * 14,
                    LandRadius() + 20 + R() * 46, seaHeight + h * (.32f + .12f * Mathf.Sin(i * 2.4f)), w, h, HorizonDrift * .6f, R(), .62f, .3f, false, .30f);
            }
            // 12-08 (QK, GPT + Antigravity round 6: "beside the hull and under the cliff the sea is still a blank sheet; the island's
            // foot plunges straight into a plane"): a ring of low, broad puffs a few metres off the cliff foot. Their tops stay
            // 3-6 m under the turf and their feet melt into the sea, so the rock sinks into cloud rather than a floor 建议
            // 12-08 (QM, GPT round 7 #1: "below the gondola cliff, piling and hull all end against the same wash; no depth cue
            // for the drop"): the ring rises 2.6 m, so its crests show just under the cliff foot (rings end at -6.9 m) and
            // well below the deck; the feet still melt into the sea 建议
            const float CliffFootLift = 2.6f;
            for (int i = 0; i < 16; ++i)
            {
                float w = 13 + R() * 8, h = w * (.40f + R() * .08f);
                Add("cliff-foot puff", cumulus, i % 4, bearing + 4 + i * (360f / 16) + (R() - .5f) * 10,
                    LandRadius() * .92f + 4 + R() * 9, seaHeight + h * .12f + CliffFootLift, w, h, HorizonDrift * .4f, R(), .70f, .25f, false, .22f);
            }
            BuildWisps(mid + 186);
            var cam = Camera.main; if (cam) cam.farClipPlane = Mathf.Max(600, cam.farClipPlane);
            oldSky = RenderSettings.skybox;
            if (oldSky && oldSky.HasProperty("_Rotation"))
            {
                sky = Own(new Material(oldSky)); initialTurn = sky.GetFloat("_Rotation"); RenderSettings.skybox = sky;
            }
            BuildSunbeams();
        }

        void Plane(string label, float y, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Plane); go.name = label;
            Destroy(go.GetComponent<Collider>()); go.transform.SetParent(root, false);
            go.transform.position = new Vector3(centre.x, y, centre.z); go.transform.localScale = new Vector3(135, 1, 135);
            var r = go.GetComponent<Renderer>(); r.sharedMaterial = mat; Unshadow(r);
        }

        // A radial mesh, not a vertical cylinder. From above one sees its sloping sunward shoulder;
        // at player height its irregular crest closes the slit between the plane and the cumulus cards.
        void BuildRidge()
        {
            var tex = Picture("cloud shelf wash", 192, 96, (u, v) =>
            {
                float a = 2 * Mathf.PI * u;
                float noise = Mathf.PerlinNoise(12 + 2.4f * Mathf.Cos(a), 8 + 2.4f * Mathf.Sin(a) + v * 4);
                var c = Color.Lerp(new Color(.76f, .81f, .89f), new Color(.997f, .955f, .856f),
                    E(.12f, .88f, .47f * noise + .58f * Mathf.Sin(Mathf.PI * v)));
                // 12-12 (QS, review round 10): Feather both ends of the existing wash, breaking up the uniform belt with its own noise. 建议
                c.a = (.36f + .38f * noise) * E(0, .42f, v) * (1 - E(.46f, 1, v)); return c;
            }, true);
            // 12-12 (QS, review round 10): A single rising slope blends into the sky. The old folded crest exposed an opaque silhouette. 建议
            ridge = Soft(tex); ridge.renderQueue = 2949;
            float[] radius = { 46, 62, 78, 98, 124, 154 };
            float[] level = { .05f, 1.1f, 3f, 6f, 10f, 15f };
            const int n = 112;
            var verts = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            for (int j = 0; j < radius.Length; ++j) for (int i = 0; i <= n; ++i)
            {
                float a = i * 2 * Mathf.PI / n;
                float swell = .68f * Mathf.Sin(7 * a + seed % 19 + j * .42f) + .32f * Mathf.Sin(13 * a - j * .51f);
                float r = radius[j] + 2.4f * swell;
                // 12-12 (QS, review round 10): Keep the transparent foot above the sea and let successive shoulders rise unevenly. 建议
                float lift = level[j] + Mathf.Min(2.2f, .55f * level[j]) * swell;
                verts.Add(new Vector3(Mathf.Cos(a) * r, seaHeight + lift, Mathf.Sin(a) * r));
                uv.Add(new Vector2(7f * i / n, j / (radius.Length - 1f)));
                if (j == 0 || i == 0) continue;
                int d = verts.Count - 1, c = d - 1, b = d - n - 1, p = b - 1;
                tri.Add(p); tri.Add(b); tri.Add(c); tri.Add(b); tri.Add(d); tri.Add(c);
            }
            var mesh = Own(new Mesh { name = "rolling cloud shelf" });
            mesh.SetVertices(verts); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0); mesh.RecalculateBounds();
            var go = new GameObject("cloud shelf"); go.transform.SetParent(root, false); go.transform.position = centre;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = ridge; Unshadow(mr);
        }

        Mesh MakeQuad(int k)
        {
            var m = Own(new Mesh { name = "cloud card " + k });
            float s = k == 4 ? 1 : .5f, u = k == 4 ? 0 : k % 2 * .5f, v = k < 2 ? .5f : 0;
            const float pad = .001f;
            m.vertices = new[] { new Vector3(-.5f,-.5f,0), new Vector3(.5f,-.5f,0), new Vector3(.5f,.5f,0), new Vector3(-.5f,.5f,0) };
            m.uv = new[] { new Vector2(u+pad,v+pad), new Vector2(u+s-pad,v+pad), new Vector2(u+s-pad,v+s-pad), new Vector2(u+pad,v+s-pad) };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 }; m.RecalculateBounds(); return m;
        }

        // High streaks on the outer edge of the distant cloud layer, up to about 25 degrees above the horizon.
        void BuildWisps(float r)
        {
            wisps = Template("SkyWisps"); if (!wisps) return;
            wisps.SetFloat("_Drift", HorizonDrift * (20f / 360f));   // LingmuSkyWisps wraps 20 noise cells round the sky
            const int seg = 72;
            float y0 = r * (14f / 330f), y1 = r * (160f / 330f);
            var v = new Vector3[(seg + 1) * 2]; var uv = new Vector2[v.Length]; var tri = new int[seg * 6];
            for (int i = 0; i <= seg; i++)
            {
                float a = i * Mathf.PI * 2 / seg, x = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r;
                v[i * 2] = new Vector3(x, y0, z); v[i * 2 + 1] = new Vector3(x, y1, z);
                uv[i * 2] = new Vector2((float)i / seg, 0); uv[i * 2 + 1] = new Vector2((float)i / seg, 1);
                if (i == seg) continue;
                int b = i * 2, k = i * 6;
                tri[k] = b; tri[k + 1] = b + 1; tri[k + 2] = b + 2; tri[k + 3] = b + 2; tri[k + 4] = b + 1; tri[k + 5] = b + 3;
            }
            var mesh = Own(new Mesh { name = "sky wisps band", vertices = v, uv = uv, triangles = tri });
            mesh.bounds = new Bounds(new Vector3(0, (y0 + y1) / 2, 0), new Vector3(r * 2, y1 - y0, r * 2));
            var go = new GameObject("sky wisps"); go.transform.SetParent(root, false); go.transform.position = centre;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = wisps; Unshadow(mr);
        }

        float LandRadius()
        {
            if (!outline) outline = FindAnyObjectByType<IslandWalkMap>();
            if (!outline || outline.Cols == 0 || outline.Rows == 0) return islandRadius;
            float dx = Mathf.Max(Mathf.Abs(centre.x), Mathf.Abs(outline.Cols * HomeIslandLayout.TileSize - centre.x));
            float dz = Mathf.Max(Mathf.Abs(centre.z), Mathf.Abs(-outline.Rows * HomeIslandLayout.TileSize - centre.z));
            return Mathf.Max(islandRadius, new Vector2(dx, dz).magnitude);
        }

        // 12-12 (QS, review round 10): A null haze tells the island card to use atmospheric perspective.
        void Add(string label, Material mat, int tile, float angle, float radius, float y, float width, float height,
            float speed, float phase, float opacity, float bob, bool skyCard, float? haze)
        {
            var go = new GameObject(label); go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = quads[tile];
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; Unshadow(r);
            go.transform.localScale = new Vector3(width, height, 1);
            clouds.Add(new Cloud { t = go.transform, r = r, angle = angle, radius = radius, y = y, width = width,
                speed = speed, phase = phase * 6.28318f, opacity = opacity, bob = bob, sky = skyCard,
                halfDiagonal = .5f * Mathf.Sqrt(width * width + height * height),
                haze = haze, hasHaze = mat.HasProperty(Haze), ink = mat.HasProperty(Base) ? mat.GetColor(Base) : Color.white });
        }

        // Use the painted sky atlas at three depths. All cards leave with the temporary first-sail tower.
        internal void SailMist(Transform tower, Quaternion bearing)
        {
            if (!cumulus) return;
            void Bank(int tile, float x, float y, float depth, float width)
            {
                var t = PropFx.Child(tower, "passing cloud", bearing * new Vector3(x, y, depth));
                t.localRotation = bearing;
                t.localScale = new Vector3(width, width * .46f, 1);
                t.gameObject.AddComponent<MeshFilter>().sharedMesh = quads[tile];
                var r = t.gameObject.AddComponent<MeshRenderer>(); r.sharedMaterial = cumulus;
                Unshadow(r);
            }
            Bank(1, -4.7f, -2.8f, 4.2f, 14);
            Bank(3, 4.65f, -2.4f, 3.75f, 12);
            Bank(0, -.8f, -4.15f, -3.6f, 10);
        }

        void BuildSunbeams()
        {
            var mat = Template("FxAdd"); if (!mat) return;
            mat.SetTexture(Map, Resources.Load<Texture2D>("Vfx/SunThread"));
            beamWash = mat;
            var rnd = new System.Random(seed * 41 + 3);
            float R() => (float)rnd.NextDouble();
            for (int i = 0; i < 5; ++i)
            {
                var go = new GameObject("sunbeam"); go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = quads[4];
                var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; Unshadow(r);
                float a = (-40 + i * 24 + R() * 10) * Mathf.Deg2Rad, rad = islandRadius * (.45f + R() * .65f);
                go.transform.position = centre + new Vector3(Mathf.Sin(a) * rad, 9 + R() * 3, Mathf.Cos(a) * rad);
                go.transform.localScale = new Vector3(4.5f + R() * 3.5f, 22 + R() * 6, 1);
                beams.Add((go.transform, r, R() * 6.28f));
            }
        }

        void NightLighthouse(Game.GameSession session, Vector3 eye, float drift)
        {
            var town = session ? session.Area as Game.TownArea : null;
            bool festival = town && town.SweepPhase > 0 && town.SweepPhase < 1;
            bool visible = session && session.S.world?.lighthouseBossDone == true && !KeepClear.HasValue &&
                (festival || ((session.Area is Game.HomeArea or Game.ExpeditionArea) && GameTime.PhaseAt(session.S.clock) != "day"));
            if (!visible)
            {
                if (townBeam && townBeam.gameObject.activeSelf)
                {
                    townBeam.gameObject.SetActive(false);
                    if (farBank) farBank.gameObject.SetActive(false);
                    Shader.SetGlobalVector(Sweep, Vector4.zero);
                }
                return;
            }
            if (!townBeam)
            {
                if (!beamWash) return;
                var go = new GameObject("远方灯塔光"); go.transform.SetParent(root, false);
                var filter = go.AddComponent<MeshFilter>();
                if (festival) filter.sharedMesh = quads[4];
                else
                {
                    // A continuous strip follows the painted shaft. Its local origin stays on the lantern.
                    var bearing = session.Area is Game.HomeArea ? (Vector3.left - Vector3.forward * .188f).normalized
                        : (Vector3.left + Vector3.forward).normalized;
                    go.transform.position = centre + bearing * 88 + Vector3.up * 2.1f;
                    var beam = Own(new Mesh { name = "lighthouse sweep" });
                    beam.vertices = new Vector3[] {
                        new(-1.24f,0,-.8f), new(1.24f,0,-.8f), new(-2.35f,0,9),
                        new(2.35f,0,9), new(-4.65f,0,28), new(4.65f,0,28) };
                    beam.uv = new Vector2[] { new(0,1), new(1,1), new(0,.66f), new(1,.66f), new(0,0), new(1,0) };
                    beam.triangles = new[] { 0,2,1, 1,2,3, 2,4,3, 3,4,5 };
                    if (isles)
                    {
                        var bank = PropFx.Child(root, "远方灯塔岛", Vector3.zero);
                        bank.gameObject.AddComponent<MeshFilter>().sharedMesh = quads[4];
                        farBank = bank.gameObject.AddComponent<MeshRenderer>();
                        var dusk = Own(new Material(isles));
                        dusk.SetTexture(Map, Resources.Load<Texture2D>("Sky/BeaconIsle"));
                        dusk.SetFloat("_SeaFade", 0);
                        dusk.SetFloat(Haze, .21f);
                        dusk.renderQueue = 2952;
                        farBank.sharedMaterial = dusk; Unshadow(farBank);
                    }
                    filter.sharedMesh = beam;
                }
                var wash = Own(new Material(beamWash));
                wash.SetTexture(Map, Resources.Load<Texture2D>("Vfx/CanopyRay"));
                wash.SetFloat("_Cull", (float)CullMode.Off);
                townBeam = go.AddComponent<MeshRenderer>(); townBeam.sharedMaterial = wash; Unshadow(townBeam);
            }
            if (!townBeam.gameObject.activeSelf) townBeam.gameObject.SetActive(true);
            // A single camera-facing brush turns once over the near tower while the villagers look up.
            if (festival)
            {
                float phase = town.SweepPhase;
                var ray = Quaternion.Euler(-7, -83 - 194 * phase, 0) * Vector3.forward;
                var normal = Vector3.ProjectOnPlane(eye - town.Lantern, ray);
                if (normal.sqrMagnitude < .001f) normal = Vector3.up;
                townBeam.transform.SetPositionAndRotation(town.Lantern + ray * 4.35f, Quaternion.LookRotation(normal, -ray));
                townBeam.transform.localScale = new Vector3(1.68f, 9.3f, 1);
                var ink = new Color(1, .76f, .44f);
                ink.a = .38f * Mathf.SmoothStep(0, 1, Mathf.Min(phase, 1 - phase) * 5);
                block.Clear(); block.SetColor(Base, ink); townBeam.SetPropertyBlock(block);
                return;
            }
            var spin = Quaternion.Euler(-4, drift * (360f / 32f), 0);
            var axis = spin * Vector3.right;
            var origin = townBeam.transform.position;
            var view = (eye - origin).normalized;
            var up = Vector3.ProjectOnPlane(view, spin * Vector3.forward);
            townBeam.transform.rotation = Quaternion.LookRotation(spin * Vector3.forward, up.sqrMagnitude > .0001f ? up : Vector3.up);
            if (farBank)
            {
                if (!farBank.gameObject.activeSelf) farBank.gameObject.SetActive(true);
                // The centre of the painted glass sits 27% above the midpoint of the square.
                var bank = farBank.transform;
                bank.localScale = Vector3.one * 15;
                bank.SetPositionAndRotation(origin - Vector3.up * 4.12f, Quaternion.LookRotation(new Vector3(-view.x, 0, -view.z)));
                block.Clear(); block.SetColor("_HazeColor", RenderSettings.fogColor);
                block.SetColor(Base, Color.Lerp(Color.white, new Color(.63f, .71f, .89f), session.OutdoorNight));
                farBank.SetPropertyBlock(block);
            }
            // The reflection depends only on bearing, independent of how the camera sees the beam.
            float facing = Vector3.Dot(centre - origin, townBeam.transform.forward);
            float gain = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(65, 82, facing)) * session.OutdoorNight;
            Shader.SetGlobalVector(Sweep, new Vector4(axis.x, axis.z, -Vector3.Dot(axis, origin), gain));
            float range = Vector3.Distance(eye, townBeam.transform.position);
            float fog = RenderSettings.fog ? Mathf.InverseLerp(RenderSettings.fogEndDistance, RenderSettings.fogStartDistance, range) : 1;
            var gold = new Color(1, .81f, .52f, .64f * Mathf.Sqrt(fog) * E(.05f, .45f, up.magnitude));
            block.Clear(); block.SetColor(Base, gold); townBeam.SetPropertyBlock(block);
        }

        // 12-12 (QS, review round 10): Camera distance, card facing and daylight now agree in the captured frame.
        void Update()
        {
            if (!root) return;
            float t = Time.time, drift = t - cloudStart;
            if (sea) sea.SetTextureOffset(Map, new Vector2(t * .0016f, t * .0009f));
            if (layer) layer.SetTextureOffset(Map, new Vector2(-t * .0026f, t * .0011f));
            if (sky) sky.SetFloat("_Rotation", initialTurn + t * .25f);
            var tint = Color.white; float strength = .085f;
            var beamInk = new Color(1, .93f, .75f);
            var session = Game.GameSession.I;
            if (session != null && session.S != null)
            {
                var (rgb, dark) = GameTime.TintAt(session.S.clock);
                var c = new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);
                tint = Color.Lerp(Color.white, c, .8f) * Mathf.Lerp(1, .45f, Mathf.Clamp01((float)dark * 1.35f));
                // 12-13 (QU, review round 10): Lower the night cloud sea along with the horizon, retaining the painted cloud contrast. 建议
                tint *= 1 - .32f * session.OutdoorNight;
                float hr = session.S.clock / 60f;
                float morn = E(5.8f, 6.8f, hr) * (1 - E(8.2f, 10.2f, hr));
                float dusk = E(16, 17.4f, hr) * (1 - E(18.8f, 19.6f, hr));
                strength = Mathf.Max(morn * .11f, dusk * .14f);
                if (dusk > morn) beamInk = new Color(1, .79f, .56f);
            }
            tint.a = 1;
            // 12-07 night (Antigravity, two rounds: "the cloud sea is a flat grey-white floor; the whole picture looks hazy"):
            // the painted sea is bright and billowy (mean 230 237 245), but the grading's neutral tone mapping pulls an unlit
            // white down to about 214 grey and flattens the billows. Only the sea and its veil are lifted to make up for it
            // (still under the bloom threshold), and the veil thins so the billows show through. 建议
            if (sea)
            {
                var shown = Lift(seaInk * tint, SeaLift); sea.SetColor(Base, shown);
                // 12-23 (Claude): the foot of the cliffs melts into this colour: the plane's ink times the mean of its painting (230 237 245)
                var ink = shown.linear; Shader.SetGlobalVector(SeaTone, new Vector4(ink.r * .79f, ink.g * .85f, ink.b * .91f, 1));
            }
            if (layer) layer.SetColor(Base, Lift(layerInk * tint, SeaLift, .70f));
            // 12-12 (QR, review round 9): Follow the horizon's changing light so the wash cannot become a fixed patch at dusk or night.
            if (shade) shade.SetColor(Base, ShadeInk * tint);
            if (ridge) ridge.SetColor(Base, tint);
            // 12-12 (QS, review round 10): SkyCard tints after haze. Divide out that tint so distant islands converge to the live fog colour. 建议
            var skyTint = Color.Lerp(Color.white, tint, .87f);
            if (wisps) wisps.SetColor(Base, skyTint);
            if (isles && isles.HasProperty(Haze))
            {
                var air = RenderSettings.fogColor;
                isles.SetColor("_HazeColor", new Color(air.r / skyTint.r, air.g / skyTint.g, air.b / skyTint.b));
            }
            var cam = Camera.main; var cp = cam ? cam.transform.position : centre;
            // 12-13 (QU, review round 10): Start linear haze beyond the far island corner. Leave expedition's night fog to UpdateNight. 建议
            if (cam && session && session.S != null && !session.indoor && !KeepClear.HasValue &&
                !(session.Area is Game.ExpeditionArea && Night.IsFoggy(session.S.clock)))
            {
                var forward = cam.transform.forward;
                float rim = outline ? (Mathf.Abs(forward.x) * outline.Cols + Mathf.Abs(forward.z) * outline.Rows)
                    * (.5f * HomeIslandLayout.TileSize) : islandRadius;
                float clear = session.Area is Game.ExpeditionArea ? 45 : 30;
                float start = Mathf.Max(clear, Vector3.Dot(centre - cp, forward) + rim + Game.GameSession.HeroHeight);
                RenderSettings.fogStartDistance = start;
                RenderSettings.fogEndDistance = start + 138;
            }
            NightLighthouse(session, cp, drift);
            // 12-23 (Claude): white cut-outs lay round the foot of the dark island at night
            float dim = session ? 1 - .38f * session.OutdoorNight : 1; var puffs = new Color(dim, dim, dim, 1);
            foreach (var c in clouds)
            {
                float a = (c.angle + drift * c.speed) * Mathf.Deg2Rad;
                var p = new Vector3(centre.x + Mathf.Cos(a) * c.radius,
                    c.y + c.bob * Mathf.Sin(drift * .16f + c.phase), centre.z + Mathf.Sin(a) * c.radius);
                c.t.position = p;
                var delta = p - cp; float range = delta.magnitude; delta.y = 0;
                if (cam && delta.sqrMagnitude > .001f) c.t.rotation = Quaternion.LookRotation(delta);
                // 12-12 (QS, review round 10): Use the same tint as the air compensation above.
                var ink = c.ink * (c.sky ? skyTint : tint * puffs);
                ink.a *= c.opacity;
                if (!c.sky && cam) ink.a *= E(c.width * .33f, c.width * .94f, range);
                if (KeepClear is Vector4 kc)
                {
                    float clear = kc.w + c.halfDiagonal;
                    if ((p - (Vector3)kc).sqrMagnitude < clear * clear) ink.a = 0;
                }
                c.r.enabled = ink.a > .009f;
                if (!c.r.enabled) continue;
                // 12-12 (QS, review round 10): Mix 15–35% air over 50–175 m, using the range already needed for the cards. 建议
                block.Clear(); block.SetColor(Base, ink);
                if (c.hasHaze) block.SetFloat(Haze, c.haze ?? Mathf.Lerp(.10f, .46f, E(48, 166, range)));
                c.r.SetPropertyBlock(block);
            }
            foreach (var (bt, br, ph) in beams)
            {
                var d = bt.position - cp; float near = E(6, 18, d.magnitude); d.y = 0;
                if (cam && d.sqrMagnitude > .001f) bt.rotation = Quaternion.LookRotation(d) * Quaternion.Euler(0, 0, -24);
                beamInk.a = .55f * strength * near * (.84f + .16f * Mathf.Sin(t * .45f + ph));
                br.enabled = beamInk.a > .004f;
                if (br.enabled) { block.Clear(); block.SetColor(Base, beamInk); br.SetPropertyBlock(block); }
            }
        }

        void OnDisable()
        {
            if (townBeam && townBeam.gameObject.activeSelf) Shader.SetGlobalVector(Sweep, Vector4.zero);
            if (root) root.gameObject.SetActive(false);
            Shader.SetGlobalVector(SeaTone, Vector4.zero);
        }
        void OnEnable() { if (root) root.gameObject.SetActive(true); }
        void OnDestroy()
        {
            if (sky && RenderSettings.skybox == sky) RenderSettings.skybox = oldSky;
            void Drop(Object o) { if (!o) return; if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }
            if (root) Drop(root.gameObject);
            foreach (var o in owned) Drop(o);
        }
    }
}
