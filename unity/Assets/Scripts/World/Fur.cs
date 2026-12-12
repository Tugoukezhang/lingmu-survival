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

        // 12-12 (QR, review round 9): Short pile in model heights, finer on small tufts. The shark gets face lighting only. 建议
        static Look? For(string key) => key switch
        {
            "pet_shark" => new Look(),
            "pet_fox" => new Look { shells = 8, phoneShells = 4, length = .016f, density = 108, comb = .22f, inner = .035f },
            "pet_pup" => new Look { shells = 8, phoneShells = 4, length = .018f, density = 102, comb = .26f, inner = .040f },
            "pet_acorn" => new Look { shells = 8, phoneShells = 4, length = .012f, density = 118, comb = .15f, inner = .025f },
            "pet_starbear" => new Look { shells = 8, phoneShells = 4, length = .017f, density = 112, comb = .20f, inner = .040f },
            "pet_shadecat" => new Look { shells = 8, phoneShells = 4, length = .015f, density = 106, comb = .24f, inner = .030f },
            "boss_guardian" => new Look { shells = 12, phoneShells = 6, length = .011f, density = 136, comb = .25f, inner = .040f },
            // 12-12 (QR, review round 9): Preserve the original fallback for pets without a species profile. 建议
            _ when key.StartsWith("pet_") => new Look { shells = 8, phoneShells = 4, length = .026f, density = 80, comb = .35f, inner = .08f },
            _ => null
        };

        static Material template;
        static readonly Dictionary<(Material, int, int, int), Material> made = new Dictionary<(Material, int, int, int), Material>();
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap");

        // 12-12 (QR, review round 9): Match the actual atlas, including P-series UVs. Toon caches by texture and key, before Blink takes its copies. 建议
        static Texture Plush(Material body, string key)
        {
            if (!body.HasProperty("_Plush")) return null;
            if (body.GetFloat("_Plush") > 0) return body.GetTexture("_FurMask");
            var tex = body.GetTexture(BaseMap);
            var mask = tex ? Resources.Load<Texture2D>("Plush/" + tex.name + "_mask") : null;
            if (!mask) return null;
            body.SetTexture("_FurMask", mask);
            body.SetFloat("_Plush", 1f);
            // 12-12 (QR, review round 9): Blink swaps only BaseMap. A matching shut atlas extinguishes the glint on that same frame.
            var closed = ModelLibrary.Get ? ModelLibrary.Get.Find(key)?.eyesClosed : null;
            if (closed) body.SetTexture("_PetClosed", closed);
            // 12-12 (QR, review round 9): Light the soft mass. Reduce contrast at the terminator and reserve the bright edge for sunlight. 建议
            body.SetFloat("_Volume", .84f);
            body.SetFloat("_Soft", .19f);
            body.SetFloat("_Brush", .22f);
            body.SetFloat("_Rim", .25f);
            body.SetColor("_ShadowTint", new Color(.81f, .82f, .97f));
            body.SetColor("_DeepTint", new Color(.69f, .66f, .87f));
            return mask;
        }

        public static void Apply(GameObject root, string key)
        {
            var look = For(key);
            if (!root || look == null) return;
            var l = look.Value;
            int n = Application.isMobilePlatform ? l.phoneShells : l.shells;
            // 12-12 (QR, review round 9): Face paint also works on the smooth shark, without loading a shell material. 建议
            if (n > 0 && !template) template = Resources.Load<Material>("Materials/FurShell");
            // 12-12 (QQ, GPT round 8 #1): Avoid refreshing wild property blocks when no shell slots are actually rebuilt.
            bool rebuilt = false;
            foreach (var r in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                // the far LOD carries its own baked atlas and is seen too small for fur
                if (r.name == "far" || !r.sharedMesh || r.sharedMesh.subMeshCount != 1) continue;
                var mats = r.sharedMaterials;
                if (mats.Length != 1 || !mats[0] || !mats[0].HasProperty(BaseMap)) continue;
                var body = mats[0];
                // 12-12 (QR, review round 9): Share one packed atlas between the body and all its layers. 建议
                var mask = Plush(body, key);
                if (n == 0 || !template) continue;
                // ModelLibrary.Place has already scaled the model: the fur keeps the same share of the body at any size
                int mm = Mathf.Max(1, Mathf.RoundToInt(l.length * r.bounds.size.y * 1000));
                var list = new Material[n + 1]; list[0] = body;
                // 12-12 (QR, review round 9): Resolve the mask once per coat. 建议
                for (int i = 0; i < n; i++) list[i + 1] = Shell(body, i, n, mm, l, mask);
                r.sharedMaterials = list;
                // 12-12 (QQ, GPT round 8 #1): Defer the model-wide refresh until all new shell stacks are installed.
                rebuilt = true;
            }
            // 12-12 (QQ, GPT round 8 #1): Init handles the first Place before model is assigned; later regrowth must restore only the owning wild model's overrides.
            if (!rebuilt) return;
            var wild = root.GetComponentInParent<Lingmu.Game.WildPet>(true);
            if (wild && wild.model && root.transform.IsChildOf(wild.model)) wild.RefreshWildShading();
        }

        // 12-12 (QR, review round 9): A shell uses the same paint controls as its own body.
        static Material Shell(Material body, int i, int n, int mm, Look l, Texture mask)
        {
            if (made.TryGetValue((body, i, n, mm), out var m) && m) return m;
            m = new Material(template) { name = body.name + " fur " + (i + 1) };
            var tex = body.GetTexture(BaseMap);
            m.SetTexture(BaseMap, tex);
            // 12-12 (QR, review round 9): Keep old single-channel masks usable when a packed atlas is absent. 建议
            if (mask) m.SetFloat("_Plush", 1f);
            else if (tex) mask = Resources.Load<Texture2D>("Textures/Fur/" + tex.name + "_fur");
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
