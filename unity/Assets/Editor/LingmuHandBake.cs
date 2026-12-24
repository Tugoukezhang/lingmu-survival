using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// H01 contains a full skeleton. The imported skin binds the entire finger pad to
// Middle, leaving Index, Ring and Pinky empty. Preserve the original atlas and
// longitudinal knuckle falloffs and share the skin only between adjacent digits.
public class LingmuHandBake : AssetPostprocessor
{
    public override uint GetVersion() => 11;
    public override int GetPostprocessOrder() => 70;

    void OnPostprocessModel(GameObject model)
    {
        string id = System.IO.Path.GetFileNameWithoutExtension(assetPath);
        if (id is not ("H01_hero" or "B01_npc_granny" or "B02_npc_ali" or "B03_npc_lumi") ||
            assetPath != $"Assets/Art/Characters/{id}/{id}.fbx") return;
        foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            Bind(skin, id);
    }

    static void Bind(SkinnedMeshRenderer skin, string id)
    {
        bool granny = id == "B01_npc_granny", ali = id == "B02_npc_ali", lumi = id == "B03_npc_lumi";
        var mesh = skin.sharedMesh;
        if (!mesh || mesh.bounds.size.z <= 0) return;
        var bones = new List<Transform>(skin.bones);
        var bind = new List<Matrix4x4>(mesh.bindposes);
        var source = mesh.boneWeights;
        var weights = (BoneWeight[])source.Clone();
        if (bones.Count != bind.Count || weights.Length != mesh.vertexCount) return;
        var targets = new Dictionary<int, int[]>();
        var thumbs = new Dictionary<int, int>();
        foreach (var side in new[] { "Left_", "Right_" })
        {
            int wrist = bones.FindIndex(b => b && b.name == side + "Hand");
            if (wrist < 0) return;
            foreach (var joint in new[] { "Proximal", "Intermediate", "Distal" })
            {
                var ids = new int[lumi ? 5 : 4];
                int i = 0;
                foreach (var digit in new[] { "Index", "Middle", "Ring", "Pinky", "Thumb" })
                {
                    if (i == ids.Length) break;
                    string name = side + digit;
                    string path = name + "Proximal";
                    if (joint != "Proximal") path += "/" + name + "Intermediate";
                    if (joint == "Distal") path += "/" + name + "Distal";
                    var bone = bones[wrist].Find(path);
                    if (!bone) return;
                    int index = bones.IndexOf(bone);
                    if (index < 0)
                    {
                        index = bones.Count;
                        bones.Add(bone);
                        bind.Add(bone.worldToLocalMatrix * bones[wrist].localToWorldMatrix * bind[wrist]);
                    }
                    ids[i++] = index;
                }
                targets.Add(ids[1], ids);
                if (lumi && joint == "Proximal") thumbs.Add(wrist, ids[4]);
            }
        }

        static BoneWeight Pair(int a, int b, float t) => new BoneWeight {
            boneIndex0 = t > .5f ? b : a, boneIndex1 = t > .5f ? a : b,
            weight0 = Mathf.Max(t,1-t), weight1 = Mathf.Min(t,1-t) };
        var v = mesh.vertices;
        var parts = new List<(int bone, float weight)>(8);
        float unit = mesh.bounds.size.z / 1000;
        for (int k = 0; k < weights.Length; ++k)
        {
            // A few sleeve vertices also carry tiny Middle weights. Keep those untouched.
            float x = Mathf.Abs(v[k].x) / unit, y = v[k].y / unit;
            if (x < (lumi ? 347 : granny || ali ? 367 : 272)) continue;
            var old = weights[k];
            // Lumi's thumb pads were almost entirely bound to Middle. Move the
            // uncovered tips onto her existing thumb chains; leave the cuff alone.
            if (lumi && y < -37 && x > 360)
            {
                int owner = -1;
                foreach (int bone in new[] { old.boneIndex0, old.boneIndex1, old.boneIndex2, old.boneIndex3 })
                    if (targets.ContainsKey(bone) || thumbs.ContainsKey(bone)) { owner = bone; break; }
                if (owner >= 0)
                {
                    string stem = bones[owner].name.StartsWith("Left_") ? "Left_Thumb" : "Right_Thumb";
                    float flex = Mathf.Clamp((x - 362) / 12, 0, 2);
                    int a = bones.FindIndex(b => b && b.name == stem + (flex < 1 ? "Proximal" : "Intermediate"));
                    int b = bones.FindIndex(q => q && q.name == stem + (flex < 1 ? "Intermediate" : "Distal"));
                    float t = flex < 1 ? flex : flex - 1;
                    weights[k] = Pair(a, b, t);
                    continue;
                }
            }
            if (!targets.ContainsKey(old.boneIndex0) && !targets.ContainsKey(old.boneIndex1) &&
                !targets.ContainsKey(old.boneIndex2) && !targets.ContainsKey(old.boneIndex3)) continue;

            // The fingers fan from 13 to 16 thousandths of a character height
            // apart along local -Y. Equal positions across UV seams give equal mixes.
            float reach = Mathf.InverseLerp(300, 341, Mathf.Abs(v[k].x) / unit);
            float lane = Mathf.Clamp((45 + 5 * reach + v[k].y / unit) / (13.2f + 2.8f * reach), 0, 3);
            if (granny) lane = Mathf.Clamp((y + 26) / 20, 0, 3);
            if (lumi) lane = Mathf.Clamp((y + 26.5f) / 14, 0, 3);
            // 12-24 (Claude, owner: "所有人物…感觉得精修了"): Ali's four tips were angular wedges; they are built below like everybody's.
            if (ali)
            {
                if (y < -55) continue;
                lane = Mathf.Clamp((y + 41.7f) / 19, 0, 3);
            }
            int first = Mathf.Min(2, (int)lane);
            float mix = Mathf.SmoothStep(0, 1, lane - first);
            parts.Clear();
            void Add(int bone, float weight)
            {
                if (weight <= 0) return;
                if (targets.TryGetValue(bone, out var row))
                {
                    if (mix < 1) parts.Add((row[first], weight * (1 - mix)));
                    if (mix > 0) parts.Add((row[first + 1], weight * mix));
                }
                else parts.Add((bone, weight));
            }
            Add(old.boneIndex0, old.weight0); Add(old.boneIndex1, old.weight1);
            Add(old.boneIndex2, old.weight2); Add(old.boneIndex3, old.weight3);
            parts.Sort((a, b) => b.weight.CompareTo(a.weight));
            while (parts.Count < 4) parts.Add(default);
            float sum = parts[0].weight + parts[1].weight + parts[2].weight + parts[3].weight;
            if (sum <= 0) continue;
            weights[k] = new BoneWeight {
                boneIndex0 = parts[0].bone, weight0 = parts[0].weight / sum,
                boneIndex1 = parts[1].bone, weight1 = parts[1].weight / sum,
                boneIndex2 = parts[2].bone, weight2 = parts[2].weight / sum,
                boneIndex3 = parts[3].bone, weight3 = parts[3].weight / sum
            };
        }

        // H01's fingers are a single solid pad. Keep its palm, thumb and UV islands.
        // Rebuild only the closed end after the atlas unwrap, before hair / face shapes.
        if (mesh.subMeshCount != 1 || mesh.blendShapeCount != 0) return;
        var points = new List<Vector3>(v);
        var shading = new List<Vector3>(mesh.normals);
        var volume = new List<Vector4>(mesh.tangents);
        var colors = new List<Color32>(mesh.colors32);
        // H01's new fingers sample a single UV triangle per hand. Carry their
        // broad skin values in the existing signed toon relief (R minus G).
        bool hero = id == "H01_hero" && colors.Count == v.Length, inked = colors.Count == v.Length;
        void Relief(int i, float value)
        {
            var c = colors[i];
            int level = Mathf.RoundToInt(Mathf.Clamp(value, -.30f, .09f) * 255);
            c.r = (byte)Mathf.Max(0, level);
            c.g = (byte)Mathf.Max(0, -level);
            colors[i] = c;
        }
        // Grade the original palm and thumb before duplicating the UV rim.
        if (hero)
            for (int i = 0; i < v.Length; ++i)
            {
                float x = Mathf.Abs(v[i].x) / unit;
                if (x <= 258) continue;
                float y = v[i].y / unit;
                float back = Mathf.SmoothStep(0, 1, (Mathf.Abs(v[i].z) / unit - 562) / 24);
                float thumb = Mathf.SmoothStep(0, 1, (-y - 53) / 22);
                float pad = Mathf.Clamp01(1 - Mathf.Abs(y + 28) / 28);
                float tone = Mathf.Lerp(-.056f - .10f * pad, .049f * pad, back) + thumb * .047f;
                var c = colors[i];
                float old = (c.r - c.g) / 255f;
                Relief(i, Mathf.Lerp(old, old * .58f + tone, Mathf.SmoothStep(0, 1, (x - 258) / 28)));
            }
        var uv = new List<Vector2>(mesh.uv);
        if (lumi)
        {
            // Move the four lip vertices of B03's palm island past its dark
            // border. The wrist and thumb stay on their original paint.
            for (int j = 0; j < uv.Count; ++j)
            {
                var texel = uv[j] * 4096;
                if (v[j].x > 380 * unit && texel.x < 96 && Mathf.Abs(texel.y - 2446) < 12)
                    uv[j] += Vector2.up * (17f / 4096);
            }
        }
        var oldUV = new List<Vector2>();
        mesh.GetUVs(7, oldUV);
        var rig = new List<BoneWeight>(weights);
        var triangles = new List<int>(mesh.triangles);
        if (!Hand(1) || !Hand(-1)) { Debug.LogError($"{id} finger pad boundary changed"); return; }
        var bounds = mesh.bounds;
        if (inked) Bare();
        mesh.SetVertices(points);
        mesh.SetNormals(shading);
        mesh.SetTangents(volume);
        if (colors.Count > 0) mesh.SetColors(colors);
        mesh.SetUVs(0, uv);
        if (oldUV.Count > 0) mesh.SetUVs(7, oldUV);
        skin.bones = bones.ToArray();
        mesh.bindposes = bind.ToArray();
        mesh.boneWeights = rig.ToArray();
        mesh.SetTriangles(triangles, 0, false);
        mesh.bounds = bounds;

        // 12-24 (Claude): alpha 0 = bare arm, from the cuff to the finger tips. Lingmu/Toon lights it as skin (the atlas says it too, but cream cuffs come close).
        // Where the cuff ends along the arm, how thick the arm may be there, and from where on everything is hand: thousandths of the height, read off the meshes.
        void Bare()
        {
            (float from, float thick, float hand) = granny ? (314f, 46f, 330f) : ali ? (250f, 36.5f, 320f) : lumi ? (341f, 50f, 350f) : (166f, 33.5f, 250f);
            int elbow = bones.FindIndex(b => b && b.name == "Left_LowerArm"); if (elbow < 0) return;
            var arm = new HashSet<int>(); for (int i = 0; i < bones.Count; i++) if (bones[i] && (bones[i].name.Contains("Arm") || bones[i].name.Contains("Hand") || bones[i].name.Contains("elbow") ||
                System.Array.Exists(new[] { "Thumb", "Index", "Middle", "Ring", "Pinky" }, f => bones[i].name.Contains(f)))) arm.Add(i);
            Vector3 axis = bind[elbow].inverse.GetColumn(3);
            for (int i = 0; i < points.Count; i++)
            {
                float x = Mathf.Abs(points[i].x) / unit; if (x < from) continue;
                var w = rig[i]; float on = (arm.Contains(w.boneIndex0) ? w.weight0 : 0) + (arm.Contains(w.boneIndex1) ? w.weight1 : 0) + (arm.Contains(w.boneIndex2) ? w.weight2 : 0) + (arm.Contains(w.boneIndex3) ? w.weight3 : 0);
                float away = new Vector2(points[i].y - axis.y, points[i].z - axis.z).magnitude / unit;
                if (on < .5f || (x < hand && away > thick)) continue;
                var c = colors[i]; c.a = 0; colors[i] = c;
            }
        }

        bool Hand(int sign)
        {
            // Recover the palm rim by cancelling interior edges, welding UV seams by position.
            var rim = new Dictionary<(Vector3, Vector3), int>();
            float cut = granny ? 391 : ali ? 396 : lumi ? 399 : 309.12f;
            bool Pad(int i) => points[i].x * sign > cut * unit && (granny || lumi || points[i].y > (ali ? -55 : -63) * unit);
            void Edge(int a, int b)
            {
                if (!rim.Remove((points[b], points[a]))) rim[(points[a], points[b])] = a;
            }
            var keep = new List<int>(triangles.Count);
            float largest = 0;
            int u = 0, v1 = 0, v2 = 0;
            for (int j = 0; j < triangles.Count; j += 3)
            {
                int a = triangles[j], b = triangles[j+1], c = triangles[j+2];
                if (!Pad(a) && !Pad(b) && !Pad(c))
                {
                    keep.Add(a); keep.Add(b); keep.Add(c);
                    continue;
                }
                Edge(a,b); Edge(b,c); Edge(c,a);
                // Sample the broadest intact finger paint, well inside its island.
                var s = uv[b] - uv[a]; var t = uv[c] - uv[a];
                float area = Mathf.Abs(s.x * t.y - s.y * t.x);
                if (area > largest && Pad(a) && Pad(b) && Pad(c)) { largest = area; u = a; v1 = b; v2 = c; }
            }
            if (rim.Count < (lumi ? 11 : 12) || largest == 0) return false;
            triangles = keep;
            var chain = new Dictionary<Vector3, Vector3>();
            int first = -1;
            float winding = 0;
            foreach (var pair in rim)
            {
                var (a,b) = pair.Key;
                chain[a] = b;
                winding += a.y * b.z - b.y * a.z;
                if (first < 0 || a.y > points[first].y) first = pair.Value;
            }
            // Use the original skin, not world-space matrices. The FBX importer
            // can mirror axes before updating the rest transform.
            int owner = -1;
            for (int i=0; i<v.Length; ++i)
                if (Pad(i) && targets.ContainsKey(source[i].boneIndex0))
                {
                    owner = source[i].boneIndex0;
                    break;
                }
            if (owner < 0) return false;
            bool left = bones[owner].name.StartsWith("Left_", System.StringComparison.Ordinal);
            string prefix = left ? "Left_Middle" : "Right_Middle";
            int[] Row(string joint) => targets[bones.FindIndex(b => b && b.name == prefix + joint)];
            var root = Row("Proximal"); var hinge = Row("Intermediate"); var tip = Row("Distal");
            int Vertex(Vector3 p, Vector3 n, BoneWeight bone)
            {
                int i = points.Count;
                points.Add(p); shading.Add(n); volume.Add(new Vector4(n.x,n.y,n.z,1));
                rig.Add(bone);
                if (colors.Count > 0) colors.Add(colors[u]);
                float mix = .33f + n.z * .12f;
                if (lumi)
                {
                    // The largest triangle is a dark crease on Lumi's old mitten.
                    // Carry the glove's painted palm-to-back gradient across the
                    // entire new patch, including the duplicate seam vertices.
                    // Coordinates in the 4096 px B03 atlas, identical for both eyes.
                    float depth = Mathf.Abs(p.z) / unit - 555;
                    float across = p.y / unit;
                    uv.Add(new Vector2(2321.1f - .52f * depth + .01f * across,
                        2426.1f + .50f * depth + .01f * across) / 4096);
                }
                else uv.Add(uv[u] + (uv[v1] - uv[u]) * .33f + (uv[v2] - uv[u]) * mix);
                if (oldUV.Count > 0) oldUV.Add(oldUV[u] + (oldUV[v1] - oldUV[u]) * .33f + (oldUV[v2] - oldUV[u]) * mix);
                return i;
            }
            // The FBX reader measures height as positive Z. Unity imports H01
            // facing -Z, so use the palm itself for axis and winding.
            float heightSign = Mathf.Sign(points[first].z);
            winding *= heightSign;
            var palm = new List<int>();
            int next = first;
            for (int j = 0; j < rim.Count; ++j)
            {
                int seam = Vertex(points[next], shading[next], rig[next]);
                volume[seam] = volume[next];
                if (colors.Count > 0) colors[seam] = colors[next];
                if (hero)
                {
                    // The finger island is slightly darker than the original back of H01's hand.
                    float back = Mathf.SmoothStep(0, 1, (Mathf.Abs(points[next].z) / unit - 574) / 10);
                    var shade = colors[next];
                    Relief(seam, (shade.r - shade.g) / 255f + .04f * back);
                }
                palm.Add(seam);
                if (!chain.TryGetValue(points[next], out var b) || !chain.TryGetValue(b, out var c)) return false;
                next = rim[(b,c)];
            }
            if (next != first) return false;
            if (winding < 0) palm.Reverse();
            void Face(int a, int b, int c)
            {
                triangles.Add(a);
                triangles.Add(winding < 0 ? c : b);
                triangles.Add(winding < 0 ? b : c);
            }

            // Four rounded profiles. Only the root ring shares the web between fingers.
            int[,] web = new int[4,12];
            // Millesimals of bind-pose stature, measured separately on the FBXs.
            float startX = granny ? 393 : ali ? 398 : lumi ? 401 : 311;
            float span = granny ? 21 : ali ? 19 : lumi ? 14 : 15;
            float centreY = granny ? 5.5f : ali ? -13.2f : lumi ? -5.5f : -26;
            float centreZ = granny ? 589 : ali ? 612.5f : lumi ? 566 : 574;
            float knuckle = granny ? 13.6f : ali ? 14.4f : lumi ? 8.9f : 12.6f;   // half the thickness of the palm where the fingers start
            float[] ends = { 344, 351, 347, 339 };
            float[] pip = left ? new[] { 315f,320,319,315 } : new[] { 306f,311,310,303 };
            float[] dip = left ? new[] { 327f,334,332,326 } : new[] { 319f,325,322,313 };
            float[] z = { 572.5f, 575, 575, 572.8f };
            float[] away = { -1.9f, -.6f, .6f, 1.5f };
            if (granny)
            {
                ends = new[] {431f,438,434,422};
                z = new[] {589f,590,589,587};
                pip = new[] {409f,412,410,405};
                dip = new[] {422f,427,424,414};
                away = new[] {-3f,-.8f,2,6};
            }
            if (lumi)
            {
                ends = new[] {425f,430,427,421};
                z = new[] {566f,567,567,566};
                pip = new[] {410f,412,411,409};
                dip = new[] {418f,422,420,415};
            }
            if (ali)
            {
                ends = new[] {436f,442,438,428};
                z = new[] {612.5f,613.5f,613,611.5f};
                pip = new[] {413.5f,412.5f,411,405};
                dip = new[] {425f,425.5f,423,415.5f};
                away = new[] {-5.5f,-2,1,5};
            }
            float baseTone = 0; if (inked) { foreach (int i in palm) baseTone += (colors[i].r - colors[i].g) / 255f; baseTone = Mathf.Clamp(baseTone / Mathf.Max(1, palm.Count), -.10f, .02f); }
            float[] stretch = { 0, .11f, .24f, .42f, .59f, .74f, .845f, .928f, .98f };
            float[] width = { 1, .98f, .96f, .94f, .94f, .89f, .82f, .65f, .38f };
            for (int digit = 0; digit < 4; ++digit)
            {
                int[] prior = null;
                var end = ends[digit];
                float pivot = pip[digit];
                float distal = dip[digit];
                float y = centreY + (digit - 1.5f) * span;
                var weight = new BoneWeight();
                for (int i = 0; i < stretch.Length; ++i)
                {
                    float f = stretch[i];
                    float x = Mathf.Lerp(startX, end, f);
                    float middle = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(pivot - 5, pivot + 5, x));
                    float pad = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(distal - 5, distal + 5, x));
                    int a = pad > 0 ? hinge[digit] : root[digit];
                    int b = pad > 0 ? tip[digit] : hinge[digit];
                    float blend = i == 0 ? 0 : pad > 0 ? pad : middle;
                    weight = Pair(a,b,blend);
                    var ring = new int[12];
                    for (int k = 0; k < 12; ++k)
                    {
                        if (i == 0 && digit > 0 && k >= 5 && k <= 7)
                        {
                            web[digit,k] = ring[k] = web[digit-1,(18-k)%12];
                            continue;
                        }
                        float c = Mathf.Cos(k * Mathf.PI / 6), s = Mathf.Sin(k * Mathf.PI / 6);
                        float cap = Mathf.InverseLerp(.74f, 1, f);
                        var n = new Vector3(sign * cap, c * width[i], s * width[i]).normalized;
                        float py = y + away[digit] * f + c * width[i] * (digit == 3 ? 6.6f : 7.25f) * (span / 15);
                        float pz = z[digit] + s * width[i] * (digit == 3 ? 9 : 10.1f);
                        if (granny || ali || lumi)
                        {
                            pz -= f * f * (digit == 3 ? 4 : digit == 2 ? 2.5f : 1);
                            if (lumi) pz = centreZ + (pz - centreZ) * .75f;
                        }
                        var w = weight;
                        if (i == 0)
                        {
                            py = y + (Mathf.Abs(c) > .85f ? Mathf.Sign(c) : c) * (.5f * span);
                            pz = z[digit] + Mathf.Clamp(2 * s, -1, 1) * (Mathf.Abs(c) > .85f ? .78f : 1) * knuckle;
                            if (digit < 3 && c > .85f)
                            {
                                w = new BoneWeight { boneIndex0 = root[digit], weight0 = .5f, boneIndex1 = root[digit+1], weight1 = .5f };
                                n = k == 0 ? Vector3.left * sign : new Vector3(-.28f * sign, 0, s).normalized;
                            }
                        }
                        n.z *= heightSign;
                        ring[k] = Vertex(new Vector3(x*sign, py, pz*heightSign) * unit, n, w);
                        if (hero)
                        {
                            // Keep the outside silhouette clean. Only facing sides cast
                            // a soft shadow into the gaps and it falls off towards the tip.
                            bool inside = c > 0 ? digit < 3 : digit > 0;
                            float gap = inside ? c * c * (1 - f * f) : 0;
                            float tipLight = Mathf.SmoothStep(0, 1, (f - .72f) / .28f);
                            // Round each pad into the light, with a shallow fold before the fingertip.
                            float fold = Mathf.Max(0, 1 - Mathf.Abs(f - .59f) * 6);
                            float roll = .085f * s - .043f - .23f * gap - .056f * fold;
                            Relief(ring[k], Mathf.Lerp(roll, .062f, tipLight));
                        }
                        else if (inked)
                        {
                            // The same soft shade between the fingers and behind the pads for the neighbours, on top of what their palm has.
                            bool inside = c > 0 ? digit < 3 : digit > 0;
                            float gap = inside ? c * c * (1 - f * f) : 0, fold = Mathf.Max(0, 1 - Mathf.Abs(f - .59f) * 6);
                            Relief(ring[k], baseTone + Mathf.Lerp(.060f * s - .010f - .20f * gap - .040f * fold, .045f, Mathf.SmoothStep(0, 1, (f - .72f) / .28f)));
                        }
                        if (i == 0) web[digit,k] = ring[k];
                    }
                    if (prior != null)
                        for (int k = 0; k < 12; ++k)
                        {
                            int j = (k+1)%12;
                            Face(prior[k], prior[j], ring[k]); Face(prior[j], ring[j], ring[k]);
                        }
                    prior = ring;
                }
                int apex = Vertex(new Vector3(end*sign,y + away[digit],z[digit]*heightSign) * unit, Vector3.right * sign, weight);
                if (hero) Relief(apex, .062f); else if (inked) Relief(apex, baseTone + .045f);
                for (int k = 0; k < 12; ++k) Face(prior[k], prior[(k+1)%12], apex);
            }
            // Follow the palm's broad light at the knuckles. The original lighting
            // vectors live in the tangent channel, separately from the surface normals.
            for (int d = 0; d < 4; ++d)
                for (int k = 0; k < 12; ++k)
                {
                    int j = web[d,k];
                    if (d > 0 && j == web[d-1,(18-k)%12]) continue;
                    // Gather only on the same side of the palm. Mixing opposed
                    // directions across this thin shell leaves a grazing light vector.
                    float height = points[j].z - centreZ * heightSign * unit;
                    Vector3 outward = Mathf.Abs(height) > 5 * unit ? Vector3.forward * Mathf.Sign(height) : shading[j];
                    Vector3 soft = default;
                    foreach (int q in palm)
                    {
                        var delta = (points[q] - points[j]) / unit;
                        Vector3 broad = volume[q];
                        float facing = Mathf.Max(0, Vector3.Dot(outward, broad));
                        soft += broad * (facing * facing / (25 + delta.sqrMagnitude));
                    }
                    if (soft.sqrMagnitude > 1e-10f)
                    {
                        // Keep the web's crease on the finger side instead of dragging
                        // a narrow triangle of shadow down the whole back of the hand.
                        var light = soft.normalized;
                        shading[j] = Vector3.Lerp(light, shading[j], .18f).normalized;
                        volume[j] = new Vector4(light.x, light.y, light.z, 1);
                    }
                }

