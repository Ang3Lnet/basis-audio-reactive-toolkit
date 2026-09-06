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
    private const string PendingSnapshotKey = "AudioReactive.PlayModeSettings.Pending.v2";
    private const string PendingRestoreDeadlineKey = "AudioReactive.PlayModeSettings.RestoreDeadline.v1";
    private const double RestoreGracePeriodSeconds = 15d;
    private static readonly HashSet<string> FinalSaveScenePaths = new HashSet<string>();

    [Serializable]
    private sealed class PendingSnapshotBatch
    {
        public List<PendingSnapshot> snapshots = new List<PendingSnapshot>();
    }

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

    private sealed class StagedSnapshot
    {
        public PendingSnapshot snapshot;
        public Component targetComponent;
        public SerializedObject serializedTarget;
        public Scene scene;
        public int appliedCount;
    }

    static AudioReactivePlayModeSettingsSaver()
    {
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        EditorApplication.update -= ApplyPendingSnapshotWhenReady;
        EditorApplication.update += ApplyPendingSnapshotWhenReady;
    }

    public static bool CaptureAndExit(
        IList<CilboxProxy> proxies,
        IList<Type> originalTypes,
        IList<IList<FieldInfo>> settingsFieldsByProxy,
        out string error)
    {
        error = string.Empty;
        if (!EditorApplication.isPlaying)
        {
            error = "This button is only available while Play Mode is running.";
            return false;
        }

        if (proxies == null || originalTypes == null || settingsFieldsByProxy == null
            || proxies.Count == 0
            || proxies.Count != originalTypes.Count
            || proxies.Count != settingsFieldsByProxy.Count)
        {
            error = "The batch save request is incomplete.";
            return false;
        }

        PendingSnapshotBatch batch = new PendingSnapshotBatch();
        HashSet<int> capturedProxyIds = new HashSet<int>();
        for (int i = 0; i < proxies.Count; i++)
        {
            CilboxProxy proxy = proxies[i];
            if (proxy == null || !capturedProxyIds.Add(proxy.GetInstanceID()))
            {
                continue;
            }

            if (!TryCaptureSnapshot(
                    proxy,
                    originalTypes[i],
                    settingsFieldsByProxy[i],
                    out PendingSnapshot snapshot,
                    out error))
            {
                return false;
            }

            batch.snapshots.Add(snapshot);
        }

        if (batch.snapshots.Count == 0)
        {
            error = "No audio-reactive modules were selected for saving.";
            return false;
        }

        SessionState.SetString(PendingSnapshotKey, JsonUtility.ToJson(batch));
        SessionState.SetString(
            PendingRestoreDeadlineKey,
            DateTime.UtcNow.AddSeconds(RestoreGracePeriodSeconds).Ticks.ToString(CultureInfo.InvariantCulture));
        EditorApplication.isPlaying = false;
        return true;
    }

    private static bool TryCaptureSnapshot(
        CilboxProxy proxy,
        Type originalType,
        IList<FieldInfo> settingsFields,
        out PendingSnapshot snapshot,
        out string error)
    {
        snapshot = null;
        error = string.Empty;
        string moduleName = proxy == null
            ? "Unknown module"
            : $"{proxy.className} on '{proxy.gameObject.name}'";

        if (proxy == null || proxy.cls == null || proxy.fields == null)
        {
            error = $"{moduleName} has not finished loading its CILBox fields.";
            return false;
        }

        if (originalType == null || settingsFields == null || settingsFields.Count == 0)
        {
            error = $"{moduleName} does not have a matching authoring component or editable field list.";
            return false;
        }

        if (!IsProxyCompatible(proxy, settingsFields))
        {
            error = $"{moduleName} is not fully initialized with every current editable field. Wait for it to finish loading, or re-enter Play Mode, then try again.";
            return false;
        }

        Scene scene = proxy.gameObject.scene;
        if (!scene.IsValid() || string.IsNullOrEmpty(scene.path))
        {
            error = $"{moduleName} is not part of a saved scene, so its authoring component cannot be found safely.";
            return false;
        }

        snapshot = new PendingSnapshot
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
                error = $"{moduleName} is missing the editable field '{field.Name}', so no settings were saved.";
                return false;
            }

            object runtimeValue;
            try
            {
                runtimeValue = proxy.fields[proxyFieldIndex].AsObject();
            }
            catch
            {
                error = $"{moduleName} could not read '{field.Name}', so no settings were saved.";
                return false;
            }

            FieldSnapshot captured = CaptureField(field, runtimeValue);
            if (captured == null)
            {
                error = $"{moduleName} uses an unsupported value type for '{field.Name}', so no settings were saved.";
                return false;
            }

            snapshot.fields.Add(captured);
        }

        if (snapshot.fields.Count == 0)
        {
            error = $"No editable settings could be captured from {moduleName}.";
            return false;
        }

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
        if (!EditorApplication.isPlayingOrWillChangePlaymode && FinalSaveScenePaths.Count > 0)
        {
            List<string> paths = new List<string>(FinalSaveScenePaths);
            FinalSaveScenePaths.Clear();
            for (int i = 0; i < paths.Count; i++)
            {
                Scene finalSaveScene = SceneManager.GetSceneByPath(paths[i]);
                if (finalSaveScene.IsValid() && finalSaveScene.isLoaded && finalSaveScene.isDirty)
                {
                    EditorSceneManager.SaveScene(finalSaveScene);
                }
            }
        }

        if (EditorApplication.isPlayingOrWillChangePlaymode
            || string.IsNullOrEmpty(SessionState.GetString(PendingSnapshotKey, string.Empty)))
        {
            return;
        }

        ApplyPendingSnapshotBatch();
    }

    private static void ApplyPendingSnapshotBatch()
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

        PendingSnapshotBatch batch = JsonUtility.FromJson<PendingSnapshotBatch>(json);
        if (batch == null || batch.snapshots == null || batch.snapshots.Count == 0)
        {
            ClearPendingSnapshot();
            Debug.LogError("Save Settings could not read its temporary Play Mode snapshot batch.");
            return;
        }

        List<StagedSnapshot> staged = new List<StagedSnapshot>(batch.snapshots.Count);
        for (int snapshotIndex = 0; snapshotIndex < batch.snapshots.Count; snapshotIndex++)
        {
            PendingSnapshot snapshot = batch.snapshots[snapshotIndex];
            Scene scene = SceneManager.GetSceneByPath(snapshot.scenePath);
            if (!scene.IsValid() || !scene.isLoaded)
            {
                DiscardStagedChanges(staged);
                if (CanRetryPendingRestore())
                {
                    return;
                }

                FailPendingBatch(
                    "Save Settings timed out waiting for Unity to restore the scene after Play Mode. No Play Mode settings were applied.");
                return;
            }

            GameObject targetObject = ResolveHierarchyObject(scene, snapshot.hierarchyIndexPath);
            Type componentType = Type.GetType(snapshot.componentTypeName);
            if (componentType == null)
            {
                DiscardStagedChanges(staged);
                FailPendingBatch(
                    "Save Settings could not resolve one of the captured component types. No Play Mode settings were applied.");
                return;
            }

            if (targetObject == null)
            {
                DiscardStagedChanges(staged);
                if (CanRetryPendingRestore())
                {
                    return;
                }

                FailPendingBatch(
                    "Save Settings timed out waiting for Unity to restore one of the captured objects. No Play Mode settings were applied.");
                return;
            }

            Component[] components = targetObject.GetComponents(componentType);
            if (snapshot.componentIndex < 0 || snapshot.componentIndex >= components.Length)
            {
                DiscardStagedChanges(staged);
                if (CanRetryPendingRestore())
                {
                    return;
                }

                FailPendingBatch(
                    $"Save Settings timed out waiting for component #{snapshot.componentIndex + 1} of type {componentType.Name} on '{targetObject.name}'. No Play Mode settings were applied.");
                return;
            }

            Component targetComponent = components[snapshot.componentIndex];
            SerializedObject serializedTarget = new SerializedObject(targetComponent);
            serializedTarget.Update();
            StagedSnapshot stagedSnapshot = new StagedSnapshot
            {
                snapshot = snapshot,
                targetComponent = targetComponent,
                serializedTarget = serializedTarget,
                scene = scene
            };

            for (int fieldIndex = 0; fieldIndex < snapshot.fields.Count; fieldIndex++)
            {
                FieldSnapshot field = snapshot.fields[fieldIndex];
                SerializedProperty property = serializedTarget.FindProperty(field.name);
                if (property == null || !ApplyField(property, field))
                {
                    serializedTarget.Update();
                    DiscardStagedChanges(staged);
                    FailPendingBatch(
                        $"Save Settings could not restore '{field.name}' on {componentType.Name} at '{targetObject.name}'. No Play Mode settings were applied.");
                    return;
                }

                stagedSnapshot.appliedCount++;
            }

            staged.Add(stagedSnapshot);
        }

        Object[] undoTargets = new Object[staged.Count];
        for (int i = 0; i < staged.Count; i++)
        {
            undoTargets[i] = staged[i].targetComponent;
        }

        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Apply CILBox Play Mode Settings");
        Undo.RecordObjects(undoTargets, "Apply CILBox Play Mode Settings");

        int totalAppliedFields = 0;
        HashSet<string> scenePaths = new HashSet<string>();
        for (int i = 0; i < staged.Count; i++)
        {
            StagedSnapshot item = staged[i];
            item.serializedTarget.ApplyModifiedProperties();
            EditorUtility.SetDirty(item.targetComponent);
            EditorSceneManager.MarkSceneDirty(item.scene);
            scenePaths.Add(item.scene.path);
            totalAppliedFields += item.appliedCount;
        }

        Undo.CollapseUndoOperations(undoGroup);
        ClearPendingSnapshot();
        Selection.activeObject = staged[0].targetComponent;
        EditorGUIUtility.PingObject(staged[0].targetComponent);
        SceneView.RepaintAll();

        bool allSaved = true;
        foreach (string scenePath in scenePaths)
        {
            Scene scene = SceneManager.GetSceneByPath(scenePath);
            allSaved &= scene.IsValid() && scene.isLoaded && EditorSceneManager.SaveScene(scene);
            FinalSaveScenePaths.Add(scenePath);
        }

        string message = allSaved
            ? $"Saved {totalAppliedFields} Play Mode settings across {staged.Count} audio-reactive module{(staged.Count == 1 ? string.Empty : "s")}."
            : $"Applied {totalAppliedFields} settings across {staged.Count} modules, but Unity could not save every scene.";
        Debug.Log(message, staged[0].targetComponent);
        if (SceneView.lastActiveSceneView != null)
        {
            SceneView.lastActiveSceneView.ShowNotification(new GUIContent(message), 3f);
        }
    }

    private static void DiscardStagedChanges(List<StagedSnapshot> staged)
    {
        for (int i = 0; i < staged.Count; i++)
        {
            staged[i].serializedTarget.Update();
        }
    }

    private static void FailPendingBatch(string message)
    {
        ClearPendingSnapshot();
        Debug.LogError(message);
    }

    private static bool CanRetryPendingRestore()
    {
        string deadlineText = SessionState.GetString(PendingRestoreDeadlineKey, string.Empty);
        if (!long.TryParse(
                deadlineText,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out long deadlineTicks))
        {
            return false;
        }

        return DateTime.UtcNow.Ticks < deadlineTicks;
    }

    private static void ClearPendingSnapshot()
    {
        SessionState.EraseString(PendingSnapshotKey);
        SessionState.EraseString(PendingRestoreDeadlineKey);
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

        return checkedFields > 0 && checkedFields == settingsFields.Count;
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
