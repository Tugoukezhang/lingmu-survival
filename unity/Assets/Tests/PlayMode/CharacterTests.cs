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
            recorder.Request(cam, Path.Combine(Root, "Expedition_rare_gain"), false);
            for (int i = 0; i < 8; ++i) yield return null;
            recorder.Save();
            Assert.AreEqual("H01_hero_big_surprise", skin.sharedMaterial.GetTexture("_BaseMap").name);
        }
        finally { blink.enabled = blinking; Object.Destroy(recorder); }
    }

    // 12-13 (QX-H, characters): Keep both scenes' evidence even when the planted ankle exceeds one centimetre. 建议
    [UnityTest, Explicit("QX-H full-resolution character captures and foot-contact checks")]
    public IEnumerator HomeAndTown()
    {
        float worst = 0;
        int windows = 0;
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
                IEnumerator Strip(string id, Vector2 push)
                {
                    PlayerMover.Stick = push;
                    // 12-13 (QX-H, characters): Let Update consume the new input before LateUpdate captures frame one.
                    yield return null;
                    recorder.Track(id == "walk" || id == "run" ? anim : null);
                    recorder.Request(cam, Prefix(id), false);
                    for (int i = 0; i < 8; i++) yield return null;
                    Assert.That(recorder.Remaining, Is.Zero, id);
                    recorder.Save();
                    if (id == "walk" || id == "run")
                    {
                        // 12-13 (QX-H, characters): Catch a missing layer IK pass even when the clip's flat keys look planted. 建议
                        Assert.That(life.LastGroundedFrame, Is.GreaterThanOrEqualTo(Time.frameCount - 1), "Move 没收到 OnAnimatorIK");
                        // 12-13 (QX-H, characters): Keep measuring after the eighth picture through a full same-foot cycle. 建议
                        for (int i = 0; i < (id == "walk" ? 39 : 17); i++) yield return null;
                        worst = Mathf.Max(worst, recorder.Drift);
                        if (recorder.Samples > 0 && recorder.BothFeet) windows++;
                        Debug.Log($"[QX-H] {scene} {id} 接触采样 {recorder.Samples}，踝部最大水平偏移 {recorder.Drift * 100:F2} cm");
                    }
                }
                // 12-13 (QX-H, characters): Use partial stick for walk. Record start, sustained movement, reversal and release separately. 建议
                var start = mover.transform.position;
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

                // 12-13 (QX-H, characters): Measure the actual ankles after the Humanoid solver on the home slope. 建议
                if (scene == "HomeIsland")
                {
                    var island = Slope(mover, cam);
                    for (int i = 0; i < 16; ++i) yield return null;
                    yield return Strip("slope_ik", Vector2.zero);
                    Assert.That(life.LastGroundedFrame, Is.GreaterThanOrEqualTo(Time.frameCount - 1));
                    float FootError(HumanBodyBones bone, float bottom)
                    {
                        var ankle = anim.GetBoneTransform(bone).position;
                        return ankle.y - bottom - island.FootHeightAt(ankle.x, -ankle.z);
                    }
                    float left = FootError(HumanBodyBones.LeftFoot, anim.leftFeetBottomHeight);
                    float right = FootError(HumanBodyBones.RightFoot, anim.rightFeetBottomHeight);
                    Debug.Log($"[QX-H] 家园坡面 {mover.transform.position} 足底差 {left * 100:F2} / {right * 100:F2} cm");
                    Assert.That(Mathf.Max(Mathf.Abs(left), Mathf.Abs(right)), Is.LessThanOrEqualTo(.01f));
                    mover.transform.position = rest;
                    var orbit = cam.GetComponent<OrbitCamera>();
                    if (orbit) orbit.Snap();
                }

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
                        recorder.Request(cam, Prefix(pose + "_" + zoom + "x"), true, zoom);
                        yield return null;
                        recorder.Save();
                    }
                }
                blink.Hold = shut; blink.enabled = blinking;
                // 12-13 (QX-H, characters): Use the live NPC panel. Exercise speaker selection, mutual gaze and release. 建议
                if (scene == "Town")
                {
                    Assert.IsTrue(ui);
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
                            yield return Strip(key + "_talk", Vector2.zero);
                            Assert.IsTrue(person.Speaking);
                            Assert.That(life.LookWeight, Is.GreaterThan(.6f));
                            Assert.That(person.GetComponentInChildren<CharacterLife>().LookWeight, Is.GreaterThan(.6f));
                            // 12-13 (QX-H, characters): Sample the ceremony's actual relaxed key. Fail if Lumi returns to a wide A pose. 建议
                            if (key == "lumi")
                            {
                                var guest = person.GetComponentInChildren<Animator>();
                                var joints = guest.GetComponentsInChildren<Transform>();
                                guest.Play("Move", 0, .32f);
                                yield return Strip("lumi_idle", Vector2.zero);
                                foreach (var side in new[] { "Left_", "Right_" })
                                {
                                    var arm = joints.First(t => t.name == side + "UpperArm");
                                    var wrist = joints.First(t => t.name == side + "Hand");
                                    var d = person.transform.InverseTransformDirection(wrist.position - arm.position);
                                    float spread = Mathf.Atan2(Mathf.Abs(d.x), -d.y) * Mathf.Rad2Deg;
                                    Assert.That(spread, Is.LessThan(42), side + " 露米双臂张开过大");
                                }
                            }
                            recorder.Request(cam, Prefix(key + "_dialogue"), true);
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
        // 12-13 (QX-H, characters): No samples is inconclusive, not a zero-slip pass. 建议
        Assert.That(windows, Is.EqualTo(4), "家园和小镇走、跑均须录到两脚各自连续的支撑帧");
        Assert.That(worst, Is.LessThanOrEqualTo(.01f), "支撑期踝部水平位移超过 1 cm");
    }
}

