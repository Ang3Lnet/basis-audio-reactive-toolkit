using System;
using System.Collections.Generic;
using System.Reflection;
using Cilbox;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Presents Basis's runtime CILBox proxies as the audio-reactive components they
/// represent. Basis still owns the swap and execution; this is editor-only UI.
/// </summary>
[CustomEditor(typeof(CilboxProxy))]
public sealed class AudioVisualizeCilboxProxyEditor : Editor
{
    private static readonly HashSet<int> IncludedInNextSave = new HashSet<int>();

    private int selectedPoiyomiEmissionTab;
    private GameObject cloneValuesFromLightObject;
    private string cloneValuesMessage;
    private readonly AudioReactiveLightSettingsCopy.Panel lightSettingsCopy = new AudioReactiveLightSettingsCopy.Panel();

    private enum CloneValueKind
    {
        Bool,
        Float,
        Int
    }

    private readonly struct CloneFieldMapping
    {
        public readonly string SourceName;
        public readonly string DestinationName;
        public readonly CloneValueKind Kind;

        public CloneFieldMapping(string sourceName, string destinationName, CloneValueKind kind)
        {
            SourceName = sourceName;
            DestinationName = destinationName;
            Kind = kind;
        }
    }

    private static readonly string[] StrobeLabels =
    {
        "1/16 second",
        "1/8 second",
        "1/4 second",
        "1/2 second",
        "1 second"
    };

    private static readonly string[] ManagerFieldOrder =
    {
        "audioSource",
        "beat",
        "invokeMode",
        "blockSize",
        "refreshTime",
        "analyzeLiveOutput",
        "analyzeFrequencySpectrum",
        "lowUpperFrequency",
        "midUpperFrequency",
        "frequencySpectrumGain",
        "algorithm",
        "multiplyByMinusOne",
        "PushMultiplierPartOne",
        "PushMultiplierPartTwo",
        "ClampOutput",
        "minOutput",
        "maxOutput"
    };

    private static readonly string[] ManagerOutputFields =
    {
        "Output_Volume",
        "Output_Low",
        "Output_Mid",
        "Output_High",
        "Output_IsPlaying"
    };

    static AudioVisualizeCilboxProxyEditor()
    {
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
    }

    public override void OnInspectorGUI()
    {
        CilboxProxy proxy = (CilboxProxy)target;
        if (!IsAudioVisualizerClass(proxy.className))
        {
            DrawDefaultInspector();
            return;
        }

        Type originalType = FindOriginalType(proxy.className);
        EnsureClassMetadata(proxy);

        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField(GetFriendlyClassName(proxy.className), EditorStyles.boldLabel);
        EditorGUILayout.LabelField("Basis CILBox Runtime View", EditorStyles.miniLabel);
        EditorGUILayout.HelpBox(
            "Basis swaps the normal component for this proxy in Play Mode. Tune the live test here, then use Save Settings & Exit Play Mode to copy these values back to the original component.",
            MessageType.Info);
        EditorGUILayout.EndVertical();

        if (proxy.cls == null || proxy.fields == null)
        {
            EditorGUILayout.HelpBox(
                "The CILBox proxy has not finished loading its fields yet.",
                MessageType.Warning);
            DrawRawProxyFoldout(proxy);
            DrawPlayModeActions(proxy, originalType);
            return;
        }

        EditorGUI.BeginChangeCheck();

        if (proxy.className == nameof(AudioVisualizeManager))
        {
            DrawManager(proxy, originalType);
        }
        else
        {
            EditorGUILayout.HelpBox(
                "This proxy is one independent listener instance. Its reaction settings belong only to this object.",
                MessageType.None);
            DrawListener(proxy, originalType);
            if (proxy.className == nameof(BeatEmissionMeterListener))
            {
                EditorGUILayout.Space(6f);
                EditorGUILayout.LabelField("Live Meter", EditorStyles.boldLabel);
                DrawNamedField(proxy, originalType, "inputLevel", "Input Level", true);
                DrawNamedField(proxy, originalType, "meterLevel", "Meter Level", true);
                DrawNamedField(proxy, originalType, "litBars", "Lit Bar Levels", true);
            }
        }

        if (EditorGUI.EndChangeCheck())
        {
            if (proxy.className.StartsWith("BeatPoiyomiEmissionListener", StringComparison.Ordinal))
            {
                SetBool(proxy, "initialized", false);
                SetInt(proxy, "lastProcessedRevision", -1);
            }
            EditorUtility.SetDirty(proxy);
        }

        DrawRawProxyFoldout(proxy);
        DrawPlayModeActions(proxy, originalType);
    }

