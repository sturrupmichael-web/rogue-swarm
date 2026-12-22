using System;
using System.Collections.Generic;
using UnityEngine;

namespace SwarmRogue
{
    /// <summary>
    /// Keeps switched-off objects around for reuse instead of destroying them. Get() hands back an
    /// inactive object: the caller must reset ALL of its state, then activate it.
    /// Pools belong to one run and everything in them lives under GameManager.RunRoot.
    /// </summary>
    public sealed class Pool<T> where T : Component
    {
        readonly Stack<T> free = new Stack<T>();
        readonly Func<T> create;

        /// <param name="create">Builds a brand-new object, returned inactive.</param>
        public Pool(Func<T> create) => this.create = create;

        /// <summary>How many objects were ever built. Stays flat once the pool is warm.</summary>
        public int Created { get; private set; }

        public T Get()
        {
            if (free.Count > 0) return free.Pop();
            Created++;
            return create();
        }

        public void Release(T item)
        {
            if (!item.gameObject.activeSelf) return; // already released
            item.gameObject.SetActive(false);
            free.Push(item);
        }
    }
}
