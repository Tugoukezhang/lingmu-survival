// 12-13 (QX-H, characters): Capture the live Animator after the secondary bone pass without WaitForEndOfFrame in batch mode.
using System.Collections;
using System.IO;
using System.Linq;
using Lingmu.Game;
using Lingmu.Player;
using Lingmu.Rules;
using Lingmu.UI;
using Lingmu.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

// 12-13 (QX-H, characters): Allow slow software capture without changing the simulation step. 建议
[Timeout(420000)]
public sealed class CharacterTests
{
    // 12-13 (QX-H, characters): Keep the test save and evidence in the current project, independent of the editor's working directory. 建议
    static string Root => Path.GetFullPath(Path.Combine(Application.dataPath, "../../art/raw/qxh_check"));
    float capture;
    string originalSave;
    Vector2 stick;

    [SetUp]
    public void Begin()
    {
        Directory.CreateDirectory(Root);
        capture = Time.captureDeltaTime;
        stick = PlayerMover.Stick;
        originalSave = GameSession.SaveDirOverride;
        GameSession.SaveDirOverride = Path.Combine(Root, "playmode-" + System.Guid.NewGuid().ToString("N"));
        GameSession.ForgetState();
        Time.captureDeltaTime = 1f / 30f;
        PlayerMover.Stick = Vector2.zero;
    }

    [TearDown]
    public void End()
    {
        PlayerMover.Stick = stick;
        Time.captureDeltaTime = capture;
        GameSession.SaveDirOverride = originalSave;
        GameSession.ForgetState();
    }

    [UnityTest]
    public IEnumerator ResidentSpeechFollowsMood()
    {
        GameSession.UseState(SaveRules.NewGameState(starter: "fox"));
        SceneManager.LoadScene("Town");
        for (int i = 0; i < 10; i++) yield return null;
        var residents = Object.FindObjectsByType<NpcIdle>(FindObjectsSortMode.None);
        Assert.IsNotEmpty(residents);
        var block = new MaterialPropertyBlock();
        foreach (var npc in residents)
        {
            var actor = npc.GetComponentInChildren<CharacterLife>();
            var skin = npc.GetComponentsInChildren<SkinnedMeshRenderer>().First(s => s.name != "far" &&
                s.sharedMaterial && s.sharedMaterial.HasProperty("_Speech"));
            Assert.AreEqual("Murmur", skin.sharedMaterial.GetTexture("_Vowels").name, npc.name);
            Assert.AreEqual("FaceBrush", skin.sharedMaterial.GetTexture("_FaceBrush").name, npc.name);
            foreach (var (line, expected) in new[] { ("稳啦！", 3), ("小心！", 6) })
            {
                actor.StoryLook(npc.transform.position + npc.transform.forward + Vector3.up, true);
                actor.SpeakLine(line);
                bool opened = false;
                float eye = 0;
                for (int i = 0; i < 12; i++)
                {
                    yield return null;
                    skin.GetPropertyBlock(block);
                    if (i >= 7) eye = Mathf.Max(eye, block.GetFloat("_LidOpening"));
                    var mouth = block.GetVector("_Speech");
                    if (mouth.z <= 0 || mouth.y <= 0) continue;
                    Assert.AreEqual((float)expected, mouth.x, npc.name + line);
                    opened = true;
                }
                Assert.IsTrue(opened, npc.name + line);
                if ((npc.name.EndsWith("_ali") || npc.name.EndsWith("_lumi")) && !GaleFx.MotionReduced())
                {
                    // the mood lives in the paint (brow, lid, corner of the mouth); the skin under it holds still
                    if (expected == 6) Assert.Less(block.GetVector("_Speech").w, -.45f, npc.name);
                    else Assert.Greater(block.GetVector("_Speech").w, .3f, npc.name);
                    foreach (var shape in new[] { "BrowKnit", "BrowLift", "LidAccent" })
                        Assert.AreEqual(0, skin.GetBlendShapeWeight(skin.sharedMesh.GetBlendShapeIndex(shape)), .01f, npc.name + " " + shape);
                    Assert.Less(skin.GetBlendShapeWeight(skin.sharedMesh.GetBlendShapeIndex("JawOpen")), 16, npc.name);
                }
                if (npc.name.EndsWith("_granny") && !GaleFx.MotionReduced())
                {
                    Assert.AreEqual("Iris", skin.sharedMaterial.GetTexture("_Iris").name);
                    if (expected == 6) Assert.Greater(eye, .25f, "Warning should be visible through the glasses");
                    else
                    {
                        // 12-24 (Claude): she looks at him while she begins, and smiles with closed eyes after the word that counts
                        Assert.Greater(eye, .25f, "Welcome begins with a look");
                        for (int i = 0; i < 18; i++) yield return null;
                        skin.GetPropertyBlock(block); Assert.Less(block.GetFloat("_LidOpening"), .15f, "Welcome should keep her smiling eyes");
                    }
                }
                actor.StoryLook(null, false);
                yield return null;
            }
        }
    }

    [UnityTest]
    public IEnumerator CareReactionsFollowTheSelectedPet()
    {
        var state = SaveRules.NewGameState(starter: "fox");
        string food = GameData.Species(state.Pet(state.party[0]).species).food;
        Inventory.AddItem(state.inventory, food, 1);
        GameSession.UseState(state);
        SceneManager.LoadScene("HomeIsland");
        for (int i = 0; i < 12; i++) yield return null;
        var game = GameSession.I;
        var mover = game.player.GetComponent<PlayerMover>();
        var actor = game.GetComponent<LeadPetFollower>().Actor;
        game.player.position += Vector3.back * 1.65f;
        var face = mover.model.GetComponentInChildren<CharacterLife>();
        var skin = face.GetComponentsInChildren<SkinnedMeshRenderer>()
            .First(r => r.name != "far" && r.sharedMaterial.HasProperty("_Speech"));
        var pet = actor.GetComponentsInChildren<SkinnedMeshRenderer>()
            .First(r => r.name != "far" && r.sharedMaterial.HasProperty("_BaseMap"));
        var block = new MaterialPropertyBlock();
        // Batch mode may never render a camera. Evaluate the same bone passes
        // as on screen and sample before PetLife restores the clip in Update.
        face.GetComponent<Animator>().cullingMode = AnimatorCullingMode.AlwaysAnimate;
        actor.GetComponentInChildren<Animator>().cullingMode = AnimatorCullingMode.AlwaysAnimate;
        var sample = Camera.main.gameObject.AddComponent<QxhLateCapture>();
        sample.Partner = actor;
        bool Happy() => pet.sharedMaterial.GetTexture("_BaseMap").name.EndsWith("_happy");
        void Place()
        {
            mover.FaceTowards(game.player.position + Vector3.back, true);
            actor.Warp(game.player.position + Vector3.back * .9f + Vector3.right * .48f);
        }
        Place();
        game.Act(new Spot { kind = "companion", key = actor.Uid, verb = "摸摸", pos = actor.transform.position });
        Assert.IsTrue(actor.Caring);
        Assert.IsFalse(mover.Acting, "A gathering clip must not override pet care");
        for (int i = 0; i < 16; i++) yield return null;
        Assert.IsTrue(Happy());
        skin.GetPropertyBlock(block);
        if (!GaleFx.MotionReduced())
        {
            Assert.Greater(block.GetVector("_IrisAim").x, .015f);
            Assert.Greater(block.GetVector("_IrisAim").w, .22f);
            Assert.AreEqual(2f, block.GetVector("_Speech").x);
            Assert.Greater(skin.GetBlendShapeWeight(skin.sharedMesh.GetBlendShapeIndex("CheekLift")), 4);
            for (int i = 0; i < 8; i++) yield return null;
            var wrist = face.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.LeftHand);
            var hand = wrist.TransformPoint(.00102f, .0343f, .01441f);
            pet.GetPropertyBlock(block);
            var contact = block.GetVector("_FurPress");
            Assert.Greater(contact.w, .15f, $"Expected contact at {hand}, forehead {sample.Crown}, pet {actor.transform.position}");
            Assert.Less(Vector3.Distance(hand, (Vector3)contact), .009f, "Pressure must follow the moving palm");
            Assert.Less(Vector3.Distance(hand, sample.Crown), .02f, "The actual palm must reach the head");
        }
        // A cut to another actor must release the gaze even during a happy response.
        face.StoryLook(game.player.position + Vector3.up + Vector3.back - Vector3.right, false);
        for (int i = 0; i < 10; i++) yield return null;
        skin.GetPropertyBlock(block);
        Assert.AreEqual(0f, block.GetVector("_Speech").z);
        if (!GaleFx.MotionReduced()) Assert.Less(block.GetVector("_IrisAim").x, -.02f);
        pet.GetPropertyBlock(block);
        Assert.AreEqual(0f, block.GetVector("_FurPress").w, "A cut must release the coat");
        face.StoryLook(null, false);
        for (int i = 0; i < 20; i++) yield return null;
        Assert.IsFalse(actor.Caring);
        Assert.IsFalse(Happy());
        Assert.IsFalse(game.PetPet(actor.Uid));
        Assert.IsFalse(actor.Caring);

