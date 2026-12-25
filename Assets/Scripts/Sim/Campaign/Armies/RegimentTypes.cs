using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public enum VeterancyRank
    {
        Recruit = 0,
        Regular = 1,
        Seasoned = 2,
        Veteran = 3,
        Guard = 4
    }

    public enum RegimentTrait
    {
        None = 0,
        SiegeBreakers = 1,
        RiverRats = 2,
        HighlandStalwarts = 3,
        Steadfast = 4,
        ShockTroopers = 5,
        FlankGuard = 6
    }

    [Serializable]
    public class BattleHonorEntry
    {
        public string battleTitle;
        public string fiefName;
        public int year;
        public EncounterKind kind;
        public RegimentTrait traitUnlocked;

        public string DisplayLabel =>
            year > 0 ? $"{battleTitle}, {year}" : battleTitle;
    }

    [Serializable]
    public class RegimentRecord
    {
        public int regimentId;
        public string generatedName;
        public string customName;
        public UnitType unitType;
        public int originFiefId = -1;
        public string originFiefName;
        public int originKingdomId = -1;
        public int foundingYear;
        public int ownerLordId = -1;
        public int ownerKingdomId = -1;

        public float xp;
        public VeterancyRank rank;
        public VeterancyRank peakRank;
        public int battlesFought;
        public int totalKills;
        public float totalDamageDealt;

        public List<BattleHonorEntry> honors = new List<BattleHonorEntry>();
        public List<RegimentTrait> traits = new List<RegimentTrait>();

        public bool isDestroyed;
        public bool isMerged;

        public string DisplayName =>
            !string.IsNullOrWhiteSpace(customName) ? customName.Trim() : (generatedName ?? "Unnamed Regiment");

        public bool HasTrait(RegimentTrait trait)
        {
            return trait != RegimentTrait.None && traits != null && traits.Contains(trait);
        }
    }

    [Serializable]
    public class FallenRegimentRecord
    {
        public int regimentId;
        public string name;
        public UnitType unitType;
        public int ownerLordId = -1;
        public int ownerKingdomId = -1;
        public string originFiefName;
        public int foundingYear;
        public VeterancyRank peakRank;
        public int battlesFought;
        public int totalKills;
        public List<BattleHonorEntry> honors = new List<BattleHonorEntry>();
        public List<RegimentTrait> traits = new List<RegimentTrait>();
        public string fellAtBattle;
        public int fellYear;
    }

    [Serializable]
    public class RegimentSquadBinding
    {
        public int lordId;
        public int squadIndex;
        public int regimentId;
    }

    [Serializable]
    public class RegimentKingdomCounter
    {
        public int kingdomId;
        public UnitType unitType;
        public int count;
    }

    [Serializable]
    public class RegimentArchive
    {
        public int nextRegimentId = 1;
        public List<RegimentKingdomCounter> counters = new List<RegimentKingdomCounter>();
        public List<RegimentRecord> regiments = new List<RegimentRecord>();
        public List<FallenRegimentRecord> fallenRegiments = new List<FallenRegimentRecord>();
        public List<RegimentSquadBinding> activeBindings = new List<RegimentSquadBinding>();

        [NonSerialized]
        private Dictionary<int, RegimentRecord> _recordById;

        public void RebuildCache()
        {
            if (counters == null) counters = new List<RegimentKingdomCounter>();
            if (regiments == null) regiments = new List<RegimentRecord>();
            if (fallenRegiments == null) fallenRegiments = new List<FallenRegimentRecord>();
            if (activeBindings == null) activeBindings = new List<RegimentSquadBinding>();

            _recordById = new Dictionary<int, RegimentRecord>(regiments.Count);
            for (int i = 0; i < regiments.Count; i++)
            {
                RegimentRecord r = regiments[i];
                if (r == null) continue;
                if (r.honors == null) r.honors = new List<BattleHonorEntry>();
                if (r.traits == null) r.traits = new List<RegimentTrait>();
                if (r.regimentId > 0)
                {
                    _recordById[r.regimentId] = r;
                    if (r.regimentId >= nextRegimentId)
                        nextRegimentId = r.regimentId + 1;
                }
            }

            for (int i = 0; i < fallenRegiments.Count; i++)
            {
                FallenRegimentRecord f = fallenRegiments[i];
                if (f == null) continue;
                if (f.honors == null) f.honors = new List<BattleHonorEntry>();
                if (f.traits == null) f.traits = new List<RegimentTrait>();
            }
        }

        public RegimentRecord GetRecord(int regimentId)
        {
            if (regimentId <= 0) return null;
            if (_recordById == null) RebuildCache();
            return _recordById.TryGetValue(regimentId, out RegimentRecord rec) ? rec : null;
        }

        public void AddRecord(RegimentRecord rec)
        {
            if (rec == null || rec.regimentId <= 0) return;
            if (regiments == null) regiments = new List<RegimentRecord>();
            if (_recordById == null) RebuildCache();
            if (!_recordById.ContainsKey(rec.regimentId))
            {
                regiments.Add(rec);
            }
            _recordById[rec.regimentId] = rec;
        }

        public int NextOrdinal(int kingdomId, UnitType unitType)
        {
            if (counters == null) counters = new List<RegimentKingdomCounter>();
            for (int i = 0; i < counters.Count; i++)
            {
                RegimentKingdomCounter c = counters[i];
                if (c != null && c.kingdomId == kingdomId && c.unitType == unitType)
                {
                    c.count++;
                    return c.count;
                }
            }
            counters.Add(new RegimentKingdomCounter
            {
                kingdomId = kingdomId,
                unitType = unitType,
                count = 1
            });
            return 1;
        }
    }

    [Serializable]
    public struct RegimentModifiers
    {
        public float maxOrgBonusPct;
        public float orgRecoveryBonusPct;
        public float attackBonusPct;
        public float defenseBonusPct;
        public float chargeBonusPct;
        public float flankDefensePct;
        public float siegeAttackBonusPct;
        public float riverPenaltyReductionPct;
        public float highlandBonusPct;

        public bool HasAny =>
            maxOrgBonusPct > 0.0001f ||
            orgRecoveryBonusPct > 0.0001f ||
            attackBonusPct > 0.0001f ||
            defenseBonusPct > 0.0001f ||
            chargeBonusPct > 0.0001f ||
            flankDefensePct > 0.0001f ||
            siegeAttackBonusPct > 0.0001f ||
            riverPenaltyReductionPct > 0.0001f ||
            highlandBonusPct > 0.0001f;
    }

    [Serializable]
    public class SquadRegimentSnapshot
    {
        public int regimentId;
        public string regimentName;
        public VeterancyRank rank;
        public List<RegimentTrait> traits = new List<RegimentTrait>();
        public RegimentModifiers modifiers;

        public bool IsValid => regimentId > 0;
    }

    [Serializable]
    public class SquadBattlePerformance
    {
        public int regimentId;
        public int kills;
        public float damageDealt;
    }

    [Serializable]
    public class RegimentPromotionEntry
    {
        public int regimentId;
        public string regimentName;
        public VeterancyRank oldRank;
        public VeterancyRank newRank;
        public float xpGained;
        public float totalXp;
    }

    [Serializable]
    public class RegimentHonorCallout
    {
        public int regimentId;
        public string regimentName;
        public string honorLabel;
        public RegimentTrait traitUnlocked;
    }

    [Serializable]
    public class RegimentReinforcePreview
    {
        public int regimentId;
        public string regimentName;
        public float currentHpRatio;
        public float targetHpRatio;
        public float currentXp;
        public float projectedXp;
        public VeterancyRank currentRank;
        public VeterancyRank projectedRank;
        public bool willDemote => projectedRank < currentRank;
    }

    [Serializable]
    public class RegimentBattleSummary
    {
        public List<RegimentPromotionEntry> promotions = new List<RegimentPromotionEntry>();
        public List<RegimentHonorCallout> honors = new List<RegimentHonorCallout>();
        public List<FallenRegimentRecord> fallen = new List<FallenRegimentRecord>();
        public List<string> destroyedEnemyEliteNames = new List<string>();
        public float enemyGuardRenownBonus;
    }
}
