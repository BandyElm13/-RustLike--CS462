using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// PlanetMod: makes a Hub planet feel alive. Put this ONE component on the planet object (the one that has
/// PlanetOrbit and PlanetAxisSpin, e.g. "Planet1Model" in the Hub). Everything is drawn from code, no assets.
///
/// Effects (each has its own on/off toggle and tuning fields below):
///   City lights   - flickering emissive dots; the grid fails, whole cities black out and slowly return
///   Beacons       - slow red warning blinks + a rotating searchlight sweeping the surface
///   Storms        - lightning (bolt, cloud flash, one real light) + procedural thunder
///   Haze          - drifting semi-transparent toxic cloud shells
///   Smoke         - thin smoke columns rising from the surface
///   Debris        - wrecked satellites / station parts orbiting and tumbling, some blinking
///   Meteors       - streaks, impact flash, sparks, slowly fading glowing craters
///   Aurora        - rippling curtains around the poles
///
/// How it stays on the planet: two invisible follower objects are created beside the planet and copy its
/// position (and rotation) every frame. They are NOT children of the planet on purpose, because PlanetOrbit measures
/// the planet's radius from its child renderers (landing and ship parking distance), so child effects would
/// change those. The followers have scale 1, so there is no parent-scale problem either.
///
/// Performance: ~8 draw calls of dots/shells, 3 real lights (searchlight, lightning, impact; each can be turned off),
/// under 600 smoke particles, up to 40 tiny debris objects. Everything stops when the camera is very far away.
/// Audio is 2D thunder, scaled by GameAudioSettings.Sfx and silent unless the camera/ship is near this planet.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(300)] // after PlanetOrbit (-50) and PlanetAxisSpin, so the planet is in place first
public class PlanetMod : MonoBehaviour
{
    [Header("Setup")]
    [Tooltip("Pick a look, then right-click the component title > 'Apply Preset' (this overwrites the tuning below).")]
    public PlanetModPreset preset = PlanetModPreset.DesolateRobotWorld;
    [Tooltip("The planet. Empty = this object (or its PlanetOrbit parent).")]
    [SerializeField] private Transform planet;
    [Tooltip("The Sun, used for day / night shading. Empty = the object named 'Sun'.")]
    [SerializeField] private Transform sun;
    [Tooltip("Master switch for all effects.")]
    [SerializeField] private bool enableAll = true;
    [Tooltip("Same seed = same layout every run (where the cities, towers, plumes are). Change it for a different layout.")]
    [SerializeField] private int seed = 1301;
    [Tooltip("Planet radius in world units. 0 = measured from the planet's renderers and colliders.")]
    [SerializeField] private float radiusOverride = 0f;
    [Tooltip("Place lights / plumes on the real terrain with rays against the planet colliders. Turn off if the planet has no colliders.")]
    [SerializeField] private bool snapToColliders = true;

    [Header("Distance")]
    [Tooltip("Everything switches off when the camera is farther than this many planet radii.")]
    [SerializeField] private float effectsRadii = 40f;
    [Tooltip("Thunder is at full volume within this many radii of the camera / ship...")]
    [SerializeField] private float audioFullRadii = 5f;
    [Tooltip("...and fades to silence by this many radii.")]
    [SerializeField] private float audioSilentRadii = 9f;

    [Header("Effects (each has an Enabled toggle)")]
    public PlanetModCitySettings city = new PlanetModCitySettings();
    public PlanetModBeaconSettings beacons = new PlanetModBeaconSettings();
    public PlanetModStormSettings storms = new PlanetModStormSettings();
    public PlanetModHazeSettings haze = new PlanetModHazeSettings();
    public PlanetModSmokeSettings smoke = new PlanetModSmokeSettings();
    public PlanetModDebrisSettings debris = new PlanetModDebrisSettings();
    public PlanetModMeteorSettings meteors = new PlanetModMeteorSettings();
    public PlanetModAuroraSettings aurora = new PlanetModAuroraSettings();

    // ------------------------------------------------------------------ runtime

    private PlanetModContext ctx;
    private readonly List<PlanetModEffect> effects = new List<PlanetModEffect>();
    private Transform planetTf;
    private Vector3 centerOffsetLocal;
    private bool built;
    private bool fxActive = true;
    private float nextCamCheck;

    /// <summary>Planet radius the effects are scaled from (world units). 0 before the effects are built.</summary>
    public float Radius { get { return ctx != null ? ctx.radius : 0f; } }

    private void Reset()
    {
        // a freshly added component starts as the desolate robot-world look
        PlanetModPresets.Apply(this, PlanetModPreset.DesolateRobotWorld);
    }

