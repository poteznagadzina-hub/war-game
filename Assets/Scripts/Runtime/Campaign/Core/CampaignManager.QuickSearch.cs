using UnityEngine;

namespace WarGame.Campaign
{
    public partial class CampaignManager
    {
        public QuickSearchOverlayUI QuickSearchUI { get; private set; }

        private void InitializeQuickSearchUI(Transform canvasRoot, BloodlinesUITheme theme)
        {
            QuickSearchUI = gameObject.AddComponent<QuickSearchOverlayUI>();
            QuickSearchUI.Initialize(canvasRoot, theme, this);
        }

        /// <summary>
        /// Single extensible check for modals that must block Quick-Search triggers (Ctrl+F / '/').
        /// </summary>
        public bool IsAnyBlockingModalOpen()
        {
            if (OptionsMenuUI.IsOpen) return true;
            if (SaveSlotModalUI.IsOpen) return true;
            if (GlossaryUI != null && GlossaryUI.IsOpen) return true;
            if (TournamentMiniGame != null && TournamentMiniGame.IsOpen) return true;
            if (EncounterModal != null && EncounterModal.IsOpen) return true;
            if (HudUI != null && (HudUI.IsPauseMenuOpen || HudUI.IsSaveModalOpen)) return true;
            if (CharacterCreation != null && CharacterCreation.IsOpen) return true;
            if (LegacySummary != null && LegacySummary.IsOpen) return true;
            return false;
        }

        private void HandleQuickSearchHotkeyInput()
        {
            if (QuickSearchUI == null || State == null) return;
            if (QuickSearchOverlayUI.IsOpen) return;
            if (CampaignInputGuard.IsHotkeyBlocked()) return;
            if (IsAnyBlockingModalOpen()) return;

            bool ctrlHeld = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            bool ctrlF = ctrlHeld && Input.GetKeyDown(KeyCode.F);
            bool plainSlash = !ctrlHeld && !shiftHeld && Input.GetKeyDown(KeyCode.Slash);

            if (ctrlF || plainSlash)
            {
                QuickSearchUI.Open(triggeredBySlash: plainSlash);
            }
        }

        public SaveSlotMetadata GetLatestValidSave()
        {
            return SaveStore != null ? SaveStore.GetLatestValidSave() : null;
        }

        public bool HasAnyValidSavedCampaign()
        {
            return GetLatestValidSave() != null;
        }
    }
}
