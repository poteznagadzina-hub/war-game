using System;
using System.Collections.Generic;
using UnityEngine;
using WarGame;
using WarGame.Campaign;

namespace CampaignSimTests
{
    internal static class KriegsspielDisciplineTests
    {
        public static void Register(Action<string, Action> run, Func<CongiaWorldBlueprint> getWorld)
        {
            run("Kriegsspiel_MapScale_DimensionsAndScaledGeneration", TestMapScaleAndGeneration);
            run("Kriegsspiel_OverlapValidator_RejectsAndSnapsFootprints", TestPlacementOverlapValidator);
            run("Kriegsspiel_FormationSpread_SeparatesMultiSelectedAndStationary", TestFormationTargetSpread);
            run("Kriegsspiel_CourierAntiSpam_CooldownAndSupersede", TestCourierAntiSpamDiscipline);
            run("Kriegsspiel_Retreat_EdgeExitAndCleanWithdrawnHandoff", TestRetreatEdgeAndWithdrawalOutcome);
        }

        private static void TestMapScaleAndGeneration()
        {
            TestAssert.Approx(160f, BattlefieldConstants.MapWidth, 0.001f, "MapWidth should be 160f");
            TestAssert.Approx(102f, BattlefieldConstants.MapHeight, 0.001f, "MapHeight should be 102f");
            TestAssert.Equal(320, BattlefieldConstants.GridW, "GridW should be 320");
            TestAssert.Equal(204, BattlefieldConstants.GridH, "GridH should be 204");
            TestAssert.Approx(0.5f, BattlefieldConstants.CellSize, 0.001f, "CellSize should stay 0.5f");
            TestAssert.Approx(BattlefieldConstants.MapWidth + 6f, MapLayout.SheetMaxX, 0.001f, "SheetMaxX should cover full 160u map + margin");
            TestAssert.Approx(BattlefieldConstants.MapHeight + 8f, MapLayout.SheetMaxY, 0.001f, "SheetMaxY should cover full 102u map + margin");

            Rect pRect = BattlefieldConstants.PlayerDeployRect;
            Rect eRect = BattlefieldConstants.EnemyDeployRect;
            TestAssert.True(pRect.xMin >= 4f && pRect.xMax < eRect.xMin, "Player deploy rect must sit cleanly west of enemy rect");
            TestAssert.True(eRect.xMax <= BattlefieldConstants.MapWidth - 4f, "Enemy deploy rect must stay inside right map margin");
            TestAssert.True(pRect.yMin >= 4f && pRect.yMax <= BattlefieldConstants.MapHeight - 4f, "Player deploy rect inside vertical bounds");
            TestAssert.True(eRect.yMin >= 4f && eRect.yMax <= BattlefieldConstants.MapHeight - 4f, "Enemy deploy rect inside vertical bounds");

            // Confirm generated maps scale properly across multiple seeds
            int[] seeds = { 10101, 20202, 30303 };
            for (int i = 0; i < seeds.Length; i++)
            {
                MapLayout layout = BattlefieldGenerator.Generate(seeds[i], MapArchetype.RiverCrossing);
                TestAssert.True(layout != null, $"Generated layout must not be null for seed {seeds[i]}");
                TestAssert.Approx(160f, layout.WorldWidth, 0.001f, "Scaled layout WorldWidth should be 160f");
                TestAssert.Approx(102f, layout.WorldHeight, 0.001f, "Scaled layout WorldHeight should be 102f");
                TestAssert.True(layout.RiverBaseX > 50f && layout.RiverBaseX < 115f,
                    $"Scaled RiverBaseX ({layout.RiverBaseX:0.0}) should lie near center of 160u map");
                TestAssert.True(layout.EastOverlook.x > 80f,
                    $"Scaled EastOverlook.x ({layout.EastOverlook.x:0.0}) should lie in east half of 160u map");
            }

            // Confirm dense noise forests populate eastern (x > 105) and northern (y > 68) quadrants
            var forestCfg = new MapGenerationConfig { autoRandomize = false, forestDensity = 0.55f, riverMode = RiverMode.None };
            MapLayout forestLayout = BattlefieldGenerator.Generate(42424, forestCfg);
            bool hasEastForest = false;
            bool hasNorthForest = false;
            for (float x = 106f; x <= 156f && !hasEastForest; x += 2f)
                for (float y = 16f; y <= 98f && !hasEastForest; y += 2f)
                    if (forestLayout.ForestField(new Vector2(x, y), out _) < 1f) hasEastForest = true;
            for (float x = 8f; x <= 152f && !hasNorthForest; x += 2f)
                for (float y = 69f; y <= 98f && !hasNorthForest; y += 2f)
                    if (forestLayout.ForestField(new Vector2(x, y), out _) < 1f) hasNorthForest = true;
            TestAssert.True(hasEastForest, "Dense noise forests must populate east of legacy x=101 cutoff");
            TestAssert.True(hasNorthForest, "Dense noise forests must populate north of legacy y=65 cutoff");
        }

