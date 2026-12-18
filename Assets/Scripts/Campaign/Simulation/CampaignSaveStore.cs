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
    public class CampaignSaveStore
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
            return CampaignJsonCodec.ToJson(state, prettyPrint);
        }

        public static CampaignState DeserializeFromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            CampaignState state = CampaignJsonCodec.FromJson<CampaignState>(json);
            if (state != null)
            {
                SanitizeLoadedState(state);
                state.RebuildLookupCaches();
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
    internal static class CampaignJsonCodec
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

        // ----------------------------------------------------------------
        // Pure-C# JsonUtility-compatible Writer
        // ----------------------------------------------------------------

        private static class PureJsonWriter
        {
            public static string Write(object value, bool pretty)
            {
                var sb = new StringBuilder(4096);
                WriteValue(sb, value, pretty, 0);
                return sb.ToString();
            }

            private static void WriteIndent(StringBuilder sb, bool pretty, int depth)
            {
                if (!pretty) return;
                sb.Append('\n');
                for (int i = 0; i < depth; i++) sb.Append("  ");
            }

            private static void WriteValue(StringBuilder sb, object value, bool pretty, int depth)
            {
                if (value == null)
                {
                    sb.Append("null");
                    return;
                }

                Type t = value.GetType();

                if (t == typeof(string))
                {
                    WriteString(sb, (string)value);
                    return;
                }
                if (t == typeof(bool))
                {
                    sb.Append((bool)value ? "true" : "false");
                    return;
                }
                if (t.IsEnum)
                {
                    sb.Append(Convert.ToInt32(value, CultureInfo.InvariantCulture));
                    return;
                }
                if (t == typeof(int))
                {
                    sb.Append(((int)value).ToString(CultureInfo.InvariantCulture));
                    return;
                }
                if (t == typeof(long))
                {
                    sb.Append(((long)value).ToString(CultureInfo.InvariantCulture));
                    return;
                }
                if (t == typeof(float))
                {
                    float fv = (float)value;
                    if (float.IsNaN(fv) || float.IsInfinity(fv)) fv = 0f;
                    sb.Append(fv.ToString("R", CultureInfo.InvariantCulture));
                    return;
                }
                if (t == typeof(double))
                {
                    double dv = (double)value;
                    if (double.IsNaN(dv) || double.IsInfinity(dv)) dv = 0.0;
                    sb.Append(dv.ToString("R", CultureInfo.InvariantCulture));
                    return;
                }
                if (t == typeof(short) || t == typeof(byte) || t == typeof(sbyte) || t == typeof(ushort) || t == typeof(uint) || t == typeof(ulong))
                {
                    sb.Append(Convert.ToString(value, CultureInfo.InvariantCulture));
                    return;
                }

                if (value is IList list)
                {
                    WriteList(sb, list, pretty, depth);
                    return;
                }

                WriteObject(sb, value, t, pretty, depth);
            }

            private static void WriteList(StringBuilder sb, IList list, bool pretty, int depth)
            {
                int count = list.Count;
                if (count == 0)
                {
                    sb.Append("[]");
                    return;
                }

                bool compactItems = count > 0 && IsPrimitiveOrString(list[0]);
                sb.Append('[');
                for (int i = 0; i < count; i++)
                {
                    if (i > 0) sb.Append(',');
                    if (!compactItems)
                        WriteIndent(sb, pretty, depth + 1);
                    else if (pretty && i > 0)
                        sb.Append(' ');
                    WriteValue(sb, list[i], pretty, depth + 1);
                }
                if (!compactItems)
                    WriteIndent(sb, pretty, depth);
                sb.Append(']');
            }

            private static bool IsPrimitiveOrString(object sample)
            {
                if (sample == null) return true;
                Type t = sample.GetType();
                return t.IsPrimitive || t.IsEnum || t == typeof(string);
            }

            private static void WriteObject(StringBuilder sb, object obj, Type type, bool pretty, int depth)
            {
                FieldInfo[] fields = GetSerializableFields(type);
                if (fields.Length == 0)
                {
                    sb.Append("{}");
                    return;
                }

                sb.Append('{');
                for (int i = 0; i < fields.Length; i++)
                {
                    if (i > 0) sb.Append(',');
                    WriteIndent(sb, pretty, depth + 1);
                    WriteString(sb, fields[i].Name);
                    sb.Append(pretty ? ": " : ":");
                    WriteValue(sb, fields[i].GetValue(obj), pretty, depth + 1);
                }
                WriteIndent(sb, pretty, depth);
                sb.Append('}');
            }

            private static void WriteString(StringBuilder sb, string s)
            {
                sb.Append('"');
                for (int i = 0; i < s.Length; i++)
                {
                    char c = s[i];
                    switch (c)
                    {
                        case '"': sb.Append("\\\""); break;
                        case '\\': sb.Append("\\\\"); break;
                        case '\b': sb.Append("\\b"); break;
                        case '\f': sb.Append("\\f"); break;
                        case '\n': sb.Append("\\n"); break;
                        case '\r': sb.Append("\\r"); break;
                        case '\t': sb.Append("\\t"); break;
                        default:
                            if (c < 0x20)
                            {
                                sb.Append("\\u");
                                sb.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                            }
                            else
                            {
                                sb.Append(c);
                            }
                            break;
                    }
                }
                sb.Append('"');
            }
        }

        // ----------------------------------------------------------------
        // Pure-C# Recursive-Descent JSON Reader
        // ----------------------------------------------------------------

        private struct PureJsonReader
        {
            private readonly string _json;
            private int _pos;

            private PureJsonReader(string json)
            {
                _json = json;
                _pos = 0;
            }

            public static object Read(string json, Type targetType)
            {
                var reader = new PureJsonReader(json);
                reader.SkipWhitespace();
                return reader.ReadValue(targetType);
            }

            private void SkipWhitespace()
            {
                while (_pos < _json.Length)
                {
                    char c = _json[_pos];
                    if (c == ' ' || c == '\t' || c == '\r' || c == '\n' || c == '\uFEFF')
                        _pos++;
                    else
                        break;
                }
            }

            private char Peek() => _pos < _json.Length ? _json[_pos] : '\0';

            private object ReadValue(Type targetType)
            {
                SkipWhitespace();
                char c = Peek();
                if (c == '\0') return GetDefault(targetType);

                if (c == 'n')
                {
                    ConsumeLiteral("null");
                    return GetDefault(targetType);
                }

                if (c == 't' || c == 'f')
                {
                    bool b = ReadBool();
                    if (targetType == typeof(bool)) return b;
                    if (targetType == typeof(string)) return b ? "true" : "false";
                    return b;
                }

                if (c == '"')
                {
                    string s = ReadString();
                    if (targetType == typeof(string)) return s;
                    if (targetType.IsEnum)
                    {
                        if (Enum.TryParse(targetType, s, true, out object parsed)) return parsed;
                        return GetDefault(targetType);
                    }
                    if (targetType == typeof(int) && int.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out int iv)) return iv;
                    if (targetType == typeof(float) && float.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out float fv)) return fv;
                    return s;
                }

                if (c == '{')
                {
                    return ReadObject(targetType);
                }

                if (c == '[')
                {
                    return ReadArray(targetType);
                }

                // Number
                string numStr = ReadNumberToken();
                return ConvertNumber(numStr, targetType);
            }

            private object ReadObject(Type targetType)
            {
                _pos++; // '{'
                SkipWhitespace();

                object instance = null;
                Dictionary<string, FieldInfo> fieldMap = null;
                bool isValidTarget = targetType != null && targetType != typeof(object);
                if (isValidTarget)
                {
                    instance = Activator.CreateInstance(targetType);
                    fieldMap = GetFieldMap(targetType);
                }

                if (Peek() == '}')
                {
                    _pos++;
                    return instance;
                }

                while (_pos < _json.Length)
                {
                    SkipWhitespace();
                    if (Peek() == '}')
                    {
                        _pos++;
                        break;
                    }

                    string key = ReadString();
                    SkipWhitespace();
                    if (Peek() == ':') _pos++;
                    SkipWhitespace();

                    if (fieldMap != null && fieldMap.TryGetValue(key, out FieldInfo fi))
                    {
                        object fieldVal = ReadValue(fi.FieldType);
                        if (fieldVal != null || !fi.FieldType.IsValueType)
                            fi.SetValue(instance, fieldVal);
                    }
                    else
                    {
                        SkipValue();
                    }

                    SkipWhitespace();
                    if (Peek() == ',')
                    {
                        _pos++;
                    }
                    else if (Peek() == '}')
                    {
                        _pos++;
                        break;
                    }
                    else
                    {
                        break;
                    }
                }

                return instance;
            }

            private object ReadArray(Type targetType)
            {
                _pos++; // '['
                SkipWhitespace();

                bool isArray = targetType != null && targetType.IsArray;
                bool isGenericList = targetType != null && targetType.IsGenericType &&
                                     targetType.GetGenericTypeDefinition() == typeof(List<>);
                Type elemType = isArray
                    ? targetType.GetElementType()
                    : (isGenericList ? targetType.GetGenericArguments()[0] : typeof(object));

                IList list = isGenericList
                    ? (IList)Activator.CreateInstance(targetType)
                    : new ArrayList();

                if (Peek() == ']')
                {
                    _pos++;
                    return FinalizeSequence(list, isArray, elemType);
                }

                while (_pos < _json.Length)
                {
                    SkipWhitespace();
                    if (Peek() == ']')
                    {
                        _pos++;
                        break;
                    }

                    object elem = ReadValue(elemType);
                    list.Add(elem);

                    SkipWhitespace();
                    if (Peek() == ',')
                    {
                        _pos++;
                    }
                    else if (Peek() == ']')
                    {
                        _pos++;
                        break;
                    }
                    else
                    {
                        break;
                    }
                }

                return FinalizeSequence(list, isArray, elemType);
            }

            private static object FinalizeSequence(IList list, bool isArray, Type elemType)
            {
                if (!isArray) return list;
                Array arr = Array.CreateInstance(elemType, list.Count);
                for (int i = 0; i < list.Count; i++)
                {
                    arr.SetValue(list[i], i);
                }
                return arr;
            }

            private void SkipValue()
            {
                SkipWhitespace();
                char c = Peek();
                if (c == '"') { ReadString(); return; }
                if (c == '{')
                {
                    _pos++;
                    SkipWhitespace();
                    while (_pos < _json.Length && Peek() != '}')
                    {
                        ReadString();
                        SkipWhitespace();
                        if (Peek() == ':') _pos++;
                        SkipValue();
                        SkipWhitespace();
                        if (Peek() == ',') _pos++;
                        SkipWhitespace();
                    }
                    if (Peek() == '}') _pos++;
                    return;
                }
                if (c == '[')
                {
                    _pos++;
                    SkipWhitespace();
                    while (_pos < _json.Length && Peek() != ']')
                    {
                        SkipValue();
                        SkipWhitespace();
                        if (Peek() == ',') _pos++;
                        SkipWhitespace();
                    }
                    if (Peek() == ']') _pos++;
                    return;
                }
                if (c == 't') { ConsumeLiteral("true"); return; }
                if (c == 'f') { ConsumeLiteral("false"); return; }
                if (c == 'n') { ConsumeLiteral("null"); return; }
                ReadNumberToken();
            }

            private bool ReadBool()
            {
                if (Peek() == 't')
                {
                    ConsumeLiteral("true");
                    return true;
                }
                ConsumeLiteral("false");
                return false;
            }

            private void ConsumeLiteral(string lit)
            {
                if (_pos + lit.Length <= _json.Length &&
                    string.Compare(_json, _pos, lit, 0, lit.Length, StringComparison.Ordinal) == 0)
                {
                    _pos += lit.Length;
                }
                else
                {
                    while (_pos < _json.Length && char.IsLetter(_json[_pos])) _pos++;
                }
            }

            private string ReadString()
            {
                if (Peek() != '"') return string.Empty;
                _pos++; // opening quote
                int start = _pos;
                StringBuilder sb = null;

                while (_pos < _json.Length)
                {
                    char c = _json[_pos++];
                    if (c == '"')
                    {
                        if (sb == null) return _json.Substring(start, _pos - start - 1);
                        return sb.ToString();
                    }

                    if (c == '\\')
                    {
                        if (sb == null)
                        {
                            sb = new StringBuilder(_pos - start + 16);
                            sb.Append(_json, start, _pos - start - 1);
                        }
                        if (_pos >= _json.Length) break;
                        char esc = _json[_pos++];
                        switch (esc)
                        {
                            case '"': sb.Append('"'); break;
                            case '\\': sb.Append('\\'); break;
                            case '/': sb.Append('/'); break;
                            case 'b': sb.Append('\b'); break;
                            case 'f': sb.Append('\f'); break;
                            case 'n': sb.Append('\n'); break;
                            case 'r': sb.Append('\r'); break;
                            case 't': sb.Append('\t'); break;
                            case 'u':
                                if (_pos + 4 <= _json.Length)
                                {
                                    string hex = _json.Substring(_pos, 4);
                                    if (int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                                        sb.Append((char)code);
                                    _pos += 4;
                                }
                                break;
                            default:
                                sb.Append(esc);
                                break;
                        }
                    }
                    else if (sb != null)
                    {
                        sb.Append(c);
                    }
                }

                return sb != null ? sb.ToString() : _json.Substring(start);
            }

            private string ReadNumberToken()
            {
                int start = _pos;
                while (_pos < _json.Length)
                {
                    char c = _json[_pos];
                    if ((c >= '0' && c <= '9') || c == '-' || c == '+' || c == '.' || c == 'e' || c == 'E')
                        _pos++;
                    else
                        break;
                }
                return _json.Substring(start, _pos - start);
            }

            private static object ConvertNumber(string token, Type targetType)
            {
                if (string.IsNullOrEmpty(token)) return GetDefault(targetType);

                if (targetType == typeof(int))
                {
                    if (int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out int iv)) return iv;
                    if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double dv)) return (int)Math.Round(dv);
                    return 0;
                }
                if (targetType == typeof(float))
                {
                    return float.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out float fv) ? fv : 0f;
                }
                if (targetType == typeof(double))
                {
                    return double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double dv) ? dv : 0.0;
                }
                if (targetType == typeof(long))
                {
                    if (long.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out long lv)) return lv;
                    if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double dv)) return (long)Math.Round(dv);
                    return 0L;
                }
                if (targetType.IsEnum)
                {
                    int iv = int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) ? parsed : 0;
                    return Enum.ToObject(targetType, iv);
                }
                if (targetType == typeof(bool))
                {
                    return token != "0";
                }
                if (targetType == typeof(string))
                {
                    return token;
                }
                return double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double fallback) ? (object)fallback : 0;
            }

            private static object GetDefault(Type t)
            {
                if (t == null || !t.IsValueType) return null;
                return Activator.CreateInstance(t);
            }
        }
    }
}
