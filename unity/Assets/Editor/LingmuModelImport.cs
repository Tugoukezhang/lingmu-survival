// Import settings for the Tripo models (docs/16):
//  - Art/Characters/<name>/      rigged characters → Humanoid avatar, so any humanoid motion can be shared between them
//  - Art/Characters/*_unrigged/  characters without a skeleton yet → plain mesh
//  - Art/Props/                  scenery → plain mesh, no animation
// Each model's texture sits next to it in a Textures folder (that is where Unity looks for it).
// Clip names are tidied ("Armature|walk.001" → "walk") and walk / run / idle style clips loop: LingmuModelImport.FixClips.
using System.Linq;
using UnityEditor;
using UnityEngine;

public class LingmuModelImport : AssetPostprocessor
{
    // bump when the rules below change: Unity then imports the affected models and textures again by itself
    // 2: textures 2048 (was 1024), sky / ground textures, pets as Generic
    // 3: pets re-rigged in Blender (tools/blender/rig_pet.py): idle / walk / run / happy clips, "happy" loops
    // 4: the player too (two-legged clips), so A01 is Generic as well
    // 5: model textures 4096 on PC with Kaiser mips, mip bias and 8x aniso (2048 on phones / web)
    // 6: town residents rigged in Blender (Generic, idle clips)
    // 7: round-2 models from the Tripo website (Smart Mesh P2.0, Tripo auto-rig "Unity Humanoid Compatible"): H0* = Humanoid
    // 8: round-2 quadruped pets P0* (Tripo quadruped rig + tools/blender/pet_motions.py clips): Generic
    // 9: cottage interior textures (Art/House) + crisp HD NPC portraits (Resources/UI/Portraits)
    // 10: characters carry "volume normals" in their tangents for the soft painterly shading (OnPostprocessModel, 11-28)
    // 11: Kit5 uncompressed 9-slice UI parts (slices.json) + crisp Kit/Icons sprites
    public override uint GetVersion() => 12;

