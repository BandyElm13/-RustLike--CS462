// This file was written or refactored with the assistance of AI coding tools
using UnityEngine;

/// <summary>
/// Red flash on an enemy when it's shot. Tints EVERY material slot (every sub-mesh) of every
/// mesh renderer on the enemy toward red and adds a red glow, then fades out over Duration.
/// Uses MaterialPropertyBlocks per material slot, so shared materials are never modified and
/// multi-material meshes flash on every part (the old extra-material overlay only covered the
/// last sub-mesh). Added automatically by EnemyStats.
/// </summary>
public class EnemyHitFlash : MonoBehaviour
{
    [Tooltip("Not needed any more (kept so existing prefabs don't lose data).")]
    [SerializeField] private Material flashMaterial;
    [Tooltip("Flash colour. Alpha = how strongly the body is tinted at the peak.")]
    [SerializeField] private Color flashColor = new Color(1f, 0.05f, 0.05f, 0.75f);
    [Tooltip("Extra red glow at the peak (works on materials with Emission; harmless otherwise).")]
    [SerializeField] private float glowIntensity = 2f;
    [Tooltip("Seconds until the flash has fully faded.")]
    [SerializeField] private float duration = 1f;
    [Tooltip("Higher = drops off faster right after the hit (1 = linear).")]
    [SerializeField] private float fadeSharpness = 2.5f;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

    private class Slot
    {
        public Renderer r; public int index;
        public bool hasBase, hasColor, hasEmission;
        public Color baseCol, col, emission;
    }

    private Slot[] slots = new Slot[0];
    private MaterialPropertyBlock block;
    private float timer;
    private bool applied;

    private void Awake()
    {
        block = new MaterialPropertyBlock();
        Collect();
    }

    // Gathers every material slot of every mesh renderer (skips particles, lines, trails).
    private void Collect()
    {
        var list = new System.Collections.Generic.List<Slot>();
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
        {
            if (!(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
            Material[] mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                Material m = mats[i];
                if (m == null) continue;
                var s = new Slot { r = r, index = i };
                s.hasBase = m.HasProperty(BaseColorId);
                s.hasColor = m.HasProperty(ColorId);
                s.hasEmission = m.HasProperty(EmissionId);
                if (s.hasBase) s.baseCol = m.GetColor(BaseColorId);
                if (s.hasColor) s.col = m.GetColor(ColorId);
                if (s.hasEmission)
                {
                    s.emission = m.IsKeywordEnabled("_EMISSION") ? m.GetColor(EmissionId) : Color.black;
                }
                list.Add(s);
            }
        }
        slots = list.ToArray();
    }

    public void Flash()
    {
        if (slots.Length == 0) Collect();
        timer = duration;
        applied = true;
        SetAmount(1f);
    }

    private void Update()
    {
        if (!applied) return;
        timer -= Time.deltaTime;
        if (timer <= 0f) { Clear(); return; }
        float t = Mathf.Clamp01(timer / Mathf.Max(0.01f, duration));
        SetAmount(Mathf.Pow(t, fadeSharpness));
    }

    private void SetAmount(float a)
    {
        float k = Mathf.Clamp01(flashColor.a * a);
        Color red = new Color(flashColor.r, flashColor.g, flashColor.b, 1f);
        Color glow = red * (glowIntensity * a);

        foreach (Slot s in slots)
        {
            if (s.r == null) continue;
            s.r.GetPropertyBlock(block, s.index);
            if (s.hasBase) { Color c = Color.Lerp(s.baseCol, red, k); c.a = s.baseCol.a; block.SetColor(BaseColorId, c); }
            if (s.hasColor) { Color c = Color.Lerp(s.col, red, k); c.a = s.col.a; block.SetColor(ColorId, c); }
            if (s.hasEmission) block.SetColor(EmissionId, s.emission + glow);
            s.r.SetPropertyBlock(block, s.index);
        }
    }

    private void Clear()
    {
        applied = false;
        foreach (Slot s in slots)
        {
            if (s.r == null) continue;
            s.r.SetPropertyBlock(null, s.index);
        }
    }

    private void OnDisable()
    {
        if (applied) Clear();
    }
}
