using RoadOfTheOldKing.Combat;
using RoadOfTheOldKing.Player;
using RoadOfTheOldKing.Progression;
using RoadOfTheOldKing.Weapons;
using UnityEngine;

namespace RoadOfTheOldKing.Enemies
{
    public enum PursuitState { Idle, Pursuing, Windup, Striking, Recovering, Returning, Defeated, Watching, Holding, Dormant, Waking, Sidestepping }

    [DisallowMultipleComponent, RequireComponent(typeof(Damageable), typeof(HitReaction), typeof(Rigidbody2D))]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "RoadOfTheOldKing.Combat", null, "SimpleMeleeEnemy")]
    public sealed class PursuitBrain : MonoBehaviour, IEnemy, IEnemyFacing, IEnemyAttackShape, IResetOnRest, ISceneVisitParticipant, IProgressParticipant
    {
        [SerializeField] private PlayerHealth target;
        [Tooltip("Optional authored action. Unassigned legacy enemies retain their serialized melee tuning.")]
        [SerializeField] private EnemyAttackDefinition attack;
        [SerializeField, Min(0.1f)] private float moveSpeed = 2.1f;
        [SerializeField, Min(0.1f)] private float noticeRadius = 5f;
        [Tooltip("Continuous visible exposure before pursuit. Zero preserves instant detection.")]
        [SerializeField, Min(0f)] private float watchDuration;
        [Tooltip("Seconds to lose full suspicion after the player leaves sight or notice range.")]
        [SerializeField, Min(.05f)] private float forgetDuration = .6f;
        [Tooltip("Gives up and walks home when it strays this far from home.")]
        [SerializeField, Min(0.1f)] private float leashRadius = 5.5f;
        [Tooltip("Seconds without line of sight before it gives up the chase.")]
        [SerializeField, Min(0f)] private float loseSightTime = 2f;
        [SerializeField, Min(0.1f)] private float attackDistance = 1.25f;
        [SerializeField, Min(0.1f)] private float attackReach = 1.65f;
        [SerializeField, Range(1f, 180f)] private float attackArc = 85f;
        [SerializeField, Min(0.05f)] private float windupDuration = 0.65f;
        [SerializeField, Min(0.02f)] private float strikeDuration = 0.12f;
        [SerializeField, Min(0.05f)] private float recoveryDuration = 0.9f;
        [SerializeField, Min(1)] private int damage = 20;
        [Tooltip("Pause after a weapon stagger before acting again. The knockback keeps sliding through it.")]
        [SerializeField, Min(0f)] private float hitRecovery = 0.1f;

        [Header("Duel sequence (optional)")]
        [Tooltip("Committed close attack: chosen when the player is close, and the single follow-up when the main attack misses a player still in its reach. Unassigned keeps one attack.")]
        [SerializeField] private EnemyAttackDefinition closeAttack;
        [Tooltip("Share of the close attack's reach inside which it opens with the close attack instead of the main one.")]
        [SerializeField, Range(.1f, 1f)] private float closeRangeFraction = .75f;
        [Tooltip("A missed main attack continues into the close attack when the player is still in its reach. Off: the main attack's recovery is always the opening.")]
        [SerializeField] private bool followUpOnMiss = true;

        [Header("Far attack (optional)")]
        [Tooltip("Committed attack used on a player in sight this far off or further. Unassigned: it only walks in.")]
        [SerializeField] private EnemyAttackDefinition farAttack;
        [SerializeField, Min(0f)] private float farAttackRange = 5f;
        [Tooltip("Seconds between far attacks, from the start of the last; it walks in meanwhile.")]
        [SerializeField, Min(0f)] private float farAttackInterval = 6f;

        [Header("Guardian (optional)")]
        [Tooltip("Sits dormant until the player comes this close in sight, or strikes it, then rises. Zero: no dormant stage.")]
        [SerializeField, Min(0f)] private float wakeRadius;
        [Tooltip("Seconds the rise takes before it fights.")]
        [SerializeField, Min(0f)] private float wakeDuration = 1.5f;
        [Tooltip("Once this encounter is recorded, the guardian stays a fallen ruin through rest and reloads.")]
        [SerializeField] private EncounterUnlock defeatRecord;
        [Tooltip("Distance kept, facing the player, during its cooldown between attack sequences. Zero closes straight in.")]
        [SerializeField, Min(0f)] private float holdDistance;
        [Tooltip("Pause after a finished attack sequence before the next; it keeps its distance meanwhile.")]
        [SerializeField, Min(0f)] private float attackCooldown;
        [Tooltip("Random extra cooldown, up to this many seconds, so a swarm doesn't strike in lockstep.")]
        [SerializeField, Min(0f)] private float cooldownJitter;

        [Header("Reading the player (optional)")]
        [Tooltip("While the player is committed (drinking, axe away, catching, recovering from a chop) its cooldown runs this many times faster and it closes in instead of holding off. One: it doesn't read the player.")]
        [SerializeField, Min(1f)] private float exposedCooldownRate = 1f;
        [Tooltip("Share of the windup left on an attack started against a committed player. The direction still locks the same time before the blow. One: the full windup.")]
        [SerializeField, Range(.4f, 1f)] private float exposedWindupScale = 1f;
        [Tooltip("Seconds it must have seen the player committed before it reacts, so it is never frame-perfect.")]
        [SerializeField, Min(0f)] private float reactionDelay = .15f;
        [Tooltip("Chance to step off the line of an axe thrown straight at it. Zero: it never does.")]
        [SerializeField, Range(0f, 1f)] private float sidestepChance;
        [SerializeField, Min(.1f)] private float sidestepDistance = 1.8f;
        [SerializeField, Min(.05f)] private float sidestepDuration = .25f;
        [SerializeField, Min(0f)] private float sidestepCooldown = 2.5f;
        [Tooltip("How far off its body a throw can be aimed and still count as thrown at it.")]
        [SerializeField, Range(1f, 60f)] private float throwThreatAngle = 25f;
        private readonly PlayerRead read = new PlayerRead();
        private float exposedFor, sidestepWait;
        private EnemyBody actor;
        private Damageable health;
        private HitReaction reaction;
        private Rigidbody2D body;
        private Collider2D bodyCollider;
        private float laneLength = float.MaxValue;
        private int laneFrame = -1;
        private float remaining;
        private bool provoked;
        private float stateDuration;
        private EnemyActionRunner action;
        private bool knockedBack;
        private float suspicion;
        private EnemyAttackSpec current;
        private bool inSequence, followUpChecked;
        private float cooldown, farCooldown;
        private MeleeAttackAction melee;
        private bool recordChecked;

        public PursuitState State { get; private set; }
        public Vector2 FacingDirection { get; private set; } = Vector2.down;
        public float AttackReach => Shown.reach;
        public float AttackArc => Shown.arc;
        public float StateProgress => action != null && action.IsRunning ? action.Progress : stateDuration > 0f ? Mathf.Clamp01(1f - remaining / stateDuration) : 0f;
        public bool IsChargeAttack => Shown.chargeSpeed > 0;
        public float ImpactShake => Shown.impactShake;
        public bool IsLaneLocked => action != null && action.IsLocked;
        public Vector2 AttackOrigin => action != null && State == PursuitState.Striking ? action.Origin : (Vector2)transform.position;
        // Where an open-ground charge really ends. The action sets its speed every physics step and the body's damping
        // takes its share of each step (the approved motion keeps that), so speed × time drew the warning about a tile
        // past the stop (18 Nov).
        public float ChargeDistance => Shown.chargeSpeed * Shown.active / (1f + Time.fixedDeltaTime * (body != null ? body.linearDamping : 0f));
        public Vector2 AttackDirection => FacingDirection;
        public bool IsWindingUp => State == PursuitState.Windup;
        public bool IsStriking => State == PursuitState.Striking;
        public float WindupProgress => StateProgress;
        public bool IsAttackLocked => IsLaneLocked;
        public float StrikeSeconds => Shown.active;
        // Ends at the first wall or prop in the way, where the charge really stops: measured while it aims, then kept
        // once it strikes (the lane it committed to).
        public float DrawnLaneLength
        {
            get
            {
                if (!IsChargeAttack) return 0f;
                float full = ChargeDistance + AttackReach;
                if (State != PursuitState.Striking && laneFrame != Time.frameCount)
                {
                    laneFrame = Time.frameCount;
                    laneLength = EnemyMeleeDelivery.RunToObstacle(bodyCollider, AttackDirection, full);
                }
                return Mathf.Min(full, laneLength);
            }
        }
        public float DrawnLaneTravel => Mathf.Min(ChargeDistance, DrawnLaneLength);
        // As wide as the arc actually reaches sideways, so it never overstates the danger.
        public float DrawnLaneWidth => 2f * AttackReach * Mathf.Sin(Mathf.Min(AttackArc, 180f) * .5f * Mathf.Deg2Rad);
        public EnemyActionRunner Action => action;
        public bool IsCloseAttack { get; private set; }
        public bool IsFollowUp { get; private set; }
        public bool IsWallStunned => melee != null && action.IsRunning && melee.WallStunned;
        public EncounterUnlock DefeatRecord => defeatRecord;
        public bool IsDrawing => State == PursuitState.Windup && action != null && action.IsRunning && current.drawSpeed > 0f;

        // Starts one attack outside the duel sequence (no follow-up); the sequence uses BeginSequenceAttack.
        public bool TryBeginAttack(EnemyAttackSpec settings, PlayerHealth victim, Vector2 direction)
        {
            if (action.IsRunning) return false;
            var next = new MeleeAttackAction(gameObject, body, bodyCollider, reaction, HasLineOfSight, settings, victim, direction);
            if (!action.Begin(next)) return false;
            melee = next;
            current = settings; IsCloseAttack = IsFollowUp = false; followUpChecked = true;
            return true;
        }
        private EnemyAttackSpec Settings => attack != null ? attack.settings : new EnemyAttackSpec
        { windup = windupDuration, active = strikeDuration, recovery = recoveryDuration, reach = attackReach,
          arc = attackArc, damage = damage, knockback = 2.4f, stagger = .18f };
        private EnemyAttackSpec CloseSettings => closeAttack != null ? closeAttack.settings : Settings;
        // The attack being shown: the one in progress, otherwise the main attack.
        private EnemyAttackSpec Shown => action != null && action.IsRunning ? current : Settings;
        public int ResetVersion { get; private set; }
        public bool IsAware { get; private set; }
        public float Suspicion => suspicion;
        public bool IsWatching => State == PursuitState.Watching && !IsAware;
        public bool HasWatchingStage => watchDuration > 0f;
        public bool IsDefeated => State == PursuitState.Defeated;
        public bool IsDormant => State == PursuitState.Dormant;
        // Springs a dormant enemy on the next tick, without the player in its wake radius or sight (an ambush, AmbushLeap).
        public void Wake() { if (State == PursuitState.Dormant && health != null && health.IsAlive) provoked = true; }
        public bool IsWaking => State == PursuitState.Waking;
        // Where it settles when not fighting: a guardian goes dormant again.
        private PursuitState RestState => wakeRadius > 0f ? PursuitState.Dormant : PursuitState.Idle;
        public event System.Action PlayerDetected;

        private void Awake()
        {
            actor = new EnemyBody(gameObject);
            health = actor.Health; reaction = actor.Reaction; body = actor.Rigidbody; bodyCollider = actor.Collider;
            action = new EnemyActionRunner();
        }

        private void Start()
        {
            if (target == null)
                target = FindFirstObjectByType<PlayerHealth>();
            if (State == PursuitState.Idle) State = RestState;
        }

        private void OnEnable()
        {
            EnemyRegistry.Register(this);
            reaction.Staggered += OnHit;
            health.HitReceived += OnProvoked;
            health.Defeated += OnDefeated;
        }

        private void OnDisable()
        {
            EnemyRegistry.Unregister(this);
            IsAware = false;
            reaction.Staggered -= OnHit;
            health.HitReceived -= OnProvoked;
            health.Defeated -= OnDefeated;
            action.Cancel();
            EndSequence();
            if (!IsDefeated) SetState(RestState);
            if (body != null)
                body.linearVelocity = Vector2.zero;
        }

        private void FixedUpdate() => Tick(Time.fixedDeltaTime);

        private void Tick(float deltaTime)
        {
            step = deltaTime;
            if (State == PursuitState.Defeated)
            {
                SlideCorpse(deltaTime);
                return;
            }
            if (deltaTime <= 0f)
                return;
            if (!recordChecked && defeatRecord != null && GameSession.Instance != null && !GameSession.Instance.IsLoading)
            {
                recordChecked = true;
                if (defeatRecord.IsUnlocked(GameSession.Instance.Progress)) { StayFallen(); return; }
            }
            if (target == null || !target.IsAlive)
            {
                IsAware = false;
                EndSequence();
                // A dormant guardian stays seated: waking it here raised its arena walls over the death screen.
                if (!IsDormant) SetState(PursuitState.Idle);
                return;
            }
            // Do not overwrite weapon knockback, and never strike while staggered.
            if (reaction.IsStaggered)
            {
                action.Cancel(false);
                EndSequence();
                return;
            }

            remaining -= deltaTime;
            bool committed = ReadPlayer(deltaTime, out bool throwLaunched);
            cooldown = Mathf.Max(0f, cooldown - deltaTime * (committed ? exposedCooldownRate : 1f));
            farCooldown = Mathf.Max(0f, farCooldown - deltaTime);
            sidestepWait = Mathf.Max(0f, sidestepWait - deltaTime);
            if (action.Current is EvadeAction)
            {
                action.Tick(deltaTime);
                if (action.IsRunning) { State = PursuitState.Sidestepping; return; }
                action.Cancel(false);
                State = PursuitState.Idle;
            }
            if (action.IsRunning)
            {
                action.Tick(deltaTime);
                FacingDirection = action.Direction;
                State = action.Phase == EnemyAttackPhase.Windup ? PursuitState.Windup :
                    action.Phase == EnemyAttackPhase.Active ? PursuitState.Striking :
                    action.Phase == EnemyAttackPhase.Recovery ? PursuitState.Recovering : PursuitState.Idle;
                // At most one follow-up, decided once as the recovery begins: a missed main attack with the
                // player still in reach continues into the close attack. Otherwise the recovery is the
                // promised opening and is never cancelled; its facing stays locked, exposing the flank.
                if (action.IsRunning && action.Phase == EnemyAttackPhase.Recovery && !followUpChecked)
                {
                    followUpChecked = true;
                    if (closeAttack != null && followUpOnMiss && !action.HasContact && CanFollowUp(out Vector2 toward))
                    {
                        action.Cancel(false);
                        if (BeginSequenceAttack(CloseSettings, toward, true)) { IsFollowUp = true; State = PursuitState.Windup; return; }
                    }
                }
                if (action.IsRunning) return;
            }
            if (inSequence) EndSequence();
            if (State == PursuitState.Recovering)
            {
                // After a weapon hit the knockback slides out under damping instead of stopping dead.
                if (!knockedBack) body.linearVelocity = Vector2.zero;
                if (remaining > 0f)
                    return;
                SetState(PursuitState.Idle);
            }

            // A guardian sits dormant until the player comes near or strikes it, rises (the player stays in
            // control), then fights. It cannot act while rising.
            if (State == PursuitState.Dormant || State == PursuitState.Waking)
            {
                body.linearVelocity = Vector2.zero;
                if (State == PursuitState.Waking)
                {
                    if (remaining > 0f) return;
                    State = PursuitState.Idle;
                    Engage();
                }
                else
                {
                    bool near = actor.Sees(target.transform, wakeRadius, false) &&
                        ((Vector2)target.transform.position - body.position).magnitude <= wakeRadius;
                    if (!near && !provoked)
                    {
                        // Back on its seat it's whole again: a fight left, or a throw from afar, wears nothing down.
                        health.Heal(health.MaxHealth);
                        return;
                    }
                    provoked = false;
                    SetState(PursuitState.Waking, wakeDuration);
                    return;
                }
            }

            // Once aware it keeps chasing until the player is out of sight for a while or it strays past its
            // own leash; then it walks home, and takes the player up again if struck or followed back in.
            Vector2 toTarget = (Vector2)target.transform.position - body.position;
            bool sees = actor.Sees(target.transform, noticeRadius, false);
            actor.TickChase(deltaTime);
            if (provoked) Engage();
            provoked = false;
            if (!IsAware) actor.Mend(deltaTime);
            if (State == PursuitState.Returning)
            {
                if (sees && actor.ShouldTurnBack(leashRadius, toTarget.magnitude, noticeRadius))
                    Engage();
                else
                {
                    Vector2 toHome = actor.Home - body.position;
                    if (toHome.magnitude <= 0.15f || actor.SettleIfStuck(deltaTime)) { body.linearVelocity = Vector2.zero; SetState(RestState); }
                    else Move(toHome);
                    return;
                }
            }
            if (IsAware && actor.ShouldBreakOff(leashRadius, loseSightTime, toTarget.magnitude, noticeRadius))
            {
                IsAware = false;
                State = PursuitState.Returning;
                return;
            }
            if (!IsAware)
            {
                if (watchDuration > 0f)
                {
                    bool visible = sees && toTarget.magnitude <= noticeRadius;
                    suspicion = Mathf.Clamp01(suspicion + deltaTime * (visible ? 1f / watchDuration : -1f / Mathf.Max(.05f, forgetDuration)));
                    if (suspicion > 0f)
                    {
                        State = PursuitState.Watching;
                        body.linearVelocity = Vector2.zero;
                        if (visible && toTarget.sqrMagnitude > .001f) FacingDirection = toTarget.normalized;
                        if (suspicion < 1f) return;
                        Engage();
                    }
                    else if (State == PursuitState.Watching) SetState(PursuitState.Idle);
                }
                if (!IsAware)
                {
                    if (!sees || toTarget.magnitude > noticeRadius)
                    {
                        // Idle away from home (e.g. after a stagger): head back.
                        if (actor.DistanceFromHome > 0.15f) State = PursuitState.Returning;
                        else SetState(RestState);
                        return;
                    }
                    Engage();
                }
            }
            float distance = toTarget.magnitude;
            if (throwLaunched && TrySidestep(distance, toTarget, sees)) return;
            bool close = closeAttack != null && distance <= CloseSettings.reach * closeRangeFraction;
            bool ready = cooldown <= 0f;
            if (ready && farAttack != null && farCooldown <= 0f && distance >= farAttackRange && sees)
            {
                FacingDirection = toTarget.normalized;
                farCooldown = farAttackInterval;
                if (BeginSequenceAttack(farAttack.settings, FacingDirection, false)) State = PursuitState.Windup;
            }
            else if (ready && (close || distance <= attackDistance))
            {
                FacingDirection = toTarget.sqrMagnitude > 0.001f ? toTarget.normalized : FacingDirection;
                if (BeginSequenceAttack(Against(close ? CloseSettings : Settings, committed), FacingDirection, close)) State = PursuitState.Windup;
            }
            else if (!ready && holdDistance > 0f && !committed) Hold(distance, toTarget);
            else
            {
                State = PursuitState.Pursuing;
                Move(toTarget);
            }
        }

        // Sees a committed player only after a beat. This runs down its own cooldown and shortens attacks it
        // hasn't started; a recovery already under way is untouched, so openings stay promises.
        private bool ReadPlayer(float deltaTime, out bool throwLaunched)
        {
            read.Bind(target);
            var weapon = read.Weapon;
            throwLaunched = read.ThrowLaunched();
            bool reads = exposedCooldownRate > 1f || exposedWindupScale < 1f;
            bool seen = reads && IsAware && weapon != null && read.Exposed && actor.Sees(target.transform, noticeRadius, false);
            exposedFor = seen ? exposedFor + deltaTime : 0f;
            return seen && exposedFor >= reactionDelay;
        }

        // The attack as started against this player. The lock keeps its distance from the blow.
        private EnemyAttackSpec Against(EnemyAttackSpec settings, bool committed)
        {
            if (!committed || exposedWindupScale >= 1f) return settings;
            float lockLead = settings.windup - settings.trackingTime;
            settings.windup *= exposedWindupScale;
            settings.trackingTime = Mathf.Max(0f, settings.windup - lockLead);
            return settings;
        }

        // An axe thrown straight at it: step off the line, to the side it is already on. Only from a free
        // moment, never out of an attack or its recovery.
        private bool TrySidestep(float distance, Vector2 toTarget, bool sees)
        {
            if (sidestepChance <= 0f || !IsAware || !sees || sidestepWait > 0f ||
                !read.ThrowAimedAt(distance, toTarget, throwThreatAngle, out Vector2 stepAside) || Random.value >= sidestepChance) return false;
            if (!action.Begin(new EvadeAction(body, stepAside, sidestepDistance, sidestepDuration))) return false;
            sidestepWait = sidestepCooldown;
            melee = null;
            State = PursuitState.Sidestepping;
            return true;
        }

        private bool BeginSequenceAttack(EnemyAttackSpec settings, Vector2 direction, bool isClose)
        {
            if (!TryBeginAttack(settings, target, direction)) return false;
            inSequence = true; IsCloseAttack = isClose; followUpChecked = isClose;
            return true;
        }

        private bool CanFollowUp(out Vector2 toward)
        {
            toward = FacingDirection;
            if (target == null || !target.IsAlive) return false;
            Vector2 toTarget = (Vector2)target.transform.position - body.position;
            if (toTarget.magnitude > CloseSettings.reach || !HasLineOfSight(target.transform.position)) return false;
            if (toTarget.sqrMagnitude > .001f) toward = toTarget.normalized;
            return true;
        }

        // A finished, interrupted or abandoned sequence waits out its cooldown.
        private void EndSequence()
        {
            if (!inSequence) return;
            inSequence = false; IsFollowUp = false;
            cooldown = attackCooldown + (cooldownJitter > 0f ? Random.Range(0f, cooldownJitter) : 0f);
        }

        // Between sequences: keep a useful distance and face the player.
        private void Hold(float distance, Vector2 toTarget)
        {
            State = PursuitState.Holding;
            if (toTarget.sqrMagnitude > .001f) FacingDirection = toTarget.normalized;
            float gap = distance - holdDistance;
            body.linearVelocity = gap > .3f ? FacingDirection * Walk : gap < -.3f ? -FacingDirection * Walk * .6f : Vector2.zero;
        }

        private void Engage()
        {
            suspicion = 0f;
            if (State == PursuitState.Returning || State == PursuitState.Watching) State = PursuitState.Idle;
            actor.MarkSeen();
            actor.ClearWalkHome();
            if (IsAware) return;
            IsAware = true;
            PlayerDetected?.Invoke();
        }

        private void Move(Vector2 direction)
        {
            FacingDirection = direction.normalized;
            body.linearVelocity = FacingDirection * Walk;
        }

        // moveSpeed is what it actually covers: the body's damping takes 1/(1 + step × damping) of each physics step's
        // velocity, which held a 4.8 scavenger to about 4.1 (found 15 Nov; user: "make them move at their stated speeds").
        private float step = .02f;
        private float Walk => moveSpeed * (1f + step * body.linearDamping);

        private bool HasLineOfSight(Vector2 point) => actor.CanSee(point, target != null ? target.transform : null, false);

        private void OnHit(CombatHit hit)
        {
            if (health.IsAlive && hit.StaggerDuration > 0f)
            {
                // A break never shortens a promised opening: whatever recovery was left still stands.
                float owed = melee != null && action.IsRunning ? melee.RecoveryLeft - hit.StaggerDuration : 0f;
                // Keep the impulse already applied by HitReaction; the stagger itself runs first.
                State = PursuitState.Recovering;
                remaining = Mathf.Max(hitRecovery, owed);
                stateDuration = remaining;
                action.Cancel(false);
                knockedBack = true;
            }
        }

        // Any hit, staggering or not, makes it take the player up again, even from past its leash, so it
        // can't be lured to the edge and struck in the back on its way home.
        private void OnProvoked(CombatHit hit)
        {
            if (!health.IsAlive) return;
            actor.Provoke();
            if (HasWatchingStage) Engage();
            else provoked = true;
        }

        private void OnDefeated()
        {
            IsAware = false;
            EndSequence();
            // Carry the killing blow's knockback into a short corpse slide. The collider switches off
            // at once so throws and the player pass through, so the slide stops at walls by casting.
            actor.BeginDefeat();
            SetState(PursuitState.Defeated);
        }

        private void SlideCorpse(float dt) => actor.SlideCorpse(dt);

        // A recorded defeat is restored while the scene loads, with the other saved world state, so the fallen body's
        // collider is already off when Continue checks the resume spot (a spot at the Watcher's seat was rejected
        // while this waited for the first physics tick after the fade, 18 Nov). The defeat itself is saved by the
        // EncounterUnlock; there is nothing to capture here.
        public void CaptureProgress(ProgressState state) { }

        public void RestoreProgress(ProgressState state)
        {
            if (actor == null || recordChecked || defeatRecord == null || !defeatRecord.IsUnlocked(state)) return;
            recordChecked = true;
            StayFallen();
        }

        public object CaptureVisitState() => actor.CaptureVisitState();

        public void RestoreVisitState(object state)
        {
            if (!(state is EnemyVisitState snapshot)) return;
            ResetOnRest();
            actor.RestoreVisitHealth(snapshot);
            if (health.IsAlive) return;
            OnDefeated();
        }

        public void ResetOnRest()
        {
            if (actor == null) return; // Never woken, like a nest hidden until the basin drains: it starts fresh when shown.
            IsAware = provoked = false;
            EndSequence();
            cooldown = farCooldown = exposedFor = sidestepWait = 0f;
            ResetVersion++;
            actor.Reset();
            SetState(RestState);
            recordChecked = false;
            if (defeatRecord != null && GameSession.Instance != null && defeatRecord.IsUnlocked(GameSession.Instance.Progress))
            {
                recordChecked = true;
                StayFallen();
            }
        }

        // A recorded guardian stays where it fell as a ruin: no rest or reload raises it again.
        private void StayFallen()
        {
            ResetVersion++; // Presentation resets into the fallen pose instead of playing the fall again.
            health.RestoreVisitHealth(0);
            OnDefeated();
        }

        private void SetState(PursuitState state, float duration = 0f)
        {
            State = state;
            suspicion = 0f;
            if (state == PursuitState.Dormant) FacingDirection = Vector2.down; // it sits facing its approach
            remaining = duration;
            stateDuration = duration;
            action.Cancel();
            knockedBack = false;
            body.linearVelocity = Vector2.zero;
        }
    }
}
