using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SwarmRogue
{
    /// <summary>
    /// Generates a room layout from the run's seed, checks that every door can be reached,
    /// and builds the curved walls, pillars, sealed doors, floor and ceiling at the world origin.
    /// </summary>
    public static class RoomBuilder
    {
        // ---- Tuning ----
        public const float WallHeight = 10f;            // taller than the camera can climb
        const float WallBottom = -2f;                   // sunk below the uneven floor
        const int MinPillars = 2, MaxPillars = 5;
        const float MinPillarRadius = 1.2f, MaxPillarRadius = 2.3f;
        const float PillarGap = 2.6f;                   // free space around every pillar
        const float DoorWidth = 3.2f, DoorHeight = 3.4f;
        const float DoorSpacing = 9f;                   // between any two doors
        const float EntranceSpacing = 14f;              // from the entrance to any exit
        const float StartFromEntrance = 6f;             // the player begins this far inside
        const int MaxSpawnPoints = 6;
        const float SpawnPointSpacing = 7f;
        const float CrackMinLength = 7f, CrackMaxLength = 10f;
        const float CrackHalfWidth = 0.8f;              // in the middle; it narrows toward both ends
        const float CrackGap = 2f;                      // free floor all around it, so enemies can walk past
        const int MaxAttempts = 200;

        static readonly Color WallColor = new Color(0.52f, 0.47f, 0.43f);
        static readonly Color PillarColor = new Color(0.60f, 0.53f, 0.45f);
        static readonly Color FrameColor = new Color(0.25f, 0.22f, 0.22f);
        static readonly Color ExitSealColor = new Color(0.75f, 0.18f, 0.12f);
        static readonly Color EntranceSealColor = new Color(0.25f, 0.35f, 0.55f);
        static readonly Color CrackRimColor = new Color(0.45f, 0.2f, 0.12f);
        static readonly Color CrackColor = new Color(0.01f, 0.01f, 0.015f);
        static readonly Color CeilingColor = new Color(0.03f, 0.03f, 0.04f);

        // ---------- Layout ----------

        /// <summary>Rolls layouts until one passes every check. The same seed always ends on the same room.</summary>
        public static Room Generate(RunRng rng)
        {
            for (int attempt = 0; attempt < MaxAttempts; attempt++)
            {
                var stream = rng.Layout(attempt);
                var room = TryLayout(stream, RoomShape.RollOutline(stream), true);
                if (room == null) continue;
                room.Seed = rng.Seed;
                room.Attempt = attempt;
                return room;
            }

            Debug.LogError($"Rogue Swarm: seed {rng.Seed} gave no valid room in {MaxAttempts} tries. Using a plain round one.");
            var fallback = TryLayout(rng.Layout(MaxAttempts), RoomShape.UseFallback(), false);
            fallback.Seed = rng.Seed;
            fallback.Attempt = MaxAttempts;
            fallback.IsFallback = true;
            return fallback;
        }

        static Room TryLayout(RandomStream rng, List<Vector2> outline, bool strict)
        {
            if (outline == null) return null;
            var room = new Room { Outline = outline, Bounds = RoomShape.Bounds(outline) };
            if (!PlaceDoors(room, rng) && strict) return null;
            room.PlayerStart = room.Entrance.Position + room.Entrance.Inward * StartFromEntrance;
            if (!PlacePillars(room, rng) && strict) return null;
            if (!PlaceSpawnPoints(room, rng) && strict) return null;
            if (!PlaceCrack(room, rng) && strict) return null;

            // Flood-fill from the player: every door and spawn point must be reachable.
            room.Flow = new FlowField(room.Bounds);
            room.Flow.Rebuild(room.PlayerStart);
            if (!strict) return room;
            if (!room.Flow.CanReach(InFrontOf(room.Entrance))) return null;
            foreach (var d in room.Exits) if (!room.Flow.CanReach(InFrontOf(d))) return null;
            foreach (var s in room.SpawnPoints) if (!room.Flow.CanReach(s)) return null;
            return room;
        }

        public static Vector3 InFrontOf(RoomDoor d) => d.Position + d.Inward * 1.2f;

        static bool PlaceDoors(Room room, RandomStream rng)
        {
            int wanted = rng.Range(2, 4);
            bool hasEntrance = false;
            for (int tries = 0; tries < 300 && room.Exits.Count < wanted; tries++)
            {
                int i = rng.Range(0, room.Outline.Count);
                var door = new RoomDoor { OutlineIndex = i, IsEntrance = !hasEntrance };
                door.Position = At(room.Outline[i]);
                door.Inward = RoomShape.Inward(door.Position.x, door.Position.z);

                // Fairly flat piece of wall, with open floor in front of it.
                if (Vector3.Dot(door.Inward, InwardAt(room, i - 4)) < 0.88f || Vector3.Dot(door.Inward, InwardAt(room, i + 4)) < 0.88f) continue;
                float free = door.IsEntrance ? StartFromEntrance + 6f : 7f;
                if (RoomShape.Cast(door.Position + door.Inward * 1.5f, door.Inward, free, 0.6f) < free) continue;

                if (!hasEntrance)
                {
                    room.Entrance = door;
                    hasEntrance = true;
                    continue;
                }
                if (Flat(door.Position, room.Entrance.Position) < EntranceSpacing) continue;
                bool crowded = false;
                foreach (var other in room.Exits) crowded |= Flat(door.Position, other.Position) < DoorSpacing;
                if (!crowded) room.Exits.Add(door);
            }
            return room.Exits.Count >= 2;
        }

        static bool PlacePillars(Room room, RandomStream rng)
        {
            var pillars = new List<RoomShape.Pillar>();
            int wanted = rng.Range(MinPillars, MaxPillars + 1);
            for (int tries = 0; tries < 200 && pillars.Count < wanted; tries++)
            {
                float r = rng.Range(MinPillarRadius, MaxPillarRadius);
                var p = RandomPoint(room, rng);
                if (RoomShape.Distance(p) < r + PillarGap) continue;
                bool blocked = Flat(p, room.PlayerStart) < r + 4f || Flat(p, room.Entrance.Position) < r + 4f;
                foreach (var d in room.Exits) blocked |= Flat(p, d.Position) < r + 4f;
                foreach (var o in pillars) blocked |= Vector2.Distance(o.Center, new Vector2(p.x, p.z)) < r + o.Radius + PillarGap;
                if (!blocked) pillars.Add(new RoomShape.Pillar { Center = new Vector2(p.x, p.z), Radius = r });
            }
            RoomShape.SetPillars(pillars);
            return pillars.Count >= MinPillars;
        }

        static bool PlaceSpawnPoints(Room room, RandomStream rng)
        {
            for (int tries = 0; tries < 300 && room.SpawnPoints.Count < MaxSpawnPoints; tries++)
            {
                var p = RandomPoint(room, rng);
                if (RoomShape.Distance(p) < 1.6f || Flat(p, room.PlayerStart) < EnemySpawner.MinPlayerDistance) continue;
                bool crowded = false;
                foreach (var o in room.SpawnPoints) crowded |= Flat(o, p) < SpawnPointSpacing;
                if (!crowded) room.SpawnPoints.Add(p);
            }

            // Two points this far apart guarantee one is always usable, wherever the player stands.
            float widest = 0f;
            foreach (var a in room.SpawnPoints)
            foreach (var b in room.SpawnPoints) widest = Mathf.Max(widest, Flat(a, b));
            return widest >= 2f * (EnemySpawner.MinPlayerDistance + EnemySpawner.SpawnScatter);
        }

        /// <summary>One jagged crack across open floor, with room to walk around both ends.</summary>
        static bool PlaceCrack(Room room, RandomStream rng)
        {
            const int bends = 5;
            for (int tries = 0; tries < 300; tries++)
            {
                var middle = RandomPoint(room, rng);
                float angle = rng.Range(0f, Mathf.PI), length = rng.Range(CrackMinLength, CrackMaxLength);
                var along = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                var side = new Vector2(-along.y, along.x);
                var points = new List<RoomShape.CrackPoint>();
                bool fits = true;
                for (int i = 0; i < bends; i++)
                {
                    float t = i / (bends - 1f) * 2f - 1f; // -1 to 1
                    var p = new Vector2(middle.x, middle.z) + along * (t * length / 2f) + side * rng.Range(-0.7f, 0.7f);
                    float half = Mathf.Lerp(CrackHalfWidth, 0.2f, t * t);
                    points.Add(new RoomShape.CrackPoint { Position = p, HalfWidth = half });
                    var at = At(p);
                    fits &= RoomShape.Distance(at) >= half + CrackGap && Flat(at, room.PlayerStart) >= 4f && Flat(at, room.Entrance.Position) >= 4f;
                    foreach (var d in room.Exits) fits &= Flat(at, d.Position) >= 4f;
                    foreach (var s in room.SpawnPoints) fits &= Flat(at, s) >= 3f;
                }
                if (!fits) continue;
                RoomShape.SetCrack(points);
                return true;
            }
            return false;
        }

        static Vector3 RandomPoint(Room room, RandomStream rng) =>
            new Vector3(rng.Range(room.Bounds.xMin, room.Bounds.xMax), 0f, rng.Range(room.Bounds.yMin, room.Bounds.yMax));

        static Vector3 At(Vector2 p) => new Vector3(p.x, 0f, p.y);
        static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        static Vector3 InwardAt(Room room, int i)
        {
            var p = room.Outline[(i + room.Outline.Count) % room.Outline.Count];
            return RoomShape.Inward(p.x, p.y);
        }

        // ---------- Visuals ----------

        /// <summary>Builds everything you can see, under GameManager.RunRoot.</summary>
        public static void BuildVisuals(Room room)
        {
            var root = new GameObject("Room").transform;
            root.SetParent(GameManager.RunRoot, false);

            WorldTerrain.Build(root);
            BuildCeiling(root);

            var walls = Prims.MakeMesh("Walls", Strip(room.Outline, true, 0f, WallHeight), WallColor, WallShade(), root);
            walls.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off; // a closed room would be all shadow

            foreach (var p in RoomShape.Pillars)
            {
                int n = Mathf.Max(24, Mathf.CeilToInt(p.Radius * 2f * Mathf.PI / 0.3f));
                var ring = new List<Vector2>(n);
                for (int i = 0; i < n; i++)
                {
                    float a = -i * Mathf.PI * 2f / n; // clockwise, so the room is on the left here too
                    ring.Add(p.Center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * p.Radius);
                }
                Prims.MakeMesh("Pillar", Strip(ring, true, 0f, WallHeight), PillarColor, WallShade(), root);
            }

            if (RoomShape.Crack.Count > 0)
            {
                // A black shape just above the floor. Whoever sinks through it disappears, like in a real hole.
                BuildCrack("CrackRim", 0.18f, 0.05f, CrackRimColor, root).sortingOrder = 1;
                BuildCrack("Crack", 0f, 0.06f, CrackColor, root).sortingOrder = 2;
            }

            BuildDoor(room, room.Entrance, root);
            foreach (var d in room.Exits) BuildDoor(room, d, root);
        }

        static void BuildDoor(Room room, RoomDoor door, Transform root)
        {
            var parent = new GameObject(door.IsEntrance ? "Entrance (sealed)" : "Exit (sealed)").transform;
            parent.SetParent(root, false);

            // The seal follows the curve of the wall, just in front of it.
            int half = Mathf.RoundToInt(DoorWidth / 2f / 0.5f);
            var points = new List<Vector2>();
            for (int i = -half; i <= half; i++) points.Add(room.Outline[(door.OutlineIndex + i + room.Outline.Count) % room.Outline.Count]);
            var seal = Prims.MakeMesh("Seal", Strip(points, false, 0.08f, DoorHeight), Color.white, null, parent);
            Prims.SetGlow(seal.GetComponent<Renderer>(), door.IsEntrance ? EntranceSealColor : ExitSealColor);

            Vector3 a = At(points[0]), b = At(points[points.Count - 1]);
            float floor = WorldTerrain.Height(door.Position.x, door.Position.z);
            var along = Quaternion.LookRotation(door.Inward);
            foreach (var end in new[] { a, b })
            {
                var post = Prims.Make(PrimitiveType.Cube, "Post", FrameColor, parent);
                post.transform.SetPositionAndRotation(end + Vector3.up * (floor + DoorHeight / 2f - 0.5f), along);
                post.transform.localScale = new Vector3(0.4f, DoorHeight + 1f, 0.5f);
                post.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off; // the sun shines through the wall behind it
            }
            var lintel = Prims.Make(PrimitiveType.Cube, "Lintel", FrameColor, parent);
            lintel.transform.SetPositionAndRotation((a + b) / 2f + Vector3.up * (floor + DoorHeight), along);
            lintel.transform.localScale = new Vector3(Vector3.Distance(a, b) + 0.4f, 0.45f, 0.5f);
            lintel.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        static Renderer BuildCrack(string name, float grow, float lift, Color color, Transform root)
        {
            const int perPiece = 8;
            var crack = RoomShape.Crack;
            var verts = new List<Vector3>();
            var tris = new List<int>();
            for (int i = 0; i < crack.Count - 1; i++)
            for (int s = i == 0 ? 0 : 1; s <= perPiece; s++)
            {
                float t = s / (float)perPiece;
                var p = Vector2.Lerp(crack[i].Position, crack[i + 1].Position, t);
                // Turn gradually between pieces, so the edges don't fold over at a bend.
                Vector2 here = Direction(i, i + 1), before = i > 0 ? Direction(i - 1, i) : here;
                Vector2 after = i < crack.Count - 2 ? Direction(i + 1, i + 2) : here;
                var dir = t < 0.5f ? Vector2.Lerp((before + here) / 2f, here, t * 2f) : Vector2.Lerp(here, (here + after) / 2f, t * 2f - 1f);
                var side = new Vector2(-dir.y, dir.x).normalized * (Mathf.Lerp(crack[i].HalfWidth, crack[i + 1].HalfWidth, t) + grow);
                foreach (var q in new[] { p + side, p, p - side }) verts.Add(WorldTerrain.OnGround(At(q), lift));
                int n = verts.Count;
                if (n < 6) continue;
                foreach (int k in new[] { n - 6, n - 5 })
                {
                    tris.Add(k); tris.Add(k + 3); tris.Add(k + 4);
                    tris.Add(k); tris.Add(k + 4); tris.Add(k + 1);
                }
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            var r = Prims.MakeMesh(name, mesh, Color.white, null, root).GetComponent<Renderer>();
            Prims.SetGlow(r, color);
            return r;

            Vector2 Direction(int a, int b) => (crack[b].Position - crack[a].Position).normalized;
        }

        static void BuildCeiling(Transform root)
        {
            float s = WorldTerrain.HalfSize;
            var mesh = new Mesh { name = "Ceiling" };
            mesh.vertices = new[]
            {
                new Vector3(-s, WallHeight, -s), new Vector3(s, WallHeight, -s),
                new Vector3(-s, WallHeight, s), new Vector3(s, WallHeight, s),
            };
            mesh.triangles = new[] { 0, 1, 2, 1, 3, 2 }; // faces down
            mesh.RecalculateNormals();
            var go = Prims.MakeMesh("Ceiling", mesh, Color.white, null, root);
            Prims.SetGlow(go.GetComponent<Renderer>(), CeilingColor); // unlit, casts no shadow
        }

        /// <summary>
        /// Extrudes a line on the floor straight up into a wall, visible from the line's left side.
        /// Normals come from RoomShape, so curves are lit smoothly.
        /// </summary>
        static Mesh Strip(List<Vector2> line, bool closed, float inset, float top)
        {
            int n = line.Count, columns = closed ? n + 1 : n;
            var verts = new Vector3[columns * 2];
            var normals = new Vector3[columns * 2];
            var uvs = new Vector2[columns * 2];
            for (int i = 0; i < columns; i++)
            {
                var p = line[i % n];
                var inward = RoomShape.Inward(p.x, p.y);
                float x = p.x + inward.x * inset, z = p.y + inward.z * inset;
                verts[i * 2] = new Vector3(x, WallBottom, z);
                verts[i * 2 + 1] = new Vector3(x, top, z);
                normals[i * 2] = normals[i * 2 + 1] = inward;
                uvs[i * 2] = new Vector2(i, 0f);
                uvs[i * 2 + 1] = new Vector2(i, 1f);
            }

            var tris = new int[(columns - 1) * 6];
            for (int i = 0, t = 0; i < columns - 1; i++)
            {
                int low = i * 2, high = low + 1, lowNext = low + 2, highNext = low + 3;
                tris[t++] = low; tris[t++] = lowNext; tris[t++] = highNext;
                tris[t++] = low; tris[t++] = highNext; tris[t++] = high;
            }

            var mesh = new Mesh { name = "WallStrip" };
            mesh.vertices = verts;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Walls fade into darkness toward the ceiling.</summary>
        static Texture2D WallShade()
        {
            const int res = 32;
            var tex = new Texture2D(1, res, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < res; y++)
            {
                float height = Mathf.Lerp(WallBottom, WallHeight, y / (res - 1f));
                float light = Mathf.Lerp(1f, 0.1f, Mathf.InverseLerp(3f, WallHeight, height));
                tex.SetPixel(0, y, new Color(light, light, light));
            }
            tex.Apply(false);
            return tex;
        }
    }
}
