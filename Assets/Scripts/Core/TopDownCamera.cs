using UnityEngine;

namespace SwarmRogue
{
    /// <summary>Follows the player from above at a fixed angle.</summary>
    public class TopDownCamera : MonoBehaviour
    {
        public Transform Target;
        public Vector3 Offset = new Vector3(0f, 20f, -11f);
        public float Smooth = 8f;

        void Start()
        {
            if (Target != null)
            {
                transform.position = Target.position + Offset;
                transform.rotation = Quaternion.LookRotation(-Offset.normalized, Vector3.up);
            }
        }

        void LateUpdate()
        {
            if (Target == null) return;
            var goal = Target.position + Offset;
            transform.position = Vector3.Lerp(transform.position, goal, 1f - Mathf.Exp(-Smooth * Time.unscaledDeltaTime));
            transform.rotation = Quaternion.LookRotation(-Offset.normalized, Vector3.up);
        }
    }
}
