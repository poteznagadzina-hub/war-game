using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace WarGame.Campaign
{
    /// <summary>
    /// Headless-safe engine managing persistent veteran regiments, naming, XP &amp; 5-rank progression,
    /// reinforcement XP dilution, &gt;=10% cadre survival vs. Fallen Regiments Memorial, campaign merge,
    /// Battle Honors &amp; Traits (max 3), AI lord veterancy, and enemy Veteran/Guard wipeout Renown.
    /// Uses ConditionalWeakTable bindings so CampaignState.cs remains untouched.
    /// </summary>
    public static partial class RegimentEngine
    {
        public const float CadreSurvivalThreshold = 0.10f;
        public const int MaxTraitsPerRegiment = 3;
        public const float EnemyVeteranKillRenown = 5.0f;
        public const float EnemyGuardKillRenown = 12.0f;

        public const float RegularXpThreshold = 100f;
        public const float SeasonedXpThreshold = 260f;
        public const float VeteranXpThreshold = 500f;
        public const float GuardXpThreshold = 850f;

        private static readonly ConditionalWeakTable<CampaignState, RegimentArchive> StateArchives =
            new ConditionalWeakTable<CampaignState, RegimentArchive>();

        private static readonly ConditionalWeakTable<CampaignSquadEntry, RegimentRecord> SquadRecords =
            new ConditionalWeakTable<CampaignSquadEntry, RegimentRecord>();

        // ----------------------------------------------------------------
        // Archive & Binding Management
        // ----------------------------------------------------------------

        public static RegimentArchive GetOrCreateArchive(CampaignState state)
        {
            if (state == null) return new RegimentArchive();
            RegimentArchive archive = StateArchives.GetValue(state, _ => new RegimentArchive());
            archive.RebuildCache();
            return archive;
        }

        public static bool TryGetArchive(CampaignState state, out RegimentArchive archive)
        {
            archive = null;
            if (state == null) return false;
            if (!StateArchives.TryGetValue(state, out archive) || archive == null)
                return false;
            archive.RebuildCache();
            return true;
        }

        public static void AttachArchive(CampaignState state, RegimentArchive archive)
        {
            if (state == null) return;
            RegimentArchive resolved = archive ?? new RegimentArchive();
            resolved.RebuildCache();
            StateArchives.Remove(state);
            StateArchives.Add(state, resolved);
            RebindActiveSquadsFromArchive(state, resolved);
        }

        public static void SnapshotBindingsForSave(CampaignState state)
        {
            if (state == null) return;
            RegimentArchive archive = GetOrCreateArchive(state);
            archive.activeBindings.Clear();

            if (state.lords == null) return;
            for (int l = 0; l < state.lords.Count; l++)
            {
                LordState lord = state.lords[l];
                if (lord == null || lord.army == null || lord.army.squads == null) continue;
                for (int s = 0; s < lord.army.squads.Count; s++)
                {
                    CampaignSquadEntry entry = lord.army.squads[s];
                    if (entry == null) continue;
                    if (SquadRecords.TryGetValue(entry, out RegimentRecord rec) && rec != null && rec.regimentId > 0)
                    {
                        archive.activeBindings.Add(new RegimentSquadBinding
                        {
                            lordId = lord.id,
                            squadIndex = s,
                            regimentId = rec.regimentId
                        });
                    }
                }
            }
        }

        public static void RebindActiveSquadsFromArchive(CampaignState state, RegimentArchive archive)
        {
            if (state == null || archive == null || archive.activeBindings == null) return;
            archive.RebuildCache();

            for (int i = 0; i < archive.activeBindings.Count; i++)
            {
                RegimentSquadBinding b = archive.activeBindings[i];
                if (b == null || b.regimentId <= 0) continue;
                LordState lord = state.GetLord(b.lordId);
                if (lord == null || lord.army == null || lord.army.squads == null) continue;
                if (b.squadIndex < 0 || b.squadIndex >= lord.army.squads.Count) continue;
                CampaignSquadEntry entry = lord.army.squads[b.squadIndex];
                if (entry == null) continue;
                RegimentRecord rec = archive.GetRecord(b.regimentId);
                if (rec == null) continue;
                BindEntry(entry, rec);
            }
        }

        public static void BindEntry(CampaignSquadEntry entry, RegimentRecord rec)
        {
            if (entry == null || rec == null) return;
            SquadRecords.Remove(entry);
            SquadRecords.Add(entry, rec);
        }

        public static RegimentRecord GetRegiment(CampaignSquadEntry entry)
        {
            if (entry == null) return null;
            return SquadRecords.TryGetValue(entry, out RegimentRecord rec) ? rec : null;
        }

        public static RegimentRecord GetRegimentById(CampaignState state, int regimentId)
        {
            if (!TryGetArchive(state, out RegimentArchive archive)) return null;
            return archive.GetRecord(regimentId);
        }

        public static List<FallenRegimentRecord> GetFallenRegiments(CampaignState state, int ownerLordId = -1)
        {
            var result = new List<FallenRegimentRecord>();
            if (!TryGetArchive(state, out RegimentArchive archive) || archive.fallenRegiments == null)
                return result;

            for (int i = archive.fallenRegiments.Count - 1; i >= 0; i--)
            {
                FallenRegimentRecord f = archive.fallenRegiments[i];
                if (f == null) continue;
                if (ownerLordId < 0 || f.ownerLordId == ownerLordId)
                    result.Add(f);
            }
            return result;
        }

        // ----------------------------------------------------------------
        // Creation, Naming & Renaming
        // ----------------------------------------------------------------

        public static void EnsureAllRegiments(CampaignState state, CongiaWorldBlueprint world)
        {
            if (state == null || state.lords == null) return;
            for (int i = 0; i < state.lords.Count; i++)
            {
                LordState lord = state.lords[i];
                if (lord == null || lord.army == null || lord.army.squads == null) continue;
                for (int s = 0; s < lord.army.squads.Count; s++)
                {
                    CampaignSquadEntry entry = lord.army.squads[s];
                    if (entry == null || entry.loadout == null) continue;
                    EnsureRegiment(state, world, lord, entry);
                }
            }
        }

        public static RegimentRecord EnsureRegiment(
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState lord,
            CampaignSquadEntry entry)
        {
            if (state == null || entry == null || entry.loadout == null) return null;
            RegimentRecord existing = GetRegiment(entry);
            if (existing != null)
            {
                if (lord != null)
                {
                    existing.ownerLordId = lord.id;
                    existing.ownerKingdomId = lord.kingdomId;
                }
                GetOrCreateArchive(state).AddRecord(existing);
                return existing;
            }

            int originFiefId = entry.originFiefId > 0
                ? entry.originFiefId
                : (lord?.army != null ? lord.army.currentFiefId : -1);
            int originKingdomId = entry.originKingdomId > 0
                ? entry.originKingdomId
                : (lord != null ? lord.kingdomId : -1);

            return AssignNewRegiment(state, world, lord, entry, originFiefId, originKingdomId);
        }

        public static RegimentRecord AssignNewRegiment(
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState lord,
            CampaignSquadEntry entry,
            int originFiefId,
            int originKingdomId)
        {
            if (state == null || entry == null || entry.loadout == null) return null;

            RegimentArchive archive = GetOrCreateArchive(state);
            int id = archive.nextRegimentId++;
            if (id < 1) id = 1;

            int resolvedKingdomId = originKingdomId > 0
                ? originKingdomId
                : (lord != null ? lord.kingdomId : -1);
            int resolvedFiefId = originFiefId > 0
                ? originFiefId
                : (lord?.army != null ? lord.army.currentFiefId : -1);

            CongiaFiefDef fDef = (world != null && resolvedFiefId > 0) ? world.GetFief(resolvedFiefId) : null;
            string fiefName = fDef != null && !string.IsNullOrWhiteSpace(fDef.DisplayName)
                ? fDef.DisplayName.Trim()
                : (resolvedFiefId > 0 ? $"Fief {resolvedFiefId}" : "the Realm");

            int ordinal = archive.NextOrdinal(resolvedKingdomId, entry.loadout.unitType);
            string genName = GenerateRegimentName(ordinal, resolvedKingdomId, fiefName, entry.loadout);

            var rec = new RegimentRecord
            {
                regimentId = id,
                generatedName = genName,
                customName = string.Empty,
                unitType = entry.loadout.unitType,
                originFiefId = resolvedFiefId,
                originFiefName = fiefName,
                originKingdomId = resolvedKingdomId,
                foundingYear = state.year,
                ownerLordId = lord != null ? lord.id : -1,
                ownerKingdomId = lord != null ? lord.kingdomId : resolvedKingdomId,
                xp = 0f,
                rank = VeterancyRank.Recruit,
                peakRank = VeterancyRank.Recruit,
                battlesFought = 0,
                totalKills = 0,
                totalDamageDealt = 0f,
                honors = new List<BattleHonorEntry>(),
                traits = new List<RegimentTrait>(),
                isDestroyed = false,
                isMerged = false
            };

            archive.AddRecord(rec);
            BindEntry(entry, rec);
            return rec;
        }

        public static string GenerateRegimentName(int ordinal, int kingdomId, string fiefName, SquadLoadout loadout)
        {
            string ord = FormatOrdinal(Math.Max(1, ordinal));
            UnitType unitType = loadout != null ? loadout.unitType : UnitType.Infantry;
            WeaponType weapon = loadout != null ? loadout.weapon : WeaponType.ArmingSword;
            NationSpecialtyDef spec = NationSpecialtyDatabase.GetSpecialty(kingdomId);

            string place = (spec != null && !string.IsNullOrWhiteSpace(spec.nationName))
                ? spec.nationName
                : (!string.IsNullOrWhiteSpace(fiefName) ? fiefName : "Frontier");

            string suffix;
            if (spec != null && spec.HasAnyForUnit(unitType))
            {
                if (unitType == UnitType.Cavalry)
                {
                    if (spec.kingdomId == 4)
                        suffix = weapon == WeaponType.Lance ? "Lancers" : spec.shortTag;
                    else
                        suffix = spec.shortTag;
                }
                else if (unitType == UnitType.Infantry && spec.kingdomId == 6)
                {
                    suffix = "Iron Vanguard";
                }
                else if (unitType == UnitType.Infantry && spec.kingdomId == 1)
                {
                    suffix = "Legion";
                }
                else if (unitType == UnitType.Archers && spec.kingdomId == 2)
                {
                    suffix = weapon == WeaponType.Crossbow ? "Arbalests" : "Crossbowmen";
                }
                else
                {
                    suffix = spec.shortTag;
                }
            }
            else
            {
                suffix = GetDefaultArchetypeSuffix(unitType, weapon);
            }

            return $"{ord} {place} {suffix}";
        }

        public static bool RenameRegiment(CampaignState state, int regimentId, string newName, out string reason)
        {
            reason = null;
            RegimentRecord rec = GetRegimentById(state, regimentId);
            if (rec == null)
            {
                reason = "Regiment not found.";
                return false;
            }
            string cleaned = (newName ?? string.Empty).Trim();
            if (cleaned.Length > 48) cleaned = cleaned.Substring(0, 48).Trim();
            rec.customName = cleaned;
            reason = string.IsNullOrEmpty(cleaned)
                ? $"Restored regiment name to {rec.generatedName}."
                : $"Renamed regiment to {rec.DisplayName}.";
            return true;
        }

        // ----------------------------------------------------------------
        // Veterancy Ranks, XP & Combat Modifiers
        // ----------------------------------------------------------------

        public static VeterancyRank ComputeRank(float xp)
        {
            if (xp >= GuardXpThreshold) return VeterancyRank.Guard;
            if (xp >= VeteranXpThreshold) return VeterancyRank.Veteran;
            if (xp >= SeasonedXpThreshold) return VeterancyRank.Seasoned;
            if (xp >= RegularXpThreshold) return VeterancyRank.Regular;
            return VeterancyRank.Recruit;
        }

        public static float GetRankThreshold(VeterancyRank rank)
        {
            switch (rank)
            {
                case VeterancyRank.Regular: return RegularXpThreshold;
                case VeterancyRank.Seasoned: return SeasonedXpThreshold;
                case VeterancyRank.Veteran: return VeteranXpThreshold;
                case VeterancyRank.Guard: return GuardXpThreshold;
                default: return 0f;
            }
        }

        public static float GetNextRankThreshold(VeterancyRank rank)
        {
            switch (rank)
            {
                case VeterancyRank.Recruit: return RegularXpThreshold;
                case VeterancyRank.Regular: return SeasonedXpThreshold;
                case VeterancyRank.Seasoned: return VeteranXpThreshold;
                case VeterancyRank.Veteran: return GuardXpThreshold;
                default: return GuardXpThreshold;
            }
        }

        public static float GetRankProgress01(float xp)
        {
            VeterancyRank r = ComputeRank(xp);
            if (r == VeterancyRank.Guard) return 1f;
            float floor = GetRankThreshold(r);
            float ceil = GetNextRankThreshold(r);
            float span = Math.Max(1f, ceil - floor);
            return Clamp01((xp - floor) / span);
        }

        public static void SetXpDirect(RegimentRecord rec, float xp)
        {
            if (rec == null) return;
            rec.xp = Math.Max(0f, xp);
            rec.rank = ComputeRank(rec.xp);
            if (rec.rank > rec.peakRank) rec.peakRank = rec.rank;
        }

        public static RegimentModifiers ComputeModifiers(RegimentRecord rec)
        {
            if (rec == null) return default;
            return ComputeModifiers(rec.rank, rec.traits);
        }

        public static RegimentModifiers ComputeModifiers(VeterancyRank rank, List<RegimentTrait> traits)
        {
            var m = new RegimentModifiers();
            switch (rank)
            {
                case VeterancyRank.Regular:
                    m.maxOrgBonusPct = 0.05f;
                    m.orgRecoveryBonusPct = 0.05f;
                    m.attackBonusPct = 0.04f;
                    m.defenseBonusPct = 0.03f;
                    break;
                case VeterancyRank.Seasoned:
                    m.maxOrgBonusPct = 0.10f;
                    m.orgRecoveryBonusPct = 0.12f;
                    m.attackBonusPct = 0.09f;
                    m.defenseBonusPct = 0.07f;
                    break;
                case VeterancyRank.Veteran:
                    m.maxOrgBonusPct = 0.16f;
                    m.orgRecoveryBonusPct = 0.20f;
                    m.attackBonusPct = 0.15f;
                    m.defenseBonusPct = 0.12f;
                    break;
                case VeterancyRank.Guard:
                    m.maxOrgBonusPct = 0.24f;
                    m.orgRecoveryBonusPct = 0.30f;
                    m.attackBonusPct = 0.22f;
                    m.defenseBonusPct = 0.18f;
                    break;
            }

            if (traits != null)
            {
                for (int i = 0; i < traits.Count; i++)
                {
                    switch (traits[i])
                    {
                        case RegimentTrait.SiegeBreakers:
                            m.siegeAttackBonusPct += 0.15f;
                            m.orgRecoveryBonusPct += 0.10f;
                            break;
                        case RegimentTrait.RiverRats:
                            m.riverPenaltyReductionPct += 0.50f;
                            m.defenseBonusPct += 0.08f;
                            break;
                        case RegimentTrait.HighlandStalwarts:
                            m.highlandBonusPct += 0.12f;
                            break;
                        case RegimentTrait.Steadfast:
                            m.maxOrgBonusPct += 0.15f;
                            m.orgRecoveryBonusPct += 0.20f;
                            break;
                        case RegimentTrait.ShockTroopers:
                            m.chargeBonusPct += 0.18f;
                            m.attackBonusPct += 0.08f;
                            break;
                        case RegimentTrait.FlankGuard:
                            m.flankDefensePct += 0.30f;
                            break;
                    }
                }
            }
            return m;
        }

        public static SquadRegimentSnapshot BuildBattleSnapshot(
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState lord,
            CampaignSquadEntry entry)
        {
            RegimentRecord rec = EnsureRegiment(state, world, lord, entry);
            if (rec == null) return new SquadRegimentSnapshot();

            var traitsCopy = rec.traits != null ? new List<RegimentTrait>(rec.traits) : new List<RegimentTrait>();
            return new SquadRegimentSnapshot
            {
                regimentId = rec.regimentId,
                regimentName = rec.DisplayName,
                rank = rec.rank,
                traits = traitsCopy,
                modifiers = ComputeModifiers(rec.rank, traitsCopy)
            };
        }

        public static string GetTraitDisplayName(RegimentTrait trait)
        {
            switch (trait)
            {
                case RegimentTrait.SiegeBreakers: return "Siege Breakers";
                case RegimentTrait.RiverRats: return "River Rats";
                case RegimentTrait.HighlandStalwarts: return "Highland Stalwarts";
                case RegimentTrait.Steadfast: return "Steadfast";
                case RegimentTrait.ShockTroopers: return "Shock Troopers";
                case RegimentTrait.FlankGuard: return "Flank Guard";
                default: return string.Empty;
            }
        }

        public static string GetTraitDescription(RegimentTrait trait)
        {
            switch (trait)
            {
                case RegimentTrait.SiegeBreakers: return "+15% Siege Atk, +10% Org Recov";
                case RegimentTrait.RiverRats: return "-50% Ford Penalty, +8% Def";
                case RegimentTrait.HighlandStalwarts: return "+12% Highland Atk/Def";
                case RegimentTrait.Steadfast: return "+15% Max Org, +20% Org Recov";
                case RegimentTrait.ShockTroopers: return "+18% Charge, +8% Atk";
                case RegimentTrait.FlankGuard: return "-30% Flank/Rear Dmg";
                default: return string.Empty;
            }
        }

        public static string GetRankColorHex(VeterancyRank rank)
        {
            switch (rank)
            {
                case VeterancyRank.Regular: return "#CD9B6A";
                case VeterancyRank.Seasoned: return "#D4DCE6";
                case VeterancyRank.Veteran: return "#E8C257";
                case VeterancyRank.Guard: return "#F06448";
                default: return "#9A9690";
            }
        }

        // ----------------------------------------------------------------
        // Reinforcement XP Dilution
        // ----------------------------------------------------------------

        public static float ComputeDilutedXp(float currentXp, float survivingRatio, float newRatio)
        {
            float cur = Math.Max(0f, currentXp);
            float oldR = Clamp01(survivingRatio);
            float newR = Clamp01(newRatio);
            if (newR <= oldR || newR <= 0.0001f) return cur;
            if (oldR <= 0.0001f) return 0f;
            return (oldR * cur) / newR;
        }

        public static RegimentReinforcePreview GetReinforcePreview(CampaignSquadEntry entry, float targetRatio = 1.0f)
        {
            RegimentRecord rec = GetRegiment(entry);
            float curHp = entry != null ? Clamp01(entry.hpRatio) : 1f;
            float tgtHp = Math.Max(curHp, Clamp01(targetRatio));
            float curXp = rec != null ? rec.xp : 0f;
            float projXp = ComputeDilutedXp(curXp, curHp, tgtHp);
            VeterancyRank curRank = rec != null ? rec.rank : VeterancyRank.Recruit;
            VeterancyRank projRank = ComputeRank(projXp);

            return new RegimentReinforcePreview
            {
                regimentId = rec != null ? rec.regimentId : 0,
                regimentName = rec != null ? rec.DisplayName : (entry?.loadout?.squadName ?? "Squad"),
                currentHpRatio = curHp,
                targetHpRatio = tgtHp,
                currentXp = curXp,
                projectedXp = projXp,
                currentRank = curRank,
                projectedRank = projRank
            };
        }

        public static void ApplyReinforcementDilution(CampaignSquadEntry entry, float oldHpRatio, float newHpRatio)
        {
            RegimentRecord rec = GetRegiment(entry);
            if (rec == null || newHpRatio <= oldHpRatio + 0.0001f) return;
            rec.xp = ComputeDilutedXp(rec.xp, oldHpRatio, newHpRatio);
            rec.rank = ComputeRank(rec.xp);
            // peakRank intentionally retained
        }

        // Merge, battle outcome processing, Fallen Memorial, and honors live in RegimentEngine.Combat.cs

        private static float GetHeadcountScale(UnitType unitType)
        {
            switch (unitType)
            {
                case UnitType.Infantry: return 100f;
                case UnitType.Archers: return 80f;
                case UnitType.Cavalry: return 60f;
                case UnitType.Commander: return 40f;
                default: return 80f;
            }
        }

        private static string GetDefaultArchetypeSuffix(UnitType unitType, WeaponType weapon)
        {
            switch (unitType)
            {
                case UnitType.Cavalry:
                    return weapon == WeaponType.Lance ? "Lancers" : (weapon == WeaponType.HorseBow ? "Outriders" : "Horsemen");
                case UnitType.Archers:
                    return weapon == WeaponType.Crossbow ? "Arbalests" : "Bowmen";
                case UnitType.Infantry:
                    if (weapon == WeaponType.Polearm) return "Pikemen";
                    if (weapon == WeaponType.Greataxe) return "Axemen";
                    return "Footmen";
                default:
                    return "Guard";
            }
        }

        private static string FormatOrdinal(int n)
        {
            int mod100 = n % 100;
            if (mod100 >= 11 && mod100 <= 13) return n + "th";
            switch (n % 10)
            {
                case 1: return n + "st";
                case 2: return n + "nd";
                case 3: return n + "rd";
                default: return n + "th";
            }
        }

        private static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
    }
}
