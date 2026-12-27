using System.Collections.Generic;
using UnityEngine;

namespace WarGame
{
    public partial class BattleManager
    {
        public void StartBattle()
        {
            if (Phase != BattlePhase.Deployment) return;
            Phase = BattlePhase.Battle;

            bool autoPause = GameSettingsStore.Current.autoPauseBattleStart;
            IsPaused = autoPause;
            ShowAutoPauseBanner = autoPause;
            if (_deployZoneOverlay != null) _deployZoneOverlay.SetActive(false);

            PlayerIntel.SeedInitialDeployment(Squads, 0f);
            EnemyIntel.SeedInitialDeployment(Squads, 0f);
            RefreshIntelFromCommanders();

            Audio?.PlayHorn();
            Audio?.SetMusicPhase(BattlePhase.Battle);
            LogDispatch(autoPause
                ? "Battle ready (paused) — inspect terrain, issue opening orders, then press [Space] to begin."
                : "Battle commenced! Dispatch couriers to command distant squads.",
                new Color(0.98f, 0.86f, 0.45f));
        }

        public void DismissAutoPauseBannerAndResume()
        {
            ShowAutoPauseBanner = false;
            IsPaused = false;
        }

        public void ToggleBattlePause()
        {
            if (Phase != BattlePhase.Battle) return;
            if (ShowAutoPauseBanner)
            {
                DismissAutoPauseBannerAndResume();
                return;
            }
            IsPaused = !IsPaused;
        }

        private void Update()
        {
            if (Phase == BattlePhase.CampaignSetup || Phase == BattlePhase.CampaignMap)
                return;

            if (Phase == BattlePhase.Battle && !IsPaused)
            {
                float dt = Mathf.Min(Time.deltaTime, 0.05f) * TimeScale;
                BattleTime += dt;

                RefreshIntelFromCommanders();

                for (int i = 0; i < Squads.Count; i++)
                {
                    Squads[i].TickSimulation(dt, this);
                }

                Couriers.Tick(dt, this);
                TickPendingMerges();
                EnemyAI.Tick(dt, this);
                UpdateArrows(dt);
                CheckCommanderLoss();
                CheckVictoryCondition();
            }
            else
            {
                if (Phase == BattlePhase.Deployment)
                {
                    PlayerIntel.SeedInitialDeployment(Squads, 0f);
                }
                UpdateArrows(0f);
            }

            RefreshVisuals();
        }

        private void RefreshIntelFromCommanders()
        {
            PlayerIntel.RefreshFromCommanderLoS(GetCommander(Faction.Player), Squads, Map, BattleTime, RevealAll);
            EnemyIntel.RefreshFromCommanderLoS(GetCommander(Faction.Enemy), Squads, Map, BattleTime, false);
        }

        private void UpdateArrows(float dt)
        {
            for (int i = _arrows.Count - 1; i >= 0; i--)
            {
                ArrowProjectile ap = _arrows[i];
                if (ap == null || ap.Tick(dt, this))
                {
                    if (ap != null) Destroy(ap.gameObject);
                    _arrows.RemoveAt(i);
                }
            }
        }

        public void SpawnArrowVolley(Vector2 from, Vector2 to, bool visibleInFoW)
        {
            GameObject go = new GameObject("ArrowVolley");
            go.transform.SetParent(_fxContainer, false);
            ArrowProjectile ap = go.AddComponent<ArrowProjectile>();
            ap.Initialize(from, to, visibleInFoW);
            _arrows.Add(ap);
        }

        private List<TacticalDisciplineRules.FootprintEntry> BuildStationaryFriendlyFootprints(Faction faction, HashSet<int> excludeIds)
        {
            var list = new List<TacticalDisciplineRules.FootprintEntry>(Squads.Count);
            for (int i = 0; i < Squads.Count; i++)
            {
                Squad s = Squads[i];
                if (s == null || s.Faction != faction || !s.IsAlive || s.HasEscapedBorder) continue;
                if (excludeIds != null && excludeIds.Contains(s.SquadId)) continue;
                list.Add(new TacticalDisciplineRules.FootprintEntry(s.SquadId, s.Position, s.HitRadius));
            }
            return list;
        }

