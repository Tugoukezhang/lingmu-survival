// 12-05 (polish): a resident's feet, conversation marker and greeting all travel together.
using Lingmu.Rules;
using Lingmu.World;
using UnityEngine;

namespace Lingmu.Game
{
    [DefaultExecutionOrder(-10)]
    public class NpcIdle : MonoBehaviour
    {
        const float Pace = .82f;
        static readonly int Speed = Animator.StringToHash("Speed");
        TownArea.Waypoint[] path;
        TownArea town;
        Spot talk;
        Animator anim;
        WorldTag bubble;
        int corner, destination, lastClock, move, wave, fidget;
        float nextFidget, gestureUntil;
        bool nearby, greeting;

        internal void SetRoute(Spot spot, TownArea area, TownArea.Waypoint[] waypoints)
        {
            talk = spot; town = area; path = waypoints;
        }

        int Stop(int clock)
        {
            lastClock = clock;
            string place = TownArea.ScheduledPlace(talk.key, clock);
            for (int i = 0; i < path.Length; i++) if (path[i].place == place) return i;
            return 0;   // 12-05 (polish): Ali's workbench is on his porch, the first point of his path.
        }

        void Start()
        {
            if (talk == null || !town.walk) { enabled = false; return; }
            SolidBody.Add(gameObject, .32f);
            Toon.Apply(gameObject, "npc_" + talk.key);
            // 12-13 (G5c): townsfolk are placed by the scene builder, not ModelLibrary.Place, so they never got Blink; hook it after the
            // toon materials (Blink copies them). Granny has no closed-eye texture: her painted eyes are already smiling shut.
            Blink.Add(gameObject, ModelLibrary.Get ? ModelLibrary.Get.Find("npc_" + talk.key)?.eyesClosed : null);
            anim = GetComponentInChildren<Animator>();
            if (anim && !anim.runtimeAnimatorController) anim = null;
            move = State("Move"); wave = State("greet_01", "happy", "wave"); fidget = State("look_around", "look_around_01", "idle_02");
            corner = destination = Stop(GameSession.I.S.clock);
            var at = path[corner];
            // 12-05 (polish): on entry they're already at today's post. Only a clock change sends them walking.
            if (town.walk.FootFits(at.pos)) transform.SetPositionAndRotation(at.pos, at.facing);
            talk.pos = transform.position;
            if (move != 0) anim.Play(move, 0, Mathf.Repeat(talk.pos.x * .37f + talk.pos.z * .11f, 1));
            nextFidget = Time.time + Random.Range(7f, 14f);
        }

        int State(params string[] names)
        {
            if (anim)
                foreach (var clip in names)
                {
                    int id = Animator.StringToHash(anim.GetLayerName(0) + "." + clip);
                    if (anim.HasState(0, id)) return id;
                }
            return 0;
        }

        void Update()
        {
            var session = GameSession.I;
            if (!session || !session.player) return;
            if (lastClock != session.S.clock) destination = Stop(session.S.clock);
            var toward = session.player.position - transform.position; toward.y = 0;
            bool close = toward.sqrMagnitude <= 9f, paused = session.Clock.Paused;
            if (gestureUntil > 0 && (paused || Time.time >= gestureUntil)) EndGesture();
            if (!paused && close && !nearby && town.TryCue(talk.key, 40f))
            {
                gestureUntil = Time.time + 2.6f; greeting = true;
                if (!bubble) bubble = WorldTag.Bubble(transform, 1.30f);
                bubble.SetMood(TownLines.Greeting(session.S, talk.key), PropFx.Cream);
                if (wave != 0) anim.CrossFadeInFixedTime(wave, .16f, 0, 0);
            }
            nearby = close;
            bool moving = false;
            if (greeting || (paused && close && Player.OrbitCamera.Close))
            {
                if (toward.sqrMagnitude > .001f) Turn(Quaternion.LookRotation(toward));
            }
            else if (!paused) moving = Walk();
            if (anim) anim.SetFloat(Speed, moving ? 1f : 0f);
            talk.pos = transform.position;
        }

        bool Walk()
        {
            var here = transform.position;
            if (here == path[corner].pos && corner != destination) corner += corner < destination ? 1 : -1;
            var stop = path[corner];
            if (here == stop.pos)
            {
                Turn(stop.facing);
                if (fidget != 0 && gestureUntil == 0 && Time.time >= nextFidget)
                {
                    anim.CrossFadeInFixedTime(fidget, .25f, 0, 0);
                    gestureUntil = Time.time + 1.8f; nextFidget = Time.time + Random.Range(14f, 24f);
                }
                return false;
            }
            if (gestureUntil > 0) EndGesture();
            var next = Vector3.MoveTowards(here, stop.pos, Pace * Time.deltaTime);
            if (!town.walk.FootFits(next)) return false;
            Turn(Quaternion.LookRotation(stop.pos - here));
            transform.position = next;
            return true;
        }

        void EndGesture()
        {
            if (greeting && bubble) bubble.SetMood(null, PropFx.Cream);
            greeting = false; gestureUntil = 0;
            if (move != 0 && anim.GetCurrentAnimatorStateInfo(0).fullPathHash != move)
                anim.CrossFadeInFixedTime(move, .18f, 0);
        }

        void Turn(Quaternion want) => transform.rotation = Quaternion.Slerp(transform.rotation, want, 1 - Mathf.Exp(-Time.deltaTime * 5f));
    }
}
