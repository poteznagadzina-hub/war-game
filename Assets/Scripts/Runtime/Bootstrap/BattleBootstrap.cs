using UnityEngine;
using UnityEngine.EventSystems;

namespace WarGame
{
    /// <summary>
    /// Automatically initializes the complete Kriegsspiel battle simulator when any scene plays.
    /// </summary>
    public static class BattleBootstrap
    {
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
