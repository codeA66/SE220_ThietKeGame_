using System;
using System.Collections.Generic;
using System.Threading;
using DeadCells.CameraSystem;
using DeadCells.Combat;
using DeadCells.Core.Audio;
using DeadCells.Core.StateMachine;
using DeadCells.Player;
using DeadCells.RunFlow;
using DeadCells.VFX;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Rendering.Universal;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Encounter Phase 2 controller for Boss Death ("DEATH, STORM-CROWNED" / "Tử Thần — Lôi Thực").
    /// Implements IBossPhase and IBossDefeatSequenceInfo, orchestrates the 11-state Phase 2 FSM,
    /// deterministic DeathPhase2AiDirector, zero-GC BossSubEntityPools, 0f hit i-frames,
    /// Stage 2B Overdrive escalation, 3-beat interactive P2_ULT Eclipse Judgement,
    /// 10s Stun Diminishing Returns, and single-fire lethal interception.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Health))]
    public sealed class DeathPhase2Controller : MonoBehaviour, IBossPhase, IBossDefeatSequenceInfo
    {
        private const float HitImpactSfxCooldownSeconds = 0.045f;
        private const float HitImpactPitchMin = 0.95f;
        private const float HitImpactPitchMax = 1.05f;
        private const float VisualHoverBobSpeed2A = 2.65f;
        private const float VisualHoverBobSpeed2B = 3.25f;
        private const float VisualHoverBobAmp2A = 0.13f;
        private const float VisualHoverBobAmp2B = 0.16f;
        private const float VisualMaxBankAngleDeg = 9.5f;
        private const float VisualBankVelocityFactor = 0.85f;
        private const float VisualTeleportSnapDistanceSq = 4.0f;
        private const float CoreLightHeartbeatHz2A = 1.5f;
        private const float CoreLightHeartbeatHz2B = 2.4f;
        private const float CoreLightOverheatHz = 1.8f;
        private static readonly Color CoreLightOverheatColor = new Color32(255, 242, 204, 255); // #FFF2CC

        [Header("Configuration & Scene References")]
        [SerializeField] private BossDeathPhase2Data _data;
        [SerializeField] private Health _health;
        [SerializeField] private Animator _visualAnimator;
        [SerializeField] private SpriteRenderer _visualRenderer;
        [SerializeField] private BoxCollider2D _hurtboxCollider;
        [SerializeField] private DeathArenaBounds _bounds;
        [SerializeField] private PlayerController _player;
        [SerializeField] private VfxSpawner _vfx;
        [SerializeField] private HitStop _hitStop;
        [SerializeField] private CameraFollow2D _cameraFollow;
        [SerializeField] private AudioSource _sfxSource;
        [SerializeField] private AudioSource _voSource;

        [Header("UI, Lighting, Rig & Sub-Entity Prefabs")]
        [SerializeField] private BossHealthBarHud _bossHealthBarHud;
        [SerializeField] private BossScreenFlashOverlay _screenFlashOverlay;
        [SerializeField] private CanvasGroup _ultiDarkness;
        [SerializeField] private SpriteRenderer _ultiDarknessBackdrop;
        [SerializeField] private CanvasGroup _ultiEdgeVignette;
        [SerializeField] private DeathArenaSkyRig _skyRig;
        [SerializeField] private Light2D _bossRimLight;
        [SerializeField] private Light2D _bossCoreLight;
        [SerializeField] private ParticleSystem _cloakEmbers;
        [SerializeField] private BossCinematicLetterboxOverlay _cinematicLetterbox;
        [SerializeField] private DeathDefeatLightningFx _defeatLightningFx;
        [SerializeField] private BossArenaContactShadow _contactShadow;
        [SerializeField] private DeathArenaWall[] _arenaWalls = Array.Empty<DeathArenaWall>();
        [SerializeField] private Collider2D _bossDoor;
        [SerializeField] private RunSession _runSession;
        [SerializeField] private LayerMask _playerTargetMask = 1 << DeathPhase2Context.DefaultPlayerLayer;
        [SerializeField] private StormShardEntity _stormShardPrefab;
        [SerializeField] private SkyLightningPillarEntity _lightningPillarPrefab;
        [SerializeField] private EclipseBladeProjectile _eclipseBladePrefab;
        [SerializeField] private EclipseAfterimageEntity _afterimagePrefab;
        [SerializeField] private EclipseSafeRingOverlay _safeRingPrefab;

        private readonly StateMachine _fsm = new StateMachine();
        private readonly Dictionary<DeathPhase2Action, IDeathPhase2State> _actionStates =
            new Dictionary<DeathPhase2Action, IDeathPhase2State>(8);

        private IGameRandom _rng;
        private bool _initialized;
        private bool _combatActive;
        private bool _phaseCompletedRaised;
        private bool _pendingPhaseCompleted;
        private float _lastHitImpactSfxTime = float.NegativeInfinity;
        private AudioSource _hitImpactSfxSource;

        // Presentation-only visual motion polish (strictly on Visual child, never mutates Motor/Hitbox/Root!)
        private Transform _visualTransform;
        private Vector3 _visualBaseLocalPos;
        private Quaternion _visualBaseLocalRot = Quaternion.identity;
        private Vector3 _visualBaseLocalScale = Vector3.one;
        private bool _hasVisualBaseTransform;
        private Vector2 _prevMotorPos;
        private Vector2 _curMotorPos;
        private Vector2 _smoothedVisualVelocity;
        private float _prevVisualSpeed;
        private float _visualHoverPhase;
        private float _visualBreathPhase;
        private float _coreLightHeartbeatPhase;
        private float _visualScaleX = 1f;
        private float _visualScaleY = 1f;
        private float _currentVisualBobOffsetY;
        private float _currentVisualBankAngleDeg;
        private bool _wasChargingSkill;

        public Func<float> Clock { get; set; }
        public Func<CancellationToken, Awaitable> DefeatSequenceRunner { get; set; }
        public bool AutoStepInUnityLifecycle { get; set; } = true;

        public DeathPhase2Context Context { get; private set; }
        public P2DormantState DormantState { get; private set; }
        public P2ActionSelectState ActionSelectState { get; private set; }
        public P2OverdriveScreamState OverdriveScreamState { get; private set; }
        public P2StunnedState StunnedState { get; private set; }
        public P2GuillotineDiveState GuillotineDiveState { get; private set; }
        public P2SpireLatticeState SpireLatticeState { get; private set; }
        public P2BlinkReapState BlinkReapState { get; private set; }
        public P2CrossRendState CrossRendState { get; private set; }
        public P2VoltaicLanceState VoltaicLanceState { get; private set; }
        public P2EclipseJudgementState EclipseJudgementState { get; private set; }
        public P2TrueDefeatState TrueDefeatState { get; private set; }

        public IState ActiveState => _fsm.Current;
        public DeathPhase2Action CurrentAction { get; private set; } = DeathPhase2Action.None;
        public DeathPhase2Action ForcedAction { get; private set; } = DeathPhase2Action.None;
        public DeathPhase2Action LastDispatchedAction { get; private set; } = DeathPhase2Action.None;
        public float CurrentTickDt { get; private set; }
        public float CurrentFixedDt { get; private set; }
        public bool IsCombatActive => _combatActive;
        public bool IsPhaseCompleted => _phaseCompletedRaised;
        public bool HasSuperArmor =>
            (Context != null && Context.HasSuperArmor) ||
            (_fsm.Current is IDeathPhase2State p2State && p2State.GrantsSuperArmor);
        public int HitImpactSfxPlayCount { get; private set; }
        public float LastHitImpactSfxPitch { get; private set; } = 1f;
        public float CurrentVisualBobOffsetY => _currentVisualBobOffsetY;
        public float CurrentVisualBankAngleDeg => _currentVisualBankAngleDeg;
        public Vector2 CurrentVisualSquashScale => new Vector2(_visualScaleX, _visualScaleY);

        public string PhaseId => _data != null ? _data.PhaseId : "death-phase-2";
        public string DisplayName => _data != null ? _data.DisplayName : "DEATH, STORM-CROWNED";
        public Health Health => _health;
        public bool PlayedWinJingle => TrueDefeatState?.PlayedWinJingle ?? false;
        public bool WasSkipped => TrueDefeatState?.WasSkipped ?? false;
        public float Now => Clock != null ? Clock() : Time.time;

        public event Action<IBossPhase> PhaseCompleted;
        public event Action<DeathPhase2Action> ActionSelected;

        private void Awake()
        {
            if (_data != null && !_initialized)
            {
                InitializeCore(_data, _bounds, _player, _rng);
            }
        }

        private void OnDisable()
        {
            CrossRendState?.CancelReturnRibbon();
            BlinkReapState?.ClearPresentation();
            Context?.Pools?.ReturnAllToPool();
            ResetPhase2CameraFraming();
            ResetVisualMotionImmediate();
        }

        private void OnDestroy()
        {
            BlinkReapState?.DisposePresentation();
            UnhookHealthEvents();
            if (Context != null)
            {
                Context.Pools?.Dispose();
            }
        }

        private void Update()
        {
            if (AutoStepInUnityLifecycle && _initialized)
            {
                Tick(Time.deltaTime);
            }
        }

        private void FixedUpdate()
        {
            if (AutoStepInUnityLifecycle && _initialized)
            {
                FixedTick(Time.fixedDeltaTime);
            }
        }

        public void ConfigureReferences(
            BossDeathPhase2Data data,
            DeathArenaBounds bounds,
            PlayerController player,
            CameraFollow2D cameraFollow = null,
            HitStop hitStop = null,
            VfxSpawner vfx = null,
            AudioSource sfxSource = null,
            AudioSource voSource = null,
            BossHealthBarHud bossHealthBarHud = null,
            BossScreenFlashOverlay screenFlashOverlay = null,
            CanvasGroup ultiDarkness = null,
            SpriteRenderer ultiDarknessBackdrop = null,
            CanvasGroup ultiEdgeVignette = null,
            DeathArenaSkyRig skyRig = null,
            BossCinematicLetterboxOverlay cinematicLetterbox = null,
            DeathDefeatLightningFx defeatLightningFx = null,
            BossArenaContactShadow contactShadow = null,
            DeathArenaWall[] arenaWalls = null,
            Collider2D bossDoor = null,
            RunSession runSession = null,
            StormShardEntity stormShardPrefab = null,
            SkyLightningPillarEntity lightningPillarPrefab = null,
            EclipseBladeProjectile eclipseBladePrefab = null,
            EclipseAfterimageEntity afterimagePrefab = null,
            EclipseSafeRingOverlay safeRingPrefab = null)
        {
            _data = data != null ? data : _data;
            _bounds = bounds != null ? bounds : _bounds;
            _player = player != null ? player : _player;
            _cameraFollow = cameraFollow != null ? cameraFollow : _cameraFollow;
            _hitStop = hitStop != null ? hitStop : _hitStop;
            _vfx = vfx != null ? vfx : _vfx;
            _sfxSource = sfxSource != null ? sfxSource : _sfxSource;
            _voSource = voSource != null ? voSource : _voSource;
            _bossHealthBarHud = bossHealthBarHud != null ? bossHealthBarHud : _bossHealthBarHud;
            _screenFlashOverlay = screenFlashOverlay != null ? screenFlashOverlay : _screenFlashOverlay;
            _ultiDarkness = ultiDarkness != null ? ultiDarkness : _ultiDarkness;
            _ultiDarknessBackdrop = ultiDarknessBackdrop != null ? ultiDarknessBackdrop : _ultiDarknessBackdrop;
            _ultiEdgeVignette = ultiEdgeVignette != null ? ultiEdgeVignette : _ultiEdgeVignette;
            _skyRig = skyRig != null ? skyRig : _skyRig;
            _cinematicLetterbox = cinematicLetterbox != null ? cinematicLetterbox : _cinematicLetterbox;
            _defeatLightningFx = defeatLightningFx != null ? defeatLightningFx : _defeatLightningFx;
            _contactShadow = contactShadow != null ? contactShadow : _contactShadow;
            if (arenaWalls != null) _arenaWalls = arenaWalls;
            _bossDoor = bossDoor != null ? bossDoor : _bossDoor;
            _runSession = runSession != null ? runSession : _runSession;
            _stormShardPrefab = stormShardPrefab != null ? stormShardPrefab : _stormShardPrefab;
            _lightningPillarPrefab = lightningPillarPrefab != null ? lightningPillarPrefab : _lightningPillarPrefab;
            _eclipseBladePrefab = eclipseBladePrefab != null ? eclipseBladePrefab : _eclipseBladePrefab;
            _afterimagePrefab = afterimagePrefab != null ? afterimagePrefab : _afterimagePrefab;
            _safeRingPrefab = safeRingPrefab != null ? safeRingPrefab : _safeRingPrefab;

            _initialized = false;
            if (_data != null)
            {
                InitializeCore(_data, _bounds, _player, _rng);
            }
        }

        public void InitializeForTests(
            BossDeathPhase2Data data,
            DeathArenaBounds bounds = null,
            PlayerController player = null,
            IGameRandom rng = null)
        {
            InitializeCore(data, bounds, player, rng);
        }

        public void RegisterActionState(DeathPhase2Action action, IDeathPhase2State state)
        {
            if (action == DeathPhase2Action.None || state == null)
            {
                return;
            }

            _actionStates[action] = state;
        }

        public bool IsActionStateRegistered(DeathPhase2Action action)
        {
            return action != DeathPhase2Action.None && _actionStates.TryGetValue(action, out IDeathPhase2State state) && state != null;
        }

        public void SetForcedActionForTests(DeathPhase2Action action)
        {
            ForcedAction = action;
        }

        public void HideForDormantWait()
        {
            EnsureInitialized();
            _combatActive = false;
            Context.IsCinematicActive = true;
            Context.SetBossVisualVisible(false);
            _fsm.ForceChangeState(DormantState);
        }

        public void PrepareForIntro()
        {
            EnsureInitialized();
            _combatActive = false;
            _phaseCompletedRaised = false;
            _pendingPhaseCompleted = false;
            CurrentAction = DeathPhase2Action.None;
            ForcedAction = DeathPhase2Action.None;
            LastDispatchedAction = DeathPhase2Action.None;

            Context.Director.Reset();
            Context.ResetAllCooldowns();
            Context.ClearAiLock();
            Context.SetStormCharge(0);
            Context.CurrentStage = DeathPhase2Stage.Stage2A;
            Context.IsChargingSkill = false;
            Context.IsCinematicActive = true;
            Context.IsInvulnerable = true;
            Context.HasSuperArmor = true;
            Context.IsOverdriveScreamActive = false;
            Context.IsUltActive = false;
            Context.IsOverheatVulnerable = false;
            Context.ActiveDecision = default;
            Context.SetUltiDarknessAlpha(0f);
            Context.SetDissolve(0f);
            Context.Pools.ReturnAllToPool();
            Context.Pools.Prewarm(null, gameObject.scene);
            Context.Motor.SnapTo(transform.position);
            ResetVisualMotionImmediate();
            Context.SuppressPhase1LingeringFx(clearActiveVfxPool: true);
            Context.ApplyStageVisuals(DeathPhase2Stage.Stage2A);
            Context.SetBossVisualVisible(true);

            if (_hurtboxCollider != null)
            {
                _hurtboxCollider.enabled = true;
            }

            _fsm.ForceChangeState(DormantState);
        }

        public void BeginCombat()
        {
            EnsureInitialized();
            CrossRendState.CancelReturnRibbon();
            _combatActive = true;
            _phaseCompletedRaised = false;
            _pendingPhaseCompleted = false;
            CurrentAction = DeathPhase2Action.None;

            Context.IsCinematicActive = false;
            Context.IsChargingSkill = false;
            Context.IsInvulnerable = false;
            Context.HasSuperArmor = false;
            Context.IsOverdriveScreamActive = false;
            Context.IsUltActive = false;
            Context.IsOverheatVulnerable = false;
            Context.SetDissolve(0f);
            Context.SetBossVisualVisible(true);
            Context.ClearAiLock();

            if (_hurtboxCollider != null)
            {
                _hurtboxCollider.enabled = true;
            }

            if (!Context.Pools.IsPrewarmed)
            {
                Context.Pools.Prewarm(null, gameObject.scene);
            }

            Context.Motor.SnapTo(transform.position);
            ResetVisualMotionImmediate();
            Context.SuppressPhase1LingeringFx(clearActiveVfxPool: false);
            Context.ApplyStageVisuals(Context.CurrentStage);
            if (Context.CameraFollow != null)
            {
                Context.CameraFollow.SetCombatLookAheadOverride(0.85f, 0.55f);
                Context.CameraFollow.SetDualFramingSecondaryTarget(transform, 0.22f, 1.25f, 16.0f);
            }
            _fsm.ForceChangeState(ActionSelectState);
        }

        public Awaitable RunDefeatSequenceAsync(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            EnsureInitialized();

            if (DefeatSequenceRunner != null)
            {
                return DefeatSequenceRunner(ct);
            }

            _fsm.ForceChangeState(TrueDefeatState);
            return TrueDefeatState.RunDefeatSequenceAsync(ct);
        }

        public void AbortAndCleanup()
        {
            _combatActive = false;
            _pendingPhaseCompleted = false;
            CurrentAction = DeathPhase2Action.None;
            ForcedAction = DeathPhase2Action.None;
            LastDispatchedAction = DeathPhase2Action.None;

            if (DormantState != null)
            {
                _fsm.ForceChangeState(DormantState);
            }

            if (Context != null)
            {
                Context.IsChargingSkill = false;
                Context.IsCinematicActive = false;
                Context.IsInvulnerable = false;
                Context.HasSuperArmor = false;
                Context.IsOverdriveScreamActive = false;
                Context.IsUltActive = false;
                Context.IsOverheatVulnerable = false;
                Context.ClearAiLock();
                Context.SetUltiDarknessAlpha(0f);
                Context.SetDissolve(0f);
                Context.Pools?.ReturnAllToPool();
                Context.Motor?.StopImmediate();
                Context.Animator?.ClearHitFlash();
                ResetVisualMotionImmediate();
                Context.RestoreSuppressedPhase1Fx();
                ResetPhase2CameraFraming();

                if (Context.ContactShadow != null)
                {
                    Context.ContactShadow.SetHiddenOverride(false);
                }
            }

            BossDamagePopup.ClearAllActive();
        }

        public void Tick(float dt)
        {
            if (!_initialized || dt < 0f)
            {
                return;
            }

            CurrentTickDt = dt;
            Context.Animator?.Tick(dt);
            Context.TickCombatJuice(dt);
            Context.Pools?.TickAll(dt);
            CrossRendState.TickReturnRibbon(dt);

            if (_combatActive || _fsm.Current == DormantState || _fsm.Current == TrueDefeatState)
            {
                _fsm.Tick();
            }

            if (Context.Motor != null)
            {
                Context.Animator?.SetFacing(Context.Motor.FacingDirection);
            }

            UpdateVisualMotion(dt);
        }

        public void FixedTick(float dt)
        {
            if (!_initialized || dt <= 0f)
            {
                return;
            }

            CurrentFixedDt = dt;
            if (_combatActive || _fsm.Current == DormantState || _fsm.Current == TrueDefeatState)
            {
                _fsm.FixedTick();
            }

            if (_combatActive && !_phaseCompletedRaised && Context.Motor != null)
            {
                _prevMotorPos = Context.Motor.Position;
                Context.Motor.Step(
                    dt,
                    Context.HeroHeadPosition,
                    Context.FloorY,
                    Context.ArenaLeftX,
                    Context.ArenaRightX);
                _curMotorPos = Context.Motor.Position;
                if ((_curMotorPos - _prevMotorPos).sqrMagnitude > VisualTeleportSnapDistanceSq)
                {
                    _prevMotorPos = _curMotorPos;
                }

                SyncTransformToMotor();
            }
        }

        public bool TryDispatchDecision(in AiDecision decision)
        {
            if (decision.ShouldTriggerOverdriveScream)
            {
                CurrentAction = DeathPhase2Action.None;
                Context.ActiveDecision = decision;
                _fsm.ForceChangeState(OverdriveScreamState);
                return true;
            }

            if (decision.Action == DeathPhase2Action.None ||
                !_actionStates.TryGetValue(decision.Action, out IDeathPhase2State state) ||
                state == null)
            {
                return false;
            }

            if (decision.ConsumesStormChargeForUlt)
            {
                Context.ConsumeStormChargeForUlt();
            }

            Context.ActiveDecision = decision;
            CurrentAction = decision.Action;
            if (decision.Action != DeathPhase2Action.EclipseJudgement)
            {
                LastDispatchedAction = decision.Action;
            }

            ActionSelected?.Invoke(decision.Action);
            TriggerVisualSquash(0.95f, 1.06f);
            _fsm.ForceChangeState(state);
            return true;
        }

        public bool TryDispatchActionState(DeathPhase2Action action)
        {
            if (action == DeathPhase2Action.None)
            {
                return false;
            }

            BossDeathPhase2Data.Phase2SkillConfig cfg = _data != null ? _data.GetSkill(action) : null;
            DeathPhase2SkillId skillId = cfg != null ? cfg.SkillId : DeathPhase2SkillId.P2_01_GuillotineDive;
            float lockSec = cfg != null ? cfg.GetPunishLockSeconds(Context.CurrentStage) : 0.5f;
            var decision = new AiDecision(
                action: action,
                skillId: skillId,
                postActionExhaustionLockSeconds: lockSec,
                consumesStormChargeForUlt: action == DeathPhase2Action.EclipseJudgement);
            return TryDispatchDecision(in decision);
        }

        public void CompleteCurrentSkill(DeathPhase2SkillId completedSkill, bool awardStormChargeAndShard)
        {
            AiDecision completedDecision = Context.ActiveDecision;
            CurrentAction = DeathPhase2Action.None;

            if (Context != null)
            {
                Context.IsChargingSkill = false;
                Context.HasSuperArmor = false;
                Context.IsInvulnerable = false;
                Context.IsUltActive = false;
                Context.IsOverheatVulnerable = false;
                Context.IsOverdriveScreamActive = false;
                Context.PutSkillOnCooldown(completedSkill, Now);

                if (awardStormChargeAndShard)
                {
                    Context.AddStormCharge(1);
                    Context.SpawnStormShardAfterSkill();
                }

                float nextLockSeconds;
                if (completedDecision.IsRhythmPairFirst)
                {
                    nextLockSeconds = Mathf.Max(
                        DeathPhase2AiDirector.MinSafeRhythmBreathGapSeconds,
                        completedDecision.RequiredBreathGapSeconds);
                }
                else if (completedDecision.IsRhythmPairFollowUp)
                {
                    nextLockSeconds = Mathf.Max(0f, completedDecision.PostActionExhaustionLockSeconds);
                }
                else
                {
                    nextLockSeconds = Context.Director.SampleSoloAiLockSeconds(Context.CurrentStage);
                }

                Context.ActiveDecision = default;
                Context.LockAi(nextLockSeconds, Now);
            }

            if (_combatActive && !_phaseCompletedRaised)
            {
                _fsm.ForceChangeState(ActionSelectState);
            }
        }

        public void CompleteNonSkillState(float aiLockSeconds = 0f)
        {
            CurrentAction = DeathPhase2Action.None;
            if (Context != null)
            {
                Context.IsChargingSkill = false;
                Context.HasSuperArmor = false;
                Context.IsInvulnerable = false;
                Context.IsOverdriveScreamActive = false;
                Context.ActiveDecision = default;
                if (aiLockSeconds > 0f)
                {
                    Context.LockAi(aiLockSeconds, Now);
                }
            }

            if (_combatActive && !_phaseCompletedRaised)
            {
                _fsm.ForceChangeState(ActionSelectState);
            }
        }

        public float TryApplyStun(float rawStunSeconds, bool isAirStomp = false)
        {
            if (!_initialized || rawStunSeconds <= 0f || _phaseCompletedRaised || _data == null || Context == null)
            {
                return 0f;
            }

            bool superArmor = HasSuperArmor || _fsm.Current == OverdriveScreamState;
            bool airStompInterrupt = isAirStomp && Context.IsChargingSkill && !superArmor;
            float effectiveStun = Context.Director.EvaluateStunDuration(
                rawStunSeconds,
                Now,
                superArmor,
                Context.IsCinematicActive,
                airStompInterrupt);

            if (effectiveStun <= 1e-5f)
            {
                return 0f;
            }

            // A prior Cross-Rend can still own a pending return during ActionSelect or a follow-up.
            CrossRendState.CancelReturnRibbon();
            if (_fsm.Current is IDeathPhase2State activePhase2State)
            {
                activePhase2State.OnInterrupted();
            }

            CurrentAction = DeathPhase2Action.None;
            Context.IsChargingSkill = false;
            Context.HasSuperArmor = false;
            Context.ActiveDecision = default;
            Context.Motor.ResetForSkillCharge(zeroVelocity: true);
            ResetVisualMotionImmediate();
            StunnedState.Configure(effectiveStun);
            _fsm.ForceChangeState(StunnedState);
            return effectiveStun;
        }

        internal void SyncTransformToMotor()
        {
            if (Context != null && Context.Motor != null)
            {
                Vector2 pos = Context.Motor.Position;
                if ((pos - _curMotorPos).sqrMagnitude > VisualTeleportSnapDistanceSq)
                {
                    _prevMotorPos = pos;
                }

                _curMotorPos = pos;
                transform.position = new Vector3(pos.x, pos.y, transform.position.z);
            }
        }

        public void TriggerVisualSquash(float scaleX, float scaleY)
        {
            if (_visualTransform == null)
            {
                return;
            }

            _visualScaleX = Mathf.Clamp(scaleX, 0.80f, 1.22f);
            _visualScaleY = Mathf.Clamp(scaleY, 0.80f, 1.22f);
        }

        public void ResetVisualMotionImmediate()
        {
            _visualHoverPhase = 0f;
            _visualBreathPhase = 0f;
            _coreLightHeartbeatPhase = 0f;
            _smoothedVisualVelocity = Vector2.zero;
            _prevVisualSpeed = 0f;
            _wasChargingSkill = false;
            _visualScaleX = 1f;
            _visualScaleY = 1f;
            _currentVisualBobOffsetY = 0f;
            _currentVisualBankAngleDeg = 0f;

            Vector2 anchorPos = Context != null && Context.Motor != null
                ? Context.Motor.Position
                : (Vector2)transform.position;
            _prevMotorPos = anchorPos;
            _curMotorPos = anchorPos;

            if (_visualTransform != null && _hasVisualBaseTransform)
            {
                _visualTransform.localPosition = _visualBaseLocalPos;
                _visualTransform.localRotation = _visualBaseLocalRot;
                _visualTransform.localScale = _visualBaseLocalScale;
            }
        }

        private void UpdateVisualMotion(float dt)
        {
            if (Context == null)
            {
                return;
            }

            bool suppressMotion =
                !_combatActive ||
                _phaseCompletedRaised ||
                Context.IsCinematicActive ||
                Context.IsBossVisualHidden ||
                _fsm.Current == DormantState ||
                _fsm.Current == TrueDefeatState ||
                _fsm.Current == StunnedState;

            if (suppressMotion)
            {
                ResetVisualMotionImmediate();
                return;
            }

            if (dt <= 0f)
            {
                return;
            }

            bool is2B = Context.CurrentStage == DeathPhase2Stage.Stage2B;
            UpdateBossCoreLightHeartbeat(dt, is2B);

            if (_visualTransform == null || !_hasVisualBaseTransform)
            {
                return;
            }

            Vector2 rawVel = Context.Motor != null ? Context.Motor.Velocity : Vector2.zero;
            float curSpeed = rawVel.magnitude;

            // Detect anticipation / dash commit / landing impact for subtle squash-stretch
            bool chargingNow = Context.IsChargingSkill;
            if (chargingNow && !_wasChargingSkill)
            {
                TriggerVisualSquash(0.94f, 1.07f);
            }
            else if (curSpeed - _prevVisualSpeed > 8.5f)
            {
                if (Mathf.Abs(rawVel.y) > Mathf.Abs(rawVel.x))
                {
                    TriggerVisualSquash(0.92f, 1.09f);
                }
                else
                {
                    TriggerVisualSquash(1.07f, 0.94f);
                }
            }
            else if (_prevVisualSpeed > 9.0f && curSpeed < 2.2f)
            {
                TriggerVisualSquash(1.09f, 0.92f);
            }

            _wasChargingSkill = chargingNow;
            _prevVisualSpeed = curSpeed;

            // Exponentially smooth velocity and relax squash-stretch toward neutral (1, 1)
            float velLerp = 1f - Mathf.Exp(-14f * dt);
            _smoothedVisualVelocity = Vector2.Lerp(_smoothedVisualVelocity, rawVel, velLerp);

            float springLerp = 1f - Mathf.Exp(-13f * dt);
            _visualScaleX = Mathf.Lerp(_visualScaleX, 1f, springLerp);
            _visualScaleY = Mathf.Lerp(_visualScaleY, 1f, springLerp);

            // Smooth organic hover bob (damped during active high-speed commits so slams/telegraphs stay crisp)
            _visualHoverPhase += dt * (is2B ? VisualHoverBobSpeed2B : VisualHoverBobSpeed2A);
            _visualBreathPhase += dt * (is2B ? 2.2f : 1.75f);
            float baseBobAmp = is2B ? VisualHoverBobAmp2B : VisualHoverBobAmp2A;
            float bobAtten = CurrentAction == DeathPhase2Action.None
                ? 1f
                : (curSpeed > 8f ? 0.15f : 0.35f);
            _currentVisualBobOffsetY = Mathf.Sin(_visualHoverPhase) * baseBobAmp * bobAtten;

            // Velocity-banked lean/tilt into flight direction
            float targetBank = Mathf.Clamp(-_smoothedVisualVelocity.x * VisualBankVelocityFactor, -VisualMaxBankAngleDeg, VisualMaxBankAngleDeg);
            _currentVisualBankAngleDeg = Mathf.Lerp(_currentVisualBankAngleDeg, targetBank, velLerp);

            // Sub-frame FixedUpdate -> Update visual interpolation (eliminates 50Hz step micro-stutter on 60/120Hz displays)
            Vector2 interpOffset = Vector2.zero;
            if (AutoStepInUnityLifecycle && Application.isPlaying && Time.fixedDeltaTime > 1e-5f)
            {
                float alpha = Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime);
                Vector2 interpPos = Vector2.Lerp(_prevMotorPos, _curMotorPos, alpha);
                interpOffset = interpPos - _curMotorPos;
            }

            // Subtle volume-preserving breathing rhythm so finished non-looping clips still feel alive
            float breath = Mathf.Sin(_visualBreathPhase) * (is2B ? 0.020f : 0.015f);
            float finalScaleX = _visualBaseLocalScale.x * _visualScaleX * (1f - breath);
            float finalScaleY = _visualBaseLocalScale.y * _visualScaleY * (1f + breath);

            _visualTransform.localPosition = new Vector3(
                _visualBaseLocalPos.x + interpOffset.x,
                _visualBaseLocalPos.y + interpOffset.y + _currentVisualBobOffsetY,
                _visualBaseLocalPos.z);
            _visualTransform.localRotation = _visualBaseLocalRot * Quaternion.Euler(0f, 0f, _currentVisualBankAngleDeg);
            _visualTransform.localScale = new Vector3(finalScaleX, finalScaleY, _visualBaseLocalScale.z);
        }

        private void UpdateBossCoreLightHeartbeat(float dt, bool is2B)
        {
            Light2D coreLight = Context != null ? Context.BossCoreLight : _bossCoreLight;
            if (coreLight == null || !coreLight.enabled)
            {
                return;
            }

            if (Context.IsOverheatVulnerable)
            {
                _coreLightHeartbeatPhase = Mathf.Repeat(_coreLightHeartbeatPhase + dt * CoreLightOverheatHz * (Mathf.PI * 2f), Mathf.PI * 2f);
                coreLight.color = CoreLightOverheatColor;
                coreLight.intensity = 0.45f + 0.25f * Mathf.Sin(_coreLightHeartbeatPhase);
                return;
            }

            if (Context.Data != null)
            {
                coreLight.color = is2B ? Context.Data.Vfx.CoreColorStage2B : Context.Data.Vfx.CoreColorStage2A;
            }

            if (Context.IsUltActive)
            {
                coreLight.intensity = 2.40f;
                return;
            }

            float hz = is2B ? CoreLightHeartbeatHz2B : CoreLightHeartbeatHz2A;
            _coreLightHeartbeatPhase = Mathf.Repeat(_coreLightHeartbeatPhase + dt * hz * (Mathf.PI * 2f), Mathf.PI * 2f);
            float baseIntensity = is2B ? 1.60f : 1.25f;
            float amp = is2B ? 0.30f : 0.22f;
            coreLight.intensity = baseIntensity + amp * Mathf.Sin(_coreLightHeartbeatPhase);
        }

        private void ResetPhase2CameraFraming()
        {
            CameraFollow2D camFollow = Context != null ? Context.CameraFollow : _cameraFollow;
            if (camFollow == null)
            {
                return;
            }

            camFollow.SetCombatLookAheadOverride(null, null);
            camFollow.SetDualFramingSecondaryTarget(null);
            camFollow.SetCombatOrthoMultiplier(1f, 0f);
        }

        private void EnsureInitialized()
        {
            if (!_initialized)
            {
                if (_data == null)
                {
                    _data = ScriptableObject.CreateInstance<BossDeathPhase2Data>();
                }

                InitializeCore(_data, _bounds, _player, _rng);
            }
        }

        private void InitializeCore(
            BossDeathPhase2Data data,
            DeathArenaBounds bounds,
            PlayerController player,
            IGameRandom rng)
        {
            BlinkReapState?.DisposePresentation();
            UnhookHealthEvents();
            if (Context != null)
            {
                Context.Pools?.Dispose();
            }

            _data = data;
            _bounds = bounds != null ? bounds : _bounds;
            _player = player != null ? player : _player;
            _rng = rng ?? new UnityGameRandom();

            if (_health == null)
            {
                _health = GetComponent<Health>();
            }

            if (_visualRenderer == null)
            {
                _visualRenderer = GetComponentInChildren<SpriteRenderer>(true);
            }

            CacheVisualBaseTransform();

            if (_visualAnimator == null)
            {
                _visualAnimator = GetComponentInChildren<Animator>(true);
            }

            if (_hurtboxCollider == null)
            {
                _hurtboxCollider = GetComponent<BoxCollider2D>();
                if (_hurtboxCollider == null)
                {
                    _hurtboxCollider = GetComponentInChildren<BoxCollider2D>(true);
                }
            }

            if (_hurtboxCollider != null && _data != null)
            {
                _hurtboxCollider.size = new Vector2(_data.HitboxWidthUnits, _data.HitboxHeightUnits);
                _hurtboxCollider.offset = Vector2.zero;
            }

            // Phase 2 Health invariant: 1750 HP and 0f post-hit invulnerability window
            _health.Initialize(_data.MaxHealth, invulnerabilityAfterHit: _data.InvulnerabilityAfterHit);
            _health.DamageFilter = FilterIncomingDamage;
            _health.DamageAmountModifier = ModifyIncomingDamage;
            _health.LethalInterceptor = OnLethalDamageIntercepted;
            _health.Damaged += OnBossDamaged;

            var motor = new DeathMovementMotor(transform.position);
            motor.SetHoverVerticalBounds(_data.HoverMinCenterYOffset2A, _data.HoverMaxCenterYOffset2A);

            var animatorBridge = new DeathAnimatorBridge(_visualAnimator, _visualRenderer);
            var director = new DeathPhase2AiDirector(_data, _rng);
            var pools = new BossSubEntityPools();
            pools.ConfigurePrefabs(
                _stormShardPrefab,
                _lightningPillarPrefab,
                _eclipseBladePrefab,
                _afterimagePrefab,
                _safeRingPrefab);

            if (_bossRimLight == null)
            {
                Transform rimTr = transform.Find("BossRimLight");
                if (rimTr != null) rimTr.TryGetComponent(out _bossRimLight);
            }

            if (_bossCoreLight == null)
            {
                Transform coreTr = transform.Find("ChestAnchor/BossCoreLight") ?? transform.Find("BossCoreLight");
                if (coreTr != null) coreTr.TryGetComponent(out _bossCoreLight);
            }

            if (_cloakEmbers == null)
            {
                Transform embersTr = transform.Find("BossP2_CloakEmbers") ?? transform.Find("CloakEmbers") ?? transform.Find("CloakWisps");
                if (embersTr != null) embersTr.TryGetComponent(out _cloakEmbers);
            }

            ConfigureSoftCloakEmbers(_cloakEmbers);

            Context = new DeathPhase2Context(
                this,
                _data,
                _health,
                motor,
                animatorBridge,
                director,
                pools,
                _bounds,
                _player,
                _vfx,
                _hitStop,
                _cameraFollow,
                _sfxSource,
                _voSource,
                _rng,
                _playerTargetMask)
            {
                SkyRig = _skyRig,
                BossRimLight = _bossRimLight,
                BossCoreLight = _bossCoreLight,
                BossHealthBarHud = _bossHealthBarHud,
                ScreenFlashOverlay = _screenFlashOverlay,
                UltiDarkness = _ultiDarkness,
                UltiDarknessBackdrop = _ultiDarknessBackdrop,
                UltiEdgeVignette = _ultiEdgeVignette,
                CinematicLetterbox = _cinematicLetterbox,
                DefeatLightningFx = _defeatLightningFx,
                ContactShadow = _contactShadow,
                HurtboxCollider = _hurtboxCollider,
                ArenaWalls = _arenaWalls,
                BossDoor = _bossDoor,
                RunSession = _runSession,
                CloakEmbers = _cloakEmbers
            };

            if (_contactShadow != null)
            {
                _contactShadow.SetPhase2Source(this);
            }

            DormantState = new P2DormantState(Context);
            ActionSelectState = new P2ActionSelectState(Context);
            OverdriveScreamState = new P2OverdriveScreamState(Context);
            StunnedState = new P2StunnedState(Context);
            GuillotineDiveState = new P2GuillotineDiveState(Context);
            SpireLatticeState = new P2SpireLatticeState(Context);
            BlinkReapState = new P2BlinkReapState(Context);
            CrossRendState = new P2CrossRendState(Context);
            VoltaicLanceState = new P2VoltaicLanceState(Context);
            EclipseJudgementState = new P2EclipseJudgementState(Context);
            TrueDefeatState = new P2TrueDefeatState(Context);

            _actionStates.Clear();
            RegisterActionState(DeathPhase2Action.GuillotineDive, GuillotineDiveState);
            RegisterActionState(DeathPhase2Action.SpireLattice, SpireLatticeState);
            RegisterActionState(DeathPhase2Action.BlinkReap, BlinkReapState);
            RegisterActionState(DeathPhase2Action.CrossRend, CrossRendState);
            RegisterActionState(DeathPhase2Action.VoltaicLance, VoltaicLanceState);
            RegisterActionState(DeathPhase2Action.EclipseJudgement, EclipseJudgementState);

            _initialized = true;
            _combatActive = false;
            _phaseCompletedRaised = false;
            _pendingPhaseCompleted = false;
            CurrentAction = DeathPhase2Action.None;
            ForcedAction = DeathPhase2Action.None;
            LastDispatchedAction = DeathPhase2Action.None;
            _lastHitImpactSfxTime = float.NegativeInfinity;
            HitImpactSfxPlayCount = 0;
            LastHitImpactSfxPitch = 1f;

            ResetVisualMotionImmediate();
            _fsm.ForceChangeState(DormantState);
        }

        private void CacheVisualBaseTransform()
        {
            if (_visualRenderer != null && _visualRenderer.transform != transform)
            {
                if (_visualTransform != _visualRenderer.transform || !_hasVisualBaseTransform)
                {
                    _visualTransform = _visualRenderer.transform;
                    _visualBaseLocalPos = _visualTransform.localPosition;
                    _visualBaseLocalRot = _visualTransform.localRotation;
                    _visualBaseLocalScale = _visualTransform.localScale;
                    _hasVisualBaseTransform = true;
                }
            }
            else
            {
                _visualTransform = null;
                _hasVisualBaseTransform = false;
            }
        }

        private static void ConfigureSoftCloakEmbers(ParticleSystem cloakEmbers)
        {
            if (cloakEmbers == null)
            {
                return;
            }

            var main = cloakEmbers.main;
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.14f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1.0f, 0.68f, 0.24f, 0.68f),
                new Color(0.86f, 0.22f, 0.28f, 0.52f));
        }

        private void UnhookHealthEvents()
        {
            if (_health != null)
            {
                _health.Damaged -= OnBossDamaged;
                if (_health.LethalInterceptor == OnLethalDamageIntercepted)
                {
                    _health.LethalInterceptor = null;
                }

                if (_health.DamageFilter == FilterIncomingDamage)
                {
                    _health.DamageFilter = null;
                }

                if (_health.DamageAmountModifier == ModifyIncomingDamage)
                {
                    _health.DamageAmountModifier = null;
                }
            }
        }

        private int ModifyIncomingDamage(DamageInfo info)
        {
            if (Context == null || _data == null || info.Amount <= 0)
            {
                return info.Amount;
            }

            if (Context.IsOverdriveScreamActive && info.Amount > 1)
            {
                int mitigated = Mathf.Min(
                    info.Amount - 1,
                    Mathf.FloorToInt(info.Amount * _data.OverdriveDamageReductionRatio));
                return Mathf.Max(1, info.Amount - mitigated);
            }

            if (Context.IsUltActive && info.Amount > 1)
            {
                int mitigated = Mathf.Min(
                    info.Amount - 1,
                    Mathf.FloorToInt(info.Amount * _data.UltDamageReductionRatio));
                return Mathf.Max(1, info.Amount - mitigated);
            }

            if (Context.IsOverheatVulnerable && _data.OverheatDamageMultiplier > 1f)
            {
                int bonus = Mathf.Max(1, Mathf.RoundToInt(info.Amount * (_data.OverheatDamageMultiplier - 1f)));
                return info.Amount + bonus;
            }

            return info.Amount;
        }

        private bool FilterIncomingDamage(DamageInfo info)
        {
            if (!_combatActive || _phaseCompletedRaised)
            {
                return false;
            }

            if (Context != null && (Context.IsCinematicActive || Context.IsInvulnerable))
            {
                return false;
            }

            return true;
        }

        private void OnBossDamaged(DamageInfo info)
        {
            if (_pendingPhaseCompleted)
            {
                _pendingPhaseCompleted = false;
                PhaseCompleted?.Invoke(this);
                return;
            }

            if (_phaseCompletedRaised || Context == null)
            {
                return;
            }

            // Overdrive DR, Ult DR, and Overheat vulnerability are already applied pre-deduction via Health.DamageAmountModifier.
            int effectiveAmount = info.Amount;

            Context.Animator?.PulseHitFlash(0.08f);
            TriggerVisualSquash(1.06f, 0.95f);
            PlayMeleeHitImpactSfx(info.IsCritical);
            Vector3 popupPos = new Vector3(
                Context.CenterPosition.x,
                Context.CenterPosition.y + 1.35f,
                transform.position.z);
            BossDamagePopup.Spawn(popupPos, effectiveAmount, info.Direction, info.IsCritical);

            if (_hitStop != null && _hitStop.isActiveAndEnabled)
            {
                _hitStop.Trigger(info.IsCritical ? 0.045f : 0.02f);
            }

            if (info.Stun > 0f)
            {
                TryApplyStun(info.Stun, info.IsStomp);
            }
        }

        private void PlayMeleeHitImpactSfx(bool isCritical)
        {
            float now = Clock != null ? Clock() : Time.unscaledTime;
            if (now - _lastHitImpactSfxTime < HitImpactSfxCooldownSeconds)
            {
                return;
            }

            _lastHitImpactSfxTime = now;
            float pitch = Context != null && Context.Rng != null
                ? Context.Rng.Range(HitImpactPitchMin, HitImpactPitchMax)
                : UnityEngine.Random.Range(HitImpactPitchMin, HitImpactPitchMax);
            LastHitImpactSfxPitch = pitch;

            SfxId sfxId = isCritical ? SfxId.ShieldClang : SfxId.ArrowHit;
            float volume = isCritical ? 0.85f : 0.72f;
            if (CombatAudioHub.HasInstance)
            {
                float pan = Context != null ? Context.ComputeStereoPan(Context.CenterPosition.x) : 0f;
                AudioPriority priority = isCritical ? AudioPriority.Critical : AudioPriority.High;
                if (CombatAudioHub.TryPlay(sfxId, volumeScale: volume, panStereo: pan, priorityOverride: priority))
                {
                    HitImpactSfxPlayCount++;
                }

                return;
            }

            AudioClip clip = ProceduralSfxLibrary.GetClip(sfxId);
            if (clip == null)
            {
                return;
            }

            AudioSource impactSource = ResolveHitImpactSfxSource();
            if (impactSource != null && impactSource.isActiveAndEnabled)
            {
                impactSource.pitch = pitch;
                impactSource.PlayOneShot(clip, volume);
                HitImpactSfxPlayCount++;
            }
            else if (!Application.isPlaying)
            {
                HitImpactSfxPlayCount++;
            }
        }

        private AudioSource ResolveHitImpactSfxSource()
        {
            if (_hitImpactSfxSource != null)
            {
                if (_hitImpactSfxSource.outputAudioMixerGroup == null)
                {
                    _hitImpactSfxSource.outputAudioMixerGroup = ResolveHitImpactMixerGroup();
                }

                return _hitImpactSfxSource;
            }

            if (!Application.isPlaying && _sfxSource == null)
            {
                return null;
            }

            var child = new GameObject("HitImpactSfxSource");
            child.transform.SetParent(transform, false);
            _hitImpactSfxSource = child.AddComponent<AudioSource>();
            _hitImpactSfxSource.playOnAwake = false;
            _hitImpactSfxSource.loop = false;
            _hitImpactSfxSource.spatialBlend = 0f;
            _hitImpactSfxSource.volume = 1f;
            _hitImpactSfxSource.outputAudioMixerGroup = ResolveHitImpactMixerGroup();
            return _hitImpactSfxSource;
        }

        private AudioMixerGroup ResolveHitImpactMixerGroup()
        {
            if (_sfxSource != null && _sfxSource.outputAudioMixerGroup != null)
            {
                return _sfxSource.outputAudioMixerGroup;
            }

            return AudioSettingsService.GetGroup(AudioBus.SfxGameplay);
        }

        private bool OnLethalDamageIntercepted(DamageInfo info)
        {
            if (_phaseCompletedRaised)
            {
                return true;
            }

            _phaseCompletedRaised = true;
            _pendingPhaseCompleted = true;
            _combatActive = false;
            CurrentAction = DeathPhase2Action.None;
            ForcedAction = DeathPhase2Action.None;

            if (_fsm.Current is IDeathPhase2State activePhase2State)
            {
                activePhase2State.OnInterrupted();
            }

            if (DormantState != null)
            {
                _fsm.ForceChangeState(DormantState);
            }

            if (Context != null)
            {
                Context.IsChargingSkill = false;
                Context.IsInvulnerable = true;
                Context.HasSuperArmor = true;
                Context.IsCinematicActive = true;
                Context.IsOverdriveScreamActive = false;
                Context.IsUltActive = false;
                Context.IsOverheatVulnerable = false;
                Context.ClearAiLock();
                Context.SetUltiDarknessAlpha(0f);
                Context.Pools?.ReturnAllToPool();
                Context.Motor?.StopImmediate();
                Context.Animator?.ClearHitFlash();
                ResetVisualMotionImmediate();
                ResetPhase2CameraFraming();
            }

            BossDamagePopup.ClearAllActive();
            return true;
        }
    }
}
