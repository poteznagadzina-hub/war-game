using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace WarGame.Campaign
{
    public partial class CampaignSaveStore
    {
        public const int RollingAutosaveCount = 3;
        public const string MetaFileExtension = ".meta.json";
        public const string CorruptGroupId = "__corrupt_unrecovered__";
        public const string CorruptGroupLabel = "Unrecovered / Corrupt Saves";
        private const string CampaignRunJsonKey = "\"campaignRun\"";

        private static long _globalSequenceCounter = DateTime.UtcNow.Ticks;

        private static long NextOrderSequence()
        {
            return System.Threading.Interlocked.Increment(ref _globalSequenceCounter);
        }

        public string GetMetaFilePath(string slotName)
        {
            return Path.Combine(SaveDirectory, SanitizeSlotName(slotName) + MetaFileExtension);
        }

        public static string GetRollingAutosaveSlotName(string campaignRunId, int index1Based)
        {
            int idx = Math.Max(1, Math.Min(RollingAutosaveCount, index1Based));
            string runPart = CampaignRunRegistry.SanitizeRunId(campaignRunId);
            if (runPart.Length > 20) runPart = runPart.Substring(0, 20);
            return SanitizeSlotName($"autosave_{runPart}_{idx}");
        }

        private static string InjectCampaignRunJson(string baseJson, CampaignState state, bool prettyPrint)
        {
            if (string.IsNullOrEmpty(baseJson) || state == null) return baseJson;
            CampaignRunIdentity run = CampaignRunRegistry.GetOrCreate(state);
            if (run == null || !run.IsValid) return baseJson;

            int closeIdx = baseJson.LastIndexOf('}');
            if (closeIdx <= 0) return baseJson;

            string runJson = CampaignJsonCodec.ToJson(run, prettyPrint);
            string prefix = baseJson.Substring(0, closeIdx).TrimEnd();
            bool hasExistingContent = prefix.Length > 1 && prefix[prefix.Length - 1] != '{';

            var sb = new StringBuilder(baseJson.Length + runJson.Length + 32);
            sb.Append(prefix);
            if (hasExistingContent) sb.Append(',');
            sb.Append(prettyPrint ? "\n  " : string.Empty);
            sb.Append(CampaignRunJsonKey);
            sb.Append(prettyPrint ? ": " : ":");
            if (prettyPrint)
            {
                sb.Append(runJson.Replace("\n", "\n  "));
                sb.Append("\n}");
            }
            else
            {
                sb.Append(runJson);
                sb.Append('}');
            }
            return sb.ToString();
        }

        private static void RestoreCampaignRunJson(string fullJson, CampaignState state)
        {
            if (string.IsNullOrEmpty(fullJson) || state == null) return;
            string subJson = ExtractTopLevelObject(fullJson, CampaignRunJsonKey);
            if (string.IsNullOrEmpty(subJson))
            {
                CampaignRunRegistry.GetOrCreate(state);
                return;
            }

            try
            {
                CampaignRunIdentity run = CampaignJsonCodec.FromJson<CampaignRunIdentity>(subJson);
                CampaignRunRegistry.Attach(state, run);
            }
            catch
            {
                CampaignRunRegistry.GetOrCreate(state);
            }
        }

        // ----------------------------------------------------------------
        // Rolling 3-Slot Autosave Rotation (Strictly Scoped per RunId)
        // ----------------------------------------------------------------

        public bool SaveRollingAutosave(CampaignState state, out string writtenSlotId)
        {
            writtenSlotId = null;
            if (state == null) return false;

            CampaignRunIdentity run = CampaignRunRegistry.GetOrCreate(state);
            int targetIdx = ChooseNextAutosaveIndex(run.campaignRunId);
            string slotId = GetRollingAutosaveSlotName(run.campaignRunId, targetIdx);
            string displayName = $"Autosave {targetIdx}";

            bool ok = SaveSlotInternal(slotId, displayName, state, isAutosave: true, autosaveSlotIndex: targetIdx);
            if (ok) writtenSlotId = slotId;
            return ok;
        }

        public bool SaveManualSlot(string slotIdOrName, string displaySaveName, CampaignState state)
        {
            if (state == null) return false;
            string safeSlot = SanitizeSlotName(slotIdOrName);
            string display = string.IsNullOrWhiteSpace(displaySaveName) ? safeSlot : displaySaveName.Trim();
            state.saveName = display;
            return SaveSlotInternal(safeSlot, display, state, isAutosave: false, autosaveSlotIndex: 0);
        }

        private int ChooseNextAutosaveIndex(string campaignRunId)
        {
            int oldestIdx = 1;
            DateTime oldestTime = DateTime.MaxValue;
            long oldestSeq = long.MaxValue;

            for (int i = 1; i <= RollingAutosaveCount; i++)
            {
                string slotId = GetRollingAutosaveSlotName(campaignRunId, i);
                string savePath = GetSlotFilePath(slotId);
                if (!File.Exists(savePath))
                    return i;

                SaveSlotMetadata meta = ReadMetadataSidecar(slotId);
                DateTime ts = meta != null ? meta.GetTimestampUtc() : File.GetLastWriteTimeUtc(savePath);
                long seq = meta != null ? meta.orderSequence : 0;

                if (ts < oldestTime || (ts == oldestTime && seq < oldestSeq))
                {
                    oldestTime = ts;
                    oldestSeq = seq;
                    oldestIdx = i;
                }
            }

            return oldestIdx;
        }

        private bool SaveSlotInternal(string safeSlot, string displayName, CampaignState state, bool isAutosave, int autosaveSlotIndex)
        {
            try
            {
                if (!Directory.Exists(SaveDirectory))
                    Directory.CreateDirectory(SaveDirectory);

                CampaignRunRegistry.GetOrCreate(state);
                string prevSaveName = state.saveName;
                if (isAutosave)
                    state.saveName = displayName;
                else if (string.IsNullOrEmpty(state.saveName))
                    state.saveName = displayName;

                string path = Path.Combine(SaveDirectory, safeSlot + FileExtension);
                string tempPath = path + ".tmp";
                string json = SerializeToJson(state, true);

                File.WriteAllText(tempPath, json, Encoding.UTF8);
                if (File.Exists(path))
                    File.Delete(path);
                File.Move(tempPath, path);

                long fileSize = new FileInfo(path).Length;
                DateTime nowUtc = DateTime.UtcNow;
                SaveSlotMetadata meta = BuildMetadata(safeSlot, displayName, state, isAutosave, autosaveSlotIndex, nowUtc, fileSize);
                WriteMetadataSidecar(safeSlot, meta);

                if (isAutosave)
                    state.saveName = prevSaveName;

                return true;
            }
            catch
            {
                return false;
            }
        }

        private static SaveSlotMetadata BuildMetadata(
            string slotId,
            string displayName,
            CampaignState state,
            bool isAutosave,
            int autosaveSlotIndex,
            DateTime nowUtc,
            long fileSizeBytes)
        {
            CampaignRunIdentity run = CampaignRunRegistry.GetOrCreate(state);
            LordState player = state.GetPlayerLord();
            KingdomState k = player != null ? state.GetKingdom(player.kingdomId) : null;
            long seq = NextOrderSequence();

            // Prefer the campaign's persistent dynasty house name so succession never splits a group
            string houseName = !string.IsNullOrEmpty(run.dynastyHouseName)
                ? run.dynastyHouseName
                : (player != null && !string.IsNullOrEmpty(player.houseName) ? player.houseName : "House Unknown");

            var meta = new SaveSlotMetadata
            {
                slotId = slotId,
                campaignRunId = run.campaignRunId,
                saveName = string.IsNullOrEmpty(displayName) ? slotId : displayName,
                houseName = houseName,
                rulerName = player != null ? (player.name ?? string.Empty) : string.Empty,
                kingdomName = k != null ? (k.name ?? string.Empty) : string.Empty,
                inGameDate = state.GetDateString(),
                uncia = player != null ? player.gold : 0f,
                isAutosave = isAutosave,
                autosaveSlotIndex = autosaveSlotIndex,
                orderSequence = seq,
                schemaVersion = SaveSlotMetadata.CurrentSchemaVersion,
                fileSizeBytes = fileSizeBytes,
                isCorrupt = false,
                corruptReason = string.Empty
            };
            meta.SetTimestampUtc(nowUtc);
            return meta;
        }

        private void WriteMetadataSidecar(string safeSlot, SaveSlotMetadata meta)
        {
            try
            {
                string metaPath = GetMetaFilePath(safeSlot);
                string tempPath = metaPath + ".tmp";
                string json = CampaignJsonCodec.ToJson(meta, prettyPrint: true);
                File.WriteAllText(tempPath, json, Encoding.UTF8);
                if (File.Exists(metaPath))
                    File.Delete(metaPath);
                File.Move(tempPath, metaPath);
            }
            catch
            {
                // Sidecar failure should never corrupt or lose the primary save file
            }
        }

        private SaveSlotMetadata ReadMetadataSidecar(string slotId)
        {
            try
            {
                string metaPath = GetMetaFilePath(slotId);
                if (!File.Exists(metaPath)) return null;
                string json = File.ReadAllText(metaPath, Encoding.UTF8);
                if (!ValidateJsonSyntax(json)) return null;
                SaveSlotMetadata meta = CampaignJsonCodec.FromJson<SaveSlotMetadata>(json);
                if (meta == null || string.IsNullOrEmpty(meta.slotId)) return null;
                return meta;
            }
            catch
            {
                return null;
            }
        }

        // ----------------------------------------------------------------
        // Fast Listing, Grouping & Latest-Valid Resolution
        // ----------------------------------------------------------------

        public List<SaveSlotMetadata> ListAllSlotMetadata()
        {
            var results = new List<SaveSlotMetadata>();
            List<string> slots = ListSlots();
            for (int i = 0; i < slots.Count; i++)
            {
                results.Add(ReadOrProbeSlotMetadata(slots[i]));
            }
            results.Sort(CompareSavesNewestFirst);
            return results;
        }

        public SaveSlotMetadata ReadOrProbeSlotMetadata(string slotId)
        {
            string safeSlot = SanitizeSlotName(slotId);
            string path = GetSlotFilePath(safeSlot);
            bool exists = File.Exists(path);
            DateTime fileTimeUtc = exists ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;

            if (!exists)
            {
                var missing = new SaveSlotMetadata
                {
                    slotId = safeSlot,
                    saveName = safeSlot,
                    campaignRunId = CorruptGroupId,
                    houseName = CorruptGroupLabel,
                    isCorrupt = true,
                    corruptReason = "Save file missing"
                };
                missing.SetTimestampUtc(DateTime.MinValue);
                return missing;
            }

            // Fast path: sidecar present + O(1) size match + O(1) JSON envelope check
            SaveSlotMetadata sidecar = ReadMetadataSidecar(safeSlot);
            if (sidecar != null)
            {
                sidecar.slotId = safeSlot;
                bool envelopeOk = ValidateJsonEnvelopeFast(path, out long actualSize);
                if (sidecar.schemaVersion > SaveSlotMetadata.CurrentSchemaVersion)
                {
                    sidecar.isCorrupt = true;
                    sidecar.corruptReason = $"Unsupported schema v{sidecar.schemaVersion}";
                    return sidecar;
                }
                if (!envelopeOk || (sidecar.fileSizeBytes > 0 && sidecar.fileSizeBytes != actualSize))
                {
                    sidecar.isCorrupt = true;
                    sidecar.corruptReason = !envelopeOk ? "Truncated or unreadable save file" : "Save file size mismatch (corrupted)";
                    return sidecar;
                }
                sidecar.isCorrupt = false;
                sidecar.corruptReason = string.Empty;
                return sidecar;
            }

            // Fallback path: no valid sidecar (legacy save or raw corrupt file written directly)
            bool looksLegacyAuto = string.Equals(safeSlot, AutosaveSlotName, StringComparison.OrdinalIgnoreCase) ||
                                   safeSlot.StartsWith("autosave_", StringComparison.OrdinalIgnoreCase);

            if (!ValidateJsonEnvelopeFast(path, out long rawSize))
            {
                var bad = new SaveSlotMetadata
                {
                    slotId = safeSlot,
                    saveName = safeSlot,
                    campaignRunId = CorruptGroupId,
                    houseName = CorruptGroupLabel,
                    isAutosave = looksLegacyAuto,
                    fileSizeBytes = rawSize,
                    isCorrupt = true,
                    corruptReason = "Truncated or unreadable save file"
                };
                bad.SetTimestampUtc(fileTimeUtc);
                return bad;
            }

            CampaignState loaded = LoadSlot(safeSlot);
            if (loaded == null)
            {
                var bad = new SaveSlotMetadata
                {
                    slotId = safeSlot,
                    saveName = safeSlot,
                    campaignRunId = CorruptGroupId,
                    houseName = CorruptGroupLabel,
                    isAutosave = looksLegacyAuto,
                    fileSizeBytes = rawSize,
                    isCorrupt = true,
                    corruptReason = "Unreadable save payload"
                };
                bad.SetTimestampUtc(fileTimeUtc);
                return bad;
            }

            SaveSlotMetadata rebuilt = BuildMetadata(safeSlot, loaded.saveName, loaded, looksLegacyAuto, ParseAutosaveIndex(safeSlot), fileTimeUtc, rawSize);
            WriteMetadataSidecar(safeSlot, rebuilt);
            return rebuilt;
        }

        public List<CampaignSaveGroup> ListGroupedSaves()
        {
            List<SaveSlotMetadata> all = ListAllSlotMetadata();
            var groupMap = new Dictionary<string, CampaignSaveGroup>(StringComparer.Ordinal);
            var groups = new List<CampaignSaveGroup>();

            for (int i = 0; i < all.Count; i++)
            {
                SaveSlotMetadata meta = all[i];
                if (meta == null) continue;

                string runId = string.IsNullOrEmpty(meta.campaignRunId) ? CorruptGroupId : meta.campaignRunId;
                bool isUnrecovered = string.Equals(runId, CorruptGroupId, StringComparison.Ordinal);

                if (!groupMap.TryGetValue(runId, out CampaignSaveGroup group))
                {
                    group = new CampaignSaveGroup
                    {
                        campaignRunId = runId,
                        houseName = isUnrecovered
                            ? CorruptGroupLabel
                            : (!string.IsNullOrEmpty(meta.houseName) ? meta.houseName : "House Unknown"),
                        kingdomName = meta.kingdomName ?? string.Empty,
                        latestTimestampUtc = meta.GetTimestampUtc(),
                        latestOrderSequence = meta.orderSequence,
                        isUnrecoveredGroup = isUnrecovered
                    };
                    groupMap[runId] = group;
                    groups.Add(group);
                }

                group.saves.Add(meta);
                DateTime ts = meta.GetTimestampUtc();
                if (ts > group.latestTimestampUtc || (ts == group.latestTimestampUtc && meta.orderSequence > group.latestOrderSequence))
                {
                    group.latestTimestampUtc = ts;
                    group.latestOrderSequence = meta.orderSequence;
                    if (!isUnrecovered && !string.IsNullOrEmpty(meta.houseName))
                        group.houseName = meta.houseName;
                    if (!string.IsNullOrEmpty(meta.kingdomName))
                        group.kingdomName = meta.kingdomName;
                }
            }

            for (int g = 0; g < groups.Count; g++)
            {
                groups[g].saves.Sort(CompareSavesNewestFirst);
            }

            groups.Sort((a, b) =>
            {
                if (a.isUnrecoveredGroup != b.isUnrecoveredGroup)
                    return a.isUnrecoveredGroup ? 1 : -1;
                int cmpTime = b.latestTimestampUtc.CompareTo(a.latestTimestampUtc);
                if (cmpTime != 0) return cmpTime;
                int cmpSeq = b.latestOrderSequence.CompareTo(a.latestOrderSequence);
                if (cmpSeq != 0) return cmpSeq;
                return string.Compare(a.houseName, b.houseName, StringComparison.OrdinalIgnoreCase);
            });

            return groups;
        }

        public SaveSlotMetadata GetLatestValidSave()
        {
            List<SaveSlotMetadata> all = ListAllSlotMetadata();
            for (int i = 0; i < all.Count; i++)
            {
                SaveSlotMetadata meta = all[i];
                if (meta == null || meta.isCorrupt) continue;
                string path = GetSlotFilePath(meta.slotId);
                if (!ValidateJsonEnvelopeFast(path, out _)) continue;
                return meta;
            }
            return null;
        }

        public string BuildDefaultManualSaveName(CampaignState state)
        {
            if (state == null) return "Campaign Save";
            CampaignRunIdentity run = CampaignRunRegistry.GetOrCreate(state);
            string house = !string.IsNullOrEmpty(run.dynastyHouseName) ? run.dynastyHouseName : "House";
            int relYear = Math.Max(1, state.year - (run.originYear > 0 ? run.originYear : state.year) + 1);
            return $"{house} - Y{relYear}";
        }

        public bool HasAnyAutosave()
        {
            if (SlotExists(AutosaveSlotName)) return true;
            List<string> slots = ListSlots();
            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i].StartsWith("autosave_", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private CampaignState LoadLatestAutosaveInternal()
        {
            List<SaveSlotMetadata> all = ListAllSlotMetadata();
            for (int i = 0; i < all.Count; i++)
            {
                SaveSlotMetadata meta = all[i];
                if (meta == null || meta.isCorrupt) continue;
                bool isAuto = meta.isAutosave ||
                              string.Equals(meta.slotId, AutosaveSlotName, StringComparison.OrdinalIgnoreCase) ||
                              meta.slotId.StartsWith("autosave_", StringComparison.OrdinalIgnoreCase);
                if (!isAuto) continue;
                CampaignState loaded = LoadSlot(meta.slotId);
                if (loaded != null) return loaded;
            }
            return null;
        }

        private static int CompareSavesNewestFirst(SaveSlotMetadata a, SaveSlotMetadata b)
        {
            if (ReferenceEquals(a, b)) return 0;
            if (a == null) return 1;
            if (b == null) return -1;

            int cmpTime = b.GetTimestampUtc().CompareTo(a.GetTimestampUtc());
            if (cmpTime != 0) return cmpTime;
            int cmpSeq = b.orderSequence.CompareTo(a.orderSequence);
            if (cmpSeq != 0) return cmpSeq;
            return string.Compare(a.slotId, b.slotId, StringComparison.OrdinalIgnoreCase);
        }

        private static int ParseAutosaveIndex(string slotId)
        {
            if (string.IsNullOrEmpty(slotId)) return 0;
            int lastUnderscore = slotId.LastIndexOf('_');
            if (lastUnderscore < 0 || lastUnderscore + 1 >= slotId.Length) return 0;
            if (int.TryParse(slotId.Substring(lastUnderscore + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int idx) &&
                idx >= 1 && idx <= RollingAutosaveCount)
            {
                return idx;
            }
            return 0;
        }

        // ----------------------------------------------------------------
        // O(1) File Envelope Check & Linear JSON Syntax Guard
        // ----------------------------------------------------------------

        public static bool ValidateJsonEnvelopeFast(string path, out long fileLength)
        {
            fileLength = 0;
            try
            {
                var fi = new FileInfo(path);
                if (!fi.Exists || fi.Length < 2) return false;
                fileLength = fi.Length;

                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    int first = -1;
                    int readCount = 0;
                    while (readCount < 256)
                    {
                        int b = fs.ReadByte();
                        if (b < 0) break;
                        readCount++;
                        // Skip UTF-8 BOM and whitespace
                        if (b == 0xEF || b == 0xBB || b == 0xBF) continue;
                        if (b == ' ' || b == '\t' || b == '\r' || b == '\n') continue;
                        first = b;
                        break;
                    }
                    if (first != '{') return false;

                    int last = -1;
                    long pos = fi.Length - 1;
                    int backCount = 0;
                    while (pos >= 0 && backCount < 256)
                    {
                        fs.Seek(pos, SeekOrigin.Begin);
                        int b = fs.ReadByte();
                        pos--;
                        backCount++;
                        if (b == ' ' || b == '\t' || b == '\r' || b == '\n' || b == 0) continue;
                        last = b;
                        break;
                    }
                    return last == '}';
                }
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Verifies balanced braces/brackets, closed strings, and top-level object boundaries so
        /// PureJsonReader's lenient loop never treats truncated save files as valid campaigns.
        /// </summary>
        public static bool ValidateJsonSyntax(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return false;
            int len = json.Length;
            int i = 0;
            if (json[0] == '\uFEFF') i = 1;
            while (i < len && char.IsWhiteSpace(json[i])) i++;
            if (i >= len || json[i] != '{') return false;

            int objDepth = 0;
            int arrDepth = 0;
            bool inString = false;
            bool escaped = false;
            bool rootClosed = false;

            for (; i < len; i++)
            {
                char c = json[i];
                if (inString)
                {
                    if (escaped)
                    {
                        escaped = false;
                    }
                    else if (c == '\\')
                    {
                        escaped = true;
                    }
                    else if (c == '"')
                    {
                        inString = false;
                    }
                    continue;
                }

                if (rootClosed)
                {
                    if (!char.IsWhiteSpace(c)) return false;
                    continue;
                }

                if (c == '"')
                {
                    inString = true;
                }
                else if (c == '{')
                {
                    objDepth++;
                }
                else if (c == '}')
                {
                    objDepth--;
                    if (objDepth < 0) return false;
                    if (objDepth == 0 && arrDepth == 0)
                        rootClosed = true;
                }
                else if (c == '[')
                {
                    arrDepth++;
                }
                else if (c == ']')
                {
                    arrDepth--;
                    if (arrDepth < 0) return false;
                }
            }

            return !inString && !escaped && rootClosed && objDepth == 0 && arrDepth == 0;
        }
    }
}
