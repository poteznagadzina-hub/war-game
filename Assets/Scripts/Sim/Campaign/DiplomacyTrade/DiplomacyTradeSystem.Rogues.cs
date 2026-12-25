using System;

namespace WarGame.Campaign
{
    public static partial class DiplomacyTradeSystem
    {
        /// <summary>
        /// Automatically grants a territorial lord/kingdom clear reward (no fief bounty UI)
        /// when the player clears a bandit band, deserter company, smuggler ring, or wilderness hideout.
        /// Returns a concise human-readable callout message for toasts &amp; chronicle logs.
        /// </summary>
        public static string ApplyRogueClearTerritoryReward(
            CampaignState state,
            CongiaWorldBlueprint world,
            int fiefId,
            RogueBandKind kind,
            bool isHideoutAssault,
            int tierLevel,
            bool arrestedSmugglers,
            out int rewardLordId,
            out int rewardKingdomId,
            out string rewardLordName,
            out int unciaReward,
            out int relationGain,
            out float renownGain)
        {
            rewardLordId = -1;
            rewardKingdomId = -1;
            rewardLordName = string.Empty;
            unciaReward = 0;
            relationGain = 0;
            renownGain = 0f;

            LordState player = state?.GetPlayerLord();
            if (player == null) return string.Empty;

            FiefState fief = fiefId > 0 ? state.GetFief(fiefId) : null;
            int territoryKingdomId = fief != null ? fief.EffectiveControllerKingdomId : player.kingdomId;
            KingdomState tKingdom = state.GetKingdom(territoryKingdomId);
            LordState tLord = fief != null ? state.GetLord(fief.ownerLordId) : null;
            if (tLord == null && tKingdom != null)
                tLord = state.GetLord(tKingdom.rulerLordId);

            rewardKingdomId = territoryKingdomId;
            if (tLord != null)
            {
                rewardLordId = tLord.id;
                rewardLordName = tLord.name;
            }
            else if (tKingdom != null)
            {
                rewardLordName = tKingdom.name;
            }

            if (isHideoutAssault)
            {
                unciaReward = 75 + tierLevel * 35;
                relationGain = 10 + tierLevel * 3;
                renownGain = 6f + tierLevel * 2.5f;
            }
            else if (kind == RogueBandKind.WarDeserters)
            {
                unciaReward = 50 + tierLevel * 35;
                relationGain = 7 + tierLevel * 3;
                renownGain = 4.5f + tierLevel * 2.5f;
            }
            else if (kind == RogueBandKind.Smugglers)
            {
                if (arrestedSmugglers)
                {
                    unciaReward = 80 + tierLevel * 25;
                    relationGain = 12;
                    renownGain = 5.5f;
                }
                else
                {
                    unciaReward = 25;
                    relationGain = 3;
                    renownGain = 2.0f;
                }
            }
            else
            {
                unciaReward = 35 + tierLevel * 15;
                relationGain = 6 + tierLevel * 2;
                renownGain = 3.0f + tierLevel * 1.0f;
            }

            player.gold += unciaReward;
            player.renown += renownGain;

            if (tLord != null && tLord.id != player.id)
            {
                AdjustLordRelation(player, tLord, relationGain);
            }
            else if (tLord != null && tLord.id == player.id && fief != null)
            {
                // Clearing threats inside your own demesne boosts local loyalty instead
                fief.loyalty = Math.Min(100f, fief.loyalty + Math.Max(2f, relationGain * 0.4f));
            }

            if (tKingdom != null && tKingdom.id != player.kingdomId)
            {
                KingdomState pKingdom = state.GetKingdom(player.kingdomId);
                if (pKingdom != null)
                {
                    AdjustKingdomOpinion(tKingdom, pKingdom.id, Math.Max(1, relationGain / 3));
                    AdjustKingdomOpinion(pKingdom, tKingdom.id, Math.Max(1, relationGain / 3));
                }
            }

            CongiaFiefDef fDef = world != null && fiefId > 0 ? world.GetFief(fiefId) : null;
            string fName = fDef != null ? fDef.DisplayName : "the frontier";
            string beneficiary = !string.IsNullOrEmpty(rewardLordName) ? rewardLordName : "local authorities";
            string note = $"Territory reward from {beneficiary} ({fName}): +{unciaReward} uncia, +{relationGain} rel, +{renownGain:0.#} Renown.";
            return note;
        }

