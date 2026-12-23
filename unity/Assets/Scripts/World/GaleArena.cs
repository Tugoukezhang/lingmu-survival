// The 「乘风」 battle stage (docs/23): a small round islet floating over the cloud sea, made with the same terrain and grass
// as the real islands, with a rim of stones to bounce off, a few rocks, and the battle's wind shown three ways: the grass
// leans with it (WindField), streaks of air and a few leaves drift along it, and the aiming line bends with it.
// Field coordinates (Rules/Gale.cs): x to the right of the screen, y away from the camera; the islet's centre is (0, 0).
// 12-12 (QR, review round 9): Keep replay reactions on the arena clock so no per-bump coroutine is needed. 建议
using System.Collections.Generic;
using Lingmu.Rules;
using UnityEngine;
using UnityEngine.Rendering;

namespace Lingmu.World
{
    public class GaleArena : MonoBehaviour
    {
        public const float PetHeight = 1.4f;    // pets stand taller here than on the islands so they read on a phone screen
        public const float GuardianSpan = 4.4f; // 建议翼展，米。
        // 12-12 (QS, review round 10): Fit ordinary battle art once. Town also reads PetHeight and the guardian has its own framing. 建议
        const float PetScale = 1.10f;
        const int Tiles = 19;                   // the islet's terrain grid (1 m tiles)

        public class PetView
        {
            public Transform holder, model; public Animator anim; public string species; public float height;
            public bool speedParam; public float circleScale = 1; public Vector3 lastPos;
            // 12-06 (QB-3, owner: "软绵绵的回弹 弹性足"): the body is a soft toy on a spring. `jelly` sits between the
            // holder and the artwork, at the feet; Wobble() rings its scale after every knock and adds the bounce, the
            // twirl, the dizzy sway and the lean into speed (QB-4: "宠物动作多样化")
            internal Transform jelly;
            // 12-22 (Claude): the height its walk is measured in. DisplayHeight is the space it fills, crest and all.
            internal float stride;
            // 12-12 (QT, precision round): Only the art root carries hit stretch, with a snapshot of the ordinary spring and its renderers. 建议
            internal PetView struckBy, relayFrom;
            internal float hitAt, press;
            internal Vector3 springScale = Vector3.one;
            // 12-13 (QW, owner feedback): Only the original surfaces are needed for per-element lighting.
            internal Renderer[] surfaces;
            internal bool foe;
            // 12-12 (QS, review round 10): Only the visual step limiter and the unskinned projection need a scaled fallback footprint.
            // 12-13 (QX, battle 2.0): Project the tin and revealed shell, not a hidden full-size coat or end state.
            internal GaleTin tin;
            // 12-13 (QX, battle 2.0): Only visible, replayed values drive mood. The shot's final calm and shell may already be in the rules. 建议
            internal Bounds tinBounds;
            internal Blink eyes;
            // 12-13 (QX-A r3): Keep authored faces on the same model through seat changes.
            internal PetLife life;
            internal bool shy, blinking, stagger, startled, ready;
            internal float gather, poise, listen, tilt, cadence = 1;
            internal float shoulderYaw, hipYaw, leap, coil;
            internal float watchPull, watchPitch, pawLift, drawLean;
            internal bool Wild => foe && tin == null && !boss;
            internal int previousShell, idleHash, lastCalm;
            internal float soft, happy, brace, distance, squeeze, shutEyes;
            internal Vector3 step;
            // 12-13 (QX, battle 2.0): A lasting crouch belongs to the skin, separately from the transient impact spring.
            internal Vector3 posture = Vector3.one, modelUp;
            internal int Mood => revealedCalm >= Gale.CalmMax ? 3 : revealedCalm >= 70 ? 2 : revealedCalm >= 30 ? 1 : 0;
            internal int revealedShell;
            internal bool revealedDaze;
            internal float Footprint => tin != null ? Gale.PetR : boss ? Gale.BossR : (foe ? Gale.FoeR : Gale.PetR) * PetScale;
            // 12-12 (QS, review round 10): GaleView also uses the nominal height for the capture gesture. Only the art follows the larger fit.
            internal float DisplayHeight => tin != null ? tin.Height : boss ? height : height * PetScale;
            internal SkinnedMeshRenderer skin;
            internal Vector3 Head
            {
                get
                {
                    // 12-12 (QS, review round 10): Keep markers over the fitted pose even if no skinned bounds are available.
                    var head = jelly.TransformPoint(Vector3.up * DisplayHeight);
                    if (skin) head.y = Mathf.Max(head.y, skin.bounds.max.y);
                    return head;
                }
            }
            // 12-12 (QR, review round 9): Keep one reusable ribbon and the local shot, snack and friendship poses on each visible pet. 建议
            internal readonly GaleFx.Tail tail = new GaleFx.Tail();
            internal string element;
            internal float pull, snackUntil;
            internal Vector3 snackFrom, greet, frozenAt;
            internal Quaternion frozenFacing;
            internal bool favourite;
            internal int snackPose;
            internal PetView snackFriend;
            // 12-12 (QT, precision round): Store the desired rate separately from a per-contact animator hold. Preserve the live feet on release. 建议
            internal float playback = 1, holdUntil, gait, drive, crouch, windUp, coat, radius, clearance;
            internal bool locked, charging;
            // 12-13 (QW, owner feedback): Keep the impact normal and the visual offset separate from the replay and its gap solver. 建议
            internal float bank, brake, recoil, lastHit = -1, hitAge = float.PositiveInfinity;
            internal int hitFrame;
            internal Vector3 impactNormal, knock, push, fitted;
            internal float idle, phase, glance, flinch, startle = float.PositiveInfinity;
            // 12-13 (QW, owner feedback): One torso plane for the lunge and the painted seam. 建议
            internal Vector3 Torso => jelly.position + Vector3.up * (.44f * DisplayHeight);
            internal Quaternion unpressed = Quaternion.identity;
            internal Vector3 planted;
            // 12-12 (QT, precision round): Keep a level support sample plus the eight principal lean directions. 建议
            internal Quaternion facing = Quaternion.identity;
            internal readonly Vector3[] soles = new Vector3[9];
            // 12-12 (QR, review round 9): Keep the projected ellipse and visual-only recoil separate from the replay holder.
            internal Vector3 centre, screen, setback;
            internal Vector2 axes, travel;
            internal float Reach(Vector2 direction) => Vector2.Scale(axes, direction).magnitude;
            internal Vector3 squish, squishVel;   // compression along the holder's x / y / z (negative: stretched)
            internal float stretch, lean, hop, hopVel, twirl, dizzy, twirlCool;
            internal Renderer aimMark;
            internal int revealedCalm;
            // 12-12 (QR, review round 9): Keep the short friendship glow anchored to this specific pet as it hops. 建议
            internal float cheerUntil;
            // 12-12 (QR, review round 9): A pose token still lets another action cancel settling. 建议
            // 12-13 (QW, owner feedback): Reaction time now follows the same replay as the pose.
            internal float reaction;
            internal int reactionPose;
            internal Vector3 modelScale;
            internal int pose;
            // 12-13 (QW, owner feedback): Pose token of the authored dizzy take, -1 when none is playing.
            internal int dazedPose = -1;
            internal bool boss;
        }

        IslandTerrain terrain;
        // 12-12 (QQ, Antigravity round 8 #8): 记录场边和地表装饰的占地，给模型横移留出净空。
        float fieldRadius;
        readonly List<(Vector3 at, float reach)> keepClear = new List<(Vector3, float)>();
        public float LampHeight { get; private set; }
        // 12-12 (QR, review round 9): One set of batches lives and dies with this island. 建议
        internal GaleFx fx;
        GaleGarden garden;
        // 12-12 (QT, precision round): Each existing forecast group draws a cocoa edge and a cream centre in the same mesh. 建议
        // 12-13 (QX, battle 2.0): A pooled brush holds all charge predictions.
        GaleBrush intent;
        // 12-13 (QX-A r3): Keep the real first pull only until the player aims.
        GaleShot demo;
        bool lampHint, markLight;
        int capStart;
        readonly GaleBrush[] guide = new GaleBrush[6];
        // Billboard-plane centres and full sizes, in units of the rules body's radius.
        static readonly (float x, float y, float width, float height)[] FogPuffs = {
            (0f, 0f, 3.4f, 2.1f), (-1.4f, .24f, 3.2f, 1.92f), (1.32f, -.10f, 2.95f, 1.64f),
            (-1.12f, 1.18f, 3.4f, 1.95f), (.58f, -.78f, 2.61f, 1.52f)
        };
        static readonly Color FogInk = new Color(.80f, .71f, .96f, .51f);
        const float FogBreakDuration = .6f;
        class FogView
        {
            public GaleBody body;
            public MeshRenderer renderer;
            public Mesh mesh;
            public readonly Vector3[] vertices = new Vector3[4 * FogPuffs.Length];
            public float phase, brokenAt = -1f;
            public Vector3 seat; public int sprite;                                       // 12-23 (Claude): a wisp is a drawn little creature now (GaleFx.Sprite)
        }
        readonly List<FogView> fogViews = new List<FogView>();
        public int FogCount { get; private set; }
        // 12-12 (QR, review round 9): Keep the original total dash budget across the pulse phases. 建议
        const int MaxDots = 48;
        // 12-13 (QW, owner feedback): Follow the actual runner, including a wild charge, independently of the player's aim ring.
        PetView shooter, runner;
        LighthouseView battleTower;
        readonly Transform[] cloudBands = new Transform[3];
        readonly (Transform t, Vector3 at, Quaternion turn)[] islets = new (Transform, Vector3, Quaternion)[4];
        static MaterialPropertyBlock airy;
        GaleCloudFloor cloudFloor;
        Vector3 windDrift;
        readonly List<Object> arenaOwned = new List<Object>();
        MeshRenderer ribbonRenderer, beamRenderer;
        // 12-12 (QT, precision round): A projected contact now lives on each struck pet so concurrent hits cannot steal a shared glow.
        Material ribbonMat;
        class CalmUi { public Transform root; public Mesh fill; public Renderer renderer; public float shown; public int segments, drawn = -1; }
        // 12-12 (QR, review round 9): Keep the tested shooter anchor on the body and slide only its painted rings to the visible feet. 建议
        // 12-12 (QT, precision round): Keep the tested ring on the holder and tint the existing inner band, without another draw.
        Transform aimRoot, shooterRing, shooterPaint, landing;
        Renderer warmBand;
        // 12-12 (QR, review round 9): Cache mark type, avoiding Unity name string copies on every pulse. 建议
        readonly List<Renderer> activeMarks = new List<Renderer>(8);
        readonly List<Renderer> heartMarks = new List<Renderer>(3);
        readonly Renderer[] orbMarks = new Renderer[Gale.OrbMax];
        Material guideInk;
        // 12-12 (QT, precision round): Pull and freehand wind share a prewarmed strip, independent of the landing marker.
        GaleBrush band;
        Vector3 pullAnchor;
        readonly Dictionary<PetView, CalmUi> calmUis = new Dictionary<PetView, CalmUi>();
        readonly Dictionary<PetView, Transform> circleHints = new Dictionary<PetView, Transform>();
        float hintPulse;
        static Material Soft => PropFx.Ink("dot");
        static Material Solid => PropFx.Ink("white");

        static MeshRenderer Stamp(Transform parent, string name, Material ink, Color color, Vector3 size, Mesh mesh = null)
        {
            MeshRenderer r;
            if (mesh)
            {
                var t = PropFx.Child(parent, name, Vector3.zero); t.localScale = size;
                t.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                r = t.gameObject.AddComponent<MeshRenderer>();
            }
            else r = PropFx.Piece(parent, name, Vector3.zero, size, color, PrimitiveType.Quad).GetComponent<MeshRenderer>();
            r.sharedMaterial = ink; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            PropFx.Tint(r, color);
            return r;
        }

        public Vector3 W(GV p, float up = 0) => transform.TransformPoint(new Vector3(p.x, up, p.y));
        public GV F(Vector3 world) { var l = transform.InverseTransformPoint(world); return new GV(l.x, l.z); }

        public static GaleArena Build(Vector3 origin, GaleState g)
        {
            var go = new GameObject("gale arena"); go.transform.position = origin;
            // Point the rules' immutable beam apex north in world space; W/F keep all field coordinates reciprocal.
            if (g.Boss) go.transform.rotation = Quaternion.Inverse(Quaternion.LookRotation(new Vector3(Gale.BeamApex.x, 0, Gale.BeamApex.y)));
            var a = go.AddComponent<GaleArena>(); a.Make(g); return a;
        }

