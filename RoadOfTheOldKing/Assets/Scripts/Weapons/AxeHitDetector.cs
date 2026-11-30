using RoadOfTheOldKing.Enemies;
using System.Collections.Generic;
using RoadOfTheOldKing.Combat;
using RoadOfTheOldKing.World;
using UnityEngine;

namespace RoadOfTheOldKing.Weapons
{
    // Physics queries and hit deduplication are independent of weapon state and visuals.
    public sealed class AxeHitDetector
    {
        // A tagged prop and the terrain can share the same face. Ignore rounding at their contact.
        private const float SurfaceContactTolerance = .001f;
        private readonly Transform owner;
        private readonly Transform weapon;
        private readonly ContactFilter2D filter = new ContactFilter2D { useTriggers = true };
        private readonly ContactFilter2D solidFilter = new ContactFilter2D { useTriggers = false };
        private readonly List<Collider2D> overlaps = new List<Collider2D>(16);
        private readonly List<RaycastHit2D> casts = new List<RaycastHit2D>(16);
        private readonly List<RaycastHit2D> sight = new List<RaycastHit2D>(8);
        private readonly HashSet<IHitReceiver> hitTargets = new HashSet<IHitReceiver>();
        private readonly System.Action<CombatHit> confirmedHit;
        private readonly System.Action<SurfaceStrike> surfaceStruck;
        private readonly System.Func<Vector2, bool> canReach;
        private Vector2 meleeOrigin;
        private bool solidStruck;

        public AxeHitDetector(Transform owner, Transform weapon, System.Action<CombatHit> confirmedHit = null,
            System.Action<SurfaceStrike> surfaceStruck = null)
        {
            this.owner = owner;
            this.weapon = weapon;
            this.confirmedHit = confirmedHit;
            this.surfaceStruck = surfaceStruck;
            canReach = CanReachMeleePoint;
        }

        public void BeginAttack() { hitTargets.Clear(); solidStruck = false; }

        // Counts a target as already hit for this attack (e.g. the one a recalled axe is pulled out of).
        public void Exclude(IHitReceiver receiver) { if (receiver != null) hitTargets.Add(receiver); }

        // The aim guide uses the same swept radius and exclusions as flight, without hits.
        public float PreviewFlightDistance(Vector2 origin, Vector2 direction, float distance, float radius) =>
            PreviewFlight(origin, direction, distance, radius, out _);

        // Also reports the first thing in the way (null when the throw runs its full range).
        public float PreviewFlight(Vector2 origin, Vector2 direction, float distance, float radius, out Collider2D first)
        {
            first = null;
            Physics2D.CircleCast(origin, radius, direction, filter, casts, distance);
            foreach (var cast in casts)
                if (IsCandidate(cast.collider) && cast.distance < distance) { distance = cast.distance; first = cast.collider; }
            return distance;
        }

        // Low cover (World.ThrowOver) stops the hero but never the axe.
        private bool IsCandidate(Collider2D collider) => collider != null &&
            !collider.transform.IsChildOf(owner) && !collider.transform.IsChildOf(weapon) &&
            !collider.TryGetComponent<RoadOfTheOldKing.World.ThrowOver>(out _) &&
            (!collider.isTrigger ||
                (collider.TryGetComponent<EnemyHurtbox>(out var hurtbox) && hurtbox.CanReceiveHits));

        private bool BlocksMelee(Collider2D collider) => IsCandidate(collider) &&
            collider.GetComponentInParent<IHitReceiver>() == null;

        private bool CanReachMeleePoint(Vector2 point)
        {
            Physics2D.Linecast(meleeOrigin, point, solidFilter, sight);
            foreach (var blocker in sight)
                if (BlocksMelee(blocker.collider)) return false;
            return true;
        }

        private void Apply(Collider2D collider, CombatHit hit, Vector2 impactPoint)
        {
            var receiver = collider.GetComponentInParent<IHitReceiver>();
            if (receiver != null && hitTargets.Add(receiver))
            {
                var resolved = new CombatHit(hit.Source, hit.Kind, hit.Damage, hit.Direction,
                    hit.Knockback, hit.StaggerDuration, hit.BreaksGuard, impactPoint);
                // Read first: a blow that breaks the object can switch it off.
                var surface = collider.GetComponentInParent<SurfaceTag>();
                bool accepted = receiver.ReceiveHit(resolved);
                if (accepted) confirmedHit?.Invoke(resolved);
                // A tagged object answers either way, so a stone that needs a full cleave still clanks.
                if (surface != null) surfaceStruck?.Invoke(new SurfaceStrike(surface.Material, impactPoint, hit.Direction, accepted));
            }
        }

