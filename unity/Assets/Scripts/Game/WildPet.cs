using Lingmu.Rules;
using Lingmu.World;
using TMPro;
using UnityEngine;

namespace Lingmu.Game
{
    public class WildPet : MonoBehaviour
    {
        public string id, species, temper;
        public int level;
        public Transform model;
        public float meter, cooldown;
        public string mode = "calm";
        public Vector2 face = Vector2.down;
        ExpeditionArea area;
        // 12-12 (QR, review round 9): Keep visual squash off the encounter root and the model's ground-contact offset.
        Vector3 home, target, restSite;
        Transform pose;
        PetLife life;
        Blink blink; Animator anim;
        ExpeditionRing noticeRing;
        public const float TagRange = 4.5f, RingRange = 8f; // 建议：名牌和地圈的可见距离（米）
        public string DisplayName { get; private set; }
        public string StateMark { get; private set; }
        public float Suspicion { get; private set; }
        public bool Alarmed { get; private set; }
        string fidget;
        bool landingPose;
        // 12-13 (QX-N, numbers/story): A sustained nap or snack can be observed once even if it began off screen.
        bool observed;
        int minutesOffset;
        bool restingRoute, speedParam;
        float modelHeight = .65f;
        float MoveSpeed => (mode == "flee" ? 120 : mode == "charge" ? 95 : 36) / GameSession.PxPerMeter;
        float modeUntil, wanderAt, phase, forageAt, rouseUntil, seekUntil, tilt, curl;
        // 12-12 (QR, review round 9): The shared coat motion handles start and stop, independent of the wild turn.
        float lastYaw, turnLean;

        // 12-12 (QQ, GPT round 8 #1): Cache shader property IDs for initial placement and subsequent coat rebuilds.
        static readonly int FogKeepId = Shader.PropertyToID("_FogKeep");
        static readonly int DorsalId = Shader.PropertyToID("_Dorsal");

        // 12-12 (QR, review round 9): Keep the ink clearer than the coat and pass the same facing plane to both LODs.
        static readonly int OutlineFogKeepId = Shader.PropertyToID("_OutlineFogKeep");
        static readonly int WildAxisId = Shader.PropertyToID("_WildAxis");

        // 12-12 (QR, review round 9): Keep the wild facing data in the same block as the existing coat controls.
        static void SetWildValues(MaterialPropertyBlock block, Vector4 axis)
        {
            block.SetFloat(FogKeepId, 0.45f);
            // 12-12 (QR, review round 9): Retain 85% of the outline colour, leaving the coat at 45% 建议
            block.SetFloat(OutlineFogKeepId, 0.85f);
            block.SetVector(WildAxisId, axis);
            block.SetFloat(DorsalId, 1f);
        }

        // 12-12 (QQ, GPT round 8 #1): Include inactive LODs but restrict overrides to the placed wild model, not its tag or notice ring.
        internal void RefreshWildShading()
        {
            var block = new MaterialPropertyBlock();
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                // 12-12 (QR, review round 9): Map the pet's forward to signed mesh depth once, including import turns and scale.
                if (r.name == "contact shadow") continue;
                var forward = r.localToWorldMatrix.transpose.MultiplyVector(transform.forward);
                var box = r.localBounds;
                var e = Vector3.Scale(forward, box.extents);
                float reach = Mathf.Abs(e.x) + Mathf.Abs(e.y) + Mathf.Abs(e.z);
                var axis = reach > 0 ? new Vector4(forward.x, forward.y, forward.z, -Vector3.Dot(forward, box.center)) / reach : Vector4.zero;
                // 12-12 (QQ, GPT round 8 #1): Existing per-slot blocks take precedence; merge only those already present so other slots still inherit renderer overrides.
                if (r.HasPropertyBlock())
                {
                    int slots = r.sharedMaterials.Length;
                    for (int slot = 0; slot < slots; slot++)
                    {
                        r.GetPropertyBlock(block, slot);
                        if (block.isEmpty) continue;
                        // 12-12 (QR, review round 9): Existing slot overrides need the same axis as the renderer.
                        SetWildValues(block, axis);
                        r.SetPropertyBlock(block, slot);
                    }
                }
                // 12-12 (QQ, GPT round 8 #1): Preserve existing renderer properties while covering the body, its Toon ink pass and all appended fur slots.
                r.GetPropertyBlock(block);
                // 12-12 (QR, review round 9): Cover shared coat slots without mutating the cached materials.
                SetWildValues(block, axis);
                r.SetPropertyBlock(block);
            }
        }

