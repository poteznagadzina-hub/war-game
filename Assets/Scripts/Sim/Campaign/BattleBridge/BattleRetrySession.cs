using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Pre-commit campaign battle launch snapshot & idempotent commit guard.
    /// Holds the exact cloned CampaignBattleContext and mapSeed in memory so retrying
    /// a battle replays identical starting forces and commits casualties, regiment XP/Honors,
    /// captures, warscore, and Grand Ledger stats exactly once on Continue to Campaign.
    /// </summary>
    [Serializable]
    public class BattleRetrySession
    {
        private readonly CampaignBattleContext _snapshot;

        public int CachedMapSeed { get; }
        public int LaunchCampaignYear { get; }
        public bool GuidedQuestsEnabledAtLaunch { get; }
        public bool IsRetryEligible { get; }
        public int RetryCount { get; private set; }
        public bool IsCommitted { get; private set; }
        public CampaignBattleResult PendingResult { get; private set; }
        public bool HasPendingResult => PendingResult != null;

        /// <summary>
        /// Onboarding-only Retry eligibility rule:
        /// Retry Battle is allowed ONLY during Campaign Year 1 OR while Guided Quests are enabled.
        /// </summary>
        public static bool IsBattleRetryEligible(int campaignYear, bool guidedQuestsEnabled)
        {
            return campaignYear == 1 || guidedQuestsEnabled;
        }

        public static BattleRetrySession Create(
            CampaignBattleContext sourceContext,
            int campaignYear,
            bool guidedQuestsEnabled)
        {
            if (sourceContext == null)
                throw new ArgumentNullException(nameof(sourceContext));

            return new BattleRetrySession(sourceContext, campaignYear, guidedQuestsEnabled);
        }

        private BattleRetrySession(
            CampaignBattleContext sourceContext,
            int campaignYear,
            bool guidedQuestsEnabled)
        {
            _snapshot = CloneContext(sourceContext);
            CachedMapSeed = _snapshot.mapSeed;
            LaunchCampaignYear = campaignYear;
            GuidedQuestsEnabledAtLaunch = guidedQuestsEnabled;
            IsRetryEligible = IsBattleRetryEligible(campaignYear, guidedQuestsEnabled);
            RetryCount = 0;
            IsCommitted = false;
        }

        /// <summary>
        /// Returns an isolated deep clone of the pre-battle launch context with the cached mapSeed.
        /// </summary>
        public CampaignBattleContext CreateFreshLaunchContext()
        {
            CampaignBattleContext clone = CloneContext(_snapshot);
            clone.mapSeed = CachedMapSeed;
            return clone;
        }

        /// <summary>
        /// Stages the battle result without mutating CampaignState yet.
        /// Returns false if this session has already been committed.
        /// </summary>
        public bool SetPendingResult(CampaignBattleResult result)
        {
            if (IsCommitted || result == null) return false;
            PendingResult = result;
            return true;
        }

        /// <summary>
        /// Discards any pending post-battle result, increments RetryCount, and returns
        /// an identical pre-battle launch context for a clean retry.
        /// Returns null when ineligible or already committed.
        /// </summary>
        public CampaignBattleContext DiscardAndPrepareRetry()
        {
            if (IsCommitted || !IsRetryEligible) return null;
            PendingResult = null;
            RetryCount++;
            return CreateFreshLaunchContext();
        }

        /// <summary>
        /// Commits the staged PendingResult to CampaignState exactly once.
        /// Subsequent calls are safe no-ops returning false (zero double-counting).
        /// </summary>
        public bool TryCommit(
            CampaignState state,
            CongiaWorldBlueprint world,
            out CampaignBattleResult committedResult)
        {
            committedResult = null;
            if (IsCommitted || PendingResult == null || state == null)
                return false;

            IsCommitted = true;
            committedResult = PendingResult;
            CampaignBattleBridge.ApplyBattleOutcome(state, world, CreateFreshLaunchContext(), committedResult);
            return true;
        }

        public static CampaignBattleContext CloneContext(CampaignBattleContext src)
        {
            if (src == null) return null;

            return new CampaignBattleContext
            {
                encounterId = src.encounterId,
                kind = src.kind,
                contextKind = src.contextKind,
                fiefId = src.fiefId,
                battleTitle = src.battleTitle,
                attackerLordId = src.attackerLordId,
                defenderLordId = src.defenderLordId,
                playerIsAttacker = src.playerIsAttacker,
                terrainConfig = CloneMapConfig(src.terrainConfig),
                mapSeed = src.mapSeed,
                defenderFortificationBonus = src.defenderFortificationBonus,
                battleWorldX = src.battleWorldX,
                battleWorldY = src.battleWorldY,
                hasBattleWorldPos = src.hasBattleWorldPos,

                playerPreset = ClonePreset(src.playerPreset),
                playerSquadHpRatios = src.playerSquadHpRatios != null ? new List<float>(src.playerSquadHpRatios) : new List<float>(),
                playerSquadOriginBonuses = src.playerSquadOriginBonuses != null ? new List<SquadOriginBonuses>(src.playerSquadOriginBonuses) : new List<SquadOriginBonuses>(),
                playerSquadRegiments = CloneRegiments(src.playerSquadRegiments),
                playerCommanderHpRatio = src.playerCommanderHpRatio,
                playerCourierSpeedBonusPct = src.playerCourierSpeedBonusPct,

                enemyPreset = ClonePreset(src.enemyPreset),
                enemySquadHpRatios = src.enemySquadHpRatios != null ? new List<float>(src.enemySquadHpRatios) : new List<float>(),
                enemySquadOriginBonuses = src.enemySquadOriginBonuses != null ? new List<SquadOriginBonuses>(src.enemySquadOriginBonuses) : new List<SquadOriginBonuses>(),
                enemySquadRegiments = CloneRegiments(src.enemySquadRegiments),
                enemyCommanderHpRatio = src.enemyCommanderHpRatio,
                enemyCourierSpeedBonusPct = src.enemyCourierSpeedBonusPct,
                enemyGarrisonStrength = src.enemyGarrisonStrength,
                enemyDefenderLordSquadCount = src.enemyDefenderLordSquadCount,

                playerMartialPowerMult = src.playerMartialPowerMult,
                enemyMartialPowerMult = src.enemyMartialPowerMult,
                playerValorRenownMult = src.playerValorRenownMult,
                playerValorCommanderBonusPct = src.playerValorCommanderBonusPct,
                enemyValorCommanderBonusPct = src.enemyValorCommanderBonusPct,

                playerCompanions = CloneCompanions(src.playerCompanions),
                playerCommanderCharId = src.playerCommanderCharId,
                enemyCommanderCharId = src.enemyCommanderCharId,

                isNonLethalFirstBloodDuel = src.isNonLethalFirstBloodDuel,
                rivalCourtshipId = src.rivalCourtshipId,
                rivalSuitorCharId = src.rivalSuitorCharId,
                rivalSuitorHouseLordId = src.rivalSuitorHouseLordId
            };
        }

        private static MapGenerationConfig CloneMapConfig(MapGenerationConfig src)
        {
            if (src == null) return null;
            return new MapGenerationConfig
            {
                autoRandomize = src.autoRandomize,
                forestDensity = src.forestDensity,
                riverMode = src.riverMode,
                seaMode = src.seaMode,
                twistChaos = src.twistChaos,
                hillIntensity = src.hillIntensity,
                lakeSetting = src.lakeSetting,
                roadDensity = src.roadDensity,
                localTerrain = src.localTerrain
            };
        }

        private static ArmyPreset ClonePreset(ArmyPreset src)
        {
            if (src == null) return null;
            ArmyPreset copy = src.Clone(asCustom: false);
            copy.id = src.id;
            copy.isBuiltIn = src.isBuiltIn;
            return copy;
        }

        private static List<SquadRegimentSnapshot> CloneRegiments(List<SquadRegimentSnapshot> src)
        {
            var list = new List<SquadRegimentSnapshot>();
            if (src == null) return list;
            for (int i = 0; i < src.Count; i++)
            {
                SquadRegimentSnapshot r = src[i];
                if (r == null)
                {
                    list.Add(new SquadRegimentSnapshot());
                    continue;
                }
                list.Add(new SquadRegimentSnapshot
                {
                    regimentId = r.regimentId,
                    regimentName = r.regimentName,
                    rank = r.rank,
                    traits = r.traits != null ? new List<RegimentTrait>(r.traits) : new List<RegimentTrait>(),
                    modifiers = r.modifiers
                });
            }
            return list;
        }

        private static List<CampaignCompanionUnit> CloneCompanions(List<CampaignCompanionUnit> src)
        {
            var list = new List<CampaignCompanionUnit>();
            if (src == null) return list;
            for (int i = 0; i < src.Count; i++)
            {
                CampaignCompanionUnit c = src[i];
                if (c == null) continue;
                list.Add(new CampaignCompanionUnit
                {
                    charId = c.charId,
                    name = c.name,
                    martial = c.martial,
                    valor = c.valor,
                    loadout = c.loadout != null ? c.loadout.Clone() : null
                });
            }
            return list;
        }
    }
}
