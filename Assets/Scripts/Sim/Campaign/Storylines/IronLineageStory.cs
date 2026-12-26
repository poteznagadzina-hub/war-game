using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    /// <summary>
    /// Story 1: The Iron Lineage — an 80-120+ year frontier dynasty rising beyond Ippolitana
    /// from stamped-token raiders to a rival court, steel crusade, and final reckoning.
    /// Every beat degrades gracefully when optional modules (Rogues, Tournaments,
    /// Universities, Spy Networks) are disabled.
    /// </summary>
    public static class IronLineageStory
    {
        public const string DisplayTitle = "The Iron Lineage";

        public static string GetEndingTitle(GrandStoryEndingId endingId)
        {
            switch (endingId)
            {
                case GrandStoryEndingId.Iron_BrokenBanner: return "Broken Banner";
                case GrandStoryEndingId.Iron_SeveredRoot: return "Severed Root";
                case GrandStoryEndingId.Iron_UsurpedCrown: return "Usurped Crown";
                default: return "Unresolved";
            }
        }

        public static int ResolveAnchorKingdom(CampaignState state, CongiaWorldBlueprint world)
        {
            if (world?.kingdoms != null)
            {
                for (int i = 0; i < world.kingdoms.Count; i++)
                {
                    CongiaKingdomDef k = world.kingdoms[i];
                    if (k != null && !string.IsNullOrEmpty(k.name) &&
                        k.name.IndexOf("Ippolit", StringComparison.OrdinalIgnoreCase) >= 0)
                        return k.id;
                }
            }

            LordState player = state != null ? state.GetPlayerLord() : null;
            int playerK = player != null ? player.kingdomId : -1;
            if (world?.kingdoms != null)
            {
                for (int i = 0; i < world.kingdoms.Count; i++)
                {
                    CongiaKingdomDef k = world.kingdoms[i];
                    if (k != null && k.id != playerK) return k.id;
                }
            }
            return playerK;
        }

        public static int ResolveAnchorFief(CongiaWorldBlueprint world, int kingdomId)
        {
            if (world == null || kingdomId <= 0) return -1;
            CongiaKingdomDef kDef = world.GetKingdom(kingdomId);
            if (kDef != null && kDef.capitalFiefId > 0)
                return kDef.capitalFiefId;
            return -1;
        }

        public static GrandStoryEvent BuildEraEvent(
            CampaignState state,
            CongiaWorldBlueprint world,
            GrandStoryState story,
            int era,
            CampaignFeatureFlags flags)
        {
            bool hasRogues = flags == null || flags.enableFrontierRogues;
            bool hasTourneys = flags == null || flags.enableTournaments;
            bool hasUnis = flags == null || flags.enableUniversities;
            bool hasSpies = flags == null || flags.enableSpyNetworks;

            string realmName = GetKingdomName(world, story.anchorKingdomId, "Ippolitana");
            int focusFief = story.anchorFiefId;

            switch (era)
            {
                case 1:
                    return BuildEra1(state, story, realmName, focusFief, hasRogues);
                case 2:
                    return BuildEra2(state, story, realmName, focusFief, hasTourneys);
                case 3:
                    return BuildEra3(state, story, realmName, focusFief, hasUnis);
                case 4:
                    return BuildEra4Finale(state, story, realmName, focusFief, hasSpies);
                default:
                    return null;
            }
        }

        private static GrandStoryEvent BuildEra1(
            CampaignState state,
            GrandStoryState story,
            string realmName,
            int focusFief,
            bool hasRogues)
        {
            string body = hasRogues
                ? $"Frontier raiders beyond {realmName} carry stamped iron tokens of unknown mint. Two patrol scouts vanished into the borderlands before dawn."
                : $"Armed outriders beyond {realmName} leave stamped iron tokens at burned tollhouses. Two border messengers vanished without a trace.";

            var ev = new GrandStoryEvent
            {
                eventId = story.AllocateEventId(),
                storyId = GrandStoryId.IronLineage,
                kind = GrandStoryEventKind.EraBeat,
                era = 1,
                title = "The Border Spark",
                body = body,
                threadNote = hasRogues ? "Gen 1 Clue · Frontier reports logged" : "Gen 1 Clue · Border dispatch (fallback)",
                focusFiefId = focusFief,
                createdDay = state.totalDays,
                createdYear = state.year,
                usedFallback = !hasRogues
            };

            ev.choices.Add(new GrandStoryChoiceDef
            {
                choiceIndex = 0,
                label = "Hunt the Token-Bearers",
                outcomePreview = "<b>-120 uncia · +14 Renown · Threat -8 · Defender</b>",
                alignmentShift = HouseAlignment.Defender,
                goldDelta = -120f,
                renownDelta = 14f,
                threatDelta = -8f,
                usedFallback = !hasRogues,
                addFlag = "iron_hunted_raiders",
                chronicleLine = $"Ordered border patrols to hunt stamped-iron riders beyond {realmName}."
            });
            ev.choices.Add(new GrandStoryChoiceDef
            {
                choiceIndex = 1,
                label = "Sell Them Border Steel",
                outcomePreview = "<b>+220 uncia · -6 Renown · Threat +10 · Opportunist</b>",
                alignmentShift = HouseAlignment.Opportunist,
                goldDelta = 220f,
                renownDelta = -6f,
                threatDelta = 10f,
                usedFallback = !hasRogues,
                addFlag = "iron_steel_sold",
                chronicleLine = "Quietly sold surplus steel to the unknown iron-token border band."
            });
            ev.choices.Add(new GrandStoryChoiceDef
            {
                choiceIndex = 2,
                label = "Open Quiet Contact",
                outcomePreview = "<b>+100 uncia · +8 Influence · Threat +14 · Collaborator</b>",
                alignmentShift = HouseAlignment.Collaborator,
                goldDelta = 100f,
                influenceDelta = 8f,
                threatDelta = 14f,
                usedFallback = !hasRogues,
                addFlag = "iron_quiet_contact",
                chronicleLine = "Dispatched a sealed envoy to parley with the iron-token founder."
            });
            return ev;
        }

        private static GrandStoryEvent BuildEra2(
            CampaignState state,
            GrandStoryState story,
            string realmName,
            int focusFief,
            bool hasTourneys)
        {
            string body = hasTourneys
                ? $"The raider founder's heirs now field a hardened host. Their banner appeared openly at Regional Tournaments, demanding border tribute or kin-marriages from {realmName}."
                : $"The raider founder's heirs now rule a hardened border host. Their heralds ride openly into {realmName}'s marches demanding tribute or marriage pacts.";

            string thread = BuildThreadHint(story);
            var ev = new GrandStoryEvent
            {
                eventId = story.AllocateEventId(),
                storyId = GrandStoryId.IronLineage,
                kind = GrandStoryEventKind.EraBeat,
                era = 2,
                title = "The Rival Court",
                body = body,
                threadNote = thread + (hasTourneys ? "" : " · Herald fallback"),
                focusFiefId = focusFief,
                createdDay = state.totalDays,
                createdYear = state.year,
                usedFallback = !hasTourneys
            };

            ev.choices.Add(new GrandStoryChoiceDef
            {
                choiceIndex = 0,
                label = "Rally Border Defense",
                outcomePreview = "<b>-220 uncia · +20 Renown · +10 Inf · Threat -12 · Defender</b>",
                alignmentShift = HouseAlignment.Defender,
                goldDelta = -220f,
                renownDelta = 20f,
                influenceDelta = 10f,
                threatDelta = -12f,
                usedFallback = !hasTourneys,
                addFlag = "iron_defense_league",
                removeFlag = "iron_tribute_pact",
                chronicleLine = "Rallied rival lords against the rising court of the Iron Lineage."
            });
            ev.choices.Add(new GrandStoryChoiceDef
            {
                choiceIndex = 1,
                label = "Strike a Pragmatic Truce",
                outcomePreview = "<b>+180 uncia · +6 Influence · Truce · Threat +4 · Opportunist</b>",
                alignmentShift = HouseAlignment.Opportunist,
                goldDelta = 180f,
                influenceDelta = 6f,
                threatDelta = 4f,
                triggerTruceWithAnchor = true,
                usedFallback = !hasTourneys,
                addFlag = "iron_pragmatic_truce",
                chronicleLine = "Brokered a calculated border truce with the Iron Lineage heirs."
            });
            ev.choices.Add(new GrandStoryChoiceDef
            {
                choiceIndex = 2,
                label = "Swear Early Tributary Fealty",
                outcomePreview = "<b>+340 uncia · -10 Renown · Threat +18 · Collaborator</b>",
                alignmentShift = HouseAlignment.Collaborator,
                goldDelta = 340f,
                renownDelta = -10f,
                threatDelta = 18f,
                usedFallback = !hasTourneys,
                addFlag = "iron_tribute_pact",
                chronicleLine = "Signed a quiet tributary pact binding House fortune to the Iron Lineage."
            });
            return ev;
        }

        private static GrandStoryEvent BuildEra3(
            CampaignState state,
            GrandStoryState story,
            string realmName,
            int focusFief,
            bool hasUnis)
        {
            string body = hasUnis
                ? $"Armed with adopted Congian siegecraft and university breakthroughs, the third Iron generation launches the Steel Crusade from {realmName}'s border marches."
                : $"Armed with captured foundry artillery and seasoned engineers, the third Iron generation launches the Steel Crusade across {realmName}'s frontier.";

            var ev = new GrandStoryEvent
            {
                eventId = story.AllocateEventId(),
                storyId = GrandStoryId.IronLineage,
                kind = GrandStoryEventKind.EraBeat,
                era = 3,
                title = "The Steel Crusade",
                body = body,
                threadNote = BuildThreadHint(story) + (hasUnis ? "" : " · Foundry fallback"),
                focusFiefId = focusFief,
                createdDay = state.totalDays,
                createdYear = state.year,
                usedFallback = !hasUnis
            };

            ev.choices.Add(new GrandStoryChoiceDef
            {
                choiceIndex = 0,
                label = "Lead the Holdout Coalition",
                outcomePreview = "<b>-300 uncia · +32 Renown · War vs Anchor · Threat -15 · Defender</b>",
                alignmentShift = HouseAlignment.Defender,
                goldDelta = -300f,
                renownDelta = 32f,
                threatDelta = -15f,
                triggerWarWithAnchor = true,
                usedFallback = !hasUnis,
                addFlag = "iron_coalition_leader",
                removeFlag = "iron_vanguard",
                chronicleLine = "Raised the holdout coalition banner against the Steel Crusade."
            });
            ev.choices.Add(new GrandStoryChoiceDef
            {
                choiceIndex = 1,
                label = "Profiteer as Neutral Power",
                outcomePreview = "<b>+420 uncia · +12 Influence · Threat +8 · Opportunist</b>",
                alignmentShift = HouseAlignment.Opportunist,
                goldDelta = 420f,
                influenceDelta = 12f,
                threatDelta = 8f,
                usedFallback = !hasUnis,
                addFlag = "iron_neutral_broker",
                chronicleLine = "Sold arms and grain to both sides of the Steel Crusade."
            });
            ev.choices.Add(new GrandStoryChoiceDef
            {
                choiceIndex = 2,
                label = "March as Their Vanguard",
                outcomePreview = "<b>+380 uncia · +20 Inf · -14 Renown · Threat +20 · Collaborator</b>",
                alignmentShift = HouseAlignment.Collaborator,
                goldDelta = 380f,
                influenceDelta = 20f,
                renownDelta = -14f,
                threatDelta = 20f,
                usedFallback = !hasUnis,
                addFlag = "iron_vanguard",
                removeFlag = "iron_coalition_leader",
                chronicleLine = "Marched as the Iron Lineage vanguard to carve up rival borderlands."
            });
            return ev;
        }

        private static GrandStoryEvent BuildEra4Finale(
            CampaignState state,
            GrandStoryState story,
            string realmName,
            int focusFief,
            bool hasSpies)
        {
            string shadowPreview = hasSpies
                ? "<b>-160 uncia · +28 Inf · Spy Network Strike · Ending: Severed Root</b>"
                : "<b>-280 uncia · -12 Inf · Mercenary Covert Strike · Ending: Severed Root</b>";

            string body = $"The Iron warlord's camp lies before {realmName}. A century of iron tokens ends by battle, blade in the dark, or stolen crown.";

            var ev = new GrandStoryEvent
            {
                eventId = story.AllocateEventId(),
                storyId = GrandStoryId.IronLineage,
                kind = GrandStoryEventKind.Finale,
                era = 4,
                title = "The Reckoning",
                body = body,
                threadNote = BuildThreadHint(story) + (hasSpies ? "" : " · Covert fallback ready"),
                focusFiefId = focusFief,
                createdDay = state.totalDays,
                createdYear = state.year,
                usedFallback = !hasSpies
            };

            ev.choices.Add(new GrandStoryChoiceDef
            {
                choiceIndex = 0,
                label = "Broken Banner (Military)",
                outcomePreview = "<b>-240 uncia · +55 Renown · +20 Inf · Ending: Broken Banner</b>",
                alignmentShift = HouseAlignment.Defender,
                goldDelta = -240f,
                renownDelta = 55f,
                influenceDelta = 20f,
                threatDelta = -100f,
                usedFallback = false,
                addFlag = "iron_ended_military",
                endingId = GrandStoryEndingId.Iron_BrokenBanner,
                chronicleLine = "Shattered the Iron Lineage host in open war — the Broken Banner ends a century crisis."
            });
            ev.choices.Add(new GrandStoryChoiceDef
            {
                choiceIndex = 1,
                label = "Severed Root (Shadow)",
                outcomePreview = shadowPreview,
                alignmentShift = HouseAlignment.Opportunist,
                goldDelta = hasSpies ? -160f : -280f,
                influenceDelta = hasSpies ? 28f : -12f,
                renownDelta = 18f,
                threatDelta = -100f,
                usedFallback = !hasSpies,
                addFlag = "iron_ended_shadow",
                endingId = GrandStoryEndingId.Iron_SeveredRoot,
                chronicleLine = hasSpies
                    ? "Ended the Iron bloodline in silence through spies and court intrigue — the Severed Root."
                    : "Hired discreet blades to end the Iron bloodline — the Severed Root."
            });
            ev.choices.Add(new GrandStoryChoiceDef
            {
                choiceIndex = 2,
                label = "Usurped Crown (Dynastic)",
                outcomePreview = "<b>+550 uncia · +35 Inf · +22 Renown · Ending: Usurped Crown</b>",
                alignmentShift = HouseAlignment.Collaborator,
                goldDelta = 550f,
                influenceDelta = 35f,
                renownDelta = 22f,
                threatDelta = -100f,
                usedFallback = false,
                addFlag = "iron_ended_usurper",
                endingId = GrandStoryEndingId.Iron_UsurpedCrown,
                chronicleLine = "Claimed the Iron Lineage's banner from within — the Usurped Crown reshapes Congia."
            });
            return ev;
        }

        public static GrandStoryEvent BuildEchoEvent(
            CampaignState state,
            CongiaWorldBlueprint world,
            GrandStoryState story,
            CampaignFeatureFlags flags,
            int variant)
        {
            bool hasRogues = flags == null || flags.enableFrontierRogues;
            string realmName = GetKingdomName(world, story.anchorKingdomId, "Ippolitana");
            int focusFief = story.anchorFiefId;
            int idx = Math.Abs(variant) % 3;

            string title;
            string body;
            bool fallback = false;
            if (idx == 0)
            {
                title = "Stamped Iron Sightings";
                body = hasRogues
                    ? $"Road wardens near {realmName} pulled three stamped iron discs from a raided caravan lockbox. Merchants demand reassurance."
                    : $"Border bailiffs near {realmName} found stamped iron discs nailed to three ruined mileposts. Travelers whisper of an old banner.";
                fallback = !hasRogues;
            }
            else if (idx == 1)
            {
                title = "Border Grain Spike";
                body = $"Granary prices surge as armed retainers sweep the frontier marches beyond {realmName}, buying salted oats in coin.";
            }
            else
            {
                title = "Refugee Rumors";
                body = $"Displaced families arrive carrying tales of drill-yards lit through winter night and blacksmiths pressed into forging pike-heads.";
            }

            var ev = new GrandStoryEvent
            {
                eventId = story.AllocateEventId(),
                storyId = GrandStoryId.IronLineage,
                kind = GrandStoryEventKind.Echo,
                era = Math.Max(1, story.currentEra),
                title = title,
                body = body,
                threadNote = "Recurring Echo · Iron rumors",
                focusFiefId = focusFief,
                createdDay = state.totalDays,
                createdYear = state.year,
                usedFallback = fallback
            };

            ev.choices.Add(new GrandStoryChoiceDef
            {
                choiceIndex = 0,
                label = "Reinforce the Watch",
                outcomePreview = "<b>-75 uncia · +6 Renown · Threat -4 · Defender</b>",
                alignmentShift = HouseAlignment.Defender,
                goldDelta = -75f,
                renownDelta = 6f,
                threatDelta = -4f,
                usedFallback = fallback,
                chronicleLine = $"Reinforced frontier patrols after reports of {title.ToLowerInvariant()}."
            });
            ev.choices.Add(new GrandStoryChoiceDef
            {
                choiceIndex = 1,
                label = "Tax the Fear & Move On",
                outcomePreview = "<b>+110 uncia · Threat +5 · Opportunist</b>",
                alignmentShift = HouseAlignment.Opportunist,
                goldDelta = 110f,
                threatDelta = 5f,
                usedFallback = fallback,
                chronicleLine = $"Profited from market anxiety during {title.ToLowerInvariant()}."
            });
            return ev;
        }

        private static string BuildThreadHint(GrandStoryState story)
        {
            if (story.HasFlag("iron_tribute_pact")) return "Inherited: Tribute Pact binds your House";
            if (story.HasFlag("iron_steel_sold")) return "Inherited: Prior arms sales remembered";
            if (story.HasFlag("iron_quiet_contact")) return "Inherited: Secret envoy cipher held";
            if (story.HasFlag("iron_hunted_raiders")) return "Inherited: Iron elders bear a grudge";
            return $"Era {story.currentEra} · Gen {story.generationCount}";
        }

        private static string GetKingdomName(CongiaWorldBlueprint world, int kingdomId, string fallback)
        {
            if (world == null || kingdomId <= 0) return fallback;
            CongiaKingdomDef k = world.GetKingdom(kingdomId);
            return k != null && !string.IsNullOrEmpty(k.name) ? k.name : fallback;
        }
    }
}
