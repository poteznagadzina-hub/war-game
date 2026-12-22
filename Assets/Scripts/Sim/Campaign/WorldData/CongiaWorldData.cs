using System;
using System.Collections.Generic;
using System.IO;
#if UNITY_5_3_OR_NEWER
using UnityEngine;
#endif

namespace WarGame.Campaign
{
    [Serializable]
    public class KingdomDiplomacyEntry
    {
        public int targetKingdomId;
        public string relation;

        public DiplomaticStance GetStance()
        {
            return CampaignEnumHelpers.ParseDiplomaticStance(relation);
        }
    }

    [Serializable]
    public class KingdomTariffEntry
    {
        public int targetKingdomId;
        public float rate;
        public bool embargo;

        public KingdomTariffEntry Clone()
        {
            return new KingdomTariffEntry
            {
                targetKingdomId = targetKingdomId,
                rate = rate,
                embargo = embargo
            };
        }
    }

    [Serializable]
    public class CongiaKingdomDef
    {
        public int id;
        public string name;
        public string fullName;
        public string form;
        public string formName;
        public string stateType;
        public string defaultPoliticalSystem;
        public string colorHex;
        public int capitalFiefId;
        public string cultureName;
        public float initialTreasury;
        public float salesTax;
        public float pollTax;
        public List<KingdomDiplomacyEntry> diplomacyRelations = new List<KingdomDiplomacyEntry>();
        public List<KingdomTariffEntry> tariffs = new List<KingdomTariffEntry>();

        public PoliticalSystemType GetPoliticalSystem()
        {
            return CampaignEnumHelpers.ParsePoliticalSystem(defaultPoliticalSystem);
        }

        public DiplomaticStance GetInitialStanceToward(int otherKingdomId)
        {
            if (diplomacyRelations != null)
            {
                for (int i = 0; i < diplomacyRelations.Count; i++)
                {
                    if (diplomacyRelations[i] != null && diplomacyRelations[i].targetKingdomId == otherKingdomId)
                        return diplomacyRelations[i].GetStance();
                }
            }
            return DiplomaticStance.Neutral;
        }
    }

    [Serializable]
    public class CongiaFiefDef
    {
        public int id;
        public int initialKingdomId;
        public string name;
        public string formName;
        public string fullName;
        public string seatBurgName;
        public string tier;
        public string burgType;
        public float worldX;
        public float worldY;
        public int population;
        public int ruralPop;
        public int urbanPop;
        public float development;
        public float prosperity;
        public int biomeId;
        public string biomeName;
        public float avgElevation;
        public bool hasRiver;
        public bool isCoastal;
        public bool hasCitadel;
        public bool hasWalls;
        public bool hasTemple;
        public int burgCount;
        public int[] localGoodIds = Array.Empty<int>();
        public int marketId;
        public int[] landNeighbors = Array.Empty<int>();
        public int[] roadNeighbors = Array.Empty<int>();
        public int[] seaNeighbors = Array.Empty<int>();

        public FiefTier GetFiefTier()
        {
            return CampaignEnumHelpers.ParseFiefTier(tier);
        }

        public bool HasWaterAccess => isCoastal || hasRiver;

        public string DisplayName => !string.IsNullOrEmpty(seatBurgName) ? seatBurgName : name;

        public bool IsLandNeighbor(int otherFiefId)
        {
            return ContainsId(landNeighbors, otherFiefId);
        }

        public bool IsRoadNeighbor(int otherFiefId)
        {
            return ContainsId(roadNeighbors, otherFiefId);
        }

        public bool IsSeaNeighbor(int otherFiefId)
        {
            return ContainsId(seaNeighbors, otherFiefId);
        }

        private static bool ContainsId(int[] arr, int target)
        {
            if (arr == null) return false;
            for (int i = 0; i < arr.Length; i++)
            {
                if (arr[i] == target) return true;
            }
            return false;
        }
    }

    [Serializable]
    public class CongiaGoodDef
    {
        public int id;
        public string name;
        public float baseValue;
        public string unit;
        public string strategicCategory;
        public string[] tags = Array.Empty<string>();

        public StrategicGoodCategory GetCategory()
        {
            return CampaignEnumHelpers.ParseGoodCategory(strategicCategory);
        }
    }

    [Serializable]
    public class MarketGoodPrice
    {
        public int goodId;
        public float price;
        public float stock;
    }

    [Serializable]
    public class CongiaMarketDef
    {
        public int id;
        public int centerFiefId;
        public string name;
        public List<MarketGoodPrice> goodPrices = new List<MarketGoodPrice>();

