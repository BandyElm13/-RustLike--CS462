using UnityEngine;

/// <summary>
/// Dungeon beacon (BEACON pillar in the planet scene): pulses red so players can find the dungeon.
///  - Stretches the solid pillar skyward like a Minecraft beacon (using Resources/StarNoFog so it
///    ignores fog and blooms) and wraps a soft glowing halo around its full height.
///  - The existing child Light is made a Point light with a limited Range, so the red light only
///    colors the area around the beacon instead of the whole planet. It pulses with the pillar.
/// </summary>
public class BeaconPulse : MonoBehaviour
{
    [Header("Pulse")]
    [Tooltip("Pulses per second.")]
    [SerializeField] private float pulseSpeed = 0.6f;
    [SerializeField] private Color color = new Color(1f, 0.05f, 0.03f, 1f);

    [Header("Pillar & Sky Beam")]
    [Tooltip("No-fog material for the pillar. Empty = Resources/StarNoFog.")]
    [SerializeField] private Material noFogMaterial;
    [Tooltip("HDR brightness of the pillar at the dimmest / brightest point of the pulse.")]
    [SerializeField] private float pillarMinIntensity = 1.5f;
    [SerializeField] private float pillarMaxIntensity = 5f;
    [Tooltip("How far up into the sky the beacon extends (world units).")]
    [SerializeField] private float beamHeight = 1500f;
    [Tooltip("Width of the soft outer glow around the beam.")]
    [SerializeField] private float beamHaloWidth = 6f;

    [Header("Light (local only)")]
    [Tooltip("Light to pulse. Empty = the first Light in children.")]
    [SerializeField] private Light beaconLight;
    [Tooltip("How far the red light reaches (world units).")]
    [SerializeField] private float lightRange = 45f;
    [SerializeField] private float lightMinIntensity = 2f;
    [SerializeField] private float lightMaxIntensity = 12f;
    [Tooltip("Move the light to the pillar's base (where the dungeon entrance is).")]
    [SerializeField] private bool lightAtBase = true;

    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private Material pillarMaterial;
    private LineRenderer beamHalo;

    private void Start()
    {
        // Remember where the bottom of the pillar sits before stretching it skyward.
        Vector3 baseWorld = transform.TransformPoint(new Vector3(0f, -0.5f, 0f));

        if (beaconLight == null) beaconLight = GetComponentInChildren<Light>();
        if (beaconLight != null)
        {
            beaconLight.type = LightType.Point;          // local light, not planet-wide
            beaconLight.range = lightRange;
            beaconLight.color = color;
            beaconLight.shadows = LightShadows.None;
            if (lightAtBase)
            {
                beaconLight.transform.SetParent(null, true); // keep light anchored at ground level
                beaconLight.transform.position = baseWorld + transform.up * 2f;
            }
        }

        // Stretch the solid pillar mesh to full sky height while keeping its base anchored on the ground.
        Vector3 scale = transform.localScale;
        scale.y = beamHeight;
        transform.localScale = scale;
        transform.position = baseWorld + transform.up * (beamHeight * 0.5f);

        if (noFogMaterial == null) noFogMaterial = Resources.Load<Material>("StarNoFog");
        Renderer pillar = GetComponent<Renderer>();
        if (pillar != null && noFogMaterial != null)
        {
            pillarMaterial = new Material(noFogMaterial);
            pillar.sharedMaterial = pillarMaterial;
            pillar.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        BuildSkyHalo(baseWorld);
    }

    private void BuildSkyHalo(Vector3 startPos)
    {
        Vector3 endPos = startPos + transform.up * beamHeight;
        GameObject go = new GameObject("BeaconSkyBeam_Halo");
        go.transform.SetParent(transform, true);

        beamHalo = go.AddComponent<LineRenderer>();
        beamHalo.useWorldSpace = true;
        beamHalo.positionCount = 2;
        beamHalo.SetPosition(0, startPos);
        beamHalo.SetPosition(1, endPos);
        beamHalo.numCapVertices = 0;
        beamHalo.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        beamHalo.receiveShadows = false;
        if (ShotEffects.BeamMaterial != null) beamHalo.sharedMaterial = ShotEffects.BeamMaterial;
    }

    private void Update()
    {
        // Smooth 0..1..0 pulse.
        float t = 0.5f - 0.5f * Mathf.Cos(Time.time * pulseSpeed * Mathf.PI * 2f);

        if (beaconLight != null)
            beaconLight.intensity = Mathf.Lerp(lightMinIntensity, lightMaxIntensity, t);

        if (pillarMaterial != null)
            pillarMaterial.SetColor(ColorId, color * Mathf.Lerp(pillarMinIntensity, pillarMaxIntensity, t));

        if (beamHalo != null)
        {
            float pulseWidth = Mathf.Lerp(0.9f, 1.15f, t);
            beamHalo.startWidth = beamHalo.endWidth = beamHaloWidth * pulseWidth;

            Color haloCol = color;
            haloCol.a = Mathf.Lerp(0.3f, 0.6f, t);
            beamHalo.startColor = beamHalo.endColor = haloCol;
        }
    }

    private void OnDestroy()
    {
        if (pillarMaterial != null) Destroy(pillarMaterial);
    }
}
