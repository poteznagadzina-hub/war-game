using System;
using System.Collections.Generic;
using UnityEngine;

namespace WarGame.Campaign
{
    public static partial class CampaignBattleBridge
    {
        public const float EncirclementRadius = 10f;
        public const float SiegeResidentCaptureChance = 0.45f;

        /// <summary>
        /// Counts how many of the 4 cardinal quadrants around (posX, posY) contain a hostile unit
        /// within EncirclementRadius (strict Kriegsspiel rule requires 2+ sides to capture a routing noble).
        /// </summary>
        public static int CountEncircledSides(float posX, float posY, List<Vector2> hostilePositions, float radius = EncirclementRadius)
        {
            if (hostilePositions == null || hostilePositions.Count == 0) return 0;
            float rSq = radius * radius;
            bool qNE = false, qNW = false, qSW = false, qSE = false;
            for (int i = 0; i < hostilePositions.Count; i++)
            {
                float dx = hostilePositions[i].x - posX;
                float dy = hostilePositions[i].y - posY;
                if (dx * dx + dy * dy > rSq) continue;
                if (dx >= 0f && dy >= 0f) qNE = true;
                else if (dx < 0f && dy >= 0f) qNW = true;
                else if (dx < 0f && dy < 0f) qSW = true;
                else qSE = true;
            }
            return (qNE ? 1 : 0) + (qNW ? 1 : 0) + (qSW ? 1 : 0) + (qSE ? 1 : 0);
        }

        /// <summary>
        /// Strict Kriegsspiel capture evaluator for a single noble squad in a live tactical battle.
        /// Captured ONLY if:
        ///   (a) dropped to 0 HP/org inside the battlefield, OR
        ///   (b) shattered/routing while encircled on 2+ sides.
        /// Escaping cleanly across any map border ALWAYS guarantees escape.
        /// </summary>
        public static bool EvaluateLiveNobleCaptured(TacticalNobleCaptureTelemetry t, out string reason)
        {
            reason = null;
            if (t == null || t.charId <= 0) return false;
            if (t.escapedMapBorder)
            {
                reason = "Escaped across the map border";
                return false;
            }
            if (t.hpRatio <= 0.01f || t.orgRatio <= 0.01f)
            {
                reason = "Overrun inside the battlefield";
                return true;
            }
            if (t.shatteredOrRouting && t.encircledSides >= 2)
            {
                reason = $"Surrendered while encircled ({t.encircledSides} sides)";
                return true;
            }
            reason = "Withdrew from the field";
            return false;
        }

        public static float ComputePresetCavalryRatio(ArmyPreset preset)
        {
            if (preset?.squads == null || preset.squads.Count == 0) return 0f;
            int cav = 0;
            for (int i = 0; i < preset.squads.Count; i++)
            {
                SquadLoadout sl = preset.squads[i];
                if (sl == null) continue;
                if (sl.unitType == UnitType.Cavalry ||
                    sl.secondary == SecondaryType.LightSteed ||
                    sl.secondary == SecondaryType.Warhorse ||
                    sl.secondary == SecondaryType.BardedDestrier)
                {
                    cav++;
                }
            }
            return (float)cav / preset.squads.Count;
        }

        public static float ComputeAutoResolveCaptureChance(float defeatMargin, float winnerCavalryRatio, bool armyShattered)
        {
            float baseChance = 0.18f + Clamp(defeatMargin, 0f, 1.5f) * 0.25f + Clamp01(winnerCavalryRatio) * 0.30f;
            if (armyShattered) baseChance += 0.12f;
            return Clamp(baseChance, 0.08f, 0.85f);
        }

