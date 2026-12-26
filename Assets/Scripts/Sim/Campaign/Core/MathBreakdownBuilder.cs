using System;
using System.Collections.Generic;
using UnityEngine;

namespace WarGame.Campaign
{
    /// <summary>
    /// Pure-Sim builders for Shift-expandable math-breakdown tooltips across Treasury,
    /// Courtship, Intrigue, Army/Regiment Strength, Siege Progress, Market Prices (Economic Fog),
    /// and high-stakes action delta previews.
    /// </summary>
    public static class MathBreakdownBuilder
    {
        public static TooltipBreakdown BuildTreasuryIncome(CampaignState state, CongiaWorldBlueprint world, LordState player)
        {
            var tb = new TooltipBreakdown
            {
                title = "Treasury & Net Income",
                summary = "Monthly recurring income vs. upkeep and debt service."
            };
            if (state == null || world == null || player == null)
            {
                tb.finalValueText = "0 u";
                return tb;
            }

            float taxes = 0f;
            float tradeAndCharters = 0f;
            float crownTithe = 0f;
            float garrisonUpkeep = 0f;
            List<FiefState> owned = state.GetFiefsOwnedByLord(player.id);
            for (int i = 0; i < owned.Count; i++)
            {
                FiefEconomyBreakdown econ = FiefGovernanceSystem.ComputeFiefMonthlyEconomy(state, world, owned[i]);
                taxes += econ.taxIncome;
                tradeAndCharters += econ.tradeIncome + econ.charterIncome;
                crownTithe += econ.crownTithe;
                garrisonUpkeep += econ.garrisonUpkeep;
            }

            float armyUpkeep = FiefGovernanceSystem.ComputeArmyMonthlyUpkeep(state, world, player);

            float loanPayments = 0f;
            if (state.economy?.loans != null)
            {
                for (int i = 0; i < state.economy.loans.Count; i++)
                {
                    LoanState l = state.economy.loans[i];
                    if (l != null && l.status == LoanStatus.Active && l.borrowerLordId == player.id)
                        loanPayments += l.monthlyPayment;
                }
            }

            float custodyUpkeep = 0f;
            List<CaptivityRecord> held = CaptivitySystem.GetPrisonersHeldByHouse(state, player.id);
            for (int i = 0; i < held.Count; i++)
            {
                if (held[i] != null && held[i].custodyMode == PrisonerCustodyMode.HonorableCustody)
                    custodyUpkeep += CaptivitySystem.HonorableCustodyDailyUpkeep * Calendar.DaysPerMonth;
            }

            float uniNetMonthly = 0f;
            if (state.dynasty?.universities != null)
            {
                for (int i = 0; i < state.dynasty.universities.Count; i++)
                {
                    UniversityState u = state.dynasty.universities[i];
                    if (u == null) continue;
                    int stake = UniversityPatronageEngine.GetStakePercent(u, player.id);
                    if (stake > 0)
                        uniNetMonthly += u.lastMonthDividends * (stake / 100f);
                }
            }

            tb.rows.Add(BreakdownRow.Delta($"Fief Taxes ({owned.Count} fief{(owned.Count == 1 ? "" : "s")})", taxes, " u/mo"));
            if (tradeAndCharters > 0.01f)
                tb.rows.Add(BreakdownRow.Delta("Trade & Charters", tradeAndCharters, " u/mo"));
            if (uniNetMonthly > 0.01f)
                tb.rows.Add(BreakdownRow.Delta("University Tuition / Dividends", uniNetMonthly, " u/mo"));
            if (crownTithe > 0.01f)
                tb.rows.Add(BreakdownRow.Delta("Crown Vassal Tithe", -crownTithe, " u/mo"));
            if (garrisonUpkeep > 0.01f)
                tb.rows.Add(BreakdownRow.Delta("Garrison Upkeep", -garrisonUpkeep, " u/mo"));
            if (armyUpkeep > 0.01f)
                tb.rows.Add(BreakdownRow.Delta("Warhost Upkeep", -armyUpkeep, " u/mo"));
            if (loanPayments > 0.01f)
                tb.rows.Add(BreakdownRow.Delta("Loan Payments (Interest + Principal)", -loanPayments, " u/mo"));
            if (custodyUpkeep > 0.01f)
                tb.rows.Add(BreakdownRow.Delta("Honorable Custody Upkeep", -custodyUpkeep, " u/mo"));

            // One-off campaign ledger context (excluded from recurring monthly sum)
            if (CampaignStatsTracker.TryGet(state, out CampaignStatsData stats))
            {
                if (stats.ransomIncome > 0.01f)
                    tb.rows.Add(BreakdownRow.Muted("Ransoms Collected (YTD)", $"+{stats.ransomIncome:0} u"));
                if (stats.universityGrants > 0.01f)
                    tb.rows.Add(BreakdownRow.Muted("Research Grants Spent (YTD)", $"-{stats.universityGrants:0} u"));
            }

            float monthlyNet = tb.SumIncludedRows();
            float dailyNet = monthlyNet / Calendar.DaysPerMonth;
            tb.finalNumericValue = monthlyNet;
            tb.finalValueText = $"{player.gold:N0} u ({monthlyNet:+0.#;-0.#;0}/mo)";
            tb.badgeText = $"{dailyNet:+0.0;-0.0;0.0} u/d";
            tb.badgeTone = monthlyNet >= 0f ? BreakdownTone.Positive : BreakdownTone.Negative;
            return tb;
        }

