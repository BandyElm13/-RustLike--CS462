// This file was written or refactored with the assistance of AI coding tools
using System.Collections.Generic;
using UnityEngine;

public enum PowerupRarity { Common, Uncommon, Rare, SuperRare }

/// <summary>
/// Scatters powerups over the planet's surface (Planet-1-RobotWorld).
///  - Starts with Max Powerups (30), spread evenly around the whole planet.
///  - Whenever fewer than Refill Below (15) remain, adds Refill Amount (10) more into the emptiest areas
///    (never going over Max Powerups).
///  - Each spawn picks a type by rarity: every entry has a Rarity, and each rarity has a weight.
///  - Spots are on reachable ground: found by casting down from outside the planet (so never inside a
///    mesh), not too steep, with head room, and not up on roofs/rock tops (much higher than the ground).
/// </summary>
public class PowerupSpawner : MonoBehaviour
{
    [System.Serializable]
    public class Entry
    {
        public PowerupType type;
        public GameObject prefab;
        public PowerupRarity rarity;
    }

    [Header("Powerups")]
    [SerializeField] private Entry[] powerups =
    {
        new Entry { type = PowerupType.Health, rarity = PowerupRarity.Common },
        new Entry { type = PowerupType.Speed, rarity = PowerupRarity.Common },
        new Entry { type = PowerupType.JumpBoost, rarity = PowerupRarity.Common },
        new Entry { type = PowerupType.Ammo, rarity = PowerupRarity.Common },
        new Entry { type = PowerupType.Damage, rarity = PowerupRarity.Uncommon },
        new Entry { type = PowerupType.MegaLaser, rarity = PowerupRarity.SuperRare },
    };

    [Header("Rarity weights (higher = more often)")]
    [SerializeField] private float commonWeight = 10f;
    [SerializeField] private float uncommonWeight = 8f;
    [SerializeField] private float rareWeight = 2f;
    [SerializeField] private float superRareWeight = 1.2f;
    [Tooltip("Extra multiplier on the Mega Laser's weight only (1 = no buff). 3 takes it from about 3% of spawns to about 9%.")]
    [SerializeField] private float megaLaserWeightMultiplier = 3f;

    [Header("Amounts")]
    [SerializeField] private int maxPowerups = 30;
    [Tooltip("When fewer than this many are left on the planet, spawn more.")]
    [SerializeField] private int refillBelow = 15;
    [SerializeField] private int refillAmount = 10;
    [Tooltip("Seconds between checks for a refill.")]
    [SerializeField] private float checkInterval = 1f;

    [Header("Placement")]
    [Tooltip("Planet to cover. Empty = the GravityAttractor in the scene.")]
    [SerializeField] private GravityAttractor planet;
    [Tooltip("Steepest ground (degrees) a powerup may sit on.")]
    [SerializeField] private float maxSlope = 35f;
    [Tooltip("Free space needed above a spot (radius, height) so the player can reach it.")]
    [SerializeField] private float clearRadius = 0.8f;
    [SerializeField] private float clearHeight = 2.5f;
    [Tooltip("Reject spots this much higher than typical ground (roofs, rock tops).")]
    [SerializeField] private float maxAboveGround = 4f;
    [Tooltip("Candidate spots tested per powerup placed (more = more even, slower).")]
    [SerializeField] private int candidatesPerPowerup = 6;

    private float probeRadius;     // start rays this far from the center (outside everything)
    private float groundRadius;    // typical distance from the center to walkable ground
    private float nextCheck;

    private void Start()
    {
        if (planet == null) planet = GravityAttractor.Main != null ? GravityAttractor.Main : FindAnyObjectByType<GravityAttractor>();
        if (planet == null) { Debug.LogWarning("PowerupSpawner: no GravityAttractor (planet) in the scene.", this); return; }

        Physics.SyncTransforms(); // make sure the planet colliders are in place before the ground rays
        MeasurePlanet();
        if (MpPowerupSync.MaySpawn) Spawn(maxPowerups); // multiplayer: only one player spawns, the rest get copies
    }

    private void Update()
    {
        if (planet == null || Time.time < nextCheck) return;
        nextCheck = Time.time + checkInterval;

        if (!MpPowerupSync.MaySpawn) return;
        int count = Powerup.All.Count; // grabbed ones are gone; dropped and teammates' ones count too
        if (count < refillBelow)
            Spawn(count == 0 ? maxPowerups : Mathf.Min(refillAmount, maxPowerups - count));
    }

    // ------------------------------------------------------------------ placement

    private Vector3 Center => planet.Center;

    private void MeasurePlanet()
    {
        // Outer edge of everything on the planet = where rays start.
        float far = 0f;
        foreach (Collider c in planet.GetComponentsInChildren<Collider>())
        {
            if (c.isTrigger) continue;
            Bounds b = c.bounds;
            far = Mathf.Max(far, Vector3.Distance(Center, b.center) + b.extents.magnitude);
        }
        probeRadius = Mathf.Max(far, 10f) + 20f;

        // Typical ground height = median surface distance over many directions.
        var heights = new List<float>();
        foreach (Vector3 dir in Fibonacci(200, Quaternion.identity))
            if (CastSurface(dir, out RaycastHit hit)) heights.Add(Vector3.Distance(Center, hit.point));
        heights.Sort();
        groundRadius = heights.Count > 0 ? heights[heights.Count / 2] : probeRadius;
    }