        public bool TryLandingIdle()
        {
            if (fidget is "eat" or "sleep") return true;
            // A resting actor can nibble in place without changing its route, sleep modifier, detection or RNG.
            // 12-13 (QW, owner feedback): Let the first nibble read during a brief landing. 建议
            landingPose = mode == "calm" && (target - transform.position).sqrMagnitude <= .0039f && PetClips.Play(anim, "eat", .15f);
            return landingPose;
        }

        public void Init(ExpeditionArea a, string wildId, string sp, int lv, Vector3 at)
        {
            area = a; id = wildId; species = sp; level = lv; temper = Stealth.TemperOf(sp);
            home = target = at; transform.position = at;
            float angle = Random.value * Mathf.PI * 2; face = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            float h = modelHeight = PetClips.Height(sp, false);   // the size it keeps at home
            // 12-12 (QR, review round 9): Scale about the planted feet. Leave the collider, notice ring and tag on the logical root.
            pose = PropFx.Child(transform, "pose", Vector3.zero);
            model = ModelLibrary.PlacePet("pet_" + sp, pose, at, PetClips.Body(sp, false), 0).transform;
            // 12-13 (QW, owner feedback): Normalize gaze and turn steps to the actual wild size.
            life = PetLife.Add(model.gameObject, sp, transform, h);
            // 12-12 (QQ, GPT round 8 #1): Opt in once after placement has built the model and its initial shell slots, never from Update.
            RefreshWildShading();
            anim = model.GetComponentInChildren<Animator>(); blink = model.GetComponentInChildren<Blink>();
            if (anim && anim.runtimeAnimatorController)
            {
                anim.applyRootMotion = false;
                foreach (var p in anim.parameters) if (p.name == "Speed" && p.type == AnimatorControllerParameterType.Float) speedParam = true;
            }
            SolidBody.Add(gameObject, sp is "starbear" or "shark" ? .34f : .29f);
            DisplayName = GameData.Species(sp).name;
            WorldTag.ForWild(this, h + .32f);
            noticeRing = ExpeditionRing.Create(transform, "notice ring", at + Vector3.up * ExpeditionRing.GroundLift,
                (float)Stealth.Radius / GameSession.PxPerMeter, false);
            cooldown = Time.time + 3; phase = Random.value * 6;
            int hash = 0; foreach (char ch in wildId) hash = (hash * 31 + ch) & 1023;
            minutesOffset = hash % 42;
        }

        public static Color ElementColor(string el) => el switch
        {
            "水" => new Color(.30f, .62f, .9f), "火" => new Color(.93f, .45f, .25f), "森" => new Color(.38f, .7f, .3f),
            "光" => new Color(.95f, .75f, .2f), "暗" => new Color(.55f, .35f, .7f), _ => new Color(.6f, .55f, .5f)
        };
        static Vector2 Px(Vector3 p) => new Vector2(p.x, -p.z) * GameSession.PxPerMeter;
        public float GroundDistanceSquared(Vector3 at)
        {
            var delta = transform.position - at;
            return delta.x * delta.x + delta.z * delta.z;
        }
        public (float dist, float angle, string stealth) StealthTo(Vector3 player)
        {
            var d = Px(player) - Px(transform.position);
            float a = (float)Stealth.AngleFromFacing(face.x, face.y, d.x, d.y);
            return (d.magnitude, a, Stealth.StealthOf(meter, a));
        }

