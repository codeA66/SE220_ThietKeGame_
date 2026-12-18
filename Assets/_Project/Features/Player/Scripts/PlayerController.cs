using DeadCells.Combat;
using DeadCells.Core;
using DeadCells.Core.Audio;
using DeadCells.Player.StateMachine;
using UnityEngine;

namespace DeadCells.Player
{
    public enum PlayerCutscenePose
    {
        Neutral = 0,
        Flinch = 1,
        BraceCrouch = 2
    }

    /// <summary>
    /// Owns the player FSM and drives it from Update/FixedUpdate. Movement logic lives in the states.
    /// Routes Health events into the Hurt / Dead states.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D))]
    public class PlayerController : MonoBehaviour, IStaggerable
    {
        [SerializeField] private PlayerMovementConfig _config;
        [SerializeField] private PlayerInputReader _input;
        [SerializeField] private PlayerAnimatorBridge _animator;
        [SerializeField] private SpriteRenderer _sprite;
        [SerializeField] private LayerMask _groundMask;
        [Tooltip("Layers the player passes through while rolling (enemies).")]
        [SerializeField] private LayerMask _rollPassThroughMask;
        [Tooltip("Layers of chain / vine triggers the player can climb.")]
        [SerializeField] private LayerMask _climbableMask;

        [Header("Combat")]
        [SerializeField] private Health _health;
        [SerializeField] private WeaponData _weapon;
        [SerializeField] private PlayerBow _bow;
        [SerializeField] private StarterWeaponPickup[] _starterWeaponPickups = System.Array.Empty<StarterWeaponPickup>();
        [SerializeField] private StarterWeaponPickup[] _variantWeaponPickups = System.Array.Empty<StarterWeaponPickup>();
        [Tooltip("Layers the player's attacks can hit.")]
        [SerializeField] private LayerMask _attackTargets;
        [Tooltip("Respawn at the start position without resetting the scene.")]
        [SerializeField] private bool _autoRespawn = true;
        [Tooltip("Seconds before an automatic respawn.")]
        [SerializeField] private float _respawnDelay = 1.5f;
        [SerializeField] private PowerScrollInteraction _powerScrolls;

        [Header("Spawn Intro")]
        [Tooltip("Head that drops and crawls to the body on scene start. Leave empty to skip the intro.")]
        [SerializeField] private PlayerSpawnHead _spawnHead;

        private Rigidbody2D _body;
        private PlayerContext _context;
        private PlayerStateMachine _machine;
        private Vector2 _spawnPoint;
        private float _respawnAt = -1f;
        private float _briefInvulnerabilityRemaining;
        private PlayerCutscenePose _cutscenePose;
        private StarterWeaponPickup _focusedPickup;

        public PlayerContext Context => _context;
        public IPlayerState CurrentState => _machine?.Current;
        public Health Health => _health;
        public PlayerWeaponLoadout Weapons => _context?.Weapons;
        public PlayerRunStats RunStats { get; private set; }
        public PlayerFlaskInventory Flasks { get; private set; }
        public PlayerCutscenePose CurrentCutscenePose => _cutscenePose;
        public event System.Action<int> Staggered;

        public readonly struct RunProgress
        {
            public readonly PlayerRunStats.Progress Stats;
            public readonly PlayerWeaponLoadout.Progress Weapons;
            public readonly PlayerFlaskInventory.Progress Flasks;

            public RunProgress(PlayerRunStats.Progress stats, PlayerWeaponLoadout.Progress weapons)
                : this(
                    stats,
                    weapons,
                    new PlayerFlaskInventory.Progress(
                        PlayerFlaskInventory.DefaultStartingFlasks,
                        PlayerFlaskInventory.DefaultStartingFlasks))
            {
            }

            public RunProgress(
                PlayerRunStats.Progress stats,
                PlayerWeaponLoadout.Progress weapons,
                PlayerFlaskInventory.Progress flasks)
            {
                Stats = stats;
                Weapons = weapons;
                Flasks = flasks;
            }
        }