        void Make(GaleState g)
        {
            // Asymmetric, organic floating islet outline (avoids symmetrical cookie-cutter lobes while keeping the bounce ring on turf)
            float baseR = g.field.radius + .55f; int seed = g.seed;
            float c = Tiles * .5f;
            float nx0 = (seed % 97) * .37f, ny0 = ((seed / 97) % 89) * .41f;
            float RadiusAt(float ang)
            {
                float u = Mathf.Cos(ang) * 1.3f + nx0, v = Mathf.Sin(ang) * 1.3f + ny0;
                float n = Mathf.PerlinNoise(u + 4f, v + 4f);
                float lobe = .32f * Mathf.Sin(ang * 2f + seed % 5) + .22f * Mathf.Cos(ang * 3f - seed % 7);
                return Mathf.Clamp(baseR + (n - .38f) * 1.6f + lobe, g.field.radius + .36f, c - .6f);
            }
            var shape = new IslandShape
            {
                cols = Tiles, rows = Tiles, seed = 4000 + seed % 997,
                land = (x, y) =>
                {
                    float dx = x + .5f - c, dy = y + .5f - c, ang = Mathf.Atan2(dy, dx);
                    float r = RadiusAt(ang);
                    return dx * dx + dy * dy <= r * r;
                },
            };
            shape.levelGround.Add(new RectInt(0, 0, Tiles, Tiles));
            var ground = new GameObject("islet"); ground.SetActive(false);
            ground.transform.SetParent(transform, false); ground.transform.localPosition = new Vector3(-c, 0, c);
            terrain = ground.AddComponent<IslandTerrain>(); terrain.shape = shape; ground.SetActive(true);
            // 12-12 (QS, review round 10): Feed the baked meadow colour into this island's private Top. GrassField only sets the fine strokes. 建议
            var top = ground.transform.Find("Top")?.GetComponent<MeshRenderer>()?.sharedMaterial;
            if (top && top.HasProperty("_GroundZones"))
            {
                top.SetFloat("_GroundZones", 1);
                top.SetFloat("_MacroMix", .50f);                             // 12-23 (Claude): .86 washed the meadow's drawing out to a flat olive
                top.SetFloat("_MacroTint", .10f);
                // 12-23 (Claude): the painted meadow of the other islands instead of a flat olive, a little quieter so that pets and orbs stay in front
                var meadow = Resources.Load<Texture2D>("Textures/Ground/SunGrass");
                if (meadow && top.HasProperty("_Orchard"))
                {
                    top.SetTexture("_MeadowMap", meadow); top.SetFloat("_Orchard", .86f);
                    var tiles = top.GetVector("_TileScales"); tiles.y = 1f / 7.85f; top.SetVector("_TileScales", tiles);
                    var detail = top.GetVector("_SurfaceDetail"); detail.x = .82f; top.SetVector("_SurfaceDetail", detail);
                }
            }
            // 12-12 (QS, review round 10): The cliff shader measures depth from world zero. Fade the arena's private cliff into its own cloud sea. 建议
            var cliff = ground.transform.Find("Cliff")?.GetComponent<MeshRenderer>()?.sharedMaterial;
            if (cliff && cliff.HasProperty("_HazeStartDepth"))
            {
                cliff.SetFloat("_HazeStartDepth", 3.6f - transform.position.y);
                cliff.SetFloat("_HazeEndDepth", GaleCloudFloor.UpperDepth - transform.position.y);
                cliff.SetColor("_HazeColor", RenderSettings.fogColor);
            }
            // 12-12 (QS, review round 10): Keep the short windblown lawn. Taller plants and flower heads belong only on the measured shelves. 建议
            var grass = ground.AddComponent<GrassField>(); grass.terrain = terrain; grass.seed = seed;
            grass.quietOpenTurf = true; grass.flowersPerTile = grass.tuftsPerTile = 0; grass.lawnPerTile = 12; grass.tickContrast = .30f;
            var ink = GaleBrush.Ink(arenaOwned);
            guideInk = ink;
            garden = new GaleGarden(transform, g.field.radius, ink, arenaOwned, g.team.Count + g.foes.Count);
            // 12-12 (QT, precision round): Reference the existing round dot cell, with two quads per point. 建议
            fx = new GaleFx(transform, seed, ink, arenaOwned);
            // 12-13 (QW, owner feedback): The arena and view use the single clock on fx.
            for (int i = 0; i < guide.Length; i++)
                guide[i] = new GaleBrush(transform, "dot", ink, arenaOwned,
                    MaxDots * 2 / guide.Length + (g.Boss && i == 0 ? Gale.VeilMax * 2 : 0), 1);

            // 12-12 (QS, review round 10): The baked turf includes the grid's scallops. Seat each bed and post there before fading the ribbon.
            fieldRadius = g.field.radius;
            garden.Plant(terrain, seed, g.Boss, keepClear);
            BuildWindRibbon(fieldRadius, keepClear);
            // 12-12 (QT, precision round): The verge is outside the playable disc. Only the lighthouse needs clearance inside it. 建议
            int fixedCount = g.Boss ? 1 : 0;
            keepClear.RemoveRange(fixedCount, keepClear.Count - fixedCount);

            // Distant floating mini-islets & visible cloud banks around the horizon so the arena reads as high above the cloud sea
            // 12-23 (Claude): modelled islands (Resources/Kit/islet_0..2: tools/kit/islets.py) instead of one mossy stone on another. The lens may turn
            // 25 degrees to either side of the lane (GaleView.TakeCamera), so four of them stand in an arc behind the far rim. They ride the wind.
            var isletSpots = new (float bearing, float far, float y, float size, string tree, float high)[]
            {
                (-46, 15.5f, -2.2f, 1.80f, "tree", 2.35f), (-13, 19.5f, -1.4f, 1.25f, "pine", 1.75f), (18, 16.5f, -2.9f, .95f, null, 0), (48, 15.5f, -1.8f, 1.60f, "pine", 2.40f),
            };
            for (int i = 0; i < isletSpots.Length; i++)
            {
                var (bearing, far, y, size, tree, high) = isletSpots[i]; bearing += (seed * 7 + i * 5) % 9 - 4;
                var at = transform.TransformPoint(Quaternion.Euler(0, bearing, 0) * Vector3.forward * far + Vector3.up * y);
                var isle = KitMesh.Place("islet_" + (i + seed % 3) % 3, transform, at, seed * 37 % 360 + i * 120, size, "distant islet " + i).transform;
                if (tree != null) ModelLibrary.Place(tree, isle, at + isle.rotation * new Vector3(-.10f, .02f, .08f) * size, high, true, i * 75f);
                // the air between: trees and turf out there are paler by day and sink into the blue at night, like the banks of cloud round them
                airy ??= new MaterialPropertyBlock(); airy.SetFloat("_Haze", Mathf.Lerp(.20f, .36f, Mathf.InverseLerp(15, 20, far)));
                foreach (var part in isle.GetComponentsInChildren<MeshRenderer>()) part.SetPropertyBlock(airy);
                islets[i] = (isle, isle.localPosition, isle.localRotation);
            }

            // Broad banks below the playing surface. Keep their value close to the sky, especially at night.
            var bankColor = Color.Lerp(RenderSettings.fogColor, new Color(.87f, .90f, .92f), .32f);
            bankColor.a = .34f;
            for (int i = 0; i < cloudBands.Length; i++)
            {
                float a = (i + .12f) * Mathf.PI * 2 / cloudBands.Length;
                var bank = PropFx.Child(transform, "cloud band", new Vector3(9 * Mathf.Cos(a), -1.5f - i * .45f, 9 * Mathf.Sin(a)));
                cloudBands[i] = bank;
                Stamp(bank, "wash", PropFx.Ink("mist"), bankColor, new Vector3(10 + i, 1.2f, 1));
                Stamp(bank, "curl", PropFx.Ink("mist"), bankColor, new Vector3(6, 1.65f, 1)).transform.localPosition = new Vector3(1.6f, .28f, .05f);
            }
            // 12-05 R5: and far below them, two drifting layers of painted cloud instead of a flat grey
            cloudFloor = GaleCloudFloor.Build(transform);

            // 12-12 (QR, review round 9): All playable stones keep the island's own moss texture, UVs and silhouette. Soften normal detail only. 建议
            // 12-12 (QT, precision round): Reuse a vertex list while fitting the seeded stone clusters at build time.
            var stoneVertices = new List<Vector3>(); var stoneFaces = new List<int>();
            for (int i = 0; i < g.field.rocks.Count; i++)
            {
                var rk = g.field.rocks[i];
                var rock = StoneKit.Rock(transform, W(rk.p, -.05f), seed * 7 + i * 31, rk.r * 2.15f);
                rock.name = "rock " + i;
                // 12-08 (QJ, GPT round 5 #8: "the patterned moss boulder is wider than either pet and claims the clearest patch of
                // arena"): where and how wide the rocks are is the rules' (Gale), so the bigger ones only sit lower, as mossy
                // mounds: same footprint for the bounces, less height to outweigh the pets 建议
                var lowered = rock.transform.localScale;
                lowered.y *= Mathf.Lerp(.95f, .70f, Mathf.InverseLerp(.42f, .72f, rk.r));
                rock.transform.localScale = lowered;
                // 12-12 (QT, precision round): Keep the rule centre. Pull each satellite in and fit its actual radial support before seating its shade. 建议
                keepClear.Add((new Vector3(rk.p.x, 0, rk.p.y), rk.r));
                foreach (var piece in rock.GetComponentsInChildren<MeshRenderer>())
                {
                    var part = piece.transform;
                    part.localPosition = Vector3.ClampMagnitude(part.localPosition, .72f * rk.r);
                    // 12-23: fit the stone itself (the solid half of the piece); the tufts at its foot may lean over the ring.
                    var solid = part.GetComponent<MeshFilter>().sharedMesh; solid.GetVertices(stoneVertices); solid.GetIndices(stoneFaces, 0);
                    float span = 0;
                    foreach (int k in stoneFaces)
                    {
                        var delta = part.TransformVector(stoneVertices[k]);
                        span = Mathf.Max(span, delta.x * delta.x + delta.z * delta.z);
                    }
                    float room = .96f * rk.r - part.localPosition.magnitude;
                    if (span > room * room) part.localScale *= room / Mathf.Sqrt(span);
                    // 12-12 (QT, precision round): Keep the painted pebbles inside the same circle as their parent.
                    garden.SeatStone(piece.bounds, part == rock.transform.GetChild(0), i, W(rk.p), rk.r);
                }
                rockViews.Add((rock.transform, rock.transform.localScale));
            }
            // 12-12 (QS, review round 10): Upload the stationary fringe and all rock feet together, once.
            // 12-13 (QX, battle 2.0): Append caps after stone indices to reuse their spring. Wisps share the mist mesh. 建议
            capStart = rockViews.Count;
            var mushroomAsset = Resources.Load<GameObject>("Tins/tin_bumper");
            foreach (var b in g.field.bumpers)
            {
                var mushroom = Instantiate(mushroomAsset, transform, false);
                mushroom.name = "bumper " + (rockViews.Count - capStart);
                mushroom.transform.position = W(b.p);
                // 12-13 (QX, battle 2.0): Normalize the actual imported radius, independent of FBX units and the rotated lighthouse field. 建议
                var capMesh = mushroom.GetComponentInChildren<MeshRenderer>();
                float importedRadius = capMesh.localBounds.extents.x * Mathf.Abs(capMesh.transform.lossyScale.x);
                mushroom.transform.localScale *= b.r / Mathf.Max(.0001f, importedRadius);
                capMesh.sharedMaterial = GaleTin.Paint("fox", arenaOwned);
                keepClear.Add((new Vector3(b.p.x, 0, b.p.y), b.r));
                rockViews.Add((mushroom.transform, mushroom.transform.localScale));
            }
            foreach (var w in g.field.wisps)
                AddFog(new GaleBody { kind = "wisp", p = w, r = Gale.WispR }, PropFx.Ink("gale mist"));
            // 12-13 (QX-A r3): Share the dashed-path mesh with the first lighthouse example. 建议
            intent = new GaleBrush(transform, g.Boss ? "lighthouse route" : "charge preview", ink, arenaOwned, 96, 1);
            garden.Finish();
            rockSquish = new float[rockViews.Count]; rockVel = new float[rockViews.Count];
            if (g.Boss) BuildLighthouse(g);
            // 12-12 (QT, precision round): Both contact stamps now share the dynamic impact mesh.
            BuildAim(); SetWind(g.field.wind);
        }

        // 12-13 (QX, battle 2.0): Fit the tin after measuring the whole coat.
        internal void Equip(PetView pet, bool evolved) => pet.tin = new GaleTin(pet, evolved, fx, arenaOwned);

        // 12-13 (QX, battle 2.0): Preview a manual choice immediately. The launch still owns the latch and the recorded mode. 建议
        internal void PreviewTin(bool open)
        {
            if (shooter?.tin == null || shooter.locked || shooter.dizzy > 0) return;
            if (open) shooter.tin.Contact(false);
            else
            {
                Sigh(shooter, -.09f);
                // 12-13 (QX-A r3): Use the same seated envelope even before a launch.
                shooter.tin.Tuck();
            }
        }

        // 12-13 (QX, battle 2.0): Wisps and light orbs lift the collecting rider without a collision, hit-stop or change of course.
        internal void Pickup(PetView collector) => collector?.tin?.Contact(false);

        // 12-13 (QX, battle 2.0): The pop effect replaces the puff on the recorded frame.
        internal void PopWisp(GV at)
        {
            for (int i = 0; i < fogViews.Count; i++)
            {
                var fog = fogViews[i];
                if (fog.body.kind != "wisp" || !fog.body.p.Equals(at)) continue;
                fog.renderer.gameObject.SetActive(false);
                // 12-13 (QX-A r3): Reuse the two summoned puff meshes instead of growing a new set every cycle.
                fog.renderer.enabled = false;
                return;
            }
        }

        // 12-13 (QX-A r3): Use one preview, never the live state, for the opening lesson.
        internal bool ShowRoute(GaleState g)
        {
            demo = Gale.FirstRoute(g, out _);
            Intent(g, true);
            return demo != null;
        }

        // 2026-12-23 (Claude): the same line again for somebody who is stuck. It stays under the finger while aiming, until the aim itself breaks a veil.
        GaleShot help;
        internal bool Help(GaleState g, bool wanted)
        {
            help = wanted ? Gale.BreakRoute(g, out _) ?? Gale.WayRound(g, out _) : null;
            if (help == null) return false;
            demo = help; Intent(g, true); return true;
        }
        internal bool HelpBreaks => help != null && help.hits.Exists(h => h.kind == "fogbreak" && h.by < 0);

        // 12-13 (QX-A r3): Dismiss even before the first drag sample, for example when choosing an override.
        internal void HideRoute()
        {
            if (demo == null && !lampHint) return;
            lampHint = false;
            demo = null;
            intent.Flush();
        }

        internal void ShowLampHint(GaleState g, bool beam = true)
        {
            if (lampHint && markLight == beam && (help == null || demo == help)) return;
            if (help != null) demo = help;
            markLight = beam;
            lampHint = true;
            Intent(g, true);
        }

        // 12-13 (QX-A r3): Return each veil to its original shader, mesh and spoke, even after tap-to-skip. 建议
        internal void BossField(GaleState g, Gale.WildTurn turn)
        {
            if (turn.veil != null)
            {
                foreach (var fog in fogViews)
                {
                    if (fog.body.kind != "fog" || !fog.body.p.Equals(turn.veil.p)) continue;
                    fog.body = turn.veil;
                    fog.brokenAt = -1;
                    PropFx.Tint(fog.renderer, FogInk);
                    fog.renderer.enabled = true;
                    ShapeFog(fog, fx.Clock, 0);
                    FogCount++;
                    break;
                }
            }
            if (turn.act != "招雾") return;
            var points = g.field.wisps;
            int slot = 0;
            foreach (var fog in fogViews)
            {
                if (fog.body.kind != "wisp") continue;
                bool show = slot < points.Count;
                fog.renderer.enabled = show;
                fog.renderer.gameObject.SetActive(show);
                if (!show) continue;
                fog.body.p = points[slot++];
                fog.renderer.transform.position = W(fog.body.p, .31f);
            }
            while (slot < points.Count)
                AddFog(new GaleBody { kind = "wisp", p = points[slot++], r = Gale.WispR }, PropFx.Ink("gale mist"));
            // 12-14 (QX-A r4): Reserve the new positions once the visible wave has replaced the previous one.
            fx.SyncWisps(g.field);
        }

        // 12-13 (QX, battle 2.0): Dash the path by distance so a slow tail never turns into a solid stripe. 建议
        internal void Intent(GaleState g, bool visible, GaleShot after = null)
        {
            // 12-13 (QX-A r3): Warm up the dots at the actual beam crossing and stop at the first broken veil. 建议
            if (intent == null) return;
            if (visible && demo != null && after == null)
            {
                float lit = demo.litAt[g.b.me.active];
                var first = demo.hits.Find(h => h.kind == "fogbreak" && h.by < 0);
                if (first != null) VeilStar(intent, first);
                float end = first?.t ?? float.MaxValue;                       // no veil on this line: a way round the guardian, drawn to where the tin rests
                float walked = 0, next = Gale.PetR;
                for (int i = 1; i < demo.path.Count && i * Gale.Dt <= end + Gale.Dt; i++)
                {
                    walked += (demo.path[i] - demo.path[i - 1]).Len;
                    if (walked < next) continue;
                    var color = i * Gale.Dt < lit ? new Color(.73f, .91f, 1, .87f) : new Color(1, .83f, .42f, .95f);
                    intent.Stamp(Brush.Dot, W(demo.path[i], .16f), Vector3.right * .16f, Vector3.forward * .16f, color);
                    next += .30f;
                }
            }
            else if (visible && lampHint && after == null)
            {
                // Dashes trace the sector. Keep the round, bright dots for the actual shot.
                if (markLight)
                {
                    var gold = new Color(1, .76f, .29f, .83f);
                    for (int i = 0; i <= 12; i++)
                    {
                        float angle = (i / 12f - .5f) * Gale.BeamAngle * Mathf.Deg2Rad;
                        var ray = Gale.BeamDir.Rotate(angle);
                        var radial = Dir(ray);
                        var across = Vector3.Cross(Vector3.up, radial);
                        for (int j = i is 0 or 12 ? 3 : 14; j <= 14; j++)
                        {
                            var point = W(Gale.BeamApex + ray * (Gale.BeamLength * j / 14), .13f);
                            intent.Stamp(Brush.Dot, point, across * (j < 14 ? .08f : .29f),
                                radial * (j < 14 ? .29f : .08f), gold);
                        }
                    }
                }
                foreach (var cloud in g.fog)
                    intent.Stamp(Brush.Ring, W(cloud.p, .14f), Vector3.right * 1.54f, Vector3.forward * 1.54f,
                        new Color(.84f, .64f, 1, .96f));
            }
            else if (visible && !g.Boss) foreach (var foe in g.foes)
            {
                var shot = Gale.PredictCharge(g, foe, after);
                if (shot == null) continue;
                float walked = 0, next = foe.body.r;
                var red = new Color(.93f, .39f, .34f, .82f);
                for (int i = 1; i < shot.path.Count; i++)
                {
                    var d = shot.path[i] - shot.path[i - 1];
                    walked += d.Len;
                    if (walked < next) continue;
                    var dir = Dir(d);
                    intent.Stamp(Brush.Dot, W(shot.path[i], .135f), Vector3.Cross(Vector3.up, dir) * .115f, dir * .36f, red);
                    next += .44f;
                }
            }
            intent.Flush();
        }

        void BuildLighthouse(GaleState g)
        {
            var post = PropFx.Child(transform, "lighthouse lantern", new Vector3(Gale.BeamApex.x, 0, Gale.BeamApex.y));
            battleTower = LighthouseView.Place(post, true); LampHeight = battleTower.LampHeight;

            // Four triangles share the physical lens. The first and last rails follow the rules' sector exactly.
            var beam = PropFx.Child(transform, "灯塔光束", new Vector3(Gale.BeamApex.x, 0, Gale.BeamApex.y));
            var fan = new Mesh { name = "lamp to turf" }; arenaOwned.Add(fan);
            var vertices = new Vector3[6]; var uv = new Vector2[6];
            vertices[0] = Vector3.up * LampHeight;
            for (int i = 0; i <= 4; i++)
            {
                float fraction = i / 4f;
                var ray = Gale.BeamDir.Rotate((fraction - .5f) * Gale.BeamAngle * Mathf.Deg2Rad);
                vertices[i + 1] = new Vector3(ray.x * Gale.BeamLength, .055f, ray.y * Gale.BeamLength);
                // 12-12 (QT, precision round): Signed transverse coordinate for the curved light profile. Keep the sector vertices exact. 建议
                uv[i + 1] = new Vector2(2 * fraction - 1, 1);
            }
            fan.vertices = vertices; fan.uv = uv;
            fan.triangles = new[] { 0,1,2, 0,2,3, 0,3,4, 0,4,5 };
            beam.gameObject.AddComponent<MeshFilter>().sharedMesh = fan;
            // 12-12 (QT, precision round): Submit the fitted beam axis from the lens through the middle turf sample. 建议
            beamRenderer = beam.gameObject.AddComponent<MeshRenderer>();
            beamRenderer.sharedMaterial = LampInk(transform.TransformDirection((vertices[3] - vertices[0]).normalized));
            beamRenderer.shadowCastingMode = ShadowCastingMode.Off; beamRenderer.receiveShadows = false;

            var mist = PropFx.Ink("gale mist");
            foreach (var cloud in g.fog) AddFog(cloud, mist);
        }

        // 12-12 (QT, precision round): Feather the fan in the view-dependent shader instead of allocating a fixed ramp texture. 建议
        Material LampInk(Vector3 axis)
        {
            var mat = new Material(Resources.Load<Shader>("Shaders/GaleInk")) { name = "lighthouse ink" };
            mat.EnableKeyword("GALE_LAMP");
            mat.SetVector("_Beam", axis);
            mat.SetColor("_Gold", new Color(1, .941f, .71f, 1));
            mat.SetFloat("_DstBlend", (float)BlendMode.One);
            arenaOwned.Add(mat);
            return mat;
        }

        void AddFog(GaleBody cloud, Material mist)
        {
            var mesh = new Mesh { name = "fog puffs" };
            mesh.MarkDynamic();
            arenaOwned.Add(mesh);
            var fog = new FogView { body = cloud, mesh = mesh, phase = fogViews.Count * 2.17f };
            ShapeFog(fog, Time.time, 0);
            bool wisp = cloud.kind == "wisp";
            var uv = new Vector2[fog.vertices.Length];
            var triangles = new int[6 * FogPuffs.Length];
            for (int i = 0; i < FogPuffs.Length; i++)
            {
                int v = 4 * i, k = 6 * i;
                // Wisps use one inset quadrant of GaleMist. GALE_VEIL selects a half of VeilTufts in the shader.
                // Offset the large central curl and its neighbours for each pickup.
                int tile = (i + fogViews.Count) & 3;
                var origin = wisp ? new Vector2((tile & 1) * .5f, (1 - (tile >> 1)) * .5f) + Vector2.one * .006f : Vector2.zero;
                float span = wisp ? .488f : 1f;
                uv[v] = origin; uv[v + 1] = origin + Vector2.up * span;
                uv[v + 2] = origin + Vector2.one * span; uv[v + 3] = origin + Vector2.right * span;
                triangles[k] = v; triangles[k + 1] = v + 1; triangles[k + 2] = v + 2;
                triangles[k + 3] = v; triangles[k + 4] = v + 2; triangles[k + 5] = v + 3;
            }
            mesh.uv = uv; mesh.triangles = triangles;
            // The battle scene checks locate this renderer by its original name and field position.
            // 12-13 (QX, battle 2.0): Wisps never enter the boss shield count. 建议
            fog.renderer = Stamp(transform, wisp ? "wisp" : "fog wreath", mist,
                wisp ? new Color(1, .95f, 1, .72f) : FogInk, Vector3.one * (cloud.r * (wisp ? .52f : 1)), mesh);
            fog.renderer.transform.position = W(cloud.p, wisp ? .31f : .94f);
            if (wisp) mesh.Clear();                                  // the renderer keeps the place and tells whether it is there; the picture is drawn by fx
            fogViews.Add(fog);
            if (!wisp) FogCount++;
        }

