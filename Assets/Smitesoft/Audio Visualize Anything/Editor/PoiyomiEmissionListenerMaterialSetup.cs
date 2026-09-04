using System;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Prepares the exact Poiyomi material slot driven by an emission listener.
/// This stays in an Editor assembly so the portable CILBox runtime script has
/// no dependency on Poiyomi or Thry editor-only APIs.
/// </summary>
[InitializeOnLoad]
public static class PoiyomiEmissionListenerMaterialSetup
{
    private const string EmissionStrength0 = "_EmissionStrength";
    private const string EmissionStrength1 = "_EmissionStrength1";

    static PoiyomiEmissionListenerMaterialSetup()
    {
        ObjectFactory.componentWasAdded -= OnComponentWasAdded;
        ObjectFactory.componentWasAdded += OnComponentWasAdded;
    }

    private static void OnComponentWasAdded(Component component)
    {
        if (!(component is BeatPoiyomiEmissionListener listener))
        {
            return;
        }

        int instanceId = listener.GetInstanceID();
        EditorApplication.delayCall += () =>
        {
            var delayedListener = EditorUtility.InstanceIDToObject(instanceId)
                as BeatPoiyomiEmissionListener;
            if (delayedListener != null)
            {
                Prepare(delayedListener, true);
            }
        };
    }

    public static bool Prepare(BeatPoiyomiEmissionListener listener, bool logResult)
    {
        if (listener == null || Application.isPlaying)
        {
            return false;
        }

        SerializedObject listenerObject = new SerializedObject(listener);
        SerializedProperty rendererProperty = listenerObject.FindProperty("targetRenderer");
        SerializedProperty slotProperty = listenerObject.FindProperty("materialSlot");
        if (rendererProperty == null || slotProperty == null)
        {
            return false;
        }

        Renderer targetRenderer = rendererProperty.objectReferenceValue as Renderer;
        if (targetRenderer == null)
        {
            targetRenderer = listener.GetComponent<Renderer>();
            if (targetRenderer != null)
            {
                rendererProperty.objectReferenceValue = targetRenderer;
                listenerObject.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(listener);
            }
        }

        if (targetRenderer == null)
        {
            if (logResult)
            {
                Debug.LogWarning(
                    $"Poiyomi emission setup skipped on '{listener.name}': no target Renderer is assigned.",
                    listener);
            }
            return false;
        }

        int materialSlot = slotProperty.intValue;
        Material[] materials = targetRenderer.sharedMaterials;
        if (materialSlot < 0 || materialSlot >= materials.Length || materials[materialSlot] == null)
        {
            if (logResult)
            {
                Debug.LogWarning(
                    $"Poiyomi emission setup skipped on '{listener.name}': material slot {materialSlot} is empty or out of range.",
                    listener);
            }
            return false;
        }

        Material material = materials[materialSlot];
        bool wasLocked = Thry.ThryEditor.ShaderOptimizer.IsMaterialLocked(material);
        bool isPoiyomi = wasLocked ||
            (material.shader != null &&
             Thry.ThryEditor.ShaderOptimizer.IsShaderUsingThryOptimizer(material.shader));
        if (!isPoiyomi)
        {
            if (logResult)
            {
                Debug.LogWarning(
                    $"Poiyomi emission setup skipped on '{listener.name}': material '{material.name}' is not a Poiyomi/Thry-optimizer material.",
                    listener);
            }
            return false;
        }

        bool changed = false;
        Undo.RecordObject(material, "Prepare Poiyomi Emission Listener Material");

        if (wasLocked)
        {
            bool unlocked = Thry.ThryEditor.ShaderOptimizer.UnlockMaterials(
                new[] { material },
                Thry.ThryEditor.ShaderOptimizer.ProgressBar.None);
            if (!unlocked)
            {
                Debug.LogWarning(
                    $"Poiyomi emission setup could not unlock material '{material.name}'.",
                    listener);
                return false;
            }
            changed = true;
        }

        MaterialProperty[] properties = MaterialEditor.GetMaterialProperties(
            new UnityEngine.Object[] { material });
        bool foundStrength0 = false;
        bool foundStrength1 = false;

        for (int index = 0; index < properties.Length; index++)
        {
            MaterialProperty property = properties[index];
            if (property.name == EmissionStrength0)
            {
                foundStrength0 = true;
                changed |= MarkAnimated(material, property);
            }
            else if (property.name == EmissionStrength1)
            {
                foundStrength1 = true;
                changed |= MarkAnimated(material, property);
            }
        }

        if (!foundStrength0 || !foundStrength1)
        {
            Debug.LogWarning(
                $"Poiyomi emission setup on '{material.name}' could not find " +
                $"{(!foundStrength0 ? EmissionStrength0 : string.Empty)}" +
                $"{(!foundStrength0 && !foundStrength1 ? " and " : string.Empty)}" +
                $"{(!foundStrength1 ? EmissionStrength1 : string.Empty)}.",
                listener);
        }

        if (changed)
        {
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            if (logResult)
            {
                Debug.Log(
                    $"Prepared Poiyomi material '{material.name}' for audio-reactive emission: " +
                    "unlocked and marked Emission 0/1 Strength as Animated (when locked).",
                    listener);
            }
        }

        return changed;
    }

    private static bool MarkAnimated(Material material, MaterialProperty property)
    {
        if (Thry.ThryEditor.ShaderOptimizer.GetAnimatedTag(material, property.name) == "1")
        {
            return false;
        }

        Thry.ThryEditor.ShaderOptimizer.SetAnimatedTag(property, "1");
        return true;
    }
}
