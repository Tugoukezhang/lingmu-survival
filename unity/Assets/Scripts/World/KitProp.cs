// For scenes saved by the editor: the scene keeps the name of the piece, the mesh arrives when it starts (like RockView).
using UnityEngine;

namespace Lingmu.World
{
    public sealed class KitProp : MonoBehaviour
    {
        public string piece;
        public Material paint;                                       // instead of the kit's own sheet, for example the glowing glass of a lantern
        void Awake()
        {
            if (string.IsNullOrEmpty(piece)) return;
            var r = KitMesh.Dress(gameObject, piece); if (paint) r.sharedMaterial = paint;
        }
    }
}