        static void ShapeFog(FogView fog, float time, float spread)
        {
            // Drift the five density peaks inside the mesh so the renderer stays on its hit centre.
            float side = fog.body.p.x < 0 ? -1f : 1f;
            bool wisp = fog.body.kind == "wisp";
            for (int i = 0; i < FogPuffs.Length; i++)
            {
                var puff = FogPuffs[i];
                float phase = fog.phase + i * 2.4f;
                float breath = 1 + .06f * Mathf.Sin(time * .84f + phase);
                float x = side * (puff.x * (1 + spread) + .16f * Mathf.Sin(time * .55f + phase));
                float y = puff.y * (1 - .22f * spread) + .10f * Mathf.Cos(time * .68f + phase);
                float w = .5f * puff.width * breath * (1 + .4f * spread);
                float h = .5f * puff.height * breath * (1 - .28f * spread);
                int v = i * 4;
                // Let each curl turn through the tuft, without moving the actual pickup.
                float roll = wisp ? .29f * Mathf.Sin(time * .94f + phase) : 0;
                var centre = new Vector3(x, y, wisp ? .30f * Mathf.Cos(time * .94f + phase) : 0);
                var across = new Vector3(w, w * roll, 0);
                var rise = new Vector3(-h * roll, h, 0);
                fog.vertices[v]     = centre - across - rise;
                fog.vertices[v + 1] = centre - across + rise;
                fog.vertices[v + 2] = centre + across + rise;
                fog.vertices[v + 3] = centre + across - rise;
            }
            fog.mesh.vertices = fog.vertices;
            fog.mesh.RecalculateBounds();
        }

        public void EntranceFog(Vector3 guardian, Vector3 cameraForward, float landed)
        {
            // 建议：入场雾退后 3 米，左右隔 2 米，落地时回到命中位置。
            var behind = Vector3.ProjectOnPlane(cameraForward, Vector3.up).normalized;
            var side = Vector3.Cross(Vector3.up, behind);
            for (int i = 0; i < fogViews.Count; i++)
            {
                var fog = fogViews[i];
                var bank = guardian + behind * 3 + side * ((i - 1) * 2f);
                fog.renderer.transform.position = Vector3.Lerp(bank, W(fog.body.p, .94f), landed);
            }
        }

        public void BreakFog(GaleBody cloud)
        {
            foreach (var fog in fogViews)
                if (fog.body == cloud && fog.brokenAt < 0)
                {
                    // 12-13 (QW, owner feedback): Fog breakup follows the same paint clock as the impact.
                    fog.brokenAt = fx.Clock;
                    FogCount--;
                    // 12-13 (QX, battle 2.0): The guardian feels each broken mask. The last one knocks it off balance. 建议
                    foreach (var guardian in pets)
                        if (guardian.boss)
                        {
                            var away = Vector3.ProjectOnPlane(guardian.holder.position - W(cloud.p), Vector3.up);
                    // 12-13 (QX-A r3): Bubble shows the daze only once its last veil breaks in replay.
                    guardian.revealedDaze = FogCount == 0;
                            React(guardian, away, FogCount == 0 ? .35f : .23f, true, FogCount == 0);
                            if (FogCount == 0) (runner ?? shooter)?.tin?.Cheer();
                            break;
                        }
                    return;
                }
        }

        void UpdateFog(Camera cam, float time)
        {
            for (int i = fogViews.Count - 1; i >= 0; i--)
            {
                var fog = fogViews[i];
                if (fog.body.kind == "wisp")
                {
                    bool there = fog.renderer.enabled && fog.renderer.gameObject.activeSelf; var foot = fog.renderer.transform.position - Vector3.up * .31f;
                    if (!there) { if (fog.sprite != 0) fx.Dismiss(fog.sprite); fog.sprite = 0; continue; }
                    if (fog.sprite != 0 && (fog.seat - foot).sqrMagnitude > 1e-4f) { fx.Dismiss(fog.sprite); fog.sprite = 0; }
                    if (fog.sprite == 0) { fog.seat = foot; fog.sprite = fx.Sprite(foot, 3.8f * fog.body.r); }
                    continue;
                }
                // 12-13 (QX-A r3): Sleeping veil slots cost no per-frame mesh uploads.
                if (!fog.renderer.enabled) continue;
                float spread = 0;
                if (fog.brokenAt >= 0)
                {
                    spread = (time - fog.brokenAt) / FogBreakDuration;
                    if (spread >= 1)
                    {
                        // 12-12 (QR, review round 9): Retire the existing wreath with its arena instead of destroying an object on break. 建议
                        fog.renderer.enabled = false;
                        continue;
                    }
                    var ink = FogInk;
                    ink.a *= Mathf.SmoothStep(1, 0, spread);
                    PropFx.Tint(fog.renderer, ink);
                }
                if (cam) fog.renderer.transform.rotation = cam.transform.rotation;
                ShapeFog(fog, time, spread);
            }
        }

        // 12-12 (QR, review round 9): The shared band starts at the actual model on the first replay frame, including a partner's relay. 建议
        public void Trail(PetView v, bool on, Color tint)
        {
            if (v == null || !v.jelly) return;
            // 12-13 (QW, owner feedback): A receiver can slide along its recorded path without becoming a runner. 建议
            if (on)
            {
                runner = v;
                // 12-13 (QX, battle 2.0): Start the closed-tin trail on the bowl instead of the standing animal. 建议
                v.tail.Start(v.jelly.position + Vector3.up * ((v.tin == null ? v.height : v.DisplayHeight) * .41f), fx.Clock);
            }
            // 12-12 (QT, precision round): A relay only remembers who passed to it during the current replay.
            else
            {
                if (runner == v) runner = null;
                v.tail.live = false; v.relayFrom = null;
            }
        }

        // 12-13 (QW, owner feedback): Unwind the press in three replay frames without feeding it into the trio lens. 建议
        internal const float ContactEase = .10f;
        // 12-13 (QW, owner feedback): Fit a narrower flank than crown after ordinary avoidance, before locking the pair. 建议
        void CloseContact(Camera cam, PetView target)
        {
            var source = target.struckBy;
            if (source == null || !source.jelly || target.holdUntil <= target.hitAt || target.locked || source.locked ||
                target.radius <= 0 || source.radius <= 0) return;
            float squeeze = Mathf.SmoothStep(1, 0, (fx.Beat - target.holdUntil) / ContactEase);
            if (squeeze <= 0) return;
            var a = fx.BodyPixel(cam, source, out float ha);
            var b = fx.BodyPixel(cam, target, out float hb);
            if (a.z <= 0 || b.z <= 0) return;
            Vector2 gap = b - a;
            // Two closed tins touch at the rims. Pulling their centres together like soft coats merges both lids.
            float flank = source.tin != null && target.tin != null ? .41f : .25f;
            float span = new Vector2(gap.x / flank, gap.y / .39f).magnitude;
            if (span <= ha + hb) return;
            var step = gap * (squeeze * (1 - (ha + hb) / span));
            float share = source.boss ? 1 : target.boss || source.foe != target.foe ? 0 : .5f;
            if (share > 0) Slide(target, -step * share);
            if (share < 1) Slide(source, step * (1 - share));

            // 12-13 (QW, owner feedback): Move only the visible spring on its own height plane. Keep the rim and rock exclusions. 建议
            void Slide(PetView pet, Vector2 offset)
            {
                var origin = pet.Torso;
                var ray = cam.ScreenPointToRay(cam.WorldToScreenPoint(origin) + (Vector3)offset);
                if (ray.direction.y >= 0) return;
                pet.jelly.position += ray.GetPoint((origin.y - ray.origin.y) / ray.direction.y) - origin;
                Constrain(pet);
            }
        }

        // 12-06 (GaleFx): the kick-off: a ring of wind and dust under the feet, opposite the launch direction
        // 12-13 (QW, owner feedback): Keep pull strength after HideAim resets the ring. 建议
        public void LaunchFx(PetView v, GV dir, float power = 1)
        {
            if (v == null || !v.holder) return;
            // 12-13 (QW, owner feedback): Never finish a missed crouch after release, including a direct Fire.
            v.pull = 0; v.charging = false;
            Face(v, dir);
            // 12-13 (QW, owner feedback): Pass the force to paint only.
            fx.Launch(v, Dir(dir), Mathf.Clamp01(power));
        }

        // world direction of a field direction
        public Vector3 Dir(GV d) { var w = W(d) - W(new GV(0, 0)); w.y = 0; return w.sqrMagnitude > 1e-8f ? w.normalized : Vector3.forward; }

        public void LitTrail(PetView pet)
        {
            // 12-12 (QR, review round 9): A lit party member drops one large glint rather than starting another emitter. 建议
            fx.Scatter(Brush.Star, pet.jelly.position + Vector3.up * .38f, 1, .34f, .47f, PropFx.Cream);
        }