        public RunProgress CaptureRunProgress() => new RunProgress(
            RunStats.CaptureProgress(),
            Weapons.CaptureProgress(),
            Flasks != null
                ? Flasks.CaptureProgress()
                : new PlayerFlaskInventory.Progress(
                    PlayerFlaskInventory.DefaultStartingFlasks,
                    PlayerFlaskInventory.DefaultStartingFlasks));

        public void RestoreRunProgress(RunProgress progress)
        {
            RunStats.RestoreProgress(progress.Stats);
            Weapons.RestoreProgress(progress.Weapons);
            Flasks?.RestoreProgress(progress.Flasks);
            foreach (var pickup in _starterWeaponPickups)
            {
                if (pickup != null && Weapons.Owns(pickup.Slot))
                    pickup.gameObject.SetActive(false);
            }
        }

        private void Awake()
        {
            _body = GetComponent<Rigidbody2D>();
            var collider = GetComponent<BoxCollider2D>();
            _context = new PlayerContext(_body, collider, _sprite, _groundMask, _rollPassThroughMask, _climbableMask, _config, _input, _animator);
            RunStats = new PlayerRunStats(_health);
            Flasks = new PlayerFlaskInventory(_health);
            RunStats.Changed += SyncRunStatsToCombatSystems;
            SyncRunStatsToCombatSystems();
            Flasks.DrinkCompleted += OnFlaskDrinkCompleted;
            _context.Combat = new PlayerCombat(transform, collider, _weapon, _attackTargets, RunStats, _context.SolidWallMask);
            if (_bow == null)
                throw new System.InvalidOperationException("PlayerController requires its PlayerBow reference.");
            _bow.Initialize(_attackTargets, _groundMask, RunStats);
            _context.Bow = _bow;
            _context.Weapons = new PlayerWeaponLoadout(_starterWeaponPickups.Length == 0);
            _machine = new PlayerStateMachine(_context);
            _spawnPoint = _body.position;

            _context.Combat.TargetHit += OnMeleeTargetHit;
            _context.Combat.TargetHit += OnPlayerCombatTargetHit;
            _context.Bow.HitDealt += OnPlayerBowHitDealt;
            _context.PerfectDodged += OnPerfectDodged;
            _health.RallyEnabled = true;
            _health.DamageFilter = FilterDamage;
            _health.Damaged += OnDamaged;
            _health.Died += OnDied;
        }

        private void OnDisable()
        {
            RestorePlayerControlAndPhysics();
        }

        private void OnDestroy()
        {
            RestorePlayerControlAndPhysics();
            if (RunStats != null)
                RunStats.Changed -= SyncRunStatsToCombatSystems;
            if (Flasks != null)
            {
                Flasks.CancelDrink();
                Flasks.DrinkCompleted -= OnFlaskDrinkCompleted;
            }
            if (_context != null)
            {
                _context.PerfectDodged -= OnPerfectDodged;
                if (_context.Combat != null)
                {
                    _context.Combat.TargetHit -= OnMeleeTargetHit;
                    _context.Combat.TargetHit -= OnPlayerCombatTargetHit;
                }
                if (_context.Bow != null)
                    _context.Bow.HitDealt -= OnPlayerBowHitDealt;
            }
            if (_health == null)
                return;
            _health.DamageFilter = null;
            _health.Damaged -= OnDamaged;
            _health.Died -= OnDied;
        }

        private void OnMeleeTargetHit(Health victim, DamageInfo _)
        {
            if (victim != null)
                _bow.ExtractArrowsFrom(victim);
        }

        private void SyncRunStatsToCombatSystems()
        {
            if (RunStats == null)
                return;

            if (_health != null)
            {
                _health.SetDamageReduction(RunStats.SurvivalDamageReduction);
                _health.SetRallyHealMultiplier(RunStats.SurvivalRecoveryMultiplier);
            }

            Flasks?.SetHealMultiplier(RunStats.SurvivalRecoveryMultiplier);
        }

