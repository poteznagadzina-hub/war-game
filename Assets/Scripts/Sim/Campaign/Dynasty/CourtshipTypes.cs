using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public enum CourtshipStatus
    {
        Active = 0,
        Married = 1,
        Eloped = 2,
        Ended = 3
    }

    /// <summary>
    /// Flat JsonUtility-compatible record for an AI rival suitor competing for a prospect's House Approval.
    /// </summary>
    [Serializable]
    public class RivalSuitorState
    {
        public int rivalCharId = -1;
        public int rivalHouseLordId = -1;
        public string rivalName = string.Empty;
        public string rivalHouseName = string.Empty;
        public float rivalHouseApproval = 35f; // 0..100
        public bool withdrawn;
        public bool duelChallenged;
        public string withdrawnReason = string.Empty;
        public int lastActionDay = -999;
    }

    /// <summary>
    /// Active or historical courtship track separating Personal Affection (the noble)
    /// from House Approval (their family / head of house).
    /// </summary>
    [Serializable]
    public class ActiveCourtshipRecord
    {
        public int courtshipId;
        public int suitorCharId = -1;
        public int suitorHouseLordId = -1;
        public int prospectCharId = -1;
        public int prospectHouseLordId = -1;
        public float personalAffection = 20f; // 0..100
        public float houseApproval = 20f;     // 0..100
        public int startedDay;
        public int lastGiftDay = -999;
        public int giftsGiven;
        public int tournamentDedications;
        public bool rivalAlertSent;
        public CourtshipStatus status = CourtshipStatus.Active;
        public string endReason = string.Empty;
        public List<RivalSuitorState> rivals = new List<RivalSuitorState>();

        public void EnsureLists()
        {
            if (rivals == null) rivals = new List<RivalSuitorState>();
        }

        public bool CanElope =>
            status == CourtshipStatus.Active &&
            personalAffection >= 100f &&
            houseApproval < CourtshipEngine.ElopeMaxHouseApproval;
    }

    /// <summary>
    /// Links a CampaignBattleBridge ClanDuel encounter to a non-lethal First-Blood Rival Suitor Duel
    /// without adding fields to CampaignState.cs / PendingEncounter.
    /// </summary>
    [Serializable]
    public class PendingRivalDuelRecord
    {
        public int encounterId;
        public int courtshipId;
        public int challengerCharId = -1;
        public int challengerHouseLordId = -1;
        public int rivalCharId = -1;
        public int rivalHouseLordId = -1;
        public int prospectCharId = -1;
        public int venueFiefId = -1;
        public bool resolved;
        public bool challengerWon;
        public string outcomeSummary = string.Empty;
    }

    /// <summary>
    /// Lightweight preview of a Luxury trade good stored in player army cargo or an owned fief warehouse.
    /// </summary>
    [Serializable]
    public class LuxuryGiftOption
    {
        public int goodId;
        public string goodName = string.Empty;
        public float availableQty;
        public float baseValue;
        public bool fromArmyCargo;
        public int sourceFiefId = -1;
        public string sourceLabel = string.Empty;
        public float estimatedAffectionGain;
        public float estimatedHouseApprovalGain;
        public bool isContraband;
    }

    /// <summary>
    /// Flat toast entry queued by CourtshipEngine / TournamentEngine and drained by CampaignSimulation.
    /// </summary>
    [Serializable]
    public class CourtToastEntry
    {
        public string message = string.Empty;
        public int fiefId = -1;
    }
}
