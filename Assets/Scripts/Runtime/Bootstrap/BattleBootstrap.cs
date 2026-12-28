using UnityEngine;
using UnityEngine.EventSystems;

namespace WarGame
{
    /// <summary>
    /// Automatically initializes the complete Kriegsspiel battle simulator when any scene plays.
    /// </summary>
    public static class BattleBootstrap
    {
        private static BattlefieldMap _battlefieldMap;
        private static CameraController2D _cameraController;
        private static MapCreatorController _mapCreatorController;
        private static MapCreatorUI _mapCreatorUI;

        public static bool IsMapCreatorOpen => _mapCreatorController != null && _mapCreatorController.IsOpen;

        public static void OpenMapCreator()
        {
            if (_mapCreatorController == null) return;
            _mapCreatorController.Open();
        }

        public static void CloseMapCreator()
        {
            if (_mapCreatorController != null)
                _mapCreatorController.Close();
            _cameraController?.ResetToTacticalView();
            BattleManager.Instance?.OpenMainMenu();
        }

        public static void LaunchSkirmishWithCustomMap(MapLayout layout, ArmyPreset preset = null)
        {
            if (layout == null || _battlefieldMap == null || BattleManager.Instance == null)
                return;

            if (_mapCreatorController != null && _mapCreatorController.IsOpen)
                _mapCreatorController.Close();

            BattleManager mgr = BattleManager.Instance;
            ArmyPreset chosen = preset ?? mgr.PresetStore.GetDefaultPreset();
            _battlefieldMap.SetPendingCustomLayout(CustomMapStore.CloneLayout(layout));
            _cameraController?.ResetToTacticalView();
            mgr.StartDeploymentWithPreset(chosen);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void OnAfterSceneLoad()
        {
            if (Object.FindAnyObjectByType<BattleManager>() != null)
                return;

            // Disable default 3D Directional Light from SampleScene if present so 2D sprites stay unlit
            Light[] lights = Object.FindObjectsByType<Light>();
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i].type == LightType.Directional)
                {
                    lights[i].gameObject.SetActive(false);
                }
            }

            // Ensure EventSystem exists for uGUI interaction
            if (Object.FindAnyObjectByType<EventSystem>() == null)
            {
                GameObject esGo = new GameObject("EventSystem");
                esGo.AddComponent<EventSystem>();
                esGo.AddComponent<StandaloneInputModule>();
            }

            GameObject root = new GameObject("WarGameRoot");
            GameSettingsStore.Load();

            BloodlinesUITheme uiTheme = BloodlinesUITheme.LoadTheme();

            BattlefieldMap map = root.AddComponent<BattlefieldMap>();
            _battlefieldMap = map;
            int initialSeed = (System.Guid.NewGuid().GetHashCode() & 0x7FFFFFFF) % 8999999 + 100000;
            Font labelFont = uiTheme != null && uiTheme.bodyFont != null ? uiTheme.bodyFont : ProceduralArt.GetGameFont();
            map.Initialize(initialSeed, labelFont, createVisual: true);

            ProceduralAudio audio = root.AddComponent<ProceduralAudio>();
            audio.Initialize(uiTheme);

            CourierSystem couriers = root.AddComponent<CourierSystem>();
            EnemyCommanderAI enemyAI = root.AddComponent<EnemyCommanderAI>();

            FogOfWarRenderer fog = root.AddComponent<FogOfWarRenderer>();
            fog.Initialize();

            CameraController2D camCtrl = root.AddComponent<CameraController2D>();
            _cameraController = camCtrl;
            camCtrl.Initialize();

            BattleInputController input = root.AddComponent<BattleInputController>();
            input.Initialize();

            BattleManager mgr = root.AddComponent<BattleManager>();
            mgr.Initialize(map, couriers, enemyAI, audio, fog);

            BattleHUD hud = root.AddComponent<BattleHUD>();
            hud.Initialize(input, camCtrl, uiTheme);

            UiScaleController uiScale = root.AddComponent<UiScaleController>();

            OptionsMenuUI optionsMenu = root.AddComponent<OptionsMenuUI>();
            optionsMenu.Initialize(hud.CanvasTransform, uiTheme);

            MainMenuUI mainMenu = root.AddComponent<MainMenuUI>();
            mainMenu.Initialize(hud.CanvasTransform, uiTheme, hud);

            ArmyCreatorUI armyCreator = root.AddComponent<ArmyCreatorUI>();
            armyCreator.Initialize(hud.CanvasTransform, uiTheme);

            MapCreatorController mapCreator = root.AddComponent<MapCreatorController>();
            mapCreator.Initialize(map, camCtrl);
            _mapCreatorController = mapCreator;

            MapCreatorUI mapCreatorUI = root.AddComponent<MapCreatorUI>();
            mapCreatorUI.Initialize(hud.CanvasTransform, uiTheme, mapCreator);
            _mapCreatorUI = mapCreatorUI;

            SkillTreeUI skillTreeUI = root.AddComponent<SkillTreeUI>();
            skillTreeUI.Initialize(hud.CanvasTransform, uiTheme);

            Campaign.CampaignManager campaignMgr = root.AddComponent<Campaign.CampaignManager>();
            campaignMgr.Initialize(hud.CanvasTransform, uiTheme, hud);

            SaveSlotModalUI saveSlotModal = root.AddComponent<SaveSlotModalUI>();
            saveSlotModal.Initialize(hud.CanvasTransform, uiTheme);

            TutorialOverlayCardUI tutorialOverlay = root.AddComponent<TutorialOverlayCardUI>();
            tutorialOverlay.Initialize(hud.CanvasTransform, uiTheme);

            GameSettingsStore.ApplyAllOnStartup();
            uiScale.ApplyNow();
        }
    }
}