        private static void TestPlacementOverlapValidator()
        {
            var others = new List<TacticalDisciplineRules.FootprintEntry>
            {
                new TacticalDisciplineRules.FootprintEntry(1, new Vector2(20f, 40f), 1.8f),
                new TacticalDisciplineRules.FootprintEntry(2, new Vector2(20f, 48f), 1.8f)
            };

            bool overlapRejected = TacticalDisciplineRules.IsFootprintClear(
                new Vector2(20.5f, 40.5f), 1.8f, others, ignoreSquadId: 3);
            TestAssert.True(!overlapRejected, "Dropping directly on top of another squad must be rejected");

            bool selfIgnored = TacticalDisciplineRules.IsFootprintClear(
                new Vector2(20f, 40f), 1.8f, others, ignoreSquadId: 1);
            TestAssert.True(selfIgnored, "Squad must ignore its own footprint during validation");

            bool found = TacticalDisciplineRules.FindNearestValidSlot(
                new Vector2(20f, 40f),
                1.8f,
                BattlefieldConstants.PlayerDeployRect,
                others,
                ignoreSquadId: 3,
                isPassable: _ => true,
                out Vector2 snapped);
            TestAssert.True(found, "FindNearestValidSlot must locate a valid non-overlapping slot");
            TestAssert.True(BattlefieldConstants.PlayerDeployRect.Contains(snapped), "Snapped slot must stay inside PlayerDeployRect");
            TestAssert.True(TacticalDisciplineRules.IsFootprintClear(snapped, 1.8f, others, ignoreSquadId: 3),
                "Snapped slot must not overlap any existing friendly squad");
        }

        private static void TestFormationTargetSpread()
        {
            var radii = new List<float> { 1.8f, 2.0f, 1.8f, 2.2f };
            var stationary = new List<TacticalDisciplineRules.FootprintEntry>
            {
                new TacticalDisciplineRules.FootprintEntry(10, new Vector2(80f, 50f), 1.9f)
            };
            var mapBounds = new Rect(0f, 0f, BattlefieldConstants.MapWidth, BattlefieldConstants.MapHeight);

            Vector2[] slots = TacticalDisciplineRules.SpreadFormationTargets(
                new Vector2(80f, 50f),
                facingDeg: 0f,
                radii,
                stationary,
                mapBounds,
                isPassable: _ => true);

            TestAssert.Equal(radii.Count, slots.Length, "SpreadFormationTargets returns one slot per squad");
            for (int i = 0; i < slots.Length; i++)
            {
                TestAssert.True(TacticalDisciplineRules.IsFootprintClear(slots[i], radii[i], stationary, -1),
                    $"Slot {i} must not overlap stationary friendly squad");

                for (int j = i + 1; j < slots.Length; j++)
                {
                    float dist = Vector2.Distance(slots[i], slots[j]);
                    float minReq = TacticalDisciplineRules.MinSeparation(radii[i], radii[j]);
                    TestAssert.True(dist >= minReq - 0.01f,
                        $"Slots {i} and {j} must not stack (dist={dist:0.00}, minReq={minReq:0.00})");
                }
            }
        }

        private static void TestCourierAntiSpamDiscipline()
        {
            // First order always allowed
            bool first = TacticalDisciplineRules.EvaluateCourierDispatch(
                battleTime: 5.0f, lastDispatchTime: -99f, hasExistingPendingOrder: false,
                cooldownSec: TacticalDisciplineRules.OrderDispatchCooldownSec,
                out float rem1, out bool supersede1);
            TestAssert.True(first && !supersede1 && rem1 == 0f, "First courier dispatch must succeed without supersede");

            // Rapid second click 0.4s later must be blocked
            bool spam = TacticalDisciplineRules.EvaluateCourierDispatch(
                battleTime: 5.4f, lastDispatchTime: 5.0f, hasExistingPendingOrder: true,
                cooldownSec: TacticalDisciplineRules.OrderDispatchCooldownSec,
                out float rem2, out bool supersede2);
            TestAssert.True(!spam && rem2 > 1.0f && !supersede2, "Rapid click inside 2.0s cooldown must be blocked");

            // Click right at 2.1s later succeeds and supersedes the pending rider (max 1 in-flight per squad)
            bool afterCooldown = TacticalDisciplineRules.EvaluateCourierDispatch(
                battleTime: 7.1f, lastDispatchTime: 5.0f, hasExistingPendingOrder: true,
                cooldownSec: TacticalDisciplineRules.OrderDispatchCooldownSec,
                out float rem3, out bool supersede3);
            TestAssert.True(afterCooldown && rem3 == 0f && supersede3,
                "Dispatch after cooldown must succeed and supersede existing pending courier");
        }

