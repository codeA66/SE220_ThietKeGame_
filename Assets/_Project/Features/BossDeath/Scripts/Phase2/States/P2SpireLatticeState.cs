using System;
using DeadCells.Combat;
using DeadCells.Core.Audio;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// P2_02 Fulminant Spire Lattice: summons 4 vertical lightning pillars across the arena
    /// with >= 3.6u safe lanes (2-wave staggered alternating weave in Stage 2B) and ignites nearby Storm Shards.
    /// </summary>
    public sealed class P2SpireLatticeState : IDeathPhase2State
    {
        private enum Phase { Telegraph, Active, Recover }

        private const float Stage2BWaveBSpawnDelaySeconds = 0.20f;
        private const float DefaultStage2BWaveBStrikeOffsetSeconds = 0.42f;

        private static readonly float[] Stage2ALanes = { -7.8f, -2.6f, 2.6f, 7.8f };
        private static readonly float[] Stage2BWaveALanes = { -7.8f, 0.0f, 7.8f };
        private static readonly float[] Stage2BWaveBLanes = { -4.4f, 3.0f, 10.4f };

        private readonly DeathPhase2Context _ctx;
        private readonly SkyLightningPillarEntity[] _spawnedPillars = new SkyLightningPillarEntity[8];
        private readonly Action<SkyLightningPillarEntity> _cachedWaveBStrikeHandler;
        private readonly Action<Health, DamageInfo> _cachedPillarHitHandler;

        private Phase _phase;
        private float _timer;
        private int _spawnedCount;
        private bool _waveBSpawned;
        private bool _waveBSpawnPending;
        private float _waveBSpawnTimer;
        private bool _waveBStrikeSfxPlayed;
        private float _cachedWidth;
        private float _cachedHeight;
        private float _cachedActiveSeconds;
        private int _cachedDamage;

        public DeathPhase2Action ActionId => DeathPhase2Action.SpireLattice;
        public bool GrantsSuperArmor => _ctx.ActiveDecision.GrantsFollowUpSuperArmor;

        public P2SpireLatticeState(DeathPhase2Context ctx)
        {
            _ctx = ctx;
            _cachedWaveBStrikeHandler = OnWaveBStrikeBegan;
            _cachedPillarHitHandler = OnPillarHitTarget;
        }

        public void Enter()
        {
            BossDeathPhase2Data.Phase2SkillConfig cfg = _ctx.Data?.SpireLattice;
            float telegraph = cfg != null ? cfg.TelegraphSeconds : 0.78f;
            float active = cfg != null ? cfg.ActiveSeconds : 0.22f;
            int damage = _ctx.Data != null ? _ctx.Data.GetScaledDamage(cfg, useSecondaryDamage: false) : 26;
            float width = cfg != null ? cfg.HitboxWidthUnits : 2.2f;
            float height = cfg != null ? cfg.HitboxHeightUnits : 15.0f;

            _phase = Phase.Telegraph;
            _timer = Mathf.Max(0.1f, telegraph);
            _spawnedCount = 0;
            _waveBSpawned = false;
            _waveBSpawnPending = false;
            _waveBSpawnTimer = 0f;
            _waveBStrikeSfxPlayed = false;
            _cachedWidth = width;
            _cachedHeight = height;
            _cachedActiveSeconds = active;
            _cachedDamage = damage;

            _ctx.IsChargingSkill = true;
            _ctx.HasSuperArmor = GrantsSuperArmor;
            _ctx.Motor?.ResetForSkillCharge();
            _ctx.Motor?.MoveConstantTo(new Vector2(_ctx.CenterPosition.x, _ctx.FloorY + 3.8f), 4.0f, _ctx.SpeedMultiplier);
            _ctx.Animator?.PlayState("p2_spire_load", _ctx.SpeedMultiplier);
            _ctx.PulseCombatLights(2.3f, 2.3f, 0.48f);
            _ctx.BurstCloakEmbers(22);
            if (_ctx.Data != null && _ctx.Data.Vfx != null && _ctx.Data.Vfx.OverdriveWaveVfx != null)
            {
                _ctx.Vfx?.PlayHandle(_ctx.Data.Vfx.OverdriveWaveVfx, _ctx.CenterPosition, scale: 1.30f);
            }

            float[] lanes = _ctx.CurrentStage == DeathPhase2Stage.Stage2B ? Stage2BWaveALanes : Stage2ALanes;
            SpawnPillarWave(lanes, width, height, telegraph, active, damage, isSecondaryWave: false, onStrikeBegan: null);

            if (_ctx.CurrentStage == DeathPhase2Stage.Stage2B)
            {
                // Stagger Wave B pre-weave telegraph by +0.25s while keeping the +0.65s strike offset.
                _waveBSpawnPending = true;
                _waveBSpawnTimer = Stage2BWaveBSpawnDelaySeconds;
            }

            if (_ctx.Data != null)
            {
                _ctx.IgniteNearbyStormShards(_ctx.CenterPosition, _ctx.Data.StormShardArcDamage);
                _ctx.PlayCombatSfx(
                    _ctx.ResolveSkillWarn(cfg, _ctx.Data.Audio.LightningWarnSfx),
                    _ctx.CenterPosition,
                    AudioPriority.Critical,
                    "sfx_boss2_lightning_warn",
                    "[Lưới Cột Sét tụ điện!]");
            }
        }

        public void Exit()
        {
            _ctx.IsChargingSkill = false;
            _ctx.HasSuperArmor = false;
            _waveBSpawnPending = false;
            _waveBSpawnTimer = 0f;
            _waveBStrikeSfxPlayed = false;
            ClearTrackedRefs();
        }

        public void Tick()
        {
            float dt = _ctx.Controller.CurrentTickDt;
            _timer -= dt;
            if (_phase == Phase.Telegraph)
            {
                float waveBOffset = _ctx.Data != null
                    ? _ctx.Data.SpireLatticeStage2BWaveBStaggerSeconds
                    : DefaultStage2BWaveBStrikeOffsetSeconds;
                if (_waveBSpawnPending)
                {
                    _waveBSpawnTimer -= dt;
                    if (_waveBSpawnTimer <= 0f)
                    {
                        SpawnPendingStage2BWaveB(Mathf.Max(0.15f, _timer + waveBOffset));
                    }
                }

                if (_timer <= 0f)
                {
                    if (_waveBSpawnPending)
                    {
                        SpawnPendingStage2BWaveB(waveBOffset);
                    }

                    _phase = Phase.Active;
                    _ctx.IsChargingSkill = false;
                    BossDeathPhase2Data.Phase2SkillConfig cfg = _ctx.Data?.SpireLattice;
                    _timer = (_waveBSpawned ? waveBOffset : 0f) + (cfg != null ? cfg.ActiveSeconds : 0.22f);
                    _ctx.Animator?.PlayState("p2_spire", _ctx.SpeedMultiplier);

                    if (_ctx.Data != null)
                    {
                        _ctx.PlayCombatSfx(
                            _ctx.ResolveSkillRelease(cfg, _ctx.Data.Audio.LightningStrikeSfxA),
                            _ctx.CenterPosition,
                            AudioPriority.Critical);
                    }

                    _ctx.PulseCombatLights(2.4f, 2.3f, 0.30f);
                    _ctx.BurstCloakEmbers(16);
                    _ctx.TriggerCombatFlash(new Color(1f, 0.84f, 0.48f), 0.24f, 0.12f);
                    EmitPillarStrikeScorch(secondaryWaveOnly: false);
                    _ctx.CameraFollow?.Punch(Vector2.down, 0.22f, 0.16f);
                    _ctx.CameraFollow?.Shake(0.28f, 0.22f);
                }

                return;
            }

            if (_phase == Phase.Active)
            {
                if (_timer <= 0f)
                {
                    BossDeathPhase2Data.Phase2SkillConfig cfg = _ctx.Data?.SpireLattice;
                    _phase = Phase.Recover;
                    _timer = cfg != null ? cfg.GetPunishLockSeconds(_ctx.CurrentStage) : 0.48f;
                }

                return;
            }

            if (_timer <= 0f)
            {
                _ctx.Controller.CompleteCurrentSkill(DeathPhase2SkillId.P2_02_SpireLattice, awardStormChargeAndShard: true);
            }
        }

        public void FixedTick() { }

        public void OnInterrupted()
        {
            _ctx.IsChargingSkill = false;
            _ctx.HasSuperArmor = false;
            _waveBSpawnPending = false;
            _waveBSpawnTimer = 0f;
            _waveBStrikeSfxPlayed = false;
            for (int i = 0; i < _spawnedCount; i++)
            {
                if (_spawnedPillars[i] != null && _spawnedPillars[i].IsActiveInPool)
                {
                    _spawnedPillars[i].ReturnToPool();
                }

                _spawnedPillars[i] = null;
            }

            _spawnedCount = 0;
        }

        private void SpawnPendingStage2BWaveB(float telegraphSeconds)
        {
            _waveBSpawnPending = false;
            _waveBSpawned = true;
            SpawnPillarWave(
                Stage2BWaveBLanes,
                _cachedWidth,
                _cachedHeight,
                telegraphSeconds,
                _cachedActiveSeconds,
                _cachedDamage,
                isSecondaryWave: true,
                onStrikeBegan: _cachedWaveBStrikeHandler);
        }

        private void SpawnPillarWave(
            float[] laneOffsets,
            float width,
            float height,
            float telegraph,
            float active,
            int damage,
            bool isSecondaryWave = false,
            Action<SkyLightningPillarEntity> onStrikeBegan = null)
        {
            if (_ctx.Pools == null || laneOffsets == null)
            {
                return;
            }

            float centerX = _ctx.ArenaCenterX;
            for (int i = 0; i < laneOffsets.Length && _spawnedCount < _spawnedPillars.Length; i++)
            {
                float x = Mathf.Clamp(centerX + laneOffsets[i], _ctx.ArenaLeftX + 1.1f, _ctx.ArenaRightX - 1.1f);
                SkyLightningPillarEntity pillar = _ctx.Pools.RentLightningPillar();
                if (pillar == null)
                {
                    continue;
                }

                pillar.Activate(
                    groundBasePosition: new Vector2(x, _ctx.FloorY),
                    widthUnits: width,
                    heightUnits: height,
                    telegraphSeconds: telegraph,
                    activeSeconds: active,
                    damage: damage,
                    targetMask: _ctx.PlayerTargetMask,
                    rng: _ctx.Rng,
                    onHitTarget: _cachedPillarHitHandler,
                    onStrikeBegan: onStrikeBegan);
                pillar.SetTelegraphStyle(isSecondaryWave);
                _spawnedPillars[_spawnedCount++] = pillar;
            }
        }

        private void OnWaveBStrikeBegan(SkyLightningPillarEntity pillar)
        {
            if (_waveBStrikeSfxPlayed)
            {
                return;
            }

            _waveBStrikeSfxPlayed = true;
            if (_ctx.Data != null)
            {
                BossDeathPhase2Data.Phase2SkillConfig cfg = _ctx.Data.SpireLattice;
                Vector2 pos = pillar != null ? pillar.GroundBasePosition : _ctx.CenterPosition;
                _ctx.PlayCombatSfx(_ctx.ResolveSkillHit(cfg, _ctx.Data.Audio.LightningStrikeSfxB), pos, AudioPriority.Critical);
            }

            _ctx.PulseCombatLights(2.4f, 2.3f, 0.30f);
            _ctx.BurstCloakEmbers(16);
            _ctx.TriggerCombatFlash(new Color(1f, 0.76f, 0.42f), 0.24f, 0.12f);
            EmitPillarStrikeScorch(secondaryWaveOnly: true);
            _ctx.CameraFollow?.Punch(Vector2.down, 0.24f, 0.18f);
            _ctx.CameraFollow?.Shake(0.28f, 0.22f);
            _ctx.Animator?.PlayState("p2_spire", _ctx.SpeedMultiplier);
        }

        private void EmitPillarStrikeScorch(bool secondaryWaveOnly)
        {
            if (_ctx.Pools == null || _ctx.Pools.BurstVfx == null)
            {
                return;
            }

            for (int i = 0; i < _spawnedCount; i++)
            {
                SkyLightningPillarEntity p = _spawnedPillars[i];
                if (p == null || !p.IsActiveInPool)
                {
                    continue;
                }

                if (p.IsSecondaryWaveStyle != secondaryWaveOnly)
                {
                    continue;
                }

                _ctx.Pools.BurstVfx.PlayGroundScorch(p.GroundBasePosition, Mathf.Max(1.8f, p.WidthUnits * 0.95f), 1.40f);
            }
        }

        private void OnPillarHitTarget(Health target, DamageInfo info)
        {
            _ctx.TriggerCombatHitStop(0.045f);
        }

        private void ClearTrackedRefs()
        {
            for (int i = 0; i < _spawnedPillars.Length; i++)
            {
                _spawnedPillars[i] = null;
            }

            _spawnedCount = 0;
        }
    }
}
