using UnityEngine;

namespace SwarmRogue
{
    /// <summary>
    /// The gently uneven floor of the room. Height() is the single source of truth: the floor mesh,
    /// the player, enemies and gems all ask it where the ground is.
    /// </summary>
    public static class WorldTerrain
    {
        // Shape of the floor. Tweak these to make it flatter or rougher.
        const float HillScale = 0.06f;           // lower = wider swells
        const float HillHeight = 0.9f;           // highest to lowest point
        const float BumpScale = 0.25f;
        const float BumpHeight = 0.12f;
        const float Margin = 2f;                 // floor continues this far behind the walls
        const float Step = 1f;                   // size of the mesh grid

        static Room room;

        /// <summary>The floor is a square of twice this size, centered on 0,0.</summary>
        public static float HalfSize => room.FloorHalfSize;

        /// <summary>Uses this room's floor from now on. Call together with changing RoomShape.Current.</summary>
        public static void SetRoom(Room next) => room = next;

        public static float Height(float x, float z)
        {
            if (room == null) return 0f;
            float seed = room.FloorNoise;
            float hills = Mathf.PerlinNoise(x * HillScale + seed, z * HillScale + seed * 2f) - 0.5f;
            float bumps = Mathf.PerlinNoise(x * BumpScale + seed * 3f, z * BumpScale + seed) - 0.5f;
            return (hills * HillHeight + bumps * BumpHeight) * room.Shape.Unevenness(x, z);
        }

        /// <summary>Works out the floor's size and colors. The slow part of a new room, and safe to run on another thread.</summary>
        public static void Prepare(Room r)
        {
            var b = r.Bounds;
            float half = Mathf.Max(b.xMax, -b.xMin, Mathf.Max(b.yMax, -b.yMin));
            foreach (var p in r.Shape.Passages)
            {
                var end = p.Door + p.Out * RoomGeometry.Passage.Length;
                half = Mathf.Max(half, Mathf.Abs(end.x), Mathf.Abs(end.y));
            }
            r.FloorHalfSize = Mathf.Ceil(half + Margin);
            r.FloorNoise = 30f + (r.Seed % 1000 + r.Number * 137 % 1000) * 0.37f;
            r.FloorColors = Colors(r);
        }

        public static Vector3 OnGround(Vector3 p, float lift = 0f) => new Vector3(p.x, Height(p.x, p.z) + lift, p.z);

        /// <summary>Builds the floor mesh, darker near walls and pillars.</summary>
        public static GameObject Build(Transform parent)
        {
            int segments = Mathf.RoundToInt(room.FloorHalfSize * 2f / Step), n = segments + 1;
            var verts = new Vector3[n * n];
            var uvs = new Vector2[n * n];
            for (int iz = 0; iz < n; iz++)
            for (int ix = 0; ix < n; ix++)
            {
                float x = -room.FloorHalfSize + ix * Step, z = -room.FloorHalfSize + iz * Step;
                int i = iz * n + ix;
                verts[i] = new Vector3(x, Height(x, z), z);
                uvs[i] = new Vector2(ix / (float)segments, iz / (float)segments);
            }

            var tris = new int[segments * segments * 6];
            int t = 0;
            for (int iz = 0; iz < segments; iz++)
            for (int ix = 0; ix < segments; ix++)
            {
                int a = iz * n + ix, b = a + 1, c = a + n, d = c + 1;
                tris[t++] = a; tris[t++] = c; tris[t++] = b;
                tris[t++] = b; tris[t++] = c; tris[t++] = d;
            }

            var mesh = new Mesh { name = "TerrainMesh" };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            return Prims.MakeMesh("Floor", mesh, Color.white, ColorMap(), parent);
        }

        const int ColorRes = 256;

        static Texture2D ColorMap()
        {
            var tex = new Texture2D(ColorRes, ColorRes, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            tex.SetPixels32(room.FloorColors);
            tex.Apply(true, true);
            return tex;
        }

        static Color32[] Colors(Room r)
        {
            var px = new Color32[ColorRes * ColorRes];
            var dark = new Color(0.16f, 0.15f, 0.15f);
            var light = new Color(0.42f, 0.38f, 0.34f);
            float half = r.FloorHalfSize, seed = r.FloorNoise;
            for (int y = 0; y < ColorRes; y++)
            for (int x = 0; x < ColorRes; x++)
            {
                float wx = -half + x / (ColorRes - 1f) * half * 2f, wz = -half + y / (ColorRes - 1f) * half * 2f;
                var c = Color.Lerp(dark, light, Mathf.SmoothStep(0f, 1f, r.Shape.FloorDistance(wx, wz) / 3f));
                float speckle = (Mathf.PerlinNoise(wx * 0.6f + seed, wz * 0.6f) - 0.5f) * 0.12f
                              + (Mathf.PerlinNoise(wx * 2.3f, wz * 2.3f + seed) - 0.5f) * 0.05f;
                px[y * ColorRes + x] = new Color(c.r + speckle, c.g + speckle, c.b + speckle, 1f);
            }
            return px;
        }
    }
}
