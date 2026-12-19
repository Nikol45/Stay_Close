// Shows the remaining scent cooldown after an unavailable use is attempted.

using System.Collections.Generic;
using TMPro;
using UnityEngine;
using StayClose.Game.Core;
using StayClose.Game.Interaction;
using StayClose.Game.Player;

namespace StayClose.Game.UI
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(TextMeshProUGUI))]
    public class ScentCooldownUI : MonoBehaviour
    {
        private static readonly HashSet<ScentCooldownUI> activePrompts =
            new HashSet<ScentCooldownUI>();

        private PlayerScent playerScent;
        private PlayerInteraction playerInteraction;
        private TMP_Text promptText;
        private int displayedSeconds = -1;

        private void Awake()
        {
            promptText = GetComponent<TMP_Text>();
            UIFonts.ApplyPromptFont(promptText);
            
            promptText.text = string.Empty;
            
            promptText.raycastTarget = false;
        }

        private void OnEnable()
        {
            activePrompts.Add(this);
        }

        private void Start()
        {
            if (!SceneReferences.TryFindUnique<PlayerScent>(
                SceneReferences.PlayerTag, this, out playerScent))
            {
                enabled = false;
                
                return;
            }

            // get component from player
            playerInteraction = playerScent.GetComponent<PlayerInteraction>();
            
            activePrompts.Add(this);
        }

        // check cooldown message visibility
        public static bool IsShowingFor(PlayerScent source)
        {
            if (source == null || source.CooldownHintRemaining <= 0f)
                return false;

            foreach (ScentCooldownUI prompt in activePrompts)
            {
                if (prompt != null && prompt.isActiveAndEnabled &&
                    prompt.playerScent == source && prompt.promptText != null &&
                    
                    prompt.promptText.isActiveAndEnabled && !prompt.HasInteractionPrompt())
                    
                    return true;
            }

            return false;
        }

        private bool HasInteractionPrompt()
        {
            return playerInteraction != null && playerInteraction.isActiveAndEnabled &&
                (playerInteraction.IsAtDen || !string.IsNullOrWhiteSpace(playerInteraction.GetPrompt()));
        }

        private void LateUpdate()
        {
            if (promptText == null)
                return;

            // sleep, drinking, and other available interactions own this screen position
            float remaining = playerScent != null && !HasInteractionPrompt()
                ? playerScent.CooldownHintRemaining : 0f;
            
            int seconds = remaining > 0f ? Mathf.CeilToInt(remaining) : 0;

            if (seconds == displayedSeconds)
                return;

            displayedSeconds = seconds;
            
            promptText.text = seconds > 0 ? "Čuchanie o " + seconds + " s" : string.Empty;
        }

        private void OnDestroy()
        {
            activePrompts.Remove(this);
        }

        private void OnDisable()
        {
            activePrompts.Remove(this);
            
            displayedSeconds = -1;
            
            if (promptText != null)
                promptText.text = string.Empty;
        }
    }
}