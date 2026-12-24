// 2026-12-23 (Claude, owner: "人物面部表情……还有那个剧情动画"): how the small scenes of the town are told.
//
// They used to be one wide view for the whole talk, with faces no larger than a coin. Now a scene is cut like a film: where we are, who speaks (close, from
// beside the one they speak to), what they speak of, and what it does to the traveller and the companion. For as long as it lasts everybody has a mark in
// the picture; afterwards each is back in the place the game knows, and so is the lens. Clouds cover both changes (TravelIris).
//
//   TownStep     which scene is due            Gather   everybody takes a mark
//   Film         what the lens sees at second t of a line: every picture is a function of time, a cut is just another function
//   Direct       who looks where, and with what face
//   Hands        what they do with their hands, second by second of a line (World/Acting.cs)
//   Soup         the one scene that is told on the spot where the bowl is handed over
using System.Collections;
using System.Collections.Generic;
using Lingmu.Player;
using Lingmu.Rules;
using Lingmu.UI;
using Lingmu.World;
using UnityEngine;

namespace Lingmu.Game
{
    // Where the lens stands. A picture is described by what it shows, not by numbers of the set, so it fits any pair of people.
    internal struct StoryView
    {
        public Vector3 eye; public Quaternion turn; public float fov;

        // From a place, at a thing.
        public static StoryView From(Vector3 eye, Vector3 at, float fov = 34) => new StoryView { eye = eye, turn = Quaternion.LookRotation(at - eye), fov = fov };

        // A face that looks `toward` something. The lens stands `swing` degrees to the side of that line; `size` metres fit between the lower and the upper
        // edge at the face, which falls on (x, y) of the picture; the lens looks down by `down` degrees.
        public static StoryView Face(Vector3 face, Vector3 toward, float swing, float size, float aspect, float x = .5f, float y = .60f, float down = 3, float fov = 28)
        {
            var way = toward - face; way.y = 0; if (way.sqrMagnitude < 1e-4f) way = Vector3.forward;
            var turn = Quaternion.LookRotation(-(Quaternion.Euler(0, swing, 0) * way.normalized)) * Quaternion.Euler(down, 0, 0);
            var off = new Vector3((x - .5f) * size * aspect, (y - .5f) * size, size / (2 * Mathf.Tan(fov * .5f * Mathf.Deg2Rad)));
            return new StoryView { eye = face - turn * off, turn = turn, fov = fov };
        }

        // A hand holds the lens: a breath of movement, never more than a few millimetres of the picture.
        public StoryView Held(float t, float size) { eye += turn * new Vector3(Mathf.Sin(t * .71f), .7f * Mathf.Sin(t * .93f + 1), 0) * (.007f * size); return this; }

        // Small things between the lens and the face. Houses, trees with a wide crown and the ground stay: they are the scene.
        // 12-24 (Claude): the gate at the north bridge is an open frame. Asked by its box it always stood in the way; it went and left its lanterns and its chime
        // hanging in the sky. Kit pieces are asked triangle by triangle now, and whatever goes takes along what hangs on it.
        // `hung` is never taken away by itself, only together with what it hangs on.
        public static List<Renderer> InTheWay(Vector3 eye, Vector3 face, Transform hung, params Transform[] cast)
        {
            var found = new List<Renderer>(); float reach = Vector3.Distance(eye, face) - .45f; var ray = new Ray(eye, face - eye); var chest = new Ray(eye, face + Vector3.down * .40f - eye);
            bool Ours(Transform t) { foreach (var c in cast) if (c && t.IsChildOf(c)) return true; return false; }
            var all = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
            foreach (var r in all)
            {
                if (!r.enabled || r.forceRenderingOff) continue;
                var b = r.bounds;
                if (b.extents.x > 2.2f || b.extents.z > 2.2f || b.max.y < eye.y - .9f) continue;
                b.Expand(.24f);
                if (!(b.Contains(eye) || b.IntersectRay(ray, out float d) && d < reach || b.IntersectRay(chest, out d) && d < reach)) continue;
                if (Ours(r.transform) || hung && r.transform.IsChildOf(hung) || !Covers(r, eye, face)) continue;
                foreach (var part in Whole(r)) if (!Ours(part.transform) && !found.Contains(part)) found.Add(part);
            }
            // chime, lanterns and their glow: small things in the middle of a tall one that goes
            for (int i = found.Count - 1; i >= 0; i--)
            {
                var box = found[i].bounds; if (box.size.y < 1.8f) continue;
                foreach (var r in all) if (r.enabled && r.bounds.extents.sqrMagnitude < 1.7f && box.Contains(r.bounds.center) && !Ours(r.transform) && !found.Contains(r)) found.Add(r);
            }
            return found;
        }