// 12-13 (QX-H, characters): Capture on LateUpdate so a coroutine cannot photograph the previous frame's hair and gaze. 建议
[DefaultExecutionOrder(800)]
public sealed class QxhLateCapture : MonoBehaviour
{
    public int Remaining { get; private set; }
    Camera cam;
    Texture2D sheet;
    string file;
    int width, height, zoom;

    // 12-13 (QX-H, characters): Estimate slip from the live post-IK ankles, never from displacement of the player root. 建议
    public int Samples { get; private set; }
    public float Drift { get; private set; }
    int support;
    public bool BothFeet => support == 3;
    Animator track;
    readonly Vector3[] contact = new Vector3[2];
    readonly bool[] planted = new bool[2];

    public void Track(Animator animator)
    {
        track = animator;
        planted[0] = planted[1] = false;
        Samples = support = 0; Drift = 0;
    }

    // 12-13 (QX-H, characters): Inner interval of the flat keys in the two strides of each clip. 建议
    void Measure()
    {
        if (!track) return;
        var state = track.GetCurrentAnimatorStateInfo(0);
        if (state.shortNameHash != Animator.StringToHash("Move") || track.IsInTransition(0))
        { planted[0] = planted[1] = false; return; }
        float run = Mathf.Clamp01(track.GetFloat("Speed") - 1);
        for (int i = 0; i < 2; i++)
        {
            float phase = Mathf.Repeat(state.normalizedTime * 2 + .5f * i + .25f, 1) - .25f;
            if (phase < Mathf.Lerp(-.14f, -.065f, run) || phase > Mathf.Lerp(.31f, .12f, run))
            { planted[i] = false; continue; }
            var foot = track.GetBoneTransform(i == 0 ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
            var point = foot.position; point.y = 0;
            if (!planted[i]) { planted[i] = true; contact[i] = point; }
            else { support |= 1 << i; ++Samples; Drift = Mathf.Max(Drift, Vector3.Distance(point, contact[i])); }
        }
    }

    // 12-13 (QX-H, characters): Keep full resolution stills and pack eight consecutive 16:9 frames into two rows. 建议
    public void Request(Camera camera, string path, bool still, int magnification = 1)
    {
        cam = camera; file = path + ".png"; zoom = magnification;
        width = still ? 1600 : 400; height = still ? 900 : 225;
        Remaining = still ? 1 : 8;
        sheet = new Texture2D(still ? width : 4 * width, still ? height : 2 * height, TextureFormat.RGB24, false);
    }

    public void Save()
    {
        Assert.That(Remaining, Is.Zero);
        File.WriteAllBytes(file, sheet.EncodeToPNG());
        Destroy(sheet); sheet = null;
    }

    // 12-13 (QX-H, characters): A local FOV adjustment doubles image scale without moving the player or overriding the orbit. 建议
    void LateUpdate()
    {
        Measure();
        if (Remaining == 0) return;
        var active = RenderTexture.active;
        var target = cam.targetTexture;
        float original = cam.fieldOfView, aspect = cam.aspect;
        var rt = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
        try
        {
            cam.targetTexture = rt;
            cam.aspect = 16f / 9;
            if (zoom > 1) cam.fieldOfView = 2 * Mathf.Rad2Deg * Mathf.Atan(Mathf.Tan(.5f * original * Mathf.Deg2Rad) / zoom);
            cam.Render();
            RenderTexture.active = rt;
            int index = sheet.width == width ? 0 : 8 - Remaining;
            sheet.ReadPixels(new Rect(0, 0, width, height), index % 4 * width, sheet.height - (1 + index / 4) * height, false);
            --Remaining;
        }
        finally
        {
            RenderTexture.active = active;
            cam.targetTexture = target;
            cam.aspect = aspect;
            cam.fieldOfView = original;
            RenderTexture.ReleaseTemporary(rt);
        }
    }

    void OnDestroy() { if (sheet) Destroy(sheet); }
}
