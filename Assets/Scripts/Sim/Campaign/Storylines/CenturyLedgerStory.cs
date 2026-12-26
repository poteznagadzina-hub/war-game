using System;

namespace WarGame.Campaign
{
    /// <summary>
    /// Story 2: The Century Ledger — a 100-year shadow syndicate moving through anonymous grants,
    /// debased coin, buyouts, debt wars, and the unmasking of the Sovereign Bank.
    /// Degrades gracefully when optional modules (Universities, Rogues, Spy Networks) are disabled.
    /// </summary>
    public static class CenturyLedgerStory
    {
        public const string DisplayTitle = "The Century Ledger";

        public static string GetEndingTitle(GrandStoryEndingId endingId)
        {
            switch (endingId)
            {
                case GrandStoryEndingId.Ledger_BurnTheVault: return "Burn the Vault";
                case GrandStoryEndingId.Ledger_ContinentalEmbargo: return "The Continental Embargo";
                case GrandStoryEndingId.Ledger_GrandDirector: return "Grand Director";
                default: return "Unresolved";
            }
        }

        public static int ResolveAnchorKingdom(CampaignState state, CongiaWorldBlueprint world)
        {
            LordState player = state != null ? state.GetPlayerLord() : null;
            if (player != null && player.kingdomId > 0) return player.kingdomId;
            if (world?.kingdoms != null && world.kingdoms.Count > 0)
                return world.kingdoms[0].id;
            return -1;
        }

        public static int ResolveAnchorFief(CampaignState state, CongiaWorldBlueprint world, int kingdomId)
        {
            LordState player = state != null ? state.GetPlayerLord() : null;
            if (state != null && player != null)
            {
                var owned = state.GetFiefsOwnedByLord(player.id);
                if (owned != null && owned.Count > 0)
                    return owned[0].fiefId;
            }
            if (world != null && kingdomId > 0)
            {
                CongiaKingdomDef kDef = world.GetKingdom(kingdomId);
                if (kDef != null && kDef.capitalFiefId > 0) return kDef.capitalFiefId;
            }
            return -1;
        }

        public static GrandStoryEvent BuildEraEvent(
            CampaignState state,
            CongiaWorldBlueprint world,
            GrandStoryState story,
            int era,
            CampaignFeatureFlags flags)
        {
            bool hasUnis = flags == null || flags.enableUniversities;
            bool hasRogues = flags == null || flags.enableFrontierRogues;
            bool hasSpies = flags == null || flags.enableSpyNetworks;

            int focusFief = story.anchorFiefId;
            switch (era)
            {
                case 1:
                    return BuildEra1(state, story, focusFief, hasUnis, hasRogues);
                case 2:
                    return BuildEra2(state, story, focusFief, hasUnis);
                case 3:
                    return BuildEra3(state, story, focusFief, hasSpies);
                case 4:
                    return BuildEra4Finale(state, story, focusFief, hasUnis, hasSpies);
                default:
                    return null;
            }
        }

        private static GrandStoryEvent BuildEra1(
            CampaignState state,
            GrandStoryState story,
            int focusFief,
            bool hasUnis,
            bool hasRogues)
        {
            bool usedFallback = !hasUnis || !hasRogues;
            string grantPart = hasUnis
                ? "Radical University grants receive anonymous coin"
                : "Private guild academies receive anonymous silver";
            string manifestPart = hasRogues
                ? "while arrested smugglers carry ciphered manifests"
                : "while dockside factors guard ciphered manifests";

            var ev = new GrandStoryEvent
            {
                eventId = story.AllocateEventId(),
                storyId = GrandStoryId.CenturyLedger,
                kind = GrandStoryEventKind.EraBeat,
                era = 1,
                title = "The Quiet Favor",
                body = $"{grantPart}, {manifestPart}. A gloved envoy offers your House an interest-free war chest for \"one unnamed favor, someday.\"",
                threadNote = usedFallback ? "Gen 1 Clue · Merchant ledger fallback" : "Gen 1 Clue · Syndicate envoy logged",
                focusFiefId = focusFief,
                createdDay = state.totalDays,
                createdYear = state.year,
                usedFallback = usedFallback
            };

            ev.choices.Add(new GrandStoryChoiceDef
            {
                choiceIndex = 0,
                label = "Report & Investigate",
                outcomePreview = "<b>-100 uncia · +14 Renown · +8 Inf · Threat -8 · Defender</b>",
                alignmentShift = HouseAlignment.Defender,
                goldDelta = -100f,
                renownDelta = 14f,
                influenceDelta = 8f,
                threatDelta = -8f,
                usedFallback = usedFallback,
                addFlag = "ledger_investigated",
                chronicleLine = "Refused the gloved envoy's purse and opened a quiet inquiry into the ciphered ledgers."
            });
            ev.choices.Add(new GrandStoryChoiceDef
            {
                choiceIndex = 1,
                label = "Take the Coin Cautiously",
                outcomePreview = "<b>+350 uncia · +350 Debt · Threat +8 · Opportunist</b>",
                alignmentShift = HouseAlignment.Opportunist,
                goldDelta = 350f,
                debtDelta = 350f,
                threatDelta = 8f,
                usedFallback = usedFallback,
                addFlag = "ledger_favor_owed",
                chronicleLine = "Accepted an unnamed creditor's war chest of 350 uncia — a favor deferred."
            });
            ev.choices.Add(new GrandStoryChoiceDef
            {
                choiceIndex = 2,
                label = "Join as Silent Partner",
                outcomePreview = "<b>+500 uncia · +10 Inf · Threat +16 · Collaborator</b>",
                alignmentShift = HouseAlignment.Collaborator,
                goldDelta = 500f,
                influenceDelta = 10f,
                threatDelta = 16f,
                usedFallback = usedFallback,
                addFlag = "ledger_silent_partner",
                chronicleLine = "Sealed a silent partnership with the shadowy creditors behind the ciphered manifests."
            });
            return ev;
        }

