using UnityEngine;

namespace RoadOfTheOldKing.Enemies
{
    // The attack warning, drawn on the ground (see EnemyAttackGround.shader), each shape following the attack until it locks.
    // In chalk: a lane with arrows for a charge, a wedge for a swing (user, 3 Nov, chalk chosen; Ghost Steps removed 28 Nov).
    // A heavy enemy draws its own ring or wedge, with cracks.
    // It reads the brain and drives nothing.
    [DisallowMultipleComponent]
    public sealed class EnemyAttackGround : MonoBehaviour
    {
        // On the ground, over every painted detail, under props and bodies.
        private const string GroundLayer = "Ground";
        private const int GroundOrder = 90;
        // How far out the streaks of a draw run; the pull itself reaches anything it can see.
        private const float DrawStreakReach = 18f;
        private static readonly Color Pastel = new Color32(236, 222, 190, 255), PastelHit = new Color32(216, 134, 138, 255),
            PastelFlash = new Color32(250, 243, 228, 255), PastelCut = new Color32(112, 94, 104, 255);
        private static readonly int CenterId = Shader.PropertyToID("_Center"), RadiusId = Shader.PropertyToID("_Radius"),
            WindupId = Shader.PropertyToID("_Windup"), ImpactId = Shader.PropertyToID("_Impact"), DrawId = Shader.PropertyToID("_Draw"),
            ArcId = Shader.PropertyToID("_Arc"), FacingId = Shader.PropertyToID("_Facing"), LockedId = Shader.PropertyToID("_Locked"),
            LaneId = Shader.PropertyToID("_Lane"), DirectionId = Shader.PropertyToID("_Direction"), SweepId = Shader.PropertyToID("_Sweep"),
            HeavyId = Shader.PropertyToID("_Heavy"), WarnId = Shader.PropertyToID("_Warn"),
            HotId = Shader.PropertyToID("_Hot"), FlashId = Shader.PropertyToID("_Flash"), CrackId = Shader.PropertyToID("_Crack");

        [SerializeField] private Shader shader;
        [Tooltip("How long the marked ground glows and fades after the blow lands. A lane waits for the charge to finish first.")]
        [SerializeField, Min(.1f)] private float afterglow = .6f;
        [Tooltip("The full drawing for a boss: a thick rim, sun wheel notches and cracks.")]
        [SerializeField] private bool heavy;

        private IEnemyAttackShape enemy;
        private Transform quad;
        private MeshRenderer view;
        private Material material;
        private float sinceImpact = -1f, strikeSeconds, fadeSeconds;

        private void Awake()
        {
            enemy = GetComponent<IEnemyAttackShape>();
            if (shader == null || enemy == null) { enabled = false; return; }
            material = new Material(shader);
            material.SetFloat(HeavyId, heavy ? 1f : 0f);
            if (!heavy)
            {
                material.SetColor(WarnId, Pastel);
                material.SetColor(HotId, PastelHit);
                material.SetColor(FlashId, PastelFlash);
                material.SetColor(CrackId, PastelCut);
            }
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "Attack ground";
            Destroy(go.GetComponent<Collider>());
            quad = go.transform;
            // Not parented: the ground stays marked while the body moves on.
            view = go.GetComponent<MeshRenderer>();
            view.sharedMaterial = material;
            view.sortingLayerName = GroundLayer;
            view.sortingOrder = GroundOrder;
            view.enabled = false;
        }

        private void OnDisable()
        {
            sinceImpact = -1f;
            if (view != null) view.enabled = false;
        }

        private void OnDestroy()
        {
            if (quad != null) Destroy(quad.gameObject);
            if (material != null) Destroy(material);
        }

        private void LateUpdate()
        {
            bool windup = enemy.IsWindingUp;
            if (windup)
            {
                sinceImpact = -1f;
                Place(enemy.AttackOrigin);
            }
            else if (enemy.IsStriking && sinceImpact < 0f)
            {
                sinceImpact = 0f;
                strikeSeconds = Mathf.Max(.01f, enemy.StrikeSeconds);
                fadeSeconds = enemy.DrawnLaneLength > 0f ? strikeSeconds + afterglow : afterglow;
                Place(enemy.AttackOrigin);
            }
            else if (sinceImpact >= 0f)
            {
                sinceImpact += Time.deltaTime;
                if (sinceImpact >= fadeSeconds) sinceImpact = -1f;
            }
            bool showing = windup || sinceImpact >= 0f;
            view.enabled = showing;
            if (!showing) return;
            float windupProgress = windup ? enemy.WindupProgress : 1f;
            float sweep = sinceImpact >= 0f ? Mathf.Clamp01(sinceImpact / strikeSeconds) : 0f;
            material.SetFloat(DrawId, enemy.IsDrawing ? DrawStreakReach : 0f);
            material.SetFloat(LockedId, enemy.IsAttackLocked ? 1f : 0f);
            material.SetFloat(WindupId, windupProgress);
            // Slightly past zero the moment it lands, since zero means not yet.
            material.SetFloat(ImpactId, sinceImpact >= 0f ? Mathf.Max(.001f, sinceImpact / fadeSeconds) : 0f);
            material.SetFloat(SweepId, sweep);
        }

        private void Place(Vector2 origin)
        {
            Vector2 direction = enemy.AttackDirection;
            float laneLength = enemy.DrawnLaneLength;
            material.SetVector(CenterId, origin);
            material.SetVector(DirectionId, direction);
            material.SetFloat(LaneId, laneLength);
            if (laneLength > 0f)
            {
                float width = enemy.DrawnLaneWidth, laneSize = laneLength + width + .25f;
                quad.position = origin + direction * (laneLength * .5f);
                quad.localScale = new Vector3(laneSize, laneSize, 1f);
                material.SetFloat(RadiusId, width * .5f);
                return;
            }
            float size = (enemy.IsDrawing ? DrawStreakReach : enemy.AttackReach) * 2f + .25f;
            quad.position = origin;
            quad.localScale = new Vector3(size, size, 1f);
            material.SetFloat(RadiusId, enemy.AttackReach);
            // In turns of a circle: half the arc either side of the facing, and where the facing points.
            material.SetFloat(ArcId, Mathf.Min(enemy.AttackArc, 360f) / 720f);
            material.SetFloat(FacingId, Mathf.Atan2(direction.y, direction.x) / (Mathf.PI * 2f) + .5f);
        }

    }
}
