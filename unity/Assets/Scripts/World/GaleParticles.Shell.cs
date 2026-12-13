// 12-13 (QX, battle 2.0): Segment geometry, the replay clock and the title all live with the encounter.
using Lingmu.UI;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Pet = Lingmu.World.GaleArena.PetView;

namespace Lingmu.World
{
    internal sealed partial class GaleFx
    {
        // 12-13 (QX, battle 2.0): The beat is scaled game time before the local motion multiplier. Never edit global timeScale. 建议
        const float BreakTime = .35f;
        float breakAt = -1, comboHeat;
        float ReplaySpeed => battle ? battle.Speed : 1;
        Image warmth;
        // 12-13 (QX, battle 2.0): One faded group for all three warmed SDF layers, with a separate first-visible beat. 建议
        CanvasGroup title;
        float stampAt = -1;
        // 12-13 (QX review): The HUD hides world bubbles that would sit on the stamp while it is up.
        internal bool Stamping => stampAt >= 0;
        static readonly int PlateData = Shader.PropertyToID("_PlateData");
        readonly MaterialPropertyBlock veilBlock = new MaterialPropertyBlock();

        // 12-13 (QX, battle 2.0): One reusable hemisphere. The shader reads the unit position directly and fills only the visible surface. 建议
        Mesh MakeDome()
        {
            int sides = Detail == 0 ? 24 : 36, rows = Detail == 0 ? 6 : 9;
            var vertices = new Vector3[(rows + 1) * sides];
            var indices = new int[rows * sides * 6];
            int write = 0;
            for (int j = 0; j <= rows; j++)
            {
                float latitude = j * (.5f * Mathf.PI / rows);
                float radius = Mathf.Sin(latitude);
                for (int i = 0; i < sides; i++)
                {
                    int v = j * sides + i, next = j * sides + (i + 1) % sides;
                    float angle = Tau * i / sides;
                    vertices[v] = new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, Mathf.Cos(latitude));
                    if (j == rows) continue;
                    indices[write++] = v; indices[write++] = v + sides; indices[write++] = next + sides;
                    indices[write++] = v; indices[write++] = next + sides; indices[write++] = next;
                }
            }
            var mesh = new Mesh { name = "gale shell", vertices = vertices, triangles = indices };
            mesh.UploadMeshData(true);
            return mesh;
        }

        // 12-13 (QX, battle 2.0): Parenting the veil to its owner makes fleeing, capture and hide/show atomic.
        void PrepareShell(Pet pet)
        {
            var node = PropFx.Child(pet.holder, "fog shell", default);
            node.gameObject.AddComponent<MeshFilter>().sharedMesh = dome;
            var shell = node.gameObject.AddComponent<MeshRenderer>();
            shell.sharedMaterial = shellInk;
            shell.shadowCastingMode = ShadowCastingMode.Off;
            shell.receiveShadows = false;
            shell.sortingOrder = 4;
            pet.tail.shell = shell;
        }

        // 12-13 (QX, battle 2.0): Track the separated visual pose, including hops, squash and the frozen pair. 建议
        static Vector3 ShellCentre(Pet pet) => pet.jelly.position + Up * (.51f * pet.DisplayHeight * pet.holder.localScale.y);
        void DrawShell(Pet pet, Camera cam)
        {
            var state = pet.tail;
            if (!state.shell || state.left <= 0) return;
            var at = ShellCentre(pet);
            var shell = state.shell.transform;
            shell.SetPositionAndRotation(at, Quaternion.LookRotation(cam.transform.position - at, Up));
            float age = Mathf.Max(0, clock - state.cracked);
            float ripple = reduced ? 0 : .042f * Mathf.Clamp01(1 - age * 5) + .008f * Mathf.Sin(clock * 2);
            // 12-13 (QX, battle 2.0): Centre the clear window on the projected head joint, accounting for the head's depth and pose. 建议
            shell.localScale = Vector3.one * (pet.DisplayHeight * (.68f + ripple));
            var head = HeadPoint(pet);
            var local = shell.InverseTransformPoint(head);
            var eye = cam.transform;
            float depth = Vector3.Dot(head - eye.position, eye.forward);
            float ratio = Vector3.Dot(at - eye.position, eye.forward) / Mathf.Max(.01f, depth);
            var face = Vector2.ClampMagnitude(new Vector2(local.x, local.y) * ratio, .56f);
            veilBlock.SetVector(PlateData, new Vector4(state.previousPlates, face.x, face.y, reduced ? 0 : 1));
            veilBlock.SetVector(ShellData, new Vector4(state.left, state.total, age, reduced ? 0 : clock));
            state.shell.SetPropertyBlock(veilBlock);
        }

