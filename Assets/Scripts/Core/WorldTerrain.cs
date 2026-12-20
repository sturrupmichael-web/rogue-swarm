using UnityEngine;

namespace SwarmRogue
{
    /// <summary>
    /// Rolling hills for the gray-box. Height() is the single source of truth: the ground mesh,
    /// the player, enemies, rocks and gems all ask it where the ground is.
    /// </summary>
    public static class WorldTerrain
    {
        public const float Size = 300f;          // world units, centered on 0,0
        public const float HalfSize = Size / 2f;
        const int Segments = 150;                // 2-unit grid

        // Shape of the hills. Tweak these to change the landscape.
        const float HillScale = 0.018f;          // lower = wider hills
        const float HillHeight = 14f;            // tallest hill to deepest valley
        const float BumpScale = 0.08f;
        const float BumpHeight = 2.5f;
        const float Seed = 37.2f;

        public static float Height(float x, float z)
        {
            float hills = Mathf.PerlinNoise(x * HillScale + Seed, z * HillScale + Seed * 2f) - 0.5f;
            float bumps = Mathf.PerlinNoise(x * BumpScale + Seed * 3f, z * BumpScale + Seed) - 0.5f;
            return hills * HillHeight + bumps * BumpHeight;
        }

        public static Vector3 OnGround(Vector3 p, float lift = 0f) => new Vector3(p.x, Height(p.x, p.z) + lift, p.z);

        /// <summary>Builds the ground mesh, colored by height (valleys dark green, hilltops brown/stone).</summary>
        public static GameObject Build()
        {
            int n = Segments + 1;
            var verts = new Vector3[n * n];
            var uvs = new Vector2[n * n];
            float step = Size / Segments;
            for (int iz = 0; iz < n; iz++)
            for (int ix = 0; ix < n; ix++)
            {
                float x = -HalfSize + ix * step, z = -HalfSize + iz * step;
                int i = iz * n + ix;
                verts[i] = new Vector3(x, Height(x, z), z);
                uvs[i] = new Vector2(ix / (float)Segments, iz / (float)Segments);
            }

            var tris = new int[Segments * Segments * 6];
            int t = 0;
            for (int iz = 0; iz < Segments; iz++)
            for (int ix = 0; ix < Segments; ix++)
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

            var go = Prims.Make(PrimitiveType.Plane, "Ground", Color.white);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = new Material(r.sharedMaterial) { color = Color.white, mainTexture = ColorMap() };
            r.receiveShadows = true;
            return go;
        }

        static Texture2D ColorMap()
        {
            const int res = 256;
            var tex = new Texture2D(res, res, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color[res * res];
            var low = new Color(0.17f, 0.26f, 0.14f);
            var mid = new Color(0.27f, 0.36f, 0.2f);
            var high = new Color(0.42f, 0.38f, 0.3f);
            float half = HillHeight * 0.5f + BumpHeight * 0.5f;
            for (int y = 0; y < res; y++)
            for (int x = 0; x < res; x++)
            {
                float wx = -HalfSize + x / (res - 1f) * Size, wz = -HalfSize + y / (res - 1f) * Size;
                float h = Mathf.InverseLerp(-half, half, Height(wx, wz));
                var c = h < 0.5f ? Color.Lerp(low, mid, h * 2f) : Color.Lerp(mid, high, (h - 0.5f) * 2f);
                float speckle = (Mathf.PerlinNoise(wx * 0.6f, wz * 0.6f) - 0.5f) * 0.06f;
                px[y * res + x] = new Color(c.r + speckle, c.g + speckle, c.b + speckle);
            }
            tex.SetPixels(px);
            tex.Apply(true);
            return tex;
        }
    }
}
