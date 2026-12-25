using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public enum TournamentFlavor
    {
        FeudalJoust = 0,
        NomadicSteppeGames = 1,
        ImperialGrandTrials = 2,
        MerchantCivicGames = 3
    }

    public enum TournamentStatus
    {
        Open = 0,
        InProgress = 1,
        Completed = 2,
        Expired = 3
    }

    public enum PassStance
    {
        Charge = 0, // > Feint (Imperial: Press Argument)
        Feint = 1,  // > Brace (Imperial: Rhetorical Pivot)
        Brace = 2   // > Charge (Imperial: Cite Precedent)
    }

    public enum PassEffort
    {
        Measured = 0, // Safe defense, +1 Momentum
        Commit = 1,   // Spend 2 Momentum for heavy damage
        Flourish = 2  // Riskier defense, boosts Crowd Favor
    }

    public enum PassKind
    {
        Combat = 0,
        TacticsOratory = 1 // Imperial Grand Trials Pass 3
    }

    [Serializable]
    public class TournamentCompetitor
    {
        public int charId = -1;
        public int houseLordId = -1;
        public string displayName = string.Empty;
        public string houseName = string.Empty;
        public bool isPlayerSide;
        public int seed;
        public int martial = 3;
        public int valor = 3;
        public int diplomacy = 3;
        public int stewardship = 3;
        public int intrigue = 3;
        public float gearBonus; // 0..0.06f extra sweet-spot width
        public float totalCrowdFavor;
    }

    [Serializable]
    public class TournamentBout
    {
        public int boutId;
        public int roundIndex; // 0 = Quarterfinal, 1 = Semifinal, 2 = Final
        public int slotIndex;
        public int compAId = -1;
        public int compBId = -1;
        public int winnerCharId = -1;
        public bool completed;
        public bool involvesPlayer;
        public string summary = string.Empty;
    }

    [Serializable]
    public class PassResolutionResult
    {
        public int passNumber;
        public PassKind passKind;
        public PassStance playerStance;
        public PassEffort playerEffort;
        public PassStance aiStance;
        public PassEffort aiEffort;
        public float timingValue;     // 0..1
        public string timingGrade = string.Empty; // Perfect, Good, Glancing, Fumble
        public string stanceOutcome = string.Empty; // Counter, Neutral, Countered
        public float playerDamageDealt;
        public float aiDamageDealt;
        public float playerPoiseAfter;
        public float aiPoiseAfter;
        public int playerMomentumAfter;
        public int aiMomentumAfter;
        public float playerCrowdFavorAfter;
        public float aiCrowdFavorAfter;
        public int passWinnerCharId = -1;
        public string narrative = string.Empty;
    }

    /// <summary>
    /// Serializable Best-of-3 Pass-of-Arms mini-game session state.
    /// Zero betting/gambling state exists anywhere in this model.
    /// </summary>
    [Serializable]
    public class PassOfArmsSession
    {
        public int tournamentId;
        public int boutId;
        public TournamentFlavor flavor;
        public int playerCharId = -1;
        public int aiCharId = -1;
        public string playerName = string.Empty;
        public string aiName = string.Empty;

        public int passNumber = 1; // 1..3
        public int playerPassWins;
        public int aiPassWins;
        public PassKind currentPassKind = PassKind.Combat;

        public float playerPoise = 100f;
        public float playerMaxPoise = 100f;
        public float aiPoise = 100f;
        public float aiMaxPoise = 100f;
        public int playerMomentum = 1; // 0..3
        public int aiMomentum = 1;     // 0..3
        public float playerCrowdFavor = 20f; // 0..100
        public float aiCrowdFavor = 20f;     // 0..100

        // Current telegraph/tell rolled for the upcoming pass
        public bool telegraphReady;
        public PassStance aiIntentStance;
        public PassEffort aiIntentEffort;
        public bool telegraphIsAccurate;
        public PassStance revealedStance;
        public string telegraphText = string.Empty;

        // UI timing bar configuration for current pass
        public float sweetSpotCenter = 0.50f;
        public float sweetSpotHalfWidth = 0.14f;
        public float needleSpeed = 1.0f; // 1.45f for Nomadic Steppe Games

        public bool isComplete;
        public int winnerCharId = -1;
        public string lastPassSummary = string.Empty;
        public List<PassResolutionResult> history = new List<PassResolutionResult>();

        public void EnsureLists()
        {
            if (history == null) history = new List<PassResolutionResult>();
        }
    }

    [Serializable]
    public class TournamentState
    {
        public int tournamentId;
        public string title = string.Empty;
        public TournamentFlavor flavor;
        public int hostKingdomId = -1;
        public int hostFiefId = -1;
        public string hostCityName = string.Empty;
        public int openedDay;
        public int closesDay;
        public string seasonLabel = string.Empty;
        public TournamentStatus status = TournamentStatus.Open;

        // Flat entry fee & fixed prize pool ONLY (NO betting)
        public float entryFeeGold = 50f;
        public float prizePoolGold = 260f;
        public float baseRenownReward = 18f;
        public float merchantSponsorBonusGold;
        public float championInfluenceBonus;
        public float championMeritBonus;

        public int enteredCharId = -1;
        public int enteredHouseLordId = -1;
        public bool playerEntered;
        public bool entryFeePaid;

        public int championCharId = -1;
        public string championName = string.Empty;
        public bool victoryDedicated;
        public int dedicatedProspectCharId = -1;

        public List<TournamentCompetitor> competitors = new List<TournamentCompetitor>();
        public List<TournamentBout> bouts = new List<TournamentBout>();
        public bool hasActiveBoutSession;
        public PassOfArmsSession activeBoutSession = new PassOfArmsSession();

        public void EnsureLists()
        {
            if (competitors == null) competitors = new List<TournamentCompetitor>();
            if (bouts == null) bouts = new List<TournamentBout>();
            if (activeBoutSession == null) activeBoutSession = new PassOfArmsSession();
            activeBoutSession.EnsureLists();
        }

        public TournamentCompetitor GetCompetitor(int charId)
        {
            if (competitors == null) return null;
            for (int i = 0; i < competitors.Count; i++)
            {
                if (competitors[i] != null && competitors[i].charId == charId)
                    return competitors[i];
            }
            return null;
        }
    }

    [Serializable]
    public class TournamentHistoryRecord
    {
        public int tournamentId;
        public string title = string.Empty;
        public TournamentFlavor flavor;
        public string hostCityName = string.Empty;
        public int completedDay;
        public string dateString = string.Empty;
        public int championCharId = -1;
        public string championName = string.Empty;
        public float prizeAwardedGold;
        public float sponsorBonusGold;
        public bool playerWon;
        public bool dedicatedToProspect;
    }
}
