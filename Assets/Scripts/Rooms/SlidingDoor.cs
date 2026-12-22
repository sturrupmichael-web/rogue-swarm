using UnityEngine;

namespace SwarmRogue
{
    /// <summary>A slab that sinks into the floor to open and rises to close. Only looks: RoomGeometry decides who gets through.</summary>
    public class SlidingDoor : MonoBehaviour
    {
        public const float Seconds = 0.25f;
        const float Down = -RoomBuilder.DoorHeight - 0.3f;

        bool open;

        public static SlidingDoor Add(GameObject slab, bool startOpen)
        {
            var d = slab.AddComponent<SlidingDoor>();
            d.open = startOpen;
            d.SetHeight(startOpen ? Down : 0f);
            return d;
        }

        public void Open() => open = true;
        public void Close() => open = false;

        void Update()
        {
            float y = transform.localPosition.y, goal = open ? Down : 0f;
            if (y != goal) SetHeight(Mathf.MoveTowards(y, goal, -Down / Seconds * Time.deltaTime));
        }

        void SetHeight(float y) => transform.localPosition = new Vector3(transform.localPosition.x, y, transform.localPosition.z);
    }
}
