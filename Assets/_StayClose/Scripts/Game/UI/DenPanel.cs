using StayClose.Game.Core;
using StayClose.Game.Cub;
using StayClose.Game.Den;
using StayClose.Game.Inventory;
using UnityEngine;

namespace StayClose.Game.UI
{
    [DisallowMultipleComponent, RequireComponent(typeof(DenController))]
    public class DenPanel : MonoBehaviour
    {
        private DenController den;
        private DenMenu menu;
        private GameController game;

        internal bool IsAvailable => isActiveAndEnabled && menu != null;
        public bool IsOpen() => IsAvailable && menu.IsOpen;

        private void Start()
        {
            den = GetComponent<DenController>();
            if (!SceneReferences.TryFindUnique(SceneReferences.GameControllerTag, this, out game, false)
                || game.DenMenu == null
                || !SceneReferences.TryFindUnique(SceneReferences.PlayerTag, this, out PlayerInventory inventory, false))
                return;

            menu = game.DenMenu;
            menu.Initialize(den, inventory);
        }

        public void Open()
        {
            if (!IsAvailable || IsOpen()) return;
            menu.Open();
            game.RefreshInputState();
        }

        // the older cub's inventory uses the same window as the storage
        internal void OpenCub(CubCare cub)
        {
            if (!IsAvailable || IsOpen()) return;
            menu.OpenCub(cub);
            game.RefreshInputState();
        }

        public void Close()
        {
            if (menu == null || !menu.IsOpen) return;
            menu.Close();
            game.RefreshInputState();
        }

        internal void Back()
        {
            if (IsOpen()) menu.Back();
        }

        internal bool ShowSuppliesMessage(string message) => IsOpen() && menu.ShowSuppliesMessage(message);

        private void LateUpdate()
        {
            if (!IsOpen()) return;
            bool canStayOpen = menu.Cub != null ? menu.Cub.CanOpenInventory() : den.CanOpenMenu();
            if (canStayOpen) menu.Refresh();
            else Close();
        }

        private void OnDisable() => Close();
    }
}
