using System.Text;

namespace WarGame.Campaign
{
    public partial class CampaignSaveStore
    {
        private const string FeatureFlagsJsonKey = "\"featureFlags\"";

        private static string InjectFeatureFlagsJson(string baseJson, CampaignState state, bool prettyPrint)
        {
            if (string.IsNullOrEmpty(baseJson) || state == null) return baseJson;
            if (!CampaignFeatureFlagsRegistry.TryGet(state, out CampaignFeatureFlags flags) || flags == null)
                return baseJson;

            int closeIdx = baseJson.LastIndexOf('}');
            if (closeIdx <= 0) return baseJson;

            string flagsJson = CampaignJsonCodec.ToJson(flags, prettyPrint);
            string prefix = baseJson.Substring(0, closeIdx).TrimEnd();
            bool hasExistingContent = prefix.Length > 1 && prefix[prefix.Length - 1] != '{';

            var sb = new StringBuilder(baseJson.Length + flagsJson.Length + 32);
            sb.Append(prefix);
            if (hasExistingContent) sb.Append(',');
            sb.Append(prettyPrint ? "\n  " : string.Empty);
            sb.Append(FeatureFlagsJsonKey);
            sb.Append(prettyPrint ? ": " : ":");
            if (prettyPrint)
            {
                sb.Append(flagsJson.Replace("\n", "\n  "));
                sb.Append("\n}");
            }
            else
            {
                sb.Append(flagsJson);
                sb.Append('}');
            }
            return sb.ToString();
        }

        private static void RestoreFeatureFlagsJson(string fullJson, CampaignState state)
        {
            if (string.IsNullOrEmpty(fullJson) || state == null) return;

            string subJson = ExtractTopLevelObject(fullJson, FeatureFlagsJsonKey);
            if (string.IsNullOrEmpty(subJson))
            {
                CampaignFeatureFlagsRegistry.Set(state, CampaignFeatureFlags.CreateDefaults());
                return;
            }

            try
            {
                CampaignFeatureFlags flags = CampaignJsonCodec.FromJson<CampaignFeatureFlags>(subJson);
                CampaignFeatureFlagsRegistry.Set(state, flags ?? CampaignFeatureFlags.CreateDefaults());
            }
            catch
            {
                CampaignFeatureFlagsRegistry.Set(state, CampaignFeatureFlags.CreateDefaults());
            }
        }
    }
}
