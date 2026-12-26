using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace WarGame.Campaign
{
    /// <summary>
    /// Lightweight JsonUtility-compatible sidecar metadata written alongside every campaign save
    /// so Save/Load lists populate instantaneously without deserializing full campaign states.
    /// </summary>
    [Serializable]
    public class SaveSlotMetadata
    {
        public const int CurrentSchemaVersion = 1;

        public string slotId = string.Empty;
        public string campaignRunId = string.Empty;
        public string saveName = string.Empty;
        public string houseName = string.Empty;
        public string rulerName = string.Empty;
        public string kingdomName = string.Empty;
        public string inGameDate = string.Empty;
        public float uncia;
        public bool isAutosave;
        public int autosaveSlotIndex; // 1..3 for rolling autosaves, 0 for manual
        public string realTimestampUtc = string.Empty; // ISO-8601 round-trip ("o")
        public long orderSequence; // monotonic tie-breaker for deterministic sort/rotation
        public int schemaVersion = CurrentSchemaVersion;
        public long fileSizeBytes;
        public bool isCorrupt;
        public string corruptReason = string.Empty;

        public DateTime GetTimestampUtc()
        {
            if (!string.IsNullOrEmpty(realTimestampUtc) &&
                DateTime.TryParse(
                    realTimestampUtc,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                    out DateTime parsed))
            {
                return parsed;
            }
            return DateTime.MinValue;
        }

        public void SetTimestampUtc(DateTime utc)
        {
            DateTime norm = utc.Kind == DateTimeKind.Utc ? utc : utc.ToUniversalTime();
            realTimestampUtc = norm.ToString("o", CultureInfo.InvariantCulture);
        }

        public CampaignSaveSlotMeta ToLegacyMeta()
        {
            return new CampaignSaveSlotMeta
            {
                slotName = slotId ?? string.Empty,
                saveName = string.IsNullOrEmpty(saveName) ? (slotId ?? string.Empty) : saveName,
                dateString = inGameDate ?? string.Empty,
                playerName = rulerName ?? string.Empty,
                kingdomName = kingdomName ?? string.Empty,
                lastWriteUtc = GetTimestampUtc()
            };
        }
    }

    /// <summary>
    /// Saves belonging to a single persistent Campaign/Dynasty run, sorted newest-first.
    /// </summary>
    public sealed class CampaignSaveGroup
    {
        public string campaignRunId = string.Empty;
        public string houseName = "Unknown House";
        public string kingdomName = string.Empty;
        public DateTime latestTimestampUtc = DateTime.MinValue;
        public long latestOrderSequence;
        public bool isUnrecoveredGroup;
        public List<SaveSlotMetadata> saves = new List<SaveSlotMetadata>();
    }

    /// <summary>
    /// Persistent campaign playthrough identity bound via ConditionalWeakTable and serialized
    /// as a top-level "campaignRun" sidecar so CampaignState.cs (>1,000L) remains untouched.
    /// Preserves dynasty grouping even across ruler succession and house-name shifts.
    /// </summary>
    [Serializable]
    public class CampaignRunIdentity
    {
        public string campaignRunId = string.Empty;
        public string dynastyHouseName = string.Empty;
        public int originYear = 576;

        public bool IsValid => !string.IsNullOrEmpty(campaignRunId);
    }

    public static class CampaignRunRegistry
    {
        private static readonly ConditionalWeakTable<CampaignState, CampaignRunIdentity> Table =
            new ConditionalWeakTable<CampaignState, CampaignRunIdentity>();

        public static CampaignRunIdentity InitializeNew(CampaignState state, string houseName)
        {
            if (state == null) return new CampaignRunIdentity();
            var id = new CampaignRunIdentity
            {
                campaignRunId = MintNewRunId(),
                dynastyHouseName = NormalizeHouseName(houseName, state),
                originYear = state.year > 0 ? state.year : 576
            };
            Attach(state, id);
            return id;
        }

        public static CampaignRunIdentity GetOrCreate(CampaignState state)
        {
            if (state == null) return new CampaignRunIdentity();
            if (Table.TryGetValue(state, out CampaignRunIdentity existing) && existing != null && existing.IsValid)
            {
                if (string.IsNullOrEmpty(existing.dynastyHouseName))
                    existing.dynastyHouseName = NormalizeHouseName(null, state);
                return existing;
            }

            string house = NormalizeHouseName(null, state);
            var fallback = new CampaignRunIdentity
            {
                campaignRunId = BuildLegacyRunId(state.seed, house),
                dynastyHouseName = house,
                originYear = state.year > 0 ? state.year : 576
            };
            Attach(state, fallback);
            return fallback;
        }

        public static bool TryGet(CampaignState state, out CampaignRunIdentity identity)
        {
            identity = null;
            if (state == null) return false;
            return Table.TryGetValue(state, out identity) && identity != null && identity.IsValid;
        }

        public static void Attach(CampaignState state, CampaignRunIdentity identity)
        {
            if (state == null) return;
            CampaignRunIdentity clean = identity != null && identity.IsValid
                ? new CampaignRunIdentity
                {
                    campaignRunId = SanitizeRunId(identity.campaignRunId),
                    dynastyHouseName = NormalizeHouseName(identity.dynastyHouseName, state),
                    originYear = identity.originYear > 0 ? identity.originYear : (state.year > 0 ? state.year : 576)
                }
                : new CampaignRunIdentity
                {
                    campaignRunId = BuildLegacyRunId(state.seed, NormalizeHouseName(null, state)),
                    dynastyHouseName = NormalizeHouseName(null, state),
                    originYear = state.year > 0 ? state.year : 576
                };

            Table.Remove(state);
            Table.Add(state, clean);
        }

        public static string MintNewRunId()
        {
            return "run_" + Guid.NewGuid().ToString("N").Substring(0, 12);
        }

        public static string BuildLegacyRunId(int seed, string houseName)
        {
            string h = CampaignSaveStore.SanitizeSlotName(string.IsNullOrEmpty(houseName) ? "house" : houseName);
            if (h.Length > 10) h = h.Substring(0, 10);
            int absSeed = seed & 0x7FFFFFFF;
            return $"leg_{absSeed % 999999}_{h.ToLowerInvariant()}";
        }

        public static string SanitizeRunId(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return MintNewRunId();
            var sb = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (char.IsLetterOrDigit(c) || c == '_' || c == '-')
                    sb.Append(c);
            }
            string cleaned = sb.ToString().Trim('_', '-');
            if (string.IsNullOrEmpty(cleaned)) return MintNewRunId();
            if (cleaned.Length > 24) cleaned = cleaned.Substring(0, 24);
            return cleaned;
        }

        private static string NormalizeHouseName(string preferred, CampaignState state)
        {
            if (!string.IsNullOrWhiteSpace(preferred))
                return FormatHouseDisplay(preferred.Trim());

            LordState player = state != null ? state.GetPlayerLord() : null;
            if (player != null && !string.IsNullOrWhiteSpace(player.houseName))
                return FormatHouseDisplay(player.houseName.Trim());

            return "House Unknown";
        }

        private static string FormatHouseDisplay(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "House Unknown";
            return raw.StartsWith("House ", StringComparison.OrdinalIgnoreCase) ? raw : "House " + raw;
        }
    }
}
