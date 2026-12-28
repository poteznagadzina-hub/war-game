using System.Collections.Generic;
using UnityEngine;

namespace WarGame
{
    public partial class BattleManager
    {
        private void SpawnArmies()
        {
            ArmyPreset playerPreset = ActivePlayerPreset ?? PresetStore.GetDefaultPreset();
            ArmyPreset enemyPreset = ArmyPresetStore.CreateBenchmarkEnemyPreset();

            SpawnArmyFromPreset(playerPreset, Faction.Player, BattlefieldMap.PlayerDeployRect, 0f);
            SpawnEnemyAdapted(enemyPreset, BattlefieldMap.EnemyDeployRect);
        }

        private void SpawnEnemyAdapted(ArmyPreset enemyPreset, Rect deployRect)
        {
            TacticalMapAnalysis analysis = EnemyAI != null && EnemyAI.Analysis != null
                ? EnemyAI.Analysis
                : TacticalMapAnalysis.Analyze(Map);

            float cmdY = analysis != null
                ? Mathf.Clamp(analysis.BestCommanderOverlook.y, deployRect.yMin + 6f, deployRect.yMax - 6f)
                : deployRect.center.y;
            float cmdX = deployRect.xMax - 7.5f;
            SquadLoadout cmdLoadout = enemyPreset.commander ?? EquipmentDatabase.CreateDefaultLoadout(UnitType.Commander, "Iron Baron");
            SpawnSquadFromLoadout(cmdLoadout, Faction.Enemy, SafeSpawn(new Vector2(cmdX, cmdY), deployRect), 180f);

            var infantry = new List<SquadLoadout>();
            var ranged = new List<SquadLoadout>();
            var cavalry = new List<SquadLoadout>();

            if (enemyPreset.squads != null)
            {
                for (int i = 0; i < enemyPreset.squads.Count; i++)
                {
                    SquadLoadout sl = enemyPreset.squads[i];
                    if (sl == null) continue;
                    if (sl.unitType == UnitType.Infantry) infantry.Add(sl);
                    else if (sl.unitType == UnitType.Archers) ranged.Add(sl);
                    else if (sl.unitType == UnitType.Cavalry) cavalry.Add(sl);
                }
            }

            float flankY = analysis != null ? analysis.PreferredFlankY : BattlefieldMap.MapHeight * 0.78f;
            float objY = analysis != null ? Mathf.Clamp(analysis.PrimaryObjective.y, deployRect.yMin + 8f, deployRect.yMax - 8f) : BattlefieldMap.MapHeight * 0.5f;

            // Place Polearms toward open cavalry flank, other Infantry near primary objective & secondary flank
            float infX = deployRect.xMin + 4.0f;
            for (int i = 0; i < infantry.Count; i++)
            {
                float y;
                if (infantry[i].weapon == WeaponType.Polearm)
                    y = Mathf.Clamp(Mathf.Lerp(objY, flankY, 0.45f), deployRect.yMin + 6f, deployRect.yMax - 6f);
                else if (i == 0)
                    y = Mathf.Clamp(objY + 5f, deployRect.yMin + 6f, deployRect.yMax - 6f);
                else
                    y = Mathf.Clamp(objY - 6f, deployRect.yMin + 6f, deployRect.yMax - 6f);

                SpawnSquadFromLoadout(infantry[i], Faction.Enemy, SafeSpawn(new Vector2(infX, y), deployRect), 180f);
            }

            // Place Archers/Crossbows behind Infantry aligned with BestArcherHighGround
            float rngX = deployRect.xMax - 11.5f;
            float archerCenterY = analysis != null
                ? Mathf.Clamp(analysis.BestArcherHighGround.y, deployRect.yMin + 8f, deployRect.yMax - 8f)
                : BattlefieldMap.MapHeight * 0.5f;
            for (int i = 0; i < ranged.Count; i++)
            {
                float offset = ranged.Count > 1 ? (i == 0 ? 5.5f : -5.5f) : 0f;
                float y = Mathf.Clamp(archerCenterY + offset, deployRect.yMin + 5f, deployRect.yMax - 5f);
                SpawnSquadFromLoadout(ranged[i], Faction.Enemy, SafeSpawn(new Vector2(rngX, y), deployRect), 180f);
            }

            // Place Cavalry on open flank wing (first squad) and opposite wing (second squad)
            float cavX = deployRect.xMin + 7.5f;
            for (int i = 0; i < cavalry.Count; i++)
            {
                float y = i == 0
                    ? Mathf.Clamp(flankY, deployRect.yMin + 4f, deployRect.yMax - 4f)
                    : Mathf.Clamp(BattlefieldMap.MapHeight - flankY, deployRect.yMin + 4f, deployRect.yMax - 4f);
                SpawnSquadFromLoadout(cavalry[i], Faction.Enemy, SafeSpawn(new Vector2(cavX, y), deployRect), 180f);
            }
        }

