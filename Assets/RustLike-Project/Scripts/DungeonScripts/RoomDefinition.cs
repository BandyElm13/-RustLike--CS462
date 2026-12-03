// This file was written or refactored with the assistance of AI coding tools
using UnityEngine;

namespace ProceduralDungeons
{
    [CreateAssetMenu(
        fileName = "RoomDefinition",
        menuName = "Dungeon/Room Definition"
    )]
    public class RoomDefinition : ScriptableObject
    {
        [Header("Room")]
        public string displayName;
        public RoomType roomType;
        public GameObject roomPrefab;

        [Header("Selection")]
        [Min(0)] public int weight = 10;
        [Min(0)] public int minimumDepth = 0;
        [Min(0)] public int maximumDepth = 999;
    }

    public enum RoomType { Start, Combat, Treasure, Shop, Boss, Special, DeadEnd }
}
