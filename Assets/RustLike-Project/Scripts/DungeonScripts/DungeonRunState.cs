using UnityEngine;

namespace ProceduralDungeons
{
    public static class DungeonRunState
    {
        private static bool hasSeed = false;
        private static int dungeonSeed;

        public static int GetOrCreateSeed()
        {
            if (!hasSeed)
            {
                dungeonSeed = Random.Range(int.MinValue, int.MaxValue);
                hasSeed = true;

                Debug.Log($"New dungeon seed: {dungeonSeed}");
            }

            return dungeonSeed;
        }

        public static void ResetRun()
        {
            hasSeed = false;
            Debug.Log("Dungeon run reset. A new dungeon will be generated.");
        }
    }
}