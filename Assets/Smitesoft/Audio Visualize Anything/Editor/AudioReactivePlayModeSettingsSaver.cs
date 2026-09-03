using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Cilbox;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>
/// Transfers editable values from a live Basis CILBox proxy back to the
/// authoring MonoBehaviour after Unity restores the scene on leaving Play Mode.
/// SessionState keeps the snapshot alive across the Play Mode domain reload.
/// </summary>
[InitializeOnLoad]
internal static class AudioReactivePlayModeSettingsSaver
{
    private const string PendingSnapshotKey = "AudioReactive.PlayModeSettings.Pending.v1";
    private static string finalSaveScenePath;

    [Serializable]
    private sealed class PendingSnapshot
    {
        public string scenePath;
        public string hierarchyIndexPath;
        public string componentTypeName;
        public int componentIndex;
        public List<FieldSnapshot> fields = new List<FieldSnapshot>();
    }

    [Serializable]
    private sealed class FieldSnapshot
    {
        public string name;
        public string kind;
        public string value;
        public ObjectReferenceSnapshot objectReference;
    }

    [Serializable]
    private sealed class ObjectReferenceSnapshot
    {
        public bool isNull;
        public bool isAsset;
        public bool isGameObject;
        public string globalObjectId;
        public string scenePath;
        public string hierarchyIndexPath;
        public string componentTypeName;
        public int componentIndex;
    }

    static AudioReactivePlayModeSettingsSaver()
    {
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        EditorApplication.update -= ApplyPendingSnapshotWhenReady;
        EditorApplication.update += ApplyPendingSnapshotWhenReady;
    }

    public static bool CaptureAndExit(
        CilboxProxy proxy,
        Type originalType,
        IList<FieldInfo> settingsFields,
        out string error)
    {
        error = string.Empty;
        if (!EditorApplication.isPlaying)
        {
            error = "This button is only available while Play Mode is running.";
            return false;
        }

        if (proxy == null || proxy.cls == null || proxy.fields == null)
        {
            error = "The CILBox proxy has not finished loading.";
            return false;
        }

        if (!IsProxyCompatible(proxy, settingsFields))
        {
            error = "This is an uninitialized duplicate CILBox proxy. Select the populated proxy for this listener and try again.";
            return false;
        }

        Scene scene = proxy.gameObject.scene;
        if (!scene.IsValid() || string.IsNullOrEmpty(scene.path))
        {
            error = "The proxy is not part of a saved scene, so its authoring component cannot be found safely.";
            return false;
        }

        PendingSnapshot snapshot = new PendingSnapshot
        {
            scenePath = scene.path,
            hierarchyIndexPath = BuildHierarchyIndexPath(proxy.transform),
            componentTypeName = originalType.AssemblyQualifiedName,
            componentIndex = FindProxyComponentIndex(proxy, settingsFields)
        };

        for (int i = 0; i < settingsFields.Count; i++)
        {
            FieldInfo field = settingsFields[i];
            int proxyFieldIndex = FindProxyFieldIndex(proxy, field.Name);
            if (proxyFieldIndex < 0 || proxyFieldIndex >= proxy.fields.Length)
            {
                continue;
            }

            object runtimeValue;
            try
            {
                runtimeValue = proxy.fields[proxyFieldIndex].AsObject();
            }
            catch
            {
                continue;
            }

            FieldSnapshot captured = CaptureField(field, runtimeValue);
            if (captured != null)
            {
                snapshot.fields.Add(captured);
            }
        }

        if (snapshot.fields.Count == 0)
        {
            error = "No editable proxy settings could be captured.";
            return false;
        }

        SessionState.SetString(PendingSnapshotKey, JsonUtility.ToJson(snapshot));
        EditorApplication.isPlaying = false;
        return true;
    }

    private static FieldSnapshot CaptureField(FieldInfo field, object runtimeValue)
    {
        Type fieldType = field.FieldType;
        FieldSnapshot result = new FieldSnapshot { name = field.Name };

        try
        {
            if (fieldType == typeof(bool))
            {
                result.kind = "bool";
                result.value = Convert.ToBoolean(runtimeValue, CultureInfo.InvariantCulture) ? "1" : "0";
                return result;
            }

            if (fieldType == typeof(int) || fieldType.IsEnum)
            {
                result.kind = "int";
                result.value = Convert.ToInt32(runtimeValue, CultureInfo.InvariantCulture)
                    .ToString(CultureInfo.InvariantCulture);
                return result;
            }

            if (fieldType == typeof(float))
            {
                result.kind = "float";
                result.value = Convert.ToSingle(runtimeValue, CultureInfo.InvariantCulture)
                    .ToString("R", CultureInfo.InvariantCulture);
                return result;
            }

            if (fieldType == typeof(string))
            {
                result.kind = "string";
                result.value = runtimeValue as string ?? string.Empty;
                return result;
            }

            if (typeof(Object).IsAssignableFrom(fieldType))
            {
                result.kind = "object";
                result.objectReference = CaptureObjectReference(runtimeValue as Object);
                return result;
            }
        }
        catch
        {
            return null;
        }

        return null;
    }