        void BuildWindRibbon(float radius, List<(Vector3 at, float reach)> keepClear)
        {
            var go = new GameObject("wind ribbon");
            go.transform.SetParent(transform, false);
            const int seg = 72;
            var verts = new Vector3[(seg + 1) * 2];
            var uvs = new Vector2[verts.Length];
            var hide = new Vector2[verts.Length];
            var tris = new int[seg * 6];
            for (int i = 0; i <= seg; i++)
            {
                float u = i / (float)seg, a = u * Mathf.PI * 2f;
                float wave = .045f * Mathf.Sin(a * 5f);
                float rIn = radius - .09f + wave, rOut = radius + .20f + wave;
                var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                verts[i * 2] = dir * rIn + Vector3.up * (.06f + .03f * Mathf.Sin(a * 3f));
                verts[i * 2 + 1] = dir * rOut + Vector3.up * (.13f + .03f * Mathf.Cos(a * 4f));
                uvs[i * 2] = new Vector2(0, u * 4f);
                uvs[i * 2 + 1] = new Vector2(1, u * 4f);
                // 12-12 (QS, review round 10): Feather the decorative wind strokes at the beds and over narrow bites in the turf. 建议
                for (int side = 0; side < 2; side++)
                {
                    var p = verts[i * 2 + side]; float gap = 99;
                    foreach (var (at, reach) in keepClear) gap = Mathf.Min(gap, new Vector2(p.x - at.x, p.z - at.z).magnitude - reach);
                    float turf = terrain.GrassAt(terrain.Cols * .5f + p.x, terrain.Rows * .5f - p.z);
                    hide[i * 2 + side] = new Vector2(1 - turf * Mathf.SmoothStep(0, 1, gap / .45f), 0);
                }
                if (i == seg) continue;
                int b = i * 2, k = i * 6;
                tris[k] = b; tris[k + 1] = b + 2; tris[k + 2] = b + 1;
                tris[k + 3] = b + 1; tris[k + 4] = b + 2; tris[k + 5] = b + 3;
            }
            var mesh = new Mesh { name = "wind ribbon" };
            mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetUVs(1, hide); mesh.SetTriangles(tris, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            arenaOwned.Add(mesh);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            ribbonRenderer = go.AddComponent<MeshRenderer>();
            var wShader = Shader.Find("Lingmu/FountainWater");
            if (wShader)
            {
                ribbonMat = new Material(wShader) { name = "wind ribbon mat" };
                // QO: warm white instead of a cool blue-white (it read as a debug wire on the lime turf), a little fainter 建议
                ribbonMat.SetColor("_ShallowColor", new Color(0.98f, 0.96f, 0.90f, 0.21f));
                ribbonMat.SetColor("_HighlightColor", new Color(1.0f, 0.97f, 0.89f, 0.44f));
                ribbonMat.SetFloat("_ScrollSpeed", 0.9f);
                ribbonMat.SetFloat("_Strokes", 1);   // 12-08 (QP): tapered brush strokes, not parallel lanes
                ribbonMat.SetFloat("_EndFade", 0);   // 12-06: the whole ring, not one quarter of it (GPT review: "a white sweep along the empty edge")
                arenaOwned.Add(ribbonMat);
                ribbonRenderer.sharedMaterial = ribbonMat;
            }
            else ribbonRenderer.sharedMaterial = PropFx.Ink("white");
            ribbonRenderer.shadowCastingMode = ShadowCastingMode.Off;
            ribbonRenderer.receiveShadows = false;
        }

        // 12-12 (QR, review round 9): Each bank uses the recorded contact point. The nearest existing post reacts to a rim contact. 建议
        internal void Bank(GaleHit h, float hard)
        {
            var hit = W(h.at);
            if (h.kind == "rock") KnockRock(h.index, .06f + .085f * hard);
            // 12-13 (QX, battle 2.0): Impact is on the rim of the cap. 建议
            else if (h.kind == "bumper")
            {
                KnockRock(capStart + h.index, .24f + .14f * hard);
                fx.Bumper(W(h.at, .7f * Gale.BumperR), Dir(h.normal), h.speed);
                return;
            }
            else garden.Flap(hit, hard);
            fx.Bank(hit, Dir(h.normal), hard);
        }

        // 12-12 (QR, review round 9): Share a single direction and strength between grass, cloud drift, pennants and pollen. 建议
        public void SetWind(GV wind)
        {
            var d = wind.Norm; float s = wind.Len;
            windDrift = new Vector3(wind.x, 0, wind.y);
            // 12-12 (QR, review round 9): Cloud UVs are arena-local, while particles and grass use the rotated wind. 建议
            if (cloudFloor) cloudFloor.SetWind(new Vector2(wind.x, wind.y));
            var worldWind = transform.TransformDirection(new Vector3(d.x, 0, d.y));
            WindField.Set(new Vector2(worldWind.x, worldWind.z), .05f + .03f * s, 1.6f + .5f * s);
            // 12-12 (QR, review round 9): Preserve wind magnitude for cross-field travel and normalize it only for the density blend. 建议
            fx.wind = worldWind * s;
            fx.strength = Mathf.InverseLerp(Gale.WindMin, Gale.WindMax, s);
        }

        // 12-12 (QT, precision round): Respect motion changes made in phone settings during a battle.
        void OnApplicationFocus(bool focused) { if (focused) fx?.ReadMotion(); }

        void OnDestroy()
        {
            WindField.Clear();
            foreach (var o in arenaOwned) if (o) Destroy(o);
            arenaOwned.Clear();
        }

        // 12-12 (QR, review round 9): Ease both sides of contact over 80 ms 建议
        const float GapEase = .08f;
        // 12-12 (QR, review round 9): Step all arena visuals here so coroutine captures need no LateUpdate or extra render pass. 建议
        void Update()
        {
            var cam = Camera.main;
            // 12-12 (QT, precision round): Resolve the battle camera before the visible contact and head projections.
            fx.Advance(cam, pets);
            // 12-13 (QW, owner feedback): Run the spring and gestures on replay time. Limit long steps for stability. 建议
            float dt = Mathf.Min(fx.Delta, .08f);
            float frames = dt * 30;
            // 12-12 (QT, precision round): Thaw only the struck pair. A relay can move its logical holder during the hold. Ease the visible gap away. 建议
            pets.RemoveAll(p => p == null || !p.holder);
            // 12-13 (QW, owner feedback): Look up from the aim ring when a wild pet prepares to charge.
            PetView focus = runner ?? shooter;
            if (battleTower)
            {
                Vector4 tin = Vector4.zero;
                if (focus != null && focus.jelly && focus.tin != null)
                {
                    var c = focus.jelly.position + Vector3.up * .41f;
                    tin = new Vector4(c.x, c.y, c.z, .82f);
                }
                battleTower.SetTinSight(tin);
            }
            foreach (var p in pets) if (p.charging && p.holder.gameObject.activeInHierarchy) focus = p;
            float release = Mathf.Exp(-2f * dt / GapEase);
            foreach (var p in pets)
            {
                if (!p.jelly || !p.holder.gameObject.activeInHierarchy) continue;
                // 12-13 (QX, battle 2.0): Hold the hinge, the rider and both spring roots on the same impact pose.
                if (p.locked)
                {
                    // 12-13 (QW, owner feedback): Readback time must not thaw frozen feet.
                    if (fx.Beat < p.holdUntil) continue;
                    p.locked = false;
                    // 12-13 (QW, owner feedback): Keep the pre-contact setback. The temporary squeeze unwinds separately.
                    p.jelly.localRotation = Quaternion.Inverse(p.holder.rotation) * p.frozenFacing;
                }
                // 12-13 (QW, owner feedback): Scale the animated take once, alongside the released recoil and local slow motion. 建议
                // 12-13 (QX, battle 2.0): Recoil keeps a longer follow-through than the spark, even on a slow capture. 建议
                if (p.hitAge < 12 && p.hitFrame != Time.frameCount) p.hitAge += frames;
                if (p.startle < 9) p.startle += frames;
                if (p.reaction > 0) Settle(p, dt);
                Prepare(p, frames);
                Stride(p, dt);
                // 12-13 (QX-A r3): A tucked rig is inactive until the next peek.
                if (p.anim && p.anim.isActiveAndEnabled) p.anim.speed = p.playback * fx.Rate;
                Watch(p, focus, dt);
                // 12-13 (QX, battle 2.0): Resolve eyes and aim while the visible body still shares the frame's actor.
                p.tin?.Tick(dt, cam, focus);
                Expression(p, dt);
                Wobble(p, dt);
                // 12-12 (QT, precision round): Add the last few centimetres of breathing room as the runner comes to rest. 建议
                p.clearance = Mathf.MoveTowards(p.clearance, p.gait <= Gale.StopSpeed ? .0175f : 0, .0175f * dt / GapEase);
                p.setback *= release;
            }
            PlacePets(cam);
            // 12-13 (QW, owner feedback): Keep rock recoil, glyphs and breakup in sync.
            float t = fx.Clock;
            for (int i = 0; i < rockViews.Count; i++)
            {
                if (!rockViews[i].t || (rockSquish[i] == 0 && rockVel[i] == 0)) continue;
                float w = 2 * Mathf.PI * 5.5f;   // 建议: stone is stiffer than a pet
                // 12-07: one step per frame went unstable once a frame took longer than ~1/21 s (w·dt past ~1.7): the rocks'
                // scale grew to millions ("Invalid worldAABB" in the suites). Small sub-steps like Wobble, and a clamp.
                int n = Mathf.CeilToInt(w * dt / .25f); float h = dt / Mathf.Max(n, 1);
                for (int k = 0; k < n; k++)
                {
                    rockVel[i] += (-w * w * rockSquish[i] - 2 * .18f * w * rockVel[i]) * h;
                    rockSquish[i] += rockVel[i] * h;
                }
                rockSquish[i] = Mathf.Clamp(rockSquish[i], -.35f, .35f);
                if (Mathf.Abs(rockSquish[i]) < 1e-4f && Mathf.Abs(rockVel[i]) < 1e-3f) rockSquish[i] = rockVel[i] = 0;
                float q = rockSquish[i];
                // 12-12 (QT, precision round): Limit lateral bulge so the fitted 96% envelope stays inside the rule circle at peak rebound. 建议
                float width = 1 + Mathf.Min(.04f, q * .5f);
                rockViews[i].t.localScale = Vector3.Scale(rockViews[i].scale, new Vector3(width, 1 - q, width));
            }
            UpdateFog(cam, t);
            if (!cam) return;
            // 12-12 (QR, review round 9): Pet-bound effects now follow the resolved pose in PlacePets.
            if (beamRenderer) PropFx.Tint(beamRenderer, new Color(1, 1, 1, .925f + .075f * Mathf.Sin(t * (2f * Mathf.PI / 3f))));
            for (int i = 0; i < islets.Length; i++)
            {
                var (isle, at, turn) = islets[i]; if (!isle) continue;
                float swing = t * (.42f + .05f * i) + i * 1.9f;
                isle.localPosition = at + Vector3.up * (.13f * Mathf.Sin(swing)); isle.localRotation = turn * Quaternion.Euler(.9f * Mathf.Sin(swing * .73f), 0, .8f * Mathf.Cos(swing * .61f));
            }
            for (int i = 0; i < cloudBands.Length; i++)
            {
                var cloud = cloudBands[i];
                var p = cloud.localPosition + windDrift * ((.06f + i * .025f) * Time.deltaTime);
                p.x = Mathf.Repeat(p.x + 18, 36) - 18; p.z = Mathf.Repeat(p.z + 18, 36) - 18;
                cloud.localPosition = p; cloud.rotation = cam.transform.rotation;
            }
            // 12-12 (QT, precision round): Keep the static dots cached and follow each visible head as it leans or steps away. 建议
            if (activeMarks.Count > 0)
                foreach (var pet in pets)
                    if (pet.aimMark && pet.aimMark.gameObject.activeSelf)
                        pet.aimMark.transform.position = AimAnchor(pet, cam);
            float breathe = .66f * (1 + .09f * Mathf.Sin(t * 6.3f));
            foreach (var mark in heartMarks) if (mark) mark.transform.localScale = Vector3.one * breathe;
        }

        // ---- pets ----
        // 12-13 (QW, owner feedback): The optional visual key (evolved skin) never replaces species, radii or rules.
        public PetView Spawn(string species, GV at, GV facing, bool boss = false, string skinKey = null)
        {
            var holder = new GameObject("pet " + species).transform; holder.SetParent(transform, false);
            holder.position = W(at);
            float h = PetHeight * (species is "starbear" or "shark" ? 1.1f : 1f);
            if (boss) h *= Gale.BossR / Gale.PetR;
            // 12-13 (QW-V round 2): An evolved skin stands a little taller for its crest and plumes. Rules radii are unchanged. 建议
            float evoScale = !boss && skinKey == "pet_" + species + "_evolved" ? species switch
            {
                "fox" => 1.06f, "pup" => 1.05f, "acorn" => 1.04f, "shark" => 1.05f, "starbear" => 1.08f, "shadecat" => 1.03f, _ => 1f
            } : 1f;
            h *= evoScale;
            // 12-12 (QS, review round 10): Scale the artwork before fitting the fur and measuring the bounds. Leave gesture and camera heights alone.
            var v = new PetView { holder = holder, species = species, height = h, boss = boss, lastPos = holder.position };
            bool winged = boss && ModelLibrary.HasModel("boss_guardian");
            var model = ModelLibrary.Place(winged ? "boss_guardian" : skinKey ?? "pet_" + species, holder, holder.position,
                winged ? GuardianSpan : v.DisplayHeight, !winged, holder.eulerAngles.y).transform;
            if (winged) v.height = ModelLibrary.Bounds(model.gameObject).size.y;
            v.stride = model.localScale.y * (PetClips.Height(species, false) / PetClips.Body(species, false));
            var jelly = new GameObject("jelly").transform; jelly.SetParent(holder, false);
            // 12-12 (QR, review round 9): Replace the model's LateUpdate blob with a pooled ground wash that stays on the turf through jumps. 建议
            // 12-12 (QT, precision round): The arena supplies its own level ground and shadow. The exploration ground probe runs after capture.
            if (model.TryGetComponent<ContactShadow>(out var blob)) blob.Remove();
            if (model.TryGetComponent<GroundContact>(out var ground)) ground.enabled = false;
            model.SetParent(jelly, true);
            // 12-12 (QT, precision round): Resolve the authored skin and probes before adding any split-mesh overlay.
            v.model = model; v.jelly = jelly;
            v.skin = model.GetComponentInChildren<SkinnedMeshRenderer>();
            v.anim = model.GetComponentInChildren<Animator>();
            // The battle camera takes over from the island. Let the rig settle before LateUpdate,
            // including when the skinned renderer has just entered the new camera's view.
            if (v.anim) v.anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            // 12-13 (QW, owner feedback): Stagger the breath without drawing from gameplay random. The guardian keeps its authored wing beat. 建议
            v.phase = pets.Count * 2.4f;
            v.cadence = boss ? .72f : species switch
            {
                "pup" => 1.18f, "acorn" => 1.09f, "shadecat" => .92f,
                "shark" => 1.04f, "starbear" => .82f, _ => 1
            };
            v.fitted = model.localPosition;
            // 12-13 (QX, battle 2.0): Cache the fallback eye switch and the same species temperament used by Gale.
            v.eyes = model.GetComponent<Blink>();
            v.shy = !boss && Stealth.TemperOf(species) == "shy";
            if (model.TryGetComponent<SpringBones>(out var soft)) soft.BindArena(v);
            else if (winged && v.anim) model.gameObject.AddComponent<SpringBones>().BindArena(v);
            // 12-13 (QX-A r3): BindArena has now installed the facial driver.
            v.life = model.GetComponent<PetLife>();
            // 12-12 (QT, precision round): Measure the fitted rest mesh once before animation, LOD overlays or the first recoil.
            v.modelScale = model.localScale;
            // 12-13 (QX, battle 2.0): FBX axes vary. Cache which imported scale axis controls the upright silhouette.
            var up = Quaternion.Inverse(model.localRotation) * Vector3.up;
            v.modelUp = Vector3.Scale(up, up);
            if (v.skin && v.skin.sharedMesh && !boss)
            {
                MeasurePet(v);
                // 12-13 (QW-V round 2): Keep the base avoidance radius under the taller evolved art.
                v.coat /= evoScale;
            }
            pets.Add(v);
            if (boss)
            {
                v.circleScale = 1.45f;
                // One baked-in probe for the guardian. Its lamp-facing normals pick up amber even on the night rig.
                var probe = RenderSettings.ambientProbe;
                // 12-12 (QS, review round 10): Keep the lantern facing the measured centre of the winged model. 建议
                probe.AddDirectionalLight((W(Gale.BeamApex, LampHeight) - W(at, v.height * .5f)).normalized, new Color(1, .63f, .31f), 1.35f);
                var probes = new[] { probe }; var paint = new MaterialPropertyBlock();
                foreach (var r in model.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    r.lightProbeUsage = LightProbeUsage.CustomProvided;
                    r.GetPropertyBlock(paint); paint.CopySHCoefficientArraysFrom(probes);
                    // 12-12 (QS, review round 10): Keep a little definition inside the guardian's existing amber edge through the mist. 建议
                    paint.SetFloat("_OutlineFogKeep", .52f);
                    paint.SetColor("_RimColor", new Color(1, .76f, .47f)); paint.SetFloat("_Rim", .60f);
                    paint.SetColor("_EmissiveRim", new Color(.11f, .065f, .028f)); paint.SetFloat("_AlwaysRim", .55f);
                    r.SetPropertyBlock(paint);
                }
            }
            // 12-12 (QR, review round 9): A restrained warm directional term in the existing probe gives plush an upper-left key without a real light. 建议
            else
            {
                var probe = RenderSettings.ambientProbe;
                probe.AddDirectionalLight(transform.TransformDirection(new Vector3(.16f, .83f, -.54f)).normalized,
                    new Color(1, .86f, .72f), .28f);
                // 12-12 (QS, review round 10): The near and far coats inherit the same inward contour. Separate the face from the tail without extrusion. 建议
                v.circleScale = PetScale;
                var probes = new[] { probe }; var paint = new MaterialPropertyBlock();
                foreach (var r in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    r.lightProbeUsage = LightProbeUsage.CustomProvided;
                    r.GetPropertyBlock(paint); paint.CopySHCoefficientArraysFrom(probes);
                    paint.SetFloat("_OutlineFogKeep", .76f);
                    paint.SetFloat("_Dorsal", .45f);
                    paint.SetFloat("_LitRim", .18f);
                    // 12-12 (QS, review round 10): Normalize the signed forward coordinate in mesh space, including each rig's imported axes. 建议
                    var forward = r.localToWorldMatrix.transpose.MultiplyVector(holder.forward);
                    var box = r.localBounds;
                    var e = Vector3.Scale(forward, box.extents);
                    float reach = Mathf.Abs(e.x) + Mathf.Abs(e.y) + Mathf.Abs(e.z);
                    if (reach > 0) paint.SetVector("_WildAxis", new Vector4(forward.x, forward.y, forward.z,
                        -Vector3.Dot(forward, box.center)) * (.7f / reach));
                    r.SetPropertyBlock(paint);
                }
            }
            if (v.anim && v.anim.runtimeAnimatorController)
            {
                v.anim.applyRootMotion = false;
                foreach (var p in v.anim.parameters) if (p.name == "Speed" && p.type == AnimatorControllerParameterType.Float) v.speedParam = true;
            }
            // 12-12 (QT, precision round): Prepare the original fitted surfaces once, including inactive LODs.
            fx.PrepareFlash(v);
            if (boss) PetClips.Guardian(v.anim, "hover");
            Face(v, facing, true);
            return v;
        }

        // 12-12 (QT, precision round): Cache the widest body point and low supporting vertices around the feet. No per-frame skin baking. 建议
        static void MeasurePet(PetView pet)
        {
            var baked = new Mesh();
            // 12-12 (QT, precision round): Match ModelLibrary.Lowest's scaled bake including rigs with a rotated importer root.
            pet.skin.BakeMesh(baked, true);
            var rig = pet.skin.transform;
            // 12-13 (QX-A r3): BakeMesh lacks inherited import scale. Fit the seat, coat and tilt supports in the same space.
            var toSeat = pet.jelly.worldToLocalMatrix * Matrix4x4.TRS(rig.position, rig.rotation, rig.lossyScale);
            var verts = baked.vertices;
            Destroy(baked);
            // 12-12 (QT, precision round): The lowest level vertex can be different from all eight leaning toe tips. 建议
            // 12-13 (QX, battle 2.0): Keep import scale and origin in the fit. One long plume must not dictate the width. 建议
            float widest = 0, low = float.MaxValue;
            for (int i = 0; i < verts.Length; i++)
            {
                // 12-13 (QX-A r3): Apply the rig matrix once, before the support sample loop.
                var v = verts[i] = toSeat.MultiplyPoint3x4(verts[i]);
                if (v.y < low) { low = v.y; pet.soles[0] = v; }
                widest = Mathf.Max(widest, v.x * v.x + v.z * v.z);
                if (i == 0) pet.tinBounds = new Bounds(v, Vector3.zero);
                else pet.tinBounds.Encapsulate(v);
            }
            pet.coat = Mathf.Sqrt(widest);
            // 12-12 (QT, precision round): Fit the tilt supports once, in the same local coordinates as the upright paw. 建议
            for (int i = 1; i < pet.soles.Length; i++)
            {
                float a = i * (2 * Mathf.PI / (pet.soles.Length - 1));
                var downhill = new Vector3(.25f * Mathf.Cos(a), -1, .25f * Mathf.Sin(a));
                float best = float.NegativeInfinity;
                foreach (var v in verts)
                {
                    float score = Vector3.Dot(v, downhill);
                    if (score <= best) continue;
                    best = score;
                    pet.soles[i] = v;
                }
            }
        }

        public static void Face(PetView v, GV dir, bool snap = false)
        {
            // 12-12 (QT, precision round): Only the initial placement snaps. Remember turns during hit-stop without rotating a held skeleton. 建议
            if (dir.Len2 < 1e-4f) return;
            v.facing = Quaternion.Euler(0, Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg, 0);
            if (snap && !v.foe && !v.locked) v.holder.localRotation = v.facing;
        }

        // move a pet to a field position this frame: faces where it goes, runs with its feet keeping pace, stretches a little
        public void Move(PetView v, GV p, float speed, GV dir)
        {
            v.holder.position = W(p);
            // 12-13 (QW, owner feedback): Slide() supplies reverse velocity for passive bodies. Neither it nor a rim deflection is a facing command. 建议
            if (runner != null && !v.tail.live) { v.gait = 0; return; }
            if (speed > .2f) Face(v, dir);
            // 12-12 (QT, precision round): Cache the motion target even during contact. Ease the gait and spine once per Update.
            v.gait = speed;
        }

        public static void Rest(PetView v)
        {
            // 12-12 (QT, precision round): Cancel the stride without unlocking the skeleton or overwriting an active emote.
            v.gait = 0;
        }

        // 12-12 (QT, precision round): Ease into travel and recover over a few frames without breaking the Move blend tree. 建议
        static void Stride(PetView v, float dt)
        {
            // 12-12 (QT, precision round): Replay and input can request a turn twice in one frame. Apply it only once before seating the paws. 建议
            if (v.holder.localRotation != v.facing)
                v.holder.localRotation = Quaternion.Slerp(v.holder.localRotation, v.facing, 1 - Mathf.Exp(-14 * dt));
            // 12-13 (QW, owner feedback): Bank towards the turn, then plant the forepaws on abrupt stops or slow deceleration. 建议
            float yaw = Mathf.DeltaAngle(v.holder.localEulerAngles.y, v.facing.eulerAngles.y);
            float bank = Mathf.Clamp(-yaw * .38f, -14, 14) * Mathf.InverseLerp(.4f, 4, v.gait);
            v.bank = Mathf.Lerp(v.bank, bank, 1 - Mathf.Exp(-15 * dt));
            // 12-13 (QW, owner feedback): Drive the run and stretch from the first moving sample.
            float prior = v.drive;
            float gait = v.gait;
            v.drive = gait <= PetClips.Stopped ? 0 : Mathf.MoveTowards(prior, gait, dt * 96);
            v.brake = Mathf.MoveTowards(v.brake, 0, dt / .24f);
            if (prior > v.drive && v.drive < 1.4f && prior >= 1.4f)
                v.brake = Mathf.Clamp01(.55f + (prior - v.drive) * .18f);
            // 12-13 (QX-A r3): Never query state on an inactive seated animator.
            if (v.speedParam && v.anim.isActiveAndEnabled && v.reaction <= 0)
            {
                // 12-13 (QW, owner feedback): Match the field's contact speed without changing the replay velocity. 建议
                // 12-13 (QX, battle 2.0): A tucked pet keeps its idle and reaction clips.
                var (param, rate) = PetClips.GroundStride(v.species, v.tin != null ? 0 : Mathf.Min(v.drive, 6f), v.stride, v.anim.GetFloat(PetClips.SpeedId));
                // 12-13 (QW, owner feedback): Finish the walking blend on the same sample as the recorded stop. 建议
                float value = param == 0 ? 0 : Mathf.MoveTowards(v.anim.GetFloat(PetClips.SpeedId), param, dt * 12);
                v.anim.SetFloat(PetClips.SpeedId, value);
                // 12-13 (QW, owner feedback): An emote keeps its own tempo while the travel tree prepares for the return. 建议
                var state = v.anim.IsInTransition(0) ? v.anim.GetNextAnimatorStateInfo(0) : v.anim.GetCurrentAnimatorStateInfo(0);
                // 12-13 (QW, owner feedback): Update applies playback after the gesture and replay rate are both known. 建议
                v.playback = state.shortNameHash == PetClips.MoveId ? rate : 1;
            }
            // 12-13 (QW, owner feedback): Lengthen along the advancing pet's forward axis on the first travelling frames. 建议
            v.stretch = Mathf.MoveTowards(v.stretch, Mathf.Clamp01(gait / 12f) * .16f, dt * 3);
            // 12-13 (QW, owner feedback): Lean into the velocity, easing out of the dash as the supporting paw arrives. 建议
            v.lean = Mathf.MoveTowards(v.lean, Mathf.SmoothStep(0, 15, v.drive / 9), dt * 135);
        }

        // ---- QB-3 / QB-4: the soft body ----
        readonly List<PetView> pets = new List<PetView>();
        const float TwirlTime = .5f;

        // A knock along a world direction: the body squashes along it and rings back. `amount` is the peak compression
        // (.1 a tap, .3 a hard knock); `up` lifts the body off the ground for a small bounce, in metres.
        public static void Bump(PetView v, Vector3 along, float amount, float up = 0)
        {
            if (v == null || !v.jelly) return;
            float w = Omega(v);
            if (v.boss) { amount *= .45f; up *= .3f; }
            along.y = 0;
            // 12-13 (QW, owner feedback): Pass the launch spring through even when there was no drag.
            if (along.sqrMagnitude > 1e-6f)
            {
                // 12-13 (QW, owner feedback): The rule normal points from receiver to hitter. Save it before either body moves again.
                v.impactNormal = -along.normalized;
                var local = v.holder.InverseTransformDirection(along.normalized);
                v.squishVel += new Vector3(local.x * local.x, 0, local.z * local.z) * (amount * w);
            }
            else v.squishVel.y += amount * w;
            if (up > 0) v.hopVel = Mathf.Max(v.hopVel, Mathf.Sqrt(2 * HopGravity * up));
        }

        // stand tall first, then sink (a settling sigh); negative = squash first
        public static void Sigh(PetView v, float amount) { if (v != null && v.jelly) v.squishVel.y -= amount * Omega(v); }

        public static void Twirl(PetView v) { if (v != null && v.jelly && !v.boss && v.twirlCool <= 0) { v.twirl = TwirlTime; v.twirlCool = .9f; } }
        // 12-13 (QX-A r3): The guardian uses its own hover rig with the same timed stagger.
        public static void Dizzy(PetView v, float seconds) { if (v != null && v.jelly) v.dizzy = Mathf.Max(v.dizzy, seconds); }

        // 建议: a pet rings at 4.2 Hz, the big guardian at 2.4 Hz
        static float Omega(PetView v) => 2 * Mathf.PI * (v.boss ? 2.4f : 4.2f);
        const float HopGravity = 22f;   // 建议: snappier than real gravity, so a bounce is quick and light

        // 12-13 (QW, owner feedback): Charge only under the finger. A real crouch can unwind while already moving. 建议
        static void Prepare(PetView p, float frames)
        {
            p.windUp = p.charging ? Mathf.Min(1, p.windUp + Mathf.Min(.5f, frames * .25f))
                                  : Mathf.Max(0, p.windUp - frames * .5f);
            // 12-13 (QW, owner feedback): A tentative pull barely lowers the shoulders. A full pull sinks into the paws. 建议
            float tension = p.charging && p.pull > 0 ? .50f + .85f * p.pull : 1;
            p.crouch = Mathf.SmoothStep(0, 1, p.windUp) * tension;
        }

        // 12-13 (QX, battle 2.0): Leave attack, snack, capture and guardian takes alone. A mood owns only the quiet loop. 建议
        static readonly int HoverId = Animator.StringToHash("hover"), HappyId = Animator.StringToHash("idle_happy");
        // 12-13 (QX-A r3): A completed, tagged contact can blend straight from its take into the current mood.
        static void IdleTake(PetView p, ref bool quiet, bool recovered = false)
        {
            p.leap = p.coil = 0;
            var an = p.anim;
            if (!an || !an.isActiveAndEnabled || !an.runtimeAnimatorController) return;
            var state = an.IsInTransition(0) ? an.GetNextAnimatorStateInfo(0) : an.GetCurrentAnimatorStateInfo(0);
            int hash = state.shortNameHash;
            bool ours = p.idleHash != 0 && hash == p.idleHash;
            if (!quiet)
            {
                if (ours && (p.charging || p.gait > PetClips.Stopped)) BackToMove(p);
                return;
            }
            if (!recovered && !ours && hash != PetClips.MoveId && hash != HoverId)
            {
                if (p.tin == null || !state.loop) quiet = false;
                return;
            }
            if (!p.foe) return;
            if (p.Wild && hash == HappyId && p.Mood >= 2)
            {
                // The FBX lifts all paws twice per loop. Centre the short airborne arc on
                // those authored accents (tools/blender/qxc_motion.py), including slow replay.
                float first = p.species switch
                {
                    "pup" => .21f, "acorn" => .17f, "shadecat" => .41f,
                    "shark" => .36f, "starbear" => .31f, _ => .27f
                };
                float t = Mathf.Repeat(state.normalizedTime, 1);
                float second = .57f + .43f * first;
                float seconds = (t - (t < (first + second) * .5f ? first : second)) * state.length;
                // Use the same gravity for both accents. Load before toe-off, flex on landing.
                float flight = Mathf.Sqrt(2 * HopHeight(p) / HopGravity);
                float arc = seconds / flight;
                p.leap = Mathf.Max(0, 1 - arc * arc);
                float fold = seconds < 0 ? (seconds + flight + .075f) / .15f
                                         : (seconds - flight - .055f) / .11f;
                p.coil = Mathf.SmoothStep(1, 0, Mathf.Abs(fold));
            }
            // 12-13 (QX, battle 2.0): Alternate temperament and tension on long waits. Calm thresholds always win immediately. 建议
            string act = p.Mood switch
            {
                0 when Mathf.Sin(p.phase * .24f) > 0 => p.shy ? "idle_shy" : "idle_bold",
                0 => "idle_tense",
                1 => "idle_soft",
                _ => "idle_happy"
            };
            string clip = PetClips.State(an, act);
            if (clip == null && p.Mood == 0) clip = PetClips.State(an, "idle_tense") ??
                PetClips.State(an, p.shy ? "idle_shy" : "idle_bold");
            if (clip == null)
            {
                if (ours) BackToMove(p);
                return;
            }
            p.idleHash = Animator.StringToHash(clip);
            if (hash != p.idleHash) an.CrossFadeInFixedTime(p.idleHash, .25f, 0, 0);
        }

        // 12-13 (QX, battle 2.0): Blink supplies a squint on existing skins. Release only this arena's own override. 建议
        static void Expression(PetView p, float dt)
        {
            p.shutEyes = Mathf.Max(0, p.shutEyes - dt);
            // 12-13 (QX-A r3): Blink.Hold would obscure the expressive face texture on a seated friend.
            if (!p.eyes || p.tin != null && p.life) return;
            bool closed = p.shutEyes > 0 || p.brace > .65f ||
                (p.foe && p.happy * p.idle > .9f && Mathf.Sin(p.phase * .7f) > .986f);
            if (closed && !p.eyes.Hold) { p.blinking = true; p.eyes.Hold = true; }
            else if (!closed && p.blinking) { p.blinking = false; p.eyes.Hold = false; }
        }

        // 12-13 (QX, battle 2.0): The visible mood eases over a quarter-second. Step only on the artwork, never the replay holder. 建议
        void Watch(PetView p, PetView focus, float dt)
        {
            bool quiet = !p.tail.live && !p.charging && p.gait <= PetClips.Stopped && p.reaction <= 0 &&
                p.hitAge >= 8 && p.crouch == 0 && p.hop <= 0 && p.twirl <= 0 && p.dizzy <= 0;
            IdleTake(p, ref quiet);
            p.soft = Mathf.MoveTowards(p.soft, p.foe && p.Mood >= 1 ? 1 : 0, dt * 4);
            p.happy = Mathf.MoveTowards(p.happy, p.foe && p.Mood >= 2 ? 1 : 0, dt * 4);
            bool incoming = p.tin != null && focus != null && focus.foe && (focus.charging || focus.tail.live) && p.dizzy <= 0;
            // 12-13 (QX-A r3): Brace once as the wild charge starts. 建议
            if (incoming && p.brace == 0) p.life?.Expression("squint", .4f);
            p.brace = Mathf.MoveTowards(p.brace, incoming ? 1 : 0, dt * 7);
            p.idle = Mathf.MoveTowards(p.idle, quiet ? 1 : 0, dt * 9);
            p.phase += dt * BreathRate * (p.foe ? p.cadence : 1);
            bool wild = p.Wild;
            if (wild)
            {
                // The countdown lingers between pulls. The preparatory paw press lasts just one beat.
                float settle = p.species switch
                {
                    "acorn" => 2.36f, "pup" => 2.12f, "shark" => 1.72f,
                    "shadecat" => 1.55f, "starbear" => 1.42f, _ => 1.9f
                };
                p.gather = Mathf.Max(0, p.gather - dt * settle);
                float windUp = Mathf.Sin(p.gather * Mathf.PI);
                float weight = p.ready ? .74f : 0;
                p.poise = Mathf.MoveTowards(p.poise, quiet && !p.revealedDaze && p.Mood < 2
                    ? Mathf.Max(weight, windUp) : 0, dt * 6);
                // A quick ear lead, a held head cock and a slower release.
                float t = Mathf.Repeat(p.phase + .9f, 9.6f);
                p.listen = Mathf.SmoothStep(0,1,(t - 1.9f) / .46f) * Mathf.SmoothStep(1,0,(t - 2.85f) / 1.48f);
                p.tilt = Mathf.Lerp(p.tilt, p.listen * (1 - p.watchPull) * (p.shy ? -12 : 9), 1 - Mathf.Exp(-dt * 8));
            }
            p.flinch = quiet && p.startle < 9 ? Mathf.Sin(Mathf.PI * Mathf.Sqrt(p.startle / 9)) : 0;
            float look = 0, pitch = 0, pull = 0;
            if (quiet && focus != null && focus != p && focus.holder && focus.holder.gameObject.activeInHierarchy)
            {
                float t = Mathf.Repeat(p.phase, 4 * Mathf.PI);
                if (wild || t < Mathf.PI || p.flinch > 0)
                {
                    var d = p.holder.InverseTransformDirection(focus.holder.position - p.holder.position);
                    // Only react to what is visible now. A charging tin draws the muzzle down
                    // and the weight back. Do not read the predicted path or the end of a shot.
                    if (wild && !focus.foe && !p.revealedDaze)
                    {
                        float distance = Mathf.Max(.6f, new Vector2(d.x, d.z).magnitude);
                        float below = .7f * (p.DisplayHeight - focus.DisplayHeight) - focus.hop;
                        pitch = Mathf.Clamp(Mathf.Atan2(below, distance) * Mathf.Rad2Deg, -10, 9);
                        if (focus.charging && p.Mood < 2) pull = focus.pull * Mathf.Lerp(1, .48f, p.soft);
                    }
                    float angle = Mathf.Atan2(d.x, Mathf.Max(.1f, d.z)) * Mathf.Rad2Deg;
                    look = wild ? Mathf.Clamp(angle * .75f, -23, 23) * (1 - .48f * p.listen)
                        : Mathf.Clamp(angle, -19, 19) * Mathf.Max(p.flinch, Mathf.Sin(t));
                }
            }
            // 12-13 (QX, battle 2.0): Shy pets pull back and peek. Approaching and rejoicing use separate rhythms. 建议
            float tense = p.foe ? 1 - p.soft : 0;
            float peek = Mathf.Pow(Mathf.Max(0, Mathf.Sin(p.phase * .74f)), 3);
            look += wild ? p.listen * (1 - p.watchPull) * (p.shy ? -12 : 8) + 3 * Mathf.Sin(p.phase * .65f)
                : tense * (p.shy ? 24 : 12) * Mathf.Sin(p.phase * .65f);
            p.glance = Mathf.MoveTowards(p.glance, look, dt * 85);
            if (wild)
            {
                // Eyes lead, shoulders follow, weight settles last. Do not rotate the replay holder.
                float tempo = dt * p.cadence;
                float follow = 1 - Mathf.Exp(-11 * tempo);
                p.watchPitch = Mathf.Lerp(p.watchPitch, pitch, follow);
                // React to a change in tension, then let the paw land even on a long half-draw.
                float arms = pull > p.watchPull ? follow : 1 - Mathf.Exp(-6 * tempo);
                float shiftPaw = Mathf.Clamp01(2.8f * Mathf.Abs(pull - p.watchPull) * (1 - .5f * arms));
                p.pawLift = Mathf.Lerp(p.pawLift, shiftPaw, follow);
                p.watchPull = Mathf.Lerp(p.watchPull, pull, arms);
                p.shoulderYaw = Mathf.Lerp(p.shoulderYaw, p.glance, follow);
                float settle = 1 - Mathf.Exp(-7 * tempo);
                p.hipYaw = Mathf.Lerp(p.hipYaw, p.shoulderYaw, settle);
                // In a head-on encounter the holder already faces the shooter. Transfer weight
                // after the ear and paw reaction, even when the gaze angle is nearly zero.
                p.drawLean = fx.ReducedMotion ? 0 : Mathf.Lerp(p.drawLean, p.watchPull, settle);
            }
            p.flinch += tense * p.idle * (p.shy ? .68f : .42f) + p.brace * .72f;
            float approach = (p.soft - p.happy) * (.075f + .046f * Mathf.Sin(p.phase));
            float retreat = tense * (p.shy ? .155f : .05f) * peek;
            float shift = tense * Mathf.Sin(p.phase * 1.21f) * .015f;
            if (wild) { approach *= .55f; retreat *= .54f; }
            float joy = wild ? p.leap : Mathf.Max(0, Mathf.Sin(2 * p.phase));
            // 12-13 (QX, battle 2.0): A glance can turn away while the paws still drift toward the current shooter.
            var toward = p.holder.forward;
            if (p.foe && focus != null && !focus.foe && focus.holder)
                toward = Vector3.ProjectOnPlane(focus.holder.position - p.holder.position, Vector3.up).normalized;
            // A curious lean stays planted. Save the vertical push for the happy take.
            float lift = (wild ? HopHeight(p) : .105f) * p.happy * joy;
            if (!wild) lift = lift * joy + .021f * (p.soft - p.happy) * peek;
            p.step = p.idle * (toward * (approach - retreat) + p.holder.right * shift + Vector3.up * lift);
        }
        static float HopHeight(PetView p) => p.species switch
        {
            "pup" => .166f, "acorn" => .087f, "shadecat" => .093f,
            "shark" => .123f, "starbear" => .101f, _ => .145f
        };

        internal const float BreathRate = 2 * Mathf.PI / 1.8f;
        // 12-13 (QX, battle 2.0): Keep the fitted toes planted as the chest lowers. Use absolute scale to avoid cumulative shrink. 建议
        static void Posture(PetView p, float sink)
        {
            float tall = 1 - sink, wide = 1 + .45f * sink;
            p.posture = new Vector3(wide, tall, wide);
            p.model.localScale = Vector3.Scale(p.modelScale, Vector3.one * wide + p.modelUp * (tall - wide));
            p.model.localPosition = Vector3.Scale(p.fitted, p.posture);
        }

        // 12-12 (QR, review round 9): Integrate the bounce separately so replay can refresh placement without stepping it twice.
        void Wobble(PetView v, float dt)
        {
            float w = Omega(v), z = v.hitAge < 12 || v.tail.live ? .15f : .23f;   // 建议 damping ratio: rings three or four times, settles within a second
            for (int i = 0; i < 3; i++)
            {
                float h = dt / 3;
                v.squishVel += (-w * w * v.squish - 2 * z * w * v.squishVel) * h;
                v.squish += v.squishVel * h;
            }
            var j = v.squish; float st = v.stretch;
            // a squeeze along one axis bulges the other two by half as much, so the body keeps its volume
            var scale = new Vector3(1 - j.x + .5f * (j.y + j.z) - st * .45f, 1 - j.y + .5f * (j.x + j.z) - st * .3f, 1 - j.z + .5f * (j.x + j.y) + st);
            // 12-13 (QW, owner feedback): During a bank, project the stretch onto the incoming velocity before the body has finished turning. 建议
            if (st > 0)
            {
                float side = (Quaternion.Inverse(v.holder.localRotation) * v.facing * Vector3.forward).x;
                float across = 1.45f * st * side * side;
                scale.x += across;
                scale.z -= across;
            }
            // 12-13 (QW, owner feedback): Widen a little into the crouch, keep the chest motion below the resting scale tolerance. 建议
            // 12-13 (QW, owner feedback): A deep crouch must not invert the breath. 建议
            float breath = .014f * Mathf.Sin(v.phase) * v.idle * (1 - Mathf.Clamp01(v.crouch));
            // 12-13 (QX, battle 2.0): The belly, forepaws and tin brace together before a wild charge. 建议
            float sink = .047f * v.crouch - breath + .050f * v.brace;
            // 12-13 (QX, battle 2.0): A settled jelly must return to rest even while the wild pet remains tense. 建议
            if (v.foe)
                Posture(v, .020f * v.flinch + v.idle * ((1 - v.soft) * (v.shy ? .041f : .026f) -
                    .021f * v.soft + v.happy * (v.Wild ? .009f + .048f * v.coil - .028f * v.leap : .024f * Mathf.Cos(v.phase * 2))));
            else sink += .019f * v.flinch;
            scale = Vector3.Scale(scale, new Vector3(1 + .45f * sink, 1 - sink, 1 + .45f * sink));
            // 12-12 (QT, precision round): The short contact pulse always works from the current unpulsed scale. 建议
            // 12-13 (QW, owner feedback): Let the brace share the same unpulsed baseline as a contact. 建议
            scale = Vector3.Scale(scale, new Vector3(1 + .04f * v.brake, 1 - .08f * v.brake, 1 + .04f * v.brake));
            // Keep the original spring direction without piling a full stretch on top of a crouch.
            v.springScale = v.jelly.localScale = Vector3.one + Vector3.ClampMagnitude(scale - Vector3.one, .075f);

            if (v.hop > 0 || v.hopVel > 0)
            {
                // 12-12 (QT, precision round): Integrate the ballistic arc to its actual apex and clamp only on touchdown. 建议
                v.hop += (v.hopVel - HopGravity * dt * .5f) * dt; v.hopVel -= HopGravity * dt;
                if (v.hop <= 0) { if (v.hopVel < -.6f) v.squishVel.y += -v.hopVel * .55f; v.hop = 0; v.hopVel = 0; }   // lands with a squish
            }
            // 12-12 (QT, precision round): Align the lean with the same eased compression as the paws. 建议
            // 12-13 (QW, owner feedback): Keep the silhouette low during a pull and let an onlooker rock back on surprise. 建议
            // 12-13 (QX, battle 2.0): Curious head tilt and a restrained whole-body sway also read on the guardian's hover. 建议
            float yaw = 0, roll = v.bank, pitch = v.lean - 6 * v.crouch - 8 * v.brake - 3 * v.flinch;
            if (v.foe)
            {
                float t = v.phase;
                roll += v.idle * ((v.soft - v.happy) * (5 + 3 * Mathf.Sin(t)) + v.happy * 5 * Mathf.Sin(t * 2) +
                    (1 - v.soft) * (v.shy ? 1.8f : 2.4f) * Mathf.Sin(t));
                pitch += v.idle * (7 * (1 - v.soft) - 4 * v.soft);
                if (v.Wild)
                {
                    // Shift weight onto the supporting side before the free paw comes up.
                    float balance = Mathf.Sin(v.gather * Mathf.PI) * (v.shy ? 1 : -1);
                    roll += v.idle * (4.4f * balance - .24f * v.tilt * (1 - v.happy));
                    pitch += v.idle * (v.happy * (5 * v.coil - 4 * v.leap) - 3 * (1 - v.soft));
                    // Lean onto the supporting leg, leaving the body centre and collision ring alone.
                    roll += v.idle * v.drawLean * (v.shy ? 3.5f : -3.5f);
                    pitch += v.idle * v.drawLean * (v.shy ? -3 : 2);
                }
                yaw += .22f * v.idle * (v.Wild ? v.hipYaw : v.glance);
            }
            v.twirlCool -= dt;
            if (v.twirl > 0)
            {
                v.twirl = Mathf.Max(0, v.twirl - dt);
                float k = 1 - v.twirl / TwirlTime; k = 1 - (1 - k) * (1 - k) * (1 - k);
                yaw = 360f * k;
            }
            if (v.dizzy > 0)
            {
                v.dizzy = Mathf.Max(0, v.dizzy - dt);
                // 12-13 (QW, owner feedback): After the recoil, a long daze plays the authored dizzy take instead of the plain gait. 建议
                // 12-13 (QX, battle 2.0): A seated wobble has priority over the free-standing dizzy take. 建议
                // 12-13 (QX-A r3): The guardian sways procedurally. Its controller has no ordinary pet daze.
                if (!v.boss && v.dazedPose < 0 && v.dizzy > .25f && v.hitAge >= 8 && v.reaction <= 0 && !v.charging && !v.locked)
                {
                    string daze = v.tin != null && PetClips.State(v.anim, "tin_wobble") != null ? "tin_wobble" : "dizzy";
                    if (PetClips.Play(v.anim, daze, .15f)) v.dazedPose = ++v.pose;
                }
                // 12-13 (QW, owner feedback): Let the incoming charge finish its directional recoil before adding the dizzy sway. 建议
                // 12-13 (QW, owner feedback): Match the dazed sway to the duration of this take. 建议
                float fade = Mathf.Clamp01(v.dizzy / .6f) * Mathf.SmoothStep(0, 1, (v.hitAge - 5) / 3), a = fx.Clock * 8.5f;
                roll += Mathf.Sin(a) * 10 * fade; pitch += Mathf.Cos(a) * 5 * fade;   // 建议: a woozy circle, degrees
            }
            // 12-13 (QW, owner feedback): The daze ends through the short gait blend unless a newer action already took over. 建议
            if (v.dazedPose >= 0 && (v.dizzy <= .2f || v.pose != v.dazedPose))
            {
                bool mine = v.pose == v.dazedPose; v.dazedPose = -1;
                if (mine) BackToMove(v);
            }
            // 12-12 (QR, review round 9): Finish the pose before projecting the bounds.
            // 12-13 (QW, owner feedback): Cap compound leans and retain an absolute reference for repeated coroutine samples. 建议
            v.unpressed = v.jelly.localRotation = Quaternion.Euler(Mathf.Clamp(pitch, -18, 18), yaw, Mathf.Clamp(roll, -16, 16));
        }

        // 12-13 (QX, battle 2.0): Start both sides on the same contact sample. Paint can outlive the two or three held body frames. 建议
        void React(PetView p, Vector3 away, float distance, bool crack, bool stagger, bool striking = false)
        {
            p.knock = away.sqrMagnitude > .0001f ? away.normalized : -p.holder.forward;
            p.hitFrame = Time.frameCount;
            p.hitAge = 0;
            p.step = Vector3.zero;
            p.distance = distance;
            p.stagger = stagger;
            p.startled = crack;
            p.idle = p.flinch = p.glance = 0;
            p.shoulderYaw = p.hipYaw = p.leap = p.coil = 0;
            p.watchPitch = p.watchPull = p.pawLift = p.drawLean = 0;
            // 12-13 (QX, battle 2.0): Release the crouch before the absolute contact pose takes over. 建议
            if (p.foe) Posture(p, 0);
            p.unpressed = Quaternion.identity;
            bool heavy = distance >= .25f || stagger;
            p.squeeze = striking ? .052f : (heavy ? .098f : .074f) * (p.boss ? .86f : 1);
            float until = fx.Beat + (heavy ? .095f : .064f);
            p.holdUntil = p.locked ? Mathf.Max(p.holdUntil, until) : until;
            if (p.tin != null)
            {
                // 12-13 (QX, battle 2.0): A struck tin rebounds as a unit before the rider gets dizzy. 建议
                if (!striking) p.tin.Contact(true);
                // 12-13 (QX, battle 2.0): Enter the fallback squint before the pair freezes, even on a same-frame redraw. 建议
                // 12-13 (QX-A r3): Do not let a standing hit take lift the paws from the lip. 建议
                p.shutEyes = striking ? .13f : .38f;
                if (p.life && p.life.isActiveAndEnabled) p.life.Expression(striking ? "squint" : "startled", p.shutEyes);
                Expression(p, 0);
                return;
            }
            if (striking) return;
            p.facing = p.holder.localRotation;
            p.twirl = 0;
            if (p.speedParam) p.anim.SetFloat(PetClips.SpeedId, 0);
            // 12-13 (QX, battle 2.0): Take the flinch first, then let Settle restore the current mood, daze or friendship. 建议
            p.reactionPose = ++p.pose;
            // 12-13 (QX-A r3): Release before the controller exit. Only loss of the last piece calls for the long take. 建议
            p.reaction = stagger ? .48f : p.boss ? .40f : .28f;
            if (stagger && p.revealedCalm < Gale.CalmMax) Dizzy(p, 1.45f);
            p.playback = 1;
            if (p.boss) PetClips.Guardian(p.anim, "hurt", fade: .08f, held: true);
            else
            {
                // 12-13 (QX-A r3): The struck pet recoils, onlookers startle.
                var clip = stagger ? "hit_heavy" : "hit_light";
                // 12-13 (QX, battle 2.0): Keep authored eyes when available, otherwise let the existing blink texture answer immediately. 建议
                if (!PetClips.Play(p.anim, clip, held: true))
                {
                    p.shutEyes = .38f;
                    Expression(p, 0);
                }
            }
        }

        // 12-13 (QX, battle 2.0): Recoil is an absolute offset, never integrated into the replay, the avoidance solver or the next frame. 建议
        static Vector3 Recoil(PetView p)
        {
            if (p.hitAge >= 12) return Vector3.zero;
            float t = p.hitAge;
            float fly = Mathf.SmoothStep(0, 1, t / 3) * Mathf.SmoothStep(1, 0, (t - 3) / 9);
            float up = p.stagger ? .21f : p.startled ? .13f : .055f;
            return p.knock * (p.distance * fly) + Vector3.up * (up * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 8)));
        }

