using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace StayClose.EditorTools.HierarchyAppearance
{
    [InitializeOnLoad]
    internal static class HierarchyAppearanceDrawer
    {
        private static bool queued;
        private static readonly System.Collections.Generic.HashSet<EntityId> selected = new System.Collections.Generic.HashSet<EntityId>();
        private static Texture2D palette;
        private static bool Enabled => EditorPrefs.GetBool("StayClose.HierarchyAppearance.Enabled", true);

        static HierarchyAppearanceDrawer()
        {
            EditorApplication.hierarchyWindowItemOnGUI += Draw;
            EditorApplication.hierarchyChanged += QueueRebuild;
            Selection.selectionChanged += SelectionChanged;
            EditorSceneManager.sceneOpened += (_, __) => QueueRebuild();
            EditorSceneManager.sceneClosed += _ => QueueRebuild();
            EditorSceneManager.sceneSaved += _ => HierarchyAppearanceStore.instance.Rebuild();
            Undo.undoRedoPerformed += () => { QueueRebuild(); HierarchyAppearanceStore.instance.Persist(); };
            EditorApplication.playModeStateChanged += state =>
            { if (state == PlayModeStateChange.EnteredEditMode) QueueRebuild(); };
            SelectionChanged();
            QueueRebuild();
        }

        private static void SelectionChanged()
        {
            selected.Clear();
            foreach (var id in Selection.entityIds) selected.Add(id);
            EditorApplication.RepaintHierarchyWindow();
        }

        private static void QueueRebuild()
        {
            if (queued) return;
            queued = true;
            EditorApplication.delayCall += () => { queued = false; HierarchyAppearanceStore.instance.Rebuild(); };
        }

        // convert only at this API boundary because Unity 6000.3 supplies int IDs here
        private static void Draw(int instanceId, Rect rect) => DrawItem(instanceId, rect);

        private static void DrawItem(EntityId entityId, Rect rect)
        {
            if (!Enabled || EditorApplication.isPlayingOrWillChangePlaymode) return;
            // callback rect begins at the native icon and retains the visible right edge
            // extending left inside Unity's GUI clip preserves scrolling and hierarchy indentation
            var row = new Rect(0, rect.y, rect.xMax, rect.height);
            Event current = Event.current;
            bool hovered = row.Contains(current.mousePosition);
            if (current.type == EventType.MouseMove)
            {
                if (hovered) EditorApplication.RepaintHierarchyWindow();
                return;
            }
            if (current.type != EventType.Repaint && !(hovered && current.type == EventType.MouseDown)) return;
            var target = EditorUtility.EntityIdToObject(entityId) as GameObject;
            if (target == null) return;
            var isSelected = selected.Contains(entityId);
            var entry = current.type == EventType.Repaint ? HierarchyAppearanceStore.instance.Get(target) : null;
            if (entry != null)
            {
                if (entry.hasColor)
                {
                    // translucent overlay keeps native names, foldouts, prefab colours and selection legible
                    EditorGUI.DrawRect(row, HierarchyAppearancePalette.Tint(entry.color, isSelected));
                    var accent = entry.color; accent.a = .75f;
                    EditorGUI.DrawRect(new Rect(row.x, row.y + 1, 2, row.height - 2), accent);
                }
                if (!string.IsNullOrEmpty(entry.icon))
                {
                    var iconRect = new Rect(rect.x, rect.y, 16, rect.height);
                    var background = EditorGUIUtility.isProSkin ? new Color(.22f, .22f, .22f) : new Color(.76f, .76f, .76f);
                    EditorGUI.DrawRect(iconRect, background);
                    if (isSelected)
                    {
                        var selectionStyle = GUI.skin.FindStyle("TV Selection");
                        if (selectionStyle != null) selectionStyle.Draw(iconRect, GUIContent.none, false, false, true, EditorWindow.focusedWindow != null && EditorWindow.focusedWindow.titleContent.text == "Hierarchy");
                        else EditorGUI.DrawRect(iconRect, new Color(.24f, .4f, .6f));
                    }
                    if (entry.hasColor) EditorGUI.DrawRect(iconRect, HierarchyAppearancePalette.Tint(entry.color, isSelected));
                    var old = GUI.color;
                    if (!target.activeInHierarchy) GUI.color = new Color(old.r, old.g, old.b, old.a * .5f);
                    GUI.DrawTexture(new Rect(iconRect.x, iconRect.y + (iconRect.height - 16) / 2, 16, 16), HierarchyAppearancePalette.Texture(entry.icon), ScaleMode.ScaleToFit);
                    GUI.color = old;
                }
            }
            if (!hovered || rect.width < 44) return;
            var button = new Rect(rect.xMax - 22, rect.y + (rect.height - 16) / 2, 19, 16);
            GUI.Label(button, new GUIContent(PaletteTexture(), "Upraviť farbu a ikonu Hierarchy"), EditorStyles.miniButton);
            // open on press: a hover-only GUI.Button can otherwise retain hotControl if the mouse
            // leaves this row before release. Also consume input before Unity selects the row
            if (Event.current.type == EventType.MouseDown && Event.current.button == 0 &&
                button.Contains(Event.current.mousePosition) && GUIUtility.hotControl == 0)
            {
                Event.current.Use();
                var targets = isSelected ? SceneSelection() : new[] { target };
                PopupWindow.Show(button, new HierarchyAppearancePopup(targets));
            }
        }

        private static GameObject[] SceneSelection() => Selection.gameObjects.Where(go => go != null && !EditorUtility.IsPersistent(go)).ToArray();

        [MenuItem("GameObject/Stay Close/Vzhľad v Hierarchy…", false, 49)]
        private static void Open(MenuCommand command)
        {
            var context = command.context as GameObject;
            var targets = context != null && !selected.Contains(context.GetEntityId()) ? new[] { context } : SceneSelection();
            // open a single popup because Unity calls the menu item for each selected object
            if (context != null && targets.Length > 1 && context != targets[0]) return;
            if (targets.Length == 0) return;
            var mouse = GUIUtility.GUIToScreenPoint(Event.current != null ? Event.current.mousePosition : new Vector2(100, 100));
            EditorApplication.delayCall += () => PopupWindow.Show(new Rect(mouse, Vector2.zero), new HierarchyAppearancePopup(targets));
        }

        [MenuItem("GameObject/Stay Close/Vzhľad v Hierarchy…", true)]
        private static bool CanOpen() => SceneSelection().Length > 0;

        [MenuItem("Tools/Stay Close/Hierarchy Appearance/Zobraziť nástroj")]
        private static void Toggle()
        {
            EditorPrefs.SetBool("StayClose.HierarchyAppearance.Enabled", !Enabled);
            EditorApplication.RepaintHierarchyWindow();
        }

        [MenuItem("Tools/Stay Close/Hierarchy Appearance/Zobraziť nástroj", true)]
        private static bool ValidateToggle()
        {
            Menu.SetChecked("Tools/Stay Close/Hierarchy Appearance/Zobraziť nástroj", Enabled);
            return true;
        }

        [MenuItem("Tools/Stay Close/Hierarchy Appearance/Vyčistiť neexistujúce záznamy")]
        private static void Cleanup()
        {
            var count = HierarchyAppearanceStore.instance.RemoveMissing();
            Debug.Log($"Hierarchy Appearance: odstránené záznamy: {count}. Neuložené a zatvorené scény zostali zachované. Undo je dostupné.");
        }

        private static Texture2D PaletteTexture()
        {
            if (palette != null) return palette;
            palette = new Texture2D(16, 16, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point, name = "Hierarchy palette" };
            var pixels = new Color[256];
            for (var y = 2; y < 14; y++)
                for (var x = 2; x < 14; x++)
                {
                    var dx = x - 7.5f; var dy = y - 7.5f;
                    if (dx * dx + dy * dy < 35) pixels[y * 16 + x] = new Color(.8f, .83f, .87f);
                }
            var positions = new[] { new Vector2Int(5, 10), new Vector2Int(9, 11), new Vector2Int(11, 7), new Vector2Int(5, 6) };
            var colors = new[] { HierarchyAppearancePalette.Colors[1], HierarchyAppearancePalette.Colors[3], HierarchyAppearancePalette.Colors[5], HierarchyAppearancePalette.Colors[8] };
            for (var i = 0; i < positions.Length; i++)
                for (var y = -1; y <= 1; y++)
                    for (var x = -1; x <= 1; x++) pixels[(positions[i].y + y) * 16 + positions[i].x + x] = colors[i];
            palette.SetPixels(pixels); palette.Apply();
            return palette;
        }
    }
}
