using System.Collections.Generic;
using DeadCells.Core.StateMachine;
using DeadCells.VFX;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Stage 2/3 BigScytheAtkDown + BigScytheAtkUp sweep state (Death.hx:495, 2036):
    /// Moves to playerX +/- 2.25u (flipping side if outside arena) -> charges Down (2.0s), re-faces Player once at >= 0.95,
    /// spawns 3 warning pillars at x + dir * (2.5u, 6.25u, 10.0u), y = floorY + 3.125u -> sweeps 12.0u x 37.5u front rect
    /// (stealing 1 SoulOrb on hit) -> if Stage 3 BigScytheAtkUp is unlocked & ready: 0.3s lock -> re-face -> 0.8s charge +
    /// 12.0u x 37.5u sweep (stealing 1 SoulOrb) -> fauchageUp_deleteSythe; else plays fauchageDown_deleteSythe;
    /// locks AI 1.2-2.5s.
    /// </summary>
    public sealed class DeathBigScytheSweepState : IState
    {
        public enum SubPhase
        {
            None = 0,
            MoveToPosition = 1,
            ChargeDown = 2,
            ChainPause = 3,
            ChargeUp = 4,
            DownEndFollowThrough = 5,
            UpEndFollowThrough = 6
        }

        private const float DesiredHorizontalOffsetUnits = 2.25f;
        private const float ApproachMoveSpeed = 4.6f;
        private const float ApproachSafetyTimeoutSeconds = 1.6f;
        private const float DefaultDownChargeSeconds = 2.0f;
        private const float DefaultUpChargeSeconds = 0.8f;
        private const float ReFaceChargeRatio = 0.275f;
        private const float ChainUpPauseSeconds = 0.25f;
        private const float DownEndFollowThroughFallbackSeconds = 0.72f;
        private const float UpEndFollowThroughFallbackSeconds = 0.65f;
        private const float DefaultSweepWidthUnits = 12.0f;
        private const float DefaultSweepHeightUnits = 37.5f;
        private const float WarningPillarOffsetYFromFloor = 3.125f;
        private const float DangerColumnHeightUnits = 20.0f;
        private const float DangerColumnNativeHeightUnits = 25.0f;
        private const float DangerColumnNativeGradientWidthUnits = 10f / 32f;
        private const float HitFrameLeadSeconds = 7f / 60f;
        private const float BigScytheDownOffsetX = 144f / 32f;
        private const float BigScytheDownOffsetY = -24f / 32f;
        private const float BigScytheUpOffsetX = -72f / 32f;
        private const float BigScytheUpOffsetY = 60f / 32f;

        private static readonly float[] WarningPillarHorizontalOffsets = { 2.5f, 6.25f, 10.0f };
        private static readonly float[] WarningPillarLoopSpeeds = { 0.88f, 1.04f, 1.16f };
        private static readonly float[] PreshotBurstCascadeSpeeds = { 1.0f, 0.6f, 0.3f };

        private readonly DeathContext _ctx;
        private readonly Vector2[] _warningPillars = new Vector2[3];
        private readonly PooledVfx[] _activeWarningPillarVfx = new PooledVfx[3];
        private readonly uint[] _activeWarningPillarTokens = new uint[3];
        private readonly PooledVfx[] _activeWarningBeamVfx = new PooledVfx[3];
        private readonly uint[] _activeWarningBeamTokens = new uint[3];

        private PooledVfx _activeSummonVfx;
        private uint _activeSummonVfxToken;
        private SubPhase _subPhase;
        private float _phaseTimer;
        private float _chargeDuration;
        private int _chargeAnimStage;
        private bool _endAnimTriggered;
        private bool _reFacedDuringDownCharge;
        private bool _completedNormally;

        public SubPhase CurrentSubPhase => _subPhase;
        public bool ExecutedDownSweep { get; private set; }
        public bool ExecutedUpSweep { get; private set; }
        public string LastDeleteClipName { get; private set; } = string.Empty;
        public IReadOnlyList<Vector2> WarningPillarPositions => _warningPillars;
        public IReadOnlyList<PooledVfx> ActiveWarningPillarVfx => _activeWarningPillarVfx;
        public IReadOnlyList<PooledVfx> ActiveWarningBeamVfx => _activeWarningBeamVfx;
        public int WarningPillarResyncCount { get; private set; }

        public DeathBigScytheSweepState(DeathContext context)
        {
            _ctx = context;
        }

        public void Enter()
        {
            _phaseTimer = 0f;
            _chargeAnimStage = 0;
            _endAnimTriggered = false;
            _reFacedDuringDownCharge = false;
            _completedNormally = false;
            ExecutedDownSweep = false;
            ExecutedUpSweep = false;
            LastDeleteClipName = string.Empty;
            WarningPillarResyncCount = 0;
            ReleaseAllActiveVfx();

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
            float targetY = Mathf.Clamp(_ctx.HeroCenterPosition.y + 1.5f, minY, maxY);

            _ctx.IsChargingSkill = false;
            _ctx.HasSuperArmor = false;
            _ctx.ActiveSkillInterruptCallback = null;
            _ctx.Motor.FaceTarget(heroX);
            _ctx.Motor.MoveConstantTo(new Vector2(targetX, targetY), ApproachMoveSpeed, _ctx.SpeedMultiplier);
            _ctx.Animator.PlayState("idle");
            _subPhase = SubPhase.MoveToPosition;
        }

        public void Exit()
        {
            ReleaseHandle(ref _activeSummonVfx, ref _activeSummonVfxToken);
            ReleaseVfxSlots(_activeWarningPillarVfx, _activeWarningPillarTokens);
            if (!_completedNormally)
            {
                ReleaseVfxSlots(_activeWarningBeamVfx, _activeWarningBeamTokens);
            }

            _completedNormally = false;
            _ctx.IsChargingSkill = false;
            _ctx.HasSuperArmor = false;
            _ctx.ActiveSkillInterruptCallback = null;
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
                case SubPhase.MoveToPosition:
                    TickMoveToPosition(dt);
                    break;
                case SubPhase.ChargeDown:
                    TickChargeDown(dt);
                    break;
                case SubPhase.ChainPause:
                    TickChainPause(dt);
                    break;
                case SubPhase.ChargeUp:
                    TickChargeUp(dt);
                    break;
                case SubPhase.DownEndFollowThrough:
                    TickDownEndFollowThrough(dt);
                    break;
                case SubPhase.UpEndFollowThrough:
                    TickUpEndFollowThrough(dt);
                    break;
            }
        }

        public void FixedTick() { }

        private void TickMoveToPosition(float dt)
        {
            _phaseTimer += dt;
            _ctx.Motor.FaceTarget(_ctx.HeroCenterPosition.x);

            if (_ctx.Motor.HasArrived || _phaseTimer >= ApproachSafetyTimeoutSeconds)
            {
                EnterChargeDown();
            }
        }

        private void EnterChargeDown()
        {
            BossDeathData.BossSkillConfig downSkill = _ctx.Data != null ? _ctx.Data.BigScytheAtkDown : null;
            float speedMul = _ctx.SpeedMultiplier;
            float chargeAnimSpeed = downSkill != null ? downSkill.ChargeAnimSpeed : 1f;

            _subPhase = SubPhase.ChargeDown;
            _phaseTimer = 0f;
            _chargeAnimStage = 0;
            _endAnimTriggered = false;
            _reFacedDuringDownCharge = false;
            _chargeDuration = (downSkill != null && downSkill.ChargeSeconds > 0f ? downSkill.ChargeSeconds : DefaultDownChargeSeconds) / speedMul;

            _ctx.Motor.ResetForSkillCharge(zeroVelocity: true);
            _ctx.Motor.FaceTarget(_ctx.HeroCenterPosition.x);
            _ctx.IsChargingSkill = true;
            _ctx.HasSuperArmor = false;
            _ctx.ActiveSkillInterruptCallback = OnInterruptedDown;

            _ctx.Animator.PlayState("invocation_start", chargeAnimSpeed);
            _ctx.BurstCloakWisps(14);
            ReleaseHandle(ref _activeSummonVfx, ref _activeSummonVfxToken);
            if (_ctx.Vfx != null && _ctx.Data != null && _ctx.Data.Vfx.ScytheSummoningVfx != null)
            {
                _activeSummonVfx = _ctx.Vfx.PlayHandle(
                    _ctx.Data.Vfx.ScytheSummoningVfx,
                    _ctx.FootWorldPosition,
                    flipX: _ctx.Motor.FacingDirection < 0,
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

            if (downSkill != null)
            {
                _ctx.PlaySfx(downSkill.SfxCharge);
            }

            SpawnWarningPillars();
        }

        private void TickChargeDown(float dt)
        {
            _phaseTimer += dt;
            float ratio = _chargeDuration > 0f ? (_phaseTimer / _chargeDuration) : 1f;

            if (!_reFacedDuringDownCharge && ratio >= ReFaceChargeRatio)
            {
                _reFacedDuringDownCharge = true;
                int prevDir = _ctx.Motor.FacingDirection;
                _ctx.Motor.FaceTarget(_ctx.HeroCenterPosition.x);
                UpdateWarningPillarPositions();
                SyncOrRespawnWarningPillarVfx(flippedFacing: _ctx.Motor.FacingDirection != prevDir);
            }
            else
            {
                TrackWarningPillarsToBossX();
            }

            BossDeathData.BossSkillConfig downSkill = _ctx.Data != null ? _ctx.Data.BigScytheAtkDown : null;
            float chargeAnimSpeed = downSkill != null ? downSkill.ChargeAnimSpeed : 1f;
            float remaining = _chargeDuration - _phaseTimer;

            if (!_endAnimTriggered && remaining <= HitFrameLeadSeconds)
            {
                TriggerDownAttackAnim(downSkill);
            }
            else if (!_endAnimTriggered)
            {
                if (_chargeAnimStage == 0 && _ctx.Animator.IsCurrentStateFinished())
                {
                    _chargeAnimStage = 1;
                    ReleaseHandle(ref _activeSummonVfx, ref _activeSummonVfxToken);
                    _ctx.Animator.PlayState("fauchageDown_load", chargeAnimSpeed);
                }
                else if (_chargeAnimStage == 1 && _ctx.Animator.IsCurrentStateFinished())
                {
                    _chargeAnimStage = 2;
                    _ctx.Animator.PlayState("fauchageDown_charge", chargeAnimSpeed);
                }
            }

            if (_phaseTimer >= _chargeDuration)
            {
                ExecuteDownSweep();
            }
        }

        private void TriggerDownAttackAnim(BossDeathData.BossSkillConfig downSkill)
        {
            _endAnimTriggered = true;
            ReleaseHandle(ref _activeSummonVfx, ref _activeSummonVfxToken);
            int dir = _ctx.Motor.FacingDirection;
            _ctx.Animator.PlayState("fauchageDown_end", downSkill != null ? downSkill.ExecAnimSpeed : 1f);

            if (_ctx.Vfx != null && _ctx.Data != null && _ctx.Data.Vfx.BigScytheDownVfx != null)
            {
                Vector2 slashPos = _ctx.FootWorldPosition + new Vector2(dir * BigScytheDownOffsetX, BigScytheDownOffsetY);
                _ctx.Vfx.PlayHandle(_ctx.Data.Vfx.BigScytheDownVfx, slashPos, flipX: dir < 0, scale: 1.0f);
            }
        }

        private void ExecuteDownSweep()
        {
            ReleaseHandle(ref _activeSummonVfx, ref _activeSummonVfxToken);
            ReleaseVfxSlots(_activeWarningPillarVfx, _activeWarningPillarTokens);
            BossDeathData.BossSkillConfig downSkill = _ctx.Data != null ? _ctx.Data.BigScytheAtkDown : null;
            _ctx.IsChargingSkill = false;
            _ctx.ActiveSkillInterruptCallback = null;
            _ctx.PutSkillOnCooldown(DeathSkillId.BigScytheAtkDown);

            int dir = _ctx.Motor.FacingDirection;
            if (!_endAnimTriggered)
            {
                TriggerDownAttackAnim(downSkill);
            }

            if (downSkill != null)
            {
                _ctx.PlaySfx(downSkill.SfxRelease);
            }

            UpdateWarningPillarPositions();
            SpawnExecutePreshotBurstsAndColumn(downSkill, dir);

            _ctx.BurstCloakWisps(18);
            _ctx.CameraFollow?.Shake(0.32f, 0.24f);
            _ctx.CameraFollow?.Punch(new Vector2(dir, -0.35f).normalized, 0.24f, 0.14f);

            EvaluateSweepHitbox(downSkill, dir);
            ExecutedDownSweep = true;

            if (_ctx.IsSkillUnlocked(DeathSkillId.BigScytheAtkUp) && _ctx.IsSkillReady(DeathSkillId.BigScytheAtkUp))
            {
                _subPhase = SubPhase.ChainPause;
                _phaseTimer = 0f;
                return;
            }

            _subPhase = SubPhase.DownEndFollowThrough;
            _phaseTimer = 0f;
        }

        private void TickDownEndFollowThrough(float dt)
        {
            _phaseTimer += dt;
            BossDeathData.BossSkillConfig downSkill = _ctx.Data != null ? _ctx.Data.BigScytheAtkDown : null;
            float execSpeed = downSkill != null && downSkill.ExecAnimSpeed > 0.01f ? downSkill.ExecAnimSpeed : 1f;
            if (_ctx.Animator.IsCurrentStateFinished() || _phaseTimer >= DownEndFollowThroughFallbackSeconds / execSpeed)
            {
                FinishSweep("fauchageDown_deleteSythe", downSkill, isUpSweep: false);
            }
        }

        private void TickChainPause(float dt)
        {
            _phaseTimer += dt;
            if (_phaseTimer >= ChainUpPauseSeconds)
            {
                EnterChargeUp();
            }
        }

        private void EnterChargeUp()
        {
            BossDeathData.BossSkillConfig upSkill = _ctx.Data != null ? _ctx.Data.BigScytheAtkUp : null;
            float speedMul = _ctx.SpeedMultiplier;
            float chargeAnimSpeed = upSkill != null ? upSkill.ChargeAnimSpeed : 1f;

            _subPhase = SubPhase.ChargeUp;
            _phaseTimer = 0f;
            _chargeAnimStage = 1;
            _endAnimTriggered = false;
            _chargeDuration = (upSkill != null && upSkill.ChargeSeconds > 0f ? upSkill.ChargeSeconds : DefaultUpChargeSeconds) / speedMul;

            _ctx.Motor.ResetForSkillCharge(zeroVelocity: true);
            _ctx.Motor.FaceTarget(_ctx.HeroCenterPosition.x);
            _ctx.IsChargingSkill = true;
            _ctx.HasSuperArmor = false;
            _ctx.ActiveSkillInterruptCallback = OnInterruptedUp;

            _ctx.Animator.PlayState("fauchageUp_load", chargeAnimSpeed);
            if (upSkill != null)
            {
                _ctx.PlaySfx(upSkill.SfxCharge);
            }

            SpawnWarningPillars();
        }

        private void TickChargeUp(float dt)
        {
            _phaseTimer += dt;
            TrackWarningPillarsToBossX();

            BossDeathData.BossSkillConfig upSkill = _ctx.Data != null ? _ctx.Data.BigScytheAtkUp : null;
            float chargeAnimSpeed = upSkill != null ? upSkill.ChargeAnimSpeed : 1f;
            float remaining = _chargeDuration - _phaseTimer;

            if (!_endAnimTriggered && remaining <= HitFrameLeadSeconds)
            {
                TriggerUpAttackAnim(upSkill);
            }
            else if (!_endAnimTriggered && _chargeAnimStage == 1 && _ctx.Animator.IsCurrentStateFinished())
            {
                _chargeAnimStage = 2;
                _ctx.Animator.PlayState("fauchageUp_charge", chargeAnimSpeed);
            }

            if (_phaseTimer >= _chargeDuration)
            {
                ExecuteUpSweep();
            }
        }

        private void TriggerUpAttackAnim(BossDeathData.BossSkillConfig upSkill)
        {
            _endAnimTriggered = true;
            int dir = _ctx.Motor.FacingDirection;
            _ctx.Animator.PlayState("fauchageUp_end", upSkill != null ? upSkill.ExecAnimSpeed : 1f);

            if (_ctx.Vfx != null && _ctx.Data != null && _ctx.Data.Vfx.BigScytheUpVfx != null)
            {
                Vector2 slashPos = _ctx.FootWorldPosition + new Vector2(dir * BigScytheUpOffsetX, BigScytheUpOffsetY);
                _ctx.Vfx.PlayHandle(_ctx.Data.Vfx.BigScytheUpVfx, slashPos, flipX: dir < 0, scale: 1.0f);
            }
        }

        private void ExecuteUpSweep()
        {
            ReleaseVfxSlots(_activeWarningPillarVfx, _activeWarningPillarTokens);
            BossDeathData.BossSkillConfig upSkill = _ctx.Data != null ? _ctx.Data.BigScytheAtkUp : null;
            _ctx.IsChargingSkill = false;
            _ctx.ActiveSkillInterruptCallback = null;
            _ctx.PutSkillOnCooldown(DeathSkillId.BigScytheAtkUp);

            int dir = _ctx.Motor.FacingDirection;
            if (!_endAnimTriggered)
            {
                TriggerUpAttackAnim(upSkill);
            }

            if (upSkill != null)
            {
                _ctx.PlaySfx(upSkill.SfxRelease);
            }

            UpdateWarningPillarPositions();
            SpawnExecutePreshotBurstsAndColumn(upSkill, dir);

            _ctx.BurstCloakWisps(18);
            _ctx.CameraFollow?.Shake(0.32f, 0.24f);
            _ctx.CameraFollow?.Punch(new Vector2(dir, 0.35f).normalized, 0.24f, 0.14f);

            EvaluateSweepHitbox(upSkill, dir);
            ExecutedUpSweep = true;

            _subPhase = SubPhase.UpEndFollowThrough;
            _phaseTimer = 0f;
        }

        private void TickUpEndFollowThrough(float dt)
        {
            _phaseTimer += dt;
            BossDeathData.BossSkillConfig upSkill = _ctx.Data != null ? _ctx.Data.BigScytheAtkUp : null;
            float execSpeed = upSkill != null && upSkill.ExecAnimSpeed > 0.01f ? upSkill.ExecAnimSpeed : 1f;
            if (_ctx.Animator.IsCurrentStateFinished() || _phaseTimer >= UpEndFollowThroughFallbackSeconds / execSpeed)
            {
                FinishSweep("fauchageUp_deleteSythe", upSkill, isUpSweep: true);
            }
        }

        private void FinishSweep(string deleteClipName, BossDeathData.BossSkillConfig skill, bool isUpSweep)
        {
            LastDeleteClipName = deleteClipName;
            _ctx.Animator.PlayState(deleteClipName);
            if (_ctx.Vfx != null && _ctx.Data != null)
            {
                VfxDefinition deleteVfx = isUpSweep
                    ? _ctx.Data.Vfx.BigScytheDeleteUpVfx
                    : _ctx.Data.Vfx.BigScytheDeleteDownVfx;
                if (deleteVfx != null)
                {
                    _ctx.Vfx.PlayHandle(deleteVfx, _ctx.FootWorldPosition, flipX: _ctx.Motor.FacingDirection < 0, scale: 1.0f);
                }
            }

            _completedNormally = true;
            Vector2 lockRange = skill != null ? skill.AiLockAfterRange : new Vector2(1.2f, 2.5f);
            float lockSeconds = _ctx.Controller.NextRandom(lockRange.x, lockRange.y);
            _ctx.Controller.CompleteCurrentAction(lockSeconds);
        }

        private void EvaluateSweepHitbox(BossDeathData.BossSkillConfig skill, int dir)
        {
            int damage = _ctx.Data != null && skill != null ? _ctx.Data.GetScaledDamage(skill) : 26;
            float width = skill != null && skill.HitboxWidthUnits > 0f ? skill.HitboxWidthUnits : DefaultSweepWidthUnits;
            float height = skill != null && skill.HitboxHeightUnits > 0f ? skill.HitboxHeightUnits : DefaultSweepHeightUnits;
            Vector2 boxCenter = new Vector2(_ctx.CenterPosition.x + dir * (width * 0.5f), _ctx.CenterPosition.y);

            _ctx.TryDealBoxDamage(
                boxCenter,
                new Vector2(width, height),
                damage,
                dir,
                knockback: 6f,
                canHitTarget: null,
                onHit: (targetHealth, _) =>
                {
                    if (_ctx.Player != null && targetHealth == _ctx.Player.Health)
                    {
                        _ctx.Souls.StealSoul(1, _ctx.HeroHeadPosition, _ctx.CenterPosition);
                    }
                });
        }

        private void SpawnWarningPillars()
        {
            ReleaseVfxSlots(_activeWarningPillarVfx, _activeWarningPillarTokens);
            UpdateWarningPillarPositions();
            if (_ctx.Vfx == null || _ctx.Data == null)
            {
                return;
            }

            VfxDefinition loopDef = _ctx.Data.Vfx.BigScythePreshotLoopVfx;
            if (loopDef == null)
            {
                return;
            }

            bool flipX = _ctx.Motor.FacingDirection < 0;
            for (int i = 0; i < _warningPillars.Length; i++)
            {
                PooledVfx handle = _ctx.Vfx.PlayHandle(loopDef, _warningPillars[i], flipX: flipX, scale: 1.0f);
                if (handle != null)
                {
                    handle.SetLoop(true);
                    handle.SetSpeedMultiplier(WarningPillarLoopSpeeds[i]);
                }

                _activeWarningPillarVfx[i] = handle;
                _activeWarningPillarTokens[i] = handle != null ? handle.PlaybackToken : 0u;
            }
        }

        private void TrackWarningPillarsToBossX()
        {
            UpdateWarningPillarPositions();
            bool flipX = _ctx.Motor.FacingDirection < 0;
            for (int i = 0; i < _warningPillars.Length; i++)
            {
                PooledVfx handle = _activeWarningPillarVfx[i];
                if (handle != null && handle.IsPlayingToken(_activeWarningPillarTokens[i]))
                {
                    Vector3 cur = handle.transform.position;
                    handle.transform.position = new Vector3(_warningPillars[i].x, _warningPillars[i].y, cur.z);
                    if (handle.TryGetComponent(out SpriteRenderer sr))
                    {
                        sr.flipX = flipX;
                    }
                }
            }
        }

        private void SyncOrRespawnWarningPillarVfx(bool flippedFacing)
        {
            if (!flippedFacing)
            {
                return;
            }

            WarningPillarResyncCount++;
            if (_ctx.Vfx == null || _ctx.Data == null)
            {
                ReleaseVfxSlots(_activeWarningPillarVfx, _activeWarningPillarTokens);
                return;
            }

            VfxDefinition loopDef = _ctx.Data.Vfx.BigScythePreshotLoopVfx;
            if (loopDef == null)
            {
                return;
            }

            bool flipX = _ctx.Motor.FacingDirection < 0;
            for (int i = 0; i < _warningPillars.Length; i++)
            {
                PooledVfx handle = _activeWarningPillarVfx[i];
                if (handle != null && handle.IsPlayingToken(_activeWarningPillarTokens[i]) && handle.Definition == loopDef)
                {
                    Vector3 cur = handle.transform.position;
                    handle.transform.position = new Vector3(_warningPillars[i].x, _warningPillars[i].y, cur.z);
                    if (handle.TryGetComponent(out SpriteRenderer sr))
                    {
                        sr.flipX = flipX;
                    }
                }
                else
                {
                    ReleaseHandle(ref _activeWarningPillarVfx[i], ref _activeWarningPillarTokens[i]);
                    PooledVfx fresh = _ctx.Vfx.PlayHandle(loopDef, _warningPillars[i], flipX: flipX, scale: 1.0f);
                    if (fresh != null)
                    {
                        fresh.SetLoop(true);
                        fresh.SetSpeedMultiplier(WarningPillarLoopSpeeds[i]);
                    }

                    _activeWarningPillarVfx[i] = fresh;
                    _activeWarningPillarTokens[i] = fresh != null ? fresh.PlaybackToken : 0u;
                }
            }
        }

        private void SpawnExecutePreshotBurstsAndColumn(BossDeathData.BossSkillConfig skill, int dir)
        {
            ReleaseVfxSlots(_activeWarningBeamVfx, _activeWarningBeamTokens);
            if (_ctx.Vfx == null || _ctx.Data == null)
            {
                return;
            }

            bool flipX = dir < 0;

            // 3 cascading ground strike bursts (Death.hx:1436-1469, speeds 1.0 / 0.6 / 0.3)
            VfxDefinition burstDef = _ctx.Data.Vfx.BigScythePreshotStrikeVfx;
            if (burstDef != null)
            {
                for (int i = 0; i < _warningPillars.Length; i++)
                {
                    PooledVfx burst = _ctx.Vfx.PlayHandle(burstDef, _warningPillars[i], flipX: flipX, scale: 1.0f);
                    burst?.SetSpeedMultiplier(PreshotBurstCascadeSpeeds[i]);
                }
            }

            // Single framed vertical danger column from FloorY upward (zero underground bleed, zero 3x overlap)
            float width = skill != null && skill.HitboxWidthUnits > 0f ? skill.HitboxWidthUnits : DefaultSweepWidthUnits;
            float baseX = _ctx.CenterPosition.x;
            float minX = dir > 0 ? baseX : baseX - width;
            float maxX = dir > 0 ? baseX + width : baseX;
            float centerX = (minX + maxX) * 0.5f;
            float columnCenterY = _ctx.FloorY + DangerColumnHeightUnits * 0.5f;

            VfxDefinition gradientDef = _ctx.Data.Vfx.BigScythePreshotGradientVfx;
            if (gradientDef != null)
            {
                PooledVfx centerFill = _ctx.Vfx.PlayHandle(gradientDef, new Vector2(centerX, columnCenterY), flipX: flipX, scale: 1.0f);
                if (centerFill != null)
                {
                    Vector2 spriteSize = ResolveSpriteBoundsSize(centerFill, DangerColumnNativeGradientWidthUnits, DangerColumnNativeHeightUnits);
                    float scaleX = width / Mathf.Max(0.05f, spriteSize.x);
                    float scaleY = DangerColumnHeightUnits / Mathf.Max(0.05f, spriteSize.y);
                    centerFill.SetScaleXY(new Vector2(scaleX, scaleY));
                    // Translucent spectral telegraph veil so arena sky & Death silhouette never clip behind a flat blue wall
                    centerFill.SetTintOverride(new Color(0.55f, 0.72f, 1.0f, 0.28f));
                }

                _activeWarningBeamVfx[0] = centerFill;
                _activeWarningBeamTokens[0] = centerFill != null ? centerFill.PlaybackToken : 0u;
            }

            VfxDefinition borderDef = _ctx.Data.Vfx.BigScythePreshotBeamVfx;
            if (borderDef != null)
            {
                PooledVfx leftBorder = _ctx.Vfx.PlayHandle(borderDef, new Vector2(minX, columnCenterY), flipX: false, scale: 1.0f);
                if (leftBorder != null)
                {
                    Vector2 spriteSize = ResolveSpriteBoundsSize(leftBorder, 7.47f, DangerColumnNativeHeightUnits);
                    float scaleY = DangerColumnHeightUnits / Mathf.Max(0.05f, spriteSize.y);
                    leftBorder.SetScaleXY(new Vector2(scaleY, scaleY));
                    leftBorder.SetTintOverride(new Color(0.76f, 0.88f, 1.0f, 0.52f));
                }

                PooledVfx rightBorder = _ctx.Vfx.PlayHandle(borderDef, new Vector2(maxX, columnCenterY), flipX: true, scale: 1.0f);
                if (rightBorder != null)
                {
                    Vector2 spriteSize = ResolveSpriteBoundsSize(rightBorder, 7.47f, DangerColumnNativeHeightUnits);
                    float scaleY = DangerColumnHeightUnits / Mathf.Max(0.05f, spriteSize.y);
                    rightBorder.SetScaleXY(new Vector2(scaleY, scaleY));
                    rightBorder.SetTintOverride(new Color(0.76f, 0.88f, 1.0f, 0.52f));
                }

                _activeWarningBeamVfx[1] = leftBorder;
                _activeWarningBeamTokens[1] = leftBorder != null ? leftBorder.PlaybackToken : 0u;
                _activeWarningBeamVfx[2] = rightBorder;
                _activeWarningBeamTokens[2] = rightBorder != null ? rightBorder.PlaybackToken : 0u;
            }
        }

        private static Vector2 ResolveSpriteBoundsSize(PooledVfx handle, float fallbackWidth, float fallbackHeight)
        {
            if (handle != null && handle.TryGetComponent(out SpriteRenderer sr) && sr.sprite != null)
            {
                Vector3 sz = sr.sprite.bounds.size;
                if (sz.x > 1e-4f && sz.y > 1e-4f)
                {
                    return new Vector2(sz.x, sz.y);
                }
            }

            return new Vector2(fallbackWidth, fallbackHeight);
        }

        private void ReleaseAllActiveVfx()
        {
            ReleaseHandle(ref _activeSummonVfx, ref _activeSummonVfxToken);
            ReleaseVfxSlots(_activeWarningPillarVfx, _activeWarningPillarTokens);
            ReleaseVfxSlots(_activeWarningBeamVfx, _activeWarningBeamTokens);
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

        private static void ReleaseVfxSlots(PooledVfx[] slots, uint[] tokens)
        {
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] != null)
                {
                    slots[i].StopAndRelease(tokens[i]);
                    slots[i] = null;
                }

                tokens[i] = 0u;
            }
        }

        private void UpdateWarningPillarPositions()
        {
            int dir = _ctx.Motor.FacingDirection;
            float baseX = _ctx.CenterPosition.x;
            float pillarY = _ctx.FloorY + WarningPillarOffsetYFromFloor;
            for (int i = 0; i < WarningPillarHorizontalOffsets.Length; i++)
            {
                _warningPillars[i] = new Vector2(baseX + dir * WarningPillarHorizontalOffsets[i], pillarY);
            }
        }

        private void OnInterruptedDown()
        {
            _completedNormally = false;
            ReleaseAllActiveVfx();
            _ctx.PutSkillOnCooldown(DeathSkillId.BigScytheAtkDown);
            BossDeathData.BossSkillConfig skill = _ctx.Data != null ? _ctx.Data.BigScytheAtkDown : null;
            _ctx.LockAi(skill != null ? skill.InterruptAiLockSeconds : 0.4f);
        }

        private void OnInterruptedUp()
        {
            _completedNormally = false;
            ReleaseAllActiveVfx();
            _ctx.PutSkillOnCooldown(DeathSkillId.BigScytheAtkUp);
            BossDeathData.BossSkillConfig skill = _ctx.Data != null ? _ctx.Data.BigScytheAtkUp : null;
            _ctx.LockAi(skill != null ? skill.InterruptAiLockSeconds : 0.4f);
        }
    }
}
