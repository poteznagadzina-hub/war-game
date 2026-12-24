using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    [Serializable]
    public class DynastyCharacter
    {
        public int charId;
        public string firstName;
        public string houseName;
        public string bannerColorHex = "#8E3B2E";
        public int kingdomId = -1;
        public int lordId = -1; // > 0 when this character is the head of a Great House (LordState)
        public int originHouseLordId = -1; // House lordId this character belongs to (head or family member)
        public Gender gender;
        public int age = 25;
        public int birthYear = 551;
        public int deathYear = -1;
        public bool isAlive = true;
        public bool isHeir;
        public bool isBastard;
        public bool isLegitimized;
        public float fertility = 0.65f; // 0..1

        public int fatherCharId = -1;
        public int motherCharId = -1;
        public int trueFatherCharId = -1; // Differs from fatherCharId when secret bastard parentage
        public int spouseCharId = -1;
        public int regentCharId = -1;

        public List<CharacterTrait> traits = new List<CharacterTrait>();
        public List<int> childCharIds = new List<int>();
        public List<int> siblingCharIds = new List<int>();

        public string FullName => string.IsNullOrEmpty(houseName) ? firstName : $"{firstName} of {houseName}";

        public bool HasTrait(CharacterTrait t)
        {
            if (traits == null) return false;
            for (int i = 0; i < traits.Count; i++)
            {
                if (traits[i] == t) return true;
            }
            return false;
        }

        public void AddTrait(CharacterTrait t)
        {
            if (traits == null) traits = new List<CharacterTrait>();
            if (!HasTrait(t)) traits.Add(t);
        }
    }

    [Serializable]
    public class CharacterBond
    {
        public int charAId;
        public int charBId;
        public int affection; // -100..100
        public int trust;     // -100..100
        public int respect;   // -100..100
        public int fear;      // -100..100
        public int rivalry;   // -100..100
        public List<BondType> bondTypes = new List<BondType>();

        public bool Matches(int a, int b)
        {
            return (charAId == a && charBId == b) || (charAId == b && charBId == a);
        }

        public bool HasBond(BondType type)
        {
            if (bondTypes == null) return false;
            for (int i = 0; i < bondTypes.Count; i++)
            {
                if (bondTypes[i] == type) return true;
            }
            return false;
        }

        public void AddBond(BondType type)
        {
            if (bondTypes == null) bondTypes = new List<BondType>();
            if (!HasBond(type)) bondTypes.Add(type);
        }

        public void RemoveBond(BondType type)
        {
            if (bondTypes == null) return;
            bondTypes.Remove(type);
        }

        public void ClampAxes()
        {
            affection = Clamp100(affection);
            trust = Clamp100(trust);
            respect = Clamp100(respect);
            fear = Clamp100(fear);
            rivalry = Clamp100(rivalry);
        }

        public int ComputeAggregateScore()
        {
            double raw = affection * 0.35 + trust * 0.35 + respect * 0.25 - rivalry * 0.45 - fear * 0.15;
            return Clamp100((int)Math.Round(raw));
        }

        private static int Clamp100(int v) => v < -100 ? -100 : (v > 100 ? 100 : v);
    }

    [Serializable]
    public class MarriageContract
    {
        public int contractId;
        public int charAId;
        public int charBId;
        public int houseALordId = -1;
        public int houseBLordId = -1;
        public int kingdomAId = -1;
        public int kingdomBId = -1;
        public float dowryGold;
        public bool isBetrothal;
        public bool isActive = true;
        public bool isDivorced;
        public DivorceReason divorceReason;
        public int createdDay;
        public int marriedDay = -1;
        public int endedDay = -1;
        public bool formedAlliance;

        public bool Involves(int charId) => charAId == charId || charBId == charId;

        public int GetOtherChar(int charId)
        {
            if (charAId == charId) return charBId;
            if (charBId == charId) return charAId;
            return -1;
        }
    }

    [Serializable]
    public class SecretRecord
    {
        public int secretId;
        public SecretKind kind;
        public int subjectCharId = -1;
        public int partnerCharId = -1;
        public int relatedChildCharId = -1;
        public int ownerHouseLordId = -1;
        public float discoveryRisk = 0.015f; // Daily discovery chance factor (0..1)
        public bool isDiscovered;
        public bool isExposed;
        public bool isHushed;
        public bool isBlackmailed;
        public int createdDay;
        public string summary;
    }

    [Serializable]
    public class IntriguePlot
    {
        public int plotId;
        public PlotKind kind;
        public int plotterCharId = -1;
        public int plotterHouseLordId = -1;
        public int targetCharId = -1;
        public int targetHouseLordId = -1;
        public int secondaryKingdomId = -1; // Used for BreakAlliance
        public float progress; // 0..100
        public float secrecy = 85f; // 0..100
        public bool isActive = true;
        public bool isExposed;
        public bool isCompleted;
        public int startedDay;
        public string summary;
    }

    [Serializable]
    public class BallChoice
    {
        public int choiceId;
        public BallChoiceAction action;
        public int targetCharId = -1;
        public int targetHouseLordId = -1;
        public string label;
        public string description;
    }

    [Serializable]
    public class BallSession
    {
        public int ballId;
        public int hostLordId = -1;
        public int hostCharId = -1;
        public string theme = "Grand Autumn Ball";
        public int dayHosted;
        public int round = 1;
        public int maxRounds = 3;
        public bool isActive = true;
        public float costGold;
        public string lastOutcome;
        public List<int> invitedHouseLordIds = new List<int>();
        public List<int> invitedCharIds = new List<int>();
        public List<BallChoice> choices = new List<BallChoice>();
    }

    [Serializable]
    public class DramaEventEntry
    {
        public int eventId;
        public int day;
        public string dateString;
        public string category; // Marriage, Ball, Affair, Intrigue, Succession, Feud, Divorce
        public int severity; // 1=minor, 2=notable, 3=scandal/crisis
        public int primaryCharId = -1;
        public int secondaryCharId = -1;
        public int houseLordId = -1;
        public string headline;
        public string details;
    }

    /// <summary>
    /// Root serializable state for the Dynasty, Family Tree, Relationships & Court Drama system.
    /// 100% flat JsonUtility-compatible (no Dictionaries or jagged arrays in serialized fields).
    /// </summary>
    [Serializable]
    public class DynastyState
    {
        public const int MaxDramaLogEntries = 200;

        public bool initialized;
        public int lastAgedYear = -1;

        public List<DynastyCharacter> characters = new List<DynastyCharacter>();
        public List<CharacterBond> bonds = new List<CharacterBond>();
        public List<MarriageContract> marriages = new List<MarriageContract>();
        public List<SecretRecord> secrets = new List<SecretRecord>();
        public List<IntriguePlot> plots = new List<IntriguePlot>();
        public bool hasActiveBall;
        public BallSession activeBall = new BallSession();
        public List<DramaEventEntry> dramaLog = new List<DramaEventEntry>();

        [NonSerialized] private Dictionary<int, DynastyCharacter> _charById;
        [NonSerialized] private Dictionary<int, DynastyCharacter> _headByLordId;
        [NonSerialized] private int _cachedCharCount = -1;

        public void RebuildCaches()
        {
            if (characters == null) characters = new List<DynastyCharacter>();
            if (bonds == null) bonds = new List<CharacterBond>();
            if (marriages == null) marriages = new List<MarriageContract>();
            if (secrets == null) secrets = new List<SecretRecord>();
            if (plots == null) plots = new List<IntriguePlot>();
            if (activeBall == null) activeBall = new BallSession();
            if (dramaLog == null) dramaLog = new List<DramaEventEntry>();

            _charById = new Dictionary<int, DynastyCharacter>(characters.Count + 8);
            _headByLordId = new Dictionary<int, DynastyCharacter>(64);

            for (int i = 0; i < characters.Count; i++)
            {
                DynastyCharacter c = characters[i];
                if (c == null) continue;
                _charById[c.charId] = c;
                if (c.isAlive && c.lordId > 0)
                {
                    _headByLordId[c.lordId] = c;
                }
            }
            _cachedCharCount = characters.Count;
        }

        public void InvalidateCaches()
        {
            _charById = null;
            _headByLordId = null;
            _cachedCharCount = -1;
        }

        public DynastyCharacter GetCharacter(int charId)
        {
            if (charId <= 0 || characters == null) return null;
            if (_charById == null || _cachedCharCount != characters.Count)
                RebuildCaches();
            return _charById.TryGetValue(charId, out DynastyCharacter c) ? c : null;
        }

        public DynastyCharacter GetHouseHead(int lordId)
        {
            if (lordId <= 0 || characters == null) return null;
            if (_headByLordId == null || _cachedCharCount != characters.Count)
                RebuildCaches();
            if (_headByLordId.TryGetValue(lordId, out DynastyCharacter c) && c != null && c.isAlive && c.lordId == lordId)
                return c;

            for (int i = 0; i < characters.Count; i++)
            {
                DynastyCharacter ch = characters[i];
                if (ch != null && ch.isAlive && ch.lordId == lordId)
                {
                    _headByLordId[lordId] = ch;
                    return ch;
                }
            }
            return null;
        }

        public CharacterBond FindBond(int charAId, int charBId)
        {
            if (bonds == null || charAId <= 0 || charBId <= 0 || charAId == charBId) return null;
            for (int i = 0; i < bonds.Count; i++)
            {
                if (bonds[i] != null && bonds[i].Matches(charAId, charBId))
                    return bonds[i];
            }
            return null;
        }

        public void AddDrama(CampaignState state, string category, int severity, string headline, string details,
            int primaryCharId = -1, int secondaryCharId = -1, int houseLordId = -1)
        {
            if (dramaLog == null) dramaLog = new List<DramaEventEntry>();
            int id = state != null ? state.AllocateId() : dramaLog.Count + 1;
            int day = state != null ? state.totalDays : 0;
            string dateStr = state != null ? state.GetDateString() : "";

            dramaLog.Add(new DramaEventEntry
            {
                eventId = id,
                day = day,
                dateString = dateStr,
                category = string.IsNullOrEmpty(category) ? "Court" : category,
                severity = Math.Max(1, Math.Min(3, severity)),
                primaryCharId = primaryCharId,
                secondaryCharId = secondaryCharId,
                houseLordId = houseLordId,
                headline = headline ?? string.Empty,
                details = details ?? string.Empty
            });

            if (dramaLog.Count > MaxDramaLogEntries)
                dramaLog.RemoveRange(0, dramaLog.Count - MaxDramaLogEntries);

            if (state != null && !string.IsNullOrEmpty(headline))
                state.AddLog($"Dynasty", headline);
        }
    }
}
