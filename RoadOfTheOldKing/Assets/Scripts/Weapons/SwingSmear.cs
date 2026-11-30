using System.Collections.Generic;
using UnityEngine;

namespace RoadOfTheOldKing.Weapons
{
    // The swing's own trail, in place of drawn reach lines (user, 28 Nov, #104: "we'll have the axe swinging, but we need to
    // make it look as good as possible while accurately conveying where the swing will land"). A smear in the axe's own
    // bronze follows the blade along the arc it sweeps, at the reach where hits land: solid at the head, breaking up in an
    // ordered dither toward the tail, and dissolving the same way as it fades, so it never turns to see-through colour.
    // The finisher leaves a streak down its lane and the cleave a band chasing the axe round. At contact the blade's edge
    // glints for a moment and a small burst marks where the hit landed. A held charge shows on the blade's tip as a point
    // of light that grows as it builds, flares when the charge is full and then twinkles while it's held. Drawn into one
    // point-filtered texture on the 16 px art grid, so every pixel sits on the world's grid.
    [DefaultExecutionOrder(230)]
    public sealed class SwingSmear : MonoBehaviour
    {
        private const int Ppu = 16;
        private const float Fade = .14f;        // seconds a finished smear takes to dissolve
        private const float BurstTime = .1f;
        private const float GlintTime = .05f;   // about three frames
        private const int Order = 597;          // under the throw guide (598) and the aim chevron (600) on the Player layer
        private const float CleaveTrail = 200f; // degrees of band behind the cleaving axe
        private const float Twinkle = .6f;      // seconds between a full charge's twinkles
        // The axe sprite's own highlights, brightest at the reach edge, a touch see-through (user, 28 Nov: "maybe turn down
        // opacity slightly"); the glint is the throw guide's bright cream.
        private static readonly Color32 Rim = new Color32(0xED, 0xC2, 0x77, 230), Body = new Color32(0xE0, 0xC1, 0x82, 230),
            Deep = new Color32(0xD5, 0xAC, 0x4E, 230), Tail = new Color32(0xA7, 0x79, 0x26, 230),
            Glint = new Color32(248, 238, 212, 255);
        // A 4x4 ordered dither: a pixel draws where its density beats its cell's threshold.
        private static readonly float[] Bayer = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };

        private enum Kind { None, Swing, Thrust, Cleave }

        private AxeWeapon weapon;
        private SpriteRenderer view;
        private Texture2D texture;
        private Color32[] pixels;
        private int size;
        private Vector2Int corner;              // world cell of the texture's lower-left pixel
        private Kind kind;
        private float aim, halfArc, sweepSign, reach, head, finishedAt = -1f;
        private Vector2 origin;
        private readonly List<(Vector2 point, float time, float scale)> bursts = new List<(Vector2, float, float)>();
        private Vector2 glintAt;
        private float glintTime = -1f;
        private Vector2 chargeAt;
        private float chargeAmount, fullSince = -1f;
        private int chargeFrame = -1;

        public bool Showing => view != null && view.enabled;

        public static SwingSmear Create(AxeWeapon weapon, Material material)
        {
            var smear = new GameObject("Swing smear").AddComponent<SwingSmear>();
            smear.weapon = weapon;
            smear.view = smear.gameObject.AddComponent<SpriteRenderer>();
            if (material != null) smear.view.sharedMaterial = material;
            smear.view.sortingLayerID = SortingLayer.NameToID("Player");
            smear.view.sortingOrder = Order;
            smear.view.enabled = false;
            weapon.HitConfirmed += smear.OnHit;
            return smear;
        }

        private void OnDestroy()
        {
            if (weapon != null) weapon.HitConfirmed -= OnHit;
            if (texture != null) Destroy(texture);
        }

        // Fed by AxeView each frame of a held charge, after it poses the axe: where the blade's tip is and how full the charge.
        public void Charge(Vector2 tip, float amount)
        {
            chargeAt = tip;
            chargeAmount = amount;
            if (amount < 1f) fullSince = -1f;
            else if (fullSince < 0f) fullSince = Time.time;
            chargeFrame = Time.frameCount;
        }

