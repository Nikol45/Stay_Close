// Akcie brloha deleguje existujucemu brlohu a SaveManageru.
using StayClose.Game.Core;
using StayClose.Game.Save;
using UnityEngine;

namespace StayClose.Game.UI
{
    public class DenPanel : MonoBehaviour
    {
        private InventoryPanel panel;
        private SaveManager saves;
        private void Awake()
        {
            panel = GetComponent<InventoryPanel>();
            SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out saves, false);
        }
        public void Sleep()
        {
            var den = panel.CurrentDen;
            if (den == null || !den.CanAccessStorage()) return;
            panel.Close();
            den.TrySleep();
        }
        public void Save()
        {
            if (saves != null) panel.ShowMessage(saves.TrySaveManual() ? "Hra ulozena." : "Ulozenie zlyhalo.");
        }
        public void Load()
        {
            if (saves != null && panel.CurrentDen != null && panel.CurrentDen.CanAccessStorage()
                && !saves.TryRestoreManual()) panel.ShowMessage("Ulozenie chyba alebo nie je kompatibilne s touto scenou.");
        }
    }
}
