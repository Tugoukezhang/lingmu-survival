using UnityEngine;

namespace Lingmu.World
{
    // 12-24 (Claude): what a film crew holds beside the lens: a white board that throws a little light back on the shaded side of a face. Lingmu/Toon reads it for
    // the painted people only: shade climbs part of the way back to its own colour and never above it, so nothing glows and the ground stays as dark as the
    // evening is. Used by the story scenes (TownArea) and the talks (GameUI.Talk). 建议
    internal static class FaceBoard
    {
        static readonly int Board = Shader.PropertyToID("_LingmuBoard"), Lamps = Shader.PropertyToID("_LingmuLamplight");
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void Fresh() => Away();
        internal static void Hold(Vector3 at)
        {
            float dark = Mathf.Clamp01(Shader.GetGlobalFloat(Lamps));
            Shader.SetGlobalVector(Board, new Vector4(at.x, at.y, at.z, Mathf.Lerp(.24f, .58f, dark)));
        }
        internal static void Away() => Shader.SetGlobalVector(Board, Vector4.zero);
    }
}
