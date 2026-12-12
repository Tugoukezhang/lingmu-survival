// 12-06 (质感大修 2, owner: "毛发顺滑……宠物毛发，还有那个 boss 毛发一定要做好"): fur shells on the furry pets and the boss.
// Each shell is an extra material slot on the near skinned mesh (Unity draws the last sub-mesh again for every extra
// material, after the GPU has skinned it once, so a shell costs a draw, not a second skin). Shaders/LingmuFurShell.shader
// does the look; this only stacks the shells from the root out and keeps fur off the far LOD.
using System.Collections.Generic;
using UnityEngine;

namespace Lingmu.World
{
    public static class Fur
    {
        struct Look { public int shells, phoneShells; public float length, density, comb, inner; }

        // 建议: length is a share of the model's height (a pet is half a metre on the islands and 1.4 m in a 乘风 battle, the
        // boss several metres), density is locks per model height. The first pass (hundreds of hard strands, a third of the
        // fur showing on the faces) read as sand; fewer, softer locks that show mostly at the outline read as plush.
        // The shark is skin and fins: no fur.
        static Look? For(string key) => key switch
        {
            "pet_shark" => null,
            "boss_guardian" => new Look { shells = 12, phoneShells = 6, length = .016f, density = 110, comb = .45f, inner = .10f },
            _ when key.StartsWith("pet_") => new Look { shells = 8, phoneShells = 4, length = .026f, density = 80, comb = .35f, inner = .08f },
            _ => null
        };

        static Material template;
        static readonly Dictionary<(Material, int, int, int), Material> made = new Dictionary<(Material, int, int, int), Material>();
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap");

        public static void Apply(GameObject root, string key)
        {
            var look = For(key);
            if (!root || look == null) return;
            if (!template) template = Resources.Load<Material>("Materials/FurShell");
            if (!template) return;
            var l = look.Value;
            int n = Application.isMobilePlatform ? l.phoneShells : l.shells;
            // 12-12 (QQ, GPT round 8 #1): Avoid refreshing wild property blocks when no shell slots are actually rebuilt.
            bool rebuilt = false;
            foreach (var r in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                // the far LOD carries its own baked atlas and is seen too small for fur
                if (r.name == "far" || !r.sharedMesh || r.sharedMesh.subMeshCount != 1) continue;
                var mats = r.sharedMaterials;
                if (mats.Length != 1 || !mats[0] || !mats[0].HasProperty(BaseMap)) continue;
                var body = mats[0];
                // ModelLibrary.Place has already scaled the model: the fur keeps the same share of the body at any size
                int mm = Mathf.Max(1, Mathf.RoundToInt(l.length * r.bounds.size.y * 1000));
                var list = new Material[n + 1]; list[0] = body;
                for (int i = 0; i < n; i++) list[i + 1] = Shell(body, i, n, mm, l);
                r.sharedMaterials = list;
                // 12-12 (QQ, GPT round 8 #1): Defer the model-wide refresh until all new shell stacks are installed.
                rebuilt = true;
            }
            // 12-12 (QQ, GPT round 8 #1): Init handles the first Place before model is assigned; later regrowth must restore only the owning wild model's overrides.
            if (!rebuilt) return;
            var wild = root.GetComponentInParent<Lingmu.Game.WildPet>(true);
            if (wild && wild.model && root.transform.IsChildOf(wild.model)) wild.RefreshWildShading();
        }

        static Material Shell(Material body, int i, int n, int mm, Look l)
        {
            if (made.TryGetValue((body, i, n, mm), out var m) && m) return m;
            m = new Material(template) { name = body.name + " fur " + (i + 1) };
            var tex = body.GetTexture(BaseMap);
            m.SetTexture(BaseMap, tex);
            // tools/art/make_fur_masks.py: no fur on eyes, noses and metal (white = fur); no mask means fur everywhere
            var mask = tex ? Resources.Load<Texture2D>("Textures/Fur/" + tex.name + "_fur") : null;
            if (mask) m.SetTexture("_FurMask", mask);
            m.SetFloat("_Shell", (i + 1f) / n);
            m.SetFloat("_FurLength", mm * .001f);
            m.SetFloat("_Density", l.density);
            m.SetFloat("_Comb", l.comb);
            m.SetFloat("_Inner", l.inner);
            foreach (var p in new[] { "_ShadowTint", "_DeepTint", "_BaseColor" })
                if (body.HasProperty(p)) m.SetColor(p, body.GetColor(p));
            foreach (var p in new[] { "_Step", "_Soft", "_Ambient" })
                if (body.HasProperty(p)) m.SetFloat(p, body.GetFloat(p));
            // after the opaque world and the sky, before particles; innermost first so the shells stack outward
            m.renderQueue = 2510 + i;
            made[(body, i, n, mm)] = m;
            return m;
        }
    }
}
