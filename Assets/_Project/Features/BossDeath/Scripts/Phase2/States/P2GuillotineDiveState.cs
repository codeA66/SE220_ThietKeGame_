using System;
using DeadCells.Core.Audio;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// P2_01 Voltaic Guillotine Dive: ascends to (heroX, FloorY + 7.6u) with plumb tell,
    /// locks plunge X at 0.42s (0.20s hard dodge window), plunges at 32 u/s, emits twin floor
    /// shockwaves (and 2 delayed sky-bolts in Stage 2B), then holds grounded melee punish window.
    /// </summary>
    public sealed class P2GuillotineDiveState : IDeathPhase2State
    {
        private enum Phase { Telegraph, Plunge, Recover }

        private const float AscendHeightOffset = 7.6f;
        private const float AscendSpeed = 8.5f;
        private const float ShockwaveSpeed = 13.5f;
        private const float Stage2BSkyBoltOffsetX = 4.5f;
        private const float LockPlungeAtFraction = 0.42f / 0.62f;

        private readonly DeathPhase2Context _ctx;
        private readonly SkyLightningPillarEntity[] _spawnedBolts = new SkyLightningPillarEntity[2];
        private readonly Action<SkyLightningPillarEntity> _cachedSkyBoltStrikeHandler;

        private Phase _phase;
        private float _timer;
        private float _telegraphElapsed;
        private float _telegraphTotal;
        private bool _plungeLocked;
        private bool _skyBoltStrikeSfxPlayed;
        private float _plungeStartY;
        private Vector2 _plungeTarget;
        private bool _impactDealt;
        private float _floorImpactCenterY;

#if UNITY_EDITOR
        // Recover begins on the impact tick. Expose the first 50 ms as impact, without
        // consuming any extra time or modifying the punish window or damage.
        internal P2PreviewPose PreviewPose
        {
            get
            {
                var key = _phase == Phase.Telegraph ? P2PreviewKey.Tell : P2PreviewKey.Commit;
                if (_phase == Phase.Recover)
                {
                    float lockSeconds = _ctx.Data?.GuillotineDive?.GetPunishLockSeconds(_ctx.CurrentStage) ?? 0.55f;
                    key = lockSeconds - _timer < 0.05f ? P2PreviewKey.Active : P2PreviewKey.Recover;
                }
                return new P2PreviewPose(key, _plungeTarget, _ctx.Motor.FacingDirection, _timer);
            }
        }
#endif

        public DeathPhase2Action ActionId => DeathPhase2Action.GuillotineDive;
        public bool GrantsSuperArmor => _ctx.ActiveDecision.GrantsFollowUpSuperArmor;

        public P2GuillotineDiveState(DeathPhase2Context ctx)
        {
            _ctx = ctx;
            _cachedSkyBoltStrikeHandler = OnSkyBoltStrikeBegan;
        }

        public void Enter()
        {
            BossDeathPhase2Data.Phase2SkillConfig cfg = _ctx.Data?.GuillotineDive;
            float telegraph = cfg != null ? cfg.TelegraphSeconds : 0.62f;

            _phase = Phase.Telegraph;
            _timer = Mathf.Max(0.1f, telegraph);
            _telegraphElapsed = 0f;
            _telegraphTotal = _timer;
            _plungeLocked = false;
            _skyBoltStrikeSfxPlayed = false;
            _plungeStartY = _ctx.FloorY + AscendHeightOffset;
            _impactDealt = false;
            _floorImpactCenterY = _ctx.FloorY + (_ctx.Data != null ? _ctx.Data.HitboxHalfHeightUnits : 2.1875f);
            _spawnedBolts[0] = null;
            _spawnedBolts[1] = null;

            _ctx.IsChargingSkill = true;
            _ctx.HasSuperArmor = GrantsSuperArmor;

            float targetX = Mathf.Clamp(_ctx.HeroCenterPosition.x, _ctx.ArenaLeftX + 1.2f, _ctx.ArenaRightX - 1.2f);
            Vector2 apexTarget = new Vector2(targetX, _ctx.FloorY + AscendHeightOffset);
            _plungeTarget = new Vector2(targetX, _floorImpactCenterY);

            _ctx.Motor?.ResetForSkillCharge();
            _ctx.Motor?.MoveConstantTo(apexTarget, AscendSpeed, _ctx.SpeedMultiplier);
            _ctx.Animator?.PlayState("p2_dive_load", _ctx.SpeedMultiplier);

            float impactWidth = cfg != null ? cfg.HitboxWidthUnits : 3.0f;
            _ctx.Pools?.DiveVfx?.UpdateTelegraph(_ctx.CenterPosition, targetX, _ctx.FloorY, impactWidth, 0f);
            _ctx.PulseCombatLights(2.2f, 2.0f, 0.42f);
            _ctx.BurstCloakEmbers(18);

            if (_ctx.Data != null)
            {
                _ctx.PlayCombatSfx(
                    _ctx.ResolveSkillWarn(cfg, _ctx.Data.Audio.PlungeWarnSfx),
                    _ctx.CenterPosition,
                    AudioPriority.Critical,
                    "sfx_boss2_plunge_warn",
                    "[Lôi kích giáng thiên!]");
            }
        }

        public void Exit()
        {
            _ctx.IsChargingSkill = false;
            _ctx.HasSuperArmor = false;
            _ctx.Pools?.DiveVfx?.Hide();
            _spawnedBolts[0] = null;
            _spawnedBolts[1] = null;
        }

        public void Tick()
        {
            float dt = _ctx.Controller.CurrentTickDt;
            _timer -= dt;

            if (_phase == Phase.Telegraph)
            {
                _telegraphElapsed += dt;
                float lockWindow = _ctx.Data != null ? _ctx.Data.GuillotineFinalLockSeconds : 0.15f;
                float lockThreshold = Mathf.Max(0.05f, _telegraphTotal - lockWindow);
                if (!_plungeLocked && _telegraphElapsed < lockThreshold)
                {
                    float trackedX = Mathf.Clamp(_ctx.HeroCenterPosition.x, _ctx.ArenaLeftX + 1.2f, _ctx.ArenaRightX - 1.2f);
                    _plungeTarget = new Vector2(trackedX, _floorImpactCenterY);
                    _ctx.Motor?.MoveConstantTo(
                        new Vector2(trackedX, _ctx.FloorY + AscendHeightOffset),
                        AscendSpeed,
                        _ctx.SpeedMultiplier);
                }
                else
                {
                    _plungeLocked = true;
                }

                if (_timer <= 0f)
                {
                    BeginPlunge();
                }
                else
                {
                    float impactWidth = _ctx.Data?.GuillotineDive != null ? _ctx.Data.GuillotineDive.HitboxWidthUnits : 3.0f;
                    float progress = Mathf.Clamp01(1f - (_timer / Mathf.Max(0.1f, _telegraphTotal)));
                    _ctx.Pools?.DiveVfx?.UpdateTelegraph(_ctx.CenterPosition, _plungeTarget.x, _ctx.FloorY, impactWidth, progress, isLocked: _plungeLocked);
                }

                return;
            }

            if (_phase == Phase.Plunge)
            {
                if (!_impactDealt && (_ctx.Motor == null || _ctx.Motor.HasArrived || _ctx.CenterPosition.y <= _floorImpactCenterY + 0.1f || _timer <= 0f))
                {
                    ExecuteDiveImpact();
                }
                else
                {
                    _ctx.Pools?.DiveVfx?.UpdatePlungeWake(_plungeTarget.x, _plungeStartY, _ctx.CenterPosition.y);
                }

                return;
            }

            if (_timer <= 0f)
            {
                _ctx.Controller.CompleteCurrentSkill(DeathPhase2SkillId.P2_01_GuillotineDive, awardStormChargeAndShard: true);
            }
        }

        public void FixedTick() { }

        public void OnInterrupted()
        {
            _ctx.IsChargingSkill = false;
            _ctx.HasSuperArmor = false;
            _ctx.Pools?.DiveVfx?.Hide();
            for (int i = 0; i < _spawnedBolts.Length; i++)
            {
                if (_spawnedBolts[i] != null && _spawnedBolts[i].IsActiveInPool)
                {
                    _spawnedBolts[i].ReturnToPool();
                }

                _spawnedBolts[i] = null;
            }
        }

        private void BeginPlunge()
        {
            BossDeathPhase2Data.Phase2SkillConfig cfg = _ctx.Data?.GuillotineDive;
            float speedUnitsPerSec = cfg != null && cfg.SpeedUnitsPerSec > 0f ? cfg.SpeedUnitsPerSec : 32.0f;
            float cellsPer30HzTick = speedUnitsPerSec / 22.5f;

            _phase = Phase.Plunge;
            _timer = cfg != null ? Mathf.Max(0.15f, cfg.ActiveSeconds) : 0.25f;
            _plungeStartY = Mathf.Max(_ctx.CenterPosition.y, _floorImpactCenterY + 1.5f);
            _ctx.IsChargingSkill = false;
            _ctx.Animator?.PlayState("p2_dive", _ctx.SpeedMultiplier);
            _ctx.Motor?.MoveLinearTo(_plungeTarget, cellsPer30HzTick, 1f);
            _ctx.Pools?.DiveVfx?.UpdatePlungeWake(_plungeTarget.x, _plungeStartY, _ctx.CenterPosition.y);
            _ctx.PulseCombatLights(2.4f, 2.2f, 0.24f);
            _ctx.BurstCloakEmbers(10);
        }

        private void ExecuteDiveImpact()
        {
            _impactDealt = true;
            _ctx.Motor?.SnapTo(_plungeTarget);
            _ctx.Pools?.DiveVfx?.Hide();

            BossDeathPhase2Data.Phase2SkillConfig cfg = _ctx.Data?.GuillotineDive;
            int diveDmg = _ctx.Data != null ? _ctx.Data.GetScaledDamage(cfg, useSecondaryDamage: false) : 28;
            int waveDmg = _ctx.Data != null ? _ctx.Data.GetScaledDamage(cfg, useSecondaryDamage: true) : 20;
            Vector2 boxSize = cfg != null ? new Vector2(cfg.HitboxWidthUnits, cfg.HitboxHeightUnits) : new Vector2(3.0f, 2.6f);

            bool hitPlayer = _ctx.TryDealBoxDamage(
                new Vector2(_plungeTarget.x, _ctx.FloorY + boxSize.y * 0.5f),
                boxSize,
                0f,
                diveDmg,
                isProjectile: false);
            _ctx.TriggerCombatHitStop(hitPlayer ? 0.065f : 0.055f);
            _ctx.TriggerCombatFlash(new Color(1f, 0.80f, 0.45f), 0.28f, 0.14f);
            _ctx.PulseCombatLights(2.5f, 2.3f, 0.34f);
            _ctx.BurstCloakEmbers(22);

            Vector2 floorImpactPos = new Vector2(_plungeTarget.x, _ctx.FloorY);
            _ctx.Pools?.BurstVfx?.PlayDiveImpactBurst(floorImpactPos, boxSize.x, spawnAuthoredVfx: false);
            if (_ctx.Data != null && _ctx.Data.Vfx != null)
            {
                if (_ctx.Data.Vfx.DiveSlamVfx != null)
                {
                    _ctx.Vfx?.PlayHandle(_ctx.Data.Vfx.DiveSlamVfx, floorImpactPos, scale: 1.75f);
                }

                if (_ctx.Data.Vfx.LightningSparksVfx != null)
                {
                    _ctx.Vfx?.PlayHandle(_ctx.Data.Vfx.LightningSparksVfx, floorImpactPos, scale: 1.50f);
                }
            }

            SpawnShockwaves(waveDmg);
            if (_ctx.CurrentStage == DeathPhase2Stage.Stage2B)
            {
                _skyBoltStrikeSfxPlayed = false;
                SpawnStage2BSkyBolts(waveDmg);
            }

            if (_ctx.Data != null)
            {
                _ctx.PlayCombatSfx(_ctx.ResolveSkillRelease(cfg, _ctx.Data.Audio.PlungeSlamSfx), _plungeTarget, AudioPriority.Critical);
                _ctx.PlayCombatSfx(_ctx.ResolveSkillHit(cfg, _ctx.Data.Audio.ShockwaveCrawlSfx), _plungeTarget, AudioPriority.High);
            }

            _ctx.CameraFollow?.Punch(Vector2.down, 0.38f, 0.24f);
            _ctx.CameraFollow?.Shake(0.36f, 0.28f);

            _phase = Phase.Recover;
            _timer = cfg != null ? cfg.GetPunishLockSeconds(_ctx.CurrentStage) : 0.55f;
        }

        private void SpawnShockwaves(int waveDmg)
        {
            if (_ctx.Pools == null)
            {
                return;
            }

            float waveY = _ctx.FloorY + 0.625f;
            Vector2 size = new Vector2(1.4f, 1.25f);
            float life = 1.6f;

            for (int dir = -1; dir <= 1; dir += 2)
            {
                EclipseBladeProjectile wave = _ctx.Pools.RentEclipseBlade();
                if (wave == null)
                {
                    continue;
                }

                wave.Activate(
                    origin: new Vector2(_plungeTarget.x + dir * 0.9f, waveY),
                    velocity: new Vector2(dir * ShockwaveSpeed, 0f),
                    hitboxSize: size,
                    lifetimeSeconds: life,
                    damage: waveDmg,
                    targetMask: _ctx.PlayerTargetMask,
                    clampToArenaXBounds: true,
                    arenaLeftX: _ctx.ArenaLeftX,
                    arenaRightX: _ctx.ArenaRightX);
                wave.SetVisualVariant(EclipseBladeVisualStyle.GroundShockwave);
            }
        }

        private void SpawnStage2BSkyBolts(int boltDmg)
        {
            if (_ctx.Pools == null)
            {
                return;
            }

            for (int i = 0; i < 2; i++)
            {
                float dir = i == 0 ? -1f : 1f;
                float x = Mathf.Clamp(_plungeTarget.x + dir * Stage2BSkyBoltOffsetX, _ctx.ArenaLeftX + 1.0f, _ctx.ArenaRightX - 1.0f);
                SkyLightningPillarEntity bolt = _ctx.Pools.RentLightningPillar();
                if (bolt == null)
                {
                    continue;
                }

                float boltTelegraph = _ctx.Data != null ? _ctx.Data.GuillotineStage2BBoltTelegraphSeconds : 0.34f;
                bolt.Activate(
                    groundBasePosition: new Vector2(x, _ctx.FloorY),
                    widthUnits: 1.6f,
                    heightUnits: 14.0f,
                    telegraphSeconds: boltTelegraph,
                    activeSeconds: 0.22f,
                    damage: boltDmg,
                    targetMask: _ctx.PlayerTargetMask,
                    rng: _ctx.Rng,
                    onStrikeBegan: _cachedSkyBoltStrikeHandler);
                _spawnedBolts[i] = bolt;
            }
        }

        private void OnSkyBoltStrikeBegan(SkyLightningPillarEntity pillar)
        {
            if (_skyBoltStrikeSfxPlayed)
            {
                return;
            }

            _skyBoltStrikeSfxPlayed = true;
            Vector2 pos = pillar != null ? pillar.GroundBasePosition : _plungeTarget;
            if (_ctx.Data != null)
            {
                _ctx.PlayCombatSfx(_ctx.Data.Audio.LightningStrikeSfxB, pos, AudioPriority.Critical);
            }

            _ctx.TriggerCombatFlash(new Color(1f, 0.82f, 0.46f), 0.18f, 0.10f);
            for (int i = 0; i < _spawnedBolts.Length; i++)
            {
                if (_spawnedBolts[i] != null && _spawnedBolts[i].IsActiveInPool)
                {
                    _ctx.Pools?.BurstVfx?.PlayGroundScorch(_spawnedBolts[i].GroundBasePosition, 1.8f, 1.35f);
                }
            }

            _ctx.CameraFollow?.Punch(Vector2.down, 0.20f, 0.15f);
            _ctx.CameraFollow?.Shake(0.24f, 0.18f);
        }
    }
}