        private void OnPlayerCombatTargetHit(Health victim, DamageInfo info) => TryRecoverRallyFromHit(info);

        private void OnPlayerBowHitDealt(DamageInfo info) => TryRecoverRallyFromHit(info);

        private void TryRecoverRallyFromHit(in DamageInfo info)
        {
            if (_health == null)
                return;
            int healed = _health.RecoverRallyFromHit(info.Amount, info.IsCritical);
            if (healed > 0)
                CombatFeedbackBus.EmitPlayerRallyHealed(transform.position + Vector3.up, healed);
        }

        private void OnPerfectDodged() => _health?.ExtendRallyGrace();

        private void Start()
        {
            if (_machine.Current != null)
                return;
            if (_config.PlaySpawnIntro && _spawnHead != null)
            {
                _machine.ChangeState(_machine.Spawn);
                _spawnHead.Play(_context);
                return;
            }
            _machine.ChangeState(_machine.Idle);
        }

        public bool IsInScriptedSequence => _machine != null && _machine.Current == _machine.ScriptedWalk;
        public bool HasArrivedAtScriptedTarget => _machine != null && _machine.ScriptedWalk.HasArrived;
        public bool IsInForcedLock => _machine != null && (_machine.Current == _machine.Choke || _machine.Current == _machine.ForcedDive);
        public bool IsForcedDiveLanded => _machine != null && _machine.ForcedDive != null && _machine.ForcedDive.HasLanded;
        public bool IsPostCutsceneGraceActive => _briefInvulnerabilityRemaining > 0f;

        public void GrantBriefInvulnerability(float duration)
        {
            _briefInvulnerabilityRemaining = Mathf.Max(_briefInvulnerabilityRemaining, Mathf.Max(0f, duration));
        }

        public void AdvancePostCutsceneGrace(float unscaledDt)
        {
            if (MenuPauseState.IsPaused)
                return;
            if (_briefInvulnerabilityRemaining > 0f)
                _briefInvulnerabilityRemaining = Mathf.Max(0f, _briefInvulnerabilityRemaining - Mathf.Max(0f, unscaledDt));
        }

        public void SetCutscenePose(PlayerCutscenePose pose)
        {
            _cutscenePose = pose;
            if (_animator == null || !_animator.isActiveAndEnabled)
                return;

            switch (pose)
            {
                case PlayerCutscenePose.Flinch:
                    _animator.SetCrouching(false);
                    _animator.SetHurt(true);
                    break;
                case PlayerCutscenePose.BraceCrouch:
                    _animator.SetHurt(false);
                    _animator.SetCrouching(true);
                    break;
                default:
                    _animator.SetHurt(false);
                    _animator.SetCrouching(false);
                    break;
            }
        }

        public void ClearCutscenePose()
        {
            SetCutscenePose(PlayerCutscenePose.Neutral);
        }

        public void ApplyNonDamagingKnockback(float directionX, float distanceUnits, float durationSeconds = 0.22f)
        {
            if (_context == null || (_health != null && !_health.IsAlive))
                return;
            if (IsInScriptedSequence || IsInForcedLock)
                return;
            if (float.IsNaN(directionX) || float.IsNaN(distanceUnits) || float.IsNaN(durationSeconds))
                return;
            if (Mathf.Abs(directionX) < 0.0001f || distanceUnits <= 0f || durationSeconds <= 0f)
                return;

            float sign = directionX > 0f ? 1f : -1f;
            float v0 = (2f * distanceUnits) / durationSeconds;
            _context.ApplyExternalHorizontalPush(sign * v0, durationSeconds);
        }

        public void BeginChokeLock(Vector2 anchorPosition, int facingDirection)
        {
            if (_machine == null || _context == null)
                return;
            Flasks?.CancelDrink();
            _machine.Choke.Configure(anchorPosition, facingDirection);
            _machine.ForceChangeState(_machine.Choke);
            transform.position = new Vector3(anchorPosition.x, anchorPosition.y, transform.position.z);
            Physics2D.SyncTransforms();
        }

