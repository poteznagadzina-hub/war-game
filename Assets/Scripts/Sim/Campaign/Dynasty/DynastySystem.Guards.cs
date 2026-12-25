using System;

namespace WarGame.Campaign
{
    public static partial class DynastySystem
    {
        /// <summary>
        /// Shared unavailability guard for Tournaments, Court Balls, Rival Duels, and battle leadership.
        /// Blocks characters who are dead, imprisoned (Regency), in late-trimester pregnancy, or (optionally) wounded.
        /// </summary>
        public static bool IsCharacterUnavailable(
            CampaignState state,
            int charId,
            out string reason,
            bool includeWounded = true)
        {
            reason = null;
            if (state?.dynasty == null || charId <= 0)
            {
                reason = "Character unavailable.";
                return true;
            }

            DynastyCharacter ch = state.dynasty.GetCharacter(charId);
            if (ch == null || !ch.isAlive)
            {
                reason = "Character is deceased or missing.";
                return true;
            }

            if (CaptivitySystem.IsCharacterImprisoned(state, charId))
            {
                reason = $"{ch.firstName} is imprisoned under Regency and unavailable.";
                return true;
            }

            PregnancyRecord preg = PregnancyEngine.GetActivePregnancy(state, charId);
            if (preg != null && preg.status == PregnancyStatus.LateTrimester)
            {
                int daysLeft = Math.Max(0, preg.gestationDays - preg.daysElapsed);
                reason = $"{ch.firstName} is in late-trimester pregnancy (~{daysLeft}d remaining) and confined to court.";
                return true;
            }

            if (includeWounded && ch.isWounded)
            {
                reason = $"{ch.firstName} is wounded and recovering.";
                return true;
            }

            return false;
        }

        public static bool IsCharacterUnavailable(CampaignState state, int charId, bool includeWounded = true)
        {
            return IsCharacterUnavailable(state, charId, out _, includeWounded);
        }

        /// <summary>
        /// Atomically strips a character from all active roles on capture, death, or hostage transfer:
        /// War Companions, House Council seats, University Dean/Faculty chairs, active Tournament brackets,
        /// and optionally field army command.
        /// </summary>
        public static void ClearCharacterActiveRoles(
            CampaignState state,
            int charId,
            bool stripArmyCommand = false,
            int lordIdOverride = -1)
        {
            if (state?.dynasty == null || charId <= 0) return;

            DynastyCharacter ch = state.dynasty.GetCharacter(charId);
            if (ch != null)
            {
                if (ch.isWarCompanion)
                    ch.isWarCompanion = false;

                if (ch.isCouncilMember)
                    HouseCouncilAndManorEngine.DismissCouncilMember(state, ch.councilHouseLordId, charId);

                if (stripArmyCommand)
                {
                    int targetLordId = lordIdOverride > 0 ? lordIdOverride : ch.lordId;
                    if (targetLordId > 0)
                        CaptivitySystem.StripCommanderFromArmy(state, targetLordId);
                }
            }

            // Always run collection-based cleanups even if character record is missing
            UniversityPatronageEngine.RemoveCharacterFromAllFaculty(state, charId);
            TournamentEngine.WithdrawCharacterFromActiveTournaments(state, charId);
            state.dynasty.InvalidateCaches();
        }
    }
}
