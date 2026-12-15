using System;
using DeadCells.Core.StateMachine;
using DeadCells.VFX;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Stage 1-3 SoulBlast skill (Death.hx:3016-3020):
    /// Moves to playerX +/- 0.75u (flipping side if outside [arenaLeft, arenaRight]) ->
    /// charges FXAtkExplosion -> circular blast (RadiusUnits) + 12 radial deathSoulsScatter VFX +
    /// photosafe BossScreenFlashOverlay.TryPulse + heavy camera shake -> locks AI 0.75-1.5s.
    /// Supports follow-up mode from ScytheThrow.
    /// </summary>
    public sealed class DeathSoulBlastState : IState
    {
        public enum SubPhase
        {
            None = 0,
            MoveToPosition = 1,
            Charge = 2
        }

        public const int ScatterVfxCount = 12;
        private const float DesiredHorizontalOffsetUnits = 0.75f;
        private const float ApproachMoveSpeed = 4.6f;
        private const float ApproachSafetyTimeoutSeconds = 1.5f;
        private const float DefaultChargeSeconds = 1.2f;
        private const float DefaultBlastRadiusUnits = 3.375f;
        private const float FlashDurationSeconds = 0.25f;
        private const float FlashMaxAlpha = 0.48f;
        private const float ShakeAmplitude = 0.45f;
        private const float ShakeDurationSeconds = 0.35f;
        private const float HitFrameLeadSeconds = 4f / 60f;
        private const float ScatterSpeedMinUnitsPerSec = 14f;
        private const float ScatterSpeedMaxUnitsPerSec = 20f;
        private const float ScatterDrag = 0.16f;

        private static readonly Color BlastFlashColor = new Color32(116, 92, 228, 255); // #745CE4 indigo
        private static readonly Color BlastShockwaveTint = new Color(0.84f, 0.94f, 1.0f, 0.56f);
        private static readonly Color SparkInnerColor = Color.white;                    // #FFFFFF
        private static readonly Color SparkOuterColor = new Color32(19, 0, 255, 255);   // #1300FF

        private readonly DeathContext _ctx;

        private PooledVfx _activeChargeVfx;
        private uint _activeChargeVfxToken;
        private SubPhase _subPhase;
        private float _phaseTimer;
        private float _chargeDuration;
        private bool _chargeLoopStarted;
        private bool _endAnimTriggered;
        private bool _isFollowUp;
        private Action _followUpComplete;

        public SubPhase CurrentSubPhase => _subPhase;
        public Vector2 TargetApproachPosition { get; private set; }
        public int LastScatterCount { get; private set; }
        public bool DetonatedThisCast { get; private set; }

        public DeathSoulBlastState(DeathContext context)
        {
            _ctx = context;
        }

        public void EnterAsFollowUp(Action onComplete)
        {
            _isFollowUp = true;
            _followUpComplete = onComplete;
            _phaseTimer = 0f;
            LastScatterCount = 0;
            DetonatedThisCast = false;
            TargetApproachPosition = _ctx.CenterPosition;
            EnterCharge();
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
            _ctx.SetBossRimIntensityMultiplier(1f);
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
                case SubPhase.MoveToPosition:
                    TickMoveToPosition(dt);
                    break;
                case SubPhase.Charge:
                    TickCharge(dt);
                    break;
            }
        }

        public void FixedTick() { }

        private void BeginCommon()
        {
            _phaseTimer = 0f;
            LastScatterCount = 0;
            DetonatedThisCast = false;

            float heroX = _ctx.HeroFootPosition.x;
            int preferredSide = _ctx.CenterPosition.x >= heroX ? 1 : -1;
            float targetX = heroX + preferredSide * DesiredHorizontalOffsetUnits;
            if (targetX < _ctx.ArenaLeftX || targetX > _ctx.ArenaRightX)
            {
                targetX = heroX - preferredSide * DesiredHorizontalOffsetUnits;
            }

            targetX = Mathf.Clamp(targetX, _ctx.ArenaLeftX, _ctx.ArenaRightX);
            float minY = _ctx.FloorY + (_ctx.Data != null ? _ctx.Data.HoverMinCenterYOffset : 2.5f);
            float maxY = _ctx.FloorY + (_ctx.Data != null ? _ctx.Data.HoverMaxCenterYOffset : 4.8f);
            float targetY = Mathf.Clamp(_ctx.HeroCenterPosition.y + 0.75f, minY, maxY);
            TargetApproachPosition = new Vector2(targetX, targetY);

            if (!_isFollowUp)
            {
                _ctx.HasSuperArmor = false;
                _ctx.IsChargingSkill = false;
                _ctx.ActiveSkillInterruptCallback = null;
            }

            _ctx.Motor.FaceTarget(heroX);
            _ctx.Motor.MoveConstantTo(TargetApproachPosition, ApproachMoveSpeed, _ctx.SpeedMultiplier);
            _ctx.Animator.PlayState("idle");
            _subPhase = SubPhase.MoveToPosition;
        }

        private void TickMoveToPosition(float dt)
        {
            _phaseTimer += dt;
            _ctx.Motor.FaceTarget(_ctx.HeroCenterPosition.x);
            if (_ctx.Motor.HasArrived || _phaseTimer >= ApproachSafetyTimeoutSeconds)
            {
                EnterCharge();
            }
        }

        private void EnterCharge()
        {
            BossDeathData.BossSkillConfig skill = _ctx.Data != null ? _ctx.Data.SoulBlast : null;
            float speedMul = _ctx.SpeedMultiplier;
            float chargeAnimSpeed = Mathf.Max(2.0f, skill != null ? skill.ChargeAnimSpeed : 2.0f);

            _subPhase = SubPhase.Charge;
            _phaseTimer = 0f;
            _chargeLoopStarted = false;
            _endAnimTriggered = false;
            _chargeDuration = (skill != null && skill.ChargeSeconds > 0f ? skill.ChargeSeconds : DefaultChargeSeconds) / speedMul;

            _ctx.Motor.ResetForSkillCharge(zeroVelocity: true);
            _ctx.Motor.FaceTarget(_ctx.HeroCenterPosition.x);

            if (!_isFollowUp)
            {
                _ctx.IsChargingSkill = true;
                _ctx.ActiveSkillInterruptCallback = OnInterrupted;
            }

            _ctx.Animator.PlayState("explosion_load", chargeAnimSpeed);
            _ctx.SetBossRimIntensityMultiplier(1.9f);
            _ctx.BurstCloakWisps(16);
            if (skill != null)
            {
                _ctx.PlaySfx(skill.SfxCharge);
            }

            ReleaseHandle(ref _activeChargeVfx, ref _activeChargeVfxToken);
            if (_ctx.Vfx != null && _ctx.Data != null && _ctx.Data.Vfx.SoulBlastChargeVfx != null)
            {
                _activeChargeVfx = _ctx.Vfx.PlayHandle(
                    _ctx.Data.Vfx.SoulBlastChargeVfx,
                    _ctx.FootWorldPosition,
                    flipX: _ctx.Motor.FacingDirection < 0,
                    scale: 1.0f);
                _activeChargeVfxToken = _activeChargeVfx != null ? _activeChargeVfx.PlaybackToken : 0u;
                if (_activeChargeVfx != null)
                {
                    _activeChargeVfx.SetSpeedMultiplier(2.0f);
                    if (_ctx.BossVisualTransform != null)
                    {
                        _activeChargeVfx.AttachTo(
                            _ctx.BossVisualTransform,
                            _ctx.BossVisualFootLocalOffset,
                            syncFlip: true,
                            flipSource: _ctx.BossSpriteRenderer);
                    }
                }
            }
        }

        private void TickCharge(float dt)
        {
            _phaseTimer += dt;
            BossDeathData.BossSkillConfig skill = _ctx.Data != null ? _ctx.Data.SoulBlast : null;
            float chargeAnimSpeed = Mathf.Max(2.0f, skill != null ? skill.ChargeAnimSpeed : 2.0f);
            float remaining = _chargeDuration - _phaseTimer;

            if (!_endAnimTriggered && remaining <= HitFrameLeadSeconds)
            {
                _endAnimTriggered = true;
                _ctx.Animator.PlayState("explosion_end", skill != null ? skill.ExecAnimSpeed : 1f);
            }
            else if (!_endAnimTriggered && !_chargeLoopStarted && _ctx.Animator.IsCurrentStateFinished())
            {
                _chargeLoopStarted = true;
                _ctx.Animator.PlayState("explosion_charge", chargeAnimSpeed);
            }

            if (_phaseTimer >= _chargeDuration)
            {
                Detonate();
            }
        }

        private void Detonate()
        {
            ReleaseHandle(ref _activeChargeVfx, ref _activeChargeVfxToken);
            BossDeathData.BossSkillConfig skill = _ctx.Data != null ? _ctx.Data.SoulBlast : null;
            _ctx.IsChargingSkill = false;
            _ctx.ActiveSkillInterruptCallback = null;
            _ctx.PutSkillOnCooldown(DeathSkillId.SoulBlast);

            _ctx.SetBossRimIntensityMultiplier(1f);
            if (!_endAnimTriggered)
            {
                _endAnimTriggered = true;
                _ctx.Animator.PlayState("explosion_end", skill != null ? skill.ExecAnimSpeed : 1f);
            }

            if (skill != null)
            {
                _ctx.PlaySfx(skill.SfxRelease);
            }

            float radius = skill != null && skill.RadiusUnits > 0f ? skill.RadiusUnits : DefaultBlastRadiusUnits;
            int damage = _ctx.Data != null && skill != null ? _ctx.Data.GetScaledDamage(skill) : 24;
            Vector2 center = _ctx.CenterPosition;
            Vector2 footPos = _ctx.FootWorldPosition;

            _ctx.TryDealCircleDamage(
                center,
                radius,
                damage,
                knockback: 6f,
                onHit: (targetHealth, _) =>
                {
                    if (_ctx.Player != null && targetHealth == _ctx.Player.Health)
                    {
                        _ctx.Souls.StealSoul(1, _ctx.HeroHeadPosition, _ctx.CenterPosition);
                    }
                });

            if (_ctx.Vfx != null && _ctx.Data != null && _ctx.Data.Vfx.SoulBlastExplosionVfx != null)
            {
                PooledVfx blastHandle = _ctx.Vfx.PlayHandle(
                    _ctx.Data.Vfx.SoulBlastExplosionVfx,
                    footPos,
                    flipX: _ctx.Motor.FacingDirection < 0,
                    scale: 1.0f);
                blastHandle?.SetTintOverride(BlastShockwaveTint);
            }

            _ctx.BurstCloakWisps(24);

            // 12 radial actively-flying deathSoulsScatter souls (FXAmes faces -X natively -> flipX: true moves head-first!) + additive #FFFFFF/#1300FF sparks
            LastScatterCount = ScatterVfxCount;
            if (_ctx.Vfx != null && _ctx.Data != null)
            {
                VfxDefinition scatterDef = _ctx.Data.Vfx.SoulScatterVfx;
                VfxDefinition sparkDef = _ctx.Data.Vfx.SoulShardVfx;
                float stepDeg = 360f / ScatterVfxCount;
                for (int i = 0; i < ScatterVfxCount; i++)
                {
                    float angleDeg = i * stepDeg;
                    float rad = angleDeg * Mathf.Deg2Rad;
                    Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
                    Vector2 offsetPos = center + dir * 0.70f;

                    if (scatterDef != null)
                    {
                        float speed = _ctx.Controller.NextRandom(ScatterSpeedMinUnitsPerSec, ScatterSpeedMaxUnitsPerSec);
                        PooledVfx soulHandle = _ctx.Vfx.PlayHandle(scatterDef, offsetPos, flipX: true, angle: angleDeg, scale: 1.10f);
                        if (soulHandle != null)
                        {
                            soulHandle.SetVelocity(dir * speed, drag: ScatterDrag, orientToVelocity: true);
                            soulHandle.SetFlipY(dir.x < 0f);
                        }
                    }

                    if (sparkDef != null)
                    {
                        float sparkAngle = angleDeg + stepDeg * 0.5f;
                        float sparkRad = sparkAngle * Mathf.Deg2Rad;
                        Vector2 sparkDir = new Vector2(Mathf.Cos(sparkRad), Mathf.Sin(sparkRad));
                        float sparkSpeed = _ctx.Controller.NextRandom(11f, 18f);
                        PooledVfx sparkHandle = _ctx.Vfx.PlayHandle(sparkDef, center + sparkDir * 0.45f, flipX: false, angle: sparkAngle, scale: 0.90f);
                        if (sparkHandle != null)
                        {
                            sparkHandle.SetVelocity(sparkDir * sparkSpeed, drag: 0.18f, orientToVelocity: true);
                            sparkHandle.SetTintOverride((i & 1) == 0 ? SparkInnerColor : SparkOuterColor);
                        }
                    }
                }
            }

            if (_ctx.ScreenFlashOverlay != null)
            {
                _ctx.ScreenFlashOverlay.TryPulse(BlastFlashColor, FlashDurationSeconds, FlashMaxAlpha);
            }

            if (_ctx.CameraFollow != null)
            {
                _ctx.CameraFollow.Shake(ShakeAmplitude, ShakeDurationSeconds);
            }

            DetonatedThisCast = true;

            if (_isFollowUp)
            {
                Action cb = _followUpComplete;
                _followUpComplete = null;
                _isFollowUp = false;
                _subPhase = SubPhase.None;
                cb?.Invoke();
                return;
            }

            Vector2 lockRange = skill != null ? skill.AiLockAfterRange : new Vector2(0.75f, 1.5f);
            float lockSeconds = _ctx.Controller.NextRandom(lockRange.x, lockRange.y);
            _ctx.Controller.CompleteCurrentAction(lockSeconds);
        }

        private void OnInterrupted()
        {
            ReleaseHandle(ref _activeChargeVfx, ref _activeChargeVfxToken);
            _ctx.PutSkillOnCooldown(DeathSkillId.SoulBlast);
            BossDeathData.BossSkillConfig skill = _ctx.Data != null ? _ctx.Data.SoulBlast : null;
            _ctx.LockAi(skill != null ? skill.InterruptAiLockSeconds : 0.4f);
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
