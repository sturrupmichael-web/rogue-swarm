using UnityEngine;

namespace SwarmRogue
{
    /// <summary>Arrow keys / WASD / left stick movement (camera-relative), HP and contact damage.</summary>
    public class PlayerController : MonoBehaviour
    {
        public float MoveSpeed = 6f;
        public float TurnSpeed = 15f;            // how quickly the wizard turns to face where it walks
        public float MaxHp = 50f;
        public float Hp;
        public float PickupRadius = 2.5f;
        public float HitRadius = 0.5f;
        public float InvulnAfterHit = 0.5f;

        float invuln;
        float punch;

        void Awake() => Hp = MaxHp;

        void Update()
        {
            // Arrow keys / WASD move relative to where the camera looks (mouse aims the camera).
            var m = GameInput.Move();
            float dt = Time.deltaTime;
            var dir = Quaternion.Euler(0f, TopDownCamera.Yaw, 0f) * new Vector3(m.x, 0f, m.y);
            var p = transform.position + dir * MoveSpeed * dt;
            if (dir.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), 1f - Mathf.Exp(-TurnSpeed * dt));

            // Stay on the map and on top of the hills (capsule center is 1 unit above its feet).
            float edge = WorldTerrain.HalfSize - 5f;
            p.x = Mathf.Clamp(p.x, -edge, edge);
            p.z = Mathf.Clamp(p.z, -edge, edge);
            transform.position = WorldTerrain.OnGround(p, 1f);

            invuln -= dt;

            // Little squash when hit.
            punch = Mathf.MoveTowards(punch, 0f, Time.deltaTime * 4f);
            transform.localScale = new Vector3(1f + punch * 0.3f, 1f - punch * 0.3f, 1f + punch * 0.3f);
        }

        public void TakeDamage(float amount)
        {
            if (invuln > 0f || Hp <= 0f) return;
            Hp -= amount;
            invuln = InvulnAfterHit;
            punch = 1f;
            if (Hp <= 0f)
            {
                Hp = 0f;
                if (GameManager.I != null) GameManager.I.GameOver();
            }
        }

        public void Heal(float amount) => Hp = Mathf.Min(MaxHp, Hp + amount);
    }
}
