// 12-12 (QR, review round 9): One method per replay beat. All coordinates are visual, including the clipped hop toward a new friend. 建议
using Lingmu.Rules;
using UnityEngine;
using Pet = Lingmu.World.GaleArena.PetView;

namespace Lingmu.World
{
    internal sealed partial class GaleFx
    {
        // 12-13 (QW, owner feedback): Each element supplies a glyph, a painted path, four impact frames and an open footprint. 建议
        static int ElementIndex(Pet p) => (p.tail.moveElement ?? p.element) switch
        {
            "火" => 0, "水" => 1, "光" => 2, "暗" => 3, "森" => 4, _ => 5
        };
        static Brush Glyph(Pet p) => (Brush)((int)Brush.Ember + ElementIndex(p));
        static Brush Seal(Pet p) => (Brush)((int)Brush.Seal + ElementIndex(p));

        // 12-13 (QW, owner feedback): WildActs selects the first damaging move. Bind its element once, including tackles by fire and water pets. 建议
        bool movesBound;
        void BindWildMoves(System.Collections.Generic.List<Pet> pets)
        {
            movesBound = true;
            if (!battle || battle.State == null) return;
            var foes = battle.State.foes;
            int index = 0;
            foreach (var pet in pets)
            {
                if (!pet.foe || pet.boss || index >= foes.Count) continue;
                var mon = foes[index++].mon;
                if (mon.species != pet.species || mon.skills == null) continue;
                pet.tail.moveElement = Elements.Normal;
                foreach (var id in mon.skills)
                {
                    var skill = GameData.Skill(id);
                    if (skill.power <= 0) continue;
                    pet.tail.moveElement = skill.element;
                    break;
                }
            }
        }

        // 12-13 (QW, owner feedback): Keep the strength underwash. Gather a pair of marks at the flanks without drawing across the guide. 建议
        const float ChargeTime = .36f;
        void Gather(Pet pet)
        {
            // 12-13 (QW, owner feedback): Capture and release share one beat even during a slow aiming screenshot. 建议
            if (pet.tail.chargeAt < 0) pet.tail.chargeAt = clock;
            float age = clock - pet.tail.chargeAt;
            float k = Mathf.SmoothStep(0, 1, age / ChargeTime);
            var at = Ground(pet.jelly.position);
            if (pet.pull > 0)
            {
                float diameter = 2 * Mathf.Lerp(.8f, 1.4f, pet.pull);
                paint.Stamp(Brush.Haze, at, Vector3.right * diameter, Vector3.forward * diameter, Alpha(Milk, .25f + .14f * pet.pull));
            }
            float h = pet.DisplayHeight;
            float breath = reduced ? 0 : .025f * Mathf.Sin(age * 6);
            // 12-13 (QW, owner feedback): Gather the perimeter towards the compressed paws before the outward kick. 建议
            var axis = Radial(.52f * k) * (h * (1.49f - .26f * k + breath));
            skills.Stamp(Seal(pet), at, axis, Vector3.Cross(axis, Up), Alpha(Color.white, .32f + .38f * k));
            int count = Detail == 0 ? 1 : 2;
            for (int i = 0; i < count; i++)
            {
                float side = i == 0 ? -1 : 1;
                var spot = at + right * (side * h * (.79f - .14f * k)) + Up * (h * (.14f + .22f * k + breath));
                float size = h * (.20f + .14f * k) * (i == 0 ? 1 : .73f);
                skills.Stamp(Glyph(pet), spot, right * size, up * size, Alpha(Color.white, .62f + .36f * k), true);
                accents++;
            }
        }

        // 12-13 (QW, owner feedback): Keep the kick at the release position, including direct Fire calls without a held aim. 建议
        internal void Launch(Pet p, Vector3 forward)
        {
            var feet = Ground(p.jelly.position);
            p.tail.chargeAt = -1;
            float h = p.DisplayHeight;
            Emit(Seal(p), feet, default, h * 1.23f, .18f, Alpha(Color.white, .84f),
                spin: 1.6f, angle: .52f, end: h * 1.61f, flat: true);
            var wake = (Brush)((int)Brush.Wake + ElementIndex(p));
            for (int side = -1; side <= 1; side += 2)
                Emit(wake, feet, forward, h, .12f, Color.white, angle: side);
        }

        // 12-13 (QW, owner feedback): Clear the gold selector on both sides. Show the soft cloud immediately, including the first redraw. 建议
        void Kick(in Fleck f, float k)
        {
            var forward = f.velocity;
            var wing = Vector3.Cross(Up, forward) * f.angle;
            float h = f.size, open = 1 - (1 - k) * (1 - k);
            var paw = f.start + h * (wing * .28f - forward * .11f);
            var root = paw + h * (wing * (.16f + .18f * open) - forward * (.32f + .35f * open));
            var tint = Alpha(Color.white, 1 - Mathf.SmoothStep(0, 1, (k - .55f) / .45f));
            var edge = Vector3.Cross(Up, (paw - root).normalized) * (h * .13f);
            skills.Strip(f.brush, root - edge, root + edge, paw + edge, paw - edge, tint, tint, .09f, .98f);
            var dust = root + Up * (h * (.11f + .085f * open));
            float span = h * (.28f + .20f * open);
            impact.Stamp(Brush.MilkCloud, dust, right * span, up * (.78f * span), Alpha(tint, .91f), true);
        }