        public static TooltipBreakdown BuildCourtshipApproval(CampaignState state, CongiaWorldBlueprint world, int courtshipId, bool forHouseApproval)
        {
            var tb = new TooltipBreakdown
            {
                title = forHouseApproval ? "House Approval" : "Personal Affection",
                summary = forHouseApproval
                    ? "Family backing for the match. House Approval below 35 unlocks Elopement at 100 Affection."
                    : "Romantic standing with the prospect. Reaches 100 to unlock marriage or elopement."
            };

            ActiveCourtshipRecord c = CourtshipEngine.GetCourtshipById(state, courtshipId);
            if (state?.dynasty == null || c == null)
            {
                tb.finalValueText = "0/100";
                return tb;
            }

            DynastyCharacter suitor = state.dynasty.GetCharacter(c.suitorCharId);
            DynastyCharacter prospect = state.dynasty.GetCharacter(c.prospectCharId);
            LordState sl = state.GetLord(c.suitorHouseLordId);
            LordState pl = state.GetLord(c.prospectHouseLordId);

            if (!forHouseApproval)
            {
                CharacterBond bond = state.dynasty.FindBond(c.suitorCharId, c.prospectCharId);
                float baseAff = 22f + Math.Max(0f, (bond?.affection ?? 0) * 0.4f);
                float compat = BondAndTraitEngine.ComputeTraitCompatibility(suitor, prospect) * 0.45f;
                tb.rows.Add(BreakdownRow.Delta("Base Courtship & Bond", baseAff, ""));
                tb.rows.Add(BreakdownRow.Delta("Trait Compatibility", compat, ""));
                float rawStart = Math.Max(8f, Math.Min(65f, baseAff + compat));
                float drift = c.personalAffection - rawStart;
                if (Math.Abs(drift) > 0.05f)
                    tb.rows.Add(BreakdownRow.Delta("Gifts, Tournaments & Time", drift, ""));

                tb.finalNumericValue = c.personalAffection;
                tb.finalValueText = $"{c.personalAffection:0.0}/100";
                return tb;
            }

            float baseHouse = 28f;
            float relationDelta = 0f;
            float rankDelta = 0f;
            float warDelta = 0f;
            if (sl != null && pl != null && sl.id != pl.id)
            {
                relationDelta = pl.GetRelation(sl.id) * 0.35f;
                int rankGap = (int)pl.rank - (int)sl.rank;
                if (rankGap > 0) rankDelta = -rankGap * 10f;
                if (sl.kingdomId != pl.kingdomId && DiplomacyTradeSystem.AreAtWar(state, sl.kingdomId, pl.kingdomId))
                    warDelta = -35f;
            }

            float renownBonus = sl != null ? Math.Min(12f, sl.renown * 0.05f) : 0f;
            float uniHouseBonus = sl != null ? UniversityPatronageEngine.GetHouseBonuses(state, sl.id).courtshipHouseApprovalBonus : 0f;
            float councilCunning = sl != null ? HouseCouncilAndManorEngine.ComputeCouncilBonuses(state, sl.id).marriageAcceptanceBonus * 10f : 0f;

            tb.rows.Add(BreakdownRow.Delta("Base House Standing", baseHouse, ""));
            if (Math.Abs(relationDelta) > 0.05f) tb.rows.Add(BreakdownRow.Delta("House Relation", relationDelta, ""));
            if (renownBonus > 0.05f) tb.rows.Add(BreakdownRow.Delta("Renown Prestige (Ref)", renownBonus, "", includeInSum: false));
            if (councilCunning > 0.05f) tb.rows.Add(BreakdownRow.Delta("Council Diplomacy (Ref)", councilCunning, "", includeInSum: false));
            if (uniHouseBonus > 0.05f) tb.rows.Add(BreakdownRow.Delta("University Law Bonus (Ref)", uniHouseBonus, "", includeInSum: false));
            if (Math.Abs(rankDelta) > 0.05f) tb.rows.Add(BreakdownRow.Delta("Noble Rank Gap", rankDelta, ""));
            if (Math.Abs(warDelta) > 0.05f) tb.rows.Add(BreakdownRow.Delta("Realm at War", warDelta, ""));

            int activeRivals = 0;
            if (c.rivals != null)
            {
                for (int i = 0; i < c.rivals.Count; i++)
                    if (c.rivals[i] != null && !c.rivals[i].withdrawn) activeRivals++;
            }
            if (activeRivals > 0)
                tb.rows.Add(BreakdownRow.Warning($"Active Rival Suitors ({activeRivals})", "Competing"));

            float accounted = baseHouse + relationDelta + rankDelta + warDelta;
            float progressDelta = c.houseApproval - accounted;
            if (Math.Abs(progressDelta) > 0.05f)
                tb.rows.Add(BreakdownRow.Delta("Gifts, Tourneys & Court Events", progressDelta, ""));

            tb.finalNumericValue = c.houseApproval;
            tb.finalValueText = $"{c.houseApproval:0.0}/100";
            return tb;
        }

