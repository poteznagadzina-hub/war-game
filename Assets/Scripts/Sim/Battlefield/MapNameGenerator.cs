using System;
using System.Collections.Generic;

namespace WarGame
{
    /// <summary>
    /// Deterministic medieval toponym generator ensuring no prefix is reused on the same battlefield.
    /// </summary>
    public sealed class MapNameGenerator
    {
        private static readonly string[] Prefixes =
        {
            "Ash", "Oak", "Thorn", "Raven", "Wolf", "Elder", "Black", "Mill",
            "Grey", "Stag", "Briar", "Hollow", "Wyn", "Cold", "Bram", "Hart",
            "Ember", "Fen", "Holly", "Marl", "Rook", "Barrow", "Gallow", "Beacon",
            "Alder", "Cairn", "Dun", "Flint", "Gorse", "Red", "Wych", "Moss"
        };

        private static readonly string[] TownSuffixes =
        {
            "ford", "ham", "by", "wick", "stead", "ton", "field", "dale", "mere", "bury"
        };

        private static readonly string[] Rivers =
        {
            "Wend", "Tamar", "Avel", "Brede", "Isel", "Dorrow", "Lune", "Teme",
            "Senn", "Colne", "Arrow", "Wye", "Stour", "Calder", "Nene", "Rother"
        };

        private static readonly string[] TitlePatterns =
        {
            "The Battle of {0}",
            "The Field of {0}",
            "{0} Downs"
        };

        private static readonly string[] LakePatterns =
        {
            "{0}mere",
            "Loch {0}",
            "{0} Tarn",
            "{0} Pool"
        };

        private static readonly string[] SeaPatterns =
        {
            "The {0} Sea",
            "Gulf of {0}",
            "{0} Bay",
            "{0} Firth",
            "Great {0}mere"
        };

        private static readonly string[] ForestPatterns =
        {
            "{0}wood",
            "{0} Copse",
            "{0} Thicket",
            "{0}holt",
            "{0} Wood"
        };

        private static readonly string[] HillPatterns =
        {
            "{0} Hill",
            "{0} Knoll",
            "{0} Rise",
            "{0} Tor"
        };

        private static readonly string[] BridgePatterns =
        {
            "{0} Bridge",
            "Old {0} Bridge",
            "Stone {0} Bridge",
            "{0}'s Bridge"
        };

        private static readonly string[] FordPatterns =
        {
            "{0} Ford",
            "{0}'s Ford"
        };

        private readonly Random _rng;
        private readonly List<string> _pool;

        public MapNameGenerator(Random rng)
        {
            _rng = rng;
            _pool = new List<string>(Prefixes);
            for (int i = _pool.Count - 1; i > 0; i--)
            {
                int j = _rng.Next(i + 1);
                string tmp = _pool[i];
                _pool[i] = _pool[j];
                _pool[j] = tmp;
            }
        }

        private string NextPrefix()
        {
            if (_pool.Count == 0)
            {
                _pool.AddRange(Prefixes);
            }
            int last = _pool.Count - 1;
            string pre = _pool[last];
            _pool.RemoveAt(last);
            return pre;
        }

        private string Pick(string[] arr) => arr[_rng.Next(arr.Length)];

        public string NextTown() => NextPrefix() + Pick(TownSuffixes);

        public string NextBattleTitle() => string.Format(Pick(TitlePatterns), NextTown());

        public string NextRiverName() => "River " + Pick(Rivers);

        public string NextForestName() => string.Format(Pick(ForestPatterns), NextPrefix());

        public string NextHillName() => string.Format(Pick(HillPatterns), NextPrefix());

        public string NextBridgeName() => string.Format(Pick(BridgePatterns), NextPrefix());

        public string NextFordName() => string.Format(Pick(FordPatterns), NextPrefix());

        public string NextLakeName() => string.Format(Pick(LakePatterns), NextPrefix());

        public string NextSeaName() => string.Format(Pick(SeaPatterns), NextPrefix());
    }
}
