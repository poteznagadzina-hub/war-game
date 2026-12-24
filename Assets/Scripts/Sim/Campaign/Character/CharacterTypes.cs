using System;

namespace WarGame.Campaign
{
    public enum CharacterGender
    {
        Male = 0,
        Female = 1,
        NonBinary = 2
    }

    public enum HairColor
    {
        Black = 0,
        DarkBrown = 1,
        Chestnut = 2,
        Auburn = 3,
        GoldenBlonde = 4,
        AshBlonde = 5,
        CopperRed = 6,
        Raven = 7
    }

    public enum EyeColor
    {
        Brown = 0,
        Hazel = 1,
        Amber = 2,
        Green = 3,
        Blue = 4,
        Grey = 5,
        SlateViolet = 6
    }

    public enum BodyBuild
    {
        Slender = 0,
        Lean = 1,
        Athletic = 2,
        Sturdy = 3,
        BroadShouldered = 4,
        Imposing = 5
    }

    public enum HairStyle
    {
        ShortCropped = 0,
        SweptBack = 1,
        LongFlowing = 2,
        Braided = 3,
        Topknot = 4,
        WavyShoulder = 5,
        PartedNeat = 6,
        Shaved = 7
    }

    public enum DistinguishingFeature
    {
        None = 0,
        DuelingScar = 1,
        SternBrow = 2,
        HighCheekbones = 3,
        SharpJaw = 4,
        SignetRing = 5,
        CleftChin = 6,
        SilverStreak = 7,
        SteadyGaze = 8
    }

    public enum SocialOrigin
    {
        LesserGentry = 0,
        MerchantBurgher = 1,
        BorderWarden = 2,
        CourtlyHouse = 3,
        FreeholderKnight = 4,
        ClericalScholar = 5
    }

    public enum Upbringing
    {
        MilitaryWard = 0,
        EstateSteward = 1,
        DiplomaticEnvoy = 2,
        ShadowApprentice = 3,
        TourneySquire = 4,
        GuildFactor = 5
    }

    public enum DefiningMoment
    {
        SavedTheVanguard = 0,
        OutwittedRivals = 1,
        HeldTheBridge = 2,
        BrokeredTruce = 3,
        ExposedPlot = 4,
        WonGrandTourney = 5
    }

    public enum Ambition
    {
        ForgingALegacy = 0,
        WealthAndTrade = 1,
        MarshalSupremacy = 2,
        CrownAndInfluence = 3,
        MasterOfWhispers = 4,
        DefenderOfTheRealm = 5
    }

    public enum LifeStage
    {
        Youth = 0,      // 14-17 (marriage locked)
        YoungAdult = 1, // 18-29
        Prime = 2,      // 30-49
        Mature = 3,     // 50-64 (graying hair)
        Elder = 4,      // 65-74 (silvered hair, death check 2%-8%)
        Frail = 5       // 75-95 (death check 12%-45%, forced pass at 95)
    }

    [Serializable]
    public class CharacterAttributes
    {
        public int martial = 3;
        public int stewardship = 3;
        public int diplomacy = 3;
        public int intrigue = 3;
        public int valor = 3;

        public CharacterAttributes Clone()
        {
            return new CharacterAttributes
            {
                martial = martial,
                stewardship = stewardship,
                diplomacy = diplomacy,
                intrigue = intrigue,
                valor = valor
            };
        }

        public int Total() => martial + stewardship + diplomacy + intrigue + valor;

        public int Get(int index)
        {
            switch (index)
            {
                case 0: return martial;
                case 1: return stewardship;
                case 2: return diplomacy;
                case 3: return intrigue;
                case 4: return valor;
                default: return CharacterCatalog.BaseAttributeValue;
            }
        }

        public void Set(int index, int value)
        {
            switch (index)
            {
                case 0: martial = value; break;
                case 1: stewardship = value; break;
                case 2: diplomacy = value; break;
                case 3: intrigue = value; break;
                case 4: valor = value; break;
            }
        }

        public void ClampAll(int min, int max)
        {
            martial = Math.Max(min, Math.Min(max, martial));
            stewardship = Math.Max(min, Math.Min(max, stewardship));
            diplomacy = Math.Max(min, Math.Min(max, diplomacy));
            intrigue = Math.Max(min, Math.Min(max, intrigue));
            valor = Math.Max(min, Math.Min(max, valor));
        }
    }

