using UnityEngine;
using UnityEngine.Rendering;

namespace SwarmRogue
{
    /// <summary>Gray-box juice for the player: dash trail, squash on landing and on hits, and the slam ring.</summary>
    public class PlayerFeedback : MonoBehaviour
    {
        const float TrailSeconds = 0.25f;
        const float RingSeconds = 0.35f;
        const float HardLanding = 32f;      // landing speed that gives the full squash
        const float MaxLandSquash = 0.45f;
        const int RingPoints = 48;

        static readonly Color TrailColor = new Color(0.45f, 0.7f, 1f, 0.7f);
        static readonly Color RingColor = new Color(0.8f, 0.9f, 1f, 0.9f);

        TrailRenderer trail;
        LineRenderer ring;
        float hurt, squash;
        float ringAge = RingSeconds, ringRadius;

        void Awake()
        {
            var material = new Material(Shader.Find("Sprites/Default"));
            OwnedAssets.Add(gameObject, material);

            var trailObject = new GameObject("DashTrail");
            trailObject.transform.SetParent(transform, false);
            trail = trailObject.AddComponent<TrailRenderer>();
            trail.sharedMaterial = material;
            trail.time = TrailSeconds;
            trail.startWidth = 1.1f;
            trail.endWidth = 0f;
            trail.startColor = TrailColor;
            trail.endColor = new Color(TrailColor.r, TrailColor.g, TrailColor.b, 0f);
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.emitting = false;

            var ringObject = new GameObject("SlamRing");
            ringObject.transform.SetParent(GameManager.RunRoot, false);
            ring = ringObject.AddComponent<LineRenderer>();
            ring.sharedMaterial = material;
            ring.useWorldSpace = false;
            ring.loop = true;
            ring.positionCount = RingPoints;
            ring.shadowCastingMode = ShadowCastingMode.Off;
            for (int i = 0; i < RingPoints; i++)
            {
                float a = i * Mathf.PI * 2f / RingPoints;
                ring.SetPosition(i, new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)));
            }
            ring.enabled = false;
        }

        public void StartTrail() { trail.Clear(); trail.emitting = true; }
        public void StopTrail() => trail.emitting = false;
        public void ClearTrail() => trail.Clear();
        public void Hurt() => hurt = 1f;
        public void Land(float speed) => squash = Mathf.Max(squash, Mathf.Clamp01(speed / HardLanding) * MaxLandSquash);

        public void Ring(Vector3 at, float radius)
        {
            ring.transform.position = at + Vector3.up * 0.25f;
            ringRadius = radius;
            ringAge = 0f;
            ring.enabled = true;
        }

        /// <summary>Called by PlayerController every frame. Sets the body's scale.</summary>
        public void Tick(float dt)
        {
            hurt = Mathf.MoveTowards(hurt, 0f, dt * 4f);
            squash = Mathf.MoveTowards(squash, 0f, dt * 2.2f);
            float s = Mathf.Max(hurt * 0.3f, squash);
            transform.localScale = new Vector3(1f + s, 1f - s, 1f + s);

            if (!ring.enabled) return;
            ringAge += dt;
            float t = ringAge / RingSeconds;
            if (t >= 1f) { ring.enabled = false; return; }
            float grow = 1f - (1f - t) * (1f - t);
            ring.transform.localScale = Vector3.one * Mathf.Max(0.05f, ringRadius * grow);
            ring.widthMultiplier = 0.5f * (1f - t);
            ring.startColor = ring.endColor = new Color(RingColor.r, RingColor.g, RingColor.b, RingColor.a * (1f - t));
        }
    }
}
