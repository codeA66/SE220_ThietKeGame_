using System;
using System.Collections.Generic;
using DeadCells.CameraSystem;
using DeadCells.Combat;
using DeadCells.Player;
using DeadCells.VFX;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Shared runtime context for Boss Death states, sub-entity tracking, skill cooldowns, and coordinate conversions.
    /// Zero per-frame allocations.
    /// </summary>
    public sealed class DeathContext
    {
        private const float DefaultHeroHeadHeightOffset = 1.60f;
        private const float DefaultHeroCenterHeightOffset = 0.80f;

        private readonly float[] _skillReadyAt;
        private readonly List<GameObject> _activeSickles = new List<GameObject>(8);
        private readonly List<GameObject> _activeSubEntities = new List<GameObject>(16);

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

        public GameObject ActiveScythe { get; private set; }
        public IReadOnlyList<GameObject> ActiveSickles => _activeSickles;
        public IReadOnlyList<GameObject> ActiveSubEntities => _activeSubEntities;

        /// <summary>Optional spawner wired by T08/T11 for Stage 0 sickle waves: (spawnPos, targetHeroPos).</summary>
        public Action<Vector2, Vector2> SickleWaveSpawner { get; set; }

        public float AiLockRemaining { get; private set; }
        public bool IsChargingSkill { get; set; }
        public bool IsCinematicActive { get; set; }
        public bool HasSuperArmor { get; set; }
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
