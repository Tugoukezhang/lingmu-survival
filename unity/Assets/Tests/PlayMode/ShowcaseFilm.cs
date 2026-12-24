// 12-24 (Claude): films of people, so that stiffness can be looked at frame by frame and measured (tools/acting/motion_report.py). A line of the plan (Showcase.cs):
//   name | Town | 10 | film:<hero|ali|lumi|granny|innkeeper>/<what> | distance yaw pitch fov | size=480x270 every=2 seconds=12 lift=.66
// what:
//   course   stands, walks (half stick), runs, turns round, runs back, comes to the lens, stops, stands
//   walk, run   the same pace all the time
//   idle     stands and waits
//   work     (hero) everything he does with his hands, as the game asks for it; only=砍树,浇水 picks some
//   acts     every gesture of World/Acting.cs, one after the other; only=Wave,Nod picks some
// The person stands on a plain floor away from the island. yaw 0 looks him in the face, 90 sees him from his left; a course runs across the picture.
// Pictures: art/raw/shots/film/<name>/0000.jpg ...; beside them <name>.txt (frame rate, bones, parents, what began in which frame) and <name>.f32:
// for every frame and bone x y z and the rotation x y z w in world space.
#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Lingmu.Game;
using Lingmu.Player;
using Lingmu.World;
using UnityEngine;

public static class ShowcaseFilm
{
    static readonly Vector3 Stage = new(420, 0, 40);
    static float N(string s) => float.Parse(s, CultureInfo.InvariantCulture);

