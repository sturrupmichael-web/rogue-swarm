using System.Collections.Generic;
using UnityEngine;

namespace SwarmRogue
{
    /// <summary>A homing dart. If its target dies first, it finds a new one nearby. Walls and pillars stop it.</summary>
    public class MagicMissile : MonoBehaviour
    {
        static readonly Color MissileColor = new Color(0.75f, 0.45f, 1f);

        const float Lifetime = 3f;
        const float StartTurnRate = 4f;
        const float WallRadius = 0.1f;

        static readonly List<MagicMissile> All = new List<MagicMissile>();

        Enemy target;
        int targetId;       // which spawn of that enemy: they are reused after death
        Vector3 velocity;
        float speed;
        float damage;
        float life;
        float turnRate;

        public static void Spawn(Vector3 origin, Vector3 dir, Enemy target, float speed, float damage)
        {
            var m = GameManager.I.MissilePool.Get();
            m.transform.position = origin;
            m.SetTarget(target);
            m.speed = speed;
            m.velocity = dir * speed;
            m.damage = damage;
            m.life = Lifetime;
            m.turnRate = StartTurnRate;
            m.gameObject.SetActive(true);
        }

        /// <summary>Builds a blank missile for the pool. Spawn() fills everything in.</summary>
        public static MagicMissile Create()
        {
            var go = Prims.Make(PrimitiveType.Sphere, "MagicMissile", MissileColor);
            go.SetActive(false);
            go.transform.localScale = Vector3.one * 0.3f;
            return go.AddComponent<MagicMissile>();
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        /// <summary>Takes every missile out of the air, for a change of room.</summary>
        public static void RemoveAll()
        {
            for (int i = All.Count - 1; i >= 0; i--) All[i].Remove();
        }

        void SetTarget(Enemy e)
        {
            target = e;
            targetId = e != null ? e.SpawnId : 0;
        }

        void Remove() => GameManager.I.MissilePool.Release(this);

        void Update()
        {
            float dt = Time.deltaTime;
            life -= dt;
            if (life <= 0f) { Remove(); return; }

            if (target == null || target.IsDead || target.SpawnId != targetId) SetTarget(FindNearby(8f));

            if (target != null)
            {
                var aim = target.transform.position + Vector3.up * 0.5f - transform.position;
                velocity = Vector3.RotateTowards(velocity, aim.normalized * speed, turnRate * dt, 0f).normalized * speed;
                turnRate += dt * 12f; // tighter turns over time so it always connects

                if (aim.sqrMagnitude < 0.6f * 0.6f)
                {
                    target.TakeDamage(damage);
                    Remove();
                    return;
                }
            }

            var from = transform.position;
            var to = from + velocity * dt;
            if (!RoomShape.LineOfSight(from, to, WallRadius)) { Remove(); return; }
            transform.position = to;
        }

        Enemy FindNearby(float radius)
        {
            Enemy best = null;
            float bestD2 = radius * radius;
            var p = transform.position;
            foreach (var e in Enemy.All)
            {
                var o = e.transform.position - p;
                float d2 = o.x * o.x + o.z * o.z;
                if (d2 < bestD2 && RoomShape.LineOfSight(p, e.transform.position)) { bestD2 = d2; best = e; }
            }
            return best;
        }
    }
}
