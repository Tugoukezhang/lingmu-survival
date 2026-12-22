// 12-22 (Claude): photographs and films from a plan file, so that a look at any corner of the game costs no new code.
//   art/raw/shots/plan.txt, one picture a line:
//     name | scene | hour | target | distance yaw pitch fov | flags
//   scene: HomeIsland, Town, Expedition, House, Title. target: hero, pet, an x,y,z, +<library key> (set down in front of the
//   hero), or part of an object's name with #n for the n-th nearest to the hero. yaw 0 looks the target in the face (people
//   and pets) or north; flags: hud, play (the game's own camera), lift=<m>, size=WxH, act=<state>, speed=<0..2>, wait=<s>.
// Explicit: runs only when it is named. Unity -runTests -testPlatform PlayMode -testFilter Showcase.Photograph
#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Lingmu.Game;
using Lingmu.Player;
using Lingmu.Rules;
using Lingmu.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

[Explicit, Timeout(1800000)]
public sealed class Showcase
{
    static string Root => Path.GetFullPath(Path.Combine(Application.dataPath, "../../art/raw/shots"));
    string oldDir; float oldStep;

    [SetUp] public void Prepare()
    {
        oldDir = GameSession.SaveDirOverride; oldStep = Time.captureDeltaTime;
        Directory.CreateDirectory(Path.Combine(Root, "save")); GameSession.SaveDirOverride = Path.Combine(Root, "save");
        Time.captureDeltaTime = 1f / 30;
    }
    [TearDown] public void Restore() { Time.captureDeltaTime = oldStep; GameSession.ForgetState(); GameSession.SaveDirOverride = oldDir; }

    static float N(string s) => float.Parse(s, CultureInfo.InvariantCulture);

    static GameState Sample(string scene, float hour)
    {
        var s = SaveRules.NewGameState(1, starter: "fox");
        s.day = 5; s.clock = (int)(hour * 60);
        if (scene == "HomeIsland")
        {
            var f = HomeIslandLayout.Generate().FarmRect; string[] seeds = { "item_seed_carrot", "item_seed_carrot" };
            for (int i = 0; i < 6; i++) { var key = Farm.PlotKey(f.x + i % 3, f.y + i / 3); if (Farm.Till(s, key).ok && i != 5) { Farm.Plant(s, key, seeds[i % 2]); if (i % 2 == 0) Farm.Water(s, key); } }
        }
        else if (scene == "Town") Travel.GoTown(s);
        else if (scene == "Expedition") Travel.Depart(s, "new");
        s.clock = (int)(hour * 60);
        return s;
    }

