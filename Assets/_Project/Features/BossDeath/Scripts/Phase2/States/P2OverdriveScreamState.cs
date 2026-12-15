using DeadCells.Core.Audio;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Stage 2B Blood-Eclipse Overdrive escalation scream (&lt;= 45% HP).
    /// Grants 35% DR, Super-Armor, non-damaging 3.0u pushback, +2 Storm Charge,
    /// accelerates DeathArenaSkyRig to 2.30x, and triggers the beat-quantized music stem.
    /// </summary>
    public sealed class P2OverdriveScreamState : IDeathPhase2State
    {
        private readonly DeathPhase2Context _ctx;
        private float _remaining;

        public DeathPhase2Action ActionId => DeathPhase2Action.None;
        public bool GrantsSuperArmor => true;

        public P2OverdriveScreamState(DeathPhase2Context ctx)
        {
            _ctx = ctx;
        }

        public void Enter()
        {
            _remaining = _ctx.Data != null ? _ctx.Data.OverdriveScreamSeconds : 0.95f;
            _ctx.IsChargingSkill = false;
            _ctx.IsOverdriveScreamActive = true;
            _ctx.HasSuperArmor = true;
            _ctx.Motor?.ResetForSkillCharge(zeroVelocity: true);
            _ctx.Animator?.PlayState("p2_overdrive_scream", 1f);

            _ctx.ApplyStageVisuals(DeathPhase2Stage.Stage2B);
            if (_ctx.Data != null)
            {
                _ctx.AddStormCharge(_ctx.Data.OverdriveStormChargeBonus);
                _ctx.PushHeroHorizontallyNonDamaging(_ctx.Data.OverdrivePushbackUnits);
                _ctx.PlayCombatSfx(
                    _ctx.Data.Audio.OverdriveShiftSfx,
                    _ctx.CenterPosition,
                    AudioPriority.Critical);

                AudioClip overdriveVo = _ctx.Data.Audio.OverdriveScreamVo;
                const string captionKey = "vo_boss2_overdrive_scream";
                const string captionText = "[Lõi bão nứt vỡ] Bão này... thuộc về ta!";
                if (_ctx.PlayVo != null)
                {
                    _ctx.PlayVo(overdriveVo, captionKey, captionText);
                }
                else
                {
                    if (_ctx.VoSource != null && overdriveVo != null && _ctx.VoSource.isActiveAndEnabled)
                    {
                        _ctx.VoSource.PlayOneShot(overdriveVo);
                    }

                    AudioSettingsService.EmitCaption(
                        captionKey,
                        captionText,
                        AudioBus.Vo,
                        AudioPriority.Critical);
                }
            }

            _ctx.CameraFollow?.Shake(0.40f, 0.36f);
            _ctx.HitStop?.Slow(0.22f, 0.45f);
            _ctx.NotifyOverdriveEntered();
        }

        public void Exit()
        {
            _ctx.IsOverdriveScreamActive = false;
            _ctx.HasSuperArmor = false;
        }

        public void Tick()
        {
            _remaining -= _ctx.Controller.CurrentTickDt;
            if (_remaining <= 0f)
            {
                _ctx.Controller.CompleteNonSkillState(0.15f);
            }
        }

        public void FixedTick() { }

        public void OnInterrupted()
        {
            _ctx.IsOverdriveScreamActive = false;
            _ctx.HasSuperArmor = false;
        }
    }
}
