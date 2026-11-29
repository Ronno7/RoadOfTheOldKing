using UnityEngine;

namespace RoadOfTheOldKing.Weapons
{
    // On the ground (before the first pickup) the model keeps the pose authored in the scene: root and
    // model transforms, e.g. planted in the stump. Every other pose is set in world space, so a root
    // rotated to place the pickup never tilts swings, thrusts or the cleave.
    [DisallowMultipleComponent, RequireComponent(typeof(AxeWeapon))]
    [DefaultExecutionOrder(200)]
    public sealed class AxeView : MonoBehaviour
    {
        [SerializeField] private Transform model;
        [SerializeField] private SpriteRenderer blade;
        [SerializeField] private LineRenderer arc;
        [SerializeField] private TrailRenderer trail;
        [Tooltip("Production detached presentation: one scaled sprite centred on the flight position. " +
            "Held placement stays procedural until per-frame hand anchors exist.")]
        [SerializeField] private bool useAnimatedGrip;
        [Tooltip("While held out of combat, let the owner's PlayerWeaponCarry hold it at the hero's side.")]
        [SerializeField] private bool carryOnPlayer;
        [SerializeField] private float spriteAngleOffset;
        [Tooltip("Bob and ring the model while it lies on the ground (prototype pickups).")]
        [SerializeField] private bool bobOnGround = true;
        [Header("Detached presentation")]
        [SerializeField, Min(0.01f)] private float detachedScale = 1.15f;
        [SerializeField, Min(0.1f)] private float rotationsPerSecond = 7f;
        [Header("Spectral Recall")]
        [Tooltip("Shared sprite treatment used only during a successful return. No light or collision changes.")]
        [SerializeField] private Material recallMaterial;
        [SerializeField, Min(0f)] private float recallTrailTime = .10f;
        [SerializeField, Range(0f, 1f)] private float recallTrailWidth = .65f;
        [Tooltip("Played once when a held charge reaches full strength, with the ring turning gold.")]
        [SerializeField] private AudioClip chargeReadySound;
        [SerializeField, Range(0f, 1f)] private float chargeReadyVolume = .5f;
        private AudioSource speaker;
        private bool chargeWasFull;
        private Vector3 originalBladePosition;
        private Vector3 groundModelPosition;
        private Quaternion groundModelRotation;
        private AxeWeapon weapon;
        private Color originalBlade;
        private Sprite originalSprite;
        private ThrowAimGuide guide;
        private SwingSmear smear;
        private Vector3 originalBladeScale;
        private float bladeForwardExtent = 0.45f;
        private bool wasFlying;
        private bool wasReturning;
        private Material originalMaterial;
        private Gradient originalTrailColor, recallTrailColor;
        private float originalTrailTime, originalTrailWidth;
        private int originalSortingLayer;
        private int originalSortingOrder;
        private RoadOfTheOldKing.Player.PlayerCombatController carryOwner;
        private RoadOfTheOldKing.Player.PlayerWeaponCarry carry;
        private Vector3 offset; // world-space model offset from the root for the current pose
        private readonly AnimationCurve ringWidth = AnimationCurve.Linear(0f, 1f, 1f, 1f);

        private void Awake()
        {
            weapon = GetComponent<AxeWeapon>();
            if (chargeReadySound != null)
            {
                speaker = gameObject.AddComponent<AudioSource>();
                Audio.AudioChannels.Route(speaker, Audio.AudioChannel.Effects);
                speaker.playOnAwake = false;
                speaker.spatialBlend = 0f;
            }
            if (trail != null)
            {
                originalTrailColor = trail.colorGradient;
                originalTrailTime = trail.time;
                originalTrailWidth = trail.widthMultiplier;
                recallTrailColor = new Gradient();
                recallTrailColor.SetKeys(new[] {
                    new GradientColorKey(new Color(76f/255f,203f/255f,221f/255f),0f),
                    new GradientColorKey(new Color(42f/255f,127f/255f,149f/255f),1f)
                }, new[] { new GradientAlphaKey(.32f,0f), new GradientAlphaKey(0f,1f) });
            }
            if (model != null)
            {
                groundModelPosition = model.localPosition;
                groundModelRotation = model.localRotation;
            }
            if (blade != null)
            {
                originalBlade = blade.color;
                originalMaterial = blade.sharedMaterial;
                originalSprite = blade.sprite;
                originalBladeScale = blade.transform.localScale;
                originalBladePosition = blade.transform.localPosition;
                originalSortingLayer = blade.sortingLayerID;
                originalSortingOrder = blade.sortingOrder;
                if (model != null && originalSprite != null)
                {
                    var bounds = originalSprite.bounds;
                    var rotation = Quaternion.Euler(0f, 0f, spriteAngleOffset);
                    bladeForwardExtent = 0f;
                    for (int x = 0; x < 2; x++) for (int y = 0; y < 2; y++)
                    {
                        var corner = new Vector3(x == 0 ? bounds.min.x : bounds.max.x,
                            y == 0 ? bounds.min.y : bounds.max.y, 0f);
                        var local = model.InverseTransformPoint(blade.transform.TransformPoint(corner));
                        bladeForwardExtent = Mathf.Max(bladeForwardExtent, (rotation * local).x);
                    }
                }
            }
        }

