// This file was written or refactored with the assistance of AI coding tools
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// PlanetOverhaul - ground-level atmosphere for the walkable robot planet (Planet-1-RobotWorld).
///
/// Drop it on Planet1Model (or any manager object in the scene). It is fully procedural: no assets,
/// no other scripts are modified, and it never edits a shared material or asset. Everything it
/// changes (material colors, RenderSettings fog / ambient / skybox, the sun's color) is saved when
/// it starts and restored when it is disabled or destroyed.
///
///   Surface tone   - runtime material copies of the planet's renderers, graded toward rust / ash,
///                    with an optional tiling rust + scorch detail map (URP Lit).
///   Sky            - camera-following gradient dome (smog orange at the horizon, sickly green-brown
///                    above, stars still show through) + a tint on the existing skybox.
///   Fog / ambient  - RenderSettings fog color/density and ambient light are graded by time of day.
///   Sun            - the Directional Light inside DayNightCycle's StarLight gets a dusty tint
///                    multiplier (re-applied only when it differs; DayNightCycle never touches colors).
///   Life           - drifting ash/dust around the player, dust-storm gusts (thicker fog, more dust,
///                    wind), far-off lightning glows on the horizon (+ distant thunder), glowing toxic
///                    fissures on the ground near the player, and an ambient industrial drone,
///                    wind and distant machinery clanks (all synthesized, scaled by GameAudioSettings.Sfx).
///
/// Coexists with PlanetMod (meteors, city lights...). It does not use any PlanetMod class.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(310)]
public class PlanetOverhaul : MonoBehaviour
{
    // ------------------------------------------------------------------ settings

    [Header("Master")]
    [Range(0f, 1f)] [Tooltip("Scales every graded effect. 0 = the scene exactly as authored.")]
    public float strength = 1f;
    [Tooltip("Planet whose renderers get the surface tone. Empty = this object (if it has renderers) else the GravityAttractor's object.")]
    public Transform planetRoot;
    [Tooltip("Planet radius in meters. 0 = measure from the renderers (about 105 for Planet1Model).")]
    public float planetRadiusOverride = 0f;
    [Tooltip("Camera that sees the ground. Empty = the FirstPersonController camera, then Camera.main.")]
    public Camera viewCamera;
    [Tooltip("Light used as the sun. Empty = the light inside DayNightCycle, then the scene's sun.")]
    public Light sunLight;
    [Tooltip("The sky/fog/dust effects fade out between these multiples of the planet radius (camera distance from the center).")]
    public Vector2 surfaceFadeRadii = new Vector2(1.35f, 1.9f);

    [Header("Baked look")]
    [Tooltip("On: the surface tone and skybox tint are already saved in the scene (planet materials and skybox in " +
             "Baked/PlanetOverhaul), so they are not applied again at runtime and the Surface tone / skybox tint " +
             "settings below do nothing. Edit the Baked materials to change the look. Off = tone at runtime " +
             "(only if the scene uses the original materials again).")]
    [SerializeField] private bool lookBaked;

    [Header("Surface tone (runtime only, unused while Look Baked is on)")]
    public bool tintSurface = true;
    [Range(0f, 1f)] public float toneStrength = 0.8f;
    [Tooltip("Multiplied into the planet colors: rusty, oxidized metal.")]
    public Color rustTint = new Color(1.2f, 0.85f, 0.62f, 1f);
    [Range(0f, 1f)] [Tooltip("How much the original colors are pulled toward grey ash first.")]
    public float ashAmount = 0.3f;
    public Color ashTint = new Color(0.82f, 0.76f, 0.70f, 1f);
    [Range(0f, 1f)] [Tooltip("Multiplier on the surface smoothness (1 = unchanged, lower = duller).")]
    public float smoothnessMultiplier = 0.6f;
    [Tooltip("Tiling rust + scorch detail on materials that have a Detail Albedo slot (URP Lit).")]
    public bool proceduralDetail = true;
    [Range(0f, 1f)] public float detailStrength = 0.7f;
    [Tooltip("Detail texture repeats across the planet UVs.")]
    public float detailTiling = 40f;

    [Header("Sky")]
    public bool skyDome = true;
    [Range(0f, 1f)] public float skyStrength = 0.85f;
    public Color horizonColor = new Color(0.58f, 0.31f, 0.15f, 1f);
    public Color zenithColor = new Color(0.20f, 0.23f, 0.10f, 1f);
    [Range(0f, 1f)] [Tooltip("Dome opacity at the horizon.")]
    public float horizonOpacity = 0.85f;
    [Range(0f, 1f)] [Tooltip("Dome opacity straight up. Lower = more stars show through.")]
    public float zenithOpacity = 0.42f;
    [Tooltip("Warm glow in the dome around the star.")]
    public Color sunGlowColor = new Color(1f, 0.62f, 0.28f, 1f);
    [Tooltip("Also tint the scene's skybox material (runtime copy; unused while Look Baked is on).")]
    public bool tintSkybox = true;
    public Color skyboxTint = new Color(1.0f, 0.78f, 0.62f, 1f);
    [Range(0.2f, 1.5f)] public float skyboxExposure = 0.9f;

    [Header("Fog and ambient")]
    public bool gradeFog = true;
    [Range(0f, 1f)] public float fogStrength = 1f;
    [Tooltip("Multiplier on the scene's fog density (the scene's own fog is already thick).")]
    public float fogDensityMultiplier = 0.8f;
    [Range(0f, 1f)] [Tooltip("1 = fog color equals the horizon color so the ground dissolves into the sky band.")]
    public float fogHorizonMatch = 0.7f;
    public bool gradeAmbient = true;
    [Range(0f, 1f)] public float ambientStrength = 1f;
    [Tooltip("Ambient light color in full daylight (what shaded ground looks like).")]
    public Color ambientDayColor = new Color(0.30f, 0.21f, 0.15f, 1f);
    [Tooltip("Ambient light color at night. Keep it dim but not black.")]
    public Color ambientNightColor = new Color(0.050f, 0.042f, 0.052f, 1f);

    [Header("Sun (cooperates with DayNightCycle)")]
    public bool gradeSun = true;
    [Range(0f, 1f)] public float sunStrength = 1f;
    public Color sunTint = new Color(1f, 0.84f, 0.66f, 1f);
    [Tooltip("Sun tint when the star is low on the horizon (dusk / dawn).")]
    public Color sunDuskTint = new Color(1f, 0.55f, 0.32f, 1f);
    [Range(0.3f, 1.5f)] public float sunIntensityMultiplier = 0.9f;

    [Header("Dust, ash and storms")]
    public bool dust = true;
    [Range(0f, 2f)] public float dustAmount = 1f;
    public Color dustColor = new Color(0.62f, 0.48f, 0.34f, 0.45f);
    [Tooltip("Half-size of the box of air around the camera that holds dust.")]
    public float dustRadius = 22f;
    public float windSpeed = 1.2f;
    public bool gusts = true;
    public Vector2 gustInterval = new Vector2(70f, 160f);
    public Vector2 gustDuration = new Vector2(16f, 30f);
    [Tooltip("Extra fog density at the peak of a gust (1 = double).")]
    public float gustFogBoost = 1.1f;
    [Tooltip("Gust dust multiplier at the peak.")]
    public float gustDustBoost = 6f;

    [Header("Far lightning")]
    public bool farLightning = true;
    public Vector2 lightningInterval = new Vector2(9f, 26f);
    [Range(0f, 2f)] public float lightningIntensity = 1f;
    public bool thunder = true;

    [Header("Toxic fissures")]
    public bool fissures = true;
    [Range(0, 16)] public int fissureCount = 7;
    public Vector2 fissureDistance = new Vector2(10f, 70f);
    [ColorUsage(false, true)] public Color fissureColor = new Color(0.45f, 1.0f, 0.12f, 1f);
    public float fissureBrightness = 2.2f;
    public bool fissureLight = true;
    [Tooltip("Each fissure also lights the ground around it a little (green glow on the dark side). 0 = off.")]
    public float fissureGlowLight = 0.5f;
    public float fissureGlowRange = 7f;
    [Tooltip("Layers the ground raycast can hit.")]
    public LayerMask groundMask = ~0;

    [Header("Audio (procedural, scaled by GameAudioSettings.Sfx)")]
    public bool audioEnabled = true;
    [Range(0f, 1f)] public float masterVolume = 0.6f;
    [Range(0f, 1f)] public float windVolume = 0.35f;
    [Range(0f, 1f)] public float droneVolume = 0.3f;
    [Range(0f, 1f)] public float clankVolume = 0.35f;
    public Vector2 clankInterval = new Vector2(14f, 40f);

    // ------------------------------------------------------------------ read-only state

    /// <summary>0..1, how strong the current dust gust is.</summary>
    public float Gust01 { get; private set; }
    /// <summary>0 = night at the camera, 1 = day.</summary>
    public float Day01 { get; private set; } = 1f;

    // ------------------------------------------------------------------ private state

    private const int SampleRate = 22050;

    private bool active;
    private bool started;
    private bool toneBuilt;
    private bool fogTouched, ambTouched, sunTouched;
    private bool leavingScene;
    private Scene myScene;
    private Transform fxRoot;

    // geometry
    private Camera cam;
    private float nextCamSearch;
    private Transform toneRoot;
    private Vector3 center;
    private float radius = 105f;
    private Vector3 up = Vector3.up;
    private float presence;
    private Vector3 toStar = Vector3.up;
    private float dusk;
    private Vector3 wind0 = new Vector3(0.6f, 0f, 0.8f);
    private Vector3 windDir = Vector3.forward;

