using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
#if UNITY_5_3_OR_NEWER
using UnityEngine;
#endif

namespace WarGame.Campaign
{
    public sealed class CampaignSaveSlotMeta
    {
        public string slotName;
        public string saveName;
        public string dateString;
        public string playerName;
        public string kingdomName;
        public DateTime lastWriteUtc;
    }

    /// <summary>
    /// Pure-C# JSON save/load manager for CampaignState.
    /// Defaults to Application.persistentDataPath/CampaignSaves inside Unity, and supports
    /// a custom save directory for ECall-free headless unit tests.
    /// </summary>
    public partial class CampaignSaveStore
    {
        public const string AutosaveSlotName = "autosave";
        private const string FileExtension = ".json";

        public string SaveDirectory { get; }

        public CampaignSaveStore(string customSaveDirectory = null)
        {
            SaveDirectory = !string.IsNullOrEmpty(customSaveDirectory)
                ? customSaveDirectory
                : GetDefaultSaveDirectory();
        }

        private static string GetDefaultSaveDirectory()
        {
#if UNITY_5_3_OR_NEWER
            try
            {
                return GetUnitySaveDirectory();
            }
            catch
            {
                // Fallback for headless .NET execution referencing Unity DLLs
            }
#endif
            return Path.Combine(Path.GetTempPath(), "WarGameCampaignSaves");
        }

#if UNITY_5_3_OR_NEWER
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string GetUnitySaveDirectory()
        {
            return Path.Combine(Application.persistentDataPath, "CampaignSaves");
        }
#endif

        public static string SanitizeSlotName(string slotName)
        {
            if (string.IsNullOrWhiteSpace(slotName)) return "slot_default";
            string trimmed = slotName.Trim();
            var sb = new StringBuilder(trimmed.Length);
            for (int i = 0; i < trimmed.Length; i++)
            {
                char c = trimmed[i];
                if (char.IsLetterOrDigit(c) || c == '_' || c == '-' || c == ' ')
                    sb.Append(c == ' ' ? '_' : c);
            }
            string cleaned = sb.ToString().Trim('_', '-');
            if (string.IsNullOrEmpty(cleaned)) cleaned = "slot_default";
            if (cleaned.Length > 64) cleaned = cleaned.Substring(0, 64);
            return cleaned;
        }

        public string GetSlotFilePath(string slotName)
        {
            return Path.Combine(SaveDirectory, SanitizeSlotName(slotName) + FileExtension);
        }

