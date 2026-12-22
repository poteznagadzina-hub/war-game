using UnityEngine;

namespace WarGame
{
    /// <summary>
    /// Headless-safe tactical battlefield dimension and deployment zone constants
    /// shared by BattlefieldGenerator (WarGame.Sim) and BattlefieldMap (WarGame.Runtime).
    /// </summary>
    public static class BattlefieldConstants
    {
        public const float MapWidth = 100f;
        public const float MapHeight = 64f;
        public const int GridW = 200;
        public const int GridH = 128;
        public const float CellSize = 0.5f;

        public static readonly Rect PlayerDeployRect = new Rect(4f, 8f, 22f, 48f);
        public static readonly Rect EnemyDeployRect = new Rect(74f, 8f, 22f, 48f);
    }
}