        // 12-13 (QX, battle 2.0): Override the tiny inner translation for a seated rider. Its chest must stay on the same lip. 建议
        static void ContactBody(PetView p)
        {
            if (p.hitAge >= 12 || !p.jelly) return;
            if (p.tin != null)
            {
                p.model.localPosition = p.fitted;
                p.recoil = 0;
                p.push = Vector3.zero;
            }
            float t = p.hitAge;
            float press = t < 3 ? Mathf.SmoothStep(1, -.64f, t / 3) : Mathf.SmoothStep(-.64f, 0, (t - 3) / 6);
            float height = 1 - p.squeeze * press;
            float width = 1 / Mathf.Sqrt(height);
            p.jelly.localScale = Vector3.Scale(p.springScale, new Vector3(width, height, width));
            float snap = t < 2 ? Mathf.Lerp(.64f, 1, t * .5f) : Mathf.SmoothStep(1, 0, (t - 2) / 7);
            float tilt = (p.stagger ? 22 : p.startled ? 17 : 13) * snap;
            float wobble = p.stagger ? Mathf.Sin(t * 1.06f) * Mathf.SmoothStep(11, 0, t / 12) : 0;
            float glance = p.startled ? Mathf.Sin(Mathf.PI * t / 12) * 16 * Mathf.Sign(Vector3.Dot(p.knock, p.holder.right)) : 0;
            p.jelly.rotation = Quaternion.AngleAxis(tilt, Vector3.Cross(Vector3.up, p.knock)) *
                p.holder.rotation * p.unpressed * Quaternion.Euler(0, -glance, wobble);
        }

