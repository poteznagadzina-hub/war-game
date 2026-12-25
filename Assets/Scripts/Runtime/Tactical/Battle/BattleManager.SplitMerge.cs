using System.Collections.Generic;
using UnityEngine;

namespace WarGame
{
    public partial class BattleManager
    {
        public bool CanSplitSquad(Squad s, out string reason)
        {
            if (Skills == null || Skills.GetMaxSplitGeneration() <= 0)
            {
                reason = "Unlock Unit Splitting in the Skill Tree.";
                return false;
            }
            if (s == null || s.Faction != Faction.Player || !s.IsAlive)
            {
                reason = "Select an active friendly squad.";
                return false;
            }
            if (s.Archetype.unitType == UnitType.Commander)
            {
                reason = "Commander squad cannot split.";
                return false;
            }
            if (s.State == SquadState.Routing || s.IsInMelee)
            {
                reason = "Cannot split while routing or engaged in melee.";
                return false;
            }
            if (s.CurrentHP < s.Archetype.maxHP * 0.40f)
            {
                reason = "Requires >= 40% HP to split.";
                return false;
            }
            if (s.SplitGeneration >= Skills.GetMaxSplitGeneration())
            {
                reason = Skills.Profile.unitSplittingLv < 2
                    ? "Max splits reached (Lv 2 allows 2nd split)."
                    : "Detachment cannot split further.";
                return false;
            }
            reason = null;
            return true;
        }

        public void RequestSplitSelectedSquads()
        {
            if (Phase != BattlePhase.Deployment && Phase != BattlePhase.Battle) return;
            if (SelectedSquads.Count == 0) return;

            if (Skills == null || Skills.GetMaxSplitGeneration() <= 0)
            {
                LogDispatch("Unit Splitting is not unlocked in the Skill Tree.", new Color(0.95f, 0.72f, 0.42f));
                return;
            }

            var snapshot = new List<Squad>(SelectedSquads);
            Squad playerCmd = GetCommander(Faction.Player);
            bool cmdAlive = playerCmd != null && playerCmd.IsAlive && playerCmd.State != SquadState.Routing;

            for (int i = 0; i < snapshot.Count; i++)
            {
                Squad s = snapshot[i];
                if (!CanSplitSquad(s, out string reason))
                {
                    if (snapshot.Count == 1)
                        LogDispatch(reason, new Color(0.95f, 0.72f, 0.42f));
                    continue;
                }

                if (Phase == BattlePhase.Deployment)
                {
                    ExecuteSplitSquad(s);
                }
                else
                {
                    if (!cmdAlive)
                    {
                        LogDispatch("Cannot dispatch split courier — Commander incapacitated!", new Color(0.95f, 0.38f, 0.32f));
                        return;
                    }
                    SquadOrder splitOrder = new SquadOrder
                    {
                        orderId = Couriers.AllocateOrderId(),
                        orderType = SquadOrderType.Split,
                        destination = s.Position,
                        stance = s.ActiveStance,
                        targetEnemyId = -1
                    };
                    Couriers.DispatchOrder(Faction.Player, playerCmd, s, splitOrder, this);
                }
            }
        }

