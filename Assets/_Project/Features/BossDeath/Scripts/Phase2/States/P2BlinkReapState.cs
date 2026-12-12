using DeadCells.Core.Audio;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// P2_03 Blink-Reap Crescent: cross-up blink +/-2.2u behind Hero with 0.30s audio chime tell,
    /// crescent cleave (4.2 x 2.4u), and Stage 2B reverse-flank Double Blink-Reap after >= 0.38s breath.
    /// </summary>
    public sealed class P2BlinkReapState : IDeathPhase2State
    {
        private enum Phase { Telegraph1, Cleave1, Breath2B, Telegraph2B, Cleave2B, Recover }

        private const float BlinkOffsetBehindHero = 2.2f;
        private const float Stage2BBreathSeconds = 0.38f;
        private const float Stage2BSecondTellSeconds = 0.34f;
        private const float Stage2BRecoverSeconds = 0.68f;
        private static readonly Color AfterimageTint = new Color(0.82f, 0.18f, 0.25f, 0.72f);

        private readonly DeathPhase2Context _ctx;

        private Phase _phase;
        private float _timer;
        private float _elapsedTelegraph;
        private float _telegraphDuration;
        private bool _chimePlayed;
        private Vector2 _blinkTarget;
        private int _cleaveDir;

        public DeathPhase2Action ActionId => DeathPhase2Action.BlinkReap;
        public bool GrantsSuperArmor => _ctx.ActiveDecision.GrantsFollowUpSuperArmor;

        public P2BlinkReapState(DeathPhase2Context ctx)
        {
            _ctx = ctx;
        }

        public void Enter()
        {
            BossDeathPhase2Data.Phase2SkillConfig cfg = _ctx.Data?.BlinkReap;
            _telegraphDuration = cfg != null ? cfg.TelegraphSeconds : 0.52f;
            _phase = Phase.Telegraph1;
            _timer = Mathf.Max(0.1f, _telegraphDuration);
            _elapsedTelegraph = 0f;
            _chimePlayed = false;

            _ctx.IsChargingSkill = true;
            _ctx.HasSuperArmor = GrantsSuperArmor;
            _ctx.Motor?.ResetForSkillCharge(zeroVelocity: true);
            _ctx.Animator?.PlayState("p2_blink_reap", _ctx.SpeedMultiplier);

            ComputeBlinkTarget(reverseSide: false);
            SpawnAfterimage(_ctx.CenterPosition);
        }

        public void Exit()
        {
            _ctx.IsChargingSkill = false;
            _ctx.HasSuperArmor = false;
        }

        public void Tick()
        {
            float dt = _ctx.Controller.CurrentTickDt;
            _timer -= dt;
            _elapsedTelegraph += dt;

            switch (_phase)
            {
                case Phase.Telegraph1:
                {
                    if (!_chimePlayed && _elapsedTelegraph >= 0.30f)
                    {
                        PlayBlinkChime();
                    }

                    if (_timer <= 0f)
                    {
                        PerformBlinkAndCleave(secondCleave: false);
                    }

                    break;
                }

                case Phase.Cleave1:
                {
                    if (_timer <= 0f)
                    {
                        if (_ctx.CurrentStage == DeathPhase2Stage.Stage2B)
                        {
                            _phase = Phase.Breath2B;
                            _timer = Stage2BBreathSeconds;
                        }
                        else
                        {
                            BossDeathPhase2Data.Phase2SkillConfig cfg = _ctx.Data?.BlinkReap;
                            _phase = Phase.Recover;
                            _timer = cfg != null ? cfg.GetPunishLockSeconds(_ctx.CurrentStage) : 0.55f;
                        }
                    }

                    break;
                }

                case Phase.Breath2B:
                {
                    if (_timer <= 0f)
                    {
                        _phase = Phase.Telegraph2B;
                        _timer = Stage2BSecondTellSeconds;
                        _elapsedTelegraph = 0f;
                        _chimePlayed = false;
                        _ctx.IsChargingSkill = true;
                        ComputeBlinkTarget(reverseSide: true);
                        PlayBlinkChime();
                    }

                    break;
                }

                case Phase.Telegraph2B:
                {
                    if (_timer <= 0f)
                    {
                        PerformBlinkAndCleave(secondCleave: true);
                    }

                    break;
                }

                case Phase.Cleave2B:
                {
                    if (_timer <= 0f)
                    {
                        _phase = Phase.Recover;
                        _timer = Stage2BRecoverSeconds;
                    }

                    break;
                }

                case Phase.Recover:
                {
                    if (_timer <= 0f)
                    {
                        _ctx.Controller.CompleteCurrentSkill(DeathPhase2SkillId.P2_03_BlinkReap, awardStormChargeAndShard: true);
                    }

                    break;
                }
            }
        }

        public void FixedTick() { }

        public void OnInterrupted()
        {
            _ctx.IsChargingSkill = false;
            _ctx.HasSuperArmor = false;
        }

        private void ComputeBlinkTarget(bool reverseSide)
        {
            int heroFacing = _ctx.HeroFacingDirection != 0 ? _ctx.HeroFacingDirection : 1;
            int sideSign = reverseSide ? heroFacing : -heroFacing;
            float x = Mathf.Clamp(_ctx.HeroCenterPosition.x + sideSign * BlinkOffsetBehindHero, _ctx.ArenaLeftX + 1.2f, _ctx.ArenaRightX - 1.2f);
            float y = Mathf.Clamp(_ctx.HeroCenterPosition.y + 0.8f, _ctx.FloorY + 1.8f, _ctx.FloorY + 6.0f);
            _blinkTarget = new Vector2(x, y);
            _cleaveDir = _ctx.HeroCenterPosition.x >= x ? 1 : -1;
        }

        private void PlayBlinkChime()
        {
            _chimePlayed = true;
            if (_ctx.Data != null)
            {
                _ctx.PlayCombatSfx(
                    _ctx.Data.Audio.BlinkChargeSfx,
                    _blinkTarget,
                    AudioPriority.Critical,
                    "sfx_boss2_blink_charge",
                    "[Chớp Ảnh chuẩn bị trảm!]");
            }
        }

        private void PerformBlinkAndCleave(bool secondCleave)
        {
            if (!_chimePlayed)
            {
                PlayBlinkChime();
            }

            SpawnAfterimage(_ctx.CenterPosition);
            _ctx.Motor?.SnapTo(_blinkTarget);
            _ctx.Motor?.SetFacing(_cleaveDir);
            _ctx.Controller.SyncTransformToMotor();
            _ctx.CameraFollow?.NotifyBossBlinkHysteresis(0.22f);
            SpawnAfterimage(_blinkTarget);

            _ctx.IsChargingSkill = false;
            BossDeathPhase2Data.Phase2SkillConfig cfg = _ctx.Data?.BlinkReap;
            int dmg = _ctx.Data != null ? _ctx.Data.GetScaledDamage(cfg, useSecondaryDamage: secondCleave) : 24;
            Vector2 boxSize = cfg != null
                ? new Vector2(cfg.HitboxWidthUnits, secondCleave ? cfg.HitboxHeightUnits + 0.2f : cfg.HitboxHeightUnits)
                : new Vector2(4.2f, 2.4f);

            Vector2 cleaveCenter = _blinkTarget + new Vector2(_cleaveDir * 1.1f, -0.1f);
            _ctx.TryDealBoxDamage(cleaveCenter, boxSize, 0f, dmg, isProjectile: false);

            if (_ctx.Data != null)
            {
                _ctx.PlayCombatSfx(_ctx.Data.Audio.BlinkSlashSfx, _blinkTarget, AudioPriority.High);
            }

            _ctx.CameraFollow?.Punch(new Vector2(_cleaveDir, 0f), 0.18f, 0.16f);
            _ctx.CameraFollow?.Shake(0.14f, 0.14f);

            _phase = secondCleave ? Phase.Cleave2B : Phase.Cleave1;
            _timer = cfg != null ? Mathf.Max(0.05f, cfg.ActiveSeconds) : 0.08f;
        }

        private void SpawnAfterimage(Vector2 pos)
        {
            EclipseAfterimageEntity afterimage = _ctx.Pools?.RentAfterimage();
            if (afterimage == null)
            {
                return;
            }

            Sprite currentSprite = _ctx.Animator?.SpriteRenderer != null ? _ctx.Animator.SpriteRenderer.sprite : null;
            bool flipX = _ctx.Motor != null && _ctx.Motor.FacingDirection < 0;
            afterimage.Activate(pos, currentSprite, flipX, AfterimageTint, fadeDurationSeconds: 0.22f);
        }
    }
}