        private void LateUpdate()
        {
            bool full = weapon.State == AxeState.Charging && weapon.Charge01 >= 1f;
            if (full && !chargeWasFull && speaker != null) speaker.PlayOneShot(chargeReadySound, chargeReadyVolume);
            chargeWasFull = full;
            DrawPose();
            // Compose after every pose path, including detached and side-carry early returns.
            if (blade != null)
            {
                var material = weapon.isActiveAndEnabled && weapon.State == AxeState.Returning && recallMaterial != null
                    ? recallMaterial : originalMaterial;
                if (blade.sharedMaterial != material) blade.sharedMaterial = material;
            }
        }

        private void DrawPose()
        {
            if (model == null || weapon.Settings == null)
                return;
            bool returning = weapon.isActiveAndEnabled && weapon.State == AxeState.Returning && recallMaterial != null;
            bool flying = weapon.isActiveAndEnabled && (weapon.State == AxeState.Flying || weapon.State == AxeState.Returning);
            if (trail != null)
            {
                if (flying != wasFlying || returning != wasReturning)
                {
                    trail.Clear();
                    trail.colorGradient = returning ? recallTrailColor : originalTrailColor;
                    trail.time = returning ? recallTrailTime : originalTrailTime;
                    trail.widthMultiplier = originalTrailWidth * (returning ? recallTrailWidth : 1f);
                }
                trail.emitting = flying;
            }
            wasFlying = flying;
            wasReturning = returning;
            if (arc != null)
                arc.enabled = false;
            // The swing's own smear carries the reach (#104); the old lines only for the F4 comparison.
            if (smear == null && weapon.isActiveAndEnabled)
                smear = SwingSmear.Create(weapon, originalMaterial != null ? originalMaterial : blade != null ? blade.sharedMaterial : null);
            if (weapon.ThrowPhase == ThrowPhase.Aim && weapon.Owner != null)
                DrawThrowAim();
            else if (guide != null)
                guide.Hide();
            if (blade != null)
            {
                blade.color = Color.Lerp(originalBlade, new Color(1f, 0.85f, 0.25f), weapon.Charge01);
                blade.sprite = originalSprite;
                blade.enabled = true;
                blade.transform.localScale = originalBladeScale;
                blade.transform.localPosition = originalBladePosition;
                blade.flipX = false;
                blade.sortingLayerID = originalSortingLayer;
                blade.sortingOrder = originalSortingOrder;
            }

            if (useAnimatedGrip && weapon.IsAway && blade != null && originalSprite != null)
            {
                DrawDetached();
                SortAboveLodgedTarget();
                return;
            }

            if (carryOnPlayer && weapon.State == AxeState.Held && !weapon.IsThrowing && weapon.Owner != null)
            {
                transform.position = weapon.Owner.transform.position;
                if (carryOwner != weapon.Owner)
                {
                    carryOwner = weapon.Owner;
                    carry = carryOwner.GetComponent<RoadOfTheOldKing.Player.PlayerWeaponCarry>();
                }
                if (carry != null && carry.TryApply(model, blade))
                    return;
            }

            if (weapon.State == AxeState.OnGround)
            {
                // The authored pose, relative to the (possibly rotated) root.
                model.localPosition = groundModelPosition;
                model.localRotation = groundModelRotation;
                if (bobOnGround)
                {
                    model.position += Vector3.up * (0.06f + Mathf.Sin(Time.time * 3f) * 0.04f);
                    DrawArc(transform.position, 0.55f, 0f, 360f, new Color(1f, 0.8f, 0.3f, 0.55f));
                }
                return;
            }

            // Held and attack poses: offset and angle in world space around the root.
            float angle = Mathf.Atan2(weapon.AimDirection.y, weapon.AimDirection.x) * Mathf.Rad2Deg;
            offset = Vector3.zero;
            if (weapon.Owner != null && !weapon.IsAway)
            {
                transform.position = weapon.Owner.transform.position;
                offset = (Vector3)weapon.AimDirection * 0.5f;
            }

            switch (weapon.State)
            {
                case AxeState.LightChop:
                    angle = DrawLightSlash();
                    break;
                case AxeState.Charging:
                    angle += Mathf.Sin(Time.time * 35f) * weapon.Charge01 * 8f;
                    if (SwingSmear.ShowLines)
                        DrawArc(transform.position, 0.75f, -90f, 360f * weapon.Charge01,
                            weapon.Charge01 >= 1f ? new Color(1f, 0.8f, 0.1f) : new Color(0.7f, 0.85f, 1f));
                    break;
                case AxeState.Cleaving:
                    angle += 360f * weapon.AttackProgress;
                    offset = new Vector3(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad)) * 1.1f;
                    if (SwingSmear.ShowLines)
                        DrawArc(transform.position, weapon.CleaveRadius, angle - 300f, 300f,
                            new Color(1f, 0.75f, 0.2f, 0.85f));
                    break;
                case AxeState.Flying:
                case AxeState.Returning:
                    angle -= weapon.FlightSeconds * rotationsPerSecond * 360f;
                    break;
                case AxeState.Stuck:
                    angle = Mathf.Atan2(weapon.AttackDirection.y, weapon.AttackDirection.x) * Mathf.Rad2Deg - 25f;
                    break;
            }
            model.SetPositionAndRotation(transform.position + offset, Quaternion.Euler(0f, 0f, angle + spriteAngleOffset));
        }

