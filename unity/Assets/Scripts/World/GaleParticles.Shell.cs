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
        TextMeshProUGUI title;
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
            shell.localScale = Vector3.one * (pet.DisplayHeight * (.635f + ripple));
            veilBlock.SetVector(ShellData, new Vector4(state.left, state.total, age, reduced ? 0 : clock));
            state.shell.SetPropertyBlock(veilBlock);
        }

        // 12-13 (QX, battle 2.0): A crack ejects a directed cone. The final release uses a full crown with staggered sizes. 建议
        void Fragments(Vector3 at, Vector3 away, int count, bool full)
        {
            var across = Vector3.Cross(Up, away);
            float phase = R(0, Tau);
            for (int i = 0; i < count; i++)
            {
                var dir = full ? Radial(phase + (i + R(-.25f, .25f)) * Tau / count)
                    : (away + across * R(-1.12f, 1.12f)).normalized;
                float size = (i % 3 == 0 ? .43f : .27f) * R(.76f, 1.12f);
                var start = at + dir * (full ? .49f : .31f) + Up * R(-.22f, .29f);
                var velocity = dir * (full ? R(2.6f, 5.3f) : R(2, 3.7f)) + Up * R(.84f, 3.68f);
                Emit((i & 1) == 0 ? Brush.Porcelain : Brush.Sliver, start, velocity, size,
                    full ? R(.43f, .63f) : R(.31f, .45f), Color.white, 15, R(-10, 10), R(0, Tau), size * .26f);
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
            title = UiKit.Label(plate, "破雾！", UiKit.FsDisplay * 1.34f, Milk, true);
            title.rectTransform.Dock(.5f, .73f, .5f, .5f, 0, 0, 410, 114);
            title.enableAutoSizing = false;
            title.textWrappingMode = TextWrappingModes.NoWrap;
            title.outlineWidth = .16f;
            title.outlineColor = new Color32(126, 69, 54, 255);
            title.ForceMeshUpdate(true);
            title.enabled = false;
        }

        // 12-13 (QX, battle 2.0): A warm two-to-three-frame pulse followed by a short, legible stamp. Respect reduced motion. 建议
        void DrawBreak()
        {
            if (!title) return;
            float age = Beat - breakAt;
            bool lit = age >= 0 && age < .10f && !reduced;
            if (warmth.enabled != lit) warmth.enabled = lit;
            if (lit) warmth.color = Alpha(new Color(1, .85f, .61f), .23f * (1 - age / .10f));
            bool show = age >= 0 && age < .56f;
            if (title.enabled != show) title.enabled = show;
            if (!show) return;
            float stamp = reduced ? 1 : Mathf.Lerp(1.28f, 1, Mathf.SmoothStep(0, 1, age / .12f));
            title.rectTransform.localScale = Vector3.one * stamp;
            title.color = Alpha(Milk, (.56f - age) / .16f);
        }
    }
}
