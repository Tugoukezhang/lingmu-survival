// 12-13 (QX-G, ground/stone): Rebuild the same scenes twice, including the private farm materials and cached rock meshes. Editor output stays outside Assets.
#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Lingmu.Game;
using Lingmu.Player;
using Lingmu.Rules;
using Lingmu.World;
using NUnit.Framework;
using UnityEngine;
// 12-13 (QX-G, ground/stone): Read back an isolated mip probe without overriding the active camera's materials.
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

// 12-13 (QX-G, ground/stone): Fixed work on the shared review machine. No test assets, reflection, or writes to the player's save. 建议
[Timeout(900000)]
public class GroundStoneTests
{
    static string Output => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "art", "raw", "qxg_check"));
    string previousDir, saveDir;
    float oldDelta;
    Random.State oldRandom;
    readonly Dictionary<string, Matrix4x4> views = new();
    // 12-13 (QX-G, ground/stone): Retire only scenes opened by this fixture before restoring the real save path.
    Scene loaded;
    int paired;

    // 12-13 (QX-G, ground/stone): Run both takes on the same scaled clock. 建议
    [SetUp] public void Prepare()
    {
        oldRandom = Random.state; oldDelta = Time.captureDeltaTime;
        previousDir = GameSession.SaveDirOverride;
        saveDir = Path.Combine(Output, "save-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(saveDir);
        GameSession.SaveDirOverride = saveDir;
        GameSession.ForgetState();
        Time.captureDeltaTime = 1f / 30;
        views.Clear(); paired = 0;
    }

    // 12-13 (QX-G, ground/stone): Unload the test session first. Its pause/quit callbacks must never write a sample farm to the player's save.
    [UnityTearDown] public IEnumerator Restore()
    {
        try
        {
            if (loaded.IsValid() && loaded.isLoaded)
            {
                SceneManager.SetActiveScene(SceneManager.CreateScene("Ground review cleanup"));
                yield return SceneManager.UnloadSceneAsync(loaded);
            }
        }
        finally
        {
            IslandTerrain.ReferencePaint = false;
            Random.state = oldRandom; Time.captureDeltaTime = oldDelta;
            GameSession.ForgetState();
            GameSession.SaveDirOverride = previousDir;
            if (Directory.Exists(saveDir) && Path.GetDirectoryName(saveDir) == Output) Directory.Delete(saveDir, true);
        }
    }

    // 12-13 (QX-G, ground/stone): The adjacent wet/dry pair must come from normal game actions, not replacement materials. 建议
    IEnumerator Load(string scene)
    {
        Random.InitState(1213);
        var state = SaveRules.NewGameState(1, starter: "fox");
        if (scene == "HomeIsland")
        {
            var field = HomeIslandLayout.Generate().FarmRect;
            for (int i = 0; i < 2; i++)
            {
                string key = Farm.PlotKey(field.x + i, field.y);
                Assert.IsTrue(Farm.Till(state, key).ok);
                Assert.IsTrue(Farm.Plant(state, key, "item_seed_carrot").ok);
                if (i == 1) Assert.IsTrue(Farm.Water(state, key).ok);
            }
        }
        else if (scene == "Town") Assert.IsTrue(Travel.GoTown(state).ok);
        else
        {
            state.day = 3;
            Assert.IsTrue(Travel.Depart(state, "new").ok);
        }
        state.clock = 11 * 60;
        GameSession.UseState(state);
        SceneManager.LoadScene(scene);
        for (int i = 0; i < 8; i++) yield return null;
        // 12-13 (QX-G, ground/stone): Save the loaded handle for teardown, never the runner's initial scene.
        loaded = SceneManager.GetSceneByName(scene);
        Assert.IsTrue(loaded.isLoaded);
        var session = GameSession.I;
        Assert.AreSame(state, session.S);
        session.timeScale = 0;
        foreach (var wild in Object.FindObjectsByType<WildPet>(FindObjectsSortMode.None)) wild.cooldown = Time.time + 999;
    }

    // 12-13 (QX-G, ground/stone): Preserve the play lens. Restore active targets and release large buffers before the next take. 建议
    void Shot(Camera camera, string key)
    {
        const int width = 1600, height = 900;
        bool before = IslandTerrain.ReferencePaint;
        string path = Path.Combine(Output, key + (before ? "_before.png" : "_after.png"));
        var original = camera.targetTexture;
        var active = RenderTexture.active;
        var target = RenderTexture.GetTemporary(width, height, 24);
        var image = new Texture2D(width, height, TextureFormat.RGB24, false);
        try
        {
            camera.targetTexture = target;
            var pose = camera.projectionMatrix * camera.worldToCameraMatrix;
            if (before) views.Add(key, pose);
            else
            {
                Assert.IsTrue(views.TryGetValue(key, out var first), key);
                for (int i = 0; i < 16; i++) Assert.AreEqual(first[i], pose[i], .0001f, key);
            }
            camera.Render(); camera.Render();
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
            image.Apply(false);
            File.WriteAllBytes(path, image.EncodeToPNG());
            // 12-13 (QX-G, ground/stone): Count completed pairs only after both files were written.
            if (!before) paired++;
        }
        finally
        {
            RenderTexture.active = active; camera.targetTexture = original;
            RenderTexture.ReleaseTemporary(target); Object.DestroyImmediate(image);
        }
    }

    // 12-13 (QX-G, ground/stone): Normal orbit and a low close look at the same anchor. Pose just before Render, independent of LateUpdate. 建议
    // 12-13 (QX-G, ground/stone): Keep the normal orbit for small props and let just the close lens reach the stone feet. 建议
    void Pair(Camera cam, string key, Vector3 pivot, float yaw, float arm = 6.875f, float closeArm = 0)
    {
        var t = cam.transform;
        var pos = t.position; var rot = t.rotation;
        try
        {
            void Frame(string lens, float pitch, float distance, float up)
            {
                var aim = pivot + Vector3.up * up;
                var back = new Vector3(Mathf.Sin(yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch), -Mathf.Cos(yaw) * Mathf.Cos(pitch));
                t.SetPositionAndRotation(aim + back * distance, Quaternion.LookRotation(-back, Vector3.up));
                Shot(cam, key + "_" + lens);
            }
            Frame("play", .34f, arm, 52f / 48);
            // 12-13 (QX-G, ground/stone): Aim below the flame and above the waterline. Existing views retain both matrices. 建议
            Frame("close", .60f, closeArm > 0 ? closeArm : arm * .60f, closeArm > 0 ? .18f : .33f);
        }
        finally { t.SetPositionAndRotation(pos, rot); }
    }

    // 12-13 (QX-G, ground/stone): Capture the meadow row in isolation from the main path. Preserve all wild resource IDs. 建议
    static GameObject Row(IslandTerrain land, Vector3 centre)
    {
        var root = new GameObject("Ground review row");
        int k = -1;
        foreach (int seed in new[] { 6, 11, 3 })
        {
            var at = centre + Vector3.right * (1.38f * k++);
            at.y = land.SurfaceHeightAt(at.x, -at.z);
            var rock = StoneKit.Rock(root.transform, at, seed, .94f);
            var mesh = rock.transform.GetChild(0).GetComponent<MeshFilter>().sharedMesh;
            Assert.IsTrue(mesh.isReadable);
            Assert.AreEqual(mesh.vertexCount, mesh.colors32.Length);
            Assert.AreEqual(mesh.vertexCount, mesh.tangents.Length);
            if (!IslandTerrain.ReferencePaint)
            {
                var uv = mesh.uv; var indices = mesh.triangles;
                int body = indices.Length - 4 * 26 * 3;
                for (int t = 0; t < body; t += 3)
                {
                    var a = uv[indices[t]]; var b = uv[indices[t + 1]]; var c = uv[indices[t + 2]];
                    Assert.LessOrEqual(Mathf.Max(a.x, b.x, c.x) - Mathf.Min(a.x, b.x, c.x), .5001f);
                    Assert.That(a.y, Is.InRange(.1199f, .5401f));
                }
            }
        }
        return root;
    }

    // 12-13 (QX-G, ground/stone): Verify the original shot IDs, inspect roots separately and include the landing route. 建议
    [UnityTest] public IEnumerator GroundStonePairs()
    {
        foreach (bool before in new[] { true, false })
        {
            IslandTerrain.ReferencePaint = before;
            foreach (string scene in new[] { "HomeIsland", "Town", "Expedition" })
            {
                yield return Load(scene);
                var session = GameSession.I;
                var cam = Camera.main;
                var land = Object.FindAnyObjectByType<IslandTerrain>();
                var top = land.transform.Find("Top").GetComponent<MeshRenderer>().sharedMaterial;
                Assert.AreEqual("Lingmu/IslandTop", top.shader.name);
                Assert.IsTrue(top.shader.isSupported);
                Assert.AreEqual(!before, top.GetVector("_SurfaceDetail").x > 0);
                if (!before) Assert.AreEqual("QxgRelief", top.GetTexture("_ReliefMap").name);
                var orbit = cam.GetComponent<OrbitCamera>();
                if (orbit) orbit.enabled = false;
                var meadow = HomeIslandLayout.Generate().Meadow;
                var centre = HomeIslandLayout.TileToWorld(meadow.x, meadow.y);
                GameObject row = null;
                try
                {
                    if (scene == "HomeIsland") row = Row(land, centre);
                    foreach (int hour in new[] { 11, 21 })
                    {
                        string tag = hour == 11 ? "day" : "night";
                        session.S.clock = hour * 60; session.ApplyLight();
                        for (int i = 0; i < 6; i++) yield return null;
                        if (scene == "HomeIsland")
                        {
                            // 12-13 (QX-G, ground/stone): Include the upper turn past the cottage as well as the approach to the farm. 建议
                            Pair(cam, "cottage_path_" + tag, new Vector3(24.2f, 0, -14.45f), -.08f);
                            Pair(cam, "home_path_" + tag, new Vector3(26.2f, 0, -18.25f), .76f);
                            // 12-13 (QX-G, ground/stone): Look down the open east side of the plot, clear of the two canopies on its west approach. 建议
                            Pair(cam, "farm_edge_" + tag, new Vector3(29.5f, 0, -19.3f), .21f);
                            Pair(cam, "root_bed_" + tag, new Vector3(21.7f, 0, -14.95f), .98f);
                            Pair(cam, "stone_near_" + tag, centre, .16f, 4.5f);
                            Pair(cam, "stone_mid_" + tag, centre, .16f);
                            Pair(cam, "stone_far_" + tag, centre, .16f, 10.85f);
                            // 12-13 (QX-G, ground/stone): Inspect inward soot and outer ash without the woodpile blocking the front row. 建议
                            var fire = HomeIslandLayout.Generate().Campfire;
                            Pair(cam, "campfire_ring_" + tag, HomeIslandLayout.TileToWorld(fire.x, fire.y), .34f, closeArm: 2.15f);
                        }
                        else if (scene == "Town")
                            Pair(cam, "town_fountain_" + tag, new Vector3(TownArea.W * .5f, 0, -TownArea.H * .5f - .77f), .21f);
                        else
                        {
                            var at = ((ExpeditionArea)session.Area).Island.landing;
                            Pair(cam, "exp_landing_" + tag, HomeIslandLayout.TileToWorld(at.tx, at.ty), 3.1f);
                            // 12-13 (QX-G, ground/stone): Inspect submerged UVs only when the normal scatter actually places shore stones. 建议
                            var shore = GameObject.Find("Props")?.transform.Find("shore stones");
                            // 12-13 (QX-G, ground/stone): Keep the old grass view. Look back from the water to isolate the small chips and lichen. 建议
                            if (shore)
                            {
                                Pair(cam, "exp_shore_" + tag, shore.position, .36f);
                                Pair(cam, "exp_pebbles_" + tag, shore.position, -.22f, closeArm: 2.05f);
                            }
                        }
                        yield return null;
                    }
                }
                finally { if (row) Object.DestroyImmediate(row); }
            }
        }
        // 12-13 (QX-G, ground/stone): Ten fixed anchors plus two optional bank angles, each under both lenses and at both hours. 建议
        Assert.That(views.Count, Is.EqualTo(40).Or.EqualTo(48));
        Assert.AreEqual(views.Count, paired);
    }

    // 12-13 (QX-G, ground/stone): Use the actual battle camera and fitted rock stamps without firing a shot or changing any battle rules. 建议
    [UnityTest] public IEnumerator GaleGroundPairs()
    {
        foreach (bool before in new[] { true, false })
        {
            IslandTerrain.ReferencePaint = before;
            foreach (int hour in new[] { 11, 21 })
            {
                yield return Load("HomeIsland");
                var session = GameSession.I;
                session.S.clock = hour * 60; session.ApplyLight();
                // 12-13 (QX-G, ground/stone): The guardian skips the first-battle PlayerPrefs write. Observe its public phase, since the entrance runs on a different clock. 建议
                var guardian = Gale.BossPet(session.S.Pet(session.S.party[0]).level);
                Assert.IsTrue(session.StartBattle(new List<PetInstance> { guardian }, null, false));
                yield return null;
                var view = Object.FindAnyObjectByType<Lingmu.UI.GaleView>();
                Assert.IsNotNull(view);
                while (view.Phase == "intro") yield return null;
                Assert.AreEqual("aim", view.Phase);
                for (int i = 0; i < 6; i++) yield return null;
                var arena = Object.FindAnyObjectByType<GaleArena>();
                Assert.IsNotNull(arena);
                Assert.IsNotNull(arena.GetComponentInChildren<IslandTerrain>());
                Shot(Camera.main, hour == 11 ? "gale_day_play" : "gale_night_play");
            }
        }
        // 12-13 (QX-G, ground/stone): Check the game camera at each light setting. 建议
        Assert.AreEqual(2, paired);
    }

    // 12-13 (QX-G, ground/stone): Compile only an in-memory editor probe. Pull the UV maths from the production shader so the grass warp is included. 建议
    static Shader ProbeShader()
    {
        string src = File.ReadAllText(Path.Combine(Application.dataPath, "Shaders", "LingmuIslandTop.shader"));
        string Part(string start, string stop)
        {
            int first = src.IndexOf(start, System.StringComparison.Ordinal);
            int last = src.IndexOf(stop, first, System.StringComparison.Ordinal);
            return src.Substring(first, last - first);
        }
        string shader = @"Shader ""Hidden/QXG/ReadMip"" {
            // 12-13 (QX-G, ground/stone): Keep the editor ramp bound as a regular material texture.
            Properties { _Ramp (""Mip ramp"", 2D) = ""black"" {} }
            SubShader { Pass { Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include ""Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl""
            TEXTURE2D(_Ramp); SAMPLER(sampler_Ramp);
            float4x4 _Clip, _World;
            float _Mode, _Scale, _GroundZones, _DetailTile;
            // 12-13 (QX-G, ground/stone): The rotated grass warp in the shared UV snippet uses the live material's strength.
            float4 _SurfaceDetail;
            struct V { float4 clipPos : SV_POSITION; float3 positionWS : TEXCOORD0; float2 uv : TEXCOORD1; };
            V vert(float4 p : POSITION, float2 uv : TEXCOORD0)
            {
                V o; o.clipPos = mul(_Clip,p); o.positionWS = mul(_World,p).xyz; o.uv = uv; return o;
            }
            " + Part("half Hash21(", "half HeightMask(") + @"
            half4 frag(V i) : SV_Target
            {
            " + Part("float2 wxz =", "// 3-7:") + Part("float2 washUV =", "half pigment =")
              + Part("float2 brushUV =", "half stroke =") + Part("float2 reliefUV =", "half4 relief =") + @"
                float2 uv = _Mode == 0 ? i.uv : _Mode == 1 ? wxz : _Mode == 2 ? lawnUV :
                    _Mode == 3 ? meadowUV : _Mode == 4 ? brushUV : reliefUV;
                half code = SAMPLE_TEXTURE2D(_Ramp, sampler_Ramp, uv * _Scale).r;
                return half4(code,0,0,1);
            }
            ENDHLSL
            } } }";
        return UnityEditor.ShaderUtil.CreateShaderAsset(shader);
    }

    // 12-13 (QX-G, ground/stone): Magnify only the clip window, keeping the exact pixels/metre of the requested screen at the foot point. Read one mip-coded swatch at a time. 建议
    static void Measure(Material probe, StreamWriter log, MeshFilter surface, Vector3 at, string slot,
        int mode, float scale, string label, string sampler = null)
    {
        var mat = surface.GetComponent<MeshRenderer>().sharedMaterial;
        var tex = (Texture2D)mat.GetTexture(slot);
        var settings = mat.GetTexture(sampler ?? slot);
        const int size = 17;
        var ramp = new Texture2D(tex.width, tex.height, TextureFormat.R8, true, true)
        {
            wrapModeU = settings.wrapModeU, wrapModeV = settings.wrapModeV,
            filterMode = settings.filterMode, mipMapBias = settings.mipMapBias, anisoLevel = settings.anisoLevel
        };
        var target = RenderTexture.GetTemporary(size, size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        var pixels = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
        var active = RenderTexture.active;
        try
        {
            for (int mip = 0; mip < ramp.mipmapCount; mip++)
            {
                var level = new byte[Mathf.Max(1, tex.width >> mip) * Mathf.Max(1, tex.height >> mip)];
                System.Array.Fill(level, (byte)(mip * 16));
                ramp.SetPixelData(level, mip);
            }
            ramp.Apply(false, true);
            probe.SetTexture("_Ramp", ramp);
            probe.SetFloat("_Mode", mode); probe.SetFloat("_Scale", scale);
            probe.SetFloat("_GroundZones", mat.HasProperty("_GroundZones") ? mat.GetFloat("_GroundZones") : 0);
            // 12-13 (QX-G, ground/stone): Mirror the production phase without requiring this property on stones.
            probe.SetVector("_SurfaceDetail", mat.HasProperty("_SurfaceDetail") ? mat.GetVector("_SurfaceDetail") : Vector4.zero);
            probe.SetFloat("_DetailTile", mat.HasProperty("_DetailTile") ? mat.GetFloat("_DetailTile") : 1);
            probe.SetMatrix("_World", surface.transform.localToWorldMatrix);
            var orbit = Camera.main.GetComponent<OrbitCamera>();
            // 12-13 (QX-G, ground/stone): OrbitCamera yaw points from focus to eye. Match its signed direction, including nonzero scene yaw. 建议
            var rot = Quaternion.Euler(orbit.pitch * Mathf.Rad2Deg, -orbit.yaw * Mathf.Rad2Deg, 0);
            var eye = at + Vector3.up * orbit.lookHeight - rot * Vector3.forward * orbit.distance;
            var view = Matrix4x4.Scale(new Vector3(1, 1, -1)) * Matrix4x4.TRS(eye, rot, Vector3.one).inverse;
            foreach (var (width, height) in new[] { (1600, 900), (2400, 1080) })
            {
                var projection = Matrix4x4.Perspective(Camera.main.fieldOfView, (float)width / height, .1f, 100);
                var vp = GL.GetGPUProjectionMatrix(projection, true) * view;
                var centre = vp.MultiplyPoint(at);
                var window = Matrix4x4.Scale(new Vector3((float)width / size, (float)height / size, 1)) *
                    Matrix4x4.Translate(new Vector3(-centre.x, -centre.y, 0));
                probe.SetMatrix("_Clip", window * vp * surface.transform.localToWorldMatrix);
                using (var cmd = new CommandBuffer())
                {
                    cmd.SetRenderTarget(target); cmd.ClearRenderTarget(true, true, Color.clear);
                    cmd.DrawMesh(surface.sharedMesh, Matrix4x4.identity, probe, 0, 0);
                    Graphics.ExecuteCommandBuffer(cmd);
                }
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, size, size), 0, 0, false);
                var levels = new List<byte>();
                foreach (var pixel in pixels.GetPixels32()) if (pixel.a > 0) levels.Add(pixel.r);
                Assert.IsNotEmpty(levels, label);
                levels.Sort();
                Assert.LessOrEqual(levels[levels.Count - 1], (ramp.mipmapCount - 1) * 16 + 1, label);
                // 12-13 (QX-G, ground/stone): Keep fractional mip values independent of the review machine's locale. 建议
                log.WriteLine(System.FormattableString.Invariant($"{label},{width},{height},{settings.anisoLevel},{settings.mipMapBias},{levels[0]/16f},{levels[levels.Count/2]/16f},{levels[levels.Count-1]/16f}"));
            }
        }
        finally
        {
            RenderTexture.active = active;
            RenderTexture.ReleaseTemporary(target);
            Object.DestroyImmediate(pixels); Object.DestroyImmediate(ramp);
        }
    }

    // 12-13 (QX-G, ground/stone): Separate sampler measurements from the beauty captures and label the active GPU. No mobile claims from an editor run. 建议
    [UnityTest] public IEnumerator GroundMipReadback()
    {
        IslandTerrain.ReferencePaint = false;
        var shader = ProbeShader();
        Assert.IsTrue(shader && shader.isSupported && !UnityEditor.ShaderUtil.ShaderHasError(shader));
        var probe = new Material(shader);
        try
        {
            using var log = new StreamWriter(Path.Combine(Output, "mip_editor.csv"));
            log.WriteLine($"# {SystemInfo.graphicsDeviceName}, {SystemInfo.graphicsDeviceType}, {QualitySettings.anisotropicFiltering}");
            log.WriteLine("layer,width,height,aniso,bias,min,median,max");
            foreach (string scene in new[] { "HomeIsland", "Town", "Expedition" })
            {
                yield return Load(scene);
                var land = Object.FindAnyObjectByType<IslandTerrain>();
                var top = land.transform.Find("Top").GetComponent<MeshFilter>();
                var mat = top.GetComponent<MeshRenderer>().sharedMaterial;
                var scales = mat.GetVector("_TileScales");
                if (scene == "HomeIsland")
                {
                    var p = new Vector3(26, 0, -18);
                    Measure(probe, log, top, p, "_BaseMap", 0, 1, "base");
                    Measure(probe, log, top, p, "_SplatMap", 0, 1, "splat");
                    Measure(probe, log, top, p, "_GrassMap", 2, scales.x, "lawn");
                    // 12-13 (QX-G, ground/stone): Compare biased colour to unbiased normals. Match the actual shared sampler, not just source texture settings. 建议
                    Measure(probe, log, top, p, "_GrassNormal", 2, scales.x, "lawn_normal");
                    Measure(probe, log, top, p, "_MeadowMap", 3, scales.y, "meadow", "_GrassMap");
                    Measure(probe, log, top, p, "_DetailMap", 4, 1, "ticks", "_GrassNormal");
                    Measure(probe, log, top, p, "_ReliefMap", 5, 1, "relief");
                    Measure(probe, log, top, p, "_PathMap", 1, scales.z, "path", "_GrassMap");
                    Measure(probe, log, top, new Vector3(30, 0, -20), "_SlotGMap", 1, scales.w, "farm");
                    // 12-13 (QX-G, ground/stone): The farm inherits a larger normal than its colour. Probe a normal path flag and the cut sill separately. 建议
                    Measure(probe, log, top, new Vector3(30, 0, -20), "_SlotGNormal", 1, scales.w, "farm_normal", "_GrassNormal");
                    var flags = land.transform.Find("Stepping stones").GetComponent<MeshFilter>();
                    var first = flags.transform.TransformPoint(flags.sharedMesh.vertices[0]);
                    Measure(probe, log, flags, first, "_BaseMap", 0, 1, "flag");
                    Measure(probe, log, flags, new Vector3(29.52f, .025f, -18.79f), "_BaseMap", 0, 1, "sill");
                    var body = land.transform.Find("rock/piece").GetComponent<MeshFilter>();
                    Measure(probe, log, body, body.GetComponent<Renderer>().bounds.center, "_BaseMap", 0, 1, "rock6");
                }
                // 12-13 (QX-G, ground/stone): Separate the outer paving, the normal and the wash on the analytic ring. 建议
                else if (scene == "Town")
                {
                    var p = new Vector3(17, 0, -13.4f);
                    Measure(probe, log, top, p, "_SlotGMap", 1, scales.w, "plaza");
                    Measure(probe, log, top, p, "_SlotGNormal", 1, scales.w, "plaza_normal", "_GrassNormal");
                    Measure(probe, log, top, new Vector3(17, 0, -12.4f), "_BaseMap", 0, 1, "course_wash");
                }
                else
                {
                    // 12-13 (QX-G, ground/stone): Inspect the sloping bank at the first real clump where available. Label a flat fallback honestly. 建议
                    var at = ((ExpeditionArea)GameSession.I.Area).Island.landing;
                    var shore = GameObject.Find("Props")?.transform.Find("shore stones");
                    var p = shore ? shore.position : HomeIslandLayout.TileToWorld(at.tx, at.ty);
                    Measure(probe, log, top, p, "_SandMap", 1, mat.GetFloat("_SandTile"), shore ? "sand_bank" : "sand_flat", "_GrassMap");
                }
            }
        }
        finally { Object.DestroyImmediate(probe); Object.DestroyImmediate(shader); }
    }
}
#endif
