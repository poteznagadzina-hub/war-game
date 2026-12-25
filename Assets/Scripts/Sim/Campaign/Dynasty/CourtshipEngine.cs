using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Manages active courtship tracks (Personal Affection vs. House Approval),
    /// Luxury trade-good gifting from cargo/warehouse, Rival Suitors, non-lethal First-Blood Duels,
    /// Victory Dedications, and Elopement (zero dowry + House blood feud).
    /// </summary>
    public static class CourtshipEngine
    {
        public const float ElopeMaxHouseApproval = 35f;
        public const int FirstBloodWoundDays = 25;
        public const int MaxActiveCourtshipsPerSuitor = 2;
        public const int MaxRivalsPerProspect = 2;

        public static ActiveCourtshipRecord FindActiveCourtship(CampaignState state, int suitorCharId, int prospectCharId)
        {
            if (state?.dynasty?.courtships == null) return null;
            for (int i = 0; i < state.dynasty.courtships.Count; i++)
            {
                ActiveCourtshipRecord r = state.dynasty.courtships[i];
                if (r != null && r.status == CourtshipStatus.Active &&
                    r.suitorCharId == suitorCharId && r.prospectCharId == prospectCharId)
                    return r;
            }
            return null;
        }

        public static ActiveCourtshipRecord GetCourtshipById(CampaignState state, int courtshipId)
        {
            if (state?.dynasty?.courtships == null || courtshipId <= 0) return null;
            for (int i = 0; i < state.dynasty.courtships.Count; i++)
            {
                if (state.dynasty.courtships[i] != null && state.dynasty.courtships[i].courtshipId == courtshipId)
                    return state.dynasty.courtships[i];
            }
            return null;
        }

        public static List<ActiveCourtshipRecord> GetActiveCourtshipsForHouse(CampaignState state, int houseLordId)
        {
            var result = new List<ActiveCourtshipRecord>();
            if (state?.dynasty?.courtships == null || houseLordId <= 0) return result;
            for (int i = 0; i < state.dynasty.courtships.Count; i++)
            {
                ActiveCourtshipRecord r = state.dynasty.courtships[i];
                if (r != null && r.status == CourtshipStatus.Active && r.suitorHouseLordId == houseLordId)
                    result.Add(r);
            }
            return result;
        }

        public static bool StartCourtship(
            CampaignState state,
            int suitorCharId,
            int prospectCharId,
            Random rng,
            out ActiveCourtshipRecord record,
            out string reason)
        {
            record = null;
            reason = null;
            if (state?.dynasty == null)
            {
                reason = "Dynasty system unavailable.";
                return false;
            }

            DynastyCharacter suitor = state.dynasty.GetCharacter(suitorCharId);
            DynastyCharacter prospect = state.dynasty.GetCharacter(prospectCharId);
            if (suitor == null || prospect == null || !suitor.isAlive || !prospect.isAlive || suitor.charId == prospect.charId)
            {
                reason = "Both suitor and prospect must be living nobles.";
                return false;
            }
            if (suitor.age < 14 || prospect.age < 14)
            {
                reason = "Courtship requires nobles aged 14 or older.";
                return false;
            }
            if (MarriageAndDivorceEngine.AreCloseKin(suitor, prospect))
            {
                reason = "Close kin cannot be courted.";
                return false;
            }
            if (MarriageAndDivorceEngine.GetActiveMarriageForChar(state, suitor.charId, includeBetrothal: true) != null)
            {
                reason = $"{suitor.FullName} is already married or betrothed.";
                return false;
            }
            if (MarriageAndDivorceEngine.GetActiveMarriageForChar(state, prospect.charId, includeBetrothal: true) != null)
            {
                reason = $"{prospect.FullName} is already married or betrothed.";
                return false;
            }

            ActiveCourtshipRecord existing = FindActiveCourtship(state, suitor.charId, prospect.charId);
            if (existing != null)
            {
                record = existing;
                reason = $"Already courting {prospect.FullName}.";
                return true;
            }

            int activeForSuitor = 0;
            for (int i = 0; i < state.dynasty.courtships.Count; i++)
            {
                ActiveCourtshipRecord c = state.dynasty.courtships[i];
                if (c != null && c.status == CourtshipStatus.Active && c.suitorCharId == suitor.charId)
                    activeForSuitor++;
            }
            if (activeForSuitor >= MaxActiveCourtshipsPerSuitor)
            {
                reason = $"{suitor.firstName} already has {MaxActiveCourtshipsPerSuitor} active courtships.";
                return false;
            }

            int suitorHouse = suitor.originHouseLordId > 0 ? suitor.originHouseLordId : suitor.lordId;
            int prospectHouse = prospect.originHouseLordId > 0 ? prospect.originHouseLordId : prospect.lordId;
            CharacterBond existingBond = state.dynasty.FindBond(suitor.charId, prospect.charId);
            float baseAff = 22f + Math.Max(0f, (existingBond?.affection ?? 0) * 0.4f);
            float compat = BondAndTraitEngine.ComputeTraitCompatibility(suitor, prospect);
            baseAff = Clamp(baseAff + compat * 0.45f, 8f, 65f);

            float baseHouse = 28f;
            if (suitorHouse > 0 && prospectHouse > 0 && suitorHouse != prospectHouse)
            {
                LordState sl = state.GetLord(suitorHouse);
                LordState pl = state.GetLord(prospectHouse);
                if (sl != null && pl != null)
                {
                    baseHouse += pl.GetRelation(sl.id) * 0.35f;
                    int rankGap = (int)pl.rank - (int)sl.rank;
                    if (rankGap > 0) baseHouse -= rankGap * 10f;
                    if (sl.kingdomId != pl.kingdomId && DiplomacyTradeSystem.AreAtWar(state, sl.kingdomId, pl.kingdomId))
                        baseHouse -= 35f;
                }
            }
            baseHouse = Clamp(baseHouse, 5f, 75f);

            record = new ActiveCourtshipRecord
            {
                courtshipId = state.AllocateId(),
                suitorCharId = suitor.charId,
                suitorHouseLordId = suitorHouse,
                prospectCharId = prospect.charId,
                prospectHouseLordId = prospectHouse,
                personalAffection = (float)Math.Round(baseAff, 1),
                houseApproval = (float)Math.Round(baseHouse, 1),
                startedDay = state.totalDays,
                status = CourtshipStatus.Active
            };

            state.dynasty.courtships.Add(record);
            if (rng == null) rng = new Random(state.seed + state.totalDays * 17 + record.courtshipId);
            TrySpawnRivalSuitors(state, record, rng);

            state.dynasty.AddDrama(state, "Courtship", 1,
                $"{suitor.FullName} began actively courting {prospect.FullName}.",
                $"Personal Affection {record.personalAffection:0}, House Approval {record.houseApproval:0}, Rivals: {record.rivals.Count}.",
                suitor.charId, prospect.charId, suitorHouse);
            reason = $"Courtship begun with {prospect.FullName} ({record.rivals.Count} rival suitor(s) watching).";
            return true;
        }

        public static void ComputeLuxuryGiftGains(
            CongiaGoodDef good,
            DynastyCharacter prospect,
            float qty,
            out float affectionGain,
            out float houseApprovalGain,
            bool isContraband = false)
        {
            affectionGain = 0f;
            houseApprovalGain = 0f;
            if (good == null || qty <= 0f) return;

            float baseVal = Math.Max(3f, good.baseValue);
            float traitMult = 1.0f;
            string name = (good.name ?? string.Empty).ToLowerInvariant();
            if (prospect != null)
            {
                if (prospect.HasTrait(CharacterTrait.Charismatic) || prospect.HasTrait(CharacterTrait.Ambitious))
                {
                    if (name.Contains("jewelry") || name.Contains("gem") || name.Contains("silk") || name.Contains("perfume"))
                        traitMult += 0.30f;
                }
                if (prospect.HasTrait(CharacterTrait.Chaste) || prospect.HasTrait(CharacterTrait.Honorable))
                {
                    if (name.Contains("incense") || name.Contains("candle") || name.Contains("tea") || name.Contains("amber"))
                        traitMult += 0.25f;
                    else if (name.Contains("tobacco"))
                        traitMult -= 0.15f;
                }
                if (prospect.HasTrait(CharacterTrait.Lustful))
                {
                    if (name.Contains("perfume") || name.Contains("silk") || name.Contains("spice"))
                        traitMult += 0.25f;
                }
            }
            traitMult = Clamp(traitMult, 0.70f, 1.50f);

            float unitFactor = 1f + Math.Min(2.0f, (qty - 1f) * 0.45f);
            float rawValue = baseVal * unitFactor * traitMult;
            affectionGain = (float)Math.Round(Clamp(5f + rawValue * 0.65f, 4f, 34f), 1);
            houseApprovalGain = (float)Math.Round(Clamp(3f + rawValue * 0.45f, 2f, 24f), 1);

            if (isContraband)
            {
                affectionGain = (float)Math.Round(affectionGain * 0.75f, 1);
                houseApprovalGain = (float)Math.Round(houseApprovalGain * 0.55f, 1);
            }
        }

        public static List<LuxuryGiftOption> GetAvailableLuxuryGifts(
            CampaignState state,
            CongiaWorldBlueprint world,
            int lordId,
            int courtshipId)
        {
            var results = new List<LuxuryGiftOption>();
            ActiveCourtshipRecord c = GetCourtshipById(state, courtshipId);
            DynastyCharacter prospect = c != null ? state?.dynasty?.GetCharacter(c.prospectCharId) : null;
            List<LuxuryGiftOption> slots = EconomySystem.GetAvailableLuxurySlots(state, world, lordId);
            for (int i = 0; i < slots.Count; i++)
            {
                LuxuryGiftOption opt = slots[i];
                CongiaGoodDef g = world != null ? world.GetGood(opt.goodId) : null;
                ComputeLuxuryGiftGains(g, prospect, 1f, out float aff, out float house, opt.isContraband);
                opt.estimatedAffectionGain = aff;
                opt.estimatedHouseApprovalGain = house;
                results.Add(opt);
            }
            return results;
        }

        public static bool GiftLuxuryGood(
            CampaignState state,
            CongiaWorldBlueprint world,
            int courtshipId,
            int goodId,
            float qty,
            bool fromArmyCargo,
            int sourceFiefId,
            out float affGain,
            out float houseGain,
            out string reason)
        {
            affGain = 0f;
            houseGain = 0f;
            reason = null;

            ActiveCourtshipRecord c = GetCourtshipById(state, courtshipId);
            if (c == null || c.status != CourtshipStatus.Active)
            {
                reason = "Active courtship not found.";
                return false;
            }
            if (qty <= 0f) qty = 1f;

            if (!EconomySystem.TryConsumeLuxuryGoodForGift(
                state, world, c.suitorHouseLordId, goodId, qty, fromArmyCargo, sourceFiefId,
                out CongiaGoodDef goodDef, out bool wasContraband, out string consumeErr))
            {
                reason = consumeErr;
                return false;
            }

            DynastyCharacter suitor = state.dynasty.GetCharacter(c.suitorCharId);
            DynastyCharacter prospect = state.dynasty.GetCharacter(c.prospectCharId);
            ComputeLuxuryGiftGains(goodDef, prospect, qty, out affGain, out houseGain, wasContraband);
            float precedenceBonus = UniversityPatronageEngine.GetHouseBonuses(state, c.suitorHouseLordId).courtshipHouseApprovalBonus;
            if (precedenceBonus > 0f)
                houseGain = (float)Math.Round(houseGain + precedenceBonus, 1);

            c.personalAffection = Clamp(c.personalAffection + affGain, 0f, 100f);
            c.houseApproval = Clamp(c.houseApproval + houseGain, 0f, 100f);
            c.giftsGiven++;
            c.lastGiftDay = state.totalDays;

            if (suitor != null && prospect != null)
            {
                BondAndTraitEngine.AdjustBond(
                    state, suitor.charId, prospect.charId,
                    dAffection: (int)Math.Round(affGain * 0.65f),
                    dRespect: (int)Math.Round(houseGain * 0.40f),
                    syncLordRelation: false);
            }
            if (c.suitorHouseLordId > 0 && c.prospectHouseLordId > 0 && c.suitorHouseLordId != c.prospectHouseLordId)
            {
                LordState pl = state.GetLord(c.prospectHouseLordId);
                pl?.AdjustRelation(c.suitorHouseLordId, (int)Math.Max(1, Math.Round(houseGain * 0.25f)));
            }

            string gName = goodDef != null ? goodDef.name : $"Luxury Good #{goodId}";
            string contraNote = wasContraband ? " (whispered as contraband!)" : string.Empty;
            state.dynasty.AddDrama(state, "Courtship", 1,
                $"{suitor?.firstName ?? "Suitor"} gifted {qty:0.#} {gName}{contraNote} to {prospect?.firstName ?? "prospect"}.",
                $"+{affGain:0.#} Personal Affection, +{houseGain:0.#} House Approval.",
                c.suitorCharId, c.prospectCharId, c.suitorHouseLordId);

            reason = $"Gifted {qty:0.#} {gName}: +{affGain:0.#} Affection, +{houseGain:0.#} House Approval.";
            return true;
        }

        public static void ApplyVictoryDedicationBoost(
            CampaignState state,
            ActiveCourtshipRecord courtship,
            TournamentFlavor flavor,
            float crowdFavor,
            out float affGain,
            out float houseGain)
        {
            affGain = 0f;
            houseGain = 0f;
            if (state == null || courtship == null || courtship.status != CourtshipStatus.Active) return;

            float flavorMult = flavor == TournamentFlavor.FeudalJoust ? 1.50f : 1.0f;
            float favorBonus = Clamp(crowdFavor / 100f, 0f, 1f) * 10f;
            affGain = (float)Math.Round((22f + favorBonus) * flavorMult, 1);
            houseGain = (float)Math.Round((16f + favorBonus * 0.7f) * flavorMult, 1);

            courtship.personalAffection = Clamp(courtship.personalAffection + affGain, 0f, 100f);
            courtship.houseApproval = Clamp(courtship.houseApproval + houseGain, 0f, 100f);
            courtship.tournamentDedications++;

            BondAndTraitEngine.AdjustBond(
                state, courtship.suitorCharId, courtship.prospectCharId,
                dAffection: (int)Math.Round(affGain * 0.6f),
                dRespect: (int)Math.Round(houseGain * 0.55f),
                syncLordRelation: false);
        }

        public static void AdjustCourtshipFromBall(CampaignState state, int actorCharId, int targetCharId, float dAff, float dHouse)
        {
            ActiveCourtshipRecord c = FindActiveCourtship(state, actorCharId, targetCharId);
            if (c == null) return;
            c.personalAffection = Clamp(c.personalAffection + dAff, 0f, 100f);
            c.houseApproval = Clamp(c.houseApproval + dHouse, 0f, 100f);
        }

        public static PendingRivalDuelRecord CreateFirstBloodDuel(
            CampaignState state,
            CongiaWorldBlueprint world,
            int courtshipId,
            int rivalCharId,
            out PendingEncounter encounter,
            out string reason)
        {
            encounter = null;
            reason = null;
            ActiveCourtshipRecord c = GetCourtshipById(state, courtshipId);
            if (c == null || c.status != CourtshipStatus.Active)
            {
                reason = "Active courtship not found.";
                return null;
            }
            c.EnsureLists();
            RivalSuitorState rival = FindRival(c, rivalCharId);
            if (rival == null || rival.withdrawn)
            {
                reason = "Rival suitor is not active.";
                return null;
            }
            DynastyCharacter challenger = state.dynasty.GetCharacter(c.suitorCharId);
            DynastyCharacter rivalChar = state.dynasty.GetCharacter(rivalCharId);
            if (challenger == null || rivalChar == null || !challenger.isAlive || !rivalChar.isAlive)
            {
                reason = "Duelists must be alive.";
                return null;
            }
            if (DynastySystem.IsCharacterUnavailable(state, challenger.charId, out string chUnavail, includeWounded: true))
            {
                reason = chUnavail;
                return null;
            }

            int venueFiefId = -1;
            LordState chalLord = state.GetLord(c.suitorHouseLordId);
            if (chalLord?.army != null && chalLord.army.currentFiefId > 0)
                venueFiefId = chalLord.army.currentFiefId;
            if (venueFiefId <= 0 && world?.fiefs != null && world.fiefs.Count > 0)
                venueFiefId = world.fiefs[0].id;

            int encId = state.AllocateId();
            rival.duelChallenged = true;

            encounter = new PendingEncounter
            {
                encounterId = encId,
                kind = EncounterKind.ClanDuel,
                fiefId = venueFiefId,
                attackerLordId = c.suitorHouseLordId,
                defenderLordId = rival.rivalHouseLordId > 0 ? rival.rivalHouseLordId : -1,
                isPlayerAttacker = true,
                resolved = false
            };

            var duelRec = new PendingRivalDuelRecord
            {
                encounterId = encId,
                courtshipId = c.courtshipId,
                challengerCharId = challenger.charId,
                challengerHouseLordId = c.suitorHouseLordId,
                rivalCharId = rivalChar.charId,
                rivalHouseLordId = rival.rivalHouseLordId,
                prospectCharId = c.prospectCharId,
                venueFiefId = venueFiefId,
                resolved = false
            };

            if (state.dynasty.pendingRivalDuels == null) state.dynasty.pendingRivalDuels = new List<PendingRivalDuelRecord>();
            state.dynasty.pendingRivalDuels.Add(duelRec);

            state.hasActiveEncounter = true;
            state.activeEncounter = encounter;
            reason = $"First-Blood Duel issued to {rivalChar.FullName}!";
            return duelRec;
        }

        public static PendingRivalDuelRecord FindPendingRivalDuel(CampaignState state, int encounterId)
        {
            if (state?.dynasty?.pendingRivalDuels == null || encounterId <= 0) return null;
            for (int i = 0; i < state.dynasty.pendingRivalDuels.Count; i++)
            {
                PendingRivalDuelRecord d = state.dynasty.pendingRivalDuels[i];
                if (d != null && !d.resolved && d.encounterId == encounterId)
                    return d;
            }
            return null;
        }

        /// <summary>
        /// Resolves a non-lethal First-Blood Rival Suitor Duel outcome after live tactical or auto-resolve.
        /// Never kills either duelist, wounds the loser, adds Rival bond, and forces losing rival withdrawal.
        /// </summary>
        public static void ResolveFirstBloodDuelOutcome(
            CampaignState state,
            CampaignBattleContext ctx,
            CampaignBattleResult result)
        {
            if (state?.dynasty == null || ctx == null || result == null) return;
            PendingRivalDuelRecord duel = FindPendingRivalDuel(state, ctx.encounterId);
            ActiveCourtshipRecord courtship = GetCourtshipById(state, duel != null ? duel.courtshipId : ctx.rivalCourtshipId);
            int challengerCharId = duel != null ? duel.challengerCharId : ctx.playerCommanderCharId;
            int rivalCharId = duel != null ? duel.rivalCharId : ctx.rivalSuitorCharId;

            DynastyCharacter challenger = state.dynasty.GetCharacter(challengerCharId);
            DynastyCharacter rivalChar = state.dynasty.GetCharacter(rivalCharId);
            DynastyCharacter prospect = courtship != null ? state.dynasty.GetCharacter(courtship.prospectCharId) : null;
            bool challengerWon = result.playerWon;

            // Strictly non-lethal: winner stays healthy, loser is wounded for FirstBloodWoundDays
            DynastyCharacter loser = challengerWon ? rivalChar : challenger;
            DynastyCharacter winner = challengerWon ? challenger : rivalChar;
            if (loser != null && loser.isAlive)
            {
                loser.isWounded = true;
                loser.woundedUntilDay = Math.Max(loser.woundedUntilDay, state.totalDays + FirstBloodWoundDays);
            }

            if (challenger != null && rivalChar != null)
            {
                BondAndTraitEngine.AddBondTag(state, challenger.charId, rivalChar.charId, BondType.Rival);
                BondAndTraitEngine.AdjustBond(state, challenger.charId, rivalChar.charId,
                    dRespect: challengerWon ? 10 : -4, dRivalry: 30, syncLordRelation: true);
            }

            string summary;
            if (courtship != null)
            {
                RivalSuitorState rivalEntry = FindRival(courtship, rivalCharId);
                if (challengerWon)
                {
                    if (rivalEntry != null)
                    {
                        rivalEntry.withdrawn = true;
                        rivalEntry.withdrawnReason = "Yielded in First-Blood Duel";
                    }
                    courtship.houseApproval = Clamp(courtship.houseApproval + 12f, 0f, 100f);
                    courtship.personalAffection = Clamp(courtship.personalAffection + 8f, 0f, 100f);
                    summary = $"{winner?.firstName ?? "Champion"} drew first blood! {rivalChar?.FullName ?? "Rival"} is wounded ({FirstBloodWoundDays}d), marked Rival, and withdraws from courting {prospect?.firstName ?? "the prospect"} (+12 House Approval, +8 Affection).";
                }
                else
                {
                    if (rivalEntry != null)
                    {
                        rivalEntry.rivalHouseApproval = Clamp(rivalEntry.rivalHouseApproval + 10f, 0f, 100f);
                    }
                    courtship.houseApproval = Clamp(courtship.houseApproval - 6f, 0f, 100f);
                    summary = $"{loser?.firstName ?? "Suitor"} yielded at first blood (wounded {FirstBloodWoundDays}d, non-lethal) and gained a Rival bond with {rivalChar?.FullName ?? "Rival"}.";
                }
            }
            else
            {
                summary = challengerWon
                    ? $"{winner?.firstName ?? "Champion"} won the First-Blood Duel (non-lethal)."
                    : $"{loser?.firstName ?? "Challenger"} was wounded at first blood (non-lethal).";
            }

            if (duel != null)
            {
                duel.resolved = true;
                duel.challengerWon = challengerWon;
                duel.outcomeSummary = summary;
            }

            result.summaryText = summary;
            result.warscoreDelta = 0f;
            result.lootGold = 0;

            state.dynasty.AddDrama(state, "Courtship", 2,
                $"First-Blood Duel: {challenger?.firstName} vs {rivalChar?.firstName}",
                summary, challengerCharId, rivalCharId, courtship?.suitorHouseLordId ?? -1);
        }

        public static bool Elope(
            CampaignState state,
            CongiaWorldBlueprint world,
            int courtshipId,
            out MarriageContract contract,
            out string reason)
        {
            contract = null;
            reason = null;
            ActiveCourtshipRecord c = GetCourtshipById(state, courtshipId);
            if (c == null || c.status != CourtshipStatus.Active)
            {
                reason = "Active courtship not found.";
                return false;
            }
            if (c.personalAffection < 100f)
            {
                reason = $"Elopement requires maxed Personal Affection (100, currently {c.personalAffection:0}).";
                return false;
            }
            if (c.houseApproval >= ElopeMaxHouseApproval)
            {
                reason = $"House Approval ({c.houseApproval:0}) is not rejected (< {ElopeMaxHouseApproval:0}). Propose a standard marriage instead.";
                return false;
            }

            DynastyCharacter suitor = state.dynasty.GetCharacter(c.suitorCharId);
            DynastyCharacter prospect = state.dynasty.GetCharacter(c.prospectCharId);
            if (suitor == null || prospect == null || !suitor.isAlive || !prospect.isAlive)
            {
                reason = "Both lovers must be living.";
                return false;
            }
            if (suitor.age < 18 || prospect.age < 18)
            {
                reason = "Both lovers must be adults (18+) to elope.";
                return false;
            }

            LordState suitorLordBefore = state.GetLord(c.suitorHouseLordId);
            float goldBeforeElope = suitorLordBefore != null ? suitorLordBefore.gold : 0f;

            bool ok = MarriageAndDivorceEngine.ProposeMarriage(
                state, world, c.suitorHouseLordId, c.suitorCharId, c.prospectCharId,
                dowry: 0f, isBetrothal: false, rng: null, skills: null,
                out contract, out string wedMsg, forceAccept: true);
            if (!ok || contract == null)
            {
                reason = wedMsg ?? "Elopement failed.";
                return false;
            }

            if (suitorLordBefore != null) suitorLordBefore.gold = goldBeforeElope;
            contract.dowryGold = 0f;
            c.status = CourtshipStatus.Eloped;
            c.endReason = "Eloped in secret with zero dowry.";

            // Trigger heavy House feud & Rival/Nemesis bond
            int pHouse = c.prospectHouseLordId;
            int sHouse = c.suitorHouseLordId;
            DynastyCharacter prospectHead = pHouse > 0 ? state.dynasty.GetHouseHead(pHouse) : null;
            LordState pl = state.GetLord(pHouse);
            LordState sl = state.GetLord(sHouse);
            int relBeforeWithSuitor = (pl != null && sl != null) ? pl.GetRelation(sl.id) : 0;
            bool isNemesis = prospectHead != null && (prospectHead.HasTrait(CharacterTrait.Vengeful) || prospectHead.HasTrait(CharacterTrait.Honorable));
            BondType feudTag = isNemesis ? BondType.Nemesis : BondType.Rival;
            if (prospectHead != null && prospectHead.charId != suitor.charId)
            {
                BondAndTraitEngine.AdjustBond(state, suitor.charId, prospectHead.charId,
                    dAffection: -35, dTrust: -50, dRespect: -40, dRivalry: isNemesis ? 80 : 55, syncLordRelation: false);
                BondAndTraitEngine.AddBondTag(state, suitor.charId, prospectHead.charId, feudTag);
            }

            if (pl != null && sl != null && pl.id != sl.id)
            {
                pl.SetRelation(sl.id, Math.Min(pl.GetRelation(sl.id), relBeforeWithSuitor - 45));
                sl.AdjustRelation(pl.id, -35);
            }

            if (pHouse > 0 && sHouse > 0 && pHouse != sHouse)
            {
                if (state.dynasty.bloodFeuds == null) state.dynasty.bloodFeuds = new List<BloodFeudRecord>();
                state.dynasty.bloodFeuds.Add(new BloodFeudRecord
                {
                    feudId = state.AllocateId(),
                    aggrievedHouseLordId = pHouse,
                    targetHouseLordId = sHouse,
                    aggrievedKingdomId = pl?.kingdomId ?? prospect.kingdomId,
                    targetKingdomId = sl?.kingdomId ?? suitor.kingdomId,
                    victimCharId = prospect.charId,
                    startedDay = state.totalDays,
                    reason = $"Scandalous elopement of {prospect.FullName} with {suitor.FullName}!",
                    isActive = true
                });
            }

            string msg = $"Elopement! {suitor.FullName} and {prospect.FullName} wed in secret (0 dowry). House {prospect.houseName} declared a {feudTag} blood feud!";
            state.dynasty.AddDrama(state, "Feud", 3, msg, "Zero dowry paid; severe House relation penalty inflicted.",
                suitor.charId, prospect.charId, sHouse);
            QueueCourtToast(state, msg, -1);
            reason = msg;
            return true;
        }

        public static void DailyTick(CampaignState state, CongiaWorldBlueprint world, Random rng)
        {
            if (state?.dynasty?.courtships == null) return;
            for (int i = 0; i < state.dynasty.courtships.Count; i++)
            {
                ActiveCourtshipRecord c = state.dynasty.courtships[i];
                if (c == null || c.status != CourtshipStatus.Active) continue;
                c.EnsureLists();

                DynastyCharacter suitor = state.dynasty.GetCharacter(c.suitorCharId);
                DynastyCharacter prospect = state.dynasty.GetCharacter(c.prospectCharId);
                if (suitor == null || prospect == null || !suitor.isAlive || !prospect.isAlive)
                {
                    c.status = CourtshipStatus.Ended;
                    c.endReason = "One party passed away.";
                    continue;
                }
                if (MarriageAndDivorceEngine.GetActiveMarriageForChar(state, prospect.charId, includeBetrothal: true) != null)
                {
                    MarriageContract m = MarriageAndDivorceEngine.GetActiveMarriageForChar(state, prospect.charId, includeBetrothal: true);
                    if (m != null && m.Involves(suitor.charId))
                    {
                        c.status = CourtshipStatus.Married;
                        c.endReason = "Married.";
                    }
                    else
                    {
                        c.status = CourtshipStatus.Ended;
                        c.endReason = "Prospect wed another house.";
                    }
                    continue;
                }

                // Weekly rival suitor activity
                if (state.totalDays % 7 == 0)
                {
                    for (int r = 0; r < c.rivals.Count; r++)
                    {
                        RivalSuitorState rv = c.rivals[r];
                        if (rv == null || rv.withdrawn) continue;
                        DynastyCharacter rChar = state.dynasty.GetCharacter(rv.rivalCharId);
                        if (rChar == null || !rChar.isAlive)
                        {
                            rv.withdrawn = true;
                            rv.withdrawnReason = "Deceased";
                            continue;
                        }
                        if (rChar.isWounded && rChar.woundedUntilDay > state.totalDays) continue;

                        rv.rivalHouseApproval = Clamp(rv.rivalHouseApproval + 1.5f + (float)(rng != null ? rng.NextDouble() * 1.5 : 0.75), 0f, 100f);
                        rv.lastActionDay = state.totalDays;

                        if (!c.rivalAlertSent && c.suitorHouseLordId == state.playerLordId && rv.rivalHouseApproval >= c.houseApproval + 8f)
                        {
                            c.rivalAlertSent = true;
                            QueueCourtToast(state, $"Rival Suitor {rv.rivalName} challenges your standing for {prospect.firstName}!", -1);
                        }
                    }
                }
            }
        }

        private static void TrySpawnRivalSuitors(CampaignState state, ActiveCourtshipRecord record, Random rng)
        {
            DynastyCharacter prospect = state.dynasty.GetCharacter(record.prospectCharId);
            if (prospect == null || state.dynasty.characters == null) return;

            bool desirable = prospect.nobleRank >= NobleRank.Count || prospect.beauty >= 55f || prospect.lordId > 0;
            int targetRivals = desirable ? 2 : 1;
            var used = new List<int> { record.suitorCharId, record.prospectCharId };

            for (int i = 0; i < state.dynasty.characters.Count && record.rivals.Count < Math.Min(MaxRivalsPerProspect, targetRivals); i++)
            {
                DynastyCharacter cand = state.dynasty.characters[i];
                if (cand == null || !cand.isAlive || cand.age < 16 || cand.age > 55) continue;
                if (used.Contains(cand.charId)) continue;
                if (cand.gender == prospect.gender) continue;
                if (cand.originHouseLordId == record.suitorHouseLordId || cand.originHouseLordId == record.prospectHouseLordId) continue;
                if (MarriageAndDivorceEngine.GetActiveMarriageForChar(state, cand.charId, includeBetrothal: true) != null) continue;

                used.Add(cand.charId);
                record.rivals.Add(new RivalSuitorState
                {
                    rivalCharId = cand.charId,
                    rivalHouseLordId = cand.originHouseLordId > 0 ? cand.originHouseLordId : cand.lordId,
                    rivalName = cand.FullName,
                    rivalHouseName = cand.houseName ?? string.Empty,
                    rivalHouseApproval = (float)Math.Round(24f + rng.Next(0, 18), 1),
                    lastActionDay = state.totalDays
                });
            }
        }

        public static void QueueCourtToast(CampaignState state, string message, int fiefId)
        {
            if (state?.dynasty == null || string.IsNullOrEmpty(message)) return;
            if (state.dynasty.pendingCourtToasts == null) state.dynasty.pendingCourtToasts = new List<CourtToastEntry>();
            state.dynasty.pendingCourtToasts.Add(new CourtToastEntry { message = message, fiefId = fiefId });
            if (state.dynasty.pendingCourtToasts.Count > 12)
                state.dynasty.pendingCourtToasts.RemoveAt(0);
        }

        public static void DrainPendingToasts(CampaignState state, Action<string, int> notify)
        {
            if (state?.dynasty?.pendingCourtToasts == null || state.dynasty.pendingCourtToasts.Count == 0) return;
            for (int i = 0; i < state.dynasty.pendingCourtToasts.Count; i++)
            {
                CourtToastEntry toast = state.dynasty.pendingCourtToasts[i];
                if (toast != null && !string.IsNullOrEmpty(toast.message))
                    notify?.Invoke(toast.message, toast.fiefId);
            }
            state.dynasty.pendingCourtToasts.Clear();
        }

        private static RivalSuitorState FindRival(ActiveCourtshipRecord c, int rivalCharId)
        {
            if (c?.rivals == null) return null;
            for (int i = 0; i < c.rivals.Count; i++)
            {
                if (c.rivals[i] != null && c.rivals[i].rivalCharId == rivalCharId)
                    return c.rivals[i];
            }
            return null;
        }

        private static float Clamp(float v, float min, float max) => v < min ? min : (v > max ? max : v);
    }
}