    // originals
    private bool fogOrig, hadSun;
    private FogMode fogModeOrig;
    private Color fogColorOrig;
    private float fogDensityOrig, fogStartOrig, fogEndOrig;
    private UnityEngine.Rendering.AmbientMode ambModeOrig;
    private Color ambLightOrig, ambSkyOrig, ambEquatorOrig, ambGroundOrig;
    private float ambIntensityOrig;
    private Material skyboxOrig;
    private Material skyboxInst;
    private Color skyTintOrig; private float skyExposureOrig;
    private bool skyHasTint, skyHasExposure;

    // sun
    private Color sunBaseColor, sunLastApplied;
    private float sunBaseIntensity, sunLastIntensity;
    private bool sunHasBase;

    // tone
    private class MatInfo { public Material src, inst; public Color baseCol; public string colorProp; public float smooth; public string smoothProp; public bool hasDetail; }
    private class RendInfo { public Renderer r; public Material[] original; public Material[] swapped; }
    private readonly List<MatInfo> mats = new List<MatInfo>();
    private readonly List<RendInfo> rends = new List<RendInfo>();
    private Texture2D detailTex;
    private float toneSig = float.NaN;
    private float nextToneCheck;

    // sky
    private Mesh domeMesh;
    private Vector3[] domeDirs;
    private Color[] domeCols;
    private Material domeMat;
    private Transform domeT;
    private MeshRenderer domeRend;
    private float domeRadius = 400f;

    // dust
    private ParticleSystem dustPS, gustPS;
    private Transform dustT, gustT;
    private Material dustMat;
    private Texture2D softDot;
    private float nextDustUpdate;

    // gusts
    private float nextGust, gustStart, gustDur, gustPeak;
    private bool gustRunning;

    // lightning
    private Material glowMat, glowMat2;
    private Transform glowBigT, glowCoreT;
    private MeshRenderer glowBigR, glowCoreR;
    private Mesh quadFacing;
    private float nextFlash, flashStart;
    private float[] flashPulses = new float[0];
    private float flashEnergy;
    private Vector3 flashDirWorld;
    private bool flashRunning;
    private float thunderAt = -1f;
    private float thunderVol;

    // fissures
    private class Fissure { public Transform t; public Material mat; public Light glow; public Vector3 pos; public Vector3 normal; public float born; public float phase; public float speed; public float length, width; public bool placed; }
    private readonly List<Fissure> fiss = new List<Fissure>();
    private Mesh fissureMesh;
    private Texture2D fissureTex;
    private Light fissureLightObj;
    private float nextFissureTick;
    private readonly RaycastHit[] hitBuf = new RaycastHit[24];

    // audio
    private AudioSource windSrc, droneSrc, oneShotSrc, thunderSrc;
    private AudioClip windClip, droneClip, thunderClip;
    private AudioClip[] clankClips;
    private float nextClank;

    private float nextEnvUpdate;

    // ------------------------------------------------------------------ lifecycle

    private void Start()
    {
        started = true;
        if (!active && isActiveAndEnabled) Activate();
    }

    private void OnEnable()
    {
        if (started && !active) Activate();
    }

    private void OnDisable()
    {
        Deactivate();
    }

    private void OnDestroy()
    {
        Deactivate();
    }

    [ContextMenu("Rebuild")]
    public void Rebuild()
    {
        if (!Application.isPlaying) return;
        Deactivate();
        if (isActiveAndEnabled) Activate();
    }

    [ContextMenu("Trigger gust now")]
    public void TriggerGust()
    {
        gustRunning = true;
        gustStart = Time.time;
        gustDur = Random.Range(gustDuration.x, gustDuration.y);
        gustPeak = Random.Range(0.7f, 1f);
    }

    [ContextMenu("Trigger lightning now")]
    public void TriggerLightning()
    {
        StartFlash();
    }

    private void OnActiveSceneChanged(Scene from, Scene to)
    {
        // When another scene becomes active its RenderSettings are its own; never write ours over them.
        if (to != myScene) leavingScene = true;
    }

    private bool CanRestoreGlobals()
    {
        return !leavingScene && myScene.IsValid() && myScene == SceneManager.GetActiveScene();
    }

    private void Activate()
    {
        if (active || !Application.isPlaying) return;
        active = true;
        leavingScene = false;
        myScene = gameObject.scene;
        SceneManager.activeSceneChanged += OnActiveSceneChanged;

        // planet
        GravityAttractor att = GravityAttractor.Main;
        toneRoot = planetRoot;
        if (toneRoot == null)
        {
            if (GetComponentInChildren<Renderer>() != null) toneRoot = transform;
            else if (att != null) toneRoot = att.transform;
            else toneRoot = transform;
        }
        MeasurePlanet();

        GameObject go = new GameObject("PlanetOverhaul_FX");
        fxRoot = go.transform;
        fxRoot.SetParent(null, false);
        SceneManager.MoveGameObjectToScene(go, myScene);

        SaveRenderSettings();
        FindSun();

        softDot = MakeSoftDot(64, 2f);
        windDir = Vector3.ProjectOnPlane(wind0, up).normalized;

        float t = Time.time;
        nextGust = t + Random.Range(20f, 45f);
        nextFlash = t + Random.Range(5f, 14f);
        nextClank = t + Random.Range(6f, 16f);

        if (tintSurface && !lookBaked) BuildTone();
        BuildSky();
        BuildDust();
        BuildLightning();
        BuildFissures();
        BuildAudio();

        nextEnvUpdate = 0f;
        UpdateGeometry();
        UpdateEnvironment(true);
    }

    private void Deactivate()
    {
        if (!active) return;
        active = false;
        SceneManager.activeSceneChanged -= OnActiveSceneChanged;

        bool restore = CanRestoreGlobals();

        // surface materials
        for (int i = 0; i < rends.Count; i++)
        {
            RendInfo ri = rends[i];
            if (ri.r != null) ri.r.sharedMaterials = ri.original;
        }
        for (int i = 0; i < mats.Count; i++) if (mats[i].inst != null) Destroy(mats[i].inst);
        mats.Clear();
        rends.Clear();
        if (detailTex != null) Destroy(detailTex);
        detailTex = null;
        toneSig = float.NaN;
        toneBuilt = false;
        fogTouched = false; ambTouched = false; sunTouched = false;

        // render settings
        if (restore)
        {
            RenderSettings.fog = fogOrig;
            RenderSettings.fogMode = fogModeOrig;
            RenderSettings.fogColor = fogColorOrig;
            RenderSettings.fogDensity = fogDensityOrig;
            RenderSettings.fogStartDistance = fogStartOrig;
            RenderSettings.fogEndDistance = fogEndOrig;
            RenderSettings.ambientMode = ambModeOrig;
            RenderSettings.ambientLight = ambLightOrig;
            RenderSettings.ambientSkyColor = ambSkyOrig;
            RenderSettings.ambientEquatorColor = ambEquatorOrig;
            RenderSettings.ambientGroundColor = ambGroundOrig;
            RenderSettings.ambientIntensity = ambIntensityOrig;
            if (skyboxInst != null) RenderSettings.skybox = skyboxOrig;
            if (sunLight != null && sunHasBase)
            {
                sunLight.color = sunBaseColor;
                sunLight.intensity = sunBaseIntensity;
            }
        }
        sunHasBase = false;
        if (skyboxInst != null) Destroy(skyboxInst);
        skyboxInst = null;

        // owned objects
        if (fxRoot != null) Destroy(fxRoot.gameObject);
        fxRoot = null;
        DestroyOwned(domeMat); DestroyOwned(dustMat); DestroyOwned(glowMat);
        for (int i = 0; i < fiss.Count; i++) DestroyOwned(fiss[i].mat);
        fiss.Clear();
        DestroyOwned(domeMesh); DestroyOwned(quadFacing); DestroyOwned(fissureMesh);
        DestroyOwned(softDot); DestroyOwned(fissureTex);
        DestroyOwned(windClip); DestroyOwned(droneClip); DestroyOwned(thunderClip);
        if (clankClips != null) for (int i = 0; i < clankClips.Length; i++) DestroyOwned(clankClips[i]);
        domeMat = null; dustMat = null; glowMat = null; domeMesh = null; quadFacing = null; fissureMesh = null;
        softDot = null; fissureTex = null; windClip = null; droneClip = null; thunderClip = null; clankClips = null;
        dustPS = null; gustPS = null; glowBigT = null; glowCoreT = null; domeT = null; fissureLightObj = null;
        windSrc = null; droneSrc = null; oneShotSrc = null; thunderSrc = null;
        Gust01 = 0f;
    }

    private static void DestroyOwned(Object o)
    {
        if (o != null) Destroy(o);
    }

    // ------------------------------------------------------------------ setup helpers

    private void MeasurePlanet()
    {
        GravityAttractor att = GravityAttractor.Main;
        center = att != null ? att.Center : toneRoot.position;
        if (planetRadiusOverride > 0f) { radius = planetRadiusOverride; return; }
        Renderer[] rr = toneRoot.GetComponentsInChildren<Renderer>();
        bool any = false;
        Bounds b = new Bounds(toneRoot.position, Vector3.zero);
        for (int i = 0; i < rr.Length; i++)
        {
            if (rr[i] == null || rr[i] is ParticleSystemRenderer) continue;
            if (!any) { b = rr[i].bounds; any = true; } else b.Encapsulate(rr[i].bounds);
        }
        if (any)
        {
            if (att == null) center = b.center;
            float r = Mathf.Max(b.extents.x, Mathf.Max(b.extents.y, b.extents.z));
            if (r > 5f) radius = r;
        }
    }

