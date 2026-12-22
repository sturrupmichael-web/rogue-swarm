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

        /// <summary>The floor is a square of twice this size, centered on 0,0.</summary>
        public static float HalfSize { get; private set; } = 25f;
        static float seed = 37.2f;

        /// <summary>Sizes the floor to a room and gives it that room's own bumps. Call before Height().</summary>
        public static void SetRoom(Room room)
        {
            var b = room.Bounds;
            HalfSize = Mathf.Ceil(Mathf.Max(b.xMax, -b.xMin, Mathf.Max(b.yMax, -b.yMin)) + Margin);
            seed = 30f + room.Seed % 1000 * 0.37f;
        }

        public static float Height(float x, float z)
        {
            float hills = Mathf.PerlinNoise(x * HillScale + seed, z * HillScale + seed * 2f) - 0.5f;
            float bumps = Mathf.PerlinNoise(x * BumpScale + seed * 3f, z * BumpScale + seed) - 0.5f;
            return hills * HillHeight + bumps * BumpHeight;
        }

        public static Vector3 OnGround(Vector3 p, float lift = 0f) => new Vector3(p.x, Height(p.x, p.z) + lift, p.z);

        /// <summary>Builds the floor mesh, darker near walls and pillars.</summary>
        public static GameObject Build(Transform parent)
        {
            int segments = Mathf.RoundToInt(HalfSize * 2f / Step), n = segments + 1;
            var verts = new Vector3[n * n];
            var uvs = new Vector2[n * n];
            for (int iz = 0; iz < n; iz++)
            for (int ix = 0; ix < n; ix++)
            {
                float x = -HalfSize + ix * Step, z = -HalfSize + iz * Step;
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

        static Texture2D ColorMap()
        {
            const int res = 256;
            var tex = new Texture2D(res, res, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color[res * res];
            var dark = new Color(0.16f, 0.15f, 0.15f);
            var light = new Color(0.42f, 0.38f, 0.34f);
            for (int y = 0; y < res; y++)
            for (int x = 0; x < res; x++)
            {
                float wx = -HalfSize + x / (res - 1f) * HalfSize * 2f, wz = -HalfSize + y / (res - 1f) * HalfSize * 2f;
                var c = Color.Lerp(dark, light, Mathf.SmoothStep(0f, 1f, RoomShape.Distance(wx, wz) / 3f));
                float speckle = (Mathf.PerlinNoise(wx * 0.6f + seed, wz * 0.6f) - 0.5f) * 0.12f
                              + (Mathf.PerlinNoise(wx * 2.3f, wz * 2.3f + seed) - 0.5f) * 0.05f;
                px[y * res + x] = new Color(c.r + speckle, c.g + speckle, c.b + speckle);
            }
            tex.SetPixels(px);
            tex.Apply(true);
            return tex;
        }
    }
}
