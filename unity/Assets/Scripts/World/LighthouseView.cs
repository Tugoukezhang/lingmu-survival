using System.Collections.Generic;
using UnityEngine;

namespace Lingmu.World
{
    public sealed class LighthouseView : MonoBehaviour
    {
        // 建议：两地塔高 4.2 米。A03 网格的灯室中心在塔高 73.5%，环形平台在 65%。
        // Distance from the north island's landing to the level clearing between its trees.
        internal const float BankInset = 2.375f;
        public const float ModelHeight = 4.2f;
        public float LampHeight { get; private set; }
        public Vector3 Ledge { get; private set; }
        OutdoorFixture glass;
        Renderer window;
        MeshRenderer lamp, halo;
        Material unlit;
        static readonly int Lamplight = Shader.PropertyToID("_LingmuLamplight");

        // The halo is small and faint by day, wide at night, and breathes slowly.
        void LateUpdate()
        {
            if (!halo || !halo.enabled) return;
            var eye = Camera.main; if (!eye) return;
            var at = transform.position + Vector3.up * LampHeight; var way = (eye.transform.position - at).normalized;
            halo.transform.SetPositionAndRotation(at + way * .46f, Quaternion.LookRotation(-way, eye.transform.up));
            halo.transform.localScale = Vector3.one * (Mathf.Lerp(1.5f, 3.6f, Shader.GetGlobalFloat(Lamplight)) * (1 + .05f * Mathf.Sin(Time.time * 1.3f)));
        }

        public static LighthouseView Place(Transform root, bool lit)
        {
            var view = root.gameObject.AddComponent<LighthouseView>();
            // 12-23 (Claude): the tower of the prop kit (tools/kit/bridges.py). Its light is a body of its own with a halo that turns to the eye.
            if (KitMesh.Has("lighthouse_0"))
            {
                KitMesh.Place("lighthouse_0", root, root.position, 0, 1, "lighthouse");
                var panes = KitMesh.Place("lighthouse_glass", root, root.position, 0, 1, "windows").GetComponent<MeshRenderer>(); panes.sharedMaterial = KitMesh.Glass; panes.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                HouseKit.Lantern(root, HouseKit.Round(-40, .98f, 1.02f), 1);
                view.lamp = KitMesh.Place("lighthouse_lamp", root, root.position, 0, 1, "tower light").GetComponent<MeshRenderer>(); view.unlit = view.lamp.sharedMaterial;
                view.LampHeight = 3.09f; view.Ledge = root.position + new Vector3(.42f, 2.73f, -.58f);
                var glow = Resources.Load<Material>("Materials/FxAdd");
                if (glow) { view.halo = FogSmoke.Quad(root, "tower halo", glow); PropFx.Tint(view.halo, new Color(1f, .74f, .36f, .42f)); }
            }
            else if (ModelLibrary.HasModel("lighthouse"))
            {
                var model = ModelLibrary.Place("lighthouse", root, root.position, ModelHeight, true, 180);
                view.glass = OutdoorFixture.Attach(model, OutdoorFixture.Surface.Lighthouse);
                view.LampHeight = ModelHeight * .735f;
                // 建议落脚点：平台中心向右、向前挪塔高的 12%、17%，让出灯窗。
                view.Ledge = root.position + new Vector3(.12f, .65f, -.17f) * ModelHeight;
            }
            else
            {
                PropFx.Piece(root, "塔基", Vector3.up * .12f, new Vector3(1.1f, .14f, 1.1f), new Color(.55f, .58f, .57f), PrimitiveType.Cylinder);
                PropFx.Piece(root, "塔身", Vector3.up * .94f, new Vector3(.78f, .78f, .78f), new Color(.85f, .80f, .68f), PrimitiveType.Cylinder);
                view.LampHeight = 1.92f;
                view.window = PropFx.Piece(root, "灯窗", Vector3.up * view.LampHeight, new Vector3(.6f, .23f, .6f), Color.white, PrimitiveType.Cylinder).GetComponent<Renderer>();
                PropFx.Piece(root, "塔顶", Vector3.up * 2.20f, new Vector3(.9f, .07f, .9f), new Color(.48f, .38f, .32f), PrimitiveType.Cylinder);
                view.Ledge = root.position + new Vector3(.22f, 2.27f, -.12f);
            }
            view.SetLit(lit);
            return view;
        }

        // 12-23 (Claude): in the battle the tower must not hide the tin about to be shot; it opens round it in dots (KitPaint, _FADE).
        List<Material> thinned;
        internal void SetTinSight(Vector4 tin)
        {
            if (glass) { glass.SetTinSight(tin); return; }
            if (thinned == null)
            {
                thinned = new List<Material>(); var made = new Dictionary<Material, Material>();
                foreach (var r in GetComponentsInChildren<MeshRenderer>(true))
                {
                    var own = r.sharedMaterials; bool any = false;
                    for (int i = 0; i < own.Length; i++)
                    {
                        if (!own[i] || own[i].shader.name != "Lingmu/Kit Paint") continue;
                        if (!made.TryGetValue(own[i], out var copy)) { copy = new Material(own[i]) { name = own[i].name + " (arena)" }; copy.EnableKeyword("_FADE"); made[own[i]] = copy; thinned.Add(copy); }
                        own[i] = copy; any = true;
                    }
                    if (any) r.sharedMaterials = own;
                }
            }
            foreach (var m in thinned) m.SetVector(ArenaTin, tin);
        }
        static readonly int ArenaTin = Shader.PropertyToID("_ArenaTin");
        void OnDestroy() { if (thinned != null) foreach (var m in thinned) Destroy(m); }

        public void SetLit(bool lit)
        {
            if (lamp) { lamp.sharedMaterial = lit ? KitMesh.Lit : unlit; if (halo) halo.enabled = lit; }
            else if (glass) glass.SetBurning(lit);
            else if (window)
            {
                if (lit) window.sharedMaterial = PropFx.Ink("white");
                PropFx.Tint(window, lit ? PropFx.Gold : new Color(.32f, .35f, .36f));
            }
        }
    }
}
