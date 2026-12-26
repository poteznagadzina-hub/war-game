using UnityEngine;

namespace WarGame.Campaign
{
    /// <summary>
    /// Single source of truth for jumping to any Campaign UI screen/tab, switching Map Views (F1-F3),
    /// or panning the world camera with Fog-of-War safety guards.
    /// Used by ActionAlertsDropdownUI, CampaignHUD urgent banner, and future Quest "Show Me" buttons.
    /// </summary>
    public sealed class CampaignActionRouter
    {
        private readonly CampaignManager _manager;

        public CampaignActionRouter(CampaignManager manager)
        {
            _manager = manager;
        }

        public static bool Execute(CampaignActionRoute route)
        {
            CampaignManager mgr = CampaignManager.Instance;
            if (mgr == null)
                mgr = Object.FindAnyObjectByType<CampaignManager>();
            if (mgr == null || mgr.ActionRouter == null) return false;
            return mgr.ActionRouter.Dispatch(route);
        }

        public bool Dispatch(CampaignActionRoute route)
        {
            if (route == null || _manager == null || _manager.State == null)
                return false;

            switch (route.target)
            {
                case CampaignActionTarget.FocusPlayerArmy:
                    _manager.CloseAllModals();
                    _manager.FocusOnPlayerArmy();
                    return true;

                case CampaignActionTarget.FocusAndSelectFief:
                    _manager.CloseAllModals();
                    return TryFocusAndSelectFiefSafe(route.entityId, route.focusCamera);

                case CampaignActionTarget.OpenDynastyTab:
                    _manager.OpenDynastyModal(route.tabIndex);
                    return true;

                case CampaignActionTarget.OpenUniversities:
                    _manager.OpenUniversitiesPanel(route.entityId);
                    return true;

                case CampaignActionTarget.OpenEconomyTab:
                    _manager.OpenEconomyModal(route.tabIndex, route.entityId);
                    return true;

                case CampaignActionTarget.FocusMarketEconomy:
                    _manager.CloseAllModals();
                    _manager.SetMapView(CampaignMapView.Economy);
                    if (route.goodId > 0)
                        _manager.SetSelectedEconomyGood(route.goodId);
                    if (route.entityId > 0)
                        TryFocusAndSelectFiefSafe(route.entityId, route.focusCamera);
                    _manager.OpenEconomyModal(route.tabIndex, route.entityId);
                    return true;

                case CampaignActionTarget.OpenTreasuryTab:
                    _manager.OpenTreasuryModal(route.tabIndex);
                    return true;

                case CampaignActionTarget.OpenWarhost:
                    if (route.focusCamera)
                        _manager.FocusOnPlayerArmy();
                    _manager.OpenWarhostModal();
                    return true;

                case CampaignActionTarget.OpenPoliticsTab:
                    _manager.OpenPoliticsModal(route.tabIndex);
                    return true;

                case CampaignActionTarget.OpenDiplomacyTab:
                    _manager.OpenDiplomacyModal(route.tabIndex, route.entityId);
                    return true;

                case CampaignActionTarget.SwitchMapView:
                    _manager.SetMapView(route.mapView);
                    return true;

                case CampaignActionTarget.OpenCharacterSheet:
                    if (route.entityId > 0)
                        _manager.OpenCharacterSheet(route.entityId);
                    return route.entityId > 0;

                case CampaignActionTarget.OpenStatistics:
                    _manager.HudUI?.ShowToast("Statistics panel is not available in this build yet.", BloodlinesUIHelper.GoldAccent);
                    return false;

                case CampaignActionTarget.OpenGrandStory:
                    _manager.OpenPendingGrandStory();
                    return true;

                default:
                    return false;
            }
        }

        public bool TryFocusAndSelectFiefSafe(int fiefId, bool focusCamera = true)
        {
            if (fiefId <= 0 || _manager.State == null) return false;
            bool allowPan = focusCamera && IsFiefSafeToPan(fiefId);
            _manager.SelectFief(fiefId, focusCamera: allowPan);
            if (focusCamera && !allowPan)
                _manager.HudUI?.ShowToast("Location obscured by Fog of War.", BloodlinesUIHelper.MutedGrey);
            return true;
        }

        public bool TryFocusWorldPosSafe(Vector2 worldPos, int linkedFiefId = -1)
        {
            if (_manager.MapCamera == null || _manager.State == null) return false;
            if (linkedFiefId > 0 && !IsFiefSafeToPan(linkedFiefId))
                return false;
            _manager.MapCamera.FocusOnWorldPos(worldPos, 22f);
            return true;
        }

        private bool IsFiefSafeToPan(int fiefId)
        {
            CampaignState state = _manager.State;
            LordState player = state.GetPlayerLord();
            if (player == null) return true;
            FiefState fs = state.GetFief(fiefId);
            if (fs == null) return false;

            // Player-owned or allied-kingdom fiefs are always safe to focus
            if (fs.ownerLordId == player.id || fs.ownerKingdomId == player.kingdomId)
                return true;

            IntelVisibility vis = CampaignIntelEngine.GetFiefVisibility(state, player.kingdomId, fiefId);
            return vis == IntelVisibility.Live;
        }
    }
}
