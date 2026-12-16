using DeadCells.Core.Audio;
using DeadCells.VFX;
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
        private readonly BlinkCue _cue;

        private readonly DeathPhase2Context _ctx;

        private Phase _phase;
        private float _timer;
        private float _elapsedTelegraph;
        private float _telegraphDuration;
        private bool _chimePlayed;
        private Vector2 _blinkTarget;
        private int _cleaveDir;

#if UNITY_EDITOR
        internal P2PreviewPose PreviewPose
        {
            get
            {
                bool second = _phase == Phase.Telegraph2B || _phase == Phase.Cleave2B ||
                    (_phase == Phase.Recover && _ctx.CurrentStage == DeathPhase2Stage.Stage2B);
                var key = P2PreviewKey.Recover;
                if (_phase == Phase.Telegraph1 || _phase == Phase.Telegraph2B)
                    key = _timer <= 0.10f ? P2PreviewKey.Commit : P2PreviewKey.Tell;
                else if (_phase == Phase.Cleave1 || _phase == Phase.Cleave2B)
                    key = P2PreviewKey.Active;
                return new P2PreviewPose(key, _blinkTarget, _cleaveDir, _timer, second ? 2 : 1, _chimePlayed);
            }
        }
#endif

        public DeathPhase2Action ActionId => DeathPhase2Action.BlinkReap;
        public bool GrantsSuperArmor => _ctx.ActiveDecision.GrantsFollowUpSuperArmor;

        public P2BlinkReapState(DeathPhase2Context ctx)
        {
            _ctx = ctx;
            if (Application.isPlaying && ctx.Controller != null && ctx.Animator?.SpriteRenderer != null)
                _cue = new BlinkCue(ctx.Controller.transform, ctx.Animator.SpriteRenderer);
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
            _ctx.Animator?.PlayState("p2_blink_load", _ctx.SpeedMultiplier);

            ComputeBlinkTarget(reverseSide: false);
            SpawnAfterimage(.10f);
            _ctx.PulseCombatLights(1.9f, 1.8f, 0.28f);
            _ctx.BurstCloakEmbers(12);
        }

        public void Exit()
        {
            ClearPresentation();
            _ctx.IsChargingSkill = false;
            _ctx.HasSuperArmor = false;
        }

        public void Tick()
        {
            float dt = _ctx.Controller.CurrentTickDt;
            _timer -= dt;
            _elapsedTelegraph += dt;
            _cue?.Tick(dt);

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
                            _timer = _ctx.Data != null ? _ctx.Data.BlinkReapStage2BFollowUpBreathSeconds : 0.22f;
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
                        _timer = _ctx.Data != null ? _ctx.Data.BlinkReapStage2BFollowUpTelegraphSeconds : 0.26f;
                        _elapsedTelegraph = 0f;
                        _chimePlayed = false;
                        _ctx.IsChargingSkill = true;
                        _ctx.Animator?.PlayState("p2_blink_load", _ctx.SpeedMultiplier);
                        ComputeBlinkTarget(reverseSide: true);
                        PlayBlinkChime();
                        _ctx.PulseCombatLights(2.0f, 1.9f, 0.26f);
                        _ctx.BurstCloakEmbers(12);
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
                        _timer = _ctx.Data != null ? _ctx.Data.BlinkReapStage2BChainPunishSeconds : 0.42f;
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
            ClearPresentation();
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
                BossDeathPhase2Data.Phase2SkillConfig cfg = _ctx.Data.BlinkReap;
                _ctx.PlayCombatSfx(
                    _ctx.ResolveSkillWarn(cfg, _ctx.Data.Audio.BlinkChargeSfx),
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

            _cue?.Hide();
            var departure = SpawnAfterimage(.18f);
            _ctx.Motor?.SnapTo(_blinkTarget);
            _ctx.Motor?.SetFacing(_cleaveDir);
            _ctx.Controller.SyncTransformToMotor();
            // The pool is a child of the moving boss. Correct the departure in this same tick.
            if (departure != null) departure.PinBlinkAnchor();
            _ctx.CameraFollow?.NotifyBossBlinkHysteresis(0.22f, 1.8f);
            SpawnAfterimage(.055f);

            // Diegetic arrival void tear + crimson light flash + spark burst right on blink-in!
            _cue?.PlayArrival(_blinkTarget);
            _ctx.PulseCombatLights(2.3f, 2.1f, 0.35f);
            _ctx.BurstCloakEmbers(20);
            _ctx.TriggerCombatFlash(new Color(0.96f, 0.22f, 0.30f), 0.20f, 0.10f);
            _ctx.Pools?.BurstVfx?.PlayBurst(
                _blinkTarget,
                new Vector2(_cleaveDir, 0f),
                new Color(1.0f, 0.94f, 0.78f, 0.96f),
                new Color(0.90f, 0.18f, 0.28f, 0.90f),
                radius: 1.55f,
                duration: 0.20f,
                spreadDeg: 135f,
                aspectY: 0.95f);

            _ctx.IsChargingSkill = false;
            _ctx.Animator?.PlayState("p2_blink_reap", _ctx.SpeedMultiplier);
            BossDeathPhase2Data.Phase2SkillConfig cfg = _ctx.Data?.BlinkReap;
            int dmg = _ctx.Data != null ? _ctx.Data.GetScaledDamage(cfg, useSecondaryDamage: secondCleave) : 24;
            Vector2 boxSize = cfg != null
                ? new Vector2(cfg.HitboxWidthUnits, secondCleave ? cfg.HitboxHeightUnits + 0.2f : cfg.HitboxHeightUnits)
                : new Vector2(4.2f, 2.4f);

            Vector2 cleaveCenter = _blinkTarget + new Vector2(_cleaveDir * 1.1f, -0.1f);
            if (_ctx.TryDealBoxDamage(cleaveCenter, boxSize, 0f, dmg, isProjectile: false))
            {
                _ctx.TriggerCombatHitStop(0.045f);
            }

            if (_ctx.Data != null && _ctx.Data.Vfx != null)
            {
                VfxDefinition cleaveDef = _ctx.Data.Vfx.CrossSlashVfx != null
                    ? _ctx.Data.Vfx.CrossSlashVfx
                    : _ctx.Data.Vfx.SlashesVfx;
                if (cleaveDef != null)
                {
                    _ctx.Vfx?.PlayHandle(cleaveDef, cleaveCenter, flipX: _cleaveDir < 0, scale: 1.65f);
                }

                if (_ctx.Data.Vfx.LightningSparksVfx != null)
                {
                    _ctx.Vfx?.PlayHandle(_ctx.Data.Vfx.LightningSparksVfx, _blinkTarget, flipX: _cleaveDir < 0, scale: 1.40f);
                }
            }

            if (_ctx.Data != null)
            {
                AudioClip slashClip = secondCleave
                    ? _ctx.ResolveSkillHit(cfg, _ctx.Data.Audio.BlinkSlashSfx)
                    : _ctx.ResolveSkillRelease(cfg, _ctx.Data.Audio.BlinkSlashSfx);
                _ctx.PlayCombatSfx(slashClip, _blinkTarget, AudioPriority.High);
            }

            _ctx.CameraFollow?.Punch(new Vector2(_cleaveDir, 0f), 0.26f, 0.18f);
            _ctx.CameraFollow?.Shake(0.24f, 0.18f);

            _phase = secondCleave ? Phase.Cleave2B : Phase.Cleave1;
            _timer = cfg != null ? Mathf.Max(0.05f, cfg.ActiveSeconds) : 0.08f;
        }

        private EclipseAfterimageEntity SpawnAfterimage(float alpha)
        {
            var ghost = _ctx.Pools?.RentAfterimage();
            if (ghost == null) return null;
            var body = _ctx.Animator?.SpriteRenderer;
            var anchor = body != null ? body.transform.position : (Vector3)_ctx.CenterPosition;
            bool flipX = _ctx.Motor != null && _ctx.Motor.FacingDirection < 0;
            ghost.ActivateBlink(anchor, body != null ? body.sprite : null, flipX, new Color(.82f, .18f, .25f, alpha));
            return ghost;
        }

        internal void ClearPresentation()
        {
            _cue?.Hide();
            var live = _ctx.Pools?.ActiveAfterimages;
            if (live == null) return;
            for (int i = live.Count - 1; i >= 0; i--)
                if (live[i] != null && live[i].IsBlink) live[i].ReturnToPool();
        }

        internal void DisposePresentation()
        {
            ClearPresentation();
            _cue?.Dispose();
        }

        // Sleek diegetic arrival void tear & spark glint on blink-in (zero painted tether, diamond, or arrows).
        private sealed class BlinkCue
        {
            private const float ArrivalTearDurationSeconds = 0.18f;

            private readonly GameObject _root;
            private readonly SpriteRenderer _voidTearSlit;
            private readonly SpriteRenderer _arrivalGlint;
            private readonly Sprite _slitSprite;
            private Vector3 _anchorPos;
            private float _elapsed;
            private bool _playing;

            public BlinkCue(Transform parent, SpriteRenderer body)
            {
                _root = new GameObject("P2_BlinkCue");
                _root.SetActive(false);
                _root.transform.SetParent(parent, false);
                _slitSprite = BuildPixelVoidSlit();

                var slitGo = new GameObject("VoidTearSlit") { layer = body.gameObject.layer };
                slitGo.transform.SetParent(_root.transform, false);
                _voidTearSlit = slitGo.AddComponent<SpriteRenderer>();
                _voidTearSlit.sortingLayerID = body.sortingLayerID;
                _voidTearSlit.sortingOrder = body.sortingOrder + 2;
                _voidTearSlit.sprite = _slitSprite;
                _voidTearSlit.color = new Color(0.86f, 0.14f, 0.24f, 0.94f);

                var glintGo = new GameObject("ArrivalSparkGlint") { layer = body.gameObject.layer };
                glintGo.transform.SetParent(_root.transform, false);
                _arrivalGlint = glintGo.AddComponent<SpriteRenderer>();
                _arrivalGlint.sortingLayerID = body.sortingLayerID;
                _arrivalGlint.sortingOrder = body.sortingOrder + 3;
                _arrivalGlint.sprite = Phase2VfxProceduralSprites.TelegraphStarburst;
                _arrivalGlint.color = new Color(1.0f, 0.94f, 0.72f, 0.96f);
            }

            private static Sprite BuildPixelVoidSlit()
            {
                const int w = 16;
                const int h = 32;
                var pixels = new Color32[w * h];
                float cx = (w - 1) * 0.5f;
                float cy = (h - 1) * 0.5f;
                for (int y = 0; y < h; y++)
                {
                    float ny = Mathf.Abs((y - cy) / cy);
                    float halfWidth = (1f - ny * ny) * 3.4f;
                    for (int x = 0; x < w; x++)
                    {
                        float dx = Mathf.Abs(x - cx);
                        bool inside = dx <= halfWidth;
                        pixels[y * w + x] = inside ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
                    }
                }

                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
                {
                    name = "P2_BlinkVoidSlit",
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave
                };
                tex.SetPixels32(pixels);
                tex.Apply(false, true);
                var sprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 32f, 0, SpriteMeshType.FullRect);
                sprite.name = "P2_BlinkVoidSlit_Spr";
                sprite.hideFlags = HideFlags.HideAndDontSave;
                return sprite;
            }

            public void PlayArrival(Vector2 worldPos)
            {
                if (_root == null) return;
                _anchorPos = new Vector3(worldPos.x, worldPos.y, 0f);
                _elapsed = 0f;
                _playing = true;
                _root.transform.position = _anchorPos;
                ApplyArrivalFrame(0f);
                if (!_root.activeSelf) _root.SetActive(true);
            }

            public void Tick(float dt)
            {
                if (!_playing || _root == null || dt <= 0f) return;
                _elapsed += dt;
                float t = _elapsed / ArrivalTearDurationSeconds;
                if (t >= 1f)
                {
                    Hide();
                    return;
                }

                _root.transform.position = _anchorPos;
                ApplyArrivalFrame(t);
            }

            private void ApplyArrivalFrame(float t)
            {
                float decay = (1f - t) * (1f - t);
                float glare = Mathf.Lerp(0.50f, 1f, Mathf.Clamp01(BossScreenFlashOverlay.ReducedFlashScale));
                if (_voidTearSlit != null)
                {
                    float sx = Mathf.Lerp(1.65f, 0.25f, t);
                    float sy = Mathf.Lerp(2.15f, 2.75f, t);
                    _voidTearSlit.transform.localScale = new Vector3(sx, sy, 1f);
                    _voidTearSlit.color = new Color(0.88f, 0.14f, 0.24f, 0.92f * decay * glare);
                }

                if (_arrivalGlint != null)
                {
                    float gs = Mathf.Lerp(0.95f, 1.70f, 1f - decay);
                    _arrivalGlint.transform.localScale = new Vector3(gs, gs, 1f);
                    _arrivalGlint.color = new Color(1.0f, 0.94f, 0.72f, 0.96f * decay * glare);
                }
            }

            public void Hide()
            {
                _playing = false;
                _elapsed = 0f;
                if (_root != null && _root.activeSelf) _root.SetActive(false);
            }

            public void Dispose()
            {
                _playing = false;
                if (_root != null) Object.Destroy(_root);
                if (_slitSprite != null)
                {
                    Texture2D tex = _slitSprite.texture;
                    Object.Destroy(_slitSprite);
                    if (tex != null) Object.Destroy(tex);
                }
            }
        }
    }
}
