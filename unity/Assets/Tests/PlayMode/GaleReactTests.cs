// 12-13 (QX, battle 2.0): Inspect the real arena and rigs in isolation from the overlay. No rig sampling or edits in LateUpdate.
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Lingmu.Game;
using Lingmu.Rules;
using Lingmu.UI;
using Lingmu.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

// 12-13 (QX, battle 2.0): Allow for slow CPU readback on the shared capture machine. 建议
[Timeout(420000)]
public class GaleReactTests
{
    static string DirectoryForShots => Path.GetFullPath(Path.Combine(Application.dataPath, "../../art/raw/qxa_check"));
    string oldDir;
    float oldStep;
    Camera cam;
    // 12-13 (QX, battle 2.0): Keep Camera.main facing the arena between captures so aim, LOD and culling use the same lens.
    Lingmu.Player.OrbitCamera orbit;
    bool wasOrbiting, wasOrtho;
    Vector3 oldEye;
    Quaternion oldRotation;
    float oldFov;
    GaleArena arena;
    GaleState g;

    // 12-13 (QX, battle 2.0): Boot the game lighting and model library. Keep test saves in the same ignored directory. 建议
    [UnitySetUp] public IEnumerator Start()
    {
        oldStep = Time.captureDeltaTime;
        oldDir = GameSession.SaveDirOverride;
        Time.captureDeltaTime = 1f / 30;
        Directory.CreateDirectory(DirectoryForShots);
        GameSession.SaveDirOverride = Path.Combine(DirectoryForShots, "react_save");
        GameSession.UseState(SaveRules.NewGameState(starter: "fox"));
        SceneManager.LoadScene("HomeIsland");
        for (int frame = 0; frame < 6; ++frame) yield return null;
        cam = Camera.main;
        Assert.IsNotNull(cam);
        // 12-13 (QX, battle 2.0): Mirror GaleView's orbit hand-off before the first model is culled.
        oldEye = cam.transform.position;
        oldRotation = cam.transform.rotation;
        oldFov = cam.fieldOfView;
        wasOrtho = cam.orthographic;
        orbit = cam.GetComponent<Lingmu.Player.OrbitCamera>();
        wasOrbiting = orbit && orbit.enabled;
        if (orbit) orbit.enabled = false;
        cam.orthographic = false;
    }

    // 12-13 (QX, battle 2.0): Always restore time, also after a failed assertion.
    [TearDown] public void Clean()
    {
        Time.captureDeltaTime = oldStep;
        if (arena) Object.Destroy(arena.gameObject);
        // 12-13 (QX, battle 2.0): Leave no review lens behind, including on an early assertion failure.
        if (cam)
        {
            cam.transform.SetPositionAndRotation(oldEye, oldRotation);
            cam.fieldOfView = oldFov;
            cam.orthographic = wasOrtho;
        }
        if (orbit) orbit.enabled = wasOrbiting;
        GameSession.SaveDirOverride = oldDir;
        GameSession.ForgetState();
    }

    // 12-13 (QX, battle 2.0): Use an empty test lane so no obstacle moves a foot during a measured recoil. 建议
    void Stage(bool guardian = false)
    {
        var party = new List<PetInstance> { PetMath.CreateStarter("fox", 4, "rider") };
        var wild = new List<PetInstance> { PetMath.CreateStarter("fox", 4, "receiver") };
        var battle = Battle.Create(party, wild, new List<ItemStack>(), () => .5);
        g = guardian ? Gale.CreateBoss(battle, 7) : Gale.Create(battle, 7);
        g.field = new GaleField { radius = Gale.Radius };
        arena = GaleArena.Build(new Vector3(0, 1.5f, 140), g);
        Lens(guardian ? 8.7f : 6, guardian ? 1.24f : .8f);
    }

    // 12-13 (QX, battle 2.0): Hold the viewing axes steady during the fixed-step samples, including the rotated boss field. 建议
    void Lens(float distance, float height)
    {
        var facing = arena.transform.rotation * Quaternion.Euler(25, 0, 0);
        cam.transform.SetPositionAndRotation(arena.transform.position + Vector3.up * height - facing * Vector3.forward * distance, facing);
        cam.fieldOfView = 32;
    }

