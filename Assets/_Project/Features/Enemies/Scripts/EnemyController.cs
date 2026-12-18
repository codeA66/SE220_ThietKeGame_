using System;
using DeadCells.Combat;
using DeadCells.Core;
using DeadCells.VFX;
using UnityEngine;

namespace DeadCells.Enemies
{
    /// <summary>
    /// Owns an enemy's FSM and routes Health events into Stun / Dead. Behaviour lives in the states.
    /// Scene references (player, pools) come from Initialize, or from the serialized fallbacks.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D))]
    public class EnemyController : MonoBehaviour
    {
        [SerializeField] private EnemyData _data;
        [SerializeField] private EnemyAnimator _animator;
        [SerializeField] private Health _health;
        [SerializeField] private LayerMask _groundMask;
        [Tooltip("Layers this enemy's attacks can hit (the player).")]
        [SerializeField] private LayerMask _attackTargets;
        [SerializeField] private bool _showHealthBar = true;

        [Header("Scene references (optional if a spawner calls Initialize)")]
        [SerializeField] private Transform _player;
        [SerializeField] private ProjectileSpawner _projectiles;
        [SerializeField] private VfxSpawner _vfx;

        private EnemyContext _context;
        private EnemyStateMachine _machine;
        private float _shieldFlashUntil = -1f;

        private const float ShieldFlash = 0.26f;
        private const float ShieldFlashTime = 0.08f;
        private static readonly Color ShieldBlockFlashColor = new Color(0.95f, 0.88f, 0.72f, 1f);

        public event Action<EnemyController> Died;

        public EnemyData Data => _data;
        public bool IsDead => _machine != null && _machine.Current == _machine.Dead;
        public string CurrentStateName => _machine?.Current?.GetType().Name;

        private void Awake()
        {
            ApplyPlayerLayerExclusion();
            _health.Initialize(_data.MaxHealth, 0f);
            _context = new EnemyContext(GetComponent<Rigidbody2D>(), GetComponent<BoxCollider2D>(), _animator, _health,
                _data, _groundMask, _attackTargets);
            _machine = new EnemyStateMachine(_context);
            _health.Damaged += OnDamaged;
            _health.Died += OnDied;
            if (_data.HasFrontShield)
                _health.DamageFilter = FilterShieldBlock;
            if (_showHealthBar)
                gameObject.AddComponent<EnemyHealthBar>().Setup(_health, GetComponent<BoxCollider2D>());
            gameObject.AddComponent<EnemyDamageNumbers>().Setup(_health, GetComponent<BoxCollider2D>());
            gameObject.AddComponent<EnemyVfx>().Setup(_health, _context, GetComponent<BoxCollider2D>());
            Initialize(_player, _projectiles, _vfx);
        }

        /// <summary>
        /// The Player must fall through enemy bodies instead of standing on their heads, while the
        /// global Layer 7 (Player) / Layer 8 (Enemy) matrix stays enabled so arrow triggers still fire.
        /// </summary>
        private void ApplyPlayerLayerExclusion()
        {
            var body = GetComponent<Rigidbody2D>();
            int playerLayer = LayerMask.NameToLayer("Player");
            if (body != null && playerLayer >= 0)
                body.excludeLayers |= 1 << playerLayer;
        }

        private void OnDestroy()
        {
            if (_health == null)
                return;
            _health.DamageFilter = null;
            _health.Damaged -= OnDamaged;
            _health.Died -= OnDied;
        }

        public void Initialize(Transform player, ProjectileSpawner projectiles, VfxSpawner vfx)
        {
            _player = player;
            _projectiles = projectiles;
            _vfx = vfx;
            if (_context == null)
                return;

            _context.Player = player;
            _context.Projectiles = projectiles;
            _context.Vfx = vfx;
        }

        private void Start() => _machine.ChangeState(_machine.Idle);

        private void Update()
        {
            if (_shieldFlashUntil >= 0f && Time.time >= _shieldFlashUntil)
            {
                _shieldFlashUntil = -1f;
                _animator.SetFlash(0f);
            }
            _context.RefreshFrame();
            _machine.Tick();
        }

        private void FixedUpdate() => _machine.FixedTick();

        /// <summary>
        /// Wiki (Shieldbearer): immune to hits on its front; vulnerable from behind; stun effects bypass the shield;
        /// a melee hit on the shield briefly stuns the attacker. A hit comes from the front when it pushes
        /// opposite to the way the enemy faces. Directionless hits (blasts, stomps) and stunned enemies are not blocked.
        /// </summary>
        private bool FilterShieldBlock(DamageInfo info)
        {
            bool fromFront = info.Direction != 0 && info.Direction == -_context.Facing;
            if (!fromFront || info.Stun > 0f || _machine.Current == _machine.Stun)
                return true;

            _animator.SetFlash(ShieldFlash, ShieldBlockFlashColor);
            _shieldFlashUntil = Time.time + ShieldFlashTime;
            if (!info.IsProjectile && info.Source != null && info.Source.TryGetComponent<IStaggerable>(out var attacker))
                attacker.Stagger(_data.ShieldStaggerDuration, -info.Direction);
            return false;
        }

        private void OnDamaged(DamageInfo info)
        {
            _context.LastDamage = info;
            if (!_context.TryConsumeHitStun(info, out _))
            {
                if (_animator != null)
                {
                    _animator.SetFlash(ShieldFlash);
                    _shieldFlashUntil = Time.time + ShieldFlashTime;
                }
                return;
            }
            _machine.ForceChangeState(_machine.Stun);
        }

        private void OnDied(DamageInfo info)
        {
            _context.LastDamage = info;
            _machine.ForceChangeState(_machine.Dead);
            CombatFeedbackBus.EmitEnemyDefeated(_data != null ? _data.DcId : string.Empty, _context.Bounds.center);
            LootDropper.Drop(_data, _context.Bounds.center, _context.Player, _groundMask);
            KillCounter.AddKill();
            Died?.Invoke(this);
        }
    }
}
