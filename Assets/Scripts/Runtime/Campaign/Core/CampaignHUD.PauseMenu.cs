using UnityEngine;
using UnityEngine.UI;

namespace WarGame.Campaign
{
    public partial class CampaignHUD
    {
        private GameObject _pauseMenuRoot;
        private bool _capturedPauseMenuSpeed;
        private int _priorPauseMenuSpeed;

        public bool IsPauseMenuOpen => _pauseMenuRoot != null && _pauseMenuRoot.activeSelf;
        public bool IsSaveModalOpen => SaveSlotModalUI.IsOpen || (_saveModalRoot != null && _saveModalRoot.activeSelf);

        private void BuildCampaignPauseMenu(Transform canvasRoot)
        {
            _pauseMenuRoot = new GameObject("CampaignPauseMenuRoot");
            _pauseMenuRoot.transform.SetParent(canvasRoot, false);
            RectTransform fullRt = _pauseMenuRoot.AddComponent<RectTransform>();
            fullRt.anchorMin = Vector2.zero;
            fullRt.anchorMax = Vector2.one;
            fullRt.offsetMin = Vector2.zero;
            fullRt.offsetMax = Vector2.zero;

            Image dim = _pauseMenuRoot.AddComponent<Image>();
            dim.sprite = _white;
            dim.color = new Color(0.03f, 0.025f, 0.025f, 0.72f);

            RectTransform card = BloodlinesUIHelper.CreatePanel(_pauseMenuRoot.transform, "PauseCard", _theme, _white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-240f, -242f), new Vector2(240f, 242f), useMainMenuFrame: true, redOutline: true);

            BloodlinesUIHelper.CreateText(card, "Header", "Campaign Paused", 30, TextAnchor.MiddleCenter,
                BloodlinesUIHelper.RedHover,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(24f, -64f), new Vector2(-24f, -12f),
                _displayFont, FontStyle.Normal, protectOverflow: true);

            BloodlinesUIHelper.CreateCloseButton(card, _theme, _white, ClosePauseMenu);

            GameObject stackGo = new GameObject("Buttons");
            stackGo.transform.SetParent(card, false);
            RectTransform stackRt = stackGo.AddComponent<RectTransform>();
            stackRt.anchorMin = new Vector2(0.12f, 0.07f);
            stackRt.anchorMax = new Vector2(0.88f, 0.80f);
            stackRt.offsetMin = Vector2.zero;
            stackRt.offsetMax = Vector2.zero;

            VerticalLayoutGroup vlg = stackGo.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 10f;
            vlg.childAlignment = TextAnchor.MiddleCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            BloodlinesButtonSprites b1 = _theme != null ? _theme.button1 : default;
            BloodlinesButtonSprites b3 = _theme != null ? _theme.button3 : default;

            AddPauseBtn(stackRt, "ResumeCampaignBtn", "Resume Campaign", 20, _displayFont, b3, true, 52f, ClosePauseMenu);
            AddPauseBtn(stackRt, "PauseSaveGameBtn", "Save Game", 18, _bodyFont, b1, false, 46f, () =>
            {
                ClosePauseMenu();
                if (SaveSlotModalUI.Instance != null)
                    SaveSlotModalUI.Instance.OpenSaveMode();
                else
                    ToggleQuickSaveModal();
            });
            AddPauseBtn(stackRt, "PauseLoadGameBtn", "Load Game", 18, _bodyFont, b1, false, 46f, () =>
            {
                ClosePauseMenu();
                if (SaveSlotModalUI.Instance != null)
                    SaveSlotModalUI.Instance.OpenLoadMode();
                else
                    ToggleQuickSaveModal();
            });
            AddPauseBtn(stackRt, "PauseOptionsBtn", "Options", 18, _bodyFont, b1, false, 46f, () =>
            {
                if (OptionsMenuUI.Instance != null)
                    OptionsMenuUI.Instance.Open();
            });
            AddPauseBtn(stackRt, "PauseMainMenuBtn", "Return to Main Menu", 18, _bodyFont, b1, false, 46f, () =>
            {
                ClosePauseMenu();
                _manager?.ReturnToMainMenu();
            });

            _pauseMenuRoot.SetActive(false);
        }

        private void AddPauseBtn(Transform parent, string name, string label, int fontSize, Font font,
            BloodlinesButtonSprites set, bool activeRed, float height, UnityEngine.Events.UnityAction onClick)
        {
            StyledButton sb = BloodlinesUIHelper.CreateButton(parent, name, label, fontSize, font, set, _white, activeRed,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, onClick);
            if (sb.button != null)
            {
                LayoutElement le = sb.button.gameObject.AddComponent<LayoutElement>();
                le.preferredHeight = height;
                le.minHeight = height;
            }
            if (sb.label != null)
                FontSizeScaler.Attach(sb.label, fontSize, true);
        }

        public void OpenPauseMenu()
        {
            if (_pauseMenuRoot == null || _pauseMenuRoot.activeSelf) return;

            if (_manager != null && _manager.Sim != null)
            {
                _capturedPauseMenuSpeed = true;
                _priorPauseMenuSpeed = _manager.Sim.SpeedLevel;
                _manager.Sim.SetPaused(true);
            }
            else
            {
                _capturedPauseMenuSpeed = false;
            }

            _pauseMenuRoot.SetActive(true);
            _pauseMenuRoot.transform.SetAsLastSibling();
        }

        public void ClosePauseMenu()
        {
            if (_pauseMenuRoot == null || !_pauseMenuRoot.activeSelf) return;
            _pauseMenuRoot.SetActive(false);

            if (_capturedPauseMenuSpeed && _manager != null && _manager.Sim != null)
            {
                _manager.Sim.SetSpeed(_priorPauseMenuSpeed);
            }
            _capturedPauseMenuSpeed = false;
        }

        public void TogglePauseMenu()
        {
            if (IsPauseMenuOpen) ClosePauseMenu();
            else OpenPauseMenu();
        }

        public void CloseSaveModal()
        {
            if (SaveSlotModalUI.IsOpen)
                SaveSlotModalUI.Instance.Close();
            if (_saveModalRoot != null && _saveModalRoot.activeSelf)
                _saveModalRoot.SetActive(false);
        }
    }
}
