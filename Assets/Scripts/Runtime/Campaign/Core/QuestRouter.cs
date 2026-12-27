using System.Collections.Generic;
using UnityEngine;

namespace WarGame.Campaign
{
    /// <summary>
    /// Interactive "Show Me" router translating QuestActionTargetKind into concrete UI modal/tab
    /// jumps, MapView switches, or smooth camera pans. Strictly enforces Fog of War: never leaks
    /// shrouded enemy armies, unspotted smugglers/bandits, or undiscovered hideouts.
    /// </summary>
    public static class QuestRouter
    {
        private static readonly Color CueGold = new Color(0.95f, 0.82f, 0.36f, 1f);
        private static readonly Color CueCyan = new Color(0.50f, 0.88f, 1f, 1f);

        public static void ExecuteShowMe(CampaignManager manager, QuestActionTargetKind target)
        {
            if (manager == null || manager.State == null) return;
            CampaignState state = manager.State;
            CongiaWorldBlueprint world = manager.World;
            LordState player = state.GetPlayerLord();

            CampaignActionRouter router = manager.ActionRouter ?? new CampaignActionRouter(manager);

            switch (target)
            {
                case QuestActionTargetKind.SwitchViewCampaign:
                    manager.CloseAllModals();
                    router.Dispatch(CampaignActionRoute.MapView(CampaignMapView.Campaign));
                    break;
                case QuestActionTargetKind.SwitchViewPolitics:
                    manager.CloseAllModals();
                    router.Dispatch(CampaignActionRoute.MapView(CampaignMapView.Politics));
                    break;
                case QuestActionTargetKind.SwitchViewEconomy:
                    manager.CloseAllModals();
                    router.Dispatch(CampaignActionRoute.MapView(CampaignMapView.Economy));
                    break;

                case QuestActionTargetKind.OpenWarhost:
                    router.Dispatch(CampaignActionRoute.OpenWarhost());
                    break;
                case QuestActionTargetKind.OpenEconomyMarkets:
                    router.Dispatch(CampaignActionRoute.MapView(CampaignMapView.Economy));
                    router.Dispatch(CampaignActionRoute.OpenEconomy((int)EconomyTab.Markets));
                    break;
                case QuestActionTargetKind.OpenEconomyArbitrage:
                    router.Dispatch(CampaignActionRoute.MapView(CampaignMapView.Economy));
                    router.Dispatch(CampaignActionRoute.OpenEconomy((int)EconomyTab.Arbitrage));
                    break;
                case QuestActionTargetKind.OpenEconomyCaravans:
                    router.Dispatch(CampaignActionRoute.MapView(CampaignMapView.Economy));
                    router.Dispatch(CampaignActionRoute.OpenEconomy((int)EconomyTab.Caravans));
                    break;
                case QuestActionTargetKind.OpenTreasuryFiscal:
                    router.Dispatch(CampaignActionRoute.OpenTreasury(0));
                    break;
                case QuestActionTargetKind.OpenTreasuryLoans:
                    router.Dispatch(CampaignActionRoute.OpenTreasury(1));
                    break;
                case QuestActionTargetKind.OpenPlayerFief:
                    OpenBestPlayerFief(manager, state, player);
                    break;

                case QuestActionTargetKind.OpenDynastyFamily:
                    router.Dispatch(CampaignActionRoute.OpenDynasty(DynastyTab.FamilyTree));
                    break;
                case QuestActionTargetKind.OpenDynastyCourtship:
                case QuestActionTargetKind.OpenDynastyTournaments:
                    router.Dispatch(CampaignActionRoute.OpenDynasty(DynastyTab.CourtshipAndTournaments));
                    break;
                case QuestActionTargetKind.OpenDynastyManor:
                    router.Dispatch(CampaignActionRoute.OpenDynasty(DynastyTab.ManorAndCouncil));
                    break;
                case QuestActionTargetKind.OpenDynastyEducation:
                    router.Dispatch(CampaignActionRoute.OpenDynasty(DynastyTab.Education));
                    break;
                case QuestActionTargetKind.OpenDynastyBalls:
                    router.Dispatch(CampaignActionRoute.OpenDynasty(DynastyTab.MarriagesAndBall));
                    break;
                case QuestActionTargetKind.OpenDynastyIntrigue:
                case QuestActionTargetKind.OpenDynastySpyNetworks:
                    router.Dispatch(CampaignActionRoute.OpenDynasty(DynastyTab.Intrigue));
                    break;
                case QuestActionTargetKind.OpenDynastyPrisoners:
                    router.Dispatch(CampaignActionRoute.OpenDynasty(DynastyTab.PrisonersAndHostages));
                    break;
                case QuestActionTargetKind.OpenDynastyUniversities:
                    router.Dispatch(CampaignActionRoute.OpenUniversities());
                    break;

                case QuestActionTargetKind.OpenPoliticsRealm:
                    router.Dispatch(CampaignActionRoute.MapView(CampaignMapView.Politics));
                    router.Dispatch(CampaignActionRoute.OpenPolitics(0));
                    break;
                case QuestActionTargetKind.OpenPoliticsMotions:
                    router.Dispatch(CampaignActionRoute.MapView(CampaignMapView.Politics));
                    router.Dispatch(CampaignActionRoute.OpenPolitics(1));
                    break;
                case QuestActionTargetKind.OpenPoliticsFactions:
                    router.Dispatch(CampaignActionRoute.MapView(CampaignMapView.Politics));
                    router.Dispatch(CampaignActionRoute.OpenPolitics(2));
                    break;

                case QuestActionTargetKind.OpenDiplomacyTrade:
                    router.Dispatch(CampaignActionRoute.OpenDiplomacy(1));
                    break;
                case QuestActionTargetKind.OpenDiplomacyWars:
                    router.Dispatch(CampaignActionRoute.OpenDiplomacy(2));
                    break;

                case QuestActionTargetKind.FocusPlayerArmy:
                    router.Dispatch(CampaignActionRoute.FocusArmy());
                    break;
                case QuestActionTargetKind.FocusOwnedFief:
                    manager.CloseAllModals();
                    FocusOwnedFief(manager, state, player);
                    break;
                case QuestActionTargetKind.FocusNeighborFief:
                    manager.CloseAllModals();
                    FocusNeighborFief(manager, state, world, player);
                    break;
                case QuestActionTargetKind.FocusActiveTournament:
                    manager.CloseAllModals();
                    FocusActiveTournament(manager, state);
                    break;
                case QuestActionTargetKind.FocusVisibleBandit:
                    manager.CloseAllModals();
                    FocusVisibleBand(manager, state, world, player, RogueBandKind.RoadBandits, "No visible bandits — scout the frontier roads.");
                    break;
                case QuestActionTargetKind.FocusVisibleSmuggler:
                    manager.CloseAllModals();
                    FocusVisibleBand(manager, state, world, player, RogueBandKind.Smugglers, "No visible smugglers — patrol border markets.");
                    break;
                case QuestActionTargetKind.FocusDiscoveredHideout:
                    manager.CloseAllModals();
                    FocusDiscoveredHideout(manager, state, world, player);
                    break;
                case QuestActionTargetKind.FocusActiveSiege:
                    manager.CloseAllModals();
                    FocusActiveSiege(manager, state, world, player);
                    break;
                case QuestActionTargetKind.FocusEnemyBorder:
                    manager.CloseAllModals();
                    FocusVisibleEnemyOrBorder(manager, state, world, player);
                    break;
            }

            manager.Sim?.PollQuestsNow();
            manager.RefreshQuestUI();
        }

