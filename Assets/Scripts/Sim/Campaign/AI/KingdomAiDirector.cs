using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Top-level Autonomous Kingdom AI Director.
    /// Runs once per month per kingdom on deterministic staggered calendar days (1, 6, 11, 16, 21, 26)
    /// so strategic reasoning never causes monthly frame spikes.
    /// Postures and intent stay strictly hidden under the hood with zero UI leakage.
    /// </summary>
    public static class KingdomAiDirector
    {
        public const int PostureMinDurationDays = 360;  // 1 year
        public const int PostureMaxDurationDays = 1080; // 3 years
        public const int SpyActionCooldownDays = 180;
        public const int MotionCooldownDays = 240;
        public const int UniversityActionCooldownDays = 180;
        public const int TournamentCooldownDays = 360;
        public const int MarriageCheckCooldownDays = 180;

        public static void EnsureInitialized(CampaignState state, CongiaWorldBlueprint world, Random rng = null)
        {
            if (state == null) return;
            KingdomAiWorldState ws = KingdomAiRegistry.GetOrCreate(state);
            ws.EnsureLists();

            var sorted = GetSortedKingdoms(state);
            for (int i = 0; i < sorted.Count; i++)
            {
                KingdomState k = sorted[i];
                int tickDay = KingdomAiWorldState.ComputeAssignedTickDay(i);
                KingdomAiProfile profile = ws.GetProfile(k.id);
                if (profile == null)
                {
                    profile = ws.GetOrCreateProfile(k.id, tickDay);
                    profile.assignedTickDay = tickDay;
                    profile.wasAtWarLastTick = state.GetActiveWarsForKingdom(k.id).Count > 0;
                    profile.posture = EvaluateStrategicPosture(state, world, k, profile, ws, rng);
                    profile.lastEvaluatedDay = state.totalDays;
                    profile.postureLockedUntilDay = state.totalDays + PostureMinDurationDays;
                }
                else if (profile.assignedTickDay < 1 || profile.assignedTickDay > Calendar.DaysPerMonth)
                {
                    profile.assignedTickDay = tickDay;
                }
            }

            if (!ws.initialized)
            {
                KingdomAiDiplomacy.RefreshThreatSnapshot(state, ws);
                ws.initialized = true;
            }
        }

        public static void DailyTick(
            CampaignState state,
            CongiaWorldBlueprint world,
            Random rng,
            Action<int, int, int> onFiefAnnexed = null)
        {
            if (state == null || world == null || state.kingdoms == null || state.kingdoms.Count == 0)
                return;

            KingdomAiWorldState ws = KingdomAiRegistry.GetOrCreate(state);
            if (!ws.initialized || ws.profiles.Count < state.kingdoms.Count)
                EnsureInitialized(state, world, rng);

            int currentDayOfMonth = state.day;
            bool threatRefreshedToday = false;
            var sorted = GetSortedKingdoms(state);

            for (int i = 0; i < sorted.Count; i++)
            {
                KingdomState kingdom = sorted[i];
                KingdomAiProfile profile = ws.GetOrCreateProfile(kingdom.id, KingdomAiWorldState.ComputeAssignedTickDay(i));
                if (profile.assignedTickDay != currentDayOfMonth)
                    continue;

                if (!threatRefreshedToday)
                {
                    KingdomAiDiplomacy.RefreshThreatSnapshot(state, ws);
                    threatRefreshedToday = true;
                }

                // Respect player agency: never override decisions of a player-ruled kingdom.
                if (IsPlayerRuledKingdom(state, kingdom))
                    continue;

                // Skip eliminated realms with zero fiefs
                if (KingdomAiDiplomacy.GetOwnedFiefCount(state, kingdom.id) <= 0)
                    continue;

                TickSingleKingdom(state, world, kingdom, profile, ws, rng, onFiefAnnexed);
            }
        }

        public static bool IsPlayerRuledKingdom(CampaignState state, KingdomState kingdom)
        {
            if (state == null || kingdom == null) return false;
            LordState player = state.GetPlayerLord();
            return player != null && player.isRuler && player.kingdomId == kingdom.id;
        }

        public static KingdomStrategicPosture EvaluateStrategicPosture(
            CampaignState state,
            CongiaWorldBlueprint world,
            KingdomState kingdom,
            KingdomAiProfile profile,
            KingdomAiWorldState aiState,
            Random rng = null)
        {
            if (profile != null && profile.inInsolvencyRecovery)
                return KingdomStrategicPosture.Consolidating;

            float exp = 10f;
            float mer = 10f;
            float con = 10f;
            float def = 10f;
            float opp = 10f;

            // 1. Government Type base doctrine (primary driver of national identity)
            switch (kingdom.politicalSystem)
            {
                case PoliticalSystemType.MerchantRepublic: // Ottermarch
                    mer += 48f;
                    def += 22f;
                    con += 18f;
                    opp += 8f;
                    exp += 2f;
                    break;
                case PoliticalSystemType.NomadicClanMeritocracy: // Ippolitana
                    opp += 44f;
                    exp += 26f;
                    def += 10f;
                    con += 6f;
                    mer += 4f;
                    break;
                case PoliticalSystemType.ImperialBureaucracy: // Balboland, Ledsia
                    con += 40f;
                    def += 24f;
                    mer += 16f;
                    exp += 12f;
                    opp += 8f;
                    break;
                case PoliticalSystemType.FeudalMonarchy: // Pikeland, Hazelshore
                default:
                    con += 24f;
                    def += 22f;
                    exp += 19f;
                    opp += 16f;
                    mer += 10f;
                    break;
            }

            // 2. Ruler personality & dynasty traits
            LordState ruler = state.GetLord(kingdom.rulerLordId);
            if (ruler != null)
            {
                switch (ruler.personality)
                {
                    case LordPersonality.Mercantile: mer += 18f; con += 6f; break;
                    case LordPersonality.Warlike: exp += 16f; opp += 14f; break;
                    case LordPersonality.Ambitious: exp += 12f; opp += 12f; break;
                    case LordPersonality.Cautious: con += 14f; def += 14f; break;
                    case LordPersonality.Honorable: def += 12f; con += 8f; break;
                }

                DynastyCharacter head = state.dynasty != null ? state.dynasty.GetHouseHead(ruler.id) : null;
                if (head != null)
                {
                    if (head.HasTrait(CharacterTrait.Vengeful)) { exp += 8f; opp += 8f; }
                    if (head.HasTrait(CharacterTrait.Ambitious)) { exp += 8f; opp += 6f; }
                    if (head.HasTrait(CharacterTrait.Charismatic)) { mer += 6f; con += 4f; }
                    con += Math.Min(10f, head.stewardship * 0.8f);
                    exp += Math.Min(8f, head.martial * 0.6f);
                    mer += Math.Min(8f, head.diplomacy * 0.6f);
                }
            }

            // 3. Treasury, war exhaustion & consolidation cooldown modifiers
            float reserve = profile != null ? profile.peacetimeReserveTarget : 1200f;
            if (kingdom.treasury < reserve * 0.6f)
            {
                con += 22f;
                def += 12f;
                exp -= 18f;
                opp -= 14f;
            }
            else if (kingdom.treasury >= reserve * 1.4f)
            {
                exp += 6f;
                opp += 6f;
                mer += 6f;
            }

            if (kingdom.warExhaustion >= 35f || (profile != null && state.totalDays < profile.consolidationUntilDay))
            {
                con += 28f;
                def += 16f;
                exp -= 24f;
                opp -= 20f;
            }

            // 4. Border threat / continental anti-blob check
            int blobId = KingdomAiDiplomacy.FindTopCoalitionThreatKingdom(state, aiState, kingdom.id);
            if (blobId > 0)
            {
                def += 36f;
                exp -= 10f;
            }

            // 5. Weakened neighbor check lifts Opportunistic posture
            if (HasWeakenedOrDistractedNeighbor(state, world, kingdom.id))
                opp += 12f;

            // Deterministic seeded jitter (small enough that government identity always dominates under neutral baselines)
            if (rng != null)
            {
                exp += (float)rng.NextDouble() * 3.0f;
                mer += (float)rng.NextDouble() * 3.0f;
                con += (float)rng.NextDouble() * 3.0f;
                def += (float)rng.NextDouble() * 3.0f;
                opp += (float)rng.NextDouble() * 3.0f;
            }

            // Pick highest score with deterministic enum order tie-break
            KingdomStrategicPosture best = KingdomStrategicPosture.Consolidating;
            float bestScore = con;
            if (mer > bestScore) { best = KingdomStrategicPosture.Mercantile; bestScore = mer; }
            if (def > bestScore) { best = KingdomStrategicPosture.Defensive; bestScore = def; }
            if (opp > bestScore) { best = KingdomStrategicPosture.Opportunistic; bestScore = opp; }
            if (exp > bestScore) { best = KingdomStrategicPosture.Expansionist; }
            return best;
        }

        private static void TickSingleKingdom(
            CampaignState state,
            CongiaWorldBlueprint world,
            KingdomState kingdom,
            KingdomAiProfile profile,
            KingdomAiWorldState aiState,
            Random rng,
            Action<int, int, int> onFiefAnnexed)
        {
            profile.totalMonthlyTicks++;
            bool isAtWar = state.GetActiveWarsForKingdom(kingdom.id).Count > 0;

            // 1. Track war->peace transition for 3-6 year Consolidation Cooldown
            KingdomAiDiplomacy.HandleWarTransitionAndCooldown(state, kingdom, profile, isAtWar, rng);

            // 2. Fair economy, standing army caps, debt/currency guardrails & anti-death-spiral floor
            KingdomAiEconomy.EvaluateMonthlyEconomy(state, world, kingdom, profile, isAtWar, rng);

            // 3. Refresh rivals and re-evaluate multi-year posture if unlocked
            KingdomAiDiplomacy.SelectRivals(state, world, kingdom, profile, aiState);
            if (!profile.inInsolvencyRecovery && state.totalDays >= profile.postureLockedUntilDay)
            {
                profile.posture = EvaluateStrategicPosture(state, world, kingdom, profile, aiState, rng);
                profile.lastEvaluatedDay = state.totalDays;
                int duration = PostureMinDurationDays + rng.Next(0, PostureMaxDurationDays - PostureMinDurationDays + 1);
                profile.postureLockedUntilDay = state.totalDays + duration;
            }

            // 4. Diplomacy, anti-blob coalitions, trade warfare, pragmatic peace & ransoms
            KingdomAiDiplomacy.ExecuteMonthlyDiplomacy(state, world, kingdom, profile, aiState, isAtWar, rng, onFiefAnnexed);

            // 5. Anti-extinction dynasty marriages (always core, skips player house)
            if (state.totalDays - profile.lastMarriageCheckDay >= MarriageCheckCooldownDays)
            {
                profile.lastMarriageCheckDay = state.totalDays;
                EnsureAntiExtinctionMarriages(state, world, kingdom, profile, rng);
            }

            // 6. Optional modules — strictly guarded by CampaignFeatureFlags!
            CampaignFeatureFlags flags = CampaignFeatureFlagsRegistry.Get(state);
            if (!profile.inInsolvencyRecovery)
            {
                if (flags.enableSpyNetworks && state.totalDays - profile.lastSpyOpDay >= SpyActionCooldownDays)
                    ExecuteSpyNetworkPlay(state, world, kingdom, profile);

                if (state.totalDays - profile.lastMotionProposedDay >= MotionCooldownDays)
                    ExecuteCouncilMotionPlay(state, world, kingdom, profile, rng);

                if (flags.enableUniversities && state.totalDays - profile.lastUniversityActionDay >= UniversityActionCooldownDays)
                    ExecuteUniversityPlay(state, kingdom, profile);

                if (flags.enableTournaments && !isAtWar && state.totalDays - profile.lastTournamentActionDay >= TournamentCooldownDays)
                    ExecuteTournamentPlay(state, world, kingdom, profile, rng);

                // Extension seam: future CampaignFeatureFlags.enableGrandStorylines response hooks belong here.
            }
        }

        private static void EnsureAntiExtinctionMarriages(
            CampaignState state,
            CongiaWorldBlueprint world,
            KingdomState kingdom,
            KingdomAiProfile profile,
            Random rng)
        {
            if (state.dynasty?.characters == null) return;

            List<LordState> kLords = state.GetLordsInKingdom(kingdom.id);
            for (int i = 0; i < kLords.Count; i++)
            {
                LordState lord = kLords[i];
                if (lord == null || lord.isPlayer) continue;
                DynastyCharacter head = state.dynasty.GetHouseHead(lord.id);
                if (head == null || !head.isAlive) continue;

                // Prioritize ruler or houses lacking an adult/living heir
                bool needsSpouse = head.age >= 18 && head.age <= 48 &&
                                   MarriageAndDivorceEngine.GetActiveMarriageForChar(state, head.charId, true) == null;
                if (!needsSpouse) continue;

                DynastyCharacter partner = FindCompatibleSpouse(state, lord, head);
                if (partner == null) continue;

                float dowry = Math.Min(150f, Math.Max(0f, lord.gold * 0.15f));
                if (MarriageAndDivorceEngine.ProposeMarriage(
                        state, world, lord.id, head.charId, partner.charId,
                        dowry, false, rng, null, out _, out _, forceAccept: false))
                {
                    profile.marriagesArranged++;
                    return; // Pace to at most 1 arranged marriage per kingdom tick
                }
            }
        }

        private static DynastyCharacter FindCompatibleSpouse(CampaignState state, LordState proposer, DynastyCharacter seeker)
        {
            bool preferCrossKingdom = state.GetKingdom(proposer.kingdomId)?.politicalSystem == PoliticalSystemType.FeudalMonarchy;
            DynastyCharacter fallback = null;

            for (int i = 0; i < state.dynasty.characters.Count; i++)
            {
                DynastyCharacter c = state.dynasty.characters[i];
                if (c == null || !c.isAlive || c.charId == seeker.charId) continue;
                if (c.age < 18 || c.age > 45) continue;
                if (c.gender == seeker.gender) continue;
                // Strictly respect player house agency
                if (c.lordId == state.playerLordId || c.originHouseLordId == state.playerLordId) continue;
                if (MarriageAndDivorceEngine.AreCloseKin(seeker, c)) continue;
                if (MarriageAndDivorceEngine.GetActiveMarriageForChar(state, c.charId, true) != null) continue;
                if (c.kingdomId > 0 && c.kingdomId != proposer.kingdomId &&
                    DiplomacyTradeSystem.AreAtWar(state, proposer.kingdomId, c.kingdomId))
                {
                    continue;
                }

                if (preferCrossKingdom && c.kingdomId != proposer.kingdomId)
                    return c;
                if (!preferCrossKingdom && c.kingdomId == proposer.kingdomId)
                    return c;
                if (fallback == null) fallback = c;
            }
            return fallback;
        }

        private static void ExecuteSpyNetworkPlay(
            CampaignState state,
            CongiaWorldBlueprint world,
            KingdomState kingdom,
            KingdomAiProfile profile)
        {
            int targetId = profile.primaryRivalKingdomId > 0 ? profile.primaryRivalKingdomId : profile.coalitionTargetKingdomId;
            if (targetId <= 0) return;

            bool favorsSpies = kingdom.politicalSystem == PoliticalSystemType.ImperialBureaucracy ||
                               kingdom.politicalSystem == PoliticalSystemType.MerchantRepublic ||
                               state.GetActiveWarsForKingdom(kingdom.id).Count > 0;
            if (!favorsSpies) return;

            LordState ruler = state.GetLord(kingdom.rulerLordId);
            if (ruler == null || ruler.isPlayer || ruler.gold < 350f) return;

            SpyNetworkState existing = SpyNetworkEngine.GetNetwork(state, kingdom.id, targetId);
            if (existing == null || !existing.isActive)
            {
                if (SpyNetworkEngine.DeployNetwork(state, ruler.id, targetId, out _, out _))
                {
                    profile.lastSpyOpDay = state.totalDays;
                    profile.spyActionsTaken++;
                }
            }
            else if (existing.strength >= 40f && state.GetActiveWarsForKingdom(kingdom.id).Count > 0)
            {
                // Pick an active enemy lord to reveal orders on (respects fog-of-war mechanics)
                List<LordState> enemyLords = state.GetLordsInKingdom(targetId);
                for (int i = 0; i < enemyLords.Count; i++)
                {
                    LordState el = enemyLords[i];
                    if (el != null && el.army != null && el.army.isMoving)
                    {
                        if (SpyNetworkEngine.ExecuteRevealArmyOrders(state, world, kingdom.id, targetId, el.id, out _))
                        {
                            profile.lastSpyOpDay = state.totalDays;
                            profile.spyActionsTaken++;
                            break;
                        }
                    }
                }
            }
        }

        private static void ExecuteCouncilMotionPlay(
            CampaignState state,
            CongiaWorldBlueprint world,
            KingdomState kingdom,
            KingdomAiProfile profile,
            Random rng)
        {
            if (state.motions != null)
            {
                for (int i = 0; i < state.motions.Count; i++)
                {
                    if (state.motions[i] != null && !state.motions[i].resolved && state.motions[i].kingdomId == kingdom.id)
                        return; // Do not stack open motions
                }
            }

            bool favorsMotions = kingdom.politicalSystem == PoliticalSystemType.ImperialBureaucracy ||
                                 kingdom.politicalSystem == PoliticalSystemType.MerchantRepublic;
            if (!favorsMotions && rng.NextDouble() > 0.35) return;

            LordState ruler = state.GetLord(kingdom.rulerLordId);
            if (ruler == null || ruler.isPlayer || ruler.influence < 25f) return;

            // Choose a non-war motion aligned with posture
            if (profile.primaryRivalKingdomId > 0 && kingdom.politicalSystem == PoliticalSystemType.MerchantRepublic)
            {
                var draft = new PoliticalMotion
                {
                    kingdomId = kingdom.id,
                    motionType = MotionType.TariffChange,
                    proposerLordId = ruler.id,
                    targetKingdomId = profile.primaryRivalKingdomId,
                    newTaxRate = 0.35f
                };
                if (PoliticsSystem.ProposeMotion(state, world, draft, out _))
                {
                    profile.lastMotionProposedDay = state.totalDays;
                    profile.motionsProposed++;
                }
                return;
            }

            // Imperial/Consolidating realms tune tax law moderately when treasury is tight or flush
            float desiredTax = kingdom.treasury < profile.peacetimeReserveTarget * 0.8f ? 0.20f : 0.15f;
            if (Math.Abs(kingdom.vassalTaxRate - desiredTax) >= 0.04f)
            {
                var draft = new PoliticalMotion
                {
                    kingdomId = kingdom.id,
                    motionType = MotionType.TaxLawChange,
                    proposerLordId = ruler.id,
                    newTaxRate = desiredTax
                };
                if (PoliticsSystem.ProposeMotion(state, world, draft, out _))
                {
                    profile.lastMotionProposedDay = state.totalDays;
                    profile.motionsProposed++;
                }
            }
        }

        private static void ExecuteUniversityPlay(CampaignState state, KingdomState kingdom, KingdomAiProfile profile)
        {
            if (state.dynasty == null) return;
            bool favorsUni = kingdom.politicalSystem == PoliticalSystemType.ImperialBureaucracy ||
                             (kingdom.politicalSystem == PoliticalSystemType.MerchantRepublic && kingdom.treasury >= profile.peacetimeReserveTarget * 1.8f);
            if (!favorsUni) return;
            if (kingdom.treasury < profile.peacetimeReserveTarget * 1.5f) return;

            LordState ruler = state.GetLord(kingdom.rulerLordId);
            if (ruler == null || ruler.isPlayer || ruler.gold < 1200f) return;

            UniversityState uni = state.dynasty.GetUniversityByCapitalKingdom(kingdom.id);
            if (uni == null) return;

            int curStake = UniversityPatronageEngine.GetStakePercent(uni, ruler.id);
            if (curStake < 20)
            {
                if (UniversityPatronageEngine.BuyUniversityStake(state, ruler.id, uni.universityId, 5, out _))
                {
                    profile.lastUniversityActionDay = state.totalDays;
                    profile.universityActionsTaken++;
                }
            }
            else if (UniversityPatronageEngine.HasControllingStake(uni, ruler.id) && uni.proposals != null && uni.proposals.Count > 0)
            {
                if (UniversityPatronageEngine.FundResearchGrant(state, ruler.id, uni.universityId, uni.proposals[0].proposalId, out _, out _))
                {
                    profile.lastUniversityActionDay = state.totalDays;
                    profile.universityActionsTaken++;
                }
            }
        }

        private static void ExecuteTournamentPlay(
            CampaignState state,
            CongiaWorldBlueprint world,
            KingdomState kingdom,
            KingdomAiProfile profile,
            Random rng)
        {
            if (state.dynasty?.tournaments == null) return;
            bool favorsTourney = kingdom.politicalSystem == PoliticalSystemType.FeudalMonarchy ||
                                 kingdom.politicalSystem == PoliticalSystemType.NomadicClanMeritocracy;
            if (!favorsTourney) return;
            if (kingdom.treasury < profile.peacetimeReserveTarget * 1.35f) return;

            CongiaFiefDef capDef = world.GetFief(kingdom.capitalFiefId);
            string capName = capDef != null ? capDef.DisplayName : kingdom.name;
            TournamentFlavor flavor = TournamentEngine.GetFlavorForPoliticalSystem(kingdom.politicalSystem);
            for (int i = 0; i < state.dynasty.tournaments.Count; i++)
            {
                TournamentState t = state.dynasty.tournaments[i];
                if (t != null && (t.status == TournamentStatus.Open || t.status == TournamentStatus.InProgress) &&
                    (t.flavor == flavor || (!string.IsNullOrEmpty(t.hostCityName) && string.Equals(t.hostCityName, capName, StringComparison.OrdinalIgnoreCase))))
                {
                    return; // Already hosting an active tournament of this realm/flavor
                }
            }

            if (TournamentEngine.SpawnTournament(state, world, kingdom, flavor, rng) != null)
            {
                profile.lastTournamentActionDay = state.totalDays;
                profile.tournamentsSponsored++;
            }
        }

        private static bool HasWeakenedOrDistractedNeighbor(CampaignState state, CongiaWorldBlueprint world, int kingdomId)
        {
            var nbs = KingdomAiDiplomacy.CollectNeighborKingdomIds(state, world, kingdomId);
            float myPower = KingdomAiDiplomacy.EstimateKingdomPower(state, kingdomId);
            foreach (int nid in nbs)
            {
                if (state.GetActiveWarsForKingdom(nid).Count > 0) return true;
                float nPow = KingdomAiDiplomacy.EstimateKingdomPower(state, nid);
                if (myPower > 0f && nPow > 0f && nPow < myPower * 0.72f) return true;
            }
            return false;
        }

        private static List<KingdomState> GetSortedKingdoms(CampaignState state)
        {
            var list = new List<KingdomState>();
            if (state?.kingdoms == null) return list;
            for (int i = 0; i < state.kingdoms.Count; i++)
            {
                if (state.kingdoms[i] != null) list.Add(state.kingdoms[i]);
            }
            list.Sort((a, b) => a.id.CompareTo(b.id));
            return list;
        }
    }
}