        // 12-12 (QT, precision round): Keep a bank local to the moss and star fan so it cannot shake the next aim. 建议
        internal void Bank(Vector3 at, Vector3 normal, float hard)
        {
            var spot = Ground(at) + Up * .55f + front * .22f;
            var toward = new Vector2(-Vector3.Dot(right, normal), -Vector3.Dot(up, normal));
            // 12-13 (QV, review round 11): Banks retain the smaller spark fan without a pet slash.
            Fan(spot, spot, toward, .53f + .24f * hard, 4, Color.white, false);
        }

        // 12-13 (QV, review round 11): A single unscaled deadline gives both pets two frozen frames at 30 Hz, including at double speed. 建议
        const float ContactTime = .065f, SweepTime = .18f;
        internal float ContactUntil { get; private set; }
        enum Weight { Graze, Hit, Crit, Combo }
        // 12-13 (QW, owner feedback): Retain this contact's read-only result until the visible gap is resolved, including same-frame relays. 建议
        readonly (Pet hitter, Pet target, Pet partner, Weight tier, GaleHit data)[] bonks = new (Pet, Pet, Pet, Weight, GaleHit)[12];
        int pending;
        // 12-12 (QT, precision round): Drive the reaction, flash and paint from the same visual weight. 建议
        static float Power(Weight tier) => .68f + .18f * (int)tier;
        internal void Bonk(Pet hitter, Pet target, GaleHit hit, Vector3 normal, Pet partner = null)
        {
            bool pass = hit.kind == "mate";
            bool settled = !pass && !hitter.foe && hit.calm == 0;
            var tier = settled ? Weight.Graze : pass || hit.combo ? Weight.Combo :
                hit.speed < 2.2f || hit.eff < 1 ? Weight.Graze :
                hit.speed >= 7.2f || hit.eff > 1 ? Weight.Crit : Weight.Hit;
            if (pass) target.relayFrom = hitter;
            // 12-13 (QW, owner feedback): Let relay ink age with the other painted layers. 建议
            if (tier == Weight.Combo) comboUntil = clock + .45f;
            // 12-13 (QV, review round 11): A settled friend's tap keeps its squash without replaying the successful strike.
            // 12-13 (QW, owner feedback): Do not infer a skill from the final shot state or from a settled tap.
            if (!settled && pending < bonks.Length) bonks[pending++] = (hitter, target, partner, tier, hit);
            // 12-12 (QT, precision round): Use the same measured speed threshold for guardian and ordinary contacts.
            float power = Power(tier);
            target.struckBy = hitter;
            target.hitAt = Time.unscaledTime;
            // 12-12 (QT, precision round): Keep the camera still on light touches. Freeze only the contacting pair, including a relay. 建议
            target.press = power * (target.boss ? .083f : .165f);
            // 12-13 (QW, owner feedback): Retain the original pair hold and squash, independently of the displayed paint. 建议
            if (!settled)
            {
                WarmHit(target, Mathf.Min(1, power));
                if (hit.calm > 0) target.tail.calmAt = clock + FeedbackDelay;
                // 12-13 (QV merge review): A crit or combo keeps the old calm-hit weight (0.1 s). Ordinary hits stay at 65 ms. 建议
                float stop = tier is Weight.Crit or Weight.Combo ? .10f : ContactTime;
                ContactUntil = hitter.holdUntil = target.holdUntil = target.hitAt + stop;
                if (hit.rail || !string.IsNullOrEmpty(hit.skillNote)) skillUntil = clock + SweepTime;
            }
            if (tier == Weight.Crit || tier == Weight.Combo) Shake(.06f, -normal, hit.speed);
        }

        // 12-13 (QW, owner feedback): Light the existing opaque body and fur in place. Preserve each renderer's probes, blink and facing mask. 建议
        static readonly int CoatHit = Shader.PropertyToID("_GaleHit");
        void WarmHit(Pet pet, float strength)
        {
            pet.tail.flashUntil = strength > 0 ? Time.frameCount + 2 : 0;
            foreach (var surface in pet.surfaces)
            {
                if (!(surface is SkinnedMeshRenderer || surface is MeshRenderer) || !surface) continue;
                surface.GetPropertyBlock(flashBlock);
                flashBlock.SetFloat(CoatHit, strength);
                surface.SetPropertyBlock(flashBlock);
            }
        }

