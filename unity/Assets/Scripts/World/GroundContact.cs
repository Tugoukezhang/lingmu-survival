// 12-06 (质感大修, owner: "人物没在地上走，给我的感觉是飘的"): the movers (PlayerMover, CompanionActor, WildPet, the town
// walkers) keep every character at one fixed height, while the island top rolls up to ±8 cm (IslandTerrain.BakeHeights)
// and the contact shadow follows the real ground. Over a dip the feet hung above their own shadow; on a bump they sank
// into the turf. This lifts or lowers the visible model, never the logical root, to the same ground the shadow uses
// (the pier deck, or the island surface), so feet, shadow and grass meet. Positions the rules and tests read are unchanged.
using UnityEngine;
using Lingmu.Game;

namespace Lingmu.World
{
    [DefaultExecutionOrder(170)]   // after the movers' Update, before ContactShadow (180) places the blob
    public sealed class GroundContact : MonoBehaviour
    {
        const float Reach = .20f;   // 建议: only a character standing on the ground snaps (not one on a cushion or a bed)
        static IslandTerrain island; static OutdoorWeather weather; static int sceneOf = -1;
        Transform root;
        Vector3 lastSet; float applied; bool placed;

        public static void Add(GameObject model)
        {
            if (!model || model.GetComponent<GroundContact>()) return;
            model.AddComponent<GroundContact>();
        }

        void Start()
        {
            var mover = GetComponentInParent<Player.PlayerMover>();
            var pet = GetComponentInParent<CompanionActor>();
            var wild = GetComponentInParent<WildPet>();
            root = mover ? mover.transform : pet ? pet.transform : wild ? wild.transform : transform.parent ? transform.parent : transform;
        }

        // The same ground ContactShadow lays its blob on: the pier deck, else the island surface; false off the island.
        internal static bool GroundAt(Vector3 p, out float y)
        {
            y = 0;
            var session = GameSession.I;
            if (!session || session.indoor) return false;
            int scene = session.gameObject.scene.handle;
            if (scene != sceneOf || (!weather && Time.frameCount % 30 == 0))
            {
                sceneOf = scene;
                weather = session.GetComponent<OutdoorWeather>();
                island = FindAnyObjectByType<IslandTerrain>();
            }
            if (!weather) return false;
            if (weather.OnDeck(p, out y)) return true;
            if (island && p.x >= 0 && p.x < island.Cols && -p.z >= 0 && -p.z < island.Rows)
            { y = island.FootHeightAt(p.x, -p.z); return true; }
            return false;
        }

        // 12-13 (QU, review round 10): Settle the visible feet after movement and before ContactShadow and coroutine captures.
        void Update()
        {
            if (!root) return;
            var t = transform;
            // A mover that rewrote the model's local position this frame already removed last frame's lift.
            var local = t.localPosition;
            bool rewritten = !placed || (local - lastSet).sqrMagnitude > 1e-10f;
            float want = 0;
            var p = root.position;
            if (GroundAt(p, out float ground) && Mathf.Abs(ground - p.y) < Reach) want = ground - p.y;
            // ease across the deck's edge instead of popping by its few centimetres
            float next = placed ? Mathf.Lerp(applied, want, 1 - Mathf.Exp(-Time.deltaTime * 18)) : want;
            float delta = rewritten ? next : next - applied;
            if (Mathf.Abs(delta) > 1e-6f)
            {
                var worldUp = Vector3.up * delta;
                t.localPosition = local + (t.parent ? t.parent.InverseTransformVector(worldUp) : worldUp);
            }
            applied = next; lastSet = t.localPosition; placed = true;
        }
    }
}
