using System.Collections.Generic;
using DeadCells.Combat;
using DeadCells.Core.Audio;
using DeadCells.Core.StateMachine;
using DeadCells.HUD;
using DeadCells.VFX;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// SoulUltimate state triggered when SoulLevel >= 6:
    /// Summons 4 DeathChainEntity from Bounds.GetUltimateChainOrigin(0..3) with 6.0s miss timeout + abort if
    /// Player is dead or RunSession.IsEnded. On first grab: turns Player toward Death's destination X,
    /// calls Player.BeginChokeLock, holds fx_AdelechainGrab last frame around Hero, destroys all sickles,
    /// makes Death invulnerable + Super-Armor, moves to (heroX +/- 3.675u, Min(heroCenterY + 4.35u, CeilingY - 2.0625u))
    /// flipping X if outside arena, charges 7.0s (2.4s drain_load -> 4.6s drain_end, 4.0s orb spiral into Bip001 Spine2),
    /// ramps world-space ultiDarkness backdrop behind Actors Clamp(ratio * 3, 0.05, 1), zooms camera to cachedBaseOrtho / 1.2,
    /// hides DarkFantasyHud & BossHealthBarHud. On detonation: EndChokeLock -> clear darkness -> EndFocusOverride ->
    /// HitStop.Slow(0.25, 0.1) -> photosafe flash -> restore HUD -> Souls.ClearAll() -> deals RoundToInt(Max * 0.9) with
    /// BypassDamageFilter = true, BypassInvulnerability = true (STRICTLY THE ONLY CALLSITE IN PRODUCTION CODE),
    /// guarded by !IsRunEnded -> locks AI 2.5s. Guaranteed cleanup on abort/cancel/death/exit.
    /// </summary>
    public sealed class DeathSoulUltimateState : IState
    {
        public enum SubPhase
        {
            None = 0,
            SummoningChains = 1,
            ChargingDrain = 2,
            Completed = 3
        }

        private const int ChainCount = 4;
        private const float DefaultChainMissTimeoutSeconds = 6.0f;
        private const float DefaultChargeSeconds = 7.0f;
        private const float DefaultDrainEndTriggerSeconds = 2.4f;
        private const float DefaultSpiralDurationSeconds = 4.0f;
        private const float DefaultBossHorizontalOffsetUnits = 3.675f;
        private const float DefaultBossVerticalOffsetUnits = 4.35f;
        private const float DefaultHitboxHalfHeightUnits = 2.0625f;
        private const float DefaultZoomDivisor = 1.2f;
        private const float DefaultBaseOrthoSize = 7.0f;
        private const float DefaultNukeMaxHpRatio = 0.9f;
        private const float DefaultPostAiLockSeconds = 2.5f;
        private const float AbortAiLockSeconds = 0.5f;
        private const float DefaultAbortCooldownSeconds = 10.0f;
        private const float HeroCenterOffsetY = 0.8f;
        private const float ExplosionBlastCenterOffsetY = -3.90f;
        private const float ScatterSpeedMinUnitsPerSec = 14f;
        private const float ScatterSpeedMaxUnitsPerSec = 20f;
        private const float ScatterDrag = 0.16f;

        private static readonly Color UltimateFlashColor = new Color(1.0f, 0.0f, 0.0f, 1f); // #FF0000 crimson
        private static readonly Color HeroBlastShockwaveTint = new Color(0.84f, 0.94f, 1.0f, 0.60f);
        private static readonly Color ChainSummonTelegraphFlashColor = new Color(0.45f, 0.82f, 1.0f, 1f);
        public const float SummonDarknessAlpha = 0.22f;
        private const float LiveChainWave1DelayASeconds = 0.48f;
        private const float LiveChainWave1DelayBSeconds = 0.54f;
        private const float LiveChainWave2DelayASeconds = 1.08f;
        private const float LiveChainWave2DelayBSeconds = 1.14f;
        private const float LiveChainMaxReadableSpeedUnitsPerSec = 16.5f;
        private const float LiveChainSummonMaxTurnRateDegPerSec = 12f;
        private const float PostGrabConvergenceMinSpeedUnitsPerSec = 38f;

        private readonly DeathContext _ctx;
        private readonly List<DeathChainEntity> _chains = new List<DeathChainEntity>(ChainCount);
        private readonly List<Vector2> _spawnedChainOrigins = new List<Vector2>(ChainCount);

        private PooledVfx _activeSoulDrainVfx;
        private uint _activeSoulDrainVfxToken;
        private PooledVfx _activeSoulDrainLoopVfx;
        private uint _activeSoulDrainLoopVfxToken;
        private PooledVfx _activeSoulDrainEndVfx;
        private uint _activeSoulDrainEndVfxToken;
        private PooledVfx _activeChainGrabVfx;
        private uint _activeChainGrabVfxToken;
        private SubPhase _subPhase;
        private float _chainTimer;
        private float _chargeTimer;
        private Vector2 _bossDestination;
        private float _cachedBaseOrtho = DefaultBaseOrthoSize;
        private bool _hasGrabbed;
        private bool _drainEndPlayed;
        private bool _cameraOverrideOwned;
        private bool _hudHiddenByUltimate;
        private bool _detonated;

        public SubPhase CurrentSubPhase => _subPhase;
        public IReadOnlyList<DeathChainEntity> ActiveChains => _chains;
        public IReadOnlyList<Vector2> SpawnedChainOrigins => _spawnedChainOrigins;
        public Vector2 BossDestination => _bossDestination;
        public float CurrentDarknessAlpha { get; private set; }
        public float CachedBaseOrthoSize => _cachedBaseOrtho;
        public bool HasGrabbedPlayer => _hasGrabbed;
        public bool AbortedByTimeout { get; private set; }
        public bool AbortedByPlayerDeathOrRunEnd { get; private set; }
        public bool Detonated => _detonated;
        public int LastNukeDamageDealt { get; private set; }
        public bool PlayedDetonateSfx { get; private set; }

        public DeathSoulUltimateState(DeathContext context)
        {
            _ctx = context;
        }

        public void Enter()
        {
            ReleaseAllActiveVfx();
            DisposeAllChains();
            _spawnedChainOrigins.Clear();

            _chainTimer = 0f;
            _chargeTimer = 0f;
            _hasGrabbed = false;
            _drainEndPlayed = false;
            _cameraOverrideOwned = false;
            _hudHiddenByUltimate = false;
            _detonated = false;
            CurrentDarknessAlpha = 0f;
            AbortedByTimeout = false;
            AbortedByPlayerDeathOrRunEnd = false;
            LastNukeDamageDealt = 0;
            PlayedDetonateSfx = false;

            if (!_ctx.IsPlayerAlive || _ctx.IsRunEnded)
            {
                AbortedByPlayerDeathOrRunEnd = true;
                AbortAndComplete();
                return;
            }

            _ctx.HasSuperArmor = true;
            _ctx.IsChargingSkill = false;
            _ctx.ActiveSkillInterruptCallback = null;
            _ctx.Motor.ResetForSkillCharge(zeroVelocity: true);
            _ctx.Animator.PlayState("drain_load");
            _ctx.BurstCloakWisps(26);

            if (_ctx.ScreenFlashOverlay != null)
            {
                _ctx.ScreenFlashOverlay.TryPulse(ChainSummonTelegraphFlashColor, 0.24f, 0.30f);
            }

            _ctx.CameraFollow?.Shake(0.24f, 0.28f);
            CurrentDarknessAlpha = SummonDarknessAlpha;
            _ctx.SetUltiDarknessAlpha(CurrentDarknessAlpha);

            float grabRadius = _ctx.Data != null
                ? _ctx.Data.ChainGrabRadiusUnits
                : DeathChainEntity.DefaultGrabRadiusUnits;
            Transform target = _ctx.Player.transform;
            AudioClip chainLoopClip = _ctx.Data != null ? _ctx.Data.Audio.ChainLoopSfx : null;

            for (int i = 0; i < ChainCount; i++)
            {
                Vector2 origin = ResolveChainOrigin(i);
                _spawnedChainOrigins.Add(origin);
                DeathChainEntity chain = _ctx.SpawnChain(
                    origin,
                    target,
                    grabRadius,
                    OnChainGrabbed,
                    targetOffset: new Vector2(0f, HeroCenterOffsetY),
                    grabVfx: null,
                    grabSfx: null,
                    playLoopSfx: i == 0,
                    loopSfx: chainLoopClip);
                chain.SuppressGrabEffects = true;
                chain.HonorTargetInvulnerability = true;
                chain.EnablePassThroughHomingCutoff = true;
                if (Application.isPlaying)
                {
                    chain.MaxTurnRateDegPerSec = LiveChainSummonMaxTurnRateDegPerSec;
                    chain.SetSpeedOverride(Mathf.Min(chain.SpeedUnitsPerSec, LiveChainMaxReadableSpeedUnitsPerSec));
                    chain.SetLaunchDelay(ResolveLiveChainLaunchDelay(i));
                }
                else
                {
                    chain.MaxTurnRateDegPerSec = DeathChainEntity.DefaultMaxTurnRateDegPerSec;
                }

                _chains.Add(chain);
            }

            _subPhase = SubPhase.SummoningChains;
        }

        public void Exit()
        {
            ReleaseAllActiveVfx();
            if (!_detonated)
            {
                CleanupAfterAbort();
            }
            else
            {
                DisposeAllChains();
                _ctx.IsInvulnerable = false;
                _ctx.HasSuperArmor = false;
            }

            _subPhase = SubPhase.None;
        }

        public void Tick()
        {
            float dt = _ctx.Controller.CurrentTickDt;
            if (dt <= 0f)
            {
                return;
            }

            switch (_subPhase)
            {
                case SubPhase.SummoningChains:
                    TickSummoningChains(dt);
                    break;
                case SubPhase.ChargingDrain:
                    TickChargingDrain(dt);
                    break;
            }
        }

        public void FixedTick() { }

        private void TickSummoningChains(float dt)
        {
            if (!_ctx.IsPlayerAlive || _ctx.IsRunEnded)
            {
                AbortedByPlayerDeathOrRunEnd = true;
                AbortAndComplete();
                return;
            }

            _chainTimer += dt;
            float timeout = _ctx.Data != null ? _ctx.Data.ChainMissTimeoutSeconds : DefaultChainMissTimeoutSeconds;
            if (!_hasGrabbed && _chainTimer >= timeout)
            {
                AbortedByTimeout = true;
                AbortAndComplete();
            }
        }

        private void OnChainGrabbed(DeathChainEntity grabbingChain, Vector2 grabPos)
        {
            if (_hasGrabbed || _subPhase != SubPhase.SummoningChains || !_ctx.IsPlayerAlive || _ctx.IsRunEnded)
            {
                return;
            }

            _hasGrabbed = true;
            _subPhase = SubPhase.ChargingDrain;
            _chargeTimer = 0f;
            _drainEndPlayed = false;

            // Stop chain rattle audio and snap all remaining ungrabbed chains straight onto heroCenter
            // so all 4/4 chains lock taut without orbiting around the bound Hero.
            for (int i = 0; i < _chains.Count; i++)
            {
                DeathChainEntity chain = _chains[i];
                if (chain == null)
                {
                    continue;
                }

                chain.StopLoopSfx();
                if (!ReferenceEquals(chain, grabbingChain) && !chain.HasGrabbed)
                {
                    chain.MaxTurnRateDegPerSec = 0f;
                    chain.HonorTargetInvulnerability = false;
                    chain.ResetHomingLockout();
                    chain.SetLaunchDelay(0f);
                    chain.SetSpeedOverride(Mathf.Max(chain.SpeedUnitsPerSec, PostGrabConvergenceMinSpeedUnitsPerSec));
                }
            }

            Vector2 heroFoot = _ctx.HeroFootPosition;
            Vector2 heroCenter = _ctx.HeroCenterPosition;

            float horizOffset = _ctx.Data != null
                ? _ctx.Data.Ultimate.BossHorizontalOffsetUnits
                : DefaultBossHorizontalOffsetUnits;
            float vertOffset = _ctx.Data != null
                ? _ctx.Data.Ultimate.BossVerticalOffsetUnits
                : DefaultBossVerticalOffsetUnits;
            float halfHeight = _ctx.Data != null
                ? _ctx.Data.HitboxHalfHeightUnits
                : DefaultHitboxHalfHeightUnits;

            int side = _ctx.CenterPosition.x >= heroFoot.x ? 1 : -1;
            float destX = heroFoot.x + side * horizOffset;
            if (destX < _ctx.ArenaLeftX || destX > _ctx.ArenaRightX)
            {
                destX = heroFoot.x - side * horizOffset;
            }

            destX = Mathf.Clamp(destX, _ctx.ArenaLeftX, _ctx.ArenaRightX);
            float destY = Mathf.Min(heroCenter.y + vertOffset, _ctx.CeilingY - halfHeight);
            _bossDestination = new Vector2(destX, destY);

            int playerFacing = destX >= heroFoot.x ? 1 : -1;
            _ctx.Player.BeginChokeLock(heroFoot, playerFacing);

            // DeathChain.hx:235-269: play fx_AdelechainGrab once, then reveal persistent last-frame hold without stacking
            ReleaseHandle(ref _activeChainGrabVfx, ref _activeChainGrabVfxToken);
            if (_ctx.Data != null)
            {
                if (_ctx.Vfx != null && _ctx.Data.Vfx.ChainGrabVfx != null)
                {
                    _activeChainGrabVfx = _ctx.Vfx.PlayHandle(
                        _ctx.Data.Vfx.ChainGrabVfx,
                        heroCenter,
                        flipX: playerFacing < 0,
                        scale: 1.0f);
                    _activeChainGrabVfxToken = _activeChainGrabVfx != null ? _activeChainGrabVfx.PlaybackToken : 0u;
                }

                _ctx.PlaySfx(_ctx.Data.Audio.ChainGrabSfx);
                if (_ctx.Data.SoulUltimate != null)
                {
                    _ctx.PlaySfx(_ctx.Data.SoulUltimate.SfxCharge);
                }
            }

            if (grabbingChain != null)
            {
                grabbingChain.ShowGrabHoldAfterVfx(heroCenter, playerFacing, _activeChainGrabVfx);
            }

            _ctx.DestroyActiveSickles();
            _ctx.IsInvulnerable = true;
            _ctx.HasSuperArmor = true;

            float moveSpeed = _ctx.Data != null && _ctx.Data.SoulUltimate.Speed > 0f
                ? _ctx.Data.SoulUltimate.Speed
                : 2.5f;
            _ctx.Motor.MoveConstantTo(_bossDestination, moveSpeed, _ctx.SpeedMultiplier);
            _ctx.Motor.FaceTarget(heroFoot.x);
            _ctx.Animator.PlayState("drain_load");

            _ctx.SyncChestAnchorPosition();
            ReleaseHandle(ref _activeSoulDrainVfx, ref _activeSoulDrainVfxToken);
            ReleaseHandle(ref _activeSoulDrainLoopVfx, ref _activeSoulDrainLoopVfxToken);
            if (_ctx.Vfx != null && _ctx.Data != null && _ctx.Data.Vfx.SoulDrainVfx != null)
            {
                _activeSoulDrainVfx = _ctx.Vfx.PlayHandle(
                    _ctx.Data.Vfx.SoulDrainVfx,
                    _ctx.ChestWorldPosition,
                    flipX: _ctx.Motor.FacingDirection < 0,
                    scale: 1.15f);
                _activeSoulDrainVfxToken = _activeSoulDrainVfx != null ? _activeSoulDrainVfx.PlaybackToken : 0u;
                if (_activeSoulDrainVfx != null && _ctx.ChestAnchorTransform != null)
                {
                    _activeSoulDrainVfx.AttachTo(_ctx.ChestAnchorTransform, Vector3.zero);
                }
            }

            float spiralDuration = _ctx.Data != null ? _ctx.Data.SpiralDurationSeconds : DefaultSpiralDurationSeconds;
            _ctx.Souls.BeginUltimateSpiral(spiralDuration);

            CurrentDarknessAlpha = Mathf.Max(CurrentDarknessAlpha, SummonDarknessAlpha);
            _ctx.SetUltiDarknessAlpha(CurrentDarknessAlpha);

            if (_ctx.CameraFollow != null)
            {
                if (!_ctx.CameraFollow.IsFocusOverrideActive)
                {
                    Camera cam = _ctx.CameraFollow.GetComponent<Camera>();
                    _cachedBaseOrtho = cam != null && cam.orthographic && cam.orthographicSize > 0f
                        ? cam.orthographicSize
                        : DefaultBaseOrthoSize;
                }

                float zoomDivisor = _ctx.Data != null && _ctx.Data.Ultimate.CameraZoomDivisor > 0f
                    ? _ctx.Data.Ultimate.CameraZoomDivisor
                    : DefaultZoomDivisor;
                Vector2 focusCenter = (_bossDestination + heroCenter) * 0.5f;
                _ctx.CameraFollow.BeginFocusOverride(
                    focusCenter,
                    smoothTime: 0.6f,
                    targetOrthoSize: _cachedBaseOrtho / zoomDivisor);
                _cameraOverrideOwned = true;
            }

            DarkFantasyHud.SetVisible(false);
            if (_ctx.BossHealthBarHud != null)
            {
                _ctx.BossHealthBarHud.SetVisible(false);
            }

            _hudHiddenByUltimate = true;
        }

        private void TickChargingDrain(float dt)
        {
            if (!_ctx.IsPlayerAlive || _ctx.IsRunEnded)
            {
                AbortedByPlayerDeathOrRunEnd = true;
                AbortAndComplete();
                return;
            }

            _chargeTimer += dt;
            float chargeDuration = _ctx.Data != null ? _ctx.Data.UltimateChargeSeconds : DefaultChargeSeconds;
            float drainEndAt = _ctx.Data != null ? _ctx.Data.DrainEndTriggerSeconds : DefaultDrainEndTriggerSeconds;

            float ratio = chargeDuration > 0f ? Mathf.Clamp01(_chargeTimer / chargeDuration) : 1f;
            CurrentDarknessAlpha = Mathf.Clamp(ratio * 3f, SummonDarknessAlpha, 1f);
            _ctx.SetUltiDarknessAlpha(CurrentDarknessAlpha);
            _ctx.TickChestVortex(dt, CurrentDarknessAlpha);

            if (!_drainEndPlayed)
            {
                if (_activeSoulDrainVfx != null && !_activeSoulDrainVfx.IsPlayingToken(_activeSoulDrainVfxToken))
                {
                    _activeSoulDrainVfx = null;
                    _activeSoulDrainVfxToken = 0u;
                    if (_activeSoulDrainLoopVfx == null && _ctx.Vfx != null && _ctx.Data != null && _ctx.Data.Vfx.SoulDrainLoopVfx != null)
                    {
                        _activeSoulDrainLoopVfx = _ctx.Vfx.PlayHandle(
                            _ctx.Data.Vfx.SoulDrainLoopVfx,
                            _ctx.ChestWorldPosition,
                            flipX: _ctx.Motor.FacingDirection < 0,
                            scale: 1.15f);
                        _activeSoulDrainLoopVfxToken = _activeSoulDrainLoopVfx != null ? _activeSoulDrainLoopVfx.PlaybackToken : 0u;
                        if (_activeSoulDrainLoopVfx != null)
                        {
                            _activeSoulDrainLoopVfx.SetLoop(true);
                            if (_ctx.ChestAnchorTransform != null)
                            {
                                _activeSoulDrainLoopVfx.AttachTo(_ctx.ChestAnchorTransform, Vector3.zero);
                            }
                        }
                    }
                }

                if (_ctx.ChestAnchorTransform == null)
                {
                    Vector2 chestPos = _ctx.ChestWorldPosition;
                    if (_activeSoulDrainVfx != null && _activeSoulDrainVfx.IsPlayingToken(_activeSoulDrainVfxToken))
                    {
                        _activeSoulDrainVfx.transform.position = new Vector3(chestPos.x, chestPos.y, _activeSoulDrainVfx.transform.position.z);
                    }

                    if (_activeSoulDrainLoopVfx != null && _activeSoulDrainLoopVfx.IsPlayingToken(_activeSoulDrainLoopVfxToken))
                    {
                        _activeSoulDrainLoopVfx.transform.position = new Vector3(chestPos.x, chestPos.y, _activeSoulDrainLoopVfx.transform.position.z);
                    }
                }
            }

            if (!_drainEndPlayed && _chargeTimer >= drainEndAt)
            {
                _drainEndPlayed = true;
                ReleaseHandle(ref _activeSoulDrainVfx, ref _activeSoulDrainVfxToken);
                ReleaseHandle(ref _activeSoulDrainLoopVfx, ref _activeSoulDrainLoopVfxToken);
                ReleaseHandle(ref _activeSoulDrainEndVfx, ref _activeSoulDrainEndVfxToken);

                _ctx.Animator.PlayState("drain_end");
                if (_ctx.Vfx != null && _ctx.Data != null && _ctx.Data.Vfx.SoulDrainEndVfx != null)
                {
                    _activeSoulDrainEndVfx = _ctx.Vfx.PlayHandle(
                        _ctx.Data.Vfx.SoulDrainEndVfx,
                        _ctx.FootWorldPosition,
                        flipX: _ctx.Motor.FacingDirection < 0,
                        scale: 1.0f);
                    _activeSoulDrainEndVfxToken = _activeSoulDrainEndVfx != null ? _activeSoulDrainEndVfx.PlaybackToken : 0u;
                    if (_activeSoulDrainEndVfx != null && _ctx.BossVisualTransform != null)
                    {
                        _activeSoulDrainEndVfx.AttachTo(
                            _ctx.BossVisualTransform,
                            _ctx.BossVisualFootLocalOffset,
                            syncFlip: true,
                            flipSource: _ctx.BossSpriteRenderer);
                    }
                }
            }

            if (_chargeTimer >= chargeDuration)
            {
                Detonate();
            }
        }

        private void Detonate()
        {
            _detonated = true;
            _subPhase = SubPhase.Completed;

            try
            {
                ReleaseAllActiveVfx();

                // 1. Release Choke lock strictly BEFORE dealing detonation damage
                if (_ctx.Player != null)
                {
                    _ctx.Player.EndChokeLock();
                }

                // 2. Clear darkness overlay and restore camera/HUD
                CurrentDarknessAlpha = 0f;
                _ctx.SetUltiDarknessAlpha(0f);

                if (_cameraOverrideOwned && _ctx.CameraFollow != null)
                {
                    _ctx.CameraFollow.EndFocusOverride(0.4f);
                    _cameraOverrideOwned = false;
                }

                if (_ctx.HitStop != null && _ctx.HitStop.isActiveAndEnabled)
                {
                    _ctx.HitStop.Slow(0.25f, 0.1f);
                }

                if (_ctx.ScreenFlashOverlay != null)
                {
                    _ctx.ScreenFlashOverlay.TryPulse(UltimateFlashColor, 0.25f, 0.50f);
                }

                if (_ctx.CameraFollow != null)
                {
                    _ctx.CameraFollow.Shake(0.6f, 0.4f);
                }

                if (_ctx.Vfx != null && _ctx.Data != null)
                {
                    Vector2 blastPos = _ctx.HeroCenterPosition;
                    if (_ctx.Data.Vfx.SoulBlastExplosionVfx != null)
                    {
                        Vector2 centeredBlastPos = new Vector2(blastPos.x, blastPos.y + ExplosionBlastCenterOffsetY);
                        PooledVfx heroBlast = _ctx.Vfx.PlayHandle(_ctx.Data.Vfx.SoulBlastExplosionVfx, centeredBlastPos, flipX: false, scale: 1.40f);
                        heroBlast?.SetTintOverride(HeroBlastShockwaveTint);
                    }

                    if (_ctx.Data.Vfx.SoulScatterVfx != null)
                    {
                        for (int i = 0; i < 12; i++)
                        {
                            float deg = i * 30f;
                            float rad = deg * Mathf.Deg2Rad;
                            Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
                            Vector2 p = blastPos + dir * 0.75f;
                            float speed = _ctx.Controller.NextRandom(ScatterSpeedMinUnitsPerSec, ScatterSpeedMaxUnitsPerSec);
                            PooledVfx h = _ctx.Vfx.PlayHandle(_ctx.Data.Vfx.SoulScatterVfx, p, flipX: true, angle: deg, scale: 1.20f);
                            if (h != null)
                            {
                                h.SetVelocity(dir * speed, drag: ScatterDrag, orientToVelocity: true);
                                h.SetFlipY(dir.x < 0f);
                            }
                        }
                    }
                }

                _ctx.BurstCloakWisps(30);

                AudioClip detonateClip = _ctx.Data != null
                    ? (_ctx.Data.SoulUltimate?.SfxRelease ?? _ctx.Data.SoulBlast?.SfxRelease ?? _ctx.Data.Audio.BossDieSfx)
                    : null;
                if (detonateClip != null && _ctx.SfxSource != null && _ctx.SfxSource.isActiveAndEnabled)
                {
                    _ctx.PlaySfx(detonateClip, 1f);
                    PlayedDetonateSfx = true;
                }
                else
                {
                    CombatAudioHub.Play(SfxId.GrenadeExplode, 0.95f);
                    PlayedDetonateSfx = true;
                }

                if (_hudHiddenByUltimate)
                {
                    if (IsPlayerAliveForHudRestore())
                    {
                        DarkFantasyHud.SetVisible(true);
                        if (_ctx.BossHealthBarHud != null)
                        {
                            _ctx.BossHealthBarHud.SetVisible(true);
                        }
                    }

                    _hudHiddenByUltimate = false;
                }

                // 3. Clear stolen souls and chains, drop boss invulnerability
                _ctx.Souls.ClearAll();
                DisposeAllChains();
                _ctx.IsInvulnerable = false;
                _ctx.HasSuperArmor = false;
                _ctx.PutSkillOnCooldown(DeathSkillId.SoulUltimate);

                // 4. Deal 90% Player.Health.Max bypass nuke ONLY if RunSession has not ended
                if (!_ctx.IsRunEnded && _ctx.Player != null && _ctx.Player.Health != null && _ctx.Player.Health.IsAlive)
                {
                    float nukeRatio = _ctx.Data != null ? _ctx.Data.NukeMaxHpRatio : DefaultNukeMaxHpRatio;
                    int nukeDamage = Mathf.RoundToInt(_ctx.Player.Health.Max * nukeRatio);
                    int pushDir = _ctx.HeroFootPosition.x >= _ctx.CenterPosition.x ? 1 : -1;

                    // STRICTLY THE ONLY PRODUCTION CALLSITE setting BypassDamageFilter & BypassInvulnerability = true
                    var nukeInfo = new DamageInfo(
                        amount: nukeDamage,
                        direction: pushDir,
                        knockback: 6f,
                        stun: 0f,
                        isCritical: true,
                        source: _ctx.Controller.gameObject,
                        isProjectile: false,
                        isStomp: false,
                        bypassDamageFilter: true,
                        bypassInvulnerability: true);

                    if (_ctx.Player.Health.TakeDamage(nukeInfo))
                    {
                        LastNukeDamageDealt = nukeDamage;
                    }
                }
            }
            finally
            {
                DisposeAllChains();
                _ctx.IsInvulnerable = false;
                _ctx.HasSuperArmor = false;
                CurrentDarknessAlpha = 0f;
                _ctx.SetUltiDarknessAlpha(0f);

                if (_ctx.Player != null && _ctx.Player.IsInForcedLock)
                {
                    _ctx.ReleasePlayerChokeIfActive();
                }

                if (_hudHiddenByUltimate)
                {
                    if (IsPlayerAliveForHudRestore())
                    {
                        DarkFantasyHud.SetVisible(true);
                        if (_ctx.BossHealthBarHud != null)
                        {
                            _ctx.BossHealthBarHud.SetVisible(true);
                        }
                    }

                    _hudHiddenByUltimate = false;
                }
            }

            float postLock = _ctx.Data != null ? _ctx.Data.PostUltimateAiLock : DefaultPostAiLockSeconds;
            _ctx.Controller.CompleteCurrentAction(postLock);
        }

        private void AbortAndComplete()
        {
            CleanupAfterAbort();
            _ctx.Controller.CompleteCurrentAction(AbortAiLockSeconds);
        }

        private void CleanupAfterAbort()
        {
            ReleaseAllActiveVfx();
            DisposeAllChains();
            _ctx.Souls.ClearAll();
            float abortCooldown = _ctx.Data != null && _ctx.Data.SoulUltimate != null && _ctx.Data.SoulUltimate.CooldownSeconds > 0f
                ? _ctx.Data.SoulUltimate.CooldownSeconds
                : DefaultAbortCooldownSeconds;
            _ctx.PutSkillOnCooldown(DeathSkillId.SoulUltimate, abortCooldown);
            _ctx.IsInvulnerable = false;
            _ctx.HasSuperArmor = false;
            CurrentDarknessAlpha = 0f;
            _ctx.SetUltiDarknessAlpha(0f);
            _ctx.ReleasePlayerChokeIfActive();
            _ctx.CancelNonMenuHitStop();

            if (_cameraOverrideOwned && _ctx.CameraFollow != null)
            {
                _ctx.CameraFollow.EndFocusOverride(0f);
                _ctx.CameraFollow.SnapToTarget();
                _cameraOverrideOwned = false;
            }

            if (_hudHiddenByUltimate)
            {
                if (IsPlayerAliveForHudRestore())
                {
                    DarkFantasyHud.SetVisible(true);
                    if (_ctx.BossHealthBarHud != null)
                    {
                        _ctx.BossHealthBarHud.SetVisible(true, immediate: true);
                    }
                }

                _hudHiddenByUltimate = false;
            }
        }

        private bool IsPlayerAliveForHudRestore()
        {
            bool playerAlive = _ctx.Player == null || _ctx.Player.Health == null || _ctx.Player.Health.IsAlive;
            bool runDefeated = _ctx.RunSession != null && _ctx.RunSession.IsDefeated;
            return playerAlive && !runDefeated;
        }

        private void ReleaseAllActiveVfx()
        {
            ReleaseHandle(ref _activeSoulDrainVfx, ref _activeSoulDrainVfxToken);
            ReleaseHandle(ref _activeSoulDrainLoopVfx, ref _activeSoulDrainLoopVfxToken);
            ReleaseHandle(ref _activeSoulDrainEndVfx, ref _activeSoulDrainEndVfxToken);
            ReleaseHandle(ref _activeChainGrabVfx, ref _activeChainGrabVfxToken);
        }

        private static void ReleaseHandle(ref PooledVfx handle, ref uint token)
        {
            if (handle != null)
            {
                handle.StopAndRelease(token);
                handle = null;
            }

            token = 0u;
        }

        private void DisposeAllChains()
        {
            for (int i = _chains.Count - 1; i >= 0; i--)
            {
                DeathChainEntity chain = _chains[i];
                if (chain != null)
                {
                    chain.DisposeChain();
                }
            }

            _chains.Clear();
        }

        private static float ResolveLiveChainLaunchDelay(int cornerIndex)
        {
            // Staggered diagonal pairs with 0.54s rhythm separation (> 0.37s Roll cooldown):
            // Wave 1: Bottom-Left (1) & Top-Right (2); Wave 2: Top-Left (3) & Bottom-Right (0).
            switch (cornerIndex)
            {
                case 1:
                    return LiveChainWave1DelayASeconds;
                case 2:
                    return LiveChainWave1DelayBSeconds;
                case 3:
                    return LiveChainWave2DelayASeconds;
                default:
                    return LiveChainWave2DelayBSeconds;
            }
        }

        private Vector2 ResolveChainOrigin(int index)
        {
            if (_ctx.Bounds != null)
            {
                return _ctx.Bounds.GetUltimateChainOrigin(index);
            }

            switch (index)
            {
                case 0:
                    return new Vector2(_ctx.ArenaRightX + DeathArenaBounds.RightChainOffsetX, _ctx.FloorY + DeathArenaBounds.LowChainOffsetY);
                case 1:
                    return new Vector2(_ctx.ArenaLeftX + DeathArenaBounds.LeftChainOffsetX, _ctx.FloorY + DeathArenaBounds.LowChainOffsetY);
                case 2:
                    return new Vector2(_ctx.ArenaRightX + DeathArenaBounds.RightChainOffsetX, _ctx.FloorY + DeathArenaBounds.HighChainOffsetY);
                default:
                    return new Vector2(_ctx.ArenaLeftX + DeathArenaBounds.LeftChainOffsetX, _ctx.FloorY + DeathArenaBounds.HighChainOffsetY);
            }
        }
    }
}
