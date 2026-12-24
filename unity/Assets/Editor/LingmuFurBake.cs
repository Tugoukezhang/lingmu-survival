// 12-06 (质感大修 2): the fur shells (Shaders/LingmuFurShell.shader) need a strand pattern that neither swims with the rig
// nor breaks at the thousands of UV seams of a Tripo atlas. The bind-pose position, in model heights from the mesh's lowest
// corner, goes into UV3 (TEXCOORD2) of every character mesh: skinning leaves it alone, so it stays glued to the body.
// Its own postprocessor (and version), so adding it reimports only the models, not every texture.
using UnityEditor;
using UnityEngine;

public class LingmuFurBake : AssetPostprocessor
{
    public override uint GetVersion() => 18;
    // Apply after LingmuModelImport's volume normals and the hero's deterministic re-unwrap.
    public override int GetPostprocessOrder() => 100;

    // Measured on the Z-up Blender bind meshes. Each brush ends on one curl, with a
    // smooth falloff to the unchanged surface. Sculpt the skinned vertices in place:
    // no extra draws, no UV split, and no attachment lag on the moving tail bones.
    static void Sculpt(Mesh mesh, Vector3[] vertices, string id)
    {
        bool hair = id == "H01_hero";
        if (!hair && id is not ("P00_fox" or "P00_fox_evo" or "P02_pup" or "P02_pup_evo"
            or "P03_acorn" or "P03_acorn_evo" or "P06_shadecat" or "P06_shadecat_evo")) return;
        var normals = mesh.normals;
        var soft = mesh.tangents;
        var lift = new Vector3[vertices.Length];
        var sweep = hair ? null : new Vector3[vertices.Length];
        var trail = hair ? null : new Vector3[vertices.Length];
        var rest = mesh.bounds;
        // Imported mesh-local Z points down. The differently sized cat plumes and
        // evolved models have their own measured stature in thousandths of a unit.
        float height = id switch {
            "P00_fox_evo" => 1007, "P02_pup_evo" or "P03_acorn_evo" => 1006,
            "P06_shadecat" => 873, "P06_shadecat_evo" => 877, _ => 1000
        };
        float unit = rest.size.z / height;
        if (unit <= 0 || normals.Length != vertices.Length) return;

        void Pull(float x, float y, float z, float radius, float dx, float dy, float dz, float strength = 1)
        {
            var centre = unit * new Vector3(x, y, -z);
            var drag = unit * new Vector3(dx, dy, -dz);
            float r = unit * radius;
            float inv = 1 / (r * r);
            float side = Mathf.Sign(dx);
            // The second stroke curls just the outer end. Restrict its travel where
            // long, narrow triangles span adjacent locks, especially on the cat.
            for (int pass = 0; pass < (hair ? 1 : 2); pass++)
            {
                if (pass == 1)
                {
                    centre += drag;
                    drag = (drag.normalized * .11f + new Vector3(.065f * side, -.028f, .055f)) * (strength * r);
                }
                for (int i = 0; i < vertices.Length; ++i)
                {
                    var off = vertices[i] - centre;
                    float fade = 1 - off.sqrMagnitude * inv;
                    if (fade <= 0) continue;
                    float w = fade * fade;
                    vertices[i] += drag * w;
                    // Inverse transpose of this pull, preserving the split normals and
                    // the broad lighting tangents instead of welding the texture seams.
                    var grad = off * (-4 * inv * fade);
                    grad /= 1 + Vector3.Dot(grad, drag);
                    var n = normals[i];
                    normals[i] = (n - grad * Vector3.Dot(drag, n)).normalized;
                    if (soft.Length == vertices.Length)
                    {
                        Vector3 broad = soft[i];
                        broad = (broad - .46f * grad * Vector3.Dot(drag, broad)).normalized;
                        soft[i] = new Vector4(broad.x, broad.y, broad.z, soft[i].w);
                    }
                    if (hair) lift[i] += unit * w * new Vector3(dx * .17f, y < 0 ? -2 : 6, -6);
                    if (pass == 0) continue;
                    // Outer locks open as the plume rises and fold in as it falls.
                    // The skin and every shell share the bend. Local Z points down.
                    // The undercoat bends first. The end of each lock follows on
                    // a second spring. Preserve the total bend on a steady stroke.
                    var span = r * w * strength * new Vector3(.26f, -.038f * side, .095f * side);
                    float tip = .64f * w;
                    sweep[i] += span * (1 - tip);
                    trail[i] += span * tip;
                    lift[i] += r * w * strength * new Vector3(.09f * side, -.10f, -.195f);
                }
            }
        }

        // Brush centre, radius, tip travel. Keep the left and right curls asymmetric.
        switch (id)
        {
            case "H01_hero":
                Pull(9, -165, 750, 27, -5, -2, -12); Pull(-27, -158, 762, 24, -6, -4, -9);
                Pull(-71, -148, 788, 26, -8, -4, -7); Pull(96, -132, 775, 27, 7, -4, -10);
                Pull(126, -113, 778, 22, 6, -5, -7); Pull(169, -56, 742, 30, 13, -3, -5);
                Pull(-174, -55, 720, 31, -14, -1, -6); Pull(143, 27, 681, 32, 13, 2, -9);
                Pull(-145, 34, 679, 29, -12, 2, -7); Pull(180, 35, 735, 26, 11, 0, 3);
                Pull(-173, 69, 741, 27, -13, 1, 0); Pull(154, 110, 706, 37, 14, 12, -5);
                Pull(-180, 109, 713, 36, -13, 9, -2); Pull(-132, 103, 691, 30, -3, 7, -8);
                Pull(-101, 90, 667, 35, -10, 8, -10); Pull(-30, 100, 660, 32, -7, 8, -9);
                Pull(17, 97, 649, 36, 8, 11, -10); Pull(80, 100, 675, 33, 8, 11, -5);
                Pull(98, 69, 651, 29, 8, 2, -10);
                break;
            case "P00_fox":
                Pull(158, -286, 878, 90, 35, 17, 27); Pull(5, -304, 804, 81, -31, 15, 18, .36f);
                Pull(309, -315, 713, 74, 27, 14, 19); Pull(369, -339, 596, 75, 26, -1, 25);
                Pull(107, -427, 766, 71, -11, -26, 19); Pull(157, -447, 575, 93, 5, -33, 17);
                Pull(333, -382, 445, 76, 31, -10, -7);
                break;
            case "P00_fox_evo":
                Pull(137, -269, 798, 74, 25, 17, 22); Pull(8, -310, 753, 62, -17, 7, 10);
                Pull(412, -351, 681, 92, 34, 8, 27); Pull(-99, -348, 678, 86, -29, 10, 26);
                Pull(82, -399, 688, 78, -25, -16, 18, .62f); Pull(368, -437, 610, 72, 15, -21, 18);
                Pull(-80, -427, 592, 69, -21, -22, 10);
                break;
            case "P02_pup":
                Pull(281, -421, 712, 85, -33, -13, 15); Pull(394, -374, 622, 78, 22, -11, 26);
                Pull(407, -345, 516, 83, 36, 1, 15); Pull(115, -393, 520, 76, -20, -8, 22);
                Pull(221, -465, 445, 68, -19, -21, 8, .36f); Pull(300, -451, 589, 65, -12, -20, 15);
                break;
            case "P02_pup_evo":
                Pull(299, -295, 748, 86, -29, -10, 23); Pull(438, -325, 694, 79, 29, 6, 22);
                Pull(536, -295, 476, 88, 29, 2, 28); Pull(110, -373, 508, 87, -21, -10, 23);
                Pull(219, -451, 415, 71, -17, -20, 12, .36f); Pull(291, -421, 640, 72, -8, -25, 20);
                break;
            case "P03_acorn":
                Pull(12, -477, 332, 51, -18, 5, 12); Pull(-56, -399, 175, 45, -14, -7, 11);
                Pull(119, -423, 258, 60, 16, -6, 15); Pull(62, -506, 223, 56, 1, -16, 8);
                break;
            case "P03_acorn_evo":
                Pull(10, -432, 349, 50, -18, 3, 11); Pull(-53, -415, 155, 48, -14, -7, 12);
                Pull(106, -381, 287, 58, 18, -4, 14); Pull(78, -455, 269, 58, 8, -17, 9);
                break;
            case "P06_shadecat":
                // Two disconnected curls float above the original crown. Translate
                // each whole island into the hair, preserving its normals and weights.
                // The sloped lower edge excludes a cheek vertex on the opposite side.
                for (int i = 0; i < vertices.Length; ++i)
                {
                    var p = vertices[i] / unit;
                    float x = Mathf.Abs(p.x), z = -p.z;
                    if (x < 63 && p.y > 315 && p.y < 387 && z > 692 && z < 722)
                        vertices[i].z += 30 * unit;
                    else if (x > 159 && x < 265 && p.y > 246 && p.y < 370 &&
                             z > 587 && z < 697 && x + z > 764)
                        vertices[i] += unit * new Vector3(-26 * Mathf.Sign(p.x), 25, 43);
                }
                Pull(37, -306, 855, 92, 30, 18, 24); Pull(172, -192, 801, 77, 31, 7, 17, .36f);
                Pull(-116, -183, 804, 70, -27, 10, 15, .36f); Pull(204, -205, 741, 65, 20, -9, 14, .36f);
                Pull(-225, -238, 655, 72, -29, -6, 16); Pull(82, -382, 814, 79, 20, -22, 22, .62f);
                Pull(-29, -447, 735, 94, -23, -25, 30, .62f);
                break;
            case "P06_shadecat_evo":
                Pull(207, -264, 860, 92, 31, 13, 22, .62f); Pull(-220, -268, 849, 82, -28, 8, 25);
                Pull(305, -303, 757, 91, 30, -12, 19); Pull(-300, -301, 753, 88, -34, -10, 19);
                Pull(298, -250, 634, 68, 24, 0, 20); Pull(-282, -217, 644, 78, -31, 1, 17);
                Pull(126, -460, 728, 83, 22, -21, 17, .62f); Pull(-190, -386, 723, 74, -21, -15, 20, .36f);
                break;
            default: return;
        }
        mesh.vertices = vertices;
        mesh.normals = normals;
        if (soft.Length == vertices.Length) mesh.tangents = soft;
        // Toon.Head and Fur use the original bind box to project eyes and accessories.
        mesh.bounds = rest;
        // 12-24 (Claude): the plumes of the grown cat are combed locks of their own now (tools/blender/pet_grown.py)
        if (id is "P06_shadecat") CatLocks(mesh, false, unit, ref lift, ref sweep, ref trail);
        mesh.AddBlendShapeFrame(hair ? "FringeLift" : "CoatLift", 100, lift, null, null);
        if (!hair)
        {
            mesh.AddBlendShapeFrame("CoatSweep", 100, sweep, null, null);
            mesh.AddBlendShapeFrame("CoatTrail", 100, trail, null, null);
        }
    }

