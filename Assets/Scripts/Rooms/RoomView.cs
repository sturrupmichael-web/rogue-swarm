using UnityEngine;

namespace SwarmRogue
{
    /// <summary>The objects of the built room that change while playing.</summary>
    public sealed class RoomView
    {
        public struct Door
        {
            public SlidingDoor Seal;        // glowing, in the room's wall
            public SlidingDoor NearGate;    // in the corridor, near the room
            public SlidingDoor FarGate;     // at the other end; never opens
        }

        public Transform Root;
        public Door[] Doors;                // the entrance first, then the exits, like RoomGeometry.Passages
    }
}
