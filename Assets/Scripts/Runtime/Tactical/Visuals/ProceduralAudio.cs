using System.Collections.Generic;
using UnityEngine;

namespace WarGame
{
    /// <summary>
    /// Manages tactical battle SFX, Bloodlines UI hover/click SFX, and crossfaded
    /// medieval ambient music tracks across Deployment, Battle, Victory, and Defeat phases.
    /// </summary>
    public class ProceduralAudio : MonoBehaviour
    {
        private const string PrefMusicVol = "WarGame_MusicVol";
        private const string PrefSfxVol = "WarGame_SfxVol";
        private const string PrefMusicMute = "WarGame_MusicMuted";
        private const string PrefSfxMute = "WarGame_SfxMuted";
        private const float CrossfadeDuration = 1.6f;
        private const float PlaylistCycleSeconds = 135f;

        private readonly List<AudioSource> _sfxPool = new List<AudioSource>();
        private AudioSource _musicA;
        private AudioSource _musicB;
        private bool _usingSourceA = true;
        private float _fadeT = 1f;

        private BloodlinesUITheme _theme;
        private BattlePhase _currentPhase = BattlePhase.Deployment;
        private int _phaseTrackIndex;
        private float _trackElapsed;

        // Tactical synthesized SFX
        private AudioClip _hornClip;
        private AudioClip _dispatchClip;
        private AudioClip _clashClip;
        private AudioClip _arrowClip;
        private AudioClip _chargeClip;
        private AudioClip _routClip;
        private AudioClip _interceptClip;

        // UI SFX (from Assets/UI Soundpack)
        private AudioClip _uiClickClip;
        private AudioClip _uiHoverClip;
        private AudioClip _uiConfirmClip;
        private AudioClip _uiBackClip;

        private float _lastClashTime = -10f;
        private float _lastArrowTime = -10f;
        private float _lastHoverTime = -10f;

        private float _musicVolume = 0.45f;
        private float _sfxVolume = 0.80f;
        private bool _isMusicMuted;
        private bool _isSfxMuted;

        public float MusicVolume
        {
            get => _musicVolume;
            set
            {
                _musicVolume = Mathf.Clamp01(value);
                PlayerPrefs.SetFloat(PrefMusicVol, _musicVolume);
                ApplyMusicVolumes();
            }
        }

        public float SfxVolume
        {
            get => _sfxVolume;
            set
            {
                _sfxVolume = Mathf.Clamp01(value);
                PlayerPrefs.SetFloat(PrefSfxVol, _sfxVolume);
            }
        }

        public bool IsMusicMuted
        {
            get => _isMusicMuted;
            set
            {
                _isMusicMuted = value;
                PlayerPrefs.SetInt(PrefMusicMute, value ? 1 : 0);
                ApplyMusicVolumes();
            }
        }

        public bool IsSfxMuted
        {
            get => _isSfxMuted;
            set
            {
                _isSfxMuted = value;
                PlayerPrefs.SetInt(PrefSfxMute, value ? 1 : 0);
            }
        }

        public bool IsMuted
        {
            get => _isMusicMuted && _isSfxMuted;
            set
            {
                _isMusicMuted = value;
                _isSfxMuted = value;
                PlayerPrefs.SetInt(PrefMusicMute, value ? 1 : 0);
                PlayerPrefs.SetInt(PrefSfxMute, value ? 1 : 0);
                ApplyMusicVolumes();
            }
        }

        public string CurrentTrackName { get; private set; } = "None";

        public void Initialize(BloodlinesUITheme theme = null)
        {
            _theme = theme;
            _musicVolume = PlayerPrefs.GetFloat(PrefMusicVol, 0.45f);
            _sfxVolume = PlayerPrefs.GetFloat(PrefSfxVol, 0.80f);
            _isMusicMuted = PlayerPrefs.GetInt(PrefMusicMute, 0) == 1;
            _isSfxMuted = PlayerPrefs.GetInt(PrefSfxMute, 0) == 1;

            for (int i = 0; i < 6; i++)
            {
                AudioSource src = gameObject.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 0f;
                _sfxPool.Add(src);
            }

            _musicA = gameObject.AddComponent<AudioSource>();
            _musicA.playOnAwake = false;
            _musicA.loop = true;
            _musicA.spatialBlend = 0f;
            _musicA.volume = 0f;

            _musicB = gameObject.AddComponent<AudioSource>();
            _musicB.playOnAwake = false;
            _musicB.loop = true;
            _musicB.spatialBlend = 0f;
            _musicB.volume = 0f;

            _hornClip = CreateHornClip(196f, 293.66f, 0.75f, 0.24f);
            _dispatchClip = CreateNoiseBurstClip(0.08f, 0.18f, 1800f);
            _clashClip = CreateClashClip(0.16f, 0.16f);
            _arrowClip = CreateNoiseBurstClip(0.18f, 0.10f, 3200f);
            _chargeClip = CreateHornClip(146.83f, 220f, 0.45f, 0.20f);
            _routClip = CreateDescendingHornClip(246.94f, 164.81f, 0.6f, 0.22f);
            _interceptClip = CreateAlertChimeClip(0.30f, 0.20f);

            if (_theme != null)
            {
                _uiClickClip = _theme.buttonClickSfx;
                _uiHoverClip = _theme.buttonHoverSfx;
                _uiConfirmClip = _theme.buttonConfirmSfx != null ? _theme.buttonConfirmSfx : _theme.buttonClickSfx;
                _uiBackClip = _theme.buttonBackSfx != null ? _theme.buttonBackSfx : _theme.buttonClickSfx;
            }
        }

