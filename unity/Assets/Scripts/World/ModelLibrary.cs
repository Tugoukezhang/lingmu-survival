// The models a scene can create while playing (expedition islands are made from a seed, so their trees, chests and
// wild pets are placed at runtime). Filled by the editor (LingmuScenes.UpdateLibrary) from Assets/Art; lives in
// Resources so it is in every build. Place() puts a model on the ground at a given size, like the scene builders do.
using System.Collections.Generic;
using UnityEngine;

namespace Lingmu.World
{
    [CreateAssetMenu(menuName = "Lingmu/Model Library")]
    public class ModelLibrary : ScriptableObject
    {
        [System.Serializable] public class Entry { public string key; public GameObject model; public RuntimeAnimatorController animator; public float yaw; public Texture2D eyesClosed; public Mesh lod1; public Material lod1Material; }   // yaw: turn so the model faces +Z; eyesClosed: texture for blinking
        public List<Entry> entries = new List<Entry>();

        static ModelLibrary lib;
        public static ModelLibrary Get => lib ? lib : lib = Resources.Load<ModelLibrary>("ModelLibrary");

        public Entry Find(string key) => entries.Find(e => e.key == key);
        public static bool HasModel(string key) => Get && Get.Find(key)?.model;

        // a model standing on the ground at `at`, its height (or width) `size` metres, turned by `yaw` on top of its import turn
        public static GameObject Place(string key, Transform parent, Vector3 at, float size, bool fitHeight, float yaw) =>
            Place(key, parent, at, size, fitHeight, yaw, blink: true);

        // 12-22 (Claude): a pet is sized by its body, `body` metres for one unit of its model (PetClips.Body). Fitted by their
        // bounds the grown forms, with their manes and crests, came out no bigger than the young, and no paw kept its pace.
        public static GameObject PlacePet(string key, Transform parent, Vector3 at, float body, float yaw) =>
            Place(key, parent, at, body, true, yaw, blink: true, fit: false);

        internal static GameObject Place(string key, Transform parent, Vector3 at, float size, bool fitHeight, float yaw, bool blink, bool fit = true)
        {
            var e = Get ? Get.Find(key) : null;
            if (e == null || !e.model) { var miss = new GameObject("missing " + key); miss.transform.SetParent(parent, false); miss.transform.position = at; return miss; }
            var g = Instantiate(e.model, parent);
            g.name = key;
            g.transform.rotation = Quaternion.Euler(0, yaw + e.yaw, 0) * e.model.transform.rotation;
            var b = Bounds(g);
            float now = !fit ? 1 : fitHeight ? b.size.y : Mathf.Max(b.size.x, b.size.z);
            g.transform.localScale = e.model.transform.localScale * (size / Mathf.Max(now, 1e-4f));
            b = Bounds(g);
            float sink = key == "tree" ? -0.052f * size : 0f;   // sink the round tree's Tripo root disc just below the turf
            bool character = key.StartsWith("pet_") || key.StartsWith("npc_") || key is "boss_guardian" or "hero" or "player";
            float bottom = e.animator && character ? Lowest(g, b.min.y) : b.min.y;
            g.transform.position += new Vector3(at.x - b.center.x, at.y - bottom + sink, at.z - b.center.z);
            if (e.animator) { var an = g.GetComponentInChildren<Animator>(); if (an) { an.runtimeAnimatorController = e.animator; an.applyRootMotion = false; } }
            if (e.lod1) AddFarMesh(g, e.lod1, e.lod1Material);   // before the toon materials, so the far mesh gets the same copies
            Foliage.Apply(g, Foliage.KindOf(key));   // trees and bushes sway in the wind
            if (key.StartsWith("pet_") && e.animator) SpringBones.Add(g);   // ears, tails and fur swing after the body (Tripo rigs)
            if (character) Toon.Apply(g, key);
            if (character) Fur.Apply(g, key);   // 12-06: fur shells on the furry pets and the boss, before blinking copies the materials
            if (blink && e.eyesClosed) Blink.Add(g, e.eyesClosed);   // after the toon materials: blinking swaps copies of them
            // 12-12 (QT, precision round): Houses placed from the library need the same fitted foot as the baked street houses.
            if (key.StartsWith("bld_")) OutdoorFixture.Attach(g, OutdoorFixture.Surface.Windows);
            if (key == "campfire") CampKit.Put(g.transform, "hearth_0", size * 1.09f);      // 12-23: stones, logs and coals of the prop kit
            if (e.animator && character) { ContactShadow.Add(g); GroundContact.Add(g); }   // soft darkening where it stands, feet on the real ground
            else if (!e.animator && key != "airship" && !key.StartsWith("tool_") && at.y > -0.2f) ContactShadow.AddStatic(g, key == "tree" || key == "pine" ? 0.36f : 0.85f);
            return g;
        }

        // P13c 建议：宠物在屏幕上不到 7% 高时换 2,400 面的远景网格（42° 视角下约 18 米外，手机上约 50–60 像素高）。
        public const float FarSwitch = .07f;

        // The LOD1 mesh (SceneKit.Lod1) carries LOD0's bind poses and bone indices, so it rides the same bones and clips.
        static void AddFarMesh(GameObject g, Mesh far, Material paint)
        {
            var near = g.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (!near || !near.sharedMesh || near.sharedMesh.bindposes.Length != far.bindposes.Length) return;
            var go = new GameObject("far");
            go.transform.SetParent(near.transform.parent, false);
            go.transform.SetLocalPositionAndRotation(near.transform.localPosition, near.transform.localRotation);
            go.transform.localScale = near.transform.localScale;
            var r = go.AddComponent<SkinnedMeshRenderer>();
            r.sharedMesh = far; r.bones = near.bones; r.rootBone = near.rootBone; r.sharedMaterials = paint ? new[] { paint } : near.sharedMaterials;
            r.localBounds = near.localBounds; r.updateWhenOffscreen = false; r.quality = SkinQuality.Bone2;
            r.shadowCastingMode = near.shadowCastingMode; r.receiveShadows = near.receiveShadows;
            var lod = g.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(FarSwitch, new Renderer[] { near }), new LOD(0, new Renderer[] { r }) });
            lod.RecalculateBounds();
        }

        // 12-07 (GPT review "the hero floats ~10 cm above his shadow"; the feet test measured 0.107 m): a skinned model's
        // renderer bounds reach below its soles, so a character stood on them hung in the air. Characters stand on their
        // lowest skinned vertex in the pose they are made in instead (a bake with scale is in the renderer's own space).
        static float Lowest(GameObject g, float fallback)
        {
            float low = float.MaxValue; var baked = new Mesh();
            foreach (var s in g.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!s.sharedMesh || s.name == "far") continue;
                s.BakeMesh(baked, true);
                var m = s.transform.localToWorldMatrix;
                foreach (var v in baked.vertices) low = Mathf.Min(low, m.MultiplyPoint3x4(v).y);
            }
            if (Application.isPlaying) Destroy(baked); else DestroyImmediate(baked);
            return low < float.MaxValue ? low : fallback;
        }

        // renderer bounds (cheap; good enough for fitting at runtime)
        public static Bounds Bounds(GameObject g)
        {
            bool any = false; var bb = new Bounds(g.transform.position, Vector3.zero);
            foreach (var r in g.GetComponentsInChildren<Renderer>())
            {
                if (r is SkinnedMeshRenderer s) s.updateWhenOffscreen = true;
                if (!any) { bb = r.bounds; any = true; } else bb.Encapsulate(r.bounds);
            }
            return bb;
        }
    }
}
