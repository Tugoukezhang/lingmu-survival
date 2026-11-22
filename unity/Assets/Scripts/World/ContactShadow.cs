// A soft dark patch on the ground right under a character or pet: the darkening where it touches the ground, under the
// sun's real shadow, so characters stop looking pasted onto the grass (owner 11-22: "not natural"). One flat quad with a
// round fade that follows the model across the ground. Added by ModelLibrary.Place; UI stages remove it (they have their own).
using UnityEngine;

namespace Lingmu.World
{
    public class ContactShadow : MonoBehaviour
    {
        static Texture2D tex;
        static Material mat;
        Transform quad;
        float lift;

        public static ContactShadow Add(GameObject model)
        {
            if (!model) return null;
            var b = ModelLibrary.Bounds(model);
            float w = Mathf.Max(b.size.x, b.size.z) * 0.85f;
            var cs = model.AddComponent<ContactShadow>();
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(q.GetComponent<Collider>());
            q.name = "contact shadow";
            q.transform.SetParent(model.transform, true);
            q.transform.rotation = Quaternion.Euler(90, 0, 0);
            float s = model.transform.lossyScale.x;
            q.transform.localScale = new Vector3(w, w * 0.8f, 1) / Mathf.Max(s, 1e-4f);
            var r = q.GetComponent<Renderer>();
            r.sharedMaterial = Shared(); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            cs.quad = q.transform; cs.lift = b.min.y - model.transform.position.y + 0.012f;
            cs.LateUpdate();
            return cs;
        }

        public void Remove() { if (quad) { quad.gameObject.SetActive(false); Destroy(quad.gameObject); } Destroy(this); }   // inactive at once: out of Bounds() this frame

        void LateUpdate()
        {
            if (!quad) return;
            var p = transform.position;
            quad.position = new Vector3(p.x, p.y + lift, p.z);
            quad.rotation = Quaternion.Euler(90, transform.eulerAngles.y, 0);
        }

        static Material Shared()
        {
            if (mat) return mat;
            if (!tex)
            {
                const int n = 64;
                tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "contact shadow" };
                var px = new Color32[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float dx = (x + 0.5f) / n * 2 - 1, dy = (y + 0.5f) / n * 2 - 1, d = Mathf.Sqrt(dx * dx + dy * dy);
                        float a = Mathf.Clamp01(1 - d); a = a * a * (3 - 2 * a);
                        px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
                    }
                tex.SetPixels32(px); tex.Apply();
            }
            var tpl = Resources.Load<Material>("Materials/TransparentUnlit");
            mat = tpl ? new Material(tpl) : new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            mat.name = "Contact shadow";
            mat.SetTexture("_BaseMap", tex); mat.SetColor("_BaseColor", new Color(0.16f, 0.12f, 0.08f, 0.38f));
            return mat;
        }
    }
}