        public static TooltipBreakdown BuildIntrigueOdds(CampaignState state, IntriguePlot plot)
        {
            var tb = new TooltipBreakdown
            {
                title = plot != null ? $"Plot Odds: {plot.kind}" : "Intrigue Odds",
                summary = "Execution success chance (diminishing returns above +20% stack, hard-capped at 90%)."
            };
            if (state?.dynasty == null || plot == null)
            {
                tb.finalValueText = "15%";
                return tb;
            }

            DynastyCharacter plotter = state.dynasty.GetCharacter(plot.plotterCharId);
            float baseOdds = (plot.progress * 0.65f + plot.secrecy * 0.35f) / 100f;
            float councilBonus = HouseCouncilAndManorEngine.ComputeCouncilBonuses(state, plot.plotterHouseLordId).plotExecuteChanceBonus;
            float spyBoost = plot.spySuccessBoost;
            float statBonus = (plot.kind == PlotKind.RescuePrisoner && plotter != null) ? plotter.intrigue * 0.02f : 0f;

            float rawStack = councilBonus + spyBoost + statBonus;
            float effectiveStack = rawStack <= 0.20f ? rawStack : 0.20f + (rawStack - 0.20f) * 0.50f;
            float drPenalty = effectiveStack - rawStack;
            float uncapped = baseOdds + effectiveStack;
            float finalChance = IntrigueAndSecretsEngine.ComputePlotSuccessChance(state, plot);

            tb.rows.Add(BreakdownRow.Delta("Progress & Secrecy Base", baseOdds * 100f, "%"));
            if (councilBonus > 0.0005f) tb.rows.Add(BreakdownRow.Delta("Council Cunning", councilBonus * 100f, "%"));
            if (spyBoost > 0.0005f) tb.rows.Add(BreakdownRow.Delta("Spy Network Boost", spyBoost * 100f, "%"));
            if (statBonus > 0.0005f) tb.rows.Add(BreakdownRow.Delta("Plotter Intrigue", statBonus * 100f, "%"));
            if (drPenalty < -0.0005f) tb.rows.Add(BreakdownRow.Delta("Diminishing Returns (>20%)", drPenalty * 100f, "%"));

            if (uncapped > IntrigueAndSecretsEngine.MaxPlotSuccessChance + 0.0001f)
            {
                tb.isCapHit = true;
                tb.rows.Add(BreakdownRow.Cap("Intrigue Hard Cap Hit", $"{IntrigueAndSecretsEngine.MaxPlotSuccessChance * 100f:0}% MAX", IntrigueAndSecretsEngine.MaxPlotSuccessChance * 100f));
                tb.badgeText = "CAPPED 90%";
                tb.badgeTone = BreakdownTone.Cap;
            }
            else if (uncapped < IntrigueAndSecretsEngine.MinPlotSuccessChance - 0.0001f)
            {
                tb.isCapHit = true;
                tb.rows.Add(BreakdownRow.Cap("Minimum Odds Floor", $"{IntrigueAndSecretsEngine.MinPlotSuccessChance * 100f:0}% MIN", IntrigueAndSecretsEngine.MinPlotSuccessChance * 100f));
                tb.badgeText = "FLOOR 15%";
                tb.badgeTone = BreakdownTone.Warning;
            }

            tb.finalNumericValue = finalChance * 100f;
            tb.finalValueText = $"{finalChance * 100f:0.#}%";
            return tb;
        }

