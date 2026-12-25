using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Core headless simulation for Battlefield Capture, Ransoms, Custody Modes, Regency & Hostages.
    /// Stores all persistent records on DynastyState (never modifies CampaignState.cs).
    /// </summary>
    public static partial class CaptivitySystem
    {
        public const int BasePrisonerCapacity = 5;
        public const float HonorableCustodyDailyUpkeep = 4f;
        public const float DungeonDailyHealthDrain = 2.0f;
        public const float HonorableDailyHealthRecovery = 2.0f;
        public const int EscapeCooldownDays = 14;
        public const float RulerWarscoreValue = 25f;
        public const float HeirWarscoreValue = 10f;
        public const float MaxCaptiveWarscorePerSide = 35f;
        public const float TruceBreakHostageExecChance = 0.75f;
        public const float TruceBreakRenownPenalty = 25f;
        public const float TruceBreakInfluencePenalty = 20f;

        /// <summary>
        /// Decoupled prisoner capacity helper: 5 + fief fortification level (+ Manor dungeonLevel * 2 if present).
        /// </summary>
        public static int GetPrisonerCapacity(CampaignState state, int houseLordId, int holdingFiefId = -1)
        {
            int fiefId = holdingFiefId > 0 ? holdingFiefId : GetHouseHoldingFiefId(state, houseLordId);
            int fortLv = 0;
            if (state != null && fiefId > 0)
            {
                FiefState f = state.GetFief(fiefId);
                if (f != null) fortLv = f.GetBuildingLevel(BuildingType.Fortifications);
            }
            int manorBonus = 0;
            if (state?.dynasty != null && houseLordId > 0 && HouseCouncilAndManorEngine.IsManorActive(state, houseLordId))
            {
                HouseManorState manor = state.dynasty.GetManor(houseLordId);
                if (manor != null && manor.dungeonLevel > 0)
                    manorBonus = manor.dungeonLevel * 2;
            }
            return BasePrisonerCapacity + Math.Max(0, fortLv) + manorBonus;
        }

        public static int GetHouseHoldingFiefId(CampaignState state, int houseLordId)
        {
            if (state == null || houseLordId <= 0) return -1;
            HouseManorState manor = state.dynasty?.GetManor(houseLordId);
            if (manor != null && manor.seatFiefId > 0)
            {
                FiefState sf = state.GetFief(manor.seatFiefId);
                if (sf != null && !sf.IsOccupied && sf.ownerLordId == houseLordId)
                    return sf.fiefId;
            }

            List<FiefState> owned = state.GetFiefsOwnedByLord(houseLordId);
            int bestId = -1;
            int bestScore = -1;
            for (int i = 0; i < owned.Count; i++)
            {
                FiefState f = owned[i];
                if (f == null) continue;
                int score = (f.IsOccupied ? 0 : 1000) + (int)f.tier * 50 + f.GetBuildingLevel(BuildingType.Fortifications) * 10;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestId = f.fiefId;
                }
            }
            if (bestId > 0) return bestId;

            LordState lord = state.GetLord(houseLordId);
            if (lord != null)
            {
                KingdomState k = state.GetKingdom(lord.kingdomId);
                if (k != null && k.capitalFiefId > 0) return k.capitalFiefId;
            }
            return -1;
        }

        public static bool IsCharacterImprisoned(CampaignState state, int charId)
        {
            return GetActiveCaptivityForChar(state, charId) != null;
        }

        public static CaptivityRecord GetActiveCaptivityForChar(CampaignState state, int charId)
        {
            if (state?.dynasty == null || charId <= 0) return null;
            return state.dynasty.GetActiveCaptive(charId);
        }

        public static bool IsLordImprisoned(CampaignState state, int lordId)
        {
            if (state?.dynasty == null || lordId <= 0) return false;
            DynastyCharacter head = state.dynasty.GetHouseHead(lordId);
            return head != null && IsCharacterImprisoned(state, head.charId);
        }

        public static bool IsPlayerImprisoned(CampaignState state)
        {
            if (state == null || state.playerLordId <= 0) return false;
            return IsLordImprisoned(state, state.playerLordId);
        }

        public static string GetImprisonmentBlockReason(CampaignState state)
        {
            if (state?.dynasty == null) return "Imprisoned under Regency.";
            DynastyCharacter pHead = state.dynasty.GetHouseHead(state.playerLordId);
            CaptivityRecord rec = pHead != null ? GetActiveCaptivityForChar(state, pHead.charId) : null;
            if (rec == null) return "Imprisoned under Regency.";
            LordState captor = state.GetLord(rec.captorHouseLordId);
            string captorName = captor != null ? captor.FullTitle(state.GetKingdom(captor.kingdomId)?.politicalSystem ?? PoliticalSystemType.FeudalMonarchy) : "a rival lord";
            return $"You are imprisoned by {captorName} (Regency Active). You cannot march or lead armies personally.";
        }

        public static int GetPrisonerCountHeldByHouse(CampaignState state, int captorLordId)
        {
            if (state?.dynasty?.captives == null || captorLordId <= 0) return 0;
            int count = 0;
            for (int i = 0; i < state.dynasty.captives.Count; i++)
            {
                CaptivityRecord c = state.dynasty.captives[i];
                if (c != null && c.isActive && c.captorHouseLordId == captorLordId)
                    count++;
            }
            return count;
        }

        public static List<CaptivityRecord> GetPrisonersHeldByHouse(CampaignState state, int captorLordId)
        {
            var list = new List<CaptivityRecord>();
            if (state?.dynasty?.captives == null || captorLordId <= 0) return list;
            for (int i = 0; i < state.dynasty.captives.Count; i++)
            {
                CaptivityRecord c = state.dynasty.captives[i];
                if (c != null && c.isActive && c.captorHouseLordId == captorLordId)
                    list.Add(c);
            }
            return list;
        }

        public static List<CaptivityRecord> GetImprisonedHouseMembers(CampaignState state, int houseLordId)
        {
            var list = new List<CaptivityRecord>();
            if (state?.dynasty?.captives == null || houseLordId <= 0) return list;
            for (int i = 0; i < state.dynasty.captives.Count; i++)
            {
                CaptivityRecord c = state.dynasty.captives[i];
                if (c != null && c.isActive && c.captiveOriginHouseLordId == houseLordId)
                    list.Add(c);
            }
            return list;
        }

        public static bool CaptureNoble(
            CampaignState state,
            int captiveCharId,
            int captorHouseLordId,
            string locationName,
            PrisonerCustodyMode initialCustody,
            bool isHostageWard,
            int trucePartnerKingdomId,
            int truceExpiresOnDay,
            out CaptivityRecord record,
            out string reason)
        {
            record = null;
            reason = null;
            if (state?.dynasty == null) { reason = "Dynasty state unavailable."; return false; }

            DynastyCharacter victim = state.dynasty.GetCharacter(captiveCharId);
            if (victim == null || !victim.isAlive) { reason = "Target noble is not alive."; return false; }

            CaptivityRecord existing = GetActiveCaptivityForChar(state, captiveCharId);
            if (existing != null)
            {
                record = existing;
                reason = $"{victim.FullName} is already in captivity.";
                return false;
            }

            if (victim.originHouseLordId == captorHouseLordId && captorHouseLordId > 0)
            {
                reason = "Cannot imprison a member of your own house.";
                return false;
            }

            LordState captorLord = state.GetLord(captorHouseLordId);
            int holdingFiefId = GetHouseHoldingFiefId(state, captorHouseLordId);
            int cap = GetPrisonerCapacity(state, captorHouseLordId, holdingFiefId);
            int held = GetPrisonerCountHeldByHouse(state, captorHouseLordId);
            if (!isHostageWard && held >= cap)
            {
                reason = $"Dungeon capacity full ({held}/{cap}).";
                return false;
            }

            bool wasLord = victim.lordId > 0;
            bool wasCompanion = victim.isWarCompanion;
            int captorKingdomId = captorLord != null ? captorLord.kingdomId : -1;

            record = new CaptivityRecord
            {
                recordId = state.AllocateId(),
                captiveCharId = victim.charId,
                captiveOriginHouseLordId = victim.originHouseLordId > 0 ? victim.originHouseLordId : victim.lordId,
                captiveKingdomId = victim.kingdomId,
                captorHouseLordId = captorHouseLordId,
                captorKingdomId = captorKingdomId,
                holdingFiefId = holdingFiefId,
                custodyMode = isHostageWard ? PrisonerCustodyMode.HonorableCustody : initialCustody,
                health = victim.isWounded ? 68f : 100f,
                capturedDay = state.totalDays,
                capturedLocationName = string.IsNullOrEmpty(locationName) ? "the field" : locationName,
                isHostageWard = isHostageWard,
                trucePartnerKingdomId = trucePartnerKingdomId,
                truceExpiresOnDay = truceExpiresOnDay,
                wasLordCommander = wasLord,
                wasWarCompanion = wasCompanion,
                isActive = true
            };

            state.dynasty.captives.Add(record);
            state.dynasty.InvalidateCaches();

            // Strip all active roles (war companion, council, faculty, tournaments, army command)
            DynastySystem.ClearCharacterActiveRoles(state, victim.charId, stripArmyCommand: wasLord, lordIdOverride: victim.lordId);

            string captorName = captorLord != null ? captorLord.name : "Enemy forces";
            string kindWord = isHostageWard ? "sent as a truce hostage ward to" : "captured by";
            string headline = $"{victim.FullName} was {kindWord} {captorName}" +
                              (string.IsNullOrEmpty(locationName) ? "!" : $" at {locationName}!");
            state.dynasty.AddDrama(state, isHostageWard ? "Diplomacy" : "War", wasLord || victim.isHeir ? 3 : 2,
                headline,
                isHostageWard ? "Held in Honorable Custody to guarantee the peace." : $"Custody: {record.custodyMode}.",
                victim.charId, state.dynasty.GetHouseHead(captorHouseLordId)?.charId ?? -1, record.captiveOriginHouseLordId);

            if (victim.lordId == state.playerLordId)
            {
                state.AddLog("Captivity", $"REGENCY ACTIVE: You were captured by {captorName} at {record.capturedLocationName}!");
            }

            reason = headline;
            return true;
        }

        public static void StripCommanderFromArmy(CampaignState state, int lordId)
        {
            if (state == null || lordId <= 0) return;
            LordState lord = state.GetLord(lordId);
            if (lord?.army == null) return;
            lord.army.ClearMovementOrder();
            lord.army.isInSiege = false;
            lord.army.commander = MakeFallbackCaptainLoadout(lord.houseName);
            lord.army.commanderHpRatio = 0.75f;
        }

        public static SquadLoadout MakeFallbackCaptainLoadout(string houseName)
        {
            string label = string.IsNullOrEmpty(houseName) ? "Fallback Captain" : $"Captain of {houseName}";
            var loadout = new SquadLoadout
            {
                squadName = label,
                unitType = UnitType.Commander,
                weapon = WeaponType.ArmingSword,
                armor = ArmorType.Medium,
                secondary = SecondaryType.HeaterShield
            };
            EquipmentDatabase.SanitizeLoadout(loadout);
            return loadout;
        }

        public static void CloseCaptivityForDeath(CampaignState state, int charId)
        {
            CaptivityRecord rec = GetActiveCaptivityForChar(state, charId);
            if (rec == null) return;
            rec.isActive = false;
            rec.releasedDay = state.totalDays;
            state.dynasty.InvalidateCaches();
        }

        public static float ComputeRansomPrice(CampaignState state, DynastyCharacter victim)
        {
            if (victim == null) return 100f;
            float basePrice;
            if (victim.lordId > 0)
            {
                LordState lord = state?.GetLord(victim.lordId);
                if (lord != null && lord.isRuler)
                {
                    int fiefs = state.GetFiefsOwnedByKingdom(lord.kingdomId).Count;
                    basePrice = Math.Min(1500f, 900f + fiefs * 15f);
                }
                else
                {
                    basePrice = 260f;
                }
            }
            else if (victim.isHeir) basePrice = 480f;
            else if (victim.isLocalNotable || victim.isMinorSuitor) basePrice = 90f;
            else basePrice = 180f;

            return FiscalMonetaryEngine.ScaleCost(state, basePrice, victim.kingdomId);
        }

        public static bool IsHouseUnderRegencyBankruptcyRisk(CampaignState state, int houseLordId, out float runwayDays)
        {
            runwayDays = float.MaxValue;
            if (state == null || houseLordId <= 0 || !IsLordImprisoned(state, houseLordId)) return false;
            LordState lord = state.GetLord(houseLordId);
            if (lord == null) return false;

            float dailyDrain = 0f;
            if (state.dynasty?.captives != null)
            {
                for (int i = 0; i < state.dynasty.captives.Count; i++)
                {
                    CaptivityRecord c = state.dynasty.captives[i];
                    if (c != null && c.isActive && c.captorHouseLordId == houseLordId && c.custodyMode == PrisonerCustodyMode.HonorableCustody)
                        dailyDrain += HonorableCustodyDailyUpkeep;
                }
            }
            if (state.dynasty?.universities != null)
            {
                for (int u = 0; u < state.dynasty.universities.Count; u++)
                {
                    UniversityState uni = state.dynasty.universities[u];
                    if (uni != null && uni.kind == UniversityKind.PlayerFounded && uni.founderLordId == houseLordId)
                        dailyDrain += uni.dailyProfessorUpkeep;
                }
            }
            if (dailyDrain <= 0.01f) dailyDrain = 10f; // baseline floor during Regency
            runwayDays = lord.gold / dailyDrain;
            return runwayDays < 30f;
        }

        public static bool IsCaptiveLocationKnown(CampaignState state, int viewerKingdomId, CaptivityRecord rec)
        {
            if (state == null || rec == null || !rec.isActive) return false;
            if (viewerKingdomId <= 0) return true;
            if (rec.captorKingdomId == viewerKingdomId) return true;
            if (rec.holdingFiefId > 0 && CampaignIntelEngine.GetFiefVisibility(state, viewerKingdomId, rec.holdingFiefId) == IntelVisibility.Live)
                return true;
            SpyNetworkState net = SpyNetworkEngine.GetNetwork(state, viewerKingdomId, rec.captorKingdomId);
            return net != null && net.isActive && net.strength >= SpyNetworkEngine.InlandTierStrength;
        }

        public static float ComputeCaptiveWarscoreForWar(CampaignState state, WarState war)
        {
            if (state?.dynasty?.captives == null || war == null) return 0f;
            float atkBonus = 0f;
            float defBonus = 0f;

            for (int i = 0; i < state.dynasty.captives.Count; i++)
            {
                CaptivityRecord rec = state.dynasty.captives[i];
                if (rec == null || !rec.isActive || rec.isHostageWard) continue;
                DynastyCharacter ch = state.dynasty.GetCharacter(rec.captiveCharId);
                if (ch == null || !ch.isAlive) continue;

                float value = 0f;
                if (ch.lordId > 0)
                {
                    LordState l = state.GetLord(ch.lordId);
                    if (l != null && l.isRuler) value = RulerWarscoreValue;
                }
                else if (ch.isHeir && ch.originHouseLordId > 0)
                {
                    LordState headLord = state.GetLord(ch.originHouseLordId);
                    if (headLord != null && headLord.isRuler) value = HeirWarscoreValue;
                }

                if (value <= 0f) continue;

                if (war.IsAttacker(rec.captorKingdomId) && war.IsDefender(rec.captiveKingdomId))
                    atkBonus += value;
                else if (war.IsDefender(rec.captorKingdomId) && war.IsAttacker(rec.captiveKingdomId))
                    defBonus += value;
            }

            atkBonus = Math.Min(MaxCaptiveWarscorePerSide, atkBonus);
            defBonus = Math.Min(MaxCaptiveWarscorePerSide, defBonus);
            return atkBonus - defBonus;
        }

        public static void DailyTick(CampaignState state, CongiaWorldBlueprint world, Random rng)
        {
            if (state?.dynasty == null) return;
            if (rng == null) rng = new Random(state.seed ^ (state.totalDays * 43 + 11));

            ProcessDebtIouPayments(state);
            ProcessActiveCaptives(state, world, rng);
        }

        private static void ProcessDebtIouPayments(CampaignState state)
        {
            if (state.dynasty.captivityDebtIous == null) return;
            for (int i = 0; i < state.dynasty.captivityDebtIous.Count; i++)
            {
                CaptivityDebtIou iou = state.dynasty.captivityDebtIous[i];
                if (iou == null || !iou.isActive) continue;
                if (iou.remainingAmount <= 0.01f) { iou.isActive = false; continue; }

                LordState debtor = state.GetLord(iou.debtorLordId);
                if (debtor == null) { iou.isActive = false; continue; }

                float due = Math.Min(iou.remainingAmount, Math.Max(2f, iou.dailyInstallment));
                if (debtor.gold < due) continue;

                debtor.gold -= due;
                iou.remainingAmount -= due;
                if (iou.creditorLordId > 0)
                {
                    LordState creditor = state.GetLord(iou.creditorLordId);
                    if (creditor != null) creditor.gold += due;
                }
                if (iou.remainingAmount <= 0.01f)
                {
                    iou.remainingAmount = 0f;
                    iou.isActive = false;
                }
            }
        }

        private static void ProcessActiveCaptives(CampaignState state, CongiaWorldBlueprint world, Random rng)
        {
            if (state.dynasty.captives == null || state.dynasty.captives.Count == 0) return;

            var snapshot = new List<CaptivityRecord>(state.dynasty.captives);
            for (int i = 0; i < snapshot.Count; i++)
            {
                CaptivityRecord rec = snapshot[i];
                if (rec == null || !rec.isActive) continue;

                DynastyCharacter victim = state.dynasty.GetCharacter(rec.captiveCharId);
                if (victim == null || !victim.isAlive)
                {
                    rec.isActive = false;
                    rec.releasedDay = state.totalDays;
                    continue;
                }

                // Auto-release truce hostage wards once the truce expires
                if (rec.isHostageWard && rec.truceExpiresOnDay > 0 && state.totalDays >= rec.truceExpiresOnDay)
                {
                    ReleasePrisoner(state, rec.captorHouseLordId, victim.charId, grantHonor: false, out _);
                    continue;
                }

                LordState captor = state.GetLord(rec.captorHouseLordId);
                DynastyCharacter captorHead = state.dynasty.GetHouseHead(rec.captorHouseLordId);

                bool isPregnant = PregnancyEngine.GetActivePregnancy(state, victim.charId) != null;
                bool regencyTrim = captor != null && IsHouseUnderRegencyBankruptcyRisk(state, captor.id, out _);

                if (rec.custodyMode == PrisonerCustodyMode.HonorableCustody)
                {
                    if (!isPregnant && regencyTrim && !rec.isHostageWard)
                    {
                        // Trim non-essential honorable upkeep when treasury is below 30d runway under Regency
                        rec.custodyMode = PrisonerCustodyMode.Dungeon;
                    }
                    else if (captor != null && captor.gold >= HonorableCustodyDailyUpkeep)
                    {
                        captor.gold -= HonorableCustodyDailyUpkeep;
                        rec.health = Math.Min(100f, rec.health + HonorableDailyHealthRecovery);
                    }
                    else if (!isPregnant)
                    {
                        // Downgrade to Dungeon if captor can no longer pay upkeep
                        rec.custodyMode = PrisonerCustodyMode.Dungeon;
                    }
                }
                else
                {
                    if (isPregnant)
                    {
                        // Pregnant captives: auto-promote to Honorable Custody if affordable, else pause dungeon drain
                        if (captor != null && captor.gold >= HonorableCustodyDailyUpkeep && !regencyTrim)
                        {
                            rec.custodyMode = PrisonerCustodyMode.HonorableCustody;
                            captor.gold -= HonorableCustodyDailyUpkeep;
                            rec.health = Math.Min(100f, rec.health + HonorableDailyHealthRecovery);
                        }
                    }
                    else
                    {
                        rec.health = Math.Max(0f, rec.health - DungeonDailyHealthDrain);
                    }
                    if (state.totalDays % 7 == 0 && captor != null)
                    {
                        LordState vHouse = state.GetLord(rec.captiveOriginHouseLordId);
                        if (vHouse != null && vHouse.id != captor.id)
                        {
                            captor.AdjustRelation(vHouse.id, -1);
                            vHouse.AdjustRelation(captor.id, -1);
                        }
                        if (captorHead != null)
                        {
                            BondAndTraitEngine.AdjustBond(state, captorHead.charId, victim.charId,
                                dAffection: -2, dTrust: -2, dRivalry: 2, syncLordRelation: false);
                        }
                    }

                    if (rec.health <= 0f)
                    {
                        KillCaptiveAndSpawnFeud(state, rec, victim, captorHead, "perished in the dungeons", rng);
                        continue;
                    }
                }

                // Passive weekly AI execution risk for hated enemies in Dungeon (never on truce wards or pregnant captives)
                if (!isPregnant && !rec.isHostageWard && rec.custodyMode == PrisonerCustodyMode.Dungeon &&
                    state.totalDays > rec.capturedDay + 10 && state.totalDays % 14 == 0 && captor != null && !captor.isPlayer)
                {
                    CharacterBond bond = captorHead != null ? state.dynasty.FindBond(captorHead.charId, victim.charId) : null;
                    bool hated = (bond != null && bond.HasBond(BondType.Nemesis)) || rec.failedEscapeAttempts >= 2 ||
                                 (captorHead != null && captorHead.HasTrait(CharacterTrait.Vengeful));
                    if (hated && rng.NextDouble() < 0.08)
                    {
                        ExecutePrisoner(state, captor.id, victim.charId, rng, out _);
                    }
                }
            }
        }
    }
}
