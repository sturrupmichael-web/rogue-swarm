using System.Collections.Generic;
using UnityEngine;

namespace SwarmRogue
{
    /// <summary>
    /// The walls of the room being played right now. Everything that moves asks here;
    /// the answers come from that room's RoomGeometry, which explains each of these.
    /// </summary>
    public static class RoomShape
    {
        /// <summary>Swapped by GameManager when the player goes through a door.</summary>
        public static RoomGeometry Current = new RoomGeometry();

        public static IReadOnlyList<RoomGeometry.Pillar> Pillars => Current.Pillars;
        public static IReadOnlyList<RoomGeometry.CrackPoint> Crack => Current.Crack;

        public static float Distance(float x, float z) => Current.Distance(x, z);
        public static float Distance(Vector3 p) => Current.Distance(p.x, p.z);
        public static float CrackDistance(float x, float z) => Current.CrackDistance(x, z);
        public static float WalkDistance(float x, float z) => Current.WalkDistance(x, z);
        public static Vector3 Inward(float x, float z) => Current.Inward(x, z);
        public static Vector3 PushInside(Vector3 p, float radius, bool walking = false) => Current.PushInside(p, radius, walking);
        public static Vector3 Move(Vector3 from, Vector3 delta, float radius, bool walking = false) => Current.Move(from, delta, radius, walking);
        public static float Cast(Vector3 from, Vector3 direction, float maxLength, float radius, bool walking = false) =>
            Current.Cast(from, direction, maxLength, radius, walking);
        public static bool LineOfSight(Vector3 a, Vector3 b, float radius = 0.05f, bool walking = false) => Current.LineOfSight(a, b, radius, walking);
    }
}
