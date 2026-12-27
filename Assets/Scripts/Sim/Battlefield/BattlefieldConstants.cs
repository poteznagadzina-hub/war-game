using UnityEngine;

namespace WarGame
{
    /// <summary>
    /// Headless-safe tactical battlefield dimension and deployment zone constants
    /// shared by BattlefieldGenerator (WarGame.Sim) and BattlefieldMap (WarGame.Runtime).
    /// </summary>
    public static class BattlefieldConstants
    {
        public const float MapWidth = 160f;
        public const float MapHeight = 102f;
        public const int GridW = 320;
        public const int GridH = 204;
        public const float CellSize = 0.5f;

        public static readonly Rect PlayerDeployRect = new Rect(6f, 12f, 34f, 78f);
        public static readonly Rect EnemyDeployRect = new Rect(120f, 12f, 34f, 78f);
    }
}
