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
            float front = Mathf.Sign(h.depth);
            bool bind = mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord2) && size.y > 0 && size.z > 0;
            m.SetVector("_EyeLine", new Vector4(h.gap / h.radius, bind && h.iris > 0 ? h.radius / h.iris : 0, front, closed ? 1 : 0));
            if (!bind) return;
            float scale = size.z / size.y;
            m.SetVector("_HeadSphere", new Vector4(size.x * .5f / size.y - front * h.x * scale,
                .5f + h.depth * scale, (1f - h.y) * scale, h.radius * scale));
            // 12-12 (QT, precision round): Bell and lens dots in the eye plane, measured in body heights then converted to head radii. 建议
            if (key == "pet_fox") m.SetVector("_Fitting", new Vector4(0, .352f - h.y, .011f, .014f) / h.radius);
            if (key == "pet_acorn") m.SetVector("_Fitting", new Vector4(.113f, .748f - h.y, .036f, .012f) / h.radius);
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
                        t.SetFloat("_Soft", pet ? 0.12f : 0.11f);
                        t.SetFloat("_Volume", pet ? 0.7f : 0.55f);
                        t.SetFloat("_Brush", pet ? 0.9f : 0.7f);
                        t.SetFloat("_OutlineWidth", pet ? 0.00075f : 0.00085f);
                        // 12-12 (QT, precision round): One key edge per role. LitRim mixes pale pigment into it, SkyRim only fills night shadows. Keep the guardian's battle overrides. 建议
                        bool hero = key == "hero" || key == "player", boss = key == "boss_guardian";
                        t.SetFloat("_Rim", boss ? .32f : pet ? .38f : hero ? .36f : .34f);
                        t.SetFloat("_LitRim", boss ? .24f : pet ? .28f : hero ? .38f : .32f);
                        t.SetFloat("_SkyRim", boss ? .07f : pet ? .09f : hero ? .10f : .08f);
                        t.SetFloat("_Ambient", hero || pet ? .46f : .40f);
                        t.SetFloat("_TopLift", hero || pet ? .20f : .12f);
                        // 12-12 (QT, precision round): Local paint corrections belong to their own atlases, including the smooth sailor with no shell slots. 建议
                        t.SetVector("_Finish", new Vector4(key == "pet_shark" ? 1 : 0, key == "pet_shadecat" ? 1 : 0,
                            key == "hero" ? 1 : 0, key == "pet_acorn" ? 1 : 0));
                        SetFace(t, r, key);
                        made[(tex, key)] = t;
                    }
                    mats[i] = t;
                }
                r.sharedMaterials = mats;
            }
        }
    }
}
