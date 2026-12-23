// 2026-12-23 (Claude, owner: "贴图质量……精细度……场景……纹理"): the edge of an island. The rolled green rim read as a tube of plasticine, so
// painted turf now hangs over it in two layers, blades stand along it, and here and there something flowers or trails down the rock.
// The strips come from the prop kit's sheet (Resources/Kit/cuts) and use its shared material: one mesh, one draw per island.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    internal static class TurfRim
    {
        // One point of the outline, in island space: where the lawn ends, the bulge of the sod below it, and how freely things may
        // stand there (0 where a pier or a path leaves the island).
        // rise: how far the sod climbs beyond the lawn's seam (IslandTerrain.Rise).
        internal struct Edge { public Vector3 lawn, bulge; public float open, rise; }
        // One point of a track's outline: where the painted dirt ends, the way out onto the lawn, and whether there is lawn at all.
        internal struct Lip { public Vector3 at, away; public bool open; }

        // Rows of the sheet: "hang" (a fringe of drooping leaves, .93 m to a repeat) and "blades" (upright grass, .37 m), both as wide
        // as the sheet, so they repeat along the edge without a cut.
        const float HangLow = .127f, HangTop = .238f, HangWide = .98f, BladeLow = .044f, BladeTop = .123f, BladeWide = .40f, Step = .21f;
        static readonly List<KitMesh.Corner> corners = new();
        static readonly List<ushort> index = new(), rock = new();
        static (KitMesh.Corner[] corners, ushort[] index)[] crags;      // tools/kit/stones.py, crag_0..3: slabs of sandstone, x along the edge, z outwards, top at 0

        static Color32 Ink(Color c)
        {
            byte B(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(255 * Mathf.Sqrt(Mathf.Max(0, v) * .5f)), 0, 255);   // as tools/kit writes it
            return new Color32(B(c.r), B(c.g), B(c.b), 255);
        }
        static void Put(Vector3 p, Vector3 n, float sway, Color tint, float u, float v)
        {
            n.Normalize();
            corners.Add(new KitMesh.Corner
            {
                pos = p, nx = (sbyte)(127 * n.x), ny = (sbyte)(127 * n.y), nz = (sbyte)(127 * n.z), sway = (sbyte)(127 * sway),
                paint = Ink(tint), uv = new Vector2(u, v)
            });
        }
        static void Quad(int a, int b, int c, int d)
        {
            index.Add((ushort)a); index.Add((ushort)b); index.Add((ushort)c); index.Add((ushort)b); index.Add((ushort)d); index.Add((ushort)c);
        }
        static float Noise(float x, float salt) => Mathf.PerlinNoise(x, salt);

        // Even steps along a closed outline, with the corners of the grid it was traced on rubbed away.
        static List<Edge> Even(List<Edge> loop)
        {
            int n = loop.Count; float total = 0;
            for (int i = 0; i < n; i++) total += Vector3.Distance(loop[i].bulge, loop[(i + 1) % n].bulge);
            int count = Mathf.Max(12, Mathf.RoundToInt(total / Step)); var even = new List<Edge>(count);
            float left = 0; int k = 0; float along = 0, length = Vector3.Distance(loop[0].bulge, loop[1 % n].bulge);
            for (int i = 0; i < count; i++, left = total / count)
            {
                along += left;
                while (along > length && k < n - 1) { along -= length; k++; length = Vector3.Distance(loop[k].bulge, loop[(k + 1) % n].bulge); }
                var a = loop[k]; var b = loop[(k + 1) % n]; float t = length > 1e-5f ? Mathf.Clamp01(along / length) : 0;
                even.Add(new Edge { lawn = Vector3.Lerp(a.lawn, b.lawn, t), bulge = Vector3.Lerp(a.bulge, b.bulge, t), open = Mathf.Lerp(a.open, b.open, t), rise = Mathf.Lerp(a.rise, b.rise, t) });
            }
            for (int pass = 0; pass < 2; pass++)
            {
                var old = even.ToArray();
                for (int i = 0; i < count; i++)
                {
                    var a = old[(i + count - 1) % count]; var b = old[i]; var c = old[(i + 1) % count];
                    b.lawn = (a.lawn + 2 * b.lawn + c.lawn) / 4; b.bulge = (a.bulge + 2 * b.bulge + c.bulge) / 4; b.open = Mathf.Min(a.open, Mathf.Min(b.open, c.open));
                    even[i] = b;
                }
            }
            return even;
        }

        // cell of the 4 x 4 "blooms" block: x, y from its upper left corner
        static Rect Bloom(int x, int y) => new Rect(x * .25f + .003f, 1 - (y + 1) * .125f + .0015f, .244f, .122f);

        static void Card(Vector3 foot, Vector3 side, Vector3 up, Vector3 normal, Rect cell, Color low, Color top, float sway)
        {
            int at = corners.Count; float v0 = cell.yMin, v1 = cell.yMax;
            Put(foot - side, normal, 0, low, cell.xMin, v0); Put(foot + side, normal, 0, low, cell.xMax, v0);
            Put(foot - side + up, normal, sway, top, cell.xMin, v1); Put(foot + side + up, normal, sway, top, cell.xMax, v1);
            Quad(at, at + 1, at + 2, at + 3);
        }

        // Slabs of bedrock that stick out of the wall under the turf, where the player looks at it. (A second row further down read as crates that somebody had thrown over the edge.)
        static void Crags(List<Edge> edge, float round, int seed, int salt)
        {
            if (crags == null)
            {
                crags = new (KitMesh.Corner[], ushort[])[4];
                for (int i = 0; i < 4; i++) if (KitMesh.Read("crag_" + i, out var c, out var t, out _, out _)) crags[i] = (c, t);
            }
            int n = edge.Count;
            for (int row = 0; row < 1; row++)
            {
                float arc = 0, next = .5f + row * .9f; int placed = row * 2;
                for (int i = 0; i < n; i++)
                {
                    var e = edge[i]; Vector3 before = edge[(i + n - 1) % n].bulge, after = edge[(i + 1) % n].bulge; arc += Vector3.Distance(e.bulge, after);
                    if (arc < next || arc > round - 1) continue;
                    float a = IslandTerrain.Hash(i, salt + row, seed + 11), b = IslandTerrain.Hash(salt - row, i, seed + 23); int which = (Mathf.FloorToInt(a * 97) + placed++) % 4;
                    next = arc + (row == 0 ? 1.25f + 2.1f * b : 2.6f + 3.4f * b);
                    var way = new Vector3(before.z - after.z, 0, after.x - before.x).normalized;
                    if (way.z > .35f || e.open < .35f && row == 0 || crags[which].corners == null) continue;                   // the far side is never seen; piers stay clear
                    // the wall draws back below the turf: the lower a slab sits, the deeper it goes in and the more it leans with the wall
                    float size = row == 0 ? .86f + .52f * a : 1.20f + .55f * a;
                    var at = row == 0 ? e.bulge - Vector3.up * (.15f + .13f * b) - way * (.45f + .05f * a) : e.bulge - Vector3.up * (1.70f + .50f * b) - way * (1.02f + .12f * a);
                    Add(crags[which], Matrix4x4.TRS(at, Quaternion.LookRotation(way) * Quaternion.Euler((row == 0 ? 7 : 20) + 5 * (b - .5f), 34 * (a - .5f), 8 * (b - .5f)), new Vector3(size * 1.12f, size * (.74f + .22f * b), size)));
                }
            }
        }
        static void Add((KitMesh.Corner[] corners, ushort[] index) piece, Matrix4x4 at)
        {
            int first = corners.Count; if (first + piece.corners.Length > 65000) return;
            foreach (var c in piece.corners)
            {
                var v = c; v.pos = at.MultiplyPoint3x4(c.pos); var n = (at.rotation * new Vector3(c.nx, c.ny, c.nz)).normalized * 127; v.nx = (sbyte)n.x; v.ny = (sbyte)n.y; v.nz = (sbyte)n.z; corners.Add(v);
            }
            foreach (var i in piece.index) rock.Add((ushort)(first + i));
        }

        // The borders of a track: the lawn is a hand's breadth thicker than the dirt. Its edge swells, the same drooping leaves as on the island's rim
        // fall over it onto the sand, and a row of blades stands behind. Every line is closed (an outline round the track).
        internal static Mesh Borders(List<List<Lip>> lines, int seed)
        {
            corners.Clear(); index.Clear(); rock.Clear(); float salt = (seed & 1023) * .219f; const int Rows = 5; const float Leaves = .66f, Blades = .40f;
            foreach (var line in lines)
            {
                int n = line.Count, first = corners.Count; if (n < 8 || first + (n + 1) * Rows > 65000) continue;
                float round = 0; for (int i = 0; i < n; i++) round += Vector3.Distance(line[i].at, line[(i + 1) % n].at);
                float hangs = Mathf.Max(1, Mathf.Round(round / Leaves)) / round, blades = Mathf.Max(1, Mathf.Round(round / Blades)) / round, arc = 0; var up = Vector3.up;
                for (int i = 0; i <= n; i++)
                {
                    var e = line[i % n]; float x = e.at.x * .9f + salt, z = e.at.z * .9f - salt, lush = Noise(x * 1.1f + 11, z * 1.1f + 5), sun = Noise(x * .35f + 41, z * .35f + 17), fine = Noise(x * 2.3f, z * 2.3f);
                    // the ends of a stretch grow out of the ground
                    float grown = line[(i + n - 1) % n].open && line[(i + 1) % n].open && e.open ? 1 : .15f, high = Mathf.Lerp(.030f, .058f, lush) * grown, reach = Mathf.Lerp(.055f, .125f, fine) * (.4f + .6f * grown);
                    var bright = Color.Lerp(new Color(.80f, .92f, 1.34f), new Color(1.02f, 1.02f, 1.12f), sun) * Mathf.Lerp(.90f, 1.05f, fine); float u = arc * hangs + .13f, b = arc * blades;
                    Put(e.at + e.away * .115f + up * .006f, up, 0, bright * .96f, u, HangTop);
                    Put(e.at + e.away * .020f + up * high, up - e.away * .25f, .04f, bright, u, Mathf.Lerp(HangLow, HangTop, .66f));
                    Put(e.at - e.away * reach + up * .008f, up - e.away * .6f, .30f, bright * new Color(1.22f, 1.10f, .92f), u, HangLow + .012f);
                    float tall = Mathf.Lerp(.05f, .12f, lush) * grown; var foot = e.at + e.away * .055f + up * (high * .55f);
                    Put(foot, up, 0, bright * .90f, b, BladeLow); Put(foot - e.away * (.05f - .07f * fine) + up * tall, up, .8f, bright * 1.05f, b, BladeTop);
                    if (i == n) break;
                    if (e.open && line[(i + 1) % n].open)
                    {
                        int a = first + i * Rows, c = a + Rows; Quad(a, c, a + 1, c + 1); Quad(a + 1, c + 1, a + 2, c + 2); Quad(a + 3, c + 3, a + 4, c + 4);
                    }
                    arc += Vector3.Distance(e.at, line[(i + 1) % n].at);
                }
            }
            if (index.Count == 0) { corners.Clear(); return null; }
            var mesh = new Mesh { name = "Track borders", hideFlags = HideFlags.DontSave };
            mesh.SetVertexBufferParams(corners.Count, KitMesh.Layout); mesh.SetVertexBufferData(corners, 0, 0, corners.Count);
            mesh.SetIndexBufferParams(index.Count, IndexFormat.UInt16); mesh.SetIndexBufferData(index, 0, 0, index.Count);
            mesh.subMeshCount = 1; mesh.SetSubMesh(0, new SubMeshDescriptor(0, index.Count)); mesh.RecalculateBounds(); corners.Clear(); index.Clear(); return mesh;
        }

        // Submesh 0 is the turf (KitMesh.Cards), submesh 1 the rock in the wall below it (KitMesh.Solid).
        internal static Mesh Build(List<List<Edge>> loops, int seed, bool rocky)
        {
            corners.Clear(); index.Clear(); rock.Clear(); float salt = (seed & 1023) * .173f;
            foreach (var raw in loops)
            {
                if (raw.Count < 6) continue;
                var edge = Even(raw); int n = edge.Count, first = corners.Count; const int Rows = 8;
                if (first + (n + 1) * Rows > 60000) break;
                float round = n * Vector3.Distance(edge[0].bulge, edge[1].bulge); round = 0;
                for (int i = 0; i < n; i++) round += Vector3.Distance(edge[i].bulge, edge[(i + 1) % n].bulge);
                float hangs = Mathf.Max(1, Mathf.Round(round / HangWide)) / round, blades = Mathf.Max(1, Mathf.Round(round / BladeWide)) / round, arc = 0;
                float phase = Noise(salt, 3.7f), next = 1.3f * phase;
                for (int i = 0; i <= n; i++)
                {
                    var e = edge[i % n]; var before = edge[(i + n - 1) % n].bulge; var after = edge[(i + 1) % n].bulge;
                    var way = new Vector3(before.z - after.z, 0, after.x - before.x).normalized;                                  // away from the island
                    float x = e.bulge.x * .9f + salt, z = e.bulge.z * .9f - salt;
                    float lush = Noise(x * .8f + 11, z * .8f + 5), sun = Noise(x * .35f + 41, z * .35f + 17), fine = Noise(x * 2.3f, z * 2.3f);
                    float drop = Mathf.Lerp(.70f, 1.42f, lush) + .22f * (fine - .5f);
                    // the lawn's own greens: cooler and deeper in the shade patches, yellower in the sunny ones
                    var bright = Color.Lerp(new Color(.66f, .82f, 1.62f), new Color(.92f, .96f, 1.28f), sun) * Mathf.Lerp(.84f, 1.02f, fine);
                    var mid = bright * .80f; var dark = Color.Lerp(new Color(.36f, .52f, 1.25f), new Color(.50f, .60f, 1.00f), sun);
                    var up = Vector3.up; float u = arc * hangs, b = arc * blades;
                    var outer = way + up * .55f; var topmost = up + way * .35f;
                    // below: the older, darker leaves close to the rock
                    Put(e.bulge + way * .02f + up * .06f, outer, 0, dark, u + .41f, HangTop);
                    Put(e.bulge + way * .055f - up * (.40f * drop), way + up * .1f, .45f, dark * .72f, u + .41f, HangLow);
                    // above: the fresh ones, from the lawn over the shoulder and down in front
                    Put(e.lawn - way * .07f + up * .02f, up, 0, bright, u, HangTop);
                    Put(Vector3.Lerp(e.lawn, e.bulge, .62f) + way * .035f + up * .062f, topmost, 0, bright, u, Mathf.Lerp(HangLow, HangTop, .82f));
                    Put(e.bulge + way * .065f + up * .035f, outer, .08f, mid, u, Mathf.Lerp(HangLow, HangTop, .62f));
                    Put(e.bulge + way * .135f - up * (.235f * drop), way + up * .25f, .6f, mid * .92f, u, HangLow);
                    // standing blades on the shoulder that lean out (a second row on the lawn behind it read as a line of stitches)
                    float tall = Mathf.Lerp(.07f, .135f, lush) * Mathf.SmoothStep(0, 1, e.open);
                    var foot = Vector3.Lerp(e.lawn, e.bulge, .30f) + way * .02f + up * .015f;
                    Put(foot, topmost, 0, bright * .90f, b, BladeLow); Put(foot + way * (.055f + .04f * fine) + up * tall, topmost, .7f, bright * 1.06f, b, BladeTop);
                    if (i == n) break;
                    int a = first + i * Rows, c = a + Rows;
                    Quad(a, c, a + 1, c + 1); Quad(a + 2, c + 2, a + 3, c + 3); Quad(a + 3, c + 3, a + 4, c + 4); Quad(a + 4, c + 4, a + 5, c + 5);
                    if (Mathf.Min(e.open, edge[(i + 1) % n].open) > .05f) Quad(a + 6, c + 6, a + 7, c + 7);
                    arc += Vector3.Distance(e.bulge, after);
                }
                if (rocky && round > 12) Crags(edge, round, seed, first);
                // now and then a tuft with flowers on the lip
                arc = 0;
                for (int i = 0; i < n; i++)
                {
                    var e = edge[i]; var after = edge[(i + 1) % n].bulge; float length = Vector3.Distance(e.bulge, after); arc += length;
                    if (arc < next || corners.Count > 64000) continue;
                    int roll = Mathf.FloorToInt(IslandTerrain.Hash(i, first, seed) * 997); next = arc + .55f + 2.1f * IslandTerrain.Hash(first, i, seed + 5);
                    if (e.open < .9f) continue;
                    var along = (after - e.bulge).normalized; var way = new Vector3(-along.z, 0, along.x);
                    if (roll % 4 == 0) continue;                                                                                 // room to breathe
                    int kind = roll % 7; var cell = kind switch { 0 => Bloom(1, 0), 1 => Bloom(1, 1), 2 => Bloom(3, 0), 3 => Bloom(2, 2), 4 => Bloom(3, 3), _ => Bloom(1, 3) };
                    float size = kind > 3 ? .15f + .006f * (roll % 9) : .13f + .005f * (roll % 9), turn = roll % 60 - 30;
                    var at = e.lawn - way * (.10f + .012f * (roll % 8)) - Vector3.up * .03f;
                    for (int k = 0; k < 2; k++)
                    {
                        var side = Quaternion.Euler(0, turn + 90 * k, 0) * along * size;
                        Card(at, side, Vector3.up * size * 2.05f + way * .03f, Vector3.up + way * .3f, cell, new Color(.70f, .78f, .80f), Color.white, .8f);
                    }
                }
            }
            if (corners.Count == 0) return null;
            var mesh = new Mesh { name = "Turf rim", hideFlags = HideFlags.DontSave };
            mesh.SetVertexBufferParams(corners.Count, KitMesh.Layout); mesh.SetVertexBufferData(corners, 0, 0, corners.Count);
            int turf = index.Count; index.AddRange(rock);
            mesh.SetIndexBufferParams(index.Count, IndexFormat.UInt16); mesh.SetIndexBufferData(index, 0, 0, index.Count);
            mesh.subMeshCount = rock.Count > 0 ? 2 : 1; mesh.SetSubMesh(0, new SubMeshDescriptor(0, turf)); if (rock.Count > 0) mesh.SetSubMesh(1, new SubMeshDescriptor(turf, rock.Count));
            mesh.RecalculateBounds(); corners.Clear(); index.Clear(); rock.Clear(); return mesh;
        }
    }
}