        public bool SaveSlot(string slotName, CampaignState state)
        {
            if (state == null) return false;
            try
            {
                if (!Directory.Exists(SaveDirectory))
                    Directory.CreateDirectory(SaveDirectory);

                string safeSlot = SanitizeSlotName(slotName);
                if (string.IsNullOrEmpty(state.saveName))
                    state.saveName = safeSlot;

                string path = Path.Combine(SaveDirectory, safeSlot + FileExtension);
                string tempPath = path + ".tmp";
                string json = SerializeToJson(state, true);

                File.WriteAllText(tempPath, json, Encoding.UTF8);
                if (File.Exists(path))
                    File.Delete(path);
                File.Move(tempPath, path);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public CampaignState LoadSlot(string slotName)
        {
            try
            {
                string path = GetSlotFilePath(slotName);
                if (!File.Exists(path)) return null;
                string json = File.ReadAllText(path, Encoding.UTF8);
                CampaignState state = DeserializeFromJson(json);
                if (state != null)
                {
                    SanitizeLoadedState(state);
                    state.RebuildLookupCaches();
                }
                return state;
            }
            catch
            {
                return null;
            }
        }

        public bool SlotExists(string slotName)
        {
            return File.Exists(GetSlotFilePath(slotName));
        }

        public List<string> ListSlots()
        {
            var result = new List<string>();
            try
            {
                if (!Directory.Exists(SaveDirectory)) return result;
                var files = new DirectoryInfo(SaveDirectory).GetFiles("*" + FileExtension);
                Array.Sort(files, (a, b) => b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc));
                for (int i = 0; i < files.Length; i++)
                {
                    string name = Path.GetFileNameWithoutExtension(files[i].Name);
                    if (!string.IsNullOrEmpty(name))
                        result.Add(name);
                }
            }
            catch
            {
                // Return empty list on IO error
            }
            return result;
        }

        public List<CampaignSaveSlotMeta> ListSlotMetadata()
        {
            var metas = new List<CampaignSaveSlotMeta>();
            List<string> slots = ListSlots();
            for (int i = 0; i < slots.Count; i++)
            {
                string slot = slots[i];
                string path = GetSlotFilePath(slot);
                var meta = new CampaignSaveSlotMeta
                {
                    slotName = slot,
                    saveName = slot,
                    dateString = string.Empty,
                    playerName = string.Empty,
                    kingdomName = string.Empty,
                    lastWriteUtc = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue
                };

                CampaignState st = LoadSlot(slot);
                if (st != null)
                {
                    meta.saveName = string.IsNullOrEmpty(st.saveName) ? slot : st.saveName;
                    meta.dateString = st.GetDateString();
                    LordState player = st.GetPlayerLord();
                    if (player != null)
                    {
                        meta.playerName = player.name;
                        KingdomState k = st.GetKingdom(player.kingdomId);
                        if (k != null) meta.kingdomName = k.name;
                    }
                }
                metas.Add(meta);
            }
            return metas;
        }

        public bool DeleteSlot(string slotName)
        {
            try
            {
                string path = GetSlotFilePath(slotName);
                if (!File.Exists(path)) return false;
                File.Delete(path);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public bool HasAutosave() => SlotExists(AutosaveSlotName);

        public bool SaveAutosave(CampaignState state) => SaveSlot(AutosaveSlotName, state);

        public CampaignState LoadAutosave() => LoadSlot(AutosaveSlotName);

        public static string SerializeToJson(CampaignState state, bool prettyPrint = true)
        {
            if (state == null) return "{}";
            PruneMultiGenHistory(state);
            string withRegiments = CampaignSaveStoreRegiments.SerializeStateWithRegiments(state, prettyPrint);
            string withRogues = InjectRogueJson(withRegiments, state, prettyPrint);
            string withStats = InjectStatsJson(withRogues, state, prettyPrint);
            string withQuests = InjectQuestsJson(withStats, state, prettyPrint);
            string withFlags = InjectFeatureFlagsJson(withQuests, state, prettyPrint);
            string withAlerts = InjectAlertsJson(withFlags, state, prettyPrint);
            return InjectGrandStoryJson(withAlerts, state, prettyPrint);
        }

        public static CampaignState DeserializeFromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            CampaignState state = CampaignJsonCodec.FromJson<CampaignState>(json);
            if (state != null)
            {
                // Phase 1: deserialize & sanitize core entity lists and side-cars
                SanitizeLoadedState(state);
                state.RebuildLookupCaches();
                CampaignSaveStoreRegiments.LoadRegimentsIntoState(state, json);
                RestoreRogueJson(json, state);
                RestoreStatsJson(json, state);
                RestoreQuestsJson(json, state);
                RestoreFeatureFlagsJson(json, state);
                RestoreAlertsJson(json, state);
                RestoreGrandStoryJson(json, state);

                // Phase 2: resolve cross-references & prune unreferenced dead low-born NPCs/logs
                ResolveLoadedCrossReferences(state);
                PruneMultiGenHistory(state);
            }
            return state;
        }

        private static void SanitizeLoadedState(CampaignState s)
        {
            if (s.kingdoms == null) s.kingdoms = new List<KingdomState>();
            if (s.fiefs == null) s.fiefs = new List<FiefState>();
            if (s.lords == null) s.lords = new List<LordState>();
            if (s.wars == null) s.wars = new List<WarState>();
            if (s.truces == null) s.truces = new List<TruceState>();
            if (s.reparations == null) s.reparations = new List<ReparationState>();
            if (s.tradeDeals == null) s.tradeDeals = new List<KingdomTradeDeal>();
            if (s.tradeCharters == null) s.tradeCharters = new List<LordTradeCharter>();
            if (s.motions == null) s.motions = new List<PoliticalMotion>();
            if (s.clanChallenges == null) s.clanChallenges = new List<ClanChallengeEvent>();
            if (s.activeEncounter == null) s.activeEncounter = new PendingEncounter();
            if (s.chronicle == null) s.chronicle = new List<CampaignLogEntry>();
            if (s.economy == null) s.economy = new EconomyState();
            if (s.economy.markets == null) s.economy.markets = new List<MarketState>();
            if (s.economy.routes == null) s.economy.routes = new List<MarketRouteEdge>();
            if (s.economy.fiefs == null) s.economy.fiefs = new List<FiefEconomyState>();
            if (s.economy.kingdomFiscals == null) s.economy.kingdomFiscals = new List<KingdomFiscalState>();
            if (s.economy.loans == null) s.economy.loans = new List<LoanState>();
            if (s.economy.caravans == null) s.economy.caravans = new List<TradeCaravan>();
            if (s.economy.playerArmyCargo == null) s.economy.playerArmyCargo = new List<WarehouseSlot>();
            s.economy.RebuildCaches();
            if (s.dynasty == null) s.dynasty = new DynastyState();
            if (s.dynasty.characters == null) s.dynasty.characters = new List<DynastyCharacter>();
            if (s.dynasty.bonds == null) s.dynasty.bonds = new List<CharacterBond>();
            if (s.dynasty.marriages == null) s.dynasty.marriages = new List<MarriageContract>();
            if (s.dynasty.secrets == null) s.dynasty.secrets = new List<SecretRecord>();
            if (s.dynasty.plots == null) s.dynasty.plots = new List<IntriguePlot>();
            if (s.dynasty.activeBall == null) s.dynasty.activeBall = new BallSession();
            if (s.dynasty.dramaLog == null) s.dynasty.dramaLog = new List<DramaEventEntry>();
            if (s.dynasty.captives == null) s.dynasty.captives = new List<CaptivityRecord>();
            if (s.dynasty.captivityDebtIous == null) s.dynasty.captivityDebtIous = new List<CaptivityDebtIou>();
            if (s.dynasty.bloodFeuds == null) s.dynasty.bloodFeuds = new List<BloodFeudRecord>();
            if (s.dynasty.pendingPeaceClauses == null) s.dynasty.pendingPeaceClauses = new List<PeaceTreatyCaptivityClause>();
            if (s.dynasty.intel == null) s.dynasty.intel = new CampaignIntelState();
            if (s.dynasty.intel.snapshots == null) s.dynasty.intel.snapshots = new List<FactionIntelSnapshot>();
            if (s.dynasty.intel.pendingReports == null) s.dynasty.intel.pendingReports = new List<PendingIntelReport>();
            if (s.dynasty.intel.spyNetworks == null) s.dynasty.intel.spyNetworks = new List<SpyNetworkState>();
            if (s.dynasty.intel.counterIntel == null) s.dynasty.intel.counterIntel = new List<KingdomCounterIntelState>();
            if (s.dynasty.intel.siegeSabotages == null) s.dynasty.intel.siegeSabotages = new List<SiegeSabotageEntry>();
            s.dynasty.intel.RebuildCaches();
            if (s.dynasty.universities == null) s.dynasty.universities = new List<UniversityState>();
            if (s.dynasty.houseResearchUnlocks == null) s.dynasty.houseResearchUnlocks = new List<CompletedResearchRecord>();
            if (s.dynasty.pendingUniversityToasts == null) s.dynasty.pendingUniversityToasts = new List<UniversityToastEntry>();
            if (s.dynasty.courtships == null) s.dynasty.courtships = new List<ActiveCourtshipRecord>();
            if (s.dynasty.tournaments == null) s.dynasty.tournaments = new List<TournamentState>();
            if (s.dynasty.tournamentHistory == null) s.dynasty.tournamentHistory = new List<TournamentHistoryRecord>();
            if (s.dynasty.pendingRivalDuels == null) s.dynasty.pendingRivalDuels = new List<PendingRivalDuelRecord>();
            if (s.dynasty.pendingCourtToasts == null) s.dynasty.pendingCourtToasts = new List<CourtToastEntry>();
            for (int u = 0; u < s.dynasty.universities.Count; u++)
                s.dynasty.universities[u]?.EnsureLists();
            for (int ci = 0; ci < s.dynasty.courtships.Count; ci++)
                s.dynasty.courtships[ci]?.EnsureLists();
            for (int ti = 0; ti < s.dynasty.tournaments.Count; ti++)
                s.dynasty.tournaments[ti]?.EnsureLists();
            s.dynasty.RebuildCaches();

            for (int i = 0; i < s.kingdoms.Count; i++)
            {
                KingdomState k = s.kingdoms[i];
                if (k == null) continue;
                if (k.relations == null) k.relations = new List<KingdomRelationEntry>();
                if (k.tariffs == null) k.tariffs = new List<KingdomTariffEntry>();
                if (k.factions == null) k.factions = new List<PoliticalFaction>();
            }

            for (int i = 0; i < s.fiefs.Count; i++)
            {
                FiefState f = s.fiefs[i];
                if (f == null) continue;
                if (f.buildings == null) f.buildings = new List<BuildingSlotState>();
                if (f.activeConstruction == null) f.activeConstruction = new ConstructionOrder();
                if (f.siege == null) f.siege = new SiegeState();
                if (f.warContributions == null) f.warContributions = new List<LordContributionEntry>();
            }

            for (int i = 0; i < s.lords.Count; i++)
            {
                LordState l = s.lords[i];
                if (l == null) continue;
                if (l.army == null) l.army = new CampaignArmyState();
                if (l.army.pathFiefIds == null) l.army.pathFiefIds = new List<int>();
                if (l.army.squads == null) l.army.squads = new List<CampaignSquadEntry>();
                if (l.relations == null) l.relations = new List<LordRelationEntry>();
            }

            for (int i = 0; i < s.wars.Count; i++)
            {
                WarState w = s.wars[i];
                if (w == null) continue;
                if (w.attackerKingdomIds == null) w.attackerKingdomIds = new List<int>();
                if (w.defenderKingdomIds == null) w.defenderKingdomIds = new List<int>();
                if (w.contributions == null) w.contributions = new List<LordContributionEntry>();
            }

            for (int i = 0; i < s.motions.Count; i++)
            {
                PoliticalMotion m = s.motions[i];
                if (m == null) continue;
                if (m.peaceDraft == null) m.peaceDraft = new PeaceTreatyDraft();
                if (m.peaceDraft.cededFiefIds == null) m.peaceDraft.cededFiefIds = new List<int>();
                if (m.peaceDraft.liberatedVassalKingdomIds == null) m.peaceDraft.liberatedVassalKingdomIds = new List<int>();
                if (m.nomineeLordIds == null) m.nomineeLordIds = new List<int>();
                if (m.votes == null) m.votes = new List<MotionVoteEntry>();
            }
        }
    }

    /// <summary>
    /// Dual-mode JSON serializer/deserializer: uses UnityEngine.JsonUtility when running inside
    /// Unity, and transparently falls back to a 100% JsonUtility-compatible pure-C# codec in
    /// headless .NET test environments where Unity ECalls are unavailable.
    /// </summary>
    internal static partial class CampaignJsonCodec
    {
        private static bool _unityJsonUnavailable;

        public static string ToJson(object obj, bool prettyPrint = true)
        {
            if (obj == null) return "null";

#if UNITY_5_3_OR_NEWER
            if (!_unityJsonUnavailable)
            {
                try
                {
                    return UnityToJson(obj, prettyPrint);
                }
                catch
                {
                    _unityJsonUnavailable = true;
                }
            }
#endif
            return PureJsonWriter.Write(obj, prettyPrint);
        }

        public static T FromJson<T>(string json) where T : class, new()
        {
            if (string.IsNullOrWhiteSpace(json)) return null;

#if UNITY_5_3_OR_NEWER
            if (!_unityJsonUnavailable)
            {
                try
                {
                    return UnityFromJson<T>(json);
                }
                catch
                {
                    _unityJsonUnavailable = true;
                }
            }
#endif
            return (T)PureJsonReader.Read(json, typeof(T));
        }

#if UNITY_5_3_OR_NEWER
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string UnityToJson(object obj, bool prettyPrint)
        {
            return JsonUtility.ToJson(obj, prettyPrint);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static T UnityFromJson<T>(string json)
        {
            return JsonUtility.FromJson<T>(json);
        }
#endif

        // ----------------------------------------------------------------
        // Reflection field cache shared by writer & reader
        // ----------------------------------------------------------------

        private static readonly Dictionary<Type, FieldInfo[]> SerializedFieldCache = new Dictionary<Type, FieldInfo[]>();
        private static readonly Dictionary<Type, Dictionary<string, FieldInfo>> FieldMapCache = new Dictionary<Type, Dictionary<string, FieldInfo>>();
        private static readonly object CacheLock = new object();

        private static FieldInfo[] GetSerializableFields(Type type)
        {
            lock (CacheLock)
            {
                if (SerializedFieldCache.TryGetValue(type, out FieldInfo[] cached))
                    return cached;

                FieldInfo[] raw = type.GetFields(BindingFlags.Public | BindingFlags.Instance);
                var list = new List<FieldInfo>(raw.Length);
                for (int i = 0; i < raw.Length; i++)
                {
                    FieldInfo f = raw[i];
                    if (f.IsInitOnly || f.IsLiteral) continue;
                    if (Attribute.IsDefined(f, typeof(NonSerializedAttribute))) continue;
                    list.Add(f);
                }

                FieldInfo[] result = list.ToArray();
                SerializedFieldCache[type] = result;
                return result;
            }
        }

        private static Dictionary<string, FieldInfo> GetFieldMap(Type type)
        {
            lock (CacheLock)
            {
                if (FieldMapCache.TryGetValue(type, out Dictionary<string, FieldInfo> cached))
                    return cached;

                FieldInfo[] fields = GetSerializableFields(type);
                var map = new Dictionary<string, FieldInfo>(fields.Length, StringComparer.Ordinal);
                for (int i = 0; i < fields.Length; i++)
                {
                    map[fields[i].Name] = fields[i];
                }
                FieldMapCache[type] = map;
                return map;
            }
        }

    }
}
