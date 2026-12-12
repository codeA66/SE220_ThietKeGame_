using System;
using DeadCells.Core.Audio;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// P2_04 Eclipse Cross-Rend: anchors at FloorY + 3.9u, fires twin plasma blades
    /// (diagonal +/-18 deg + level at Hero Y), ignites nearby Storm Shards, and in Stage 2B
    /// fires a 3rd Return-Snap voltage ribbon at y = 2.4u (0.65u tall, crouchable under 0.9u).
    /// </summary>
    public sealed class P2CrossRendState : IDeathPhase2State
    {
        private enum Phase { Telegraph, ActiveWaitRibbon, Recover }

        private const float AnchorOffsetY = 3.9f;
        private const float ReturnRibbonOffsetY = 2.4f;
        private const float ReturnRibbonHeight = 0.65f;
        private const float ReturnRibbonDelayAfterWallHit = 0.45f;

        private readonly DeathPhase2Context _ctx;
        private readonly Action<EclipseBladeProjectile, Vector2> _cachedWallHitHandler;

        private Phase _phase;
        private float _timer;
        private bool _ribbonPending;
        private float _ribbonTimer;
        private float _ribbonOriginX;
        private int _ribbonDir;

        public DeathPhase2Action ActionId => DeathPhase2Action.CrossRend;
        public bool GrantsSuperArmor => _ctx.ActiveDecision.GrantsFollowUpSuperArmor;

        public P2CrossRendState(DeathPhase2Context ctx)
        {
            _ctx = ctx;
            _cachedWallHitHandler = OnBladeHitWall;
        }

        public void Enter()
        {
            BossDeathPhase2Data.Phase2SkillConfig cfg = _ctx.Data?.CrossRend;
            _phase = Phase.Telegraph;
            _timer = cfg != null ? Mathf.Max(0.1f, cfg.TelegraphSeconds) : 0.68f;
            _ribbonPending = false;
            _ribbonTimer = 0f;

            _ctx.IsChargingSkill = true;
            _ctx.HasSuperArmor = GrantsSuperArmor;
            _ctx.Motor?.ResetForSkillCharge();
            _ctx.Motor?.MoveConstantTo(
                new Vector2(_ctx.CenterPosition.x, _ctx.FloorY + AnchorOffsetY),
                5.5f,
                _ctx.SpeedMultiplier);
            _ctx.Animator?.PlayState("p2_cross_rend", _ctx.SpeedMultiplier);

            if (_ctx.Data != null)
            {
                _ctx.PlayCombatSfx(
                    _ctx.Data.Audio.CrossRendCastSfx,
                    _ctx.CenterPosition,
                    AudioPriority.High,
                    "sfx_boss2_crossrend_cast",
                    "[Thập Tự Nhật Thực tụ khí!]");
            }
        }

        public void Exit()
        {
            _ctx.IsChargingSkill = false;
            _ctx.HasSuperArmor = false;
            _ribbonPending = false;
        }

        public void Tick()
        {
            float dt = _ctx.Controller.CurrentTickDt;
            _timer -= dt;

            if (_phase == Phase.Telegraph)
            {
                _ctx.Motor?.FaceTarget(_ctx.HeroCenterPosition.x);
                if (_timer <= 0f)
                {
                    FireTwinBlades();
                }

                return;
            }

            if (_phase == Phase.ActiveWaitRibbon)
            {
                if (_ribbonPending)
                {
                    _ribbonTimer -= dt;
                    if (_ribbonTimer <= 0f)
                    {
                        _ribbonPending = false;
                        FireStage2BReturnRibbon();
                    }
                }

                if (_timer <= 0f && !_ribbonPending)
                {
                    BossDeathPhase2Data.Phase2SkillConfig cfg = _ctx.Data?.CrossRend;
                    _phase = Phase.Recover;
                    _timer = cfg != null ? cfg.GetPunishLockSeconds(_ctx.CurrentStage) : 0.50f;
                }

                return;
            }

            if (_timer <= 0f)
            {
                _ctx.Controller.CompleteCurrentSkill(DeathPhase2SkillId.P2_04_CrossRend, awardStormChargeAndShard: true);
            }
        }

        public void FixedTick() { }

        public void OnInterrupted()
        {
            _ctx.IsChargingSkill = false;
            _ctx.HasSuperArmor = false;
            _ribbonPending = false;
        }

        private void FireTwinBlades()
        {
            _ctx.IsChargingSkill = false;
            BossDeathPhase2Data.Phase2SkillConfig cfg = _ctx.Data?.CrossRend;
            float speed = cfg != null && cfg.SpeedUnitsPerSec > 0f ? cfg.SpeedUnitsPerSec : 15.5f;
            int primaryDmg = _ctx.Data != null ? _ctx.Data.GetScaledDamage(cfg, useSecondaryDamage: false) : 22;
            Vector2 hitboxSize = cfg != null ? new Vector2(cfg.HitboxWidthUnits, cfg.HitboxHeightUnits) : new Vector2(1.8f, 0.9f);

            Vector2 origin = _ctx.CenterPosition;
            int dir = _ctx.HeroCenterPosition.x >= origin.x ? 1 : -1;
            _ctx.Motor?.SetFacing(dir);

            if (_ctx.Pools != null)
            {
                // Blade 1: +/-18 deg angled diagonal toward Hero side
                float angleSign = _ctx.HeroCenterPosition.y >= origin.y ? 1f : -1f;
                float rad = 18f * Mathf.Deg2Rad * angleSign;
                Vector2 diagVel = new Vector2(dir * Mathf.Cos(rad), Mathf.Sin(rad)) * speed;
                EclipseBladeProjectile diagBlade = _ctx.Pools.RentEclipseBlade();
                diagBlade?.Activate(
                    origin: origin,
                    velocity: diagVel,
                    hitboxSize: hitboxSize,
                    lifetimeSeconds: 1.8f,
                    damage: primaryDmg,
                    targetMask: _ctx.PlayerTargetMask,
                    clampToArenaXBounds: true,
                    arenaLeftX: _ctx.ArenaLeftX,
                    arenaRightX: _ctx.ArenaRightX);

                // Blade 2: level blade at Hero altitude (triggers Stage 2B wall-return ribbon)
                float levelY = Mathf.Clamp(_ctx.HeroCenterPosition.y, _ctx.FloorY + 0.8f, _ctx.FloorY + 5.5f);
                EclipseBladeProjectile levelBlade = _ctx.Pools.RentEclipseBlade();
                levelBlade?.Activate(
                    origin: new Vector2(origin.x, levelY),
                    velocity: new Vector2(dir * speed, 0f),
                    hitboxSize: hitboxSize,
                    lifetimeSeconds: 2.0f,
                    damage: primaryDmg,
                    targetMask: _ctx.PlayerTargetMask,
                    clampToArenaXBounds: true,
                    arenaLeftX: _ctx.ArenaLeftX,
                    arenaRightX: _ctx.ArenaRightX,
                    onWallHit: _ctx.CurrentStage == DeathPhase2Stage.Stage2B ? _cachedWallHitHandler : null);
            }

            if (_ctx.Data != null)
            {
                _ctx.IgniteNearbyStormShards(origin, _ctx.Data.StormShardArcDamage);
                _ctx.PlayCombatSfx(_ctx.Data.Audio.BlinkSlashSfx, origin, AudioPriority.High);
            }

            _ctx.CameraFollow?.Shake(0.10f, 0.10f);
            _phase = Phase.ActiveWaitRibbon;
            _timer = cfg != null ? Mathf.Max(0.25f, cfg.ActiveSeconds) : 0.35f;
        }

        private void OnBladeHitWall(EclipseBladeProjectile _, Vector2 wallPos)
        {
            if (_ctx.CurrentStage != DeathPhase2Stage.Stage2B || _ctx.Controller.IsPhaseCompleted)
            {
                return;
            }

            _ribbonPending = true;
            _ribbonTimer = ReturnRibbonDelayAfterWallHit;
            _ribbonOriginX = wallPos.x;
            _ribbonDir = wallPos.x >= _ctx.ArenaCenterX ? -1 : 1;
        }

        private void FireStage2BReturnRibbon()
        {
            if (_ctx.Pools == null)
            {
                return;
            }

            BossDeathPhase2Data.Phase2SkillConfig cfg = _ctx.Data?.CrossRend;
            float speed = cfg != null && cfg.SpeedUnitsPerSec > 0f ? cfg.SpeedUnitsPerSec * 1.15f : 18.0f;
            int ribbonDmg = _ctx.Data != null ? _ctx.Data.GetScaledDamage(cfg, useSecondaryDamage: true) : 18;

            EclipseBladeProjectile ribbon = _ctx.Pools.RentEclipseBlade();
            ribbon?.Activate(
                origin: new Vector2(_ribbonOriginX - _ribbonDir * 0.6f, _ctx.FloorY + ReturnRibbonOffsetY),
                velocity: new Vector2(_ribbonDir * speed, 0f),
                hitboxSize: new Vector2(2.2f, ReturnRibbonHeight),
                lifetimeSeconds: 1.8f,
                damage: ribbonDmg,
                targetMask: _ctx.PlayerTargetMask,
                clampToArenaXBounds: true,
                arenaLeftX: _ctx.ArenaLeftX,
                arenaRightX: _ctx.ArenaRightX);

            if (_ctx.Data != null)
            {
                _ctx.PlayCombatSfx(_ctx.Data.Audio.CrossRendCastSfx, new Vector2(_ribbonOriginX, _ctx.FloorY + ReturnRibbonOffsetY), AudioPriority.High);
            }
        }
    }
}
