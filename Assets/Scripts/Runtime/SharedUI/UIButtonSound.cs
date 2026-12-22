using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace WarGame
{
    public enum UIButtonSoundKind
    {
        Standard,
        Confirm,
        Back
    }

    /// <summary>
    /// Plays UI hover and click sound effects on interactive uGUI buttons.
    /// </summary>
    public class UIButtonSound : MonoBehaviour, IPointerEnterHandler, IPointerClickHandler
    {
        public UIButtonSoundKind soundKind = UIButtonSoundKind.Standard;

        private Button _button;

        private void Awake()
        {
            _button = GetComponent<Button>();
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (_button != null && !_button.interactable) return;
            BattleManager.Instance?.Audio?.PlayUIHover();
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (_button != null && !_button.interactable) return;
            ProceduralAudio audio = BattleManager.Instance?.Audio;
            if (audio == null) return;

            switch (soundKind)
            {
                case UIButtonSoundKind.Confirm:
                    audio.PlayUIConfirm();
                    break;
                case UIButtonSoundKind.Back:
                    audio.PlayUIBack();
                    break;
                default:
                    audio.PlayUIClick();
                    break;
            }
        }
    }
}
