// Big-island UVs for the Tripo characters whose texture atlas is thousands of tiny islands (12-06, QB-6 step 2).
//
// Tripo bakes the hero into ~4,000 islands a few dozen pixels wide. From the second mip level on, neighbouring islands
// bleed into each other and the clothes go muddy (that is why LingmuModelImport gives them a -0.7 mip bias). Here the
// mesh is welded by position and unwrapped again with Unity's chart unwrapper (large charts cut along hard angles),
// every triangle corner gets its new UV, and the old atlas UV moves to channel 7. LingmuReUV.Bake then rasterises the
// old texture into the new layout on the CPU (2×2 samples per pixel, nearest-colour fill around the charts) and writes
// <name>_big.jpg (and _big_eyes_closed.jpg for blinking). The model's material is remapped to <name>_big.mat, which
// carries the new texture, so the toon material picks it up and the old atlas is no longer pulled into a build.
//
// The switch is the model importer's userData "reuv": setting it changes the .meta, so every checkout reimports the model.
// The unwrap is deterministic; reuv.txt next to the textures holds a hash of the new UVs and an EditMode test checks it,
// so a Unity upgrade that unwraps differently fails loudly instead of scrambling the hero.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class LingmuReUV
{
    public const string Tag = "reuv";
    public const int OldChannel = 7;
    public const float Mark = 8;                            // added to the old u of the points LingmuHeroRound puts in
    // 建议: the characters with the fragmented atlas (pets have far larger islands)
    public static readonly string[] Models = { "Assets/Art/Characters/H01_hero/H01_hero.fbx" };
    public const int Size = 4096;

    public static bool Wants(AssetImporter importer) => importer != null && (importer.userData ?? "").Contains(Tag);

    // ---------- import: re-split the mesh along the new charts ----------
    public static void Apply(Mesh mesh, string where)
    {
        int n = mesh.vertexCount;
        var verts = mesh.vertices;
        var oldUV = new List<Vector2>(); mesh.GetUVs(0, oldUV);
        if (oldUV.Count != n) { Debug.LogWarning($"[Lingmu] reuv {where}: no UVs"); return; }
        int subs = mesh.subMeshCount;
        var subTris = new int[subs][];
        for (int s = 0; s < subs; s++) subTris[s] = mesh.GetTriangles(s);
        var all = subTris.SelectMany(t => t).ToArray();

        // weld by position (same rule as LingmuModelImport.VolumeNormals)
        var b = mesh.bounds; float q = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)) * 1e-4f;
        var key = new Dictionary<Vector3Int, int>(n);
        var weld = new int[n]; var pos = new List<Vector3>(n);
        Vector3Int K(Vector3 v) => new Vector3Int(Mathf.RoundToInt(v.x / q), Mathf.RoundToInt(v.y / q), Mathf.RoundToInt(v.z / q));
        for (int i = 0; i < n; i++)
        {
            var k = K(verts[i]);
            if (!key.TryGetValue(k, out int w)) { w = pos.Count; key[k] = w; pos.Add(verts[i]); }
            weld[i] = w;
        }
        var wt = new int[all.Length];
        for (int c = 0; c < all.Length; c++) wt[c] = weld[all[c]];
        var w0 = new Mesh { indexFormat = IndexFormat.UInt32 };
        w0.SetVertices(pos); w0.SetTriangles(wt, 0); w0.RecalculateNormals();
        UnwrapParam.SetDefaults(out var p);
        p.packMargin = 1f / 200;   // 建议: ~20 px at 4096, still 1 px at the 256 mip
        // (looser angle / area limits were tried: the charts did not get bigger and the face split up, so the defaults stay)
        Unwrapping.GenerateSecondaryUVSet(w0, p);
        var outV = w0.vertices; var outT = w0.triangles;
        var outUV = new List<Vector2>(); w0.GetUVs(1, outUV);
        if (outT.Length != wt.Length || outUV.Count != outV.Length) { Debug.LogError($"[Lingmu] reuv {where}: unwrap changed the triangles"); return; }

        // the unwrapper may reorder triangles: match each of its triangles to ours by the welded corners
        var byCorners = new Dictionary<(int, int, int), Queue<int>>();
        (int, int, int) Sorted(int a, int c2, int d) { if (a > c2) (a, c2) = (c2, a); if (c2 > d) (c2, d) = (d, c2); if (a > c2) (a, c2) = (c2, a); return (a, c2, d); }
        for (int t = 0; t < wt.Length / 3; t++)
        {
            var s = Sorted(wt[t * 3], wt[t * 3 + 1], wt[t * 3 + 2]);
            if (!byCorners.TryGetValue(s, out var qq)) byCorners[s] = qq = new Queue<int>();
            qq.Enqueue(t);
        }
        var cornerUV = new Vector2[all.Length];
        int missing = 0;
        for (int t = 0; t < outT.Length / 3; t++)
        {
            var ids = new int[3]; bool ok = true;
            for (int k = 0; k < 3; k++)
            {
                if (!key.TryGetValue(K(outV[outT[t * 3 + k]]), out ids[k])) ok = false;
            }
            if (!ok || !byCorners.TryGetValue(Sorted(ids[0], ids[1], ids[2]), out var qq) || qq.Count == 0) { missing++; continue; }
            int mine = qq.Dequeue();
            for (int k = 0; k < 3; k++)
                for (int j = 0; j < 3; j++)
                    if (wt[mine * 3 + j] == ids[k]) cornerUV[mine * 3 + j] = outUV[outT[t * 3 + k]];
        }
        if (missing > 0) { Debug.LogError($"[Lingmu] reuv {where}: {missing} triangles not matched"); return; }

        // one vertex per (old vertex, new UV)
        var map = new Dictionary<(int, Vector2), int>();
        var src = new List<int>(); var newUV = new List<Vector2>();
        var remap = new int[all.Length];
        for (int c = 0; c < all.Length; c++)
        {
            var k2 = (all[c], cornerUV[c]);
            if (!map.TryGetValue(k2, out int v)) { v = src.Count; map[k2] = v; src.Add(all[c]); newUV.Add(cornerUV[c]); }
            remap[c] = v;
        }
        int m = src.Count;

        List<T> Pick<T>(IList<T> a) { var r = new List<T>(m); if (a == null || a.Count != n) return null; foreach (int s in src) r.Add(a[s]); return r; }
        var normals = Pick(mesh.normals); var tangents = Pick(mesh.tangents); var colors = Pick(mesh.colors32);
        var extra = new Dictionary<int, List<Vector4>>();
        for (int ch = 1; ch < 8; ch++)
            if (ch != OldChannel && mesh.HasVertexAttribute(VertexAttribute.TexCoord0 + ch))
            { var l = new List<Vector4>(); mesh.GetUVs(ch, l); extra[ch] = Pick(l); }
        var bind = mesh.bindposes;
        var perVertex = mesh.GetBonesPerVertex(); var weights = mesh.GetAllBoneWeights();
        byte[] newPer = null; List<BoneWeight1> newW = null;
        if (perVertex.Length == n)
        {
            var start = new int[n]; int acc = 0;
            for (int i = 0; i < n; i++) { start[i] = acc; acc += perVertex[i]; }
            newPer = new byte[m]; newW = new List<BoneWeight1>(weights.Length + m * 2);
            for (int i = 0; i < m; i++)
            {
                int s = src[i]; newPer[i] = perVertex[s];
                for (int j = 0; j < perVertex[s]; j++) newW.Add(weights[start[s] + j]);
            }
        }
        var shapes = new List<(string name, float weight, Vector3[] dv, Vector3[] dn, Vector3[] dt)>();
        for (int sh = 0; sh < mesh.blendShapeCount; sh++)
            for (int f = 0; f < mesh.GetBlendShapeFrameCount(sh); f++)
            {
                var dv = new Vector3[n]; var dn = new Vector3[n]; var dtg = new Vector3[n];
                mesh.GetBlendShapeFrameVertices(sh, f, dv, dn, dtg);
                shapes.Add((mesh.GetBlendShapeName(sh), mesh.GetBlendShapeFrameWeight(sh, f), Pick(dv).ToArray(), Pick(dn).ToArray(), Pick(dtg).ToArray()));
            }
        var newPos = Pick(verts); var keepOld = Pick(oldUV);

        // no mesh.Clear(): it drops the import-time access to a mesh without Read/Write. The vertex count only grows,
        // so the old triangles stay valid until they are replaced below.
        mesh.ClearBlendShapes();
        if (m > 65000) mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(newPos);
        if (normals != null) mesh.SetNormals(normals);
        if (tangents != null) mesh.SetTangents(tangents);
        if (colors != null) mesh.SetColors(colors);
        mesh.SetUVs(0, newUV);
        foreach (var e in extra) if (e.Value != null) mesh.SetUVs(e.Key, e.Value);
        mesh.SetUVs(OldChannel, keepOld);
        mesh.bindposes = bind;
        if (newPer != null)
        {
            using var np = new NativeArray<byte>(newPer, Allocator.Temp);
            using var nw = new NativeArray<BoneWeight1>(newW.ToArray(), Allocator.Temp);
            mesh.SetBoneWeights(np, nw);
        }
        mesh.subMeshCount = subs;
        int at = 0;
        for (int s = 0; s < subs; s++)
        {
            var tri = new int[subTris[s].Length];
            for (int c = 0; c < tri.Length; c++) tri[c] = remap[at + c];
            at += tri.Length;
            mesh.SetTriangles(tri, s, false);
        }
        foreach (var sh in shapes) mesh.AddBlendShapeFrame(sh.name, sh.weight, sh.dv, sh.dn, sh.dt);
        mesh.RecalculateBounds();

        // how much finer (or coarser) each part of the body is painted now: new UV area / old UV area per triangle
        var ratios = new List<float>();
        for (int c = 0; c < all.Length; c += 3)
        {
            float ao = Area(oldUV[all[c]], oldUV[all[c + 1]], oldUV[all[c + 2]]);
            float an = Area(cornerUV[c], cornerUV[c + 1], cornerUV[c + 2]);
            if (ao > 1e-12f) ratios.Add(an / ao);
        }
        ratios.Sort();
        float Pct(float f) => ratios.Count == 0 ? 0 : ratios[Mathf.Clamp((int)(f * ratios.Count), 0, ratios.Count - 1)];
        Debug.Log($"[Lingmu] reuv {where}: {n} → {m} vertices, {all.Length / 3} triangles, {pos.Count} welded; texel area new/old p10 {Pct(.1f):F2} p50 {Pct(.5f):F2} p90 {Pct(.9f):F2}");
    }

    static float Area(Vector2 a, Vector2 b, Vector2 c) => Mathf.Abs((b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y)) * .5f;

    public static Mesh MeshOf(string fbx) => AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Mesh>().OrderByDescending(x => x.vertexCount).FirstOrDefault();

    // hash of the new UVs (rounded), so a different unwrap is caught (Tests: LingmuReUV hash). Sorted, because the importer
    // reorders the vertices; without the points added by LingmuHeroRound, which do not change the picture
    public static string Hash(Mesh mesh)
    {
        var all = new List<Vector2>(); mesh.GetUVs(0, all); var old = new List<Vector2>(); mesh.GetUVs(OldChannel, old);
        var uv = all.Where((u, i) => i >= old.Count || old[i].x < Mark * .5f).Select(u => (x: Mathf.RoundToInt(u.x * 4096), y: Mathf.RoundToInt(u.y * 4096))).OrderBy(u => u.x).ThenBy(u => u.y).ToList();
        unchecked
        {
            ulong h = 1469598103934665603UL;
            void Mix(int x) { h ^= (uint)x; h *= 1099511628211UL; }
            Mix(uv.Count);
            foreach (var u in uv) { Mix(u.x); Mix(u.y); }
            return h.ToString("x16");
        }
    }

    // ---------- bake: old atlas → new layout ----------
    // batch: -executeMethod LingmuReUV.Bake
    [MenuItem("Lingmu/Rebake Big-Island Textures")]
    public static void Bake()
    {
        foreach (var fbx in Models)
        {
            var imp = AssetImporter.GetAtPath(fbx);
            if (imp == null) { Debug.LogError("[Lingmu] reuv: missing " + fbx); continue; }
            if (!Wants(imp)) imp.userData = ((imp.userData ?? "") + " " + Tag).Trim();
            imp.SaveAndReimport();
            AssetDatabase.ImportAsset(fbx, ImportAssetOptions.ForceUpdate);   // the unwrap code is not versioned: always import afresh
            var mesh = MeshOf(fbx);
            var newUV = new List<Vector2>(); mesh.GetUVs(0, newUV);
            var oldUV = new List<Vector2>(); mesh.GetUVs(OldChannel, oldUV);
            if (oldUV.Count == 0 || oldUV.Count != newUV.Count) { Debug.LogError("[Lingmu] reuv: " + fbx + " has no old UVs (import failed?)"); continue; }
            for (int i = 0; i < oldUV.Count; i++) if (oldUV[i].x > Mark * .5f) oldUV[i] -= new Vector2(Mark, 0);
            var tris = mesh.triangles;
            string dir = Path.GetDirectoryName(fbx).Replace('\\', '/') + "/Textures";
            string name = Path.GetFileNameWithoutExtension(fbx);
            var sources = Directory.GetFiles(dir).Select(f => f.Replace('\\', '/'))
                .Where(f => (f.EndsWith(".jpg") || f.EndsWith(".png")) && !f.Contains("_big")).ToArray();
            string baseTex = sources.FirstOrDefault(f => !f.Contains("_eyes_closed"));
            string closed = sources.FirstOrDefault(f => f.Contains("_eyes_closed"));
            if (baseTex == null) { Debug.LogError("[Lingmu] reuv: no texture in " + dir); continue; }
            var jobs = new List<(string from, string to)> { (baseTex, $"{dir}/{name}_big.jpg") };
            if (closed != null) jobs.Add((closed, $"{dir}/{name}_big_eyes_closed.jpg"));
            foreach (var (from, to) in jobs)
            {
                var srcTex = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
                srcTex.LoadImage(File.ReadAllBytes(from));
                var px = Rasterise(srcTex.GetPixels32(), srcTex.width, srcTex.height, newUV, oldUV, tris, Size);
                Object.DestroyImmediate(srcTex);
                var outTex = new Texture2D(Size, Size, TextureFormat.RGB24, false, false);
                outTex.SetPixels32(px); outTex.Apply(false);
                File.WriteAllBytes(to, outTex.EncodeToJPG(95));
                Object.DestroyImmediate(outTex);
                Debug.Log($"[Lingmu] reuv: {from} → {to}");
            }
            File.WriteAllText($"{dir}/reuv.txt", Hash(mesh) + "\n");
            AssetDatabase.Refresh();
            Remap((ModelImporter)imp, fbx, $"{dir}/{name}_big.jpg", $"{Path.GetDirectoryName(fbx).Replace('\\', '/')}/{name}_big.mat");
            // the blink texture in the library (SceneKit.EyesClosed picks the "_big" one now); only this entry, so the
            // generated controllers are not rewritten
            var closedBig = AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}/{name}_big_eyes_closed.jpg");
            var lib = AssetDatabase.LoadAssetAtPath<Lingmu.World.ModelLibrary>("Assets/Resources/ModelLibrary.asset");
            if (lib && closedBig)
            {
                foreach (var e in lib.entries) if (e.model && AssetDatabase.GetAssetPath(e.model) == fbx) e.eyesClosed = closedBig;
                EditorUtility.SetDirty(lib); AssetDatabase.SaveAssets();
            }
        }
    }

    // every material of the model → one material with the rebaked texture
    static void Remap(ModelImporter mi, string fbx, string texPath, string matPath)
    {
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        if (!tex) { Debug.LogError("[Lingmu] reuv: no " + texPath); return; }
        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (!mat) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, matPath); }
        mat.SetTexture("_BaseMap", tex); mat.SetTexture("_MainTex", tex);
        mat.SetFloat("_Smoothness", 0); EditorUtility.SetDirty(mat); AssetDatabase.SaveAssets();
        var names = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Material>().Where(m => m != mat).Select(m => m.name)
            .Concat(mi.GetExternalObjectMap().Keys.Where(k => k.type == typeof(Material)).Select(k => k.name)).Distinct().ToArray();
        foreach (var n in names) mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), n), mat);
        mi.SaveAndReimport();
        Debug.Log($"[Lingmu] reuv: {fbx} materials {string.Join(", ", names)} → {matPath}");
    }

    // the new UV layout painted with the old texture: 2×2 samples per pixel, bilinear lookups, then every empty pixel
    // takes the colour of the nearest painted one (so mips and bilinear filtering never pull in a foreign colour)
    static Color32[] Rasterise(Color32[] src, int sw, int sh, List<Vector2> nuv, List<Vector2> ouv, int[] tris, int size)
    {
        int N = size * size;
        var sr = new ushort[N]; var sg = new ushort[N]; var sb = new ushort[N]; var cnt = new byte[N];
        var offs = new[] { new Vector2(.25f, .25f), new Vector2(.75f, .25f), new Vector2(.25f, .75f), new Vector2(.75f, .75f) };
        for (int t = 0; t < tris.Length; t += 3)
        {
            Vector2 a = nuv[tris[t]] * size, b = nuv[tris[t + 1]] * size, c = nuv[tris[t + 2]] * size;
            Vector2 oa = Vector2.Scale(ouv[tris[t]], new Vector2(sw, sh)), ob = Vector2.Scale(ouv[tris[t + 1]], new Vector2(sw, sh)), oc = Vector2.Scale(ouv[tris[t + 2]], new Vector2(sw, sh));
            float den = (b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y);
            if (Mathf.Abs(den) < 1e-9f) continue;
            int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)))), x1 = Mathf.Min(size - 1, Mathf.FloorToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x))));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y)))), y1 = Mathf.Min(size - 1, Mathf.FloorToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y))));
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    int idx = y * size + x;
                    foreach (var o in offs)
                    {
                        float px = x + o.x, py = y + o.y;
                        float w1 = ((px - a.x) * (c.y - a.y) - (c.x - a.x) * (py - a.y)) / den;
                        float w2 = ((b.x - a.x) * (py - a.y) - (px - a.x) * (b.y - a.y)) / den;
                        float w0 = 1 - w1 - w2;
                        const float e = -1e-5f;
                        if (w0 < e || w1 < e || w2 < e) continue;
                        var s = oa * w0 + ob * w1 + oc * w2;
                        var col = Bilinear(src, sw, sh, s.x - .5f, s.y - .5f);
                        sr[idx] += col.r; sg[idx] += col.g; sb[idx] += col.b; cnt[idx]++;
                    }
                }
        }
        var res = new Color32[N];
        var queue = new int[N]; int head = 0, tail = 0;
        var done = new bool[N];
        for (int i = 0; i < N; i++)
            if (cnt[i] > 0)
            {
                res[i] = new Color32((byte)(sr[i] / cnt[i]), (byte)(sg[i] / cnt[i]), (byte)(sb[i] / cnt[i]), 255);
                done[i] = true; queue[tail++] = i;
            }
        while (head < tail)
        {
            int i = queue[head++]; int x = i % size, y = i / size;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = x + dx, ny = y + dy;
                    if (nx < 0 || ny < 0 || nx >= size || ny >= size) continue;
                    int j = ny * size + nx;
                    if (done[j]) continue;
                    done[j] = true; res[j] = res[i]; queue[tail++] = j;
                }
        }
        return res;
    }

    static Color32 Bilinear(Color32[] src, int w, int h, float x, float y)
    {
        int x0 = Mathf.Clamp(Mathf.FloorToInt(x), 0, w - 1), y0 = Mathf.Clamp(Mathf.FloorToInt(y), 0, h - 1);
        int x1 = Mathf.Min(x0 + 1, w - 1), y1 = Mathf.Min(y0 + 1, h - 1);
        float fx = Mathf.Clamp01(x - x0), fy = Mathf.Clamp01(y - y0);
        Color32 c00 = src[y0 * w + x0], c10 = src[y0 * w + x1], c01 = src[y1 * w + x0], c11 = src[y1 * w + x1];
        byte L(byte p, byte q2, byte r, byte s) => (byte)Mathf.RoundToInt(Mathf.Lerp(Mathf.Lerp(p, q2, fx), Mathf.Lerp(r, s, fx), fy));
        return new Color32(L(c00.r, c10.r, c01.r, c11.r), L(c00.g, c10.g, c01.g, c11.g), L(c00.b, c10.b, c01.b, c11.b), 255);
    }
}
