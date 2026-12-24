// 12-12 (QQ, review round 8): Let the berthed ship ride the swell against slack lines and carry its own lantern.
// 12-23 (Claude): both lines, the gangplank and the lantern hang on the prop kit's own points (HarbourKit); the ship also rolls a little.
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    public sealed class AirshipMooring : MonoBehaviour
    {
        const int Sides = 6, Segments = 20;
        const float Swell = .045f, SwellHz = .32f, Radius = .0205f;
        // The rope of the kit's sheet (tools/kit/atlas.py, cell "rope", mapped as in town.rope): a twist every .22 m, back and forth.
        static readonly Vector4 Hemp = new(776f / 1024, 8f / 2048, 1016f / 1024, 248f / 2048);
        static readonly int Lamplight = Shader.PropertyToID("_LingmuLamplight"), Wetness = Shader.PropertyToID("_LingmuWetness");
        // 12-12 (QR, review round 9): Use amber #ffad4e for the soft pool and the smaller glass highlight 建议
        static readonly Color LanternColor = new Color32(0xff, 0xad, 0x4e, 255);

        readonly KitMesh.Corner[] corners = new KitMesh.Corner[HarbourKit.Lines.Length * (Segments + 1) * (Sides + 1)];
        readonly Vector3[] ends = new Vector3[HarbourKit.Lines.Length];
        Mesh lines;
        GameObject rope;
        Transform gang;
        MeshRenderer halo, core;
        Camera eye;
        Vector3 rest, foot;
        Quaternion heading;
        float phase, lastLamplight;
        Vector3 drift; Quaternion heel = Quaternion.identity; bool adrift;

        public static AirshipMooring Attach(GameObject ship, GameObject pier)
        {
            if (!ship || !pier) return null;
            var m = ship.GetComponent<AirshipMooring>(); if (m) return m;
            m = ship.AddComponent<AirshipMooring>(); m.Init(pier.transform); return m;
        }

        // 12-23 (Claude, owner: "登船也没有起飞画面"): lines off, gangplank in, and the ship is GameSession's to steer until it is berthed again.
        internal Vector3 Bow => heading * Vector3.right;
        internal Vector3 Home => rest;                      // where she lies when she is berthed
        internal void CastOff() { adrift = true; if (rope) rope.SetActive(false); if (gang) gang.gameObject.SetActive(false); }
        internal void Steer(Vector3 offset, Quaternion tilt) { drift = offset; heel = tilt; Ride(Time.time); }
        internal void Berth() { adrift = false; drift = Vector3.zero; heel = Quaternion.identity; if (rope) rope.SetActive(true); if (gang) gang.gameObject.SetActive(true); Ride(Time.time); }

        void Init(Transform pier)
        {
            rest = transform.position; heading = transform.rotation; phase = (rest.x * .37f + rest.z * .21f) % 6.28f;
            for (int i = 0; i < ends.Length; i++) ends[i] = pier.TransformPoint(HarbourKit.Lines[i].pier);
            foot = pier.TransformPoint(HarbourKit.GangFoot);
            gang = KitMesh.Place("gangplank_0", transform.parent, foot, 0, 1, "gangplank").transform;
            MakeLines(); MakeLantern(); Ride(0);
        }

        // Siblings of the ship: they belong to the pier as much as to it.
        void MakeLines()
        {
            rope = new GameObject("mooring line"); rope.transform.SetParent(transform.parent, false); rope.transform.SetPositionAndRotation(ends[0], Quaternion.identity);
            lines = new Mesh { name = "mooring hemp" }; lines.MarkDynamic();
            var index = new ushort[HarbourKit.Lines.Length * Segments * Sides * 6]; int k = 0;
            for (int l = 0; l < HarbourKit.Lines.Length; l++)
                for (int i = 0; i < Segments; i++)
                    for (int j = 0; j < Sides; j++)
                    {
                        int a = (l * (Segments + 1) + i) * (Sides + 1) + j, b = a + Sides + 1;
                        index[k++] = (ushort)a; index[k++] = (ushort)(a + 1); index[k++] = (ushort)b; index[k++] = (ushort)(a + 1); index[k++] = (ushort)(b + 1); index[k++] = (ushort)b;
                    }
            lines.SetVertexBufferParams(corners.Length, KitMesh.Layout); lines.SetIndexBufferParams(index.Length, IndexFormat.UInt16); lines.SetIndexBufferData(index, 0, 0, index.Length);
            var box = new Bounds(Vector3.zero, Vector3.zero);
            for (int l = 0; l < ends.Length; l++) { var (_, ship, sag) = HarbourKit.Lines[l]; box.Encapsulate(ends[l] - ends[0]); box.Encapsulate(transform.TransformPoint(ship) - ends[0]); box.Encapsulate(ends[l] - ends[0] + Vector3.down * sag); }
            box.Expand(.3f); lines.subMeshCount = 1; lines.SetSubMesh(0, new SubMeshDescriptor(0, index.Length) { bounds = box, vertexCount = corners.Length }, MeshUpdateFlags.DontRecalculateBounds); lines.bounds = box;
            rope.AddComponent<MeshFilter>().sharedMesh = lines; var r = rope.AddComponent<MeshRenderer>(); r.sharedMaterial = KitMesh.Solid; r.shadowCastingMode = ShadowCastingMode.Off;
        }

        void Lay(int l)
        {
            var (_, ship, sag) = HarbourKit.Lines[l]; Vector3 a = ends[l] - ends[0], d = transform.TransformPoint(ship) - ends[l], c = d * .45f + Vector3.down * sag, last = a;
            var level = Vector3.Cross(Vector3.up, d).normalized; float run = 0; int v = l * (Segments + 1) * (Sides + 1);
            for (int i = 0; i <= Segments; i++)
            {
                float t = (float)i / Segments, u = 1 - t; var p = a + 2 * u * t * c + t * t * d; run += (p - last).magnitude; last = p;
                var way = (u * c + t * (d - c)).normalized; var up = Vector3.Cross(way, level); float along = Mathf.Lerp(Hemp.x, Hemp.z, .04f + .92f * Mathf.Abs(run / .22f % 2 - 1));
                for (int j = 0; j <= Sides; j++)
                {
                    float s = (float)j / Sides, angle = s * 2 * Mathf.PI; var n = level * Mathf.Cos(angle) + up * Mathf.Sin(angle); float ink = .78f + .40f * (n.y * .5f + .5f);
                    byte Ink(float x) => (byte)(255 * Mathf.Sqrt(x * ink * .5f));
                    corners[v++] = new KitMesh.Corner { pos = p + n * Radius, nx = (sbyte)(n.x * 127), ny = (sbyte)(n.y * 127), nz = (sbyte)(n.z * 127), paint = new Color32(Ink(1), Ink(.92f), Ink(.75f), 255), uv = new Vector2(along, Mathf.Lerp(Hemp.y, Hemp.w, .1f + .4f * s)) };
                }
            }
        }

        // 12-12 (QR, review round 9): Share the facing transform and FxAdd falloff, with the core at 55% of the halo width 建议
        void MakeLantern()
        {
            var mat = Resources.Load<Material>("Materials/FxAdd"); if (!mat) return;
            halo = FogSmoke.Quad(transform, "gondola lantern glow", mat); halo.transform.localPosition = HarbourKit.BowLamp; halo.transform.localScale = new Vector3(.62f, .62f, 1);
            core = FogSmoke.Quad(halo.transform, "gondola lantern core", mat); core.transform.localScale = new Vector3(.55f, .55f, 1);
            halo.enabled = core.enabled = false;
        }

        // 12-12 (QQ, review round 8): Recover GameSession's dock-lamp time curve from its wet-day floor, so rain alone cannot light this lantern.
        void Shine()
        {
            if (!halo) return;
            float night = Mathf.InverseLerp(.34f * Shader.GetGlobalFloat(Wetness), 1, Shader.GetGlobalFloat(Lamplight));
            // 12-12 (QR, review round 9): Bring the glass up gently by dusk (0.36 → 0.648) while keeping wet daylight dark 建议
            night = Mathf.SmoothStep(0, 1, Mathf.Sqrt(night));
            if (night > 0 && (!eye || !eye.isActiveAndEnabled)) eye = Camera.main;
            halo.enabled = core.enabled = night > 0 && eye && eye.isActiveAndEnabled; if (!halo.enabled) return;
            var glass = transform.TransformPoint(HarbourKit.BowLamp); var view = eye.orthographic ? -eye.transform.forward : (eye.transform.position - glass).normalized;
            halo.transform.SetPositionAndRotation(glass + view * .11f, Quaternion.LookRotation(-view, eye.transform.up));
            if (night == lastLamplight) return;
            // 12-12 (QR, review round 9): 32% in the soft surround and 46% more at the glass 建议
            var tint = LanternColor; tint.a = .32f * night; PropFx.Tint(halo, tint); tint.a = .46f * night; PropFx.Tint(core, tint); lastLamplight = night;
        }

        void Ride(float time)
        {
            float t = time * 2 * Mathf.PI * SwellHz + phase;
            transform.SetPositionAndRotation(rest + drift + Vector3.up * (Swell * Mathf.Sin(t)), heading * heel * Quaternion.Euler(1.2f * Mathf.Sin(t * .63f + 1.1f), 0, .8f * Mathf.Sin(t * .81f)));
            if (adrift) { Shine(); return; }
            for (int l = 0; l < ends.Length; l++) Lay(l);
            lines.SetVertexBufferData(corners, 0, 0, corners.Length, 0, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
            var d = transform.TransformPoint(HarbourKit.Rail) - foot; var side = Vector3.Cross(d, Vector3.up); gang.rotation = Quaternion.LookRotation(side, Vector3.Cross(side, d));
            Shine();
        }

        // 12-12 (QR, review round 9): Move the ship, lines and lantern together before coroutine captures.
        void Update() { if (lines) Ride(Time.time); }

        void OnDestroy()
        {
            if (rope) Destroy(rope);
            if (gang) Destroy(gang.gameObject);
            if (lines) Destroy(lines);
        }
    }
}
