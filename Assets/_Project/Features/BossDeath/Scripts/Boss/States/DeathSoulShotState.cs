using System;
using System.Collections.Generic;
using DeadCells.Core.StateMachine;
using DeadCells.VFX;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Stage 1-3 SoulShot skill (Death.hx:919, 942):
    /// Stops 0.2s (ResetForSkillCharge(true)), faces Player, charges 1.2s ->
    /// over 0.8s fires 5 HomingSoulProjectiles at 0.19s / speedMul cadence (t = 0.00..0.76s, lifetime 2.0s)
    /// from Context.ShootPosition at exact Unity (+Y up) fan angles:
    ///   facing > 0: -PI/8 + i*PI/12 (-22.5, -7.5, +7.5, +22.5, +37.5 deg)
    ///   facing < 0: PI + PI/8 - i*PI/12 (202.5, 187.5, 172.5, 157.5, 142.5 deg)
    /// Locks AI 0.75-1.5s on completion (0.6s on interrupt). Supports follow-up mode from ScytheThrow.
    /// </summary>
    public sealed class DeathSoulShotState : IState
    {
        public enum SubPhase
        {
            None = 0,
            StopDelay = 1,
            Charge = 2,
            Shooting = 3
        }

        public const int ShotCount = 5;
        private const float StopDelaySeconds = 0.2f;
        private const float DefaultChargeSeconds = 1.2f;
        private const float DefaultShootDurationSeconds = 0.8f;
        private const float DefaultShotIntervalSeconds = 0.19f;
        private const float DefaultInterruptLockSeconds = 0.6f;
        private const float HitFrameLeadSeconds = 6f / 60f;

        private readonly DeathContext _ctx;
        private readonly List<float> _lastFiredAnglesRad = new List<float>(ShotCount);
        private readonly List<float> _lastFiredTimestamps = new List<float>(ShotCount);
        private readonly List<HomingSoulProjectile> _lastFiredProjectiles = new List<HomingSoulProjectile>(ShotCount);

        private PooledVfx _activeChargeVfx;
        private uint _activeChargeVfxToken;
        private SubPhase _subPhase;
        private float _phaseTimer;
        private float _chargeDuration;
        private float _shootDuration;
        private float _shotInterval;
        private int _shotsFired;
        private int _lockedFacing = 1;
        private bool _chargeLoopStarted;
        private bool _endAnimTriggered;
        private bool _isFollowUp;
        private Action _followUpComplete;

        public SubPhase CurrentSubPhase => _subPhase;
        public int ShotsFiredThisCast => _shotsFired;
        public IReadOnlyList<float> LastFiredAnglesRad => _lastFiredAnglesRad;
        public IReadOnlyList<float> LastFiredTimestamps => _lastFiredTimestamps;
        public IReadOnlyList<HomingSoulProjectile> LastFiredProjectiles => _lastFiredProjectiles;
        public bool LastMuzzleVfxFlipX { get; private set; }
        public bool LastMuzzleVfxFlipY { get; private set; }
        public float LastMuzzleVfxAngleDeg { get; private set; }

        public DeathSoulShotState(DeathContext context)
        {
            _ctx = context;
        }

        public static float ComputeFanAngleRad(int facingDirection, int shotIndex)
        {
            if (facingDirection >= 0)
            {
                return -Mathf.PI / 8f + shotIndex * (Mathf.PI / 12f);
            }

            return Mathf.PI + Mathf.PI / 8f - shotIndex * (Mathf.PI / 12f);
        }

        public void EnterAsFollowUp(Action onComplete)
        {
            _isFollowUp = true;
            _followUpComplete = onComplete;
            BeginCommon();
        }

        public void Enter()
        {
            _isFollowUp = false;
            _followUpComplete = null;
            BeginCommon();
        }

        public void Exit()
        {
            ReleaseHandle(ref _activeChargeVfx, ref _activeChargeVfxToken);
            _ctx.IsChargingSkill = false;
            _ctx.ActiveSkillInterruptCallback = null;
            _subPhase = SubPhase.None;
            _isFollowUp = false;
            _followUpComplete = null;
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
                case SubPhase.StopDelay:
                    TickStopDelay(dt);
                    break;
                case SubPhase.Charge:
                    TickCharge(dt);
                    break;
                case SubPhase.Shooting:
                    TickShooting(dt);
                    break;
            }
        }

        public void FixedTick() { }

        private void BeginCommon()
        {
            _subPhase = SubPhase.StopDelay;
            _phaseTimer = 0f;
            _shotsFired = 0;
            _lastFiredAnglesRad.Clear();
            _lastFiredTimestamps.Clear();
            _lastFiredProjectiles.Clear();

            _ctx.Motor.ResetForSkillCharge(zeroVelocity: true);
            _ctx.Motor.FaceTarget(_ctx.HeroCenterPosition.x);
            _lockedFacing = _ctx.Motor.FacingDirection;

            if (!_isFollowUp)
            {
                _ctx.HasSuperArmor = false;
                _ctx.IsChargingSkill = true;
                _ctx.ActiveSkillInterruptCallback = OnInterrupted;
            }

            _ctx.Animator.PlayState("idle");
        }

        private void TickStopDelay(float dt)
        {
            _phaseTimer += dt;
            _ctx.Motor.FaceTarget(_ctx.HeroCenterPosition.x);
            if (_phaseTimer >= StopDelaySeconds)
            {
                EnterCharge();
            }
        }

        private void EnterCharge()
        {
            BossDeathData.BossSkillConfig skill = _ctx.Data != null ? _ctx.Data.SoulShot : null;
            float speedMul = _ctx.SpeedMultiplier;

            _subPhase = SubPhase.Charge;
            _phaseTimer = 0f;
            _chargeLoopStarted = false;
            _endAnimTriggered = false;
            _chargeDuration = (skill != null && skill.ChargeSeconds > 0f ? skill.ChargeSeconds : DefaultChargeSeconds) / speedMul;

            _ctx.Motor.FaceTarget(_ctx.HeroCenterPosition.x);
            _lockedFacing = _ctx.Motor.FacingDirection;
            _ctx.Animator.PlayState("teteChercheuse_load", skill != null ? skill.ChargeAnimSpeed : 1f);
            _ctx.BurstCloakWisps(12);
            ReleaseHandle(ref _activeChargeVfx, ref _activeChargeVfxToken);
            if (_ctx.Vfx != null && _ctx.Data != null && _ctx.Data.Vfx.SoulDrainVfx != null)
            {
                _activeChargeVfx = _ctx.Vfx.PlayHandle(
                    _ctx.Data.Vfx.SoulDrainVfx,
                    _ctx.ShootPosition,
                    flipX: _lockedFacing < 0,
                    scale: 1.15f);
                _activeChargeVfxToken = _activeChargeVfx != null ? _activeChargeVfx.PlaybackToken : 0u;
            }

            if (skill != null)
            {
                _ctx.PlaySfx(skill.SfxCharge);
            }
        }

        private void TickCharge(float dt)
        {
            _phaseTimer += dt;
            _ctx.Motor.FaceTarget(_ctx.HeroCenterPosition.x);
            _lockedFacing = _ctx.Motor.FacingDirection;

            if (_activeChargeVfx != null && _activeChargeVfx.IsPlayingToken(_activeChargeVfxToken))
            {
                Vector2 shootPos = _ctx.ShootPosition;
                Vector3 cur = _activeChargeVfx.transform.position;
                _activeChargeVfx.transform.position = new Vector3(shootPos.x, shootPos.y, cur.z);
            }

            BossDeathData.BossSkillConfig skill = _ctx.Data != null ? _ctx.Data.SoulShot : null;
            float remaining = _chargeDuration - _phaseTimer;
            if (!_endAnimTriggered && remaining <= HitFrameLeadSeconds)
            {
                _endAnimTriggered = true;
                ReleaseHandle(ref _activeChargeVfx, ref _activeChargeVfxToken);
                _ctx.Animator.PlayState("teteChercheuse_end", skill != null ? skill.ExecAnimSpeed : 1f);
            }
            else if (!_endAnimTriggered && !_chargeLoopStarted && _ctx.Animator.IsCurrentStateFinished())
            {
                _chargeLoopStarted = true;
                _ctx.Animator.PlayState("teteChercheuse_charge", skill != null ? skill.ChargeAnimSpeed : 1f);
            }

            if (_phaseTimer >= _chargeDuration)
            {
                EnterShooting();
            }
        }

        private void EnterShooting()
        {
            ReleaseHandle(ref _activeChargeVfx, ref _activeChargeVfxToken);
            BossDeathData.BossSkillConfig skill = _ctx.Data != null ? _ctx.Data.SoulShot : null;
            float speedMul = _ctx.SpeedMultiplier;

            _subPhase = SubPhase.Shooting;
            _phaseTimer = 0f;
            _shotsFired = 0;
            _shootDuration = (skill != null && skill.DurationSeconds > 0f ? skill.DurationSeconds : DefaultShootDurationSeconds) / speedMul;
            _shotInterval = (skill != null && skill.TickIntervalSeconds > 0f ? skill.TickIntervalSeconds : DefaultShotIntervalSeconds) / speedMul;

            _ctx.IsChargingSkill = false;
            _ctx.ActiveSkillInterruptCallback = null;
            _ctx.PutSkillOnCooldown(DeathSkillId.SoulShot);

            _ctx.Motor.SetFacing(_lockedFacing);
            if (!_endAnimTriggered)
            {
                _endAnimTriggered = true;
                _ctx.Animator.PlayState("teteChercheuse_end", skill != null ? skill.ExecAnimSpeed : 1f);
            }

            if (skill != null)
            {
                _ctx.PlaySfx(skill.SfxRelease);
            }

            // Shot 0 fires immediately at t = 0.00s
            FireNextShot(0f);
        }

        private void TickShooting(float dt)
        {
            _phaseTimer += dt;

            while (_shotsFired < ShotCount && _phaseTimer + 1e-5f >= _shotsFired * _shotInterval)
            {
                FireNextShot(_shotsFired * _shotInterval);
            }

            if (_phaseTimer >= _shootDuration)
            {
                while (_shotsFired < ShotCount)
                {
                    FireNextShot(_shotsFired * _shotInterval);
                }

                FinishShooting();
            }
        }

        private void FireNextShot(float scheduledTimestamp)
        {
            BossDeathData.BossSkillConfig skill = _ctx.Data != null ? _ctx.Data.SoulShot : null;
            int shotIndex = _shotsFired;
            _shotsFired++;

            float fanAngleRad = ComputeFanAngleRad(_lockedFacing, shotIndex);
            float initialSpeed = skill != null && skill.LinearProjectileSpeedUnitsPerSec > 0f
                ? skill.LinearProjectileSpeedUnitsPerSec
                : HomingSoulProjectile.DefaultInitialSpeedUnitsPerSec;
            int damage = _ctx.Data != null && skill != null ? _ctx.Data.GetScaledDamage(skill) : 14;
            Transform target = _ctx.Player != null ? _ctx.Player.transform : null;

            Vector2 shootPos = _ctx.ShootPosition;
            float angleDeg = fanAngleRad * Mathf.Rad2Deg;
            bool flipY = _lockedFacing < 0;
            LastMuzzleVfxFlipX = false;
            LastMuzzleVfxFlipY = flipY;
            LastMuzzleVfxAngleDeg = angleDeg;

            if (_ctx.Vfx != null && _ctx.Data != null)
            {
                VfxDefinition muzzleVfx = _ctx.Data.Vfx.HomingSoulVfx != null
                    ? _ctx.Data.Vfx.HomingSoulVfx
                    : _ctx.Data.Vfx.SoulScatterVfx;
                if (muzzleVfx != null)
                {
                    PooledVfx muzzleHandle = _ctx.Vfx.PlayHandle(muzzleVfx, shootPos, flipX: false, angle: angleDeg, scale: 1.20f);
                    muzzleHandle?.SetFlipY(flipY);
                }
            }

            HomingSoulProjectile projectile = _ctx.SpawnHomingSoul(
                shootPos,
                fanAngleRad,
                initialSpeed,
                HomingSoulProjectile.DefaultLifetimeSeconds,
                damage,
                target,
                onExpiredOrHit: null,
                targetOffset: new Vector2(0f, 0.8f),
                hitSfx: skill != null ? skill.SfxHit : null,
                hitVfx: _ctx.Data != null ? _ctx.Data.Vfx.SoulShardVfx : null,
                onHitTarget: (targetHealth, _) =>
                {
                    if (_ctx.Player != null && targetHealth == _ctx.Player.Health)
                    {
                        _ctx.Souls.StealSoul(1, _ctx.HeroHeadPosition, _ctx.CenterPosition);
                    }
                });

            _lastFiredAnglesRad.Add(fanAngleRad);
            _lastFiredTimestamps.Add(scheduledTimestamp);
            _lastFiredProjectiles.Add(projectile);
        }

        private void FinishShooting()
        {
            if (_isFollowUp)
            {
                Action cb = _followUpComplete;
                _followUpComplete = null;
                _isFollowUp = false;
                _subPhase = SubPhase.None;
                cb?.Invoke();
                return;
            }

            BossDeathData.BossSkillConfig skill = _ctx.Data != null ? _ctx.Data.SoulShot : null;
            Vector2 lockRange = skill != null ? skill.AiLockAfterRange : new Vector2(0.75f, 1.5f);
            float lockSeconds = _ctx.Controller.NextRandom(lockRange.x, lockRange.y);
            _ctx.Controller.CompleteCurrentAction(lockSeconds);
        }

        private void OnInterrupted()
        {
            ReleaseHandle(ref _activeChargeVfx, ref _activeChargeVfxToken);
            _ctx.PutSkillOnCooldown(DeathSkillId.SoulShot);
            BossDeathData.BossSkillConfig skill = _ctx.Data != null ? _ctx.Data.SoulShot : null;
            float interruptLock = skill != null && skill.InterruptAiLockSeconds > 0f
                ? skill.InterruptAiLockSeconds
                : DefaultInterruptLockSeconds;
            _ctx.LockAi(interruptLock);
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
    }
}
