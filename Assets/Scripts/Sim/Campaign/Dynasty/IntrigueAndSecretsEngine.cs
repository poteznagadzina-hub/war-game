using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Handles secret affairs, illegitimate births, bastard legitimization, blackmail,
    /// intrigue plots (Assassination, Defection, Sabotage, Slander, BreakAlliance, Blackmail),
    /// exposing secrets/plots, and betrayal casus belli war triggers.
    /// </summary>
    public static class IntrigueAndSecretsEngine
    {
        public static bool StartAffair(
            CampaignState state,
            int charAId,
            int charBId,
            Random rng,
            out SecretRecord secret,
            out string reason)
        {
            secret = null;
            reason = null;
            if (state?.dynasty == null)
            {
                reason = "Dynasty state unavailable.";
                return false;
            }
            DynastyCharacter a = state.dynasty.GetCharacter(charAId);
            DynastyCharacter b = state.dynasty.GetCharacter(charBId);
            if (a == null || b == null || !a.isAlive || !b.isAlive || a.charId == b.charId)
            {
                reason = "Invalid lovers.";
                return false;
            }

            CharacterBond existing = state.dynasty.FindBond(a.charId, b.charId);
            if (existing != null && existing.HasBond(BondType.Lover))
            {
                reason = "They are already secret lovers.";
                return false;
            }

            BondAndTraitEngine.AddBondTag(state, a.charId, b.charId, BondType.Lover);
            BondAndTraitEngine.AdjustBond(state, a.charId, b.charId, dAffection: 26, dTrust: 10);

            float risk = 0.012f;
            if (a.HasTrait(CharacterTrait.Lustful) || b.HasTrait(CharacterTrait.Lustful)) risk += 0.008f;
            if (a.HasTrait(CharacterTrait.Deceitful) || b.HasTrait(CharacterTrait.Deceitful)) risk -= 0.005f;
            DynastyCharacter spouseA = state.dynasty.GetCharacter(a.spouseCharId);
            DynastyCharacter spouseB = state.dynasty.GetCharacter(b.spouseCharId);
            if ((spouseA != null && (spouseA.HasTrait(CharacterTrait.Paranoid) || spouseA.HasTrait(CharacterTrait.Jealous))) ||
                (spouseB != null && (spouseB.HasTrait(CharacterTrait.Paranoid) || spouseB.HasTrait(CharacterTrait.Jealous))))
            {
                risk += 0.012f;
            }
            risk = Math.Max(0.003f, Math.Min(0.08f, risk));

            secret = new SecretRecord
            {
                secretId = state.AllocateId(),
                kind = SecretKind.Affair,
                subjectCharId = a.charId,
                partnerCharId = b.charId,
                ownerHouseLordId = a.originHouseLordId,
                discoveryRisk = risk,
                isDiscovered = false,
                createdDay = state.totalDays,
                summary = $"Secret affair between {a.FullName} and {b.FullName}."
            };
            state.dynasty.secrets.Add(secret);

            reason = $"Secret affair begun between {a.firstName} and {b.firstName}.";
            return true;
        }

        public static bool SpawnAffairChild(
            CampaignState state,
            DynastyCharacter mother,
            DynastyCharacter trueFather,
            Random rng,
            out DynastyCharacter child,
            out SecretRecord bastardSecret,
            bool hideAsLegitimateToSpouse = false)
        {
            child = null;
            bastardSecret = null;
            if (state?.dynasty == null || mother == null || trueFather == null) return false;
            if (rng == null) rng = new Random(state.seed + state.totalDays + 73);

            Gender cg = rng.Next(2) == 0 ? Gender.Male : Gender.Female;
            int officialFatherId = mother.spouseCharId > 0 ? mother.spouseCharId : -1;
            int houseLordId = mother.originHouseLordId > 0 ? mother.originHouseLordId : trueFather.originHouseLordId;
            float avgBeauty = (mother.beauty + trueFather.beauty) * 0.5f;

            child = new DynastyCharacter
            {
                charId = state.AllocateId(),
                firstName = DynastyInitializer.PickName(cg, rng),
                houseName = mother.houseName,
                bannerColorHex = mother.bannerColorHex,
                kingdomId = mother.kingdomId,
                lordId = -1,
                originHouseLordId = houseLordId,
                gender = cg,
                age = 0,
                birthYear = state.year,
                isAlive = true,
                isBastard = !hideAsLegitimateToSpouse,
                isLegitimized = false,
                fertility = (float)Math.Round(0.45 + rng.NextDouble() * 0.45, 2),
                beauty = Math.Max(15f, Math.Min(95f, avgBeauty + rng.Next(-14, 15))),
                education = 5f,
                motherCharId = mother.charId,
                fatherCharId = officialFatherId,
                trueFatherCharId = trueFather.charId
            };
            child.ClampStats();
            mother.childCharIds.Add(child.charId);
            if (officialFatherId > 0)
            {
                DynastyCharacter offFather = state.dynasty.GetCharacter(officialFatherId);
                offFather?.childCharIds.Add(child.charId);
            }
            state.dynasty.characters.Add(child);
            state.dynasty.InvalidateCaches();

            bastardSecret = new SecretRecord
            {
                secretId = state.AllocateId(),
                kind = SecretKind.BastardParentage,
                subjectCharId = mother.charId,
                partnerCharId = trueFather.charId,
                relatedChildCharId = child.charId,
                ownerHouseLordId = houseLordId,
                discoveryRisk = 0.015f,
                isDiscovered = false,
                createdDay = state.totalDays,
                summary = $"{child.firstName} was born out of wedlock to {mother.firstName} and {trueFather.FullName}."
            };
            state.dynasty.secrets.Add(bastardSecret);

            state.dynasty.AddDrama(state, hideAsLegitimateToSpouse ? "Succession" : "Affair", hideAsLegitimateToSpouse ? 1 : 2,
                hideAsLegitimateToSpouse
                    ? $"Birth in {mother.houseName}: {child.firstName} was born!"
                    : $"Illegitimate Birth: {child.firstName} born to {mother.firstName}.",
                hideAsLegitimateToSpouse
                    ? "The household celebrates the newborn (true parentage remains a whispered secret)."
                    : "Whispered parentage could ignite a succession scandal if exposed.",
                mother.charId, hideAsLegitimateToSpouse ? officialFatherId : trueFather.charId, houseLordId);
            return true;
        }

        public static bool HandleSecretAction(
            CampaignState state,
            CongiaWorldBlueprint world,
            int actorLordId,
            int secretId,
            string action,
            Random rng,
            out string reason)
        {
            reason = null;
            SecretRecord s = FindSecret(state, secretId);
            if (s == null)
            {
                reason = "Secret record not found.";
                return false;
            }

            LordState actorLord = state.GetLord(actorLordId);
            DynastyCharacter actor = state.dynasty.GetHouseHead(actorLordId);
            DynastyCharacter subj = state.dynasty.GetCharacter(s.subjectCharId);
            DynastyCharacter part = state.dynasty.GetCharacter(s.partnerCharId);

            switch (action)
            {
                case "Expose":
                    s.isDiscovered = true;
                    s.isExposed = true;
                    if (s.kind == SecretKind.BastardParentage && s.relatedChildCharId > 0)
                    {
                        DynastyCharacter bast = state.dynasty.GetCharacter(s.relatedChildCharId);
                        if (bast != null && !bast.isLegitimized) bast.isBastard = true;
                    }
                    if (subj != null && subj.spouseCharId > 0)
                    {
                        BondAndTraitEngine.AddBondTag(state, subj.charId, subj.spouseCharId, BondType.Betrayer);
                        BondAndTraitEngine.AdjustBond(state, subj.charId, subj.spouseCharId, dAffection: -55, dTrust: -65, dRespect: -35, dRivalry: 55);
                    }
                    if (subj != null && actor != null && subj.charId != actor.charId)
                        BondAndTraitEngine.AdjustBond(state, actor.charId, subj.charId, dTrust: -25, dRivalry: 30);

                    bool warTriggered = false;
                    if ((s.kind == SecretKind.MurderPlot || s.kind == SecretKind.DefectionPlot) &&
                        actorLord != null && subj != null && subj.kingdomId > 0 && subj.kingdomId != actorLord.kingdomId)
                    {
                        warTriggered = TryTriggerBetrayalWar(state, world, actorLord.kingdomId, subj.kingdomId,
                            $"{s.kind} Betrayal War", out _);
                    }

                    state.dynasty.AddDrama(state, "Intrigue", 3,
                        $"Secret Exposed ({s.kind})!",
                        s.summary + (warTriggered ? " Betrayal casus belli sparked WAR!" : ""),
                        s.subjectCharId, s.partnerCharId, actorLordId);
                    reason = $"Exposed {s.kind}!" + (warTriggered ? " War erupted over the betrayal!" : "");
                    return true;

                case "Hush":
                    if (actorLord != null && actorLord.gold < 90f)
                    {
                        reason = "Hushing this secret requires 90 uncia.";
                        return false;
                    }
                    if (actorLord != null) actorLord.gold -= 90f;
                    s.isHushed = true;
                    s.discoveryRisk = 0.001f;
                    reason = "Paid informants 90 uncia to hush the secret.";
                    return true;

                case "Blackmail":
                    if (s.isBlackmailed)
                    {
                        reason = "Already blackmailing this secret.";
                        return false;
                    }
                    s.isBlackmailed = true;
                    if (actorLord != null) actorLord.gold += 140f;
                    LordState victimLord = subj != null ? state.GetLord(subj.originHouseLordId) : null;
                    if (victimLord != null && victimLord.id != actorLordId)
                    {
                        victimLord.gold = Math.Max(0f, victimLord.gold - 140f);
                        if (actor != null)
                            BondAndTraitEngine.AdjustBond(state, actor.charId, subj.charId, dFear: 30, dTrust: -30, dRivalry: 28);
                    }
                    state.dynasty.AddDrama(state, "Intrigue", 2,
                        $"Blackmail over {s.kind}!",
                        $"{actor?.FullName ?? "An agent"} extorted 140 uncia using leverage over {subj?.FullName ?? "a noble"}.",
                        actor?.charId ?? -1, s.subjectCharId, actorLordId);
                    reason = "Blackmail succeeded (+140 uncia, +Fear, +Rivalry).";
                    return true;

                case "Legitimize":
                    if (s.kind != SecretKind.BastardParentage || s.relatedChildCharId <= 0)
                    {
                        reason = "Only illegitimate birth secrets can be legitimized.";
                        return false;
                    }
                    DynastyCharacter child = state.dynasty.GetCharacter(s.relatedChildCharId);
                    if (child == null)
                    {
                        reason = "Child record missing.";
                        return false;
                    }
                    if (!child.isBastard && child.isLegitimized)
                    {
                        reason = $"{child.firstName} is already legitimized.";
                        return false;
                    }
                    if (actorLord != null) actorLord.influence = Math.Max(0f, actorLord.influence - 10f);
                    child.isBastard = false;
                    child.isLegitimized = true;
                    if (s.partnerCharId > 0)
                    {
                        DynastyCharacter tf = state.dynasty.GetCharacter(s.partnerCharId);
                        if (tf != null)
                        {
                            child.fatherCharId = tf.charId;
                            if (!tf.childCharIds.Contains(child.charId))
                                tf.childCharIds.Add(child.charId);
                        }
                    }
                    s.isDiscovered = true;
                    s.isExposed = true;
                    state.dynasty.AddDrama(state, "Succession", 2,
                        $"{child.firstName} was legitimized!",
                        $"Now eligible for noble inheritance despite court murmurs (-10 Influence).",
                        child.charId, s.partnerCharId, actorLordId);
                    reason = $"{child.firstName} has been legitimized into the noble line!";
                    return true;

                case "Disown":
                    if (s.kind != SecretKind.BastardParentage || s.relatedChildCharId <= 0)
                    {
                        reason = "Only illegitimate birth secrets can be disowned.";
                        return false;
                    }
                    DynastyCharacter disowned = state.dynasty.GetCharacter(s.relatedChildCharId);
                    if (disowned == null)
                    {
                        reason = "Child record missing.";
                        return false;
                    }
                    disowned.isBastard = true;
                    disowned.isLegitimized = false;
                    disowned.isHeir = false;
                    s.isDiscovered = true;
                    s.isExposed = true;
                    if (subj != null && subj.spouseCharId > 0)
                    {
                        BondAndTraitEngine.AddBondTag(state, subj.charId, subj.spouseCharId, BondType.Betrayer);
                        BondAndTraitEngine.AdjustBond(state, subj.charId, subj.spouseCharId, dAffection: -50, dTrust: -60, dRespect: -35, dRivalry: 55);
                    }
                    if (part != null && actor != null && part.charId != actor.charId)
                    {
                        BondAndTraitEngine.AddBondTag(state, actor.charId, part.charId, BondType.Nemesis);
                        BondAndTraitEngine.AdjustBond(state, actor.charId, part.charId, dAffection: -40, dTrust: -50, dRivalry: 60);
                        LordState rivalLord = state.GetLord(part.originHouseLordId);
                        if (rivalLord != null && actorLord != null && rivalLord.id != actorLord.id)
                        {
                            actorLord.AdjustRelation(rivalLord.id, -35);
                            rivalLord.AdjustRelation(actorLord.id, -35);
                        }
                    }
                    state.dynasty.AddDrama(state, "Affair", 3,
                        $"{disowned.firstName} publicly disowned!",
                        $"Parentage scandal rocked the house and sparked a bitter feud.",
                        disowned.charId, s.partnerCharId, actorLordId);
                    reason = $"{disowned.firstName} disowned. House feud erupted over the betrayal.";
                    return true;

                default:
                    reason = "Unknown secret action.";
                    return false;
            }
        }

        public static bool StartPlot(
            CampaignState state,
            int plotterLordId,
            PlotKind kind,
            int targetCharId,
            int secondaryKingdomId,
            out IntriguePlot plot,
            out string reason)
        {
            plot = null;
            reason = null;
            if (state?.dynasty == null)
            {
                reason = "Dynasty state unavailable.";
                return false;
            }

            DynastyCharacter plotter = state.dynasty.GetHouseHead(plotterLordId);
            DynastyCharacter target = state.dynasty.GetCharacter(targetCharId);
            if (plotter == null || target == null || !target.isAlive)
            {
                reason = "Invalid plot target.";
                return false;
            }
            if (plotter.charId == target.charId && kind != PlotKind.RescuePrisoner)
            {
                reason = "Cannot plot against yourself.";
                return false;
            }

            int opposingHouseLordId = target.originHouseLordId;
            string summaryText = $"{kind} plot against {target.FullName}";
            if (kind == PlotKind.RescuePrisoner)
            {
                CaptivityRecord cap = CaptivitySystem.GetActiveCaptivityForChar(state, target.charId);
                if (cap == null)
                {
                    reason = $"{target.FullName} is not currently imprisoned.";
                    return false;
                }
                opposingHouseLordId = cap.captorHouseLordId;
                summaryText = $"Rescue plot to free {target.FullName}";
            }

            HouseCouncilBonuses plotterBonus = HouseCouncilAndManorEngine.ComputeCouncilBonuses(state, plotterLordId);
            HouseCouncilBonuses targetBonus = HouseCouncilAndManorEngine.ComputeCouncilBonuses(state, opposingHouseLordId);
            float initSecrecy = 82f + (plotter.HasTrait(CharacterTrait.Deceitful) ? 10f : 0f)
                + plotterBonus.plotInitialSecrecyBonus
                - (kind == PlotKind.RescuePrisoner ? 0f : (target.HasTrait(CharacterTrait.Paranoid) ? 15f : 0f))
                - targetBonus.intriguePts * 0.4f;

            plot = new IntriguePlot
            {
                plotId = state.AllocateId(),
                kind = kind,
                plotterCharId = plotter.charId,
                plotterHouseLordId = plotterLordId,
                targetCharId = target.charId,
                targetHouseLordId = opposingHouseLordId,
                secondaryKingdomId = secondaryKingdomId,
                progress = 15f,
                secrecy = Math.Max(20f, Math.Min(98f, initSecrecy)),
                isActive = true,
                startedDay = state.totalDays,
                summary = summaryText
            };

            state.dynasty.plots.Add(plot);
            reason = kind == PlotKind.RescuePrisoner
                ? $"Initiated rescue plot for {target.FullName}."
                : $"Initiated {kind} plot against {target.FullName}.";
            return true;
        }

        public const float MaxPlotSuccessChance = 0.90f;
        public const float MinPlotSuccessChance = 0.15f;

        /// <summary>
        /// Computes plot execution odds with diminishing returns when stacking House Council Cunning,
        /// Spy Network Boost, and Intrigue stat bonuses, hard-capped at 90%.
        /// </summary>
        public static float ComputePlotSuccessChance(CampaignState state, IntriguePlot p)
        {
            if (state?.dynasty == null || p == null) return MinPlotSuccessChance;
            DynastyCharacter plotter = state.dynasty.GetCharacter(p.plotterCharId);
            float rawStack = HouseCouncilAndManorEngine.ComputeCouncilBonuses(state, p.plotterHouseLordId).plotExecuteChanceBonus
                             + p.spySuccessBoost;
            if (p.kind == PlotKind.RescuePrisoner && plotter != null)
                rawStack += plotter.intrigue * 0.02f;

            float effectiveStack = rawStack <= 0.20f
                ? rawStack
                : 0.20f + (rawStack - 0.20f) * 0.50f;
            float baseOdds = (p.progress * 0.65f + p.secrecy * 0.35f) / 100f;
            return Math.Max(MinPlotSuccessChance, Math.Min(MaxPlotSuccessChance, baseOdds + effectiveStack));
        }

        public static bool ExecutePlot(
            CampaignState state,
            CongiaWorldBlueprint world,
            int actorLordId,
            int plotId,
            Random rng,
            out string reason,
            bool forceSuccess = false)
        {
            reason = null;
            IntriguePlot p = FindPlot(state, plotId);
            if (p == null || !p.isActive)
            {
                reason = "Active plot not found.";
                return false;
            }
            if (rng == null) rng = new Random(state.seed + state.totalDays + plotId);

            DynastyCharacter plotter = state.dynasty.GetCharacter(p.plotterCharId);
            DynastyCharacter target = state.dynasty.GetCharacter(p.targetCharId);
            LordState plotterLord = state.GetLord(p.plotterHouseLordId);
            LordState targetLord = target != null ? state.GetLord(target.originHouseLordId) : null;

            float chance = ComputePlotSuccessChance(state, p);
            bool success = forceSuccess || rng.NextDouble() <= chance;

            p.isActive = false;
            p.isCompleted = true;

            if (!success)
            {
                p.isExposed = true;
                if (p.kind == PlotKind.RescuePrisoner)
                {
                    CaptivityRecord rec = CaptivitySystem.GetActiveCaptivityForChar(state, p.targetCharId);
                    if (rec != null)
                    {
                        rec.failedEscapeAttempts++;
                        rec.custodyMode = PrisonerCustodyMode.Dungeon;
                    }
                    LordState captorLord = state.GetLord(p.targetHouseLordId);
                    if (plotterLord != null && captorLord != null && plotterLord.id != captorLord.id)
                    {
                        captorLord.AdjustRelation(plotterLord.id, -20);
                        plotterLord.AdjustRelation(captorLord.id, -20);
                    }
                    state.dynasty.AddDrama(state, "Intrigue", 2,
                        $"Rescue Plot Foiled: {target?.FullName}",
                        "The captor's guards intercepted the rescue agents and tightened security.",
                        p.plotterCharId, p.targetCharId, actorLordId);
                    reason = $"Rescue plot failed and was exposed! {target?.firstName} remains in the Dungeon.";
                    return false;
                }

                if (plotter != null && target != null)
                {
                    BondAndTraitEngine.AddBondTag(state, plotter.charId, target.charId, BondType.Betrayer);
                    BondAndTraitEngine.AdjustBond(state, plotter.charId, target.charId, dTrust: -60, dRespect: -35, dRivalry: 60);
                }
                bool war = false;
                if (plotterLord != null && targetLord != null && plotterLord.kingdomId != targetLord.kingdomId)
                {
                    war = TryTriggerBetrayalWar(state, world, targetLord.kingdomId, plotterLord.kingdomId,
                        $"War of {plotter?.firstName}'s Betrayal", out _);
                }
                state.dynasty.AddDrama(state, "Intrigue", 3,
                    $"Plot Failed & Exposed: {p.summary}!",
                    war ? "The target kingdom declared war in retaliation!" : "Your name is branded a betrayer.",
                    p.plotterCharId, p.targetCharId, actorLordId);
                reason = $"Plot failed and was exposed!" + (war ? " Betrayal triggered WAR!" : "");
                return false;
            }

            switch (p.kind)
            {
                case PlotKind.Assassination:
                    if (target != null)
                        LifecycleAndSuccessionEngine.KillCharacter(state, target, "murdered in a shadow plot", rng);
                    reason = $"Assassination succeeded: {target?.FullName} is dead.";
                    break;

                case PlotKind.Defection:
                    if (targetLord != null && plotterLord != null && !targetLord.isRuler && targetLord.kingdomId != plotterLord.kingdomId)
                    {
                        targetLord.AdjustRelation(state.GetKingdom(targetLord.kingdomId)?.rulerLordId ?? -1, -55);
                        targetLord.kingdomId = plotterLord.kingdomId;
                        if (target != null) target.kingdomId = plotterLord.kingdomId;
                        reason = $"{targetLord.name} defected to your realm!";
                    }
                    else if (targetLord != null)
                    {
                        targetLord.AdjustRelation(state.GetKingdom(targetLord.kingdomId)?.rulerLordId ?? -1, -45);
                        reason = $"Incited rebellion sentiment in {targetLord.houseName} (-45 ruler opinion).";
                    }
                    break;

                case PlotKind.Sabotage:
                    if (targetLord != null) targetLord.gold = Math.Max(0f, targetLord.gold - 180f);
                    if (state.fiefs != null)
                    {
                        for (int i = 0; i < state.fiefs.Count; i++)
                        {
                            FiefState f = state.fiefs[i];
                            if (f != null && f.ownerLordId == p.targetHouseLordId)
                            {
                                f.loyalty = Math.Max(10f, f.loyalty - 12f);
                                f.prosperity = Math.Max(10f, f.prosperity - 6f);
                                break;
                            }
                        }
                    }
                    reason = "Sabotage struck target coffers (-180u) and fief loyalty (-12).";
                    break;

                case PlotKind.Slander:
                    if (targetLord != null) targetLord.renown = Math.Max(0f, targetLord.renown - 12f);
                    if (plotter != null && target != null)
                        BondAndTraitEngine.AdjustBond(state, plotter.charId, target.charId, dRespect: -22, dRivalry: 18);
                    reason = $"Slander campaign ruined {target?.FullName}'s prestige (-12 Renown).";
                    break;

                case PlotKind.Blackmail:
                    if (plotterLord != null) plotterLord.gold += 160f;
                    if (targetLord != null) targetLord.gold = Math.Max(0f, targetLord.gold - 160f);
                    if (plotter != null && target != null)
                        BondAndTraitEngine.AdjustBond(state, plotter.charId, target.charId, dFear: 28, dTrust: -22);
                    reason = $"Blackmail plot extorted 160 uncia from {target?.FullName}.";
                    break;

                case PlotKind.BreakAlliance:
                    int kA = target != null ? target.kingdomId : -1;
                    int kB = p.secondaryKingdomId;
                    if (kA > 0 && kB > 0 && kA != kB)
                        DiplomacyTradeSystem.SetRelation(state, kA, kB, DiplomaticStance.Rival);
                    reason = "Shattered diplomatic alliance between rival realms.";
                    break;

                case PlotKind.RescuePrisoner:
                    CaptivitySystem.FreeCaptiveByRescue(state, p.targetCharId, out reason);
                    break;
            }

            state.dynasty.AddDrama(state, "Intrigue", 2,
                $"Plot Executed ({p.kind}): {target?.FullName}",
                reason, p.plotterCharId, p.targetCharId, actorLordId);
            return true;
        }

        public static bool AbortPlot(CampaignState state, int plotId, out string reason)
        {
            IntriguePlot p = FindPlot(state, plotId);
            if (p == null || !p.isActive)
            {
                reason = "Active plot not found.";
                return false;
            }
            p.isActive = false;
            reason = $"Aborted {p.kind} plot.";
            return true;
        }

        public static bool ExposePlot(CampaignState state, CongiaWorldBlueprint world, int actorLordId, int plotId, out string reason)
        {
            IntriguePlot p = FindPlot(state, plotId);
            if (p == null || !p.isActive)
            {
                reason = "Active plot not found.";
                return false;
            }
            p.isActive = false;
            p.isExposed = true;

            DynastyCharacter plotter = state.dynasty.GetCharacter(p.plotterCharId);
            DynastyCharacter target = state.dynasty.GetCharacter(p.targetCharId);
            LordState plotterLord = state.GetLord(p.plotterHouseLordId);
            LordState actorLord = state.GetLord(actorLordId);

            if (plotter != null && target != null)
            {
                BondAndTraitEngine.AddBondTag(state, plotter.charId, target.charId, BondType.Betrayer);
                BondAndTraitEngine.AdjustBond(state, plotter.charId, target.charId, dTrust: -55, dRespect: -30, dRivalry: 55);
            }

            bool warTriggered = false;
            if (actorLord != null && plotterLord != null && actorLord.kingdomId != plotterLord.kingdomId &&
                (p.kind == PlotKind.Assassination || p.kind == PlotKind.Defection || p.kind == PlotKind.Sabotage))
            {
                warTriggered = TryTriggerBetrayalWar(state, world, actorLord.kingdomId, plotterLord.kingdomId,
                    $"Betrayal War ({plotter?.houseName ?? "Plotters"})", out _);
            }

            state.dynasty.AddDrama(state, "Intrigue", 3,
                $"Exposed {p.kind} Plot by {plotter?.FullName}!",
                warTriggered ? "Betrayal casus belli ignited open WAR!" : "Plotters branded as betrayers.",
                p.plotterCharId, p.targetCharId, actorLordId);

            reason = $"Exposed {p.kind} plot!" + (warTriggered ? " Open war declared over betrayal!" : "");
            return true;
        }

        public static void DailyTick(CampaignState state, CongiaWorldBlueprint world, Random rng)
        {
            if (state?.dynasty == null) return;
            if (rng == null) rng = new Random(state.seed + state.totalDays * 13);

            // Secret discovery risk tick
            if (state.dynasty.secrets != null)
            {
                for (int i = 0; i < state.dynasty.secrets.Count; i++)
                {
                    SecretRecord s = state.dynasty.secrets[i];
                    if (s == null || s.isDiscovered || s.isHushed) continue;
                    float leakMult = s.ownerHouseLordId > 0
                        ? HouseCouncilAndManorEngine.ComputeCouncilBonuses(state, s.ownerHouseLordId).spyDefenseLeakMult
                        : 1f;
                    if (rng.NextDouble() < s.discoveryRisk * 0.15 * leakMult)
                    {
                        s.isDiscovered = true;
                        DynastyCharacter subj = state.dynasty.GetCharacter(s.subjectCharId);
                        if (s.kind == SecretKind.Affair && subj != null && subj.spouseCharId > 0)
                        {
                            BondAndTraitEngine.AddBondTag(state, subj.charId, subj.spouseCharId, BondType.Betrayer);
                            BondAndTraitEngine.AdjustBond(state, subj.charId, subj.spouseCharId, dAffection: -45, dTrust: -55, dRivalry: 45);
                        }
                        state.dynasty.AddDrama(state, "Affair", 3,
                            $"Secret Discovered: {s.kind}!", s.summary, s.subjectCharId, s.partnerCharId, s.ownerHouseLordId);
                    }
                }
            }

            // Active plot progress & secrecy decay
            if (state.dynasty.plots != null)
            {
                for (int i = 0; i < state.dynasty.plots.Count; i++)
                {
                    IntriguePlot p = state.dynasty.plots[i];
                    if (p == null || !p.isActive) continue;
                    DynastyCharacter plotter = state.dynasty.GetCharacter(p.plotterCharId);
                    DynastyCharacter target = state.dynasty.GetCharacter(p.targetCharId);
                    float progMult = HouseCouncilAndManorEngine.ComputeCouncilBonuses(state, p.plotterHouseLordId).plotProgressSpeedMult;
                    float targetIntrigue = p.targetHouseLordId > 0
                        ? HouseCouncilAndManorEngine.ComputeCouncilBonuses(state, p.targetHouseLordId).intriguePts
                        : 0f;
                    float progGain = (1.4f + (plotter != null && plotter.HasTrait(CharacterTrait.Ambitious) ? 0.5f : 0f)) * progMult;
                    if (p.kind == PlotKind.RescuePrisoner && plotter != null)
                        progGain += plotter.intrigue * 0.25f;
                    float secLoss = 0.25f + (target != null && target.HasTrait(CharacterTrait.Paranoid) ? 0.45f : 0f) + targetIntrigue * 0.03f;
                    p.progress = Math.Min(100f, p.progress + progGain);
                    p.secrecy = Math.Max(0f, p.secrecy - secLoss);

                    if (p.secrecy <= 1f)
                    {
                        ExposePlot(state, world, p.targetHouseLordId > 0 ? p.targetHouseLordId : state.playerLordId, p.plotId, out _);
                    }
                }
            }
        }

        public static bool TryTriggerBetrayalWar(
            CampaignState state,
            CongiaWorldBlueprint world,
            int attackerKingdomId,
            int defenderKingdomId,
            string warName,
            out WarState war)
        {
            war = null;
            if (state == null || attackerKingdomId <= 0 || defenderKingdomId <= 0 || attackerKingdomId == defenderKingdomId)
                return false;
            if (DiplomacyTradeSystem.AreAtWar(state, attackerKingdomId, defenderKingdomId))
                return false;
            if (DiplomacyTradeSystem.HasActiveTruce(state, attackerKingdomId, defenderKingdomId))
                return false;

            return DiplomacyTradeSystem.DeclareWar(state, world, attackerKingdomId, defenderKingdomId, warName, out war, out _);
        }

        private static SecretRecord FindSecret(CampaignState state, int secretId)
        {
            if (state?.dynasty?.secrets == null) return null;
            for (int i = 0; i < state.dynasty.secrets.Count; i++)
                if (state.dynasty.secrets[i] != null && state.dynasty.secrets[i].secretId == secretId)
                    return state.dynasty.secrets[i];
            return null;
        }

        private static IntriguePlot FindPlot(CampaignState state, int plotId)
        {
            if (state?.dynasty?.plots == null) return null;
            for (int i = 0; i < state.dynasty.plots.Count; i++)
                if (state.dynasty.plots[i] != null && state.dynasty.plots[i].plotId == plotId)
                    return state.dynasty.plots[i];
            return null;
        }
    }
}