    internal static IEnumerator Shoot(string folder, string name, string who, string what, Transform hero, Camera cam, float[] v, System.Func<string, string> flag)
    {
        var orbit = cam.GetComponent<OrbitCamera>(); var mover = hero.GetComponent<PlayerMover>(); bool lead = who == "hero";
        var person = lead ? hero : Object.FindObjectsByType<NpcIdle>(FindObjectsSortMode.None).First(n => n.name.EndsWith("_" + who)).transform;
        var idle = person.GetComponent<NpcIdle>(); var life = person.GetComponentInChildren<CharacterLife>(); var anim = life.GetComponent<Animator>();
        Vector3 oldPlace = person.position; var oldTurn = person.rotation; var oldMap = mover.map; float oldLens = cam.fieldOfView; var oldCull = anim.cullingMode;
        anim.cullingMode = AnimatorCullingMode.AlwaysAnimate; if (idle) { idle.enabled = false; anim.speed = 1; anim.Play("Move", 0, 0); } if (orbit) orbit.enabled = false; mover.map = null;
        var pal = Object.FindObjectsByType<CompanionActor>(FindObjectsSortMode.None).Where(a => a.gameObject.activeSelf).Select(a => a.gameObject).ToArray(); var follower = Object.FindAnyObjectByType<LeadPetFollower>(); if (follower) follower.enabled = false; foreach (var p in pal) p.SetActive(false);
        var floor = Floor(); person.SetPositionAndRotation(Stage, Quaternion.Euler(0, lead ? person.eulerAngles.y : 180, 0)); if (lead) mover.FaceTowards(Stage + Vector3.back, true);
        var look = Quaternion.LookRotation(Quaternion.Euler(0, v[1], 0) * Vector3.forward) * Quaternion.Euler(v[2], 0, 0);
        var lens = cam.gameObject.AddComponent<ShowcaseChase>(); lens.Set(person, Vector3.up * N(flag("lift") ?? ".66") - look * Vector3.forward * v[0], look, v[3]);
        var trace = person.gameObject.AddComponent<PoseTrace>(); trace.Follow(anim.transform);
        for (int i = 0; i < 24; i++) yield return null;
        string into = Path.Combine(folder, "film", name); if (Directory.Exists(into)) foreach (var old in Directory.GetFiles(into, "*.jpg")) File.Delete(old);
        Directory.CreateDirectory(into); trace.Begin();
        var size = (flag("size") ?? "480x270").Split('x').Select(int.Parse).ToArray(); int every = int.Parse(flag("every") ?? "2"), shown = 0; float seconds = N(flag("seconds") ?? "12"); string only = flag("only");
        var stick = Vector2.zero;      // set anew in every frame: the stick on the screen writes its own rest into it
        IEnumerator For(float time)
        {
            for (int n = Mathf.RoundToInt(time * 30); n > 0; n--)
            {
                if (lead) PlayerMover.Stick = stick;
                yield return null;
                if (every > 0 && shown++ % every == 0) HomeIslandPlayTests.Photo(Path.Combine(into, (shown / every).ToString("0000") + ".jpg"), false, size[0], size[1]);
            }
        }
        string key = who; var own = lead ? null : new Performance(anim);      // NpcIdle is off here: somebody has to say what the whole body does
        IEnumerator Go(Vector2 way, float push, float time)
        {
            if (lead) { stick = way.normalized * push; yield return For(time); stick = PlayerMover.Stick = Vector2.zero; yield break; }
            var set = NpcIdle.Gaits(key); float pace = push > .7f ? NpcIdle.Hurry(key) : set[1].speed, v0 = 0; var flat = Quaternion.Euler(0, look.eulerAngles.y, 0) * new Vector3(way.x, 0, way.y);
            for (int n = Mathf.RoundToInt(time * 30); n > 0; n--)
            {
                float dt = Time.deltaTime; var to = Quaternion.LookRotation(flat); person.rotation = Quaternion.RotateTowards(person.rotation, to, 230 * dt);
                v0 = Quaternion.Angle(person.rotation, to) > 60 ? 0 : Mathf.MoveTowards(v0, pace, dt * 6); person.position += flat.normalized * (v0 * dt); NpcIdle.SetPace(anim, key, v0, true); own?.Drive(v0 > .05f, false, false, dt);
                yield return For(1 / 30f);
            }
            NpcIdle.SetPace(anim, key, 0, true);
        }
        IEnumerator Stand(float time)
        {
            for (int n = Mathf.RoundToInt(time * 30); n > 0; n--) { if (!lead) { NpcIdle.SetPace(anim, key, 0, true); own.Drive(false, what == "acts", what == "idle", Time.deltaTime); } yield return For(1 / 30f); }
        }
        switch (what)
        {
            case "course":
                trace.Note("stand"); yield return Stand(1); trace.Note("walk"); yield return Go(Vector2.right, .4f, 2.4f); trace.Note("run"); yield return Go(Vector2.right, 1, 2);
                trace.Note("turn"); yield return Go(Vector2.left, 1, 1.6f); trace.Note("to lens"); yield return Go(Vector2.down, 1, 1.2f); trace.Note("stop"); yield return Stand(2.4f);
                break;
            case "walk": trace.Note("walk"); yield return Go(Vector2.right, .4f, seconds); break;
            case "run": trace.Note("run"); yield return Go(Vector2.right, 1, seconds); break;
            case "idle": trace.Note("stand"); yield return Stand(seconds); break;
            case "work":
                foreach (var verb in (only ?? "砍树,敲石头,开垦,播种,浇水,收获,摸摸,聊天").Split(','))
                {
                    var (clip, from, hold, tool, impact, _) = GameSession.ActionClip(verb); if (clip == null) continue;
                    trace.Note(verb); mover.PlayAction(clip, from, hold, tool: tool); yield return For(hold + .7f);
                }
                if (only == null || only.Contains("钓鱼"))
                {
                    trace.Note("钓鱼"); mover.PlayAction("fish_cast", .35f, .65f, "fish_wait", 0, 2.2f, "tool_net"); yield return For(2.7f);
                    trace.Note("收线"); mover.PlayAction("fish_reel", 0, .8f, tool: "tool_net"); yield return For(1.5f);
                }
                if (only == null || only.Contains("撒网")) { trace.Note("撒网"); mover.PlayAction("net_throw", 0, 1.5f, "cheer", .3f, 1.8f, "tool_net"); yield return For(4); }
                break;
            case "acts":
                var asked = person.gameObject.AddComponent<ShowcaseActor>(); asked.life = life;
                foreach (var word in (only ?? string.Join(",", System.Enum.GetNames(typeof(HandAct)).Where(x => x != "Rest"))).Split(','))
                {
                    asked.act = HandAct.Rest; asked.at = null; trace.Note("rest"); yield return Stand(.7f);
                    asked.act = System.Enum.Parse<HandAct>(word); if (asked.act is HandAct.Point or HandAct.Show) asked.at = person.position + new Vector3(2.6f, 1.9f, -3); trace.Note(word); yield return Stand(N(flag("hold") ?? "2"));
                }
                Object.Destroy(asked); break;
            default: throw new System.ArgumentException("no film called " + what);
        }
        trace.Save(Path.Combine(folder, "film", name), every);
        PlayerMover.Stick = Vector2.zero; Object.Destroy(trace); Object.Destroy(lens); Object.Destroy(floor); mover.map = oldMap; cam.fieldOfView = oldLens; anim.cullingMode = oldCull; person.SetPositionAndRotation(oldPlace, oldTurn);
        if (own != null) { own.Forget(); NpcIdle.Attend(anim); anim.CrossFadeInFixedTime("Move", .1f); } if (idle) idle.enabled = true; if (orbit) { orbit.enabled = true; orbit.Snap(); }
        foreach (var p in pal) if (p) p.SetActive(true); if (follower) follower.enabled = true;
        Debug.Log($"[Film] {name}: {trace.Frames} frames"); yield return null;
    }

