using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace SwarmRogue.EditorTools
{
    /// <summary>
    /// Menu: Rogue Swarm > Check 20 Rooms. Generates rooms without playing and checks the rules every
    /// room must follow. Results go to the Console and Logs/RoomChecks.txt. From a terminal: Unity -projectPath . -executeMethod
    /// SwarmRogue.EditorTools.RoomChecks.RunFromCommandLine
    /// </summary>
    public static class RoomChecks
    {
        [MenuItem("Rogue Swarm/Check 20 Rooms")]
        static void RunFromMenu() => Run(1, 20);

        public static void RunFromCommandLine()
        {
            bool ok = Run(1, 20) & Run(100000, 200);
            EditorApplication.Exit(ok ? 0 : 1);
        }

        public static bool Run(int firstSeed, int count)
        {
            var problems = new List<string>();
            var layouts = new HashSet<string>();
            int worstAttempt = 0;
            float slowest = 0f, optimistic = 0f;
            var summary = new StringBuilder();
            for (int seed = firstSeed; seed < firstSeed + count; seed++)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var room = RoomBuilder.Generate(new RunRng(seed));
                slowest = Mathf.Max(slowest, (float)watch.Elapsed.TotalMilliseconds);
                RoomShape.Current = room.Shape;
                worstAttempt = Mathf.Max(worstAttempt, room.Attempt);

                foreach (var p in Problems(room)) problems.Add($"seed {seed}: {p}");
                optimistic = Mathf.Max(optimistic, Overestimate(room, count <= 20 ? 0.7f : 3.1f));
                string first = Fingerprint(room);
                if (!layouts.Add(first)) problems.Add($"seed {seed}: same layout as another seed");
                var again = RoomBuilder.Generate(new RunRng(seed));
                RoomShape.Current = again.Shape;
                if (Fingerprint(again) != first) problems.Add($"seed {seed}: second build differs");
                if (count <= 20)
                    summary.AppendLine($"  seed {seed}: {room.Bounds.width:0} x {room.Bounds.height:0}, {room.Exits.Count} exits, " +
                                       $"{RoomShape.Pillars.Count} pillars, {room.SpawnPoints.Count} spawn points, {room.Attempt} rerolls");
            }
            if (optimistic > 0.05f) problems.Add($"RoomShape.Distance promises {optimistic:0.000} more room than there is");

            string text = $"RoomChecks: {count} rooms from seed {firstSeed}, {problems.Count} problems. " +
                          $"Most rerolls {worstAttempt}, slowest {slowest:0} ms, Distance too optimistic by at most {optimistic:0.000}\n{summary}{string.Join("\n", problems)}";
            if (problems.Count == 0) Debug.Log(text); else Debug.LogError(text);
            File.AppendAllText("Logs/RoomChecks.txt", text + "\n");
            return problems.Count == 0;
        }

        static IEnumerable<string> Problems(Room room)
        {
            if (room.IsFallback) yield return "fell back to the plain room";
            float size = Mathf.Max(room.Bounds.width, room.Bounds.height);
            if (size < RoomGeometry.MinSize || size > RoomGeometry.MaxSize) yield return $"is {size:0.0} across";
            if (room.Exits.Count < 2 || room.Exits.Count > 3) yield return $"has {room.Exits.Count} exits";
            if (RoomShape.Pillars.Count == 0) yield return "has no pillars";
            if (RoomShape.Crack.Count == 0) yield return "has no crack";

            float off = 0f;
            foreach (var p in room.Outline) off = Mathf.Max(off, Mathf.Abs(RoomShape.Distance(p.x, p.y)));
            if (off > 0.08f) yield return $"wall drawn {off:0.00} away from where Distance puts it";

            // Curved: no sharp corner anywhere in the outline.
            int n = room.Outline.Count;
            for (int i = 0; i < n; i++)
            {
                Vector2 a = room.Outline[(i + 1) % n] - room.Outline[i], b = room.Outline[(i + 2) % n] - room.Outline[(i + 1) % n];
                if (Vector2.Angle(a, b) > 40f) { yield return $"has a {Vector2.Angle(a, b):0} degree corner"; break; }
            }

            // Corridors: they join the room at their own door and nowhere else.
            foreach (var c in room.Shape.Passages)
                for (float depth = 1.5f; depth <= RoomGeometry.Passage.Length; depth += 0.25f)
                for (float side = -1.5f; side <= 1.5f; side += 0.5f)
                {
                    var q = c.Door + c.Out * depth + new Vector2(-c.Out.y, c.Out.x) * side;
                    bool bad = room.Shape.OuterDistance(q.x, q.y) > 0f;
                    foreach (var other in room.Shape.Passages) bad |= other != c && other.Contains(q.x, q.y);
                    if (bad) { yield return "a corridor runs into something"; depth = side = 99f; }
                }

            // Reachable: a separate fill, on a finer grid than the game's own, for a player-sized circle.
            var reached = Fill(room.PlayerStart, 0.25f, 0.5f);
            if (!Reaches(reached, room.Entrance)) yield return "entrance not reachable";
            foreach (var d in room.Exits) if (!Reaches(reached, d)) yield return "exit not reachable";
            foreach (var s in room.SpawnPoints) if (!reached.Contains(Key(s, 0.25f))) yield return "spawn point not reachable";
        }

        static bool Reaches(HashSet<Vector2Int> reached, RoomDoor d) => reached.Contains(Key(RoomBuilder.InFrontOf(d), 0.25f));
        static Vector2Int Key(Vector3 p, float cell) => new Vector2Int(Mathf.RoundToInt(p.x / cell), Mathf.RoundToInt(p.z / cell));

        static HashSet<Vector2Int> Fill(Vector3 from, float cell, float radius)
        {
            var start = Key(from, cell);
            var seen = new HashSet<Vector2Int> { start };
            var todo = new Queue<Vector2Int>();
            todo.Enqueue(start);
            var sides = new[] { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };
            while (todo.Count > 0)
            {
                var c = todo.Dequeue();
                foreach (var s in sides)
                {
                    var q = c + s;
                    if (RoomShape.WalkDistance(q.x * cell, q.y * cell) >= radius && seen.Add(q)) todo.Enqueue(q);
                }
            }
            return seen;
        }

        /// <summary>The most Distance ever exceeds the real distance to the drawn wall or a pillar.</summary>
        static float Overestimate(Room room, float step)
        {
            float worst = 0f;
            for (float x = room.Bounds.xMin; x < room.Bounds.xMax; x += step)
            for (float z = room.Bounds.yMin; z < room.Bounds.yMax; z += step)
            {
                float d = RoomShape.Distance(x, z);
                if (d <= 0f) continue;
                var p = new Vector2(x, z);
                float real = float.MaxValue;
                foreach (var pillar in RoomShape.Pillars) real = Mathf.Min(real, Vector2.Distance(p, pillar.Center) - pillar.Radius);
                for (int i = 0; i < room.Outline.Count; i++)
                {
                    Vector2 a = room.Outline[i], ab = room.Outline[(i + 1) % room.Outline.Count] - a;
                    real = Mathf.Min(real, Vector2.Distance(p, a + ab * Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude)));
                }
                worst = Mathf.Max(worst, d - real);
            }
            return worst;
        }

        static string Fingerprint(Room room)
        {
            var sb = new StringBuilder();
            foreach (var p in room.Outline) sb.Append(p.ToString("F4"));
            foreach (var p in RoomShape.Pillars) sb.Append(p.Center.ToString("F4")).Append(p.Radius);
            foreach (var p in RoomShape.Crack) sb.Append(p.Position.ToString("F4"));
            foreach (var p in room.SpawnPoints) sb.Append(p.ToString("F4"));
            foreach (var d in room.Exits) sb.Append(d.OutlineIndex).Append(',');
            return sb.Append(room.Entrance.OutlineIndex).ToString();
        }
    }
}
