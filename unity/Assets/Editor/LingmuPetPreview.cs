// Renders every animated pet in the model library at a few moments of its idle / walk / happy clips into one picture,
// to check rigs and clips after re-exporting them (orientation, scale, textures, motion) without opening a scene.
//   menu Lingmu/Render Pet Previews, or batch: -executeMethod LingmuPetPreview.Render  → D:/ClaudeTools/unity/pets_preview.png
using System.IO;
using System.Linq;
using Lingmu.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;    // SetTime / SetSourcePlayable extensions
using UnityEngine.Rendering.Universal;

public static class LingmuPetPreview
{
    const int Cell = 300;
    static readonly (string clip, float t)[] Moments = { ("idle", 0f), ("idle", 0.5f), ("walk", 0f), ("walk", 0.25f), ("walk", 0.5f), ("happy", 0.25f) };

    [MenuItem("Lingmu/Render Pet Previews")]
    public static void Render()
    {
        var lib = Resources.Load<ModelLibrary>("ModelLibrary");
        var pets = lib.entries.Where(e => e.key.StartsWith("pet_") && e.model).ToList();
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var sun = new GameObject("sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.transform.rotation = Quaternion.Euler(40, 150, 0); sun.intensity = 1.3f;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.62f, 0.62f, 0.66f);
        var cam = new GameObject("cam").AddComponent<Camera>(); cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.55f, 0.6f, 0.66f); cam.orthographic = true; cam.orthographicSize = 0.62f;
        cam.transform.position = new Vector3(1.2f, 1.25f, 3f); cam.transform.LookAt(new Vector3(0, 0.5f, 0));   // in front of the pets (they face +Z), a little to their left
        var rt = new RenderTexture(Cell, Cell, 24) { antiAliasing = 4 }; cam.targetTexture = rt;
        var sheet = new Texture2D(Cell * Moments.Length, Cell * pets.Count, TextureFormat.RGB24, false);
        var read = new Texture2D(Cell, Cell, TextureFormat.RGB24, false);
        for (int row = 0; row < pets.Count; row++)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(pets[row].model);
            var b = new Bounds(go.transform.position, Vector3.zero);
            foreach (var r in go.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
            float k = 1f / Mathf.Max(0.01f, b.size.y);
            go.transform.localScale *= k;                                       // 1 unit tall, standing on 0, facing +Z (towards the camera side)
            go.transform.position = new Vector3(-b.center.x * k, -b.min.y * k, -b.center.z * k);
            var clips = AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(pets[row].model)).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")).ToList();
            for (int col = 0; col < Moments.Length; col++)
            {
                var clip = clips.FirstOrDefault(c => c.name == Moments[col].clip);
                if (clip) clip.SampleAnimation(go, Moments[col].t * clip.length);
                cam.Render();
                RenderTexture.active = rt; read.ReadPixels(new Rect(0, 0, Cell, Cell), 0, 0); read.Apply(); RenderTexture.active = null;
                sheet.SetPixels(col * Cell, (pets.Count - 1 - row) * Cell, Cell, Cell, read.GetPixels());
            }
            Object.DestroyImmediate(go);
            Debug.Log($"[Lingmu] preview {pets[row].key}: clips {string.Join(", ", clips.Select(c => c.name))}");
        }
        sheet.Apply();
        Directory.CreateDirectory("D:/ClaudeTools/unity");
        File.WriteAllBytes("D:/ClaudeTools/unity/pets_preview.png", sheet.EncodeToPNG());
        Debug.Log("[Lingmu] pet previews: D:/ClaudeTools/unity/pets_preview.png");
    }

    // 11-28 pet polish pass: every clip of every pet at 6 moments, from the 3/4 front and from the side, plus big turnaround
    // stills (front / 3/4 / side / back / top-ish) to judge fur and texture. One sheet per pet:
    //   D:/ClaudeTools/unity/petclips_<key>.png (rows = clips A-Z, 6 moments, 3/4 front), petclips_<key>_side.png, petlook_<key>.png
    //   batch: -executeMethod LingmuPetPreview.RenderClips   (optional env LINGMU_PET=pet_fox to render one)
    public static void RenderClips()
    {
        var lib = Resources.Load<ModelLibrary>("ModelLibrary");
        string only = System.Environment.GetEnvironmentVariable("LINGMU_PET");
        var pets = lib.entries.Where(e => e.key.StartsWith("pet_") && e.model && (string.IsNullOrEmpty(only) || e.key == only)).ToList();
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var sun = new GameObject("sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.transform.rotation = Quaternion.Euler(45, 150, 0); sun.intensity = 1.25f;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.66f, 0.66f, 0.7f);
        var cam = new GameObject("cam").AddComponent<Camera>(); cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.58f, 0.63f, 0.68f); cam.orthographic = true;
        const int C = 260, Big = 720;
        var rt = new RenderTexture(C, C, 24) { antiAliasing = 4 };
        var rtBig = new RenderTexture(Big, Big, 24) { antiAliasing = 8 };
        var read = new Texture2D(C, C, TextureFormat.RGB24, false);
        var readBig = new Texture2D(Big, Big, TextureFormat.RGB24, false);
        Vector3[] views = { new Vector3(1.2f, 1.0f, 3f), new Vector3(3.2f, 0.9f, 0f) };                 // 3/4 front, side (pet's left)
        Vector3[] looks = { new Vector3(0, .8f, 3.2f), new Vector3(2.3f, 1.1f, 2.3f), new Vector3(3.2f, .8f, 0), new Vector3(-1.5f, 1f, -2.8f), new Vector3(.8f, 3f, 1.6f) };
        float[] ts = { 0f, 1 / 6f, 2 / 6f, .5f, 4 / 6f, 5 / 6f };
        Directory.CreateDirectory("D:/ClaudeTools/unity");
        foreach (var e in pets)
        {
            // as in the game (ModelLibrary.Place): the model sits under a holder that carries the yaw and the scale, because a
            // clip that keys the model's own root would overwrite them (the star bear looked hunched over in the first sheets)
            var holder = new GameObject("holder");
            var go = (GameObject)PrefabUtility.InstantiatePrefab(e.model, holder.transform);
            holder.transform.rotation = Quaternion.Euler(0, e.yaw, 0);
            bool toon = System.Environment.GetEnvironmentVariable("LINGMU_TOON") == "1";
            // 12-13 (QW, owner feedback): Apply the game's pet material and shell stack together in shaded previews.
            if (toon)
            {
                Toon.Apply(go, e.key);
                Fur.Apply(go, e.key);
            }
            var clips = AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(e.model)).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")).OrderBy(c => c.name).ToList();
            var idle = clips.FirstOrDefault(c => c.name == "idle");
            if (idle) Pose(go, idle, 0, e.animator);
            var b = VertexBounds(go);     // skinned renderers' stored bounds are loose (the star bear came out a third of the frame)
            float k = 1f / Mathf.Max(0.01f, Mathf.Max(b.size.y, b.size.z * .72f));
            Debug.Log($"[Lingmu] bounds {e.key}: vtx {b.center} {b.size}; renderers {string.Join(" | ", go.GetComponentsInChildren<Renderer>().Select(r => r.name + " " + r.bounds.size + " s" + r.transform.lossyScale))}");
            holder.transform.localScale = Vector3.one * k;
            holder.transform.position = new Vector3(-b.center.x * k, -b.min.y * k, -b.center.z * k);
            var sheet = new Texture2D(C * 6, C * clips.Count, TextureFormat.RGB24, false);
            var side = new Texture2D(C * 6, C * clips.Count, TextureFormat.RGB24, false);
            cam.targetTexture = rt; cam.orthographicSize = .62f;
            for (int row = 0; row < clips.Count; row++)
                for (int col = 0; col < 12; col++)
                {
                    Pose(go, clips[row], ts[col % 6] * clips[row].length, e.animator);
                    cam.transform.position = views[col / 6]; cam.transform.LookAt(new Vector3(0, .45f, 0));
                    cam.Render();
                    RenderTexture.active = rt; read.ReadPixels(new Rect(0, 0, C, C), 0, 0); read.Apply(); RenderTexture.active = null;
                    (col < 6 ? sheet : side).SetPixels(col % 6 * C, (clips.Count - 1 - row) * C, C, C, read.GetPixels());
                }
            sheet.Apply(); side.Apply();
            File.WriteAllBytes($"D:/ClaudeTools/unity/petclips_{e.key}.png", sheet.EncodeToPNG());
            File.WriteAllBytes($"D:/ClaudeTools/unity/petclips_{e.key}_side.png", side.EncodeToPNG());
            var look = new Texture2D(Big * looks.Length, Big, TextureFormat.RGB24, false);
            cam.targetTexture = rtBig; cam.orthographicSize = .6f;
            if (idle) Pose(go, idle, 0, e.animator);
            for (int i = 0; i < looks.Length; i++)
            {
                cam.transform.position = looks[i]; cam.transform.LookAt(new Vector3(0, .48f, 0));
                cam.Render();
                RenderTexture.active = rtBig; readBig.ReadPixels(new Rect(0, 0, Big, Big), 0, 0); readBig.Apply(); RenderTexture.active = null;
                look.SetPixels(i * Big, 0, Big, Big, readBig.GetPixels());
            }
            look.Apply();
            File.WriteAllBytes($"D:/ClaudeTools/unity/petlook_{e.key}{(toon ? "_toon" : "")}.png", look.EncodeToPNG());
            Debug.Log($"[Lingmu] petclips {e.key}: rows {string.Join(", ", clips.Select(c => c.name + ":" + c.length.ToString("0.00")))}");
            Object.DestroyImmediate(holder);
        }
    }

    // One pose of a clip. Measured 11-28 against Blender and against play-mode shots (the fox's sleep / eat): in the
    // editor only clip.SampleAnimation writes the bones — an Animator or a playable graph evaluated outside play mode
    // left the legs and neck at rest. Caveat: the two Tripo-website bipeds (shark, star bear) sample bent forward here
    // while the game shows them upright, so judge those two in play mode (HomeIslandPlayTests: pets_close_b).
    static void Pose(GameObject go, AnimationClip clip, float t, RuntimeAnimatorController ctrl) => clip.SampleAnimation(go, t);

    static Bounds VertexBounds(GameObject go)
    {
        var b = new Bounds(); bool any = false; var tmp = new Mesh();
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            Mesh m = null; Matrix4x4 w;
            if (r is SkinnedMeshRenderer sk) { sk.BakeMesh(tmp, false); m = tmp; w = Matrix4x4.TRS(sk.transform.position, sk.transform.rotation, Vector3.one); }   // the bake already holds the bones' scale (the Tripo quadrupeds sit under a x100 node)
            else if (r.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh) { m = mf.sharedMesh; w = r.transform.localToWorldMatrix; }
            else continue;
            foreach (var v in m.vertices) { var p = w.MultiplyPoint3x4(v); if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p); }
        }
        Object.DestroyImmediate(tmp);
        return b;
    }

    // which clip curves find no bone in the model (11-28: the fox's Blender clips played in Unity without legs or neck)
    //   batch: -executeMethod LingmuPetPreview.DumpBindings  (env LINGMU_PET=pet_fox)
    public static void DumpBindings()
    {
        var lib = Resources.Load<ModelLibrary>("ModelLibrary");
        string only = System.Environment.GetEnvironmentVariable("LINGMU_PET") ?? "pet_fox";
        var e = lib.entries.First(x => x.key == only);
        var go = (GameObject)PrefabUtility.InstantiatePrefab(e.model);
        var names = go.GetComponentsInChildren<Transform>(true).Select(t => t.name).ToList();
        Debug.Log($"[Lingmu] bind {only}: {names.Count} transforms, e.g. {string.Join(", ", names.Take(12))}");
        foreach (var sk in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            var m = sk.sharedMesh;
            var inTree = sk.bones.Count(b => b && b.IsChildOf(go.transform));
            var w = m.boneWeights;
            int multi = w.Count(x => x.weight1 > 0.01f);
            var used = new System.Collections.Generic.HashSet<int>(w.Select(x => x.boneIndex0));
            Debug.Log($"[Lingmu] skin {sk.name}: bones {sk.bones.Length} (in model {inTree}), root {(sk.rootBone ? sk.rootBone.name : "none")}, bindposes {m.bindposes.Length}, weights {w.Length} (multi {multi}), bones used {used.Count}, quality {sk.quality}, verts {m.vertexCount}, " +
                      $"bones: {string.Join(", ", sk.bones.Take(8).Select(b => b ? b.name : "null"))}");
        }
        foreach (var clip in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(e.model)).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")))
        {
            var bs = AnimationUtility.GetCurveBindings(clip);
            var miss = bs.Where(b => AnimationUtility.GetAnimatedObject(go, b) == null).ToList();
            var moving = bs.Count(b => { var c = AnimationUtility.GetEditorCurve(clip, b); return c != null && c.keys.Length > 1 && c.keys.Max(k => k.value) - c.keys.Min(k => k.value) > 1e-3f; });
            Debug.Log($"[Lingmu] bind {only} {clip.name}: {bs.Length} curves, {moving} moving, {miss.Count} unbound {string.Join(" | ", miss.Take(4).Select(b => b.path + "." + b.propertyName))}");
        }
        Object.DestroyImmediate(go);
    }
}