        public void IssuePlayerRetreatOrders(List<Squad> selected)
        {
            if (Phase != BattlePhase.Battle || selected == null || selected.Count == 0) return;

            Squad playerCmd = GetCommander(Faction.Player);
            bool cmdAlive = playerCmd != null && playerCmd.IsAlive && playerCmd.State != SquadState.Routing && !playerCmd.HasEscapedBorder;

            for (int i = 0; i < selected.Count; i++)
            {
                Squad s = selected[i];
                if (s == null || s.Faction != Faction.Player || !s.IsAlive || s.State == SquadState.Routing || s.HasEscapedBorder)
                    continue;

                Vector2 edgeTarget = TacticalDisciplineRules.ComputeFriendlyRetreatEdge(
                    Faction.Player, s.Position, BattlefieldMap.MapWidth, BattlefieldMap.MapHeight);
                Vector2 safeEdge = Map != null ? Map.ClampToMapAndPassable(edgeTarget, edgeTarget) : edgeTarget;

                SquadOrder order = new SquadOrder
                {
                    orderId = Couriers.AllocateOrderId(),
                    orderType = SquadOrderType.MoveOrAttack,
                    destination = safeEdge,
                    targetFacingDeg = 180f,
                    hasCustomFacing = true,
                    stance = OrderStance.Retreat,
                    targetEnemyId = -1
                };

                if (s.Archetype.unitType == UnitType.Commander)
                {
                    s.ApplyOrder(order, Map);
                    LogDispatch("Commander withdrawing to friendly edge.", new Color(0.96f, 0.80f, 0.38f));
                }
                else
                {
                    if (!cmdAlive)
                    {
                        LogDispatch("Cannot dispatch retreat courier — Commander is incapacitated!", new Color(0.95f, 0.38f, 0.32f));
                        continue;
                    }
                    Couriers.DispatchOrder(Faction.Player, playerCmd, s, order, this);
                }
            }
        }

        public void IssuePlayerOrders(List<Squad> selected, Vector2 destination, float facingDeg, bool hasCustomFacing, OrderStance stance, int targetEnemyId)
        {
            if (Phase != BattlePhase.Battle || selected == null || selected.Count == 0) return;

            if (stance == OrderStance.Retreat)
            {
                IssuePlayerRetreatOrders(selected);
                return;
            }

            Squad playerCmd = GetCommander(Faction.Player);
            bool cmdAlive = playerCmd != null && playerCmd.IsAlive && playerCmd.State != SquadState.Routing && !playerCmd.HasEscapedBorder;

            var eligible = new List<Squad>(selected.Count);
            var radii = new List<float>(selected.Count);
            var excludeIds = new HashSet<int>();
            for (int i = 0; i < selected.Count; i++)
            {
                Squad s = selected[i];
                if (s == null || s.Faction != Faction.Player || !s.IsAlive || s.State == SquadState.Routing || s.HasEscapedBorder)
                    continue;
                eligible.Add(s);
                radii.Add(s.HitRadius);
                excludeIds.Add(s.SquadId);
            }
            if (eligible.Count == 0) return;

            Rect mapBounds = new Rect(0f, 0f, BattlefieldMap.MapWidth, BattlefieldMap.MapHeight);
            List<TacticalDisciplineRules.FootprintEntry> stationary = BuildStationaryFriendlyFootprints(Faction.Player, excludeIds);
            Vector2[] slots = TacticalDisciplineRules.SpreadFormationTargets(
                destination, facingDeg, radii, stationary, mapBounds,
                Map != null ? (System.Func<Vector2, bool>)Map.IsPassable : null);

            for (int i = 0; i < eligible.Count; i++)
            {
                Squad s = eligible[i];
                Vector2 slotPos = Map != null ? Map.ClampToMapAndPassable(slots[i], destination) : slots[i];

                SquadOrder order = new SquadOrder
                {
                    orderId = Couriers.AllocateOrderId(),
                    destination = slotPos,
                    targetFacingDeg = facingDeg,
                    hasCustomFacing = hasCustomFacing,
                    stance = stance,
                    targetEnemyId = targetEnemyId
                };

                if (s.Archetype.unitType == UnitType.Commander)
                {
                    // Commander responds instantaneously
                    s.ApplyOrder(order, Map);
                    LogDispatch($"Commander moving ({stance}).", new Color(0.98f, 0.90f, 0.55f));
                }
                else
                {
                    if (!cmdAlive)
                    {
                        LogDispatch("Cannot dispatch courier — Commander is incapacitated!", new Color(0.95f, 0.38f, 0.32f));
                        continue;
                    }
                    Couriers.DispatchOrder(Faction.Player, playerCmd, s, order, this);
                }
            }
        }

