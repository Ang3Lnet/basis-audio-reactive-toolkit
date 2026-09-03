using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// Scales this GameObject on all axes like BeatListenerA, with an adjustable
/// blend between the normal volume level and a selected frequency range.
/// </summary>
[AddComponentMenu("Audio Visualize Anything/Listeners/Scale (Per Object - Unlimited)")]
[Cilboxable]
public class BeatScaleListenerBass : MonoBehaviour
{
    [SerializeField, HideInInspector] protected AudioVisualizeManager audioAnalyzer;
    [Tooltip("Multiplies the blended full-range/frequency-range level before it changes this object's scale.")]
    [SerializeField, Range(0f, 100f)] protected float volumeMultiplier = 1f;

    [Tooltip("Frequency range used at the saturated end of the blend.")]
    [SerializeField] protected AudioVisualizeManager.FrequencyRange frequencyRange = AudioVisualizeManager.FrequencyRange.Low;
    [Tooltip("0 uses the normal full-range level. 100 uses only the selected frequency range. Values between blend both signals.")]
    [InspectorName("Range Saturation (%)")]
    [FormerlySerializedAs("bassSaturation")]
    [SerializeField, Range(0f, 100f)] protected float rangeSaturation;
    [Tooltip("Delays each captured audio reaction by this many seconds. 0 reacts immediately.")]
    [SerializeField, Range(0f, 5f)] protected float offsetSeconds;

    protected Transform targetTransform;
    protected Vector3 startingScale;
    protected int lastProcessedRevision = -1;
    protected readonly Queue<float> delayedApplyTimes = new Queue<float>();
    protected readonly Queue<float> delayedScales = new Queue<float>();

    protected virtual void Awake()
    {
        targetTransform = transform;
        startingScale = targetTransform.localScale;
    }

    protected virtual void Update()
    {
        if (audioAnalyzer != null && lastProcessedRevision != audioAnalyzer.Output_Revision)
        {
            lastProcessedRevision = audioAnalyzer.Output_Revision;
            ListenToVolumeChange();
        }

        while (delayedApplyTimes.Count > 0 && delayedApplyTimes.Peek() <= Time.time)
        {
            delayedApplyTimes.Dequeue();
            ApplyScale(delayedScales.Dequeue());
        }
    }

    public void ListenToVolumeChange()
    {
        if (!isActiveAndEnabled)
        {
            return;
        }

        if (audioAnalyzer == null)
        {
            return;
        }

        float fullRangeVolume = Mathf.Max(0f, audioAnalyzer.Output_Volume);
        float selectedRangeVolume = Mathf.Max(0f, audioAnalyzer.GetFrequencyRangeOutput(frequencyRange));
        float detectedVolume = Mathf.Lerp(
            fullRangeVolume,
            selectedRangeVolume,
            rangeSaturation / 100f) * volumeMultiplier;

        float scaleMultiplier = detectedVolume + 1f;
        if (offsetSeconds <= 0f)
        {
            delayedApplyTimes.Clear();
            delayedScales.Clear();
            ApplyScale(scaleMultiplier);
        }
        else
        {
            delayedApplyTimes.Enqueue(Time.time + offsetSeconds);
            delayedScales.Enqueue(scaleMultiplier);
        }
    }

    public void ResetScale()
    {
        delayedApplyTimes.Clear();
        delayedScales.Clear();

        if (targetTransform != null)
        {
            targetTransform.localScale = startingScale;
        }
    }

    protected void ApplyScale(float multiplier)
    {
        if (targetTransform != null)
        {
            targetTransform.localScale = startingScale * multiplier;
        }
    }
}
