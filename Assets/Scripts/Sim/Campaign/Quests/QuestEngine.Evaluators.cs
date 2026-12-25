using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public static partial class QuestEngine
    {
        private const float EarlyTreasuryThreshold = 500f;
        private const float LateTreasuryThreshold = 1200f;

        private static bool EvaluateTrigger(
            QuestId id,
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState player,
            QuestEventCounters c)
        {
            switch (id)
            {
                case QuestId.LayOfCongia:
                    return true; // Day 1

                case QuestId.BloodOnTheRoad:
                    return state.totalDays >= 3 || HasAnyVisibleRogueBandOrHideout(state, world, RogueBandKind.RoadBandits);

                case QuestId.MerchantsLedger:
                    return c.inspectedMarketEconomy || HasAnyVisibleRogueBand(state, world, RogueBandKind.Smugglers);

                case QuestId.NameWorthMarrying:
                    return !IsPlayerMarried(state, player) && HasActiveTournament(state);

                case QuestId.StonesAndCoin:
                    return state.GetFiefsOwnedByLord(player.id).Count >= 1 || player.gold >= EarlyTreasuryThreshold;

                case QuestId.UnderOneRoof:
                    return IsPlayerMarried(state, player) || HasUnlockedManor(state, player);

                case QuestId.NextGeneration:
                    return HasAnyLivingPlayerChild(state, player, out _);

                case QuestId.MasksAndWhispers:
                    return HasAnyRivalBond(state, player) || GetPlayerBanquetHallLevel(state, player) >= 1;

                case QuestId.CouncilFloor:
                    return IsEligibleForPolitics(state, player);

                case QuestId.SteelAndChains:
                    return state.GetActiveWarsForKingdom(player.kingdomId).Count > 0 || c.siegesInitiated > 0;

                case QuestId.EyesInTheDark:
                    return HasSpymasterOrHighIntrigueCouncillor(state, player) ||
                           state.GetActiveWarsForKingdom(player.kingdomId).Count > 0 ||
                           HasActiveSpyNetwork(state, player.kingdomId);

                case QuestId.HallsOfLearning:
                    return HasAccessibleUniversity(state, player) &&
                           (player.gold >= LateTreasuryThreshold || c.inspectedUniversity || HasPlayerUniversityStakeOrGrant(state, player));

                case QuestId.CrownOfCongia:
                    return player.rank >= NobleRank.Count ||
                           state.GetFiefsOwnedByLord(player.id).Count >= 3 ||
                           player.renown >= 120f ||
                           state.GetActiveWarsForKingdom(player.kingdomId).Count > 0;

                default:
                    return false;
            }
        }

        private static bool EvaluateSteps(
            QuestDefinition def,
            QuestProgressRecord rec,
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState player,
            QuestEventCounters c)
        {
            return EvaluateSteps(def, rec, state, world, player, c, out _);
        }

        private static bool EvaluateSteps(
            QuestDefinition def,
            QuestProgressRecord rec,
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState player,
            QuestEventCounters c,
            out bool anyChanged)
        {
            anyChanged = false;
            bool allRequiredDone = true;

            for (int i = 0; i < def.steps.Count; i++)
            {
                QuestStepDef stepDef = def.steps[i];
                QuestStepProgress prog = rec.steps[i];
                int raw = ComputeStepValue(def.id, i, state, world, player, c);
                int clamped = Math.Max(0, Math.Min(stepDef.targetCount, raw));
                bool done = clamped >= stepDef.targetCount;

                // Keep monotonic progress once a step completes
                if (prog.completed)
                {
                    clamped = stepDef.targetCount;
                    done = true;
                }

                if (prog.current != clamped || prog.completed != done)
                {
                    prog.current = clamped;
                    prog.completed = done;
                    anyChanged = true;
                }

                if (!stepDef.isOptional && !prog.completed)
                    allRequiredDone = false;
            }

            return allRequiredDone;
        }

        private static int ComputeStepValue(
            QuestId id,
            int stepIndex,
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState player,
            QuestEventCounters c)
        {
            switch (id)
            {
                case QuestId.LayOfCongia:
                    if (stepIndex == 0) return c.VisitedMapViewCount;
                    if (stepIndex == 1) return c.inspectedWarhostSupply ? 1 : 0;
                    if (stepIndex == 2) return c.marchedToAnotherFief ? 1 : 0;
                    break;

                case QuestId.BloodOnTheRoad:
                    if (stepIndex == 0) return HasBanditSkirmishWin(state, c) ? 1 : 0;
                    if (stepIndex == 1) return HasVeteranRegimentXp(state, player, c) ? 1 : 0;
                    if (stepIndex == 2) return HasClearedHideout(state, c) ? 1 : 0;
                    break;

                case QuestId.MerchantsLedger:
                    if (stepIndex == 0) return c.inspectedMarketEconomy ? 1 : 0;
                    if (stepIndex == 1) return (c.profitableSales > 0 || GetTrackedTradeProfit(state) > 0f) ? 1 : 0;
                    if (stepIndex == 2) return HasResolvedSmuggler(state, c) ? 1 : 0;
                    if (stepIndex == 3) return (c.caravansDispatched > 0 || HasPlayerCaravan(state, player)) ? 1 : 0;
                    break;

                case QuestId.NameWorthMarrying:
                    if (stepIndex == 0) return (c.tournamentsEntered > 0 || HasEnteredTournament(state, player)) ? 1 : 0;
                    if (stepIndex == 1) return (c.courtshipGiftsOrDedications > 0 || HasGiftOrDedication(state, player)) ? 1 : 0;
                    if (stepIndex == 2) return (c.rivalDuelsResolved > 0 || IsPlayerMarried(state, player)) ? 1 : 0;
                    break;

                case QuestId.StonesAndCoin:
                    if (stepIndex == 0) return (c.buildingsStarted > 0 || HasBuiltOrActiveConstruction(state, player)) ? 1 : 0;
                    if (stepIndex == 1) return (c.stewardToggles > 0 || HasStewardEnabledFief(state, player) || c.inspectedFiscalOrLoans) ? 1 : 0;
                    if (stepIndex == 2) return (c.inspectedFiscalOrLoans || HasPlayerLoan(state, player)) ? 1 : 0;
                    break;

                case QuestId.UnderOneRoof:
                    if (stepIndex == 0) return GetPlayerCouncilMemberCount(state, player) >= 1 ? 1 : 0;
                    if (stepIndex == 1) return HasManorRoomBuilt(state, player) ? 1 : 0;
                    break;

                case QuestId.NextGeneration:
                    if (stepIndex == 0) return HasChildWithTutorOrFocus(state, player) ? 1 : 0;
                    if (stepIndex == 1) return HasDesignatedHeir(state, player, requireAdult: false) ? 1 : 0;
                    if (stepIndex == 2) return (c.childAtWarOrTournament > 0 || HasTeenWarCompanion(state, player)) ? 1 : 0;
                    break;

                case QuestId.MasksAndWhispers:
                    if (stepIndex == 0) return (c.ballsHostedOrAttended > 0 || HasHostedActiveBall(state, player)) ? 1 : 0;
                    if (stepIndex == 1) return (c.secretsUncovered > 0 || HasDiscoveredSecret(state, player)) ? 1 : 0;
                    if (stepIndex == 2) return (c.plotsInitiated > 0 || HasPlayerPlot(state, player)) ? 1 : 0;
                    break;

                case QuestId.CouncilFloor:
                    if (stepIndex == 0) return c.inspectedFactions ? 1 : 0;
                    if (stepIndex == 1) return (c.councilMotionsLobbied > 0 || HasPlayerVotedMotion(state, player)) ? 1 : 0;
                    if (stepIndex == 2) return (c.tradePactsOrTariffsSigned > 0 || HasKingdomTradeDealOrEmbargo(state, player.kingdomId)) ? 1 : 0;
                    break;

                case QuestId.SteelAndChains:
                    if (stepIndex == 0) return (c.siegesInitiated > 0 || (player.army != null && player.army.isInSiege)) ? 1 : 0;
                    if (stepIndex == 1) return (c.desertersHired > 0 || c.fieldBattlesWon > 0 || HasDeserterCohort(state) || GetTrackedBattlesWon(state) > 0) ? 1 : 0;
                    if (stepIndex == 2) return (c.ransomOrCaptiveNegotiated > 0 || HasCaptiveOrRansom(state, player)) ? 1 : 0;
                    break;

                case QuestId.EyesInTheDark:
                    if (stepIndex == 0) return HasActiveSpyNetwork(state, player.kingdomId) ? 1 : 0;
                    if (stepIndex == 1) return (int)Math.Floor(GetMaxSpyNetworkStrength(state, player.kingdomId));
                    if (stepIndex == 2) return c.spyOpsExecuted > 0 ? 1 : 0;
                    break;

                case QuestId.HallsOfLearning:
                    if (stepIndex == 0) return c.inspectedUniversity ? 1 : 0;
                    if (stepIndex == 1) return (c.researchGrantsFunded > 0 || HasPlayerUniversityStakeOrGrant(state, player)) ? 1 : 0;
                    if (stepIndex == 2) return HasCompletedHouseResearch(state, player) ? 1 : 0;
                    break;

                case QuestId.CrownOfCongia:
                    if (stepIndex == 0) return (player.rank >= NobleRank.Count || state.GetFiefsOwnedByLord(player.id).Count >= 3) ? 1 : 0;
                    if (stepIndex == 1) return (c.peaceTreatiesSigned > 0 || c.independenceDeclared > 0 || player.isRuler) ? 1 : 0;
                    if (stepIndex == 2) return HasDesignatedHeir(state, player, requireAdult: true) ? 1 : 0;
                    break;
            }
            return 0;
        }

        // ----------------------------------------------------------------
        // State Query Helpers
        // ----------------------------------------------------------------

        private static bool IsPlayerMarried(CampaignState state, LordState player)
        {
            DynastyCharacter head = state.dynasty?.GetHouseHead(player.id);
            if (head == null) return false;
            return head.spouseCharId > 0;
        }

        private static bool HasAnyLivingPlayerChild(CampaignState state, LordState player, out DynastyCharacter firstChild)
        {
            firstChild = null;
            DynastyCharacter head = state.dynasty?.GetHouseHead(player.id);
            if (head == null || state.dynasty.characters == null) return false;
            for (int i = 0; i < state.dynasty.characters.Count; i++)
            {
                DynastyCharacter ch = state.dynasty.characters[i];
                if (ch == null || !ch.isAlive) continue;
                if (ch.fatherCharId == head.charId || ch.motherCharId == head.charId)
                {
                    firstChild = ch;
                    return true;
                }
            }
            return false;
        }

        private static bool HasChildWithTutorOrFocus(CampaignState state, LordState player)
        {
            DynastyCharacter head = state.dynasty?.GetHouseHead(player.id);
            if (head == null || state.dynasty.characters == null) return false;
            for (int i = 0; i < state.dynasty.characters.Count; i++)
            {
                DynastyCharacter ch = state.dynasty.characters[i];
                if (ch == null || !ch.isAlive) continue;
                if (ch.fatherCharId == head.charId || ch.motherCharId == head.charId)
                {
                    if (ch.tutorTier != TutorTier.None || ch.activeTrainingTrack != TrainingTrack.None || ch.isSelfTrained)
                        return true;
                }
            }
            return false;
        }

        private static bool HasDesignatedHeir(CampaignState state, LordState player, bool requireAdult)
        {
            if (state.dynasty?.characters == null) return false;
            for (int i = 0; i < state.dynasty.characters.Count; i++)
            {
                DynastyCharacter ch = state.dynasty.characters[i];
                if (ch == null || !ch.isAlive || !ch.isHeir) continue;
                if (ch.originHouseLordId == player.id || ch.lordId == player.id)
                {
                    if (!requireAdult || ch.age >= 18) return true;
                }
            }
            return false;
        }

        private static bool HasTeenWarCompanion(CampaignState state, LordState player)
        {
            DynastyCharacter head = state.dynasty?.GetHouseHead(player.id);
            if (head == null || state.dynasty.characters == null) return false;
            for (int i = 0; i < state.dynasty.characters.Count; i++)
            {
                DynastyCharacter ch = state.dynasty.characters[i];
                if (ch == null || !ch.isAlive || ch.age < 14) continue;
                if ((ch.fatherCharId == head.charId || ch.motherCharId == head.charId) && ch.isWarCompanion)
                    return true;
            }
            return false;
        }

        private static bool HasUnlockedManor(CampaignState state, LordState player)
        {
            if (state.dynasty == null) return false;
            HouseManorState manor = state.dynasty.GetManor(player.id);
            return manor != null && manor.seatFiefId > 0;
        }

        private static int GetPlayerBanquetHallLevel(CampaignState state, LordState player)
        {
            HouseManorState manor = state.dynasty?.GetManor(player.id);
            return manor != null ? manor.banquetHallLevel : 0;
        }

        private static bool HasManorRoomBuilt(CampaignState state, LordState player)
        {
            HouseManorState manor = state.dynasty?.GetManor(player.id);
            if (manor == null) return false;
            return manor.libraryLevel >= 1 || manor.banquetHallLevel >= 1 || manor.dungeonLevel >= 1 || manor.councilRoomLevel >= 2;
        }

        private static int GetPlayerCouncilMemberCount(CampaignState state, LordState player)
        {
            if (state.dynasty?.characters == null) return 0;
            int count = 0;
            for (int i = 0; i < state.dynasty.characters.Count; i++)
            {
                DynastyCharacter ch = state.dynasty.characters[i];
                if (ch != null && ch.isAlive && ch.isCouncilMember && ch.councilHouseLordId == player.id)
                    count++;
            }
            return count;
        }

        private static bool HasAnyRivalBond(CampaignState state, LordState player)
        {
            DynastyCharacter head = state.dynasty?.GetHouseHead(player.id);
            if (head == null || state.dynasty.bonds == null) return false;
            for (int i = 0; i < state.dynasty.bonds.Count; i++)
            {
                CharacterBond b = state.dynasty.bonds[i];
                if (b == null || (b.charAId != head.charId && b.charBId != head.charId)) continue;
                if (b.bondTypes != null && (b.bondTypes.Contains(BondType.Rival) || b.bondTypes.Contains(BondType.Nemesis)))
                    return true;
            }
            return false;
        }

        private static bool HasActiveTournament(CampaignState state)
        {
            if (state.dynasty?.tournaments == null) return false;
            for (int i = 0; i < state.dynasty.tournaments.Count; i++)
            {
                TournamentState t = state.dynasty.tournaments[i];
                if (t != null && (t.status == TournamentStatus.Open || t.status == TournamentStatus.InProgress))
                    return true;
            }
            return false;
        }

        private static bool HasEnteredTournament(CampaignState state, LordState player)
        {
            if (state.dynasty?.tournaments != null)
            {
                for (int i = 0; i < state.dynasty.tournaments.Count; i++)
                {
                    TournamentState t = state.dynasty.tournaments[i];
                    if (t != null && t.playerEntered && t.enteredHouseLordId == player.id)
                        return true;
                }
            }
            return state.dynasty?.tournamentHistory != null && state.dynasty.tournamentHistory.Count > 0;
        }

        private static bool HasGiftOrDedication(CampaignState state, LordState player)
        {
            if (state.dynasty?.courtships != null)
            {
                for (int i = 0; i < state.dynasty.courtships.Count; i++)
                {
                    ActiveCourtshipRecord cr = state.dynasty.courtships[i];
                    if (cr != null && cr.suitorHouseLordId == player.id && (cr.giftsGiven > 0 || cr.tournamentDedications > 0))
                        return true;
                }
            }
            if (state.dynasty?.tournaments != null)
            {
                for (int i = 0; i < state.dynasty.tournaments.Count; i++)
                {
                    TournamentState t = state.dynasty.tournaments[i];
                    if (t != null && t.enteredHouseLordId == player.id && t.victoryDedicated)
                        return true;
                }
            }
            return false;
        }

        private static bool IsEligibleForPolitics(CampaignState state, LordState player)
        {
            if (player.kingdomId <= 0) return false;
            if (state.GetFiefsOwnedByLord(player.id).Count >= 1) return true;
            if (state.motions != null)
            {
                for (int i = 0; i < state.motions.Count; i++)
                {
                    PoliticalMotion m = state.motions[i];
                    if (m != null && !m.resolved && m.kingdomId == player.kingdomId)
                        return true;
                }
            }
            return false;
        }

        private static bool HasPlayerVotedMotion(CampaignState state, LordState player)
        {
            if (state.motions == null) return false;
            for (int i = 0; i < state.motions.Count; i++)
            {
                PoliticalMotion m = state.motions[i];
                if (m != null && m.HasLordVoted(player.id)) return true;
            }
            return false;
        }

        private static bool HasKingdomTradeDealOrEmbargo(CampaignState state, int kingdomId)
        {
            if (state.tradeDeals == null || kingdomId <= 0) return false;
            for (int i = 0; i < state.tradeDeals.Count; i++)
            {
                KingdomTradeDeal td = state.tradeDeals[i];
                if (td != null && (td.kingdomA == kingdomId || td.kingdomB == kingdomId) &&
                    (td.isTradePact || td.isEmbargo || td.tariffRate > 0.001f))
                    return true;
            }
            return false;
        }

        private static bool HasAnyVisibleRogueBandOrHideout(CampaignState state, CongiaWorldBlueprint world, RogueBandKind kind)
        {
            if (HasAnyVisibleRogueBand(state, world, kind)) return true;
            if (!RogueStateRegistry.TryGet(state, out RogueWorldState rogues) || rogues?.hideouts == null)
                return false;
            for (int i = 0; i < rogues.hideouts.Count; i++)
            {
                RogueHideoutState h = rogues.hideouts[i];
                if (h != null && !h.isCleared && h.isDiscovered) return true;
            }
            return false;
        }

        private static bool HasAnyVisibleRogueBand(CampaignState state, CongiaWorldBlueprint world, RogueBandKind kind)
        {
            if (!RogueStateRegistry.TryGet(state, out RogueWorldState rogues) || rogues?.bands == null)
                return false;
            for (int i = 0; i < rogues.bands.Count; i++)
            {
                RogueBandState b = rogues.bands[i];
                if (b != null && b.status == RogueBandStatus.Active && b.kind == kind &&
                    RogueBandEngine.IsBandVisibleToPlayer(state, world, b))
                    return true;
            }
            return false;
        }

        private static bool HasBanditSkirmishWin(CampaignState state, QuestEventCounters c)
        {
            if (RogueStateRegistry.TryGet(state, out RogueWorldState rogues) && rogues.totalBandsCleared > 0)
                return true;
            if (CampaignStatsTracker.TryGet(state, out CampaignStatsData stats) && stats.banditsCleared > 0)
                return true;
            return c.fieldBattlesWon > 0;
        }

        private static bool HasVeteranRegimentXp(CampaignState state, LordState player, QuestEventCounters c)
        {
            if (c.veteranXpEarned > 0) return true;
            if (CampaignStatsTracker.TryGet(state, out CampaignStatsData stats) && stats.veteranPromotions > 0)
                return true;
            if (RegimentEngine.TryGetArchive(state, out RegimentArchive archive) && archive?.regiments != null)
            {
                for (int i = 0; i < archive.regiments.Count; i++)
                {
                    RegimentRecord r = archive.regiments[i];
                    if (r != null && r.ownerLordId == player.id && (r.xp > 0f || r.rank > VeterancyRank.Recruit))
                        return true;
                }
            }
            return false;
        }

        private static bool HasClearedHideout(CampaignState state, QuestEventCounters c)
        {
            if (c.hideoutsCleared > 0) return true;
            return RogueStateRegistry.TryGet(state, out RogueWorldState rogues) && rogues.totalHideoutsCleared > 0;
        }

        private static bool HasResolvedSmuggler(CampaignState state, QuestEventCounters c)
        {
            if (c.smugglerEncountersResolved > 0) return true;
            if (RogueStateRegistry.TryGet(state, out RogueWorldState rogues) && rogues.totalBribesTaken > 0)
                return true;
            return false;
        }

        private static float GetTrackedTradeProfit(CampaignState state)
        {
            return CampaignStatsTracker.TryGet(state, out CampaignStatsData s) ? s.tradeProfit : 0f;
        }

        private static int GetTrackedBattlesWon(CampaignState state)
        {
            return CampaignStatsTracker.TryGet(state, out CampaignStatsData s) ? s.battlesWon : 0;
        }

        private static bool HasPlayerCaravan(CampaignState state, LordState player)
        {
            if (state.economy?.caravans == null) return false;
            for (int i = 0; i < state.economy.caravans.Count; i++)
            {
                TradeCaravan cv = state.economy.caravans[i];
                if (cv != null && cv.ownerLordId == player.id) return true;
            }
            return false;
        }

        private static bool HasBuiltOrActiveConstruction(CampaignState state, LordState player)
        {
            List<FiefState> owned = state.GetFiefsOwnedByLord(player.id);
            for (int i = 0; i < owned.Count; i++)
            {
                FiefState f = owned[i];
                if (f != null && f.hasActiveConstruction) return true;
            }
            return false;
        }

        private static bool HasStewardEnabledFief(CampaignState state, LordState player)
        {
            List<FiefState> owned = state.GetFiefsOwnedByLord(player.id);
            for (int i = 0; i < owned.Count; i++)
            {
                if (owned[i] != null && owned[i].stewardAutoManage) return true;
            }
            return false;
        }

        private static bool HasPlayerLoan(CampaignState state, LordState player)
        {
            if (state.economy?.loans == null) return false;
            for (int i = 0; i < state.economy.loans.Count; i++)
            {
                LoanState ln = state.economy.loans[i];
                if (ln != null && ln.borrowerLordId == player.id) return true;
            }
            return false;
        }

        private static bool HasHostedActiveBall(CampaignState state, LordState player)
        {
            return state.dynasty != null && state.dynasty.hasActiveBall &&
                   state.dynasty.activeBall != null && state.dynasty.activeBall.hostLordId == player.id;
        }

        private static bool HasDiscoveredSecret(CampaignState state, LordState player)
        {
            if (state.dynasty?.secrets == null) return false;
            for (int i = 0; i < state.dynasty.secrets.Count; i++)
            {
                SecretRecord s = state.dynasty.secrets[i];
                if (s != null && s.isDiscovered && (s.ownerHouseLordId == player.id || s.ownerHouseLordId <= 0))
                    return true;
            }
            return false;
        }

        private static bool HasPlayerPlot(CampaignState state, LordState player)
        {
            if (state.dynasty?.plots == null) return false;
            for (int i = 0; i < state.dynasty.plots.Count; i++)
            {
                IntriguePlot p = state.dynasty.plots[i];
                if (p != null && p.plotterHouseLordId == player.id) return true;
            }
            return false;
        }

        private static bool HasDeserterCohort(CampaignState state)
        {
            return RogueStateRegistry.TryGet(state, out RogueWorldState r) &&
                   r.recruitedDeserters != null && r.recruitedDeserters.Count > 0;
        }

        private static bool HasCaptiveOrRansom(CampaignState state, LordState player)
        {
            if (CampaignStatsTracker.TryGet(state, out CampaignStatsData s) && (s.noblesCaptured > 0 || s.ransomIncome > 0f))
                return true;
            if (state.dynasty?.captives == null) return false;
            for (int i = 0; i < state.dynasty.captives.Count; i++)
            {
                CaptivityRecord r = state.dynasty.captives[i];
                if (r != null && r.captorHouseLordId == player.id) return true;
            }
            return false;
        }

        private static bool HasSpymasterOrHighIntrigueCouncillor(CampaignState state, LordState player)
        {
            if (state.dynasty?.characters == null) return false;
            for (int i = 0; i < state.dynasty.characters.Count; i++)
            {
                DynastyCharacter ch = state.dynasty.characters[i];
                if (ch != null && ch.isAlive && ch.isCouncilMember && ch.councilHouseLordId == player.id && ch.intrigue >= 5)
                    return true;
            }
            return false;
        }

        private static bool HasActiveSpyNetwork(CampaignState state, int kingdomId)
        {
            if (state.dynasty?.intel?.spyNetworks == null || kingdomId <= 0) return false;
            for (int i = 0; i < state.dynasty.intel.spyNetworks.Count; i++)
            {
                SpyNetworkState net = state.dynasty.intel.spyNetworks[i];
                if (net != null && net.isActive && net.ownerKingdomId == kingdomId) return true;
            }
            return false;
        }

        private static float GetMaxSpyNetworkStrength(CampaignState state, int kingdomId)
        {
            float best = 0f;
            if (state.dynasty?.intel?.spyNetworks == null || kingdomId <= 0) return best;
            for (int i = 0; i < state.dynasty.intel.spyNetworks.Count; i++)
            {
                SpyNetworkState net = state.dynasty.intel.spyNetworks[i];
                if (net != null && net.isActive && net.ownerKingdomId == kingdomId && net.strength > best)
                    best = net.strength;
            }
            return best;
        }

        private static bool HasAccessibleUniversity(CampaignState state, LordState player)
        {
            return state.dynasty?.universities != null && state.dynasty.universities.Count > 0;
        }

        private static bool HasPlayerUniversityStakeOrGrant(CampaignState state, LordState player)
        {
            if (state.dynasty?.universities == null) return false;
            for (int i = 0; i < state.dynasty.universities.Count; i++)
            {
                UniversityState u = state.dynasty.universities[i];
                if (u == null) continue;
                if (u.founderLordId == player.id) return true;
                if (u.stakes != null)
                {
                    for (int s = 0; s < u.stakes.Count; s++)
                        if (u.stakes[s] != null && u.stakes[s].lordId == player.id && u.stakes[s].percent > 0) return true;
                }
                if (u.activeGrants != null)
                {
                    for (int g = 0; g < u.activeGrants.Count; g++)
                        if (u.activeGrants[g] != null && u.activeGrants[g].sponsorLordId == player.id) return true;
                }
                if (u.faculty != null)
                {
                    for (int f = 0; f < u.faculty.Count; f++)
                        if (u.faculty[f] != null && u.faculty[f].isDynastyMember) return true;
                }
            }
            return false;
        }

        private static bool HasCompletedHouseResearch(CampaignState state, LordState player)
        {
            return state.dynasty?.houseResearchUnlocks != null && state.dynasty.houseResearchUnlocks.Count > 0;
        }
    }
}
