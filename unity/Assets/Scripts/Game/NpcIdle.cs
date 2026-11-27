// A town resident: applies unified Ghibli gouache shading + blinking, plays its idle clip from its own phase,
// turns smoothly toward an approaching player, and plays a warm greeting wave when the player steps up.
using UnityEngine;

namespace Lingmu.Game
{
    public class NpcIdle : MonoBehaviour
    {
        public float notice = 3.6f;
        Quaternion home;
        Animator anim;
        bool greeted;
        float nextGreet;

        void Start()
        {
            home = transform.rotation;
            Lingmu.World.SolidBody.Add(gameObject, 0.32f);
            Lingmu.World.Toon.Apply(gameObject, "npc_" + name);
            anim = GetComponentInChildren<Animator>();
            if (anim && anim.runtimeAnimatorController)
                anim.Play(0, 0, Mathf.Repeat(transform.position.x * 0.37f + transform.position.z * 0.11f, 1f));
        }

        void Update()
        {
            var s = GameSession.I;
            var want = home;
            if (s && s.player)
            {
                var d = s.player.position - transform.position; d.y = 0;
                float dist = d.magnitude;
                if (dist < notice && d.sqrMagnitude > 0.01f)
                {
                    want = Quaternion.LookRotation(d) * Quaternion.Inverse(Quaternion.LookRotation(home * Vector3.forward)) * home;
                    if (!greeted && Time.time >= nextGreet && anim && anim.runtimeAnimatorController && anim.HasState(0, Animator.StringToHash("happy")))
                    {
                        greeted = true;
                        nextGreet = Time.time + 8f;
                        anim.CrossFadeInFixedTime("happy", 0.18f, 0);
                    }
                }
                else if (dist > notice + 0.8f)
                {
                    greeted = false;
                }
            }
            transform.rotation = Quaternion.Slerp(transform.rotation, want, 1 - Mathf.Exp(-Time.deltaTime * 4.5f));
        }
    }
}