    static System.Collections.Generic.Dictionary<string, Vector4> kit5Slices;
    static System.Collections.Generic.Dictionary<string, Vector4> Kit5Slices()
    {
        if (kit5Slices != null) return kit5Slices;
        kit5Slices = new System.Collections.Generic.Dictionary<string, Vector4>();
        var p = "Assets/Resources/UI/Kit5/slices.json";
        if (!System.IO.File.Exists(p)) return kit5Slices;
        var json = System.IO.File.ReadAllText(p);
        var rx = new System.Text.RegularExpressions.Regex("\"([^\"]+)\"\\s*:\\s*\\{\\s*\"border\"\\s*:\\s*\\[\\s*(\\d+)\\s*,\\s*(\\d+)\\s*,\\s*(\\d+)\\s*,\\s*(\\d+)\\s*\\]");
        foreach (System.Text.RegularExpressions.Match m in rx.Matches(json))
            kit5Slices[m.Groups[1].Value] = new Vector4(
                int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value),
                int.Parse(m.Groups[4].Value), int.Parse(m.Groups[5].Value));
        return kit5Slices;
    }

    static bool IsArt(string p) => p.StartsWith("Assets/Art/");
    // pets, the player and the town residents are rigged by tools/blender/rig_pet.py with their own skeleton: Generic;
    // the rest (Tripo-rigged, e.g. the innkeeper): Humanoid
    static bool IsOwnRig(string p) => (p.StartsWith("Assets/Art/Characters/A0") || p.StartsWith("Assets/Art/Characters/P0") || p.StartsWith("Assets/Art/Characters/B01_") || p.StartsWith("Assets/Art/Characters/B02_") || p.StartsWith("Assets/Art/Characters/B03_") || p.StartsWith("Assets/Art/Characters/B11_")) && !p.Contains("_unrigged");   // B11: innkeeper re-rigged by rig_pet.py (11-23)
    static bool IsRigged(string p) => p.StartsWith("Assets/Art/Characters/") && !p.Contains("_unrigged");
    static readonly string[] Looping = { "walk", "jog", "trot", "run", "idle", "look_around", "breath", "alive", "talk", "dig", "shovel", "water", "sleep", "eat", "swim", "fish_wait", "hover", "sit_tame", "perch", "tin_lounge", "tin_wobble" };   // sit_idle loops via "idle"; hover/sit_tame/perch: 雾林之主 (12-05); tin_lounge/tin_wobble: QX-C pet-on-tin loops (12-13, idle_* covered by "idle")
    // text-to-motion clips come back named after the Chinese prompt: short names the game asks for
    // Tripo text-to-motion clips are named after their prompt: short names (11-22: tool motions, owner "拿着稿子锤石头的动作也没有")
    static readonly (string key, string name)[] PromptClips = { ("网", "net_throw"), ("浇水", "water"), ("捡起", "pick_up"),
        ("镐子", "pick_strike"), ("斧头", "axe_chop"), ("锄头", "hoe_dig"), ("奔跑", "joy_dash") };

    void OnPreprocessModel()
    {
        if (!IsArt(assetPath)) return;
        var mi = (ModelImporter)assetImporter;
        mi.importCameras = false;
        mi.bakeAxisConversion = true;      // Tripo exports Z-up: bake the turn into the mesh, so the model's own rotation is plain (otherwise placing it with a yaw tips it over)
        mi.importLights = false;
        mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        mi.materialSearch = ModelImporterMaterialSearch.Local;
        if (IsRigged(assetPath))
        {
            // pets are animals: their skeletons don't map to a human one, so they keep their own clips (Generic)
            mi.animationType = IsOwnRig(assetPath) ? ModelImporterAnimationType.Generic : ModelImporterAnimationType.Human;
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            mi.importAnimation = true;
            mi.animationCompression = ModelImporterAnimationCompression.Optimal;
            // 12-22 (Claude): Unity's half a degree in each joint of a leg let the paws drift by 1-2 % of the body height
            if (assetPath.StartsWith("Assets/Art/Characters/P0")) { mi.animationRotationError = .1f; mi.animationPositionError = .1f; }
            if (MotionOwner(assetPath) is string owner) ShareAvatar(mi, owner);
        }
        else
        {
            mi.animationType = ModelImporterAnimationType.None;
            mi.importAnimation = false;
        }
        // characters: the tangents hold the volume normals written below (the toon shader uses no normal map)
        if (IsCharacter(assetPath)) mi.importTangents = ModelImporterTangents.None;
    }

    // "<character>_motion.fbx" next to "<character>.fbx" holds extra clips for it and no mesh.
    public static string MotionOwner(string p)
    {
        const string tail = "_motion.fbx";
        if (!p.EndsWith(tail)) return null;
        var owner = p.Substring(0, p.Length - tail.Length) + ".fbx";
        return System.IO.File.Exists(owner) ? owner : null;
    }

    // 12-22 (Claude, owner: "踮着脚尖跑"): such a file must use the character's own avatar. Left to build one, Unity has no
    // bind pose to read and takes the frame the file opens on for the T-pose. H01's was 33-57 degrees off at the feet,
    // shins, upper arms and head, and every step was retargeted through that error: tiptoe, hunched back, stiff arms.
    // preserveHierarchy keeps the Armature node, which the character's avatar expects above Hips.
    void ShareAvatar(ModelImporter mi, string owner)
    {
        context.DependsOnArtifact(owner);
        var avatar = AssetDatabase.LoadAllAssetsAtPath(owner).OfType<Avatar>().FirstOrDefault();
        if (!avatar) { context.LogImportError($"{assetPath}: {owner} has no avatar to share"); return; }
        mi.preserveHierarchy = true;
        mi.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
        mi.sourceAvatar = avatar;
        // a running stance lasts a sixth of a second: keep enough keys for the foot to roll
        mi.humanoidOversampling = ModelImporterHumanoidOversampling.X4;
        mi.animationRotationError = mi.animationPositionError = .1f;
    }

    static bool IsCharacter(string p) => p.StartsWith("Assets/Art/Characters/");

    // Volume normals (11-28, owner: "毛发看起来很硬是一块，整体宠物油亮"). The Tripo meshes model fur as many solid clumps,
    // and lit by their own normals every clump gets its own light and dark side, so the fur reads as hard chunks. A painter
    // lights the overall mass instead. Here the mesh is smoothed many times (Taubin, so thin ears and tails keep their size),
    // seams welded so islands smooth together, and the normals of that soft shape go into the tangents: Unity skins tangents
    // with the bones, so they bend with the animation. Shaders/LingmuToon.shader lights mostly with them (_Volume).
    void OnPostprocessModel(GameObject g)
    {
        if (!IsCharacter(assetPath)) return;
        foreach (var r in g.GetComponentsInChildren<Renderer>(true))
        {
            var mesh = r is SkinnedMeshRenderer sk ? sk.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
            if (mesh && mesh.vertexCount > 0) mesh.tangents = VolumeNormals(mesh, 28);
            // 12-06 (QB-6): the fragmented Tripo atlases get big-island UVs (Editor/LingmuReUV.cs); after the volume normals,
            // which are copied along when the vertices are split again
            if (mesh && mesh.vertexCount > 0 && LingmuReUV.Wants(assetImporter)) LingmuReUV.Apply(mesh, assetPath);
            // 12-23 (Claude): last, on the finished vertices: arcs for the hero's hair and buttons, the braces held to the shirt
            if (mesh && mesh.vertexCount > 0 && LingmuHeroRound.Wants(assetImporter)) LingmuHeroRound.Apply(mesh, assetPath, LingmuHeroRound.Shaves(assetImporter), LingmuHeroRound.Hems(assetImporter));
        }
    }

    static Vector4[] VolumeNormals(Mesh mesh, int rounds)
    {
        var verts = mesh.vertices; int n = verts.Length;
        var tris = mesh.triangles;
        // weld by position: UV seams split vertices, and unwelded islands would smooth apart
        var b = mesh.bounds; float q = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)) * 1e-4f;
        var key = new System.Collections.Generic.Dictionary<Vector3Int, int>(n);
        var weld = new int[n]; var pos = new System.Collections.Generic.List<Vector3>(n);
        for (int i = 0; i < n; i++)
        {
            var k = new Vector3Int(Mathf.RoundToInt(verts[i].x / q), Mathf.RoundToInt(verts[i].y / q), Mathf.RoundToInt(verts[i].z / q));
            if (!key.TryGetValue(k, out int w)) { w = pos.Count; key[k] = w; pos.Add(verts[i]); }
            weld[i] = w;
        }
        int m = pos.Count;
        var nb = new System.Collections.Generic.HashSet<int>[m];
        for (int i = 0; i < m; i++) nb[i] = new System.Collections.Generic.HashSet<int>();
        for (int t = 0; t < tris.Length; t += 3)
        {
            int a = weld[tris[t]], c = weld[tris[t + 1]], d = weld[tris[t + 2]];
            nb[a].Add(c); nb[a].Add(d); nb[c].Add(a); nb[c].Add(d); nb[d].Add(a); nb[d].Add(c);
        }
        var adj = new int[m][];
        for (int i = 0; i < m; i++) { adj[i] = new int[nb[i].Count]; nb[i].CopyTo(adj[i]); }
        var p = pos.ToArray(); var tmp = new Vector3[m];
        void Pass(float f)
        {
            for (int i = 0; i < m; i++)
            {
                var ring = adj[i]; if (ring.Length == 0) { tmp[i] = p[i]; continue; }
                var avg = Vector3.zero; foreach (int j in ring) avg += p[j];
                avg /= ring.Length;
                tmp[i] = p[i] + (avg - p[i]) * f;
            }
            var sw = p; p = tmp; tmp = sw;
        }
        for (int it = 0; it < rounds; it++) { Pass(0.55f); Pass(-0.58f); }
        // normals of the smoothed shape, area-weighted, per welded vertex
        var acc = new Vector3[m];
        for (int t = 0; t < tris.Length; t += 3)
        {
            int a = weld[tris[t]], c = weld[tris[t + 1]], d = weld[tris[t + 2]];
            var fn = Vector3.Cross(p[c] - p[a], p[d] - p[a]);
            acc[a] += fn; acc[c] += fn; acc[d] += fn;
        }
        var own = mesh.normals;
        var res = new Vector4[n];
        for (int i = 0; i < n; i++)
        {
            var v = acc[weld[i]];
            // a collapsed sliver has no clear direction: keep the vertex's own normal there
            var dir = v.sqrMagnitude > 1e-20f ? v.normalized : (own.Length == n ? own[i] : Vector3.up);
            if (own.Length == n && Vector3.Dot(dir, own[i]) < -0.2f) dir = own[i];   // never light a face from behind
            res[i] = new Vector4(dir.x, dir.y, dir.z, 1);
        }
        return res;
    }

    // Tripo delivers 4096 x 4096 textures. Phones (and the dev PC's 1 GB integrated GPU) want far less:
    // 2048 for every model texture (ASTC 6×6 on Android), compressed, with mipmaps. The original file is left untouched.
    // Ground detail textures (Art/Ground) tile across the islands: grayscale detail and a normal map.
    // 12-25 (Claude): the web leaves pictures uncompressed when their sides are no powers of two. The grown pets' 2048 x 2560 atlases alone were 150 MB of the page,
    // so there, and only there, they are squared; the UVs do not mind. LingmuBuild.WebPets has them imported again before a web build.
    bool ForWeb => context != null && context.selectedBuildTarget == BuildTarget.WebGL;
    static void WebSize(TextureImporter texture, int pixels, bool crunch = false)
    {
        var web = texture.GetPlatformTextureSettings("WebGL");
        web.overridden = true;
        web.maxTextureSize = pixels;
        if (crunch)
        {
            web.format = TextureImporterFormat.Automatic;
            web.textureCompression = TextureImporterCompression.Compressed;
            web.crunchedCompression = true;
            web.compressionQuality = 76;
        }
        texture.SetPlatformTextureSettings(web);
    }

    void OnPreprocessTexture()
    {
        // Budget for the 1280 x 720 browser preview only. Leave the source, phone
        // settings, UI lettering, small glyphs and the hand-painted mouth sheets intact.
        if (assetPath.StartsWith("Assets/Art/Ground/") || assetPath.StartsWith("Assets/Resources/Terrain/") ||
            assetPath.StartsWith("Assets/Resources/Tins/") || assetPath.StartsWith("Assets/Resources/Vfx/") ||
            assetPath.StartsWith("Assets/Generated/House/") || assetPath.StartsWith("Assets/Art/House/") ||
            assetPath == "Assets/Resources/UI/Frame/panel_frame.png" || assetPath.EndsWith("_mask.png"))
            WebSize((TextureImporter)assetImporter, 512);
        else if (assetPath is "Assets/Resources/UI/Title/FirstLight.png" or "Assets/Resources/UI/Title/Voyage.png"
            or "Assets/Resources/UI/CompanionMeadow.png" or "Assets/Resources/UI/Frame/expedition_cloud_sea.png")
            WebSize((TextureImporter)assetImporter, 1024);

        if (assetPath.StartsWith("Assets/Resources/Icons/") || assetPath.StartsWith("Assets/Resources/UI/"))
        {
            // UI icons (128 px): sprites, no mipmaps, crisp on phones. The UI kit (192 px parts, tools/art/sprite_sheet.py
            // bleeds their edges) keeps mipmaps: its icons are shown 2–3× smaller and would shimmer without them.
            var ui = (TextureImporter)assetImporter;
            ui.textureType = TextureImporterType.Sprite;
            ui.spriteImportMode = assetPath == "Assets/Resources/UI/Waymarks.png"
                ? SpriteImportMode.Multiple : SpriteImportMode.Single;
            // Full-screen art (UI/Title: background, island, logo; UI/Battle: the battle backdrop; UI/Frame & UI/Portraits: crisp UI frames & HD NPC portraits) keeps up to 2048 px and skips mipmaps.
            bool isKit5 = assetPath.StartsWith("Assets/Resources/UI/Kit5/");
            bool title = isKit5 || assetPath == "Assets/Resources/UI/CompanionMeadow.png" || assetPath.StartsWith("Assets/Resources/UI/Title/") || assetPath.StartsWith("Assets/Resources/UI/Battle/") || assetPath.StartsWith("Assets/Resources/UI/Frame/") || assetPath.StartsWith("Assets/Resources/UI/Portraits/") || assetPath.StartsWith("Assets/Resources/UI/Kit4/");   // Kit4/Kit5: 2x paper parts, no mipmap blur
            // 12-24 (Claude): the older kit (stars at 28 of 256 pixels) and the portraits (80 of 640 on the growth page) had stairs for outlines without smaller copies.
            ui.mipmapEnabled = assetPath.StartsWith("Assets/Resources/UI/") && (!title || assetPath.StartsWith("Assets/Resources/UI/Portraits/"));
            // 12-23 (Claude, owner: "噪点实在太多了"): what tools/ui draws (the name of the game, its key, the ribbon) is flat colour with clean edges.
            // Block compression puts a grain into exactly that, so these few stay as they are. 建议
            var drawn = System.IO.Path.GetFileNameWithoutExtension(assetPath);
            bool exact = drawn.StartsWith("Mark_") || drawn is "WarmMark" or "SunKey" or "header_ribbon_honey" or "pattern_clouds_sprouts_cream";
            // 12-24: the band is shown four times smaller than it is drawn, so it needs its smaller copies like every icon.
            if (exact) { title = true; ui.mipmapEnabled = drawn == "header_ribbon_honey"; ui.textureCompression = TextureImporterCompression.Uncompressed; }
            ui.alphaIsTransparency = true; ui.maxTextureSize = title ? 2048 : 512;
            if (isKit5)
            {
                ui.textureCompression = TextureImporterCompression.Uncompressed;
                ui.filterMode = FilterMode.Bilinear;
                ui.spritePixelsPerUnit = 200;
                var key = System.IO.Path.GetFileNameWithoutExtension(assetPath);
                if (Kit5Slices().TryGetValue(key, out var b)) ui.spriteBorder = b;
            }
            var a = ui.GetPlatformTextureSettings("Android");
            a.overridden = true; a.maxTextureSize = title ? 2048 : 512;
            a.format = isKit5 || exact ? TextureImporterFormat.RGBA32 : title ? TextureImporterFormat.ASTC_6x6 : TextureImporterFormat.ASTC_4x4;
            // Painted map textures and multi-icon sheets need more pixels than a single glyph.
            if (assetPath is "Assets/Resources/UI/Waymarks.png" or "Assets/Resources/UI/Map/Fieldbook.png" or
                "Assets/Resources/UI/Map/HomePaper.png" or "Assets/Resources/UI/Kit6/island_stationery.png")
                ui.maxTextureSize = a.maxTextureSize = 1024;
            // 12-13 (QX-G, ground/stone): Keep just the two full-bleed replacements above the title cap. The small sun fits the existing kit cap. 建议
            if (assetPath == "Assets/Resources/UI/Frame/expedition_cloud_sea.png" ||
                assetPath == "Assets/Resources/UI/Title/title_leaves.png")
                ui.maxTextureSize = a.maxTextureSize = 4096;
            ui.SetPlatformTextureSettings(a);
            // GPT button art (btn_pill*: watercolour capsules, 512 px wide): 9-sliced so the round ends keep their shape at any width
            if (System.IO.Path.GetFileName(assetPath).StartsWith("btn_pill"))
            {
                ui.GetSourceTextureWidthAndHeight(out var w, out var h);
                ui.spriteBorder = new Vector4(h * 0.5f, h * 0.35f, h * 0.5f, h * 0.35f);
                ui.mipmapEnabled = false;
            }
            return;
        }
        // 12-23 (Claude): the sheet of soft clouds holds light, not colour (tools/art/cloud_art.py): linear, with small sizes for the distance.
        if (assetPath == "Assets/Resources/Textures/CloudSheet.png")
        {
            var c = (TextureImporter)assetImporter; c.textureType = TextureImporterType.Default; c.sRGBTexture = false; c.alphaIsTransparency = false; c.mipmapEnabled = true;
            c.filterMode = FilterMode.Trilinear; c.wrapMode = TextureWrapMode.Clamp; c.maxTextureSize = 2048; c.textureCompression = TextureImporterCompression.CompressedHQ;
            var ca = c.GetPlatformTextureSettings("Android"); ca.overridden = true; ca.maxTextureSize = 2048; ca.format = TextureImporterFormat.ASTC_5x5; ca.compressionQuality = 100; c.SetPlatformTextureSettings(ca); return;
        }
        // 12-23 (Claude, owner: "人物面部表情、贴图很差劲"): lashes, iris and lips fill a good part of the picture in a talk; at 512 and 256 pixels they were
        // a blur. What tools/art/face_art.py draws keeps its own size. 建议
        if (assetPath is "Assets/Resources/Textures/FaceBrush.png" or "Assets/Resources/Textures/Iris.png" or "Assets/Resources/Textures/Murmur.png" or "Assets/Resources/Textures/Vowels.png")
        {
            var f = (TextureImporter)assetImporter; int most = assetPath.EndsWith("Murmur.png") ? 2048 : assetPath.EndsWith("Iris.png") ? 512 : 1024;
            f.textureType = TextureImporterType.Default; f.sRGBTexture = true; f.alphaIsTransparency = true; f.mipmapEnabled = true; f.filterMode = FilterMode.Trilinear; f.wrapMode = TextureWrapMode.Clamp;
            f.maxTextureSize = most; f.textureCompression = TextureImporterCompression.CompressedHQ;
            var fa = f.GetPlatformTextureSettings("Android"); fa.overridden = true; fa.maxTextureSize = most; fa.format = TextureImporterFormat.ASTC_4x4; fa.compressionQuality = 100; f.SetPlatformTextureSettings(fa); return;
        }
        // the painted sky cards (cumulus, far islands): edge colours carried into the see-through parts (alphaIsTransparency),
        // or the small mipmaps used far away mix in the dark hidden colour and the islands turn into dark silhouettes
        if (assetPath.StartsWith("Assets/Resources/Sky/"))
        {
            var sk = (TextureImporter)assetImporter;
            sk.textureType = TextureImporterType.Default; sk.sRGBTexture = true; sk.alphaIsTransparency = true; sk.mipmapEnabled = true;
            sk.wrapMode = TextureWrapMode.Clamp; sk.maxTextureSize = 2048; sk.textureCompression = TextureImporterCompression.CompressedHQ;
            var sa = sk.GetPlatformTextureSettings("Android"); sa.overridden = true; sa.maxTextureSize = 1024; sa.format = TextureImporterFormat.ASTC_6x6; sk.SetPlatformTextureSettings(sa);
            return;
        }
        if (assetPath.StartsWith("Assets/Art/Sky/"))
        {
            // the panorama: full width, no mipmaps (mipmaps show a seam where its ends meet); cloud textures tile
            var k = (TextureImporter)assetImporter;
            bool pano = assetPath.Contains("sky_"), cards = assetPath.Contains("_cards");   // cards: 2×2 sheets of separate clouds
            k.textureType = TextureImporterType.Default; k.sRGBTexture = true; k.alphaIsTransparency = !pano;
            k.mipmapEnabled = !pano; k.maxTextureSize = pano ? 4096 : cards ? 2048 : 1024;
            k.wrapModeU = cards ? TextureWrapMode.Clamp : TextureWrapMode.Repeat; k.wrapModeV = pano || cards ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            k.textureCompression = TextureImporterCompression.Compressed;
            var ka = k.GetPlatformTextureSettings("Android");
            ka.overridden = true; ka.maxTextureSize = pano ? 2048 : 1024; ka.format = TextureImporterFormat.ASTC_6x6;   // 12-05 P13: 2048 on phones
            k.SetPlatformTextureSettings(ka);
            return;
        }
        if (assetPath.StartsWith("Assets/Art/Water/"))
        {
            var w = (TextureImporter)assetImporter;
            w.textureType = TextureImporterType.NormalMap; w.wrapMode = TextureWrapMode.Repeat; w.mipmapEnabled = true; w.anisoLevel = 2; w.maxTextureSize = 512;
            var wa = w.GetPlatformTextureSettings("Android");
            wa.overridden = true; wa.maxTextureSize = 512; wa.format = TextureImporterFormat.ASTC_6x6;
            w.SetPlatformTextureSettings(wa);
            return;
        }
        // 12-13 (QX-G, ground/stone): One linear data tile carries tuft value, aggregate value and its two slopes. 建议
        if (assetPath == "Assets/Resources/Textures/Ground/QxgRelief.png")
        {
            var tile = (TextureImporter)assetImporter;
            tile.textureType = TextureImporterType.Default; tile.sRGBTexture = false; tile.alphaIsTransparency = false;
            tile.wrapMode = TextureWrapMode.Repeat; tile.mipmapEnabled = true; tile.anisoLevel = 4;
            tile.maxTextureSize = 1024; tile.textureCompression = TextureImporterCompression.CompressedHQ;
            var mobile = tile.GetPlatformTextureSettings("Android");
            mobile.overridden = true; mobile.maxTextureSize = 1024;
            mobile.format = TextureImporterFormat.ASTC_4x4; mobile.compressionQuality = 100;
            tile.SetPlatformTextureSettings(mobile);
            return;
        }
        // 12-13 (QX-G, ground/stone): Preserve the tilled swatch and tin paint at oblique angles without touching UI art or masks. 建议
        if (assetPath == "Assets/Resources/Textures/Ground/FarmSoil.png" ||
            (assetPath.StartsWith("Assets/Resources/Tins/") && assetPath.EndsWith(".png")))
        {
            var paint = (TextureImporter)assetImporter;
            paint.mipmapEnabled = true; paint.anisoLevel = 4;
            if (assetPath.StartsWith("Assets/Resources/Tins/")) paint.mipMapBias = -.125f;
            return;
        }
        if (assetPath.StartsWith("Assets/Art/Ground/"))
        {
            var g = (TextureImporter)assetImporter;
            bool normal = assetPath.EndsWith("_n.png");
            g.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            g.sRGBTexture = !normal && !assetPath.EndsWith("_mask.png");
            bool tiles = assetPath.Contains("grass_detail") || assetPath.Contains("grass_base") ||
                assetPath.Contains("grass_meadow") || assetPath.Contains("dirt_path") ||
                assetPath.Contains("sand_shore") || assetPath.Contains("stone_plaza");
            g.wrapMode = tiles ? TextureWrapMode.Repeat : TextureWrapMode.Clamp; g.mipmapEnabled = true; g.anisoLevel = 4; g.maxTextureSize = 1024;
            if (!tiles && !normal) { g.alphaIsTransparency = true; g.mipMapsPreserveCoverage = true; g.alphaTestReferenceValue = 0.45f; }
            else g.alphaIsTransparency = false;
            g.textureCompression = TextureImporterCompression.Compressed;
            var ga = g.GetPlatformTextureSettings("Android");
            ga.overridden = true; ga.maxTextureSize = 1024; ga.format = TextureImporterFormat.ASTC_6x6;
            // 12-13 (QX-G, ground/stone): Bias only the five colour/height tiles. Leave the normals, cards and fine tick map alone. 建议
            if (System.IO.Path.GetFileName(assetPath) is "grass_base.png" or "grass_meadow.png" or
                "dirt_path.png" or "sand_shore.png" or "stone_plaza.png")
            {
                g.mipMapBias = -.15f; g.textureCompression = TextureImporterCompression.CompressedHQ;
                g.compressionQuality = ga.compressionQuality = 100;
            }
            g.SetPlatformTextureSettings(ga);
            return;
        }
        if (assetPath.StartsWith("Assets/Resources/Terrain/"))
        {
            // cliff_rock / cliff_base_stone repeat on both axes; cliff_grass_verge / legacy cliff_strip clamp vertically
            var tr = (TextureImporter)assetImporter;
            bool normal = assetPath.EndsWith("_n.png");
            bool verge = assetPath.Contains("cliff_grass_verge");
            bool strip = assetPath.Contains("cliff_strip");
            tr.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            tr.sRGBTexture = !normal;
            tr.wrapModeU = TextureWrapMode.Repeat;
            tr.wrapModeV = (verge || strip) ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            tr.alphaIsTransparency = verge;
            tr.mipmapEnabled = true; tr.anisoLevel = 4;
            tr.maxTextureSize = strip ? 2048 : 1024;
            tr.textureCompression = TextureImporterCompression.CompressedHQ;
            var ta = tr.GetPlatformTextureSettings("Android"); ta.overridden = true; ta.maxTextureSize = 1024; ta.format = TextureImporterFormat.ASTC_6x6; tr.SetPlatformTextureSettings(ta);
            return;
        }
        // 12-12 (QR, review round 9): Keep all four Plush channels linear. Reset the colour bias and protect fine lid and iris data at 1024 with ASTC 4x4. 建议
        if (assetPath.StartsWith("Assets/Art/Characters/") && assetPath.Contains("/Textures/Resources/Plush/") && assetPath.EndsWith("_mask.png"))
        {
            var plush = (TextureImporter)assetImporter;
            plush.textureType = TextureImporterType.Default; plush.sRGBTexture = false; plush.alphaIsTransparency = false;
            plush.mipmapEnabled = true; plush.mipMapBias = 0f; plush.wrapMode = TextureWrapMode.Clamp;
            // 12-24 (Claude): the grown pets carry a strip of new paint under the old square (tools/blender/pet_grown.py), their masks measure 1024 x 1280
            bool strip = assetPath.Contains("_evo/"); if (strip) plush.npotScale = ForWeb ? TextureImporterNPOTScale.ToNearest : TextureImporterNPOTScale.None;
            plush.maxTextureSize = strip ? 2048 : 1024; plush.textureCompression = TextureImporterCompression.CompressedHQ;
            var pa = plush.GetPlatformTextureSettings("Android");
            pa.overridden = true; pa.maxTextureSize = strip ? 2048 : 1024; pa.format = TextureImporterFormat.ASTC_4x4;
            plush.SetPlatformTextureSettings(pa);
            return;
        }
        // 12-06 (质感大修 2): particle sheets (the fog monster's smoke) keep soft alpha with the colour carried under it, in
        // clamped cells; fur masks (tools/art/make_fur_masks.py) are plain data, not colour
        if (assetPath.StartsWith("Assets/Resources/Textures/Fx/") || assetPath.StartsWith("Assets/Resources/Textures/Fur/"))
        {
            var fx = (TextureImporter)assetImporter;
            bool mask = assetPath.Contains("/Fur/");
            fx.textureType = TextureImporterType.Default; fx.sRGBTexture = !mask; fx.alphaIsTransparency = !mask;
            fx.mipmapEnabled = true; fx.wrapMode = TextureWrapMode.Clamp; fx.maxTextureSize = 512;
            fx.textureCompression = TextureImporterCompression.CompressedHQ;
            return;
        }
        if (assetPath.StartsWith("Assets/Furniture/") || assetPath.StartsWith("Assets/Resources/Furniture/"))
        {
            var fr = (TextureImporter)assetImporter;
            fr.alphaIsTransparency = true; fr.wrapMode = TextureWrapMode.Clamp; fr.mipmapEnabled = true; fr.maxTextureSize = 1024;
            fr.textureCompression = TextureImporterCompression.CompressedHQ;
            return;
        }
        if (assetPath.StartsWith("Assets/Art/Stone/"))
        {
            var st = (TextureImporter)assetImporter;
            bool normal = assetPath.EndsWith("_n.png");
            st.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default; st.sRGBTexture = !normal;
            st.wrapModeU = TextureWrapMode.Repeat; st.wrapModeV = TextureWrapMode.Clamp; st.mipmapEnabled = true; st.anisoLevel = 8; st.maxTextureSize = 1024;
            st.textureCompression = TextureImporterCompression.CompressedHQ;
            // 12-13 (QX-G, ground/stone): Preserve the original normal importer and the clamped vertical paint band. 建议
            if (assetPath == "Assets/Art/Stone/stone.png")
            {
                st.mipMapBias = -.125f; st.compressionQuality = 100;
                var mobile = st.GetPlatformTextureSettings("Android");
                mobile.overridden = true; mobile.maxTextureSize = 1024;
                mobile.format = TextureImporterFormat.ASTC_6x6; mobile.compressionQuality = 100;
                st.SetPlatformTextureSettings(mobile);
            }
            return;
        }
        if (assetPath.StartsWith("Assets/Art/Farm/"))
        {
            var fm = (TextureImporter)assetImporter;
            bool normal = assetPath.EndsWith("_n.png"), tile = assetPath.Contains("soil");
            fm.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            fm.alphaIsTransparency = !tile; fm.sRGBTexture = !normal; fm.mipmapEnabled = true; fm.anisoLevel = 4;
            fm.wrapMode = tile ? TextureWrapMode.Repeat : TextureWrapMode.Clamp; fm.maxTextureSize = tile ? 1024 : 512;
            fm.textureCompression = TextureImporterCompression.CompressedHQ;
            return;
        }
        if (assetPath.StartsWith("Assets/Art/House/"))
        {
            var hs = (TextureImporter)assetImporter;
            bool normal = assetPath.EndsWith("_n.png");
            bool floor = assetPath.Contains("house_floor"), wall = assetPath.Contains("house_wall");
            hs.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            hs.sRGBTexture = !normal;
            hs.alphaIsTransparency = !floor && !wall && !normal;
            hs.mipmapEnabled = true; hs.anisoLevel = 4; hs.maxTextureSize = 1024;
            hs.wrapModeU = (floor || wall) ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            hs.wrapModeV = floor ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            hs.textureCompression = TextureImporterCompression.CompressedHQ;
            var ha = hs.GetPlatformTextureSettings("Android");
            ha.overridden = true; ha.maxTextureSize = 1024; ha.format = TextureImporterFormat.ASTC_6x6;
            hs.SetPlatformTextureSettings(ha);
            return;
        }
        if (assetPath.StartsWith("Assets/Art/FX/"))
        {
            var fx = (TextureImporter)assetImporter;
            fx.textureType = TextureImporterType.Default; fx.alphaIsTransparency = true; fx.sRGBTexture = true;
            fx.mipmapEnabled = true; fx.wrapMode = TextureWrapMode.Clamp; fx.maxTextureSize = 256;
            fx.textureCompression = TextureImporterCompression.CompressedHQ;
            return;
        }
        if (!IsArt(assetPath)) return;
        var ti = (TextureImporter)assetImporter;
        // Tripo textures are 4096 atlases cut into many small islands: at 2048 the props looked soft on a PC screen,
        // and far mip levels smear neighbouring islands together. PC / editor: full 4096 with sharper (Kaiser) mips,
        // a small negative mip bias and 8x anisotropic filtering. Phones keep 2048 (memory); they look sharp at that size.
        ti.maxTextureSize = 4096;
        ti.textureCompression = TextureImporterCompression.CompressedHQ;
        ti.mipmapEnabled = true; ti.mipmapFilter = TextureImporterMipFilter.BoxFilter; ti.mipMapBias = -0.10f;
        ti.filterMode = FilterMode.Trilinear;
        ti.anisoLevel = 8;
        ti.sRGBTexture = true;
        // 12-06 (QB-6, owner: "主角和宠物的贴图精度"): the hero's and the townsfolk's Tripo atlases are thousands of
        // flat-coloured islands a few texels apart; from the second mip down neighbouring islands blend and the clothes
        // go muddy at play distance. Sample them from a finer mip (they have little fine detail to shimmer). The pets'
        // atlases are big painted islands: a smaller push.
        if (assetPath.StartsWith("Assets/Art/Characters/"))
        {
            // the rebaked big-island textures (LingmuReUV, "_big") are no longer fragmented
            bool fragmented = (assetPath.Contains("/H01_") || assetPath.Contains("/A01_player") || assetPath.Contains("_npc_")) && !assetPath.Contains("_big");
            ti.mipMapBias = fragmented ? -0.7f : -0.35f;   // 建议
        }
        var android = ti.GetPlatformTextureSettings("Android");
        // 12-04 (owner: "贴图都是糊的"): characters are seen up close (dialogue, pets, the hero all the time), so on phones they
        // get ASTC 4x4 (8 bits/pixel, ~5 MB at 2048 with mips) instead of 6x6 (3.6 bits/pixel), which smeared faces and
        // fabric; props and scenery stay 6x6
        bool character = assetPath.StartsWith("Assets/Art/Characters/");
        // 2048 x 2560 for the grown pets: neither squeezed to a square nor shrunk to 1638 x 2048
        bool grown = character && assetPath.Contains("_evo/"); if (grown) ti.npotScale = ForWeb ? TextureImporterNPOTScale.ToNearest : TextureImporterNPOTScale.None;
        android.overridden = true; android.maxTextureSize = grown ? 4096 : 2048; android.format = character ? TextureImporterFormat.ASTC_4x4 : TextureImporterFormat.ASTC_6x6;
        if (character) android.compressionQuality = 100;
        ti.SetPlatformTextureSettings(android);
        // Each pet has several full-body expressions. Keep the entire set at
        // one resolution so the coat does not change detail when the eyes close.
        bool closeUp = character && (assetPath.Contains("/H01_") || assetPath.Contains("_npc_"));
        // 12-25 (Claude): every pet at 1024 on the web; at 512 the fur of the small ones was a blur
        WebSize(ti, closeUp || character && assetPath.StartsWith("Assets/Art/Characters/P0") ? 1024 : 512, !closeUp);
    }

    // 12-04: run the texture rules again on every character texture (after changing them, or after new textures arrive)
    //   Unity.exe -batchmode -projectPath unity -executeMethod LingmuModelImport.ReimportCharacterTextures -quit
    public static void ReimportCharacterTextures()
    {
        var paths = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Art/Characters" }).Select(AssetDatabase.GUIDToAssetPath).ToList();
        foreach (var p in paths) AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceUpdate);
        Debug.Log($"[Lingmu] reimported {paths.Count} character textures");
    }

    // Short clip names and looping, for every rigged character (run once after new models arrive; safe to repeat).
    public static void FixClips()
    {
        foreach (var p in AssetDatabase.FindAssets("t:Model", new[] { "Assets/Art/Characters" }).Select(AssetDatabase.GUIDToAssetPath).Where(IsRigged))
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(p);
            var defaults = mi.defaultClipAnimations;
            // 12-14 (Claude, batch 11 merge): A failed import (e.g. an avatar error) reports no takes; replacing the clip
            // list with that empty set wiped H01_hero_motion's walk/run names. Leave the list alone until the file imports.
            if (defaults == null || defaults.Length == 0) continue;
            var clips = (mi.clipAnimations != null && mi.clipAnimations.Length > 0) ? mi.clipAnimations : defaults;
            if (clips == null || clips.Length == 0) continue;
            bool changed = false;
            // the model was exported again with other takes: start from its own takes, not the old list
            var takes = defaults.Select(d => d.takeName).ToList();
            if (clips != defaults && (clips.Length != defaults.Length || clips.Any(c => !takes.Contains(c.takeName)))) { clips = defaults; changed = true; }
            foreach (var c in clips)
            {
                // 11-28 review: a take re-exported longer keeps its old frame range in the .meta, so Unity cut it short and
                // the loop popped (fox idle 0-120 of 144, sleep 0-90 of 108, eat 0-60 of 66). Always take the file's range.
                var take = defaults.FirstOrDefault(d => d.takeName == c.takeName);
                if (take != null && (c.firstFrame != take.firstFrame || c.lastFrame != take.lastFrame)) { c.firstFrame = take.firstFrame; c.lastFrame = take.lastFrame; changed = true; }
                var shortName = c.takeName.Split('|').Last().Replace(".001", "").Replace("_Armature", "");
                foreach (var (key, name) in PromptClips) if (shortName.Contains(key)) shortName = name;
                // 12-13 (QW, owner feedback): "eat" also matches defeat takes. A defeat is a one-shot fall.
                string lower = shortName.ToLowerInvariant();
                bool loop = !lower.Contains("defeat") && Looping.Any(k => lower.Contains(k));
                if (c.name != shortName || c.loopTime != loop) { c.name = shortName; c.loopTime = loop; changed = true; }
                // humanoid clips: the body's turn and its up-and-down go into the pose, as authored. Left as root motion they
                // were thrown away (root motion is off): crouching to hoe kept the hips up and lifted both feet off the
                // ground (owner 11-22: "锄地的时候双脚离地，很不自然"); the forward drift of in-place clips is dropped too.
                if (mi.animationType == ModelImporterAnimationType.Human &&
                    (!c.lockRootRotation || !c.keepOriginalOrientation || !c.lockRootHeightY || !c.keepOriginalPositionY || c.heightFromFeet || !c.lockRootPositionXZ || !c.keepOriginalPositionXZ))
                {
                    c.lockRootRotation = true; c.keepOriginalOrientation = true;
                    c.lockRootHeightY = true; c.keepOriginalPositionY = true; c.heightFromFeet = false;
                    c.lockRootPositionXZ = true; c.keepOriginalPositionXZ = true;
                    changed = true;
                }
            }
            if (!changed) continue;
            mi.clipAnimations = clips;
            mi.SaveAndReimport();
        }
    }
}
