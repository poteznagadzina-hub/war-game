using System;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace WarGame
{
    [Serializable]
    public struct BloodlinesButtonSprites
    {
        public Sprite greyDefault;
        public Sprite greyHover;
        public Sprite redDefault;
        public Sprite redHover;
        public Sprite pressed;
        public Sprite disabled;
    }

    /// <summary>
    /// Holds all serialized Alebardium Bloodlines UI sprites, fonts, UI SFX, and medieval music tracks.
    /// Auto-populated at Assets/Resources/UI/BloodlinesUITheme.asset by WarGameThemeBuilder.
    /// </summary>
    [CreateAssetMenu(menuName = "WarGame/Bloodlines UI Theme")]
    public class BloodlinesUITheme : ScriptableObject
    {
        public const string ResourcePath = "UI/BloodlinesUITheme";
        public const string AssetPath = "Assets/Resources/UI/BloodlinesUITheme.asset";

        [Header("Typography")]
        public Font displayFont;
        public Font bodyFont;

        [Header("Frames (9-Sliced)")]
        public Sprite frameBackground;
        public Sprite frameMainMenu;
        public Sprite frameMainMenuRed;
        public Sprite frameOutline;
        public Sprite frameOutlineRed;
        public Sprite frameNotice;
        public Sprite inputFieldBg;
        public Sprite inputFieldRed;

        [Header("Buttons")]
        public BloodlinesButtonSprites button1;
        public BloodlinesButtonSprites button2;
        public BloodlinesButtonSprites button3;

        [Header("Progress Bars & Sliders")]
        public Sprite barEmpty;
        public Sprite barFull;
        public Sprite sliderEmpty;
        public Sprite sliderFull;
        public Sprite sliderHandle;

        [Header("Icons")]
        public Sprite soundOnRed;
        public Sprite soundOnGrey;
        public Sprite soundOffGrey;
        public Sprite soundOffRed;
        public Sprite closeGrey;
        public Sprite closeRed;

        [Header("UI SFX")]
        public AudioClip buttonClickSfx;
        public AudioClip buttonHoverSfx;
        public AudioClip buttonConfirmSfx;
        public AudioClip buttonBackSfx;

        [Header("Medieval Ambient Music")]
        public AudioClip[] deploymentMusic;
        public AudioClip[] battleMusic;
        public AudioClip victoryMusic;
        public AudioClip defeatMusic;

        public static BloodlinesUITheme LoadTheme()
        {
            BloodlinesUITheme theme = Resources.Load<BloodlinesUITheme>(ResourcePath);
#if UNITY_EDITOR
            if (theme == null || theme.frameBackground == null || theme.button1.greyDefault == null)
            {
                if (theme == null)
                {
                    theme = CreateInstance<BloodlinesUITheme>();
                }
                PopulateInEditor(theme);
            }
#endif
            return theme;
        }

#if UNITY_EDITOR
        public static void PopulateInEditor(BloodlinesUITheme t)
        {
            if (t == null) return;

            const string root = "Assets/Alebardium/Bloodlines UI/";

            t.displayFont = AssetDatabase.LoadAssetAtPath<Font>(root + "Fonts/ManufacturingConsent/ManufacturingConsent-Regular.ttf");
            t.bodyFont = AssetDatabase.LoadAssetAtPath<Font>(root + "Fonts/MedievalSharp/MedievalSharp-Regular.ttf");

            t.frameBackground = LoadSprite(root + "Textures/Frame/Frame_background.png");
            t.frameMainMenu = LoadSprite(root + "Textures/Frame/Frame_main_menu.png");
            t.frameMainMenuRed = LoadSprite(root + "Textures/Frame/Frame_main_menu_red.png");
            t.frameOutline = LoadSprite(root + "Textures/Frame/Frame_outline.png");
            t.frameOutlineRed = LoadSprite(root + "Textures/Frame/Frame_outline_red.png");
            t.frameNotice = LoadSprite(root + "Textures/Notice/Frame_notice_v1.png");
            t.inputFieldBg = LoadSprite(root + "Textures/Input Field/Frame_input.png");
            t.inputFieldRed = LoadSprite(root + "Textures/Input Field/Frame_input_red.png");

            t.button1 = new BloodlinesButtonSprites
            {
                greyDefault = LoadSprite(root + "Textures/Button/Button1/Status_Grey_Default.png"),
                greyHover = LoadSprite(root + "Textures/Button/Button1/Status_Grey_Hover.png"),
                redDefault = LoadSprite(root + "Textures/Button/Button1/Status_Red_Default.png"),
                redHover = LoadSprite(root + "Textures/Button/Button1/Status_Red_Hover.png"),
                pressed = LoadSprite(root + "Textures/Button/Button1/Status_Pressed.png"),
                disabled = LoadSprite(root + "Textures/Button/Button1/Status_Disable.png")
            };

            t.button2 = new BloodlinesButtonSprites
            {
                greyDefault = LoadSprite(root + "Textures/Button/Button2/Button2_Status_Grey_Default.png"),
                greyHover = LoadSprite(root + "Textures/Button/Button2/Button2_Status_Grey_Hover.png"),
                redDefault = LoadSprite(root + "Textures/Button/Button2/Button2_Status_Red_Default.png"),
                redHover = LoadSprite(root + "Textures/Button/Button2/Button2_Status_Red_Hover.png"),
                pressed = LoadSprite(root + "Textures/Button/Button2/Button2_Status_Pressed.png"),
                disabled = LoadSprite(root + "Textures/Button/Button2/Button2_Status_Disable.png")
            };

            t.button3 = new BloodlinesButtonSprites
            {
                greyDefault = LoadSprite(root + "Textures/Button/Button3/Button3_Status_Grey_Default.png"),
                greyHover = LoadSprite(root + "Textures/Button/Button3/Button3_Status_Grey_Hover.png"),
                redDefault = LoadSprite(root + "Textures/Button/Button3/Button3_Status_Red_Default.png"),
                redHover = LoadSprite(root + "Textures/Button/Button3/Button3_Status_Red_Hover.png"),
                pressed = LoadSprite(root + "Textures/Button/Button3/Button3_Status_Pressed.png"),
                disabled = LoadSprite(root + "Textures/Button/Button3/Button3_Status_Disable.png")
            };

            t.barEmpty = LoadSprite(root + "Textures/Progress_Bar/Rectangle/Progress_Bar_Rectangle_empty_v1.png");
            t.barFull = LoadSprite(root + "Textures/Progress_Bar/Rectangle/Progress_Bar_Rectangle_full_v1.png");
            t.sliderEmpty = LoadSprite(root + "Textures/Progress_Bar/Rectangle (Segments)/Slider_empty.png");
            t.sliderFull = LoadSprite(root + "Textures/Progress_Bar/Rectangle (Segments)/Slider_full_v1.png");
            t.sliderHandle = LoadSprite(root + "Textures/Progress_Bar/Rectangle (Segments)/Slider_toggler.png");

            t.soundOnRed = LoadSprite(root + "Textures/Icon/Icons.png");
            t.soundOnGrey = LoadSprite(root + "Textures/Icon/Icons-1.png");
            t.soundOffGrey = LoadSprite(root + "Textures/Icon/Icons-2.png");
            t.soundOffRed = LoadSprite(root + "Textures/Icon/Icons-3.png");
            t.closeGrey = LoadSprite(root + "Textures/Icon/Icons-4.png");
            t.closeRed = LoadSprite(root + "Textures/Icon/Icons-5.png");

            const string uiSfxRoot = "Assets/UI Soundpack/WAV/";
            t.buttonClickSfx = AssetDatabase.LoadAssetAtPath<AudioClip>(uiSfxRoot + "Wood Block1.wav");
            t.buttonHoverSfx = AssetDatabase.LoadAssetAtPath<AudioClip>(uiSfxRoot + "Minimalist7.wav");
            t.buttonConfirmSfx = AssetDatabase.LoadAssetAtPath<AudioClip>(uiSfxRoot + "Wood Block3.wav");
            t.buttonBackSfx = AssetDatabase.LoadAssetAtPath<AudioClip>(uiSfxRoot + "Wood Block2.wav");

            DiscoverLoopsMusic(t);
        }

        private static void DiscoverLoopsMusic(BloodlinesUITheme t)
        {
            const string loopsFolder = "Assets/10 Fantasy Medieval Ambient Tracks/Loops";
            if (!AssetDatabase.IsValidFolder(loopsFolder)) return;

            string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { loopsFolder });
            var deploy = new List<AudioClip>();
            var battle = new List<AudioClip>();

            // Order tracks deterministically by track number
            var numbered = new List<KeyValuePair<int, AudioClip>>();
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip == null) continue;
                int num = ParseLeadingTrackNumber(clip.name);
                numbered.Add(new KeyValuePair<int, AudioClip>(num, clip));
            }
            numbered.Sort((a, b) => a.Key.CompareTo(b.Key));

            for (int i = 0; i < numbered.Count; i++)
            {
                int num = numbered[i].Key;
                AudioClip clip = numbered[i].Value;

                if (num == 6 || num == 1)
                    deploy.Add(clip);
                else if (num == 10)
                    t.victoryMusic = clip;
                else if (num == 9)
                    t.defeatMusic = clip;
                else
                    battle.Add(clip);
            }

            // Order deployment with Silverbrook (6) first, Moonspire (1) second
            deploy.Sort((a, b) => ParseLeadingTrackNumber(b.name).CompareTo(ParseLeadingTrackNumber(a.name)));
            t.deploymentMusic = deploy.ToArray();
            t.battleMusic = battle.ToArray();
        }

        private static int ParseLeadingTrackNumber(string name)
        {
            if (string.IsNullOrEmpty(name)) return 999;
            int dot = name.IndexOf('.');
            if (dot > 0 && int.TryParse(name.Substring(0, dot).Trim(), out int n))
                return n;
            return 999;
        }

        private static Sprite LoadSprite(string path)
        {
            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(path);
            if (assets == null) return null;
            for (int i = 0; i < assets.Length; i++)
            {
                if (assets[i] is Sprite spr)
                    return spr;
            }
            return null;
        }
#endif
    }
}
