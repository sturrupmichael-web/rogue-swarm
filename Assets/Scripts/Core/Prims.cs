using System.Collections.Generic;
using UnityEngine;

namespace SwarmRogue
{
    /// <summary>
    /// Makes colored primitive shapes for the gray-box. One shared material per color,
    /// so hundreds of enemies batch together. Colliders are removed: all hit checks are distance-based.
    /// </summary>
    public static class Prims
    {
        static readonly Dictionary<Color, Material> Cache = new Dictionary<Color, Material>();

        public static GameObject Make(PrimitiveType type, string name, Color color, Transform parent = null)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            var col = go.GetComponent<Collider>();
            if (col != null) Object.Destroy(col);
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = Mat(r.sharedMaterial, color);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            if (parent == null) parent = GameManager.RunRoot;
            if (parent != null) go.transform.SetParent(parent, false);
            return go;
        }

        static Material Mat(Material baseMat, Color c)
        {
            if (!Cache.TryGetValue(c, out var m) || m == null)
            {
                m = new Material(baseMat) { color = c, enableInstancing = true };
                Cache[c] = m;
            }
            return m;
        }
    }
}