        public void EndChokeLock()
        {
            if (_machine == null || _context == null)
                return;
            if (_machine.Current == _machine.Choke)
                RestorePlayerControlAndPhysics();
        }

        public void BeginForcedDive(float diveSpeed, bool noclipGround)
        {
            if (_machine == null || _context == null)
                return;
            Flasks?.CancelDrink();
            _machine.ForcedDive.Configure(diveSpeed, noclipGround);
            _machine.ForceChangeState(_machine.ForcedDive);
        }

        public void EndForcedDive()
        {
            if (_machine == null || _context == null)
                return;
            if (_machine.Current == _machine.ForcedDive)
                RestorePlayerControlAndPhysics();
        }

        public void RestorePlayerControlAndPhysics()
        {
            _briefInvulnerabilityRemaining = 0f;
            ClearCutscenePose();

            bool isAlive = _health == null || _health.IsAlive;
            if (_machine != null &&
                (_machine.Current == _machine.Choke ||
                 _machine.Current == _machine.ForcedDive ||
                 _machine.Current == _machine.ScriptedWalk))
            {
                _context?.RestoreDefaultPhysics();
                if (_body != null && _context != null)
                    _context.RefreshFrame();
                _machine.ForceChangeState(isAlive ? _machine.ResolveDefaultState() : _machine.Dead);
            }

            _context?.RestoreDefaultPhysics();
            if (_input != null && !_input.enabled && isAlive && !MenuPauseState.IsPaused)
                _input.enabled = true;
        }

        public void EnterTransitionLock()
        {
            if (_machine == null || _context == null)
                return;
            Flasks?.CancelDrink();
            _context.ClearExternalPush();
            _machine.ScriptedWalk.ConfigureHold();
            if (_machine.Current != _machine.ScriptedWalk)
                _machine.ForceChangeState(_machine.ScriptedWalk);
            if (_body != null)
                _body.linearVelocity = new Vector2(0f, _body.linearVelocity.y);
        }

        public void BeginScriptedWalk(float targetX, float speedMultiplier = 0.38f)
        {
            if (_machine == null || _context == null)
                return;
            Flasks?.CancelDrink();
            _context.ClearExternalPush();
            _machine.ScriptedWalk.ConfigureWalk(targetX, speedMultiplier);
            if (_machine.Current != _machine.ScriptedWalk)
                _machine.ForceChangeState(_machine.ScriptedWalk);
        }

        public void BeginScriptedBackstep(float targetX, int lockedFacing, float speedMultiplier = 0.65f)
        {
            if (_machine == null || _context == null)
                return;
            Flasks?.CancelDrink();
            _context.ClearExternalPush();
            int resolvedFacing = lockedFacing == 0 ? _context.FacingDirection : (lockedFacing > 0 ? 1 : -1);
            _machine.ScriptedWalk.ConfigureBackstep(targetX, resolvedFacing, speedMultiplier);
            if (_machine.Current != _machine.ScriptedWalk)
                _machine.ForceChangeState(_machine.ScriptedWalk);
            else
                _context.Face(resolvedFacing);
        }

        public void EndScriptedSequence()
        {
            if (_machine == null || _context == null)
                return;
            ClearCutscenePose();
            if (_machine.Current == _machine.ScriptedWalk)
                _machine.ForceChangeState(_health != null && _health.IsAlive ? _machine.Idle : _machine.Dead);
        }

        public void TeleportTo(Vector2 position, int facingDirection)
        {
            _context?.ClearExternalPush();
            if (_body != null)
            {
                _body.position = position;
                _body.linearVelocity = Vector2.zero;
            }
            transform.position = new Vector3(position.x, position.y, transform.position.z);
            if (_context != null && facingDirection != 0)
                _context.Face(facingDirection > 0 ? 1 : -1);
            Physics2D.SyncTransforms();
        }

