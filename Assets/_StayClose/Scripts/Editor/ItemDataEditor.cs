// zobrazuje cas do pokazenia iba pri potrave

using StayClose.Game.Core;
using StayClose.Game.Data;
using UnityEditor;

namespace StayClose.Editor
{
    [CustomEditor(typeof(ItemData))]
    [CanEditMultipleObjects]
    public class ItemDataEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            using (new EditorGUI.DisabledScope(true))
                EditorGUILayout.PropertyField(serializedObject.FindProperty("m_Script"));

            DrawPropertiesExcluding(serializedObject, "m_Script", "freshnessDuration");
            SerializedProperty type = serializedObject.FindProperty("type");
            if (!type.hasMultipleDifferentValues && (ItemType)type.intValue == ItemType.Food)
                EditorGUILayout.PropertyField(serializedObject.FindProperty("freshnessDuration"));

            serializedObject.ApplyModifiedProperties();
        }
    }
}
