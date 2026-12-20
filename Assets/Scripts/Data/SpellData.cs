using System;
using UnityEngine;

namespace SwarmRogue
{
    /// <summary>An auto-cast spell. Level-up upgrades change the copy on the player, never this asset.</summary>
    [CreateAssetMenu(fileName = "NewSpell", menuName = "Rogue Swarm/Spell", order = 1)]
    public class SpellData : ScriptableObject
    {
        public string DisplayName = "Spell";
        [Tooltip("Spell level in the SRD (0 = cantrip).")]
        public int Level = 1;
        [Tooltip("Damage per projectile, e.g. 1d4+1.")]
        public string DamageDice = "1d4+1";
        [Tooltip("Seconds between casts.")]
        public float Cooldown = 1.1f;
        [Tooltip("Projectiles per cast at the start of a run.")]
        public int ProjectileCount = 1;
        [Tooltip("Only targets enemies within this many units.")]
        public float Range = 20f;
        [Tooltip("Projectile speed in units per second.")]
        public float ProjectileSpeed = 16f;

        [NonSerialized] DiceCache cache;
        public Dice Damage => (cache ??= new DiceCache()).Get(DamageDice);
    }
}
