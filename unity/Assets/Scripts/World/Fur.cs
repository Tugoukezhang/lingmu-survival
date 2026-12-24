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

        // 12-12 (QT, precision round): Keep short locks near a pixel at phone distance. The shark has surface velvet only. 建议
        static Look? For(string key) => key switch
        {
            "pet_shark" => new Look(),
            // 12-13 (QW, owner feedback): Give the tapered edge room at battle scale without adding layers or hiding face paint. 建议
            "pet_fox" => new Look { shells = 8, phoneShells = 4, length = .023f, density = 91, comb = .245f, inner = .035f },
            "pet_pup" => new Look { shells = 8, phoneShells = 4, length = .024f, density = 90, comb = .29f, inner = .040f },
            "pet_acorn" => new Look { shells = 8, phoneShells = 4, length = .017f, density = 94, comb = .15f, inner = .025f },
            "pet_starbear" => new Look { shells = 8, phoneShells = 4, length = .025f, density = 94, comb = .24f, inner = .040f },
            "pet_shadecat" => new Look { shells = 8, phoneShells = 4, length = .022f, density = 90, comb = .255f, inner = .030f },
            "boss_guardian" => new Look { shells = 12, phoneShells = 6, length = .011f, density = 112, comb = .25f, inner = .040f },
            // 12-12 (QR, review round 9): Preserve the original fallback for pets without a species profile. 建议
            _ when key.StartsWith("pet_") => new Look { shells = 8, phoneShells = 4, length = .026f, density = 80, comb = .35f, inner = .08f },
            _ => null
        };

        static Material template;
        static Texture2D wisp;
        static readonly Dictionary<(Material, int, int, int), Material> made = new Dictionary<(Material, int, int, int), Material>();
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap");

        // 12-12 (QR, review round 9): Match the actual atlas, including P-series UVs. Toon caches by texture and key, before Blink takes its copies. 建议
        // 12-12 (QT, precision round): Toon now owns the rim and the closed-eye reference on the shared body.
        // 12-13 (QW, owner feedback): Mask setup must not overwrite the pet profile if an LOD shares its material.
        static Texture Plush(Material body, bool pet)
        {
            if (!body.HasProperty("_Plush")) return null;
            if (body.GetFloat("_Plush") > 0) return body.GetTexture("_FurMask");
            var tex = body.GetTexture(BaseMap);
            var mask = tex ? Resources.Load<Texture2D>("Plush/" + tex.name + "_mask") : null;
            if (!mask) return null;
            body.SetTexture("_FurMask", mask);
            body.SetFloat("_Plush", 1f);
            // 12-13 (QW, owner feedback): Keep the original mask defaults only on the guardian.
            if (pet) return mask;
            // 12-12 (QT, precision round): Leave the per-role light settings intact when installing pile.
            // 12-12 (QS, review round 10): Broaden the light transition across small tufts and let the welded shape carry it. 建议
            body.SetFloat("_Volume", .90f);
            body.SetFloat("_Soft", .245f);
            body.SetFloat("_Brush", .16f);
            body.SetColor("_ShadowTint", new Color(.81f, .82f, .97f));
            body.SetColor("_DeepTint", new Color(.69f, .66f, .87f));
            return mask;
        }

        // 12-13 (QW, owner feedback): Both pet LODs get a rounder light mass and lilac shade. The guardian also has a packed mask, so gate by role. 建议
        static void PetCoat(Material body, string key)
        {
            if (!body.HasProperty("_PetCoat") || body.GetFloat("_PetCoat") > 0) return;
            body.SetFloat("_PetCoat", 1f);
            body.SetFloat("_Volume", .90f);
            body.SetFloat("_Soft", .36f);
            body.SetFloat("_Brush", .04f);
            // 12-24 (Claude): cream, orange and brown fur lies in a warm shade, blue and dark fur in a cool one
            bool warm = key.StartsWith("pet_fox", System.StringComparison.Ordinal) || key.StartsWith("pet_acorn", System.StringComparison.Ordinal) || key.StartsWith("pet_starbear", System.StringComparison.Ordinal);
            body.SetColor("_ShadowTint", warm ? new Color(.93f, .80f, .76f) : new Color(.82f, .805f, .934f));
            body.SetColor("_DeepTint", warm ? new Color(.80f, .60f, .58f) : new Color(.68f, .635f, .835f));
            body.SetFloat("_OutlineWidth", 0f);
            body.SetShaderPassEnabled("SRPDefaultUnlit", false);
        }

        public static void Apply(GameObject root, string key)
        {
            // 12-13 (QW, owner feedback): Evolved skins keep their base pile profile (the shark keeps zero shells).
            var look = For(key.EndsWith("_evolved", System.StringComparison.Ordinal) ? key.Substring(0, key.Length - "_evolved".Length) : key);
            if (!root || look == null) return;
            var l = look.Value;
            int n = Application.isMobilePlatform ? l.phoneShells : l.shells;
            // 12-12 (QR, review round 9): Face paint also works on the smooth shark, without loading a shell material. 建议
            if (n > 0 && !template) template = Resources.Load<Material>("Materials/FurShell");
            // 12-12 (QQ, GPT round 8 #1): Avoid refreshing wild property blocks when no shell slots are actually rebuilt.
            bool rebuilt = false;
            // 12-13 (QW, owner feedback): The guardian has its own lighting, even when the mask is present.
            bool pet = key.StartsWith("pet_", System.StringComparison.Ordinal);
            foreach (var r in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                // 12-13 (QW, owner feedback): The far mesh keeps its own atlas, with no shell, eye or bind-space dependency. 建议
                if (!r.sharedMesh || r.sharedMesh.subMeshCount != 1) continue;
                var mats = r.sharedMaterials;
                if (mats.Length != 1 || !mats[0] || !mats[0].HasProperty(BaseMap)) continue;
                var body = mats[0];
                // 12-13 (QW, owner feedback): Both LODs and the smooth sailor need the profile before any shell early-out.
                if (pet) PetCoat(body, key);
                if (r.name == "far") continue;
                // 12-12 (QR, review round 9): Share one packed atlas between the body and all its layers. 建议
                // 12-12 (QT, precision round): UV3 uses mesh depth as its unit. Correct it once and size the coat from the rest mesh, independent of the animation bounds. 建议
                // 12-13 (QW, owner feedback): Give each masked role its own palette.
                var mask = Plush(body, pet);
                if (n == 0 || !template) continue;
                var size = r.sharedMesh.bounds.size;
                var coat = l;
                if (mask) coat.density *= size.y / Mathf.Max(size.z, 1e-4f);
                float height = mask ? r.transform.TransformVector(Vector3.forward * size.z).magnitude : r.bounds.size.y;
                int mm = Mathf.Max(1, Mathf.RoundToInt(l.length * height * 1000));
                var list = new Material[n + 1]; list[0] = body;
                // 12-12 (QT, precision round): All layers share the corrected density. 建议
                for (int i = 0; i < n; i++) list[i + 1] = Shell(body, i, n, mm, coat, mask);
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
            if (body.HasProperty("_PlumeScale") && body.GetFloat("_PlumeScale") > 0)
            {
                // Use the same sampler and material slots. Keep dense underfur
                // inside, with separate tapered dry-brush strokes at the edge.
                if (i * 2 >= n && !wisp) wisp = Resources.Load<Texture2D>("Textures/Wisp");
                bool outer = i * 2 >= n && wisp;
                m.SetTexture("_Plume", outer ? wisp : body.GetTexture("_Plume"));
                m.SetFloat("_Wisp", outer ? 1 : 0);
                m.SetFloat("_CombedLayers", n);
                m.SetFloat("_PlumeScale", body.GetFloat("_PlumeScale"));
            }
            m.SetFloat("_Comb", l.comb);
            m.SetFloat("_Inner", l.inner);
            // 12-12 (QT, precision round): A transparent tip must not hide the body's light direction or change its face shading.
            foreach (var p in new[] { "_HeadSphere", "_EyeLine", "_Finish" })
                if (body.HasProperty(p)) m.SetVector(p, body.GetVector(p));
            foreach (var p in new[] { "_ShadowTint", "_DeepTint", "_BaseColor", "_RimColor", "_EmissiveRim", "_Subsurface" })
                if (body.HasProperty(p)) m.SetColor(p, body.GetColor(p));
            // 12-13 (QW, owner feedback): Match the owner's light ramp on every cached layer.
            foreach (var p in new[] { "_PetCoat", "_Step", "_Soft", "_Ambient", "_TopLift", "_Rim", "_LitRim", "_SkyRim", "_AlwaysRim" })
                if (body.HasProperty(p)) m.SetFloat(p, body.GetFloat(p));
            // after the opaque world and the sky, before particles; innermost first so the shells stack outward
            m.renderQueue = 2510 + i;
            made[(body, i, n, mm)] = m;
            return m;
        }
    }
}