        public void IssuePlayerCustomPathOrders(List<Squad> selected, List<Vector2> path, float finalFacingDeg, OrderStance stance)
        {
            if (Phase != BattlePhase.Battle || selected == null || selected.Count == 0 || path == null || path.Count == 0)
                return;

            if (stance == OrderStance.Retreat)
            {
                IssuePlayerRetreatOrders(selected);
                return;
            }

            Squad playerCmd = GetCommander(Faction.Player);
            bool cmdAlive = playerCmd != null && playerCmd.IsAlive && playerCmd.State != SquadState.Routing && !playerCmd.HasEscapedBorder;

            var eligible = new List<Squad>(selected.Count);
            var radii = new List<float>(selected.Count);
            for (int i = 0; i < selected.Count; i++)
            {
                Squad s = selected[i];
                if (s == null || s.Faction != Faction.Player || !s.IsAlive || s.State == SquadState.Routing || s.HasEscapedBorder)
                    continue;
                eligible.Add(s);
                radii.Add(s.HitRadius);
            }
            if (eligible.Count == 0) return;

            // Compute lateral offsets proportional to actual squad footprints so paths never stack.
            var offsets = new float[eligible.Count];
            if (eligible.Count > 1)
            {
                float total = 0f;
                for (int i = 1; i < eligible.Count; i++)
                {
                    total += Mathf.Max(5.0f, radii[i - 1] + radii[i] + TacticalDisciplineRules.FormationGapPadding);
                    offsets[i] = total;
                }
                float half = total * 0.5f;
                for (int i = 0; i < eligible.Count; i++) offsets[i] -= half;
            }

            for (int i = 0; i < eligible.Count; i++)
            {
                Squad s = eligible[i];
                float lateralOffset = offsets[i];
                Vector2[] squadPath = new Vector2[path.Count];
                for (int p = 0; p < path.Count; p++)
                {
                    Vector2 tan;
                    if (p < path.Count - 1) tan = (path[p + 1] - path[p]);
                    else if (p > 0) tan = (path[p] - path[p - 1]);
                    else tan = Vector2.right;

                    Vector2 nrm = tan.sqrMagnitude > 0.001f ? new Vector2(tan.y, -tan.x).normalized : Vector2.down;
                    Vector2 pt = path[p] + nrm * lateralOffset;
                    squadPath[p] = Map != null ? Map.ClampToMapAndPassable(pt, path[p]) : pt;
                }

                SquadOrder order = new SquadOrder
                {
                    orderId = Couriers.AllocateOrderId(),
                    orderType = SquadOrderType.MoveOrAttack,
                    destination = squadPath[squadPath.Length - 1],
                    customWaypoints = squadPath,
                    targetFacingDeg = finalFacingDeg,
                    hasCustomFacing = true,
                    stance = stance,
                    targetEnemyId = -1
                };

                if (s.Archetype.unitType == UnitType.Commander)
                {
                    s.ApplyOrder(order, Map);
                    LogDispatch($"Commander marching along custom route ({stance}).", new Color(0.98f, 0.90f, 0.55f));
                }
                else
                {
                    if (!cmdAlive)
                    {
                        LogDispatch("Cannot dispatch courier — Commander is incapacitated!", new Color(0.95f, 0.38f, 0.32f));
                        continue;
                    }
                    Couriers.DispatchOrder(Faction.Player, playerCmd, s, order, this);
                }
            }
        }

