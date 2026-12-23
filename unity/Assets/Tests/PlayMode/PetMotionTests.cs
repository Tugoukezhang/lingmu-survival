// 12-13 (QX-C, pet motion): Exercise imported controllers, real skins, blink materials and the actual arena without changing gameplay.
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Lingmu.Game;
using Lingmu.Rules;
using Lingmu.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

// 12-13 (QX-C, pet motion): Measure the same weighted vertices on both sides of the late bone pass. Only the test pays for baking. 建议
[DefaultExecutionOrder(59)]
public sealed class PetMotionBefore : MonoBehaviour
{
    public SkinnedMeshRenderer skin;
    public readonly List<Vector3> before = new(), after = new();
    Mesh sample;
    public void Sample(List<Vector3> vertices)
    {
        if (!sample) sample = new Mesh();
        skin.BakeMesh(sample, true);
        sample.GetVertices(vertices);
    }
    void LateUpdate() { if (skin) Sample(before); }
    void OnDestroy() { if (sample) Destroy(sample); }
}

// 12-13 (QX-C, pet motion): Capture after SpringBones even when WaitForEndOfFrame is unavailable in batch mode. 建议
[DefaultExecutionOrder(70)]
public sealed class PetMotionAfter : MonoBehaviour
{
    public System.Action read;
    void LateUpdate() => read?.Invoke();
}

// 12-13 (QX-C, pet motion): Allow for slow CPU readback on the shared screenshot machine. 建议
[Timeout(1800000)]
public class PetMotionTests
{
    // 12-13 (QX-C, pet motion): Sample seven poses on the 30 Hz game clock at phone resolution. 建议
    const int N = 7, W = 1600, H = 900, Tile = 272;
    static readonly string[] Species = { "fox", "pup", "acorn", "shark", "starbear", "shadecat" };
    static readonly string[] Tin = { "tin_lounge", "tin_tuck", "tin_pop", "tin_wobble" };
    static readonly string[] Beats = { "hit_light", "hit_heavy", "startle", "idle_tense", "idle_soft", "idle_happy", "idle_bold", "idle_shy" };
    static readonly string[] Faces = { "squint", "happy", "startled" };
    static string Output => Path.GetFullPath(Path.Combine(Application.dataPath, "../../art/raw/qxc_check/playmode"));
    float previous;
    string save;
    Camera camera;
    RenderTexture target;
    Texture2D strip;
    PetMotionBefore probe;
    PetMotionAfter post;
    int pending = -1;
    float peak;
    readonly List<string> errors = new();

