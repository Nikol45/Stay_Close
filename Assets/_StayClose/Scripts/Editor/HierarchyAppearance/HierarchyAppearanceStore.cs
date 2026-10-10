using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace StayClose.EditorTools.HierarchyAppearance
{
    [Serializable]
    internal sealed class AppearanceEntry
    {
        public string objectId;
        public bool hasColor;
        public Color color;
        public string icon;
    }

    // A patch distinguishes "unchanged" from "clear" for each independent property.
    internal struct AppearancePatch
    {
        public bool changeColor;
        public bool hasColor;
        public Color color;
        public bool changeIcon;
        public string icon;
        public bool HasChanges => changeColor || changeIcon;
    }

    [FilePath("ProjectSettings/StayCloseHierarchyAppearance.asset", FilePathAttribute.Location.ProjectFolder)]
    internal sealed class HierarchyAppearanceStore : ScriptableSingleton<HierarchyAppearanceStore>
    {
        [SerializeField] private List<AppearanceEntry> entries = new List<AppearanceEntry>();
        private readonly Dictionary<EntityId, AppearanceEntry> visible = new Dictionary<EntityId, AppearanceEntry>();
        private readonly List<Binding> bindings = new List<Binding>();

        private sealed class Binding
        {
            internal GameObject target;
            internal string id;
        }

        internal AppearanceEntry Get(GameObject target)
        {
            return target != null && visible.TryGetValue(target.GetEntityId(), out var entry) ? entry : null;
        }

        internal static string CannotEdit(GameObject target)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return "Vzhľad upravujte mimo Play Mode.";
            if (target == null || EditorUtility.IsPersistent(target) || !target.scene.IsValid())
                return "Vyberte GameObject v otvorenej scéne.";
            if (PrefabStageUtility.GetPrefabStage(target) != null || EditorSceneManager.IsPreviewScene(target.scene))
                return "Prefab Mode nie je podporovaný. Upravte vzhľad inštancie v bežnej scéne.";
            if (string.IsNullOrEmpty(target.scene.path))
                return "Najprv uložte scénu (File > Save). Potom môžete uložiť vzhľad objektov.";
            return null;
        }

        internal static List<GameObject> Collect(GameObject[] roots, bool recursive)
        {
            var result = new List<GameObject>();
            var seen = new HashSet<EntityId>();
            var pending = new Stack<Transform>();
            foreach (var root in roots)
                if (root != null) pending.Push(root.transform);
            while (pending.Count > 0)
            {
                var current = pending.Pop();
                if (current == null || !seen.Add(current.gameObject.GetEntityId())) continue;
                result.Add(current.gameObject);
                if (recursive)
                    for (var i = 0; i < current.childCount; i++) pending.Push(current.GetChild(i));
            }
            return result;
        }

        internal bool Apply(GameObject[] roots, bool recursive, AppearancePatch patch, out string error)
        {
            error = null;
            if (!patch.HasChanges) return false;
            Rebuild();
            var targets = Collect(roots, recursive);
            if (targets.Count == 0) { error = "Výber už neexistuje."; return false; }
            foreach (var target in targets)
            {
                error = CannotEdit(target);
                if (error != null) return false; // All or nothing, including multi-scene selections.
            }
            var objects = new UnityEngine.Object[targets.Count];
            for (var i = 0; i < targets.Count; i++) objects[i] = targets[i];
            var ids = new GlobalObjectId[objects.Length];
            GlobalObjectId.GetGlobalObjectIdsSlow(objects, ids);
            foreach (var id in ids)
                if (id.identifierType != 2 || id.targetObjectId == 0 || id.assetGUID == default(GUID))
                { error = "Unity ešte nemá trvalé ID objektu. Uložte scénu a skúste znova."; return false; }

            var index = Index();
            Undo.IncrementCurrentGroup();
            var group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(recursive ? "Vzhľad Hierarchy vrátane potomkov" : "Vzhľad Hierarchy");
            Undo.RegisterCompleteObjectUndo(this, "Vzhľad Hierarchy");
            for (var i = 0; i < targets.Count; i++)
            {
                var key = ids[i].ToString();
                if (!index.TryGetValue(key, out var entry))
                {
                    entry = new AppearanceEntry { objectId = key };
                    entries.Add(entry);
                    index.Add(key, entry);
                }
                if (patch.changeColor) { entry.hasColor = patch.hasColor; entry.color = patch.color; }
                if (patch.changeIcon) entry.icon = patch.icon;
                if (!entry.hasColor && string.IsNullOrEmpty(entry.icon)) entries.Remove(entry);
            }
            EditorUtility.SetDirty(this);
            Undo.CollapseUndoOperations(group);
            Persist();
            Rebuild();
            return true;
        }

        private Dictionary<string, AppearanceEntry> Index()
        {
            var index = new Dictionary<string, AppearanceEntry>(entries.Count);
            foreach (var entry in entries)
                if (!string.IsNullOrEmpty(entry.objectId)) index[entry.objectId] = entry;
            return index;
        }

        // Called on structural events, never from a row's repaint. Only styled objects are resolved.
        internal void Rebuild()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var index = Index();
            var live = new List<Binding>();
            foreach (var binding in bindings)
                if (binding.target != null && CannotEdit(binding.target) == null && index.ContainsKey(binding.id))
                    live.Add(binding);
            var objects = new UnityEngine.Object[live.Count];
            for (var i = 0; i < live.Count; i++) objects[i] = live[i].target;
            var currentIds = new GlobalObjectId[live.Count];
            if (objects.Length > 0) GlobalObjectId.GetGlobalObjectIdsSlow(objects, currentIds);
            var migrated = false;
            for (var i = 0; i < live.Count; i++)
            {
                if (currentIds[i].identifierType != 2 || currentIds[i].targetObjectId == 0 || currentIds[i].assetGUID == default(GUID)) continue;
                var key = currentIds[i].ToString();
                if (key == live[i].id) continue;
                // Keep metadata attached when an existing object moves between loaded scenes or Save As changes GUID.
                var entry = index[live[i].id];
                index.Remove(live[i].id);
                entry.objectId = key;
                index[key] = entry;
                migrated = true;
            }
            if (migrated) Persist();
            visible.Clear();
            bindings.Clear();
            var validEntries = new List<AppearanceEntry>();
            var parsed = new List<GlobalObjectId>();
            foreach (var entry in entries)
                if (GlobalObjectId.TryParse(entry.objectId, out var id))
                { validEntries.Add(entry); parsed.Add(id); }
            var resolved = new UnityEngine.Object[parsed.Count];
            if (resolved.Length > 0) GlobalObjectId.GlobalObjectIdentifiersToObjectsSlow(parsed.ToArray(), resolved);
            for (var i = 0; i < resolved.Length; i++)
            {
                var go = resolved[i] as GameObject;
                if (go == null || CannotEdit(go) != null) continue;
                visible[go.GetEntityId()] = validEntries[i];
                bindings.Add(new Binding { target = go, id = validEntries[i].objectId });
            }
            EditorApplication.RepaintHierarchyWindow();
        }

        internal void Persist() => Save(true);

        internal int RemoveMissing()
        {
            // Unloaded scenes are not "missing". Never discard their entries.
            var removable = new List<AppearanceEntry>();
            foreach (var entry in entries)
            {
                if (!GlobalObjectId.TryParse(entry.objectId, out var id)) { removable.Add(entry); continue; }
                var path = AssetDatabase.GUIDToAssetPath(id.assetGUID.ToString());
                if (string.IsNullOrEmpty(path)) { removable.Add(entry); continue; }
                var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(path);
                if (scene.IsValid() && scene.isLoaded && !scene.isDirty && GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) == null)
                    removable.Add(entry);
            }
            if (removable.Count == 0) return 0;
            Undo.RegisterCompleteObjectUndo(this, "Vyčistiť neexistujúce záznamy Hierarchy");
            foreach (var entry in removable) entries.Remove(entry);
            Persist();
            Rebuild();
            return removable.Count;
        }
    }
}
