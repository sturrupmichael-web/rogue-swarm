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
        public float HordeInterval = 90f;

        [Header("Spawn pacing")]
        [Tooltip("Spawns per second at the start of a run.")]
        public float StartRate = 0.6f;
        [Tooltip("Extra spawns per second added each minute.")]
        public float RatePerMinute = 1.0f;
        [Tooltip("Spawn rate never goes above this.")]
        public float MaxRate = 6f;
        [Tooltip("Max enemies alive at the start; grows by AliveCapPerMinute.")]
        public int StartAliveCap = 25;
        public int AliveCapPerMinute = 60;

        [Header("Hordes")]
        public int HordeBaseCount = 20;
        public int HordeCountPerMinute = 10;

        Transform root;
        float spawnBudget;
        float nextHorde;

        // Spatial hash for crowd separation.
        const float CellSize = 1.5f;
        readonly Dictionary<long, int> cellHead = new Dictionary<long, int>();
        int[] next = new int[256];
        Vector3[] pos = new Vector3[256];

        void Awake()
        {
            root = new GameObject("Enemies").transform;
            nextHorde = HordeInterval;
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
            // Gentle start, ramps up slowly, capped.
            float minutes = t / 60f;
            float rate = Mathf.Min(StartRate + RatePerMinute * minutes, MaxRate);
            int aliveCap = Mathf.Min(MaxEnemies, StartAliveCap + (int)(AliveCapPerMinute * minutes));
            spawnBudget += rate * dt;
            while (spawnBudget >= 1f)
            {
                spawnBudget -= 1f;
                if (Enemy.All.Count >= aliveCap) { spawnBudget = 0f; break; }
                Enemy.Spawn(PickDef(t), RandomRingPoint(gm.Player.transform.position), root);
            }

            if (t >= nextHorde)
            {
                nextHorde += HordeInterval;
                SpawnHorde(gm.Player.transform.position, HordeBaseCount + (int)minutes * HordeCountPerMinute);
            }
        }

        /// <summary>A full circle of goblins closing in at once.</summary>
        void SpawnHorde(Vector3 center, int count)
        {
            for (int i = 0; i < count && Enemy.All.Count < MaxEnemies; i++)
            {
                float a = i * Mathf.PI * 2f / count;
                var p = center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * SpawnRadiusMin;
                Enemy.Spawn(EnemyDef.Goblin, p, root);
            }
        }

        EnemyDef PickDef(float t)
        {
            float total = 0f;
            foreach (var d in EnemyDef.All) if (t >= d.UnlockTime) total += d.SpawnWeight;
            float r = Random.value * total;
            foreach (var d in EnemyDef.All)
            {
                if (t < d.UnlockTime) continue;
                r -= d.SpawnWeight;
                if (r <= 0f) return d;
            }
            return EnemyDef.Goblin;
        }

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
                if (d > 0.001f) p += to / d * e.Def.Speed * dt;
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
