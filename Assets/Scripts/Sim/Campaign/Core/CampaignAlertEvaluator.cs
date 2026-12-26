using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Pure headless evaluator for the 3-tier Campaign Action Alerts ("Issues") dropdown,
    /// state-change dismissal signatures, and progressive late-game UI tab unlocks.
    /// Never leaks Fog of War / Hard Shroud intelligence.
    /// </summary>
    public static class CampaignAlertEvaluator
    {
        public const float LowSupplyDaysThreshold = 6f;
        public const float CriticalSupplyDaysThreshold = 2f;
        public const float UniversityWealthUnlockThreshold = 1500f;
        public const int SpymasterIntrigueThreshold = 5;

        public const string TooltipManorCouncil = "Unlocks when you marry or own a fief.";
        public const string TooltipPrisoners = "Unlocks when you hold a captive or hostage.";
        public const string TooltipSpyNetworks = "Unlocks when a Spymaster is seated or war/rivalry begins.";
        public const string TooltipUniversities = "Unlocks with mid-game wealth or an eligible scholar child.";

        public static List<CampaignAlertItem> EvaluateAlerts(
            CampaignState state,
            CongiaWorldBlueprint world,
            CampaignFeatureFlags flagsOverride = null,
            bool includeDismissed = false)
        {
            var results = new List<CampaignAlertItem>(16);
            if (state == null) return results;

            LordState player = state.GetPlayerLord();
            if (player == null) return results;

            CampaignFeatureFlags flags = flagsOverride ?? CampaignFeatureFlagsRegistry.Get(state);
            CampaignAlertStateData alertData = CampaignAlertTracker.GetOrCreate(state);
            DynastyCharacter head = state.dynasty != null ? state.dynasty.GetHouseHead(player.id) : null;

            // --- Tier 1: Urgent (Red) ---
            EvaluateSupplyAlert(state, world, player, results);
            EvaluateSiegeAlerts(state, world, player, results);
            EvaluateImprisonmentAlert(state, player, head, results);
            EvaluateLoanDefaultAlerts(state, player, results);
            EvaluateGrandStoryAlerts(state, flags, results);

            // --- Tier 2: Action (Amber) ---
            EvaluateHeirAndMarriageAlert(state, player, head, results);
            EvaluateEmptyCouncilSeatAlert(state, player, results);
            EvaluateChildTutorAlerts(state, player, head, results);
            EvaluateCaptiveRansomAlerts(state, player, results);
            EvaluateIdleWarhostAlert(state, world, player, results);

            // --- Tier 3: Opportunity (Gold) ---
            if (flags.enableTournaments)
                EvaluateTournamentAlerts(state, player, results);
            if (flags.enableSpyNetworks)
                EvaluateSpyNetworkAlerts(state, player, results);
            EvaluateManorUpgradeAlert(state, player, results);
            if (flags.enableUniversities)
                EvaluateUniversityGrantAlerts(state, player, results);

            // Filter dismissed signatures unless requested
            if (!includeDismissed && alertData.dismissedSignatures.Count > 0)
            {
                for (int i = results.Count - 1; i >= 0; i--)
                {
                    if (alertData.dismissedSignatures.Contains(results[i].stateSignature))
                        results.RemoveAt(i);
                }
            }

            results.Sort(CompareAlerts);
            return results;
        }

        public static int CountDismissedActive(
            CampaignState state,
            CongiaWorldBlueprint world,
            CampaignFeatureFlags flagsOverride = null)
        {
            if (state == null) return 0;
            CampaignAlertStateData data = CampaignAlertTracker.GetOrCreate(state);
            if (data.dismissedSignatures.Count == 0) return 0;

            List<CampaignAlertItem> all = EvaluateAlerts(state, world, flagsOverride, includeDismissed: true);
            int count = 0;
            for (int i = 0; i < all.Count; i++)
            {
                if (data.dismissedSignatures.Contains(all[i].stateSignature))
                    count++;
            }
            return count;
        }

        public static bool IsAlertDismissed(CampaignState state, string stateSignature)
        {
            if (state == null || string.IsNullOrEmpty(stateSignature)) return false;
            CampaignAlertStateData data = CampaignAlertTracker.GetOrCreate(state);
            return data.dismissedSignatures.Contains(stateSignature);
        }

        public static void DismissAlert(CampaignState state, string stateSignature)
        {
            if (state == null || string.IsNullOrEmpty(stateSignature)) return;
            CampaignAlertStateData data = CampaignAlertTracker.GetOrCreate(state);
            if (!data.dismissedSignatures.Contains(stateSignature))
                data.dismissedSignatures.Add(stateSignature);
        }

        public static void RestoreAllDismissed(CampaignState state)
        {
            if (state == null) return;
            CampaignAlertStateData data = CampaignAlertTracker.GetOrCreate(state);
            data.dismissedSignatures.Clear();
        }

        public static AlertSeverity GetHighestSeverity(List<CampaignAlertItem> alerts)
        {
            AlertSeverity best = AlertSeverity.Opportunity;
            if (alerts == null || alerts.Count == 0) return best;
            for (int i = 0; i < alerts.Count; i++)
            {
                if (alerts[i].severity < best)
                    best = alerts[i].severity;
            }
            return best;
        }

        // ----------------------------------------------------------------
        // Progressive UI Tab Unlock Evaluation
        // ----------------------------------------------------------------

        public static Dictionary<ProgressiveTabId, TabUnlockStatus> EvaluateTabUnlocks(
            CampaignState state,
            bool unlockAllFromDayOne = false)
        {
            var map = new Dictionary<ProgressiveTabId, TabUnlockStatus>(4);
            map[ProgressiveTabId.ManorAndCouncil] = EvaluateSingleTab(state, ProgressiveTabId.ManorAndCouncil, unlockAllFromDayOne);
            map[ProgressiveTabId.PrisonersAndHostages] = EvaluateSingleTab(state, ProgressiveTabId.PrisonersAndHostages, unlockAllFromDayOne);
            map[ProgressiveTabId.SpyNetworks] = EvaluateSingleTab(state, ProgressiveTabId.SpyNetworks, unlockAllFromDayOne);
            map[ProgressiveTabId.Universities] = EvaluateSingleTab(state, ProgressiveTabId.Universities, unlockAllFromDayOne);
            return map;
        }

        public static TabUnlockStatus EvaluateSingleTab(
            CampaignState state,
            ProgressiveTabId tabId,
            bool unlockAllFromDayOne = false)
        {
            string tooltip = GetLockedTooltip(tabId);
            bool unlocked = unlockAllFromDayOne || CheckTabUnlockCondition(state, tabId);
            bool seen = false;
            if (state != null && CampaignAlertTracker.TryGet(state, out CampaignAlertStateData data))
                seen = data.seenUnlockedTabs.Contains((int)tabId);

            return new TabUnlockStatus
            {
                tabId = tabId,
                isUnlocked = unlocked,
                isNewlyUnlocked = unlocked && !unlockAllFromDayOne && !seen,
                lockedTooltip = tooltip
            };
        }

        public static void MarkTabSeenUnlocked(CampaignState state, ProgressiveTabId tabId)
        {
            if (state == null) return;
            CampaignAlertStateData data = CampaignAlertTracker.GetOrCreate(state);
            int key = (int)tabId;
            if (!data.seenUnlockedTabs.Contains(key))
                data.seenUnlockedTabs.Add(key);
        }

        public static string GetLockedTooltip(ProgressiveTabId tabId)
        {
            switch (tabId)
            {
                case ProgressiveTabId.ManorAndCouncil: return TooltipManorCouncil;
                case ProgressiveTabId.PrisonersAndHostages: return TooltipPrisoners;
                case ProgressiveTabId.SpyNetworks: return TooltipSpyNetworks;
                case ProgressiveTabId.Universities: return TooltipUniversities;
                default: return string.Empty;
            }
        }

        private static bool CheckTabUnlockCondition(CampaignState state, ProgressiveTabId tabId)
        {
            if (state == null) return false;
            LordState player = state.GetPlayerLord();
            if (player == null) return false;
            DynastyCharacter head = state.dynasty != null ? state.dynasty.GetHouseHead(player.id) : null;

            switch (tabId)
            {
                case ProgressiveTabId.ManorAndCouncil:
                {
                    bool married = head != null && head.spouseCharId > 0;
                    bool ownsFief = state.GetFiefsOwnedByLord(player.id).Count > 0;
                    return married || ownsFief;
                }
                case ProgressiveTabId.PrisonersAndHostages:
                {
                    if (CaptivitySystem.IsPlayerImprisoned(state)) return true;
                    List<CaptivityRecord> held = CaptivitySystem.GetPrisonersHeldByHouse(state, player.id);
                    return held != null && held.Count > 0;
                }
                case ProgressiveTabId.SpyNetworks:
                {
                    // Unlocked when a Spymaster-caliber councillor is seated, active war, active rivalry/plot, or live spy network
                    if (HasActiveSpyNetwork(state, player.kingdomId)) return true;
                    if (HasSeatedSpymaster(state, player.id)) return true;
                    List<WarState> wars = state.GetActiveWarsForKingdom(player.kingdomId);
                    if (wars != null && wars.Count > 0) return true;
                    if (HasActiveRivalryOrPlot(state, head)) return true;
                    return false;
                }
                case ProgressiveTabId.Universities:
                {
                    if (player.gold >= UniversityWealthUnlockThreshold) return true;
                    if (HasUniversityStakeOrEnrollment(state, player, head)) return true;
                    if (HasEligibleScholarChild(state, player.id, head)) return true;
                    return false;
                }
                default:
                    return true;
            }
        }

        private static bool HasActiveSpyNetwork(CampaignState state, int kingdomId)
        {
            if (state.dynasty?.intel?.spyNetworks == null) return false;
            for (int i = 0; i < state.dynasty.intel.spyNetworks.Count; i++)
            {
                SpyNetworkState net = state.dynasty.intel.spyNetworks[i];
                if (net != null && net.isActive && net.ownerKingdomId == kingdomId)
                    return true;
            }
            return false;
        }

        private static bool HasSeatedSpymaster(CampaignState state, int playerLordId)
        {
            HouseManorState manor = state.dynasty != null ? state.dynasty.GetManor(playerLordId) : null;
            if (manor?.councilMemberCharIds == null) return false;
            for (int i = 0; i < manor.councilMemberCharIds.Count; i++)
            {
                DynastyCharacter c = state.dynasty.GetCharacter(manor.councilMemberCharIds[i]);
                if (c != null && c.isAlive && c.intrigue >= SpymasterIntrigueThreshold)
                    return true;
            }
            return false;
        }

        private static bool HasActiveRivalryOrPlot(CampaignState state, DynastyCharacter head)
        {
            if (state.dynasty?.plots != null)
            {
                for (int i = 0; i < state.dynasty.plots.Count; i++)
                {
                    IntriguePlot p = state.dynasty.plots[i];
                    if (p != null && p.isActive) return true;
                }
            }
            if (head != null && state.dynasty?.bonds != null)
            {
                for (int i = 0; i < state.dynasty.bonds.Count; i++)
                {
                    CharacterBond b = state.dynasty.bonds[i];
                    if (b == null) continue;
                    if (b.charAId != head.charId && b.charBId != head.charId) continue;
                    if (b.HasBond(BondType.Rival) || b.rivalry >= 40) return true;
                }
            }
            return false;
        }

        private static bool HasUniversityStakeOrEnrollment(CampaignState state, LordState player, DynastyCharacter head)
        {
            if (state.dynasty?.universities != null)
            {
                for (int i = 0; i < state.dynasty.universities.Count; i++)
                {
                    UniversityState u = state.dynasty.universities[i];
                    if (u != null && UniversityPatronageEngine.GetStakePercent(u, player.id) > 0)
                        return true;
                }
            }
            if (state.dynasty?.enrollments != null && head != null)
            {
                for (int i = 0; i < state.dynasty.enrollments.Count; i++)
                {
                    UniversityEnrollment enr = state.dynasty.enrollments[i];
                    if (enr != null && enr.isActive && !enr.isGraduated)
                    {
                        DynastyCharacter ch = state.dynasty.GetCharacter(enr.studentCharId);
                        if (ch != null && ch.originHouseLordId == player.id) return true;
                    }
                }
            }
            return false;
        }

        private static bool HasEligibleScholarChild(CampaignState state, int playerLordId, DynastyCharacter head)
        {
            if (head == null || state.dynasty?.characters == null) return false;
            for (int i = 0; i < state.dynasty.characters.Count; i++)
            {
                DynastyCharacter ch = state.dynasty.characters[i];
                if (!IsPlayerChild(head, playerLordId, ch)) continue;
                if (ch.age >= UniversityAndTrainingEngine.MinUniversityAge)
                    return true;
            }
            return false;
        }

        // ----------------------------------------------------------------
        // Urgent (Red) Alert Evaluators
        // ----------------------------------------------------------------

        private static void EvaluateSupplyAlert(CampaignState state, CongiaWorldBlueprint world, LordState player, List<CampaignAlertItem> outList)
        {
            if (player.army == null || LogisticsSystem.GetSoldierCount(player.army) <= 0) return;
            if (CaptivitySystem.IsPlayerImprisoned(state)) return;
            if (LogisticsSystem.IsStationedInCity(state, world, player, out _)) return;

            float days = LogisticsSystem.ComputeDaysRemaining(state, world, player);
            if (days > LowSupplyDaysThreshold) return;

            bool critical = days <= CriticalSupplyDaysThreshold;
            string lvl = critical ? "crit" : "low";
            outList.Add(new CampaignAlertItem
            {
                severity = AlertSeverity.Urgent,
                kind = AlertKind.LowOrStarvingSupplies,
                title = critical ? "Warhost Starving!" : "Warhost Low Supplies",
                detail = days <= 0.1f ? "Out of provisions — soldiers deserting." : $"Only {days:0.0} days of supplies left.",
                stateSignature = $"LowSupplies:army={player.id}:lvl={lvl}",
                entityId = player.id,
                route = CampaignActionRoute.OpenWarhost(focusArmy: true)
            });
        }

        private static void EvaluateSiegeAlerts(CampaignState state, CongiaWorldBlueprint world, LordState player, List<CampaignAlertItem> outList)
        {
            List<FiefState> owned = state.GetFiefsOwnedByLord(player.id);
            for (int i = 0; i < owned.Count; i++)
            {
                FiefState fs = owned[i];
                if (fs == null || fs.siege == null || !fs.siege.active) continue;
                CongiaFiefDef def = world != null ? world.GetFief(fs.fiefId) : null;
                string fName = def != null ? def.DisplayName : $"Fief #{fs.fiefId}";
                outList.Add(new CampaignAlertItem
                {
                    severity = AlertSeverity.Urgent,
                    kind = AlertKind.FiefUnderSiege,
                    title = $"Siege: {fName}",
                    detail = $"Siege progress {fs.siege.siegeProgress:0}% (Walls {fs.siege.wallIntegrity:0}%).",
                    stateSignature = $"FiefUnderSiege:fief={fs.fiefId}",
                    entityId = fs.fiefId,
                    route = CampaignActionRoute.SelectFief(fs.fiefId, focusCamera: true)
                });
            }
        }

        private static void EvaluateImprisonmentAlert(CampaignState state, LordState player, DynastyCharacter head, List<CampaignAlertItem> outList)
        {
            if (!CaptivitySystem.IsPlayerImprisoned(state)) return;
            CaptivityRecord cap = head != null ? CaptivitySystem.GetActiveCaptivityForChar(state, head.charId) : null;
            int captorId = cap != null ? cap.captorHouseLordId : -1;
            LordState captor = captorId > 0 ? state.GetLord(captorId) : null;
            string capName = captor != null ? captor.name : "a rival lord";
            outList.Add(new CampaignAlertItem
            {
                severity = AlertSeverity.Urgent,
                kind = AlertKind.RulerImprisoned,
                title = "Ruler Imprisoned (Regency)",
                detail = $"Held by {capName}. Pay ransom or attempt escape.",
                stateSignature = $"RulerImprisoned:captor={captorId}",
                entityId = captorId,
                route = CampaignActionRoute.OpenDynasty(DynastyTab.PrisonersAndHostages)
            });
        }

        private static void EvaluateLoanDefaultAlerts(CampaignState state, LordState player, List<CampaignAlertItem> outList)
        {
            if (state.economy?.loans == null) return;
            for (int i = 0; i < state.economy.loans.Count; i++)
            {
                LoanState loan = state.economy.loans[i];
                if (loan == null || loan.status != LoanStatus.Active) continue;
                bool isPlayerLoan = loan.borrowerLordId == player.id;
                if (!isPlayerLoan) continue;

                bool overdue = loan.missedPayments > 0;
                bool cannotCover = player.gold < loan.monthlyPayment && loan.monthlyPayment > 0f;
                if (!overdue && !cannotCover) continue;

                outList.Add(new CampaignAlertItem
                {
                    severity = AlertSeverity.Urgent,
                    kind = AlertKind.LoanDefaultRisk,
                    title = overdue ? $"Loan Overdue ({loan.missedPayments} missed)" : "Loan Default Risk",
                    detail = $"Payment {loan.monthlyPayment:0}u due (balance {loan.remainingBalance:0}u).",
                    stateSignature = $"LoanDefaultRisk:loan={loan.loanId}:missed={loan.missedPayments}",
                    entityId = loan.loanId,
                    route = CampaignActionRoute.OpenTreasury(1)
                });
            }
        }

        // ----------------------------------------------------------------
        // Action (Amber) Alert Evaluators
        // ----------------------------------------------------------------

        private static void EvaluateHeirAndMarriageAlert(CampaignState state, LordState player, DynastyCharacter head, List<CampaignAlertItem> outList)
        {
            if (head == null || !head.isAlive) return;
            bool isMarried = head.spouseCharId > 0;
            bool hasHeir = HasLivingHeir(state, player.id, head);
            if (isMarried && hasHeir) return;

            string title = !isMarried ? "Unmarried Ruler" : "No Heir Designated";
            string detail = !isMarried
                ? "Secure a royal match to ensure your line continues."
                : "Designate an heir or expand your dynasty.";
            DynastyTab tab = !isMarried ? DynastyTab.MarriagesAndBall : DynastyTab.FamilyTree;
            outList.Add(new CampaignAlertItem
            {
                severity = AlertSeverity.Action,
                kind = AlertKind.UnmarriedRulerOrNoHeir,
                title = title,
                detail = detail,
                stateSignature = $"NoHeir:head={head.charId}:married={(isMarried ? 1 : 0)}",
                entityId = head.charId,
                route = CampaignActionRoute.OpenDynasty(tab, head.charId)
            });
        }

        private static void EvaluateEmptyCouncilSeatAlert(CampaignState state, LordState player, List<CampaignAlertItem> outList)
        {
            if (state.dynasty == null) return;
            if (!HouseCouncilAndManorEngine.IsManorActive(state, player.id)) return;
            HouseManorState manor = state.dynasty.GetManor(player.id);
            if (manor == null) return;

            int cap = HouseCouncilAndManorEngine.GetCouncilSeatCapacity(state, player.id);
            int seated = manor.councilMemberCharIds != null ? manor.councilMemberCharIds.Count : 0;
            int empty = cap - seated;
            if (empty <= 0) return;

            outList.Add(new CampaignAlertItem
            {
                severity = AlertSeverity.Action,
                kind = AlertKind.EmptyHouseCouncilSeat,
                title = empty == 1 ? "Empty Council Seat" : $"{empty} Empty Council Seats",
                detail = $"{seated}/{cap} House Council seats filled.",
                stateSignature = $"EmptyCouncilSeat:count={empty}",
                entityId = empty,
                route = CampaignActionRoute.OpenDynasty(DynastyTab.ManorAndCouncil)
            });
        }

        private static void EvaluateChildTutorAlerts(CampaignState state, LordState player, DynastyCharacter head, List<CampaignAlertItem> outList)
        {
            if (head == null || state.dynasty?.characters == null) return;
            for (int i = 0; i < state.dynasty.characters.Count; i++)
            {
                DynastyCharacter ch = state.dynasty.characters[i];
                if (!IsPlayerChild(head, player.id, ch)) continue;
                if (ch.age < UniversityAndTrainingEngine.MinTutorAge || ch.age >= 18) continue;
                if (ch.tutorTier != TutorTier.None) continue;

                outList.Add(new CampaignAlertItem
                {
                    severity = AlertSeverity.Action,
                    kind = AlertKind.ChildNeedsTutor,
                    title = $"Child Needs Tutor: {ch.firstName}",
                    detail = $"Age {ch.age} — assign a tutor in Education.",
                    stateSignature = $"ChildNeedsTutor:childId={ch.charId}",
                    entityId = ch.charId,
                    route = CampaignActionRoute.OpenDynasty(DynastyTab.Education, ch.charId)
                });
            }
        }

        private static void EvaluateCaptiveRansomAlerts(CampaignState state, LordState player, List<CampaignAlertItem> outList)
        {
            List<CaptivityRecord> held = CaptivitySystem.GetPrisonersHeldByHouse(state, player.id);
            if (held == null || held.Count == 0) return;
            for (int i = 0; i < held.Count; i++)
            {
                CaptivityRecord rec = held[i];
                if (rec == null || !rec.isActive || rec.isHostageWard) continue;
                DynastyCharacter victim = state.dynasty != null ? state.dynasty.GetCharacter(rec.captiveCharId) : null;
                if (victim == null || !victim.isAlive) continue;

                float ransom = CaptivitySystem.ComputeRansomPrice(state, victim);
                outList.Add(new CampaignAlertItem
                {
                    severity = AlertSeverity.Action,
                    kind = AlertKind.CaptiveReadyForRansom,
                    title = $"Ransom Ready: {victim.firstName}",
                    detail = $"Estimated ransom value {ransom:0}u.",
                    stateSignature = $"CaptiveRansom:captiveId={victim.charId}",
                    entityId = victim.charId,
                    route = CampaignActionRoute.OpenDynasty(DynastyTab.PrisonersAndHostages, victim.charId)
                });
            }
        }

        private static void EvaluateIdleWarhostAlert(CampaignState state, CongiaWorldBlueprint world, LordState player, List<CampaignAlertItem> outList)
        {
            if (player.army == null || LogisticsSystem.GetSoldierCount(player.army) <= 0) return;
            if (CaptivitySystem.IsPlayerImprisoned(state)) return;
            if (player.army.isMoving || player.army.isInSiege) return;

            List<WarState> wars = state.GetActiveWarsForKingdom(player.kingdomId);
            if (wars == null || wars.Count == 0) return;

            CongiaFiefDef cur = world != null ? world.GetFief(player.army.currentFiefId) : null;
            string loc = cur != null ? cur.DisplayName : "camp";
            outList.Add(new CampaignAlertItem
            {
                severity = AlertSeverity.Action,
                kind = AlertKind.IdleWarhostAtWar,
                title = "Idle Warhost at War",
                detail = $"Stationed at {loc} during {wars.Count} active war{(wars.Count == 1 ? "" : "s")}.",
                stateSignature = $"IdleWarhost:wars={wars.Count}:fief={player.army.currentFiefId}",
                entityId = player.army.currentFiefId,
                route = CampaignActionRoute.FocusArmy()
            });
        }

        // ----------------------------------------------------------------
        // Opportunity (Gold) Alert Evaluators
        // ----------------------------------------------------------------

        private static void EvaluateTournamentAlerts(CampaignState state, LordState player, List<CampaignAlertItem> outList)
        {
            if (state.dynasty?.tournaments == null) return;
            for (int i = 0; i < state.dynasty.tournaments.Count; i++)
            {
                TournamentState t = state.dynasty.tournaments[i];
                if (t == null || t.status != TournamentStatus.Open) continue;
                if (t.playerEntered) continue;
                int daysLeft = Math.Max(0, t.closesDay - state.totalDays);
                outList.Add(new CampaignAlertItem
                {
                    severity = AlertSeverity.Opportunity,
                    kind = AlertKind.RegionalTournamentOpen,
                    title = $"Tournament: {t.hostCityName}",
                    detail = $"Fee {t.entryFeeGold:0}u • Prize {t.prizePoolGold:0}u ({daysLeft}d left).",
                    stateSignature = $"TournamentOpen:id={t.tournamentId}",
                    entityId = t.tournamentId,
                    route = CampaignActionRoute.OpenDynasty(DynastyTab.CourtshipAndTournaments, t.tournamentId)
                });
            }
        }

        private static void EvaluateSpyNetworkAlerts(CampaignState state, LordState player, List<CampaignAlertItem> outList)
        {
            if (state.dynasty?.intel?.spyNetworks == null) return;
            for (int i = 0; i < state.dynasty.intel.spyNetworks.Count; i++)
            {
                SpyNetworkState net = state.dynasty.intel.spyNetworks[i];
                if (net == null || !net.isActive || net.ownerKingdomId != player.kingdomId) continue;
                if (net.strength < SpyNetworkEngine.BorderTierStrength) continue;

                int tier = net.strength >= SpyNetworkEngine.MovementTierStrength
                    ? 80
                    : (net.strength >= SpyNetworkEngine.InlandTierStrength ? 55 : 25);
                KingdomState target = state.GetKingdom(net.targetKingdomId);
                string tName = target != null ? target.name : $"Realm #{net.targetKingdomId}";
                outList.Add(new CampaignAlertItem
                {
                    severity = AlertSeverity.Opportunity,
                    kind = AlertKind.SpyNetworkReady,
                    title = $"Spy Op Ready: {tName}",
                    detail = $"Network strength {net.strength:0} (tier {tier}+ unlocked).",
                    stateSignature = $"SpyReady:net={net.targetKingdomId}:tier={tier}",
                    entityId = net.targetKingdomId,
                    route = CampaignActionRoute.OpenDynasty(DynastyTab.Intrigue, net.targetKingdomId)
                });
            }
        }

        private static void EvaluateManorUpgradeAlert(CampaignState state, LordState player, List<CampaignAlertItem> outList)
        {
            if (state.dynasty == null) return;
            if (!HouseCouncilAndManorEngine.IsManorActive(state, player.id)) return;
            HouseManorState manor = state.dynasty.GetManor(player.id);
            if (manor == null || manor.hasActiveUpgrade) return;

            ManorWingType[] wings = { ManorWingType.CouncilRoom, ManorWingType.Library, ManorWingType.BanquetHall };
            for (int i = 0; i < wings.Length; i++)
            {
                ManorWingType wing = wings[i];
                HouseCouncilAndManorEngine.PreviewManorUpgrade(
                    state, player.id, wing,
                    out float goldCost, out _, out int targetLevel, out bool canStart, out _);
                if (!canStart) continue;

                outList.Add(new CampaignAlertItem
                {
                    severity = AlertSeverity.Opportunity,
                    kind = AlertKind.ManorUpgradeReady,
                    title = $"Manor Upgrade: {ManorAndCouncilCatalog.GetWingName(wing)}",
                    detail = $"Upgrade to Lv {targetLevel} available ({goldCost:0}u).",
                    stateSignature = $"ManorUpgrade:wing={wing}:lv={targetLevel}",
                    entityId = (int)wing,
                    route = CampaignActionRoute.OpenDynasty(DynastyTab.ManorAndCouncil)
                });
                break; // One crisp opportunity row for the idle manor queue
            }
        }

        private static void EvaluateUniversityGrantAlerts(CampaignState state, LordState player, List<CampaignAlertItem> outList)
        {
            if (state.dynasty?.universities == null) return;
            for (int i = 0; i < state.dynasty.universities.Count; i++)
            {
                UniversityState u = state.dynasty.universities[i];
                if (u == null || u.proposals == null || u.proposals.Count == 0) continue;
                int stake = UniversityPatronageEngine.GetStakePercent(u, player.id);
                if (stake <= 0 && u.kind != UniversityKind.PlayerFounded) continue;

                for (int p = 0; p < u.proposals.Count; p++)
                {
                    ResearchProposal prop = u.proposals[p];
                    if (prop == null || prop.statusLabel != "Open") continue;
                    if (player.gold < prop.fundingCost) continue;

                    outList.Add(new CampaignAlertItem
                    {
                        severity = AlertSeverity.Opportunity,
                        kind = AlertKind.UniversityGrantReady,
                        title = $"University Grant: {u.name}",
                        detail = $"'{prop.title}' ready to fund ({prop.fundingCost:0}u).",
                        stateSignature = $"UniGrant:uni={u.universityId}:prop={prop.proposalId}",
                        entityId = u.universityId,
                        route = CampaignActionRoute.OpenUniversities(u.universityId)
                    });
                    break;
                }
            }
        }

        private static void EvaluateGrandStoryAlerts(
            CampaignState state,
            CampaignFeatureFlags flags,
            List<CampaignAlertItem> outList)
        {
            if (state == null || outList == null || flags == null || !flags.enableGrandStorylines)
                return;
            if (!GrandStoryStateRegistry.TryGet(state, out GrandStoryState story) ||
                story == null || !story.isRevealed || story.pendingEvents == null)
                return;

            for (int i = 0; i < story.pendingEvents.Count; i++)
            {
                GrandStoryEvent ev = story.pendingEvents[i];
                if (ev == null) continue;
                AlertSeverity sev = ev.IsMajor ? AlertSeverity.Urgent : AlertSeverity.Action;
                string prefix = ev.kind == GrandStoryEventKind.SuccessionHandoff
                    ? "Passing the Torch"
                    : (ev.kind == GrandStoryEventKind.Finale ? "Finale" : (ev.IsMajor ? "Urgent Dispatch" : "Dispatch"));
                outList.Add(new CampaignAlertItem
                {
                    severity = sev,
                    kind = AlertKind.GrandStoryPendingDecision,
                    title = $"{prefix}: {ev.title}",
                    detail = ev.threadNote ?? "A decision awaits your House.",
                    stateSignature = $"GrandStory:ev={ev.eventId}:era={ev.era}",
                    entityId = ev.eventId,
                    route = CampaignActionRoute.OpenGrandStory(ev.eventId)
                });
            }
        }

        // ----------------------------------------------------------------
        // Helpers
        // ----------------------------------------------------------------

        private static bool IsPlayerChild(DynastyCharacter head, int playerLordId, DynastyCharacter ch)
        {
            if (ch == null || !ch.isAlive || ch.charId == head.charId) return false;
            bool listedChild = head.childCharIds != null && head.childCharIds.Contains(ch.charId);
            return listedChild || ch.originHouseLordId == playerLordId;
        }

        private static bool HasLivingHeir(CampaignState state, int playerLordId, DynastyCharacter head)
        {
            if (state.dynasty?.characters == null) return false;
            for (int i = 0; i < state.dynasty.characters.Count; i++)
            {
                DynastyCharacter ch = state.dynasty.characters[i];
                if (!IsPlayerChild(head, playerLordId, ch)) continue;
                if (ch.isHeir) return true;
            }
            return false;
        }

        private static int CompareAlerts(CampaignAlertItem a, CampaignAlertItem b)
        {
            int sev = ((int)a.severity).CompareTo((int)b.severity);
            if (sev != 0) return sev;
            int kind = ((int)a.kind).CompareTo((int)b.kind);
            if (kind != 0) return kind;
            return a.entityId.CompareTo(b.entityId);
        }
    }
}
