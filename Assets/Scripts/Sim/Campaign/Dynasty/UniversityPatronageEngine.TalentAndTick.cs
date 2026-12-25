using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public static partial class UniversityPatronageEngine
    {
        // ----------------------------------------------------------------
        // Daily/Monthly Tick, Foreign Heirs, Graduates & Scholar Poaching
        // ----------------------------------------------------------------

        public static void DailyTick(CampaignState state, CongiaWorldBlueprint world, Random rng)
        {
            if (state?.dynasty == null) return;
            EnsureInitialized(state, rng);
            if (rng == null) rng = new Random(state.seed ^ state.totalDays * 61 ^ 0x391A);

            bool isMonthStart = state.day == 1 && state.totalDays > 0;
            bool isYearStart = state.month == 1 && state.day == 1;

            for (int i = 0; i < state.dynasty.universities.Count; i++)
            {
                UniversityState uni = state.dynasty.universities[i];
                if (uni == null) continue;
                uni.EnsureLists();

                // 1. Decay scandal penalty
                if (uni.scandalDaysRemaining > 0)
                {
                    uni.scandalDaysRemaining--;
                    if (uni.scandalDaysRemaining <= 0) uni.scandalPenalty = 0f;
                    else uni.scandalPenalty = Math.Max(0f, uni.scandalPenalty - 0.05f);
                }

                // 2. Tick dynasty faculty career XP & monthly renown
                TickDynastyFaculty(state, uni, isMonthStart);

                // 3. Advance active research grants
                TickActiveGrants(state, world, uni, rng);

                // 4. Daily upkeep accrual & monthly dividend / net profit payouts
                float endowDiscount = UniversityPatronageCatalog.GetEndowmentDailyUpkeepDiscount(uni.endowmentLevel);
                float baseUpkeep = uni.dailyProfessorUpkeep;
                float facWage = 0f;
                for (int f = 0; f < uni.faculty.Count; f++)
                {
                    if (uni.faculty[f] != null) facWage += uni.faculty[f].dailyWage;
                }
                float dailyCost = (baseUpkeep + facWage * 0.5f) * (1f - endowDiscount);
                uni.lastMonthUpkeep += dailyCost;

                // Deduct daily upkeep directly for PlayerFounded universities (paused under Regency <30d runway)
                if (uni.kind == UniversityKind.PlayerFounded && uni.founderLordId > 0)
                {
                    LordState founder = state.GetLord(uni.founderLordId);
                    if (founder != null)
                    {
                        bool regencyAusterity = CaptivitySystem.IsHouseUnderRegencyBankruptcyRisk(state, uni.founderLordId, out _);
                        if (!regencyAusterity)
                        {
                            if (founder.gold >= dailyCost) founder.gold -= dailyCost;
                            else if (uni.endowmentFund >= dailyCost) uni.endowmentFund -= dailyCost;
                            else uni.scandalPenalty = Math.Min(15f, uni.scandalPenalty + 0.1f);
                        }
                    }
                }

                if (isMonthStart)
                {
                    SettleMonthlyFinances(state, uni);
                }

                // 5. Foreign heir attraction, tuition, bonds & intrigue secrets
                TickForeignHeirs(state, uni, rng);

                // 6. Periodic elite graduate generation (every 180 days when quality >= 35)
                if (state.totalDays - uni.lastGraduateDay >= 180 &&
                    uni.graduatePool.Count < UniversityPatronageCatalog.MaxGraduatePoolSize &&
                    ComputeQualityScore(state, uni) >= 35f)
                {
                    SpawnEliteGraduate(state, uni, rng);
                }

                // 7. Periodic scholar poaching attempt (every 120 days if player controls or owns)
                int ownerId = GetPrimaryOwnerLordId(uni);
                if (ownerId > 0 && state.totalDays - uni.lastPoachingCheckDay >= 120)
                {
                    uni.lastPoachingCheckDay = state.totalDays;
                    if (rng.NextDouble() < 0.25)
                    {
                        TriggerScholarPoaching(state, uni, rng);
                    }
                }

                // 8. Yearly proposal refresh
                if (isYearStart && uni.lastProposalYear != state.year)
                {
                    GenerateProposals(state, uni, rng);
                }
            }
        }

        private static void TickDynastyFaculty(CampaignState state, UniversityState uni, bool isMonthStart)
        {
            for (int f = 0; f < uni.faculty.Count; f++)
            {
                FacultyAppointment ap = uni.faculty[f];
                if (ap == null || !ap.isDynastyMember || ap.charId <= 0) continue;
                DynastyCharacter ch = state.dynasty.GetCharacter(ap.charId);
                if (ch == null || !ch.isAlive)
                {
                    ap.charId = -1;
                    ap.isDynastyMember = false;
                    ap.externalName = "Interim Lecturer";
                    ap.skillRating = Math.Max(28f, uni.prestigeTier * 8f + 16f);
                    ap.dailyWage = ap.role == FacultyRole.Dean ? 10f : 6f;
                    continue;
                }

                ch.careerXp += ap.role == FacultyRole.Dean ? 1.4f : 1.0f;
                ch.education = Math.Min(100f, ch.education + 0.03f);
                ap.skillRating = Math.Min(99f, ap.skillRating + 0.015f);

                if (isMonthStart)
                {
                    float ren = ap.role == FacultyRole.Dean ? 2.5f : 1.2f;
                    ch.renown += ren;
                    ap.renownGenerated += ren;
                    ch.ClampStats();
                    LordState lord = state.GetLord(ch.originHouseLordId);
                    if (lord != null) lord.renown += ren * 0.5f;
                }
            }
        }

        private static void TickActiveGrants(CampaignState state, CongiaWorldBlueprint world, UniversityState uni, Random rng)
        {
            if (uni.activeGrants == null || uni.activeGrants.Count == 0) return;
            for (int g = uni.activeGrants.Count - 1; g >= 0; g--)
            {
                ActiveResearchGrant grant = uni.activeGrants[g];
                if (grant == null) { uni.activeGrants.RemoveAt(g); continue; }
                // Regency bankruptcy protection: auto-pause optional research grants below 30d runway
                if (grant.sponsorLordId > 0 && CaptivitySystem.IsHouseUnderRegencyBankruptcyRisk(state, grant.sponsorLordId, out _))
                    continue;

                float speedMult = GetResearchSpeedMultiplier(state, uni, grant.faculty) * (1f + grant.progressBoostPct);
                grant.daysCompleted += speedMult;
                if (grant.daysCompleted >= grant.durationDays)
                {
                    ResolveCompletedGrant(state, world, uni, grant, rng);
                }
            }
        }

        private static void SettleMonthlyFinances(CampaignState state, UniversityState uni)
        {
            float revenue = uni.tuitionPool;
            float upkeep = uni.lastMonthUpkeep;
            // For Capital universities, upkeep is already offset by base crown tuition baseline
            if (uni.kind == UniversityKind.Capital)
            {
                float baselineTuition = uni.prestigeTier * 260f + ComputeQualityScore(state, uni) * 8f;
                revenue += baselineTuition;
            }

            float grossProfit = Math.Max(0f, revenue - (uni.kind == UniversityKind.Capital ? upkeep * 0.45f : 0f));
            float dividendsPaid = 0f;
            float ownerNetProfit = 0f;

            if (uni.stakes != null)
            {
                for (int s = 0; s < uni.stakes.Count; s++)
                {
                    UniversityStakeEntry st = uni.stakes[s];
                    if (st == null || st.percent <= 0 || st.lordId <= 0) continue;
                    LordState lord = state.GetLord(st.lordId);
                    if (lord == null) continue;

                    if (uni.kind == UniversityKind.PlayerFounded && st.lordId == uni.founderLordId)
                    {
                        float payout = revenue;
                        lord.gold += payout;
                        st.dividendsReceived += payout;
                        ownerNetProfit = payout - upkeep;
                        if (lord.isPlayer && payout > 0f)
                            CampaignStatsTracker.RecordUniversityTuition(state, payout, $"Collected {payout:0}u tuition from {uni.name}.", uni.fiefId);
                    }
                    else if (st.percent >= UniversityPatronageCatalog.ControllingStakeThreshold)
                    {
                        float payout = (float)Math.Round(grossProfit * (st.percent / 100f) * 1.15f);
                        lord.gold += payout;
                        st.dividendsReceived += payout;
                        ownerNetProfit += payout;
                        if (lord.isPlayer && payout > 0f)
                            CampaignStatsTracker.RecordUniversityTuition(state, payout, $"Collected {payout:0}u dividend from {uni.name}.", uni.fiefId);
                    }
                    else
                    {
                        float div = (float)Math.Round(grossProfit * (st.percent / 100f));
                        lord.gold += div;
                        st.dividendsReceived += div;
                        dividendsPaid += div;
                        if (lord.isPlayer && div > 0f)
                            CampaignStatsTracker.RecordUniversityTuition(state, div, $"Collected {div:0}u dividend from {uni.name}.", uni.fiefId);
                    }
                }
            }

            uni.lastMonthRevenue = revenue;
            uni.lastMonthDividends = dividendsPaid;
            uni.lastMonthNetProfit = ownerNetProfit;
            uni.tuitionPool = 0f;
            uni.lastMonthUpkeep = 0f;
        }

        // ----------------------------------------------------------------
        // Foreign Heirs: Tuition, Friend/Lover Bonds & Rival Secrets
        // ----------------------------------------------------------------

        public static ForeignHeirEnrollment AttractForeignHeir(
            CampaignState state,
            UniversityState uni,
            DynastyCharacter foreignHeir,
            Random rng)
        {
            if (state?.dynasty == null || uni == null || foreignHeir == null) return null;
            uni.EnsureLists();
            if (uni.foreignHeirs.Count >= UniversityPatronageCatalog.MaxForeignHeirs) return null;

            float quality = ComputeQualityScore(state, uni);
            float tuition = (float)Math.Round(uni.baseTuition * (0.9f + quality * 0.01f));
            var rec = new ForeignHeirEnrollment
            {
                studentCharId = foreignHeir.charId,
                originLordId = foreignHeir.originHouseLordId,
                originKingdomId = foreignHeir.kingdomId,
                daysEnrolled = 0,
                durationDays = 360,
                tuitionPaidTotal = tuition,
                lastBondDay = state.totalDays,
                lastSecretCheckDay = state.totalDays
            };
            uni.foreignHeirs.Add(rec);
            uni.tuitionPool += tuition;
            return rec;
        }

        private static void TickForeignHeirs(CampaignState state, UniversityState uni, Random rng)
        {
            float quality = ComputeQualityScore(state, uni);
            int ownerId = GetPrimaryOwnerLordId(uni);

            // Periodically attract new AI noble heirs when prestige/quality is high
            if (uni.foreignHeirs.Count < UniversityPatronageCatalog.MaxForeignHeirs &&
                quality >= 42f &&
                state.totalDays - uni.lastForeignHeirCheckDay >= 60)
            {
                uni.lastForeignHeirCheckDay = state.totalDays;
                if (rng.NextDouble() < Math.Min(0.65, (quality - 30f) / 100f))
                {
                    DynastyCharacter candidate = FindEligibleForeignHeir(state, uni, ownerId, rng);
                    if (candidate != null)
                        AttractForeignHeir(state, uni, candidate, rng);
                }
            }

            if (uni.foreignHeirs.Count == 0) return;

            for (int i = uni.foreignHeirs.Count - 1; i >= 0; i--)
            {
                ForeignHeirEnrollment fe = uni.foreignHeirs[i];
                if (fe == null) { uni.foreignHeirs.RemoveAt(i); continue; }
                DynastyCharacter heir = state.dynasty.GetCharacter(fe.studentCharId);
                if (heir == null || !heir.isAlive)
                {
                    uni.foreignHeirs.RemoveAt(i);
                    continue;
                }

                fe.daysEnrolled++;

                // Social bonds with player children enrolled at same university or belonging to owner house
                if (ownerId > 0 && state.totalDays - fe.lastBondDay >= 30)
                {
                    fe.lastBondDay = state.totalDays;
                    DynastyCharacter peer = FindYoungPeerInHouse(state, ownerId, heir.charId);
                    if (peer != null)
                    {
                        bool romantic = peer.age >= 15 && heir.age >= 15 && peer.gender != heir.gender && rng.NextDouble() < 0.28;
                        BondAndTraitEngine.AdjustBond(state, peer.charId, heir.charId,
                            dAffection: romantic ? 16 : 12, dTrust: 10, dRespect: 8, syncLordRelation: false);
                        CharacterBond bond = state.dynasty.FindBond(peer.charId, heir.charId);
                        if (bond != null)
                        {
                            bond.AddBond(BondType.Friend);
                            if (romantic) bond.AddBond(BondType.Lover);
                            AddUniversityEvent(state, uni, UniversityEventKind.ForeignHeirBond,
                                romantic ? $"Campus Romance: {peer.firstName} & {heir.firstName}" : $"Campus Friendship: {peer.firstName} & {heir.firstName}",
                                $"Formed {(romantic ? "Lover & Friend" : "Friend")} bond at {uni.name}, boosting future marriage acceptance.",
                                peer.charId, heir.kingdomId, heir.originHouseLordId, 0f, FacultyRole.Dean);
                        }
                    }
                }

                // Passive Intrigue chance to uncover secrets on rival houses
                if (ownerId > 0 && state.totalDays - fe.lastSecretCheckDay >= 45)
                {
                    fe.lastSecretCheckDay = state.totalDays;
                    if (rng.NextDouble() < 0.16)
                    {
                        TryUncoverRivalSecretViaHeir(state, uni, ownerId, fe, heir);
                    }
                }

                if (fe.daysEnrolled >= fe.durationDays)
                    uni.foreignHeirs.RemoveAt(i);
            }
        }

        public static bool TryUncoverRivalSecretViaHeir(
            CampaignState state,
            UniversityState uni,
            int ownerLordId,
            ForeignHeirEnrollment fe,
            DynastyCharacter heir)
        {
            if (state?.dynasty == null || heir == null || fe == null) return false;
            SecretRecord existing = null;
            if (state.dynasty.secrets != null)
            {
                for (int i = 0; i < state.dynasty.secrets.Count; i++)
                {
                    SecretRecord s = state.dynasty.secrets[i];
                    if (s != null && !s.isDiscovered && s.ownerHouseLordId == fe.originLordId)
                    {
                        existing = s;
                        break;
                    }
                }
            }

            if (existing == null)
            {
                // Seed a minor discoverable secret on the rival house if none existed yet
                existing = new SecretRecord
                {
                    secretId = state.AllocateId(),
                    kind = SecretKind.Embezzlement,
                    subjectCharId = heir.charId,
                    ownerHouseLordId = fe.originLordId,
                    isDiscovered = true,
                    createdDay = state.totalDays,
                    summary = $"Indiscretion whispered by {heir.firstName} at {uni.name} implicating House #{fe.originLordId}."
                };
                state.dynasty.secrets.Add(existing);
            }
            else
            {
                existing.isDiscovered = true;
            }

            AddUniversityEvent(state, uni, UniversityEventKind.ForeignHeirSecret,
                $"Campus Whisper: Secret on House #{fe.originLordId}",
                $"Overheard from attending heir {heir.firstName}: {existing.summary}",
                heir.charId, fe.originKingdomId, fe.originLordId, 0f, FacultyRole.Dean);
            state.dynasty.AddDrama(state, "Intrigue", 2,
                $"Campus Intelligence: Secret uncovered on {heir.houseName}!",
                existing.summary, heir.charId, -1, ownerLordId);
            return true;
        }

        private static DynastyCharacter FindEligibleForeignHeir(CampaignState state, UniversityState uni, int excludeLordId, Random rng)
        {
            var candidates = new List<DynastyCharacter>();
            for (int i = 0; i < state.dynasty.characters.Count; i++)
            {
                DynastyCharacter c = state.dynasty.characters[i];
                if (c == null || !c.isAlive || c.lordId > 0 || c.age < 12 || c.age > 28) continue;
                if (c.originHouseLordId <= 0 || c.originHouseLordId == excludeLordId) continue;
                bool already = false;
                for (int k = 0; k < uni.foreignHeirs.Count; k++)
                {
                    if (uni.foreignHeirs[k] != null && uni.foreignHeirs[k].studentCharId == c.charId)
                    { already = true; break; }
                }
                if (!already) candidates.Add(c);
            }
            return candidates.Count > 0 ? candidates[rng.Next(candidates.Count)] : null;
        }

        private static DynastyCharacter FindYoungPeerInHouse(CampaignState state, int houseLordId, int excludeCharId)
        {
            for (int i = 0; i < state.dynasty.characters.Count; i++)
            {
                DynastyCharacter c = state.dynasty.characters[i];
                if (c == null || !c.isAlive || c.charId == excludeCharId || c.lordId > 0) continue;
                if (c.originHouseLordId == houseLordId && c.age >= 12 && c.age <= 30)
                    return c;
            }
            return null;
        }

        // ----------------------------------------------------------------
        // Elite Graduates Pipeline
        // ----------------------------------------------------------------

        public static UniversityGraduateCandidate SpawnEliteGraduate(CampaignState state, UniversityState uni, Random rng)
        {
            if (state?.dynasty == null || uni == null) return null;
            if (rng == null) rng = new Random(state.seed ^ state.totalDays * 43 ^ uni.universityId);
            uni.EnsureLists();
            uni.lastGraduateDay = state.totalDays;

            float quality = ComputeQualityScore(state, uni);
            Gender g = rng.Next(2) == 0 ? Gender.Male : Gender.Female;
            string[] names = g == Gender.Male ? UniversityPatronageCatalog.GraduateMaleNames : UniversityPatronageCatalog.GraduateFemaleNames;
            ResearchFaculty fac = (ResearchFaculty)rng.Next(4);

            int statBase = 5 + Math.Min(4, (int)Math.Floor(quality / 25f));
            var grad = new UniversityGraduateCandidate
            {
                candidateId = state.AllocateId(),
                firstName = names[rng.Next(names.Length)],
                epithet = $"of {uni.name}",
                gender = g,
                age = 20 + rng.Next(10),
                faculty = fac,
                degree = quality >= 82f ? EducationDegree.ArchScholar : (quality >= 62f ? EducationDegree.Magister : EducationDegree.Scholar),
                martial = Math.Min(12, statBase + (fac == ResearchFaculty.MilitaryEngineering ? 3 : rng.Next(0, 2))),
                stewardship = Math.Min(12, statBase + (fac == ResearchFaculty.EconomyIndustry ? 3 : rng.Next(0, 2))),
                diplomacy = Math.Min(12, statBase + (fac == ResearchFaculty.StatecraftLaw ? 3 : rng.Next(0, 2))),
                intrigue = Math.Min(11, statBase + (fac == ResearchFaculty.StatecraftLaw ? 2 : rng.Next(0, 2))),
                valor = Math.Min(11, statBase + (fac == ResearchFaculty.MilitaryEngineering ? 2 : rng.Next(0, 2))),
                education = Math.Min(98f, 52f + quality * 0.42f),
                monthlyStipend = 18f + (int)Math.Round(quality * 0.14f),
                recruitCost = 140f + (int)Math.Round(quality * 1.6f),
                tutorDiscountPct = 0.25f,
                spawnedDay = state.totalDays
            };
            uni.graduatePool.Add(grad);
            if (uni.graduatePool.Count > UniversityPatronageCatalog.MaxGraduatePoolSize)
                uni.graduatePool.RemoveAt(0);
            return grad;
        }

        public static bool RecruitGraduateToCouncil(
            CampaignState state,
            int lordId,
            int universityId,
            int candidateId,
            out DynastyCharacter hired,
            out string reason)
        {
            hired = null;
            reason = null;
            EnsureInitialized(state);
            LordState lord = state?.GetLord(lordId);
            UniversityState uni = state?.dynasty?.GetUniversity(universityId);
            if (lord == null || uni == null) { reason = "Invalid house or university."; return false; }

            UniversityGraduateCandidate cand = FindGraduate(uni, candidateId);
            if (cand == null) { reason = "Graduate is no longer available."; return false; }
            if (lord.gold < cand.recruitCost)
            {
                reason = $"Recruiting {cand.firstName} requires {cand.recruitCost:0} uncia (have {lord.gold:0}).";
                return false;
            }

            lord.gold -= cand.recruitCost;
            uni.graduatePool.Remove(cand);

            hired = new DynastyCharacter
            {
                charId = state.AllocateId(),
                firstName = cand.firstName,
                houseName = cand.epithet,
                bannerColorHex = lord.bannerColorHex,
                kingdomId = lord.kingdomId,
                lordId = -1,
                originHouseLordId = lordId,
                gender = cand.gender,
                age = cand.age,
                birthYear = state.year - cand.age,
                isAlive = true,
                isLocalNotable = true,
                monthlyStipend = cand.monthlyStipend,
                martial = cand.martial,
                stewardship = cand.stewardship,
                diplomacy = cand.diplomacy,
                intrigue = cand.intrigue,
                valor = cand.valor,
                education = cand.education,
                degree = cand.degree,
                career = cand.faculty == ResearchFaculty.StatecraftLaw ? ChildCareer.Writer : ChildCareer.Scientist
            };
            hired.ClampStats();
            state.dynasty.characters.Add(hired);
            state.dynasty.InvalidateCaches();

            HouseManorState manor = HouseCouncilAndManorEngine.GetOrCreateManor(state, lordId);
            int cap = ManorAndCouncilCatalog.GetCouncilSeatCapacity(manor.councilRoomLevel);
            if (manor.councilMemberCharIds.Count < cap)
            {
                manor.councilMemberCharIds.Add(hired.charId);
                hired.isCouncilMember = true;
                hired.councilHouseLordId = lordId;
                reason = $"Recruited & seated elite graduate {hired.firstName} ({cand.degree}) on your House Council!";
            }
            else
            {
                reason = $"Recruited elite graduate {hired.firstName} to your court (House Council full {cap}/{cap}).";
            }
            state.dynasty.AddDrama(state, "University", 1,
                $"Recruited Elite Graduate: {hired.firstName} ({uni.name})",
                reason, hired.charId, -1, lordId);
            return true;
        }

        public static bool HireGraduateAsTutor(
            CampaignState state,
            int lordId,
            int universityId,
            int candidateId,
            int childCharId,
            out string reason)
        {
            reason = null;
            EnsureInitialized(state);
            LordState lord = state?.GetLord(lordId);
            UniversityState uni = state?.dynasty?.GetUniversity(universityId);
            DynastyCharacter child = state?.dynasty?.GetCharacter(childCharId);
            if (lord == null || uni == null || child == null || !child.isAlive)
            {
                reason = "Invalid house, university, or child.";
                return false;
            }
            UniversityGraduateCandidate cand = FindGraduate(uni, candidateId);
            if (cand == null) { reason = "Graduate no longer available."; return false; }

            float fee = (float)Math.Round(cand.recruitCost * 0.6f);
            if (lord.gold < fee) { reason = $"Hiring tutor requires {fee:0} uncia (have {lord.gold:0})."; return false; }

            lord.gold -= fee;
            uni.graduatePool.Remove(cand);
            child.tutorTier = TutorTier.GrandMaster;
            if (child.activeTrainingTrack == TrainingTrack.None)
                child.activeTrainingTrack = TrainingTrack.Scholarship;
            child.education = Math.Min(100f, child.education + 8f);
            reason = $"Hired elite graduate {cand.firstName} as GrandMaster tutor for {child.firstName} (+8 Education, -{fee:0}u).";
            return true;
        }

        // ----------------------------------------------------------------
        // Scholar Poaching & Pending Events
        // ----------------------------------------------------------------

        public static UniversityPendingEvent TriggerScholarPoaching(CampaignState state, UniversityState uni, Random rng)
        {
            if (state?.dynasty == null || uni == null) return null;
            if (rng == null) rng = new Random(state.seed ^ state.totalDays * 89);

            FacultyAppointment target = null;
            for (int i = 0; i < uni.faculty.Count; i++)
            {
                FacultyAppointment ap = uni.faculty[i];
                if (ap != null && ap.skillRating >= 40f && (target == null || ap.skillRating > target.skillRating))
                    target = ap;
            }
            if (target == null) return null;

            int rivalKingdomId = uni.capitalKingdomId > 0 ? ((uni.capitalKingdomId % 6) + 1) : 1;
            float retentionCost = (float)Math.Round(250f + target.skillRating * 6.5f);
            var ev = AddUniversityEvent(state, uni, UniversityEventKind.ScholarPoaching,
                $"Scholar Poaching: {target.externalName}",
                $"A rival realm attempts to lure {target.externalName} ({UniversityPatronageCatalog.GetRoleLabel(target.role)}, Skill {target.skillRating:0}). Pay {retentionCost:0}u to retain or lose them.",
                target.charId, rivalKingdomId, -1, retentionCost, target.role);

            int ownerId = GetPrimaryOwnerLordId(uni);
            LordState owner = state.GetLord(ownerId);
            if (owner != null && owner.isPlayer)
                state.dynasty.QueueUniversityToast($"Poaching alert: {target.externalName} ({uni.name})!", uni.fiefId);
            return ev;
        }

        public static bool ResolvePendingEvent(
            CampaignState state,
            int lordId,
            int universityId,
            int eventId,
            bool acceptOrPay,
            out string reason)
        {
            reason = null;
            UniversityState uni = state?.dynasty?.GetUniversity(universityId);
            LordState lord = state?.GetLord(lordId);
            if (uni == null || lord == null) { reason = "Invalid university or house."; return false; }

            UniversityPendingEvent ev = null;
            for (int i = 0; i < uni.pendingEvents.Count; i++)
            {
                if (uni.pendingEvents[i] != null && uni.pendingEvents[i].eventId == eventId)
                { ev = uni.pendingEvents[i]; break; }
            }
            if (ev == null || ev.resolved) { reason = "Event not found or already resolved."; return false; }

            if (ev.kind == UniversityEventKind.ScholarPoaching)
            {
                FacultyAppointment seat = uni.FindFaculty(ev.facultyRole);
                if (acceptOrPay)
                {
                    if (lord.gold < ev.retentionCost)
                    {
                        reason = $"Need {ev.retentionCost:0} uncia to retain scholar (have {lord.gold:0}).";
                        return false;
                    }
                    lord.gold -= ev.retentionCost;
                    if (seat != null) seat.skillRating = Math.Min(99f, seat.skillRating + 2.5f);
                    ev.resolved = true;
                    ev.resolutionSummary = $"Retained {seat?.externalName ?? "scholar"} (-{ev.retentionCost:0}u).";
                    reason = ev.resolutionSummary;
                    return true;
                }
                else
                {
                    if (seat != null)
                    {
                        seat.charId = -1;
                        seat.isDynastyMember = false;
                        seat.externalName = "Interim Lecturer";
                        seat.skillRating = Math.Max(22f, seat.skillRating - 18f);
                        seat.dailyWage = seat.role == FacultyRole.Dean ? 10f : 6f;
                    }
                    uni.scandalPenalty = Math.Min(25f, uni.scandalPenalty + 3f);
                    uni.scandalDaysRemaining = Math.Max(uni.scandalDaysRemaining, 60);
                    ev.resolved = true;
                    ev.resolutionSummary = "Scholar departed to a rival academy; interim lecturer hired.";
                    reason = ev.resolutionSummary;
                    return true;
                }
            }

            ev.resolved = true;
            ev.resolutionSummary = "Acknowledged.";
            reason = "Event acknowledged.";
            return true;
        }

        private static UniversityPendingEvent AddUniversityEvent(
            CampaignState state,
            UniversityState uni,
            UniversityEventKind kind,
            string headline,
            string details,
            int targetCharId,
            int rivalKingdomId,
            int rivalLordId,
            float retentionCost,
            FacultyRole role)
        {
            uni.EnsureLists();
            var ev = new UniversityPendingEvent
            {
                eventId = state.AllocateId(),
                universityId = uni.universityId,
                kind = kind,
                headline = headline,
                details = details,
                targetCharId = targetCharId,
                rivalKingdomId = rivalKingdomId,
                rivalLordId = rivalLordId,
                retentionCost = retentionCost,
                facultyRole = role,
                createdDay = state.totalDays,
                resolved = false
            };
            uni.pendingEvents.Add(ev);
            if (uni.pendingEvents.Count > UniversityPatronageCatalog.MaxPendingEvents)
                uni.pendingEvents.RemoveAt(0);
            return ev;
        }

        private static UniversityGraduateCandidate FindGraduate(UniversityState uni, int candidateId)
        {
            if (uni?.graduatePool == null) return null;
            for (int i = 0; i < uni.graduatePool.Count; i++)
            {
                if (uni.graduatePool[i] != null && uni.graduatePool[i].candidateId == candidateId)
                    return uni.graduatePool[i];
            }
            return null;
        }
    }
}