        private static void OpenBestPlayerFief(CampaignManager manager, CampaignState state, LordState player)
        {
            if (player == null) return;
            List<FiefState> owned = state.GetFiefsOwnedByLord(player.id);
            if (owned.Count > 0 && owned[0] != null)
            {
                manager.SelectFief(owned[0].fiefId, focusCamera: true);
                return;
            }
            if (player.army != null && player.army.currentFiefId > 0)
            {
                manager.SelectFief(player.army.currentFiefId, focusCamera: true);
                return;
            }
            manager.FocusOnPlayerArmy();
        }

        private static void FocusOwnedFief(CampaignManager manager, CampaignState state, LordState player)
        {
            if (player == null) return;
            List<FiefState> owned = state.GetFiefsOwnedByLord(player.id);
            if (owned.Count > 0 && owned[0] != null)
                manager.FocusOnFief(owned[0].fiefId);
            else
                manager.FocusOnPlayerArmy();
        }

        private static void FocusNeighborFief(CampaignManager manager, CampaignState state, CongiaWorldBlueprint world, LordState player)
        {
            if (player?.army == null || world == null) { manager.FocusOnPlayerArmy(); return; }
            int curId = player.army.currentFiefId;
            CongiaFiefDef curDef = curId > 0 ? world.GetFief(curId) : null;
            if (curDef?.roadNeighbors != null && curDef.roadNeighbors.Length > 0)
            {
                int targetId = curDef.roadNeighbors[0];
                if (targetId > 0)
                {
                    manager.FocusOnFief(targetId);
                    manager.HudUI?.ShowToast("Double-click a destination fief to march your warhost.", CueGold);
                    return;
                }
            }
            manager.FocusOnPlayerArmy();
        }

