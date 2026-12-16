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
using UnityEngine.SceneManagement;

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
        private const float ChestVortexMaxAlpha = 0.20f;
        public const float CorpseVisualLocalOffsetY = 0.50f;
        public const float ProneCorpseRootOffsetY = 0.04f;
        public const int DefaultPlayerLayer = 7;

        private static readonly Color ChestVortexVioletColor = new Color(0.48f, 0.26f, 1.0f, 1f);

        private readonly float[] _skillReadyAt;
        private readonly List<GameObject> _activeSickles = new List<GameObject>(8);
        private readonly List<GameObject> _activeSubEntities = new List<GameObject>(16);
        private readonly List<DeathChainEntity> _activeChains = new List<DeathChainEntity>(8);
        private readonly List<HomingSoulProjectile> _activeHomingSouls = new List<HomingSoulProjectile>(12);
        private readonly List<DeathSickleEntity> _activeSickleEntities = new List<DeathSickleEntity>(8);
        private readonly Stack<DeathChainEntity> _chainPool = new Stack<DeathChainEntity>(4);
        private readonly Stack<HomingSoulProjectile> _homingSoulPool = new Stack<HomingSoulProjectile>(10);
        private readonly Stack<DeathSickleEntity> _sicklePool = new Stack<DeathSickleEntity>(4);
        private readonly Stack<SoulOrbEntity> _soulOrbPool = new Stack<SoulOrbEntity>(6);
        private readonly HashSet<SoulOrbEntity> _ownedSoulOrbs = new HashSet<SoulOrbEntity>();
        private readonly HashSet<Health> _hitDedupScratch = new HashSet<Health>();
        private readonly Collider2D[] _overlapScratch = new Collider2D[16];

        private DeathScytheEntity _activeScytheEntity;
        private Transform _poolRoot;
        private bool _poolsPrewarmed;
        private Camera _cachedCamera;
        private CameraFollow2D _cachedCameraSource;
        private float _baseBossRimIntensity = 1.15f;
        private bool _hasCorpseBaselineRim;
        private Color _corpseBaselineRimColor = Color.white;
        private float _corpseBaselineRimOuterRadius = 4.2f;
        private bool _hasCorpseBaselineCloakRate;
        private ParticleSystem.MinMaxCurve _corpseBaselineCloakEmissionRate;
        private bool _hasCorpseBaselineVisualLocalPos;
        private Vector3 _corpseBaselineVisualLocalPos;
        private bool _hasArenaFloorMistBaseAlpha;
        private float _arenaFloorMistBaseAlpha = 1f;
        private bool _searchedArenaFloorMist;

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
        public SpriteRenderer ArenaFloorMist { get; set; }
        public CanvasGroup UltiEdgeVignette { get; set; }
        public float UltiEdgeVignetteMaxAlpha { get; set; } = DefaultUltiEdgeVignetteMaxAlpha;
        public SpriteRenderer ChestVortexHalo { get; set; }
        public ParticleSystem CloakWisps { get; set; }
        public Light2D BossRimLight { get; set; }
        public BossCinematicLetterboxOverlay CinematicLetterbox { get; set; }
        public DeathDefeatLightningFx DefeatLightningFx { get; set; }
        public Collider2D HurtboxCollider { get; set; }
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
            _activeScytheEntity != null ? _activeScytheEntity : (ActiveScythe != null ? ActiveScythe.GetComponent<DeathScytheEntity>() : null);
        public IReadOnlyList<GameObject> ActiveSickles => _activeSickles;
        public IReadOnlyList<GameObject> ActiveSubEntities => _activeSubEntities;
        public int PooledChainCount => _chainPool.Count;
        public int PooledHomingSoulCount => _homingSoulPool.Count;
        public int PooledSickleCount => _sicklePool.Count;
        public int PooledSoulOrbCount => _soulOrbPool.Count;

        /// <summary>Optional spawner wired for Stage 0 sickle waves: (spawnPos, targetHeroPos).</summary>
        public Action<Vector2, Vector2> SickleWaveSpawner { get; set; }

        public float AiLockRemaining { get; private set; }
        public bool IsChargingSkill { get; set; }
        public bool IsCinematicActive { get; set; }
        public bool HasSuperArmor { get; set; }
        public bool IsInvulnerable { get; set; }
        public bool IsBossVisualHidden { get; private set; }
        public bool IsBossCorpseOnGround { get; private set; }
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
            CaptureCorpseBaselineVisualLocalPosition();
        }

        public float ArenaLeftX => Bounds != null ? Bounds.ArenaLeftX : -12.75f;
        public float ArenaRightX => Bounds != null ? Bounds.ArenaRightX : 12.75f;
        public float FloorY => Bounds != null ? Bounds.FloorY : 0f;
        public float CeilingY => Bounds != null ? Bounds.CeilingY : 15f;

        public Vector2 CenterPosition => Motor.Position;
        public float FootY => Motor.Position.y - (Data != null ? Data.HitboxHalfHeightUnits : 2.0625f);
        public Vector2 FootWorldPosition => new Vector2(CenterPosition.x, FootY);
        public SpriteRenderer BossSpriteRenderer => Animator != null ? Animator.SpriteRenderer : null;
        public Transform BossVisualTransform =>
            Animator != null && Animator.SpriteRenderer != null
                ? Animator.SpriteRenderer.transform
                : (Controller != null ? Controller.transform : null);
        public Vector3 BossVisualFootLocalOffset =>
            Animator != null && Animator.SpriteRenderer != null
                ? Vector3.zero
                : new Vector3(0f, -(Data != null ? Data.HitboxHalfHeightUnits : 2.0625f), 0f);
        public Transform ChestAnchorTransform
        {
            get
            {
                if (ChestVortexHalo == null)
                {
                    return null;
                }

                Transform parent = ChestVortexHalo.transform.parent;
                if (parent != null && Controller != null && parent.parent == Controller.transform &&
                    string.Equals(parent.name, "ChestAnchor", StringComparison.Ordinal))
                {
                    return parent;
                }

                return ChestVortexHalo.transform;
            }
        }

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

            ApplyArenaFloorMistFade(clamped);
            ApplyChestVortexAlpha(clamped);
        }

        public void SyncChestAnchorPosition()
        {
            if (ChestVortexHalo == null)
            {
                return;
            }

            Vector2 chestPos = ChestWorldPosition;
            Transform vortexTr = ChestVortexHalo.transform;
            Transform anchorTr = vortexTr.parent;
            if (anchorTr != null && Controller != null && anchorTr.parent == Controller.transform &&
                string.Equals(anchorTr.name, "ChestAnchor", StringComparison.Ordinal))
            {
                anchorTr.position = new Vector3(chestPos.x, chestPos.y, anchorTr.position.z);
                vortexTr.localPosition = Vector3.zero;
            }
            else
            {
                vortexTr.position = new Vector3(chestPos.x, chestPos.y, vortexTr.position.z);
            }
        }

        public void TickChestVortex(float dt, float darknessAlpha)
        {
            if (ChestVortexHalo == null)
            {
                return;
            }

            SyncChestAnchorPosition();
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

        private void ApplyArenaFloorMistFade(float darknessAlpha)
        {
            if (darknessAlpha <= 0.001f && ArenaFloorMist == null)
            {
                return;
            }

            SpriteRenderer floorMist = ResolveArenaFloorMist();
            if (floorMist == null)
            {
                return;
            }

            Color mistColor = floorMist.color;
            if (!_hasArenaFloorMistBaseAlpha)
            {
                _arenaFloorMistBaseAlpha = mistColor.a > 0.001f ? mistColor.a : 1f;
                _hasArenaFloorMistBaseAlpha = true;
            }

            mistColor.a = darknessAlpha <= 0.001f
                ? _arenaFloorMistBaseAlpha
                : _arenaFloorMistBaseAlpha * (1f - darknessAlpha);
            floorMist.color = mistColor;
        }

        private SpriteRenderer ResolveArenaFloorMist()
        {
            if (ArenaFloorMist != null)
            {
                return ArenaFloorMist;
            }

            if (_searchedArenaFloorMist || Controller == null || !Controller.gameObject.activeInHierarchy)
            {
                return null;
            }

            Scene scene = Controller.gameObject.scene;
            if (!scene.IsValid() || !scene.isLoaded)
            {
                return null;
            }

            _searchedArenaFloorMist = true;
            ArenaFloorMist = FindArenaFloorMistInScene(scene);
            return ArenaFloorMist;
        }

        internal static SpriteRenderer FindArenaFloorMistInScene(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded)
            {
                return null;
            }

            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                GameObject root = roots[i];
                if (root == null)
                {
                    continue;
                }

                SpriteRenderer found = FindNamedSpriteRendererRecursive(root.transform, "Mist_ArenaFloor");
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        private static SpriteRenderer FindNamedSpriteRendererRecursive(Transform current, string targetName)
        {
            if (current == null)
            {
                return null;
            }

            if (string.Equals(current.name, targetName, StringComparison.Ordinal) &&
                current.TryGetComponent(out SpriteRenderer directSr))
            {
                return directSr;
            }

            int childCount = current.childCount;
            for (int i = 0; i < childCount; i++)
            {
                SpriteRenderer childSr = FindNamedSpriteRendererRecursive(current.GetChild(i), targetName);
                if (childSr != null)
                {
                    return childSr;
                }
            }

            return null;
        }

        private void ApplyChestVortexAlpha(float darknessAlpha)
        {
            if (ChestVortexHalo == null)
            {
                return;
            }

            SyncChestAnchorPosition();
            bool active = darknessAlpha > 0.001f && !IsBossVisualHidden;
            ChestVortexHalo.enabled = active;
            if (!active)
            {
                Color cOff = ChestVortexVioletColor;
                cOff.a = 0f;
                ChestVortexHalo.color = cOff;
                ChestVortexHalo.transform.localScale = new Vector3(0.10f, 0.10f, 1f);
                ChestVortexHalo.transform.localRotation = Quaternion.identity;
                return;
            }

            float scale = Mathf.Lerp(0.10f, 0.28f, darknessAlpha);
            ChestVortexHalo.transform.localScale = new Vector3(scale, scale, 1f);
            Color c = ChestVortexVioletColor;
            c.a = Mathf.Clamp01(darknessAlpha * ChestVortexMaxAlpha);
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
            BossEncounterController.ResetNonMenuHitStop(HitStop);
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

            if (Player == null || Player.Health == null || Player.Health.IsAlive)
            {
                DarkFantasyHud.SetVisible(true);
            }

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
            if (visible && IsBossCorpseOnGround)
            {
                SetBossCorpseOnGround(false, FloorY);
            }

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

        public void CaptureCorpseBaselineVisualLocalPosition()
        {
            if (!_hasCorpseBaselineVisualLocalPos && Animator != null && Animator.SpriteRenderer != null)
            {
                _corpseBaselineVisualLocalPos = Animator.SpriteRenderer.transform.localPosition;
                _hasCorpseBaselineVisualLocalPos = true;
            }
        }

        public void SetBossCorpseOnGround(bool onGround, float floorY)
        {
            IsBossCorpseOnGround = onGround;
            float defaultVisualOffsetY = -(Data != null ? Data.HitboxHalfHeightUnits : 2.0625f);

            if (onGround)
            {
                CaptureCorpseBaselineVisualLocalPosition();
                IsBossVisualHidden = false;
                bool usingProneCorpse = Animator != null &&
                    string.Equals(Animator.CurrentClipName, DeathAnimatorBridge.DeathProneLoopStateName, StringComparison.OrdinalIgnoreCase);
                float rootOffsetY = usingProneCorpse ? ProneCorpseRootOffsetY : 0.55f;
                Vector2 corpseRootPos = new Vector2(CenterPosition.x, floorY + rootOffsetY);
                Motor.SnapTo(corpseRootPos);
                Controller?.SyncTransformToMotor();

                if (HurtboxCollider != null)
                {
                    HurtboxCollider.enabled = false;
                }

                if (Animator != null)
                {
                    if (Animator.SpriteRenderer != null)
                    {
                        Animator.SpriteRenderer.enabled = true;
                        Animator.SpriteRenderer.sortingOrder = 10;
                        Animator.SpriteRenderer.color = new Color(0.78f, 0.74f, 0.86f, 1f);
                        Transform visTr = Animator.SpriteRenderer.transform;
                        visTr.localPosition = usingProneCorpse
                            ? Vector3.zero
                            : new Vector3(0f, CorpseVisualLocalOffsetY, 0f);
                        visTr.localRotation = Quaternion.identity;
                    }

                    if (Animator.Animator != null && Animator.Animator.isActiveAndEnabled)
                    {
                        Animator.Animator.speed = usingProneCorpse ? 1.0f : 0.25f;
                    }
                }

                ApplyChestVortexAlpha(0f);

                if (BossRimLight != null)
                {
                    if (!_hasCorpseBaselineRim)
                    {
                        _corpseBaselineRimColor = BossRimLight.color;
                        _corpseBaselineRimOuterRadius = BossRimLight.pointLightOuterRadius;
                        _hasCorpseBaselineRim = true;
                    }

                    BossRimLight.enabled = true;
                    BossRimLight.color = new Color32(157, 120, 255, 255);
                    BossRimLight.intensity = 0.35f;
                    BossRimLight.pointLightOuterRadius = 2.8f;
                }

                if (CloakWisps != null)
                {
                    var emission = CloakWisps.emission;
                    if (!_hasCorpseBaselineCloakRate)
                    {
                        _corpseBaselineCloakEmissionRate = emission.rateOverTime;
                        _hasCorpseBaselineCloakRate = true;
                    }

                    emission.rateOverTime = 3f;
                    if (Application.isPlaying && !CloakWisps.isPlaying)
                    {
                        CloakWisps.Play(true);
                    }
                }
            }
            else
            {
                if (HurtboxCollider != null)
                {
                    HurtboxCollider.enabled = true;
                }

                if (Animator != null)
                {
                    if (Animator.SpriteRenderer != null)
                    {
                        Animator.SpriteRenderer.sortingOrder = 10;
                        Animator.SpriteRenderer.color = Color.white;
                        Transform visTr = Animator.SpriteRenderer.transform;
                        visTr.localPosition = _hasCorpseBaselineVisualLocalPos
                            ? _corpseBaselineVisualLocalPos
                            : new Vector3(0f, defaultVisualOffsetY, 0f);
                        visTr.localRotation = Quaternion.identity;
                    }

                    if (Animator.Animator != null && Animator.Animator.isActiveAndEnabled)
                    {
                        Animator.Animator.speed = 1f;
                    }
                }

                if (BossRimLight != null)
                {
                    if (_hasCorpseBaselineRim)
                    {
                        BossRimLight.color = _corpseBaselineRimColor;
                        BossRimLight.pointLightOuterRadius = _corpseBaselineRimOuterRadius;
                        _hasCorpseBaselineRim = false;
                    }

                    if (!IsBossVisualHidden)
                    {
                        BossRimLight.intensity = _baseBossRimIntensity;
                    }
                }

                if (CloakWisps != null && _hasCorpseBaselineCloakRate)
                {
                    var emission = CloakWisps.emission;
                    emission.rateOverTime = _corpseBaselineCloakEmissionRate;
                    _hasCorpseBaselineCloakRate = false;
                }
            }
        }

        public void PrewarmPools()
        {
            if (_poolsPrewarmed)
            {
                return;
            }

            _poolsPrewarmed = true;
            Transform root = EnsurePoolRoot();

            if (ChainPrefab != null)
            {
                while (_chainPool.Count < 4)
                {
                    DeathChainEntity chain = CreatePooledChainInstance(root);
                    chain.gameObject.SetActive(false);
                    _chainPool.Push(chain);
                }
            }

            if (HomingSoulPrefab != null)
            {
                while (_homingSoulPool.Count < 5)
                {
                    HomingSoulProjectile proj = CreatePooledHomingSoulInstance(root);
                    proj.gameObject.SetActive(false);
                    _homingSoulPool.Push(proj);
                }
            }

            if (SicklePrefab != null)
            {
                while (_sicklePool.Count < 4)
                {
                    DeathSickleEntity sickle = CreatePooledSickleInstance(root);
                    sickle.gameObject.SetActive(false);
                    _sicklePool.Push(sickle);
                }
            }

            if (SoulOrbPrefab != null)
            {
                while (_soulOrbPool.Count < 6)
                {
                    SoulOrbEntity orb = CreatePooledSoulOrbInstance(root, _soulOrbPool.Count);
                    orb.PrepareForPoolReturn();
                    _soulOrbPool.Push(orb);
                }
            }
        }

        public void DestroyPools()
        {
            _poolsPrewarmed = false;
            ClearPoolStack(_chainPool);
            ClearPoolStack(_homingSoulPool);
            ClearPoolStack(_sicklePool);
            ClearPoolStack(_soulOrbPool);
            _ownedSoulOrbs.Clear();

            if (_poolRoot != null)
            {
                DestroySafe(_poolRoot.gameObject);
                _poolRoot = null;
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
            RegisterActiveScythe(scythe.gameObject, scythe);
            return scythe;
        }

        public DeathChainEntity SpawnChain(
            Vector2 originPos,
            Transform target,
            float grabRadius,
            Action<DeathChainEntity, Vector2> onTargetGrabbed,
            Vector2 targetOffset = default,
            VfxDefinition grabVfx = null,
            AudioClip grabSfx = null,
            bool playLoopSfx = true,
            AudioClip loopSfx = null)
        {
            DeathChainEntity chain = PopFromPool(_chainPool);
            if (chain == null)
            {
                chain = CreatePooledChainInstance(EnsurePoolRoot());
            }

            chain.transform.SetPositionAndRotation(new Vector3(originPos.x, originPos.y, 0f), Quaternion.identity);
            chain.AutoTickInUnityLifecycle = Controller.AutoStepInUnityLifecycle;
            chain.PlayLoopSfx = playLoopSfx;
            chain.Initialize(
                originPos,
                target,
                grabRadius,
                onTargetGrabbed,
                targetOffset,
                Vfx,
                grabVfx,
                grabSfx,
                loopSfx);
            RegisterChainEntity(chain);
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
            VfxDefinition hitVfx = null,
            Action<Health, DamageInfo> onHitTarget = null)
        {
            HomingSoulProjectile projectile = PopFromPool(_homingSoulPool);
            if (projectile == null)
            {
                projectile = CreatePooledHomingSoulInstance(EnsurePoolRoot());
            }

            projectile.transform.SetPositionAndRotation(new Vector3(originPos.x, originPos.y, 0f), Quaternion.identity);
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
                hitVfx,
                playSfx: clip => PlaySfx(clip),
                onHitTarget: onHitTarget);
            RegisterHomingSoulEntity(projectile);
            return projectile;
        }

        public DeathSickleEntity SpawnSickle(Vector2 spawnPos, Action<Health, DamageInfo> onHitTarget = null)
        {
            DeathSickleEntity sickle = PopFromPool(_sicklePool);
            if (sickle == null)
            {
                sickle = CreatePooledSickleInstance(EnsurePoolRoot());
            }

            sickle.transform.SetPositionAndRotation(new Vector3(spawnPos.x, spawnPos.y, 0f), Quaternion.identity);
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
                breakVfx: Data != null ? Data.Vfx.ScytheDeleteVfx : null,
                playSfx: clip => PlaySfx(clip),
                onHitTarget: onHitTarget);
            sickle.SetArenaClamp(ArenaLeftX, ArenaRightX, FloorY + 0.5f, CeilingY - 0.5f);
            RegisterSickleEntity(sickle);
            return sickle;
        }

        public ISoulOrbVisual SpawnSoulOrb(int slotIndex, Vector2 spawnPos)
        {
            SoulOrbEntity orb = PopFromPool(_soulOrbPool);
            if (orb == null)
            {
                orb = CreatePooledSoulOrbInstance(EnsurePoolRoot(), slotIndex);
            }

            orb.transform.SetPositionAndRotation(new Vector3(spawnPos.x, spawnPos.y, 0f), Quaternion.identity);
            orb.AutoTickInUnityLifecycle = false;
            return orb;
        }

        public void ReleaseSoulOrb(ISoulOrbVisual orb)
        {
            if (orb == null)
            {
                return;
            }

            if (orb is SoulOrbEntity soulOrb && _ownedSoulOrbs.Contains(soulOrb))
            {
                if (soulOrb != null && soulOrb.gameObject != null)
                {
                    soulOrb.PrepareForPoolReturn();
                    if (!_soulOrbPool.Contains(soulOrb))
                    {
                        _soulOrbPool.Push(soulOrb);
                    }
                }

                return;
            }

            if (orb.GameObject != null)
            {
                DestroySafe(orb.GameObject);
            }
        }

        /// <summary>
        /// Steps active sub-entities deterministically when AutoStepInUnityLifecycle is false (EditMode tests)
        /// via typed tracking lists with zero per-frame TryGetComponent calls.
        /// </summary>
        public void TickManagedSubEntities(float dt)
        {
            if (dt <= 0f)
            {
                return;
            }

            if (_activeScytheEntity != null)
            {
                if (!_activeScytheEntity.AutoTickInUnityLifecycle)
                {
                    _activeScytheEntity.Tick(dt);
                }
            }
            else if (ActiveScythe != null)
            {
                ActiveScythe = null;
            }

            for (int i = _activeChains.Count - 1; i >= 0; i--)
            {
                DeathChainEntity chain = _activeChains[i];
                if (chain == null || chain.IsDisposed || !chain.gameObject.activeSelf)
                {
                    _activeChains.RemoveAt(i);
                    if (chain != null)
                    {
                        _activeSubEntities.Remove(chain.gameObject);
                    }

                    continue;
                }

                if (!chain.AutoTickInUnityLifecycle)
                {
                    chain.Tick(dt);
                }
            }

            for (int i = _activeHomingSouls.Count - 1; i >= 0; i--)
            {
                HomingSoulProjectile homing = _activeHomingSouls[i];
                if (homing == null || homing.IsExpired || homing.HasHitTarget || !homing.gameObject.activeSelf)
                {
                    _activeHomingSouls.RemoveAt(i);
                    if (homing != null)
                    {
                        _activeSubEntities.Remove(homing.gameObject);
                    }

                    continue;
                }

                if (!homing.AutoTickInUnityLifecycle)
                {
                    homing.Tick(dt);
                }
            }

            for (int i = _activeSickleEntities.Count - 1; i >= 0; i--)
            {
                DeathSickleEntity sickle = _activeSickleEntities[i];
                if (sickle == null || sickle.IsDead || !sickle.gameObject.activeSelf)
                {
                    _activeSickleEntities.RemoveAt(i);
                    if (sickle != null)
                    {
                        _activeSickles.Remove(sickle.gameObject);
                        _activeSubEntities.Remove(sickle.gameObject);
                    }

                    continue;
                }

                if (!sickle.AutoTickInUnityLifecycle)
                {
                    sickle.Tick(dt);
                }
            }

            for (int i = _activeSubEntities.Count - 1; i >= 0; i--)
            {
                if (_activeSubEntities[i] == null)
                {
                    _activeSubEntities.RemoveAt(i);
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

            _hitDedupScratch.Clear();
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
                if (targetHealth == null || !targetHealth.IsAlive || !_hitDedupScratch.Add(targetHealth))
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

            if (!hitPlayerFromPhysics && Player != null && Player.Health != null && Player.Health.IsAlive &&
                _hitDedupScratch.Add(Player.Health))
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

            _hitDedupScratch.Clear();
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

            _hitDedupScratch.Clear();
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
                if (targetHealth == null || !targetHealth.IsAlive || !_hitDedupScratch.Add(targetHealth))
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

            // In PlayMode, Physics2D.OverlapCircle is authoritative (zero phantom +0.45f fallback outside colliders).
            // In EditMode where transforms may move without SyncTransforms, check exact collider AABB with zero inflation.
            if (!Application.isPlaying && !hitPlayerFromPhysics && Player != null && Player.Health != null &&
                Player.Health.IsAlive && _hitDedupScratch.Add(Player.Health))
            {
                if (DoesPlayerOverlapCircle(circleCenter, radius))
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

            _hitDedupScratch.Clear();
            return hitAny;
        }

        public void RegisterActiveScythe(GameObject scythe, DeathScytheEntity scytheEntity = null)
        {
            DestroyActiveScythe();
            ActiveScythe = scythe;
            _activeScytheEntity = scytheEntity != null
                ? scytheEntity
                : (scythe != null ? scythe.GetComponent<DeathScytheEntity>() : null);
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

            if (sickle.TryGetComponent(out DeathSickleEntity sickleEntity))
            {
                RegisterSickleEntity(sickleEntity);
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
            if (entity == null)
            {
                return;
            }

            if (!_activeSubEntities.Contains(entity))
            {
                _activeSubEntities.Add(entity);
            }

            if (entity.TryGetComponent(out DeathChainEntity chain) && !_activeChains.Contains(chain))
            {
                _activeChains.Add(chain);
            }
            else if (entity.TryGetComponent(out HomingSoulProjectile homing) && !_activeHomingSouls.Contains(homing))
            {
                _activeHomingSouls.Add(homing);
            }
            else if (entity.TryGetComponent(out DeathSickleEntity sickle))
            {
                if (!_activeSickleEntities.Contains(sickle))
                {
                    _activeSickleEntities.Add(sickle);
                }
            }
            else if (entity.TryGetComponent(out DeathScytheEntity scythe) && _activeScytheEntity == null)
            {
                _activeScytheEntity = scythe;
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

            _activeScytheEntity = null;
        }

        public void DestroyActiveSickles()
        {
            for (int i = _activeSickleEntities.Count - 1; i >= 0; i--)
            {
                DeathSickleEntity sickle = _activeSickleEntities[i];
                if (sickle != null)
                {
                    _activeSickles.Remove(sickle.gameObject);
                    _activeSubEntities.Remove(sickle.gameObject);
                    if (sickle.IsPooled)
                    {
                        sickle.ReturnToPool();
                    }
                    else
                    {
                        DestroySafe(sickle.gameObject);
                    }
                }
            }

            _activeSickleEntities.Clear();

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

            for (int i = _activeChains.Count - 1; i >= 0; i--)
            {
                DeathChainEntity chain = _activeChains[i];
                if (chain != null)
                {
                    _activeSubEntities.Remove(chain.gameObject);
                    chain.DisposeChain();
                }
            }

            _activeChains.Clear();

            for (int i = _activeHomingSouls.Count - 1; i >= 0; i--)
            {
                HomingSoulProjectile homing = _activeHomingSouls[i];
                if (homing != null)
                {
                    _activeSubEntities.Remove(homing.gameObject);
                    if (homing.IsPooled)
                    {
                        homing.ReturnToPool();
                    }
                    else
                    {
                        DestroySafe(homing.gameObject);
                    }
                }
            }

            _activeHomingSouls.Clear();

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

        private bool DoesPlayerOverlapCircle(Vector2 circleCenter, float radius)
        {
            float rSq = radius * radius;
            if (Player.TryGetComponent(out BoxCollider2D box))
            {
                Vector2 pCenter = (Vector2)Player.transform.position + box.offset;
                Vector2 pHalf = box.size * 0.5f;
                float clampedX = Mathf.Clamp(circleCenter.x, pCenter.x - pHalf.x, pCenter.x + pHalf.x);
                float clampedY = Mathf.Clamp(circleCenter.y, pCenter.y - pHalf.y, pCenter.y + pHalf.y);
                float dx = circleCenter.x - clampedX;
                float dy = circleCenter.y - clampedY;
                return (dx * dx + dy * dy) <= rSq;
            }

            return (HeroCenterPosition - circleCenter).sqrMagnitude <= rSq;
        }

        private Transform EnsurePoolRoot()
        {
            if (_poolRoot == null && Controller != null)
            {
                var poolGo = new GameObject("BossSubEntityPools");
                poolGo.transform.SetParent(null, false);
                Scene controllerScene = Controller.gameObject.scene;
                if (controllerScene.IsValid() && poolGo.scene != controllerScene)
                {
                    SceneManager.MoveGameObjectToScene(poolGo, controllerScene);
                }

                _poolRoot = poolGo.transform;
            }

            return _poolRoot;
        }

        private DeathChainEntity CreatePooledChainInstance(Transform parent)
        {
            DeathChainEntity chain = ChainPrefab != null
                ? UnityEngine.Object.Instantiate(ChainPrefab, parent)
                : CreateRuntimeComponent<DeathChainEntity>("DeathChain", parent);
            chain.SetPoolRelease(ReleaseChain);
            return chain;
        }

        private HomingSoulProjectile CreatePooledHomingSoulInstance(Transform parent)
        {
            HomingSoulProjectile proj = HomingSoulPrefab != null
                ? UnityEngine.Object.Instantiate(HomingSoulPrefab, parent)
                : CreateRuntimeComponent<HomingSoulProjectile>("HomingSoulProjectile", parent);
            proj.SetPoolRelease(ReleaseHomingSoul);
            return proj;
        }

        private DeathSickleEntity CreatePooledSickleInstance(Transform parent)
        {
            DeathSickleEntity sickle = SicklePrefab != null
                ? UnityEngine.Object.Instantiate(SicklePrefab, parent)
                : CreateRuntimeSickle(Vector2.zero, parent);
            sickle.SetPoolRelease(ReleaseSickle);
            return sickle;
        }

        private SoulOrbEntity CreatePooledSoulOrbInstance(Transform parent, int slotIndex)
        {
            SoulOrbEntity orb = SoulOrbPrefab != null
                ? UnityEngine.Object.Instantiate(SoulOrbPrefab, parent)
                : CreateRuntimeComponent<SoulOrbEntity>($"SoulOrb_{slotIndex}", parent);
            _ownedSoulOrbs.Add(orb);
            return orb;
        }

        private void RegisterChainEntity(DeathChainEntity chain)
        {
            if (chain == null)
            {
                return;
            }

            if (!_activeChains.Contains(chain))
            {
                _activeChains.Add(chain);
            }

            if (!_activeSubEntities.Contains(chain.gameObject))
            {
                _activeSubEntities.Add(chain.gameObject);
            }
        }

        private void RegisterHomingSoulEntity(HomingSoulProjectile projectile)
        {
            if (projectile == null)
            {
                return;
            }

            if (!_activeHomingSouls.Contains(projectile))
            {
                _activeHomingSouls.Add(projectile);
            }

            if (!_activeSubEntities.Contains(projectile.gameObject))
            {
                _activeSubEntities.Add(projectile.gameObject);
            }
        }

        private void RegisterSickleEntity(DeathSickleEntity sickle)
        {
            if (sickle == null)
            {
                return;
            }

            CompactActiveSickles();
            if (!_activeSickleEntities.Contains(sickle))
            {
                _activeSickleEntities.Add(sickle);
            }

            if (!_activeSickles.Contains(sickle.gameObject))
            {
                _activeSickles.Add(sickle.gameObject);
            }

            if (!_activeSubEntities.Contains(sickle.gameObject))
            {
                _activeSubEntities.Add(sickle.gameObject);
            }
        }

        private void ReleaseChain(DeathChainEntity chain)
        {
            if (chain == null)
            {
                return;
            }

            _activeChains.Remove(chain);
            if (chain.gameObject != null)
            {
                _activeSubEntities.Remove(chain.gameObject);
            }

            if (!_chainPool.Contains(chain))
            {
                _chainPool.Push(chain);
            }
        }

        private void ReleaseHomingSoul(HomingSoulProjectile projectile)
        {
            if (projectile == null)
            {
                return;
            }

            _activeHomingSouls.Remove(projectile);
            if (projectile.gameObject != null)
            {
                _activeSubEntities.Remove(projectile.gameObject);
            }

            if (!_homingSoulPool.Contains(projectile))
            {
                _homingSoulPool.Push(projectile);
            }
        }

        private void ReleaseSickle(DeathSickleEntity sickle)
        {
            if (sickle == null)
            {
                return;
            }

            _activeSickleEntities.Remove(sickle);
            if (sickle.gameObject != null)
            {
                _activeSickles.Remove(sickle.gameObject);
                _activeSubEntities.Remove(sickle.gameObject);
            }

            if (!_sicklePool.Contains(sickle))
            {
                _sicklePool.Push(sickle);
            }
        }

        private static T PopFromPool<T>(Stack<T> pool) where T : Component
        {
            while (pool.Count > 0)
            {
                T candidate = pool.Pop();
                if (candidate != null && candidate.gameObject != null)
                {
                    return candidate;
                }
            }

            return null;
        }

        private static void ClearPoolStack<T>(Stack<T> pool) where T : Component
        {
            while (pool.Count > 0)
            {
                T item = pool.Pop();
                if (item != null && item.gameObject != null)
                {
                    DestroySafe(item.gameObject);
                }
            }
        }

        private static T CreateRuntimeComponent<T>(string name, Transform parent) where T : Component
        {
            var go = new GameObject(name);
            if (parent != null)
            {
                go.transform.SetParent(parent, false);
            }

            return go.AddComponent<T>();
        }

        private static Health ResolveHealth(Collider2D col)
        {
            if (col.TryGetComponent(out Hurtbox hurtbox) && hurtbox.Target is Health hurtHealth)
            {
                return hurtHealth;
            }

            return col.GetComponentInParent<Health>();
        }

        private static DeathSickleEntity CreateRuntimeSickle(Vector2 spawnPos, Transform parent = null)
        {
            var go = new GameObject("DeathSickle");
            if (parent != null)
            {
                go.transform.SetParent(parent, false);
            }

            go.transform.position = spawnPos;
            go.AddComponent<Health>();
            return go.AddComponent<DeathSickleEntity>();
        }

        private void CompactActiveSickles()
        {
            for (int i = _activeSickles.Count - 1; i >= 0; i--)
            {
                GameObject sickleGo = _activeSickles[i];
                if (sickleGo == null || !sickleGo.activeSelf)
                {
                    _activeSickles.RemoveAt(i);
                }
            }

            for (int i = _activeSickleEntities.Count - 1; i >= 0; i--)
            {
                DeathSickleEntity sickle = _activeSickleEntities[i];
                if (sickle == null || sickle.IsDead || !sickle.gameObject.activeSelf)
                {
                    _activeSickleEntities.RemoveAt(i);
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
