using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Flat JsonUtility-compatible record for an active or historical noble prisoner / truce hostage.
    /// </summary>
    [Serializable]
    public class CaptivityRecord
    {
        public int recordId;
        public int captiveCharId = -1;
        public int captiveOriginHouseLordId = -1;
        public int captiveKingdomId = -1;

        public int captorHouseLordId = -1;
        public int captorKingdomId = -1;
        public int holdingFiefId = -1;

        public PrisonerCustodyMode custodyMode = PrisonerCustodyMode.Dungeon;
        public float health = 100f; // 0..100
        public int capturedDay;
        public int releasedDay = -1;
        public string capturedLocationName = string.Empty;

        public bool isHostageWard;
        public int trucePartnerKingdomId = -1;
        public int truceExpiresOnDay = -1;

        public int lastEscapeAttemptDay = -999;
        public int failedEscapeAttempts;
        public bool wasLordCommander;
        public bool wasWarCompanion;
        public bool isActive = true;
    }

    /// <summary>
    /// Promissory debt IOU used for ransom loans or broke-AI ransom counter-offers.
    /// </summary>
    [Serializable]
    public class CaptivityDebtIou
    {
        public int iouId;
        public int debtorLordId = -1;
        public int creditorLordId = -1; // -1 for Crown/Merchant Guild loan
        public int debtorKingdomId = -1;
        public int creditorKingdomId = -1;
        public float remainingAmount;
        public float dailyInstallment;
        public int createdDay;
        public int captiveCharId = -1;
        public string description = string.Empty;
        public bool isActive = true;
    }

    /// <summary>
    /// Blood Feud triggered by prisoner execution or dungeon death.
    /// </summary>
    [Serializable]
    public class BloodFeudRecord
    {
        public int feudId;
        public int aggrievedHouseLordId = -1;
        public int targetHouseLordId = -1;
        public int aggrievedKingdomId = -1;
        public int targetKingdomId = -1;
        public int victimCharId = -1;
        public int startedDay;
        public string reason = string.Empty;
        public bool isActive = true;

        public bool InvolvesHouse(int lordId) => aggrievedHouseLordId == lordId || targetHouseLordId == lordId;
        public bool MatchesHouses(int lordA, int lordB) =>
            (aggrievedHouseLordId == lordA && targetHouseLordId == lordB) ||
            (aggrievedHouseLordId == lordB && targetHouseLordId == lordA);
    }

    /// <summary>
    /// Peace treaty captivity/hostage clause stored on DynastyState so PeaceTreatyDraft (in CampaignState.cs) stays untouched.
    /// </summary>
    [Serializable]
    public class PeaceTreatyCaptivityClause
    {
        public int warId;
        public int proposerKingdomId = -1;
        public int targetKingdomId = -1;
        public int demandedHostageCharId = -1;
        public bool exchangeAllWarPrisoners;
    }

    /// <summary>
    /// Runtime counter-offer option generated when a target house cannot afford full uncia ransom.
    /// </summary>
    [Serializable]
    public class RansomCounterOfferOption
    {
        public RansomCounterOfferKind kind;
        public int swapCaptiveCharId = -1;
        public float iouAmount;
        public int tariffWaiverDays;
        public int cededFiefId = -1;
        public string label = string.Empty;
        public string description = string.Empty;
    }

    [Serializable]
    public class RansomOfferEvaluation
    {
        public int captiveCharId = -1;
        public int payerLordId = -1;
        public float fullRansomCost;
        public bool canPayFullGold;
        public List<RansomCounterOfferOption> counterOffers = new List<RansomCounterOfferOption>();
    }
}