        game.PauseFor("care-test");
        try
        {
            Place();
            Assert.IsTrue(game.Feed(actor.Uid, food));
            for (int i = 0; i < 5; i++) yield return null;
            Assert.IsFalse(actor.Caring);
        }
        finally { game.ResumeFor("care-test"); }
        for (int i = 0; i < 14; i++) yield return null;
        Assert.IsTrue(actor.Caring);
        Assert.IsFalse(Happy(), "Still taking the bite");
        for (int i = 0; i < 10; i++) yield return null;
        Assert.IsTrue(Happy(), "Smile after the bite");
        pet.GetPropertyBlock(block);
        Assert.AreEqual(0f, block.GetVector("_FurPress").w, "Feeding must not flatten the coat");
        for (int i = 0; i < 30; i++) yield return null;
        Assert.IsFalse(actor.Caring);
        Assert.IsFalse(Happy());
    }

    [UnityTest]
    public IEnumerator YardPetReceivesTheStrokeAndReleasesItsCoat()
    {
        var state = SaveRules.NewGameState(starter: "fox");
        var cat = PetMath.CreateStarter("shadecat", 2, "yard-cat");
        state.pets.Add(cat);
        GameSession.UseState(state);
        SceneManager.LoadScene("HomeIsland");
        for (int i = 0; i < 12; ++i) yield return null;
        var game = GameSession.I;
        var player = game.player;
        player.position += Vector3.back * 1.65f;
        player.GetComponent<PlayerMover>().FaceTowards(player.position + Vector3.back, true);
        var lead = game.GetComponent<LeadPetFollower>().Actor;
        var yard = game.Area.GetComponentsInChildren<CompanionActor>().First(a => a.Uid == cat.uid);
        lead.Warp(player.position + Vector3.right * 1.6f);
        yard.Warp(player.position + Vector3.back * .81f - Vector3.right * .63f);
        var block = new MaterialPropertyBlock();
        player.GetComponent<PlayerMover>().model.GetComponentInChildren<Animator>().cullingMode = AnimatorCullingMode.AlwaysAnimate;
        yard.GetComponentInChildren<Animator>().cullingMode = AnimatorCullingMode.AlwaysAnimate;
        var coat = yard.GetComponentsInChildren<SkinnedMeshRenderer>().First(r => r.name != "far");
        game.Act(new Spot { kind = "companion", key = cat.uid, verb = "摸摸", pos = yard.transform.position });
        Assert.IsTrue(yard.Caring);
        float peak = 0;
        for (int i = 0; i < 52; ++i)
        {
            yield return null;
            coat.GetPropertyBlock(block);
            peak = Mathf.Max(peak, block.GetVector("_FurPress").w);
            Assert.IsFalse(lead.Caring);
        }
        if (!GaleFx.MotionReduced()) Assert.Greater(peak, .55f, "The selected resident should come within reach");
        Assert.AreEqual(0f, block.GetVector("_FurPress").w);
    }

    [UnityTest]
    public IEnumerator SurpriseKeepsItsMouthThroughABlink()
    {
        GameSession.UseState(SaveRules.NewGameState(starter: "fox"));
        SceneManager.LoadScene("HomeIsland");
        for (int i = 0; i < 12; i++) yield return null;
        var model = GameSession.I.player.GetComponent<PlayerMover>().model;
        var face = model.GetComponentInChildren<CharacterLife>();
        var skin = face.GetComponentsInChildren<SkinnedMeshRenderer>()
            .First(r => r.name != "far" && r.sharedMaterial.HasProperty("_Speech"));
        var blink = model.GetComponentInChildren<Blink>();
        face.Surprise();
        blink.ForPortrait();
        blink.CloseForBeat(.21f);
        for (int i = 0; i < 3; i++) yield return null;
        Assert.AreEqual("H01_hero_big_surprise", skin.sharedMaterial.GetTexture("_BaseMap").name);
        Assert.AreEqual(1f, skin.sharedMaterial.GetFloat("_Blink"));
        if (!GaleFx.MotionReduced())
        {
            var startled = new MaterialPropertyBlock(); skin.GetPropertyBlock(startled);
            Assert.Less(startled.GetVector("_IrisAim").z, -.12f, "The painted brow stays raised through a startled blink");
        }
        for (int i = 0; i < 8; i++) yield return null;
        Assert.AreEqual("H01_hero_big_surprise", skin.sharedMaterial.GetTexture("_BaseMap").name);
        Assert.AreEqual(0f, skin.sharedMaterial.GetFloat("_Blink"));
        Assert.Greater(skin.sharedMaterial.GetVector("_EyePaint").x, 0);
        Assert.AreEqual(4f, skin.sharedMaterial.GetFloat("_HeroPose"));
        Assert.AreEqual("FaceBrush", skin.sharedMaterial.GetTexture("_FaceBrush").name);
        var block = new MaterialPropertyBlock();
        blink.CloseForBeat(.21f);
        bool partial = false;
        for (int i = 0; i < 5; i++)
        {
            yield return null;
            skin.GetPropertyBlock(block);
            float amount = block.GetFloat("_Curtain");
            partial |= amount > .01f && amount < .99f;
        }
        Assert.IsTrue(partial, "A blink must have an intermediate eyelid pose");
        Assert.Greater(block.GetFloat("_Curtain"), .95f);
        blink.ForPortrait();
        skin.GetPropertyBlock(block);
        Assert.AreEqual(0f, block.GetFloat("_Curtain"), "The shutter must reopen the eyes immediately");
    }

    [UnityTest]
    public IEnumerator BrothStaysLevelWhileDrinking()
    {
        GameSession.UseState(SaveRules.NewGameState(starter: "fox"));
        SceneManager.LoadScene("HomeIsland");
        for (int i = 0; i < 10; i++) yield return null;
        var mover = GameSession.I.player.GetComponent<PlayerMover>();
        var hero = mover.model.GetComponentInChildren<CharacterLife>();
        var target = mover.transform.position + mover.Facing + Vector3.up;
        foreach (float offer in new[] { .5f, 1f, .5f })
        {
            hero.StoryLook(target, false, offer);
            for (int i = 0; i < 5; i++) yield return null;
            var bowl = GameObject.Find("SoupBowl(Clone)");
            Assert.IsTrue(bowl);
            var shell = bowl.transform.Find("Bowl");
            var fill = bowl.transform.Find("Broth");
            Assert.IsTrue(shell && fill);
            // The Blender mesh was exported with its vertical axis along local Z.
            Assert.Greater(Mathf.Abs(Vector3.Dot(fill.forward, Vector3.up)), .9999f);
            Assert.AreEqual(offer == 1 ? 8 : 0, Vector3.Angle(shell.forward, fill.forward), .1f);
        }
        hero.StoryLook(null, false);
        yield return null;
        Assert.IsFalse(GameObject.Find("SoupBowl(Clone)"));
    }

    [UnityTest]
    public IEnumerator TownGreetingAndEscortSpeech()
    {
        var state = SaveRules.NewGameState(starter: "fox");
        Assert.IsTrue(Travel.GoTown(state).ok);
        state.clock = 15 * 60;
        GameSession.UseState(state);
        SceneManager.LoadScene("Town");
        for (int i = 0; i < 10; i++) yield return null;
        var session = GameSession.I;
        session.timeScale = 0;
        var town = (TownArea)session.Area;
        var people = Object.FindObjectsByType<NpcIdle>(FindObjectsSortMode.None);
        NpcIdle Person(string key) => people.Single(n => n.name.EndsWith("_" + key));
        void Stand(Vector3 at) => session.player.position = new Vector3(at.x, session.player.position.y, at.z);
        var block = new MaterialPropertyBlock();
        float Opening(NpcIdle npc)
        {
            var skin = npc.GetComponentsInChildren<SkinnedMeshRenderer>().First(r => r.name != "far" &&
                r.sharedMaterial && r.sharedMaterial.HasProperty("_Speech"));
            skin.GetPropertyBlock(block);
            return block.GetVector("_Speech").y;
        }
        IEnumerator CheckBubble(NpcIdle npc, string line)
        {
            float peak = 0;
            for (int i = 0; i < 16; i++)
            {
                yield return null;
                peak = Mathf.Max(peak, Opening(npc));
            }
            var text = npc.GetComponentsInChildren<TMPro.TextMeshPro>().FirstOrDefault(t => t.text == line);
            Assert.IsTrue(text, npc.name + " missing visible line " + line);
            Assert.Greater(peak, .1f, npc.name + " did not speak " + line);
            Assert.IsFalse(npc.Speaking, "A passing line must not take dialogue focus");
        }

        var granny = Person("granny");
        Stand(granny.transform.position + Vector3.back * 1.2f);
        yield return CheckBubble(granny, TownLines.Greeting(state, "granny"));
        Assert.AreEqual(0, Town.FriendOf(state, "granny"));
        session.PauseFor("greeting test");
        try
        {
            yield return null;
            yield return null;
            Assert.AreEqual(0, Opening(granny));
        }
        finally { session.ResumeFor("greeting test"); }
        yield return null;
        Assert.AreEqual(0, Opening(granny), "An interrupted greeting must not restart");

        // Resume a walk with two milestones already recorded. The real TownArea owns the last line.
        var ali = Person("ali");
        state.town.quests["ali_wood"] = "done";
        state.town.friend["ali"] = 40;
        Assert.IsTrue(Town.Accept(state, "ali_bag").ok);
        Assert.IsTrue(Town.Accompany(state, "ali_bag", "north", 9, 6, 6).ok);
        Assert.IsTrue(Town.Accompany(state, "ali_bag", "north", 9, 3, 3).ok);
        yield return null;
        var mark = town.BridgeApproach + Vector3.back * .45f;
        Stand(mark + Vector3.left * .5f);
        ali.transform.position = mark + Vector3.right * .6f;
        yield return CheckBubble(ali, GameData.Quest("ali_bag").accompany.lines.Last());
        Assert.AreEqual("done", Town.QuestState(state, "ali_bag"));
        Assert.AreEqual(50, Town.FriendOf(state, "ali"));
        yield return new WaitForSeconds(2.7f);
        Assert.AreEqual(0, Opening(ali), "The receipt must not repeat its last syllable");
    }

    // 12-22 (Claude, owner: "踮着脚尖跑"): The ankles were pinned to half a centimetre while the heels hung ten centimetres in the
    // air for a week, because every check read the ankle bone. Read the soles of the skinned mesh, in the running game,
    // after foot IK and every late bone pass.
    static readonly string[] Outdoors = { "HomeIsland", "Town" };

    [UnityTest]
    public IEnumerator SolesRollFromHeelToToe([ValueSource(nameof(Outdoors))] string scene)
    {
        GameSession.UseState(SaveRules.NewGameState(starter: "fox"));
        SceneManager.LoadScene(scene);
        for (int i = 0; i < 10; i++) yield return null;
        var mover = GameSession.I.player.GetComponent<PlayerMover>();
        var cam = Camera.main;
        var ui = Object.FindAnyObjectByType<GameUI>();
        var anim = mover.model.GetComponentInChildren<Animator>();
        var life = anim.GetComponent<CharacterLife>();
        var watch = cam.gameObject.AddComponent<SoleWatch>();
        var recorder = cam.gameObject.AddComponent<QxhLateCapture>();
        bool input = ui && ui.enabled;
        try
        {
            if (ui) ui.enabled = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var direction = Lane(mover, cam);
            var start = mover.transform.position;
            var axis = mover.Facing;
            string bad = "";
            foreach (var (gait, pace) in new[] { ("walk", .74f), ("jog", 1.5f), ("run", 2.4f) })
            {
                mover.transform.position = start;
                mover.FaceTowards(start + axis, true);
                PlayerMover.Stick = direction * (pace / mover.speed);
                for (int i = 0; i < 14; i++) yield return null;
                watch.Begin(anim, life.Floor);
                for (int i = 0; i < 90 && Vector3.Dot(mover.transform.position - start, axis) < 4.3f; i++)
                {
                    if (i == 6) recorder.Strips(anim, mover.transform, axis, Path.Combine(Root, $"soles_{(scene == "Town" ? "town_" : "")}{gait}"), false);
                    yield return null;
                }
                bad += watch.End(gait);
                Assert.That(recorder.Remaining, Is.Zero, gait);
                recorder.Save();
                PlayerMover.Stick = Vector2.zero;
                for (int i = 0; i < 20; i++) yield return null;
            }
            // Standing still again: both soles flat on the ground.
            watch.Begin(anim, life.Floor);
            for (int i = 0; i < 10; i++) yield return null;
            bad += watch.End("rest");
            if (scene == "HomeIsland")
            {
                Slope(mover, cam);
                for (int i = 0; i < 24; i++) yield return null;
                watch.Begin(anim, life.Floor);
                for (int i = 0; i < 10; i++) yield return null;
                bad += watch.End("slope");
                Assert.That(life.LastGroundedFrame, Is.GreaterThanOrEqualTo(Time.frameCount - 1), "Move 没收到 OnAnimatorIK");
            }
            Assert.IsEmpty(bad);
        }
        finally
        {
            PlayerMover.Stick = Vector2.zero;
            Object.Destroy(watch); Object.Destroy(recorder);
            if (ui) ui.enabled = input;
        }
    }

    // 12-22 (Claude): On their patrols the residents walk upright in a gait of their own, soles on the ground. They used to be
    // carried along in the old run: bent double, arms straight out.
    [UnityTest]
    public IEnumerator ResidentsWalkTheirPatrol()
    {
        var state = SaveRules.NewGameState(starter: "fox");
        state.clock = 8 * 60;
        GameSession.UseState(state);
        SceneManager.LoadScene("Town");
        for (int i = 0; i < 10; i++) yield return null;
        var residents = Object.FindObjectsByType<NpcIdle>(FindObjectsSortMode.None).OrderBy(n => n.name).ToArray();
        Assert.That(residents.Length, Is.EqualTo(3));
        var watches = residents.Select(n => new GameObject("soles of " + n.name).AddComponent<SoleWatch>()).ToArray();
        var actors = residents.Select(n => n.GetComponentInChildren<Animator>()).ToArray();
        foreach (var a in actors) a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        state.clock = 19 * 60;   // morning posts to evening posts
        // Granny (the first) leaves over loose stones; the paving that shows a flat sole starts after three seconds.
        var from = new[] { 90, 24, 24 };
        var sheet = LateSheet.Make(24, 8, 300);
        for (int i = 0; i < 134; i++)
        {
            for (int n = 0; n < 3; n++)
            {
                if (i != from[n]) continue;
                Assert.That(actors[n].GetFloat("Speed"), Is.InRange(.95f, 1.05f), residents[n].name + " should walk, neither stand nor run");
                watches[n].Begin(actors[n], residents[n].GetComponentInChildren<CharacterLife>().Floor);
            }
            yield return null;
            for (int n = 1; n < 3; n++) if (i == from[n] + 44) watches[n].Pause();
            if (i < 32 || i % 4 != 0 || i >= 48) continue;
            foreach (var n in residents)
            {
                var middle = n.transform.position + Vector3.up * .62f;
                sheet.Shoot(middle + n.transform.right * 2.3f + n.transform.forward * .4f, middle);
                sheet.Shoot(middle + n.transform.forward * 2.2f + n.transform.right * .9f + Vector3.up * .25f, middle);
            }
        }
        sheet.Save(Path.Combine(Root, "residents_walk.png"));
        string bad = "";
        int judged = 0;
        for (int n = 0; n < 3; n++)
        {
            bad += watches[n].End(residents[n].name.Substring(4) + " walk", .03f);
            judged += watches[n].judged;
            var spine = actors[n].GetComponentsInChildren<Transform>().First(t => t.name == "Neck").position
                - actors[n].GetComponentsInChildren<Transform>().First(t => t.name == "Hips").position;
            if (Vector3.Angle(spine, Vector3.up) > 20) bad += residents[n].name + " walks bent\n";
            Object.Destroy(watches[n].gameObject);
        }
        Assert.IsEmpty(bad);
        Assert.That(judged, Is.GreaterThanOrEqualTo(4), "too few feet were seen on flat ground");
    }

    // 12-22 (Claude): The bend over a pet follows from its height and his own arm, so the palm has to come down on every one.
    [UnityTest]
    public IEnumerator PalmReachesEveryCoat()
    {
        GameSession.UseState(SaveRules.NewGameState(starter: "fox"));
        SceneManager.LoadScene("HomeIsland");
        for (int i = 0; i < 12; i++) yield return null;
        var game = GameSession.I;
        var mover = game.player.GetComponent<PlayerMover>();
        var life = mover.model.GetComponentInChildren<CharacterLife>();
        life.GetComponent<Animator>().cullingMode = AnimatorCullingMode.AlwaysAnimate;
        game.player.position += Vector3.back * 1.65f;
        var sheet = LateSheet.Make(24, 6, 320);
        string far = "";
        foreach (string species in new[] { "fox", "pup", "acorn", "shark", "starbear", "shadecat" })
        foreach (bool evolved in new[] { false, true })
        {
            var pet = game.S.Pet(game.S.party[0]);
            pet.species = species; pet.evolved = evolved;
            var actor = game.GetComponent<LeadPetFollower>().Actor;
            actor.Bind(pet);   // the follower only looks for a new skin twice a second
            for (int i = 0; i < 5; i++) yield return null;
            actor.GetComponentInChildren<Animator>().cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var at = game.player.position;
            mover.FaceTowards(at + Vector3.back, true);
            actor.Warp(at + Vector3.back * .9f + Vector3.right * .48f);
            for (int i = 0; i < 3; i++) yield return null;
            actor.RespondToCare(false);
            Assert.IsTrue(actor.Caring);
            float best = 1; int held = 0;
            for (int i = 0; i < 48; i++)
            {
                yield return null;
                best = Mathf.Min(best, life.PalmGap);
                if (life.PalmGap < .008f && actor.Caring) held++;
                if (i != 20) continue;
                var middle = (at + actor.transform.position) * .5f + Vector3.up * .5f;
                sheet.Shoot(middle + new Vector3(-1.9f, .35f, -.45f), middle);
                sheet.Shoot(middle + new Vector3(.75f, .5f, -1.8f), middle);
            }
            string line = $"{species}{(evolved ? " evolved" : "")}: palm {best * 100:F1} cm from the coat at best, on it for {held} frames, crown at {actor.Crown.y - actor.transform.position.y:F2} m";
            Debug.Log("[Soles] " + line);
            if (held < 8) far += line + "\n";
        }
        sheet.Save(Path.Combine(Root, "care_every_pet.png"));
        if (!GaleFx.MotionReduced()) Assert.IsEmpty(far);
    }

    // 12-13 (QX-H, characters): Locate a straight unobstructed track in the actual map, in camera space. 建议
    static Vector2 Lane(PlayerMover mover, Camera cam)
    {
        var forward = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
        var start = mover.transform.position;
        var inputs = new[] { Vector2.down, Vector2.right, Vector2.left, Vector2.up };
        for (int n = 0; n <= 25; n++)
        foreach (var input in inputs)
        {
            var at = n == 0 ? start : start + new Vector3((n - 1) % 5 - 2, 0, (n - 1) / 5 - 2);
            var dir = forward * input.y + Vector3.Cross(Vector3.up, forward) * input.x;
            bool clear = true;
            for (int k = 0; k <= 44; ++k)
            {
                var p = at + dir * (.1f * k);
                if ((mover.map && !mover.map.FootFits(p)) || (SolidBody.PushOut(p, .25f, null) - p).sqrMagnitude > .0001f)
                { clear = false; break; }
            }
            if (!clear) continue;
            mover.transform.position = at;
            mover.FaceTowards(at + dir, true);
            var orbit = cam.GetComponent<OrbitCamera>();
            if (orbit) orbit.Snap();
            return input;
        }
        Assert.Fail("出生点周围没有足够的步行空间");
        return Vector2.zero;
    }

    // 12-13 (QX-H, characters): Use the real raised home terrain and a clear stance with a cross-slope instead of a test plane. 建议
    static IslandTerrain Slope(PlayerMover mover, Camera cam)
    {
        var island = Object.FindAnyObjectByType<IslandTerrain>();
        Assert.IsTrue(island && mover.map);
        Vector3 best = default;
        float height = 0;
        var start = mover.transform.position;
        for (int z = -16; z <= 16; ++z)
        for (int x = -16; x <= 16; ++x)
        {
            var p = start + new Vector3(x * .5f, 0, z * .5f);
            if (p.x < .5f || p.x > island.Cols - .5f || -p.z < .5f || -p.z > island.Rows - .5f) continue;
            if (!mover.map.FootFits(p) || (SolidBody.PushOut(p, .25f, null) - p).sqrMagnitude > .0001f) continue;
            float a = island.FootHeightAt(p.x - .105f, -p.z);
            float b = island.FootHeightAt(p.x + .105f, -p.z);
            float diff = Mathf.Abs(a - b);
            if (diff > height && diff < .045f) { height = diff; best = p; }
        }
        Assert.That(height, Is.GreaterThan(.002f), "没有找到有实际高差的落脚处");
        mover.transform.position = best;
        mover.FaceTowards(best + Vector3.back, true);
        var orbit = cam.GetComponent<OrbitCamera>();
        if (orbit) orbit.Snap();
        return island;
    }

    // 12-13 (QX-H, characters): Replay the production gain event on a normal and a rare tile, without granting items or changing rules. 建议
    [UnityTest, Explicit("QX-H rare gain routing")]
    public IEnumerator RareGain()
    {
        var trip = SaveRules.NewGameState(seed: 316, starter: "fox");
        Assert.IsTrue(Travel.Depart(trip, "new").ok);
        GameSession.UseState(trip);
        SceneManager.LoadScene("Expedition");
        for (int i = 0; i < 30; ++i) yield return null;
        var game = GameSession.I;
        var map = ((ExpeditionArea)game.Area).Island;
        var ordinary = map.resources.First(t => !t.rare);
        var rare = map.rare.First();
        var model = game.player.GetComponent<PlayerMover>().model;
        var skin = model.GetComponentsInChildren<SkinnedMeshRenderer>().First(r => r.name != "far");
        var blink = model.GetComponentInChildren<Blink>();
        bool blinking = blink.enabled;
        var cam = Camera.main;
        var recorder = cam.gameObject.AddComponent<QxhLateCapture>();
        try
        {
            blink.enabled = false;
            game.Gained("item_crystal", HomeIslandLayout.TileToWorld(ordinary.tx, ordinary.ty));
            for (int i = 0; i < 2; ++i) yield return null;
            Assert.AreEqual("H01_hero_big", skin.sharedMaterial.GetTexture("_BaseMap").name);
            game.Gained("item_crystal", HomeIslandLayout.TileToWorld(rare.tx, rare.ty));
            // 12-13 (QX-H, characters): Record the real rare-gain switch at the face, even when the orbit is zoomed out.
            recorder.Strips(model.GetComponentInChildren<Animator>(), game.player,
                game.player.GetComponent<PlayerMover>().Facing, Path.Combine(Root, "Expedition_rare_gain"), true);
            for (int i = 0; i < 8; ++i) yield return null;
            recorder.Save();
            Assert.AreEqual("H01_hero_big_surprise", skin.sharedMaterial.GetTexture("_BaseMap").name);
        }
        finally { blink.enabled = blinking; Object.Destroy(recorder); }
    }

    // 12-13 (QX-H, characters): Pose the same skinned resident in both views and restore off-screen culling and blink even on failure. 建议
    static IEnumerator Portraits(Transform root, string key, QxhLateCapture recorder, string path)
    {
        var actor = root.GetComponentInChildren<Animator>();
        Assert.IsTrue(actor, key);
        var mode = actor.cullingMode;
        var blink = root.GetComponentInChildren<Blink>();
        bool enabled = blink && blink.enabled, held = blink && blink.Hold;
        Assert.IsTrue(key == "granny" || blink, key + " 缺闭眼贴图");
        try
        {
            actor.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            if (blink) blink.enabled = false;
            for (int i = 0; i < (blink ? 2 : 1); ++i)
            {
                if (i == 1) { blink.Hold = true; blink.enabled = true; }
                yield return null;
                recorder.Strips(actor, root, root.forward, path + (i == 0 ? "" : "_blink"), true);
                for (int f = 0; f < 8; ++f) yield return null;
                recorder.Save();
                var body = actor.GetComponentsInChildren<SkinnedMeshRenderer>().First(s => s.name != "far");
                Assert.AreEqual(i == 1, body.sharedMaterial.GetTexture("_BaseMap").name.EndsWith("_eyes_closed"), key);
            }
        }
        finally
        {
            if (blink) { blink.enabled = false; blink.Hold = held; blink.enabled = enabled; }
            actor.cullingMode = mode;
        }
    }

    [UnityTest, Explicit("QX-H full-resolution character captures")]
    public IEnumerator HomeAndTown()
    {
        var state = SaveRules.NewGameState(starter: "fox");
        state.clock = 10 * 60;
        GameSession.UseState(state);
        foreach (var scene in new[] { "HomeIsland", "Town" })
        {
            SceneManager.LoadScene(scene);
            for (int i = 0; i < 10; i++) yield return null;
            var mover = GameSession.I.player.GetComponent<PlayerMover>();
            var cam = Camera.main;
            var ui = Object.FindAnyObjectByType<GameUI>();
            var anim = mover.model.GetComponentInChildren<Animator>();
            // 12-13 (QX-H, characters): H01 uses the unchanged big atlas. Separate motion clips must never introduce a new skinned model. 建议
            var life = anim.GetComponent<CharacterLife>();
            Assert.IsTrue(life && anim.isHuman && anim.GetComponent<CharacterSprings>(), "主角没有接入动作组件");
            var skin = mover.model.GetComponentsInChildren<SkinnedMeshRenderer>().FirstOrDefault(s =>
                s.name != "far" && s.sharedMaterial && s.sharedMaterial.HasProperty("_BaseMap") &&
                s.sharedMaterial.GetTexture("_BaseMap") && s.sharedMaterial.GetTexture("_BaseMap").name.StartsWith("H01_hero_big"));
            Assert.IsTrue(skin, "H01 没有使用原大块 UV 图");
            Assert.That(skin.bones.Length, Is.LessThanOrEqualTo(75));
            string Face() => skin.sharedMaterial.GetTexture("_BaseMap").name;
            foreach (var npc in Object.FindObjectsByType<NpcIdle>(FindObjectsSortMode.None))
            {
                Assert.IsTrue(npc.GetComponentInChildren<CharacterSprings>(), npc.name);
                foreach (var resident in npc.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    Assert.That(resident.bones.Length, Is.LessThanOrEqualTo(75), npc.name);
            }
            var recorder = cam.gameObject.AddComponent<QxhLateCapture>();
            // 12-13 (QX-H, characters): Keep random blinks from obscuring either expression during the stills.
            var blink = mover.model.GetComponentInChildren<Blink>();
            bool blinking = blink && blink.enabled, shut = blink && blink.Hold;
            var mode = anim.cullingMode;
            bool input = ui && ui.enabled;
            float initialFov = cam.fieldOfView;
            try
            {
                if (ui) ui.enabled = false;
                // 12-13 (QX-H, characters): Freeze spontaneous blinks for the measurements only.
                Assert.IsTrue(blink);
                blink.Hold = false; blink.enabled = false;
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var direction = Lane(mover, cam);
                for (int i = 0; i < 6; ++i) yield return null;
                string Prefix(string id) => Path.Combine(Root, scene + "_" + id);
                // 12-13 (QX-H, characters): Keep one world heading across each pair of views so a pivot remains visible. 建议
                var start = mover.transform.position;
                var axis = mover.Facing;
                IEnumerator Strip(string id, Vector2 push, Transform resident = null)
                {
                    PlayerMover.Stick = push;
                    // 12-13 (QX-H, characters): Let Update consume the new input before LateUpdate captures frame one.
                    yield return null;
                    recorder.Strips(resident ? resident.GetComponentInChildren<Animator>() : anim,
                        resident ? resident : mover.transform, resident ? resident.forward : mover.Facing, Prefix(id), id.StartsWith("face_"));
                    for (int i = 0; i < 8; i++) yield return null;
                    Assert.That(recorder.Remaining, Is.Zero, id);
                    recorder.Save();
                    // 12-13 (QX-H, characters): Catch a missing layer IK pass even when the clip's flat keys look planted. 建议
                    if (id == "walk" || id == "run")
                        Assert.That(life.LastGroundedFrame, Is.GreaterThanOrEqualTo(Time.frameCount - 1), "Move 没收到 OnAnimatorIK");
                }
                // 12-13 (QX-H, characters): Use partial stick for walk. Record start, sustained movement, reversal and release separately. 建议
                yield return Strip("start", direction * .275f);
                yield return Strip("walk", direction * .275f);
                var walkEnd = mover.transform.position;
                yield return Strip("accelerate", direction);
                yield return Strip("run", direction);
                var runEnd = mover.transform.position;
                var wasFacing = mover.Facing;
                yield return Strip("turn", -direction);
                yield return Strip("reverse", -direction);
                var reversed = mover.Facing;
                yield return Strip("stop", Vector2.zero);
                var rest = mover.transform.position;
                yield return Strip("settle", Vector2.zero);
                Assert.That(Vector3.Distance(start, walkEnd), Is.GreaterThan(.12f));
                Assert.That(Vector3.Distance(walkEnd, runEnd), Is.GreaterThan(.55f));
                Assert.That(Vector3.Dot(wasFacing, reversed), Is.LessThan(-.65f));
                Assert.That(Vector3.Distance(rest, mover.transform.position), Is.LessThan(.01f));

                // 12-13 (QX-H, characters): Confirm the action path triggers the actual smiling material and the camera target. 建议
                mover.FaceTowards(cam.transform.position + cam.transform.right, true);
                Assert.IsTrue(mover.PlayAction("greet_01", 1f, 1.7f));
                yield return Strip("greet_look", Vector2.zero);
                Assert.That(life.LookWeight, Is.GreaterThan(.5f));
                Assert.That(Face(), Is.EqualTo("H01_hero_big_smile"));
                Assert.IsTrue(mover.PlayAction("cheer", .3f, 1.8f));
                yield return Strip("cheer", Vector2.zero);
                Assert.That(Face(), Is.EqualTo("H01_hero_big_smile"));
                Assert.IsTrue(mover.PlayAction("pick_up", .2f, 1.8f));
                yield return Strip("pick_up", Vector2.zero);
                for (int i = 0; i < 58; ++i) yield return null;
                mover.FaceTowards(cam.transform.position, true);
                // 12-13 (QX-H, characters): Let the prior smile expire. Exercise real material changes and the eyelid override. 建议
                Assert.IsTrue(blink, "主角没有挂载眨眼组件");
                foreach (var pose in new[] { "neutral", "smile", "aha", "blink" })
                {
                    blink.Hold = pose == "blink";
                    blink.enabled = blink.Hold;
                    if (pose == "smile") life.Smile();
                    if (pose == "aha") life.Surprise();
                    yield return Strip("face_" + pose, Vector2.zero);
                    string suffix = pose switch { "smile" => "_smile", "aha" => "_surprise", "blink" => "_eyes_closed", _ => "" };
                    Assert.That(Face(), Is.EqualTo("H01_hero_big" + suffix));
                    foreach (int zoom in new[] { 1, 2 })
                    {
                        recorder.Still(cam, Prefix(pose + "_" + zoom + "x"), zoom);
                        yield return null;
                        recorder.Save();
                    }
                }
                blink.Hold = shut; blink.enabled = blinking;
                // 12-13 (QX-H, characters): Use the live NPC panel. Exercise speaker selection, mutual gaze and release. 建议
                if (scene == "Town")
                {
                    Assert.IsTrue(ui);
                    // 12-13 (QX-H, characters): The innkeeper has no daily route. Use the real library prefab only for the missing sitter. 建议
                    var residents = Object.FindObjectsByType<NpcIdle>(FindObjectsSortMode.None);
                    foreach (string key in new[] { "granny", "ali", "lumi", "innkeeper" })
                    {
                        var npc = residents.FirstOrDefault(p => p.name.EndsWith("_" + key));
                        GameObject preview = null;
                        if (!npc)
                        {
                            Assert.That(key, Is.EqualTo("innkeeper"));
                            Assert.IsTrue(ModelLibrary.HasModel("npc_innkeeper"));
                            preview = new GameObject("QX-H innkeeper");
                            preview.transform.position = rest + Vector3.right;
                            ModelLibrary.Place("npc_innkeeper", preview.transform, preview.transform.position, 1.3f, true, 0);
                        }
                        var target = npc ? npc.transform : preview.transform;
                        try { yield return Portraits(target, key, recorder, Prefix("face_" + key)); }
                        finally { if (preview) Object.Destroy(preview); }
                    }
                    ui.enabled = true;
                    foreach (string key in new[] { "ali", "lumi" })
                    {
                        var person = Object.FindObjectsByType<NpcIdle>(FindObjectsSortMode.None).First(n => n.name.EndsWith("_" + key));
                        var pos = person.transform.position;
                        bool found = false;
                        for (int i = 0; i < 12; ++i)
                        {
                            var at = pos + Quaternion.Euler(0, i * 30, 0) * Vector3.back * 1.25f;
                            at.y = mover.transform.position.y;
                            if ((mover.map && !mover.map.FootFits(at)) || (SolidBody.PushOut(at, .25f, null) - at).sqrMagnitude > .0001f) continue;
                            mover.transform.position = at;
                            found = true; break;
                        }
                        Assert.IsTrue(found, key + " 旁边没有可站立的空位");
                        mover.FaceTowards(pos + Vector3.right * .45f, true);
                        var orbit = cam.GetComponent<OrbitCamera>();
                        if (orbit) orbit.Snap();
                        yield return Strip(key + "_look", Vector2.zero);
                        ui.OpenNpc(key);
                        try
                        {
                            for (int i = 0; i < 16; ++i) yield return null;
                            // 12-25 (Claude): the lens stands where the hero's back would be, so the hero has left the picture. The strip shows the one who talks.
                            yield return Strip(key + "_talk", Vector2.zero, person.transform);
                            Assert.IsTrue(person.Speaking);
                            Assert.That(life.LookWeight, Is.GreaterThan(.6f));
                            Assert.That(person.GetComponentInChildren<CharacterLife>().LookWeight, Is.GreaterThan(.6f));
                            // 12-13 (QX-H, characters): Sample the ceremony's actual relaxed key. Fail if Lumi returns to a wide A pose. 建议
                            if (key == "lumi")
                            {
                                var guest = person.GetComponentInChildren<Animator>();
                                var joints = guest.GetComponentsInChildren<Transform>();
                                // 12-22 (Claude): The clip's own pose. A frame later the hands of her speech lie on top of it.
                                guest.Play("Move", 0, .32f);
                                guest.Update(0);
                                foreach (var side in new[] { "Left_", "Right_" })
                                {
                                    var arm = joints.First(t => t.name == side + "UpperArm");
                                    var wrist = joints.First(t => t.name == side + "Hand");
                                    var d = person.transform.InverseTransformDirection(wrist.position - arm.position);
                                    float spread = Mathf.Asin(Mathf.Max(0, side == "Left_" ? -d.x : d.x) / d.magnitude) * Mathf.Rad2Deg;   // outwards only: she holds her hands before her
                                    Assert.That(spread, Is.LessThan(42), side + " 露米双臂张开过大");
                                }
                                // 12-13 (QX-H, characters): Frame Lumi herself, not the hero standing across from her.
                                yield return Strip("lumi_idle", Vector2.zero, person.transform);
                            }
                            recorder.Still(cam, Prefix(key + "_dialogue"));
                            yield return null;
                            recorder.Save();
                        }
                        finally { ui.Close(); }
                        for (int i = 0; i < 12; ++i) yield return null;
                        Assert.IsFalse(person.Speaking);
                    }
                }
            }
            finally
            {
                PlayerMover.Stick = Vector2.zero;
                // 12-13 (QX-H, characters): Restore eyelid state even on a failed capture.
                if (blink) { blink.Hold = shut; blink.enabled = blinking; }
                Object.Destroy(recorder);
                cam.fieldOfView = initialFov;
                anim.cullingMode = mode;
                if (ui) ui.enabled = input;
            }
        }
    }
}

