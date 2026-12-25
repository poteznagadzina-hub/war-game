using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public static partial class PoliticsSystem
    {
        // ----------------------------------------------------------------
        // Internal Politics: Lobbying, Factions, Independence & Throne Claim
        // ----------------------------------------------------------------

        public static bool LobbyLord(
            CampaignState state,
            int actorLordId,
            int targetLordId,
            float goldGift,
            float influenceSpent,
            out string reason)
        {
            reason = null;
            if (state == null)
            {
                reason = "Invalid campaign state.";
                return false;
            }
            if (actorLordId == targetLordId)
            {
                reason = "Cannot lobby yourself.";
                return false;
            }
            if (goldGift < 0f || influenceSpent < 0f || (goldGift <= 0f && influenceSpent <= 0f))
            {
                reason = "Must offer gold or spend influence to lobby.";
                return false;
            }

            LordState actor = state.GetLord(actorLordId);
            LordState target = state.GetLord(targetLordId);
            if (actor == null || target == null)
            {
                reason = "Lord not found.";
                return false;
            }
            if (actor.gold < goldGift)
            {
                reason = $"Requires {goldGift:0} uncia (have {actor.gold:0}).";
                return false;
            }
            if (actor.influence < influenceSpent)
            {
                reason = $"Requires {influenceSpent:0.#} Influence (have {actor.influence:0.#}).";
                return false;
            }

            actor.gold -= goldGift;
            target.gold += goldGift;
            actor.influence -= influenceSpent;

            float rawGain = (goldGift / 25f) + (influenceSpent * 1.2f);
            if (target.personality == LordPersonality.Mercantile && goldGift > 0f) rawGain *= 1.25f;
            if (target.personality == LordPersonality.Honorable && influenceSpent > 0f) rawGain *= 1.20f;
            rawGain += CharacterSystem.GetDiplomacyOpinionBonus(actor) * 0.5f;
            rawGain *= HouseCouncilAndManorEngine.ComputeCouncilBonuses(state, actor.id).bondAndLobbyGainMult;
            rawGain *= UniversityPatronageEngine.GetHouseBonuses(state, actor.id).lobbyGainMult;

            int delta = Math.Max(2, Math.Min(35, (int)Math.Round(rawGain)));
            target.AdjustRelation(actor.id, delta);
            actor.AdjustRelation(target.id, Math.Max(1, delta / 2));

            reason = $"Lobbied {target.name} (+{delta} relation, now {target.GetRelation(actor.id)}).";
            return true;
        }

        public static bool CreateOrJoinFaction(
            CampaignState state,
            int lordId,
            FactionType type,
            string customName,
            out string reason)
        {
            reason = null;
            if (state == null)
            {
                reason = "Invalid campaign state.";
                return false;
            }

            LordState lord = state.GetLord(lordId);
            if (lord == null)
            {
                reason = "Lord not found.";
                return false;
            }

            KingdomState kingdom = state.GetKingdom(lord.kingdomId);
            if (kingdom == null)
            {
                reason = "Kingdom not found.";
                return false;
            }

            if (lord.isRuler && (type == FactionType.IndependenceLeague || type == FactionType.ClaimantFaction))
            {
                reason = "The reigning Sovereign cannot join a rebel or claimant faction.";
                return false;
            }

            LeaveFaction(state, lordId);

            if (kingdom.factions == null) kingdom.factions = new List<PoliticalFaction>();

            // Join existing faction of matching type (unless a distinct custom name was specified and doesn't match)
            for (int i = 0; i < kingdom.factions.Count; i++)
            {
                PoliticalFaction f = kingdom.factions[i];
                if (f == null || f.factionType != type) continue;
                if (string.IsNullOrWhiteSpace(customName) ||
                    string.Equals(f.name, customName.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    if (!f.memberLordIds.Contains(lordId))
                        f.memberLordIds.Add(lordId);
                    lord.factionId = f.factionId;
                    reason = $"Joined {f.name}.";
                    return true;
                }
            }

            string fName = !string.IsNullOrWhiteSpace(customName)
                ? customName.Trim()
                : $"{kingdom.name} {CampaignEnumHelpers.GetFactionTypeLabel(type)}";

            var created = new PoliticalFaction
            {
                factionId = state.AllocateId(),
                kingdomId = kingdom.id,
                factionType = type,
                name = fName,
                leaderLordId = lordId,
                memberLordIds = new List<int> { lordId }
            };

            kingdom.factions.Add(created);
            lord.factionId = created.factionId;

            if (lord.isPlayer)
                state.AddLog("Politics", $"{lord.name} founded the {fName} in {kingdom.name}.");

            reason = $"Founded {fName}.";
            return true;
        }

        public static bool LeaveFaction(CampaignState state, int lordId)
        {
            if (state == null) return false;
            LordState lord = state.GetLord(lordId);
            if (lord == null || lord.factionId <= 0) return false;

            KingdomState kingdom = state.GetKingdom(lord.kingdomId);
            if (kingdom != null && kingdom.factions != null)
            {
                for (int i = kingdom.factions.Count - 1; i >= 0; i--)
                {
                    PoliticalFaction f = kingdom.factions[i];
                    if (f == null || f.factionId != lord.factionId) continue;

                    f.memberLordIds.Remove(lordId);
                    if (f.memberLordIds.Count == 0)
                    {
                        kingdom.factions.RemoveAt(i);
                    }
                    else if (f.leaderLordId == lordId)
                    {
                        f.leaderLordId = f.memberLordIds[0];
                    }
                    break;
                }
            }

            lord.factionId = -1;
            return true;
        }

        public static bool DeclareIndependence(
            CampaignState state,
            CongiaWorldBlueprint world,
            int lordId,
            string newKingdomName,
            out int newKingdomId,
            out string reason)
        {
            newKingdomId = -1;
            reason = null;

            if (state == null || world == null)
            {
                reason = "Invalid campaign state.";
                return false;
            }

            LordState lord = state.GetLord(lordId);
            if (lord == null)
            {
                reason = "Lord not found.";
                return false;
            }
            if (lord.isRuler)
            {
                reason = "You are already the sovereign ruler of your kingdom.";
                return false;
            }

            KingdomState oldKingdom = state.GetKingdom(lord.kingdomId);
            if (oldKingdom == null)
            {
                reason = "Origin kingdom not found.";
                return false;
            }

            List<FiefState> lordFiefs = state.GetFiefsOwnedByLord(lordId);
            if (lordFiefs.Count == 0)
            {
                reason = "Must hold at least one fief to declare independence.";
                return false;
            }

            // Keep kingdom IDs compact (< 255) so WorldMapRenderer's GPU LUT Row 2.r encodes cleanly!
            int maxId = 0;
            for (int i = 0; i < state.kingdoms.Count; i++)
            {
                if (state.kingdoms[i] != null && state.kingdoms[i].id > maxId)
                    maxId = state.kingdoms[i].id;
            }
            newKingdomId = maxId + 1;

            // Gather rebel lords: initiator + allied IndependenceLeague faction members
            var rebelLords = new List<LordState> { lord };
            PoliticalFaction indFaction = FindFaction(oldKingdom, lord.factionId);
            if (indFaction != null && indFaction.factionType == FactionType.IndependenceLeague)
            {
                for (int i = 0; i < indFaction.memberLordIds.Count; i++)
                {
                    int mid = indFaction.memberLordIds[i];
                    if (mid == lordId) continue;
                    LordState ally = state.GetLord(mid);
                    if (ally != null && !ally.isRuler && ally.kingdomId == oldKingdom.id)
                        rebelLords.Add(ally);
                }
            }

            // Pick best capital fief from lord's owned fiefs
            FiefState capFief = lordFiefs[0];
            for (int i = 1; i < lordFiefs.Count; i++)
            {
                if (lordFiefs[i].tier > capFief.tier ||
                    (lordFiefs[i].tier == capFief.tier && lordFiefs[i].population > capFief.population))
                    capFief = lordFiefs[i];
            }

            string kName = !string.IsNullOrWhiteSpace(newKingdomName)
                ? newKingdomName.Trim()
                : $"Free Realm of {lord.houseName}";

            var newKingdom = new KingdomState
            {
                id = newKingdomId,
                name = kName,
                fullName = kName.StartsWith("Kingdom", StringComparison.OrdinalIgnoreCase) ||
                           kName.StartsWith("Republic", StringComparison.OrdinalIgnoreCase) ||
                           kName.StartsWith("Empire", StringComparison.OrdinalIgnoreCase)
                    ? kName
                    : $"Kingdom of {kName}",
                colorHex = !string.IsNullOrEmpty(lord.bannerColorHex) ? lord.bannerColorHex : "#D95F02",
                politicalSystem = oldKingdom.politicalSystem,
                rulerLordId = lord.id,
                capitalFiefId = capFief.fiefId,
                suzerainKingdomId = -1,
                treasury = 500f,
                vassalTaxRate = 0.15f,
                warExhaustion = 0f,
                nextElectionDay = oldKingdom.politicalSystem == PoliticalSystemType.MerchantRepublic
                    ? state.totalDays + RepublicElectionIntervalDays
                    : 0
            };

            // Seed diplomacy & tariffs with all existing kingdoms
            for (int i = 0; i < state.kingdoms.Count; i++)
            {
                KingdomState other = state.kingdoms[i];
                if (other == null) continue;
                bool isOld = other.id == oldKingdom.id;
                DiplomaticStance stance = isOld ? DiplomaticStance.Rival : DiplomaticStance.Neutral;
                int opinion = isOld ? -80 : 0;
                float tariff = isOld ? 0.40f : 0.10f;

                newKingdom.SetRelation(other.id, stance, opinion);
                newKingdom.SetTariff(other.id, tariff, false);
                other.SetRelation(newKingdomId, stance, opinion);
                other.SetTariff(newKingdomId, tariff, false);

                state.tradeDeals.Add(new KingdomTradeDeal
                {
                    kingdomA = Math.Min(other.id, newKingdomId),
                    kingdomB = Math.Max(other.id, newKingdomId),
                    isTradePact = false,
                    isEmbargo = false,
                    tariffRate = tariff,
                    expiresOnDay = -1
                });
            }

            state.kingdoms.Add(newKingdom);

            // Transfer all rebel lords and their fiefs to the new kingdom
            int totalRebelFiefs = 0;
            for (int i = 0; i < rebelLords.Count; i++)
            {
                LordState rl = rebelLords[i];
                LeaveFaction(state, rl.id);
                rl.kingdomId = newKingdomId;

                List<FiefState> rf = state.GetFiefsOwnedByLord(rl.id);
                for (int f = 0; f < rf.Count; f++)
                {
                    rf[f].ownerKingdomId = newKingdomId;
                    rf[f].occupierKingdomId = -1;
                    rf[f].occupierLordId = -1;
                    totalRebelFiefs++;
                }

                if (rl.id == lordId)
                {
                    rl.isRuler = true;
                    rl.rank = NobleRank.Sovereign;
                }
                else
                {
                    rl.rank = BuildingDatabase.GetRankForFiefCount(rf.Count, false);
                }
            }

            // Old sovereign holds a fierce grudge
            LordState oldRuler = state.GetLord(oldKingdom.rulerLordId);
            if (oldRuler != null)
                oldRuler.AdjustRelation(lordId, -60);

            state.RebuildLookupCaches();
            reason = $"{lord.name} declared independence, founding {newKingdom.fullName} with {rebelLords.Count} house(s) and {totalRebelFiefs} fief(s)!";
            state.AddLog("Politics", reason, capFief.fiefId);
            return true;
        }

        public static float GetThroneSupportRatio(
            CampaignState state,
            int lordId,
            out int supporters,
            out int totalPeers)
        {
            supporters = 0;
            totalPeers = 0;
            if (state == null) return 0f;

            LordState claimant = state.GetLord(lordId);
            if (claimant == null) return 0f;

            KingdomState kingdom = state.GetKingdom(claimant.kingdomId);
            if (kingdom == null) return 0f;

            List<LordState> kLords = state.GetLordsInKingdom(kingdom.id);
            for (int i = 0; i < kLords.Count; i++)
            {
                LordState peer = kLords[i];
                if (peer == null || peer.id == kingdom.rulerLordId) continue;

                totalPeers++;
                if (peer.id == lordId)
                {
                    supporters++;
                    continue;
                }

                bool sameFaction = claimant.factionId > 0 && peer.factionId == claimant.factionId;
                int relClaimant = peer.GetRelation(lordId);
                int relRuler = peer.GetRelation(kingdom.rulerLordId);

                if (sameFaction || relClaimant > relRuler + 10)
                    supporters++;
            }

            return totalPeers > 0 ? (float)supporters / totalPeers : 1f;
        }

        public static bool ClaimThrone(
            CampaignState state,
            CongiaWorldBlueprint world,
            int lordId,
            out string reason)
        {
            reason = null;
            if (state == null || world == null)
            {
                reason = "Invalid campaign state.";
                return false;
            }

            LordState claimant = state.GetLord(lordId);
            if (claimant == null)
            {
                reason = "Lord not found.";
                return false;
            }

            KingdomState kingdom = state.GetKingdom(claimant.kingdomId);
            if (kingdom == null)
            {
                reason = "Kingdom not found.";
                return false;
            }
            if (claimant.isRuler || kingdom.rulerLordId == lordId)
            {
                reason = "You already rule this kingdom.";
                return false;
            }

            LordState oldRuler = state.GetLord(kingdom.rulerLordId);
            float supportRatio = GetThroneSupportRatio(state, lordId, out int supporters, out int totalPeers);

            // MerchantRepublic election win check OR >60% noble support -> peaceful throne assumption
            bool republicElectionWin = kingdom.politicalSystem == PoliticalSystemType.MerchantRepublic &&
                                       oldRuler != null &&
                                       ComputeDogeElectionScore(state, claimant) > ComputeDogeElectionScore(state, oldRuler) * 1.15f;

            if (supportRatio > 0.60f || republicElectionWin)
            {
                SwapKingdomRuler(state, kingdom, oldRuler, claimant);
                if (oldRuler != null)
                    oldRuler.AdjustRelation(claimant.id, -35);

                string how = republicElectionWin && supportRatio <= 0.60f
                    ? "by Senate acclaim"
                    : $"with {Math.Round(supportRatio * 100f)}% noble backing ({supporters}/{totalPeers})";

                reason = $"{claimant.name} peacefully assumed leadership of {kingdom.fullName} {how}!";
                state.AddLog("Politics", reason, kingdom.capitalFiefId);
                return true;
            }

            // Otherwise: spark a Claimant rebellion / ruler-swap duel challenge!
            CreateOrJoinFaction(state, lordId, FactionType.ClaimantFaction, $"{claimant.houseName} Claimants", out _);
            if (oldRuler != null)
                oldRuler.AdjustRelation(claimant.id, -45);

            int duelFiefId = kingdom.capitalFiefId > 0 ? kingdom.capitalFiefId
                : (claimant.army != null ? claimant.army.currentFiefId : -1);

            if (claimant.isPlayer || (oldRuler != null && oldRuler.isPlayer))
            {
                var challenge = new PendingEncounter
                {
                    encounterId = state.AllocateId(),
                    kind = EncounterKind.FieldBattle,
                    fiefId = duelFiefId,
                    attackerLordId = claimant.id,
                    defenderLordId = oldRuler != null ? oldRuler.id : -1,
                    isPlayerAttacker = claimant.isPlayer,
                    resolved = false
                };

                state.hasActiveEncounter = true;
                state.activeEncounter = challenge;

                reason = $"Support was {Math.Round(supportRatio * 100f)}% (<=60%) — Claimant rebellion sparked! Defeat {(oldRuler != null ? oldRuler.name : "the Crown")} to seize the throne.";
                state.AddLog("Politics", reason, duelFiefId);
                return true;
            }
            else
            {
                // AI vs AI claimant rebellion resolved militarily
                float claimantPow = claimant.army != null ? claimant.army.GetCombatPower() : 100f;
                float rulerPow = (oldRuler != null && oldRuler.army != null) ? oldRuler.army.GetCombatPower() : 120f;

                if (claimantPow * (1f + supportRatio * 0.5f) > rulerPow)
                {
                    SwapKingdomRuler(state, kingdom, oldRuler, claimant);
                    reason = $"Claimant rebellion succeeded! {claimant.name} overthrew {oldRuler?.name} in {kingdom.name}.";
                }
                else
                {
                    claimant.renown = Math.Max(0f, claimant.renown - 10f);
                    reason = $"Claimant rebellion by {claimant.name} was crushed by {oldRuler?.name} in {kingdom.name}.";
                }

                state.AddLog("Politics", reason, duelFiefId);
                return true;
            }
        }

    }
}