    // 12-13 (QX-C, pet motion): Isolate the fixture save and clean up even if a missing state aborts a run. 建议
    [SetUp] public void Prepare()
    {
        previous = Time.captureDeltaTime;
        Time.captureDeltaTime = 1f / 30;
        save = Path.Combine(Output, System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(save);
        GameSession.SaveDirOverride = save;
        GameSession.ForgetState();
        errors.Clear();
    }

    [TearDown] public void Restore()
    {
        Time.captureDeltaTime = previous;
        if (camera) { camera.targetTexture = null; Object.Destroy(camera.gameObject); }
        if (target) { target.Release(); Object.Destroy(target); }
        if (strip) Object.Destroy(strip);
        GameSession.ForgetState();
        GameSession.SaveDirOverride = null;
        if (Directory.Exists(save)) Directory.Delete(save, true);
    }

    // 12-13 (QX-C, pet motion): Read the centre crop without resizing the model. Keep one render target for the entire suite. 建议
    void Capture(int i)
    {
        var old = RenderTexture.active;
        try
        {
            camera.Render();
            RenderTexture.active = target;
            strip.ReadPixels(new Rect((W - Tile) / 2, (H - Tile) / 2, Tile, Tile), i * Tile, 0, false);
        }
        finally { RenderTexture.active = old; }
    }

    // 12-13 (QX-C, pet motion): Record the combined procedural layer at the delivered resolution, excluding motion of the root or camera. 建议
    void AfterPose()
    {
        if (probe.skin)
        {
            probe.Sample(probe.after);
            var space = probe.skin.transform.localToWorldMatrix;
            for (int i = 0; i < probe.before.Count; ++i)
            {
                var a = camera.WorldToScreenPoint(space.MultiplyPoint3x4(probe.before[i]));
                var b = camera.WorldToScreenPoint(space.MultiplyPoint3x4(probe.after[i]));
                peak = Mathf.Max(peak, Vector2.Distance(a, b));
            }
        }
        if (pending < 0) return;
        Capture(pending);
        pending = -1;
    }

    // 12-13 (QX-C, pet motion): A fresh model uses its generated Move tree and all original one-shots. Collect missing takes before failing. 建议
    IEnumerator Check(GameObject model, Vector3 at, string path, bool arena, bool tins, bool evolved)
    {
        var an = model.GetComponentInChildren<Animator>();
        Assert.IsTrue(an && an.runtimeAnimatorController, path);
        var face = model.GetComponent<PetLife>();
        Assert.IsTrue(face, path + " PetLife");
        var skin = model.GetComponentsInChildren<SkinnedMeshRenderer>().First(r => r.name != "far");
        Assert.LessOrEqual(skin.bones.Length, 60, path);
        camera.transform.rotation = Quaternion.Euler(arena ? 36 : 17, 0, 0);
        camera.transform.position = at + Vector3.up * (arena ? .74f : .34f) - camera.transform.forward * (arena ? 13.4f : 4.8f);
        // 12-13 (QX-C, pet motion): Let the springs settle before measuring a continuous second. Include off-camera arena fixtures. 建议
        an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        an.SetFloat("Speed", 0);
        an.Play(tins && PetClips.State(an, Tin[0]) != null ? Tin[0] : "Move", 0, 0);
        for (int i = 0; i < 12; ++i) yield return null;
        peak = 0;
        probe.skin = skin;
        for (int i = 0; i < 30; ++i) yield return null;
        probe.skin = null;
        File.AppendAllText(Path.Combine(Output, "late_px.csv"),
            path + (tins ? "_tin," : ",") + peak.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) + "\n");
        var clips = an.runtimeAnimatorController.animationClips.Distinct().ToArray();
        // 12-13 (QX-C, pet motion): An old controller may silently omit original takes as well as new reactions. 建议
        int expected = path.Contains("pet_shark") || path.Contains("pet_starbear") ? 31 : 26;             // 12-23 (Claude): sit_idle is the four-legged pets' own sitting take
        if (clips.Length != expected) errors.Add(path + " expected " + expected + " clips, found " + clips.Length);
        foreach (var key in Tin.Concat(Beats))
            if (!clips.Any(c => c.name == key) || PetClips.State(an, key) == null) errors.Add(path + " missing " + key);
        foreach (var clip in clips)
        {
            string key = clip.name;
            if (arena && Tin.Contains(key) != tins) continue;
            bool locomotion = key is "idle" or "walk" or "trot" or "run";
            bool loop = locomotion || key.StartsWith("idle_") || key is "tin_lounge" or "tin_wobble" or "dizzy_idle";
            if (loop && !clip.isLooping) errors.Add(path + " loop " + key);
            int state = Animator.StringToHash(locomotion ? "Move" : key);
            if (!an.HasState(0, state)) { errors.Add(path + " state " + key); continue; }
            an.SetFloat("Speed", key == "run" ? 2 : key == "trot" ? 1.5f : key == "walk" ? 1 : 0);
            // 12-13 (QX-C, pet motion): Play through contact at normal speed. Seek once to the lead-in, never between filmstrip cells. 建议
            float accent = key.StartsWith("hit") ? .18f : key is "startle" or "tin_pop" ? .41f : .30f;
            int first = Mathf.Max(0, Mathf.RoundToInt(clip.length * 30 * accent) - N / 2);
            an.speed = 1;
            an.Play(state, 0, first / Mathf.Max(1, clip.length * 30));
            an.Update(0);
            yield return null;
            for (int i = 0; i < N; i++)
            {
                pending = i;
                yield return null;
                Assert.AreEqual(-1, pending, path + " late capture " + key);
            }
            File.WriteAllBytes(Path.Combine(Output, path + "_" + key + ".jpg"), strip.EncodeToJPG(94));
        }
        if (tins) yield break;
        // 12-13 (QX-C, pet motion): Verify all three actual maps and restoration through the public API, including the evolved material. 建议
        an.SetFloat("Speed", 0);
        an.Play("Move", 0, 0);
        an.Update(0);
        yield return null;
        for (int i = 0; i < N; ++i)
        {
            string key = i % 2 == 1 ? Faces[i / 2] : null;
            face.Expression(key, key == null ? 0 : .45f);
            pending = i;
            yield return null;
            var tex = skin.sharedMaterial.GetTexture("_BaseMap");
            if (!tex || (key != null && (!tex.name.EndsWith("_" + key) || tex.name.Contains("_evo") != evolved))
                || (key == null && Faces.Any(k => tex.name.EndsWith("_" + k)))) errors.Add(path + " expression " + key);
            Assert.AreEqual(-1, pending, path + " face capture");
        }
        File.WriteAllBytes(Path.Combine(Output, path + "_eyes.jpg"), strip.EncodeToJPG(94));
    }

