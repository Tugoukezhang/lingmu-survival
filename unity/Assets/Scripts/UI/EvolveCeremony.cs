// 12-13 (QW, owner feedback): Show the successful transaction. The session owns the stone, save and evolve sound.
using Lingmu.Rules;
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
        Image aura, flash, rays, fallback;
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
            screen.gameObject.AddComponent<Image>().color = Scrim;
            var show = screen.gameObject.AddComponent<EvolveCeremony>();
            show.species = pet.species;
            show.done = done;
            show.grown = PetStage.KeyFor(pet.species, true, pet.form);
            var def = GameData.Species(pet.species);
            show.tint = ElementColor(def.element);
            var safe = UiKit.Rect("safe", screen);
            FitSafe(safe);
            show.display = UiKit.Rect("pet", safe).Middle(0, 72, 680, 680);
            show.aura = Panel(show.display, "element", show.tint, SoftBlob, false);
            show.aura.rectTransform.Fill(-120);
            show.rays = Panel(show.display, "light", Color.clear, Rays, false);
            show.rays.rectTransform.Fill(-112);
            show.stage = PetStage.Create(show.display);
            show.stage.Image.rectTransform.Fill();
            show.ShowPet(false);
            show.flash = Panel(show.display, "burst", Color.clear, SoftBlob, false);
            show.flash.rectTransform.Fill(-180);
            show.ribbon = UiKit.Rect("name", safe).Middle(0, -320, 660, 110);
            Ribbon(show.ribbon, $"进化成 {def.evolution.name}！", null, 660, true);
            show.ribbon.gameObject.SetActive(false);
            Label(safe, "轻触跳过", FsSub, Milk).Middle(0, -434, 440, 64);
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
            if (age >= Duration) { Destroy(gameObject); return; }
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
            Color shade = Color.Lerp(Color.white, tint * .32f, pulse);
            shade.a = 1;
            stage.Tint(shade);
            if (fallback) fallback.color = shade;
            aura.color = Color.Lerp(tint, Milk, .22f + .54f * pulse);
            flash.color = new Color(1, .98f, .86f, burst);
            rays.color = new Color(1, .91f, .68f, .14f + .5f * burst);
            display.localScale = Vector3.one * (revealed ? .92f + .13f * settle : .89f + .09f * pulse);
            ribbon.localScale = Vector3.one * (.86f + .14f * settle);
        }

        // 12-13 (QW, owner feedback): The stage owns its camera and render texture. Destroying the parent also stops the private chimes.
        public void OnPointerClick(PointerEventData eventData) => Destroy(gameObject);

        void OnDestroy() { var d = done; done = null; d?.Invoke(); }
    }
}
