using DeadCells.Combat;
using DeadCells.Core.Audio;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// P2_05 Voltaic Lance Skewer: tracks Hero until 0.48s then locks rail 0.22s,
    /// dashes at 28.0 u/s (max 0.55s) with Super-Armor ONLY during active dash,
    /// and in Stage 2B emits a 2.6u static ring on skid-halt.
    /// </summary>
    public sealed class P2VoltaicLanceState : IDeathPhase2State
    {
        private enum Phase { Telegraph, Dash, SkidRing2B, Recover }

        private const float LockRailAtFraction = 0.48f / 0.70f;
        private const float Stage2BRingDelay = 0.40f;
        private const float DenseAfterimageIntervalSeconds = 0.045f;
        private const float DashWakeSparkIntervalSeconds = 0.075f;
        private static readonly Color AfterimageTintA = new Color(0.98f, 0.68f, 0.16f, 0.80f);
        private static readonly Color AfterimageTintB = new Color(1.00f, 0.34f, 0.28f, 0.76f);

        private readonly DeathPhase2Context _ctx;

        private Phase _phase;
        private float _timer;
        private float _telegraphElapsed;
        private float _telegraphTotal;
        private bool _railLocked;
        private Vector2 _lockedDir = Vector2.right;
        private Vector2 _dashStartPos;
        private bool _dashHitDealt;
        private float _afterimageCooldown;
        private float _wakeSparkCooldown;
        private int _afterimageIndex;
        private bool _grantsSuperArmorNow;
        private EclipseSafeRingOverlay _activeSkidRing;

        public DeathPhase2Action ActionId => DeathPhase2Action.VoltaicLance;
        public bool GrantsSuperArmor => _grantsSuperArmorNow || _ctx.ActiveDecision.GrantsFollowUpSuperArmor;

        public P2VoltaicLanceState(DeathPhase2Context ctx)
        {
            _ctx = ctx;
        }

        public void Enter()
        {
            BossDeathPhase2Data.Phase2SkillConfig cfg = _ctx.Data?.VoltaicLance;
            _telegraphTotal = cfg != null ? Mathf.Max(0.15f, cfg.TelegraphSeconds) : 0.70f;
            _phase = Phase.Telegraph;
            _timer = _telegraphTotal;
            _telegraphElapsed = 0f;
            _railLocked = false;
            _dashHitDealt = false;
            _afterimageCooldown = 0f;
            _wakeSparkCooldown = 0f;
            _afterimageIndex = 0;
            _grantsSuperArmorNow = false;
            _activeSkidRing = null;

            _ctx.IsChargingSkill = true;
            _ctx.HasSuperArmor = GrantsSuperArmor;
            _ctx.Motor?.ResetForSkillCharge(zeroVelocity: true);
            _ctx.Animator?.PlayState("p2_lance_load", _ctx.SpeedMultiplier);
            UpdateAimRail();
            UpdateTelegraphSightline();
            _ctx.PulseCombatLights(2.4f, 2.2f, 0.45f);
            _ctx.BurstCloakEmbers(20);

            if (_ctx.Data != null)
            {
                _ctx.PlayCombatSfx(
                    _ctx.ResolveSkillWarn(cfg, _ctx.Data.Audio.LightningWarnSfx),
                    _ctx.CenterPosition,
                    AudioPriority.Critical,
                    "sfx_boss2_lance_charge",
                    "[Thương Lôi khóa mục tiêu!]");
            }
        }

        public void Exit()
        {
            _grantsSuperArmorNow = false;
            _ctx.IsChargingSkill = false;
            _ctx.HasSuperArmor = false;
            _ctx.Pools?.LanceVfx?.Hide();
            _activeSkidRing = null;
        }

        public void Tick()
        {
            float dt = _ctx.Controller.CurrentTickDt;
            _timer -= dt;

            if (_phase == Phase.Telegraph)
            {
                _telegraphElapsed += dt;
                float lockWindow = _ctx.Data != null ? _ctx.Data.VoltaicLanceFinalLockSeconds : 0.15f;
                float lockThreshold = Mathf.Max(0.05f, _telegraphTotal - lockWindow);
                if (!_railLocked && _telegraphElapsed < lockThreshold)
                {
                    UpdateAimRail();
                }
                else if (!_railLocked)
                {
                    _railLocked = true;
                    _ctx.PulseCombatLights(2.6f, 2.4f, 0.24f);
                    _ctx.BurstCloakEmbers(12);
                    if (_ctx.Data != null && _ctx.Data.Vfx != null && _ctx.Data.Vfx.LightningSparksVfx != null)
                    {
                        _ctx.Vfx?.PlayHandle(
                            _ctx.Data.Vfx.LightningSparksVfx,
                            _ctx.CenterPosition + _lockedDir * 0.72f,
                            flipX: _lockedDir.x < 0f,
                            scale: 1.30f);
                    }
                }

                if (_timer <= 0f)
                {
                    BeginDash();
                }
                else
                {
                    UpdateTelegraphSightline();
                }

                return;
            }

            if (_phase == Phase.Dash)
            {
                StepDash(dt);
                return;
            }

            if (_phase == Phase.SkidRing2B)
            {
                if (_timer <= 0f)
                {
                    DetonateSkidRing2B();
                }

                return;
            }

            if (_timer <= 0f)
            {
                _ctx.Controller.CompleteCurrentSkill(DeathPhase2SkillId.P2_05_VoltaicLance, awardStormChargeAndShard: true);
            }
        }

        public void FixedTick() { }

        public void OnInterrupted()
        {
            _grantsSuperArmorNow = false;
            _ctx.IsChargingSkill = false;
            _ctx.HasSuperArmor = false;
            _ctx.Pools?.LanceVfx?.Hide();
            if (_activeSkidRing != null && _activeSkidRing.IsActiveInPool)
            {
                _activeSkidRing.ReturnToPool();
            }

            _activeSkidRing = null;
        }

        private void UpdateAimRail()
        {
            Vector2 delta = _ctx.HeroCenterPosition - _ctx.CenterPosition;
            _lockedDir = delta.sqrMagnitude > 0.01f ? delta.normalized : Vector2.right;
            _ctx.Motor?.SetFacing(_lockedDir.x >= 0f ? 1 : -1);
        }

        private void BeginDash()
        {
            BossDeathPhase2Data.Phase2SkillConfig cfg = _ctx.Data?.VoltaicLance;
            float speed = cfg != null && cfg.SpeedUnitsPerSec > 0f ? cfg.SpeedUnitsPerSec : 28.0f;
            float activeDur = cfg != null ? Mathf.Max(0.15f, cfg.ActiveSeconds) : 0.55f;

            _phase = Phase.Dash;
            _timer = activeDur;
            _dashStartPos = _ctx.CenterPosition;
            _ctx.IsChargingSkill = false;
            _grantsSuperArmorNow = cfg == null || cfg.GrantsSuperArmorDuringActive;
            _ctx.HasSuperArmor = GrantsSuperArmor;
            _ctx.Animator?.PlayState("p2_lance_strike", _ctx.SpeedMultiplier);

            Vector2 projected = _ctx.CenterPosition + _lockedDir * (speed * activeDur);
            projected.x = Mathf.Clamp(projected.x, _ctx.ArenaLeftX + 1.2f, _ctx.ArenaRightX - 1.2f);
            projected.y = Mathf.Clamp(projected.y, _ctx.FloorY + 1.6f, _ctx.FloorY + 7.5f);

            float cellsPer30HzTick = speed / 22.5f;
            _ctx.Motor?.MoveLinearTo(projected, cellsPer30HzTick, 1f);
            _ctx.Pools?.BurstVfx?.PlayMuzzleBurst(_dashStartPos, _lockedDir);
            _ctx.Pools?.LanceVfx?.UpdateDashWake(_dashStartPos, _ctx.CenterPosition);
            _ctx.PulseCombatLights(2.5f, 2.3f, 0.35f);
            _ctx.BurstCloakEmbers(16);
            _ctx.CameraFollow?.Punch(_lockedDir, 0.22f, 0.15f);

            if (_ctx.Data != null)
            {
                _ctx.PlayCombatSfx(
                    _ctx.ResolveSkillRelease(cfg, _ctx.Data.Audio.BlinkSlashSfx),
                    _ctx.CenterPosition,
                    AudioPriority.High,
                    pitchBase: 0.80f);
            }
        }

        private void StepDash(float dt)
        {
            _afterimageCooldown -= dt;
            if (_afterimageCooldown <= 0f)
            {
                _afterimageCooldown = DenseAfterimageIntervalSeconds;
                EclipseAfterimageEntity ghost = _ctx.Pools?.RentAfterimage();
                if (ghost != null)
                {
                    SpriteRenderer body = _ctx.Animator?.SpriteRenderer;
                    Vector3 anchorPos = body != null ? body.transform.position : (Vector3)_ctx.CenterPosition;
                    Sprite spr = body != null ? body.sprite : null;
                    bool flipX = _ctx.Motor != null && _ctx.Motor.FacingDirection < 0;
                    Color tint = (_afterimageIndex++ & 1) == 0 ? AfterimageTintA : AfterimageTintB;
                    ghost.Activate(anchorPos, spr, flipX, tint, 0.24f);
                }
            }

            _wakeSparkCooldown -= dt;
            if (_wakeSparkCooldown <= 0f)
            {
                _wakeSparkCooldown = DashWakeSparkIntervalSeconds;
                _ctx.BurstCloakEmbers(5);
                if (_ctx.Data != null && _ctx.Data.Vfx != null && _ctx.Data.Vfx.LightningSparksVfx != null)
                {
                    _ctx.Vfx?.PlayHandle(
                        _ctx.Data.Vfx.LightningSparksVfx,
                        _ctx.CenterPosition,
                        flipX: _lockedDir.x < 0f,
                        scale: 1.15f);
                }
            }

            if (!_dashHitDealt)
            {
                BossDeathPhase2Data.Phase2SkillConfig cfg = _ctx.Data?.VoltaicLance;
                int dmg = _ctx.Data != null ? _ctx.Data.GetScaledDamage(cfg, useSecondaryDamage: false) : 32;
                Vector2 boxSize = cfg != null ? new Vector2(cfg.HitboxWidthUnits, cfg.HitboxHeightUnits) : new Vector2(3.2f, 1.35f);
                float angleDeg = Mathf.Atan2(_lockedDir.y, _lockedDir.x) * Mathf.Rad2Deg;

                if (_ctx.TryDealBoxDamage(_ctx.CenterPosition, boxSize, angleDeg, dmg, isProjectile: false))
                {
                    _dashHitDealt = true;
                    _ctx.TriggerCombatHitStop(0.065f);
                }
            }

            if (_timer <= 0f || (_ctx.Motor != null && _ctx.Motor.HasArrived))
            {
                EndDashSkidHalt();
            }
            else
            {
                _ctx.Pools?.LanceVfx?.UpdateDashWake(_dashStartPos, _ctx.CenterPosition);
            }
        }

        private void EndDashSkidHalt()
        {
            _grantsSuperArmorNow = false;
            _ctx.HasSuperArmor = false;
            _ctx.Motor?.StopImmediate();
            _ctx.Pools?.LanceVfx?.Hide();
            _ctx.Pools?.BurstVfx?.PlayWallImpactBurst(_ctx.CenterPosition, -_lockedDir);
            _ctx.PulseCombatLights(2.5f, 2.3f, 0.34f);
            _ctx.BurstCloakEmbers(24);
            _ctx.TriggerCombatFlash(new Color(1f, 0.45f, 0.30f), 0.24f, 0.14f);
            _ctx.TriggerCombatHitStop(0.05f);
            if (_ctx.Data != null)
            {
                if (_ctx.Data.Vfx != null)
                {
                    if (_ctx.Data.Vfx.TrueShatterVfx != null)
                    {
                        _ctx.Vfx?.PlayHandle(
                            _ctx.Data.Vfx.TrueShatterVfx,
                            _ctx.CenterPosition,
                            flipX: _lockedDir.x < 0f,
                            scale: 1.65f);
                    }

                    if (_ctx.Data.Vfx.OverdriveWaveVfx != null)
                    {
                        _ctx.Vfx?.PlayHandle(_ctx.Data.Vfx.OverdriveWaveVfx, _ctx.CenterPosition, scale: 1.65f);
                    }
                }

                BossDeathPhase2Data.Phase2SkillConfig lanceCfg = _ctx.Data.VoltaicLance;
                _ctx.PlayCombatSfx(
                    _ctx.ResolveSkillHit(lanceCfg, _ctx.Data.Audio.PlungeSlamSfx),
                    _ctx.CenterPosition,
                    AudioPriority.High,
                    volume: 0.68f);
            }

            _ctx.CameraFollow?.Punch(_lockedDir, 0.34f, 0.22f);
            _ctx.CameraFollow?.Shake(0.34f, 0.25f);

            if (_ctx.CurrentStage == DeathPhase2Stage.Stage2B && _ctx.Pools != null)
            {
                BossDeathPhase2Data.Phase2SkillConfig cfg = _ctx.Data?.VoltaicLance;
                float radius = cfg != null && cfg.HitboxRadiusUnits > 0f ? cfg.HitboxRadiusUnits : 2.6f;
                _activeSkidRing = _ctx.Pools.RentSafeRing();
                _activeSkidRing?.Activate(
                    center: _ctx.CenterPosition,
                    radiusUnits: radius,
                    durationSeconds: Stage2BRingDelay + 0.08f,
                    ringColor: new Color(0.95f, 0.28f, 0.28f, 0.85f),
                    showDangerFill: true);
                _activeSkidRing?.SetGroundY(_ctx.FloorY);

                if (_ctx.Data != null)
                {
                    _ctx.PlayCombatSfx(
                        _ctx.Data.Audio.LightningWarnSfx,
                        _ctx.CenterPosition,
                        AudioPriority.High,
                        volume: 0.72f,
                        pitchBase: 1.15f);
                }

                _phase = Phase.SkidRing2B;
                _timer = Stage2BRingDelay;
                return;
            }

            EnterRecovery();
        }

        private void DetonateSkidRing2B()
        {
            BossDeathPhase2Data.Phase2SkillConfig cfg = _ctx.Data?.VoltaicLance;
            float radius = cfg != null && cfg.HitboxRadiusUnits > 0f ? cfg.HitboxRadiusUnits : 2.6f;
            int ringDmg = _ctx.Data != null ? _ctx.Data.GetScaledDamage(cfg, useSecondaryDamage: true) : 18;

            _ctx.TryDealCircleDamage(_ctx.CenterPosition, radius, ringDmg, isProjectile: false);
            _activeSkidRing?.TriggerCollapseBurst(0.28f);
            _ctx.PulseCombatLights(2.5f, 2.4f, 0.30f);
            _ctx.BurstCloakEmbers(20);
            _ctx.TriggerCombatFlash(new Color(1f, 0.56f, 0.30f), 0.22f, 0.12f);
            if (_ctx.Data != null)
            {
                if (_ctx.Data.Vfx != null && _ctx.Data.Vfx.OverdriveWaveVfx != null)
                {
                    _ctx.Vfx?.PlayHandle(_ctx.Data.Vfx.OverdriveWaveVfx, _ctx.CenterPosition, scale: 1.55f);
                }

                _ctx.PlayCombatSfx(_ctx.Data.Audio.LightningStrikeSfxA, _ctx.CenterPosition, AudioPriority.High);
            }

            _ctx.CameraFollow?.Shake(0.28f, 0.22f);

            _activeSkidRing = null;
            EnterRecovery();
        }

        private void UpdateTelegraphSightline()
        {
            if (_ctx.Pools == null)
            {
                return;
            }

            BossDeathPhase2Data.Phase2SkillConfig cfg = _ctx.Data?.VoltaicLance;
            float speed = cfg != null && cfg.SpeedUnitsPerSec > 0f ? cfg.SpeedUnitsPerSec : 28.0f;
            float activeDur = cfg != null ? Mathf.Max(0.15f, cfg.ActiveSeconds) : 0.55f;
            float maxLen = Mathf.Min(13.5f, speed * activeDur);
            float progress = Mathf.Clamp01(_telegraphElapsed / Mathf.Max(0.15f, _telegraphTotal));
            _ctx.Pools.LanceVfx?.UpdateTelegraph(_ctx.CenterPosition, _lockedDir, maxLen, _railLocked, progress);
        }

        private void EnterRecovery()
        {
            BossDeathPhase2Data.Phase2SkillConfig cfg = _ctx.Data?.VoltaicLance;
            _phase = Phase.Recover;
            _timer = cfg != null ? cfg.GetPunishLockSeconds(_ctx.CurrentStage) : 0.55f;
        }
    }
}
