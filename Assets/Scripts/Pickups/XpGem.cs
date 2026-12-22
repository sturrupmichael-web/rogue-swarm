using System.Collections.Generic;
using UnityEngine;

namespace SwarmRogue
{
    /// <summary>Dropped by enemies. Flies to the player, around walls, once inside pickup range or when the room is clear.</summary>
    public class XpGem : MonoBehaviour
    {
        static readonly Color SmallColor = new Color(0.3f, 0.8f, 1f);
        static readonly Color BigColor = new Color(1f, 0.85f, 0.3f);

        static readonly List<XpGem> All = new List<XpGem>();

        const float Radius = 0.2f;      // for walls
        const float MaxSpeed = 26f;

        int value;
        bool magnet;
        float speed;
        Renderer body;

        public static void Spawn(Vector3 at, int value)
        {
            var g = GameManager.I.GemPool.Get();
            var tr = g.transform;
            tr.SetPositionAndRotation(WorldTerrain.OnGround(at, 0.35f), Quaternion.Euler(45f, 0f, 45f));
            tr.localScale = Vector3.one * (value >= 3 ? 0.4f : 0.28f);
            Prims.SetColor(g.body, value >= 3 ? BigColor : SmallColor);
            g.value = value;
            g.magnet = false;
            g.speed = 0f;
            g.gameObject.SetActive(true);
        }

        /// <summary>Builds a blank gem for the pool. Spawn() fills everything in.</summary>
        public static XpGem Create()
        {
            var go = Prims.Make(PrimitiveType.Cube, "XpGem", SmallColor);
            go.SetActive(false);
            var g = go.AddComponent<XpGem>();
            g.body = go.GetComponent<Renderer>();
            return g;
        }

        /// <summary>Sends every gem in the room to the player.</summary>
        public static void CollectAll()
        {
            foreach (var g in All) g.Attract();
        }

        /// <summary>Gives the player every gem that hasn't arrived yet, for a change of room.</summary>
        public static void GrantAll()
        {
            int total = 0;
            for (int i = All.Count - 1; i >= 0; i--)
            {
                total += All[i].value;
                GameManager.I.GemPool.Release(All[i]);
            }
            if (total > 0) GameManager.I.AddXp(total);
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        void Attract()
        {
            if (magnet) return;
            magnet = true;
            speed = 2f;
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

            if (d < p.PickupRadius) Attract();
            if (magnet)
            {
                speed = Mathf.Min(MaxSpeed, speed + 30f * dt);
                // Straight at the player when nothing is in between, otherwise the way the swarm walks.
                bool clear = RoomShape.LineOfSight(transform.position, p.transform.position, Radius * 0.5f);
                var dir = clear ? to.normalized : gm.Room.Flow.Direction(transform.position);
                var pos = RoomShape.Move(transform.position, dir * Mathf.Min(speed * dt, d), Radius);
                // Glide toward the player's height so gems don't sink into the floor on the way.
                pos.y = Mathf.Lerp(pos.y, p.transform.position.y, 1f - Mathf.Exp(-8f * dt));
                transform.position = pos;
                if (d < 0.6f)
                {
                    gm.AddXp(value);
                    gm.GemPool.Release(this);
                }
            }
        }
    }
}
