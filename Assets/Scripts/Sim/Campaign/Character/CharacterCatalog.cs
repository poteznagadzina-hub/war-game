using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public struct LifepathBonus
    {
        public int martial;
        public int stewardship;
        public int diplomacy;
        public int intrigue;
        public int valor;
        public float gold;
        public float renown;
        public int opinionDelta;

        public static LifepathBonus operator +(LifepathBonus a, LifepathBonus b)
        {
            return new LifepathBonus
            {
                martial = a.martial + b.martial,
                stewardship = a.stewardship + b.stewardship,
                diplomacy = a.diplomacy + b.diplomacy,
                intrigue = a.intrigue + b.intrigue,
                valor = a.valor + b.valor,
                gold = a.gold + b.gold,
                renown = a.renown + b.renown,
                opinionDelta = a.opinionDelta + b.opinionDelta
            };
        }

        public string ToCompactSummary()
        {
            var parts = new List<string>();
            if (martial != 0) parts.Add($"{martial:+0;-0} Mar");
            if (stewardship != 0) parts.Add($"{stewardship:+0;-0} Stw");
            if (diplomacy != 0) parts.Add($"{diplomacy:+0;-0} Dip");
            if (intrigue != 0) parts.Add($"{intrigue:+0;-0} Int");
            if (valor != 0) parts.Add($"{valor:+0;-0} Val");
            if (Math.Abs(gold) > 0.01f) parts.Add($"{gold:+0;-0} u");
            if (Math.Abs(renown) > 0.01f) parts.Add($"{renown:+0;-0} Ren");
            if (opinionDelta != 0) parts.Add($"{opinionDelta:+0;-0} Opn");
            return parts.Count > 0 ? string.Join(", ", parts) : "Balanced";
        }
    }

    /// <summary>
    /// Static catalog of character creation options, lifepath bonuses, backstory generator,
    /// life stages, natural death probabilities, hair graying/silvering rules, and validation.
    /// </summary>
    public static class CharacterCatalog
    {
        public const int MinStartingAge = 14;
        public const int MaxStartingAge = 60;
        public const int AdultAge = 18;
        public const int MatureAge = 50;
        public const int ElderAge = 65;
        public const int FrailAge = 75;
        public const int MaxNaturalAge = 95;

        public const int MinHeightCm = 145;
        public const int MaxHeightCm = 210;
        public const int HeightStepCm = 5;

        public const int BaseAttributeValue = 3;
        public const int BaseSpendablePoints = 14;
        public const int MaxPreLifepathAttribute = 10;
        public const int HardAttributeCap = 12;
        public const int MaxBioLength = 320;

        public static readonly string[] AttributeNames =
        {
            "Martial", "Stewardship", "Diplomacy", "Intrigue", "Valor"
        };

        public static readonly string[] AttributeShortDescriptions =
        {
            "+2.5%/pt army power & +2%/pt morale",
            "+3%/pt fief tax & +2.5%/pt build speed",
            "+2/pt opinion & +2.5%/pt deal chance",
            "+3%/pt faction & motion resistance",
            "+4%/pt renown & +2%/pt commander bonus"
        };

        public static int[] GetHeightOptions()
        {
            int count = ((MaxHeightCm - MinHeightCm) / HeightStepCm) + 1;
            var arr = new int[count];
            for (int i = 0; i < count; i++)
                arr[i] = MinHeightCm + i * HeightStepCm;
            return arr;
        }

        public static List<string> GetHeightLabels()
        {
            int[] opts = GetHeightOptions();
            var list = new List<string>(opts.Length);
            for (int i = 0; i < opts.Length; i++)
                list.Add($"{opts[i]} cm");
            return list;
        }

        // ----------------------------------------------------------------
        // Age Bonuses, Life Stages & Natural Death Curves
        // ----------------------------------------------------------------

        public static int GetAgeAttributeBonus(int age)
        {
            int clamped = Math.Max(MinStartingAge, Math.Min(MaxStartingAge, age));
            return clamped > 20 ? (clamped - 20) / 10 : 0;
        }

        public static float GetAgeRenownBonus(int age)
        {
            int clamped = Math.Max(MinStartingAge, Math.Min(MaxStartingAge, age));
            return clamped > 20 ? ((clamped - 20) / 5) * 4f : 0f;
        }

        public static float GetAgeGoldBonus(int age)
        {
            int clamped = Math.Max(MinStartingAge, Math.Min(MaxStartingAge, age));
            return clamped > 20 ? ((clamped - 20) / 5) * 25f : 0f;
        }

        public static int GetMaxSpendablePoints(int age)
        {
            return BaseSpendablePoints + GetAgeAttributeBonus(age);
        }

        public static LifeStage GetLifeStage(int age)
        {
            if (age < AdultAge) return LifeStage.Youth;
            if (age < 30) return LifeStage.YoungAdult;
            if (age < MatureAge) return LifeStage.Prime;
            if (age < ElderAge) return LifeStage.Mature;
            if (age < FrailAge) return LifeStage.Elder;
            return LifeStage.Frail;
        }

        public static string GetLifeStageLabel(LifeStage stage)
        {
            switch (stage)
            {
                case LifeStage.Youth: return "Youth (14–17)";
                case LifeStage.YoungAdult: return "Young Adult (18–29)";
                case LifeStage.Prime: return "Prime (30–49)";
                case LifeStage.Mature: return "Mature (50–64)";
                case LifeStage.Elder: return "Elder (65–74)";
                case LifeStage.Frail: return "Frail (75–95)";
                default: return stage.ToString();
            }
        }

        public static string GetHealthWarningText(int age)
        {
            if (age < AdultAge)
                return "Underage: marriage locked until age 18.";
            if (age >= MaxNaturalAge)
                return "At the utmost limit of mortal years.";
            if (age >= FrailAge)
                return $"Frail health — high mortality risk ({GetAnnualNaturalDeathChance(age) * 100.0:0}%/yr).";
            if (age >= ElderAge)
                return $"Declining health & fertility — natural death risk ({GetAnnualNaturalDeathChance(age) * 100.0:0}%/yr).";
            if (age >= MatureAge)
                return "Hair graying; seasoned vigor remains steady.";
            return "Good health.";
        }

        public static double GetAnnualNaturalDeathChance(int age)
        {
            if (age < ElderAge) return 0.0;
            if (age >= MaxNaturalAge) return 1.0;

            if (age < FrailAge)
            {
                // Elder (65..74): rises smoothly from 2% to 8%
                double t = (age - ElderAge) / (double)(FrailAge - 1 - ElderAge);
                return 0.02 + t * 0.06;
            }
            else
            {
                // Frail (75..94): rises smoothly from 12% to 45%
                double t = (age - FrailAge) / (double)(MaxNaturalAge - 1 - FrailAge);
                return 0.12 + t * 0.33;
            }
        }

        // ----------------------------------------------------------------
        // Display Labels & Pronouns
        // ----------------------------------------------------------------

        public static string GetGenderLabel(CharacterGender gender)
        {
            switch (gender)
            {
                case CharacterGender.Male: return "Male";
                case CharacterGender.Female: return "Female";
                case CharacterGender.NonBinary: return "Non-binary";
                default: return gender.ToString();
            }
        }

        public static string GetSubjectPronoun(CharacterGender gender, bool capitalize = false)
        {
            string p = gender == CharacterGender.Female ? "she" : (gender == CharacterGender.NonBinary ? "they" : "he");
            return capitalize ? char.ToUpper(p[0]) + p.Substring(1) : p;
        }

        public static string GetObjectPronoun(CharacterGender gender)
        {
            return gender == CharacterGender.Female ? "her" : (gender == CharacterGender.NonBinary ? "them" : "him");
        }

        public static string GetPossessiveAdjective(CharacterGender gender)
        {
            return gender == CharacterGender.Female ? "her" : (gender == CharacterGender.NonBinary ? "their" : "his");
        }

        public static string GetHairColorName(HairColor color)
        {
            switch (color)
            {
                case HairColor.DarkBrown: return "Dark Brown";
                case HairColor.GoldenBlonde: return "Golden Blonde";
                case HairColor.AshBlonde: return "Ash Blonde";
                case HairColor.CopperRed: return "Copper Red";
                default: return color.ToString();
            }
        }

        /// <summary>
        /// Returns displayed hair color text reflecting age-related graying/silvering
        /// WITHOUT mutating the stored natural hairColor (preserved for future genetics).
        /// </summary>
        public static string GetDisplayedHairText(HairColor naturalColor, int age)
        {
            string baseName = GetHairColorName(naturalColor);
            if (age >= ElderAge) return $"{baseName} (silvered)";
            if (age >= MatureAge) return $"{baseName} (graying)";
            return baseName;
        }

        public static string GetEyeColorLabel(EyeColor color)
        {
            return color == EyeColor.SlateViolet ? "Slate Violet" : color.ToString();
        }

        public static string GetBuildLabel(BodyBuild build)
        {
            return build == BodyBuild.BroadShouldered ? "Broad-shouldered" : build.ToString();
        }

        public static string GetHairStyleLabel(HairStyle style)
        {
            switch (style)
            {
                case HairStyle.ShortCropped: return "Short-cropped";
                case HairStyle.SweptBack: return "Swept back";
                case HairStyle.LongFlowing: return "Long & flowing";
                case HairStyle.WavyShoulder: return "Wavy shoulder-length";
                case HairStyle.PartedNeat: return "Parted neatly";
                default: return style.ToString();
            }
        }

        public static string GetFeatureLabel(DistinguishingFeature feature)
        {
            switch (feature)
            {
                case DistinguishingFeature.None: return "None";
                case DistinguishingFeature.DuelingScar: return "Dueling scar";
                case DistinguishingFeature.SternBrow: return "Stern brow";
                case DistinguishingFeature.HighCheekbones: return "High cheekbones";
                case DistinguishingFeature.SharpJaw: return "Sharp jawline";
                case DistinguishingFeature.SignetRing: return "Worn signet ring";
                case DistinguishingFeature.CleftChin: return "Cleft chin";
                case DistinguishingFeature.SilverStreak: return "Natural silver streak";
                case DistinguishingFeature.SteadyGaze: return "Steady gaze";
                default: return feature.ToString();
            }
        }

        public static string GetSocialOriginLabel(SocialOrigin origin)
        {
            switch (origin)
            {
                case SocialOrigin.LesserGentry: return "Lesser Gentry";
                case SocialOrigin.MerchantBurgher: return "Merchant Burgher";
                case SocialOrigin.BorderWarden: return "Border Warden";
                case SocialOrigin.CourtlyHouse: return "Courtly House";
                case SocialOrigin.FreeholderKnight: return "Freeholder Knight";
                case SocialOrigin.ClericalScholar: return "Clerical Scholar";
                default: return origin.ToString();
            }
        }

        public static string GetUpbringingLabel(Upbringing upbringing)
        {
            switch (upbringing)
            {
                case Upbringing.MilitaryWard: return "Military Ward";
                case Upbringing.EstateSteward: return "Estate Steward";
                case Upbringing.DiplomaticEnvoy: return "Diplomatic Envoy";
                case Upbringing.ShadowApprentice: return "Shadow Apprentice";
                case Upbringing.TourneySquire: return "Tourney Squire";
                case Upbringing.GuildFactor: return "Guild Factor";
                default: return upbringing.ToString();
            }
        }

        public static string GetDefiningMomentLabel(DefiningMoment moment)
        {
            switch (moment)
            {
                case DefiningMoment.SavedTheVanguard: return "Saved the Vanguard";
                case DefiningMoment.OutwittedRivals: return "Outwitted Rivals";
                case DefiningMoment.HeldTheBridge: return "Held the Bridge";
                case DefiningMoment.BrokeredTruce: return "Brokered a Truce";
                case DefiningMoment.ExposedPlot: return "Exposed a Plot";
                case DefiningMoment.WonGrandTourney: return "Won the Grand Tourney";
                default: return moment.ToString();
            }
        }

        public static string GetAmbitionLabel(Ambition ambition)
        {
            switch (ambition)
            {
                case Ambition.ForgingALegacy: return "Forging a Legacy";
                case Ambition.WealthAndTrade: return "Wealth & Trade";
                case Ambition.MarshalSupremacy: return "Marshal Supremacy";
                case Ambition.CrownAndInfluence: return "Crown & Influence";
                case Ambition.MasterOfWhispers: return "Master of Whispers";
                case Ambition.DefenderOfTheRealm: return "Defender of the Realm";
                default: return ambition.ToString();
            }
        }

        // ----------------------------------------------------------------
        // Lifepath Bonuses & Backstory Generator
        // ----------------------------------------------------------------

        public static LifepathBonus GetOriginBonus(SocialOrigin origin)
        {
            switch (origin)
            {
                case SocialOrigin.LesserGentry: return new LifepathBonus { stewardship = 1, renown = 4f };
                case SocialOrigin.MerchantBurgher: return new LifepathBonus { stewardship = 1, gold = 120f };
                case SocialOrigin.BorderWarden: return new LifepathBonus { martial = 1, renown = 5f };
                case SocialOrigin.CourtlyHouse: return new LifepathBonus { diplomacy = 1, opinionDelta = 4 };
                case SocialOrigin.FreeholderKnight: return new LifepathBonus { valor = 1, martial = 1 };
                case SocialOrigin.ClericalScholar: return new LifepathBonus { intrigue = 1, diplomacy = 1 };
                default: return default;
            }
        }

        public static LifepathBonus GetUpbringingBonus(Upbringing upbringing)
        {
            switch (upbringing)
            {
                case Upbringing.MilitaryWard: return new LifepathBonus { martial = 1 };
                case Upbringing.EstateSteward: return new LifepathBonus { stewardship = 1, gold = 60f };
                case Upbringing.DiplomaticEnvoy: return new LifepathBonus { diplomacy = 1, opinionDelta = 3 };
                case Upbringing.ShadowApprentice: return new LifepathBonus { intrigue = 1 };
                case Upbringing.TourneySquire: return new LifepathBonus { valor = 1, renown = 5f };
                case Upbringing.GuildFactor: return new LifepathBonus { stewardship = 1, gold = 80f };
                default: return default;
            }
        }

        public static LifepathBonus GetDefiningMomentBonus(DefiningMoment moment)
        {
            switch (moment)
            {
                case DefiningMoment.SavedTheVanguard: return new LifepathBonus { martial = 1, renown = 6f };
                case DefiningMoment.OutwittedRivals: return new LifepathBonus { intrigue = 1, gold = 40f };
                case DefiningMoment.HeldTheBridge: return new LifepathBonus { valor = 1, renown = 8f };
                case DefiningMoment.BrokeredTruce: return new LifepathBonus { diplomacy = 1, opinionDelta = 5 };
                case DefiningMoment.ExposedPlot: return new LifepathBonus { intrigue = 1, opinionDelta = 2 };
                case DefiningMoment.WonGrandTourney: return new LifepathBonus { valor = 1, gold = 70f, renown = 6f };
                default: return default;
            }
        }

        public static LifepathBonus GetAmbitionBonus(Ambition ambition)
        {
            switch (ambition)
            {
                case Ambition.ForgingALegacy: return new LifepathBonus { renown = 8f };
                case Ambition.WealthAndTrade: return new LifepathBonus { gold = 100f };
                case Ambition.MarshalSupremacy: return new LifepathBonus { martial = 1 };
                case Ambition.CrownAndInfluence: return new LifepathBonus { diplomacy = 1 };
                case Ambition.MasterOfWhispers: return new LifepathBonus { intrigue = 1 };
                case Ambition.DefenderOfTheRealm: return new LifepathBonus { valor = 1 };
                default: return default;
            }
        }

        public static LifepathBonus GetTotalLifepathBonus(
            SocialOrigin origin, Upbringing upbringing, DefiningMoment moment, Ambition ambition)
        {
            return GetOriginBonus(origin) + GetUpbringingBonus(upbringing) +
                   GetDefiningMomentBonus(moment) + GetAmbitionBonus(ambition);
        }

        public static string BuildBackstorySummary(
            string name,
            CharacterGender gender,
            SocialOrigin origin,
            Upbringing upbringing,
            DefiningMoment moment,
            Ambition ambition)
        {
            string cleanName = string.IsNullOrWhiteSpace(name) ? "This noble" : name.Trim();
            string subj = GetSubjectPronoun(gender, capitalize: false);
            string poss = GetPossessiveAdjective(gender);
            string verb = gender == CharacterGender.NonBinary ? "were" : "was";
            string seek = gender == CharacterGender.NonBinary ? "seek" : "seeks";

            string originLine;
            switch (origin)
            {
                case SocialOrigin.MerchantBurgher: originLine = $"Born to prosperous burghers, {cleanName} learned the weight of coin before steel."; break;
                case SocialOrigin.BorderWarden: originLine = $"Raised along contested marches, {cleanName} grew up watching beacon fires along the frontier."; break;
                case SocialOrigin.CourtlyHouse: originLine = $"Scion of a refined courtly line, {cleanName} navigated whispered galleries from youth."; break;
                case SocialOrigin.FreeholderKnight: originLine = $"Descended from sworn freeholders, {cleanName} earned every oath on horseback."; break;
                case SocialOrigin.ClericalScholar: originLine = $"Tutored beside chroniclers and canonists, {cleanName} studied law, ledgers, and human frailty."; break;
                default: originLine = $"From modest gentry stock, {cleanName} knows the stubborn pride of lesser estates."; break;
            }

            string upbringingLine;
            switch (upbringing)
            {
                case Upbringing.EstateSteward: upbringingLine = $"As an estate steward, {subj} mastered granaries, rents, and civic works."; break;
                case Upbringing.DiplomaticEnvoy: upbringingLine = $"Trained as an envoy, {subj} turned wary rivals into cautious allies."; break;
                case Upbringing.ShadowApprentice: upbringingLine = $"Under quiet patrons, {subj} learned to read seals, rumors, and hidden leverage."; break;
                case Upbringing.TourneySquire: upbringingLine = $"Serving in the lists, {subj} honed courage beneath banners and crowd roars."; break;
                case Upbringing.GuildFactor: upbringingLine = $"Keeping guild accounts, {subj} built sharp instincts for trade and charters."; break;
                default: upbringingLine = $"Fostering as a military ward, {subj} drilled formation tactics and camp command."; break;
            }

            string momentLine;
            switch (moment)
            {
                case DefiningMoment.SavedTheVanguard: momentLine = $"{GetSubjectPronoun(gender, true)} earned renown by rallying a broken vanguard at dusk."; break;
                case DefiningMoment.OutwittedRivals: momentLine = $"{GetSubjectPronoun(gender, true)} outwitted elder rivals during a bitter council dispute."; break;
                case DefiningMoment.BrokeredTruce: momentLine = $"{GetSubjectPronoun(gender, true)} brokered a tense border truce before blades were drawn."; break;
                case DefiningMoment.ExposedPlot: momentLine = $"{GetSubjectPronoun(gender, true)} exposed a quiet conspiracy before it toppled {poss} patron."; break;
                case DefiningMoment.WonGrandTourney: momentLine = $"{GetSubjectPronoun(gender, true)} stunned the realm by winning the grand tourney."; break;
                default: momentLine = $"{GetSubjectPronoun(gender, true)} held a narrow stone bridge against impossible odds."; break;
            }

            string ambitionLine;
            switch (ambition)
            {
                case Ambition.WealthAndTrade: ambitionLine = $"Now {subj} {seek} flourishing markets and a treasury none can match."; break;
                case Ambition.MarshalSupremacy: ambitionLine = $"Now {subj} {seek} banners triumphant across every field of Congia."; break;
                case Ambition.CrownAndInfluence: ambitionLine = $"Now {subj} {seek} high office and the swaying voice of the council."; break;
                case Ambition.MasterOfWhispers: ambitionLine = $"Now {subj} {seek} unseen mastery over faction intrigue and secrets."; break;
                case Ambition.DefenderOfTheRealm: ambitionLine = $"Now {subj} {seek} to shield {poss} house and people from every storm."; break;
                default: ambitionLine = $"Now {subj} {seek} to carve an enduring legacy in the chronicles of Congia."; break;
            }

            _ = verb;
            return $"{originLine} {upbringingLine} {momentLine} {ambitionLine}";
        }

        // ----------------------------------------------------------------
        // Validation
        // ----------------------------------------------------------------

        public static bool ValidateCreationRequest(CharacterCreationRequest req, out string error)
        {
            error = null;
            if (req == null)
            {
                error = "Character creation request is missing.";
                return false;
            }

            if (req.startingAge < MinStartingAge || req.startingAge > MaxStartingAge)
            {
                error = $"Starting age must be between {MinStartingAge} and {MaxStartingAge}.";
                return false;
            }

            if (req.heightCm < MinHeightCm || req.heightCm > MaxHeightCm ||
                ((req.heightCm - MinHeightCm) % HeightStepCm) != 0)
            {
                error = $"Height must be between {MinHeightCm} and {MaxHeightCm} cm in {HeightStepCm} cm steps.";
                return false;
            }

            if (!Enum.IsDefined(typeof(CharacterGender), req.gender) ||
                !Enum.IsDefined(typeof(HairColor), req.hairColor) ||
                !Enum.IsDefined(typeof(EyeColor), req.eyeColor) ||
                !Enum.IsDefined(typeof(BodyBuild), req.build) ||
                !Enum.IsDefined(typeof(HairStyle), req.hairStyle) ||
                !Enum.IsDefined(typeof(DistinguishingFeature), req.distinguishingFeature) ||
                !Enum.IsDefined(typeof(SocialOrigin), req.socialOrigin) ||
                !Enum.IsDefined(typeof(Upbringing), req.upbringing) ||
                !Enum.IsDefined(typeof(DefiningMoment), req.definingMoment) ||
                !Enum.IsDefined(typeof(Ambition), req.ambition))
            {
                error = "One or more character selections are invalid.";
                return false;
            }

            if (req.allocatedAttributes == null)
            {
                error = "Allocated attributes are missing.";
                return false;
            }

            int spent = 0;
            for (int i = 0; i < 5; i++)
            {
                int val = req.allocatedAttributes.Get(i);
                if (val < BaseAttributeValue || val > MaxPreLifepathAttribute)
                {
                    error = $"{AttributeNames[i]} must be between {BaseAttributeValue} and {MaxPreLifepathAttribute} before lifepath bonuses.";
                    return false;
                }
                spent += (val - BaseAttributeValue);
            }

            int allowed = GetMaxSpendablePoints(req.startingAge);
            if (spent > allowed)
            {
                error = $"Attribute points overspent ({spent}/{allowed}).";
                return false;
            }

            return true;
        }
    }
}
