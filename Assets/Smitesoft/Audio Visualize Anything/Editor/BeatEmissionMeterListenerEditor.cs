using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(BeatEmissionMeterListener)), CanEditMultipleObjects]
public sealed class BeatEmissionMeterListenerEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        EditorGUILayout.LabelField("Poiyomi Emission 1 Volume Meter", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("Five increasing meter images, plus off at silence. Low with 100% Range Saturation follows the radio bass. Each renderer has its own response.", MessageType.Info);
        EditorGUILayout.PropertyField(serializedObject.FindProperty("audioAnalyzer"), new GUIContent("Manager"));
        DrawPropertiesExcluding(serializedObject, "m_Script", "audioAnalyzer");
        serializedObject.ApplyModifiedProperties();
        if (!Application.isPlaying && GUILayout.Button("Prepare Animated Properties for Shader Locking"))
        {
            foreach (Object item in targets) Prepare((BeatEmissionMeterListener)item);
        }
    }

    public static void Prepare(BeatEmissionMeterListener listener)
    {
        var so = new SerializedObject(listener);
        var renderer = so.FindProperty("targetRenderer").objectReferenceValue as Renderer;
        if (renderer == null) renderer = listener.GetComponent<Renderer>();
        int slot = so.FindProperty("materialSlot").intValue;
        if (renderer == null || slot < 0 || slot >= renderer.sharedMaterials.Length) return;
        Material material = renderer.sharedMaterials[slot];
        if (material == null) return;
        Undo.RecordObject(material, "Prepare Meter Animated Properties");
        if (Thry.ThryEditor.ShaderOptimizer.IsMaterialLocked(material)
            && !Thry.ThryEditor.ShaderOptimizer.UnlockMaterials(new[] { material }, Thry.ThryEditor.ShaderOptimizer.ProgressBar.None))
            return;
        foreach (MaterialProperty property in MaterialEditor.GetMaterialProperties(new Object[] { material }))
        {
            if (property.name == "_EmissionMap1" || property.name == "_EmissionStrength1")
                Thry.ThryEditor.ShaderOptimizer.SetAnimatedTag(property, "1");
        }
        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssetIfDirty(material);
    }
}
