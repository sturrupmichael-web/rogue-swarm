using System;
using System.Collections.Generic;
using UnityEngine;

namespace SwarmRogue
{
    /// <summary>
    /// Marching squares: finds the smooth line where a distance function crosses zero,
    /// as one closed loop of evenly spaced points with the inside on the left.
    /// </summary>
    public static class OutlineTracer
    {
        const float Cell = 0.5f;     // search grid
        public const float Spacing = 0.5f;  // distance between the returned points

        // Edges of a grid square, and for each corner pattern which edges the line runs between (from, to).
        // Corners count as bits: 1 = (0,0), 2 = (1,0), 4 = (1,1), 8 = (0,1).
        const int B = 0, R = 1, T = 2, L = 3;
        static readonly int[][] Lines =
        {
            new int[0], new[] { B, L }, new[] { R, B }, new[] { R, L },
            new[] { T, R }, new[] { B, L, T, R }, new[] { T, B }, new[] { T, L },
            new[] { L, T }, new[] { B, T }, new[] { R, B, L, T }, new[] { R, T },
            new[] { L, R }, new[] { B, R }, new[] { L, B }, new int[0],
        };

        /// <returns>The outline, or null if there isn't exactly one closed loop.</returns>
        public static List<Vector2> Trace(Func<float, float, float> inside, Rect area)
        {
            int w = Mathf.CeilToInt(area.width / Cell) + 1, h = Mathf.CeilToInt(area.height / Cell) + 1;
            var v = new float[w * h];
            for (int j = 0; j < h; j++)
            for (int i = 0; i < w; i++)
                v[j * w + i] = inside(area.xMin + i * Cell, area.yMin + j * Cell);

            // Each crossed grid edge has an id; every line piece links one edge to the next.
            var next = new Dictionary<int, int>();
            for (int j = 0; j < h - 1; j++)
            for (int i = 0; i < w - 1; i++)
            {
                int k = j * w + i;
                int pattern = (v[k] > 0f ? 1 : 0) | (v[k + 1] > 0f ? 2 : 0) | (v[k + w + 1] > 0f ? 4 : 0) | (v[k + w] > 0f ? 8 : 0);
                var line = Lines[pattern];
                for (int s = 0; s < line.Length; s += 2) next[EdgeId(k, w, line[s])] = EdgeId(k, w, line[s + 1]);
            }
            if (next.Count < 8) return null;

            int start = -1;
            foreach (var key in next.Keys) { start = key; break; }
            var loop = new List<Vector2>(next.Count);
            int edge = start;
            do
            {
                loop.Add(CrossingPoint(edge, v, w, area));
                if (!next.TryGetValue(edge, out edge)) return null; // ran off the search area
            } while (edge != start && loop.Count <= next.Count);

            if (loop.Count != next.Count) return null; // a second loop exists: an island or a hole
            return Resample(loop, inside);
        }

        // Even ids are bottom edges of a square, odd ids are left edges.
        static int EdgeId(int k, int w, int side) =>
            side == B ? k * 2 : side == L ? k * 2 + 1 : side == T ? (k + w) * 2 : (k + 1) * 2 + 1;

        static Vector2 CrossingPoint(int edge, float[] v, int w, Rect area)
        {
            int k = edge / 2;
            bool vertical = (edge & 1) == 1;
            float a = v[k], b = v[vertical ? k + w : k + 1];
            float t = a / (a - b);
            var p = new Vector2(k % w, k / w);
            if (vertical) p.y += t; else p.x += t;
            return new Vector2(area.xMin, area.yMin) + p * Cell;
        }

        static List<Vector2> Resample(List<Vector2> loop, Func<float, float, float> inside)
        {
            float length = 0f;
            for (int i = 0; i < loop.Count; i++) length += Vector2.Distance(loop[i], loop[(i + 1) % loop.Count]);
            int count = Mathf.Max(8, Mathf.RoundToInt(length / Spacing));
            float step = length / count;

            var result = new List<Vector2>(count);
            float walked = 0f, target = 0f;
            for (int i = 0; i < loop.Count && result.Count < count; i++)
            {
                var a = loop[i];
                var b = loop[(i + 1) % loop.Count];
                float len = Vector2.Distance(a, b);
                while (target <= walked + len && result.Count < count)
                {
                    var p = Vector2.Lerp(a, b, len > 0f ? (target - walked) / len : 0f);
                    result.Add(Snap(p, inside));
                    target += step;
                }
                walked += len;
            }
            return result;
        }

        /// <summary>Slides a point onto the exact zero line.</summary>
        static Vector2 Snap(Vector2 p, Func<float, float, float> f)
        {
            const float e = 0.02f;
            for (int i = 0; i < 3; i++)
            {
                float d = f(p.x, p.y);
                var g = new Vector2(f(p.x + e, p.y) - f(p.x - e, p.y), f(p.x, p.y + e) - f(p.x, p.y - e)) / (2f * e);
                if (g.sqrMagnitude < 0.01f) break;
                p -= g * d / g.sqrMagnitude;
            }
            return p;
        }
    }
}