// 12-22 (Claude): Per foot and frame: how high the heel and the ball are above the terrain, and whether the loaded ball slides.
[DefaultExecutionOrder(790)]
public sealed class SoleWatch : MonoBehaviour
{
    SoleProbe probe;
    Animator actor;
    System.Func<Vector3, float> under;
    readonly System.Collections.Generic.List<(float phase, SoleProbe.Foot foot, float heel, float ball)>[] rows = {
        new System.Collections.Generic.List<(float, SoleProbe.Foot, float, float)>(), new System.Collections.Generic.List<(float, SoleProbe.Foot, float, float)>() };

    public void Begin(Animator animator, System.Func<Vector3, float> ground)
    {
        if (actor != animator) probe = SoleProbe.On(animator.gameObject);
        actor = animator; under = ground;
        rows[0].Clear(); rows[1].Clear(); edges = 0;
        touch[0] = touch[1] = null;
        heading = animator.transform.eulerAngles.y;
    }
    public void Pause() { actor = null; }
    int edges;
    float heading;
    readonly float?[] touch = new float?[2];   // the lowest end of each sole above its own ground, furthest from zero so far

    void LateUpdate()
    {
        if (!actor) return;
        probe.Bake();
        float cycle = actor.GetCurrentAnimatorStateInfo(0).normalizedTime * 2;
        // Walking round a bend swivels the loaded boot: that is a turn, not a slip.
        float now = actor.transform.eulerAngles.y;
        bool turning = Mathf.Abs(Mathf.DeltaAngle(now, heading)) > .4f;
        heading = now;
        for (int s = 0; s < 2; s++)
        {
            var f = probe.Read(s);
            if (turning) { rows[s].Add((9, f, 1, 1)); continue; }
            float Gap(float low, Vector3 at) => low - under(at);
            float end = Mathf.Min(Gap(f.heel, f.heelAt), Gap(f.ball, f.ballAt));
            if (touch[s] == null || Mathf.Abs(end) > Mathf.Abs(touch[s].Value)) touch[s] = end;
            // A boot across the edge of a slab rests on the higher side: nothing to learn from its lower end.
            var line = f.ballAt - f.heelAt; line.y = 0;
            var side = Vector3.Cross(Vector3.up, line.normalized) * .05f;
            var spots = new[] { f.heelAt - .25f * line, f.heelAt, (f.heelAt + f.ballAt) * .5f, f.ballAt, f.ballAt + .5f * line, f.ballAt + side, f.ballAt - side, f.heelAt + side, f.heelAt - side }.Select(under).ToArray();
            if (spots.Max() - spots.Min() > .015f) { edges++; continue; }
            rows[s].Add((Mathf.Repeat(cycle + .5f * s + .5f, 1) - .5f, f, Gap(f.heel, f.heelAt), Gap(f.ball, f.ballAt)));
        }
    }