        public static List<CapturedNobleOutcome> ApplyBattleCaptures(
            CampaignState state,
            CongiaWorldBlueprint world,
            CampaignBattleContext ctx,
            CampaignBattleResult result,
            LordState winnerLord,
            LordState loserLord,
            string battleName,
            System.Random rng)
        {
            var captured = new List<CapturedNobleOutcome>();
            if (state?.dynasty == null || ctx == null || result == null || !ctx.IsFormalWarBattle)
                return captured;

            if (rng == null) rng = new System.Random(state.seed ^ (state.totalDays * 37 + ctx.encounterId));

            int winnerLordId = winnerLord != null ? winnerLord.id : -1;
            if (winnerLordId <= 0) return captured;

            if (result.isLiveBattle && result.nobleTelemetry != null && result.nobleTelemetry.Count > 0)
            {
                for (int i = 0; i < result.nobleTelemetry.Count; i++)
                {
                    TacticalNobleCaptureTelemetry tel = result.nobleTelemetry[i];
                    if (tel == null || tel.charId <= 0) continue;
                    // Only losing/retreating side gets captured when they fail to escape
                    bool onLosingSide = result.playerWon ? !tel.isPlayerSide : tel.isPlayerSide;
                    if (!onLosingSide) continue;
                    if (!EvaluateLiveNobleCaptured(tel, out string capReason)) continue;

                    if (CaptivitySystem.CaptureNoble(state, tel.charId, winnerLordId, battleName,
                        PrisonerCustodyMode.Dungeon, isHostageWard: false, -1, -1, out _, out _))
                    {
                        DynastyCharacter ch = state.dynasty.GetCharacter(tel.charId);
                        captured.Add(new CapturedNobleOutcome
                        {
                            charId = tel.charId,
                            name = ch != null ? ch.FullName : $"Noble #{tel.charId}",
                            isPlayerSide = tel.isPlayerSide,
                            captorHouseLordId = winnerLordId,
                            reason = capReason
                        });
                    }
                }
            }
            else
            {
                // Auto-resolve capture roll weighted by defeat margin + winner's cavalry ratio
                ArmyPreset winnerPreset = result.playerWon ? ctx.playerPreset : ctx.enemyPreset;
                float winnerCavRatio = ComputePresetCavalryRatio(winnerPreset);
                float defeatMargin = Math.Abs(result.warscoreDelta) / 14f;
                bool loserShattered = loserLord?.army != null && loserLord.army.GetActiveSquadCount() <= 0;
                float chance = ComputeAutoResolveCaptureChance(defeatMargin, winnerCavRatio, loserShattered);

                int loserCmdCharId = result.playerWon ? ctx.enemyCommanderCharId : ctx.playerCommanderCharId;
                if (loserCmdCharId > 0 && rng.NextDouble() <= chance)
                {
                    if (CaptivitySystem.CaptureNoble(state, loserCmdCharId, winnerLordId, battleName,
                        PrisonerCustodyMode.Dungeon, isHostageWard: false, -1, -1, out _, out _))
                    {
                        DynastyCharacter ch = state.dynasty.GetCharacter(loserCmdCharId);
                        captured.Add(new CapturedNobleOutcome
                        {
                            charId = loserCmdCharId,
                            name = ch != null ? ch.FullName : $"Noble #{loserCmdCharId}",
                            isPlayerSide = !result.playerWon,
                            captorHouseLordId = winnerLordId,
                            reason = "Captured in rout pursuit"
                        });
                    }
                }

                // Player War-Companions (14+) can be captured on defeat
                if (!result.playerWon && ctx.playerCompanions != null)
                {
                    for (int i = 0; i < ctx.playerCompanions.Count; i++)
                    {
                        CampaignCompanionUnit cu = ctx.playerCompanions[i];
                        if (cu == null || cu.charId <= 0) continue;
                        if (rng.NextDouble() <= chance * 0.85f)
                        {
                            if (CaptivitySystem.CaptureNoble(state, cu.charId, winnerLordId, battleName,
                                PrisonerCustodyMode.Dungeon, isHostageWard: false, -1, -1, out _, out _))
                            {
                                DynastyCharacter ch = state.dynasty.GetCharacter(cu.charId);
                                captured.Add(new CapturedNobleOutcome
                                {
                                    charId = cu.charId,
                                    name = ch != null ? ch.FullName : cu.name,
                                    isPlayerSide = true,
                                    captorHouseLordId = winnerLordId,
                                    reason = "Captured fighting at commander's side"
                                });
                            }
                        }
                    }
                }
            }

            if (result.capturedNobles == null) result.capturedNobles = new List<CapturedNobleOutcome>();
            result.capturedNobles.AddRange(captured);
            for (int i = 0; i < captured.Count; i++)
            {
                CapturedNobleOutcome co = captured[i];
                if (co != null)
                    CampaignStatsTracker.RecordNobleCapture(state, co.isPlayerSide, $"Captured {co.name} ({battleName}).", ctx.fiefId);
            }
            return captured;
        }

