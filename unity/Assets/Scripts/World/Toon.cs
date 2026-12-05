// Puts the Studio Ghibli soft gouache character shading (Shaders/LingmuToon.shader) on the hero, all pets, and all
// town residents when placed or awakened, keeping each model's own 4K texture.
using System.Collections.Generic;
using UnityEngine;

namespace Lingmu.World
{
    public static class Toon
    {
        static Material template;
        static readonly Dictionary<(Texture, string), Material> made = new Dictionary<(Texture, string), Material>();
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap"), MainTex = Shader.PropertyToID("_MainTex");

        public static void Apply(GameObject root, string key)
        {
            if (!root) return;
            if (!template) template = Resources.Load<Material>("Materials/Toon");
            if (!template) return;
            bool pet = key.StartsWith("pet_") || key == "boss_guardian";
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer || r.name == "contact shadow") continue;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i]; if (!m) continue;
                    var tex = m.HasProperty(BaseMap) ? m.GetTexture(BaseMap) : m.HasProperty(MainTex) ? m.GetTexture(MainTex) : null;
                    if (!made.TryGetValue((tex, key), out var t) || !t)
                    {
                        t = new Material(template) { name = "Toon " + key };
                        if (tex) t.SetTexture(BaseMap, tex);
                        // 11-28 matte painterly pass (owner: "油亮而不是吉卜力那种手绘风"): light the overall mass (volume
                        // normals), a narrower light edge broken by the painted strokes, and only a faint shadow-side bounce
                        t.SetFloat("_Soft", pet ? 0.12f : 0.11f);
                        t.SetFloat("_Rim", pet ? 0.38f : 0.34f);
                        t.SetFloat("_Volume", pet ? 0.7f : 0.55f);
                        t.SetFloat("_Brush", pet ? 0.9f : 0.7f);
                        t.SetFloat("_OutlineWidth", pet ? 0.00075f : 0.00085f);
                        if (t.HasProperty("_LitRim")) t.SetFloat("_LitRim", pet ? 0.30f : 0.22f);   // 12-06 建议
                        // Gentle night readability on dark hair/hats & companions without looking glossy in daylight
                        if (key == "hero" || key == "player" || pet)
                        {
                            t.SetFloat("_Ambient", 0.46f);
                            t.SetFloat("_SkyRim", 0.42f);
                            t.SetFloat("_TopLift", 0.20f);
                        }
                        made[(tex, key)] = t;
                    }
                    mats[i] = t;
                }
                r.sharedMaterials = mats;
            }
        }
    }
}
