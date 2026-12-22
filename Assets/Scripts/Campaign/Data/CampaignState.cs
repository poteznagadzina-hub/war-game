using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    [Serializable]
    public class Calendar
    {
        public const int DaysPerMonth = 30;
        public const int MonthsPerYear = 12;

        private static readonly string[] MonthNames =
        {
            "Jan", "Feb", "Mar", "Apr", "May", "Jun",
            "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"
        };

        public int year = 576;
        public int month = 1;
        public int day = 1;
        public int totalDays;

        public string GetDateString()
        {
            int m = month;
            if (m < 1) m = 1;
            if (m > MonthsPerYear) m = MonthsPerYear;
            int d = day < 1 ? 1 : day;
            return $"{d} {MonthNames[m - 1]}, {year} AE";
        }

        public string GetSeasonName()
        {
            if (month >= 3 && month <= 5) return "Spring";
            if (month >= 6 && month <= 8) return "Summer";
            if (month >= 9 && month <= 11) return "Autumn";
            return "Winter";
        }

        public void AdvanceDay()
        {
            totalDays++;
            day++;
            if (day > DaysPerMonth)
            {
                day = 1;
                month++;
                if (month > MonthsPerYear)
                {
                    month = 1;
                    year++;
                }
            }
        }
    }

    [Serializable]
    public class KingdomRelationEntry
    {
        public int targetKingdomId;
        public DiplomaticStance stance = DiplomaticStance.Neutral;
        public int opinion;
    }

    [Serializable]
    public class PoliticalFaction
    {
        public int factionId;
        public int kingdomId;
        public FactionType factionType;
        public string name;
        public int leaderLordId = -1;
        public List<int> memberLordIds = new List<int>();
    }

    [Serializable]
    public class KingdomState
    {
        public int id;
        public string name;
        public string fullName;
        public string colorHex;
        public PoliticalSystemType politicalSystem;
        public int rulerLordId = -1;
        public int capitalFiefId = -1;
        public int suzerainKingdomId = -1;
        public float treasury;
        public float vassalTaxRate = 0.15f;
        public float warExhaustion;
        public int nextElectionDay;
        public List<KingdomRelationEntry> relations = new List<KingdomRelationEntry>();
        public List<KingdomTariffEntry> tariffs = new List<KingdomTariffEntry>();
        public List<PoliticalFaction> factions = new List<PoliticalFaction>();

        public KingdomRelationEntry GetRelation(int otherKingdomId)
        {
            if (relations == null) return null;
            for (int i = 0; i < relations.Count; i++)
            {
                if (relations[i] != null && relations[i].targetKingdomId == otherKingdomId)
                    return relations[i];
            }
            return null;
        }

        public DiplomaticStance GetStance(int otherKingdomId)
        {
            if (otherKingdomId == id) return DiplomaticStance.Ally;
            KingdomRelationEntry entry = GetRelation(otherKingdomId);
            return entry != null ? entry.stance : DiplomaticStance.Neutral;
        }

        public void SetRelation(int otherKingdomId, DiplomaticStance stance, int opinion)
        {
            if (relations == null) relations = new List<KingdomRelationEntry>();
            int clampedOpinion = Math.Max(-100, Math.Min(100, opinion));
            KingdomRelationEntry existing = GetRelation(otherKingdomId);
            if (existing != null)
            {
                existing.stance = stance;
                existing.opinion = clampedOpinion;
                return;
            }

            relations.Add(new KingdomRelationEntry
            {
                targetKingdomId = otherKingdomId,
                stance = stance,
                opinion = clampedOpinion
            });
        }

        public void SetStance(int otherKingdomId, DiplomaticStance stance)
        {
            KingdomRelationEntry existing = GetRelation(otherKingdomId);
            int op = existing != null ? existing.opinion : 0;
            SetRelation(otherKingdomId, stance, op);
        }

        public void AdjustOpinion(int otherKingdomId, int delta)
        {
            KingdomRelationEntry existing = GetRelation(otherKingdomId);
            if (existing != null)
            {
                existing.opinion = Math.Max(-100, Math.Min(100, existing.opinion + delta));
            }
            else
            {
                SetRelation(otherKingdomId, DiplomaticStance.Neutral, delta);
            }
        }

        public KingdomTariffEntry GetTariff(int otherKingdomId)
        {
            if (tariffs == null) return null;
            for (int i = 0; i < tariffs.Count; i++)
            {
                if (tariffs[i] != null && tariffs[i].targetKingdomId == otherKingdomId)
                    return tariffs[i];
            }
            return null;
        }

        public void SetTariff(int otherKingdomId, float rate, bool embargo)
        {
            if (tariffs == null) tariffs = new List<KingdomTariffEntry>();
            float clamped = Math.Max(0f, Math.Min(1f, rate));
            KingdomTariffEntry existing = GetTariff(otherKingdomId);
            if (existing != null)
            {
                existing.rate = clamped;
                existing.embargo = embargo;
                return;
            }

            tariffs.Add(new KingdomTariffEntry
            {
                targetKingdomId = otherKingdomId,
                rate = clamped,
                embargo = embargo
            });
        }

        public bool IsAtWarWith(int otherKingdomId)
        {
            return GetStance(otherKingdomId) == DiplomaticStance.War;
        }
    }

    [Serializable]
    public class BuildingSlotState
    {
        public BuildingType buildingType;
        public int level = 1;
    }

    [Serializable]
    public class ConstructionOrder
    {
        public BuildingType buildingType;
        public int targetSlotIndex = -1;
        public int targetLevel = 1;
        public int daysRemaining;
        public int totalDays;
    }

    [Serializable]
    public class SiegeState
    {
        public bool active;
        public int besiegingArmyLordId = -1;
        public int besiegingKingdomId = -1;
        public int daysBesieged;
        public float siegeProgress;
        public float wallIntegrity = 100f;
    }

    [Serializable]
    public class LordContributionEntry
    {
        public int lordId;
        public float points;
    }

    [Serializable]
    public class FiefState
    {
        public int fiefId;
        public int ownerKingdomId;
        public int ownerLordId = -1;
        public int occupierKingdomId = -1;
        public int occupierLordId = -1;
        public FiefTier tier;
        public int population;
        public float development;
        public float prosperity;
        public float loyalty = 75f;
        public TaxPolicy taxPolicy = TaxPolicy.Normal;
        public int garrisonStrength;
        public int maxGarrison;
        public bool stewardAutoManage;
        public int lastInvestmentDay = -999;
        public List<BuildingSlotState> buildings = new List<BuildingSlotState>();
        public bool hasActiveConstruction;
        public ConstructionOrder activeConstruction = new ConstructionOrder();
        public SiegeState siege = new SiegeState();
        public List<LordContributionEntry> warContributions = new List<LordContributionEntry>();

        public bool IsOccupied => occupierKingdomId > 0 && occupierKingdomId != ownerKingdomId;

        public int EffectiveControllerKingdomId => IsOccupied ? occupierKingdomId : ownerKingdomId;

        public int GetBuildingLevel(BuildingType type)
        {
            if (buildings == null) return 0;
            for (int i = 0; i < buildings.Count; i++)
            {
                if (buildings[i] != null && buildings[i].buildingType == type)
                    return buildings[i].level;
            }
            return 0;
        }

        public bool HasBuilding(BuildingType type) => GetBuildingLevel(type) > 0;

        public void AddWarContribution(int lordId, float points)
        {
            if (points <= 0f) return;
            if (warContributions == null) warContributions = new List<LordContributionEntry>();
            for (int i = 0; i < warContributions.Count; i++)
            {
                if (warContributions[i] != null && warContributions[i].lordId == lordId)
                {
                    warContributions[i].points += points;
                    return;
                }
            }
            warContributions.Add(new LordContributionEntry { lordId = lordId, points = points });
        }

        public float GetWarContribution(int lordId)
        {
            if (warContributions == null) return 0f;
            for (int i = 0; i < warContributions.Count; i++)
            {
                if (warContributions[i] != null && warContributions[i].lordId == lordId)
                    return warContributions[i].points;
            }
            return 0f;
        }
    }

    [Serializable]
    public struct SquadOriginBonuses
    {
        public float weaponDamageBonusPct;
        public float armorBonusPct;
        public float rangedDamageBonusPct;
        public float rangedRangeBonusPct;
        public float cavalrySpeedBonusPct;
        public float courierSpeedBonusPct;

        public bool HasAnyBonus =>
            weaponDamageBonusPct > 0.0001f ||
            armorBonusPct > 0.0001f ||
            rangedDamageBonusPct > 0.0001f ||
            rangedRangeBonusPct > 0.0001f ||
            cavalrySpeedBonusPct > 0.0001f ||
            courierSpeedBonusPct > 0.0001f;
    }

    [Serializable]
    public class CampaignSquadEntry
    {
        public SquadLoadout loadout;
        public float hpRatio = 1f;
        public int originFiefId = -1;
        public float weaponDamageBonusPct;
        public float armorBonusPct;
        public float rangedDamageBonusPct;
        public float rangedRangeBonusPct;
        public float cavalrySpeedBonusPct;
        public float courierSpeedBonusPct;

        public SquadOriginBonuses GetOriginBonuses()
        {
            return new SquadOriginBonuses
            {
                weaponDamageBonusPct = weaponDamageBonusPct,
                armorBonusPct = armorBonusPct,
                rangedDamageBonusPct = rangedDamageBonusPct,
                rangedRangeBonusPct = rangedRangeBonusPct,
                cavalrySpeedBonusPct = cavalrySpeedBonusPct,
                courierSpeedBonusPct = courierSpeedBonusPct
            };
        }

        public void SetOriginBonuses(int sourceFiefId, SquadOriginBonuses b)
        {
            originFiefId = sourceFiefId;
            weaponDamageBonusPct = b.weaponDamageBonusPct;
            armorBonusPct = b.armorBonusPct;
            rangedDamageBonusPct = b.rangedDamageBonusPct;
            rangedRangeBonusPct = b.rangedRangeBonusPct;
            cavalrySpeedBonusPct = b.cavalrySpeedBonusPct;
            courierSpeedBonusPct = b.courierSpeedBonusPct;
        }
    }

    [Serializable]
    public struct ArmyWaypoint
    {
        public float x;
        public float y;
        public bool isSea;
        public int portFiefId;
    }

    [Serializable]
    public class CampaignArmyState
    {
        public int currentFiefId = -1;
        public float worldX;
        public float worldY;
        public int targetFiefId = -1;
        public List<int> pathFiefIds = new List<int>();
        public float segmentProgress;
        public bool isMoving;
        public bool isInSiege;
        public int morale = 85;
        public SquadLoadout commander;
        public float commanderHpRatio = 1f;
        public List<CampaignSquadEntry> squads = new List<CampaignSquadEntry>();

        // Free-roaming continuous 2D movement & animation state (backwards-compatible additions)
        public List<ArmyWaypoint> waypoints = new List<ArmyWaypoint>();
        public int waypointIndex;
        public float targetWorldX;
        public float targetWorldY;
        public int pursuitTargetLordId = -1;
        public bool isAtSea;
        public float headingDeg;
        public float walkCyclePhase;
        public float repathTimerDays;
        public float battleImmunityDays;
        public float rebuildDaysRemaining;

        public bool HasActiveWaypoints => waypoints != null && waypointIndex < waypoints.Count;

        public void ClearMovementOrder()
        {
            if (waypoints != null) waypoints.Clear();
            waypointIndex = 0;
            if (pathFiefIds != null) pathFiefIds.Clear();
            targetFiefId = -1;
            pursuitTargetLordId = -1;
            isMoving = false;
            segmentProgress = 0f;
            repathTimerDays = 0f;
        }

        public int GetActiveSquadCount()
        {
            if (squads == null) return 0;
            int count = 0;
            for (int i = 0; i < squads.Count; i++)
            {
                if (squads[i] != null && squads[i].loadout != null && squads[i].hpRatio > 0.01f)
                    count++;
            }
            return count;
        }

        public float GetAverageHpRatio()
        {
            if (squads == null || squads.Count == 0) return Math.Max(0f, Math.Min(1f, commanderHpRatio));
            float sum = 0f;
            int count = 0;
            for (int i = 0; i < squads.Count; i++)
            {
                if (squads[i] == null) continue;
                sum += Math.Max(0f, Math.Min(1f, squads[i].hpRatio));
                count++;
            }
            return count > 0 ? sum / count : 0f;
        }

        public float GetCombatPower()
        {
            float power = 0f;

            if (commander != null && commanderHpRatio > 0.01f)
            {
                ComputedSquadStats cs = EquipmentDatabase.ComputeStats(commander);
                float baseScore = 80f + cs.goldCost * 0.65f + cs.maxHP * 0.45f + cs.baseStrength * 2.5f;
                power += baseScore * Math.Max(0.1f, Math.Min(1f, commanderHpRatio));
            }

            if (squads != null)
            {
                for (int i = 0; i < squads.Count; i++)
                {
                    CampaignSquadEntry entry = squads[i];
                    if (entry == null || entry.loadout == null || entry.hpRatio <= 0.01f) continue;

                    ComputedSquadStats st = EquipmentDatabase.ComputeStats(entry.loadout);
                    float sqScore = (st.goldCost * 0.85f) + (st.maxHP * 0.55f) + (st.baseStrength * 3.0f) + (st.armor * 0.6f);
                    power += sqScore * Math.Max(0.05f, Math.Min(1f, entry.hpRatio));
                }
            }

            float moraleFactor = 0.70f + (Math.Max(0, Math.Min(100, morale)) / 100f) * 0.45f;
            return power * moraleFactor;
        }

        public ArmyPreset ToArmyPreset(string presetName = "Campaign Warhost")
        {
            var preset = new ArmyPreset
            {
                id = "campaign_army",
                presetName = string.IsNullOrEmpty(presetName) ? "Campaign Warhost" : presetName,
                isBuiltIn = false,
                commander = commander != null
                    ? commander.Clone()
                    : EquipmentDatabase.CreateDefaultLoadout(UnitType.Commander, "Lord's Guard"),
                squads = new List<SquadLoadout>()
            };

            EquipmentDatabase.SanitizeLoadout(preset.commander);

            if (squads != null)
            {
                for (int i = 0; i < squads.Count; i++)
                {
                    CampaignSquadEntry entry = squads[i];
                    if (entry == null || entry.loadout == null || entry.hpRatio <= 0.01f) continue;
                    SquadLoadout clone = entry.loadout.Clone();
                    EquipmentDatabase.SanitizeLoadout(clone);
                    preset.squads.Add(clone);
                }
            }

            return preset;
        }
    }

    [Serializable]
    public class LordRelationEntry
    {
        public int otherLordId;
        public int score;
    }

    [Serializable]
    public class LordState
    {
        public int id;
        public string name;
        public string houseName;
        public string bannerColorHex;
        public int kingdomId;
        public bool isPlayer;
        public bool isRuler;
        public NobleRank rank;
        public LordPersonality personality;
        public float gold;
        public float influence;
        public float renown;
        public float imperialMerit;
        public int factionId = -1;
        public CampaignArmyState army = new CampaignArmyState();
        public List<LordRelationEntry> relations = new List<LordRelationEntry>();

        public string FullTitle(PoliticalSystemType system = PoliticalSystemType.FeudalMonarchy)
        {
            string rankLabel = CampaignEnumHelpers.GetRankTitle(rank, system);
            return string.IsNullOrEmpty(houseName) ? $"{rankLabel} {name}" : $"{rankLabel} {name} of {houseName}";
        }

        public int GetRelation(int otherId)
        {
            if (otherId == id) return 100;
            if (relations == null) return 0;
            for (int i = 0; i < relations.Count; i++)
            {
                if (relations[i] != null && relations[i].otherLordId == otherId)
                    return relations[i].score;
            }
            return 0;
        }

        public void SetRelation(int otherId, int score)
        {
            if (otherId == id) return;
            if (relations == null) relations = new List<LordRelationEntry>();
            int clamped = Math.Max(-100, Math.Min(100, score));
            for (int i = 0; i < relations.Count; i++)
            {
                if (relations[i] != null && relations[i].otherLordId == otherId)
                {
                    relations[i].score = clamped;
                    return;
                }
            }
            relations.Add(new LordRelationEntry { otherLordId = otherId, score = clamped });
        }

        public void AdjustRelation(int otherId, int delta)
        {
            if (otherId == id || delta == 0) return;
            SetRelation(otherId, GetRelation(otherId) + delta);
        }
    }

    [Serializable]
    public class WarState
    {
        public int warId;
        public string name;
        public int startYear;
        public List<int> attackerKingdomIds = new List<int>();
        public List<int> defenderKingdomIds = new List<int>();
        public float warscore; // -100..+100 from attacker perspective
        public int attackerBattlesWon;
        public int defenderBattlesWon;
        public List<LordContributionEntry> contributions = new List<LordContributionEntry>();
        public bool isActive = true;

        public bool IsAttacker(int kingdomId) => attackerKingdomIds != null && attackerKingdomIds.Contains(kingdomId);

        public bool IsDefender(int kingdomId) => defenderKingdomIds != null && defenderKingdomIds.Contains(kingdomId);

        public bool InvolvesKingdom(int kingdomId) => IsAttacker(kingdomId) || IsDefender(kingdomId);

        public bool AreOpponents(int kingdomA, int kingdomB)
        {
            return (IsAttacker(kingdomA) && IsDefender(kingdomB)) ||
                   (IsDefender(kingdomA) && IsAttacker(kingdomB));
        }

        public void AddContribution(int lordId, float points)
        {
            if (points <= 0f) return;
            if (contributions == null) contributions = new List<LordContributionEntry>();
            for (int i = 0; i < contributions.Count; i++)
            {
                if (contributions[i] != null && contributions[i].lordId == lordId)
                {
                    contributions[i].points += points;
                    return;
                }
            }
            contributions.Add(new LordContributionEntry { lordId = lordId, points = points });
        }

        public float GetContribution(int lordId)
        {
            if (contributions == null) return 0f;
            for (int i = 0; i < contributions.Count; i++)
            {
                if (contributions[i] != null && contributions[i].lordId == lordId)
                    return contributions[i].points;
            }
            return 0f;
        }
    }

    [Serializable]
    public class PeaceTreatyDraft
    {
        public int warId;
        public int proposerKingdomId;
        public int targetKingdomId;
        public List<int> cededFiefIds = new List<int>();
        public float reparationsPct; // 0..0.25
        public int reparationsMonths;
        public bool forceTariffConcession;
        public List<int> liberatedVassalKingdomIds = new List<int>();
        public int truceMonths = 24;
    }

    [Serializable]
    public class TruceState
    {
        public int kingdomA;
        public int kingdomB;
        public int expiresOnDay;

        public bool Matches(int a, int b)
        {
            return (kingdomA == a && kingdomB == b) || (kingdomA == b && kingdomB == a);
        }
    }

    [Serializable]
    public class ReparationState
    {
        public int payerKingdomId;
        public int receiverKingdomId;
        public float pct;
        public int expiresOnDay;
    }

    [Serializable]
    public class KingdomTradeDeal
    {
        public int kingdomA;
        public int kingdomB;
        public bool isTradePact;
        public bool isEmbargo;
        public float tariffRate;
        public int expiresOnDay = -1; // -1 indefinite

        public bool Matches(int a, int b)
        {
            return (kingdomA == a && kingdomB == b) || (kingdomA == b && kingdomB == a);
        }
    }

    [Serializable]
    public class LordTradeCharter
    {
        public int charterId;
        public int lordId;
        public int sourceFiefId;
        public int targetMarketId;
        public int targetKingdomId;
        public int goodId;
        public float monthlyProfitEstimate;
        public StrategicGoodCategory strategicCategory;
        public bool isActive = true;
    }

    [Serializable]
    public class MotionVoteEntry
    {
        public int lordId;
        public int optionIndex;
        public float weight;
        public float goldBid;
        public float influenceSpent;
    }

    [Serializable]
    public class PoliticalMotion
    {
        public int motionId;
        public int kingdomId;
        public MotionType motionType;
        public int proposerLordId = -1;
        public int targetFiefId = -1;
        public int targetKingdomId = -1;
        public PoliticalSystemType targetSystem;
        public float newTaxRate;
        public PeaceTreatyDraft peaceDraft = new PeaceTreatyDraft();
        public List<int> nomineeLordIds = new List<int>();
        public List<MotionVoteEntry> votes = new List<MotionVoteEntry>();
        public int daysRemaining;
        public bool resolved;
        public string summary;
        public string resolutionText;

        public bool HasLordVoted(int lordId) => GetLordVote(lordId) != null;

        public MotionVoteEntry GetLordVote(int lordId)
        {
            if (votes == null) return null;
            for (int i = 0; i < votes.Count; i++)
            {
                if (votes[i] != null && votes[i].lordId == lordId)
                    return votes[i];
            }
            return null;
        }
    }

    [Serializable]
    public class ClanChallengeEvent
    {
        public int challengeId;
        public int challengerLordId = -1;
        public int targetLordId = -1;
        public int disputedFiefId = -1;
        public float bloodTributeCost;
        public bool resolved;
        public string summary;
    }

    [Serializable]
    public class PendingEncounter
    {
        public int encounterId;
        public EncounterKind kind;
        public int fiefId = -1;
        public int attackerLordId = -1;
        public int defenderLordId = -1; // -1 for garrison-only
        public bool isPlayerAttacker;
        public bool resolved;
        public float battleWorldX;
        public float battleWorldY;
        public bool hasBattleWorldPos;
    }

    [Serializable]
    public class CampaignLogEntry
    {
        public int day;
        public string dateString;
        public string category;
        public string text;
        public int focusFiefId = -1;
    }

    /// <summary>
    /// Root dynamic state for a running campaign.
    /// 100% Unity JsonUtility-compatible flat serializable classes (no Dictionary fields).
    /// </summary>
    [Serializable]
    public class CampaignState
    {
        public const int MaxChronicleEntries = 250;

        public string saveName = "New Campaign";
        public int seed = 1337;
        public int year = 576;
        public int month = 3;
        public int day = 1;
        public int totalDays;
        public int playerLordId = -1;
        public int nextEntityId = 1000;

        public List<KingdomState> kingdoms = new List<KingdomState>();
        public List<FiefState> fiefs = new List<FiefState>();
        public List<LordState> lords = new List<LordState>();
        public List<WarState> wars = new List<WarState>();
        public List<TruceState> truces = new List<TruceState>();
        public List<ReparationState> reparations = new List<ReparationState>();
        public List<KingdomTradeDeal> tradeDeals = new List<KingdomTradeDeal>();
        public List<LordTradeCharter> tradeCharters = new List<LordTradeCharter>();
        public List<PoliticalMotion> motions = new List<PoliticalMotion>();
        public List<ClanChallengeEvent> clanChallenges = new List<ClanChallengeEvent>();

        public bool hasActiveEncounter;
        public PendingEncounter activeEncounter = new PendingEncounter();

        public List<CampaignLogEntry> chronicle = new List<CampaignLogEntry>();

        [NonSerialized] private Dictionary<int, KingdomState> _kingdomCache;
        [NonSerialized] private Dictionary<int, FiefState> _fiefCache;
        [NonSerialized] private Dictionary<int, LordState> _lordCache;
        [NonSerialized] private int _cachedKingdomCount = -1;
        [NonSerialized] private int _cachedFiefCount = -1;
        [NonSerialized] private int _cachedLordCount = -1;

        public void RebuildLookupCaches()
        {
            _kingdomCache = new Dictionary<int, KingdomState>(kingdoms != null ? kingdoms.Count : 8);
            if (kingdoms != null)
            {
                for (int i = 0; i < kingdoms.Count; i++)
                {
                    if (kingdoms[i] != null) _kingdomCache[kingdoms[i].id] = kingdoms[i];
                }
                _cachedKingdomCount = kingdoms.Count;
            }
            else _cachedKingdomCount = 0;

            _fiefCache = new Dictionary<int, FiefState>(fiefs != null ? fiefs.Count : 400);
            if (fiefs != null)
            {
                for (int i = 0; i < fiefs.Count; i++)
                {
                    if (fiefs[i] != null) _fiefCache[fiefs[i].fiefId] = fiefs[i];
                }
                _cachedFiefCount = fiefs.Count;
            }
            else _cachedFiefCount = 0;

            _lordCache = new Dictionary<int, LordState>(lords != null ? lords.Count : 100);
            if (lords != null)
            {
                for (int i = 0; i < lords.Count; i++)
                {
                    if (lords[i] != null) _lordCache[lords[i].id] = lords[i];
                }
                _cachedLordCount = lords.Count;
            }
            else _cachedLordCount = 0;
        }

        public void InvalidateLookupCaches()
        {
            _kingdomCache = null;
            _fiefCache = null;
            _lordCache = null;
            _cachedKingdomCount = -1;
            _cachedFiefCount = -1;
            _cachedLordCount = -1;
        }

        public KingdomState GetKingdom(int id)
        {
            if (kingdoms == null) return null;
            if (_kingdomCache == null || _cachedKingdomCount != kingdoms.Count)
            {
                _kingdomCache = new Dictionary<int, KingdomState>(kingdoms.Count);
                for (int i = 0; i < kingdoms.Count; i++)
                {
                    if (kingdoms[i] != null) _kingdomCache[kingdoms[i].id] = kingdoms[i];
                }
                _cachedKingdomCount = kingdoms.Count;
            }
            return _kingdomCache.TryGetValue(id, out KingdomState k) ? k : null;
        }

        public FiefState GetFief(int fiefId)
        {
            if (fiefs == null) return null;
            if (_fiefCache == null || _cachedFiefCount != fiefs.Count)
            {
                _fiefCache = new Dictionary<int, FiefState>(fiefs.Count);
                for (int i = 0; i < fiefs.Count; i++)
                {
                    if (fiefs[i] != null) _fiefCache[fiefs[i].fiefId] = fiefs[i];
                }
                _cachedFiefCount = fiefs.Count;
            }
            return _fiefCache.TryGetValue(fiefId, out FiefState f) ? f : null;
        }

        public LordState GetLord(int lordId)
        {
            if (lords == null) return null;
            if (_lordCache == null || _cachedLordCount != lords.Count)
            {
                _lordCache = new Dictionary<int, LordState>(lords.Count);
                for (int i = 0; i < lords.Count; i++)
                {
                    if (lords[i] != null) _lordCache[lords[i].id] = lords[i];
                }
                _cachedLordCount = lords.Count;
            }
            return _lordCache.TryGetValue(lordId, out LordState l) ? l : null;
        }

        public LordState GetPlayerLord()
        {
            LordState p = GetLord(playerLordId);
            if (p != null) return p;
            if (lords == null) return null;
            for (int i = 0; i < lords.Count; i++)
            {
                if (lords[i] != null && lords[i].isPlayer)
                {
                    playerLordId = lords[i].id;
                    return lords[i];
                }
            }
            return null;
        }

        public List<FiefState> GetFiefsOwnedByLord(int lordId)
        {
            var result = new List<FiefState>();
            if (fiefs == null) return result;
            for (int i = 0; i < fiefs.Count; i++)
            {
                if (fiefs[i] != null && fiefs[i].ownerLordId == lordId)
                    result.Add(fiefs[i]);
            }
            return result;
        }

        public List<FiefState> GetFiefsOwnedByKingdom(int kingdomId)
        {
            var result = new List<FiefState>();
            if (fiefs == null) return result;
            for (int i = 0; i < fiefs.Count; i++)
            {
                if (fiefs[i] != null && fiefs[i].ownerKingdomId == kingdomId)
                    result.Add(fiefs[i]);
            }
            return result;
        }

        public List<LordState> GetLordsInKingdom(int kingdomId)
        {
            var result = new List<LordState>();
            if (lords == null) return result;
            for (int i = 0; i < lords.Count; i++)
            {
                if (lords[i] != null && lords[i].kingdomId == kingdomId)
                    result.Add(lords[i]);
            }
            return result;
        }

        public List<WarState> GetActiveWarsForKingdom(int kingdomId)
        {
            var result = new List<WarState>();
            if (wars == null) return result;
            for (int i = 0; i < wars.Count; i++)
            {
                if (wars[i] != null && wars[i].isActive && wars[i].InvolvesKingdom(kingdomId))
                    result.Add(wars[i]);
            }
            return result;
        }

        public bool AreKingdomsAtWar(int kingdomA, int kingdomB)
        {
            if (kingdomA == kingdomB) return false;
            if (wars != null)
            {
                for (int i = 0; i < wars.Count; i++)
                {
                    if (wars[i] != null && wars[i].isActive && wars[i].AreOpponents(kingdomA, kingdomB))
                        return true;
                }
            }
            KingdomState ka = GetKingdom(kingdomA);
            return ka != null && ka.IsAtWarWith(kingdomB);
        }

        public bool HasActiveTruce(int kingdomA, int kingdomB)
        {
            if (truces == null) return false;
            for (int i = 0; i < truces.Count; i++)
            {
                if (truces[i] != null && truces[i].expiresOnDay > totalDays && truces[i].Matches(kingdomA, kingdomB))
                    return true;
            }
            return false;
        }

        public KingdomTradeDeal GetTradeDeal(int kingdomA, int kingdomB)
        {
            if (tradeDeals == null) return null;
            for (int i = 0; i < tradeDeals.Count; i++)
            {
                if (tradeDeals[i] != null && tradeDeals[i].Matches(kingdomA, kingdomB))
                    return tradeDeals[i];
            }
            return null;
        }

        public int AllocateId()
        {
            if (nextEntityId < 1000) nextEntityId = 1000;
            return nextEntityId++;
        }

        public Calendar GetCalendar()
        {
            return new Calendar
            {
                year = year,
                month = month,
                day = day,
                totalDays = totalDays
            };
        }

        public string GetDateString() => GetCalendar().GetDateString();

        public string GetSeasonName() => GetCalendar().GetSeasonName();

        public void AdvanceCalendarDay()
        {
            Calendar cal = GetCalendar();
            cal.AdvanceDay();
            year = cal.year;
            month = cal.month;
            day = cal.day;
            totalDays = cal.totalDays;
        }

        public void AddLog(string category, string text, int focusFiefId = -1)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (chronicle == null) chronicle = new List<CampaignLogEntry>();

            chronicle.Add(new CampaignLogEntry
            {
                day = totalDays,
                dateString = GetDateString(),
                category = string.IsNullOrEmpty(category) ? "Realm" : category,
                text = text,
                focusFiefId = focusFiefId
            });

            if (chronicle.Count > MaxChronicleEntries)
            {
                chronicle.RemoveRange(0, chronicle.Count - MaxChronicleEntries);
            }
        }
    }
}
