using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// Drives one Poiyomi emission layer on one material slot of one Renderer from
/// AudioVisualizeManager. MaterialPropertyBlock keeps the change local to the
/// selected renderer and material slot instead of modifying the shared material.
/// </summary>
[AddComponentMenu("Audio Visualize Anything/Listeners/Poiyomi Emission (Per Object - Unlimited)")]
[Cilboxable]
public class BeatPoiyomiEmissionListener : MonoBehaviour
{
    [SerializeField, HideInInspector] protected AudioVisualizeManager audioAnalyzer;
    public enum EmissionLayer
    {
        [InspectorName("Emission 0")]
        Emission0,

        [InspectorName("Emission 1")]
        Emission1
    }

    protected int emissionStrength0Id;
    protected int emissionStrength1Id;

    [Header("Poiyomi Target")]
    [Tooltip("The exact MeshRenderer or SkinnedMeshRenderer whose emission should react. Defaults to the Renderer on this GameObject.")]
    [SerializeField] protected Renderer targetRenderer;
    [Tooltip("Zero-based index in the target Renderer's Materials list. Only this material slot is changed.")]
    [SerializeField, Min(0)] protected int materialSlot;
    [SerializeField] protected EmissionLayer emissionLayer = EmissionLayer.Emission0;

    [Header("Emission Strength")]
    [SerializeField, Min(0f)] protected float minimumStrength;
    [SerializeField, Min(0f)] protected float maximumStrength = 20f;
    [Tooltip("When enabled, the selected material's saved Poiyomi emission strength becomes the resting minimum.")]
    [SerializeField] protected bool useMaterialStrengthAsMinimum = true;

    [Header("Audio Response")]
    [Tooltip("Multiplies the blended full-range/frequency-range level before it is mapped between Minimum and Maximum Strength.")]
    [SerializeField, Range(0f, 100f)] protected float volumeMultiplier = 1f;
    [Tooltip("Frequency range used at the saturated end of the blend.")]
    [SerializeField] protected AudioVisualizeManager.FrequencyRange frequencyRange = AudioVisualizeManager.FrequencyRange.Low;
    [Tooltip("0 uses the normal full-range level. 100 uses only the selected frequency range. Values between blend both signals.")]
    [InspectorName("Range Saturation (%)")]
    [FormerlySerializedAs("bassSaturation")]
    [SerializeField, Range(0f, 100f)] protected float rangeSaturation;
    [Tooltip("0 follows the audio immediately. 1 produces the slowest, smoothest response.")]
    [SerializeField, Range(0f, 1f)] protected float smoothness = 0.35f;
    [Tooltip("0 updates continuously. Higher values hold each sampled strength for this many seconds, producing a choppy or strobe-like response.")]
    [InspectorName("Lag / Step Interval (Seconds)")]
    [SerializeField, Range(0f, 5f)] protected float lagIntervalSeconds;
    [Tooltip("Delays each captured audio reaction by this many seconds. 0 reacts immediately.")]
    [SerializeField, Range(0f, 5f)] protected float offsetSeconds;
    [Tooltip("When enabled, louder audio lowers emission strength instead of raising it.")]
    [SerializeField] protected bool invertResponse;

    protected MaterialPropertyBlock propertyBlock;
    protected int emissionStrengthPropertyId;
    protected float restingStrength;
    protected float currentStrength;
    protected float desiredStrength;
    protected float smoothVelocity;
    protected float nextSampleTime;
    protected bool initialized;
    protected bool warningLogged;
    protected int lastProcessedRevision = -1;
    protected readonly Queue<float> delayedApplyTimes = new Queue<float>();
    protected readonly Queue<float> delayedStrengths = new Queue<float>();

    protected virtual void Reset()
    {
        targetRenderer = GetComponent<Renderer>();
    }

    protected virtual void Awake()
    {
        Initialize();
    }

    protected virtual void Update()
    {
        if (!initialized && !Initialize())
        {
            return;
        }

        if (audioAnalyzer != null && lastProcessedRevision != audioAnalyzer.Output_Revision)
        {
            lastProcessedRevision = audioAnalyzer.Output_Revision;
            ListenToVolumeChange();
        }

        while (delayedApplyTimes.Count > 0 && delayedApplyTimes.Peek() <= Time.time)
        {
            delayedApplyTimes.Dequeue();
            desiredStrength = delayedStrengths.Dequeue();
        }

        if (smoothness <= 0f)
        {
            currentStrength = desiredStrength;
        }
        else
        {
            float smoothTime = Mathf.Lerp(0.01f, 0.75f, smoothness);
            currentStrength = Mathf.SmoothDamp(
                currentStrength,
                desiredStrength,
                ref smoothVelocity,
                smoothTime);
        }

        ApplyStrength(currentStrength);
    }

