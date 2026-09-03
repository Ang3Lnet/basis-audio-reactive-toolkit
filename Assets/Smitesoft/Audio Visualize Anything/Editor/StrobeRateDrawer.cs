using UnityEditor;
using UnityEngine;

[CustomPropertyDrawer(typeof(StrobeRateAttribute))]
public sealed class StrobeRateDrawer : PropertyDrawer
{
    private static readonly string[] RateLabels =
    {
        "1/16",
        "1/8",
        "1/4",
        "1/2",
        "1/1"
    };

    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        EditorGUI.BeginProperty(position, label, property);

        int currentValue = Mathf.Clamp(property.intValue, 1, RateLabels.Length);
        GUIContent mappedLabel = new GUIContent(
            $"{label.text} ({RateLabels[currentValue - 1]} sec)",
            label.tooltip);
        property.intValue = EditorGUI.IntSlider(
            position,
            mappedLabel,
            currentValue,
            1,
            RateLabels.Length);

        EditorGUI.EndProperty();
    }
}
