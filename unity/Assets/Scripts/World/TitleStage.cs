// 2026-12-23 (Claude, owner: "主界面暖云和主界面动画以及主界面图噪点实在太多了"): the title and the choice of a companion, in the round.
// Both were large paintings; their brush grain, doubled by the texture compression, was the noise. Now the game's own airship sails over
// the game's own sea of clouds with the traveller on its deck, and the three companions to choose from sit on a cloud each. Only sky and
// what flies in it is built in this scene, so the game also starts without raising a whole island first (LingmuScenes.BuildTitle).
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Lingmu.World
{
    [DefaultExecutionOrder(60)]                                       // before the Backdrop turns its cards to the lens
    public sealed class TitleStage : MonoBehaviour
    {
        public Light sun;
        public static TitleStage I { get; private set; }

        const float Fov = 34, Far = 8.5f, SeatDepth = 3.16f;
        const int Isles = 4;
        static readonly Vector3 Lane = new(0, 3.1f, 0);                // where the ship rides
        // The lens looks at the ship from ahead of its left side: the bow points at the name of the game.
        static readonly Quaternion View = Quaternion.LookRotation(new Vector3(-.60f, -.045f, -.80f));

        sealed class Seat
        {
            public string id; public Transform root, holder; public Animator an; public Vector2 port; public float up, near, hopAt = -9; public Vector3 at; public int school; public ElementSigns signs;
        }
        // `span`: it wraps round this many metres to either side, 0 = it only sways in its place
        sealed class Drift { public Transform t; public Vector3 at; public float speed, bob, span; }

        Camera cam;
        Transform ship, hero, mate;
        Animator heroAn, mateAn; CharacterLife heroLife;
        readonly List<Seat> seats = new List<Seat>();
        readonly List<Drift> drifts = new List<Drift>();
        Material white, soft;
        string view = "title", picked;
        float t0, turned = -9, waveAt = 3.2f;

        void Awake() => I = this;
        void OnDestroy()
        {
            if (I == this) I = null;
            if (white) Destroy(white); if (soft) Destroy(soft);
        }

        void Start()
        {
            cam = Camera.main; t0 = Time.time;
            cam.fieldOfView = Fov; cam.nearClipPlane = .12f; cam.farClipPlane = 600;
            foreach (var name in new[] { "_LingmuWetness", "_LingmuLamplight" }) Shader.SetGlobalFloat(name, 0);
            foreach (var name in new[] { "_LingmuNightTone", "_LingmuCastTone" }) Shader.SetGlobalVector(name, Vector4.zero);
            // The game's own finish of the picture (GameSession.Awake).
            var grade = gameObject.AddComponent<Volume>(); grade.isGlobal = true; grade.priority = 1;
            var ink = grade.profile.Add<ColorAdjustments>(); ink.saturation.Override(16); ink.contrast.Override(6); ink.postExposure.Override(.07f);
            if (RenderSettings.skybox)
            {
                var sky = new Material(RenderSettings.skybox) { hideFlags = HideFlags.DontSave };
                if (RenderSettings.fog && sky.HasProperty("_FogHorizon")) sky.SetFloat("_FogHorizon", 1);
                Morning(sky); RenderSettings.skybox = sky;
            }
            if (!sun) sun = RenderSettings.sun;
            if (sun)
            {
                // Morning from the upper left, on the side the lens sees: faces and the bag are lit, the shadows fall away from us.
                var from = Vector3.up * .60f - View * Vector3.forward * .62f - View * Vector3.right * .52f;
                sun.transform.rotation = Quaternion.LookRotation(-from.normalized);
                sun.color = new Color(1, .945f, .84f); sun.intensity = 1.75f; sun.shadowStrength = .55f;
            }
            // the fill of a clear day (GameSession.OutdoorKeys)
            RenderSettings.ambientMode = AmbientMode.Trilight; RenderSettings.ambientSkyColor = new Color(.60f, .69f, .82f); RenderSettings.ambientEquatorColor = new Color(.58f, .61f, .66f); RenderSettings.ambientGroundColor = new Color(.46f, .44f, .44f);
            Shader.SetGlobalVector("_LingmuLightShape", new Vector4(1, 0, 0, 0));
            white = SoftCloud.Paint(SoftCloud.White, SoftCloud.Shade, 3000, 0); soft = SoftCloud.Paint(new Color(1.17f, 1.13f, 1.08f), new Color(.68f, .83f, 1.02f), 2950, .25f);      // the far ones melt into the sky

            var berth = new GameObject("lane").transform; berth.SetParent(transform, false);
            ship = HarbourKit.Ship(transform, "airship", berth).transform;
            ship.SetPositionAndRotation(Lane, Quaternion.identity);
            foreach (var blade in ship.GetComponentsInChildren<Propeller>()) blade.speed = 620;
            hero = Person(ModelLibrary.HasModel("hero") ? "hero" : null, new Vector3(.27f, .345f, .13f), 1.35f, 62, out heroAn);
            var dice = new System.Random(5); float R(float a, float b) => Mathf.Lerp(a, b, (float)dice.NextDouble());
            // The sea of clouds in rows, x and y in metres beside and below the lens: a tower behind the ship and one behind the name, two rows of heaps, a row
            // of banks, and the last just this side of the keel. Each row drifts at its own pace, which is what makes it deep.
            void Float(Transform t, float x, float y, float depth, float speed, float span) => drifts.Add(new Drift { t = t, at = new Vector3(x, y, depth), speed = speed, bob = R(0, 6), span = span });
            Float(SoftCloud.Heap(transform, Vector3.zero, 17, soft, 0, .98f), 8.2f, -7.4f, 42, 0, 0); Float(SoftCloud.Heap(transform, Vector3.zero, 19, soft, 6, .92f), -14.5f, -8.0f, 47, 0, 0);
            for (int i = 0; i < 7; i++) Float(SoftCloud.Heap(transform, Vector3.zero, R(12.5f, 16), soft, 1 + 3 * i, R(.62f, .82f)), (i - 3) * 9 + R(-1.4f, 1.4f), -7.2f + R(-.5f, .5f), 34 + R(-2, 2), .10f, 31.5f);
            for (int i = 0; i < 6; i++) Float(SoftCloud.Heap(transform, Vector3.zero, R(7.4f, 9.6f), soft, 2 + 5 * i, R(.66f, .86f)), (i - 2.5f) * 6.4f + R(-1, 1), -5.9f + R(-.4f, .4f), 22 + R(-1.5f, 1.5f), .19f, 19.2f);
            for (int i = 0; i < 5; i++) Float(SoftCloud.Bank(transform, Vector3.zero, R(7.2f, 8.8f), white, i, R(1.25f, 1.6f)), (i - 2) * 5.4f + R(-.6f, .6f), -4.55f + R(-.2f, .2f), 14 + R(-1, 1), .30f, 13.5f);
            for (int i = 0; i < 4; i++) Float(SoftCloud.Bank(transform, Vector3.zero, R(4.6f, 5.8f), white, 1 + i, R(1.0f, 1.3f)), (i - 1.5f) * 4.1f + R(-.4f, .4f), -2.62f + R(-.12f, .06f), 6.5f + R(-.2f, .2f), .42f, 8.2f);
            // small green isles far down the lane
            for (int i = 0; i < Isles && KitMesh.Has("islet_0"); i++)
            {
                var root = new GameObject("isle").transform; root.SetParent(transform, false);
                var land = KitMesh.Place("islet_" + i % 2, root, Vector3.zero, i * 97, 1).transform; float across = land.GetComponent<MeshFilter>().sharedMesh.bounds.size.x, size = R(5.2f, 8.4f);
                land.localScale = Vector3.one * (size / Mathf.Max(.1f, across));
                for (int k = 0; k < 2 + i % 2; k++)
                    ModelLibrary.Place(k == 1 ? "pine" : "tree", root, new Vector3((k - .7f) * size * .22f, .02f, R(-.08f, .10f) * size), size * R(.40f, .56f), true, R(0, 360));
                SoftCloud.Heap(root, new Vector3(0, -.62f * size, -.55f * size), size * 1.5f, soft, 3 + i, .62f);
                float depth = Far + 17 + 6 * i; Float(root, (i % 2 == 0 ? -.86f + .10f * i : .88f - .06f * i) * .3057f * depth * 1.9f, R(-1.2f, 1.6f) - 1.1f, depth, 0, 0);
            }
            Place(0);
        }

        Transform Person(string key, Vector3 deck, float size, float turn, out Animator an)
        {
            an = null; if (key == null) return null;
            // 0 looks down +z, 90 along the bow, 37 straight into the lens
            var g = ModelLibrary.Place(key, ship, ship.TransformPoint(deck), size, true, turn);
            an = g.GetComponentInChildren<Animator>(); if (an) { an.cullingMode = AnimatorCullingMode.AlwaysAnimate; heroLife = CharacterLife.Bind(an, g.transform, null, null); if (an.HasState(0, Animator.StringToHash("alive"))) an.Play("alive", 0, 0); }
            var shade = g.GetComponent<ContactShadow>(); if (shade) shade.Remove();
            return g.transform;
        }

        // Whoever travels along: the lead pet of the save, or the one that has just been chosen.
        public void Mate(string key, float body)
        {
            if (mate) Destroy(mate.gameObject); mate = null; mateAn = null;
            if (!ship || key == null || !ModelLibrary.HasModel(key)) return;
            var g = ModelLibrary.PlacePet(key, ship, ship.TransformPoint(new Vector3(.70f, .345f, .05f)), body, 44);
            mateAn = g.GetComponentInChildren<Animator>(); if (mateAn) mateAn.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var shade = g.GetComponent<ContactShadow>(); if (shade) shade.Remove();
            mate = g.transform;
        }

        // ---------------------------------------------------------------- the choice
        // `port`: where on the screen the paws stand, 0..1. `room`: how high a card is, as a share of the screen; the tall ones stand a little further back.
        float room = 1;
        public void Choose(IReadOnlyList<string> ids, IReadOnlyList<int> schools, IReadOnlyList<Vector2> port, string chosen, float room = 1)
        {
            if (!cam) return;
            view = "choose"; this.room = room;
            for (int i = 0; i < ids.Count; i++)
            {
                if (seats.Count <= i)
                {
                    var s = new Seat { id = ids[i], school = schools[i] }; s.root = new GameObject("seat " + ids[i]).transform; s.root.SetParent(transform, false);
                    SoftCloud.Cushion(s.root, 1.02f, 7 + i, white);
                    s.holder = new GameObject("pet").transform; s.holder.SetParent(s.root, false);
                    var pet = ModelLibrary.PlacePet("pet_" + ids[i], s.holder, s.holder.position + Vector3.down * .012f, PetClips.Body(ids[i], false), 180);
                    var shade = pet.GetComponent<ContactShadow>(); if (shade) shade.Remove();
                    s.an = pet.GetComponentInChildren<Animator>(); if (s.an) s.an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    s.signs = ElementSigns.On(s.root, s.school, PetClips.Height(ids[i], false)); s.signs.Every = 1.1f;
                    seats.Add(s);
                }
                seats[i].port = port[i];
            }
            if (chosen != picked && chosen != null)
            {
                var s = seats.Find(x => x.id == chosen);
                if (s != null) { s.hopAt = Time.time; if (s.an) PetClips.Play(s.an, "happy"); }
                turned = Time.time;
            }
            picked = chosen;
            foreach (var x in seats) if (x.signs) x.signs.Every = x.id == chosen ? .34f : chosen == null ? .9f : 1.6f;
            Place(Time.time - t0);
            if (chosen != null && turned == Time.time) Greet(seats.Find(x => x.id == chosen));
        }
        public void Title() { view = "title"; picked = null; if (cam) Place(Time.time - t0); }

        // the pet on the screen, pixels (the layout check of the choice)
        // by the skin as it is drawn: the boxes of skinned meshes are wide enough for every clip
        public Rect OnScreen(string id)
        {
            var s = seats.Find(x => x.id == id); if (s == null || !cam) return default;
            Vector2 lo = Vector2.one * 1e9f, hi = -lo; var shape = new Mesh();
            foreach (var r in s.holder.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (r.name == "far" || !r.enabled || !r.sharedMesh) continue;
                r.BakeMesh(shape, true); var m = r.transform.localToWorldMatrix;
                foreach (var v in shape.vertices) { Vector2 p = cam.WorldToScreenPoint(m.MultiplyPoint3x4(v)); lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p); }
            }
            Destroy(shape);
            return lo.x > hi.x ? default : Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
        }

        // 12-24 (Claude): the impacts of the battle, shrunk, looked like bits of paper stuck to the sky. Now flames, drops or leaves fly out round the chosen one. 建议
        void Greet(Seat s) { if (s?.signs) s.signs.Burst(14); }

        void Update()
        {
            if (!cam) return;
            Place(Time.time - t0);
            // a wave of the hand now and then
            if (view != "title" || !heroLife) return;
            float t = Time.time - t0 - waveAt; if (t > 2.5f) waveAt += 13.5f;
            heroLife.StoryLook(t is > -.4f and < 2.7f ? cam.transform.position : null, false);
            if (t is > 0 and < 2.5f) heroLife.Perform(HandAct.Wave); else if (t is > -8 and < -2.2f) heroLife.Perform(HandAct.Straps);
        }

        // A clear morning: blue above, a breath of peach along the horizon, light below. 建议
        static void Morning(Material sky)
        {
            Color C(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
            foreach (var (name, rgb) in new[] { ("_Zenith", 0x3B95D9), ("_MidSky", 0x92D1F0), ("_Horizon", 0xF4E9DA), ("_Below", 0xDCEBF6), ("_Warm", 0xFFDDB0) }) if (sky.HasProperty(name)) sky.SetColor(name, C(rgb));
            RenderSettings.fogColor = C(0xDDECF7);
        }

        static float Ease(float u) { u = Mathf.Clamp01(u); return 1 - (1 - u) * (1 - u) * (1 - u); }

        void Place(float t)
        {
            float half = Mathf.Tan(Fov * .5f * Mathf.Deg2Rad), aspect = cam.aspect;
            // the ship: rides the swell, leans into it a little
            ship.SetPositionAndRotation(Lane + Vector3.up * (.075f * Mathf.Sin(t * .82f)) + Vector3.right * (.10f * Mathf.Sin(t * .31f)),
                Quaternion.Euler(1.6f * Mathf.Sin(t * .57f + 1), 2.2f * Mathf.Sin(t * .23f), 1.3f * Mathf.Sin(t * .82f - .9f)));

            // the lens: a slow push in at the start, then it breathes
            float push = Ease(t / 3.6f);
            var turn = Quaternion.Euler(0, 2.1f * Mathf.Sin(t * .17f), 0) * View; float dist = Far * Mathf.Lerp(1.16f, 1, push);
            var target = Lane + Vector3.up * 1.66f;                                                        // the middle of ship and bag
            float side = -Mathf.Lerp(.31f, .35f, Mathf.InverseLerp(1.5f, 2.2f, aspect)) * half * Far * aspect;     // it stands right of the centre
            var eye = target - turn * Vector3.forward * dist + turn * Vector3.right * side + turn * Vector3.up * (.02f * half * Far);
            if (view == "choose") eye += View * Vector3.right * 46 + Vector3.up * .5f;                       // out over open sky, same light, same horizon
            cam.transform.SetPositionAndRotation(eye, turn);

            foreach (var d in drifts)
            {
                // they pass from the bow to the stern: on the screen from the left to the right
                float x = d.span > 0 ? Mathf.Repeat(d.at.x + d.span + t * d.speed, 2 * d.span) - d.span : d.at.x + .012f * d.at.z * Mathf.Sin(t * .11f + d.bob);
                d.t.position = eye + View * new Vector3(x, 0, d.at.z) + Vector3.up * (d.at.y + .004f * d.at.z * Mathf.Sin(t * .5f + d.bob));
                d.t.rotation = Quaternion.LookRotation(View * Vector3.forward);
            }

            for (int i = 0; i < seats.Count; i++)
            {
                var s = seats[i]; bool on = view == "choose"; if (s.root.gameObject.activeSelf != on) s.root.gameObject.SetActive(on); if (!on) continue;
                s.near = Mathf.MoveTowards(s.near, picked == s.id ? 1 : 0, Time.deltaTime * 3.4f); float k = Mathf.SmoothStep(0, 1, s.near);
                float depth = Mathf.Max((SeatDepth - .13f * k) * Mathf.Max(1, 1.7778f / aspect), PetClips.Height(s.id, false) / (2 * half * .92f * Mathf.Max(.1f, room))); var p = new Vector3((s.port.x * 2 - 1) * half * depth * aspect, (s.port.y * 2 - 1) * half * depth, depth);
                s.root.position = eye + turn * p + Vector3.up * (.012f * Mathf.Sin(t * 1.1f + i * 2.1f));
                s.root.rotation = Quaternion.Euler(0, turn.eulerAngles.y + (s.port.x - .5f) * -26, 0);
            }
        }
    }
}
