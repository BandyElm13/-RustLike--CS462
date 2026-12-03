// This file was written or refactored with the assistance of AI coding tools
using UnityEngine;

/// <summary>
/// Player shot tracer (Resources/Tracer.prefab): a bright glowing streak from the muzzle to where the
/// shot landed. It ignores fog, has a hot white core fading to amber at the far end, narrows and
/// fades out quickly, and pops a tiny muzzle flash. Impact sparks are added by PlayerShooting.
/// </summary>
[RequireComponent(typeof(LineRenderer))]
public class BulletTracer : MonoBehaviour
{
    public float lifetime = 0.12f;
    [Tooltip("Width at the muzzle end / at the far end.")]
    public float startWidth = 0.09f;
    public float endWidth = 0.16f;
    public Color coreColor = new Color(1f, 0.97f, 0.85f, 1f);
    public Color tailColor = new Color(1f, 0.55f, 0.1f, 1f);
    [Tooltip("Size of the small flash at the muzzle (0 = none).")]
    public float muzzleFlashSize = 0.4f;

    private LineRenderer line;
    private float age;

    public void Fire(Vector3 from, Vector3 to)
    {
        line = GetComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.positionCount = 2;
        line.SetPosition(0, from);
        line.SetPosition(1, to);
        line.numCapVertices = 2;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        if (ShotEffects.BeamMaterial != null) line.sharedMaterial = ShotEffects.BeamMaterial;

        Apply(1f);
        if (muzzleFlashSize > 0f) ShotEffects.Flash(from, coreColor, muzzleFlashSize, 0.05f);
        Destroy(gameObject, lifetime);
    }

    private void Update()
    {
        if (line == null) return;
        age += Time.deltaTime;
        Apply(1f - Mathf.Clamp01(age / lifetime));
    }

    private void Apply(float k)
    {
        line.startWidth = startWidth * k;
        line.endWidth = endWidth * k;
        line.startColor = new Color(coreColor.r, coreColor.g, coreColor.b, k);
        line.endColor = new Color(tailColor.r, tailColor.g, tailColor.b, k * 0.7f);
    }
}