        void EndFidget()
        {
            if (fidget == null && !landingPose) return;
            landingPose = false;
            observed = false;
            if (blink) blink.Hold = false;
            if (anim && anim.runtimeAnimatorController && anim.HasState(0, Animator.StringToHash("Move")))
                // 12-13 (QW, owner feedback): Clear a fidget quickly when notice takes over. 建议
                anim.CrossFadeInFixedTime("Move", .12f, 0);
            fidget = null;
        }
        void BeginFidget(string what)
        {
            if (fidget == what) return;
            EndFidget(); fidget = what; target = transform.position;
            // 12-13 (QW, owner feedback): Keep the same transition as a companion using the same clip. 建议
            PetClips.Play(anim, what, .15f);
            if (blink) blink.Hold = what == "sleep";
            forageAt = Time.time + .24f;
        }

        public void Noticed()
        {
            EndFidget(); restingRoute = false; meter = 1;
            mode = temper == "bold" ? "charge" : "flee";
            modeUntil = Time.time + (mode == "charge" ? 6 : 3.5f);
            rouseUntil = modeUntil + 3;
            if (mode == "flee") HopAway(170);
        }
        public void HopAway(float farPx = 70)
        {
            EndFidget(); restingRoute = false;
            var away = Vector3.ProjectOnPlane(transform.position - area.Player.position, Vector3.up).normalized;
            var t = transform.position + away * (farPx / GameSession.PxPerMeter);
            target = area.Walkable(t) ? t : home; wanderAt = rouseUntil = Time.time + 3;
        }
        public void AfterBattle(string result)
        {
            cooldown = Time.time + (result == "lose" ? 8 : 4); mode = "calm"; meter = 0; HopAway();
        }
        bool NapTime(int minutes)
        {
            int t = minutes % 1440;
            if (species == "starbear") return t >= 1140 || t < 360;
            if (species == "shadecat") return t >= 480 && t < 1050;
            return t >= 690 + minutesOffset && t < 765 + minutesOffset;
        }
        void CalmBehaviour(int clock, bool suspicious)
        {
            if (suspicious)
            {
                EndFidget(); restingRoute = false; target = transform.position;
                rouseUntil = Time.time + 2.5f; wanderAt = Time.time + .7f; return;
            }
            if (NapTime(clock) && Time.time >= rouseUntil)
            {
                if (!restingRoute)
                {
                    EndFidget(); restingRoute = true;
                    restSite = area.RestPlace(species, home); seekUntil = Time.time + 5.4f;
                }
                if (fidget != "sleep") target = restSite;
                if ((transform.position - restSite).sqrMagnitude < .13f || Time.time >= seekUntil) BeginFidget("sleep");
                return;
            }
            if (restingRoute) { EndFidget(); restingRoute = false; wanderAt = 0; }
            if (Time.time < wanderAt) return;
            EndFidget();
            float roll = Random.value;
            if (roll < .32f)
            {
                BeginFidget(roll < .16f ? "eat" : roll < .25f ? "sit" : "happy");
                wanderAt = Time.time + Random.Range(2.2f, 4.1f); return;
            }
            for (int i = 0; i < 7; i++)
            {
                var t = home + new Vector3(Random.Range(-1.48f, 1.48f), 0, Random.Range(-1.1f, 1.1f));
                if (area.Walkable(t)) { target = t; break; }
            }
            wanderAt = Time.time + Random.Range(2.5f, 5.8f);
        }

