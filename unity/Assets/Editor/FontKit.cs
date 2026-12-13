// 12-13 (QW, owner feedback): 原位更新动态字库，保留场景和飘字材质正在引用的子资源。
using System;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

public static class FontKit
{
    [MenuItem("Lingmu/Rebuild Warm Cloud Fonts")]
    public static void Rebuild()
    {
        var body = Source("Yozai-Medium.ttf");
        var heading = Source("LXGWMarkerGothic-Regular.ttf");
        Replace("Regular", body);
        Replace("Bold", heading);
    }

    static Font Source(string file)
    {
        var font = AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/" + file);
        if (!font) throw new InvalidOperationException("Missing UI font " + file);
        return font;
    }

    // 12-13 (QW, owner feedback): 沿用旧图集参数，重建字形度量并清掉旧字形坐标。 建议
    static void Replace(string weight, Font source)
    {
        string path = $"Assets/Resources/Fonts/WarmCloud-{weight} SDF.asset";
        var target = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
        if (!target || !target.material || !target.atlasTexture)
            throw new InvalidOperationException("Missing Warm Cloud font or subasset " + path);

        var fresh = TMP_FontAsset.CreateFontAsset(source, 56, 6, GlyphRenderMode.SDFAA, 1024, 1024,
            AtlasPopulationMode.Dynamic, true);
        if (!fresh) throw new InvalidOperationException("Cannot import " + source.name);
        try
        {
            // 12-13 (QW, owner feedback): 复用首张图集的 fileID，FloatTextBold 仍能读取更新后的字形。 建议
            target.ClearFontAssetData(true);
            var atlas = target.atlasTextures[0];
            var mat = target.material;
            EditorUtility.CopySerialized(fresh.material, mat);
            mat.name = target.name + " Material";
            mat.mainTexture = atlas;
            var src = new SerializedObject(fresh);
            var dst = new SerializedObject(target);
            foreach (string field in new[] { "m_FaceInfo", "m_SourceFontFileGUID", "m_SourceFontFile",
                "m_SourceFontFilePath", "m_CreationSettings", "m_AtlasPopulationMode", "m_AtlasWidth",
                "m_AtlasHeight", "m_AtlasPadding", "m_AtlasRenderMode", "m_IsMultiAtlasTexturesEnabled",
                "m_FreeGlyphRects", "m_FontFeatureTable" })
                dst.CopyFromSerializedProperty(src.FindProperty(field));
            dst.FindProperty("m_SourceFontFileGUID").stringValue = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source));
            dst.FindProperty("m_SourceFontFile").objectReferenceValue = source;
            dst.FindProperty("m_ClearDynamicDataOnBuild").boolValue = true;
            dst.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(mat);
            EditorUtility.SetDirty(atlas);
            EditorUtility.SetDirty(target);
            AssetDatabase.SaveAssetIfDirty(target);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            // 12-13 (QW, owner feedback): 回读检查字源和共享图集，避免重建失败仍报告成功。
            var saved = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if (!saved || saved.sourceFontFile != source || saved.atlasPopulationMode != AtlasPopulationMode.Dynamic
                || !saved.material || !saved.atlasTexture || saved.material.mainTexture != saved.atlasTexture)
                throw new InvalidOperationException("Warm Cloud font validation failed " + path);
            Debug.Log($"[FontKit] {path} ← {source.name}");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(fresh.material);
            UnityEngine.Object.DestroyImmediate(fresh.atlasTextures[0]);
            UnityEngine.Object.DestroyImmediate(fresh);
        }
    }
}
