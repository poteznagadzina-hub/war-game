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

        // --- Personal Stats & Attributes (synced to CharacterProfile on succession) ---
        public float beauty = 50f;              // 0..100 attractiveness
        public float education = 15f;           // 0..100 schooling/academic level
        public float renown;                    // Personal renown (war, works, degrees)
        public EducationDegree degree = EducationDegree.None;
        public int universityKingdomId = -1;    // Kingdom whose capital university granted/hosts degree
        public int martial = 3;                 // 1..15
        public int stewardship = 3;             // 1..15
        public int diplomacy = 3;               // 1..15
        public int intrigue = 3;                // 1..15
        public int valor = 3;                   // 1..15
        public float attrXpMartial;
        public float attrXpStewardship;
        public float attrXpDiplomacy;
        public float attrXpIntrigue;
        public float attrXpValor;

        // --- Training & Tutoring (stackable with University) ---
        public TrainingTrack activeTrainingTrack = TrainingTrack.None;
        public TutorTier tutorTier = TutorTier.None;
        public bool isSelfTrained;
        public int lastSelfTrainDay = -999;

        // --- Careers (adults 16+) ---
        public ChildCareer career = ChildCareer.None;
        public float careerXp;
        public int lastWorkDay = -999;

        // --- Courtship & Matchmaking ---
        public int lastCourtedDay = -999;
        public bool isMinorSuitor;
        public NobleRank nobleRank = NobleRank.Baron;

        // --- War Companion & Wounds ---
        public bool isWarCompanion;
        public bool isWounded;
        public int woundedUntilDay = -1;

        // --- House Council & Local Notables ---
        public bool isCouncilMember;
        public int councilHouseLordId = -1;
        public bool isLocalNotable;
        public float monthlyStipend;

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

        public int GetAttribute(TrainingTrack track)
        {
            switch (track)
            {
                case TrainingTrack.Martial: return martial;
                case TrainingTrack.Stewardship: return stewardship;
                case TrainingTrack.Diplomacy: return diplomacy;
                case TrainingTrack.Intrigue: return intrigue;
                case TrainingTrack.Valor: return valor;
                default: return 3;
            }
        }

        public void ClampStats()
        {
            beauty = beauty < 0f ? 0f : (beauty > 100f ? 100f : beauty);
            education = education < 0f ? 0f : (education > 100f ? 100f : education);
            renown = renown < 0f ? 0f : renown;
            martial = Math.Max(1, Math.Min(15, martial));
            stewardship = Math.Max(1, Math.Min(15, stewardship));
            diplomacy = Math.Max(1, Math.Min(15, diplomacy));
            intrigue = Math.Max(1, Math.Min(15, intrigue));
            valor = Math.Max(1, Math.Min(15, valor));
        }

        public void AddAttributeXp(TrainingTrack track, float amount)
        {
            if (amount <= 0f) return;
            switch (track)
            {
                case TrainingTrack.Martial:
                    attrXpMartial += amount;
                    while (attrXpMartial >= 100f && martial < 15) { attrXpMartial -= 100f; martial++; }
                    break;
                case TrainingTrack.Stewardship:
                    attrXpStewardship += amount;
                    while (attrXpStewardship >= 100f && stewardship < 15) { attrXpStewardship -= 100f; stewardship++; }
                    break;
                case TrainingTrack.Diplomacy:
                    attrXpDiplomacy += amount;
                    while (attrXpDiplomacy >= 100f && diplomacy < 15) { attrXpDiplomacy -= 100f; diplomacy++; }
                    break;
                case TrainingTrack.Intrigue:
                    attrXpIntrigue += amount;
                    while (attrXpIntrigue >= 100f && intrigue < 15) { attrXpIntrigue -= 100f; intrigue++; }
                    break;
                case TrainingTrack.Valor:
                    attrXpValor += amount;
                    while (attrXpValor >= 100f && valor < 15) { attrXpValor -= 100f; valor++; }
                    break;
                case TrainingTrack.Scholarship:
                    education = Math.Min(100f, education + amount * 0.25f);
                    break;
            }
            ClampStats();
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
        public float spySuccessBoost;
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

    [Serializable]
    public class PregnancyRecord
    {
        public int pregnancyId;
        public int motherCharId = -1;
        public int officialFatherCharId = -1;
        public int trueFatherCharId = -1;
        public bool isAffair;
        public int conceivedDay;
        public int daysElapsed;
        public int gestationDays = 270;
        public PregnancyStatus status = PregnancyStatus.Conceived;
        public bool revealed;
        public bool trimesterEventFired;
        public bool lateEventFired;
        public int newbornCharId = -1;
        public int secretId = -1;
    }

    [Serializable]
    public class UniversityEnrollment
    {
        public int enrollmentId;
        public int studentCharId = -1;
        public int universityKingdomId = -1;
        public UniversityField field;
        public int startDay;
        public int daysCompleted;
        public int durationDays = 360;
        public float tuitionPaid;
        public bool isActive = true;
        public bool isGraduated;
    }

    [Serializable]
    public class PublishedWorkRecord
    {
        public int workId;
        public int authorCharId = -1;
        public int houseLordId = -1;
        public ChildCareer career;
        public string title;
        public string qualityLabel; // Minor, Notable, Masterpiece
        public float qualityScore;  // 0..100
        public float renownAwarded;
        public float goldAwarded;
        public string kingdomBuff;
        public int publishedDay;
        public string dateString;
    }

    [Serializable]
    public class LocalNotableCandidate
    {
        public int candidateId;
        public string firstName;
        public string epithet;
        public Gender gender;
        public int age = 32;
        public int martial = 4;
        public int stewardship = 4;
        public int diplomacy = 4;
        public int intrigue = 4;
        public int valor = 4;
        public float education = 34f;
        public float beauty = 48f;
        public float monthlyStipend = 16f;
        public CharacterTrait traitA;
        public bool hasTraitB;
        public CharacterTrait traitB;
    }

    [Serializable]
    public class HouseManorState
    {
        public int houseLordId = -1;
        public int seatFiefId = -1;
        public int councilRoomLevel = 1;
        public int libraryLevel;
        public int banquetHallLevel;
        public int dungeonLevel;

        public bool hasActiveUpgrade;
        public ManorWingType upgradingWing;
        public int upgradeTargetLevel;
        public int upgradeDaysRemaining;
        public int upgradeTotalDays;

        public int lastNotableRefreshYear = -1;
        public List<int> councilMemberCharIds = new List<int>();
        public List<LocalNotableCandidate> notablePool = new List<LocalNotableCandidate>();

        public int GetWingLevel(ManorWingType wing)
        {
            switch (wing)
            {
                case ManorWingType.CouncilRoom: return councilRoomLevel;
                case ManorWingType.Library: return libraryLevel;
                case ManorWingType.BanquetHall: return banquetHallLevel;
                default: return 0;
            }
        }

        public void SetWingLevel(ManorWingType wing, int level)
        {
            int clamped = Math.Max(wing == ManorWingType.CouncilRoom ? 1 : 0, Math.Min(ManorAndCouncilCatalog.MaxWingLevel, level));
            switch (wing)
            {
                case ManorWingType.CouncilRoom: councilRoomLevel = clamped; break;
                case ManorWingType.Library: libraryLevel = clamped; break;
                case ManorWingType.BanquetHall: banquetHallLevel = clamped; break;
            }
        }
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
        public List<PregnancyRecord> pregnancies = new List<PregnancyRecord>();
        public List<UniversityEnrollment> enrollments = new List<UniversityEnrollment>();
        public List<PublishedWorkRecord> publishedWorks = new List<PublishedWorkRecord>();
        public List<HouseManorState> manors = new List<HouseManorState>();
        public List<CaptivityRecord> captives = new List<CaptivityRecord>();
        public List<CaptivityDebtIou> captivityDebtIous = new List<CaptivityDebtIou>();
        public List<BloodFeudRecord> bloodFeuds = new List<BloodFeudRecord>();
        public List<PeaceTreatyCaptivityClause> pendingPeaceClauses = new List<PeaceTreatyCaptivityClause>();
        public CampaignIntelState intel = new CampaignIntelState();
        public List<UniversityState> universities = new List<UniversityState>();
        public List<CompletedResearchRecord> houseResearchUnlocks = new List<CompletedResearchRecord>();
        public List<UniversityToastEntry> pendingUniversityToasts = new List<UniversityToastEntry>();
        public List<ActiveCourtshipRecord> courtships = new List<ActiveCourtshipRecord>();
        public List<TournamentState> tournaments = new List<TournamentState>();
        public List<TournamentHistoryRecord> tournamentHistory = new List<TournamentHistoryRecord>();
        public List<PendingRivalDuelRecord> pendingRivalDuels = new List<PendingRivalDuelRecord>();
        public List<CourtToastEntry> pendingCourtToasts = new List<CourtToastEntry>();
        public bool tournamentCalendarInitialized;
        public int lastTournamentSpawnSeasonKey = -1;
        public int lastSpendTimeDay = -999;

        [NonSerialized] private Dictionary<int, DynastyCharacter> _charById;
        [NonSerialized] private Dictionary<int, DynastyCharacter> _headByLordId;
        [NonSerialized] private Dictionary<int, HouseManorState> _manorByLordId;
        [NonSerialized] private Dictionary<int, CaptivityRecord> _activeCaptiveByCharId;
        [NonSerialized] private int _cachedCharCount = -1;
        [NonSerialized] private int _cachedManorCount = -1;
        [NonSerialized] private int _cachedCaptiveCount = -1;

        public void RebuildCaches()
        {
            if (characters == null) characters = new List<DynastyCharacter>();
            if (bonds == null) bonds = new List<CharacterBond>();
            if (marriages == null) marriages = new List<MarriageContract>();
            if (secrets == null) secrets = new List<SecretRecord>();
            if (plots == null) plots = new List<IntriguePlot>();
            if (activeBall == null) activeBall = new BallSession();
            if (dramaLog == null) dramaLog = new List<DramaEventEntry>();
            if (pregnancies == null) pregnancies = new List<PregnancyRecord>();
            if (enrollments == null) enrollments = new List<UniversityEnrollment>();
            if (publishedWorks == null) publishedWorks = new List<PublishedWorkRecord>();
            if (manors == null) manors = new List<HouseManorState>();
            if (captives == null) captives = new List<CaptivityRecord>();
            if (captivityDebtIous == null) captivityDebtIous = new List<CaptivityDebtIou>();
            if (bloodFeuds == null) bloodFeuds = new List<BloodFeudRecord>();
            if (pendingPeaceClauses == null) pendingPeaceClauses = new List<PeaceTreatyCaptivityClause>();
            if (intel == null) intel = new CampaignIntelState();
            intel.RebuildCaches();
            if (universities == null) universities = new List<UniversityState>();
            if (houseResearchUnlocks == null) houseResearchUnlocks = new List<CompletedResearchRecord>();
            if (pendingUniversityToasts == null) pendingUniversityToasts = new List<UniversityToastEntry>();
            if (courtships == null) courtships = new List<ActiveCourtshipRecord>();
            if (tournaments == null) tournaments = new List<TournamentState>();
            if (tournamentHistory == null) tournamentHistory = new List<TournamentHistoryRecord>();
            if (pendingRivalDuels == null) pendingRivalDuels = new List<PendingRivalDuelRecord>();
            if (pendingCourtToasts == null) pendingCourtToasts = new List<CourtToastEntry>();

            for (int i = 0; i < universities.Count; i++)
            {
                universities[i]?.EnsureLists();
            }
            for (int i = 0; i < courtships.Count; i++)
            {
                courtships[i]?.EnsureLists();
            }
            for (int i = 0; i < tournaments.Count; i++)
            {
                tournaments[i]?.EnsureLists();
            }

            _charById = new Dictionary<int, DynastyCharacter>(characters.Count + 8);
            _headByLordId = new Dictionary<int, DynastyCharacter>(64);
            _manorByLordId = new Dictionary<int, HouseManorState>(manors.Count + 8);
            _activeCaptiveByCharId = new Dictionary<int, CaptivityRecord>(captives.Count + 8);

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

            for (int i = 0; i < manors.Count; i++)
            {
                HouseManorState m = manors[i];
                if (m == null) continue;
                if (m.councilMemberCharIds == null) m.councilMemberCharIds = new List<int>();
                if (m.notablePool == null) m.notablePool = new List<LocalNotableCandidate>();
                if (m.houseLordId > 0) _manorByLordId[m.houseLordId] = m;
            }

            for (int i = 0; i < captives.Count; i++)
            {
                CaptivityRecord cap = captives[i];
                if (cap != null && cap.isActive && cap.captiveCharId > 0)
                    _activeCaptiveByCharId[cap.captiveCharId] = cap;
            }

            _cachedCharCount = characters.Count;
            _cachedManorCount = manors.Count;
            _cachedCaptiveCount = captives.Count;
        }

        public void InvalidateCaches()
        {
            _charById = null;
            _headByLordId = null;
            _manorByLordId = null;
            _activeCaptiveByCharId = null;
            _cachedCharCount = -1;
            _cachedManorCount = -1;
            _cachedCaptiveCount = -1;
        }

        public CaptivityRecord GetActiveCaptive(int charId)
        {
            if (charId <= 0 || captives == null) return null;
            if (_activeCaptiveByCharId == null || _cachedCaptiveCount != captives.Count)
                RebuildCaches();
            if (_activeCaptiveByCharId.TryGetValue(charId, out CaptivityRecord cap) && cap != null && cap.isActive && cap.captiveCharId == charId)
                return cap;
            return null;
        }

        public UniversityState GetUniversity(int universityId)
        {
            if (universityId <= 0 || universities == null) return null;
            for (int i = 0; i < universities.Count; i++)
            {
                if (universities[i] != null && universities[i].universityId == universityId)
                    return universities[i];
            }
            return null;
        }

        public UniversityState GetUniversityByCapitalKingdom(int kingdomId)
        {
            if (kingdomId <= 0 || universities == null) return null;
            for (int i = 0; i < universities.Count; i++)
            {
                UniversityState u = universities[i];
                if (u != null && u.kind == UniversityKind.Capital && u.capitalKingdomId == kingdomId)
                    return u;
            }
            return null;
        }

        public UniversityState GetUniversityAtFief(int fiefId)
        {
            if (fiefId <= 0 || universities == null) return null;
            for (int i = 0; i < universities.Count; i++)
            {
                if (universities[i] != null && universities[i].fiefId == fiefId)
                    return universities[i];
            }
            return null;
        }

        public void QueueUniversityToast(string message, int fiefId = -1)
        {
            if (string.IsNullOrEmpty(message)) return;
            if (pendingUniversityToasts == null) pendingUniversityToasts = new List<UniversityToastEntry>();
            pendingUniversityToasts.Add(new UniversityToastEntry { message = message, fiefId = fiefId });
            if (pendingUniversityToasts.Count > 12)
                pendingUniversityToasts.RemoveAt(0);
        }

        public HouseManorState GetManor(int houseLordId)
        {
            if (houseLordId <= 0 || manors == null) return null;
            if (_manorByLordId == null || _cachedManorCount != manors.Count)
                RebuildCaches();
            if (_manorByLordId.TryGetValue(houseLordId, out HouseManorState m) && m != null && m.houseLordId == houseLordId)
                return m;

            for (int i = 0; i < manors.Count; i++)
            {
                if (manors[i] != null && manors[i].houseLordId == houseLordId)
                {
                    _manorByLordId[houseLordId] = manors[i];
                    return manors[i];
                }
            }
            return null;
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