    // 12-13 (QX-C, pet motion): Run individually so that a contact or a flash on another pet cannot mask a failed reaction. 建议
    [UnityTest] public IEnumerator AllPetsAtHomeAndOnGale([ValueSource(nameof(Species))] string species)
    {
        GameSession.UseState(SaveRules.NewGameState(starter: "fox"));
        SceneManager.LoadScene("HomeIsland");
        for (int i = 0; i < 6; ++i) yield return null;
        camera = new GameObject("Pet motion capture").AddComponent<Camera>();
        probe = camera.gameObject.AddComponent<PetMotionBefore>();
        post = camera.gameObject.AddComponent<PetMotionAfter>();
        post.read = AfterPose;
        if (species == Species[0]) File.WriteAllText(Path.Combine(Output, "late_px.csv"), "actor,max_procedural_px\n");
        camera.CopyFrom(Camera.main);
        camera.enabled = false;
        camera.aspect = (float)W / H;
        camera.orthographic = false;
        camera.fieldOfView = 38;
        target = new RenderTexture(W, H, 24);
        strip = new Texture2D(N * Tile, Tile, TextureFormat.RGB24, false);
        camera.targetTexture = target;
        var at = GameSession.I.player.position + Vector3.back * 1.3f;
        foreach (bool arena in new[] { false, true })
        foreach (bool evolved in new[] { false, true })
        {
            string key = "pet_" + species + (evolved ? "_evolved" : "");
            string prefix = (arena ? "gale_" : "home_") + key;
            if (!arena)
            {
                var model = ModelLibrary.PlacePet(key, null, at, PetClips.Body(species, evolved), 180);
                yield return Check(model, at, prefix, false, false, evolved);
                Object.Destroy(model);
            }
            else
            {
                var party = new List<PetInstance> { PetMath.CreateStarter(species) };
                var enemies = new List<PetInstance> { PetMath.CreateStarter("pup") };
                var field = Gale.Create(Battle.Create(party, enemies, new List<ItemStack>()), 317);
                var stage = GaleArena.Build(new Vector3(0, 80, 0), field);
                var pet = stage.Spawn(species, new GV(0, 0), new GV(0, -1), false, key);
                yield return Check(pet.model.gameObject, pet.holder.position, prefix, true, false, evolved);
                stage.Equip(pet, evolved);
                yield return Check(pet.model.gameObject, pet.holder.position, prefix, true, true, evolved);
                Object.Destroy(stage.gameObject);
            }
            yield return null;
        }
        Assert.IsEmpty(errors, string.Join("\n", errors));
    }

