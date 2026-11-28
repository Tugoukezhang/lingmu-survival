// One wind for the grass and the trees (Shaders/LingmuGrass.shader, LingmuFoliage.shader read the global _LingmuWind).
// The islands keep their usual breeze; the 「乘风」 battle arena turns it to the battle's wind and leans the grass along it,
// so the player reads the wind off the grass before every shot. Clear() gives the islands their own breeze back.
using UnityEngine;

namespace Lingmu.World
{
    public static class WindField
    {
        static readonly int Id = Shader.PropertyToID("_LingmuWind");

        // dir: across the ground (world x, z); lean: how far the grass tips stay bent along it (m); gusts: wave strength ×
        public static void Set(Vector2 dir, float lean, float gusts) =>
            Shader.SetGlobalVector(Id, dir.sqrMagnitude > 1e-4f ? new Vector4(dir.normalized.x, dir.normalized.y, lean, gusts) : Vector4.zero);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Clear() => Shader.SetGlobalVector(Id, Vector4.zero);
    }
}
