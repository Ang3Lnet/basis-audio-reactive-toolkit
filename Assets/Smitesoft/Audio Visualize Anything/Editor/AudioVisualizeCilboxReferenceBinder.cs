using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class AudioVisualizeCilboxReferenceBinder
{
    private const string MenuPath = "Tools/Audio Visualize Anything/Bind CILBox Analyzer References";

    static AudioVisualizeCilboxReferenceBinder()
    {
        EditorSceneManager.sceneSaving -= OnSceneSaving;
        EditorSceneManager.sceneSaving += OnSceneSaving;
    }

    [MenuItem(MenuPath)]
    public static void BindActiveScene()
    {
        BindScene(SceneManager.GetActiveScene(), true);
    }

    private static void OnSceneSaving(Scene scene, string path)
    {
        BindScene(scene, false);
    }

    private static void BindScene(Scene scene, bool logResult)
    {
        if (!scene.IsValid() || !scene.isLoaded)
        {
            return;
        }

        AudioVisualizeManager analyzer = FindPrimaryAnalyzer(scene);
        if (analyzer == null)
        {
            if (logResult)
            {
                Debug.LogWarning("No AudioVisualizeManager with an assigned AudioSource was found in the active scene.");
            }
            return;
        }

        int boundCount = 0;
        GameObject[] roots = scene.GetRootGameObjects();
        for (int rootIndex = 0; rootIndex < roots.Length; rootIndex++)
        {
            MonoBehaviour[] behaviours = roots[rootIndex].GetComponentsInChildren<MonoBehaviour>(true);
            for (int behaviourIndex = 0; behaviourIndex < behaviours.Length; behaviourIndex++)
            {
                MonoBehaviour behaviour = behaviours[behaviourIndex];
                if (!NeedsAnalyzerReference(behaviour))
                {
                    continue;
                }

                SerializedObject serializedObject = new SerializedObject(behaviour);
                SerializedProperty analyzerProperty = serializedObject.FindProperty("audioAnalyzer");
                if (analyzerProperty == null || analyzerProperty.objectReferenceValue == analyzer)
                {
                    continue;
                }

                analyzerProperty.objectReferenceValue = analyzer;
                serializedObject.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(behaviour);
                boundCount++;
            }
        }

        if (logResult)
        {
            Debug.Log("Bound the primary AudioVisualizeManager to " + boundCount + " CILBox listener component(s).");
        }
    }

    private static AudioVisualizeManager FindPrimaryAnalyzer(Scene scene)
    {
        GameObject[] roots = scene.GetRootGameObjects();
        for (int rootIndex = 0; rootIndex < roots.Length; rootIndex++)
        {
            AudioVisualizeManager[] analyzers = roots[rootIndex].GetComponentsInChildren<AudioVisualizeManager>(true);
            for (int analyzerIndex = 0; analyzerIndex < analyzers.Length; analyzerIndex++)
            {
                SerializedObject serializedObject = new SerializedObject(analyzers[analyzerIndex]);
                SerializedProperty audioSourceProperty = serializedObject.FindProperty("audioSource");
                if (audioSourceProperty != null && audioSourceProperty.objectReferenceValue != null)
                {
                    return analyzers[analyzerIndex];
                }
            }
        }

        return null;
    }

    private static bool NeedsAnalyzerReference(MonoBehaviour behaviour)
    {
        return behaviour is BeatLightListenerBase
            || behaviour is BeatScaleListenerBass
            || behaviour is BeatPoiyomiEmissionListener
            || behaviour is BeatEmissionMeterListener
            || behaviour is BeatListenerA
            || behaviour is BeatListenerB
            || behaviour is BeatListenerC;
    }
}
