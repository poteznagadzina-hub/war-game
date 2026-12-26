using System.Text;

namespace WarGame.Campaign
{
    public partial class CampaignSaveStore
    {
        private const string GrandStoryJsonKey = "\"grandStory\"";

        private static string InjectGrandStoryJson(string baseJson, CampaignState state, bool prettyPrint)
        {
            if (string.IsNullOrEmpty(baseJson) || state == null) return baseJson;
            if (!GrandStoryStateRegistry.TryGet(state, out GrandStoryState story) || story == null)
                return baseJson;

            story.EnsureLists();
            int closeIdx = baseJson.LastIndexOf('}');
            if (closeIdx <= 0) return baseJson;

            string storyJson = CampaignJsonCodec.ToJson(story, prettyPrint);
            string prefix = baseJson.Substring(0, closeIdx).TrimEnd();
            bool hasExistingContent = prefix.Length > 1 && prefix[prefix.Length - 1] != '{';

            var sb = new StringBuilder(baseJson.Length + storyJson.Length + 32);
            sb.Append(prefix);
            if (hasExistingContent) sb.Append(',');
            sb.Append(prettyPrint ? "\n  " : string.Empty);
            sb.Append(GrandStoryJsonKey);
            sb.Append(prettyPrint ? ": " : ":");
            if (prettyPrint)
            {
                sb.Append(storyJson.Replace("\n", "\n  "));
                sb.Append("\n}");
            }
            else
            {
                sb.Append(storyJson);
                sb.Append('}');
            }
            return sb.ToString();
        }

        private static void RestoreGrandStoryJson(string fullJson, CampaignState state)
        {
            if (string.IsNullOrEmpty(fullJson) || state == null) return;

            string subJson = ExtractTopLevelObject(fullJson, GrandStoryJsonKey);
            if (string.IsNullOrEmpty(subJson))
            {
                // Legacy save without grandStory will lazily initialize via GrandStoryEngine.EnsureInitialized
                return;
            }

            try
            {
                GrandStoryState story = CampaignJsonCodec.FromJson<GrandStoryState>(subJson);
                if (story != null)
                {
                    story.EnsureLists();
                    GrandStoryStateRegistry.Attach(state, story);
                }
            }
            catch
            {
                // Ignore corrupt optional storyline block so core save still loads
            }
        }
    }
}
