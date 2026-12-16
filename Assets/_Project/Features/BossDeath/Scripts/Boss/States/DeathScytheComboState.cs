using System.Collections.Generic;
using DeadCells.Combat;
using DeadCells.Core.StateMachine;
using DeadCells.VFX;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Stage 3 ScytheCombo skill (Death.hx):
    /// Moves via Distance mode (0.7) to nearest arena edge -> faces inward -> charges 2.2s (fxSytheSummoning),
    /// shifting to Constant move (2.5 -> 7.5 u/s) at chargeRatio > 0.95 toward opposite edge at
    /// Max(heroFootY + 2.21875u, floorY + 2.0625u) -> executes with Super-Armor at speed 7.0 (21.0 u/s),
    /// front rect hitbox 3.75u x 7.5u ticking every 0.1s with 1.0s dt per-target cooldown and stealing 1 SoulOrb on hit ->
    /// at opposite edge, 50% chance waits 0.1s, flips inward, and chains into ScytheThrow (chargeMul = 0.5) if ready;
    /// else plays hacheMenu_deleteSythe, clears Super-Armor, and locks AI 0.8-1.3s.
    /// </summary>
    public sealed class DeathScytheComboState : IState
    {
        public enum SubPhase
        {
            None = 0,
            MoveToEdge = 1,
            Charge = 2,
            Execute = 3,
            ChainDelay = 4
        }

        private struct TargetCooldown
        {
            public Health Target;
            public float Remaining;
        }

        private const float EdgeApproachDistanceSpeed = 0.7f;
        private const float DefaultChargeSeconds = 2.2f;
        private const float ChargePreMoveRatio = 0.95f;
        private const float DefaultPreMoveSpeed = 2.5f;
        private const float DefaultDashSpeed = 7.0f;
        private const float HeroFootOffsetY = 2.21875f;
        private const float FloorMinCenterOffsetY = 2.0625f;
        private const float DefaultHitboxWidthUnits = 3.75f;
        private const float DefaultHitboxHeightUnits = 7.5f;
        private const float DefaultTickIntervalSeconds = 0.1f;
        private const float PerTargetHitCooldownSeconds = 1.0f;
        private const float ChainToThrowProbability = 0.5f;
        private const float ChainDelaySeconds = 0.1f;
        private const float ChainThrowChargeMultiplier = 0.5f;
        private const float ApproachSafetyTimeoutSeconds = 2.5f;
        private const float DashSafetyTimeoutSeconds = 3.0f;
        private const float DashTrailSparkIntervalSeconds = 0.14f;

        private readonly DeathContext _ctx;
        private readonly List<TargetCooldown> _targetCooldowns = new List<TargetCooldown>(4);

        private PooledVfx _activeSummonVfx;
        private uint _activeSummonVfxToken;
        private PooledVfx _activeComboSwingVfx;
        private uint _activeComboSwingVfxToken;
        private SubPhase _subPhase;
        private float _startEdgeX;
        private float _oppositeEdgeX;
        private int _dashDirection = 1;
        private float _dashTargetY;
        private float _phaseTimer;
        private float _chargeDuration;
        private float _hitTickAccum;
        private float _trailSparkAccum;
        private bool _preMoveStarted;
        private bool _hacheLoadStarted;

        public SubPhase CurrentSubPhase => _subPhase;
        public bool WillChainToThrow { get; private set; }
        public float HitboxWidthUnits => ResolveSkillWidth();
        public float HitboxHeightUnits => ResolveSkillHeight();

        public DeathScytheComboState(DeathContext context)
        {
            _ctx = context;
        }

        public void Enter()
        {
            ReleaseAllActiveVfx();
            _targetCooldowns.Clear();
            _phaseTimer = 0f;
            _hitTickAccum = 0f;
            _preMoveStarted = false;
            _hacheLoadStarted = false;
            WillChainToThrow = false;

            float leftX = _ctx.ArenaLeftX;
            float rightX = _ctx.ArenaRightX;
            float currentX = _ctx.CenterPosition.x;

            if (Mathf.Abs(currentX - leftX) <= Mathf.Abs(currentX - rightX))
            {
                _startEdgeX = leftX;
                _oppositeEdgeX = rightX;
                _dashDirection = 1;
            }
            else
            {
                _startEdgeX = rightX;
                _oppositeEdgeX = leftX;
                _dashDirection = -1;
            }

            float minY = _ctx.FloorY + (_ctx.Data != null ? _ctx.Data.HoverMinCenterYOffset : 2.5f);
            float maxY = _ctx.FloorY + (_ctx.Data != null ? _ctx.Data.HoverMaxCenterYOffset : 4.8f);
            float approachY = Mathf.Clamp(_ctx.CenterPosition.y, minY, maxY);

            _ctx.IsChargingSkill = false;
            _ctx.HasSuperArmor = false;
            _ctx.ActiveSkillInterruptCallback = null;
            _ctx.Motor.SetFacing(_dashDirection);
            _ctx.Motor.MoveDistanceTo(new Vector2(_startEdgeX, approachY), EdgeApproachDistanceSpeed, _ctx.SpeedMultiplier);
            _ctx.Animator.PlayState("idle");
            _subPhase = SubPhase.MoveToEdge;
        }

        public void Exit()
        {
            ReleaseAllActiveVfx();
            _ctx.IsChargingSkill = false;
            _ctx.ActiveSkillInterruptCallback = null;
            if (_subPhase != SubPhase.ChainDelay)
            {
                _ctx.HasSuperArmor = false;
            }

            _subPhase = SubPhase.None;
            _targetCooldowns.Clear();
        }

        public void Tick()
        {
            float dt = _ctx.Controller.CurrentTickDt;
            if (dt <= 0f)
            {
                return;
            }

            TickTargetCooldowns(dt);

            switch (_subPhase)
            {
                case SubPhase.MoveToEdge:
                    TickMoveToEdge(dt);
                    break;
                case SubPhase.Charge:
                    TickCharge(dt);
                    break;
                case SubPhase.Execute:
                    TickExecute(dt);
                    break;
                case SubPhase.ChainDelay:
                    TickChainDelay(dt);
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
            BossDeathData.BossSkillConfig skill = _ctx.Data != null ? _ctx.Data.ScytheCombo : null;
            float speedMul = _ctx.SpeedMultiplier;

            _subPhase = SubPhase.Charge;
            _phaseTimer = 0f;
            _preMoveStarted = false;
            _hacheLoadStarted = false;
            _chargeDuration = (skill != null && skill.ChargeSeconds > 0f ? skill.ChargeSeconds : DefaultChargeSeconds) / speedMul;

            _ctx.Motor.ResetForSkillCharge(zeroVelocity: true);
            _ctx.Motor.SetFacing(_dashDirection);
            _ctx.IsChargingSkill = true;
            _ctx.HasSuperArmor = false;
            _ctx.ActiveSkillInterruptCallback = OnInterruptedDuringCharge;

            _ctx.Animator.PlayState("invocation_start", skill != null ? skill.ChargeAnimSpeed : 1f);
            if (skill != null)
            {
                _ctx.PlaySfx(skill.SfxCharge);
            }

            ReleaseHandle(ref _activeSummonVfx, ref _activeSummonVfxToken);
            if (_ctx.Vfx != null && _ctx.Data != null && _ctx.Data.Vfx.ScytheSummoningVfx != null)
            {
                _activeSummonVfx = _ctx.Vfx.PlayHandle(
                    _ctx.Data.Vfx.ScytheSummoningVfx,
                    _ctx.FootWorldPosition,
                    flipX: _dashDirection < 0,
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

            _ctx.BurstCloakWisps(16);
        }

        private void TickCharge(float dt)
        {
            _phaseTimer += dt;
            float ratio = _chargeDuration > 0f ? (_phaseTimer / _chargeDuration) : 1f;

            if (!_hacheLoadStarted && _ctx.Animator.IsCurrentStateFinished())
            {
                _hacheLoadStarted = true;
                ReleaseHandle(ref _activeSummonVfx, ref _activeSummonVfxToken);
                BossDeathData.BossSkillConfig skill = _ctx.Data != null ? _ctx.Data.ScytheCombo : null;
                _ctx.Animator.PlayState("hacheMenu_load", skill != null ? skill.ChargeAnimSpeed : 1f);
            }

            if (!_preMoveStarted && ratio > ChargePreMoveRatio)
            {
                _preMoveStarted = true;
                BossDeathData.BossSkillConfig skill = _ctx.Data != null ? _ctx.Data.ScytheCombo : null;
                float moveSpeed = skill != null && skill.MoveSpeed > 0f ? skill.MoveSpeed : DefaultPreMoveSpeed;
                _dashTargetY = ComputeDashTargetY();
                _ctx.Motor.MoveConstantTo(new Vector2(_oppositeEdgeX, _dashTargetY), moveSpeed, _ctx.SpeedMultiplier);
            }

            if (_phaseTimer >= _chargeDuration)
            {
                EnterExecute();
            }
        }

        private void EnterExecute()
        {
            ReleaseHandle(ref _activeSummonVfx, ref _activeSummonVfxToken);
            ReleaseHandle(ref _activeComboSwingVfx, ref _activeComboSwingVfxToken);

            BossDeathData.BossSkillConfig skill = _ctx.Data != null ? _ctx.Data.ScytheCombo : null;
            float dashSpeed = skill != null && skill.Speed > 0f ? skill.Speed : DefaultDashSpeed;
            if (!_preMoveStarted)
            {
                _dashTargetY = ComputeDashTargetY();
            }

            _subPhase = SubPhase.Execute;
            _phaseTimer = 0f;
            _hitTickAccum = 0f;
            _trailSparkAccum = 0f;
            _lastHitboxBossPos = _ctx.CenterPosition;

            _ctx.IsChargingSkill = false;
            _ctx.ActiveSkillInterruptCallback = null;
            _ctx.HasSuperArmor = true;
            _ctx.PutSkillOnCooldown(DeathSkillId.ScytheCombo);

            _ctx.Motor.SetFacing(_dashDirection);
            _ctx.Motor.MoveConstantTo(new Vector2(_oppositeEdgeX, _dashTargetY), dashSpeed, _ctx.SpeedMultiplier);
            _ctx.Animator.PlayState("hacheMenu", skill != null ? skill.ExecAnimSpeed : 1f);

            if (skill != null)
            {
                _ctx.PlaySfx(skill.SfxRelease);
            }

            // Single looping FXAtkHacheMenu attached directly to Boss Visual (Death.hx:1868-1881)
            if (_ctx.Vfx != null && _ctx.Data != null && _ctx.Data.Vfx.ScytheComboSwingVfx != null)
            {
                _activeComboSwingVfx = _ctx.Vfx.PlayHandle(
                    _ctx.Data.Vfx.ScytheComboSwingVfx,
                    _ctx.FootWorldPosition,
                    flipX: _dashDirection < 0,
                    scale: 1.0f);
                _activeComboSwingVfxToken = _activeComboSwingVfx != null ? _activeComboSwingVfx.PlaybackToken : 0u;
                if (_activeComboSwingVfx != null)
                {
                    _activeComboSwingVfx.SetLoop(true);
                    if (_ctx.BossVisualTransform != null)
                    {
                        _activeComboSwingVfx.AttachTo(
                            _ctx.BossVisualTransform,
                            _ctx.BossVisualFootLocalOffset,
                            syncFlip: true,
                            flipSource: _ctx.BossSpriteRenderer);
                    }
                }
            }

            _ctx.BurstCloakWisps(18);
            _ctx.CameraFollow?.Shake(0.22f, 0.20f);

            EvaluateFrontHitbox();
        }

        private void TickExecute(float dt)
        {
            _phaseTimer += dt;
            BossDeathData.BossSkillConfig skill = _ctx.Data != null ? _ctx.Data.ScytheCombo : null;
            float tickInterval = skill != null && skill.TickIntervalSeconds > 0f
                ? skill.TickIntervalSeconds
                : DefaultTickIntervalSeconds;

            _hitTickAccum += dt;
            _trailSparkAccum += dt;

            if (_trailSparkAccum >= DashTrailSparkIntervalSeconds)
            {
                _trailSparkAccum -= DashTrailSparkIntervalSeconds;
                _ctx.BurstCloakWisps(4);
            }

            if (_hitTickAccum >= tickInterval)
            {
                while (_hitTickAccum >= tickInterval)
                {
                    _hitTickAccum -= tickInterval;
                }

                EvaluateFrontHitbox(_lastHitboxBossPos, _ctx.CenterPosition);
                _lastHitboxBossPos = _ctx.CenterPosition;
            }

            if (_ctx.Motor.HasArrived || _phaseTimer >= DashSafetyTimeoutSeconds)
            {
                ReleaseHandle(ref _activeComboSwingVfx, ref _activeComboSwingVfxToken);
                _ctx.Motor.ResetForSkillCharge(zeroVelocity: true);

                bool canChainThrow =
                    _ctx.IsSkillUnlocked(DeathSkillId.ScytheThrow) &&
                    _ctx.IsSkillReady(DeathSkillId.ScytheThrow) &&
                    _ctx.Controller.ScytheThrowState != null;

                if (canChainThrow && _ctx.Controller.NextRandom(0f, 1f) < ChainToThrowProbability)
                {
                    WillChainToThrow = true;
                    _subPhase = SubPhase.ChainDelay;
                    _phaseTimer = 0f;
                    return;
                }

                FinishWithoutChain();
            }
        }

        private void TickChainDelay(float dt)
        {
            _phaseTimer += dt;
            if (_phaseTimer < ChainDelaySeconds)
            {
                return;
            }

            // Flip inward toward arena before chaining straight into ScytheThrow (skipping invocation_start)
            int inwardDir = -_dashDirection;
            _ctx.Motor.SetFacing(inwardDir);
            _ctx.Controller.ScytheThrowState.ConfigureFromComboChain(ChainThrowChargeMultiplier);
            if (!_ctx.Controller.TryDispatchActionState(DeathAction.ScytheThrow))
            {
                FinishWithoutChain();
            }
        }

        private void FinishWithoutChain()
        {
            ReleaseAllActiveVfx();
            _ctx.Animator.PlayState("hacheMenu_deleteSythe");
            if (_ctx.Vfx != null && _ctx.Data != null && _ctx.Data.Vfx.ScytheDeleteVfx != null)
            {
                _ctx.Vfx.PlayHandle(_ctx.Data.Vfx.ScytheDeleteVfx, _ctx.FootWorldPosition, flipX: _dashDirection < 0, scale: 1.0f);
            }

            _ctx.HasSuperArmor = false;
            BossDeathData.BossSkillConfig skill = _ctx.Data != null ? _ctx.Data.ScytheCombo : null;
            Vector2 lockRange = skill != null ? skill.AiLockAfterRange : new Vector2(0.8f, 1.3f);
            float lockSeconds = _ctx.Controller.NextRandom(lockRange.x, lockRange.y);
            _ctx.Controller.CompleteCurrentAction(lockSeconds);
        }

        private void OnInterruptedDuringCharge()
        {
            ReleaseAllActiveVfx();
            _ctx.HasSuperArmor = false;
            _ctx.PutSkillOnCooldown(DeathSkillId.ScytheCombo);
            BossDeathData.BossSkillConfig skill = _ctx.Data != null ? _ctx.Data.ScytheCombo : null;
            float interruptLock = skill != null ? skill.InterruptAiLockSeconds : 0.4f;
            _ctx.LockAi(interruptLock);
        }

        private void ReleaseAllActiveVfx()
        {
            ReleaseHandle(ref _activeSummonVfx, ref _activeSummonVfxToken);
            ReleaseHandle(ref _activeComboSwingVfx, ref _activeComboSwingVfxToken);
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

        private Vector2 _lastHitboxBossPos;

        private void EvaluateFrontHitbox()
        {
            Vector2 pos = _ctx.CenterPosition;
            EvaluateFrontHitbox(pos, pos);
            _lastHitboxBossPos = pos;
        }

        private void EvaluateFrontHitbox(Vector2 prevBossPos, Vector2 curBossPos)
        {
            BossDeathData.BossSkillConfig skill = _ctx.Data != null ? _ctx.Data.ScytheCombo : null;
            int damage = _ctx.Data != null && skill != null ? _ctx.Data.GetScaledDamage(skill) : 22;
            float width = ResolveSkillWidth();
            float height = ResolveSkillHeight();

            Vector2 prevCenter = new Vector2(prevBossPos.x + _dashDirection * (width * 0.5f), prevBossPos.y);
            Vector2 curCenter = new Vector2(curBossPos.x + _dashDirection * (width * 0.5f), curBossPos.y);
            float minX = Mathf.Min(prevCenter.x, curCenter.x) - width * 0.5f;
            float maxX = Mathf.Max(prevCenter.x, curCenter.x) + width * 0.5f;
            float minY = Mathf.Min(prevCenter.y, curCenter.y) - height * 0.5f;
            float maxY = Mathf.Max(prevCenter.y, curCenter.y) + height * 0.5f;
            Vector2 sweptCenter = new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
            Vector2 sweptSize = new Vector2(maxX - minX, maxY - minY);

            _ctx.TryDealBoxDamage(
                sweptCenter,
                sweptSize,
                damage,
                _dashDirection,
                knockback: 5f,
                canHitTarget: target => !IsTargetOnCooldown(target),
                onHit: (targetHealth, _) =>
                {
                    SetTargetCooldown(targetHealth, PerTargetHitCooldownSeconds);
                    if (_ctx.Player != null && targetHealth == _ctx.Player.Health)
                    {
                        _ctx.Souls.StealSoul(1, _ctx.HeroHeadPosition, _ctx.CenterPosition);
                    }
                });
        }

        private float ComputeDashTargetY()
        {
            float rawY = Mathf.Max(_ctx.HeroFootPosition.y + HeroFootOffsetY, _ctx.FloorY + FloorMinCenterOffsetY);
            float maxY = _ctx.CeilingY - (_ctx.Data != null ? _ctx.Data.HitboxHalfHeightUnits : FloorMinCenterOffsetY);
            return Mathf.Min(rawY, maxY);
        }

        private float ResolveSkillWidth()
        {
            BossDeathData.BossSkillConfig skill = _ctx.Data != null ? _ctx.Data.ScytheCombo : null;
            return skill != null && skill.HitboxWidthUnits > 0f ? skill.HitboxWidthUnits : DefaultHitboxWidthUnits;
        }

        private float ResolveSkillHeight()
        {
            BossDeathData.BossSkillConfig skill = _ctx.Data != null ? _ctx.Data.ScytheCombo : null;
            return skill != null && skill.HitboxHeightUnits > 0f ? skill.HitboxHeightUnits : DefaultHitboxHeightUnits;
        }

        private bool IsTargetOnCooldown(Health target)
        {
            for (int i = 0; i < _targetCooldowns.Count; i++)
            {
                if (_targetCooldowns[i].Target == target && _targetCooldowns[i].Remaining > 0f)
                {
                    return true;
                }
            }

            return false;
        }

        private void SetTargetCooldown(Health target, float duration)
        {
            for (int i = 0; i < _targetCooldowns.Count; i++)
            {
                if (_targetCooldowns[i].Target == target)
                {
                    _targetCooldowns[i] = new TargetCooldown { Target = target, Remaining = duration };
                    return;
                }
            }

            _targetCooldowns.Add(new TargetCooldown { Target = target, Remaining = duration });
        }

        private void TickTargetCooldowns(float dt)
        {
            for (int i = _targetCooldowns.Count - 1; i >= 0; i--)
            {
                TargetCooldown entry = _targetCooldowns[i];
                entry.Remaining -= dt;
                if (entry.Target == null || entry.Remaining <= 0f)
                {
                    _targetCooldowns.RemoveAt(i);
                }
                else
                {
                    _targetCooldowns[i] = entry;
                }
            }
        }
    }
}