        private static GrandStoryEvent BuildEra2(
            CampaignState state,
            GrandStoryState story,
            int focusFief,
            bool hasUnis)
        {
            string buyTarget = hasUnis ? "University stakes" : "guild monopolies";
            string debtText = story.syndicateDebtUncia > 1f
                ? $" ({story.syndicateDebtUncia:0} uncia tracked on their books)"
                : string.Empty;

            var ev = new GrandStoryEvent
            {
                eventId = story.AllocateEventId(),
                storyId = GrandStoryId.CenturyLedger,
                kind = GrandStoryEventKind.EraBeat,
                era = 2,
                title = "The Slow Buyout",
                body = $"The old favor comes due{debtText}. Syndicate factors quietly buy {buyTarget}, lobby Council motions, and flood the realm with debased coin.",
                threadNote = BuildThreadHint(story) + (hasUnis ? "" : " · Guild fallback"),
                focusFiefId = focusFief,
                createdDay = state.totalDays,
                createdYear = state.year,
                usedFallback = !hasUnis
            };

            ev.choices.Add(new GrandStoryChoiceDef
            {
                choiceIndex = 0,
                label = "Refuse & Expose",
                outcomePreview = "<b>-160 uncia · +22 Renown · Threat -12 · Defender</b>",
                alignmentShift = HouseAlignment.Defender,
                goldDelta = -160f,
                renownDelta = 22f,
                threatDelta = -12f,
                usedFallback = !hasUnis,
                addFlag = "ledger_exposed_buyout",
                removeFlag = "ledger_silent_partner",
                chronicleLine = "Denounced the Syndicate's debased coin and exposed their agents before the realm."
            });
            ev.choices.Add(new GrandStoryChoiceDef
            {
                choiceIndex = 1,
                label = "Pay Off the Debt",
                outcomePreview = "<b>-350 uncia · Clears Debt · +8 Inf · Threat -4 · Opportunist</b>",
                alignmentShift = HouseAlignment.Opportunist,
                goldDelta = -350f,
                influenceDelta = 8f,
                threatDelta = -4f,
                clearsDebt = true,
                usedFallback = !hasUnis,
                addFlag = "ledger_debt_paid",
                removeFlag = "ledger_favor_owed",
                chronicleLine = "Settled the Syndicate's balance in full to reclaim the House's freedom."
            });
            ev.choices.Add(new GrandStoryChoiceDef
            {
                choiceIndex = 2,
                label = "Enforce Their Motion",
                outcomePreview = "<b>+380 uncia · +18 Inf · -10 Renown · Threat +18 · Collaborator</b>",
                alignmentShift = HouseAlignment.Collaborator,
                goldDelta = 380f,
                influenceDelta = 18f,
                renownDelta = -10f,
                threatDelta = 18f,
                usedFallback = !hasUnis,
                addFlag = "ledger_council_enforcer",
                chronicleLine = "Pushed the Syndicate's motion through council in exchange for a seat at their table."
            });
            return ev;
        }

