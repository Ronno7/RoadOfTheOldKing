using RoadOfTheOldKing.UI;
using UnityEngine;

namespace RoadOfTheOldKing.Cameras
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    public sealed class CameraFollow2D : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private Vector3 offset = new Vector3(0f, 0f, -10f);
        [Tooltip("Seconds of follow smoothing. Set to zero for exact following.")]
        [SerializeField, Min(0f)] private float smoothTime = 0.1f;
        [Header("Kick")]
        [Tooltip("How quickly an impact kick settles (per second, real time).")]
        [SerializeField, Min(1f)] private float kickRecovery = 16f;
        [Tooltip("Largest kick offset in world units.")]
        [SerializeField, Min(0f)] private float maxKick = .4f;
        [Header("Framing")]
        [Tooltip("Seconds of smoothing while a framing request moves the target off centre, and back.")]
        [SerializeField, Min(0f)] private float framingSmoothTime = .3f;
        // In a fight the view leans a little toward the nearest enemy hunting the hero, so both stay framed (user, 28 Nov:
        // yes to a subtle situational camera; THOUGHTS: "combat dynamically focuses on player and enemies").
        [SerializeField, Range(0f, .5f)] private float combatLean = .2f;
        [SerializeField, Min(0f)] private float maxCombatLean = 1f;
        [SerializeField, Min(0f)] private float combatLeanRange = 9f;
        [SerializeField, Min(.01f)] private float combatLeanSmoothTime = .45f;
        private Vector2 combatOffset, combatVelocity;
        // The view sits a little ahead of where the hero looks, the aim from mouse or stick, else movement (user, 18 Nov:
        // "a small look-ahead toward where the player faces", asked again 29 Nov). Look-ahead and lean together stay
        // within a small reach, so the hero never drifts far from the middle.
        [SerializeField, Min(0f)] private float lookAhead = .75f;
        [SerializeField, Min(.01f)] private float lookAheadSmoothTime = .5f;
        [SerializeField, Min(0f)] private float maxSituational = 1.25f;
        private Vector2 aheadOffset, aheadVelocity;
        private Transform aimOwner;
        private RoadOfTheOldKing.Player.PlayerCombatController aimSource;
        private Vector3 velocity;
        // The follow position without the kick, so a kick never feeds back into the smoothing.
        private Vector3 basePosition;
        private Vector2 kick;
        private CameraFreelook2D freelook;
        private Camera view;
        // One framing request at a time (e.g. the bonfire menu): the target sits at this viewport point.
        private object framingOwner;
        private Vector2 framingPoint;
        private float framingBlend;

        private void Awake()
        {
            freelook = GetComponent<CameraFreelook2D>();
            view = GetComponent<Camera>();
            // Existing scenes may contain standalone cameras rather than prefab instances.
            // Compose the feature at runtime without rewriting their authored scene state.
            if (freelook == null) freelook = gameObject.AddComponent<CameraFreelook2D>();
            basePosition = transform.position;
        }

        private void OnEnable() => velocity = Vector3.zero;
        private void Start() => SnapToTarget();

        // A brief, capped offset along an impact; scaled by the shake accessibility setting.
        public void Kick(Vector2 direction, float distance)
        {
            if (direction.sqrMagnitude < .0001f || distance <= 0f) return;
            kick = Vector2.ClampMagnitude(kick + direction.normalized * distance * Mathf.Max(0f, FeedbackSettings.ShakeScale), maxKick);
        }

        // Puts the target at a viewport point (0..1, e.g. (1/3, 0.5) for the left third) until cleared by the
        // same owner. Freelook is ignored meanwhile.
        public void SetFraming(object owner, Vector2 viewportPoint)
        {
            framingOwner = owner;
            framingPoint = viewportPoint;
        }

        public void ClearFraming(object owner)
        {
            if (framingOwner == owner) framingOwner = null;
        }

        private Vector3 FramingOffset()
        {
            if (view == null || !view.orthographic) return Vector3.zero;
            float height = view.orthographicSize * 2f, width = height * view.aspect;
            return new Vector3((.5f - framingPoint.x) * width, (.5f - framingPoint.y) * height, 0f) * framingBlend;
        }

        private Vector2 AimDirection()
        {
            if (aimOwner != target)
            {
                aimOwner = target;
                aimSource = target != null ? target.GetComponent<RoadOfTheOldKing.Player.PlayerCombatController>() : null;
            }
            if (aimSource == null) return Vector2.zero;
            Vector2 aim = aimSource.AimDirection;
            return aim.sqrMagnitude > .0001f ? aim.normalized : Vector2.zero;
        }

        private Vector2 CombatLeanGoal()
        {
            if (combatLean <= 0f) return Vector2.zero;
            Vector2 from = target.position;
            Component nearest = null;
            float best = combatLeanRange * combatLeanRange;
            foreach (var enemy in RoadOfTheOldKing.Enemies.EnemyRegistry.Active)
            {
                if (enemy == null || !enemy.IsAware || enemy.IsDefeated || !(enemy is Component body) || body == null) continue;
                float distance = ((Vector2)body.transform.position - from).sqrMagnitude;
                if (distance < best) { best = distance; nearest = body; }
            }
            return nearest == null ? Vector2.zero
                : Vector2.ClampMagnitude(((Vector2)nearest.transform.position - from) * combatLean, maxCombatLean);
        }

        private void LateUpdate()
        {
            // Kicks settle in real time so they read through hit-stop and pause leases alike.
            kick = Vector2.Lerp(kick, Vector2.zero, 1f - Mathf.Exp(-kickRecovery * Time.unscaledDeltaTime));
            Vector2 lookOffset = freelook != null ? freelook.Evaluate(target, Time.deltaTime) : Vector2.zero;
            // Real time: the bonfire doesn't pause the world, but menus may.
            framingBlend = Mathf.MoveTowards(framingBlend, framingOwner != null ? 1f : 0f,
                Time.unscaledDeltaTime / Mathf.Max(.01f, framingSmoothTime));
            if (framingOwner != null) lookOffset = Vector2.zero;
            if (target == null || Time.deltaTime <= 0f)
            {
                transform.position = basePosition + (Vector3)kick;
                return;
            }

            Vector3 followCenter = target.position + offset;
            // No lean while a bonfire or dialogue frames the shot, or while free look steers the view; neither moves of its
            // own accord with Reduce motion on.
            bool steered = framingOwner != null || lookOffset.sqrMagnitude > .0001f || RoadOfTheOldKing.UI.FeedbackSettings.ReduceMotion;
            Vector2 leanGoal = steered ? Vector2.zero : CombatLeanGoal();
            combatOffset = Vector2.SmoothDamp(combatOffset, leanGoal, ref combatVelocity, combatLeanSmoothTime, Mathf.Infinity, Time.deltaTime);
            Vector2 aheadGoal = steered ? Vector2.zero : AimDirection() * lookAhead;
            aheadOffset = Vector2.SmoothDamp(aheadOffset, aheadGoal, ref aheadVelocity, lookAheadSmoothTime, Mathf.Infinity, Time.deltaTime);
            Vector2 situational = Vector2.ClampMagnitude(aheadOffset + combatOffset, maxSituational);
            Vector3 destination = followCenter + (Vector3)lookOffset + FramingOffset() + (Vector3)situational;
            float smoothing = framingBlend > 0f && framingBlend < 1f ? Mathf.Max(smoothTime, framingSmoothTime * .5f) : smoothTime;
            basePosition = smoothing <= 0f
                ? destination
                : Vector3.SmoothDamp(basePosition, destination, ref velocity,
                    smoothing, Mathf.Infinity, Time.deltaTime);
            if (freelook != null && freelook.isActiveAndEnabled)
                basePosition = freelook.Constrain(basePosition, followCenter);
            transform.position = basePosition + (Vector3)kick;
        }

        [ContextMenu("Snap To Target")]
        public void SnapToTarget()
        {
            if (freelook != null) freelook.ResetLook();
            velocity = Vector3.zero;
            kick = Vector2.zero;
            aheadOffset = aheadVelocity = combatOffset = combatVelocity = Vector2.zero;
            if (target != null)
                basePosition = transform.position = target.position + offset;
        }
    }
}
