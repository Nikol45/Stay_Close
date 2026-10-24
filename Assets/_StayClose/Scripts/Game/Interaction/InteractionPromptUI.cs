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

        private void Awake()
        {
            promptText = GetComponent<TMP_Text>();
            promptText.text = string.Empty;
            promptText.raycastTarget = false;
        }

        private void Start()
        {
            if (!SceneReferences.TryFindUnique<PlayerInteraction>(SceneReferences.PlayerTag, this, out playerInteraction))
            {
                enabled = false;
            }
        }

        private void LateUpdate()
        {
            string prompt = playerInteraction != null && playerInteraction.isActiveAndEnabled ? playerInteraction.GetPrompt() : string.Empty;

            if (promptText.text != prompt)
                promptText.text = prompt;
        }

        private void OnDisable()
        {
            if (promptText != null)
                promptText.text = string.Empty;
        }
    }
}