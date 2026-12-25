using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Manages Congia's 4-government seasonal tournament calendar, flat entry fees &amp; fixed prize pools
    /// (zero betting/gambling), Player + 14+ Child eligibility, 8-competitor brackets,
    /// Pass-of-Arms bout progression, Merchant Civic sponsor bonuses, and Victory Dedications.
    /// </summary>
    public static class TournamentEngine
    {
        public const int MinCompetitorAge = 14;
        public const int TournamentOpenDays = 48;
        public const int BracketSize = 8;

        public static TournamentFlavor GetFlavorForPoliticalSystem(PoliticalSystemType sys)
        {
            switch (sys)
            {
                case PoliticalSystemType.NomadicClanMeritocracy: return TournamentFlavor.NomadicSteppeGames;
                case PoliticalSystemType.ImperialBureaucracy: return TournamentFlavor.ImperialGrandTrials;
                case PoliticalSystemType.MerchantRepublic: return TournamentFlavor.MerchantCivicGames;
                default: return TournamentFlavor.FeudalJoust;
            }
        }

        public static string GetFlavorLabel(TournamentFlavor flavor)
        {
            switch (flavor)
            {
                case TournamentFlavor.FeudalJoust: return "Feudal Joust";
                case TournamentFlavor.NomadicSteppeGames: return "Nomadic Steppe Games";
                case TournamentFlavor.ImperialGrandTrials: return "Imperial Grand Trials";
                case TournamentFlavor.MerchantCivicGames: return "Merchant Civic Games";
                default: return flavor.ToString();
            }
        }

        public static string GetFlavorSummary(TournamentFlavor flavor)
        {
            switch (flavor)
            {
                case TournamentFlavor.FeudalJoust: return "Martial/Cavalry bonus, stronger Charge/Brace, 1.5x Dedication.";
                case TournamentFlavor.NomadicSteppeGames: return "Fast timing bar (1.45x), Valor & Feint mounted-archery bonus.";
                case TournamentFlavor.ImperialGrandTrials: return "2 combat passes + Pass 3 Tactics/Oratory (Dip/Stew).";
                case TournamentFlavor.MerchantCivicGames: return "Crowd Favor & Flourish award bonus sponsor uncia.";
                default: return string.Empty;
            }
        }

        public static TournamentState GetTournamentById(CampaignState state, int tournamentId)
        {
            if (state?.dynasty?.tournaments == null || tournamentId <= 0) return null;
            for (int i = 0; i < state.dynasty.tournaments.Count; i++)
            {
                if (state.dynasty.tournaments[i] != null && state.dynasty.tournaments[i].tournamentId == tournamentId)
                    return state.dynasty.tournaments[i];
            }
            return null;
        }

        public static TournamentState GetTournamentAtFief(CampaignState state, int fiefId)
        {
            if (state?.dynasty?.tournaments == null || fiefId <= 0) return null;
            for (int i = 0; i < state.dynasty.tournaments.Count; i++)
            {
                TournamentState t = state.dynasty.tournaments[i];
                if (t != null && t.hostFiefId == fiefId && (t.status == TournamentStatus.Open || t.status == TournamentStatus.InProgress))
                    return t;
            }
            return null;
        }

        public static List<DynastyCharacter> GetEligibleCompetitors(CampaignState state, int houseLordId)
        {
            var list = new List<DynastyCharacter>();
            if (state?.dynasty?.characters == null || houseLordId <= 0) return list;
            DynastyCharacter head = state.dynasty.GetHouseHead(houseLordId);
            if (head != null && head.isAlive && !head.isWounded && head.age >= MinCompetitorAge)
                list.Add(head);

            for (int i = 0; i < state.dynasty.characters.Count; i++)
            {
                DynastyCharacter c = state.dynasty.characters[i];
                if (c == null || !c.isAlive || c.isWounded || c.age < MinCompetitorAge) continue;
                if (head != null && c.charId == head.charId) continue;
                bool isChild = (head?.childCharIds != null && head.childCharIds.Contains(c.charId))
                               || (c.originHouseLordId == houseLordId && c.fatherCharId == (head?.charId ?? -999))
                               || (c.originHouseLordId == houseLordId && c.motherCharId == (head?.charId ?? -999));
                if (isChild) list.Add(c);
            }
            return list;
        }

        public static void EnsureSeasonalCalendar(CampaignState state, CongiaWorldBlueprint world, Random rng)
        {
            if (state?.dynasty == null || world == null || state.kingdoms == null) return;
            if (state.dynasty.tournaments == null) state.dynasty.tournaments = new List<TournamentState>();

            Season season = EconomyEnumHelpers.GetSeasonForMonth(state.month);
            int seasonKey = state.year * 10 + (int)season;
            if (state.dynasty.tournamentCalendarInitialized && state.dynasty.lastTournamentSpawnSeasonKey == seasonKey)
                return;

            state.dynasty.tournamentCalendarInitialized = true;
            state.dynasty.lastTournamentSpawnSeasonKey = seasonKey;

            // Spawn up to 2–3 distinct government flavor tournaments per season
            var flavorsSpawned = new HashSet<TournamentFlavor>();
            int startIdx = Math.Abs(state.year + (int)season) % Math.Max(1, state.kingdoms.Count);
            for (int k = 0; k < state.kingdoms.Count && flavorsSpawned.Count < 4; k++)
            {
                KingdomState ks = state.kingdoms[(startIdx + k) % state.kingdoms.Count];
                if (ks == null || ks.capitalFiefId <= 0) continue;
                TournamentFlavor flavor = GetFlavorForPoliticalSystem(ks.politicalSystem);
                if (flavorsSpawned.Contains(flavor)) continue;
                if (GetTournamentAtFief(state, ks.capitalFiefId) != null) continue;

                // Rotate 2-4 flavors cleanly (always include player's kingdom flavor when possible)
                TournamentState created = SpawnTournament(state, world, ks, flavor, rng);
                if (created != null)
                {
                    flavorsSpawned.Add(flavor);
                    LordState player = state.GetPlayerLord();
                    if (player != null && (ks.id == player.kingdomId || flavorsSpawned.Count <= 2))
                    {
                        CourtshipEngine.QueueCourtToast(state,
                            $"Regional Tournament: {created.title} opens at {created.hostCityName} ({created.entryFeeGold:0}u entry, {created.prizePoolGold:0}u prize, {TournamentOpenDays}d open)!",
                            created.hostFiefId);
                    }
                }
            }
        }

        public static TournamentState SpawnTournament(
            CampaignState state,
            CongiaWorldBlueprint world,
            KingdomState kingdom,
            TournamentFlavor flavor,
            Random rng)
        {
            if (state?.dynasty == null || kingdom == null) return null;
            int fiefId = kingdom.capitalFiefId;
            CongiaFiefDef fDef = world != null ? world.GetFief(fiefId) : null;
            string cityName = fDef != null ? fDef.DisplayName : kingdom.name;
            Season season = EconomyEnumHelpers.GetSeasonForMonth(state.month);
            string sLabel = EconomyEnumHelpers.GetSeasonLabel(season);

            float fee = 50f;
            float prize = 260f;
            float renown = 18f;
            float inf = 6f;
            float merit = 0f;
            switch (flavor)
            {
                case TournamentFlavor.FeudalJoust: fee = 60f; prize = 300f; renown = 22f; inf = 8f; break;
                case TournamentFlavor.NomadicSteppeGames: fee = 45f; prize = 250f; renown = 24f; inf = 6f; break;
                case TournamentFlavor.ImperialGrandTrials: fee = 55f; prize = 280f; renown = 18f; inf = 10f; merit = 14f; break;
                case TournamentFlavor.MerchantCivicGames: fee = 65f; prize = 320f; renown = 16f; inf = 12f; break;
            }

            var t = new TournamentState
            {
                tournamentId = state.AllocateId(),
                title = $"{sLabel} {GetFlavorLabel(flavor)}",
                flavor = flavor,
                hostKingdomId = kingdom.id,
                hostFiefId = fiefId,
                hostCityName = cityName,
                openedDay = state.totalDays,
                closesDay = state.totalDays + TournamentOpenDays,
                seasonLabel = sLabel,
                status = TournamentStatus.Open,
                entryFeeGold = FiscalMonetaryEngine.ScaleCost(state, fee),
                prizePoolGold = FiscalMonetaryEngine.ScaleCost(state, prize),
                baseRenownReward = renown,
                championInfluenceBonus = inf,
                championMeritBonus = merit
            };
            if (state.dynasty.tournaments == null) state.dynasty.tournaments = new List<TournamentState>();
            state.dynasty.tournaments.Add(t);
            return t;
        }

        public static bool EnterTournament(
            CampaignState state,
            int tournamentId,
            int competitorCharId,
            Random rng,
            out string reason)
        {
            reason = null;
            TournamentState t = GetTournamentById(state, tournamentId);
            if (t == null || t.status != TournamentStatus.Open)
            {
                reason = "Tournament is not open for registration.";
                return false;
            }
            if (t.playerEntered)
            {
                reason = "You have already entered this tournament.";
                return false;
            }

            DynastyCharacter comp = state.dynasty.GetCharacter(competitorCharId);
            if (comp == null || !comp.isAlive)
            {
                reason = "Competitor must be alive.";
                return false;
            }
            if (comp.age < MinCompetitorAge)
            {
                reason = $"{comp.firstName} must be at least {MinCompetitorAge} years old to compete.";
                return false;
            }
            if (DynastySystem.IsCharacterUnavailable(state, competitorCharId, out string unavailReason, includeWounded: true))
            {
                reason = unavailReason;
                return false;
            }

            int houseLordId = comp.originHouseLordId > 0 ? comp.originHouseLordId : comp.lordId;
            if (!EconomySystem.ChargeTournamentEntryFee(state, houseLordId, t.entryFeeGold, out string feeErr))
            {
                reason = feeErr;
                return false;
            }

            t.enteredCharId = comp.charId;
            t.enteredHouseLordId = houseLordId;
            t.playerEntered = true;
            t.entryFeePaid = true;
            t.status = TournamentStatus.InProgress;

            BuildBracket(state, t, comp, rng ?? new Random(state.seed + t.tournamentId * 13));
            reason = $"{comp.FullName} entered {t.title} ({t.entryFeeGold:0}u flat fee, {t.prizePoolGold:0}u prize pool).";
            return true;
        }

        public static TournamentBout GetNextPlayerBout(TournamentState t)
        {
            if (t?.bouts == null || !t.playerEntered) return null;
            for (int r = 0; r < 3; r++)
            {
                for (int i = 0; i < t.bouts.Count; i++)
                {
                    TournamentBout b = t.bouts[i];
                    if (b != null && !b.completed && b.roundIndex == r && b.involvesPlayer && b.compAId != -1 && b.compBId != -1)
                        return b;
                }
            }
            return null;
        }

        public static PassOfArmsSession StartOrGetActiveBoutSession(CampaignState state, int tournamentId, Random rng)
        {
            TournamentState t = GetTournamentById(state, tournamentId);
            if (t == null || t.status != TournamentStatus.InProgress) return null;
            t.EnsureLists();

            if (t.hasActiveBoutSession && t.activeBoutSession != null && !t.activeBoutSession.isComplete)
                return t.activeBoutSession;

            TournamentBout bout = GetNextPlayerBout(t);
            if (bout == null) return null;

            int aiId = bout.compAId == t.enteredCharId ? bout.compBId : bout.compAId;
            TournamentCompetitor pComp = t.GetCompetitor(t.enteredCharId);
            TournamentCompetitor aComp = t.GetCompetitor(aiId);
            if (pComp == null || aComp == null) return null;

            t.activeBoutSession = TournamentBoutEngine.CreateSession(t, bout, pComp, aComp, rng);
            t.hasActiveBoutSession = t.activeBoutSession != null;
            return t.activeBoutSession;
        }

        public static PassResolutionResult SubmitActiveBoutPass(
            CampaignState state,
            int tournamentId,
            PassStance stance,
            PassEffort effort,
            float timingValue,
            Random rng,
            out bool boutCompleted,
            out bool tournamentCompleted)
        {
            boutCompleted = false;
            tournamentCompleted = false;
            TournamentState t = GetTournamentById(state, tournamentId);
            if (t == null || !t.hasActiveBoutSession || t.activeBoutSession == null) return null;

            PassOfArmsSession sess = t.activeBoutSession;
            TournamentCompetitor pComp = t.GetCompetitor(sess.playerCharId);
            TournamentCompetitor aComp = t.GetCompetitor(sess.aiCharId);
            PassResolutionResult res = TournamentBoutEngine.ResolvePass(sess, pComp, aComp, stance, effort, timingValue, rng);
            if (sess.isComplete)
            {
                boutCompleted = true;
                CompletePlayerBoutFromSession(state, t, sess, rng, out tournamentCompleted);
            }
            return res;
        }

        public static bool AutoResolveNextPlayerBout(
            CampaignState state,
            int tournamentId,
            Random rng,
            out PassOfArmsSession completedSession,
            out bool tournamentCompleted)
        {
            completedSession = null;
            tournamentCompleted = false;
            TournamentState t = GetTournamentById(state, tournamentId);
            if (t == null || t.status != TournamentStatus.InProgress) return false;

            TournamentBout bout = GetNextPlayerBout(t);
            if (bout == null) return false;

            int aiId = bout.compAId == t.enteredCharId ? bout.compBId : bout.compAId;
            TournamentCompetitor pComp = t.GetCompetitor(t.enteredCharId);
            TournamentCompetitor aComp = t.GetCompetitor(aiId);
            completedSession = TournamentBoutEngine.AutoResolveBout(t, bout, pComp, aComp, rng);
            if (completedSession == null) return false;

            t.activeBoutSession = completedSession;
            CompletePlayerBoutFromSession(state, t, completedSession, rng, out tournamentCompleted);
            return true;
        }

        public static bool DedicateVictory(
            CampaignState state,
            int tournamentId,
            int courtshipId,
            out float affGain,
            out float houseGain,
            out string reason)
        {
            affGain = 0f;
            houseGain = 0f;
            reason = null;
            TournamentState t = GetTournamentById(state, tournamentId);
            if (t == null || t.status != TournamentStatus.Completed || t.championCharId != t.enteredCharId)
            {
                reason = "Only a tournament champion can dedicate victory.";
                return false;
            }
            if (t.victoryDedicated)
            {
                reason = "This victory has already been dedicated.";
                return false;
            }

            ActiveCourtshipRecord c = CourtshipEngine.GetCourtshipById(state, courtshipId);
            if (c == null || c.status != CourtshipStatus.Active)
            {
                reason = "Active courtship not found.";
                return false;
            }

            TournamentCompetitor champ = t.GetCompetitor(t.championCharId);
            float favor = champ != null ? champ.totalCrowdFavor : 20f;
            CourtshipEngine.ApplyVictoryDedicationBoost(state, c, t.flavor, favor, out affGain, out houseGain);

            t.victoryDedicated = true;
            t.dedicatedProspectCharId = c.prospectCharId;
            DynastyCharacter prospect = state.dynasty.GetCharacter(c.prospectCharId);
            reason = $"Dedicated {t.title} victory to {prospect?.FullName ?? "prospect"} (+{affGain:0.#} Affection, +{houseGain:0.#} House Approval)!";
            state.dynasty.AddDrama(state, "Tournament", 2, reason,
                $"Flavor: {GetFlavorLabel(t.flavor)} | Crowd Favor: {favor:0}.",
                t.championCharId, c.prospectCharId, t.enteredHouseLordId);
            return true;
        }

        public static void DailyTick(CampaignState state, CongiaWorldBlueprint world, Random rng)
        {
            if (state?.dynasty == null) return;
            EnsureSeasonalCalendar(state, world, rng);
            if (state.dynasty.tournaments == null) return;

            for (int i = 0; i < state.dynasty.tournaments.Count; i++)
            {
                TournamentState t = state.dynasty.tournaments[i];
                if (t == null) continue;
                if (t.status == TournamentStatus.Open && state.totalDays >= t.closesDay)
                {
                    t.status = TournamentStatus.Expired;
                }
            }
        }

        private static void CompletePlayerBoutFromSession(
            CampaignState state,
            TournamentState t,
            PassOfArmsSession sess,
            Random rng,
            out bool tournamentCompleted)
        {
            tournamentCompleted = false;
            TournamentBout bout = FindBout(t, sess.boutId);
            if (bout == null) return;

            bout.winnerCharId = sess.winnerCharId;
            bout.completed = true;
            bout.summary = sess.lastPassSummary;
            t.hasActiveBoutSession = false;

            TournamentCompetitor pComp = t.GetCompetitor(sess.playerCharId);
            if (pComp != null) pComp.totalCrowdFavor += sess.playerCrowdFavor;

            // Grant competitor attribute XP directly to player OR entered 14+ child
            DynastyCharacter champChar = state.dynasty.GetCharacter(sess.playerCharId);
            if (champChar != null)
            {
                if (t.flavor == TournamentFlavor.ImperialGrandTrials)
                {
                    champChar.AddAttributeXp(TrainingTrack.Diplomacy, 18f);
                    champChar.AddAttributeXp(TrainingTrack.Stewardship, 15f);
                }
                else
                {
                    champChar.AddAttributeXp(TrainingTrack.Martial, 16f);
                    champChar.AddAttributeXp(TrainingTrack.Valor, 18f);
                }
            }

            // Advance AI bouts in the same round and feed winners into the next round
            AdvanceRoundAiBouts(t, bout.roundIndex, rng);
            PropagateNextRound(t, bout.roundIndex);

            if (sess.winnerCharId != t.enteredCharId)
            {
                FinalizeTournament(state, t, rng, playerWon: false);
                tournamentCompleted = true;
            }
            else if (bout.roundIndex >= 2)
            {
                FinalizeTournament(state, t, rng, playerWon: true);
                tournamentCompleted = true;
            }
        }

        private static void FinalizeTournament(CampaignState state, TournamentState t, Random rng, bool playerWon)
        {
            // Finish any remaining AI bouts if player was eliminated early
            for (int r = 0; r < 3; r++)
            {
                AdvanceRoundAiBouts(t, r, rng);
                PropagateNextRound(t, r);
            }

            TournamentBout finalBout = FindBoutInRound(t, 2, 0);
            t.championCharId = finalBout != null ? finalBout.winnerCharId : (playerWon ? t.enteredCharId : -1);
            TournamentCompetitor champ = t.GetCompetitor(t.championCharId);
            t.championName = champ != null ? champ.displayName : "Unknown";
            t.status = TournamentStatus.Completed;

            float sponsorBonus = 0f;
            if (playerWon && t.enteredHouseLordId > 0)
            {
                float favor = champ != null ? champ.totalCrowdFavor : 20f;
                if (t.flavor == TournamentFlavor.MerchantCivicGames)
                    sponsorBonus = (float)Math.Round(favor * 1.5f, 0);
                t.merchantSponsorBonusGold = sponsorBonus;

                float renownBonus = t.baseRenownReward + favor * 0.08f;
                EconomySystem.AwardTournamentPrize(
                    state, t.enteredHouseLordId, t.prizePoolGold, sponsorBonus,
                    renownBonus, t.championInfluenceBonus, t.championMeritBonus);

                DynastyCharacter pChar = state.dynasty.GetCharacter(t.enteredCharId);
                if (pChar != null) pChar.renown += renownBonus * 0.75f;

                state.dynasty.AddDrama(state, "Tournament", 2,
                    $"{t.championName} won the {t.title}!",
                    $"Fixed prize {t.prizePoolGold:0}u" + (sponsorBonus > 0f ? $" + {sponsorBonus:0}u Merchant sponsor bonus." : ".") + $" +{renownBonus:0.#} Renown.",
                    t.championCharId, -1, t.enteredHouseLordId);
            }

            if (state.dynasty.tournamentHistory == null) state.dynasty.tournamentHistory = new List<TournamentHistoryRecord>();
            state.dynasty.tournamentHistory.Add(new TournamentHistoryRecord
            {
                tournamentId = t.tournamentId,
                title = t.title,
                flavor = t.flavor,
                hostCityName = t.hostCityName,
                completedDay = state.totalDays,
                dateString = state.GetDateString(),
                championCharId = t.championCharId,
                championName = t.championName,
                prizeAwardedGold = playerWon ? t.prizePoolGold : 0f,
                sponsorBonusGold = sponsorBonus,
                playerWon = playerWon
            });
        }

        private static void BuildBracket(CampaignState state, TournamentState t, DynastyCharacter playerChar, Random rng)
        {
            t.EnsureLists();
            t.competitors.Clear();
            t.bouts.Clear();

            t.competitors.Add(MakeCompetitor(playerChar, isPlayerSide: true, seed: 1));
            var used = new HashSet<int> { playerChar.charId };
            if (state.dynasty?.characters != null)
            {
                for (int i = 0; i < state.dynasty.characters.Count && t.competitors.Count < BracketSize; i++)
                {
                    DynastyCharacter c = state.dynasty.characters[i];
                    if (c == null || !c.isAlive || c.age < MinCompetitorAge || used.Contains(c.charId)) continue;
                    used.Add(c.charId);
                    t.competitors.Add(MakeCompetitor(c, isPlayerSide: false, seed: t.competitors.Count + 1));
                }
            }
            // Pad synthetic regional knights if roster is small
            int synth = 1;
            while (t.competitors.Count < BracketSize)
            {
                t.competitors.Add(new TournamentCompetitor
                {
                    charId = -(t.tournamentId * 100 + synth),
                    houseLordId = -1,
                    displayName = $"Champion #{synth} of {t.hostCityName}",
                    houseName = t.hostCityName,
                    seed = t.competitors.Count + 1,
                    martial = 3 + rng.Next(0, 4),
                    valor = 3 + rng.Next(0, 4),
                    diplomacy = 3 + rng.Next(0, 4),
                    stewardship = 3 + rng.Next(0, 4),
                    intrigue = 2 + rng.Next(0, 3)
                });
                synth++;
            }

            int boutId = 1;
            for (int i = 0; i < 4; i++)
            {
                int a = t.competitors[i * 2].charId;
                int b = t.competitors[i * 2 + 1].charId;
                t.bouts.Add(new TournamentBout
                {
                    boutId = boutId++,
                    roundIndex = 0,
                    slotIndex = i,
                    compAId = a,
                    compBId = b,
                    involvesPlayer = a == t.enteredCharId || b == t.enteredCharId
                });
            }
            for (int i = 0; i < 2; i++)
                t.bouts.Add(new TournamentBout { boutId = boutId++, roundIndex = 1, slotIndex = i });
            t.bouts.Add(new TournamentBout { boutId = boutId, roundIndex = 2, slotIndex = 0 });
        }

        private static TournamentCompetitor MakeCompetitor(DynastyCharacter c, bool isPlayerSide, int seed)
        {
            return new TournamentCompetitor
            {
                charId = c.charId,
                houseLordId = c.originHouseLordId > 0 ? c.originHouseLordId : c.lordId,
                displayName = c.FullName,
                houseName = c.houseName ?? string.Empty,
                isPlayerSide = isPlayerSide,
                seed = seed,
                martial = c.martial,
                valor = c.valor,
                diplomacy = c.diplomacy,
                stewardship = c.stewardship,
                intrigue = c.intrigue,
                gearBonus = c.martial >= 6 ? 0.03f : 0.01f
            };
        }

        private static void AdvanceRoundAiBouts(TournamentState t, int roundIndex, Random rng)
        {
            for (int i = 0; i < t.bouts.Count; i++)
            {
                TournamentBout b = t.bouts[i];
                if (b == null || b.roundIndex != roundIndex || b.completed || b.compAId == -1 || b.compBId == -1) continue;
                TournamentCompetitor a = t.GetCompetitor(b.compAId);
                TournamentCompetitor c = t.GetCompetitor(b.compBId);
                if (a == null || c == null) continue;
                float sA = (t.flavor == TournamentFlavor.ImperialGrandTrials ? a.diplomacy + a.stewardship : a.martial + a.valor) + (float)(rng?.NextDouble() ?? 0.5) * 4f;
                float sC = (t.flavor == TournamentFlavor.ImperialGrandTrials ? c.diplomacy + c.stewardship : c.martial + c.valor) + (float)(rng?.NextDouble() ?? 0.5) * 4f;
                b.winnerCharId = sA >= sC ? a.charId : c.charId;
                b.completed = true;
                b.summary = $"{(sA >= sC ? a.displayName : c.displayName)} advanced.";
            }
        }

        private static void PropagateNextRound(TournamentState t, int roundIndex)
        {
            if (roundIndex >= 2) return;
            int nextSlots = roundIndex == 0 ? 2 : 1;
            for (int s = 0; s < nextSlots; s++)
            {
                TournamentBout next = FindBoutInRound(t, roundIndex + 1, s);
                TournamentBout b0 = FindBoutInRound(t, roundIndex, s * 2);
                TournamentBout b1 = FindBoutInRound(t, roundIndex, s * 2 + 1);
                if (next == null || b0 == null || b1 == null) continue;
                if (b0.completed) next.compAId = b0.winnerCharId;
                if (b1.completed) next.compBId = b1.winnerCharId;
                next.involvesPlayer = next.compAId == t.enteredCharId || next.compBId == t.enteredCharId;
            }
        }

        private static TournamentBout FindBout(TournamentState t, int boutId)
        {
            for (int i = 0; i < t.bouts.Count; i++)
                if (t.bouts[i] != null && t.bouts[i].boutId == boutId) return t.bouts[i];
            return null;
        }

        private static TournamentBout FindBoutInRound(TournamentState t, int round, int slot)
        {
            for (int i = 0; i < t.bouts.Count; i++)
                if (t.bouts[i] != null && t.bouts[i].roundIndex == round && t.bouts[i].slotIndex == slot) return t.bouts[i];
            return null;
        }

        public static int WithdrawCharacterFromActiveTournaments(CampaignState state, int charId)
        {
            if (state?.dynasty?.tournaments == null || charId <= 0) return 0;
            int withdrawn = 0;
            for (int i = 0; i < state.dynasty.tournaments.Count; i++)
            {
                TournamentState t = state.dynasty.tournaments[i];
                if (t == null) continue;
                if (t.status != TournamentStatus.Open && t.status != TournamentStatus.InProgress) continue;

                bool touched = false;
                if (t.enteredCharId == charId)
                {
                    t.enteredCharId = -1;
                    t.playerEntered = false;
                    touched = true;
                }
                if (t.bouts != null)
                {
                    for (int b = 0; b < t.bouts.Count; b++)
                    {
                        TournamentBout bout = t.bouts[b];
                        if (bout == null || bout.completed) continue;
                        if (bout.compAId == charId || bout.compBId == charId)
                        {
                            int opp = bout.compAId == charId ? bout.compBId : bout.compAId;
                            if (bout.compAId == charId) bout.compAId = -1;
                            if (bout.compBId == charId) bout.compBId = -1;
                            bout.involvesPlayer = false;
                            if (opp > 0)
                            {
                                bout.winnerCharId = opp;
                                bout.completed = true;
                                bout.summary = "Advanced by forfeit.";
                            }
                            touched = true;
                        }
                    }
                }
                if (t.competitors != null)
                {
                    for (int c = t.competitors.Count - 1; c >= 0; c--)
                    {
                        if (t.competitors[c] != null && t.competitors[c].charId == charId)
                        {
                            t.competitors.RemoveAt(c);
                            touched = true;
                        }
                    }
                }
                if (touched)
                {
                    if (t.status == TournamentStatus.InProgress && !t.playerEntered)
                        t.status = TournamentStatus.Open;
                    withdrawn++;
                }
            }
            return withdrawn;
        }
    }
}
