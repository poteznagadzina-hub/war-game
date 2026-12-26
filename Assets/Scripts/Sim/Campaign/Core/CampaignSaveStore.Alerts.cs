using System.Text;

namespace WarGame.Campaign
{
    public partial class CampaignSaveStore
    {
        private const string AlertsJsonKey = "\"campaignAlerts\"";

        private static string InjectAlertsJson(string baseJson, CampaignState state, bool prettyPrint)
        {
            if (string.IsNullOrEmpty(baseJson) || state == null) return baseJson;
            if (!CampaignAlertTracker.TryGet(state, out CampaignAlertStateData data) || data == null)
                return baseJson;
            if ((data.dismissedSignatures == null || data.dismissedSignatures.Count == 0) &&
                (data.seenUnlockedTabs == null || data.seenUnlockedTabs.Count == 0))
                return baseJson;

            int closeIdx = baseJson.LastIndexOf('}');
            if (closeIdx <= 0) return baseJson;

            string alertsJson = CampaignJsonCodec.ToJson(data, prettyPrint);
            string prefix = baseJson.Substring(0, closeIdx).TrimEnd();
            bool hasExistingContent = prefix.Length > 1 && prefix[prefix.Length - 1] != '{';

            var sb = new StringBuilder(baseJson.Length + alertsJson.Length + 32);
            sb.Append(prefix);
            if (hasExistingContent) sb.Append(',');
            sb.Append(prettyPrint ? "\n  " : string.Empty);
            sb.Append(AlertsJsonKey);
            sb.Append(prettyPrint ? ": " : ":");
            if (prettyPrint)
            {
                sb.Append(alertsJson.Replace("\n", "\n  "));
                sb.Append("\n}");
            }
            else
            {
                sb.Append(alertsJson);
                sb.Append('}');
            }
            return sb.ToString();
        }

        private static void RestoreAlertsJson(string fullJson, CampaignState state)
        {
            if (string.IsNullOrEmpty(fullJson) || state == null) return;

            string subJson = ExtractTopLevelObject(fullJson, AlertsJsonKey);
            if (string.IsNullOrEmpty(subJson))
            {
                CampaignAlertTracker.Attach(state, new CampaignAlertStateData());
                return;
            }

            try
            {
                CampaignAlertStateData data = CampaignJsonCodec.FromJson<CampaignAlertStateData>(subJson);
                CampaignAlertTracker.Attach(state, data ?? new CampaignAlertStateData());
            }
            catch
            {
                CampaignAlertTracker.Attach(state, new CampaignAlertStateData());
            }
        }
    }
}
