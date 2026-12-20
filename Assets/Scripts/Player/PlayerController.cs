using UnityEngine;

namespace SwarmRogue
{
    /// <summary>WASD / arrow keys / left stick movement, HP and contact damage.</summary>
    public class PlayerController : MonoBehaviour
    {
        public float MoveSpeed = 6f;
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
            var m = GameInput.Move();
            var dir = new Vector3(m.x, 0f, m.y);
            transform.position += dir * MoveSpeed * Time.deltaTime;
            if (dir.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), 1f - Mathf.Exp(-15f * Time.deltaTime));

            invuln -= Time.deltaTime;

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
                GameManager.I.GameOver();
            }
        }

        public void Heal(float amount) => Hp = Mathf.Min(MaxHp, Hp + amount);
    }
}
