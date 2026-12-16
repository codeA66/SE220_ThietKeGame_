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
        private const float Ring2DelaySeconds = 0.22f;
        private const float ZoomRestoreDelaySeconds = 0.45f;

        private readonly DeathPhase2Context _ctx;
        private float _remaining;
        private float _elapsed;
        private bool _ring2Spawned;
        private bool _zoomRestored;

        public DeathPhase2Action ActionId => DeathPhase2Action.None;
        public bool GrantsSuperArmor => true;

        public P2OverdriveScreamState(DeathPhase2Context ctx)
        {
            _ctx = ctx;
        }

        public void Enter()
        {
            _remaining = _ctx.Data != null ? _ctx.Data.OverdriveScreamSeconds : 0.95f;
            _elapsed = 0f;
            _ring2Spawned = false;
            _zoomRestored = false;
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

                if (_ctx.Data.Vfx != null)
                {
                    if (_ctx.Data.Vfx.OverdriveWaveVfx != null)
                    {
                        _ctx.Vfx?.PlayHandle(_ctx.Data.Vfx.OverdriveWaveVfx, _ctx.CenterPosition, scale: 1.80f);
                    }

                    if (_ctx.Data.Vfx.LightningSparksVfx != null)
                    {
                        _ctx.Vfx?.PlayHandle(_ctx.Data.Vfx.LightningSparksVfx, _ctx.CenterPosition, scale: 1.60f);
                    }
                }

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

            _ctx.PulseCombatLights(2.6f, 2.5f, 0.85f);
            _ctx.BurstCloakEmbers(30);
            _ctx.TriggerCombatFlash(new Color(1f, 0.35f, 0.22f), 0.34f, 0.20f);
            _ctx.Pools?.BurstVfx?.PlayGroundScorch(new Vector2(_ctx.CenterPosition.x, _ctx.FloorY), 4.2f, 1.80f);
            _ctx.CameraFollow?.SetCombatOrthoMultiplier(0.90f, 0.12f);
            _ctx.CameraFollow?.Shake(0.40f, 0.36f);
            _ctx.TriggerCombatHitStop(0.075f);
            _ctx.HitStop?.Slow(0.22f, 0.45f);
            _ctx.NotifyOverdriveEntered();
        }

        public void Exit()
        {
            RestoreCameraZoomIfNeeded();
            _ctx.IsOverdriveScreamActive = false;
            _ctx.HasSuperArmor = false;
        }

        public void Tick()
        {
            float dt = _ctx.Controller.CurrentTickDt;
            _elapsed += dt;
            _remaining -= dt;

            if (!_ring2Spawned && _elapsed >= Ring2DelaySeconds)
            {
                _ring2Spawned = true;
                _ctx.BurstCloakEmbers(16);
                if (_ctx.Data != null && _ctx.Data.Vfx != null)
                {
                    if (_ctx.Data.Vfx.OverdriveWaveVfx != null)
                    {
                        _ctx.Vfx?.PlayHandle(_ctx.Data.Vfx.OverdriveWaveVfx, _ctx.CenterPosition, scale: 1.65f);
                    }

                    if (_ctx.Data.Vfx.LightningSparksVfx != null)
                    {
                        _ctx.Vfx?.PlayHandle(_ctx.Data.Vfx.LightningSparksVfx, _ctx.CenterPosition, scale: 1.45f);
                    }
                }
            }

            if (!_zoomRestored && _elapsed >= ZoomRestoreDelaySeconds)
            {
                RestoreCameraZoomIfNeeded();
            }

            if (_remaining <= 0f)
            {
                RestoreCameraZoomIfNeeded();
                _ctx.Controller.CompleteNonSkillState(0.15f);
            }
        }

        public void FixedTick() { }

        public void OnInterrupted()
        {
            RestoreCameraZoomIfNeeded();
            _ctx.IsOverdriveScreamActive = false;
            _ctx.HasSuperArmor = false;
        }

        private void RestoreCameraZoomIfNeeded()
        {
            if (_zoomRestored)
            {
                return;
            }

            _zoomRestored = true;
            _ctx.CameraFollow?.SetCombatOrthoMultiplier(1.00f, 0.35f);
        }
    }
}
