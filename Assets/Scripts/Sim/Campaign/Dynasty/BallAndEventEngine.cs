using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Hosts royal balls with invited noble houses and generates multi-choice court drama
    /// event chains (Flirt, Toast, Slander, BrokerBetrothal, UncoverRumor, ChallengeDuel).
    /// </summary>
    public static class BallAndEventEngine
    {
        public const float BaseBallCost = 150f;
        public const float CostPerHouse = 25f;

        public static bool HostBall(
            CampaignState state,
            int hostLordId,
            List<int> invitedHouseLordIds,
            string theme,
            Random rng,
            out BallSession session,
            out string reason)
        {
            session = null;
            reason = null;
            if (state?.dynasty == null)
            {
                reason = "Dynasty state unavailable.";
                return false;
            }
            if (state.dynasty.hasActiveBall && state.dynasty.activeBall != null && state.dynasty.activeBall.isActive)
            {
                reason = "A court ball is already in progress.";
                return false;
            }

            LordState hostLord = state.GetLord(hostLordId);
            DynastyCharacter hostChar = state.dynasty.GetHouseHead(hostLordId);
            if (hostLord == null || hostChar == null)
            {
                reason = "Invalid host house.";
                return false;
            }

            var invitedHouses = new List<int>();
            var invitedChars = new List<int>();
            if (invitedHouseLordIds != null)
            {
                for (int i = 0; i < invitedHouseLordIds.Count; i++)
                {
                    int hid = invitedHouseLordIds[i];
                    if (hid <= 0 || hid == hostLordId || invitedHouses.Contains(hid)) continue;
                    DynastyCharacter head = state.dynasty.GetHouseHead(hid);
                    if (head == null || !head.isAlive) continue;
                    invitedHouses.Add(hid);
                    invitedChars.Add(head.charId);
                }
            }

            // If caller passed empty list, invite up to 6 fellow houses automatically
            if (invitedHouses.Count == 0 && state.lords != null)
            {
                for (int i = 0; i < state.lords.Count && invitedHouses.Count < 6; i++)
                {
                    LordState l = state.lords[i];
                    if (l == null || l.id == hostLordId) continue;
                    DynastyCharacter head = state.dynasty.GetHouseHead(l.id);
                    if (head == null || !head.isAlive) continue;
                    invitedHouses.Add(l.id);
                    invitedChars.Add(head.charId);
                }
            }

            float cost = BaseBallCost + invitedHouses.Count * CostPerHouse;
            if (hostLord.gold < cost)
            {
                reason = $"Hosting this ball requires {cost:0} uncia (have {hostLord.gold:0}).";
                return false;
            }

            hostLord.gold -= cost;
            hostLord.renown += 4f + invitedHouses.Count * 0.5f;

            session = new BallSession
            {
                ballId = state.AllocateId(),
                hostLordId = hostLordId,
                hostCharId = hostChar.charId,
                theme = string.IsNullOrWhiteSpace(theme) ? "Grand Court Ball" : theme.Trim(),
                dayHosted = state.totalDays,
                round = 1,
                maxRounds = 3,
                isActive = true,
                costGold = cost,
                invitedHouseLordIds = invitedHouses,
                invitedCharIds = invitedChars,
                lastOutcome = "Music fills the grand hall. Choose how to shape the evening."
            };

            GenerateRoundChoices(state, session, rng ?? new Random(state.seed + state.totalDays + session.ballId));

            state.dynasty.activeBall = session;
            state.dynasty.hasActiveBall = true;
            state.dynasty.AddDrama(state, "Ball", 1,
                $"{hostChar.FullName} hosted the {session.theme}.",
                $"{invitedHouses.Count} noble house(s) attended (cost {cost:0} uncia).",
                hostChar.charId, -1, hostLordId);

            reason = $"Hosted {session.theme} with {invitedHouses.Count} guest houses!";
            return true;
        }

        public static void GenerateRoundChoices(CampaignState state, BallSession session, Random rng)
        {
            if (state?.dynasty == null || session == null) return;
            session.choices.Clear();

            int guestCount = session.invitedCharIds.Count;
            if (guestCount == 0) return;

            int PickGuest() => session.invitedCharIds[rng.Next(guestCount)];

            int gFlirt = PickGuest();
            int gToast = PickGuest();
            int gSlander = PickGuest();
            int gBroker = PickGuest();
            int gRumor = PickGuest();
            int gDuel = PickGuest();

            DynastyCharacter cFlirt = state.dynasty.GetCharacter(gFlirt);
            DynastyCharacter cToast = state.dynasty.GetCharacter(gToast);
            DynastyCharacter cSlander = state.dynasty.GetCharacter(gSlander);
            DynastyCharacter cBroker = state.dynasty.GetCharacter(gBroker);
            DynastyCharacter cRumor = state.dynasty.GetCharacter(gRumor);
            DynastyCharacter cDuel = state.dynasty.GetCharacter(gDuel);

            session.choices.Add(new BallChoice
            {
                choiceId = 1,
                action = BallChoiceAction.Flirt,
                targetCharId = gFlirt,
                targetHouseLordId = cFlirt?.originHouseLordId ?? -1,
                label = $"Flirt with {cFlirt?.firstName ?? "Guest"}",
                description = $"Court {cFlirt?.FullName} on the balcony. High Affection gain — may spark a secret affair."
            });
            session.choices.Add(new BallChoice
            {
                choiceId = 2,
                action = BallChoiceAction.Toast,
                targetCharId = gToast,
                targetHouseLordId = cToast?.originHouseLordId ?? -1,
                label = $"Toast {cToast?.houseName ?? "Guest House"}",
                description = "Raise a cup to honor a noble house. Boosts Trust, Respect, and Influence."
            });
            session.choices.Add(new BallChoice
            {
                choiceId = 3,
                action = BallChoiceAction.Slander,
                targetCharId = gSlander,
                targetHouseLordId = cSlander?.originHouseLordId ?? -1,
                label = $"Whisper Slander against {cSlander?.firstName ?? "Rival"}",
                description = "Spread cutting rumors to lower their standing and fuel rivalry."
            });
            session.choices.Add(new BallChoice
            {
                choiceId = 4,
                action = BallChoiceAction.BrokerBetrothal,
                targetCharId = gBroker,
                targetHouseLordId = cBroker?.originHouseLordId ?? -1,
                label = $"Broker Match with {cBroker?.houseName ?? "House"}",
                description = "Sound out a noble marriage or betrothal alliance with warm goodwill."
            });
            session.choices.Add(new BallChoice
            {
                choiceId = 5,
                action = BallChoiceAction.UncoverRumor,
                targetCharId = gRumor,
                targetHouseLordId = cRumor?.originHouseLordId ?? -1,
                label = $"Listen for Rumors near {cRumor?.firstName ?? "Courtiers"}",
                description = "Attempt to uncover a hidden court secret or active plot."
            });
            session.choices.Add(new BallChoice
            {
                choiceId = 6,
                action = BallChoiceAction.ChallengeDuel,
                targetCharId = gDuel,
                targetHouseLordId = cDuel?.originHouseLordId ?? -1,
                label = $"Challenge {cDuel?.firstName ?? "Rival"} to a Duel",
                description = "Demand satisfaction in the courtyard. Major Respect or bitter Nemesis."
            });
        }

        public static bool ResolveBallChoice(
            CampaignState state,
            int actorLordId,
            int choiceId,
            SkillTreeStore skills,
            Random rng,
            out string outcomeText)
        {
            outcomeText = null;
            if (state?.dynasty == null || !state.dynasty.hasActiveBall || state.dynasty.activeBall == null || !state.dynasty.activeBall.isActive)
            {
                outcomeText = "No active ball session.";
                return false;
            }

            BallSession session = state.dynasty.activeBall;
            BallChoice choice = null;
            for (int i = 0; i < session.choices.Count; i++)
            {
                if (session.choices[i] != null && session.choices[i].choiceId == choiceId)
                {
                    choice = session.choices[i];
                    break;
                }
            }
            if (choice == null)
            {
                outcomeText = "Invalid ball choice.";
                return false;
            }

            if (rng == null) rng = new Random(state.seed + state.totalDays + choiceId * 17);
            LordState actorLord = state.GetLord(actorLordId);
            DynastyCharacter actor = state.dynasty.GetHouseHead(actorLordId);
            DynastyCharacter target = state.dynasty.GetCharacter(choice.targetCharId);
            if (actor == null || target == null)
            {
                outcomeText = "Target is no longer present.";
                return false;
            }

            float charisma = skills != null ? skills.GetCharismaAcceptanceBonus() : 0f;
            double roll = rng.NextDouble();

            switch (choice.action)
            {
                case BallChoiceAction.Flirt:
                    float flirtMod = (actor.HasTrait(CharacterTrait.Charismatic) ? 0.18f : 0f)
                        + (target.HasTrait(CharacterTrait.Lustful) ? 0.22f : 0f)
                        - (target.HasTrait(CharacterTrait.Chaste) ? 0.25f : 0f) + charisma * 0.4f;
                    if (roll <= 0.55f + flirtMod)
                    {
                        BondAndTraitEngine.AdjustBond(state, actor.charId, target.charId, dAffection: 22, dTrust: 6, dRivalry: -8, skills: skills);
                        if ((actor.spouseCharId > 0 || target.spouseCharId > 0) && roll < 0.35f)
                        {
                            IntrigueAndSecretsEngine.StartAffair(state, actor.charId, target.charId, rng, out _, out string affMsg);
                            outcomeText = $"A forbidden spark ignited with {target.FullName}! {affMsg}";
                        }
                        else
                        {
                            outcomeText = $"Your dance with {target.FullName} captivated the court (+22 Affection).";
                        }
                    }
                    else
                    {
                        BondAndTraitEngine.AdjustBond(state, actor.charId, target.charId, dAffection: -10, dRespect: -8, dRivalry: 14, skills: skills);
                        outcomeText = $"{target.FullName} scorned your advance before the guests (-Respect, +Rivalry).";
                    }
                    break;

                case BallChoiceAction.Toast:
                    BondAndTraitEngine.AdjustBond(state, actor.charId, target.charId, dAffection: 12, dTrust: 16, dRespect: 14, dRivalry: -10, skills: skills);
                    if (actorLord != null) actorLord.influence += 4f;
                    outcomeText = $"Your eloquent toast honored {target.houseName} (+Trust, +Respect, +4 Influence).";
                    break;

                case BallChoiceAction.Slander:
                    float slyMod = actor.HasTrait(CharacterTrait.Deceitful) ? 0.20f : 0f;
                    if (roll <= 0.58f + slyMod)
                    {
                        BondAndTraitEngine.AdjustBond(state, actor.charId, target.charId, dAffection: -14, dTrust: -16, dRespect: -10, dFear: 10, dRivalry: 22, skills: skills);
                        LordState targetLord = state.GetLord(target.originHouseLordId);
                        if (targetLord != null) targetLord.renown = Math.Max(0f, targetLord.renown - 3f);
                        outcomeText = $"Sharp whispers tarnished {target.FullName}'s reputation at court (+Rivalry).";
                    }
                    else
                    {
                        BondAndTraitEngine.AdjustBond(state, actor.charId, target.charId, dRespect: -16, dTrust: -20, dRivalry: 28, skills: skills);
                        outcomeText = $"Your slander backfired! Guests judged your conduct harshly (-Respect).";
                    }
                    break;

                case BallChoiceAction.BrokerBetrothal:
                    BondAndTraitEngine.AdjustBond(state, actor.charId, target.charId, dAffection: 10, dTrust: 14, dRespect: 12, skills: skills);
                    if (actorLord != null) actorLord.influence += 3f;
                    outcomeText = $"{target.houseName} welcomed talks of future kinship (+Trust, +Respect, ready for Marriage proposal).";
                    break;

                case BallChoiceAction.UncoverRumor:
                    bool found = TryDiscoverRandomSecret(state, out SecretRecord secret);
                    if (found && secret != null)
                    {
                        outcomeText = $"Whispered secret uncovered: {secret.summary}";
                    }
                    else
                    {
                        // Create a juicy embezzlement rumor about a guest
                        var s = new SecretRecord
                        {
                            secretId = state.AllocateId(),
                            kind = SecretKind.Embezzlement,
                            subjectCharId = target.charId,
                            ownerHouseLordId = target.originHouseLordId,
                            discoveryRisk = 0.01f,
                            isDiscovered = true,
                            createdDay = state.totalDays,
                            summary = $"{target.FullName} skimmed tax coin from the royal treasury."
                        };
                        state.dynasty.secrets.Add(s);
                        outcomeText = $"You caught wind of a secret: {s.summary}";
                    }
                    break;

                case BallChoiceAction.ChallengeDuel:
                    if (roll <= 0.55f + (actor.HasTrait(CharacterTrait.Honorable) ? 0.12f : 0f))
                    {
                        BondAndTraitEngine.AdjustBond(state, actor.charId, target.charId, dRespect: 20, dFear: 22, dRivalry: 18, skills: skills);
                        if (actorLord != null) actorLord.renown += 6f;
                        outcomeText = $"You bested {target.FullName} in the courtyard duel! (+Respect, +Fear, +6 Renown).";
                    }
                    else
                    {
                        BondAndTraitEngine.AdjustBond(state, actor.charId, target.charId, dRespect: -12, dRivalry: 30, skills: skills);
                        BondAndTraitEngine.AddBondTag(state, actor.charId, target.charId, BondType.Nemesis);
                        outcomeText = $"The duel against {target.FullName} ended in bitter humiliation and blood feud (+Nemesis).";
                    }
                    break;
            }

            session.lastOutcome = outcomeText;
            state.dynasty.AddDrama(state, "Ball", choice.action == BallChoiceAction.ChallengeDuel ? 2 : 1,
                $"Ball Event ({choice.action}): {actor.firstName} & {target.firstName}",
                outcomeText, actor.charId, target.charId, actorLordId);

            if (session.round >= session.maxRounds)
            {
                session.isActive = false;
                state.dynasty.hasActiveBall = false;
                session.choices.Clear();
                session.lastOutcome = $"{outcomeText} — The {session.theme} drew to a memorable close.";
            }
            else
            {
                session.round++;
                GenerateRoundChoices(state, session, rng);
            }

            return true;
        }

        public static void CloseBall(CampaignState state)
        {
            if (state?.dynasty?.activeBall != null)
                state.dynasty.activeBall.isActive = false;
            if (state?.dynasty != null)
                state.dynasty.hasActiveBall = false;
        }

        private static bool TryDiscoverRandomSecret(CampaignState state, out SecretRecord found)
        {
            found = null;
            if (state?.dynasty?.secrets == null) return false;
            for (int i = 0; i < state.dynasty.secrets.Count; i++)
            {
                SecretRecord s = state.dynasty.secrets[i];
                if (s != null && !s.isDiscovered && !s.isExposed)
                {
                    s.isDiscovered = true;
                    found = s;
                    return true;
                }
            }
            return false;
        }
    }
}