    [Serializable]
    public class CharacterProfile
    {
        public CharacterGender gender = CharacterGender.Male;
        public HairColor hairColor = HairColor.DarkBrown;
        public EyeColor eyeColor = EyeColor.Brown;
        public int heightCm = 175;
        public BodyBuild build = BodyBuild.Athletic;
        public HairStyle hairStyle = HairStyle.SweptBack;
        public DistinguishingFeature distinguishingFeature = DistinguishingFeature.None;

        public SocialOrigin socialOrigin = SocialOrigin.LesserGentry;
        public Upbringing upbringing = Upbringing.MilitaryWard;
        public DefiningMoment definingMoment = DefiningMoment.HeldTheBridge;
        public Ambition ambition = Ambition.ForgingALegacy;
        public string bio = string.Empty;

        public int birthYear = 550;
        public int birthMonth = 1;
        public int birthDay = 1;

        public bool isAlive = true;
        public int deathYear;
        public int deathMonth;
        public int deathDay;
        public string causeOfDeath = string.Empty;

        public int lastAgedYear;
        public int lastLifeStageNotified;
        public int startedYear = 576;
        public bool isMarried;
        public int spouseLordId = -1;

        public CharacterAttributes attributes = new CharacterAttributes();

        public int GetAge(Calendar cal)
        {
            if (cal == null)
                return Math.Max(0, 576 - birthYear);

            int refYear = isAlive ? cal.year : (deathYear > 0 ? deathYear : cal.year);
            int refMonth = isAlive ? cal.month : (deathMonth > 0 ? deathMonth : cal.month);
            int refDay = isAlive ? cal.day : (deathDay > 0 ? deathDay : cal.day);

            int age = refYear - birthYear;
            if (refMonth < birthMonth || (refMonth == birthMonth && refDay < birthDay))
            {
                age--;
            }
            return Math.Max(0, age);
        }

        public string GetBirthdayString()
        {
            var cal = new Calendar
            {
                year = birthYear,
                month = Math.Max(1, Math.Min(Calendar.MonthsPerYear, birthMonth)),
                day = Math.Max(1, Math.Min(Calendar.DaysPerMonth, birthDay))
            };
            return cal.GetDateString();
        }

        public string GetDeathDateString()
        {
            if (isAlive || deathYear <= 0) return string.Empty;
            var cal = new Calendar
            {
                year = deathYear,
                month = Math.Max(1, Math.Min(Calendar.MonthsPerYear, deathMonth)),
                day = Math.Max(1, Math.Min(Calendar.DaysPerMonth, deathDay))
            };
            return cal.GetDateString();
        }
    }

    [Serializable]
    public class CharacterCreationRequest
    {
        public CharacterGender gender = CharacterGender.Male;
        public HairColor hairColor = HairColor.DarkBrown;
        public EyeColor eyeColor = EyeColor.Brown;
        public int heightCm = 175;
        public BodyBuild build = BodyBuild.Athletic;
        public HairStyle hairStyle = HairStyle.SweptBack;
        public DistinguishingFeature distinguishingFeature = DistinguishingFeature.None;

        public int startingAge = 24;
        public int birthMonth = 1;
        public int birthDay = 1;

        public SocialOrigin socialOrigin = SocialOrigin.LesserGentry;
        public Upbringing upbringing = Upbringing.MilitaryWard;
        public DefiningMoment definingMoment = DefiningMoment.HeldTheBridge;
        public Ambition ambition = Ambition.ForgingALegacy;
        public string bio = string.Empty;

        public CharacterAttributes allocatedAttributes = new CharacterAttributes();

        public CharacterCreationRequest Clone()
        {
            return new CharacterCreationRequest
            {
                gender = gender,
                hairColor = hairColor,
                eyeColor = eyeColor,
                heightCm = heightCm,
                build = build,
                hairStyle = hairStyle,
                distinguishingFeature = distinguishingFeature,
                startingAge = startingAge,
                birthMonth = birthMonth,
                birthDay = birthDay,
                socialOrigin = socialOrigin,
                upbringing = upbringing,
                definingMoment = definingMoment,
                ambition = ambition,
                bio = bio ?? string.Empty,
                allocatedAttributes = allocatedAttributes != null ? allocatedAttributes.Clone() : new CharacterAttributes()
            };
        }
    }
}
