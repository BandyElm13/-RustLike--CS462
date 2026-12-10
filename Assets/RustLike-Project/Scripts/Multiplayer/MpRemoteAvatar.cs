using System.Collections.Generic;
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
    private TextMeshPro label;
    private Vector3 targetPos;
    private Quaternion targetRot = Quaternion.identity;
    private bool hasTarget;
    private Color color;
    private string playerName;
    private Material beamMaterial;
    private readonly List<Material> ownedMaterials = new List<Material>();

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
            ownedMaterials.Add(m);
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
            label.text = downed ? playerName + "\n<color=#FF4A3A>DOWN - hold " + MpConfig.ReviveKey + "</color>" : playerName;
        }
        ApplyBeam();
    }

    // The finder pillar is for a living teammate looking for someone who is down. Spectate already
    // sits on that person, and the old pulse faded the pillar to pure white.
    private void ApplyBeam()
    {
        if (beam == null) return;
        bool show = Downed && !MpSpectate.IsSpectating;
        if (beam.gameObject.activeSelf != show) beam.gameObject.SetActive(show);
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

        ApplyBeam();
        if (Downed && !MpSpectate.IsSpectating && beamRenderer != null)
        {
            if (beamMaterial == null)
            {
                beamMaterial = beamRenderer.material;
                if (!ownedMaterials.Contains(beamMaterial)) ownedMaterials.Add(beamMaterial);
            }
            // Stay in the player's own colour. Lerping all the way to white made a white beam.
            float pulse = 0.65f + 0.35f * Mathf.Sin(Time.time * 6f);
            Color c = new Color(color.r * pulse, color.g * pulse, color.b * pulse, 1f);
            beamMaterial.color = c;
            if (beamMaterial.HasProperty("_BaseColor")) beamMaterial.SetColor("_BaseColor", c);
        }

        // name faces the camera
        Camera cam = MpGameScene.ViewCamera;
        if (cam != null)
            label.transform.rotation = Quaternion.LookRotation(label.transform.position - cam.transform.position, cam.transform.up);
    }

    private void OnDestroy()
    {
        for (int i = 0; i < ownedMaterials.Count; i++)
            if (ownedMaterials[i] != null) Destroy(ownedMaterials[i]);
        ownedMaterials.Clear();
    }
}
