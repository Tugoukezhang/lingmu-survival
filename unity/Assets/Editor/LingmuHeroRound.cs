// 12-23 (Claude, owner: "主角头发和纽扣还有棱角，背带没贴住肚子"): the last touch on the hero's mesh, made at import.
//
// Moving a vertex in the FBX would change the unwrap of LingmuReUV and cost the baked texture. So this runs after it, on the finished
// mesh: where an edge should be an arc (its two normals disagree and the arc would stand off the edge by more than a millimetre) the edge
// gets a point on that arc, and the triangles around it are cut in two, three or four. UVs, weights and volume normals are halfway values,
// so the picture on the mesh does not move. Points shared by two charts are welded for the arc: no cracks.
// The braces lie on the shirt in the rest pose, but followed the spine with other weights and came off it in motion: on the trunk every
// vertex now takes the mean weights of its surroundings.
// The switch is "round" in the importer's userData, next to "reuv".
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

    public static void Apply(Mesh mesh, string where)
    {
        if (mesh.blendShapeCount > 0) { Debug.LogWarning($"[Lingmu] round {where}: blend shapes are not handled"); return; }
        var bounds = mesh.bounds; float tall = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z)); int before = mesh.triangles.Length / 3, first = mesh.vertexCount;
        var pos = mesh.vertices.ToList(); var nrm = mesh.normals.ToList(); var tan = mesh.tangents.ToList(); var col = mesh.colors32.ToList();
        var uvs = new List<(int channel, List<Vector4> list)>();
        for (int c = 0; c < 8; c++) if (mesh.HasVertexAttribute(VertexAttribute.TexCoord0 + c)) { var l = new List<Vector4>(); mesh.GetUVs(c, l); uvs.Add((c, l)); }
        var dims = uvs.Select(u => mesh.GetVertexAttributeDimension(VertexAttribute.TexCoord0 + u.channel)).ToArray();
        var skin = Read(mesh); var bind = mesh.bindposes; var tris = Enumerable.Range(0, mesh.subMeshCount).Select(s => mesh.GetTriangles(s)).ToArray();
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
        Settle(pos, skin, bounds, tall);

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

    // The trunk between the waistband and the neckerchief, without what the arms carry.
    static void Settle(List<Vector3> pos, List<BoneWeight1[]> skin, Bounds box, float tall)
    {
        int up = box.size.y >= box.size.z ? 1 : 2; float floor = box.min[up]; const float reach = .032f; var old = skin.ToArray();
        float High(int i) => (pos[i][up] - floor) / tall; float Side(int i) => Mathf.Abs(pos[i].x - box.center.x) / tall;
        var trunk = Enumerable.Range(0, pos.Count).Where(i => High(i) > .47f && High(i) < .655f && Side(i) < .105f).ToArray();
        var cells = new Dictionary<Vector3Int, List<int>>(); Vector3Int Cell(Vector3 p) => Vector3Int.FloorToInt(p / (reach * tall));
        foreach (int i in trunk) { var c = Cell(pos[i]); if (!cells.TryGetValue(c, out var l)) cells[c] = l = new List<int>(); l.Add(i); }
        foreach (int i in trunk)
        {
            float full = Mathf.Clamp01(Mathf.Min(High(i) - .47f, .655f - High(i)) / .02f) * Mathf.Clamp01((.105f - Side(i)) / .02f); if (full <= 0) continue;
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