        /// <summary>
        /// Rolls capture for nobles, spouses, and children residing in a fief that just fell to a siege.
        /// </summary>
        public static List<CapturedNobleOutcome> RollSiegeFallCaptures(
            CampaignState state,
            FiefState fief,
            LordState besiegerLord,
            string fiefName,
            System.Random rng,
            float captureChanceOverride = -1f)
        {
            var captured = new List<CapturedNobleOutcome>();
            if (state?.dynasty?.characters == null || fief == null || besiegerLord == null) return captured;
            if (rng == null) rng = new System.Random(state.seed ^ (state.totalDays * 59 + fief.fiefId));

            int ownerHouseId = fief.ownerLordId;
            if (ownerHouseId <= 0 || ownerHouseId == besiegerLord.id) return captured;
            if (fief.ownerKingdomId == besiegerLord.kingdomId) return captured; // Liberation

            float baseChance = captureChanceOverride >= 0f ? captureChanceOverride : SiegeResidentCaptureChance;
            bool fortBreached = fief.siege != null && fief.siege.wallIntegrity <= 25f;
            float chance = Clamp(baseChance + (fortBreached ? 0.15f : 0f), 0.10f, 0.90f);

            var residents = CollectResidentNoblesInFief(state, fief);
            for (int i = 0; i < residents.Count; i++)
            {
                DynastyCharacter ch = residents[i];
                if (ch == null || !ch.isAlive) continue;
                if (CaptivitySystem.IsCharacterImprisoned(state, ch.charId)) continue;
                if (rng.NextDouble() > chance) continue;

                if (CaptivitySystem.CaptureNoble(state, ch.charId, besiegerLord.id, $"Siege of {fiefName}",
                    PrisonerCustodyMode.Dungeon, isHostageWard: false, -1, -1, out _, out _))
                {
                    captured.Add(new CapturedNobleOutcome
                    {
                        charId = ch.charId,
                        name = ch.FullName,
                        isPlayerSide = ch.originHouseLordId == state.playerLordId || ch.lordId == state.playerLordId,
                        captorHouseLordId = besiegerLord.id,
                        reason = $"Captured when {fiefName} fell"
                    });
                }
            }
            return captured;
        }

        private static List<DynastyCharacter> CollectResidentNoblesInFief(CampaignState state, FiefState fief)
        {
            var list = new List<DynastyCharacter>();
            int ownerHouseId = fief.ownerLordId;
            if (ownerHouseId <= 0) return list;

            HouseManorState manor = state.dynasty.GetManor(ownerHouseId);
            bool isSeatFief = (manor != null && manor.seatFiefId == fief.fiefId) ||
                              CaptivitySystem.GetHouseHoldingFiefId(state, ownerHouseId) == fief.fiefId;

            for (int i = 0; i < state.dynasty.characters.Count; i++)
            {
                DynastyCharacter c = state.dynasty.characters[i];
                if (c == null || !c.isAlive) continue;

                if (c.lordId > 0)
                {
                    LordState l = state.GetLord(c.lordId);
                    if (l?.army != null && !l.army.isMoving && !l.army.isAtSea && l.army.currentFiefId == fief.fiefId)
                        list.Add(c);
                    continue;
                }

                if (isSeatFief && (c.originHouseLordId == ownerHouseId || HouseCouncilAndManorEngine.BelongsToHouseCourt(state, ownerHouseId, c)))
                {
                    if (UniversityAndTrainingEngine.GetActiveEnrollment(state, c.charId) != null) continue;
                    if (c.isWarCompanion)
                    {
                        LordState ownerLord = state.GetLord(ownerHouseId);
                        if (ownerLord?.army != null && ownerLord.army.isMoving) continue;
                    }
                    list.Add(c);
                }
            }
            return list;
        }
    }
}
