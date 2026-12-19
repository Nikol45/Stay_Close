#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Linq;
using StayClose.Game.Core;
using StayClose.Game.Data;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    [RequireComponent(typeof(GameController))]
    internal sealed class DebugConsole : MonoBehaviour
    {
        private const int UndoLimit = 5;
        private const int VisibleSuggestions = 10;
        private const float SuggestionHeight = 22f;
        private static readonly Color Background = new Color(0.045f, 0.05f, 0.045f, 0.97f);
        private static readonly Color FieldColor = new Color(0.015f, 0.018f, 0.015f, 0.85f);
        private static readonly Color GhostColor = new Color(0.53f, 0.56f, 0.51f);

        private readonly List<string> history = new List<string>();
        private readonly List<string> undo = new List<string>();
        private readonly List<Button> suggestionButtons = new List<Button>();
        private string draft = string.Empty;
        private string draftBeforeHistory;
        private int historyIndex = -1;
        private int selectedSuggestion;
        private int wordStart;
        private int wordEnd;
        private int suggestionCaret = -1;
        private string suggestionDraft;
        private string[] suggestions = Array.Empty<string>();

        private GameConfig config;
        private Font font;
        private Canvas canvas;
        private RectTransform window;
        private ScrollRect output;
        private ScrollRect completion;
        private DebugConsoleInputField input;
        private Text ghost;
        private RectTransform emptyCaret;
        private Text hint;
        private readonly DebugConsoleActions actions = new DebugConsoleActions();
        private GameObject previousSelection;
        private float previousTimeScale;
        private int openedFrame;

        public bool IsOpen { get; private set; }

        public void Open(GameConfig gameConfig)
        {
            config = gameConfig;
            if (canvas == null) CreateWindow();

            previousSelection = EventSystem.current.currentSelectedGameObject;
            previousTimeScale = Time.timeScale;
            openedFrame = Time.frameCount;
            IsOpen = true;
            GameInput.DebugConsoleOpen = true;
            canvas.gameObject.SetActive(true);
            Time.timeScale = 0f;
            GetComponent<GameController>().RefreshInputState();
            input.FocusAtEnd();
            Canvas.ForceUpdateCanvases();
            UIFactory.FitToCanvas(window, 36f);
            suggestionDraft = null;
        }

        public void Close()
        {
            if (!IsOpen) return;

            IsOpen = false;
            GameInput.DebugConsoleOpen = false;
            GameInput.ForgetDebugConsoleWord();
            if (input != null) input.DeactivateInputField();
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(previousSelection != null && previousSelection.activeInHierarchy
                    ? previousSelection : null);
            previousSelection = null;
            if (canvas != null) canvas.gameObject.SetActive(false);
            Time.timeScale = previousTimeScale;
            if (TryGetComponent(out GameController controller)) controller.RefreshInputState();
        }

        private void LateUpdate()
        {
            if (!IsOpen) return;

            if (!input.isFocused || EventSystem.current?.currentSelectedGameObject != input.gameObject)
                input.FocusAtEnd();
            UIFactory.FitToCanvas(window, 36f);
            RefreshSuggestions();
            RefreshGhost();
            Color caretColor = draft.Length == 0 ? Color.clear : Color.white;
            if (input.caretColor != caretColor) input.caretColor = caretColor;
            emptyCaret.gameObject.SetActive(draft.Length == 0 && input.EmptyCaretVisible);
        }

        private void OnDestroy()
        {
            Close();
            if (canvas != null) Destroy(canvas.gameObject);
        }

        private bool HandleKey(Event key)
        {
            // the last letter of the typed "help" must not land in the field
            if (Time.frameCount <= openedFrame + 1 && key.character != '\0')
                return true;

            switch (key.keyCode)
            {
                case KeyCode.Escape:
                    return true; // GameController closes the console and consumes the pause shortcut.
                case KeyCode.Tab:
                    RefreshSuggestions();
                    Complete(selectedSuggestion);
                    return true;
                case KeyCode.Return:
                case KeyCode.KeypadEnter:
                    ConfirmSuggestion();
                    return true;
                case KeyCode.UpArrow:
                    Navigate(-1);
                    return true;
                case KeyCode.DownArrow:
                    Navigate(1);
                    return true;
                case KeyCode.Z when key.control || key.command:
                    Undo();
                    return true;
                default:
                    return false;
            }
        }


        private void OnDraftChanged(string value)
        {
            RememberDraft();
            draft = value;
            historyIndex = -1;
        }

        private void RememberDraft()
        {
            if (undo.Count == UndoLimit) undo.RemoveAt(0);
            undo.Add(draft);
        }

        private void SetDraft(string value, int caret)
        {
            input.SetTextWithoutNotify(value);
            draft = input.text;
            input.SetCaret(Mathf.Min(caret, draft.Length));
        }

        private void Undo()
        {
            if (undo.Count == 0) return;

            int last = undo.Count - 1;
            SetDraft(undo[last], undo[last].Length);
            undo.RemoveAt(last);
            historyIndex = -1;
        }

        private void Navigate(int direction)
        {
            RefreshSuggestions();
            if (historyIndex != -1 || (direction < 0 && (draft.Length == 0 || suggestions.Length == 0)))
            {
                if (history.Count == 0) return;

                if (historyIndex == -1)
                {
                    draftBeforeHistory = draft;
                    historyIndex = history.Count;
                }
                int next = Mathf.Clamp(historyIndex + direction, 0, history.Count);
                if (next == historyIndex) return;

                RememberDraft();
                string value = next == history.Count ? draftBeforeHistory : history[next];
                SetDraft(value, value.Length);
                historyIndex = next == history.Count ? -1 : next;
            }
            else if (suggestions.Length > 0)
            {
                selectedSuggestion = Mathf.Clamp(selectedSuggestion + direction, 0, suggestions.Length - 1);
                PaintSelection();
                RevealSuggestion();
            }
        }

        private void Complete(int index)
        {
            if (index < 0 || index >= suggestions.Length) return;

            string word = suggestions[index];
            if (word.Length == 0) return;
            string rest = draft.Substring(wordEnd);
            string separator = rest.Length > 0 && char.IsWhiteSpace(rest[0]) ? string.Empty : " ";
            string value = draft.Substring(0, wordStart) + word + separator + rest;
            if (value.Length > input.characterLimit) return;

            RememberDraft();
            SetDraft(value, wordStart + word.Length + 1);
            if (!input.isFocused) input.FocusAtEnd();
            historyIndex = -1;
        }

        private void ConfirmSuggestion()
        {
            RefreshSuggestions();
            if (suggestions.Length == 0) Submit();
            else ChooseSuggestion(selectedSuggestion);
        }

        // Enter or a click completes the word and runs the command when nothing else is required,
        // so "give" + a chosen item gives one piece right away. Tab only completes.
        private void ChooseSuggestion(int index)
        {
            if (index < 0 || index >= suggestions.Length) return;
            if (suggestions[index].Length == 0)
            {
                Submit();
                return;
            }

            bool atEnd = input.caretPosition == draft.Length;
            Complete(index);
            if (!atEnd) return;
            string[] words = draft.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            string next = DebugConsoleCommands.Suggest(words, string.Empty, config).FirstOrDefault();
            if (next == null || next.Length == 0) Submit();
        }

        private void CopyCommand(string value)
        {
            GUIUtility.systemCopyBuffer = value;
            if (draft != value)
            {
                RememberDraft();
                SetDraft(value, value.Length);
            }
            historyIndex = -1;
            input.FocusAtEnd();
        }

        private void Submit()
        {
            string commandLine = draft.Trim();
            if (commandLine.Length == 0) return;

            string[] words = commandLine.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            string command = DebugConsoleCommands.Resolve(words, out string[] arguments);

            SetDraft(string.Empty, 0);
            undo.Clear();
            historyIndex = -1;
            draftBeforeHistory = null;

            if (command == "clear" && arguments.Length == 0)
            {
                ClearList(output);
                history.Clear();
                return;
            }

            history.Add(commandLine);
            RectTransform row = AddOutput(commandLine);
            var response = command switch
            {
                "help" => DebugConsoleActions.Result.KeepOpen(DebugConsoleCommands.Help(string.Join(" ", arguments), config)),
                "clear" => DebugConsoleActions.Result.KeepOpen(DebugConsoleCommands.Usage(command)),
                null => DebugConsoleActions.Result.KeepOpen(DebugConsoleCommands.Unknown(words)),
                _ => actions.Execute(command, arguments, config, this)
            };
            AddOutput(response.Message, false);
            LayoutRebuilder.ForceRebuildLayoutImmediate(output.content);
            float rowTop = row.anchoredPosition.y + row.rect.height * (1f - row.pivot.y);
            ScrollTo(output, -rowTop);
            if (response.CloseConsole) Close();
        }

        private void RefreshSuggestions()
        {
            int caret = Mathf.Clamp(input.caretPosition, 0, draft.Length);
            if (suggestionDraft == draft && suggestionCaret == caret) return;
            suggestionDraft = draft;
            suggestionCaret = caret;

            wordStart = caret;
            while (wordStart > 0 && !char.IsWhiteSpace(draft[wordStart - 1])) wordStart--;
            wordEnd = caret;
            while (wordEnd < draft.Length && !char.IsWhiteSpace(draft[wordEnd])) wordEnd++;
            string[] completed = draft.Substring(0, wordStart).Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            string prefix = draft.Substring(wordStart, caret - wordStart);
            string token = completed.Length == 0 ? draft.Substring(wordStart, wordEnd - wordStart) : completed[0];
            hint.text = DebugConsoleCommands.Hint(completed, token);

            string[] values = DebugConsoleCommands.Suggest(completed, prefix, config).ToArray();
            selectedSuggestion = 0;
            if (!values.SequenceEqual(suggestions))
            {
                suggestions = values;
                RebuildSuggestions(completed);
            }
            PaintSelection();
            ScrollTo(completion, 0f);
        }

        private void RebuildSuggestions(string[] completed)
        {
            ClearList(completion);
            suggestionButtons.Clear();
            for (int index = 0; index < suggestions.Length; index++)
            {
                int choice = index;
                RectTransform row = MakeRow(completion, SuggestionHeight);
                Button button = UIFactory.Button(row, font, suggestions[index], Vector2.zero, Vector2.one,
                    () => ChooseSuggestion(choice), 16);
                UIFactory.Stretch((RectTransform)button.transform, row);
                Text label = button.GetComponentInChildren<Text>();
                label.alignment = TextAnchor.MiddleLeft;
                UIFactory.Stretch(label.rectTransform, button.transform);
                label.rectTransform.offsetMin = new Vector2(10f, 0f);
                string description = DebugConsoleCommands.SuggestionDescription(completed, suggestions[index]);
                if (description.Length > 0)
                {
                    Text detail = UIFactory.Label(row, font, description, Vector2.zero, Vector2.one, 15, TextAnchor.MiddleLeft);
                    UIFactory.Stretch(detail.rectTransform, row);
                    detail.rectTransform.offsetMin = new Vector2(155f, 0f);
                    detail.rectTransform.offsetMax = new Vector2(-8f, 0f);
                    detail.color = UIFactory.MutedTextColor;
                }
                DisableNavigation(button);
                suggestionButtons.Add(button);
            }
        }

        private void PaintSelection()
        {
            for (int index = 0; index < suggestionButtons.Count; index++)
                suggestionButtons[index].targetGraphic.color = index == selectedSuggestion
                    ? UIFactory.ButtonColor : FieldColor;
        }

        private void RevealSuggestion()
        {
            float overflow = Mathf.Max(0f, completion.content.rect.height - completion.viewport.rect.height);
            float top = (1f - completion.verticalNormalizedPosition) * overflow;
            float start = selectedSuggestion * SuggestionHeight;
            if (start < top) ScrollTo(completion, start);
            else if (start + SuggestionHeight > top + completion.viewport.rect.height)
                ScrollTo(completion, start + SuggestionHeight - completion.viewport.rect.height);
        }

        private void RefreshGhost()
        {
            // an empty line shows no ghost command, the list below still offers them
            if (draft.Length == 0 || suggestions.Length == 0 || suggestions[selectedSuggestion].Length == 0
                || input.selectionAnchorPosition != input.selectionFocusPosition
                || input.caretPosition != draft.Length)
            {
                ghost.text = string.Empty;
                return;
            }

            string suffix = suggestions[selectedSuggestion].Substring(draft.Length - wordStart);
            Text typed = input.textComponent;
            var settings = typed.GetGenerationSettings(Vector2.zero);
            float prefixWidth = typed.cachedTextGeneratorForLayout.GetPreferredWidth(typed.text, settings) / typed.pixelsPerUnit;
            float suffixWidth = ghost.cachedTextGeneratorForLayout.GetPreferredWidth(suffix, settings) / typed.pixelsPerUnit;
            ghost.text = prefixWidth + suffixWidth <= typed.rectTransform.rect.width ? suffix : string.Empty;
            if (ghost.text.Length > 0) ghost.rectTransform.offsetMin = new Vector2(14f + prefixWidth, 0f);
        }

        private void CreateWindow()
        {
            var root = new GameObject("Debug console", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            SceneManager.MoveGameObjectToScene(root, gameObject.scene);
            canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 3000;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600f, 900f);
            scaler.matchWidthOrHeight = 0.5f;
            font = UIFonts.Regular;

            var shade = UIFactory.Overlay("Console shade", root.transform, new Color(0f, 0f, 0f, 0.38f));
            window = UIFactory.Box("Console window", shade, Vector2.zero, new Vector2(900f, 698f), Background);
            Text title = UIFactory.Label(window, font, "Debug konzola", new Vector2(-80f, 324f), new Vector2(700f, 34f),
                23, TextAnchor.MiddleLeft, FontStyle.Bold);
            title.color = Color.white;
            DisableNavigation(UIFactory.Button(window, font, "×", new Vector2(408f, 324f), new Vector2(44f, 32f), Close, 23));

            output = MakeScroll("História", new Vector2(0f, 148f), new Vector2(860f, 300f));
            AddOutput("bridge start   Roklina     help   Všetky príkazy", false);
            hint = UIFactory.Label(window, font, string.Empty, new Vector2(0f, -23f), new Vector2(860f, 28f),
                16, TextAnchor.MiddleLeft);
            hint.color = UIFactory.MutedTextColor;
            completion = MakeScroll("Návrhy", new Vector2(0f, -148f), new Vector2(860f, VisibleSuggestions * SuggestionHeight));

            RectTransform field = UIFactory.Box("Príkaz", window, new Vector2(0f, -286f), new Vector2(860f, 46f), FieldColor);
            input = field.gameObject.AddComponent<DebugConsoleInputField>();
            input.targetGraphic = field.GetComponent<Image>();
            input.characterLimit = 240;
            Text text = MakeInputLabel(field);
            text.color = Color.white;
            input.textComponent = text;
            input.customCaretColor = true;
            input.caretColor = Color.white;
            input.caretWidth = 2;
            input.HandleKey = HandleKey;
            input.onValueChanged.AddListener(OnDraftChanged);
            DisableNavigation(input);
            ghost = MakeInputLabel(field);
            ghost.color = GhostColor;
            emptyCaret = UIFactory.Box("Empty caret", field, new Vector2(14f, 0f), new Vector2(2f, 23f), Color.white, false);
            emptyCaret.anchorMin = emptyCaret.anchorMax = new Vector2(0f, 0.5f);
            emptyCaret.anchoredPosition = new Vector2(14f, 0f);
            emptyCaret.gameObject.SetActive(false);

            Text shortcuts = UIFactory.Label(window, font, "Tab  doplniť    ↑ ↓  výber / história    Enter  vybrať / spustiť    Ctrl+Z  späť    Esc  zavrieť",
                new Vector2(0f, -328f), new Vector2(860f, 24f), 15, TextAnchor.MiddleLeft);
            shortcuts.color = UIFactory.MutedTextColor;
        }

        private Text MakeInputLabel(RectTransform field)
        {
            Text label = UIFactory.Label(field, font, string.Empty, Vector2.zero, Vector2.one, 21, TextAnchor.MiddleLeft);
            label.supportRichText = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            UIFactory.Stretch(label.rectTransform, field);
            label.rectTransform.offsetMin = new Vector2(14f, 0f);
            label.rectTransform.offsetMax = new Vector2(-14f, 0f);
            return label;
        }

        private ScrollRect MakeScroll(string name, Vector2 position, Vector2 size)
        {
            RectTransform frame = UIFactory.Box(name, window, position, size, FieldColor);
            var scroll = frame.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.inertia = false;
            scroll.scrollSensitivity = 50f;
            RectTransform viewport = UIFactory.Overlay("Viewport", frame, Color.clear);
            viewport.offsetMax = new Vector2(-16f, 0f);
            viewport.gameObject.AddComponent<RectMask2D>();
            scroll.viewport = viewport;

            var content = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            scroll.content = (RectTransform)content.transform;
            scroll.content.SetParent(viewport, false);
            scroll.content.anchorMin = new Vector2(0f, 1f);
            scroll.content.anchorMax = Vector2.one;
            scroll.content.pivot = new Vector2(0.5f, 1f);
            scroll.content.anchoredPosition = Vector2.zero;
            scroll.content.sizeDelta = Vector2.zero;
            var layout = content.GetComponent<VerticalLayoutGroup>();
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            RectTransform track = UIFactory.Box("Scrollbar", frame, Vector2.zero, Vector2.zero, FieldColor);
            track.anchorMin = new Vector2(1f, 0f);
            track.anchorMax = Vector2.one;
            track.offsetMin = new Vector2(-14f, 2f);
            track.offsetMax = new Vector2(-2f, -2f);
            var scrollbar = track.gameObject.AddComponent<Scrollbar>();
            RectTransform handle = UIFactory.Overlay("Handle", track, UIFactory.PrimaryButtonColor);
            scrollbar.handleRect = handle;
            scrollbar.targetGraphic = handle.GetComponent<Image>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            DisableNavigation(scrollbar);
            scroll.verticalScrollbar = scrollbar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            return scroll;
        }

        private RectTransform AddOutput(string message, bool isCommand = true)
        {
            float width = output.viewport.rect.width;
            RectTransform row = MakeRow(output, isCommand ? 34f : 26f);
            Text label = UIFactory.Label(row, font, message, Vector2.zero, new Vector2(width - 24f, 0f),
                18, TextAnchor.UpperLeft, isCommand ? FontStyle.Bold : FontStyle.Normal);
            label.supportRichText = false;
            label.color = isCommand ? Color.white : UIFactory.TextColor;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            UIFactory.Stretch(label.rectTransform, row);
            label.rectTransform.offsetMin = new Vector2(12f, 4f);
            label.rectTransform.offsetMax = new Vector2(isCommand ? -116f : -12f, -6f);
            float textWidth = Mathf.Max(1f, width - (isCommand ? 128f : 24f));
            var settings = label.GetGenerationSettings(new Vector2(textWidth, 0f));
            float textHeight = label.cachedTextGeneratorForLayout.GetPreferredHeight(message, settings) / label.pixelsPerUnit;
            row.GetComponent<LayoutElement>().preferredHeight = Mathf.Max(isCommand ? 34f : 26f, textHeight + 10f);

            if (isCommand)
            {
                Button copy = UIFactory.Button(row, font, "Kopírovať", Vector2.zero, new Vector2(98f, 25f),
                    () => CopyCommand(message), 15);
                RectTransform button = (RectTransform)copy.transform;
                button.anchorMin = button.anchorMax = new Vector2(1f, 1f);
                button.pivot = new Vector2(1f, 1f);
                button.anchoredPosition = new Vector2(-8f, -4f);
                DisableNavigation(copy);
            }
            return row;
        }

        private static RectTransform MakeRow(ScrollRect scroll, float height)
        {
            var row = new GameObject("Row", typeof(RectTransform), typeof(LayoutElement));
            row.transform.SetParent(scroll.content, false);
            row.GetComponent<LayoutElement>().preferredHeight = height;
            return (RectTransform)row.transform;
        }

        private static void ClearList(ScrollRect scroll)
        {
            for (int index = scroll.content.childCount - 1; index >= 0; index--)
            {
                GameObject row = scroll.content.GetChild(index).gameObject;
                row.SetActive(false);
                Destroy(row);
            }
            ScrollTo(scroll, 0f);
        }

        private static void ScrollTo(ScrollRect scroll, float distance)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
            float overflow = scroll.content.rect.height - scroll.viewport.rect.height;
            scroll.verticalNormalizedPosition = overflow > 0f ? 1f - Mathf.Clamp01(distance / overflow) : 1f;
        }

        private static void DisableNavigation(Selectable selectable) =>
            selectable.navigation = new Navigation { mode = Navigation.Mode.None };
    }
}
#endif