        // Does the piece itself hide the face, not only the box around it?
        static bool Covers(MeshRenderer r, Vector3 eye, Vector3 face)
        {
            string mesh = r.TryGetComponent(out MeshFilter filter) && filter.sharedMesh ? filter.sharedMesh.name : "";
            if (!mesh.StartsWith("kit ") || !KitMesh.Has(mesh.Substring(4)) || !KitMesh.Read(mesh.Substring(4), out var corners, out var index, out _, out _)) return true;
            var into = r.transform.worldToLocalMatrix; var a = into.MultiplyPoint3x4(eye); var right = Vector3.Cross(Vector3.up, face - eye).normalized * .17f;
            foreach (var at in new[] { face, face + right, face - right, face + Vector3.up * .20f, face + Vector3.down * .38f })
            {
                var way = into.MultiplyPoint3x4(Vector3.MoveTowards(at, eye, .40f)) - a;
                for (int i = 0; i + 2 < index.Length; i += 3)
                    if (Crosses(a, way, corners[index[i]].pos, corners[index[i + 1]].pos, corners[index[i + 2]].pos)) return true;
            }
            return false;
        }
        static bool Crosses(Vector3 from, Vector3 way, Vector3 a, Vector3 b, Vector3 c)
        {
            var e1 = b - a; var e2 = c - a; var p = Vector3.Cross(way, e2); float det = Vector3.Dot(e1, p); if (det > -1e-9f && det < 1e-9f) return false;
            var s = from - a; float u = Vector3.Dot(s, p) / det; if (u < 0 || u > 1) return false;
            var q = Vector3.Cross(s, e1); float v = Vector3.Dot(way, q) / det; if (v < 0 || u + v > 1) return false;
            float t = Vector3.Dot(e2, q) / det; return t > 0 && t < 1;
        }
        // The thing a part belongs to: up through its parents for as long as the whole is no larger than a small thing.
        static IEnumerable<Renderer> Whole(MeshRenderer part)
        {
            var root = part.transform; Renderer[] all = { part };
            for (var up = root.parent; up; up = up.parent)
            {
                if (up.childCount > 24) break;
                var more = up.GetComponentsInChildren<MeshRenderer>(); var box = part.bounds; foreach (var r in more) box.Encapsulate(r.bounds);
                if (box.extents.x > 2.4f || box.extents.z > 2.4f) break;
                all = more;
            }
            return all;
        }
    }

    public partial class TownArea
    {
        // 12-13 (QX-N, numbers/story): Story and escort share residents. Never run two at once, or replay stale events in a cleared town. 建议
        IEnumerator storyRoutine;
        GameUI storyUI;
        readonly List<Guest> visitors = new(), absent = new();
        readonly List<Renderer> cleared = new();
        bool storySkip, hanging, quietStory;
        const int Granny = 0, Lumi = 2;
        const float FaceAt = GameSession.HeroHeight * .72f;

        void TownStep()
        {
            string key = null;
            Lighthouse.Beat[] beats = null;
            if (Guide.Stat(S, "bridgePending") > 0) { key = "bridgePending"; beats = Lighthouse.Text.bridge; }
            else if (Guide.Stat(S, "soupPending") > 0) { key = "soupPending"; beats = Lighthouse.Text.soup; }
            else if (Town.PrologueDue(S)) { key = "prologue"; beats = Lighthouse.Text.day2_town_prologue; }
            // 12-13 (QX-N, numbers/story): A v5 stone-and-crystal order never starts an automatic escort.
            else if (escort != null || (Town.QuestState(S, "ali_bag") == "active" && !Town.Legacy(S, GameData.Quest("ali_bag"))))
            { Escort(); return; }
            // 12-13 (QX-N, numbers/story): A cleared save without a dated victory has no next morning. Never take over an active pet greeting.
            else if (S.world.lighthouseBossDone && S.world.endingPhotoDay > 0 && S.day > S.world.endingPhotoDay &&
                guardian && Time.time >= happyUntil)
            {
                // 12-13 (QX-N, numbers/story): Let the first direct guardian tap speak before the sketch. Lumi can still invite the player herself.
                var p = Session.player.position;
                key = Town.EchoScene(S, FlatDistance(p, north.pos), greetings > 0 ? FlatDistance(p, guardianSpot.pos) : float.PositiveInfinity,
                    residents[Lumi] ? FlatDistance(p, residents[Lumi].position) : float.PositiveInfinity);
                if (key == "seaWatch") beats = Lighthouse.Text.granny_night_sea_watch;
                if (key == "sketch") beats = Lighthouse.Text.lumi_guardian_perch_sketch;
            }
            if (beats == null || !Camera.main) return;
            storyUI = FindAnyObjectByType<GameUI>();
            if (storyUI && storyUI.isActiveAndEnabled) storyRoutine = TownStory(key, beats);
        }

        // ---------------------------------------------------------------- the cast
        CharacterLife castHero, soupGranny;
        CompanionActor castPet;
        PlayerMover castMover;
        Vector3 heroHome, heroWay, petHome, soupMark, soupOffset;
        float usualFov; int take;
        bool moved;                      // the traveller and the companion stand on marks, not where the game left them
        internal Vector3? StoryLight { get => storyLight; private set { storyLight = value; if (value is { } at) FaceBoard.Hold(at); else FaceBoard.Away(); } }
        Vector3? storyLight;

        Vector3 Plaza => HomeIslandLayout.TileToWorld(W / 2f - .5f, H / 2f - .5f);
        Vector3 Eyes(Transform who) => who.position + Vector3.up * FaceAt;
        Vector3 HeroEyes => Eyes(Session.player);
        Vector3 PetEyes => castPet ? castPet.transform.position + Vector3.up * .34f : HeroEyes;
        Vector3 GuardianEyes => guardian ? guardian.position + Vector3.up * (guardianHit ? guardianHit.center.y + .20f * guardianHit.size.y : 1.2f) : HeroEyes;