        private void SpawnArmyFromPreset(ArmyPreset preset, Faction faction, Rect deployRect, float facingDeg)
        {
            bool isWest = faction == Faction.Player;
            float cmdX = isWest ? deployRect.xMin + 7.5f : deployRect.xMax - 7.5f;
            SquadLoadout cmdLoadout = preset.commander ?? EquipmentDatabase.CreateDefaultLoadout(UnitType.Commander, isWest ? "Lord's Guard" : "Iron Baron");
            SpawnSquadFromLoadout(cmdLoadout, faction, SafeSpawn(new Vector2(cmdX, deployRect.center.y), deployRect), facingDeg);

            var infantry = new List<SquadLoadout>();
            var ranged = new List<SquadLoadout>();
            var cavalry = new List<SquadLoadout>();

            if (preset.squads != null)
            {
                for (int i = 0; i < preset.squads.Count; i++)
                {
                    SquadLoadout sl = preset.squads[i];
                    if (sl == null) continue;
                    if (sl.unitType == UnitType.Infantry) infantry.Add(sl);
                    else if (sl.unitType == UnitType.Archers) ranged.Add(sl);
                    else if (sl.unitType == UnitType.Cavalry) cavalry.Add(sl);
                }
            }

            float infX = isWest ? deployRect.xMax - 4.0f : deployRect.xMin + 4.0f;
            float rngX = isWest ? deployRect.xMin + 11.5f : deployRect.xMax - 11.5f;
            float cavX = isWest ? deployRect.xMax - 7.5f : deployRect.xMin + 7.5f;

            SpawnFormationColumn(infantry, faction, deployRect, infX, deployRect.yMin + 10f, deployRect.yMax - 10f, facingDeg);
            SpawnFormationColumn(ranged, faction, deployRect, rngX, deployRect.yMin + 12f, deployRect.yMax - 12f, facingDeg);
            SpawnFormationColumn(cavalry, faction, deployRect, cavX, deployRect.yMin + 4.5f, deployRect.yMax - 4.5f, facingDeg);
        }

        private void SpawnFormationColumn(List<SquadLoadout> list, Faction faction, Rect deployRect, float xPos, float minY, float maxY, float facingDeg)
        {
            int count = list.Count;
            if (count == 0) return;

            for (int i = 0; i < count; i++)
            {
                float y = count == 1 ? (minY + maxY) * 0.5f : Mathf.Lerp(maxY, minY, (float)i / (count - 1));
                Vector2 pos = SafeSpawn(new Vector2(xPos, y), deployRect);
                SpawnSquadFromLoadout(list[i], faction, pos, facingDeg);
            }
        }

        private Vector2 SafeSpawn(Vector2 desired, Rect deployZone)
        {
            if (Map == null) return desired;
            Vector2 open = Map.FindOpenGround(desired, 3.5f);
            open.x = Mathf.Clamp(open.x, deployZone.xMin + 1f, deployZone.xMax - 1f);
            open.y = Mathf.Clamp(open.y, deployZone.yMin + 1f, deployZone.yMax - 1f);
            return Map.ClampToMapAndPassable(open, desired);
        }