    public void ListenToVolumeChange()
    {
        if (!initialized && !Initialize())
        {
            return;
        }

        if (lagIntervalSeconds > 0f)
        {
            if (Time.time < nextSampleTime)
            {
                return;
            }

            nextSampleTime = Time.time + lagIntervalSeconds;
        }

        float lowerLimit = Mathf.Min(minimumStrength, maximumStrength);
        float upperLimit = Mathf.Max(minimumStrength, maximumStrength);
        if (audioAnalyzer == null)
        {
            return;
        }

        float fullRangeVolume = Mathf.Max(0f, audioAnalyzer.Output_Volume);
        float selectedRangeVolume = Mathf.Max(0f, audioAnalyzer.GetFrequencyRangeOutput(frequencyRange));
        float detectedVolume = Mathf.Lerp(
            fullRangeVolume,
            selectedRangeVolume,
            rangeSaturation / 100f);
        float normalizedResponse = Mathf.Clamp01(detectedVolume * volumeMultiplier);

        float targetStrength = invertResponse
            ? Mathf.Lerp(upperLimit, restingStrength, normalizedResponse)
            : Mathf.Lerp(restingStrength, upperLimit, normalizedResponse);

        if (offsetSeconds <= 0f)
        {
            delayedApplyTimes.Clear();
            delayedStrengths.Clear();
            desiredStrength = targetStrength;
        }
        else
        {
            delayedApplyTimes.Enqueue(Time.time + offsetSeconds);
            delayedStrengths.Enqueue(targetStrength);
        }
    }

    public void ResetEmission()
    {
        if (!initialized && !Initialize())
        {
            return;
        }

        desiredStrength = restingStrength;
        smoothVelocity = 0f;
        nextSampleTime = 0f;
        delayedApplyTimes.Clear();
        delayedStrengths.Clear();

        if (smoothness <= 0f)
        {
            currentStrength = restingStrength;
            ApplyStrength(currentStrength);
        }
    }

    protected bool Initialize()
    {
        initialized = false;

        if (targetRenderer == null)
        {
            targetRenderer = GetComponent<Renderer>();
        }

        if (targetRenderer == null)
        {
            LogWarningOnce("No target Renderer is assigned.");
            return false;
        }

        Material[] materials = targetRenderer.sharedMaterials;
        if (materialSlot < 0 || materialSlot >= materials.Length)
        {
            LogWarningOnce(
                $"Material Slot {materialSlot} is outside the target Renderer's 0-{Mathf.Max(0, materials.Length - 1)} range.");
            return false;
        }

        Material selectedMaterial = materials[materialSlot];
        if (selectedMaterial == null)
        {
            LogWarningOnce($"Material Slot {materialSlot} is empty.");
            return false;
        }

        emissionStrength0Id = Shader.PropertyToID("_EmissionStrength");
        emissionStrength1Id = Shader.PropertyToID("_EmissionStrength1");
        emissionStrengthPropertyId = emissionLayer == EmissionLayer.Emission0
            ? emissionStrength0Id
            : emissionStrength1Id;

        if (!selectedMaterial.HasProperty(emissionStrengthPropertyId))
        {
            string propertyName = emissionLayer == EmissionLayer.Emission0
                ? "_EmissionStrength"
                : "_EmissionStrength1";
            LogWarningOnce(
                $"Material '{selectedMaterial.name}' does not expose Poiyomi property {propertyName}. " +
                "Make that emission strength Animated before locking the material.");
            return false;
        }

        if (propertyBlock == null)
        {
            propertyBlock = new MaterialPropertyBlock();
        }

        float lowerLimit = Mathf.Min(minimumStrength, maximumStrength);
        float upperLimit = Mathf.Max(minimumStrength, maximumStrength);
        restingStrength = useMaterialStrengthAsMinimum
            ? Mathf.Clamp(selectedMaterial.GetFloat(emissionStrengthPropertyId), lowerLimit, upperLimit)
            : lowerLimit;
        currentStrength = restingStrength;
        desiredStrength = restingStrength;
        warningLogged = false;
        initialized = true;
        ApplyStrength(currentStrength);
        return true;
    }

    protected void ApplyStrength(float strength)
    {
        if (!initialized || targetRenderer == null)
        {
            return;
        }

        targetRenderer.GetPropertyBlock(propertyBlock, materialSlot);
        propertyBlock.SetFloat(emissionStrengthPropertyId, strength);
        targetRenderer.SetPropertyBlock(propertyBlock, materialSlot);
    }

    protected virtual void OnValidate()
    {
        materialSlot = Mathf.Max(0, materialSlot);
        maximumStrength = Mathf.Max(maximumStrength, minimumStrength);

        if (targetRenderer == null)
        {
            targetRenderer = GetComponent<Renderer>();
        }

        initialized = false;
        warningLogged = false;
    }

    protected void LogWarningOnce(string message)
    {
        if (warningLogged)
        {
            return;
        }

        Debug.LogWarning($"{nameof(BeatPoiyomiEmissionListener)} on '{name}': {message}", this);
        warningLogged = true;
    }
}