        // Marks, from the middle of the plaza (prologue) or from the bridgehead. North is +z: there stands the lighthouse.
        static (Vector3? granny, Vector3? ali, Vector3? lumi, Vector3 hero, Vector3 pet) Marksfor(string key) => key switch
        {
            "prologue" => (new Vector3(1.42f, 0, 2.20f), new Vector3(.08f, 0, 1.86f), new Vector3(-1.28f, 0, 2.20f), new Vector3(-.50f, 0, 3.82f), new Vector3(.42f, 0, 3.90f)),
            "bridgePending" => (null, new Vector3(1.05f, 0, -1.15f), new Vector3(-1.15f, 0, -1.35f), new Vector3(-.05f, 0, -2.80f), new Vector3(.86f, 0, -2.86f)),
            "seaWatch" => (new Vector3(-.78f, 0, -1.00f), null, null, new Vector3(.36f, 0, -1.18f), new Vector3(1.10f, 0, -1.22f)),
            _ => (null, null, new Vector3(-1.15f, 0, -1.30f), new Vector3(-.10f, 0, -2.05f), new Vector3(.74f, 0, -1.98f))
        };

        void GatherForStory(string key)
        {
            quietStory = GaleFx.MotionReduced(); take = -1; moved = false;
            EndEscort();
            for (int i = 0; i < residents.Length; i++) Silence(i);
            ceremonyCamera = Camera.main;
            ceremonyOrbit = ceremonyCamera.GetComponent<OrbitCamera>();
            orbitWasEnabled = ceremonyOrbit && ceremonyOrbit.enabled;
            if (ceremonyOrbit) ceremonyOrbit.enabled = false;
            startEye = ceremonyCamera.transform.position; startRotation = ceremonyCamera.transform.rotation; usualFov = ceremonyCamera.fieldOfView;
            castHero = Session.player.GetComponentInChildren<CharacterLife>();
            castMover = Session.player.GetComponent<PlayerMover>();
            castPet = Session.GetComponent<LeadPetFollower>()?.Actor;
            if (key == "soupPending") { GatherForSoup(); return; }

            var middle = key == "prologue" ? Plaza : north.pos; var marks = Marksfor(key); var hero = Session.player;
            heroHome = hero.position; heroWay = castMover ? castMover.Facing : Vector3.back; petHome = castPet ? castPet.transform.position : heroHome; moved = true;
            hero.position = new Vector3(middle.x + marks.hero.x, hero.position.y, middle.z + marks.hero.z);
            if (castPet) castPet.Warp(new Vector3(middle.x + marks.pet.x, petHome.y, middle.z + marks.pet.z));
            var all = new[] { marks.granny, marks.ali, marks.lumi };
            for (int i = 0; i < residents.Length; i++)
            {
                if (!residents[i]) continue;
                // Whoever has no part in the scene is at home, not on their way through the picture.
                if (all[i] is not { } mark)
                {
                    var home = Houses[System.Array.FindIndex(Houses, h => h.npc == ResidentKeys[i])]; var at = HomeIslandLayout.TileToWorld(home.sx, home.sy);
                    var other = new Guest { key = ResidentKeys[i], actor = residents[i], path = new List<Vector3> { new Vector3(at.x, residents[i].position.y, at.z) } };
                    other.Begin(); other.Walk(1.2f, middle); absent.Add(other); continue;
                }
                var visitor = new Guest { key = ResidentKeys[i], actor = residents[i], path = new List<Vector3> { middle + mark } };
                visitor.Begin(); visitors.Add(visitor);
                visitor.Walk(1.2f, key is "seaWatch" ? Beyond : key == "sketch" ? GuardianEyes : hero.position);
            }
            var look = key is "seaWatch" ? Beyond : key == "sketch" ? GuardianEyes : visitors.Count > 0 ? visitors[visitors.Count / 2].actor.position : middle;
            if (castMover) castMover.FaceTowards(look, true);
            if (castPet) castPet.Face(look, 1);
        }

        Vector3 Beyond => tower ? Lantern : north.pos + new Vector3(0, 2.8f, 6);

        // The place the game knows is given back before anything is saved.
        void GiveBack()
        {
            if (!moved) return;
            moved = false;
            if (Session && Session.player)
            {
                Session.player.position = heroHome;
                if (castMover) castMover.FaceTowards(heroHome + heroWay, true);
            }
            if (castPet) castPet.Warp(petHome);
        }

        void SpeakLine(Transform speaker, string text)
        {
            if (!speaker || quietStory) return;
            var life = speaker.GetComponentInChildren<CharacterLife>();
            if (life) life.SpeakLine(text);
        }

        // ---------------------------------------------------------------- the lens
        // Seconds a line stands. Two pictures need a little more than one.
        static float Span(string key, int line) => (key, line) switch
        {
            ("prologue", 3) => 3.8f, ("prologue", _) => 3.7f, ("bridgePending", 0) => 3.5f, ("bridgePending", 1) => 2.8f, ("bridgePending", _) => 3.4f,
            ("seaWatch", 0) => 3.0f, ("seaWatch", _) => 4.0f, ("sketch", _) => 3.4f, _ => Beat
        };