        private void SpawnCampaignArmies(Campaign.CampaignBattleContext ctx)
        {
            ArmyPreset playerPreset = ctx.playerPreset ?? (ActivePlayerPreset ?? PresetStore.GetDefaultPreset());
            ArmyPreset enemyPreset = ctx.enemyPreset ?? ArmyPresetStore.CreateBenchmarkEnemyPreset();

            if (Couriers != null)
            {
                Couriers.SetSpeedBonuses(ctx.playerCourierSpeedBonusPct, ctx.enemyCourierSpeedBonusPct);
            }

            // 1. Spawn Player army (West) with slot tracking and starting HP ratios
            Rect pRect = BattlefieldMap.PlayerDeployRect;
            float pCmdX = pRect.xMin + 7.5f;
            SquadLoadout pCmdLoadout = playerPreset.commander ?? EquipmentDatabase.CreateDefaultLoadout(UnitType.Commander, "Lord's Guard");
            Squad pCmd = SpawnSquadFromLoadout(pCmdLoadout, Faction.Player, SafeSpawn(new Vector2(pCmdX, pRect.center.y), pRect), 0f);
            _campaignPlayerCommanderId = pCmd.SquadId;
            pCmd.NobleCharId = ctx.playerCommanderCharId;
            ApplyStartingHpRatio(pCmd, ctx.playerCommanderHpRatio);

            var pInf = new List<(int idx, SquadLoadout sl)>();
            var pRng = new List<(int idx, SquadLoadout sl)>();
            var pCav = new List<(int idx, SquadLoadout sl)>();
            if (playerPreset.squads != null)
            {
                for (int i = 0; i < playerPreset.squads.Count; i++)
                {
                    SquadLoadout sl = playerPreset.squads[i];
                    if (sl == null) continue;
                    if (sl.unitType == UnitType.Infantry) pInf.Add((i, sl));
                    else if (sl.unitType == UnitType.Archers) pRng.Add((i, sl));
                    else if (sl.unitType == UnitType.Cavalry) pCav.Add((i, sl));
                    else pInf.Add((i, sl));
                }
            }

            bool isSiege = ctx.kind == Campaign.EncounterKind.SiegeAssault;
            bool isRiver = ctx.terrainConfig != null && (ctx.terrainConfig.riverMode != RiverMode.None || ctx.terrainConfig.localTerrain.hasLocalRiver);

            SpawnCampaignPlayerColumn(pInf, pRect, pRect.xMax - 4.0f, pRect.yMin + 10f, pRect.yMax - 10f, ctx.playerSquadHpRatios, ctx.playerSquadOriginBonuses, ctx.playerSquadRegiments, isSiege, isRiver);
            SpawnCampaignPlayerColumn(pRng, pRect, pRect.xMin + 11.5f, pRect.yMin + 12f, pRect.yMax - 12f, ctx.playerSquadHpRatios, ctx.playerSquadOriginBonuses, ctx.playerSquadRegiments, isSiege, isRiver);
            SpawnCampaignPlayerColumn(pCav, pRect, pRect.xMax - 7.5f, pRect.yMin + 4.5f, pRect.yMax - 4.5f, ctx.playerSquadHpRatios, ctx.playerSquadOriginBonuses, ctx.playerSquadRegiments, isSiege, isRiver);

            // 1b. Spawn War Companion children as named subordinate guard units near the commander
            if (ctx.playerCompanions != null)
            {
                for (int i = 0; i < ctx.playerCompanions.Count; i++)
                {
                    Campaign.CampaignCompanionUnit cu = ctx.playerCompanions[i];
                    if (cu == null || cu.loadout == null) continue;
                    float yOff = (i - (ctx.playerCompanions.Count - 1) * 0.5f) * 4.5f;
                    Vector2 cPos = SafeSpawn(new Vector2(pCmdX + 3.2f, pRect.center.y + yOff), pRect);
                    Squad cSquad = SpawnSquadFromLoadout(cu.loadout, Faction.Player, cPos, 0f);
                    if (cSquad != null)
                    {
                        cSquad.CompanionChildCharId = cu.charId;
                        cSquad.NobleCharId = cu.charId;
                    }
                }
            }

            // 2. Spawn Enemy army (East) adapted to tactical terrain with slot tracking and starting HP ratios
            Rect eRect = BattlefieldMap.EnemyDeployRect;
            TacticalMapAnalysis analysis = EnemyAI != null && EnemyAI.Analysis != null
                ? EnemyAI.Analysis
                : TacticalMapAnalysis.Analyze(Map);

            float eCmdY = analysis != null
                ? Mathf.Clamp(analysis.BestCommanderOverlook.y, eRect.yMin + 6f, eRect.yMax - 6f)
                : eRect.center.y;
            float eCmdX = eRect.xMax - 7.5f;
            SquadLoadout eCmdLoadout = enemyPreset.commander ?? EquipmentDatabase.CreateDefaultLoadout(UnitType.Commander, "Enemy Commander");
            Squad eCmd = SpawnSquadFromLoadout(eCmdLoadout, Faction.Enemy, SafeSpawn(new Vector2(eCmdX, eCmdY), eRect), 180f);
            _campaignEnemyCommanderId = eCmd.SquadId;
            eCmd.NobleCharId = ctx.enemyCommanderCharId;
            ApplyStartingHpRatio(eCmd, ctx.enemyCommanderHpRatio);

            var eInf = new List<(int idx, SquadLoadout sl)>();
            var eRng = new List<(int idx, SquadLoadout sl)>();
            var eCav = new List<(int idx, SquadLoadout sl)>();
            if (enemyPreset.squads != null)
            {
                for (int i = 0; i < enemyPreset.squads.Count; i++)
                {
                    SquadLoadout sl = enemyPreset.squads[i];
                    if (sl == null) continue;
                    if (sl.unitType == UnitType.Infantry) eInf.Add((i, sl));
                    else if (sl.unitType == UnitType.Archers) eRng.Add((i, sl));
                    else if (sl.unitType == UnitType.Cavalry) eCav.Add((i, sl));
                    else eInf.Add((i, sl));
                }
            }

            float flankY = analysis != null ? analysis.PreferredFlankY : BattlefieldMap.MapHeight * 0.78f;
            float objY = analysis != null ? Mathf.Clamp(analysis.PrimaryObjective.y, eRect.yMin + 8f, eRect.yMax - 8f) : BattlefieldMap.MapHeight * 0.5f;

            float eInfX = eRect.xMin + 4.0f;
            for (int i = 0; i < eInf.Count; i++)
            {
                float y;
                if (eInf.Count <= 3)
                {
                    if (eInf[i].sl.weapon == WeaponType.Polearm)
                        y = Mathf.Clamp(Mathf.Lerp(objY, flankY, 0.45f), eRect.yMin + 6f, eRect.yMax - 6f);
                    else if (i == 0)
                        y = Mathf.Clamp(objY + 5f, eRect.yMin + 6f, eRect.yMax - 6f);
                    else
                        y = Mathf.Clamp(objY - 6f * i, eRect.yMin + 6f, eRect.yMax - 6f);
                }
                else
                {
                    y = Mathf.Lerp(eRect.yMax - 8f, eRect.yMin + 8f, (float)i / (eInf.Count - 1));
                }

                Squad sq = SpawnSquadFromLoadout(eInf[i].sl, Faction.Enemy, SafeSpawn(new Vector2(eInfX, y), eRect), 180f);
                _campaignEnemySlotBySquadId[sq.SquadId] = eInf[i].idx;
                sq.ApplyOriginBonuses(GetOriginBonusOrDefault(ctx.enemySquadOriginBonuses, eInf[i].idx));
                sq.ApplyRegimentData(GetRegimentOrDefault(ctx.enemySquadRegiments, eInf[i].idx), isSiege, isRiver);
                ApplyStartingHpRatio(sq, GetRatioOrDefault(ctx.enemySquadHpRatios, eInf[i].idx));
            }

            float eRngX = eRect.xMax - 11.5f;
            float archerCenterY = analysis != null
                ? Mathf.Clamp(analysis.BestArcherHighGround.y, eRect.yMin + 8f, eRect.yMax - 8f)
                : BattlefieldMap.MapHeight * 0.5f;
            for (int i = 0; i < eRng.Count; i++)
            {
                float y = eRng.Count == 1
                    ? archerCenterY
                    : (eRng.Count == 2
                        ? Mathf.Clamp(archerCenterY + (i == 0 ? 5.5f : -5.5f), eRect.yMin + 5f, eRect.yMax - 5f)
                        : Mathf.Lerp(eRect.yMax - 10f, eRect.yMin + 10f, (float)i / (eRng.Count - 1)));
                Squad sq = SpawnSquadFromLoadout(eRng[i].sl, Faction.Enemy, SafeSpawn(new Vector2(eRngX, y), eRect), 180f);
                _campaignEnemySlotBySquadId[sq.SquadId] = eRng[i].idx;
                sq.ApplyOriginBonuses(GetOriginBonusOrDefault(ctx.enemySquadOriginBonuses, eRng[i].idx));
                sq.ApplyRegimentData(GetRegimentOrDefault(ctx.enemySquadRegiments, eRng[i].idx), isSiege, isRiver);
                ApplyStartingHpRatio(sq, GetRatioOrDefault(ctx.enemySquadHpRatios, eRng[i].idx));
            }

            float eCavX = eRect.xMin + 7.5f;
            for (int i = 0; i < eCav.Count; i++)
            {
                float y = eCav.Count == 1
                    ? Mathf.Clamp(flankY, eRect.yMin + 4f, eRect.yMax - 4f)
                    : (eCav.Count == 2
                        ? (i == 0
                            ? Mathf.Clamp(flankY, eRect.yMin + 4f, eRect.yMax - 4f)
                            : Mathf.Clamp(BattlefieldMap.MapHeight - flankY, eRect.yMin + 4f, eRect.yMax - 4f))
                        : Mathf.Lerp(eRect.yMax - 4.5f, eRect.yMin + 4.5f, (float)i / (eCav.Count - 1)));
                Squad sq = SpawnSquadFromLoadout(eCav[i].sl, Faction.Enemy, SafeSpawn(new Vector2(eCavX, y), eRect), 180f);
                _campaignEnemySlotBySquadId[sq.SquadId] = eCav[i].idx;
                sq.ApplyOriginBonuses(GetOriginBonusOrDefault(ctx.enemySquadOriginBonuses, eCav[i].idx));
                sq.ApplyRegimentData(GetRegimentOrDefault(ctx.enemySquadRegiments, eCav[i].idx), isSiege, isRiver);
                ApplyStartingHpRatio(sq, GetRatioOrDefault(ctx.enemySquadHpRatios, eCav[i].idx));
            }

            // 3. Apply fortification defense bonus to defending faction during SiegeAssault
            if (ctx.kind == Campaign.EncounterKind.SiegeAssault && ctx.defenderFortificationBonus > 0.001f)
            {
                Faction defenderFaction = ctx.playerIsAttacker ? Faction.Enemy : Faction.Player;
                float bonus = Mathf.Clamp(ctx.defenderFortificationBonus, 0f, 0.35f);
                for (int i = 0; i < Squads.Count; i++)
                {
                    Squad s = Squads[i];
                    if (s == null || s.Faction != defenderFaction || s.Archetype == null) continue;

                    s.Archetype.baseStrength *= (1f + bonus * 0.85f);
                    s.Archetype.meleeStrength *= (1f + bonus * 0.85f);
                    if (s.Archetype.attackRange > 0.1f)
                    {
                        s.Archetype.attackRange *= (1f + bonus * 0.30f);
                    }
                    if (s.Archetype.unitType == UnitType.Commander)
                    {
                        s.Archetype.commanderAuraOrgPerSec *= (1f + bonus * 1.20f);
                        s.Archetype.commanderAuraRadius *= (1f + bonus * 0.40f);
                    }
                }
            }
        }

