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

        float punch;

        public static Enemy Spawn(MonsterData def, Vector3 position, Transform parent)
        {
            var go = Prims.Make(PrimitiveType.Capsule, def.DisplayName, def.Color, parent);
            go.transform.localScale = Vector3.one * def.Scale;
            go.transform.position = WorldTerrain.OnGround(position, def.Scale);
            var e = go.AddComponent<Enemy>();
            e.Def = def;
            e.Hp = def.Hp;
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
                if (GameManager.I != null) GameManager.I.OnEnemyKilled(this);
                Destroy(gameObject);
                gameObject.SetActive(false); // drop out of the list right away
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
