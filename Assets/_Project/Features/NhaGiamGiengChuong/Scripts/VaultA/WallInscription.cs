using DeadCells.Combat;
using DeadCells.HUD;
using DeadCells.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DeadCells.NhaGiamGiengChuong
{
    /// <summary>
    /// Interactive wall inscription inside VaultA: stays dormant until unlocked after the framing
    /// sequence, displays an [E] prompt while the player stands beneath the tapestry, toggles the
    /// quote banner on Interact, and auto-closes when walking away or when the run ends.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WallInscription : MonoBehaviour
    {
        private const float PromptFadeDuration = 0.14f;
        private const float BannerFadeDuration = 0.16f;
        private const float MinUiSfxCooldown = 0.08f;

        [SerializeField] private string _title;
        [SerializeField, TextArea(2, 6)] private string _body;
        [SerializeField] private bool _startsUnlocked;
        [SerializeField] private LevelRunController _run;
        [SerializeField] private PlayerController _player;
        [SerializeField] private Health _playerHealth;
        [SerializeField] private BoxCollider2D _playerCollider;
        [SerializeField] private BoxCollider2D _triggerZone;
        [SerializeField] private InputActionAsset _inputActions;
        [SerializeField] private string _actionMapName = "Player";
        [SerializeField] private string _interactActionName = "Interact";
        [SerializeField] private GameObject _promptIndicator;
        [SerializeField] private CanvasGroup _promptCanvasGroup;
        [SerializeField] private GameObject _bannerRoot;
        [SerializeField] private CanvasGroup _bannerCanvasGroup;
        [SerializeField] private Text _titleText;
        [SerializeField] private Text _bannerText;
        [SerializeField] private AudioSource _uiAudioSource;
        [SerializeField] private AudioClip _openSfx;
        [SerializeField] private AudioClip _closeSfx;
        [SerializeField] private float _uiSfxVolume = 0.68f;

        private InputAction _interactAction;
        private bool _isUnlocked;
        private bool _isReading;
        private bool _promptVisible;
        private float _promptFadeProgress;
        private float _bannerFadeProgress;
        private float _lastSfxUnscaledTime = -10f;

        public bool IsUnlocked => _isUnlocked;
        public bool IsReading => _isReading;
        public bool PromptVisible => _promptVisible;
        public string Title => _title;
        public string Body => _body;
        public BoxCollider2D TriggerZone => _triggerZone;
        public GameObject PromptIndicator => _promptIndicator;
        public GameObject BannerRoot => _bannerRoot;
        public Text TitleText => _titleText;
        public Text BannerText => _bannerText;
        public AudioClip OpenSfx => _openSfx;
        public AudioClip CloseSfx => _closeSfx;

        public void Configure(
            string title,
            string body,
            LevelRunController run,
            PlayerController player,
            Health playerHealth,
            BoxCollider2D playerCollider,
            BoxCollider2D triggerZone,
            InputActionAsset inputActions,
            GameObject promptIndicator,
            GameObject bannerRoot,
            Text bannerText,
            bool startsUnlocked = false,
            Text titleText = null,
            CanvasGroup promptCanvasGroup = null,
            CanvasGroup bannerCanvasGroup = null,
            AudioSource uiAudioSource = null,
            AudioClip openSfx = null,
            AudioClip closeSfx = null)
        {
            UnsubscribeInput();
            _title = title;
            _body = body;
            _run = run;
            _player = player;
            _playerHealth = playerHealth;
            _playerCollider = playerCollider;
            _triggerZone = triggerZone;
            _inputActions = inputActions;
            _promptIndicator = promptIndicator;
            _promptCanvasGroup = promptCanvasGroup != null
                ? promptCanvasGroup
                : (promptIndicator != null ? promptIndicator.GetComponent<CanvasGroup>() : null);
            _bannerRoot = bannerRoot;
            _bannerCanvasGroup = bannerCanvasGroup != null
                ? bannerCanvasGroup
                : (bannerRoot != null ? bannerRoot.GetComponent<CanvasGroup>() : null);
            _titleText = titleText;
            _bannerText = bannerText;
            _uiAudioSource = uiAudioSource;
            _openSfx = openSfx;
            _closeSfx = closeSfx;
            _startsUnlocked = startsUnlocked;
            _isUnlocked = startsUnlocked;
            _isReading = false;
            _promptVisible = false;
            _promptFadeProgress = 0f;
            _bannerFadeProgress = 0f;
            ApplyBannerText();
            if (isActiveAndEnabled)
                SubscribeInput();
            RefreshState(0f);
        }

        private void Awake()
        {
            _isUnlocked = _startsUnlocked;
            ResolveCanvasGroups();
            ApplyBannerText();
            CloseBanner();
        }

        private void OnEnable()
        {
            ResolveCanvasGroups();
            SubscribeInput();
            RefreshState(0f);
        }

        private void OnDisable()
        {
            UnsubscribeInput();
            CloseBanner();
        }

        private void Update() => RefreshState(Time.unscaledDeltaTime);

        public void Unlock()
        {
            _isUnlocked = true;
            RefreshState(0f);
        }

        public bool TryToggleReading()
        {
            if (!CanInteractNow())
                return false;

            _isReading = !_isReading;
            PlayUiSfx(_isReading ? _openSfx : _closeSfx);
            ApplyBannerText();
            RefreshState(0f);
            return true;
        }

        private void PlayUiSfx(AudioClip clip)
        {
            if (!Application.isPlaying || _uiAudioSource == null || clip == null)
                return;
            if (Time.unscaledTime - _lastSfxUnscaledTime < MinUiSfxCooldown)
                return;
            _lastSfxUnscaledTime = Time.unscaledTime;
            _uiAudioSource.pitch = Random.Range(0.97f, 1.03f);
            _uiAudioSource.PlayOneShot(clip, Mathf.Clamp01(_uiSfxVolume));
        }

        public void RefreshState() => RefreshState(0f);

        private void RefreshState(float deltaTime)
        {
            bool wasPromptVisible = _promptVisible;
            bool wasReading = _isReading;
            bool canInteract = CanInteractNow();
            if (!canInteract && _isReading)
            {
                _isReading = false;
                PlayUiSfx(_closeSfx);
            }

            _promptVisible = canInteract && !_isReading;
            if (_promptIndicator != null && _promptIndicator.activeSelf != _promptVisible)
                _promptIndicator.SetActive(_promptVisible);
            if (_bannerRoot != null && _bannerRoot.activeSelf != _isReading)
                _bannerRoot.SetActive(_isReading);

            if (_promptVisible && !wasPromptVisible)
                _promptFadeProgress = Application.isPlaying ? 0f : 1f;
            else if (!_promptVisible)
                _promptFadeProgress = 0f;

            if (_isReading && !wasReading)
                _bannerFadeProgress = Application.isPlaying ? 0f : 1f;
            else if (!_isReading)
                _bannerFadeProgress = 0f;

            ApplyFade(_promptCanvasGroup, _promptVisible, PromptFadeDuration, deltaTime, ref _promptFadeProgress);
            ApplyFade(_bannerCanvasGroup, _isReading, BannerFadeDuration, deltaTime, ref _bannerFadeProgress);
        }

        private bool CanInteractNow()
        {
            if (!_isUnlocked || _run == null || !_run.IsPlaying)
                return false;
            if (MinimapHud.IsAnyFullMapOpen || Time.timeScale <= 0.001f)
                return false;
            if (_player == null || _player.IsInScriptedSequence)
                return false;
            if (_playerHealth == null || !_playerHealth.IsAlive)
                return false;
            if (_player.RunStats != null && _player.RunStats.IsChoosing)
                return false;
            return IsPlayerInsideTrigger();
        }

        private bool IsPlayerInsideTrigger()
        {
            if (_triggerZone == null || _playerCollider == null)
                return false;
            return _triggerZone.bounds.Intersects(_playerCollider.bounds);
        }

        private void ApplyBannerText()
        {
            if (_titleText != null)
            {
                _titleText.text = _title ?? string.Empty;
                if (_bannerText != null)
                    _bannerText.text = _body ?? string.Empty;
                return;
            }

            if (_bannerText == null)
                return;
            _bannerText.text = string.IsNullOrWhiteSpace(_title) ? _body : $"{_title}\n{_body}";
        }

        private void CloseBanner()
        {
            _isReading = false;
            _promptVisible = false;
            _promptFadeProgress = 0f;
            _bannerFadeProgress = 0f;
            if (_promptIndicator != null)
                _promptIndicator.SetActive(false);
            if (_bannerRoot != null)
                _bannerRoot.SetActive(false);
            ApplyFade(_promptCanvasGroup, false, PromptFadeDuration, 0f, ref _promptFadeProgress);
            ApplyFade(_bannerCanvasGroup, false, BannerFadeDuration, 0f, ref _bannerFadeProgress);
        }

        private void ResolveCanvasGroups()
        {
            if (_promptCanvasGroup == null && _promptIndicator != null)
                _promptCanvasGroup = _promptIndicator.GetComponent<CanvasGroup>();
            if (_bannerCanvasGroup == null && _bannerRoot != null)
                _bannerCanvasGroup = _bannerRoot.GetComponent<CanvasGroup>();
        }

        private static void ApplyFade(CanvasGroup group, bool visible, float duration, float deltaTime, ref float progress)
        {
            if (group == null)
                return;

            group.blocksRaycasts = false;
            group.interactable = false;
            if (!visible)
            {
                group.alpha = 0f;
                return;
            }

            if (!Application.isPlaying)
            {
                progress = 1f;
                group.alpha = 1f;
                return;
            }

            if (deltaTime > 0f && progress < 1f)
                progress = Mathf.Min(1f, progress + deltaTime / duration);

            float inv = 1f - progress;
            group.alpha = 1f - inv * inv * inv;
        }

        private void SubscribeInput()
        {
            if (_interactAction != null || _inputActions == null)
                return;
            var map = _inputActions.FindActionMap(_actionMapName, throwIfNotFound: false);
            _interactAction = map?.FindAction(_interactActionName, throwIfNotFound: false);
            if (_interactAction != null)
                _interactAction.started += OnInteractStarted;
        }

        private void UnsubscribeInput()
        {
            if (_interactAction != null)
                _interactAction.started -= OnInteractStarted;
            _interactAction = null;
        }

        private void OnInteractStarted(InputAction.CallbackContext ctx) => TryToggleReading();
    }
}