        private void SpawnCampaignPlayerColumn(
            List<(int idx, SquadLoadout sl)> list,
            Rect deployRect,
            float xPos,
            float minY,
            float maxY,
            List<float> hpRatios,
            List<Campaign.SquadOriginBonuses> originBonuses,
            List<Campaign.SquadRegimentSnapshot> regiments,
            bool isSiege,
            bool isRiver)
        {
            int count = list.Count;
            if (count == 0) return;

            for (int i = 0; i < count; i++)
            {
                float y = count == 1 ? (minY + maxY) * 0.5f : Mathf.Lerp(maxY, minY, (float)i / (count - 1));
                Vector2 pos = SafeSpawn(new Vector2(xPos, y), deployRect);
                Squad sq = SpawnSquadFromLoadout(list[i].sl, Faction.Player, pos, 0f);
                _campaignPlayerSlotBySquadId[sq.SquadId] = list[i].idx;
                sq.ApplyOriginBonuses(GetOriginBonusOrDefault(originBonuses, list[i].idx));
                sq.ApplyRegimentData(GetRegimentOrDefault(regiments, list[i].idx), isSiege, isRiver);
                ApplyStartingHpRatio(sq, GetRatioOrDefault(hpRatios, list[i].idx));
            }
        }

        private static Campaign.SquadRegimentSnapshot GetRegimentOrDefault(List<Campaign.SquadRegimentSnapshot> regs, int index)
        {
            if (regs == null || index < 0 || index >= regs.Count) return null;
            return regs[index];
        }

