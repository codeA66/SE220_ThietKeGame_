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
        private readonly BlinkCue _cue;
        private bool _lowerArrows;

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
            if (_timer > 0f && (_phase == Phase.Telegraph1 || _phase == Phase.Telegraph2B))
                _cue?.Show(_ctx.CenterPosition, _blinkTarget, _cleaveDir, _elapsedTelegraph, _timer, _lowerArrows);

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
                        _ctx.Animator?.PlayState("p2_blink_load", _ctx.SpeedMultiplier);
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
            // Latch once: when cutting back through the source pose, the horizontal
            // shaft would otherwise swallow the chevrons. Keep the actual target fixed.
            _lowerArrows = reverseSide && (_blinkTarget.x - _ctx.CenterPosition.x) * _cleaveDir < 0f;
            _cue?.Show(_ctx.CenterPosition, _blinkTarget, _cleaveDir, _elapsedTelegraph, _timer, _lowerArrows);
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
                _ctx.TriggerCombatHitStop(0.055f);
            }

            if (_ctx.Data != null && _ctx.Data.Vfx.SlashesVfx != null)
            {
                _ctx.Vfx?.PlayHandle(_ctx.Data.Vfx.SlashesVfx, cleaveCenter, flipX: _cleaveDir < 0);
            }

            if (_ctx.Data != null)
            {
                AudioClip slashClip = secondCleave
                    ? _ctx.ResolveSkillHit(cfg, _ctx.Data.Audio.BlinkSlashSfx)
                    : _ctx.ResolveSkillRelease(cfg, _ctx.Data.Audio.BlinkSlashSfx);
                _ctx.PlayCombatSfx(slashClip, _blinkTarget, AudioPriority.High);
            }

            _ctx.CameraFollow?.Punch(new Vector2(_cleaveDir, 0f), 0.18f, 0.16f);
            _ctx.CameraFollow?.Shake(0.14f, 0.14f);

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

        // One reusable world-space glyph set per controller. Geometry is generated once,
        // never inside a cast; the shared white texture and shared material remain untouched.
        private sealed class BlinkCue
        {
            private readonly GameObject _root;
            private readonly SpriteRenderer[] _parts = new SpriteRenderer[10];
            private readonly Sprite _taper, _outerRing, _innerRing, _outerArrow, _innerArrow, _backedArrow;

            public BlinkCue(Transform parent, SpriteRenderer body)
            {
                _root = new GameObject("P2_BlinkCue");
                _root.SetActive(false);
                _root.transform.SetParent(parent, false);
                _taper = Shape(new Vector2[] { new(0, 0), new(0, 1), new(1, .75f), new(1, .25f) },
                    new ushort[] { 0, 1, 2, 0, 2, 3 });
                _outerRing = Ring(.22f);
                _innerRing = Ring(.36f);
                _outerArrow = Arrow(.32f, .36f);
                _innerArrow = Arrow(.21f, .56f);
                // A dark cutout behind each arrow, not a second blade across the hands.
                _backedArrow = Shape(new Vector2[]
                {
                    new(0, 1), new(.60f, 1), new(1, .5f), new(.60f, 0), new(0, 0), new(.14f, .5f)
                }, new ushort[] { 0, 1, 5, 1, 2, 5, 2, 3, 5, 3, 4, 5 });

                for (int i = 0; i < _parts.Length; i++)
                {
                    bool core = (i & 1) != 0;
                    string name = i < 2 ? "Tether" : i < 4 ? "Diamond" : "Arrow" + (i - 4) / 2;
                    var go = new GameObject(name + (core ? "Core" : "Edge")) { layer = body.gameObject.layer };
                    go.transform.SetParent(_root.transform, false);
                    var r = _parts[i] = go.AddComponent<SpriteRenderer>();
                    r.sortingLayerID = body.sortingLayerID;
                    r.sortingOrder = body.sortingOrder + (i < 2 ? 1 : 3) + (core ? 1 : 0);
                    r.sprite = i < 2 ? _taper : i < 4 ? (core ? _innerRing : _outerRing) :
                        (core ? _innerArrow : _outerArrow);
                    r.color = core ? new Color32(255, 219, 89, 255) : new Color32(88, 16, 24, 255);
                    if (i >= 4) go.transform.localScale = core ? new Vector3(.225f, .255f, 1) : new Vector3(.32f, .4f, 1);
                }
            }

            private static Sprite Shape(Vector2[] vertices, ushort[] triangles)
            {
                var sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1),
                    new Vector2(.5f, .5f), 1f, 0, SpriteMeshType.FullRect);
                sprite.OverrideGeometry(vertices, triangles);
                return sprite;
            }

            private static Sprite Ring(float r) => Shape(new Vector2[]
            {
                new(.5f, 1), new(1, .5f), new(.5f, 0), new(0, .5f),
                new(.5f, .5f + r), new(.5f + r, .5f), new(.5f, .5f - r), new(.5f - r, .5f)
            }, new ushort[] { 0, 1, 5, 0, 5, 4, 1, 2, 6, 1, 6, 5, 2, 3, 7, 2, 7, 6, 3, 0, 4, 3, 4, 7 });

            private static Sprite Arrow(float stroke, float notch) => Shape(new Vector2[]
            {
                new(0, 1), new(1, .5f), new(0, 0), new(0, stroke), new(notch, .5f), new(0, 1 - stroke)
            }, new ushort[] { 0, 1, 4, 0, 4, 5, 4, 1, 2, 4, 2, 3 });

            public void Show(Vector2 from, Vector2 target, int direction, float elapsed, float remaining, bool lowerArrows)
            {
                _root.transform.position = target;
                bool tight = remaining <= .10f;
                Vector2 delta = target - from;
                float distance = delta.magnitude;
                var axis = distance > .0001f ? delta / distance : Vector2.right;
                var rotation = Quaternion.Euler(0, 0, Mathf.Atan2(axis.y, axis.x) * Mathf.Rad2Deg);
                float radius = tight ? .37f : .46f;
                for (int i = 0; i < 2; i++)
                {
                    var rail = _parts[i];
                    bool core = i == 1;
                    // Stop at the outside of the diamond. Never fill its center on a short cross-up.
                    float length = Mathf.Max(0, distance - .40f - radius);
                    rail.enabled = length > .01f;
                    rail.transform.localPosition = -axis * (radius + length * .5f);
                    rail.transform.localRotation = rotation;
                    float width = core ? (tight ? .045f : .085f) : (tight ? .105f : .17f);
                    rail.transform.localScale = new Vector3(length, width, 1);
                    float diameter = 2 * radius - (core ? .13f : 0);
                    _parts[i + 2].transform.localScale = new Vector3(diameter, diameter, 1);
                }

                // Direction is the announced cut, not the displacement to the destination.
                for (int i = 0; i < 3; i++)
                {
                    float x = (lowerArrows ? .46f : .63f) + Mathf.Repeat(12f * elapsed + i * .43f, 1.29f);
                    var edge = _parts[4 + 2 * i];
                    var core = _parts[5 + 2 * i];
                    if (!_root.activeSelf) edge.sprite = lowerArrows ? _backedArrow : _outerArrow;
                    edge.flipX = core.flipX = direction < 0;
                    var point = new Vector3(direction * x, lowerArrows ? -.70f : 0f, 0);
                    edge.transform.localPosition = core.transform.localPosition = point;
                }
                if (!_root.activeSelf) _root.SetActive(true);
            }

            public void Hide()
            {
                if (_root != null && _root.activeSelf) _root.SetActive(false);
            }

            public void Dispose()
            {
                if (_root != null) Object.Destroy(_root);
                Object.Destroy(_taper);
                Object.Destroy(_outerRing);
                Object.Destroy(_innerRing);
                Object.Destroy(_outerArrow);
                Object.Destroy(_innerArrow);
                Object.Destroy(_backedArrow);
            }
        }
    }
}