        private void Update()
        {
            if (_musicA == null || _musicB == null) return;

            if (_fadeT < 1f)
            {
                _fadeT = Mathf.Min(1f, _fadeT + Time.unscaledDeltaTime / CrossfadeDuration);
                ApplyMusicVolumes();
                if (_fadeT >= 1f)
                {
                    AudioSource outgoing = _usingSourceA ? _musicB : _musicA;
                    if (outgoing.isPlaying) outgoing.Stop();
                }
            }

            AudioClip[] list = GetPlaylistForPhase(_currentPhase);
            if (list != null && list.Length > 1)
            {
                _trackElapsed += Time.unscaledDeltaTime;
                if (_trackElapsed >= PlaylistCycleSeconds)
                {
                    NextMusicTrack();
                }
            }
        }

        public void SetMusicPhase(BattlePhase phase)
        {
            _currentPhase = phase;
            _phaseTrackIndex = 0;
            _trackElapsed = 0f;

            AudioClip[] list = GetPlaylistForPhase(phase);
            if (list == null || list.Length == 0)
            {
                CurrentTrackName = "No Music Assigned";
                return;
            }

            CrossfadeToClip(list[0]);
        }

        public void NextMusicTrack()
        {
            AudioClip[] list = GetPlaylistForPhase(_currentPhase);
            if (list == null || list.Length == 0) return;

            _phaseTrackIndex = (_phaseTrackIndex + 1) % list.Length;
            _trackElapsed = 0f;
            CrossfadeToClip(list[_phaseTrackIndex]);
        }

        private AudioClip[] GetPlaylistForPhase(BattlePhase phase)
        {
            if (_theme == null) return null;
            switch (phase)
            {
                case BattlePhase.Deployment:
                    return _theme.deploymentMusic != null && _theme.deploymentMusic.Length > 0
                        ? _theme.deploymentMusic
                        : _theme.battleMusic;
                case BattlePhase.Battle:
                    return _theme.battleMusic;
                case BattlePhase.Victory:
                    return _theme.victoryMusic != null ? new[] { _theme.victoryMusic } : _theme.battleMusic;
                case BattlePhase.Defeat:
                    return _theme.defeatMusic != null ? new[] { _theme.defeatMusic } : _theme.battleMusic;
                default:
                    return _theme.battleMusic;
            }
        }

        private void CrossfadeToClip(AudioClip clip)
        {
            if (clip == null) return;

            AudioSource active = _usingSourceA ? _musicA : _musicB;
            if (active.isPlaying && active.clip == clip)
            {
                CurrentTrackName = FormatTrackName(clip.name);
                return;
            }

            _usingSourceA = !_usingSourceA;
            AudioSource incoming = _usingSourceA ? _musicA : _musicB;
            incoming.clip = clip;
            incoming.volume = 0f;
            incoming.Play();

            _fadeT = 0f;
            CurrentTrackName = FormatTrackName(clip.name);
        }

        private void ApplyMusicVolumes()
        {
            if (_musicA == null || _musicB == null) return;
            float target = _isMusicMuted ? 0f : _musicVolume;
            if (_usingSourceA)
            {
                _musicA.volume = target * _fadeT;
                _musicB.volume = target * (1f - _fadeT);
            }
            else
            {
                _musicB.volume = target * _fadeT;
                _musicA.volume = target * (1f - _fadeT);
            }
        }

        private static string FormatTrackName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "Unknown";
            return raw.Trim();
        }

        // UI & Tactical SFX
        public void PlayUIClick() => Play(_uiClickClip, 0.85f, Random.Range(0.97f, 1.03f));

        public void PlayUIConfirm() => Play(_uiConfirmClip ?? _uiClickClip, 0.90f, Random.Range(0.98f, 1.02f));

        public void PlayUIBack() => Play(_uiBackClip ?? _uiClickClip, 0.80f, Random.Range(0.97f, 1.03f));

