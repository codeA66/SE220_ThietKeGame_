using System;
using System.Threading;
using DeadCells.Core.Audio;
using DeadCells.Player;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Terminal Phase 2 defeat state hosting True Final Disintegration (Sequence F):
    /// releases all pools, dissolves Boss upward (zero corpse on FloorY), and runs
    /// Phase2TrueDefeatSequence (or test DefeatSequenceRunner).
    /// </summary>
    public sealed class P2TrueDefeatState : IDeathPhase2State
    {
        private readonly DeathPhase2Context _ctx;

        public Func<float, CancellationToken, Awaitable> WaitUnscaled { get; set; }
        public Func<float> UnscaledDeltaTimeProvider { get; set; }
        public Action<AudioClip, string, string> PlayVo { get; set; }
        public Action UnlockTrueVictoryExit { get; set; }
        public Action<bool> StopCutsceneAudioAndVo { get; set; }
        public Action ClearStrayProjectiles { get; set; }
        public Action<float, float> SetStormAmbienceLevel { get; set; }
        public Action<float> FadeOutStormAmbience { get; set; }
        public Action<float> RestoreCalmDawnAmbience { get; set; }
        public Func<bool> CanRestorePlayerHudAndControl { get; set; }

        public DeathPhase2Action ActionId => DeathPhase2Action.None;
        public bool GrantsSuperArmor => true;
        public bool PlayedWinJingle { get; private set; }
        public bool WasSkipped { get; private set; }
        public bool RestoredDawnAmbience { get; private set; }

        public P2TrueDefeatState(DeathPhase2Context ctx)
        {
            _ctx = ctx;
        }

        public void Enter()
        {
            _ctx.IsCinematicActive = true;
            _ctx.HasSuperArmor = true;
            _ctx.IsInvulnerable = true;
            _ctx.IsChargingSkill = false;
            _ctx.Pools?.ReturnAllToPool();
            _ctx.Motor?.StopImmediate();
            _ctx.SetUltiDarknessAlpha(0f);
        }

        public void Exit() { }

        public void Tick() { }

        public void FixedTick() { }

        public void OnInterrupted() { }

        public async Awaitable RunDefeatSequenceAsync(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            PlayedWinJingle = false;
            WasSkipped = false;
            RestoredDawnAmbience = false;

            var sequence = new Phase2TrueDefeatSequence();
            var settings = new Phase2TrueDefeatSequence.Settings
            {
                Phase2Controller = _ctx.Controller,
                Phase2Data = _ctx.Data,
                BossTransform = _ctx.Controller != null ? _ctx.Controller.transform : null,
                Player = _ctx.Player,
                PlayerInput = _ctx.Player != null ? _ctx.Player.GetComponent<PlayerInputReader>() : null,
                Bounds = _ctx.Bounds,
                LeftArenaWall = _ctx.ArenaWalls != null && _ctx.ArenaWalls.Length > 0 ? _ctx.ArenaWalls[0] : null,
                RightArenaWall = _ctx.ArenaWalls != null && _ctx.ArenaWalls.Length > 1 ? _ctx.ArenaWalls[1] : null,
                BossHealthBarHud = _ctx.BossHealthBarHud,
                BossTitleCanvasGroup = _ctx.BossTitleCanvasGroup,
                Letterbox = _ctx.CinematicLetterbox,
                ScreenFlashOverlay = _ctx.ScreenFlashOverlay,
                CameraFollow = _ctx.CameraFollow,
                HitStop = _ctx.HitStop,
                SkyRig = _ctx.SkyRig,
                ContactShadow = _ctx.ContactShadow,
                VfxSpawner = _ctx.Vfx,
                SfxSource = _ctx.SfxSource,
                VoSource = _ctx.VoSource,
                PlayVo = PlayVo ?? PlayDefaultVo,
                UnlockTrueVictoryExit = UnlockTrueVictoryExit,
                StopCutsceneAudioAndVo = StopCutsceneAudioAndVo,
                ClearStrayProjectiles = ClearStrayProjectiles,
                SetStormAmbienceLevel = SetStormAmbienceLevel,
                FadeOutStormAmbience = FadeOutStormAmbience,
                RestoreCalmDawnAmbience = RestoreCalmDawnAmbience,
                CanRestorePlayerHudAndControl = CanRestorePlayerHudAndControl,
                WaitUnscaled = WaitUnscaled,
                UnscaledDeltaTimeProvider = UnscaledDeltaTimeProvider
            };

            await sequence.RunAsync(settings, ct);
            RecordSequenceOutcome(sequence.PlayedWinJingle, sequence.WasSkipped, sequence.RestoredDawnAmbience);
        }

        internal void RecordSequenceOutcome(bool playedWinJingle, bool wasSkipped, bool restoredDawnAmbience = false)
        {
            PlayedWinJingle = playedWinJingle;
            WasSkipped = wasSkipped;
            RestoredDawnAmbience = restoredDawnAmbience;
        }

        private void PlayDefaultVo(AudioClip clip, string captionKey, string captionText)
        {
            if (clip != null && _ctx.VoSource != null && _ctx.VoSource.isActiveAndEnabled)
            {
                _ctx.VoSource.PlayOneShot(clip);
            }

            if (!string.IsNullOrEmpty(captionKey) && !string.IsNullOrEmpty(captionText))
            {
                AudioSettingsService.EmitCaption(captionKey, captionText, AudioBus.Vo, AudioPriority.Critical);
            }
        }
    }
}