        // 12-13 (QX, battle 2.0): Derive tier from the recorded contact press, including the partner bonus. Never read ahead to the resolved shot. 建议
        void Receive(PetView p)
        {
            var source = p.struckBy;
            if (!p.holder || source == null || p.lastHit == p.hitAt) return;
            p.lastHit = p.hitAt;
            bool crack = p.foe && p.previousShell > p.revealedShell;
            bool broke = crack && p.revealedShell == 0;
            p.previousShell = p.revealedShell;
            float force = p.press / (p.boss ? .083f : .165f);
            float distance = broke || force >= 1.13f ? .35f : force >= 1 ? .26f : .15f;
            var away = p.impactNormal;
            if (away == Vector3.zero) away = Vector3.ProjectOnPlane(p.holder.position - source.holder.position, Vector3.up);
            React(p, away, distance, crack, broke);
            React(source, -away, distance * .45f, false, false, true);
            source.holdUntil = Mathf.Max(source.holdUntil, p.holdUntil);
            if (broke) source.tin?.Cheer();
            foreach (var friend in pets)
                if (friend != p && friend.foe == p.foe && !friend.tail.live && friend.holder && friend.holder.gameObject.activeInHierarchy)
                    Startle(friend);
        }

        // 12-13 (QX-A r3): Anticipation can be preempted by a newer contact, never the other way round. 建议
        internal static void Startle(PetView pet)
        {
            if (pet.reaction > 0 || pet.locked || pet.charging || pet.dizzy > 0 || pet.snackFriend != null ||
                pet.struckBy != null || pet.Mood == 3 || !pet.holder || !pet.holder.gameObject.activeInHierarchy) return;
            pet.startle = 0;
            if (pet.tin != null) pet.life?.Expression("startled", .4f);
            else if (pet.foe && !pet.boss && PetClips.Play(pet.anim, "startle"))
            {
                pet.reactionPose = ++pet.pose;
                pet.reaction = .23f;
            }
        }

        // 12-12 (QR, review round 9): Replay may move holders again after Update. Always start from the current feet, never the last pose.
        internal void PlacePets(Camera cam)
        {
            // 12-12 (QT, precision round): Run before projection and through the held pose, including same-frame replay redraws.
            bool moving = false;
            // 12-13 (QX, battle 2.0): Arm both springs before posing either one, even if the hitter was spawned first.
            foreach (var pet in pets) Receive(pet);
            foreach (var pet in pets)
            {
                // 12-13 (QX, battle 2.0): Full calm can also come from a wisp or a snack. Cheer once at the displayed threshold.
                if (pet.foe && pet.lastCalm < Gale.CalmMax && pet.revealedCalm >= Gale.CalmMax)
                {
                    if (!pet.stagger || pet.hitAge >= 12) (pet.struckBy ?? shooter)?.tin?.Cheer();
                    if (pet.reaction <= 0 && pet.snackFriend == null && !pet.boss) Act(pet, "happy");
                }
                pet.lastCalm = pet.revealedCalm;
                fx.ContactPose(pet);
                // 12-13 (QX, battle 2.0): Rebuild from the unpressed spring, including same-frame coroutine samples.
                ContactBody(pet);
                // A relay and a hit can land in the same frame. Limit their combined deformation,
                // including the frozen contact pose, without touching the collider or trajectory.
                if (pet.jelly && (pet.hitAge < 12 || pet.struckBy != null))
                {
                    var delta = pet.jelly.localScale - Vector3.one;
                    pet.jelly.localScale = Vector3.one + Vector3.ClampMagnitude(delta, pet.tin != null ? .098f : .129f);
                }
                pet.tin?.Pose();
                if (pet.struckBy != null) moving = true;
            }
            // 12-12 (QT, precision round): Resting pets only need ground distances. Moving silhouettes also get a screen-space gap.
            var right = cam ? Vector3.ProjectOnPlane(cam.transform.right, Vector3.up).normalized : transform.right;
            // 12-12 (QT, precision round): Still project stationary targets while their hit pulse is active.
            foreach (var p in pets) if (p.stretch > 0 && p.holder.gameObject.activeInHierarchy) { moving = true; break; }
            float pixels = cam && moving ? cam.pixelHeight * .5f * cam.projectionMatrix.m11 : 0;
            foreach (var p in pets)
            {
                p.screen.z = 0;
                // 12-12 (QT, precision round): Inactive party slots must not block a pet still in play.
                p.radius = 0;
                if (!p.jelly || !p.holder.gameObject.activeInHierarchy) continue;
                // 12-12 (QT, precision round): Tilt around the lowest paw, keeping the authored hop and the replay holder's elevation independent.
                // 12-13 (QW, owner feedback): Keep the paw anchor still while the receiver unwinds during the existing pair hold. 建议
                if (p.locked) p.jelly.SetPositionAndRotation(p.frozenAt, p.hitAge < 8 ? p.jelly.rotation : p.frozenFacing);
                else
                {
                    // 12-12 (QT, precision round): Correct either sign of foot drift with one transform read for every support on the body.
                    var pose = p.jelly.localToWorldMatrix;
                    float lift = float.NegativeInfinity;
                    // 12-13 (QX, battle 2.0): Plant at the new, narrower rolled foot. 建议
                    if (p.tin != null) lift = Gale.PetR * .61f * new Vector2(pose.m10, pose.m12).magnitude;
                    // 12-13 (QX, battle 2.0): Project the toes with the same per-frame skin posture as the visible mesh.
                    else foreach (var sole in p.soles)
                        lift = Mathf.Max(lift, -pose.MultiplyVector(Vector3.Scale(sole, p.posture)).y);
                    // 12-13 (QW, owner feedback): Plant on the current replay sample from the first tick.
                    // 12-13 (QX, battle 2.0): Add the bounded reaction before avoidance so the camera, shell and shadow follow it.
                    p.planted = p.holder.position + Vector3.up * (lift + p.hop * p.holder.localScale.y) + p.step + Recoil(p);
                    // 12-12 (QT, precision round): Let the friendship step return with the last centimetres of the hop. 建议
                    if (p.hop <= 0 && p.hopVel <= 0) p.greet = Vector3.zero;
                    p.planted += p.greet * Mathf.Min(.32f, p.hop * .92f);
                    p.jelly.position = p.planted + p.setback;
                }
                // 12-12 (QT, precision round): Keep even a shrinking farewell on the safe side of the posts until it disappears.
                var scale = p.jelly.localScale;
                // 12-13 (QX-A r3): Bound long tails to a small visual allowance. A tin always uses its physical footprint. 建议
                float coat = p.tin != null ? Gale.PetR : Mathf.Min(p.coat, p.Footprint * 1.15f);
                p.radius = (Mathf.Max(p.Footprint, coat * Mathf.Max(scale.x, scale.z)) + p.clearance) * p.holder.localScale.x;
                if (p.radius > 0 && !p.locked) Constrain(p);
                if (!cam || !moving) { p.lastPos = p.holder.position; continue; }
                ProjectPet(p, cam, pixels);
                var step = p.holder.position - p.lastPos;
                p.travel = step == Vector3.zero ? Vector2.zero : (Vector2)(p.screen - cam.WorldToScreenPoint(p.centre - step));
                p.lastPos = p.holder.position;
            }
            if (!cam) return;
            // 12-13 (QW, owner feedback): Keep anticipation clearance for bystanders only.
            for (int pass = 0; moving && pass < 2; pass++)
                for (int i = 0; i < pets.Count; i++)
                    for (int j = i + 1; j < pets.Count; j++)
                        Separate(pets[i], pets[j], cam, pass == 0);
            // 12-12 (QT, precision round): Reserve stationary contacts first. Share a nudge, then fit each pose against all earlier ones together. 建议
            for (int i = 0; i < pets.Count; i++)
                for (int j = i + 1; j < pets.Count; j++) Part(pets[i], pets[j], right);
            int count = keepClear.Count;
            for (int pass = 0; pass < 2; pass++)
                foreach (var p in pets)
                {
                    bool fixedPose = p.locked || p.boss;
                    if (p.radius <= 0 || fixedPose != (pass == 0)) continue;
                    if (!fixedPose) Constrain(p);
                    var at = transform.InverseTransformPoint(p.jelly.position);
                    at.y = 0;
                    keepClear.Add((at, p.radius));
                }
            keepClear.RemoveRange(count, keepClear.Count - count);
            // 12-13 (QW, owner feedback): Save ordinary avoidance before the lunge. Repaints must never accumulate the squeeze. 建议
            foreach (var p in pets)
                if (p.radius > 0 && !p.locked) p.setback = Vector3.ProjectOnPlane(p.jelly.position - p.planted, Vector3.up);
            if (moving) foreach (var p in pets) CloseContact(cam, p);
            foreach (var p in pets)
            {
                if (p.radius <= 0 || p.locked) continue;
                // 12-13 (QW, owner feedback): Never restart a hold on a same-frame repaint.
                if (fx.Beat >= p.holdUntil) continue;
                p.frozenAt = p.jelly.position; p.frozenFacing = p.jelly.rotation;
                p.locked = true;
                // 12-13 (QX-A r3): A closed tin can be frozen without its animator.
                if (p.anim && p.anim.isActiveAndEnabled) p.anim.speed = 0;
            }
            DrawPose(cam);
        }

        // 12-12 (QS, review round 10): Populate cloth and foot contacts on the first camera pose, below the existing effects and painted rings.
        void DrawPose(Camera cam)
        {
            garden.Flutter(cam, fx.wind);
            garden.Contact(pets);
            // 12-12 (QT, precision round): The same visible count drives the shield and the HUD on this exact sample.
            fx.Draw(pets, cam, FogCount);
            foreach (var pet in pets)
                if (pet.tin != null && pet.holder.gameObject.activeInHierarchy) pet.tin.ClearFaces(cam, pets);
            // 12-12 (QR, review round 9): A sidestepping plush still stands inside the power ring, while the anchor stays on the field sample. 建议
            if (shooter != null && shooter.jelly)
            {
                var at = shooter.jelly.position; at.y = transform.position.y + .10f;
                shooterPaint.position = at;
                // 12-12 (QT, precision round): Keep the inner bristles attached to the visible paw during the crouch.
                if (shooter.pull > 0) PullStroke();
            }
            foreach (var pair in calmUis)
            {
                var at = pair.Key.jelly.position; at.y = transform.position.y + .103f;
                pair.Value.root.position = at;
                // 12-12 (QS, review round 10): Refresh a visible capture dash on the same replay sample as its calm track. 建议
                if (circleHints.TryGetValue(pair.Key, out var hint) && hint.gameObject.activeSelf)
                {
                    at.y = transform.position.y + .05f;
                    hint.position = at;
                }
            }
        }

        // 12-12 (QR, review round 9): Project the oriented bounds as an ellipsoid so a turning box's empty corners don't push pets apart.
        static void ProjectPet(PetView p, Camera cam, float pixels)
        {
            // 12-12 (QS, review round 10): Only scale the fallback. The oriented skin matrix already contains the larger fitted model. 建议
            p.centre = p.jelly.position + Vector3.up * (p.DisplayHeight * .5f);
            p.axes = new Vector2(p.Footprint, p.DisplayHeight * .5f);
            // 12-13 (QX, battle 2.0): Use the tin silhouette while the pet is tucked.
            if (p.tin == null && p.skin)
            {
                var box = p.skin.localBounds;
                var matrix = p.skin.localToWorldMatrix;
                p.centre = matrix.MultiplyPoint3x4(box.center);
                var transpose = matrix.transpose;
                p.axes.x = Vector3.Scale(transpose.MultiplyVector(cam.transform.right), box.extents).magnitude;
                p.axes.y = Vector3.Scale(transpose.MultiplyVector(cam.transform.up), box.extents).magnitude;
            }
            p.screen = cam.WorldToScreenPoint(p.centre);
            if (p.screen.z > 0) p.axes *= pixels / (cam.orthographic ? 1 : p.screen.z);
        }

        // 12-12 (QR, review round 9): A plush head is roughly half the projected height. Leave a quarter of the smaller head clear 建议
        static float HeadGap(PetView a, PetView b) => .25f * Mathf.Min(a.axes.y, b.axes.y);

