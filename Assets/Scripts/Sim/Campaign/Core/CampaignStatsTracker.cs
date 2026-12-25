using System;
using System.Runtime.CompilerServices;

namespace WarGame.Campaign
{
    /// <summary>
    /// Flat JsonUtility-compatible telemetry buckets for Grand Ledger cashflow, military, and chronicle parity.
    /// Attached to CampaignState via ConditionalWeakTable and serialized as a root JSON side-car
    /// so CampaignState.cs remains untouched.
    /// </summary>
    [Serializable]
    public class CampaignStatsData
    {
        // Cashflow buckets
        public float ransomIncome;
        public float ransomExpense;
        public float tournamentPrizes;
        public float tournamentFees;
        public float banditBounties;
        public float universityTuition;
        public float universityGrants;
        public float tradeProfit;

        // Military buckets
        public int battlesWon;
        public int battlesLost;
        public int noblesCaptured;
        public int noblesLost;
        public int banditsCleared;
        public int veteranPromotions;
        public int fallenRegiments;

        public float TotalTrackedIncome =>
            ransomIncome + tournamentPrizes + banditBounties + universityTuition + tradeProfit;

        public float TotalTrackedExpense =>
            ransomExpense + tournamentFees + universityGrants;
    }

    public static class CampaignStatsTracker
    {
        private static readonly ConditionalWeakTable<CampaignState, CampaignStatsData> Table =
            new ConditionalWeakTable<CampaignState, CampaignStatsData>();

        public static CampaignStatsData GetOrCreate(CampaignState state)
        {
            if (state == null) return new CampaignStatsData();
            return Table.GetValue(state, _ => new CampaignStatsData());
        }

        public static bool TryGet(CampaignState state, out CampaignStatsData stats)
        {
            stats = null;
            if (state == null) return false;
            return Table.TryGetValue(state, out stats) && stats != null;
        }

        public static void Attach(CampaignState state, CampaignStatsData data)
        {
            if (state == null) return;
            Table.Remove(state);
            Table.Add(state, data ?? new CampaignStatsData());
        }

        public static void RecordRansomIncome(CampaignState state, float amount, string note = null, int fiefId = -1)
        {
            if (state == null || amount <= 0f) return;
            GetOrCreate(state).ransomIncome += amount;
            if (!string.IsNullOrEmpty(note)) state.AddLog("Captivity", note, fiefId);
        }

        public static void RecordRansomExpense(CampaignState state, float amount, string note = null, int fiefId = -1)
        {
            if (state == null || amount <= 0f) return;
            GetOrCreate(state).ransomExpense += amount;
            if (!string.IsNullOrEmpty(note)) state.AddLog("Captivity", note, fiefId);
        }

        public static void RecordTournamentFee(CampaignState state, float amount, string note = null, int fiefId = -1)
        {
            if (state == null || amount <= 0f) return;
            GetOrCreate(state).tournamentFees += amount;
            if (!string.IsNullOrEmpty(note)) state.AddLog("Economy", note, fiefId);
        }

        public static void RecordTournamentPrize(CampaignState state, float amount, string note = null, int fiefId = -1)
        {
            if (state == null || amount <= 0f) return;
            GetOrCreate(state).tournamentPrizes += amount;
            if (!string.IsNullOrEmpty(note)) state.AddLog("Economy", note, fiefId);
        }

        public static void RecordBanditBounty(CampaignState state, float amount, bool clearedBand = true, string note = null, int fiefId = -1)
        {
            if (state == null) return;
            CampaignStatsData s = GetOrCreate(state);
            if (amount > 0f) s.banditBounties += amount;
            if (clearedBand) s.banditsCleared++;
            if (!string.IsNullOrEmpty(note)) state.AddLog("Bandit", note, fiefId);
        }

        public static void RecordUniversityTuition(CampaignState state, float amount, string note = null, int fiefId = -1)
        {
            if (state == null || amount <= 0f) return;
            GetOrCreate(state).universityTuition += amount;
            if (!string.IsNullOrEmpty(note)) state.AddLog("Economy", note, fiefId);
        }

        public static void RecordUniversityGrant(CampaignState state, float amount, string note = null, int fiefId = -1)
        {
            if (state == null || amount <= 0f) return;
            GetOrCreate(state).universityGrants += amount;
            if (!string.IsNullOrEmpty(note)) state.AddLog("Economy", note, fiefId);
        }

        public static void RecordTradeProfit(CampaignState state, float amount)
        {
            if (state == null || amount <= 0f) return;
            GetOrCreate(state).tradeProfit += amount;
        }

        public static void RecordBattleOutcome(CampaignState state, bool playerWon, string note = null, int fiefId = -1)
        {
            if (state == null) return;
            CampaignStatsData s = GetOrCreate(state);
            if (playerWon) s.battlesWon++;
            else s.battlesLost++;
            if (!string.IsNullOrEmpty(note)) state.AddLog("Battle", note, fiefId);
        }

        public static void RecordNobleCapture(CampaignState state, bool playerSideCaptured, string note = null, int fiefId = -1)
        {
            if (state == null) return;
            CampaignStatsData s = GetOrCreate(state);
            if (playerSideCaptured) s.noblesLost++;
            else s.noblesCaptured++;
            if (!string.IsNullOrEmpty(note)) state.AddLog("Captivity", note, fiefId);
        }

        public static void RecordVeteranPromotion(CampaignState state, string note = null, int fiefId = -1)
        {
            if (state == null) return;
            GetOrCreate(state).veteranPromotions++;
            if (!string.IsNullOrEmpty(note)) state.AddLog("Military", note, fiefId);
        }

        public static void RecordFallenRegiment(CampaignState state, string note = null, int fiefId = -1)
        {
            if (state == null) return;
            GetOrCreate(state).fallenRegiments++;
            if (!string.IsNullOrEmpty(note)) state.AddLog("Military", note, fiefId);
        }
    }
}
