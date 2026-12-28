using System;
using UnityEngine;

namespace WarGame
{
    [Serializable]
    public struct SquadOrder
    {
        public int orderId;
        public SquadOrderType orderType;
        public Vector2 destination;
        public Vector2[] customWaypoints;
        public int mergePartnerId;
        public float targetFacingDeg;
        public bool hasCustomFacing;
        public OrderStance stance;
        public int targetEnemyId;
        public Vector2[] areaVertices;
        public Vector2 areaCenter;
        public float areaRadius;
    }

    [Serializable]
    public class SquadReport
    {
        public int squadId;
        public string squadName;
        public Faction faction;
        public UnitType unitType;
        public Vector2 position;
        public float headingDeg;
        public float hp;
        public float maxHP;
        public float org;
        public float maxOrg;
        public SquadState state;
        public OrderStance stance;
        public bool isAlive;
        public float timestamp;
        public bool isLiveVisible;
        public WeaponType weapon;
        public ArmorType armor;
        public bool isMounted;

        public SquadReport Clone()
        {
            return (SquadReport)MemberwiseClone();
        }
    }

    [Serializable]
    public class PendingOrderInfo
    {
        public int orderId;
        public int targetSquadId;
        public SquadOrder order;
        public float dispatchedAt;
        public float estimatedArrivalTime;
        public bool timedOut;
    }

    [Serializable]
    public struct DispatchMessage
    {
        public float battleTime;
        public string text;
        public Color color;
    }

    [Serializable]
    public struct TerrainInfo
    {
        public TerrainType type;
        public float elevation;
        public bool impassable;
        public bool blocksLoS;
        public BattleBiome biome;
    }
}
