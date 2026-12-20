using System.Collections.Generic;
using UnityEngine;

namespace SwarmRogue
{
    /// <summary>
    /// Built-in monster and spell numbers, taken from the System Reference Document 5.1 (CC-BY-4.0).
    /// Used two ways: the editor menu "Rogue Swarm/Generate SRD Assets" writes these into editable
    /// .asset files, and the game falls back to them if the MonsterDatabase asset is missing.
    /// </summary>
    public static class SrdCatalog
    {
        public const float BossInterval = 300f; // an Ogre arrives every 5 minutes

        public struct MonsterEntry
        {
            // SRD 5.1 stat block
            public string Name, Cr, HitDice, AttackName, AttackDamage;
            public int Ac, SpeedFeet;
            // Gameplay tuning
            public float MoveSpeed, Radius, Scale, UnlockTime, SpawnWeight;
            public Color Color;
            public int Xp;
            public bool IsBoss;
        }

        public struct SpellEntry
        {
            public string Name, DamageDice;
            public int Level, ProjectileCount;
            public float Cooldown, Range, ProjectileSpeed;
        }

        static MonsterEntry M(string name, string cr, int ac, string hitDice, int speedFeet, string attack, string damage,
                              float moveSpeed, float radius, float scale, Color color, int xp, float unlockTime, float weight,
                              bool boss = false) =>
            new MonsterEntry
            {
                Name = name, Cr = cr, Ac = ac, HitDice = hitDice, SpeedFeet = speedFeet, AttackName = attack, AttackDamage = damage,
                MoveSpeed = moveSpeed, Radius = radius, Scale = scale, Color = color, Xp = xp, UnlockTime = unlockTime,
                SpawnWeight = weight, IsBoss = boss,
            };

        // A new monster joins about every minute. Stat blocks: SRD 5.1.
        //                 name         CR     AC  HP dice    ft  attack         damage    speed rad   scale color                              XP  unlock weight
        public static readonly MonsterEntry[] Monsters =
        {
            M("Goblin",     "1/4", 15, "2d6",     30, "Scimitar",    "1d6+2",  3.4f, 0.45f, 0.8f,  new Color(0.35f, 0.70f, 0.25f), 1,    0f, 6f),
            M("Kobold",     "1/8", 12, "2d6-2",   30, "Dagger",      "1d4+2",  3.5f, 0.38f, 0.65f, new Color(0.90f, 0.50f, 0.15f), 1,   60f, 5f),
            M("Giant Rat",  "1/8", 12, "2d6",     30, "Bite",        "1d4+2",  3.8f, 0.35f, 0.55f, new Color(0.38f, 0.30f, 0.26f), 1,  120f, 5f),
            M("Wolf",       "1/4", 13, "2d8+2",   40, "Bite",        "2d4+2",  4.4f, 0.50f, 0.85f, new Color(0.55f, 0.60f, 0.70f), 2,  180f, 3f),
            M("Skeleton",   "1/4", 13, "2d8+4",   30, "Shortsword",  "1d6+2",  3.0f, 0.45f, 1.0f,  new Color(0.92f, 0.90f, 0.82f), 2,  240f, 3f),
            M("Zombie",     "1/4",  8, "3d8+9",   20, "Slam",        "1d6+1",  1.8f, 0.55f, 1.15f, new Color(0.45f, 0.62f, 0.58f), 3,  300f, 2.5f),
            M("Orc",        "1/2", 13, "2d8+6",   30, "Greataxe",    "1d12+3", 3.2f, 0.55f, 1.2f,  new Color(0.40f, 0.45f, 0.18f), 4,  360f, 2f),
            M("Hobgoblin",  "1/2", 18, "2d8+2",   30, "Longsword",   "1d8+1",  3.1f, 0.50f, 1.1f,  new Color(0.80f, 0.22f, 0.18f), 4,  420f, 2f),
            M("Gnoll",      "1/2", 15, "5d8",     30, "Spear",       "1d6+2",  3.3f, 0.55f, 1.25f, new Color(0.85f, 0.75f, 0.35f), 4,  480f, 2f),
            M("Bugbear",    "1",   16, "5d8+5",   30, "Morningstar", "2d8+2",  2.9f, 0.60f, 1.35f, new Color(0.50f, 0.30f, 0.58f), 6,  540f, 1.5f),
            M("Ogre",       "2",   11, "7d10+21", 40, "Greatclub",   "2d8+4",  3.0f, 1.00f, 2.2f,  new Color(0.70f, 0.55f, 0.40f), 25, BossInterval, 0f, boss: true),
        };

        public static readonly SpellEntry[] Spells =
        {
            // Magic Missile: 1st level, three darts of 1d4+1 force damage at 1st level.
            // We start with one dart and let level-ups add more, to keep the early game gentle.
            new SpellEntry { Name = "Magic Missile", Level = 1, DamageDice = "1d4+1", Cooldown = 1.1f,
                             ProjectileCount = 1, Range = 20f, ProjectileSpeed = 16f },
        };

        public static void Apply(MonsterEntry e, MonsterData d)
        {
            d.name = e.Name;
            d.DisplayName = e.Name;
            d.ChallengeRating = e.Cr;
            d.ArmorClass = e.Ac;
            d.HitDice = e.HitDice;
            d.SpeedFeet = e.SpeedFeet;
            d.AttackName = e.AttackName;
            d.AttackDamage = e.AttackDamage;
            d.MoveSpeed = e.MoveSpeed;
            d.Radius = e.Radius;
            d.Scale = e.Scale;
            d.Color = e.Color;
            d.Xp = e.Xp;
            d.UnlockTime = e.UnlockTime;
            d.SpawnWeight = e.SpawnWeight;
            d.IsBoss = e.IsBoss;
        }

        public static void Apply(SpellEntry e, SpellData d)
        {
            d.name = e.Name;
            d.DisplayName = e.Name;
            d.Level = e.Level;
            d.DamageDice = e.DamageDice;
            d.Cooldown = e.Cooldown;
            d.ProjectileCount = e.ProjectileCount;
            d.Range = e.Range;
            d.ProjectileSpeed = e.ProjectileSpeed;
        }

        /// <summary>An in-memory database built from the tables above (no files needed).</summary>
        public static MonsterDatabase BuildRuntimeDatabase()
        {
            var db = ScriptableObject.CreateInstance<MonsterDatabase>();
            db.name = "MonsterDatabase (built-in)";
            db.hideFlags = HideFlags.DontSave;
            foreach (var e in Monsters)
            {
                var m = ScriptableObject.CreateInstance<MonsterData>();
                m.hideFlags = HideFlags.DontSave;
                Apply(e, m);
                db.Monsters.Add(m);
            }
            foreach (var e in Spells)
            {
                var s = ScriptableObject.CreateInstance<SpellData>();
                s.hideFlags = HideFlags.DontSave;
                Apply(e, s);
                db.Spells.Add(s);
            }
            db.HordeMonster = db.Monsters[0];
            return db;
        }
    }
}