        private void Update()
        {
            if (!MenuPauseState.IsPaused)
                AdvancePostCutsceneGrace(Time.unscaledDeltaTime);

            if (_respawnAt >= 0f && Time.time >= _respawnAt)
                Respawn();

            if (_input != null && _input.isActiveAndEnabled)
                _input.Poll();

            if (IsInForcedLock)
            {
                Flasks?.CancelDrink();
                _context.RefreshFrame();
                _machine.Tick();
                bool diveLanded = _machine.Current == _machine.ForcedDive && _machine.ForcedDive.HasLanded;
                float diveVelY = (_machine.Current == _machine.ForcedDive && !_machine.ForcedDive.HasLanded)
                    ? -_machine.ForcedDive.DiveSpeed
                    : 0f;
                _animator?.SetLocomotion(0f, diveLanded, diveVelY);
                return;
            }

            if (_input == null || !_input.isActiveAndEnabled)
                return;

            if (RunStats.BlocksGameplayInput)
            {
                Flasks?.CancelDrink();
                return;
            }

            _context.RefreshFrame();
            if (IsInScriptedSequence)
            {
                Flasks?.CancelDrink();
                _machine.Tick();
                _animator.SetLocomotion(Mathf.Abs(_body.linearVelocity.x), _context.IsGrounded, _body.linearVelocity.y);
                return;
            }

            if (_powerScrolls != null && _powerScrolls.Tick(_body.position, CanReadScroll(), _input.InteractPressed, RunStats))
            {
                Flasks?.CancelDrink();
                return;
            }

            bool flaskBlocked = !_health.IsAlive || Time.timeScale <= 0f || RunStats.BlocksGameplayInput || IsInScriptedSequence || IsInForcedLock;
            bool startedDrinkThisFrame = _input.UseFlaskPressed && (Flasks?.TryStartDrink(flaskBlocked) ?? false);
            if (!startedDrinkThisFrame)
                Flasks?.TickDrink(Time.deltaTime);

            UpdateWeaponPickup();
            UpdateWeaponSelection();
            _machine.Tick();
            _animator.SetLocomotion(Mathf.Abs(_body.linearVelocity.x), _context.IsGrounded, _body.linearVelocity.y);
        }

        private void FixedUpdate()
        {
            _context?.TickExternalPush(Time.fixedDeltaTime);
            _machine.FixedTick();
        }

        private bool CanReadScroll() => _health.IsAlive && _context.IsGrounded &&
            (_machine.Current == _machine.Idle || _machine.Current == _machine.Run || _machine.Current == _machine.Crouch);

        private void UpdateWeaponPickup()
        {
            StarterWeaponPickup nearest = null;
            float bestDistance = float.PositiveInfinity;
            if (_health.IsAlive && _machine.Current != _machine.Spawn && _machine.Current != _machine.Hurt)
            {
                Vector2 position = _body.position;
                nearest = FindNearestPickup(_starterWeaponPickups, position, ref bestDistance);
                if (CanReadScroll())
                    nearest = FindNearestPickup(_variantWeaponPickups, position, ref bestDistance) ?? nearest;
            }

            if (nearest != _focusedPickup)
            {
                if (_focusedPickup != null)
                    _focusedPickup.SetFocused(false);
                _focusedPickup = nearest;
                if (_focusedPickup != null)
                    _focusedPickup.SetFocused(true);
            }

            if (_input.InteractPressed && _focusedPickup != null && _focusedPickup.TryCollect(Weapons))
            {
                if (_focusedPickup.IsVariant)
                    _context.ClearComboCarry();
                _focusedPickup = null;
            }
        }

        private static StarterWeaponPickup FindNearestPickup(StarterWeaponPickup[] pickups, Vector2 position, ref float bestDistance)
        {
            StarterWeaponPickup nearest = null;
            foreach (var pickup in pickups)
            {
                if (pickup == null || !pickup.TryGetDistance(position, out float distance) || distance >= bestDistance)
                    continue;
                nearest = pickup;
                bestDistance = distance;
            }
            return nearest;
        }

