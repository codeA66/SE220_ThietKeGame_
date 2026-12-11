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
            ChargeUp = 4
        }

        private const float DesiredHorizontalOffsetUnits = 2.25f;
        private const float ApproachMoveSpeed = 4.6f;
        private const float ApproachSafetyTimeoutSeconds = 1.6f;
        private const float DefaultDownChargeSeconds = 2.0f;
        private const float DefaultUpChargeSeconds = 0.8f;
        private const float ReFaceChargeRatio = 0.275f;
        private const float ChainUpPauseSeconds = 0.25f;
        private const float DefaultSweepWidthUnits = 12.0f;
        private const float DefaultSweepHeightUnits = 37.5f;
        private const float WarningPillarOffsetYFromFloor = 3.125f;
        private const float WarningPillarBeamOffsetYFromFloor = 6.25f;
        private const float WarningPillarRepulseIntervalSeconds = 0.55f;

        private static readonly float[] WarningPillarHorizontalOffsets = { 2.5f, 6.25f, 10.0f };

        private readonly DeathContext _ctx;
        private readonly Vector2[] _warningPillars = new Vector2[3];
        private readonly PooledVfx[] _activeWarningPillarVfx = new PooledVfx[3];
        private readonly PooledVfx[] _activeWarningBeamVfx = new PooledVfx[3];

        private SubPhase _subPhase;
        private float _phaseTimer;
        private float _chargeDuration;
        private float _pillarRepulseTimer;
        private bool _reFacedDuringDownCharge;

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
            _reFacedDuringDownCharge = false;
            ExecutedDownSweep = false;
            ExecutedUpSweep = false;
            LastDeleteClipName = string.Empty;
            WarningPillarResyncCount = 0;
            SuppressActiveWarningPillarVfx();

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
            SuppressActiveWarningPillarVfx();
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

            _subPhase = SubPhase.ChargeDown;
            _phaseTimer = 0f;
            _pillarRepulseTimer = 0f;
            _reFacedDuringDownCharge = false;
            _chargeDuration = (downSkill != null && downSkill.ChargeSeconds > 0f ? downSkill.ChargeSeconds : DefaultDownChargeSeconds) / speedMul;

            _ctx.Motor.ResetForSkillCharge(zeroVelocity: true);
            _ctx.Motor.FaceTarget(_ctx.HeroCenterPosition.x);
            _ctx.IsChargingSkill = true;
            _ctx.HasSuperArmor = false;
            _ctx.ActiveSkillInterruptCallback = OnInterruptedDown;

            _ctx.Animator.PlayState("fauchageDown_load", downSkill != null ? downSkill.ChargeAnimSpeed : 1f);
            _ctx.BurstCloakWisps(14);
            if (_ctx.Vfx != null && _ctx.Data != null && _ctx.Data.Vfx.ScytheSummoningVfx != null)
            {
                _ctx.Vfx.Play(_ctx.Data.Vfx.ScytheSummoningVfx, _ctx.CenterPosition, flipX: _ctx.Motor.FacingDirection < 0, scale: 1.15f);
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

            TickWarningPillarRepulse(dt);

            if (_phaseTimer >= _chargeDuration)
            {
                ExecuteDownSweep();
            }
        }

        private void ExecuteDownSweep()
        {
            SuppressActiveWarningPillarVfx();
            BossDeathData.BossSkillConfig downSkill = _ctx.Data != null ? _ctx.Data.BigScytheAtkDown : null;
            _ctx.IsChargingSkill = false;
            _ctx.ActiveSkillInterruptCallback = null;
            _ctx.PutSkillOnCooldown(DeathSkillId.BigScytheAtkDown);

            int dir = _ctx.Motor.FacingDirection;
            _ctx.Animator.PlayState("fauchageDown_end", downSkill != null ? downSkill.ExecAnimSpeed : 1f);
            if (downSkill != null)
            {
                _ctx.PlaySfx(downSkill.SfxRelease);
            }

            if (_ctx.Vfx != null && _ctx.Data != null)
            {
                if (_ctx.Data.Vfx.BigScytheDownVfx != null)
                {
                    _ctx.Vfx.Play(_ctx.Data.Vfx.BigScytheDownVfx, _ctx.CenterPosition, flipX: dir < 0, scale: 1.20f);
                }

                if (_ctx.Data.Vfx.BigScythePreshotStrikeVfx != null)
                {
                    for (int i = 0; i < _warningPillars.Length; i++)
                    {
                        _ctx.Vfx.Play(_ctx.Data.Vfx.BigScythePreshotStrikeVfx, _warningPillars[i], flipX: dir < 0, scale: 1.25f);
                    }
                }
            }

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

            FinishSweep("fauchageDown_deleteSythe", downSkill);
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

            _subPhase = SubPhase.ChargeUp;
            _phaseTimer = 0f;
            _pillarRepulseTimer = 0f;
            _chargeDuration = (upSkill != null && upSkill.ChargeSeconds > 0f ? upSkill.ChargeSeconds : DefaultUpChargeSeconds) / speedMul;

            _ctx.Motor.ResetForSkillCharge(zeroVelocity: true);
            _ctx.Motor.FaceTarget(_ctx.HeroCenterPosition.x);
            _ctx.IsChargingSkill = true;
            _ctx.HasSuperArmor = false;
            _ctx.ActiveSkillInterruptCallback = OnInterruptedUp;

            _ctx.Animator.PlayState("fauchageUp_load", upSkill != null ? upSkill.ChargeAnimSpeed : 1f);
            if (upSkill != null)
            {
                _ctx.PlaySfx(upSkill.SfxCharge);
            }

            SpawnWarningPillars();
        }

        private void TickChargeUp(float dt)
        {
            _phaseTimer += dt;
            TickWarningPillarRepulse(dt);
            if (_phaseTimer >= _chargeDuration)
            {
                ExecuteUpSweep();
            }
        }

        private void ExecuteUpSweep()
        {
            SuppressActiveWarningPillarVfx();
            BossDeathData.BossSkillConfig upSkill = _ctx.Data != null ? _ctx.Data.BigScytheAtkUp : null;
            _ctx.IsChargingSkill = false;
            _ctx.ActiveSkillInterruptCallback = null;
            _ctx.PutSkillOnCooldown(DeathSkillId.BigScytheAtkUp);

            int dir = _ctx.Motor.FacingDirection;
            _ctx.Animator.PlayState("fauchageUp_end", upSkill != null ? upSkill.ExecAnimSpeed : 1f);
            if (upSkill != null)
            {
                _ctx.PlaySfx(upSkill.SfxRelease);
            }

            if (_ctx.Vfx != null && _ctx.Data != null)
            {
                if (_ctx.Data.Vfx.BigScytheUpVfx != null)
                {
                    _ctx.Vfx.Play(_ctx.Data.Vfx.BigScytheUpVfx, _ctx.CenterPosition, flipX: dir < 0, scale: 1.20f);
                }

                if (_ctx.Data.Vfx.BigScythePreshotStrikeVfx != null)
                {
                    for (int i = 0; i < _warningPillars.Length; i++)
                    {
                        _ctx.Vfx.Play(_ctx.Data.Vfx.BigScythePreshotStrikeVfx, _warningPillars[i], flipX: dir < 0, scale: 1.25f);
                    }
                }
            }

            _ctx.BurstCloakWisps(18);
            _ctx.CameraFollow?.Shake(0.32f, 0.24f);
            _ctx.CameraFollow?.Punch(new Vector2(dir, 0.35f).normalized, 0.24f, 0.14f);

            EvaluateSweepHitbox(upSkill, dir);
            ExecutedUpSweep = true;

            FinishSweep("fauchageUp_deleteSythe", upSkill);
        }

        private void FinishSweep(string deleteClipName, BossDeathData.BossSkillConfig skill)
        {
            LastDeleteClipName = deleteClipName;
            _ctx.Animator.PlayState(deleteClipName);
            if (_ctx.Vfx != null && _ctx.Data != null && _ctx.Data.Vfx.ScytheDeleteVfx != null)
            {
                _ctx.Vfx.Play(_ctx.Data.Vfx.ScytheDeleteVfx, _ctx.CenterPosition, flipX: _ctx.Motor.FacingDirection < 0);
            }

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
            SuppressActiveWarningPillarVfx();
            UpdateWarningPillarPositions();
            _pillarRepulseTimer = 0f;
            if (_ctx.Vfx != null && _ctx.Data != null)
            {
                VfxDefinition def = _ctx.Data.Vfx.BigScythePreshotLoopVfx;
                VfxDefinition beamDef = _ctx.Data.Vfx.BigScythePreshotBeamVfx;
                bool flipX = _ctx.Motor.FacingDirection < 0;
                for (int i = 0; i < _warningPillars.Length; i++)
                {
                    if (def != null)
                    {
                        _ctx.Vfx.Play(def, _warningPillars[i], flipX: flipX, scale: 1.20f);
                        _activeWarningPillarVfx[i] = CaptureSpawnedWarningVfx(def, _warningPillars[i], _activeWarningPillarVfx, i);
                    }

                    if (beamDef != null)
                    {
                        Vector2 beamPos = new Vector2(_warningPillars[i].x, _ctx.FloorY + WarningPillarBeamOffsetYFromFloor);
                        _ctx.Vfx.Play(beamDef, beamPos, flipX: flipX, scale: 1.0f);
                        _activeWarningBeamVfx[i] = CaptureSpawnedWarningVfx(beamDef, beamPos, _activeWarningBeamVfx, i);
                    }
                }
            }
        }

        private void TickWarningPillarRepulse(float dt)
        {
            if (_ctx.Vfx == null || _ctx.Data == null ||
                (_ctx.Data.Vfx.BigScythePreshotLoopVfx == null && _ctx.Data.Vfx.BigScythePreshotBeamVfx == null))
            {
                return;
            }

            _pillarRepulseTimer += dt;
            if (_pillarRepulseTimer < WarningPillarRepulseIntervalSeconds)
            {
                return;
            }

            _pillarRepulseTimer -= WarningPillarRepulseIntervalSeconds;
            SuppressActiveWarningPillarVfx();

            VfxDefinition def = _ctx.Data.Vfx.BigScythePreshotLoopVfx;
            VfxDefinition beamDef = _ctx.Data.Vfx.BigScythePreshotBeamVfx;
            bool flipX = _ctx.Motor.FacingDirection < 0;
            for (int i = 0; i < _warningPillars.Length; i++)
            {
                if (def != null)
                {
                    _ctx.Vfx.Play(def, _warningPillars[i], flipX: flipX, scale: 1.20f);
                    _activeWarningPillarVfx[i] = CaptureSpawnedWarningVfx(def, _warningPillars[i], _activeWarningPillarVfx, i);
                }

                if (beamDef != null)
                {
                    Vector2 beamPos = new Vector2(_warningPillars[i].x, _ctx.FloorY + WarningPillarBeamOffsetYFromFloor);
                    _ctx.Vfx.Play(beamDef, beamPos, flipX: flipX, scale: 1.0f);
                    _activeWarningBeamVfx[i] = CaptureSpawnedWarningVfx(beamDef, beamPos, _activeWarningBeamVfx, i);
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
            SuppressWarningVfxSlots(_activeWarningBeamVfx);
            if (_ctx.Vfx == null || _ctx.Data == null)
            {
                SuppressWarningVfxSlots(_activeWarningPillarVfx);
                return;
            }

            VfxDefinition def = _ctx.Data.Vfx.BigScythePreshotLoopVfx;
            VfxDefinition beamDef = _ctx.Data.Vfx.BigScythePreshotBeamVfx;
            bool flipX = _ctx.Motor.FacingDirection < 0;

            for (int i = 0; i < _warningPillars.Length; i++)
            {
                if (def != null)
                {
                    PooledVfx handle = _activeWarningPillarVfx[i];
                    if (handle != null &&
                        handle.gameObject.activeSelf &&
                        handle.transform.localScale.sqrMagnitude > 1e-6f &&
                        handle.Definition == def)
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
                        if (handle != null && handle.gameObject.activeSelf)
                        {
                            handle.transform.localScale = Vector3.zero;
                        }

                        _activeWarningPillarVfx[i] = null;
                        _ctx.Vfx.Play(def, _warningPillars[i], flipX: flipX, scale: 1.20f);
                        _activeWarningPillarVfx[i] = CaptureSpawnedWarningVfx(def, _warningPillars[i], _activeWarningPillarVfx, i);
                    }
                }

                if (beamDef != null)
                {
                    Vector2 beamPos = new Vector2(_warningPillars[i].x, _ctx.FloorY + WarningPillarBeamOffsetYFromFloor);
                    _ctx.Vfx.Play(beamDef, beamPos, flipX: flipX, scale: 1.0f);
                    _activeWarningBeamVfx[i] = CaptureSpawnedWarningVfx(beamDef, beamPos, _activeWarningBeamVfx, i);
                }
            }
        }

        private PooledVfx CaptureSpawnedWarningVfx(VfxDefinition def, Vector2 expectedPos, PooledVfx[] trackedSlots, int slotIndex)
        {
            if (_ctx.Vfx == null || def == null)
            {
                return null;
            }

            Transform spawnerRoot = _ctx.Vfx.transform;
            PooledVfx best = null;
            float bestDistSq = 0.04f;
            int childCount = spawnerRoot.childCount;

            for (int c = 0; c < childCount; c++)
            {
                Transform child = spawnerRoot.GetChild(c);
                if (!child.gameObject.activeSelf ||
                    child.localScale.sqrMagnitude <= 1e-6f ||
                    !child.TryGetComponent(out PooledVfx pooled) ||
                    pooled.Definition != def)
                {
                    continue;
                }

                bool alreadyTracked = false;
                for (int k = 0; k < slotIndex; k++)
                {
                    if (ReferenceEquals(trackedSlots[k], pooled))
                    {
                        alreadyTracked = true;
                        break;
                    }
                }

                if (alreadyTracked)
                {
                    continue;
                }

                float dSq = ((Vector2)child.position - expectedPos).sqrMagnitude;
                if (dSq <= bestDistSq)
                {
                    bestDistSq = dSq;
                    best = pooled;
                }
            }

            return best;
        }

        private void SuppressActiveWarningPillarVfx()
        {
            SuppressWarningVfxSlots(_activeWarningPillarVfx);
            SuppressWarningVfxSlots(_activeWarningBeamVfx);
        }

        private static void SuppressWarningVfxSlots(PooledVfx[] slots)
        {
            for (int i = 0; i < slots.Length; i++)
            {
                PooledVfx handle = slots[i];
                if (handle != null && handle.gameObject.activeSelf)
                {
                    // Hide visually via zero scale so PooledVfx.Update still completes and returns cleanly to VfxSpawner's pool.
                    handle.transform.localScale = Vector3.zero;
                }

                slots[i] = null;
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
            SuppressActiveWarningPillarVfx();
            _ctx.PutSkillOnCooldown(DeathSkillId.BigScytheAtkDown);
            BossDeathData.BossSkillConfig skill = _ctx.Data != null ? _ctx.Data.BigScytheAtkDown : null;
            _ctx.LockAi(skill != null ? skill.InterruptAiLockSeconds : 0.4f);
        }

        private void OnInterruptedUp()
        {
            SuppressActiveWarningPillarVfx();
            _ctx.PutSkillOnCooldown(DeathSkillId.BigScytheAtkUp);
            BossDeathData.BossSkillConfig skill = _ctx.Data != null ? _ctx.Data.BigScytheAtkUp : null;
            _ctx.LockAi(skill != null ? skill.InterruptAiLockSeconds : 0.4f);
        }
    }
}
