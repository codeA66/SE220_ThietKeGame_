using System;
using System.Collections.Generic;
using DeadCells.Combat;
using DeadCells.VFX;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Data-driven configuration for Boss Death (Adele) Encounter Phase 1 (0BC profile).
    /// Gameplay distances use Dead Cells cells converted via WeaponData.CellSize (0.75 u/cell),
    /// pixel dimensions convert at 32 PPU, and 30 Hz velocities convert at 22.5 u/s per cell/tick.
    /// </summary>
    [CreateAssetMenu(fileName = "BossDeathData", menuName = "DeadCells/BossDeath/Boss Death Data")]
    public sealed class BossDeathData : ScriptableObject
    {
        public const float PixelsPerUnit = 32f;
        public const float DeadCellsFixedTickHz = 30f;
        public const float SoulOrbTickHz = 60f;
        public const float DefaultMvFlyArrivalRadiusUnits = 8f / PixelsPerUnit;

        [Serializable]
        public sealed class EscalationStageConfig
        {
            [SerializeField] private int _stageIndex;
            [SerializeField, Range(0f, 1f)] private float _hpThresholdRatio = 1f;
            [SerializeField] private bool _sicklesEnabled;
            [SerializeField] private DeathAction _forcedAction = DeathAction.None;
            [SerializeField] private DeathSkillId[] _unlockedSkills = Array.Empty<DeathSkillId>();
            [SerializeField, Min(0.1f)] private float _speedMultiplier = 1f;
            [SerializeField, Min(0f)] private float _screamLockSeconds = 1.1f;

            public EscalationStageConfig() { }

            public EscalationStageConfig(
                int stageIndex,
                float hpThresholdRatio,
                bool sicklesEnabled,
                DeathAction forcedAction,
                DeathSkillId[] unlockedSkills,
                float speedMultiplier = 1f,
                float screamLockSeconds = 1.1f)
            {
                _stageIndex = stageIndex;
                _hpThresholdRatio = Mathf.Clamp01(hpThresholdRatio);
                _sicklesEnabled = sicklesEnabled;
                _forcedAction = forcedAction;
                _unlockedSkills = unlockedSkills ?? Array.Empty<DeathSkillId>();
                _speedMultiplier = Mathf.Max(0.1f, speedMultiplier);
                _screamLockSeconds = Mathf.Max(0f, screamLockSeconds);
            }

            public int StageIndex => _stageIndex;
            public float HpThresholdRatio => _hpThresholdRatio;
            public bool SicklesEnabled => _sicklesEnabled;
            public DeathAction ForcedAction => _forcedAction;
            public IReadOnlyList<DeathSkillId> UnlockedSkills => _unlockedSkills ?? Array.Empty<DeathSkillId>();
            public float SpeedMultiplier => _speedMultiplier;
            public float ScreamLockSeconds => _screamLockSeconds;

            public bool IsSkillUnlocked(DeathSkillId skillId)
            {
                if (_unlockedSkills == null)
                {
                    return false;
                }

                for (int i = 0; i < _unlockedSkills.Length; i++)
                {
                    if (_unlockedSkills[i] == skillId)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        [Serializable]
        public sealed class BossSkillConfig
        {
            [SerializeField] private string _dcId;
            [SerializeField] private DeathSkillId _skillId;
            [SerializeField, Min(0)] private int _damage;
            [SerializeField, Min(0f)] private float _chargeSeconds;
            [SerializeField, Min(0f)] private float _cooldownSeconds;
            [SerializeField, Min(0)] private int _hitFrame;
            [SerializeField, Min(0f)] private float _radiusCells;
            [SerializeField, Min(0f)] private float _hitboxWidthCells;
            [SerializeField, Min(0f)] private float _hitboxHeightCells;
            [SerializeField, Min(0f)] private float _speed;
            [SerializeField, Min(0f)] private float _moveSpeed;
            [SerializeField, Min(0f)] private float _tickIntervalSeconds;
            [SerializeField, Min(0f)] private float _durationSeconds;
            [SerializeField, Min(0.01f)] private float _chargeAnimSpeed = 1f;
            [SerializeField, Min(0.01f)] private float _execAnimSpeed = 1f;
            [SerializeField, Min(0)] private int _selectionWeight;
            [SerializeField, Min(0f)] private float _minRangeCells;
            [SerializeField] private Vector2 _aiLockAfterRange = new Vector2(0.8f, 1.5f);
            [SerializeField, Min(0f)] private float _interruptAiLockSeconds = 0.4f;
            [SerializeField] private AudioClip _sfxCharge = null;
            [SerializeField] private AudioClip _sfxRelease = null;
            [SerializeField] private AudioClip _sfxHit = null;
            [SerializeField] private VfxDefinition _chargeVfx = null;
            [SerializeField] private VfxDefinition _executeVfx = null;

            public BossSkillConfig() { }

            public BossSkillConfig(
                string dcId,
                DeathSkillId skillId,
                int damage,
                float chargeSeconds,
                float cooldownSeconds,
                int hitFrame = 0,
                float radiusCells = 0f,
                float hitboxWidthCells = 0f,
                float hitboxHeightCells = 0f,
                float speed = 0f,
                float moveSpeed = 0f,
                float tickIntervalSeconds = 0f,
                float durationSeconds = 0f,
                float chargeAnimSpeed = 1f,
                float execAnimSpeed = 1f,
                int selectionWeight = 0,
                float minRangeCells = 0f,
                Vector2 aiLockAfterRange = default,
                float interruptAiLockSeconds = 0.4f)
            {
                _dcId = dcId;
                _skillId = skillId;
                _damage = Mathf.Max(0, damage);
                _chargeSeconds = Mathf.Max(0f, chargeSeconds);
                _cooldownSeconds = Mathf.Max(0f, cooldownSeconds);
                _hitFrame = Mathf.Max(0, hitFrame);
                _radiusCells = Mathf.Max(0f, radiusCells);
                _hitboxWidthCells = Mathf.Max(0f, hitboxWidthCells);
                _hitboxHeightCells = Mathf.Max(0f, hitboxHeightCells);
                _speed = Mathf.Max(0f, speed);
                _moveSpeed = Mathf.Max(0f, moveSpeed);
                _tickIntervalSeconds = Mathf.Max(0f, tickIntervalSeconds);
                _durationSeconds = Mathf.Max(0f, durationSeconds);
                _chargeAnimSpeed = Mathf.Max(0.01f, chargeAnimSpeed);
                _execAnimSpeed = Mathf.Max(0.01f, execAnimSpeed);
                _selectionWeight = Mathf.Max(0, selectionWeight);
                _minRangeCells = Mathf.Max(0f, minRangeCells);
                _aiLockAfterRange = aiLockAfterRange;
                _interruptAiLockSeconds = Mathf.Max(0f, interruptAiLockSeconds);
            }

            public string DcId => _dcId;
            public DeathSkillId SkillId => _skillId;
            public int Damage => _damage;
            public float ChargeSeconds => _chargeSeconds;
            public float CooldownSeconds => _cooldownSeconds;
            public int HitFrame => _hitFrame;
            public float RadiusCells => _radiusCells;
            public float RadiusUnits => CellsToUnits(_radiusCells);
            public float HitboxWidthCells => _hitboxWidthCells;
            public float HitboxWidthUnits => CellsToUnits(_hitboxWidthCells);
            public float HitboxHeightCells => _hitboxHeightCells;
            public float HitboxHeightUnits => CellsToUnits(_hitboxHeightCells);
            public float Speed => _speed;
            public float LinearProjectileSpeedUnitsPerSec => CellsPer30HzToUnitsPerSec(_speed);
            public float MoveSpeed => _moveSpeed;
            public float TickIntervalSeconds => _tickIntervalSeconds;
            public float DurationSeconds => _durationSeconds;
            public float ChargeAnimSpeed => _chargeAnimSpeed;
            public float ExecAnimSpeed => _execAnimSpeed;
            public int SelectionWeight => _selectionWeight;
            public float MinRangeCells => _minRangeCells;
            public float MinRangeUnits => CellsToUnits(_minRangeCells);
            public Vector2 AiLockAfterRange => _aiLockAfterRange;
            public float InterruptAiLockSeconds => _interruptAiLockSeconds;
            public AudioClip SfxCharge => _sfxCharge;
            public AudioClip SfxRelease => _sfxRelease;
            public AudioClip SfxHit => _sfxHit;
            public VfxDefinition ChargeVfx => _chargeVfx;
            public VfxDefinition ExecuteVfx => _executeVfx;

#if UNITY_EDITOR
            public void SetEditorCdbTimingAndPower(
                int damage,
                float chargeSeconds,
                float cooldownSeconds,
                int hitFrame,
                float radiusCells,
                float hitboxWidthCells,
                float hitboxHeightCells,
                float speed,
                float moveSpeed,
                float tickIntervalSeconds,
                float durationSeconds,
                float chargeAnimSpeed,
                float execAnimSpeed)
            {
                _damage = Mathf.Max(0, damage);
                _chargeSeconds = Mathf.Max(0f, chargeSeconds);
                _cooldownSeconds = Mathf.Max(0f, cooldownSeconds);
                _hitFrame = Mathf.Max(0, hitFrame);
                _radiusCells = Mathf.Max(0f, radiusCells);
                _hitboxWidthCells = Mathf.Max(0f, hitboxWidthCells);
                _hitboxHeightCells = Mathf.Max(0f, hitboxHeightCells);
                _speed = Mathf.Max(0f, speed);
                _moveSpeed = Mathf.Max(0f, moveSpeed);
                _tickIntervalSeconds = Mathf.Max(0f, tickIntervalSeconds);
                _durationSeconds = Mathf.Max(0f, durationSeconds);
                _chargeAnimSpeed = Mathf.Max(0.01f, chargeAnimSpeed);
                _execAnimSpeed = Mathf.Max(0.01f, execAnimSpeed);
            }

            public void SetEditorAssets(
                AudioClip sfxCharge,
                AudioClip sfxRelease,
                AudioClip sfxHit,
                VfxDefinition chargeVfx,
                VfxDefinition executeVfx)
            {
                _sfxCharge = sfxCharge;
                _sfxRelease = sfxRelease;
                _sfxHit = sfxHit;
                _chargeVfx = chargeVfx;
                _executeVfx = executeVfx;
            }
#endif
        }

        [Serializable]
        public sealed class SoulUltimateConfig
        {
            [SerializeField, Min(1)] private int _soulsRequired = 6;
            [SerializeField, Min(0)] private int _soulsHarvestedOnStageEscalation = 0;
            [SerializeField, Min(0.1f)] private float _orbOrbitCells = 3f;
            [SerializeField, Min(0.1f)] private float _orbNormalAngularSpeedRadPerSec = 3.0f;
            [SerializeField, Min(0.1f)] private float _orbSpiralAngularSpeedRadPerSec = 12.0f;
            [SerializeField, Min(0.1f)] private float _orbEaseDurationSeconds = 1.5f;
            [SerializeField] private float _orbSpawnDropPx = 18f;
            [SerializeField, Min(1f)] private float _chainGrabRadiusPx = 24f;
            [SerializeField, Min(0.1f)] private float _chargeSeconds = 7.0f;
            [SerializeField, Min(0.1f)] private float _drainEndTriggerSeconds = 2.4f;
            [SerializeField, Min(0.1f)] private float _spiralDurationSeconds = 4.0f;
            [SerializeField, Min(0.1f)] private float _chainMissTimeoutSeconds = 6.0f;
            [SerializeField, Range(0.05f, 1f)] private float _nukeMaxHpRatio = 0.9f;
            [SerializeField, Min(0f)] private float _postUltimateAiLock = 2.5f;
            [SerializeField, Min(0f)] private float _bossHorizontalOffsetCells = 4.9f;
            [SerializeField, Min(0f)] private float _bossVerticalOffsetPx = 139.2f;
            [SerializeField, Min(1f)] private float _cameraZoomDivisor = 1.2f;

            public int SoulsRequired => _soulsRequired;
            public int SoulsHarvestedOnStageEscalation => _soulsHarvestedOnStageEscalation;
            public float OrbOrbitCells => _orbOrbitCells;
            public float OrbOrbitUnits => CellsToUnits(_orbOrbitCells);
            public float OrbNormalAngularSpeedRadPerSec => _orbNormalAngularSpeedRadPerSec;
            public float OrbSpiralAngularSpeedRadPerSec => _orbSpiralAngularSpeedRadPerSec;
            public float OrbEaseDurationSeconds => _orbEaseDurationSeconds;
            public float OrbSpawnDropPx => _orbSpawnDropPx;
            public float OrbSpawnDropUnits => PixelsToUnits(_orbSpawnDropPx);
            public float ChainGrabRadiusPx => _chainGrabRadiusPx;
            public float ChainGrabRadiusUnits => PixelsToUnits(_chainGrabRadiusPx);
            public float ChargeSeconds => _chargeSeconds;
            public float DrainEndTriggerSeconds => _drainEndTriggerSeconds;
            public float SpiralDurationSeconds => _spiralDurationSeconds;
            public float ChainMissTimeoutSeconds => _chainMissTimeoutSeconds;
            public float NukeMaxHpRatio => _nukeMaxHpRatio;
            public float PostUltimateAiLock => _postUltimateAiLock;
            public float BossHorizontalOffsetCells => _bossHorizontalOffsetCells;
            public float BossHorizontalOffsetUnits => CellsToUnits(_bossHorizontalOffsetCells);
            public float BossVerticalOffsetPx => _bossVerticalOffsetPx;
            public float BossVerticalOffsetUnits => PixelsToUnits(_bossVerticalOffsetPx);
            public float CameraZoomDivisor => _cameraZoomDivisor;
        }

        [Serializable]
        public sealed class ChestTrackClip
        {
            [SerializeField] private string _clipName;
            [SerializeField] private Vector2[] _offsetsFromCenter = Array.Empty<Vector2>();

            public ChestTrackClip() { }

            public ChestTrackClip(string clipName, Vector2[] offsetsFromCenter)
            {
                _clipName = clipName;
                _offsetsFromCenter = offsetsFromCenter ?? Array.Empty<Vector2>();
            }

            public string ClipName => _clipName;
            public IReadOnlyList<Vector2> OffsetsFromCenter => _offsetsFromCenter ?? Array.Empty<Vector2>();

            public Vector2 GetOffset(int frameIndex, int facing)
            {
                if (_offsetsFromCenter == null || _offsetsFromCenter.Length == 0)
                {
                    return Vector2.zero;
                }

                int wrapped = frameIndex <= 0 ? 0 : frameIndex % _offsetsFromCenter.Length;
                Vector2 raw = _offsetsFromCenter[wrapped];
                int dir = facing < 0 ? -1 : 1;
                return new Vector2(raw.x * dir, raw.y);
            }
        }

        [Serializable]
        public sealed class BossAudioConfig
        {
            [SerializeField] private AudioClip _interphaseScreamSfx = null;
            [SerializeField] private AudioClip _sickleSpawnSfx = null;
            [SerializeField] private AudioClip _sickleBreakSfx = null;
            [SerializeField] private AudioClip _bossDieSfx = null;
            [SerializeField] private AudioClip _arenaWallCloseSfx = null;
            [SerializeField] private AudioClip _chainLoopSfx = null;
            [SerializeField] private AudioClip _chainGrabSfx = null;
            [SerializeField] private AudioClip _dieIntroSfx = null;
            [SerializeField] private AudioClip _dieLoopSfx = null;
            [SerializeField] private AudioClip _bossIntroSfx = null;
            [SerializeField] private AudioClip _chainHookSfx = null;
            [SerializeField] private AudioClip _bossWinJingleSfx = null;
            [SerializeField] private AudioClip _arenaIntroMusic = null;
            [SerializeField] private AudioClip _arenaLoopMusic = null;
            [SerializeField] private AudioClip _arenaAmbienceMusic = null;

            public AudioClip InterphaseScreamSfx => _interphaseScreamSfx;
            public AudioClip SickleSpawnSfx => _sickleSpawnSfx;
            public AudioClip SickleBreakSfx => _sickleBreakSfx;
            public AudioClip BossDieSfx => _bossDieSfx;
            public AudioClip ArenaWallCloseSfx => _arenaWallCloseSfx;
            public AudioClip ChainLoopSfx => _chainLoopSfx;
            public AudioClip ChainGrabSfx => _chainGrabSfx;
            public AudioClip DieIntroSfx => _dieIntroSfx;
            public AudioClip DieLoopSfx => _dieLoopSfx;
            public AudioClip BossIntroSfx => _bossIntroSfx;
            public AudioClip ChainHookSfx => _chainHookSfx;
            public AudioClip BossWinJingleSfx => _bossWinJingleSfx;
            public AudioClip ArenaIntroMusic => _arenaIntroMusic;
            public AudioClip ArenaLoopMusic => _arenaLoopMusic;
            public AudioClip ArenaAmbienceMusic => _arenaAmbienceMusic;

#if UNITY_EDITOR
            public void SetEditorClips(
                AudioClip interphaseScreamSfx,
                AudioClip sickleSpawnSfx,
                AudioClip sickleBreakSfx,
                AudioClip bossDieSfx,
                AudioClip arenaWallCloseSfx,
                AudioClip chainLoopSfx,
                AudioClip chainGrabSfx,
                AudioClip dieIntroSfx,
                AudioClip dieLoopSfx,
                AudioClip bossIntroSfx,
                AudioClip chainHookSfx,
                AudioClip bossWinJingleSfx,
                AudioClip arenaIntroMusic,
                AudioClip arenaLoopMusic,
                AudioClip arenaAmbienceMusic)
            {
                _interphaseScreamSfx = interphaseScreamSfx;
                _sickleSpawnSfx = sickleSpawnSfx;
                _sickleBreakSfx = sickleBreakSfx;
                _bossDieSfx = bossDieSfx;
                _arenaWallCloseSfx = arenaWallCloseSfx;
                _chainLoopSfx = chainLoopSfx;
                _chainGrabSfx = chainGrabSfx;
                _dieIntroSfx = dieIntroSfx;
                _dieLoopSfx = dieLoopSfx;
                _bossIntroSfx = bossIntroSfx;
                _chainHookSfx = chainHookSfx;
                _bossWinJingleSfx = bossWinJingleSfx;
                _arenaIntroMusic = arenaIntroMusic;
                _arenaLoopMusic = arenaLoopMusic;
                _arenaAmbienceMusic = arenaAmbienceMusic;
            }
#endif
        }

        [Serializable]
        public sealed class BossVfxConfig
        {
            [SerializeField] private VfxDefinition _scytheSummoningVfx = null;
            [SerializeField] private VfxDefinition _scytheComboSwingVfx = null;
            [SerializeField] private VfxDefinition _bigScytheDownVfx = null;
            [SerializeField] private VfxDefinition _bigScytheUpVfx = null;
            [SerializeField] private VfxDefinition _bigScythePreshotLoopVfx = null;
            [SerializeField] private VfxDefinition _bigScythePreshotStrikeVfx = null;
            [SerializeField] private VfxDefinition _soulBlastExplosionVfx = null;
            [SerializeField] private VfxDefinition _soulDrainVfx = null;
            [SerializeField] private VfxDefinition _soulShardVfx = null;
            [SerializeField] private VfxDefinition _chainGrabVfx = null;
            [SerializeField] private VfxDefinition _deathDefeatVfx = null;
            [SerializeField] private VfxDefinition _scytheDeleteVfx = null;
            [SerializeField] private VfxDefinition _interphaseScreamVfx = null;
            [SerializeField] private VfxDefinition _soulScatterVfx = null;
            [SerializeField] private VfxDefinition _homingSoulVfx = null;
            [SerializeField] private VfxDefinition _bigScythePreshotBeamVfx = null;
            [SerializeField] private VfxDefinition _soulDrainEndVfx = null;
            [SerializeField] private VfxDefinition _soulBlastChargeVfx = null;
            [SerializeField] private VfxDefinition _bigScytheDeleteDownVfx = null;
            [SerializeField] private VfxDefinition _bigScytheDeleteUpVfx = null;
            [SerializeField] private VfxDefinition _bigScythePreshotGradientVfx = null;
            [SerializeField] private VfxDefinition _soulDrainLoopVfx = null;
            [SerializeField] private VfxDefinition _scytheBackingAuraVfx = null;
            [SerializeField] private VfxDefinition _corpseImpactDustVfx = null;

            public VfxDefinition ScytheSummoningVfx => _scytheSummoningVfx;
            public VfxDefinition ScytheComboSwingVfx => _scytheComboSwingVfx;
            public VfxDefinition BigScytheDownVfx => _bigScytheDownVfx;
            public VfxDefinition BigScytheUpVfx => _bigScytheUpVfx;
            public VfxDefinition BigScythePreshotLoopVfx => _bigScythePreshotLoopVfx;
            public VfxDefinition BigScythePreshotStrikeVfx => _bigScythePreshotStrikeVfx;
            public VfxDefinition SoulBlastExplosionVfx => _soulBlastExplosionVfx;
            public VfxDefinition SoulDrainVfx => _soulDrainVfx;
            public VfxDefinition SoulShardVfx => _soulShardVfx;
            public VfxDefinition ChainGrabVfx => _chainGrabVfx;
            public VfxDefinition DeathDefeatVfx => _deathDefeatVfx;
            public VfxDefinition ScytheDeleteVfx => _scytheDeleteVfx;
            public VfxDefinition InterphaseScreamVfx => _interphaseScreamVfx;
            public VfxDefinition SoulScatterVfx => _soulScatterVfx;
            public VfxDefinition HomingSoulVfx => _homingSoulVfx;
            public VfxDefinition BigScythePreshotBeamVfx => _bigScythePreshotBeamVfx;
            public VfxDefinition SoulDrainEndVfx => _soulDrainEndVfx;
            public VfxDefinition SoulBlastChargeVfx => _soulBlastChargeVfx != null ? _soulBlastChargeVfx : _soulBlastExplosionVfx;
            public VfxDefinition BigScytheDeleteDownVfx => _bigScytheDeleteDownVfx != null ? _bigScytheDeleteDownVfx : _scytheDeleteVfx;
            public VfxDefinition BigScytheDeleteUpVfx => _bigScytheDeleteUpVfx != null ? _bigScytheDeleteUpVfx : _scytheDeleteVfx;
            public VfxDefinition BigScythePreshotGradientVfx => _bigScythePreshotGradientVfx != null ? _bigScythePreshotGradientVfx : _bigScythePreshotBeamVfx;
            public VfxDefinition SoulDrainLoopVfx => _soulDrainLoopVfx != null ? _soulDrainLoopVfx : _soulDrainVfx;
            public VfxDefinition ScytheBackingAuraVfx => _scytheBackingAuraVfx != null ? _scytheBackingAuraVfx : _interphaseScreamVfx;
            public VfxDefinition CorpseImpactDustVfx => _corpseImpactDustVfx;

#if UNITY_EDITOR
            public void SetEditorDefinitions(
                VfxDefinition scytheSummoningVfx,
                VfxDefinition scytheComboSwingVfx,
                VfxDefinition bigScytheDownVfx,
                VfxDefinition bigScytheUpVfx,
                VfxDefinition bigScythePreshotLoopVfx,
                VfxDefinition bigScythePreshotStrikeVfx,
                VfxDefinition soulBlastExplosionVfx,
                VfxDefinition soulDrainVfx,
                VfxDefinition soulShardVfx,
                VfxDefinition chainGrabVfx,
                VfxDefinition deathDefeatVfx,
                VfxDefinition scytheDeleteVfx,
                VfxDefinition interphaseScreamVfx,
                VfxDefinition soulScatterVfx,
                VfxDefinition homingSoulVfx = null,
                VfxDefinition bigScythePreshotBeamVfx = null,
                VfxDefinition soulDrainEndVfx = null,
                VfxDefinition soulBlastChargeVfx = null,
                VfxDefinition bigScytheDeleteDownVfx = null,
                VfxDefinition bigScytheDeleteUpVfx = null,
                VfxDefinition bigScythePreshotGradientVfx = null,
                VfxDefinition soulDrainLoopVfx = null,
                VfxDefinition scytheBackingAuraVfx = null,
                VfxDefinition corpseImpactDustVfx = null)
            {
                _scytheSummoningVfx = scytheSummoningVfx;
                _scytheComboSwingVfx = scytheComboSwingVfx;
                _bigScytheDownVfx = bigScytheDownVfx;
                _bigScytheUpVfx = bigScytheUpVfx;
                _bigScythePreshotLoopVfx = bigScythePreshotLoopVfx;
                _bigScythePreshotStrikeVfx = bigScythePreshotStrikeVfx;
                _soulBlastExplosionVfx = soulBlastExplosionVfx;
                _soulDrainVfx = soulDrainVfx;
                _soulShardVfx = soulShardVfx;
                _chainGrabVfx = chainGrabVfx;
                _deathDefeatVfx = deathDefeatVfx;
                _scytheDeleteVfx = scytheDeleteVfx;
                _interphaseScreamVfx = interphaseScreamVfx;
                _soulScatterVfx = soulScatterVfx;
                if (homingSoulVfx != null) _homingSoulVfx = homingSoulVfx;
                if (bigScythePreshotBeamVfx != null) _bigScythePreshotBeamVfx = bigScythePreshotBeamVfx;
                if (soulDrainEndVfx != null) _soulDrainEndVfx = soulDrainEndVfx;
                if (soulBlastChargeVfx != null) _soulBlastChargeVfx = soulBlastChargeVfx;
                if (bigScytheDeleteDownVfx != null) _bigScytheDeleteDownVfx = bigScytheDeleteDownVfx;
                if (bigScytheDeleteUpVfx != null) _bigScytheDeleteUpVfx = bigScytheDeleteUpVfx;
                if (bigScythePreshotGradientVfx != null) _bigScythePreshotGradientVfx = bigScythePreshotGradientVfx;
                if (soulDrainLoopVfx != null) _soulDrainLoopVfx = soulDrainLoopVfx;
                if (scytheBackingAuraVfx != null) _scytheBackingAuraVfx = scytheBackingAuraVfx;
                if (corpseImpactDustVfx != null) _corpseImpactDustVfx = corpseImpactDustVfx;
            }
#endif
        }

        [Header("Identity & Core Combat")]
        [SerializeField] private string _phaseId = "death-phase-1";
        [SerializeField] private string _displayName = "Death";
        [SerializeField, Min(1)] private int _maxHealth = 1350;
        [SerializeField, Min(0.01f)] private float _damageScale = 1f;
        [SerializeField, Min(0f)] private float _invulnerabilityAfterHit = 0f;
        [SerializeField] private float _hitboxRadiusPx = 36f;
        [SerializeField] private float _hitboxHeightPx = 132f;
        [SerializeField] private Vector2 _shootOffsetFromFootPx = new Vector2(50f, 112f);

        [Header("Movement & D1 Reachability")]
        [SerializeField, Min(0.01f)] private float _mvFlyArrivalRadiusUnits = DefaultMvFlyArrivalRadiusUnits;
        [SerializeField, Range(0.1f, 1f)] private float _defaultFlyFriction = 0.7f;
        [SerializeField, Range(0.1f, 1f)] private float _hoverFriction = 0.97f;
        [SerializeField, Min(0f)] private float _hoverHorizontalAmplitudeCells = 5f;
        [SerializeField, Min(0.01f)] private float _hoverFrequency = 2f;
        [SerializeField] private float _hoverNominalHeadOffsetPx = 48f;
        [SerializeField, Min(0.1f)] private float _hoverAccelUnitsPerSecSq = 9.375f;
        [SerializeField, Min(0.1f)] private float _mvFlyAccelPerSpeed = 27.0f;
        [SerializeField] private float _hoverMinCenterYOffset = 2.5f;
        [SerializeField] private float _hoverMaxCenterYOffset = 4.8f;
        [SerializeField] private float _phase0MinCenterYOffset = 2.5f;
        [SerializeField] private float _phase0MaxCenterYOffset = 4.5f;
        [SerializeField, Min(0.1f)] private float _phase0RoamSpeed = 2.0f;
        [SerializeField, Min(0.5f)] private float _phase0MinWaypointDistanceCells = 5f;
        [SerializeField] private Vector2 _phase0PauseRange = new Vector2(1.0f, 3.0f);
        [SerializeField, Min(0.01f)] private float _defeatFlySpeedCellsPer30Hz = 0.17f;

        [Header("Stage 0 Sickles")]
        [SerializeField] private Vector2 _sickleWaveIntervalRange = new Vector2(5.0f, 8.0f);
        [SerializeField, Min(1)] private int _maxActiveSickles = 4;
        [SerializeField, Min(0f)] private float _sickleMinHorizontalDistanceFromHeroCells = 4f;
        [SerializeField, Min(0.01f)] private float _sickleSpeedCellsPer30Hz = 0.2f;
        [SerializeField, Min(1f)] private float _sickleRadiusPx = 19.2f;
        [SerializeField, Min(0f)] private float _sickleFadeInSeconds = 1.0f;
        [SerializeField, Min(1)] private int _sickleDamage = 14;

        [Header("Stun Diminishing Returns")]
        [SerializeField, Range(0f, 1f)] private float _baseStunResist = 0.9f;
        [SerializeField, Min(1)] private int _diminishingStartHit = 1;
        [SerializeField, Min(1)] private int _diminishingImmuneHit = 3;
        [SerializeField, Min(0.1f)] private float _diminishingWindowSeconds = 10f;

        [Header("Escalation Stages (0BC)")]
        [SerializeField] private EscalationStageConfig[] _escalationStages = CreateDefaultEscalationStages();

        [Header("Combat Skills (7 0BC Skills)")]
        [SerializeField] private BossSkillConfig _scytheCombo = new BossSkillConfig(
            "scytheCombo", DeathSkillId.ScytheCombo, damage: 22, chargeSeconds: 2.2f, cooldownSeconds: 10.0f,
            hitboxWidthCells: 5f, hitboxHeightCells: 10f, speed: 7.0f, moveSpeed: 2.5f, tickIntervalSeconds: 0.1f,
            selectionWeight: 3, aiLockAfterRange: new Vector2(0.8f, 1.3f));

        [SerializeField] private BossSkillConfig _bigScytheAtkDown = new BossSkillConfig(
            "bigScytheAtkDown", DeathSkillId.BigScytheAtkDown, damage: 26, chargeSeconds: 2.0f, cooldownSeconds: 6.0f,
            hitboxWidthCells: 16f, hitboxHeightCells: 50f, selectionWeight: 2,
            aiLockAfterRange: new Vector2(1.2f, 2.5f));

        [SerializeField] private BossSkillConfig _bigScytheAtkUp = new BossSkillConfig(
            "bigScytheAtkUp", DeathSkillId.BigScytheAtkUp, damage: 26, chargeSeconds: 0.8f, cooldownSeconds: 6.0f,
            hitboxWidthCells: 16f, hitboxHeightCells: 50f, selectionWeight: 0,
            aiLockAfterRange: new Vector2(1.2f, 2.5f));

        [SerializeField] private BossSkillConfig _scytheThrow = new BossSkillConfig(
            "scytheThrow", DeathSkillId.ScytheThrow, damage: 20, chargeSeconds: 2.0f, cooldownSeconds: 8.0f,
            hitboxWidthCells: 10f, hitboxHeightCells: 4f, speed: 1.2f, moveSpeed: 7.0f,
            selectionWeight: 3, aiLockAfterRange: new Vector2(1.5f, 2.5f));

        [SerializeField] private BossSkillConfig _soulShot = new BossSkillConfig(
            "soulShot", DeathSkillId.SoulShot, damage: 14, chargeSeconds: 1.2f, cooldownSeconds: 4.0f,
            radiusCells: 0.3f, speed: 0.4f, tickIntervalSeconds: 0.19f, durationSeconds: 0.8f,
            selectionWeight: 4, minRangeCells: 6.0f, aiLockAfterRange: new Vector2(0.75f, 1.5f),
            interruptAiLockSeconds: 0.6f);

        [SerializeField] private BossSkillConfig _soulBlast = new BossSkillConfig(
            "soulBlast", DeathSkillId.SoulBlast, damage: 24, chargeSeconds: 1.2f, cooldownSeconds: 5.0f,
            radiusCells: 4.5f, selectionWeight: 4, aiLockAfterRange: new Vector2(0.75f, 1.5f));

        [SerializeField] private BossSkillConfig _soulUltimate = new BossSkillConfig(
            "soulUltimate", DeathSkillId.SoulUltimate, damage: 0, chargeSeconds: 7.0f, cooldownSeconds: 10.0f,
            speed: 2.5f, selectionWeight: 0, aiLockAfterRange: new Vector2(2.5f, 2.5f));

        [Header("Soul Ultimate Parameters")]
        [SerializeField] private SoulUltimateConfig _ultimate = new SoulUltimateConfig();

        [Header("Chest Anchor Tracks (Bip001 Spine2)")]
        [SerializeField] private Vector2 _defaultChestOffsetFromCenter = new Vector2(0f, 0.75f);
        [SerializeField] private ChestTrackClip[] _chestTrackClips = Array.Empty<ChestTrackClip>();

        [Header("Audio, VFX & Presentation")]
        [SerializeField] private BossAudioConfig _audio = new BossAudioConfig();
        [SerializeField] private BossVfxConfig _vfx = new BossVfxConfig();
        [SerializeField] private Color _fleshColor = new Color32(237, 251, 255, 255);
        [SerializeField] private Color _glowInnerColor = new Color32(115, 242, 255, 255);
        [SerializeField] private Color _glowOuterColor = new Color32(88, 48, 120, 255);
        [SerializeField] private string _victoryHeading = "Tử Thần gục ngã!";
        [SerializeField] private string _victoryDescription =
            "Tử Thần đã bị đánh bại. Chọn Chơi lại để bắt đầu lượt mới.";

        public string PhaseId => _phaseId;
        public string DisplayName => _displayName;
        public int MaxHealth => _maxHealth;
        public float DamageScale => _damageScale;
        public float InvulnerabilityAfterHit => _invulnerabilityAfterHit;
        public float HitboxRadiusPx => _hitboxRadiusPx;
        public float HitboxHeightPx => _hitboxHeightPx;
        public float HitboxRadiusUnits => PixelsToUnits(_hitboxRadiusPx);
        public float HitboxWidthUnits => HitboxRadiusUnits * 2f;
        public float HitboxHeightUnits => PixelsToUnits(_hitboxHeightPx);
        public float HitboxHalfHeightUnits => HitboxHeightUnits * 0.5f;
        public Vector2 ShootOffsetFromFootPx => _shootOffsetFromFootPx;
        public Vector2 ShootOffsetFromFootUnits =>
            new Vector2(PixelsToUnits(_shootOffsetFromFootPx.x), PixelsToUnits(_shootOffsetFromFootPx.y));

        public float MvFlyArrivalRadiusUnits => _mvFlyArrivalRadiusUnits;
        public float DefaultFlyFriction => _defaultFlyFriction;
        public float HoverFriction => _hoverFriction;
        public float HoverHorizontalAmplitudeCells => _hoverHorizontalAmplitudeCells;
        public float HoverHorizontalAmplitudeUnits => CellsToUnits(_hoverHorizontalAmplitudeCells);
        public float HoverFrequency => _hoverFrequency;
        public float HoverNominalHeadOffsetPx => _hoverNominalHeadOffsetPx;
        public float HoverNominalHeadOffsetUnits => PixelsToUnits(_hoverNominalHeadOffsetPx);
        public float HoverAccelUnitsPerSecSq => _hoverAccelUnitsPerSecSq;
        public float MvFlyAccelPerSpeed => _mvFlyAccelPerSpeed;
        public float HoverMinCenterYOffset => _hoverMinCenterYOffset;
        public float HoverMaxCenterYOffset => _hoverMaxCenterYOffset;
        public float Phase0MinCenterYOffset => _phase0MinCenterYOffset;
        public float Phase0MaxCenterYOffset => _phase0MaxCenterYOffset;
        public float Phase0RoamSpeed => _phase0RoamSpeed;
        public float Phase0MinWaypointDistanceCells => _phase0MinWaypointDistanceCells;
        public float Phase0MinWaypointDistanceUnits => CellsToUnits(_phase0MinWaypointDistanceCells);
        public Vector2 Phase0PauseRange => _phase0PauseRange;
        public float DefeatFlySpeedCellsPer30Hz => _defeatFlySpeedCellsPer30Hz;
        public float DefeatFlySpeedUnitsPerSec => CellsPer30HzToUnitsPerSec(_defeatFlySpeedCellsPer30Hz);

        public Vector2 SickleWaveIntervalRange => _sickleWaveIntervalRange;
        public int MaxActiveSickles => _maxActiveSickles;
        public float SickleMinHorizontalDistanceFromHeroCells => _sickleMinHorizontalDistanceFromHeroCells;
        public float SickleMinHorizontalDistanceFromHeroUnits =>
            CellsToUnits(_sickleMinHorizontalDistanceFromHeroCells);
        public float SickleSpeedCellsPer30Hz => _sickleSpeedCellsPer30Hz;
        public float SickleSpeedUnitsPerSec => CellsPer30HzToUnitsPerSec(_sickleSpeedCellsPer30Hz);
        public float SickleRadiusPx => _sickleRadiusPx;
        public float SickleRadiusUnits => PixelsToUnits(_sickleRadiusPx);
        public float SickleFadeInSeconds => _sickleFadeInSeconds;
        public int SickleDamage => _sickleDamage;

        public float BaseStunResist => _baseStunResist;
        public int DiminishingStartHit => _diminishingStartHit;
        public int DiminishingImmuneHit => _diminishingImmuneHit;
        public float DiminishingWindowSeconds => _diminishingWindowSeconds;

        public IReadOnlyList<EscalationStageConfig> EscalationStages =>
            _escalationStages ?? Array.Empty<EscalationStageConfig>();
        public int StageCount => _escalationStages != null ? _escalationStages.Length : 0;

        public BossSkillConfig ScytheCombo => _scytheCombo;
        public BossSkillConfig BigScytheAtkDown => _bigScytheAtkDown;
        public BossSkillConfig BigScytheAtkUp => _bigScytheAtkUp;
        public BossSkillConfig ScytheThrow => _scytheThrow;
        public BossSkillConfig SoulShot => _soulShot;
        public BossSkillConfig SoulBlast => _soulBlast;
        public BossSkillConfig SoulUltimate => _soulUltimate;

        public SoulUltimateConfig Ultimate => _ultimate;
        public int SoulsRequired => _ultimate.SoulsRequired;
        public int SoulsHarvestedOnStageEscalation => _ultimate.SoulsHarvestedOnStageEscalation;
        public float OrbOrbitCells => _ultimate.OrbOrbitCells;
        public float OrbOrbitUnits => _ultimate.OrbOrbitUnits;
        public float ChainGrabRadiusPx => _ultimate.ChainGrabRadiusPx;
        public float ChainGrabRadiusUnits => _ultimate.ChainGrabRadiusUnits;
        public float UltimateChargeSeconds => _ultimate.ChargeSeconds;
        public float DrainEndTriggerSeconds => _ultimate.DrainEndTriggerSeconds;
        public float SpiralDurationSeconds => _ultimate.SpiralDurationSeconds;
        public float ChainMissTimeoutSeconds => _ultimate.ChainMissTimeoutSeconds;
        public float NukeMaxHpRatio => _ultimate.NukeMaxHpRatio;
        public float PostUltimateAiLock => _ultimate.PostUltimateAiLock;

        public Vector2 DefaultChestOffsetFromCenter => _defaultChestOffsetFromCenter;
        public IReadOnlyList<ChestTrackClip> ChestTrackClips => _chestTrackClips ?? Array.Empty<ChestTrackClip>();

        public BossAudioConfig Audio => _audio;
        public BossVfxConfig Vfx => _vfx;
        public Color FleshColor => _fleshColor;
        public Color GlowInnerColor => _glowInnerColor;
        public Color GlowOuterColor => _glowOuterColor;
        public string VictoryHeading => _victoryHeading;
        public string VictoryDescription => _victoryDescription;

        public static float CellsToUnits(float cells) => cells * WeaponData.CellSize;

        public static float PixelsToUnits(float px) => px / PixelsPerUnit;

        public static float CellsPer30HzToUnitsPerSec(float cellsPerTick) =>
            cellsPerTick * DeadCellsFixedTickHz * WeaponData.CellSize;

        public static float MvFlyTerminalUnitsPerSec(float effSpeed) => 3.0f * effSpeed;

#if UNITY_EDITOR
        public void SetEditorCombatStats(
            int maxHealth,
            float damageScale,
            Color fleshColor,
            Color glowInnerColor,
            Color glowOuterColor)
        {
            _maxHealth = Mathf.Max(1, maxHealth);
            _damageScale = Mathf.Max(0.01f, damageScale);
            _fleshColor = fleshColor;
            _glowInnerColor = glowInnerColor;
            _glowOuterColor = glowOuterColor;
        }

        public void SetEditorChestTracks(Vector2 defaultChestOffsetFromCenter, ChestTrackClip[] chestTrackClips)
        {
            _defaultChestOffsetFromCenter = defaultChestOffsetFromCenter;
            _chestTrackClips = chestTrackClips ?? Array.Empty<ChestTrackClip>();
        }
#endif

        public EscalationStageConfig GetStage(int index)
        {
            if (_escalationStages == null || _escalationStages.Length == 0)
            {
                return null;
            }

            return _escalationStages[Mathf.Clamp(index, 0, _escalationStages.Length - 1)];
        }

        public BossSkillConfig GetSkill(DeathSkillId skillId)
        {
            switch (skillId)
            {
                case DeathSkillId.ScytheCombo:
                    return _scytheCombo;
                case DeathSkillId.BigScytheAtkDown:
                    return _bigScytheAtkDown;
                case DeathSkillId.BigScytheAtkUp:
                    return _bigScytheAtkUp;
                case DeathSkillId.ScytheThrow:
                    return _scytheThrow;
                case DeathSkillId.SoulShot:
                    return _soulShot;
                case DeathSkillId.SoulBlast:
                    return _soulBlast;
                case DeathSkillId.SoulUltimate:
                    return _soulUltimate;
                default:
                    return null;
            }
        }

        public int GetScaledDamage(BossSkillConfig skill)
        {
            if (skill == null || skill.Damage <= 0)
            {
                return 0;
            }

            return Mathf.Max(1, Mathf.RoundToInt(skill.Damage * _damageScale));
        }

        public Vector2 GetChestOffsetFromCenter(string clipName, int frameIndex, int facing)
        {
            if (!string.IsNullOrEmpty(clipName) && _chestTrackClips != null)
            {
                for (int i = 0; i < _chestTrackClips.Length; i++)
                {
                    ChestTrackClip track = _chestTrackClips[i];
                    if (track != null &&
                        string.Equals(track.ClipName, clipName, StringComparison.Ordinal) &&
                        track.OffsetsFromCenter.Count > 0)
                    {
                        return track.GetOffset(frameIndex, facing);
                    }
                }
            }

            int dir = facing < 0 ? -1 : 1;
            return new Vector2(_defaultChestOffsetFromCenter.x * dir, _defaultChestOffsetFromCenter.y);
        }

        private static EscalationStageConfig[] CreateDefaultEscalationStages()
        {
            return new[]
            {
                new EscalationStageConfig(
                    stageIndex: 0,
                    hpThresholdRatio: 1.0f,
                    sicklesEnabled: true,
                    forcedAction: DeathAction.None,
                    unlockedSkills: Array.Empty<DeathSkillId>()),
                new EscalationStageConfig(
                    stageIndex: 1,
                    hpThresholdRatio: 0.8f,
                    sicklesEnabled: false,
                    forcedAction: DeathAction.ScytheThrow,
                    unlockedSkills: new[]
                    {
                        DeathSkillId.ScytheThrow,
                        DeathSkillId.SoulShot,
                        DeathSkillId.SoulBlast,
                        DeathSkillId.SoulUltimate
                    }),
                new EscalationStageConfig(
                    stageIndex: 2,
                    hpThresholdRatio: 0.6f,
                    sicklesEnabled: false,
                    forcedAction: DeathAction.BigScytheAttack,
                    unlockedSkills: new[]
                    {
                        DeathSkillId.ScytheThrow,
                        DeathSkillId.SoulShot,
                        DeathSkillId.SoulBlast,
                        DeathSkillId.SoulUltimate,
                        DeathSkillId.BigScytheAtkDown
                    }),
                new EscalationStageConfig(
                    stageIndex: 3,
                    hpThresholdRatio: 0.3f,
                    sicklesEnabled: false,
                    forcedAction: DeathAction.ScytheCombo,
                    unlockedSkills: new[]
                    {
                        DeathSkillId.ScytheThrow,
                        DeathSkillId.SoulShot,
                        DeathSkillId.SoulBlast,
                        DeathSkillId.SoulUltimate,
                        DeathSkillId.BigScytheAtkDown,
                        DeathSkillId.ScytheCombo,
                        DeathSkillId.BigScytheAtkUp
                    })
            };
        }
    }
}
