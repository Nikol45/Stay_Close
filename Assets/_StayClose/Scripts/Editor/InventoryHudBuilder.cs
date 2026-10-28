// docasne vytvori editovatelny inventar v scene a prepoji runtime komponenty

using StayClose.Game.Core;
using StayClose.Game.Data;
using StayClose.Game.Inventory;
using StayClose.Game.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace StayClose.Editor
{
    public static class InventoryHudBuilder
    {
        private const string MenuPath = "Tools/Stay Close/Create Inventory HUD";
        private const string ConfigPath = "Assets/_StayClose/Data/Game/GameConfig.asset";
        private const string ControlsPath = "Assets/_StayClose/Input/GameControls.inputactions";

        [MenuItem(MenuPath)]
        public static void CreateInventoryHud()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (EditorApplication.isPlayingOrWillChangePlaymode || scene.name != "World")
            {
                Debug.LogError("Otvor scenu World a vypni Play Mode pred vytvorenim inventara.");
                return;
            }

            GameController gameController = FindInScene<GameController>(scene);
            if (gameController == null)
            {
                Debug.LogError("Scena World nema GameController.");
                return;
            }

            GameObject player = GameObject.FindWithTag(SceneReferences.PlayerTag);
            if (player == null)
            {
                Debug.LogError("Scena World nema objekt s tagom " + SceneReferences.PlayerTag + ".");
                return;
            }

            InputActionAsset controls = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ControlsPath);
            if (controls == null)
            {
                Debug.LogError("Chyba subor " + ControlsPath);
                return;
            }

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Create Inventory HUD");

            SerializedObject inputData = new SerializedObject(gameController.GetComponent<GameInput>());
            inputData.FindProperty("inputActions").objectReferenceValue = controls;
            inputData.ApplyModifiedProperties();

            PlayerInventory inventory = player.GetComponent<PlayerInventory>();
            if (inventory == null)
                inventory = Undo.AddComponent<PlayerInventory>(player);

            SerializedObject inventoryData = new SerializedObject(inventory);
            GameConfig config = inventoryData.FindProperty("gameConfig").objectReferenceValue as GameConfig;
            if (config == null)
            {
                config = AssetDatabase.LoadAssetAtPath<GameConfig>(ConfigPath);
                if (config == null)
                {
                    config = ScriptableObject.CreateInstance<GameConfig>();
                    AssetDatabase.CreateAsset(config, ConfigPath);
                }

                inventoryData.FindProperty("gameConfig").objectReferenceValue = config;
                inventoryData.ApplyModifiedProperties();
            }

            InventoryPanel panel = FindInScene<InventoryPanel>(scene);
            if (panel == null)
            {
                RectTransform canvasRoot = CreateRect("InventoryCanvas", null);
                Canvas canvas = Undo.AddComponent<Canvas>(canvasRoot.gameObject);
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 50;
                CanvasScaler scaler = Undo.AddComponent<CanvasScaler>(canvasRoot.gameObject);
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                scaler.matchWidthOrHeight = 0.5f;
                Undo.AddComponent<GraphicRaycaster>(canvasRoot.gameObject);
                RectTransform panelRoot = CreateRect("Inventory", canvasRoot);
                panel = Undo.AddComponent<InventoryPanel>(panelRoot.gameObject);
            }

            CanvasGroup canvasGroup = GetOrAdd<CanvasGroup>(panel.gameObject);
            canvasGroup.alpha = 0f;
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;
            Text totalWeight = CreateText("Total Weight", panel.transform);
            totalWeight.alignment = TextAnchor.MiddleCenter;
            totalWeight.resizeTextForBestFit = false;

            SerializedObject panelData = new SerializedObject(panel);
            panelData.FindProperty("inventoryRoot").objectReferenceValue = panel.transform;
            panelData.FindProperty("canvasGroup").objectReferenceValue = canvasGroup;
            panelData.FindProperty("totalWeightText").objectReferenceValue = totalWeight;
            SerializedProperty slotList = panelData.FindProperty("slots");
            slotList.arraySize = config.InventorySlotCount;
            for (int i = 0; i < config.InventorySlotCount; i++)
                slotList.GetArrayElementAtIndex(i).objectReferenceValue = CreateSlot(panel, i);

            // odstranuje iba nadbytocne sloty patriace tomuto inventaru
            for (int i = panel.transform.childCount - 1; i >= 0; i--)
            {
                Transform child = panel.transform.GetChild(i);
                if (child.GetComponent<InventorySlot>() == null)
                    continue;

                bool used = false;
                for (int slotIndex = 0; slotIndex < slotList.arraySize; slotIndex++)
                {
                    if (slotList.GetArrayElementAtIndex(slotIndex).objectReferenceValue == child.GetComponent<InventorySlot>())
                    {
                        used = true;
                        break;
                    }
                }

                if (!used)
                    Undo.DestroyObjectImmediate(child.gameObject);
            }

            panelData.ApplyModifiedProperties();
            Undo.RecordObjects(new Object[] { gameController.gameObject, panel.gameObject }, "Tag Inventory HUD");
            gameController.gameObject.tag = SceneReferences.GameControllerTag;
            panel.gameObject.tag = SceneReferences.InventoryPanelTag;

            Undo.RecordObjects(panel.GetComponentsInChildren<RectTransform>(true), "Layout Inventory HUD");
            panel.ApplyLayout();
            panel.Refresh();
            EditorSceneManager.MarkSceneDirty(scene);
            Undo.CollapseUndoOperations(undoGroup);
            Selection.activeGameObject = panel.gameObject;
            Debug.Log("Inventar je pripraveny v InventoryCanvas/Inventory. Scenu uloz cez Ctrl+S.", panel);
        }

        [MenuItem(MenuPath, true)]
        private static bool ValidateCreateInventoryHud()
        {
            return !EditorApplication.isPlayingOrWillChangePlaymode && SceneManager.GetActiveScene().name == "World";
        }

        private static InventorySlot CreateSlot(InventoryPanel panel, int index)
        {
            RectTransform root = GetOrCreateRect("Slot " + (index + 1), panel.transform);
            Image background = GetOrAdd<Image>(root.gameObject);
            background.raycastTarget = true;
            InventorySlot slot = GetOrAdd<InventorySlot>(root.gameObject);
            SerializedObject slotData = new SerializedObject(slot);
            slotData.FindProperty("panel").objectReferenceValue = panel;
            slotData.FindProperty("slotIndex").intValue = index;
            slotData.FindProperty("background").objectReferenceValue = background;
            SerializedProperty borders = slotData.FindProperty("borders");
            string[] borderNames = { "Top Frame", "Right Frame", "Bottom Frame", "Left Frame" };
            borders.arraySize = borderNames.Length;
            for (int i = 0; i < borderNames.Length; i++)
                borders.GetArrayElementAtIndex(i).objectReferenceValue = CreateImage(borderNames[i], root);

            slotData.FindProperty("quantityText").objectReferenceValue = CreateText("Count", root);
            slotData.FindProperty("weightText").objectReferenceValue = CreateText("Weight", root);
            Image freshnessBackground = CreateImage("Freshness", root);
            Image freshnessFill = CreateImage("Fill", freshnessBackground.transform);
            freshnessFill.rectTransform.anchorMax = Vector2.one;
            slotData.FindProperty("freshnessRoot").objectReferenceValue = freshnessBackground.transform;
            slotData.FindProperty("freshnessBackground").objectReferenceValue = freshnessBackground;
            slotData.FindProperty("freshnessFill").objectReferenceValue = freshnessFill;

            Image dropBackground = CreateImage("Drop One", root);
            dropBackground.raycastTarget = true;
            Button dropButton = GetOrAdd<Button>(dropBackground.gameObject);
            dropButton.targetGraphic = dropBackground;
            dropButton.navigation = new Navigation { mode = Navigation.Mode.None };
            Text dropLabel = CreateText("Arrow", dropButton.transform);
            dropLabel.text = "↓";
            dropLabel.alignment = TextAnchor.MiddleCenter;
            dropLabel.resizeTextForBestFit = false;
            RectTransform arrowRect = dropLabel.rectTransform;
            arrowRect.anchorMin = Vector2.zero;
            arrowRect.anchorMax = Vector2.one;
            arrowRect.offsetMin = Vector2.zero;
            arrowRect.offsetMax = Vector2.zero;
            slotData.FindProperty("dropButton").objectReferenceValue = dropButton;
            slotData.FindProperty("dropLabel").objectReferenceValue = dropLabel;
            slotData.ApplyModifiedProperties();
            return slot;
        }

        private static Image CreateImage(string name, Transform parent)
        {
            Image image = GetOrAdd<Image>(GetOrCreateRect(name, parent).gameObject);
            image.raycastTarget = false;
            return image;
        }

        private static Text CreateText(string name, Transform parent)
        {
            Text text = GetOrAdd<Text>(GetOrCreateRect(name, parent).gameObject);
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.raycastTarget = false;
            text.supportRichText = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            return text;
        }

        private static RectTransform GetOrCreateRect(string name, Transform parent)
        {
            Transform child = parent.Find(name);
            return child != null ? (RectTransform)child : CreateRect(name, parent);
        }

        private static RectTransform CreateRect(string name, Transform parent)
        {
            GameObject child = new GameObject(name, typeof(RectTransform));
            Undo.RegisterCreatedObjectUndo(child, "Create Inventory HUD");
            child.layer = 5;
            child.transform.SetParent(parent, false);
            return (RectTransform)child.transform;
        }

        private static T GetOrAdd<T>(GameObject gameObject) where T : Component
        {
            T component = gameObject.GetComponent<T>();
            return component != null ? component : Undo.AddComponent<T>(gameObject);
        }

        private static T FindInScene<T>(Scene scene) where T : Component
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                T component = root.GetComponentInChildren<T>(true);
                if (component != null)
                    return component;
            }

            return null;
        }
    }
}