        // What the lens sees at second t of a line. `shot` numbers the picture: when it changes, it is a cut.
        StoryView Film(string key, int line, float t, float span, out int shot, out Vector3 face)
        {
            float u = quietStory ? 0 : Mathf.SmoothStep(0, 1, t / span), aspect = ceremonyCamera.aspect; shot = line * 10; var c = key == "prologue" ? Plaza : north.pos;
            // whoever speaks, from the chest up; a breath nearer while they do
            StoryView Close(int who, Vector3 toward, float swing, float x, out Vector3 at, float size = 1.14f)
            {
                at = residents[who] ? Eyes(residents[who]) : HeroEyes; float s = size - .08f * u;
                return StoryView.Face(at, toward, swing, s, aspect, x).Held(t + who * 3, s);
            }
            StoryView Wide(Vector3 from, Vector3 to, Vector3 at, float fov, out Vector3 seen) { seen = c + at; return StoryView.From(c + Vector3.Lerp(from, to, u), c + at, fov); }
            StoryView Shore(out Vector3 seen)
            {
                // the broken bridge and the dark tower over the sea of clouds
                seen = Vector3.Lerp(north.pos + Vector3.up * .9f, Beyond, .52f);
                return StoryView.From(north.pos + Vector3.Lerp(new Vector3(.95f, 1.32f, -4.5f), new Vector3(.98f, 1.36f, -4.0f), u), seen, 32);
            }
            bool second;
            switch (key)
            {
                case "prologue":
                    if (line == 0)
                    {
                        second = t >= 1.45f; if (second) shot++;
                        return second ? Close(Granny, HeroEyes, 30, .46f, out face) : Wide(new Vector3(1.75f, 2.62f, 7.3f), new Vector3(1.30f, 2.50f, 6.5f), new Vector3(.04f, .62f, 2.5f), 34, out face);
                    }
                    if (line == 1) { second = t >= 1.75f; if (second) shot++; return second ? Shore(out face) : Close(Ali, HeroEyes, 64, .42f, out face); }
                    if (line == 2)
                    {
                        second = t >= 2.35f; if (second) shot++;
                        if (!second) return Close(Lumi, HeroEyes, -28, .54f, out face);
                        // what the tale does to the two who listen
                        face = Vector3.Lerp(HeroEyes, PetEyes, .42f); return StoryView.Face(face, residents[Lumi] ? Eyes(residents[Lumi]) : c, 26, 1.62f - .08f * u, aspect, .5f, .55f, 3, 37).Held(t, 1.6f);
                    }
                    return Wide(new Vector3(2.55f, 1.75f, .10f), new Vector3(2.75f, 2.35f, -.35f), new Vector3(-.55f, 1.15f, 5.0f), 38, out face);
                case "bridgePending":
                    if (line == 0)
                    {
                        second = t >= 1.35f; if (second) shot++;
                        return second ? Close(Ali, HeroEyes, 38, .44f, out face) : Wide(new Vector3(-2.2f, 2.35f, -6.7f), new Vector3(-1.9f, 2.2f, -6.0f), new Vector3(.1f, .70f, .55f), 34, out face);
                    }
                    if (line == 1) return Close(Lumi, HeroEyes, 30, .46f, out face);
                    if (line == 2 && bridgeChime)
                    {
                        // A damped first swing decays into the existing ambient wind on the same hinge.
                        bellImpulse = 27f * Mathf.Exp(-1.65f * t) * Mathf.Sin(6.4f * t);
                        face = bridgeChime.position - Vector3.up * .54f; var off = Vector3.Lerp(new Vector3(-.45f, -.28f, -2.25f), new Vector3(.28f, -.24f, -2.85f), u);
                        return new StoryView { eye = face + off, turn = Quaternion.LookRotation(-off), fov = usualFov };
                    }
                    second = t >= 1.30f || line == 2; if (second) shot++;
                    if (!second) return Close(Ali, HeroEyes, 34, .43f, out face, 1.10f);
                    // The speaker points beyond the arch. Separate the chime, doorway and lantern in projection.
                    face = Beyond; return new StoryView { eye = c + new Vector3(0, 1.32f, 1.18f) + new Vector3(-5.63f, 2.43f, -6.01f - .48f * u), turn = Quaternion.LookRotation(new Vector3(5.63f, -2.43f, 6.01f)), fov = usualFov };
                case "seaWatch":
                    // The two of them from the water's side, so that both faces stay with us when she turns from the light to the child.
                    if (line == 0) return Close(Granny, Beyond, 40, .64f, out face, 1.52f);
                    // Two backs, and between them the light, in the frame of the gate.
                    face = c + new Vector3(-.05f, 1.55f, 0); return StoryView.From(c + Vector3.Lerp(new Vector3(-.50f, .66f, -5.2f), new Vector3(-.52f, .72f, -5.9f), u), face, 34);
                default:
                    if (line == 0)
                    {
                        second = t >= 1.85f; if (second) shot++;
                        if (!second) return Close(Lumi, GuardianEyes, 34, .46f, out face, 1.18f);
                        face = GuardianEyes; return StoryView.Face(face, HeroEyes, -24, 1.95f - .10f * u, aspect, .54f, .56f).Held(t, 1.9f);
                    }
                    face = GuardianEyes; return StoryView.Face(face, HeroEyes, -31, 1.78f - .10f * u, aspect, .52f, .55f).Held(t, 1.7f);
            }
        }