        // 12-13 (QX, battle 2.0): Split along the incoming normal or release a whole crown. Each curl rolls and falls under gravity. 建议
        void Fragments(Vector3 at, Vector3 away, int count, bool full)
        {
            var across = Vector3.Cross(Up, away);
            float phase = R(0, Tau);
            for (int i = 0; i < count; i++)
            {
                float a = phase + (i + R(-.17f, .17f)) * Tau / count;
                var dir = full ? Radial(a) : (away + across * R(-1.24f, 1.24f)).normalized;
                float size = (full ? .61f : .46f) * R(.73f, 1.14f);
                float spin = (i % 2 == 0 ? -1 : 1) * R(1.26f, 3.78f);
                // 12-13 (QX, battle 2.0): Throw from the outer plate to spare the eyes, with staggered falling and rising lobes. 建议
                float lift = full ? .37f * Mathf.Cos(a * 3) : R(.08f, .44f);
                var start = at + dir * (full ? .91f : .76f) + Up * lift;
                var v = dir * (full ? R(2.14f, 4.12f) : R(1.26f, 2.64f)) + Up * R(.54f, full ? 3.94f : 2.14f);
                float lag = full ? .012f * (i % 3) : .061f + .016f * (i % 3);
                Emit((Brush)((int)Brush.CloudBall + i % 4), start, v, size, full ? .59f : .46f,
                    Alpha(Color.white, .91f), 14, spin, R(-.52f, .52f), size * .31f, delay: lag);
                if ((i & 1) == 0)
                    Emit(Brush.GoldTip, start + Up * .19f, v * 1.24f, full ? .35f : .23f,
                        .37f, Milk, 10, -spin, delay: lag + .03f);
            }
        }

        // 12-13 (QX, battle 2.0): Draw below the HUD in its existing overlay. Do not add another camera, input target or full-screen post pass. 建议
        void PrepareBreak()
        {
            if (!battle) return;
            var plate = UiKit.Rect("gale break", battle.transform.Find("stroke") ?? battle.transform).Fill();
            owned.Add(plate.gameObject);
            warmth = UiKit.Rect("warm pulse", plate).Fill(-256).gameObject.AddComponent<Image>();
            warmth.raycastTarget = false;
            warmth.enabled = false;
            // 12-13 (QX, battle 2.0): Keep the tilted lettering above the shell, below the hint and clear of its input. 建议
            title = MakeStamp(plate, "破雾！", UiKit.FsDisplay * 2.14f);
        }

        // 12-13 (QX, battle 2.0): Build once for any short title. A dilated backing survives stripped mobile OUTLINE_ON variants. 建议
        CanvasGroup MakeStamp(RectTransform parent, string text, float size)
        {
            var root = UiKit.Rect("title stamp", parent).Dock(.5f, .766f, .5f, .5f, 0, 0, 7 * size, 1.52f * size);
            var group = root.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            group.alpha = 0;
            root.localRotation = Quaternion.Euler(0, 0, reduced ? 0 : 5.5f);
            StampLayer(root, text, size, new Color32(57, 30, 41, 164), .92f, .51f, new Vector2(2, -7));
            StampLayer(root, text, size, new Color32(90, 58, 40, 255), .91f, .018f, default);
            StampLayer(root, text, size, Color.white, .075f, 0, default);
            return group;
        }

        // 12-13 (QX, battle 2.0): Keep the shared WarmCloud font material untouched. Face dilation expands outwards behind the cream glyph. 建议
        void StampLayer(RectTransform root, string text, float size, Color color, float weight, float softness, Vector2 offset)
        {
            var label = UiKit.Label(root, text, size, color, true);
            label.rectTransform.Fill();
            label.rectTransform.anchoredPosition = offset;
            label.enableAutoSizing = false;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            var material = new Material(label.fontSharedMaterial);
            owned.Add(material);
            material.SetFloat("_FaceDilate", weight);
            material.SetFloat("_OutlineSoftness", softness);
            label.fontSharedMaterial = material;
            label.UpdateMeshPadding();
            if (softness == 0)
            {
                var top = new Color32(255, 252, 219, 255);
                var bottom = new Color32(255, 195, 73, 255);
                label.enableVertexGradient = true;
                label.colorGradient = new VertexGradient(top, top, bottom, bottom);
            }
            label.ForceMeshUpdate(true);
        }

        // 12-13 (QX, battle 2.0): Two warm exposures, a six-frame overshoot, a hold and a rising exit. Fade the group without remeshing text. 建议
        void DrawBreak()
        {
            if (!title || stampAt < 0) return;
            if (float.IsPositiveInfinity(stampAt)) stampAt = Beat;
            float age = Beat - stampAt;
            bool lit = !reduced && age < .065f;
            if (warmth.enabled != lit) warmth.enabled = lit;
            if (lit) warmth.color = new Color(1, .83f, .52f, age < .032f ? .43f : .32f);
            float scale = age < .10f ? Mathf.SmoothStep(.60f, 1.15f, age / .10f)
                : Mathf.SmoothStep(1.15f, 1, (age - .10f) / .10f);
            float fade = Mathf.SmoothStep(0, 1, (age - .48f) / .25f);
            var r = (RectTransform)title.transform;
            r.localScale = Vector3.one * (reduced ? 1 : scale);
            r.anchoredPosition = reduced ? Vector2.zero : Vector2.up * (52 * fade);
            title.alpha = 1 - fade;
            if (fade >= 1) stampAt = -1;
        }
    }
}
