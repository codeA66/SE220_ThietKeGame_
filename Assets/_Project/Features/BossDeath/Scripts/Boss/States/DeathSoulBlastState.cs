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
        private const float FlashMaxAlpha = 0.55f;
        private const float ShakeAmplitude = 0.45f;
        private const float ShakeDurationSeconds = 0.35f;

        private static readonly Color BlastFlashColor = new Color(0.75f, 0.2f, 0.95f, 1f);

        private readonly DeathContext _ctx;

        private SubPhase _subPhase;
        private float _phaseTimer;
        private float _chargeDuration;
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

            _subPhase = SubPhase.Charge;
            _phaseTimer = 0f;
            _chargeDuration = (skill != null && skill.ChargeSeconds > 0f ? skill.ChargeSeconds : DefaultChargeSeconds) / speedMul;

            _ctx.Motor.ResetForSkillCharge(zeroVelocity: true);
            _ctx.Motor.FaceTarget(_ctx.HeroCenterPosition.x);

            if (!_isFollowUp)
            {
                _ctx.IsChargingSkill = true;
                _ctx.ActiveSkillInterruptCallback = OnInterrupted;
            }

            _ctx.Animator.PlayState("explosion_charge", skill != null ? skill.ChargeAnimSpeed : 1f);
            _ctx.SetBossRimIntensityMultiplier(1.9f);
            _ctx.BurstCloakWisps(16);
            if (skill != null)
            {
                _ctx.PlaySfx(skill.SfxCharge);
            }

            if (_ctx.Vfx != null && _ctx.Data != null)
            {
                VfxDefinition chargeVfx = _ctx.Data.Vfx.InterphaseScreamVfx != null
                    ? _ctx.Data.Vfx.InterphaseScreamVfx
                    : _ctx.Data.Vfx.SoulBlastExplosionVfx;
                if (chargeVfx != null)
                {
                    _ctx.Vfx.Play(chargeVfx, _ctx.CenterPosition, scale: 1.15f);
                }
            }
        }

        private void TickCharge(float dt)
        {
            _phaseTimer += dt;
            if (_phaseTimer >= _chargeDuration)
            {
                Detonate();
            }
        }

        private void Detonate()
        {
            BossDeathData.BossSkillConfig skill = _ctx.Data != null ? _ctx.Data.SoulBlast : null;
            _ctx.IsChargingSkill = false;
            _ctx.ActiveSkillInterruptCallback = null;
            _ctx.PutSkillOnCooldown(DeathSkillId.SoulBlast);

            _ctx.SetBossRimIntensityMultiplier(1f);
            _ctx.Animator.PlayState("explosion_end", skill != null ? skill.ExecAnimSpeed : 1f);
            if (skill != null)
            {
                _ctx.PlaySfx(skill.SfxRelease);
            }

            float radius = skill != null && skill.RadiusUnits > 0f ? skill.RadiusUnits : DefaultBlastRadiusUnits;
            int damage = _ctx.Data != null && skill != null ? _ctx.Data.GetScaledDamage(skill) : 24;
            Vector2 center = _ctx.CenterPosition;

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
                _ctx.Vfx.Play(_ctx.Data.Vfx.SoulBlastExplosionVfx, center, scale: 1.40f);
            }

            _ctx.BurstCloakWisps(24);

            // 12 radial deathSoulsScatter particles around the explosion ring
            LastScatterCount = ScatterVfxCount;
            if (_ctx.Vfx != null && _ctx.Data != null && _ctx.Data.Vfx.SoulScatterVfx != null)
            {
                float stepDeg = 360f / ScatterVfxCount;
                for (int i = 0; i < ScatterVfxCount; i++)
                {
                    float angleDeg = i * stepDeg;
                    float rad = angleDeg * Mathf.Deg2Rad;
                    Vector3 offsetPos = new Vector3(
                        center.x + Mathf.Cos(rad) * 0.85f,
                        center.y + Mathf.Sin(rad) * 0.85f,
                        0f);
                    _ctx.Vfx.Play(_ctx.Data.Vfx.SoulScatterVfx, offsetPos, flipX: false, angle: angleDeg, scale: 1.25f);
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
            _ctx.PutSkillOnCooldown(DeathSkillId.SoulBlast);
            BossDeathData.BossSkillConfig skill = _ctx.Data != null ? _ctx.Data.SoulBlast : null;
            _ctx.LockAi(skill != null ? skill.InterruptAiLockSeconds : 0.4f);
        }
    }
}
