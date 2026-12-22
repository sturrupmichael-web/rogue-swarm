using System.Collections.Generic;
using UnityEngine;

namespace SwarmRogue
{
    /// <summary>
    /// The shape of one room, and the single source of truth for its walls.
    /// The game asks through RoomShape, which points at the room being played.
    /// Distance(x, z) is positive inside the room and negative inside a wall or pillar. The wall mesh,
    /// the player, enemies, gems, missiles, the camera and pathfinding all ask it.
    ///
    /// The outline is merged circles and rounded rectangles bent by noise. That mix isn't a true distance,
    /// so once a room is chosen the real distance to its outline is stored on a grid, and Distance() reads that.
    /// Anything that keeps Distance at or above its own radius cannot touch a wall.
    ///
    /// Floor cracks are separate (CrackDistance): you can fly or jump over them, but whoever walks must avoid them.
    /// </summary>
    public sealed class RoomGeometry
    {
        // ---- Tuning ----
        public const float MinSize = 35f, MaxSize = 50f; // longest side of the room, in units
        public const float MinShortSide = 24f;
        const float Blend = 5f;                          // how softly merged shapes flow together
        const float BendScale = 0.10f;                   // lower = longer, lazier curves in the walls
        const float BendAmount = 1.6f;                   // how far noise pushes a wall in or out, at most
        const float RippleScale = 0.27f;
        const float RippleAmount = 0.2f;
        const float MaxCorner = 35f;                     // sharpest turn between outline points, in degrees

        const float MaxStep = 0.4f;                      // longest move between wall checks (pillars are far thicker)

        public struct Pillar
        {
            public Vector2 Center;
            public float Radius;
        }

        struct Blob
        {
            public bool IsCircle;
            public Vector2 Center;
            public float Radius;            // circle
            public Vector2 Half;            // rounded rectangle, including its corners
            public float Corner;
            public float Cos, Sin;

            public float Reach => IsCircle ? Radius : Mathf.Max(Half.x, Half.y);

            /// <summary>Negative inside, positive outside.</summary>
            public float Signed(float x, float z)
            {
                float dx = x - Center.x, dz = z - Center.y;
                if (IsCircle) return Mathf.Sqrt(dx * dx + dz * dz) - Radius;
                float qx = Mathf.Abs(dx * Cos + dz * Sin) - Half.x + Corner;
                float qz = Mathf.Abs(dz * Cos - dx * Sin) - Half.y + Corner;
                float ox = Mathf.Max(qx, 0f), oz = Mathf.Max(qz, 0f);
                return Mathf.Sqrt(ox * ox + oz * oz) + Mathf.Min(Mathf.Max(qx, qz), 0f) - Corner;
            }
        }

        /// <summary>One bend of a floor crack.</summary>
        public struct CrackPoint
        {
            public Vector2 Position;
            public float HalfWidth;
        }

        /// <summary>
        /// The corridor behind a door: straight out from the wall. Depth 0 is the door, Length is the far end.
        /// While Open it counts as floor from depth From to depth To; closed gates move those limits.
        /// </summary>
        public sealed class Passage
        {
            public const float HalfWidth = 1.5f, Length = 8f;
            public const float GateDepth = 0.5f;        // both gates sit this far from an end
            public const float IntoRoom = -1.2f;        // an open passage overlaps the room this much, so there is no seam

            public Vector2 Door, Out;
            public bool Open;
            public bool CameraOpen;                     // may the camera use it too?
            public float From = IntoRoom, To = Length - GateDepth;

            /// <summary>How far past the door a point is. Negative = on the room's side.</summary>
            public float Depth(float x, float z) => (x - Door.x) * Out.x + (z - Door.y) * Out.y;
            public float Sideways(float x, float z) => (z - Door.y) * Out.x - (x - Door.x) * Out.y;

            public float Inside(float x, float z, float from, float to)
            {
                float depth = Depth(x, z);
                return Mathf.Min(HalfWidth - Mathf.Abs(Sideways(x, z)), Mathf.Min(depth - from, to - depth));
            }

