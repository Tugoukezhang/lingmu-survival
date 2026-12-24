using System.Collections;
using System.Collections.Generic;
using Lingmu.Player;
using Lingmu.Rules;
using Lingmu.UI;
using Lingmu.World;
using UnityEngine;

namespace Lingmu.Game
{
    public partial class TownArea
    {
        // 12-13 (QX-N, numbers/story): Seven spoken beats, the photo and chapter card. The innkeeper writes from the mainland. 建议
        const float Beat = 2.6f, WideBeat = 5f, PhotoHold = 4f;
        static readonly string[] ResidentKeys = { "granny", "ali", "lumi" };
        static readonly Vector3[] Marks = {
            new(-2.55f, 0, -3.7f), new(-1.08f, 0, -4), new(.94f, 0, -3.75f)
        };
        // 12-24 (Claude): "靠紧些！" and yet they stood where they had spoken, metres apart. For the photograph everybody comes together before the gate, the big
        // friend behind them, the lit tower in the middle of the frame (from lighthouse.pos; tried out with a model of the set). 建议
        static readonly Vector3[] Together = { new(-1.14f, 0, -4.45f), new(-.70f, 0, -3.84f), new(.44f, 0, -4.42f) };
        static readonly Vector3 HeroTogether = new(-.20f, 0, -4.76f), PetTogether = new(1.02f, 0, -4.80f), BigTogether = new(1.30f, 0, -3.24f);
        bool together;
        static readonly Vector2Int[] Steps = { Vector2Int.up, Vector2Int.right, Vector2Int.left, Vector2Int.down };
        Transform guardian;
        Animator guardianAnimator;
        BoxCollider guardianHit;
        Spot guardianSpot;
        string resting;
        float happyUntil;
        int greetings;
        GameUI endingUI;
        Camera ceremonyCamera;
        OrbitCamera ceremonyOrbit;
        PlayerMover photoMover;
        CharacterLife photoLife;
        CompanionActor photoPet;
        Vector3 petMark, beside;
        float heroYaw;
        internal bool DirectingLead => (posing && photoPet) || castPet;
        bool orbitWasEnabled, posing, skip;
        Vector3 startEye, photoEye;
        Quaternion startRotation, guardianHome;
        BeaconShow beacon;
        internal Vector3 Lantern => tower.transform.position + Vector3.up * tower.LampHeight;
        // 12-13 (QX-N, numbers/story): TownArea.Update advances each frame before the capture coroutines run.
        IEnumerator endingRoutine;
        readonly List<Guest> guests = new List<Guest>(ResidentKeys.Length);

        void PlaceGuardian()
        {
            guardian = PropFx.Child(transform, "守灯伙伴", Vector3.zero);
            // 建议：塔下站在右侧 1.5 米、靠岸 2 米处，翼展 2.4 米。
            var foot = lighthouse.pos + new Vector3(1.5f, 0, -2);
            guardian.position = foot;
            guardianSpot = new Spot { kind = "guardian", label = "雾林之主", verb = "摸摸", pos = foot };
            bool winged = ModelLibrary.HasModel("boss_guardian");
            var model = ModelLibrary.Place(winged ? "boss_guardian" : "pet_starbear", guardian, foot,
                winged ? 2.4f : GaleArena.PetHeight, !winged, 180);
            guardianAnimator = model.GetComponentInChildren<Animator>();
            var b = ModelLibrary.Bounds(model);
            foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>()) skin.updateWhenOffscreen = false;
            guardianHit = guardian.gameObject.AddComponent<BoxCollider>();
            guardianHit.isTrigger = true; guardianHit.center = b.center - foot; guardianHit.size = b.size;
            RestGuardian();
        }

        void RestGuardian()
        {
            bool night = GameTime.PhaseAt(S.clock) == "night";
            var at = night ? tower.Ledge : guardianSpot.pos;
            if (guardian.position != at) guardian.position = at;
            // 12-13 (QX-N, numbers/story): The guardian's reaction follows captured game frames.
            if (Time.time < happyUntil) return;
            string pose = night ? "perch" : "sit_tame";
            if (resting == pose) return;
            resting = pose; PetClips.Guardian(guardianAnimator, pose);
        }

        public void TapGuardian(Ray ray)
        {
            if (guardianHit && !posing && guardianHit.Raycast(ray, out _, Mathf.Infinity)) GreetGuardian();
        }

        void GreetGuardian()
        {
            if (!guardian || posing || Session.Clock.Paused) return;
            // 12-13 (QX-N, numbers/story): Match the resting clock.
            resting = null; happyUntil = Time.time + 1.2f;
            PetClips.Guardian(guardianAnimator, "happy");
            Session.Say(EndingLines.Pick(EndingLines.Text.guardian, S.day + greetings++));
        }