        public static TooltipBreakdown BuildArmyStrength(CampaignState state, CongiaWorldBlueprint world, LordState lord)
        {
            var tb = new TooltipBreakdown
            {
                title = "Warhost Combat Strength",
                summary = "Aggregate combat power and commander attack modifier (capped at +45% additive bonus)."
            };
            if (state == null || lord?.army == null)
            {
                tb.finalValueText = "0";
                return tb;
            }

            int squads = lord.army.GetActiveSquadCount();
            int soldiers = LogisticsSystem.GetSoldierCount(lord.army);
            float basePower = lord.army.GetCombatPower();
            float martialMult = CharacterSystem.GetMartialPowerMultiplier(lord);
            float valorBonus = CharacterSystem.GetValorCommanderBonusPct(lord);
            UniversityBonusSummary uni = UniversityPatronageEngine.GetHouseBonuses(state, lord.id);
            float uniAtk = uni.weaponDamageBonusPct + uni.martialPowerBonusPct;

            float rawSum = (martialMult - 1f) + valorBonus + uniAtk;
            float capped = Mathf.Clamp(rawSum, -0.35f, CampaignBattleBridge.MaxEffectiveCombatBonusPct);

            tb.rows.Add(BreakdownRow.Neutral("Active Squads / Men", $"{squads} sq / {soldiers} men", basePower));
            tb.rows.Add(BreakdownRow.Delta("Commander Martial", (martialMult - 1f) * 100f, "%"));
            if (valorBonus > 0.0005f) tb.rows.Add(BreakdownRow.Delta("Commander Valor", valorBonus * 100f, "%"));
            if (uniAtk > 0.0005f) tb.rows.Add(BreakdownRow.Delta("University Breakthroughs", uniAtk * 100f, "%"));

            if (rawSum > CampaignBattleBridge.MaxEffectiveCombatBonusPct + 0.0001f)
            {
                tb.isCapHit = true;
                tb.rows.Add(BreakdownRow.Cap("Additive Bonus Cap Hit", $"+{CampaignBattleBridge.MaxEffectiveCombatBonusPct * 100f:0}% MAX", CampaignBattleBridge.MaxEffectiveCombatBonusPct * 100f));
                tb.badgeText = "CAP +45%";
                tb.badgeTone = BreakdownTone.Cap;
            }

            tb.finalNumericValue = basePower;
            tb.finalValueText = $"{basePower:0} PWR ({capped * 100f:+0.#;-0.#;0}% Atk)";
            return tb;
        }

