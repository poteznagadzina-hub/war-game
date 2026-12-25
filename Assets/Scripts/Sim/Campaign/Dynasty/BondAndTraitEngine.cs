using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Manages 5-axis interpersonal bonds, trait modifiers, quick court interactions,
    /// and synchronization between Dynasty bonds and LordState.relations.
    /// </summary>
    public static class BondAndTraitEngine
    {
        public static CharacterBond GetOrCreateBond(CampaignState state, int charAId, int charBId)
        {
            if (state?.dynasty == null || charAId <= 0 || charBId <= 0 || charAId == charBId)
                return null;

            CharacterBond existing = state.dynasty.FindBond(charAId, charBId);
            if (existing != null) return existing;

            int minId = Math.Min(charAId, charBId);
            int maxId = Math.Max(charAId, charBId);
            var bond = new CharacterBond
            {
                charAId = minId,
                charBId = maxId
            };
            state.dynasty.bonds.Add(bond);
            return bond;
        }

        public static void AdjustBond(
            CampaignState state,
            int charAId,
            int charBId,
            int dAffection = 0,
            int dTrust = 0,
            int dRespect = 0,
            int dFear = 0,
            int dRivalry = 0,
            SkillTreeStore skills = null,
            bool syncLordRelation = true)
        {
            if (state?.dynasty == null) return;
            CharacterBond bond = GetOrCreateBond(state, charAId, charBId);
            if (bond == null) return;

            float posMult = 1f;
            if (skills != null && (dAffection > 0 || dTrust > 0 || dRespect > 0))
            {
                posMult = Math.Max(1f, skills.GetDiplomaticRelationMultiplier());
            }

            DynastyCharacter a = state.dynasty.GetCharacter(charAId);
            DynastyCharacter b = state.dynasty.GetCharacter(charBId);
            if (dAffection > 0 || dTrust > 0 || dRespect > 0)
            {
                float councilDip = 1f;
                if (a != null && a.originHouseLordId > 0)
                    councilDip = Math.Max(councilDip, HouseCouncilAndManorEngine.ComputeCouncilBonuses(state, a.originHouseLordId).bondAndLobbyGainMult);
                if (b != null && b.originHouseLordId > 0 && (a == null || b.originHouseLordId != a.originHouseLordId))
                    councilDip = Math.Max(councilDip, HouseCouncilAndManorEngine.ComputeCouncilBonuses(state, b.originHouseLordId).bondAndLobbyGainMult);
                posMult *= councilDip;
            }
            if (a != null && b != null)
            {
                if (dAffection > 0 && (a.HasTrait(CharacterTrait.Charismatic) || b.HasTrait(CharacterTrait.Charismatic)))
                    posMult += 0.15f;
                if (dTrust < 0 && (a.HasTrait(CharacterTrait.Paranoid) || b.HasTrait(CharacterTrait.Paranoid)))
                    dTrust = (int)Math.Round(dTrust * 1.35f);
                if (dRivalry > 0 && (a.HasTrait(CharacterTrait.Vengeful) || b.HasTrait(CharacterTrait.Vengeful)))
                    dRivalry = (int)Math.Round(dRivalry * 1.35f);
            }

            bond.affection += dAffection > 0 ? (int)Math.Round(dAffection * posMult) : dAffection;
            bond.trust += dTrust > 0 ? (int)Math.Round(dTrust * posMult) : dTrust;
            bond.respect += dRespect > 0 ? (int)Math.Round(dRespect * posMult) : dRespect;
            bond.fear += dFear;
            bond.rivalry += dRivalry;
            bond.ClampAxes();

            UpdateDynamicBondTags(bond);

            if (syncLordRelation)
                SyncBondToLordRelations(state, bond);
        }

        public static void AddBondTag(CampaignState state, int charAId, int charBId, BondType tag)
        {
            CharacterBond bond = GetOrCreateBond(state, charAId, charBId);
            if (bond == null) return;
            bond.AddBond(tag);
            SyncBondToLordRelations(state, bond);
        }

        public static void RemoveBondTag(CampaignState state, int charAId, int charBId, BondType tag)
        {
            CharacterBond bond = state?.dynasty?.FindBond(charAId, charBId);
            if (bond == null) return;
            bond.RemoveBond(tag);
        }

        public static void UpdateDynamicBondTags(CharacterBond bond)
        {
            if (bond == null) return;

            if (bond.affection >= 50 && bond.trust >= 40 && !bond.HasBond(BondType.Rival) && !bond.HasBond(BondType.Nemesis))
                bond.AddBond(BondType.Friend);
            else if (bond.affection < 20)
                bond.RemoveBond(BondType.Friend);

            if (bond.rivalry >= 45 && !bond.HasBond(BondType.Spouse))
                bond.AddBond(BondType.Rival);
            if (bond.rivalry >= 80 && bond.trust <= -30)
                bond.AddBond(BondType.Nemesis);
        }

        public static void SyncBondToLordRelations(CampaignState state, CharacterBond bond)
        {
            if (state?.dynasty == null || bond == null) return;
            DynastyCharacter a = state.dynasty.GetCharacter(bond.charAId);
            DynastyCharacter b = state.dynasty.GetCharacter(bond.charBId);
            if (a == null || b == null) return;

            if (a.lordId > 0 && b.lordId > 0 && a.lordId != b.lordId)
            {
                LordState la = state.GetLord(a.lordId);
                LordState lb = state.GetLord(b.lordId);
                if (la != null && lb != null)
                {
                    int score = bond.ComputeAggregateScore();
                    la.SetRelation(lb.id, score);
                    lb.SetRelation(la.id, score);
                }
            }
        }

        public static void SyncAllLordBonds(CampaignState state)
        {
            if (state?.dynasty?.bonds == null) return;
            for (int i = 0; i < state.dynasty.bonds.Count; i++)
            {
                SyncBondToLordRelations(state, state.dynasty.bonds[i]);
            }
        }

        public static float ComputeTraitCompatibility(DynastyCharacter a, DynastyCharacter b)
        {
            if (a == null || b == null) return 0f;
            float score = 0f;

            if (a.HasTrait(CharacterTrait.Charismatic)) score += 12f;
            if (b.HasTrait(CharacterTrait.Charismatic)) score += 12f;
            if (a.HasTrait(CharacterTrait.Honorable) && b.HasTrait(CharacterTrait.Honorable)) score += 15f;
            if (a.HasTrait(CharacterTrait.Lustful) && b.HasTrait(CharacterTrait.Lustful)) score += 10f;
            if (a.HasTrait(CharacterTrait.Chaste) && b.HasTrait(CharacterTrait.Chaste)) score += 10f;
            if (a.HasTrait(CharacterTrait.Ambitious) && b.HasTrait(CharacterTrait.Ambitious)) score -= 6f;
            if (a.HasTrait(CharacterTrait.Honorable) && b.HasTrait(CharacterTrait.Deceitful)) score -= 18f;
            if (b.HasTrait(CharacterTrait.Honorable) && a.HasTrait(CharacterTrait.Deceitful)) score -= 18f;
            if (a.HasTrait(CharacterTrait.Lustful) && b.HasTrait(CharacterTrait.Chaste)) score -= 12f;
            if (b.HasTrait(CharacterTrait.Lustful) && a.HasTrait(CharacterTrait.Chaste)) score -= 12f;
            if (a.HasTrait(CharacterTrait.Paranoid)) score -= 6f;
            if (b.HasTrait(CharacterTrait.Paranoid)) score -= 6f;
            if (a.HasTrait(CharacterTrait.Jealous) && b.HasTrait(CharacterTrait.Lustful)) score -= 16f;
            if (b.HasTrait(CharacterTrait.Jealous) && a.HasTrait(CharacterTrait.Lustful)) score -= 16f;
            if (a.HasTrait(CharacterTrait.Vengeful) && b.HasTrait(CharacterTrait.Vengeful)) score -= 8f;

            return score;
        }

        public static string GetTraitSummary(DynastyCharacter c)
        {
            if (c?.traits == null || c.traits.Count == 0) return "None";
            var names = new List<string>(c.traits.Count);
            for (int i = 0; i < c.traits.Count; i++)
                names.Add(c.traits[i].ToString());
            return string.Join(", ", names);
        }

        public static bool PerformQuickAction(
            CampaignState state,
            int actorLordId,
            int targetCharId,
            string action,
            Random rng,
            SkillTreeStore skills,
            out string message)
        {
            message = null;
            if (state?.dynasty == null)
            {
                message = "Dynasty state unavailable.";
                return false;
            }
            DynastyCharacter actor = state.dynasty.GetHouseHead(actorLordId);
            DynastyCharacter target = state.dynasty.GetCharacter(targetCharId);
            if (actor == null || target == null || !target.isAlive)
            {
                message = "Invalid court target.";
                return false;
            }
            if (actor.charId == target.charId)
            {
                message = "Cannot interact with yourself.";
                return false;
            }

            double roll = rng != null ? rng.NextDouble() : 0.5;
            float charisma = skills != null ? skills.GetCharismaAcceptanceBonus() : 0f;

            switch (action)
            {
                case "Befriend":
                    float friendChance = 0.55f + charisma * 0.5f + ComputeTraitCompatibility(actor, target) * 0.008f;
                    if (roll <= friendChance)
                    {
                        AdjustBond(state, actor.charId, target.charId, dAffection: 14, dTrust: 12, dRespect: 8, dRivalry: -8, skills: skills);
                        message = $"{target.FullName} warmed to your company (+Affection, +Trust).";
                    }
                    else
                    {
                        AdjustBond(state, actor.charId, target.charId, dAffection: 4, dRespect: -2, skills: skills);
                        message = $"{target.FullName} remained politely guarded.";
                    }
                    return true;

                case "Flirt":
                    float flirtBonus = (actor.HasTrait(CharacterTrait.Charismatic) ? 0.15f : 0f)
                        + (target.HasTrait(CharacterTrait.Lustful) ? 0.22f : 0f)
                        - (target.HasTrait(CharacterTrait.Chaste) ? 0.28f : 0f)
                        + charisma * 0.4f;
                    if (roll <= 0.48f + flirtBonus)
                    {
                        AdjustBond(state, actor.charId, target.charId, dAffection: 18, dTrust: 4, dRivalry: -4, skills: skills);
                        if (target.spouseCharId > 0 || actor.spouseCharId > 0)
                        {
                            if (roll < 0.28f + flirtBonus * 0.5f)
                            {
                                IntrigueAndSecretsEngine.StartAffair(state, actor.charId, target.charId, rng, out _, out string affMsg);
                                message = $"{target.FullName} returned your passion! {affMsg}";
                                return true;
                            }
                        }
                        message = $"{target.FullName} blushed at your courtly flirtation (+Affection).";
                    }
                    else
                    {
                        AdjustBond(state, actor.charId, target.charId, dAffection: -8, dRespect: -10, dRivalry: 12, skills: skills);
                        message = $"{target.FullName} coldly rebuffed your advances (-Respect, +Rivalry).";
                    }
                    return true;

                case "Insult":
                    AdjustBond(state, actor.charId, target.charId, dAffection: -18, dTrust: -14, dRespect: -12, dRivalry: 24, skills: skills);
                    state.dynasty.AddDrama(state, "Feud", 1,
                        $"{actor.FullName} publicly insulted {target.FullName}.",
                        "Sharp words echoed across the hall, deepening house rivalry.",
                        actor.charId, target.charId, actorLordId);
                    message = $"Publicly insulted {target.FullName} (+Rivalry, -Affection).";
                    return true;

                default:
                    message = "Unknown court action.";
                    return false;
            }
        }
    }
}
