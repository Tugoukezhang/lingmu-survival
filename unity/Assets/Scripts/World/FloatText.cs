// A number or word that pops up in the world and floats away (owner 11-23: "no damage numbers"): damage on the hero
// (red), hits on fog monsters (gold), "驱散！" when one breaks. Faces the camera, pops a little bigger, rises and fades.
using TMPro;
using UnityEngine;

namespace Lingmu.World
{
    public class FloatText : MonoBehaviour
    {
        TextMeshPro text; float t; Vector3 from; Color color;
        // 12-12 (QQ): an optional nudge applied to the risen position every frame, inside Update (e.g. the gale battle's
        // outward drift that keeps pet texts off faces and under the HUD)
        public System.Func<Vector3, Vector3> Adjust;
        static Material outlined;
        // 12-07 (GPT + Antigravity review: the pale "安心 +42" was hard to read over cloud and grass on a phone): it lives a
        // little longer, holds full strength for most of that time, and its dark keyline is thicker. 建议
        const float Life = 1.25f, FadeFrom = 0.7f;

        public static FloatText Show(Vector3 at, string s, Color color, float size = 3.2f)
        {
            var go = new GameObject("float text");
            go.transform.position = at;
            var f = go.AddComponent<FloatText>();
            f.text = go.AddComponent<TextMeshPro>();
            f.text.font = UI.UiKit.Bold; f.text.text = s; f.text.fontSize = size; f.text.alignment = TextAlignmentOptions.Center;
            f.text.fontStyle = FontStyles.Bold;
            // the font's mobile SDF shader draws an outline only with OUTLINE_ON (a shader_feature): a saved material
            // (Resources/Materials/FloatTextBold, made by LingmuTools.MakeFloatTextMaterial) keeps that variant in builds
            if (!outlined) outlined = Resources.Load<Material>("Materials/FloatTextBold");
            if (outlined) f.text.fontSharedMaterial = outlined;
            else { f.text.outlineWidth = 0.38f; f.text.outlineColor = new Color32(66, 36, 44, 255); }
            f.text.rectTransform.sizeDelta = new Vector2(3, 1); f.text.textWrappingMode = TextWrappingModes.NoWrap;
            f.text.isOverlay = true;   // over the arena's cloud and mist cards
            f.color = color; f.text.color = color; f.from = at + new Vector3(Random.Range(-0.12f, 0.12f), 0, 0);
            f.Update();
            return f;
        }

        void Update()
        {
            t += Time.deltaTime;
            float k = t / Life;
            if (k >= 1) { Destroy(gameObject); return; }
            transform.position = from + Vector3.up * (0.25f + 0.7f * (1 - (1 - k) * (1 - k)));
            if (Adjust != null) transform.position = Adjust(transform.position);
            float pop = k < 0.12f ? Mathf.Lerp(1.5f, 1f, k / 0.12f) : 1f;
            transform.localScale = Vector3.one * pop;
            var cam = Camera.main;
            if (cam) transform.rotation = Quaternion.LookRotation(transform.position - cam.transform.position, cam.transform.up);
            var c = color; c.a = 1 - Mathf.Clamp01((k - FadeFrom) / (1 - FadeFrom)); text.color = c;
        }
    }
}
