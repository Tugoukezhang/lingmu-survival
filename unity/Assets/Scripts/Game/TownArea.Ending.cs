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
        // 建议：每句 2.6 秒，居民在前四句内到齐；合影 4 秒、章末 5 秒。四位居民时共 35 秒。
        const float Beat = 2.6f, PhotoHold = 4f, ChapterHold = 5f;
        static readonly string[] ResidentKeys = { "granny", "ali", "lumi", "innkeeper" };
        // 建议站位（米），相对塔基，南边为面向相机的合影前排。
        static readonly Vector3[] Marks = {
            new(-2.4f, 0, -3.4f), new(-.7f, 0, -3.8f), new(1.2f, 0, -3.6f), new(2.6f, 0, -3.2f)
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
        bool orbitWasEnabled, posing, skip;
        Vector3 startEye, photoEye;
        Quaternion startRotation, photoRotation;
        Coroutine endingRoutine;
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
            if (Time.unscaledTime < happyUntil) return;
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
            resting = null; happyUntil = Time.unscaledTime + 1.2f;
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
            public Animator anim;
            // 12-13 (QX-H, characters): Restore the patrol clock even if the player skips the entire ceremony.
            float previousRate;
            public bool patrolling, striding;
            public Vector3 origin;
            public Quaternion rotation;
            public List<Vector3> path;
            public float length, before;
            public int leg = 1;
            static readonly int Speed = Animator.StringToHash("Speed");

            // 12-05 review: the last leg could stop a rounding error short of the end, so residents kept facing the tower
            // (backs to the camera) in the ceremony and in the photo. Arrival is now explicit; then they turn to the camera.
            // 建议：转身占走路时长的 12%（约 1.2 秒）。
            const float TurnShare = .12f;
            Quaternion arrivalTurn;
            public void Walk(float fraction, Vector3 camera)
            {
                if (fraction < 1)
                {
                    float distance = length * fraction;
                    while (leg < path.Count - 1 && distance >= before + Vector3.Distance(path[leg - 1], path[leg]))
                    {
                        before += Vector3.Distance(path[leg - 1], path[leg]); leg++;
                    }
                    var a = path[leg - 1]; var b = path[leg];
                    actor.position = Vector3.MoveTowards(a, b, distance - before);
                    if ((b - a).sqrMagnitude > 1e-6f) actor.rotation = arrivalTurn = Quaternion.LookRotation(b - a);
                    return;
                }
                // 12-13 (QX-H, characters): Finish in the relaxed part of Lumi's new idle, away from her broad gesture. 建议
                if (striding)
                {
                    NpcIdle.SetPace(anim, key, 0, false);
                    if (key == "lumi") anim.Play("Move", 0, .32f);
                    striding = false;
                }
                var end = path[path.Count - 1]; var look = camera - end; look.y = 0;
                var facing = look.sqrMagnitude > .01f ? Quaternion.LookRotation(look) : Quaternion.LookRotation(Vector3.back);
                float turn = Mathf.SmoothStep(0, 1, (fraction - 1) / TurnShare);
                actor.SetPositionAndRotation(end, Quaternion.Slerp(arrivalTurn, facing, turn));
            }

            public void Begin()
            {
                origin = actor.position; rotation = arrivalTurn = actor.rotation;
                routine = actor.GetComponent<NpcIdle>(); patrolling = routine && routine.enabled;
                if (routine) routine.enabled = false;
                for (int i = 1; i < path.Count; i++) length += Vector3.Distance(path[i - 1], path[i]);
                anim = actor.GetComponentInChildren<Animator>();
                if (!anim || !anim.runtimeAnimatorController) return;
                // 12-13 (QX-H, characters): A visiting innkeeper can join the photo without owning a town patrol.
                if (!routine && key == "innkeeper") CharacterLife.Bind(anim, actor, null, null);
                foreach (var p in anim.parameters)
                    if (p.nameHash == Speed && p.type == AnimatorControllerParameterType.Float)
                    {
                        // 12-13 (QX-H, characters): Match this guest's actual path length and existing arrival time. 建议
                        previousRate = anim.speed;
                        anim.Play("Move", 0);
                        NpcIdle.SetPace(anim, key, length / (4 * Beat), false);
                        striding = true; break;
                    }
            }

            public void Restore()
            {
                if (!actor) return;
                actor.SetPositionAndRotation(origin, rotation);
                // 12-13 (QX-H, characters): A posed guest must never resume a slowed or accelerated idle.
                if (striding && anim) anim.SetFloat(Speed, 0);
                if (anim && previousRate > 0) anim.speed = previousRate;
                if (routine) routine.enabled = patrolling;
            }
        }

        public void ShowEnding(bool saved)
        {
            if (endingRoutine != null) return;
            Session.PauseFor("ending setup"); // Bridging the result and the scene shot also covers 23:59.
            endingRoutine = StartCoroutine(Ceremony(saved));
        }

        void Stage()
        {
            posing = true; skip = false;
            var inn = GameObject.Find("B11_npc_innkeeper") ?? GameObject.Find("npc_innkeeper") ?? GameObject.Find("innkeeper");
            if (inn && inn.scene == gameObject.scene) residents[3] = inn.transform;
            for (int i = 0; i < residents.Length; i++)
            {
                if (!residents[i]) continue;
                var guest = new Guest { key = ResidentKeys[i], actor = residents[i],
                    path = Approach(residents[i].position, lighthouse.pos + Marks[i]) };
                guest.Begin(); guests.Add(guest);
            }
            guardian.position = guardianSpot.pos; resting = null; happyUntil = 0;
            PetClips.Guardian(guardianAnimator, "sit_tame");
            ceremonyCamera = Camera.main;
            ceremonyOrbit = ceremonyCamera.GetComponent<OrbitCamera>();
            orbitWasEnabled = ceremonyOrbit && ceremonyOrbit.enabled;
            if (ceremonyOrbit) ceremonyOrbit.enabled = false;
            startEye = ceremonyCamera.transform.position; startRotation = ceremonyCamera.transform.rotation;
            var look = lighthouse.pos + new Vector3(0, LighthouseView.ModelHeight * .40f, -1.4f);
            // 建议：焦点为塔高的 40%、向南 1.4 米；相机自焦点右 1.25、上 2.6、南 10 米。
            photoEye = look + new Vector3(1.25f, 2.6f, -10);
            photoRotation = Quaternion.LookRotation(look - photoEye);
            // 12-05 review: the hero joins the photo, front and centre, facing the camera. 建议：塔基向右 0.25、向南 4.7 米。
            var hero = Session.player;
            if (hero)
            {
                var spot = lighthouse.pos + new Vector3(.25f, 0, -4.7f);
                if (CanStand(spot)) hero.position = new Vector3(spot.x, hero.position.y, spot.z);
                hero.GetComponent<PlayerMover>()?.FaceTowards(photoEye, true);
            }
            endingUI.BeginEnding(() => skip = true);
            Session.ResumeFor("ending setup");
        }

        void Pose(float elapsed)
        {
            float k = Mathf.SmoothStep(0, 1, elapsed / Beat);
            ceremonyCamera.transform.SetPositionAndRotation(Vector3.Lerp(startEye, photoEye, k), Quaternion.Slerp(startRotation, photoRotation, k));
            foreach (var guest in guests) guest.Walk(elapsed / (4 * Beat), photoEye);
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
            float start = Time.unscaledTime;
            int last = -1, count = lines.celebration.Length + guests.Count + 1;
            bool calming = false;
            while (!skip)
            {
                float elapsed = Time.unscaledTime - start;
                int cue = Mathf.FloorToInt(elapsed / Beat);
                if (cue >= count) break;
                Pose(elapsed);
                if (!calming && elapsed >= (count - 1) * Beat - 1.5f)
                {
                    PetClips.Guardian(guardianAnimator, "calm"); calming = true;
                }
                if (cue != last)
                {
                    last = cue; int speaker = cue - lines.celebration.Length;
                    if (speaker < 0) endingUI.EndingCaption(lines.celebration[cue]);
                    else if (speaker < guests.Count)
                    {
                        var g = guests[speaker];
                        endingUI.EndingCaption(EndingLines.Pick(lines.residents[g.key], S.world.endingPhotoDay), g.actor);
                    }
                    else
                    {
                        PetClips.Guardian(guardianAnimator, "happy");
                        // 12-05 review: its spoken thanks (lighthouse.json boss_calm, last line) lands here, in its own bubble.
                        var calm = Lighthouse.Text.boss_calm;
                        endingUI.EndingCaption(calm.Length > 0 ? calm[calm.Length - 1] : EndingLines.Pick(lines.guardian, S.world.endingPhotoDay), guardian);
                    }
                }
                yield return null;
            }
            // Even an immediate skip takes the same photograph at the final marks, once, everyone turned to the camera.
            Pose(5 * Beat);
            PetClips.Guardian(guardianAnimator, "happy", .5f);
            if (guardianAnimator && guardianAnimator.runtimeAnimatorController) guardianAnimator.Update(0);
            // 12-13 (QX-H, characters): Normal playback and immediate skip must photograph Lumi at the same relaxed pose. 建议
            foreach (var guest in guests)
            {
                if (!guest.anim || !guest.anim.runtimeAnimatorController) continue;
                if (guest.key == "lumi") guest.anim.Play("Move", 0, .32f);
                guest.anim.Update(0);
            }
            // 12-13 (QX-S, save/flow): Photo failures have the same exit. Reload can retake a missing picture without paying again.
            S.world.endingPlayed = true;
            S.world.endingPhotoJpeg = GameUI.CaptureEnding(ceremonyCamera);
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
            float deadline = start + 40;
            if (!skip && S.world.endingPhotoJpeg != null)
            {
                endingUI.ShowEndingPhoto(() => skip = true, false);
                float until = Mathf.Min(Time.unscaledTime + PhotoHold, deadline - ChapterHold);
                while (!skip && Time.unscaledTime < until) yield return null;
            }
            endingUI.ShowChapterEnd(FinishEnding);
            float closeAt = Mathf.Min(Time.unscaledTime + ChapterHold, deadline);
            while (posing && Time.unscaledTime < closeAt) yield return null;
        }

        // 12-13 (QX-S, save/flow): Before staging the result may have left the mover disabled. Release both ending-owned pauses.
        void FinishEnding()
        {
            if (endingRoutine == null && !posing) return;
            endingRoutine = null;
            try
            {
                if (!posing) return;
                posing = false;
                foreach (var guest in guests) guest.Restore();
                guests.Clear();
                if (guardian && Session && Session.Area == this) { resting = null; RestGuardian(); }
                if (ceremonyCamera) ceremonyCamera.transform.SetPositionAndRotation(startEye, startRotation);
                if (ceremonyOrbit && orbitWasEnabled) { ceremonyOrbit.enabled = true; ceremonyOrbit.Snap(); }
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
            if (endingRoutine != null) StopCoroutine(endingRoutine);
            FinishEnding();
        }
    }
}
