using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Minimalist catalog of all 13 trigger-gated contextual mechanics quests.
    /// Zero lore blocks, advisor dialogue, or narrative fluff.
    /// </summary>
    public static class QuestCatalog
    {
        private static readonly List<QuestDefinition> Definitions = BuildCatalog();
        private static Dictionary<QuestId, QuestDefinition> _byId;

        public static IReadOnlyList<QuestDefinition> All => Definitions;

        public static QuestDefinition Get(QuestId id)
        {
            if (_byId == null)
            {
                _byId = new Dictionary<QuestId, QuestDefinition>(Definitions.Count);
                for (int i = 0; i < Definitions.Count; i++)
                {
                    if (Definitions[i] != null)
                        _byId[Definitions[i].id] = Definitions[i];
                }
            }
            return _byId.TryGetValue(id, out QuestDefinition def) ? def : null;
        }

        private static List<QuestDefinition> BuildCatalog()
        {
            return new List<QuestDefinition>
            {
                new QuestDefinition
                {
                    id = QuestId.LayOfCongia,
                    title = "The Lay of Congia",
                    steps = new List<QuestStepDef>
                    {
                        new QuestStepDef("Switch Map Views (F1/F2/F3)", 3, QuestActionTargetKind.SwitchViewEconomy),
                        new QuestStepDef("Inspect warhost supply", 1, QuestActionTargetKind.OpenWarhost),
                        new QuestStepDef("Double-click a destination fief to march your warhost", 1, QuestActionTargetKind.FocusNeighborFief)
                    },
                    rewards = new List<QuestRewardDef>
                    {
                        new QuestRewardDef(QuestRewardKind.Supplies, 40f),
                        new QuestRewardDef(QuestRewardKind.Uncia, 75f)
                    }
                },
                new QuestDefinition
                {
                    id = QuestId.BloodOnTheRoad,
                    title = "Blood on the Road",
                    steps = new List<QuestStepDef>
                    {
                        new QuestStepDef("Win a Bandit skirmish", 1, QuestActionTargetKind.FocusVisibleBandit),
                        new QuestStepDef("Earn Veteran Regiment XP", 1, QuestActionTargetKind.OpenWarhost),
                        new QuestStepDef("Discover & clear a Bandit Hideout", 1, QuestActionTargetKind.FocusDiscoveredHideout)
                    },
                    rewards = new List<QuestRewardDef>
                    {
                        new QuestRewardDef(QuestRewardKind.Uncia, 180f),
                        new QuestRewardDef(QuestRewardKind.Supplies, 35f),
                        new QuestRewardDef(QuestRewardKind.Renown, 15f)
                    }
                },
                new QuestDefinition
                {
                    id = QuestId.MerchantsLedger,
                    title = "The Merchant's Ledger",
                    steps = new List<QuestStepDef>
                    {
                        new QuestStepDef("Inspect market prices in Economy View", 1, QuestActionTargetKind.OpenEconomyMarkets),
                        new QuestStepDef("Execute a profitable trade sale", 1, QuestActionTargetKind.OpenEconomyArbitrage),
                        new QuestStepDef("Resolve a Smuggler encounter", 1, QuestActionTargetKind.FocusVisibleSmuggler),
                        new QuestStepDef("Dispatch a Caravan", 1, QuestActionTargetKind.OpenEconomyCaravans)
                    },
                    rewards = new List<QuestRewardDef>
                    {
                        new QuestRewardDef(QuestRewardKind.Uncia, 220f),
                        new QuestRewardDef(QuestRewardKind.LuxuryGood, 1f)
                    }
                },
                new QuestDefinition
                {
                    id = QuestId.NameWorthMarrying,
                    title = "A Name Worth Marrying",
                    steps = new List<QuestStepDef>
                    {
                        new QuestStepDef("Enter a Pass-of-Arms Tournament", 1, QuestActionTargetKind.FocusActiveTournament),
                        new QuestStepDef("Gift a Luxury good or Dedicate Victory", 1, QuestActionTargetKind.OpenDynastyCourtship),
                        new QuestStepDef("Resolve Rival Suitor duel or marry", 1, QuestActionTargetKind.OpenDynastyCourtship)
                    },
                    rewards = new List<QuestRewardDef>
                    {
                        new QuestRewardDef(QuestRewardKind.Renown, 25f),
                        new QuestRewardDef(QuestRewardKind.Uncia, 150f)
                    }
                },
                new QuestDefinition
                {
                    id = QuestId.StonesAndCoin,
                    title = "Stones & Coin",
                    steps = new List<QuestStepDef>
                    {
                        new QuestStepDef("Construct a fief building", 1, QuestActionTargetKind.OpenPlayerFief),
                        new QuestStepDef("Toggle Steward AI or fiscal policy", 1, QuestActionTargetKind.OpenPlayerFief),
                        new QuestStepDef("Inspect Treasury, Coin Policy & Loans", 1, QuestActionTargetKind.OpenTreasuryLoans)
                    },
                    rewards = new List<QuestRewardDef>
                    {
                        new QuestRewardDef(QuestRewardKind.Uncia, 200f)
                    }
                },
                new QuestDefinition
                {
                    id = QuestId.UnderOneRoof,
                    title = "Under One Roof",
                    steps = new List<QuestStepDef>
                    {
                        new QuestStepDef("Seat a family member on House Council", 1, QuestActionTargetKind.OpenDynastyManor),
                        new QuestStepDef("Build a Manor Lv 1 room", 1, QuestActionTargetKind.OpenDynastyManor)
                    },
                    rewards = new List<QuestRewardDef>
                    {
                        new QuestRewardDef(QuestRewardKind.Uncia, 160f),
                        new QuestRewardDef(QuestRewardKind.Renown, 20f)
                    }
                },
                new QuestDefinition
                {
                    id = QuestId.NextGeneration,
                    title = "The Next Generation",
                    steps = new List<QuestStepDef>
                    {
                        new QuestStepDef("Assign a tutor or education focus", 1, QuestActionTargetKind.OpenDynastyEducation),
                        new QuestStepDef("Designate an Heir", 1, QuestActionTargetKind.OpenDynastyFamily),
                        new QuestStepDef("Bring age 14+ child to war or tournament", 1, QuestActionTargetKind.OpenDynastyTournaments, isOptional: true)
                    },
                    rewards = new List<QuestRewardDef>
                    {
                        new QuestRewardDef(QuestRewardKind.Renown, 30f)
                    }
                },
                new QuestDefinition
                {
                    id = QuestId.MasksAndWhispers,
                    title = "Masks & Whispers",
                    steps = new List<QuestStepDef>
                    {
                        new QuestStepDef("Host or attend a Court Ball", 1, QuestActionTargetKind.OpenDynastyBalls),
                        new QuestStepDef("Uncover a secret", 1, QuestActionTargetKind.OpenDynastyIntrigue),
                        new QuestStepDef("Initiate an Intrigue Plot", 1, QuestActionTargetKind.OpenDynastyIntrigue)
                    },
                    rewards = new List<QuestRewardDef>
                    {
                        new QuestRewardDef(QuestRewardKind.Renown, 25f),
                        new QuestRewardDef(QuestRewardKind.Uncia, 150f)
                    }
                },
                new QuestDefinition
                {
                    id = QuestId.CouncilFloor,
                    title = "The Council Floor",
                    steps = new List<QuestStepDef>
                    {
                        new QuestStepDef("Inspect Kingdom Factions", 1, QuestActionTargetKind.OpenPoliticsFactions),
                        new QuestStepDef("Lobby a Council Motion", 1, QuestActionTargetKind.OpenPoliticsMotions),
                        new QuestStepDef("Sign a Trade Pact, Tariff, or Embargo", 1, QuestActionTargetKind.OpenDiplomacyTrade)
                    },
                    rewards = new List<QuestRewardDef>
                    {
                        new QuestRewardDef(QuestRewardKind.Renown, 25f)
                    }
                },
                new QuestDefinition
                {
                    id = QuestId.SteelAndChains,
                    title = "Steel & Chains",
                    steps = new List<QuestStepDef>
                    {
                        new QuestStepDef("Initiate a Siege", 1, QuestActionTargetKind.FocusActiveSiege),
                        new QuestStepDef("Hire War Deserters or win Field Battle", 1, QuestActionTargetKind.FocusEnemyBorder),
                        new QuestStepDef("Capture & ransom/negotiate a noble", 1, QuestActionTargetKind.OpenDynastyPrisoners)
                    },
                    rewards = new List<QuestRewardDef>
                    {
                        new QuestRewardDef(QuestRewardKind.Supplies, 50f),
                        new QuestRewardDef(QuestRewardKind.Renown, 35f)
                    }
                },
                new QuestDefinition
                {
                    id = QuestId.EyesInTheDark,
                    title = "Eyes in the Dark",
                    steps = new List<QuestStepDef>
                    {
                        new QuestStepDef("Deploy a Kingdom Spy Network", 1, QuestActionTargetKind.OpenDynastySpyNetworks),
                        new QuestStepDef("Reach Spy Network Strength 25+", 25, QuestActionTargetKind.OpenDynastySpyNetworks),
                        new QuestStepDef("Execute a Spy Operation", 1, QuestActionTargetKind.OpenDynastySpyNetworks)
                    },
                    rewards = new List<QuestRewardDef>
                    {
                        new QuestRewardDef(QuestRewardKind.Uncia, 180f),
                        new QuestRewardDef(QuestRewardKind.Renown, 25f)
                    }
                },
                new QuestDefinition
                {
                    id = QuestId.HallsOfLearning,
                    title = "Halls of Learning",
                    steps = new List<QuestStepDef>
                    {
                        new QuestStepDef("Inspect a University", 1, QuestActionTargetKind.OpenDynastyUniversities),
                        new QuestStepDef("Fund a Research Grant or seat Faculty", 1, QuestActionTargetKind.OpenDynastyUniversities),
                        new QuestStepDef("Complete a House Research unlock", 1, QuestActionTargetKind.OpenDynastyUniversities)
                    },
                    rewards = new List<QuestRewardDef>
                    {
                        new QuestRewardDef(QuestRewardKind.Renown, 30f),
                        new QuestRewardDef(QuestRewardKind.Uncia, 240f)
                    }
                },
                new QuestDefinition
                {
                    id = QuestId.CrownOfCongia,
                    title = "Crown of Congia",
                    steps = new List<QuestStepDef>
                    {
                        new QuestStepDef("Reach Count+ rank or hold 3+ fiefs", 1, QuestActionTargetKind.OpenPoliticsRealm),
                        new QuestStepDef("Sign a Peace Treaty or declare Independence", 1, QuestActionTargetKind.OpenDiplomacyWars),
                        new QuestStepDef("Designate an adult Heir", 1, QuestActionTargetKind.OpenDynastyFamily)
                    },
                    rewards = new List<QuestRewardDef>
                    {
                        new QuestRewardDef(QuestRewardKind.Renown, 60f),
                        new QuestRewardDef(QuestRewardKind.Uncia, 400f),
                        new QuestRewardDef(QuestRewardKind.LuxuryGood, 1f)
                    }
                }
            };
        }
    }
}