        private static Campaign.SquadOriginBonuses GetOriginBonusOrDefault(List<Campaign.SquadOriginBonuses> bonuses, int index)
        {
            if (bonuses == null || index < 0 || index >= bonuses.Count) return default;
            return bonuses[index];
        }

        private static float GetRatioOrDefault(List<float> ratios, int index)
        {
            if (ratios == null || index < 0 || index >= ratios.Count) return 1f;
            return ratios[index];
        }

        private static void ApplyStartingHpRatio(Squad s, float hpRatio)
        {
            if (s == null) return;
            float clamped = Mathf.Clamp(hpRatio, 0.05f, 1f);
            float desired = s.Archetype.maxHP * clamped;
            float missing = s.CurrentHP - desired;
            if (missing > 0.01f)
            {
                s.ApplyDamage(missing, 0f, s.Position, allowRout: false);
            }
        }

        private Squad SpawnSquadFromLoadout(SquadLoadout loadout, Faction faction, Vector2 pos, float headingDeg)
        {
            Squad s = new Squad(_nextSquadId++, faction, loadout, pos, headingDeg);
            RegisterSquadAndViews(s);
            return s;
        }

        private void RegisterSquadAndViews(Squad s)
        {
            Squads.Add(s);

            GameObject viewObj = new GameObject($"SquadView_{s.SquadId}_{s.SquadName}");
            viewObj.transform.SetParent(_unitsContainer, false);
            SquadView sv = viewObj.AddComponent<SquadView>();
            sv.Initialize(s);
            _squadViews[s.SquadId] = sv;

            GameObject ghostObj = new GameObject($"GhostView_{s.SquadId}_{s.SquadName}");
            ghostObj.transform.SetParent(_ghostsContainer, false);
            GhostMarkerView gv = ghostObj.AddComponent<GhostMarkerView>();
            gv.Initialize(s.SquadId, s.Faction, s.Archetype.unitType);
            _ghostViews[s.SquadId] = gv;
        }

