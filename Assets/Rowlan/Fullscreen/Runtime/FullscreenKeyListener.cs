#if UNITY_EDITOR
using System;
using UnityEngine;

namespace Rowlan.Fullscreen
{
    /// <summary>
    /// Invisible MonoBehaviour that catches keybind input when the Game View has focus
    /// during Play Mode. Spawned automatically by FullscreenGameView when Play Mode starts.
    ///
    /// Reads keybinds from FullscreenKeybinds (populated by the editor at spawn time).
    /// Communicates back to the editor via instance delegates to avoid a compile-time
    /// dependency on the Editor assembly. Instance (rather than static) delegates prevent
    /// stale subscriptions from stacking when domain reload is disabled.
    /// </summary>
    public class FullscreenKeyListener : MonoBehaviour
    {
        #region Editor Callbacks

        /// <summary>
        /// Delegate invoked when the toggle or exit key is pressed.
        /// Assigned by FullscreenGameView (editor side) before this component is used.
        /// Instance (not static) to prevent stale subscriptions stacking when
        /// domain reload is disabled.
        /// </summary>
        public Action OnTogglePressed;

        /// <summary>
        /// Delegate invoked to check whether fullscreen is currently active.
        /// Assigned by FullscreenGameView (editor side) before this component is used.
        /// Instance (not static) to prevent stale subscriptions stacking when
        /// domain reload is disabled.
        /// </summary>
        public Func<bool> IsFullscreen;

        /// <summary>
        /// Delegate invoked when the reset key is pressed.
        /// Assigned by FullscreenGameView (editor side) before this component is used.
        /// Forces fullscreen exit and restores the default editor layout.
        /// </summary>
        public Action OnResetPressed;

        #endregion

        #region Cached Keybinds

        private KeyCode toggleKey = KeyCode.F11;
        private KeyCode exitKey = KeyCode.Escape;
        private KeyCode resetKey = KeyCode.None;

        #endregion

        #region Initialization

        private void Awake()
        {
            if (!ResolveAndValidateKeybinds())
            {
                enabled = false;
            }
        }

        public bool ResolveAndValidateKeybinds()
        {
            toggleKey = FullscreenKeybinds.ToggleKey;
            exitKey = FullscreenKeybinds.ExitKey;
            resetKey = FullscreenKeybinds.ResetKey;

            // All keys unbound — nothing to listen for
            if (toggleKey == KeyCode.None && exitKey == KeyCode.None && resetKey == KeyCode.None)
            {
                Debug.LogWarning("[Fullscreen] All keybinds are set to None. Key listener disabled. " +
                                 "Configure keybinds in Edit → Preferences → Rowlan/Fullscreen.");
                return false;
            }

            // Toggle and exit both unbound — user can't control fullscreen via keyboard
            if (toggleKey == KeyCode.None && exitKey == KeyCode.None)
            {
                Debug.LogWarning("[Fullscreen] Toggle and Exit keybinds are both set to None. " +
                                 "Fullscreen can only be controlled via the menu (Tools → Rowlan → Fullscreen).");
            }

            return true;
        }

        #endregion

        #region Input Handling

        private void Update()
        {
            if (resetKey != KeyCode.None && Input.GetKeyDown(resetKey))
            {
                OnResetPressed?.Invoke();
            }
            else if (toggleKey != KeyCode.None && Input.GetKeyDown(toggleKey))
            {
                OnTogglePressed?.Invoke();
            }
            else if (exitKey != KeyCode.None && Input.GetKeyDown(exitKey))
            {
                if (IsFullscreen != null && IsFullscreen())
                    OnTogglePressed?.Invoke();
            }
        }

        #endregion
    }
}
#endif