    // P06's two outer tails have only seven rings and a cloth mask. Give the
    // silhouette some depth using smaller locks in the same skinned submesh.
    // Coordinates follow the FBX bind pose, in the same units as Pull().
    static void CatLocks(Mesh mesh, bool evolved, float unit, ref Vector3[] lift,
        ref Vector3[] sweep, ref Vector3[] trail)
    {
        if (mesh.subMeshCount != 1 || mesh.blendShapeCount != 0) return;
        var pos = mesh.vertices;
        var normal = mesh.normals;
        var broad = mesh.tangents;
        var skin = mesh.boneWeights;
        var uv = new System.Collections.Generic.List<Vector4>();
        mesh.GetUVs(0, uv);
        var colour = mesh.colors32;
        var bind = new System.Collections.Generic.List<Vector3>();
        mesh.GetUVs(2, bind);
        int first = pos.Length;
        if (skin.Length != first || uv.Count != first || broad.Length != first || bind.Count != first) return;
        var faces = new System.Collections.Generic.List<int>(mesh.triangles);
        const int sides = 8, rings = 6, size = sides * rings + 2;
        int count = first + size * (evolved ? 20 : 10);
        System.Array.Resize(ref pos, count);
        System.Array.Resize(ref normal, count);
        System.Array.Resize(ref broad, count);
        System.Array.Resize(ref skin, count);
        uv.Capacity = count;
        if (colour.Length == first) System.Array.Resize(ref colour, count);
        System.Array.Resize(ref lift, count);
        System.Array.Resize(ref sweep, count);
        System.Array.Resize(ref trail, count);
        var rise = lift; var wave = sweep; var ends = trail;
        int j = first;
        var box = mesh.bounds;
        void Face(int a, int b, int c) { faces.Add(a); faces.Add(b); faces.Add(c); }

        void Lock(Vector3 root, Vector3 arc, Vector3 end, float width, bool rose = false)
        {
            root.z = -root.z; arc.z = -arc.z; end.z = -end.z;
            int anchor = 0;
            float best = float.MaxValue;
            for (int i = 0; i < first; i++)
            {
                float d = (pos[i] - unit * root).sqrMagnitude;
                if (d < best) { anchor = i; best = d; }
            }
            var along = (end - root).normalized;
            var outwards = Vector3.ProjectOnPlane(arc - root, along).normalized;
            var wide = Vector3.Cross(outwards, along);
            // Two continuous fur strokes shared by both P06 atlases. The folded
            // row stays plum, the outer row opens to a warmer rose at the tip.
            var shade = rose ? new Vector2(.022461f, .341309f) : new Vector2(.403809f, .387207f);
            var light = rose ? new Vector2(.043091f, .326507f) : new Vector2(.371945f, .413801f);
            var side = new Vector2(shade.y - light.y, light.x - shade.x);
            // Bend across the free end, not along its axis. Short, broad
            // curls take more of the undercoat motion than long, fine ones.
            var tip = end - arc;
            float length = tip.magnitude;
            float delay = .57f + .36f * Mathf.Clamp01(length / (5 * width));
            float sign = Mathf.Sign(root.x);
            var sway = Vector3.ProjectOnPlane(new Vector3(.213f, .021f, .065f * sign), tip);
            var flick = Vector3.ProjectOnPlane(new Vector3(.027f * sign, -.054f, -.145f), tip);
            Vector3 coat = broad[anchor];
            void Point(Vector3 p, Vector3 n, float t, float across)
            {
                pos[j] = p * unit;
                normal[j] = n;
                var soft = Vector3.Lerp(outwards, n, .62f).normalized;
                soft = Vector3.Lerp(soft, coat, Mathf.Max(0, Vector3.Dot(soft, coat)) * (1 - t)).normalized;
                broad[j] = new Vector4(soft.x, soft.y, soft.z, 1);
                skin[j] = skin[anchor];
                if (colour.Length > 0) colour[j] = colour[anchor];
                // Keep the margins darker than the ridge even in silhouette.
                // Offset the ridge a little towards the curl and taper both ends.
                float span = 4 * t * (1 - t);
                float ridge = across - .16f * sign;
                float stroke = t + span * (.12f - .22f * ridge * ridge);
                var dye = Vector2.Lerp(shade, light, stroke) + side * (.09f * span * across);
                // Broad ink valleys in Down.png keep the base dark through the battle
                // camera mip levels. Negative U selects the tuft projection in the toon pass.
                Vector2 brushRoot = rose ? new Vector2(.6809f, .0569f) : new Vector2(.3872f, .4044f);
                Vector2 run = rose ? new Vector2(-.0647f, .1038f) : new Vector2(.0435f, .1193f);
                var tuft = brushRoot + run * t + new Vector2(-run.y, run.x) * (.24f * across * span);
                uv.Add(new Vector4(dye.x, dye.y, -tuft.x, tuft.y));
                bind.Add((pos[j] - box.min) / box.size.y);
                float bend = t * t * (1.45f - .45f * t) * unit * length;
                wave[j] = wave[anchor] + sway * (bend * (1 - delay * t));
                ends[j] = ends[anchor] + sway * (bend * delay * t);
                rise[j] = rise[anchor] + flick * bend;
                j++;
            }
            int start = j;
            Point(root, (root - arc).normalized, 0, 0);
            for (int i = 0; i < rings; i++)
            {
                float t = (i + .5f) / rings;
                var u = Vector3.Lerp(root, arc, t);
                var v = Vector3.Lerp(arc, end, t);
                var centre = Vector3.Lerp(u, v, t);
                var axis = (v - u).normalized;
                var depth = Vector3.Cross(axis, wide);
                // Flatten towards the returning edge. Use the slope of both
                // ellipse radii so grazing light follows the taper.
                float bell = Mathf.Sqrt(t * (1 - t));
                float taper = 2.46f - 1.96f * t;
                float radius = width * bell * taper;
                float thickness = .56f - .2f * t;
                float slope = width * ((.5f - t) * taper / bell - 1.96f * bell);
                float speed = 2 * (v - u).magnitude;
                for (int k = 0; k < sides; k++)
                {
                    float angle = 2 * Mathf.PI * k / sides;
                    float x = Mathf.Cos(angle), y = Mathf.Sin(angle);
                    float tilt = (.2f * radius * y * y - slope * thickness) / speed;
                    var n = (wide * (thickness * x) + depth * y + axis * tilt).normalized;
                    int next = j + (k == sides - 1 ? 1 - sides : 1);
                    if (i == 0) Face(start, next, j);
                    else { Face(j - sides, next - sides, next); Face(j - sides, next, j); }
                    if (i == rings - 1) Face(j, next, start + size - 1);
                    Point(centre + (wide * x + depth * (thickness * y)) * radius, n, t, x);
                }
            }
            Point(end, (end - arc).normalized, 1, 0);
        }

        if (evolved)
        {
            // Follow each arc, leaving its coral tip and the gap between tails clear.
            foreach (int s in new[] { -1, 1 })
            {
                Lock(new(125*s,-353,483), new(248*s,-510,478), new(298*s,-397,605), 44);
                Lock(new(185*s,-388,531), new(290*s,-505,598), new(311*s,-373,690), 41, true);
                Lock(new(226*s,-361,612), new(341*s,-448,681), new(303*s,-302,779), 36);
                Lock(new(250*s,-286,702), new(366*s,-331,809), new(247*s,-261,847), 31, true);
                Lock(new(195*s,-271,521), new(322*s,-270,441), new(306*s,-298,617), 43);
                Lock(new(287*s,-315,612), new(407*s,-334,646), new(336*s,-274,771), 40, true);
            }
            // The exposed left lobe needs both a second row outside and a
            // return stroke on its inside. Fold the ends back into the arc.
            Lock(new(-206,-309,502), new(-352,-345,490), new(-311,-381,628), 49, true);
            Lock(new(-279,-320,596), new(-411,-367,580), new(-351,-351,730), 46);
            Lock(new(-226,-292,716), new(-371,-227,729), new(-287,-240,830), 45, true);
            Lock(new(-158,-312,551), new(-71,-435,640), new(-145,-389,710), 53, true);
            Lock(new(-227,-326,680), new(-85,-378,736), new(-157,-285,806), 43);
            Lock(new(242,-326,641), new(369,-371,617), new(323,-391,728), 44, true);
            Lock(new(122,-467,572), new(197,-574,646), new(112,-488,718), 42, true);
            Lock(new(129,-408,635), new(56,-560,721), new(134,-480,780), 31);
        }
        else
        {
            Lock(new(-73,-407,514), new(-187,-507,569), new(-162,-388,689), 48);
            Lock(new(-34,-457,530), new(-117,-566,614), new(-132,-428,710), 43, true);
            Lock(new(9,-464,572), new(53,-589,657), new(-49,-479,760), 42);
            Lock(new(73,-418,499), new(157,-527,557), new(86,-448,648), 38, true);
            Lock(new(145,-359,558), new(249,-479,592), new(170,-409,698), 42);
            Lock(new(146,-293,620), new(277,-394,702), new(190,-321,784), 30, true);
            Lock(new(-199,-309,548), new(-332,-310,570), new(-267,-283,670), 38, true);
            Lock(new(209,-320,491), new(337,-335,538), new(267,-320,651), 35);
            Lock(new(-47,-396,669), new(-127,-517,768), new(-43,-399,820), 32);
            Lock(new(17,-340,759), new(138,-442,828), new(109,-324,863), 29, true);
        }
        mesh.vertices = pos;
        mesh.normals = normal;
        mesh.tangents = broad;
        mesh.boneWeights = skin;
        mesh.SetUVs(0, uv);
        mesh.SetUVs(2, bind);
        if (colour.Length > 0) mesh.colors32 = colour;
        mesh.SetTriangles(faces, 0, false);
        mesh.bounds = box;
    }



