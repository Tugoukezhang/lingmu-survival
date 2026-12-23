// 12-12 (QR, review round 9): One method per replay beat. All coordinates are visual, including the clipped hop toward a new friend. 建议
using Lingmu.Rules;
using UnityEngine;
using Pet = Lingmu.World.GaleArena.PetView;

namespace Lingmu.World
{
    internal sealed partial class GaleFx
    {
        // 12-13 (QX, battle 2.0): Preserve cue and seal indices while the painted particles distinguish wolf and shark.
        bool drawingRail;
        // 12-13 (QW, owner feedback): The sound and coat follow the same recorded element as the burst.
        // 12-13 (QX, battle 2.0): Preserve neutral impact audio while allowing the particle palette to use the owner's element. 建议
        internal static int ElementIndex(Pet p) => ElementSlot(p.tail.moveElement ?? p.element);
        static int ElementSlot(string element) => element switch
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
            // 12-13 (QW, owner feedback): Keep the seal under tension as the pull increases, even on a long drag. 建议
            float k = Mathf.SmoothStep(0, 1, age / ChargeTime);
            if (pet.pull > 0) k *= .38f + .62f * pet.pull;
            var at = Ground(pet.jelly.position);
            if (pet.pull > 0)
            {
                // 12-13 (QW, owner feedback): Match the tightening band so its glow stays inside.
                float diameter = 2 * PullRadius(pet.pull);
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
        // 12-13 (QW, owner feedback): Use the same radius for the painted band and ground pigment. 建议
        internal static float PullRadius(float power) => Mathf.Lerp(1.32f, .91f, power);

        // 12-13 (QW, owner feedback): Size the launch fan and short lens push by the actual pull. 建议
        internal void Launch(Pet p, Vector3 forward, float power)
        {
            var feet = Ground(p.jelly.position);
            // 12-13 (QX, battle 2.0): Reset shot tint and launch the drawn route even if it will not hit another pet. 建议
            comboHeat = 0;
            p.tail.rail = !p.foe && drawingRail;
            drawingRail = false;
            p.tail.nextWave = clock + .10f;
            Kickoff(feet, forward, power, p.tail.rail);
            if (p.tail.rail)
            {
                skillUntil = clock + Gale.RailLength / Gale.RailSpeed;
                Shock(feet, 1.62f, Zephyr, .37f);
                Sparks(feet + Up * .43f, forward, 8, 1, Zephyr);
            }
            p.tail.chargeAt = -1;
            float h = p.DisplayHeight * (.81f + .33f * power);
            Shake(0, forward, .009f + .017f * power, .16f);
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
            // 12-13 (QX, battle 2.0): Launch dust is emitted once by the replay, never by this redraw.
        }

        // 12-12 (QT, precision round): Keep a bank local to the moss and star fan so it cannot shake the next aim. 建议
        internal void Bank(Vector3 at, Vector3 normal, float hard)
        {
            var spot = Ground(at) + Up * .55f + front * .22f;
            // 12-13 (QX, battle 2.0): A bank leaves a fast spray and ground wave, lighter than a body strike. 建议
            Sparks(spot, normal, 6, .62f + .26f * hard, Honey);
            Tap(spot, Ground(at), normal, hard);
            Shake(.021f + .035f * hard, -normal, 0, .12f, spot);
        }

        // 12-13 (QW, owner feedback): One presentation ladder for both sides. Crit is an accent only, never a multiplier. 建议
        const float SweepTime = .18f;
        internal float ContactUntil { get; private set; }
        internal enum Weight { Graze, Hit, Strong, Crit, Combo, Evolution }
        // 12-13 (QX, battle 2.0): Give solid contacts two replay beats. Keep the heavier stops but soften peak camera travel. 建议
        internal static readonly (float stop, float kick, float zoom, int frames, int ms, int amplitude, float size, Color text)[] Feel = {
            (.032f, .047f, .006f, 2, 10,  55, 28, new Color(1, .84f, .79f)),
            (.064f, .082f, .016f, 2, 14,  88, 33, new Color(1, .73f, .77f)),
            (.092f, .114f, .024f, 3, 18, 125, 37, new Color(1, .79f, .57f)),
            (.116f, .148f, .034f, 4, 26, 176, 42, new Color(1, .88f, .48f)),
            (.094f, .137f, .027f, 3, 21, 149, 39, new Color(.72f, 1, .87f)),
            (.131f, .158f, .040f, 4, 29, 194, 44, new Color(.93f, .81f, 1))
        };
        // 12-13 (QW, owner feedback): Linear-light apricot, pool, honey, lilac, leaf and wind. No full-screen flash. 建议
        static readonly Vector4[] Lights = {
            new Vector4(1, .46f, .16f, 1), new Vector4(.23f, .74f, 1, 1), new Vector4(1, .81f, .27f, 1),
            new Vector4(.76f, .36f, 1, 1), new Vector4(.44f, .91f, .28f, 1), new Vector4(.40f, .92f, .79f, 1)
        };
        internal static float Reveal(Weight tier) => Feel[(int)tier].frames / 30f;

        // 12-13 (QW, owner feedback): Carry the normal through placement. The camera and paint then share the actual seam. 建议
        // 12-13 (QX, battle 2.0): Snapshot combo brightness per replay event, before another queued contact changes it. 建议
        readonly (Pet hitter, Pet target, Pet partner, Weight tier, GaleHit data, string skill, Vector3 normal, float heat)[] bonks =
            new (Pet, Pet, Pet, Weight, GaleHit, string, Vector3, float)[12];
        int pending;
        static float Power(Weight tier) => .62f + Feel[(int)tier].kick * 3.65f;
        internal Weight Bonk(Pet hitter, Pet target, GaleHit hit, Vector3 normal, Pet partner = null)
        {
            bool pass = hit.kind == "mate";
            // 12-13 (QX, battle 2.0): A shell can absorb all calm yet still take a physical hit. Only suppress an already settled foe. 建议
            bool settled = !pass && !hitter.foe && hit.calm == 0 && target.revealedCalm >= Gale.CalmMax;
            var party = battle ? battle.State?.b.me : null;
            int slot = hit.by >= 0 ? hit.by : (party?.active ?? -1);
            string id = !hitter.foe && !settled && !pass && party != null && slot >= 0 && slot < party.mons.Count
                ? Signature(party.mons[slot], hit.skillNote) : null;
            var tier = settled ? Weight.Graze :
                id != null && GameData.Skill(id).evolution ? Weight.Evolution :
                pass || hit.combo ? Weight.Combo :
                hit.speed < 2.2f || hit.eff < 1 ? Weight.Graze :
                hit.speed >= 9 || (hit.speed >= 7.2f && (hit.eff > 1 || hit.banks > 0)) ? Weight.Crit :
                hit.speed >= 6 || hit.eff > 1 || hit.rail ? Weight.Strong : Weight.Hit;
            if (pass) target.relayFrom = hitter;
            // 12-13 (QX, battle 2.0): Short same-frame hits must not retire a longer relay early. 建议
            if (pass || hit.combo) comboUntil = Mathf.Max(comboUntil, clock + .45f);
            // 12-13 (QW, owner feedback): Keep the world-space approach even if the runner turns during the hold.
            // 12-13 (QX, battle 2.0): Use the recorded wind bonus as a fallback for direct replay entries.
            if (hit.rail) hitter.tail.rail = true;
            if (!settled && pending < bonks.Length) bonks[pending++] = (hitter, target, partner, tier, hit, id, normal, comboHeat);
            float power = Power(tier);
            target.struckBy = hitter;
            target.hitAt = Beat;
            target.press = power * (target.boss ? .083f : .165f);
            if (settled) return tier;

            // 12-13 (QW, owner feedback): Hold the pair from the actual contact. The longest simultaneous contact wins. 建议
            var feel = Feel[(int)tier];
            float until = Beat + feel.stop;
            ContactUntil = Mathf.Max(ContactUntil, until);
            hitter.holdUntil = Mathf.Max(hitter.holdUntil, until);
            target.holdUntil = Mathf.Max(target.holdUntil, until);
            float delay = Reveal(tier);
            WarmHit(target, Mathf.Min(.76f, power * .83f), ElementIndex(hitter), delay);
            if (hit.calm > 0) target.tail.calmAt = clock + delay;
            if (hit.rail || !string.IsNullOrEmpty(hit.skillNote)) skillUntil = clock + SweepTime;
            // 12-13 (QW, owner feedback): Burst queues the kick after placement on this same replay tick.
            if (hit.calmed) Finish(target);
            return tier;
        }

        // 12-13 (QW, owner feedback): Light the existing opaque body and fur in place. Preserve each renderer's probes, blink and facing mask. 建议
        static readonly int CoatHit = Shader.PropertyToID("_GaleHit");
        // 12-13 (QW, owner feedback): Tint the existing coat in place, including the outer pile. 建议
        static readonly int CoatTint = Shader.PropertyToID("_GaleHitTint");
        void WarmHit(Pet pet, float strength, int element = 0, float duration = 0)
        {
            pet.tail.flashUntil = strength > 0 ? Beat + duration : 0;
            foreach (var surface in pet.surfaces)
            {
                if (!(surface is SkinnedMeshRenderer || surface is MeshRenderer) || !surface) continue;
                surface.GetPropertyBlock(flashBlock);
                // 12-13 (QW, owner feedback): Preserve the underlying probes and blinking material properties. 建议
                // 12-13 (QW, owner feedback): Deepen only the narrow edge pigment. Leave the seal and scene palette alone. 建议
                if (strength > 0) flashBlock.SetVector(CoatTint, Vector4.Scale(Lights[element], Lights[element]));
                flashBlock.SetFloat(CoatHit, strength);
                surface.SetPropertyBlock(flashBlock);
            }
        }

        // 12-13 (QW, owner feedback): Take the common edge of the same projected bodies used for the lunge. Keep the
        // core on its ray just in front of the nearer coat, with no lateral snap to the receiver's foot ring. 建议
        // 12-13 (QX, battle 2.0): Resolve the same contact point for all layers after both rigs are placed.
        void Burst(Camera cam, (Pet hitter, Pet target, Pet partner, Weight tier, GaleHit data, string skill, Vector3 normal, float heat) hit)
        {
            var a = BodyPixel(cam, hit.hitter, out float ha);
            var b = BodyPixel(cam, hit.target, out float hb);
            var pixel = Vector3.Lerp(a, b, ha / (ha + hb));
            var at = cam.ScreenToWorldPoint(pixel);
            pixel.z = Mathf.Max(cam.nearClipPlane, Mathf.Min(a.z, b.z) - .46f * Mathf.Min(hit.hitter.DisplayHeight, hit.target.DisplayHeight));
            var core = cam.ScreenToWorldPoint(pixel);
            var feel = Feel[(int)hit.tier];
            // 12-13 (QX, battle 2.0): Keep recoil separate from the longer solid-hit lens envelope. 建议
            Shake(feel.kick, -hit.normal, hit.data.speed < 3.5f ? feel.zoom : 0, .12f + feel.stop, at);
            // 12-13 (QX, battle 2.0): The contact is independent of skills and relay waves. Never stamp a whole hit movie.
            var tint = hit.hitter.boss || hit.target.boss ? Lilac : PigmentFor(School(hit.hitter));
            if (hit.partner != null) Link(hit.partner, hit.hitter);
            // 12-13 (QX, battle 2.0): Start at the actual bowl lip for a hit in either direction. 建议
            float lip = hit.hitter.tin != null ? BowlRadius(hit.hitter) : hit.target.tin != null ? BowlRadius(hit.target) : 0;
            Contact(at, core, -hit.normal, hit.data.speed, tint, hit.heat, lip, StarInk(hit.hitter));
            if (hit.data.kind == "mate") Rise(hit.target, Glyph(hit.target), Brush.Glint);
            else if (!hit.data.blocked)
                SkillHit(hit.hitter, hit.target, hit.data, core, hit.tier, hit.skill);
        }

        static bool IsSeal(Brush brush) => (int)brush >= (int)Brush.Seal && (int)brush < (int)Brush.FogSeal;

        // 12-13 (QX, battle 2.0): Legacy imprints and passive skill symbols still follow their owner.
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
            // 12-13 (QW, owner feedback): Pair the grounded seal with its distance-corrected burst. 建议
            float size = Mathf.Lerp(f.size, f.end, f.end < f.size ? k * k : ease);
            if (IsSeal(brush)) size *= Framing(at);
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
        // 12-13 (QW, owner feedback): Size the element bloom within the existing brush cap.
        // 12-13 (QX, battle 2.0): Combine airborne element pieces with the small, flat footprint.
        void SkillHit(Pet source, Pet target, GaleHit hit, Vector3 core, Weight tier, string id)
        {
            bool incoming = source.foe;
            if (incoming && hit.vigor == 0 && !hit.bondSaved) return;
            var party = battle ? battle.State?.b.me : null;
            int slot = incoming ? hit.index : hit.by >= 0 ? hit.by : (party?.active ?? -1);
            var mon = party != null && slot >= 0 && slot < party.mons.Count ? party.mons[slot] : null;
            // 12-13 (QW, owner feedback): Preserve a large, legible evolution burst while keeping a graze small. 建议
            bool strong = (int)tier >= (int)Weight.Strong;
            float scale = tier == Weight.Graze ? .83f : tier == Weight.Evolution ? 1.22f : strong ? 1.12f : 1;
            // 12-13 (QX, battle 2.0): Let individual paper shapes cross the seam. Stop the decal short of the expanding shock front. 建议
            float width = 2 * target.Footprint * scale;
            // 12-13 (QX, battle 2.0): Do not duplicate a teammate's full-area burst on a contact. 建议
            ElementBurst(School(source), core, Mathf.Min(1.61f, width));
            Emit(Seal(source), Ground(target.jelly.position), default, width * .85f, strong ? .46f : .40f,
                Alpha(Color.white, .59f), spin: 1.4f, end: width * 1.44f, flat: true, delay: .054f);
            if (id != null) Bits(source, core, id, scale, strong);
            // 12-13 (QW, owner feedback): Pink petals flank a real wild calm gain after the elemental beat. No false heal or boss reward. 建议
            if (!incoming && hit.calm > 0 && !target.boss)
                for (int i = 0; i < (Detail == 0 ? 1 : 2); i++)
                {
                    float side = i == 0 ? 1 : -1;
                    var petal = target.jelly.position + right * (side * target.Footprint) + Up * .34f + front * .18f;
                    Emit(Brush.Blossom, petal, right * (side * .96f) + Up * 2.36f, .30f, .36f, Color.white,
                        // 12-13 (QW, owner feedback): Petals follow this tier's reveal. 建议
                        gravity: 18, spin: side * 4, delay: Reveal(tier) + i * .03f);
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

        // 12-13 (QX, battle 2.0): One landing per moving tin. The bank rings follow even during hit-stop, and zero clears them. 建议
        void Travel(Pet pet)
        {
            var tail = pet.tail;
            var feet = pet.jelly.position;
            if (tail.wasMoving && !tail.live)
            {
                Kickoff(Ground(feet), -Vector3.ProjectOnPlane(pet.holder.forward, Up).normalized, tail.rail ? .5f : .1f, false);     // the skid ends in dust
                if (tail.rail)
                {
                    Shock(feet, 1.81f, Zephyr, .39f);
                    Sparks(feet + Up * .36f, Up, 8, .92f, Zephyr);
                }
                tail.banks = 0;
            }
            tail.wasMoving = tail.live;
            // 12-13 (QX, battle 2.0): BankGlow is authoritative even in a static sample or a paused stroke. Only moving tins emit wavelets. 建议
            if (!tail.live && tail.count == 0) tail.rail = false;
            if (tail.live && tail.rail && !pet.locked && clock >= tail.nextWave && pet.gait > Gale.StopSpeed)
            {
                Shock(feet, .84f, Alpha(Zephyr, .79f), .26f);
                tail.nextWave = clock + (Detail == 0 ? .22f : .14f);
            }
            // 12-13 (QX, battle 2.0): Anchor to the fitted bowl, independent of the height of an open lid or a lounging pet. 建议
            if (tail.lidCue == 0 && tail.banks == 0) return;
            float radius = BowlRadius(pet);
            if (tail.lidCue != 0) LidCue(pet, radius);
            if (tail.bowl) feet = tail.bowl.position;
            for (int i = 0; i < tail.banks; i++)
            {
                float height = radius * (.112f + .091f * i);
                float pulse = reduced ? 0 : .014f * Mathf.Sin(clock * 8 + i);
                Band(feet + Up * height, radius * (1.01f + .078f * i + pulse), radius * .088f,
                    Color.Lerp(Apricot, Milk, .29f * i), .09f, .45f * i, .023f * (i - 1));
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

        // 12-13 (QX, battle 2.0): A gently tilted orbit with alternating depths leaves the eyes and countdown readable. 建议
        void DizzyStars(Pet p)
        {
            float fade = Mathf.Clamp01(p.dizzy / .35f) * Mathf.SmoothStep(0, 1, (p.hitAge - 6) / 4);
            if (fade <= 0) return;
            var head = HeadPoint(p) + Up * (.41f * p.DisplayHeight);
            float radius = .29f * p.DisplayHeight;
            for (int i = 0; i < 3; i++)
            {
                float a = (reduced ? 0 : clock * 4.4f) + Tau * i / 3;
                float near = .5f + .5f * Mathf.Sin(a);
                var at = head + (right * Mathf.Cos(a) - alongTurf * Mathf.Sin(a)) * radius + up * (.047f * Mathf.Cos(a));
                float size = .19f + .12f * near;
                var tint = Alpha(Milk, fade * (.62f + .38f * near));
                Chip(Brush.Wish, at, right * size, up * size, tint);
                if (Detail > 0) Chip(Brush.Glimmer, at - right * (.093f * Mathf.Sin(a)), right * .31f, up * .16f, Alpha(tint, .63f));
            }
        }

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
                // 12-13 (QW, owner feedback): The arena clock now owns reaction speed. 建议
                target.reactionPose = target.pose; target.reaction = .5f;
            }
            // 12-13 (QX, battle 2.0): Lift the calm-full moment above the existing ground seal with a small fountain of petals. 建议
            var at = target.jelly.position;
            drawn.Play(Flip.Hearts, FlipInk.Love, at + Up * (.62f * target.DisplayHeight), 2.5f * target.DisplayHeight, 1.05f, clock, .05f, R(-6, 6), drift: Up * .25f, drag: 1.5f, lift: .5f);
            drawn.Play(Flip.Ring, FlipInk.Rose, Ground(at), 2.9f, .55f, clock, .05f, R(0, 360), flat: true);
            Sparks(at + Up * .46f, Up, 6, .87f, Honey);
            for (int i = 0; i < 4 + Detail; i++)
            {
                var dir = Radial(i * 2.4f);
                Emit((i & 1) == 0 ? Brush.Rose : Brush.Love, at + dir * .57f + Up * .34f,
                    dir * .93f + Up * R(1.8f, 3.1f), .32f, .76f, Milk, 4, R(-3, 3), delay: .043f * i);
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
                // 12-13 (QW, owner feedback): A favourite snack lands before the friendship flourish.
                Finish(pet);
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
            // 12-13 (QX, battle 2.0): Match the inward sweep to the actual capture duration, including the non-vine route. 建议
            Emit(Brush.Closing, vineBase, default, 1.47f, duration, Honey, end: .07f);
            drawn.Play(Flip.Charge, FlipInk.Glow, vineBase + Up * .62f, 3.1f, .55f, clock, loop: false, hold: Mathf.Max(0, duration - .55f), end: 1.5f, lift: .4f);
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
            // 12-13 (QX, battle 2.0): A pinprick and outward spark echo mark the exact closure frame. 建议
            drawn.Play(Flip.Light, FlipInk.Glow, vineBase + Up * .60f, 3.1f, .70f, clock, 0, R(-20, 20), lift: .6f);
            drawn.Play(Flip.Hearts, FlipInk.Love, vineBase + Up * .78f, 3.0f, 1.10f, clock, .16f, R(-6, 6), drift: Up * .3f, drag: 1.4f, lift: .5f);
            drawn.Play(Flip.Ring, FlipInk.Glow, vineBase, 3.4f, .55f, clock, .02f, R(0, 360), flat: true);
            for (int i = 0; i < 6; i++) { var o = Radial(Tau * i / 6 + .3f); drawn.Play(Flip.Puff, FlipInk.Smoke, vineBase + o * .5f + Up * .15f, R(.55f, .8f), .6f, clock, .03f, R(-30, 30), mirror: (i & 1) == 0, drift: o * 2.1f + Up * .4f, drag: 4, lift: .05f); }
            Sparks(vineBase + Up * .56f, Up, 8, .86f, Honey);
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
