// 12-22 (Claude): do the soles roll heel -> flat -> toe in Unity, as they do in Blender? One line per clip and foot, and a sheet.
//   Unity.exe -batchmode -force-d3d11 -projectPath unity -executeMethod HeroGaitReport.Run -quit
//   LINGMU_GAIT = folder names under Art/Characters, comma separated (default H01_hero); output next to LINGMU_OUT
using System.IO;
using System.Linq;
using System.Text;
using Lingmu.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

public static class HeroGaitReport
{
    const string Chars = "Assets/Art/Characters/";
    const float Height = 1.183f;   // as tall as the boy stands in the game (see hero_gait.py)
    const int Steps = 48;

    public static void Run()
    {
        var who = System.Environment.GetEnvironmentVariable("LINGMU_GAIT") ?? "H01_hero";
        var folder = System.Environment.GetEnvironmentVariable("LINGMU_OUT") ?? "D:/ClaudeTools/unity";
        Directory.CreateDirectory(folder);
        var text = new StringBuilder();
        foreach (var name in who.Split(','))
        {
            try { Report(name.Trim(), folder, text); }
            catch (System.Exception e) { text.AppendLine($"{name}: {e}"); }
        }
        File.WriteAllText(folder + "/gait_report.txt", text.ToString());
        Debug.Log("[Gait]\n" + text);
    }

