using RoadOfTheOldKing.Combat;
using RoadOfTheOldKing.Player;
using UnityEngine;

namespace RoadOfTheOldKing.Enemies
{
    // Native directional art over the existing brain; missing attack/death clips stay explicit fallbacks.
    [RequireComponent(typeof(PursuitBrain), typeof(Damageable), typeof(EnemyCorpseSorting))]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "RoadOfTheOldKing.Combat", null, "MeleeEnemySpriteView")]
    public sealed class MeleeSpriteView : MonoBehaviour
    {
        [SerializeField] private EnemyAnimationSet animations;
        [SerializeField] private SpriteRenderer bodyVisual;
        public EnemyAnimationSet Animations => animations;
        public SpriteRenderer BodyVisual => bodyVisual;
        public bool ShowingRun { get; private set; }
        public int GaitLift { get; private set; }
        private PursuitBrain enemy;
        private Damageable health;
        private Vector2 previous;
        private float gait, idleTime, deathTime, flashUntil;
        private const float SettledDeath = 1000f; // Seconds: well past any death clip and fade.
        private int octant = 6, resetVersion;
        private bool wasAlive, wasStriking;
        private MaterialPropertyBlock properties;
        private DazeStars daze;
        private bool rocking;

        private void Awake()
        {
            enemy = GetComponent<PursuitBrain>(); health = GetComponent<Damageable>();
            properties = new MaterialPropertyBlock();
        }
        private void OnEnable() { health.HitReceived += OnHit; ResetPresentation(); }
        private void OnDisable() => health.HitReceived -= OnHit;
        private void OnHit(CombatHit hit) => flashUntil = Time.time + .1f;
        private void ResetPresentation()
        {
            previous = transform.position; gait = idleTime = flashUntil = 0;
            // Restored already dead (a revisit, a rest, a fallen guardian): hold the last death frame instead of falling again.
            deathTime = health.IsAlive ? 0f : SettledDeath;
            wasAlive = health.IsAlive; resetVersion = enemy.ResetVersion;
        }
        private static bool Has(DirectionalSpriteAnimation clip) => clip != null && !clip.IsEmpty;
        private DirectionalSpriteAnimation AttackClip => enemy.IsCloseAttack && Has(animations.closeAttack) ? animations.closeAttack : animations.attack;
        private void LateUpdate()
        {
            ShowingRun = false;
            GaitLift = 0;
            if (animations == null || bodyVisual == null) return;
            if (resetVersion != enemy.ResetVersion || (!wasAlive && health.IsAlive)) ResetPresentation();
            float distance = Vector2.Distance(previous, transform.position); previous = transform.position;
            if (distance > 1.5f) distance = 0;
            if (health.IsAlive) octant = DirectionalSpriteAnimation.Octant(enemy.FacingDirection);
            var clip = animations.rotations; float progress = 0;
            bool windup = enemy.State == PursuitState.Windup, strike = enemy.State == PursuitState.Striking;
            // A charging body runs; the attack's poses keep the windup and recovery.
            bool strikePose = strike && !(animations.strikeRuns && distance > .0001f);
            // A ground slam shakes the screen once as it lands.
            if (strike && !wasStriking && enemy.ImpactShake > 0f && Camera.main != null &&
                Camera.main.TryGetComponent(out RoadOfTheOldKing.Cameras.CameraFollow2D follow))
            {
                follow.Kick(Vector2.down, enemy.ImpactShake);
                RoadOfTheOldKing.Input.Rumble.Pulse(.8f, .5f, .3f);
            }
            wasStriking = strike;
            if (!health.IsAlive) { deathTime += Time.deltaTime; if (Has(animations.death)) { clip = animations.death; progress = deathTime / clip.Duration(octant); } }
            // A dormant guardian holds the wake clip's first frame (its resting pose) and rises through it.
            else if ((enemy.IsDormant || enemy.IsWaking) && Has(animations.wake)) { clip = animations.wake; progress = enemy.IsDormant ? 0f : enemy.StateProgress; }
            // Dazed against a wall: its own pose, so a plain recovery doesn't look like a crash.
            else if (enemy.IsWallStunned && Has(animations.stunned)) { clip = animations.stunned; progress = enemy.StateProgress; }
            // Standing its ground between attacks reads as the same fight, so it keeps the attack's stance.
            else if ((windup || strikePose || enemy.State == PursuitState.Recovering || (enemy.State == PursuitState.Holding && distance <= .0001f)) && Has(AttackClip))
            {
                clip = AttackClip;
                int contact = clip.contactFrame > 0 ? clip.contactFrame : Mathf.Max(1, clip.FrameCount(octant) / 2);
                int frame = enemy.State == PursuitState.Holding ? 0 : windup ? Mathf.FloorToInt(enemy.StateProgress * contact) : strike ? contact : contact + 1 + Mathf.FloorToInt(enemy.StateProgress * (clip.FrameCount(octant) - contact - 1));
                bodyVisual.sprite = clip.Frame(octant, Mathf.Clamp(frame, 0, clip.FrameCount(octant) - 1));
                clip = null;
            }
            else if (distance > .0001f && (Has(animations.walk) || Has(animations.run)))
            {
                // Run above the threshold (a charge) or whenever there's no walk; one gait phase across both.
                bool run = Has(animations.run) && (!Has(animations.walk) || distance / Mathf.Max(Time.deltaTime, .0001f) >= animations.runAnimationSpeed);
                ShowingRun = run;
                clip = run ? animations.run : animations.walk;
                gait = Mathf.Repeat(gait + distance / (run ? animations.runCycleLength : animations.walkCycleLength), 1);
                bodyVisual.sprite = clip.Sample(octant, gait, out int frame);
                GaitLift = clip.LiftFrom(animations.rotations, octant, frame);
                clip = null;
            }
            else if (Has(animations.idle)) { idleTime += Time.deltaTime; clip = animations.idle; progress = idleTime / clip.Duration(octant); }
            // No idle (the scavenger's breathing loop was dropped, user 28 Nov): stand in the plain rotation.
            else if (Has(animations.rotations)) { clip = animations.rotations; progress = 0f; }
            if (clip != null) bodyVisual.sprite = clip.Sample(octant, progress, out _);
            float alpha = health.IsAlive || Has(animations.death) ? 1 : 1 - Mathf.Clamp01(deathTime / animations.deathFadeDuration);
            bodyVisual.color = new Color(1, 1, 1, alpha); bodyVisual.flipX = false;
            // The hit flash is scaled by the Screen flashes setting (Off: none).
            bodyVisual.GetPropertyBlock(properties); properties.SetFloat("_FlashAmount", Time.time < flashUntil ? Mathf.Clamp01(RoadOfTheOldKing.UI.FeedbackSettings.FlashScale) : 0); bodyVisual.SetPropertyBlock(properties);
            ShowDaze(health.IsAlive && enemy.IsWallStunned ? Mathf.Clamp01(enemy.StateProgress / .08f) * Mathf.Clamp01((1f - enemy.StateProgress) / .15f) : 0f);
            wasAlive = health.IsAlive;
        }

        // Dazed against a wall (user, 29 Nov: "it needs to be more visually apparent the boar is dazed"): the body rocks on
        // its feet and three small stars circle its head, easing in and out with the stun. Smooth motion, between pixels,
        // as the grass moves; the stars are the charge glint's cream and gold. Presentation only.
        private void ShowDaze(float amount)
        {
            amount = amount * amount * (3f - 2f * amount);
            if (amount > 0f) { bodyVisual.transform.localRotation = Quaternion.Euler(0f, 0f, 6f * Mathf.Sin(Time.time * 8.8f) * amount); rocking = true; }
            else if (rocking) { bodyVisual.transform.localRotation = Quaternion.identity; rocking = false; }
            if (amount > 0f && daze == null) daze = new DazeStars(transform);
            if (daze == null) return;
            Vector2 feet = bodyVisual.transform.position;
            daze.Show(bodyVisual, animations.dazeHeight > 0f ? feet + Vector2.up * animations.dazeHeight : new Vector2(feet.x, bodyVisual.bounds.max.y - .1f), amount);
        }

        private sealed class DazeStars
        {
            private static readonly Color32 Cream = new Color32(248, 238, 212, 255), Gold = new Color32(237, 194, 119, 255);
            private static Sprite large, small;
            private readonly Transform root;
            private readonly SpriteRenderer[] stars = new SpriteRenderer[3];

            public DazeStars(Transform owner)
            {
                if (large == null) { large = Star(2); small = Star(1); }
                root = new GameObject("Daze stars").transform;
                root.SetParent(owner, false);
                for (int i = 0; i < stars.Length; i++)
                {
                    var star = new GameObject("Star");
                    star.transform.SetParent(root, false);
                    stars[i] = star.AddComponent<SpriteRenderer>();
                }
                root.gameObject.SetActive(false);
            }

            // Round an ellipse over the head, a turn every 0.9 s; the far half draws behind the head, the near half in front.
            public void Show(SpriteRenderer body, Vector2 centre, float amount)
            {
                bool on = amount > 0f;
                if (root.gameObject.activeSelf != on) root.gameObject.SetActive(on);
                if (!on) return;
                for (int i = 0; i < stars.Length; i++)
                {
                    float angle = Time.time * 7f + i * 2.0944f, far = Mathf.Sin(angle);
                    var star = stars[i];
                    star.transform.position = new Vector3(centre.x + Mathf.Cos(angle) * .42f * amount, centre.y + far * .12f, 0f);
                    star.sortingLayerID = body.sortingLayerID;
                    star.sortingOrder = body.sortingOrder + (far > 0f ? -1 : 1);
                    star.sprite = Mathf.Repeat(Time.time * 5f + i * .37f, 1f) < .7f ? large : small;   // a twinkle
                }
            }

            // A plus of `arm` pixels each way: a cream heart and gold tips.
            private static Sprite Star(int arm)
            {
                var texture = new Texture2D(5, 5, TextureFormat.RGBA32, false) { name = "Daze star", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                var pixels = new Color32[25];
                pixels[12] = Cream;
                for (int d = 1; d <= arm; d++)
                {
                    var colour = d == arm ? Gold : Cream;
                    pixels[2 * 5 + 2 + d] = colour; pixels[2 * 5 + 2 - d] = colour; pixels[(2 + d) * 5 + 2] = colour; pixels[(2 - d) * 5 + 2] = colour;
                }
                texture.SetPixels32(pixels);
                texture.Apply(false, true);
                return Sprite.Create(texture, new Rect(0, 0, 5, 5), new Vector2(.5f, .5f), 16f);
            }
        }
    }
}
