using System;
using DeadCells.Core.StateMachine;
using DeadCells.VFX;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Stage 1-3 ScytheThrow skill (Death.hx:790, 813, 855, 2880):
    /// Moves to nearest edge -> charges 2.0s (NO Super-Armor during charge so stun interrupts cleanly) ->
    /// at execute enables Super-Armor and launches DeathScytheEntity (27.0 u/s, 7.5u x 3.0u) stealing 1 SoulOrb on hit ->
    /// follow-up guard: dist < 4.5u & SoulBlast ready => wait 0.3s, run SoulBlast, wait 0.5s;
    /// else if SoulShot ready => wait 0.3s, run SoulShot, wait 0.5s; else wait 1.0s ->
    /// goToScythe (lanceFauxDash_load) -> dashingToScythe (21.0 u/s) with ActiveScythe null guard, <= 1.0u pickup,
    /// and 3.0s safety timeout -> destroys scythe, clears Super-Armor, locks AI 1.5-2.5s.
    /// Supports ConfigureFromComboChain(float chargeMultiplier) from ScytheCombo.
    /// </summary>
    public sealed class DeathScytheThrowState : IState
    {
        public enum SubPhase
        {
            None = 0,
            MoveToEdge = 1,
            Charge = 2,
            PreFollowUpWait = 3,
            RunningFollowUp = 4,
            PostFollowUpWait = 5,
            GoToScythe = 6,
            DashingToScythe = 7
        }

        private const float EdgeApproachDistanceSpeed = 0.7f;
        private const float ApproachSafetyTimeoutSeconds = 2.5f;
        private const float DefaultChargeSeconds = 2.0f;
        private const float ThrowOriginOffsetX = 0.78125f;
        private const float ThrowOriginOffsetY = -0.75f;
        private const float TargetHeroCenterOffsetY = 0.75f;
        private const float TargetMinFloorOffsetY = 1.5f;
        private const float FollowUpBlastThresholdUnits = 4.5f;
        private const float PreFollowUpDelaySeconds = 0.3f;
        private const float PostFollowUpDelaySeconds = 0.5f;
        private const float NoFollowUpDelaySeconds = 1.0f;
        private const float GoToScytheLoadSeconds = 0.25f;
        private const float DefaultDashSpeed = 7.0f;
        private const float PickupRadiusUnits = 1.0f;
        private const float DashSafetyTimeoutSeconds = 3.0f;

        private readonly DeathContext _ctx;

        private PooledVfx _activeSummonVfx;
        private uint _activeSummonVfxToken;
        private SubPhase _subPhase;
        private bool _fromComboChain;
        private float _chargeMultiplier = 1f;
        private float _startEdgeX;
        private float _oppositeEdgeX;
        private int _throwDirection = 1;
        private float _phaseTimer;
        private float _chargeDuration;
        private float _waitDuration;
        private int _chargeAnimStage;
        private bool _endNoSythePlayed;
        private bool _followUpFinished;

        public SubPhase CurrentSubPhase => _subPhase;
        public DeathAction SelectedFollowUp { get; private set; } = DeathAction.None;
        public bool WasChainedFromCombo { get; private set; }
        public bool RecoveredFromDestroyedScythe { get; private set; }

        public DeathScytheThrowState(DeathContext context)
        {
            _ctx = context;
        }

        public void ConfigureFromComboChain(float chargeMultiplier)
        {
            _fromComboChain = true;
            _chargeMultiplier = Mathf.Clamp(chargeMultiplier, 0.1f, 2f);
        }

        public void Enter()
        {
            _phaseTimer = 0f;
            _waitDuration = 0f;
            _followUpFinished = false;
            SelectedFollowUp = DeathAction.None;
            RecoveredFromDestroyedScythe = false;
            WasChainedFromCombo = _fromComboChain;

            float leftX = _ctx.ArenaLeftX;
            float rightX = _ctx.ArenaRightX;
            float currentX = _ctx.CenterPosition.x;

            if (Mathf.Abs(currentX - leftX) <= Mathf.Abs(currentX - rightX))
            {
                _startEdgeX = leftX;
                _oppositeEdgeX = rightX;
                _throwDirection = 1;
            }
            else
            {
                _startEdgeX = rightX;
                _oppositeEdgeX = leftX;
                _throwDirection = -1;
            }

            if (_fromComboChain)
            {
                EnterCharge();
                return;
            }

            float minY = _ctx.FloorY + (_ctx.Data != null ? _ctx.Data.HoverMinCenterYOffset : 2.5f);
            float maxY = _ctx.FloorY + (_ctx.Data != null ? _ctx.Data.HoverMaxCenterYOffset : 4.8f);
            float approachY = Mathf.Clamp(_ctx.CenterPosition.y, minY, maxY);

            _ctx.IsChargingSkill = false;
            _ctx.HasSuperArmor = false;
            _ctx.ActiveSkillInterruptCallback = null;
            _ctx.Motor.SetFacing(_throwDirection);
            _ctx.Motor.MoveDistanceTo(new Vector2(_startEdgeX, approachY), EdgeApproachDistanceSpeed, _ctx.SpeedMultiplier);
            _ctx.Animator.PlayState("idle");
            _subPhase = SubPhase.MoveToEdge;
        }

        public void Exit()
        {
            ReleaseHandle(ref _activeSummonVfx, ref _activeSummonVfxToken);
            if (_subPhase == SubPhase.RunningFollowUp)
            {
                if (SelectedFollowUp == DeathAction.SoulBlast)
                {
                    _ctx.Controller.SoulBlastState?.Exit();
                }
                else if (SelectedFollowUp == DeathAction.SoulShot)
                {
                    _ctx.Controller.SoulShotState?.Exit();
                }
            }

            _ctx.IsChargingSkill = false;
            _ctx.HasSuperArmor = false;
            _ctx.ActiveSkillInterruptCallback = null;
            _followUpFinished = false;
            SelectedFollowUp = DeathAction.None;
            _fromComboChain = false;
            _chargeMultiplier = 1f;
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
                case SubPhase.MoveToEdge:
                    TickMoveToEdge(dt);
                    break;
                case SubPhase.Charge:
                    TickCharge(dt);
                    break;
                case SubPhase.PreFollowUpWait:
                    TickPreFollowUpWait(dt);
                    break;
                case SubPhase.RunningFollowUp:
                    TickRunningFollowUp();
                    break;
                case SubPhase.PostFollowUpWait:
                    TickPostFollowUpWait(dt);
                    break;
                case SubPhase.GoToScythe:
                    TickGoToScythe(dt);
                    break;
                case SubPhase.DashingToScythe:
                    TickDashingToScythe(dt);
                    break;
            }
        }

        public void FixedTick() { }

        private void TickMoveToEdge(float dt)
        {
            _phaseTimer += dt;
            if (_ctx.Motor.HasArrived || _phaseTimer >= ApproachSafetyTimeoutSeconds)
            {
                EnterCharge();
            }
        }

        private void EnterCharge()
        {
            BossDeathData.BossSkillConfig skill = _ctx.Data != null ? _ctx.Data.ScytheThrow : null;
            float speedMul = _ctx.SpeedMultiplier;
            float baseCharge = skill != null && skill.ChargeSeconds > 0f ? skill.ChargeSeconds : DefaultChargeSeconds;

            _subPhase = SubPhase.Charge;
            _phaseTimer = 0f;
            _chargeDuration = (baseCharge * _chargeMultiplier) / speedMul;

            _ctx.Motor.ResetForSkillCharge(zeroVelocity: true);
            _ctx.Motor.SetFacing(_throwDirection);
            // CRITICAL INVARIANT (Death.hx:790, 855): NO Super-Armor during charge so valid stun interrupts cleanly!
            _ctx.IsChargingSkill = true;
            _ctx.HasSuperArmor = false;
            _ctx.ActiveSkillInterruptCallback = OnInterruptedDuringCharge;

            float chargeAnimSpeed = skill != null ? skill.ChargeAnimSpeed : 1f;
            ReleaseHandle(ref _activeSummonVfx, ref _activeSummonVfxToken);

            if (_fromComboChain)
            {
                _chargeAnimStage = 1;
                _ctx.Animator.PlayState("lanceFaux_load", chargeAnimSpeed);
            }
            else
            {
                _chargeAnimStage = 0;
                _ctx.Animator.PlayState("invocation_start", chargeAnimSpeed);
                if (_ctx.Vfx != null && _ctx.Data != null && _ctx.Data.Vfx.ScytheSummoningVfx != null)
                {
                    _activeSummonVfx = _ctx.Vfx.PlayHandle(
                        _ctx.Data.Vfx.ScytheSummoningVfx,
                        _ctx.FootWorldPosition,
                        flipX: _throwDirection < 0,
                        scale: 1.0f);
                    _activeSummonVfxToken = _activeSummonVfx != null ? _activeSummonVfx.PlaybackToken : 0u;
                    if (_activeSummonVfx != null && _ctx.BossVisualTransform != null)
                    {
                        _activeSummonVfx.AttachTo(
                            _ctx.BossVisualTransform,
                            _ctx.BossVisualFootLocalOffset,
                            syncFlip: true,
                            flipSource: _ctx.BossSpriteRenderer);
                    }
                }
            }

            _ctx.BurstCloakWisps(14);
            if (skill != null)
            {
                _ctx.PlaySfx(skill.SfxCharge);
            }
        }

        private void TickCharge(float dt)
        {
            _phaseTimer += dt;
            BossDeathData.BossSkillConfig skill = _ctx.Data != null ? _ctx.Data.ScytheThrow : null;
            float chargeAnimSpeed = skill != null ? skill.ChargeAnimSpeed : 1f;

            if (_chargeAnimStage == 0 && _ctx.Animator.IsCurrentStateFinished())
            {
                _chargeAnimStage = 1;
                ReleaseHandle(ref _activeSummonVfx, ref _activeSummonVfxToken);
                _ctx.Animator.PlayState("lanceFaux_load", chargeAnimSpeed);
            }
            else if (_chargeAnimStage == 1 && _ctx.Animator.IsCurrentStateFinished())
            {
                _chargeAnimStage = 2;
                _ctx.Animator.PlayState("lanceFaux_charge", chargeAnimSpeed);
            }

            if (_phaseTimer >= _chargeDuration)
            {
                ExecuteThrow();
            }
        }

        private void ExecuteThrow()
        {
            ReleaseHandle(ref _activeSummonVfx, ref _activeSummonVfxToken);
            BossDeathData.BossSkillConfig skill = _ctx.Data != null ? _ctx.Data.ScytheThrow : null;

            _ctx.IsChargingSkill = false;
            _ctx.ActiveSkillInterruptCallback = null;
            // Enable Super-Armor strictly at Execute (Death.hx:855)
            _ctx.HasSuperArmor = true;
            _ctx.PutSkillOnCooldown(DeathSkillId.ScytheThrow);

            _ctx.Motor.SetFacing(_throwDirection);
            _endNoSythePlayed = false;
            _ctx.Animator.PlayState("lanceFaux_end", skill != null ? skill.ExecAnimSpeed : 1f);

            _ctx.BurstCloakWisps(14);
            _ctx.CameraFollow?.Shake(0.20f, 0.16f);
            if (skill != null)
            {
                _ctx.PlaySfx(skill.SfxRelease);
            }

            Vector2 origin = new Vector2(
                _ctx.CenterPosition.x + _throwDirection * ThrowOriginOffsetX,
                _ctx.CenterPosition.y + ThrowOriginOffsetY);
            float targetY = Mathf.Max(_ctx.HeroCenterPosition.y + TargetHeroCenterOffsetY, _ctx.FloorY + TargetMinFloorOffsetY);
            Vector2 targetPos = new Vector2(_oppositeEdgeX, targetY);

            float speedUnits = skill != null && skill.LinearProjectileSpeedUnitsPerSec > 0f
                ? skill.LinearProjectileSpeedUnitsPerSec
                : DeathScytheEntity.DefaultSpeedUnitsPerSec;
            int damage = _ctx.Data != null && skill != null ? _ctx.Data.GetScaledDamage(skill) : 20;
            float width = skill != null && skill.HitboxWidthUnits > 0f
                ? skill.HitboxWidthUnits
                : DeathScytheEntity.DefaultHitboxWidthUnits;
            float height = skill != null && skill.HitboxHeightUnits > 0f
                ? skill.HitboxHeightUnits
                : DeathScytheEntity.DefaultHitboxHeightUnits;

            _ctx.SpawnScythe(
                origin,
                targetPos,
                speedUnits,
                damage,
                onHit: (targetHealth, _) =>
                {
                    if (_ctx.Player != null && targetHealth == _ctx.Player.Health)
                    {
                        _ctx.Souls.StealSoul(1, _ctx.HeroHeadPosition, _ctx.CenterPosition);
                    }
                },
                hitboxWidthUnits: width,
                hitboxHeightUnits: height);

            // Follow-up readiness guard (Death.hx:813, 2880)
            float dist = _ctx.DistanceToHero;
            if (dist < FollowUpBlastThresholdUnits &&
                _ctx.IsSkillUnlocked(DeathSkillId.SoulBlast) &&
                _ctx.IsSkillReady(DeathSkillId.SoulBlast) &&
                _ctx.Controller.SoulBlastState != null)
            {
                SelectedFollowUp = DeathAction.SoulBlast;
                _waitDuration = PreFollowUpDelaySeconds;
            }
            else if (_ctx.IsSkillUnlocked(DeathSkillId.SoulShot) &&
                     _ctx.IsSkillReady(DeathSkillId.SoulShot) &&
                     _ctx.Controller.SoulShotState != null)
            {
                SelectedFollowUp = DeathAction.SoulShot;
                _waitDuration = PreFollowUpDelaySeconds;
            }
            else
            {
                SelectedFollowUp = DeathAction.None;
                _waitDuration = NoFollowUpDelaySeconds;
            }

            _subPhase = SubPhase.PreFollowUpWait;
            _phaseTimer = 0f;
        }

        private void TickPreFollowUpWait(float dt)
        {
            _phaseTimer += dt;
            if (!_endNoSythePlayed &&
                string.Equals(_ctx.Animator.CurrentClipName, "lanceFaux_end", StringComparison.Ordinal) &&
                _ctx.Animator.IsCurrentStateFinished())
            {
                _endNoSythePlayed = true;
                _ctx.Animator.PlayState("lanceFaux_endNoSythe");
            }

            if (_phaseTimer < _waitDuration)
            {
                return;
            }

            if (SelectedFollowUp == DeathAction.SoulBlast && _ctx.Controller.SoulBlastState != null)
            {
                _followUpFinished = false;
                _subPhase = SubPhase.RunningFollowUp;
                _ctx.Controller.SoulBlastState.EnterAsFollowUp(() => _followUpFinished = true);
            }
            else if (SelectedFollowUp == DeathAction.SoulShot && _ctx.Controller.SoulShotState != null)
            {
                _followUpFinished = false;
                _subPhase = SubPhase.RunningFollowUp;
                _ctx.Controller.SoulShotState.EnterAsFollowUp(() => _followUpFinished = true);
            }
            else
            {
                EnterGoToScythe();
            }
        }

        private void TickRunningFollowUp()
        {
            if (SelectedFollowUp == DeathAction.SoulBlast)
            {
                _ctx.Controller.SoulBlastState?.Tick();
            }
            else if (SelectedFollowUp == DeathAction.SoulShot)
            {
                _ctx.Controller.SoulShotState?.Tick();
            }

            if (_followUpFinished)
            {
                _subPhase = SubPhase.PostFollowUpWait;
                _phaseTimer = 0f;
                _waitDuration = PostFollowUpDelaySeconds;
            }
        }

        private void TickPostFollowUpWait(float dt)
        {
            _phaseTimer += dt;
            if (_phaseTimer >= _waitDuration)
            {
                EnterGoToScythe();
            }
        }

        private void EnterGoToScythe()
        {
            if (_ctx.ActiveScythe == null)
            {
                RecoverFromMissingScythe();
                return;
            }

            _subPhase = SubPhase.GoToScythe;
            _phaseTimer = 0f;
            _ctx.Motor.ResetForSkillCharge(zeroVelocity: true);
            _ctx.Motor.FaceTarget(_ctx.ActiveScythe.transform.position.x);
            _ctx.Animator.PlayState("lanceFauxDash_load");
        }

        private void TickGoToScythe(float dt)
        {
            if (_ctx.ActiveScythe == null)
            {
                RecoverFromMissingScythe();
                return;
            }

            _phaseTimer += dt;
            if (_phaseTimer >= GoToScytheLoadSeconds)
            {
                EnterDashingToScythe();
            }
        }

        private void EnterDashingToScythe()
        {
            if (_ctx.ActiveScythe == null)
            {
                RecoverFromMissingScythe();
                return;
            }

            BossDeathData.BossSkillConfig skill = _ctx.Data != null ? _ctx.Data.ScytheThrow : null;
            float dashSpeed = skill != null && skill.MoveSpeed > 0f ? skill.MoveSpeed : DefaultDashSpeed;
            Vector2 scythePos = GetScythePosition();

            _subPhase = SubPhase.DashingToScythe;
            _phaseTimer = 0f;
            _ctx.Motor.FaceTarget(scythePos.x);
            _ctx.Motor.MoveConstantTo(scythePos, dashSpeed, _ctx.SpeedMultiplier);
            _ctx.Animator.PlayState("lanceFauxDash_charge");
            _ctx.BurstCloakWisps(14);
        }

        private void TickDashingToScythe(float dt)
        {
            if (_ctx.ActiveScythe == null)
            {
                RecoverFromMissingScythe();
                return;
            }

            _phaseTimer += dt;
            Vector2 scythePos = GetScythePosition();
            BossDeathData.BossSkillConfig skill = _ctx.Data != null ? _ctx.Data.ScytheThrow : null;
            float dashSpeed = skill != null && skill.MoveSpeed > 0f ? skill.MoveSpeed : DefaultDashSpeed;
            _ctx.Motor.MoveConstantTo(scythePos, dashSpeed, _ctx.SpeedMultiplier);

            float dist = Vector2.Distance(_ctx.CenterPosition, scythePos);
            if (dist <= PickupRadiusUnits || _ctx.Motor.HasArrived || _phaseTimer >= DashSafetyTimeoutSeconds)
            {
                CompleteThrowAndCleanup();
            }
        }

        private void RecoverFromMissingScythe()
        {
            RecoveredFromDestroyedScythe = true;
            CompleteThrowAndCleanup();
        }

        private void CompleteThrowAndCleanup()
        {
            ReleaseHandle(ref _activeSummonVfx, ref _activeSummonVfxToken);
            _ctx.BurstCloakWisps(10);
            _ctx.DestroyActiveScythe();
            _ctx.Motor.StopImmediate();
            _ctx.HasSuperArmor = false;
            _fromComboChain = false;
            _chargeMultiplier = 1f;

            BossDeathData.BossSkillConfig skill = _ctx.Data != null ? _ctx.Data.ScytheThrow : null;
            Vector2 lockRange = skill != null ? skill.AiLockAfterRange : new Vector2(1.5f, 2.5f);
            float lockSeconds = _ctx.Controller.NextRandom(lockRange.x, lockRange.y);
            _ctx.Controller.CompleteCurrentAction(lockSeconds);
        }

        private void OnInterruptedDuringCharge()
        {
            ReleaseHandle(ref _activeSummonVfx, ref _activeSummonVfxToken);
            _ctx.HasSuperArmor = false;
            _fromComboChain = false;
            _chargeMultiplier = 1f;
            _ctx.PutSkillOnCooldown(DeathSkillId.ScytheThrow);
            BossDeathData.BossSkillConfig skill = _ctx.Data != null ? _ctx.Data.ScytheThrow : null;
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

        private Vector2 GetScythePosition()
        {
            DeathScytheEntity entity = _ctx.ActiveScytheEntity;
            return entity != null ? entity.Position : (Vector2)_ctx.ActiveScythe.transform.position;
        }
    }
}