    public int judged;   // feet with enough frames to say something about

    // Logs one line per foot. Returns what is wrong, or nothing.
    public string End(string gait, float slip = .015f)
    {
        actor = null;
        string bad = "";
        if (gait == "slope")
        {
            string at = $"slope: left {touch[0] * 100:F1}, right {touch[1] * 100:F1} cm above the ground";
            Debug.Log("[Soles] " + at);
            return touch.All(t => t.HasValue && Mathf.Abs(t.Value) < .02f) ? bad : at + "\n";
        }
        bool rest = gait == "rest";
        judged = 0;
        for (int s = 0; s < 2; s++)
        {
            var row = rows[s].Where(r => r.phase < 9).ToList();
            if (row.Count < (rest ? 6 : 12))
            {
                string few = $"{gait} {(s == 0 ? "left" : "right")}: only {row.Count} frames on flat ground and straight ahead, no verdict";
                Debug.Log("[Soles] " + few);
                if (!gait.StartsWith("npc_")) bad += few + "\n";
                continue;
            }
            judged++;
            var down = row.Where(r => Mathf.Min(r.heel, r.ball) < .015f).ToArray();
            float heels = down.Length > 0 ? (float)down.Count(r => r.heel < .02f) / down.Length : 0;
            // the weight comes to stand right above the boot
            var under = rest ? row.ToArray() : row.Where(r => r.phase > -.08f && r.phase < .005f).ToArray();
            float heel = under.Length > 0 ? under.Max(r => r.heel) : 1, tilt = under.Length > 0 ? under.Max(r => Mathf.Abs(r.foot.Pitch(Vector3.up))) : 90;
            float low = row.Min(r => Mathf.Min(r.heel, r.ball)), slide = 0;
            Vector3? pin = null;
            foreach (var r in rows[s])
            {
                if (r.ball > .012f || r.heel > .03f) { pin = null; continue; }   // only while the whole sole is loaded
                var at = r.foot.ballAt; at.y = 0;
                pin ??= at;
                slide = Mathf.Max(slide, Vector3.Distance(at, pin.Value));
            }
            string line = $"{gait} {(s == 0 ? "left" : "right")}: on the ground {(float)down.Length / row.Count:P0}, heel down {heels:P0} of that; mid-stance heel {heel * 100:F1} cm, "
                + $"sole {tilt:F1} deg; lowest {low * 100:F1} cm, slide {slide * 100:F2} cm ({row.Count} frames, {edges} on an edge)";
            Debug.Log("[Soles] " + line);
            if (heels < (rest ? .99f : .4f) || heel > .025f || tilt > 9 || low < -.03f || slide > slip) bad += line + "\n";
        }
        return bad;
    }
}

