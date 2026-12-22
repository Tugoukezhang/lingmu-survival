#if UNITY_EDITOR
// 12-22 (Claude): where a two-legged character's soles really are, read from the skinned mesh itself. Bone positions hid the
// tiptoe run for a week: the ankles stood still while the heels hung in the air. Editor/HeroGaitReport.cs prints it per
// clip, Tests/PlayMode/CharacterTests.cs checks it in the running game.
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Lingmu.World
{
    public sealed class SoleProbe
    {
        public struct Foot
        {
            public float heel, ball;        // height of the lowest point of the heel and of the ball, world
            public Vector3 ballAt, heelAt;  // their centres
            public float Lowest => Mathf.Min(heel, ball);
            // toe up is positive, in degrees
            public float Pitch(Vector3 up)
            {
                var d = ballAt - heelAt; float rise = Vector3.Dot(d, up);
                return Mathf.Atan2(rise, (d - up * rise).magnitude) * Mathf.Rad2Deg;
            }
        }

        readonly SkinnedMeshRenderer skin;
        readonly Mesh pose = new Mesh();
        readonly List<Vector3> points = new List<Vector3>();
        readonly int[][] heels = new int[2][], balls = new int[2][];

        public static SoleProbe On(GameObject actor) =>
            new SoleProbe(actor.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(s => s.name != "far" && s.sharedMesh));

        SoleProbe(SkinnedMeshRenderer skin)
        {
            this.skin = skin;
            var mesh = skin.sharedMesh;
            var bones = skin.bones;
            int Bone(string n) => System.Array.FindIndex(bones, b => b && b.name == n);
            Vector3 Rest(int b) => mesh.bindposes[b].inverse.GetColumn(3);
            // the game's meshes are not readable at run time; the editor can still look
            var verts = new Vector3[mesh.vertexCount];
            using (var data = UnityEditor.MeshUtility.AcquireReadOnlyMeshData(mesh))
            using (var raw = new Unity.Collections.NativeArray<Vector3>(verts.Length, Unity.Collections.Allocator.Temp))
            {
                data[0].GetVertices(raw);
                raw.CopyTo(verts);
            }
            var top = Rest(Bone("Head"));
            for (int side = 0; side < 2; side++)
            {
                string s = side == 0 ? "Left_" : "Right_";
                int foot = Bone(s + "Foot"), toes = Bone(s + "Toes");
                Vector3 ankle = Rest(foot), tip = Rest(toes);
                var up = Axis(top - ankle);
                var ahead = Axis(Vector3.ProjectOnPlane(tip - ankle, up));
                // everything low enough on this side of the body is this boot
                var other = Rest(Bone(side == 0 ? "Right_Foot" : "Left_Foot"));
                var boot = Enumerable.Range(0, verts.Length).Where(i => Vector3.Dot(verts[i] - ankle, up) < 0
                    && (verts[i] - ankle).sqrMagnitude < (verts[i] - other).sqrMagnitude).ToArray();
                float ground = boot.Min(i => Vector3.Dot(verts[i], up)), height = Vector3.Dot(ankle, up) - ground;
                var sole = boot.Where(i => Vector3.Dot(verts[i], up) - ground < .22f * height).ToArray();
                heels[side] = sole.Where(i => Vector3.Dot(verts[i] - ankle, ahead) < 0).ToArray();
                float ballLine = Vector3.Dot(tip - ankle, ahead) * .75f;
                balls[side] = sole.Where(i => Vector3.Dot(verts[i] - ankle, ahead) > ballLine).ToArray();
                if (heels[side].Length == 0 || balls[side].Length == 0) throw new System.InvalidOperationException("no sole on " + skin.name);
            }
        }

        static Vector3 Axis(Vector3 v)
        {
            float x = Mathf.Abs(v.x), y = Mathf.Abs(v.y), z = Mathf.Abs(v.z);
            return x > y && x > z ? new Vector3(Mathf.Sign(v.x), 0, 0) : y > z ? new Vector3(0, Mathf.Sign(v.y), 0) : new Vector3(0, 0, Mathf.Sign(v.z));
        }

        // Call after the last bone change of the frame.
        public void Bake()
        {
            skin.BakeMesh(pose, true);
            pose.GetVertices(points);
        }

        public Foot Read(int side)
        {
            var m = skin.transform.localToWorldMatrix;
            (float low, Vector3 centre) Group(int[] ids)
            {
                float low = float.MaxValue; var sum = Vector3.zero;
                foreach (int i in ids) { var p = m.MultiplyPoint3x4(points[i]); low = Mathf.Min(low, p.y); sum += p; }
                return (low, sum / ids.Length);
            }
            var (h, ha) = Group(heels[side]); var (b, ba) = Group(balls[side]);
            return new Foot { heel = h, ball = b, heelAt = ha, ballAt = ba };
        }

        public Bounds Body()
        {
            var m = skin.transform.localToWorldMatrix;
            var b = new Bounds(m.MultiplyPoint3x4(points[0]), Vector3.zero);
            foreach (var p in points) b.Encapsulate(m.MultiplyPoint3x4(p));
            return b;
        }
    }
}
#endif
