using System.Collections.Generic;
using StayClose.Game.Data;
using UnityEditor;

namespace StayClose.Editor
{
    [CustomEditor(typeof(PreyData))]
    [CanEditMultipleObjects]
    internal sealed class PreyDataEditor : UnityEditor.Editor
    {
        private static readonly string[] WaterEscape =
        {
            "frogCalmHopDistance", "frogCalmHopDuration", "frogCalmHopHeight",
            "frogFleeHopDistance", "frogFleeHopHeight", "frogFleeHopPause", "waterShoreOffset",
            "waterJumpDistance", "waterJumpDuration", "waterJumpHeight", "waterHideDuration", "waterReturnSafetyRadius"
        };

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            SerializedProperty escape = serializedObject.FindProperty("escapeMode");
            var mode = (PreyEscapeMode)escape.intValue;
            bool mixed = escape.hasMultipleDifferentValues;
            var hidden = new List<string> { "m_Script" };

            if (mixed || mode != PreyEscapeMode.Water)
                hidden.AddRange(WaterEscape);

            if (mixed || mode != PreyEscapeMode.Burrow)
                hidden.Add("burrowHideDuration");

            if (mixed || mode == PreyEscapeMode.Burrow)
            {
                hidden.Add("safeDistance");
                hidden.Add("calmDownDuration");
            }

            DrawPropertiesExcluding(serializedObject, hidden.ToArray());
            serializedObject.ApplyModifiedProperties();
        }
    }
}
