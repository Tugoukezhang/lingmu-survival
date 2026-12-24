// 12-05 (polish): a resident's feet, conversation marker and greeting all travel together.
using Lingmu.Rules;
using Lingmu.World;
using UnityEngine;

namespace Lingmu.Game
{
    [DefaultExecutionOrder(-10)]
    public class NpcIdle : MonoBehaviour
    {
        static readonly int Speed = Animator.StringToHash("Speed");
        TownArea.Waypoint[] path;
        TownArea town;
        Spot talk;
        Animator anim;
        WorldTag bubble;
        int corner, destination, lastClock, move, wave, fidget;
        float nextFidget, gestureUntil;
        bool nearby, greeting;
        // 12-13 (QX-H, characters): Share the live speaker identity and keep each person's calibrated stride.
        public bool Speaking { get; private set; }
        float travel;
        Player.PlayerMover hero;
        internal Transform Listener => hero && hero.model ? hero.model : null;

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
            // 12-13 (QX-H, characters): Register the resident after Toon and Blink have bound the materials.
            CharacterLife.Bind(anim, transform, null, this);
            if (anim) GroundContact.Add(anim.gameObject);   // on top of the paving stones, not in them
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
            // 12-13 (QX-H, characters): Do not animate the other residents when the dialogue camera cuts in.
            if (!hero) hero = session.player.GetComponent<Player.PlayerMover>();
            Speaking = close && hero && hero.Speaker == transform;
            travel = 0;
            if (gestureUntil > 0 && (paused || Time.time >= gestureUntil)) EndGesture();
            if (!paused && close && !nearby && town.TryCue(talk.key, 40f))
            {
                gestureUntil = Time.time + 2.6f; greeting = true;
                if (!bubble) bubble = WorldTag.Bubble(transform, 1.30f);
                var line = TownLines.Greeting(session.S, talk.key);
                bubble.SetMood(line, PropFx.Cream);
                var life = GetComponentInChildren<CharacterLife>();
                if (life) life.Greet(line, gestureUntil);
                if (!(life && life.Play(HandAct.Wave, 2.1f)) && wave != 0) anim.CrossFadeInFixedTime(wave, .16f, 0, 0);
            }
            nearby = close;
            bool moving = false;
            // 12-13 (QX-H, characters): At a stop, face a visitor inside the town's talk radius without holding up a patrol. 建议
            bool receiving = !paused && corner == destination && transform.position == path[corner].pos &&
                toward.sqrMagnitude <= (70f / GameSession.PxPerMeter) * (70f / GameSession.PxPerMeter);
            if (greeting || Speaking || receiving)
            {
                if (toward.sqrMagnitude > .001f) Turn(Quaternion.LookRotation(toward));
            }
            else if (!paused) moving = Walk();
            // 12-13 (QX-H, characters): Blend without changing schedules. Play gestures at normal speed. 建议
            if (anim) SetPace(anim, talk.key, moving ? travel : 0, true);
            talk.pos = transform.position;
        }

        // 12-22 (Claude): Everyone has a walk and a run of their own (tools/blender/hero_gait.py FOLK, same numbers). The old
        // walks covered so little ground that a patrol was played mostly from the old run: bent double, arms straight ahead.
        static readonly Gait[] Granny = { new(0, 0, 368), new(1, .58f, 34), new(2, 1.15f, 26) },
            Ali = { new(0, 0, 368), new(1, .86f, 32), new(2, 2.4f, 22) },
            Lumi = { new(0, 0, 368), new(1, .82f, 32), new(2, 1.9f, 22) },
            Other = { new(0, 0, 368), new(1, .377f, 56), new(2, .910f, 30) };
        internal static Gait[] Gaits(string key) => key switch { "granny" => Granny, "ali" => Ali, "lumi" => Lumi, _ => Other };
        // Metres a second for somebody who is expected at the ceremony.
        internal static float Hurry(string key) => key switch { "granny" => .80f, "ali" => 1.81f, "lumi" => 1.40f, _ => 1.07f };

        internal static void SetPace(Animator actor, string key, float speed, bool smooth)
        {
            var set = Gaits(key);
            float want = Gait.Blend(set, speed);
            float param = smooth ? Mathf.MoveTowards(actor.GetFloat(Speed), want, Time.deltaTime * 14) : want;
            actor.SetFloat(Speed, param);
            actor.speed = speed > 0 ? Mathf.Clamp(speed / Mathf.Max(.01f, Gait.Pace(set, param)), .55f, 1.35f) : 1;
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
            // 12-13 (QX-H, characters): Rotate before translating through a sharp corner. Ease out on the last step. 建议
            var heading = Quaternion.LookRotation(stop.pos - here);
            Turn(heading);
            if (Quaternion.Angle(transform.rotation, heading) > 60 || Time.deltaTime <= 0) return false;
            var next = Vector3.MoveTowards(here, stop.pos, Gaits(talk.key)[1].speed * Time.deltaTime);
            if (!town.walk.FootFits(next)) return false;
            travel = Vector3.Distance(here, next) / Time.deltaTime;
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

        // 12-13 (QX-H, characters): A bounded turn avoids the long tail of an asymptotic rotation. 建议
        // 12-24 (Claude): at 430 degrees a second a body flicked round like a weathercock. It gathers way, turns, and settles; the boots step along (Footing).
        float turning;
        void Turn(Quaternion want)
        {
            float left = Quaternion.Angle(transform.rotation, want), dt = Time.deltaTime;
            turning = left < .2f ? 0 : Mathf.MoveTowards(turning, Mathf.Min(230, 34 + 5.2f * left), dt * 900);
            transform.rotation = left < .2f ? want : Quaternion.RotateTowards(transform.rotation, want, dt * Mathf.Max(24, turning));
        }
    }
}
