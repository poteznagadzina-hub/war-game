using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public static partial class HouseCouncilAndManorEngine
    {
        public static void EnsureManorsInitialized(CampaignState state, Random rng = null)
        {
            if (state?.dynasty == null || state.lords == null) return;
            if (state.dynasty.manors == null) state.dynasty.manors = new List<HouseManorState>();
            Random r = rng ?? new Random(state.seed ^ 0x51A4C7);

            for (int i = 0; i < state.lords.Count; i++)
            {
                LordState lord = state.lords[i];
                if (lord == null) continue;
                HouseManorState manor = state.dynasty.GetManor(lord.id);
                if (manor != null)
                {
                    if (manor.councilMemberCharIds == null) manor.councilMemberCharIds = new List<int>();
                    if (manor.notablePool == null) manor.notablePool = new List<LocalNotableCandidate>();
                    if (manor.seatFiefId <= 0) manor.seatFiefId = PickDefaultSeatFiefId(state, lord);
                    if (lord.isPlayer && manor.notablePool.Count == 0)
                    {
                        PopulateNotablePool(state, manor, r);
                        manor.lastNotableRefreshYear = state.year;
                    }
                    continue;
                }

                manor = CreateInitialManor(state, lord, r);
                state.dynasty.manors.Add(manor);
                state.dynasty.InvalidateCaches();

                if (lord.isPlayer)
                {
                    PopulateNotablePool(state, manor, r);
                    manor.lastNotableRefreshYear = state.year;
                }
                else
                {
                    AutoSeatAiFamily(state, lord.id, manor);
                }
            }

            state.dynasty.RebuildCaches();
        }

        public static HouseManorState GetOrCreateManor(CampaignState state, int houseLordId)
        {
            if (state?.dynasty == null || houseLordId <= 0) return null;
            HouseManorState manor = state.dynasty.GetManor(houseLordId);
            if (manor != null) return manor;

            LordState lord = state.GetLord(houseLordId);
            manor = CreateInitialManor(state, lord, new Random(state.seed ^ houseLordId * 7919));
            if (state.dynasty.manors == null) state.dynasty.manors = new List<HouseManorState>();
            state.dynasty.manors.Add(manor);
            state.dynasty.InvalidateCaches();
            return manor;
        }

        private static HouseManorState CreateInitialManor(CampaignState state, LordState lord, Random rng)
        {
            int lordId = lord != null ? lord.id : -1;
            var manor = new HouseManorState
            {
                houseLordId = lordId,
                seatFiefId = lord != null ? PickDefaultSeatFiefId(state, lord) : -1,
                councilRoomLevel = 1,
                libraryLevel = 0,
                banquetHallLevel = 0,
                lastNotableRefreshYear = -1,
                councilMemberCharIds = new List<int>(),
                notablePool = new List<LocalNotableCandidate>()
            };

            if (lord != null && !lord.isPlayer)
            {
                if (lord.isRuler || lord.rank >= NobleRank.Duke)
                {
                    manor.councilRoomLevel = 3 + rng.Next(0, 2); // 3-4
                    manor.libraryLevel = 2 + rng.Next(0, 2);     // 2-3
                    manor.banquetHallLevel = 2 + rng.Next(0, 2); // 2-3
                }
                else if (lord.rank >= NobleRank.Count)
                {
                    manor.councilRoomLevel = 2;
                    manor.libraryLevel = 1;
                    manor.banquetHallLevel = 1;
                }
                else
                {
                    manor.councilRoomLevel = 1;
                    manor.libraryLevel = rng.NextDouble() < 0.35 ? 1 : 0;
                    manor.banquetHallLevel = rng.NextDouble() < 0.45 ? 1 : 0;
                }
            }

            return manor;
        }

        public static int PickDefaultSeatFiefId(CampaignState state, LordState lord)
        {
            if (state == null || lord == null) return -1;
            List<FiefState> owned = state.GetFiefsOwnedByLord(lord.id);
            if (owned == null || owned.Count == 0) return -1;

            // Prefer kingdom capital if lord owns it
            KingdomState k = state.GetKingdom(lord.kingdomId);
            if (k != null && k.capitalFiefId > 0)
            {
                for (int i = 0; i < owned.Count; i++)
                {
                    if (owned[i].fiefId == k.capitalFiefId && !owned[i].IsOccupied)
                        return owned[i].fiefId;
                }
            }

            FiefState best = null;
            float bestScore = -1f;
            for (int i = 0; i < owned.Count; i++)
            {
                FiefState f = owned[i];
                float score = (int)f.tier * 1000f + f.population * 0.01f + f.development * 10f;
                if (f.IsOccupied) score -= 5000f;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = f;
                }
            }
            return best != null ? best.fiefId : owned[0].fiefId;
        }

        public static bool IsManorActive(CampaignState state, int houseLordId, out string statusReason)
        {
            statusReason = "Active";
            if (state?.dynasty == null || houseLordId <= 0)
            {
                statusReason = "No house";
                return false;
            }
            HouseManorState manor = state.dynasty.GetManor(houseLordId);
            if (manor == null || manor.seatFiefId <= 0)
            {
                statusReason = "No House Seat";
                return false;
            }
            FiefState seat = state.GetFief(manor.seatFiefId);
            if (seat == null)
            {
                statusReason = "House Seat lost";
                return false;
            }
            if (seat.ownerLordId != houseLordId)
            {
                statusReason = "House Seat lost — relocate to resume";
                return false;
            }
            if (seat.IsOccupied)
            {
                statusReason = "House Seat occupied — bonuses paused";
                return false;
            }
            return true;
        }

        public static bool IsManorActive(CampaignState state, int houseLordId)
        {
            return IsManorActive(state, houseLordId, out _);
        }

        public static int GetActiveLibraryLevel(CampaignState state, int houseLordId)
        {
            if (!IsManorActive(state, houseLordId)) return 0;
            HouseManorState manor = state.dynasty.GetManor(houseLordId);
            return manor != null ? manor.libraryLevel : 0;
        }

        public static int GetActiveBanquetHallLevel(CampaignState state, int houseLordId)
        {
            if (!IsManorActive(state, houseLordId)) return 0;
            HouseManorState manor = state.dynasty.GetManor(houseLordId);
            return manor != null ? manor.banquetHallLevel : 0;
        }

        public static int GetCouncilSeatCapacity(CampaignState state, int houseLordId)
        {
            HouseManorState manor = state?.dynasty?.GetManor(houseLordId);
            return manor != null ? ManorAndCouncilCatalog.GetCouncilSeatCapacity(manor.councilRoomLevel) : 1;
        }

        public static void PreviewManorUpgrade(
            CampaignState state,
            int houseLordId,
            ManorWingType wing,
            out float goldCost,
            out int buildDays,
            out int targetLevel,
            out bool canStart,
            out string reason)
        {
            goldCost = 0f;
            buildDays = 0;
            targetLevel = 0;
            canStart = false;
            reason = null;

            HouseManorState manor = state?.dynasty?.GetManor(houseLordId);
            LordState lord = state?.GetLord(houseLordId);
            if (manor == null || lord == null) { reason = "No House Manor."; return; }

            if (!IsManorActive(state, houseLordId, out string seatReason)) { reason = seatReason; return; }
            if (manor.hasActiveUpgrade) { reason = $"Already upgrading {ManorAndCouncilCatalog.GetWingName(manor.upgradingWing)} ({manor.upgradeDaysRemaining}d left)."; return; }

            int cur = manor.GetWingLevel(wing);
            if (cur >= ManorAndCouncilCatalog.MaxWingLevel) { reason = "Already at maximum level (10)."; return; }
            targetLevel = cur + 1;

            HouseCouncilBonuses bonuses = ComputeCouncilBonuses(state, houseLordId);
            float infMult = FiscalMonetaryEngine.GetMonetaryInflationMultiplier(state, lord.kingdomId);
            goldCost = (float)Math.Round(ManorAndCouncilCatalog.GetUpgradeGoldCost(wing, targetLevel) * bonuses.buildCostMult * infMult);
            buildDays = Math.Max(5, (int)Math.Round(ManorAndCouncilCatalog.GetUpgradeBuildDays(wing, targetLevel) / Math.Max(0.5f, bonuses.buildSpeedMult)));

            if (lord.gold < goldCost) { reason = $"Need {goldCost:0} uncia (have {lord.gold:0})."; return; }
            canStart = true;
        }

        public static bool StartManorUpgrade(CampaignState state, int houseLordId, ManorWingType wing, out string reason)
        {
            PreviewManorUpgrade(state, houseLordId, wing, out float goldCost, out int buildDays, out int targetLevel, out bool canStart, out reason);
            if (!canStart) return false;

            LordState lord = state.GetLord(houseLordId);
            HouseManorState manor = state.dynasty.GetManor(houseLordId);
            lord.gold -= goldCost;
            manor.hasActiveUpgrade = true;
            manor.upgradingWing = wing;
            manor.upgradeTargetLevel = targetLevel;
            manor.upgradeDaysRemaining = buildDays;
            manor.upgradeTotalDays = buildDays;
            return true;
        }

        public static bool RelocateHouseSeat(CampaignState state, int houseLordId, int newFiefId, out string reason)
        {
            reason = null;
            HouseManorState manor = GetOrCreateManor(state, houseLordId);
            LordState lord = state.GetLord(houseLordId);
            FiefState fief = state.GetFief(newFiefId);
            if (manor == null || lord == null || fief == null) { reason = "Invalid house or fief."; return false; }
            if (manor.seatFiefId == newFiefId) { reason = "Already your House Seat."; return false; }
            if (fief.ownerLordId != houseLordId) { reason = "You must directly own this fief."; return false; }
            if (fief.IsOccupied) { reason = "Cannot relocate to an occupied fief."; return false; }
            if (fief.siege != null && fief.siege.active) { reason = "Cannot relocate to a besieged fief."; return false; }
            if (lord.gold < ManorAndCouncilCatalog.RelocateGoldCost) { reason = $"Need {ManorAndCouncilCatalog.RelocateGoldCost:0} uncia."; return false; }
            if (lord.influence < ManorAndCouncilCatalog.RelocateInfluenceCost) { reason = $"Need {ManorAndCouncilCatalog.RelocateInfluenceCost:0} Influence."; return false; }

            lord.gold -= ManorAndCouncilCatalog.RelocateGoldCost;
            lord.influence -= ManorAndCouncilCatalog.RelocateInfluenceCost;
            manor.seatFiefId = newFiefId;
            return true;
        }

        public static bool ApplyManorSackDamage(CampaignState state, int fiefId, Random rng = null)
        {
            if (state?.dynasty?.manors == null || fiefId <= 0) return false;
            bool damagedAny = false;
            Random r = rng ?? new Random(state.seed ^ fiefId * 3571 ^ state.totalDays);

            for (int i = 0; i < state.dynasty.manors.Count; i++)
            {
                HouseManorState manor = state.dynasty.manors[i];
                if (manor == null || manor.seatFiefId != fiefId) continue;

                var candidates = new List<ManorWingType>(3);
                if (manor.councilRoomLevel > 1) candidates.Add(ManorWingType.CouncilRoom);
                if (manor.libraryLevel > 0) candidates.Add(ManorWingType.Library);
                if (manor.banquetHallLevel > 0) candidates.Add(ManorWingType.BanquetHall);
                if (candidates.Count == 0) continue;

                ManorWingType wing = candidates[r.Next(candidates.Count)];
                manor.SetWingLevel(wing, manor.GetWingLevel(wing) - 1);
                if (wing == ManorWingType.CouncilRoom)
                    ValidateAndPruneCouncil(state, manor.houseLordId);

                LordState owner = state.GetLord(manor.houseLordId);
                string ownerName = owner != null ? owner.houseName : $"House #{manor.houseLordId}";
                state.dynasty.AddDrama(state, "Manor", 2,
                    $"House {ownerName}'s {ManorAndCouncilCatalog.GetWingName(wing)} was damaged in the sack!",
                    $"Plundering reduced the {ManorAndCouncilCatalog.GetWingName(wing)} to Lv {manor.GetWingLevel(wing)}.",
                    houseLordId: manor.houseLordId);
                damagedAny = true;
            }
            return damagedAny;
        }

        public static void TransferHouseLordId(CampaignState state, int oldLordId, int newLordId)
        {
            if (state?.dynasty == null || oldLordId <= 0 || newLordId <= 0 || oldLordId == newLordId) return;
            if (state.dynasty.manors != null)
            {
                for (int i = 0; i < state.dynasty.manors.Count; i++)
                {
                    if (state.dynasty.manors[i] != null && state.dynasty.manors[i].houseLordId == oldLordId)
                        state.dynasty.manors[i].houseLordId = newLordId;
                }
            }
            if (state.dynasty.characters != null)
            {
                for (int i = 0; i < state.dynasty.characters.Count; i++)
                {
                    DynastyCharacter c = state.dynasty.characters[i];
                    if (c == null) continue;
                    if (c.councilHouseLordId == oldLordId) c.councilHouseLordId = newLordId;
                    if (c.isLocalNotable && c.originHouseLordId == oldLordId) c.originHouseLordId = newLordId;
                }
            }
            state.dynasty.InvalidateCaches();
        }

        public static void DailyTick(CampaignState state, Random rng)
        {
            if (state?.dynasty?.manors == null) return;
            bool isMonthStart = state.day == 1 && state.totalDays > 0;
            bool isYearStart = state.month == 1 && state.day == 1;

            for (int i = 0; i < state.dynasty.manors.Count; i++)
            {
                HouseManorState manor = state.dynasty.manors[i];
                if (manor == null) continue;

                // Daily upgrade countdown (only advances while House Seat is active)
                if (manor.hasActiveUpgrade && IsManorActive(state, manor.houseLordId))
                {
                    manor.upgradeDaysRemaining--;
                    if (manor.upgradeDaysRemaining <= 0)
                    {
                        manor.SetWingLevel(manor.upgradingWing, manor.upgradeTargetLevel);
                        manor.hasActiveUpgrade = false;
                        manor.upgradeDaysRemaining = 0;
                        manor.upgradeTotalDays = 0;
                        LordState lord = state.GetLord(manor.houseLordId);
                        if (lord != null && lord.isPlayer)
                        {
                            state.dynasty.AddDrama(state, "Manor", 1,
                                $"{ManorAndCouncilCatalog.GetWingName(manor.upgradingWing)} upgraded to Lv {manor.upgradeTargetLevel}!",
                                ManorAndCouncilCatalog.GetWingSummary(manor.upgradingWing, manor.upgradeTargetLevel),
                                houseLordId: manor.houseLordId);
                        }
                    }
                }

                // Yearly notable pool refresh for the player
                LordState owner = state.GetLord(manor.houseLordId);
                if (owner != null && owner.isPlayer && (manor.lastNotableRefreshYear < 0 || (isYearStart && manor.lastNotableRefreshYear != state.year)))
                {
                    PopulateNotablePool(state, manor, rng ?? new Random(state.seed ^ state.year * 97));
                    manor.lastNotableRefreshYear = state.year;
                }

                // Monthly stipends & AI manor management
                if (isMonthStart && owner != null)
                {
                    PayMonthlyNotableStipends(state, owner, manor);
                    if (!owner.isPlayer)
                        ProcessMonthlyAiManor(state, owner, manor, rng ?? new Random(state.seed ^ state.totalDays ^ owner.id));
                }
            }

            // Library passive daily education growth for youth (age 6..21) present at court
            if (state.dynasty.characters != null)
            {
                for (int i = 0; i < state.dynasty.characters.Count; i++)
                {
                    DynastyCharacter c = state.dynasty.characters[i];
                    if (c == null || !c.isAlive || c.age < 6 || c.age > 21 || c.originHouseLordId <= 0) continue;
                    int libLv = GetActiveLibraryLevel(state, c.originHouseLordId);
                    if (libLv <= 0) continue;
                    if (!BelongsToHouseCourt(state, c.originHouseLordId, c)) continue;
                    if (UniversityAndTrainingEngine.GetActiveEnrollment(state, c.charId) != null) continue;
                    c.education = Math.Min(100f, c.education + ManorAndCouncilCatalog.GetLibraryDailyYouthEducation(libLv));
                }
            }
        }

        private static void ProcessMonthlyAiManor(CampaignState state, LordState lord, HouseManorState manor, Random rng)
        {
            if (!IsManorActive(state, lord.id))
            {
                int newSeat = PickDefaultSeatFiefId(state, lord);
                FiefState f = state.GetFief(newSeat);
                if (newSeat > 0 && newSeat != manor.seatFiefId && f != null && f.ownerLordId == lord.id && !f.IsOccupied)
                    RelocateHouseSeat(state, lord.id, newSeat, out _);
                return;
            }

            ValidateAndPruneCouncil(state, lord.id);
            AutoSeatAiFamily(state, lord.id, manor);

            // Hire at most 1 lightweight notable if empty seat & rich treasury
            int cap = ManorAndCouncilCatalog.GetCouncilSeatCapacity(manor.councilRoomLevel);
            if (manor.councilMemberCharIds.Count < cap && lord.gold >= 450f)
            {
                LocalNotableCandidate cand = GenerateNotableCandidate(state, rng);
                lord.gold -= cand.monthlyStipend;
                DynastyCharacter ch = MaterializeNotable(state, lord, cand);
                manor.councilMemberCharIds.Add(ch.charId);
                ch.isCouncilMember = true;
                ch.councilHouseLordId = lord.id;
            }

            // Monthly upgrade decision when treasury has surplus
            if (!manor.hasActiveUpgrade && lord.gold >= 500f)
            {
                ManorWingType pick = manor.councilRoomLevel <= manor.libraryLevel && manor.councilRoomLevel <= manor.banquetHallLevel
                    ? ManorWingType.CouncilRoom
                    : (manor.libraryLevel <= manor.banquetHallLevel ? ManorWingType.Library : ManorWingType.BanquetHall);
                if (manor.GetWingLevel(pick) < ManorAndCouncilCatalog.MaxWingLevel)
                {
                    StartManorUpgrade(state, lord.id, pick, out _);
                }
            }
        }
    }
}