// 12-22 (Claude): A contact sheet of final poses, taken after the IK, the springs and the pets' own passes.
[DefaultExecutionOrder(795)]
public sealed class LateSheet : MonoBehaviour
{
    readonly System.Collections.Generic.Queue<(Vector3 eye, Vector3 look)> due = new System.Collections.Generic.Queue<(Vector3, Vector3)>();
    Camera cam;
    RenderTexture target;
    Texture2D sheet;
    int tile, across, taken;

    public static LateSheet Make(int count, int across, int tile, float fieldOfView = 34)
    {
        var s = new GameObject("late sheet").AddComponent<LateSheet>();
        s.cam = s.gameObject.AddComponent<Camera>();
        s.cam.CopyFrom(Camera.main);
        s.cam.enabled = false; s.cam.fieldOfView = fieldOfView; s.cam.aspect = 1; s.cam.nearClipPlane = .05f;
        s.cam.targetTexture = s.target = new RenderTexture(tile, tile, 24) { antiAliasing = 4 };
        s.sheet = new Texture2D(across * tile, (count + across - 1) / across * tile, TextureFormat.RGB24, false);
        s.tile = tile; s.across = across;
        return s;
    }

    public void Shoot(Vector3 eye, Vector3 look) => due.Enqueue((eye, look));

