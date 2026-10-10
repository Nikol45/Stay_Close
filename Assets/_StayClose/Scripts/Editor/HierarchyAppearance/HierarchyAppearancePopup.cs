using System.Linq;
using UnityEditor;
using UnityEngine;

namespace StayClose.EditorTools.HierarchyAppearance
{
    internal sealed class HierarchyAppearancePopup : PopupWindowContent
    {
        private const int Unset = -2;
        private readonly GameObject[] targets;
        private int selectedColor = Unset;
        private int selectedIcon = Unset;
        private int lastColor = Unset;
        private int lastIcon = Unset;
        private bool recursiveColor;
        private GUIStyle resetStyle;

        internal HierarchyAppearancePopup(GameObject[] targets)
        {
            this.targets = targets.Where(go => go != null).Distinct().ToArray();
            HierarchyAppearanceStore.instance.Rebuild();
            RefreshSelection();
        }

        public override Vector2 GetWindowSize() => new Vector2(340, 226);

        public override void OnOpen()
        {
            editorWindow.wantsMouseMove = true;
            Undo.undoRedoPerformed += OnUndoRedo;
        }

        public override void OnClose() => Undo.undoRedoPerformed -= OnUndoRedo;

        private void OnUndoRedo()
        {
            // Undo changes the saved selection, and starts a fresh click sequence in both palettes.
            HierarchyAppearanceStore.instance.Rebuild();
            RefreshSelection();
            lastColor = lastIcon = Unset;
            recursiveColor = false;
            editorWindow.Repaint();
        }

        public override void OnGUI(Rect rect)
        {
            if (resetStyle == null)
                resetStyle = new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleCenter, fontSize = 19 };
            if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape)
            { editorWindow.Close(); GUIUtility.ExitGUI(); }