    // 12-22 (Claude, owner: pets move stiffly): all twelve on a flat floor, driven as the followers are. A paw stays where it was
    // put down until it is lifted again, at every speed and in every gait, with the late bone pass and the springs on top.
    [UnityTest] public IEnumerator PawsStayWhereTheyLand()
    {
        GameSession.UseState(SaveRules.NewGameState(starter: "fox"));
        SceneManager.LoadScene("HomeIsland");
        for (int i = 0; i < 6; ++i) yield return null;
        foreach (var canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)) canvas.enabled = false;
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
        floor.position = new Vector3(0, 59.5f, 0); floor.localScale = new Vector3(400, 1, 60);
        floor.GetComponent<Renderer>().material.color = new Color(.62f, .74f, .45f);
        var watches = new List<PawWatch>();
        for (int i = 0; i < 12; ++i)
        {
            string rig = Species[i % 6]; bool grown = i > 5;
            float height = PetClips.Height(rig, grown);
            var root = new GameObject(rig + (grown ? "+" : "")).transform;
            root.position = new Vector3(-150 + i * 3, 60, (i - 6) * 1.6f); root.rotation = Quaternion.Euler(0, 90, 0);
            var skin = ModelLibrary.PlacePet("pet_" + rig + (grown ? "_evolved" : ""), root, root.position, PetClips.Body(rig, grown), 90);
            foreach (var c in skin.GetComponentsInChildren<Collider>()) c.enabled = false;
            PetLife.Add(skin, rig, root, height);
            watches.Add(PawWatch.On(root, skin, rig, height));
        }
        for (int i = 0; i < 40; ++i) yield return null;
        foreach (var w in watches) w.Learn();
        string bad = "";
        foreach (float v in new[] { 0f, .35f, .74f, 1.5f, 2.4f, 3.4f })
        {
            foreach (var w in watches) w.speed = v;
            for (int i = 0; i < 24; ++i) yield return null;
            foreach (var w in watches) w.Begin();
            var sheet = v == .74f || v == 1.5f || v == 2.4f ? LateSheet.Make(48, 8, 250, 24) : null;
            for (int i = 0; i < 48; ++i)
            {
                // eight poses 1/15 s apart of each base form, from the side it shows while it runs along
                if (sheet && i % 6 == 0) for (int n = 0; n < 6; ++n) { var w = watches[n]; w.shots.Add((i / 6 + 8 * n, sheet)); }
                yield return null;
            }
            foreach (var w in watches) bad += w.End(v);
            if (sheet) sheet.Save(Path.Combine(Output, $"paws_{v:0.00}.jpg"));
        }
        Assert.IsEmpty(bad, bad);
    }
}

// Drives one pet as CompanionActor does and measures its paws on the final pose of every frame.
[DefaultExecutionOrder(800)]
public sealed class PawWatch : MonoBehaviour
{
    static readonly Dictionary<string, string[][]> Paws = new()   // the last bones of each leg: tools/blender/pet_gait.py RIGS
    {
        ["fox"] = new[] { new[] { "0_Right_Limb_2", "0_Right_Limb_3" }, new[] { "bone_25", "bone_26" }, new[] { "0_Left_Limb_2", "0_Left_Limb_3" }, new[] { "1_Right_Limb_1", "1_Right_Limb_2" } },
        ["pup"] = new[] { new[] { "0_Left_Limb_2", "0_Left_Limb_3" }, new[] { "0_Right_Limb_2", "0_Right_Limb_3" }, new[] { "1_Left_Limb_2" }, new[] { "1_Right_Limb_2", "1_Right_Limb_3" } },
        ["shadecat"] = new[] { new[] { "1_Right_Limb_2", "1_Right_Limb_3" }, new[] { "1_Left_Limb_2", "1_Left_Limb_3" }, new[] { "0_Right_Limb_1" }, new[] { "0_Left_Limb_2", "0_Left_Limb_3" } },
        ["acorn"] = new[] { new[] { "Hand.L" }, new[] { "Hand.R" }, new[] { "Foot.L" }, new[] { "Foot.R" } },
        ["shark"] = new[] { new[] { "Left_Foot", "Left_Toes" }, new[] { "Right_Foot", "Right_Toes" } },
        ["starbear"] = new[] { new[] { "Left_Foot", "Left_Toes" }, new[] { "Right_Foot", "Right_Toes" } },
    };
    public float speed;
    public readonly List<(int tile, LateSheet sheet)> shots = new();
    string rig; float height, turn; Animator anim; SkinnedMeshRenderer skin; Mesh mesh;
    int[][] soles;
    readonly List<Vector3> now = new(), then = new();
    float[] low, slide; Vector3[] drift; int[] down; int frames; bool on;

