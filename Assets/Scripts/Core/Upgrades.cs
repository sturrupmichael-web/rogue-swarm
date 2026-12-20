using System;
using System.Collections.Generic;

namespace SwarmRogue
{
    public class Upgrade
    {
        public string Name;
        public string Description;
        public Action Apply;
    }

    /// <summary>The level-up pool. Phase 2 moves these into data files.</summary>
    public static class Upgrades
    {
        public static List<Upgrade> RollChoices(GameManager gm, int count)
        {
            var p = gm.Player;
            var w = gm.Weapon;
            var pool = new List<Upgrade>
            {
                new Upgrade { Name = "Empowered Evocation", Description = "+1 damage per dart",
                    Apply = () => w.DamageBonus += 1 },
                new Upgrade { Name = "Quickened Spell", Description = "Cast Magic Missile 15% faster",
                    Apply = () => w.Cooldown *= 0.85f },
                new Upgrade { Name = "Fleet of Foot", Description = "+12% move speed",
                    Apply = () => p.MoveSpeed *= 1.12f },
                new Upgrade { Name = "Tough", Description = "+15 max HP and heal 15",
                    Apply = () => { p.MaxHp += 15; p.Heal(15); } },
                new Upgrade { Name = "Mage Hand", Description = "+40% XP pickup range",
                    Apply = () => p.PickupRadius *= 1.4f },
                new Upgrade { Name = "Second Wind", Description = "Heal to full",
                    Apply = () => p.Heal(p.MaxHp) },
            };
            if (w.Darts < 12)
                pool.Add(new Upgrade { Name = "Upcast Magic Missile", Description = "+1 dart per cast",
                    Apply = () => w.Darts += 1 });

            // Shuffle and take the first few.
            var rng = new Random();
            for (int i = pool.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (pool[i], pool[j]) = (pool[j], pool[i]);
            }
            return pool.GetRange(0, Math.Min(count, pool.Count));
        }
    }
}
