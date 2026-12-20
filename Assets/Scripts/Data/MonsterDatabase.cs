using System.Collections.Generic;
using UnityEngine;

namespace SwarmRogue
{
    /// <summary>
    /// Lists every monster and spell the game uses. Lives at Assets/Resources/MonsterDatabase.asset.
    /// If it's missing or empty, the game falls back to the built-in SRD catalog so it never breaks.
    /// </summary>
    [CreateAssetMenu(fileName = "MonsterDatabase", menuName = "Rogue Swarm/Monster Database", order = 2)]
    public class MonsterDatabase : ScriptableObject
    {
        public const string ResourcePath = "MonsterDatabase";

        public List<MonsterData> Monsters = new List<MonsterData>();
        public List<SpellData> Spells = new List<SpellData>();
        [Tooltip("The monster used for the ring-shaped hordes. Empty = the first non-boss that unlocks at 0:00.")]
        public MonsterData HordeMonster;

        static MonsterDatabase loaded;
        static MonsterDatabase fallback;

        /// <summary>The database asset, or the built-in catalog if the asset is missing.</summary>
        public static MonsterDatabase Get()
        {
            if (loaded == null)
            {
                loaded = Resources.Load<MonsterDatabase>(ResourcePath);
                if (loaded != null) loaded.Monsters.RemoveAll(m => m == null);
            }
            if (loaded != null && loaded.Monsters.Count > 0) return loaded;

            if (fallback == null)
            {
                Debug.LogWarning("Rogue Swarm: no MonsterDatabase in Assets/Resources. Using the built-in SRD monsters. " +
                                 "Run the menu Rogue Swarm > Generate SRD Assets to create editable data files.");
                fallback = SrdCatalog.BuildRuntimeDatabase();
            }
            return fallback;
        }

        public SpellData FindSpell(string displayName)
        {
            foreach (var s in Spells) if (s != null && s.DisplayName == displayName) return s;
            return null;
        }

        public MonsterData GetHordeMonster()
        {
            if (HordeMonster != null) return HordeMonster;
            foreach (var m in Monsters) if (m != null && !m.IsBoss && m.UnlockTime <= 0f) return m;
            foreach (var m in Monsters) if (m != null && !m.IsBoss) return m;
            return Monsters.Count > 0 ? Monsters[0] : null;
        }
    }
}
