// 2026-12-25 (Claude, owner: "手机上可能会卡"): a phone need not draw every bevel of a shop twenty metres away. The heavy pieces of the prop kit have a light twin
// (Resources/Kit/<piece>_far, made by tools/kit/far.py and trees.py --far; never more than 1.5 cm off). Beyond a dozen metres from the lens the twin is shown.
// Only the mesh is swapped: object, renderer, material and shadow stay the same, so nothing else has to know. 建议
using System.Collections.Generic;
using UnityEngine;

namespace Lingmu.World
{
    internal sealed class KitDetail : MonoBehaviour
    {
        const float Near = 11.5f, Far = 13f;                         // metres at the usual 50° lens; a longer lens counts as nearer
        static readonly List<KitTwin> all = new(); static KitDetail runner;
        int next; Vector3 seenFrom; Camera lens;
        internal static bool Off;                                    // for pictures and measurements side by side

        internal static void Add(KitTwin twin)
        {
            all.Add(twin); if (runner) return;
            runner = new GameObject("kit detail") { hideFlags = HideFlags.DontSave }.AddComponent<KitDetail>(); DontDestroyOnLoad(runner.gameObject);
        }
        internal static void Remove(KitTwin twin) { int i = all.IndexOf(twin); if (i < 0) return; all[i] = all[^1]; all.RemoveAt(all.Count - 1); }

        void LateUpdate()
        {
            if (!lens || !lens.isActiveAndEnabled) lens = Camera.main; if (!lens || all.Count == 0) return;
            var eye = lens.transform.position; float zoom = lens.orthographic ? 1 : Mathf.Tan(lens.fieldOfView * .5f * Mathf.Deg2Rad) / .4663f;
            // a cut to another place is settled at once, a walk is followed a few pieces a frame
            int todo = (eye - seenFrom).sqrMagnitude > 4 ? all.Count : Mathf.Min(all.Count, 12 + all.Count / 12); seenFrom = eye;
            for (int i = 0; i < todo; i++) { next = (next + 1) % all.Count; all[next].Look(eye, zoom); }
        }

        // The piece itself knows both meshes. It is added by KitMesh.Dress.
        internal sealed class KitTwin : MonoBehaviour
        {
            internal MeshFilter filter; internal Renderer view; internal Mesh near, far; bool light;
            void OnEnable() => Add(this);
            void OnDisable() => Remove(this);
            internal void Set(MeshFilter filter, Renderer view, Mesh near, Mesh far) { this.filter = filter; this.view = view; this.near = near; this.far = far; light = false; enabled = near && far; }
            internal void Look(Vector3 eye, float zoom)
            {
                if (!filter || !view) return; var now = filter.sharedMesh; if (now != near && now != far) return;          // dressed as something else meanwhile
                float d = Off ? 0 : Mathf.Sqrt(view.bounds.SqrDistance(eye)) * zoom; bool want = d > (light ? Near : Far); if (want == light && (now == far) == light) return;
                light = want; filter.sharedMesh = want ? far : near;
            }
        }
    }
}