    public static PawWatch On(Transform root, GameObject model, string rig, float height)
    {
        var w = root.gameObject.AddComponent<PawWatch>();
        w.rig = rig; w.height = height; w.anim = model.GetComponentInChildren<Animator>();
        w.anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        w.skin = model.GetComponentsInChildren<SkinnedMeshRenderer>().First(r => r.name != "far");
        w.mesh = new Mesh();
        return w;
    }

    void Read(List<Vector3> to)
    {
        skin.BakeMesh(mesh, true); mesh.GetVertices(to);
        var m = skin.transform.localToWorldMatrix;   // a bake with scale is in the renderer's own space
        if (soles == null) for (int i = 0; i < to.Count; ++i) to[i] = m.MultiplyPoint3x4(to[i]);
        else foreach (var paw in soles) foreach (int i in paw) to[i] = m.MultiplyPoint3x4(to[i]);
    }

    // the underside of every paw, taken from the standing pose
    public void Learn()
    {
        soles = null; Read(now);
        Debug.Log($"[Paws] {name} is {now.Max(p => p.y) - now.Min(p => p.y):0.00} m tall, its body {height:0.00}");
        var weights = skin.sharedMesh.boneWeights;
        soles = Paws[rig].Select(names =>
        {
            var set = new HashSet<int>(Enumerable.Range(0, skin.bones.Length).Where(b => names.Any(n => skin.bones[b].name.EndsWith(n))));
            float On(BoneWeight w) => (set.Contains(w.boneIndex0) ? w.weight0 : 0) + (set.Contains(w.boneIndex1) ? w.weight1 : 0) + (set.Contains(w.boneIndex2) ? w.weight2 : 0) + (set.Contains(w.boneIndex3) ? w.weight3 : 0);
            var mine = Enumerable.Range(0, weights.Length).Where(i => On(weights[i]) > .3f).ToArray();
            Assert.IsNotEmpty(mine, rig + " paw " + names[0]);
            float floor = mine.Min(i => now[i].y);
            return mine.Where(i => now[i].y < floor + .05f * height).ToArray();
        }).ToArray();
    }

    public void Begin()
    {
        int n = soles.Length; low = new float[n]; slide = new float[n]; drift = new Vector3[n]; down = new int[n]; frames = 0;
        for (int i = 0; i < n; ++i) low[i] = 1;
        then.Clear(); on = true;
    }

    void Update()
    {
        if (!anim) return;
        PetClips.Travel(anim, rig, speed, height, false);
        transform.position += transform.forward * (speed * Time.deltaTime);
    }

    void LateUpdate()
    {
        if (!on) return;
        Read(now); ++frames;
        float floor = transform.position.y, near = .008f * height;
        for (int p = 0; p < soles.Length; ++p)
        {
            float least = soles[p].Min(i => now[i].y) - floor; low[p] = Mathf.Min(low[p], least);
            if (least < near) ++down[p];
            if (then.Count == 0) continue;
            var held = soles[p].Where(i => now[i].y - floor < near && then[i].y - floor < near).ToArray();
            if (held.Length == 0) { drift[p] = Vector3.zero; continue; }
            var move = Vector3.zero; foreach (int i in held) move += now[i] - then[i];
            move.y = 0; drift[p] += move / held.Length; slide[p] = Mathf.Max(slide[p], drift[p].magnitude);
        }
        then.Clear(); then.AddRange(now);
        foreach (var (tile, sheet) in shots) sheet.Now(tile, transform.position + new Vector3(-.25f, .75f, -3.6f) * height / .6f, transform.position + Vector3.up * height * .5f);
        shots.Clear();
    }

    public string End(float v)
    {
        float param = anim.GetFloat("Speed");
        string line = $"{name} at {v:0.00} m/s: Speed {param:0.00} x{anim.speed:0.00}; on the ground {string.Join("/", down.Select(d => $"{(float)d / frames:P0}"))}, lowest {low.Min() / height * 100:+0.0;-0.0}%, slides {slide.Max() / height * 100:0.0}% ({slide.Max() * 100:0.0} cm)";
        Debug.Log("[Paws] " + line);
        on = false;
        return low.Min() < -.012f * height || low.Max() > .012f * height || slide.Max() > (v > 2.5f ? .16f : .09f) * height ? line + "\n" : "";
    }
    void OnDestroy() { if (mesh) Destroy(mesh); }
}
