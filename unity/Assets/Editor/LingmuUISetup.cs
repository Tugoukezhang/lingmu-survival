// One-time UI setup (safe to repeat): imports the TextMeshPro essentials (shaders, settings) and makes dynamic
// font assets from Resource Han Rounded CN (SIL Open Font License, Assets/Fonts/OFL.txt) in Resources/Fonts, so every
// Chinese character works with warm rounded strokes without baking a fixed character list.
//   Unity.exe -batchmode -force-d3d11 -projectPath unity -executeMethod LingmuUISetup.Setup -quit
using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

public static class LingmuUISetup
{
    [MenuItem("Lingmu/Setup UI Fonts")]
    public static void Setup()
    {
        if (!AssetDatabase.IsValidFolder("Assets/TextMesh Pro"))
        {
            var pkg = Path.GetFullPath("Packages/com.unity.ugui/Package Resources/TMP Essential Resources.unitypackage");
            Debug.Log("[Lingmu] importing " + pkg);
            AssetDatabase.ImportPackage(pkg, false);
            AssetDatabase.Refresh();
        }
        if (!AssetDatabase.IsValidFolder("Assets/Resources/Fonts")) AssetDatabase.CreateFolder("Assets/Resources", "Fonts");
        MakeFont("Assets/Fonts/ResourceHanRoundedCN-Medium.ttf", "Assets/Resources/Fonts/WarmCloud-Regular SDF.asset");
        MakeFont("Assets/Fonts/ResourceHanRoundedCN-Bold.ttf", "Assets/Resources/Fonts/WarmCloud-Bold SDF.asset");
        foreach (var w in new[] { "Regular", "Bold" }) MakeFont($"Assets/Fonts/NotoSansSC-{w}.otf", $"Assets/Resources/Fonts/NotoSansSC-{w} SDF.asset");
        AssetDatabase.SaveAssets();
        Debug.Log("[Lingmu] UI fonts ready");
    }

    static void MakeFont(string src, string dst)
    {
        var font = AssetDatabase.LoadAssetAtPath<Font>(src);
        if (!font) { Debug.LogError("[Lingmu] missing font " + src); return; }
        if (AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(dst)) { Debug.Log("[Lingmu] exists " + dst); return; }
        var fa = TMP_FontAsset.CreateFontAsset(font, 56, 6, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
        fa.name = Path.GetFileNameWithoutExtension(dst);
        AssetDatabase.CreateAsset(fa, dst);
        var tex = fa.atlasTextures[0]; tex.name = fa.name + " Atlas";
        AssetDatabase.AddObjectToAsset(tex, fa);
        fa.material.name = fa.name + " Material";
        AssetDatabase.AddObjectToAsset(fa.material, fa);
        // keep the saved asset small: glyphs are added while playing and dropped again on build
        var so = new SerializedObject(fa);
        var clear = so.FindProperty("m_ClearDynamicDataOnBuild");
        if (clear != null) { clear.boolValue = true; so.ApplyModifiedPropertiesWithoutUndo(); }
        EditorUtility.SetDirty(fa);
        Debug.Log("[Lingmu] made " + dst);
    }
}
