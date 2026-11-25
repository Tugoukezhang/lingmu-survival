// A soft dark patch on the ground right under a character, pet, building, tree or prop: ambient occlusion where it
// meets the grass so objects feel planted on the island. Dynamic characters keep LateUpdate enabled; static props build
// their blob once in Start() at runtime (avoiding unsaved Editor material references) and then disable Update.
using UnityEngine;

namespace Lingmu.World
{
    public class ContactShadow : MonoBehaviour
    {
        static Texture2D tex;
        static Material mat;

        public bool staticProp;
        public float scaleMult = 0.85f;
        Transform quad;
        float lift;

        public static ContactShadow Add(GameObject model)
        {
            if (!model) return null;
            var cs = model.GetComponent<ContactShadow>() ?? model.AddComponent<ContactShadow>();
            cs.staticProp = false; cs.scaleMult = 0.85f;
            if (Application.isPlaying) cs.EnsureQuad();
            return cs;
        }

        public static ContactShadow AddStatic(GameObject model, float mult = 0.82f)
        {
            if (!model) return null;
            var cs = model.GetComponent<ContactShadow>() ?? model.AddComponent<ContactShadow>();
            cs.staticProp = true; cs.scaleMult = mult;
            if (Application.isPlaying) cs.EnsureQuad();
            return cs;
        }

        void Start() => EnsureQuad();

        void EnsureQuad()
        {
            if (quad) return;
            var b = ModelLibrary.Bounds(gameObject);
            float wx = b.size.x * scaleMult, wz = b.size.z * scaleMult;
            if (wx < 0.05f || wz < 0.05f) { enabled = false; return; }
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(q.GetComponent<Collider>());
            q.name = "contact shadow";
            var r = q.GetComponent<Renderer>();
            r.sharedMaterial = Shared();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            quad = q.transform;
            if (staticProp)
            {
                quad.position = new Vector3(b.center.x, 0.015f, b.center.z);
                quad.rotation = Quaternion.Euler(90, 0, 0);
                quad.localScale = new Vector3(wx, wz, 1);
                quad.SetParent(transform, true);
                enabled = false;   // zero per-frame cost on non-moving scenery
            }
            else
            {
                float w = Mathf.Max(wx, wz);
                quad.SetParent(transform, true);
                quad.rotation = Quaternion.Euler(90, 0, 0);
                float s = transform.lossyScale.x;
                quad.localScale = new Vector3(w, w * 0.8f, 1) / Mathf.Max(s, 1e-4f);
                lift = b.min.y - transform.position.y + 0.012f;
                LateUpdate();
            }
        }

        public void Remove() { if (quad) { quad.gameObject.SetActive(false); Destroy(quad.gameObject); } Destroy(this); }

        void LateUpdate()
        {
            if (!quad || staticProp) return;
            var p = transform.position;
            quad.position = new Vector3(p.x, p.y + lift, p.z);
            quad.rotation = Quaternion.Euler(90, transform.eulerAngles.y, 0);
        }

        static Material Shared()
        {
            if (mat && tex) return mat;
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
            mat.SetTexture("_BaseMap", tex); mat.SetColor("_BaseColor", new Color(0.16f, 0.12f, 0.08f, 0.34f));
            return mat;
        }
    }
}
