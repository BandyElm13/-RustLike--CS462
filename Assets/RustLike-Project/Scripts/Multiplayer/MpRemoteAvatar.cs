using TMPro;
using UnityEngine;

/// <summary>
/// Another player as seen on this computer: a simple astronaut built from primitives in their slot colour
/// (yellow / red / blue / green), with their name above the head. Smoothly follows their network position.
/// Downed: lies on the ground, name shows DOWN, and a tall pulsing light beam in their colour marks the spot
/// so teammates can find them. No colliders, no "Player" tag: enemies and physics ignore it.
/// (The project's own player is first-person only, so there is no third-person model to reuse yet.)
/// </summary>
public class MpRemoteAvatar : MonoBehaviour
{
    public int PlayerId { get; private set; }
    public bool Downed { get; private set; }
    public Vector3 Position => transform.position;

    private Transform visual;
    private Transform beam;
    private Renderer beamRenderer;
    private Transform bean;
    private Renderer beanCore;
    private Renderer beanShell;
    private Transform beanRing;
    private Light beanLight;
    private float beanTime;
    private Color beanColor;
    private TextMeshPro label;
    private Vector3 targetPos;
    private Quaternion targetRot = Quaternion.identity;
    private bool hasTarget;
    private Color color;
    private string playerName;

    public static MpRemoteAvatar Create(MpPlayer p, Vector3 scale)
    {
        var go = new GameObject("MP Player " + p.Name);
        var a = go.AddComponent<MpRemoteAvatar>();
        a.Build(p, scale);
        return a;
    }

    private void Build(MpPlayer p, Vector3 scale)
    {
        PlayerId = p.Id;
        color = p.Color;
        playerName = p.Name;
        transform.localScale = scale;

        visual = new GameObject("Body").transform;
        visual.SetParent(transform, false);

        // Player pivot = capsule centre (2 units tall). Parts placed around it.
        Part(PrimitiveType.Capsule, new Vector3(0f, -0.25f, 0f), new Vector3(0.9f, 0.72f, 0.9f), color);           // suit
        Part(PrimitiveType.Sphere, new Vector3(0f, 0.62f, 0f), new Vector3(0.78f, 0.78f, 0.78f), Color.white);       // helmet
        Part(PrimitiveType.Cube, new Vector3(0f, 0.66f, 0.3f), new Vector3(0.5f, 0.3f, 0.25f), new Color(0.08f, 0.09f, 0.12f)); // visor
        Part(PrimitiveType.Cube, new Vector3(0f, -0.05f, -0.48f), new Vector3(0.62f, 0.75f, 0.3f), Color.Lerp(color, Color.white, 0.35f)); // backpack
        Part(PrimitiveType.Cube, new Vector3(0f, 0.2f, 0.47f), new Vector3(0.28f, 0.2f, 0.06f), Color.Lerp(color, Color.black, 0.3f)); // chest badge

        // finder beam (only while downed)
        beam = Part(PrimitiveType.Cylinder, new Vector3(0f, 25f, 0f), new Vector3(0.18f, 25f, 0.18f), color, transform).transform;
        BuildBean(color);
        beamRenderer = beam.GetComponent<Renderer>();
        beamRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        beam.gameObject.SetActive(false);

        // name tag
        var tag = new GameObject("Name");
        tag.transform.SetParent(transform, false);
        label = tag.AddComponent<TextMeshPro>();
        label.transform.localPosition = new Vector3(0f, 1.45f, 0f);
        if (MpUi.Font != null) label.font = MpUi.Font;
        label.fontSize = 3f;
        label.alignment = TextAlignmentOptions.Center;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.rectTransform.sizeDelta = new Vector2(8f, 2f);
        label.color = color;
        label.outlineWidth = 0.2f;
        label.outlineColor = new Color32(0, 0, 0, 200);
        label.text = playerName;
    }


    private static Shader litShader;

    private GameObject Part(PrimitiveType type, Vector3 pos, Vector3 scale, Color c, Transform parent = null)
    {
        GameObject g = GameObject.CreatePrimitive(type);
        Collider col = g.GetComponent<Collider>();
        if (col != null) DestroyImmediate(col); // no physics: can't block or push anyone
        g.transform.SetParent(parent != null ? parent : visual, false);
        g.transform.localPosition = pos;
        g.transform.localScale = scale;
        Renderer r = g.GetComponent<Renderer>();
        if (r != null)
        {
            if (litShader == null)
                litShader = Shader.Find("Universal Render Pipeline/Lit");
            Material m = litShader != null ? new Material(litShader) : r.material;
            m.color = c;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            r.sharedMaterial = m;
        }
        return g;
    }

    // private GameObject Part(PrimitiveType type, Vector3 pos, Vector3 scale, Color c, Transform parent = null)
    // {
    //     GameObject g = GameObject.CreatePrimitive(type);
    //     Collider col = g.GetComponent<Collider>();
    //     if (col != null) DestroyImmediate(col); // no physics: can't block or push anyone
    //     g.transform.SetParent(parent != null ? parent : visual, false);
    //     g.transform.localPosition = pos;
    //     g.transform.localScale = scale;
    //     Renderer r = g.GetComponent<Renderer>();
    //     if (r != null)
    //     {
    //         Material m = r.material; // instance of the project's default (URP Lit) material
    //         m.color = c;
    //         if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
    //     }
    //     return g;
    // }