            /// <summary>True beyond the door line, between the corridor's walls.</summary>
            public bool Contains(float x, float z) => Inside(x, z, 0f, Length) > 0f;
        }

        /// <summary>Who is asking: things that fly, things that walk (cracks stop them), or the camera (some corridors are closed to it).</summary>
        enum Mover { Flying, Walking, Camera }

        Blob[] blobs = new Blob[0];
        Pillar[] pillars = new Pillar[0];
        CrackPoint[] crack = new CrackPoint[0];
        Passage[] passages = new Passage[0]; // the entrance first, then the exits
        Vector2 noise;

        // True distance to the outline, sampled every GridCell units.
        const float GridCell = 0.5f;
        const float GridMargin = 3f;
        float[] grid = new float[0];
        int gridW, gridH;
        Vector2 gridMin;

        public IReadOnlyList<Pillar> Pillars => pillars;
        public IReadOnlyList<CrackPoint> Crack => crack;
        public IReadOnlyList<Passage> Passages => passages;

        // ---------- Queries ----------

        /// <summary>Distance to the nearest wall or pillar. Positive = inside the room or an open corridor, negative = in a wall.</summary>
        public float Distance(float x, float z) => Distance(x, z, false);

        float Distance(float x, float z, bool camera)
        {
            float d = RoomDistance(x, z);
            for (int i = 0; i < passages.Length; i++)
            {
                var p = passages[i];
                if (p.Open && (p.CameraOpen || !camera)) d = Mathf.Max(d, p.Inside(x, z, p.From, p.To));
            }
            return d;
        }

        /// <summary>The same for the whole floor, as if every corridor was open. For shading the floor.</summary>
        public float FloorDistance(float x, float z)
        {
            float d = RoomDistance(x, z);
            foreach (var p in passages) d = Mathf.Max(d, p.Inside(x, z, Passage.IntoRoom, Passage.Length));
            return d;
        }

        /// <summary>0 at a door or in a corridor, rising to 1 a few units away. Keeps the floor level where rooms connect.</summary>
        public float Unevenness(float x, float z)
        {
            float nearest = 3f;
            for (int i = 0; i < passages.Length; i++)
            {
                float depth = passages[i].Depth(x, z);
                float side = Mathf.Max(0f, Mathf.Abs(passages[i].Sideways(x, z)) - Passage.HalfWidth - 0.3f);
                float along = Mathf.Max(0f, Mathf.Max(-0.3f - depth, depth - Passage.Length));
                if (side < nearest && along < nearest) nearest = Mathf.Min(nearest, Mathf.Sqrt(side * side + along * along));
            }
            return Mathf.SmoothStep(0f, 1f, nearest / 3f);
        }

        /// <summary>The open corridor this point is in, or null.</summary>
        public Passage PassageAt(Vector3 p)
        {
            foreach (var c in passages) if (c.Open && c.Contains(p.x, p.z)) return c;
            return null;
        }

        /// <summary>The room without its corridors.</summary>
        float RoomDistance(float x, float z)
        {
            float d = OuterDistance(x, z);
            for (int i = 0; i < pillars.Length; i++)
            {
                float dx = x - pillars[i].Center.x, dz = z - pillars[i].Center.y;
                float p = Mathf.Sqrt(dx * dx + dz * dz) - pillars[i].Radius;
                if (p < d) d = p;
            }
            return d;
        }

        public float Distance(Vector3 p) => Distance(p.x, p.z);

        /// <summary>Distance to the floor crack. Negative = over the hole. Very large when the room has none.</summary>
        public float CrackDistance(float x, float z)
        {
            float best = 1000f;
            for (int i = 0; i < crack.Length - 1; i++)
            {
                Vector2 a = crack[i].Position, ab = crack[i + 1].Position - a;
                float px = x - a.x, pz = z - a.y;
                float t = Mathf.Clamp01((px * ab.x + pz * ab.y) / (ab.x * ab.x + ab.y * ab.y));
                float dx = px - ab.x * t, dz = pz - ab.y * t;
                float d = Mathf.Sqrt(dx * dx + dz * dz) - Mathf.Lerp(crack[i].HalfWidth, crack[i + 1].HalfWidth, t);
                if (d < best) best = d;
            }
            return best;
        }

