using System.Collections.Generic;

namespace WarGame
{
    /// <summary>
    /// Tracks a faction's Commander-only battlefield awareness: live Commander LoS,
    /// last-known ghost reports from returning couriers, and pending outgoing orders.
    /// </summary>
    public class FactionIntel
    {
        public Faction Owner { get; }
        public readonly Dictionary<int, SquadReport> FriendlyReports = new Dictionary<int, SquadReport>();
        public readonly Dictionary<int, SquadReport> EnemyReports = new Dictionary<int, SquadReport>();
        public readonly Dictionary<int, PendingOrderInfo> PendingOrders = new Dictionary<int, PendingOrderInfo>();

        public FactionIntel(Faction owner)
        {
            Owner = owner;
        }

        public void SeedInitialDeployment(List<Squad> allSquads, float battleTime)
        {
            FriendlyReports.Clear();
            EnemyReports.Clear();
            PendingOrders.Clear();

            for (int i = 0; i < allSquads.Count; i++)
            {
                Squad s = allSquads[i];
                if (s.Faction == Owner)
                {
                    FriendlyReports[s.SquadId] = s.CreateReport(battleTime, true);
                }
            }
        }

        public void RefreshFromCommanderLoS(Squad commander, List<Squad> allSquads, BattlefieldMap map, float battleTime, bool revealAll)
        {
            bool commanderCanSee = commander != null && commander.IsAlive;
            float vision = commanderCanSee ? commander.GetEffectiveVisionRange(map) : 0f;

            for (int i = 0; i < allSquads.Count; i++)
            {
                Squad s = allSquads[i];
                bool visible = revealAll ||
                               (s.Faction == Owner && s.SquadId == commander?.SquadId && s.IsAlive) ||
                               (commanderCanSee && map.HasLineOfSight(commander.Position, s.Position, vision));

                if (s.Faction == Owner)
                {
                    s.InOwnCommanderLoS = visible;
                }

                var dict = s.Faction == Owner ? FriendlyReports : EnemyReports;
                if (visible)
                {
                    dict[s.SquadId] = s.CreateReport(battleTime, true);
                }
                else if (dict.TryGetValue(s.SquadId, out SquadReport existing))
                {
                    existing.isLiveVisible = false;
                }
            }
        }

        public void MergeReportBundle(List<SquadReport> bundle, float battleTime)
        {
            if (bundle == null) return;
            for (int i = 0; i < bundle.Count; i++)
            {
                SquadReport r = bundle[i];
                var dict = r.faction == Owner ? FriendlyReports : EnemyReports;

                if (dict.TryGetValue(r.squadId, out SquadReport existing))
                {
                    if (existing.isLiveVisible) continue;
                    if (r.timestamp >= existing.timestamp)
                    {
                        SquadReport copy = r.Clone();
                        copy.isLiveVisible = false;
                        dict[r.squadId] = copy;
                    }
                }
                else
                {
                    SquadReport copy = r.Clone();
                    copy.isLiveVisible = false;
                    dict[r.squadId] = copy;
                }
            }
        }

        public void RegisterPendingOrder(int squadId, SquadOrder order, float battleTime, float estimatedArrival)
        {
            PendingOrders[squadId] = new PendingOrderInfo
            {
                orderId = order.orderId,
                targetSquadId = squadId,
                order = order,
                dispatchedAt = battleTime,
                estimatedArrivalTime = estimatedArrival,
                timedOut = false
            };
        }

        public void ClearPendingOrder(int squadId, int orderId)
        {
            if (PendingOrders.TryGetValue(squadId, out PendingOrderInfo info) && info.orderId == orderId)
            {
                PendingOrders.Remove(squadId);
            }
        }

        public void ClearAllPendingForSquad(int squadId)
        {
            PendingOrders.Remove(squadId);
        }
    }
}
