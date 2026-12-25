using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Pure-C# (ECall-free) top-level campaign simulation coordinator wiring calendar ticks,
    /// FiefGovernanceSystem, PoliticsSystem, DiplomacyTradeSystem, CampaignArmySystem,
    /// CampaignBattleBridge, and periodic autosaves into one deterministic loop.
    /// </summary>
    public partial class CampaignSimulation
    {
        public CongiaWorldBlueprint World { get; }
        public CampaignState State { get; private set; }
        public CampaignSaveStore SaveStore { get; }
        public CongiaTerrainGrid TerrainGrid { get; }
        public Random Rng { get; private set; }

        public int SpeedLevel { get; private set; } // 0=Paused, 1=1x, 2=2x, 3=4x
        public bool IsPaused => SpeedLevel == 0;
        public float DaysPerSecondAt1x { get; set; } = 1.0f;
        public bool AutoPauseOnEncounter { get; set; } = true;

        public event Action OnStateChanged;
        public event Action OnArmiesMoved;
        public event Action<PendingEncounter> OnEncounterTriggered;
        public event Action<string, int> OnUrgentNotification;
        public event Action<LordState, LordState> OnLordDiedNatural;
        public event Action<LordState> OnPlayerDiedNatural;

        private int _lastNonZeroSpeed = 1;
        private float _dayAccumulator;

        public CampaignSimulation(
            CongiaWorldBlueprint world,
            CampaignSaveStore saveStore = null,
            CongiaTerrainGrid terrainGrid = null)
        {
            World = world ?? throw new ArgumentNullException(nameof(world));
            World.BuildLookupCache();
            SaveStore = saveStore;
            TerrainGrid = terrainGrid;
            Rng = new Random(1337);
            SpeedLevel = 0;
        }

        public void StartNewCampaign(
            int kingdomId,
            int startingFiefId,
            string lordName,
            string houseName,
            string bannerHex,
            int seed,
            CharacterCreationRequest playerCharacter = null,
            bool guidedQuestsEnabled = true)
        {
            State = CampaignWorldInitializer.CreateNewCampaign(World, kingdomId, startingFiefId, lordName, houseName, bannerHex, seed, playerCharacter);
            Rng = new Random(seed ^ 0x5A3C91);
            RogueBandEngine.EnsureInitialized(State, World, null);
            _dayAccumulator = 0f;
            SpeedLevel = 0;
            _lastNonZeroSpeed = 1;
            CampaignIntelEngine.EnsureInitialized(State, World);
            InitQuestsForNewCampaign(guidedQuestsEnabled);
            OnStateChanged?.Invoke();
        }

        public bool LoadCampaignState(CampaignState loadedState)
        {
            if (loadedState == null) return false;
            State = loadedState;
            State.RebuildLookupCaches();
            Rng = new Random(State.seed + State.totalDays * 37 + 17);
            CharacterSystem.EnsureAllLordsHaveProfiles(State, Rng);
            CampaignIntelEngine.EnsureInitialized(State, World);
            EnsureQuestsOnLoad();
            _dayAccumulator = 0f;
            SpeedLevel = 0;
            _lastNonZeroSpeed = 1;
            OnStateChanged?.Invoke();
            return true;
        }

        public void SetPaused(bool paused)
        {
            int next = paused ? 0 : Math.Max(1, Math.Min(3, _lastNonZeroSpeed));
            if (SpeedLevel == next) return;
            SpeedLevel = next;
            if (paused) _dayAccumulator = 0f;
            OnStateChanged?.Invoke();
        }

        public void TogglePause()
        {
            SetPaused(!IsPaused);
        }

        public void SetSpeed(int speedLevel)
        {
            int clamped = Math.Max(0, Math.Min(3, speedLevel));
            if (clamped > 0) _lastNonZeroSpeed = clamped;
            if (SpeedLevel == clamped) return;
            SpeedLevel = clamped;
            if (clamped == 0) _dayAccumulator = 0f;
            OnStateChanged?.Invoke();
        }

        public void TickRealTime(float deltaRealSeconds)
        {
            if (State == null || IsPaused || deltaRealSeconds <= 0f)
                return;

            if (State.hasActiveEncounter && AutoPauseOnEncounter)
            {
                SpeedLevel = 0;
                _dayAccumulator = 0f;
                return;
            }

            float speedMult = SpeedLevel == 1 ? 1f : (SpeedLevel == 2 ? 2f : 4f);
            float clampedDt = Math.Min(deltaRealSeconds, 0.25f);
            float deltaDays = clampedDt * DaysPerSecondAt1x * speedMult;

            // Advance all moving armies smoothly every frame at 60 FPS
            CampaignArmySystem.TickContinuousMovement(
                State,
                World,
                TerrainGrid,
                deltaDays,
                Rng,
                HandleEncounterTriggered,
                HandleFiefOccupied);
            RogueBandEngine.TickContinuous(
                State,
                World,
                deltaDays,
                Rng,
                1.0f,
                (msg, fid) => OnUrgentNotification?.Invoke(msg, fid),
                HandleEncounterTriggered);
            OnArmiesMoved?.Invoke();

            if (State.hasActiveEncounter && AutoPauseOnEncounter)
                return;

            _dayAccumulator += deltaDays;

            int steps = 0;
            const int maxDaysPerTick = 4;
            while (_dayAccumulator >= 1f && !IsPaused && steps < maxDaysPerTick)
            {
                _dayAccumulator -= 1f;
                AdvanceOneDay(advanceArmyMovement: false);
                steps++;

                if (State.hasActiveEncounter && AutoPauseOnEncounter)
                    break;
            }
        }

        public void AdvanceOneDay()
        {
            AdvanceOneDay(advanceArmyMovement: true);
        }

        public void AdvanceOneDay(bool advanceArmyMovement)
        {
            if (State == null) return;

            LordState player = State.GetPlayerLord();
            int playerKingdomId = player != null ? player.kingdomId : -1;
            int prevOpenMotions = CountActivePlayerMotions(playerKingdomId);
            int prevOpenChallenges = CountActivePlayerChallenges(State.playerLordId);

            // 1. Advance Calendar (30 days/month, 12 months/year)
            State.AdvanceCalendarDay();

            // 2. Fief Governance & Living Economy
            FiefGovernanceSystem.DailyTick(State, World, Rng);
            EconomySystem.DailyTick(State, World, Rng);
            if (State.day == 1)
            {
                FiefGovernanceSystem.MonthlyTick(State, World, Rng);
                EconomySystem.MonthlyTick(State, World);
            }

            // 3. Politics, Council Motions, Law Reforms & Doge Elections
            PoliticsSystem.DailyTick(State, World, Rng, HandlePassedCouncilMotion);

            // 4. Diplomacy, Wars, Warscore, Reparations, Trade & AI Treaties
            DiplomacyTradeSystem.DailyTick(State, World, Rng, HandleFiefAnnexed);

            // 4b. Dynasty: Aging, births, betrothals, succession, secret discovery & plots
            DynastySystem.DailyTick(State, World, Rng);

            // 4c. Character birthday aging, life stage logs & natural death
            CharacterSystem.DailyTick(
                State,
                World,
                Rng,
                (dead, succ) => OnLordDiedNatural?.Invoke(dead, succ),
                deadPlayer =>
                {
                    SpeedLevel = 0;
                    _dayAccumulator = 0f;
                    OnPlayerDiedNatural?.Invoke(deadPlayer);
                });

            // 5. Armies, Path Movement (when stepping by day), Clashes, Sieges & Strategic AI
            CampaignArmySystem.DailyTick(
                State,
                World,
                TerrainGrid,
                Rng,
                HandleEncounterTriggered,
                HandleFiefOccupied,
                advanceMovement: advanceArmyMovement);

            // 5b. Logistics: daily supply consumption & zero-supply attrition/morale penalties
            LogisticsSystem.DailyTick(State, World);

            // 5c. Fog of War, Courier Reports, Ghost Markers & Spy Networks
            CampaignIntelEngine.DailyTick(State, World, Rng);

            // 5d. Frontier Bandits, War Deserters, Smugglers & Hideouts (caps, despawn, discovery, prosperity drain)
            RogueBandEngine.DailyTick(
                State,
                World,
                TerrainGrid,
                Rng,
                (msg, fid) => OnUrgentNotification?.Invoke(msg, fid),
                HandleEncounterTriggered);

            // 6. Emit urgent notifications when new player-facing motions or challenges spawn
            int curOpenMotions = CountActivePlayerMotions(playerKingdomId);
            if (curOpenMotions > prevOpenMotions)
            {
                PoliticalMotion newest = FindLatestActivePlayerMotion(playerKingdomId);
                if (newest != null)
                {
                    OnUrgentNotification?.Invoke($"Council Motion: {newest.summary}", newest.targetFiefId);
                }
            }

            int curOpenChallenges = CountActivePlayerChallenges(State.playerLordId);
            if (curOpenChallenges > prevOpenChallenges)
            {
                ClanChallengeEvent newestCh = FindLatestActivePlayerChallenge(State.playerLordId);
                if (newestCh != null)
                {
                    OnUrgentNotification?.Invoke($"Clan Challenge: {newestCh.summary}", newestCh.disputedFiefId);
                }
            }

            if (State.dynasty?.pendingUniversityToasts != null && State.dynasty.pendingUniversityToasts.Count > 0)
            {
                for (int t = 0; t < State.dynasty.pendingUniversityToasts.Count; t++)
                {
                    UniversityToastEntry toast = State.dynasty.pendingUniversityToasts[t];
                    if (toast != null && !string.IsNullOrEmpty(toast.message))
                        OnUrgentNotification?.Invoke(toast.message, toast.fiefId);
                }
                State.dynasty.pendingUniversityToasts.Clear();
            }

            CourtshipEngine.DrainPendingToasts(State, OnUrgentNotification);

            // 6b. Contextual Mechanics Quests
            PollQuestsDaily();

            // 7. Periodic Autosave every 30 days
            if (SaveStore != null && State.totalDays > 0 && State.totalDays % 30 == 0)
            {
                SaveStore.SaveAutosave(State);
            }

            OnStateChanged?.Invoke();
        }

        public bool OrderPlayerArmyToWorldPos(
            float worldX,
            float worldY,
            int clickedFiefId,
            int clickedArmyLordId,
            out string reason)
        {
            reason = null;
            if (State == null)
            {
                reason = "No active campaign.";
                return false;
            }

            bool ok = CampaignArmySystem.OrderArmyMoveToWorldPos(
                State,
                World,
                TerrainGrid,
                State.playerLordId,
                worldX,
                worldY,
                clickedFiefId,
                clickedArmyLordId,
                out reason);

            if (ok)
            {
                QuestEngine.RecordMarchToAnotherFief(State);
                PollQuestsDaily();
                OnArmiesMoved?.Invoke();
                OnStateChanged?.Invoke();
            }

            return ok;
        }

        public bool BuySuppliesAtFief(
            int fiefId,
            float requestedAmount,
            out float purchasedAmount,
            out float totalCost,
            out string reason)
        {
            purchasedAmount = 0f;
            totalCost = 0f;
            reason = null;

            if (State == null)
            {
                reason = "No active campaign.";
                return false;
            }

            bool ok = LogisticsSystem.BuySupplies(
                State,
                World,
                State.playerLordId,
                fiefId,
                requestedAmount,
                out purchasedAmount,
                out totalCost,
                out reason);

            if (ok)
                OnStateChanged?.Invoke();

            return ok;
        }

        public bool PlunderFief(
            int fiefId,
            out float gainedSupplies,
            out float gainedGold,
            out string reason)
        {
            gainedSupplies = 0f;
            gainedGold = 0f;
            reason = null;

            if (State == null)
            {
                reason = "No active campaign.";
                return false;
            }

            bool ok = LogisticsSystem.PlunderFief(
                State,
                World,
                State.playerLordId,
                fiefId,
                out gainedSupplies,
                out gainedGold,
                out reason);

            if (ok)
                OnStateChanged?.Invoke();

            return ok;
        }

        public bool ExecutePeaceTreaty(PeaceTreatyDraft draft, out List<int> annexedFiefIds, out string reason)
        {
            annexedFiefIds = new List<int>();
            reason = null;

            if (State == null)
            {
                reason = "No active campaign.";
                return false;
            }

            bool ok = DiplomacyTradeSystem.ExecutePeaceTreaty(State, World, draft, HandleFiefAnnexed, out annexedFiefIds, out reason);
            if (ok) { QuestEngine.RecordPeaceTreatySigned(State); PollQuestsDaily(); OnStateChanged?.Invoke(); }
            return ok;
        }

        public bool DeclareIndependence(string newKingdomName, out int newKingdomId, out string reason)
        {
            newKingdomId = -1;
            reason = null;
            if (State == null) { reason = "No active campaign."; return false; }

            LordState player = State.GetPlayerLord();
            if (player == null) { reason = "Player lord not found."; return false; }

            int formerLiegeKingdomId = player.kingdomId;
            bool ok = PoliticsSystem.DeclareIndependence(State, World, player.id, newKingdomName, out newKingdomId, out reason);
            if (!ok) return false;

            KingdomState newK = State.GetKingdom(newKingdomId);
            string warName = $"War of {(newK != null ? newK.name : "Independence")}";
            DiplomacyTradeSystem.DeclareWar(State, World, formerLiegeKingdomId, newKingdomId, warName, out _, out _);

            QuestEngine.RecordIndependenceDeclared(State);
            PollQuestsDaily();
            OnUrgentNotification?.Invoke($"Independence Declared! {warName} has begun.", newK != null ? newK.capitalFiefId : -1);
            OnStateChanged?.Invoke();
            return true;
        }

        public CampaignBattleContext BuildActiveEncounterContext()
        {
            if (State == null || !State.hasActiveEncounter || State.activeEncounter == null)
                return null;

            return CampaignBattleBridge.BuildBattleContext(State, World, State.activeEncounter, TerrainGrid);
        }

        public CampaignBattleResult AutoResolveActiveEncounter(SkillTreeStore skills)
        {
            CampaignBattleContext ctx = BuildActiveEncounterContext();
            if (ctx == null) return null;

            CampaignBattleResult result = CampaignBattleBridge.AutoResolve(ctx, skills, Rng);
            ApplyLiveBattleResult(ctx, result);
            return result;
        }

        public void ApplyLiveBattleResult(CampaignBattleContext ctx, CampaignBattleResult result)
        {
            if (State == null || ctx == null || result == null) return;

            CampaignBattleBridge.ApplyBattleOutcome(State, World, ctx, result);

            if (RogueStateRegistry.TryGet(State, out RogueWorldState rogues) &&
                rogues.lastSummary != null &&
                rogues.lastSummary.encounterId == ctx.encounterId &&
                rogues.lastSummary.territoryRewardUncia > 0)
            {
                RoguePostBattleSummary rs = rogues.lastSummary;
                string who = !string.IsNullOrEmpty(rs.territoryLordName) ? rs.territoryLordName : "local authorities";
                OnUrgentNotification?.Invoke(
                    $"Reward from {who}: +{rs.territoryRewardUncia} u, +{rs.territoryRelationGain} rel, +{rs.territoryRenownGain:0.#} Renown",
                    ctx.fiefId);
            }

            // Refresh warscores across active wars after combat/occupation updates
            if (State.wars != null)
            {
                for (int i = 0; i < State.wars.Count; i++)
                {
                    if (State.wars[i] != null && State.wars[i].isActive)
                        DiplomacyTradeSystem.RecalculateWarscore(State, World, State.wars[i]);
                }
            }

            if (result.playerWon) QuestEngine.RecordFieldBattleWon(State);
            if (result.capturedNobles != null && result.capturedNobles.Count > 0) QuestEngine.RecordRansomOrCaptiveNegotiated(State);
            PollQuestsDaily();
            OnStateChanged?.Invoke();
        }

        public void WithdrawFromActiveEncounter()
        {
            if (State == null || !State.hasActiveEncounter || State.activeEncounter == null)
                return;

            PendingEncounter enc = State.activeEncounter;
            LordState player = State.GetPlayerLord();

            if (enc.kind == EncounterKind.ClanDuel)
            {
                // Withdrawing from a Clan Duel concedes the disputed fief without bloodshed
                CampaignBattleContext ctx = BuildActiveEncounterContext();
                if (ctx != null)
                {
                    var forfeitResult = new CampaignBattleResult
                    {
                        encounterId = ctx.encounterId,
                        playerWon = false,
                        retreated = true,
                        survivingPlayerSquadHpRatios = ctx.playerSquadHpRatios != null
                            ? new List<float>(ctx.playerSquadHpRatios) : new List<float>(),
                        survivingPlayerCommanderHpRatio = ctx.playerCommanderHpRatio,
                        survivingEnemySquadHpRatios = ctx.enemySquadHpRatios != null
                            ? new List<float>(ctx.enemySquadHpRatios) : new List<float>(),
                        survivingEnemyCommanderHpRatio = ctx.enemyCommanderHpRatio,
                        summaryText = $"{player?.name ?? "Player"} withdrew from the Clan Duel."
                    };
                    ApplyLiveBattleResult(ctx, forfeitResult);
                    return;
                }
            }

            // Standard withdrawal from FieldBattle or SiegeAssault
            if (enc.kind == EncounterKind.SiegeAssault && enc.isPlayerAttacker)
            {
                FiefState besieged = State.GetFief(enc.fiefId);
                if (besieged != null && besieged.siege != null && besieged.siege.besiegingArmyLordId == State.playerLordId)
                {
                    besieged.siege.active = false;
                    besieged.siege.besiegingArmyLordId = -1;
                    besieged.siege.besiegingKingdomId = -1;
                    besieged.siege.siegeProgress = 0f;
                }
            }

            if (player != null && player.army != null)
            {
                player.army.isInSiege = false;
                player.army.morale = Math.Max(20, player.army.morale - 10);
                CampaignArmySystem.RetreatArmyToNearestFriendlyFief(State, World, player);
            }

            if (RogueStateRegistry.TryGet(State, out RogueWorldState wRogues) &&
                wRogues.activeEncounter != null &&
                wRogues.activeEncounter.encounterId == enc.encounterId)
            {
                RogueBandState rb = wRogues.GetBand(wRogues.activeEncounter.bandId);
                if (rb != null)
                {
                    rb.status = RogueBandStatus.Active;
                    rb.disengageImmunityDays = 4.0f;
                }
                RogueHideoutState rh = wRogues.GetHideout(wRogues.activeEncounter.hideoutId);
                if (rh != null) rh.disengageImmunityDays = 4.0f;
                wRogues.activeEncounter = null;
            }

            enc.resolved = true;
            State.hasActiveEncounter = false;

            CongiaFiefDef fDef = World.GetFief(enc.fiefId);
            string fName = fDef != null ? fDef.DisplayName : $"Fief #{enc.fiefId}";
            State.AddLog("Military", $"{player?.name ?? "Your warhost"} withdrew from engagement at {fName}.", enc.fiefId);
            OnStateChanged?.Invoke();
        }

        public bool ResolveSmugglerChoice(SmugglerChoice choice, out RoguePostBattleSummary summary, out string message)
        {
            summary = null;
            message = null;
            if (State == null) { message = "No active campaign."; return false; }

            bool ok = CampaignBattleBridge.ResolveSmugglerEncounterChoice(State, World, choice, Rng, out summary, out message);
            if (!ok) return false;

            if (summary != null && summary.smugglerScandalTriggered)
            {
                int fiefId = State.activeEncounter != null ? State.activeEncounter.fiefId : -1;
                OnUrgentNotification?.Invoke(message, fiefId);
            }
            else if (summary != null && summary.smugglerArrested && summary.territoryRewardUncia > 0)
            {
                int fiefId = State.activeEncounter != null ? State.activeEncounter.fiefId : -1;
                OnUrgentNotification?.Invoke(message, fiefId);
            }

            QuestEngine.RecordSmugglerResolved(State);
            PollQuestsDaily();
            OnStateChanged?.Invoke();
            return true;
        }

        public bool HireDefeatedDeserters(out string reason)
        {
            reason = null;
            if (State == null) { reason = "No active campaign."; return false; }
            bool ok = RogueBandEngine.TryHireDefeatedDeserters(State, out reason);
            if (ok) { QuestEngine.RecordDesertersHired(State); PollQuestsDaily(); OnStateChanged?.Invoke(); }
            return ok;
        }

        public bool OrderPlayerInterceptRogue(int bandId, int hideoutId, out string reason)
        {
            reason = null;
            if (State == null || !RogueStateRegistry.TryGet(State, out RogueWorldState rogues))
            {
                reason = "No active frontier threat.";
                return false;
            }

            float tx, ty;
            int fiefId;
            string label;
            if (bandId > 0)
            {
                RogueBandState b = rogues.GetBand(bandId);
                if (b == null || b.status != RogueBandStatus.Active) { reason = "Band is no longer active."; return false; }
                tx = b.worldX; ty = b.worldY; fiefId = b.currentFiefId; label = b.name;
            }
            else
            {
                RogueHideoutState h = rogues.GetHideout(hideoutId);
                if (h == null || h.isCleared || !h.isDiscovered) { reason = "Hideout not available."; return false; }
                tx = h.worldX; ty = h.worldY; fiefId = h.fiefId; label = h.name;
            }

            bool ok = OrderPlayerArmyToWorldPos(tx, ty, fiefId, -1, out reason);
            if (ok) reason = $"Intercepting {label}.";
            return ok;
        }

        public bool ResolveClanChallenge(int challengeId, int choice, out string reason)
        {
            reason = null;
            if (State == null)
            {
                reason = "No active campaign.";
                return false;
            }

            bool ok = PoliticsSystem.ResolveClanChallenge(
                State,
                World,
                challengeId,
                choice,
                out PendingEncounter duelEnc,
                out reason);

            if (!ok) return false;

            if (duelEnc != null && !duelEnc.resolved && State.hasActiveEncounter)
            {
                if (AutoPauseOnEncounter)
                {
                    SpeedLevel = 0;
                    _dayAccumulator = 0f;
                }
                OnEncounterTriggered?.Invoke(duelEnc);
            }

            OnStateChanged?.Invoke();
            return true;
        }

        public bool InitiateRivalSuitorDuel(int courtshipId, int rivalCharId, out string reason)
        {
            reason = null;
            if (State == null)
            {
                reason = "No active campaign.";
                return false;
            }
            PendingRivalDuelRecord duel = CourtshipEngine.CreateFirstBloodDuel(
                State, World, courtshipId, rivalCharId, out PendingEncounter duelEnc, out reason);
            if (duel == null || duelEnc == null) return false;

            if (AutoPauseOnEncounter)
            {
                SpeedLevel = 0;
                _dayAccumulator = 0f;
            }
            OnEncounterTriggered?.Invoke(duelEnc);
            OnStateChanged?.Invoke();
            return true;
        }

        public void NotifyExternalStateChange()
        {
            OnStateChanged?.Invoke();
        }

        // ----------------------------------------------------------------
        // Internal Event Wiring Between Systems
        // ----------------------------------------------------------------

        private void HandlePassedCouncilMotion(PoliticalMotion motion)
        {
            if (State == null || motion == null) return;

            switch (motion.motionType)
            {
                case MotionType.DeclareWar:
                    DiplomacyTradeSystem.DeclareWar(
                        State, World, motion.kingdomId, motion.targetKingdomId, null, out _, out _);
                    break;

                case MotionType.ProposePeace:
                    ExecutePassedPeaceMotion(motion);
                    break;

                case MotionType.TradePact:
                    DiplomacyTradeSystem.SignKingdomTradePact(
                        State, motion.kingdomId, motion.targetKingdomId, out _);
                    break;

                case MotionType.RecruitmentPact:
                    DiplomacyTradeSystem.SignRecruitmentDeal(
                        State, motion.kingdomId, motion.targetKingdomId, out _);
                    break;

                case MotionType.TariffChange:
                    DiplomacyTradeSystem.SetKingdomTariff(
                        State, motion.kingdomId, motion.targetKingdomId, motion.newTaxRate, false, out _);
                    break;

                case MotionType.Embargo:
                    DiplomacyTradeSystem.SetKingdomTariff(
                        State, motion.kingdomId, motion.targetKingdomId, 1.0f, true, out _);
                    break;
            }
        }

        private void ExecutePassedPeaceMotion(PoliticalMotion motion)
        {
            PeaceTreatyDraft draft = motion.peaceDraft;
            int targetKingdomId = motion.targetKingdomId > 0
                ? motion.targetKingdomId
                : (draft != null ? draft.targetKingdomId : -1);

            WarState war = DiplomacyTradeSystem.FindActiveWarBetween(State, motion.kingdomId, targetKingdomId);
            if (war == null) return;

            if (draft == null || draft.warId <= 0)
            {
                draft = new PeaceTreatyDraft
                {
                    warId = war.warId,
                    proposerKingdomId = motion.kingdomId,
                    targetKingdomId = targetKingdomId,
                    truceMonths = DiplomacyTradeSystem.DefaultTruceMonths
                };
            }
            else
            {
                draft.warId = war.warId;
                if (draft.proposerKingdomId <= 0) draft.proposerKingdomId = motion.kingdomId;
                if (draft.targetKingdomId <= 0) draft.targetKingdomId = targetKingdomId;
            }

            if (DiplomacyTradeSystem.EvaluatePeaceAcceptance(State, World, draft, out _, out _))
            {
                DiplomacyTradeSystem.ExecutePeaceTreaty(State, World, draft, HandleFiefAnnexed, out _, out _);
            }
            else
            {
                KingdomState tk = State.GetKingdom(targetKingdomId);
                State.AddLog("Diplomacy", $"{tk?.name ?? "The enemy"} rejected the council's peace terms.");
            }
        }

        private void HandleFiefAnnexed(int fiefId, int victorKingdomId, int occupierLordId)
        {
            if (State == null) return;

            PoliticalMotion grantMotion = PoliticsSystem.QueueAnnexedFiefDistribution(
                State,
                World,
                fiefId,
                victorKingdomId,
                occupierLordId);

            LordState player = State.GetPlayerLord();
            if (player != null && player.kingdomId == victorKingdomId)
            {
                CongiaFiefDef fDef = World.GetFief(fiefId);
                string fName = fDef != null ? fDef.DisplayName : $"Fief #{fiefId}";
                string msg = grantMotion != null
                    ? $"Annexed {fName}: {grantMotion.summary}"
                    : $"Annexed {fName} claimed under Right of Conquest!";
                OnUrgentNotification?.Invoke(msg, fiefId);
            }
        }

        private void HandleEncounterTriggered(PendingEncounter encounter)
        {
            if (State == null || encounter == null) return;

            State.hasActiveEncounter = true;
            State.activeEncounter = encounter;

            if (AutoPauseOnEncounter)
            {
                SpeedLevel = 0;
                _dayAccumulator = 0f;
            }

            OnEncounterTriggered?.Invoke(encounter);
        }

        private void HandleFiefOccupied(int fiefId, int occupierKingdomId, int occupierLordId)
        {
            if (State == null) return;

            if (State.wars != null)
            {
                for (int i = 0; i < State.wars.Count; i++)
                {
                    WarState w = State.wars[i];
                    if (w != null && w.isActive && w.InvolvesKingdom(occupierKingdomId))
                        DiplomacyTradeSystem.RecalculateWarscore(State, World, w);
                }
            }

            LordState player = State.GetPlayerLord();
            FiefState fief = State.GetFief(fiefId);
            if (player != null && fief != null &&
                (fief.ownerLordId == player.id || occupierLordId == player.id))
            {
                CongiaFiefDef fDef = World.GetFief(fiefId);
                string fName = fDef != null ? fDef.DisplayName : $"Fief #{fiefId}";
                string msg = occupierLordId == player.id
                    ? $"Your warhost occupied {fName}!"
                    : $"Enemy forces occupied your fief of {fName}!";
                OnUrgentNotification?.Invoke(msg, fiefId);
            }

            OnStateChanged?.Invoke();
        }

        private int CountActivePlayerMotions(int playerKingdomId)
        {
            if (State == null || State.motions == null || playerKingdomId <= 0) return 0;
            int count = 0;
            for (int i = 0; i < State.motions.Count; i++)
            {
                PoliticalMotion m = State.motions[i];
                if (m != null && !m.resolved && m.kingdomId == playerKingdomId)
                    count++;
            }
            return count;
        }

        private PoliticalMotion FindLatestActivePlayerMotion(int playerKingdomId)
        {
            if (State == null || State.motions == null || playerKingdomId <= 0) return null;
            for (int i = State.motions.Count - 1; i >= 0; i--)
            {
                PoliticalMotion m = State.motions[i];
                if (m != null && !m.resolved && m.kingdomId == playerKingdomId)
                    return m;
            }
            return null;
        }

        private int CountActivePlayerChallenges(int playerLordId)
        {
            if (State == null || State.clanChallenges == null || playerLordId <= 0) return 0;
            int count = 0;
            for (int i = 0; i < State.clanChallenges.Count; i++)
            {
                ClanChallengeEvent c = State.clanChallenges[i];
                if (c != null && !c.resolved && (c.targetLordId == playerLordId || c.challengerLordId == playerLordId))
                    count++;
            }
            return count;
        }

        private ClanChallengeEvent FindLatestActivePlayerChallenge(int playerLordId)
        {
            if (State == null || State.clanChallenges == null || playerLordId <= 0) return null;
            for (int i = State.clanChallenges.Count - 1; i >= 0; i--)
            {
                ClanChallengeEvent c = State.clanChallenges[i];
                if (c != null && !c.resolved && (c.targetLordId == playerLordId || c.challengerLordId == playerLordId))
                    return c;
            }
            return null;
        }
    }
}