        public void PlayUIHover()
        {
            if (Time.unscaledTime - _lastHoverTime < 0.06f) return;
            _lastHoverTime = Time.unscaledTime;
            Play(_uiHoverClip, 0.65f, Random.Range(0.97f, 1.03f));
        }

        public void PlayHorn() => Play(_hornClip, 1.0f);
        public void PlayCourierDispatch() => Play(_dispatchClip, 0.7f);
        public void PlayCavalryCharge() => Play(_chargeClip, 0.8f);
        public void PlayRoutAlert() => Play(_routClip, 0.85f);
        public void PlayCourierIntercept() => Play(_interceptClip, 0.85f);

        public void PlaySwordClash()
        {
            if (Time.unscaledTime - _lastClashTime < 0.22f) return;
            _lastClashTime = Time.unscaledTime;
            Play(_clashClip, 0.55f, Random.Range(0.92f, 1.12f));
        }

        public void PlayArrowVolley()
        {
            if (Time.unscaledTime - _lastArrowTime < 0.25f) return;
            _lastArrowTime = Time.unscaledTime;
            Play(_arrowClip, 0.5f, Random.Range(0.95f, 1.08f));
        }

        private void Play(AudioClip clip, float vol, float pitch = 1f)
        {
            if (_isSfxMuted || clip == null) return;
            float finalVol = vol * _sfxVolume;
            if (finalVol <= 0.001f) return;

            for (int i = 0; i < _sfxPool.Count; i++)
            {
                if (!_sfxPool[i].isPlaying)
                {
                    _sfxPool[i].pitch = pitch;
                    _sfxPool[i].volume = finalVol;
                    _sfxPool[i].clip = clip;
                    _sfxPool[i].Play();
                    return;
                }
            }
        }

        private static AudioClip CreateHornClip(float freqA, float freqB, float duration, float amp)
        {
            const int sr = 22050;
            int samples = Mathf.CeilToInt(sr * duration);
            float[] data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / sr;
                float env = Mathf.Sin(Mathf.Clamp01(t / 0.08f) * Mathf.PI * 0.5f) *
                            Mathf.Exp(-t * 2.2f);
                float sig = Mathf.Sin(2f * Mathf.PI * freqA * t) * 0.55f
                          + Mathf.Sin(2f * Mathf.PI * freqA * 2f * t) * 0.20f
                          + Mathf.Sin(2f * Mathf.PI * freqB * t) * 0.35f;
                data[i] = Mathf.Clamp(sig * env * amp, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("Horn", samples, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateDescendingHornClip(float startFreq, float endFreq, float duration, float amp)
        {
            const int sr = 22050;
            int samples = Mathf.CeilToInt(sr * duration);
            float[] data = new float[samples];
            float phase = 0f;
            for (int i = 0; i < samples; i++)
            {
                float p = (float)i / samples;
                float freq = Mathf.Lerp(startFreq, endFreq, p);
                phase += 2f * Mathf.PI * freq / sr;
                float env = Mathf.Sin(p * Mathf.PI);
                data[i] = Mathf.Clamp((Mathf.Sin(phase) + 0.3f * Mathf.Sin(phase * 2f)) * env * amp, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("RoutHorn", samples, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateNoiseBurstClip(float duration, float amp, float toneHz)
        {
            const int sr = 22050;
            int samples = Mathf.CeilToInt(sr * duration);
            float[] data = new float[samples];
            System.Random rng = new System.Random(42);
            for (int i = 0; i < samples; i++)
            {
                float p = (float)i / samples;
                float env = (1f - p) * (1f - p);
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                float filt = Mathf.Sin(2f * Mathf.PI * toneHz * i / sr) * 0.35f + noise * 0.65f;
                data[i] = filt * env * amp;
            }
            AudioClip clip = AudioClip.Create("NoiseBurst", samples, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateClashClip(float duration, float amp)
        {
            const int sr = 22050;
            int samples = Mathf.CeilToInt(sr * duration);
            float[] data = new float[samples];
            System.Random rng = new System.Random(101);
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / sr;
                float env = Mathf.Exp(-t * 22f);
                float ring = Mathf.Sin(2f * Mathf.PI * 1420f * t) * 0.45f
                           + Mathf.Sin(2f * Mathf.PI * 2180f * t) * 0.35f;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.35f;
                data[i] = Mathf.Clamp((ring + noise) * env * amp, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("SwordClash", samples, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateAlertChimeClip(float duration, float amp)
        {
            const int sr = 22050;
            int samples = Mathf.CeilToInt(sr * duration);
            float[] data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / sr;
                float freq = t < duration * 0.45f ? 523.25f : 392f;
                float env = Mathf.Exp(-t * 7f);
                data[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * env * amp;
            }
            AudioClip clip = AudioClip.Create("AlertChime", samples, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