        /// <summary>Distance for someone who has to stay on the floor: cracks count as walls.</summary>
        public float WalkDistance(float x, float z) => Mathf.Min(Distance(x, z), CrackDistance(x, z));

        float Room(float x, float z, Mover who) => who == Mover.Walking ? WalkDistance(x, z) : Distance(x, z, who == Mover.Camera);

        /// <summary>The same, ignoring pillars.</summary>
        public float OuterDistance(float x, float z)
        {
            if (grid.Length == 0) return -1f;
            float fx = (x - gridMin.x) / GridCell, fz = (z - gridMin.y) / GridCell;
            float cx = Mathf.Clamp(fx, 0f, gridW - 1.001f), cz = Mathf.Clamp(fz, 0f, gridH - 1.001f);
            int ix = (int)cx, iz = (int)cz, i = iz * gridW + ix;
            float tx = cx - ix, tz = cz - iz;
            float low = grid[i] + (grid[i + 1] - grid[i]) * tx;
            float high = grid[i + gridW] + (grid[i + gridW + 1] - grid[i + gridW]) * tx;
            float outside = (Mathf.Abs(fx - cx) + Mathf.Abs(fz - cz)) * GridCell; // off the grid: even deeper in the wall
            return low + (high - low) * tz - outside;
        }

        /// <summary>The recipe for the outline: positive inside, zero on the wall line. Not a true distance.</summary>
        float RawShape(float x, float z)
        {
            float d = blobs[0].Signed(x, z);
            for (int i = 1; i < blobs.Length; i++) d = SmoothMin(d, blobs[i].Signed(x, z));
            float bend = (Mathf.PerlinNoise(x * BendScale + noise.x, z * BendScale + noise.y) - 0.5f) * 2f * BendAmount;
            float ripple = (Mathf.PerlinNoise(x * RippleScale + noise.y, z * RippleScale + noise.x) - 0.5f) * 2f * RippleAmount;
            return bend + ripple - d;
        }

        static float SmoothMin(float a, float b)
        {
            float h = Mathf.Max(Blend - Mathf.Abs(a - b), 0f) / Blend;
            return Mathf.Min(a, b) - h * h * Blend * 0.25f;
        }

        /// <summary>Points straight away from the nearest wall. Not normalized.</summary>
        Vector2 Gradient(float x, float z, Mover who = Mover.Flying)
        {
            const float e = 0.05f;
            return new Vector2(Room(x + e, z, who) - Room(x - e, z, who), Room(x, z + e, who) - Room(x, z - e, who)) / (2f * e);
        }

        /// <summary>Unit vector pointing from the nearest wall into the room.</summary>
        public Vector3 Inward(float x, float z)
        {
            var g = Gradient(x, z).normalized;
            return new Vector3(g.x, 0f, g.y);
        }

        /// <summary>
        /// Pushes a circle back out of walls and pillars, by the shortest way. Leaves y alone.
        /// Here and below, walking = true treats floor cracks as walls too.
        /// </summary>
        public Vector3 PushInside(Vector3 p, float radius, bool walking = false) => Push(p, radius, walking ? Mover.Walking : Mover.Flying);
        public Vector3 CameraPushInside(Vector3 p, float radius) => Push(p, radius, Mover.Camera);

        Vector3 Push(Vector3 p, float radius, Mover who)
        {
            for (int i = 0; i < 8; i++)
            {
                float d = Room(p.x, p.z, who);
                if (d >= radius) break;
                var g = Gradient(p.x, p.z, who);
                float len = g.magnitude;
                if (len < 1e-4f) break;
                float move = (radius - d + 0.001f) / len;
                p.x += g.x / len * move;
                p.z += g.y / len * move;
            }
            return p;
        }

