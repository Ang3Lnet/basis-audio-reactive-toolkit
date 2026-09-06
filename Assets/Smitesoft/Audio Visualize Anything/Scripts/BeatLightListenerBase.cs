using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// Drives the Light on this GameObject from AudioVisualizeManager's current output.
/// Keeping the target local prevents copied listeners from controlling the same Light.
/// </summary>
[RequireComponent(typeof(Light))]
[Cilboxable]
public abstract class BeatLightListenerBase : MonoBehaviour
{
    public enum StrobeFrequencyReference
    {
        // Keep the original serialized numeric values for Low/Mid/High so
        // existing listeners retain their authored selection after this update.
        Low = 0,
        Mid = 1,
        High = 2,
        None = 3
    }

    [SerializeField, HideInInspector] protected AudioVisualizeManager audioAnalyzer;
    // Kept serialized for backward compatibility with the original component, but
    // always reassigned locally so copied listeners cannot retain another Light.
    [SerializeField, HideInInspector] protected Light targetLight;

    [Header("Brightness")]
    [SerializeField, Min(0f)] protected float minimumIntensity = 0.5f;
    [SerializeField, Min(0f)] protected float maximumIntensity = 8f;
    [Tooltip("Multiplies the detected audio level before it is mapped between Minimum and Maximum Intensity.")]
    [FormerlySerializedAs("responseStrength")]
    [SerializeField, Range(0f, 100f)] protected float volumeMultiplier = 1f;
    [Tooltip("0 uses the normal full-range level. 100 uses only the selected frequency range. Values between blend both signals.")]
    [InspectorName("Range Saturation (%)")]
    [FormerlySerializedAs("bassSaturation")]
    [SerializeField, Range(0f, 100f)] protected float rangeSaturation;
    [Tooltip("Low, Mid, or High analyzer range used by Range Saturation.")]
    [InspectorName("Range Frequency Reference")]
    [FormerlySerializedAs("frequencyRange")]
    [SerializeField] protected AudioVisualizeManager.FrequencyRange rangeFrequencyReference = AudioVisualizeManager.FrequencyRange.Low;
    [Header("Response Envelope")]
    [Tooltip("How many seconds the regular light response takes to rise toward louder audio. 0 reacts immediately. Does not affect flicker or strobe.")]
    [InspectorName("Attack (Seconds)")]
    [SerializeField, Range(0f, 2f)] protected float attackSeconds;
    [Tooltip("How many seconds the regular light response takes to fall after the audio gets quieter. 0 reacts immediately. Does not affect flicker or strobe.")]
    [InspectorName("Decay (Seconds)")]
    [SerializeField, Range(0f, 5f)] protected float decaySeconds;
    [Header("Flicker")]
    [Tooltip("Enables occasional irregular connection dropouts on this light.")]
    [SerializeField] protected bool enableFlickering;
    [Tooltip("Sets the peak threshold that can trigger a flicker. 0 requires virtually maximum-level peaks; 100 retains the broad, highly responsive range. Uses the same Overall/Range Saturation mix above.")]
    [InspectorName("Flicker Peak Sensitivity (%)")]
    [FormerlySerializedAs("flickering")]
    [SerializeField, Range(0f, 100f)] protected float flickerSoundSensitivity;
    [Tooltip("Controls how deeply a triggered flicker drops the light. 0 keeps full brightness; 100 allows complete connection dropouts.")]
    [InspectorName("Flicker Intensity (%)")]
    [SerializeField, Range(0f, 100f)] protected float flickerIntensity = 100f;
    [Tooltip("Blends the clean light response with the full flicker result. 0 is completely dry; 100 applies the full flicker effect.")]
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
    [Tooltip("Blends the clean light response with the full strobe result. 0 is completely dry; 100 applies the full strobe effect.")]
    [InspectorName("Strobe Saturation (%)")]
    [SerializeField, Range(0f, 100f)] protected float strobeSaturation = 100f;
    [SerializeField, HideInInspector] protected bool strobeToggleInitialized;
    [Tooltip("0 follows the audio immediately. 1 produces the slowest, smoothest response.")]
    [SerializeField, Range(0f, 1f)] protected float smoothness = 0.35f;
    [Tooltip("0 updates continuously. Higher values hold each sampled brightness for this many seconds, producing a choppy or strobe-like response.")]
    [InspectorName("Lag / Step Interval (Seconds)")]
    [SerializeField, Range(0f, 5f)] protected float lagIntervalSeconds;
    [Tooltip("Delays each captured audio reaction by this many seconds. 0 reacts immediately.")]
    [SerializeField, Range(0f, 5f)] protected float offsetSeconds;
    [Tooltip("When enabled, louder audio dims the light instead of brightening it.")]
    [SerializeField] protected bool invertResponse;
    [SerializeField] protected bool useStartingIntensityAsMinimum = true;

