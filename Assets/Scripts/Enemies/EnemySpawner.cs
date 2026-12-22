using System.Collections.Generic;
using UnityEngine;

namespace SwarmRogue
{
    public enum RoomPhase { Entering, Sealed, Wave, Surge, Clear }

    /// <summary>
    /// Runs the fight in one room: a short seal, a wave in groups, a surge with everything that is left,
    /// then clear. The room ends when its monster budget is dead, never on a timer.
    /// Also moves the whole swarm each frame: walk to the player around walls, push apart from
    /// neighbors (spatial hash), stay out of walls, deal contact damage.
    /// </summary>
    public class EnemySpawner : MonoBehaviour
    {
        public const float MinPlayerDistance = 10f; // nothing spawns closer to the player than this
        public const float SpawnScatter = 1.2f;     // how far around a spawn point a group appears

        // A monster costs its XP value, and a goblin is worth 1.
        public const int FirstRoomBudget = 30;
        public const int BudgetPerRoom = 6;  // added for every room already entered

        public int RoomBudget;               // set by BeginRoom
        public int MaxAlive = 60;            // more than this never walk around at once; the rest waits
        public float SealSeconds = 2f;       // quiet time before the first group
        public float WaveShare = 0.6f;       // part of the budget that arrives in groups; the rest is the surge
        public int Groups = 3;               // the wave comes in about this many groups
        public int GroupSize = 6;            // but never smaller ones than this
        public float GroupInterval = 5f;     // seconds between groups (sooner if everything is dead)
        public int SurgeWhenAlive = 4;       // the surge starts once the wave is down to this many

        static readonly Color SpawnPointColor = new Color(0.55f, 1f, 0.35f);

        public RoomPhase Phase { get; private set; } = RoomPhase.Entering;

        /// <summary>Enemies still to beat in this room, spawned or not.</summary>
        public int Remaining => Enemy.All.Count + budgetLeft / monsterCost;

        Transform root;
        MonsterData monster;
        int monsterCost;
        int budgetLeft;
        int surgeBudget;
        float timer;
        readonly List<Vector3> usable = new List<Vector3>();
        readonly List<Transform> glows = new List<Transform>();

        const float RefillInterval = 1f;     // when a surge is too big to fit, more arrives this often
        const float LookInterval = 0.2f;     // how often each enemy checks if it can see the player
        const float JumpForgiveness = 0.25f; // feet this far below the top of an enemy still clear it
        const float KnockDecay = 5f;         // how fast knocked enemies stop sliding
        const float MaxPushPerFrame = 0.5f;  // crowd pressure can't shove anyone further than this

        // Spatial hash for crowd separation.
        const float CellSize = 1.5f;
        readonly Dictionary<long, int> cellHead = new Dictionary<long, int>();
        int[] next = new int[256];
        Vector3[] pos = new Vector3[256];

        void Awake()
        {
            root = new GameObject("Enemies").transform;
            root.SetParent(GameManager.RunRoot, false);
            monster = MonsterDatabase.Get().GetHordeMonster();
            monsterCost = Mathf.Max(1, monster.Xp);
        }

        /// <summary>Gets ready for a new room. Nothing spawns until StartFight.</summary>
        public void BeginRoom(Room room, Transform view, DoorOffer offer)
        {
            Phase = RoomPhase.Entering;
            RoomBudget = Mathf.RoundToInt((FirstRoomBudget + BudgetPerRoom * (room.Number - 1)) * offer.Budget);
            budgetLeft = RoomBudget;
            glows.Clear(); // the old ones went away with their room
            if (!offer.IsFight) return;
            foreach (var p in room.SpawnPoints)
            {
                var disc = Prims.MakeGlow(PrimitiveType.Sphere, "SpawnPoint", SpawnPointColor, view);
                disc.transform.position = WorldTerrain.OnGround(p, 0.02f);
                glows.Add(disc.transform);
            }
        }

        /// <summary>The player is in and the entrance is sealed.</summary>
        public void StartFight()
        {
            timer = 0f;
            Phase = RoomPhase.Sealed;
            if (RoomBudget > 0) return;
            Phase = RoomPhase.Clear; // a quiet room
            GameManager.I.RoomClear();
        }

        /// <summary>Debug: beats whatever is left of the fight.</summary>
        public void ClearNow()
        {
            if (Phase == RoomPhase.Entering || Phase == RoomPhase.Clear) return;
            for (int i = Enemy.All.Count - 1; i >= 0; i--) Enemy.All[i].TakeDamage(float.MaxValue);
            budgetLeft = 0;
            Phase = RoomPhase.Surge;
        }

        void Update()
        {
            var gm = GameManager.I;
            if (gm == null || gm.Player == null || gm.IsGameOver) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            gm.Room.Flow.Tick(gm.Player.transform.position, dt);
            if (!GameManager.EnemiesOff) PhaseTick(gm, dt);
            PulseSpawnPoints();
            MoveSwarm(gm.Player, dt);
        }

        /// <summary>Debug: takes every enemy off the floor (no kills, no gems). The fight starts over when they come back.</summary>
        public void EnemiesToggled()
        {
            if (Phase == RoomPhase.Clear || Phase == RoomPhase.Entering) return;
            for (int i = Enemy.All.Count - 1; i >= 0; i--) GameManager.I.EnemyPool.Release(Enemy.All[i]);
            budgetLeft = RoomBudget;
            timer = 0f;
            Phase = RoomPhase.Sealed;
        }