        // A grid walk uses the same free tiles as the player. Only compute paths once for the gathering.
        List<Vector3> Approach(Vector3 from, Vector3 mark)
        {
            var path = new List<Vector3> { mark };
            if (walk)
            {
                var start = IslandWalkMap.TileAt(from); var finish = IslandWalkMap.TileAt(mark);
                var queue = new Queue<Vector2Int>();
                var previous = new Dictionary<Vector2Int, Vector2Int> { [start] = start };
                queue.Enqueue(start);
                while (queue.Count > 0 && !previous.ContainsKey(finish))
                {
                    var tile = queue.Dequeue();
                    foreach (var step in Steps)
                    {
                        var next = tile + step;
                        if (!walk.IsFree(next.x, next.y) || previous.ContainsKey(next)) continue;
                        queue.Enqueue(next); previous[next] = tile;
                    }
                }
                if (previous.ContainsKey(finish))
                    for (var p = finish; p != start; p = previous[p]) path.Add(HomeIslandLayout.TileToWorld(p.x, p.y));
            }
            path.Add(from); path.Reverse(); return path;
        }

        sealed class Guest
        {
            public string key;
            public Transform actor;
            public NpcIdle routine;
            public CharacterLife life;
            public Animator anim;
            // 12-13 (QX-H, characters): Restore the patrol clock even if the player skips the entire ceremony.
            float previousRate;
            public bool patrolling, striding;
            public Vector3 origin;
            public Quaternion rotation;
            public List<Vector3> path;
            float length, before, approach;
            // 12-24 (Claude): they used to arrive one by one for their own line, through the pictures of the others and with their backs to us. Now all come the last
            // few steps together while the guardian wakes, and stand when the first of them speaks. Match the foot cycle to the approach duration. 建议
            public float WalkTime => Beat * (key == "granny" ? 1.15f : key == "ali" ? .75f : .90f);
            const float Steps = 2.2f;
            public int leg = 1;
            static readonly int Speed = Animator.StringToHash("Speed");

            const float Ramp = .08f;
            Quaternion arrivalTurn; bool stepping;
            // Ease the first and last footfalls. Keep the grid path, turn towards the next leg before the corner.
            public void Walk(float fraction, Vector3 camera, bool follow = false)
            {
                if (fraction < 1)
                {
                    float edge = Mathf.Min(fraction, 1 - fraction);
                    float amount = edge < Ramp ? edge * edge / (2 * Ramp) : edge - Ramp * .5f;
                    float progress = (fraction < .5f ? amount : 1 - Ramp - amount) / (1 - Ramp);
                    float distance = length - approach * (1 - progress);
                    while (leg < path.Count - 1 && distance >= before + Vector3.Distance(path[leg - 1], path[leg]))
                    {
                        before += Vector3.Distance(path[leg - 1], path[leg]); leg++;
                    }
                    var a = path[leg - 1]; var b = path[leg];
                    actor.position = Vector3.MoveTowards(a, b, distance - before);
                    var ahead = leg + 1 < path.Count ? Vector3.MoveTowards(b, path[leg + 1], .32f) : b;
                    var heading = ahead - actor.position; heading.y = 0;
                    if (heading.sqrMagnitude > .0001f)
                        actor.rotation = arrivalTurn = Quaternion.RotateTowards(actor.rotation, Quaternion.LookRotation(heading), 390 * Time.deltaTime);
                    if (striding) NpcIdle.SetPace(anim, key, approach / (WalkTime * (1 - Ramp)) * Mathf.Clamp01(edge / Ramp), true);
                    return;
                }
                if (striding)
                {
                    NpcIdle.SetPace(anim, key, 0, false);
                    striding = false; NpcIdle.Attend(anim, .5f);
                }
                var end = path[path.Count - 1]; var look = camera - end; look.y = 0;
                var facing = look.sqrMagnitude > .01f ? Quaternion.LookRotation(look) : Quaternion.LookRotation(Vector3.back);
                float turn = Mathf.SmoothStep(0, 1, (fraction - 1) * WalkTime / .52f);
                var target = Quaternion.Slerp(arrivalTurn, facing, turn);
                actor.SetPositionAndRotation(end, follow ? Quaternion.RotateTowards(actor.rotation, target, 220 * Time.deltaTime) : target);
            }

