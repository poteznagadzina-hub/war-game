using System.Collections.Generic;
using UnityEngine;

namespace WarGame
{
    public partial class BattleManager
    {
        public void OnSquadRouted(Squad s)
        {
            if (s.Faction == Faction.Player)
            {
                if (s.InOwnCommanderLoS || s.Archetype.unitType == UnitType.Commander)
                {
                    LogDispatch($"WARNING: {s.SquadName} has broken and is routing!", new Color(0.95f, 0.40f, 0.30f));
                    Audio?.PlayRoutAlert();
                }
                else
                {
                    s.TrySendUrgentReport(this, $"URGENT: {s.SquadName} has broken and is routing!");
                }
            }
            else if (s.InOwnCommanderLoS || IsInPlayerCommanderLoS(s.Position))
            {
                LogDispatch($"{s.SquadName} has broken and routed!", new Color(0.60f, 0.92f, 0.55f));
            }
        }

        public void OnSquadDestroyed(Squad s)
        {
            if (s.Faction == Faction.Player && IsInPlayerCommanderLoS(s.Position))
            {
                LogDispatch($"LOST: {s.SquadName} has been destroyed!", new Color(0.95f, 0.28f, 0.28f));
            }
            else if (s.Faction == Faction.Enemy && IsInPlayerCommanderLoS(s.Position))
            {
                LogDispatch($"{s.SquadName} has been annihilated!", new Color(0.60f, 0.95f, 0.55f));
            }
        }

        public void OnSquadRallied(Squad s)
        {
            if (s.Faction == Faction.Player && IsInPlayerCommanderLoS(s.Position))
            {
                LogDispatch($"{s.SquadName} has rallied and reformed!", new Color(0.65f, 0.90f, 0.95f));
            }
        }

        private void CheckCommanderLoss()
        {
            Squad playerCmd = GetCommander(Faction.Player);
            if (!_playerCommanderShocked && (playerCmd == null || !playerCmd.IsAlive || playerCmd.State == SquadState.Routing))
            {
                _playerCommanderShocked = true;
                for (int i = 0; i < Squads.Count; i++)
                {
                    if (Squads[i].Faction == Faction.Player && Squads[i].SquadId != playerCmd?.SquadId)
                        Squads[i].ApplyCommanderLostShock();
                }
                LogDispatch("CRITICAL: Your Commander has fallen/routed! Army morale shaken & couriers halted!", new Color(1f, 0.30f, 0.25f));
                Audio?.PlayRoutAlert();
            }

            Squad enemyCmd = GetCommander(Faction.Enemy);
            if (!_enemyCommanderShocked && (enemyCmd == null || !enemyCmd.IsAlive || enemyCmd.State == SquadState.Routing))
            {
                _enemyCommanderShocked = true;
                for (int i = 0; i < Squads.Count; i++)
                {
                    if (Squads[i].Faction == Faction.Enemy && Squads[i].SquadId != enemyCmd?.SquadId)
                        Squads[i].ApplyCommanderLostShock();
                }
                if (enemyCmd != null && IsInPlayerCommanderLoS(enemyCmd.Position))
                {
                    LogDispatch("Enemy Commander has fallen/routed! Their command is in chaos!", new Color(0.55f, 0.96f, 0.55f));
                }
            }
        }

        private void CheckVictoryCondition()
        {
            int playerCombatActive = CountActiveCombatSquads(Faction.Player);
            int enemyCombatActive = CountActiveCombatSquads(Faction.Enemy);

            if (enemyCombatActive == 0)
            {
                Phase = BattlePhase.Victory;
                RevealAll = true;
                IsPaused = true;
                ShowAutoPauseBanner = false;
                if (!_battleOutcomeRewarded && Skills != null)
                {
                    _battleOutcomeRewarded = true;
                    LastBattlePointsAwarded = IsCampaignBattle
                        ? SkillTreeStore.PointsPerVictory
                        : Skills.AwardBattleOutcome(true);
                }
                RefreshIntelFromCommanders();
                Audio?.PlayHorn();
                Audio?.SetMusicPhase(BattlePhase.Victory);
                LogDispatch($"VICTORY! +{LastBattlePointsAwarded} Skill Points earned!", new Color(0.55f, 0.98f, 0.55f));
            }
            else if (playerCombatActive == 0)
            {
                int escapedPlayer = CountEscapedCombatSquads(Faction.Player);
                int totalPlayer = CountTotalCombatSquads(Faction.Player);
                LastBattleWasRetreat = TacticalDisciplineRules.EvaluateWithdrawalOutcome(totalPlayer, escapedPlayer, playerCombatActive);
                Phase = BattlePhase.Defeat;
                RevealAll = true;
                IsPaused = true;
                ShowAutoPauseBanner = false;
                if (!_battleOutcomeRewarded && Skills != null)
                {
                    _battleOutcomeRewarded = true;
                    LastBattlePointsAwarded = IsCampaignBattle
                        ? SkillTreeStore.PointsPerDefeat
                        : Skills.AwardBattleOutcome(false);
                }
                RefreshIntelFromCommanders();
                Audio?.PlayRoutAlert();
                Audio?.SetMusicPhase(BattlePhase.Defeat);
                LogDispatch(LastBattleWasRetreat
                    ? $"RETREAT — Remaining squads withdrew safely ({escapedPlayer}/{totalPlayer}). +{LastBattlePointsAwarded} Skill Point."
                    : $"DEFEAT — +{LastBattlePointsAwarded} Skill Point earned from battle.",
                    LastBattleWasRetreat ? new Color(0.95f, 0.80f, 0.38f) : new Color(0.98f, 0.35f, 0.35f));
            }
        }