    // Ali's bare forehead and temple: how far in front of the middle, in thousandths of the body (fits to the mesh; LingmuToon has the first one too).
    static float Brow(float x, float h)
    {
        float a = x * x * 1e-4f, u = h * .01f;
        return 133.687f - 50.276f * a + 10.619f * u - 64.855f * u * u + 13.941f * a * u + 59.154f * a * a + 284.685f * u * u * u - 20.465f * a * u * u - 267.598f * u * u * u * u;
    }
    static readonly Vector2[] TempleLine = { new(84, 118.2f), new(88, 117.6f), new(90, 116.9f), new(91.6f, 115.9f), new(92.6f, 113.9f), new(94.5f, 109.3f), new(97.9f, 102.1f), new(99, 98.8f), new(103, 88.3f) };
    static float TempleDepth(float x)
    {
        int k = 1; while (k < TempleLine.Length - 1 && x > TempleLine[k].x) k++;
        return Mathf.Lerp(TempleLine[k - 1].y, TempleLine[k].y, Mathf.InverseLerp(TempleLine[k - 1].x, TempleLine[k].x, x));
    }

    // Paint across the original UV seams. Blue is free on the humanoid meshes
    // (red minus green carries relief). Keep UV3 as the undeformed bind surface.
    static void Portrait(Mesh mesh, Vector3[] vertices, string id)
    {
        (float eye, float gap, float forehead, float slope, float edge, float top, float chin) = id switch
        {
            "H01_hero"       => (727, 47, 137, .0037f, 95, 86, 88),
            "B01_npc_granny" => (748, 55, 144, .00246f, 111, 88, 109),
            "B02_npc_ali"    => (770, 55, 148, .0025f, 104, 98, 103),
            "B03_npc_lumi"   => (727, 59, 137, .0021f, 112, 98, 96),
            _ => default
        };
        var b = mesh.bounds;
        float unit = b.size.z * .001f;
        if (eye == 0 || unit <= 0) return;
        var colour = mesh.colors32;
        var normals = mesh.normals;
        var broad = mesh.tangents;
        if (colour.Length != vertices.Length || normals.Length != vertices.Length || broad.Length != vertices.Length) return;
        bool ali = id == "B02_npc_ali", lumi = id == "B03_npc_lumi", granny = id == "B01_npc_granny";
        for (int i = 0; i < vertices.Length; ++i)
        {
            colour[i].b = 0;
            var p = (vertices[i] - b.center) / unit;
            float x = Mathf.Abs(p.x), h = 500 - p.z - eye, d = -p.y;
            // 12-25 (Claude): what is left of Ali's old lashes stood out sideways from the corners of his eyes as two small thorns: laid down on the temple.
            if (ali && x > 84 && x < 100 && h > 2 && h < 27.5f)
            {
                float temple = TempleDepth(x); if (d > temple + .8f && d < 124.9f) { vertices[i].y += (d - temple - .1f) * unit; d = temple + .1f; }
            }
            if (x >= edge || h >= top || h <= -chin || d <= 48) continue;
            // Stop at the fringe and the two wire frames, including Lumi's
            // small floating nose pads. The lower cheek sits ahead of the brow.
            float front = forehead - slope * x * x + 17 * Fade((6 - h) / 36);
            if (lumi)
            {
                float limit = x < 16 && h < -8 ? 146 : x < 30 && h > -24 && h < -8 ? 125.5f : 130.6f;
                front = Mathf.Min(front, limit);
            }
            if (granny)
            {
                // The old raised lashes reach the rim but remain behind the new gold wire.
                bool lash = x > 26 && x < 95 && h > -8 && h < 22;
                front = lash ? 140 : Mathf.Min(front, 139);
            }
            float skin = Fade((top - h) / 20) * Fade((h + chin) / 20) * Fade((edge - x) / 16)
                * Fade((d - 48) / 19) * Fade((front + 2 - d) / 4);
            // The lower side locks cross the jawline in projection.
            if (lumi) skin *= 1 - Fade((x - 53) / 16) * Fade((-h - 43) / 11);
            if (ali) skin *= 1 - Fade((x - 84) / 10) * Fade((-h - 20) / 12);
            if (skin <= 0) continue;
            colour[i].b = (byte)Mathf.RoundToInt(255 * skin);

            // Fit the whites and recessed pupils to one arc without changing
            // the frontal projection. Keep a small depth separation between layers.
            float dx = (x - gap) / 33, dy = (h - 2) / 34;
            float socket = Fade((1.60f - dx * dx - dy * dy) / .56f);
            float arc = (ali ? 135 - .00225f * x * x : 129 - .0036f * x * x) - .065f * h;
            float fill = ali ? .95f : lumi ? .72f : granny ? 0 : .58f;
            vertices[i].y -= unit * fill * skin * socket * Mathf.Max(0, arc - d);

            // A single continuous volume for the lids and cheeks, skinned with
            // the head. Keep the small nose ridge, even under a side light.
            float nose = Fade(1 - x / 20) * Fade(1 - Mathf.Abs(h + 25) / 18);
            float blend = skin * (Mathf.Lerp(.77f, 1, socket) - .44f * nose);
            // 12-25 (Claude): the lock over Ali's forehead was lit like the forehead under it. (Its colour is told apart in the shader.)
            if (ali && x < 46 && h > 10) blend *= 1 - Fade((d - Brow(x, h) - Mathf.Lerp(1.2f, 4.6f, Fade((x - 27) / 6))) / 1.4f) * Fade((h - 10) / 4);
            var arcNormal = new Vector3(.0062f * p.x, -1, -.006f * h - .045f).normalized;
            normals[i] = Vector3.Lerp(normals[i], arcNormal, blend).normalized;
            var n = Vector3.Lerp((Vector3)broad[i], arcNormal, blend).normalized;
            broad[i] = new Vector4(n.x, n.y, n.z, broad[i].w);
        }
        mesh.vertices = vertices;
        mesh.bounds = b;
        mesh.normals = normals;
        mesh.tangents = broad;
        mesh.colors32 = colour;

        if (granny && mesh.subMeshCount == 1)
        {
            // Two stray crescents branch off the glasses. Clip only their faces,
            // keeping the bridge, temples, hinges and all skinning indices intact.
            int Temple(int index)
            {
                var q = (vertices[index] - b.center) / unit;
                float x = Mathf.Abs(q.x), y = 500 - q.z - eye;
                if (x <= 102 || x >= 119 || q.y <= -159 || q.y >= -149 || y <= -31 || y >= 5) return 0;
                return y < -16 || y > -11 ? 2 : 1;
            }
            var triangles = mesh.triangles;
            int count = 0;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int a = Temple(triangles[i]), c = Temple(triangles[i + 1]), d = Temple(triangles[i + 2]);
                if (a != 0 && c != 0 && d != 0 && (a == 2 || c == 2 || d == 2)) continue;
                for (int j = 0; j < 3; j++) triangles[count++] = triangles[i + j];
            }
            if (count < triangles.Length) mesh.SetTriangles(triangles, 0, count, 0, false);
        }

