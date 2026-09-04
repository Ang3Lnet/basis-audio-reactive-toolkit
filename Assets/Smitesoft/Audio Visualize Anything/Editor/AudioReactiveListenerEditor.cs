using UnityEditor;
using UnityEngine;

/// <summary>
/// Keeps the listener authoring workflow understandable while the runtime remains
/// portable through Basis CILBox. The manager reference is still assigned by the
/// scene-save binder, but it is no longer invisible to the person authoring the scene.
/// </summary>
public abstract class AudioReactiveListenerEditorBase : Editor
{
    private bool showSharedAnalyzerSettings = true;

    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        EditorGUILayout.HelpBox(
            "Per-object listener: every copy keeps its own reaction settings and controls only its assigned object. Duplicate it as many times as you need.",
            MessageType.Info);
        DrawSupplierPanel();
        EditorGUILayout.Space(4f);

        DrawListenerProperties();

        serializedObject.ApplyModifiedProperties();
    }

    protected virtual void DrawListenerProperties()
    {
        DrawPropertiesExcluding(serializedObject, "m_Script", "audioAnalyzer", "targetLight");
    }

    private void DrawSupplierPanel()
    {
        SerializedProperty analyzerProperty = serializedObject.FindProperty("audioAnalyzer");
        if (analyzerProperty == null)
        {
            return;
        }

        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("Audio Supplier", EditorStyles.boldLabel);

        using (new EditorGUI.DisabledScope(true))
        {
            EditorGUILayout.PropertyField(analyzerProperty, new GUIContent(
                "Manager",
                "The Audio Visualize Manager supplying volume and Low/Mid/High data. It is assigned automatically when the scene is saved."));
        }

        AudioVisualizeManager manager = analyzerProperty.objectReferenceValue as AudioVisualizeManager;
        if (manager == null)
        {
            EditorGUILayout.HelpBox(
                "No supplier is bound yet. Save the scene, or use Tools > Audio Visualize Anything > Bind CILBox Analyzer References.",
                MessageType.Warning);
            EditorGUILayout.EndVertical();
            return;
        }

        SerializedObject managerObject = new SerializedObject(manager);
        managerObject.Update();

        SerializedProperty audioSource = managerObject.FindProperty("audioSource");
        SerializedProperty analyzeLiveOutput = managerObject.FindProperty("analyzeLiveOutput");
        SerializedProperty analyzeFrequencySpectrum = managerObject.FindProperty("analyzeFrequencySpectrum");
        SerializedProperty lowUpperFrequency = managerObject.FindProperty("lowUpperFrequency");
        SerializedProperty midUpperFrequency = managerObject.FindProperty("midUpperFrequency");
        SerializedProperty frequencySpectrumGain = managerObject.FindProperty("frequencySpectrumGain");

        if (audioSource != null)
        {
            EditorGUILayout.PropertyField(audioSource, new GUIContent(
                "Audio Channel",
                "The AudioSource sampled by the shared Manager. For Basis HLS, this should be one of the actual speaker outputs."));
        }

        showSharedAnalyzerSettings = EditorGUILayout.Foldout(
            showSharedAnalyzerSettings,
            "Shared Manager Frequency Settings",
            true);

        if (showSharedAnalyzerSettings)
        {
            EditorGUI.indentLevel++;
            if (analyzeLiveOutput != null)
            {
                EditorGUILayout.PropertyField(analyzeLiveOutput);
            }

            if (analyzeFrequencySpectrum != null)
            {
                EditorGUILayout.PropertyField(analyzeFrequencySpectrum);
            }

            if (analyzeFrequencySpectrum == null || analyzeFrequencySpectrum.boolValue)
            {
                if (lowUpperFrequency != null)
                {
                    EditorGUILayout.PropertyField(lowUpperFrequency);
                }

                if (midUpperFrequency != null)
                {
                    EditorGUILayout.PropertyField(midUpperFrequency);
                }

                if (frequencySpectrumGain != null)
                {
                    EditorGUILayout.PropertyField(frequencySpectrumGain);
                }
            }
            EditorGUI.indentLevel--;

            EditorGUILayout.HelpBox(
                "These Manager values are shared by every listener connected to this supplier.",
                MessageType.Info);
        }

        if (GUILayout.Button("Select Supplier Manager"))
        {
            Selection.activeObject = manager.gameObject;
            EditorGUIUtility.PingObject(manager.gameObject);
        }

        if (managerObject.ApplyModifiedProperties())
        {
            EditorUtility.SetDirty(manager);
        }

        EditorGUILayout.EndVertical();
    }
}

