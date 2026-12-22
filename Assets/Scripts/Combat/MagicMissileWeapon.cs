using System.Collections.Generic;
using UnityEngine;

namespace SwarmRogue
{
    /// <summary>
    /// Magic Missile (SRD 5.1): darts that always hit, 1d4+1 force damage each.
    /// Casts automatically at the nearest enemies it can see. Starting numbers come from the
    /// "Magic Missile" SpellData asset; level-up upgrades change the copies below.
    /// </summary>
    public class MagicMissileWeapon : MonoBehaviour
    {
        public const string SpellName = "Magic Missile";

        public SpellData Spell;
        public float Cooldown = 1.1f;
        public int Darts = 1;
        public float DamageBonus = 0f;
        public float MissileSpeed = 16f;
        public float Range = 20f;

        void Awake()
        {
            if (Spell == null) Spell = MonsterDatabase.Get().FindSpell(SpellName);
            if (Spell == null) return; // keep the defaults above
            Cooldown = Spell.Cooldown;
            Darts = Mathf.Max(1, Spell.ProjectileCount);
            MissileSpeed = Spell.ProjectileSpeed;
            Range = Spell.Range;
        }

        float timer = 0.5f;
        readonly List<(float d2, Enemy e)> candidates = new List<(float, Enemy)>();

        void Update()
        {
            timer -= Time.deltaTime;
            if (timer > 0f) return;

            var targets = NearestEnemies(Darts);
            if (targets.Count == 0) { timer = 0.1f; return; } // nobody in sight: look again soon
            timer = Cooldown;

            var origin = transform.position + Vector3.up * 0.6f;
            for (int i = 0; i < Darts; i++)
            {
                var target = targets[i % targets.Count];
                // Fan the darts out sideways, then they curve in on their targets.
                float spread = Darts == 1 ? 0f : Mathf.Lerp(-60f, 60f, i / (float)(Darts - 1));
                var toTarget = target.transform.position - origin;
                toTarget.y = 0f;
                var dir = Quaternion.Euler(0f, spread, 0f) * toTarget.normalized + Vector3.up * 0.4f;
                MagicMissile.Spawn(origin, dir.normalized, target, MissileSpeed, RollDamage());
            }
        }

        static readonly Dice DefaultDamage = new Dice(1, 4, 1); // 1d4 + 1

        float RollDamage() => (Spell != null ? Spell.Damage : DefaultDamage).Roll() + DamageBonus;

        List<Enemy> NearestEnemies(int count)
        {
            candidates.Clear();
            var p = transform.position;
            float r2 = Range * Range;
            foreach (var e in Enemy.All)
            {
                var o = e.transform.position - p;
                float d2 = o.x * o.x + o.z * o.z;
                if (d2 <= r2) candidates.Add((d2, e));
            }
            candidates.Sort((a, b) => a.d2.CompareTo(b.d2));
            var result = new List<Enemy>(count);
            for (int i = 0; i < candidates.Count && result.Count < count; i++)
                if (RoomShape.LineOfSight(p, candidates[i].e.transform.position)) result.Add(candidates[i].e);
            return result;
        }
    }
}