    [ContextMenu("Apply Preset (overwrites tuning)")]
    private void ApplyPresetFromMenu()
    {
#if UNITY_EDITOR
        UnityEditor.Undo.RecordObject(this, "Apply PlanetMod preset");
#endif
        PlanetModPresets.Apply(this, preset);
#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(this);
#endif
    }

    [ContextMenu("Rebuild Effects Now (Play mode, after changing numbers)")]
    public void Rebuild()
    {
        if (!Application.isPlaying) return;
        Teardown();
        Build();
    }

    private void Start() { Build(); }

    private void OnEnable() { if (built) SetFxActive(true); }

    private void OnDisable() { if (built) SetFxActive(false); }

    private void OnDestroy() { Teardown(); }

    // ------------------------------------------------------------------ build

    private void Build()
    {
        if (built || !enableAll) return;

        PlanetOrbit orbit = GetComponentInParent<PlanetOrbit>();
        planetTf = planet != null ? planet : (orbit != null ? orbit.transform : transform);

        // size and centre from the planet's own renderers (the follower objects do not exist yet)
        Bounds b = new Bounds(planetTf.position, Vector3.zero);
        bool any = false;
        MeshRenderer[] renderers = planetTf.GetComponentsInChildren<MeshRenderer>();
        for (int i = 0; i < renderers.Length; i++)
        {
            if (!any) { b = renderers[i].bounds; any = true; }
            else b.Encapsulate(renderers[i].bounds);
        }
        float boundsRadius = any ? Mathf.Max(b.extents.x, Mathf.Max(b.extents.y, b.extents.z)) : Mathf.Max(0.5f, planetTf.lossyScale.x * 0.5f);
        if (radiusOverride > 0f) boundsRadius = radiusOverride;
        centerOffsetLocal = any ? planetTf.InverseTransformPoint(b.center) : Vector3.zero;

        ctx = new PlanetModContext();
        ctx.planet = planetTf;
        ctx.boundsRadius = boundsRadius;
        ctx.radius = boundsRadius;
        ctx.useGroundRays = snapToColliders;
        ctx.rng = new System.Random(seed);

        Scene scene = gameObject.scene;
        GameObject surfaceGo = new GameObject("PlanetMod_" + planetTf.name + "_Surface");
        GameObject spaceGo = new GameObject("PlanetMod_" + planetTf.name + "_Space");
        if (scene.IsValid() && scene.isLoaded)
        {
            SceneManager.MoveGameObjectToScene(surfaceGo, scene);
            SceneManager.MoveGameObjectToScene(spaceGo, scene);
        }
        ctx.surfaceRoot = surfaceGo.transform;
        ctx.spaceRoot = spaceGo.transform;
        SyncRoots();

        if (sun == null)
        {
            GameObject found = GameObject.Find("Sun");
            if (found != null) sun = found.transform;
        }
        ctx.sun = sun;

        // measure the true average surface radius with rays (median of a Fibonacci sphere of samples)
        if (snapToColliders && radiusOverride <= 0f)
        {
            Physics.SyncTransforms();
            const int samples = 48;
            List<float> hits = new List<float>(samples);
            for (int i = 0; i < samples; i++)
            {
                float y = 1f - (i + 0.5f) / samples * 2f;
                float r = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y));
                float a = i * 2.39996323f;
                float hit;
                if (ctx.GroundRay(new Vector3(r * Mathf.Cos(a), y, r * Mathf.Sin(a)), out hit)) hits.Add(hit);
            }
            if (hits.Count >= samples / 3)
            {
                hits.Sort();
                ctx.radius = Mathf.Min(hits[hits.Count / 2], boundsRadius);
            }
        }

        Material probe = PlanetModKit.MakeFxMaterial(true, Color.white, null, false, 3000);
        bool fx = probe != null;
        if (probe != null) Destroy(probe);
        if (!fx)
            Debug.LogWarning("PlanetMod (" + name + "): no particle/unlit shader found, so only the debris is drawn. In a build, add 'Universal Render Pipeline/Particles/Unlit' to Project Settings > Graphics > Always Included Shaders.", this);

        AddEffect(fx && city.enabled, new PlanetModCityLights(city));
        AddEffect(fx && haze.enabled, new PlanetModHaze(haze));
        AddEffect(fx && aurora.enabled, new PlanetModAurora(aurora));
        AddEffect(fx && smoke.enabled, new PlanetModSmoke(smoke));
        AddEffect(fx && beacons.enabled, new PlanetModBeacons(beacons));
        AddEffect(fx && storms.enabled, new PlanetModStorms(storms));
        AddEffect(debris.enabled, new PlanetModDebris(debris));
        AddEffect(fx && meteors.enabled, new PlanetModMeteors(meteors));

        built = true;
        UpdateCamera(true);
    }

    private void AddEffect(bool on, PlanetModEffect e)
    {
        if (!on) return;
        try
        {
            e.Build(ctx);
            if (!e.failed) effects.Add(e);
            else Debug.LogWarning("PlanetMod (" + name + "): '" + e.Label + "' was skipped (nothing to draw or no shader).", this);
        }
        catch (Exception ex)
        {
            Debug.LogWarning("PlanetMod (" + name + "): '" + e.Label + "' failed to build and was skipped. " + ex.Message, this);
        }
    }

    private void Teardown()
    {
        effects.Clear();
        if (ctx != null)
        {
            if (ctx.surfaceRoot != null) Destroy(ctx.surfaceRoot.gameObject);
            if (ctx.spaceRoot != null) Destroy(ctx.spaceRoot.gameObject);
            ctx.DestroyOwned();
            ctx = null;
        }
        built = false;
    }

    // ------------------------------------------------------------------ per frame

    private void SyncRoots()
    {
        if (planetTf == null || ctx == null) return;
        Vector3 center = planetTf.TransformPoint(centerOffsetLocal);
        ctx.surfaceRoot.SetPositionAndRotation(center, planetTf.rotation);
        ctx.spaceRoot.position = center;
    }

    private void SetFxActive(bool on)
    {
        fxActive = on;
        if (ctx == null) return;
        if (ctx.surfaceRoot != null) ctx.surfaceRoot.gameObject.SetActive(on);
        if (ctx.spaceRoot != null) ctx.spaceRoot.gameObject.SetActive(on);
    }

    private void UpdateCamera(bool force)
    {
        if (!force && ctx.cam != null && ctx.cam.isActiveAndEnabled && Time.time < nextCamCheck) { Measure(); return; }
        nextCamCheck = Time.time + 0.5f;
        Camera m = Camera.main;
        if (m == null || !m.isActiveAndEnabled)
        {
            m = null;
            Camera[] all = Camera.allCameras;
            for (int i = 0; i < all.Length; i++)
                if (all[i] != null && all[i].isActiveAndEnabled && all[i].cameraType == CameraType.Game) { m = all[i]; break; }
        }
        ctx.cam = m;
        Measure();
    }

    private void Measure()
    {
        ctx.cameraDistance = ctx.cam != null ? Vector3.Distance(ctx.cam.transform.position, ctx.Center) : 0f;
        float radii = ctx.radius > 0.001f ? ctx.cameraDistance / ctx.radius : 0f;
        ctx.audioGain = ctx.cam == null ? 0f : 1f - PlanetModKit.Smooth(audioFullRadii, Mathf.Max(audioFullRadii + 0.1f, audioSilentRadii), radii);
    }

    private void LateUpdate()
    {
        if (!built) return;
        if (planetTf == null) { Teardown(); return; }
        if (!isActiveAndEnabled) return;

        // The follower roots are switched off when far away, so measure from the planet, not from them
        SyncRoots();
        UpdateCamera(false);
        bool near = ctx.cam == null || ctx.cameraDistance < Mathf.Max(2f, effectsRadii) * ctx.radius;
        if (near != fxActive) SetFxActive(near);
        if (!near) return;

        float dt = Time.deltaTime;
        float time = Time.time;
        for (int i = 0; i < effects.Count; i++)
        {
            PlanetModEffect e = effects[i];
            if (e.failed) continue;
            try { e.Tick(dt, time); }
            catch (Exception ex)
            {
                e.failed = true;
                Debug.LogWarning("PlanetMod (" + name + "): '" + e.Label + "' hit an error and was switched off. " + ex.Message, this);
            }
        }
    }

    private void OnDrawGizmosSelected()
    {
        Transform t = planet != null ? planet : transform;
        MeshRenderer[] rs = t.GetComponentsInChildren<MeshRenderer>();
        if (rs.Length == 0) return;
        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        float r = radiusOverride > 0f ? radiusOverride : Mathf.Max(b.extents.x, Mathf.Max(b.extents.y, b.extents.z));
        Gizmos.color = new Color(0.4f, 1f, 0.5f, 0.5f);
        Gizmos.DrawWireSphere(b.center, r);
        Gizmos.color = new Color(0.9f, 0.5f, 1f, 0.35f);
        Gizmos.DrawWireSphere(b.center, r * Mathf.Max(1.3f, debris.orbitRadii.x));
        Gizmos.DrawWireSphere(b.center, r * Mathf.Max(1.5f, debris.orbitRadii.y));
    }
}