        void Shoot(StoryView view, int shot, Vector3 face)
        {
            if (shot != take)
            {
                take = shot; Uncover();
                cleared.AddRange(StoryView.InTheWay(view.eye, face, bridgeChime, Session.player, castPet ? castPet.transform : null, residents[0], residents[1], residents[2], guardian, tower ? tower.transform : null));
                foreach (var r in cleared) r.forceRenderingOff = true;
            }
            ceremonyCamera.transform.SetPositionAndRotation(view.eye, view.turn); ceremonyCamera.fieldOfView = view.fov;
            // a warm lamp beside the lens, a little above the face (it only burns at dusk and at night)
            StoryLight = Vector3.Lerp(face, view.eye, .5f) + Vector3.up * .55f;
        }
        void Uncover() { foreach (var r in cleared) if (r) r.forceRenderingOff = false; cleared.Clear(); }

        // ---------------------------------------------------------------- the actors
        // Eyes lead, shoulders follow; a listener turns only half way and keeps the face towards us.
        void Direct(string key, int line, Transform speaker, float t)
        {
            float dt = Time.deltaTime; var hero = Session.player.position;
            var point = speaker ? Eyes(speaker) : key == "sketch" ? GuardianEyes : key == "bridgePending" && bridgeChime ? bridgeChime.position - Vector3.up * .5f : HeroEyes;
            // what they speak of draws every look
            Vector3? sight = key switch
            {
                "prologue" => line == 1 && t > .30f || line == 3 && t > .7f ? Beyond : null,
                "bridgePending" => line == 0 && t < 1.2f ? north.pos + new Vector3(0, .3f, 1.7f) : line == 3 && t > 1.1f ? Beyond : line == 2 ? point : null,
                "seaWatch" => line == 0 && t is > .5f and < 1.9f ? null : Beyond,
                _ => line == 0 && t < 1.0f ? null : GuardianEyes
            };
            foreach (var guest in visitors)
            {
                bool speaking = guest.actor == speaker; var at = guest.actor.position;
                var interest = sight ?? (speaking ? HeroEyes : point);
                if (guest.life) guest.life.StoryLook(interest, speaking);
                var toward = Vector3.ProjectOnPlane(interest - at, Vector3.up); var front = Vector3.ProjectOnPlane(hero - at, Vector3.up);
                if (key is "seaWatch" or "sketch") front = toward;
                var heading = sight.HasValue && key == "prologue" ? toward : Vector3.Slerp(front.normalized, toward.normalized, speaking ? .8f : .45f);
                if (heading.sqrMagnitude > .001f)
                    guest.actor.rotation = Quaternion.RotateTowards(guest.actor.rotation, Quaternion.LookRotation(heading), dt * 120 * Mathf.SmoothStep(0, 1, t / .25f));
            }
            var look = sight ?? point;
            if (castHero)
            {
                var mood = (key, line) switch
                {
                    ("prologue", 1) => CharacterLife.Reaction.Neutral, ("prologue", 2) => t < 3.0f ? CharacterLife.Reaction.Surprise : CharacterLife.Reaction.Smile,
                    ("bridgePending", 0) => CharacterLife.Reaction.Neutral, ("sketch", 0) => CharacterLife.Reaction.Surprise, _ => CharacterLife.Reaction.Smile
                };
                castHero.StoryLook(look, false, 0, mood);
            }
            if (castMover)
            {
                var toward = Vector3.ProjectOnPlane(look - hero, Vector3.up);
                if (toward.sqrMagnitude > .01f) castMover.FaceTowards(hero + Vector3.RotateTowards(castMover.Facing, toward.normalized, 2.6f * dt, 0), true);
            }
            if (castPet) { castPet.Stop(dt); castPet.Look(key == "prologue" && line == 0 && t > 1.2f && visitors.Count > 0 ? Eyes(visitors[0].actor) : look, dt); }
            Hands(key, line, t);
        }