        public static TooltipBreakdown BuildRegimentStrength(CampaignState state, CongiaWorldBlueprint world, LordState lord, CampaignSquadEntry entry)
        {
            var tb = new TooltipBreakdown
            {
                title = entry?.loadout != null ? entry.loadout.squadName : "Regiment Strength",
                summary = "Additive attack modifier from specialty, veterancy, traits, commander, and breakthroughs (max +45%)."
            };
            if (state == null || lord == null || entry == null || entry.loadout == null)
            {
                tb.finalValueText = "0%";
                return tb;
            }

            RegimentRecord reg = RegimentEngine.EnsureRegiment(state, world, lord, entry);
            RegimentModifiers rm = RegimentEngine.ComputeModifiers(reg);
            UniversityBonusSummary uni = UniversityPatronageEngine.GetHouseBonuses(state, lord.id);
            float originAtk = 0f;
            if (entry.originKingdomId > 0)
            {
                SquadOriginBonuses spec = NationSpecialtyDatabase.GetSpecialtyForUnit(entry.originKingdomId, entry.loadout.unitType);
                originAtk = spec.weaponDamageBonusPct + spec.rangedDamageBonusPct * 0.5f;
            }
            float martialDelta = CharacterSystem.GetMartialPowerMultiplier(lord) - 1f;
            float valorBonus = CharacterSystem.GetValorCommanderBonusPct(lord);
            float uniAtk = uni.weaponDamageBonusPct;

            var origin = new SquadOriginBonuses { weaponDamageBonusPct = originAtk + uniAtk };
            CampaignBattleBridge.ComputeCappedCombatModifiers(
                origin, rm, 1f + martialDelta, valorBonus, 0f,
                isSiege: lord.army != null && lord.army.isInSiege,
                isRiver: false, isHighland: false,
                out float cappedAtk, out float cappedArm, out _);

            float rawAtk = originAtk + rm.attackBonusPct + (lord.army != null && lord.army.isInSiege ? rm.siegeAttackBonusPct : 0f) + martialDelta + valorBonus + uniAtk;

            if (Math.Abs(originAtk) > 0.0005f) tb.rows.Add(BreakdownRow.Delta("Nation Specialty", originAtk * 100f, "%"));
            if (Math.Abs(rm.attackBonusPct) > 0.0005f) tb.rows.Add(BreakdownRow.Delta($"Rank & Traits ({reg?.rank})", rm.attackBonusPct * 100f, "%"));
            if (lord.army != null && lord.army.isInSiege && rm.siegeAttackBonusPct > 0.0005f)
                tb.rows.Add(BreakdownRow.Delta("Siege Trait Bonus", rm.siegeAttackBonusPct * 100f, "%"));
            if (Math.Abs(martialDelta) > 0.0005f) tb.rows.Add(BreakdownRow.Delta("Commander Martial", martialDelta * 100f, "%"));
            if (valorBonus > 0.0005f) tb.rows.Add(BreakdownRow.Delta("Commander Valor", valorBonus * 100f, "%"));
            if (uniAtk > 0.0005f) tb.rows.Add(BreakdownRow.Delta("University Breakthroughs", uniAtk * 100f, "%"));

            if (rawAtk > CampaignBattleBridge.MaxEffectiveCombatBonusPct + 0.0001f)
            {
                tb.isCapHit = true;
                tb.rows.Add(BreakdownRow.Cap("Additive Attack Cap Hit", $"+{CampaignBattleBridge.MaxEffectiveCombatBonusPct * 100f:0}% MAX", CampaignBattleBridge.MaxEffectiveCombatBonusPct * 100f));
                tb.badgeText = "CAP +45%";
                tb.badgeTone = BreakdownTone.Cap;
            }
            tb.rows.Add(BreakdownRow.Muted("Armor Bonus (capped)", $"{cappedArm * 100f:+0.#;-0.#;0}%"));

            tb.finalNumericValue = cappedAtk * 100f;
            tb.finalValueText = $"{cappedAtk * 100f:+0.#;-0.#;0}% Atk";
            return tb;
        }

