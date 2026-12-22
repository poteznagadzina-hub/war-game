using UnityEngine;

namespace WarGame
{
    /// <summary>
    /// Defines base statistics and formation dimensions for a medieval squad archetype.
    /// </summary>
    [CreateAssetMenu(menuName = "WarGame/Unit Archetype")]
    public class UnitArchetype : ScriptableObject
    {
        public UnitType unitType;
        public string displayName;

        [Header("Core Stats")]
        public float maxHP = 100f;
        public float baseStrength = 16f;
        public float meleeStrength = 16f;
        public float maxOrg = 100f;

        [Header("Mobility & Vision")]
        public float moveSpeed = 3.2f;
        public float turnSpeedDeg = 75f;
        public float visionRange = 16f;

        [Header("Combat")]
        public float attackRange = 0f;
        public float fireCooldown = 2.0f;
        public float chargeBonus = 1.2f;

        [Header("Formation Rectangle (World Units)")]
        public float width = 4.0f;
        public float depth = 1.8f;

        [Header("Commander Aura")]
        public float commanderAuraRadius = 0f;
        public float commanderAuraOrgPerSec = 0f;

        public static UnitArchetype CreateDefault(UnitType type)
        {
            UnitArchetype a = CreateInstance<UnitArchetype>();
            a.unitType = type;

            switch (type)
            {
                case UnitType.Infantry:
                    a.displayName = "Infantry";
                    a.maxHP = 120f;
                    a.baseStrength = 18f;
                    a.meleeStrength = 18f;
                    a.maxOrg = 100f;
                    a.moveSpeed = 3.2f;
                    a.turnSpeedDeg = 75f;
                    a.visionRange = 16f;
                    a.attackRange = 0f;
                    a.fireCooldown = 0f;
                    a.chargeBonus = 1.20f;
                    a.width = 4.2f;
                    a.depth = 1.8f;
                    a.commanderAuraRadius = 0f;
                    a.commanderAuraOrgPerSec = 0f;
                    break;

                case UnitType.Archers:
                    a.displayName = "Archers";
                    a.maxHP = 80f;
                    a.baseStrength = 14f;
                    a.meleeStrength = 6f;
                    a.maxOrg = 75f;
                    a.moveSpeed = 3.4f;
                    a.turnSpeedDeg = 95f;
                    a.visionRange = 20f;
                    a.attackRange = 18f;
                    a.fireCooldown = 2.2f;
                    a.chargeBonus = 1.0f;
                    a.width = 3.8f;
                    a.depth = 1.5f;
                    a.commanderAuraRadius = 0f;
                    a.commanderAuraOrgPerSec = 0f;
                    break;

                case UnitType.Cavalry:
                    a.displayName = "Cavalry";
                    a.maxHP = 90f;
                    a.baseStrength = 20f;
                    a.meleeStrength = 20f;
                    a.maxOrg = 85f;
                    a.moveSpeed = 6.0f;
                    a.turnSpeedDeg = 90f;
                    a.visionRange = 22f;
                    a.attackRange = 0f;
                    a.fireCooldown = 0f;
                    a.chargeBonus = 1.85f;
                    a.width = 3.8f;
                    a.depth = 2.1f;
                    a.commanderAuraRadius = 0f;
                    a.commanderAuraOrgPerSec = 0f;
                    break;

                case UnitType.Commander:
                    a.displayName = "Commander";
                    a.maxHP = 75f;
                    a.baseStrength = 14f;
                    a.meleeStrength = 14f;
                    a.maxOrg = 110f;
                    a.moveSpeed = 5.6f;
                    a.turnSpeedDeg = 110f;
                    a.visionRange = 24f;
                    a.attackRange = 0f;
                    a.fireCooldown = 0f;
                    a.chargeBonus = 1.35f;
                    a.width = 3.2f;
                    a.depth = 1.9f;
                    a.commanderAuraRadius = 12f;
                    a.commanderAuraOrgPerSec = 5.5f;
                    break;
            }

            a.name = a.displayName;
            return a;
        }
    }
}
