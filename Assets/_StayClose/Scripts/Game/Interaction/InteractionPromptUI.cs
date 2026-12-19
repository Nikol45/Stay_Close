using UnityEngine;
using TMPro;
using StayClose.Game.Core;
using StayClose.Game.Interaction;

namespace StayClose.Game.UI
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(TextMeshProUGUI))]
    public class InteractionPromptUI : MonoBehaviour
    {
        private PlayerInteraction playerInteraction;
        private TMP_Text promptText;
        private DenActionHints denHints;
        private Font iconFont;
        private Vector4 promptMargin;
        private RectTransform shortcutIcon;
        private string displayedPrompt;

        private void Awake()
        {
            promptText = GetComponent<TMP_Text>();
            UIFonts.ApplyPromptFont(promptText);
            promptMargin = promptText.margin;
            promptText.text = string.Empty;
            promptText.raycastTarget = false;
        }

        private void Start()
        {
            if (!SceneReferences.TryFindUnique<PlayerInteraction>(SceneReferences.PlayerTag, this, out playerInteraction))
            {
                enabled = false;
                return;
            }
            // at the den the text gives way to key icons
            iconFont = UIFactory.FindFont(this);
            denHints = DenActionHints.Create((RectTransform)transform, playerInteraction, iconFont);
        }

        private void LateUpdate()
        {
            string prompt = playerInteraction != null && playerInteraction.isActiveAndEnabled ? playerInteraction.GetPrompt() : string.Empty;

            ShowPrompt(prompt);
            if (denHints != null) denHints.Refresh();
        }

        private void ShowPrompt(string prompt)
        {
            if (displayedPrompt == prompt) return;
            displayedPrompt = prompt;
            if (shortcutIcon != null)
            {
                shortcutIcon.gameObject.SetActive(false);
                Destroy(shortcutIcon.gameObject);
                shortcutIcon = null;
            }

            string shortcut = ControlIcons.ExtractShortcut(ref prompt);
            promptText.text = prompt;
            promptText.margin = promptMargin;
            if (shortcut == null) return;

            const float gap = 8f;
            shortcutIcon = ControlIcons.CreateShortcut(transform, shortcut, 26f, iconFont);
            float textWidth = promptText.GetPreferredValues(prompt).x;
            promptText.margin += new Vector4(shortcutIcon.sizeDelta.x + gap, 0f, 0f, 0f);
            shortcutIcon.anchoredPosition = new Vector2(
                (promptMargin.x - promptMargin.z - textWidth - gap) * 0.5f,
                (promptMargin.w - promptMargin.y) * 0.5f);
        }

        private void OnDisable()
        {
            if (promptText != null) ShowPrompt(string.Empty);
            if (denHints != null) denHints.gameObject.SetActive(false);
        }
    }
}