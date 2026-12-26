using System;

namespace WarGame.Campaign
{
    public enum BattleOddsBand
    {
        Desperate = 0,
        Risky = 1,
        Even = 2,
        Favorable = 3,
        Decisive = 4
    }

    /// <summary>
    /// Honest pure-Sim pre-battle forecast computed from the exact same effective combat power
    /// helpers as CampaignBattleBridge.AutoResolve (never reads shrouded off-map reinforcements).
    /// </summary>
    [Serializable]
    public class BattleForecast
    {
        public BattleContextKind contextKind = BattleContextKind.FieldBattle;
        public float playerPower;
        public float enemyPower;
        public float playerShare; // 0..1
        public BattleOddsBand oddsBand;
        public int estLossMinPct;
        public int estLossMaxPct;
        public bool isNonLethalDuel;
        public float fortificationBonusPct;
        public float skillBonusPct;

        public string BandLabel => BattleForecastEstimator.GetBandLabel(oddsBand);
        public string BandColorHex => BattleForecastEstimator.GetBandColorHex(oddsBand);
        public string LossRangeText => isNonLethalDuel
            ? "Est. Losses: Non-Lethal"
            : $"Est. Losses: {estLossMinPct}%–{estLossMaxPct}%";
    }

    public static class BattleForecastEstimator
    {
        public const float DecisiveThreshold = 0.70f;
        public const float FavorableThreshold = 0.56f;
        public const float EvenThreshold = 0.44f;
        public const float RiskyThreshold = 0.30f;

        /// <summary>
        /// Computes a deterministic side-by-side strength estimate, Win Odds band, and casualty range
        /// strictly from the visible CampaignBattleContext forces and player SkillTreeStore.
        /// </summary>
        public static BattleForecast Estimate(CampaignBattleContext ctx, SkillTreeStore skills = null)
        {
            if (ctx == null)
                throw new ArgumentNullException(nameof(ctx));

            float playerRawPower = CampaignBattleBridge.ComputePresetCombatPower(
                ctx.playerPreset, ctx.playerSquadHpRatios, ctx.playerSquadOriginBonuses, ctx.playerSquadRegiments,
                ctx.playerCommanderHpRatio, ctx.terrainConfig, ctx.kind);
            float enemyRawPower = CampaignBattleBridge.ComputePresetCombatPower(
                ctx.enemyPreset, ctx.enemySquadHpRatios, ctx.enemySquadOriginBonuses, ctx.enemySquadRegiments,
                ctx.enemyCommanderHpRatio, ctx.terrainConfig, ctx.kind);

            float skillBonusPct = CampaignBattleBridge.ComputeSkillPowerBonusPct(skills);
            float fortBonus = Clamp(ctx.defenderFortificationBonus, 0f, 0.35f);

            float pMartial = ctx.playerMartialPowerMult > 0.1f ? ctx.playerMartialPowerMult : 1f;
            float eMartial = ctx.enemyMartialPowerMult > 0.1f ? ctx.enemyMartialPowerMult : 1f;

            float playerEffPower = playerRawPower * (1f + skillBonusPct + ctx.playerValorCommanderBonusPct) * pMartial;
            float enemyEffPower = enemyRawPower * (1f + ctx.enemyValorCommanderBonusPct) * eMartial;

            if (ctx.contextKind == BattleContextKind.SiegeAssault || ctx.kind == EncounterKind.SiegeAssault)
            {
                if (ctx.playerIsAttacker)
                    enemyEffPower *= (1f + fortBonus);
                else
                    playerEffPower *= (1f + fortBonus);
            }
            else if (fortBonus > 0.001f)
            {
                // Bandit hideout assaults also carry a defender fortification bonus.
                if (ctx.playerIsAttacker)
                    enemyEffPower *= (1f + fortBonus);
                else
                    playerEffPower *= (1f + fortBonus);
            }

            float totalPower = Math.Max(1f, playerEffPower + enemyEffPower);
            float playerShare = Clamp01(playerEffPower / totalPower);
            BattleOddsBand band = ClassifyBand(playerShare);

            bool isNonLethal = ctx.isNonLethalFirstBloodDuel || ctx.contextKind == BattleContextKind.RivalDuel;
            int minLoss = 0;
            int maxLoss = 0;
            if (!isNonLethal)
            {
                float ratio = playerEffPower / Math.Max(1f, enemyEffPower);
                ComputeCasualtyRange(ratio, out minLoss, out maxLoss);
            }

            return new BattleForecast
            {
                contextKind = ctx.contextKind,
                playerPower = playerEffPower,
                enemyPower = enemyEffPower,
                playerShare = playerShare,
                oddsBand = band,
                estLossMinPct = minLoss,
                estLossMaxPct = maxLoss,
                isNonLethalDuel = isNonLethal,
                fortificationBonusPct = fortBonus,
                skillBonusPct = skillBonusPct
            };
        }

        public static BattleOddsBand ClassifyBand(float playerShare)
        {
            if (playerShare >= DecisiveThreshold) return BattleOddsBand.Decisive;
            if (playerShare >= FavorableThreshold) return BattleOddsBand.Favorable;
            if (playerShare >= EvenThreshold) return BattleOddsBand.Even;
            if (playerShare >= RiskyThreshold) return BattleOddsBand.Risky;
            return BattleOddsBand.Desperate;
        }

        public static string GetBandLabel(BattleOddsBand band)
        {
            switch (band)
            {
                case BattleOddsBand.Decisive: return "Decisive";
                case BattleOddsBand.Favorable: return "Favorable";
                case BattleOddsBand.Even: return "Even";
                case BattleOddsBand.Risky: return "Risky";
                default: return "Desperate";
            }
        }

        public static string GetBandColorHex(BattleOddsBand band)
        {
            switch (band)
            {
                case BattleOddsBand.Decisive: return "#62E07A";
                case BattleOddsBand.Favorable: return "#8CD97A";
                case BattleOddsBand.Even: return "#E8C257";
                case BattleOddsBand.Risky: return "#F08848";
                default: return "#F05A4A";
            }
        }

        private static void ComputeCasualtyRange(float ratio, out int minPct, out int maxPct)
        {
            // Sample AutoResolve's exact winner/loser loss curves across its +/-10% tactical roll.
            float lowRate = EstimateLossForRoll(ratio * 1.10f);
            float highRate = EstimateLossForRoll(ratio * 0.90f);
            float midRate = EstimateLossForRoll(ratio);

            float lo = Math.Min(lowRate, midRate - 0.05f);
            float hi = Math.Max(highRate, midRate + 0.05f);

            // Round gently to 5% steps for crisp, readable onboarding expectations.
            minPct = ClampInt((int)(Math.Floor((lo * 100f) / 5f) * 5f), 5, 90);
            maxPct = ClampInt((int)(Math.Ceiling((hi * 100f) / 5f) * 5f), minPct + 5, 95);
        }

        private static float EstimateLossForRoll(float rolledRatio)
        {
            if (rolledRatio >= 1.0f)
            {
                float dom = Math.Max(1.0f, rolledRatio);
                return Clamp(0.50f / (float)Math.Pow(dom, 0.85), 0.06f, 0.56f);
            }
            else
            {
                float dom = 1.0f / Math.Max(0.08f, rolledRatio);
                return Clamp(0.56f + (dom - 1f) * 0.22f, 0.56f, 0.95f);
            }
        }

        private static float Clamp(float v, float min, float max) => v < min ? min : (v > max ? max : v);
        private static float Clamp01(float v) => Clamp(v, 0f, 1f);
        private static int ClampInt(int v, int min, int max) => v < min ? min : (v > max ? max : v);
    }
}