        // 12-24 (Claude, owner: "动画剧情人物手臂僵硬怪异……体现在所有人物"): everybody used to throw up the same arm at the same moment. A gesture belongs to a word and to
        // a person. Whoever is not named here talks with the gestures of their mood (CharacterLife.PlanWords) or stands at rest. 建议
        void Hands(string key, int line, float t)
        {
            if (quietStory) return;
            void Do(string who, float from, float to, HandAct act, Vector3? at = null, bool left = false)
            {
                if (t < from || t >= to) return;
                var life = who == "hero" ? castHero : visitors.Find(v => v.key == who)?.life; if (life) life.Perform(act, at, left);
            }
            var bell = bridgeChime ? bridgeChime.position - Vector3.up * .4f : north.pos + Vector3.up * 1.6f;
            switch (key, line)
            {
                case ("prologue", 0):       // 可盼来你啦！昨夜你家风铃响得真欢。
                    Do("granny", .0f, 1.85f, HandAct.Welcome); Do("granny", 1.85f, 3.5f, HandAct.Clasp);
                    Do("ali", .18f, 1.8f, HandAct.Wave); Do("ali", 1.8f, 9, HandAct.Hips); Do("lumi", .42f, 1.9f, HandAct.Wave, null, true); Do("lumi", 1.9f, 9, HandAct.Clasp);
                    Do("hero", .70f, 2.3f, HandAct.Wave); break;
                case ("prologue", 1):       // 北风又起了。老灯塔熄了整整十年啦。
                    Do("ali", .30f, 2.8f, HandAct.Point, Beyond); Do("granny", .5f, 9, HandAct.Cheek); Do("lumi", 0, 9, HandAct.Behind); break;
                case ("prologue", 2):       // 夜里雾中有个大影子，总哼着归航的小调。
                    Do("lumi", 0, 1.62f, HandAct.Big); Do("lumi", 1.62f, 3.3f, HandAct.Hush); Do("ali", .4f, 3.0f, HandAct.Think); Do("granny", .7f, 3.2f, HandAct.Heart);
                    Do("hero", 1.95f, 3.05f, HandAct.Startle); Do("hero", 3.05f, 9, HandAct.Clasp); break;
                case ("prologue", 3):       // 咱们慢慢修好灯塔，照它回家吧。
                    Do("granny", .35f, 3.0f, HandAct.Show, Beyond); Do("ali", .8f, 9, HandAct.Hips); Do("lumi", .5f, 2.2f, HandAct.Clasp); Do("lumi", 2.2f, 9, HandAct.Cheer); Do("hero", 1.9f, 9, HandAct.Cheer); break;
                case ("bridgePending", 0):  // 咦，桥桩钉牢了，桥面怎么还晃？
                    Do("ali", .05f, 1.30f, HandAct.Think); Do("ali", 1.30f, 2.95f, HandAct.Scratch); Do("ali", 2.95f, 9, HandAct.Shrug); Do("lumi", .5f, 2.7f, HandAct.Behind); Do("hero", .8f, 9, HandAct.Straps); break;
                case ("bridgePending", 1):  // 试试挂串铜风铃，顺着风摆！
                    Do("lumi", 0, 1.25f, HandAct.Finger); Do("lumi", 1.25f, 2.7f, HandAct.Show, bell); Do("ali", 1.5f, 9, HandAct.Fist); break;
                case ("bridgePending", 2): Do("lumi", 0, 9, HandAct.Clasp); Do("ali", 0, 9, HandAct.Hips); break;
                case ("bridgePending", 3):  // 稳啦！瞧，老灯塔就在那头。
                    Do("ali", 0, .92f, HandAct.Fist); Do("ali", .92f, 9, HandAct.Point, Beyond); Do("lumi", .2f, 1.7f, HandAct.Cheer); Do("lumi", 1.7f, 9, HandAct.Clasp); Do("hero", 1.5f, 3.1f, HandAct.Cheer); break;
                case ("seaWatch", 0): Do("granny", 0, 1.2f, HandAct.Rest); Do("granny", 1.2f, 9, HandAct.Heart); break;          // 好久没在这儿吹夜风了。
                case ("seaWatch", 1): Do("granny", .3f, 2.5f, HandAct.Show, Beyond); Do("granny", 2.5f, 9, HandAct.Rest); Do("hero", 1.2f, 9, HandAct.Straps); break;
                case ("sketch", 0): Do("hero", 0, 1.9f, HandAct.Rest); Do("hero", 1.9f, 9, HandAct.Clasp); Do("lumi", 0, 1.85f, HandAct.Hush); Do("lumi", 1.85f, 9, HandAct.Clasp); break;     // 嘘，风铃一响，它的翅尖就抖一下。
                case ("sketch", 1): Do("lumi", 0, 9, HandAct.Clasp); Do("hero", .4f, 2.7f, HandAct.Wave); break;
            }
        }

        void StageLine(string key, int line, Transform speaker, float t, float span)
        {
            Direct(key, line, speaker, t);
            if (mist && key == "bridgePending") mist.Shore = line < 3 || t < 1.05f;
            Shoot(Film(key, line, t, span, out int shot, out var face), shot, face);
        }