        private static void FocusActiveTournament(CampaignManager manager, CampaignState state)
        {
            if (state.dynasty?.tournaments != null)
            {
                for (int i = 0; i < state.dynasty.tournaments.Count; i++)
                {
                    TournamentState t = state.dynasty.tournaments[i];
                    if (t != null && (t.status == TournamentStatus.Open || t.status == TournamentStatus.InProgress) && t.hostFiefId > 0)
                    {
                        manager.FocusOnFief(t.hostFiefId);
                        manager.HudUI?.ShowToast($"Tournament: {t.hostCityName}", CueGold);
                        return;
                    }
                }
            }
            manager.OpenDynastyModal((int)DynastyTab.CourtshipAndTournaments);
        }

        /// <summary>
        /// Fog of War guard: only pans to bands confirmed visible to the player.
        /// Falls back to player's warhost + scouting cue if shrouded or none active.
        /// </summary>
        private static void FocusVisibleBand(
            CampaignManager manager,
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState player,
            RogueBandKind kind,
            string fallbackCue)
        {
            if (RogueStateRegistry.TryGet(state, out RogueWorldState rogues) && rogues?.bands != null)
            {
                float bestDist = float.MaxValue;
                RogueBandState best = null;
                float px = player?.army != null ? player.army.worldX : 0f;
                float py = player?.army != null ? player.army.worldY : 0f;

                for (int i = 0; i < rogues.bands.Count; i++)
                {
                    RogueBandState b = rogues.bands[i];
                    if (b == null || b.kind != kind || b.status != RogueBandStatus.Active) continue;
                    if (!RogueBandEngine.IsBandVisibleToPlayer(state, world, b)) continue;

                    float dx = b.worldX - px;
                    float dy = b.worldY - py;
                    float d2 = dx * dx + dy * dy;
                    if (d2 < bestDist) { bestDist = d2; best = b; }
                }

                if (best != null && manager.MapCamera != null)
                {
                    manager.MapCamera.FocusOnWorldPos(new Vector2(best.worldX, best.worldY), 18f);
                    return;
                }
            }

            // Fog-safe fallback: never leak shrouded bands
            manager.SetMapView(CampaignMapView.Campaign);
            manager.FocusOnPlayerArmy();
            manager.HudUI?.ShowToast(fallbackCue, CueCyan);
        }

        /// <summary>
        /// Fog of War guard: only pans to hideouts where isDiscovered == true and !isCleared.
        /// </summary>
        private static void FocusDiscoveredHideout(CampaignManager manager, CampaignState state, CongiaWorldBlueprint world, LordState player)
        {
            if (RogueStateRegistry.TryGet(state, out RogueWorldState rogues) && rogues?.hideouts != null)
            {
                for (int i = 0; i < rogues.hideouts.Count; i++)
                {
                    RogueHideoutState h = rogues.hideouts[i];
                    if (h != null && !h.isCleared && h.isDiscovered && manager.MapCamera != null)
                    {
                        manager.MapCamera.FocusOnWorldPos(new Vector2(h.worldX, h.worldY), 18f);
                        return;
                    }
                }
            }

            manager.SetMapView(CampaignMapView.Campaign);
            manager.FocusOnPlayerArmy();
            manager.HudUI?.ShowToast("No discovered hideout — scout the frontier with your warhost.", CueCyan);
        }

        private static void FocusActiveSiege(CampaignManager manager, CampaignState state, CongiaWorldBlueprint world, LordState player)
        {
            if (player == null) return;
            if (state.fiefs != null)
            {
                for (int i = 0; i < state.fiefs.Count; i++)
                {
                    FiefState f = state.fiefs[i];
                    if (f != null && f.siege != null && f.siege.active &&
                        f.siege.besiegingKingdomId == player.kingdomId &&
                        CampaignIntelEngine.GetFiefVisibility(state, player.kingdomId, f.fiefId) != IntelVisibility.HardShroud)
                    {
                        manager.SetMapMode(MapMode.WarFronts);
                        manager.FocusOnFief(f.fiefId);
                        return;
                    }
                }
            }

            FocusVisibleEnemyOrBorder(manager, state, world, player);
        }

        private static void FocusVisibleEnemyOrBorder(CampaignManager manager, CampaignState state, CongiaWorldBlueprint world, LordState player)
        {
            manager.SetMapMode(MapMode.WarFronts);
            if (player != null && state.fiefs != null)
            {
                // Prefer a visible hostile fief border (never reveal completely shrouded armies)
                for (int i = 0; i < state.fiefs.Count; i++)
                {
                    FiefState f = state.fiefs[i];
                    if (f == null) continue;
                    if (DiplomacyTradeSystem.AreAtWar(state, player.kingdomId, f.EffectiveControllerKingdomId) &&
                        CampaignIntelEngine.GetFiefVisibility(state, player.kingdomId, f.fiefId) != IntelVisibility.HardShroud)
                    {
                        manager.FocusOnFief(f.fiefId);
                        return;
                    }
                }
            }

            manager.FocusOnPlayerArmy();
            manager.HudUI?.ShowToast("War Fronts enabled — advance to scout enemy borders.", CueCyan);
        }
    }
}