    static void Report(string name, string folder, StringBuilder text)
    {
        var path = $"{Chars}{name}/{name}.fbx";
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        var clips = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")).ToList();
        var idle = clips.FirstOrDefault(c => c.name == "idle") ?? clips.First();
        var gait = clips.Where(c => c.name == "walk" || c.name == "run").OrderByDescending(c => c.name).ToArray();
        // LINGMU_GAIT_FILE: another motion file for the same character, to compare
        var other = System.Environment.GetEnvironmentVariable("LINGMU_GAIT_FILE");
        if (!string.IsNullOrEmpty(other)) gait = AssetDatabase.LoadAllAssetsAtPath(other).OfType<AnimationClip>().Where(c => c.name == "walk" || c.name == "run").OrderByDescending(c => c.name).ToArray();
        else if (name == "H01_hero") gait = SceneKit.HeroGait() ?? gait;
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(.66f, .66f, .7f);
        var sun = new GameObject("sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.transform.rotation = Quaternion.Euler(45, 150, 0); sun.intensity = 1.2f;
        var holder = new GameObject("holder").transform;
        var go = (GameObject)PrefabUtility.InstantiatePrefab(model, holder);
        var probe = SoleProbe.On(go);
        idle.SampleAnimation(go, 0); probe.Bake();
        float size = name switch { "B01_npc_granny" => 1.2851f, "B02_npc_ali" => 1.3034f, "B03_npc_lumi" => 1.3257f, _ => Height / probe.Body().size.y };
        holder.localScale = Vector3.one * size;   // the residents: their scale in Town.unity
        probe.Bake(); holder.position -= Vector3.up * probe.Body().min.y;
        // which way he faces: ankle to toe
        var toe = go.GetComponentsInChildren<Transform>().First(t => t.name == "Left_Toes");
        var ahead = Vector3.ProjectOnPlane(toe.position - toe.parent.position, Vector3.up);
        ahead = Mathf.Abs(ahead.x) > Mathf.Abs(ahead.z) ? Vector3.right * Mathf.Sign(ahead.x) : Vector3.forward * Mathf.Sign(ahead.z);
        text.AppendLine($"== {name}: faces {ahead}, idle soles {Sole(probe)}");
        foreach (var c in gait) Measure(go, probe, c, ahead, text);
        Sheet(go, gait, ahead, $"{folder}/gait_{name}{(string.IsNullOrEmpty(other) ? "" : "_other")}.png");
        Object.DestroyImmediate(holder.gameObject);
    }

    static string Sole(SoleProbe p)
    {
        var l = p.Read(0); var r = p.Read(1);
        return $"L heel {l.heel * 100:0.0} ball {l.ball * 100:0.0}, R heel {r.heel * 100:0.0} ball {r.ball * 100:0.0} cm";
    }

    static void Measure(GameObject go, SoleProbe probe, AnimationClip clip, Vector3 ahead, StringBuilder text)
    {
        // two strides per clip; walk the second one so wrap-around errors at the loop point show as well
        float stride = clip.length / 2;
        var rows = new SoleProbe.Foot[2][] { new SoleProbe.Foot[Steps], new SoleProbe.Foot[Steps] };
        for (int i = 0; i < Steps; i++)
        {
            clip.SampleAnimation(go, stride * (1 + (float)i / Steps)); probe.Bake();
            for (int s = 0; s < 2; s++) rows[s][i] = probe.Read(s);
        }
        for (int s = 0; s < 2; s++)
        {
            var f = rows[s];
            float floor = 0, dt = stride / Steps;
            bool On(int i) => f[i].Lowest < floor + .012f;
            int on = Enumerable.Range(0, Steps).Count(On);
            int flat = Enumerable.Range(0, Steps).Count(i => On(i) && f[i].heel < floor + .015f);
            // backwards speed of the ball while the whole sole is down = the speed the clip walks at
            var speeds = Enumerable.Range(0, Steps).Where(i => On(i) && On((i + 1) % Steps) && f[i].heel < .015f && f[i].ball < .015f)
                .Select(i => -Vector3.Dot(f[(i + 1) % Steps].ballAt - f[i].ballAt, ahead) / dt).OrderBy(v => v).ToArray();
            int mid = s == 0 ? 0 : Steps / 2;
            text.AppendLine($"{clip.name,-5} {(s == 0 ? "L" : "R")}  {clip.length:0.000} s  down {(float)on / Steps:0.00}, heel down {(on > 0 ? 100 * flat / on : 0)}% of it, lowest {f.Min(x => x.Lowest) * 100:0.0} cm, "
                + $"mid-stance pitch {f[mid].Pitch(Vector3.up):0.0} heel {f[mid].heel * 100:0.0} ball {f[mid].ball * 100:0.0} cm, pitch {f.Min(x => x.Pitch(Vector3.up)):0}..{f.Max(x => x.Pitch(Vector3.up)):0}, "
                + $"speed {(speeds.Length > 0 ? speeds[speeds.Length / 2] : 0):0.00} m/s ({speeds.Length})");
        }
    }

    static void Sheet(GameObject go, AnimationClip[] gait, Vector3 ahead, string file)
    {
        const int C = 230, Cols = 10;
        Toon.Apply(go, "hero");
        // all the poses are drawn in one editor frame: without this every cell shows the first one
        foreach (var s in go.GetComponentsInChildren<SkinnedMeshRenderer>()) s.forceMatrixRecalculationPerRender = true;
        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane); ground.transform.position = Vector3.down * .001f; ground.transform.localScale = Vector3.one * .4f;
        var gm = new Material(Shader.Find("Universal Render Pipeline/Unlit")); gm.SetColor("_BaseColor", new Color(.50f, .60f, .48f)); ground.GetComponent<Renderer>().sharedMaterial = gm;
        var cam = new GameObject("cam").AddComponent<Camera>(); cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.58f, .63f, .68f); cam.orthographic = true; cam.orthographicSize = .8f;
        var rt = new RenderTexture(C, C, 24) { antiAliasing = 4 }; cam.targetTexture = rt;
        var read = new Texture2D(C, C, TextureFormat.RGB24, false);
        var sheet = new Texture2D(C * Cols, C * 2 * gait.Length, TextureFormat.RGB24, false);
        var side = Vector3.Cross(Vector3.up, ahead);
        var views = new[] { -side * 3 + Vector3.up * .72f, ahead * 2.4f - side * 1.6f + Vector3.up * 1.1f };
        for (int g = 0; g < gait.Length; g++)
            for (int v = 0; v < 2; v++)
            {
                cam.transform.position = views[v]; cam.transform.LookAt(Vector3.up * .68f);
                for (int i = 0; i < Cols; i++)
                {
                    gait[g].SampleAnimation(go, gait[g].length / 2 * (1 + (float)i / Cols));
                    if (g == 0 && v == 0 && i == 0) LingmuTools.Shoot(cam);
                    cam.Render();
                    RenderTexture.active = rt; read.ReadPixels(new Rect(0, 0, C, C), 0, 0); RenderTexture.active = null;
                    sheet.SetPixels(i * C, (2 * (gait.Length - 1 - g) + 1 - v) * C, C, C, read.GetPixels());
                }
            }
        sheet.Apply();
        File.WriteAllBytes(file, sheet.EncodeToPNG());
    }
}