        /// <summary>
        /// Rolls discovery risk after the player accepts a Smuggler bribe.
        /// If exposed, applies relation &amp; Renown penalties with the local lord/realm and returns true.
        /// </summary>
        public static bool ApplySmugglerBribeDiscoveryRoll(
            CampaignState state,
            CongiaWorldBlueprint world,
            int fiefId,
            float discoveryChance,
            Random rng,
            out int penaltyLordId,
            out string penaltyLordName,
            out int relationPenalty,
            out float renownPenalty)
        {
            penaltyLordId = -1;
            penaltyLordName = string.Empty;
            relationPenalty = 0;
            renownPenalty = 0f;

            LordState player = state?.GetPlayerLord();
            if (player == null) return false;

            float clampedChance = ClampFloat(discoveryChance, 0.05f, 0.95f);
            double roll = rng != null ? rng.NextDouble() : 0.99;
            if (roll >= clampedChance) return false;

            FiefState fief = fiefId > 0 ? state.GetFief(fiefId) : null;
            int kingdomId = fief != null ? fief.EffectiveControllerKingdomId : player.kingdomId;
            KingdomState tKingdom = state.GetKingdom(kingdomId);
            LordState tLord = fief != null ? state.GetLord(fief.ownerLordId) : null;
            if (tLord == null || tLord.id == player.id)
            {
                if (tKingdom != null && tKingdom.rulerLordId > 0 && tKingdom.rulerLordId != player.id)
                    tLord = state.GetLord(tKingdom.rulerLordId);
            }

            relationPenalty = 16;
            renownPenalty = 5.0f;

            if (tLord != null && tLord.id != player.id)
            {
                penaltyLordId = tLord.id;
                penaltyLordName = tLord.name;
                AdjustLordRelation(player, tLord, -relationPenalty);
            }
            else if (tKingdom != null)
            {
                penaltyLordName = tKingdom.name;
            }

            if (tKingdom != null && tKingdom.id != player.kingdomId)
            {
                KingdomState pKingdom = state.GetKingdom(player.kingdomId);
                if (pKingdom != null)
                    AdjustKingdomOpinion(tKingdom, pKingdom.id, -6);
            }

            player.renown = Math.Max(0f, player.renown - renownPenalty);

            CongiaFiefDef fDef = world != null && fiefId > 0 ? world.GetFief(fiefId) : null;
            string fName = fDef != null ? fDef.DisplayName : "the border";
            string accuser = !string.IsNullOrEmpty(penaltyLordName) ? penaltyLordName : "the realm";
            state.AddLog("Scandal",
                $"Smuggler bribe exposed at {fName}! {accuser} condemned you (-{relationPenalty} rel, -{renownPenalty:0.#} Renown).",
                fiefId);
            return true;
        }

        private static void AdjustLordRelation(LordState a, LordState b, int delta)
        {
            if (a == null || b == null || a.id == b.id || delta == 0) return;
            int nextA = ClampInt(a.GetRelation(b.id) + delta, -100, 100);
            int nextB = ClampInt(b.GetRelation(a.id) + delta, -100, 100);
            a.SetRelation(b.id, nextA);
            b.SetRelation(a.id, nextB);
        }

        private static void AdjustKingdomOpinion(KingdomState k, int targetKingdomId, int delta)
        {
            if (k == null || targetKingdomId <= 0 || k.id == targetKingdomId || delta == 0) return;
            KingdomRelationEntry rel = k.GetRelation(targetKingdomId);
            if (rel != null)
                rel.opinion = ClampInt(rel.opinion + delta, -100, 100);
        }

        private static int ClampInt(int v, int min, int max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }
    }
}