        /// <summary>Throws every enemy near a point away from it, harder the closer it is.</summary>
        public void Knockback(Vector3 center, float radius, float speed)
        {
            foreach (var e in Enemy.All)
            {
                var away = e.transform.position - center;
                away.y = 0f;
                float d = away.magnitude;
                if (d > radius + e.Def.Radius) continue;
                away = d > 0.01f ? away / d : Vector3.forward;
                e.Knock = away * (speed * Mathf.Lerp(1f, 0.6f, d / radius));
            }
        }

        void PhaseTick(GameManager gm, float dt)
        {
            timer += dt;
            int alive = Enemy.All.Count;
            switch (Phase)
            {
                case RoomPhase.Sealed:
                    if (timer < SealSeconds) return;
                    // Read the public numbers here, so Inspector changes during the seal still count.
                    budgetLeft = RoomBudget / monsterCost * monsterCost;
                    surgeBudget = budgetLeft - Mathf.RoundToInt(budgetLeft * WaveShare / monsterCost) * monsterCost;
                    Phase = RoomPhase.Wave;
                    timer = GroupInterval;
                    break;

                case RoomPhase.Wave:
                    if (budgetLeft > surgeBudget)
                    {
                        if (timer < GroupInterval && alive > 0) return;
                        int whole = Mathf.RoundToInt(RoomBudget * WaveShare / monsterCost);
                        int size = Mathf.Max(GroupSize, Mathf.CeilToInt(whole / (float)Groups));
                        size = Mathf.Min(size, (budgetLeft - surgeBudget) / monsterCost, MaxAlive - alive);
                        if (size <= 0) return;
                        timer = 0f;
                        SpawnGroup(gm, size);
                    }
                    else if (alive <= SurgeWhenAlive)
                    {
                        Phase = RoomPhase.Surge;
                        timer = RefillInterval;
                    }
                    break;

                case RoomPhase.Surge:
                    // Everything left at once, or as much as fits; the rest follows as soon as there is space.
                    if (budgetLeft >= monsterCost)
                    {
                        int count = Mathf.Min(budgetLeft / monsterCost, MaxAlive - alive);
                        if (count <= 0 || timer < RefillInterval) return;
                        timer = 0f;
                        SpawnGroup(gm, count);
                        return;
                    }
                    if (alive > 0) return;
                    Phase = RoomPhase.Clear;
                    foreach (var g in glows) g.gameObject.SetActive(false);
                    gm.RoomClear();
                    break;
            }
        }

        /// <summary>One group uses one spawn point; the surge is bigger than a group, so it uses all it can.</summary>
        void SpawnGroup(GameManager gm, int count)
        {
            var rng = gm.Rng.Spawns;
            var player = gm.Player.transform.position;
            usable.Clear();
            foreach (var p in gm.Room.SpawnPoints)
                if (Flat(p, player) >= MinPlayerDistance + SpawnScatter) usable.Add(p);
            rng.Shuffle(usable);
            int points = Phase == RoomPhase.Surge ? usable.Count : Mathf.Clamp(Mathf.CeilToInt(count / 12f), 1, usable.Count);
            for (int i = 0; i < count; i++)
            {
                float a = rng.Range(0f, Mathf.PI * 2f), r = SpawnScatter * Mathf.Sqrt(rng.Value);
                var p = usable[i % points] + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
                Enemy.Spawn(monster, RoomShape.PushInside(p, monster.Radius, true), root);
                budgetLeft -= monsterCost;
            }
        }

        void PulseSpawnPoints()
        {
            float s = 2f + 0.25f * Mathf.Sin(Time.time * 4f);
            foreach (var g in glows) g.localScale = new Vector3(s, 0.12f, s);
        }

        static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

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

            // 1. Walk to the player: straight when it's in sight, otherwise along the flow field.
            var flow = GameManager.I.Room.Flow;
            float now = Time.time;
            float knockFade = Mathf.Exp(-KnockDecay * dt);
            for (int i = 0; i < n; i++)
            {
                var e = all[i];
                var p = e.transform.position;
                if (now >= e.NextLook)
                {
                    e.SeesPlayer = RoomShape.LineOfSight(p, pp, e.Def.Radius * 0.8f, true);
                    e.NextLook = now + LookInterval * (0.75f + 0.5f * (i % 8) / 7f); // spread the checks over frames
                }
                var dir = new Vector3(pp.x - p.x, 0f, pp.z - p.z);
                float d = dir.magnitude;
                if (!e.SeesPlayer) dir = flow.Direction(p);
                else if (d > 0.001f) dir /= d;
                if (e.Knock.sqrMagnitude > 1f)
                {
                    pos[i] = p + e.Knock * dt; // sliding: no walking until it stops
                    e.Knock *= knockFade;
                }
                else pos[i] = p + dir * e.Def.MoveSpeed * dt;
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
                p += Vector3.ClampMagnitude(push * 0.5f, MaxPushPerFrame);

                // Make the whole step at once, sliding along walls and pillars.
                var tr = e.transform;
                var old = tr.position;
                p = RoomShape.Move(old, new Vector3(p.x - old.x, 0f, p.z - old.z), e.Def.Radius, true);
                p.y = WorldTerrain.Height(p.x, p.z) + e.Def.Scale; // feet on the floor
                tr.position = p;

                var toPlayer = new Vector3(pp.x - p.x, 0f, pp.z - p.z);
                var face = e.SeesPlayer ? toPlayer : flow.Direction(p);
                if (face.sqrMagnitude > 0.0001f) tr.rotation = Quaternion.LookRotation(face);
                e.TickPunch(dt);

                float reach = e.Def.Radius + player.HitRadius;
                bool jumpedOver = player.FeetHeight >= e.Def.Height - JumpForgiveness;
                if (toPlayer.sqrMagnitude < reach * reach && !jumpedOver) player.TakeDamage(e.Def.Damage);
            }
        }
    }
}
