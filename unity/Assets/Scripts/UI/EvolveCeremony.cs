// 12-13 (QW, owner feedback): Show the successful transaction. The session owns the stone, save and evolve sound.
using Lingmu.Rules;
using Lingmu.World;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static Lingmu.UI.UiKit;

namespace Lingmu.UI
{
    public sealed class EvolveCeremony : MonoBehaviour, IPointerClickHandler
    {
        // 12-13 (QW, owner feedback): Let the last pulse peak under the burst and leave time for the happy take. 建议
        const float Beat = .56f, Peak = 2.5f * Beat, Duration = 3.1f;
        PetStage stage;
        Image sky, aura, flash, rays, fallback;
        EvolutionOrbit near, far;
        EvolutionMist mist, vapour;
        RectTransform display, ribbon;
        AudioSource note;
        Color tint;
        string species, grown;
        int last = -1;
        float age;
        bool revealed;
        // 12-13 (QW, owner feedback): Runs once when the ceremony closes (finished or skipped), e.g. the skill-learned card.
        System.Action done;

        // 12-13 (QW, owner feedback): Keep a single stage and a full-screen tap target. Take colours and names from the same data as the party card. 建议
        public static void Play(Transform parent, PetInstance pet, System.Action done = null)
        {
            if (pet == null || !pet.evolved || pet.form == "human") { done?.Invoke(); return; }
            var screen = UiKit.Rect("evolution", parent).Fill();
            var show = screen.gameObject.AddComponent<EvolveCeremony>();
            show.species = pet.species;
            show.done = done;
            show.grown = PetStage.KeyFor(pet.species, true, pet.form);
            var def = GameData.Species(pet.species);
            show.tint = ElementColor(def.element);
            show.sky = CloudSea(screen, Hex("6173A2"));
            var safe = UiKit.Rect("safe", screen);
            FitSafe(safe);
            show.display = UiKit.Rect("pet", safe).Middle(0, 76, 710, 710);
            show.aura = Panel(show.display, "element", show.tint, SoftBlob, false);
            show.aura.rectTransform.Fill(-120);
            show.rays = Panel(show.display, "light", Color.clear, Rays, false);
            show.rays.rectTransform.Fill(-112);
            show.mist = EvolutionMist.Add(show.display, false);
            show.far = EvolutionOrbit.Add(show.display, false, show.tint);
            show.stage = PetStage.Create(show.display);
            show.stage.Image.rectTransform.Fill();
            show.ShowPet(false);
            show.vapour = EvolutionMist.Add(show.display, true);
            show.near = EvolutionOrbit.Add(show.display, true, show.tint);
            show.flash = Panel(show.display, "burst", Color.clear, SoftBlob, false);
            // Keep the peak behind the silhouette so the eye highlights and pale fur survive the swap.
            show.flash.rectTransform.Fill(-74);
            show.flash.transform.SetSiblingIndex(show.far.transform.GetSiblingIndex());
            show.ribbon = UiKit.Rect("name", safe).Middle(0, -320, 660, 110);
            Ribbon(show.ribbon, $"进化成 {def.evolution.name}！", null, 660, true);
            show.ribbon.gameObject.SetActive(false);
            var skip = Panel(safe, "skip", Hex("392F47", .64f), Capsule, false).LowR(58, 40, 202, 64);
            Label(skip, "轻触跳过", FsSub, Ivory).rectTransform.Fill();
            // 12-13 (QW, owner feedback): Session.Evolve already plays evolve. Pitch the three short chimes locally so capture speed cannot reset the scale.
            show.note = screen.gameObject.AddComponent<AudioSource>();
            show.note.playOnAwake = false;
            show.note.clip = Resources.Load<AudioClip>("Audio/Sfx/pickup");
        }

