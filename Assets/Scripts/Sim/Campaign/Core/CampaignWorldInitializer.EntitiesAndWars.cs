using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public static partial class CampaignWorldInitializer
    {
        private static LordState CreatePlayerLord(
            int id,
            string lordName,
            string houseName,
            string bannerHex,
            int kingdomId,
            CongiaKingdomDef kingdomDef,
            CongiaFiefDef startFief)
        {
            PoliticalSystemType polSys = kingdomDef != null ? kingdomDef.GetPoliticalSystem() : PoliticalSystemType.FeudalMonarchy;
            string culture = kingdomDef != null ? kingdomDef.cultureName : string.Empty;

            return new LordState
            {
                id = id,
                name = lordName,
                houseName = houseName,
                bannerColorHex = bannerHex,
                kingdomId = kingdomId,
                isPlayer = true,
                isRuler = false,
                rank = NobleRank.Baron,
                personality = LordPersonality.Ambitious,
                gold = PlayerStartingGold,
                influence = PlayerStartingInfluence,
                renown = PlayerStartingRenown,
                imperialMerit = PlayerStartingMerit,
                factionId = -1,
                army = BuildCultureWarhost(kingdomId, polSys, culture, startFief, 4, $"{houseName} Guard")
            };
        }

        private static CampaignArmyState BuildCultureWarhost(
            int kingdomId,
            PoliticalSystemType polSys,
            string cultureName,
            CongiaFiefDef seatFief,
            int squadCount,
            string commanderName)
        {
            string cLower = (cultureName ?? string.Empty).ToLowerInvariant();
            bool isNomadic = polSys == PoliticalSystemType.NomadicClanMeritocracy || cLower.Contains("hetall") || cLower.Contains("nomad");
            bool isNaval = cLower.Contains("angshire") || cLower.Contains("kent");
            bool isMerchant = polSys == PoliticalSystemType.MerchantRepublic;
            bool isImperial = polSys == PoliticalSystemType.ImperialBureaucracy;

            SquadLoadout commander;
            if (isNomadic)
            {
                commander = MakeLoadout(commanderName, UnitType.Commander, WeaponType.Lance, ArmorType.Medium, SecondaryType.LightSteed);
            }
            else if (isMerchant)
            {
                commander = MakeLoadout(commanderName, UnitType.Commander, WeaponType.ArmingSword, ArmorType.Medium, SecondaryType.FootGuard);
            }
            else if (isImperial)
            {
                commander = MakeLoadout(commanderName, UnitType.Commander, WeaponType.ArmingSword, ArmorType.Heavy, SecondaryType.Warhorse);
            }
            else
            {
                commander = MakeLoadout(commanderName, UnitType.Commander, WeaponType.ArmingSword, ArmorType.Medium, SecondaryType.Warhorse);
            }

            var template = new List<SquadLoadout>();
            if (isNomadic)
            {
                template.Add(MakeLoadout("Steppe Horsebows", UnitType.Cavalry, WeaponType.HorseBow, ArmorType.Light, SecondaryType.LightSteed));
                template.Add(MakeLoadout("Clan Lancers", UnitType.Cavalry, WeaponType.Lance, ArmorType.Medium, SecondaryType.Warhorse));
                template.Add(MakeLoadout("Outrider Sabers", UnitType.Cavalry, WeaponType.CavalrySaber, ArmorType.Light, SecondaryType.LightSteed));
                template.Add(MakeLoadout("Steppe Spearmen", UnitType.Infantry, WeaponType.Polearm, ArmorType.Light, SecondaryType.None));
                template.Add(MakeLoadout("Khan's Horsebows", UnitType.Cavalry, WeaponType.HorseBow, ArmorType.Medium, SecondaryType.Warhorse));
                template.Add(MakeLoadout("Heavy Keshik", UnitType.Cavalry, WeaponType.Lance, ArmorType.Heavy, SecondaryType.BardedDestrier));
                template.Add(MakeLoadout("Skirmish Archers", UnitType.Archers, WeaponType.Shortbow, ArmorType.Light, SecondaryType.Buckler));
            }
            else if (isMerchant)
            {
                template.Add(MakeLoadout("Civic Men-at-Arms", UnitType.Infantry, WeaponType.ArmingSword, ArmorType.Medium, SecondaryType.HeaterShield));
                template.Add(MakeLoadout("Guild Halberdiers", UnitType.Infantry, WeaponType.Polearm, ArmorType.Medium, SecondaryType.None));
                template.Add(MakeLoadout("Pavise Arbalests", UnitType.Archers, WeaponType.Crossbow, ArmorType.Light, SecondaryType.Pavise));
                template.Add(MakeLoadout("Mercenary Outriders", UnitType.Cavalry, WeaponType.CavalrySaber, ArmorType.Light, SecondaryType.LightSteed));
                template.Add(MakeLoadout("Charter Shieldwall", UnitType.Infantry, WeaponType.ArmingSword, ArmorType.Heavy, SecondaryType.TowerShield));
                template.Add(MakeLoadout("Republic Crossbows", UnitType.Archers, WeaponType.Crossbow, ArmorType.Medium, SecondaryType.Pavise));
                template.Add(MakeLoadout("Patrician Lancers", UnitType.Cavalry, WeaponType.Lance, ArmorType.Medium, SecondaryType.Warhorse));
            }
            else if (isNaval)
            {
                template.Add(MakeLoadout("Shore Guard", UnitType.Infantry, WeaponType.ArmingSword, ArmorType.Medium, SecondaryType.HeaterShield));
                template.Add(MakeLoadout("Boarding Axes", UnitType.Infantry, WeaponType.Greataxe, ArmorType.Medium, SecondaryType.None));
                template.Add(MakeLoadout("Coastal Longbows", UnitType.Archers, WeaponType.Longbow, ArmorType.Light, SecondaryType.None));
                template.Add(MakeLoadout("Coastal Sabers", UnitType.Cavalry, WeaponType.CavalrySaber, ArmorType.Light, SecondaryType.LightSteed));
                template.Add(MakeLoadout("Harbor Halberds", UnitType.Infantry, WeaponType.Polearm, ArmorType.Medium, SecondaryType.None));
                template.Add(MakeLoadout("Marine Skirmishers", UnitType.Archers, WeaponType.Shortbow, ArmorType.Light, SecondaryType.Buckler));
                template.Add(MakeLoadout("Ward Lancers", UnitType.Cavalry, WeaponType.Lance, ArmorType.Medium, SecondaryType.Warhorse));
            }
            else if (isImperial)
            {
                template.Add(MakeLoadout("Imperial Shieldwall", UnitType.Infantry, WeaponType.ArmingSword, ArmorType.Medium, SecondaryType.HeaterShield));
                template.Add(MakeLoadout("Imperial Halberds", UnitType.Infantry, WeaponType.Polearm, ArmorType.Medium, SecondaryType.None));
                template.Add(MakeLoadout("Legion Crossbows", UnitType.Archers, WeaponType.Crossbow, ArmorType.Light, SecondaryType.Pavise));
                template.Add(MakeLoadout("Cataphract Lancers", UnitType.Cavalry, WeaponType.Lance, ArmorType.Medium, SecondaryType.Warhorse));
                template.Add(MakeLoadout("Praetorian Guard", UnitType.Infantry, WeaponType.ArmingSword, ArmorType.Heavy, SecondaryType.TowerShield));
                template.Add(MakeLoadout("Imperial Longbows", UnitType.Archers, WeaponType.Longbow, ArmorType.Light, SecondaryType.None));
                template.Add(MakeLoadout("Barded Knights", UnitType.Cavalry, WeaponType.Lance, ArmorType.Heavy, SecondaryType.BardedDestrier));
            }
            else // Feudal Monarchy (Hazelshore / Westen)
            {
                template.Add(MakeLoadout("House Men-at-Arms", UnitType.Infantry, WeaponType.ArmingSword, ArmorType.Medium, SecondaryType.HeaterShield));
                template.Add(MakeLoadout("Levy Halberdiers", UnitType.Infantry, WeaponType.Polearm, ArmorType.Medium, SecondaryType.None));
                template.Add(MakeLoadout("Yeoman Longbows", UnitType.Archers, WeaponType.Longbow, ArmorType.Light, SecondaryType.None));
                template.Add(MakeLoadout("Knightly Lancers", UnitType.Cavalry, WeaponType.Lance, ArmorType.Medium, SecondaryType.Warhorse));
                template.Add(MakeLoadout("Iron Footmen", UnitType.Infantry, WeaponType.ArmingSword, ArmorType.Heavy, SecondaryType.TowerShield));
                template.Add(MakeLoadout("Royal Arbalests", UnitType.Archers, WeaponType.Crossbow, ArmorType.Light, SecondaryType.Pavise));
                template.Add(MakeLoadout("Outrider Sabers", UnitType.Cavalry, WeaponType.CavalrySaber, ArmorType.Light, SecondaryType.LightSteed));
            }

            int count = Math.Max(1, Math.Min(squadCount, EquipmentDatabase.MaxCombatSquads));
            var squads = new List<CampaignSquadEntry>(count);
            for (int i = 0; i < count; i++)
            {
                SquadLoadout src = template[i % template.Count].Clone();
                EquipmentDatabase.SanitizeLoadout(src);
                var entry = new CampaignSquadEntry
                {
                    loadout = src,
                    hpRatio = 1f,
                    originFiefId = seatFief != null ? seatFief.id : -1,
                    originKingdomId = kingdomId
                };
                NationSpecialtyDatabase.ApplySpecialtyToSquadEntry(entry, kingdomId);
                squads.Add(entry);
            }

            var army = new CampaignArmyState
            {
                currentFiefId = seatFief != null ? seatFief.id : -1,
                worldX = seatFief != null ? seatFief.worldX : 0f,
                worldY = seatFief != null ? seatFief.worldY : 0f,
                targetFiefId = -1,
                isMoving = false,
                isInSiege = false,
                morale = 88,
                commander = commander,
                commanderHpRatio = 1f,
                squads = squads
            };
            LogisticsSystem.SeedStartingSupplies(army);
            return army;
        }

        private static SquadLoadout MakeLoadout(string name, UnitType unitType, WeaponType weapon, ArmorType armor, SecondaryType secondary)
        {
            var l = new SquadLoadout
            {
                squadName = name,
                unitType = unitType,
                weapon = weapon,
                armor = armor,
                secondary = secondary
            };
            EquipmentDatabase.SanitizeLoadout(l);
            return l;
        }

        private static void PickCultureNameAndHouse(
            string cultureName,
            int kingdomId,
            int houseIndex,
            bool isRuler,
            Random rng,
            HashSet<string> usedNames,
            out string firstName,
            out string houseName)
        {
            string cLower = (cultureName ?? string.Empty).ToLowerInvariant();
            string[] firstPool;
            string[] housePool;

            if (cLower.Contains("hetall") || cLower.Contains("nomad"))
            {
                firstPool = HetallianFirstNames;
                housePool = HetallianHouses;
            }
            else if (cLower.Contains("angshire") || cLower.Contains("naval"))
            {
                firstPool = AngshireFirstNames;
                housePool = AngshireHouses;
            }
            else if (cLower.Contains("west"))
            {
                firstPool = WestenFirstNames;
                housePool = WestenHouses;
            }
            else
            {
                firstPool = EnlandicFirstNames;
                housePool = EnlandicHouses;
            }

            int nameOffset = (kingdomId * 7 + houseIndex) % firstPool.Length;
            int houseOffset = isRuler ? ((kingdomId - 1) % 2) : (1 + (kingdomId * 5 + houseIndex) % (housePool.Length - 1));

            firstName = firstPool[nameOffset];
            houseName = housePool[houseOffset];

            // Guarantee uniqueness within kingdom
            int attempts = 0;
            while (usedNames.Contains(houseName) && attempts < housePool.Length)
            {
                houseOffset = (houseOffset + 1) % housePool.Length;
                houseName = housePool[houseOffset];
                attempts++;
            }
            if (usedNames.Contains(houseName))
                houseName = houseName + " Minor";
            usedNames.Add(houseName);

            attempts = 0;
            while (usedNames.Contains(firstName) && attempts < firstPool.Length)
            {
                firstName = firstPool[(nameOffset + attempts + 1) % firstPool.Length];
                attempts++;
            }
            usedNames.Add(firstName);
        }

        private static LordPersonality PickPersonality(PoliticalSystemType system, bool isRuler, Random rng)
        {
            int roll = rng.Next(100);
            switch (system)
            {
                case PoliticalSystemType.MerchantRepublic:
                    if (roll < 42) return LordPersonality.Mercantile;
                    if (roll < 64) return LordPersonality.Cautious;
                    if (roll < 82) return LordPersonality.Ambitious;
                    return roll < 92 ? LordPersonality.Honorable : LordPersonality.Warlike;

                case PoliticalSystemType.NomadicClanMeritocracy:
                    if (roll < 45) return LordPersonality.Warlike;
                    if (roll < 75) return LordPersonality.Ambitious;
                    if (roll < 90) return LordPersonality.Honorable;
                    return LordPersonality.Cautious;

                case PoliticalSystemType.ImperialBureaucracy:
                    if (roll < 35) return LordPersonality.Cautious;
                    if (roll < 62) return LordPersonality.Honorable;
                    if (roll < 82) return LordPersonality.Ambitious;
                    return roll < 92 ? LordPersonality.Mercantile : LordPersonality.Warlike;

                default: // FeudalMonarchy
                    if (isRuler && roll < 40) return LordPersonality.Honorable;
                    if (roll < 28) return LordPersonality.Honorable;
                    if (roll < 54) return LordPersonality.Ambitious;
                    if (roll < 74) return LordPersonality.Warlike;
                    return roll < 88 ? LordPersonality.Cautious : LordPersonality.Mercantile;
            }
        }

        private static void SeedLordRelationsAndFactions(CampaignState state, Random rng)
        {
            for (int kIdx = 0; kIdx < state.kingdoms.Count; kIdx++)
            {
                KingdomState kingdom = state.kingdoms[kIdx];
                List<LordState> kLords = state.GetLordsInKingdom(kingdom.id);
                if (kLords.Count == 0) continue;

                // Seed bilateral relations within the kingdom
                for (int i = 0; i < kLords.Count; i++)
                {
                    LordState a = kLords[i];
                    for (int j = i + 1; j < kLords.Count; j++)
                    {
                        LordState b = kLords[j];
                        int baseScore;
                        if (a.isRuler || b.isRuler)
                            baseScore = rng.Next(10, 36);
                        else if (a.isPlayer || b.isPlayer)
                            baseScore = rng.Next(-4, 18);
                        else
                            baseScore = rng.Next(-18, 28);

                        a.SetRelation(b.id, baseScore);
                        b.SetRelation(a.id, baseScore);
                    }
                }

                // Seed 1-2 thematic political factions per kingdom among AI vassals
                var aiVassals = new List<LordState>();
                for (int i = 0; i < kLords.Count; i++)
                {
                    if (!kLords[i].isRuler && !kLords[i].isPlayer)
                        aiVassals.Add(kLords[i]);
                }

                if (aiVassals.Count < 2) continue;

                FactionType primaryType;
                string primaryName;
                if (kingdom.suzerainKingdomId > 0)
                {
                    primaryType = FactionType.IndependenceLeague;
                    primaryName = $"{kingdom.name} Sovereignty League";
                }
                else if (kingdom.politicalSystem == PoliticalSystemType.MerchantRepublic)
                {
                    primaryType = FactionType.MerchantGuild;
                    primaryName = $"{kingdom.name} Grand Exchange Guild";
                }
                else if (kingdom.politicalSystem == PoliticalSystemType.NomadicClanMeritocracy)
                {
                    primaryType = FactionType.WarParty;
                    primaryName = "Steppe Hawk Host";
                }
                else if (kingdom.politicalSystem == PoliticalSystemType.ImperialBureaucracy)
                {
                    primaryType = FactionType.ReformistLeague;
                    primaryName = "Imperial Reform Circle";
                }
                else
                {
                    primaryType = FactionType.WarParty;
                    primaryName = $"{kingdom.name} Martial Barons";
                }

                int f1Id = state.AllocateId();
                var f1 = new PoliticalFaction
                {
                    factionId = f1Id,
                    kingdomId = kingdom.id,
                    factionType = primaryType,
                    name = primaryName,
                    leaderLordId = aiVassals[0].id
                };

                int f1Members = Math.Min(4, Math.Max(2, aiVassals.Count / 3));
                for (int i = 0; i < f1Members && i < aiVassals.Count; i++)
                {
                    f1.memberLordIds.Add(aiVassals[i].id);
                    aiVassals[i].factionId = f1Id;
                }
                kingdom.factions.Add(f1);

                // Add a second opposing faction in larger realms
                if (aiVassals.Count >= 6)
                {
                    FactionType secondaryType = primaryType == FactionType.MerchantGuild
                        ? FactionType.ReformistLeague
                        : FactionType.MerchantGuild;
                    string secondaryName = secondaryType == FactionType.MerchantGuild
                        ? $"{kingdom.name} Free Burghers"
                        : $"{kingdom.name} Constitutional Compact";

                    int f2Id = state.AllocateId();
                    var f2 = new PoliticalFaction
                    {
                        factionId = f2Id,
                        kingdomId = kingdom.id,
                        factionType = secondaryType,
                        name = secondaryName,
                        leaderLordId = aiVassals[f1Members].id
                    };

                    int f2Limit = Math.Min(aiVassals.Count, f1Members + Math.Min(3, (aiVassals.Count - f1Members) / 2 + 1));
                    for (int i = f1Members; i < f2Limit; i++)
                    {
                        f2.memberLordIds.Add(aiVassals[i].id);
                        aiVassals[i].factionId = f2Id;
                    }
                    kingdom.factions.Add(f2);
                }
            }
        }

        private static void ActivateInitialWars(CongiaWorldBlueprint world, CampaignState state)
        {
            if (world.activeWars == null || world.activeWars.Count == 0)
                return;

            for (int i = 0; i < world.activeWars.Count; i++)
            {
                CongiaActiveWarDef wDef = world.activeWars[i];
                if (wDef == null) continue;
                if (wDef.attackerKingdomIds == null || wDef.attackerKingdomIds.Length == 0) continue;
                if (wDef.defenderKingdomIds == null || wDef.defenderKingdomIds.Length == 0) continue;

                var war = new WarState
                {
                    warId = state.AllocateId(),
                    name = string.IsNullOrEmpty(wDef.name) ? "Congian Border War" : wDef.name,
                    startYear = wDef.startYear > 0 ? wDef.startYear : state.year,
                    warscore = 0f,
                    isActive = true
                };

                for (int a = 0; a < wDef.attackerKingdomIds.Length; a++)
                {
                    int aid = wDef.attackerKingdomIds[a];
                    if (state.GetKingdom(aid) != null && !war.attackerKingdomIds.Contains(aid))
                        war.attackerKingdomIds.Add(aid);
                }

                for (int d = 0; d < wDef.defenderKingdomIds.Length; d++)
                {
                    int did = wDef.defenderKingdomIds[d];
                    if (state.GetKingdom(did) != null && !war.defenderKingdomIds.Contains(did))
                        war.defenderKingdomIds.Add(did);
                }

                if (war.attackerKingdomIds.Count == 0 || war.defenderKingdomIds.Count == 0)
                    continue;

                state.wars.Add(war);

                // Enforce War stance & mutual embargoes on all opposing belligerents
                for (int a = 0; a < war.attackerKingdomIds.Count; a++)
                {
                    KingdomState ka = state.GetKingdom(war.attackerKingdomIds[a]);
                    for (int d = 0; d < war.defenderKingdomIds.Count; d++)
                    {
                        KingdomState kd = state.GetKingdom(war.defenderKingdomIds[d]);
                        if (ka == null || kd == null) continue;

                        ka.SetRelation(kd.id, DiplomaticStance.War, -85);
                        kd.SetRelation(ka.id, DiplomaticStance.War, -85);
                        ka.SetTariff(kd.id, 1.0f, true);
                        kd.SetTariff(ka.id, 1.0f, true);

                        KingdomTradeDeal deal = state.GetTradeDeal(ka.id, kd.id);
                        if (deal != null)
                        {
                            deal.isEmbargo = true;
                            deal.isTradePact = false;
                            deal.isRecruitmentPact = false;
                            deal.recruitmentRoyaltyRate = 0f;
                            deal.tariffRate = 1.0f;
                        }
                        else
                        {
                            state.tradeDeals.Add(new KingdomTradeDeal
                            {
                                kingdomA = Math.Min(ka.id, kd.id),
                                kingdomB = Math.Max(ka.id, kd.id),
                                isTradePact = false,
                                isEmbargo = true,
                                tariffRate = 1.0f,
                                expiresOnDay = -1
                            });
                        }
                    }
                }
            }
        }

        private static float ClampFloat(float v, float min, float max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }
    }
}
