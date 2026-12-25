using System;

namespace WarGame.Campaign
{
    /// <summary>
    /// Side-car serialization helpers for RegimentArchive so CampaignState.cs remains untouched.
    /// Splices and extracts the root-level "regimentArchive" JSON property cleanly for both
    /// UnityEngine.JsonUtility and the headless PureJsonCodec.
    /// </summary>
    internal static class CampaignSaveStoreRegiments
    {
        private const string ArchivePropertyName = "regimentArchive";

        public static string SerializeStateWithRegiments(CampaignState state, bool prettyPrint)
        {
            string baseJson = CampaignJsonCodec.ToJson(state, prettyPrint);
            if (state == null || string.IsNullOrEmpty(baseJson))
                return baseJson;

            if (!RegimentEngine.TryGetArchive(state, out RegimentArchive archive) || archive == null)
                return baseJson;

            RegimentEngine.SnapshotBindingsForSave(state);
            string archiveJson = CampaignJsonCodec.ToJson(archive, prettyPrint);
            if (string.IsNullOrEmpty(archiveJson) || archiveJson == "null")
                return baseJson;

            int lastBrace = baseJson.LastIndexOf('}');
            if (lastBrace < 0)
                return baseJson;

            string prefix = baseJson.Substring(0, lastBrace).TrimEnd();
            if (prefix.Length == 0 || prefix[prefix.Length - 1] != '{')
            {
                prefix += prettyPrint ? ",\n  " : ",";
            }
            else
            {
                prefix += prettyPrint ? "\n  " : string.Empty;
            }

            if (prettyPrint)
            {
                string indented = archiveJson.Replace("\n", "\n  ");
                return prefix + "\"" + ArchivePropertyName + "\": " + indented + "\n}";
            }

            return prefix + "\"" + ArchivePropertyName + "\":" + archiveJson + "}";
        }

        public static void LoadRegimentsIntoState(CampaignState state, string json)
        {
            if (state == null || string.IsNullOrWhiteSpace(json))
                return;

            string subJson = ExtractRootObjectProperty(json, ArchivePropertyName);
            if (string.IsNullOrWhiteSpace(subJson))
                return;

            try
            {
                RegimentArchive archive = CampaignJsonCodec.FromJson<RegimentArchive>(subJson);
                if (archive != null)
                {
                    RegimentEngine.AttachArchive(state, archive);
                }
            }
            catch
            {
                // Ignore corrupted/legacy optional archive block gracefully
            }
        }

        private static string ExtractRootObjectProperty(string json, string propertyName)
        {
            int len = json.Length;
            int depth = 0;
            bool inString = false;
            bool escaped = false;
            string needle = "\"" + propertyName + "\"";

            for (int i = 0; i < len; i++)
            {
                char c = json[i];

                if (inString)
                {
                    if (escaped)
                    {
                        escaped = false;
                        continue;
                    }
                    if (c == '\\')
                    {
                        escaped = true;
                        continue;
                    }
                    if (c == '"')
                    {
                        inString = false;
                    }
                    continue;
                }

                if (c == '"')
                {
                    if (depth == 1 &&
                        i + needle.Length <= len &&
                        string.Compare(json, i, needle, 0, needle.Length, StringComparison.Ordinal) == 0)
                    {
                        int cursor = i + needle.Length;
                        while (cursor < len && char.IsWhiteSpace(json[cursor])) cursor++;
                        if (cursor < len && json[cursor] == ':')
                        {
                            cursor++;
                            while (cursor < len && char.IsWhiteSpace(json[cursor])) cursor++;
                            if (cursor < len && json[cursor] == '{')
                            {
                                return ExtractBalancedObject(json, cursor);
                            }
                        }
                    }

                    inString = true;
                    continue;
                }

                if (c == '{') depth++;
                else if (c == '}') depth = Math.Max(0, depth - 1);
            }

            return null;
        }

        private static string ExtractBalancedObject(string json, int startIndex)
        {
            int len = json.Length;
            int depth = 0;
            bool inString = false;
            bool escaped = false;

            for (int i = startIndex; i < len; i++)
            {
                char c = json[i];
                if (inString)
                {
                    if (escaped)
                    {
                        escaped = false;
                        continue;
                    }
                    if (c == '\\')
                    {
                        escaped = true;
                        continue;
                    }
                    if (c == '"')
                    {
                        inString = false;
                    }
                    continue;
                }

                if (c == '"')
                {
                    inString = true;
                    continue;
                }

                if (c == '{') depth++;
                else if (c == '}')
                {
                    depth--;
                    if (depth == 0)
                    {
                        return json.Substring(startIndex, i - startIndex + 1);
                    }
                }
            }

            return null;
        }
    }
}