        public float ComputeLiveArmyPower(Faction faction)
        {
            float total = 0f;
            for (int i = 0; i < Squads.Count; i++)
            {
                Squad s = Squads[i];
                if (s == null || s.Faction != faction || !s.IsAlive || s.State == SquadState.Routing || s.HasEscapedBorder)
                    continue;
                float hpRatio = Mathf.Clamp01(s.CurrentHP / Mathf.Max(1f, s.Archetype.maxHP));
                float orgRatio = Mathf.Clamp01(s.CurrentOrg / Mathf.Max(1f, s.Archetype.maxOrg));
                float unitBase = s.Archetype.maxHP * 0.45f + s.Archetype.baseStrength * 3.0f + s.Stats.armor * 0.65f;
                float weight = s.Archetype.unitType == UnitType.Commander ? 0.55f : 1.0f;
                total += unitBase * (0.25f + 0.75f * hpRatio) * (0.60f + 0.40f * orgRatio) * weight;
            }
            return Mathf.Max(0f, total);
        }

        public int CountActiveCombatSquads(Faction faction)
        {
            int count = 0;
            for (int i = 0; i < Squads.Count; i++)
            {
                Squad s = Squads[i];
                if (s.Faction == faction && s.Archetype.unitType != UnitType.Commander &&
                    s.IsAlive && s.State != SquadState.Routing && !s.HasEscapedBorder)
                {
                    count++;
                }
            }
            return count;
        }

        public int CountEscapedCombatSquads(Faction faction)
        {
            int count = 0;
            for (int i = 0; i < Squads.Count; i++)
            {
                Squad s = Squads[i];
                if (s != null && s.Faction == faction && s.Archetype.unitType != UnitType.Commander &&
                    s.IsAlive && s.HasEscapedBorder)
                {
                    count++;
                }
            }
            return count;
        }

        public void SetSquadPlacementInvalid(int squadId, bool invalid)
        {
            if (_squadViews.TryGetValue(squadId, out SquadView sv) && sv != null)
            {
                sv.IsPlacementInvalid = invalid;
            }
        }

        public int CountTotalCombatSquads(Faction faction)
        {
            int count = 0;
            for (int i = 0; i < Squads.Count; i++)
            {
                if (Squads[i].Faction == faction && Squads[i].Archetype.unitType != UnitType.Commander)
                    count++;
            }
            return count;
        }

        public Squad GetCommander(Faction faction)
        {
            for (int i = 0; i < Squads.Count; i++)
            {
                if (Squads[i].Faction == faction && Squads[i].Archetype.unitType == UnitType.Commander)
                    return Squads[i];
            }
            return null;
        }

        public Squad FindSquad(int id)
        {
            for (int i = 0; i < Squads.Count; i++)
            {
                if (Squads[i].SquadId == id) return Squads[i];
            }
            return null;
        }

        public FactionIntel GetIntel(Faction f) => f == Faction.Player ? PlayerIntel : EnemyIntel;

        public bool IsInPlayerCommanderLoS(Vector2 pos)
        {
            if (RevealAll) return true;
            Squad cmd = GetCommander(Faction.Player);
            if (cmd == null || !cmd.IsAlive) return false;
            return Map.HasLineOfSight(cmd.Position, pos, cmd.GetEffectiveVisionRange(Map));
        }

        public void SelectSingleSquad(Squad s)
        {
            SelectedSquads.Clear();
            if (s != null && s.Faction == Faction.Player)
            {
                SelectedSquads.Add(s);
            }
        }

        public void ToggleSelectSquad(Squad s)
        {
            if (s == null || s.Faction != Faction.Player) return;
            if (SelectedSquads.Contains(s))
                SelectedSquads.Remove(s);
            else
                SelectedSquads.Add(s);
        }

        public void LogDispatch(string text, Color color)
        {
            DispatchLog.Insert(0, new DispatchMessage
            {
                battleTime = BattleTime,
                text = text,
                color = color
            });
            if (DispatchLog.Count > 50)
            {
                DispatchLog.RemoveAt(DispatchLog.Count - 1);
            }
        }

        private void RefreshVisuals()
        {
            for (int i = 0; i < Squads.Count; i++)
            {
                Squad s = Squads[i];
                bool isSelected = SelectedSquads.Contains(s);
                bool liveVisible = Phase == BattlePhase.Deployment
                    ? s.Faction == Faction.Player
                    : RevealAll || IsSquadLiveVisibleToPlayer(s);

                if (_squadViews.TryGetValue(s.SquadId, out SquadView sv) && sv != null)
                {
                    sv.Refresh(s, liveVisible, isSelected, this);
                }

                if (_ghostViews.TryGetValue(s.SquadId, out GhostMarkerView gv) && gv != null)
                {
                    SquadReport rep = GetPlayerReportFor(s);
                    bool showGhost = Phase == BattlePhase.Battle && !liveVisible && rep != null;
                    gv.Refresh(rep, showGhost, isSelected, BattleTime);
                }
            }
        }

        private bool IsSquadLiveVisibleToPlayer(Squad s)
        {
            if (!s.IsAlive) return false;
            var dict = s.Faction == Faction.Player ? PlayerIntel.FriendlyReports : PlayerIntel.EnemyReports;
            return dict.TryGetValue(s.SquadId, out SquadReport rep) && rep.isLiveVisible;
        }

        private SquadReport GetPlayerReportFor(Squad s)
        {
            var dict = s.Faction == Faction.Player ? PlayerIntel.FriendlyReports : PlayerIntel.EnemyReports;
            return dict.TryGetValue(s.SquadId, out SquadReport rep) ? rep : null;
        }
    }
}
