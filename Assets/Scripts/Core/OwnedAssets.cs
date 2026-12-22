using System.Collections.Generic;
using UnityEngine;

namespace SwarmRogue
{
    /// <summary>
    /// Destroys generated meshes, materials and textures together with their object.
    /// Unity doesn't do that by itself, so without this every rebuilt room would leak memory.
    /// </summary>
    public class OwnedAssets : MonoBehaviour
    {
        readonly List<Object> assets = new List<Object>();

        public static void Add(GameObject owner, params Object[] items)
        {
            var o = owner.GetComponent<OwnedAssets>();
            if (o == null) o = owner.AddComponent<OwnedAssets>();
            o.assets.AddRange(items);
        }

        void OnDestroy()
        {
            foreach (var a in assets) if (a != null) Destroy(a);
        }
    }
}