            // Zip the old palm contour to the outside of the four knuckles.
            var edge = new List<int> { web[3,0] };
            for (int d=3; d>=0; --d) for (int k=1; k<=4; ++k) edge.Add(web[d,k]);
            edge.Add(web[0,5]); edge.Add(web[0,6]);
            for (int d=0; d<4; ++d) for (int k=7; k<=10; ++k) edge.Add(web[d,k]);
            edge.Add(web[3,11]);
            float Angle(int a) => Mathf.Repeat(Mathf.Atan2(points[a].z * heightSign / unit - centreZ, points[a].y / unit - centreY), 2 * Mathf.PI);
            // The rim can contain a short fold where the thumb meets the palm.
            int start = 0;
            for (int i=1; i<palm.Count; ++i) if (Angle(palm[i]) < Angle(palm[start])) start = i;
            int P(int i) => palm[(start+i)%palm.Count];
            int E(int i) => edge[i%edge.Count];
            int m = 0, r = 0;
            while (m < palm.Count || r < edge.Count)
            {
                if (r == edge.Count || (m < palm.Count && (m+1 < palm.Count ? Angle(P(m+1)) : 6.29f) <
                    (r+1 < edge.Count ? Angle(E(r+1)) : 6.29f)))
                {
                    Face(P(m), P(m+1), E(r)); ++m;
                }
                else { Face(P(m), E(r+1), E(r)); ++r; }
            }
            return true;
        }
    }
}