    private void DrawPlayModeActions(CilboxProxy proxy, Type originalType)
    {
        if (!EditorApplication.isPlaying)
        {
            return;
        }

        if (proxy.className.StartsWith("BeatPoiyomiEmissionListener", StringComparison.Ordinal))
        {
            DrawCloneValuesFromLightBox(proxy);
        }

        if (AudioReactiveLightSettingsCopy.IsLightProxy(proxy))
        {
            lightSettingsCopy.Draw(new Object[] { proxy }, true);
        }

        DrawSaveSettingsButton(proxy, originalType);
        Repaint();
    }

    private void DrawCloneValuesFromLightBox(CilboxProxy destinationProxy)
    {
        EditorGUILayout.Space(8f);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("Clone Values From Light", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Drop a GameObject containing a live Light Listener proxy, then clone its response settings into the currently selected emission layer. Targets and manager references are not copied.",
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

        CilboxProxy sourceProxy = FindLightListenerProxy(cloneValuesFromLightObject);
        bool ready = sourceProxy != null
            && sourceProxy.cls != null
            && sourceProxy.fields != null
            && destinationProxy.cls != null
            && destinationProxy.fields != null;

        if (cloneValuesFromLightObject != null && sourceProxy == null)
        {
            EditorGUILayout.HelpBox(
                "That GameObject does not contain a Light Listener CILBox proxy.",
                MessageType.Warning);
        }
        else if (sourceProxy != null && !ready)
        {
            EditorGUILayout.HelpBox(
                "The selected Light Listener proxy is still loading its fields.",
                MessageType.Info);
        }

        using (new EditorGUI.DisabledScope(!ready))
        {
            if (GUILayout.Button("Clone", GUILayout.Height(26f)))
            {
                bool controlBoth = GetInt(destinationProxy, "emissionLayer", 0)
                    == (int)BeatPoiyomiEmissionListener.EmissionLayer.ControlBoth;
                bool cloneToSecondary = controlBoth && selectedPoiyomiEmissionTab == 1;
                if (TryCloneLightValues(
                        destinationProxy,
                        sourceProxy,
                        cloneToSecondary,
                        out string error))
                {
                    bool targetsEmissionOne = cloneToSecondary
                        || (!controlBoth
                            && GetInt(destinationProxy, "emissionLayer", 0)
                            == (int)BeatPoiyomiEmissionListener.EmissionLayer.Emission1);
                    string layerName = targetsEmissionOne ? "EM 1" : "EM 0";
                    cloneValuesMessage = $"Cloned the Light Listener settings into {layerName}.";
                    EditorUtility.SetDirty(destinationProxy);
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
                cloneValuesMessage.StartsWith("Cloned", StringComparison.Ordinal)
                    ? MessageType.Info
                    : MessageType.Error);
        }

        EditorGUILayout.EndVertical();
    }

    private static CilboxProxy FindLightListenerProxy(GameObject sourceObject)
    {
        if (sourceObject == null)
        {
            return null;
        }

        CilboxProxy[] proxies = sourceObject.GetComponents<CilboxProxy>();
        for (int i = 0; i < proxies.Length; i++)
        {
            CilboxProxy candidate = proxies[i];
            EnsureClassMetadata(candidate);
            if (!string.IsNullOrEmpty(candidate.className)
                && candidate.className.StartsWith("BeatLightListener", StringComparison.Ordinal))
            {
                return candidate;
            }
        }

        return null;
    }

    private static bool TryCloneLightValues(
        CilboxProxy destination,
        CilboxProxy source,
        bool secondary,
        out string error)
    {
        error = string.Empty;
        if (destination == null || source == null)
        {
            error = "Choose a GameObject containing a Light Listener proxy first.";
            return false;
        }

        if (destination.fields == null || source.fields == null
            || destination.cls == null || source.cls == null)
        {
            error = "One of the CILBox proxies has not finished loading its fields.";
            return false;
        }

        string prefix = secondary ? "secondary" : string.Empty;
        CloneFieldMapping[] mappings =
        {
            new CloneFieldMapping("minimumIntensity", PrefixField(prefix, "MinimumStrength", "minimumStrength"), CloneValueKind.Float),
            new CloneFieldMapping("maximumIntensity", PrefixField(prefix, "MaximumStrength", "maximumStrength"), CloneValueKind.Float),
            new CloneFieldMapping("useStartingIntensityAsMinimum", PrefixField(prefix, "UseMaterialStrengthAsMinimum", "useMaterialStrengthAsMinimum"), CloneValueKind.Bool),
            new CloneFieldMapping("volumeMultiplier", PrefixField(prefix, "VolumeMultiplier", "volumeMultiplier"), CloneValueKind.Float),
            new CloneFieldMapping("rangeFrequencyReference", PrefixField(prefix, "FrequencyRange", "frequencyRange"), CloneValueKind.Int),
            new CloneFieldMapping("rangeSaturation", PrefixField(prefix, "RangeSaturation", "rangeSaturation"), CloneValueKind.Float),
            new CloneFieldMapping("attackSeconds", PrefixField(prefix, "AttackSeconds", "attackSeconds"), CloneValueKind.Float),
            new CloneFieldMapping("decaySeconds", PrefixField(prefix, "DecaySeconds", "decaySeconds"), CloneValueKind.Float),
            new CloneFieldMapping("enableFlickering", PrefixField(prefix, "EnableFlickering", "enableFlickering"), CloneValueKind.Bool),
            new CloneFieldMapping("flickerSoundSensitivity", PrefixField(prefix, "FlickerSoundSensitivity", "flickerSoundSensitivity"), CloneValueKind.Float),
            new CloneFieldMapping("flickerIntensity", PrefixField(prefix, "FlickerIntensity", "flickerIntensity"), CloneValueKind.Float),
            new CloneFieldMapping("flickerSaturation", PrefixField(prefix, "FlickerSaturation", "flickerSaturation"), CloneValueKind.Float),
            new CloneFieldMapping("enableStrobe", PrefixField(prefix, "EnableStrobe", "enableStrobe"), CloneValueKind.Bool),
            new CloneFieldMapping("strobeRate", PrefixField(prefix, "StrobeRate", "strobeRate"), CloneValueKind.Int),
            new CloneFieldMapping("strobeFrequencyReference", PrefixField(prefix, "StrobeFrequencyReference", "strobeFrequencyReference"), CloneValueKind.Int),
            new CloneFieldMapping("strobeSaturation", PrefixField(prefix, "StrobeSaturation", "strobeSaturation"), CloneValueKind.Float),
            new CloneFieldMapping("smoothness", PrefixField(prefix, "Smoothness", "smoothness"), CloneValueKind.Float),
            new CloneFieldMapping("lagIntervalSeconds", PrefixField(prefix, "LagIntervalSeconds", "lagIntervalSeconds"), CloneValueKind.Float),
            new CloneFieldMapping("offsetSeconds", PrefixField(prefix, "OffsetSeconds", "offsetSeconds"), CloneValueKind.Float),
            new CloneFieldMapping("invertResponse", PrefixField(prefix, "InvertResponse", "invertResponse"), CloneValueKind.Bool)
        };

        for (int i = 0; i < mappings.Length; i++)
        {
            CloneFieldMapping mapping = mappings[i];
            if (!TryCopyProxyField(source, mapping.SourceName, destination, mapping.DestinationName, mapping.Kind))
            {
                error = $"Could not clone {ObjectNames.NicifyVariableName(mapping.SourceName)} because one proxy is missing that field.";
                return false;
            }
        }

        SetBool(destination, "initialized", false);
        SetInt(destination, "lastProcessedRevision", -1);
        return true;
    }

    private static string PrefixField(string prefix, string secondarySuffix, string primaryName)
    {
        return string.IsNullOrEmpty(prefix) ? primaryName : prefix + secondarySuffix;
    }

    private static bool TryCopyProxyField(
        CilboxProxy source,
        string sourceName,
        CilboxProxy destination,
        string destinationName,
        CloneValueKind kind)
    {
        int sourceIndex = FindFieldIndex(source, sourceName);
        int destinationIndex = FindFieldIndex(destination, destinationName);
        if (sourceIndex < 0 || sourceIndex >= source.fields.Length
            || destinationIndex < 0 || destinationIndex >= destination.fields.Length)
        {
            return false;
        }

        StackElement destinationElement = destination.fields[destinationIndex];
        switch (kind)
        {
            case CloneValueKind.Bool:
                destinationElement.LoadBool(ReadBool(source.fields[sourceIndex]));
                break;
            case CloneValueKind.Float:
                destinationElement.LoadFloat(ReadFloat(source.fields[sourceIndex]));
                break;
            case CloneValueKind.Int:
                destinationElement.LoadInt(ReadInt(source.fields[sourceIndex]));
                break;
        }

        destination.fields[destinationIndex] = destinationElement;
        return true;
    }

    private static void DrawSaveSettingsButton(CilboxProxy proxy, Type originalType)
    {
        EditorGUILayout.Space(8f);
        int proxyId = proxy.GetInstanceID();
        bool currentlyIncluded = IncludedInNextSave.Contains(proxyId);
        bool includeNext = EditorGUILayout.ToggleLeft(
            new GUIContent(
                "Include When Saving Another Module",
                "When checked, this module is included if Save Settings is pressed on a different audio-reactive module. The module whose button is pressed is always included."),
            currentlyIncluded);
        if (includeNext != currentlyIncluded)
        {
            if (includeNext)
            {
                IncludedInNextSave.Add(proxyId);
            }
            else
            {
                IncludedInNextSave.Remove(proxyId);
            }
        }

        List<CilboxProxy> additionalProxies = GetIncludedSaveProxies(proxy);
        if (additionalProxies.Count > 0)
        {
            EditorGUILayout.LabelField(
                $"This module plus {additionalProxies.Count} checked module{(additionalProxies.Count == 1 ? string.Empty : "s")} will be saved.",
                EditorStyles.miniLabel);
        }

        bool currentReady = originalType != null && proxy.cls != null && proxy.fields != null;
        using (new EditorGUI.DisabledScope(!currentReady))
        {
            if (GUILayout.Button("Save Settings & Exit Play Mode", GUILayout.Height(30f)))
            {
                List<CilboxProxy> proxies = new List<CilboxProxy> { proxy };
                proxies.AddRange(additionalProxies);
                List<Type> originalTypes = new List<Type>(proxies.Count);
                List<IList<FieldInfo>> settingsFieldsByProxy = new List<IList<FieldInfo>>(proxies.Count);
                for (int i = 0; i < proxies.Count; i++)
                {
                    CilboxProxy saveProxy = proxies[i];
                    Type saveType = FindOriginalType(saveProxy.className);
                    originalTypes.Add(saveType);
                    settingsFieldsByProxy.Add(GetSettingsFieldsForSave(saveProxy, saveType));
                }

                if (!AudioReactivePlayModeSettingsSaver.CaptureAndExit(
                        proxies,
                        originalTypes,
                        settingsFieldsByProxy,
                        out string error))
                {
                    EditorUtility.DisplayDialog("Could Not Save Play Mode Settings", error, "OK");
                }
            }
        }
    }

    private static List<CilboxProxy> GetIncludedSaveProxies(CilboxProxy primary)
    {
        CilboxProxy[] allProxies = Object.FindObjectsByType<CilboxProxy>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);
        HashSet<int> liveIds = new HashSet<int>();
        List<CilboxProxy> result = new List<CilboxProxy>();
        for (int i = 0; i < allProxies.Length; i++)
        {
            CilboxProxy candidate = allProxies[i];
            int instanceId = candidate.GetInstanceID();
            liveIds.Add(instanceId);
            if (candidate != primary
                && IncludedInNextSave.Contains(instanceId)
                && IsAudioVisualizerClass(candidate.className))
            {
                result.Add(candidate);
            }
        }

        IncludedInNextSave.RemoveWhere(id => !liveIds.Contains(id));
        result.Sort((left, right) => left.GetInstanceID().CompareTo(right.GetInstanceID()));
        return result;
    }

    private static void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredEditMode)
        {
            IncludedInNextSave.Clear();
        }
    }

    private static List<FieldInfo> GetSettingsFieldsForSave(CilboxProxy proxy, Type originalType)
    {
        List<FieldInfo> result = new List<FieldInfo>();
        if (originalType == null)
        {
            return result;
        }

        if (proxy.className == nameof(AudioVisualizeManager))
        {
            for (int i = 0; i < ManagerFieldOrder.Length; i++)
            {
                FieldInfo field = FindField(originalType, ManagerFieldOrder[i]);
                if (field != null)
                {
                    result.Add(field);
                }
            }

            return result;
        }

        List<FieldInfo> serializableFields = GetSerializableFields(originalType);
        for (int i = 0; i < serializableFields.Count; i++)
        {
            FieldInfo field = serializableFields[i];
            if (field.GetCustomAttribute<HideInInspector>() == null)
            {
                result.Add(field);
            }
        }

        return result;
    }

    private static void DrawManager(CilboxProxy proxy, Type originalType)
    {
        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Audio Supplier", EditorStyles.boldLabel);
        DrawNamedField(proxy, originalType, "audioSource", "Audio Channel");

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("Analysis", EditorStyles.boldLabel);
        for (int i = 1; i < ManagerFieldOrder.Length; i++)
        {
            string fieldName = ManagerFieldOrder[i];

            if (fieldName == "lowUpperFrequency"
                || fieldName == "midUpperFrequency"
                || fieldName == "frequencySpectrumGain")
            {
                continue;
            }

            DrawNamedField(proxy, originalType, fieldName, null);

            if (fieldName == "analyzeFrequencySpectrum" && GetBool(proxy, fieldName, true))
            {
                EditorGUI.indentLevel++;
                DrawNamedField(proxy, originalType, "lowUpperFrequency", null);
                DrawNamedField(proxy, originalType, "midUpperFrequency", null);
                DrawNamedField(proxy, originalType, "frequencySpectrumGain", null);
                EditorGUI.indentLevel--;
            }

            if (fieldName == "ClampOutput" && GetBool(proxy, fieldName, false))
            {
                EditorGUI.indentLevel++;
                DrawNamedField(proxy, originalType, "minOutput", null);
                DrawNamedField(proxy, originalType, "maxOutput", null);
                EditorGUI.indentLevel--;
            }
        }

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("Live Output", EditorStyles.boldLabel);
        using (new EditorGUI.DisabledScope(true))
        {
            for (int i = 0; i < ManagerOutputFields.Length; i++)
            {
                DrawNamedField(proxy, originalType, ManagerOutputFields[i], null, true);
            }
        }
    }

    private void DrawListener(CilboxProxy proxy, Type originalType)
    {
        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Audio Supplier", EditorStyles.boldLabel);
        DrawNamedField(proxy, originalType, "audioAnalyzer", "Manager", true);

        Object managerReference = GetObject(proxy, "audioAnalyzer");
        CilboxProxy managerProxy = managerReference as CilboxProxy;
        if (managerProxy != null)
        {
            Object source = GetObject(managerProxy, "audioSource");
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.ObjectField(
                    new GUIContent("Audio Channel", "The speaker AudioSource sampled by the shared Manager."),
                    source,
                    typeof(Object),
                    true);
            }

            if (GUILayout.Button("Select Supplier Manager"))
            {
                Selection.activeObject = managerProxy.gameObject;
                EditorGUIUtility.PingObject(managerProxy.gameObject);
            }
        }

        bool isPoiyomiEmissionListener = proxy.className.StartsWith(
            "BeatPoiyomiEmissionListener",
            StringComparison.Ordinal);
        if (isPoiyomiEmissionListener)
        {
            DrawPoiyomiEmissionListener(proxy, originalType);
            return;
        }

        EditorGUILayout.Space(6f);
        List<FieldInfo> fields = GetSerializableFields(originalType);
        for (int i = 0; i < fields.Count; i++)
        {
            FieldInfo field = fields[i];
            if (field.Name == "audioAnalyzer")
            {
                continue;
            }

            if ((field.Name == "flickerSoundSensitivity" || field.Name == "flickerIntensity" || field.Name == "flickerSaturation")
                && !GetBool(proxy, "enableFlickering", false))
            {
                continue;
            }

            if ((field.Name == "strobeRate" || field.Name == "strobeFrequencyReference" || field.Name == "strobeSaturation")
                && !GetBool(proxy, "enableStrobe", false))
            {
                continue;
            }

            HideInInspector hidden = field.GetCustomAttribute<HideInInspector>();
            if (hidden != null && field.Name != "targetLight")
            {
                continue;
            }

            HeaderAttribute header = field.GetCustomAttribute<HeaderAttribute>();
            if (header != null)
            {
                EditorGUILayout.Space(4f);
                EditorGUILayout.LabelField(header.header, EditorStyles.boldLabel);
            }

            DrawField(proxy, field, field.Name == "targetLight", null);
        }
    }

    private void DrawPoiyomiEmissionListener(CilboxProxy proxy, Type originalType)
    {
        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("Poiyomi Target", EditorStyles.boldLabel);
        DrawNamedField(proxy, originalType, "targetRenderer", "Target Renderer");
        DrawNamedField(proxy, originalType, "materialSlot", "Material Slot");
        DrawNamedField(proxy, originalType, "emissionLayer", "Emission Layer");

        bool controlBoth = GetInt(proxy, "emissionLayer", 0)
            == (int)BeatPoiyomiEmissionListener.EmissionLayer.ControlBoth;
        bool secondary = false;
        string title;
        if (controlBoth)
        {
            EditorGUILayout.Space(6f);
            selectedPoiyomiEmissionTab = GUILayout.Toolbar(
                Mathf.Clamp(selectedPoiyomiEmissionTab, 0, 1),
                new[] { "EM 0", "EM 1" });
            secondary = selectedPoiyomiEmissionTab == 1;
            title = secondary ? "EM 1" : "EM 0";
        }
        else
        {
            title = GetInt(proxy, "emissionLayer", 0)
                == (int)BeatPoiyomiEmissionListener.EmissionLayer.Emission1
                    ? "EM 1"
                    : "EM 0";
        }

        DrawPoiyomiEmissionLayerSettings(proxy, originalType, secondary, title);
    }

    private static void DrawPoiyomiEmissionLayerSettings(
        CilboxProxy proxy,
        Type originalType,
        bool secondary,
        string title)
    {
        string minimumStrength = secondary ? "secondaryMinimumStrength" : "minimumStrength";
        string maximumStrength = secondary ? "secondaryMaximumStrength" : "maximumStrength";
        string useMaterialStrength = secondary
            ? "secondaryUseMaterialStrengthAsMinimum"
            : "useMaterialStrengthAsMinimum";
        string volumeMultiplier = secondary ? "secondaryVolumeMultiplier" : "volumeMultiplier";
        string frequencyRange = secondary ? "secondaryFrequencyRange" : "frequencyRange";
        string rangeSaturation = secondary ? "secondaryRangeSaturation" : "rangeSaturation";
        string attackSeconds = secondary ? "secondaryAttackSeconds" : "attackSeconds";
        string decaySeconds = secondary ? "secondaryDecaySeconds" : "decaySeconds";
        string enableFlickering = secondary ? "secondaryEnableFlickering" : "enableFlickering";
        string flickerSensitivity = secondary
            ? "secondaryFlickerSoundSensitivity"
            : "flickerSoundSensitivity";
        string flickerIntensity = secondary ? "secondaryFlickerIntensity" : "flickerIntensity";
        string flickerSaturation = secondary ? "secondaryFlickerSaturation" : "flickerSaturation";
        string enableStrobe = secondary ? "secondaryEnableStrobe" : "enableStrobe";
        string strobeRate = secondary ? "secondaryStrobeRate" : "strobeRate";
        string strobeFrequency = secondary
            ? "secondaryStrobeFrequencyReference"
            : "strobeFrequencyReference";
        string strobeSaturation = secondary ? "secondaryStrobeSaturation" : "strobeSaturation";
        string smoothness = secondary ? "secondarySmoothness" : "smoothness";
        string lagInterval = secondary ? "secondaryLagIntervalSeconds" : "lagIntervalSeconds";
        string offsetSeconds = secondary ? "secondaryOffsetSeconds" : "offsetSeconds";
        string invertResponse = secondary ? "secondaryInvertResponse" : "invertResponse";

        EditorGUILayout.Space(4f);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField($"{title} Settings", EditorStyles.boldLabel);

        EditorGUILayout.Space(2f);
        EditorGUILayout.LabelField("Emission Strength", EditorStyles.boldLabel);
        DrawNamedField(proxy, originalType, minimumStrength, "Minimum Strength");
        DrawNamedField(proxy, originalType, maximumStrength, "Maximum Strength");
        DrawNamedField(proxy, originalType, useMaterialStrength, "Use Material Strength As Minimum");

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Audio Response", EditorStyles.boldLabel);
        DrawNamedField(proxy, originalType, volumeMultiplier, "Volume Multiplier");
        DrawNamedField(proxy, originalType, frequencyRange, "Frequency Range");
        DrawNamedField(proxy, originalType, rangeSaturation, "Range Saturation (%)");
        DrawNamedField(proxy, originalType, attackSeconds, "Attack (Seconds)");
        DrawNamedField(proxy, originalType, decaySeconds, "Decay (Seconds)");

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Flicker", EditorStyles.boldLabel);
        DrawNamedField(proxy, originalType, enableFlickering, "Enable Flickering");
        if (GetBool(proxy, enableFlickering, false))
        {
            EditorGUI.indentLevel++;
            DrawNamedField(proxy, originalType, flickerSensitivity, "Flicker Peak Sensitivity (%)");
            DrawNamedField(proxy, originalType, flickerIntensity, "Flicker Intensity (%)");
            DrawNamedField(proxy, originalType, flickerSaturation, "Flicker Saturation (%)");
            EditorGUI.indentLevel--;
        }

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Strobe", EditorStyles.boldLabel);
        DrawNamedField(proxy, originalType, enableStrobe, "Enable Strobe");
        if (GetBool(proxy, enableStrobe, false))
        {
            EditorGUI.indentLevel++;
            DrawNamedField(proxy, originalType, strobeRate, "Strobe Rate");
            DrawNamedField(proxy, originalType, strobeFrequency, "Strobe Frequency Reference");
            DrawNamedField(proxy, originalType, strobeSaturation, "Strobe Saturation (%)");
            EditorGUI.indentLevel--;
        }

        EditorGUILayout.Space(4f);
        DrawNamedField(proxy, originalType, smoothness, "Smoothness");
        DrawNamedField(proxy, originalType, lagInterval, "Lag / Step Interval (Seconds)");
        DrawNamedField(proxy, originalType, offsetSeconds, "Offset Seconds");
        DrawNamedField(proxy, originalType, invertResponse, "Invert Response");
        EditorGUILayout.EndVertical();
    }

    private static void DrawNamedField(
        CilboxProxy proxy,
        Type originalType,
        string fieldName,
        string labelOverride,
        bool readOnly = false)
    {
        FieldInfo field = FindField(originalType, fieldName);
        if (field != null)
        {
            DrawField(proxy, field, readOnly, labelOverride);
        }
    }

    private static void DrawField(CilboxProxy proxy, FieldInfo field, bool readOnly, string labelOverride)
    {
        int index = FindFieldIndex(proxy, field.Name);
        if (index < 0 || index >= proxy.fields.Length)
        {
            return;
        }

        string label = labelOverride;
        if (string.IsNullOrEmpty(label))
        {
            InspectorNameAttribute inspectorName = field.GetCustomAttribute<InspectorNameAttribute>();
            label = inspectorName != null
                ? inspectorName.displayName
                : ObjectNames.NicifyVariableName(field.Name);
        }

        TooltipAttribute tooltip = field.GetCustomAttribute<TooltipAttribute>();
        GUIContent content = new GUIContent(label, tooltip != null ? tooltip.tooltip : string.Empty);
        Type fieldType = field.FieldType;
        StackElement element = proxy.fields[index];

        using (new EditorGUI.DisabledScope(readOnly))
        {
            if (fieldType == typeof(bool))
            {
                bool current = ReadBool(element);
                bool next = EditorGUILayout.Toggle(content, current);
                if (next != current && !readOnly)
                {
                    element.LoadBool(next);
                    proxy.fields[index] = element;
                }
                return;
            }

            if (fieldType == typeof(float))
            {
                float current = ReadFloat(element);
                RangeAttribute range = field.GetCustomAttribute<RangeAttribute>();
                MinAttribute minimum = field.GetCustomAttribute<MinAttribute>();
                float next = range != null
                    ? EditorGUILayout.Slider(content, current, range.min, range.max)
                    : EditorGUILayout.FloatField(content, current);

                if (minimum != null)
                {
                    next = Mathf.Max(minimum.min, next);
                }

                if (!Mathf.Approximately(next, current) && !readOnly)
                {
                    element.LoadFloat(next);
                    proxy.fields[index] = element;
                }
                return;
            }

            if (fieldType == typeof(int))
            {
                int current = ReadInt(element);
                int next;
                if (field.Name == "strobeRate" || field.Name == "secondaryStrobeRate")
                {
                    int clamped = Mathf.Clamp(current, 1, StrobeLabels.Length);
                    GUIContent rateContent = new GUIContent(
                        $"{content.text} ({StrobeLabels[clamped - 1]})",
                        content.tooltip);
                    next = EditorGUILayout.IntSlider(rateContent, clamped, 1, StrobeLabels.Length);
                }
                else
                {
                    RangeAttribute range = field.GetCustomAttribute<RangeAttribute>();
                    next = range != null
                        ? EditorGUILayout.IntSlider(content, current, Mathf.RoundToInt(range.min), Mathf.RoundToInt(range.max))
                        : EditorGUILayout.IntField(content, current);
                }

                if (next != current && !readOnly)
                {
                    element.LoadInt(next);
                    proxy.fields[index] = element;
                }
                return;
            }

            if (fieldType.IsEnum)
            {
                int current = ReadInt(element);
                Array values = Enum.GetValues(fieldType);
                int safeValue = values.Length == 0 ? 0 : Mathf.Clamp(current, 0, values.Length - 1);
                Enum currentEnum = (Enum)Enum.ToObject(fieldType, safeValue);
                Enum nextEnum = EditorGUILayout.EnumPopup(content, currentEnum);
                int next = Convert.ToInt32(nextEnum);
                if (next != current && !readOnly)
                {
                    element.LoadInt(next);
                    proxy.fields[index] = element;
                }
                return;
            }

            if (typeof(Object).IsAssignableFrom(fieldType))
            {
                Object current = ReadObject(element);
                Object next = EditorGUILayout.ObjectField(content, current, typeof(Object), true);
                if (next != current && !readOnly)
                {
                    element.LoadObject(next);
                    proxy.fields[index] = element;
                }
                return;
            }

            EditorGUILayout.LabelField(content, new GUIContent(FormatValue(element)));
        }
    }

    private static bool IsAudioVisualizerClass(string className)
    {
        if (string.IsNullOrEmpty(className))
        {
            return false;
        }

        return className == nameof(AudioVisualizeManager)
            || className == nameof(BeatEmissionMeterListener)
            || className.StartsWith("BeatLightListener", StringComparison.Ordinal)
            || className.StartsWith("BeatScale", StringComparison.Ordinal)
            || className.StartsWith("BeatPoiyomiEmissionListener", StringComparison.Ordinal)
            || className == nameof(BeatListenerA)
            || className == nameof(BeatListenerB)
            || className == nameof(BeatListenerC);
    }

    private static Type FindOriginalType(string className)
    {
        Type direct = Type.GetType(className);
        if (direct != null)
        {
            return direct;
        }

        foreach (Type candidate in TypeCache.GetTypesDerivedFrom<MonoBehaviour>())
        {
            if (candidate.Name == className || candidate.FullName == className)
            {
                return candidate;
            }
        }

        return null;
    }

    private static void EnsureClassMetadata(CilboxProxy proxy)
    {
        if (proxy.cls == null && proxy.box != null && !string.IsNullOrEmpty(proxy.className))
        {
            // CILBox can briefly retain its component while its runtime tables are
            // being rebuilt during a Play/Edit Mode transition.  GetClass assumes
            // those tables already exist, so leave the inspector in its loading
            // state until the next repaint instead of throwing from OnInspectorGUI.
            try
            {
                proxy.cls = proxy.box.GetClass(proxy.className);
            }
            catch (NullReferenceException)
            {
                proxy.cls = null;
            }
        }
    }

    private static List<FieldInfo> GetSerializableFields(Type type)
    {
        List<FieldInfo> result = new List<FieldInfo>();
        if (type == null)
        {
            return result;
        }

        Stack<Type> hierarchy = new Stack<Type>();
        for (Type current = type; current != null && current != typeof(MonoBehaviour); current = current.BaseType)
        {
            hierarchy.Push(current);
        }

        while (hierarchy.Count > 0)
        {
            FieldInfo[] fields = hierarchy.Pop().GetFields(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            for (int i = 0; i < fields.Length; i++)
            {
                FieldInfo field = fields[i];
                if (field.IsStatic || field.IsNotSerialized)
                {
                    continue;
                }

                bool isSerialized = field.IsPublic || field.GetCustomAttribute<SerializeField>() != null;
                if (isSerialized)
                {
                    result.Add(field);
                }
            }
        }

        return result;
    }

    private static FieldInfo FindField(Type type, string fieldName)
    {
        for (Type current = type; current != null; current = current.BaseType)
        {
            FieldInfo field = current.GetField(
                fieldName,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (field != null)
            {
                return field;
            }
        }

        return null;
    }

    private static int FindFieldIndex(CilboxProxy proxy, string fieldName)
    {
        if (proxy.cls == null || proxy.cls.instanceFieldNames == null)
        {
            return -1;
        }

        for (int i = 0; i < proxy.cls.instanceFieldNames.Length; i++)
        {
            if (proxy.cls.instanceFieldNames[i] == fieldName)
            {
                return i;
            }
        }

        return -1;
    }

    private static bool GetBool(CilboxProxy proxy, string fieldName, bool fallback)
    {
        int index = FindFieldIndex(proxy, fieldName);
        return index >= 0 && index < proxy.fields.Length
            ? ReadBool(proxy.fields[index])
            : fallback;
    }

    private static int GetInt(CilboxProxy proxy, string fieldName, int fallback)
    {
        int index = FindFieldIndex(proxy, fieldName);
        return index >= 0 && index < proxy.fields.Length
            ? ReadInt(proxy.fields[index])
            : fallback;
    }

    private static void SetBool(CilboxProxy proxy, string fieldName, bool value)
    {
        int index = FindFieldIndex(proxy, fieldName);
        if (index < 0 || index >= proxy.fields.Length)
        {
            return;
        }

        StackElement element = proxy.fields[index];
        element.LoadBool(value);
        proxy.fields[index] = element;
    }

    private static void SetInt(CilboxProxy proxy, string fieldName, int value)
    {
        int index = FindFieldIndex(proxy, fieldName);
        if (index < 0 || index >= proxy.fields.Length)
        {
            return;
        }

        StackElement element = proxy.fields[index];
        element.LoadInt(value);
        proxy.fields[index] = element;
    }

    private static Object GetObject(CilboxProxy proxy, string fieldName)
    {
        if (proxy == null || proxy.fields == null)
        {
            return null;
        }

        int index = FindFieldIndex(proxy, fieldName);
        return index >= 0 && index < proxy.fields.Length
            ? ReadObject(proxy.fields[index])
            : null;
    }

    private static bool ReadBool(StackElement element)
    {
        try
        {
            return Convert.ToBoolean(element.AsObject());
        }
        catch
        {
            return false;
        }
    }

    private static int ReadInt(StackElement element)
    {
        try
        {
            return Convert.ToInt32(element.AsObject());
        }
        catch
        {
            return 0;
        }
    }

    private static float ReadFloat(StackElement element)
    {
        try
        {
            return Convert.ToSingle(element.AsObject());
        }
        catch
        {
            return 0f;
        }
    }

    private static Object ReadObject(StackElement element)
    {
        try
        {
            return element.AsObject() as Object;
        }
        catch
        {
            return null;
        }
    }

    private static string FormatValue(StackElement element)
    {
        try
        {
            object value = element.AsObject();
            return value != null ? value.ToString() : "None";
        }
        catch
        {
            return "Unavailable";
        }
    }

    private static string GetFriendlyClassName(string className)
    {
        if (className == nameof(BeatEmissionMeterListener)) return "Poiyomi Emission 1 Volume Meter";
        if (string.IsNullOrEmpty(className))
        {
            return "CILBox Proxy";
        }

        return ObjectNames.NicifyVariableName(className);
    }

    private static bool showRawProxy;

    private static void DrawRawProxyFoldout(CilboxProxy proxy)
    {
        EditorGUILayout.Space(6f);
        showRawProxy = EditorGUILayout.Foldout(showRawProxy, "Advanced CILBox Debug Data", true);
        if (!showRawProxy)
        {
            return;
        }

        using (new EditorGUI.DisabledScope(true))
        {
            EditorGUILayout.TextField("Runtime Class", proxy.className ?? string.Empty);
            EditorGUILayout.ObjectField("CILBox Scene", proxy.box, typeof(Cilbox.Cilbox), true);
            EditorGUILayout.TextField("Initial Object Path", proxy.initialLoadPath ?? string.Empty);
        }
    }
}