        // 12-13 (QW, owner feedback): Size a body strike at the receiver's depth. Keep the original midpoint for relay handoffs. 建议
        void Burst(Camera cam, (Pet hitter, Pet target, Pet partner, Weight tier, GaleHit data) hit)
        {
            // 12-12 (QT, precision round): Keep the white core at the visible edge while the spray falls back into the scene.
            var at = GaleArena.Contact(cam, hit.hitter, hit.target, out var core);
            bool boss = hit.hitter.boss || hit.target.boss;
            // 12-13 (QW, owner feedback): Keep the measured reaction weight for the accompanying chip fan.
            int tier = (int)hit.tier;
            float power = Power(hit.tier);
            bool strong = hit.tier is Weight.Crit or Weight.Combo;
            // 12-13 (QW, owner feedback): Six chips survive on low tier. Spend the last pair only on a strong high-tier strike. 建议
            int count = Detail == 0 || hit.tier == Weight.Graze ? 6 : strong && Detail == 2 ? 10 : 8;
            var ring = boss ? new Color(.90f, .81f, 1) : tier >= (int)Weight.Crit ? new Color(1, .87f, .58f) : Color.white;
            if (hit.partner != null) Link(hit.partner, hit.hitter);
            // 12-13 (QV, review round 11): Size all slashes against the nearer contact plane, keeping the small core clear of both faces.
            var a = cam.WorldToScreenPoint(HeadPoint(hit.hitter));
            var b = cam.WorldToScreenPoint(HeadPoint(hit.target));
            float depth = cam.WorldToScreenPoint(core).z;
            float head = Mathf.Min(HeadSpan(hit.hitter, a.z), HeadSpan(hit.target, b.z)) * depth;
            // 12-13 (QW, owner feedback): Paint at the struck flank near the paws, in front of the coat and below the eyes. 建议
            bool pass = hit.data.kind == "mate";
            if (!pass)
            {
                var feet = cam.WorldToScreenPoint(hit.target.jelly.position);
                float focal = cam.pixelHeight * .5f * cam.projectionMatrix.m11;
                float width = 2 * hit.target.Footprint;
                float pixels = width * focal / Mathf.Max(.01f, feet.z);
                feet.x += Mathf.Clamp((a.x - b.x) * .32f, -.24f * pixels, .24f * pixels);
                feet.y += pixels * (hit.target.boss ? .19f : .04f);
                at = cam.ScreenToWorldPoint(feet) + Up * .28f + front * .26f;
                feet.z = depth;
                core = cam.ScreenToWorldPoint(feet);
                head = HeadSpan(hit.target, b.z) * depth;
                float body = Mathf.Max(width * depth / Mathf.Max(.01f, b.z), head * 1.25f);
                if (!hit.data.blocked) SkillHit(hit.hitter, hit.target, hit.data, core, body, hit.tier);
            }
            else if (!boss)
            {
                var gap = (a + b) * .5f;
                gap.z = depth;
                core = cam.ScreenToWorldPoint(gap);
                gap.z = cam.WorldToScreenPoint(at).z;
                at = cam.ScreenToWorldPoint(gap);
            }
            // 12-13 (QW, owner feedback): A real strike uses its elemental silhouette and seal in place of the ivory sweep and dust ring.
            Fan(at, core, b - a, power, count, ring, boss, hit.target, head, strong, pass);
            if (pass) Rise(hit.target, Glyph(hit.target), Brush.Glint);
        }

        // 12-13 (QW, owner feedback): The six four-frame banks end before the trail strips. 建议
        internal static bool IsFilm(Brush brush) => (int)brush >= (int)Brush.Film && (int)brush < (int)Brush.Wake;
        static bool IsSeal(Brush brush) => (int)brush >= (int)Brush.Seal && (int)brush < (int)Brush.FogSeal;

        // 12-13 (QW, owner feedback): Hold the third painting through four displayed samples at either replay speed. Extend a strong hit by two frames. 建议
        void DrawFilm(Camera cam, in Fleck f, float age)
        {
            if (age < 0 || age >= f.life || !f.from.jelly || !f.from.holder.gameObject.activeInHierarchy) return;
            float scatter = f.life - .10f;
            int cell = age < .028f ? 0 : age < .059f ? 1 : age < scatter ? 2 : 3;
            float width = Mathf.Lerp(f.size, f.end, Mathf.SmoothStep(0, 1, age / .10f));
            float height = width * (cell < 2 ? .62f : .48f);
            var feet = cam.WorldToScreenPoint(f.start);
            var head = cam.WorldToScreenPoint(HeadPoint(f.from));
            if (feet.z <= 0 || head.z <= 0) return;
            // 12-13 (QW, owner feedback): Keep the footprint fixed as the eye pushes in. Slide the top below the reacting face only while nearby. 建议
            float pixel = feet.z / (.5f * cam.pixelHeight * cam.projectionMatrix.m11);
            float lift = height * .34f;
            if (Mathf.Abs(head.x - feet.x) * pixel < width * .77f)
                lift = Mathf.Min(lift, (head.y - feet.y) * pixel - .34f * HeadSpan(f.from, head.z) * feet.z - height * .5f);
            float fade = 1 - Mathf.SmoothStep(0, 1, (age - scatter) / .10f);
            bursts.Stamp((Brush)((int)f.brush + cell), f.start + up * lift, right * width, up * height, Alpha(f.tint, fade), true);
        }