        // 12-13 (QW, owner feedback): Only unrelated pets need a projected head gap.
        void Separate(PetView a, PetView b, Camera cam, bool anticipate)
        {
            // 12-12 (QT, precision round): Leave the held pose alone until its own thaw.
            if (a.screen.z <= 0 || b.screen.z <= 0 || a.locked || b.locked || a.radius <= 0 || b.radius <= 0) return;
            // 12-13 (QW, owner feedback): Do not push a confirmed pair back apart before freezing their pose. 建议
            if (a.struckBy == b || b.struckBy == a || (a.stretch == 0 && b.stretch == 0)) return;
            var mover = a.stretch >= b.stretch ? a : b;
            if (a.stretch > 0 && a.tail.live) mover = a;
            else if (b.stretch > 0 && b.tail.live) mover = b;
            Vector2 delta = a.screen - b.screen;
            float distance = delta.magnitude;
            // 12-12 (QR, review round 9): For coincident centres, back up along the last approach instead of flipping to a random side.
            var axis = distance > 0 ? delta / distance : (b.travel - a.travel).normalized;
            if (axis == Vector2.zero) axis = Vector2.left;
            float clear = a.Reach(axis) + b.Reach(axis) + HeadGap(a, b);
            float push = clear - distance;

            // 12-12 (QR, review round 9): Round the stop over 80 ms of approach, bounded to half the contact distance. Never ease below the gap 建议
            float closing = anticipate ? -Vector2.Dot(a.travel - b.travel, axis) : 0;
            // 12-13 (QW, owner feedback): Use motion time for visual anticipation so double speed does not double the gap. 建议
            float ease = fx.Delta > 0 ? .5f * Mathf.Clamp(closing * GapEase / fx.Delta, 0, clear) : 0;
            if (push <= -ease) return;
            if (push < ease) push = (push + ease) * (push + ease) / (4 * ease);

            // 12-12 (QR, review round 9): Intersect the corrected pixel ray at the original body height. Leave the holder and hop untouched.
            var ray = cam.ScreenPointToRay(mover.screen + (Vector3)axis * (mover == a ? push : -push));
            if (ray.direction.y >= 0) return;
            var desired = ray.GetPoint((mover.centre.y - ray.origin.y) / ray.direction.y);
            // 12-12 (QT, precision round): Bound the perspective correction to avoid an exaggerated slide along the camera axis. 建议
            var old = mover.jelly.position;
            mover.jelly.position += Vector3.ClampMagnitude(Vector3.ProjectOnPlane(desired - mover.centre, Vector3.up), .24f);
            Constrain(mover);
            mover.centre += mover.jelly.position - old;
            float depth = mover.screen.z;
            mover.screen = cam.WorldToScreenPoint(mover.centre);
            if (!cam.orthographic && mover.screen.z > 0) mover.axes *= depth / mover.screen.z;
        }

        // 12-12 (QT, precision round): Outside a single obstacle the nearest free point lies on its normal. In a pinch check circle intersections too. 建议
        void Constrain(PetView p)
        {
            var wanted = transform.InverseTransformPoint(p.jelly.position);
            float y = wanted.y, rim = fieldRadius - p.radius;
            wanted.y = 0;
            var best = Vector3.ClampMagnitude(wanted, rim);
            bool Fits(Vector3 at)
            {
                if (at.sqrMagnitude > rim * rim + .00001f) return false;
                foreach (var item in keepClear)
                {
                    float gap = item.reach + p.radius;
                    if ((at - item.at).sqrMagnitude < gap * gap - .00001f) return false;
                }
                return true;
            }
            // 12-12 (QT, precision round): A clear pose needs no transform write. Most blocked poses touch just one rock or one neighbour. 建议
            if (Fits(best))
            {
                if (best == wanted) return;
            }
            else
            {
                float distance = float.MaxValue;
                void TryPoint(Vector3 point)
                {
                    float cost = (point - wanted).sqrMagnitude;
                    if (cost >= distance || !Fits(point)) return;
                    best = point; distance = cost;
                }
                // 12-12 (QT, precision round): Treat the rim as the first circle. Check both sides to avoid pushing back into the previous stone. 建议
                for (int i = 0; i < keepClear.Count; i++)
                {
                    var (a, size) = keepClear[i];
                    float r = size + p.radius;
                    var d = wanted - a;
                    var edge = a + (d.sqrMagnitude > .000001f ? d.normalized : Vector3.right) * r;
                    // 12-12 (QT, precision round): A valid nearest point on a violated circle is already the global minimum.
                    if (d.sqrMagnitude < r * r && Fits(edge)) { best = edge; break; }
                    for (int j = -1; j < i; j++)
                    {
                        var delta = (j < 0 ? Vector3.zero : keepClear[j].at) - a;
                        float s = j < 0 ? rim : keepClear[j].reach + p.radius;
                        float len = delta.magnitude;
                        if (len < .0001f || len > r + s || len < Mathf.Abs(r - s)) continue;
                        var axis = delta / len;
                        float x = (r * r + len * len - s * s) / (2 * len);
                        var side = Vector3.Cross(Vector3.up, axis) * Mathf.Sqrt(Mathf.Max(0, r * r - x * x));
                        TryPoint(a + axis * x + side);
                        TryPoint(a + axis * x - side);
                    }
                }
            }
            best.y = y;
            p.jelly.position = transform.TransformPoint(best);
        }

        // 12-12 (QT, precision round): Split the distance between free bodies. Never displace the guardian or a frozen pose. 建议
        static void Part(PetView a, PetView b, Vector3 right)
        {
            if (a.radius <= 0 || b.radius <= 0) return;
            var d = a.jelly.position - b.jelly.position; d.y = 0;
            float clear = a.radius + b.radius;
            if (d.sqrMagnitude >= clear * clear) return;
            bool fixedA = a.locked || a.boss, fixedB = b.locked || b.boss;
            float length = d.magnitude;
            var step = (length > .0001f ? d / length : right) * ((clear - length) * (fixedA || fixedB ? 1 : .5f));
            if (!fixedA) a.jelly.position += step;
            if (!fixedB) b.jelly.position -= step;
        }

        // rocks give a little too when a pet bounces off them
        readonly List<(Transform t, Vector3 scale)> rockViews = new List<(Transform, Vector3)>();
        float[] rockSquish = new float[0], rockVel = new float[0];
        public void KnockRock(int index, float amount)
        {
            if (index < 0 || index >= rockViews.Count || !rockViews[index].t) return;
            rockVel[index] += amount * 2 * Mathf.PI * 5.5f;
        }

        public static void Act(PetView v, string act)
        {
            // 12-13 (QX-A r3): Keep all seated actions on the lip. Receive owns contact dispatch after the shell update.
            if (v.tin != null)
            {
                if (act == "happy") v.tin.Cheer();
                else if (act == "hit") v.life?.Expression("squint", .4f); // 12-13 (QX-A r3): Brace on a charge. 建议
                return;
            }
            if (act == "hit" && v.struckBy != null) return;
            // 12-12 (QT, precision round): A simultaneous circle request must not skip the surprised beat or an incoming biscuit. 建议
            if (act == "happy" && v.foe)
            {
                if (v.snackFriend != null || (v.reaction > 0 && (v.revealedCalm >= Gale.CalmMax || v.cheerUntil > 0))) return;
                // 12-12 (QT, precision round): The circle can open during a happy take. Avoid restarting the same smile mid-blend. 建议
                var joy = PetClips.State(v.anim, act);
                if (joy != null)
                {
                    var pose = v.anim.IsInTransition(0) ? v.anim.GetNextAnimatorStateInfo(0) : v.anim.GetCurrentAnimatorStateInfo(0);
                    if (pose.shortNameHash == Animator.StringToHash(joy) && pose.normalizedTime < 1) return;
                }
            }
            v.pose++; v.reaction = 0; v.playback = 1;
            v.charging = act == "attack" && !v.boss;
            // 12-13 (QX-A r3): The stride branch belongs exclusively to the charging pet.
            if (v.charging)
            {
                if (!v.boss) BackToMove(v);
                return;
            }
            if (v.boss) PetClips.Guardian(v.anim, act switch { "hit" => "hurt", "attack" => "fog_cast", _ => act }, fade: .12f, held: v.locked);
            // 12-13 (QW, owner feedback): Get the recoil on screen before the brief relaxation transition. 建议
            else if (v.anim) PetClips.Play(v.anim, act, act == "hit" ? .08f : .12f, v.locked);
        }

        // 12-12 (QT, precision round): Let the happy take start on the actual full-calm hit, even if the final circle comes much later.
        // 12-13 (QW, owner feedback): The live clock covers all reactions, including a mid-hit change of replay speed. 建议
        public void Soothe(PetView pet)
        {
            // 12-13 (QX, battle 2.0): Receive selects the take after Bonk. Blocked guardian contacts have no Bonk or calm award. 建议
            // 12-13 (QX-A r3): A body grazing the newly cleared veil must not cancel its final stagger.
            if (pet.boss && pet.stagger && pet.reaction > 0) return;
            if (pet.boss && runner != null && (pet.struckBy == null || pet.lastHit == pet.hitAt))
            {
                React(pet, pet.impactNormal, .15f, false, false);
                React(runner, -pet.impactNormal, .07f, false, false, true);
                return;
            }
            // 12-13 (QX-A r3): A pending or already dispatched collision always owns its own pose and timer. 建议
            if (pet.struckBy != null || pet.reaction > 0 || pet.tin != null) return;
            if (!pet.boss && PetClips.Play(pet.anim, "hit_light", held: pet.locked))
            {
                pet.reactionPose = ++pet.pose;
                pet.reaction = .28f;
            }
            else if (pet.boss) Act(pet, "hit");
            // 12-12 (QT, precision round): Do not start a longer settling spring on top of the timed contact pulse. 建议
            if (!pet.boss && pet.struckBy == null) Sigh(pet, .12f);
        }

        // 12-12 (QR, review round 9): Honor newer poses such as the guardian cast even if they interrupt a settling reaction. 建议
        // 12-13 (QW, owner feedback): Take the same delta as the spring.
        static void Settle(PetView pet, float dt)
        {
            if (pet.pose != pet.reactionPose) { pet.reaction = 0; return; }
            // 12-13 (QX-A r3): Blend on the same tagged beat without a standing Move frame. 建议
            pet.reaction = Mathf.Max(0, pet.reaction - dt);
            if (pet.reaction > 0) return;
            if (pet.revealedCalm >= Gale.CalmMax) { Act(pet, "happy"); return; }
            if (pet.boss || pet.tin != null) { BackToMove(pet); return; }
            bool quiet = true;
            IdleTake(pet, ref quiet, true);
            if (pet.idleHash == 0) BackToMove(pet);
        }

        public static void BackToMove(PetView v)
        {
            // 12-12 (QT, precision round): Restore the gait through a short blend. Preserve the launch crouch until LaunchFx. 建议
            // 12-13 (QX-A r3): A daze ending on the rim must never restore the ground locomotion tree.
            if (v.tin != null) { v.tin.Lounge(); return; }
            if (v.boss) { Act(v, "hover"); return; }
            v.reaction = 0;
            if (v.anim && v.anim.runtimeAnimatorController && v.anim.HasState(0, Animator.StringToHash("Move")))
            {
                v.playback = 1; v.anim.speed = v.locked ? 0 : v.playback;
                // 12-12 (QT, precision round): An automatic return may already have reached the locomotion blend tree. 建议
                var pose = v.anim.IsInTransition(0) ? v.anim.GetNextAnimatorStateInfo(0) : v.anim.GetCurrentAnimatorStateInfo(0);
                if (pose.shortNameHash != Animator.StringToHash("Move")) v.anim.CrossFadeInFixedTime("Move", .14f, 0);
            }
        }

        // ---- shot preview ----
        void BuildAim()
        {
            aimRoot = PropFx.Child(transform, "aim", Vector3.zero);
            // 12-12 (QT, precision round): Reserve the longest gesture at the input sampler's minimum step, plus its end cuts. 建议
            int sections = Mathf.CeilToInt(Gale.RailLength / (Gale.RailSpeed * Gale.Dt)) + 4;
            band = new GaleBrush(aimRoot, "pull band", fx.strokeInk, arenaOwned, sections, 1);

            // 12-12 (QR, review round 9): Preserve the public marker transform. Both painted arcs can tighten toward the actual feet. 建议
            shooterRing = PropFx.Child(transform, "shooter ring", Vector3.zero);
            // 12-12 (QT, precision round): Cache the inner band so live pressure changes only its existing property block. 建议
            shooterPaint = Stamp(shooterRing, "power ring", Solid, new Color(.66f, .46f, .27f, .88f), Vector3.one, Arc(0, 1, .66f, .84f)).transform;
            warmBand = Stamp(shooterPaint, "warm band", Solid, new Color(1, .87f, .58f), Vector3.one, Arc(0, 1, .69f, .81f));
            warmBand.transform.localPosition = Vector3.back * .006f;
            shooterRing.gameObject.SetActive(false);
            landing = Stamp(aimRoot, "wind landing", Soft, new Color(1, .84f, .57f, .58f), Vector3.one * 1.08f).transform;
            landing.localRotation = Quaternion.Euler(90, 0, 0);
            Stamp(landing, "landing edge", Soft, new Color(.32f, .53f, .47f, .73f), Vector3.one, Arc(0, 1, .32f, .49f)).transform.localPosition = Vector3.back * .006f;
            landing.gameObject.SetActive(false);
        }

        public void SetShooter(PetView me)
        {
            if (shooterRing.parent == me.holder) return;
            // 12-12 (QR, review round 9): Retain the active visible body as the pull and release origin. 建议
            shooter = me;
            shooterRing.SetParent(me.holder, false); shooterRing.localPosition = Vector3.up * .10f;
            // 12-12 (QS, review round 10): Scale the parent once so both the pull and release keep the larger footprint and the original centre.
            shooterRing.localScale = Vector3.one * me.circleScale;
            shooterRing.localRotation = Quaternion.Euler(90, 0, 0); shooterRing.gameObject.SetActive(true);
        }

        // 12-12 (QT, precision round): Use only this runner's recorded contact times. Breaking a fog wreath does not bounce the pet. 建议
        void GuidePath(GaleShot shot, List<GV> path, int slot, int budget, ref int used, int shooterSlot = -1, GaleHit relay = null)
        {
            int owner = slot < 0 ? shooterSlot : slot;
            float litAt = shot.litAt?[owner] ?? -1f;
            int bounce = path.Count, end = path.Count - 1;
            foreach (var h in shot.hits)
            {
                // 12-13 (QX, battle 2.0): A wisp does not change direction.
                if (h.by != slot || h.kind is "fogbreak" or "wisp") continue;
                int index = Mathf.RoundToInt(h.t / Gale.Dt);
                if (bounce == path.Count) bounce = index;
                else { end = Mathf.Min(end, index); break; }
            }
            // 12-12 (QT, precision round): Use arc length, independent of the 120 Hz simulation's speed. Show at most 1.2 m of the rebound. 建议
            var cam = Camera.main;
            if (!cam) return;
            var right = cam.transform.right; var up = cam.transform.up;
            bool shortLeg = slot < 0 && path.Count > 1 && (path[Mathf.Min(bounce, path.Count - 1)] - path[0]).Len < 2.1f;
            bool closeRelay = shortLeg && relay != null;
            // Keep a short pass visible below the faces. Pull the ink towards the lens along
            // its projection ray, never changing the contact point or the stored trajectory.
            Vector3 InFront(Vector3 at) => cam.orthographic ? at - cam.transform.forward * 1.6f :
                Vector3.Lerp(at, cam.transform.position, .18f);
            if (slot < 0 && bounce >= 0 && bounce < path.Count && used < budget)
            {
                var bend = closeRelay ? InFront(W(relay.at, .09f)) : W(path[bounce], .28f);
                var mark = guide[used++ % guide.Length];
                mark.Stamp(Brush.Dot, bend, right * .38f, up * .38f, new Color(.25f, .30f, .23f, .93f));
                bool unlit = shot.litAt != null && (litAt < 0 || bounce * Gale.Dt < litAt);
                mark.Stamp(Brush.Dot, bend, right * .29f, up * .29f, unlit ? new Color(.66f, .90f, 1) : new Color(1, .80f, .31f));
                budget--;
            }
            float walked = 0, next = closeRelay ? .18f : shortLeg ? .30f : slot < 0 ? .55f : .38f;
            int limit = Mathf.Min(MaxDots, used + budget);
            for (int i = 1; i <= end && used < limit; i++)
            {
                bool after = i > bounce;
                if (i == bounce + 1) { walked = 0; next = .40f; }
                var step = path[i] - path[i - 1];
                float length = step.Len;
                if (length < .00001f) continue;
                walked += length;
                while (next <= walked && used < limit)
                {
                    if (after && next > 1.2f) return;
                    var point = W(path[i] - step * ((walked - next) / length),
                        closeRelay && !after ? .09f : shortLeg && !after ? .38f : .24f);
                    fx.windGaps.Add(point);
                    if (closeRelay && !after) point = InFront(point);
                    // 12-12 (QT, precision round): Compensate the dot cell's padded edge. Screen-facing discs stay round on shallow cameras. 建议
                    float fade = after ? Mathf.Lerp(.68f, .38f, (next - .40f) / .80f) : 1;
                    float diameter = (after ? .124f : shortLeg ? .136f : .162f) / .78f;
                    var group = guide[used++ % guide.Length];
                    // Against the guardian, reserve gold for light actually acquired by this runner.
                    bool lit = litAt >= 0 && i * Gale.Dt >= litAt;
                    var fill = lit ? new Color(1, .83f, .29f, fade) : slot >= 0 ? new Color(.68f, 1, .88f, fade) :
                        after && shot.litAt != null ? new Color(.66f, .90f, 1, fade) :
                        after ? new Color(1, .77f, .29f, fade) : new Color(1, .98f, .87f, fade);
                    float edge = diameter + .052f;
                    group.Stamp(Brush.Dot, point, right * edge, up * edge, new Color(.20f, .29f, .25f, .87f * fade));
                    group.Stamp(Brush.Dot, point, right * diameter, up * diameter, fill);
                    next += after ? .40f : closeRelay ? .20f : shortLeg ? .235f : .36f;
                }
            }
        }

        // Keep the links on the receiving tin, clear of the wild pet behind its lid.
        static Vector3 AimAnchor(PetView pet, Camera cam)
        {
            if (pet.tin != null && cam)
                return pet.jelly.position + Vector3.up * .11f - cam.transform.forward * (1.45f * Gale.PetR);
            if (pet.boss && cam)
                return pet.Torso + cam.transform.right * 1.13f - cam.transform.forward * 1.5f;
            return pet.Head + Vector3.up * .31f;
        }

