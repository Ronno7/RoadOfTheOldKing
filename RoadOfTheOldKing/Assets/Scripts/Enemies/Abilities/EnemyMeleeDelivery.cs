using RoadOfTheOldKing.Combat;
using System;
using RoadOfTheOldKing.Player;
using UnityEngine;

namespace RoadOfTheOldKing.Enemies
{
    // Contact geometry only. Actions own timing and consume one contact even when protection rejects damage.
    internal static class EnemyMeleeDelivery
    {
        private static readonly RaycastHit2D[] PathHits = new RaycastHit2D[8];
        private static readonly ContactFilter2D Solid = new ContactFilter2D { useTriggers = false };

        // How far a charge or lunge from where the body stands runs along `direction` before it meets something that
        // won't step aside (walls, props, a closed gate), measured to the point of contact, so a drawn warning ends where
        // the attack really stops ("warnings tell the truth"). The hero and other enemies are moving bodies and don't count.
        internal static float RunToObstacle(Collider2D shape, Vector2 direction, float distance)
        {
            if (shape == null || !shape.enabled || direction.sqrMagnitude < .0001f) return distance;
            direction = direction.normalized;
            Vector2 from = shape.attachedRigidbody != null ? shape.attachedRigidbody.position : (Vector2)shape.transform.position;
            int count = shape.Cast(direction, Solid, PathHits, distance);
            float run = distance;
            for (int i = 0; i < count; i++)
            {
                var hit = PathHits[i];
                if (hit.collider == null || (hit.rigidbody != null && hit.rigidbody == shape.attachedRigidbody) || hit.transform.IsChildOf(shape.transform)) continue;
                if (hit.rigidbody != null && hit.rigidbody.bodyType == RigidbodyType2D.Dynamic) continue;
                run = Mathf.Min(run, Mathf.Max(0f, Vector2.Dot(hit.point - from, direction)));
            }
            return run;
        }

        internal static bool Bite(GameObject source, PlayerHealth target, Vector2 origin, Vector2 facing,
            float radius, int damage, float knockback, float stagger, Func<Vector2, bool> clear)
        {
            var shape = target != null ? target.GetComponent<Collider2D>() : null;
            if (shape == null || !shape.enabled) return false;
            Vector2 point = shape.ClosestPoint(origin);
            if (Vector2.Distance(point, origin) > radius || !clear(point)) return false;
            target.Health.ReceiveHit(new CombatHit(source, AttackKind.EnemyMelee, damage, facing, knockback, stagger, false, point));
            return true;
        }

        internal static bool Arc(GameObject source, PlayerHealth target, Vector2 origin, Vector2 facing,
            float reach, float arc, int damage, float knockback, float stagger, Func<Vector2, bool> clear)
        {
            var collider = target != null ? target.GetComponent<Collider2D>() : null;
            if (collider == null || !collider.enabled) return false;
            Vector2 point = collider.ClosestPoint(origin), direction = point - origin;
            if (direction.magnitude > reach ||
                (direction.sqrMagnitude > .001f && Vector2.Angle(facing, direction) > arc * .5f) || !clear(point)) return false;
            // A full circle (the Watcher's slam) pushes away from its centre wherever the player stands; along the
            // facing, a player circling behind was pushed into the boss (18 Nov). An arc pushes along its swing.
            Vector2 push = arc >= 360f && direction.sqrMagnitude > .0001f ? direction.normalized : facing;
            target.Health.ReceiveHit(new CombatHit(source, AttackKind.EnemyMelee, damage, push,
                knockback, stagger, false, point));
            // A defended/dodged contact still consumes the attack's one attempt.
            return true;
        }
    }
}
