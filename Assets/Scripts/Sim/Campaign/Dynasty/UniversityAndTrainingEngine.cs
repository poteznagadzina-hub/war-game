using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Handles stackable child training (self-training, 3-tier hired tutors, and the 6 lore-specialized
    /// capital universities) including diplomatic access rules and graduation degrees.
    /// </summary>
    public static class UniversityAndTrainingEngine
    {
        public const int MinUniversityAge = 12;
        public const int MinTutorAge = 6;
        public const int SelfTrainCooldownDays = 14;

        public static float GetTutorMonthlyCost(TutorTier tier)
        {
            switch (tier)
            {
                case TutorTier.ApprenticeTutor: return 25f;
                case TutorTier.CourtTutor: return 60f;
                case TutorTier.GrandMaster: return 120f;
                default: return 0f;
            }
        }

        public static float GetTutorDailyXp(TutorTier tier)
        {
            switch (tier)
            {
                case TutorTier.ApprenticeTutor: return 2.0f;
                case TutorTier.CourtTutor: return 4.2f;
                case TutorTier.GrandMaster: return 7.0f;
                default: return 0f;
            }
        }

        public static UniversityEnrollment GetActiveEnrollment(CampaignState state, int studentCharId)
        {
            if (state?.dynasty?.enrollments == null || studentCharId <= 0) return null;
            for (int i = 0; i < state.dynasty.enrollments.Count; i++)
            {
                UniversityEnrollment e = state.dynasty.enrollments[i];
                if (e != null && e.studentCharId == studentCharId && e.isActive && !e.isGraduated)
                    return e;
            }
            return null;
        }

        public static bool CanAccessUniversity(
            CampaignState state,
            int studentKingdomId,
            int universityKingdomId,
            out float tuitionCost,
            out string reason)
        {
            tuitionCost = 0f;
            reason = null;
            CapitalUniversityDef uni = UniversityCatalog.GetByKingdomId(universityKingdomId);
            if (uni == null)
            {
                reason = "University not found.";
                return false;
            }

            if (studentKingdomId == universityKingdomId)
            {
                tuitionCost = uni.baseTuition;
                reason = "Domestic realm university.";
                return true;
            }

            if (DiplomacyTradeSystem.AreAtWar(state, studentKingdomId, universityKingdomId))
            {
                reason = $"Closed to your house: at war with {uni.nationName}.";
                return false;
            }
            if (DiplomacyTradeSystem.HasActiveEmbargo(state, studentKingdomId, universityKingdomId))
            {
                reason = $"Closed to your house: embargo active with {uni.nationName}.";
                return false;
            }

            DiplomaticStance stance = DiplomacyTradeSystem.GetRelation(state, studentKingdomId, universityKingdomId);
            float mult = 1.45f;
            if (stance == DiplomaticStance.Ally) mult = 1.15f;
            else if (stance == DiplomaticStance.Friendly) mult = 1.25f;
            else if (stance == DiplomaticStance.Rival || stance == DiplomaticStance.Suspicion) mult = 1.70f;

            float tariff = DiplomacyTradeSystem.GetEffectiveTariff(state, studentKingdomId, universityKingdomId, out bool isEmb);
            if (isEmb)
            {
                reason = $"Closed to your house: embargo active with {uni.nationName}.";
                return false;
            }

            tuitionCost = (float)Math.Round(uni.baseTuition * mult * (1f + Math.Max(0f, tariff)));
            reason = $"Foreign tuition ({stance}, +{Math.Round(Math.Max(0f, tariff) * 100f)}% tariff).";
            return true;
        }

        public static bool CanAccessUniversityForLord(
            CampaignState state,
            int payerLordId,
            int universityKingdomId,
            out float tuitionCost,
            out string reason)
        {
            LordState payer = state?.GetLord(payerLordId);
            int studentKid = payer != null ? payer.kingdomId : 0;
            bool ok = CanAccessUniversity(state, studentKid, universityKingdomId, out tuitionCost, out reason);
            if (ok && payer != null)
            {
                float disc = UniversityPatronageEngine.GetTuitionDiscountPct(state, payerLordId, universityKingdomId);
                if (disc > 0f)
                {
                    tuitionCost = (float)Math.Round(tuitionCost * (1f - disc));
                    reason += $" Patronage -{Math.Round(disc * 100f)}%.";
                }
            }
            return ok;
        }

        public static bool EnrollInUniversity(
            CampaignState state,
            int payerLordId,
            int studentCharId,
            int universityKingdomId,
            out UniversityEnrollment enrollment,
            out string reason)
        {
            enrollment = null;
            reason = null;
            if (state?.dynasty == null)
            {
                reason = "Dynasty system unavailable.";
                return false;
            }

            LordState payer = state.GetLord(payerLordId);
            DynastyCharacter student = state.dynasty.GetCharacter(studentCharId);
            if (payer == null || student == null || !student.isAlive)
            {
                reason = "Invalid student or house.";
                return false;
            }
            if (student.age < MinUniversityAge)
            {
                reason = $"{student.firstName} must be at least age {MinUniversityAge} to enroll at university.";
                return false;
            }
            if (GetActiveEnrollment(state, studentCharId) != null)
            {
                reason = $"{student.firstName} is already enrolled at a university.";
                return false;
            }

            CapitalUniversityDef uni = UniversityCatalog.GetByKingdomId(universityKingdomId);
            if (uni == null)
            {
                reason = "Selected capital has no university.";
                return false;
            }
            if (!CanAccessUniversityForLord(state, payerLordId, universityKingdomId, out float tuition, out string accessMsg))
            {
                reason = accessMsg;
                return false;
            }
            if (payer.gold < tuition)
            {
                reason = $"Tuition requires {tuition:0} uncia (have {payer.gold:0}).";
                return false;
            }

            payer.gold -= tuition;
            UniversityState uniState = state.dynasty.GetUniversityByCapitalKingdom(universityKingdomId);
            if (uniState != null) uniState.tuitionPool += tuition;
            if (state.dynasty.enrollments == null) state.dynasty.enrollments = new List<UniversityEnrollment>();

            enrollment = new UniversityEnrollment
            {
                enrollmentId = state.AllocateId(),
                studentCharId = student.charId,
                universityKingdomId = universityKingdomId,
                field = uni.field,
                startDay = state.totalDays,
                daysCompleted = 0,
                durationDays = uni.durationDays,
                tuitionPaid = tuition,
                isActive = true,
                isGraduated = false
            };

            state.dynasty.enrollments.Add(enrollment);
            student.universityKingdomId = universityKingdomId;
            if (student.isCouncilMember)
            {
                HouseCouncilAndManorEngine.DismissCouncilMember(state, student.councilHouseLordId, student.charId);
            }
            state.dynasty.AddDrama(state, "Education", 1,
                $"{student.firstName} enrolled at {uni.universityName}.",
                $"Studying {uni.specialtyTitle} (tuition {tuition:0} uncia, {uni.durationDays}d).",
                student.charId, -1, payerLordId);
            reason = $"Enrolled {student.firstName} at {uni.universityName} ({tuition:0} uncia).";
            return true;
        }

        public static bool SetTutor(
            CampaignState state,
            int lordId,
            int childCharId,
            TutorTier tier,
            TrainingTrack track,
            out string reason)
        {
            reason = null;
            DynastyCharacter child = state?.dynasty?.GetCharacter(childCharId);
            if (child == null || !child.isAlive)
            {
                reason = "Invalid child.";
                return false;
            }
            if (tier != TutorTier.None && child.age < MinTutorAge)
            {
                reason = $"{child.firstName} must be at least age {MinTutorAge} for a tutor.";
                return false;
            }

            child.tutorTier = tier;
            if (track != TrainingTrack.None) child.activeTrainingTrack = track;
            reason = tier == TutorTier.None
                ? $"Dismissed tutor for {child.firstName}."
                : $"Hired {tier} for {child.firstName} ({GetTutorMonthlyCost(tier):0} uncia/month, track: {child.activeTrainingTrack}).";
            return true;
        }

        public static bool ToggleSelfTraining(
            CampaignState state,
            int parentLordId,
            int childCharId,
            bool enabled,
            TrainingTrack track,
            out string reason)
        {
            reason = null;
            DynastyCharacter child = state?.dynasty?.GetCharacter(childCharId);
            if (child == null || !child.isAlive)
            {
                reason = "Invalid child.";
                return false;
            }
            child.isSelfTrained = enabled;
            if (track != TrainingTrack.None) child.activeTrainingTrack = track;
            if (enabled)
            {
                DynastyCharacter parent = state.dynasty.GetHouseHead(parentLordId);
                if (parent != null && parent.charId != child.charId)
                {
                    BondAndTraitEngine.AdjustBond(state, parent.charId, child.charId, dAffection: 3, dTrust: 3, dRespect: 2, syncLordRelation: false);
                }
            }
            reason = enabled
                ? $"You are now personally mentoring {child.firstName} ({child.activeTrainingTrack})."
                : $"Ended personal mentoring for {child.firstName}.";
            return true;
        }

        public static void DailyTick(CampaignState state, Random rng)
        {
            if (state?.dynasty == null) return;
            bool isMonthStart = state.day == 1;

            // 1. Self-training & hired tutors (stackable!)
            for (int i = 0; i < state.dynasty.characters.Count; i++)
            {
                DynastyCharacter c = state.dynasty.characters[i];
                if (c == null || !c.isAlive) continue;

                // Heal wounds
                if (c.isWounded && state.totalDays >= c.woundedUntilDay)
                {
                    c.isWounded = false;
                    c.woundedUntilDay = -1;
                }

                if (c.activeTrainingTrack == TrainingTrack.None) continue;
                LordState houseLord = state.GetLord(c.originHouseLordId);
                DynastyCharacter mentor = houseLord != null ? state.dynasty.GetHouseHead(houseLord.id) : null;
                int libLv = houseLord != null ? HouseCouncilAndManorEngine.GetActiveLibraryLevel(state, houseLord.id) : 0;
                float schBonus = houseLord != null ? HouseCouncilAndManorEngine.ComputeCouncilBonuses(state, houseLord.id).scholarshipTrainingBonusPct : 0f;
                float trainingMult = 1f + ManorAndCouncilCatalog.GetLibraryTrainingBonusPct(libLv) + schBonus;

                if (c.isSelfTrained && mentor != null && mentor.isAlive && mentor.charId != c.charId)
                {
                    int mentorStat = mentor.GetAttribute(c.activeTrainingTrack);
                    float selfXp = (1.4f + mentorStat * 0.45f) * trainingMult;
                    c.AddAttributeXp(c.activeTrainingTrack, selfXp);
                    c.education = Math.Min(100f, c.education + 0.04f * trainingMult);
                    if (state.totalDays - c.lastSelfTrainDay >= SelfTrainCooldownDays)
                    {
                        c.lastSelfTrainDay = state.totalDays;
                        BondAndTraitEngine.AdjustBond(state, mentor.charId, c.charId, dAffection: 2, dTrust: 2, dRespect: 2, syncLordRelation: false);
                    }
                }

                if (c.tutorTier != TutorTier.None)
                {
                    float monthlyCost = GetTutorMonthlyCost(c.tutorTier);
                    if (isMonthStart && houseLord != null)
                    {
                        if (houseLord.gold >= monthlyCost)
                        {
                            houseLord.gold -= monthlyCost;
                        }
                        else
                        {
                            c.tutorTier = TutorTier.None;
                            state.dynasty.AddDrama(state, "Education", 1,
                                $"{c.firstName}'s tutor resigned due to unpaid wages.",
                                $"Could not afford {monthlyCost:0} uncia/month.", c.charId, -1, houseLord.id);
                            continue;
                        }
                    }

                    c.AddAttributeXp(c.activeTrainingTrack, GetTutorDailyXp(c.tutorTier) * trainingMult);
                    c.education = Math.Min(100f, c.education + 0.03f * (int)c.tutorTier * trainingMult);
                }
            }

            // 2. Active University Enrollments
            if (state.dynasty.enrollments == null) return;
            for (int i = 0; i < state.dynasty.enrollments.Count; i++)
            {
                UniversityEnrollment e = state.dynasty.enrollments[i];
                if (e == null || !e.isActive || e.isGraduated) continue;

                DynastyCharacter student = state.dynasty.GetCharacter(e.studentCharId);
                if (student == null || !student.isAlive)
                {
                    e.isActive = false;
                    continue;
                }

                CapitalUniversityDef uni = UniversityCatalog.GetByKingdomId(e.universityKingdomId);
                if (uni == null)
                {
                    e.isActive = false;
                    continue;
                }

                e.daysCompleted++;
                student.AddAttributeXp(uni.primaryTrack, 5.0f);
                student.AddAttributeXp(uni.secondaryTrack, 3.0f);
                student.education = Math.Min(100f, student.education + 0.14f);

                if (e.daysCompleted >= e.durationDays)
                {
                    CompleteGraduation(state, e, student, uni);
                }
            }
        }

        private static void CompleteGraduation(
            CampaignState state,
            UniversityEnrollment e,
            DynastyCharacter student,
            CapitalUniversityDef uni)
        {
            e.isActive = false;
            e.isGraduated = true;

            EducationDegree newDegree = EducationDegree.Scholar;
            if (student.education >= 85f) newDegree = EducationDegree.ArchScholar;
            else if (student.education >= 65f) newDegree = EducationDegree.Magister;
            else if (student.education >= 40f) newDegree = EducationDegree.Scholar;
            else newDegree = EducationDegree.Initiate;

            if ((int)newDegree > (int)student.degree)
                student.degree = newDegree;

            student.universityKingdomId = uni.kingdomId;
            float renownBonus = 8f + (int)newDegree * 6f;
            student.renown += renownBonus;
            student.ClampStats();

            LordState houseLord = state.GetLord(student.originHouseLordId);
            if (houseLord != null) houseLord.renown += renownBonus * 0.45f;

            state.dynasty.AddDrama(state, "Education", 2,
                $"{student.firstName} graduated from {uni.universityName}!",
                $"Degree earned: {UniversityCatalog.GetDegreeLabel(student.degree)} in {uni.specialtyTitle} (+{renownBonus:0.#} Renown).",
                student.charId, -1, student.originHouseLordId);
        }
    }
}
