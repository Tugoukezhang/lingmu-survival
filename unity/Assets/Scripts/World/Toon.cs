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

        // 12-12 (QT, precision round): FBX rest measurements in body heights: eye midpoint X, height, signed head depth, radius, half eye spacing, iris radius. Granny smiles with closed eyes. 建议
        static (float x, float y, float depth, float radius, float gap, float iris) Head(string key) => key switch
        {
            "hero"          => (    0, .727f, -.012f, .148f, .047f, .018f),
            "player"        => (.011f, .693f,  .012f, .157f, .058f, .023f),
            "npc_granny"    => (    0, .748f, -.012f, .156f,     0,     0),
            "npc_ali"       => (    0, .770f, -.010f, .148f, .055f, .019f),
            "npc_lumi"      => (    0, .727f, -.010f, .146f, .059f, .023f),
            "npc_innkeeper" => (    0, .793f, -.008f, .150f, .050f, .019f),
            "pet_fox"       => (.095f, .619f,  .205f, .258f, .088f, .040f),
            "pet_pup"       => (.067f, .656f,  .162f, .263f, .091f, .043f),
            "pet_acorn"     => (    0, .519f,  .230f, .282f, .126f, .036f),
            "pet_shark"     => (-.002f, .679f, -.050f, .280f, .114f, .047f),
            "pet_starbear"  => (.004f, .631f, -.015f, .220f, .075f, .034f),
            "pet_shadecat"  => (.002f, .574f,  .345f, .215f, .078f, .035f),
            // 12-13 (QW, owner feedback): Reproject the original head landmarks into the grown evolved meshes' bind bounds. 建议
            "pet_fox_evolved"      => ( .1393f, .5751f,  .2015f, .2043f, .0697f, .0317f),
            "pet_pup_evolved"      => ( .1280f, .6342f,  .1741f, .2163f, .0748f, .0354f),
            "pet_acorn_evolved"    => ( .0001f, .4928f,  .2324f, .2228f, .0995f, .0284f),
            "pet_shark_evolved"    => (-.0279f, .6499f, -.1286f, .2173f, .0885f, .0365f),
            "pet_starbear_evolved" => (-.0015f, .5878f,  .0254f, .1654f, .0564f, .0256f),
            "pet_shadecat_evolved" => ( .0003f, .5844f,  .3788f, .1926f, .0699f, .0314f),
            "boss_guardian" => (    0, .697f,  .020f, .180f, .067f, .029f),
            _ => default
        };

        // 12-12 (QT, precision round): UV3 is (positionOS - bounds.min) / size.y. These rigs stand along -Z, facing either sign of Y. Far LOD has its own atlas and no UV3. 建议
        static void SetFace(Material m, Renderer r, string key)
        {
            var h = Head(key);
            if (h.radius <= 0 || !(r is SkinnedMeshRenderer skin) || !skin.sharedMesh || r.name == "far") return;
            var mesh = skin.sharedMesh;
            // 12-12 (QT, precision round): Blink swaps the whole atlas. Compare against that same copy for both the hero and pets. 建议
            var closed = ModelLibrary.Get ? ModelLibrary.Get.Find(key)?.eyesClosed : null;
            if (closed) m.SetTexture("_PetClosed", closed);
            // 12-12 (QT, precision round): Keep the blink gate even if a mesh lacks bind coordinates. Only the face projection needs them. 建议
            var size = mesh.bounds.size;
            // 12-13 (QW, owner feedback): The grown bear's cape moves its head centre across the mid line; it still faces -Z. 建议
            float front = key == "pet_starbear_evolved" ? -1f : Mathf.Sign(h.depth);
            bool bind = mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord2) && size.y > 0 && size.z > 0;
            m.SetVector("_EyeLine", new Vector4(h.gap / h.radius, bind && h.iris > 0 ? h.radius / h.iris : 0, front, closed ? 1 : 0));
            if (!bind) return;
            // Rest-space offset below the eyes, half-width of the new opening and
            // the area occupied by the painted smile. Measurements in head radii.
            Vector4 lips = key switch
            {
                "hero" => new Vector4(.343f, .124f, .258f, .120f),
                "npc_granny" => new Vector4(.352f, .136f, .245f, .084f),
                "npc_ali" => new Vector4(.396f, .165f, .345f, .191f),
                "npc_lumi" => new Vector4(.352f, .123f, .182f, .076f),
                "npc_innkeeper" => new Vector4(.403f, .195f, .244f, .146f),
                _ => default
            };
            if (lips.z > 0)
            {
                Color32 cheek = key switch
                {
                    "npc_ali" => new Color32(246,197,161,255),
                    "npc_innkeeper" => new Color32(237,189,157,255),
                    "npc_granny" => new Color32(243,198,166,255),
                    _ => new Color32(245,202,172,255)
                };
                bool villager = key != "hero";
                m.SetTexture("_Vowels", Resources.Load<Texture2D>(villager ? "Textures/Murmur" : "Textures/Vowels"));
                m.SetFloat("_Resident", villager ? 1 : 0);
                m.SetVector("_Mouth", lips);
                if (key is "hero" or "npc_ali" or "npc_lumi" or "npc_granny")
                {
                    m.SetTexture("_FaceBrush", Resources.Load<Texture2D>("Textures/FaceBrush"));
                    m.SetTexture("_Iris", Resources.Load<Texture2D>("Textures/Iris"));
                    // Lid radii in head space, violet tint, and resident profile.
                    m.SetVector("_EyePaint", key switch
                    {
                        // Keep the lashes within the wire frames.
                        "npc_granny" => new Vector4(.150f, .148f, 0, -1),
                        "npc_lumi" => new Vector4(.178f, .196f, 1, 0),
                        "npc_ali" => new Vector4(.190f, .192f, 0, 1),
                        _ => new Vector4(.166f, .186f, 0, 0)
                    });
                }
                m.SetColor("_Cheek", cheek);
            }
            float scale = size.z / size.y;
            m.SetVector("_HeadSphere", new Vector4(size.x * .5f / size.y - front * h.x * scale,
                .5f + h.depth * scale, (1f - h.y) * scale, h.radius * scale));
            // 12-12 (QT, precision round): Bell and lens dots in the eye plane, measured in body heights then converted to head radii. 建议
            if (key == "pet_fox") m.SetVector("_Fitting", new Vector4(0, .352f - h.y, .011f, .014f) / h.radius);
            if (key == "pet_acorn") m.SetVector("_Fitting", new Vector4(.113f, .748f - h.y, .036f, .012f) / h.radius);
            // 12-13 (QW, owner feedback): Keep the two small highlights on the evolved hedgehog's original goggles. 建议
            if (key == "pet_acorn_evolved") m.SetVector("_Fitting", new Vector4(.0893f, .6737f - h.y, .0284f, .0095f) / h.radius);
        }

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
                        t.SetFloat("_Soft", .105f);
                        t.SetFloat("_Volume", pet ? 0.7f : 0.55f);
                        t.SetFloat("_Brush", pet ? 0.9f : 0.7f);
                        t.SetTexture("_Gouache", Resources.Load<Texture2D>("Textures/WoolPaint"));
                        t.SetFloat("_OutlineWidth", pet ? .00115f : .00125f);
                        // 12-12 (QT, precision round): One key edge per role. LitRim mixes pale pigment into it, SkyRim only fills night shadows. Keep the guardian's battle overrides. 建议
                        bool hero = key == "hero" || key == "player", boss = key == "boss_guardian";
                        if (hero || key.StartsWith("pet_fox") || key.StartsWith("pet_pup") ||
                            key.StartsWith("pet_acorn") || key.StartsWith("pet_shadecat") || key.StartsWith("pet_starbear"))
                        {
                            // 12-25 (Claude): the bear was missing here. Its layers of hair stood two pixels apart and drew rings round the arms and ears
                            bool down = key.StartsWith("pet_pup") || key.StartsWith("pet_shadecat") || key.StartsWith("pet_starbear");
                            t.SetTexture("_Plume", Resources.Load<Texture2D>(down ? "Textures/Down" : "Textures/Plume"));
                            t.SetFloat("_PlumeScale", hero ? 1.12f : .93f);
                        }
                        t.SetFloat("_Rim", boss ? .32f : pet ? .38f : hero ? .36f : .34f);
                        t.SetFloat("_LitRim", boss ? .24f : pet ? .28f : hero ? .38f : .32f);
                        t.SetFloat("_SkyRim", boss ? .07f : pet ? .09f : hero ? .10f : .08f);
                        t.SetFloat("_Ambient", hero || pet ? .46f : .40f);
                        t.SetFloat("_TopLift", hero || pet ? .20f : .12f);
                        // 12-12 (QT, precision round): Local paint corrections belong to their own atlases, including the smooth sailor with no shell slots. 建议
                        // 12-13 (QW, owner feedback): Evolved atlases are repaints of the base atlas on the same UVs; share its paint corrections.
                        string paint = key.EndsWith("_evolved", System.StringComparison.Ordinal) ? key.Substring(0, key.Length - "_evolved".Length) : key;
                        t.SetVector("_Finish", new Vector4(paint == "pet_shark" ? 1 : 0, paint == "pet_shadecat" ? 1 : 0,
                            paint == "hero" ? 1 : 0, paint == "pet_acorn" ? 1 : 0));
                        if (paint == "hero") t.SetTexture("_Weave", Resources.Load<Texture2D>("Textures/Herringbone"));
                        // 12-24 (Claude): threads of about 5 mm on everybody, whatever the scale of their atlas (26 threads to a tile). 建议
                        float tiles = paint switch { "hero" or "player" or "npc_ali" => 17, "npc_granny" => 20.5f, "npc_lumi" => 23.7f, _ => 0 };
                        if (tiles > 0) { t.SetTexture("_Cloth", Resources.Load<Texture2D>("Textures/Cloth")); t.SetFloat("_Thread", tiles); }
                        SetFace(t, r, key);
                        // 12-13 (QW, owner feedback): Bind the opt-in glow mask only for a matching evolution texture. 建议
                        if (tex && key.EndsWith("_evolved", System.StringComparison.Ordinal) && t.HasProperty("_EvoMask"))
                        {
                            var glow = Resources.Load<Texture2D>("Plush/Emission/" + tex.name + "_mask");
                            if (glow) { t.SetTexture("_EvoMask", glow); t.SetFloat("_EvoGain", .55f); }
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
