using System;
using System.Collections.Generic;
using System.Reflection;
using Cilbox;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>Editor-only settings transfer. Never copies targets or runtime state.</summary>
public static class AudioReactiveLightSettingsCopy
{
    public static readonly string[] SettingNames =
    {
        "minimumIntensity", "maximumIntensity", "useStartingIntensityAsMinimum",
        "volumeMultiplier", "rangeFrequencyReference", "rangeSaturation",
        "attackSeconds", "decaySeconds", "smoothness", "lagIntervalSeconds",
        "offsetSeconds", "invertResponse", "enableFlickering",
        "flickerSoundSensitivity", "flickerIntensity", "flickerSaturation",
        "enableStrobe", "strobeRate", "strobeFrequencyReference", "strobeSaturation"
    };

    public sealed class Panel
    {
        private GameObject sourceObject;
        private int selectedSource;
        private string message;
        private bool succeeded;

        public void Draw(Object[] destinations, bool runtime)
        {
            EditorGUILayout.Space(8f);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Copy Values From Light Listener", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Copy all reaction settings from another Light Listener, including brightness, range, envelope, flicker and strobe. This light's target and manager stay unchanged.",
                MessageType.None);
            GameObject next = (GameObject)EditorGUILayout.ObjectField(
                "Light Listener Object", sourceObject, typeof(GameObject), true);
            if (next != sourceObject)
            {
                sourceObject = next;
                selectedSource = 0;
                message = string.Empty;
            }

            List<Object> candidates = new List<Object>();
            if (sourceObject != null)
            {
                if (runtime)
                {
                    foreach (CilboxProxy proxy in sourceObject.GetComponents<CilboxProxy>())
                        if (IsLightProxy(proxy)) candidates.Add(proxy);
                }
                else
                {
                    foreach (BeatLightListenerBase listener in sourceObject.GetComponents<BeatLightListenerBase>())
                        candidates.Add(listener);
                }
            }

            selectedSource = Mathf.Clamp(selectedSource, 0, Mathf.Max(0, candidates.Count - 1));
            if (candidates.Count > 1)
            {
                string[] labels = new string[candidates.Count];
                for (int i = 0; i < labels.Length; i++)
                {
                    string typeName = candidates[i] is CilboxProxy proxy
                        ? proxy.className : candidates[i].GetType().Name;
                    labels[i] = typeName.Replace("BeatLightListener", "Light Listener ").Trim() + " (" + (i + 1) + ")";
                }
                int nextIndex = EditorGUILayout.Popup("Source Listener", selectedSource, labels);
                if (nextIndex != selectedSource) message = string.Empty;
                selectedSource = nextIndex;
            }

            Object source = candidates.Count == 0 ? null : candidates[selectedSource];
            bool selfCopy = source != null && Array.IndexOf(destinations, source) >= 0;
            if (sourceObject != null && source == null)
                EditorGUILayout.HelpBox(runtime
                    ? "Choose an object with a live Light Listener proxy."
                    : "Choose an object with a Light Listener component.", MessageType.Warning);
            else if (selfCopy)
                EditorGUILayout.HelpBox("Choose a source that is not one of the selected destination listeners.", MessageType.Info);

