// Pets (and the hero) blink: every 2–6 s, now and then twice in a row, the model's material is swapped for a copy whose
// texture has the eyes closed (tools/eyes/make_blink.py → ModelLibrary.Entry.eyesClosed) for about a tenth of a second.
// Hold = true keeps the eyes shut (asleep, fainted). Added by ModelLibrary.Place after the toon materials are on.
using System.Collections.Generic;
using UnityEngine;

namespace Lingmu.World
{
    public class Blink : MonoBehaviour
    {
        public bool Hold;                       // eyes stay closed while set
        Renderer[] rs; Material[][] open, shut;
        float next, started = -1, until = -1;
        bool isShut, twice;
        // The character shader draws a travelling lid. Keep atlas swaps for held poses,
        // portrait fallback, and pets, which do not use this channel.
        internal float Curtain => Hold ? 1 : Mathf.SmoothStep(0, 1, (Time.time - started) / .08f)
            * Mathf.SmoothStep(1, 0, (Time.time - until) / .10f);

        internal void DeferUntil(float time) => next = Mathf.Max(next, time);

        internal bool Closed => isShut;
        static readonly Dictionary<(Material, Texture), Material> closedOf = new Dictionary<(Material, Texture), Material>();
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap");

        public static Blink Add(GameObject model, Texture eyesClosed)
        {
            if (!model || !eyesClosed) return null;
            var b = model.AddComponent<Blink>();
            // 12-12 (QR, review round 9): Standalone pets have no actor to bind idle motion. Exclude all parented rigs, including GaleArena.
            if (!model.transform.parent && model.name.StartsWith("pet_", System.StringComparison.Ordinal))
                PetLife.Add(model, model.name.Substring("pet_".Length), null);
            var list = new List<Renderer>();
            // P13c: the far LOD has its own baked atlas; the closed-eye texture would scramble it, and blinks don't read that far.
            foreach (var r in model.GetComponentsInChildren<Renderer>(true)) if (!(r is ParticleSystemRenderer) && r.name != "far") list.Add(r);
            b.rs = list.ToArray();
            b.open = new Material[b.rs.Length][]; b.shut = new Material[b.rs.Length][];
            for (int i = 0; i < b.rs.Length; i++)
            {
                var mats = b.rs[i].sharedMaterials; b.open[i] = mats; b.shut[i] = new Material[mats.Length];
                for (int j = 0; j < mats.Length; j++)
                {
                    var m = mats[j];
                    if (!m || !m.HasProperty(BaseMap)) { b.shut[i][j] = m; continue; }
                    if (!closedOf.TryGetValue((m, eyesClosed), out var c))
                    {
                        c = new Material(m) { name = m.name + " (eyes closed)" };
                        c.SetTexture(BaseMap, eyesClosed);
                        closedOf[(m, eyesClosed)] = c;
                    }
                    b.shut[i][j] = c;
                }
            }
            return b;
        }

        void OnEnable() { next = Time.time + Random.Range(0.6f, 3.5f); }   // pets placed together don't blink in step

        void Update()
        {
            if (rs == null) return;
            float t = Time.time;
            if (!Hold && t >= next)
            {
                started = t;
                until = t + Random.Range(0.09f, 0.13f);
                twice = !twice && Random.value < 0.2f;
                next = until + (twice ? Random.Range(0.1f, 0.16f) : Random.Range(2f, 6f));
            }
            bool s = Hold || t < until;
            if (s != isShut) Set(s);
        }

        // One eyelid beat at a phrase break. Keep held poses and avoid a random second blink.
        internal void CloseForBeat(float seconds)
        {
            if (Hold || !isActiveAndEnabled || rs == null) return;
            if (!isShut) started = Time.time;
            until = Mathf.Max(until, Time.time + seconds);
            twice = false;
            next = Mathf.Max(next, until + 1f);
            if (!isShut) Set(true);
        }

        // Only finish a spontaneous blink. A held expression still belongs to the actor.
        internal void ForPortrait()
        {
            if (Hold) return;
            until = -1;
            if (isShut) Set(false);
            // The shutter can fire between Update and rendering, during either part of a blink.
            var actor = GetComponentInChildren<CharacterLife>();
            if (actor) actor.OpenForPortrait();
        }

        void OnDisable() { until = -1; if (isShut) Set(false); }

        void Set(bool s)
        {
            isShut = s;
            for (int i = 0; i < rs.Length; i++) if (rs[i]) rs[i].sharedMaterials = s ? shut[i] : open[i];
        }
    }
}