        public Squad ExecuteSplitSquad(Squad parent)
        {
            if (parent == null || !parent.IsAlive || parent.State == SquadState.Routing || parent.IsInMelee)
                return null;
            if (parent.CurrentHP < parent.Archetype.maxHP * 0.35f)
                return null;
            int maxGen = Skills != null ? Skills.GetMaxSplitGeneration() : 1;
            if (parent.SplitGeneration >= maxGen)
                return null;

            bool wasSelected = SelectedSquads.Contains(parent);
            float orgPenalty = Skills != null ? Skills.GetSplitOrgPenalty() : 10f;
            DetachmentStatResult dStats = SkillTreeStore.ComputeDetachmentStats(
                parent.Archetype.maxHP, parent.CurrentHP, parent.CurrentOrg,
                parent.Stats.baseStrength, parent.Stats.meleeStrength,
                parent.Archetype.width, parent.Archetype.depth, parent.Archetype.turnSpeedDeg,
                orgPenalty);

            int newGen = parent.SplitGeneration + 1;
            float newScale = parent.SizeScale * 0.5f;
            string prefix = string.IsNullOrEmpty(parent.SplitLineage)
                ? $"G{_nextSplitGroupId++}."
                : parent.SplitLineage;
            string linA = prefix + "A";
            string linB = prefix + "B";

            string baseName = parent.SquadName;
            string nameA = baseName + " A";
            string nameB = baseName + " B";

            float rad = parent.HeadingDeg * Mathf.Deg2Rad;
            Vector2 side = new Vector2(-Mathf.Sin(rad), Mathf.Cos(rad));
            float sep = Mathf.Max(1.9f, dStats.width * 0.65f);

            Vector2 posA = parent.Position + side * sep;
            Vector2 posB = parent.Position - side * sep;
            if (Phase == BattlePhase.Deployment)
            {
                Rect r = BattlefieldMap.PlayerDeployRect;
                posA = new Vector2(Mathf.Clamp(posA.x, r.xMin + 1.5f, r.xMax - 1.5f), Mathf.Clamp(posA.y, r.yMin + 1.5f, r.yMax - 1.5f));
                posB = new Vector2(Mathf.Clamp(posB.x, r.xMin + 1.5f, r.xMax - 1.5f), Mathf.Clamp(posB.y, r.yMin + 1.5f, r.yMax - 1.5f));
            }
            if (Map != null)
            {
                posA = Map.ClampToMapAndPassable(posA, parent.Position);
                posB = Map.ClampToMapAndPassable(posB, parent.Position);
            }

            Squad childA = new Squad(_nextSquadId++, nameA, parent, dStats, posA, parent.HeadingDeg, newGen, linA, newScale);
            Squad childB = new Squad(_nextSquadId++, nameB, parent, dStats, posB, parent.HeadingDeg, newGen, linB, newScale);
            childA.TransferSplitCombatStats(parent.BattleKills, parent.BattleDamageDealt);

            UnregisterSquadAndViews(parent);
            RegisterSquadAndViews(childA);
            RegisterSquadAndViews(childB);

            if (_campaignPlayerSlotBySquadId.TryGetValue(parent.SquadId, out int pSplitSlot))
            {
                _campaignPlayerSlotBySquadId.Remove(parent.SquadId);
                _campaignPlayerSlotBySquadId[childA.SquadId] = pSplitSlot;
                _campaignPlayerSlotBySquadId[childB.SquadId] = pSplitSlot;
            }
            else if (_campaignEnemySlotBySquadId.TryGetValue(parent.SquadId, out int eSplitSlot))
            {
                _campaignEnemySlotBySquadId.Remove(parent.SquadId);
                _campaignEnemySlotBySquadId[childA.SquadId] = eSplitSlot;
                _campaignEnemySlotBySquadId[childB.SquadId] = eSplitSlot;
            }

            if (wasSelected)
            {
                SelectedSquads.Add(childA);
                SelectedSquads.Add(childB);
            }

            if (Phase == BattlePhase.Deployment)
            {
                PlayerIntel.SeedInitialDeployment(Squads, BattleTime);
            }
            else
            {
                PlayerIntel.FriendlyReports[childA.SquadId] = childA.CreateReport(BattleTime, IsInPlayerCommanderLoS(childA.Position));
                PlayerIntel.FriendlyReports[childB.SquadId] = childB.CreateReport(BattleTime, IsInPlayerCommanderLoS(childB.Position));
            }

            LogDispatch($"{baseName} split into {nameA} and {nameB}!", new Color(0.95f, 0.85f, 0.55f));
            Audio?.PlayHorn();
            return childA;
        }