        // 12-13 (QW, owner feedback): A queued flipbook uses one quad. Airborne bits can follow their owner, while footprints stay at contact. 建议
        void DrawSkill(in Fleck f, float age, float k)
        {
            if (k >= 1) return;
            var brush = f.brush;
            // 12-13 (QW, owner feedback): The two short paw strokes use the same longitudinal texture as the moving ribbon.
            if ((int)brush >= (int)Brush.Wake && (int)brush < (int)Brush.Seal) { Kick(f, k); return; }
            var at = f.start + f.velocity * age - Up * (.5f * f.gravity * age * age);
            if (f.from != null)
            {
                if (!f.from.jelly || !f.from.holder.gameObject.activeInHierarchy) return;
                at += f.from.jelly.position;
            }
            // 12-13 (QW, owner feedback): Keep the seal readable through the numeral, then dry it before half a second. 建议
            float ease = 1 - (1 - k) * (1 - k);
            float size = Mathf.Lerp(f.size, f.end, f.end < f.size ? k * k : ease);
            float fade = 1 - Mathf.SmoothStep(0, 1, (k - .49f) / .51f);
            float angle = f.angle + f.spin * age;
            var vertical = f.flat ? alongTurf : up;
            var x = right * Mathf.Cos(angle) + vertical * Mathf.Sin(angle);
            var y = vertical * Mathf.Cos(angle) - right * Mathf.Sin(angle);
            skills.Stamp(brush, at, x * size, y * size, Alpha(f.tint, fade), !f.flat);
        }

        // 12-13 (QW, owner feedback): Visit only the participant's learned skills. A first note can hide a second, evolved power bonus. 建议
        static string Signature(Mon mon, string note)
        {
            if (mon?.skills == null || string.IsNullOrEmpty(note)) return null;
            // 12-13 (QW, owner feedback): A learned healing song can occupy the first slot even on a full-health elemental boost. 建议
            string first = null, power = null;
            foreach (var key in mon.skills)
            {
                var skill = GameData.Skill(key);
                if (skill.name == note) first = key;
                if (skill.power < 70 || (!string.IsNullOrEmpty(skill.element) && skill.element != mon.element)) continue;
                if (skill.evolution) return key;
                power ??= key;
            }
            return power ?? first;
        }

        // 12-13 (QW, owner feedback): Use the replay slot, never the wild turn's precomputed next shooter or remaining HP. 建议
        void SkillHit(Pet source, Pet target, GaleHit hit, Vector3 core, float body, Weight tier)
        {
            bool incoming = source.foe;
            if (incoming && hit.vigor == 0 && !hit.bondSaved) return;
            var party = battle ? battle.State?.b.me : null;
            int slot = incoming ? hit.index : hit.by >= 0 ? hit.by : (party?.active ?? -1);
            var mon = party != null && slot >= 0 && slot < party.mons.Count ? party.mons[slot] : null;
            string id = Signature(mon, hit.skillNote);
            bool strong = tier is Weight.Crit or Weight.Combo;
            // 12-13 (QW, owner feedback): A graze keeps a head-wide coloured peak. The settled seal stays on the original grass. 建议
            float scale = tier == Weight.Graze ? .83f : strong ? 1.16f : 1;
            var film = (Brush)((int)Brush.Film + 4 * ElementIndex(source));
            Emit(film, core, default, body * .84f * scale, strong ? .365f : .30f, Color.white,
                end: body * 1.36f * scale, from: target);
            float width = 2 * target.Footprint * scale;
            Emit(Seal(source), Ground(target.jelly.position), default, width * 1.12f, strong ? .46f : .40f,
                Alpha(Color.white, .94f), spin: 1.4f, end: width * 1.77f, flat: true, delay: .03f);
            if (id != null) Bits(source, core, id, scale, strong);
            // 12-13 (QW, owner feedback): Pink petals flank a real wild calm gain after the elemental beat. No false heal or boss reward. 建议
            if (!incoming && hit.calm > 0 && !target.boss)
                for (int i = 0; i < (Detail == 0 ? 1 : 2); i++)
                {
                    float side = i == 0 ? 1 : -1;
                    var petal = target.jelly.position + right * (side * target.Footprint) + Up * .34f + front * .18f;
                    Emit(Brush.Blossom, petal, right * (side * .96f) + Up * 2.36f, .30f, .36f, Color.white,
                        gravity: 18, spin: side * 4, delay: FeedbackDelay + i * .03f);
                }

            // 12-13 (QW, owner feedback): Stat passives mitigate only an actual incoming charge. A bond save is a separate gold cue. 建议
            if (incoming)
            {
                // 12-13 (QW, owner feedback): The last exhausted partner can differ from the shooter after an automatic swap.
                lastTired = target;
                if (hit.bondSaved) Rise(target, Brush.Glint, Brush.Guard);
                else if (mon?.skills != null)
                {
                    var learned = mon.skills;
                    // 12-13 (QW, owner feedback): The cradle's defensive beat restores no vigor.
                    if (learned.Contains("cradle")) Rise(target, Brush.Guard, Brush.Glint);
                    else if (learned.Contains("frostmist")) Rise(target, Brush.Frost, Brush.Down);
                    else if (learned.Contains("puff")) Rise(target, Brush.Down, Brush.Breeze);
                    else if (learned.Contains("shell")) Rise(target, Brush.Guard, Brush.Acorn);
                }
            }
            else if (hit.heal > 0) Rise(source, Brush.Mend, id == "cradle" ? Brush.Glint : Brush.Note);
            else if (hit.rail || hit.orb > 0) Rise(source, Brush.Glint, hit.rail ? Brush.Breeze : Glyph(source));
        }

