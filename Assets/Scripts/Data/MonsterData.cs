using System;
using UnityEngine;

namespace SwarmRogue
{
    /// <summary>
    /// One monster type: its SRD 5.1 stat block plus the numbers that control how it plays.
    /// HP and contact damage come from the dice. To add a monster, duplicate an asset in
    /// Assets/Data/Monsters, edit it, and add it to Assets/Resources/MonsterDatabase.
    /// </summary>
    [CreateAssetMenu(fileName = "NewMonster", menuName = "Rogue Swarm/Monster", order = 0)]
    public class MonsterData : ScriptableObject
    {
        public string DisplayName = "Monster";

        [Header("SRD 5.1 stat block")]
        [Tooltip("Challenge rating as written in the SRD, e.g. 1/4, 1/2, 2.")]
        public string ChallengeRating = "1/4";
        public int ArmorClass = 12;
        [Tooltip("Hit dice, e.g. 2d6 or 2d8+4. Max HP is the average, like the SRD lists it.")]
        public string HitDice = "2d6";
        public int SpeedFeet = 30;
        public string AttackName = "Claw";
        [Tooltip("Damage of the main attack, e.g. 1d6+2. Contact damage is its average.")]
        public string AttackDamage = "1d6";

        [Header("Gameplay")]
        [Tooltip("World units per second. The player walks at 6.")]
        public float MoveSpeed = 3f;
        [Tooltip("Body radius for crowding and contact.")]
        public float Radius = 0.45f;
        public float Scale = 1f;
        public Color Color = Color.gray;
        [Tooltip("XP dropped on death. 3 or more drops a big gold gem.")]
        public int Xp = 1;
        [Tooltip("Seconds into a run before this monster can spawn.")]
        public float UnlockTime = 0f;
        [Tooltip("How common it is compared with the other unlocked monsters.")]
        public float SpawnWeight = 1f;
        [Tooltip("Bosses never spawn at random; they arrive on the boss timer.")]
        public bool IsBoss = false;

        [NonSerialized] DiceCache hpCache;
        [NonSerialized] DiceCache damageCache;

        public Dice HpDice => (hpCache ??= new DiceCache()).Get(HitDice);
        public Dice DamageDice => (damageCache ??= new DiceCache()).Get(AttackDamage);

        /// <summary>Max HP: the dice average rounded down, as in the SRD (2d8+4 = 13).</summary>
        public float Hp => Mathf.Max(1f, Mathf.Floor(HpDice.Average));

        /// <summary>How tall it stands, in units. The player has to jump about this high to clear it.</summary>
        public float Height => Scale * 2f;

        /// <summary>Contact damage per hit: the attack's average (1d6+2 = 5.5).</summary>
        public float Damage => Mathf.Max(0f, DamageDice.Average);
    }
}