    void LateUpdate()
    {
        while (due.Count > 0)
        {
            var (eye, look) = due.Dequeue();
            Now(taken++, eye, look);
        }
    }

    // Straight into one tile, for callers that run after everything else.
    public void Now(int place, Vector3 eye, Vector3 look)
    {
        transform.position = eye; transform.LookAt(look);
        cam.Render();
        var before = RenderTexture.active; RenderTexture.active = target;
        sheet.ReadPixels(new Rect(0, 0, tile, tile), place % across * tile, sheet.height - (place / across + 1) * tile);
        RenderTexture.active = before;
    }

    public void Save(string path)
    {
        sheet.Apply();
        File.WriteAllBytes(path, path.EndsWith(".jpg") ? sheet.EncodeToJPG(90) : sheet.EncodeToPNG());
        cam.targetTexture = null;
        Destroy(sheet); Destroy(target); Destroy(gameObject);
    }
}

// 12-13 (QX-H, characters): Capture on LateUpdate so a coroutine cannot photograph the previous frame's hair and gaze. 建议
[DefaultExecutionOrder(800)]
public sealed class QxhLateCapture : MonoBehaviour
{
    public CompanionActor Partner;
    public Vector3 Crown { get; private set; }
    public int Remaining { get; private set; }
    Camera cam;
    // 12-13 (QX-H, characters): A disabled test-only camera renders both angles of the same late pose independently of OrbitCamera. 建议
    Camera detail;
    Texture2D sheet, second;
    string file;
    int zoom;
    const int Tile = 400;
    const int CaptureLayer = 30;
    Transform subject, head;
    Vector3 localFront;
    SkinnedMeshRenderer skin;
    Vector3 front;
    float coverage;
    Mesh pose;
    readonly System.Collections.Generic.List<Vector3> points = new System.Collections.Generic.List<Vector3>();

