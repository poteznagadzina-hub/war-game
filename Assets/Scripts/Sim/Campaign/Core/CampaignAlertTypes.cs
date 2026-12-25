using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace WarGame.Campaign
{
    public enum AlertSeverity
    {
        Urgent = 0,
        Action = 1,
        Opportunity = 2
    }

    public enum AlertKind
    {
        // Urgent (Red)
        LowOrStarvingSupplies = 0,
        FiefUnderSiege = 1,
        RulerImprisoned = 2,
        LoanDefaultRisk = 3,

        // Action (Amber)
        UnmarriedRulerOrNoHeir = 10,
        EmptyHouseCouncilSeat = 11,
        ChildNeedsTutor = 12,
        CaptiveReadyForRansom = 13,
        IdleWarhostAtWar = 14,

        // Opportunity (Gold)
        RegionalTournamentOpen = 20,
        SpyNetworkReady = 21,
        ManorUpgradeReady = 22,
        UniversityGrantReady = 23
    }

    public enum CampaignActionTarget
    {
        None = 0,
        FocusPlayerArmy = 1,
        FocusAndSelectFief = 2,
        OpenDynastyTab = 3,
        OpenUniversities = 4,
        OpenEconomyTab = 5,
        OpenTreasuryTab = 6,
        OpenWarhost = 7,
        OpenPoliticsTab = 8,
        OpenDiplomacyTab = 9,
        OpenStatistics = 10,
        SwitchMapView = 11,
        OpenCharacterSheet = 12
    }

    public enum ProgressiveTabId
    {
        ManorAndCouncil = 0,
        PrisonersAndHostages = 1,
        SpyNetworks = 2,
        Universities = 3
    }

    [Serializable]
    public struct CampaignFeatureFlags
    {
        public bool enableTournaments;
        public bool enableSpies;
        public bool enableUniversities;

        public static CampaignFeatureFlags DefaultAllOn => new CampaignFeatureFlags
        {
            enableTournaments = true,
            enableSpies = true,
            enableUniversities = true
        };
    }

    public sealed class CampaignActionRoute
    {
        public CampaignActionTarget target = CampaignActionTarget.None;
        public int tabIndex;
        public int entityId = -1;
        public CampaignMapView mapView = CampaignMapView.Campaign;
        public bool focusCamera;

        public static CampaignActionRoute FocusArmy() => new CampaignActionRoute
        {
            target = CampaignActionTarget.FocusPlayerArmy,
            focusCamera = true
        };

        public static CampaignActionRoute OpenWarhost(bool focusArmy = false) => new CampaignActionRoute
        {
            target = CampaignActionTarget.OpenWarhost,
            focusCamera = focusArmy
        };

        public static CampaignActionRoute SelectFief(int fiefId, bool focusCamera = true) => new CampaignActionRoute
        {
            target = CampaignActionTarget.FocusAndSelectFief,
            entityId = fiefId,
            focusCamera = focusCamera
        };

        public static CampaignActionRoute OpenDynasty(DynastyTab tab, int focusEntityId = -1) => new CampaignActionRoute
        {
            target = CampaignActionTarget.OpenDynastyTab,
            tabIndex = (int)tab,
            entityId = focusEntityId
        };

        public static CampaignActionRoute OpenUniversities(int universityId = -1) => new CampaignActionRoute
        {
            target = CampaignActionTarget.OpenUniversities,
            entityId = universityId
        };

        public static CampaignActionRoute OpenTreasury(int tabIndex = 0) => new CampaignActionRoute
        {
            target = CampaignActionTarget.OpenTreasuryTab,
            tabIndex = tabIndex
        };

        public static CampaignActionRoute OpenEconomy(int tabIndex = 0, int focusFiefId = -1) => new CampaignActionRoute
        {
            target = CampaignActionTarget.OpenEconomyTab,
            tabIndex = tabIndex,
            entityId = focusFiefId
        };

        public static CampaignActionRoute OpenPolitics(int tabIndex = 0) => new CampaignActionRoute
        {
            target = CampaignActionTarget.OpenPoliticsTab,
            tabIndex = tabIndex
        };

        public static CampaignActionRoute OpenDiplomacy(int tabIndex = 0, int focusKingdomId = -1) => new CampaignActionRoute
        {
            target = CampaignActionTarget.OpenDiplomacyTab,
            tabIndex = tabIndex,
            entityId = focusKingdomId
        };

        public static CampaignActionRoute MapView(CampaignMapView view) => new CampaignActionRoute
        {
            target = CampaignActionTarget.SwitchMapView,
            mapView = view
        };

        public static CampaignActionRoute Statistics() => new CampaignActionRoute
        {
            target = CampaignActionTarget.OpenStatistics
        };
    }

    public sealed class CampaignAlertItem
    {
        public AlertSeverity severity;
        public AlertKind kind;
        public string title = string.Empty;
        public string detail = string.Empty;
        public string stateSignature = string.Empty;
        public int entityId = -1;
        public CampaignActionRoute route;
    }

    public sealed class TabUnlockStatus
    {
        public ProgressiveTabId tabId;
        public bool isUnlocked;
        public bool isNewlyUnlocked;
        public string lockedTooltip = string.Empty;
    }

    /// <summary>
    /// Flat JsonUtility-compatible side-car storing dismissed alert StateSignatures and
    /// seen-unlocked progressive UI tabs. Attached via ConditionalWeakTable so CampaignState.cs
    /// remains untouched.
    /// </summary>
    [Serializable]
    public class CampaignAlertStateData
    {
        public List<string> dismissedSignatures = new List<string>();
        public List<int> seenUnlockedTabs = new List<int>();
    }

    public static class CampaignAlertTracker
    {
        private static readonly ConditionalWeakTable<CampaignState, CampaignAlertStateData> Table =
            new ConditionalWeakTable<CampaignState, CampaignAlertStateData>();

        private static readonly ConditionalWeakTable<CampaignState, BoxedFeatureFlags> FlagsTable =
            new ConditionalWeakTable<CampaignState, BoxedFeatureFlags>();

        private sealed class BoxedFeatureFlags
        {
            public CampaignFeatureFlags value;
        }

        public static CampaignAlertStateData GetOrCreate(CampaignState state)
        {
            if (state == null) return new CampaignAlertStateData();
            CampaignAlertStateData data = Table.GetValue(state, _ => new CampaignAlertStateData());
            if (data.dismissedSignatures == null) data.dismissedSignatures = new List<string>();
            if (data.seenUnlockedTabs == null) data.seenUnlockedTabs = new List<int>();
            return data;
        }

        public static bool TryGet(CampaignState state, out CampaignAlertStateData data)
        {
            data = null;
            if (state == null) return false;
            return Table.TryGetValue(state, out data) && data != null;
        }

        public static void Attach(CampaignState state, CampaignAlertStateData data)
        {
            if (state == null) return;
            CampaignAlertStateData clean = data ?? new CampaignAlertStateData();
            if (clean.dismissedSignatures == null) clean.dismissedSignatures = new List<string>();
            if (clean.seenUnlockedTabs == null) clean.seenUnlockedTabs = new List<int>();
            Table.Remove(state);
            Table.Add(state, clean);
        }

        public static CampaignFeatureFlags GetFeatureFlags(CampaignState state)
        {
            if (state == null) return CampaignFeatureFlags.DefaultAllOn;
            if (FlagsTable.TryGetValue(state, out BoxedFeatureFlags boxed) && boxed != null)
                return boxed.value;
            return CampaignFeatureFlags.DefaultAllOn;
        }

        public static void SetFeatureFlags(CampaignState state, CampaignFeatureFlags flags)
        {
            if (state == null) return;
            FlagsTable.Remove(state);
            FlagsTable.Add(state, new BoxedFeatureFlags { value = flags });
        }
    }
}
