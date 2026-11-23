// Little puffs of dust at the hero's feet while running (docs/22: Animal Crossing's running kicks up soft dust): one
// world-space particle system under the hero that emits by distance travelled, soft beige, short-lived, growing as it
// fades. PlayerMover turns it on only when the stick is pushed far (running), so walking stays quiet.
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    public class FootDust : MonoBehaviour
    {
        ParticleSystem ps;

        public static FootDust Add(Transform hero)
        {
            var go = new GameObject("foot dust");
            go.transform.SetParent(hero, false);
            go.transform.localPosition = new Vector3(0, 0.04f, -0.05f);
            var d = go.AddComponent<FootDust>();
            var ps = d.ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = Resources.Load<Material>("Materials/FxAlpha"); r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            var m = ps.main;
            m.loop = true; m.simulationSpace = ParticleSystemSimulationSpace.World; m.playOnAwake = true; m.maxParticles = 40;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.7f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.45f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.1f, 0.2f);
            m.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            m.startColor = new ParticleSystem.MinMaxGradient(new Color(0.86f, 0.78f, 0.62f, 0.5f), new Color(0.95f, 0.9f, 0.78f, 0.35f));
            m.gravityModifier = -0.05f;   // drifts up a touch
            var em = ps.emission; em.rateOverTime = 0; em.rateOverDistance = 0;
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Hemisphere; sh.radius = 0.08f; go.transform.localRotation = Quaternion.Euler(-90, 0, 0);
            var size = ps.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 0.6f, 1, 1.5f));
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient(); g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(0.9f, 0), new GradientAlphaKey(0, 1) });
            col.color = g;
            ps.Play();
            return d;
        }

        // on: running (puffs every ~0.35 m); off: no new puffs, the ones in the air finish
        public void Set(bool on) { if (!ps) return; var em = ps.emission; em.rateOverDistance = on ? 2.8f : 0; }
    }
}
