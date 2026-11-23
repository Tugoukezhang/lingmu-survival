// A number or word that pops up in the world and floats away (owner 11-23: "no damage numbers"): damage on the hero
// (red), hits on fog monsters (gold), "驱散！" when one breaks. Faces the camera, pops a little bigger, rises and fades.
using TMPro;
using UnityEngine;

namespace Lingmu.World
{
    public class FloatText : MonoBehaviour
    {
        TextMeshPro text; float t; Vector3 from; Color color;
        const float Life = 0.95f;

        public static FloatText Show(Vector3 at, string s, Color color, float size = 3.2f)
        {
            var go = new GameObject("float text");
            go.transform.position = at;
            var f = go.AddComponent<FloatText>();
            f.text = go.AddComponent<TextMeshPro>();
            f.text.font = UI.UiKit.Bold; f.text.text = s; f.text.fontSize = size; f.text.alignment = TextAlignmentOptions.Center;
            f.text.fontStyle = FontStyles.Bold; f.text.outlineWidth = 0.3f; f.text.outlineColor = new Color32(70, 45, 35, 255);
            f.text.rectTransform.sizeDelta = new Vector2(3, 1); f.text.textWrappingMode = TextWrappingModes.NoWrap;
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
            float pop = k < 0.12f ? Mathf.Lerp(1.5f, 1f, k / 0.12f) : 1f;
            transform.localScale = Vector3.one * pop;
            var cam = Camera.main;
            if (cam) transform.rotation = Quaternion.LookRotation(transform.position - cam.transform.position, cam.transform.up);
            var c = color; c.a = 1 - Mathf.Clamp01((k - 0.55f) / 0.45f); text.color = c;
        }
    }
}
