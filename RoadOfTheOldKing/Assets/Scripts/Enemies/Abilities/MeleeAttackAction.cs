using System;
using RoadOfTheOldKing.Combat;
using RoadOfTheOldKing.Player;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace RoadOfTheOldKing.Enemies
{
    // One action and movement owner per enemy. No MonoBehaviour Update or shared runtime state.
    internal sealed class MeleeAttackAction : IEnemyAttackAction
    {
        private readonly GameObject owner;
        private readonly Rigidbody2D body;
        private readonly Collider2D collider;
        private readonly Func<Vector2, bool> clear;
        private readonly RaycastHit2D[] between = new RaycastHit2D[8];
        private static readonly ContactFilter2D Solid = new ContactFilter2D { useTriggers = false };
        private readonly HitReaction reaction;
        private readonly ContactFilter2D filter = new ContactFilter2D { useTriggers = false };
        private readonly RaycastHit2D[] hits = new RaycastHit2D[16];
        private readonly Collider2D[] caught = new Collider2D[16];
        private readonly System.Collections.Generic.HashSet<Damageable> struck = new System.Collections.Generic.HashSet<Damageable>();
        private PlayerHealth target;
        private EnemyActionClock clock;
        private readonly EnemyAttackSpec settings;
        private readonly Vector2 initialDirection;
        private EnemyAttackSpec spec;
        private bool armored;
        private PlayerMovement drawn;
        // A drawn player stops short of the body rather than pressing against it.
        private const float DrawStopDistance = 1.6f;
        public EnemyAttackPhase Phase => clock.Phase;
        public bool IsComplete => !IsRunning;
        public bool IsRunning => Phase != EnemyAttackPhase.None;
        public bool HasContact { get; private set; }
        public Vector2 Direction { get; private set; }
        public Vector2 Origin { get; private set; }
        // A charge that ran head-on into a visible wall or rock; its recovery is the longer stun.
        public bool WallStunned { get; private set; }
        public bool IsCharge => spec.chargeSpeed > 0;
        public bool IsLocked => Phase != EnemyAttackPhase.Windup || clock.Elapsed >= spec.trackingTime;
        public float Progress => clock.Progress;
        public float RecoveryLeft => Phase == EnemyAttackPhase.Recovery ? clock.Remaining : 0f;

        public MeleeAttackAction(GameObject owner, Rigidbody2D body, Collider2D collider, HitReaction reaction, Func<Vector2, bool> clear,
            EnemyAttackSpec settings, PlayerHealth victim, Vector2 direction)
        {
            this.owner = owner; this.body = body; this.collider = collider; this.reaction = reaction; this.clear = clear;
            this.settings = settings; target = victim; initialDirection = direction;
        }

        public bool Begin()
        {
            if (IsRunning || target == null || !target.IsAlive) return false;
            spec = settings;
            spec.windup = Mathf.Max(.05f, spec.windup); spec.active = Mathf.Max(.02f, spec.active);
            spec.recovery = Mathf.Max(.05f, spec.recovery); spec.chargeSpeed = Mathf.Max(0, spec.chargeSpeed);
            spec.trackingTime = Mathf.Clamp(spec.trackingTime, 0, spec.windup - .05f);
            Direction = initialDirection.sqrMagnitude > .001f ? initialDirection.normalized : Vector2.down;
            Origin = body.position; HasContact = WallStunned = false; struck.Clear(); Enter(EnemyAttackPhase.Windup);
            drawn = spec.drawSpeed > 0f ? target.GetComponent<PlayerMovement>() : null;
            return true;
        }

        private void DrawTarget()
        {
            Vector2 toward = body.position - (Vector2)target.transform.position;
            if (toward.sqrMagnitude > DrawStopDistance * DrawStopDistance && clear(target.transform.position))
                drawn.Pull(toward.normalized * spec.drawSpeed);
        }

        public void Tick(float dt)
        {
            if (!clock.Advance(dt)) return;
            if (target == null || !target.IsAlive) { Cancel(); return; }
            if (Phase == EnemyAttackPhase.Windup)
            {
                body.linearVelocity = Vector2.zero;
                if (!IsLocked)
                {
                    Vector2 toward = (Vector2)target.transform.position - body.position;
                    if (toward.sqrMagnitude > .001f) Direction = toward.normalized;
                }
                if (IsLocked && spec.armoredWhenLocked) SetArmor(true);
                if (drawn != null) DrawTarget();
                if (clock.Elapsed >= spec.windup) { Origin = body.position; Enter(EnemyAttackPhase.Active); }
                return;
            }
            if (Phase == EnemyAttackPhase.Recovery)
            {
                body.linearVelocity = Vector2.zero;
                if (clock.Elapsed >= spec.recovery) Cancel();
                return;
            }

            Vector2 next = body.position;
            bool blocked = false;
            if (IsCharge)
            {
                float distance = spec.chargeSpeed * dt, allowed = distance;
                int count = collider.Cast(Direction, filter, hits, distance + .02f);
                float nearest = float.MaxValue;
                bool wall = false;
                for (int i = 0; i < count; i++)
                {
                    if (hits[i].collider == null || hits[i].transform.IsChildOf(owner.transform)) continue;
                    allowed = Mathf.Min(allowed, Mathf.Max(0, hits[i].distance - .02f));
                    blocked = true;
                    if (hits[i].distance < nearest) { nearest = hits[i].distance; wall = IsHeadOnWall(hits[i]); }
                }
                if (blocked && wall && spec.wallStunRecovery > 0f)
                {
                    WallStunned = true;
                    spec.recovery = Mathf.Max(spec.recovery, spec.wallStunRecovery);
                }
                next += Direction * allowed;
                body.linearVelocity = Direction * (allowed / dt);
            }
            else body.linearVelocity = Vector2.zero;
            // A charge hurts from where its body really is after this step: the body's damping takes its share of the
            // step, and a step that ends the charge (time up, or anything in its path, even a post grazing its shoulder)
            // doesn't move at all, since Enter zeroes the velocity. Reaching from the planned step hit up to three art
            // pixels past the drawn warning (18 Nov).
            Vector2 reachFrom = next;
            if (IsCharge)
                reachFrom = blocked || clock.Elapsed >= spec.active ? body.position
                    : body.position + (next - body.position) / (1f + dt * body.linearDamping);
            if (!HasContact)
                HasContact = EnemyMeleeDelivery.Arc(owner, target, reachFrom, Direction, spec.reach, spec.arc,
                    spec.damage, spec.knockback, spec.stagger, clear);
            if (spec.hitsEnemies) StrikeEnemies(reachFrom);
            if (clock.Elapsed >= spec.active || (IsCharge && (blocked || HasContact))) Enter(EnemyAttackPhase.Recovery);
        }

        // An area blow catches other enemies in the same reach and arc as the player's: each one once per attack, pushed
        // the same way. It never sets HasContact, so a charge still ends and follows up on the player alone.
        private void StrikeEnemies(Vector2 origin)
        {
            int count = Physics2D.OverlapCircle(origin, spec.reach, ContactFilter2D.noFilter, caught);
            for (int i = 0; i < count; i++)
            {
                var hurtbox = caught[i].GetComponent<EnemyHurtbox>();
                if (hurtbox == null || !hurtbox.CanReceiveHits) continue;
                var victim = caught[i].GetComponentInParent<Damageable>();
                if (victim == null || !victim.IsAlive || victim.transform.IsChildOf(owner.transform) || struck.Contains(victim)) continue;
                Vector2 point = caught[i].ClosestPoint(origin), direction = point - origin;
                if (direction.magnitude > spec.reach) continue;
                if (spec.arc < 360f && direction.sqrMagnitude > .001f && Vector2.Angle(Direction, direction) > spec.arc * .5f) continue;
                if (!Reaches(origin, point, victim.transform)) continue;
                struck.Add(victim);
                Vector2 push = spec.arc >= 360f && direction.sqrMagnitude > .0001f ? direction.normalized : Direction;
                victim.ReceiveHit(new CombatHit(owner, AttackKind.EnemyMelee, spec.damage, push, spec.knockback, spec.stagger, false, point));
            }
        }

        // A wall or prop between the blow and a victim shields it, as it shields the player; creatures in between don't.
        private bool Reaches(Vector2 from, Vector2 point, Transform victim)
        {
            int count = Physics2D.Linecast(from, point, Solid, between);
            for (int i = 0; i < count; i++)
            {
                var hit = between[i];
                if (hit.collider == null || hit.transform.IsChildOf(owner.transform) || hit.transform.IsChildOf(victim)) continue;
                if (hit.rigidbody != null && hit.rigidbody.bodyType == RigidbodyType2D.Dynamic) continue;
                return false;
            }
            return true;
        }

        // Only a solid, visible obstacle met nearly square-on stuns: not a graze, another creature, a
        // breakable, or an invisible boundary the player can't read as a wall.
        private bool IsHeadOnWall(RaycastHit2D hit)
        {
            if (Vector2.Dot(Direction, -hit.normal) < .7f) return false;
            var other = hit.collider;
            if (other.GetComponentInParent<IEnemy>() != null || other.GetComponentInParent<PlayerHealth>() != null ||
                other.GetComponentInParent<IHitReceiver>() != null) return false;
            // The wall must be drawn where it was met. Props keep their art beside or under the collider, not
            // above it: tile props on a sibling map next to a hidden collision map, sprite props on an Art child
            // (found 15 Nov; boars never stunned on boulders, logs or fences). So look at the collider's own object
            // and parents, then everything under its parent, for art covering the point just inside the obstacle.
            Vector2 point = hit.point + Direction * .1f;
            for (var t = other.transform; t != null; t = t.parent)
            {
                var own = t.GetComponent<Renderer>();
                if (own != null && Draws(own, point)) return true;
            }
            var prop = other.transform.parent != null ? other.transform.parent : other.transform;
            foreach (var renderer in prop.GetComponentsInChildren<Renderer>())
                if (Draws(renderer, point)) return true;
            return false;
        }

        private static readonly int GroundLayer = SortingLayer.NameToID("Ground");

        // Enabled art above the ground (not grass, decals or shadows) that covers the point.
        private static bool Draws(Renderer renderer, Vector2 point)
        {
            if (!renderer.enabled || renderer.sortingLayerID == GroundLayer) return false;
            if (renderer is TilemapRenderer)
            {
                var map = renderer.GetComponent<Tilemap>();
                return map != null && map.color.a > .05f && map.HasTile(map.WorldToCell(point));
            }
            var bounds = renderer.bounds;
            return point.x >= bounds.min.x && point.x <= bounds.max.x && point.y >= bounds.min.y && point.y <= bounds.max.y;
        }

        public void Cancel(bool stopMovement = true)
        {
            clock.Clear(); target = null; HasContact = false; SetArmor(false);
            if (stopMovement) body.linearVelocity = Vector2.zero;
        }
        private void Enter(EnemyAttackPhase phase)
        {
            clock.Enter(phase, phase == EnemyAttackPhase.Windup ? spec.windup : phase == EnemyAttackPhase.Active ? spec.active : spec.recovery);
            body.linearVelocity = Vector2.zero;
            if (phase == EnemyAttackPhase.Active && spec.armoredWhileActive) SetArmor(true);
            // Recovery is the opening: armour never carries into it.
            if (phase == EnemyAttackPhase.Recovery) SetArmor(false);
        }

        // Only clears armour this action set, so another owner's armour is left alone.
        private void SetArmor(bool on)
        {
            if (reaction == null || armored == on) return;
            armored = on; reaction.Armored = on;
        }
    }
}
