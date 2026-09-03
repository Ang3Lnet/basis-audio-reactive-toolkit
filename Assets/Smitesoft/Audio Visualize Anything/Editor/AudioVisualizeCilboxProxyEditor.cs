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
        }

        if (EditorGUI.EndChangeCheck())
        {
            EditorUtility.SetDirty(proxy);
        }

        DrawRawProxyFoldout(proxy);
        if (EditorApplication.isPlaying)
        {
            DrawSaveSettingsButton(proxy, originalType);
            Repaint();
        }
    }

    private static void DrawSaveSettingsButton(CilboxProxy proxy, Type originalType)
    {
        EditorGUILayout.Space(8f);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("Keep This Test Setup", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Copies the editable settings from this live proxy, exits Play Mode, applies them to the matching authoring component, saves the scene, and selects that component. Runtime counters are ignored.",
            MessageType.None);

        using (new EditorGUI.DisabledScope(originalType == null || proxy.cls == null || proxy.fields == null))
        {
            if (GUILayout.Button("Save Settings & Exit Play Mode", GUILayout.Height(30f)))
            {
                List<FieldInfo> settingsFields = GetSettingsFieldsForSave(proxy, originalType);
                if (!AudioReactivePlayModeSettingsSaver.CaptureAndExit(
                        proxy,
                        originalType,
                        settingsFields,
                        out string error))
                {
                    EditorUtility.DisplayDialog("Could Not Save Play Mode Settings", error, "OK");
                }
            }
        }

        EditorGUILayout.EndVertical();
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

    private static void DrawListener(CilboxProxy proxy, Type originalType)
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

        EditorGUILayout.Space(6f);
        List<FieldInfo> fields = GetSerializableFields(originalType);
        for (int i = 0; i < fields.Count; i++)
        {
            FieldInfo field = fields[i];
            if (field.Name == "audioAnalyzer")
            {
                continue;
            }

            if ((field.Name == "flickerSoundSensitivity" || field.Name == "flickerIntensity")
                && !GetBool(proxy, "enableFlickering", false))
            {
                continue;
            }

            if ((field.Name == "strobeRate" || field.Name == "strobeFrequencyReference")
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
                if (field.Name == "strobeRate")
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