    private void SaveRenderSettings()
    {
        fogOrig = RenderSettings.fog;
        fogModeOrig = RenderSettings.fogMode;
        fogColorOrig = RenderSettings.fogColor;
        fogDensityOrig = RenderSettings.fogDensity;
        fogStartOrig = RenderSettings.fogStartDistance;
        fogEndOrig = RenderSettings.fogEndDistance;
        ambModeOrig = RenderSettings.ambientMode;
        ambLightOrig = RenderSettings.ambientLight;
        ambSkyOrig = RenderSettings.ambientSkyColor;
        ambEquatorOrig = RenderSettings.ambientEquatorColor;
        ambGroundOrig = RenderSettings.ambientGroundColor;
        ambIntensityOrig = RenderSettings.ambientIntensity;
        skyboxOrig = RenderSettings.skybox;
    }

    private void FindSun()
    {
        if (sunLight == null)
        {
            DayNightCycle dn = FindAnyObjectByType<DayNightCycle>();
            if (dn != null) sunLight = dn.GetComponentInChildren<Light>();
        }
        if (sunLight == null) sunLight = RenderSettings.sun;
        if (sunLight == null)
        {
            Light[] ls = FindObjectsByType<Light>();
            for (int i = 0; i < ls.Length; i++)
                if (ls[i].type == LightType.Directional) { sunLight = ls[i]; break; }
        }
        sunHasBase = false;
    }

    private Camera FindCamera()
    {
        if (viewCamera != null) return viewCamera;
        FirstPersonController fpc = FindAnyObjectByType<FirstPersonController>();
        if (fpc != null && fpc.Camera != null) return fpc.Camera;
        return Camera.main;
    }

    // ------------------------------------------------------------------ per-frame geometry

    private void UpdateGeometry()
    {
        if (cam == null || !cam.isActiveAndEnabled)
        {
            if (Time.time >= nextCamSearch)
            {
                cam = FindCamera();
                nextCamSearch = Time.time + 1f;
            }
        }
        Vector3 cp = cam != null ? cam.transform.position : center + Vector3.up * (radius + 2f);
        Vector3 rel = cp - center;
        float dist = rel.magnitude;
        up = dist > 0.001f ? rel / dist : Vector3.up;
        presence = 1f - Smooth(surfaceFadeRadii.x * radius, surfaceFadeRadii.y * radius, dist);
        if (cam == null) presence = 0f;

        // sun direction and time of day
        if (sunLight != null)
        {
            toStar = -sunLight.transform.forward;
            float e = Vector3.Dot(up, toStar);
            Day01 = Smooth(-0.10f, 0.30f, e);
            dusk = Smooth(-0.28f, 0.0f, e) * (1f - Smooth(0.02f, 0.38f, e));
        }
        else
        {
            toStar = up;
            Day01 = 1f;
            dusk = 0f;
        }

        // wind (fixed in planet space, projected on the ground plane here)
        float a = Time.deltaTime * 0.02f;
        wind0 = Quaternion.AngleAxis(a * Mathf.Rad2Deg, Vector3.up) * wind0;
        Vector3 w = Vector3.ProjectOnPlane(wind0, up);
        if (w.sqrMagnitude < 0.0001f) w = Vector3.ProjectOnPlane(Vector3.right, up);
        windDir = w.normalized;
    }

    private static float Smooth(float e0, float e1, float x)
    {
        float t = Mathf.Clamp01((x - e0) / Mathf.Max(0.00001f, e1 - e0));
        return t * t * (3f - 2f * t);
    }

    private static float Lum(Color c)
    {
        return c.r * 0.299f + c.g * 0.587f + c.b * 0.114f;
    }

    // ------------------------------------------------------------------ Update / LateUpdate

    private void Update()
    {
        if (!active) return;
        UpdateGeometry();
        UpdateGusts();
        UpdateLightning();
        UpdateAudio();

        if (Time.time >= nextEnvUpdate)
        {
            nextEnvUpdate = Time.time + 1f / 12f;
            UpdateEnvironment(false);
        }
        if (Time.time >= nextDustUpdate)
        {
            nextDustUpdate = Time.time + 0.15f;
            UpdateDustEmission();
        }
        if (Time.time >= nextFissureTick)
        {
            nextFissureTick = Time.time + 0.4f;
            TickFissures();
        }
        if (!lookBaked && Time.time >= nextToneCheck) // baked tone is already in the scene
        {
            nextToneCheck = Time.time + 0.5f;
            if (tintSurface && !toneBuilt) BuildTone();
            else if (!tintSurface && toneBuilt) RestoreTone();
            else ApplyToneIfChanged();
        }
        UpdateFissureGlow();
    }

    private void LateUpdate()
    {
        if (!active) return;
        Vector3 cp = cam != null ? cam.transform.position : center + up * radius;

        // sky dome follows the camera and is aligned with the local "up"
        if (domeT != null)
        {
            domeT.position = cp;
            domeT.rotation = Quaternion.FromToRotation(Vector3.up, up);
            if (cam != null) domeRadius = Mathf.Clamp(cam.farClipPlane * 0.8f, 60f, 900f);
            domeT.localScale = Vector3.one * domeRadius;
        }
        Quaternion windRot = Quaternion.LookRotation(windDir, up);
        if (dustT != null) { dustT.position = cp; dustT.rotation = windRot; }
        if (gustT != null) { gustT.position = cp; gustT.rotation = windRot; }

        UpdateGlowTransforms(cp);
        UpdateSun();
    }

    // ------------------------------------------------------------------ surface tone

    private void BuildTone()
    {
        toneBuilt = true;
        if (toneRoot == null) return;
        if (proceduralDetail && detailTex == null) detailTex = MakeDetailTexture(256);

        Dictionary<Material, MatInfo> map = new Dictionary<Material, MatInfo>();
        MeshRenderer[] rr = toneRoot.GetComponentsInChildren<MeshRenderer>(true);
        for (int k = 0; k < rr.Length; k++)
        {
            MeshRenderer r = rr[k];
            if (r == null) continue;
            Material[] shared = r.sharedMaterials;
            Material[] swapped = new Material[shared.Length];
            bool changed = false;
            for (int i = 0; i < shared.Length; i++)
            {
                Material m = shared[i];
                if (m == null) { swapped[i] = null; continue; }
                MatInfo mi;
                if (!map.TryGetValue(m, out mi))
                {
                    mi = MakeInfo(m);
                    map[m] = mi;
                    if (mi != null) mats.Add(mi);
                }
                if (mi != null) { swapped[i] = mi.inst; changed = true; }
                else swapped[i] = m;
            }
            if (changed)
            {
                RendInfo ri = new RendInfo();
                ri.r = r; ri.original = shared; ri.swapped = swapped;
                rends.Add(ri);
                r.sharedMaterials = swapped;
            }
        }
        toneSig = float.NaN;
        ApplyToneIfChanged();
    }

    private MatInfo MakeInfo(Material m)
    {
        string sn = m.shader != null ? m.shader.name : "";
        if (sn.Contains("Skybox") || sn.Contains("Particles") || sn.Contains("Sprites")) return null;
        string prop = null;
        if (m.HasProperty("_BaseColor")) prop = "_BaseColor";
        else if (m.HasProperty("_Color")) prop = "_Color";
        if (prop == null) return null;

        MatInfo mi = new MatInfo();
        mi.src = m;
        mi.inst = new Material(m);
        mi.inst.name = m.name + " (PlanetOverhaul)";
        mi.colorProp = prop;
        mi.baseCol = m.GetColor(prop);
        mi.smoothProp = m.HasProperty("_Smoothness") ? "_Smoothness" : (m.HasProperty("_Glossiness") ? "_Glossiness" : null);
        mi.smooth = mi.smoothProp != null ? m.GetFloat(mi.smoothProp) : 0f;
        mi.hasDetail = detailTex != null && sn.Contains("Lit") && m.HasProperty("_DetailAlbedoMap") && m.GetTexture("_DetailAlbedoMap") == null;
        if (mi.hasDetail) mi.inst.SetTexture("_DetailAlbedoMap", detailTex);
        return mi;
    }

    private void ApplyToneIfChanged()
    {
        float sig = toneStrength * 1.1f + strength * 2.3f + rustTint.r * 3.1f + rustTint.g * 4.7f + rustTint.b * 5.3f
                  + ashAmount * 6.1f + ashTint.r * 7.3f + ashTint.g * 8.9f + ashTint.b * 9.7f
                  + smoothnessMultiplier * 11.3f + detailStrength * 12.7f + detailTiling * 0.37f + (proceduralDetail ? 13.9f : 0f);
        if (sig == toneSig) return;
        toneSig = sig;
        float s = toneStrength * strength;
        for (int i = 0; i < mats.Count; i++)
        {
            MatInfo mi = mats[i];
            if (mi.inst == null) continue;
            Color o = mi.baseCol;
            float g = Lum(o);
            Color ash = new Color(g * ashTint.r, g * ashTint.g, g * ashTint.b, o.a);
            Color mixed = Color.Lerp(o, ash, ashAmount);
            mixed = new Color(mixed.r * rustTint.r, mixed.g * rustTint.g, mixed.b * rustTint.b, o.a);
            mi.inst.SetColor(mi.colorProp, Color.Lerp(o, mixed, s));
            if (mi.smoothProp != null) mi.inst.SetFloat(mi.smoothProp, mi.smooth * Mathf.Lerp(1f, smoothnessMultiplier, s));
            if (mi.hasDetail)
            {
                float d = proceduralDetail ? detailStrength * s : 0f;
                mi.inst.SetFloat("_DetailAlbedoMapScale", d);
                mi.inst.SetTextureScale("_DetailAlbedoMap", new Vector2(detailTiling, detailTiling));
                if (d > 0.001f) mi.inst.EnableKeyword("_DETAIL_MULX2"); else mi.inst.DisableKeyword("_DETAIL_MULX2");
            }
        }
    }

