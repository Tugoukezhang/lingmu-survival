// 2026-12-23 (Claude, owner: "我们的宠物战斗太后置了，所以能否开局选完宠物就体验下？"): the first minutes of a new game.
//
// The traveller and the chosen companion are on their way to the new home by airship. The lighthouse of the misty forest is dark, mist has caught a
// small wolf, and the companion asks to be let go: the player pulls and lets go for the first time (GaleView, BattleState.practice), the shell of mist
// breaks, the wolf calms down and floats home on a cloud. Then the island lies below and the ship berths.
//
// Everything is the game's own: the island that is already loaded, its ship (AirshipMooring), its caption layer (GameUI.Ending), its battle. Only a
// new game from the title has Flags.opening, so an old save or a test starts at home as before. 跳过 leaves each part at once and nothing is lost.
using System;
using System.Collections;
using System.Collections.Generic;
using Lingmu.Player;
using Lingmu.Rules;
using Lingmu.UI;
using Lingmu.World;
using UnityEngine;

namespace Lingmu.Game
{
    public sealed class OpeningFlight : MonoBehaviour
    {
        public static OpeningFlight I { get; private set; }
        public string Act { get; private set; } = "wait";                 // wait, flight, battle, home: for the tests and the pictures
        public float Shown { get; private set; }                          // seconds of story shown so far

        const float Fov = 34, Pace = 1.1f;
        // places on the deck are the ship's own coordinates (HarbourKit), the rest is metres from its keel: x to the bow, z out to sea
        static readonly Vector3 HeroDeck = new(.27f, .345f, .13f), PetDeck = new(.55f, .345f, .0f), TinDeck = new(.80f, .395f, .0f), MistAt = new(5.4f, .25f, 2.3f);
        const float TinReach = .112f, Morning = 7.6f;                     // from the tin's middle to its hinge; the hour whose light is borrowed: a clear morning
        // Story: Antigravity, shortened. 建议
        static readonly string[] Before = { "清早的风软软的，云海望不到边。", "远处的雾林灯塔暗着，灰紫的雾正漫过来。", "雾里缩着一只冰蓝小狼，它迷路了。", "{pet}回头望着你：让我去！" };
        static readonly string[] After = { "小狼抖抖毛，乘着云回雾林去了。", "云开了，小浮岛就在脚下，屋顶冒着烟。", "飞艇轻轻停在岛边。到家了。" };

        GameSession session; GameUI ui; Camera eye; OrbitCamera orbit; AirshipMooring ship; PlayerMover mover; LeadPetFollower lead; Propeller blades;
        Transform root, fleet, heap, pup, tower, tin, tinLid; Quaternion lidRest; Vector3 lidHinge;
        Animator heroAn, petAn, pupAn; Material white, mist; ToonFlip flips;
        readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
        readonly List<(Transform t, Vector3 at, float bob)> puffs = new List<(Transform, Vector3, float)>();
        readonly List<(Transform t, Transform parent, Vector3 pos, Quaternion rot, Vector3 scale, Behaviour mind)> crew = new List<(Transform, Transform, Vector3, Quaternion, Vector3, Behaviour)>();
        Vector3 rest, bow, outward, course; Quaternion level;
        float flown, idle, wasFov, wasNear; bool skip, holding, orbitWas;

        void Awake() => I = this;