        // ---------------------------------------------------------------- the clock
        // 12-13 (QX-N, numbers/story): Use the skippable caption UI and its normal close path. A skipped scene never repeats payment.
        IEnumerator TownStory(string key, Lighthouse.Beat[] beats)
        {
            bool soup = key == "soupPending";
            try
            {
                if (!storyUI || Session.Clock.Paused || !Camera.main) yield break;
                storySkip = false;
                storyUI.BeginEnding(() => storySkip = true);
                if (soup) GatherForStory(key);
                else
                {
                    bool there = false; void Enter() { if (there || !this || storyRoutine == null) return; there = true; GatherForStory(key); }
                    TravelIris.Blink(Enter, TravelIris.Busy ? 0 : TravelIris.Closing);
                    for (float w = 0; !there && w < 2; w += Time.unscaledDeltaTime) yield return null;
                    Enter();
                }
                for (int i = 0; i < beats.Length && !storySkip; i++)
                {
                    // 12-13 (QX-N, numbers/story): The third bridge beat is an explicit tap. Back skips the flourish, never the paid repair. 建议
                    if (key == "bridgePending" && i == 2)
                    {
                        storyUI.CloseEnding();
                        bool hung = false;
                        hanging = true;
                        storyUI.Ask("北桥的风铃", "把铜风铃挂在桥柱上吧。", "挂上风铃", () => hung = true);
                        while (storyUI && storyUI.isActiveAndEnabled && Session.Clock.Paused) yield return null;
                        if (!storyUI || !storyUI.isActiveAndEnabled) yield break;
                        hanging = false;
                        if (!hung) break;
                        storyUI.BeginEnding(() => storySkip = true);
                        if (bridgeChime) bridgeChime.gameObject.SetActive(true);
                        GameAudio.Play("chime");
                        Impact.Puff(bridgeChime ? bridgeChime.position - Vector3.up * .55f : north.pos + Vector3.up, "crystal", .45f);
                    }
                    if (!storyUI || !storyUI.isActiveAndEnabled) yield break;
                    var beat = beats[i];
                    int index = System.Array.IndexOf(ResidentKeys, beat.who);
                    var speaker = index >= 0 ? residents[index] : null;
                    if (!ceremonyCamera) yield break;
                    var eye = ceremonyCamera.transform.position;
                    var rotation = ceremonyCamera.transform.rotation;
                    SpeakLine(speaker, beat.text);
                    if (castPet && !quietStory)
                    {
                        if (key == "prologue" && i == 0) castPet.Gesture("hop");
                        if (key == "prologue" && i == 3 || key == "seaWatch" && i == 1 || key == "bridgePending" && i == 3) castPet.Love();
                    }
                    // The companion lifts its nose towards the bowl before the traveller notices.
                    bool sniffing = soup && castPet && i == 1 && !quietStory;
                    if (sniffing) castPet.Gesture("stretch", .62f);
                    else if (soup && castPet && i == 1) castPet.Love();
                    if (key == "sketch" && i == 1)
                    {
                        resting = null; happyUntil = Time.time + Span(key, i);
                        PetClips.Guardian(guardianAnimator, "happy"); GameAudio.Play("chime");
                    }
                    float span = Span(key, i);
                    for (float t = 0; t < span && !storySkip; t += Time.deltaTime)
                    {
                        if (!storyUI || !storyUI.isActiveAndEnabled || !ceremonyCamera) yield break;
                        if (sniffing && t >= .70f)
                        {
                            sniffing = false;
                            if (castPet) castPet.Love();
                        }
                        if (soup) StageSoup(i, speaker, t, eye, rotation); else StageLine(key, i, speaker, t, span);
                        if (t == 0) storyUI.EndingCaption(PetLine(beat.text), speaker);
                        yield return null;
                    }
                }
                if (key == "bridgePending" || soup) Guide.Stats(S).Remove(key);
                else Guide.Bump(S, key);
                RefreshTower();
                if (!soup && storyUI && storyUI.isActiveAndEnabled)
                {
                    // clouds again, and behind them everything returns to where it was
                    bool back = false; TravelIris.Blink(() => { back = true; if (!this || storyRoutine == null) return; ReleaseStory(); Session.Save(); }, storySkip ? .26f : TravelIris.Closing);
                    for (float w = 0; !back && w < 2; w += Time.unscaledDeltaTime) yield return null;
                    if (back) yield break;
                }
                GiveBack();
                Session.Save();
            }
            finally { ReleaseStory(); }
        }

        // 12-13 (QX-N, numbers/story): Release the camera, actors and menu even if Unity stops the coroutine during a scene change. Safe to call twice.
        void ReleaseStory()
        {
            StoryLight = null;
            bellImpulse = 0;
            Uncover();
            if (castHero) castHero.StoryLook(null, false);
            if (soupGranny) soupGranny.StoryLook(null, false);
            GiveBack();
            castHero = null; soupGranny = null; castPet = null; castMover = null;
            foreach (var guest in visitors) guest.Restore();
            foreach (var guest in absent) guest.Restore();
            visitors.Clear(); absent.Clear();
            if (ceremonyCamera)
            {
                ceremonyCamera.transform.SetPositionAndRotation(startEye, startRotation); ceremonyCamera.fieldOfView = usualFov;
                if (ceremonyOrbit && orbitWasEnabled) { ceremonyOrbit.enabled = true; ceremonyOrbit.Snap(); }
            }
            ceremonyCamera = null; ceremonyOrbit = null;
            // 12-13 (QX-N, numbers/story): The bridge confirmation owns a different panel from the dialogue overlay.
            if (storyUI && Session && Session.Area == this)
            {
                if (hanging) storyUI.Close();
                else storyUI.CloseEnding();
            }
            hanging = false;
            storyUI = null; storyRoutine = null;
        }
        void StopTownStory()
        {
            // 12-13 (QX-N, numbers/story): ReleaseStory clears the iterator even when the trigger raced a scene change.
            if (storyRoutine != null) ReleaseStory();
            for (int i = 0; i < chatter.Length; i++) Silence(i);
        }

