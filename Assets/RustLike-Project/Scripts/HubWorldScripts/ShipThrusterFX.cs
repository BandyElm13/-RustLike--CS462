using System;
using UnityEngine;
using UnityEngine.Audio;

/// <summary>
/// One-file ship thrust audio + engine VFX. Put this on the Starship (Hub and the
/// landed rocket in a planet scene, which is also named Starship).
///
/// No other scripts need to change. Thrust is driven by the ship flags
/// (IsTravelling, LandLaunch IsBusy, and a planet-scene take-off). Looking at a
/// monitor does not count. Speed-based detection is off by default, because
/// orbit follow can spike relative speed while the ship is parked.
///
/// Audio: looping thrust (volume + pitch follow thrust) and an optional idle hum,
/// plus one-shot ignition and a landing thud. If you leave the clip slots empty,
/// a procedural rumble + mid roar + crackle is generated in code so it works
/// immediately. Volumes are multiplied by GameAudioSettings.Sfx (the SFX slider).
///
/// VFX: a local-space flame and smoke plume at each nozzle, an engine glow light,
/// an ignition burst, and a ground dust burst on take-off / landing. All built in
/// code; no particle assets required.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(200)] // after PlanetaryInjectionTransition (100) and LandLaunchScript (110)
public class ShipThrusterFX : MonoBehaviour
{
    // ------------------------------------------------------------------ references

    [Header("Ship")]
    [Tooltip("The moving ship / rocket root. Empty = this object, or the Ship on a PlanetaryInjectionTransition.")]
    [SerializeField] private Transform ship;
    [Tooltip("Engine nozzles (flame comes out of these, along their forward axis). Empty = one nozzle is created behind the ship.")]
    [SerializeField] private Transform[] nozzles;
    [Tooltip("When no nozzles are assigned, place one this many ship-lengths behind the centre, along -forward.")]
    [SerializeField] private float autoNozzleDistance = 0.7f;
    [Tooltip("Local direction of the exhaust when auto-placing a nozzle (default = out the back).")]
    [SerializeField] private Vector3 autoNozzleDirection = Vector3.back;
    [Tooltip("Flip the exhaust direction (for both auto and assigned nozzles). The cone meshes themselves are not rotated.")]
    [SerializeField] private bool flipNozzle;
    [Tooltip("Which way the flame shoots. Auto = away from the ship's centre (best when the cone meshes are rotated).")]
    [SerializeField] private ExhaustAxisMode exhaustAxis = ExhaustAxisMode.Auto;

    public enum ExhaustAxisMode
    {
        Auto,
        NozzleForward,
        NozzleBack,
        NozzleUp,
        NozzleDown,
        NozzleRight,
        NozzleLeft,
        ShipBack,
        ShipForward
    }

    // ------------------------------------------------------------------ audio clips (optional)

    [Header("Audio clips (optional — leave empty to use the built-in rocket rumble)")]
    [SerializeField] private AudioClip thrustLoopClip;
    [SerializeField] private AudioClip idleHumClip;
    [SerializeField] private AudioClip ignitionClip;
    [SerializeField] private AudioClip thudClip;

    [Header("Audio mix")]
    [SerializeField, Range(0f, 1f)] private float masterVolume = 0.85f;
    [SerializeField, Range(0f, 1f)] private float rumbleVolume = 0.7f;
    [SerializeField, Range(0f, 1f)] private float roarVolume = 0.8f;
    [SerializeField, Range(0f, 1f)] private float crackleVolume = 0.45f;
    [SerializeField, Range(0f, 1f)] private float idleVolume = 0.22f;
    [SerializeField, Range(0f, 1f)] private float ignitionVolume = 0.9f;
    [SerializeField, Range(0f, 1f)] private float thudVolume = 0.8f;
    [Tooltip("0 = 2D (recommended: you ride inside the ship). 1 = 3D, which will go silent at solar-system distances.")]
    [SerializeField, Range(0f, 1f)] private float spatialBlend = 0f;
    [Tooltip("Optional mixer group. Empty = the default SFX path (GameAudioSettings.Sfx still applies).")]
    [SerializeField] private AudioMixerGroup mixerGroup;
    [Tooltip("Seconds to fade loops in and out so they never pop.")]
    [SerializeField] private float fadeSeconds = 0.35f;

    // ------------------------------------------------------------------ movement

    [Header("Movement")]
    [Tooltip("Speed (units/sec, relative to the current planet) that counts as full thrust. Inter-planet trips are several thousand.")]
    [SerializeField] private float maxSpeed = 4000f;
    [Tooltip("Relative speeds below this are treated as parked / idle.")]
    [SerializeField] private float minSpeed = 8f;
    [Tooltip("Floor for how hard the engines run during a launch, landing, or planet-to-planet burn.")]
    [SerializeField, Range(0f, 1f)] private float cinematicThrust = 0.7f;
    [Tooltip("OFF (recommended): engines only run during a real trip, landing, launch, or planet take-off. ON also uses speed relative to the current planet (can false-trigger while parked).")]
    [SerializeField] private bool useSpeedDetection = false;