    /// <summary>World pose from the network (already converted from the ship frame in the Hub).</summary>
    public void SetTarget(Vector3 pos, Quaternion rot, bool downed, int health, int maxHealth)
    {
        bool first = !hasTarget;
        hasTarget = true;
        targetPos = pos;
        targetRot = rot;
        if (first || (transform.position - pos).sqrMagnitude > 64f) transform.SetPositionAndRotation(pos, rot); // teleport / first frame

        if (downed != Downed)
        {
            Downed = downed;
            beam.gameObject.SetActive(downed);
            if (bean != null)
            {
                bean.gameObject.SetActive(downed);
                if (downed) beanTime = Time.time;
            }
            label.text = downed ? playerName + "\n<color=#FF4A3A>DOWN - hold " + MpConfig.ReviveKey + "</color>" : playerName;
        }
    }

    // The life-bean lifts out of a downed suit: amber core in their slot colour, a soft shell, a ring.
    // It pulses instead of sitting as a flat primitive.
    private void BuildBean(Color slot)
    {
        beanColor = Color.Lerp(slot, new Color(1f, 0.54f, 0.08f), 0.45f);
        GameObject root = new GameObject("LifeBean");
        bean = root.transform;
        bean.SetParent(transform, false);
        bean.localPosition = new Vector3(0f, 0.35f, 0.05f);

        GameObject core = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        Strip(core);
        core.transform.SetParent(bean, false);
        core.transform.localScale = new Vector3(0.34f, 0.16f, 0.26f);
        beanCore = core.GetComponent<Renderer>();
        PaintLit(beanCore, beanColor, 1.6f);

        GameObject shell = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Strip(shell);
        shell.transform.SetParent(bean, false);
        shell.transform.localScale = Vector3.one * 0.55f;
        beanShell = shell.GetComponent<Renderer>();
        Material glow = PlanetModKit.MakeFxMaterial(true, new Color(beanColor.r, beanColor.g, beanColor.b, 0.45f), null, true, 3000);
        if (glow != null && beanShell != null) beanShell.sharedMaterial = glow;

        GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Strip(ring);
        ring.name = "BeanRing";
        ring.transform.SetParent(bean, false);
        ring.transform.localScale = new Vector3(0.9f, 0.012f, 0.9f);
        beanRing = ring.transform;
        PaintLit(ring.GetComponent<Renderer>(), beanColor, 2.2f);

        GameObject lightGo = new GameObject("BeanLight");
        lightGo.transform.SetParent(bean, false);
        beanLight = lightGo.AddComponent<Light>();
        beanLight.type = LightType.Point;
        beanLight.shadows = LightShadows.None;
        beanLight.range = 4.5f;
        beanLight.intensity = 1.1f;
        beanLight.color = beanColor;

        bean.gameObject.SetActive(false);
    }

    private static void Strip(GameObject g)
    {
        Collider col = g.GetComponent<Collider>();
        if (col != null) DestroyImmediate(col);
    }

    private static void PaintLit(Renderer r, Color c, float emission)
    {
        if (r == null) return;
        if (litShader == null) litShader = Shader.Find("Universal Render Pipeline/Lit");
        Material m = litShader != null ? new Material(litShader) : r.material;
        m.color = c;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_EmissionColor"))
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", c * emission);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.72f);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0.12f);
        r.sharedMaterial = m;
    }

    private void AnimateBean()
    {
        if (bean == null) return;
        float age = Time.time - beanTime;
        float rise = 1f - Mathf.Pow(1f - Mathf.Clamp01(age / 0.7f), 3f);
        float bob = Mathf.Sin(Time.time * 3.1f) * 0.07f;
        bean.localPosition = new Vector3(0f, Mathf.Lerp(0.25f, 1.65f, rise) + bob, 0.08f);
        bean.Rotate(0f, 36f * Time.deltaTime, 0f, Space.Self);

        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 5.4f);
        float scale = 1f + 0.14f * pulse;
        bean.localScale = new Vector3(scale, 0.92f + 0.1f * pulse, scale);

        if (beanCore != null)
        {
            Color glow = beanColor * Mathf.Lerp(1.1f, 2.6f, pulse);
            Material m = beanCore.material;
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", glow);
        }
        if (beanShell != null)
        {
            Color c = beanColor;
            c.a = Mathf.Lerp(0.22f, 0.6f, pulse);
            PlanetModKit.SetTint(beanShell.sharedMaterial, c);
        }
        if (beanRing != null)
        {
            float ringScale = Mathf.Lerp(0.75f, 1.35f, pulse);
            beanRing.localScale = new Vector3(ringScale, 0.012f, ringScale);
        }
        if (beanLight != null) beanLight.intensity = Mathf.Lerp(0.45f, 1.8f, pulse);
    }

    private void LateUpdate()
    {
        if (!hasTarget) return;
        float k = 1f - Mathf.Exp(-14f * Time.deltaTime);
        transform.position = Vector3.Lerp(transform.position, targetPos, k);
        transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, k);

        // lie down / stand up
        Quaternion lie = Downed ? Quaternion.Euler(-82f, 0f, 0f) : Quaternion.identity;
        Vector3 liePos = Downed ? new Vector3(0f, -0.65f, 0f) : Vector3.zero;
        float s = 1f - Mathf.Exp(-6f * Time.deltaTime);
        visual.localRotation = Quaternion.Slerp(visual.localRotation, lie, s);
        visual.localPosition = Vector3.Lerp(visual.localPosition, liePos, s);
        label.transform.localPosition = Downed ? new Vector3(0f, 0.6f, 0f) : new Vector3(0f, 1.45f, 0f);

        if (Downed && beamRenderer != null)
        {
            Color c = Color.Lerp(color, Color.white, 0.5f + 0.5f * Mathf.Sin(Time.time * 6f));
            Material m = beamRenderer.material;
            m.color = c;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        }
        if (Downed) AnimateBean();

        // name faces the camera
        Camera cam = MpGameScene.ViewCamera;
        if (cam != null)
            label.transform.rotation = Quaternion.LookRotation(label.transform.position - cam.transform.position, cam.transform.up);
    }
}
