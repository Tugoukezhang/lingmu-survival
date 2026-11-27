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
            bool pet = key.StartsWith("pet_");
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
                        t.SetFloat("_Soft", pet ? 0.25f : 0.21f);
                        t.SetFloat("_Rim", pet ? 0.32f : 0.24f);
                        t.SetFloat("_OutlineWidth", pet ? 0.00075f : 0.00085f);
                        made[(tex, key)] = t;
                    }
                    mats[i] = t;
                }
                r.sharedMaterials = mats;
            }
        }
    }
}