[CustomEditor(typeof(BeatLightListenerBase), true)]
[CanEditMultipleObjects]
public sealed class BeatLightListenerEditor : AudioReactiveListenerEditorBase
{
    protected override void DrawListenerProperties()
    {
        DrawPropertiesExcluding(
            serializedObject,
            "m_Script",
            "audioAnalyzer",
            "targetLight",
            "enableFlickering",
            "flickerSoundSensitivity",
            "flickerIntensity",
            "enableStrobe",
            "strobeRate",
            "strobeFrequencyReference",
            "strobeToggleInitialized");

        SerializedProperty enableFlickering = serializedObject.FindProperty("enableFlickering");
        SerializedProperty flickerSoundSensitivity = serializedObject.FindProperty("flickerSoundSensitivity");
        SerializedProperty flickerIntensity = serializedObject.FindProperty("flickerIntensity");

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Flicker", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(enableFlickering);
        if (enableFlickering != null && enableFlickering.boolValue)
        {
            EditorGUI.indentLevel++;
            if (flickerSoundSensitivity != null)
            {
                EditorGUILayout.PropertyField(flickerSoundSensitivity);
            }

            if (flickerIntensity != null)
            {
                EditorGUILayout.PropertyField(flickerIntensity);
            }
            EditorGUI.indentLevel--;
        }

        SerializedProperty enableStrobe = serializedObject.FindProperty("enableStrobe");
        SerializedProperty strobeRate = serializedObject.FindProperty("strobeRate");
        SerializedProperty strobeFrequencyReference = serializedObject.FindProperty("strobeFrequencyReference");

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Strobe", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(enableStrobe);
        if (enableStrobe != null && enableStrobe.boolValue)
        {
            EditorGUI.indentLevel++;
            if (strobeRate != null)
            {
                EditorGUILayout.PropertyField(strobeRate);
            }

            if (strobeFrequencyReference != null)
            {
                EditorGUILayout.PropertyField(strobeFrequencyReference);
            }
            EditorGUI.indentLevel--;
        }
    }
}

[CustomEditor(typeof(BeatScaleListenerBass), true)]
[CanEditMultipleObjects]
public sealed class BeatScaleRangeListenerEditor : AudioReactiveListenerEditorBase
{
}

[CustomEditor(typeof(BeatPoiyomiEmissionListener), true)]
[CanEditMultipleObjects]
public sealed class BeatPoiyomiEmissionListenerEditor : AudioReactiveListenerEditorBase
{
    private void OnEnable()
    {
        PrepareTargetMaterials(false);
    }

    public override void OnInspectorGUI()
    {
        base.OnInspectorGUI();

        // Also catches a Renderer or Material Slot reassignment made after the
        // component was first added. Prepare is idempotent after both tags exist.
        PrepareTargetMaterials(false);
    }

    private void PrepareTargetMaterials(bool logResult)
    {
        if (Application.isPlaying)
        {
            return;
        }

        foreach (UnityEngine.Object candidate in targets)
        {
            if (candidate is BeatPoiyomiEmissionListener listener)
            {
                PoiyomiEmissionListenerMaterialSetup.Prepare(listener, logResult);
            }
        }
    }

    protected override void DrawListenerProperties()
    {
        DrawPropertiesExcluding(
            serializedObject,
            "m_Script",
            "audioAnalyzer",
            "enableFlickering",
            "flickerSoundSensitivity",
            "flickerIntensity");

        SerializedProperty enableFlickering = serializedObject.FindProperty("enableFlickering");
        SerializedProperty flickerSoundSensitivity = serializedObject.FindProperty("flickerSoundSensitivity");
        SerializedProperty flickerIntensity = serializedObject.FindProperty("flickerIntensity");

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Flicker", EditorStyles.boldLabel);
        if (enableFlickering != null)
        {
            EditorGUILayout.PropertyField(enableFlickering);
        }

        if (enableFlickering != null && enableFlickering.boolValue)
        {
            EditorGUI.indentLevel++;
            if (flickerSoundSensitivity != null)
            {
                EditorGUILayout.PropertyField(flickerSoundSensitivity);
            }

            if (flickerIntensity != null)
            {
                EditorGUILayout.PropertyField(flickerIntensity);
            }
            EditorGUI.indentLevel--;
        }
    }
}