        // 12-13 (QW, owner feedback): Shape and direction distinguish skills sharing a colour. Keep the arc outside the white centre. 建议
        void Bits(Pet source, Vector3 spot, string id, float scale, bool strong)
        {
            var mark = id switch
            {
                "acornrain" => Brush.Acorn, "vortex" => Brush.Vortex, "foxlantern" => Brush.Lantern,
                "eclipse" or "darkmoon" => Brush.Moon, "starfall" => Brush.Glint, _ => Glyph(source)
            };
            bool fall = id is "acornrain" or "starfall" or "darkmoon";
            bool fork = id is "blaze" or "splash";
            int count = Detail == 0 || (!strong && !fork && Detail == 1) ? 1 : 2;
            for (int i = 0; i < count; i++)
            {
                float side = i == 0 ? -1 : 1;
                float width = (id == null ? .32f : .48f) * scale * (i == 0 ? 1 : .67f);
                var offset = right * (side * (fall ? .47f : .18f)) + up * (fall ? .88f : .04f);
                var velocity = right * (side * (fall ? .46f : fork ? 2.45f : 1.69f));
                velocity += up * (fall ? -1.9f : id == "splash" ? 2.38f : 1.42f);
                float spin = id == "vortex" ? 12 : id == "blaze" ? -3 * side : side;
                Emit(i == 0 ? mark : Glyph(source), spot + offset, velocity, width, .39f, Color.white,
                    gravity: id == "splash" ? 10 : fall ? 4 : 1, spin: spin, end: width * .54f, delay: .05f + .047f * i);
            }
        }

        // 12-13 (QW, owner feedback): Lift the two signs beside the moving recipient and retire them with it. Keep the leading sign on low tier. 建议
        void Rise(Pet pet, Brush main, Brush echo)
        {
            float h = pet.DisplayHeight;
            if (main == Brush.Mend)
                Emit(Brush.HealSeal, Ground(pet.jelly.position), default, h, .46f, Alpha(Color.white, .62f), end: h * 1.48f, flat: true);
            int count = Detail == 0 ? 1 : 2;
            for (int i = 0; i < count; i++)
            {
                float side = i == 0 ? -1 : 1;
                var offset = right * (side * .54f * h) + Up * (.32f * h) + front * .24f;
                Emit(i == 0 ? main : echo, offset, up * 1.42f + right * (side * .18f), i == 0 ? .52f : .37f,
                    .55f, Color.white, spin: side * .5f, end: .27f, delay: .04f + i * .08f, from: pet);
            }
        }

        // 12-13 (QW, owner feedback): BurstOrb has the exact recipient and amount. A full-health pickup must never imply a heal. 建议
        internal void OrbHeal(Pet pet, int amount)
        {
            if (amount > 0) Rise(pet, Brush.Mend, Brush.Glint);
        }

        // 12-13 (QW, owner feedback): A bank, relay and body hit share the chip pool but use different contact marks. 建议
        void Fan(Vector3 at, Vector3 core, Vector2 toward, float power, int count, Color ring, bool boss, Pet target = null,
            float head = GaleArena.PetHeight * .5f, bool strong = false, bool pass = false)
        {
            // 12-13 (QV, review round 11): Keep the original reduced bank fan without halving the contact budget again. 建议
            if (target == null && DeviceTier.ReduceParticles) count = (count + 1) / 2;
            Emit(Brush.MilkCloud, at - Up * .34f, wind * .24f + Up * .28f,
                .19f, .24f, Alpha(Milk, .32f), end: .59f * power, delay: .075f);
            // 12-13 (QW, owner feedback): An elemental footprint already covers each successful body hit.
            if (pass)
            {
                float width = target.boss ? 2 * Gale.BossR : target.DisplayHeight;
                Emit(Brush.DryRing, Ground(target.jelly.position), default, width * .83f, .225f,
                    Alpha(Color.Lerp(Milk, ring, .28f), .72f), spin: .54f, angle: R(0, Tau), end: width * (strong ? 2.12f : 1.78f), flat: true);
            }
            // 12-13 (QW, owner feedback): A bank still opens its short dust fan. 建议
            else if (target == null) Emit(Brush.DryRing, at, default, head * .54f, .225f, Alpha(ring, .72f), spin: .54f,
                angle: R(0, Tau), end: head * 2.35f * power);
            if (boss) Emit(Brush.Violet, core, default, head * .72f, .16f, Alpha(Color.white, .64f));
            // 12-13 (QW, owner feedback): The ivory crescent indicates a relay only. It cannot cover an elemental impact.
            if (pass)
            {
                var axis = toward.sqrMagnitude > 0 ? (right * toward.x + up * toward.y).normalized : right;
                float size = head * (strong ? 2.12f : 1.68f);
                Emit(Brush.Sweep, core, axis, size, SweepTime, Color.white, end: size * 1.38f);
            }
            Emit(Brush.Pearl, core, default, .35f * head, .16f, Color.white);

            // 12-13 (QW, owner feedback): Lift chips from either side of the head instead of firing a circle through the eyes. 建议
            float start = Mathf.Atan2(toward.y, toward.x) + 1.06f;
            bool strike = target != null && !pass;
            float centreX = strike ? Vector3.Dot(HeadPoint(target) - at, right) : 0;
            for (int i = 0; i < count; i++)
            {
                float side = (i & 1) == 0 ? 1 : -1;
                float sample = R(.19f, .81f);
                float a = strike ? (i / 2 + sample) * 4.8f / count - 1.32f : start + (i + sample) * (Tau - 2.12f) / count;
                if (strike && side < 0) a = Mathf.PI - a;
                var dir = right * Mathf.Cos(a) + alongTurf * Mathf.Sin(a);
                float time = R(.235f, .317f), lift = R(1.5f, 4.2f);
                var pos = at + dir * R(.14f, .32f);
                if (strike) pos += right * (centreX + side * .83f * target.Footprint);
                var speed = dir * (R(3.2f, 5.3f) * power) + Up * lift;
                // 12-12 (QT, precision round): Solve gravity from the individual flight duration so the last squash completes on turf. 建议
                float gravity = 2 * (pos.y - centre.y - .12f + lift * time) / (time * time);
                // 12-13 (QV, review round 11): Expose sparks throughout the stop, keeping the original delayed bank and ballistic landing. 建议
                // 12-13 (QW, owner feedback): Keep the small bank size. Give the exposed star tips enough width to survive the phone mip. 建议
                float size = (i % 3 == 0 ? .34f : .24f) * R(.88f, 1.12f) * Mathf.Sqrt(power) * (target == null ? 1 : 1.27f);
                Emit(Brush.StarChip, pos, speed, size, time + LandTime, Color.white,
                    gravity, R(9, 17) * (i % 2 == 0 ? 1 : -1), a + R(-.85f, .85f), delay: target != null ? 0 : R(.039f, .052f));
            }
        }

