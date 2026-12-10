using System;
using System.Collections.Generic;
using DeadCells.CameraSystem;
using DeadCells.Combat;
using DeadCells.HUD;
using DeadCells.Player;
using DeadCells.RunFlow;
using DeadCells.VFX;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Shared runtime context for Boss Death states, sub-entity tracking, skill cooldowns,
    /// UI/camera/HitStop recovery helpers, and coordinate conversions.
    /// Zero per-frame allocations.
    /// </summary>
    public sealed class DeathContext
    {
        private const float DefaultHeroHeadHeightOffset = 1.60f;
        private const float DefaultHeroCenterHeightOffset = 0.80f;
        private const float DefaultUltiDarknessBackdropMaxAlpha = 0.93f;
        private const float DefaultUltiEdgeVignetteMaxAlpha = 0.65f;
        private const float UltiBackdropViewportPaddingUnits = 4f;
        public const int DefaultPlayerLayer = 7;

        private readonly float[] _skillReadyAt;
        private readonly List<GameObject> _activeSickles = new List<GameObject>(8);
        private readonly List<GameObject> _activeSubEntities = new List<GameObject>(16);
        private readonly Collider2D[] _overlapScratch = new Collider2D[16];

        private Camera _cachedCamera;
        private CameraFollow2D _cachedCameraSource;
        private float _baseBossRimIntensity = 1.15f;

        public DeathBossController Controller { get; }
        public BossDeathData Data { get; }
        public Health Health { get; }
        public DeathMovementMotor Motor { get; }
        public DeathAnimatorBridge Animator { get; }
        public DeathSoulTracker Souls { get; }
        public DeathArenaBounds Bounds { get; set; }
        public PlayerController Player { get; set; }
        public VfxSpawner Vfx { get; set; }
        public HitStop HitStop { get; set; }
        public CameraFollow2D CameraFollow { get; set; }
        public AudioSource SfxSource { get; set; }

        public BossHealthBarHud BossHealthBarHud { get; set; }
        public BossScreenFlashOverlay ScreenFlashOverlay { get; set; }
        public CanvasGroup UltiDarkness { get; set; }
        public SpriteRenderer UltiDarknessBackdrop { get; set; }
        public float UltiDarknessBackdropMaxAlpha { get; set; } = DefaultUltiDarknessBackdropMaxAlpha;
        public CanvasGroup UltiEdgeVignette { get; set; }
        public float UltiEdgeVignetteMaxAlpha { get; set; } = DefaultUltiEdgeVignetteMaxAlpha;
        public SpriteRenderer ChestVortexHalo { get; set; }
        public ParticleSystem CloakWisps { get; set; }
        public Light2D BossRimLight { get; set; }
        public BossCinematicLetterboxOverlay CinematicLetterbox { get; set; }
        public DeathDefeatLightningFx DefeatLightningFx { get; set; }
        public DeathArenaWall[] ArenaWalls { get; set; }
        public Collider2D BossDoor { get; set; }
        public RunSession RunSession { get; set; }
        public LayerMask PlayerTargetMask { get; set; } = 1 << DefaultPlayerLayer;

        public DeathScytheEntity ScythePrefab { get; set; }
        public DeathSickleEntity SicklePrefab { get; set; }
        public DeathChainEntity ChainPrefab { get; set; }
        public HomingSoulProjectile HomingSoulPrefab { get; set; }
        public SoulOrbEntity SoulOrbPrefab { get; set; }

        public GameObject ActiveScythe { get; private set; }
        public DeathScytheEntity ActiveScytheEntity =>
            ActiveScythe != null ? ActiveScythe.GetComponent<DeathScytheEntity>() : null;
        public IReadOnlyList<GameObject> ActiveSickles => _activeSickles;
        public IReadOnlyList<GameObject> ActiveSubEntities => _activeSubEntities;

        /// <summary>Optional spawner wired for Stage 0 sickle waves: (spawnPos, targetHeroPos).</summary>
        public Action<Vector2, Vector2> SickleWaveSpawner { get; set; }

        public float AiLockRemaining { get; private set; }
        public bool IsChargingSkill { get; set; }
        public bool IsCinematicActive { get; set; }
        public bool HasSuperArmor { get; set; }
        public bool IsInvulnerable { get; set; }
        public bool IsBossVisualHidden { get; private set; }
        public Action ActiveSkillInterruptCallback { get; set; }

        public DeathContext(
            DeathBossController controller,
            BossDeathData data,
            Health health,
            DeathMovementMotor motor,
            DeathAnimatorBridge animator,
            DeathSoulTracker souls,
            DeathArenaBounds bounds,
            PlayerController player,
            VfxSpawner vfx,
            HitStop hitStop,
            CameraFollow2D cameraFollow,
            AudioSource sfxSource)
        {
            Controller = controller;
            Data = data;
            Health = health;
            Motor = motor;
            Animator = animator;
            Souls = souls;
            Bounds = bounds;
            Player = player;
            Vfx = vfx;
            HitStop = hitStop;
            CameraFollow = cameraFollow;
            SfxSource = sfxSource;

            int skillCount = Enum.GetValues(typeof(DeathSkillId)).Length;
            _skillReadyAt = new float[skillCount];
        }

        public float ArenaLeftX => Bounds != null ? Bounds.ArenaLeftX : -12.75f;
        public float ArenaRightX => Bounds != null ? Bounds.ArenaRightX : 12.75f;
        public float FloorY => Bounds != null ? Bounds.FloorY : 0f;
        public float CeilingY => Bounds != null ? Bounds.CeilingY : 15f;

        public Vector2 CenterPosition => Motor.Position;
        public float FootY => Motor.Position.y - (Data != null ? Data.HitboxHalfHeightUnits : 2.0625f);

        public Vector2 ShootPosition
        {
            get
            {
                Vector2 offset = Data != null ? Data.ShootOffsetFromFootUnits : new Vector2(1.5625f, 3.5f);
                return new Vector2(
                    Motor.Position.x + Motor.FacingDirection * offset.x,
                    FootY + offset.y);
            }
        }

        public Vector2 ChestWorldPosition
        {
            get
            {
                if (Data == null)
                {
                    return Motor.Position + new Vector2(0f, 0.75f);
                }

                string clip = Animator != null ? Animator.CurrentClipName : null;
                int frame = Animator != null ? Animator.CurrentFrameIndex : 0;
                return Motor.Position + Data.GetChestOffsetFromCenter(clip, frame, Motor.FacingDirection);
            }
        }

        public Vector2 HeroFootPosition =>
            Player != null ? (Vector2)Player.transform.position : new Vector2(0f, FloorY);

        public Vector2 HeroCenterPosition =>
            HeroFootPosition + new Vector2(0f, DefaultHeroCenterHeightOffset);

        public Vector2 HeroHeadPosition =>
            HeroFootPosition + new Vector2(0f, DefaultHeroHeadHeightOffset);

        public float DistanceToHero => Vector2.Distance(CenterPosition, HeroCenterPosition);

        public bool IsRunEnded => RunSession != null && RunSession.IsEnded;

        public bool IsPlayerAlive => Player != null && Player.Health != null && Player.Health.IsAlive;

        public float SpeedMultiplier
        {
            get
            {
                BossDeathData.EscalationStageConfig stage = CurrentStageConfig;
                return stage != null ? stage.SpeedMultiplier : 1f;
            }
        }

        public BossDeathData.EscalationStageConfig CurrentStageConfig =>
            Data != null ? Data.GetStage(Controller.CurrentStage) : null;

        public bool IsSkillUnlocked(DeathSkillId skillId)
        {
            BossDeathData.EscalationStageConfig stage = CurrentStageConfig;
            return stage != null && stage.IsSkillUnlocked(skillId);
        }

        public bool IsSkillReady(DeathSkillId skillId)
        {
            int idx = (int)skillId;
            if (idx < 0 || idx >= _skillReadyAt.Length)
            {
                return false;
            }

            return Controller.Now >= _skillReadyAt[idx];
        }

        public void PutSkillOnCooldown(DeathSkillId skillId, float? overrideSeconds = null)
        {
            int idx = (int)skillId;
            if (idx < 0 || idx >= _skillReadyAt.Length)
            {
                return;
            }

            float cooldown = overrideSeconds ?? (Data != null && Data.GetSkill(skillId) != null
                ? Data.GetSkill(skillId).CooldownSeconds
                : 0f);
            _skillReadyAt[idx] = Controller.Now + Mathf.Max(0f, cooldown);
        }

        public void ResetAllCooldowns()
        {
            for (int i = 0; i < _skillReadyAt.Length; i++)
            {
                _skillReadyAt[i] = 0f;
            }
        }

        public void LockAi(float seconds)
        {
            AiLockRemaining = Mathf.Max(AiLockRemaining, Mathf.Max(0f, seconds));
        }

        public void ClearAiLock()
        {
            AiLockRemaining = 0f;
        }

        public void TickAiLock(float dt)
        {
            if (AiLockRemaining > 0f && dt > 0f)
            {
                AiLockRemaining = Mathf.Max(0f, AiLockRemaining - dt);
            }
        }

        public void InterruptActiveSkill()
        {
            IsChargingSkill = false;
            Action callback = ActiveSkillInterruptCallback;
            ActiveSkillInterruptCallback = null;
            callback?.Invoke();
        }

        public void PlaySfx(AudioClip clip, float volume = 1f)
        {
            if (clip != null && SfxSource != null && SfxSource.isActiveAndEnabled)
            {
                SfxSource.PlayOneShot(clip, Mathf.Clamp01(volume));
            }
        }

        public void SetUltiDarknessAlpha(float alpha)
        {
            float clamped = Mathf.Clamp01(alpha);

            if (UltiDarknessBackdrop != null)
            {
                bool active = clamped > 0.001f;
                if (active && !UltiDarknessBackdrop.gameObject.activeSelf)
                {
                    UltiDarknessBackdrop.gameObject.SetActive(true);
                }

                Color c = UltiDarknessBackdrop.color;
                c.a = clamped * Mathf.Clamp01(UltiDarknessBackdropMaxAlpha);
                UltiDarknessBackdrop.color = c;
                UltiDarknessBackdrop.enabled = active;

                if (active)
                {
                    SyncUltiDarknessBackdropToCamera();
                }
            }

            if (UltiDarkness != null)
            {
                UltiDarkness.alpha = clamped;
                UltiDarkness.blocksRaycasts = false;
                UltiDarkness.interactable = false;
            }

            if (UltiEdgeVignette != null)
            {
                float vignetteAlpha = clamped * Mathf.Clamp01(UltiEdgeVignetteMaxAlpha);
                UltiEdgeVignette.alpha = vignetteAlpha;
                UltiEdgeVignette.blocksRaycasts = false;
                UltiEdgeVignette.interactable = false;
            }

            ApplyChestVortexAlpha(clamped);
        }

        public void TickChestVortex(float dt, float darknessAlpha)
        {
            if (ChestVortexHalo == null)
            {
                return;
            }

            float clamped = Mathf.Clamp01(darknessAlpha);
            ApplyChestVortexAlpha(clamped);
            if (clamped > 0.001f && dt > 0f)
            {
                ChestVortexHalo.transform.Rotate(0f, 0f, -135f * dt);
            }
        }

        public void BurstCloakWisps(int count = 14)
        {
            if (CloakWisps != null && count > 0 && Application.isPlaying)
            {
                CloakWisps.Emit(count);
            }
        }

        private void ApplyChestVortexAlpha(float darknessAlpha)
        {
            if (ChestVortexHalo == null)
            {
                return;
            }

            bool active = darknessAlpha > 0.001f && !IsBossVisualHidden;
            ChestVortexHalo.enabled = active;
            if (!active)
            {
                Color cOff = ChestVortexHalo.color;
                cOff.a = 0f;
                ChestVortexHalo.color = cOff;
                ChestVortexHalo.transform.localScale = new Vector3(0.20f, 0.20f, 1f);
                ChestVortexHalo.transform.localRotation = Quaternion.identity;
                return;
            }

            float scale = Mathf.Lerp(0.18f, 0.54f, darknessAlpha);
            ChestVortexHalo.transform.localScale = new Vector3(scale, scale, 1f);
            Color c = ChestVortexHalo.color;
            c.a = Mathf.Clamp01(darknessAlpha * 0.62f);
            ChestVortexHalo.color = c;
        }

        public void SyncUltiDarknessBackdropToCamera()
        {
            if (UltiDarknessBackdrop == null || !UltiDarknessBackdrop.enabled)
            {
                return;
            }

            Camera cam = ResolveTrackingCamera();
            if (cam == null)
            {
                return;
            }

            Transform backdropTransform = UltiDarknessBackdrop.transform;
            Vector3 camPos = cam.transform.position;
            Vector3 currentPos = backdropTransform.position;
            backdropTransform.position = new Vector3(camPos.x, camPos.y, currentPos.z);

            if (cam.orthographic && UltiDarknessBackdrop.sprite != null)
            {
                Vector2 spriteSize = UltiDarknessBackdrop.sprite.bounds.size;
                if (spriteSize.x > 1e-4f && spriteSize.y > 1e-4f)
                {
                    float viewHeight = cam.orthographicSize * 2f + UltiBackdropViewportPaddingUnits;
                    float aspect = cam.aspect > 0.1f ? cam.aspect : (16f / 9f);
                    float viewWidth = viewHeight * aspect + UltiBackdropViewportPaddingUnits;
                    float reqScaleX = viewWidth / spriteSize.x;
                    float reqScaleY = viewHeight / spriteSize.y;

                    Vector3 localScale = backdropTransform.localScale;
                    if (Mathf.Abs(localScale.x) < reqScaleX || Mathf.Abs(localScale.y) < reqScaleY)
                    {
                        backdropTransform.localScale = new Vector3(
                            Mathf.Max(Mathf.Abs(localScale.x), reqScaleX),
                            Mathf.Max(Mathf.Abs(localScale.y), reqScaleY),
                            localScale.z == 0f ? 1f : localScale.z);
                    }
                }
            }
        }

        public void CancelNonMenuHitStop()
        {
            if (HitStop != null)
            {
                if (!HitStop.IsMenuPaused)
                {
                    HitStop.enabled = false;
                    HitStop.enabled = true;
                    Time.timeScale = 1f;
                }
            }
            else
            {
                Time.timeScale = 1f;
            }
        }

        public void ReleasePlayerChokeIfActive()
        {
            if (Player != null && Player.IsInForcedLock)
            {
                Player.EndChokeLock();
                if (Player.IsInForcedLock)
                {
                    Player.RestorePlayerControlAndPhysics();
                }
            }
        }

        public void RestoreCameraAndHud(bool snapCamera = true, bool restoreBossHud = true)
        {
            SetUltiDarknessAlpha(0f);

            if (CameraFollow != null)
            {
                CameraFollow.EndFocusOverride(snapCamera ? 0f : -1f);
                if (snapCamera)
                {
                    CameraFollow.SnapToTarget();
                }
            }

            DarkFantasyHud.SetVisible(true);

            if (restoreBossHud && BossHealthBarHud != null)
            {
                BossHealthBarHud.SetVisible(true, immediate: snapCamera);
            }

            CancelNonMenuHitStop();
        }

        public void OpenArenaWalls()
        {
            if (ArenaWalls == null)
            {
                return;
            }

            for (int i = 0; i < ArenaWalls.Length; i++)
            {
                if (ArenaWalls[i] != null)
                {
                    ArenaWalls[i].Open();
                }
            }
        }

        public void OpenBossDoor()
        {
            if (BossDoor != null)
            {
                BossDoor.enabled = false;
            }
        }

        public void SyncBaseBossRimIntensity(float intensity)
        {
            _baseBossRimIntensity = Mathf.Max(0.1f, intensity);
            if (BossRimLight != null && !IsBossVisualHidden)
            {
                BossRimLight.intensity = _baseBossRimIntensity;
            }
        }

        public void SetBossRimIntensityMultiplier(float multiplier)
        {
            if (BossRimLight != null && !IsBossVisualHidden)
            {
                BossRimLight.intensity = _baseBossRimIntensity * Mathf.Max(0f, multiplier);
            }
        }

        public void SetBossVisualVisible(bool visible)
        {
            IsBossVisualHidden = !visible;
            if (Animator != null && Animator.SpriteRenderer != null)
            {
                Animator.SpriteRenderer.enabled = visible;
            }

            if (BossRimLight != null)
            {
                BossRimLight.enabled = visible;
                if (visible)
                {
                    BossRimLight.intensity = _baseBossRimIntensity;
                }
            }

            if (!visible)
            {
                ApplyChestVortexAlpha(0f);
                if (CloakWisps != null)
                {
                    CloakWisps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                }
            }
            else if (CloakWisps != null && Application.isPlaying && !CloakWisps.isPlaying)
            {
                CloakWisps.Play(true);
            }
        }

        public DeathScytheEntity SpawnScythe(
            Vector2 startPos,
            Vector2 targetPos,
            float speedUnitsPerSec,
            int damage,
            Action<Health, DamageInfo> onHit = null,
            float? hitboxWidthUnits = null,
            float? hitboxHeightUnits = null)
        {
            DeathScytheEntity scythe = ScythePrefab != null
                ? UnityEngine.Object.Instantiate(ScythePrefab, startPos, Quaternion.identity)
                : new GameObject("DeathScythe").AddComponent<DeathScytheEntity>();

            scythe.AutoTickInUnityLifecycle = Controller.AutoStepInUnityLifecycle;
            scythe.Initialize(
                startPos,
                targetPos,
                speedUnitsPerSec,
                damage,
                PlayerTargetMask,
                onHit,
                hitboxWidthUnits,
                hitboxHeightUnits);
            RegisterActiveScythe(scythe.gameObject);
            return scythe;
        }

        public DeathChainEntity SpawnChain(
            Vector2 originPos,
            Transform target,
            float grabRadius,
            Action<DeathChainEntity, Vector2> onTargetGrabbed,
            Vector2 targetOffset = default,
            VfxDefinition grabVfx = null,
            AudioClip grabSfx = null)
        {
            DeathChainEntity chain = ChainPrefab != null
                ? UnityEngine.Object.Instantiate(ChainPrefab, originPos, Quaternion.identity)
                : new GameObject("DeathChain").AddComponent<DeathChainEntity>();

            chain.AutoTickInUnityLifecycle = Controller.AutoStepInUnityLifecycle;
            chain.Initialize(
                originPos,
                target,
                grabRadius,
                onTargetGrabbed,
                targetOffset,
                Vfx,
                grabVfx,
                grabSfx);
            RegisterSubEntity(chain.gameObject);
            return chain;
        }

        public HomingSoulProjectile SpawnHomingSoul(
            Vector2 originPos,
            float initialAngleRad,
            float initialSpeedUnitsPerSec,
            float lifetime,
            int damage,
            Transform target,
            Action<HomingSoulProjectile> onExpiredOrHit = null,
            Vector2 targetOffset = default,
            AudioClip hitSfx = null,
            VfxDefinition hitVfx = null)
        {
            HomingSoulProjectile projectile = HomingSoulPrefab != null
                ? UnityEngine.Object.Instantiate(HomingSoulPrefab, originPos, Quaternion.identity)
                : new GameObject("HomingSoulProjectile").AddComponent<HomingSoulProjectile>();

            projectile.AutoTickInUnityLifecycle = Controller.AutoStepInUnityLifecycle;
            projectile.Initialize(
                originPos,
                initialAngleRad,
                initialSpeedUnitsPerSec,
                lifetime,
                damage,
                target,
                PlayerTargetMask,
                onExpiredOrHit,
                targetOffset,
                hitSfx,
                Vfx,
                hitVfx);
            RegisterSubEntity(projectile.gameObject);
            return projectile;
        }

        public DeathSickleEntity SpawnSickle(Vector2 spawnPos)
        {
            DeathSickleEntity sickle = SicklePrefab != null
                ? UnityEngine.Object.Instantiate(SicklePrefab, spawnPos, Quaternion.identity)
                : CreateRuntimeSickle(spawnPos);

            sickle.AutoTickInUnityLifecycle = Controller.AutoStepInUnityLifecycle;
            float speed = Data != null ? Data.SickleSpeedUnitsPerSec : DeathSickleEntity.DefaultSpeedUnitsPerSec;
            int damage = Data != null ? Data.SickleDamage : 14;
            Transform target = Player != null ? Player.transform : null;
            sickle.Initialize(
                spawnPos,
                target,
                speed,
                damage,
                PlayerTargetMask,
                onDestroyed: null,
                spawnSfx: Data != null ? Data.Audio.SickleSpawnSfx : null,
                breakSfx: Data != null ? Data.Audio.SickleBreakSfx : null,
                vfxSpawner: Vfx,
                breakVfx: Data != null ? Data.Vfx.ScytheDeleteVfx : null);
            sickle.SetArenaClamp(ArenaLeftX, ArenaRightX, FloorY + 0.5f, CeilingY - 0.5f);
            RegisterActiveSickle(sickle.gameObject);
            return sickle;
        }

        public ISoulOrbVisual SpawnSoulOrb(int slotIndex, Vector2 spawnPos)
        {
            SoulOrbEntity orb = SoulOrbPrefab != null
                ? UnityEngine.Object.Instantiate(SoulOrbPrefab, spawnPos, Quaternion.identity)
                : new GameObject($"SoulOrb_{slotIndex}").AddComponent<SoulOrbEntity>();
            orb.AutoTickInUnityLifecycle = false;
            return orb;
        }

        /// <summary>
        /// Steps active sub-entities deterministically when AutoStepInUnityLifecycle is false (EditMode tests).
        /// Skips entities whose AutoTickInUnityLifecycle is true so PlayMode never double-ticks.
        /// </summary>
        public void TickManagedSubEntities(float dt)
        {
            if (dt <= 0f || _activeSubEntities.Count == 0)
            {
                return;
            }

            for (int i = _activeSubEntities.Count - 1; i >= 0; i--)
            {
                GameObject entity = _activeSubEntities[i];
                if (entity == null)
                {
                    _activeSubEntities.RemoveAt(i);
                    continue;
                }

                if (entity.TryGetComponent(out DeathScytheEntity scythe))
                {
                    if (!scythe.AutoTickInUnityLifecycle)
                    {
                        scythe.Tick(dt);
                    }

                    continue;
                }

                if (entity.TryGetComponent(out DeathChainEntity chain))
                {
                    if (!chain.AutoTickInUnityLifecycle)
                    {
                        chain.Tick(dt);
                    }

                    continue;
                }

                if (entity.TryGetComponent(out HomingSoulProjectile homing))
                {
                    if (!homing.AutoTickInUnityLifecycle)
                    {
                        homing.Tick(dt);
                    }

                    continue;
                }

                if (entity.TryGetComponent(out DeathSickleEntity sickle))
                {
                    if (!sickle.AutoTickInUnityLifecycle)
                    {
                        sickle.Tick(dt);
                    }
                }
            }
        }

        /// <summary>
        /// Evaluates a world-space rectangular hitbox against PlayerTargetMask without heap allocations.
        /// Returns true if the Player (or any target Health) took damage.
        /// </summary>
        public bool TryDealBoxDamage(
            Vector2 boxCenter,
            Vector2 boxSize,
            int damage,
            int pushDirection,
            float knockback,
            Func<Health, bool> canHitTarget,
            Action<Health, DamageInfo> onHit)
        {
            if (damage <= 0 || boxSize.x <= 0f || boxSize.y <= 0f)
            {
                return false;
            }

            bool hitAny = false;
            var filter = new ContactFilter2D
            {
                useLayerMask = true,
                layerMask = PlayerTargetMask,
                useTriggers = true
            };

            int count = Physics2D.OverlapBox(boxCenter, boxSize, 0f, filter, _overlapScratch);
            bool hitPlayerFromPhysics = false;

            for (int i = 0; i < count; i++)
            {
                Collider2D col = _overlapScratch[i];
                _overlapScratch[i] = null;
                if (col == null)
                {
                    continue;
                }

                Health targetHealth = ResolveHealth(col);
                if (targetHealth == null || !targetHealth.IsAlive)
                {
                    continue;
                }

                if (canHitTarget != null && !canHitTarget(targetHealth))
                {
                    continue;
                }

                if (Player != null && targetHealth == Player.Health)
                {
                    hitPlayerFromPhysics = true;
                }

                int dir = pushDirection != 0 ? pushDirection : (col.bounds.center.x >= boxCenter.x ? 1 : -1);
                var info = new DamageInfo(damage, dir, knockback, 0f, false, Controller.gameObject);
                if (targetHealth.TakeDamage(info))
                {
                    hitAny = true;
                    onHit?.Invoke(targetHealth, info);
                }
            }

            if (!hitPlayerFromPhysics && Player != null && Player.Health != null && Player.Health.IsAlive)
            {
                if ((canHitTarget == null || canHitTarget(Player.Health)) &&
                    DoesPlayerOverlapBox(boxCenter, boxSize))
                {
                    int dir = pushDirection != 0 ? pushDirection : (HeroCenterPosition.x >= boxCenter.x ? 1 : -1);
                    var info = new DamageInfo(damage, dir, knockback, 0f, false, Controller.gameObject);
                    if (Player.Health.TakeDamage(info))
                    {
                        hitAny = true;
                        onHit?.Invoke(Player.Health, info);
                    }
                }
            }

            return hitAny;
        }

        /// <summary>
        /// Evaluates a world-space circular hitbox against PlayerTargetMask without heap allocations.
        /// </summary>
        public bool TryDealCircleDamage(
            Vector2 circleCenter,
            float radius,
            int damage,
            float knockback,
            Action<Health, DamageInfo> onHit = null)
        {
            if (damage <= 0 || radius <= 0f)
            {
                return false;
            }

            bool hitAny = false;
            var filter = new ContactFilter2D
            {
                useLayerMask = true,
                layerMask = PlayerTargetMask,
                useTriggers = true
            };

            int count = Physics2D.OverlapCircle(circleCenter, radius, filter, _overlapScratch);
            bool hitPlayerFromPhysics = false;

            for (int i = 0; i < count; i++)
            {
                Collider2D col = _overlapScratch[i];
                _overlapScratch[i] = null;
                if (col == null)
                {
                    continue;
                }

                Health targetHealth = ResolveHealth(col);
                if (targetHealth == null || !targetHealth.IsAlive)
                {
                    continue;
                }

                if (Player != null && targetHealth == Player.Health)
                {
                    hitPlayerFromPhysics = true;
                }

                int dir = col.bounds.center.x >= circleCenter.x ? 1 : -1;
                var info = new DamageInfo(damage, dir, knockback, 0f, false, Controller.gameObject);
                if (targetHealth.TakeDamage(info))
                {
                    hitAny = true;
                    onHit?.Invoke(targetHealth, info);
                }
            }

            if (!hitPlayerFromPhysics && Player != null && Player.Health != null && Player.Health.IsAlive)
            {
                if (Vector2.Distance(HeroCenterPosition, circleCenter) <= radius + 0.45f)
                {
                    int dir = HeroCenterPosition.x >= circleCenter.x ? 1 : -1;
                    var info = new DamageInfo(damage, dir, knockback, 0f, false, Controller.gameObject);
                    if (Player.Health.TakeDamage(info))
                    {
                        hitAny = true;
                        onHit?.Invoke(Player.Health, info);
                    }
                }
            }

            return hitAny;
        }

        public void RegisterActiveScythe(GameObject scythe)
        {
            DestroyActiveScythe();
            ActiveScythe = scythe;
            if (scythe != null && !_activeSubEntities.Contains(scythe))
            {
                _activeSubEntities.Add(scythe);
            }
        }

        public void RegisterActiveSickle(GameObject sickle)
        {
            if (sickle == null)
            {
                return;
            }

            CompactActiveSickles();
            if (!_activeSickles.Contains(sickle))
            {
                _activeSickles.Add(sickle);
            }

            if (!_activeSubEntities.Contains(sickle))
            {
                _activeSubEntities.Add(sickle);
            }
        }

        public void RegisterSubEntity(GameObject entity)
        {
            if (entity != null && !_activeSubEntities.Contains(entity))
            {
                _activeSubEntities.Add(entity);
            }
        }

        public int ActiveSickleCount
        {
            get
            {
                CompactActiveSickles();
                return _activeSickles.Count;
            }
        }

        public void DestroyActiveScythe()
        {
            if (ActiveScythe != null)
            {
                _activeSubEntities.Remove(ActiveScythe);
                DestroySafe(ActiveScythe);
                ActiveScythe = null;
            }
        }

        public void DestroyActiveSickles()
        {
            for (int i = _activeSickles.Count - 1; i >= 0; i--)
            {
                GameObject sickle = _activeSickles[i];
                if (sickle != null)
                {
                    _activeSubEntities.Remove(sickle);
                    DestroySafe(sickle);
                }
            }

            _activeSickles.Clear();
        }

        public void DestroyAllSubEntities()
        {
            DestroyActiveScythe();
            DestroyActiveSickles();

            for (int i = _activeSubEntities.Count - 1; i >= 0; i--)
            {
                GameObject entity = _activeSubEntities[i];
                if (entity != null)
                {
                    DestroySafe(entity);
                }
            }

            _activeSubEntities.Clear();
        }

        private Camera ResolveTrackingCamera()
        {
            if (CameraFollow != null)
            {
                if (_cachedCamera == null || _cachedCameraSource != CameraFollow)
                {
                    _cachedCameraSource = CameraFollow;
                    CameraFollow.TryGetComponent(out _cachedCamera);
                }

                if (_cachedCamera != null)
                {
                    return _cachedCamera;
                }
            }

            if (_cachedCamera != null)
            {
                return _cachedCamera;
            }

            _cachedCamera = Camera.main;
            return _cachedCamera;
        }

        private bool DoesPlayerOverlapBox(Vector2 boxCenter, Vector2 boxSize)
        {
            Vector2 half = boxSize * 0.5f;
            float boxMinX = boxCenter.x - half.x;
            float boxMaxX = boxCenter.x + half.x;
            float boxMinY = boxCenter.y - half.y;
            float boxMaxY = boxCenter.y + half.y;

            if (Player.TryGetComponent(out BoxCollider2D box))
            {
                Vector2 pCenter = (Vector2)Player.transform.position + box.offset;
                Vector2 pHalf = box.size * 0.5f;
                return pCenter.x + pHalf.x >= boxMinX && pCenter.x - pHalf.x <= boxMaxX &&
                       pCenter.y + pHalf.y >= boxMinY && pCenter.y - pHalf.y <= boxMaxY;
            }

            Vector2 center = HeroCenterPosition;
            return center.x >= boxMinX && center.x <= boxMaxX &&
                   center.y >= boxMinY && center.y <= boxMaxY;
        }

        private static Health ResolveHealth(Collider2D col)
        {
            if (col.TryGetComponent(out Hurtbox hurtbox) && hurtbox.Target is Health hurtHealth)
            {
                return hurtHealth;
            }

            return col.GetComponentInParent<Health>();
        }

        private static DeathSickleEntity CreateRuntimeSickle(Vector2 spawnPos)
        {
            var go = new GameObject("DeathSickle");
            go.transform.position = spawnPos;
            go.AddComponent<Health>();
            return go.AddComponent<DeathSickleEntity>();
        }

        private void CompactActiveSickles()
        {
            for (int i = _activeSickles.Count - 1; i >= 0; i--)
            {
                if (_activeSickles[i] == null)
                {
                    _activeSickles.RemoveAt(i);
                }
            }
        }

        private static void DestroySafe(GameObject obj)
        {
            if (obj == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(obj);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(obj);
            }
        }
    }
}
