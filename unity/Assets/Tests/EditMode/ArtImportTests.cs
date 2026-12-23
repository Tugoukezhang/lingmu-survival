using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

// Import-side checks on the art (Editor/LingmuModelImport.cs, Editor/LingmuReUV.cs).
public class ArtImportTests
{
    // 12-06 (QB-6): the hero's texture was rebaked onto UVs that Unity's unwrapper makes at import. If a Unity upgrade
    // unwraps differently, the baked texture no longer fits and the hero comes out scrambled: then run
    // "Lingmu/Rebake Big-Island Textures" (batch: -executeMethod LingmuReUV.Bake) again.
    [Test]
    public void 主角大块UV和重烘贴图对得上()
    {
        const string fbx = "Assets/Art/Characters/H01_hero/H01_hero.fbx";
        const string stamp = "Assets/Art/Characters/H01_hero/Textures/reuv.txt";
        if (!File.Exists(stamp)) Assert.Ignore("主角还没有重烘");
        Assert.That(AssetImporter.GetAtPath(fbx).userData, Does.Contain("reuv"), "导入设置里打开了大块 UV");
        var mesh = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Mesh>().OrderByDescending(x => x.vertexCount).First();
        var uv = new List<Vector2>(); mesh.GetUVs(0, uv);
        var old = new List<Vector2>(); mesh.GetUVs(7, old);
        Assert.AreEqual(uv.Count, old.Count, "原来的 Tripo UV 留在第 8 套 UV 里，重烘时用");
        // 12-23 (Claude): same rule as LingmuReUV.Hash. Sorted, because the importer reorders the vertices; the points that LingmuHeroRound
        // puts in carry a mark in the old UVs and do not change the picture.
        var unwrapped = uv.Where((u, i) => old[i].x < 4).Select(u => (x: Mathf.RoundToInt(u.x * 4096), y: Mathf.RoundToInt(u.y * 4096))).OrderBy(u => u.x).ThenBy(u => u.y).ToList();
        Assert.That(unwrapped.Count, Is.LessThan(uv.Count), "圆滑处理补的点要带标记");
        ulong h = 1469598103934665603UL;
        unchecked
        {
            void Mix(int x) { h ^= (uint)x; h *= 1099511628211UL; }
            Mix(unwrapped.Count);
            foreach (var u in unwrapped) { Mix(u.x); Mix(u.y); }
        }
        Assert.AreEqual(File.ReadAllText(stamp).Trim(), h.ToString("x16"), "导入时展开的 UV 和烘贴图时一样（不一样就重新烘：Lingmu/Rebake Big-Island Textures）");
    }
}
