using System.Collections.Generic;
using UnityEngine;

namespace SwarmRogue
{
    /// <summary>
    /// Spawns waves around the player, and moves the whole swarm each frame:
    /// chase the player, push apart from neighbors (spatial hash), deal contact damage.
    /// </summary>
    public class EnemySpawner : MonoBehaviour
    {
        public int MaxEnemies = 800;
        public float SpawnRadiusMin = 22f;
        public float SpawnRadiusMax = 28f;
        public float StartRate = 0.3f;     // spawns per second at 0:00
        public float RampSeconds = 120f;   // +1 spawn/sec every this many seconds
        public float HordeInterval = 120f;
        public float BossInterval = SrdCatalog.BossInterval;

        Transform root;
        float spawnBudget;
        float nextHorde;
        float nextBoss;

        // Spatial hash for crowd separation.
        const float CellSize = 1.5f;
        readonly Dictionary<long, int> cellHead = new Dictionary<long, int>();
        int[] next = new int[256];
        Vector3[] pos = new Vector3[256];

        void Awake()
        {
            root = new GameObject("Enemies").transform;
            root.SetParent(GameManager.RunRoot, false);
            nextHorde = HordeInterval;
            nextBoss = BossInterval;
        }

        void Update()
        {
            var gm = GameManager.I;
            if (gm == null || gm.Player == null || gm.IsGameOver) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            SpawnTick(gm, dt);
            MoveSwarm(gm.Player, dt);
        }

        void SpawnTick(GameManager gm, float dt)
        {
            float t = gm.RunTime;
            // Starts at ~0.3 spawns/sec and adds ~1/sec every two minutes
            // (1:00 = 0.8/s, 3:00 = 1.8/s, 5:00 = 2.8/s).
            float rate = StartRate + t / RampSeconds;
            // How many can be alive at once also grows: 20 at the start, ~65 at 1:00, ~245 at 5:00.
            int aliveCap = Mathf.Min(MaxEnemies, 20 + (int)(t * 0.75f));
            spawnBudget += rate * dt;
            while (spawnBudget >= 1f)
            {
                spawnBudget -= 1f;
                if (Enemy.All.Count >= aliveCap) { spawnBudget = 0f; break; }
                var def = PickDef(t);
                if (def == null) break;
                Enemy.Spawn(def, RandomRingPoint(gm.Player.transform.position), root);
            }

            if (t >= nextBoss)
            {
                nextBoss += BossInterval;
                SpawnBosses(gm.Player.transform.position, 1 + (int)(t / 600f));
            }

            if (t >= nextHorde)
            {
                nextHorde += HordeInterval;
                SpawnHorde(gm.Player.transform.position, 10 + (int)(t / 60f) * 4);
            }
        }

        /// <summary>A full circle of the horde monster (Goblins by default) closing in at once.</summary>
        void SpawnHorde(Vector3 center, int count)
        {
            var horde = MonsterDatabase.Get().GetHordeMonster();
            if (horde == null) return;
            for (int i = 0; i < count && Enemy.All.Count < MaxEnemies; i++)
            {
                float a = i * Mathf.PI * 2f / count;
                var p = center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * SpawnRadiusMin;
                Enemy.Spawn(horde, p, root);
            }
        }

        /// <summary>A boss (Ogre) walks in from the edge of the ring, ignoring the alive cap.</summary>
        void SpawnBosses(Vector3 center, int count)
        {
            foreach (var m in MonsterDatabase.Get().Monsters)
            {
                if (m == null || !m.IsBoss) continue;
                for (int i = 0; i < count; i++)
                    Enemy.Spawn(m, RandomRingPoint(center), root);
            }
        }

        /// <summary>Weighted random pick among the unlocked, non-boss monsters.</summary>
        MonsterData PickDef(float t)
        {
            var monsters = MonsterDatabase.Get().Monsters;
            float total = 0f;
            foreach (var d in monsters) if (Spawnable(d, t)) total += d.SpawnWeight;
            if (total <= 0f) return MonsterDatabase.Get().GetHordeMonster();
            float r = Random.value * total;
            foreach (var d in monsters)
            {
                if (!Spawnable(d, t)) continue;
                r -= d.SpawnWeight;
                if (r <= 0f) return d;
            }
            return MonsterDatabase.Get().GetHordeMonster();
        }

        static bool Spawnable(MonsterData d, float t) => d != null && !d.IsBoss && t >= d.UnlockTime && d.SpawnWeight > 0f;

        Vector3 RandomRingPoint(Vector3 center)
        {
            float a = Random.value * Mathf.PI * 2f;
            float r = Random.Range(SpawnRadiusMin, SpawnRadiusMax);
            return center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
        }

        static long Key(int cx, int cz) => ((long)cx << 32) ^ (uint)cz;

        void MoveSwarm(PlayerController player, float dt)
        {
            var all = Enemy.All;
            int n = all.Count;
            if (n == 0) return;
            if (pos.Length < n)
            {
                pos = new Vector3[n * 2];
                next = new int[n * 2];
            }

            Vector3 pp = player.transform.position;

            // 1. Chase the player.
            for (int i = 0; i < n; i++)
            {
                var e = all[i];
                var p = e.transform.position;
                var to = new Vector3(pp.x - p.x, 0f, pp.z - p.z);
                float d = to.magnitude;
                if (d > 0.001f) p += to / d * e.Def.MoveSpeed * dt;
                pos[i] = p;
            }

            // 2. Build the spatial hash.
            cellHead.Clear();
            for (int i = 0; i < n; i++)
            {
                long k = Key(Mathf.FloorToInt(pos[i].x / CellSize), Mathf.FloorToInt(pos[i].z / CellSize));
                next[i] = cellHead.TryGetValue(k, out int head) ? head : -1;
                cellHead[k] = i;
            }

            // 3. Push apart from neighbors, apply, and check contact damage.
            for (int i = 0; i < n; i++)
            {
                var e = all[i];
                var p = pos[i];
                int cx = Mathf.FloorToInt(p.x / CellSize), cz = Mathf.FloorToInt(p.z / CellSize);
                Vector3 push = Vector3.zero;
                for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    if (!cellHead.TryGetValue(Key(cx + dx, cz + dz), out int j)) continue;
                    while (j != -1)
                    {
                        if (j != i)
                        {
                            float ox = p.x - pos[j].x, oz = p.z - pos[j].z;
                            float d2 = ox * ox + oz * oz;
                            float r = e.Def.Radius + all[j].Def.Radius;
                            if (d2 < r * r && d2 > 1e-6f)
                            {
                                float d = Mathf.Sqrt(d2);
                                float f = (r - d) / d;
                                push.x += ox * f;
                                push.z += oz * f;
                            }
                        }
                        j = next[j];
                    }
                }
                p += push * 0.5f;
                p.y = WorldTerrain.Height(p.x, p.z) + e.Def.Scale; // walk over the hills

                var tr = e.transform;
                var face = new Vector3(pp.x - p.x, 0f, pp.z - p.z);
                tr.position = p;
                if (face.sqrMagnitude > 0.0001f) tr.rotation = Quaternion.LookRotation(face);
                e.TickPunch(dt);

                float reach = e.Def.Radius + player.HitRadius;
                if (face.sqrMagnitude < reach * reach) player.TakeDamage(e.Def.Damage);
            }
        }
    }
}
