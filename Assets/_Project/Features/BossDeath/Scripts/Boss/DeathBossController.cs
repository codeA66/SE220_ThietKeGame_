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
    /// Encounter Phase 1 controller for 0BC Boss Death (Adele).
    /// Owns the complete combat state machine (all 7 skills + Defeat sequence), 4-stage HP escalation (100/80/60/30%),
    /// Entity.hx 3rd-hit stun diminishing returns, weighted action selection, zero-i-frame hit feedback,
    /// and single-fire IBossPhase lethal interception with guaranteed camera/HUD/HitStop/choke recovery.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Health))]
    public sealed class DeathBossController : MonoBehaviour, IBossPhase, IBossDefeatSequenceInfo
    {
        private struct WeightedAction
        {
            public DeathAction Action;
            public int Weight;
        }

        [Header("Configuration & Scene References")]
        [SerializeField] private BossDeathData _data;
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

        private static readonly Color Stage0RimColor = new Color32(126, 239, 255, 255); // #7EEFFF
        private static readonly Color Stage2RimColor = new Color32(157, 120, 255, 255); // #9D78FF
        private static readonly Color Stage3RimColor = new Color32(216, 104, 255, 255); // #D868FF
        private const float ScreamDamageReductionRatio = 0.35f;
        private const float HitImpactSfxCooldownSeconds = 0.045f;
        private const float HitImpactPitchMin = 0.95f;
        private const float HitImpactPitchMax = 1.05f;

        [Header("UI, Arena & Sub-Entity Wiring")]
        [SerializeField] private BossHealthBarHud _bossHealthBarHud;
        [SerializeField] private BossScreenFlashOverlay _screenFlashOverlay;
        [SerializeField] private CanvasGroup _ultiDarkness;
        [SerializeField] private SpriteRenderer _ultiDarknessBackdrop;
        [SerializeField] private SpriteRenderer _arenaFloorMist;
        [SerializeField] private CanvasGroup _ultiEdgeVignette;
        [SerializeField] private Light2D _bossRimLight;
        [SerializeField] private ParticleSystem _cloakWisps;
        [SerializeField] private SpriteRenderer _chestVortexHalo;
        [SerializeField] private BossCinematicLetterboxOverlay _cinematicLetterbox;
        [SerializeField] private DeathDefeatLightningFx _defeatLightningFx;
        [SerializeField] private DeathArenaWall[] _arenaWalls = Array.Empty<DeathArenaWall>();
        [SerializeField] private Collider2D _bossDoor;
        [SerializeField] private RunSession _runSession;
        [SerializeField] private LayerMask _playerTargetMask = 1 << DeathContext.DefaultPlayerLayer;
        [SerializeField] private DeathScytheEntity _scythePrefab;
        [SerializeField] private DeathSickleEntity _sicklePrefab;
        [SerializeField] private DeathChainEntity _chainPrefab;
        [SerializeField] private HomingSoulProjectile _homingSoulPrefab;
        [SerializeField] private SoulOrbEntity _soulOrbPrefab;

        private readonly StateMachine _fsm = new StateMachine();
        private readonly Dictionary<DeathAction, IState> _actionStates = new Dictionary<DeathAction, IState>(8);
        private readonly WeightedAction[] _candidateScratch = new WeightedAction[6];

        private bool _initialized;
        private bool _combatActive;
        private bool _phaseCompletedRaised;
        private bool _pendingPhaseCompleted;
        private int _stunHitCount;
        private float _stunWindowExpiresAt;
        private DeathAction _lastDispatchedAction = DeathAction.None;
        private float _lastHitImpactSfxTime = float.NegativeInfinity;
        private AudioSource _hitImpactSfxSource;

        public Func<float> Clock { get; set; }
        public Func<float, float, float> RandomRange { get; set; }
        public Func<CancellationToken, Awaitable> DefeatSequenceRunner { get; set; }
        public bool AutoStepInUnityLifecycle { get; set; } = true;

        public DeathContext Context { get; private set; }
        public DeathDormantState DormantState { get; private set; }
        public DeathPhase0RoamState Phase0RoamState { get; private set; }
        public DeathStageScreamState StageScreamState { get; private set; }
        public DeathStunnedState StunnedState { get; private set; }
        public DeathActionSelectState ActionSelectState { get; private set; }

        public DeathScytheComboState ScytheComboState { get; private set; }
        public DeathBigScytheSweepState BigScytheSweepState { get; private set; }
        public DeathScytheThrowState ScytheThrowState { get; private set; }
        public DeathSoulShotState SoulShotState { get; private set; }
        public DeathSoulBlastState SoulBlastState { get; private set; }
        public DeathSoulUltimateState SoulUltimateState { get; private set; }
        public DeathDefeatState DefeatState { get; private set; }

        public IState ActiveState => _fsm.Current;
        public int CurrentStage { get; private set; }
        public DeathAction ForcedAction { get; private set; } = DeathAction.None;
        public DeathAction CurrentAction { get; private set; } = DeathAction.None;
        public float CurrentTickDt { get; private set; }
        public float CurrentFixedDt { get; private set; }
        public bool IsPhaseCompleted => _phaseCompletedRaised;
        public bool IsCombatActive => _combatActive;
        public bool HasRegisteredActionStates => _actionStates.Count > 0;
        public bool HasSuperArmor => Context != null && Context.HasSuperArmor;
        public DeathAction LastDispatchedAction => _lastDispatchedAction;
        public int HitImpactSfxPlayCount { get; private set; }
        public float LastHitImpactSfxPitch { get; private set; } = 1f;

        public string PhaseId => _data != null ? _data.PhaseId : "death-phase-1";
        public string DisplayName => _data != null ? _data.DisplayName : "Death";
        public Health Health => _health;
        public bool PlayedWinJingle => DefeatState?.PlayedWinJingle ?? false;
        public bool WasSkipped => DefeatState?.WasSkipped ?? false;
        public float Now => Clock != null ? Clock() : Time.time;

        public event Action<IBossPhase> PhaseCompleted;
        public event Action<DeathAction> ActionSelected;

        private void Awake()
        {
            if (_data != null && !_initialized)
            {
                InitializeCore(_data, _bounds, _player);
            }
        }

        private void OnDestroy()
        {
            UnhookHealthEvents();
            if (Context != null)
            {
                Context.Souls.ClearAll();
                Context.DestroyAllSubEntities();
                Context.DestroyPools();
            }
        }

        private void Update()
        {
            if (AutoStepInUnityLifecycle && _initialized)
            {
                Tick(Time.deltaTime);
            }
        }

        private void LateUpdate()
        {
            if (_initialized &&
                Context != null &&
                Context.UltiDarknessBackdrop != null &&
                Context.UltiDarknessBackdrop.enabled)
            {
                Context.SyncUltiDarknessBackdropToCamera();
            }
        }

        private void FixedUpdate()
        {
            if (AutoStepInUnityLifecycle && _initialized)
            {
                FixedTick(Time.fixedDeltaTime);
            }
        }

        public void InitializeForTests(BossDeathData data, DeathArenaBounds bounds = null, PlayerController player = null)
        {
            InitializeCore(data, bounds, player);
        }

        public void RegisterActionState(DeathAction action, IState state)
        {
            if (action == DeathAction.None || state == null)
            {
                return;
            }

            _actionStates[action] = state;
        }

        public bool IsActionStateRegistered(DeathAction action)
        {
            return action != DeathAction.None && _actionStates.TryGetValue(action, out IState state) && state != null;
        }

        public bool TryDispatchActionState(DeathAction action)
        {
            if (action == DeathAction.None)
            {
                return false;
            }

            ActionSelected?.Invoke(action);
            if (!_actionStates.TryGetValue(action, out IState state) || state == null)
            {
                return false;
            }

            CurrentAction = action;
            if (action != DeathAction.SoulUltimate)
            {
                _lastDispatchedAction = action;
            }

            _fsm.ForceChangeState(state);
            return true;
        }

        public void CompleteCurrentAction(float postActionAiLockSeconds = 0f)
        {
            CurrentAction = DeathAction.None;
            if (Context != null)
            {
                Context.IsChargingSkill = false;
                Context.HasSuperArmor = false;
                Context.IsInvulnerable = false;
                Context.ActiveSkillInterruptCallback = null;
                if (postActionAiLockSeconds > 0f)
                {
                    Context.LockAi(postActionAiLockSeconds);
                }
            }

            if (_combatActive && !_phaseCompletedRaised)
            {
                _fsm.ForceChangeState(ActionSelectState);
            }
        }

        public void SetCurrentAction(DeathAction action)
        {
            CurrentAction = action;
        }

        public void SetForcedActionForTests(DeathAction action)
        {
            ForcedAction = action;
        }

        public void SetStageForTests(int stageIndex, bool clearForcedAction = false)
        {
            EnsureInitialized();
            int maxStage = Mathf.Max(0, _data.StageCount - 1);
            CurrentStage = Mathf.Clamp(stageIndex, 0, maxStage);
            ApplyStageVisualAura(CurrentStage);
            BossDeathData.EscalationStageConfig stage = _data.GetStage(CurrentStage);
            ForcedAction = clearForcedAction || stage == null ? DeathAction.None : stage.ForcedAction;
            CurrentAction = DeathAction.None;
            _lastDispatchedAction = DeathAction.None;

            if (CurrentStage > 0)
            {
                _fsm.ForceChangeState(ActionSelectState);
            }
            else
            {
                _fsm.ForceChangeState(Phase0RoamState);
            }
        }

        public void HideForPreIntroSuspense()
        {
            EnsureInitialized();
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
            CurrentStage = 0;
            ForcedAction = DeathAction.None;
            CurrentAction = DeathAction.None;
            _lastDispatchedAction = DeathAction.None;
            _stunHitCount = 0;
            _stunWindowExpiresAt = 0f;

            Context.ResetAllCooldowns();
            Context.ClearAiLock();
            Context.IsChargingSkill = false;
            Context.IsCinematicActive = true;
            Context.HasSuperArmor = false;
            Context.IsInvulnerable = false;
            Context.SetUltiDarknessAlpha(0f);
            Context.SetBossCorpseOnGround(false, Context.FloorY);
            ApplyStageVisualAura(CurrentStage);
            Context.SetBossVisualVisible(true);
            Context.Souls.ClearAll();
            Context.DestroyAllSubEntities();
            if (Application.isPlaying)
            {
                Context.PrewarmPools();
            }

            Context.Motor.SnapTo(transform.position);

            _fsm.ForceChangeState(DormantState);
        }

        public void BeginCombat()
        {
            EnsureInitialized();
            _combatActive = true;
            _phaseCompletedRaised = false;
            _pendingPhaseCompleted = false;
            CurrentStage = 0;
            ForcedAction = DeathAction.None;
            CurrentAction = DeathAction.None;
            _lastDispatchedAction = DeathAction.None;

            Context.IsCinematicActive = false;
            Context.IsChargingSkill = false;
            Context.HasSuperArmor = false;
            Context.IsInvulnerable = false;
            Context.SetBossCorpseOnGround(false, Context.FloorY);
            ApplyStageVisualAura(CurrentStage);
            Context.SetBossVisualVisible(true);
            Context.ClearAiLock();
            if (Application.isPlaying)
            {
                Context.PrewarmPools();
            }

            Context.Motor.SnapTo(transform.position);

            BossDeathData.EscalationStageConfig stage0 = _data.GetStage(0);
            if (stage0 != null && stage0.SicklesEnabled)
            {
                _fsm.ForceChangeState(Phase0RoamState);
            }
            else
            {
                _fsm.ForceChangeState(ActionSelectState);
            }
        }

        public Awaitable RunDefeatSequenceAsync(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (DefeatSequenceRunner != null)
            {
                return DefeatSequenceRunner(ct);
            }

            EnsureInitialized();
            _fsm.ForceChangeState(DefeatState);
            return DefeatState.RunDefeatSequenceAsync(ct);
        }

        public void AbortAndCleanup()
        {
            _combatActive = false;
            _pendingPhaseCompleted = false;
            CurrentAction = DeathAction.None;
            ForcedAction = DeathAction.None;
            _lastDispatchedAction = DeathAction.None;

            if (DormantState != null)
            {
                _fsm.ForceChangeState(DormantState);
            }

            if (Context != null)
            {
                Context.IsChargingSkill = false;
                Context.IsCinematicActive = false;
                Context.HasSuperArmor = false;
                Context.IsInvulnerable = false;
                Context.ActiveSkillInterruptCallback = null;
                Context.ClearAiLock();
                Context.ReleasePlayerChokeIfActive();
                Context.RestoreCameraAndHud(snapCamera: true, restoreBossHud: false);
                Context.SetBossRimIntensityMultiplier(1f);
                Context.DefeatLightningFx?.ClearImmediate();
                Context.CinematicLetterbox?.ResetImmediate();
                Context.DestroyAllSubEntities();
                Context.Souls.ClearAll();
                Context.Motor.StopImmediate();
                Context.Animator.ClearHitFlash();
                Context.SetBossCorpseOnGround(false, Context.FloorY);
            }

            ApplyStageVisualAura(CurrentStage);
            BossDamagePopup.ClearAllActive();
        }

        public void Tick(float dt)
        {
            if (!_initialized || dt < 0f)
            {
                return;
            }

            CurrentTickDt = dt;
            Context.Animator.Tick(dt);
            Context.Souls.TickOrbs(dt, Context.CenterPosition, Context.ChestWorldPosition);
            Context.TickManagedSubEntities(dt);

            if (_combatActive && !_phaseCompletedRaised)
            {
                TryCheckEscalation();
            }

            if (_combatActive || _fsm.Current == DormantState || _fsm.Current == DefeatState)
            {
                _fsm.Tick();
            }

            Context.Animator.SetFacing(Context.Motor.FacingDirection);
        }

        public void FixedTick(float dt)
        {
            if (!_initialized || dt <= 0f)
            {
                return;
            }

            CurrentFixedDt = dt;
            if (_combatActive || _fsm.Current == DormantState || _fsm.Current == DefeatState)
            {
                _fsm.FixedTick();
            }

            if (_combatActive && !_phaseCompletedRaised)
            {
                Context.Motor.Step(
                    dt,
                    Context.HeroHeadPosition,
                    Context.FloorY,
                    Context.ArenaLeftX,
                    Context.ArenaRightX);
                SyncTransformToMotor();
            }
        }

        public bool CanLevelUp()
        {
            if (!_initialized || !_combatActive || _phaseCompletedRaised || _data == null || _health == null)
            {
                return false;
            }

            if (Context.IsChargingSkill || Context.IsCinematicActive || CurrentAction != DeathAction.None)
            {
                return false;
            }

            if (_fsm.Current == StageScreamState)
            {
                return false;
            }

            int nextIndex = CurrentStage + 1;
            if (nextIndex >= _data.StageCount)
            {
                return false;
            }

            BossDeathData.EscalationStageConfig nextStage = _data.GetStage(nextIndex);
            if (nextStage == null || _health.Max <= 0)
            {
                return false;
            }

            float hpRatio = (float)_health.Current / _health.Max;
            return hpRatio <= nextStage.HpThresholdRatio + 1e-6f;
        }

        public bool TryCheckEscalation()
        {
            if (!CanLevelUp())
            {
                return false;
            }

            // Advance directly across all crossed HP thresholds in one scream so high burst DPS
            // cannot lock Boss Death into back-to-back stationary screams or overwrite ForcedAction.
            int targetStage = CurrentStage;
            float hpRatio = (float)_health.Current / _health.Max;
            while (targetStage + 1 < _data.StageCount)
            {
                BossDeathData.EscalationStageConfig candidate = _data.GetStage(targetStage + 1);
                if (candidate != null && hpRatio <= candidate.HpThresholdRatio + 1e-6f)
                {
                    targetStage++;
                }
                else
                {
                    break;
                }
            }

            if (targetStage <= CurrentStage)
            {
                return false;
            }

            int crossedStages = targetStage - CurrentStage;
            CurrentStage = targetStage;
            ApplyStageVisualAura(CurrentStage);
            BossDeathData.EscalationStageConfig stage = _data.GetStage(CurrentStage);
            ForcedAction = stage != null ? stage.ForcedAction : DeathAction.None;
            CurrentAction = DeathAction.None;

            int harvestPerStage = _data.SoulsHarvestedOnStageEscalation;
            if (harvestPerStage > 0 && crossedStages > 0 && !Context.Souls.IsFull)
            {
                Context.Souls.StealSoul(harvestPerStage * crossedStages, Context.HeroHeadPosition, Context.CenterPosition);
            }

            float screamDuration = stage != null ? stage.ScreamLockSeconds : 1.1f;
            StageScreamState.Configure(screamDuration);
            _fsm.ForceChangeState(StageScreamState);
            return true;
        }

        /// <summary>
        /// Applies Dead Cells Entity.hx getDiminishingFactor(74, 1, 3, 10) linear stun decay:
        /// Hit 1 = 1.0x, Hit 2 = 0.5x (resets 10s window), Hit >= 3 = 0.0x immune (does NOT reset window),
        /// multiplied by (1 - BaseStunResist = 0.1x).
        /// </summary>
        public float TryApplyStun(float rawStunDuration)
        {
            if (!_initialized || rawStunDuration <= 0f || _phaseCompletedRaised || _data == null)
            {
                return 0f;
            }

            if (Context.HasSuperArmor || Context.IsCinematicActive || _fsm.Current == StageScreamState)
            {
                return 0f;
            }

            float now = Now;
            if (_stunHitCount > 0 && now >= _stunWindowExpiresAt)
            {
                _stunHitCount = 0;
            }

            int startHit = Mathf.Max(1, _data.DiminishingStartHit);
            int immuneHit = Mathf.Max(startHit + 1, _data.DiminishingImmuneHit);
            int hitNumber = _stunHitCount + 1;

            float diminishingFactor;
            if (hitNumber >= immuneHit)
            {
                // Immune on 3rd hit within 10s window; preserve _stunWindowExpiresAt without resetting it!
                _stunHitCount = hitNumber;
                return 0f;
            }

            if (hitNumber <= startHit)
            {
                diminishingFactor = 1f;
            }
            else
            {
                diminishingFactor = (float)(immuneHit - hitNumber) / (immuneHit - startHit);
            }

            _stunHitCount = hitNumber;
            _stunWindowExpiresAt = now + _data.DiminishingWindowSeconds;

            float effectiveStun = rawStunDuration * Mathf.Clamp01(1f - _data.BaseStunResist) * diminishingFactor;
            if (effectiveStun <= 1e-5f)
            {
                return 0f;
            }

            CurrentAction = DeathAction.None;
            Context.InterruptActiveSkill();
            Context.Motor.ResetForSkillCharge(zeroVelocity: true);
            StunnedState.Configure(effectiveStun);
            _fsm.ForceChangeState(StunnedState);
            return effectiveStun;
        }

        public DeathAction ChooseNextAction(float distanceToHero, Func<int, int> randomInt = null)
        {
            if (!_initialized || _data == null || _phaseCompletedRaised)
            {
                return DeathAction.None;
            }

            if (ForcedAction != DeathAction.None)
            {
                DeathAction forced = ForcedAction;
                ForcedAction = DeathAction.None;
                return forced;
            }

            if (Context.Souls.IsFull &&
                Context.IsSkillUnlocked(DeathSkillId.SoulUltimate) &&
                Context.IsSkillReady(DeathSkillId.SoulUltimate))
            {
                return DeathAction.SoulUltimate;
            }

            int candidateCount = 0;
            int totalWeight = 0;

            // Death.hx:2934-2941: ScytheCombo else-if ScytheThrow mutual exclusion when ScytheCombo is ready
            if (Context.IsSkillUnlocked(DeathSkillId.ScytheCombo) &&
                Context.IsSkillReady(DeathSkillId.ScytheCombo) &&
                _data.ScytheCombo.SelectionWeight > 0)
            {
                AddCandidate(ref candidateCount, ref totalWeight, DeathAction.ScytheCombo, _data.ScytheCombo.SelectionWeight);
            }
            else if (Context.IsSkillUnlocked(DeathSkillId.ScytheThrow) &&
                     Context.IsSkillReady(DeathSkillId.ScytheThrow) &&
                     _data.ScytheThrow.SelectionWeight > 0)
            {
                AddCandidate(ref candidateCount, ref totalWeight, DeathAction.ScytheThrow, _data.ScytheThrow.SelectionWeight);
            }

            if (Context.IsSkillUnlocked(DeathSkillId.BigScytheAtkDown) &&
                Context.IsSkillReady(DeathSkillId.BigScytheAtkDown) &&
                _data.BigScytheAtkDown.SelectionWeight > 0)
            {
                AddCandidate(ref candidateCount, ref totalWeight, DeathAction.BigScytheAttack, _data.BigScytheAtkDown.SelectionWeight);
            }

            if (distanceToHero > _data.SoulShot.MinRangeUnits &&
                Context.IsSkillUnlocked(DeathSkillId.SoulShot) &&
                Context.IsSkillReady(DeathSkillId.SoulShot) &&
                _data.SoulShot.SelectionWeight > 0)
            {
                AddCandidate(ref candidateCount, ref totalWeight, DeathAction.SoulShot, _data.SoulShot.SelectionWeight);
            }

            if (Context.IsSkillUnlocked(DeathSkillId.SoulBlast) &&
                Context.IsSkillReady(DeathSkillId.SoulBlast) &&
                _data.SoulBlast.SelectionWeight > 0)
            {
                AddCandidate(ref candidateCount, ref totalWeight, DeathAction.SoulBlast, _data.SoulBlast.SelectionWeight);
            }

            if (candidateCount == 0 || totalWeight <= 0)
            {
                return DeathAction.None;
            }

            // Last-action anti-repeat: when at least one other ready action exists, suppress back-to-back
            // repeats (preventing short-cooldown skills like SoulBlast from spamming endlessly).
            if (_lastDispatchedAction != DeathAction.None && candidateCount > 1)
            {
                int adjustedTotal = 0;
                for (int i = 0; i < candidateCount; i++)
                {
                    if (_candidateScratch[i].Action == _lastDispatchedAction)
                    {
                        _candidateScratch[i].Weight = 0;
                    }

                    adjustedTotal += _candidateScratch[i].Weight;
                }

                if (adjustedTotal > 0)
                {
                    totalWeight = adjustedTotal;
                }
            }

            int roll = randomInt != null
                ? Mathf.Clamp(randomInt(totalWeight), 0, totalWeight - 1)
                : UnityEngine.Random.Range(0, totalWeight);

            int cumulative = 0;
            for (int i = 0; i < candidateCount; i++)
            {
                if (_candidateScratch[i].Weight <= 0)
                {
                    continue;
                }

                cumulative += _candidateScratch[i].Weight;
                if (roll < cumulative)
                {
                    return _candidateScratch[i].Action;
                }
            }

            for (int i = candidateCount - 1; i >= 0; i--)
            {
                if (_candidateScratch[i].Weight > 0)
                {
                    return _candidateScratch[i].Action;
                }
            }

            return _candidateScratch[candidateCount - 1].Action;
        }

        public float NextRandom(float minInclusive, float maxInclusive)
        {
            float lo = Mathf.Min(minInclusive, maxInclusive);
            float hi = Mathf.Max(minInclusive, maxInclusive);
            if (RandomRange != null)
            {
                return Mathf.Clamp(RandomRange(lo, hi), lo, hi);
            }

            return UnityEngine.Random.Range(lo, hi);
        }

        internal void TransitionToAfterScreamOrStun()
        {
            if (!_combatActive || _phaseCompletedRaised)
            {
                return;
            }

            BossDeathData.EscalationStageConfig stage = _data != null ? _data.GetStage(CurrentStage) : null;
            if (CurrentStage == 0 && stage != null && stage.SicklesEnabled)
            {
                _fsm.ForceChangeState(Phase0RoamState);
            }
            else
            {
                _fsm.ForceChangeState(ActionSelectState);
            }
        }

        internal void SyncTransformToMotor()
        {
            Vector2 pos = Context.Motor.Position;
            transform.position = new Vector3(pos.x, pos.y, transform.position.z);
        }

        private void AddCandidate(ref int count, ref int totalWeight, DeathAction action, int weight)
        {
            _candidateScratch[count] = new WeightedAction
            {
                Action = action,
                Weight = weight
            };
            count++;
            totalWeight += weight;
        }

        private void EnsureInitialized()
        {
            if (!_initialized)
            {
                if (_data == null)
                {
                    _data = ScriptableObject.CreateInstance<BossDeathData>();
                }

                InitializeCore(_data, _bounds, _player);
            }
        }

        private void InitializeCore(BossDeathData data, DeathArenaBounds bounds, PlayerController player)
        {
            UnhookHealthEvents();
            if (Context != null)
            {
                Context.Souls.ClearAll();
                Context.DestroyAllSubEntities();
                Context.DestroyPools();
            }

            _data = data;
            _bounds = bounds != null ? bounds : _bounds;
            _player = player != null ? player : _player;

            if (_health == null)
            {
                _health = GetComponent<Health>();
            }

            if (_visualRenderer == null)
            {
                _visualRenderer = GetComponentInChildren<SpriteRenderer>();
            }

            if (_visualAnimator == null)
            {
                _visualAnimator = GetComponentInChildren<Animator>();
            }

            if (_hurtboxCollider != null && _data != null)
            {
                _hurtboxCollider.size = new Vector2(_data.HitboxWidthUnits, _data.HitboxHeightUnits);
                _hurtboxCollider.offset = Vector2.zero;
            }

            // Invariant: Boss_Death Health._invulnerabilityAfterHit == 0f (zero OnHitGlobalShield)
            _health.Initialize(_data.MaxHealth, invulnerabilityAfterHit: 0f);
            _health.DamageFilter = FilterIncomingDamage;
            _health.DamageAmountModifier = ModifyIncomingDamage;
            _health.LethalInterceptor = OnLethalDamageIntercepted;
            _health.Damaged += OnBossDamaged;

            var motor = new DeathMovementMotor(_data, transform.position);
            var animatorBridge = new DeathAnimatorBridge(_visualAnimator, _visualRenderer);
            var soulTracker = new DeathSoulTracker(_data);

            if (_bossRimLight == null)
            {
                Transform rimTr = transform.Find("BossRimLight");
                if (rimTr != null)
                {
                    rimTr.TryGetComponent(out _bossRimLight);
                }
            }

            if (_cloakWisps == null)
            {
                Transform wispsTr = transform.Find("CloakWisps");
                if (wispsTr != null)
                {
                    wispsTr.TryGetComponent(out _cloakWisps);
                }
            }

            if (_chestVortexHalo == null)
            {
                Transform vortexTr = transform.Find("ChestAnchor/ChestVortexHalo");
                if (vortexTr != null)
                {
                    vortexTr.TryGetComponent(out _chestVortexHalo);
                }
            }

            if (_arenaFloorMist == null && gameObject.activeInHierarchy)
            {
                _arenaFloorMist = DeathContext.FindArenaFloorMistInScene(gameObject.scene);
            }

            Context = new DeathContext(
                this,
                _data,
                _health,
                motor,
                animatorBridge,
                soulTracker,
                _bounds,
                _player,
                _vfx,
                _hitStop,
                _cameraFollow,
                _sfxSource)
            {
                BossHealthBarHud = _bossHealthBarHud,
                ScreenFlashOverlay = _screenFlashOverlay,
                UltiDarkness = _ultiDarkness,
                UltiDarknessBackdrop = _ultiDarknessBackdrop,
                ArenaFloorMist = _arenaFloorMist,
                UltiEdgeVignette = _ultiEdgeVignette,
                ChestVortexHalo = _chestVortexHalo,
                CloakWisps = _cloakWisps,
                BossRimLight = _bossRimLight,
                CinematicLetterbox = _cinematicLetterbox,
                DefeatLightningFx = _defeatLightningFx,
                HurtboxCollider = _hurtboxCollider,
                ArenaWalls = _arenaWalls,
                BossDoor = _bossDoor,
                RunSession = _runSession,
                PlayerTargetMask = _playerTargetMask,
                ScythePrefab = _scythePrefab,
                SicklePrefab = _sicklePrefab,
                ChainPrefab = _chainPrefab,
                HomingSoulPrefab = _homingSoulPrefab,
                SoulOrbPrefab = _soulOrbPrefab
            };

            Context.SetUltiDarknessAlpha(0f);

            soulTracker.OrbSpawner = Context.SpawnSoulOrb;
            soulTracker.OrbReleaser = Context.ReleaseSoulOrb;
            Context.SickleWaveSpawner = (spawnPos, _) => Context.SpawnSickle(
                spawnPos,
                onHitTarget: (targetHealth, _) =>
                {
                    if (Context.Player != null && targetHealth == Context.Player.Health)
                    {
                        Context.Souls.StealSoul(1, Context.HeroHeadPosition, Context.CenterPosition);
                    }
                });

            DormantState = new DeathDormantState(Context);
            Phase0RoamState = new DeathPhase0RoamState(Context);
            StageScreamState = new DeathStageScreamState(Context);
            StunnedState = new DeathStunnedState(Context);
            ActionSelectState = new DeathActionSelectState(Context);

            ScytheComboState = new DeathScytheComboState(Context);
            BigScytheSweepState = new DeathBigScytheSweepState(Context);
            ScytheThrowState = new DeathScytheThrowState(Context);
            SoulShotState = new DeathSoulShotState(Context);
            SoulBlastState = new DeathSoulBlastState(Context);
            SoulUltimateState = new DeathSoulUltimateState(Context);
            DefeatState = new DeathDefeatState(Context);

            _actionStates.Clear();
            RegisterActionState(DeathAction.ScytheCombo, ScytheComboState);
            RegisterActionState(DeathAction.BigScytheAttack, BigScytheSweepState);
            RegisterActionState(DeathAction.ScytheThrow, ScytheThrowState);
            RegisterActionState(DeathAction.SoulShot, SoulShotState);
            RegisterActionState(DeathAction.SoulBlast, SoulBlastState);
            RegisterActionState(DeathAction.SoulUltimate, SoulUltimateState);

            _initialized = true;
            _combatActive = false;
            _phaseCompletedRaised = false;
            _pendingPhaseCompleted = false;
            CurrentStage = 0;
            ForcedAction = DeathAction.None;
            CurrentAction = DeathAction.None;
            _lastDispatchedAction = DeathAction.None;
            _lastHitImpactSfxTime = float.NegativeInfinity;
            HitImpactSfxPlayCount = 0;
            LastHitImpactSfxPitch = 1f;
            ApplyStageVisualAura(CurrentStage);

            _fsm.ForceChangeState(DormantState);
        }

        public void ApplyStageVisualAura(int stage)
        {
            if (_bossRimLight != null)
            {
                if (stage >= 3)
                {
                    _bossRimLight.color = Stage3RimColor;
                    _bossRimLight.intensity = 1.35f;
                    _bossRimLight.pointLightOuterRadius = 4.6f;
                }
                else if (stage >= 2)
                {
                    _bossRimLight.color = Stage2RimColor;
                    _bossRimLight.intensity = 1.25f;
                    _bossRimLight.pointLightOuterRadius = 4.4f;
                }
                else
                {
                    _bossRimLight.color = Stage0RimColor;
                    _bossRimLight.intensity = 1.15f;
                    _bossRimLight.pointLightOuterRadius = 4.2f;
                }

                Context?.SyncBaseBossRimIntensity(_bossRimLight.intensity);
            }

            if (_cloakWisps != null)
            {
                var emission = _cloakWisps.emission;
                emission.rateOverTime = stage >= 3 ? 16f : (stage >= 2 ? 12f : 8f);
            }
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
            if (_fsm != null && _fsm.Current == StageScreamState && info.Amount > 1)
            {
                int mitigated = Mathf.Min(info.Amount - 1, Mathf.FloorToInt(info.Amount * ScreamDamageReductionRatio));
                return Mathf.Max(1, info.Amount - mitigated);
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
                // Invoked by Health.TakeDamage strictly AFTER Current = 1 and Changed(1, Max) have completed!
                _pendingPhaseCompleted = false;
                PhaseCompleted?.Invoke(this);
                return;
            }

            if (_phaseCompletedRaised || Context == null)
            {
                return;
            }

            // StageScream damage reduction is already applied pre-deduction via Health.DamageAmountModifier.
            int effectiveAmount = info.Amount;

            // Note: OnBossDamaged also fires after LethalInterceptor returns true (with _phaseCompletedRaised == true above),
            // so normal hit feedback only runs while Phase 1 is still active.
            Context.Animator.PulseHitFlash(0.08f);
            PlayMeleeHitImpactSfx(info.IsCritical);
            Vector3 popupPos = new Vector3(
                Context.CenterPosition.x,
                Context.CenterPosition.y + 1.25f,
                transform.position.z);
            BossDamagePopup.Spawn(popupPos, effectiveAmount, info.Direction, info.IsCritical);

            if (_hitStop != null && _hitStop.isActiveAndEnabled)
            {
                _hitStop.Trigger(info.IsCritical ? 0.045f : 0.02f);
            }

            if (info.Stun > 0f)
            {
                TryApplyStun(info.Stun);
            }

            TryCheckEscalation();
        }

        private void PlayMeleeHitImpactSfx(bool isCritical)
        {
            float now = Clock != null ? Clock() : Time.unscaledTime;
            if (now - _lastHitImpactSfxTime < HitImpactSfxCooldownSeconds)
            {
                return;
            }

            _lastHitImpactSfxTime = now;
            float pitch = NextRandom(HitImpactPitchMin, HitImpactPitchMax);
            LastHitImpactSfxPitch = pitch;

            AudioClip clip = ProceduralSfxLibrary.GetClip(isCritical ? SfxId.ShieldClang : SfxId.ArrowHit);
            if (clip == null)
            {
                return;
            }

            AudioSource impactSource = ResolveHitImpactSfxSource();
            if (impactSource != null && impactSource.isActiveAndEnabled)
            {
                impactSource.pitch = pitch;
                impactSource.PlayOneShot(clip, isCritical ? 0.85f : 0.72f);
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

            // Health.cs invokes LethalInterceptor before assigning Current = 1 and firing Changed(1, Max);
            // defer PhaseCompleted?.Invoke(this) to OnBossDamaged (4 lines later in Health.TakeDamage) so all
            // subscribers observe Health.Current == 1 and updated BossHealthBarHud state!
            _phaseCompletedRaised = true;
            _pendingPhaseCompleted = true;
            _combatActive = false;
            CurrentAction = DeathAction.None;
            ForcedAction = DeathAction.None;
            _lastDispatchedAction = DeathAction.None;

            if (DormantState != null)
            {
                _fsm.ForceChangeState(DormantState);
            }

            if (Context != null)
            {
                Context.IsChargingSkill = false;
                Context.IsInvulnerable = false;
                Context.ActiveSkillInterruptCallback = null;
                Context.ClearAiLock();
                Context.ReleasePlayerChokeIfActive();
                Context.RestoreCameraAndHud(snapCamera: true, restoreBossHud: false);
                Context.IsCinematicActive = true;
                Context.HasSuperArmor = true;
                Context.DestroyAllSubEntities();
                Context.Souls.ClearAll();
                Context.Motor.StopImmediate();
                Context.Animator.ClearHitFlash();
                Context.SetBossCorpseOnGround(false, Context.FloorY);
            }

            BossDamagePopup.ClearAllActive();

            // Strictly raise PhaseCompleted once (in OnBossDamaged after Current=1) and NEVER call RunSession.CompleteRun()!
            return true;
        }
    }
}
