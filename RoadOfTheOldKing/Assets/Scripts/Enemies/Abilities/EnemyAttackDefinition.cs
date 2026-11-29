using System;
using UnityEngine;

namespace RoadOfTheOldKing.Enemies
{
    [Serializable]
    public struct EnemyAttackSpec
    {
        public float windup, active, recovery, reach, arc, knockback, stagger;
        public int damage;
        public float chargeSpeed, trackingTime;
        [Tooltip("Hyper-armour once the direction locks, through the active window: hits still damage but cannot interrupt the committed blow.")]
        public bool armoredWhenLocked;
        [Tooltip("Hyper-armour for the active window only (a charge); the windup stays interruptible.")]
        public bool armoredWhileActive;
        [Tooltip("Charges only: recovery after running head-on into a visible wall or rock. Zero keeps the normal recovery.")]
        public float wallStunRecovery;
        [Tooltip("Camera kick (world units) when the blow lands, e.g. a ground slam. Zero: none.")]
        public float impactShake;
        [Tooltip("Drags a player it can see toward it through the windup, at this speed in units per second. Zero: none.")]
        public float drawSpeed;
        [Tooltip("An area blow that also hurts other enemies it catches (user, 28 Nov: the boar's charge and the Watcher's slam). They take the hit and the push but never turn on each other.")]
        public bool hitsEnemies;
    }

    // Immutable authoring data in play. The runner takes a value copy at commitment.
    [CreateAssetMenu(menuName = "Road of the Old King/Enemy Attack")]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "RoadOfTheOldKing.Combat", null, "EnemyAttackDefinition")]
    public sealed class EnemyAttackDefinition : ScriptableObject
    {
        public EnemyAttackSpec settings = new EnemyAttackSpec
        {
            windup = .7f, active = .12f, recovery = .95f,
            reach = 1.65f, arc = 85, damage = 18, knockback = 2.4f, stagger = .18f
        };
    }
}
