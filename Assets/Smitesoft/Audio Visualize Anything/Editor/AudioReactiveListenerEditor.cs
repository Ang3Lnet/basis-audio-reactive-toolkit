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
    private readonly AudioReactiveLightSettingsCopy.Panel lightSettingsCopy = new AudioReactiveLightSettingsCopy.Panel();

    public override void OnInspectorGUI()
    {
        base.OnInspectorGUI();
        lightSettingsCopy.Draw(targets, false);
    }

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
            "flickerSaturation",
            "enableStrobe",
            "strobeRate",
            "strobeFrequencyReference",
            "strobeSaturation",
            "strobeToggleInitialized");

        SerializedProperty enableFlickering = serializedObject.FindProperty("enableFlickering");
        SerializedProperty flickerSoundSensitivity = serializedObject.FindProperty("flickerSoundSensitivity");
        SerializedProperty flickerIntensity = serializedObject.FindProperty("flickerIntensity");
        SerializedProperty flickerSaturation = serializedObject.FindProperty("flickerSaturation");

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

            if (flickerSaturation != null)
            {
                EditorGUILayout.PropertyField(flickerSaturation);
            }
            EditorGUI.indentLevel--;
        }

        SerializedProperty enableStrobe = serializedObject.FindProperty("enableStrobe");
        SerializedProperty strobeRate = serializedObject.FindProperty("strobeRate");
        SerializedProperty strobeFrequencyReference = serializedObject.FindProperty("strobeFrequencyReference");
        SerializedProperty strobeSaturation = serializedObject.FindProperty("strobeSaturation");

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

            if (strobeSaturation != null)
            {
                EditorGUILayout.PropertyField(strobeSaturation);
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
    private int selectedEmissionTab;
    private GameObject cloneValuesFromLightObject;
    private string cloneValuesMessage;

    private void OnEnable()
    {
        PrepareTargetMaterials(false);
    }

    public override void OnInspectorGUI()
    {
        base.OnInspectorGUI();
        DrawCloneValuesFromLightBox();

        // Also catches a Renderer or Material Slot reassignment made after the
        // component was first added. Prepare is idempotent after both tags exist.
        PrepareTargetMaterials(false);
    }

    private void DrawCloneValuesFromLightBox()
    {
        EditorGUILayout.Space(8f);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("Clone Values From Light", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Drop a GameObject containing a Light Listener, then clone its response settings into the currently selected emission layer. Targets and manager references are not copied.",
            MessageType.None);

        GameObject nextSource = (GameObject)EditorGUILayout.ObjectField(
            new GUIContent("Light Listener Object"),
            cloneValuesFromLightObject,
            typeof(GameObject),
            true);
        if (nextSource != cloneValuesFromLightObject)
        {
            cloneValuesFromLightObject = nextSource;
            cloneValuesMessage = string.Empty;
        }

        BeatLightListenerBase sourceListener = cloneValuesFromLightObject == null
            ? null
            : cloneValuesFromLightObject.GetComponent<BeatLightListenerBase>();

        if (cloneValuesFromLightObject != null && sourceListener == null)
        {
            EditorGUILayout.HelpBox(
                "That GameObject does not contain a Light Listener component.",
                MessageType.Warning);
        }

        using (new EditorGUI.DisabledScope(sourceListener == null))
        {
            if (GUILayout.Button("Clone", GUILayout.Height(26f)))
            {
                serializedObject.Update();
                SerializedProperty emissionLayer = serializedObject.FindProperty("emissionLayer");
                bool controlBoth = emissionLayer != null
                    && emissionLayer.intValue
                    == (int)BeatPoiyomiEmissionListener.EmissionLayer.ControlBoth;
                bool cloneToSecondary = controlBoth && selectedEmissionTab == 1;

                Undo.RecordObjects(targets, "Clone Light Listener Settings");
                if (TryCloneLightValues(
                        serializedObject,
                        sourceListener,
                        cloneToSecondary,
                        out string error))
                {
                    bool targetsEmissionOne = cloneToSecondary
                        || (!controlBoth
                            && emissionLayer != null
                            && emissionLayer.intValue
                            == (int)BeatPoiyomiEmissionListener.EmissionLayer.Emission1);
                    string layerName = targetsEmissionOne ? "EM 1" : "EM 0";
                    cloneValuesMessage = $"Cloned the Light Listener settings into {layerName}.";
                    foreach (UnityEngine.Object candidate in targets)
                    {
                        EditorUtility.SetDirty(candidate);
                    }
                }
                else
                {
                    cloneValuesMessage = error;
                }
            }
        }

        if (!string.IsNullOrEmpty(cloneValuesMessage))
        {
            EditorGUILayout.HelpBox(
                cloneValuesMessage,
                cloneValuesMessage.StartsWith("Cloned", System.StringComparison.Ordinal)
                    ? MessageType.Info
                    : MessageType.Error);
        }

        EditorGUILayout.EndVertical();
    }

    private static bool TryCloneLightValues(
        SerializedObject destinationObject,
        BeatLightListenerBase sourceListener,
        bool secondary,
        out string error)
    {
        error = string.Empty;
        if (destinationObject == null || sourceListener == null)
        {
            error = "Choose a GameObject containing a Light Listener first.";
            return false;
        }

        SerializedObject sourceObject = new SerializedObject(sourceListener);
        sourceObject.Update();
        destinationObject.Update();

        string prefix = secondary ? "secondary" : string.Empty;
        string[] sourceNames =
        {
            "minimumIntensity",
            "maximumIntensity",
            "useStartingIntensityAsMinimum",
            "volumeMultiplier",
            "rangeFrequencyReference",
            "rangeSaturation",
            "attackSeconds",
            "decaySeconds",
            "enableFlickering",
            "flickerSoundSensitivity",
            "flickerIntensity",
            "flickerSaturation",
            "enableStrobe",
            "strobeRate",
            "strobeFrequencyReference",
            "strobeSaturation",
            "smoothness",
            "lagIntervalSeconds",
            "offsetSeconds",
            "invertResponse"
        };
        string[] destinationNames =
        {
            PrefixField(prefix, "MinimumStrength", "minimumStrength"),
            PrefixField(prefix, "MaximumStrength", "maximumStrength"),
            PrefixField(prefix, "UseMaterialStrengthAsMinimum", "useMaterialStrengthAsMinimum"),
            PrefixField(prefix, "VolumeMultiplier", "volumeMultiplier"),
            PrefixField(prefix, "FrequencyRange", "frequencyRange"),
            PrefixField(prefix, "RangeSaturation", "rangeSaturation"),
            PrefixField(prefix, "AttackSeconds", "attackSeconds"),
            PrefixField(prefix, "DecaySeconds", "decaySeconds"),
            PrefixField(prefix, "EnableFlickering", "enableFlickering"),
            PrefixField(prefix, "FlickerSoundSensitivity", "flickerSoundSensitivity"),
            PrefixField(prefix, "FlickerIntensity", "flickerIntensity"),
            PrefixField(prefix, "FlickerSaturation", "flickerSaturation"),
            PrefixField(prefix, "EnableStrobe", "enableStrobe"),
            PrefixField(prefix, "StrobeRate", "strobeRate"),
            PrefixField(prefix, "StrobeFrequencyReference", "strobeFrequencyReference"),
            PrefixField(prefix, "StrobeSaturation", "strobeSaturation"),
            PrefixField(prefix, "Smoothness", "smoothness"),
            PrefixField(prefix, "LagIntervalSeconds", "lagIntervalSeconds"),
            PrefixField(prefix, "OffsetSeconds", "offsetSeconds"),
            PrefixField(prefix, "InvertResponse", "invertResponse")
        };

        for (int i = 0; i < sourceNames.Length; i++)
        {
            SerializedProperty source = sourceObject.FindProperty(sourceNames[i]);
            SerializedProperty destination = destinationObject.FindProperty(destinationNames[i]);
            if (source == null || destination == null)
            {
                error = $"Could not clone {ObjectNames.NicifyVariableName(sourceNames[i])} because one component is missing that field.";
                return false;
            }

            if (!TryCopySerializedValue(source, destination))
            {
                error = $"Could not clone {ObjectNames.NicifyVariableName(sourceNames[i])} because its value type is unsupported.";
                return false;
            }
        }

        destinationObject.ApplyModifiedProperties();
        return true;
    }

    private static string PrefixField(string prefix, string secondarySuffix, string primaryName)
    {
        return string.IsNullOrEmpty(prefix) ? primaryName : prefix + secondarySuffix;
    }

    private static bool TryCopySerializedValue(
        SerializedProperty source,
        SerializedProperty destination)
    {
        switch (source.propertyType)
        {
            case SerializedPropertyType.Boolean:
                destination.boolValue = source.boolValue;
                return true;
            case SerializedPropertyType.Float:
                destination.floatValue = source.floatValue;
                return true;
            case SerializedPropertyType.Integer:
            case SerializedPropertyType.Enum:
                destination.intValue = source.intValue;
                return true;
            default:
                return false;
        }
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
        SerializedProperty targetRenderer = serializedObject.FindProperty("targetRenderer");
        SerializedProperty materialSlot = serializedObject.FindProperty("materialSlot");
        SerializedProperty emissionLayer = serializedObject.FindProperty("emissionLayer");

        EditorGUILayout.LabelField("Poiyomi Target", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(targetRenderer);
        EditorGUILayout.PropertyField(materialSlot);
        EditorGUILayout.PropertyField(emissionLayer);

        bool controlBoth = emissionLayer != null
            && emissionLayer.intValue == (int)BeatPoiyomiEmissionListener.EmissionLayer.ControlBoth;

        if (controlBoth)
        {
            EditorGUILayout.Space(6f);
            selectedEmissionTab = GUILayout.Toolbar(
                Mathf.Clamp(selectedEmissionTab, 0, 1),
                new[] { "EM 0", "EM 1" });
            DrawEmissionLayerSettings(selectedEmissionTab == 1, selectedEmissionTab == 1 ? "EM 1" : "EM 0");
        }
        else
        {
            bool controlsEmission1 = emissionLayer != null
                && emissionLayer.intValue == (int)BeatPoiyomiEmissionListener.EmissionLayer.Emission1;
            DrawEmissionLayerSettings(false, controlsEmission1 ? "EM 1" : "EM 0");
        }
    }

    private void DrawEmissionLayerSettings(bool secondary, string title)
    {
        SerializedProperty minimumStrength = serializedObject.FindProperty(
            secondary ? "secondaryMinimumStrength" : "minimumStrength");
        SerializedProperty maximumStrength = serializedObject.FindProperty(
            secondary ? "secondaryMaximumStrength" : "maximumStrength");
        SerializedProperty useMaterialStrengthAsMinimum = serializedObject.FindProperty(
            secondary ? "secondaryUseMaterialStrengthAsMinimum" : "useMaterialStrengthAsMinimum");
        SerializedProperty volumeMultiplier = serializedObject.FindProperty(
            secondary ? "secondaryVolumeMultiplier" : "volumeMultiplier");
        SerializedProperty frequencyRange = serializedObject.FindProperty(
            secondary ? "secondaryFrequencyRange" : "frequencyRange");
        SerializedProperty rangeSaturation = serializedObject.FindProperty(
            secondary ? "secondaryRangeSaturation" : "rangeSaturation");
        SerializedProperty attackSeconds = serializedObject.FindProperty(
            secondary ? "secondaryAttackSeconds" : "attackSeconds");
        SerializedProperty decaySeconds = serializedObject.FindProperty(
            secondary ? "secondaryDecaySeconds" : "decaySeconds");
        SerializedProperty enableFlickering = serializedObject.FindProperty(
            secondary ? "secondaryEnableFlickering" : "enableFlickering");
        SerializedProperty flickerSoundSensitivity = serializedObject.FindProperty(
            secondary ? "secondaryFlickerSoundSensitivity" : "flickerSoundSensitivity");
        SerializedProperty flickerIntensity = serializedObject.FindProperty(
            secondary ? "secondaryFlickerIntensity" : "flickerIntensity");
        SerializedProperty flickerSaturation = serializedObject.FindProperty(
            secondary ? "secondaryFlickerSaturation" : "flickerSaturation");
        SerializedProperty enableStrobe = serializedObject.FindProperty(
            secondary ? "secondaryEnableStrobe" : "enableStrobe");
        SerializedProperty strobeRate = serializedObject.FindProperty(
            secondary ? "secondaryStrobeRate" : "strobeRate");
        SerializedProperty strobeFrequencyReference = serializedObject.FindProperty(
            secondary ? "secondaryStrobeFrequencyReference" : "strobeFrequencyReference");
        SerializedProperty strobeSaturation = serializedObject.FindProperty(
            secondary ? "secondaryStrobeSaturation" : "strobeSaturation");
        SerializedProperty smoothness = serializedObject.FindProperty(
            secondary ? "secondarySmoothness" : "smoothness");
        SerializedProperty lagIntervalSeconds = serializedObject.FindProperty(
            secondary ? "secondaryLagIntervalSeconds" : "lagIntervalSeconds");
        SerializedProperty offsetSeconds = serializedObject.FindProperty(
            secondary ? "secondaryOffsetSeconds" : "offsetSeconds");
        SerializedProperty invertResponse = serializedObject.FindProperty(
            secondary ? "secondaryInvertResponse" : "invertResponse");

        EditorGUILayout.Space(4f);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField($"{title} Settings", EditorStyles.boldLabel);

        EditorGUILayout.Space(2f);
        EditorGUILayout.LabelField("Emission Strength", EditorStyles.boldLabel);
        DrawProperty(minimumStrength, "Minimum Strength");
        DrawProperty(maximumStrength, "Maximum Strength");
        DrawProperty(useMaterialStrengthAsMinimum, "Use Material Strength As Minimum");

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Audio Response", EditorStyles.boldLabel);
        DrawProperty(volumeMultiplier, "Volume Multiplier");
        DrawProperty(frequencyRange, "Frequency Range");
        DrawProperty(rangeSaturation, "Range Saturation (%)");
        DrawProperty(attackSeconds, "Attack (Seconds)");
        DrawProperty(decaySeconds, "Decay (Seconds)");

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Flicker", EditorStyles.boldLabel);
        DrawProperty(enableFlickering, "Enable Flickering");

        if (enableFlickering != null && enableFlickering.boolValue)
        {
            EditorGUI.indentLevel++;
            DrawProperty(flickerSoundSensitivity, "Flicker Peak Sensitivity (%)");
            DrawProperty(flickerIntensity, "Flicker Intensity (%)");
            DrawProperty(flickerSaturation, "Flicker Saturation (%)");
            EditorGUI.indentLevel--;
        }

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Strobe", EditorStyles.boldLabel);
        DrawProperty(enableStrobe, "Enable Strobe");

        if (enableStrobe != null && enableStrobe.boolValue)
        {
            EditorGUI.indentLevel++;
            DrawProperty(strobeRate, "Strobe Rate");
            DrawProperty(strobeFrequencyReference, "Strobe Frequency Reference");
            DrawProperty(strobeSaturation, "Strobe Saturation (%)");
            EditorGUI.indentLevel--;
        }

        EditorGUILayout.Space(4f);
        DrawProperty(smoothness, "Smoothness");
        DrawProperty(lagIntervalSeconds, "Lag / Step Interval (Seconds)");
        DrawProperty(offsetSeconds, "Offset Seconds");
        DrawProperty(invertResponse, "Invert Response");
        EditorGUILayout.EndVertical();
    }

    private static void DrawProperty(SerializedProperty property, string label)
    {
        if (property != null)
        {
            EditorGUILayout.PropertyField(property, new GUIContent(label, property.tooltip));
        }
    }
}