        private void OnHit(RoadOfTheOldKing.Combat.CombatHit hit)
        {
            // Throws and Recalls have their own impact feedback; a distant one would also stretch the texture for good.
            if (weapon.State != AxeState.LightChop && weapon.State != AxeState.Cleaving) return;
            // Hits land in the physics step, which can run before this frame's LateUpdate has seen the swing start.
            Track();
            float scale = weapon.State == AxeState.Cleaving || weapon.IsLightThrust ? 1.5f : 1f;
            if (hit.ImpactPoint.HasValue) bursts.Add((hit.ImpactPoint.Value, Time.time, scale));
            // The glint sits on the blade where the smear's head is now; once per contact moment, however many targets.
            if (kind != Kind.None && Time.time - glintTime > GlintTime) { glintAt = HeadPoint(); glintTime = Time.time; }
        }

        private void LateUpdate()
        {
            if (weapon == null) { Destroy(gameObject); return; }
            if (!weapon.isActiveAndEnabled || weapon.Owner == null) { Clear(); return; }
            Track();
            float now = Time.time;
            bursts.RemoveAll(b => now - b.time > BurstTime);
            bool glinting = glintTime >= 0f && now - glintTime <= GlintTime;
            bool charging = chargeFrame == Time.frameCount;
            if (!charging) fullSince = -1f;
            float age = finishedAt < 0f ? 0f : now - finishedAt;
            if (kind != Kind.None && age > Fade) kind = Kind.None;
            if (kind == Kind.None && bursts.Count == 0 && !glinting && !charging) { Clear(); return; }
            if (kind == Kind.None) origin = weapon.Owner.transform.position;
            Draw(age / Fade, glinting ? (now - glintTime) / GlintTime : -1f, charging);
        }

        // Follows the weapon's own clock, so the smear and the hit share one timing.
        private void Track()
        {
            var state = weapon.State;
            var phase = weapon.LightPhase;
            bool swinging = state == AxeState.LightChop && (phase == MeleePhase.Active || phase == MeleePhase.Recovery);
            if (swinging)
            {
                origin = weapon.Owner.transform.position;
                bool thrust = weapon.IsLightThrust;
                if (kind == Kind.None || finishedAt >= 0f && phase == MeleePhase.Active) finishedAt = -1f;
                kind = thrust ? Kind.Thrust : Kind.Swing;
                aim = Mathf.Atan2(weapon.AttackDirection.y, weapon.AttackDirection.x) * Mathf.Rad2Deg;
                halfArc = weapon.LightArc * .5f;
                sweepSign = weapon.ComboIndex == 1 ? -1f : 1f;
                reach = weapon.LightReach;
                // The same ease the axe pose uses, so the smear's head stays on the blade.
                head = phase == MeleePhase.Active ? 1f - Mathf.Pow(1f - weapon.LightSwingProgress, 3f) : 1f;
                if (phase == MeleePhase.Recovery && finishedAt < 0f) finishedAt = Time.time;
                return;
            }
            if (state == AxeState.Cleaving)
            {
                origin = weapon.Owner.transform.position;
                if (kind != Kind.Cleave) finishedAt = -1f;
                kind = Kind.Cleave;
                aim = Mathf.Atan2(weapon.AttackDirection.y, weapon.AttackDirection.x) * Mathf.Rad2Deg;
                reach = weapon.CleaveRadius;
                head = weapon.AttackProgress;
                return;
            }
            if (kind != Kind.None && finishedAt < 0f) finishedAt = Time.time;
        }

        // Where the smear's head, and so the blade's edge, is now.
        private Vector2 HeadPoint()
        {
            float angle;
            switch (kind)
            {
                case Kind.Thrust:
                    return origin + Direction(aim) * Mathf.Lerp(.5f, reach, head);
                case Kind.Cleave:
                    angle = aim + 360f * head;
                    break;
                default:
                    angle = aim - halfArc * sweepSign + 2f * halfArc * sweepSign * head;
                    break;
            }
            return origin + Direction(angle) * (reach - 1.5f / Ppu);
        }

        private static Vector2 Direction(float degrees) =>
            new Vector2(Mathf.Cos(degrees * Mathf.Deg2Rad), Mathf.Sin(degrees * Mathf.Deg2Rad));

