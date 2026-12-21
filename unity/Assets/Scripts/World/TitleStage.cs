// The title page's backdrop: the real home island (LingmuScenes.BuildTitle builds it with HomeIslandBuilder.BuildWorld).
// The camera drifts slowly to and fro in front of the cottage after a gentle push-in; the hero and the starter fox wait at
// the door; trees sway and clouds pass as in the game. Owner 11-22: "主界面背景不好看 … 总体给我的感觉就是太厚重了".
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Lingmu.World
{
    public class TitleStage : MonoBehaviour
    {
        public Vector3 focus;                       // the cottage
        public Vector3 heroAt;                      // in front of its door
        public float distance = 13.5f, height = 5.8f, lookUp = 2.9f;
        public float yaw = 14f, swing = 12f, period = 80f;    // degrees round the cottage; to and fro over `period` seconds
        Camera cam;
        float t0;

        // the sky drifts (Backdrop turns it): turn a copy, never the saved material (GameSession does the same in the game)
        // 12-13 (QW, owner feedback): Only the title's private sky needs to meet the fogged edge of the cloud sea. 建议
        void Awake()
        {
            // A full-bleed painted title needs neither an animated island nor its camera effects.
            if (Resources.Load<Sprite>("UI/Title/Voyage") && Camera.main)
            {
                cam = Camera.main;
                cam.cullingMask = 0;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color32(226, 241, 239, 255);
                if (cam.TryGetComponent<UniversalAdditionalCameraData>(out var data)) data.renderPostProcessing = false;
                enabled = false;
                return;
            }
            if (!RenderSettings.skybox) return;
            var sky = new Material(RenderSettings.skybox);
            if (RenderSettings.fog && sky.HasProperty("_FogHorizon")) sky.SetFloat("_FogHorizon", 1);
            RenderSettings.skybox = sky;
        }

        void Start()
        {
            cam = Camera.main;
            Foliage.ApplyScene();
            if (ModelLibrary.Get)
            {
                // 11-27: a step up the path and to the right of the door, so the start button no longer hides them
                var at = heroAt + new Vector3(1.25f, 0, 1.05f);
                ModelLibrary.Place("hero", transform, at, 1.35f, true, 20);   // 20 + the library's 180 turn = the old 200
                ModelLibrary.Place("pet_fox", transform, at + new Vector3(0.95f, 0, -0.25f), 0.65f, true, 170);
            }
            // gentle distant bokeh so the foreground cottage, hero and fox stand crisp against soft background trees & sky
            var vol = FindAnyObjectByType<Volume>();
            if (vol && vol.sharedProfile)
            {
                var p = Instantiate(vol.sharedProfile);
                if (!p.TryGet<DepthOfField>(out var dof)) dof = p.Add<DepthOfField>(true);
                dof.mode.Override(DepthOfFieldMode.Gaussian);
                dof.gaussianStart.Override(28f); dof.gaussianEnd.Override(92f); dof.gaussianMaxRadius.Override(0.6f);
                vol.profile = p;
            }
            t0 = Time.time;
            Place(0);
        }

        void Update() => Place(Time.time - t0);

        void Place(float t)
        {
            if (!cam) return;
            float a = (yaw + Mathf.Sin(t * Mathf.PI * 2 / period) * swing) * Mathf.Deg2Rad;
            float k = 1 - Mathf.Exp(-t * 0.35f);                      // push-in over the first few seconds
            float d = distance * Mathf.Lerp(1.3f, 1f, k), h = height * Mathf.Lerp(1.25f, 1f, k);
            cam.transform.position = focus + new Vector3(Mathf.Sin(a) * d, h, -Mathf.Cos(a) * d);
            cam.transform.LookAt(focus + Vector3.up * lookUp);
        }
    }
}
