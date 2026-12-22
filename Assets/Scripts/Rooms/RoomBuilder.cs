using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Passage = SwarmRogue.RoomGeometry.Passage;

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
        public const float DoorHeight = 3.4f;
        const int DoorHalf = 3;                         // outline points (half a unit apart) to each side of the middle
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
        static readonly Color CorridorColor = new Color(0.36f, 0.33f, 0.31f);
        static readonly Color GateColor = new Color(0.30f, 0.27f, 0.26f);
        static readonly Color ExitSealColor = new Color(0.75f, 0.18f, 0.12f);
        static readonly Color EntranceSealColor = new Color(0.25f, 0.35f, 0.55f);
        static readonly Color CrackRimColor = new Color(0.45f, 0.2f, 0.12f);
        static readonly Color CrackColor = new Color(0.01f, 0.01f, 0.015f);
        static readonly Color CeilingColor = new Color(0.03f, 0.03f, 0.04f);

        // ---------- Layout ----------

        /// <summary>
        /// Rolls layouts until one passes every check. The same seed always ends on the same room.
        /// Touches no Unity objects, so it can run on another thread.
        /// </summary>
        public static Room Generate(RunRng rng)
        {
            for (int attempt = 0; attempt < MaxAttempts; attempt++)
            {
                var stream = rng.Layout(attempt);
                var shape = new RoomGeometry();
                var room = TryLayout(stream, shape, shape.RollOutline(stream), true);
                if (room == null) continue;
                return Finish(room, rng, attempt);
            }

            Debug.LogError($"Rogue Swarm: seed {rng.Seed} gave no valid room in {MaxAttempts} tries. Using a plain round one.");
            var plain = new RoomGeometry();
            var fallback = TryLayout(rng.Layout(MaxAttempts), plain, plain.UseFallback(), false);
            fallback.IsFallback = true;
            return Finish(fallback, rng, MaxAttempts);
        }

        static Room Finish(Room room, RunRng rng, int attempt)
        {
            room.Seed = rng.Seed;
            room.Number = rng.Room;
            room.Attempt = attempt;
            WorldTerrain.Prepare(room);
            return room;
        }

        static Room TryLayout(RandomStream rng, RoomGeometry shape, List<Vector2> outline, bool strict)
        {
            if (outline == null) return null;
            var room = new Room { Shape = shape, Outline = outline, Bounds = RoomGeometry.Bounds(outline) };
            if (!PlaceDoors(room, rng) && strict) return null;
            var passages = new List<Passage> { PassageOf(room.Entrance) };
            foreach (var d in room.Exits) passages.Add(PassageOf(d));
            shape.SetPassages(passages);
            room.PlayerStart = room.Entrance.Position + room.Entrance.Inward * StartFromEntrance;
            if (!PlacePillars(room, rng) && strict) return null;
            if (!PlaceSpawnPoints(room, rng) && strict) return null;
            if (!PlaceCrack(room, rng) && strict) return null;

            // Flood-fill from the player: every door and spawn point must be reachable.
            room.Flow = new FlowField(room.Bounds, shape);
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
                door.Inward = room.Shape.Inward(door.Position.x, door.Position.z);

                // Fairly flat piece of wall, with open floor in front of it.
                if (Vector3.Dot(door.Inward, InwardAt(room, i - 4)) < 0.88f || Vector3.Dot(door.Inward, InwardAt(room, i + 4)) < 0.88f) continue;
                float free = door.IsEntrance ? StartFromEntrance + 6f : 7f;
                if (room.Shape.Cast(door.Position + door.Inward * 1.5f, door.Inward, free, 0.6f) < free) continue;

                if (!CorridorFits(room, door, hasEntrance)) continue;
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

        static Passage PassageOf(RoomDoor d) => new Passage
        {
            Door = new Vector2(d.Position.x, d.Position.z),
            Out = new Vector2(-d.Inward.x, -d.Inward.z),
        };

        /// <summary>The corridor behind a door must not come out in another part of the room, or cross another corridor.</summary>
        static bool CorridorFits(Room room, RoomDoor door, bool hasEntrance)
        {
            var side = new Vector3(door.Inward.z, 0f, -door.Inward.x);
            for (float depth = 1.5f; depth <= Passage.Length + 1f; depth += 0.5f)
            {
                var middle = door.Position - door.Inward * depth;
                for (int i = -1; i <= 1; i++)
                {
                    var p = middle + side * (i * (Passage.HalfWidth + 0.5f));
                    if (room.Shape.OuterDistance(p.x, p.z) > -0.4f) return false;
                }
                if (hasEntrance && Crosses(room.Entrance, middle)) return false;
                foreach (var d in room.Exits) if (Crosses(d, middle)) return false;
            }
            return true;

            bool Crosses(RoomDoor other, Vector3 p)
            {
                for (float depth = 0f; depth <= Passage.Length + 1f; depth += 0.5f)
                    if (Flat(other.Position - other.Inward * depth, p) < Passage.HalfWidth * 2f + 1.5f) return true;
                return false;
            }
        }

        static bool PlacePillars(Room room, RandomStream rng)
        {
            var pillars = new List<RoomGeometry.Pillar>();
            int wanted = rng.Range(MinPillars, MaxPillars + 1);
            for (int tries = 0; tries < 200 && pillars.Count < wanted; tries++)
            {
                float r = rng.Range(MinPillarRadius, MaxPillarRadius);
                var p = RandomPoint(room, rng);
                if (room.Shape.Distance(p) < r + PillarGap) continue;
                bool blocked = Flat(p, room.PlayerStart) < r + 4f || Flat(p, room.Entrance.Position) < r + 4f;
                foreach (var d in room.Exits) blocked |= Flat(p, d.Position) < r + 4f;
                foreach (var o in pillars) blocked |= Vector2.Distance(o.Center, new Vector2(p.x, p.z)) < r + o.Radius + PillarGap;
                if (!blocked) pillars.Add(new RoomGeometry.Pillar { Center = new Vector2(p.x, p.z), Radius = r });
            }
            room.Shape.SetPillars(pillars);
            return pillars.Count >= MinPillars;
        }

        static bool PlaceSpawnPoints(Room room, RandomStream rng)
        {
            for (int tries = 0; tries < 300 && room.SpawnPoints.Count < MaxSpawnPoints; tries++)
            {
                var p = RandomPoint(room, rng);
                if (room.Shape.Distance(p) < 1.6f || Flat(p, room.PlayerStart) < EnemySpawner.MinPlayerDistance) continue;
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
                var points = new List<RoomGeometry.CrackPoint>();
                bool fits = true;
                for (int i = 0; i < bends; i++)
                {
                    float t = i / (bends - 1f) * 2f - 1f; // -1 to 1
                    var p = new Vector2(middle.x, middle.z) + along * (t * length / 2f) + side * rng.Range(-0.7f, 0.7f);
                    float half = Mathf.Lerp(CrackHalfWidth, 0.2f, t * t);
                    points.Add(new RoomGeometry.CrackPoint { Position = p, HalfWidth = half });
                    var at = At(p);
                    fits &= room.Shape.Distance(at) >= half + CrackGap && Flat(at, room.PlayerStart) >= 4f && Flat(at, room.Entrance.Position) >= 4f;
                    foreach (var d in room.Exits) fits &= Flat(at, d.Position) >= 4f;
                    foreach (var s in room.SpawnPoints) fits &= Flat(at, s) >= 3f;
                }
                if (!fits) continue;
                room.Shape.SetCrack(points);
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
            return room.Shape.Inward(p.x, p.y);
        }

        // ---------- Visuals ----------

        /// <summary>Builds everything you can see, under GameManager.RunRoot. RoomShape and WorldTerrain must already use this room.</summary>
        public static RoomView BuildVisuals(Room room)
        {
            var root = new GameObject("Room").transform;
            root.SetParent(GameManager.RunRoot, false);

            WorldTerrain.Build(root);
            BuildCeiling(root);

            // Walls: one ring above the doors, and below it a piece from each door to the next.
            Wall(Strip(room.Outline, true, 0f, DoorHeight, WallHeight), root);
            var indices = new List<int> { room.Entrance.OutlineIndex };
            foreach (var d in room.Exits) indices.Add(d.OutlineIndex);
            indices.Sort();
            for (int i = 0; i < indices.Count; i++)
            {
                int start = indices[i] + DoorHalf;
                int end = (i + 1 < indices.Count ? indices[i + 1] : indices[0] + room.Outline.Count) - DoorHalf;
                var piece = new List<Vector2>();
                for (int k = start; k <= end; k++) piece.Add(room.Outline[k % room.Outline.Count]);
                Wall(Strip(piece, false, 0f, WallBottom, DoorHeight), root);
            }

            foreach (var p in RoomShape.Pillars)
            {
                int n = Mathf.Max(24, Mathf.CeilToInt(p.Radius * 2f * Mathf.PI / 0.3f));
                var ring = new List<Vector2>(n);
                for (int i = 0; i < n; i++)
                {
                    float a = -i * Mathf.PI * 2f / n; // clockwise, so the room is on the left here too
                    ring.Add(p.Center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * p.Radius);
                }
                Prims.MakeMesh("Pillar", Strip(ring, true, 0f, WallBottom, WallHeight), PillarColor, WallShade(), root);
            }

            if (RoomShape.Crack.Count > 0)
            {
                // A black shape just above the floor. Whoever sinks through it disappears, like in a real hole.
                BuildCrack("CrackRim", 0.18f, 0.05f, CrackRimColor, root).sortingOrder = 1;
                BuildCrack("Crack", 0f, 0.06f, CrackColor, root).sortingOrder = 2;
            }

            var view = new RoomView { Root = root, Doors = new RoomView.Door[room.Exits.Count + 1] };
            view.Doors[0] = BuildDoor(room, room.Entrance, root);
            for (int i = 0; i < room.Exits.Count; i++) view.Doors[i + 1] = BuildDoor(room, room.Exits[i], root);
            return view;
        }

        static void Wall(Mesh mesh, Transform root) =>
            Prims.MakeMesh("Wall", mesh, WallColor, WallShade(), root).GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off; // a closed room would be all shadow

        static RoomView.Door BuildDoor(Room room, RoomDoor door, Transform root)
        {
            var parent = new GameObject(door.IsEntrance ? "Entrance (sealed)" : "Exit (sealed)").transform;
            parent.SetParent(root, false);

            // The seal follows the curve of the wall, just in front of it.
            var points = new List<Vector2>();
            for (int i = -DoorHalf; i <= DoorHalf; i++) points.Add(room.Outline[(door.OutlineIndex + i + room.Outline.Count) % room.Outline.Count]);
            var seal = Prims.MakeMesh("Seal", Strip(points, false, 0.08f, WallBottom, DoorHeight), Color.white, null, parent);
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

            // The corridor behind it. Both kinds look the same from inside, or the swap would show.
            var corridor = new GameObject("Corridor").transform;
            corridor.SetParent(parent, false);
            corridor.SetPositionAndRotation(door.Position, Quaternion.LookRotation(-door.Inward));
            Prims.MakeMesh("Walls", CorridorMesh(false), CorridorColor, null, corridor).GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            var floorMesh = Prims.MakeMesh("Floor", CorridorMesh(true), CorridorColor, null, corridor).GetComponent<Renderer>();
            floorMesh.shadowCastingMode = ShadowCastingMode.Off;
            return new RoomView.Door
            {
                Seal = SlidingDoor.Add(seal, false),
                NearGate = Gate(corridor, Passage.GateDepth, !door.IsEntrance),
                FarGate = Gate(corridor, Passage.Length - Passage.GateDepth, false),
            };
        }

        static SlidingDoor Gate(Transform corridor, float depth, bool open)
        {
            var holder = new GameObject("Gate");
            holder.transform.SetParent(corridor, false);
            holder.transform.localPosition = new Vector3(0f, 0f, depth);
            var slab = Prims.Make(PrimitiveType.Cube, "Slab", GateColor, holder.transform);
            slab.transform.localPosition = new Vector3(0f, DoorHeight / 2f, 0f);
            slab.transform.localScale = new Vector3(Passage.HalfWidth * 2f, DoorHeight, 0.16f);
            slab.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            return SlidingDoor.Add(holder, open);
        }

        /// <summary>The inside of a corridor, along +z from the door: walls and ceiling, or just the floor.</summary>
        static Mesh CorridorMesh(bool floor)
        {
            const float w = Passage.HalfWidth, h = DoorHeight, from = -0.3f, to = Passage.Length;
            var verts = new List<Vector3>();
            var tris = new List<int>();
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d) // clockwise seen from inside
            {
                int n = verts.Count;
                verts.AddRange(new[] { a, b, c, d });
                tris.AddRange(new[] { n, n + 1, n + 2, n, n + 2, n + 3 });
            }
            if (floor) Quad(new Vector3(-w, 0.015f, from), new Vector3(-w, 0.015f, to), new Vector3(w, 0.015f, to), new Vector3(w, 0.015f, from));
            else
            {
                Quad(new Vector3(-w, 0f, from), new Vector3(-w, h, from), new Vector3(-w, h, to), new Vector3(-w, 0f, to));
                Quad(new Vector3(w, 0f, to), new Vector3(w, h, to), new Vector3(w, h, from), new Vector3(w, 0f, from));
                Quad(new Vector3(-w, h, to), new Vector3(-w, h, from), new Vector3(w, h, from), new Vector3(w, h, to));
            }
            var mesh = new Mesh { name = "Corridor" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Floating text above a door that says what is behind it.</summary>
        public static void BuildSign(RoomDoor door, DoorOffer offer, Transform root)
        {
            var go = new GameObject("DoorSign");
            go.transform.SetParent(root, false);
            go.transform.SetPositionAndRotation(door.Position + door.Inward * 0.5f + Vector3.up * (DoorHeight + 0.5f), Quaternion.LookRotation(-door.Inward));
            var text = go.AddComponent<TextMesh>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.GetComponent<MeshRenderer>().sharedMaterial = text.font.material;
            text.anchor = TextAnchor.LowerCenter;
            text.alignment = TextAlignment.Center;
            text.fontSize = 72;
            text.characterSize = 0.07f;
            text.color = offer.Color;
            text.text = $"{offer.Type.ToString().ToUpper()}\n{offer.RewardText}\n{offer.DangerText}";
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
        static Mesh Strip(List<Vector2> line, bool closed, float inset, float bottom, float top)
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
                verts[i * 2] = new Vector3(x, bottom, z);
                verts[i * 2 + 1] = new Vector3(x, top, z);
                normals[i * 2] = normals[i * 2 + 1] = inward;
                uvs[i * 2] = new Vector2(i, Mathf.InverseLerp(WallBottom, WallHeight, bottom));
                uvs[i * 2 + 1] = new Vector2(i, Mathf.InverseLerp(WallBottom, WallHeight, top));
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