        private static void TestRetreatEdgeAndWithdrawalOutcome()
        {
            Vector2 pEdge = TacticalDisciplineRules.ComputeFriendlyRetreatEdge(
                Faction.Player, new Vector2(95f, 60f), BattlefieldConstants.MapWidth, BattlefieldConstants.MapHeight);
            TestAssert.Approx(TacticalDisciplineRules.RetreatEdgeInset, pEdge.x, 0.001f, "Player retreats to west edge");
            TestAssert.Approx(60f, pEdge.y, 0.001f, "Player retreat keeps clamped Y");

            Vector2 eEdge = TacticalDisciplineRules.ComputeFriendlyRetreatEdge(
                Faction.Enemy, new Vector2(60f, 30f), BattlefieldConstants.MapWidth, BattlefieldConstants.MapHeight);
            TestAssert.Approx(BattlefieldConstants.MapWidth - TacticalDisciplineRules.RetreatEdgeInset, eEdge.x, 0.001f,
                "Enemy retreats to east edge");

            TestAssert.True(TacticalDisciplineRules.IsAtFriendlyExitBorder(Faction.Player, new Vector2(2.2f, 50f), BattlefieldConstants.MapWidth),
                "Player at x=2.2 is at friendly exit border");
            TestAssert.True(!TacticalDisciplineRules.IsAtFriendlyExitBorder(Faction.Player, new Vector2(158f, 50f), BattlefieldConstants.MapWidth),
                "Player at opposite east edge is not at friendly exit border");
            TestAssert.True(TacticalDisciplineRules.IsAtFriendlyExitBorder(Faction.Enemy, new Vector2(158f, 50f), BattlefieldConstants.MapWidth),
                "Enemy at x=158 is at friendly exit border");

            // Withdrawal outcome distinction: escaped squads -> tactical retreat (not wipeout defeat)
            TestAssert.True(TacticalDisciplineRules.EvaluateWithdrawalOutcome(totalPlayerCombat: 4, escapedPlayerCombat: 2, aliveActivePlayerCombat: 0),
                "All active gone with 2 escaped must evaluate as clean withdrawal retreat");
            TestAssert.True(!TacticalDisciplineRules.EvaluateWithdrawalOutcome(totalPlayerCombat: 4, escapedPlayerCombat: 0, aliveActivePlayerCombat: 0),
                "0 escaped squads must evaluate as Defeat, not Retreat");

            // Verify CampaignBattleBridge handoff keeps withdrawn squad HP alive (not KIA)
            var ctx = new CampaignBattleContext
            {
                battleTitle = "Retreat Test",
                playerPreset = new ArmyPreset { squads = new List<SquadLoadout> { EquipmentDatabase.CreateDefaultLoadout(UnitType.Infantry, "Guard") } },
                enemyPreset = new ArmyPreset { squads = new List<SquadLoadout> { EquipmentDatabase.CreateDefaultLoadout(UnitType.Infantry, "Raiders") } }
            };
            var result = CampaignBattleBridge.BuildLiveBattleResult(
                ctx,
                playerWon: false,
                retreated: true,
                battleDurationSec: 42f,
                skillPointsAwarded: 1,
                survivingPlayerSquadHpRatios: new List<float> { 0.72f },
                survivingPlayerCommanderHpRatio: 0.90f,
                survivingEnemySquadHpRatios: new List<float> { 0.85f },
                survivingEnemyCommanderHpRatio: 1.0f);
            TestAssert.True(result.retreated && !result.playerWon, "BattleBridge result must record retreated=true");
            TestAssert.Approx(0.72f, result.survivingPlayerSquadHpRatios[0], 0.001f, "Withdrawn squad must preserve surviving HP ratio");
        }
    }
}