        public static TooltipBreakdown BuildSiegeProgress(CampaignState state, CongiaWorldBlueprint world, int fiefId)
        {
            var tb = new TooltipBreakdown
            {
                title = "Siege Progress",
                summary = "Daily encirclement gain vs. fortifications and garrison defense."
            };
            FiefState fief = state != null ? state.GetFief(fiefId) : null;
            if (fief?.siege == null || !fief.siege.active)
            {
                tb.finalValueText = "No active siege";
                return tb;
            }

            LordState besieger = state.GetLord(fief.siege.besiegingArmyLordId);
            int fortLv = fief.GetBuildingLevel(BuildingType.Fortifications);
            float tierRes = fief.tier == FiefTier.Capital ? 0.35f : (fief.tier == FiefTier.City ? 0.20f : 0f);
            float fortRes = 1f + fortLv * 0.40f + tierRes;
            float sabotageMult = CampaignIntelEngine.GetSiegeSabotageMultiplier(state, fiefId);
            float uniMult = besieger != null ? UniversityPatronageEngine.GetHouseBonuses(state, besieger.id).siegeProgressMult : 1f;

            tb.rows.Add(BreakdownRow.Neutral("Progress / Walls", $"{fief.siege.siegeProgress:0}% / {fief.siege.wallIntegrity:0}%"));
            tb.rows.Add(BreakdownRow.Muted($"Fort Resistance (Lv {fortLv})", $"÷{fortRes:0.00}"));
            if (Math.Abs(sabotageMult - 1f) > 0.005f)
                tb.rows.Add(BreakdownRow.Delta("Spy Gate Bribe", (sabotageMult - 1f) * 100f, "%", includeInSum: false));
            if (Math.Abs(uniMult - 1f) > 0.005f)
                tb.rows.Add(BreakdownRow.Delta("University Siege Tech", (uniMult - 1f) * 100f, "%", includeInSum: false));

            tb.finalNumericValue = fief.siege.siegeProgress;
            tb.finalValueText = $"{fief.siege.siegeProgress:0}% ({fief.siege.daysBesieged}d)";
            return tb;
        }

        public static TooltipBreakdown BuildMarketPrice(CampaignState state, CongiaWorldBlueprint world, int viewerKingdomId, int marketId, int goodId)
        {
            var tb = new TooltipBreakdown
            {
                title = "Market Price",
                summary = "Perceived market quote adjusted by local supply/demand and economic fog."
            };
            if (state?.economy == null || world == null)
            {
                tb.finalValueText = "N/A";
                return tb;
            }

            CongiaGoodDef gDef = world.GetGood(goodId);
            if (gDef != null) tb.title = gDef.name;

            int ageDays = viewerKingdomId > 0 ? CampaignIntelEngine.GetMarketAgeDays(state, viewerKingdomId, marketId) : 0;
            bool isFogged = ageDays != 0;
            PerceivedMarketSnapshot pms = isFogged
                ? CampaignIntelEngine.GetPerceivedMarket(state, world, viewerKingdomId, marketId)
                : null;

            float baseVal = gDef != null ? gDef.baseValue : 1f;
            float price = baseVal;
            float stock = 0f;
            float target = 1f;

            if (isFogged)
            {
                PerceivedGoodPrice pg = pms?.GetGood(goodId);
                if (pg == null)
                {
                    tb.finalValueText = "Unknown";
                    tb.badgeText = "Unscouted";
                    tb.badgeTone = BreakdownTone.Warning;
                    tb.rows.Add(BreakdownRow.Warning("Economic Fog", "No price report yet"));
                    return tb;
                }
                baseVal = pg.baseValue;
                price = pg.price;
                stock = pg.stock;
                target = pg.targetStock;
                tb.badgeText = $"Stale: {ageDays}d";
                tb.badgeTone = BreakdownTone.Warning;
            }
            else
            {
                MarketState ms = state.economy.GetMarket(marketId);
                MarketGoodState gs = ms?.GetGood(goodId);
                if (gs == null)
                {
                    tb.finalValueText = "N/A";
                    return tb;
                }
                baseVal = gs.baseValue;
                price = gs.price;
                stock = gs.stock;
                target = gs.targetStock;
                tb.badgeText = "Live";
                tb.badgeTone = BreakdownTone.Positive;
            }

            float supplyDemandDelta = price - baseVal;
            tb.rows.Add(BreakdownRow.Delta("Base Value", baseVal, " u"));
            tb.rows.Add(BreakdownRow.Delta($"Supply/Demand ({stock:0.#}/{target:0.#})", supplyDemandDelta, " u"));
            if (isFogged)
                tb.rows.Add(BreakdownRow.Warning($"Report Age (Economic Fog)", $"Stale: {ageDays}d"));

            tb.finalNumericValue = price;
            tb.finalValueText = $"{price:0.00} u";
            return tb;
        }