            using (new EditorGUI.DisabledScope(BlockReason() != null))
            {
                DrawReset(new Rect(10, 10, 20, 20), true);
                for (var i = 0; i < HierarchyAppearancePalette.Colors.Length; i++)
                {
                    var cell = new Rect(35 + i * 25, 10, 20, 20);
                    if (GUI.Button(cell, GUIContent.none, GUIStyle.none)) ChooseColor(i);
                    if (Event.current.type != EventType.Repaint) continue;
                    var color = HierarchyAppearancePalette.Colors[i];
                    EditorGUI.DrawRect(new Rect(cell.x + 3, cell.y + 3, 14, 14), color);
                    DrawFrame(cell, selectedColor == i, recursiveColor);
                }

                if (Event.current.type == EventType.Repaint)
                    EditorGUI.DrawRect(new Rect(10, 39, 320, 1), new Color(.5f, .5f, .5f, .18f));
                DrawReset(new Rect(10, 52, 24, 26), false);
                for (var i = 0; i < HierarchyAppearancePalette.Icons.Length; i++)
                {
                    var icon = HierarchyAppearancePalette.Icons[i];
                    var cell = new Rect(44 + (i % 8) * 35, 50 + (i / 8) * 34, 30, 30);
                    if (GUI.Button(cell, GUIContent.none, GUIStyle.none)) ChooseIcon(i);
                    if (Event.current.type != EventType.Repaint) continue;
                    if (cell.Contains(Event.current.mousePosition))
                        EditorGUI.DrawRect(cell, new Color(.5f, .5f, .5f, .13f));
                    GUI.DrawTexture(new Rect(cell.x + 5, cell.y + 5, 20, 20), HierarchyAppearancePalette.Texture(icon.key), ScaleMode.ScaleToFit);
                    DrawFrame(cell, selectedIcon == i, false);
                }
            }
            if (Event.current.type == EventType.MouseMove) editorWindow.Repaint();
        }

        private void DrawReset(Rect cell, bool color)
        {
            if (GUI.Button(cell, new GUIContent("×"), resetStyle))
            {
                if (color) ChooseColor(-1);
                else ChooseIcon(-1);
            }
            if (Event.current.type == EventType.Repaint)
                DrawFrame(cell, (color ? selectedColor : selectedIcon) == -1, color && recursiveColor);
        }

        private void ChooseColor(int choice)
        {
            var recursive = lastColor == choice;
            var reset = recursive && recursiveColor;
            var patch = new AppearancePatch
            {
                changeColor = true,
                hasColor = !reset && choice >= 0,
                color = !reset && choice >= 0 ? HierarchyAppearancePalette.Colors[choice] : default
            };
            if (!Apply(patch, recursive)) return;
            selectedColor = reset ? -1 : choice;
            lastColor = reset ? Unset : choice;
            recursiveColor = recursive && !reset;
        }

        private void ChooseIcon(int choice)
        {
            var reset = choice < 0 || lastIcon == choice;
            var patch = new AppearancePatch { changeIcon = true, icon = !reset && choice >= 0 ? HierarchyAppearancePalette.Icons[choice].key : null };
            if (!Apply(patch, false)) return;
            selectedIcon = reset ? -1 : choice;
            lastIcon = reset ? Unset : choice;
        }

        private bool Apply(AppearancePatch patch, bool recursive)
        {
            var success = HierarchyAppearanceStore.instance.Apply(targets, recursive, patch, out var error);
            if (!success && error != null) Debug.LogWarning("Hierarchy Appearance: " + error);
            editorWindow.Repaint();
            return success; // Keep the popup open; PopupWindow closes naturally on outside clicks.
        }

        private void RefreshSelection()
        {
            selectedColor = selectedIcon = Unset;
            if (targets.Length == 0 || targets.Any(go => go == null)) return;
            var store = HierarchyAppearanceStore.instance;
            var first = store.Get(targets[0]);
            var hasColor = first != null && first.hasColor;
            var icon = first?.icon ?? "";
            var sameColor = true;
            var sameIcon = true;
            foreach (var target in targets)
            {
                var entry = store.Get(target);
                var otherHasColor = entry != null && entry.hasColor;
                if (hasColor != otherHasColor || (hasColor && entry.color != first.color)) sameColor = false;
                if ((entry?.icon ?? "") != icon) sameIcon = false;
            }
            if (sameColor)
            {
                if (!hasColor) selectedColor = -1;
                else
                    for (var i = 0; i < HierarchyAppearancePalette.Colors.Length; i++)
                        if (SameRgb(first.color, HierarchyAppearancePalette.Colors[i])) { selectedColor = i; break; }
            }
            if (sameIcon)
            {
                if (string.IsNullOrEmpty(icon)) selectedIcon = -1;
                else
                    for (var i = 0; i < HierarchyAppearancePalette.Icons.Length; i++)
                        if (icon == HierarchyAppearancePalette.Icons[i].key) { selectedIcon = i; break; }
            }
        }

        private string BlockReason()
        {
            foreach (var target in targets)
            {
                var reason = HierarchyAppearanceStore.CannotEdit(target);
                if (reason != null) return reason;
            }
            return targets.Length == 0 ? "Vyberte objekt v scéne." : null;
        }

        private static void DrawFrame(Rect cell, bool selected, bool recursive)
        {
            if (!selected) return;
            var color = EditorGUIUtility.isProSkin ? new Color(.72f, .84f, 1) : new Color(.16f, .36f, .63f);
            Outline(cell, color);
            if (recursive) Outline(new Rect(cell.x + 2, cell.y + 2, cell.width - 4, cell.height - 4), color);
        }

        private static void Outline(Rect rect, Color color)
        {
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, 1), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - 1, rect.width, 1), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, 1, rect.height), color);
            EditorGUI.DrawRect(new Rect(rect.xMax - 1, rect.y, 1, rect.height), color);
        }

        private static bool SameRgb(Color a, Color b) => Mathf.Abs(a.r - b.r) < .005f && Mathf.Abs(a.g - b.g) < .005f && Mathf.Abs(a.b - b.b) < .005f;
    }
}