        private void Draw(float fade, float glint, bool charging)
        {
            float extent = Mathf.Max(reach, weapon.LightReach, weapon.CleaveRadius) + .5f;
            foreach (var b in bursts) extent = Mathf.Max(extent, Vector2.Distance(b.point, origin) + .5f);
            Prepare(Mathf.CeilToInt(extent * Ppu) * 2);
            var centre = new Vector2Int(Mathf.RoundToInt(origin.x * Ppu), Mathf.RoundToInt(origin.y * Ppu));
            corner = centre - new Vector2Int(size / 2, size / 2);
            System.Array.Clear(pixels, 0, pixels.Length);

            fade = Mathf.Clamp01(fade);
            switch (kind)
            {
                case Kind.Swing:
                    Band(aim - halfArc * sweepSign, 2f * halfArc * sweepSign * head, reach, 5f, fade);
                    break;
                case Kind.Cleave:
                {
                    float at = aim + 360f * head;
                    float trail = Mathf.Min(CleaveTrail, 360f * head);
                    Band(at - trail, trail, reach, 6f, fade);
                    break;
                }
                case Kind.Thrust:
                    Streak(.5f, Mathf.Lerp(.5f, reach, head), 3f, fade);
                    break;
            }
            foreach (var b in bursts) Burst(b.point, 1f - (Time.time - b.time) / BurstTime, b.scale);
            if (glint >= 0f) Sparkle(glintAt, glint);
            if (charging) ChargeGlint(chargeAt, chargeAmount, fullSince < 0f ? -1f : Time.time - fullSince);

            texture.SetPixels32(pixels);
            texture.Apply(false);
            transform.position = new Vector3(centre.x / (float)Ppu, centre.y / (float)Ppu, 0f);
            view.enabled = true;
        }

        // A crescent along the reach edge from start through sweep degrees, thick and solid at its head, thinner and
        // dithered toward its tail. As it fades, the tail eats toward the head and the rest dissolves.
        private void Band(float start, float sweep, float radius, float thickPx, float fade)
        {
            if (Mathf.Abs(sweep) < .5f) return;
            float tailFrom = fade * .5f;
            float step = .45f / (radius * Ppu) * Mathf.Rad2Deg; // about half a pixel of arc per sample
            int samples = Mathf.CeilToInt(Mathf.Abs(sweep) / step);
            for (int i = 0; i <= samples; i++)
            {
                float t = i / (float)samples;                 // 0 tail, 1 head
                if (t < tailFrom) continue;
                float along = (t - tailFrom) / Mathf.Max(.001f, 1f - tailFrom);
                float thick = Mathf.Lerp(1f, thickPx * (1f - fade * .4f), Mathf.Pow(along, .7f));
                var dir = Direction(start + sweep * t);
                for (float d = 0f; d < thick; d += .5f)
                {
                    bool rim = d < 1f;
                    var color = rim ? Rim : d < 2.5f ? Body : along < .35f ? Tail : Deep;
                    float density = (rim ? Mathf.Lerp(.55f, 1f, along) : Mathf.Lerp(.2f, .95f, along)) * (1f - fade);
                    Plot(origin + dir * (radius - d / Ppu), color, density);
                }
            }
        }

        // The finisher's lane: a streak from the hero out to the tip, widest and solid at the tip.
        private void Streak(float from, float to, float widthPx, float fade)
        {
            float length = to - from;
            if (length <= 0f) return;
            var dir = Direction(aim);
            var side = new Vector2(-dir.y, dir.x);
            int samples = Mathf.CeilToInt(length * Ppu * 2f);
            for (int i = 0; i <= samples; i++)
            {
                float t = i / (float)samples;
                if (t < fade * .5f) continue;
                float along = (t - fade * .5f) / Mathf.Max(.001f, 1f - fade * .5f);
                float half = Mathf.Lerp(0f, widthPx * .5f, along);
                var at = origin + dir * (from + length * t);
                for (float w = -half; w <= half; w += .5f)
                {
                    bool core = Mathf.Abs(w) < .75f;
                    float density = (core ? Mathf.Lerp(.55f, 1f, along) : Mathf.Lerp(.2f, .9f, along)) * (1f - fade);
                    Plot(at + side * (w / Ppu), core ? Rim : along < .35f ? Tail : Body, density);
                }
            }
        }

        // The blade's edge catching the light at contact: a bright cross with long arms that shrink over its few frames.
        private void Sparkle(Vector2 point, float life)
        {
            int arm = life < .5f ? 4 : 2;
            var c = new Vector2Int(Mathf.FloorToInt(point.x * Ppu), Mathf.FloorToInt(point.y * Ppu));
            PlotCell(c, Glint, true);
            for (int i = 1; i <= arm; i++)
            {
                var color = i <= arm / 2 ? Glint : Rim;
                PlotCell(c + new Vector2Int(i, 0), color, true); PlotCell(c + new Vector2Int(-i, 0), color, true);
                PlotCell(c + new Vector2Int(0, i), color, true); PlotCell(c + new Vector2Int(0, -i), color, true);
            }
        }