            // The last two steps into the picture, then face the lens.
            public void Closer(Vector3 mark, float t, Vector3 lens)
            {
                const float Took = .85f; var way = Vector3.ProjectOnPlane(new Vector3(Mathf.Sign(mark.x - lens.x) * .30f, 0, .34f), Vector3.up); float u = Mathf.SmoothStep(0, 1, t / Took);
                var at = mark + way * (1 - u); at.y = actor.position.y; var front = Vector3.ProjectOnPlane(lens - mark, Vector3.up);
                actor.SetPositionAndRotation(at, Quaternion.LookRotation(Vector3.Slerp(-way.normalized, front.normalized, .45f + .55f * Mathf.SmoothStep(0, 1, (t - .3f) / .6f))));
                striding = false; bool steps = t < Took + .3f;
                if (anim && steps != stepping) { stepping = steps; if (steps) anim.CrossFadeInFixedTime("Move", .12f, 0); else NpcIdle.Attend(anim); }
                if (anim && previousRate > 0) NpcIdle.SetPace(anim, key, t < Took ? way.magnitude / Took * 1.5f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / Took)) : 0, t < Took + .3f);
            }

            public void Begin()
            {
                origin = actor.position; rotation = arrivalTurn = actor.rotation;
                life = actor.GetComponentInChildren<CharacterLife>();
                routine = actor.GetComponent<NpcIdle>(); patrolling = routine && routine.enabled;
                if (routine) routine.enabled = false;
                // 12-13 (QX-N, numbers/story): Pausing the patrol also pauses its bubble timer. Remove any previous greeting before moving.
                foreach (var bubble in actor.GetComponentsInChildren<WorldTag>(true)) bubble.SetMood(null, PropFx.Cream);
                for (int i = 1; i < path.Count; i++) length += Vector3.Distance(path[i - 1], path[i]);
                // Start offscreen on the last walkable part of the route. A distant porch must not force a sliding sprint.
                approach = Mathf.Min(Mathf.Min(length, Steps), WalkTime * (1 - Ramp) * NpcIdle.Hurry(key));
                anim = actor.GetComponentInChildren<Animator>();
                if (!anim || !anim.runtimeAnimatorController) return;
                // 12-13 (QX-N, numbers/story): Only the three patrolling residents appear in this chapter.
                foreach (var p in anim.parameters)
                    if (p.nameHash == Speed && p.type == AnimatorControllerParameterType.Float)
                    {
                        // 12-13 (QX-H, characters): Match this guest's actual path length and existing arrival time. 建议
                        previousRate = anim.speed;
                        anim.Play("Move", 0);
                        NpcIdle.SetPace(anim, key, 0, false);
                        striding = true; break;
                    }
            }

            public void Restore()
            {
                if (!actor) return;
                if (life) life.StoryLook(null, false);
                actor.SetPositionAndRotation(origin, rotation);
                // 12-13 (QX-H, characters): A posed guest must never resume a slowed or accelerated idle.
                if (anim && previousRate > 0)
                {
                    anim.SetFloat(Speed, 0);
                    anim.speed = previousRate;
                    if (!striding) anim.CrossFadeInFixedTime("Move", .18f, 0);
                }
                if (routine) routine.enabled = patrolling;
            }
        }

        public void ShowEnding(bool saved)
        {
            if (endingRoutine != null) return;
            // 12-13 (QX-N, numbers/story): Never share a camera or an NPC between two live cutscenes.
            StopTownStory();
            Session.PauseFor("ending setup"); // Bridging the result and the scene shot also covers 23:59.
            // 12-13 (QX-N, numbers/story): Preserve the existing result and save gates while staging actors during Update.
            endingRoutine = Ceremony(saved);
        }

        void Stage()
        {
            posing = true; skip = false; together = false;
            quietStory = GaleFx.MotionReduced();
            // 12-13 (QX-N, numbers/story): Suspend the escort before borrowing the same resident for the photograph.
            EndEscort();
            for (int i = 0; i < residents.Length; i++)
            {
                if (!residents[i]) continue;
                var guest = new Guest { key = ResidentKeys[i], actor = residents[i],
                    path = Approach(residents[i].position, lighthouse.pos + Marks[i]) };
                guest.Begin(); guests.Add(guest);
            }
            guardianHome = guardian.rotation;
            guardian.position = guardianSpot.pos + new Vector3(.67f, 0, -.34f); resting = null; happyUntil = 0;
            PetClips.Guardian(guardianAnimator, "sit_tame");
            ceremonyCamera = Camera.main;
            ceremonyOrbit = ceremonyCamera.GetComponent<OrbitCamera>();
            orbitWasEnabled = ceremonyOrbit && ceremonyOrbit.enabled;
            if (ceremonyOrbit) ceremonyOrbit.enabled = false;
            startEye = ceremonyCamera.transform.position; startRotation = ceremonyCamera.transform.rotation; usualFov = ceremonyCamera.fieldOfView; take = -1;
            beacon = BeaconShow.Begin(Lantern, lighthouse.pos.y); if (mist) mist.gameObject.SetActive(false);          // the same banks, now with a part to play
            photoEye = lighthouse.pos + new Vector3(-.76f, 1.16f, -8.45f);
            // 12-05 review: the hero joins the photo, front and centre, facing the camera. 建议：塔基向右 0.25、向南 4.7 米。
            var hero = Session.player;
            if (hero)
            {
                var spot = lighthouse.pos + new Vector3(.25f, 0, -4.7f);
                if (CanStand(spot)) hero.position = new Vector3(spot.x, hero.position.y, spot.z);
                photoMover = hero.GetComponent<PlayerMover>();
                photoLife = hero.GetComponentInChildren<CharacterLife>();
                photoPet = Session.GetComponent<LeadPetFollower>()?.Actor;
                if (photoPet) petMark = photoPet.SafeNear(spot + new Vector3(1.18f, 0, .16f), photoPet.transform.position);
                heroYaw = Quaternion.LookRotation(guardian.position - hero.position).eulerAngles.y;
            }
            endingUI.BeginEnding(() => skip = true);
            Session.ResumeFor("ending setup");
        }

        // 12-24 (Claude): the last scene is told like the others: first where we are, then the face of whoever speaks, then the great light, then everybody for the
        // photograph. One lens used to glide past all of it from behind the traveller, and nobody's face could be read. 建议
        StoryView EndingFilm(int cue, float t, float span, out int shot, out Vector3 face)
        {
            float u = quietStory ? 0 : Mathf.SmoothStep(0, 1, t / span), aspect = ceremonyCamera.aspect; var c = lighthouse.pos; shot = 200 + cue * 10;
            StoryView Close(int who, float swing, float x, out Vector3 at)
            {
                at = residents[who] ? Eyes(residents[who]) : HeroEyes; float s = 1.18f - .08f * u;
                return StoryView.Face(at, HeroEyes, swing, s, aspect, x).Held(t + who * 3, s);
            }
            // nobody's face: only what stands right before the lens is in the way, the gate belongs to the picture
            StoryView Bay(StoryView view, ref Vector3 at) { at = view.eye + (at - view.eye).normalized * 2.2f; return view; }
            switch (cue)
            {
                case 0:
                    if (t < 1.15f)
                    {
                        face = c + new Vector3(1.05f, 1.12f, -3.1f);
                        return StoryView.From(c + Vector3.Lerp(new Vector3(-.72f, 1.80f, -8.2f), new Vector3(-.55f, 1.66f, -7.5f), Mathf.SmoothStep(0, 1, t / 1.6f)), face, 34);
                    }
                    shot++; face = GuardianEyes; return StoryView.Face(face, HeroEyes, -36, 2.14f - .10f * u, aspect, .57f, .52f).Held(t, 2);
                case 1:
                    // the small one in profile against the big one's fur
                    var small = photoPet ? photoPet.transform.position : guardian.position + new Vector3(-.80f, 0, -.22f);
                    face = small + Vector3.up * .36f; return StoryView.Face(face, face + new Vector3(.22f, 0, -1), 0, 2.26f - .10f * u, aspect, .37f, .26f, 3, 30).Held(t, 1.8f);
                case 2: return Close(Granny, 32, .46f, out face);
                case 3: return Close(1, 34, .46f, out face);
                case 4: return Close(Lumi, -40, .55f, out face);
                case 5:
                    // up, over the heads of the others, until the whole bay lies in the picture
                    // 12-24 (Claude): from beside the gate: the tower stands free against the sea, the others look up at it from the right.
                    face = c + Vector3.Lerp(new Vector3(-.7f, 1.8f, -1f), new Vector3(-1.05f, 2.72f, 1f), u);
                    return Bay(StoryView.From(c + Vector3.Lerp(new Vector3(-3.7f, 1.35f, -7.3f), new Vector3(-4.0f, 2.6f, -7.6f), u), face, 42), ref face);
                case 8:
                    face = c + new Vector3(-.9f, 4.5f, 1.5f); return Bay(StoryView.From(c + Vector3.Lerp(new Vector3(-3.85f, 2.2f, -7.6f), new Vector3(-3.95f, 2.45f, -7.9f), u), face, 42), ref face);
                default:
                    face = c + new Vector3(-.06f, 1.24f, -4.2f); return StoryView.From(photoEye, face, 32);
            }
        }

        // The words of the chapter stand over the live place: the lamp goes on turning, slowly, over a clear sea.
        void Farewell(float t)
        {
            if (!ceremonyCamera) return;
            Shoot(EndingFilm(8, t, 9, out int shot, out var face), shot, face); StoryLight = lighthouse.pos + new Vector3(.25f, 1.85f, -6.5f);
            if (beacon) beacon.Show(1, true, ceremonyCamera.transform.position);
        }

        void Pose(float elapsed, int cue, Transform speaker)
        {
            float span = cue == 5 ? WideBeat : Beat, since = elapsed - cue * Beat - (cue > 5 ? WideBeat - Beat : 0);
            var view = EndingFilm(cue, since, span, out int shot, out var seen);
            if (cue < 6) Shoot(view, shot, seen);
            else
            {
                if (take != shot) { take = shot; Uncover(); }          // the photograph shows the place as it is
                ceremonyCamera.transform.SetPositionAndRotation(view.eye, view.turn); ceremonyCamera.fieldOfView = view.fov;
            }
            if (cue >= 5) StoryLight = lighthouse.pos + new Vector3(.25f, 1.85f, -6.5f);
            if (beacon) beacon.Show(Mathf.Clamp01((elapsed - 5 * Beat - .35f) / (WideBeat - .55f)), cue > 5, view.eye);

            var hero = Session.player;
            Vector3 point = cue == 5 ? Lantern : (speaker ? speaker : guardian).position + Vector3.up;
            bool picture = cue >= 6;
            if (picture && !together)
            {
                // The cut to the photograph hides the way there.
                together = true; var big = lighthouse.pos + BigTogether; guardian.position = new Vector3(big.x, guardian.position.y, big.z);
                if (hero) { var spot = lighthouse.pos + HeroTogether; if (CanStand(spot)) hero.position = new Vector3(spot.x, hero.position.y, spot.z); }
                if (photoPet) { petMark = photoPet.SafeNear(lighthouse.pos + PetTogether, petMark); photoPet.Warp(petMark); photoPet.Face(photoEye, 1); }
            }
            guardian.rotation = guardianHome * Quaternion.Euler(0, Mathf.Lerp(28, 0, Mathf.SmoothStep(0, 1, (elapsed - 5 * Beat) / WideBeat)), 0);
            if (picture) guardian.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(guardian.position - photoEye, Vector3.up));          // the model itself looks back along the root
            if (picture) point = photoEye;
            // Watch the small companion nuzzle in, then follow the guardian's reply.
            if (!quietStory && cue == 1 && photoPet)
            {
                float t = elapsed - Beat;
                float glance = Mathf.SmoothStep(0, 1, t / .36f) * Mathf.SmoothStep(1, 0, (t - .67f) / .56f);
                point = Vector3.Lerp(point, photoPet.transform.position + Vector3.up * .4f, glance);
            }
            if (photoMover && hero)
            {
                float facing = Quaternion.LookRotation(point - hero.position).eulerAngles.y;
                heroYaw = Mathf.MoveTowardsAngle(heroYaw, facing, 240 * Time.deltaTime);
                photoMover.FaceTowards(hero.position + Quaternion.Euler(0, heroYaw, 0) * Vector3.forward, true);
            }
            if (photoLife)
            {
                var face = cue == 0 || cue == 5 ? CharacterLife.Reaction.Surprise
                    : cue == 1 || cue == 2 || picture ? CharacterLife.Reaction.Smile : CharacterLife.Reaction.Neutral;
                photoLife.StoryLook(picture ? null : point, false, faceCue: face);
            }
            foreach (var guest in guests)
            {
                if (!guest.actor) continue;
                bool talking = guest.actor == speaker;
                if (picture)
                {
                    guest.Closer(lighthouse.pos + Together[System.Array.IndexOf(ResidentKeys, guest.key)], cue == 7 || quietStory ? 9 : since, photoEye);
                    if (guest.life) guest.life.StoryLook(photoEye, talking); continue;
                }
                float fraction = elapsed / guest.WalkTime;
                Vector3 at = talking && hero && !picture ? hero.position + Vector3.up : point;
                // A listener turns part way with the torso. The eyes and shoulders complete the turn.
                var address = Vector3.Lerp(photoEye, at, .56f);
                guest.Walk(fraction, picture ? photoEye : address, cue < 7);
                if (!guest.striding && guest.life) guest.life.StoryLook(picture ? photoEye : at, talking);
            }
            EndingHands(cue, since);
            if (!photoPet || cue == 7) return;
            if (cue == 0 && elapsed > 1.18f)
                photoPet.Walk(beside, 1.18f, Time.deltaTime);
            else if (cue >= 5)
            {
                photoPet.Walk(petMark, 1.72f, Time.deltaTime);
                if ((photoPet.transform.position - petMark).sqrMagnitude < .05f)
                    photoPet.Look(photoEye, Time.deltaTime);
            }
            else
            {
                photoPet.Stop(Time.deltaTime);
                // The companion keeps looking up at the guardian while the group watches it.
                photoPet.Look(cue == 1 ? guardian.position + Vector3.up : point, Time.deltaTime);
            }
        }

        // How each of them stands in the photograph. The free hand is on the side where nobody else is.
        static (HandAct act, bool left) PhotoAct(string who) => who switch { "granny" => (HandAct.Clasp, false), "ali" => (HandAct.Hips, false), "lumi" => (HandAct.Peace, true), _ => (HandAct.Peace, false) };

        void EndingHands(int cue, float t)
        {
            if (quietStory) return;
            void Do(string who, float from, float to, HandAct act, Vector3? at = null, bool left = false)
            {
                if (t < from || t >= to) return;
                var life = who == "hero" ? photoLife : guests.Find(g => g.key == who)?.life; if (life) life.Perform(act, at, left);
            }
            switch (cue)
            {
                case 0: Do("hero", .4f, 9, HandAct.Clasp); break;
                case 1: Do("hero", .2f, 9, HandAct.Heart); break;
                case 2: Do("granny", 0, 1.15f, HandAct.Clasp); Do("granny", 1.15f, 2.5f, HandAct.Welcome); break;                                                  // 孩子，镇上的风铃都跟着亮堂了！
                case 3: Do("ali", 0, 1.35f, HandAct.Point, Lantern); Do("ali", 1.35f, 9, HandAct.Fist); Do("granny", .3f, 9, HandAct.Heart); break;                       // 比爷爷图纸上画的还亮！
                case 4: Do("lumi", 0, 1.5f, HandAct.Point, Lantern); Do("lumi", 1.5f, 9, HandAct.Clasp); Do("ali", 0, 9, HandAct.Hips); Do("granny", .4f, 9, HandAct.Clasp); break;     // 看，雾晶正和风铃一起呼吸。
                case 5: Do("hero", 0, 1.3f, HandAct.Startle); Do("hero", 1.3f, 9, HandAct.Cheer); Do("ali", .9f, 3.6f, HandAct.Cheer); Do("lumi", 1.2f, 3.9f, HandAct.Cheer); Do("granny", .5f, 9, HandAct.Heart); break;
                case 6 or 7:                                                                                                                              // 靠紧些，咱们留张合影吧！
                    Do("granny", 0, 1.25f, HandAct.Welcome);
                    foreach (var who in new[] { "granny", "ali", "lumi", "hero" }) { var (act, left) = PhotoAct(who); Do(who, who == "granny" ? 1.25f : who == "hero" ? 1.1f : .7f, 99, act, null, left); }
                    break;
            }
        }

        // 12-13 (QX-S, save/flow): Only retry the checkpoint, never the reward. Ignore extra taps once either exit was taken.
        internal sealed class EndingWrite
        {
            readonly System.Func<bool> save;
            public bool Saved { get; private set; }
            public bool Keep { get; private set; }
            public bool Waiting => !Saved && !Keep;
            public EndingWrite(System.Func<bool> save) { this.save = save; }
            public void Retry() { if (Waiting) Saved = save(); }
            public void Leave() { if (Waiting) Keep = true; }
        }

        // 12-13 (QX-S, save/flow): Release the setup pause even on missing UI, interrupted staging or an exception.
        IEnumerator Ceremony(bool saved)
        {
            try
            {
                var steps = RunEnding(saved);
                while (steps.MoveNext()) yield return steps.Current;
            }
            finally { FinishEnding(); }
        }

        // 12-13 (QX-S, save/flow): Wait for the result card, then ask for a decision only if the checkpoint failed.
        IEnumerator RunEnding(bool saved)
        {
            yield return null;
            while (Session.BattleResultOpen) yield return null;
            endingUI = FindAnyObjectByType<GameUI>();
            // 12-13 (QX-S, save/flow): Losing the prompt must also release the pause. There is no retry button on a disabled canvas.
            bool CanShow() => endingUI && endingUI.isActiveAndEnabled;
            if (!CanShow() || !Camera.main) yield break;
            if (!saved)
            {
                var write = new EndingWrite(Session.TrySave);
                endingUI.EndingWriteFailed(write.Retry, write.Leave);
                while (write.Waiting && CanShow()) yield return null;
                if (!write.Saved || !CanShow()) yield break;
            }
            RefreshTower();
            if (!S.world.endingPlayed)
            {
                // clouds close over the result card and open on the shore
                bool there = false; TravelIris.Blink(() => there = true, TravelIris.Busy ? 0 : TravelIris.Closing);
                for (float w = 0; !there && w < 2 && CanShow(); w += Time.unscaledDeltaTime) yield return null;
                if (!CanShow() || !Camera.main) yield break;
            }
            Stage();
            // 12-13 (QX-S, save/flow): A missing picture alone does not mean the player owes another ceremony.
            bool retake = S.world.endingPlayed;
            skip = retake;
            var lines = EndingLines.Text;
            // 12-13 (QX-N, numbers/story): Keep beats independent of actor availability. A missing speaker falls back to a caption. 建议
            if (!skip && photoPet)
            {
                beside = photoPet.SafeNear(guardian.position + new Vector3(-.80f, 0, -.22f), petMark);
                photoPet.Warp(photoPet.SafeNear(beside + new Vector3(-.52f, 0, -.46f), petMark));
                photoPet.Face(guardian.position, 1);
                photoPet.Gesture("hop");
            }
            for (int cue = 0; cue < 7 && !skip; cue++)
            {
                if (!CanShow() || !ceremonyCamera) yield break;
                float span = cue == 5 ? WideBeat : Beat;
                float offset = cue * Beat + (cue > 5 ? WideBeat - Beat : 0);
                var who = cue switch { 2 => "granny", 3 => "ali", 4 => "lumi", 6 => "granny", _ => null };
                var speaker = who == null ? null : residents[System.Array.IndexOf(ResidentKeys, who)];
                string line = cue switch
                {
                    0 => lines.celebration[0],
                    1 => PetLine(lines.celebration[1]),
                    5 => lines.celebration[2],
                    6 => lines.residents["granny"][1],
                    _ => lines.residents[who][0]
                };
                SpeakLine(speaker, line);
                if (cue == 0) PetClips.Guardian(guardianAnimator, "calm", fade: .22f);
                if (cue == 1 && photoPet) photoPet.Love();
                bool guardianReply = cue == 1;
                // 12-13 (QX-N, numbers/story): A single bright accent follows the tilt, then the lead joins the front row. 建议
                if (cue == 5)
                {
                    UI.GameAudio.Play("sparkle"); UI.GameAudio.Play("chime");
                    Impact.Puff(tower.transform.position + Vector3.up * tower.LampHeight, "crystal", .85f);
                }
                if (cue == 6)
                {
                    if (photoLife) photoLife.LookAtLens(Beat);
                }
                for (float t = 0; t < span && !skip; t += Time.deltaTime)
                {
                    if (!CanShow() || !ceremonyCamera) yield break;
                    if (guardianReply && (quietStory || !photoPet || t >= .46f))
                    {
                        guardianReply = false;
                        PetClips.Guardian(guardianAnimator, "happy", fade: .18f);
                    }
                    Pose(offset + t, cue, speaker);
                    if (t == 0) endingUI.EndingCaption(line, speaker);
                    yield return null;
                }
            }
            // 12-13 (QX-N, numbers/story): Even an immediate skip takes a single picture at the final marks. 建议
            Pose(6 * Beat + WideBeat, 7, null);
            if (Session.player)
            {
                if (photoMover) photoMover.FaceTowards(photoEye, true);
                Session.player.GetComponentInChildren<Blink>()?.ForPortrait();
                if (photoLife) photoLife.PhotoPose(PhotoAct("hero").act);
            }
            if (photoPet)
            {
                photoPet.Warp(petMark);
                photoPet.Face(photoEye, 1);
                photoPet.GetComponentInChildren<Blink>()?.ForPortrait();
            }
            PetClips.Guardian(guardianAnimator, "happy", .5f);
            if (guardianAnimator && guardianAnimator.runtimeAnimatorController) guardianAnimator.Update(0);
            // Hold a consistent pose even if the ceremony was skipped mid-gesture.
            foreach (var guest in guests)
            {
                if (guest.life) guest.life.StoryLook(null, false);
                if (guest.actor) guest.actor.GetComponentInChildren<Blink>()?.ForPortrait();
                if (!guest.anim || !guest.anim.runtimeAnimatorController) continue;
                // the weight on one leg, everybody on another one
                guest.anim.Play(guest.anim.HasState(0, Animator.StringToHash("talk")) ? "talk" : "Move", 0, guest.key == "lumi" ? .24f : guest.key == "ali" ? .72f : .20f);
                guest.anim.Update(0);
                var (act, left) = PhotoAct(guest.key); if (guest.life) guest.life.PhotoPose(act, left);
            }
            // 12-13 (QX-S, save/flow): Photo failures have the same exit. Reload can retake a missing picture without paying again.
            S.world.endingPlayed = true;
            // Borrow the existing warm light only during the synchronous exposure.
            int lamp = Shader.PropertyToID("_LingmuFireLight"), tint = Shader.PropertyToID("_LingmuPoolTint");
            var oldLamp = Shader.GetGlobalVector(lamp);
            var oldTint = Shader.GetGlobalVector(tint);
            float oldFov = ceremonyCamera.fieldOfView;
            var fill = lighthouse.pos + new Vector3(.25f, 1.85f, -6.5f);
            try
            {
                ceremonyCamera.fieldOfView = oldFov * .95f;
                Shader.SetGlobalVector(lamp, new Vector4(fill.x, fill.y, fill.z, 1 / (6f * 6f)));
                Shader.SetGlobalVector(tint, new Vector4(1.40f, 1.05f, .76f, -.92f));
                S.world.endingPhotoJpeg = GameUI.CaptureEnding(ceremonyCamera);
            }
            finally
            {
                ceremonyCamera.fieldOfView = oldFov;
                Shader.SetGlobalVector(lamp, oldLamp);
                Shader.SetGlobalVector(tint, oldTint);
            }
            // 12-13 (QX-S, save/flow): The photo checkpoint has the same cancellable decision as the initial reward.
            if (!Session.TrySave())
            {
                var write = new EndingWrite(Session.TrySave);
                endingUI.EndingWriteFailed(write.Retry, write.Leave);
                while (write.Waiting && CanShow()) yield return null;
                if (!write.Saved || !CanShow()) yield break;
            }
            // 12-13 (QX-S, save/flow): A successful retake returns control directly instead of reopening the chapter finale.
            if (retake) yield break;
            // 12-13 (QX-N, numbers/story): A long save retry must not consume the two remaining beats.
            if (!CanShow()) yield break;
            if (!skip && S.world.endingPhotoJpeg != null)
            {
                endingUI.ShowEndingPhoto(() => skip = true, false);
                // 12-13 (QX-N, numbers/story): Scaled frames keep the print legible during slow captures.
                float until = Time.time + PhotoHold;
                while (!skip && CanShow() && Time.time < until) yield return null;
            }
            if (!CanShow()) yield break;
            // 12-13 (QX-N, numbers/story): Give the end card its full hold even after a save retry.
            endingUI.ShowChapterEnd(FinishEnding);
            // The page waits for the player; who puts the phone down finds the town again after a minute.
            for (float t = 0; posing && CanShow() && t < 60; t += Time.deltaTime) { Farewell(t); yield return null; }
        }

        // 12-13 (QX-S, save/flow): Before staging the result may have left the mover disabled. Release both ending-owned pauses.
        void FinishEnding()
        {
            if (endingRoutine == null && !posing) return;
            endingRoutine = null;
            try
            {
                if (!posing) return;
                Uncover();
                if (beacon) Destroy(beacon.gameObject);
                beacon = null;
                if (guardian) guardian.rotation = guardianHome;
                StoryLight = null;
                posing = false;
                if (photoLife) photoLife.StoryLook(null, false);
                photoMover = null; photoLife = null; photoPet = null;
                foreach (var guest in guests) guest.Restore();
                guests.Clear();
                if (guardian && Session && Session.Area == this) { resting = null; RestGuardian(); }
                if (ceremonyCamera) { ceremonyCamera.transform.SetPositionAndRotation(startEye, startRotation); ceremonyCamera.fieldOfView = usualFov; }
                if (ceremonyOrbit && orbitWasEnabled) { ceremonyOrbit.enabled = true; ceremonyOrbit.Snap(); }
                // 12-13 (QX-N, numbers/story): A later soup exchange must not restore a stale pre-photo camera.
                ceremonyCamera = null; ceremonyOrbit = null;
            }
            finally
            {
                if (Session && Session.Area == this)
                {
                    // 12-13 (QX-S, save/flow): Cleanup must release the clock even when a disappearing canvas cannot be closed.
                    try { if (endingUI) endingUI.CloseEnding(); }
                    finally { Session.ResumeEnding(); }
                }
                endingUI = null;
            }
        }

        // 12-13 (QX-S, save/flow): Stopping a Unity coroutine may skip disposal. The same cleanup is safe to call twice.
        void OnDisable()
        {
            // 12-13 (QX-N, numbers/story): Release interrupted conversations and escort actors on scene changes.
            StopTownStory();
            EndEscort();
            // 12-13 (QX-N, numbers/story): FinishEnding clears the frame iterator and releases both pauses even before the first frame.
            FinishEnding();
        }
    }
}
