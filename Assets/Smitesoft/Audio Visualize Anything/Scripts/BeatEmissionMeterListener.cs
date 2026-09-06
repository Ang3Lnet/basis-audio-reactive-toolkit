using UnityEngine;

/// <summary>Five texture levels driven by the shared analyzer, isolated to emission 1 on one renderer slot.</summary>
[Cilboxable]
[DisallowMultipleComponent]
[AddComponentMenu("Audio Visualize Anything/Listeners/Poiyomi Emission 1 Volume Meter")]
public sealed class BeatEmissionMeterListener : MonoBehaviour
{
    [SerializeField, HideInInspector] private AudioVisualizeManager audioAnalyzer;
    [Header("Poiyomi Emission 1")]
    [SerializeField] private Renderer targetRenderer;
    [SerializeField, Min(0)] private int materialSlot;
    [SerializeField, Range(0f, 20f), Tooltip("Brightness of lit meter bars. Silence turns only emission 1 off.")]
    private float emissionStrength = 2f;

    // Separate references keep all five frames editable and saveable through the existing CILBox proxy inspector.
    [Header("Meter Images (Lowest to Highest)")]
    [SerializeField] private Texture2D level1;
    [SerializeField] private Texture2D level2;
    [SerializeField] private Texture2D level3;
    [SerializeField] private Texture2D level4;
    [SerializeField] private Texture2D level5;

    [Header("Audio Response")]
    [SerializeField] private AudioVisualizeManager.FrequencyRange frequencyRange = AudioVisualizeManager.FrequencyRange.Low;
    [SerializeField, Range(0f, 100f), InspectorName("Range Saturation (%)")]
    private float rangeSaturation = 100f;
    [SerializeField, Range(0f, 100f), Tooltip("Raise this if the meter stays low; lower it if it stays full.")]
    private float volumeMultiplier = 25f;
    [SerializeField, Range(0f, 0.05f), Tooltip("Analyzer levels below this are treated as silence, before the multiplier.")]
    private float noiseFloor = 0.0005f;
    [SerializeField, Range(0f, 1f), InspectorName("Attack (Seconds)")]
    private float attackSeconds = 0.025f;
    [SerializeField, Range(0f, 2f), InspectorName("Decay (Seconds)")]
    private float decaySeconds = 0.16f;
    [SerializeField, Range(0f, 0.08f), Tooltip("Prevents rapid toggling at a boundary between two bar levels.")]
    private float hysteresis = 0.015f;

    [HideInInspector] public float inputLevel;
    [HideInInspector] public float meterLevel;
    [HideInInspector] public int litBars;
    private Renderer boundRenderer;
    private int boundSlot = -1;
    private bool useRendererBlock;
    private MaterialPropertyBlock block;
    private Texture originalMap;
    private float originalStrength;
    private Texture lastMap;
    private float lastStrength = -1f;
    private int lastRevision = -1;

    private void Reset()
    {
        targetRenderer = GetComponent<Renderer>();
    }

    private void Update()
    {
        if (boundRenderer != targetRenderer || boundSlot != materialSlot)
        {
            Restore();
            if (!Bind()) return;
        }
        if (boundRenderer == null) return;

        if (audioAnalyzer == null || !audioAnalyzer.Output_IsPlaying)
        {
            inputLevel = 0f;
            lastRevision = -1;
        }
        else if (lastRevision != audioAnalyzer.Output_Revision)
        {
            lastRevision = audioAnalyzer.Output_Revision;
            float overall = Mathf.Abs(audioAnalyzer.Output_Volume);
            float band = Mathf.Abs(audioAnalyzer.GetFrequencyRangeOutput(frequencyRange));
            inputLevel = Mathf.Lerp(overall, band, Mathf.Clamp01(rangeSaturation * 0.01f));
        }

        float wanted = Mathf.Clamp01(Mathf.Max(0f, inputLevel - noiseFloor) * volumeMultiplier);
        float seconds = wanted > meterLevel ? attackSeconds : decaySeconds;
        meterLevel = seconds <= 0f ? wanted
            : Mathf.Lerp(meterLevel, wanted, 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(0.0001f, seconds)));
        if (wanted == 0f && meterLevel < 0.001f) meterLevel = 0f;

        float margin = Mathf.Clamp(hysteresis, 0f, 0.08f);
        while (litBars < 5 && meterLevel >= Boundary(litBars + 1) + margin) litBars++;
        while (litBars > 0 && meterLevel < Boundary(litBars) - margin) litBars--;
        if (meterLevel <= 0f) litBars = 0;

        Texture map = Frame(litBars);
        float strength = litBars > 0 && map != null ? Mathf.Max(0f, emissionStrength) : 0f;
        if (map == null) map = originalMap;
        // A per-slot block hides the Animator's renderer-wide block. On a single-material
        // renderer, share its block so the existing emission 0 animation remains visible.
        ReadBlock();
        if (map == lastMap && strength == lastStrength
            && block.GetTexture("_EmissionMap1") == map
            && block.GetFloat("_EmissionStrength1") == strength) return;
        if (map != null) block.SetTexture("_EmissionMap1", map);
        block.SetFloat("_EmissionStrength1", strength);
        WriteBlock();
        lastMap = map;
        lastStrength = strength;
    }

    private bool Bind()
    {
        if (targetRenderer == null) targetRenderer = GetComponent<Renderer>();
        if (targetRenderer == null) return false;
        Material[] materials = targetRenderer.sharedMaterials;
        if (materialSlot < 0 || materialSlot >= materials.Length) return false;
        Material material = materials[materialSlot];
        if (material == null || !material.HasProperty("_EmissionMap1") || !material.HasProperty("_EmissionStrength1"))
            return false;
        if (block == null) block = new MaterialPropertyBlock();
        useRendererBlock = materials.Length == 1;
        boundRenderer = targetRenderer;
        boundSlot = materialSlot;
        ReadBlock();
        originalMap = block.HasProperty("_EmissionMap1") ? block.GetTexture("_EmissionMap1") : material.GetTexture("_EmissionMap1");
        originalStrength = block.HasProperty("_EmissionStrength1") ? block.GetFloat("_EmissionStrength1") : material.GetFloat("_EmissionStrength1");
        lastMap = null;
        lastStrength = -1f;
        return true;
    }

    private float Boundary(int bars)
    {
        return bars == 1 ? 0.04f : (bars - 1) * 0.2f;
    }

    private Texture Frame(int bars)
    {
        if (bars <= 1) return level1;
        if (bars == 2) return level2;
        if (bars == 3) return level3;
        if (bars == 4) return level4;
        return level5;
    }

    private void OnDisable()
    {
        Restore();
        inputLevel = 0f;
        meterLevel = 0f;
        litBars = 0;
        lastRevision = -1;
    }

    private void Restore()
    {
        if (boundRenderer != null && block != null && boundSlot >= 0)
        {
            ReadBlock();
            if (originalMap != null) block.SetTexture("_EmissionMap1", originalMap);
            block.SetFloat("_EmissionStrength1", originalStrength);
            WriteBlock();
        }
        boundRenderer = null;
        boundSlot = -1;
        lastStrength = -1f;
    }

    private void ReadBlock()
    {
        if (useRendererBlock) boundRenderer.GetPropertyBlock(block);
        else boundRenderer.GetPropertyBlock(block, boundSlot);
    }

    private void WriteBlock()
    {
        if (useRendererBlock) boundRenderer.SetPropertyBlock(block);
        else boundRenderer.SetPropertyBlock(block, boundSlot);
    }
}
