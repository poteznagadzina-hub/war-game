using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace WarGame.Campaign
{
    public enum RogueBandKind
    {
        RoadBandits = 0,
        WarDeserters = 1,
        Smugglers = 2
    }

    public enum SmugglerChoice
    {
        AttackAndLoot = 0,
        ArrestAndHandOver = 1,
        TakeBribe = 2
    }

    public enum RogueBandStatus
    {
        Active = 0,
        Engaged = 1,
        Defeated = 2,
        Dispersed = 3,
        Arrested = 4,
        Bribed = 5
    }

    [Serializable]
    public class RogueCargoItem
    {
        public int goodId;
        public float quantity;
        public float estUnitValue;
    }

    [Serializable]
    public class RogueBandState
    {
        public int bandId;
        public RogueBandKind kind;
        public string name = string.Empty;
        public RogueBandStatus status = RogueBandStatus.Active;

        public float worldX;
        public float worldY;
        public float homeWorldX;
        public float homeWorldY;
        public int currentFiefId = -1;
        public float targetWorldX;
        public float targetWorldY;
        public float headingDeg;
        public bool isMoving;
        public float roamTimerDays;
        public float speedPerDay = 0.22f;

        public int sourceWarId = -1;
        public int sourceKingdomId = -1;
        public int sourceHideoutId = -1;
        public int squadCount;
        public int tierLevel; // 0=early, 1=mid, 2=veteran
        public SquadLoadout commander;
        public List<CampaignSquadEntry> squads = new List<CampaignSquadEntry>();
        public float commanderHpRatio = 1f;
        public float xpRewardMult = 1f;
        public int moralePenaltyOnRecruit = 10;

        public float unciaLoot;
        public float supplyLoot;
        public List<RogueCargoItem> cargo = new List<RogueCargoItem>();

        public int spawnedDay;
        public int lastActivityDay;
        public int daysIdle;
        public int despawnAfterDays = 75;
        public float disengageImmunityDays;
        public bool isSpotted;
        public bool bribedByPlayer;

        public int GetActiveSquadCount()
        {
            if (squads == null) return 0;
            int count = 0;
            for (int i = 0; i < squads.Count; i++)
            {
                if (squads[i] != null && squads[i].loadout != null && squads[i].hpRatio > 0.02f)
                    count++;
            }
            return count;
        }
    }

    [Serializable]
    public class RogueHideoutState
    {
        public int hideoutId;
        public string name = string.Empty;
        public float worldX;
        public float worldY;
        public int fiefId = -1;
        public int ownerKingdomId = -1;
        public string biomeName = string.Empty;
        public int tier = 1; // 1..3

        public bool isDiscovered;
        public int discoveredDay = -1;
        public bool isCleared;

        public int lastSpawnDay = -1;
        public int spawnCooldownDays = 26;
        public int spawnedDay;
        public int lastActivityDay;
        public int daysIdle;
        public int despawnAfterDays = 120;
        public float disengageImmunityDays;
        public int activeBandCount;

        public SquadLoadout commander;
        public List<CampaignSquadEntry> garrisonSquads = new List<CampaignSquadEntry>();
        public float commanderHpRatio = 1f;

        public float unciaLoot;
        public float supplyLoot;
        public List<RogueCargoItem> cargo = new List<RogueCargoItem>();
    }

    [Serializable]
    public class DeserterRecruitOffer
    {
        public int bandId = -1;
        public List<CampaignSquadEntry> offeredSquads = new List<CampaignSquadEntry>();
        public int hireCostUncia;
        public int moralePenalty = 10;
        public float xpToClearPenalty = 100f;
        public bool claimed;
    }

    [Serializable]
    public class RecruitedDeserterCohort
    {
        public int cohortId;
        public int squadCount;
        public int moralePenaltyApplied = 10;
        public int startedDay;
        public Season startedSeason = Season.Spring;
        public float xpEarned;
        public float xpRequired = 100f;
        public bool isCleared;
    }

    [Serializable]
    public class RoguePendingEncounter
    {
        public int encounterId = -1;
        public int bandId = -1;
        public int hideoutId = -1;
        public bool isHideoutAssault;
        public RogueBandKind kind;
        public int fiefId = -1;
        public float battleWorldX;
        public float battleWorldY;

        public bool awaitingSmugglerChoice;
        public int smugglerArrestRewardUncia;
        public int smugglerArrestRelationGain;
        public float smugglerArrestRenownGain;
        public int smugglerBribeUncia;
        public float smugglerBribeDiscoveryChance;
    }

    [Serializable]
    public class RoguePostBattleSummary
    {
        public int encounterId = -1;
        public int bandId = -1;
        public int hideoutId = -1;
        public bool isHideoutAssault;
        public RogueBandKind rogueKind;
        public float supplyLootGained;
        public List<RogueCargoItem> recoveredCargo = new List<RogueCargoItem>();

        public int territoryLordId = -1;
        public int territoryKingdomId = -1;
        public string territoryLordName = string.Empty;
        public int territoryRewardUncia;
        public int territoryRelationGain;
        public float territoryRenownGain;

        public bool smugglerArrested;
        public bool smugglerBribed;
        public bool smugglerScandalTriggered;
        public int smugglerPenaltyRelation;
        public float smugglerPenaltyRenown;

        public DeserterRecruitOffer deserterOffer;
    }

    /// <summary>
    /// Root dynamic state for Frontier Bandits, Deserters, Smugglers &amp; Wilderness Hideouts.
    /// Stored per CampaignState via RogueStateRegistry so CampaignState.cs remains untouched,
    /// and serialized inside CampaignSaveStore.Rogues.cs as a top-level "roguesState" JSON field.
    /// 100% Unity JsonUtility-compatible (flat lists, no Dictionaries or jagged arrays).
    /// </summary>
    [Serializable]
    public class RogueWorldState
    {
        public bool initialized;
        public int nextBandId = 1;
        public int nextHideoutId = 1;
        public int nextCohortId = 1;
        public int lastDailyTickDay = -1;

        public List<RogueBandState> bands = new List<RogueBandState>();
        public List<RogueHideoutState> hideouts = new List<RogueHideoutState>();
        public List<RecruitedDeserterCohort> recruitedDeserters = new List<RecruitedDeserterCohort>();
        public RoguePendingEncounter activeEncounter;
        public RoguePostBattleSummary lastSummary;

        public int totalBandsCleared;
        public int totalHideoutsCleared;
        public int totalCaravansAmbushed;
        public int totalBribesTaken;
        public int totalScandalsExposed;

        public RogueBandState GetBand(int bandId)
        {
            if (bands == null || bandId <= 0) return null;
            for (int i = 0; i < bands.Count; i++)
            {
                if (bands[i] != null && bands[i].bandId == bandId)
                    return bands[i];
            }
            return null;
        }

        public RogueHideoutState GetHideout(int hideoutId)
        {
            if (hideouts == null || hideoutId <= 0) return null;
            for (int i = 0; i < hideouts.Count; i++)
            {
                if (hideouts[i] != null && hideouts[i].hideoutId == hideoutId)
                    return hideouts[i];
            }
            return null;
        }

        public bool HasActiveRogueEncounter => activeEncounter != null && activeEncounter.encounterId > 0;

        public int CountActiveBands()
        {
            if (bands == null) return 0;
            int n = 0;
            for (int i = 0; i < bands.Count; i++)
            {
                if (bands[i] != null && (bands[i].status == RogueBandStatus.Active || bands[i].status == RogueBandStatus.Engaged))
                    n++;
            }
            return n;
        }

        public int CountActiveBands(RogueBandKind kind)
        {
            if (bands == null) return 0;
            int n = 0;
            for (int i = 0; i < bands.Count; i++)
            {
                RogueBandState b = bands[i];
                if (b != null && b.kind == kind && (b.status == RogueBandStatus.Active || b.status == RogueBandStatus.Engaged))
                    n++;
            }
            return n;
        }

        public int CountActiveHideouts()
        {
            if (hideouts == null) return 0;
            int n = 0;
            for (int i = 0; i < hideouts.Count; i++)
            {
                if (hideouts[i] != null && !hideouts[i].isCleared)
                    n++;
            }
            return n;
        }

        public void EnsureLists()
        {
            if (bands == null) bands = new List<RogueBandState>();
            if (hideouts == null) hideouts = new List<RogueHideoutState>();
            if (recruitedDeserters == null) recruitedDeserters = new List<RecruitedDeserterCohort>();
            for (int i = 0; i < bands.Count; i++)
            {
                RogueBandState b = bands[i];
                if (b == null) continue;
                if (b.squads == null) b.squads = new List<CampaignSquadEntry>();
                if (b.cargo == null) b.cargo = new List<RogueCargoItem>();
            }
            for (int i = 0; i < hideouts.Count; i++)
            {
                RogueHideoutState h = hideouts[i];
                if (h == null) continue;
                if (h.garrisonSquads == null) h.garrisonSquads = new List<CampaignSquadEntry>();
                if (h.cargo == null) h.cargo = new List<RogueCargoItem>();
            }
            if (lastSummary != null && lastSummary.recoveredCargo == null)
                lastSummary.recoveredCargo = new List<RogueCargoItem>();
            if (lastSummary?.deserterOffer != null && lastSummary.deserterOffer.offeredSquads == null)
                lastSummary.deserterOffer.offeredSquads = new List<CampaignSquadEntry>();
        }
    }

    /// <summary>
    /// Leak-free per-CampaignState storage for RogueWorldState so CampaignState.cs does not need edits.
    /// </summary>
    public static class RogueStateRegistry
    {
        private static readonly ConditionalWeakTable<CampaignState, RogueWorldState> Table =
            new ConditionalWeakTable<CampaignState, RogueWorldState>();

        public static RogueWorldState GetOrCreate(CampaignState state)
        {
            if (state == null) return new RogueWorldState();
            return Table.GetValue(state, _ => new RogueWorldState());
        }

        public static bool TryGet(CampaignState state, out RogueWorldState rogues)
        {
            if (state == null)
            {
                rogues = null;
                return false;
            }
            return Table.TryGetValue(state, out rogues);
        }

        public static void Set(CampaignState state, RogueWorldState rogues)
        {
            if (state == null) return;
            RogueWorldState target = rogues ?? new RogueWorldState();
            target.EnsureLists();
            Table.Remove(state);
            Table.Add(state, target);
        }
    }
}
