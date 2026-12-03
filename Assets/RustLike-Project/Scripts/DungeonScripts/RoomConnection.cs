// This file was written or refactored with the assistance of AI coding tools
using UnityEngine;

namespace ProceduralDungeons
{
    // Put this component on an empty child Transform positioned in the center
    // of a doorway, at the edge of the room.
    public class RoomConnection : MonoBehaviour
    {
        public DungeonDirection direction;
    }

    public enum DungeonDirection { North, East, South, West }
}