        private void OnDestroy()
        {
            if (guide != null) Destroy(guide.gameObject);
            if (smear != null) Destroy(smear.gameObject);
        }

        private void OnDisable()
        {
            if (guide != null) guide.Hide();
            if (blade != null) { blade.sharedMaterial = originalMaterial; blade.color = originalBlade; }
            if (trail != null)
            {
                trail.emitting = false; trail.Clear();
                if (originalTrailColor != null) trail.colorGradient = originalTrailColor;
                trail.time = originalTrailTime; trail.widthMultiplier = originalTrailWidth;
            }
            wasFlying = wasReturning = false;
        }

        // An axe lodged in a sprite (the Recall stone, an enemy) draws just above it, so its buried blade
        // never shows the sprite cutting through it (user, 22 Nov: "obvious clipping" at the stone).
        private Transform sortedTarget;
        private SpriteRenderer[] sortedTargetRenderers;

        private void SortAboveLodgedTarget()
        {
            var target = weapon.StuckTarget;
            if (target == null) { sortedTarget = null; return; }
            if (target != sortedTarget)
            {
                sortedTarget = target;
                var owner = target.GetComponentInParent<RoadOfTheOldKing.Combat.IHitReceiver>() as Component;
                sortedTargetRenderers = (owner != null ? owner.transform : target).GetComponentsInChildren<SpriteRenderer>();
            }
            int layer = SortingLayer.GetLayerValueFromID(blade.sortingLayerID), order = blade.sortingOrder;
            var drawn = blade.bounds;
            foreach (var r in sortedTargetRenderers)
            {
                // Only sprites the drawn axe overlaps (a tree's canopy high above its trunk stays on top).
                if (r == null || !r.enabled || r == blade) continue;
                var b = r.bounds;
                if (drawn.max.x < b.min.x || drawn.min.x > b.max.x || drawn.max.y < b.min.y || drawn.min.y > b.max.y) continue;
                int value = SortingLayer.GetLayerValueFromID(r.sortingLayerID);
                if (value < layer || (value == layer && r.sortingOrder < order)) continue;
                layer = value;
                blade.sortingLayerID = r.sortingLayerID;
                order = r.sortingOrder + 1;
            }
            blade.sortingOrder = order;
        }