        // 12-13 (QW, owner feedback): A partial content pack can still show the matching full-body sprite on either side of the swap. 建议
        void ShowPet(bool evolved)
        {
            if (fallback) fallback.enabled = false;
            if (stage.Show(evolved ? grown : PetStage.KeyFor(species, false, null), -22))
            {
                stage.HideFloorShadow();
                if (evolved) stage.Act("happy");
                return;
            }
            var art = Resources.Load<Sprite>("UI/Portraits/portrait_" + species + (evolved ? "_evo" : ""));
            if (!art) return;
            if (!fallback)
            {
                fallback = Panel(display, "portrait", Color.white, art, false);
                fallback.rectTransform.Fill(80);
                fallback.preserveAspect = true;
                fallback.transform.SetSiblingIndex(stage.transform.GetSiblingIndex());
            }
            fallback.sprite = art;
            fallback.enabled = true;
        }

        // 12-13 (QW, owner feedback): Tint only the stage alpha silhouette. Pulse with scaled time, even during slow screenshot capture. 建议
        void Update()
        {
            age += Time.deltaTime;
            if (age >= Duration) { Finish(); return; }
            int beat = Mathf.FloorToInt(age / Beat);
            if (beat < 3 && beat > last)
            {
                last = beat;
                note.pitch = Mathf.Pow(2f, beat * 3f / 12f);
                note.volume = .55f * Prefs.Sfx;
                if (note.clip) note.Play();
            }
            float t = age - Peak;
            if (!revealed && t >= 0)
            {
                revealed = true;
                ShowPet(true);
                ribbon.gameObject.SetActive(true);
            }
            float pulse = revealed ? 0 : Mathf.Pow(Mathf.Sin(Mathf.PI * age / Beat), 2);
            float burst = Mathf.SmoothStep(1, 0, Mathf.Abs(t) / (t < 0 ? .21f : .38f));
            float settle = Mathf.SmoothStep(0, 1, t / .33f);
            float release = Mathf.SmoothStep(0, 1, t / .52f);
            // The breeze continues under the paws while the companion rises through the reveal.
            float ground = stage.Image.enabled ? stage.PawY + 68 : -194;
            var light = Vector2.up * (stage.Image.enabled ? stage.HeartY : 0);
            aura.rectTransform.anchoredPosition = light * .54f;
            flash.rectTransform.anchoredPosition = light;
            rays.rectTransform.anchoredPosition = light;
            mist.Pose(age, release, ground);
            vapour.Pose(age, release, ground);
            far.Pose(age, release);
            near.Pose(age, release);
            sky.color = Color.Lerp(new Color(.36f, .41f, .63f), new Color(.85f, .91f, 1), release);
            Color shade = Color.Lerp(Color.white, tint, .24f * pulse * (1 - burst));
            shade.a = 1;
            stage.Tint(shade);
            if (fallback) fallback.color = shade;
            var halo = Color.Lerp(tint, Milk, .22f + .54f * Mathf.Max(pulse, burst));
            halo.a = .77f - .24f * release;
            aura.color = halo;
            flash.color = new Color(1, .98f, .86f, .48f * burst);
            rays.color = new Color(1, .91f, .68f, .12f + .38f * burst);
            // Land on the same height and scale on both sides of the model swap.
            display.anchoredPosition = Vector2.up * (76 + 19 * pulse * (1 - burst) + 38 * Mathf.Sin(release * Mathf.PI));
            display.localScale = Vector3.one * (revealed ? .92f + .13f * settle : .89f + .09f * pulse - .06f * burst);
            ribbon.localScale = Vector3.one * (.86f + .14f * settle);
        }

        public void OnPointerClick(PointerEventData eventData) => Finish();

        // Hand off in the same frame. Waiting for OnDestroy briefly exposes the party menu.
        void Finish()
        {
            if (!gameObject.activeSelf) return;
            var showResult = done;
            done = null;
            gameObject.SetActive(false);
            Destroy(gameObject);
            showResult?.Invoke();
        }
    }

    // The render target ends at the paws. Project the wider wake into the same 9-degree view,
    // splitting its depth around the pet so the back curls disappear behind the model.
    sealed class EvolutionMist : RawImage
    {
        bool front;
        float time, open, floor;