        IEnumerator Start()
        {
            session = GetComponent<GameSession>(); session.Clock.Pause("opening"); holding = true;
            for (int i = 0; i < 120 && !(ui = FindAnyObjectByType<GameUI>()); i++) yield return null;
            yield return null;                                             // the interface builds itself in its own first frame
            eye = Camera.main; ship = FindAnyObjectByType<AirshipMooring>(); lead = GetComponent<LeadPetFollower>();
            mover = session.player ? session.player.GetComponent<PlayerMover>() : null;
            if (!ui || !ui.isActiveAndEnabled || !eye || !ship || !mover || !mover.model || !lead || !lead.Actor) { Finish(); yield break; }
            session.LightHour = Morning; session.ApplyLight(); Build();

            Act = "flight"; ui.BeginEnding(() => skip = true);
            string pet = PetMath.DisplayName(session.S.Pet(session.S.party[0]));
            // 1: the deck from ahead, a slow push in
            yield return Shot(Before[0], 3.4f, new Vector3(6.4f, 1.65f, -7.2f), new Vector3(.20f, 1.62f, 0), new Vector3(4.2f, 1.35f, -4.7f), new Vector3(.40f, 1.30f, 0), t => Hero(HandAct.Straps));
            // 2: from astern: the ship on the left, the dark tower on the right, the mist between them
            yield return Shot(Before[1], 3.5f, new Vector3(-6.0f, 3.0f, -8.0f), new Vector3(5.4f, 1.15f, 2.0f), new Vector3(-5.0f, 2.7f, -6.9f), new Vector3(6.1f, 1.05f, 2.7f),
                t => Hero(t is > .7f and < 2.9f ? HandAct.Point : HandAct.Rest, tower.position + Vector3.up * 3.4f, CharacterLife.Reaction.Surprise));
            // 3: the wolf in its heap of mist
            yield return Shot(Before[2], 3.2f, new Vector3(2.4f, 1.15f, .70f), MistAt + Vector3.up * .34f, new Vector3(3.45f, .82f, 1.25f), MistAt + Vector3.up * .27f);
            // 4: past the traveller's shoulder: the companion looks back from the bow, then hops into the tin before it
            yield return Shot(Before[3].Replace("{pet}", pet), 3.0f, new Vector3(-.55f, 2.05f, -2.15f), new Vector3(.62f, 1.02f, .08f), new Vector3(-.38f, 1.90f, -1.92f), new Vector3(.70f, .92f, .05f), Dive);

            // the ride
            bool fight = false;
            yield return Cover(() => { ui.CloseEnding(); Aboard(false); fight = session.StartPractice(PetMath.CreateStarter("pup", 2, "opening-pup")); });
            Act = "battle"; skip = false;
            while (fight && (session.Battle != null || session.ResultOpen)) yield return null;
            bool left = !fight || session.PracticeLeft;
            // the arena is gone in this very frame: the clouds cover it at once
            Act = "home";
            if (!left)
            {
                TravelIris.Blink(() => { }, 0);
                Aboard(true); Clear(); ui.BeginEnding(() => skip = true);
                yield return Shot(After[0], 3.3f, new Vector3(2.3f, 1.05f, .10f), MistAt + new Vector3(-.5f, .06f, -.2f), new Vector3(2.0f, 1.15f, -.30f), MistAt + new Vector3(1.6f, 1.05f, 1.5f), Farewell);
                if (pup) heap.gameObject.SetActive(false);
                course = -bow * 34 + outward * 7 + Vector3.up * 9.5f; flown = 0;
                yield return Shot(After[1], 3.6f, new Vector3(-6.4f, 3.3f, 3.4f), new Vector3(7, -1.6f, -7.5f), new Vector3(-6.0f, 2.9f, 3.0f), new Vector3(7, -1.9f, -6.5f),
                    t => { course += (bow * 4.2f + Vector3.down * 1.1f) * Step; Hero(t is > .9f and < 3.0f ? HandAct.Cheer : HandAct.Rest, rest, CharacterLife.Reaction.Smile); });
                yield return Shot(After[2], 3.8f, new Vector3(5.6f, 1.5f, 6.6f), new Vector3(.2f, 1.2f, 0), new Vector3(4.9f, 1.4f, 5.7f), new Vector3(.2f, 1.2f, 0), Berth, still: true);
            }
            yield return Cover(Finish);
        }

        static float Step => Mathf.Min(Time.deltaTime, .05f);

        // What the traveller does and sees (World/Acting.cs).
        CharacterLife heroLife;
        void Hero(HandAct act, Vector3? sight = null, CharacterLife.Reaction mood = CharacterLife.Reaction.Neutral)
        {
            if (!heroLife) return;
            heroLife.StoryLook(sight, false, 0, sight.HasValue ? mood : CharacterLife.Reaction.Neutral); heroLife.Perform(act, sight);
        }

