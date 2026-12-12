using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Null-safe animation and hit-flash bridge for Boss Death's Visual child (anchored at footY = -2.0625u).
    /// Drives DeadCells/MobFleshSwapLit2D _Flash via MaterialPropertyBlock without material leaks.
    /// </summary>
    public sealed class DeathAnimatorBridge
    {
        private static readonly int FlashPropertyId = Shader.PropertyToID("_Flash");
        private static readonly int DissolveAmountPropertyId = Shader.PropertyToID("_DissolveAmount");
        private static readonly int VerticalBiasPropertyId = Shader.PropertyToID("_VerticalBias");

        private readonly Animator _animator;
        private readonly SpriteRenderer _spriteRenderer;
        private readonly MaterialPropertyBlock _propertyBlock = new MaterialPropertyBlock();

        private float _flashRemaining;
        private float _flashDuration;
        private float _clipElapsed;

        public string CurrentClipName { get; private set; } = "idle";
        public int CurrentFrameIndex { get; private set; }
        public float AnimSpeed { get; private set; } = 1f;
        public float CurrentFlashIntensity { get; private set; }
        public float CurrentDissolveAmount { get; private set; }
        public float CurrentVerticalBias { get; private set; } = 0.35f;
        public SpriteRenderer SpriteRenderer => _spriteRenderer;
        public Animator Animator => _animator;

        public DeathAnimatorBridge(Animator animator, SpriteRenderer spriteRenderer)
        {
            _animator = animator;
            _spriteRenderer = spriteRenderer;
        }

        public void SetFacing(int facingDirection)
        {
            if (_spriteRenderer != null && facingDirection != 0)
            {
                _spriteRenderer.flipX = facingDirection < 0;
            }
        }

        public void PlayState(string stateName, float speed = 1f)
        {
            if (string.IsNullOrEmpty(stateName))
            {
                return;
            }

            CurrentClipName = stateName;
            CurrentFrameIndex = 0;
            _clipElapsed = 0f;
            AnimSpeed = Mathf.Max(0.01f, speed);

            if (_animator != null && _animator.isActiveAndEnabled && _animator.runtimeAnimatorController != null)
            {
                _animator.speed = AnimSpeed;
                int stateHash = Animator.StringToHash(stateName);
                if (_animator.HasState(0, stateHash))
                {
                    _animator.Play(stateHash, 0, 0f);
                }
            }
        }

        public void PulseHitFlash(float duration = 0.08f)
        {
            _flashDuration = Mathf.Max(0.01f, duration);
            _flashRemaining = _flashDuration;
            ApplyFlash(1f);
        }

        public void ClearHitFlash()
        {
            _flashRemaining = 0f;
            ApplyFlash(0f);
        }

        public void SetDissolve(float amount, float verticalBias = 0.35f)
        {
            CurrentDissolveAmount = Mathf.Clamp01(amount);
            CurrentVerticalBias = Mathf.Clamp01(verticalBias);
            if (_spriteRenderer == null)
            {
                return;
            }

            _spriteRenderer.GetPropertyBlock(_propertyBlock);
            _propertyBlock.SetFloat(DissolveAmountPropertyId, CurrentDissolveAmount);
            _propertyBlock.SetFloat(VerticalBiasPropertyId, CurrentVerticalBias);
            _spriteRenderer.SetPropertyBlock(_propertyBlock);
        }

        public void Tick(float dt)
        {
            if (dt <= 0f)
            {
                return;
            }

            _clipElapsed += dt * AnimSpeed;
            CurrentFrameIndex = Mathf.Max(0, Mathf.FloorToInt(_clipElapsed * 30f));

            if (_flashRemaining > 0f)
            {
                _flashRemaining = Mathf.Max(0f, _flashRemaining - dt);
                float normalized = _flashDuration > 0f ? (_flashRemaining / _flashDuration) : 0f;
                ApplyFlash(normalized);
            }
        }

        private void ApplyFlash(float value)
        {
            CurrentFlashIntensity = Mathf.Clamp01(value);
            if (_spriteRenderer == null)
            {
                return;
            }

            _spriteRenderer.GetPropertyBlock(_propertyBlock);
            _propertyBlock.SetFloat(FlashPropertyId, CurrentFlashIntensity);
            _spriteRenderer.SetPropertyBlock(_propertyBlock);
        }
    }
}