        static float Fade(float t) => Mathf.SmoothStep(0, 1, t);
    }

    // Ali and the innkeeper have deep, permanently open mouths. When the speech
    // cels are active, bring just the recessed surface up to the curve between
    // the two lips. Keep the original topology, weights and smile at rest.
    static void SpeechSurface(Mesh mesh, Vector3[] vertices, bool ali)
    {
        var b = mesh.bounds;
        float h = b.size.z;
        float radius = h * (ali ? .148f : .150f);
        var eye = b.center + new Vector3(0, -h * (ali ? .010f : .008f), h * (.5f - (ali ? .770f : .793f)));
        var normals = mesh.normals;
        var tangents = mesh.tangents;
        var dv = new Vector3[vertices.Length];
        var dn = new Vector3[vertices.Length];
        var dt = new Vector3[vertices.Length];
        float width = ali ? .34f : .26f;
        for (int i = 0; i < vertices.Length; i++)
        {
            var p = (vertices[i] - eye) / radius;
            float fade = Mathf.Max(Mathf.Abs(p.x) / width, Mathf.Abs(p.z - .406f) / .20f);
            if (fade >= 1 || p.y > -.31f) continue;
            float weight = Mathf.SmoothStep(1, 0, (fade - .76f) / .24f);
            // Ali's lower lip must remain in front of the cavity when he bows.
            float slope = ali ? .22f : .46f;
            float surface = (ali ? .943f : .795f) - slope * (p.z - .40f) - .74f * p.x * p.x;
            float depth = surface + p.y;
            if (depth <= -.035f) continue;
            // Leave the inner mouth behind the lip instead of collapsing every layer onto it.
            dv[i].y = -Mathf.Max(depth, 0) * radius * weight * (ali ? .98f : 1f);
            var normal = new Vector3(1.48f * p.x, -1, slope).normalized;
            weight *= Mathf.SmoothStep(0, 1, (depth + .035f) / .06f);
            dn[i] = (normal - normals[i]) * weight;
            if (tangents.Length == vertices.Length) dt[i] = (normal - (Vector3)tangents[i]) * weight;
        }
        mesh.AddBlendShapeFrame("SpeechSurface", 100, dv, dn, dt);
    }


    // In thousandths of body height, along the imported -Z up axis.
    // Compress the painted lids and lift the cheek. Fade at glasses and fringe.
    static void LidAccent(Mesh mesh, Vector3[] vertices, string id)
    {
        (float eye, float gap, float depth) = id switch {
            "H01_hero" => (727f, 47f, 130f),
            "B01_npc_granny" => (748f, 55f, 139f),
            "B02_npc_ali" => (770f, 55f, 126f),
            "B03_npc_lumi" => (727f, 59f, 118f),
            _ => default
        };
        float unit = mesh.bounds.size.z / 1000;
        if (eye == 0 || unit <= 0) return;
        var centre = mesh.bounds.center;
        var lift = new Vector3[vertices.Length];
        bool closed = id == "B01_npc_granny";
        var raise = closed ? null : new Vector3[lift.Length];
        var knit = closed ? null : new Vector3[lift.Length];
        for (int i = 0; i < lift.Length; ++i)
        {
            var p = (vertices[i] - centre) / unit;
            float x = Mathf.Abs(p.x) - gap, h = 500 - p.z - eye;
            if (Mathf.Abs(x) >= 47 || h < -48 || p.y >= -39) continue;
            // The upper lash is at +27. Follow the original painted arch above
            // it, stopping short of Lumi's separate frames and the front curls.
            if (!closed && h > 26)
            {
                float arch = id == "B03_npc_lumi" ? 69 : 56;
                float surface = id == "B02_npc_ali" ? 141 : id == "B03_npc_lumi" ? 131 : 134;
                float pad = Mathf.SmoothStep(0, 1, (42 - Mathf.Abs(x)) / 25)
                    * Mathf.SmoothStep(0, 1, (31 - Mathf.Abs(h - arch)) / 23)
                    * Mathf.SmoothStep(0, 1, (-p.y - 85) / 22)
                    * Mathf.SmoothStep(0, 1, (surface + 6 + p.y) / 10);
                float inner = Mathf.SmoothStep(1, 0, (x + 22) / 43);
                float side = Mathf.Sign(p.x);
                raise[i].z = -unit * pad * (7.6f + 1.2f * side);
                knit[i] = unit * pad * new Vector3(-side * inner * 3, -inner, 5 - 10 * inner);
            }
            if (h > 65) continue;
            float face = Mathf.SmoothStep(0, 1, (47 - Mathf.Abs(x)) / 25)
                * Mathf.SmoothStep(0, 1, (-p.y - 39) / 25) * Mathf.SmoothStep(0, 1, (depth + 12 + p.y) / 16);
            // The upper edge of Ali's recessed mouth is already flattened by SpeechSurface.
            if (id == "B02_npc_ali")
                face *= Mathf.SmoothStep(0, 1, Mathf.Max((Mathf.Abs(p.x) - 36) / 36, (h + 35) / 18));
            float cheek = Mathf.SmoothStep(0, 1, (29 - Mathf.Abs(h + 19)) / 21);
            float brow = Mathf.SmoothStep(0, 1, (38 - Mathf.Abs(h - 27)) / 31) * Mathf.Clamp(1 - x * .012f, .5f, 1.2f);
            if (!closed) brow *= Mathf.SmoothStep(1, 0, (h - 30) / 16);
            lift[i].z = -unit * face * (closed ? .6f * cheek + 3 * brow : 5.6f * cheek - 4.3f * brow);
        }
        mesh.AddBlendShapeFrame("LidAccent", 100, lift, null, null);
        if (closed) return;
        mesh.AddBlendShapeFrame("BrowLift", 100, raise, null, null);
        mesh.AddBlendShapeFrame("BrowKnit", 100, knit, null, null);
    }


    // Independent from the lid and vowel atlas. The jaw opens around the ear line
    // while the upper cheek rolls toward the nose and both corners turn upward.
    static void FaceRelief(Mesh mesh, Vector3[] v, string id)
    {
        (float eye, float halfSpan, float mouth, float glasses) = id switch {
            "H01_hero" => (727f, 47f, 53f, 0f),
            "B01_npc_granny" => (748f, 55f, 66f, 139f),
            "B02_npc_ali" => (770f, 55f, 60f, 0f),
            "B03_npc_lumi" => (727f, 59f, 58f, 118f),
            _ => default
        };
        float unit = mesh.bounds.size.z / 1000;
        if (eye == 0 || unit <= 0) return;
        var centre = mesh.bounds.center;
        var cheek = new Vector3[v.Length];
        var roll = id == "B01_npc_granny" ? null : new Vector3[v.Length];
        var jaw = new Vector3[v.Length];
        for (int i = 0; i < v.Length; i++)
        {
            var p = (v[i] - centre) / unit;
            float x = Mathf.Abs(p.x), h = 500 - p.z - eye;
            if (x >= 129 || p.y >= -48 || h > 10 || h < -mouth - 70) continue;
            float front = Mathf.SmoothStep(0, 1, (-p.y - 48) / 40);
            // Let the speech surface own the deep cavity. Lift the cheeks and chin around it.
            if (id == "B02_npc_ali")
                front *= Mathf.SmoothStep(0, 1, Mathf.Max((x - 36) / 36, (-h - 76) / 30));
            float skin = glasses == 0 ? front : front * Mathf.SmoothStep(0, 1, (glasses + 15 + p.y) / 15);
            float dx = (x - 1.08f * halfSpan) / 63, dy = (h + mouth - 19) / 43;
            float bulge = skin * Pad(dx, dy);
            // Tilt both the fine and welded lighting normals with the slope of
            // the cheek pad. Only the skin outside the recessed lips rolls out.
            if (roll != null && bulge > 0)
                roll[i] = 16 * Mathf.Sqrt(skin * bulge) * new Vector3(Mathf.Sign(p.x) * dx / 63, 0, -dy / 43);
            float corner = skin * Mathf.SmoothStep(0, 1, (x - 4) / 22) * Pad((x - 25) / 46, (h + mouth) / 32);
            cheek[i] = unit * new Vector3(Mathf.Clamp(p.x / 20, -1, 1) * (3 * bulge + 1.4f * corner),
                (roll == null ? -3.5f : -4f) * bulge, -4.6f * bulge - 3.1f * corner);
            float lower = front * Mathf.SmoothStep(0, 1, (109 - x) / 44)
                * Mathf.SmoothStep(0, 1, (-h - mouth + 26) / 51) * Mathf.SmoothStep(0, 1, (h + mouth + 70) / 34);
            jaw[i] = unit * lower * new Vector3(-.026f * p.x, (-h - 25) * .064f, (35 - p.y) * .084f);
        }
        mesh.AddBlendShapeFrame("CheekLift", 100, cheek, roll, roll);
        mesh.AddBlendShapeFrame("JawOpen", 100, jaw, null, null);

        static float Pad(float x, float y)
        {
            float weight = Mathf.Max(0, 1 - x * x - y * y);
            return weight * weight;
        }
    }

    void OnPostprocessModel(GameObject g)
    {
        // T02 is authored around the grip pivot along local Z. Narrow only
        // the handle below the upper ferrule. Keep the head and strike point.
        if (assetPath == "Assets/Art/Props/T02_pickaxe/T02_pickaxe.fbx")
        {
            foreach (var filter in g.GetComponentsInChildren<MeshFilter>(true))
            {
                var part = filter.sharedMesh;
                if (!part) continue;
                var points = part.vertices;
                var size = part.bounds.size;
                if (size.z <= Mathf.Max(size.x, size.y)) continue;
                float sign = Mathf.Sign(part.bounds.center.z);
                for (int i = 0; i < points.Length; ++i)
                {
                    if (points[i].z * sign >= size.z * .10f) continue;
                    points[i].x *= .70f;
                    points[i].y *= .70f;
                }
                part.vertices = points;
                part.RecalculateBounds();
            }
            return;
        }
        if (!assetPath.StartsWith("Assets/Art/Characters/")) return;
        foreach (var r in g.GetComponentsInChildren<Renderer>(true))
        {
            var mesh = r is SkinnedMeshRenderer sk ? sk.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
            if (!mesh || mesh.vertexCount == 0) continue;
            var v = mesh.vertices; var b = mesh.bounds;
            float h = Mathf.Max(b.size.y, 1e-4f);
            var bind = new Vector3[v.Length];
            for (int i = 0; i < v.Length; i++) bind[i] = (v[i] - b.min) / h;
            mesh.SetUVs(2, bind);
            if (r is not SkinnedMeshRenderer) continue;
            string id = System.IO.Path.GetFileNameWithoutExtension(assetPath);
            Portrait(mesh, v, id);
            if (id is "B02_npc_ali" or "B11_npc_innkeeper") SpeechSurface(mesh, v, id == "B02_npc_ali");
            else Sculpt(mesh, v, id);
            LidAccent(mesh, v, id);
            FaceRelief(mesh, v, id);
        }
    }
}
