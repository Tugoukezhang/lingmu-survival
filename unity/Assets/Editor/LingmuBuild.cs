// Unity.exe -batchmode -projectPath unity -buildTarget WebGL -executeMethod LingmuBuild.WebGL -quit
// Serve unity/Builds/WebGL over HTTP. Plain files also work under a nested URL.
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class LingmuBuild
{
    public static void WebGL()
    {
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;   // plain files: any local web server can serve them
        // Use HTTP caching. A second Cache API copy of the data archive can
        // exceed browser storage on low-space devices. Saves use IDBFS separately.
        PlayerSettings.WebGL.dataCaching = false;
        PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
        PlayerSettings.productName = "暖云";
        PlayerSettings.defaultWebScreenWidth = 1280; PlayerSettings.defaultWebScreenHeight = 720;
        var scenes = SceneKit.BuildOrder.Select(n => $"Assets/Scenes/{n}.unity").ToArray();
        // Resources packs even unused fallbacks. Exclude only the two emergency
        // fonts during this build, after verifying both shipped faces are present.
        string[] weights = { "Regular", "Bold" };
        foreach (var weight in weights)
            if (!AssetDatabase.LoadMainAssetAtPath($"Assets/Resources/Fonts/WarmCloud-{weight} SDF.asset"))
                throw new System.InvalidOperationException($"Missing WarmCloud {weight}");

        var parked = new System.Collections.Generic.Stack<string>();
        BuildReport report;
        var metas = new System.Collections.Generic.Dictionary<string, byte[]>();
        try
        {
            WebPets(metas);
            foreach (var weight in weights)
            {
                var font = $"NotoSansSC-{weight} SDF.asset";
                MoveFont(font, true);
                parked.Push(font);
            }
            report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = scenes, locationPathName = "Builds/WebGL", target = BuildTarget.WebGL, options = BuildOptions.None });
        }
        finally
        {
            while (parked.Count > 0) MoveFont(parked.Pop(), false);
            foreach (var m in metas) System.IO.File.WriteAllBytes(m.Key, m.Value);
            AssetDatabase.Refresh();
        }
        Debug.Log($"[Lingmu] WebGL build: {report.summary.result}, {report.summary.totalSize / 1048576} MB, {report.summary.totalTime}, errors {report.summary.totalErrors}");
        if (report.summary.result != BuildResult.Succeeded) { EditorApplication.Exit(1); return; }

        // GameSession writes ordinary files. Persist each write before the tab closes.
        const string index = "Builds/WebGL/index.html";
        const string sync = "config.autoSyncPersistentDataPath = true;";
        var page = System.IO.File.ReadAllText(index);
        if (!page.Contains(sync)) throw new System.InvalidOperationException("Check the WebGL template's save setting.");
        System.IO.File.WriteAllText(index, page.Replace("// " + sync, sync));
    }

    // 12-25 (Claude): the rules for pictures (LingmuModelImport) square and crunch the pets' atlases for the web, but a rule alone does not import anything again.
    // This does, and stops the build when a picture still has the wrong size. The metas go back afterwards; the editor, PC and phone versions keep the full pictures. 建议
    static void WebPets(System.Collections.Generic.Dictionary<string, byte[]> metas)
    {
        foreach (var path in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Art/Characters" }).Select(AssetDatabase.GUIDToAssetPath).Distinct())
        {
            if (!path.StartsWith("Assets/Art/Characters/P0")) continue;
            int side = path.Contains("/Plush/") ? 512 : 1024;
            bool Right() { var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path); return t && t.width == side && t.height == side; }
            metas[path + ".meta"] = System.IO.File.ReadAllBytes(path + ".meta");
            if (Right()) continue;
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            if (!Right()) throw new System.InvalidOperationException($"{path} is not {side} x {side} on the web");
        }
        Debug.Log($"[Lingmu] web pets: {metas.Count} pictures checked");
    }

    static void MoveFont(string file, bool exclude)
    {
        var source = "Assets/Resources/Fonts/" + file;
        var temp = "Assets/Fonts/" + file;
        var error = exclude ? AssetDatabase.MoveAsset(source, temp) : AssetDatabase.MoveAsset(temp, source);
        if (!string.IsNullOrEmpty(error)) throw new System.IO.IOException(error);
    }
}
