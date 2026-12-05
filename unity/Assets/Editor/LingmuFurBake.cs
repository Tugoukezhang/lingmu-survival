// 12-06 (质感大修 2): the fur shells (Shaders/LingmuFurShell.shader) need a strand pattern that neither swims with the rig
// nor breaks at the thousands of UV seams of a Tripo atlas. The bind-pose position, in model heights from the mesh's lowest
// corner, goes into UV3 (TEXCOORD2) of every character mesh: skinning leaves it alone, so it stays glued to the body.
// Its own postprocessor (and version), so adding it reimports only the models, not every texture.
using UnityEditor;
using UnityEngine;

public class LingmuFurBake : AssetPostprocessor
{
    public override uint GetVersion() => 1;

    void OnPostprocessModel(GameObject g)
    {
        if (!assetPath.StartsWith("Assets/Art/Characters/")) return;
        foreach (var r in g.GetComponentsInChildren<Renderer>(true))
        {
            var mesh = r is SkinnedMeshRenderer sk ? sk.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
            if (!mesh || mesh.vertexCount == 0) continue;
            var v = mesh.vertices; var b = mesh.bounds;
            float h = Mathf.Max(b.size.y, 1e-4f);
            var bind = new Vector3[v.Length];
            for (int i = 0; i < v.Length; i++) bind[i] = (v[i] - b.min) / h;
            mesh.SetUVs(2, bind);
        }
    }
}
