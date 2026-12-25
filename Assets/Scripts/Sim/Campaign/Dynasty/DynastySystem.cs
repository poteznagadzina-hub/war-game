using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Top-level coordinator for the Dynasty, Family Tree, Relationships & Court Drama system.
    /// Exposes initialization, daily tick, and spouse fief co-governance helpers used by FiefGovernanceSystem and UI.
    /// </summary>
    public static partial class DynastySystem
    {
        public static void EnsureInitialized(CampaignState state, Random rng = null)
        {
            if (state == null) return;
            if (state.dynasty == null) state.dynasty = new DynastyState();
            if (!state.dynasty.initialized || state.dynasty.characters == null || state.dynasty.characters.Count == 0)
            {
                DynastyInitializer.Initialize(state, rng ?? new Random(state.seed ^ 0x4D9A21));
            }
            else
            {
                state.dynasty.RebuildCaches();
                HouseCouncilAndManorEngine.EnsureManorsInitialized(state, rng);
                UniversityPatronageEngine.EnsureInitialized(state, rng);
            }
        }

        public static void DailyTick(CampaignState state, CongiaWorldBlueprint world, Random rng)
        {
            if (state == null) return;
            EnsureInitialized(state, rng);
            CampaignFeatureFlags flags = CampaignFeatureFlagsRegistry.Get(state);
            PregnancyEngine.DailyTick(state, world, rng);
            UniversityAndTrainingEngine.DailyTick(state, rng);
            CareerAndWorksEngine.DailyTick(state, rng);
            HouseCouncilAndManorEngine.DailyTick(state, rng);
            if (flags.enableUniversities)
                UniversityPatronageEngine.DailyTick(state, world, rng);
            LifecycleAndSuccessionEngine.DailyTick(state, world, rng);
            IntrigueAndSecretsEngine.DailyTick(state, world, rng);
            CaptivitySystem.DailyTick(state, world, rng);
            CourtshipEngine.DailyTick(state, world, rng);
            if (flags.enableTournaments)
                TournamentEngine.DailyTick(state, world, rng);
        }

        public static int GetSpouseLordId(CampaignState state, int lordId)
        {
            return MarriageAndDivorceEngine.GetSpouseLordId(state, lordId);
        }

        public static bool CanManageFief(CampaignState state, int lordId, FiefState fief)
        {
            return MarriageAndDivorceEngine.CanManageFief(state, lordId, fief);
        }

        public static bool IsSpouseFief(CampaignState state, int lordId, FiefState fief)
        {
            if (state == null || fief == null || lordId <= 0) return false;
            if (fief.ownerLordId == lordId) return false;
            return CanManageFief(state, lordId, fief);
        }

        public static List<DynastyCharacter> GetHouseMembers(CampaignState state, int houseLordId)
        {
            var result = new List<DynastyCharacter>();
            if (state?.dynasty?.characters == null || houseLordId <= 0) return result;
            for (int i = 0; i < state.dynasty.characters.Count; i++)
            {
                DynastyCharacter c = state.dynasty.characters[i];
                if (c != null && c.originHouseLordId == houseLordId)
                    result.Add(c);
            }
            return result;
        }
    }
}
