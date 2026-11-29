using System.Collections.Generic;
using Lingmu.Rules;
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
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
            public float angle, radius, y, speed, phase, width, opacity, bob, haze;
            public bool shore, sky, hasHaze;
        }

        readonly List<Cloud> clouds = new List<Cloud>();
        readonly List<(Transform t, MeshRenderer r, float phase)> beams = new List<(Transform, MeshRenderer, float)>();
        readonly List<Object> owned = new List<Object>();
        static readonly int Base = Shader.PropertyToID("_BaseColor"), Map = Shader.PropertyToID("_BaseMap"), Haze = Shader.PropertyToID("_Haze");
        Material sea, layer, card, mist, ridge, sky, oldSky, wisps;
        Color seaInk, layerInk;
        float initialTurn;
        Transform root;
        Mesh[] quads;
        MaterialPropertyBlock block;
        bool mistBuilt;
        Vector3 mistCentre;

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
        void Melt(Material m) { if (m && m.HasProperty("_SeaFade")) { m.SetFloat("_SeaY", seaHeight); m.SetFloat("_SeaFade", 3.5f); } }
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
            root = new GameObject("cloud banks").transform; root.SetParent(transform, false);
            block = new MaterialPropertyBlock();
            quads = new Mesh[5];
            for (int k = 0; k < quads.Length; ++k) quads[k] = MakeQuad(k);
            sea = Template("CloudSea"); layer = Template("CloudLayer");
            card = Template("CloudCard"); mist = Template("MistCard");
            if (card)   // same picture and tint, on the shader that can melt into the sea (CloudCard below)
            {
                var melt = CloudCard(card.GetTexture(Map));
                if (melt.shader.name == "Lingmu/SkyCard") { melt.SetColor(Base, card.GetColor(Base)); card = melt; }
            }
            if (!card)
            {
                var atlas = Picture("pearl cloud atlas", 256, 256, (u, v) =>
                {
                    float x = Mathf.Repeat(u * 2, 1) * 2 - 1, y = Mathf.Repeat(v * 2, 1) * 2 - 1;
                    float n = Mathf.PerlinNoise(u * 21, v * 21);
                    float d = x * x + (y + .12f * Mathf.Cos(7 * x)) * (y + .12f * Mathf.Cos(7 * x)) * 1.7f;
                    var c = Color.Lerp(new Color(.78f, .83f, .91f), new Color(1, .97f, .87f), E(-.6f, .5f, y + n * .35f));
                    c.a = 1 - E(.40f, .91f, d + .21f * (n - .5f)); return c;
                });
                card = CloudCard(atlas);
            }
            if (!mist) mist = card;
            if (sea) { seaInk = sea.GetColor(Base); Plane("cloud sea", seaHeight, sea); }
            if (layer)
            {
                // 11-28 review: draw below the sky cards (2950) so the grazing plane's tiled alpha cannot stripe the painted clouds.
                layer.renderQueue = 2949;
                layerInk = layer.GetColor(Base); Plane("cloud layer", seaHeight + 2.4f, layer);
            }

            var cumTex = Resources.Load<Texture2D>("Sky/cumulus_sheet");
            var isleTex = Resources.Load<Texture2D>("Sky/islands_sheet");
            Material Sheet(Texture2D tex)
            {
                if (!tex) return null;
                var m = Template("SkyCard"); if (!m) return Soft(tex);
                m.SetTexture(Map, tex); Melt(m); return m;
            }
            var cumulus = Sheet(cumTex); var isles = Sheet(isleTex);
            if (cumulus) cumulus.SetFloat("_Billow", 1f);   // the painted clouds churn slowly; the islands keep still (Shaders/LingmuSkyCard)
            var rnd = new System.Random(seed ^ 27011);
            float R() => (float)rnd.NextDouble();

            BuildRidge();
            // A continuous underlying swell, then three interleaved banks in front of it.
            // Equal angular spacing and a common drift per course preserve coverage as time advances.
            for (int tier = 0; tier < 3; ++tier)
            {
                int count = tier == 0 ? 18 : tier == 1 ? 22 : 24;
                for (int i = 0; i < count; ++i)
                {
                    float angle = (i + tier * .39f + .36f * R()) * 360 / count;
                    float r = tier == 0 ? 55 + R() * 34 : tier == 1 ? 94 + R() * 43 : 143 + R() * 32;
                    float y = tier == 0 ? -13 + 4 * R() : tier == 1 ? -9 + 4.7f * R() : -5.7f + 3.7f * R();
                    float width = r * 2 * Mathf.PI / count * (1.63f + .33f * R());
                    bool painted = tier == 2 && cumulus && i % 3 != 1;
                    Add("rolling cloud bank", painted ? cumulus : card, angle, r, y, width, width * (.38f + .13f * R()),
                        .08f + tier * .035f, R(), painted ? 1 : .92f, .7f + R(), false, painted, .16f);
                }
            }
            for (int i = 0; i < 17; ++i)
                Add("cloud", card, (i + R() * .7f) * 360 / 17, islandRadius + 9 + R() * 30,
                    seaHeight + .5f + R() * 4, 18 + R() * 15, 8 + R() * 7, .24f, R(), .85f, .44f, false, false, 0);
            for (int i = 0; i < 24; ++i)
            {
                bool far = i >= 10;
                float w = far ? 98 + R() * 64 : 44 + R() * 28;
                Add("sky card", cumulus ? cumulus : card, far ? (i - 10 + .42f * R()) * 25.7f : (i + .48f * R()) * 36f,
                    far ? 210 + 85 * R() : 112 + 46 * R(), far ? -4 + R() * 19 : 2 + R() * 16,
                    w, w * (far ? .82f : .88f), far ? .083f : .26f, R(), 1, .42f, false, true, far ? .26f : .10f);
            }
            if (isles)
            {
                for (int tier = 0; tier < 3; ++tier)
                {
                    int n = 4 + tier;
                    for (int i = 0; i < n; ++i)
                    {
                        float w = 22 + tier * 8 + R() * 12;
                        Add("distant floating island", isles, (i + R() * .32f) * 360 / n + tier * 39,
                            92 + tier * 58 + R() * 34, -6 + tier * 4 + R() * (7 + 2 * tier),
                            w, w, .034f + tier * .009f, R(), 1, .46f + R() * .42f, false, true, .14f + tier * .12f);
                    }
                }
            }
            BuildWisps();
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
                c.a = .93f * E(0, .18f, v) * (1 - E(.79f, 1, v)); return c;
            }, true);
            ridge = Soft(tex); ridge.renderQueue = 2998;
            float[] radius = { 55, 74, 97, 121, 146, 175 };
            float[] level = { -12.9f, -10.5f, -7.2f, -3.5f, -5.9f, -11.4f };
            const int n = 112;
            var verts = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            for (int j = 0; j < radius.Length; ++j) for (int i = 0; i <= n; ++i)
            {
                float a = i * 2 * Mathf.PI / n;
                float swell = .68f * Mathf.Sin(7 * a + seed % 19 + j * .42f) + .32f * Mathf.Sin(13 * a - j * .51f);
                float r = radius[j] + 2.4f * swell;
                verts.Add(new Vector3(Mathf.Cos(a) * r, Mathf.Clamp(level[j] + 1.45f * swell, -13, -2), Mathf.Sin(a) * r));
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

        // High thin streaks round the whole sky, behind every card (Shaders/LingmuSkyWisps): they tie the separate clouds
        // together and show the wind. An open cylinder 330 m out, from just above the horizon to about 25 degrees up.
        void BuildWisps()
        {
            wisps = Template("SkyWisps"); if (!wisps) return;
            const int seg = 72; const float r = 330, y0 = 14, y1 = 160;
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

        void Add(string label, Material mat, float angle, float radius, float y, float width, float height,
            float speed, float phase, float opacity, float bob, bool shore, bool skyCard, float haze)
        {
            var go = new GameObject(label); go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = quads[clouds.Count % 4];
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; Unshadow(r);
            go.transform.localScale = new Vector3(width, height, 1);
            clouds.Add(new Cloud { t = go.transform, r = r, angle = angle, radius = radius, y = y, width = width,
                speed = speed, phase = phase * 6.28318f, opacity = opacity, bob = bob, shore = shore, sky = skyCard,
                haze = haze, hasHaze = mat.HasProperty(Haze), ink = mat.HasProperty(Base) ? mat.GetColor(Base) : Color.white });
        }

        void BuildMist()
        {
            if (!outline) outline = FindAnyObjectByType<IslandWalkMap>();
            if (!outline || outline.Cols == 0) return;
            var edge = new List<Vector3>();
            for (int y = 0; y < outline.Rows; ++y) for (int x = 0; x < outline.Cols; ++x)
                if (outline.IsLand(x, y) && (!outline.IsLand(x - 1, y) || !outline.IsLand(x + 1, y) ||
                    !outline.IsLand(x, y - 1) || !outline.IsLand(x, y + 1))) edge.Add(HomeIslandLayout.TileToWorld(x, y));
            if (edge.Count == 0) return;
            mistBuilt = true; mistCentre = Vector3.zero;
            foreach (var e in edge) mistCentre += e;
            mistCentre /= edge.Count; mistCentre.y = 0;
            float Angle(Vector3 p) => Mathf.Atan2(p.z - mistCentre.z, p.x - mistCentre.x);
            edge.Sort((a, b) => Angle(a).CompareTo(Angle(b)));
            var rnd = new System.Random(seed * 7 + edge.Count);
            float R() => (float)rnd.NextDouble();
            int count = Mathf.Clamp(edge.Count * 2 / 3 + 14, 40, 100);
            for (int i = 0; i < count; ++i)
            {
                var e = edge[Mathf.Min(edge.Count - 1, (int)((i + R()) * edge.Count / count))];
                bool high = i % 3 == 0;
                float width = high ? 5.5f + 5 * R() : 9 + 7 * R();
                Add("mist", mist, Angle(e) * Mathf.Rad2Deg, (e - mistCentre).magnitude + (high ? 2 : 3.7f) + R() * 2,
                    high ? -1.65f + R() : -4.6f + 2.1f * R(), width, width * (high ? .43f : .59f),
                    .25f + .2f * R(), R(), high ? .58f : .84f, .28f + R() * .23f, true, false, 0);
            }
        }

        void BuildSunbeams()
        {
            var mat = Template("FxAdd"); if (!mat) return;
            mat.SetTexture(Map, Picture("sunbeam", 64, 128, (u, v) =>
                new Color(1, .94f, .79f, Mathf.Exp(-20 * (u - .5f) * (u - .5f)) * E(0, .3f, v) * (1 - E(.43f, 1, v)))));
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

        void LateUpdate()
        {
            if (!root) return;
            if (!mistBuilt) BuildMist();
            float t = Time.time;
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
                float hr = session.S.clock / 60f;
                float morn = E(5.8f, 6.8f, hr) * (1 - E(8.2f, 10.2f, hr));
                float dusk = E(16, 17.4f, hr) * (1 - E(18.8f, 19.6f, hr));
                strength = Mathf.Max(morn * .11f, dusk * .14f);
                if (dusk > morn) beamInk = new Color(1, .79f, .56f);
            }
            tint.a = 1;
            if (sea) sea.SetColor(Base, seaInk * tint);
            if (layer) layer.SetColor(Base, layerInk * tint);
            if (ridge) ridge.SetColor(Base, tint);
            if (wisps) wisps.SetColor(Base, Color.Lerp(Color.white, tint, .87f));
            var cam = Camera.main; var cp = cam ? cam.transform.position : centre;
            foreach (var c in clouds)
            {
                // Shore wisps oscillate at their assigned edge; they never orbit off a peninsula and into a house.
                float a = (c.angle + (c.shore ? 1.35f * Mathf.Sin(t * c.speed + c.phase) : t * c.speed)) * Mathf.Deg2Rad;
                var p = (c.shore ? mistCentre : centre) + new Vector3(Mathf.Cos(a) * c.radius,
                    c.y + c.bob * Mathf.Sin(t * (c.shore ? .31f : .16f) + c.phase), Mathf.Sin(a) * c.radius);
                c.t.position = p;
                var delta = p - cp; float range = delta.magnitude; delta.y = 0;
                if (cam && delta.sqrMagnitude > .001f) c.t.rotation = Quaternion.LookRotation(delta);
                var ink = c.ink * (c.sky ? Color.Lerp(Color.white, tint, .87f) : tint);
                ink.a *= c.opacity * (c.shore ? .89f + .11f * Mathf.Sin(t * .42f + c.phase) : 1);
                if (!c.sky && cam) ink.a *= E(c.width * .33f, c.width * .94f, range);
                if (KeepClear is Vector4 kc && (p - (Vector3)kc).sqrMagnitude < kc.w * kc.w) ink.a = 0;
                c.r.enabled = ink.a > .009f;
                if (!c.r.enabled) continue;
                block.Clear(); block.SetColor(Base, ink); if (c.hasHaze) block.SetFloat(Haze, c.haze);
                c.r.SetPropertyBlock(block);
            }
            foreach (var (bt, br, ph) in beams)
            {
                var d = bt.position - cp; float near = E(6, 18, d.magnitude); d.y = 0;
                if (cam && d.sqrMagnitude > .001f) bt.rotation = Quaternion.LookRotation(d) * Quaternion.Euler(0, 0, -24);
                beamInk.a = strength * near * (.84f + .16f * Mathf.Sin(t * .45f + ph));
                br.enabled = beamInk.a > .004f;
                if (br.enabled) { block.Clear(); block.SetColor(Base, beamInk); br.SetPropertyBlock(block); }
            }
        }

        void OnDisable() { if (root) root.gameObject.SetActive(false); }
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
