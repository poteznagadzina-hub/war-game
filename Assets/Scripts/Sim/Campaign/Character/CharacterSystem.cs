using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Pure-C# character lifecycle, birthday aging, natural death, successor replacement,
    /// marriage/adulthood gating, and attribute modifier helpers for all lords.
    /// </summary>
    public static class CharacterSystem
    {
        private static readonly string[] SuccessorFirstNames =
        {
            "Alaric", "Beatrice", "Cedric", "Daphne", "Edmund", "Freya", "Godfrey", "Helena",
            "Ivar", "Juliana", "Kaelen", "Linnea", "Marcus", "Nadia", "Oswald", "Phillipa",
            "Quentin", "Rowena", "Soren", "Tamsin", "Ulric", "Valeria", "Willem", "Yvette"
        };

        // ----------------------------------------------------------------
        // Attribute Modifier Helpers (safe default at attr = 3 -> neutral)
        // ----------------------------------------------------------------

        public static int GetAttribute(LordState lord, int index)
        {
            if (lord == null || lord.profile == null || lord.profile.attributes == null)
                return CharacterCatalog.BaseAttributeValue;
            return Math.Max(1, Math.Min(CharacterCatalog.HardAttributeCap, lord.profile.attributes.Get(index)));
        }

        public static int GetMartial(LordState lord) => GetAttribute(lord, 0);
        public static int GetStewardship(LordState lord) => GetAttribute(lord, 1);
        public static int GetDiplomacy(LordState lord) => GetAttribute(lord, 2);
        public static int GetIntrigue(LordState lord) => GetAttribute(lord, 3);
        public static int GetValor(LordState lord) => GetAttribute(lord, 4);

        /// <summary>Martial: +2.5%/pt above 3 for army power / auto-resolve.</summary>
        public static float GetMartialPowerMultiplier(LordState lord)
        {
            return Math.Max(0.85f, 1f + (GetMartial(lord) - CharacterCatalog.BaseAttributeValue) * 0.025f);
        }

        /// <summary>Martial: +2%/pt above 3 for morale.</summary>
        public static float GetMartialMoraleMultiplier(LordState lord)
        {
            return Math.Max(0.85f, 1f + (GetMartial(lord) - CharacterCatalog.BaseAttributeValue) * 0.02f);
        }

        /// <summary>Stewardship: +3%/pt above 3 for fief tax income.</summary>
        public static float GetStewardshipTaxMultiplier(LordState lord)
        {
            return Math.Max(0.85f, 1f + (GetStewardship(lord) - CharacterCatalog.BaseAttributeValue) * 0.03f);
        }

        /// <summary>Stewardship: +2.5%/pt above 3 build speed (divides construction duration).</summary>
        public static float GetStewardshipBuildSpeedMultiplier(LordState lord)
        {
            return Math.Max(0.85f, 1f + (GetStewardship(lord) - CharacterCatalog.BaseAttributeValue) * 0.025f);
        }

        /// <summary>Diplomacy: +2 opinion per point above 3.</summary>
        public static int GetDiplomacyOpinionBonus(LordState lord)
        {
            return (GetDiplomacy(lord) - CharacterCatalog.BaseAttributeValue) * 2;
        }

        /// <summary>Diplomacy: +2.5%/pt above 3 deal/peace acceptance bonus.</summary>
        public static float GetDiplomacyDealChanceBonus(LordState lord)
        {
            return (GetDiplomacy(lord) - CharacterCatalog.BaseAttributeValue) * 0.025f;
        }

        /// <summary>Intrigue: +3%/pt above 3 faction pressure / hostile motion resistance (returns damage/pressure scale).</summary>
        public static float GetIntrigueResistanceMultiplier(LordState lord)
        {
            float mult = 1f - (GetIntrigue(lord) - CharacterCatalog.BaseAttributeValue) * 0.03f;
            return Math.Max(0.55f, Math.Min(1.20f, mult));
        }

        /// <summary>Valor: +4%/pt above 3 renown gain.</summary>
        public static float GetValorRenownMultiplier(LordState lord)
        {
            return Math.Max(0.80f, 1f + (GetValor(lord) - CharacterCatalog.BaseAttributeValue) * 0.04f);
        }

        /// <summary>Valor: +2%/pt above 3 commander HP / charge bonus.</summary>
        public static float GetValorCommanderBonusPct(LordState lord)
        {
            return (GetValor(lord) - CharacterCatalog.BaseAttributeValue) * 0.02f;
        }

        // ----------------------------------------------------------------
        // Adulthood & Marriage Gating
        // ----------------------------------------------------------------

        public static bool IsAdult(LordState lord, CampaignState state)
        {
            if (lord == null || lord.profile == null) return false;
            if (!lord.profile.isAlive) return false;
            Calendar cal = state != null ? state.GetCalendar() : new Calendar();
            return lord.profile.GetAge(cal) >= CharacterCatalog.AdultAge;
        }

        public static bool CanMarry(LordState a, LordState b, CampaignState state, out string reason)
        {
            reason = null;
            if (a == null || b == null)
            {
                reason = "One or both lords are missing.";
                return false;
            }
            if (a.id == b.id)
            {
                reason = "A lord cannot marry themselves.";
                return false;
            }
            if (a.profile == null || b.profile == null)
            {
                reason = "Character profiles are missing.";
                return false;
            }
            if (!a.profile.isAlive || !b.profile.isAlive)
            {
                reason = "Both parties must be alive to marry.";
                return false;
            }

            Calendar cal = state != null ? state.GetCalendar() : new Calendar();
            int ageA = a.profile.GetAge(cal);
            int ageB = b.profile.GetAge(cal);

            if (ageA < CharacterCatalog.AdultAge)
            {
                reason = $"{a.name} is underage ({ageA}); must be {CharacterCatalog.AdultAge}+ to marry.";
                return false;
            }
            if (ageB < CharacterCatalog.AdultAge)
            {
                reason = $"{b.name} is underage ({ageB}); must be {CharacterCatalog.AdultAge}+ to marry.";
                return false;
            }
            if (a.profile.isMarried)
            {
                reason = $"{a.name} is already married.";
                return false;
            }
            if (b.profile.isMarried)
            {
                reason = $"{b.name} is already married.";
                return false;
            }

            return true;
        }

        // ----------------------------------------------------------------
        // Profile Creation, Randomization & Hydration
        // ----------------------------------------------------------------

        public static void ComputeBirthDateForAge(
            Calendar cal,
            int age,
            int birthMonth,
            int birthDay,
            out int birthYear,
            out int outMonth,
            out int outDay)
        {
            int curYear = cal != null ? cal.year : 576;
            int curMonth = cal != null ? Math.Max(1, Math.Min(Calendar.MonthsPerYear, cal.month)) : 1;
            int curDay = cal != null ? Math.Max(1, Math.Min(Calendar.DaysPerMonth, cal.day)) : 1;

            outMonth = Math.Max(1, Math.Min(Calendar.MonthsPerYear, birthMonth));
            outDay = Math.Max(1, Math.Min(Calendar.DaysPerMonth, birthDay));

            birthYear = curYear - Math.Max(0, age);
            // If birthday has NOT yet occurred this year, subtract 1 so GetAge(cal) == age right now
            if (curMonth < outMonth || (curMonth == outMonth && curDay < outDay))
            {
                birthYear--;
            }
        }

        public static CharacterCreationRequest BuildRandomRequest(Calendar cal, Random rng)
        {
            if (rng == null) rng = new Random(1337);

            int age = 18 + rng.Next(0, 33); // 18..50
            int[] heights = CharacterCatalog.GetHeightOptions();

            var req = new CharacterCreationRequest
            {
                gender = (CharacterGender)rng.Next(0, 3),
                hairColor = (HairColor)rng.Next(0, Enum.GetValues(typeof(HairColor)).Length),
                eyeColor = (EyeColor)rng.Next(0, Enum.GetValues(typeof(EyeColor)).Length),
                heightCm = heights[rng.Next(0, heights.Length)],
                build = (BodyBuild)rng.Next(0, Enum.GetValues(typeof(BodyBuild)).Length),
                hairStyle = (HairStyle)rng.Next(0, Enum.GetValues(typeof(HairStyle)).Length),
                distinguishingFeature = rng.Next(0, 3) == 0
                    ? DistinguishingFeature.None
                    : (DistinguishingFeature)rng.Next(1, Enum.GetValues(typeof(DistinguishingFeature)).Length),
                startingAge = age,
                birthMonth = 1 + rng.Next(0, Calendar.MonthsPerYear),
                birthDay = 1 + rng.Next(0, Calendar.DaysPerMonth),
                socialOrigin = (SocialOrigin)rng.Next(0, Enum.GetValues(typeof(SocialOrigin)).Length),
                upbringing = (Upbringing)rng.Next(0, Enum.GetValues(typeof(Upbringing)).Length),
                definingMoment = (DefiningMoment)rng.Next(0, Enum.GetValues(typeof(DefiningMoment)).Length),
                ambition = (Ambition)rng.Next(0, Enum.GetValues(typeof(Ambition)).Length),
                bio = string.Empty,
                allocatedAttributes = new CharacterAttributes()
            };

            int points = CharacterCatalog.GetMaxSpendablePoints(age);
            int safety = 0;
            while (points > 0 && safety++ < 200)
            {
                int idx = rng.Next(0, 5);
                int cur = req.allocatedAttributes.Get(idx);
                if (cur < CharacterCatalog.MaxPreLifepathAttribute)
                {
                    req.allocatedAttributes.Set(idx, cur + 1);
                    points--;
                }
            }

            _ = cal;
            return req;
        }

        public static CharacterProfile CreateRandomProfile(
            Calendar cal,
            Random rng,
            bool isRuler,
            int minAge = 20,
            int maxAge = 60)
        {
            if (rng == null) rng = new Random(1337);
            int lo = Math.Max(CharacterCatalog.MinStartingAge, minAge);
            int hi = Math.Max(lo, Math.Min(72, maxAge));
            if (isRuler) lo = Math.Max(lo, 28);

            int age = rng.Next(lo, hi + 1);
            int bMonth = 1 + rng.Next(0, Calendar.MonthsPerYear);
            int bDay = 1 + rng.Next(0, Calendar.DaysPerMonth);
            ComputeBirthDateForAge(cal, age, bMonth, bDay, out int bYear, out int outM, out int outD);

            int[] heights = CharacterCatalog.GetHeightOptions();
            var attrs = new CharacterAttributes();
            int pool = CharacterCatalog.GetMaxSpendablePoints(Math.Min(CharacterCatalog.MaxStartingAge, age));
            if (isRuler) pool += 2;
            int guard = 0;
            while (pool > 0 && guard++ < 200)
            {
                int idx = rng.Next(0, 5);
                int cur = attrs.Get(idx);
                if (cur < CharacterCatalog.MaxPreLifepathAttribute)
                {
                    attrs.Set(idx, cur + 1);
                    pool--;
                }
            }

            var origin = (SocialOrigin)rng.Next(0, Enum.GetValues(typeof(SocialOrigin)).Length);
            var upbringing = (Upbringing)rng.Next(0, Enum.GetValues(typeof(Upbringing)).Length);
            var moment = (DefiningMoment)rng.Next(0, Enum.GetValues(typeof(DefiningMoment)).Length);
            var ambition = (Ambition)rng.Next(0, Enum.GetValues(typeof(Ambition)).Length);

            LifepathBonus lp = CharacterCatalog.GetTotalLifepathBonus(origin, upbringing, moment, ambition);
            attrs.martial += lp.martial;
            attrs.stewardship += lp.stewardship;
            attrs.diplomacy += lp.diplomacy;
            attrs.intrigue += lp.intrigue;
            attrs.valor += lp.valor;
            attrs.ClampAll(CharacterCatalog.BaseAttributeValue, CharacterCatalog.HardAttributeCap);

            int curYear = cal != null ? cal.year : 576;
            return new CharacterProfile
            {
                gender = (CharacterGender)rng.Next(0, 3),
                hairColor = (HairColor)rng.Next(0, Enum.GetValues(typeof(HairColor)).Length),
                eyeColor = (EyeColor)rng.Next(0, Enum.GetValues(typeof(EyeColor)).Length),
                heightCm = heights[rng.Next(0, heights.Length)],
                build = (BodyBuild)rng.Next(0, Enum.GetValues(typeof(BodyBuild)).Length),
                hairStyle = (HairStyle)rng.Next(0, Enum.GetValues(typeof(HairStyle)).Length),
                distinguishingFeature = rng.Next(0, 3) == 0
                    ? DistinguishingFeature.None
                    : (DistinguishingFeature)rng.Next(1, Enum.GetValues(typeof(DistinguishingFeature)).Length),
                socialOrigin = origin,
                upbringing = upbringing,
                definingMoment = moment,
                ambition = ambition,
                bio = string.Empty,
                birthYear = bYear,
                birthMonth = outM,
                birthDay = outD,
                isAlive = true,
                lastAgedYear = curYear - 1,
                lastLifeStageNotified = (int)CharacterCatalog.GetLifeStage(age),
                startedYear = curYear,
                attributes = attrs
            };
        }

        public static bool ApplyCreationRequest(
            LordState lord,
            CharacterCreationRequest req,
            Calendar cal,
            out string error,
            CampaignState state = null,
            bool applyResourceBonuses = true)
        {
            error = null;
            if (lord == null)
            {
                error = "Lord is null.";
                return false;
            }
            if (!CharacterCatalog.ValidateCreationRequest(req, out error))
                return false;

            int curYear = cal != null ? cal.year : 576;
            ComputeBirthDateForAge(cal, req.startingAge, req.birthMonth, req.birthDay, out int bYear, out int outM, out int outD);

            LifepathBonus lp = CharacterCatalog.GetTotalLifepathBonus(
                req.socialOrigin, req.upbringing, req.definingMoment, req.ambition);

            CharacterAttributes finalAttrs = req.allocatedAttributes.Clone();
            finalAttrs.martial += lp.martial;
            finalAttrs.stewardship += lp.stewardship;
            finalAttrs.diplomacy += lp.diplomacy;
            finalAttrs.intrigue += lp.intrigue;
            finalAttrs.valor += lp.valor;
            finalAttrs.ClampAll(CharacterCatalog.BaseAttributeValue, CharacterCatalog.HardAttributeCap);

            string cleanBio = (req.bio ?? string.Empty).Trim();
            if (cleanBio.Length > CharacterCatalog.MaxBioLength)
                cleanBio = cleanBio.Substring(0, CharacterCatalog.MaxBioLength);

            lord.profile = new CharacterProfile
            {
                gender = req.gender,
                hairColor = req.hairColor,
                eyeColor = req.eyeColor,
                heightCm = req.heightCm,
                build = req.build,
                hairStyle = req.hairStyle,
                distinguishingFeature = req.distinguishingFeature,
                socialOrigin = req.socialOrigin,
                upbringing = req.upbringing,
                definingMoment = req.definingMoment,
                ambition = req.ambition,
                bio = cleanBio,
                birthYear = bYear,
                birthMonth = outM,
                birthDay = outD,
                isAlive = true,
                lastAgedYear = curYear - 1,
                lastLifeStageNotified = (int)CharacterCatalog.GetLifeStage(req.startingAge),
                startedYear = curYear,
                attributes = finalAttrs
            };

            if (applyResourceBonuses)
            {
                lord.gold += CharacterCatalog.GetAgeGoldBonus(req.startingAge) + lp.gold;
                lord.renown += CharacterCatalog.GetAgeRenownBonus(req.startingAge) + lp.renown;

                if (state != null && lp.opinionDelta != 0 && state.lords != null)
                {
                    for (int i = 0; i < state.lords.Count; i++)
                    {
                        LordState other = state.lords[i];
                        if (other == null || other.id == lord.id || other.kingdomId != lord.kingdomId) continue;
                        other.AdjustRelation(lord.id, lp.opinionDelta);
                        lord.AdjustRelation(other.id, lp.opinionDelta);
                    }
                }
            }

            return true;
        }

        public static void EnsureAllLordsHaveProfiles(CampaignState state, Random rng = null)
        {
            if (state == null || state.lords == null) return;
            if (rng == null) rng = new Random(state.seed ^ 0x4C5244);

            Calendar cal = state.GetCalendar();
            for (int i = 0; i < state.lords.Count; i++)
            {
                LordState lord = state.lords[i];
                if (lord == null) continue;
                if (lord.profile == null)
                {
                    lord.profile = CreateRandomProfile(cal, rng, lord.isRuler, lord.isPlayer ? 22 : 18, lord.isPlayer ? 36 : 62);
                }
                else
                {
                    if (lord.profile.attributes == null)
                        lord.profile.attributes = new CharacterAttributes();
                    if (lord.profile.heightCm < CharacterCatalog.MinHeightCm || lord.profile.heightCm > CharacterCatalog.MaxHeightCm)
                        lord.profile.heightCm = 175;
                    if (lord.profile.birthYear <= 0)
                    {
                        ComputeBirthDateForAge(cal, 28, 1, 1, out int by, out int bm, out int bd);
                        lord.profile.birthYear = by;
                        lord.profile.birthMonth = bm;
                        lord.profile.birthDay = bd;
                    }
                }
            }
        }

        // ----------------------------------------------------------------
        // Daily Aging, Life Stage Logs & Natural Death
        // ----------------------------------------------------------------

        public static void DailyTick(
            CampaignState state,
            CongiaWorldBlueprint world,
            Random rng,
            Action<LordState, LordState> onAiLordDied = null,
            Action<LordState> onPlayerDied = null)
        {
            if (state == null || state.lords == null) return;
            if (rng == null) rng = new Random(state.seed + state.totalDays * 41 + 7);

            Calendar cal = state.GetCalendar();
            var snapshot = new List<LordState>(state.lords);

            for (int i = 0; i < snapshot.Count; i++)
            {
                LordState lord = snapshot[i];
                if (lord == null || lord.profile == null || !lord.profile.isAlive) continue;

                CharacterProfile p = lord.profile;
                if (cal.month != p.birthMonth || cal.day != p.birthDay) continue;
                if (p.lastAgedYear >= cal.year) continue;

                p.lastAgedYear = cal.year;
                int age = p.GetAge(cal);
                LifeStage newStage = CharacterCatalog.GetLifeStage(age);
                LifeStage prevStage = (LifeStage)p.lastLifeStageNotified;

                if (newStage != prevStage)
                {
                    p.lastLifeStageNotified = (int)newStage;
                    if (lord.isPlayer || lord.isRuler)
                    {
                        if (newStage == LifeStage.YoungAdult && prevStage == LifeStage.Youth)
                        {
                            state.AddLog("Character", $"{lord.name} of {lord.houseName} has come of age ({age}).");
                        }
                        else if (newStage == LifeStage.Mature)
                        {
                            state.AddLog("Character", $"{lord.name} of {lord.houseName} enters mature years ({age}); silver threads appear at the temples.");
                        }
                        else if (newStage == LifeStage.Elder)
                        {
                            state.AddLog("Character", $"{lord.name} of {lord.houseName} grows elder ({age}); hair turns silvered and health begins to decline.");
                        }
                        else if (newStage == LifeStage.Frail)
                        {
                            state.AddLog("Character", $"{lord.name} of {lord.houseName} enters frail old age ({age}); the realm watches with quiet concern.");
                        }
                    }
                }

                UniversityBonusSummary uniMed = UniversityPatronageEngine.GetHouseBonuses(state, lord.id);
                int effectiveAge = Math.Max(0, age - uniMed.maxNaturalAgeBonus);
                double deathChance = CharacterCatalog.GetAnnualNaturalDeathChance(effectiveAge) * uniMed.elderMortalityMult;
                if (age >= CharacterCatalog.MaxNaturalAge + uniMed.maxNaturalAgeBonus) deathChance = 1.0;
                if (deathChance > 0.0 && (deathChance >= 1.0 || rng.NextDouble() < deathChance))
                {
                    p.isAlive = false;
                    p.deathYear = cal.year;
                    p.deathMonth = cal.month;
                    p.deathDay = cal.day;
                    p.causeOfDeath = age >= CharacterCatalog.MaxNaturalAge ? "Extreme old age" : "Natural causes";

                    if (lord.isPlayer)
                    {
                        state.AddLog("Character", $"{lord.name} of {lord.houseName} has passed away at age {age} ({p.causeOfDeath}).");
                        onPlayerDied?.Invoke(lord);
                    }
                    else
                    {
                        LordState successor = ReplaceDeadAiLordWithSuccessor(state, world, lord, rng);
                        onAiLordDied?.Invoke(lord, successor);
                    }
                }
            }
        }

        public static LordState ReplaceDeadAiLordWithSuccessor(
            CampaignState state,
            CongiaWorldBlueprint world,
            LordState deadLord,
            Random rng)
        {
            if (state == null || deadLord == null) return null;
            if (rng == null) rng = new Random(state.seed + state.totalDays * 67 + deadLord.id);

            Calendar cal = state.GetCalendar();
            int deadAge = deadLord.profile != null ? deadLord.profile.GetAge(cal) : 70;
            LordState successor = BuildSuccessorLord(state, deadLord, isPlayer: false, rng);

            TransferEstateReferences(state, deadLord, successor, replaceInList: true);

            KingdomState k = state.GetKingdom(successor.kingdomId);
            string roleNote = successor.isRuler ? $" and assumes leadership of {k?.name ?? "the realm"}" : string.Empty;
            state.AddLog(
                "Character",
                $"{deadLord.name} of {deadLord.houseName} died at age {deadAge} ({deadLord.profile?.causeOfDeath ?? "Natural causes"}). {successor.name} of {successor.houseName} inherits the estate{roleNote}.");

            _ = world;
            return successor;
        }

        public static LordState ReplaceDeadPlayerWithSuccessor(
            CampaignState state,
            CongiaWorldBlueprint world,
            Random rng = null)
        {
            if (state == null) return null;
            LordState deadPlayer = state.GetPlayerLord();
            if (deadPlayer == null) return null;
            if (rng == null) rng = new Random(state.seed + state.totalDays * 89 + deadPlayer.id);

            LordState successor = BuildSuccessorLord(state, deadPlayer, isPlayer: true, rng);
            successor.gold = Math.Max(400f, deadPlayer.gold);
            successor.influence = Math.Max(15f, deadPlayer.influence * 0.7f);
            successor.renown = Math.Max(10f, deadPlayer.renown * 0.5f);
            successor.imperialMerit = Math.Max(0f, deadPlayer.imperialMerit * 0.6f);

            TransferEstateReferences(state, deadPlayer, successor, replaceInList: true);
            state.playerLordId = successor.id;

            state.AddLog(
                "Character",
                $"{successor.name} of {successor.houseName} rises to carry on the legacy of {deadPlayer.name}.");

            _ = world;
            return successor;
        }

        public static void SyncDynastyStatsToProfile(CampaignState state, DynastyCharacter heir, LordState lord)
        {
            if (state == null || heir == null || lord == null) return;
            if (lord.profile == null)
            {
                lord.profile = new CharacterProfile();
            }
            if (lord.profile.attributes == null)
            {
                lord.profile.attributes = new CharacterAttributes();
            }

            lord.profile.gender = heir.gender == Gender.Female ? CharacterGender.Female : CharacterGender.Male;
            lord.profile.birthYear = heir.birthYear;
            lord.profile.isAlive = heir.isAlive;
            lord.profile.attributes.martial = Math.Max(1, Math.Min(15, heir.martial));
            lord.profile.attributes.stewardship = Math.Max(1, Math.Min(15, heir.stewardship));
            lord.profile.attributes.diplomacy = Math.Max(1, Math.Min(15, heir.diplomacy));
            lord.profile.attributes.intrigue = Math.Max(1, Math.Min(15, heir.intrigue));
            lord.profile.attributes.valor = Math.Max(1, Math.Min(15, heir.valor));
            lord.renown = Math.Max(lord.renown, heir.renown);
        }

        private static LordState BuildSuccessorLord(CampaignState state, LordState predecessor, bool isPlayer, Random rng)
        {
            Calendar cal = state.GetCalendar();
            string firstName = SuccessorFirstNames[rng.Next(0, SuccessorFirstNames.Length)];
            if (string.Equals(firstName, predecessor.name, StringComparison.OrdinalIgnoreCase))
            {
                firstName = SuccessorFirstNames[(rng.Next(1, SuccessorFirstNames.Length) + 3) % SuccessorFirstNames.Length];
            }

            CharacterProfile prof = CreateRandomProfile(cal, rng, predecessor.isRuler, 22, 38);
            // Carry forward natural hair color for mild house resemblance
            if (predecessor.profile != null && rng.Next(0, 100) < 65)
            {
                prof.hairColor = predecessor.profile.hairColor;
            }

            int newId = AllocateCompactLordId(state);
            var successor = new LordState
            {
                id = newId,
                name = firstName,
                houseName = predecessor.houseName,
                bannerColorHex = predecessor.bannerColorHex,
                kingdomId = predecessor.kingdomId,
                isPlayer = isPlayer,
                isRuler = predecessor.isRuler,
                rank = predecessor.rank,
                personality = predecessor.personality,
                gold = Math.Max(200f, predecessor.gold * 0.85f),
                influence = Math.Max(10f, predecessor.influence * 0.65f),
                renown = Math.Max(5f, predecessor.renown * 0.45f),
                imperialMerit = Math.Max(0f, predecessor.imperialMerit * 0.50f),
                factionId = predecessor.factionId,
                army = predecessor.army ?? new CampaignArmyState(),
                profile = prof
            };

            if (successor.army != null)
            {
                successor.army.commanderHpRatio = 1f;
                successor.army.isInSiege = false;
            }

            return successor;
        }

        private static int AllocateCompactLordId(CampaignState state)
        {
            // Keep lord IDs compact (< 255) when possible so GPU LUT Row2.g cleanly encodes every lord.
            var used = new HashSet<int>();
            if (state.lords != null)
            {
                for (int i = 0; i < state.lords.Count; i++)
                {
                    if (state.lords[i] != null) used.Add(state.lords[i].id);
                }
            }
            for (int candidate = 1; candidate < 255; candidate++)
            {
                if (!used.Contains(candidate)) return candidate;
            }
            return state.AllocateId();
        }

        private static void TransferEstateReferences(CampaignState state, LordState oldLord, LordState newLord, bool replaceInList)
        {
            int oldId = oldLord.id;
            int newId = newLord.id;

            // Replace in lords list
            if (replaceInList && state.lords != null)
            {
                int idx = state.lords.IndexOf(oldLord);
                if (idx >= 0) state.lords[idx] = newLord;
                else state.lords.Add(newLord);
            }

            // Fiefs owned/occupied/besieged
            if (state.fiefs != null)
            {
                for (int i = 0; i < state.fiefs.Count; i++)
                {
                    FiefState f = state.fiefs[i];
                    if (f == null) continue;
                    if (f.ownerLordId == oldId) f.ownerLordId = newId;
                    if (f.occupierLordId == oldId) f.occupierLordId = newId;
                    if (f.siege != null && f.siege.besiegingArmyLordId == oldId) f.siege.besiegingArmyLordId = newId;
                }
            }

            // Kingdom ruler & faction leadership/membership
            if (state.kingdoms != null)
            {
                for (int i = 0; i < state.kingdoms.Count; i++)
                {
                    KingdomState k = state.kingdoms[i];
                    if (k == null) continue;
                    if (k.rulerLordId == oldId) k.rulerLordId = newId;
                    if (k.factions != null)
                    {
                        for (int f = 0; f < k.factions.Count; f++)
                        {
                            PoliticalFaction fac = k.factions[f];
                            if (fac == null) continue;
                            if (fac.leaderLordId == oldId) fac.leaderLordId = newId;
                            if (fac.memberLordIds != null)
                            {
                                for (int m = 0; m < fac.memberLordIds.Count; m++)
                                {
                                    if (fac.memberLordIds[m] == oldId) fac.memberLordIds[m] = newId;
                                }
                            }
                        }
                    }
                }
            }

            // Copy muted relations
            if (state.lords != null)
            {
                for (int i = 0; i < state.lords.Count; i++)
                {
                    LordState other = state.lords[i];
                    if (other == null || other.id == newId) continue;
                    int rel = other.GetRelation(oldId);
                    if (rel != 0)
                    {
                        int carried = (int)Math.Round(rel * 0.5f);
                        other.SetRelation(newId, carried);
                        newLord.SetRelation(other.id, carried);
                    }
                }
            }

            // Trade charters & active council motions
            if (state.tradeCharters != null)
            {
                for (int i = 0; i < state.tradeCharters.Count; i++)
                {
                    if (state.tradeCharters[i] != null && state.tradeCharters[i].lordId == oldId)
                        state.tradeCharters[i].lordId = newId;
                }
            }

            if (state.motions != null)
            {
                for (int i = 0; i < state.motions.Count; i++)
                {
                    PoliticalMotion m = state.motions[i];
                    if (m == null || m.resolved) continue;
                    if (m.proposerLordId == oldId) m.proposerLordId = newId;
                    if (m.nomineeLordIds != null)
                    {
                        for (int n = 0; n < m.nomineeLordIds.Count; n++)
                        {
                            if (m.nomineeLordIds[n] == oldId) m.nomineeLordIds[n] = newId;
                        }
                    }
                    if (m.votes != null)
                    {
                        for (int v = 0; v < m.votes.Count; v++)
                        {
                            if (m.votes[v] != null && m.votes[v].lordId == oldId) m.votes[v].lordId = newId;
                        }
                    }
                }
            }

            HouseCouncilAndManorEngine.TransferHouseLordId(state, oldId, newId);
            UniversityPatronageEngine.TransferHouseLordId(state, oldId, newId);
            state.InvalidateLookupCaches();
        }
    }
}
