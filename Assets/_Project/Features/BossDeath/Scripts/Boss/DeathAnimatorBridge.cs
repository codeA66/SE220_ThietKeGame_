using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Null-safe animation and hit-flash bridge for Boss Death's Visual child (anchored at footY = -2.0625u).
    /// Drives DeadCells/MobFleshSwapLit2D _Flash via MaterialPropertyBlock without material leaks.
    /// Tracks exact clip frame counts, durations, modulo frame wrap (VFX-19), and recovery clip state
    /// deterministically in both EditMode headless tests and Unity PlayMode.
    /// </summary>
    public sealed class DeathAnimatorBridge
    {
        private readonly struct ClipSpec
        {
            public readonly int FrameCount;
            public readonly float BaseDurationSeconds;
            public readonly bool IsLooping;
            public readonly float FrameRate;

            public ClipSpec(int frameCount, float baseDurationSeconds, bool isLooping, float frameRate = BaseClipFps)
            {
                FrameCount = Mathf.Max(1, frameCount);
                BaseDurationSeconds = Mathf.Max(0f, baseDurationSeconds);
                IsLooping = isLooping;
                FrameRate = frameRate > 0f ? frameRate : BaseClipFps;
            }
        }

        public const string DeathLoopStateName = "death_loop";
        public const string DeathProneLoopStateName = "death_prone_loop";

        private const float BaseClipFps = 30f;
        private static readonly int DeathProneLoopStateHash = Animator.StringToHash(DeathProneLoopStateName);
        private static readonly int P2MoveStateHash = Animator.StringToHash("p2_move");
        private static readonly int P2WalkStateHash = Animator.StringToHash("p2_walk");
        private static readonly int FlashPropertyId = Shader.PropertyToID("_Flash");
        private static readonly int DissolveAmountPropertyId = Shader.PropertyToID("_DissolveAmount");
        private static readonly int VerticalBiasPropertyId = Shader.PropertyToID("_VerticalBias");

        // Canonical 40-clip Adele frame counts at 30 fps (matching BossDeathAssetImporter) so headless EditMode
        // tests without a RuntimeAnimatorController resolve exact clip durations and looping flags.
        private static readonly Dictionary<string, ClipSpec> DefaultClipSpecs = new Dictionary<string, ClipSpec>(StringComparer.OrdinalIgnoreCase)
        {
            { "idle", new ClipSpec(51, 51f / BaseClipFps, true) },
            { "hacheMenu", new ClipSpec(33, 33f / BaseClipFps, true) },
            { "death_loop", new ClipSpec(6, 6f / BaseClipFps, true) },
            { DeathProneLoopStateName, new ClipSpec(6, 0.75f, true, 8f) },
            { "implosion_loop", new ClipSpec(11, 11f / BaseClipFps, true) },
            { "taunt_loop", new ClipSpec(39, 39f / BaseClipFps, true) },
            { "walk", new ClipSpec(30, 30f / BaseClipFps, true) },
            { "walkBack", new ClipSpec(30, 30f / BaseClipFps, true) },
            { "fauchageDown_charge", new ClipSpec(2, 2f / BaseClipFps, true) },
            { "fauchageUp_charge", new ClipSpec(2, 2f / BaseClipFps, true) },
            { "lanceFaux_charge", new ClipSpec(1, 1f / BaseClipFps, true) },
            { "lanceFauxDash_charge", new ClipSpec(22, 22f / BaseClipFps, true) },
            { "teteChercheuse_charge", new ClipSpec(2, 2f / BaseClipFps, true) },
            { "explosion_charge", new ClipSpec(2, 2f / BaseClipFps, true) },
            { "drain_load", new ClipSpec(30, 30f / BaseClipFps, true) },

            { "death_start", new ClipSpec(14, 14f / BaseClipFps, false) },
            { "drain_end", new ClipSpec(153, 153f / BaseClipFps, false) },
            { "explosion_end", new ClipSpec(21, 21f / BaseClipFps, false) },
            { "explosion_load", new ClipSpec(32, 32f / BaseClipFps, false) },
            { "fauchageDown_deleteSythe", new ClipSpec(9, 9f / BaseClipFps, false) },
            { "fauchageDown_end", new ClipSpec(25, 25f / BaseClipFps, false) },
            { "fauchageDown_load", new ClipSpec(9, 9f / BaseClipFps, false) },
            { "fauchageUp_deleteSythe", new ClipSpec(7, 7f / BaseClipFps, false) },
            { "fauchageUp_end", new ClipSpec(23, 23f / BaseClipFps, false) },
            { "fauchageUp_load", new ClipSpec(12, 12f / BaseClipFps, false) },
            { "hacheMenu_deleteSythe", new ClipSpec(11, 11f / BaseClipFps, false) },
            { "hacheMenu_load", new ClipSpec(34, 34f / BaseClipFps, false) },
            { "implosion", new ClipSpec(61, 61f / BaseClipFps, false) },
            { "invocation_start", new ClipSpec(33, 33f / BaseClipFps, false) },
            { "lanceFaux_end", new ClipSpec(8, 8f / BaseClipFps, false) },
            { "lanceFaux_endNoSythe", new ClipSpec(8, 8f / BaseClipFps, false) },
            { "lanceFaux_load", new ClipSpec(25, 25f / BaseClipFps, false) },
            { "lanceFauxDash_load", new ClipSpec(18, 18f / BaseClipFps, false) },
            { "scream", new ClipSpec(46, 46f / BaseClipFps, false) },
            { "stun", new ClipSpec(33, 33f / BaseClipFps, false) },
            { "taunt_start", new ClipSpec(60, 60f / BaseClipFps, false) },
            { "teteChercheuse_end", new ClipSpec(19, 19f / BaseClipFps, false) },
            { "teteChercheuse_load", new ClipSpec(31, 31f / BaseClipFps, false) },
            { "walk_flipSide", new ClipSpec(11, 11f / BaseClipFps, false) },
            { "walk_toIdle", new ClipSpec(8, 8f / BaseClipFps, false) },
            { "walkBack_toIdle", new ClipSpec(8, 8f / BaseClipFps, false) },

            // Canonical 24-state Phase 2 (Storm-Crowned Eclipse) specs synced with tools/phase2_sprite_manifest.json
            { "p2_idle", new ClipSpec(16, 1.333f, true, 16f / 1.333f) },
            { "p2_walk", new ClipSpec(10, 0.70f, true, 10f / 0.70f) },
            { "p2_walkBack", new ClipSpec(10, 0.70f, true, 10f / 0.70f) },
            { "p2_move", new ClipSpec(10, 0.70f, true, 10f / 0.70f) }, // Backward-compat alias for p2_walk
            { "p2_awaken", new ClipSpec(12, 0.90f, false, 12f / 0.90f) },
            { "p2_overdrive_scream", new ClipSpec(10, 0.95f, false, 10f / 0.95f) },
            { "p2_ult_conduct", new ClipSpec(10, 0.80f, true, 10f / 0.80f) },
            { "p2_ult_overheat", new ClipSpec(8, 0.80f, true, 8f / 0.80f) },
            { "p2_stun", new ClipSpec(8, 0.64f, true, 8f / 0.64f) },
            { "p2_true_defeat", new ClipSpec(10, 1.15f, false, 10f / 1.15f) },
            { "p2_dive_load", new ClipSpec(6, 0.42f, false, 6f / 0.42f) },
            { "p2_dive_charge", new ClipSpec(2, 0.16f, true, 2f / 0.16f) },
            { "p2_dive", new ClipSpec(12, 0.72f, false, 12f / 0.72f) },
            { "p2_spire_load", new ClipSpec(8, 0.54f, false, 8f / 0.54f) },
            { "p2_spire_charge", new ClipSpec(2, 0.16f, true, 2f / 0.16f) },
            { "p2_spire", new ClipSpec(8, 0.66f, false, 8f / 0.66f) },
            { "p2_blink_load", new ClipSpec(6, 0.38f, false, 6f / 0.38f) },
            { "p2_blink_charge", new ClipSpec(2, 0.14f, true, 2f / 0.14f) },
            { "p2_blink_reap", new ClipSpec(11, 0.64f, false, 11f / 0.64f) },
            { "p2_cross_load", new ClipSpec(8, 0.52f, false, 8f / 0.52f) },
            { "p2_cross_charge", new ClipSpec(4, 0.26f, true, 4f / 0.26f) },
            { "p2_cross_rend", new ClipSpec(10, 0.68f, false, 10f / 0.68f) },
            { "p2_lance_load", new ClipSpec(7, 0.48f, false, 7f / 0.48f) },
            { "p2_lance_charge", new ClipSpec(3, 0.18f, true, 3f / 0.18f) },
            { "p2_lance_strike", new ClipSpec(7, 0.56f, false, 7f / 0.56f) }
        };

        private static readonly HashSet<string> RecoveryClipNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "fauchageDown_end",
            "fauchageDown_deleteSythe",
            "fauchageUp_end",
            "fauchageUp_deleteSythe",
            "hacheMenu_deleteSythe",
            "explosion_end",
            "lanceFaux_end",
            "lanceFaux_endNoSythe",
            "teteChercheuse_end",
            "p2_dive",
            "p2_spire",
            "p2_blink_reap",
            "p2_cross_rend",
            "p2_lance_strike"
        };

        private readonly Animator _animator;
        private readonly SpriteRenderer _spriteRenderer;
        private readonly MaterialPropertyBlock _propertyBlock = new MaterialPropertyBlock();
        private readonly Dictionary<string, ClipSpec> _runtimeClipSpecs;

        private float _flashRemaining;
        private float _flashDuration;
        private float _clipElapsed;
        private ClipSpec _currentClipSpec = new ClipSpec(51, 51f / BaseClipFps, true);

        public string CurrentClipName { get; private set; } = "idle";
        public int CurrentFrameIndex { get; private set; }
        public float AnimSpeed { get; private set; } = 1f;
        public float CurrentFlashIntensity { get; private set; }
        public float CurrentClipDurationSeconds { get; private set; } = 51f / BaseClipFps;
        public bool IsRecoveryClipActive => RecoveryClipNames.Contains(CurrentClipName) && !IsCurrentStateFinished();
        public float CurrentDissolveAmount { get; private set; }
        public float CurrentVerticalBias { get; private set; } = 0.35f;
        public SpriteRenderer SpriteRenderer => _spriteRenderer;
        public Animator Animator => _animator;
        public bool HasProneCorpseState =>
            _animator != null &&
            _animator.isActiveAndEnabled &&
            _animator.runtimeAnimatorController != null &&
            _animator.HasState(0, DeathProneLoopStateHash);

        public DeathAnimatorBridge(Animator animator, SpriteRenderer spriteRenderer)
        {
            _animator = animator;
            _spriteRenderer = spriteRenderer;
            _runtimeClipSpecs = BuildRuntimeClipSpecs(animator);
            _currentClipSpec = ResolveClipSpec("idle");
            CurrentClipDurationSeconds = _currentClipSpec.BaseDurationSeconds / AnimSpeed;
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
            _currentClipSpec = ResolveClipSpec(stateName);
            CurrentClipDurationSeconds = _currentClipSpec.BaseDurationSeconds / AnimSpeed;

            if (_animator != null && _animator.isActiveAndEnabled && _animator.runtimeAnimatorController != null)
            {
                _animator.speed = AnimSpeed;
                int stateHash = Animator.StringToHash(stateName);
                if (_animator.HasState(0, stateHash))
                {
                    _animator.Play(stateHash, 0, 0f);
                }
                else if (stateHash == P2MoveStateHash && _animator.HasState(0, P2WalkStateHash))
                {
                    _animator.Play(P2WalkStateHash, 0, 0f);
                }
            }
        }

        /// <summary>
        /// Plays the BottomCenter-pivoted prone corpse loop ("death_prone_loop") if present in the active
        /// AnimatorController; otherwise falls back cleanly to "death_loop" so minimal test controllers never error.
        /// Returns true when "death_prone_loop" was selected.
        /// </summary>
        public bool PlayProneCorpseLoop(float speed = 1f)
        {
            if (HasProneCorpseState)
            {
                PlayState(DeathProneLoopStateName, speed);
                if (_animator != null && _animator.isActiveAndEnabled)
                {
                    _animator.Update(0f);
                }

                return true;
            }

            PlayState(DeathLoopStateName, speed);
            if (_animator != null && _animator.isActiveAndEnabled)
            {
                _animator.Update(0f);
            }

            return false;
        }

        public bool IsCurrentStateFinished()
        {
            if (_currentClipSpec.IsLooping)
            {
                return false;
            }

            if (_currentClipSpec.BaseDurationSeconds <= 0f)
            {
                return true;
            }

            return _clipElapsed >= _currentClipSpec.BaseDurationSeconds - 1e-4f;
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

        // Changes the speed of the clip already playing, without restarting it (PlayState restarts at frame 0).
        public void SetAnimSpeed(float speed)
        {
            AnimSpeed = Mathf.Max(0.01f, speed);
            CurrentClipDurationSeconds = _currentClipSpec.BaseDurationSeconds / AnimSpeed;
            if (_animator != null && _animator.isActiveAndEnabled)
            {
                _animator.speed = AnimSpeed;
            }
        }

        public void Tick(float dt)
        {
            if (dt <= 0f)
            {
                return;
            }

            _clipElapsed += dt * AnimSpeed;
            int rawFrame = Mathf.Max(0, Mathf.FloorToInt(_clipElapsed * _currentClipSpec.FrameRate));
            if (_currentClipSpec.FrameCount > 0)
            {
                CurrentFrameIndex = _currentClipSpec.IsLooping
                    ? (rawFrame % _currentClipSpec.FrameCount)
                    : Mathf.Min(rawFrame, _currentClipSpec.FrameCount - 1);
            }
            else
            {
                CurrentFrameIndex = rawFrame;
            }

            if (_flashRemaining > 0f)
            {
                _flashRemaining = Mathf.Max(0f, _flashRemaining - dt);
                float normalized = _flashDuration > 0f ? (_flashRemaining / _flashDuration) : 0f;
                ApplyFlash(normalized);
            }
        }

        private ClipSpec ResolveClipSpec(string stateName)
        {
            if (_runtimeClipSpecs != null && _runtimeClipSpecs.TryGetValue(stateName, out ClipSpec runtimeSpec))
            {
                return runtimeSpec;
            }

            if (DefaultClipSpecs.TryGetValue(stateName, out ClipSpec defaultSpec))
            {
                return defaultSpec;
            }

            return new ClipSpec(1, 1f / BaseClipFps, false);
        }

        private static Dictionary<string, ClipSpec> BuildRuntimeClipSpecs(Animator animator)
        {
            if (animator == null || animator.runtimeAnimatorController == null)
            {
                return null;
            }

            AnimationClip[] clips = animator.runtimeAnimatorController.animationClips;
            if (clips == null || clips.Length == 0)
            {
                return null;
            }

            var map = new Dictionary<string, ClipSpec>(clips.Length, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < clips.Length; i++)
            {
                AnimationClip clip = clips[i];
                if (clip == null || string.IsNullOrEmpty(clip.name))
                {
                    continue;
                }

                string stateKey = clip.name.StartsWith("BossDeath_", StringComparison.OrdinalIgnoreCase)
                    ? clip.name.Substring("BossDeath_".Length)
                    : clip.name;
                float fps = clip.frameRate > 0f ? clip.frameRate : BaseClipFps;
                int frames = Mathf.Max(1, Mathf.RoundToInt(clip.length * fps));
                float duration = clip.length > 0f ? clip.length : (frames / fps);
                map[stateKey] = new ClipSpec(frames, duration, clip.isLooping, fps);
            }

            return map;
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