        // Plain world objects, at most once per attack, so a sweep past a fence doesn't rattle.
        private void StrikeSolid(Collider2D collider, Vector2 point, Vector2 direction)
        {
            if (solidStruck) return;
            var surface = collider.GetComponentInParent<SurfaceTag>();
            if (surface == null || !surface.Answers(owner.position, point, direction)) return;
            solidStruck = true;
            surfaceStruck?.Invoke(new SurfaceStrike(surface.Material, point, direction, false));
        }

        public void Melee(Vector2 center, Vector2 aim, float radius, float arc, CombatHit hit, float laneWidth = 0f)
        {
            meleeOrigin = center;
            WeaponSweep.Raise(new WeaponSweep(hit.Source, center, center, aim,
                radius, arc, laneWidth, true, canReach));
            if (laneWidth > 0f)
                Physics2D.OverlapBox(center + aim * (radius * 0.5f), new Vector2(radius, laneWidth),
                    Mathf.Atan2(aim.y, aim.x) * Mathf.Rad2Deg, filter, overlaps);
            else
                Physics2D.OverlapCircle(center, radius, filter, overlaps);
            Collider2D nearestSolid = null;
            Vector2 nearestPoint = center, nearestDirection = aim;
            foreach (var collider in overlaps)
            {
                if (!IsCandidate(collider))
                    continue;
                Vector2 point = collider.ClosestPoint(center);
                Vector2 direction = point - center;
                if (laneWidth <= 0f && arc < 360f && direction.sqrMagnitude > 0.001f && Vector2.Angle(aim, direction) > arc * 0.5f)
                    continue;

                bool worldSolid = BlocksMelee(collider);
                float contactDistance = direction.magnitude;
                bool obstructed = false;
                Physics2D.Linecast(center, point, solidFilter, sight);
                foreach (var blocker in sight)
                    if (blocker.collider != collider && BlocksMelee(blocker.collider) &&
                        (!worldSolid || blocker.distance < contactDistance - SurfaceContactTolerance))
                    {
                        obstructed = true;
                        break;
                    }
                if (obstructed)
                    continue;
                Vector2 toward = direction.sqrMagnitude > 0.001f ? direction : aim;
                if (!worldSolid)
                {
                    Apply(collider, new CombatHit(hit.Source, hit.Kind, hit.Damage, toward,
                        hit.Knockback, hit.StaggerDuration, hit.BreaksGuard), point);
                    continue;
                }
                if (solidStruck || (nearestSolid != null && direction.sqrMagnitude >= (nearestPoint - center).sqrMagnitude))
                    continue;
                var surface = collider.GetComponentInParent<SurfaceTag>();
                if (surface != null && surface.Answers(owner.position, point, toward))
                {
                    nearestSolid = collider;
                    nearestPoint = point;
                    nearestDirection = toward;
                }
            }
            if (nearestSolid != null) StrikeSolid(nearestSolid, nearestPoint, nearestDirection);
        }

        public bool Flight(Vector2 origin, Vector2 destination, float radius, CombatHit hit,
            bool stopAtImpact, out RaycastHit2D impact)
        {
            impact = default;
            Vector2 delta = destination - origin;
            Physics2D.CircleCast(origin, radius, delta.normalized, filter, casts, delta.magnitude);
            casts.Sort((a, b) => a.distance.CompareTo(b.distance));
            foreach (var cast in casts)
            {
                if (!IsCandidate(cast.collider))
                    continue;
                Apply(cast.collider, hit, cast.point);
                if (stopAtImpact)
                {
                    if (BlocksMelee(cast.collider)) StrikeSolid(cast.collider, cast.point, delta.normalized);
                    impact = cast;
                    WeaponSweep.Raise(new WeaponSweep(hit.Source, origin,
                        origin + delta.normalized * cast.distance, delta.normalized,
                        radius, 0f, 0f, false, null));
                    return true;
                }
            }
            WeaponSweep.Raise(new WeaponSweep(hit.Source, origin, destination,
                delta.normalized, radius, 0f, 0f, false, null));
            return false;
        }
    }
}
