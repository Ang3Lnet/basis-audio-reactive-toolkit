using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// Drives one or both Poiyomi emission layers on one material slot of one Renderer from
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
        Emission0 = 0,

        [InspectorName("Emission 1")]
        Emission1 = 1,

        [InspectorName("Control Both")]
        ControlBoth = 2
    }

    public enum StrobeFrequencyReference
    {
        Low = 0,
        Mid = 1,
        High = 2,
        None = 3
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
    [Tooltip("Only used by Control Both. Sets the independent minimum for Emission 1; the original pair controls Emission 0.")]
    [InspectorName("Emission 1 Minimum Strength")]
    [SerializeField, Min(0f)] protected float secondaryMinimumStrength;
    [Tooltip("Only used by Control Both. Sets the independent maximum for Emission 1; the original pair controls Emission 0.")]
    [InspectorName("Emission 1 Maximum Strength")]
    [SerializeField, Min(0f)] protected float secondaryMaximumStrength = 20f;
    [Tooltip("When enabled, each controlled emission layer's saved Poiyomi strength becomes that layer's resting minimum.")]
    [SerializeField] protected bool useMaterialStrengthAsMinimum = true;
    [Tooltip("Only used by Control Both. When enabled, Emission 1's saved Poiyomi strength becomes its resting minimum.")]
    [SerializeField] protected bool secondaryUseMaterialStrengthAsMinimum = true;

    [Header("Audio Response")]
    [Tooltip("Multiplies the blended full-range/frequency-range level before it is mapped between Minimum and Maximum Strength.")]
    [SerializeField, Range(0f, 100f)] protected float volumeMultiplier = 1f;
    [Tooltip("Frequency range used at the saturated end of the blend.")]
    [SerializeField] protected AudioVisualizeManager.FrequencyRange frequencyRange = AudioVisualizeManager.FrequencyRange.Low;
    [Tooltip("0 uses the normal full-range level. 100 uses only the selected frequency range. Values between blend both signals.")]
    [InspectorName("Range Saturation (%)")]
    [FormerlySerializedAs("bassSaturation")]
    [SerializeField, Range(0f, 100f)] protected float rangeSaturation;
    [Tooltip("How many seconds the regular Emission 0 response takes to rise toward louder audio. 0 reacts immediately. Does not affect flicker or strobe.")]
    [InspectorName("Attack (Seconds)")]
    [SerializeField, Range(0f, 2f)] protected float attackSeconds;
    [Tooltip("How many seconds the regular Emission 0 response takes to fall after the audio gets quieter. 0 reacts immediately. Does not affect flicker or strobe.")]
    [InspectorName("Decay (Seconds)")]
    [SerializeField, Range(0f, 5f)] protected float decaySeconds;
    [Header("Flicker")]
    [Tooltip("Enables occasional irregular connection dropouts on this emission layer.")]
    [SerializeField] protected bool enableFlickering;
    [Tooltip("Sets the peak threshold that can trigger a flicker. 0 requires virtually maximum-level peaks; 100 retains the broad, highly responsive range. Uses the same Overall/Range Saturation mix above.")]
    [InspectorName("Flicker Peak Sensitivity (%)")]
    [SerializeField, Range(0f, 100f)] protected float flickerSoundSensitivity;
    [Tooltip("Controls how deeply a triggered flicker drops the emission. 0 keeps full brightness; 100 allows complete connection dropouts.")]
    [InspectorName("Flicker Intensity (%)")]
    [SerializeField, Range(0f, 100f)] protected float flickerIntensity = 100f;
    [Tooltip("Blends the clean emission response with the full flicker result. 0 is completely dry; 100 applies the full flicker effect.")]
    [InspectorName("Flicker Saturation (%)")]
    [SerializeField, Range(0f, 100f)] protected float flickerSaturation = 100f;
    [Header("Strobe")]
    [Tooltip("Enables the regular timed strobe layer. This is independent from the irregular flicker layer.")]
    [SerializeField] protected bool enableStrobe;
    [StrobeRate]
    [Tooltip("Selects 1/16, 1/8, 1/4, 1/2, or 1 second per complete 50% on/off strobe cycle.")]
    [SerializeField] protected int strobeRate = 1;
    [Tooltip("Low, Mid, or High makes the selected analyzer range control pulse strength. None ignores audio and runs a full-strength timed strobe.")]
    [InspectorName("Strobe Frequency Reference")]
    [SerializeField] protected StrobeFrequencyReference strobeFrequencyReference = StrobeFrequencyReference.Low;
    [Tooltip("Blends the clean emission response with the full strobe result. 0 is completely dry; 100 applies the full strobe effect.")]
    [InspectorName("Strobe Saturation (%)")]
    [SerializeField, Range(0f, 100f)] protected float strobeSaturation = 100f;
    [Tooltip("0 follows the audio immediately. 1 produces the slowest, smoothest response.")]
    [SerializeField, Range(0f, 1f)] protected float smoothness = 0.35f;
    [Tooltip("0 updates continuously. Higher values hold each sampled strength for this many seconds, producing a choppy or strobe-like response.")]
    [InspectorName("Lag / Step Interval (Seconds)")]
    [SerializeField, Range(0f, 5f)] protected float lagIntervalSeconds;
    [Tooltip("Delays each captured audio reaction by this many seconds. 0 reacts immediately.")]
    [SerializeField, Range(0f, 5f)] protected float offsetSeconds;
    [Tooltip("When enabled, louder audio lowers emission strength instead of raising it.")]
    [SerializeField] protected bool invertResponse;

    [Header("Emission 1 Audio Response")]
    [Tooltip("Only used by Control Both. Multiplies Emission 1's blended full-range/frequency-range level before mapping it between its minimum and maximum strength.")]
    [SerializeField, Range(0f, 100f)] protected float secondaryVolumeMultiplier = 1f;
    [Tooltip("Only used by Control Both. Frequency range used at the saturated end of Emission 1's blend.")]
    [SerializeField] protected AudioVisualizeManager.FrequencyRange secondaryFrequencyRange = AudioVisualizeManager.FrequencyRange.Low;
    [Tooltip("Only used by Control Both. 0 uses full-range level; 100 uses only Emission 1's selected frequency range.")]
    [InspectorName("Emission 1 Range Saturation (%)")]
    [SerializeField, Range(0f, 100f)] protected float secondaryRangeSaturation;
    [Tooltip("Only used by Control Both. How many seconds Emission 1 takes to rise toward louder audio. 0 reacts immediately.")]
    [InspectorName("Emission 1 Attack (Seconds)")]
    [SerializeField, Range(0f, 2f)] protected float secondaryAttackSeconds;
    [Tooltip("Only used by Control Both. How many seconds Emission 1 takes to fall after the audio gets quieter. 0 reacts immediately.")]
    [InspectorName("Emission 1 Decay (Seconds)")]
    [SerializeField, Range(0f, 5f)] protected float secondaryDecaySeconds;
    [Tooltip("Only used by Control Both. Enables independent irregular connection dropouts on Emission 1.")]
    [SerializeField] protected bool secondaryEnableFlickering;
    [Tooltip("Only used by Control Both. Sets the audio peak threshold that can trigger Emission 1 flicker.")]
    [InspectorName("Emission 1 Flicker Peak Sensitivity (%)")]
    [SerializeField, Range(0f, 100f)] protected float secondaryFlickerSoundSensitivity;
    [Tooltip("Only used by Control Both. Controls how deeply a triggered Emission 1 flicker drops its strength.")]
    [InspectorName("Emission 1 Flicker Intensity (%)")]
    [SerializeField, Range(0f, 100f)] protected float secondaryFlickerIntensity = 100f;
    [Tooltip("Only used by Control Both. Blends Emission 1's clean response with its full flicker result. 0 is completely dry; 100 applies the full flicker effect.")]
    [InspectorName("Emission 1 Flicker Saturation (%)")]
    [SerializeField, Range(0f, 100f)] protected float secondaryFlickerSaturation = 100f;
    [Tooltip("Only used by Control Both. Enables an independent regular timed strobe on Emission 1.")]
    [SerializeField] protected bool secondaryEnableStrobe;
    [StrobeRate]
    [Tooltip("Only used by Control Both. Selects Emission 1's independent 1/16, 1/8, 1/4, 1/2, or 1 second strobe cycle.")]
    [SerializeField] protected int secondaryStrobeRate = 1;
    [Tooltip("Only used by Control Both. Selects the analyzer range controlling Emission 1's strobe strength, or None for clock-only strobing.")]
    [SerializeField] protected StrobeFrequencyReference secondaryStrobeFrequencyReference = StrobeFrequencyReference.Low;
    [Tooltip("Only used by Control Both. Blends Emission 1's clean response with its full strobe result. 0 is completely dry; 100 applies the full strobe effect.")]
    [InspectorName("Emission 1 Strobe Saturation (%)")]
    [SerializeField, Range(0f, 100f)] protected float secondaryStrobeSaturation = 100f;
    [Tooltip("Only used by Control Both. 0 follows Emission 1 audio immediately; 1 produces its slowest, smoothest response.")]
    [SerializeField, Range(0f, 1f)] protected float secondarySmoothness = 0.35f;
    [Tooltip("Only used by Control Both. 0 updates Emission 1 continuously; higher values hold each sample for this many seconds.")]
    [SerializeField, Range(0f, 5f)] protected float secondaryLagIntervalSeconds;
    [Tooltip("Only used by Control Both. Delays Emission 1's captured audio reaction by this many seconds.")]
    [SerializeField, Range(0f, 5f)] protected float secondaryOffsetSeconds;
    [Tooltip("Only used by Control Both. When enabled, louder audio lowers Emission 1 strength instead of raising it.")]
    [SerializeField] protected bool secondaryInvertResponse;

    protected MaterialPropertyBlock propertyBlock;
    protected int emissionStrengthPropertyId;
    protected float restingStrength;
    protected float secondaryRestingStrength;
    protected float currentStrength;
    protected float secondaryCurrentStrength;
    protected float desiredStrength;
    protected float secondaryDesiredStrength;
    protected float smoothVelocity;
    protected float secondarySmoothVelocity;
    protected float envelopedResponse;
    protected float secondaryEnvelopedResponse;
    protected float nextSampleTime;
    protected float secondaryNextSampleTime;
    protected bool initialized;
    protected bool warningLogged;
    protected int lastProcessedRevision = -1;
    protected float latestNormalizedFlickerResponse;
    protected float secondaryLatestNormalizedFlickerResponse;
    protected float flickerBurstEndTime;
    protected float secondaryFlickerBurstEndTime;
    protected float nextFlickerStepTime;
    protected float secondaryNextFlickerStepTime;
    protected float flickerMultiplier = 1f;
    protected float secondaryFlickerMultiplier = 1f;
    protected float lastFlickerEvaluationTime;
    protected float secondaryLastFlickerEvaluationTime;
    protected readonly Queue<float> delayedApplyTimes = new Queue<float>();
    protected readonly Queue<float> delayedStrengths = new Queue<float>();
    protected readonly Queue<float> delayedSecondaryApplyTimes = new Queue<float>();
    protected readonly Queue<float> delayedSecondaryStrengths = new Queue<float>();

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

        while (emissionLayer == EmissionLayer.ControlBoth
            && delayedSecondaryApplyTimes.Count > 0
            && delayedSecondaryApplyTimes.Peek() <= Time.time)
        {
            delayedSecondaryApplyTimes.Dequeue();
            secondaryDesiredStrength = delayedSecondaryStrengths.Dequeue();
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

        if (emissionLayer == EmissionLayer.ControlBoth)
        {
            if (secondarySmoothness <= 0f)
            {
                secondaryCurrentStrength = secondaryDesiredStrength;
            }
            else
            {
                float secondarySmoothTime = Mathf.Lerp(0.01f, 0.75f, secondarySmoothness);
                secondaryCurrentStrength = Mathf.SmoothDamp(
                    secondaryCurrentStrength,
                    secondaryDesiredStrength,
                    ref secondarySmoothVelocity,
                    secondarySmoothTime);
            }
        }

        // Strobe and flicker are final, deliberately unsmoothed layers. Running
        // them through SmoothDamp would erase the faster pulses and dropouts.
        float strobedStrength = GetStrobeTarget(currentStrength);
        float finalStrength = GetFlickeredStrength(strobedStrength);
        float secondaryFinalStrength = secondaryCurrentStrength;
        if (emissionLayer == EmissionLayer.ControlBoth)
        {
            float secondaryStrobedStrength = GetSecondaryStrobeTarget(secondaryCurrentStrength);
            secondaryFinalStrength = GetSecondaryFlickeredStrength(secondaryStrobedStrength);
        }
        ApplyStrength(finalStrength, secondaryFinalStrength);
    }

    public void ListenToVolumeChange()
    {
        if (!initialized && !Initialize())
        {
            return;
        }

        if (audioAnalyzer == null)
        {
            return;
        }

        float fullRangeVolume = Mathf.Abs(audioAnalyzer.Output_Volume);
        UpdatePrimaryResponse(fullRangeVolume);
        if (emissionLayer == EmissionLayer.ControlBoth)
        {
            UpdateSecondaryResponse(fullRangeVolume);
        }
    }

    protected void UpdatePrimaryResponse(float fullRangeVolume)
    {
        float lowerLimit = Mathf.Min(minimumStrength, maximumStrength);
        float upperLimit = Mathf.Max(minimumStrength, maximumStrength);
        float selectedRangeVolume = Mathf.Max(0f, audioAnalyzer.GetFrequencyRangeOutput(frequencyRange));
        float detectedVolume = Mathf.Lerp(
            fullRangeVolume,
            selectedRangeVolume,
            rangeSaturation / 100f);

        // Flicker listens to the raw selected audio blend. It intentionally does
        // not inherit emission multiplier, smoothing, lag, offset, or inversion.
        latestNormalizedFlickerResponse = Mathf.Clamp01(detectedVolume * 64f);
        TryStartFlickerBurst(latestNormalizedFlickerResponse);

        float normalizedResponse = Mathf.Clamp01(detectedVolume * volumeMultiplier);
        normalizedResponse = UpdatePrimaryEnvelope(normalizedResponse);

        if (lagIntervalSeconds > 0f)
        {
            if (Time.time < nextSampleTime)
            {
                return;
            }

            nextSampleTime = Time.time + lagIntervalSeconds;
        }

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

    protected void UpdateSecondaryResponse(float fullRangeVolume)
    {
        float lowerLimit = Mathf.Min(secondaryMinimumStrength, secondaryMaximumStrength);
        float upperLimit = Mathf.Max(secondaryMinimumStrength, secondaryMaximumStrength);
        float selectedRangeVolume = Mathf.Max(
            0f,
            audioAnalyzer.GetFrequencyRangeOutput(secondaryFrequencyRange));
        float detectedVolume = Mathf.Lerp(
            fullRangeVolume,
            selectedRangeVolume,
            secondaryRangeSaturation / 100f);

        secondaryLatestNormalizedFlickerResponse = Mathf.Clamp01(detectedVolume * 64f);
        TryStartSecondaryFlickerBurst(secondaryLatestNormalizedFlickerResponse);

        float normalizedResponse = Mathf.Clamp01(detectedVolume * secondaryVolumeMultiplier);
        normalizedResponse = UpdateSecondaryEnvelope(normalizedResponse);

        if (secondaryLagIntervalSeconds > 0f)
        {
            if (Time.time < secondaryNextSampleTime)
            {
                return;
            }

            secondaryNextSampleTime = Time.time + secondaryLagIntervalSeconds;
        }

        float targetStrength = secondaryInvertResponse
            ? Mathf.Lerp(upperLimit, secondaryRestingStrength, normalizedResponse)
            : Mathf.Lerp(secondaryRestingStrength, upperLimit, normalizedResponse);

        if (secondaryOffsetSeconds <= 0f)
        {
            delayedSecondaryApplyTimes.Clear();
            delayedSecondaryStrengths.Clear();
            secondaryDesiredStrength = targetStrength;
        }
        else
        {
            delayedSecondaryApplyTimes.Enqueue(Time.time + secondaryOffsetSeconds);
            delayedSecondaryStrengths.Enqueue(targetStrength);
        }
    }

    public void ResetEmission()
    {
        if (!initialized && !Initialize())
        {
            return;
        }

        desiredStrength = restingStrength;
        secondaryDesiredStrength = secondaryRestingStrength;
        smoothVelocity = 0f;
        secondarySmoothVelocity = 0f;
        envelopedResponse = 0f;
        secondaryEnvelopedResponse = 0f;
        nextSampleTime = 0f;
        secondaryNextSampleTime = 0f;
        latestNormalizedFlickerResponse = 0f;
        secondaryLatestNormalizedFlickerResponse = 0f;
        flickerBurstEndTime = 0f;
        secondaryFlickerBurstEndTime = 0f;
        nextFlickerStepTime = 0f;
        secondaryNextFlickerStepTime = 0f;
        flickerMultiplier = 1f;
        secondaryFlickerMultiplier = 1f;
        lastFlickerEvaluationTime = Time.time;
        secondaryLastFlickerEvaluationTime = Time.time;
        delayedApplyTimes.Clear();
        delayedStrengths.Clear();
        delayedSecondaryApplyTimes.Clear();
        delayedSecondaryStrengths.Clear();

        bool applyImmediately = false;
        if (smoothness <= 0f)
        {
            currentStrength = restingStrength;
            applyImmediately = true;
        }

        if (emissionLayer == EmissionLayer.ControlBoth && secondarySmoothness <= 0f)
        {
            secondaryCurrentStrength = secondaryRestingStrength;
            applyImmediately = true;
        }

        if (applyImmediately)
        {
            ApplyStrength(currentStrength, secondaryCurrentStrength);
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
        emissionStrengthPropertyId = emissionLayer == EmissionLayer.Emission1
            ? emissionStrength1Id
            : emissionStrength0Id;

        bool requiresEmission0 = emissionLayer != EmissionLayer.Emission1;
        bool requiresEmission1 = emissionLayer != EmissionLayer.Emission0;
        if ((requiresEmission0 && !selectedMaterial.HasProperty(emissionStrength0Id))
            || (requiresEmission1 && !selectedMaterial.HasProperty(emissionStrength1Id)))
        {
            string propertyName = requiresEmission0 && requiresEmission1
                ? "_EmissionStrength and _EmissionStrength1"
                : requiresEmission0
                    ? "_EmissionStrength"
                    : "_EmissionStrength1";
            LogWarningOnce(
                $"Material '{selectedMaterial.name}' does not expose required Poiyomi property {propertyName}. " +
                "Make each controlled emission strength Animated before locking the material.");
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

        float secondaryLowerLimit = Mathf.Min(secondaryMinimumStrength, secondaryMaximumStrength);
        float secondaryUpperLimit = Mathf.Max(secondaryMinimumStrength, secondaryMaximumStrength);
        secondaryRestingStrength = emissionLayer == EmissionLayer.ControlBoth && secondaryUseMaterialStrengthAsMinimum
            ? Mathf.Clamp(selectedMaterial.GetFloat(emissionStrength1Id), secondaryLowerLimit, secondaryUpperLimit)
            : secondaryLowerLimit;
        currentStrength = restingStrength;
        secondaryCurrentStrength = secondaryRestingStrength;
        desiredStrength = restingStrength;
        secondaryDesiredStrength = secondaryRestingStrength;
        envelopedResponse = 0f;
        secondaryEnvelopedResponse = 0f;
        delayedApplyTimes.Clear();
        delayedStrengths.Clear();
        delayedSecondaryApplyTimes.Clear();
        delayedSecondaryStrengths.Clear();
        warningLogged = false;
        initialized = true;
        lastFlickerEvaluationTime = Time.time;
        secondaryLastFlickerEvaluationTime = Time.time;
        ApplyStrength(currentStrength, secondaryCurrentStrength);
        return true;
    }

    protected void TryStartFlickerBurst(float normalizedResponse)
    {
        float now = Time.time;
        float elapsed = Mathf.Clamp(now - lastFlickerEvaluationTime, 0f, 0.5f);
        lastFlickerEvaluationTime = now;

        if (!enableFlickering || now < flickerBurstEndTime)
        {
            return;
        }

        float sourceDrive = GetFlickerPeakDrive(normalizedResponse);
        if (sourceDrive <= 0f)
        {
            return;
        }

        float eventsPerSecond = Mathf.Lerp(0.035f, 0.7f, sourceDrive);
        float triggerChance = 1f - Mathf.Exp(-eventsPerSecond * Mathf.Max(elapsed, 0.001f));
        if (Random.value > triggerChance)
        {
            return;
        }

        float sourceDrivenDuration = Mathf.Lerp(0.75f, 1.25f, sourceDrive);
        float soundSensitivity = flickerSoundSensitivity / 100f;
        float durationMultiplier = Mathf.Lerp(1f, sourceDrivenDuration, soundSensitivity);
        flickerBurstEndTime = now + Random.Range(0.06f, 0.22f) * durationMultiplier;
        nextFlickerStepTime = now;
    }

    protected void TryStartSecondaryFlickerBurst(float normalizedResponse)
    {
        float now = Time.time;
        float elapsed = Mathf.Clamp(now - secondaryLastFlickerEvaluationTime, 0f, 0.5f);
        secondaryLastFlickerEvaluationTime = now;

        if (!secondaryEnableFlickering || now < secondaryFlickerBurstEndTime)
        {
            return;
        }

        float sourceDrive = GetSecondaryFlickerPeakDrive(normalizedResponse);
        if (sourceDrive <= 0f)
        {
            return;
        }

        float eventsPerSecond = Mathf.Lerp(0.035f, 0.7f, sourceDrive);
        float triggerChance = 1f - Mathf.Exp(-eventsPerSecond * Mathf.Max(elapsed, 0.001f));
        if (Random.value > triggerChance)
        {
            return;
        }

        float sourceDrivenDuration = Mathf.Lerp(0.75f, 1.25f, sourceDrive);
        float soundSensitivity = secondaryFlickerSoundSensitivity / 100f;
        float durationMultiplier = Mathf.Lerp(1f, sourceDrivenDuration, soundSensitivity);
        secondaryFlickerBurstEndTime = now + Random.Range(0.06f, 0.22f) * durationMultiplier;
        secondaryNextFlickerStepTime = now;
    }

    protected float GetStrobeTarget(float audioStrength)
    {
        float intervalSeconds = GetStrobeIntervalSeconds();
        if (intervalSeconds <= 0f)
        {
            return audioStrength;
        }

        // Match the light listener: Offset shifts the strobe phase as well as
        // delaying captured audio, allowing copies to be intentionally staggered.
        float cyclePosition = Mathf.Repeat(Time.time - offsetSeconds, intervalSeconds) / intervalSeconds;
        float strobePulseStrength;
        if (strobeFrequencyReference == StrobeFrequencyReference.None)
        {
            strobePulseStrength = 1f;
        }
        else
        {
            AudioVisualizeManager.FrequencyRange analyzerRange = AudioVisualizeManager.FrequencyRange.Low;
            switch (strobeFrequencyReference)
            {
                case StrobeFrequencyReference.Mid:
                    analyzerRange = AudioVisualizeManager.FrequencyRange.Mid;
                    break;
                case StrobeFrequencyReference.High:
                    analyzerRange = AudioVisualizeManager.FrequencyRange.High;
                    break;
            }

            float strobeRangeLevel = audioAnalyzer == null
                ? 0f
                : Mathf.Max(0f, audioAnalyzer.GetFrequencyRangeOutput(analyzerRange));
            // Keep strobe independent from the ordinary emission multiplier.
            strobePulseStrength = Mathf.Clamp01(strobeRangeLevel * 64f);
        }

        if (cyclePosition >= 0.5f)
        {
            float fullyStrobedStrength = Mathf.Lerp(audioStrength, 0f, strobePulseStrength);
            float wet = Mathf.Clamp01(strobeSaturation / 100f);
            return Mathf.Lerp(audioStrength, fullyStrobedStrength, wet);
        }

        return audioStrength;
    }

    protected float UpdatePrimaryEnvelope(float input)
    {
        float followSeconds = input > envelopedResponse ? attackSeconds : decaySeconds;
        if (followSeconds <= 0f)
        {
            envelopedResponse = input;
            return envelopedResponse;
        }

        float blend = 1f - Mathf.Exp(-Time.deltaTime / followSeconds);
        envelopedResponse = Mathf.Lerp(envelopedResponse, input, blend);
        return envelopedResponse;
    }

    protected float UpdateSecondaryEnvelope(float input)
    {
        float followSeconds = input > secondaryEnvelopedResponse
            ? secondaryAttackSeconds
            : secondaryDecaySeconds;
        if (followSeconds <= 0f)
        {
            secondaryEnvelopedResponse = input;
            return secondaryEnvelopedResponse;
        }

        float blend = 1f - Mathf.Exp(-Time.deltaTime / followSeconds);
        secondaryEnvelopedResponse = Mathf.Lerp(secondaryEnvelopedResponse, input, blend);
        return secondaryEnvelopedResponse;
    }

    protected float GetSecondaryStrobeTarget(float audioStrength)
    {
        float intervalSeconds = GetSecondaryStrobeIntervalSeconds();
        if (intervalSeconds <= 0f)
        {
            return audioStrength;
        }

        float cyclePosition = Mathf.Repeat(
            Time.time - secondaryOffsetSeconds,
            intervalSeconds) / intervalSeconds;
        float strobePulseStrength;
        if (secondaryStrobeFrequencyReference == StrobeFrequencyReference.None)
        {
            strobePulseStrength = 1f;
        }
        else
        {
            AudioVisualizeManager.FrequencyRange analyzerRange = AudioVisualizeManager.FrequencyRange.Low;
            switch (secondaryStrobeFrequencyReference)
            {
                case StrobeFrequencyReference.Mid:
                    analyzerRange = AudioVisualizeManager.FrequencyRange.Mid;
                    break;
                case StrobeFrequencyReference.High:
                    analyzerRange = AudioVisualizeManager.FrequencyRange.High;
                    break;
            }

            float strobeRangeLevel = audioAnalyzer == null
                ? 0f
                : Mathf.Max(0f, audioAnalyzer.GetFrequencyRangeOutput(analyzerRange));
            strobePulseStrength = Mathf.Clamp01(strobeRangeLevel * 64f);
        }

        if (cyclePosition >= 0.5f)
        {
            float fullyStrobedStrength = Mathf.Lerp(audioStrength, 0f, strobePulseStrength);
            float wet = Mathf.Clamp01(secondaryStrobeSaturation / 100f);
            return Mathf.Lerp(audioStrength, fullyStrobedStrength, wet);
        }

        return audioStrength;
    }

    protected float GetFlickeredStrength(float baseStrength)
    {
        float now = Time.time;
        if (!enableFlickering || now >= flickerBurstEndTime)
        {
            flickerMultiplier = 1f;
            return baseStrength;
        }

        if (now >= nextFlickerStepTime)
        {
            float sourceDrive = GetFlickerPeakDrive(latestNormalizedFlickerResponse);
            float soundSensitivity = flickerSoundSensitivity / 100f;
            float effectiveDrive = Mathf.Lerp(0.5f, sourceDrive, soundSensitivity);

            bool brieflyReconnected = Random.value < Mathf.Lerp(0.2f, 0.45f, effectiveDrive);
            if (brieflyReconnected)
            {
                flickerMultiplier = 1f;
            }
            else
            {
                float sourceDrivenDrop = Mathf.Lerp(0.3f, 1f, sourceDrive);
                float maximumDrop = Mathf.Lerp(0.7f, sourceDrivenDrop, soundSensitivity);
                float intensityAmount = flickerIntensity / 100f;
                float actualDrop = maximumDrop * Random.Range(0.35f, 1f) * intensityAmount;
                flickerMultiplier = 1f - actualDrop;
            }

            nextFlickerStepTime = now + Random.Range(0.015f, 0.06f);
        }

        float flickeredStrength = Mathf.Max(0f, baseStrength * flickerMultiplier);
        float wet = Mathf.Clamp01(flickerSaturation / 100f);
        return Mathf.Lerp(baseStrength, flickeredStrength, wet);
    }

    protected float GetSecondaryFlickeredStrength(float baseStrength)
    {
        float now = Time.time;
        if (!secondaryEnableFlickering || now >= secondaryFlickerBurstEndTime)
        {
            secondaryFlickerMultiplier = 1f;
            return baseStrength;
        }

        if (now >= secondaryNextFlickerStepTime)
        {
            float sourceDrive = GetSecondaryFlickerPeakDrive(secondaryLatestNormalizedFlickerResponse);
            float soundSensitivity = secondaryFlickerSoundSensitivity / 100f;
            float effectiveDrive = Mathf.Lerp(0.5f, sourceDrive, soundSensitivity);

            bool brieflyReconnected = Random.value < Mathf.Lerp(0.2f, 0.45f, effectiveDrive);
            if (brieflyReconnected)
            {
                secondaryFlickerMultiplier = 1f;
            }
            else
            {
                float sourceDrivenDrop = Mathf.Lerp(0.3f, 1f, sourceDrive);
                float maximumDrop = Mathf.Lerp(0.7f, sourceDrivenDrop, soundSensitivity);
                float intensityAmount = secondaryFlickerIntensity / 100f;
                float actualDrop = maximumDrop * Random.Range(0.35f, 1f) * intensityAmount;
                secondaryFlickerMultiplier = 1f - actualDrop;
            }

            secondaryNextFlickerStepTime = now + Random.Range(0.015f, 0.06f);
        }

        float flickeredStrength = Mathf.Max(0f, baseStrength * secondaryFlickerMultiplier);
        float wet = Mathf.Clamp01(secondaryFlickerSaturation / 100f);
        return Mathf.Lerp(baseStrength, flickeredStrength, wet);
    }

    protected float GetFlickerPeakDrive(float normalizedResponse)
    {
        float sensitivity = flickerSoundSensitivity / 100f;
        float lowerPeakThreshold = Mathf.Lerp(0.995f, 0.08f, sensitivity);
        float fullResponseThreshold = Mathf.Lerp(1f, 0.85f, sensitivity);
        return Mathf.SmoothStep(
            0f,
            1f,
            Mathf.InverseLerp(lowerPeakThreshold, fullResponseThreshold, normalizedResponse));
    }

    protected float GetSecondaryFlickerPeakDrive(float normalizedResponse)
    {
        float sensitivity = secondaryFlickerSoundSensitivity / 100f;
        float lowerPeakThreshold = Mathf.Lerp(0.995f, 0.08f, sensitivity);
        float fullResponseThreshold = Mathf.Lerp(1f, 0.85f, sensitivity);
        return Mathf.SmoothStep(
            0f,
            1f,
            Mathf.InverseLerp(lowerPeakThreshold, fullResponseThreshold, normalizedResponse));
    }

    protected float GetStrobeIntervalSeconds()
    {
        if (!enableStrobe)
        {
            return 0f;
        }

        switch (Mathf.Clamp(strobeRate, 0, 5))
        {
            case 1:
                return 1f / 16f;
            case 2:
                return 1f / 8f;
            case 3:
                return 1f / 4f;
            case 4:
                return 1f / 2f;
            case 5:
                return 1f;
            default:
                return 0f;
        }
    }

    protected float GetSecondaryStrobeIntervalSeconds()
    {
        if (!secondaryEnableStrobe)
        {
            return 0f;
        }

        switch (Mathf.Clamp(secondaryStrobeRate, 0, 5))
        {
            case 1:
                return 1f / 16f;
            case 2:
                return 1f / 8f;
            case 3:
                return 1f / 4f;
            case 4:
                return 1f / 2f;
            case 5:
                return 1f;
            default:
                return 0f;
        }
    }

    protected void ApplyStrength(float strength, float secondaryStrength)
    {
        if (!initialized || targetRenderer == null)
        {
            return;
        }

        targetRenderer.GetPropertyBlock(propertyBlock, materialSlot);
        if (emissionLayer == EmissionLayer.ControlBoth)
        {
            propertyBlock.SetFloat(emissionStrength0Id, strength);
            propertyBlock.SetFloat(emissionStrength1Id, secondaryStrength);
        }
        else
        {
            propertyBlock.SetFloat(emissionStrengthPropertyId, strength);
        }
        targetRenderer.SetPropertyBlock(propertyBlock, materialSlot);
    }

    protected virtual void OnValidate()
    {
        materialSlot = Mathf.Max(0, materialSlot);
        maximumStrength = Mathf.Max(maximumStrength, minimumStrength);
        secondaryMaximumStrength = Mathf.Max(secondaryMaximumStrength, secondaryMinimumStrength);
        attackSeconds = Mathf.Max(0f, attackSeconds);
        decaySeconds = Mathf.Max(0f, decaySeconds);
        secondaryAttackSeconds = Mathf.Max(0f, secondaryAttackSeconds);
        secondaryDecaySeconds = Mathf.Max(0f, secondaryDecaySeconds);
        strobeRate = Mathf.Clamp(strobeRate, 1, 5);
        secondaryStrobeRate = Mathf.Clamp(secondaryStrobeRate, 1, 5);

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
