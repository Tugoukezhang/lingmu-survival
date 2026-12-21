// A pet as a live 3D model inside the UI (partner panel, battle). Each stage is a little set far below the islands: the
// model (ModelLibrary.Place, so it has its toon shading, swinging ears and blinking) on a soft round shadow, and a camera
// that sees only that set and draws it into a texture with a clear background, shown by a RawImage on this object.
//   Show(key, yaw)   the model (false when there is none: evolved / human forms, pets not modelled yet → keep the 2D art)
//   Act("attack" / "skill" / "hit" / "happy")   the pet's own clip (World/PetClips), then back to idle
//   Faint()          the faint clip, then it stays down with its eyes shut; Down() = already down
//   Turnable         drag to turn it round, tap for a happy hop (partner panel)
using System.Collections;
using Lingmu.World;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Lingmu.UI
{
    public class PetStage : MonoBehaviour, IDragHandler, IPointerClickHandler
    {
        public const int Layer = 29;            // drawn by stage cameras only
        public bool Turnable;
        public RawImage Image { get; private set; }
        internal float PawY { get; private set; }
        internal float HeartY { get; private set; }

        static int made;
        static readonly System.Collections.Generic.HashSet<Camera> stageCams = new System.Collections.Generic.HashSet<Camera>();
        static Texture2D blobTex;
        Transform set, holder, shadow;
        Camera cam;
        RenderTexture rt;
        GameObject model;
        Animator an;
        Blink blink;
        string key;
        float yaw, dragged;
        bool down;
        Coroutine fainting;

        public static PetStage Create(Transform parent, string name = "pet3d")
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var s = go.AddComponent<PetStage>();
            s.Image = go.AddComponent<RawImage>(); s.Image.raycastTarget = false; s.Image.enabled = false;
            return s;
        }

        public static bool HasModel(string key) => key != null && ModelLibrary.Get && ModelLibrary.Get.Find(key)?.model;

        // 12-13 (QW, owner feedback): Keep the art fallback for people and missing grown skins. Never show a juvenile as the reveal.
        public static string KeyFor(string species, bool evolved, string form)
        {
            if (form == "human") return null;
            string key = "pet_" + species;
            if (!evolved) return key;
            return HasModel(key + "_evolved") ? key + "_evolved" : null;
        }

        public bool Show(string petKey, float turn)
        {
            if (!HasModel(petKey)) { Clear(); return false; }
            if (!set) Build();
            bool fresh = petKey != key || !model;
            if (fresh)
            {
                if (model) Destroy(model);
                key = petKey;
                holder.localRotation = Quaternion.identity;   // Place turns the model in world space
                model = ModelLibrary.Place(key, holder, holder.position, 1f, true, 0);
                an = model.GetComponentInChildren<Animator>();
                if (an) an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                blink = model.GetComponent<Blink>();
                var cs = model.GetComponent<ContactShadow>(); if (cs) cs.Remove();   // the stage has its own shadow
                SetLayer(model.transform);
                Frame();
            }
            yaw = turn; holder.localRotation = Quaternion.Euler(0, yaw, 0);
            if (fresh || down || fainting != null) Stand();   // a refresh of the same pet doesn't restart its idle
            Image.raycastTarget = Turnable;
            Image.enabled = true;
            Image.color = Color.white;
            cam.enabled = true;
            return true;
        }

        public void Clear()
        {
            key = null;
            if (model) Destroy(model);
            if (Image) Image.enabled = false;
            if (cam) cam.enabled = false;
        }

        public void Act(string act) { if (an && fainting == null) PetClips.Play(an, act); }

        public void Faint()
        {
            if (!an) return;
            if (fainting != null) StopCoroutine(fainting);
            fainting = StartCoroutine(FaintThenStay());
        }

        // already down (the battle screen refreshing on a fainted pet): last frame of the faint clip, eyes shut
        public void Down()
        {
            if (!an) return;
            var s = PetClips.State(an, "faint");
            if (s != null) { an.Play(s, 0, 0.98f); an.Update(0); an.speed = 0; }
            if (blink) blink.Hold = true;
            down = true;
        }

        // The evolution stage floats on painted mist. A floor shadow clips at the render target edge.
        internal void HideFloorShadow() { if (shadow) shadow.gameObject.SetActive(false); }

        public void Tint(Color c) { if (Image) Image.color = c; }

        void Stand()
        {
            if (fainting != null) { StopCoroutine(fainting); fainting = null; }
            if (an) { an.speed = 1; an.Play("Move", 0, Random.value); an.SetFloat("Speed", 0); }
            if (blink) blink.Hold = false;
            down = false;
        }

        IEnumerator FaintThenStay()
        {
            var s = PetClips.State(an, "faint");
            if (s != null)
            {
                an.speed = 1; an.CrossFadeInFixedTime(s, 0.06f, 0, 0);
                yield return null; yield return null;
                float len = an.GetNextAnimatorStateInfo(0).length;
                if (len <= 0) len = an.GetCurrentAnimatorStateInfo(0).length;
                yield return new WaitForSeconds(Mathf.Max(0.2f, len * 0.94f));
                an.speed = 0;   // stay lying down instead of going back to idle
            }
            if (blink) blink.Hold = true;
            down = true; fainting = null;
        }

        void Build()
        {
            int slot = made++;
            set = new GameObject("PetStage set").transform;
            set.position = new Vector3(4000 + (slot % 16) * 100, -3000, (slot / 16) * 100);
            holder = new GameObject("holder").transform; holder.SetParent(set, false);
            // soft round shadow under the feet
            if (!blobTex) blobTex = Blob();
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(q.GetComponent<Collider>());
            shadow = q.transform; shadow.SetParent(set, false); shadow.localRotation = Quaternion.Euler(90, 0, 0);
            var tpl = Resources.Load<Material>("Materials/TransparentUnlit");
            var m = tpl ? new Material(tpl) : new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            m.SetTexture("_BaseMap", blobTex); m.SetColor("_BaseColor", new Color(0.28f, 0.2f, 0.12f, 0.42f));
            var qr = q.GetComponent<Renderer>(); qr.sharedMaterial = m; qr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; qr.receiveShadows = false;
            SetLayer(shadow);
            // camera: sees the set only, clear background (cream, so soft edges don't go dark over the light UI)
            var cg = new GameObject("camera"); cg.transform.SetParent(set, false);
            cam = cg.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.97f, 0.94f, 0.87f, 0);
            cam.cullingMask = 1 << Layer; cam.fieldOfView = 22; cam.nearClipPlane = 0.1f; cam.farClipPlane = 30; cam.allowHDR = false;
            var data = cg.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = false; data.antialiasing = AntialiasingMode.None; data.renderShadows = false;
            stageCams.RemoveWhere(c => !c); stageCams.Add(cam);
            foreach (var c in Camera.allCameras) if (!stageCams.Contains(c)) c.cullingMask &= ~(1 << Layer);   // world cameras never see the sets (other stages must)
            var r = ((RectTransform)transform).rect;
            var canvas = GetComponentInParent<Canvas>();
            float scale = canvas ? canvas.rootCanvas.scaleFactor : 1;
            int w = Mathf.Clamp(Mathf.RoundToInt(r.width * scale), 128, 1024), h = Mathf.Clamp(Mathf.RoundToInt(r.height * scale), 128, 1024);
            rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4, name = "PetStage" };
            cam.targetTexture = rt;
            // The displayed rectangle can differ from the capped texture resolution.
            cam.aspect = r.width > 0 && r.height > 0 ? r.width / r.height : w / (float)h;
            Image.texture = rt;
        }

        // the camera looks at the model from the front, a little from above; feet near the bottom, the whole pet in view
        void Frame()
        {
            var b = ModelLibrary.Bounds(model);
            float hgt = b.size.y, wid = Mathf.Max(b.size.x, b.size.z);
            float need = Mathf.Max(hgt / 0.74f, wid / 0.86f / Mathf.Max(cam.aspect, 0.1f));    // view height that fits it
            float pitch = 9f, dist = need / (2 * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad));
            var feet = new Vector3(b.center.x, b.min.y, b.center.z);
            var aim = feet + Vector3.up * need * 0.42f;
            cam.transform.position = aim + Quaternion.Euler(pitch, 180, 0) * new Vector3(0, 0, -dist);
            cam.transform.rotation = Quaternion.LookRotation(aim - cam.transform.position);
            // Project the fitted model in stage-local units. The six shapes have different aspect ratios.
            float height = Image.rectTransform.rect.height;
            PawY = (cam.WorldToViewportPoint(feet).y - .5f) * height;
            HeartY = (cam.WorldToViewportPoint(feet + Vector3.up * (.44f * hgt)).y - .5f) * height;
            shadow.position = feet + Vector3.up * 0.004f;
            shadow.localScale = new Vector3(wid * 0.95f, Mathf.Min(b.size.z, wid) * 0.8f + 0.1f, 1);
        }

        static void SetLayer(Transform t) { t.gameObject.layer = Layer; foreach (Transform c in t) SetLayer(c); }

        static Texture2D Blob()
        {
            const int n = 64;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "blob shadow" };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2 - 1, dy = (y + 0.5f) / n * 2 - 1, d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1 - d); a = a * a * (3 - 2 * a);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            t.SetPixels32(px); t.Apply();
            return t;
        }

        public void OnDrag(PointerEventData e)
        {
            if (!Turnable || !holder) return;
            dragged += Mathf.Abs(e.delta.x);
            yaw -= e.delta.x * 0.5f; holder.localRotation = Quaternion.Euler(0, yaw, 0);
        }

        public void OnPointerClick(PointerEventData e)
        {
            if (Turnable && dragged < 8) { Act("happy"); GameAudio.Play("happy"); }
            dragged = 0;
        }

        void OnRectTransformDimensionsChange()
        {
            if (!cam || !model) return;
            var r = ((RectTransform)transform).rect;
            if (r.height <= 0 || r.width <= 0 || Mathf.Approximately(cam.aspect, r.width / r.height)) return;
            cam.aspect = r.width / r.height;
            Frame();
        }

        void OnEnable() { if (cam && model) cam.enabled = true; }
        void OnDisable() { if (cam) cam.enabled = false; }

        void OnDestroy()
        {
            if (set) Destroy(set.gameObject);
            if (rt) { rt.Release(); Destroy(rt); }
        }
    }
}