        // 12-12 (QR, review round 9): Read only replay-visible calm. Keep the central face clear even in the guardian close-up. 建议
        void Affection(Pet p)
        {
            float k = Mathf.Clamp01(p.revealedCalm / (float)Gale.CalmMax);
            var feet = Ground(p.jelly.position);
            float size = p.height * (1.57f + .58f * k);
            // 12-12 (QS, review round 10): Each live wreath now owns its swirl. Drop the giant intersecting backdrop and ten unrelated orbiters. 建议
            // 12-13 (QW, owner feedback): Delay ambient affection as well as the HUD flight on this one recipient. 建议
            if (k <= 0 || p.holder.localScale.x < .98f || clock < p.tail.calmAt) return;
            paint.Stamp(Brush.Haze, feet, Vector3.right * size, Vector3.forward * size, Alpha(Honey, k * .57f));
            // 12-12 (QT, precision round): Keep the quiet pair out of the celebration. Start their drift again after the wave. 建议
            float remain = p.cheerUntil - clock;
            if (remain > 0) Cheer(p, feet);
            else
            {
                var head = p.Head;
                for (int i = 0; i < Mathf.CeilToInt(2 * k); i++)
                {
                    float t = Mathf.Repeat(-remain * .57f + i * .5f, 1);
                    float x = (i == 0 ? 1 : -1) * (.42f + .055f * Mathf.Sin(clock * 2.7f + i));
                    float opacity = Mathf.SmoothStep(0, 1, Mathf.Min(t, 1 - t) * 5);
                    Card(Brush.Heart, head + right * (x * p.DisplayHeight) + up * (.48f * t),
                        .16f + .13f * k, Alpha(Color.white, opacity * .83f), x * .45f);
                }
            }
            if (k < 1) return;
            var axis = Radial(clock * 1.4f) * (2.29f * p.circleScale);
            paint.Stamp(Brush.Halo, feet, axis, Vector3.Cross(axis, Up), Alpha(Milk, 1 - remain / .36f));
        }