    // Half-metre tiles in two near shades: a boot that slides shows against them.
    static GameObject Floor()
    {
        var o = GameObject.CreatePrimitive(PrimitiveType.Quad); o.name = "film floor"; o.transform.SetPositionAndRotation(Stage, Quaternion.Euler(90, 0, 0)); o.transform.localScale = Vector3.one * 80;
        var tile = new Texture2D(2, 2, TextureFormat.RGB24, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat }; Color a = new Color32(214, 205, 183, 255), b = new Color32(200, 190, 168, 255); tile.SetPixels(new[] { a, b, b, a }); tile.Apply();
        var paint = new Material(Shader.Find("Universal Render Pipeline/Simple Lit")) { mainTexture = tile, mainTextureScale = Vector2.one * 80 }; o.GetComponent<Renderer>().sharedMaterial = paint;
        return o;
    }
}

// The lens goes along with somebody, never up and down with him.
[DefaultExecutionOrder(900)]
public sealed class ShowcaseChase : MonoBehaviour
{
    Transform whom; Vector3 off; Quaternion look; float lens;
    public void Set(Transform t, Vector3 o, Quaternion q, float f) { whom = t; off = o; look = q; lens = f; }
    void LateUpdate() { if (!whom) return; transform.SetPositionAndRotation(whom.position + off, look); GetComponent<Camera>().fieldOfView = lens; }
}

// Writes down where every bone of somebody is when all late updates have had their say.
[DefaultExecutionOrder(940)]
public sealed class PoseTrace : MonoBehaviour
{
    Transform[] bones; readonly List<float> kept = new(); readonly List<string> notes = new(); bool on;
    internal int Frames => bones == null ? 0 : kept.Count / (bones.Length * 7);
    internal void Follow(Transform model)
    {
        var used = new HashSet<Transform>(model.GetComponentsInChildren<SkinnedMeshRenderer>(true).SelectMany(s => s.bones).Where(b => b));
        foreach (var b in used.ToArray()) for (var t = b; t && t != model; t = t.parent) used.Add(t);
        bones = new[] { transform, model }.Concat(model.GetComponentsInChildren<Transform>(true).Where(used.Contains)).Distinct().ToArray();
    }
    internal void Begin() { kept.Clear(); notes.Clear(); on = true; }
    internal void Note(string what) => notes.Add($"{Frames} {what}");
    void LateUpdate()
    {
        if (!on) return;
        foreach (var b in bones) { var p = b ? b.position : Vector3.zero; var q = b ? b.rotation : Quaternion.identity; kept.Add(p.x); kept.Add(p.y); kept.Add(p.z); kept.Add(q.x); kept.Add(q.y); kept.Add(q.z); kept.Add(q.w); }
    }
    internal void Save(string path, int every)
    {
        on = false; var raw = new byte[kept.Count * 4]; System.Buffer.BlockCopy(kept.ToArray(), 0, raw, 0, raw.Length); File.WriteAllBytes(path + ".f32", raw);
        File.WriteAllLines(path + ".txt", new[] { $"fps 30 every {every} frames {Frames} bones {bones.Length}" }.Concat(bones.Select((b, i) => $"bone {i} {System.Array.IndexOf(bones, b.parent)} {b.name}")).Concat(notes.Select(n => "note " + n)));
    }
}
#endif