        // The charge on the blade's tip. Building: one bronze pixel, then a cream point whose arms grow to two pixels.
        // Full: a flare as long as the contact glint's that settles to the two-pixel star, which twinkles out a pixel
        // farther, with short diagonals, every Twinkle seconds while the charge is held.
        private void ChargeGlint(Vector2 point, float amount, float fullFor)
        {
            var c = new Vector2Int(Mathf.FloorToInt(point.x * Ppu), Mathf.FloorToInt(point.y * Ppu));
            int arm;
            bool diagonals = false;
            if (fullFor < 0f)
            {
                if (amount < .35f) { PlotCell(c, Rim, true); return; }
                arm = amount < .7f ? 1 : 2;
            }
            else
            {
                bool twinkle = Mathf.Repeat(fullFor, Twinkle) > Twinkle - .1f;
                arm = fullFor < .06f ? 4 : fullFor < .14f ? 3 : twinkle ? 3 : 2;
                diagonals = arm >= 3;
            }
            PlotCell(c, Glint, true);
            for (int i = 1; i <= arm; i++)
            {
                var color = i <= (arm + 1) / 2 ? Glint : Rim;
                PlotCell(c + new Vector2Int(i, 0), color, true); PlotCell(c + new Vector2Int(-i, 0), color, true);
                PlotCell(c + new Vector2Int(0, i), color, true); PlotCell(c + new Vector2Int(0, -i), color, true);
            }
            if (!diagonals) return;
            PlotCell(c + new Vector2Int(1, 1), Rim, true); PlotCell(c + new Vector2Int(-1, 1), Rim, true);
            PlotCell(c + new Vector2Int(1, -1), Rim, true); PlotCell(c + new Vector2Int(-1, -1), Rim, true);
        }

        // A small spark where a hit landed: four arms and four short diagonals, shrinking over its few frames.
        private void Burst(Vector2 point, float life, float scale)
        {
            int arm = Mathf.Max(1, Mathf.RoundToInt(3f * scale * life));
            var c = new Vector2Int(Mathf.FloorToInt(point.x * Ppu), Mathf.FloorToInt(point.y * Ppu));
            PlotCell(c, Rim);
            for (int i = 1; i <= arm; i++)
            {
                var color = i == arm ? Deep : Rim;
                PlotCell(c + new Vector2Int(i, 0), color); PlotCell(c + new Vector2Int(-i, 0), color);
                PlotCell(c + new Vector2Int(0, i), color); PlotCell(c + new Vector2Int(0, -i), color);
                if (i <= arm / 2)
                {
                    PlotCell(c + new Vector2Int(i, i), Body); PlotCell(c + new Vector2Int(-i, i), Body);
                    PlotCell(c + new Vector2Int(i, -i), Body); PlotCell(c + new Vector2Int(-i, -i), Body);
                }
            }
        }

        private void Plot(Vector2 world, Color32 color, float density)
        {
            var cell = new Vector2Int(Mathf.FloorToInt(world.x * Ppu), Mathf.FloorToInt(world.y * Ppu));
            // The threshold belongs to the world cell, so the pattern holds still as the smear moves over it.
            if (density < 1f && density * 16f <= Bayer[(cell.y & 3) * 4 + (cell.x & 3)] + .5f) return;
            PlotCell(cell, color);
        }

        private void PlotCell(Vector2Int cell, Color32 color, bool over = false)
        {
            int x = cell.x - corner.x, y = cell.y - corner.y;
            if (x < 0 || y < 0 || x >= size || y >= size) return;
            int index = y * size + x;
            // The brighter colour wins where samples overlap, so the rim stays a clean edge; the glint always wins.
            if (over || pixels[index].a == 0 || Brightness(color) > Brightness(pixels[index])) pixels[index] = color;
        }

        private static int Brightness(Color32 c) => c.r + c.g + c.b;

        private void Prepare(int needed)
        {
            needed = Mathf.Max(32, needed);
            if (texture != null && size >= needed) return;
            if (texture != null) Destroy(texture);
            if (view.sprite != null) Destroy(view.sprite);
            size = needed;
            texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            pixels = new Color32[size * size];
            view.sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f), Ppu);
        }

        private void Clear()
        {
            if (view != null) view.enabled = false;
            kind = Kind.None; finishedAt = -1f;
            bursts.Clear();
            glintTime = -1f;
            fullSince = -1f;
        }
    }
}