        public bool TryFindMergePair(List<Squad> selected, out Squad a, out Squad b, out string reason)
        {
            a = null;
            b = null;
            if (Skills == null || !Skills.CanMergeSquads)
            {
                reason = "Requires Unit Splitting Lv 2.";
                return false;
            }
            if (selected == null || selected.Count == 0)
            {
                reason = "Select detachment(s) to merge.";
                return false;
            }

            if (selected.Count >= 2)
            {
                for (int i = 0; i < selected.Count; i++)
                {
                    for (int j = i + 1; j < selected.Count; j++)
                    {
                        if (Squad.AreMergeSisters(selected[i], selected[j]) &&
                            selected[i].IsAlive && selected[j].IsAlive &&
                            selected[i].State != SquadState.Routing && selected[j].State != SquadState.Routing &&
                            !selected[i].IsInMelee && !selected[j].IsInMelee)
                        {
                            a = selected[i];
                            b = selected[j];
                            reason = null;
                            return true;
                        }
                    }
                }
                reason = "Selected units are not eligible sister detachments.";
                return false;
            }

            Squad s = selected[0];
            if (s != null && s.IsAlive && s.SplitGeneration > 0 && s.State != SquadState.Routing && !s.IsInMelee)
            {
                Squad bestPartner = null;
                float bestDist = 18f;
                for (int i = 0; i < Squads.Count; i++)
                {
                    Squad cand = Squads[i];
                    if (Squad.AreMergeSisters(s, cand) && cand.IsAlive &&
                        cand.State != SquadState.Routing && !cand.IsInMelee)
                    {
                        float d = Vector2.Distance(s.Position, cand.Position);
                        if (d < bestDist)
                        {
                            bestDist = d;
                            bestPartner = cand;
                        }
                    }
                }
                if (bestPartner != null)
                {
                    a = s;
                    b = bestPartner;
                    reason = null;
                    return true;
                }
            }

            reason = "No matching sister detachment within 18u.";
            return false;
        }

        public void RequestMergeSelectedSquads()
        {
            if (Phase != BattlePhase.Deployment && Phase != BattlePhase.Battle) return;
            if (!TryFindMergePair(SelectedSquads, out Squad a, out Squad b, out string reason))
            {
                if (!string.IsNullOrEmpty(reason) && SelectedSquads.Count > 0)
                    LogDispatch(reason, new Color(0.95f, 0.72f, 0.42f));
                return;
            }

            if (Phase == BattlePhase.Deployment)
            {
                ExecuteMergeSquads(a, b);
                return;
            }

            Squad playerCmd = GetCommander(Faction.Player);
            if (playerCmd == null || !playerCmd.IsAlive || playerCmd.State == SquadState.Routing)
            {
                LogDispatch("Cannot dispatch merge couriers — Commander incapacitated!", new Color(0.95f, 0.38f, 0.32f));
                return;
            }

            Vector2 midpoint = Map != null ? Map.ClampToMapAndPassable((a.Position + b.Position) * 0.5f, a.Position) : (a.Position + b.Position) * 0.5f;
            Couriers.DispatchOrder(Faction.Player, playerCmd, a, new SquadOrder
            {
                orderId = Couriers.AllocateOrderId(),
                orderType = SquadOrderType.Merge,
                mergePartnerId = b.SquadId,
                destination = midpoint,
                stance = OrderStance.Hold,
                targetEnemyId = -1
            }, this);
            Couriers.DispatchOrder(Faction.Player, playerCmd, b, new SquadOrder
            {
                orderId = Couriers.AllocateOrderId(),
                orderType = SquadOrderType.Merge,
                mergePartnerId = a.SquadId,
                destination = midpoint,
                stance = OrderStance.Hold,
                targetEnemyId = -1
            }, this);
        }