        public MarketGoodPrice GetGoodPrice(int goodId)
        {
            if (goodPrices == null) return null;
            for (int i = 0; i < goodPrices.Count; i++)
            {
                if (goodPrices[i] != null && goodPrices[i].goodId == goodId)
                    return goodPrices[i];
            }
            return null;
        }
    }

    [Serializable]
    public class CongiaActiveWarDef
    {
        public string name;
        public int startYear;
        public int[] attackerKingdomIds = Array.Empty<int>();
        public int[] defenderKingdomIds = Array.Empty<int>();
    }

    /// <summary>
    /// Root static world definition loaded from Assets/Resources/WorldMap/congia_world.json.
    /// 100% Unity JsonUtility-compatible flat serializable schema.
    /// </summary>
    [Serializable]
    public class CongiaWorldBlueprint
    {
        public const string DefaultResourcePath = "WorldMap/congia_world";

        public string mapName = "Congia";
        public int startingYear = 576;
        public string currencyName = "uncia";
        public float azgaarWidth = 1879f;
        public float azgaarHeight = 947f;
        public float worldWidth = 200f;
        public float worldHeight = 100.8f;
        public int atlasWidth = 2560;
        public int atlasHeight = 1290;

        public List<CongiaKingdomDef> kingdoms = new List<CongiaKingdomDef>();
        public List<CongiaFiefDef> fiefs = new List<CongiaFiefDef>();
        public List<CongiaGoodDef> goods = new List<CongiaGoodDef>();
        public List<CongiaMarketDef> markets = new List<CongiaMarketDef>();
        public List<CongiaActiveWarDef> activeWars = new List<CongiaActiveWarDef>();

        [NonSerialized] private Dictionary<int, CongiaKingdomDef> _kingdomById;
        [NonSerialized] private Dictionary<int, CongiaFiefDef> _fiefById;
        [NonSerialized] private Dictionary<int, CongiaGoodDef> _goodById;
        [NonSerialized] private Dictionary<int, CongiaMarketDef> _marketById;
        [NonSerialized] private bool _cacheBuilt;

        public void BuildLookupCache()
        {
            _kingdomById = new Dictionary<int, CongiaKingdomDef>(kingdoms != null ? kingdoms.Count : 8);
            if (kingdoms != null)
            {
                for (int i = 0; i < kingdoms.Count; i++)
                {
                    if (kingdoms[i] != null)
                        _kingdomById[kingdoms[i].id] = kingdoms[i];
                }
            }

            _fiefById = new Dictionary<int, CongiaFiefDef>(fiefs != null ? fiefs.Count : 400);
            if (fiefs != null)
            {
                for (int i = 0; i < fiefs.Count; i++)
                {
                    if (fiefs[i] != null)
                        _fiefById[fiefs[i].id] = fiefs[i];
                }
            }

            _goodById = new Dictionary<int, CongiaGoodDef>(goods != null ? goods.Count : 80);
            if (goods != null)
            {
                for (int i = 0; i < goods.Count; i++)
                {
                    if (goods[i] != null)
                        _goodById[goods[i].id] = goods[i];
                }
            }

            _marketById = new Dictionary<int, CongiaMarketDef>(markets != null ? markets.Count : 80);
            if (markets != null)
            {
                for (int i = 0; i < markets.Count; i++)
                {
                    if (markets[i] != null)
                        _marketById[markets[i].id] = markets[i];
                }
            }

            _cacheBuilt = true;
        }

        private void EnsureCache()
        {
            if (!_cacheBuilt) BuildLookupCache();
        }

        public CongiaKingdomDef GetKingdom(int id)
        {
            EnsureCache();
            return _kingdomById.TryGetValue(id, out CongiaKingdomDef k) ? k : null;
        }

        public CongiaFiefDef GetFief(int id)
        {
            EnsureCache();
            return _fiefById.TryGetValue(id, out CongiaFiefDef f) ? f : null;
        }

        public CongiaGoodDef GetGood(int id)
        {
            EnsureCache();
            return _goodById.TryGetValue(id, out CongiaGoodDef g) ? g : null;
        }

        public CongiaMarketDef GetMarket(int id)
        {
            EnsureCache();
            return _marketById.TryGetValue(id, out CongiaMarketDef m) ? m : null;
        }

        public List<CongiaFiefDef> GetFiefsForKingdom(int kingdomId)
        {
            var result = new List<CongiaFiefDef>();
            if (fiefs == null) return result;
            for (int i = 0; i < fiefs.Count; i++)
            {
                if (fiefs[i] != null && fiefs[i].initialKingdomId == kingdomId)
                    result.Add(fiefs[i]);
            }
            return result;
        }

