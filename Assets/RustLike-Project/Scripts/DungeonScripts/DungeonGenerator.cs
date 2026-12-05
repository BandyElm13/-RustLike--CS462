// This file was written or refactored with the assistance of AI coding tools
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ProceduralDungeons
{
    public class DungeonGenerator : MonoBehaviour
    {
        [Header("Configuration")]
        [SerializeField] private DungeonSettings settings;
        [SerializeField] private RoomDatabase roomDatabase;

        [Header("Door handling")]
        [Tooltip("Optional prefab used to block room exits that do not connect to another room.")]
        [SerializeField] private GameObject closedDoorPrefab;

        [Header("Generation")]
        [SerializeField] private bool generateOnStart = true;
        [SerializeField] private Transform generatedRoomsParent;

        [Header("Player Spawning")]
        [SerializeField] private bool spawnPlayerAfterGeneration = true;
        [SerializeField] private GameObject playerPrefab;
        [SerializeField] private Transform playerParent;

        [Header("Powerups")]
        [Tooltip("Powerups that can appear in rooms (Damage, Mega Laser). List one more than once to make it more likely.")]
        [SerializeField] private GameObject[] roomPowerups;
        [Tooltip("Chance (0-1) that a room (not the start room) gets one powerup at its center. Uses the dungeon seed.")]
        [SerializeField, Range(0f, 1f)] private float powerupChance = 0.3f;
        [Tooltip("Height of the powerup above the room's origin (floor).")]
        [SerializeField] private float powerupHeight = 1f;

        private GameObject spawnedPlayer;

        private readonly Dictionary<Vector2Int, DungeonRoom> spawnedRooms =
            new Dictionary<Vector2Int, DungeonRoom>();

        // Number of clockwise 90-degree turns applied to each room prefab.
        // This is also used when checking which exits are connected to neighbors.
        private readonly Dictionary<Vector2Int, int> spawnedRoomRotations =
            new Dictionary<Vector2Int, int>();

        private static readonly DungeonDirection[] Directions =
        {
            DungeonDirection.North,
            DungeonDirection.East,
            DungeonDirection.South,
            DungeonDirection.West
        };

        private class RoomCandidate
        {
            public RoomDefinition definition;
            public List<int> validRotations = new List<int>();
        }

        public int GeneratedSeed { get; private set; }
        public Transform PlayerSpawnPoint { get; private set; }
        public IReadOnlyDictionary<Vector2Int, DungeonRoom> SpawnedRooms => spawnedRooms;

        private void Start()
        {
            // Skip if something else (e.g. DungeonPlayerSpawner) already generated this frame.
            if (generateOnStart && spawnedRooms.Count == 0)
                GenerateDungeon();
        }

        [ContextMenu("Generate Dungeon")]
        public void GenerateDungeon()
        {
            if (!ValidateConfiguration())
                return;

            ClearDungeon();

            GeneratedSeed = settings.useRandomSeed
                ? DungeonRunState.GetOrCreateSeed()
                : settings.seed;

            System.Random random = new System.Random(GeneratedSeed);

            HashSet<Vector2Int> layout = BuildLayout(settings.roomCount, random);
            Dictionary<Vector2Int, int> depths = CalculateDepths(layout);

            Vector2Int bossPosition = FindFarthestPosition(depths);
            List<Vector2Int> orderedPositions = layout
                .OrderBy(position => depths[position])
                .ToList();

            // Assign and instantiate rooms only after the complete layout exists.
            foreach (Vector2Int position in orderedPositions)
            {
                RoomType requestedType;

                if (position == Vector2Int.zero)
                    requestedType = RoomType.Start;
                else if (position == bossPosition && layout.Count > 1)
                    requestedType = RoomType.Boss;
                else
                    requestedType = RoomType.Combat;

                RoomCandidate candidate = SelectRoomDefinition(
                    position,
                    layout,
                    depths[position],
                    requestedType,
                    random
                );

                if (candidate == null)
                {
                    Debug.LogError(
                        $"No compatible room definition found for cell {position}. " +
                        $"Check that the Room Database contains prefabs with the required door connections " +
                        $"and that their connections can be aligned by rotating the prefab.",
                        this
                    );
                    ClearDungeon();
                    return;
                }

                Vector3 localPosition = new Vector3(
                    position.x * settings.roomSpacing.x,
                    0f,
                    position.y * settings.roomSpacing.y
                );

                Vector3 worldPosition = transform.TransformPoint(localPosition);
                // Keep the prefab's authored orientation when it already fits.
                // Only choose a rotated orientation when the default cannot connect.
                int selectedRotation = candidate.validRotations.Contains(0)
                    ? 0
                    : candidate.validRotations[random.Next(candidate.validRotations.Count)];
                Quaternion roomRotation = transform.rotation *
                    Quaternion.Euler(0f, selectedRotation * 90f, 0f);

                DungeonRoom room = Instantiate(
                    candidate.definition.roomPrefab,
                    worldPosition,
                    roomRotation,
                    generatedRoomsParent != null ? generatedRoomsParent : transform
                ).GetComponent<DungeonRoom>();

                if (room == null)
                {
                    Debug.LogError(
                        $"Prefab '{candidate.definition.name}' is missing a DungeonRoom component on its root.",
                        candidate.definition
                    );
                    ClearDungeon();
                    return;
                }

                spawnedRooms.Add(position, room);
                spawnedRoomRotations.Add(position, selectedRotation);
                room.InitializeRoom(depths[position], GeneratedSeed);

                if (position == Vector2Int.zero)
                    PlayerSpawnPoint = room.PlayerSpawnPoint;
            }

            CloseUnusedConnections(layout);
            SeparateOverlappingSeams(depths);

            // Spawn enemies after all rooms have been generated.
            foreach (Vector2Int position in orderedPositions)
            {
                spawnedRooms[position].SpawnEnemies(random);
            }

            SpawnPowerups(orderedPositions, random);

            if (spawnPlayerAfterGeneration){
                SpawnPlayer();
            }

            Debug.Log(
                $"Generated dungeon with {spawnedRooms.Count} rooms. Seed: {GeneratedSeed}",
                this
            );
        }

        // A few rooms get one powerup at their center (parented to the room, so ClearDungeon removes it too).
        private void SpawnPowerups(List<Vector2Int> positions, System.Random random)
        {
            if (roomPowerups == null || roomPowerups.Length == 0) return;

            foreach (Vector2Int position in positions)
            {
                if (position == Vector2Int.zero || random.NextDouble() >= powerupChance) continue;

                GameObject prefab = roomPowerups[random.Next(roomPowerups.Length)];
                if (prefab == null) continue;

                Transform room = spawnedRooms[position].transform;
                Instantiate(prefab, room.position + room.up * powerupHeight, room.rotation, room);
            }
        }

        public void ClearDungeon()
        {
            if (spawnedPlayer != null)
            {
                if (Application.isPlaying)
                    Destroy(spawnedPlayer);
                else
                    DestroyImmediate(spawnedPlayer);

                spawnedPlayer = null;
            }

            foreach (DungeonRoom room in spawnedRooms.Values)
            {
                if (room == null)
                    continue;

                if (Application.isPlaying)
                    Destroy(room.gameObject);
                else
                    DestroyImmediate(room.gameObject);
            }

            spawnedRooms.Clear();
            spawnedRoomRotations.Clear();
            PlayerSpawnPoint = null;
        }

        private void SpawnPlayer()
        {
            if (playerPrefab == null)
            {
                Debug.LogError(
                    "Player Prefab is not assigned. Assign your player prefab in the Dungeon Generator inspector.",
                    this
                );
                return;
            }

            if (PlayerSpawnPoint == null)
            {
                Debug.LogError(
                    "Player Spawn Point is missing. Assign the PlayerSpawnPoint child in the starting room's DungeonRoom component.",
                    this
                );
                return;
            }

            spawnedPlayer = Instantiate(
                playerPrefab,
                PlayerSpawnPoint.position,
                PlayerSpawnPoint.rotation,
                playerParent
            );

            spawnedPlayer.name = playerPrefab.name;

            GravityBody gravityBody = spawnedPlayer.GetComponent<GravityBody>();

            if (gravityBody != null)
            {
                gravityBody.useWorldGravity = true;
                gravityBody.attractor = null;
            }
        }

        private bool ValidateConfiguration()
        {
            if (settings == null)
            {
                Debug.LogError("Dungeon Settings has not been assigned.", this);
                return false;
            }

            if (roomDatabase == null || roomDatabase.rooms == null ||
                roomDatabase.rooms.Count == 0)
            {
                Debug.LogError("Room Database is missing or contains no room definitions.", this);
                return false;
            }

            if (settings.roomSpacing.x <= 0f || settings.roomSpacing.y <= 0f)
            {
                Debug.LogError("Room spacing must be greater than zero.", this);
                return false;
            }

            foreach (RoomDefinition definition in roomDatabase.rooms)
            {
                if (definition == null || definition.roomPrefab == null)
                    continue;

                if (definition.roomPrefab.GetComponent<DungeonRoom>() == null)
                {
                    Debug.LogError(
                        $"Room prefab '{definition.roomPrefab.name}' needs DungeonRoom on its root.",
                        definition.roomPrefab
                    );
                    return false;
                }
            }

            return true;
        }

        // Creates a connected, branching tree of grid cells. Each new cell
        // touches exactly one existing cell, so the first version has no loops.
        private HashSet<Vector2Int> BuildLayout(int targetCount, System.Random random)
        {
            HashSet<Vector2Int> cells = new HashSet<Vector2Int>
            {
                Vector2Int.zero
            };

            while (cells.Count < targetCount)
            {
                List<Vector2Int> frontier = new List<Vector2Int>();

                foreach (Vector2Int cell in cells)
                {
                    foreach (DungeonDirection direction in Directions)
                    {
                        Vector2Int candidate = cell + DirectionOffset(direction);

                        if (cells.Contains(candidate))
                            continue;

                        // Keep the initial layout as a tree: every new room
                        // connects to exactly one already-placed room.
                        if (CountOccupiedNeighbors(candidate, cells) == 1)
                            frontier.Add(candidate);
                    }
                }

                if (frontier.Count == 0)
                    break;

                Vector2Int next = frontier[random.Next(frontier.Count)];
                cells.Add(next);
            }

            return cells;
        }

        private int CountOccupiedNeighbors(Vector2Int cell, HashSet<Vector2Int> cells)
        {
            int count = 0;

            foreach (DungeonDirection direction in Directions)
            {
                if (cells.Contains(cell + DirectionOffset(direction)))
                    count++;
            }

            return count;
        }

        private Dictionary<Vector2Int, int> CalculateDepths(HashSet<Vector2Int> layout)
        {
            Dictionary<Vector2Int, int> depths = new Dictionary<Vector2Int, int>();
            Queue<Vector2Int> queue = new Queue<Vector2Int>();

            depths[Vector2Int.zero] = 0;
            queue.Enqueue(Vector2Int.zero);

            while (queue.Count > 0)
            {
                Vector2Int current = queue.Dequeue();

                foreach (DungeonDirection direction in Directions)
                {
                    Vector2Int neighbor = current + DirectionOffset(direction);

                    if (!layout.Contains(neighbor) || depths.ContainsKey(neighbor))
                        continue;

                    depths[neighbor] = depths[current] + 1;
                    queue.Enqueue(neighbor);
                }
            }

            return depths;
        }

        private Vector2Int FindFarthestPosition(Dictionary<Vector2Int, int> depths)
        {
            Vector2Int farthest = Vector2Int.zero;
            int greatestDepth = -1;

            foreach (KeyValuePair<Vector2Int, int> pair in depths)
            {
                if (pair.Value > greatestDepth)
                {
                    greatestDepth = pair.Value;
                    farthest = pair.Key;
                }
            }

            return farthest;
        }

        private RoomCandidate SelectRoomDefinition(
            Vector2Int position,
            HashSet<Vector2Int> layout,
            int depth,
            RoomType requestedType,
            System.Random random)
        {
            List<RoomCandidate> compatible = new List<RoomCandidate>();

            foreach (RoomDefinition definition in roomDatabase.rooms)
            {
                if (definition == null || definition.roomPrefab == null)
                    continue;

                if (depth < definition.minimumDepth || depth > definition.maximumDepth)
                    continue;

                DungeonRoom prefabRoom = definition.roomPrefab.GetComponent<DungeonRoom>();
                if (prefabRoom == null)
                    continue;

                RoomCandidate candidate = new RoomCandidate
                {
                    definition = definition
                };

                // Test all four cardinal orientations. Store each valid rotation
                // so the selected room can be instantiated in a matching orientation.
                for (int rotation = 0; rotation < 4; rotation++)
                {
                    if (HasRequiredConnections(prefabRoom, position, layout, rotation))
                        candidate.validRotations.Add(rotation);
                }

                if (candidate.validRotations.Count > 0)
                    compatible.Add(candidate);
            }

            List<RoomCandidate> preferred = compatible
                .Where(candidate => candidate.definition.roomType == requestedType)
                .ToList();

            // For ordinary rooms, allow any non-special room if no Combat room
            // matches the required doorway pattern.
            if (preferred.Count == 0 && requestedType == RoomType.Combat)
            {
                preferred = compatible
                    .Where(candidate =>
                        candidate.definition.roomType != RoomType.Start &&
                        candidate.definition.roomType != RoomType.Boss)
                    .ToList();
            }

            return ChooseWeighted(preferred, random);
        }

        private bool HasRequiredConnections(
            DungeonRoom room,
            Vector2Int position,
            HashSet<Vector2Int> layout,
            int clockwiseQuarterTurns)
        {
            HashSet<DungeonDirection> availableDirections = new HashSet<DungeonDirection>();

            foreach (RoomConnection connection in room.GetConnections())
            {
                if (connection == null)
                    continue;

                availableDirections.Add(
                    RotateDirection(connection.direction, clockwiseQuarterTurns)
                );
            }

            foreach (DungeonDirection requiredDirection in Directions)
            {
                Vector2Int neighbor = position + DirectionOffset(requiredDirection);

                if (layout.Contains(neighbor) && !availableDirections.Contains(requiredDirection))
                    return false;
            }

            return true;
        }

        private RoomCandidate ChooseWeighted(
            List<RoomCandidate> candidates,
            System.Random random)
        {
            if (candidates == null || candidates.Count == 0)
                return null;

            // Each room definition is counted once, regardless of how many
            // rotations are valid. This prevents four-door rooms receiving
            // extra weight merely because they have more valid orientations.
            int totalWeight = candidates.Sum(
                candidate => Mathf.Max(0, candidate.definition.weight)
            );

            if (totalWeight <= 0)
                return candidates[random.Next(candidates.Count)];

            int roll = random.Next(totalWeight);

            foreach (RoomCandidate candidate in candidates)
            {
                roll -= Mathf.Max(0, candidate.definition.weight);

                if (roll < 0)
                    return candidate;
            }

            return candidates[candidates.Count - 1];
        }

        private void CloseUnusedConnections(HashSet<Vector2Int> layout)
        {
            foreach (KeyValuePair<Vector2Int, DungeonRoom> pair in spawnedRooms)
            {
                int rotation = spawnedRoomRotations[pair.Key];

                foreach (RoomConnection connection in pair.Value.GetConnections())
                {
                    if (connection == null)
                        continue;

                    DungeonDirection worldDirection = RotateDirection(
                        connection.direction,
                        rotation
                    );

                    Vector2Int neighbor = pair.Key + DirectionOffset(worldDirection);

                    if (layout.Contains(neighbor))
                        continue;

                    if (closedDoorPrefab != null)
                    {
                        // Instantiate(
                        //     closedDoorPrefab,
                        //     connection.transform.position,
                        //     connection.transform.rotation,
                        //     pair.Value.transform
                        // );
                        Quaternion doorRotation = connection.transform.rotation *
                            Quaternion.Euler(0f, 90f, 0f);

                        Instantiate(
                            closedDoorPrefab,
                            //connection.transform.position,
                            connection.transform.position - Vector3.up * 1f,
                            doorRotation,
                            pair.Value.transform
                        );
                    }
                }
            }
        }

        // A positive 90-degree Y rotation maps North (+Z) to East (+X).
        private static DungeonDirection RotateDirection(
            DungeonDirection direction,
            int clockwiseQuarterTurns)
        {
            int turns = ((clockwiseQuarterTurns % 4) + 4) % 4;

            for (int i = 0; i < turns; i++)
            {
                switch (direction)
                {
                    case DungeonDirection.North:
                        direction = DungeonDirection.East;
                        break;
                    case DungeonDirection.East:
                        direction = DungeonDirection.South;
                        break;
                    case DungeonDirection.South:
                        direction = DungeonDirection.West;
                        break;
                    case DungeonDirection.West:
                        direction = DungeonDirection.North;
                        break;
                }
            }

            return direction;
        }

        // Rooms and the corridors between them share floor and wall faces. Coplanar faces
        // flicker (z-fighting). Drop a piece that has clearly crossed into the next room,
        // and nudge a thin overlap off the shared plane.
        private void SeparateOverlappingSeams(Dictionary<Vector2Int, int> depths)
        {
            if (spawnedRooms.Count < 2) return;

            int dropped = 0;
            int nudged = 0;
            var cells = new List<Vector2Int>(spawnedRooms.Keys);
            foreach (Vector2Int cell in cells)
            {
                foreach (DungeonDirection direction in Directions)
                {
                    Vector2Int neighbor = cell + DirectionOffset(direction);
                    if (!spawnedRooms.ContainsKey(neighbor)) continue;
                    // Each pair once.
                    if (cell.x > neighbor.x || (cell.x == neighbor.x && cell.y > neighbor.y)) continue;
                    SeparatePair(cell, neighbor, depths, ref dropped, ref nudged);
                }
            }

            if (dropped > 0 || nudged > 0)
                Debug.Log($"Dungeon seams: hid {dropped} overlapping pieces, shifted {nudged}.", this);
        }

        private void SeparatePair(Vector2Int a, Vector2Int b, Dictionary<Vector2Int, int> depths, ref int dropped, ref int nudged)
        {
            int depthA = depths != null && depths.TryGetValue(a, out int da) ? da : 0;
            int depthB = depths != null && depths.TryGetValue(b, out int db) ? db : 0;

            Vector2Int dropCell;
            Vector2Int keepCell;
            if (depthA < depthB) { dropCell = a; keepCell = b; }
            else if (depthB < depthA) { dropCell = b; keepCell = a; }
            else if (a.x < b.x || (a.x == b.x && a.y <= b.y)) { dropCell = a; keepCell = b; }
            else { dropCell = b; keepCell = a; }

            DungeonRoom dropRoom = spawnedRooms[dropCell];
            DungeonRoom keepRoom = spawnedRooms[keepCell];
            if (dropRoom == null || keepRoom == null) return;

            Vector3 mid = (dropRoom.transform.position + keepRoom.transform.position) * 0.5f;
            Vector3 intoKeep = keepRoom.transform.position - mid;
            intoKeep.y = 0f;
            if (intoKeep.sqrMagnitude < 0.01f) return;
            intoKeep.Normalize();

            MeshRenderer[] dropRenderers = dropRoom.GetComponentsInChildren<MeshRenderer>(false);
            MeshRenderer[] keepRenderers = keepRoom.GetComponentsInChildren<MeshRenderer>(false);

            foreach (MeshRenderer piece in dropRenderers)
            {
                if (piece == null || !piece.enabled) continue;
                Bounds bounds = piece.bounds;
                if (bounds.size.sqrMagnitude < 0.0001f) continue;
                // A whole-room mesh overlaps its neighbor by a lot. Moving or hiding it would open a hole.
                if (bounds.size.x > 18f && bounds.size.z > 18f) continue;

                bool hits = false;
                bool thin = false;
                float bestVolume = 0f;
                foreach (MeshRenderer other in keepRenderers)
                {
                    if (other == null || !other.enabled) continue;
                    if (!Overlap(bounds, other.bounds, out float volume, out bool isThin)) continue;
                    hits = true;
                    if (isThin) thin = true;
                    if (volume > bestVolume) bestVolume = volume;
                }
                if (!hits) continue;

                float side = Vector3.Dot(bounds.center - mid, intoKeep);
                float ownVolume = Mathf.Max(0.0001f, bounds.size.x * bounds.size.y * bounds.size.z);
                bool crossedIntoNextRoom = side > 0.35f && (bestVolume > 0.2f || bestVolume > ownVolume * 0.3f);
                if (crossedIntoNextRoom)
                {
                    piece.enabled = false;
                    Collider[] cols = piece.GetComponents<Collider>();
                    foreach (Collider col in cols) col.enabled = false;
                    dropped++;
                    continue;
                }

                if (!thin && side <= 0.05f) continue;

                Vector3 away = -intoKeep;
                Vector3 ext = bounds.extents;
                Vector3 push = (ext.y < ext.x && ext.y < ext.z && ext.y < 0.35f)
                    ? Vector3.up * 0.025f
                    : away * 0.03f;
                piece.transform.position += push;
                nudged++;
            }
        }

        private static bool Overlap(Bounds a, Bounds b, out float volume, out bool thin)
        {
            volume = 0f;
            thin = false;
            if (!a.Intersects(b)) return false;
            Vector3 min = Vector3.Max(a.min, b.min);
            Vector3 max = Vector3.Min(a.max, b.max);
            Vector3 size = max - min;
            if (size.x <= 0f || size.y <= 0f || size.z <= 0f) return false;
            volume = size.x * size.y * size.z;
            float smallest = Mathf.Min(size.x, Mathf.Min(size.y, size.z));
            float area = volume / Mathf.Max(0.0001f, smallest);
            thin = smallest < 0.2f && area > 0.35f;
            return volume > 0.01f || thin;
        }

        private static Vector2Int DirectionOffset(DungeonDirection direction)
        {
            switch (direction)
            {
                case DungeonDirection.North: return Vector2Int.up;
                case DungeonDirection.East:  return Vector2Int.right;
                case DungeonDirection.South: return Vector2Int.down;
                case DungeonDirection.West:  return Vector2Int.left;
                default: return Vector2Int.zero;
            }
        }
    }
}
