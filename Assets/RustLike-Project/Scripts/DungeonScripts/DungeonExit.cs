// This file was written or refactored with the assistance of AI coding tools
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// End of the dungeon (on the BossRoom prefab). Standing on the room's floor (the pink "Square")
/// returns the player to the planet scene, but only once every enemy in the dungeon is dead;
/// a hologram prompt below the crosshair (shown anywhere in the dungeon) (ShipCinematics.ShowPrompt, same as the Hub and
/// powerup prompts) says how many are left. Score and run time carry over (both static).
///
/// Also kills any enemy that falls below the dungeon, so a lost enemy can't block the exit.
/// </summary>
public class DungeonExit : MonoBehaviour
{
    [Tooltip("Scene loaded when the player leaves the dungeon.")]
    [SerializeField] private string returnScene = "Planet-1-RobotWorld";
    [Tooltip("Collider the player must stand on. Empty = first BoxCollider in this room (the floor).")]
    [SerializeField] private Collider exitFloor;
    [Tooltip("How high above the floor still counts as standing on it.")]
    [SerializeField] private float detectHeight = 3f;

    [Header("Fall Off Map")]
    [Tooltip("Enemies this far below the lowest room are killed.")]
    [SerializeField] private float killDepth = 15f;

    private float killY = float.NegativeInfinity;
    private Transform player;
    private bool leaving;

    private IEnumerator Start()
    {
        if (exitFloor == null) exitFloor = GetComponentInChildren<BoxCollider>();

        // Rooms are generated in the same frame as this one; wait a frame so they all exist.
        yield return null;

        float lowest = float.PositiveInfinity;
        foreach (ProceduralDungeons.DungeonRoom room in FindObjectsByType<ProceduralDungeons.DungeonRoom>())
            lowest = Mathf.Min(lowest, room.transform.position.y);
        if (!float.IsPositiveInfinity(lowest)) killY = lowest - killDepth;
    }

    private void Update()
    {
        KillFallenEnemies();

        if (leaving || exitFloor == null) return;
        if (player == null)
        {
            GameObject found = GameObject.FindGameObjectWithTag("Player");
            if (found == null) return;
            player = found.transform;
        }

        // A dead or spectating player is on the way to the death screen. Don't offer them the exit.
        PlayerStats body = player.GetComponent<PlayerStats>();
        if (MpSpectate.IsSpectating || MpSpectate.WaitingForDeathScreen || MpDowned.IsDown || (body != null && body.isDead))
        {
            ShipCinematics.HidePrompt(this);
            return;
        }

        // The prompt shows everywhere in the dungeon, not only in the boss room.
        int alive = AliveEnemies();
        if (alive > 0 || !IsStandingOnExit(player.position))
        {
            ShipCinematics.ShowPrompt(this, alive == 0 ? "Dungeon clear: go to the boss room to leave"
                : alive == 1 ? "Defeat the last enemy to leave"
                : "Defeat all enemies to leave  <color=#FFD180>" + alive + " left</color>");
            return;
        }

        ShipCinematics.HidePrompt(this);
        leaving = true;
        LoadingScreen.Load(returnScene); // score + RunTimer are static, so they carry over
    }

    private bool IsStandingOnExit(Vector3 position)
    {
        Bounds bounds = exitFloor.bounds;
        bounds.Expand(new Vector3(0f, detectHeight * 2f, 0f)); // floor is paper-thin; count the space above it
        return position.x >= bounds.min.x && position.x <= bounds.max.x
            && position.z >= bounds.min.z && position.z <= bounds.max.z
            && position.y >= exitFloor.bounds.min.y - 0.5f && position.y <= exitFloor.bounds.max.y + detectHeight;
    }

    private static int AliveEnemies()
    {
        int count = 0;
        foreach (EnemyStats enemy in FindObjectsByType<EnemyStats>())
            if (!enemy.IsDead) count++;
        return count;
    }

    private void KillFallenEnemies()
    {
        if (float.IsNegativeInfinity(killY)) return;
        foreach (EnemyStats enemy in FindObjectsByType<EnemyStats>())
            if (!enemy.IsDead && enemy.transform.position.y < killY)
                enemy.Kill();
    }

    private void OnDisable() => ShipCinematics.HidePrompt(this);
}
