// 2026-12-25 (Claude): he used to fish with the butterfly net. This is a real rod of bamboo (tools/kit/tackle.py): it goes back over the shoulder and out with a
// flick, nods a little while the float waits, and bends towards whoever pulls at the line. PlayerMover holds it, Game/FishingLine tells it who pulls. 建议
using UnityEngine;

namespace Lingmu.World
{
    internal sealed class FishingRod : MonoBehaviour
    {
        const float Stiff = .24f, Long = 1.06f;      // it bends above the reel; there the line leaves it
        KitMesh.Corner[] rest, bent; Mesh mesh; float born, reeled = -1, force, shown, toldAt = -9; Vector3 drawn;
        internal static FishingRod Held { get; private set; }
        internal Vector3 TipLocal { get; private set; } = Vector3.up * Long;

        internal static GameObject Make(Transform parent)
        {
            if (!KitMesh.Read("rod_0", out var corners, out var index, out int faces, out var box)) return null;
            var g = new GameObject("tool_rod"); g.transform.SetParent(parent, false); box.Expand(.9f);
            var r = g.AddComponent<FishingRod>(); r.rest = corners; r.bent = (KitMesh.Corner[])corners.Clone(); r.born = Time.time; Held = r;
            r.mesh = KitMesh.Make("rod", corners, corners.Length, index, faces, box, true); r.mesh.MarkDynamic(); r.mesh.hideFlags = HideFlags.DontSave;
            g.AddComponent<MeshFilter>().sharedMesh = r.mesh; g.AddComponent<MeshRenderer>().sharedMaterial = KitMesh.Solid; return g;
        }

        // Every frame while the line is out: where it runs to and how hard it pulls (0..1).
        internal void Pull(Vector3 towards, float strength) { drawn = towards; force = strength; toldAt = Time.time; }
        internal void Reel() { reeled = Time.time; force = .9f; }

        // The hand has it, the water draws it: whatever the wrist does, it leans out over the water, a little to his own side so that it stays off his face.
        internal void Lean(Vector3 face)
        {
            float now = Time.time, age = now - born, rise;
            if (reeled >= 0) rise = Mathf.Lerp(38, 72, Mathf.SmoothStep(0, 1, (now - reeled) / .16f)) + 3 * Mathf.Sin((now - reeled) * 26) * Mathf.Exp(-(now - reeled) * 3);
            else if (age < .26f) rise = Mathf.Lerp(104, 18, Mathf.SmoothStep(0, 1, (age - .05f) / .21f));
            else rise = 38 - 20 * Mathf.Exp(-(age - .26f) * 6) * Mathf.Cos((age - .26f) * 10) + 1.4f * Mathf.Sin(age * 1.7f) - 9 * Mathf.Max(0, shown - .2f);
            face.y = 0; face = face.sqrMagnitude > .001f ? face.normalized : Vector3.back;
            var ahead = Quaternion.AngleAxis(24, Vector3.up) * face; float e = rise * Mathf.Deg2Rad; var along = ahead * Mathf.Cos(e) + Vector3.up * Mathf.Sin(e);
            var back = Vector3.ProjectOnPlane(Mathf.Abs(along.y) > .95f ? -ahead : Vector3.up, along); transform.rotation = Quaternion.LookRotation(back, along);      // the reel hangs below
            Bend(now);
        }

        void Bend(float now)
        {
            if (reeled >= 0) force = .9f * (1 - Mathf.SmoothStep(0, 1, (now - reeled - .15f) / .45f)); else if (now - toldAt > .25f) force = 0;
            shown = Mathf.Lerp(shown, force, 1 - Mathf.Exp(-Time.deltaTime * 15));
            var tip = Vector3.up * Long; var way = transform.InverseTransformPoint(drawn) - tip; way.y = 0; way = toldAt < 0 || way.sqrMagnitude < 1e-5f ? Vector3.back : way.normalized; float far = .36f * shown;
            Vector3 Bow(float y) { float t = Mathf.Clamp01((y - Stiff) / (Long - Stiff)), k = t * t * (1.25f - .25f * t); return way * (far * k) + Vector3.down * (.75f * far * far * k * k); }
            for (int i = 0; i < rest.Length; i++) { bent[i].pos = rest[i].pos + Bow(rest[i].pos.y); }
            mesh.SetVertexBufferData(bent, 0, 0, bent.Length, 0, UnityEngine.Rendering.MeshUpdateFlags.DontRecalculateBounds); TipLocal = tip + Bow(Long);
        }

        void OnDestroy() { if (mesh) Destroy(mesh); if (Held == this) Held = null; }
    }
}