        private void UpdateWeaponSelection()
        {
            if (!_health.IsAlive)
                return;
            if (_machine.Current is StateMachine.States.PlayerAttackState attackState
                && (!attackState.CanWeaponSwapCancel || attackState.IsInRecoveryOrActiveLock))
                return;
            if (_machine.Current is StateMachine.States.PlayerBowAttackState bowAttackState && !bowAttackState.CanWeaponSwapCancel)
                return;
            PlayerWeaponSlot slot;
            if (_input.EquipSwordPressed)
                slot = PlayerWeaponSlot.Sword;
            else if (_input.EquipBowPressed)
                slot = PlayerWeaponSlot.Bow;
            else
                return;

            if (!_context.Weapons.Equip(slot))
                return;
            _context.ClearComboCarry();
            if (_machine.Current != _machine.Attack && _machine.Current != _machine.BowAttack)
                return;

            _machine.ForceChangeState(_machine.ResolveDefaultState());
        }

        /// <summary>
        /// Rolling ignores hits; a hit during the perfect-dodge window counts as a perfect dodge.
        /// </summary>
        private bool FilterDamage(DamageInfo info)
        {
            if (RunStats.IsChoosing || IsInScriptedSequence || IsInForcedLock || IsPostCutsceneGraceActive)
                return false;

            if (_context.IsPerfectDodgeWindowOpen && _context.TryRegisterPerfectDodge())
                return false;
            return !_context.IsInvulnerable;
        }

        private void OnDamaged(DamageInfo info)
        {
            Flasks?.CancelDrink();
            _context.Combat.LastDamageTaken = info;
            _machine.ForceChangeState(_machine.Hurt);
        }

        /// <summary>
        /// Lose control briefly without damage (e.g. a melee hit on a Shieldbearer's shield).
        /// Ignored while dead or invulnerable (rolling).
        /// </summary>
        public void Stagger(float duration, int direction)
        {
            if (!_health.IsAlive || _context.IsInvulnerable || IsInForcedLock || IsInScriptedSequence || IsPostCutsceneGraceActive)
                return;
            if (_machine.Current == _machine.Hurt && _machine.Hurt is StateMachine.States.PlayerHurtState hurtState)
            {
                float incomingLock = Mathf.Max(_config.HurtLockDuration, duration);
                if (incomingLock <= hurtState.RemainingLockTime)
                    return;
            }
            _context.Combat.LastDamageTaken = new DamageInfo(0, direction, _config.HurtMinKnockback, duration, false, null);
            _machine.ForceChangeState(_machine.Hurt);
            Staggered?.Invoke(direction);
        }

        private void OnDied(DamageInfo info)
        {
            Flasks?.CancelDrink();
            RestorePlayerControlAndPhysics();
            _context.Combat.LastDamageTaken = info;
            _machine.ForceChangeState(_machine.Dead);
            if (_autoRespawn)
                _respawnAt = Time.time + _respawnDelay;
        }

        private void OnFlaskDrinkCompleted()
        {
            CombatAudioHub.Play(SfxId.FlaskDrink);
            AudioSettingsService.EmitCaption(
                "sfx_player_flask_drink",
                "[Uống bình máu]",
                AudioBus.SfxGameplay,
                AudioPriority.High);
        }

        private void Respawn()
        {
            _respawnAt = -1f;
            Flasks?.CancelDrink();
            _body.position = _spawnPoint;
            _body.linearVelocity = Vector2.zero;
            transform.position = new Vector3(_spawnPoint.x, _spawnPoint.y, transform.position.z);
            Physics2D.SyncTransforms();
            _health.RestoreFull();
            _bow.ResetShots();
            _context.ClearExternalPush();
            _context.ClearComboCarry();
            _context.SetCrouchCollider(false);
            ClearCutscenePose();
            _machine.ForceChangeState(_machine.Idle);
            if (_input != null && !MenuPauseState.IsPaused)
                _input.enabled = true;
        }
    }
}