        void Update()
        {
            var g = GameSession.I;
            if (!g || !area || !g.player) return;
            if (g.Battle != null) { noticeRing.Show(0); return; }
            float dt = Mathf.Min(Time.deltaTime, .05f);
            var p = g.player.position; var look = StealthTo(p);
            bool paused = g.Clock.Paused;
            bool suspicious = false, moving = false;
            // 12-12 (QR, review round 9): Measure only this frame's accepted travel, including clipped and axis-only steps.
            var beforeStep = transform.position;
            if (!paused)
            {
                if (mode == "calm" && Time.time > cooldown)
                {
                    float next = (float)Stealth.NoticeStep(meter, look.dist, look.angle, dt,
                        Player.PlayerMover.LastPush < Stealth.SneakPush, area.PlayerCovered(), Night.IsFoggy(g.S.clock));
                    // Only positive detection is halved. Forgetting the player still runs at the normal rate.
                    meter = fidget == "sleep" && next > meter ? meter + .5f * (next - meter) : next;
                    if (meter >= .99999f) Noticed();
                }
                else if (mode != "calm" && Time.time > modeUntil) { mode = "calm"; meter = .6f; wanderAt = 0; }
                suspicious = mode == "calm" && look.dist <= Stealth.Radius && meter >= Stealth.Look;
                if (mode == "charge")
                {
                    target = p;
                    if (look.dist > Stealth.Radius * 1.6f) { mode = "calm"; meter = .5f; target = home; }
                }
                else if (mode == "calm") CalmBehaviour(g.S.clock, suspicious);
                var to = Vector3.ProjectOnPlane(target - transform.position, Vector3.up);
                float speed = MoveSpeed;
                if (to.sqrMagnitude > .0039f && fidget == null)
                {
                    var step = Vector3.ClampMagnitude(to, speed * dt); var n = transform.position + step;
                    if (!area.Walkable(n))
                    {
                        n = transform.position + Vector3.right * step.x;
                        if (Mathf.Abs(step.x) < .0001f || !area.Walkable(n)) n = transform.position + Vector3.forward * step.z;
                    }
                    if (area.Walkable(n) && (n - transform.position).sqrMagnitude > .0000001f)
                    { face = new Vector2(to.x, -to.z).normalized; transform.position = n; moving = true; }
                    else wanderAt = 0;
                }
                if (suspicious)
                {
                    var d = p - transform.position; if (d.sqrMagnitude > .001f) face = new Vector2(d.x, -d.z).normalized;
                }
                if (fidget == "eat" && Time.time >= forageAt)
                {
                    PropFx.Bits(transform.position + transform.forward * .24f + Vector3.up * .14f, "leaf",
                        PropFx.Green, new Color(.85f, .87f, .41f), 4, .31f, .17f, .055f, .59f);
                    forageAt = Time.time + 1.12f;
                }
            }
            var fw = new Vector3(face.x, 0, -face.y);
            if (fw.sqrMagnitude > .01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(fw), 1 - Mathf.Exp(-10 * dt));
            // 12-12 (QR, review round 9): Match stride to displacement. Fidgets and the landing nibble retain their authored rate. 建议
            bool nap = fidget == "sleep", busy = fidget != null || landingPose;
            // 12-13 (QX-N, numbers/story): Credit a nearby, on-screen action, including the landing snack. Ignore ordinary idle and menus. 建议
            if (!observed && !paused && (nap || fidget == "eat" || landingPose) && GroundDistanceSquared(p) <= 36f)
            {
                var cam = Camera.main;
                if (cam)
                {
                    var screen = cam.WorldToViewportPoint(transform.position + Vector3.up * (modelHeight * .5f));
                    if (screen.z > 0 && screen.x >= 0 && screen.x <= 1 && screen.y >= 0 && screen.y <= 1)
                    {
                        Growth.Observe(g.S, species, nap ? "sleep" : "eat");
                        observed = true;
                    }
                }
            }
            float v = moving ? (transform.position - beforeStep).magnitude / Mathf.Max(.001f, Time.deltaTime) : 0;
            if (speedParam) PetClips.Travel(anim, species, v, modelHeight, busy);
            phase += dt * (moving ? 9 : nap ? 2.0f : 2.7f);
            curl = Mathf.Lerp(curl, nap ? 1 : 0, 1 - Mathf.Exp(-5 * dt));
            float yawNow = transform.eulerAngles.y, yawRate = Mathf.DeltaAngle(lastYaw, yawNow) / Mathf.Max(dt, 1e-4f); lastYaw = yawNow;
            turnLean = Mathf.Lerp(turnLean, moving ? Mathf.Clamp(-yawRate * .03f, -8, 8) : 0, 1 - Mathf.Exp(-10 * dt));

            // 12-12 (QR, review round 9): Read detection without steering it. Raise ears and follow the player through the body's slower turn. 建议
            bool alert = !busy && (suspicious || mode == "charge");
            tilt = Mathf.Lerp(tilt, suspicious ? 4 + 3 * Mathf.Sin(phase) : 0, 1 - Mathf.Exp(-7 * dt));
            // 12-13 (QW, owner feedback): Calm pets can glance at a nearby player. This never changes the detection-facing vector or meter. 建议
            life.Aim(dt, !paused && !moving && !busy && mode == "calm", p + Vector3.up * (.7f * GameSession.HeroHeight) - transform.position,
                alert ? 1 : 0, roll: tilt, authored: busy);
            // 12-12 (QR, review round 9): Preload a small crouch as notice fills. The authored sleep and eat already lower the muzzle. 建议
            float crouch = suspicious ? .026f * Mathf.InverseLerp(.88f, 1f, meter) : 0;
            pose.localScale = life.Body(dt, v, curl * .095f, moving && mode != "calm", -crouch);
            // 12-13 (QW, owner feedback): Bank through a stationary alert turn as well as during the chase. 建议
            pose.localRotation = Quaternion.Euler(0, 0, turnLean + life.Bank + (life.HasHead ? 0 : tilt));
            if (!anim) pose.localPosition = Vector3.up * (Mathf.Abs(Mathf.Sin(phase)) * (moving ? .077f : .013f));
            // 12-05 review: "?" from the first hint of suspicion (as before P10), the meter feeds the label's bar.
            StateMark = mode != "calm" ? "!" : nap ? "zzz" : meter > .04f && meter < 1 && look.dist <= Stealth.Radius ? "?" : null;
            Suspicion = meter > .02f && meter < 1 ? meter : 0; Alarmed = meter >= Stealth.Look;
            float metres = Mathf.Sqrt(GroundDistanceSquared(p));
            noticeRing.Show(1 - Mathf.InverseLerp(TagRange, RingRange, metres));

            if (!paused && Time.time > cooldown && look.dist < 34)
            {
                cooldown = Time.time + 4;
                if (!area.Encounter(this, mode == "calm" && meter < 1)) HopAway();
            }
        }
    }

    public class WorldTag : MonoBehaviour
    {
        // Wild labels exist only in the screen overlay. Their world anchor has no native renderer to leak through scenery.
        public WildPet Wild { get; private set; }
        public static void ForWild(WildPet pet, float height)
        {
            var anchor = PropFx.Child(pet.transform, "tag", Vector3.up * height).gameObject.AddComponent<WorldTag>();
            anchor.Wild = pet;
        }
        TextMeshPro text, mark;
        SpriteRenderer balloon;
        Transform bar, barFill;
        Renderer fill;
        string mood;
        float shownAt, markY, markSize;
        static Material flat;
        public static WorldTag Bubble(Transform parent, float height)
        {
            var t = PropFx.Child(parent, "mood", Vector3.up * height).gameObject.AddComponent<WorldTag>();
            t.MakeMark(0, 2.85f); return t;
        }
        public static WorldTag Create(Transform parent, string label, float height, Color bg)
        {
            var t = PropFx.Child(parent, "tag", Vector3.up * height).gameObject.AddComponent<WorldTag>();
            t.text = MakeText(t.transform, label, 2.2f, Color.white, Vector3.zero);
            t.text.fontStyle = FontStyles.Bold; t.text.outlineWidth = .12f; t.text.outlineColor = bg;
            // a small element-tinted pill behind the level, so it reads on dark leaves and at night (11-27 review)
            var pill = new GameObject("pill").AddComponent<SpriteRenderer>(); pill.transform.SetParent(t.text.transform, false);
            pill.sprite = UI.UiKit.Capsule; pill.drawMode = SpriteDrawMode.Sliced; pill.size = new Vector2(.64f, .3f);
            var pc = Color.Lerp(bg, new Color(.25f, .17f, .12f), .45f); pc.a = .88f; pill.color = pc;
            pill.transform.localPosition = new Vector3(0, -.01f, .006f); pill.sortingOrder = -1;
            t.MakeMark(.43f, 3.1f);
            if (!flat) flat = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default"));
            Transform Quad(string name, Color c)
            {
                var q = PropFx.Piece(t.transform, name, Vector3.zero, Vector3.one, c, PrimitiveType.Quad);
                var r = q.GetComponent<Renderer>(); r.sharedMaterial = flat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                return q.transform;
            }
            t.bar = Quad("notice", new Color(.22f, .14f, .09f));
            t.bar.localPosition = new Vector3(0, .24f, .002f); t.bar.localScale = new Vector3(.5f, .08f, 1);
            t.barFill = Quad("fill", PropFx.Gold); t.fill = t.barFill.GetComponent<Renderer>();
            t.SetMeter(0, false); return t;
        }
        void MakeMark(float y, float size)
        {
            markY = y; markSize = size; mark = MakeText(transform, "", size, Color.white, Vector3.up * y);
            mark.fontStyle = FontStyles.Bold; mark.outlineWidth = .22f; mark.outlineColor = new Color(.37f, .24f, .28f);
            mark.gameObject.SetActive(false);
        }
        static TextMeshPro MakeText(Transform parent, string value, float size, Color c, Vector3 pos)
        {
            var go = PropFx.Child(parent, "text", pos).gameObject;
            var t = go.AddComponent<TextMeshPro>(); t.font = UI.UiKit.Bold; t.text = value; t.fontSize = size;
            t.color = c; t.alignment = TextAlignmentOptions.Center; t.rectTransform.sizeDelta = new Vector2(2, .6f);
            t.textWrappingMode = TextWrappingModes.NoWrap; return t;
        }
        public void SetText(string s) { if (text) text.text = s; }
        public void SetMeter(float v, bool hot)
        {
            if (!bar) return;
            bool on = v > 0;
            if (bar.gameObject.activeSelf != on) { bar.gameObject.SetActive(on); barFill.gameObject.SetActive(on); }
            if (!on) return;
            v = Mathf.Clamp01(v); barFill.localScale = new Vector3(.46f * v, .05f, 1);
            barFill.localPosition = new Vector3(-.23f + .23f * v, .24f, 0);
            PropFx.Tint(fill, hot ? new Color(.97f, .53f, .23f) : PropFx.Gold);
        }
        public void SetAlert(bool on) => SetMood(on ? "!" : null, new Color(1, .48f, .34f));
        public void SetMood(string s, Color color)
        {
            if (s == mood) return;
            mood = s; mark.gameObject.SetActive(s != null);
            if (s == null) return;
            mark.text = s; shownAt = Time.time;
            // 12-07 (GPT review "Granny's pale sentence disappears against grass and cream trim"): a spoken sentence is dark
            // type on a small matte cream balloon; the short marks (!, ?, zZ, notes) keep their bright outlined look
            bool sentence = s.Length > 2;
            if (sentence && !balloon)
            {
                balloon = new GameObject("balloon").AddComponent<SpriteRenderer>(); balloon.transform.SetParent(mark.transform, false);
                balloon.sprite = UI.UiKit.Capsule; balloon.drawMode = SpriteDrawMode.Sliced;
                balloon.color = new Color(.99f, .96f, .89f, .97f);
                balloon.transform.localPosition = new Vector3(0, .005f, .006f); balloon.sortingOrder = -1;
            }
            if (balloon) balloon.gameObject.SetActive(sentence);
            mark.fontSize = sentence ? 2.1f : markSize;
            mark.color = sentence ? new Color(.33f, .23f, .17f) : color;
            mark.outlineWidth = sentence ? 0 : .22f;
            if (sentence)
            {
                var size = mark.GetPreferredValues(s);
                balloon.size = new Vector2(size.x + .26f, Mathf.Max(size.y, .2f) + .14f);   // 建议 padding
            }
        }
        void LateUpdate()
        {
            if (Wild) return;
            var cam = Camera.main;
            if (cam)
            {
                var d = transform.position - cam.transform.position;
                if (d.sqrMagnitude > .001f) transform.rotation = Quaternion.LookRotation(d, Vector3.up);
            }
            if (mood == null) return;
            float age = Time.time - shownAt;
            float p = Mathf.Clamp01(age / .18f) - 1;
            mark.transform.localScale = Vector3.one * (.7f + .3f * (1 + 3 * p * p * p + 2 * p * p));
            mark.transform.localPosition = Vector3.up * (markY + .034f * Mathf.Sin(age * 3.8f));
        }
    }
}