    private void RestoreTone()
    {
        for (int i = 0; i < rends.Count; i++)
            if (rends[i].r != null) rends[i].r.sharedMaterials = rends[i].original;
        for (int i = 0; i < mats.Count; i++) if (mats[i].inst != null) Destroy(mats[i].inst);
        mats.Clear();
        rends.Clear();
        toneBuilt = false;
        toneSig = float.NaN;
    }

    // ------------------------------------------------------------------ sky, fog, ambient, sun

    private void UpdateEnvironment(bool force)
    {
        float gs = strength * presence;

        // colors that describe the sky right now
        float lvl = Mathf.Lerp(0.10f, 1f, Day01) + dusk * 0.12f;
        Color hz = Scale(horizonColor, lvl);
        Color zn = Scale(zenithColor, lvl);
        hz = Color.Lerp(hz, Scale(sunGlowColor, 0.55f * (0.3f + Day01)), dusk * 0.35f);
        Color storm = new Color(0.55f, 0.36f, 0.20f, 1f);
        hz = Color.Lerp(hz, Scale(storm, lvl), Gust01 * 0.5f);
        zn = Color.Lerp(zn, Scale(storm, lvl * 0.6f), Gust01 * 0.35f);

        UpdateDome(hz, zn, skyStrength * gs);
        UpdateSkybox(skyStrength * gs);

        // fog
        float fs = fogStrength * gs;
        if (gradeFog && fs > 0.001f)
        {
            fogTouched = true;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            float baseD = (fogOrig && fogModeOrig != FogMode.Linear) ? fogDensityOrig : 0.02f;
            float target = baseD * fogDensityMultiplier * (1f + gustFogBoost * Gust01);
            float from = fogOrig ? baseD : 0f;
            RenderSettings.fogDensity = Mathf.Lerp(from, target, fs);
            Color ft = Color.Lerp(fogColorOrig, Scale(hz, 0.75f), fogHorizonMatch);
            RenderSettings.fogColor = Color.Lerp(fogColorOrig, ft, fs);
        }
        else if (fogTouched)
        {
            fogTouched = false;
            RenderSettings.fog = fogOrig;
            RenderSettings.fogMode = fogModeOrig;
            RenderSettings.fogColor = fogColorOrig;
            RenderSettings.fogDensity = fogDensityOrig;
        }

        // ambient
        float amb = ambientStrength * gs;
        if (gradeAmbient && amb > 0.001f)
        {
            ambTouched = true;
            float dim = 1f - 0.3f * Gust01;
            Color target = Scale(Color.Lerp(ambientNightColor, ambientDayColor, Day01), dim);
            if (ambModeOrig == UnityEngine.Rendering.AmbientMode.Skybox)
            {
                float mul = Mathf.Lerp(0.6f, 1.3f, Day01) * dim;
                RenderSettings.ambientIntensity = Mathf.Lerp(ambIntensityOrig, ambIntensityOrig * mul, amb);
            }
            else if (ambModeOrig == UnityEngine.Rendering.AmbientMode.Flat)
            {
                RenderSettings.ambientLight = Color.Lerp(ambLightOrig, target, amb);
            }
            else
            {
                RenderSettings.ambientSkyColor = Color.Lerp(ambSkyOrig, target, amb);
                RenderSettings.ambientEquatorColor = Color.Lerp(ambEquatorOrig, Scale(target, 0.85f), amb);
                RenderSettings.ambientGroundColor = Color.Lerp(ambGroundOrig, Scale(target, 0.5f), amb);
            }
        }
        else if (ambTouched)
        {
            ambTouched = false;
            RenderSettings.ambientLight = ambLightOrig;
            RenderSettings.ambientSkyColor = ambSkyOrig;
            RenderSettings.ambientEquatorColor = ambEquatorOrig;
            RenderSettings.ambientGroundColor = ambGroundOrig;
            RenderSettings.ambientIntensity = ambIntensityOrig;
        }
    }

    private static Color Scale(Color c, float k)
    {
        return new Color(c.r * k, c.g * k, c.b * k, 1f);
    }

    private void UpdateSkybox(float ks)
    {
        if (skyboxOrig == null || lookBaked) return; // baked skybox is already in the scene
        if (tintSkybox && ks > 0.001f)
        {
            if (skyboxInst == null)
            {
                skyboxInst = new Material(skyboxOrig);
                skyboxInst.name = skyboxOrig.name + " (PlanetOverhaul)";
                skyHasTint = skyboxOrig.HasProperty("_Tint");
                skyHasExposure = skyboxOrig.HasProperty("_Exposure");
                if (skyHasTint) skyTintOrig = skyboxOrig.GetColor("_Tint");
                if (skyHasExposure) skyExposureOrig = skyboxOrig.GetFloat("_Exposure");
                RenderSettings.skybox = skyboxInst;
            }
            if (skyHasTint)
            {
                Color t = new Color(skyTintOrig.r * skyboxTint.r, skyTintOrig.g * skyboxTint.g, skyTintOrig.b * skyboxTint.b, skyTintOrig.a);
                skyboxInst.SetColor("_Tint", Color.Lerp(skyTintOrig, t, ks));
            }
            if (skyHasExposure) skyboxInst.SetFloat("_Exposure", Mathf.Lerp(skyExposureOrig, skyExposureOrig * skyboxExposure, ks));
        }
        else if (skyboxInst != null)
        {
            if (CanRestoreGlobals()) RenderSettings.skybox = skyboxOrig;
            Destroy(skyboxInst);
            skyboxInst = null;
        }
    }

    private void UpdateSun()
    {
        if (sunLight == null) return;
        if (!sunHasBase)
        {
            sunBaseColor = sunLight.color; sunBaseIntensity = sunLight.intensity;
            sunLastApplied = sunBaseColor; sunLastIntensity = sunBaseIntensity;
            sunHasBase = true;
        }
        else if (sunLight.color != sunLastApplied || !Mathf.Approximately(sunLight.intensity, sunLastIntensity))
        {
            // somebody else (DayNightCycle, the inspector...) changed it: that is the new base
            sunBaseColor = sunLight.color; sunBaseIntensity = sunLight.intensity;
        }

        float ss = sunStrength * strength * presence;
        if (gradeSun && ss > 0.001f)
        {
            sunTouched = true;
            Color tint = Color.Lerp(sunTint, sunDuskTint, dusk);
            Color graded = new Color(sunBaseColor.r * tint.r, sunBaseColor.g * tint.g, sunBaseColor.b * tint.b, sunBaseColor.a);
            Color target = Color.Lerp(sunBaseColor, graded, ss);
            float it = Mathf.Lerp(sunBaseIntensity, sunBaseIntensity * sunIntensityMultiplier * (1f - 0.45f * Gust01), ss);
            if (sunLight.color != target) sunLight.color = target;
            if (!Mathf.Approximately(sunLight.intensity, it)) sunLight.intensity = it;
        }
        else if (sunTouched)
        {
            sunTouched = false;
            sunLight.color = sunBaseColor;
            sunLight.intensity = sunBaseIntensity;
        }
        sunLastApplied = sunLight.color;
        sunLastIntensity = sunLight.intensity;
    }

    // ------------------------------------------------------------------ sky dome

    private void BuildSky()
    {
        Shader sh = Shader.Find("Sprites/Default");
        if (sh == null) sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (sh == null) return;

        const int rings = 20, segs = 32;
        int vc = (rings + 1) * (segs + 1);
        domeDirs = new Vector3[vc];
        domeCols = new Color[vc];
        int[] tris = new int[rings * segs * 6];
        int vi = 0;
        for (int r = 0; r <= rings; r++)
        {
            float phi = Mathf.PI * r / rings;
            float y = Mathf.Cos(phi), rr = Mathf.Sin(phi);
            for (int s = 0; s <= segs; s++)
            {
                float th = 2f * Mathf.PI * s / segs;
                domeDirs[vi++] = new Vector3(rr * Mathf.Cos(th), y, rr * Mathf.Sin(th));
            }
        }
        int ti = 0;
        for (int r = 0; r < rings; r++)
        {
            for (int s = 0; s < segs; s++)
            {
                int a = r * (segs + 1) + s, b = a + segs + 1;
                tris[ti++] = a; tris[ti++] = b; tris[ti++] = a + 1;
                tris[ti++] = a + 1; tris[ti++] = b; tris[ti++] = b + 1;
            }
        }
        domeMesh = new Mesh();
        domeMesh.name = "PlanetOverhaul_SkyDome";
        domeMesh.MarkDynamic();
        domeMesh.vertices = domeDirs;
        domeMesh.triangles = tris;
        domeMesh.colors = domeCols;
        domeMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2.5f);

        domeMat = new Material(sh);
        domeMat.hideFlags = HideFlags.HideAndDontSave;
        domeMat.name = "PlanetOverhaul_SkyDome";

