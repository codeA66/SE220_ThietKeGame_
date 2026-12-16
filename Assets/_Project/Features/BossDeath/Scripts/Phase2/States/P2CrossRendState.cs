using System;
using DeadCells.Combat;
using DeadCells.Core.Audio;
using DeadCells.VFX;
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
        private enum Phase { Telegraph, ActiveWaitRibbon, Recover, Completed }

        private const float AnchorOffsetY = 3.9f;
        private const float ReturnRibbonOffsetY = 2.4f;
        private const float ReturnRibbonHeight = 0.65f;
        private const float ReturnRibbonDelayAfterWallHit = 0.45f;
        private const float ReturnCueSeconds = .15f;
        private static readonly Vector2 ReturnSize = new(2.2f, ReturnRibbonHeight);
        private Vector2 ReturnOrigin => new(_ribbonOriginX + _ribbonDir * 0.6f, _ctx.FloorY + ReturnRibbonOffsetY);

        private readonly DeathPhase2Context _ctx;
        private readonly Action<EclipseBladeProjectile, Vector2> _cachedWallHitHandler;
        private readonly Action<Health, DamageInfo> _cachedBladeHitHandler;

        private Phase _phase;
        private float _timer;
        private EclipseBladeProjectile _levelBlade;
        private uint _levelLease;
        private bool _ribbonPending;
        private float _ribbonTimer;
        private float _ribbonOriginX;
        private int _ribbonDir;
        private PooledVfx _castChargeVfx;
        private uint _castChargeToken;

        public DeathPhase2Action ActionId => DeathPhase2Action.CrossRend;
        public bool GrantsSuperArmor => _ctx.ActiveDecision.GrantsFollowUpSuperArmor;

        public P2CrossRendState(DeathPhase2Context ctx)
        {
            _ctx = ctx;
            _cachedWallHitHandler = OnBladeHitWall;
            _cachedBladeHitHandler = OnBladeHitTarget;
            if (ctx.Pools != null) ctx.Pools.RecallingAll += CancelReturnRibbon;
        }

        public void Enter()
        {
            BossDeathPhase2Data.Phase2SkillConfig cfg = _ctx.Data?.CrossRend;
            _phase = Phase.Telegraph;
            _timer = cfg != null ? Mathf.Max(0.1f, cfg.TelegraphSeconds) : 0.68f;
            CancelReturnRibbon();

            _ctx.IsChargingSkill = true;
            _ctx.HasSuperArmor = GrantsSuperArmor;
            _ctx.Motor?.ResetForSkillCharge();
            _ctx.Motor?.MoveConstantTo(
                new Vector2(_ctx.CenterPosition.x, _ctx.FloorY + AnchorOffsetY),
                5.5f,
                _ctx.SpeedMultiplier);
            _ctx.Animator?.PlayState("p2_cross_load", _ctx.SpeedMultiplier);
            _ctx.PulseCombatLights(2.1f, 2.0f, 0.42f);
            _ctx.BurstCloakEmbers(18);
            SpawnWindupCastChargeVfx();

            if (_ctx.Data != null)
            {
                _ctx.PlayCombatSfx(
                    _ctx.ResolveSkillWarn(cfg, _ctx.Data.Audio.LightningWarnSfx),
                    _ctx.CenterPosition,
                    AudioPriority.High,
                    "sfx_boss2_crossrend_cast",
                    "[Thập Tự Nhật Thực tụ khí!]");
            }
        }

        public void Exit()
        {
            ReleaseCastChargeVfx();
            _ctx.IsChargingSkill = false;
            _ctx.HasSuperArmor = false;
            // Only a normal handoff can leave the level blade or its pending return alive.
            if (_phase != Phase.Completed) CancelReturnRibbon();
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
                _phase = Phase.Completed;
                _ctx.Controller.CompleteCurrentSkill(DeathPhase2SkillId.P2_04_CrossRend, awardStormChargeAndShard: true);
            }
        }

        public void FixedTick() { }

        public void OnInterrupted()
        {
            ReleaseCastChargeVfx();
            _ctx.IsChargingSkill = false;
            _ctx.HasSuperArmor = false;
            CancelReturnRibbon();
        }

        internal void CancelReturnRibbon()
        {
            _levelBlade = null;
            _ribbonPending = false;
            _ribbonTimer = 0f;
            _ctx.Pools?.ReturnCue?.Hide();
            _ctx.Pools?.BurstVfx?.HideWallAnchorCharge();
        }

        private bool CanReturn => _ctx.CurrentStage == DeathPhase2Stage.Stage2B &&
            _ctx.Controller.IsCombatActive && !_ctx.Controller.IsPhaseCompleted &&
            !_ctx.IsCinematicActive && _ctx.IsPlayerAlive;

        // Called once after the pool step, including its wall callback, before the FSM consumes the tick.
        // This keeps the existing near-wall cadence without extending Recover or the next AI lock.
        internal void TickReturnRibbon(float dt)
        {
            if (!_ribbonPending && ReferenceEquals(_levelBlade, null)) return;
            if (!CanReturn)
            {
                CancelReturnRibbon();
                return;
            }

            if (!_ribbonPending)
            {
                if (_levelBlade == null || !_levelBlade.IsActiveInPool || _levelBlade.LeaseId != _levelLease)
                    CancelReturnRibbon();
                return;
            }

            _ribbonTimer -= dt;
            if (_ribbonTimer <= 0f)
            {
                _ribbonPending = false;
                _ctx.Pools?.ReturnCue?.Hide();
                _ctx.Pools?.BurstVfx?.HideWallAnchorCharge();
                FireStage2BReturnRibbon();
            }
            else
            {
                float anchorProgress = Mathf.Clamp01(1f - (_ribbonTimer / ReturnRibbonDelayAfterWallHit));
                _ctx.Pools?.BurstVfx?.ShowWallAnchorCharge(
                    new Vector2(_ribbonOriginX, _ctx.FloorY + ReturnRibbonOffsetY),
                    _ribbonDir,
                    anchorProgress);

                if (_ribbonTimer <= ReturnCueSeconds)
                {
                    // One local vertical tremor in the final 150 ms, never a brightness strobe.
                    var cue = ReturnOrigin;
                    cue.y += ReturnSize.y * .07f * Mathf.Cos(2f * Mathf.PI * _ribbonTimer / ReturnCueSeconds);
                    _ctx.Pools?.ReturnCue?.Draw(cue, ReturnSize, _ribbonDir);
                }
            }
        }

        private void FireTwinBlades()
        {
            ReleaseCastChargeVfx();
            _ctx.IsChargingSkill = false;
            BossDeathPhase2Data.Phase2SkillConfig cfg = _ctx.Data?.CrossRend;
            float speed = cfg != null && cfg.SpeedUnitsPerSec > 0f ? cfg.SpeedUnitsPerSec : 15.5f;
            int primaryDmg = _ctx.Data != null ? _ctx.Data.GetScaledDamage(cfg, useSecondaryDamage: false) : 22;
            Vector2 hitboxSize = cfg != null ? new Vector2(cfg.HitboxWidthUnits, cfg.HitboxHeightUnits) : new Vector2(1.8f, 0.9f);

            Vector2 origin = _ctx.CenterPosition;
            int dir = _ctx.HeroCenterPosition.x >= origin.x ? 1 : -1;
            float angleSign = _ctx.HeroCenterPosition.y >= origin.y ? 1f : -1f;
            _ctx.Motor?.SetFacing(dir);
            _ctx.Animator?.PlayState("p2_cross_rend", _ctx.SpeedMultiplier);
            _ctx.PulseCombatLights(2.3f, 2.1f, 0.30f);
            _ctx.BurstCloakEmbers(16);
            _ctx.TriggerCombatFlash(new Color(1f, 0.56f, 0.34f), 0.18f, 0.09f);

            if (_ctx.Pools != null)
            {
                _ctx.Pools.BurstVfx?.PlayMuzzleBurst(origin, new Vector2(dir, 0f));

                // Blade 1: +/-18 deg angled diagonal toward Hero side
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
                    onHitTarget: _cachedBladeHitHandler,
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
                    onHitTarget: _cachedBladeHitHandler,
                    clampToArenaXBounds: true,
                    arenaLeftX: _ctx.ArenaLeftX,
                    arenaRightX: _ctx.ArenaRightX,
                    onWallHit: _ctx.CurrentStage == DeathPhase2Stage.Stage2B ? _cachedWallHitHandler : null);
                if (levelBlade != null && _ctx.CurrentStage == DeathPhase2Stage.Stage2B)
                {
                    _levelBlade = levelBlade;
                    _levelLease = levelBlade.LeaseId;
                }
            }

            if (_ctx.Data != null)
            {
                if (_ctx.Data.Vfx != null)
                {
                    if (_ctx.Data.Vfx.CrossSlashVfx != null)
                    {
                        _ctx.Vfx?.PlayHandle(
                            _ctx.Data.Vfx.CrossSlashVfx,
                            origin + new Vector2(dir * 1.15f, 0f),
                            flipX: dir < 0,
                            scale: 1.55f);
                    }

                    if (_ctx.Data.Vfx.SlashesVfx != null)
                    {
                        _ctx.Vfx?.PlayHandle(
                            _ctx.Data.Vfx.SlashesVfx,
                            origin + new Vector2(dir * 0.95f, angleSign * 0.35f),
                            flipX: dir < 0,
                            angle: dir * angleSign * 18f,
                            scale: 1.55f);
                    }
                }

                _ctx.IgniteNearbyStormShards(origin, _ctx.Data.StormShardArcDamage);
                _ctx.PlayCombatSfx(_ctx.ResolveSkillRelease(cfg, _ctx.Data.Audio.CrossRendCastSfx), origin, AudioPriority.High);
            }

            _ctx.CameraFollow?.Punch(new Vector2(dir, 0f), 0.22f, 0.16f);
            _ctx.CameraFollow?.Shake(0.22f, 0.16f);
            _phase = Phase.ActiveWaitRibbon;
            _timer = cfg != null ? Mathf.Max(0.25f, cfg.ActiveSeconds) : 0.35f;
        }

        private void SpawnWindupCastChargeVfx()
        {
            ReleaseCastChargeVfx();
            if (_ctx.Data != null && _ctx.Data.Vfx != null && _ctx.Vfx != null)
            {
                VfxDefinition chargeDef = _ctx.Data.Vfx.TelegraphsVfx != null
                    ? _ctx.Data.Vfx.TelegraphsVfx
                    : _ctx.Data.Vfx.SlashesVfx;
                if (chargeDef != null)
                {
                    _castChargeVfx = _ctx.Vfx.PlayHandle(chargeDef, _ctx.CenterPosition, scale: 1.35f);
                    if (_castChargeVfx != null)
                    {
                        _castChargeToken = _castChargeVfx.PlaybackToken;
                        if (_ctx.Controller != null)
                        {
                            _castChargeVfx.AttachTo(_ctx.Controller.transform, Vector3.zero);
                        }
                    }
                }
            }

            _ctx.Pools?.BurstVfx?.PlayBurst(
                _ctx.CenterPosition,
                Vector2.up,
                new Color(1.0f, 0.88f, 0.56f, 0.90f),
                new Color(0.90f, 0.22f, 0.28f, 0.85f),
                radius: 1.45f,
                duration: 0.32f,
                spreadDeg: 180f,
                aspectY: 0.95f);
        }

        private void ReleaseCastChargeVfx()
        {
            if (_castChargeVfx != null)
            {
                _castChargeVfx.StopAndRelease(_castChargeToken);
                _castChargeVfx = null;
                _castChargeToken = 0u;
            }
        }

        private void OnBladeHitWall(EclipseBladeProjectile blade, Vector2 wallPos)
        {
            // Pool release precedes this callback. Consume a matching level lease exactly once.
            if (!ReferenceEquals(blade, _levelBlade) || blade == null ||
                blade.LeaseId != _levelLease || blade.IsActiveInPool) return;

            _levelBlade = null;
            if (!CanReturn) return;
            _ribbonPending = true;
            _ribbonTimer = ReturnRibbonDelayAfterWallHit;
            _ribbonOriginX = wallPos.x;
            _ribbonDir = wallPos.x >= _ctx.ArenaCenterX ? -1 : 1;

            if (_ctx.Data != null)
            {
                _ctx.PlayCombatSfx(_ctx.Data.Audio.BlinkChargeSfx, wallPos, AudioPriority.High, volume: 0.72f);
            }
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
                origin: ReturnOrigin,
                velocity: new Vector2(_ribbonDir * speed, 0f),
                hitboxSize: ReturnSize,
                lifetimeSeconds: 1.8f,
                damage: ribbonDmg,
                targetMask: _ctx.PlayerTargetMask,
                onHitTarget: _cachedBladeHitHandler,
                clampToArenaXBounds: true,
                arenaLeftX: _ctx.ArenaLeftX,
                arenaRightX: _ctx.ArenaRightX);
            ribbon?.ShowReturnWire();
            _ctx.Pools.BurstVfx?.PlayMuzzleBurst(ReturnOrigin, new Vector2(_ribbonDir, 0f));
            _ctx.PulseCombatLights(2.1f, 1.9f, 0.24f);
            _ctx.CameraFollow?.Shake(0.18f, 0.14f);

            if (_ctx.Data != null)
            {
                if (_ctx.Data.Vfx != null && _ctx.Data.Vfx.CrossSlashVfx != null)
                {
                    _ctx.Vfx?.PlayHandle(_ctx.Data.Vfx.CrossSlashVfx, ReturnOrigin, flipX: _ribbonDir < 0, scale: 1.35f);
                }

                _ctx.PlayCombatSfx(
                    _ctx.ResolveSkillHit(cfg, _ctx.Data.Audio.CrossRendCastSfx),
                    new Vector2(_ribbonOriginX, _ctx.FloorY + ReturnRibbonOffsetY),
                    AudioPriority.High,
                    pitchBase: 1.12f);
            }
        }

        private void OnBladeHitTarget(Health target, DamageInfo info)
        {
            _ctx.TriggerCombatHitStop(0.045f);
            _ctx.TriggerCombatFlash(new Color(1f, 0.38f, 0.30f), 0.14f, 0.08f);
        }
    }
}