        public Squad BeginOrCompleteMerge(Squad squad, int partnerId)
        {
            Squad partner = FindSquad(partnerId);
            if (squad == null || partner == null || !Squad.AreMergeSisters(squad, partner) ||
                !squad.IsAlive || !partner.IsAlive ||
                squad.State == SquadState.Routing || partner.State == SquadState.Routing ||
                squad.IsInMelee || partner.IsInMelee)
            {
                if (squad != null) squad.PendingMergePartnerId = -1;
                return squad;
            }

            if (Vector2.Distance(squad.Position, partner.Position) <= 4.2f)
            {
                return ExecuteMergeSquads(squad, partner);
            }

            squad.PendingMergePartnerId = partnerId;
            squad.ApplyOrder(new SquadOrder
            {
                orderId = Couriers.AllocateOrderId(),
                orderType = SquadOrderType.Merge,
                mergePartnerId = partnerId,
                destination = partner.Position,
                stance = OrderStance.Hold,
                targetEnemyId = -1
            }, Map);
            return squad;
        }

        private void TickPendingMerges()
        {
            for (int i = 0; i < Squads.Count; i++)
            {
                Squad a = Squads[i];
                if (a == null || !a.IsAlive || a.PendingMergePartnerId < 0) continue;
                Squad b = FindSquad(a.PendingMergePartnerId);
                if (b == null || !b.IsAlive || b.State == SquadState.Routing || b.IsInMelee ||
                    a.State == SquadState.Routing || a.IsInMelee || !Squad.AreMergeSisters(a, b))
                {
                    a.PendingMergePartnerId = -1;
                    continue;
                }

                if (Vector2.Distance(a.Position, b.Position) <= 4.2f)
                {
                    ExecuteMergeSquads(a, b);
                    return;
                }
            }
        }

        public Squad ExecuteMergeSquads(Squad a, Squad b)
        {
            if (a == null || b == null || !Squad.AreMergeSisters(a, b)) return null;

            bool selectMerged = SelectedSquads.Contains(a) || SelectedSquads.Contains(b);
            Vector2 mid = (a.Position + b.Position) * 0.5f;
            if (Map != null) mid = Map.ClampToMapAndPassable(mid, a.Position);

            int mergedGen = Mathf.Max(0, a.SplitGeneration - 1);
            string mergedLineage = mergedGen > 0 && a.SplitLineage.Length > 1
                ? a.SplitLineage.Substring(0, a.SplitLineage.Length - 1)
                : "";
            float mergedScale = Mathf.Min(1f, a.SizeScale + b.SizeScale);

            string cleanName = a.SquadName;
            if (cleanName.EndsWith(" A") || cleanName.EndsWith(" B"))
                cleanName = cleanName.Substring(0, cleanName.Length - 2);

            Squad reunited = new Squad(_nextSquadId++, cleanName, a, b, mid, a.HeadingDeg, mergedGen, mergedLineage, mergedScale);

            UnregisterSquadAndViews(a);
            UnregisterSquadAndViews(b);
            RegisterSquadAndViews(reunited);

            if (_campaignPlayerSlotBySquadId.TryGetValue(a.SquadId, out int pMergeSlot))
            {
                _campaignPlayerSlotBySquadId.Remove(a.SquadId);
                _campaignPlayerSlotBySquadId.Remove(b.SquadId);
                _campaignPlayerSlotBySquadId[reunited.SquadId] = pMergeSlot;
            }
            else if (_campaignEnemySlotBySquadId.TryGetValue(a.SquadId, out int eMergeSlot))
            {
                _campaignEnemySlotBySquadId.Remove(a.SquadId);
                _campaignEnemySlotBySquadId.Remove(b.SquadId);
                _campaignEnemySlotBySquadId[reunited.SquadId] = eMergeSlot;
            }

            if (selectMerged)
            {
                SelectedSquads.Add(reunited);
            }

            if (Phase == BattlePhase.Deployment)
            {
                PlayerIntel.SeedInitialDeployment(Squads, BattleTime);
            }
            else
            {
                PlayerIntel.FriendlyReports[reunited.SquadId] = reunited.CreateReport(BattleTime, IsInPlayerCommanderLoS(reunited.Position));
            }

            LogDispatch($"Detachments reunited as {reunited.SquadName}!", new Color(0.65f, 0.92f, 0.65f));
            Audio?.PlayHorn();
            return reunited;
        }

    }
}
