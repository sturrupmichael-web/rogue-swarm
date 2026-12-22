using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SwarmRogue
{
    /// <summary>
    /// Makes colored primitive shapes for the gray-box. One shared material per color,
    /// so hundreds of enemies batch together. Colliders are removed: all hit checks are distance-based.
    /// </summary>
    public static class Prims
    {
        static readonly Dictionary<Color, Material> Cache = new Dictionary<Color, Material>();
        static readonly Dictionary<Color, Material> GlowCache = new Dictionary<Color, Material>();

        public static GameObject Make(PrimitiveType type, string name, Color color, Transform parent = null)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            var col = go.GetComponent<Collider>();
            if (col != null) Object.Destroy(col);
            var r = go.GetComponent<Renderer>();
            SetColor(r, color);
            r.shadowCastingMode = ShadowCastingMode.On;
            if (parent == null) parent = GameManager.RunRoot;
            if (parent != null) go.transform.SetParent(parent, false);
            return go;
        }

        /// <summary>Like Make, but unlit so it looks like it glows, and it casts no shadow.</summary>
        public static GameObject MakeGlow(PrimitiveType type, string name, Color color, Transform parent = null)
        {
            var go = Make(type, name, Color.white, parent);
            SetGlow(go.GetComponent<Renderer>(), color);
            return go;
        }

        /// <summary>
        /// An object showing a generated mesh. The mesh, a private copy of the material and the optional
        /// texture are destroyed together with the object.
        /// </summary>
        public static GameObject MakeMesh(string name, Mesh mesh, Color color, Texture2D texture = null, Transform parent = null)
        {
            var go = Make(PrimitiveType.Quad, name, Color.white, parent);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>();
            var mat = new Material(r.sharedMaterial) { color = color, mainTexture = texture };
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.1f);
            r.sharedMaterial = mat;
            OwnedAssets.Add(go, mesh, mat);
            if (texture != null) OwnedAssets.Add(go, texture);
            return go;
        }

        public static void SetColor(Renderer r, Color c)
        {
            if (!Cache.TryGetValue(c, out var m) || m == null)
            {
                m = new Material(r.sharedMaterial) { color = c, enableInstancing = true };
                Cache[c] = m;
            }
            r.sharedMaterial = m;
        }

        public static void SetGlow(Renderer r, Color c)
        {
            if (!GlowCache.TryGetValue(c, out var m) || m == null)
            {
                // Unlit, and Unity always includes it in builds.
                m = new Material(Shader.Find("Sprites/Default")) { color = c };
                GlowCache[c] = m;
            }
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
    }
}