    private void Spawn(int count)
    {
        if (count <= 0) return;

        // Candidate spots: an evenly spread set of directions (randomly turned each time), kept if valid.
        var candidates = new List<(Vector3 point, Vector3 up)>();
        int tries = Mathf.Max(count * candidatesPerPowerup, 60);
        foreach (Vector3 dir in Fibonacci(tries, Random.rotationUniform))
            if (TryGetSpot(dir, out Vector3 point, out Vector3 up)) candidates.Add((point, up));

        // Existing powerups count as taken so new ones fill the gaps.
        var taken = new List<Vector3>();
        foreach (Powerup p in Powerup.All) if (p != null) taken.Add(p.transform.position);

        // Farthest-point picking: each new powerup goes where it's farthest from all the others.
        for (int n = 0; n < count && candidates.Count > 0; n++)
        {
            int best = 0; float bestDist = -1f;
            for (int i = 0; i < candidates.Count; i++)
            {
                float d = float.MaxValue;
                foreach (Vector3 t in taken) d = Mathf.Min(d, (candidates[i].point - t).sqrMagnitude);
                if (d > bestDist) { bestDist = d; best = i; }
            }

            var spot = candidates[best];
            candidates.RemoveAt(best);
            GameObject prefab = PickPrefab();
            if (prefab == null) break;

            GameObject p = Instantiate(prefab, spot.point, Quaternion.FromToRotation(Vector3.up, spot.up), transform);
            MpPowerupSync.Spawned(p.GetComponent<Powerup>(), Vector3.zero);
            taken.Add(spot.point);
        }
    }

    private bool TryGetSpot(Vector3 dir, out Vector3 point, out Vector3 up)
    {
        point = default; up = dir;
        if (!CastSurface(dir, out RaycastHit hit)) return false;

        // Not too steep, and not on top of something tall (roof, rock).
        if (Vector3.Angle(hit.normal, dir) > maxSlope) return false;
        if (Vector3.Distance(Center, hit.point) > groundRadius + maxAboveGround) return false;

        // Head room: nothing in the space the player would stand in.
        // (starts a little above the ground so sloped ground beside the spot doesn't count)
        Vector3 bottom = hit.point + dir * (clearRadius + 0.6f);
        Vector3 top = hit.point + dir * Mathf.Max(clearHeight, clearRadius * 2f + 0.6f);
        if (Physics.CheckCapsule(bottom, top, clearRadius, ~0, QueryTriggerInteraction.Ignore)) return false;

        point = hit.point;
        up = dir;
        return true;
    }

    // Cast from outside the planet straight toward its center; the first thing hit is the outer surface.
    private bool CastSurface(Vector3 dir, out RaycastHit hit)
    {
        Vector3 from = Center + dir * probeRadius;
        bool found = false;
        hit = default;
        float best = float.MaxValue;
        foreach (RaycastHit h in Physics.RaycastAll(from, -dir, probeRadius, ~0, QueryTriggerInteraction.Ignore))
        {
            // ignore things that move (players, enemies, other powerups' physics)
            if (h.rigidbody != null) continue;
            if (h.distance < best) { best = h.distance; hit = h; found = true; }
        }
        return found;
    }

    // Evenly spaced directions over a sphere (golden-angle spiral).
    private static IEnumerable<Vector3> Fibonacci(int count, Quaternion rotation)
    {
        float golden = Mathf.PI * (3f - Mathf.Sqrt(5f));
        for (int i = 0; i < count; i++)
        {
            float y = 1f - 2f * (i + 0.5f) / count;
            float r = Mathf.Sqrt(1f - y * y);
            float a = golden * i;
            yield return rotation * new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
        }
    }

    // ------------------------------------------------------------------ rarity

    private float WeightOf(PowerupRarity r)
    {
        switch (r)
        {
            case PowerupRarity.Common: return commonWeight;
            case PowerupRarity.Uncommon: return uncommonWeight;
            case PowerupRarity.Rare: return rareWeight;
            default: return superRareWeight;
        }
    }

    // Weight of one entry: its rarity's weight, and the Mega Laser gets its extra buff on top.
    private float WeightOf(Entry e)
    {
        float w = Mathf.Max(0f, WeightOf(e.rarity));
        if (e.type == PowerupType.MegaLaser) w *= Mathf.Max(0f, megaLaserWeightMultiplier);
        return w;
    }

    private GameObject PickPrefab()
    {
        float total = 0f;
        foreach (Entry e in powerups) if (e.prefab != null) total += WeightOf(e);
        if (total <= 0f) return null;

        float roll = Random.value * total;
        foreach (Entry e in powerups)
        {
            if (e.prefab == null) continue;
            roll -= WeightOf(e);
            if (roll <= 0f) return e.prefab;
        }
        return null;
    }
}
