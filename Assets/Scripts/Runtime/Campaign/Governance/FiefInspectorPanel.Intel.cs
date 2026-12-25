using System;
using UnityEngine;

namespace WarGame.Campaign
{
    public partial class FiefInspectorPanel
    {
        private static bool IsFiefOwnedOrAllied(CampaignState state, FiefState fief, LordState player)
        {
            if (state == null || fief == null || player == null) return true;
            if (fief.ownerLordId == player.id) return true;
            if (fief.EffectiveControllerKingdomId == player.kingdomId) return true;
            return DiplomacyTradeSystem.AreVisionAllied(state, player.kingdomId, fief.EffectiveControllerKingdomId);
        }

        private static string FormatGarrisonReadout(
            CampaignState state,
            FiefState fief,
            LordState player,
            out float fillRatio,
            out string stalenessBadge)
        {
            int maxGar = Math.Max(1, fief.maxGarrison > 0 ? fief.maxGarrison : BuildingDatabase.ComputeFiefMaxGarrison(fief));
            if (player == null || IsFiefOwnedOrAllied(state, fief, player))
            {
                FiefBuildingBonuses b = BuildingDatabase.ComputeFiefBuildingBonuses(fief);
                string defTag = b.defenseBonus > 0.005f ? $"  |  Fort Bonus: <color=#8CD97A>+{Mathf.RoundToInt(b.defenseBonus * 100f)}%</color>" : "";
                fillRatio = Mathf.Clamp01((float)fief.garrisonStrength / maxGar);
                stalenessBadge = string.Empty;
                return $"<b>Garrison:</b> {fief.garrisonStrength} / {maxGar}{defTag}";
            }

            IntelVisibility vis = CampaignIntelEngine.GetFiefVisibility(state, player.kingdomId, fief.fiefId);
            PerceivedFiefIntel pf = CampaignIntelEngine.GetPerceivedFief(state, player.kingdomId, fief.fiefId);
            int ageDays = CampaignIntelEngine.GetFiefIntelAgeDays(state, player.kingdomId, fief.fiefId);

            if (vis == IntelVisibility.Live)
            {
                FiefBuildingBonuses b = BuildingDatabase.ComputeFiefBuildingBonuses(fief);
                string defTag = b.defenseBonus > 0.005f ? $"  |  Fort Bonus: <color=#8CD97A>+{Mathf.RoundToInt(b.defenseBonus * 100f)}%</color>" : "";
                fillRatio = Mathf.Clamp01((float)fief.garrisonStrength / maxGar);
                stalenessBadge = "<color=#78D872>[Live Vision]</color>";
                return $"<b>Garrison:</b> {fief.garrisonStrength} / {maxGar}{defTag}";
            }

            if (pf != null && pf.hasGarrisonIntel && pf.perceivedGarrison >= 0)
            {
                int pg = pf.perceivedGarrison;
                string band = FormatGarrisonBand(pg);
                fillRatio = Mathf.Clamp01((float)pg / maxGar);
                string ageLabel = ageDays >= 0 ? $"Last Reported {ageDays}d ago" : "Spy Report";
                stalenessBadge = $"<color=#E8C257>[{ageLabel}]</color>";
                return $"<b>Garrison:</b> {band} <color=#B8B2A6>(est. ~{pg})</color>";
            }

            fillRatio = 0f;
            stalenessBadge = ageDays >= 0
                ? $"<color=#C8A878>[Last Reported {ageDays}d ago]</color>"
                : "<color=#A8A29A>[Unscouted — No Garrison Intel]</color>";
            return "<b>Garrison:</b> <color=#B8B2A6>Unknown</color>";
        }

        private static string FormatGarrisonBand(int strength)
        {
            if (strength <= 0) return "Empty (0)";
            if (strength < 75) return "Very Light (<75)";
            if (strength < 150) return "Light (75–150)";
            if (strength < 300) return "Medium (150–300)";
            if (strength < 500) return "Heavy (300–500)";
            return "Massive (500+)";
        }

        private static bool AreForeignStructuresKnown(CampaignState state, FiefState fief, LordState player)
        {
            if (state == null || fief == null || player == null) return true;
            if (IsFiefOwnedOrAllied(state, fief, player)) return true;
            if (CampaignIntelEngine.GetFiefVisibility(state, player.kingdomId, fief.fiefId) == IntelVisibility.Live) return true;
            PerceivedFiefIntel pf = CampaignIntelEngine.GetPerceivedFief(state, player.kingdomId, fief.fiefId);
            return pf != null && pf.perceivedStructuresKnown;
        }
    }
}
