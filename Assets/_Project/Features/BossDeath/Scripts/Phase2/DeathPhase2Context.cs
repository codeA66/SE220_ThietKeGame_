using System;
using System.Collections.Generic;
using DeadCells.CameraSystem;
using DeadCells.Combat;
using DeadCells.Core.Audio;
using DeadCells.Player;
using DeadCells.RunFlow;
using DeadCells.VFX;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace DeadCells.BossDeath
{
#if UNITY_EDITOR
    // Read-only projection for the opt-in DeathArena study. No clip clock or hit authority.
    public enum P2PreviewKey { None, Tell, Commit, Active, Recover }

    public readonly struct P2PreviewPose
    {
        public readonly P2PreviewKey Key;
        public readonly Vector2 Target;
        public readonly int Facing;
        public readonly float Remaining;
        public readonly int Beat;
        public readonly bool Chimed;

        public P2PreviewPose(P2PreviewKey key, Vector2 target, int facing, float remaining,
            int beat = 1, bool chimed = false)
        {
            Key = key;
            Target = target;
            Facing = facing;
            Remaining = remaining;
            Beat = beat;
            Chimed = chimed;
        }
    }
#endif

    /// <summary>
    /// Zero-allocation runtime blackboard for Boss Death Phase 2 ("Storm-Crowned Eclipse Reaper").
    /// Holds cached scene/HUD/rig/audio references, preallocated Physics2D scratch buffers,
    /// Storm Charge & Stage 2A/2B state, and pooled sub-entity helpers.
    /// </summary>
    public sealed class DeathPhase2Context
    {
        public const int DefaultPlayerLayer = 7;
        private const float DefaultHeroCenterHeightOffset = 0.8f;
        private const float DefaultHeroHeadHeightOffset = 1.4f;
        private const float MaxUltiDarknessVeilAlpha = 0.65f;
        private const float CombatHitStopCooldownSeconds = 0.25f;

        private static readonly string[] Phase1SkyBurstFxNames =
        {
            "DeathArena_fogFX",
            "DeathArena_spectreFX",
            "DeathArena_glowFX",
            "DeathArena_ghostFX",
            "DeathArena_phantomFX",
            "DeathArena_spectreLoopFX"
        };

        private readonly GameObject[] _cachedPhase1FxRoots = new GameObject[6];
        private readonly bool[] _phase1FxLookupDone = new bool[6];
        private bool _hasSuppressedPhase1Fx;
        private BoxCollider2D _cachedPlayerBox;
        private bool _playerBoxLookupDone;
        private Camera _cachedCamera;
        private float _lastCombatHitStopTime = float.NegativeInfinity;

        private readonly float[] _skillReadyAt;
        private readonly Collider2D[] _overlapScratch = new Collider2D[16];
        private readonly HashSet<Health> _hitDedupScratch = new HashSet<Health>(8);
        private readonly ContactFilter2D _playerContactFilter;
        private readonly Action<StormShardEntity, bool> _cachedShardDeactivated;

        private float _baseRimIntensity = 1.35f;
        private float _baseCoreIntensity = 1.25f;
        private float _lightPulseRemaining;
        private float _lightPulseDuration;
        private float _lightPulseRimPeak;
        private float _lightPulseCorePeak;

        public DeathPhase2Controller Controller { get; }
        public BossDeathPhase2Data Data { get; }
        public Health Health { get; }
        public DeathMovementMotor Motor { get; }
        public DeathAnimatorBridge Animator { get; }
        public DeathPhase2AiDirector Director { get; }
        public BossSubEntityPools Pools { get; }
        public DeathArenaBounds Bounds { get; }
        public PlayerController Player { get; }
        public VfxSpawner Vfx { get; }
        public HitStop HitStop { get; }
        public CameraFollow2D CameraFollow { get; }
        public AudioSource SfxSource { get; }
        public AudioSource VoSource { get; }
        public IGameRandom Rng { get; }

        public DeathArenaSkyRig SkyRig { get; set; }
        public Light2D BossRimLight { get; set; }
        public Light2D BossCoreLight { get; set; }
        public BossHealthBarHud BossHealthBarHud { get; set; }
        public CanvasGroup BossTitleCanvasGroup { get; set; }
        public BossScreenFlashOverlay ScreenFlashOverlay { get; set; }
        public CanvasGroup UltiDarkness { get; set; }
        public SpriteRenderer UltiDarknessBackdrop { get; set; }
        public CanvasGroup UltiEdgeVignette { get; set; }
        public BossCinematicLetterboxOverlay CinematicLetterbox { get; set; }
        public DeathDefeatLightningFx DefeatLightningFx { get; set; }
        public BossArenaContactShadow ContactShadow { get; set; }
        public BoxCollider2D HurtboxCollider { get; set; }
        public DeathArenaWall[] ArenaWalls { get; set; } = Array.Empty<DeathArenaWall>();
        public Collider2D BossDoor { get; set; }
        public RunSession RunSession { get; set; }
        public ParticleSystem CloakEmbers { get; set; }
        public LayerMask PlayerTargetMask { get; set; } = 1 << DefaultPlayerLayer;
        public Action<AudioClip, string, string> PlayVo { get; set; }

        public DeathPhase2Stage CurrentStage { get; set; } = DeathPhase2Stage.Stage2A;
        public int StormCharge { get; private set; }
        public bool IsChargingSkill { get; set; }
        public bool IsCinematicActive { get; set; }
        public bool IsInvulnerable { get; set; }
        public bool HasSuperArmor { get; set; }
        public bool IsOverdriveScreamActive { get; set; }
        public bool IsUltActive { get; set; }
        public bool IsOverheatVulnerable { get; set; }
        public bool IsBossVisualHidden { get; private set; }
        public bool IsBossCorpseOnGround { get; private set; }
        public float AiLockUntil { get; private set; }
        public AiDecision ActiveDecision { get; set; }

        public event Action OnOverdriveEntered;
        public event Action<int, int> OnStormChargeChanged;

#if UNITY_EDITOR
        public P2PreviewPose PreviewPose
        {
            get
            {
                if (Controller == null || !Controller.isActiveAndEnabled || !Controller.IsCombatActive)
                    return default;
                if (Controller.ActiveState is P2GuillotineDiveState dive) return dive.PreviewPose;
                if (Controller.ActiveState is P2BlinkReapState blink) return blink.PreviewPose;
                return default;
            }
        }

        // Counts attempts even when the player dodges or is out of reach.
        public event Action<Vector2, Vector2, int> PreviewBoxAttempt;
#endif

        public DeathPhase2Context(
            DeathPhase2Controller controller,
            BossDeathPhase2Data data,
            Health health,
            DeathMovementMotor motor,
            DeathAnimatorBridge animator,
            DeathPhase2AiDirector director,
            BossSubEntityPools pools,
            DeathArenaBounds bounds,
            PlayerController player,
            VfxSpawner vfx,
            HitStop hitStop,
            CameraFollow2D cameraFollow,
            AudioSource sfxSource,
            AudioSource voSource,
            IGameRandom rng,
            LayerMask playerTargetMask)
        {
            Controller = controller;
            Data = data;
            Health = health;
            Motor = motor;
            Animator = animator;
            Director = director;
            Pools = pools;
            Bounds = bounds;
            Player = player;
            Vfx = vfx;
            HitStop = hitStop;
            CameraFollow = cameraFollow;
            SfxSource = sfxSource;
            VoSource = voSource;
            Rng = rng ?? new UnityGameRandom();
            PlayerTargetMask = playerTargetMask.value != 0 ? playerTargetMask : (LayerMask)(1 << DefaultPlayerLayer);

            int skillCount = Enum.GetValues(typeof(DeathPhase2SkillId)).Length;
            _skillReadyAt = new float[skillCount];
            _playerContactFilter = new ContactFilter2D
            {
                useLayerMask = true,
                layerMask = PlayerTargetMask,
                useTriggers = true
            };
            _cachedShardDeactivated = OnStormShardDeactivated;
        }

        public float ArenaLeftX => Bounds != null ? Bounds.ArenaLeftX : -12.75f;
        public float ArenaRightX => Bounds != null ? Bounds.ArenaRightX : 12.75f;
        public float FloorY => Bounds != null ? Bounds.FloorY : 0f;
        public float CeilingY => Bounds != null ? Bounds.CeilingY : 15f;
        public float ArenaCenterX => (ArenaLeftX + ArenaRightX) * 0.5f;
        public Vector2 CenterPosition => Motor != null ? Motor.Position : Vector2.zero;
        public float FootY => CenterPosition.y - (Data != null ? Data.HitboxHalfHeightUnits : 2.1875f);
        public Vector2 HeroFootPosition => Player != null ? (Vector2)Player.transform.position : new Vector2(0f, FloorY);
        public Vector2 HeroCenterPosition => HeroFootPosition + new Vector2(0f, DefaultHeroCenterHeightOffset);
        public Vector2 HeroHeadPosition => HeroFootPosition + new Vector2(0f, DefaultHeroHeadHeightOffset);
        public float DistanceToHero => Vector2.Distance(CenterPosition, HeroCenterPosition);
        public bool IsPlayerAlive => Player != null && Player.Health != null && Player.Health.IsAlive;
        public float SpeedMultiplier => Data != null ? Data.GetStageSpeedMultiplier(CurrentStage) : 1.15f;
        public int HeroFacingDirection => Player != null && Player.Context != null ? Player.Context.FacingDirection : 1;
        public Transform VisualTransform => Animator != null && Animator.SpriteRenderer != null ? Animator.SpriteRenderer.transform : null;

        public void TriggerVisualSquash(float scaleX, float scaleY)
        {
            Controller?.TriggerVisualSquash(scaleX, scaleY);
        }

        public void ResetVisualMotion()
        {
            Controller?.ResetVisualMotionImmediate();
        }

        public void ResetAllCooldowns()
        {
            for (int i = 0; i < _skillReadyAt.Length; i++)
            {
                _skillReadyAt[i] = 0f;
            }

            _lastCombatHitStopTime = float.NegativeInfinity;
        }

        public void PutSkillOnCooldown(DeathPhase2SkillId skillId, float now)
        {
            int idx = (int)skillId;
            if ((uint)idx >= (uint)_skillReadyAt.Length)
            {
                return;
            }

            BossDeathPhase2Data.Phase2SkillConfig cfg = Data != null ? Data.GetSkill(skillId) : null;
            float cooldown = cfg != null ? cfg.CooldownSeconds : 0f;
            _skillReadyAt[idx] = now + Mathf.Max(0f, cooldown);
        }

        public void LockAi(float seconds, float now)
        {
            float candidate = now + Mathf.Max(0f, seconds);
            if (candidate > AiLockUntil)
            {
                AiLockUntil = candidate;
            }
        }

        public void ClearAiLock()
        {
            AiLockUntil = 0f;
        }

        public AiPerceptionSnapshot BuildPerceptionSnapshot(float now)
        {
            float hpRatio = Health != null && Health.Max > 0 ? (float)Health.Current / Health.Max : 1f;
            return new AiPerceptionSnapshot(
                currentTime: now,
                bossPosition: CenterPosition,
                heroPosition: HeroCenterPosition,
                arenaLeftX: ArenaLeftX,
                arenaRightX: ArenaRightX,
                bossHpRatio: hpRatio,
                stormCharge: StormCharge,
                stage: CurrentStage,
                hasSuperArmor: HasSuperArmor,
                isCinematicActive: IsCinematicActive,
                isChargingSkill: IsChargingSkill,
                activeStormShardCount: Pools != null ? Pools.ActiveStormShardCount : 0,
                skillReadyAt: _skillReadyAt);
        }

        public void SetStormCharge(int value)
        {
            int max = Data != null ? Data.StormChargeRequiredForUlt : 5;
            int clamped = Mathf.Clamp(value, 0, Mathf.Max(1, max));
            if (clamped == StormCharge)
            {
                return;
            }

            StormCharge = clamped;
            OnStormChargeChanged?.Invoke(StormCharge, max);
        }

        public void AddStormCharge(int delta)
        {
            if (delta == 0)
            {
                return;
            }

            SetStormCharge(StormCharge + delta);
        }

        public void ConsumeStormChargeForUlt()
        {
            SetStormCharge(0);
        }

        public void NotifyOverdriveEntered()
        {
            OnOverdriveEntered?.Invoke();
        }

        public void ApplyStageVisuals(DeathPhase2Stage stage)
        {
            CurrentStage = stage;
            bool is2B = stage == DeathPhase2Stage.Stage2B;

            if (Motor != null && Data != null)
            {
                float minY = is2B ? Data.HoverMinCenterYOffset2B : Data.HoverMinCenterYOffset2A;
                float maxY = is2B ? Data.HoverMaxCenterYOffset2B : Data.HoverMaxCenterYOffset2A;
                Motor.SetHoverVerticalBounds(minY, maxY);
            }

            if (BossRimLight != null && Data != null)
            {
                BossRimLight.color = is2B ? Data.Vfx.RimColorStage2B : Data.Vfx.RimColorStage2A;
                _baseRimIntensity = is2B ? 1.65f : 1.35f;
                BossRimLight.pointLightOuterRadius = is2B ? 5.0f : 4.6f;
                if (!IsBossVisualHidden)
                {
                    BossRimLight.intensity = _baseRimIntensity;
                }
            }

            if (BossCoreLight != null && Data != null)
            {
                BossCoreLight.color = is2B ? Data.Vfx.CoreColorStage2B : Data.Vfx.CoreColorStage2A;
                _baseCoreIntensity = is2B ? 1.60f : 1.25f;
                if (!IsBossVisualHidden)
                {
                    BossCoreLight.intensity = _baseCoreIntensity;
                }
            }

            SuppressPhase1LingeringFx(clearActiveVfxPool: false);

            if (SkyRig != null)
            {
                if (is2B)
                {
                    Phase2AtmospherePalettes.Stage2B.ApplyTo(SkyRig, suppressPhase1BurstFx: true);
                }
                else
                {
                    Phase2AtmospherePalettes.Stage2A.ApplyTo(SkyRig, suppressPhase1BurstFx: true);
                }
            }

            if (CloakEmbers != null)
            {
                var emission = CloakEmbers.emission;
                emission.rateOverTime = is2B ? 14f : 8f;
            }
        }

        public StormShardEntity SpawnStormShardAfterSkill()
        {
            if (Pools == null || Data == null)
            {
                return null;
            }

            int activeCount = Pools.ActiveStormShardCount;
            int maxShards = Data.GetMaxActiveStormShards(CurrentStage);
            if (activeCount >= maxShards)
            {
                return null;
            }

            float minX = ArenaLeftX + 2.5f;
            float maxX = ArenaRightX - 2.5f;
            float heroX = HeroCenterPosition.x;
            float offsetSign = Rng.NextFloat01() < 0.5f ? -1f : 1f;
            float distanceOffset = 3.2f + Rng.NextFloat01() * 3.8f;
            float candidateX = Mathf.Clamp(heroX + offsetSign * distanceOffset, minX, maxX);

            if (activeCount > 0)
            {
                var existing = Pools.ActiveStormShards;
                float bestX = candidateX;
                float bestScore = -1f;
                for (int slot = 0; slot < 5; slot++)
                {
                    float laneX = Mathf.Lerp(minX + 1.0f, maxX - 1.0f, slot / 4f);
                    float nearest = Mathf.Abs(laneX - heroX);
                    for (int s = 0; s < existing.Count; s++)
                    {
                        StormShardEntity other = existing[s];
                        if (other != null && other.IsActiveInPool)
                        {
                            nearest = Mathf.Min(nearest, Mathf.Abs(laneX - other.Position.x));
                        }
                    }

                    if (nearest > bestScore)
                    {
                        bestScore = nearest;
                        bestX = laneX;
                    }
                }

                candidateX = bestX;
            }
            else if (Mathf.Abs(candidateX - heroX) < 3.0f)
            {
                candidateX = Mathf.Clamp(heroX - offsetSign * 3.5f, minX, maxX);
            }

            float yOffset = activeCount == 0
                ? (Rng.NextFloat01() < 0.5f ? 1.9f : 4.4f)
                : (activeCount == 1 ? 4.4f : 2.8f);
            Vector2 spawnPos = new Vector2(candidateX, FloorY + yOffset);

            StormShardEntity shard = Pools.RentStormShard();
            if (shard == null)
            {
                return null;
            }

            shard.Activate(
                spawnPos: spawnPos,
                radiusUnits: Data.StormShardRadiusUnits,
                lifetimeSeconds: Data.StormShardLifetimeSeconds,
                playerBow: Player != null && Player.Context != null ? Player.Context.Bow : null,
                onDeactivated: _cachedShardDeactivated);
            PlayCombatSfx(
                Data.Audio.ShardShatterSfx,
                spawnPos,
                AudioPriority.Normal,
                volume: 0.48f,
                pitchBase: 1.35f);
            return shard;
        }

        public void IgniteNearbyStormShards(Vector2 origin, int arcDamage)
        {
            if (Pools == null || Data == null)
            {
                return;
            }

            var shards = Pools.ActiveStormShards;
            float maxRange = Data.StormShardArcRangeUnits;
            float maxRangeSq = maxRange * maxRange;

            for (int i = 0; i < shards.Count; i++)
            {
                StormShardEntity shard = shards[i];
                if (shard == null || !shard.IsActiveInPool || shard.IsArcTelegraphing || shard.IsArcLingering)
                {
                    continue;
                }

                Vector2 shardPos = shard.Position;
                if ((shardPos - origin).sqrMagnitude > maxRangeSq)
                {
                    continue;
                }

                Vector2 targetPoint = ResolveNearestArcTarget(shard, shards);
                float arcTelegraph = Data != null
                    ? Data.StormShardArcTelegraphSeconds
                    : StormShardEntity.DefaultArcTelegraphSeconds;
                shard.IgniteConductiveArc(
                    targetPoint: targetPoint,
                    telegraphSeconds: arcTelegraph,
                    damage: Mathf.Max(1, arcDamage),
                    playerMask: PlayerTargetMask);
            }
        }

        public bool TryDealBoxDamage(
            Vector2 center,
            Vector2 size,
            float angleDeg,
            int damage,
            bool isProjectile = false,
            float knockback = 0f,
            Action<Health, DamageInfo> onHit = null,
            HashSet<Health> persistentHitDedup = null)
        {
            if (damage <= 0 || size.x <= 0f || size.y <= 0f)
            {
                return false;
            }

            _hitDedupScratch.Clear();
            bool hitAny = false;
            bool hitPlayerFromPhysics = false;

#if UNITY_EDITOR
            PreviewBoxAttempt?.Invoke(center, size, damage);
#endif
            int count = Physics2D.OverlapBox(center, size, angleDeg, _playerContactFilter, _overlapScratch);
            for (int i = 0; i < count; i++)
            {
                Collider2D col = _overlapScratch[i];
                _overlapScratch[i] = null;
                if (col == null)
                {
                    continue;
                }

                Health targetHealth = ResolveTargetHealth(col);
                if (targetHealth == null || !targetHealth.IsAlive || !_hitDedupScratch.Add(targetHealth))
                {
                    continue;
                }

                if (Player != null && targetHealth == Player.Health)
                {
                    hitPlayerFromPhysics = true;
                }

                if (persistentHitDedup != null && persistentHitDedup.Contains(targetHealth))
                {
                    continue;
                }

                int dir = col.bounds.center.x >= center.x ? 1 : -1;
                var info = new DamageInfo(
                    amount: damage,
                    direction: dir,
                    knockback: knockback,
                    stun: 0f,
                    isCritical: false,
                    source: Controller != null ? Controller.gameObject : null,
                    isProjectile: isProjectile,
                    isStomp: false,
                    bypassDamageFilter: false,
                    bypassInvulnerability: false);

                if (targetHealth.TakeDamage(in info))
                {
                    persistentHitDedup?.Add(targetHealth);
                    hitAny = true;
                    onHit?.Invoke(targetHealth, info);
                }
            }

            if (!hitPlayerFromPhysics &&
                Player != null &&
                Player.Health != null &&
                Player.Health.IsAlive &&
                _hitDedupScratch.Add(Player.Health) &&
                (persistentHitDedup == null || !persistentHitDedup.Contains(Player.Health)) &&
                DoesPlayerOverlapBox(center, size, angleDeg))
            {
                int dir = HeroCenterPosition.x >= center.x ? 1 : -1;
                var info = new DamageInfo(
                    amount: damage,
                    direction: dir,
                    knockback: knockback,
                    stun: 0f,
                    isCritical: false,
                    source: Controller != null ? Controller.gameObject : null,
                    isProjectile: isProjectile,
                    isStomp: false,
                    bypassDamageFilter: false,
                    bypassInvulnerability: false);

                if (Player.Health.TakeDamage(in info))
                {
                    persistentHitDedup?.Add(Player.Health);
                    hitAny = true;
                    onHit?.Invoke(Player.Health, info);
                }
            }

            _hitDedupScratch.Clear();
            return hitAny;
        }

        public bool TryDealCircleDamage(
            Vector2 center,
            float radius,
            int damage,
            bool isProjectile = false,
            float knockback = 0f,
            Action<Health, DamageInfo> onHit = null)
        {
            if (damage <= 0 || radius <= 0f)
            {
                return false;
            }

            _hitDedupScratch.Clear();
            bool hitAny = false;
            bool hitPlayerFromPhysics = false;

            int count = Physics2D.OverlapCircle(center, radius, _playerContactFilter, _overlapScratch);
            for (int i = 0; i < count; i++)
            {
                Collider2D col = _overlapScratch[i];
                _overlapScratch[i] = null;
                if (col == null)
                {
                    continue;
                }

                Health targetHealth = ResolveTargetHealth(col);
                if (targetHealth == null || !targetHealth.IsAlive || !_hitDedupScratch.Add(targetHealth))
                {
                    continue;
                }

                if (Player != null && targetHealth == Player.Health)
                {
                    hitPlayerFromPhysics = true;
                }

                int dir = col.bounds.center.x >= center.x ? 1 : -1;
                var info = new DamageInfo(
                    amount: damage,
                    direction: dir,
                    knockback: knockback,
                    stun: 0f,
                    isCritical: false,
                    source: Controller != null ? Controller.gameObject : null,
                    isProjectile: isProjectile,
                    isStomp: false,
                    bypassDamageFilter: false,
                    bypassInvulnerability: false);

                if (targetHealth.TakeDamage(in info))
                {
                    hitAny = true;
                    onHit?.Invoke(targetHealth, info);
                }
            }

            if (!hitPlayerFromPhysics &&
                Player != null &&
                Player.Health != null &&
                Player.Health.IsAlive &&
                _hitDedupScratch.Add(Player.Health) &&
                DoesPlayerOverlapCircle(center, radius))
            {
                int dir = HeroCenterPosition.x >= center.x ? 1 : -1;
                var info = new DamageInfo(
                    amount: damage,
                    direction: dir,
                    knockback: knockback,
                    stun: 0f,
                    isCritical: false,
                    source: Controller != null ? Controller.gameObject : null,
                    isProjectile: isProjectile,
                    isStomp: false,
                    bypassDamageFilter: false,
                    bypassInvulnerability: false);

                if (Player.Health.TakeDamage(in info))
                {
                    hitAny = true;
                    onHit?.Invoke(Player.Health, info);
                }
            }

            _hitDedupScratch.Clear();
            return hitAny;
        }

        public void PushHeroHorizontallyNonDamaging(float distanceUnits)
        {
            if (Player == null || distanceUnits <= 0f)
            {
                return;
            }

            float dir = Player.transform.position.x >= CenterPosition.x ? 1f : -1f;
            if (Application.isPlaying)
            {
                Player.ApplyNonDamagingKnockback(dir, distanceUnits, 0.22f);
                return;
            }

            float minX = ArenaLeftX + 1.0f;
            float maxX = ArenaRightX - 1.0f;
            float targetX = Mathf.Clamp(Player.transform.position.x + dir * distanceUnits, minX, maxX);
            Player.TeleportTo(new Vector2(targetX, Player.transform.position.y), 0);
        }

        public void TriggerCombatHitStop(float durationSeconds)
        {
            if (durationSeconds <= 0f || HitStop == null || !HitStop.isActiveAndEnabled)
            {
                return;
            }

            if (BossUnscaledWait.IsMenuPaused(HitStop))
            {
                return;
            }

            float now = Controller != null && Controller.Clock != null
                ? Controller.Clock()
                : Time.unscaledTime;
            if (now - _lastCombatHitStopTime < CombatHitStopCooldownSeconds)
            {
                return;
            }

            _lastCombatHitStopTime = now;
            HitStop.Trigger(durationSeconds);
        }

        public void PulseCombatLights(float rimIntensity, float coreIntensity, float durationSeconds)
        {
            if (IsBossVisualHidden || durationSeconds <= 0f)
            {
                return;
            }

            _lightPulseDuration = Mathf.Max(0.05f, durationSeconds);
            _lightPulseRemaining = _lightPulseDuration;
            _lightPulseRimPeak = Mathf.Max(_baseRimIntensity, rimIntensity);
            _lightPulseCorePeak = Mathf.Max(_baseCoreIntensity, coreIntensity);

            if (BossRimLight != null)
            {
                BossRimLight.intensity = _lightPulseRimPeak;
            }

            if (BossCoreLight != null)
            {
                BossCoreLight.intensity = _lightPulseCorePeak;
            }
        }

        public void TickCombatJuice(float dt)
        {
            if (_lightPulseRemaining <= 0f || dt <= 0f)
            {
                return;
            }

            _lightPulseRemaining = Mathf.Max(0f, _lightPulseRemaining - dt);
            float t = _lightPulseDuration > 0f ? (_lightPulseRemaining / _lightPulseDuration) : 0f;
            float eased = t * t;
            if (!IsBossVisualHidden)
            {
                if (BossRimLight != null)
                {
                    BossRimLight.intensity = Mathf.Lerp(_baseRimIntensity, _lightPulseRimPeak, eased);
                }

                if (BossCoreLight != null)
                {
                    BossCoreLight.intensity = Mathf.Lerp(_baseCoreIntensity, _lightPulseCorePeak, eased);
                }
            }
        }

        public void BurstCloakEmbers(int count)
        {
            if (count <= 0 || CloakEmbers == null || IsBossVisualHidden)
            {
                return;
            }

            CloakEmbers.Emit(Mathf.Clamp(count, 1, 36));
        }

        public void TriggerCombatFlash(Color color, float alpha, float durationSeconds)
        {
            if (alpha <= 0f || durationSeconds <= 0f || ScreenFlashOverlay == null)
            {
                return;
            }

            ScreenFlashOverlay.TryPulse(color, Mathf.Clamp01(alpha), durationSeconds);
        }

        public AudioClip ResolveSkillWarn(BossDeathPhase2Data.Phase2SkillConfig cfg, AudioClip fallback) =>
            cfg != null && cfg.SfxWarn != null ? cfg.SfxWarn : fallback;

        public AudioClip ResolveSkillRelease(BossDeathPhase2Data.Phase2SkillConfig cfg, AudioClip fallback) =>
            cfg != null && cfg.SfxRelease != null ? cfg.SfxRelease : fallback;

        public AudioClip ResolveSkillHit(BossDeathPhase2Data.Phase2SkillConfig cfg, AudioClip fallback) =>
            cfg != null && cfg.SfxHit != null ? cfg.SfxHit : fallback;

        public void PlayCombatSfx(
            AudioClip clip,
            Vector2 worldPos,
            AudioPriority priority = AudioPriority.High,
            string captionKey = null,
            string captionText = null,
            float volume = 0.85f,
            float pitchBase = 1f)
        {
            if (clip == null)
            {
                if (!string.IsNullOrEmpty(captionKey) && !string.IsNullOrEmpty(captionText))
                {
                    AudioSettingsService.EmitCaption(captionKey, captionText, AudioBus.SfxGameplay, priority, ComputeStereoPan(worldPos.x));
                }

                return;
            }

            float pan = ComputeStereoPan(worldPos.x);
            if (CombatAudioHub.HasInstance)
            {
                CombatAudioHub.PlayClip(
                    clip,
                    volume: Mathf.Clamp01(volume),
                    pitchJitter: 0.05f,
                    panStereo: pan,
                    priority: priority,
                    bus: AudioBus.SfxGameplay,
                    captionKey: captionKey,
                    captionText: captionText,
                    pitchBase: pitchBase);
            }
            else
            {
                if (SfxSource != null && SfxSource.isActiveAndEnabled)
                {
                    SfxSource.PlayOneShot(clip, Mathf.Clamp01(volume));
                }

                if (!string.IsNullOrEmpty(captionKey) && !string.IsNullOrEmpty(captionText))
                {
                    AudioSettingsService.EmitCaption(captionKey, captionText, AudioBus.SfxGameplay, priority, pan);
                }
            }
        }

        public void SetUltiDarknessAlpha(float alpha)
        {
            float clamped = Mathf.Clamp(alpha, 0f, MaxUltiDarknessVeilAlpha);

            if (UltiDarknessBackdrop != null)
            {
                bool active = clamped > 0.001f;
                if (active && !UltiDarknessBackdrop.gameObject.activeSelf)
                {
                    UltiDarknessBackdrop.gameObject.SetActive(true);
                }

                if (active)
                {
                    SyncUltiDarknessBackdropToCamera();
                }

                Color c = UltiDarknessBackdrop.color;
                c.a = clamped;
                UltiDarknessBackdrop.color = c;
                UltiDarknessBackdrop.enabled = active;
            }

            if (UltiDarkness != null)
            {
                UltiDarkness.alpha = clamped;
                UltiDarkness.blocksRaycasts = false;
                UltiDarkness.interactable = false;
            }

            if (UltiEdgeVignette != null)
            {
                UltiEdgeVignette.alpha = clamped * 0.65f;
                UltiEdgeVignette.blocksRaycasts = false;
                UltiEdgeVignette.interactable = false;
            }
        }

        public void SetBossVisualVisible(bool visible)
        {
            IsBossVisualHidden = !visible;
            if (visible)
            {
                IsBossCorpseOnGround = false;
            }

            if (Animator != null && Animator.SpriteRenderer != null)
            {
                Animator.SpriteRenderer.enabled = visible;
            }

            if (HurtboxCollider != null && !visible)
            {
                HurtboxCollider.enabled = false;
            }

            if (BossRimLight != null)
            {
                BossRimLight.enabled = visible;
                if (visible)
                {
                    BossRimLight.intensity = _baseRimIntensity;
                }
            }

            if (BossCoreLight != null)
            {
                BossCoreLight.enabled = visible;
            }

            if (!visible)
            {
                if (CloakEmbers != null)
                {
                    CloakEmbers.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                }
            }
            else if (CloakEmbers != null && Application.isPlaying && !CloakEmbers.isPlaying)
            {
                CloakEmbers.Play(true);
            }

            ContactShadow?.SyncNow(0f);
        }

        public void SetDissolve(float amount, float verticalBias = 0.35f)
        {
            Animator?.SetDissolve(amount, verticalBias);
        }

        public void SetCorpseOnGroundFlag(bool onGround)
        {
            IsBossCorpseOnGround = onGround;
        }

        /// <summary>
        /// Suppresses Phase 1 ambient cyan sky-burst layers (fogFX, spectreFX, glowFX) and optionally
        /// clears any lingering Phase 1 one-shot PooledVfx (e.g. SoulBlastExplosionVfx left active
        /// after a skipped Phase 1 defeat) so ZERO cyan starburst orb washes out Phase 2 or cutscenes E/F.
        /// </summary>
        public void SuppressPhase1LingeringFx(bool clearActiveVfxPool = false)
        {
            for (int i = 0; i < Phase1SkyBurstFxNames.Length; i++)
            {
                if (!_phase1FxLookupDone[i])
                {
                    _phase1FxLookupDone[i] = true;
                    _cachedPhase1FxRoots[i] = GameObject.Find(Phase1SkyBurstFxNames[i]);
                }

                GameObject fxGo = _cachedPhase1FxRoots[i];
                if (fxGo != null && fxGo.activeSelf)
                {
                    fxGo.SetActive(false);
                }
            }

            _hasSuppressedPhase1Fx = true;

            if (clearActiveVfxPool && Vfx != null)
            {
                Vfx.ReleaseAllActive();
                Transform vfxRoot = Vfx.transform;
                int childCount = vfxRoot.childCount;
                for (int i = 0; i < childCount; i++)
                {
                    Transform child = vfxRoot.GetChild(i);
                    if (child != null && child.gameObject.activeSelf && child.TryGetComponent(out PooledVfx pooled))
                    {
                        pooled.StopAndRelease();
                    }
                }
            }
        }

        public void SyncUltiDarknessBackdropToCamera()
        {
            if (UltiDarknessBackdrop == null)
            {
                return;
            }

            if (_cachedCamera == null)
            {
                _cachedCamera = CameraFollow != null ? CameraFollow.GetComponent<Camera>() : null;
                if (_cachedCamera == null)
                {
                    _cachedCamera = Camera.main;
                }
            }

            Camera cam = _cachedCamera;
            if (cam == null)
            {
                return;
            }

            Transform bt = UltiDarknessBackdrop.transform;
            Vector3 camPos = cam.transform.position;
            bt.position = new Vector3(camPos.x, camPos.y, 0f);
            float halfH = cam.orthographic ? cam.orthographicSize : 7.5f;
            float aspect = Mathf.Max(1.0f, cam.aspect);
            float worldW = (halfH * 2f * aspect) + 8f;
            float worldH = (halfH * 2f) + 8f;
            Sprite sp = UltiDarknessBackdrop.sprite;
            float sx = sp != null && sp.bounds.size.x > 0.001f ? worldW / sp.bounds.size.x : worldW;
            float sy = sp != null && sp.bounds.size.y > 0.001f ? worldH / sp.bounds.size.y : worldH;
            bt.localScale = new Vector3(sx, sy, 1f);
        }

        public void RestoreSuppressedPhase1Fx()
        {
            if (!_hasSuppressedPhase1Fx)
            {
                return;
            }

            _hasSuppressedPhase1Fx = false;
            for (int i = 0; i < _cachedPhase1FxRoots.Length; i++)
            {
                if (_cachedPhase1FxRoots[i] != null && !_cachedPhase1FxRoots[i].activeSelf)
                {
                    _cachedPhase1FxRoots[i].SetActive(true);
                }
            }
        }

        public float ComputeStereoPan(float worldX)
        {
            float halfSpan = Mathf.Max(1f, (ArenaRightX - ArenaLeftX) * 0.5f);
            float normalized = (worldX - ArenaCenterX) / halfSpan;
            return Mathf.Clamp(normalized * 0.65f, -0.65f, 0.65f);
        }

        private void OnStormShardDeactivated(StormShardEntity shard, bool shatteredByPlayer)
        {
            if (!shatteredByPlayer)
            {
                return;
            }

            AddStormCharge(-1);
            TriggerCombatHitStop(0.030f);
            if (Data != null)
            {
                PlayCombatSfx(
                    Data.Audio.ShardShatterSfx,
                    shard != null ? shard.Position : CenterPosition,
                    AudioPriority.High,
                    "sfx_boss2_shard_shatter",
                    "[Mảnh Lôi vỡ vụn — Giảm tích tụ Lôi Thực!]");
            }
        }

        private Vector2 ResolveNearestArcTarget(StormShardEntity source, IReadOnlyList<StormShardEntity> allShards)
        {
            Vector2 srcPos = source.Position;
            float bestDistSq = float.PositiveInfinity;
            Vector2 bestTarget = new Vector2(srcPos.x, FloorY);

            for (int i = 0; i < allShards.Count; i++)
            {
                StormShardEntity other = allShards[i];
                if (other == null || other == source || !other.IsActiveInPool)
                {
                    continue;
                }

                float dSq = (other.Position - srcPos).sqrMagnitude;
                if (dSq > 0.04f && dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestTarget = other.Position;
                }
            }

            return bestTarget;
        }

        private void GetPlayerAabb(out Vector2 heroCenter, out Vector2 heroHalf)
        {
            if (!_playerBoxLookupDone && Player != null)
            {
                _playerBoxLookupDone = true;
                Player.TryGetComponent(out _cachedPlayerBox);
            }

            if (Player != null && _cachedPlayerBox != null)
            {
                float edge = Mathf.Max(0f, _cachedPlayerBox.edgeRadius);
                heroCenter = (Vector2)Player.transform.position + _cachedPlayerBox.offset;
                heroHalf = _cachedPlayerBox.size * 0.5f + new Vector2(edge, edge);
            }
            else
            {
                heroCenter = HeroCenterPosition;
                heroHalf = new Vector2(0.4f, 0.77f);
            }
        }

        private bool DoesPlayerOverlapCircle(Vector2 center, float radius)
        {
            GetPlayerAabb(out Vector2 heroCenter, out Vector2 heroHalf);
            float clampedX = Mathf.Clamp(center.x, heroCenter.x - heroHalf.x, heroCenter.x + heroHalf.x);
            float clampedY = Mathf.Clamp(center.y, heroCenter.y - heroHalf.y, heroCenter.y + heroHalf.y);
            float dx = center.x - clampedX;
            float dy = center.y - clampedY;
            return (dx * dx + dy * dy) <= radius * radius;
        }

        private bool DoesPlayerOverlapBox(Vector2 center, Vector2 size, float angleDeg)
        {
            Vector2 half = size * 0.5f;
            GetPlayerAabb(out Vector2 heroCenter, out Vector2 heroHalf);

            Vector2 d = heroCenter - center;
            float wrappedAngle = Mathf.Repeat(angleDeg, 180f);
            if (wrappedAngle < 1e-3f || Mathf.Abs(wrappedAngle - 180f) < 1e-3f)
            {
                return Mathf.Abs(d.x) <= half.x + heroHalf.x &&
                       Mathf.Abs(d.y) <= half.y + heroHalf.y;
            }

            float rad = angleDeg * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad);
            float sin = Mathf.Sin(rad);
            float absCos = Mathf.Abs(cos);
            float absSin = Mathf.Abs(sin);

            // Separating Axis Theorem: 2 world axes + 2 oriented box local axes.
            if (Mathf.Abs(d.x) > half.x * absCos + half.y * absSin + heroHalf.x)
            {
                return false;
            }

            if (Mathf.Abs(d.y) > half.x * absSin + half.y * absCos + heroHalf.y)
            {
                return false;
            }

            float projX = d.x * cos + d.y * sin;
            if (Mathf.Abs(projX) > half.x + heroHalf.x * absCos + heroHalf.y * absSin)
            {
                return false;
            }

            float projY = -d.x * sin + d.y * cos;
            return Mathf.Abs(projY) <= half.y + heroHalf.x * absSin + heroHalf.y * absCos;
        }

        private static Health ResolveTargetHealth(Collider2D col)
        {
            if (col.TryGetComponent<Hurtbox>(out var hurtbox) && hurtbox.Target is Health hurtHealth)
            {
                return hurtHealth;
            }

            return col.GetComponentInParent<Health>();
        }
    }
}