        // One picture: the lens glides from one place to the other in the frame of the ship (x to the bow, z out to sea), the words below.
        IEnumerator Shot(string words, float seconds, Vector3 from, Vector3 aimFrom, Vector3 to, Vector3 aimTo, Action<float> each = null, bool still = false)
        {
            if (skip) yield break;
            ui.EndingCaption(words);
            for (float t = 0; t < seconds && !skip && ui && ui.isActiveAndEnabled; t += Step)
            {
                each?.Invoke(t); Fly();
                float u = Mathf.SmoothStep(0, 1, t / seconds);
                Vector3 W(Vector3 p) => still ? rest + level * p : fleet.TransformPoint(p);
                var at = W(Vector3.Lerp(from, to, u));
                eye.transform.SetPositionAndRotation(at, Quaternion.LookRotation(W(Vector3.Lerp(aimFrom, aimTo, u)) - at));
                flips.Draw(eye, Time.time); Shown += Step;
                yield return null;
            }
        }

        // Clouds close, `inside` runs unseen, clouds open.
        IEnumerator Cover(Action inside)
        {
            bool done = false; TravelIris.Blink(() => { inside(); done = true; });
            while (!done) { if (fleet && Act == "flight") Fly(); yield return null; }
        }

        void Build()
        {
            rest = ship.transform.position; level = Quaternion.Euler(0, ship.transform.eulerAngles.y, 0); bow = level * Vector3.right; outward = level * Vector3.forward;
            root = new GameObject("opening flight").transform; root.SetParent(session.Area.transform, false);
            fleet = new GameObject("fleet").transform; fleet.SetParent(root, false); fleet.rotation = level;
            course = outward * 46 + Vector3.up * 7 - bow * 18;
            flips = new ToonFlip(root); white = SoftCloud.Paint(SoftCloud.White, SoftCloud.Shade); mist = SoftCloud.Paint(SoftCloud.MistWhite, SoftCloud.MistShade); owned.Add(white); owned.Add(mist);
            orbit = eye.GetComponent<OrbitCamera>(); orbitWas = orbit && orbit.enabled; if (orbit) orbit.enabled = false;
            wasFov = eye.fieldOfView; wasNear = eye.nearClipPlane; eye.fieldOfView = Fov; eye.nearClipPlane = .12f;

            Aboard(true); ship.CastOff(); blades = ship.GetComponentInChildren<Propeller>(); if (blades) { idle = blades.speed; blades.speed = 720; }
            Fly();

            // the wolf
            var dice = new System.Random(11); float R(float a, float b) => Mathf.Lerp(a, b, (float)dice.NextDouble());
            heap = new GameObject("heap of mist").transform; heap.SetParent(fleet, false); heap.localPosition = MistAt;
            heap.rotation = Quaternion.LookRotation(Flat(heap.position - fleet.TransformPoint(new Vector3(2.9f, 0, .95f))));      // -z to the lens: how the cards of a cloud are stacked
            SoftCloud.Cushion(heap, 1.7f, 3, mist);
            if (ModelLibrary.HasModel("pet_pup"))
            {
                pup = new GameObject("lost wolf").transform; pup.SetParent(heap, false); pup.localPosition = Vector3.down * .03f; pup.rotation = Quaternion.identity;      // a model is placed in world directions
                var g = ModelLibrary.PlacePet("pet_pup", pup, pup.position, PetClips.Body("pup", false), 0);
                pup.rotation = Quaternion.LookRotation(Flat(fleet.TransformPoint(new Vector3(2.7f, 0, .9f)) - heap.position));
                pupAn = g.GetComponentInChildren<Animator>(); if (pupAn) { pupAn.cullingMode = AnimatorCullingMode.AlwaysAnimate; PetClips.Play(pupAn, "idle_shy"); }
                var shade = g.GetComponent<ContactShadow>(); if (shade) shade.Remove();
            }
            // it is half hidden: heaps behind it, seen from the ship, a low bank before each shoulder and a thin veil across the paws
            Hang(SoftCloud.Heap(heap, new Vector3(-.55f, -.60f, 1.10f), 3.3f, mist, 1)); Hang(SoftCloud.Heap(heap, new Vector3(1.05f, -.64f, .85f), 2.6f, mist, 6));
            Hang(SoftCloud.Puff(heap, new Vector3(-.98f, .16f, .42f), .92f, mist, 0)); Hang(SoftCloud.Puff(heap, new Vector3(1.00f, .08f, .36f), .80f, mist, 5)); Hang(SoftCloud.Puff(heap, new Vector3(-.80f, -.16f, -.36f), .56f, mist, 3));
            Hang(SoftCloud.Bank(heap, new Vector3(-.66f, -.46f, -.52f), 2.2f, mist, 0, 1.2f)); Hang(SoftCloud.Bank(heap, new Vector3(.84f, -.50f, -.58f), 2.0f, mist, 3, 1.2f));
            var veil = SoftCloud.Bank(heap, new Vector3(.05f, -.26f, -.30f), 1.5f, mist, 1, 1.0f); veil.localScale = new Vector3(1.5f, 1.5f, .42f); Hang(veil);

            // the dark lighthouse on its own shore, as in the first sail
            tower = new GameObject("dark lighthouse").transform; tower.SetParent(root, false);
            tower.position = fleet.TransformPoint(new Vector3(22.5f, -1.5f, 7.6f));
            var look = tower.position - fleet.TransformPoint(new Vector3(-3.7f, 1.4f, -2.1f)); look.y = 0; var bearing = Quaternion.LookRotation(look);
            var bank = Resources.Load<GameObject>("NorthBank/NorthBank"); if (bank) Instantiate(bank, tower).transform.localPosition = Vector3.back * LighthouseView.BankInset;
            LighthouseView.Place(tower, false); tower.rotation = bearing * Quaternion.Euler(0, 16, 0);
            for (int i = 0; i < 13; i++)
            {
                // the mist that rolls along that shore: heaps behind and beside the tower, banks before the cliff
                bool back = i < 5; float x = (back ? i - 2 : i - 8.5f) * (back ? 3.9f : 2.5f) + R(-.6f, .6f), depth = back ? R(1.5f, 4.5f) : R(-8.5f, -3), wide = back ? R(6.4f, 8.6f) : R(4.2f, 6.4f);
                var p = root.InverseTransformPoint(tower.position + bearing * new Vector3(x, back ? R(-3.0f, -2.2f) : -3.6f - .06f * Mathf.Abs(depth) + R(-.5f, .4f), depth));
                Hang(back ? SoftCloud.Heap(root, p, wide, mist, i * 3 + 1, R(.62f, .85f)) : SoftCloud.Bank(root, p, wide, mist, i, R(1.4f, 1.9f)));
            }

            // a cloud tin on the deck, open
            var pet = session.S.Pet(session.S.party[0]); var kind = pet == null ? null : Resources.Load<GameObject>("Tins/tin_" + pet.species);
            if (kind)
            {
                tin = new GameObject("tin").transform; tin.SetParent(ship.transform, false); tin.localPosition = TinDeck;
                var model = Instantiate(kind, tin, false).transform; var paint = GaleTin.Paint(pet.species + (pet.evolved ? "_evolved" : ""), owned);
                foreach (var r in model.GetComponentsInChildren<MeshRenderer>()) { r.sharedMaterial = paint; if (r.name == "Lid") tinLid = r.transform; if (r.name == "Paws") r.gameObject.SetActive(false); }
                if (tinLid)
                {
                    var back = tin.InverseTransformPoint(tinLid.position); back.y = 0;
                    model.localRotation = Quaternion.FromToRotation(back.normalized, new Vector3(-.55f, 0, .83f).normalized) * model.localRotation;
                    model.localScale *= TinReach / Mathf.Max(.01f, back.magnitude);
                    lidRest = tinLid.localRotation; lidHinge = Quaternion.Inverse(tinLid.parent.rotation) * tin.rotation * Vector3.Cross(Vector3.up, new Vector3(-.55f, 0, .83f)).normalized;
                    Lid(1);
                }
            }
        }

