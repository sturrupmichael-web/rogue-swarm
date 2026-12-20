using UnityEngine;

namespace SwarmRogue
{
    /// <summary>A homing dart. If its target dies first, it finds a new one nearby.</summary>
    public class MagicMissile : MonoBehaviour
    {
        static readonly Color MissileColor = new Color(0.75f, 0.45f, 1f);

        Enemy target;
        Vector3 velocity;
        float speed;
        float damage;
        float life = 3f;
        float turnRate = 4f;

        public static void Spawn(Vector3 origin, Vector3 dir, Enemy target, float speed, float damage)
        {
            var go = Prims.Make(PrimitiveType.Sphere, "MagicMissile", MissileColor);
            go.transform.position = origin;
            go.transform.localScale = Vector3.one * 0.3f;
            var m = go.AddComponent<MagicMissile>();
            m.target = target;
            m.speed = speed;
            m.velocity = dir * speed;
            m.damage = damage;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            life -= dt;
            if (life <= 0f) { Destroy(gameObject); return; }

            if (target == null || target.IsDead) target = FindNearby(8f);

            if (target != null)
            {
                var aim = target.transform.position + Vector3.up * 0.5f - transform.position;
                velocity = Vector3.RotateTowards(velocity, aim.normalized * speed, turnRate * dt, 0f).normalized * speed;
                turnRate += dt * 12f; // tighter turns over time so it always connects

                if (aim.sqrMagnitude < 0.6f * 0.6f)
                {
                    target.TakeDamage(damage);
                    Destroy(gameObject);
                    return;
                }
            }
            transform.position += velocity * dt;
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
                if (d2 < bestD2) { bestD2 = d2; best = e; }
            }
            return best;
        }
    }
}
