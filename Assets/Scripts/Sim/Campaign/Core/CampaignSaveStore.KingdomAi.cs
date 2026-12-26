using System.Text;

namespace WarGame.Campaign
{
    public partial class CampaignSaveStore
    {
        private const string KingdomAiJsonKey = "\"kingdomAiState\"";

        private static string InjectKingdomAiJson(string baseJson, CampaignState state, bool prettyPrint)
        {
            if (string.IsNullOrEmpty(baseJson) || state == null) return baseJson;
            if (!KingdomAiRegistry.TryGet(state, out KingdomAiWorldState aiState) || aiState == null)
                return baseJson;

            aiState.EnsureLists();
            int closeIdx = baseJson.LastIndexOf('}');
            if (closeIdx <= 0) return baseJson;

            string aiJson = CampaignJsonCodec.ToJson(aiState, prettyPrint);
            string prefix = baseJson.Substring(0, closeIdx).TrimEnd();
            bool hasExistingContent = prefix.Length > 1 && prefix[prefix.Length - 1] != '{';

            var sb = new StringBuilder(baseJson.Length + aiJson.Length + 32);
            sb.Append(prefix);
            if (hasExistingContent) sb.Append(',');
            sb.Append(prettyPrint ? "\n  " : string.Empty);
            sb.Append(KingdomAiJsonKey);
            sb.Append(prettyPrint ? ": " : ":");
            if (prettyPrint)
            {
                sb.Append(aiJson.Replace("\n", "\n  "));
                sb.Append("\n}");
            }
            else
            {
                sb.Append(aiJson);
                sb.Append('}');
            }
            return sb.ToString();
        }

        private static void RestoreKingdomAiJson(string fullJson, CampaignState state)
        {
            if (string.IsNullOrEmpty(fullJson) || state == null) return;

            string subJson = ExtractTopLevelObject(fullJson, KingdomAiJsonKey);
            if (string.IsNullOrEmpty(subJson))
            {
                // Legacy save without kingdomAiState initializes fresh defaults lazily on load.
                KingdomAiRegistry.Attach(state, new KingdomAiWorldState());
                return;
            }

            try
            {
                KingdomAiWorldState aiState = CampaignJsonCodec.FromJson<KingdomAiWorldState>(subJson);
                KingdomAiRegistry.Attach(state, aiState ?? new KingdomAiWorldState());
            }
            catch
            {
                KingdomAiRegistry.Attach(state, new KingdomAiWorldState());
            }
        }
    }
}
