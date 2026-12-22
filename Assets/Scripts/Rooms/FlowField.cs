using System.Collections.Generic;
using UnityEngine;

namespace SwarmRogue
{
    /// <summary>
    /// Shows the whole swarm the way to the player around walls, pillars and floor cracks. One search from the player
    /// covers every 1-unit cell of the room, so the cost barely grows with the number of enemies.
    /// </summary>
    public sealed class FlowField
    {
        public const float Cell = 1f;
        public const float RefreshSeconds = 0.15f;  // about 7 times a second
        const float Clearance = 0.55f;              // cells closer than this to a wall count as blocked
        const float RoomyClearance = 1.3f;          // cells closer than this cost extra, so paths swing wide around pillars
        const int Straight = 10, Diagonal = 14, TightPenalty = 8;
        const float ArriveRadius = 1.6f;            // thinner than any pillar or full-width crack plus a body
        const int Unreached = int.MaxValue;

        static readonly int[] StepX = { 1, -1, 0, 0, 1, 1, -1, -1 };
        static readonly int[] StepZ = { 0, 0, 1, -1, 1, -1, 1, -1 };

        readonly int w, h;
        readonly float originX, originZ;
        readonly bool[] open;
        readonly int[] extra;
        readonly int[] cost;
        readonly Vector2[] dir;
        readonly List<int>[] buckets = new List<int>[Diagonal + TightPenalty + 1]; // circular queue, indexed by cost
        float timer;
        Vector3 goal;

        public FlowField(Rect room, RoomGeometry shape)
        {
            originX = Mathf.Floor(room.xMin) - 1f;
            originZ = Mathf.Floor(room.yMin) - 1f;
            w = Mathf.CeilToInt((room.xMax + 1f - originX) / Cell);
            h = Mathf.CeilToInt((room.yMax + 1f - originZ) / Cell);
            open = new bool[w * h];
            extra = new int[w * h];
            cost = new int[w * h];
            dir = new Vector2[w * h];
            for (int i = 0; i < buckets.Length; i++) buckets[i] = new List<int>(64);
            for (int i = 0; i < open.Length; i++)
            {
                var c = Center(i);
                float d = shape.WalkDistance(c.x, c.y);
                open[i] = d >= Clearance;
                extra[i] = d < RoomyClearance ? TightPenalty : 0;
                cost[i] = Unreached;
            }
        }

        public void Tick(Vector3 target, float dt)
        {
            timer -= dt;
            if (timer > 0f) return;
            timer = RefreshSeconds;
            Rebuild(target);
        }

        /// <summary>Searches outward from the target, then points every cell at its cheapest neighbor.</summary>
        public void Rebuild(Vector3 target)
        {
            for (int i = 0; i < cost.Length; i++) cost[i] = Unreached;
            goal = target;
            int start = NearestCell(target, false);
            if (start < 0) return;

            cost[start] = 0;
            buckets[0].Add(start);
            int waiting = 1;
            for (int c = 0; waiting > 0; c++)
            {
                var bucket = buckets[c % buckets.Length];
                for (int b = 0; b < bucket.Count; b++)
                {
                    int cell = bucket[b];
                    waiting--;
                    if (cost[cell] != c) continue; // found a cheaper way since
                    for (int s = 0; s < 8; s++)
                    {
                        if (!CanStep(cell, s, out int n)) continue;
                        int nc = c + (s < 4 ? Straight : Diagonal) + extra[n];
                        if (nc >= cost[n]) continue;
                        cost[n] = nc;
                        buckets[nc % buckets.Length].Add(n);
                        waiting++;
                    }
                }
                bucket.Clear();
            }

            for (int i = 0; i < cost.Length; i++)
            {
                dir[i] = Vector2.zero;
                if (cost[i] == Unreached || i == start) continue;
                int best = cost[i], bestStep = -1;
                for (int s = 0; s < 8; s++)
                    if (CanStep(i, s, out int n) && cost[n] < best) { best = cost[n]; bestStep = s; }
                if (bestStep >= 0) dir[i] = new Vector2(StepX[bestStep], StepZ[bestStep]).normalized;
            }
        }

        /// <summary>Which way to walk from here to reach the target. Blends the nearest cells for smooth turns.</summary>
        public Vector3 Direction(Vector3 p)
        {
            // Right next to the target the cells are too coarse, for example when it stands on the edge of a crack.
            var last = new Vector3(goal.x - p.x, 0f, goal.z - p.z);
            if (last.sqrMagnitude < ArriveRadius * ArriveRadius) return last.normalized;

            float fx = (p.x - originX) / Cell - 0.5f, fz = (p.z - originZ) / Cell - 0.5f;
            int ix = Mathf.FloorToInt(fx), iz = Mathf.FloorToInt(fz);
            float tx = fx - ix, tz = fz - iz;
            Vector2 sum = Weighted(ix, iz, (1f - tx) * (1f - tz)) + Weighted(ix + 1, iz, tx * (1f - tz))
                        + Weighted(ix, iz + 1, (1f - tx) * tz) + Weighted(ix + 1, iz + 1, tx * tz);
            if (sum.sqrMagnitude > 0.04f)
            {
                sum.Normalize();
                return new Vector3(sum.x, 0f, sum.y);
            }

            // Squeezed against a wall between blocked cells: head for the nearest usable one.
            int near = NearestCell(p, true);
            if (near < 0) return Vector3.zero;
            var to = Center(near) - new Vector2(p.x, p.z);
            if (to.sqrMagnitude < 0.09f) to = dir[near];
            to.Normalize();
            return new Vector3(to.x, 0f, to.y);
        }

        /// <summary>True when the last search got to this spot (or to a cell right next to it).</summary>
        public bool CanReach(Vector3 p) => NearestCell(p, true) >= 0;

        Vector2 Weighted(int x, int z, float weight)
        {
            if (x < 0 || z < 0 || x >= w || z >= h) return Vector2.zero;
            int i = z * w + x;
            return cost[i] == Unreached ? Vector2.zero : dir[i] * weight;
        }

        bool CanStep(int cell, int s, out int n)
        {
            int x = cell % w, z = cell / w, nx = x + StepX[s], nz = z + StepZ[s];
            n = nz * w + nx;
            if (nx < 0 || nz < 0 || nx >= w || nz >= h || !open[n]) return false;
            // Don't cut diagonally across the corner of a blocked cell.
            return s < 4 || (open[z * w + nx] && open[nz * w + x]);
        }

        Vector2 Center(int i) => new Vector2(originX + (i % w + 0.5f) * Cell, originZ + (i / w + 0.5f) * Cell);

        int NearestCell(Vector3 p, bool reachedOnly)
        {
            int cx = Mathf.FloorToInt((p.x - originX) / Cell), cz = Mathf.FloorToInt((p.z - originZ) / Cell);
            int best = -1;
            float bestD = float.MaxValue;
            for (int z = Mathf.Max(0, cz - 2); z <= Mathf.Min(h - 1, cz + 2); z++)
            for (int x = Mathf.Max(0, cx - 2); x <= Mathf.Min(w - 1, cx + 2); x++)
            {
                int i = z * w + x;
                if (!open[i] || (reachedOnly && cost[i] == Unreached)) continue;
                float d = (Center(i) - new Vector2(p.x, p.z)).sqrMagnitude;
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }
    }
}
