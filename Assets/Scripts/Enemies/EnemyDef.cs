using UnityEngine;

namespace SwarmRogue
{
    /// <summary>
    /// Monster stats. HP and damage follow the SRD 5.1 stat blocks (CC-BY-4.0).
    /// Phase 2 moves these into ScriptableObject data files.
    /// </summary>
    public class EnemyDef
    {
        public string Name;
        public float Hp;          // SRD average HP
        public float Damage;      // SRD average damage of main attack
        public float Speed;       // world units per second
        public float Radius;      // body radius for crowding and contact
        public float Scale = 1f;
        public Color Color;
        public int Xp;
        public float UnlockTime;  // seconds into the run before it can spawn
        public float SpawnWeight = 1f;

        // Goblin: HP 7 (2d6), scimitar 1d6+2.
        public static readonly EnemyDef Goblin = new EnemyDef
        { Name = "Goblin", Hp = 7, Damage = 5, Speed = 3.4f, Radius = 0.45f, Scale = 0.8f,
          Color = new Color(0.35f, 0.7f, 0.25f), Xp = 1, UnlockTime = 0f, SpawnWeight = 6f };

        // Skeleton: HP 13 (2d8+4), shortsword 1d6+2.
        public static readonly EnemyDef Skeleton = new EnemyDef
        { Name = "Skeleton", Hp = 13, Damage = 5, Speed = 3.0f, Radius = 0.45f, Scale = 1f,
          Color = new Color(0.9f, 0.88f, 0.8f), Xp = 2, UnlockTime = 60f, SpawnWeight = 3f };

        // Zombie: HP 22 (3d8+9), slam 1d6+1. Slow but tough.
        public static readonly EnemyDef Zombie = new EnemyDef
        { Name = "Zombie", Hp = 22, Damage = 4, Speed = 1.8f, Radius = 0.55f, Scale = 1.15f,
          Color = new Color(0.45f, 0.55f, 0.45f), Xp = 3, UnlockTime = 120f, SpawnWeight = 2f };

        // Orc: HP 15 (2d8+6), greataxe 1d12+3. Hits hard.
        public static readonly EnemyDef Orc = new EnemyDef
        { Name = "Orc", Hp = 15, Damage = 9, Speed = 3.2f, Radius = 0.55f, Scale = 1.25f,
          Color = new Color(0.55f, 0.35f, 0.25f), Xp = 4, UnlockTime = 240f, SpawnWeight = 1.5f };

        public static readonly EnemyDef[] All = { Goblin, Skeleton, Zombie, Orc };
    }
}
