// Close the C01 rear loft at import. The original top beam supplies the anchor,
// and the brown log below it supplies the paint. Doors and glazing stay untouched.
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public sealed class LingmuGable : AssetPostprocessor
{
    public override uint GetVersion() => 2;

    void OnPostprocessModel(GameObject root)
    {
        if (assetPath != "Assets/Art/Props/C01_bld_cottage/C01_bld_cottage.fbx") return;
        var filter = root.GetComponentInChildren<MeshFilter>(true);
        var mesh = filter ? filter.sharedMesh : null;
        if (!mesh || mesh.subMeshCount != 1) return;

        var v = new List<Vector3>(mesh.vertices);
        var uv = new List<Vector2>(mesh.uv);
        var normals = new List<Vector3>(mesh.normals);
        var tangents = new List<Vector4>(mesh.tangents);
        var triangles = new List<int>(mesh.triangles);
        // UV anchors avoid assuming a particular FBX import scale or forward axis.
        int A(float u) => uv.FindIndex(p => (p - new Vector2(u, .42501f)).sqrMagnitude < 4e-10f);
        int left = A(.20654f), right = A(.00890f);
        if (left < 0 || right < 0 || normals.Count != v.Count) return;
        var sill = .5f * (v[left] + v[right]);
        var side = v[right] - v[left];
        float scale = side.magnitude / .784668f;
        var up = filter.transform.InverseTransformDirection(Vector3.up);
        side.Normalize();
        var front = Vector3.Cross(side, up).normalized;
        if (Vector3.Dot(front, sill - mesh.bounds.center) < 0) { side = -side; front = -front; }

        // Three shallow bevelled boards share the existing renderer, material and atlas.
        // The bottom seam hides behind the sill, the two sloping sides under the rafters.
        for (int board = 0; board < 3; board++)
        {
            // Stay inside the uninterrupted log sections. The middle of the atlas
            // contains green reflections and seams from the opposite window.
            float midU = board == 1 ? .163f : .047f;
            float topV = board == 0 ? .378f : board == 1 ? .361f : .443f;
            Row(0, 0, -.35f, topV - .010f);
            Row(.032f, .005f, 0, topV - .004f);
            Row(.080f, 0, .30f, topV);

            void Row(float rise, float depth, float tilt, float texY)
            {
                float y = .009f + .08f * board + rise;
                float half = .32f - 1.24f * y;
                int k = v.Count;
                for (int s = -1; s <= 1; s += 2)
                {
                    v.Add(sill + scale * (side * (half * s) + up * y + front * (depth - .016f)));
                    normals.Add((front + tilt * up).normalized);
                    uv.Add(new Vector2(midU - s * half * .078f, texY));
                    if (tangents.Count > 0) tangents.Add(new Vector4(-side.x, -side.y, -side.z, -1));
                }
                if (rise > 0)
                    triangles.AddRange(new[] { k - 2, k - 1, k, k, k - 1, k + 1 });
            }
        }
        mesh.SetVertices(v);
        mesh.SetNormals(normals);
        mesh.SetUVs(0, uv);
        if (tangents.Count > 0) mesh.SetTangents(tangents);
        mesh.SetTriangles(triangles, 0);
    }
}