        /// <summary>
        /// Moves a circle and slides it along anything it hits. Long moves are cut into short steps,
        /// so nothing can skip through a wall however fast it goes or however long the frame took.
        /// </summary>
        public Vector3 Move(Vector3 from, Vector3 delta, float radius, bool walking = false)
        {
            var who = walking ? Mover.Walking : Mover.Flying;
            float length = Mathf.Sqrt(delta.x * delta.x + delta.z * delta.z);
            int steps = Mathf.Max(1, Mathf.CeilToInt(length / MaxStep));
            var step = delta / steps;
            var p = from;
            for (int i = 0; i < steps; i++)
            {
                var next = Push(p + step, radius, who);
                if (Room(next.x, next.z, who) < radius * 0.9f) break; // wedged: stay at the last good spot
                p = next;
            }
            p.y = from.y + delta.y;
            return p;
        }

        /// <summary>How far a circle can travel in a straight line before touching a wall, up to maxLength.</summary>
        public float Cast(Vector3 from, Vector3 direction, float maxLength, float radius, bool walking = false) =>
            Cast(from, direction, maxLength, radius, walking ? Mover.Walking : Mover.Flying);
        public float CameraCast(Vector3 from, Vector3 direction, float maxLength, float radius) => Cast(from, direction, maxLength, radius, Mover.Camera);

        float Cast(Vector3 from, Vector3 direction, float maxLength, float radius, Mover who)
        {
            float len = Mathf.Sqrt(direction.x * direction.x + direction.z * direction.z);
            if (len < 1e-5f || maxLength <= 0f) return 0f;
            float dx = direction.x / len, dz = direction.z / len;
            const float minStep = 0.05f;
            float t = 0f, safe = 0f;
            while (true)
            {
                float room = Room(from.x + dx * t, from.z + dz * t, who) - radius;
                if (room < 0f) return safe;
                safe = t;
                if (t >= maxLength) return maxLength;
                t = Mathf.Min(maxLength, t + Mathf.Max(room, minStep));
            }
        }

        /// <summary>True when no wall or pillar is between two points, for something this wide.</summary>
        public bool LineOfSight(Vector3 a, Vector3 b, float radius = 0.05f, bool walking = false)
        {
            var d = b - a;
            float len = Mathf.Sqrt(d.x * d.x + d.z * d.z);
            return len < 1e-4f || Cast(a, d, len, radius, walking) >= len;
        }

        // ---------- Generation (called by RoomBuilder) ----------

        /// <summary>
        /// Rolls a new outline without pillars, centered on the origin, and returns it as a closed loop of points
        /// (counter-clockwise seen from above). Returns null when the roll is unusable.
        /// </summary>
        public List<Vector2> RollOutline(RandomStream rng)
        {
            pillars = new Pillar[0];
            crack = new CrackPoint[0];
            noise = new Vector2(rng.Range(10f, 900f), rng.Range(10f, 900f));
            blobs = new Blob[rng.Range(2, 5)];
            for (int i = 0; i < blobs.Length; i++)
            {
                var b = RollBlob(rng);
                if (i > 0)
                {
                    // Attach to an earlier shape, overlapping it well so there is no thin neck.
                    var other = blobs[rng.Range(0, i)];
                    float a = rng.Range(0f, Mathf.PI * 2f);
                    float gap = (Mathf.Min(other.Reach, b.Reach) + Mathf.Abs(other.Reach - b.Reach)) * rng.Range(0.8f, 1.15f);
                    b.Center = other.Center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * gap;
                }
                blobs[i] = b;
            }

            // Fit the target size and center on the origin. Two passes, because noise doesn't scale along.
            float target = rng.Range(MinSize + 3f, MaxSize - 2f);
            List<Vector2> loop = null;
            for (int pass = 0; pass < 3; pass++)
            {
                loop = OutlineTracer.Trace(RawShape, SearchArea());
                if (loop == null) return null; // more than one piece, or holes
                if (pass == 2) break;
                var box = Bounds(loop);
                float s = target / Mathf.Max(box.width, box.height);
                for (int i = 0; i < blobs.Length; i++)
                {
                    blobs[i].Center = (blobs[i].Center - box.center) * s;
                    blobs[i].Radius *= s;
                    blobs[i].Half *= s;
                    blobs[i].Corner *= s;
                }
            }

            var size = Bounds(loop).size;
            float longSide = Mathf.Max(size.x, size.y), shortSide = Mathf.Min(size.x, size.y);
            if (longSide < MinSize || longSide > MaxSize || shortSide < MinShortSide) return null;
            for (int i = 0; i < loop.Count; i++)
            {
                Vector2 a = loop[i], b = loop[(i + 1) % loop.Count], c = loop[(i + 2) % loop.Count];
                if (Vector2.Angle(b - a, c - b) > MaxCorner) return null;
            }
            StoreDistances(loop);
            return loop;
        }

