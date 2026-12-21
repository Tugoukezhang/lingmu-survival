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
    // 12-13 (QX-A r3): Measure the same camera image that is saved for review.
    void Frame(string name, float distance, float height, GaleArena.PetView pet = null, bool closed = false, bool side = false)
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
            // 12-13 (QX-A r3): Orbit around the bowl after placement. Do not let the seat turn toward the test camera. 建议
            if (pet != null)
            {
                var front = Vector3.ProjectOnPlane(pet.jelly.Find("cloud tin").forward, Vector3.up).normalized;
                var focus = pet.jelly.position + Vector3.up * height;
                var view = Quaternion.AngleAxis(side ? 90 : 35, Vector3.up) * front;
                var rot = Quaternion.LookRotation(-view) * Quaternion.Euler(side ? 8 : 21, 0, 0);
                cam.transform.SetPositionAndRotation(focus - rot * Vector3.forward * distance, rot);
                foreach (var renderer in pet.model.GetComponentsInChildren<Renderer>(true))
                    Assert.IsFalse(renderer.bounds.Contains(cam.transform.position), name + " camera inside " + renderer.name);
            }
            cam.Render();
            RenderTexture.active = rt;
            image.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            image.Apply();
            File.WriteAllBytes(Path.Combine(DirectoryForShots, name + ".png"), image.EncodeToPNG());
            // 12-13 (QX-A r3): Difference two actual renders. An off-screen, culled or buried pet contributes no visible pixels.
            if (pet != null) CheckSilhouette(name, pet, closed, rt, image);
        }
        finally
        {
            RenderTexture.active = target;
            cam.targetTexture = original;
            // 12-13 (QX-A r3): Restore the battle-facing lens before the next Update.
            if (pet != null) Lens(distance, height);
            RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(image);
        }
    }

    // 12-13 (QX-A r3): Closed shots must show the bowl alone, open shots the pet. Ignore tiny differences from antialiasing. 建议
    float visibleArea;
    void CheckSilhouette(string name, GaleArena.PetView pet, bool closed, RenderTexture rt, Texture2D image)
    {
        var seat = pet.model.parent;
        Assert.AreEqual(!closed, seat.gameObject.activeInHierarchy, name);
        var parts = (closed ? seat.parent.Find("bowl fit") : pet.model).GetComponentsInChildren<Renderer>()
            .Where(r => r.enabled && !r.forceRenderingOff).ToArray();
        Assert.IsNotEmpty(parts, name);
        var visible = image.GetPixels32();
        try
        {
            foreach (var part in parts) part.forceRenderingOff = true;
            cam.Render();
            RenderTexture.active = rt;
            image.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            var hidden = image.GetPixels32();
            int changed = 0;
            for (int i = 0; i < visible.Length; i += 2)
            {
                var a = visible[i]; var b = hidden[i];
                if (Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) > 36) ++changed;
            }
            float area = visibleArea = 2f * changed / visible.Length;
            Debug.Log($"{name} visible={area:P2} scale={seat.localScale.x:F3} coat={pet.coat:F3}");
            Assert.That(area, Is.InRange(closed ? .025f : .006f, .28f), name);
        }
        finally
        {
            foreach (var part in parts) part.forceRenderingOff = false;
        }
    }

    // 12-13 (QX, battle 2.0): Every check uses the production evolved lookup and a real closed-mode release. 建议
    [UnityTest] public IEnumerator 乘风_十二款趴罐()
    {
        Stage();
        float baseArea = 0;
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
            // 12-13 (QX-A r3): Real paws only. The side image exposes tail/lid intersections hidden at three quarters. 建议
            Frame(prefix + "_open", 4.2f, .68f, pet);
            if (!evo) baseArea = visibleArea;
            else Assert.GreaterOrEqual(visibleArea, .80f * baseArea, prefix + " 进化后不能被罐沿吞掉");
            Frame(prefix + "_open_side", 4.2f, .68f, pet, side: true);
            var open = lid.localRotation;
            Assert.IsFalse(paws.gameObject.activeSelf);
            Assert.AreEqual(seat.localScale.x, seat.localScale.z, .0001f);
            Assert.AreEqual(seat.localScale.y, seat.localScale.z, .0001f);
            Assert.IsTrue(pet.anim.GetCurrentAnimatorStateInfo(0).IsName("tin_lounge"));
            var openScale = seat.localScale.x;
            for (float elapsed = 0; elapsed < GaleTin.HopTime; elapsed += Time.deltaTime)
            {
                pet.tin.Hop(elapsed / GaleTin.HopTime, false);
                yield return null;
            }
            pet.tin.Launch(false, new List<GV> { default, new GV(0, 1) });
            // 12-13 (QX-A r3): The safe hinge stops at 78 degrees. A folded model is completely inactive. 建议
            Frame(prefix + "_closed", 4.2f, .50f, pet, true);
            Frame(prefix + "_closed_side", 4.2f, .50f, pet, true, true);
            Assert.AreEqual(78f, Quaternion.Angle(open, lid.localRotation), .1f);
            Assert.IsFalse(paws.gameObject.activeSelf);
            Assert.Less(seat.localScale.x, openScale);
            Assert.IsFalse(seat.gameObject.activeSelf);
            pet.tin.Stop();
            bool popped = false;
            for (int frame = 0; frame < 22; frame++)
            {
                yield return null;
                var state = pet.anim.IsInTransition(0) ? pet.anim.GetNextAnimatorStateInfo(0) : pet.anim.GetCurrentAnimatorStateInfo(0);
                popped |= state.IsName("tin_pop");
                if (popped) Assert.IsFalse(state.IsName("Move"), prefix + " 站立闪帧");
            }
            Assert.IsTrue(popped, prefix);
            Assert.IsTrue(pet.anim.GetCurrentAnimatorStateInfo(0).IsName("tin_lounge"), prefix);
            Assert.IsFalse(paws.gameObject.activeSelf);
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
                // 12-13 (QX-A r3): Capture only after the mood clip, not merely its numeric blend, has arrived. 建议
                var state = pet.anim.IsInTransition(0) ? pet.anim.GetNextAnimatorStateInfo(0) : pet.anim.GetCurrentAnimatorStateInfo(0);
                Assert.IsTrue(state.IsName("idle_" + states[mood]) || mood == 0 && state.IsName(pet.shy ? "idle_shy" : "idle_bold"));
                Assert.AreEqual(mood >= 1 ? 1f : 0f, pet.soft, .01f);
                Assert.AreEqual(mood == 2 ? 1f : 0f, pet.happy, .01f);
                // 12-13 (QX, battle 2.0): The idle silhouette changes while the shared spring stays within the team test's tolerance. 建议
                Assert.Greater(pet.posture.y / pet.posture.x, .90f, "紧张姿势保留身体比例");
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
    // 12-13 (QX-A r3): The dazed strip records a new impact while a previously broken foe is still swaying.
    IEnumerator Contact(bool heavy, bool boss = false, bool dazed = false)
    {
        Stage(boss);
        var mine = arena.Spawn("fox", new GV(boss ? -1.36f : -.82f, -.1f), new GV(1, 0));
        var other = arena.Spawn(boss ? "starbear" : "fox", new GV(boss ? .86f : .82f, 0), new GV(-1, -.7f), boss);
        mine.element = GameData.Species(mine.species).element;
        Assert.AreEqual(0, GaleFx.ElementIndex(mine), "焰尾狐使用火系命中特效");
        other.foe = true;
        other.element = GameData.Species(other.species).element;
        arena.Equip(mine, false);
        arena.fx.Bind(arena, cam, other);
        arena.SetShooter(mine);
        for (int i = 0; i < 10; ++i) yield return null;
        var home = other.holder.position;
        // 12-13 (QX-A r3): Sample the frame immediately before contact, plus seven nonuniform offsets after that. 建议
        string prefix = boss ? "ui_boss_react" : dazed ? "ui_react_dazed" : heavy ? "ui_react_heavy" : "ui_react_light";
        if (dazed)
        {
            other.revealedDaze = true;
            GaleArena.Dizzy(other, 1.45f);
            for (int i = 0; i < 8; i++) yield return null;
            Assert.Greater(other.dizzy, 0);
        }
        if (heavy && !boss)
        {
            var mist = arena.transform.Find("gale flecks").GetComponent<MeshRenderer>().sharedMaterial;
            var dust = arena.transform.Find("gale dust").GetComponent<ParticleSystemRenderer>().sharedMaterial;
            Assert.AreEqual("GaleMist", mist.GetTexture("_Mist").name);
            Assert.AreEqual("GalePowder", dust.GetTexture("_Mist").name);
            arena.fx.ShellShow(other, 1, 3);
        }
        // 12-13 (QX-A r3): Reproduce the target's pre-contact anticipation, then verify the impact wins the pose tag. 建议
        if (!boss && !dazed)
        {
            GaleArena.Startle(other);
            for (int frame = 0; frame < 3; ++frame) yield return null;
            Assert.IsTrue(other.anim.GetCurrentAnimatorStateInfo(0).IsName("startle"));
        }
        Frame(prefix + "_00", boss ? 8.7f : 5.8f, boss ? 1.24f : .8f);
        yield return null;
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
                // 12-13 (QX-A r3): A single remaining pip enters the same final-piece path as GaleView. 建议
                other.previousShell = 1;
                hit.cracked = 1;
                hit.broke = true;
                arena.fx.ShellCrack(other, 1, mine.Torso);
                arena.fx.ShellBreak(other);
                arena.fx.ShellShow(other, 0, 3);
                other.revealedShell = 0;
                other.revealedDaze = true;
            }
            var tier = arena.fx.Bonk(mine, other, hit, along);
            Assert.AreEqual(heavy ? GaleFx.Weight.Crit : GaleFx.Weight.Hit, tier);
            other.revealedCalm = hit.calm;
            arena.Soothe(other);
        }
        // 12-13 (QX-A r3): Keep the time checks on every frame, including the frames omitted from the strip. 建议
        int[] sample = { -1, 0, 1, 2, 3, 5, 8, 14 };
        bool sawTake = false;
        float compression = 0, peak = 0, retreat = 0;
        int held = 0;
        // 12-13 (QX-A r3): Place even unsaved frames to retain the original hold, recoil and root assertions. 建议
        for (int i = 0; i <= sample[sample.Length - 1]; ++i)
        {
            int index = System.Array.IndexOf(sample, i);
            if (index >= 0) Frame($"{prefix}_{index:00}", boss ? 8.7f : 5.8f, boss ? 1.24f : .8f);
            else arena.PlacePets(cam);
            var state = other.anim.IsInTransition(0) ? other.anim.GetNextAnimatorStateInfo(0) : other.anim.GetCurrentAnimatorStateInfo(0);
            sawTake |= state.IsName(boss ? "hurt" : heavy ? "hit_heavy" : "hit_light");
            if (i == 0)
            {
                Assert.IsTrue(other.locked);
                Assert.IsTrue(boss || mine.locked);
                Assert.IsTrue(boss || mine.jelly.localScale.y < mine.springScale.y);
                compression = other.jelly.localScale.y;
                Assert.GreaterOrEqual(compression, .87f, "重叠压缩不能压扁脸");
                Assert.GreaterOrEqual(mine.jelly.localScale.y, .90f, "罐身不能压成薄片");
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
        // 12-13 (QX-A r3): A procedural spring alone cannot satisfy the motion integration test.
        Assert.IsTrue(sawTake, prefix);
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
        mine.element = GameData.Species(mine.species).element;
        bold.foe = true;
        bold.element = GameData.Species(bold.species).element;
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
        // 12-13 (QX-A r3): Blink.Hold cancels the PetLife expression. Keep it only as the legacy fallback.
        if (mine.eyes) Assert.AreEqual(!mine.life, mine.eyes.Hold);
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
    // 12-13 (QX-A r3): Guard the separate dazed contact and late release.
    [UnityTest] public IEnumerator 乘风_晕中受击() => Contact(false, dazed: true);
    [UnityTest] public IEnumerator 乘风_雾主破面() => Contact(true, true);
}
