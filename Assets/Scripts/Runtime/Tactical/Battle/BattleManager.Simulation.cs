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

        public void IssuePlayerOrders(List<Squad> selected, Vector2 destination, float facingDeg, bool hasCustomFacing, OrderStance stance, int targetEnemyId)
        {
            if (Phase != BattlePhase.Battle || selected == null || selected.Count == 0) return;

            Squad playerCmd = GetCommander(Faction.Player);
            bool cmdAlive = playerCmd != null && playerCmd.IsAlive && playerCmd.State != SquadState.Routing;

            // Compute lateral formation spread perpendicular to facing
            float rad = facingDeg * Mathf.Deg2Rad;
            Vector2 right = new Vector2(Mathf.Sin(rad), -Mathf.Cos(rad));

            int count = selected.Count;
            for (int i = 0; i < count; i++)
            {
                Squad s = selected[i];
                if (s == null || s.Faction != Faction.Player || !s.IsAlive || s.State == SquadState.Routing)
                    continue;

                float lateralOffset = count > 1 ? (i - (count - 1) * 0.5f) * 5.2f : 0f;
                Vector2 slotPos = Map.ClampToMapAndPassable(destination + right * lateralOffset, destination);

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

            Squad playerCmd = GetCommander(Faction.Player);
            bool cmdAlive = playerCmd != null && playerCmd.IsAlive && playerCmd.State != SquadState.Routing;

            int count = selected.Count;
            for (int i = 0; i < count; i++)
            {
                Squad s = selected[i];
                if (s == null || s.Faction != Faction.Player || !s.IsAlive || s.State == SquadState.Routing)
                    continue;

                float lateralOffset = count > 1 ? (i - (count - 1) * 0.5f) * 4.8f : 0f;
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
            bool cmdAlive = playerCmd != null && playerCmd.IsAlive && playerCmd.State != SquadState.Routing;
            string modeName = areaOrderType == SquadOrderType.SearchAndDestroy ? "Search & Destroy" : "Area Protection";
            OrderStance stance = areaOrderType == SquadOrderType.SearchAndDestroy ? OrderStance.Advance : OrderStance.Hold;

            int count = selected.Count;
            for (int i = 0; i < count; i++)
            {
                Squad s = selected[i];
                if (s == null || s.Faction != Faction.Player || !s.IsAlive || s.State == SquadState.Routing)
                    continue;

                Vector2 toArea = baseAnchor - s.Position;
                float facingDeg = toArea.sqrMagnitude > 0.01f ? Mathf.Atan2(toArea.y, toArea.x) * Mathf.Rad2Deg : s.HeadingDeg;
                float rad = facingDeg * Mathf.Deg2Rad;
                Vector2 right = new Vector2(Mathf.Sin(rad), -Mathf.Cos(rad));
                float lateralOffset = count > 1 ? (i - (count - 1) * 0.5f) * 4.5f : 0f;

                Vector2 candidateAnchor = baseAnchor + right * lateralOffset;
                if (!Squad.IsPointInArea(candidateAnchor, poly, center, radius, 0.5f))
                    candidateAnchor = baseAnchor;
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