        // 12-12 (QT, precision round): Let the last warm wave end with the happy take, without another presentation wait. 建议
        const float CheerTime = .85f;
        void Cheer(Pet pet, Vector3 feet)
        {
            float t = 1 - (pet.cheerUntil - clock) / CheerTime;
            float fade = 1 - Mathf.SmoothStep(0, 1, (t - .64f) / .36f);
            // 12-12 (QT, precision round): Stagger four soft hearts around the moving head. The warm underwash shares the same batch. 建议
            var head = pet.Head;
            for (int i = 0; i < 4; i++)
            {
                // 12-12 (QT, precision round): Stagger the four hearts inside the shorter wave. 建议
                float age = t * CheerTime - .06f * i;
                float u = age / (.82f - .06f * i);
                if (u <= 0 || u >= 1) continue;
                float side = (i & 1) == 0 ? -1 : 1;
                float size = i == 0 ? .35f : i == 1 ? .26f : .19f;
                float swing = Mathf.Sin(4 * u + i);
                float x = (.47f + .08f * i + .055f * swing) * pet.DisplayHeight;
                // 12-12 (QT, precision round): Keep the rising hearts alongside the happy pose. 建议
                var at = head + right * (x * side) + up * (.70f * u - .08f);
                float alpha = Mathf.SmoothStep(0, 1, u * 5) * (1 - Mathf.SmoothStep(0, 1, (u - .59f) / .41f));
                Card(Brush.Haze, at, size * 2.18f, Alpha(Honey, alpha * .27f));
                Card(Brush.Heart, at, size, Alpha(Color.white, alpha * .95f), side * (.13f + .15f * swing));
            }

            // 12-12 (QT, precision round): Retain the ground beat but use a single golden wave and five small painted flecks. 建议
            float wave = Mathf.Clamp01((t - .12f) / .88f);
            if (wave <= 0) return;
            float open = 1 - (1 - wave) * (1 - wave);
            fade *= Mathf.SmoothStep(0, 1, wave * 6);
            float radius = (.55f + .88f * open) * pet.circleScale;
            paint.Stamp(Brush.Ring, feet, Vector3.right * (radius * 2.5f), Vector3.forward * (radius * 2.5f),
                new Color(.99f, .88f, .54f, .65f * fade));
            for (int i = 0; i < 5; i++)
            {
                var dir = Radial(Tau * i / 5 + .34f * open);
                float size = .22f + .07f * Mathf.Cos(17 * t + 2.4f * i);
                impact.Stamp(Brush.StarChip, feet + dir * radius + Up * .17f, right * size, up * size, Alpha(Color.white, fade), true);
                accents++;
            }
        }

        // 12-12 (QT, precision round): Anchor the painted hearts to this hop instead of spraying heart-shaped petals through the face.
        internal void Celebrate(Pet target, Pet friend)
        {
            // 12-12 (QT, precision round): A final biscuit or quick calm has no contact timer. Give the last expression the same beat. 建议
            if (target.snackFriend != null || target.revealedCalm < Gale.CalmMax)
            {
                target.reactionPose = target.pose; target.reactionSpeed = 1; target.reaction = .5f;
            }
            target.cheerUntil = clock + CheerTime;
            GaleArena.Bump(target, default, -.12f, .42f);
            GaleArena.Twirl(target);
            target.greet = Vector3.ProjectOnPlane(friend.holder.position - target.holder.position, Up).normalized;
        }

        // 12-12 (QR, review round 9): Toss a paw biscuit on a parabola. Follow the muzzle if a player fires before it arrives. 建议
        internal void Snack(Pet giver, Pet pet, bool favourite)
        {
            pet.snackFrom = giver.jelly.position + Up * .79f;
            pet.snackUntil = clock + SnackTime;
            pet.favourite = favourite;
            pet.snackPose = pet.pose;
        }

        // 12-12 (QR, review round 9): Let the crumbs coincide with the bite, without blocking any button or changing the rule result. 建议
        internal const float SnackTime = .43f;
        void SnackArc(Pet pet)
        {
            float t = Mathf.Clamp01(1 - (pet.snackUntil - clock) / SnackTime);
            var mouth = pet.jelly.position + Up * (pet.height * .57f) + pet.holder.forward * .32f + front * .54f;
            var at = Vector3.Lerp(pet.snackFrom, mouth, t) + Up * (5.7f * t * (1 - t));
            if (t < 1)
            {
                Card(Brush.Haze, at, .94f, Alpha(Honey, .61f));
                Card(Brush.Biscuit, at, .53f, Color.white, t * Tau);
                return;
            }
            pet.snackUntil = 0;
            // 12-12 (QR, review round 9): Ignore a stale bite pose if a shot or capture has already started. 建议
            if (pet.holder.localScale.x < .99f) return;
            if (pet.pose == pet.snackPose && pet.stretch <= 0 && !pet.tail.live) GaleArena.Act(pet, "eat");
            if (pet.snackFriend != null)
            {
                // 12-12 (QT, precision round): Finish the bite before the happy take, even when the net phase already started. 建议
                Celebrate(pet, pet.snackFriend);
                pet.snackFriend = null;
            }
            Scatter(Brush.Pebble, mouth, 7, .14f, 1.37f, Honey);
            // 12-12 (QT, precision round): A final snack already starts the friendship wave, so skip the duplicate mouth scatter. 建议
            if (pet.cheerUntil <= clock) Scatter(Brush.Heart, pet.Head, pet.favourite ? 6 : 3, .29f, .92f, Color.white);
        }

        // 12-12 (QR, review round 9): The two stems spiral upward during the existing close gesture. Record the base before the holder shrinks. 建议
        Vector3 vineBase;
        float vineEnd, vineLife;
        internal void Catch(Pet p, float duration, bool vine)
        {
            vineBase = Ground(p.jelly.position); vineLife = duration; vineEnd = vine ? clock + duration : 0;
            Ring(vineBase, Milk, 2.96f, .54f);
            // 12-12 (QS, review round 10): Let the capture silhouette precede the sparkle. 建议
            Scatter(Brush.Star, vineBase + Up * .7f, 9, .34f, 1.55f, Milk, .09f);
        }

