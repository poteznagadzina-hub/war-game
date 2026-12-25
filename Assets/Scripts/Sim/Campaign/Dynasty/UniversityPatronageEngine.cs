using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Endgame University Ownership, Patronage Stakes, Player-Founded Universities,
    /// Quality & Ceiling scoring, Dynasty Dean/Faculty appointments, and Research Buff aggregation.
    /// </summary>
    public static partial class UniversityPatronageEngine
    {
        public static void EnsureInitialized(CampaignState state, Random rng = null)
        {
            if (state?.dynasty == null) return;
            if (state.dynasty.universities == null) state.dynasty.universities = new List<UniversityState>();
            if (state.dynasty.houseResearchUnlocks == null) state.dynasty.houseResearchUnlocks = new List<CompletedResearchRecord>();
            if (state.dynasty.pendingUniversityToasts == null) state.dynasty.pendingUniversityToasts = new List<UniversityToastEntry>();

            Random r = rng ?? new Random(state.seed ^ 0x6B3D1F);
            IReadOnlyList<CapitalUniversityDef> defs = UniversityCatalog.GetAll();
            bool addedAny = false;

            for (int i = 0; i < defs.Count; i++)
            {
                CapitalUniversityDef def = defs[i];
                if (state.dynasty.GetUniversityByCapitalKingdom(def.kingdomId) != null) continue;

                int capFiefId = -1;
                KingdomState ks = state.GetKingdom(def.kingdomId);
                if (ks != null) capFiefId = ks.capitalFiefId;

                int startTier = (def.kingdomId == 1 || def.kingdomId == 6) ? 4 : 3;
                float startXp = UniversityPatronageCatalog.GetTierXpThreshold(startTier);
                float baseCeil = 70f + (startTier - 3) * 6f;

                var uni = new UniversityState
                {
                    universityId = state.AllocateId(),
                    kind = UniversityKind.Capital,
                    capitalKingdomId = def.kingdomId,
                    fiefId = capFiefId,
                    founderLordId = -1,
                    name = def.universityName,
                    specialtyTitle = def.specialtyTitle,
                    prestigeTier = startTier,
                    prestigeXp = startXp,
                    endowmentLevel = startTier - 1,
                    endowmentFund = (startTier - 1) * UniversityPatronageCatalog.EndowmentStepCost,
                    baseQualityCeiling = baseCeil,
                    baseTuition = def.baseTuition,
                    dailyProfessorUpkeep = 28f + startTier * 10f,
                    lastProposalYear = -1,
                    lastGraduateDay = state.totalDays - 120,
                    lastPoachingCheckDay = state.totalDays,
                    lastForeignHeirCheckDay = state.totalDays - 30
                };
                uni.EnsureLists();
                SeedInitialExternalFaculty(uni, r);
                GenerateProposals(state, uni, r);
                state.dynasty.universities.Add(uni);
                addedAny = true;
            }

            if (addedAny)
            {
                state.dynasty.RebuildCaches();
            }
        }

        private static void SeedInitialExternalFaculty(UniversityState uni, Random rng)
        {
            FacultyRole[] roles =
            {
                FacultyRole.Dean,
                FacultyRole.ChairMilitaryEngineering,
                FacultyRole.ChairEconomyIndustry,
                FacultyRole.ChairMedicine,
                FacultyRole.ChairStatecraftLaw
            };

            string[] externalNames =
            {
                "Magister Aldus", "Doctor Helena", "Master Corvin", "Magister Godfrey",
                "Scholar Isolde", "Doctor Benedict", "Master Renata", "Magister Tobias"
            };

            for (int i = 0; i < roles.Length; i++)
            {
                float baseSkill = uni.kind == UniversityKind.Capital
                    ? 48f + uni.prestigeTier * 6f + rng.Next(-6, 9)
                    : 30f + rng.Next(-5, 8);
                uni.faculty.Add(new FacultyAppointment
                {
                    role = roles[i],
                    charId = -1,
                    isDynastyMember = false,
                    externalName = externalNames[rng.Next(externalNames.Length)],
                    skillRating = Math.Max(20f, Math.Min(92f, baseSkill)),
                    dailyWage = roles[i] == FacultyRole.Dean ? 10f : 6f,
                    appointedDay = 0
                });
            }
        }

        // ----------------------------------------------------------------
        // Ownership, Stakes & Founding
        // ----------------------------------------------------------------

        public static int GetStakePercent(UniversityState uni, int lordId)
        {
            if (uni == null || lordId <= 0) return 0;
            UniversityStakeEntry entry = uni.FindStake(lordId);
            return entry != null ? Math.Max(0, Math.Min(100, entry.percent)) : 0;
        }

        public static bool HasControllingStake(UniversityState uni, int lordId)
        {
            if (uni == null || lordId <= 0) return false;
            if (uni.kind == UniversityKind.PlayerFounded && uni.founderLordId == lordId) return true;
            return GetStakePercent(uni, lordId) >= UniversityPatronageCatalog.ControllingStakeThreshold;
        }

        public static int GetTotalAllocatedStake(UniversityState uni)
        {
            if (uni?.stakes == null) return 0;
            int sum = 0;
            for (int i = 0; i < uni.stakes.Count; i++)
            {
                if (uni.stakes[i] != null) sum += Math.Max(0, uni.stakes[i].percent);
            }
            return sum;
        }

        public static float GetTuitionDiscountPct(CampaignState state, int lordId, int universityKingdomId)
        {
            if (state?.dynasty == null || lordId <= 0 || universityKingdomId <= 0) return 0f;
            UniversityState uni = state.dynasty.GetUniversityByCapitalKingdom(universityKingdomId);
            if (uni == null) return 0f;
            int pct = GetStakePercent(uni, lordId);
            if (pct >= UniversityPatronageCatalog.ControllingStakeThreshold) return 0.65f;
            if (pct <= 0) return 0f;
            return Math.Min(0.40f, pct * 0.008f);
        }

        public static float GetStakeShareCost(UniversityState uni, int lordId, int percentDelta)
        {
            if (uni == null || percentDelta <= 0) return 0f;
            int current = GetStakePercent(uni, lordId);
            float perPctBase = uni.baseTuition * (0.55f + uni.prestigeTier * 0.14f);
            float total = 0f;
            for (int s = 1; s <= percentDelta; s++)
            {
                int step = current + s;
                // Escalate cost slightly near takeover to make 51%+ a rewarding multi-generational sink
                float esc = step > 50 ? 1.35f : (step > 30 ? 1.18f : 1.0f);
                total += perPctBase * esc;
            }
            return (float)Math.Round(total);
        }

        public static bool BuyUniversityStake(
            CampaignState state,
            int lordId,
            int universityId,
            int percentDelta,
            out string reason)
        {
            reason = null;
            EnsureInitialized(state);
            LordState lord = state?.GetLord(lordId);
            UniversityState uni = state?.dynasty?.GetUniversity(universityId);
            if (lord == null || uni == null) { reason = "University or house not found."; return false; }
            if (uni.kind != UniversityKind.Capital) { reason = "You already own your founded university."; return false; }
            if (percentDelta <= 0) { reason = "Share amount must be positive."; return false; }

            if (DiplomacyTradeSystem.AreAtWar(state, lord.kingdomId, uni.capitalKingdomId))
            {
                reason = "Cannot purchase shares while at war with the host kingdom.";
                return false;
            }

            int current = GetStakePercent(uni, lordId);
            int remaining = Math.Max(0, 100 - current);
            if (remaining <= 0) { reason = "Your house already holds 100% ownership."; return false; }

            int actualDelta = Math.Min(percentDelta, remaining);
            float cost = GetStakeShareCost(uni, lordId, actualDelta);
            if (lord.gold < cost)
            {
                reason = $"Purchasing +{actualDelta}% stake requires {cost:0} uncia (have {lord.gold:0}).";
                return false;
            }

            bool wasControlling = current >= UniversityPatronageCatalog.ControllingStakeThreshold;
            lord.gold -= cost;
            uni.endowmentFund += cost * 0.25f;

            UniversityStakeEntry entry = uni.FindStake(lordId);
            if (entry == null)
            {
                entry = new UniversityStakeEntry { lordId = lordId, percent = 0 };
                uni.stakes.Add(entry);
            }
            entry.percent += actualDelta;
            entry.totalInvested += cost;

            bool nowControlling = entry.percent >= UniversityPatronageCatalog.ControllingStakeThreshold;
            if (!wasControlling && nowControlling)
            {
                lord.renown += 25f;
                state.dynasty.AddDrama(state, "University", 3,
                    $"Controlling Stake Acquired: {uni.name}!",
                    $"House {lord.houseName} now holds {entry.percent}% and assumes full management (+25 Renown).",
                    -1, -1, lordId);
                if (lord.isPlayer)
                    state.dynasty.QueueUniversityToast($"Controlling Stake: {uni.name} ({entry.percent}%)!", uni.fiefId);
                reason = $"Acquired controlling stake in {uni.name} ({entry.percent}%, -{cost:0} uncia)!";
            }
            else
            {
                state.dynasty.AddDrama(state, "University", 1,
                    $"Acquired +{actualDelta}% patronage stake in {uni.name}.",
                    $"House {lord.houseName} now holds {entry.percent}% (-{cost:0} uncia).",
                    -1, -1, lordId);
                reason = $"Bought +{actualDelta}% in {uni.name} (now {entry.percent}%, -{cost:0} uncia).";
            }
            return true;
        }

        public static UniversityState GetFoundedUniversity(CampaignState state, int lordId)
        {
            if (state?.dynasty?.universities == null || lordId <= 0) return null;
            for (int i = 0; i < state.dynasty.universities.Count; i++)
            {
                UniversityState u = state.dynasty.universities[i];
                if (u != null && u.kind == UniversityKind.PlayerFounded && u.founderLordId == lordId)
                    return u;
            }
            return null;
        }

        public static void PreviewFoundUniversity(
            CampaignState state,
            CongiaWorldBlueprint world,
            int lordId,
            int fiefId,
            out float goldCost,
            out float constructionNeeded,
            out float luxuryNeeded,
            out float constructionAvail,
            out float luxuryAvail,
            out float dailyUpkeep,
            out bool canFound,
            out string reason)
        {
            goldCost = UniversityPatronageCatalog.FoundGoldCost;
            constructionNeeded = UniversityPatronageCatalog.FoundConstructionQty;
            luxuryNeeded = UniversityPatronageCatalog.FoundLuxuryQty;
            constructionAvail = 0f;
            luxuryAvail = 0f;
            dailyUpkeep = UniversityPatronageCatalog.FoundInitialDailyUpkeep;
            canFound = false;
            reason = null;

            EnsureInitialized(state);
            LordState lord = state?.GetLord(lordId);
            FiefState fief = state?.GetFief(fiefId);
            if (lord == null || fief == null) { reason = "Invalid house or fief."; return; }
            goldCost = FiscalMonetaryEngine.ScaleCost(state, UniversityPatronageCatalog.FoundGoldCost, lord.kingdomId);
            if (fief.ownerLordId != lordId) { reason = "You must directly own this fief to found a university."; return; }
            if (fief.IsOccupied) { reason = "Cannot found a university in an occupied fief."; return; }
            if (fief.siege != null && fief.siege.active) { reason = "Cannot found a university while under siege."; return; }
            if (state.dynasty.GetUniversityAtFief(fiefId) != null) { reason = "This fief already hosts a university."; return; }
            if (GetFoundedUniversity(state, lordId) != null) { reason = "Your house has already founded its seat of learning."; return; }

            if (world != null && state.economy != null && state.economy.initialized)
            {
                EconomySystem.TryConsumeCategoryGoods(state, world, fiefId, StrategicGoodCategory.Construction, constructionNeeded, false, out _, out constructionAvail);
                EconomySystem.TryConsumeCategoryGoods(state, world, fiefId, StrategicGoodCategory.Luxury, luxuryNeeded, false, out _, out luxuryAvail);
                if (constructionAvail < constructionNeeded)
                {
                    reason = $"Need {constructionNeeded:0} Construction goods at local market (have {constructionAvail:0.#}).";
                    return;
                }
                if (luxuryAvail < luxuryNeeded)
                {
                    reason = $"Need {luxuryNeeded:0} Luxury goods at local market (have {luxuryAvail:0.#}).";
                    return;
                }
            }

            if (lord.gold < goldCost)
            {
                reason = $"Requires {goldCost:0} uncia (have {lord.gold:0}).";
                return;
            }

            canFound = true;
            reason = $"Ready to found ({goldCost:0}u, {constructionNeeded:0} Construction, {luxuryNeeded:0} Luxury).";
        }

        public static bool FoundUniversity(
            CampaignState state,
            CongiaWorldBlueprint world,
            int lordId,
            int fiefId,
            string customName,
            out UniversityState created,
            out string reason)
        {
            created = null;
            PreviewFoundUniversity(state, world, lordId, fiefId,
                out float goldCost, out float consReq, out float luxReq,
                out _, out _, out float dailyUpkeep, out bool canFound, out reason);
            if (!canFound) return false;

            LordState lord = state.GetLord(lordId);
            CongiaFiefDef fDef = world != null ? world.GetFief(fiefId) : null;
            string fiefLabel = fDef != null ? fDef.DisplayName : $"Fief {fiefId}";

            if (world != null && state.economy != null && state.economy.initialized)
            {
                if (!EconomySystem.TryConsumeCategoryGoods(state, world, fiefId, StrategicGoodCategory.Construction, consReq, true, out _, out float cAvail))
                {
                    reason = $"Insufficient Construction stock ({cAvail:0.#}/{consReq:0}).";
                    return false;
                }
                if (!EconomySystem.TryConsumeCategoryGoods(state, world, fiefId, StrategicGoodCategory.Luxury, luxReq, true, out _, out float lAvail))
                {
                    reason = $"Insufficient Luxury stock ({lAvail:0.#}/{luxReq:0}).";
                    return false;
                }
            }

            lord.gold -= goldCost;
            lord.renown += 35f;

            string uniName = string.IsNullOrWhiteSpace(customName)
                ? $"Academy of {fiefLabel}"
                : customName.Trim();

            created = new UniversityState
            {
                universityId = state.AllocateId(),
                kind = UniversityKind.PlayerFounded,
                capitalKingdomId = -1,
                fiefId = fiefId,
                founderLordId = lordId,
                name = uniName,
                specialtyTitle = "Royal House Seat of Learning (All 4 Faculties)",
                prestigeTier = 1,
                prestigeXp = 0f,
                endowmentLevel = 0,
                endowmentFund = 0f,
                baseQualityCeiling = UniversityPatronageCatalog.FoundBaseQualityCeiling,
                baseTuition = UniversityPatronageCatalog.FoundBaseTuition,
                dailyProfessorUpkeep = dailyUpkeep,
                lastProposalYear = -1,
                lastGraduateDay = state.totalDays,
                lastPoachingCheckDay = state.totalDays,
                lastForeignHeirCheckDay = state.totalDays
            };
            created.EnsureLists();
            created.stakes.Add(new UniversityStakeEntry { lordId = lordId, percent = 100, totalInvested = goldCost });

            Random rng = new Random(state.seed ^ fiefId * 313 ^ state.totalDays);
            SeedInitialExternalFaculty(created, rng);
            GenerateProposals(state, created, rng);

            state.dynasty.universities.Add(created);
            state.dynasty.AddDrama(state, "University", 3,
                $"Founded {uniName}!",
                $"House {lord.houseName} endowed a Prestige Tier 1 academy in {fiefLabel} ({goldCost:0}u, {consReq:0} Const., {luxReq:0} Lux., +35 Renown).",
                -1, -1, lordId);
            if (lord.isPlayer)
                state.dynasty.QueueUniversityToast($"Founded {uniName}! (Prestige Tier 1)", fiefId);
            reason = $"Founded {uniName} in {fiefLabel}!";
            return true;
        }

        public static bool InvestEndowment(CampaignState state, int lordId, int universityId, float goldAmount, out string reason)
        {
            reason = null;
            EnsureInitialized(state);
            LordState lord = state?.GetLord(lordId);
            UniversityState uni = state?.dynasty?.GetUniversity(universityId);
            if (lord == null || uni == null) { reason = "Invalid university or house."; return false; }
            if (!HasControllingStake(uni, lordId) && GetStakePercent(uni, lordId) < 20)
            {
                reason = "Requires at least 20% patronage stake to endow.";
                return false;
            }
            if (goldAmount < 250f) { reason = "Minimum endowment deposit is 250 uncia."; return false; }
            if (lord.gold < goldAmount) { reason = $"Need {goldAmount:0} uncia (have {lord.gold:0})."; return false; }

            lord.gold -= goldAmount;
            uni.endowmentFund += goldAmount;
            int newLevel = Math.Min(UniversityPatronageCatalog.MaxEndowmentLevel,
                (int)Math.Floor(uni.endowmentFund / UniversityPatronageCatalog.EndowmentStepCost));
            bool leveledUp = newLevel > uni.endowmentLevel;
            if (leveledUp)
            {
                uni.endowmentLevel = newLevel;
                uni.prestigeXp += 20f;
                CheckPrestigeTierUpgrade(state, uni, lordId);
            }
            reason = leveledUp
                ? $"Endowed +{goldAmount:0}u! {uni.name} reached Endowment Lv {uni.endowmentLevel}."
                : $"Endowed +{goldAmount:0}u (fund: {uni.endowmentFund:0}u, Lv {uni.endowmentLevel}).";
            return true;
        }

        // ----------------------------------------------------------------
        // Quality Score, Ceiling & Manor Library Synergy
        // ----------------------------------------------------------------

        public static float ComputeQualityCeiling(CampaignState state, UniversityState uni)
        {
            if (uni == null) return 55f;
            float tierGain = (Math.Max(1, uni.prestigeTier) - 1) * 8f;
            float raw = uni.baseQualityCeiling + tierGain + uni.greatWorksCeilingBonus;
            return Math.Max(50f, Math.Min(100f, raw));
        }

        public static float GetManorLibrarySynergyQuality(CampaignState state, UniversityState uni)
        {
            if (state == null || uni == null) return 0f;
            int ownerId = GetPrimaryOwnerLordId(uni);
            if (ownerId <= 0) return 0f;
            int libLv = HouseCouncilAndManorEngine.GetActiveLibraryLevel(state, ownerId);
            return UniversityPatronageCatalog.GetLibraryQualityBonus(libLv, uni.kind == UniversityKind.PlayerFounded);
        }

        public static float GetResearchSpeedMultiplier(CampaignState state, UniversityState uni, ResearchFaculty faculty)
        {
            if (state == null || uni == null) return 1f;
            int ownerId = GetPrimaryOwnerLordId(uni);
            int libLv = ownerId > 0 ? HouseCouncilAndManorEngine.GetActiveLibraryLevel(state, ownerId) : 0;
            float libSpeed = UniversityPatronageCatalog.GetLibraryResearchSpeedPct(libLv, uni.kind == UniversityKind.PlayerFounded);

            float deanBonus = 0f;
            FacultyAppointment dean = uni.FindFaculty(FacultyRole.Dean);
            if (dean != null) deanBonus = dean.skillRating * 0.0025f;

            float chairBonus = 0f;
            FacultyAppointment chair = uni.FindFaculty(UniversityPatronageCatalog.GetChairRoleForFaculty(faculty));
            if (chair != null) chairBonus = chair.skillRating * 0.003f;

            float tierBonus = (Math.Max(1, uni.prestigeTier) - 1) * 0.04f;
            return 1f + libSpeed + deanBonus + chairBonus + tierBonus;
        }

        public static float ComputeQualityScore(CampaignState state, UniversityState uni)
        {
            if (uni == null) return 0f;
            float tierPts = uni.prestigeTier * 10f;
            float endowPts = uni.endowmentLevel * 2.5f;
            float facultySum = 0f;
            int facCount = 0;
            if (uni.faculty != null)
            {
                for (int i = 0; i < uni.faculty.Count; i++)
                {
                    FacultyAppointment f = uni.faculty[i];
                    if (f == null) continue;
                    float w = f.role == FacultyRole.Dean ? 2.0f : 1.0f;
                    facultySum += f.skillRating * w;
                    facCount += (int)w;
                }
            }
            float avgFaculty = facCount > 0 ? (facultySum / facCount) * 0.35f : 0f;
            float gwPts = uni.greatWorks != null ? Math.Min(20f, uni.greatWorks.Count * 3.0f) : 0f;
            float libPts = GetManorLibrarySynergyQuality(state, uni);

            float raw = tierPts + endowPts + avgFaculty + gwPts + libPts - Math.Max(0f, uni.scandalPenalty);
            float ceiling = ComputeQualityCeiling(state, uni);
            return Math.Max(5f, Math.Min(ceiling, (float)Math.Round(raw, 1)));
        }

        public static int GetPrimaryOwnerLordId(UniversityState uni)
        {
            if (uni == null) return -1;
            if (uni.kind == UniversityKind.PlayerFounded) return uni.founderLordId;
            if (uni.stakes == null) return -1;
            for (int i = 0; i < uni.stakes.Count; i++)
            {
                UniversityStakeEntry st = uni.stakes[i];
                if (st != null && st.percent >= UniversityPatronageCatalog.ControllingStakeThreshold)
                    return st.lordId;
            }
            return -1;
        }

        // ----------------------------------------------------------------
        // Dynasty Dean & Faculty Chair Appointments
        // ----------------------------------------------------------------

        public static bool AppointDynastyFaculty(
            CampaignState state,
            int lordId,
            int universityId,
            int charId,
            FacultyRole role,
            out string reason)
        {
            reason = null;
            EnsureInitialized(state);
            UniversityState uni = state?.dynasty?.GetUniversity(universityId);
            DynastyCharacter ch = state?.dynasty?.GetCharacter(charId);
            if (uni == null || ch == null || !ch.isAlive) { reason = "Invalid university or noble."; return false; }
            if (!HasControllingStake(uni, lordId)) { reason = "Requires controlling stake (51%+) or ownership to appoint faculty."; return false; }
            if (ch.age < CareerAndWorksEngine.MinCareerAge) { reason = $"{ch.firstName} must be at least age {CareerAndWorksEngine.MinCareerAge}."; return false; }
            if (ch.lordId > 0) { reason = "House Heads cannot serve as full-time faculty."; return false; }
            if (ch.career != ChildCareer.Scientist && ch.career != ChildCareer.Writer)
            {
                reason = $"{ch.firstName} must pursue a Scientist or Writer career to serve as {UniversityPatronageCatalog.GetRoleLabel(role)}.";
                return false;
            }
            if (ch.originHouseLordId != lordId)
            {
                reason = $"{ch.firstName} does not belong to your house.";
                return false;
            }

            // Clear any previous seat held by this character across universities
            RemoveCharacterFromAllFaculty(state, charId);

            float skill = Math.Max(30f, Math.Min(98f,
                ch.education * 0.65f + (int)ch.degree * 7f + Math.Min(18f, ch.careerXp * 0.08f) +
                (ch.stewardship + ch.diplomacy + ch.martial + ch.intrigue) * 0.6f));

            FacultyAppointment existing = uni.FindFaculty(role);
            if (existing == null)
            {
                existing = new FacultyAppointment { role = role };
                uni.faculty.Add(existing);
            }
            existing.charId = ch.charId;
            existing.isDynastyMember = true;
            existing.externalName = ch.FullName;
            existing.skillRating = (float)Math.Round(skill, 1);
            existing.dailyWage = 0f; // Family scholar works for prestige & house renown
            existing.appointedDay = state.totalDays;

            float bonusRenown = role == FacultyRole.Dean ? 12f : 6f;
            ch.renown += bonusRenown;
            ch.ClampStats();
            LordState lord = state.GetLord(lordId);
            if (lord != null) lord.renown += bonusRenown * 0.5f;

            state.dynasty.AddDrama(state, "University", 2,
                $"{ch.firstName} appointed {UniversityPatronageCatalog.GetRoleLabel(role)} at {uni.name}!",
                $"Lifetime scholarly post (Skill {existing.skillRating:0}, +{bonusRenown:0} Renown).",
                ch.charId, -1, lordId);
            reason = $"Appointed {ch.firstName} as {UniversityPatronageCatalog.GetRoleLabel(role)} (Skill {existing.skillRating:0}).";
            return true;
        }

        public static bool VacateFacultyRole(CampaignState state, int lordId, int universityId, FacultyRole role, out string reason)
        {
            reason = null;
            UniversityState uni = state?.dynasty?.GetUniversity(universityId);
            if (uni == null) { reason = "University not found."; return false; }
            if (!HasControllingStake(uni, lordId)) { reason = "Requires controlling stake (51%+)."; return false; }
            FacultyAppointment slot = uni.FindFaculty(role);
            if (slot == null) { reason = "Seat is already vacant."; return false; }

            slot.charId = -1;
            slot.isDynastyMember = false;
            slot.externalName = "Interim Lecturer";
            slot.skillRating = Math.Max(28f, uni.prestigeTier * 8f + 16f);
            slot.dailyWage = role == FacultyRole.Dean ? 10f : 6f;
            reason = $"Vacated {UniversityPatronageCatalog.GetRoleLabel(role)}; interim lecturer assigned.";
            return true;
        }

        public static void RemoveCharacterFromAllFaculty(CampaignState state, int charId)
        {
            if (state?.dynasty?.universities == null || charId <= 0) return;
            for (int u = 0; u < state.dynasty.universities.Count; u++)
            {
                UniversityState uni = state.dynasty.universities[u];
                if (uni?.faculty == null) continue;
                for (int f = 0; f < uni.faculty.Count; f++)
                {
                    FacultyAppointment ap = uni.faculty[f];
                    if (ap != null && ap.isDynastyMember && ap.charId == charId)
                    {
                        ap.charId = -1;
                        ap.isDynastyMember = false;
                        ap.externalName = "Interim Lecturer";
                        ap.skillRating = Math.Max(28f, uni.prestigeTier * 8f + 16f);
                        ap.dailyWage = ap.role == FacultyRole.Dean ? 10f : 6f;
                    }
                }
            }
        }

        public static bool IsCharacterOnFaculty(CampaignState state, int charId, out UniversityState uni, out FacultyAppointment appt)
        {
            uni = null;
            appt = null;
            if (state?.dynasty?.universities == null || charId <= 0) return false;
            for (int u = 0; u < state.dynasty.universities.Count; u++)
            {
                UniversityState candidate = state.dynasty.universities[u];
                if (candidate?.faculty == null) continue;
                for (int f = 0; f < candidate.faculty.Count; f++)
                {
                    FacultyAppointment ap = candidate.faculty[f];
                    if (ap != null && ap.isDynastyMember && ap.charId == charId)
                    {
                        uni = candidate;
                        appt = ap;
                        return true;
                    }
                }
            }
            return false;
        }

        // ----------------------------------------------------------------
        // Research Bonus Aggregation & Succession Transfer
        // ----------------------------------------------------------------

        public static UniversityBonusSummary GetHouseBonuses(CampaignState state, int lordId)
        {
            UniversityBonusSummary s = UniversityBonusSummary.Identity;
            if (state?.dynasty?.houseResearchUnlocks == null || lordId <= 0) return s;

            for (int i = 0; i < state.dynasty.houseResearchUnlocks.Count; i++)
            {
                CompletedResearchRecord rec = state.dynasty.houseResearchUnlocks[i];
                if (rec == null || rec.sponsorLordId != lordId) continue;

                s.completedCount++;
                if (rec.isBreakthrough) s.breakthroughCount++;

                switch (rec.effectKey)
                {
                    case "mil_steel_tempering":
                        s.weaponDamageBonusPct += 0.05f;
                        s.armorBonusPct += 0.04f;
                        break;
                    case "mil_courier_relays":
                        s.courierSpeedBonusPct += 0.12f;
                        s.martialPowerBonusPct += 0.03f;
                        break;
                    case "mil_siege_logistics":
                        s.siegeSupplyAttritionMult *= 0.75f;
                        s.siegeProgressMult *= 1.12f;
                        break;
                    case "mil_torsion_ballistics":
                        s.rangedDamageBonusPct += 0.08f;
                        s.rangedRangeBonusPct += 0.06f;
                        s.siegeProgressMult *= 1.10f;
                        break;
                    case "bt_mil_ballistic_ordnance":
                        s.hasBallisticOrdnanceBreakthrough = true;
                        s.weaponDamageBonusPct += 0.10f;
                        s.rangedDamageBonusPct += 0.10f;
                        s.martialPowerBonusPct += 0.06f;
                        break;
                    case "bt_mil_field_engineering":
                        s.hasFieldEngineeringBreakthrough = true;
                        s.siegeProgressMult *= 1.28f;
                        s.armorBonusPct += 0.06f;
                        break;

                    case "eco_double_entry":
                        s.taxTradeBonusMult *= 1.05f;
                        break;
                    case "eco_craft_standardization":
                        s.productionYieldMult *= 1.08f;
                        break;
                    case "eco_merchant_credit":
                        s.bankingAprReduction += 0.02f;
                        s.creditLimitBonusPct += 0.20f;
                        s.taxTradeBonusMult *= 1.05f;
                        break;
                    case "bt_eco_industrial_charter":
                        s.hasIndustrialCharterBreakthrough = true;
                        s.productionYieldMult *= 1.16f;
                        s.taxTradeBonusMult *= 1.07f;
                        break;
                    case "bt_eco_guild_banking":
                        s.hasGuildBankingBreakthrough = true;
                        s.bankingAprReduction += 0.04f;
                        s.creditLimitBonusPct += 0.40f;
                        s.taxTradeBonusMult *= 1.10f;
                        break;

                    case "med_midwifery_codex":
                        s.pregnancyRiskMult *= 0.40f;
                        break;
                    case "med_herbal_pharmacopoeia":
                        s.elderMortalityMult *= 0.82f;
                        break;
                    case "med_anatomical_dissection":
                        s.elderMortalityMult *= 0.80f;
                        s.pregnancyRiskMult *= 0.82f;
                        break;
                    case "bt_med_longevity":
                        s.hasLongevityMedicineBreakthrough = true;
                        s.elderMortalityMult *= 0.65f;
                        s.pregnancyRiskMult *= 0.75f;
                        s.maxNaturalAgeBonus += 6;
                        break;

                    case "law_rhetoric_manuals":
                        s.lobbyGainMult *= 1.12f;
                        s.monthlyInfluenceBonus += 1.5f;
                        break;
                    case "law_chancery_precedent":
                        s.councilVoteWeightMult *= 1.15f;
                        s.monthlyInfluenceBonus += 2.0f;
                        break;
                    case "law_diplomatic_precedence":
                        s.courtshipHouseApprovalBonus += 8f;
                        s.monthlyInfluenceBonus += 1.5f;
                        break;
                    case "law_sovereign_treatise":
                        s.councilVoteWeightMult *= 1.18f;
                        s.lobbyGainMult *= 1.15f;
                        s.factionStabilityBonus += 10f;
                        break;
                    case "bt_law_grand_codex":
                        s.hasGrandCodexBreakthrough = true;
                        s.councilVoteWeightMult *= 1.30f;
                        s.lobbyGainMult *= 1.25f;
                        s.monthlyInfluenceBonus += 5.0f;
                        break;
                }
            }

            s.elderMortalityMult = Math.Max(0.25f, s.elderMortalityMult);
            s.pregnancyRiskMult = Math.Max(0.25f, s.pregnancyRiskMult);
            s.siegeSupplyAttritionMult = Math.Max(0.30f, s.siegeSupplyAttritionMult);
            return s;
        }

        public static void TransferHouseLordId(CampaignState state, int oldLordId, int newLordId)
        {
            if (state?.dynasty == null || oldLordId <= 0 || newLordId <= 0 || oldLordId == newLordId) return;

            if (state.dynasty.universities != null)
            {
                for (int i = 0; i < state.dynasty.universities.Count; i++)
                {
                    UniversityState u = state.dynasty.universities[i];
                    if (u == null) continue;
                    if (u.founderLordId == oldLordId) u.founderLordId = newLordId;
                    if (u.stakes != null)
                    {
                        for (int s = 0; s < u.stakes.Count; s++)
                        {
                            if (u.stakes[s] != null && u.stakes[s].lordId == oldLordId)
                                u.stakes[s].lordId = newLordId;
                        }
                    }
                    if (u.activeGrants != null)
                    {
                        for (int g = 0; g < u.activeGrants.Count; g++)
                        {
                            if (u.activeGrants[g] != null && u.activeGrants[g].sponsorLordId == oldLordId)
                                u.activeGrants[g].sponsorLordId = newLordId;
                        }
                    }
                    if (u.completedResearch != null)
                    {
                        for (int c = 0; c < u.completedResearch.Count; c++)
                        {
                            if (u.completedResearch[c] != null && u.completedResearch[c].sponsorLordId == oldLordId)
                                u.completedResearch[c].sponsorLordId = newLordId;
                        }
                    }
                }
            }

            if (state.dynasty.houseResearchUnlocks != null)
            {
                for (int i = 0; i < state.dynasty.houseResearchUnlocks.Count; i++)
                {
                    if (state.dynasty.houseResearchUnlocks[i] != null &&
                        state.dynasty.houseResearchUnlocks[i].sponsorLordId == oldLordId)
                    {
                        state.dynasty.houseResearchUnlocks[i].sponsorLordId = newLordId;
                    }
                }
            }
        }
    }
}