        /// <summary>Fills the grid with the true distance from each point to the outline.</summary>
        void StoreDistances(List<Vector2> loop)
        {
            var b = Bounds(loop);
            gridMin = b.min - Vector2.one * GridMargin;
            gridW = Mathf.CeilToInt((b.width + 2f * GridMargin) / GridCell) + 1;
            gridH = Mathf.CeilToInt((b.height + 2f * GridMargin) / GridCell) + 1;
            grid = new float[gridW * gridH];
            int n = loop.Count;
            for (int j = 0; j < gridH; j++)
            for (int i = 0; i < gridW; i++)
            {
                float x = gridMin.x + i * GridCell, z = gridMin.y + j * GridCell;
                float best = float.MaxValue;
                for (int k = 0; k < n;)
                {
                    Vector2 p = loop[k], q = loop[k + 1 < n ? k + 1 : 0];
                    float ex = q.x - p.x, ez = q.y - p.y, px = x - p.x, pz = z - p.y;
                    float t = (px * ex + pz * ez) / (ex * ex + ez * ez);
                    t = t < 0f ? 0f : t > 1f ? 1f : t;
                    float dx = px - ex * t, dz = pz - ez * t;
                    float d = Mathf.Sqrt(dx * dx + dz * dz);
                    if (d < best) best = d;
                    // The next few pieces are this close together, so they can't beat the best one yet.
                    k += Mathf.Max(1, (int)((d - best) / (OutlineTracer.Spacing * 1.1f)));
                }
                grid[j * gridW + i] = best * (RawShape(x, z) > 0f ? 1f : -1f);
            }
        }

        public void SetPillars(List<Pillar> list) => pillars = list.ToArray();
        public void SetCrack(List<CrackPoint> list) => crack = list.ToArray();
        public void SetPassages(List<Passage> list) => passages = list.ToArray();

        /// <summary>A plain round room, in case every roll fails. Should never be needed.</summary>
        public List<Vector2> UseFallback()
        {
            pillars = new Pillar[0];
            crack = new CrackPoint[0];
            blobs = new[] { new Blob { IsCircle = true, Radius = 20f, Cos = 1f } };
            var loop = OutlineTracer.Trace(RawShape, SearchArea());
            StoreDistances(loop);
            return loop;
        }

        static Blob RollBlob(RandomStream rng)
        {
            float angle = rng.Range(0f, Mathf.PI);
            var b = new Blob { IsCircle = rng.Value < 0.5f, Cos = Mathf.Cos(angle), Sin = Mathf.Sin(angle) };
            if (b.IsCircle) b.Radius = rng.Range(8f, 13f);
            else
            {
                b.Half = new Vector2(rng.Range(9f, 14f), rng.Range(6.5f, 9f));
                b.Corner = rng.Range(3f, 5f);
            }
            return b;
        }

        Rect SearchArea()
        {
            const float margin = BendAmount + RippleAmount + Blend + 2f;
            var min = Vector2.positiveInfinity;
            var max = Vector2.negativeInfinity;
            foreach (var b in blobs)
            {
                float r = b.Reach * 1.42f + margin;
                min = Vector2.Min(min, b.Center - Vector2.one * r);
                max = Vector2.Max(max, b.Center + Vector2.one * r);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        public static Rect Bounds(List<Vector2> points)
        {
            var min = Vector2.positiveInfinity;
            var max = Vector2.negativeInfinity;
            foreach (var p in points) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }
    }
}
