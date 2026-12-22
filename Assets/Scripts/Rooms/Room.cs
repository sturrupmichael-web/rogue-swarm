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

    /// <summary>The generated layout of one room. RoomShape holds the matching wall shape.</summary>
    public sealed class Room
    {
        public int Seed;
        public int Attempt;                 // how many rolls were thrown away before this one
        public bool IsFallback;
        public List<Vector2> Outline;       // closed loop, counter-clockwise from above
        public Rect Bounds;
        public RoomDoor Entrance;
        public readonly List<RoomDoor> Exits = new List<RoomDoor>();
        public readonly List<Vector3> SpawnPoints = new List<Vector3>();
        public Vector3 PlayerStart;
        public FlowField Flow;
    }
}