        public void IssuePlayerAreaOrders(List<Squad> selected, SquadOrderType areaOrderType, List<Vector2> areaVertices)
        {
            if (Phase != BattlePhase.Battle || selected == null || selected.Count == 0) return;
            if (areaOrderType != SquadOrderType.SearchAndDestroy && areaOrderType != SquadOrderType.AreaProtection) return;
            if (areaVertices == null || areaVertices.Count < 3) return;

            Vector2[] poly = areaVertices.ToArray();
            Vector2 center = Squad.ComputePolygonCentroid(poly);
            float radius = Mathf.Max(2.5f, Squad.ComputePolygonRadius(poly, center));

            Vector2 baseAnchor = Map != null ? Map.ClampToMapAndPassable(center, center) : center;
            if (Map != null && !Map.IsPassable(baseAnchor))
            {
                baseAnchor = Map.FindOpenGround(center, Mathf.Max(4f, radius));
            }

            Squad playerCmd = GetCommander(Faction.Player);
            bool cmdAlive = playerCmd != null && playerCmd.IsAlive && playerCmd.State != SquadState.Routing && !playerCmd.HasEscapedBorder;
            string modeName = areaOrderType == SquadOrderType.SearchAndDestroy ? "Search & Destroy" : "Area Protection";
            OrderStance stance = areaOrderType == SquadOrderType.SearchAndDestroy ? OrderStance.Advance : OrderStance.Hold;

            var eligible = new List<Squad>(selected.Count);
            var radii = new List<float>(selected.Count);
            var excludeIds = new HashSet<int>();
            for (int i = 0; i < selected.Count; i++)
            {
                Squad s = selected[i];
                if (s == null || s.Faction != Faction.Player || !s.IsAlive || s.State == SquadState.Routing || s.HasEscapedBorder)
                    continue;
                eligible.Add(s);
                radii.Add(s.HitRadius);
                excludeIds.Add(s.SquadId);
            }
            if (eligible.Count == 0) return;

            Vector2 avgToArea = baseAnchor - eligible[0].Position;
            float baseFacingDeg = avgToArea.sqrMagnitude > 0.01f ? Mathf.Atan2(avgToArea.y, avgToArea.x) * Mathf.Rad2Deg : eligible[0].HeadingDeg;
            Rect mapBounds = new Rect(0f, 0f, BattlefieldMap.MapWidth, BattlefieldMap.MapHeight);
            List<TacticalDisciplineRules.FootprintEntry> stationary = BuildStationaryFriendlyFootprints(Faction.Player, excludeIds);
            Vector2[] spreadAnchors = TacticalDisciplineRules.SpreadFormationTargets(
                baseAnchor, baseFacingDeg, radii, stationary, mapBounds,
                Map != null ? (System.Func<Vector2, bool>)Map.IsPassable : null);

            for (int i = 0; i < eligible.Count; i++)
            {
                Squad s = eligible[i];
                Vector2 toArea = baseAnchor - s.Position;
                float facingDeg = toArea.sqrMagnitude > 0.01f ? Mathf.Atan2(toArea.y, toArea.x) * Mathf.Rad2Deg : s.HeadingDeg;
                Vector2 candidateAnchor = Squad.IsPointInArea(spreadAnchors[i], poly, center, radius, 1.5f)
                    ? spreadAnchors[i]
                    : baseAnchor;
                Vector2 slotAnchor = Map != null ? Map.ClampToMapAndPassable(candidateAnchor, baseAnchor) : candidateAnchor;

                SquadOrder order = new SquadOrder
                {
                    orderId = Couriers.AllocateOrderId(),
                    orderType = areaOrderType,
                    destination = slotAnchor,
                    targetFacingDeg = facingDeg,
                    hasCustomFacing = true,
                    stance = stance,
                    targetEnemyId = -1,
                    areaVertices = (Vector2[])poly.Clone(),
                    areaCenter = center,
                    areaRadius = radius
                };

                if (s.Archetype.unitType == UnitType.Commander)
                {
                    s.ApplyOrder(order, Map);
                    LogDispatch($"Commander executing {modeName}.", new Color(0.98f, 0.90f, 0.55f));
                }
                else
                {
                    if (!cmdAlive)
                    {
                        LogDispatch("Cannot dispatch courier — Commander is incapacitated!", new Color(0.95f, 0.38f, 0.32f));
                        continue;
                    }
                    Couriers.DispatchOrder(Faction.Player, playerCmd, s, order, this);
                }
            }
        }

    }
}