        private void DrawDetached()
        {
            // The same top-down sprite, scale and center survive launch, impact and Recall.
            // Do not lift the prop above its collision point and snap it down when it stops.
            float angle = Mathf.Atan2(weapon.AttackDirection.y, weapon.AttackDirection.x) * Mathf.Rad2Deg;
            angle += spriteAngleOffset;
            angle += weapon.State == AxeState.Stuck
                ? -25f : -weapon.FlightSeconds * rotationsPerSecond * 360f;
            model.SetPositionAndRotation(weapon.transform.position, Quaternion.Euler(0f, 0f, angle));

            // The pickup's pivot is at its grip. Center detached rotation without changing
            // the imported pivot used by walking, authored hands or the stump pickup.
            blade.transform.localScale = originalBladeScale * detachedScale;
            blade.transform.localPosition = -Vector3.Scale(originalSprite.bounds.center, blade.transform.localScale);
        }

        private float DrawLightSlash()
        {
            float progress = weapon.AttackProgress;
            float direction = weapon.ComboIndex == 1 ? -1f : 1f;
            float aimAngle = Mathf.Atan2(weapon.AttackDirection.y, weapon.AttackDirection.x) * Mathf.Rad2Deg;
            float halfArc = weapon.LightArc * 0.5f;
            float slashTime = weapon.LightSwingProgress;
            if (weapon.IsLightThrust)
            {
                // Place the tip at the lane end, accounting for the long halberd sprite.
                float extension = Mathf.Max(0.15f, weapon.LightReach - bladeForwardExtent);
                float radius = weapon.LightPhase == MeleePhase.Windup
                    ? Mathf.Lerp(0.5f, 0.15f, progress / weapon.LightWindupFraction)
                    : weapon.LightPhase == MeleePhase.Active ? Mathf.Lerp(0.15f, extension, slashTime)
                    : Mathf.Lerp(extension, 0.5f, Mathf.SmoothStep(0f, 1f,
                        Mathf.InverseLerp(weapon.LightSwingEndFraction, 1f, progress)));
                offset = (Vector3)weapon.AttackDirection * radius;
                return aimAngle;
            }
            float sweepProgress = 1f - Mathf.Pow(1f - slashTime, 3f);
            float sweepAngle = aimAngle + Mathf.Lerp(-halfArc, halfArc, sweepProgress) * direction;
            float poseAngle = sweepAngle;
            float reach = Mathf.Max(0.25f, weapon.LightReach - 0.45f);
            float poseRadius;

            if (progress < weapon.LightWindupFraction)
            {
                float windup = Mathf.InverseLerp(0f, weapon.LightWindupFraction, progress);
                poseAngle = aimAngle - Mathf.Lerp(halfArc * 0.65f, halfArc, windup) * direction;
                poseRadius = Mathf.Lerp(0.5f, 0.6f, windup);
            }
            else if (progress <= weapon.LightSwingEndFraction)
                poseRadius = Mathf.Lerp(0.6f, reach, sweepProgress);
            else
            {
                float recovery = Mathf.SmoothStep(0f, 1f,
                    Mathf.InverseLerp(weapon.LightSwingEndFraction, 1f, progress));
                poseAngle = Mathf.Lerp(sweepAngle, aimAngle, recovery);
                poseRadius = Mathf.Lerp(reach, 0.5f, recovery);
            }
            offset = new Vector3(Mathf.Cos(poseAngle * Mathf.Deg2Rad), Mathf.Sin(poseAngle * Mathf.Deg2Rad)) * poseRadius;

            return poseAngle;
        }

        // Chalk dashes to where the axe will stop, pulsing out at its flight speed (ThrowAimGuide).
        private void DrawThrowAim()
        {
            if (guide == null) guide = ThrowAimGuide.Create(originalMaterial != null ? originalMaterial : blade != null ? blade.sharedMaterial : null);
            float reach = weapon.PreviewAim(out var first);
            guide.Draw(weapon.Owner.transform.position, weapon.AimDirection, reach, first != null, weapon.Settings.throwSpeed);
        }

        private void DrawArc(Vector3 center, float radius, float startAngle, float sweep, Color color)
        {
            if (arc == null)
                return;
            arc.enabled = true;
            arc.widthCurve = ringWidth;
            arc.widthMultiplier = 0.045f;
            arc.positionCount = 33;
            arc.startColor = color;
            arc.endColor = color;
            for (int i = 0; i < 33; i++)
            {
                float angle = (startAngle + sweep * i / 32f) * Mathf.Deg2Rad;
                arc.SetPosition(i, center + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * radius);
            }
        }
    }
}