        private static GrandStoryEvent BuildEra3(
            CampaignState state,
            GrandStoryState story,
            int focusFief,
            bool hasSpies)
        {
            string intrigueWord = hasSpies ? "spy dossiers and court secrets" : "old letters and sworn blood feuds";

            var ev = new GrandStoryEvent
            {
                eventId = story.AllocateEventId(),
                storyId = GrandStoryId.CenturyLedger,
                kind = GrandStoryEventKind.EraBeat,
                era = 3,
                title = "The Debt Wars",
                body = $"Indebted realms default across Congia. Syndicate mercenaries seize collateral fiefs and weaponize {intrigueWord} to silence opposition.",
                threadNote = BuildThreadHint(story) + (hasSpies ? "" : " · Court-letter fallback"),
                focusFiefId = focusFief,
                createdDay = state.totalDays,
                createdYear = state.year,
                usedFallback = !hasSpies
            };

            ev.choices.Add(new GrandStoryChoiceDef
            {
                choiceIndex = 0,
                label = "Forge an Embargo League",
                outcomePreview = "<b>-250 uncia · +30 Renown · +14 Inf · Threat -15 · Defender</b>",
                alignmentShift = HouseAlignment.Defender,
                goldDelta = -250f,
                renownDelta = 30f,
                influenceDelta = 14f,
                threatDelta = -15f,
                usedFallback = !hasSpies,
                addFlag = "ledger_embargo_leader",
                removeFlag = "ledger_council_enforcer",
                chronicleLine = "Forged an Embargo League denying port credit to Syndicate mercenaries."
            });
            ev.choices.Add(new GrandStoryChoiceDef
            {
                choiceIndex = 1,
                label = "Buy Distressed Fiefs",
                outcomePreview = "<b>+460 uncia · +10 Prosperity · Threat +8 · Opportunist</b>",
                alignmentShift = HouseAlignment.Opportunist,
                goldDelta = 460f,
                fiefProsperityDelta = 10f,
                threatDelta = 8f,
                usedFallback = !hasSpies,
                addFlag = "ledger_distressed_buyer",
                chronicleLine = "Bought up defaulted collateral estates during the Debt Wars at steep discounts."
            });
            ev.choices.Add(new GrandStoryChoiceDef
            {
                choiceIndex = 2,
                label = "Act as Their Enforcer",
                outcomePreview = "<b>+520 uncia · +18 Inf · -14 Renown · Threat +20 · Collaborator</b>",
                alignmentShift = HouseAlignment.Collaborator,
                goldDelta = 520f,
                influenceDelta = 18f,
                renownDelta = -14f,
                threatDelta = 20f,
                usedFallback = !hasSpies,
                addFlag = "ledger_debt_enforcer",
                removeFlag = "ledger_embargo_leader",
                chronicleLine = "Collected defaulted Syndicate debts by steel and summons across the continent."
            });
            return ev;
        }

