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
        const float Beat = 2.6f, WideBeat = 3.4f, PhotoHold = 4f, ChapterHold = 5f;
        static readonly string[] ResidentKeys = { "granny", "ali", "lumi" };
        static readonly Vector3[] Marks = {
            new(-2.55f, 0, -3.7f), new(-1.08f, 0, -4), new(.94f, 0, -3.75f)
        };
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
        Animator photoActor;
        static readonly int Cheer = Animator.StringToHash("cheer");
        bool CanCheer => photoActor && photoActor.runtimeAnimatorController && photoActor.HasState(0, Cheer);
        CompanionActor photoPet;
        Vector3 petMark, beside;
        float heroYaw;
        internal bool DirectingLead => (posing && photoPet) || soupPet;
        bool orbitWasEnabled, posing, skip;
        Vector3 startEye, photoEye;
        Quaternion startRotation, guardianHome;
        internal float SweepPhase { get; private set; }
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
            // Each speaker arrives for their own line. Match the foot cycle to the approach duration.
            public float WalkTime => Beat * (key == "granny" ? 2f : key == "ali" ? 3f : 4f);
            public int leg = 1;
            static readonly int Speed = Animator.StringToHash("Speed");

            const float Ramp = .08f;
            Quaternion arrivalTurn;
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
                    striding = false;
                }
                var end = path[path.Count - 1]; var look = camera - end; look.y = 0;
                var facing = look.sqrMagnitude > .01f ? Quaternion.LookRotation(look) : Quaternion.LookRotation(Vector3.back);
                float turn = Mathf.SmoothStep(0, 1, (fraction - 1) * WalkTime / .52f);
                var target = Quaternion.Slerp(arrivalTurn, facing, turn);
                actor.SetPositionAndRotation(end, follow ? Quaternion.RotateTowards(actor.rotation, target, 220 * Time.deltaTime) : target);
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
                approach = Mathf.Min(length, WalkTime * (1 - Ramp) * NpcIdle.Speeds(key).run * 1.18f);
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
            posing = true; skip = false;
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
            startEye = ceremonyCamera.transform.position; startRotation = ceremonyCamera.transform.rotation;
            // Shoot across the path so the chime clears the lamp and Lumi clears the guardian.
            var look = lighthouse.pos + new Vector3(-.03f, 1, -3.45f);
            photoEye = look + new Vector3(1.93f, .89f, -4.65f);
            // 12-05 review: the hero joins the photo, front and centre, facing the camera. 建议：塔基向右 0.25、向南 4.7 米。
            var hero = Session.player;
            if (hero)
            {
                var spot = lighthouse.pos + new Vector3(.25f, 0, -4.7f);
                if (CanStand(spot)) hero.position = new Vector3(spot.x, hero.position.y, spot.z);
                photoMover = hero.GetComponent<PlayerMover>();
                photoLife = hero.GetComponentInChildren<CharacterLife>();
                photoActor = hero.GetComponentInChildren<Animator>();
                photoPet = Session.GetComponent<LeadPetFollower>()?.Actor;
                if (photoPet) petMark = photoPet.SafeNear(spot + new Vector3(1.18f, 0, .16f), photoPet.transform.position);
                heroYaw = Quaternion.LookRotation(guardian.position - hero.position).eulerAngles.y;
            }
            endingUI.BeginEnding(() => skip = true);
            Session.ResumeFor("ending setup");
        }

        // Frame the exchange from the path, follow the replies, then clear the bell for the beam.
        void Pose(float elapsed, int cue, Transform speaker)
        {
            SweepPhase = Mathf.Clamp01((elapsed - 5 * Beat) / WideBeat);
            float group = Mathf.SmoothStep(0, 1, (elapsed - 1.53f * Beat) / 1.58f);
            float wide = Mathf.SmoothStep(0, 1, Mathf.PingPong(SweepPhase * 2, 1));
            float gather = Mathf.SmoothStep(0, 1, (elapsed - 2 * Beat) / (3 * Beat));
            var focus = lighthouse.pos + Vector3.Lerp(new Vector3(1.29f, .90f, -3.25f), new Vector3(-.51f, .97f, -3.92f), group);
            var eye = focus + Vector3.Lerp(new Vector3(-.19f, .65f, -4.24f + .32f * Mathf.Clamp01(elapsed / (Beat * 2))), new Vector3(1.08f, .89f, -4.57f), group);
            eye = Vector3.Lerp(eye, photoEye, gather) + new Vector3(0, 3.6f, -5.2f) * wide;
            focus = Vector3.Lerp(focus, lighthouse.pos + new Vector3(-.03f, 1, -3.45f), gather);
            // Follow the light across the repaired span while keeping the near bank in frame.
            focus = Vector3.Lerp(focus, Vector3.Lerp(lighthouse.pos, Lantern, .34f), wide);
            StoryLight = lighthouse.pos + new Vector3(.25f, 1.85f, -6.5f);
            ceremonyCamera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(focus - eye));

            var hero = Session.player;
            Vector3 point = cue == 5 ? focus : (speaker ? speaker : guardian).position + Vector3.up;
            bool picture = cue >= 6;
            guardian.rotation = guardianHome * Quaternion.Euler(0, Mathf.Lerp(28, 0, Mathf.SmoothStep(0, 1, (elapsed - 5 * Beat) / WideBeat)), 0);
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
                float fraction = elapsed / guest.WalkTime;
                Vector3 at = talking && hero && !picture ? hero.position + Vector3.up : point;
                // A listener turns part way with the torso. The eyes and shoulders complete the turn.
                var address = Vector3.Lerp(photoEye, at, .56f);
                guest.Walk(fraction, picture ? photoEye : address, cue < 7);
                if (!guest.striding && guest.life) guest.life.StoryLook(picture ? photoEye : at, talking);
            }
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
            Stage();
            // 12-13 (QX-S, save/flow): A missing picture alone does not mean the player owes another ceremony.
            bool retake = S.world.endingPlayed;
            skip = retake;
            var lines = EndingLines.Text;
            // 12-13 (QX-N, numbers/story): Keep beats independent of actor availability. A missing speaker falls back to a caption. 建议
            bool wave = CanCheer;
            if (!skip && photoPet)
            {
                beside = photoPet.SafeNear(guardian.position + new Vector3(-.46f, 0, -.66f), petMark);
                photoPet.Warp(photoPet.SafeNear(beside + new Vector3(-.21f, 0, -.68f), petMark));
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
                if (cue >= 2 && cue <= 5)
                {
                    foreach (var guest in guests)
                    {
                        if (!guest.anim || !guest.anim.runtimeAnimatorController) continue;
                        if (guest.actor == speaker) guest.anim.CrossFadeInFixedTime("happy", .22f, 0, 0);
                        else if (!guest.striding) guest.anim.CrossFadeInFixedTime("Move", .24f, 0);
                    }
                }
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
                    if (cue == 6 && t >= 1.36f && wave)
                    {
                        photoActor.speed = 1;
                        photoActor.CrossFadeInFixedTime(Cheer, .32f, 0, 0);
                        wave = false;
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
                if (CanCheer) photoActor.Play(Cheer, 0, .125f);
                if (photoLife) photoLife.PhotoPose();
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
                guest.anim.Play("Move", 0, guest.key == "lumi" ? .32f : guest.key == "ali" ? .55f : .18f);
                guest.anim.Update(0);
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
            float closeAt = Time.time + ChapterHold;
            while (posing && CanShow() && Time.time < closeAt) yield return null;
        }

        // 12-13 (QX-S, save/flow): Before staging the result may have left the mover disabled. Release both ending-owned pauses.
        void FinishEnding()
        {
            if (endingRoutine == null && !posing) return;
            endingRoutine = null;
            try
            {
                if (!posing) return;
                SweepPhase = 0;
                if (guardian) guardian.rotation = guardianHome;
                StoryLight = null;
                posing = false;
                if (photoLife) photoLife.StoryLook(null, false);
                if (CanCheer) photoActor.CrossFadeInFixedTime("Move", .16f, 0);
                photoMover = null; photoActor = null; photoLife = null; photoPet = null;
                foreach (var guest in guests) guest.Restore();
                guests.Clear();
                if (guardian && Session && Session.Area == this) { resting = null; RestGuardian(); }
                if (ceremonyCamera) ceremonyCamera.transform.SetPositionAndRotation(startEye, startRotation);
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
