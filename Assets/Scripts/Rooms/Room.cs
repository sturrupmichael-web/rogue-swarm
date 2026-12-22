using System.Collections.Generic;
using UnityEngine;

namespace SwarmRogue
{
    /// <summary>A sealed doorway in the wall. y is always 0 here: ask WorldTerrain for the floor height.</summary>
    public struct RoomDoor
    {
        public Vector3 Position;    // on the wall line
        public Vector3 Inward;      // unit vector into the room
        public int OutlineIndex;
        public bool IsEntrance;
    }

    /// <summary>The generated layout of one room. Pure data, so it can be prepared on another thread.</summary>
    public sealed class Room
    {
        public int Seed;
        public int Number;                  // 1 for the first room of a run
        public RoomGeometry Shape;
        public int Attempt;                 // how many rolls were thrown away before this one
        public bool IsFallback;
        public List<Vector2> Outline;       // closed loop, counter-clockwise from above
        public Rect Bounds;
        public RoomDoor Entrance;
        public readonly List<RoomDoor> Exits = new List<RoomDoor>();
        public readonly List<Vector3> SpawnPoints = new List<Vector3>();
        public Vector3 PlayerStart;
        public FlowField Flow;
        public float FloorHalfSize;         // the floor is a square of twice this size
        public float FloorNoise;            // where in the noise this room's bumps come from
        public Color32[] FloorColors;
    }
}