        void Lid(float open) { if (tinLid) tinLid.localRotation = Quaternion.AngleAxis(-78 * open, lidHinge) * lidRest; }

        void Hang(Transform cloud) => puffs.Add((cloud, cloud.localPosition, puffs.Count * 1.7f));

        void Fly()
        {
            flown += Step; float t = flown;
            var at = course + bow * (Pace * t);
            ship.Steer(at + Vector3.up * (.05f * Mathf.Sin(t * .8f)), Quaternion.Euler(1.3f * Mathf.Sin(t * .6f), 0, 1.5f * Mathf.Sin(t * .8f - .8f)));
            fleet.position = rest + at;
            foreach (var (p, from, bob) in puffs) if (p) p.localPosition = from + new Vector3(.10f * Mathf.Sin(t * .5f + bob), .07f * Mathf.Sin(t * .7f + bob * 2), 0);
        }

        // The pet turns to its friend, waits for a nod, and hops into the tin; the lid falls shut.
        float dived = -1;
        void Dive(float t)
        {
            if (lead.Actor && petAn == null) petAn = lead.Actor.GetComponentInChildren<Animator>();
            var p = lead.Actor.transform;
            if (dived < 0)
            {
                dived = 0; Turn(p, new Vector3(-1, 0, -.62f)); if (petAn) PetClips.Play(petAn, "idle_bold");
            }
            Hero(t < .55f ? HandAct.Rest : t < 1.75f ? HandAct.Fist : HandAct.Rest, t < 2.35f ? p.position + Vector3.up * .3f : heap.position, CharacterLife.Reaction.Smile);
            float u = Mathf.InverseLerp(1.72f, 2.32f, t);
            if (u <= 0 || !tin) return;
            if (dived < 1) { dived = 1; Turn(p, TinDeck - PetDeck); GameAudio.Play("send", .8f); }
            var a = ship.transform.TransformPoint(PetDeck); var b = ship.transform.TransformPoint(TinDeck + Vector3.up * .20f);
            p.position = Vector3.Lerp(a, b, u) + Vector3.up * (.42f * Mathf.Sin(u * Mathf.PI)); float small = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.70f, 1, u)); p.localScale = petScale * Mathf.Max(.001f, small);
            float shut = Mathf.InverseLerp(2.32f, 2.49f, t); Lid(1 - Mathf.SmoothStep(0, 1, shut));
            float squash = u < 1 ? 0 : Mathf.Exp(-(t - 2.32f) * 7) * Mathf.Cos((t - 2.32f) * 26); tin.localScale = new Vector3(1 + .16f * squash, 1 - .22f * squash, 1 + .16f * squash);
            if (shut > 0 && dived < 2)
            {
                dived = 2; GameAudio.Play("gale_tap", .8f); float now = Time.time;
                for (int i = 0; i < 5; i++) { float g = .5f + i * 1.25f; flips.Play(Flip.Glint, FlipInk.Glow, tin.position + eye.transform.rotation * new Vector3(Mathf.Cos(g), Mathf.Sin(g) + .4f, -.2f) * .24f, .13f, .6f, now, .03f * i, i * 60, drift: bow * Pace, drag: 0); }
            }
        }
        Vector3 petScale = Vector3.one;

        void Turn(Transform t, Vector3 way)
        {
            way = ship.transform.TransformDirection(way); way.y = 0; if (way.sqrMagnitude > 1e-4f) t.rotation = Quaternion.LookRotation(way);
        }

        // Only their pictures go aboard. The player's own place, which a save reads, stays by the cottage.
        void Aboard(bool on)
        {
            if (!on)
            {
                for (int i = crew.Count - 1; i >= 0; i--)
                {
                    var c = crew[i]; if (!c.t) continue;
                    c.t.SetParent(c.parent, false); c.t.localPosition = c.pos; c.t.localRotation = c.rot; c.t.localScale = c.scale; if (c.mind) c.mind.enabled = true;
                }
                crew.Clear(); if (lead) lead.enabled = true; if (heroLife) heroLife.StoryLook(null, false); if (heroAn) heroAn.Play("Move", 0, 0); return;
            }
            if (crew.Count > 0 || !mover || !mover.model || !lead || !lead.Actor) return;
            void Board(Transform t, Behaviour mind, Vector3 deck)
            {
                crew.Add((t, t.parent, t.localPosition, t.localRotation, t.localScale, mind && mind.enabled ? mind : null)); if (mind) mind.enabled = false;
                t.SetParent(ship.transform, true); t.position = ship.transform.TransformPoint(deck);
            }
            Board(mover.model, mover, HeroDeck); lead.enabled = false; Board(lead.Actor.transform, lead.Actor, PetDeck); petScale = lead.Actor.transform.localScale;
            heroAn = mover.model.GetComponentInChildren<Animator>(); petAn = lead.Actor.GetComponentInChildren<Animator>(); heroLife = mover.model.GetComponentInChildren<CharacterLife>();
            foreach (var an in new[] { heroAn, petAn }) if (an) { an.cullingMode = AnimatorCullingMode.AlwaysAnimate; an.SetFloat("Speed", 0); }
            // the hero's model is turned by its own yaw in play (PlayerMover); on deck it looks ahead and a little out to sea
            var ahead = ship.transform.TransformDirection(new Vector3(1, 0, .28f)); ahead.y = 0;
            mover.model.rotation = Quaternion.FromToRotation(Flat(mover.VisualForward), ahead.normalized) * mover.model.rotation;
            Turn(lead.Actor.transform, new Vector3(1, 0, .45f));
        }
        static Vector3 Flat(Vector3 v) { v.y = 0; return v.sqrMagnitude < 1e-6f ? Vector3.forward : v.normalized; }

        // The mist is gone: a white cloud instead of the grey heap, the wolf happy on it, open sky.
        void Clear()
        {
            foreach (var (p, _, _) in puffs) if (p) Destroy(p.gameObject); puffs.Clear();
            if (tower) Destroy(tower.gameObject); if (tin) tin.gameObject.SetActive(false);
            foreach (Transform c in heap) if (c.name == "cushion") Destroy(c.gameObject);
            SoftCloud.Cushion(heap, 1.25f, 9, white); if (pupAn) PetClips.Play(pupAn, "happy");
        }

        bool waved;
        void Farewell(float t)
        {
            float u = Mathf.InverseLerp(.9f, 3.3f, t); heap.localPosition = MistAt + new Vector3(-1.2f, -.1f, -.4f) + new Vector3(4.2f, 2.0f, 3.4f) * (u * u);
            if (pup && t > 1.0f) pup.rotation = Quaternion.Slerp(pup.rotation, Quaternion.LookRotation(fleet.TransformDirection(new Vector3(-1, 0, -.8f))), Step * 2.2f);
            Hero(t < .35f ? HandAct.Rest : HandAct.Wave, heap.position + Vector3.up * .3f, CharacterLife.Reaction.Smile);
            if (waved || t < .35f) return;
            waved = true;
            float now = Time.time; for (int i = 0; i < 2; i++) flips.Play(Flip.Hearts, FlipInk.Love, heap.position + Vector3.up * (.66f + .05f * i) + eye.transform.right * (.16f * i - .08f), .24f - .06f * i, 1.2f, now, .26f * i, 8 - 16 * i, drift: bow * Pace + Vector3.up * .24f, drag: 0, from: 3, to: 4, breathe: true);
        }

        void Berth(float t)
        {
            float u = Mathf.Clamp01(t / 3.3f), left = 1 - Mathf.SmoothStep(0, 1, 1 - (1 - u) * (1 - u));
            course = -bow * (8.5f * left) + Vector3.up * (2.6f * left * left) + outward * (.9f * left) - bow * (Pace * flown);
            if (blades) blades.speed = Mathf.Lerp(idle, 720, left);
            Hero(HandAct.Straps);
        }

        void Finish()
        {
            if (!holding) return;
            holding = false;
            if (ui) ui.CloseEnding();
            Aboard(false);
            if (ship && root) { ship.Berth(); if (blades) blades.speed = idle; }
            if (eye && root) { eye.fieldOfView = wasFov; eye.nearClipPlane = wasNear; if (orbit) { orbit.enabled = orbitWas; if (orbitWas) orbit.Snap(); } }
            if (root) Destroy(root.gameObject);
            if (tin) Destroy(tin.gameObject);
            foreach (var o in owned) if (o) Destroy(o); owned.Clear();
            session.S.flags.opening = false; session.LightHour = null; session.EndOpening(); session.Save();
            if (ui && Act != "wait") ui.ChapterCard("雾散灯明", "乘着清晨的风，去把新家点亮");
            Act = "done"; Destroy(this);
        }

        void OnDestroy()
        {
            if (I == this) I = null;
            foreach (var o in owned) if (o) Destroy(o);
        }
    }
}