    [UnityTest] public IEnumerator Photograph()
    {
        string now = null; Transform hero = null; OrbitCamera orbit = null; Camera cam = null;
        foreach (var raw in File.ReadAllLines(Path.Combine(Root, "plan.txt")))
        {
            if (raw.Trim().Length == 0 || raw.StartsWith("#")) continue;
            var c = raw.Split('|').Select(x => x.Trim()).ToArray();
            string name = c[0], scene = c[1], target = c[3]; float hour = N(c[2]); var v = c[4].Split(' ').Where(x => x != "").Select(N).ToArray(); string flags = c.Length > 5 ? c[5] : "";
            string Flag(string k) => flags.Split(' ').Where(x => x.StartsWith(k + "=")).Select(x => x.Substring(k.Length + 1)).FirstOrDefault();
            if (now != scene + hour)
            {
                GameSession.ForgetState(); GameSession.UseState(Sample(scene, hour)); SceneManager.LoadScene(scene);
                for (int i = 0; i < 20; i++) yield return null;
                now = scene + hour; cam = Camera.main; orbit = cam.GetComponent<OrbitCamera>(); hero = GameSession.I ? GameSession.I.player : null;
                if (GameSession.I) GameSession.I.timeScale = 0;
                foreach (var w in Object.FindObjectsByType<WildPet>(FindObjectsSortMode.None)) w.cooldown = Time.time + 999;
                if (!File.Exists(Path.Combine(Root, scene + "_objects.txt")))
                    File.WriteAllLines(Path.Combine(Root, scene + "_objects.txt"), Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None)
                        .GroupBy(r => r.transform.parent ? r.transform.parent.name + "/" + r.name : r.name).OrderBy(g => g.Key).Select(g => $"{g.Key} x{g.Count()} at {g.First().bounds.center:F1} size {g.First().bounds.size:F2}"));
            }
            GameObject set = null; Vector3 at, face = Vector3.forward; float tall = 0;
            if (target.Contains(",")) { var p = target.Split(',').Select(N).ToArray(); at = new Vector3(p[0], p[1], p[2]); }
            else
            {
                Transform t;
                if (target == "hero") t = hero;
                else if (target == "pet") t = Object.FindObjectsByType<CompanionActor>(FindObjectsSortMode.None).OrderBy(a => (a.transform.position - hero.position).sqrMagnitude).First().transform;
                else if (target.StartsWith("+"))
                {
                    var key = target.Substring(1); string species = key.StartsWith("pet_") ? key.Substring(4).Replace("_evolved", "") : null; bool grown = key.EndsWith("_evolved");
                    set = new GameObject("shown " + key); set.transform.position = hero.position + new Vector3(0, 0, -1.6f); set.transform.rotation = Quaternion.Euler(0, 180, 0);
                    var m = species != null ? ModelLibrary.PlacePet(key, set.transform, set.transform.position, PetClips.Body(species, grown), 180) : ModelLibrary.Place(key, set.transform, set.transform.position, N(Flag("tall") ?? "1.2"), true, 180);
                    if (species != null) PetLife.Add(m, species, set.transform, PetClips.Height(species, grown));
                    var an = m.GetComponentInChildren<Animator>();
                    if (an) { an.cullingMode = AnimatorCullingMode.AlwaysAnimate; if (Flag("speed") != null) an.SetFloat("Speed", N(Flag("speed"))); if (Flag("act") != null) an.Play(Flag("act"), 0, 0); }
                    t = set.transform;
                }
                else
                {
                    var bits = target.Split('#'); int k = bits.Length > 1 ? int.Parse(bits[1]) : 0; var o = hero ? hero.position : Vector3.zero;
                    t = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(x => x.name.ToLowerInvariant().Contains(bits[0].ToLowerInvariant()) && x.GetComponentInChildren<Renderer>()).OrderBy(x => (x.position - o).sqrMagnitude).ElementAtOrDefault(k);
                    Assert.IsTrue(t, name + ": nothing called " + target);
                }
                at = t.position; face = Vector3.ProjectOnPlane(t.forward, Vector3.up).normalized;
                bool alive = target is "hero" or "pet" || t.GetComponentInChildren<Animator>();
                if (!alive) { face = Vector3.back; var b = new Bounds(t.position, Vector3.zero); foreach (var r in t.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds); at = b.center; }
                else { var b = ModelLibrary.Bounds(t.gameObject); tall = target == "hero" ? 1.18f : Mathf.Min(b.size.y, 1.4f); at += Vector3.up * (tall * .5f); }
                if (target == "hero" && !flags.Contains("play")) hero.GetComponent<PlayerMover>().FaceTowards(hero.position + Vector3.back, true);
                if (target == "hero") face = Vector3.back;
            }
            at += Vector3.up * N(Flag("lift") ?? "0");
            for (float left = N(Flag("wait") ?? (set ? ".7" : ".25")); left > 0; left -= 1f / 30) yield return null;
            var size = (Flag("size") ?? "1600x900").Split('x').Select(int.Parse).ToArray();
            bool own = flags.Contains("play"); float lens = cam.fieldOfView;
            if (!own)
            {
                if (orbit) orbit.enabled = false;
                var look = Quaternion.LookRotation(-(Quaternion.Euler(0, v[1], 0) * face)) * Quaternion.Euler(v[2], 0, 0);
                var pin = cam.gameObject.AddComponent<ShowcaseLens>(); pin.Set(at - look * Vector3.forward * v[0], look, v[3]);
                yield return null; yield return null;
                HomeIslandPlayTests.Photo(Path.Combine(Root, name + ".jpg"), flags.Contains("hud"), size[0], size[1]);
                Object.Destroy(pin); if (orbit) orbit.enabled = true; cam.fieldOfView = lens;
            }
            else { if (orbit) orbit.Snap(); yield return null; HomeIslandPlayTests.Photo(Path.Combine(Root, name + ".jpg"), flags.Contains("hud"), size[0], size[1]); }
            if (set) Object.Destroy(set);
            yield return null;
            Debug.Log("[Shots] " + name);
        }
    }
}

// Holds the lens after every other late update of the frame.
[DefaultExecutionOrder(900)]
public sealed class ShowcaseLens : MonoBehaviour
{
    Vector3 at; Quaternion look; float lens;
    public void Set(Vector3 p, Quaternion q, float f) { at = p; look = q; lens = f; }
    void LateUpdate() { transform.SetPositionAndRotation(at, look); GetComponent<Camera>().fieldOfView = lens; }
}
#endif
