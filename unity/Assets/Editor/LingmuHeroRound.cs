// 12-23 (Claude, owner: "主角头发和纽扣还有棱角，背带没贴住肚子"): the last touch on the hero's mesh, made at import.
//
// Moving a vertex in the FBX would change the unwrap of LingmuReUV and cost the baked texture. So this runs after it, on the finished
// mesh: where an edge should be an arc (its two normals disagree and the arc would stand off the edge by more than a millimetre) the edge
// gets a point on that arc, and the triangles around it are cut in two, three or four. UVs, weights and volume normals are halfway values,
// so the picture on the mesh does not move. Points shared by two charts are welded for the arc: no cracks.
// The braces lie on the shirt in the rest pose, but followed the spine with other weights and came off it in motion: on the trunk every
// vertex now takes the mean weights of its surroundings.
// The switch is "round" in the importer's userData, next to "reuv"; "shave" takes the horn off the cap first (Shave); "hem" ties the shorts to their cuffs (Hem).
using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class LingmuHeroRound
{
    const float Arc = .72f, Least = .0010f;                 // how far towards the full arc; the smallest step worth a cut (body heights)

    public static bool Wants(AssetImporter importer) => importer != null && (importer.userData ?? "").Contains("round");

    public static bool Shaves(AssetImporter importer) => importer != null && (importer.userData ?? "").Contains("shave");

    public static bool Hems(AssetImporter importer) => importer != null && (importer.userData ?? "").Contains("hem");

    public static void Apply(Mesh mesh, string where, bool shave = false, bool hem = false)
    {
        if (mesh.blendShapeCount > 0) { Debug.LogWarning($"[Lingmu] round {where}: blend shapes are not handled"); return; }
        var bounds = mesh.bounds; float tall = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z)); int before = mesh.triangles.Length / 3, first = mesh.vertexCount;
        var pos = mesh.vertices.ToList(); var nrm = mesh.normals.ToList(); var tan = mesh.tangents.ToList(); var col = mesh.colors32.ToList();
        var uvs = new List<(int channel, List<Vector4> list)>();
        for (int c = 0; c < 8; c++) if (mesh.HasVertexAttribute(VertexAttribute.TexCoord0 + c)) { var l = new List<Vector4>(); mesh.GetUVs(c, l); uvs.Add((c, l)); }
        var dims = uvs.Select(u => mesh.GetVertexAttributeDimension(VertexAttribute.TexCoord0 + u.channel)).ToArray();
        var skin = Read(mesh); var bind = mesh.bindposes; var tris = Enumerable.Range(0, mesh.subMeshCount).Select(s => mesh.GetTriangles(s)).ToArray();
        if (shave) Shave(pos, nrm, tan, tris, bounds, tall, where);
        for (int pass = 0; pass < 2; pass++)
        {
            var (weld, soft) = Weld(pos, nrm, tall); var mids = new Dictionary<(int, int), int>();
            int Mid(int a, int b)
            {
                int i = weld[a], j = weld[b]; if (i == j) return -1;
                var ends = a < b ? (a, b) : (b, a); if (mids.TryGetValue(ends, out int done)) return done;
                Vector3 p = pos[a], q = pos[b], m = (p + q) * .5f, n = soft[i], o = soft[j]; float bend = Vector3.Dot(n, o); int made = -1;
                if (bend < .985f && bend > .30f)
                {
                    var off = (n * Vector3.Dot(p - m, n) + o * Vector3.Dot(q - m, o)) * (.5f * Arc); off = Vector3.ClampMagnitude(off, (q - p).magnitude * .13f);
                    if (off.magnitude > Least * tall)
                    {
                        made = pos.Count; pos.Add(m + off); nrm.Add((nrm[a] + nrm[b]).normalized);
                        if (tan.Count > 0) { var t = ((Vector3)tan[a] + (Vector3)tan[b]).normalized; tan.Add(new Vector4(t.x, t.y, t.z, 1)); }
                        if (col.Count > 0) col.Add(Color32.Lerp(col[a], col[b], .5f));
                        foreach (var u in uvs) u.list.Add((u.list[a] + u.list[b]) * .5f);
                        skin.Add(Blend(new[] { (skin[a], 1f), (skin[b], 1f) }));
                    }
                }
                return mids[ends] = made;
            }
            for (int s = 0; s < tris.Length; s++)
            {
                var cut = new List<int>(tris[s].Length * 2); void Add(int x, int y, int z) { cut.Add(x); cut.Add(y); cut.Add(z); }
                for (int t = 0; t < tris[s].Length; t += 3)
                {
                    int a = tris[s][t], b = tris[s][t + 1], c = tris[s][t + 2], ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a); int k = (ab >= 0 ? 1 : 0) + (bc >= 0 ? 1 : 0) + (ca >= 0 ? 1 : 0);
                    if (k == 0) { Add(a, b, c); continue; }
                    if (k == 3) { Add(a, ab, ca); Add(ab, b, bc); Add(ca, bc, c); Add(ab, bc, ca); continue; }
                    // turn the triangle until its first edge is cut (k = 1) or its last one is whole (k = 2)
                    while (k == 1 ? ab < 0 : ca >= 0) (a, b, c, ab, bc, ca) = (b, c, a, bc, ca, ab);
                    if (k == 1) { Add(a, ab, c); Add(ab, b, c); }
                    else { Add(ab, b, bc); Add(a, ab, bc); Add(a, bc, c); }
                }
                tris[s] = cut.ToArray();
            }
        }
        // the added points are marked in the old UVs, so that the check of the unwrap and the rebake can tell them (LingmuReUV.Mark)
        foreach (var u in uvs) if (u.channel == LingmuReUV.OldChannel) for (int i = first; i < u.list.Count; i++) u.list[i] += new Vector4(LingmuReUV.Mark, 0, 0, 0);
        Settle(pos, skin, bounds, tall); if (hem) Hem(pos, nrm, skin, tris, bounds, tall, where);

        if (pos.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(pos); mesh.SetNormals(nrm); if (tan.Count > 0) mesh.SetTangents(tan); if (col.Count > 0) mesh.SetColors(col);
        for (int u = 0; u < uvs.Count; u++)
        {
            var (channel, list) = uvs[u];
            if (dims[u] == 2) mesh.SetUVs(channel, list.Select(v => (Vector2)v).ToList()); else if (dims[u] == 3) mesh.SetUVs(channel, list.Select(v => (Vector3)v).ToList()); else mesh.SetUVs(channel, list);
        }
        mesh.bindposes = bind;
        using (var per = new NativeArray<byte>(skin.Select(w => (byte)w.Length).ToArray(), Allocator.Temp)) using (var all = new NativeArray<BoneWeight1>(skin.SelectMany(w => w).ToArray(), Allocator.Temp)) mesh.SetBoneWeights(per, all);
        for (int s = 0; s < tris.Length; s++) mesh.SetTriangles(tris[s], s, false);
        mesh.bounds = bounds;                               // Toon places the face by it
        Debug.Log($"[Lingmu] round {where}: {before} -> {tris.Sum(t => t.Length) / 3} triangles, {first} -> {pos.Count} vertices");
    }

    // 12-24 (Claude): the generator let a lock of hair grow out of the side of the cap and painted it blue: from behind, as the player sees him all day, the
    // traveller wore a small horn. What lies within reach of its tip, along the surface, sinks into a smooth patch between the points around it, with the
    // bulge that the cloth beside it has. No point is added or taken away, so weights, UVs and the paint (tools/art/people_hair.py, mend) stay in place. 建议
    static readonly Vector3 Horn = new Vector3(.193f, .0869f, -.3072f);     // from the middle of the box, in body heights
    static void Shave(List<Vector3> pos, List<Vector3> nrm, List<Vector4> tan, int[][] tris, Bounds box, float tall, string where)
    {
        var (weld, soft) = Weld(pos, nrm, tall); int n = soft.Count; var p = new Vector3[n]; for (int i = 0; i < pos.Count; i++) p[weld[i]] = pos[i];
        var near = new HashSet<int>[n]; for (int i = 0; i < n; i++) near[i] = new HashSet<int>();
        foreach (var t in tris) for (int k = 0; k < t.Length; k += 3) for (int e = 0; e < 3; e++)
        { int a = weld[t[k + e]], b = weld[t[k + (e + 1) % 3]]; if (a != b) { near[a].Add(b); near[b].Add(a); } }
        var at = box.center + Horn * tall; int tip = 0; for (int i = 1; i < n; i++) if ((p[i] - at).sqrMagnitude < (p[tip] - at).sqrMagnitude) tip = i;
        if ((p[tip] - at).magnitude > .012f * tall) { Debug.LogWarning($"[Lingmu] shave {where}: another mesh, the horn is not where it was"); return; }
        var far = new Dictionary<int, float> { [tip] = 0 }; var open = new SortedSet<(float, int)> { (0, tip) };
        while (open.Count > 0)
        {
            var (d, i) = open.Min; open.Remove((d, i));
            foreach (int j in near[i])
            {
                float to = d + (p[i] - p[j]).magnitude; bool known = far.TryGetValue(j, out float was); if (to >= .062f * tall || known && to >= was) continue;
                if (known) open.Remove((was, j)); far[j] = to; open.Add((to, j));
            }
        }
        var inside = far.Keys.OrderBy(i => i).ToArray(); var ring = inside.SelectMany(i => near[i]).Where(j => !far.ContainsKey(j)).Distinct().ToArray(); if (ring.Length < 6) return;
        void Relax(float share) { foreach (int i in inside) { var m = Vector3.zero; foreach (int j in near[i]) m += p[j]; p[i] = Vector3.Lerp(p[i], m / near[i].Count, share); } }
        for (int r = 0; r < 700; r++) Relax(1);
        Vector3 mid = Vector3.zero, up = Vector3.zero; foreach (int j in ring) { mid += p[j]; up += soft[j]; } mid /= ring.Length; up.Normalize();
        float wide = 0, tilt = 0; foreach (int j in ring) { var o = Vector3.ProjectOnPlane(p[j] - mid, up); wide += o.magnitude; tilt += Mathf.Atan2(Vector3.Dot(soft[j], o.normalized), Vector3.Dot(soft[j], up)); }
        wide /= ring.Length; tilt /= ring.Length; float lift = wide * Mathf.Tan(Mathf.Max(0, tilt) * .5f);
        foreach (int i in inside) { float q = Mathf.Clamp01(Vector3.ProjectOnPlane(p[i] - mid, up).magnitude / wide); p[i] += up * (lift * (1 - q * q)); }
        for (int r = 0; r < 6; r++) Relax(.5f);
        var face = new Vector3[n]; foreach (var t in tris) for (int k = 0; k < t.Length; k += 3)
        { int a = weld[t[k]], b = weld[t[k + 1]], c = weld[t[k + 2]]; var f = Vector3.Cross(p[b] - p[a], p[c] - p[a]); face[a] += f; face[b] += f; face[c] += f; }
        for (int i = 0; i < pos.Count; i++)
        {
            int w = weld[i]; if (!far.ContainsKey(w)) continue;
            pos[i] = p[w]; var f = face[w].normalized; if (Vector3.Dot(f, up) < 0) f = -f; nrm[i] = f; if (tan.Count > 0) tan[i] = new Vector4(f.x, f.y, f.z, tan[i].w);
        }
        Debug.Log($"[Lingmu] shave {where}: {inside.Length} points, patch {wide / tall:F3} wide");
    }

    static List<BoneWeight1[]> Read(Mesh mesh)
    {
        var per = mesh.GetBonesPerVertex(); var all = mesh.GetAllBoneWeights(); var list = new List<BoneWeight1[]>(per.Length); int at = 0;
        foreach (byte n in per) { list.Add(all.Slice(at, n).ToArray()); at += n; }
        return list;
    }

    static BoneWeight1[] Blend(IEnumerable<(BoneWeight1[] w, float share)> parts)
    {
        var sum = new Dictionary<int, float>(); foreach (var (w, share) in parts) foreach (var b in w) sum[b.boneIndex] = (sum.TryGetValue(b.boneIndex, out float v) ? v : 0) + b.weight * share;
        var top = sum.OrderByDescending(b => b.Value).ThenBy(b => b.Key).Take(4).ToArray(); float total = top.Sum(b => b.Value);
        return top.Select(b => new BoneWeight1 { boneIndex = b.Key, weight = b.Value / total }).ToArray();
    }

    static (int[] weld, List<Vector3> normal) Weld(List<Vector3> pos, List<Vector3> nrm, float tall)
    {
        var key = new Dictionary<Vector3Int, int>(); var weld = new int[pos.Count]; var sum = new List<Vector3>(); float q = tall * 1e-5f;
        for (int i = 0; i < pos.Count; i++)
        {
            var k = Vector3Int.RoundToInt(pos[i] / q); if (!key.TryGetValue(k, out int w)) { w = sum.Count; key[k] = w; sum.Add(Vector3.zero); }
            weld[i] = w; sum[w] += nrm[i];
        }
        return (weld, sum.Select(n => n.normalized).ToList());
    }

    // In the file the soles are at +z. Heights from there, in body heights.
    static float High(Vector3 p, Bounds box, float tall) => .5f - (p.z - box.center.z) / tall;

    // 12-25 (Claude): the rolled cuffs are one piece with the legs, the cloth above them one piece with the shirt, and the two were bound to the bones apart: at every
    // step a slit opened above a cuff, and one looked through the leg. The cloth beside a cuff now carries the weights of the cuff next to it and passes into its own
    // further up. The cuffs themselves stay as they are. 建议
    static void Hem(List<Vector3> pos, List<Vector3> nrm, List<BoneWeight1[]> skin, int[][] tris, Bounds box, float tall, string where)
    {
        const float low = .335f, top = .40f; var (weld, soft) = Weld(pos, nrm, tall); var root = Enumerable.Range(0, soft.Count).ToArray();
        int Find(int i) { while (root[i] != i) i = root[i] = root[root[i]]; return i; }
        foreach (var t in tris) for (int k = 0; k < t.Length; k++) root[Find(weld[t[k]])] = Find(weld[t[k % 3 == 2 ? k - 2 : k + 1]]);
        var pieces = Enumerable.Range(0, pos.Count).GroupBy(i => Find(weld[i])).Select(g => g.ToArray()).OrderByDescending(g => g.Length).ToArray();
        var cuffs = pieces.Skip(1).Where(g => g.Length > 1000 && g.Min(i => High(pos[i], box, tall)) < .02f && g.Max(i => High(pos[i], box, tall)) is > .30f and < .37f)
            .Select(g => g.Where(i => High(pos[i], box, tall) > .285f).ToArray()).ToArray();
        if (cuffs.Length != 2) { Debug.LogWarning($"[Lingmu] hem {where}: another mesh, {cuffs.Length} legs with a cuff"); return; }
        float Soft(float x) { x = Mathf.Clamp01(x); return x * x * (3 - 2 * x); }
        int done = 0;
        foreach (int i in pieces[0])
        {
            float h = High(pos[i], box, tall); if (h >= top) continue;
            float how = 1 - Soft((h - low) / (top - low)); var parts = new List<(BoneWeight1[], float)> { (skin[i], 1 - how) };
            var beside = cuffs.Select(c => c.Select(j => (j, d: (pos[j] - pos[i]).magnitude / tall)).OrderBy(n => n.d).Take(6).ToArray()).ToArray();
            float a = beside[0][0].d, b = beside[1][0].d, first = Soft(.5f + (b - a) / (a + b + 1e-6f));
            for (int s = 0; s < 2; s++)
            {
                float sum = beside[s].Sum(n => 1 / ((n.d + .0015f) * (n.d + .0015f)));
                foreach (var (j, d) in beside[s]) parts.Add((skin[j], how * (s == 0 ? first : 1 - first) / ((d + .0015f) * (d + .0015f)) / sum));
            }
            skin[i] = Blend(parts); done++;
        }
        Debug.Log($"[Lingmu] hem {where}: {done} points of the shorts, cuffs {cuffs[0].Length} and {cuffs[1].Length}");
    }

    // The trunk from above the cuffs to the neckerchief, without what the arms carry.
    // 12-25 (Claude): this took the crown for the soles and smoothed the seat of the shorts only; the braces on the chest were never reached.
    static void Settle(List<Vector3> pos, List<BoneWeight1[]> skin, Bounds box, float tall)
    {
        const float reach = .032f, low = .345f, top = .655f; var old = skin.ToArray();
        float Side(int i) => Mathf.Abs(pos[i].x - box.center.x) / tall;
        var trunk = Enumerable.Range(0, pos.Count).Where(i => High(pos[i], box, tall) is > low and < top && Side(i) < .105f).ToArray();
        var cells = new Dictionary<Vector3Int, List<int>>(); Vector3Int Cell(Vector3 p) => Vector3Int.FloorToInt(p / (reach * tall));
        foreach (int i in trunk) { var c = Cell(pos[i]); if (!cells.TryGetValue(c, out var l)) cells[c] = l = new List<int>(); l.Add(i); }
        foreach (int i in trunk)
        {
            float h = High(pos[i], box, tall), full = Mathf.Clamp01(Mathf.Min(h - low, top - h) / .02f) * Mathf.Clamp01((.105f - Side(i)) / .02f); if (full <= 0) continue;
            var near = new List<(BoneWeight1[], float)>(); var at = Cell(pos[i]); float sum = 0;
            for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) for (int z = -1; z <= 1; z++)
                if (cells.TryGetValue(at + new Vector3Int(x, y, z), out var l)) foreach (int j in l)
                {
                    float d = (pos[j] - pos[i]).magnitude / (reach * tall); if (d >= 1) continue;
                    float w = (1 - d * d) * (1 - d * d); near.Add((old[j], w)); sum += w;
                }
            for (int k = 0; k < near.Count; k++) near[k] = (near[k].Item1, near[k].Item2 / sum * full);
            near.Add((old[i], 1 - full)); skin[i] = Blend(near);
        }
    }
}
