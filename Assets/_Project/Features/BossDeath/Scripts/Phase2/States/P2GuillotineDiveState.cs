using DeadCells.Core.Audio;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// P2_01 Voltaic Guillotine Dive: ascends to (heroX, FloorY + 7.6u) with plumb tell,
    /// plunges at 32 u/s, emits twin floor shockwaves (and 2 delayed sky-bolts in Stage 2B),
    /// then holds grounded melee punish window.
    /// </summary>
    public sealed class P2GuillotineDiveState : IDeathPhase2State
    {
        private enum Phase { Telegraph, Plunge, Recover }

        private const float AscendHeightOffset = 7.6f;
        private const float AscendSpeed = 8.5f;
        private const float ShockwaveSpeed = 13.5f;
        private const float Stage2BSkyBoltOffsetX = 4.5f;

        private readonly DeathPhase2Context _ctx;
        private readonly SkyLightningPillarEntity[] _spawnedBolts = new SkyLightningPillarEntity[2];

        private Phase _phase;
        private float _timer;
        private Vector2 _plungeTarget;
        private bool _impactDealt;
        private float _floorImpactCenterY;

        public DeathPhase2Action ActionId => DeathPhase2Action.GuillotineDive;
        public bool GrantsSuperArmor => _ctx.ActiveDecision.GrantsFollowUpSuperArmor;

        public P2GuillotineDiveState(DeathPhase2Context ctx)
        {
            _ctx = ctx;
        }

        public void Enter()
        {
            BossDeathPhase2Data.Phase2SkillConfig cfg = _ctx.Data?.GuillotineDive;
            float telegraph = cfg != null ? cfg.TelegraphSeconds : 0.62f;

            _phase = Phase.Telegraph;
            _timer = Mathf.Max(0.1f, telegraph);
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
            _ctx.Animator?.PlayState("p2_dive", _ctx.SpeedMultiplier);

            if (_ctx.Data != null)
            {
                _ctx.PlayCombatSfx(
                    _ctx.Data.Audio.PlungeWarnSfx,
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
            _spawnedBolts[0] = null;
            _spawnedBolts[1] = null;
        }

        public void Tick()
        {
            float dt = _ctx.Controller.CurrentTickDt;
            _timer -= dt;

            if (_phase == Phase.Telegraph)
            {
                float trackedX = Mathf.Clamp(_ctx.HeroCenterPosition.x, _ctx.ArenaLeftX + 1.2f, _ctx.ArenaRightX - 1.2f);
                _plungeTarget = new Vector2(trackedX, _floorImpactCenterY);
                if (_timer <= 0f)
                {
                    BeginPlunge();
                }

                return;
            }

            if (_phase == Phase.Plunge)
            {
                if (!_impactDealt && (_ctx.Motor == null || _ctx.Motor.HasArrived || _ctx.CenterPosition.y <= _floorImpactCenterY + 0.1f || _timer <= 0f))
                {
                    ExecuteDiveImpact();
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
            _ctx.IsChargingSkill = false;
            _ctx.Motor?.MoveLinearTo(_plungeTarget, cellsPer30HzTick, 1f);
        }

        private void ExecuteDiveImpact()
        {
            _impactDealt = true;
            _ctx.Motor?.SnapTo(_plungeTarget);

            BossDeathPhase2Data.Phase2SkillConfig cfg = _ctx.Data?.GuillotineDive;
            int diveDmg = _ctx.Data != null ? _ctx.Data.GetScaledDamage(cfg, useSecondaryDamage: false) : 28;
            int waveDmg = _ctx.Data != null ? _ctx.Data.GetScaledDamage(cfg, useSecondaryDamage: true) : 20;
            Vector2 boxSize = cfg != null ? new Vector2(cfg.HitboxWidthUnits, cfg.HitboxHeightUnits) : new Vector2(3.0f, 2.6f);

            _ctx.TryDealBoxDamage(
                new Vector2(_plungeTarget.x, _ctx.FloorY + boxSize.y * 0.5f),
                boxSize,
                0f,
                diveDmg,
                isProjectile: false);

            SpawnShockwaves(waveDmg);
            if (_ctx.CurrentStage == DeathPhase2Stage.Stage2B)
            {
                SpawnStage2BSkyBolts(waveDmg);
            }

            if (_ctx.Data != null)
            {
                _ctx.PlayCombatSfx(_ctx.Data.Audio.PlungeSlamSfx, _plungeTarget, AudioPriority.Critical);
                _ctx.PlayCombatSfx(_ctx.Data.Audio.ShockwaveCrawlSfx, _plungeTarget, AudioPriority.High);
            }

            _ctx.CameraFollow?.Punch(Vector2.down, 0.24f, 0.20f);
            _ctx.CameraFollow?.Shake(0.26f, 0.22f);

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

                bolt.Activate(
                    groundBasePosition: new Vector2(x, _ctx.FloorY),
                    widthUnits: 1.6f,
                    heightUnits: 14.0f,
                    telegraphSeconds: 0.50f,
                    activeSeconds: 0.22f,
                    damage: boltDmg,
                    targetMask: _ctx.PlayerTargetMask,
                    rng: _ctx.Rng);
                _spawnedBolts[i] = bolt;
            }
        }
    }
}