    private static ObjectReferenceSnapshot CaptureObjectReference(Object value)
    {
        ObjectReferenceSnapshot result = new ObjectReferenceSnapshot();
        if (value == null)
        {
            result.isNull = true;
            return result;
        }

        if (EditorUtility.IsPersistent(value))
        {
            result.isAsset = true;
            result.globalObjectId = GlobalObjectId.GetGlobalObjectIdSlow(value).ToString();
            return result;
        }

        GameObject targetObject;
        Component component = value as Component;
        if (value is GameObject gameObject)
        {
            targetObject = gameObject;
            result.isGameObject = true;
        }
        else if (component != null)
        {
            targetObject = component.gameObject;
            result.componentTypeName = component.GetType().AssemblyQualifiedName;
            result.componentIndex = FindComponentIndex(component);
        }
        else
        {
            result.isNull = true;
            return result;
        }

        Scene scene = targetObject.scene;
        if (!scene.IsValid() || string.IsNullOrEmpty(scene.path))
        {
            result.isNull = true;
            return result;
        }

        result.scenePath = scene.path;
        result.hierarchyIndexPath = BuildHierarchyIndexPath(targetObject.transform);
        return result;
    }

    private static void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredEditMode)
        {
            ApplyPendingSnapshotWhenReady();
        }
    }

    private static void ApplyPendingSnapshotWhenReady()
    {
        if (!EditorApplication.isPlayingOrWillChangePlaymode && !string.IsNullOrEmpty(finalSaveScenePath))
        {
            Scene finalSaveScene = SceneManager.GetSceneByPath(finalSaveScenePath);
            finalSaveScenePath = string.Empty;
            if (finalSaveScene.IsValid() && finalSaveScene.isLoaded && finalSaveScene.isDirty)
            {
                EditorSceneManager.SaveScene(finalSaveScene);
            }
        }

        if (EditorApplication.isPlayingOrWillChangePlaymode
            || string.IsNullOrEmpty(SessionState.GetString(PendingSnapshotKey, string.Empty)))
        {
            return;
        }

        ApplyPendingSnapshot();
    }

    private static void ApplyPendingSnapshot()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            return;
        }

        string json = SessionState.GetString(PendingSnapshotKey, string.Empty);
        if (string.IsNullOrEmpty(json))
        {
            return;
        }

        PendingSnapshot snapshot = JsonUtility.FromJson<PendingSnapshot>(json);
        if (snapshot == null)
        {
            SessionState.EraseString(PendingSnapshotKey);
            Debug.LogError("Save Settings could not read its temporary Play Mode snapshot.");
            return;
        }

        Scene scene = SceneManager.GetSceneByPath(snapshot.scenePath);
        if (!scene.IsValid() || !scene.isLoaded)
        {
            Debug.LogError($"Save Settings could not find the restored scene '{snapshot.scenePath}'.");
            return;
        }

        GameObject targetObject = ResolveHierarchyObject(scene, snapshot.hierarchyIndexPath);
        Type componentType = Type.GetType(snapshot.componentTypeName);
        if (targetObject == null || componentType == null)
        {
            Debug.LogError("Save Settings could not find the restored object or component type.");
            return;
        }

        Component[] components = targetObject.GetComponents(componentType);
        if (snapshot.componentIndex < 0 || snapshot.componentIndex >= components.Length)
        {
            Debug.LogError(
                $"Save Settings could not find component #{snapshot.componentIndex + 1} of type {componentType.Name} on '{targetObject.name}'.");
            return;
        }

        Component targetComponent = components[snapshot.componentIndex];
        SessionState.EraseString(PendingSnapshotKey);
        Undo.RecordObject(targetComponent, "Apply CILBox Play Mode Settings");
        SerializedObject serializedTarget = new SerializedObject(targetComponent);
        int appliedCount = 0;

        for (int i = 0; i < snapshot.fields.Count; i++)
        {
            FieldSnapshot field = snapshot.fields[i];
            SerializedProperty property = serializedTarget.FindProperty(field.name);
            if (property != null && ApplyField(property, field))
            {
                appliedCount++;
            }
        }

        serializedTarget.ApplyModifiedProperties();
        EditorUtility.SetDirty(targetComponent);
        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeObject = targetComponent;
        EditorGUIUtility.PingObject(targetComponent);
        SceneView.RepaintAll();
        bool saved = EditorSceneManager.SaveScene(scene);
        finalSaveScenePath = scene.path;

        string message = saved
            ? $"Saved {appliedCount} Play Mode settings to {componentType.Name} on '{targetObject.name}'."
            : $"Applied {appliedCount} settings to {componentType.Name}, but Unity could not save the scene.";
        Debug.Log(message, targetComponent);
        if (SceneView.lastActiveSceneView != null)
        {
            SceneView.lastActiveSceneView.ShowNotification(new GUIContent(message), 3f);
        }
    }

    private static bool ApplyField(SerializedProperty property, FieldSnapshot field)
    {
        try
        {
            switch (field.kind)
            {
                case "bool":
                    property.boolValue = field.value == "1";
                    return true;
                case "int":
                    property.intValue = int.Parse(field.value, CultureInfo.InvariantCulture);
                    return true;
                case "float":
                    property.floatValue = float.Parse(field.value, CultureInfo.InvariantCulture);
                    return true;
                case "string":
                    property.stringValue = field.value ?? string.Empty;
                    return true;
                case "object":
                    Object resolved = ResolveObjectReference(field.objectReference);
                    if (field.objectReference != null && (field.objectReference.isNull || resolved != null))
                    {
                        property.objectReferenceValue = resolved;
                        return true;
                    }

                    return false;
                default:
                    return false;
            }
        }
        catch
        {
            return false;
        }
    }

    private static Object ResolveObjectReference(ObjectReferenceSnapshot reference)
    {
        if (reference == null || reference.isNull)
        {
            return null;
        }

        if (reference.isAsset)
        {
            return GlobalObjectId.TryParse(reference.globalObjectId, out GlobalObjectId objectId)
                ? GlobalObjectId.GlobalObjectIdentifierToObjectSlow(objectId)
                : null;
        }

        Scene scene = SceneManager.GetSceneByPath(reference.scenePath);
        GameObject targetObject = ResolveHierarchyObject(scene, reference.hierarchyIndexPath);
        if (targetObject == null || reference.isGameObject)
        {
            return targetObject;
        }

        Type componentType = Type.GetType(reference.componentTypeName);
        if (componentType == null)
        {
            return null;
        }

        Component[] components = targetObject.GetComponents(componentType);
        return reference.componentIndex >= 0 && reference.componentIndex < components.Length
            ? components[reference.componentIndex]
            : null;
    }

    private static GameObject ResolveHierarchyObject(Scene scene, string hierarchyIndexPath)
    {
        if (!scene.IsValid() || !scene.isLoaded || string.IsNullOrEmpty(hierarchyIndexPath))
        {
            return null;
        }

        string[] segments = hierarchyIndexPath.Split('/');
        if (!int.TryParse(segments[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int rootIndex))
        {
            return null;
        }

        GameObject[] roots = scene.GetRootGameObjects();
        if (rootIndex < 0 || rootIndex >= roots.Length)
        {
            return null;
        }

        Transform current = roots[rootIndex].transform;
        for (int i = 1; i < segments.Length; i++)
        {
            if (!int.TryParse(segments[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out int childIndex)
                || childIndex < 0
                || childIndex >= current.childCount)
            {
                return null;
            }

            current = current.GetChild(childIndex);
        }

        return current.gameObject;
    }

    private static string BuildHierarchyIndexPath(Transform target)
    {
        List<string> indices = new List<string>();
        for (Transform current = target; current != null; current = current.parent)
        {
            indices.Add(current.GetSiblingIndex().ToString(CultureInfo.InvariantCulture));
        }

        indices.Reverse();
        return string.Join("/", indices);
    }

    private static int FindProxyComponentIndex(CilboxProxy proxy, IList<FieldInfo> settingsFields)
    {
        CilboxProxy[] proxies = proxy.gameObject.GetComponents<CilboxProxy>();
        int matchingIndex = 0;
        for (int i = 0; i < proxies.Length; i++)
        {
            if (proxies[i].className != proxy.className || !IsProxyCompatible(proxies[i], settingsFields))
            {
                continue;
            }

            if (proxies[i] == proxy)
            {
                return matchingIndex;
            }

            matchingIndex++;
        }

        return 0;
    }

    private static bool IsProxyCompatible(CilboxProxy proxy, IList<FieldInfo> settingsFields)
    {
        if (proxy == null || proxy.cls == null || proxy.fields == null)
        {
            return false;
        }

        int checkedFields = 0;
        for (int i = 0; i < settingsFields.Count; i++)
        {
            FieldInfo field = settingsFields[i];
            int proxyFieldIndex = FindProxyFieldIndex(proxy, field.Name);
            if (proxyFieldIndex < 0 || proxyFieldIndex >= proxy.fields.Length)
            {
                continue;
            }

            object value;
            try
            {
                value = proxy.fields[proxyFieldIndex].AsObject();
            }
            catch
            {
                return false;
            }

            Type fieldType = field.FieldType;
            if (fieldType == typeof(bool) && !(value is bool)) return false;
            if ((fieldType == typeof(int) || fieldType.IsEnum) && !(value is int)) return false;
            if (fieldType == typeof(float) && !(value is float)) return false;
            if (fieldType == typeof(string) && value != null && !(value is string)) return false;
            if (typeof(Object).IsAssignableFrom(fieldType) && value != null && !(value is Object)) return false;
            checkedFields++;
        }

        return checkedFields > 0;
    }

    private static int FindComponentIndex(Component component)
    {
        Component[] components = component.gameObject.GetComponents(component.GetType());
        for (int i = 0; i < components.Length; i++)
        {
            if (components[i] == component)
            {
                return i;
            }
        }

        return 0;
    }

    private static int FindProxyFieldIndex(CilboxProxy proxy, string fieldName)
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
}