        GameObject g = new GameObject("PlanetOverhaul_SkyDome");
        g.transform.SetParent(fxRoot, false);
        g.AddComponent<MeshFilter>().sharedMesh = domeMesh;
        domeRend = g.AddComponent<MeshRenderer>();
        domeRend.sharedMaterial = domeMat;
        domeRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        domeRend.receiveShadows = false;
        domeRend.sortingOrder = -100;   // drawn before other transparents (particles etc.)
        domeRend.enabled = false;
        domeT = g.transform;
    }

    private void UpdateDome(Color hz, Color zn, float k)
    {
        if (domeMesh == null || domeRend == null) return;
        if (!skyDome || k < 0.002f) { domeRend.enabled = false; return; }
        domeRend.enabled = true;

        Vector3 sunLocal = Quaternion.FromToRotation(up, Vector3.up) * toStar;
        float glowAmt = (Mathf.Lerp(0.15f, 1f, Day01) * (0.6f + dusk)) * (1f - 0.5f * Gust01);
        float hA = horizonOpacity, zA = zenithOpacity;
        zA = Mathf.Lerp(zA * 0.8f, zA, Day01);
        for (int i = 0; i < domeDirs.Length; i++)
        {
            Vector3 d = domeDirs[i];
            float h = d.y;
            float t = Mathf.Pow(Mathf.Clamp01(h), 0.55f);
            Color c = Color.Lerp(hz, zn, t);
            float a = Mathf.Lerp(hA, zA, t);
            if (h < 0f) a *= Smooth(-0.4f, 0f, h);
            float sd = Mathf.Max(0f, Vector3.Dot(d, sunLocal));
            float glow = sd * sd; glow *= glow; glow *= glow;   // ^8
            glow *= glowAmt;
            c.r += sunGlowColor.r * glow * 0.7f; c.g += sunGlowColor.g * glow * 0.7f; c.b += sunGlowColor.b * glow * 0.7f;
            a = Mathf.Clamp01((a + glow * 0.25f) * k);
            c.a = a;
            domeCols[i] = c;
        }
        domeMesh.colors = domeCols;
    }

    // ------------------------------------------------------------------ dust / ash / gusts

    private ParticleSystem MakePS(string name, out Transform t)
    {
        GameObject g = new GameObject(name);
        g.SetActive(false);
        g.transform.SetParent(fxRoot, false);
        ParticleSystem ps = g.AddComponent<ParticleSystem>();
        t = g.transform;
        return ps;
    }

    private static Gradient FadeGradient(float fadeIn, float fadeOut)
    {
        Gradient gr = new Gradient();
        gr.SetKeys(
            new GradientColorKey[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new GradientAlphaKey[] {
                new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, fadeIn),
                new GradientAlphaKey(1f, 1f - fadeOut), new GradientAlphaKey(0f, 1f) });
        return gr;
    }

    private void BuildDust()
    {
        dustMat = MakeFx(false, Color.white, softDot, 3000);
        if (dustMat == null) return;
        float R = dustRadius;

        // fine ash flakes
        dustPS = MakePS("PlanetOverhaul_Dust", out dustT);
        var main = dustPS.main;
        main.loop = true;
        main.duration = 5f;
        main.playOnAwake = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 900;
        main.startLifetime = new ParticleSystem.MinMaxCurve(8f, 14f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.2f);
        main.startColor = new ParticleSystem.MinMaxGradient(dustColor, new Color(dustColor.r * 0.6f, dustColor.g * 0.6f, dustColor.b * 0.6f, dustColor.a));
        main.gravityModifier = 0f;
        var em = dustPS.emission;
        em.enabled = true;
        em.rateOverTime = 40f * dustAmount;
        var sh = dustPS.shape;
        sh.enabled = true;
        sh.shapeType = ParticleSystemShapeType.Box;
        sh.scale = new Vector3(R * 2f, R * 0.7f, R * 2f);
        var vel = dustPS.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.Local;
        vel.x = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);
        vel.y = new ParticleSystem.MinMaxCurve(-0.45f, -0.1f);
        vel.z = new ParticleSystem.MinMaxCurve(windSpeed * 0.6f, windSpeed * 1.4f);
        var nz = dustPS.noise;
        nz.enabled = true;
        nz.strength = 0.35f; nz.frequency = 0.4f; nz.scrollSpeed = 0.2f; nz.damping = true;
        nz.quality = ParticleSystemNoiseQuality.Low;
        var col = dustPS.colorOverLifetime;
        col.enabled = true;
        col.color = new ParticleSystem.MinMaxGradient(FadeGradient(0.15f, 0.3f));
        ParticleSystemRenderer pr = dustPS.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = dustMat;
        pr.renderMode = ParticleSystemRenderMode.Billboard;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        pr.receiveShadows = false;
        dustPS.gameObject.SetActive(true);
        dustPS.Play();

        // big soft dust sheets, only during gusts
        gustPS = MakePS("PlanetOverhaul_GustDust", out gustT);
        var gm = gustPS.main;
        gm.loop = true;
        gm.duration = 5f;
        gm.playOnAwake = true;
        gm.simulationSpace = ParticleSystemSimulationSpace.World;
        gm.maxParticles = 260;
        gm.startLifetime = new ParticleSystem.MinMaxCurve(3.5f, 6f);
        gm.startSpeed = 0f;
        gm.startSize = new ParticleSystem.MinMaxCurve(4f, 9f);
        gm.startColor = new Color(dustColor.r, dustColor.g, dustColor.b, 0.10f);
        var gem = gustPS.emission;
        gem.enabled = true;
        gem.rateOverTime = 0f;
        var gsh = gustPS.shape;
        gsh.enabled = true;
        gsh.shapeType = ParticleSystemShapeType.Box;
        gsh.scale = new Vector3(R * 3f, R * 0.5f, R * 3f);
        var gv = gustPS.velocityOverLifetime;
        gv.enabled = true;
        gv.space = ParticleSystemSimulationSpace.Local;
        gv.x = new ParticleSystem.MinMaxCurve(-1f, 1f);
        gv.y = new ParticleSystem.MinMaxCurve(-0.3f, 0.3f);
        gv.z = new ParticleSystem.MinMaxCurve(6f, 14f);
        var gc = gustPS.colorOverLifetime;
        gc.enabled = true;
        gc.color = new ParticleSystem.MinMaxGradient(FadeGradient(0.3f, 0.4f));
        ParticleSystemRenderer gpr = gustPS.GetComponent<ParticleSystemRenderer>();
        gpr.sharedMaterial = dustMat;
        gpr.renderMode = ParticleSystemRenderMode.Billboard;
        gpr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        gpr.receiveShadows = false;
        gustPS.gameObject.SetActive(true);
        gustPS.Play();
    }

    private void UpdateDustEmission()
    {
        if (dustPS == null) return;
        float on = (dust && presence > 0.02f) ? presence * Mathf.Min(1f, strength * 2f) : 0f;
        float g = Gust01;
        float ws = windSpeed * (1f + 6f * g);

        var em = dustPS.emission;
        em.rateOverTime = 40f * dustAmount * (1f + gustDustBoost * g) * on;
        var vel = dustPS.velocityOverLifetime;
        vel.z = new ParticleSystem.MinMaxCurve(ws * 0.6f, ws * 1.4f);
        var main = dustPS.main;
        main.startColor = new ParticleSystem.MinMaxGradient(dustColor, new Color(dustColor.r * 0.6f, dustColor.g * 0.6f, dustColor.b * 0.6f, dustColor.a));

        if (gustPS != null)
        {
            var gem = gustPS.emission;
            gem.rateOverTime = 18f * g * dustAmount * on;
            var gv = gustPS.velocityOverLifetime;
            gv.z = new ParticleSystem.MinMaxCurve(ws * 1.0f + 3f, ws * 2.0f + 6f);
        }
    }

    private void UpdateGusts()
    {
        float t = Time.time;
        if (!gusts && !gustRunning) { Gust01 = Mathf.MoveTowards(Gust01, 0f, Time.deltaTime * 0.1f); if (Gust01 <= 0f) gustRunning = false; return; }
        if (!gustRunning && t >= nextGust)
        {
            TriggerGust();
        }
        if (gustRunning)
        {
            float u = (t - gustStart) / Mathf.Max(1f, gustDur);
            if (u >= 1f)
            {
                gustRunning = false;
                Gust01 = 0f;
                nextGust = t + Random.Range(gustInterval.x, gustInterval.y);
            }
            else
            {
                Gust01 = gustPeak * Smooth(0f, 0.25f, u) * (1f - Smooth(0.6f, 1f, u));
            }
        }
        else Gust01 = 0f;
    }

    // ------------------------------------------------------------------ far lightning

    private void BuildLightning()
    {
        Shader sh = Shader.Find("Sprites/Default");
        if (sh == null) sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (sh == null) return;

        quadFacing = new Mesh();
        quadFacing.name = "PlanetOverhaul_Quad";
        quadFacing.vertices = new Vector3[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f) };
        quadFacing.uv = new Vector2[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
        quadFacing.triangles = new int[] { 0, 1, 2, 0, 2, 3 };
        quadFacing.RecalculateBounds();

        glowMat = new Material(sh); glowMat.hideFlags = HideFlags.HideAndDontSave;
        glowMat2 = new Material(sh); glowMat2.hideFlags = HideFlags.HideAndDontSave;
        if (glowMat.HasProperty("_MainTex")) { glowMat.SetTexture("_MainTex", softDot); glowMat2.SetTexture("_MainTex", softDot); }
        if (glowMat.HasProperty("_BaseMap")) { glowMat.SetTexture("_BaseMap", softDot); glowMat2.SetTexture("_BaseMap", softDot); }

        glowBigT = MakeGlowQuad("PlanetOverhaul_FlashCloud", glowMat, -60, out glowBigR);
        glowCoreT = MakeGlowQuad("PlanetOverhaul_FlashCore", glowMat2, -50, out glowCoreR);
    }

    private Transform MakeGlowQuad(string name, Material m, int order, out MeshRenderer mr)
    {
        GameObject g = new GameObject(name);
        g.transform.SetParent(fxRoot, false);
        g.AddComponent<MeshFilter>().sharedMesh = quadFacing;
        mr = g.AddComponent<MeshRenderer>();
        mr.sharedMaterial = m;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        mr.sortingOrder = order;
        mr.enabled = false;
        return g.transform;
    }

    private void StartFlash()
    {
        if (!active) return;
        flashRunning = true;
        flashStart = Time.time;
        int n = Random.Range(2, 5);
        flashPulses = new float[n];
        float t = 0f;
        for (int i = 0; i < n; i++) { flashPulses[i] = t; t += Random.Range(0.08f, 0.3f); }

        Vector3 tan = Vector3.ProjectOnPlane(Random.onUnitSphere, up);
        if (tan.sqrMagnitude < 0.01f) tan = Vector3.ProjectOnPlane(Vector3.right, up);
        tan.Normalize();
        float el = Random.Range(3f, 14f) * Mathf.Deg2Rad;
        flashDirWorld = (tan * Mathf.Cos(el) + up * Mathf.Sin(el)).normalized;

        if (thunder && audioEnabled)
        {
            thunderAt = Time.time + Random.Range(2.5f, 6.5f);
            thunderVol = Random.Range(0.35f, 0.85f);
        }
    }

    private void UpdateLightning()
    {
        float t = Time.time;
        if (!flashRunning && farLightning && presence > 0.05f && t >= nextFlash)
        {
            StartFlash();
            float k = 1f - 0.5f * Gust01;
            nextFlash = t + Random.Range(lightningInterval.x, lightningInterval.y) * k;
        }
        if (flashRunning)
        {
            float x = t - flashStart;
            float e = 0f;
            for (int i = 0; i < flashPulses.Length; i++)
            {
                float d = x - flashPulses[i];
                if (d >= 0f) e += Mathf.Clamp01(d / 0.04f) * Mathf.Exp(-d * 7f) * (i == 0 ? 1f : 0.75f);
            }
            flashEnergy = Mathf.Clamp01(e);
            if (x > flashPulses[flashPulses.Length - 1] + 1.0f) { flashRunning = false; flashEnergy = 0f; }
        }
        else flashEnergy = 0f;

        if (thunderAt > 0f && t >= thunderAt)
        {
            thunderAt = -1f;
            if (thunderSrc != null && thunderClip != null && presence > 0.1f)
                thunderSrc.PlayOneShot(thunderClip, Mathf.Clamp01(thunderVol * masterVolume * GameAudioSettings.Sfx * presence));
        }
    }

    private void UpdateGlowTransforms(Vector3 cp)
    {
        if (glowBigT == null) return;
        float e = flashEnergy * lightningIntensity * presence * strength;
        bool show = farLightning && e > 0.004f && cam != null;
        glowBigR.enabled = show; glowCoreR.enabled = show;
        if (!show) return;

        Vector3 pos = cp + flashDirWorld * domeRadius * 0.9f;
        Quaternion rot = Quaternion.LookRotation(cp - pos, up);
        glowBigT.SetPositionAndRotation(pos, rot);
        glowCoreT.SetPositionAndRotation(pos, rot);
        glowBigT.localScale = new Vector3(domeRadius * 1.1f, domeRadius * 0.34f, 1f);
        glowCoreT.localScale = new Vector3(domeRadius * 0.22f, domeRadius * 0.16f, 1f);
        glowMat.color = new Color(0.50f, 0.58f, 1.0f, Mathf.Clamp01(0.55f * e));
        glowMat2.color = new Color(1.3f, 1.35f, 1.6f, Mathf.Clamp01(0.95f * e));
    }

    // ------------------------------------------------------------------ toxic fissures

    private void BuildFissures()
    {
        Material baseMat = MakeFx(true, Color.black, null, 3000);
        if (baseMat == null) return;
        fissureTex = MakeFissureTexture(128);
        if (baseMat.HasProperty("_BaseMap")) baseMat.SetTexture("_BaseMap", fissureTex);
        if (baseMat.HasProperty("_MainTex")) baseMat.SetTexture("_MainTex", fissureTex);

        fissureMesh = new Mesh();
        fissureMesh.name = "PlanetOverhaul_FissureQuad";
        fissureMesh.vertices = new Vector3[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(-0.5f, 0f, 0.5f) };
        fissureMesh.uv = new Vector2[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
        fissureMesh.triangles = new int[] { 0, 3, 2, 0, 2, 1 };
        fissureMesh.RecalculateNormals();
        fissureMesh.RecalculateBounds();

        for (int i = 0; i < 16; i++)
        {
            Fissure f = new Fissure();
            GameObject g = new GameObject("PlanetOverhaul_Fissure" + i);
            g.SetActive(false);
            g.transform.SetParent(fxRoot, false);
            g.AddComponent<MeshFilter>().sharedMesh = fissureMesh;
            MeshRenderer mr = g.AddComponent<MeshRenderer>();
            f.mat = new Material(baseMat);
            f.mat.hideFlags = HideFlags.HideAndDontSave;
            mr.sharedMaterial = f.mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            f.t = g.transform;
            if (fissureGlowLight > 0f)
            {
                GameObject lgo = new GameObject("Glow");
                lgo.transform.SetParent(g.transform, false);
                lgo.transform.localPosition = new Vector3(0f, 0.8f, 0f); // a little above the crack so it lights the ground around it
                f.glow = lgo.AddComponent<Light>();
                f.glow.type = LightType.Point;
                f.glow.range = fissureGlowRange;
                f.glow.shadows = LightShadows.None;
                f.glow.color = new Color(fissureColor.r, fissureColor.g, fissureColor.b, 1f);
                f.glow.enabled = false;
            }
            f.phase = Random.value * 6.28f;
            f.speed = Random.Range(0.5f, 1.6f);
            fiss.Add(f);
        }
        DestroyOwned(baseMat);

        GameObject lg = new GameObject("PlanetOverhaul_FissureLight");
        lg.transform.SetParent(fxRoot, false);
        fissureLightObj = lg.AddComponent<Light>();
        fissureLightObj.type = LightType.Point;
        fissureLightObj.range = 16f;
        fissureLightObj.shadows = LightShadows.None;
        fissureLightObj.color = new Color(fissureColor.r, fissureColor.g, fissureColor.b, 1f);
        fissureLightObj.intensity = 0f;
        fissureLightObj.enabled = false;
    }

    private int ActiveFissureCount()
    {
        return fissures && presence > 0.05f ? Mathf.Min(fissureCount, fiss.Count) : 0;
    }

    private void TickFissures()
    {
        if (fiss.Count == 0) return;
        Vector3 cp = cam != null ? cam.transform.position : center + up * radius;
        int want = ActiveFissureCount();
        int placedNow = 0;
        for (int i = 0; i < fiss.Count; i++)
        {
            Fissure f = fiss[i];
            if (i >= want)
            {
                if (f.placed) { f.placed = false; f.t.gameObject.SetActive(false); }
                continue;
            }
            bool need = !f.placed;
            if (f.placed)
            {
                float d = Vector3.Distance(f.pos, cp);
                if (d > fissureDistance.y * 1.25f) need = true;
            }
            if (need && placedNow < 2)
            {
                placedNow++;
                if (!PlaceFissure(f, cp)) { f.placed = false; f.t.gameObject.SetActive(false); }
            }
        }
    }

    private bool PlaceFissure(Fissure f, Vector3 cp)
    {
        for (int attempt = 0; attempt < 6; attempt++)
        {
            Vector3 tan = Vector3.ProjectOnPlane(Random.onUnitSphere, up);
            if (tan.sqrMagnitude < 0.01f) continue;
            tan.Normalize();
            float d = Mathf.Lerp(fissureDistance.x, fissureDistance.y, Mathf.Sqrt(Random.value));
            float ang = d / Mathf.Max(10f, radius);
            Vector3 dir = up * Mathf.Cos(ang) + tan * Mathf.Sin(ang);
            Vector3 origin = center + dir * (radius + 25f);
            Vector3 toC = (center - origin).normalized;
            int n = Physics.RaycastNonAlloc(new Ray(origin, toC), hitBuf, 60f, groundMask, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue; int bi = -1;
            for (int h = 0; h < n; h++)
            {
                RaycastHit hit = hitBuf[h];
                if (hit.collider == null || hit.collider.attachedRigidbody != null) continue;
                Vector3 radial = (hit.point - center).normalized;
                if (Vector3.Dot(hit.normal, radial) < 0.8f) continue;
                if (hit.distance < best) { best = hit.distance; bi = h; }
            }
            if (bi < 0) continue;

            RaycastHit hh = hitBuf[bi];
            Vector3 fwd = Vector3.ProjectOnPlane(Random.onUnitSphere, hh.normal);
            if (fwd.sqrMagnitude < 0.01f) continue;
            f.pos = hh.point + hh.normal * 0.06f;
            f.normal = hh.normal;
            f.length = Random.Range(3.5f, 9f);
            f.width = f.length * Random.Range(0.2f, 0.32f);
            f.t.SetPositionAndRotation(f.pos, Quaternion.LookRotation(fwd.normalized, hh.normal));
            f.t.localScale = new Vector3(f.width, 1f, f.length);
            f.born = Time.time;
            f.placed = true;
            f.t.gameObject.SetActive(true);
            return true;
        }
        return false;
    }

    private void UpdateFissureGlow()
    {
        if (fiss.Count == 0) return;
        Vector3 cp = cam != null ? cam.transform.position : center + up * radius;
        float tm = Time.time;
        float nearest = float.MaxValue;
        Fissure nf = null;
        float nearestPulse = 1f;
        for (int i = 0; i < fiss.Count; i++)
        {
            Fissure f = fiss[i];
            if (!f.placed) continue;
            float d = Vector3.Distance(f.pos, cp);
            float fade = Smooth(0f, 1.5f, tm - f.born) * (1f - Smooth(fissureDistance.y * 0.85f, fissureDistance.y * 1.2f, d));
            float pulse = 0.65f + 0.35f * Mathf.Sin(tm * f.speed + f.phase);
            pulse *= 0.9f + 0.2f * Mathf.PerlinNoise(tm * 3f, f.phase * 7f);
            float k = fissureBrightness * pulse * fade * presence * strength;
            Color c = new Color(fissureColor.r * k, fissureColor.g * k, fissureColor.b * k, 1f);
            if (f.mat.HasProperty("_BaseColor")) f.mat.SetColor("_BaseColor", c);
            if (f.mat.HasProperty("_Color")) f.mat.SetColor("_Color", c);
            if (f.glow != null)
            {
                float gk = fissureGlowLight * k / Mathf.Max(0.01f, fissureBrightness);
                f.glow.enabled = gk > 0.02f;
                f.glow.intensity = gk;
            }
            if (d < nearest) { nearest = d; nf = f; nearestPulse = pulse * fade; }
        }
        if (fissureLightObj != null)
        {
            if (fissureLight && nf != null)
            {
                float k = fissureBrightness * 0.7f * nearestPulse * (1f - Smooth(18f, 42f, nearest)) * presence * strength;
                fissureLightObj.enabled = k > 0.02f;
                fissureLightObj.intensity = k;
                fissureLightObj.transform.position = nf.pos + nf.normal * 1.0f;
            }
            else fissureLightObj.enabled = false;
        }
    }

    // ------------------------------------------------------------------ audio

    private void BuildAudio()
    {
        if (fxRoot == null) return;
        windClip = MakeClip("PO_Wind", SynthWind());
        droneClip = MakeClip("PO_Drone", SynthDrone());
        thunderClip = MakeClip("PO_Thunder", SynthThunder());
        clankClips = new AudioClip[4];
        for (int i = 0; i < 4; i++) clankClips[i] = MakeClip("PO_Clank" + i, SynthClank(i));

        windSrc = MakeSource("PlanetOverhaul_Wind", windClip, true);
        droneSrc = MakeSource("PlanetOverhaul_Drone", droneClip, true);
        oneShotSrc = MakeSource("PlanetOverhaul_Machinery", null, false);
        thunderSrc = MakeSource("PlanetOverhaul_Thunder", null, false);
    }

    private AudioSource MakeSource(string name, AudioClip clip, bool loop)
    {
        GameObject g = new GameObject(name);
        g.transform.SetParent(fxRoot, false);
        AudioSource s = g.AddComponent<AudioSource>();
        s.clip = clip;
        s.loop = loop;
        s.playOnAwake = false;
        s.spatialBlend = 0f;
        s.dopplerLevel = 0f;
        s.volume = 0f;
        if (loop && clip != null) s.Play();
        return s;
    }

    private static AudioClip MakeClip(string name, float[] data)
    {
        AudioClip c = AudioClip.Create(name, data.Length, 1, SampleRate, false);
        c.SetData(data, 0);
        return c;
    }

    private void UpdateAudio()
    {
        if (windSrc == null) return;
        float dt = Time.deltaTime;
        float sfx = GameAudioSettings.Sfx;
        float on = audioEnabled ? presence * Mathf.Min(1f, strength * 2f) : 0f;
        float master = masterVolume * sfx * on;

        float wt = master * windVolume * (0.3f + 0.7f * Gust01) * (0.85f + 0.15f * Mathf.Sin(Time.time * 0.37f));
        windSrc.volume = Mathf.MoveTowards(windSrc.volume, wt, dt * 0.25f);
        windSrc.pitch = 0.9f + 0.25f * Gust01;
        if (!windSrc.isPlaying && windSrc.volume > 0.001f) windSrc.Play();

        float dtgt = master * droneVolume * (0.8f + 0.2f * (1f - Day01));
        droneSrc.volume = Mathf.MoveTowards(droneSrc.volume, dtgt, dt * 0.15f);
        if (!droneSrc.isPlaying && droneSrc.volume > 0.001f) droneSrc.Play();

        if (Time.time >= nextClank)
        {
            nextClank = Time.time + Random.Range(clankInterval.x, clankInterval.y);
            if (master > 0.01f && clankClips != null)
            {
                AudioClip c = clankClips[Random.Range(0, clankClips.Length)];
                oneShotSrc.pitch = Random.Range(0.85f, 1.15f);
                oneShotSrc.PlayOneShot(c, Mathf.Clamp01(clankVolume * master * Random.Range(0.5f, 1f)));
            }
        }
    }

    // ------------------------------------------------------------------ materials and textures

    private static Material MakeFx(bool additive, Color color, Texture tex, int queue)
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (sh == null) sh = Shader.Find("Particles/Standard Unlit");
        if (sh == null) sh = Shader.Find("Sprites/Default");
        if (sh == null) return null;
        Material m = new Material(sh);
        m.hideFlags = HideFlags.HideAndDontSave;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Color")) m.SetColor("_Color", color);
        if (tex != null)
        {
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
        }
        if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
        if (m.HasProperty("_Blend")) m.SetFloat("_Blend", additive ? 2f : 0f);
        if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
        if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
        m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetInt("_DstBlend", additive ? (int)UnityEngine.Rendering.BlendMode.One : (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = queue;
        m.SetOverrideTag("RenderType", "Transparent");
        return m;
    }

    private static Texture2D MakeSoftDot(int size, float power)
    {
        Texture2D t = new Texture2D(size, size, TextureFormat.RGBA32, false);
        t.hideFlags = HideFlags.HideAndDontSave;
        t.wrapMode = TextureWrapMode.Clamp;
        t.filterMode = FilterMode.Bilinear;
        Color32[] px = new Color32[size * size];
        float half = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x - half) / half, dy = (y - half) / half;
                float a = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy)), power);
                px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        t.SetPixels32(px);
        t.Apply(false, true);
        return t;
    }

    // tileable value noise (period wraps, so the texture repeats without a seam)
    private static float Hash01(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777215f;
        }
    }

    private static int Mod(int a, int p)
    {
        return ((a % p) + p) % p;
    }

    private static float PNoise(float x, float y, int period, int seed)
    {
        int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
        float fx = x - xi, fy = y - yi;
        fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
        int x0 = Mod(xi, period), x1 = Mod(xi + 1, period), y0 = Mod(yi, period), y1 = Mod(yi + 1, period);
        float a = Mathf.Lerp(Hash01(x0, y0, seed), Hash01(x1, y0, seed), fx);
        float b = Mathf.Lerp(Hash01(x0, y1, seed), Hash01(x1, y1, seed), fx);
        return Mathf.Lerp(a, b, fy);
    }

    private static float PFbm(float u, float v, int basePeriod, int octaves, int seed)
    {
        float sum = 0f, amp = 0.5f, norm = 0f;
        for (int o = 0; o < octaves; o++)
        {
            int p = basePeriod << o;
            sum += amp * PNoise(u * p, v * p, p, seed + o * 17);
            norm += amp;
            amp *= 0.5f;
        }
        return sum / norm;
    }

    /// <summary>Grey (neutral for the x2 detail multiply) with rust-orange blotches and dark scorch patches.</summary>
    private static Texture2D MakeDetailTexture(int size)
    {
        Texture2D t = new Texture2D(size, size, TextureFormat.RGBA32, true);
        t.hideFlags = HideFlags.HideAndDontSave;
        t.wrapMode = TextureWrapMode.Repeat;
        t.filterMode = FilterMode.Bilinear;
        Color32[] px = new Color32[size * size];
        Color rust = new Color(0.68f, 0.40f, 0.22f, 1f);
        for (int y = 0; y < size; y++)
        {
            float v = (float)y / size;
            for (int x = 0; x < size; x++)
            {
                float u = (float)x / size;
                float n1 = PFbm(u, v, 3, 5, 11);
                float n2 = PFbm(u, v, 5, 4, 97);
                float grain = PNoise(u * 128f, v * 128f, 128, 7) - 0.5f;
                float rm = Smooth(0.46f, 0.70f, n1);
                float sm = Smooth(0.55f, 0.80f, n2);
                float r = Mathf.Lerp(0.5f, rust.r, rm), g = Mathf.Lerp(0.5f, rust.g, rm), b = Mathf.Lerp(0.5f, rust.b, rm);
                float k = (1f - 0.55f * sm) + grain * 0.2f;
                px[y * size + x] = new Color32(
                    (byte)Mathf.RoundToInt(Mathf.Clamp01(r * k) * 255f),
                    (byte)Mathf.RoundToInt(Mathf.Clamp01(g * k) * 255f),
                    (byte)Mathf.RoundToInt(Mathf.Clamp01(b * k) * 255f), 255);
            }
        }
        t.SetPixels32(px);
        t.Apply(true, true);
        return t;
    }

    /// <summary>A jagged glowing crack along the U axis; RGB goes from green to yellow-white at the core, alpha = brightness.</summary>
    private static Texture2D MakeFissureTexture(int size)
    {
        Texture2D t = new Texture2D(size, size, TextureFormat.RGBA32, true);
        t.hideFlags = HideFlags.HideAndDontSave;
        t.wrapMode = TextureWrapMode.Clamp;
        t.filterMode = FilterMode.Bilinear;
        Color32[] px = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            float v = (y + 0.5f) / size;
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size;
                // main crack + a weaker branch
                float c0 = 0.5f + (PNoise(u * 7f, 3.1f, 1024, 5) - 0.5f) * 0.28f + (PNoise(u * 19f, 8.3f, 1024, 9) - 0.5f) * 0.06f;
                float taper = Mathf.Pow(Mathf.Sin(Mathf.PI * u), 0.7f);
                float hw = 0.045f * taper * (0.6f + 0.8f * PNoise(u * 11f, 1.7f, 1024, 3));
                float d0 = Mathf.Abs(v - c0);
                float core = Mathf.Pow(Mathf.Clamp01(1f - d0 / Mathf.Max(0.001f, hw)), 0.6f);
                float halo = Mathf.Exp(-(d0 / (hw * 4f + 0.001f)) * (d0 / (hw * 4f + 0.001f))) * 0.45f * taper;

                float bu = Mathf.Clamp01((u - 0.35f) / 0.5f);
                float c1 = c0 + (u - 0.35f) * 0.55f;
                float hw1 = 0.028f * Mathf.Sin(Mathf.PI * bu);
                float d1 = Mathf.Abs(v - c1);
                float core1 = u > 0.35f ? Mathf.Pow(Mathf.Clamp01(1f - d1 / Mathf.Max(0.001f, hw1)), 0.6f) * 0.7f : 0f;

                float edge = Smooth(0f, 0.08f, u) * (1f - Smooth(0.92f, 1f, u)) * Smooth(0f, 0.08f, v) * (1f - Smooth(0.92f, 1f, v));
                float a = Mathf.Clamp01(Mathf.Max(Mathf.Max(core, core1), halo)) * edge;
                float hot = Mathf.Clamp01(Mathf.Max(core, core1));
                hot *= hot;
                byte r = (byte)Mathf.RoundToInt(Mathf.Lerp(0.35f, 1f, hot) * 255f);
                byte g = 255;
                byte b = (byte)Mathf.RoundToInt(Mathf.Lerp(0.15f, 0.7f, hot) * 255f);
                px[y * size + x] = new Color32(r, g, b, (byte)Mathf.RoundToInt(a * 255f));
            }
        }
        t.SetPixels32(px);
        t.Apply(true, true);
        return t;
    }

    // ------------------------------------------------------------------ procedural audio

    private static float Sn(double x)
    {
        return (float)System.Math.Sin(x);
    }

    private static void Normalize(float[] d, float peak)
    {
        float m = 0.0001f;
        for (int i = 0; i < d.Length; i++) { float a = Mathf.Abs(d[i]); if (a > m) m = a; }
        float k = peak / m;
        for (int i = 0; i < d.Length; i++) d[i] *= k;
    }

    /// <summary>10 s seamless wind: low-passed noise with slow swells and a faint whistle.</summary>
    private static float[] SynthWind()
    {
        int n = SampleRate * 10, f = SampleRate;
        System.Random rng = new System.Random(1234);
        float[] raw = new float[n + f];
        float y1 = 0f, y2 = 0f, y3 = 0f;
        const double TwoPi = 6.283185307179586;
        for (int i = 0; i < raw.Length; i++)
        {
            double t = (double)i / SampleRate;
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            float a = 0.05f + 0.035f * (0.5f + 0.5f * Sn(TwoPi * t / 10.0 * 2.0));
            y1 += a * (white - y1); y2 += a * (y1 - y2); y3 += a * (y2 - y3);
            float amp = 0.55f + 0.30f * Sn(TwoPi * t / 10.0) + 0.15f * Sn(TwoPi * t * 3.0 / 10.0 + 1.3);
            raw[i] = y3 * amp;
        }
        float[] o = new float[n];
        for (int i = f; i < n; i++) o[i] = raw[i];
        for (int i = 0; i < f; i++)
        {
            float u = (float)i / f;
            o[i] = raw[i] * Mathf.Sin(u * Mathf.PI * 0.5f) + raw[n + i] * Mathf.Cos(u * Mathf.PI * 0.5f);
        }
        Normalize(o, 0.8f);
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / SampleRate;
            float env = Mathf.Max(0f, Sn(TwoPi * t * 2.0 / 10.0));
            o[i] += 0.05f * Sn(TwoPi * 420.0 * t) * env;
        }
        Normalize(o, 0.85f);
        return o;
    }

    /// <summary>8 s seamless industrial hum (every frequency is a whole number of cycles in the loop).</summary>
    private static float[] SynthDrone()
    {
        int n = SampleRate * 8;
        float[] o = new float[n];
        const double TwoPi = 6.283185307179586;
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / SampleRate;
            float s = 0.50f * Sn(TwoPi * 55.0 * t)
                    + 0.35f * Sn(TwoPi * 55.125 * t + 0.8)
                    + 0.25f * Sn(TwoPi * 110.0 * t + 0.3 * System.Math.Sin(TwoPi * 0.25 * t))
                    + 0.15f * Sn(TwoPi * 82.5 * t)
                    + 0.10f * Sn(TwoPi * 165.0 * t)
                    + 0.05f * Sn(TwoPi * 330.125 * t);
            for (int k = 1; k <= 6; k++) s += 0.05f * Sn(TwoPi * 100.0 * k * t) / k;
            float lfo = 0.75f + 0.25f * Sn(TwoPi * 0.25 * t);
            float pulse = 1f + 0.2f * Sn(TwoPi * 1.5 * t);
            float v = s * lfo * pulse;
            o[i] = v / (1f + Mathf.Abs(v));
        }
        Normalize(o, 0.8f);
        return o;
    }

    private static void LowPass(float[] d, float a, int passes)
    {
        for (int p = 0; p < passes; p++)
        {
            float y = 0f;
            for (int i = 0; i < d.Length; i++) { y += a * (d[i] - y); d[i] = y; }
        }
    }

    /// <summary>Muffled far-off machinery: 0 single clang, 1 higher clang, 2 double hit, 3 deep thud with a hiss.</summary>
    private static float[] SynthClank(int variant)
    {
        int n = SampleRate * 2;
        float[] o = new float[n];
        System.Random rng = new System.Random(500 + variant * 77);
        const double TwoPi = 6.283185307179586;
        float[] ratio = { 1f, 2.756f, 5.404f, 8.933f, 13.34f };
        float[] decay = { 5f, 7f, 9f, 12f, 15f };
        float[] amp = { 1f, 0.7f, 0.5f, 0.35f, 0.2f };

        if (variant == 3)
        {
            double ph = 0.0;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                double f = 35.0 + 70.0 * System.Math.Exp(-t * 6.0);
                ph += TwoPi * f / SampleRate;
                float thump = (float)System.Math.Sin(ph) * Mathf.Exp(-t * 4.5f);
                float hiss = ((float)(rng.NextDouble() * 2.0 - 1.0)) * 0.25f * Mathf.Exp(-t * 3f);
                o[i] = thump + hiss;
            }
        }
        else
        {
            int hits = variant == 2 ? 2 : 1;
            for (int h = 0; h < hits; h++)
            {
                float start = h * 0.28f;
                float baseF = variant == 1 ? 330f + (float)rng.NextDouble() * 120f : 140f + (float)rng.NextDouble() * 120f + h * 50f;
                int s0 = (int)(start * SampleRate);
                for (int i = s0; i < n; i++)
                {
                    float t = (float)(i - s0) / SampleRate;
                    float v = 0f;
                    for (int p = 0; p < 5; p++) v += amp[p] * Sn(TwoPi * baseF * ratio[p] * t) * Mathf.Exp(-t * decay[p]);
                    float noise = ((float)(rng.NextDouble() * 2.0 - 1.0)) * Mathf.Exp(-t * 90f) * 0.5f;
                    o[i] += (v + noise) * Mathf.Min(1f, t / 0.003f) * (h == 0 ? 1f : 0.7f);
                }
            }
        }
        LowPass(o, 0.2f, 2);   // distance: take the highs off
        Normalize(o, 0.7f);
        return o;
    }

    /// <summary>6 s distant thunder: heavily low-passed noise with a few rolling swells.</summary>
    private static float[] SynthThunder()
    {
        int n = SampleRate * 6;
        float[] o = new float[n];
        System.Random rng = new System.Random(4242);
        for (int i = 0; i < n; i++) o[i] = (float)(rng.NextDouble() * 2.0 - 1.0);
        LowPass(o, 0.035f, 3);
        Normalize(o, 1f);
        float[] env = new float[n];
        int events = 6;
        for (int e = 0; e < events; e++)
        {
            float tk = e == 0 ? 0f : (float)rng.NextDouble() * 2.8f;
            float amp = e == 0 ? 1f : 0.35f + (float)rng.NextDouble() * 0.5f;
            float dec = 0.6f + (float)rng.NextDouble() * 0.5f;
            int s0 = (int)(tk * SampleRate);
            for (int i = s0; i < n; i++)
            {
                float t = (float)(i - s0) / SampleRate;
                env[i] += amp * Mathf.Min(1f, t / 0.25f) * Mathf.Exp(-t * dec);
            }
        }
        for (int i = 0; i < n; i++)
        {
            float tail = Mathf.Clamp01((n - i) / (0.8f * SampleRate));
            o[i] *= env[i] * tail;
        }
        Normalize(o, 0.85f);
        return o;
    }
}