        // The same painted light points to the actual veil in the lesson and on a live drag.
        void VeilStar(GaleBrush batch, GaleHit hit)
        {
            var cam = Camera.main;
            if (!cam || hit.fog == null) return;
            var right = cam.transform.right;
            var up = cam.transform.up;
            var at = W(hit.fog.p, .86f);
            // Project the rear veil through the guardian's wing without shifting the indicated target.
            if (!cam.orthographic) at = Vector3.Lerp(at, cam.transform.position, .26f);
            else at -= cam.transform.forward * 3;
            batch.Stamp(Brush.Haze, at, right * .78f, up * .78f, new Color(.29f, .19f, .35f, .94f));
            batch.Stamp(Brush.Star, at, right * .54f, up * .54f, new Color(1, .92f, .53f));
        }

        void Mark(ref Renderer mark, string shape, Vector3 at, Color ink)
        {
            if (!mark)
            {
                bool link = shape == "link";
                mark = Stamp(aimRoot, shape + " aim mark", link ? Solid : PropFx.Ink(shape), ink, Vector3.one * .62f);
                if (link)
                {
                    // Two interlocking painted loops in one immutable batch.
                    mark.enabled = false;
                    mark.transform.rotation = Quaternion.identity;
                    mark.transform.localScale = Vector3.one * .61f;
                    var loops = new GaleBrush(mark.transform, "link", guideInk, arenaOwned, 2, 4);
                    var along = new Vector3(.56f, .26f, 0);
                    var across = new Vector3(-.18f, .38f, 0);
                    var center = mark.transform.position;
                    loops.Stamp(Brush.Halo, center - .24f * along, along, across, ink);
                    loops.Stamp(Brush.Halo, center + .24f * along, along, across, ink);
                    loops.Flush();
                }
                var back = Stamp(mark.transform, "ink backing", Soft, new Color(.23f, .21f, .26f, .92f), Vector3.one * 1.46f);
                if (link) back.transform.localScale = new Vector3(1.38f, .88f, 1);
                back.transform.localPosition = Vector3.forward * .02f; back.sortingOrder = 2;
                mark.sortingOrder = 3;
            }
            if (!activeMarks.Contains(mark))
            {
                // 12-12 (QR, review round 9): Track hollow predictions without reading renderer names in Update. 建议
                activeMarks.Add(mark); mark.gameObject.SetActive(true);
                if (shape == "heartline") heartMarks.Add(mark);
                // 12-12 (QR, review round 9): Marker warmup can run on an unframed arena. 建议
                mark.transform.position = at; var cam = Camera.main;
                if (cam) mark.transform.rotation = cam.transform.rotation;
                PropFx.Tint(mark, ink);
            }
            else if (ink == PropFx.Gold) PropFx.Tint(mark, ink);
        }

        // 12-12 (QR, review round 9): Prepare every prediction and circle renderer before input, so the first precise drag and last hit are allocation-free here. 建议
        internal void PrepareMarks(List<PetView> team, List<PetView> foes)
        {
            foreach (var pet in foes)
            {
                // 12-13 (QX, battle 2.0): Start from the displayed shell before the first replay event.
                pet.previousShell = pet.revealedShell;
                pet.lastCalm = pet.revealedCalm;
                Mark(ref pet.aimMark, "heartline", pet.Head, Color.white);
                CircleHint(pet, true); CircleHint(pet, false);
            }
            foreach (var pet in team)
                if (pet != null && team.Count > 1) Mark(ref pet.aimMark, "link", pet.Head, new Color(.72f, 1, .89f));
            for (int i = 0; i < orbMarks.Length; i++) Mark(ref orbMarks[i], "star", transform.position, PropFx.Gold);
            HideAim();
        }

        // 12-12 (QR, review round 9): Accept power separately from the fixed pull anchor so a preview cannot change the simulation. 建议
        public void ShowAim(GaleState g, GaleShot shot, List<PetView> team, List<PetView> foes, Vector3 pullWorld, float power = 1)
        {
            foreach (var mark in activeMarks) mark.gameObject.SetActive(false);
            // 12-12 (QR, review round 9): Update the charged silhouette and ring even for a scripted aim with no pointer down. 建议
            activeMarks.Clear(); heartMarks.Clear();
            SetShooter(team[g.b.me.active]);
            // 12-12 (QT, precision round): Fit the actual outer radius despite the inherited pet scale. Mark the three pull tiers without a global colour change. 建议
            shooter.pull = Mathf.Clamp01(power);
            shooter.charging = true;
            // 12-13 (QX, battle 2.0): A bank can aim away from the recipient. Look at the first foe on the real predicted path.
            if (shooter.tin != null)
            {
                shooter.tin.LookAt = null;
                foreach (var hit in shot.hits)
                    if (hit.kind == "body" && hit.by < 0) { shooter.tin.LookAt = foes[hit.index]; break; }
            }
            // 12-13 (QW, owner feedback): Cinch the painted ring while preserving its tested anchor.
            float radius = GaleFx.PullRadius(shooter.pull);
            shooterPaint.localScale = Vector3.one * (radius / (.84f * shooter.circleScale));
            var tint = shooter.pull < .4f ? new Color(1, .97f, .86f) : shooter.pull < .75f ?
                new Color(1, .88f, .57f) : new Color(1, .69f, .51f);
            PropFx.Tint(warmBand, tint);
            // 12-12 (QT, precision round): Store the same input point and let only the pressure of the stroke vary.
            pullAnchor = pullWorld;
            // 12-12 (QR, review round 9): Replace the previous wind mask on each drag. Include the pull band and the landing between the last dashes. 建议
            fx.windGaps.Clear();
            fx.windGaps.Add(pullWorld);
            fx.windGaps.Add(Vector3.Lerp(pullWorld, shooter.jelly.position, .33f));
            fx.windGaps.Add(Vector3.Lerp(pullWorld, shooter.jelly.position, .67f));
            fx.windGaps.Add(W(shot.end));
            // 12-12 (QT, precision round): The fixed camera basis lets the guide stay resident until the next prediction. 建议
            int used = 0;
            int reserve = shot.hits.Exists(h => h.kind == "mate") ? (team.Count - 1) * 8 : 0;
            var first = shot.hits.Find(h => h.by < 0 && h.kind is not ("wisp" or "fogbreak"));
            var relay = first?.kind == "mate" ? first : null;
            GuidePath(shot, shot.path, -1, MaxDots - reserve, ref used, g.b.me.active, relay);
            foreach (var h in shot.hits)
            {
                if (h.kind == "fogbreak") VeilStar(guide[0], h);
                if (h.kind == "body" && !h.blocked && !g.foes[h.index].fled)
                {
                    var pet = foes[h.index]; var hitter = g.b.me.mons[h.by < 0 ? g.b.me.active : h.by];
                    bool strong = !h.blocked && Gale.ElementFactor(hitter.element, g.foes[h.index].mon.element) > 1;
                    // 12-05 (R7-N02): hollow while it's only a prediction; the solid heart flies only on real contact
                    // 12-12 (QQ, Antigravity round 8 #8): 预测心形跟随画面里的头顶。
                    Mark(ref pet.aimMark, "heartline", AimAnchor(pet, Camera.main),
                        strong ? PropFx.Gold : new Color(1, .70f, .77f));
                }
            }
            for (int slot = 0; slot < team.Count; slot++)
            {
                // 12-12 (QR, review round 9): Avoid a captured predicate allocation on every drag sample. 建议
                if (slot == g.b.me.active) continue;
                bool linked = false;
                foreach (var h in shot.hits)
                    if (h.kind == "mate" && (h.index == slot || h.by == slot)) { linked = true; break; }
                if (!linked) continue;
                var pet = team[slot];
                // 12-12 (QT, precision round): Start a separate contact count for each relay receiver. 建议
                GuidePath(shot, shot.partners[slot], slot, 8, ref used);
                // Further relays keep their mint trajectories. Only the first receiver gets the cuff.
                if (relay != null && relay.index != slot) continue;
                Mark(ref pet.aimMark, "link", AimAnchor(pet, Camera.main), new Color(.72f, 1, .89f));
            }
            for (int i = 0; i < g.orbs.Count; i++)
            {
                var orb = g.orbs[i];
                // Boss light is swept per party member. In ordinary battles TakeOrbs samples only the shooter's path.
                // 12-12 (QR, review round 9): Keep the pickup preview allocation-free after Gale.Preview returns its path. 建议
                bool picked = false;
                if (g.Boss)
                {
                    foreach (var take in shot.orbsTaken) if (take.orb == orb) { picked = true; break; }
                }
                else foreach (var point in shot.path)
                    if ((point - orb.p).Len < Gale.PetR + Gale.OrbR) { picked = true; break; }
                if (picked) Mark(ref orbMarks[i], "star", W(orb.p, 1.02f), PropFx.Gold);
            }
            // 12-12 (QT, precision round): Submit once per changed shot. Preserve the simulation's uncut end marker.
            foreach (var group in guide) group.Flush();
            landing.localScale = Vector3.one * (1.08f + .33f * shooter.pull);
            landing.position = W(shot.end, .10f); landing.gameObject.SetActive(true);
            // 12-12 (QT, precision round): Include the pull in the first scripted preview.
            PullStroke();
        }

        // 12-12 (QT, precision round): Press a single split-tipped swash from the finger towards the visible pet. 建议
        void PullStroke()
        {
            var at = shooter.jelly.position;
            at.y = pullAnchor.y;
            var d = at - pullAnchor;
            var side = Vector3.Cross(d.normalized, Vector3.up);
            // 12-13 (QW, owner feedback): Pull the loose stroke into a thinner, taut ribbon. 建议
            band.Stamp(Brush.Gust, (at + pullAnchor) * .5f + Vector3.up * .25f, d * 1.16f,
                side * (.46f - .23f * shooter.pull), new Color(1, .97f, .86f, .94f));
            band.Flush();
        }

        // 12-12 (QT, precision round): Map a single gust continuously along the existing freehand samples. 建议
        public void ShowRail(List<GV> path)
        {
            if (path.Count < 2) { HideAim(); return; }
            // 12-12 (QT, precision round): A drawn rail gives the same anticipation window as a drag.
            if (shooter != null) shooter.charging = true;
            float total = 0, walked = 0;
            for (int i = 1; i < path.Count; i++) total += (path[i] - path[i - 1]).Len;
            if (total <= 0) { HideAim(); return; }
            var edge = Vector3.zero;
            var color = new Color(.76f, 1, .99f);
            var prev = W(path[0], .18f);
            // 12-12 (QR, review round 9): Even a fast finger can draw a long segment. Space wind exclusions by distance along the existing rail. 建议
            fx.windGaps.Clear();
            var last = W(path[0], .18f);
            fx.windGaps.Add(last);
            for (int i = 0; i < path.Count; i++)
            {
                var at = W(path[i], .18f);
                while ((at - last).sqrMagnitude > .36f * .36f)
                {
                    last = Vector3.MoveTowards(last, at, .36f);
                    fx.windGaps.Add(last);
                }
                // 12-12 (QT, precision round): Keep the textured centre visible through a sharp turn, including the last partial segment. 建议
                if (i == 0) continue;
                float u = walked / total;
                walked += (at - prev).magnitude;
                float v = Mathf.Clamp01(walked / total);
                var side = Vector3.Cross((at - prev).normalized, Vector3.up);
                if (Vector3.Dot(side, edge) < 0) side = -side;
                if (i == 1) edge = side * .12f;
                var next = side * (.11f + .105f * Mathf.Sin(v * Mathf.PI));
                var tint = Color.Lerp(new Color(.76f, 1, .99f), new Color(1, .98f, .76f), v);
                band.Strip(Brush.Gust, prev - edge, prev + edge, at + next, at - next, color, tint,
                    .16f + .69f * u, .16f + .69f * v);
                edge = next; color = tint; prev = at;
            }
            band.Flush();
        }

        public void HideAim()
        {
            // 12-12 (QT, precision round): The cached batches need only an empty submission on cancel or fire.
            foreach (var group in guide) group.Flush();
            // 12-12 (QR, review round 9): Release the aim corridor immediately when the guide goes away. 建议
            fx.windGaps.Clear();
            heartMarks.Clear();
            // 12-12 (QT, precision round): Reset only the gesture. Let the spring unfold through the first travel frames. 建议
            // 12-13 (QX, battle 2.0): A cancelled aim must release the previous target.
            if (shooter != null)
            {
                shooter.pull = 0; shooter.charging = false;
                if (shooter.tin != null) shooter.tin.LookAt = null;
            }
            shooterPaint.localScale = Vector3.one;
            PropFx.Tint(warmBand, new Color(1, .87f, .58f));
            band.Flush();
            foreach (var mark in activeMarks) mark.gameObject.SetActive(false);
            activeMarks.Clear();
            // 12-12 (QT, precision round): Preserve the tested landing marker lifetime.
            landing.gameObject.SetActive(false);
        }

        // One fixed mesh per fill: reveal triangle pairs without allocating geometry as the ring grows.
        public void CalmRing(PetView foe, int calm)
        {
            if (foe == null || !foe.holder) return;
            if (!calmUis.TryGetValue(foe, out var ui))
            {
                var root = PropFx.Child(transform, "calm ring", Vector3.zero);
                root.rotation = Quaternion.Euler(90, 0, 0); root.localScale = Vector3.one * foe.circleScale;
                // 12-07 night (GPT round 4 #7: "thick charcoal hoops pull the eye off the animals and make them look mounted
                // on counters"): a thin, faint track; the pink fill is the one crisp coloured edge 建议 (was .66–.81, alpha .72)
                Stamp(root, "track", Solid, new Color(.40f, .28f, .31f, .34f), Vector3.one, Arc(0, 1, .695f, .785f));
                var mesh = Arc(0, 1, .705f, .775f);
                var fill = Stamp(root, "fill", Solid, Color.white, Vector3.one, mesh);
                fill.transform.localPosition = Vector3.back * .008f;
                ui = new CalmUi { root = root, fill = mesh, renderer = fill, segments = (int)mesh.GetIndexCount(0) / 6, shown = calm };
                calmUis.Add(foe, ui);
            }
            ui.root.gameObject.SetActive(true);
            // 12-13 (QW, owner feedback): Let the ring fill at replay speed. 建议
            ui.shown = Mathf.MoveTowards(ui.shown, calm, fx.Delta * 105);
            int drawn = Mathf.RoundToInt(ui.shown * ui.segments / Gale.CalmMax);
            if (drawn == ui.drawn) return;
            ui.drawn = drawn; ui.renderer.enabled = drawn > 0;
            var part = ui.fill.GetSubMesh(0); part.indexCount = drawn * 6;
            ui.fill.SetSubMesh(0, part, MeshUpdateFlags.DontRecalculateBounds);
            PropFx.Tint(ui.renderer, drawn == ui.segments ? new Color(1, .76f, .79f) : new Color(1, .57f, .66f));
        }

        public void HideCalmRing(PetView foe)
        {
            if (foe != null && calmUis.TryGetValue(foe, out var ui) && ui.root) ui.root.gameObject.SetActive(false);
        }

        // a dashed circle on the ground round a calm wild pet: "draw a circle round it"
        public void CircleHint(PetView foe, bool on)
        {
            if (foe == null) return;
            if (!circleHints.TryGetValue(foe, out var hint) && on)
            {
                hint = new GameObject("circle hint").transform; hint.SetParent(transform, false);
                // 12-12 (QR, review round 9): One indexed annulus replaces fourteen renderers per friend, with the original dash fraction. 建议
                var ring = Stamp(hint, "dash", Solid, new Color(1, .93f, .62f, .9f), Vector3.one, Arc(0, 1, 1.02f, 1.12f, true));
                ring.transform.localRotation = Quaternion.Euler(90, 0, 0);
                circleHints[foe] = hint;
            }
            // 12-12 (QR, review round 9): Park each ring until needed. Avoid repeated hierarchy activation during the gesture. 建议
            if (!hint) return;
            if (hint.gameObject.activeSelf != on) hint.gameObject.SetActive(on);
            if (!on) return;
            // 12-13 (QW, owner feedback): Pulse and rotate the circle hint with its local replay. 建议
            hintPulse += fx.Delta;
            // 12-12 (QR, review round 9): Match the calm fill at the visible feet. The circle input centre is unchanged. 建议
            var at = foe.jelly.position; at.y = transform.position.y + .05f;
            hint.position = at;
            hint.localScale = Vector3.one * (1 + .06f * Mathf.Sin(hintPulse * 4)) * foe.circleScale;
            hint.Rotate(0, fx.Delta * 40, 0, Space.World);
        }

        // a flat ring from `from` to `to` (0..1 of a turn, starting at the top and going clockwise as seen from the front)
        // 12-12 (QR, review round 9): Three small spans per dash followed by a gap. Full progress rings retain their original subdivisions. 建议
        Mesh Arc(float from, float to, float inner, float outer, bool dashed = false)
        {
            var m = new Mesh { name = "arc", hideFlags = HideFlags.DontSave }; arenaOwned.Add(m);
            // 12-12 (QR, review round 9): Share the endpoints within each painted dash and omit the connecting triangles. 建议
            int seg = dashed ? 14 * 4 - 1 : Mathf.Max(2, Mathf.CeilToInt((to - from) * 64));
            var v = new Vector3[(seg + 1) * 2]; var uv = new Vector2[v.Length]; var tri = new int[(dashed ? 14 * 3 : seg) * 6];
            for (int i = 0; i <= seg; i++)
            {
                // 12-12 (QR, review round 9): Each dash begins at the old angle and covers .045 of a turn. 建议
                float t = (dashed ? (i / 4) / 14f + (i % 4) * .015f : Mathf.Lerp(from, to, i / (float)seg)) * Mathf.PI * 2;
                var d = new Vector3(Mathf.Sin(t), Mathf.Cos(t), 0);
                v[i * 2] = d * inner; v[i * 2 + 1] = d * outer;
                uv[i * 2] = new Vector2(0, .5f); uv[i * 2 + 1] = new Vector2(1, .5f);
                // 12-12 (QR, review round 9): Skip gaps without leaving uninitialized indices. 建议
                if (i == seg || (dashed && i % 4 == 3)) continue;
                int k = (dashed ? i - i / 4 : i) * 6, a = i * 2;
                tri[k] = a; tri[k + 1] = a + 1; tri[k + 2] = a + 2; tri[k + 3] = a + 1; tri[k + 4] = a + 3; tri[k + 5] = a + 2;
            }
            m.vertices = v; m.uv = uv; m.triangles = tri; m.RecalculateBounds();
            return m;
        }
    }
}
