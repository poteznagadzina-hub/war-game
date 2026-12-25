using System;
using System.Text;

namespace WarGame.Campaign
{
    public partial class CampaignSaveStore
    {
        private const string RogueJsonKey = "\"roguesState\"";

        private static string InjectRogueJson(string baseJson, CampaignState state, bool prettyPrint)
        {
            if (string.IsNullOrEmpty(baseJson) || state == null) return baseJson;
            if (!RogueStateRegistry.TryGet(state, out RogueWorldState rogues) || rogues == null)
                return baseJson;

            rogues.EnsureLists();
            int closeIdx = baseJson.LastIndexOf('}');
            if (closeIdx <= 0) return baseJson;

            string rogueJson = CampaignJsonCodec.ToJson(rogues, prettyPrint);
            string prefix = baseJson.Substring(0, closeIdx).TrimEnd();
            bool hasExistingContent = prefix.Length > 1 && prefix[prefix.Length - 1] != '{';

            var sb = new StringBuilder(baseJson.Length + rogueJson.Length + 32);
            sb.Append(prefix);
            if (hasExistingContent) sb.Append(',');
            sb.Append(prettyPrint ? "\n  " : string.Empty);
            sb.Append(RogueJsonKey);
            sb.Append(prettyPrint ? ": " : ":");
            if (prettyPrint)
            {
                // Indent nested lines cleanly for readable JSON
                sb.Append(rogueJson.Replace("\n", "\n  "));
                sb.Append("\n}");
            }
            else
            {
                sb.Append(rogueJson);
                sb.Append('}');
            }
            return sb.ToString();
        }

        private static void RestoreRogueJson(string fullJson, CampaignState state)
        {
            if (string.IsNullOrEmpty(fullJson) || state == null) return;

            string rogueObjectJson = ExtractTopLevelObject(fullJson, RogueJsonKey);
            if (string.IsNullOrEmpty(rogueObjectJson))
            {
                RogueStateRegistry.Set(state, new RogueWorldState());
                return;
            }

            RogueWorldState rogues = CampaignJsonCodec.FromJson<RogueWorldState>(rogueObjectJson);
            if (rogues == null)
            {
                RogueStateRegistry.Set(state, new RogueWorldState());
                return;
            }

            rogues.EnsureLists();
            RogueStateRegistry.Set(state, rogues);
        }

        /// <summary>
        /// Brace-matching extractor for a top-level JSON object property so legacy saves
        /// without "roguesState" stay 100% compatible without modifying CampaignState.cs.
        /// </summary>
        private static string ExtractTopLevelObject(string json, string quotedKey)
        {
            int depth = 0;
            bool inString = false;
            bool escaped = false;
            int len = json.Length;

            for (int i = 0; i < len; i++)
            {
                char c = json[i];
                if (inString)
                {
                    if (escaped) { escaped = false; continue; }
                    if (c == '\\') { escaped = true; continue; }
                    if (c == '"') inString = false;
                    continue;
                }

                if (c == '"')
                {
                    if (depth == 1 && i + quotedKey.Length <= len &&
                        string.Compare(json, i, quotedKey, 0, quotedKey.Length, StringComparison.Ordinal) == 0)
                    {
                        int cursor = i + quotedKey.Length;
                        while (cursor < len && char.IsWhiteSpace(json[cursor])) cursor++;
                        if (cursor < len && json[cursor] == ':')
                        {
                            cursor++;
                            while (cursor < len && char.IsWhiteSpace(json[cursor])) cursor++;
                            if (cursor < len && json[cursor] == '{')
                            {
                                return ReadBalancedBraces(json, cursor);
                            }
                            return null;
                        }
                    }
                    inString = true;
                }
                else if (c == '{' || c == '[')
                {
                    depth++;
                }
                else if (c == '}' || c == ']')
                {
                    depth--;
                }
            }

            return null;
        }

        private static string ReadBalancedBraces(string json, int startIdx)
        {
            int depth = 0;
            bool inString = false;
            bool escaped = false;
            for (int i = startIdx; i < json.Length; i++)
            {
                char c = json[i];
                if (inString)
                {
                    if (escaped) { escaped = false; continue; }
                    if (c == '\\') { escaped = true; continue; }
                    if (c == '"') inString = false;
                    continue;
                }

                if (c == '"') inString = true;
                else if (c == '{') depth++;
                else if (c == '}')
                {
                    depth--;
                    if (depth == 0)
                        return json.Substring(startIdx, i - startIdx + 1);
                }
            }
            return null;
        }
    }
}
