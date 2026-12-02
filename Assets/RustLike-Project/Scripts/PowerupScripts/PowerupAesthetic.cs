using UnityEngine;

/// <summary>
/// Looks only: the USB stick and its bubble gently bob together, the stick spins inside, and a soft
/// glow in the powerup's color surrounds it (shows through fog, so powerups stand out on the planet).
/// Put it on the powerup root and drag the USB child into Model (the "Bubble" child is found by name).
///
/// The USB mesh's pivot isn't at its middle, so on Start the model is moved so its visual
/// center sits on Center (the middle of the bubble), and it spins around that center.
/// Right-click the component > "Center Model" to do the same in the editor.
/// </summary>
public class PowerupAesthetic : MonoBehaviour
{
    [Tooltip("The part that floats and spins (the USB stick).")]
    [SerializeField] private Transform model;
    [Tooltip("The sphere around the stick; floats with it. Empty = child named \"Bubble\".")]
    [SerializeField] private Transform bubble;
    [Tooltip("Middle of the bubble, relative to this object. The model is centered here.")]
    [SerializeField] private Vector3 center = new Vector3(0f, 1f, 0f);
    [Tooltip("How far it bobs up and down.")]
    [SerializeField] private float floatHeight = 0.1f;
    [Tooltip("Bobs per second.")]
    [SerializeField] private float floatSpeed = 0.8f;
    [Tooltip("Degrees per second around the up axis.")]
    [SerializeField] private float spinSpeed = 60f;

    [Header("Glow")]
    [Tooltip("Halo diameter (world units). 0 = no glow.")]
    [SerializeField] private float glowSize = 3f;
    [Tooltip("Brightness of the halo (above 1 also blooms where bloom is on).")]
    [SerializeField] private float glowIntensity = 1.2f;

    private float lastBob;
    private float phase;
    private Transform glow;
    private Camera viewCamera;

    private void Start()
    {
        if (model == null) model = transform;
        if (bubble == null) bubble = transform.Find("Bubble");
        phase = Random.value * 10f; // so many powerups don't bob in sync
        CenterModel();
        CreateGlow();
    }

    private void Update()
    {
        float bob = Mathf.Sin((Time.time + phase) * floatSpeed * Mathf.PI * 2f) * floatHeight;
        Vector3 step = transform.up * (bob - lastBob);
        model.position += step;
        if (bubble != null) bubble.position += step; // the glow is the bubble's child, so it floats too
        lastBob = bob;

        // Spin around the stick's own middle, using the powerup's up (works on the planet too).
        Vector3 pivot = transform.TransformPoint(center) + transform.up * bob;
        model.RotateAround(pivot, transform.up, spinSpeed * Time.deltaTime);
    }

    // Halo always faces the camera.
    private void LateUpdate()
    {
        if (glow == null) return;
        if (viewCamera == null) viewCamera = Camera.main;
        if (viewCamera != null)
            glow.rotation = Quaternion.LookRotation(glow.position - viewCamera.transform.position, viewCamera.transform.up);
    }

    /// <summary>Move the model so the middle of everything it draws sits on Center.</summary>
    [ContextMenu("Center Model")]
    private void CenterModel()
    {
        if (model == null || model == transform) return;

        Renderer[] renderers = model.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return;

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);

        model.position += transform.TransformPoint(center) - bounds.center;
    }

    private void CreateGlow()
    {
        if (glowSize <= 0f) return;
        Material source = Resources.Load<Material>("StarGlow"); // additive, ignores fog
        if (source == null) return;

        Powerup powerup = GetComponent<Powerup>();
        Color color = powerup != null ? Powerup.ColorOf(powerup.Type) : Color.white;

        GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = "Glow";
        Destroy(quad.GetComponent<Collider>());
        glow = quad.transform;
        glow.SetParent(bubble != null ? bubble : transform, false);
        glow.position = transform.TransformPoint(center);
        // world size regardless of the bubble's scale
        Vector3 parentScale = glow.parent.lossyScale;
        glow.localScale = new Vector3(glowSize / Mathf.Max(0.001f, parentScale.x), glowSize / Mathf.Max(0.001f, parentScale.y), 1f);

        Material m = new Material(source);
        m.SetTexture("_MainTex", ShotEffects.SoftGlowTexture());
        m.SetColor("_Color", color * glowIntensity);
        MeshRenderer r = quad.GetComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
    }

}
