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
    public override uint GetVersion() => 9;

    static bool IsArt(string p) => p.StartsWith("Assets/Art/");
    // pets, the player and the town residents are rigged by tools/blender/rig_pet.py with their own skeleton: Generic;
    // the rest (Tripo-rigged, e.g. the innkeeper): Humanoid
    static bool IsOwnRig(string p) => (p.StartsWith("Assets/Art/Characters/A0") || p.StartsWith("Assets/Art/Characters/P0") || p.StartsWith("Assets/Art/Characters/B01_") || p.StartsWith("Assets/Art/Characters/B02_") || p.StartsWith("Assets/Art/Characters/B03_") || p.StartsWith("Assets/Art/Characters/B11_")) && !p.Contains("_unrigged");   // B11: innkeeper re-rigged by rig_pet.py (11-23)
    static bool IsRigged(string p) => p.StartsWith("Assets/Art/Characters/") && !p.Contains("_unrigged");
    static readonly string[] Looping = { "walk", "run", "idle", "look_around", "breath", "dig", "shovel", "water", "sleep", "eat", "swim" };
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
        }
        else
        {
            mi.animationType = ModelImporterAnimationType.None;
            mi.importAnimation = false;
        }
    }

    // Tripo delivers 4096 x 4096 textures. Phones (and the dev PC's 1 GB integrated GPU) want far less:
    // 2048 for every model texture (ASTC 6×6 on Android), compressed, with mipmaps. The original file is left untouched.
    // Ground detail textures (Art/Ground) tile across the islands: grayscale detail and a normal map.
    void OnPreprocessTexture()
    {
        if (assetPath.StartsWith("Assets/Resources/Icons/") || assetPath.StartsWith("Assets/Resources/UI/"))
        {
            // UI icons (128 px): sprites, no mipmaps, crisp on phones. The UI kit (192 px parts, tools/art/sprite_sheet.py
            // bleeds their edges) keeps mipmaps: its icons are shown 2–3× smaller and would shimmer without them.
            var ui = (TextureImporter)assetImporter;
            ui.textureType = TextureImporterType.Sprite; ui.spriteImportMode = SpriteImportMode.Single;
            // Full-screen art (UI/Title: background, island, logo; UI/Battle: the battle backdrop; UI/Frame & UI/Portraits: crisp UI frames & HD NPC portraits) keeps up to 2048 px and skips mipmaps.
            bool title = assetPath.StartsWith("Assets/Resources/UI/Title/") || assetPath.StartsWith("Assets/Resources/UI/Battle/") || assetPath.StartsWith("Assets/Resources/UI/Frame/") || assetPath.StartsWith("Assets/Resources/UI/Portraits/");
            ui.mipmapEnabled = assetPath.StartsWith("Assets/Resources/UI/") && !title; ui.alphaIsTransparency = true; ui.maxTextureSize = title ? 2048 : 512;
            var a = ui.GetPlatformTextureSettings("Android");
            a.overridden = true; a.maxTextureSize = title ? 2048 : 512; a.format = title ? TextureImporterFormat.ASTC_6x6 : TextureImporterFormat.ASTC_4x4;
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
            ka.overridden = true; ka.maxTextureSize = pano ? 4096 : 1024; ka.format = TextureImporterFormat.ASTC_6x6;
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
        if (assetPath.StartsWith("Assets/Art/Ground/"))
        {
            var g = (TextureImporter)assetImporter;
            bool normal = assetPath.EndsWith("_n.png");
            g.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            g.sRGBTexture = !normal && !assetPath.EndsWith("_mask.png");
            bool tiles = assetPath.Contains("grass_detail");         // the rest are cut-out cards: grass tufts, flowers
            g.wrapMode = tiles ? TextureWrapMode.Repeat : TextureWrapMode.Clamp; g.mipmapEnabled = true; g.anisoLevel = 4; g.maxTextureSize = 1024;
            if (!tiles) { g.alphaIsTransparency = true; g.mipMapsPreserveCoverage = true; g.alphaTestReferenceValue = 0.45f; }   // far grass stays as full
            g.textureCompression = TextureImporterCompression.Compressed;
            var ga = g.GetPlatformTextureSettings("Android");
            ga.overridden = true; ga.maxTextureSize = 1024; ga.format = TextureImporterFormat.ASTC_6x6;
            g.SetPlatformTextureSettings(ga);
            return;
        }
        if (assetPath.StartsWith("Assets/Resources/Terrain/"))
        {
            // the painted cliff strip wraps round the island (u) and runs top to bottom once (v)
            var tr = (TextureImporter)assetImporter;
            tr.wrapModeU = TextureWrapMode.Repeat; tr.wrapModeV = TextureWrapMode.Clamp; tr.mipmapEnabled = true; tr.anisoLevel = 4;
            tr.maxTextureSize = 2048; tr.textureCompression = TextureImporterCompression.CompressedHQ;
            var ta = tr.GetPlatformTextureSettings("Android"); ta.overridden = true; ta.maxTextureSize = 1024; ta.format = TextureImporterFormat.ASTC_6x6; tr.SetPlatformTextureSettings(ta);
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
            return;
        }
        if (assetPath.StartsWith("Assets/Art/Farm/"))
        {
            var fm = (TextureImporter)assetImporter;
            bool normal = assetPath.EndsWith("_n.png"), tile = assetPath.Contains("soil");
            fm.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            fm.alphaIsTransparency = !tile; fm.sRGBTexture = !normal; fm.mipmapEnabled = true; fm.anisoLevel = 4;
            fm.wrapMode = tile ? TextureWrapMode.Repeat : TextureWrapMode.Clamp; fm.maxTextureSize = 512;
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
        var android = ti.GetPlatformTextureSettings("Android");
        android.overridden = true; android.maxTextureSize = 2048; android.format = TextureImporterFormat.ASTC_6x6;
        ti.SetPlatformTextureSettings(android);
        var web = ti.GetPlatformTextureSettings("WebGL");
        web.overridden = true; web.maxTextureSize = 2048;
        ti.SetPlatformTextureSettings(web);
    }

    // Short clip names and looping, for every rigged character (run once after new models arrive; safe to repeat).
    public static void FixClips()
    {
        foreach (var p in AssetDatabase.FindAssets("t:Model", new[] { "Assets/Art/Characters" }).Select(AssetDatabase.GUIDToAssetPath).Where(IsRigged))
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(p);
            var defaults = mi.defaultClipAnimations;
            var clips = (mi.clipAnimations != null && mi.clipAnimations.Length > 0) ? mi.clipAnimations : defaults;
            if (clips == null || clips.Length == 0) continue;
            bool changed = false;
            // the model was exported again with other takes: start from its own takes, not the old list
            var takes = defaults.Select(d => d.takeName).ToList();
            if (clips != defaults && (clips.Length != defaults.Length || clips.Any(c => !takes.Contains(c.takeName)))) { clips = defaults; changed = true; }
            foreach (var c in clips)
            {
                var shortName = c.takeName.Split('|').Last().Replace(".001", "").Replace("_Armature", "");
                foreach (var (key, name) in PromptClips) if (shortName.Contains(key)) shortName = name;
                bool loop = Looping.Any(k => shortName.ToLowerInvariant().Contains(k));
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
