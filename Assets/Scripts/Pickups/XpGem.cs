using UnityEngine;

namespace SwarmRogue
{
    /// <summary>Dropped by enemies. Flies to the player once inside pickup range.</summary>
    public class XpGem : MonoBehaviour
    {
        static readonly Color SmallColor = new Color(0.3f, 0.8f, 1f);
        static readonly Color BigColor = new Color(1f, 0.85f, 0.3f);

        int value;
        bool magnet;
        float speed;

        public static void Spawn(Vector3 at, int value)
        {
            var go = Prims.Make(PrimitiveType.Cube, "XpGem", value >= 3 ? BigColor : SmallColor);
            go.transform.position = WorldTerrain.OnGround(at, 0.35f);
            go.transform.rotation = Quaternion.Euler(45f, 0f, 45f);
            go.transform.localScale = Vector3.one * (value >= 3 ? 0.4f : 0.28f);
            go.AddComponent<XpGem>().value = value;
        }

        void Update()
        {
            var gm = GameManager.I;
            if (gm == null || gm.Player == null) return;
            float dt = Time.deltaTime;
            transform.Rotate(0f, 120f * dt, 0f, Space.World);

            var p = gm.Player;
            var to = p.transform.position - transform.position;
            to.y = 0f;
            float d = to.magnitude;

            if (!magnet && d < p.PickupRadius) { magnet = true; speed = 2f; }
            if (magnet)
            {
                speed += 30f * dt;
                var pos = transform.position + to.normalized * Mathf.Min(speed * dt, d);
                // Glide toward the player's height so gems don't sink into hills on the way.
                pos.y = Mathf.Lerp(pos.y, p.transform.position.y, 1f - Mathf.Exp(-8f * dt));
                transform.position = pos;
                if (d < 0.6f)
                {
                    gm.AddXp(value);
                    Destroy(gameObject);
                }
            }
        }
    }
}
