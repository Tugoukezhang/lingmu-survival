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

        public static LighthouseView Place(Transform root, bool lit)
        {
            var view = root.gameObject.AddComponent<LighthouseView>();
            if (ModelLibrary.HasModel("lighthouse"))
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

        public void SetLit(bool lit)
        {
            if (glass) glass.SetBurning(lit);
            else if (window)
            {
                if (lit) window.sharedMaterial = PropFx.Ink("white");
                PropFx.Tint(window, lit ? PropFx.Gold : new Color(.32f, .35f, .36f));
            }
        }
    }
}
