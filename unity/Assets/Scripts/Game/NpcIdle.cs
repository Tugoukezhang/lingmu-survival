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
        // 12-25 (Claude): the same walk serves in town and for a visit at the hero's home; whose ground, whose timetable and whose words come from outside
        IslandWalkMap ground; System.Func<string, float, bool> cue; System.Func<int, string> place; System.Func<string> hello; bool visiting;
        Spot talk;
        Animator anim;
        WorldTag bubble;
        Performance stage; CharacterLife life;
        int corner, destination, lastClock, move;
        float gestureUntil;
        bool nearby, greeting;
        // 12-13 (QX-H, characters): Share the live speaker identity and keep each person's calibrated stride.
        public bool Speaking { get; private set; }
        float travel;
        Player.PlayerMover hero;
        internal Transform Listener => hero && hero.model ? hero.model : null;

        internal void SetRoute(Spot spot, TownArea area, TownArea.Waypoint[] waypoints)
        {
            talk = spot; path = waypoints;
            ground = area.walk; cue = area.TryCue; place = clock => TownArea.ScheduledPlace(spot.key, clock); hello = () => TownLines.Greeting(GameSession.I.S, spot.key);
        }

        // Somebody who comes to see the hero: enters at way[start] and goes where `where` says.
        internal void Visit(Spot spot, IslandWalkMap map, TownArea.Waypoint[] way, int start, System.Func<int, string> where, System.Func<string, float, bool> may, System.Func<string> greeting)
        {
            talk = spot; path = way; ground = map; place = where; cue = may; hello = greeting; visiting = true; corner = destination = start;
        }

        // The person outside the town: the library's model in the measure and the place of the town scene (Editor/LingmuScenes: turned round inside a holder).
        internal static NpcIdle Create(string key, Transform parent, Vector3 at)
        {
            var e = ModelLibrary.Get ? ModelLibrary.Get.Find("npc_" + key) : null; if (e == null || !e.model) return null;
            var (size, off) = key switch { "granny" => (1.2851f, new Vector3(-.005f, 0, -.001f)), "ali" => (1.3034f, new Vector3(-.002f, 0, -.119f)), _ => (1.3257f, new Vector3(.008f, 0, -.045f)) };
            var holder = new GameObject("visitor_" + key).transform; holder.SetParent(parent, false); holder.position = at;
            var model = Instantiate(e.model, holder); model.name = "model";
            model.transform.SetLocalPositionAndRotation(off, Quaternion.Euler(0, 180, 0)); model.transform.localScale = Vector3.one * size;
            var anim = model.GetComponentInChildren<Animator>(); if (!anim) anim = model.AddComponent<Animator>();
            anim.runtimeAnimatorController = e.animator; anim.applyRootMotion = false;
            ContactShadow.Add(model);
            return holder.gameObject.AddComponent<NpcIdle>();
        }

        // One line over the head with a gesture, now.
        internal void Say(string line, HandAct act)
        {
            gestureUntil = Time.time + 2.6f; greeting = true;
            if (!bubble) bubble = WorldTag.Bubble(transform, 1.30f);
            bubble.SetMood(line, PropFx.Cream);
            if (life) { life.Greet(line, gestureUntil); life.Play(act, 2.1f); }
        }

        int Stop(int clock)
        {
            lastClock = clock;
            string where = place(clock);
            for (int i = 0; i < path.Length; i++) if (path[i].place == where) return i;
            return visiting ? destination : 0;   // 12-05 (polish): Ali's workbench is on his porch, the first point of his path.
        }

        void Start()
        {
            if (talk == null || !ground) { enabled = false; return; }
            SolidBody.Add(gameObject, .32f);
            Toon.Apply(gameObject, "npc_" + talk.key);
            // 12-13 (G5c): townsfolk are placed by the scene builder, not ModelLibrary.Place, so they never got Blink; hook it after the
            // toon materials (Blink copies them). Granny has no closed-eye texture: her painted eyes are already smiling shut.
            Blink.Add(gameObject, ModelLibrary.Get ? ModelLibrary.Get.Find("npc_" + talk.key)?.eyesClosed : null);
            anim = GetComponentInChildren<Animator>();
            if (anim && !anim.runtimeAnimatorController) anim = null;
            move = State("Move"); stage = new Performance(anim);
            // 12-13 (QX-H, characters): Register the resident after Toon and Blink have bound the materials.
            life = CharacterLife.Bind(anim, transform, null, this);
            if (anim) GroundContact.Add(anim.gameObject);   // on top of the paving stones, not in them
            destination = Stop(GameSession.I.S.clock); if (!visiting) corner = destination;
            var at = path[corner];
            // 12-05 (polish): on entry they're already at today's post. Only a clock change sends them walking.
            if (ground.FootFits(at.pos)) transform.SetPositionAndRotation(at.pos, visiting && corner != destination ? Quaternion.LookRotation(path[corner + 1].pos - at.pos) : at.facing);
            talk.pos = transform.position;
            if (move != 0) anim.Play(move, 0, Mathf.Repeat(talk.pos.x * .37f + talk.pos.z * .11f, 1));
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
            if (!paused && close && !nearby && cue(talk.key, 40f)) Say(hello(), HandAct.Wave);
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
            if (anim) { SetPace(anim, talk.key, moving ? travel : 0, true); stage.Drive(moving, greeting || Speaking || receiving || life && life.Attended, !paused, Time.deltaTime); }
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
            float param = smooth ? Mathf.MoveTowards(actor.GetFloat(Speed), want, Time.deltaTime * 8) : want;
            actor.SetFloat(Speed, param);
            actor.speed = speed > 0 ? Mathf.Clamp(speed / Mathf.Max(.01f, Gait.Pace(set, param)), .55f, 1.35f) : 1;
        }

        // A scene has the actor for itself, and gives it back in the blend tree.
        internal static void Attend(Animator actor, float fade = .4f) { if (actor && actor.HasState(0, Animator.StringToHash("talk"))) actor.CrossFadeInFixedTime("talk", fade, 0, 0); }
        void OnDisable() => stage?.Forget();

        bool Walk()
        {
            var here = transform.position;
            if (here == path[corner].pos && corner != destination) corner += corner < destination ? 1 : -1;
            var stop = path[corner];
            if (here == stop.pos)
            {
                Turn(stop.facing);
                return false;
            }
            if (gestureUntil > 0) EndGesture();
            // 12-13 (QX-H, characters): Rotate before translating through a sharp corner. Ease out on the last step. 建议
            var heading = Quaternion.LookRotation(stop.pos - here);
            Turn(heading);
            if (Quaternion.Angle(transform.rotation, heading) > 60 || Time.deltaTime <= 0) return false;
            var next = Vector3.MoveTowards(here, stop.pos, Gaits(talk.key)[1].speed * Time.deltaTime);
            if (!ground.FootFits(next)) return false;
            travel = Vector3.Distance(here, next) / Time.deltaTime;
            transform.position = next;
            return true;
        }

        void EndGesture()
        {
            if (greeting && bubble) bubble.SetMood(null, PropFx.Cream);
            greeting = false; gestureUntil = 0;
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
