using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Manages 9-month (270-day) pregnancy gestation, reveal around day 60, court events,
    /// childbirth risk, active "Spend Time / Try for Child" action, affair paternity secrecy,
    /// and strict late-trimester restriction for pregnant female player characters.
    /// </summary>
    public static class PregnancyEngine
    {
        public const int GestationDays = 270;
        public const int RevealDay = 60;
        public const int LateTrimesterDay = 180;
        public const int SpendTimeCooldownDays = 45;
        public const int MaxChildrenPerMother = 8;

        public static PregnancyRecord GetActivePregnancy(CampaignState state, int motherCharId)
        {
            if (state?.dynasty?.pregnancies == null || motherCharId <= 0) return null;
            for (int i = 0; i < state.dynasty.pregnancies.Count; i++)
            {
                PregnancyRecord p = state.dynasty.pregnancies[i];
                if (p != null && p.motherCharId == motherCharId &&
                    p.status != PregnancyStatus.Delivered && p.status != PregnancyStatus.Miscarried)
                {
                    return p;
                }
            }
            return null;
        }

        public static bool IsFemalePlayerLateTrimester(CampaignState state)
        {
            if (state?.dynasty == null || state.playerLordId <= 0) return false;
            DynastyCharacter pHead = state.dynasty.GetHouseHead(state.playerLordId);
            if (pHead == null || !pHead.isAlive || pHead.gender != Gender.Female) return false;
            PregnancyRecord preg = GetActivePregnancy(state, pHead.charId);
            return preg != null && preg.status == PregnancyStatus.LateTrimester;
        }

        public static string GetFemalePlayerRestrictionReason(CampaignState state)
        {
            if (!IsFemalePlayerLateTrimester(state)) return string.Empty;
            DynastyCharacter pHead = state.dynasty.GetHouseHead(state.playerLordId);
            PregnancyRecord preg = pHead != null ? GetActivePregnancy(state, pHead.charId) : null;
            int daysLeft = preg != null ? Math.Max(0, preg.gestationDays - preg.daysElapsed) : 0;
            return $"Confined to court during late-trimester pregnancy (~{daysLeft}d remaining). Rest or use Regent Auto-Resolve.";
        }

        public static bool StartPregnancy(
            CampaignState state,
            DynastyCharacter mother,
            DynastyCharacter trueFather,
            bool isAffair,
            Random rng,
            out PregnancyRecord record,
            out string reason)
        {
            record = null;
            reason = null;
            if (state?.dynasty == null || mother == null || trueFather == null)
            {
                reason = "Invalid parents for pregnancy.";
                return false;
            }
            if (!mother.isAlive || !trueFather.isAlive)
            {
                reason = "Both parents must be alive.";
                return false;
            }
            if (mother.gender != Gender.Female)
            {
                reason = "Only a female character can become pregnant.";
                return false;
            }
            if (mother.age < 18 || mother.age > 45)
            {
                reason = $"{mother.firstName} is outside childbearing age (18–45).";
                return false;
            }
            if (GetActivePregnancy(state, mother.charId) != null)
            {
                reason = $"{mother.firstName} is already expecting a child.";
                return false;
            }
            if (mother.childCharIds != null && mother.childCharIds.Count >= MaxChildrenPerMother)
            {
                reason = $"{mother.firstName} already has the maximum number of children.";
                return false;
            }

            if (state.dynasty.pregnancies == null) state.dynasty.pregnancies = new List<PregnancyRecord>();
            int officialFatherId = isAffair
                ? (mother.spouseCharId > 0 ? mother.spouseCharId : -1)
                : trueFather.charId;

            record = new PregnancyRecord
            {
                pregnancyId = state.AllocateId(),
                motherCharId = mother.charId,
                officialFatherCharId = officialFatherId,
                trueFatherCharId = trueFather.charId,
                isAffair = isAffair,
                conceivedDay = state.totalDays,
                daysElapsed = 0,
                gestationDays = GestationDays,
                status = PregnancyStatus.Conceived,
                revealed = false
            };

            state.dynasty.pregnancies.Add(record);
            reason = isAffair
                ? "A quiet affair has taken an unexpected turn."
                : $"{mother.firstName} may soon be with child.";
            return true;
        }

        public static bool TrySpendTimeForChild(
            CampaignState state,
            int actorLordId,
            int targetCharId,
            Random rng,
            out PregnancyRecord pregnancy,
            out string reason)
        {
            pregnancy = null;
            reason = null;
            if (state?.dynasty == null)
            {
                reason = "Dynasty system unavailable.";
                return false;
            }

            DynastyCharacter actor = state.dynasty.GetHouseHead(actorLordId);
            DynastyCharacter target = state.dynasty.GetCharacter(targetCharId);
            if (actor == null || target == null || !actor.isAlive || !target.isAlive)
            {
                reason = "Invalid couple.";
                return false;
            }
            if (actor.charId == target.charId)
            {
                reason = "Cannot spend time with yourself.";
                return false;
            }

            int cooldownLeft = (state.dynasty.lastSpendTimeDay + SpendTimeCooldownDays) - state.totalDays;
            if (actorLordId == state.playerLordId && cooldownLeft > 0)
            {
                reason = $"Available again in {cooldownLeft} days.";
                return false;
            }

            CharacterBond bond = state.dynasty.FindBond(actor.charId, target.charId);
            bool isSpouse = actor.spouseCharId == target.charId && target.spouseCharId == actor.charId;
            bool isLover = bond != null && bond.HasBond(BondType.Lover);
            if (!isSpouse && !isLover)
            {
                reason = "You must be married or lovers to try for a child.";
                return false;
            }
            if (actor.gender == target.gender)
            {
                reason = "Biological conception requires opposite-sex partners.";
                return false;
            }

            DynastyCharacter mother = actor.gender == Gender.Female ? actor : target;
            DynastyCharacter father = actor.gender == Gender.Male ? actor : target;
            if (GetActivePregnancy(state, mother.charId) != null)
            {
                reason = $"{mother.firstName} is already pregnant.";
                return false;
            }
            if (mother.age < 18 || mother.age > 45)
            {
                reason = $"{mother.firstName} is outside childbearing age (18–45).";
                return false;
            }

            if (rng == null) rng = new Random(state.seed + state.totalDays * 31 + actor.charId);
            if (actorLordId == state.playerLordId) state.dynasty.lastSpendTimeDay = state.totalDays;

            BondAndTraitEngine.AdjustBond(state, actor.charId, target.charId, dAffection: 6, dTrust: 4, syncLordRelation: false);

            float chance = ComputeConceptionChance(mother, father, isActiveAttempt: true);
            bool conceived = rng.NextDouble() <= chance;
            if (!conceived)
            {
                reason = $"A tender evening passed with {target.firstName}, but no child was conceived yet ({chance * 100f:0}% chance).";
                return false;
            }

            bool isAffair = !isSpouse;
            if (StartPregnancy(state, mother, father, isAffair, rng, out pregnancy, out _))
            {
                reason = $"Moments shared with {target.firstName} bore fruit — a child is on the way (reveals around day {RevealDay})!";
                return true;
            }
            reason = "Conception failed.";
            return false;
        }

        public static float ComputeConceptionChance(DynastyCharacter mother, DynastyCharacter father, bool isActiveAttempt)
        {
            if (mother == null || father == null) return 0f;
            float baseChance = isActiveAttempt ? 0.36f : 0.14f;
            float fert = (mother.fertility + father.fertility) * 0.5f;
            float chance = baseChance + (fert - 0.5f) * 0.25f;
            if (mother.HasTrait(CharacterTrait.Fertile) || father.HasTrait(CharacterTrait.Fertile)) chance += 0.14f;
            if (mother.HasTrait(CharacterTrait.Lustful) || father.HasTrait(CharacterTrait.Lustful)) chance += 0.06f;
            if (mother.HasTrait(CharacterTrait.Chaste) && father.HasTrait(CharacterTrait.Chaste)) chance *= 0.65f;
            if (mother.HasTrait(CharacterTrait.Barren) || father.HasTrait(CharacterTrait.Barren)) chance = 0.02f;
            return Math.Max(0.01f, Math.Min(0.85f, chance));
        }

        public static void DailyTick(CampaignState state, CongiaWorldBlueprint world, Random rng)
        {
            if (state?.dynasty?.pregnancies == null) return;
            if (rng == null) rng = new Random(state.seed + state.totalDays * 17 + 11);

            for (int i = 0; i < state.dynasty.pregnancies.Count; i++)
            {
                PregnancyRecord p = state.dynasty.pregnancies[i];
                if (p == null || p.status == PregnancyStatus.Delivered || p.status == PregnancyStatus.Miscarried)
                    continue;

                DynastyCharacter mother = state.dynasty.GetCharacter(p.motherCharId);
                if (mother == null || !mother.isAlive)
                {
                    p.status = PregnancyStatus.Miscarried;
                    continue;
                }

                p.daysElapsed++;

                // Reveal around day 60
                if (!p.revealed && p.daysElapsed >= RevealDay)
                {
                    p.revealed = true;
                    p.status = PregnancyStatus.Revealed;
                    int houseLordId = mother.originHouseLordId > 0 ? mother.originHouseLordId : mother.lordId;
                    DynastyCharacter offFather = state.dynasty.GetCharacter(p.officialFatherCharId);
                    string fatherNote = offFather != null ? $"Father presumed: {offFather.FullName}." : "No husband claimed the child.";
                    state.dynasty.AddDrama(state, "Pregnancy", 2,
                        $"{mother.FullName} is expecting a child!",
                        $"{fatherNote} Expected birth in ~{Math.Max(1, p.gestationDays - p.daysElapsed)} days.",
                        mother.charId, offFather?.charId ?? -1, houseLordId);
                }

                // Mid-pregnancy court event around day 125
                if (!p.trimesterEventFired && p.daysElapsed >= 125)
                {
                    p.trimesterEventFired = true;
                    double roll = rng.NextDouble();
                    int houseLordId = mother.originHouseLordId > 0 ? mother.originHouseLordId : mother.lordId;
                    float medPregMult = UniversityPatronageEngine.GetHouseBonuses(state, houseLordId).pregnancyRiskMult;
                    if (roll < 0.04 * medPregMult)
                    {
                        p.status = PregnancyStatus.Miscarried;
                        state.dynasty.AddDrama(state, "Pregnancy", 3,
                            $"Tragedy: {mother.FullName} lost the unborn child.",
                            "The court falls silent in mourning.", mother.charId, -1, houseLordId);
                        continue;
                    }
                    if (roll < 0.50)
                    {
                        state.dynasty.AddDrama(state, "Pregnancy", 1,
                            $"Midwives report {mother.firstName} is thriving.",
                            "Well-wishers send herbs and silk ribbons to court.", mother.charId, -1, houseLordId);
                    }
                }

                // Enter late trimester at day 180 (strict restriction for female player)
                if (p.daysElapsed >= LateTrimesterDay && p.status != PregnancyStatus.LateTrimester)
                {
                    p.status = PregnancyStatus.LateTrimester;
                    p.lateEventFired = true;
                    int houseLordId = mother.originHouseLordId > 0 ? mother.originHouseLordId : mother.lordId;
                    string confinementNote = (mother.lordId == state.playerLordId && mother.gender == Gender.Female)
                        ? " You must rest at court until delivery; field travel and live battle leadership are paused."
                        : " Household preparations begin for the coming birth.";
                    state.dynasty.AddDrama(state, "Pregnancy", 2,
                        $"{mother.FullName} enters the final trimester.",
                        "Midwives advise strict rest." + confinementNote, mother.charId, -1, houseLordId);
                }

                // Delivery at day 270
                if (p.daysElapsed >= p.gestationDays)
                {
                    DeliverChild(state, p, mother, rng);
                }
            }
        }

        private static void DeliverChild(CampaignState state, PregnancyRecord p, DynastyCharacter mother, Random rng)
        {
            DynastyCharacter trueFather = state.dynasty.GetCharacter(p.trueFatherCharId);
            if (trueFather == null)
            {
                p.status = PregnancyStatus.Miscarried;
                return;
            }

            DynastyCharacter child;
            if (p.isAffair)
            {
                bool ok = IntrigueAndSecretsEngine.SpawnAffairChild(
                    state, mother, trueFather, rng, out child, out SecretRecord secret, hideAsLegitimateToSpouse: mother.spouseCharId > 0);
                if (!ok || child == null)
                {
                    p.status = PregnancyStatus.Miscarried;
                    return;
                }
                p.secretId = secret != null ? secret.secretId : -1;
            }
            else
            {
                child = LifecycleAndSuccessionEngine.SpawnLegitimateChild(state, mother, trueFather, rng);
            }

            p.status = PregnancyStatus.Delivered;
            p.newbornCharId = child != null ? child.charId : -1;

            // Mild childbirth complication risk (higher for older mothers)
            double deathRisk = mother.age >= 38 ? 0.06 : 0.025;
            if (mother.lordId == state.playerLordId) deathRisk *= 0.4; // softer on player character
            int motherHouseId = mother.originHouseLordId > 0 ? mother.originHouseLordId : mother.lordId;
            deathRisk *= UniversityPatronageEngine.GetHouseBonuses(state, motherHouseId).pregnancyRiskMult;
            if (rng.NextDouble() < deathRisk)
            {
                LifecycleAndSuccessionEngine.KillCharacter(state, mother, "died in childbirth", rng);
            }
            else if (rng.NextDouble() < 0.08)
            {
                mother.isWounded = true;
                mother.woundedUntilDay = state.totalDays + 30;
            }
        }
    }
}