        internal static EvolutionMist Add(RectTransform display, bool front)
        {
            var layer = UiKit.Rect(front ? "near mist" : "dawn mist", display).Fill(-320);
            var fx = layer.gameObject.AddComponent<EvolutionMist>();
            fx.front = front;
            fx.texture = Resources.Load<Texture2D>("Vfx/DawnVeil");
            fx.raycastTarget = false;
            return fx;
        }

        internal void Pose(float age, float release, float ground)
        {
            time = age; open = release; floor = ground;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (!texture) return;
            bool lite = DeviceTier.ReduceParticles;
            int steps = lite ? 12 : 22, count = lite ? 3 : 4;
            float gather = Mathf.SmoothStep(0, 1, time / 1.4f);
            for (int i = 0; i < count; ++i)
            {
                float seed = i * (2 * Mathf.PI / count);
                float phase = seed + time * (.84f + .08f * i) + .9f * gather + .58f * open;
                // Alternate curls peel away from the base and lift on the reveal. The other
                // streams stay under the feet as the name ribbon appears.
                bool lift = (i & 1) != 0;
                float t = lift ? Mathf.Clamp01((time - 1.31f - .05f * i) / .94f) : 0;
                if (t >= 1) continue;
                float spread = 1 - (1 - t) * (1 - t);
                float radius = (lift ? 364 : 295) - 82 * gather + 86 * open + 184 * spread;
                float arc = (lite ? 3.13f : 2.56f) - 1.56f * spread;
                for (int j = 0; j <= steps; ++j)
                {
                    float u = j / (float)steps;
                    float a = phase - u * arc;
                    float x = Mathf.Cos(a), z = Mathf.Sin(a);
                    float depth = Mathf.SmoothStep(0, 1, .5f + (front ? z : -z) * 4);
                    float crest = Mathf.Sin(seed + time * 5 - 7 * u);
                    float r = radius + 28 * crest + 31 * u;
                    float height = floor + 23 * crest + (lift ? 26 : -10)
                        + (307 - 112 * u) * spread - 103 * t * t;
                    float scale = 1 / (1 - z * r / 1826);
                    var centre = new Vector2(x * r, height - .1564f * r * z) * scale;
                    float billow = scale * (lift ? 94 : 122) * (1 - .58f * t) * (1 + .16f * crest);
                    var edge = new Vector2(.39f * x, 1 - .18f * z) * billow;
                    var ink = Color.Lerp(new Color(.78f, .85f, 1), Color.white, .55f + .45f * crest);
                    ink.a = depth * (front ? .51f : .90f) * (1 - t * t)
                        * Mathf.SmoothStep(0, 1, 9 * Mathf.Min(u, 1 - u));
                    // Steam may clear the paws, but not the gaze of the smallest model.
                    if (front && lift)
                        ink.a *= 1 - spread * Mathf.SmoothStep(1, 0, (Mathf.Abs(centre.x) - 118) / 155);
                    int v = mesh.currentVertCount;
                    mesh.AddVert(centre - edge, ink, new Vector2(u, .26f));
                    mesh.AddVert(centre + edge, ink, new Vector2(u, .72f));
                    if (j == 0) continue;
                    mesh.AddTriangle(v - 2, v - 1, v); mesh.AddTriangle(v, v - 1, v + 1);
                }
            }
        }
    }

    // Two halves of the same orbit pass behind and in front of the live 3D pet.
    sealed class EvolutionOrbit : RawImage
    {
        bool front;
        float time, opening;

        internal static EvolutionOrbit Add(RectTransform display, bool front, Color element)
        {
            var layer = UiKit.Rect(front ? "near arc" : "far arc", display).Fill(-320);
            var fx = layer.gameObject.AddComponent<EvolutionOrbit>();
            fx.raycastTarget = false;
            fx.front = front;
            fx.color = element;
            fx.texture = Resources.Load<Texture2D>("Vfx/DawnTrail");
            return fx;
        }

