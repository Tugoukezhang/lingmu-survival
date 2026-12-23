// Shows the farm plots of the home island from the game state.
// 2026-12-23 (Claude, owner: "贴图质量和各个模型的精细度……场景……纹理"): the field is modelled now (tools/kit/farm.py). Every plot is two
// rounded furrows of dark crumbly earth whose rows run on into the neighbouring plot; every crop has four pieces of its own: seedlings,
// young, in leaf, ripe with its real fruit (carrot shoulders, strawberries, sunflower heads, golden ears, ribbed pumpkins). Watered
// earth is darker and has a soft sheen. All plots share the pieces and three materials of World/KitMesh.
using System.Collections.Generic;
using Lingmu.Rules;
using Lingmu.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.Game
{
    public class FarmField : MonoBehaviour
    {
        class PlotView { public MeshRenderer soil; public GameObject crop; public string shown = "?"; public Vector3 size; public float since = -1; }   // "?": nothing applied yet
        readonly Dictionary<string, PlotView> views = new Dictionary<string, PlotView>();
        Material soilWet;
        float next;
        // Where ripe crops stand (World/AmbientFx lets them twinkle).
        internal static readonly List<Vector3> RipeAt = new List<Vector3>();
        const float Pop = .42f;     // a crop that was just planted, grew or was put back springs up in this time

        void Start()
        {
            var L = FindAnyObjectByType<HomeArea>().Layout;
            soilWet = new Material(KitMesh.Soil) { name = "Watered earth", hideFlags = HideFlags.DontSave };
            soilWet.SetColor("_BaseColor", new Color(.70f, .73f, .78f).gamma);      // 建议: 72 % as bright as dry earth, a little cooler
            foreach (var r in new[] { L.FarmRect, L.ExpandRect })
                for (int y = r.y; y < r.y + r.h; y++)
                    for (int x = r.x; x < r.x + r.w; x++)
                    {
                        var root = new GameObject($"plot {x},{y}").transform; int mix = x * 7 + y * 13;
                        root.SetParent(transform); root.position = HomeIslandLayout.TileToWorld(x, y);
                        var v = new PlotView();
                        var earth = Child(root, "soil", mix % 2 * 180);             // both ways round the furrows of neighbours meet
                        v.soil = KitMesh.Dress(earth, "soil_" + mix % 3); v.soil.shadowCastingMode = ShadowCastingMode.Off;
                        v.crop = Child(root, "crop", (mix * 31 % 9 - 4) * 1.2f);
                        float size = .95f + mix * 17 % 11 * .01f; v.size = new Vector3(mix / 2 % 2 == 0 ? size : -size, size, size);   // every second one mirrored
                        views[Farm.PlotKey(x, y)] = v;
                    }
            Refresh();
        }

        static GameObject Child(Transform root, string name, float yaw)
        {
            var g = new GameObject(name); g.transform.SetParent(root, false); g.transform.localRotation = Quaternion.Euler(0, yaw, 0); return g;
        }

        void Update()
        {
            if (Time.time >= next) { next = Time.time + 0.25f; Refresh(); }
            foreach (var v in views.Values)
            {
                if (v.since < 0) continue;
                float t = Mathf.Min(1, (Time.time - v.since) / Pop); if (t >= 1) v.since = -1;
                float up = 1 + 1.9f * Mathf.Pow(t - 1, 3) + .9f * Mathf.Pow(t - 1, 2);                          // out a little past its size and back
                v.crop.transform.localScale = new Vector3(v.size.x * (1.12f - .12f * t), v.size.y * Mathf.Max(.05f, up), v.size.z * (1.12f - .12f * t));
            }
        }

        void OnDestroy() { RipeAt.Clear(); if (soilWet) Destroy(soilWet); }

        // 0 on the day of planting, 3 when ripe, the days between shared by the young and the leafy plant.
        static int Stage(FarmPlot p) => Farm.Ripe(p) ? 3 : p.days == 0 ? 0 : p.days / (float)Mathf.Max(1, GameData.Crops[p.crop].days) < .5f ? 1 : 2;

        void Refresh()
        {
            var s = GameSession.I.S;
            float gloss = GameTime.PhaseAt(s.clock) == "day" ? .30f : .06f;         // the sheen is sunlight: hardly any at dusk and by night
            if (soilWet.GetFloat("_Smoothness") != gloss) soilWet.SetFloat("_Smoothness", gloss);
            RipeAt.Clear();
            foreach (var kv in views)
            {
                var p = Farm.PlotOf(s, kv.Key); var v = kv.Value;
                if (p.tilled && p.crop != null && Farm.Ripe(p)) RipeAt.Add(v.crop.transform.position);
                v.soil.gameObject.SetActive(p.tilled);
                var earth = p.watered ? soilWet : KitMesh.Soil; if (v.soil.sharedMaterial != earth) v.soil.sharedMaterial = earth;
                string piece = p.tilled && p.crop != null ? $"crop_{p.crop}_{Stage(p)}" : null;
                if (piece == v.shown) continue;
                bool alive = v.shown != "?"; v.shown = piece; v.crop.SetActive(piece != null);
                if (piece == null) continue;
                KitMesh.Dress(v.crop, piece); v.crop.transform.localScale = v.size;
                if (alive) v.since = Time.time;
            }
        }
    }
}