    // ------------------------------------------------------------------ vfx

    [Header("Engine VFX")]
    [SerializeField] private bool enableVfx = true;
    [SerializeField] private bool enableGlow = true;
    [SerializeField] private bool enableDust = true;
    [Tooltip("Scales every plume (1 = size taken from each cone, or from Flame Length / Width).")]
    [SerializeField] private float flameSizeMultiplier = 1f;
    [Tooltip("Plume length in world units. 0 = automatic from that nozzle's cone size.")]
    [SerializeField] private float flameLength = 0f;
    [Tooltip("Plume width in world units (cone radius at the nozzle tip). 0 = automatic from that nozzle's cone size.")]
    [SerializeField] private float flameWidth = 0f;
    [SerializeField] private Color flameColor = new Color(1f, 0.72f, 0.25f, 1f);
    [SerializeField] private Color smokeColor = new Color(0.18f, 0.16f, 0.14f, 0.55f);
    [SerializeField] private Color glowColor = new Color(1f, 0.5f, 0.15f, 1f);
    [Tooltip("How close to a planet's surface (as a multiple of its radius + ship size) a burn has to be to kick up dust.")]
    [SerializeField] private float dustNearSurface = 1.8f;

    // ------------------------------------------------------------------ runtime

    private PlanetaryInjectionTransition pit;
    private LandLaunchScript landLaunch;
    private Transform planetSample;

    private AudioSource rumbleSrc, roarSrc, crackleSrc, idleSrc, oneShotSrc;
    private AudioClip procRumble, procRoar, procCrackle, procIdle, procIgnition, procThud;
    private bool proceduralThrust;

    private float thrust;          // 0-1, smoothed
    private float thrustVel;
    private float lastSpeed;
    private Vector3 lastPos;
    private Vector3 lastPlanetPos;
    private bool hasSample;
    private bool hasPlanetSample;
    private bool wasCinematic;
    private bool wasTravelling;
    private bool wasBusy;
    private float igniteCooldown;
    private float thudCooldown;
    private float shipSize = 5f;

    private struct NozzleFx
    {
        public Transform node;
        public Transform fxRoot;
        public ParticleSystem flame;
        public ParticleSystem smoke;
        public Light glow;
        public float width;
        public float length;
    }

    private NozzleFx[] fx = new NozzleFx[0];
    private ParticleSystem dust;
    private Material flameMat, smokeMat, dustMat;
    private float dustSize = 2f;

    private const float MinVol = 0.0001f;

    // ------------------------------------------------------------------ setup

    private void Awake()
    {
        if (ship == null)
        {
            pit = GetComponent<PlanetaryInjectionTransition>()
                  ?? GetComponentInParent<PlanetaryInjectionTransition>();
            if (pit != null && pit.Ship != null) ship = pit.Ship;
            else ship = transform;
        }

        if (pit == null)
            pit = ship.GetComponent<PlanetaryInjectionTransition>()
                  ?? ship.GetComponentInParent<PlanetaryInjectionTransition>()
                  ?? GetComponentInChildren<PlanetaryInjectionTransition>()
                  ?? FindAnyObjectByType<PlanetaryInjectionTransition>();

        landLaunch = ship.GetComponentInChildren<LandLaunchScript>(true)
                     ?? FindAnyObjectByType<LandLaunchScript>();

        shipSize = MeasureShip();
        BuildAudio();
        if (enableVfx) BuildVfx();

        GameAudioSettings.Changed += ApplyVolumes;
    }

    private void OnDestroy()
    {
        GameAudioSettings.Changed -= ApplyVolumes;
        if (flameMat != null) Destroy(flameMat);
        if (smokeMat != null) Destroy(smokeMat);
        if (dustMat != null) Destroy(dustMat);
    }

    private void OnDisable()
    {
        thrust = 0f;
        SetLoopVolume(rumbleSrc, 0f);
        SetLoopVolume(roarSrc, 0f);
        SetLoopVolume(crackleSrc, 0f);
        SetLoopVolume(idleSrc, 0f);
        SetEmission(0f);
        if (dust != null) { var e = dust.emission; e.rateOverTime = 0f; }
    }