            using (new EditorGUI.DisabledScope(source == null || selfCopy))
            {
                if (GUILayout.Button("Copy Values", GUILayout.Height(26f)))
                {
                    succeeded = TryCopy(source, destinations, out string error);
                    message = succeeded
                        ? "Copied all 20 reaction settings. Target and manager references were preserved."
                          + (runtime ? " Use Save Settings & Exit Play Mode to keep the copied values." : string.Empty)
                        : error;
                }
            }
            if (!string.IsNullOrEmpty(message))
                EditorGUILayout.HelpBox(message, succeeded ? MessageType.Info : MessageType.Warning);
            EditorGUILayout.EndVertical();
        }
    }

    public static bool IsLightProxy(CilboxProxy proxy)
    {
        if (proxy == null || string.IsNullOrEmpty(proxy.className)) return false;
        string name = proxy.className;
        if (name == nameof(BeatLightListener)) return true;
        const string prefix = "BeatLightListener";
        return name.Length == prefix.Length + 1 && name.StartsWith(prefix, StringComparison.Ordinal)
            && name[name.Length - 1] >= 'A' && name[name.Length - 1] <= 'H';
    }

    public static bool TryCopy(Object source, Object[] destinations, out string error)
    {
        error = string.Empty;
        if (destinations == null || destinations.Length == 0)
        {
            error = "Select a destination Light Listener.";
            return false;
        }

        // Capture every setting and preflight every destination before any write.
        // An unready proxy or missing field must not leave a partially copied setup.
        object[] values = new object[SettingNames.Length];
        if (!CheckEndpoint(source, out error)) return false;
        for (int i = 0; i < SettingNames.Length; i++)
        {
            if (!TryRead(source, SettingNames[i], out values[i], out error)) return false;
        }
        foreach (Object destination in destinations)
        {
            if (destination == source)
            {
                error = "Source and destination must be different Light Listeners.";
                return false;
            }
            if (!CheckEndpoint(destination, out error)) return false;
            for (int i = 0; i < SettingNames.Length; i++)
                if (!TryRead(destination, SettingNames[i], out object ignored, out error)) return false;
        }

        foreach (Object destination in destinations)
        {
            if (destination is CilboxProxy proxy)
            {
                for (int i = 0; i < SettingNames.Length; i++)
                    WriteProxy(proxy, SettingNames[i], values[i]);
                // Migration flag is not a user setting; retain explicit on/off.
                WriteProxy(proxy, "strobeToggleInitialized", true);
                EditorUtility.SetDirty(proxy);
            }
            else
            {
                using (SerializedObject serialized = new SerializedObject(destination))
                {
                    serialized.Update();
                    for (int i = 0; i < SettingNames.Length; i++)
                    {
                        SerializedProperty property = serialized.FindProperty(SettingNames[i]);
                        object value = values[i];
                        if (value is bool boolean) property.boolValue = boolean;
                        else if (value is float number) property.floatValue = number;
                        else property.intValue = (int)value;
                    }
                    SerializedProperty initialized = serialized.FindProperty("strobeToggleInitialized");
                    if (initialized != null) initialized.boolValue = true;
                    // SerializedObject provides Undo, scene dirtying and prefab overrides.
                    serialized.ApplyModifiedProperties();
                }
            }
        }
        return true;
    }

    private static bool CheckEndpoint(Object endpoint, out string error)
    {
        error = string.Empty;
        if (endpoint is BeatLightListenerBase) return true;
        if (endpoint is CilboxProxy proxy && IsLightProxy(proxy))
        {
            if (proxy.cls != null && proxy.cls.instanceFieldNames != null && proxy.fields != null)
                return true;
            error = "A Light Listener proxy is still loading its fields. Nothing was copied.";
            return false;
        }
        error = "Select a Light Listener, not an emission listener or another component.";
        return false;
    }

    private static bool TryRead(Object source, string name, out object value, out string error)
    {
        value = null;
        error = string.Empty;
        FieldInfo field = typeof(BeatLightListenerBase).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (field == null)
        {
            error = "Unknown setting: " + name + ". Nothing was copied.";
            return false;
        }
        if (source is CilboxProxy proxy)
        {
            int index = FindIndex(proxy, name);
            if (index < 0)
            {
                error = "A proxy is missing " + ObjectNames.NicifyVariableName(name) + ". Nothing was copied.";
                return false;
            }
            try
            {
                object raw = proxy.fields[index].AsObject();
                if (raw == null) throw new InvalidOperationException("Uninitialized value");
                if (field.FieldType == typeof(bool)) value = Convert.ToBoolean(raw);
                else if (field.FieldType == typeof(float)) value = Convert.ToSingle(raw);
                else value = Convert.ToInt32(raw);
                return true;
            }
            catch (Exception)
            {
                error = "Could not read " + ObjectNames.NicifyVariableName(name) + ". Nothing was copied.";
                return false;
            }
        }
        using (SerializedObject serialized = new SerializedObject(source))
        {
            serialized.Update();
            SerializedProperty property = serialized.FindProperty(name);
            if (property == null)
            {
                error = "Missing setting: " + name + ". Nothing was copied.";
                return false;
            }
            if (field.FieldType == typeof(bool)) value = property.boolValue;
            else if (field.FieldType == typeof(float)) value = property.floatValue;
            else value = property.intValue;
        }
        return true;
    }

    private static int FindIndex(CilboxProxy proxy, string name)
    {
        if (proxy.cls == null || proxy.cls.instanceFieldNames == null || proxy.fields == null) return -1;
        int index = Array.IndexOf(proxy.cls.instanceFieldNames, name);
        return index >= 0 && index < proxy.fields.Length ? index : -1;
    }

    private static void WriteProxy(CilboxProxy proxy, string name, object value)
    {
        int index = FindIndex(proxy, name);
        if (index < 0) return;
        StackElement element = proxy.fields[index];
        if (value is bool boolean) element.LoadBool(boolean);
        else if (value is float number) element.LoadFloat(number);
        else element.LoadInt((int)value);
        proxy.fields[index] = element;
    }
}
