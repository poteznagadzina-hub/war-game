using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public static partial class CaptivitySystem
    {
        public static bool SetCustodyMode(CampaignState state, int actorLordId, int captiveCharId, PrisonerCustodyMode mode, out string reason)
        {
            reason = null;
            CaptivityRecord rec = GetActiveCaptivityForChar(state, captiveCharId);
            if (rec == null || rec.captorHouseLordId != actorLordId)
            {
                reason = "You do not hold this noble prisoner.";
                return false;
            }
            if (rec.isHostageWard && mode == PrisonerCustodyMode.Dungeon)
            {
                reason = "Truce-guarantee hostages must be held in Honorable Custody.";
                return false;
            }
            rec.custodyMode = mode;
            DynastyCharacter ch = state.dynasty.GetCharacter(captiveCharId);
            reason = $"{ch?.firstName ?? "Prisoner"} moved to {(mode == PrisonerCustodyMode.HonorableCustody ? "Honorable Custody (4u/day)" : "the Dungeon (0u/day)")}.";
            return true;
        }

        public static RansomOfferEvaluation BuildRansomOptions(CampaignState state, int captiveCharId)
        {
            var eval = new RansomOfferEvaluation { captiveCharId = captiveCharId };
            CaptivityRecord rec = GetActiveCaptivityForChar(state, captiveCharId);
            if (rec == null || state?.dynasty == null) return eval;

            DynastyCharacter victim = state.dynasty.GetCharacter(captiveCharId);
            int payerLordId = rec.captiveOriginHouseLordId > 0 ? rec.captiveOriginHouseLordId : victim?.lordId ?? -1;
            LordState payerLord = state.GetLord(payerLordId);

            eval.payerLordId = payerLordId;
            eval.fullRansomCost = ComputeRansomPrice(state, victim);
            eval.canPayFullGold = payerLord != null && payerLord.gold >= eval.fullRansomCost;

            if (payerLord == null) return eval;

            // (a) Prisoner / Hostage Swap
            int swapCharId = FindSwapCandidate(state, rec.captorHouseLordId, rec.captorKingdomId, payerLordId, payerLord.kingdomId);
            if (swapCharId > 0)
            {
                DynastyCharacter swapCh = state.dynasty.GetCharacter(swapCharId);
                eval.counterOffers.Add(new RansomCounterOfferOption
                {
                    kind = RansomCounterOfferKind.PrisonerSwap,
                    swapCaptiveCharId = swapCharId,
                    label = $"Swap for {swapCh?.firstName ?? "Prisoner"}",
                    description = $"Release both captives in a 1-for-1 noble exchange."
                });
            }

            // (b) Debt IOU & Trade Concession / Tariff Waiver
            eval.counterOffers.Add(new RansomCounterOfferOption
            {
                kind = RansomCounterOfferKind.DebtIOU,
                iouAmount = eval.fullRansomCost,
                tariffWaiverDays = 360,
                label = $"Debt IOU ({eval.fullRansomCost:0}u)",
                description = $"Promissory note repaid in daily installments as coffers refill."
            });

            if (payerLord.kingdomId > 0 && rec.captorKingdomId > 0 && payerLord.kingdomId != rec.captorKingdomId)
            {
                eval.counterOffers.Add(new RansomCounterOfferOption
                {
                    kind = RansomCounterOfferKind.TariffWaiver,
                    iouAmount = eval.fullRansomCost * 0.5f,
                    tariffWaiverDays = 360,
                    label = "0% Tariff Waiver + Half IOU",
                    description = "12-month 0% trade tariff concession plus reduced promissory debt."
                });
            }

            // (c) Minor Fief Concession (Ruler / Heir only)
            bool isHighValue = victim != null && (victim.isHeir || (victim.lordId > 0 && state.GetLord(victim.lordId)?.isRuler == true));
            if (isHighValue && rec.captorHouseLordId > 0)
            {
                List<FiefState> owned = state.GetFiefsOwnedByLord(payerLordId);
                if (owned.Count > 1)
                {
                    FiefState minor = FindMinorConcessionFief(owned);
                    if (minor != null)
                    {
                        eval.counterOffers.Add(new RansomCounterOfferOption
                        {
                            kind = RansomCounterOfferKind.MinorFiefCession,
                            cededFiefId = minor.fiefId,
                            label = $"Cede Minor Fief (#{minor.fiefId}, {minor.tier})",
                            description = $"Surrender {minor.tier} #{minor.fiefId} to secure freedom immediately."
                        });
                    }
                }
            }

            return eval;
        }

        public static bool PayRansom(CampaignState state, int captiveCharId, bool allowLoan, out string reason)
        {
            reason = null;
            CaptivityRecord rec = GetActiveCaptivityForChar(state, captiveCharId);
            if (rec == null) { reason = "Noble is not currently imprisoned."; return false; }

            DynastyCharacter victim = state.dynasty.GetCharacter(captiveCharId);
            int payerLordId = rec.captiveOriginHouseLordId > 0 ? rec.captiveOriginHouseLordId : victim?.lordId ?? -1;
            LordState payer = state.GetLord(payerLordId);
            LordState captor = state.GetLord(rec.captorHouseLordId);
            float cost = ComputeRansomPrice(state, victim);

            if (payer == null) { reason = "No paying house available."; return false; }
            if (payer.gold < cost)
            {
                if (!allowLoan)
                {
                    reason = $"Insufficient funds ({payer.gold:0}u / {cost:0}u required).";
                    return false;
                }
                float shortfall = cost - Math.Max(0f, payer.gold);
                if (payer.gold > 0f)
                {
                    float paidNow = payer.gold;
                    if (captor != null) captor.gold += paidNow;
                    if (payer.isPlayer)
                        CampaignStatsTracker.RecordRansomExpense(state, paidNow, $"Paid {paidNow:0}u ransom (plus {shortfall:0}u IOU) for {victim?.firstName}.", rec.holdingFiefId);
                    else if (captor != null && captor.isPlayer)
                        CampaignStatsTracker.RecordRansomIncome(state, paidNow, $"Collected {paidNow:0}u ransom for {victim?.firstName}.", rec.holdingFiefId);
                    payer.gold = 0f;
                }
                if (captor != null) captor.gold += shortfall;
                AddDebtIou(state, payer.id, -1, payer.kingdomId, -1, shortfall, captiveCharId, $"Ransom loan for {victim?.FullName}");
                FreeCaptiveInternal(state, rec, victim);
                reason = $"Ransom paid with a loan IOU ({shortfall:0}u remaining). {victim?.firstName} is free!";
                return true;
            }

            payer.gold -= cost;
            if (captor != null) captor.gold += cost;
            if (payer.isPlayer)
                CampaignStatsTracker.RecordRansomExpense(state, cost, $"Paid {cost:0}u ransom for {victim?.firstName}.", rec.holdingFiefId);
            else if (captor != null && captor.isPlayer)
                CampaignStatsTracker.RecordRansomIncome(state, cost, $"Collected {cost:0}u ransom for {victim?.firstName}.", rec.holdingFiefId);
            FreeCaptiveInternal(state, rec, victim);
            reason = $"Paid {cost:0} uncia ransom. {victim?.firstName} has been released!";
            return true;
        }

        public static bool AcceptRansomCounterOffer(CampaignState state, int captiveCharId, RansomCounterOfferOption option, out string reason)
        {
            reason = null;
            if (option == null) { reason = "No counter-offer selected."; return false; }
            CaptivityRecord rec = GetActiveCaptivityForChar(state, captiveCharId);
            if (rec == null) { reason = "Noble is not currently imprisoned."; return false; }

            DynastyCharacter victim = state.dynasty.GetCharacter(captiveCharId);
            int payerLordId = rec.captiveOriginHouseLordId > 0 ? rec.captiveOriginHouseLordId : victim?.lordId ?? -1;
            LordState payer = state.GetLord(payerLordId);
            LordState captor = state.GetLord(rec.captorHouseLordId);

            switch (option.kind)
            {
                case RansomCounterOfferKind.PrisonerSwap:
                {
                    CaptivityRecord otherRec = GetActiveCaptivityForChar(state, option.swapCaptiveCharId);
                    if (otherRec == null) { reason = "Exchange captive is no longer imprisoned."; return false; }
                    DynastyCharacter otherCh = state.dynasty.GetCharacter(option.swapCaptiveCharId);
                    FreeCaptiveInternal(state, rec, victim);
                    FreeCaptiveInternal(state, otherRec, otherCh);
                    reason = $"Prisoner swap completed: {victim?.firstName} for {otherCh?.firstName}.";
                    return true;
                }
                case RansomCounterOfferKind.DebtIOU:
                {
                    AddDebtIou(state, payerLordId, rec.captorHouseLordId, rec.captiveKingdomId, rec.captorKingdomId,
                        option.iouAmount > 0f ? option.iouAmount : ComputeRansomPrice(state, victim),
                        captiveCharId, $"Ransom IOU for {victim?.FullName}");
                    FreeCaptiveInternal(state, rec, victim);
                    reason = $"Accepted Debt IOU for {victim?.firstName}'s release.";
                    return true;
                }
                case RansomCounterOfferKind.TariffWaiver:
                {
                    if (option.iouAmount > 0f)
                    {
                        AddDebtIou(state, payerLordId, rec.captorHouseLordId, rec.captiveKingdomId, rec.captorKingdomId,
                            option.iouAmount, captiveCharId, $"Reduced ransom IOU (Tariff Waiver) for {victim?.FullName}");
                    }
                    ApplyTariffWaiver(state, rec.captorKingdomId, rec.captiveKingdomId, Math.Max(180, option.tariffWaiverDays));
                    FreeCaptiveInternal(state, rec, victim);
                    reason = $"Accepted 0% Tariff Waiver and partial IOU for {victim?.firstName}'s release.";
                    return true;
                }
                case RansomCounterOfferKind.MinorFiefCession:
                {
                    FiefState fief = state.GetFief(option.cededFiefId);
                    if (fief == null || captor == null) { reason = "Minor fief unavailable for transfer."; return false; }
                    fief.ownerLordId = captor.id;
                    fief.ownerKingdomId = captor.kingdomId;
                    fief.occupierKingdomId = -1;
                    fief.occupierLordId = -1;
                    if (payer != null) payer.rank = BuildingDatabase.GetRankForFiefCount(state.GetFiefsOwnedByLord(payer.id).Count, payer.isRuler);
                    captor.rank = BuildingDatabase.GetRankForFiefCount(state.GetFiefsOwnedByLord(captor.id).Count, captor.isRuler);
                    FreeCaptiveInternal(state, rec, victim);
                    reason = $"Fief #{fief.fiefId} ceded in exchange for {victim?.FullName}'s freedom!";
                    return true;
                }
                default:
                    reason = "Unsupported counter-offer.";
                    return false;
            }
        }

        public static bool AttemptEscape(CampaignState state, int captiveCharId, Random rng, out bool escaped, out string reason)
        {
            escaped = false;
            reason = null;
            CaptivityRecord rec = GetActiveCaptivityForChar(state, captiveCharId);
            if (rec == null) { reason = "Character is not imprisoned."; return false; }
            if (state.totalDays - rec.lastEscapeAttemptDay < EscapeCooldownDays)
            {
                int left = EscapeCooldownDays - (state.totalDays - rec.lastEscapeAttemptDay);
                reason = $"Must wait {left} more day(s) before attempting another escape.";
                return false;
            }

            if (rng == null) rng = new Random(state.seed ^ (state.totalDays * 97 + captiveCharId));
            rec.lastEscapeAttemptDay = state.totalDays;

            DynastyCharacter victim = state.dynasty.GetCharacter(captiveCharId);
            float baseChance = rec.custodyMode == PrisonerCustodyMode.Dungeon ? 0.06f : 0.28f;
            float intrigueBonus = victim != null ? victim.intrigue * 0.015f : 0.03f;
            float councilBonus = rec.captiveOriginHouseLordId > 0
                ? HouseCouncilAndManorEngine.ComputeCouncilBonuses(state, rec.captiveOriginHouseLordId).intriguePts * 0.008f
                : 0f;
            float chance = Math.Max(0.03f, Math.Min(0.85f, baseChance + intrigueBonus + councilBonus));

            if (rng.NextDouble() <= chance)
            {
                escaped = true;
                FreeCaptiveInternal(state, rec, victim);
                state.dynasty.AddDrama(state, "Intrigue", 2,
                    $"{victim?.FullName ?? "A prisoner"} escaped from captivity!",
                    $"Slipped past the guards in {rec.custodyMode} ({chance * 100f:0}% chance).",
                    captiveCharId, -1, rec.captiveOriginHouseLordId);
                reason = $"Escape succeeded! {victim?.firstName} slipped away into the night.";
                return true;
            }

            rec.failedEscapeAttempts++;
            rec.custodyMode = PrisonerCustodyMode.Dungeon;
            rec.health = Math.Max(10f, rec.health - 12f);
            LordState captor = state.GetLord(rec.captorHouseLordId);
            LordState victimHouse = state.GetLord(rec.captiveOriginHouseLordId);
            if (captor != null && victimHouse != null && captor.id != victimHouse.id)
            {
                captor.AdjustRelation(victimHouse.id, -15);
            }
            reason = $"Escape failed! Moved to the Dungeon (-12 health, captor angered).";
            return false;
        }

        public static bool DefyCaptor(CampaignState state, int captiveCharId, Random rng, out bool executed, out string reason)
        {
            executed = false;
            reason = null;
            CaptivityRecord rec = GetActiveCaptivityForChar(state, captiveCharId);
            if (rec == null) { reason = "Character is not imprisoned."; return false; }
            if (rng == null) rng = new Random(state.seed ^ (state.totalDays * 53 + captiveCharId));

            DynastyCharacter victim = state.dynasty.GetCharacter(captiveCharId);
            float execChance = rec.custodyMode == PrisonerCustodyMode.Dungeon ? 0.60f : 0.35f;
            if (rng.NextDouble() <= execChance)
            {
                executed = true;
                ExecutePrisoner(state, rec.captorHouseLordId, captiveCharId, rng, out reason);
                return true;
            }
            rec.custodyMode = PrisonerCustodyMode.Dungeon;
            rec.health = Math.Max(5f, rec.health - 20f);
            reason = $"{victim?.firstName} defied their captor and was beaten in the Dungeon (-20 health).";
            return true;
        }

        public static bool ExecutePrisoner(CampaignState state, int actorLordId, int captiveCharId, Random rng, out string reason)
        {
            reason = null;
            CaptivityRecord rec = GetActiveCaptivityForChar(state, captiveCharId);
            if (rec == null || rec.captorHouseLordId != actorLordId)
            {
                reason = "You do not hold this noble prisoner.";
                return false;
            }
            DynastyCharacter victim = state.dynasty.GetCharacter(captiveCharId);
            if (victim == null || !victim.isAlive) { reason = "Prisoner is no longer alive."; return false; }

            LordState captor = state.GetLord(actorLordId);
            DynastyCharacter captorHead = state.dynasty.GetHouseHead(actorLordId);
            if (captor != null)
            {
                float pen = victim.lordId > 0 ? 18f : (victim.isHeir ? 14f : 10f);
                captor.renown = Math.Max(0f, captor.renown - pen);
            }

            KillCaptiveAndSpawnFeud(state, rec, victim, captorHead, $"executed by {captor?.name ?? "their captor"}", rng);
            reason = $"Executed {victim.FullName}. Blood Feud declared and Nemesis bonds forged!";
            return true;
        }

        public static bool ReleasePrisoner(CampaignState state, int actorLordId, int captiveCharId, bool grantHonor, out string reason)
        {
            reason = null;
            CaptivityRecord rec = GetActiveCaptivityForChar(state, captiveCharId);
            if (rec == null || rec.captorHouseLordId != actorLordId)
            {
                reason = "You do not hold this noble prisoner.";
                return false;
            }
            DynastyCharacter victim = state.dynasty.GetCharacter(captiveCharId);
            FreeCaptiveInternal(state, rec, victim);

            if (grantHonor)
            {
                LordState captor = state.GetLord(actorLordId);
                LordState vHouse = state.GetLord(rec.captiveOriginHouseLordId);
                if (captor != null)
                {
                    float gain = victim != null && victim.lordId > 0 ? 12f : 6f;
                    captor.renown += gain;
                    if (vHouse != null && vHouse.id != captor.id)
                    {
                        captor.AdjustRelation(vHouse.id, 20);
                        vHouse.AdjustRelation(captor.id, 20);
                    }
                }
                DynastyCharacter captorHead = state.dynasty.GetHouseHead(actorLordId);
                if (captorHead != null && victim != null)
                {
                    BondAndTraitEngine.AdjustBond(state, captorHead.charId, victim.charId,
                        dAffection: 20, dTrust: 15, dRespect: 20, dRivalry: -15, syncLordRelation: false);
                }
                reason = $"Released {victim?.FullName ?? "prisoner"} with honor (+Renown, +Relations).";
            }
            else
            {
                reason = $"{victim?.FullName ?? "Hostage"} was released.";
            }
            return true;
        }

        public static int HandleTruceBroken(CampaignState state, int breakerKingdomId, int victimKingdomId, Random rng)
        {
            if (state?.dynasty?.captives == null) return 0;
            if (rng == null) rng = new Random(state.seed ^ (state.totalDays * 61));

            KingdomState bk = state.GetKingdom(breakerKingdomId);
            LordState bRuler = bk != null ? state.GetLord(bk.rulerLordId) : null;
            if (bRuler != null)
            {
                bRuler.renown = Math.Max(0f, bRuler.renown - TruceBreakRenownPenalty);
                bRuler.influence = Math.Max(0f, bRuler.influence - TruceBreakInfluencePenalty);
            }

            int executedCount = 0;
            var snapshot = new List<CaptivityRecord>(state.dynasty.captives);
            for (int i = 0; i < snapshot.Count; i++)
            {
                CaptivityRecord rec = snapshot[i];
                if (rec == null || !rec.isActive || !rec.isHostageWard) continue;
                if (rec.captiveKingdomId != breakerKingdomId || rec.captorKingdomId != victimKingdomId) continue;

                DynastyCharacter captorHead = state.dynasty.GetHouseHead(rec.captorHouseLordId);
                bool guaranteed = captorHead != null && captorHead.HasTrait(CharacterTrait.Vengeful);
                if (guaranteed || rng.NextDouble() <= TruceBreakHostageExecChance)
                {
                    ExecutePrisoner(state, rec.captorHouseLordId, rec.captiveCharId, rng, out _);
                    executedCount++;
                }
            }
            return executedCount;
        }

        public static void ExchangeWarPrisoners(CampaignState state, int kingdomA, int kingdomB)
        {
            if (state?.dynasty?.captives == null) return;
            for (int i = 0; i < state.dynasty.captives.Count; i++)
            {
                CaptivityRecord rec = state.dynasty.captives[i];
                if (rec == null || !rec.isActive || rec.isHostageWard) continue;
                bool pair = (rec.captorKingdomId == kingdomA && rec.captiveKingdomId == kingdomB) ||
                            (rec.captorKingdomId == kingdomB && rec.captiveKingdomId == kingdomA);
                if (pair)
                {
                    DynastyCharacter ch = state.dynasty.GetCharacter(rec.captiveCharId);
                    FreeCaptiveInternal(state, rec, ch);
                }
            }
        }

        public static bool FreeCaptiveByRescue(CampaignState state, int captiveCharId, out string reason)
        {
            reason = null;
            CaptivityRecord rec = GetActiveCaptivityForChar(state, captiveCharId);
            if (rec == null) { reason = "Target is no longer imprisoned."; return false; }
            DynastyCharacter victim = state.dynasty.GetCharacter(captiveCharId);
            FreeCaptiveInternal(state, rec, victim);
            reason = $"Daring rescue freed {victim?.FullName ?? "the captive"}!";
            return true;
        }

        private static void FreeCaptiveInternal(CampaignState state, CaptivityRecord rec, DynastyCharacter victim)
        {
            if (rec == null) return;
            rec.isActive = false;
            rec.releasedDay = state.totalDays;
            if (victim != null && rec.wasWarCompanion && victim.age >= CampaignBattleBridge.MinWarCompanionAge)
                victim.isWarCompanion = true;
            state.dynasty.InvalidateCaches();
        }

        private static void KillCaptiveAndSpawnFeud(
            CampaignState state,
            CaptivityRecord rec,
            DynastyCharacter victim,
            DynastyCharacter captorHead,
            string cause,
            Random rng)
        {
            rec.isActive = false;
            rec.releasedDay = state.totalDays;
            int victimOriginHouse = rec.captiveOriginHouseLordId;

            if (captorHead != null)
            {
                // Spawn Nemesis bonds with victim's house head & close kin
                DynastyCharacter vHead = state.dynasty.GetHouseHead(victimOriginHouse);
                if (vHead != null && vHead.charId != captorHead.charId)
                {
                    BondAndTraitEngine.AddBondTag(state, captorHead.charId, vHead.charId, BondType.Nemesis);
                    BondAndTraitEngine.AdjustBond(state, captorHead.charId, vHead.charId, dAffection: -60, dTrust: -60, dRivalry: 70, dFear: 25);
                }
                if (victim.childCharIds != null)
                {
                    for (int i = 0; i < victim.childCharIds.Count; i++)
                    {
                        BondAndTraitEngine.AddBondTag(state, captorHead.charId, victim.childCharIds[i], BondType.Nemesis);
                    }
                }
                if (victim.spouseCharId > 0)
                {
                    BondAndTraitEngine.AddBondTag(state, captorHead.charId, victim.spouseCharId, BondType.Nemesis);
                }

                // Dread bump among noble peers
                for (int i = 0; i < state.lords.Count; i++)
                {
                    DynastyCharacter peer = state.dynasty.GetHouseHead(state.lords[i].id);
                    if (peer != null && peer.charId != captorHead.charId && peer.isAlive)
                    {
                        BondAndTraitEngine.AdjustBond(state, captorHead.charId, peer.charId, dFear: 10, dTrust: -5, syncLordRelation: false);
                    }
                }
            }

            if (state.dynasty.bloodFeuds == null) state.dynasty.bloodFeuds = new List<BloodFeudRecord>();
            state.dynasty.bloodFeuds.Add(new BloodFeudRecord
            {
                feudId = state.AllocateId(),
                aggrievedHouseLordId = victimOriginHouse,
                targetHouseLordId = rec.captorHouseLordId,
                aggrievedKingdomId = rec.captiveKingdomId,
                targetKingdomId = rec.captorKingdomId,
                victimCharId = victim.charId,
                startedDay = state.totalDays,
                reason = cause,
                isActive = true
            });

            LordState vHouseLord = state.GetLord(victimOriginHouse);
            LordState cHouseLord = state.GetLord(rec.captorHouseLordId);
            if (vHouseLord != null && cHouseLord != null && vHouseLord.id != cHouseLord.id)
            {
                vHouseLord.AdjustRelation(cHouseLord.id, -60);
                cHouseLord.AdjustRelation(vHouseLord.id, -60);
            }

            state.dynasty.InvalidateCaches();
            LifecycleAndSuccessionEngine.KillCharacter(state, victim, cause, rng);
        }

        private static void AddDebtIou(
            CampaignState state,
            int debtorLordId,
            int creditorLordId,
            int debtorKingdomId,
            int creditorKingdomId,
            float amount,
            int captiveCharId,
            string desc)
        {
            if (state.dynasty.captivityDebtIous == null) state.dynasty.captivityDebtIous = new List<CaptivityDebtIou>();
            state.dynasty.captivityDebtIous.Add(new CaptivityDebtIou
            {
                iouId = state.AllocateId(),
                debtorLordId = debtorLordId,
                creditorLordId = creditorLordId,
                debtorKingdomId = debtorKingdomId,
                creditorKingdomId = creditorKingdomId,
                remainingAmount = Math.Max(0f, amount),
                dailyInstallment = Math.Max(3f, amount / 90f),
                createdDay = state.totalDays,
                captiveCharId = captiveCharId,
                description = desc ?? "Ransom Debt",
                isActive = true
            });
        }

        private static void ApplyTariffWaiver(CampaignState state, int kingdomA, int kingdomB, int durationDays)
        {
            if (kingdomA <= 0 || kingdomB <= 0 || kingdomA == kingdomB) return;
            KingdomState ka = state.GetKingdom(kingdomA);
            KingdomState kb = state.GetKingdom(kingdomB);
            ka?.SetTariff(kingdomB, 0f, false);
            kb?.SetTariff(kingdomA, 0f, false);

            KingdomTradeDeal deal = state.GetTradeDeal(kingdomA, kingdomB);
            if (deal == null)
            {
                if (state.tradeDeals == null) state.tradeDeals = new List<KingdomTradeDeal>();
                deal = new KingdomTradeDeal { kingdomA = Math.Min(kingdomA, kingdomB), kingdomB = Math.Max(kingdomA, kingdomB) };
                state.tradeDeals.Add(deal);
            }
            deal.isEmbargo = false;
            deal.isTradePact = true;
            deal.tariffRate = 0f;
            deal.expiresOnDay = state.totalDays + durationDays;
        }

        private static int FindSwapCandidate(CampaignState state, int captorLordId, int captorKingdomId, int payerLordId, int payerKingdomId)
        {
            if (state?.dynasty?.captives == null) return -1;
            for (int i = 0; i < state.dynasty.captives.Count; i++)
            {
                CaptivityRecord c = state.dynasty.captives[i];
                if (c == null || !c.isActive || c.isHostageWard) continue;
                bool heldByPayer = c.captorHouseLordId == payerLordId || (payerKingdomId > 0 && c.captorKingdomId == payerKingdomId);
                bool belongsToCaptor = c.captiveOriginHouseLordId == captorLordId || (captorKingdomId > 0 && c.captiveKingdomId == captorKingdomId);
                if (heldByPayer && belongsToCaptor) return c.captiveCharId;
            }
            return -1;
        }

        private static FiefState FindMinorConcessionFief(List<FiefState> owned)
        {
            FiefState best = null;
            int bestTier = 999;
            for (int i = 0; i < owned.Count; i++)
            {
                FiefState f = owned[i];
                if (f == null || f.tier == FiefTier.Capital || f.tier == FiefTier.City) continue;
                if ((int)f.tier < bestTier)
                {
                    bestTier = (int)f.tier;
                    best = f;
                }
            }
            return best;
        }
    }
}