        // ---------------------------------------------------------------- the soup
        void GatherForSoup()
        {
            // Soup is served wherever the hand-in happened. Preserve the live trio and the player's camera side.
            var cameraTransform = ceremonyCamera.transform;
            soupGranny = residents[Granny] ? residents[Granny].GetComponentInChildren<CharacterLife>() : null;
            // Fix the left/right order at hand-off. A full swing toward the pet puts the cap
            // directly over Granny twice. Walk the pet onto the open side of this shot instead.
            var hero = Session.player.position;
            var across = residents[Granny] ? Vector3.ProjectOnPlane(residents[Granny].position - hero, Vector3.up).normalized : Vector3.zero;
            if (across.sqrMagnitude < .01f) across = cameraTransform.right;
            float side = Vector3.Dot(cameraTransform.right, across);
            var open = -Mathf.Sign(side) * cameraTransform.right;
            var mark = hero + open * 1.03f;
            if (quietStory)
            {
                float arc = Mathf.Sign(side) * Mathf.Lerp(0, -58, Mathf.InverseLerp(.82f, 0, Mathf.Abs(side)));
                soupOffset = Quaternion.Euler(0, arc, 0) * (startRotation * Vector3.back) * 4.35f;
            }
            else
            {
                var back = Vector3.Cross(Vector3.up, across) * Mathf.Sign(side);
                // Three-quarter view of the speaker. Bring the companion slightly forward
                // so the traveller can look at it without turning away from the audience.
                var lens = back * .90f - across * .436f;
                soupOffset = lens * 3.64f + Vector3.up * 1.34f;
                // Approach the bowl from the side facing the camera, within a head turn.
                mark = hero + back * .70f + across * .77f;
            }
            if (castPet) soupMark = castPet.SafeNear(mark, castPet.transform.position);
        }

        void StageSoup(int line, Transform speaker, float t, Vector3 eye, Quaternion rotation)
        {
            var cam = ceremonyCamera.transform; var hero = Session.player.position;
            var point = speaker ? speaker.position + Vector3.up : hero + Vector3.up;
            if (castPet)
            {
                castPet.Walk(soupMark, 2.35f, Time.deltaTime);
                if ((castPet.transform.position - soupMark).sqrMagnitude < .09f)
                    castPet.Look(hero + Vector3.up, Time.deltaTime);
            }
            if (castPet && line == 1) point = castPet.transform.position + Vector3.up * .4f;
            // The first line holds the hand-off. Finish it before the pet turns up to sniff.
            float offer = line == 0 ? Mathf.SmoothStep(0, 1, t / .57f) * Mathf.SmoothStep(1, 0, (t - 1.02f) / .60f) : 0;
            float sip = line == 0 ? Mathf.SmoothStep(0, 1, (t - .49f) / .78f) * Mathf.SmoothStep(1, 0, (t - 1.69f) / .74f) : 0;
            if (soupGranny)
            {
                // Follow the traveller's turn, then meet their eyes before speaking again.
                float glance = line == 1 && castPet ? 1 : 0;
                if (!quietStory && glance > 0)
                    glance = Mathf.SmoothStep(0, 1, (t - .34f) / .39f) * Mathf.SmoothStep(1, 0, (t - 1.91f) / .54f);
                soupGranny.StoryLook(Vector3.Lerp(hero + Vector3.up, point, glance), speaker == residents[Granny], offer);
                if (!quietStory && line == 1 && t is > .95f and < 2.35f) soupGranny.Perform(HandAct.Giggle);
            }
            if (castHero)
            {
                // A warm first sip, the pet's interruption, then a smile back at Granny.
                var face = line == 1 && t < 1.36f ? CharacterLife.Reaction.Surprise
                    : line == 0 ? CharacterLife.Reaction.Neutral : CharacterLife.Reaction.Smile;
                // Release the lip only after the rim starts descending. Use the same clock as the bowl.
                float afterSip = line == 0 ? Mathf.Max(0, t - 1.94f) : 0;
                castHero.StoryLook(point, false, .08f + .92f * sip, face, afterSip);
            }
            var toward = Vector3.ProjectOnPlane(point - hero, Vector3.up);
            if (toward.sqrMagnitude > .01f && castMover)
            {
                float speed = 3.8f;
                if (!quietStory && line == 1 && castPet)
                {
                    // Only turn the feet if SafeNear had to put the pet beyond the neck's range.
                    float excess = Mathf.Max(0, Vector3.Angle(castMover.Facing, toward) - 46);
                    speed = Mathf.Min(2.7f, 6 * Mathf.Deg2Rad * excess) * Mathf.SmoothStep(0, 1, t / .26f);
                }
                castMover.FaceTowards(hero + Vector3.RotateTowards(castMover.Facing, toward.normalized, speed * Time.deltaTime, 0), true);
            }
            var eyes = hero + Vector3.up * .86f;
            var focus = Vector3.MoveTowards(eyes, Vector3.Lerp(eyes, point, .4f), .78f);
            var offset = soupOffset;
            if (!quietStory && line != 1) focus.y -= .075f;
            if (!quietStory && line == 1 && castPet)
            {
                // Keep the cap and Granny separated even if SafeNear had to move the pet.
                // A small push and tilt clear the lower caption without orbiting the cast.
                var reach = Vector3.ClampMagnitude(toward, 1.1f);
                focus = hero + Vector3.up * .63f + reach * .045f;
                offset += reach * .23f;
                offset.y = .89f;
            }
            StoryLight = focus + new Vector3(.42f, 1.05f, -3.12f);
            float blend = Mathf.SmoothStep(0, 1, t / 1.16f);
            cam.SetPositionAndRotation(Vector3.Lerp(eye, focus + offset, blend), Quaternion.Slerp(rotation, Quaternion.LookRotation(-offset), blend));
        }
    }
}
