using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public static partial class CampaignArmySystem
    {
        // =========================================================================
        // 4. DAILY TICK: OPTIONAL MOVEMENT, SIEGES, PURSUIT/EVASION AI BRAIN
        // =========================================================================

        /// <summary>
        /// Full daily campaign army tick. When advanceMovement is true (e.g. headless day-step tests),
        /// advances continuous movement by 1.0 day first; when driven by 60 FPS TickRealTime, pass
        /// advanceMovement = false so armies never double-move.
        /// </summary>
        public static void DailyTick(
            CampaignState state,
            CongiaWorldBlueprint world,
            CongiaTerrainGrid terrain,
            Random rng,
            Action<PendingEncounter> onEncounterTriggered,
            Action<int, int, int> onFiefOccupied,
            bool advanceMovement = true)
        {
            if (state == null || world == null)
                return;

            if (state.hasActiveEncounter)
                return;

            if (rng == null)
                rng = new Random(state.seed + state.totalDays * 31 + 7);

            // 1. Advance movement + check clashes when running in day-stepped mode
            if (advanceMovement)
            {
                TickContinuousMovement(state, world, terrain, 1.0f, rng, onEncounterTriggered, onFiefOccupied);
                if (state.hasActiveEncounter)
                    return;
            }

            // 2. Initiate & progress sieges (wall integrity drain, starve-out occupation)
            TickSieges(state, world, rng, onFiefOccupied);

            // 3. Daily AI Tactical Pursuit & Evasion Reflex (12u intercept / 9u evade)
            RunAiTacticalPursuitAndEvasion(state, world, terrain);

            // 4. Strategic AI Lord Brain every 3 days for idle AI lords
            if (state.totalDays % AiStrategicBrainIntervalDays == 0)
            {
                RunAiLordStrategicBrain(state, world, terrain, rng);
            }
        }

        /// <summary>
        /// Backwards-compatible 5-parameter DailyTick overload (forwarding with terrain=null, advanceMovement=true).
        /// </summary>
        public static void DailyTick(
            CampaignState state,
            CongiaWorldBlueprint world,
            Random rng,
            Action<PendingEncounter> onEncounterTriggered,
            Action<int, int, int> onFiefOccupied)
        {
            DailyTick(state, world, null, rng, onEncounterTriggered, onFiefOccupied, true);
        }

        // =========================================================================
        // 5. SIEGE ASSAULT TRIGGER (WITH EXACT SETTLEMENT BATTLE COORDINATES)
        // =========================================================================

        public static bool TriggerSiegeAssault(
            CampaignState state,
            int attackerLordId,
            int fiefId,
            out PendingEncounter enc,
            out string reason)
        {
            return TriggerSiegeAssault(state, null, attackerLordId, fiefId, out enc, out reason);
        }

        public static bool TriggerSiegeAssault(
            CampaignState state,
            CongiaWorldBlueprint world,
            int attackerLordId,
            int fiefId,
            out PendingEncounter enc,
            out string reason)
        {
            enc = null;
            reason = null;

            if (state == null)
            {
                reason = "Campaign state unavailable.";
                return false;
            }

            if (state.hasActiveEncounter)
            {
                reason = "Another tactical encounter is already awaiting resolution.";
                return false;
            }

            LordState attacker = state.GetLord(attackerLordId);
            if (attacker == null || attacker.army == null)
            {
                reason = "Attacker army not found.";
                return false;
            }
            if (CaptivitySystem.IsLordImprisoned(state, attackerLordId))
            {
                reason = CaptivitySystem.GetImprisonmentBlockReason(state);
                return false;
            }

            FiefState fief = state.GetFief(fiefId);
            if (fief == null)
            {
                reason = "Target fief not found.";
                return false;
            }

            CongiaFiefDef fDef = world != null ? world.GetFief(fiefId) : null;
            bool atFiefGates = !attacker.army.isMoving && !attacker.army.isAtSea &&
                               (attacker.army.currentFiefId == fiefId ||
                                (fDef != null && Distance2D(attacker.army.worldX, attacker.army.worldY, fDef.worldX, fDef.worldY) <= SiegeInitiationRadius + 0.5f) ||
                                (fief.siege != null && fief.siege.active && fief.siege.besiegingArmyLordId == attacker.id));

            if (!atFiefGates)
            {
                reason = "Army must be halted at the target fief to launch a siege assault.";
                return false;
            }

            if (!HasFightingStrength(attacker.army))
            {
                reason = "Army lacks able troops to storm the fortifications.";
                return false;
            }

            if (!IsHostileFiefForKingdom(state, attacker.kingdomId, fief))
            {
                reason = "Cannot assault a fief that is not controlled by a hostile kingdom.";
                return false;
            }

            // Ensure SiegeState is active so BattleBridge can inspect wallIntegrity
            if (fief.siege == null) fief.siege = new SiegeState();
            if (!fief.siege.active)
            {
                fief.siege.active = true;
                fief.siege.besiegingArmyLordId = attacker.id;
                fief.siege.besiegingKingdomId = attacker.kingdomId;
                fief.siege.daysBesieged = 0;
                fief.siege.siegeProgress = 0f;
                fief.siege.wallIntegrity = 100f;
            }
            attacker.army.isInSiege = true;
            attacker.army.currentFiefId = fiefId;

            int defenderLordId = FindStationedHostileLordId(state, attacker.kingdomId, fiefId, attacker.id);

            float bx = fDef != null ? fDef.worldX : attacker.army.worldX;
            float by = fDef != null ? fDef.worldY : attacker.army.worldY;
            bool hasPos = fDef != null || (Math.Abs(bx) > 0.001f || Math.Abs(by) > 0.001f);

            enc = new PendingEncounter
            {
                encounterId = state.AllocateId(),
                kind = EncounterKind.SiegeAssault,
                fiefId = fiefId,
                attackerLordId = attacker.id,
                defenderLordId = defenderLordId,
                isPlayerAttacker = attacker.isPlayer,
                resolved = false,
                battleWorldX = bx,
                battleWorldY = by,
                hasBattleWorldPos = hasPos
            };

            state.hasActiveEncounter = true;
            state.activeEncounter = enc;
            reason = "Siege assault launched!";
            return true;
        }

    }
}
