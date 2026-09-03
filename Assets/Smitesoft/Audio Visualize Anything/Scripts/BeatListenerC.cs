using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[AddComponentMenu("Audio Visualize Anything/Legacy Simple Listeners/Transform Scale XZ Only (Beat Listener C)")]
[Cilboxable]
public class BeatListenerC : MonoBehaviour
{
    [SerializeField, HideInInspector] private AudioVisualizeManager audioAnalyzer;
    private Transform targetTransform;
    private Vector3 startTransform;
    private int lastProcessedRevision = -1;

    private void Awake() //I guess I should put most my refrence grabbing on awake not start
    {
        targetTransform = transform;
        startTransform = new Vector3(targetTransform.localScale.x, targetTransform.localScale.y, targetTransform.localScale.z);
    }

    private void Update()
    {
        if (audioAnalyzer != null && lastProcessedRevision != audioAnalyzer.Output_Revision)
        {
            lastProcessedRevision = audioAnalyzer.Output_Revision;
            ListenToVolumeChange();
        }
    }

    public void ListenToVolumeChange()
    {
        if (!isActiveAndEnabled || audioAnalyzer == null)
            return;

        float volume = audioAnalyzer.Output_Volume;
        targetTransform.localScale = new Vector3(
            startTransform.x * (volume + 1),
            startTransform.y ,
            startTransform.z * (volume + 1));
    }
}
