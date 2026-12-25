using System;
using System.Text;

namespace WarGame.Campaign
{
    public partial class CampaignSaveStore
    {
        private const string QuestJsonKey = "\"questState\"";

        private static string InjectQuestsJson(string baseJson, CampaignState state, bool prettyPrint)
        {
            if (string.IsNullOrEmpty(baseJson) || state == null) return baseJson;
            if (!QuestStateRegistry.TryGet(state, out QuestWorldState quests) || quests == null)
                return baseJson;

            quests.EnsureLists();
            int closeIdx = baseJson.LastIndexOf('}');
            if (closeIdx <= 0) return baseJson;

            string questJson = CampaignJsonCodec.ToJson(quests, prettyPrint);
            string prefix = baseJson.Substring(0, closeIdx).TrimEnd();
            bool hasExistingContent = prefix.Length > 1 && prefix[prefix.Length - 1] != '{';

            var sb = new StringBuilder(baseJson.Length + questJson.Length + 32);
            sb.Append(prefix);
            if (hasExistingContent) sb.Append(',');
            sb.Append(prettyPrint ? "\n  " : string.Empty);
            sb.Append(QuestJsonKey);
            sb.Append(prettyPrint ? ": " : ":");
            if (prettyPrint)
            {
                sb.Append(questJson.Replace("\n", "\n  "));
                sb.Append("\n}");
            }
            else
            {
                sb.Append(questJson);
                sb.Append('}');
            }
            return sb.ToString();
        }

        private static void RestoreQuestsJson(string fullJson, CampaignState state)
        {
            if (string.IsNullOrEmpty(fullJson) || state == null) return;

            string subJson = ExtractTopLevelObject(fullJson, QuestJsonKey);
            if (string.IsNullOrEmpty(subJson))
            {
                // Legacy save without questState defaults cleanly to guidedQuestsEnabled = true
                QuestStateRegistry.Attach(state, new QuestWorldState());
                return;
            }

            try
            {
                QuestWorldState quests = CampaignJsonCodec.FromJson<QuestWorldState>(subJson);
                QuestStateRegistry.Attach(state, quests ?? new QuestWorldState());
            }
            catch
            {
                QuestStateRegistry.Attach(state, new QuestWorldState());
            }
        }
    }
}