    // 12-13 (QX, battle 2.0): Only the art takes the pose. Use a constant field-relative lens to measure screen travel. 建议
    void Frame(string name, float distance, float height)
    {
        var target = RenderTexture.active;
        var original = cam.targetTexture;
        var rt = RenderTexture.GetTemporary(1600, 900, 24);
        var image = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        try
        {
            Lens(distance, height);
            cam.targetTexture = rt;
            arena.PlacePets(cam);
            cam.Render();
            RenderTexture.active = rt;
            image.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            image.Apply();
            File.WriteAllBytes(Path.Combine(DirectoryForShots, name + ".png"), image.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active = target;
            cam.targetTexture = original;
            RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(image);
        }
    }

    // 12-13 (QX, battle 2.0): Every check uses the production evolved lookup and a real closed-mode release. 建议
    [UnityTest] public IEnumerator 乘风_十二款趴罐()
    {
        Stage();
        foreach (string sp in new[] { "fox", "pup", "acorn", "shark", "starbear", "shadecat" })
        foreach (bool evo in new[] { false, true })
        {
            var key = PetStage.KeyFor(sp, evo, null);
            Assert.AreEqual("pet_" + sp + (evo ? "_evolved" : ""), key);
            var pet = arena.Spawn(sp, default, new GV(.5f, -1), skinKey: key);
            arena.Equip(pet, evo);
            var tin = pet.jelly.Find("cloud tin");
            var seat = tin.Find("tin seat");
            var parts = tin.Find("bowl fit").GetComponentsInChildren<MeshRenderer>(true);
            var lid = parts.Single(m => m.name == "Lid").transform;
            var paws = parts.Single(m => m.name == "Paws");
            Assert.IsTrue(pet.model.IsChildOf(seat));
            Assert.IsTrue(parts.All(m => m.sharedMaterial == parts[0].sharedMaterial));
            Assert.AreEqual(sp + (evo ? "_evolved" : ""), parts[0].sharedMaterial.GetTexture("_BaseMap").name);
            Assert.LessOrEqual(parts.Sum(m => (int)m.GetComponent<MeshFilter>().sharedMesh.GetIndexCount(0) / 3), 3500);
            for (int j = 0; j < 14; ++j) yield return null;
            string prefix = "ui_tin_sp_" + sp + (evo ? "_evo" : "");
            Frame(prefix + "_open", 4.2f, .75f);
            var open = lid.localRotation;
            Assert.AreEqual(PetClips.State(pet.anim, "tin_lounge") == null, paws.gameObject.activeSelf);
            for (float elapsed = 0; elapsed < GaleTin.HopTime; elapsed += Time.deltaTime)
            {
                pet.tin.Hop(elapsed / GaleTin.HopTime, false);
                yield return null;
            }
            pet.tin.Launch(false, new List<GV> { default, new GV(0, 1) });
            Frame(prefix + "_closed", 4.2f, .75f);
            Assert.Greater(Quaternion.Angle(open, lid.localRotation), 85);
            Assert.IsFalse(paws.gameObject.activeSelf);
            Assert.Less(seat.localPosition.y, .2f);
            pet.holder.gameObject.SetActive(false);
            Object.Destroy(pet.holder.gameObject);
            yield return null;
        }
    }

    // 12-13 (QX, battle 2.0): One wild pet per temperament. Check all three threshold transitions and the full-calm cheer. 建议
    [UnityTest] public IEnumerator 乘风_安心写在身体上()
    {
        Stage();
        var bold = arena.Spawn("fox", new GV(-1, 0), new GV(.25f, -1));
        var shy = arena.Spawn("acorn", new GV(1, 0), new GV(-.25f, -1));
        bold.foe = shy.foe = true;
        Assert.IsFalse(bold.shy);
        Assert.IsTrue(shy.shy);
        arena.fx.Bind(arena, cam, bold);
        var states = new[] { "tense", "soft", "happy" };
        foreach (var pet in new[] { bold, shy })
        {
            var home = pet.holder.position;
            foreach (int calm in new[] { 29, 30, 69, 70, 99, 100 })
            {
                pet.revealedCalm = calm;
                Assert.AreEqual(calm < 30 ? 0 : calm < 70 ? 1 : calm < 100 ? 2 : 3, pet.Mood);
            }
            pet.revealedCalm = 0;
            float low = 0;
            for (int mood = 0; mood < states.Length; ++mood)
            {
                pet.revealedCalm = new[] { 12, 48, 82 }[mood];
                for (int i = 0; i < 15; ++i) yield return null;
                Assert.AreEqual(mood, pet.Mood);
                Assert.AreEqual(mood >= 1 ? 1f : 0f, pet.soft, .01f);
                Assert.AreEqual(mood == 2 ? 1f : 0f, pet.happy, .01f);
                // 12-13 (QX, battle 2.0): The idle silhouette changes while the shared spring stays within the team test's tolerance. 建议
                if (mood == 0) low = pet.posture.y;
                if (mood == 1) Assert.Greater(pet.posture.y, low);
                Assert.Less((pet.jelly.localScale - Vector3.one).magnitude, .03f);
                Assert.AreEqual(home, pet.holder.position);
                Frame("ui_state_" + states[mood] + (pet.shy ? "_shy" : "_bold"), 6, .8f);
            }
            pet.revealedCalm = Gale.CalmMax;
            int previousPose = pet.pose;
            arena.PlacePets(cam);
            Assert.Greater(pet.pose, previousPose);
        }
    }

    // 12-13 (QX, battle 2.0): Drive the same Bonk and PlacePets route as GaleView, with fixed paired poses at 30 Hz. 建议
    IEnumerator Contact(bool heavy, bool boss = false)
    {
        Stage(boss);
        var mine = arena.Spawn("fox", new GV(boss ? -1.36f : -.82f, -.1f), new GV(1, 0));
        var other = arena.Spawn(boss ? "starbear" : "fox", new GV(boss ? .86f : .82f, 0), new GV(-1, -.7f), boss);
        mine.element = "fire";
        other.foe = true;
        other.element = boss ? "light" : "fire";
        arena.Equip(mine, false);
        arena.fx.Bind(arena, cam, other);
        arena.SetShooter(mine);
        for (int i = 0; i < 10; ++i) yield return null;
        var home = other.holder.position;
        var along = arena.Dir(new GV(-1, 0));
        if (boss)
        {
            // 12-13 (QX, battle 2.0): Record the final mask, including the real stagger and the guardian's own hurt take. 建议
            foreach (var fog in g.fog) arena.BreakFog(fog);
            Assert.AreEqual(0, arena.FogCount);
            Assert.IsTrue(other.stagger);
        }
        else
        {
            var hit = new GaleHit { kind = "body", speed = heavy ? 10 : 2.6f, calm = 8 };
            mine.tin.Contact(true);
            GaleArena.Bump(mine, along, .12f);
            GaleArena.Bump(other, along, 0);
            if (heavy)
            {
                other.previousShell = 2;
                other.revealedShell = 0;
                other.revealedDaze = true;
            }
            var tier = arena.fx.Bonk(mine, other, hit, along);
            Assert.AreEqual(heavy ? GaleFx.Weight.Crit : GaleFx.Weight.Hit, tier);
            other.revealedCalm = hit.calm;
            arena.Soothe(other);
        }
        string prefix = boss ? "ui_boss_react" : heavy ? "ui_react_heavy" : "ui_react_light";
        float compression = 0, peak = 0, retreat = 0;
        int held = 0;
        for (int i = 0; i < 8; ++i)
        {
            Frame($"{prefix}_{i:00}", boss ? 8.7f : 5.8f, boss ? 1.24f : .8f);
            if (i == 0)
            {
                Assert.IsTrue(other.locked);
                Assert.IsTrue(boss || mine.locked);
                Assert.IsTrue(boss || mine.jelly.localScale.y < mine.springScale.y);
                compression = other.jelly.localScale.y;
                Assert.Less(compression, other.springScale.y);
            }
            if (other.locked)
            {
                ++held;
                // 12-13 (QX, battle 2.0): Allow a sub-millimetre world/local round trip on the rotated boss island. 建议
                Assert.Less(Vector3.Distance(other.frozenAt, other.jelly.position), .001f);
                Assert.AreEqual(0, other.anim.speed);
            }
            else
            {
                retreat = Mathf.Max(retreat, Vector3.Dot(other.jelly.position - home, other.knock));
                peak = Mathf.Max(peak, other.jelly.localScale.y);
            }
            Assert.AreEqual(home, other.holder.position);
            yield return null;
        }
        Assert.That(held, Is.InRange(2, 3));
        Assert.Greater(peak, compression + .08f);
        Assert.Greater(retreat, .09f);
        if (!boss)
        {
            Assert.AreEqual(heavy, other.stagger);
            Assert.AreEqual(heavy ? .35f : .15f, other.distance, .001f);
            if (heavy) Assert.Greater(other.dizzy, 0);
            Assert.Less(Vector3.Distance(mine.fitted, mine.model.localPosition), .001f);
        }
    }

    // 12-13 (QX, battle 2.0): A partial crack startles without a daze. Reversing the charge braces the whole tin before impact. 建议
    [UnityTest] public IEnumerator 乘风_裂壳与迎撞()
    {
        Stage();
        var mine = arena.Spawn("pup", new GV(-1, 0), new GV(1, 0));
        var bold = arena.Spawn("fox", new GV(1, 0), new GV(-1, 0));
        mine.element = "ice";
        bold.foe = true;
        bold.element = "fire";
        arena.Equip(mine, false);
        arena.fx.Bind(arena, cam, bold);
        arena.SetShooter(mine);
        for (int i = 0; i < 8; ++i) yield return null;
        // 12-13 (QX, battle 2.0): Switching and collecting answer without starting a shot or grabbing the pair hold. 建议
        arena.PreviewTin(false);
        Assert.Greater(mine.squishVel.y, 0);
        for (int i = 0; i < 9; ++i) yield return null;
        arena.PreviewTin(true);
        arena.Pickup(mine);
        Assert.IsFalse(mine.locked);
        for (int i = 0; i < 16; ++i) yield return null;
        bold.previousShell = 3;
        bold.revealedShell = 2;
        var normal = arena.Dir(new GV(-1, 0));
        var touch = new GaleHit { kind = "body", speed = 4, calm = 6, cracked = 1, shellLeft = 2 };
        mine.tin.Contact(true);
        GaleArena.Bump(bold, normal, 0);
        arena.fx.Bonk(mine, bold, touch, normal);
        arena.PlacePets(cam);
        Assert.IsTrue(bold.startled && !bold.stagger && bold.dizzy == 0);
        Assert.Greater(Vector3.Dot(bold.knock, -normal), .99f);
        for (int i = 0; i < 23; ++i) yield return null;
        GaleArena.Act(bold, "attack");
        for (int i = 0; i < 7; ++i) yield return null;
        Assert.Greater(mine.brace, .9f);
        if (mine.eyes) Assert.IsTrue(mine.eyes.Hold);
        arena.LaunchFx(bold, new GV(-1, 0));
        var charge = new GaleHit { kind = "body", speed = 6, vigor = 4 };
        GaleArena.Bump(mine, -normal, 0);
        arena.fx.Bonk(bold, mine, charge, -normal);
        GaleArena.Act(mine, "hit");
        GaleArena.Dizzy(mine, 1);
        arena.PlacePets(cam);
        Assert.IsTrue(mine.locked && bold.locked);
        Assert.Greater(Vector3.Dot(mine.knock, normal), .99f);
        for (int i = 0; i < 16; ++i) yield return null;
        // 12-13 (QX, battle 2.0): Also cover a pre-clip rig, which must keep the procedural sway for the same duration. 建议
        Assert.Greater(mine.dizzy, 0);
        if (PetClips.State(mine.anim, "tin_wobble") != null || PetClips.State(mine.anim, "dizzy") != null)
            Assert.GreaterOrEqual(mine.dazedPose, 0);
        for (int i = 0; i < 24; ++i) yield return null;
        Assert.Less(mine.dazedPose, 0);
        Assert.AreEqual(0, mine.brace);
    }

    // 12-13 (QX, battle 2.0): One clean stage per tier so a previous spring cannot influence the next sample.
    [UnityTest] public IEnumerator 乘风_受击轻碰() => Contact(false);
    [UnityTest] public IEnumerator 乘风_受击重撞() => Contact(true);
    [UnityTest] public IEnumerator 乘风_雾主破面() => Contact(true, true);
}
