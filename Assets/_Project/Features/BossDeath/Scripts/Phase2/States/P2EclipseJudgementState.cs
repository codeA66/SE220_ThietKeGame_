using System;
using System.Collections.Generic;
using DeadCells.Combat;
using DeadCells.Core.Audio;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// P2_ULT Eclipse Judgement: 6.20s 3-beat interactive gauntlet (50% Boss DR, 1.12x wide zoom,
    /// max 48 dmg Beat 3 collapse honoring Dodge Roll i-frames) followed by 1.60s Overheat Exhaustion (1.25x dmg taken).
    /// </summary>
    public sealed class P2EclipseJudgementState : IDeathPhase2State
    {
        private enum BeatPhase { Beat1Pillars, Beat2FloorSweep, Beat3Collapse, Overheat }

        private const float Beat2FloorBeamDurationSeconds = 0.58f;
        private const float OverheatSteamIntervalSeconds = 0.40f;
        private const int MaxOverheatSteamBursts = 4;

        private static readonly float[] Beat1SafeLanePillars = { -10.5f, -3.5f, 3.5f, 10.5f };
        private static readonly float[] Beat2PlatformBoltsX = { -5.5f, 5.5f };

        private readonly DeathPhase2Context _ctx;
        private readonly SkyLightningPillarEntity[] _activePillars = new SkyLightningPillarEntity[8];
        private readonly Action<SkyLightningPillarEntity> _cachedBeat1StrikeHandler;
        private readonly HashSet<Health> _beat2BeamHitDedup = new HashSet<Health>(4);

        private BeatPhase _beat;
        private float _timer;
        private bool _beat1StrikeSfxPlayed;
        private bool _beat2FloorHitFired;
        private float _beat2BeamRemaining;
        private bool _beat3Detonated;
        private float _overheatSteamCooldown;
        private int _overheatSteamCount;
        private EclipseSafeRingOverlay _centerRing;

        public DeathPhase2Action ActionId => DeathPhase2Action.EclipseJudgement;
        public bool GrantsSuperArmor => _beat != BeatPhase.Overheat;

        public P2EclipseJudgementState(DeathPhase2Context ctx)
        {
            _ctx = ctx;
            _cachedBeat1StrikeHandler = OnBeat1PillarStrikeBegan;
        }

        public void Enter()
        {
            _beat = BeatPhase.Beat1Pillars;
            _timer = 2.20f;
            _beat1StrikeSfxPlayed = false;
            _beat2FloorHitFired = false;
            _beat2BeamRemaining = 0f;
            _beat2BeamHitDedup.Clear();
            _beat3Detonated = false;
            _overheatSteamCooldown = 0f;
            _overheatSteamCount = 0;
            _centerRing = null;

            _ctx.IsChargingSkill = false;
            _ctx.IsUltActive = true;
            _ctx.IsOverheatVulnerable = false;
            _ctx.HasSuperArmor = true;
            // Tuned contrast veil (0.05) keeps dramatic eclipse tension while keeping crushed_shadow <= 62% post-orb & Hero/Boss readable on FloorY
            _ctx.SetUltiDarknessAlpha(0.05f);

            float wideZoom = _ctx.Data != null ? _ctx.Data.UltCombatOrthoMultiplier : 1.12f;
            if (_ctx.CameraFollow != null)
            {
                _ctx.CameraFollow.SetCombatOrthoMultiplier(wideZoom, 0.45f);
            }

            Vector2 centerHover = new Vector2(_ctx.ArenaCenterX, _ctx.FloorY + 5.2f);
            _ctx.Motor?.ResetForSkillCharge();
            _ctx.Motor?.MoveConstantTo(centerHover, 6.0f, 1f);
            _ctx.Animator?.PlayState("p2_ult_conduct", 1f);

            if (_ctx.Data != null)
            {
                BossDeathPhase2Data.Phase2SkillConfig cfg = _ctx.Data.EclipseJudgement;
                _ctx.PlayCombatSfx(
                    _ctx.ResolveSkillWarn(cfg, _ctx.Data.Audio.SupernovaChargeSfx),
                    centerHover,
                    AudioPriority.Critical,
                    "sfx_boss2_supernova_charge",
                    "[Thiên Lôi Nhật Thực sắp giáng — Tìm vùng an toàn!]");
            }

            SpawnBeat1Pillars();
        }

        public void Exit()
        {
            _ctx.IsUltActive = false;
            _ctx.IsOverheatVulnerable = false;
            _ctx.HasSuperArmor = false;
            _ctx.SetUltiDarknessAlpha(0f);
            _ctx.Pools?.FloorSweepVfx?.Hide();
            if (_ctx.CameraFollow != null)
            {
                _ctx.CameraFollow.SetCombatOrthoMultiplier(1f, 0.55f);
            }
            _beat1StrikeSfxPlayed = false;
            _beat2BeamRemaining = 0f;
            _beat2BeamHitDedup.Clear();
            _overheatSteamCooldown = 0f;
            _overheatSteamCount = 0;
            _centerRing = null;
            ClearPillarRefs();
        }

        public void Tick()
        {
            float dt = _ctx.Controller.CurrentTickDt;
            _timer -= dt;

            switch (_beat)
            {
                case BeatPhase.Beat1Pillars:
                {
                    if (_timer <= 0f)
                    {
                        BeginBeat2();
                    }

                    break;
                }

                case BeatPhase.Beat2FloorSweep:
                {
                    if (!_beat2FloorHitFired && _timer <= 2.20f - 0.80f)
                    {
                        FireBeat2FloorBeam();
                    }
                    else if (_beat2FloorHitFired && _beat2BeamRemaining > 0f)
                    {
                        TickBeat2FloorBeamDamage();
                        _beat2BeamRemaining -= dt;
                    }

                    if (_timer <= 0f)
                    {
                        BeginBeat3();
                    }

                    break;
                }

                case BeatPhase.Beat3Collapse:
                {
                    if (!_beat3Detonated && _timer <= 1.80f - 0.85f)
                    {
                        DetonateBeat3Collapse();
                    }

                    if (_timer <= 0f)
                    {
                        BeginOverheat();
                    }

                    break;
                }

                case BeatPhase.Overheat:
                {
                    if (_overheatSteamCount < MaxOverheatSteamBursts)
                    {
                        _overheatSteamCooldown -= dt;
                        if (_overheatSteamCooldown <= 0f)
                        {
                            _overheatSteamCooldown += OverheatSteamIntervalSeconds;
                            SpawnOverheatSteamBurst();
                        }
                    }

                    if (_timer <= 0f)
                    {
                        _ctx.Controller.CompleteCurrentSkill(
                            DeathPhase2SkillId.P2_ULT_EclipseJudgement,
                            awardStormChargeAndShard: false);
                    }

                    break;
                }
            }
        }

        public void FixedTick() { }

        public void OnInterrupted()
        {
            _ctx.IsUltActive = false;
            _ctx.IsOverheatVulnerable = false;
            _ctx.HasSuperArmor = false;
            _ctx.SetUltiDarknessAlpha(0f);
            _ctx.Pools?.FloorSweepVfx?.Hide();
            if (_ctx.CameraFollow != null)
            {
                _ctx.CameraFollow.SetCombatOrthoMultiplier(1f, 0f);
            }

            if (_centerRing != null && _centerRing.IsActiveInPool)
            {
                _centerRing.ReturnToPool();
            }

            _beat1StrikeSfxPlayed = false;
            _beat2BeamRemaining = 0f;
            _beat2BeamHitDedup.Clear();
            _overheatSteamCooldown = 0f;
            _overheatSteamCount = 0;
            _centerRing = null;

            for (int i = 0; i < _activePillars.Length; i++)
            {
                if (_activePillars[i] != null && _activePillars[i].IsActiveInPool)
                {
                    _activePillars[i].ReturnToPool();
                }

                _activePillars[i] = null;
            }
        }

        private void SpawnBeat1Pillars()
        {
            if (_ctx.Pools == null)
            {
                return;
            }

            BossDeathPhase2Data.Phase2SkillConfig cfg = _ctx.Data?.EclipseJudgement;
            int dmg = _ctx.Data != null ? _ctx.Data.GetScaledDamage(cfg, useSecondaryDamage: true) : 24;
            float centerX = _ctx.ArenaCenterX;

            for (int i = 0; i < Beat1SafeLanePillars.Length; i++)
            {
                SkyLightningPillarEntity pillar = _ctx.Pools.RentLightningPillar();
                if (pillar == null)
                {
                    continue;
                }

                float x = Mathf.Clamp(centerX + Beat1SafeLanePillars[i], _ctx.ArenaLeftX + 1.0f, _ctx.ArenaRightX - 1.0f);
                pillar.Activate(
                    groundBasePosition: new Vector2(x, _ctx.FloorY),
                    widthUnits: 2.0f,
                    heightUnits: 15.0f,
                    telegraphSeconds: 0.75f,
                    activeSeconds: 0.25f,
                    damage: dmg,
                    targetMask: _ctx.PlayerTargetMask,
                    rng: _ctx.Rng,
                    onStrikeBegan: _cachedBeat1StrikeHandler);
                _activePillars[i] = pillar;
            }
        }

        private void OnBeat1PillarStrikeBegan(SkyLightningPillarEntity pillar)
        {
            if (_beat1StrikeSfxPlayed)
            {
                return;
            }

            _beat1StrikeSfxPlayed = true;
            if (_ctx.Data != null)
            {
                Vector2 pos = pillar != null ? pillar.GroundBasePosition : _ctx.CenterPosition;
                _ctx.PlayCombatSfx(_ctx.Data.Audio.LightningStrikeSfxA, pos, AudioPriority.Critical);
            }

            _ctx.CameraFollow?.Shake(0.22f, 0.20f);
        }

        private void BeginBeat2()
        {
            _beat = BeatPhase.Beat2FloorSweep;
            _timer = 2.20f;
            _beat2FloorHitFired = false;
            _beat2BeamRemaining = 0f;
            _beat2BeamHitDedup.Clear();

            if (_ctx.Pools != null)
            {
                BossDeathPhase2Data.Phase2SkillConfig cfg = _ctx.Data?.EclipseJudgement;
                int dmg = _ctx.Data != null ? _ctx.Data.GetScaledDamage(cfg, useSecondaryDamage: true) : 24;
                float centerX = _ctx.ArenaCenterX;

                for (int i = 0; i < Beat2PlatformBoltsX.Length; i++)
                {
                    SkyLightningPillarEntity bolt = _ctx.Pools.RentLightningPillar();
                    if (bolt == null)
                    {
                        continue;
                    }

                    bolt.Activate(
                        groundBasePosition: new Vector2(centerX + Beat2PlatformBoltsX[i], _ctx.FloorY + 3.75f),
                        widthUnits: 1.8f,
                        heightUnits: 11.25f,
                        telegraphSeconds: 0.80f,
                        activeSeconds: 0.25f,
                        damage: dmg,
                        targetMask: _ctx.PlayerTargetMask,
                        rng: _ctx.Rng);
                    _activePillars[4 + i] = bolt;
                }

                // Ground-skimming telegraph charge across FloorY..FloorY+2.5u matching exact 0.80s Beat 2 sweep windup
                _ctx.Pools.FloorSweepVfx?.BeginTelegraph(
                    _ctx.ArenaLeftX,
                    _ctx.ArenaRightX,
                    _ctx.FloorY,
                    height: 2.5f,
                    durationSeconds: 0.80f);
            }

            if (_ctx.Data != null)
            {
                _ctx.PlayCombatSfx(_ctx.Data.Audio.LightningWarnSfx, _ctx.CenterPosition, AudioPriority.High);
            }
        }

        private void FireBeat2FloorBeam()
        {
            _beat2FloorHitFired = true;
            _beat2BeamRemaining = Beat2FloorBeamDurationSeconds;
            _beat2BeamHitDedup.Clear();
            BossDeathPhase2Data.Phase2SkillConfig cfg = _ctx.Data?.EclipseJudgement;

            TickBeat2FloorBeamDamage();

            _ctx.Pools?.FloorSweepVfx?.FireSweep(
                _ctx.ArenaLeftX,
                _ctx.ArenaRightX,
                _ctx.FloorY,
                height: 2.5f,
                durationSeconds: Beat2FloorBeamDurationSeconds);

            if (_ctx.Data != null)
            {
                _ctx.PlayCombatSfx(
                    _ctx.ResolveSkillHit(cfg, _ctx.Data.Audio.LightningStrikeSfxB),
                    _ctx.CenterPosition,
                    AudioPriority.Critical);
            }

            _ctx.CameraFollow?.Shake(0.24f, 0.22f);
        }

        private void TickBeat2FloorBeamDamage()
        {
            BossDeathPhase2Data.Phase2SkillConfig cfg = _ctx.Data?.EclipseJudgement;
            int dmg = _ctx.Data != null ? _ctx.Data.GetScaledDamage(cfg, useSecondaryDamage: true) : 24;
            float arenaWidth = Mathf.Max(4f, _ctx.ArenaRightX - _ctx.ArenaLeftX);

            _ctx.TryDealBoxDamage(
                new Vector2(_ctx.ArenaCenterX, _ctx.FloorY + 1.25f),
                new Vector2(arenaWidth, 2.5f),
                0f,
                dmg,
                isProjectile: false,
                persistentHitDedup: _beat2BeamHitDedup);
        }

        private void BeginBeat3()
        {
            _beat = BeatPhase.Beat3Collapse;
            _timer = 1.80f;
            _beat2BeamRemaining = 0f;
            _beat2BeamHitDedup.Clear();
            _beat3Detonated = false;

            BossDeathPhase2Data.Phase2SkillConfig cfg = _ctx.Data?.EclipseJudgement;
            float collapseRadius = cfg != null && cfg.HitboxRadiusUnits > 0f ? cfg.HitboxRadiusUnits : 6.5f;
            Vector2 center = new Vector2(_ctx.ArenaCenterX, _ctx.FloorY + 1.5f);

            _centerRing = _ctx.Pools?.RentSafeRing();
            _centerRing?.Activate(
                center: center,
                radiusUnits: collapseRadius,
                durationSeconds: 0.92f,
                ringColor: new Color(0.88f, 0.16f, 0.17f, 0.90f),
                showDangerFill: true);
            _centerRing?.SetGroundY(_ctx.FloorY);

            if (_ctx.Data != null)
            {
                _ctx.PlayCombatSfx(_ctx.Data.Audio.LightningWarnSfx, center, AudioPriority.Critical);
            }
        }

        private void DetonateBeat3Collapse()
        {
            _beat3Detonated = true;
            BossDeathPhase2Data.Phase2SkillConfig cfg = _ctx.Data?.EclipseJudgement;
            float collapseRadius = cfg != null && cfg.HitboxRadiusUnits > 0f ? cfg.HitboxRadiusUnits : 6.5f;
            int rawMaxDmg = _ctx.Data != null ? _ctx.Data.GetScaledDamage(cfg, useSecondaryDamage: false) : 48;
            int cappedDmg = _ctx.Data != null ? Mathf.Min(rawMaxDmg, _ctx.Data.UltMaxSingleHitDamage) : Mathf.Min(rawMaxDmg, 48);
            Vector2 center = new Vector2(_ctx.ArenaCenterX, _ctx.FloorY + 1.5f);

            _ctx.TryDealCircleDamage(center, collapseRadius, cappedDmg, isProjectile: false);
            _ctx.TriggerCombatHitStop(0.080f);
            _centerRing?.TriggerCollapseBurst(0.55f);
            _ctx.Pools?.BurstVfx?.PlayDiveImpactBurst(
                new Vector2(_ctx.ArenaCenterX, _ctx.FloorY),
                impactWidth: collapseRadius * 0.90f);
            if (_ctx.Data != null)
            {
                if (_ctx.Data.Vfx.TrueShatterVfx != null)
                {
                    _ctx.Vfx?.PlayHandle(_ctx.Data.Vfx.TrueShatterVfx, center);
                }

                _ctx.PlayCombatSfx(
                    _ctx.ResolveSkillRelease(cfg, _ctx.Data.Audio.SupernovaReleaseSfx),
                    center,
                    AudioPriority.Critical);
            }

            _ctx.CameraFollow?.Shake(0.36f, 0.30f);
        }

        private void BeginOverheat()
        {
            _beat = BeatPhase.Overheat;
            _timer = _ctx.Data != null ? Mathf.Max(0.25f, _ctx.Data.OverheatDurationSeconds) : 1.60f;
            _beat2BeamRemaining = 0f;
            _beat2BeamHitDedup.Clear();
            _overheatSteamCount = 0;
            _overheatSteamCooldown = OverheatSteamIntervalSeconds;
            _ctx.IsUltActive = false;
            _ctx.HasSuperArmor = false;
            _ctx.IsOverheatVulnerable = true;
            _ctx.SetUltiDarknessAlpha(0f);
            _ctx.Pools?.FloorSweepVfx?.Hide();
            if (_ctx.CameraFollow != null)
            {
                _ctx.CameraFollow.SetCombatOrthoMultiplier(1f, 0.55f);
            }

            _ctx.Motor?.MoveConstantTo(new Vector2(_ctx.ArenaCenterX, _ctx.FloorY + 1.5f), 5.0f, 1f);
            _ctx.Animator?.PlayState("p2_ult_overheat", 1f);

            if (_ctx.Data != null)
            {
                _ctx.PlayCombatSfx(
                    _ctx.Data.Audio.InterruptStaggerSfx,
                    _ctx.CenterPosition,
                    AudioPriority.High,
                    "sfx_boss2_overheat",
                    "[Lôi Thực quá tải — Cơ hội phản công!]");
            }

            SpawnOverheatSteamBurst();
        }

        private void SpawnOverheatSteamBurst()
        {
            if (_overheatSteamCount >= MaxOverheatSteamBursts)
            {
                return;
            }

            _overheatSteamCount++;
            if (_ctx.Data != null && _ctx.Data.Vfx.DissolveAshVfx != null)
            {
                _ctx.Vfx?.PlayHandle(_ctx.Data.Vfx.DissolveAshVfx, _ctx.CenterPosition + new Vector2(0f, 0.45f));
            }
        }

        private void ClearPillarRefs()
        {
            for (int i = 0; i < _activePillars.Length; i++)
            {
                _activePillars[i] = null;
            }
        }
    }
}