        internal void Pose(float age, float release)
        {
            time = age; opening = release;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (!texture) return;
            var gold = new Color(1, .85f, .46f);
            var pearl = new Color(1, .99f, .86f);
            // Isolated glint above the long stroke. Both use the same painted texture.
            // Stop above the next stroke at row 496 of DawnTrail, including mipmap padding.
            var star = new UnityEngine.Rect(.329f, .517f, .017f, .0255f);
            void Stamp(UnityEngine.Rect uv, Vector2 centre, float radius, Color ink)
            {
                int v = mesh.currentVertCount;
                mesh.AddVert(centre + new Vector2(-radius, -radius), ink, uv.min);
                mesh.AddVert(centre + new Vector2(-radius, radius), ink, new Vector2(uv.xMin, uv.yMax));
                mesh.AddVert(centre + new Vector2(radius, radius), ink, uv.max);
                mesh.AddVert(centre + new Vector2(radius, -radius), ink, new Vector2(uv.xMax, uv.yMin));
                mesh.AddTriangle(v, v + 1, v + 2); mesh.AddTriangle(v, v + 2, v + 3);
            }
            bool lite = DeviceTier.ReduceParticles;
            float gather = Mathf.SmoothStep(0, 1, time / 1.4f);
            float radius = 438 - gather * 168 + opening * 291;
            float phase = 2.8f * time + 2.6f * gather;
            int steps = lite ? 18 : 36;
            for (int strand = 0; strand < 2 && opening < 1; ++strand)
            {
                for (int j = 0; j <= steps; ++j)
                {
                    float u = j / (float)steps;
                    float a = phase + strand * Mathf.PI - 2.84f * u;
                    float z = Mathf.Sin(a), x = Mathf.Cos(a);
                    float r = radius * (.98f + .08f * u);
                    // The leading edge lifts first. Pass lower on the near side, clear of the muzzle.
                    float rise = -179 + 126 * gather + 66 * opening - 49 * u * (1 - opening);
                    float curl = 22 * Mathf.Sin(2 * a + 1.9f * time) * (1 - u);
                    var pos = new Vector2(r * x, rise + r * (.18f * x - .35f * z) + curl - 24 * Mathf.Max(0, z));
                    float vis = Mathf.SmoothStep(0, 1, .5f + (front ? z : -z) * 6);
                    var ink = Color.Lerp(Color.white, strand == 0 ? gold : color, .12f + .52f * u);
                    ink.a = vis * (1 - opening) * (1 - u * u);
                    int v = mesh.currentVertCount;
                    // Project the width across the orbit. Use the full stroke from its bright tip to its dry tail.
                    var edge = new Vector2(x, .18f * x - z) * (42 - 18 * u);
                    mesh.AddVert(pos + edge, ink, new Vector2(1 - u, .59f));
                    mesh.AddVert(pos - edge, ink, new Vector2(1 - u, .41f));
                    if (j == 0) continue;
                    mesh.AddTriangle(v - 2, v, v - 1); mesh.AddTriangle(v, v + 1, v - 1);
                }
            }
            if (front) return;
            int count = lite ? 12 : 23;
            for (int i = 0; i < count; ++i)
            {
                // Separate the spiral by age, then let the motes disperse after the reveal.
                float drift = Mathf.Sin(i * 7.51f);
                float t = Mathf.Repeat(.414f * i + (.51f + .14f * drift) * time, 1);
                float a = i * 2.4f + (.31f + .22f * drift) * time + .23f * Mathf.Sin(t * Mathf.PI);
                float r = 310 + 136 * t + 49 * drift - 88 * gather + (104 + (i % 4) * 34) * opening;
                var p = new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r * .68f + 132 * t - 61);
                var ink = i % 3 == 0 ? gold : pearl;
                ink.a = Mathf.Sin(Mathf.PI * t) * (1 - Mathf.SmoothStep(0, 1, (time - 2.2f) / .78f));
                float size = (14 + (i % 4) * 4 + 17 * opening * (1 - opening)) * ink.a;
                if (size > 3) Stamp(star, p, size * .9f, ink);
            }
        }
    }
}