        private void UnregisterSquadAndViews(Squad s)
        {
            if (s == null) return;
            SelectedSquads.Remove(s);
            Squads.Remove(s);

            if (_squadViews.TryGetValue(s.SquadId, out SquadView sv))
            {
                if (sv != null) Destroy(sv.gameObject);
                _squadViews.Remove(s.SquadId);
            }
            if (_ghostViews.TryGetValue(s.SquadId, out GhostMarkerView gv))
            {
                if (gv != null) Destroy(gv.gameObject);
                _ghostViews.Remove(s.SquadId);
            }

            PlayerIntel?.FriendlyReports.Remove(s.SquadId);
            PlayerIntel?.ClearAllPendingForSquad(s.SquadId);
        }

        private void CreateDeployZoneOverlay()
        {
            _deployZoneOverlay = new GameObject("DeploymentZoneOverlay");
            _deployZoneOverlay.transform.SetParent(transform, false);

            Rect r = BattlefieldMap.PlayerDeployRect;
            Vector3 center = new Vector3(r.center.x, r.center.y, 0.4f);

            GameObject fill = new GameObject("Fill");
            fill.transform.SetParent(_deployZoneOverlay.transform, false);
            fill.transform.position = center;
            fill.transform.localScale = new Vector3(r.width, r.height, 1f);
            SpriteRenderer fillSr = fill.AddComponent<SpriteRenderer>();
            fillSr.sprite = ProceduralArt.GetWhitePixel();
            fillSr.color = new Color(0.20f, 0.45f, 0.72f, 0.12f);
            fillSr.sortingOrder = -2;

            GameObject border = new GameObject("Border");
            border.transform.SetParent(_deployZoneOverlay.transform, false);
            border.transform.position = center;
            border.transform.localScale = new Vector3(r.width, r.height * 0.5f, 1f);
            SpriteRenderer borderSr = border.AddComponent<SpriteRenderer>();
            borderSr.sprite = ProceduralArt.GetSelectionFrameSprite();
            borderSr.color = new Color(0.22f, 0.55f, 0.88f, 0.75f);
            borderSr.sortingOrder = -1;
        }

    }
}