        // 12-12 (QR, review round 9): Join short tapered segments with pairs of leaves. Never draw a crosshatch over the face. 建议
        void Vines()
        {
            float t = Mathf.Clamp01(1 - (vineEnd - clock) / vineLife);
            float reach = Mathf.SmoothStep(0, 1, t / .72f);
            float fade = Mathf.Clamp01((1 - t) * 4);
            for (int side = 0; side < 2; side++)
            {
                var last = vineBase + Radial(Mathf.PI * side) * .88f;
                for (int i = 1; i <= 22; i++)
                {
                    float u = i * reach / 22;
                    var dir = Radial(Mathf.PI * side + u * 7.1f);
                    var point = vineBase + dir * (.88f - u * .55f) + Up * (u * 1.21f);
                    var along = point - last;
                    // 12-12 (QS, review round 10): Feather low stems like the other airborne strips and thin the leaves. 建议
                    paint.Stamp(Brush.Solid, (point + last) * .5f, along * 1.16f,
                        Vector3.Cross(front, along).normalized * (.074f - .033f * u), Alpha(new Color(.62f, .79f, .45f), fade), air: true);
                    if (i % 4 == 0)
                        Card(Brush.Leaf, point + dir * .1f, .37f * reach, Alpha(Color.white, fade), i * .8f);
                    last = point;
                }
            }
        }

        // 12-12 (QR, review round 9): Release a final shower as the catch resolves, inside the original outro. 建议
        internal void Dissolve()
        {
            // 12-12 (QR, review round 9): Grass nets shower petals. Only the vine net leaves twining foliage behind. 建议
            var brush = vineEnd > 0 ? Brush.Leaf : Brush.Petal;
            vineEnd = 0;
            Scatter(brush, vineBase + Up * .54f, 14, .36f, 1.82f, Color.white);
            // 12-12 (QS, review round 10): Release hearts just after the leaves so each shape reads. 建议
            Scatter(Brush.Heart, vineBase + Up * .74f, 6, .37f, 1.25f, Color.white, .09f);
            // 12-13 (QW, owner feedback): Only celebrate a capture when the net has visibly closed.
            ResultMarks(true);
        }

        // 12-13 (QW, owner feedback): WildActs computes loss before the charge. Wait for the visible outro and leave fleeing silent.
        bool resultShown, fogVisible;
        Pet lastTired;
        void Outro()
        {
            if (resultShown || !battle || battle.Phase != "done") return;
            string result = battle.State?.b.over;
            if (result is "win" or "lose") ResultMarks(result == "win");
        }

        // 12-13 (QW, owner feedback): Gold rises beside the winner. On loss, two to four feathers settle at the vacated spot before the card. 建议
        void ResultMarks(bool won)
        {
            if (resultShown || !shooterRing || !shooterRing.parent) return;
            resultShown = true;
            var place = !won && lastTired != null && lastTired.holder ? lastTired.holder : shooterRing.parent;
            var at = Ground(place.position);
            if (won) Emit(Brush.JoySeal, at, default, 1.42f, .43f, Alpha(Color.white, .77f), spin: .84f, end: 2.65f, flat: true);
            for (int i = 0; i < 2 + Detail; i++)
            {
                float side = (i % 2 == 0 ? -1 : 1);
                var pos = at + right * (side * (won ? .79f : .31f)) + Up * (.51f + i * .13f);
                var speed = right * (side * .66f) + Up * (won ? 2.35f : -1.07f);
                Emit(won ? Brush.Glint : Brush.Down, pos, speed, .47f - i * .047f, won ? .46f : .31f,
                    Color.white, gravity: 2, spin: side * 1.8f, end: .17f, delay: .021f * i);
            }
        }

        // 12-13 (QW, owner feedback): Fill the existing guardian gesture with a gathering seal and a slower unfurling wave. Cleared fog stays gone. 建议
        internal void Cast(Pet p)
        {
            // 12-13 (QW, owner feedback): Keep the wind pulse aligned with the cast sheets during capture. 建议
            skillUntil = clock + .85f;
            var at = Ground(p.jelly.position);
            var seal = fogVisible ? Brush.FogSeal : Brush.JoySeal;
            Emit(seal, at, default, 3.7f, .42f, Alpha(Color.white, .74f), spin: -1.25f, end: 2.65f, flat: true);
            // 12-13 (QW, owner feedback): Finish the inward wash before the outward wave spends its area. 建议
            Emit(seal, at, default, 2.65f, .74f, Alpha(Color.white, .74f), spin: .86f, end: 4.1f, flat: true, delay: .42f);
            int count = 4 + 2 * Detail;
            for (int i = 0; i < count; i++)
            {
                var dir = Radial(Tau * i / count);
                var travel = dir * 1.41f + Vector3.Cross(dir, Up) * .83f + Up * 1.26f;
                Emit(fogVisible ? Brush.CloudCurl : Brush.Breeze, at + dir * 1.27f, travel, .55f, .71f,
                    Alpha(Color.white, .82f), gravity: .94f, spin: .8f, end: .78f, delay: .34f + .08f * (i % 2));
            }
            // 12-12 (QT, precision round): Carry the cast on the guardian's body only. Save the camera for a strong contact. 建议
            GaleArena.Bump(p, default, .32f);
        }
    }
}