    // 12-13 (QX-H, characters): Keep the original game-camera comparison stills separate from the two diagnostic sheets. 建议
    public void Still(Camera camera, string path, int magnification = 1)
    {
        cam = camera; file = path; zoom = magnification;
        Remaining = 1;
        sheet = new Texture2D(1600, 900, TextureFormat.RGB24, false);
    }

    // 12-13 (QX-H, characters): Resolve Head on Humanoid and Generic separately. A missing anchor must never fall back to the orbit. 建议
    public void Strips(Animator actor, Transform root, Vector3 facing, string path, bool face)
    {
        if (!detail)
        {
            detail = new GameObject("QX-H detail").AddComponent<Camera>();
            detail.enabled = false;
            detail.orthographic = true;
            detail.clearFlags = CameraClearFlags.SolidColor;
            detail.backgroundColor = new Color(.40f, .48f, .53f);
            detail.nearClipPlane = .02f;
            detail.farClipPlane = 4;
            detail.cullingMask = 1 << CaptureLayer;
            pose = new Mesh();
        }
        skin = actor.GetComponentsInChildren<SkinnedMeshRenderer>().First(s => s.name != "far" && s.sharedMesh);
        Assert.IsTrue(skin.enabled && !skin.forceRenderingOff, path);
        head = null;
        if (face)
        {
            head = actor.isHuman ? actor.GetBoneTransform(HumanBodyBones.Head)
                                 : actor.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "Head");
            Assert.IsTrue(head, path + " 没有 Head");
            // 12-13 (QX-H, characters): All five near skins face -Y in bind space. Follow the actual neck tilt through the matching bind pose. 建议
            int bone = System.Array.IndexOf(skin.bones, head);
            Assert.That(bone, Is.GreaterThanOrEqualTo(0), path);
            localFront = skin.sharedMesh.bindposes[bone].MultiplyVector(Vector3.down).normalized;
        }
        subject = root;
        front = Vector3.ProjectOnPlane(facing, Vector3.up).normalized;
        cam = detail; file = path; zoom = 1;
        // 12-14 (Claude, batch 14 merge): 1.8 m body frame; at 2 m the ~0.96 m hero's start crouch filled 47.8% (< 48%). 建议
        detail.orthographicSize = face ? .225f : .9f;
        coverage = 1;
        sheet = new Texture2D(Tile * 4, Tile * 2, TextureFormat.RGB24, false);
        second = new Texture2D(Tile * 4, Tile * 2, TextureFormat.RGB24, false);
        Remaining = 8;
    }

    // 12-13 (QX-H, characters): Fail on poor framing in either view, even when the animator and the texture switch both succeeded. 建议
    public void Save()
    {
        Assert.That(Remaining, Is.Zero, file);
        File.WriteAllBytes(file + ".png", sheet.EncodeToPNG());
        Destroy(sheet); sheet = null;
        if (!second) return;
        File.WriteAllBytes(file + "_threequarter.png", second.EncodeToPNG());
        Destroy(second); second = null;
        Debug.Log($"[QX-H] {Path.GetFileName(file)} 双机位最小可见高度 {coverage:P1}");
        Assert.That(coverage, Is.GreaterThanOrEqualTo(head ? .35f : .48f), file + " 画面主体过小或出框");
    }

    // 12-13 (QX-H, characters): Sample the deformed geometry around Head, not a constant world-space box or the renderer's animation bounds. 建议
    void Frame()
    {
        var aim = head ? head.position + Vector3.up * .095f : subject.position + Vector3.up * .75f;
        // 12-13 (QX-H, characters): Respect an animated glance without following the character's yaw in the full-body turn strip. 建议
        if (head)
        {
            var gaze = head.TransformDirection(localFront);
            if (Vector3.Dot(gaze, front) > .5f) front = gaze;
        }
        skin.BakeMesh(pose, true);
        pose.GetVertices(points);
        var world = Matrix4x4.TRS(skin.transform.position, skin.transform.rotation, Vector3.one);
        int kept = 0;
        for (int i = 0; i < points.Count; ++i)
        {
            var p = world.MultiplyPoint3x4(points[i]);
            if (head && (p - aim).sqrMagnitude > .275f * .275f) continue;
            points[kept++] = p;
        }
        if (kept < points.Count) points.RemoveRange(kept, points.Count - kept);
        View(aim, head ? 0 : 90, sheet);
        View(aim, 38, second);
    }

    // 12-13 (QX-H, characters): Project only visible vertices into the actual square target, after setting its aspect and view. 建议
    void View(Vector3 aim, float yaw, Texture2D destination)
    {
        var direction = Quaternion.AngleAxis(yaw, Vector3.up) * front;
        detail.transform.SetPositionAndRotation(aim + direction * 1.6f, Quaternion.LookRotation(-direction));
        var vp = detail.projectionMatrix * detail.worldToCameraMatrix;
        float lo = 1, hi = 0;
        foreach (var p in points)
        {
            var ndc = vp.MultiplyPoint3x4(p);
            if (Mathf.Abs(ndc.x) > 1 || Mathf.Abs(ndc.y) > 1 || Mathf.Abs(ndc.z) > 1) continue;
            float y = ndc.y * .5f + .5f;
            lo = Mathf.Min(lo, y);
            hi = Mathf.Max(hi, y);
        }
        coverage = Mathf.Min(coverage, hi - lo);
        int index = 8 - Remaining;
        Render(destination, index % 4 * Tile, (1 - index / 4) * Tile);
    }

    // 12-13 (QX-H, characters): Check the centre of the actual readback as well. A culled, solid-colour frame cannot pass on projection alone. 建议
    void Render(Texture2D dst, int x, int y)
    {
        cam.Render();
        RenderTexture.active = cam.targetTexture;
        dst.ReadPixels(new Rect(0, 0, cam.targetTexture.width, cam.targetTexture.height), x, y, false);
        if (!second) return;
        var center = dst.GetPixel(x + Tile / 2, y + Tile / 2);
        for (int j = Tile / 3; j < Tile * 2 / 3; j += 8)
        for (int i = Tile / 3; i < Tile * 2 / 3; i += 8)
            if (Mathf.Abs(dst.GetPixel(x+i,y+j).grayscale - center.grayscale) > .025f) return;
        coverage = 0;
    }

    // 12-13 (QX-H, characters): Isolate the near skin during the two synchronous renders only. Leave gameplay layers, target and FOV intact. 建议
    void LateUpdate()
    {
        if (Partner && Partner.Coat) Crown = Partner.Crown;
        if (Remaining == 0) return;
        var active = RenderTexture.active;
        var target = cam.targetTexture;
        float original = cam.fieldOfView, aspect = cam.aspect;
        var rt = RenderTexture.GetTemporary(second ? Tile : 1600, second ? Tile : 900, 24, RenderTextureFormat.ARGB32);
        int layer = second ? skin.gameObject.layer : 0;
        try
        {
            cam.targetTexture = rt;
            cam.aspect = (float)rt.width / rt.height;
            if (second)
            {
                skin.gameObject.layer = CaptureLayer;
                Frame();
            }
            else
            {
                if (zoom > 1) cam.fieldOfView = 2 * Mathf.Rad2Deg * Mathf.Atan(Mathf.Tan(.5f * original * Mathf.Deg2Rad) / zoom);
                Render(sheet, 0, 0);
            }
            --Remaining;
        }
        finally
        {
            if (second) skin.gameObject.layer = layer;
            RenderTexture.active = active;
            cam.targetTexture = target;
            cam.aspect = aspect;
            if (zoom > 1) cam.fieldOfView = original;
            RenderTexture.ReleaseTemporary(rt);
        }
    }

    // 12-13 (QX-H, characters): Release the diagnostic camera and scratch mesh even if a coroutine assertion interrupts the strip.
    void OnDestroy()
    {
        if (sheet) Destroy(sheet);
        if (second) Destroy(second);
        if (pose) Destroy(pose);
        if (detail) Destroy(detail.gameObject);
    }
}