        public static TooltipBreakdown BuildBribeGatesPreview(CampaignState state, int actorKingdomId, int targetKingdomId)
        {
            SpyNetworkState net = SpyNetworkEngine.GetNetwork(state, actorKingdomId, targetKingdomId);
            float str = net != null ? net.strength : 0f;
            float cost = SpyNetworkEngine.BribeGatesCost;
            float risk = net != null ? SpyNetworkEngine.GetCounterIntelDiscoveryChance(state, net) * 100f : 0f;
            var tb = new TooltipBreakdown
            {
                title = "Bribe Siege Gates",
                summary = "Sabotages an enemy siege defense for 10 days.",
                finalValueText = $"-{cost:0} Spy Str"
            };
            tb.rows.Add(BreakdownRow.Delta("Spy Strength Cost", -cost, " Str"));
            tb.rows.Add(BreakdownRow.Muted("Remaining After Op", $"{Math.Max(0f, str - cost):0} Str"));
            tb.rows.Add(BreakdownRow.Warning("Counter-Intel Risk", $"{risk:0.0}%/d"));
            return tb;
        }

        public static TooltipBreakdown BuildRansomPreview(CampaignState state, int captiveCharId, bool playerPays)
        {
            DynastyCharacter ch = state?.dynasty?.GetCharacter(captiveCharId);
            float cost = ch != null ? CaptivitySystem.ComputeRansomPrice(state, ch) : 0f;
            float delta = playerPays ? -cost : cost;
            var tb = new TooltipBreakdown
            {
                title = playerPays ? "Pay Ransom" : "Collect Ransom",
                summary = "Exact uncia transfer for releasing this noble captive.",
                finalValueText = $"{delta:+0;-0;0} u",
                finalNumericValue = delta
            };
            tb.rows.Add(BreakdownRow.Delta("Net Treasury Delta", delta, " u"));
            tb.rows.Add(BreakdownRow.Muted("Rank-Based Valuation", $"{cost:0} u"));
            return tb;
        }

        public static TooltipBreakdown BuildLoanPreview(CampaignState state, int kingdomId, int lordId, float amount, int termMonths)
        {
            int term = Mathf.Clamp(termMonths, 3, 36);
            KingdomFiscalState kf = state?.economy?.GetKingdomFiscal(kingdomId);
            float rating = kf != null ? kf.creditRating : 70f;
            float apr = Mathf.Clamp(0.24f - rating * 0.0018f, 0.06f, 0.22f);
            if (lordId > 0)
            {
                float aprCut = UniversityPatronageEngine.GetHouseBonuses(state, lordId).bankingAprReduction;
                apr = Mathf.Max(0.03f, apr - aprCut);
            }
            float interest = amount * apr * (term / 12f);
            float totalDue = amount + interest;
            float monthly = totalDue / term;

            var tb = new TooltipBreakdown
            {
                title = "Issue Loan Preview",
                summary = $"{term}-month loan at {apr * 100f:0.0}% APR.",
                finalValueText = $"+{amount:0} u now (-{interest:0} u int.)",
                finalNumericValue = -interest
            };
            tb.rows.Add(BreakdownRow.Delta("Principal Disbursed", amount, " u"));
            tb.rows.Add(BreakdownRow.Delta("Total Interest Cost", -interest, " u"));
            tb.rows.Add(BreakdownRow.Muted("Monthly Payment", $"{monthly:0.#} u/mo"));
            return tb;
        }

