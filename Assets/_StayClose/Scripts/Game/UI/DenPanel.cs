// Male menu brloha. Akcie deleguje DenController a existujucemu SaveManageru.
using System;
using System.Collections.Generic;
using StayClose.Game.Core;
using UnityEngine.EventSystems;
using StayClose.Game.Den;
using StayClose.Game.Save;
using UnityEngine;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    [DisallowMultipleComponent, RequireComponent(typeof(DenController))]
    public class DenPanel : MonoBehaviour
    {
        private enum View { Home, Saves, Confirm }
        private View view;
        private RectTransform homeRoot, savesRoot, confirmRoot;
        private Text title, confirmation;
        private Button cancel;
        private List<SaveEntry> entries = new List<SaveEntry>();
        private readonly List<Button> rows = new List<Button>();
        private SaveEntry selected;
        private Button back;
        private RectTransform closeRect;
        private DenController den;
        private GameController controller;
        private SaveManager saves;
        private RectTransform overlay, window;
        private Button sleep, save, load;
        private Text status;
        private Font font;
        private bool open;

        private void Start()
        {
            den = GetComponent<DenController>();
            if (!SceneReferences.TryFindUnique(SceneReferences.GameControllerTag, this, out controller)
                || !SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out saves)
                || !SceneReferences.TryFindUnique<InventoryPanel>(SceneReferences.InventoryPanelTag, this, out var inventory))
            { enabled = false; return; }
            font = inventory.UIFont;
            Canvas canvas = inventory.GetComponentInParent<Canvas>();
            if (canvas == null || font == null) { enabled = false; return; }
            overlay = Box("DenMenuOverlay", canvas.transform, Vector2.zero, Vector2.zero, new Color(0, 0, 0, 0.45f));
            overlay.anchorMin = Vector2.zero;
            overlay.anchorMax = Vector2.one;
            overlay.sizeDelta = Vector2.zero;
            window = Box("DenMenu", overlay, Vector2.zero, new Vector2(360, 290), new Color(0.055f, 0.08f, 0.065f, 1));
            homeRoot = Group("Home");
            savesRoot = Group("SaveList");
            confirmRoot = Group("Confirmation");
            title = Label(window, "BRLOH", Vector2.zero, new Vector2(300, 35), 23);
            Button close = Action("×", Vector2.zero, Close);
            closeRect = close.GetComponent<RectTransform>();
            closeRect.sizeDelta = new Vector2(36, 34);
            close.GetComponentInChildren<Text>().rectTransform.sizeDelta = new Vector2(34, 32);
            sleep = Action("Spánok", new Vector2(0, 55), Sleep, homeRoot);
            save = Action("Uložiť hru", new Vector2(0, 3), Save, homeRoot);
            load = Action("Načítať hru", new Vector2(0, -49), ShowSaves, homeRoot);
            for (int index = 0; index < 5; index++)
            {
                int row = index;
                rows.Add(Action(string.Empty, Vector2.zero, () => SelectSave(row), savesRoot, new Vector2(360, 60), 16));
            }
            back = Action("Späť", Vector2.zero, ShowHome, savesRoot);
            confirmation = Label(confirmRoot, string.Empty, new Vector2(0, 35), new Vector2(360, 110), 18);
            cancel = Action("Zrušiť", new Vector2(-90, -65), ShowSaves, confirmRoot, new Vector2(160, 42));
            Action("Načítať", new Vector2(90, -65), ConfirmLoad, confirmRoot, new Vector2(160, 42));
            status = Label(window, string.Empty, Vector2.zero, new Vector2(360, 35), 15);
            ShowHome();
            overlay.gameObject.SetActive(false);
        }
        public bool IsOpen() => open && isActiveAndEnabled;
        public void Open()
        {
            if (!isActiveAndEnabled || open || overlay == null || controller == null || controller.IsPaused || controller.IsInventoryOpen || !den.CanOpenMenu()) return;
            open = true;
            ShowHome();
            overlay.gameObject.SetActive(true);
            overlay.SetAsLastSibling();
            RefreshActions();
            controller.RefreshInputState();
        }
        public void Close()
        {
            open = false;
            if (overlay != null) overlay.gameObject.SetActive(false);
            if (controller != null) controller.RefreshInputState();
        }
        private void LateUpdate()
        {
            if (!open) return;
            if (!den.CanOpenMenu()) { Close(); return; }
            RefreshActions();
            RectTransform canvas = (RectTransform)overlay.parent;
            window.localScale = Vector3.one * Mathf.Min(1f, Mathf.Min(canvas.rect.width / (window.sizeDelta.x + 30), canvas.rect.height / (window.sizeDelta.y + 30)));
        }
        private void RefreshActions()
        {
            sleep.interactable = den.CanSleep(true);
            save.interactable = load.interactable = saves != null && den.CanSaveManually();
        }
        private void Sleep()
        {
            if (!den.CanSleep(true)) return;
            Close();
            den.TrySleep();
        }
        private void Save() { status.text = saves.TrySaveManual() ? "Hra uložená." : "Uloženie zlyhalo."; }
        public void Back()
        {
            if (view == View.Confirm) ShowSaves();
            else if (view == View.Saves) ShowHome();
            else Close();
        }
        private void ShowHome()
        {
            selected = null;
            SetView(View.Home, "BRLOH", new Vector2(360, 290));
        }
        private void ShowSaves()
        {
            selected = null;
            entries = saves.GetLoadEntries();
            SetView(View.Saves, "NAČÍTAŤ HRU", new Vector2(420, 180 + entries.Count * 70));
            for (int index = 0; index < rows.Count; index++)
            {
                rows[index].gameObject.SetActive(index < entries.Count);
                if (index >= entries.Count) continue;
                SaveEntry entry = entries[index];
                string name = entry.Kind == SaveKind.Morning ? "Začiatok posledného dňa" : entry.Kind == SaveKind.Recovery
                    ? "Stav pred posledným načítaním" : index == 0 ? "Posledné uloženie" : index == 1 ? "Predchádzajúce uloženie" : "Staršie uloženie";
                rows[index].GetComponentInChildren<Text>(true).text = name + "\nDeň " + entry.Day + " · " + GameTime(entry.GameHour) + "   |   " + RealTime(entry.SavedAtUtcTicks);
                rows[index].GetComponent<RectTransform>().anchoredPosition = new Vector2(0, window.sizeDelta.y * 0.5f - 100 - index * 70);
            }
            back.GetComponent<RectTransform>().anchoredPosition = new Vector2(0, -window.sizeDelta.y * 0.5f + 64);
            if (entries.Count == 0) status.text = "Žiadne dostupné uloženia.";
        }
        private void SelectSave(int index)
        {
            if (index < 0 || index >= entries.Count) return;
            selected = entries[index];
            SetView(View.Confirm, "NAČÍTAŤ HRU", new Vector2(420, 300));
            confirmation.text = "Načítať Deň " + selected.Day + " o " + GameTime(selected.GameHour)
                + "?\nAktuálny neuložený postup sa nahradí.\nPred načítaním sa vytvorí záloha.";
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(cancel.gameObject);
        }
        private void ConfirmLoad()
        {
            if (!IsOpen() || view != View.Confirm || selected == null) return;
            if (saves.TryRestoreSelected(selected.Id)) Close();
            else status.text = "Načítanie zlyhalo. Vyber uloženie znova.";
        }
        private void SetView(View next, string heading, Vector2 size)
        {
            view = next;
            window.sizeDelta = size;
            homeRoot.gameObject.SetActive(next == View.Home);
            savesRoot.gameObject.SetActive(next == View.Saves);
            confirmRoot.gameObject.SetActive(next == View.Confirm);
            title.text = heading;
            title.rectTransform.anchoredPosition = new Vector2(0, size.y * 0.5f - 36);
            closeRect.anchoredPosition = new Vector2(-size.x * 0.5f + 25, size.y * 0.5f - 23);
            status.rectTransform.anchoredPosition = new Vector2(0, -size.y * 0.5f + 22);
            status.text = string.Empty;
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        }
        private static string GameTime(float hour)
        {
            int minutes = Mathf.FloorToInt(Mathf.Repeat(hour, 24f) * 60);
            return (minutes / 60).ToString("00") + ":" + (minutes % 60).ToString("00");
        }
        private static string RealTime(long ticks)
        {
            var time = new DateTime(ticks, DateTimeKind.Utc).ToLocalTime();
            string day = time.Date == DateTime.Today ? "dnes" : time.Date == DateTime.Today.AddDays(-1) ? "včera" : time.ToString("d. M.");
            return day + " " + time.ToString("HH:mm");
        }
        private RectTransform Group(string name)
        {
            var group = Box(name, window, Vector2.zero, Vector2.zero, Color.clear);
            group.anchorMin = Vector2.zero;
            group.anchorMax = Vector2.one;
            group.sizeDelta = Vector2.zero;
            group.GetComponent<Image>().raycastTarget = false;
            return group;
        }
        private RectTransform Box(string name, Transform parent, Vector2 position, Vector2 size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            go.GetComponent<Image>().color = color;
            return rect;
        }
        private Text Label(Transform parent, string text, Vector2 position, Vector2 size, int fontSize)
        {
            var go = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            go.transform.SetParent(parent, false);
            var label = go.GetComponent<Text>();
            label.font = font;
            label.fontSize = fontSize;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = new Color(0.94f, 0.91f, 0.8f);
            label.raycastTarget = false;
            label.text = text;
            label.rectTransform.anchoredPosition = position;
            label.rectTransform.sizeDelta = size;
            return label;
        }
        private Button Action(string text, Vector2 position, UnityEngine.Events.UnityAction callback, Transform parent = null, Vector2? size = null, int fontSize = 19)
        {
            var rect = Box(text, parent != null ? parent : window, position, size ?? new Vector2(290, 42), new Color(0.16f, 0.23f, 0.18f));
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = rect.GetComponent<Image>();
            Label(rect, text, Vector2.zero, rect.sizeDelta - new Vector2(10, 2), fontSize);
            button.onClick.AddListener(callback);
            return button;
        }
        private void OnDisable() { Close(); }
        private void OnDestroy() { if (overlay != null) Destroy(overlay.gameObject); }
    }
}
