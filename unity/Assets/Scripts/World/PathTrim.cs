// 2026-12-23 (Claude, owner: "场景……纹理"): the borders of the dirt paths. Paint alone faded from sand to lawn like an airbrush. The lawn now ends
// in a low swell with leaves falling over it (TurfRim.Borders) along the very line the ground is painted with, here and there a flowering
// tuft leans in, and a few pebbles lie pressed into the sand. Pieces of the prop kit (tools/kit/plants.py tuft_*, stones.py pebbles_*).
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    static class PathTrim
    {
        const string Label = "Path trim", Lawn = "Path borders";
        const float Stride = .20f;

        // keep: tiles where something stands or is about to (GrassField.keepClear)
        internal static void Build(IslandTerrain land, HashSet<(int, int)> keep)
        {
            foreach (var label in new[] { Label, Lawn }) { var old = land.transform.Find(label); if (old) { old.name = "retired trim"; Object.Destroy(old.gameObject); } }
            var shape = land.Layout; if (shape == null || !Application.isPlaying) return;
            var all = shape.PathSegments(); var parts = new List<(string, Matrix4x4)>(); int id = 0; bool paved = shape.home != null, wild = !paved && land.preset != "town";   // 12-25 (Claude): on a wild track the turf strips came in short bright pieces
            float Roll(int k) => IslandTerrain.Hash(id, k, shape.seed + 77);
            bool Free(Vector2 p)
            {
                int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y);
                return shape.land(x, y) && !keep.Contains((x, y)) && land.WaterDepthAt(p.x, p.y) < .002f && (shape.dock is not Vector2 pier || (p - pier).sqrMagnitude > 1.9f);
            }
            void Set(string piece, Vector2 p, float size, float tall, float sink) => parts.Add((piece, Matrix4x4.TRS(new Vector3(p.x, land.SurfaceHeightAt(p.x, p.y) - sink, -p.y),
                Quaternion.Euler(0, 360 * Roll(7), 0), new Vector3(size, size * tall, size))));

            var lines = new List<List<TurfRim.Lip>>();
            foreach (var (a, b, bend, w) in shape.curves)
            {
                // once round the track: out along one side, round its end, back along the other, round its beginning
                float half = Mathf.Abs(w) * .5f, bow = w < 0 ? 0 : bend, length = (b - a).magnitude * (1 + 1.4f * bow * bow); int steps = Mathf.Max(3, Mathf.RoundToInt(length / Stride)), turn = Mathf.Max(4, Mathf.RoundToInt(Mathf.PI * (half + .1f) / Stride));
                var ring = new List<(Vector2 at, Vector2 way)>();
                Vector2 Along(float t) { var d = b - a; return (d + new Vector2(-d.y, d.x) * (2 * bow * (1 - 2 * t))).normalized; }
                for (int side = 1; side >= -1; side -= 2)
                {
                    for (int i = 0; i <= steps; i++) { float t = side > 0 ? i / (float)steps : 1 - i / (float)steps; var f = Along(t); ring.Add((IslandShape.OnCurve(a, b, bow, t), new Vector2(-f.y, f.x) * side)); }
                    var end = side > 0 ? b : a; var ahead = Along(side > 0 ? 1 : 0) * side; var left = new Vector2(-ahead.y, ahead.x);
                    for (int i = 1; i < turn; i++) { float q = Mathf.PI * i / turn; ring.Add((end, left * Mathf.Cos(q) + ahead * Mathf.Sin(q))); }
                }
                // the painted line itself: where the dirt is half gone
                int n = ring.Count; var far = new float[n]; var open = new bool[n];
                for (int i = 0; i < n; i++)
                {
                    var (at, way) = ring[i]; float r = .06f, last = 1; far[i] = half;
                    for (; r < half + .55f; r += .03f)
                    {
                        var p = at + way * r; float t = land.TrackAt(p.x, p.y);
                        if (t < .40f) { far[i] = r - .03f * (.40f - t) / Mathf.Max(.01f, last - t); break; }
                        last = t;
                    }
                    var lawn = at + way * (far[i] + .16f); open[i] = r < half + .55f && Free(lawn) && land.GrassAt(lawn.x, lawn.y) > .55f;
                }
                var line = new List<TurfRim.Lip>(n);
                for (int i = 0; i < n; i++)
                {
                    int u = (i + n - 1) % n, v = (i + 1) % n; float r = open[u] && open[i] && open[v] ? (far[u] + 2 * far[i] + far[v]) / 4 : far[i];
                    var (at, way) = ring[i]; var p = at + way * r; line.Add(new TurfRim.Lip { at = new Vector3(p.x, land.SurfaceHeightAt(p.x, p.y), -p.y), away = new Vector3(way.x, 0, -way.y), open = open[i] });
                    id++; float dice = Roll(1); var o = at + way * (r + .10f + .16f * Roll(2));
                    if (dice < (wild ? .30f : .17f)) { if (open[i] && Free(o)) Set("tuft_" + Mathf.Min(3, (int)(4 * Roll(4))), o, .52f + .30f * Roll(5), .85f + .3f * Roll(8), .015f); }
                    else if (dice < (wild ? .37f : .25f)) { o = at + way * (r - .10f - .12f * Roll(2)); if (open[i] && Free(o)) Set("pebbles_" + Mathf.Min(3, (int)(4 * Roll(3))), o, .50f + .38f * Roll(5), .9f, .008f); }
                    else if (!paved && dice < (wild ? .41f : .29f)) { o = at + way * (r * .7f * Roll(2)); if (Free(o)) Set("pebbles_" + Mathf.Min(3, (int)(4 * Roll(3))), o, .34f + .22f * Roll(5), .8f, .010f); }
                }
                lines.Add(line);
            }
            var turf = wild ? null : TurfRim.Borders(lines, shape.seed);
            if (turf)
            {
                var g = Child(land, Lawn); g.AddComponent<MeshFilter>().sharedMesh = turf; g.AddComponent<KitMesh.OwnMesh>().mesh = turf;
                var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = KitMesh.Cards; r.shadowCastingMode = ShadowCastingMode.Off;
            }
            if (parts.Count > 0) KitMesh.Weld(Child(land, Label), parts.ToArray()).shadowCastingMode = ShadowCastingMode.Off;
        }
        static GameObject Child(IslandTerrain land, string label) { var g = new GameObject(label) { hideFlags = HideFlags.DontSave }; g.transform.SetParent(land.transform, false); return g; }
    }
}