        public List<int> GetAllNeighbors(int fiefId)
        {
            var result = new List<int>();
            CongiaFiefDef f = GetFief(fiefId);
            if (f == null) return result;

            if (f.landNeighbors != null)
            {
                for (int i = 0; i < f.landNeighbors.Length; i++)
                {
                    int nid = f.landNeighbors[i];
                    if (nid > 0 && !result.Contains(nid)) result.Add(nid);
                }
            }

            if (f.roadNeighbors != null)
            {
                for (int i = 0; i < f.roadNeighbors.Length; i++)
                {
                    int nid = f.roadNeighbors[i];
                    if (nid > 0 && !result.Contains(nid)) result.Add(nid);
                }
            }

            if (f.seaNeighbors != null)
            {
                for (int i = 0; i < f.seaNeighbors.Length; i++)
                {
                    int nid = f.seaNeighbors[i];
                    if (nid > 0 && !result.Contains(nid)) result.Add(nid);
                }
            }

            return result;
        }

        public float DistanceBetweenFiefs(int fiefA, int fiefB)
        {
            CongiaFiefDef a = GetFief(fiefA);
            CongiaFiefDef b = GetFief(fiefB);
            if (a == null || b == null) return 0f;
            float dx = a.worldX - b.worldX;
            float dy = a.worldY - b.worldY;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        public static CongiaWorldBlueprint LoadFromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            CongiaWorldBlueprint blueprint = CampaignJsonCodec.FromJson<CongiaWorldBlueprint>(json);
            if (blueprint != null)
            {
                blueprint.SanitizeCollections();
                blueprint.BuildLookupCache();
            }
            return blueprint;
        }

        public static CongiaWorldBlueprint LoadFromFile(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return null;
            string json = File.ReadAllText(filePath);
            return LoadFromJson(json);
        }

        public static CongiaWorldBlueprint LoadFromResources(string resourcePath = DefaultResourcePath)
        {
#if UNITY_5_3_OR_NEWER
            TextAsset asset = Resources.Load<TextAsset>(string.IsNullOrEmpty(resourcePath) ? DefaultResourcePath : resourcePath);
            if (asset == null || string.IsNullOrEmpty(asset.text))
                return null;
            return LoadFromJson(asset.text);
#else
            return null;
#endif
        }

        private void SanitizeCollections()
        {
            if (kingdoms == null) kingdoms = new List<CongiaKingdomDef>();
            if (fiefs == null) fiefs = new List<CongiaFiefDef>();
            if (goods == null) goods = new List<CongiaGoodDef>();
            if (markets == null) markets = new List<CongiaMarketDef>();
            if (activeWars == null) activeWars = new List<CongiaActiveWarDef>();

            for (int i = 0; i < kingdoms.Count; i++)
            {
                if (kingdoms[i] == null) continue;
                if (kingdoms[i].diplomacyRelations == null) kingdoms[i].diplomacyRelations = new List<KingdomDiplomacyEntry>();
                if (kingdoms[i].tariffs == null) kingdoms[i].tariffs = new List<KingdomTariffEntry>();
            }

            for (int i = 0; i < fiefs.Count; i++)
            {
                if (fiefs[i] == null) continue;
                if (fiefs[i].localGoodIds == null) fiefs[i].localGoodIds = Array.Empty<int>();
                if (fiefs[i].landNeighbors == null) fiefs[i].landNeighbors = Array.Empty<int>();
                if (fiefs[i].roadNeighbors == null) fiefs[i].roadNeighbors = Array.Empty<int>();
                if (fiefs[i].seaNeighbors == null) fiefs[i].seaNeighbors = Array.Empty<int>();
            }

            for (int i = 0; i < goods.Count; i++)
            {
                if (goods[i] != null && goods[i].tags == null)
                    goods[i].tags = Array.Empty<string>();
            }

            for (int i = 0; i < markets.Count; i++)
            {
                if (markets[i] != null && markets[i].goodPrices == null)
                    markets[i].goodPrices = new List<MarketGoodPrice>();
            }

            for (int i = 0; i < activeWars.Count; i++)
            {
                if (activeWars[i] == null) continue;
                if (activeWars[i].attackerKingdomIds == null) activeWars[i].attackerKingdomIds = Array.Empty<int>();
                if (activeWars[i].defenderKingdomIds == null) activeWars[i].defenderKingdomIds = Array.Empty<int>();
            }
        }
    }
}