    protected float restingIntensity;
    protected float currentIntensity;
    protected float desiredIntensity;
    protected float responseIntensity;
    protected float smoothVelocity;
    protected float envelopedResponse;
    protected float nextSampleTime;
    protected float latestNormalizedResponse;
    protected float flickerBurstEndTime;
    protected float nextFlickerStepTime;
    protected float flickerMultiplier = 1f;
    protected float lastFlickerEvaluationTime;
    protected int lastProcessedRevision = -1;
    // CILBox cannot currently construct a generic Queue whose element is a
    // user-defined struct, so time and value travel in matching float queues.
    protected readonly Queue<float> delayedApplyTimes = new Queue<float>();
    protected readonly Queue<float> delayedIntensities = new Queue<float>();

    protected virtual void Reset()
    {
        BindToLocalLight();
    }

    protected virtual void Awake()
    {
        BindToLocalLight();

        if (targetLight == null)
        {
            enabled = false;
            return;
        }

        float lowerLimit = Mathf.Min(minimumIntensity, maximumIntensity);
        float upperLimit = Mathf.Max(minimumIntensity, maximumIntensity);
        restingIntensity = useStartingIntensityAsMinimum
            ? Mathf.Clamp(targetLight.intensity, lowerLimit, upperLimit)
            : lowerLimit;
        currentIntensity = restingIntensity;
        desiredIntensity = restingIntensity;
        responseIntensity = restingIntensity;
        envelopedResponse = 0f;
        targetLight.intensity = currentIntensity;
        lastFlickerEvaluationTime = Time.time;
    }

    protected virtual void Update()
    {
        if (targetLight == null)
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
            responseIntensity = delayedIntensities.Dequeue();
        }

        desiredIntensity = responseIntensity;

        if (smoothness <= 0f)
        {
            currentIntensity = desiredIntensity;
        }
        else
        {
            float smoothTime = Mathf.Lerp(0.01f, 0.75f, smoothness);
            currentIntensity = Mathf.SmoothDamp(
                currentIntensity,
                desiredIntensity,
                ref smoothVelocity,
                smoothTime);
        }