        public static TooltipBreakdown BuildFundGrantPreview(ResearchProposal proposal)
        {
            var tb = new TooltipBreakdown
            {
                title = proposal != null ? $"Fund: {proposal.title}" : "Fund Research Grant",
                summary = proposal != null ? proposal.effectSummary : "Sponsor a university research project."
            };
            if (proposal == null) return tb;

            tb.finalNumericValue = -proposal.fundingCost;
            tb.finalValueText = $"-{proposal.fundingCost:0} u";
            tb.rows.Add(BreakdownRow.Delta("Grant Cost", -proposal.fundingCost, " u"));
            tb.rows.Add(BreakdownRow.Muted("Duration", $"{proposal.durationDays} days"));
            tb.rows.Add(BreakdownRow.Warning("Risk Tier", proposal.riskLevel.ToString()));
            if (proposal.isBreakthrough)
                tb.rows.Add(BreakdownRow.Cap("Breakthrough Grant", "Permanent Bonus"));
            return tb;
        }

        public static TooltipBreakdown BuildTradeSalePreview(
            CampaignState state,
            CongiaWorldBlueprint world,
            int lordId,
            int fiefId,
            int goodId,
            float qty,
            float avgPurchasePrice)
        {
            var tb = new TooltipBreakdown
            {
                title = "Trade Sale Preview",
                summary = "Projected net revenue and profit after local sales tax and tariffs."
            };
            CongiaFiefDef fDef = world != null ? world.GetFief(fiefId) : null;
            MarketState market = (state?.economy != null && fDef != null) ? state.economy.GetMarket(fDef.marketId) : null;
            MarketGoodState gs = market?.GetGood(goodId);
            if (market == null || gs == null)
            {
                tb.finalValueText = "N/A";
                return tb;
            }

            PlayerTradingSystem.CanTradeAtFief(state, lordId, fiefId, out float tariff, out _);
            KingdomFiscalState kf = state.economy.GetKingdomFiscal(market.ownerKingdomId);
            float salesTax = kf != null ? Mathf.Clamp(kf.salesTaxRate, 0f, 0.35f) : 0.05f;

            float gross = gs.price * qty;
            float netMult = Mathf.Max(0.2f, 1f - salesTax - tariff);
            float netRev = gross * netMult;
            float fees = netRev - gross;
            float costBasis = avgPurchasePrice * qty;
            float profit = netRev - costBasis;

            tb.rows.Add(BreakdownRow.Delta($"Gross Sale ({qty:0.#}x @ {gs.price:0.00})", gross, " u"));
            tb.rows.Add(BreakdownRow.Delta($"Sales Tax & Tariff ({(salesTax + tariff) * 100f:0.#}%)", fees, " u"));
            tb.rows.Add(BreakdownRow.Muted("Purchase Cost Basis", $"-{costBasis:0.#} u"));
            tb.rows.Add(BreakdownRow.Delta("Net Profit Delta", profit, " u", includeInSum: false));

            tb.finalNumericValue = profit;
            tb.finalValueText = $"{netRev:0.#} u (Profit {profit:+0.#;-0.#;0})";
            tb.badgeText = profit >= 0f ? "PROFIT" : "LOSS";
            tb.badgeTone = profit >= 0f ? BreakdownTone.Positive : BreakdownTone.Negative;
            return tb;
        }
    }
}