        private static GrandStoryEvent BuildEra4Finale(
            CampaignState state,
            GrandStoryState story,
            int focusFief,
            bool hasUnis,
            bool hasSpies)
        {
            bool hasFullIntel = hasUnis && hasSpies;
            string vaultPreview = hasFullIntel
                ? "<b>-180 uncia · +45 Renown · Spy+Dean Intel · Ending: Burn the Vault</b>"
                : "<b>-320 uncia · +40 Renown · Armed Raid Fallback · Ending: Burn the Vault</b>";

            var ev = new GrandStoryEvent
            {
                eventId = story.AllocateEventId(),
                storyId = GrandStoryId.CenturyLedger,
                kind = GrandStoryEventKind.Finale,
                era = 4,
                title = "The Unmasking",
                body = "The Century Ledger stands open. The Inner Circle's vaults, debt writs, and Sovereign Bank seals lie within reach — choose Congia's monetary fate.",
                threadNote = BuildThreadHint(story) + (hasFullIntel ? "" : " · Armed raid fallback ready"),
                focusFiefId = focusFief,
                createdDay = state.totalDays,
                createdYear = state.year,
                usedFallback = !hasFullIntel
            };

            ev.choices.Add(new GrandStoryChoiceDef
            {
                choiceIndex = 0,
                label = "Burn the Vault (Intel/War)",
                outcomePreview = vaultPreview,
                alignmentShift = HouseAlignment.Defender,
                goldDelta = hasFullIntel ? -180f : -320f,
                renownDelta = hasFullIntel ? 45f : 40f,
                influenceDelta = 18f,
                threatDelta = -100f,
                clearsDebt = true,
                usedFallback = !hasFullIntel,
                addFlag = "ledger_ended_vault_burned",
                endingId = GrandStoryEndingId.Ledger_BurnTheVault,
                chronicleLine = "Stormed the Inner Circle's vault and burned the Century Ledger to ash."
            });
            ev.choices.Add(new GrandStoryChoiceDef
            {
                choiceIndex = 1,
                label = "The Continental Embargo",
                outcomePreview = "<b>+400 uncia · +28 Renown · Clears Debt · Ending: Embargo</b>",
                alignmentShift = HouseAlignment.Opportunist,
                goldDelta = 400f,
                renownDelta = 28f,
                influenceDelta = 16f,
                threatDelta = -100f,
                clearsDebt = true,
                usedFallback = false,
                addFlag = "ledger_ended_embargo",
                endingId = GrandStoryEndingId.Ledger_ContinentalEmbargo,
                chronicleLine = "Starved the Syndicate's mercenary network under the Continental Embargo."
            });
            ev.choices.Add(new GrandStoryChoiceDef
            {
                choiceIndex = 2,
                label = "Grand Director (Usurp Bank)",
                outcomePreview = "<b>+850 uncia · +38 Inf · Clears Debt · Ending: Grand Director</b>",
                alignmentShift = HouseAlignment.Collaborator,
                goldDelta = 850f,
                influenceDelta = 38f,
                renownDelta = 18f,
                threatDelta = -100f,
                clearsDebt = true,
                usedFallback = false,
                addFlag = "ledger_ended_director",
                endingId = GrandStoryEndingId.Ledger_GrandDirector,
                chronicleLine = "Seized the Sovereign Bank's seals as Grand Director — Congia now answers to coin."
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
            bool hasUnis = flags == null || flags.enableUniversities;
            int idx = Math.Abs(variant) % 3;

            string title;
            string body;
            bool fallback = false;
            if (idx == 0)
            {
                title = "Debased Coin Ripples";
                body = "Moneychangers reject clipped silver bearing a tiny ledger-scale mark. Bakers and shipwrights raise prices overnight.";
            }
            else if (idx == 1)
            {
                title = "Vanished Scholars";
                body = hasUnis
                    ? "Two faculty accountants resigned between terms without collecting pay, leaving their endowment books torn in half."
                    : "Two guild bookkeepers vanished overnight without collecting wages, leaving half-burned endowment ledgers behind.";
                fallback = !hasUnis;
            }
            else
            {
                title = "Ciphered Trade Slips";
                body = "Harbor inspectors discover identical numbered slips sewn inside spice sacks destined for rival treasuries.";
            }

            var ev = new GrandStoryEvent
            {
                eventId = story.AllocateEventId(),
                storyId = GrandStoryId.CenturyLedger,
                kind = GrandStoryEventKind.Echo,
                era = Math.Max(1, story.currentEra),
                title = title,
                body = body,
                threadNote = "Recurring Echo · Syndicate trail",
                focusFiefId = story.anchorFiefId,
                createdDay = state.totalDays,
                createdYear = state.year,
                usedFallback = fallback
            };

            ev.choices.Add(new GrandStoryChoiceDef
            {
                choiceIndex = 0,
                label = "Audit & Stabilize",
                outcomePreview = "<b>-80 uncia · +6 Renown · Threat -4 · Defender</b>",
                alignmentShift = HouseAlignment.Defender,
                goldDelta = -80f,
                renownDelta = 6f,
                threatDelta = -4f,
                usedFallback = fallback,
                chronicleLine = $"Audited local coinhouses after {title.ToLowerInvariant()}."
            });
            ev.choices.Add(new GrandStoryChoiceDef
            {
                choiceIndex = 1,
                label = "Buy the Cheap Notes",
                outcomePreview = "<b>+125 uncia · Threat +5 · Opportunist</b>",
                alignmentShift = HouseAlignment.Opportunist,
                goldDelta = 125f,
                threatDelta = 5f,
                usedFallback = fallback,
                chronicleLine = $"Bought discounted credit notes during {title.ToLowerInvariant()}."
            });
            return ev;
        }

        private static string BuildThreadHint(GrandStoryState story)
        {
            if (story.HasFlag("ledger_silent_partner")) return "Inherited: Silent Partner seal held";
            if (story.HasFlag("ledger_favor_owed")) return $"Inherited: Unnamed favor owed ({story.syndicateDebtUncia:0} u)";
            if (story.HasFlag("ledger_investigated")) return "Inherited: Prior inquiry alerted the Ledger";
            return $"Era {story.currentEra} · Gen {story.generationCount}";
        }
    }
}
