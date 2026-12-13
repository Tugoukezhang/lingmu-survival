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
            for (int k = 0; k <= 24; ++k)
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

    // 12-13 (QX-H, characters): Use the imported mesh's names, including an optional FBX channel prefix.
    static int Shape(Mesh mesh, string name)
    {
        for (int i = 0; i < mesh.blendShapeCount; ++i)
            if (mesh.GetBlendShapeName(i).EndsWith(name, System.StringComparison.Ordinal)) return i;
        return -1;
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
            var skin = mover.model.GetComponentsInChildren<SkinnedMeshRenderer>().FirstOrDefault(s => s.name != "far" && s.sharedMesh && s.sharedMesh.blendShapeCount > 0);
            Assert.IsTrue(skin, "H01 缺少导入后的表情，请检查 FBX 形变和大块 UV 重建");
            var smile = Shape(skin.sharedMesh, "QXSmile");
            var aha = Shape(skin.sharedMesh, "QXAha");
            Assert.That(smile, Is.GreaterThanOrEqualTo(0));
            Assert.That(aha, Is.GreaterThanOrEqualTo(0));
            Assert.That(skin.bones.Length, Is.LessThanOrEqualTo(75));
            Assert.That(anim.isHuman, Is.True);
            // 12-13 (QX-H, characters): Check the five actual secondary joints and the resident skin budgets. 建议
            var joints = anim.GetComponentsInChildren<Transform>(true);
            foreach (var joint in new[] { "QXHair", "QXTuft", "QXBrim", "QXHem", "QXStrap" })
                Assert.That(joints.Count(t => t.name == joint), Is.EqualTo(1), joint);
            foreach (var npc in Object.FindObjectsByType<NpcIdle>(FindObjectsSortMode.None))
            foreach (var resident in npc.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                Assert.That(resident.bones.Length, Is.LessThanOrEqualTo(75), npc.name);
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
                        worst = Mathf.Max(worst, recorder.Drift);
                        if (recorder.Samples > 0) windows++;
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

                // 12-13 (QX-H, characters): Trigger the head target through a real greeting. Keep shape proofs distinct from event wiring. 建议
                mover.FaceTowards(cam.transform.position + cam.transform.right, true);
                Assert.IsTrue(mover.PlayAction("greet_01", 1f, 1.7f));
                yield return Strip("greet_look", Vector2.zero);
                Assert.IsTrue(mover.PlayAction("cheer", .3f, 1.8f));
                yield return Strip("cheer", Vector2.zero);
                Assert.IsTrue(mover.PlayAction("pick_up", .2f, 1.8f));
                yield return Strip("pick_up", Vector2.zero);
                for (int i = 0; i < 58; ++i) yield return null;
                mover.FaceTowards(cam.transform.position, true);
                // 12-13 (QX-H, characters): Re-enable the game's real eyelid swap only for the closed-eye capture.
                Assert.IsTrue(blink, "主角没有挂载眨眼组件");
                foreach (var pose in new[] { "neutral", "smile", "aha", "blink" })
                {
                    blink.Hold = pose == "blink";
                    blink.enabled = blink.Hold;
                    recorder.Face(skin, smile, aha, pose);
                    yield return Strip("shape_" + pose, Vector2.zero);
                    foreach (int zoom in new[] { 1, 2 })
                    {
                        recorder.Request(cam, Prefix(pose + "_" + zoom + "x"), true, zoom);
                        yield return null;
                        recorder.Save();
                    }
                }
                blink.Hold = shut; blink.enabled = blinking;
                // 12-13 (QX-H, characters): Re-enable the real HUD prompt for a natural side glance toward Ali. 建议
                if (scene == "Town")
                {
                    recorder.ResetFace();
                    if (ui) ui.enabled = input;
                    var ali = GameSession.I.Area.MapSpots().First(p => p.kind == "npc" && p.key == "ali");
                    var at = ali.pos + Vector3.back * 1.2f;
                    Assert.IsTrue(!mover.map || mover.map.FootFits(at), "阿栗面前的检查点需要调整");
                    mover.transform.position = at;
                    mover.FaceTowards(ali.pos + Vector3.right * .85f, true);
                    var orbit = cam.GetComponent<OrbitCamera>();
                    if (orbit) orbit.Snap();
                    yield return Strip("ali_look", Vector2.zero);
                    for (int i = 0; i < 16; i++) yield return null;
                    yield return Strip("ali_greet", Vector2.zero);
                }
            }
            finally
            {
                PlayerMover.Stick = Vector2.zero;
                // 12-13 (QX-H, characters): Restore eyelid state even on a failed capture.
                if (blink) { blink.Hold = shut; blink.enabled = blinking; }
                recorder.ResetFace();
                Object.Destroy(recorder);
                cam.fieldOfView = initialFov;
                anim.cullingMode = mode;
                if (ui) ui.enabled = input;
            }
        }
        // 12-13 (QX-H, characters): No samples is inconclusive, not a zero-slip pass. 建议
        Assert.That(windows, Is.EqualTo(4), "家园和小镇走、跑均须录到连续支撑帧");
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
    SkinnedMeshRenderer skin;
    int smile, aha;
    string pose;

    // 12-13 (QX-H, characters): Estimate slip from the live post-IK ankles, never from displacement of the player root. 建议
    public int Samples { get; private set; }
    public float Drift { get; private set; }
    Animator track;
    readonly Vector3[] contact = new Vector3[2];
    readonly bool[] planted = new bool[2];

    public void Track(Animator animator)
    {
        track = animator;
        planted[0] = planted[1] = false;
        Samples = 0; Drift = 0;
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
            else { ++Samples; Drift = Mathf.Max(Drift, Vector3.Distance(point, contact[i])); }
        }
    }

    public void Face(SkinnedMeshRenderer target, int s, int a, string expression)
    {
        skin = target; smile = s; aha = a; pose = expression;
    }

    public void ResetFace()
    {
        if (!skin) return;
        skin.SetBlendShapeWeight(smile, 0);
        skin.SetBlendShapeWeight(aha, 0);
        skin = null;
    }

    // 12-13 (QX-H, characters): Keep full resolution stills and pack eight consecutive 16:9 frames into two rows. 建议
    public void Request(Camera camera, string path, bool still, int magnification = 1)
    {
        cam = camera; file = path + ".png"; zoom = magnification;
        width = still ? 1600 : 640; height = still ? 900 : 360;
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
        if (Remaining == 0) return;
        Measure();
        if (skin)
        {
            skin.SetBlendShapeWeight(smile, pose == "smile" ? 100 : 0);
            skin.SetBlendShapeWeight(aha, pose == "aha" ? 100 : 0);
        }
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
