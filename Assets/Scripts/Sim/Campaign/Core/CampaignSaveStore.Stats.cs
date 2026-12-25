using System;
using System.Text;

namespace WarGame.Campaign
{
    public partial class CampaignSaveStore
    {
        private const string StatsJsonKey = "\"campaignStats\"";

        private static string InjectStatsJson(string baseJson, CampaignState state, bool prettyPrint)
        {
            if (string.IsNullOrEmpty(baseJson) || state == null) return baseJson;
            if (!CampaignStatsTracker.TryGet(state, out CampaignStatsData stats) || stats == null)
                return baseJson;

            int closeIdx = baseJson.LastIndexOf('}');
            if (closeIdx <= 0) return baseJson;

            string statsJson = CampaignJsonCodec.ToJson(stats, prettyPrint);
            string prefix = baseJson.Substring(0, closeIdx).TrimEnd();
            bool hasExistingContent = prefix.Length > 1 && prefix[prefix.Length - 1] != '{';

            var sb = new StringBuilder(baseJson.Length + statsJson.Length + 32);
            sb.Append(prefix);
            if (hasExistingContent) sb.Append(',');
            sb.Append(prettyPrint ? "\n  " : string.Empty);
            sb.Append(StatsJsonKey);
            sb.Append(prettyPrint ? ": " : ":");
            if (prettyPrint)
            {
                sb.Append(statsJson.Replace("\n", "\n  "));
                sb.Append("\n}");
            }
            else
            {
                sb.Append(statsJson);
                sb.Append('}');
            }
            return sb.ToString();
        }

        private static void RestoreStatsJson(string fullJson, CampaignState state)
        {
            if (string.IsNullOrEmpty(fullJson) || state == null) return;

            string subJson = ExtractTopLevelObject(fullJson, StatsJsonKey);
            if (string.IsNullOrEmpty(subJson))
            {
                CampaignStatsTracker.Attach(state, new CampaignStatsData());
                return;
            }

            try
            {
                CampaignStatsData stats = CampaignJsonCodec.FromJson<CampaignStatsData>(subJson);
                CampaignStatsTracker.Attach(state, stats ?? new CampaignStatsData());
            }
            catch
            {
                CampaignStatsTracker.Attach(state, new CampaignStatsData());
            }
        }
    }
}