    private float MeasureShip()
    {
        if (pit != null && pit.isActiveAndEnabled && pit.ShipSize() > 0.5f)
            return pit.ShipSize();

        bool any = false;
        Bounds b = default;
        Renderer[] rs = ship.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < rs.Length; i++)
        {
            if (rs[i] is ParticleSystemRenderer) continue;
            if (!any) { b = rs[i].bounds; any = true; }
            else b.Encapsulate(rs[i].bounds);
        }
        return any ? Mathf.Max(0.5f, Mathf.Max(b.extents.x, Mathf.Max(b.extents.y, b.extents.z))) : 5f;
    }

    // ------------------------------------------------------------------ audio construction

    private void BuildAudio()
    {
        proceduralThrust = thrustLoopClip == null;
        if (proceduralThrust)
        {
            procRumble = MakeRumbleClip();
            procRoar = MakeRoarClip();
            procCrackle = MakeCrackleClip();
        }
        if (idleHumClip == null) procIdle = MakeIdleClip();
        if (ignitionClip == null) procIgnition = MakeIgnitionClip();
        if (thudClip == null) procThud = MakeThudClip();

        if (proceduralThrust)
        {
            rumbleSrc = MakeLoop("ThrustRumble", procRumble, 0.7f);
            roarSrc = MakeLoop("ThrustRoar", procRoar, 1f);
            crackleSrc = MakeLoop("ThrustCrackle", procCrackle, 1.05f);
        }
        else
        {
            rumbleSrc = MakeLoop("ThrustLoop", thrustLoopClip, 1f);
        }

        idleSrc = MakeLoop("IdleHum", idleHumClip != null ? idleHumClip : procIdle, 0.85f);
        oneShotSrc = MakeSource("ThrusterOneShot", false, 1f);
        ApplyVolumes();
    }

    private AudioSource MakeLoop(string name, AudioClip clip, float pitch)
    {
        AudioSource s = MakeSource(name, true, pitch);
        s.clip = clip;
        s.volume = 0f;
        if (clip != null) s.Play();
        return s;
    }

    private AudioSource MakeSource(string name, bool loop, float pitch)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(transform, false);
        AudioSource s = go.AddComponent<AudioSource>();
        s.playOnAwake = false;
        s.loop = loop;
        s.pitch = pitch;
        s.spatialBlend = spatialBlend;
        s.dopplerLevel = 0f;
        s.minDistance = shipSize;
        s.maxDistance = Mathf.Max(50f, shipSize * 40f);
        s.rolloffMode = AudioRolloffMode.Linear;
        s.outputAudioMixerGroup = mixerGroup;
        s.priority = 64;
        return s;
    }

    private float Sfx => Mathf.Clamp01(GameAudioSettings.Sfx) * Mathf.Clamp01(masterVolume);

    private void ApplyVolumes()
    {
        // Live loops pick this up next LateUpdate; keep one-shots correct immediately.
        if (oneShotSrc != null) oneShotSrc.spatialBlend = spatialBlend;
    }

    private static void SetLoopVolume(AudioSource s, float vol)
    {
        if (s == null) return;
        s.volume = vol;
        if (vol <= MinVol)
        {
            if (s.isPlaying && s.volume <= MinVol) { /* stay playing silent — avoids start pops */ }
        }
        else if (s.clip != null && !s.isPlaying) s.Play();
    }

    // ------------------------------------------------------------------ clip synthesis (built once, then looped)

    private static AudioClip MakeClip(string name, int hz, float seconds, Func<int, int, float, float> sample, float fadeSec)
    {
        int n = Mathf.Max(256, Mathf.RoundToInt(hz * seconds));
        float[] data = new float[n];
        float peak = 0.0001f;
        for (int i = 0; i < n; i++)
        {
            data[i] = sample(i, hz, i / (float)hz);
            float a = Mathf.Abs(data[i]);
            if (a > peak) peak = a;
        }
        float gain = 0.85f / peak;
        int fade = Mathf.Clamp(Mathf.RoundToInt(hz * fadeSec), 16, n / 8);
        for (int i = 0; i < n; i++)
        {
            float e = 1f;
            if (i < fade) e = i / (float)fade;
            if (i > n - fade) e = Math.Min(e, (n - 1 - i) / (float)fade);
            data[i] *= gain * e;
        }
        AudioClip clip = AudioClip.Create(name, n, 1, hz, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static float Hash(int i, int seed)
    {
        // Deterministic "random" in [-1, 1] — stable across play sessions.
        uint n = (uint)(i * 747796405 + seed * 2891336453);
        n = (n << 13) ^ n;
        n = n * (n * n * 15731 + 789221) + 1376312589;
        return (n / (float)uint.MaxValue) * 2f - 1f;
    }

    private static AudioClip MakeRumbleClip()
    {
        float brown = 0f;
        return MakeClip("ProcShipRumble", 22050, 4f, (i, hz, t) =>
        {
            float white = Hash(i, 11);
            brown = (brown + 0.02f * white) * 0.985f;
            float low =
                0.45f * Mathf.Sin(6.2831853f * 37f * t) +
                0.32f * Mathf.Sin(6.2831853f * 53f * t + 0.7f) +
                0.22f * Mathf.Sin(6.2831853f * 71f * t + 1.4f) +
                0.12f * Mathf.Sin(6.2831853f * 23f * t + 0.2f);
            // Slow "turbine" wobble so the loop does not sound static.
            float wobble = 1f + 0.08f * Mathf.Sin(6.2831853f * 0.7f * t);
            return (brown * 1.6f + low * 0.7f) * wobble;
        }, 0.08f);
    }

    private static AudioClip MakeRoarClip()
    {
        // Pink-ish mid roar (Paul Kellet-style filter).
        float b0 = 0f, b1 = 0f, b2 = 0f, lp = 0f;
        return MakeClip("ProcShipRoar", 22050, 3f, (i, hz, t) =>
        {
            float w = Hash(i, 29);
            b0 = 0.99765f * b0 + w * 0.0990460f;
            b1 = 0.96300f * b1 + w * 0.2965164f;
            b2 = 0.57000f * b2 + w * 1.0526913f;
            float pink = b0 + b1 + b2 + w * 0.1848f;
            lp += 0.18f * (pink - lp); // tame the highs
            float pulse = 1f + 0.15f * Mathf.Sin(6.2831853f * 11f * t);
            return lp * pulse;
        }, 0.06f);
    }

    private static AudioClip MakeCrackleClip()
    {
        float env = 0f, burst = 0f;
        return MakeClip("ProcShipCrackle", 22050, 3f, (i, hz, t) =>
        {
            // Occasional combustion pops.
            if (Hash(i, 41) > 0.992f)
            {
                env = 1f;
                burst = 200f + 800f * (0.5f + 0.5f * Hash(i, 43));
            }
            env *= 0.94f;
            float pop = env * Hash(i, 47) * Mathf.Sin(6.2831853f * burst * t);
            float hiss = Hash(i, 53) * 0.04f;
            return pop * 0.9f + hiss;
        }, 0.05f);
    }

    private static AudioClip MakeIdleClip()
    {
        float brown = 0f;
        return MakeClip("ProcShipIdle", 22050, 4f, (i, hz, t) =>
        {
            brown = (brown + 0.015f * Hash(i, 61)) * 0.99f;
            return brown * 0.7f
                 + 0.35f * Mathf.Sin(6.2831853f * 42f * t)
                 + 0.2f * Mathf.Sin(6.2831853f * 84f * t + 0.3f)
                 + 0.08f * Mathf.Sin(6.2831853f * 11f * t);
        }, 0.1f);
    }

    private static AudioClip MakeIgnitionClip()
    {
        return MakeClip("ProcShipIgnition", 22050, 0.9f, (i, hz, t) =>
        {
            float boom = Mathf.Exp(-t * 6f) * Mathf.Sin(6.2831853f * (90f - 50f * t) * t);
            float whoosh = Mathf.Exp(-t * 3.5f) * Hash(i, 71);
            float crack = (t < 0.25f ? (1f - t / 0.25f) : 0f) * Hash(i, 73) * 0.5f;
            return boom * 0.9f + whoosh * 0.55f + crack;
        }, 0.01f);
    }

    private static AudioClip MakeThudClip()
    {
        return MakeClip("ProcShipThud", 22050, 0.7f, (i, hz, t) =>
        {
            float boom = Mathf.Exp(-t * 8f) * Mathf.Sin(6.2831853f * (55f - 25f * t) * t);
            float body = Mathf.Exp(-t * 5f) * Hash(i, 83) * 0.4f;
            return boom + body;
        }, 0.01f);
    }

    // ------------------------------------------------------------------ vfx construction

    private void BuildVfx()
    {
        flameMat = MakeParticleMat(true, flameColor);
        smokeMat = MakeParticleMat(false, smokeColor);
        dustMat = MakeParticleMat(false, new Color(0.45f, 0.38f, 0.28f, 0.7f));
        if (flameMat == null) { enableVfx = false; return; }

        Transform[] list = nozzles;
        if (list == null || list.Length == 0 || AllNull(list))
            list = new[] { CreateAutoNozzle() };

        int count = 0;
        for (int i = 0; i < list.Length; i++) if (list[i] != null) count++;
        fx = new NozzleFx[count];
        int k = 0;
        float widthSum = 0f;
        for (int i = 0; i < list.Length; i++)
        {
            if (list[i] == null) continue;
            fx[k] = BuildNozzle(list[i]);
            widthSum += fx[k].width;
            k++;
        }
        dustSize = k > 0 ? Mathf.Max(0.6f, (widthSum / k) * 4f) : 2f;

        if (enableDust) dust = CreateDust();
    }

    private static bool AllNull(Transform[] a)
    {
        for (int i = 0; i < a.Length; i++) if (a[i] != null) return false;
        return true;
    }

    private Transform CreateAutoNozzle()
    {
        Vector3 dir = autoNozzleDirection.sqrMagnitude > 0.0001f ? autoNozzleDirection.normalized : Vector3.back;
        GameObject go = new GameObject("ThrusterNozzle");
        go.transform.SetParent(ship, false);
        go.transform.localPosition = dir * (autoNozzleDistance * shipSize / Mathf.Max(0.01f, Mathf.Abs(ship.lossyScale.x)));
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = Vector3.one;
        return go.transform;
    }

    private NozzleFx BuildNozzle(Transform node)
    {
        NozzleFx n = new NozzleFx { node = node };

        Bounds bounds;
        bool hasBounds = TryCombinedBounds(node, out bounds);
        Vector3 exhaust = ExhaustDirection(node, hasBounds ? bounds.center : node.position);
        if (flipNozzle) exhaust = -exhaust;

        Vector3 tip = hasBounds ? BoundsFarPoint(bounds, exhaust) : node.position;
        MeasureNozzleSize(hasBounds, bounds, exhaust, out n.width, out n.length);

        // Child holds the particles. Counter-scale it so local units = world units
        // (the Starship is scaled 0.7, and the cones may have their own scale).
        GameObject rootGo = new GameObject("ThrusterFX");
        Transform root = rootGo.transform;
        root.SetParent(node, true);
        root.position = tip;
        Vector3 up = Vector3.Cross(exhaust, ship != null ? ship.up : Vector3.up);
        if (up.sqrMagnitude < 0.001f) up = Vector3.Cross(exhaust, Vector3.right);
        if (up.sqrMagnitude < 0.001f) up = Vector3.up;
        root.rotation = Quaternion.LookRotation(exhaust, up.normalized);
        NeutralizeParentScale(root);
        n.fxRoot = root;

        n.flame = CreatePlume(root, "EngineFlame", flameMat, true, n.width, n.length);
        n.smoke = CreatePlume(root, "EngineSmoke", smokeMat, false, n.width, n.length);
        if (enableGlow)
        {
            GameObject lg = new GameObject("EngineGlow");
            lg.transform.SetParent(root, false);
            Light light = lg.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = glowColor;
            light.intensity = 0f;
            light.range = Mathf.Clamp(n.width * 5f, 0.4f, 8f);
            light.shadows = LightShadows.None;
            n.glow = light;
        }
        return n;
    }

    /// <summary>Make this child's lossy scale (1,1,1) so particle sizes are in world units.</summary>
    private static void NeutralizeParentScale(Transform child)
    {
        child.localScale = Vector3.one;
        Vector3 lossy = child.lossyScale;
        child.localScale = new Vector3(
            1f / Mathf.Max(0.0001f, Mathf.Abs(lossy.x)),
            1f / Mathf.Max(0.0001f, Mathf.Abs(lossy.y)),
            1f / Mathf.Max(0.0001f, Mathf.Abs(lossy.z)));
    }

    private Vector3 ExhaustDirection(Transform node, Vector3 fromPoint)
    {
        Vector3 dir = Vector3.zero;
        switch (exhaustAxis)
        {
            case ExhaustAxisMode.NozzleForward: dir = node.forward; break;
            case ExhaustAxisMode.NozzleBack: dir = -node.forward; break;
            case ExhaustAxisMode.NozzleUp: dir = node.up; break;
            case ExhaustAxisMode.NozzleDown: dir = -node.up; break;
            case ExhaustAxisMode.NozzleRight: dir = node.right; break;
            case ExhaustAxisMode.NozzleLeft: dir = -node.right; break;
            case ExhaustAxisMode.ShipForward: dir = ship != null ? ship.forward : node.forward; break;
            case ExhaustAxisMode.ShipBack: dir = ship != null ? -ship.forward : -node.forward; break;
            default:
            {
                // Auto: point away from the ship's bounds centre so a -90° cone still exhausts outward.
                Vector3 origin = ShipCentre();
                dir = fromPoint - origin;
                if (dir.sqrMagnitude < 0.0001f)
                    dir = ship != null ? -ship.forward : -node.forward;
                break;
            }
        }
        if (dir.sqrMagnitude < 0.0001f) dir = Vector3.back;
        return dir.normalized;
    }

    private Vector3 ShipCentre()
    {
        if (ship == null) return transform.position;
        Bounds b;
        if (TryCombinedBounds(ship, out b)) return b.center;
        return ship.position;
    }

    private static bool TryCombinedBounds(Transform root, out Bounds bounds)
    {
        bounds = default;
        bool any = false;
        Renderer[] rs = root.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < rs.Length; i++)
        {
            Renderer r = rs[i];
            if (r == null || r is ParticleSystemRenderer) continue;
            if (!any) { bounds = r.bounds; any = true; }
            else bounds.Encapsulate(r.bounds);
        }
        return any;
    }

    private static Vector3 BoundsFarPoint(Bounds b, Vector3 dir)
    {
        Vector3 e = b.extents;
        float along = Mathf.Abs(dir.x) * e.x + Mathf.Abs(dir.y) * e.y + Mathf.Abs(dir.z) * e.z;
        return b.center + dir * along;
    }

    private void MeasureNozzleSize(bool hasBounds, Bounds b, Vector3 exhaust, out float width, out float length)
    {
        float autoWidth = 0.4f;
        float autoLength = 2f;
        if (hasBounds)
        {
            Vector3 e = b.extents;
            float halfLen = Mathf.Abs(exhaust.x) * e.x + Mathf.Abs(exhaust.y) * e.y + Mathf.Abs(exhaust.z) * e.z;
            float halfWid = Mathf.Max(
                (1f - Mathf.Abs(exhaust.x)) * e.x,
                Mathf.Max((1f - Mathf.Abs(exhaust.y)) * e.y, (1f - Mathf.Abs(exhaust.z)) * e.z));
            autoWidth = Mathf.Max(0.08f, halfWid * 2f);
            autoLength = Mathf.Max(autoWidth * 3.5f, halfLen * 1.25f);
        }

        float mul = Mathf.Max(0.05f, flameSizeMultiplier);
        width = (flameWidth > 0.001f ? flameWidth : autoWidth) * mul;
        length = (flameLength > 0.001f ? flameLength : autoLength) * mul;
        width = Mathf.Max(0.05f, width);
        length = Mathf.Max(width * 1.5f, length);
    }

    private ParticleSystem CreatePlume(Transform parent, string name, Material mat, bool flame, float width, float length)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        float life = flame ? 0.14f : 0.4f;
        float speed = Mathf.Max(0.2f, length / life);

        var main = ps.main;
        main.playOnAwake = false;
        main.loop = true;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.scalingMode = ParticleSystemScalingMode.Local; // parent scale already neutralized
        main.maxParticles = flame ? 80 : 64;
        main.gravityModifier = 0f;
        main.startLifetime = flame
            ? new ParticleSystem.MinMaxCurve(life * 0.7f, life * 1.15f)
            : new ParticleSystem.MinMaxCurve(life * 0.8f, life * 1.5f);
        main.startSpeed = flame
            ? new ParticleSystem.MinMaxCurve(speed * 0.85f, speed * 1.15f)
            : new ParticleSystem.MinMaxCurve(speed * 0.45f, speed * 0.75f);
        main.startSize = flame
            ? new ParticleSystem.MinMaxCurve(width * 0.45f, width * 0.85f)
            : new ParticleSystem.MinMaxCurve(width * 0.7f, width * 1.2f);
        main.startColor = flame ? (Color)flameColor : (Color)smokeColor;
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.2831853f);

        var em = ps.emission;
        em.enabled = true;
        em.rateOverTime = 0f;

        var sh = ps.shape;
        sh.enabled = true;
        sh.shapeType = ParticleSystemShapeType.Cone;
        sh.angle = flame ? 7f : 14f;
        sh.radius = Mathf.Max(0.01f, width * 0.35f);
        sh.radiusThickness = 1f;
        sh.alignToDirection = false;

        var col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient g = new Gradient();
        if (flame)
        {
            g.SetKeys(
                new[]
                {
                    new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(flameColor, 0.25f),
                    new GradientColorKey(new Color(1f, 0.25f, 0.04f, 1f), 0.7f)
                },
                new[]
                {
                    new GradientAlphaKey(1f, 0f),
                    new GradientAlphaKey(0.9f, 0.4f),
                    new GradientAlphaKey(0f, 1f)
                });
        }
        else
        {
            Color c = smokeColor;
            g.SetKeys(
                new[] { new GradientColorKey(c, 0f), new GradientColorKey(new Color(0.08f, 0.08f, 0.08f, 1f), 1f) },
                new[] { new GradientAlphaKey(c.a, 0f), new GradientAlphaKey(c.a * 0.5f, 0.4f), new GradientAlphaKey(0f, 1f) });
        }
        col.color = g;

        var sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, flame
            ? AnimationCurve.EaseInOut(0f, 1f, 1f, 0.2f)
            : AnimationCurve.Linear(0f, 0.6f, 1f, 1.5f));

        var pr = go.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = mat;
        pr.renderMode = ParticleSystemRenderMode.Billboard;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        pr.receiveShadows = false;
        pr.lengthScale = 1.2f;

        ps.Play();
        return ps;
    }

    private ParticleSystem CreateDust()
    {
        GameObject go = new GameObject("TakeoffDust");
        go.transform.SetParent(ship, false);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        float d = Mathf.Max(0.8f, dustSize);

        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Shape;
        main.gravityModifier = 0.15f;
        main.maxParticles = 80;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.4f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(d * 0.5f, d * 1.4f);
        main.startSize = new ParticleSystem.MinMaxCurve(d * 0.25f, d * 0.7f);
        main.startColor = new Color(0.5f, 0.42f, 0.3f, 0.65f);

        var em = ps.emission;
        em.enabled = true;
        em.rateOverTime = 0f;

        var sh = ps.shape;
        sh.enabled = true;
        sh.shapeType = ParticleSystemShapeType.Hemisphere;
        sh.radius = d * 0.6f;

        var col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(new Color(0.55f, 0.45f, 0.3f, 1f), 0f), new GradientColorKey(new Color(0.2f, 0.18f, 0.15f, 1f), 1f) },
            new[] { new GradientAlphaKey(0.7f, 0f), new GradientAlphaKey(0f, 1f) });
        col.color = g;

        var sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.5f, 1f, 2.2f));

        var pr = go.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = dustMat != null ? dustMat : smokeMat;
        pr.renderMode = ParticleSystemRenderMode.Billboard;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        return ps;
    }

    private Material MakeParticleMat(bool additive, Color color)
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (sh == null) sh = Shader.Find("Particles/Standard Unlit");
        if (sh == null) sh = Shader.Find("Sprites/Default");
        if (sh == null)
        {
            Material res = Resources.Load<Material>("HitFlash");
            if (res == null) res = Resources.Load<Material>("StarGlow");
            if (res == null)
            {
                Debug.LogWarning(name + ": ShipThrusterFX could not find a particle shader or Resources material. VFX is off.", this);
                return null;
            }
            Material copy = new Material(res);
            if (copy.HasProperty("_BaseColor")) copy.SetColor("_BaseColor", color);
            if (copy.HasProperty("_Color")) copy.SetColor("_Color", color);
            return copy;
        }

        Material m = new Material(sh);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Color")) m.SetColor("_Color", color);
        // Transparent / additive where the shader supports it (URP Particles Unlit: _Surface 1, _Blend 1 = additive).
        if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
        if (m.HasProperty("_Blend")) m.SetFloat("_Blend", additive ? 1f : 0f);
        if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
        m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetInt("_DstBlend", additive
            ? (int)UnityEngine.Rendering.BlendMode.One
            : (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        if (additive) m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
        m.renderQueue = 3000;
        m.SetOverrideTag("RenderType", "Transparent");
        return m;
    }

    // ------------------------------------------------------------------ update

    private void LateUpdate()
    {
        if (ship == null) return;

        float dt = Mathf.Max(Time.deltaTime, 0.0001f);
        float target = MeasureThrust(dt, out bool igniteNow, out bool thudNow, out bool nearSurface);

        float fade = Mathf.Max(0.05f, fadeSeconds);
        thrust = Mathf.SmoothDamp(thrust, target, ref thrustVel, fade, 8f, dt);
        thrust = Mathf.Clamp01(thrust);

        if (igniteCooldown > 0f) igniteCooldown -= dt;
        if (thudCooldown > 0f) thudCooldown -= dt;

        if (igniteNow && igniteCooldown <= 0f)
        {
            igniteCooldown = 0.8f;
            PlayOneShot(ignitionClip != null ? ignitionClip : procIgnition, ignitionVolume);
            IgnitionBurst();
            if (nearSurface) DustBurst();
        }
        if (thudNow && thudCooldown <= 0f)
        {
            thudCooldown = 0.8f;
            PlayOneShot(thudClip != null ? thudClip : procThud, thudVolume);
            if (nearSurface) DustBurst();
        }

        ApplyAudio(dt);
        SetEmission(thrust);
    }

    private float MeasureThrust(float dt, out bool igniteNow, out bool thudNow, out bool nearSurface)
    {
        igniteNow = false;
        thudNow = false;
        nearSurface = NearSurface(out PlanetOrbit planet);

        // Real burns only. Monitor zoom also sets ShipCinematics.IsPlaying, but it leaves
        // the ship parked, so it must not light the engines.
        bool travelling = pit != null && pit.isActiveAndEnabled && pit.IsTravelling;
        bool landingOrLaunch = landLaunch != null && landLaunch.isActiveAndEnabled && landLaunch.IsBusy;
        bool planetTakeoff = ShipCinematics.IsPlaying && (pit == null || !pit.isActiveAndEnabled);
        bool enginesOn = travelling || landingOrLaunch || planetTakeoff;

        // Ignition / thud / dust only on those flag transitions — never on a speed spike.
        if (enginesOn && !wasTravelling && !wasBusy && !wasCinematic) igniteNow = true;
        if (!enginesOn && (wasTravelling || wasBusy || wasCinematic)) thudNow = true;

        wasTravelling = travelling;
        wasBusy = landingOrLaunch;
        wasCinematic = planetTakeoff;

        float target = enginesOn ? cinematicThrust : 0f;

        if (useSpeedDetection && !enginesOn)
        {
            bool parked = pit != null && pit.isActiveAndEnabled && pit.IsParked;
            if (!parked)
            {
                float speed = SampleRelativeSpeed(dt, planet);
                if (speed > minSpeed && maxSpeed > minSpeed)
                    target = Mathf.Max(target, Mathf.Clamp01(Mathf.Pow((speed - minSpeed) / (maxSpeed - minSpeed), 0.5f)));
            }
        }

        return target;
    }

    private float SampleRelativeSpeed(float dt, PlanetOrbit planet)
    {
        Vector3 pos = ship.position;
        Vector3 planetVel = Vector3.zero;
        Transform p = planet != null ? planet.transform : null;
        if (p != null)
        {
            if (hasPlanetSample && planetSample == p)
                planetVel = (p.position - lastPlanetPos) / dt;
            lastPlanetPos = p.position;
            planetSample = p;
            hasPlanetSample = true;
        }
        else hasPlanetSample = false;

        float speed = 0f;
        if (hasSample)
        {
            Vector3 delta = pos - lastPos;
            float maxStep = Mathf.Max(maxSpeed, 1f) * dt * 8f;
            if (delta.magnitude <= maxStep)
                speed = (delta / dt - planetVel).magnitude;
        }
        lastPos = pos;
        hasSample = true;
        lastSpeed = speed;
        return speed;
    }

    private bool NearSurface(out PlanetOrbit planet)
    {
        planet = null;
        if (pit != null && pit.isActiveAndEnabled) planet = pit.CurrentPlanet;
        if (planet != null)
        {
            float dist = Vector3.Distance(ship.position, planet.transform.position);
            float surface = planet.SurfaceRadius + shipSize;
            return dist < surface * Mathf.Max(1f, dustNearSurface);
        }

        // Planet scene: no PlanetOrbit. If a GravityAttractor exists, use distance to its centre.
        GravityAttractor a = GravityAttractor.Main;
        if (a == null) a = FindAnyObjectByType<GravityAttractor>();
        if (a != null)
        {
            float dist = Vector3.Distance(ship.position, a.Center);
            // Take-off height is ~120 on Planet 1; treat anything under a few hundred as "near the pad".
            return dist < 400f + shipSize * 4f;
        }

        // No planet data (flat scene): a cinematic ignition still gets dust.
        return !((pit != null) && pit.isActiveAndEnabled);
    }

    private void ApplyAudio(float dt)
    {
        float sfx = Sfx;
        float t = thrust;
        // Ease so mid-thrust already sounds like a real burn.
        float te = t * t * (3f - 2f * t);

        if (proceduralThrust)
        {
            SetLoopVolume(rumbleSrc, Mathf.Clamp01(te * rumbleVolume) * sfx);
            SetLoopVolume(roarSrc, Mathf.Clamp01(te * roarVolume) * sfx);
            SetLoopVolume(crackleSrc, Mathf.Clamp01(Mathf.Pow(te, 1.4f) * crackleVolume) * sfx);
            if (rumbleSrc != null) rumbleSrc.pitch = Mathf.Lerp(0.72f, 1.12f, te);
            if (roarSrc != null) roarSrc.pitch = Mathf.Lerp(0.85f, 1.18f, te);
            if (crackleSrc != null) crackleSrc.pitch = Mathf.Lerp(0.9f, 1.25f, te);
        }
        else
        {
            SetLoopVolume(rumbleSrc, Mathf.Clamp01(te) * rumbleVolume * sfx);
            if (rumbleSrc != null) rumbleSrc.pitch = Mathf.Lerp(0.8f, 1.2f, te);
        }

        float idle = (1f - te) * idleVolume * sfx;
        // Keep a little idle under light thrust, drop it once the roar takes over.
        if (te > 0.55f) idle *= Mathf.Clamp01((0.85f - te) / 0.3f);
        SetLoopVolume(idleSrc, Mathf.Clamp01(idle));
        if (idleSrc != null) idleSrc.pitch = 0.9f;

        if (rumbleSrc != null) rumbleSrc.spatialBlend = spatialBlend;
        if (roarSrc != null) roarSrc.spatialBlend = spatialBlend;
        if (crackleSrc != null) crackleSrc.spatialBlend = spatialBlend;
        if (idleSrc != null) idleSrc.spatialBlend = spatialBlend;
        if (oneShotSrc != null) oneShotSrc.spatialBlend = spatialBlend;
    }

    private void PlayOneShot(AudioClip clip, float volume)
    {
        if (clip == null || oneShotSrc == null) return;
        oneShotSrc.pitch = 1f;
        oneShotSrc.PlayOneShot(clip, Mathf.Clamp01(volume) * Sfx);
    }

    private void SetEmission(float t)
    {
        if (fx == null) return;
        float te = Mathf.Clamp01(t);
        for (int i = 0; i < fx.Length; i++)
        {
            NozzleFx n = fx[i];
            float w = Mathf.Max(0.05f, n.width);
            float len = Mathf.Max(w * 1.5f, n.length);
            if (n.flame != null)
            {
                var em = n.flame.emission;
                em.rateOverTime = te > 0.02f ? Mathf.Lerp(6f, 40f, te) : 0f;
                var main = n.flame.main;
                float life = 0.14f;
                float speed = len / life;
                main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.7f * te + speed * 0.15f, speed * (0.5f + 0.7f * te));
                main.startSize = new ParticleSystem.MinMaxCurve(w * 0.4f, w * Mathf.Lerp(0.55f, 0.9f, te));
                if (te > 0.02f && !n.flame.isPlaying) n.flame.Play();
            }
            if (n.smoke != null)
            {
                var em = n.smoke.emission;
                em.rateOverTime = te > 0.04f ? Mathf.Lerp(3f, 18f, te) : 0f;
                var main = n.smoke.main;
                float speed = (len * 0.65f) / 0.4f;
                main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.4f, speed * (0.4f + 0.6f * te));
                if (te > 0.04f && !n.smoke.isPlaying) n.smoke.Play();
            }
            if (n.glow != null)
            {
                n.glow.color = glowColor;
                n.glow.intensity = te * Mathf.Clamp(2.2f + w * 0.4f, 1.2f, 4f);
                n.glow.range = Mathf.Clamp(w * Mathf.Lerp(3f, 6f, te), 0.4f, 8f);
                n.glow.enabled = te > 0.02f;
            }
        }
    }

    private void IgnitionBurst()
    {
        if (fx == null) return;
        for (int i = 0; i < fx.Length; i++)
        {
            if (fx[i].flame != null) fx[i].flame.Emit(14);
            if (fx[i].smoke != null) fx[i].smoke.Emit(8);
            if (fx[i].glow != null)
                fx[i].glow.intensity = Mathf.Max(fx[i].glow.intensity, 3.5f);
        }
    }

    private void DustBurst()
    {
        if (!enableDust || dust == null) return;
        if (!dust.isPlaying) dust.Play();
        dust.Emit(Mathf.Clamp(Mathf.RoundToInt(18 + dustSize * 2f), 10, 40));
    }
}