        // Strobe and flicker are final, deliberately unsmoothed layers. Running
        // the strobe target through SmoothDamp made the faster rates disappear.
        float strobedIntensity = GetStrobeTarget(currentIntensity);
        targetLight.intensity = GetFlickeredIntensity(strobedIntensity);
    }

    public void ListenToVolumeChange()
    {
        if (targetLight == null || !targetLight.isActiveAndEnabled)
        {
            return;
        }

        if (audioAnalyzer == null)
        {
            return;
        }

        // Audio amplitude is a magnitude. Some analyzer algorithms keep the
        // waveform sign, so negative samples must not turn into silence here.
        float fullRangeVolume = Mathf.Abs(audioAnalyzer.Output_Volume);
        float selectedRangeVolume = Mathf.Max(0f, audioAnalyzer.GetFrequencyRangeOutput(rangeFrequencyReference));
        float detectedVolume = Mathf.Lerp(
            fullRangeVolume,
            selectedRangeVolume,
            rangeSaturation / 100f);

        // Flicker listens to the raw selected audio blend. It intentionally does
        // not inherit brightness multiplier, smoothing, lag, offset, or inversion.
        // The live HLS analyzer's useful per-band range is normally around
        // hundredths, not a full 0..1. Calibrate only the peak detector here;
        // this remains independent of the user-facing Volume Multiplier.
        latestNormalizedResponse = Mathf.Clamp01(detectedVolume * 64f);
        TryStartFlickerBurst(latestNormalizedResponse);

        float normalizedResponse = Mathf.Clamp01(detectedVolume * volumeMultiplier);
        normalizedResponse = UpdateResponseEnvelope(normalizedResponse);

        if (lagIntervalSeconds > 0f)
        {
            if (Time.time < nextSampleTime)
            {
                return;
            }

            nextSampleTime = Time.time + lagIntervalSeconds;
        }

        float lowerLimit = Mathf.Min(minimumIntensity, maximumIntensity);
        float upperLimit = Mathf.Max(minimumIntensity, maximumIntensity);
        restingIntensity = useStartingIntensityAsMinimum
            ? Mathf.Clamp(restingIntensity, lowerLimit, upperLimit)
            : lowerLimit;

        float targetIntensity = invertResponse
            ? Mathf.Lerp(upperLimit, restingIntensity, normalizedResponse)
            : Mathf.Lerp(restingIntensity, upperLimit, normalizedResponse);

        if (offsetSeconds <= 0f)
        {
            delayedApplyTimes.Clear();
            delayedIntensities.Clear();
            responseIntensity = targetIntensity;
        }
        else
        {
            delayedApplyTimes.Enqueue(Time.time + offsetSeconds);
            delayedIntensities.Enqueue(targetIntensity);
        }
    }

    public void ResetBrightness()
    {
        if (targetLight == null)
        {
            return;
        }

        desiredIntensity = restingIntensity;
        responseIntensity = restingIntensity;
        smoothVelocity = 0f;
        envelopedResponse = 0f;
        nextSampleTime = 0f;
        latestNormalizedResponse = 0f;
        flickerBurstEndTime = 0f;
        nextFlickerStepTime = 0f;
        flickerMultiplier = 1f;
        lastFlickerEvaluationTime = Time.time;
        delayedApplyTimes.Clear();
        delayedIntensities.Clear();

        if (smoothness <= 0f)
        {
            currentIntensity = restingIntensity;
            targetLight.intensity = currentIntensity;
        }
    }

    protected virtual void OnValidate()
    {
        if (!strobeToggleInitialized)
        {
            // Migrate the old combined Off/rate value without changing existing
            // authored behavior. The separate checkbox remembers the chosen rate.
            enableStrobe = strobeRate > 0;
            strobeRate = Mathf.Clamp(strobeRate, 1, 5);
            strobeToggleInitialized = true;
        }

        maximumIntensity = Mathf.Max(maximumIntensity, minimumIntensity);
        attackSeconds = Mathf.Max(0f, attackSeconds);
        decaySeconds = Mathf.Max(0f, decaySeconds);
        BindToLocalLight();
    }

    protected float UpdateResponseEnvelope(float input)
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

    protected void BindToLocalLight()
    {
        Light localLight = GetComponent<Light>();
        if (targetLight != localLight)
        {
            targetLight = localLight;
        }
    }

    protected float GetStrobeTarget(float audioIntensity)
    {
        float intervalSeconds = GetStrobeIntervalSeconds();
        if (intervalSeconds <= 0f)
        {
            return audioIntensity;
        }

        // Offset shifts the light's strobe phase as well as delaying its captured
        // audio response, allowing otherwise identical listeners to be staggered.
        float cyclePosition = Mathf.Repeat(Time.time - offsetSeconds, intervalSeconds) / intervalSeconds;
        float strobePulseStrength;
        if (strobeFrequencyReference == StrobeFrequencyReference.None)
        {
            // A pure clocked strobe: the rate slider is the only driver.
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
            // Keep strobe independent from the main brightness multiplier. This
            // makes it a layer that still works when ordinary beat response is off.
            strobePulseStrength = Mathf.Clamp01(strobeRangeLevel * 64f);
        }

        if (cyclePosition >= 0.5f)
        {
            float fullyStrobedIntensity = Mathf.Lerp(audioIntensity, 0f, strobePulseStrength);
            float wet = Mathf.Clamp01(strobeSaturation / 100f);
            return Mathf.Lerp(audioIntensity, fullyStrobedIntensity, wet);
        }

        return audioIntensity;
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

        // Sensitivity is a real peak gate. At 0, only a nearly full-scale peak
        // can pass. At 100, the response matches the original broad useful range.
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
        float burstDuration = Random.Range(0.06f, 0.22f) * durationMultiplier;
        flickerBurstEndTime = now + burstDuration;
        nextFlickerStepTime = now;
    }

    protected float GetFlickeredIntensity(float baseIntensity)
    {
        float now = Time.time;
        if (!enableFlickering || now >= flickerBurstEndTime)
        {
            flickerMultiplier = 1f;
            return baseIntensity;
        }

        if (now >= nextFlickerStepTime)
        {
            float sourceDrive = GetFlickerPeakDrive(latestNormalizedResponse);
            float soundSensitivity = flickerSoundSensitivity / 100f;
            float effectiveDrive = Mathf.Lerp(0.5f, sourceDrive, soundSensitivity);

            // A loose wire rapidly alternates between making contact and losing
            // it. Random timing keeps the disturbance organic, while its depth
            // becomes increasingly tied to the music as sensitivity is raised.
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

        float flickeredIntensity = Mathf.Max(0f, baseIntensity * flickerMultiplier);
        float wet = Mathf.Clamp01(flickerSaturation / 100f);
        return Mathf.Lerp(baseIntensity, flickeredIntensity, wet);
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
}
