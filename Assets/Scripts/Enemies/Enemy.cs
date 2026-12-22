using System.Collections.Generic;
using UnityEngine;

namespace SwarmRogue
{
    /// <summary>
    /// One swarm monster. Movement is done centrally by EnemySpawner (one loop for the whole swarm
    /// is much faster than hundreds of Update calls), so this class only holds state.
    /// </summary>
    public class Enemy : MonoBehaviour
    {
        public static readonly List<Enemy> All = new List<Enemy>();

        public MonsterData Def;
        public float Hp;
        public bool IsDead => Hp <= 0f;

        /// <summary>Goes up every time this object is reused, so a missile can tell its target was replaced.</summary>
        public int SpawnId { get; private set; }

        // Pathing state, owned by EnemySpawner.
        [System.NonSerialized] public bool SeesPlayer;
        [System.NonSerialized] public float NextLook;
        [System.NonSerialized] public Vector3 Knock;   // sliding velocity after a slam

        float punch;
        Renderer body;

        public static Enemy Spawn(MonsterData def, Vector3 position, Transform parent)
        {
            var e = GameManager.I.EnemyPool.Get();
            var tr = e.transform;
            tr.SetParent(parent, false);
            tr.localScale = Vector3.one * def.Scale;
            tr.SetPositionAndRotation(WorldTerrain.OnGround(position, def.Scale), Quaternion.identity);
            e.name = def.DisplayName;
            Prims.SetColor(e.body, def.Color);
            e.Def = def;
            e.Hp = def.Hp;
            e.punch = 0f;
            e.SeesPlayer = false;
            e.NextLook = 0f;
            e.Knock = Vector3.zero;
            e.SpawnId++;
            e.gameObject.SetActive(true);
            return e;
        }

        /// <summary>Builds a blank enemy for the pool. Spawn() fills everything in.</summary>
        public static Enemy Create()
        {
            var go = Prims.Make(PrimitiveType.Capsule, "Enemy", Color.gray);
            go.SetActive(false);
            var e = go.AddComponent<Enemy>();
            e.body = go.GetComponent<Renderer>();
            return e;
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        public void TakeDamage(float amount)
        {
            if (IsDead) return;
            Hp -= amount;
            punch = 1f;
            if (Hp <= 0f)
            {
                GameManager.I.OnEnemyKilled(this);
                GameManager.I.EnemyPool.Release(this); // drops out of the list right away
            }
        }

        /// <summary>Hit flash as a quick scale pop (keeps materials shared for batching).</summary>
        public void TickPunch(float dt)
        {
            if (punch <= 0f) return;
            punch = Mathf.MoveTowards(punch, 0f, dt * 6f);
            transform.localScale = Vector3.one * Def.Scale * (1f + punch * 0.35f);
        }
    }
}
