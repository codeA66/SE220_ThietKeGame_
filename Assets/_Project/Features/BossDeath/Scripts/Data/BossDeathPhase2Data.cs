using System;
using System.Collections.Generic;
using DeadCells.Combat;
using DeadCells.VFX;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Data-driven configuration for Boss Death Phase 2 ("DEATH, STORM-CROWNED" / "Tử Thần — Lôi Thực").
    /// Owns all Phase 2 health, escalation, stun diminishing return, Storm Shard, Rhythm Pair,
    /// Eclipse Judgement Overheat, skill, audio, and VFX knobs with zero hardcoded constants in C# FSM states.
    /// </summary>
    [CreateAssetMenu(fileName = "BossDeathPhase2Data", menuName = "DeadCells/BossDeath/Boss Death Phase 2 Data")]
    public sealed class BossDeathPhase2Data : ScriptableObject
    {
        public const float PixelsPerUnit = 32f;

        [Serializable]
        public sealed class Phase2SkillConfig
        {
            [SerializeField] private string _id;
            [SerializeField] private DeathPhase2SkillId _skillId;
            [SerializeField] private DeathPhase2Action _action;
            [SerializeField, Min(0)] private int _damage;
            [SerializeField, Min(0)] private int _secondaryDamage;
            [SerializeField, Min(0f)] private float _telegraphSeconds;
            [SerializeField, Min(0f)] private float _activeSeconds;
            [SerializeField, Min(0f)] private float _cooldownSeconds;
            [SerializeField, Min(0)] private int _selectionWeight;
            [SerializeField, Min(0f)] private float _minRangeUnits;
            [SerializeField, Min(0f)] private float _maxRangeUnits;
            [SerializeField, Min(0f)] private float _hitboxWidthUnits;
            [SerializeField, Min(0f)] private float _hitboxHeightUnits;
            [SerializeField, Min(0f)] private float _hitboxRadiusUnits;
            [SerializeField, Min(0f)] private float _speedUnitsPerSec;
            [SerializeField, Min(0f)] private float _punishLock2ASeconds;
            [SerializeField, Min(0f)] private float _punishLock2BSeconds;
            [SerializeField] private bool _grantsSuperArmorDuringActive;
            [SerializeField] private AudioClip _sfxWarn;
            [SerializeField] private AudioClip _sfxRelease;
            [SerializeField] private AudioClip _sfxHit;
            [SerializeField] private VfxDefinition _telegraphVfx;
            [SerializeField] private VfxDefinition _executeVfx;

            public Phase2SkillConfig() { }

            public Phase2SkillConfig(
                string id,
                DeathPhase2SkillId skillId,
                DeathPhase2Action action,
                int damage,
                int secondaryDamage,
                float telegraphSeconds,
                float activeSeconds,
                float cooldownSeconds,
                int selectionWeight,
                float minRangeUnits,
                float maxRangeUnits,
                float hitboxWidthUnits,
                float hitboxHeightUnits,
                float hitboxRadiusUnits,
                float speedUnitsPerSec,
                float punishLock2ASeconds,
                float punishLock2BSeconds,
                bool grantsSuperArmorDuringActive = false)
            {
                _id = id;
                _skillId = skillId;
                _action = action;
                _damage = Mathf.Max(0, damage);
                _secondaryDamage = Mathf.Max(0, secondaryDamage);
                _telegraphSeconds = Mathf.Max(0f, telegraphSeconds);
                _activeSeconds = Mathf.Max(0f, activeSeconds);
                _cooldownSeconds = Mathf.Max(0f, cooldownSeconds);
                _selectionWeight = Mathf.Max(0, selectionWeight);
                _minRangeUnits = Mathf.Max(0f, minRangeUnits);
                _maxRangeUnits = Mathf.Max(_minRangeUnits, maxRangeUnits);
                _hitboxWidthUnits = Mathf.Max(0f, hitboxWidthUnits);
                _hitboxHeightUnits = Mathf.Max(0f, hitboxHeightUnits);
                _hitboxRadiusUnits = Mathf.Max(0f, hitboxRadiusUnits);
                _speedUnitsPerSec = Mathf.Max(0f, speedUnitsPerSec);
                _punishLock2ASeconds = Mathf.Max(0f, punishLock2ASeconds);
                _punishLock2BSeconds = Mathf.Max(0f, punishLock2BSeconds);
                _grantsSuperArmorDuringActive = grantsSuperArmorDuringActive;
            }

            public string Id => _id;
            public DeathPhase2SkillId SkillId => _skillId;
            public DeathPhase2Action Action => _action;
            public int Damage => _damage;
            public int SecondaryDamage => _secondaryDamage;
            public float TelegraphSeconds => _telegraphSeconds;
            public float ActiveSeconds => _activeSeconds;
            public float CooldownSeconds => _cooldownSeconds;
            public int SelectionWeight => _selectionWeight;
            public float MinRangeUnits => _minRangeUnits;
            public float MaxRangeUnits => _maxRangeUnits;
            public float HitboxWidthUnits => _hitboxWidthUnits;
            public float HitboxHeightUnits => _hitboxHeightUnits;
            public float HitboxRadiusUnits => _hitboxRadiusUnits;
            public float SpeedUnitsPerSec => _speedUnitsPerSec;
            public float PunishLock2ASeconds => _punishLock2ASeconds;
            public float PunishLock2BSeconds => _punishLock2BSeconds;
            public bool GrantsSuperArmorDuringActive => _grantsSuperArmorDuringActive;
            public AudioClip SfxWarn => _sfxWarn;
            public AudioClip SfxRelease => _sfxRelease;
            public AudioClip SfxHit => _sfxHit;
            public VfxDefinition TelegraphVfx => _telegraphVfx;
            public VfxDefinition ExecuteVfx => _executeVfx;

            public float GetPunishLockSeconds(DeathPhase2Stage stage) =>
                stage == DeathPhase2Stage.Stage2B ? _punishLock2BSeconds : _punishLock2ASeconds;

#if UNITY_EDITOR
            public void SetEditorAssets(
                AudioClip sfxWarn,
                AudioClip sfxRelease,
                AudioClip sfxHit,
                VfxDefinition telegraphVfx,
                VfxDefinition executeVfx)
            {
                _sfxWarn = sfxWarn;
                _sfxRelease = sfxRelease;
                _sfxHit = sfxHit;
                _telegraphVfx = telegraphVfx;
                _executeVfx = executeVfx;
            }
#endif
        }

        [Serializable]
        public sealed class RhythmPairEntry
        {
            [SerializeField] private RhythmPairId _pairId;
            [SerializeField] private DeathPhase2SkillId _firstSkill;
            [SerializeField] private DeathPhase2SkillId _followUpSkill;
            [SerializeField, Min(0.12f)] private float _breathGapSeconds = 0.22f;
            [SerializeField, Min(1)] private int _selectionWeight = 1;

            public RhythmPairEntry() { }

            public RhythmPairEntry(
                RhythmPairId pairId,
                DeathPhase2SkillId firstSkill,
                DeathPhase2SkillId followUpSkill,
                float breathGapSeconds = 0.22f,
                int selectionWeight = 1)
            {
                _pairId = pairId;
                _firstSkill = firstSkill;
                _followUpSkill = followUpSkill;
                _breathGapSeconds = Mathf.Max(0.12f, breathGapSeconds);
                _selectionWeight = Mathf.Max(1, selectionWeight);
            }

            public RhythmPairId PairId => _pairId;
            public DeathPhase2SkillId FirstSkill => _firstSkill;
            public DeathPhase2SkillId FollowUpSkill => _followUpSkill;
            public float BreathGapSeconds => _breathGapSeconds;
            public int SelectionWeight => _selectionWeight;

            internal void ClampForValidate()
            {
                _breathGapSeconds = Mathf.Max(0.12f, _breathGapSeconds);
                _selectionWeight = Mathf.Max(1, _selectionWeight);
            }
        }

        [Serializable]
        public sealed class Phase2AudioBlock
        {
            [SerializeField] private AudioClip _eclipseIntroMusic;
            [SerializeField] private AudioClip _eclipseLoopMusic;
            [SerializeField] private AudioClip _overdriveStemMusic;
            [SerializeField] private AudioClip _eclipseStormAmbience;
            [SerializeField] private AudioClip _ambushMockVo;
            [SerializeField] private AudioClip _awakeningRoarVo;
            [SerializeField] private AudioClip _overdriveScreamVo;
            [SerializeField] private AudioClip _finalDeathVo;
            [SerializeField] private AudioClip _falseVictoryTremorSfx;
            [SerializeField] private AudioClip _doorSlamSfx;
            [SerializeField] private AudioClip _corpseLevitateSfx;
            [SerializeField] private AudioClip _heartbeatRiserSfx;
            [SerializeField] private AudioClip _eclipseDropSfx;
            [SerializeField] private AudioClip _overdriveShiftSfx;
            [SerializeField] private AudioClip _eclipseShatterSfx;
            [SerializeField] private AudioClip _crownDropSfx;
            [SerializeField] private AudioClip _trueVictorySfx;
            [SerializeField] private AudioClip _plungeWarnSfx;
            [SerializeField] private AudioClip _plungeSlamSfx;
            [SerializeField] private AudioClip _shockwaveCrawlSfx;
            [SerializeField] private AudioClip _lightningWarnSfx;
            [SerializeField] private AudioClip _lightningStrikeSfxA;
            [SerializeField] private AudioClip _lightningStrikeSfxB;
            [SerializeField] private AudioClip _blinkChargeSfx;
            [SerializeField] private AudioClip _blinkSlashSfx;
            [SerializeField] private AudioClip _crossRendCastSfx;
            [SerializeField] private AudioClip _shardShatterSfx;
            [SerializeField] private AudioClip _supernovaChargeSfx;
            [SerializeField] private AudioClip _supernovaReleaseSfx;
            [SerializeField] private AudioClip _interruptStaggerSfx;
            [SerializeField, Min(0.1f)] private float _overdriveQuantizeBarSeconds = 1.60f;
            [SerializeField, Min(0f)] private float _phase2IntroDspScheduleLeadSeconds = 0.05f;

            public AudioClip EclipseIntroMusic => _eclipseIntroMusic;
            public AudioClip EclipseLoopMusic => _eclipseLoopMusic;
            public AudioClip OverdriveStemMusic => _overdriveStemMusic;
            public AudioClip EclipseStormAmbience => _eclipseStormAmbience;
            public AudioClip AmbushMockVo => _ambushMockVo;
            public AudioClip AwakeningRoarVo => _awakeningRoarVo;
            public AudioClip OverdriveScreamVo => _overdriveScreamVo;
            public AudioClip FinalDeathVo => _finalDeathVo;
            public AudioClip FalseVictoryTremorSfx => _falseVictoryTremorSfx;
            public AudioClip DoorSlamSfx => _doorSlamSfx;
            public AudioClip CorpseLevitateSfx => _corpseLevitateSfx;
            public AudioClip HeartbeatRiserSfx => _heartbeatRiserSfx;
            public AudioClip EclipseDropSfx => _eclipseDropSfx;
            public AudioClip OverdriveShiftSfx => _overdriveShiftSfx;
            public AudioClip EclipseShatterSfx => _eclipseShatterSfx;
            public AudioClip CrownDropSfx => _crownDropSfx;
            public AudioClip TrueVictorySfx => _trueVictorySfx;
            public AudioClip PlungeWarnSfx => _plungeWarnSfx;
            public AudioClip PlungeSlamSfx => _plungeSlamSfx;
            public AudioClip ShockwaveCrawlSfx => _shockwaveCrawlSfx;
            public AudioClip LightningWarnSfx => _lightningWarnSfx;
            public AudioClip LightningStrikeSfxA => _lightningStrikeSfxA;
            public AudioClip LightningStrikeSfxB => _lightningStrikeSfxB;
            public AudioClip BlinkChargeSfx => _blinkChargeSfx;
            public AudioClip BlinkSlashSfx => _blinkSlashSfx;
            public AudioClip CrossRendCastSfx => _crossRendCastSfx;
            public AudioClip ShardShatterSfx => _shardShatterSfx;
            public AudioClip SupernovaChargeSfx => _supernovaChargeSfx;
            public AudioClip SupernovaReleaseSfx => _supernovaReleaseSfx;
            public AudioClip InterruptStaggerSfx => _interruptStaggerSfx;
            public float OverdriveQuantizeBarSeconds => _overdriveQuantizeBarSeconds;
            public float Phase2IntroDspScheduleLeadSeconds => _phase2IntroDspScheduleLeadSeconds;

#if UNITY_EDITOR
            public void SetEditorTimingKnobs(
                float overdriveQuantizeBarSeconds,
                float phase2IntroDspScheduleLeadSeconds)
            {
                _overdriveQuantizeBarSeconds = Mathf.Max(0.1f, overdriveQuantizeBarSeconds);
                _phase2IntroDspScheduleLeadSeconds = Mathf.Max(0f, phase2IntroDspScheduleLeadSeconds);
            }
            public void SetEditorMusicAndVo(
                AudioClip eclipseIntroMusic,
                AudioClip eclipseLoopMusic,
                AudioClip overdriveStemMusic,
                AudioClip eclipseStormAmbience,
                AudioClip ambushMockVo,
                AudioClip awakeningRoarVo,
                AudioClip overdriveScreamVo,
                AudioClip finalDeathVo)
            {
                _eclipseIntroMusic = eclipseIntroMusic;
                _eclipseLoopMusic = eclipseLoopMusic;
                _overdriveStemMusic = overdriveStemMusic;
                _eclipseStormAmbience = eclipseStormAmbience;
                _ambushMockVo = ambushMockVo;
                _awakeningRoarVo = awakeningRoarVo;
                _overdriveScreamVo = overdriveScreamVo;
                _finalDeathVo = finalDeathVo;
            }

            public void SetEditorCutsceneAndCombatSfx(
                AudioClip falseVictoryTremorSfx,
                AudioClip doorSlamSfx,
                AudioClip corpseLevitateSfx,
                AudioClip heartbeatRiserSfx,
                AudioClip eclipseDropSfx,
                AudioClip overdriveShiftSfx,
                AudioClip eclipseShatterSfx,
                AudioClip crownDropSfx,
                AudioClip trueVictorySfx,
                AudioClip plungeWarnSfx,
                AudioClip plungeSlamSfx,
                AudioClip shockwaveCrawlSfx,
                AudioClip lightningWarnSfx,
                AudioClip lightningStrikeSfxA,
                AudioClip lightningStrikeSfxB,
                AudioClip blinkChargeSfx,
                AudioClip blinkSlashSfx,
                AudioClip crossRendCastSfx,
                AudioClip shardShatterSfx,
                AudioClip supernovaChargeSfx,
                AudioClip supernovaReleaseSfx,
                AudioClip interruptStaggerSfx)
            {
                _falseVictoryTremorSfx = falseVictoryTremorSfx;
                _doorSlamSfx = doorSlamSfx;
                _corpseLevitateSfx = corpseLevitateSfx;
                _heartbeatRiserSfx = heartbeatRiserSfx;
                _eclipseDropSfx = eclipseDropSfx;
                _overdriveShiftSfx = overdriveShiftSfx;
                _eclipseShatterSfx = eclipseShatterSfx;
                _crownDropSfx = crownDropSfx;
                _trueVictorySfx = trueVictorySfx;
                _plungeWarnSfx = plungeWarnSfx;
                _plungeSlamSfx = plungeSlamSfx;
                _shockwaveCrawlSfx = shockwaveCrawlSfx;
                _lightningWarnSfx = lightningWarnSfx;
                _lightningStrikeSfxA = lightningStrikeSfxA;
                _lightningStrikeSfxB = lightningStrikeSfxB;
                _blinkChargeSfx = blinkChargeSfx;
                _blinkSlashSfx = blinkSlashSfx;
                _crossRendCastSfx = crossRendCastSfx;
                _shardShatterSfx = shardShatterSfx;
                _supernovaChargeSfx = supernovaChargeSfx;
                _supernovaReleaseSfx = supernovaReleaseSfx;
                _interruptStaggerSfx = interruptStaggerSfx;
            }
#endif
        }

        [Serializable]
        public sealed class Phase2VfxBlock
        {
            [SerializeField] private Material _dissolveLitMaterial;
            [SerializeField] private Material _lightningArcMaterial;
            [SerializeField] private Material _additiveMaterial;
            [SerializeField] private Material _shardsLutMaterial;
            [SerializeField] private Material _fxAlphaMaterial;
            [SerializeField] private Material _darkBackingMaterial;
            [SerializeField] private Material _dashedRailMaterial;
            [SerializeField] private Material _crownDissolveMaterial;
            [SerializeField] private VfxDefinition _lightningSparksVfx;
            [SerializeField] private VfxDefinition _dissolveAshVfx;
            [SerializeField] private VfxDefinition _trueShatterVfx;
            [SerializeField] private VfxDefinition _slashesVfx;
            [SerializeField] private VfxDefinition _telegraphsVfx;
            [SerializeField] private VfxDefinition _diveSlamVfx;
            [SerializeField] private VfxDefinition _crossSlashVfx;
            [SerializeField] private VfxDefinition _overdriveWaveVfx;
            [SerializeField] private Sprite[] _crownPropFrames = Array.Empty<Sprite>();
            [SerializeField] private Sprite[] _vitalityRemnantFrames = Array.Empty<Sprite>();
            [SerializeField] private Sprite[] _plasmaCrescentFrames = Array.Empty<Sprite>();
            [SerializeField] private Sprite[] _groundShockwaveFrames = Array.Empty<Sprite>();
            [SerializeField] private Sprite _telegraphChevronSprite;
            [SerializeField] private Sprite _telegraphStarburstSprite;
            [SerializeField] private Sprite _telegraphHatchedDiscSprite;
            [SerializeField] private Sprite _telegraphSafeRingSprite;
            [SerializeField] private Sprite _stormPipFrameSprite;
            [SerializeField] private Sprite _stormPipFillSprite;
            [SerializeField] private Sprite _stormPipGlowSprite;
            [SerializeField] private Sprite _neutralFogBandSprite;
            [SerializeField] private Color _rimColorStage2A = new Color32(209, 47, 63, 255);     // #D12F3F
            [SerializeField] private Color _rimColorStage2B = new Color32(242, 71, 71, 255);     // #F24747
            [SerializeField] private Color _coreColorStage2A = new Color32(246, 159, 0, 255);    // #F69F00
            [SerializeField] private Color _coreColorStage2B = new Color32(255, 204, 122, 255);  // #FFCC7A
            [SerializeField] private Color _dawnSkyColor = new Color32(29, 46, 66, 255);         // #1D2E42

            public Material DissolveLitMaterial => _dissolveLitMaterial;
            public Material LightningArcMaterial => _lightningArcMaterial;
            public Material AdditiveMaterial => _additiveMaterial;
            public Material ShardsLutMaterial => _shardsLutMaterial;
            public Material FxAlphaMaterial => _fxAlphaMaterial;
            public Material DarkBackingMaterial => _darkBackingMaterial;
            public Material DashedRailMaterial => _dashedRailMaterial;
            public Material CrownDissolveMaterial => _crownDissolveMaterial;
            public VfxDefinition LightningSparksVfx => _lightningSparksVfx;
            public VfxDefinition DissolveAshVfx => _dissolveAshVfx;
            public VfxDefinition TrueShatterVfx => _trueShatterVfx;
            public VfxDefinition SlashesVfx => _slashesVfx;
            public VfxDefinition TelegraphsVfx => _telegraphsVfx;
            public VfxDefinition DiveSlamVfx => _diveSlamVfx;
            public VfxDefinition CrossSlashVfx => _crossSlashVfx;
            public VfxDefinition OverdriveWaveVfx => _overdriveWaveVfx;
            public Sprite[] CrownPropFrames => _crownPropFrames ?? Array.Empty<Sprite>();
            public Sprite[] VitalityRemnantFrames => _vitalityRemnantFrames ?? Array.Empty<Sprite>();
            public Sprite[] PlasmaCrescentFrames => _plasmaCrescentFrames ?? Array.Empty<Sprite>();
            public Sprite[] GroundShockwaveFrames => _groundShockwaveFrames ?? Array.Empty<Sprite>();
            public Sprite TelegraphChevronSprite => _telegraphChevronSprite;
            public Sprite TelegraphStarburstSprite => _telegraphStarburstSprite;
            public Sprite TelegraphHatchedDiscSprite => _telegraphHatchedDiscSprite;
            public Sprite TelegraphSafeRingSprite => _telegraphSafeRingSprite;
            public Sprite StormPipFrameSprite => _stormPipFrameSprite;
            public Sprite StormPipFillSprite => _stormPipFillSprite;
            public Sprite StormPipGlowSprite => _stormPipGlowSprite;
            public Sprite NeutralFogBandSprite => _neutralFogBandSprite;
            public Color RimColorStage2A => _rimColorStage2A;
            public Color RimColorStage2B => _rimColorStage2B;
            public Color CoreColorStage2A => _coreColorStage2A;
            public Color CoreColorStage2B => _coreColorStage2B;
            public Color DawnSkyColor => _dawnSkyColor;

#if UNITY_EDITOR
            public void SetEditorAssets(
                Material dissolveLitMaterial,
                Material lightningArcMaterial,
                Material additiveMaterial,
                Material shardsLutMaterial,
                VfxDefinition lightningSparksVfx,
                VfxDefinition dissolveAshVfx,
                VfxDefinition trueShatterVfx,
                VfxDefinition slashesVfx,
                VfxDefinition telegraphsVfx)
            {
                _dissolveLitMaterial = dissolveLitMaterial;
                _lightningArcMaterial = lightningArcMaterial;
                _additiveMaterial = additiveMaterial;
                _shardsLutMaterial = shardsLutMaterial;
                _lightningSparksVfx = lightningSparksVfx;
                _dissolveAshVfx = dissolveAshVfx;
                _trueShatterVfx = trueShatterVfx;
                _slashesVfx = slashesVfx;
                _telegraphsVfx = telegraphsVfx;
            }

            public void SetEditorExtendedVfxAndMaterials(
                VfxDefinition diveSlamVfx,
                VfxDefinition crossSlashVfx,
                VfxDefinition overdriveWaveVfx,
                Material fxAlphaMaterial,
                Material darkBackingMaterial,
                Material dashedRailMaterial,
                Material crownDissolveMaterial)
            {
                _diveSlamVfx = diveSlamVfx;
                _crossSlashVfx = crossSlashVfx;
                _overdriveWaveVfx = overdriveWaveVfx;
                _fxAlphaMaterial = fxAlphaMaterial;
                _darkBackingMaterial = darkBackingMaterial;
                _dashedRailMaterial = dashedRailMaterial;
                _crownDissolveMaterial = crownDissolveMaterial;
            }

            public void SetEditorSprites(
                Sprite[] crownPropFrames,
                Sprite[] vitalityRemnantFrames,
                Sprite[] plasmaCrescentFrames,
                Sprite[] groundShockwaveFrames,
                Sprite telegraphChevronSprite,
                Sprite telegraphStarburstSprite,
                Sprite telegraphHatchedDiscSprite,
                Sprite telegraphSafeRingSprite,
                Sprite stormPipFrameSprite,
                Sprite stormPipFillSprite,
                Sprite stormPipGlowSprite,
                Sprite neutralFogBandSprite)
            {
                _crownPropFrames = crownPropFrames ?? Array.Empty<Sprite>();
                _vitalityRemnantFrames = vitalityRemnantFrames ?? Array.Empty<Sprite>();
                _plasmaCrescentFrames = plasmaCrescentFrames ?? Array.Empty<Sprite>();
                _groundShockwaveFrames = groundShockwaveFrames ?? Array.Empty<Sprite>();
                _telegraphChevronSprite = telegraphChevronSprite;
                _telegraphStarburstSprite = telegraphStarburstSprite;
                _telegraphHatchedDiscSprite = telegraphHatchedDiscSprite;
                _telegraphSafeRingSprite = telegraphSafeRingSprite;
                _stormPipFrameSprite = stormPipFrameSprite;
                _stormPipFillSprite = stormPipFillSprite;
                _stormPipGlowSprite = stormPipGlowSprite;
                _neutralFogBandSprite = neutralFogBandSprite;
            }
#endif
        }

        [Header("Identity & Core Combat")]
        [SerializeField] private string _phaseId = "death-phase-2";
        [SerializeField] private string _displayName = "DEATH, STORM-CROWNED";
        [SerializeField] private string _subtitleVi = "Tử Thần — Lôi Thực";
        [SerializeField, Min(1)] private int _maxHealth = 2300;
        [SerializeField, Min(0.01f)] private float _damageScale = 1f;
        [SerializeField, Min(0f)] private float _invulnerabilityAfterHit = 0f;
        [SerializeField] private float _hitboxRadiusPx = 40f;
        [SerializeField] private float _hitboxHeightPx = 140f;
        [SerializeField, Range(0.05f, 0.95f)] private float _stage2BHpThresholdRatio = 0.45f;

        [Header("Between-Phase Vitality Remnant")]
        [SerializeField, Min(0)] private int _betweenPhaseFlaskRefill = 1;
        [SerializeField, Range(0f, 1f)] private float _betweenPhaseHealRatio = 0.20f;

        [Header("Stage Tempo & Overdrive")]
        [SerializeField, Min(0.1f)] private float _stage2ASpeedMultiplier = 1.24f;
        [SerializeField, Min(0.1f)] private float _stage2BSpeedMultiplier = 1.44f;
        [SerializeField] private Vector2 _stage2AAiLockRange = new Vector2(0.24f, 0.38f);
        [SerializeField] private Vector2 _stage2BAiLockRange = new Vector2(0.12f, 0.24f);
        [SerializeField] private float _hoverMinCenterYOffset2A = 2.2f;
        [SerializeField] private float _hoverMaxCenterYOffset2A = 4.4f;
        [SerializeField] private float _hoverMinCenterYOffset2B = 2.0f;
        [SerializeField] private float _hoverMaxCenterYOffset2B = 4.2f;
        [SerializeField, Min(0.1f)] private float _overdriveScreamSeconds = 0.95f;
        [SerializeField, Range(0f, 0.9f)] private float _overdriveDamageReductionRatio = 0.35f;
        [SerializeField, Min(0f)] private float _overdrivePushbackUnits = 3.0f;
        [SerializeField, Min(0)] private int _overdriveStormChargeBonus = 2;

        [Header("Stun Diminishing Returns")]
        [SerializeField, Range(0f, 1f)] private float _baseStunResist = 0.90f;
        [SerializeField, Min(1)] private int _diminishingStartHit = 1;
        [SerializeField, Min(1)] private int _diminishingImmuneHit = 3;
        [SerializeField, Min(0.1f)] private float _diminishingWindowSeconds = 10f;
        [SerializeField, Min(0f)] private float _airStompInterruptStaggerSeconds = 0.45f;

        [Header("Storm Shards, Rhythm Pairs & Eclipse Judgement")]
        [SerializeField, Min(1)] private int _stormChargeRequiredForUlt = 5;
        [SerializeField, Min(1)] private int _maxActiveStormShards2A = 3;
        [SerializeField, Min(1)] private int _maxActiveStormShards2B = 4;
        [SerializeField, Min(0.1f)] private float _stormShardRadiusUnits = 0.55f;
        [SerializeField, Min(0.5f)] private float _stormShardLifetimeSeconds = 8.0f;
        [SerializeField, Min(0.5f)] private float _stormShardArcRangeUnits = 7.5f;
        [SerializeField, Min(1)] private int _stormShardArcDamage = 16;
        [SerializeField, Min(0.10f)] private float _stormShardArcTelegraphSeconds = 0.24f;
        [SerializeField, Range(0f, 1f)] private float _comboChainChanceStage2A = 0.55f;
        [SerializeField, Range(0f, 1f)] private float _comboExtend3rdChanceStage2A = 0.20f;
        [SerializeField, Range(0f, 1f)] private float _rhythmPairChanceStage2B = 0.75f;
        [SerializeField, Range(0f, 1f)] private float _comboOverdriveExtendChanceStage2B = 0.40f;
        [SerializeField, Min(0.12f)] private float _rhythmPairBreathGapSeconds = 0.22f;
        [SerializeField, Min(0.12f)] private float _diveComboBreathGapSeconds = 0.24f;
        [SerializeField, Min(0.10f)] private float _exhaustionLockMinSeconds = 0.20f;
        [SerializeField, Min(0.10f)] private float _exhaustionLockMaxSeconds = 0.30f;
        [SerializeField, Min(0.10f)] private float _overheatDurationSeconds = 0.85f;
        [SerializeField, Min(1f)] private float _overheatDamageMultiplier = 1.25f;
        [SerializeField, Min(1)] private int _ultMaxSingleHitDamage = 54;
        [SerializeField, Range(0f, 0.9f)] private float _ultDamageReductionRatio = 0.50f;
        [SerializeField, Min(1f)] private float _ultCombatOrthoMultiplier = 1.12f;

        [Header("Phase 2 Skill Sub-Timing & Safe Lanes")]
        [SerializeField, Min(0.05f)] private float _guillotineFinalLockSeconds = 0.15f;
        [SerializeField, Min(0.15f)] private float _guillotineStage2BBoltTelegraphSeconds = 0.34f;
        [SerializeField, Min(1.5f)] private float _spireLatticeSafeGapUnits = 3.0f;
        [SerializeField, Min(0.15f)] private float _spireLatticeStage2BWaveBStaggerSeconds = 0.42f;
        [SerializeField, Min(0.10f)] private float _blinkReapStage2BFollowUpBreathSeconds = 0.22f;
        [SerializeField, Min(0.10f)] private float _blinkReapStage2BFollowUpTelegraphSeconds = 0.26f;
        [SerializeField, Min(0.15f)] private float _blinkReapStage2BChainPunishSeconds = 0.42f;
        [SerializeField, Min(0.05f)] private float _voltaicLanceFinalLockSeconds = 0.15f;
        [SerializeField, Min(0.20f)] private float _ultBeat1TelegraphSeconds = 0.54f;
        [SerializeField, Min(1.5f)] private float _ultBeat1SafeLaneUnits = 3.1f;
        [SerializeField, Min(0.20f)] private float _ultBeat2TelegraphSeconds = 0.56f;
        [SerializeField, Min(0.20f)] private float _ultBeat3TelegraphSeconds = 0.62f;

        [Header("Phase 2 Skills (P2_01..P2_05 + P2_ULT)")]
        [SerializeField] private Phase2SkillConfig _guillotineDive = new Phase2SkillConfig(
            "P2_01", DeathPhase2SkillId.P2_01_GuillotineDive, DeathPhase2Action.GuillotineDive,
            damage: 34, secondaryDamage: 26, telegraphSeconds: 0.44f, activeSeconds: 0.23f,
            cooldownSeconds: 3.6f, selectionWeight: 4, minRangeUnits: 0f, maxRangeUnits: 12.0f,
            hitboxWidthUnits: 3.0f, hitboxHeightUnits: 2.6f, hitboxRadiusUnits: 1.4f,
            speedUnitsPerSec: 38.0f, punishLock2ASeconds: 0.36f, punishLock2BSeconds: 0.28f);

        [SerializeField] private Phase2SkillConfig _spireLattice = new Phase2SkillConfig(
            "P2_02", DeathPhase2SkillId.P2_02_SpireLattice, DeathPhase2Action.SpireLattice,
            damage: 32, secondaryDamage: 18, telegraphSeconds: 0.52f, activeSeconds: 0.22f,
            cooldownSeconds: 4.6f, selectionWeight: 3, minRangeUnits: 0f, maxRangeUnits: 25.5f,
            hitboxWidthUnits: 2.2f, hitboxHeightUnits: 15.0f, hitboxRadiusUnits: 7.5f,
            speedUnitsPerSec: 0f, punishLock2ASeconds: 0.35f, punishLock2BSeconds: 0.26f);

        [SerializeField] private Phase2SkillConfig _blinkReap = new Phase2SkillConfig(
            "P2_03", DeathPhase2SkillId.P2_03_BlinkReap, DeathPhase2Action.BlinkReap,
            damage: 30, secondaryDamage: 30, telegraphSeconds: 0.38f, activeSeconds: 0.08f,
            cooldownSeconds: 3.2f, selectionWeight: 4, minRangeUnits: 0f, maxRangeUnits: 16.5f,
            hitboxWidthUnits: 4.2f, hitboxHeightUnits: 2.4f, hitboxRadiusUnits: 2.2f,
            speedUnitsPerSec: 0f, punishLock2ASeconds: 0.34f, punishLock2BSeconds: 0.26f);

        [SerializeField] private Phase2SkillConfig _crossRend = new Phase2SkillConfig(
            "P2_04", DeathPhase2SkillId.P2_04_CrossRend, DeathPhase2Action.CrossRend,
            damage: 28, secondaryDamage: 24, telegraphSeconds: 0.46f, activeSeconds: 0.35f,
            cooldownSeconds: 3.8f, selectionWeight: 3, minRangeUnits: 3.0f, maxRangeUnits: 21.0f,
            hitboxWidthUnits: 1.8f, hitboxHeightUnits: 0.9f, hitboxRadiusUnits: 0.65f,
            speedUnitsPerSec: 20.0f, punishLock2ASeconds: 0.36f, punishLock2BSeconds: 0.28f);

        [SerializeField] private Phase2SkillConfig _voltaicLance = new Phase2SkillConfig(
            "P2_05", DeathPhase2SkillId.P2_05_VoltaicLance, DeathPhase2Action.VoltaicLance,
            damage: 38, secondaryDamage: 24, telegraphSeconds: 0.48f, activeSeconds: 0.55f,
            cooldownSeconds: 4.2f, selectionWeight: 3, minRangeUnits: 3.75f, maxRangeUnits: 22.5f,
            hitboxWidthUnits: 3.2f, hitboxHeightUnits: 1.35f, hitboxRadiusUnits: 2.6f,
            speedUnitsPerSec: 34.0f, punishLock2ASeconds: 0.38f, punishLock2BSeconds: 0.30f,
            grantsSuperArmorDuringActive: true);

        [SerializeField] private Phase2SkillConfig _eclipseJudgement = new Phase2SkillConfig(
            "P2_ULT", DeathPhase2SkillId.P2_ULT_EclipseJudgement, DeathPhase2Action.EclipseJudgement,
            damage: 54, secondaryDamage: 30, telegraphSeconds: 0.62f, activeSeconds: 6.20f,
            cooldownSeconds: 17.0f, selectionWeight: 0, minRangeUnits: 0f, maxRangeUnits: 25.5f,
            hitboxWidthUnits: 2.0f, hitboxHeightUnits: 15.0f, hitboxRadiusUnits: 6.5f,
            speedUnitsPerSec: 0f, punishLock2ASeconds: 0.85f, punishLock2BSeconds: 0.85f,
            grantsSuperArmorDuringActive: true);

        [Header("Stage 2B Rhythm Pairs (3 Canonical Chains)")]
        [SerializeField] private RhythmPairEntry[] _rhythmPairs = CreateDefaultRhythmPairs();

        [Header("Audio, VFX & Presentation")]
        [SerializeField] private Phase2AudioBlock _audio = new Phase2AudioBlock();
        [SerializeField] private Phase2VfxBlock _vfx = new Phase2VfxBlock();
        [SerializeField] private string _victoryHeading = "TỬ THẦN TAN BIẾN!";
        [SerializeField] private string _victoryDescription =
            "Bầu trời bình minh đã khai quang. Tiến ra cổng để hoàn thành lượt chơi.";

        public string PhaseId => _phaseId;
        public string DisplayName => _displayName;
        public string SubtitleVi => _subtitleVi;
        public int MaxHealth => _maxHealth;
        public float DamageScale => _damageScale;
        public float InvulnerabilityAfterHit => _invulnerabilityAfterHit;
        public float HitboxRadiusPx => _hitboxRadiusPx;
        public float HitboxHeightPx => _hitboxHeightPx;
        public float HitboxRadiusUnits => PixelsToUnits(_hitboxRadiusPx);
        public float HitboxWidthUnits => HitboxRadiusUnits * 2f;
        public float HitboxHeightUnits => PixelsToUnits(_hitboxHeightPx);
        public float HitboxHalfHeightUnits => HitboxHeightUnits * 0.5f;
        public float Stage2BHpThresholdRatio => _stage2BHpThresholdRatio;

        public int BetweenPhaseFlaskRefill => _betweenPhaseFlaskRefill;
        public float BetweenPhaseHealRatio => _betweenPhaseHealRatio;

        public float Stage2ASpeedMultiplier => _stage2ASpeedMultiplier;
        public float Stage2BSpeedMultiplier => _stage2BSpeedMultiplier;
        public Vector2 Stage2AAiLockRange => _stage2AAiLockRange;
        public Vector2 Stage2BAiLockRange => _stage2BAiLockRange;
        public float HoverMinCenterYOffset2A => _hoverMinCenterYOffset2A;
        public float HoverMaxCenterYOffset2A => _hoverMaxCenterYOffset2A;
        public float HoverMinCenterYOffset2B => _hoverMinCenterYOffset2B;
        public float HoverMaxCenterYOffset2B => _hoverMaxCenterYOffset2B;
        public float OverdriveScreamSeconds => _overdriveScreamSeconds;
        public float OverdriveDamageReductionRatio => _overdriveDamageReductionRatio;
        public float OverdrivePushbackUnits => _overdrivePushbackUnits;
        public int OverdriveStormChargeBonus => _overdriveStormChargeBonus;

        public float BaseStunResist => _baseStunResist;
        public int DiminishingStartHit => _diminishingStartHit;
        public int DiminishingImmuneHit => _diminishingImmuneHit;
        public float DiminishingWindowSeconds => _diminishingWindowSeconds;
        public float AirStompInterruptStaggerSeconds => _airStompInterruptStaggerSeconds;

        public int StormChargeRequiredForUlt => _stormChargeRequiredForUlt;
        public int MaxActiveStormShards2A => _maxActiveStormShards2A;
        public int MaxActiveStormShards2B => _maxActiveStormShards2B;
        public float StormShardRadiusUnits => _stormShardRadiusUnits;
        public float StormShardLifetimeSeconds => _stormShardLifetimeSeconds;
        public float StormShardArcRangeUnits => _stormShardArcRangeUnits;
        public int StormShardArcDamage => _stormShardArcDamage;
        public float StormShardArcTelegraphSeconds => _stormShardArcTelegraphSeconds;
        public float ComboChainChanceStage2A => _comboChainChanceStage2A;
        public float ComboExtend3rdChanceStage2A => _comboExtend3rdChanceStage2A;
        public float RhythmPairChanceStage2B => _rhythmPairChanceStage2B;
        public float ComboOverdriveExtendChanceStage2B => _comboOverdriveExtendChanceStage2B;
        public float RhythmPairBreathGapSeconds => _rhythmPairBreathGapSeconds;
        public float DiveComboBreathGapSeconds => _diveComboBreathGapSeconds;
        public float ExhaustionLockMinSeconds => _exhaustionLockMinSeconds;
        public float ExhaustionLockMaxSeconds => _exhaustionLockMaxSeconds;
        public float OverheatDurationSeconds => _overheatDurationSeconds;
        public float OverheatDamageMultiplier => _overheatDamageMultiplier;
        public int UltMaxSingleHitDamage => _ultMaxSingleHitDamage;
        public float UltDamageReductionRatio => _ultDamageReductionRatio;
        public float UltCombatOrthoMultiplier => _ultCombatOrthoMultiplier;

        public float GuillotineFinalLockSeconds => _guillotineFinalLockSeconds;
        public float GuillotineStage2BBoltTelegraphSeconds => _guillotineStage2BBoltTelegraphSeconds;
        public float SpireLatticeSafeGapUnits => _spireLatticeSafeGapUnits;
        public float SpireLatticeStage2BWaveBStaggerSeconds => _spireLatticeStage2BWaveBStaggerSeconds;
        public float BlinkReapStage2BFollowUpBreathSeconds => _blinkReapStage2BFollowUpBreathSeconds;
        public float BlinkReapStage2BFollowUpTelegraphSeconds => _blinkReapStage2BFollowUpTelegraphSeconds;
        public float BlinkReapStage2BChainPunishSeconds => _blinkReapStage2BChainPunishSeconds;
        public float VoltaicLanceFinalLockSeconds => _voltaicLanceFinalLockSeconds;
        public float UltBeat1TelegraphSeconds => _ultBeat1TelegraphSeconds;
        public float UltBeat1SafeLaneUnits => _ultBeat1SafeLaneUnits;
        public float UltBeat2TelegraphSeconds => _ultBeat2TelegraphSeconds;
        public float UltBeat3TelegraphSeconds => _ultBeat3TelegraphSeconds;

        public Phase2SkillConfig GuillotineDive => _guillotineDive;
        public Phase2SkillConfig SpireLattice => _spireLattice;
        public Phase2SkillConfig BlinkReap => _blinkReap;
        public Phase2SkillConfig CrossRend => _crossRend;
        public Phase2SkillConfig VoltaicLance => _voltaicLance;
        public Phase2SkillConfig EclipseJudgement => _eclipseJudgement;

        public IReadOnlyList<RhythmPairEntry> RhythmPairs => _rhythmPairs ?? Array.Empty<RhythmPairEntry>();
        public Phase2AudioBlock Audio => _audio;
        public Phase2VfxBlock Vfx => _vfx;
        public string VictoryHeading => _victoryHeading;
        public string VictoryDescription => _victoryDescription;

        public static float CellsToUnits(float cells) => cells * WeaponData.CellSize;

        public static float PixelsToUnits(float px) => px / PixelsPerUnit;

        public Phase2SkillConfig GetSkill(DeathPhase2SkillId skillId)
        {
            switch (skillId)
            {
                case DeathPhase2SkillId.P2_01_GuillotineDive:
                    return _guillotineDive;
                case DeathPhase2SkillId.P2_02_SpireLattice:
                    return _spireLattice;
                case DeathPhase2SkillId.P2_03_BlinkReap:
                    return _blinkReap;
                case DeathPhase2SkillId.P2_04_CrossRend:
                    return _crossRend;
                case DeathPhase2SkillId.P2_05_VoltaicLance:
                    return _voltaicLance;
                case DeathPhase2SkillId.P2_ULT_EclipseJudgement:
                    return _eclipseJudgement;
                default:
                    return null;
            }
        }

        public Phase2SkillConfig GetSkill(DeathPhase2Action action)
        {
            switch (action)
            {
                case DeathPhase2Action.GuillotineDive:
                    return _guillotineDive;
                case DeathPhase2Action.SpireLattice:
                    return _spireLattice;
                case DeathPhase2Action.BlinkReap:
                    return _blinkReap;
                case DeathPhase2Action.CrossRend:
                    return _crossRend;
                case DeathPhase2Action.VoltaicLance:
                    return _voltaicLance;
                case DeathPhase2Action.EclipseJudgement:
                    return _eclipseJudgement;
                default:
                    return null;
            }
        }

        public RhythmPairEntry GetRhythmPair(RhythmPairId pairId)
        {
            if (_rhythmPairs == null || pairId == RhythmPairId.None)
            {
                return null;
            }

            for (int i = 0; i < _rhythmPairs.Length; i++)
            {
                if (_rhythmPairs[i] != null && _rhythmPairs[i].PairId == pairId)
                {
                    return _rhythmPairs[i];
                }
            }

            return null;
        }

        public int GetScaledDamage(int baseDamage, bool clampToUltCap = false)
        {
            if (baseDamage <= 0)
            {
                return 0;
            }

            int scaled = Mathf.Max(1, Mathf.RoundToInt(baseDamage * _damageScale));
            return clampToUltCap ? Mathf.Min(scaled, _ultMaxSingleHitDamage) : scaled;
        }

        public int GetScaledDamage(Phase2SkillConfig skill, bool useSecondaryDamage = false)
        {
            if (skill == null)
            {
                return 0;
            }

            int baseDmg = useSecondaryDamage ? skill.SecondaryDamage : skill.Damage;
            return GetScaledDamage(baseDmg, clampToUltCap: skill.SkillId == DeathPhase2SkillId.P2_ULT_EclipseJudgement);
        }

        public float GetStageSpeedMultiplier(DeathPhase2Stage stage) =>
            stage == DeathPhase2Stage.Stage2B ? _stage2BSpeedMultiplier : _stage2ASpeedMultiplier;

        public int GetMaxActiveStormShards(DeathPhase2Stage stage) =>
            stage == DeathPhase2Stage.Stage2B ? _maxActiveStormShards2B : _maxActiveStormShards2A;

        private void OnValidate()
        {
            _maxHealth = Mathf.Max(1, _maxHealth);
            _damageScale = Mathf.Max(0.01f, _damageScale);
            _invulnerabilityAfterHit = Mathf.Max(0f, _invulnerabilityAfterHit);
            _stage2BHpThresholdRatio = Mathf.Clamp(_stage2BHpThresholdRatio, 0.05f, 0.95f);

            _betweenPhaseFlaskRefill = Mathf.Max(0, _betweenPhaseFlaskRefill);
            _betweenPhaseHealRatio = Mathf.Clamp01(_betweenPhaseHealRatio);

            _stage2ASpeedMultiplier = Mathf.Max(0.1f, _stage2ASpeedMultiplier);
            _stage2BSpeedMultiplier = Mathf.Max(0.1f, _stage2BSpeedMultiplier);
            _stage2AAiLockRange.x = Mathf.Max(0.05f, _stage2AAiLockRange.x);
            _stage2AAiLockRange.y = Mathf.Max(_stage2AAiLockRange.x, _stage2AAiLockRange.y);
            _stage2BAiLockRange.x = Mathf.Max(0.05f, _stage2BAiLockRange.x);
            _stage2BAiLockRange.y = Mathf.Max(_stage2BAiLockRange.x, _stage2BAiLockRange.y);

            _overdriveScreamSeconds = Mathf.Max(0.1f, _overdriveScreamSeconds);
            _overdriveDamageReductionRatio = Mathf.Clamp(_overdriveDamageReductionRatio, 0f, 0.9f);
            _overdrivePushbackUnits = Mathf.Max(0f, _overdrivePushbackUnits);
            _overdriveStormChargeBonus = Mathf.Max(0, _overdriveStormChargeBonus);

            _baseStunResist = Mathf.Clamp01(_baseStunResist);
            _diminishingStartHit = Mathf.Max(1, _diminishingStartHit);
            _diminishingImmuneHit = Mathf.Max(_diminishingStartHit + 1, _diminishingImmuneHit);
            _diminishingWindowSeconds = Mathf.Max(0.1f, _diminishingWindowSeconds);
            _airStompInterruptStaggerSeconds = Mathf.Max(0f, _airStompInterruptStaggerSeconds);

            _stormChargeRequiredForUlt = Mathf.Max(1, _stormChargeRequiredForUlt);
            _maxActiveStormShards2A = Mathf.Max(1, _maxActiveStormShards2A);
            _maxActiveStormShards2B = Mathf.Max(1, _maxActiveStormShards2B);
            _stormShardRadiusUnits = Mathf.Max(0.1f, _stormShardRadiusUnits);
            _stormShardLifetimeSeconds = Mathf.Max(0.5f, _stormShardLifetimeSeconds);
            _stormShardArcRangeUnits = Mathf.Max(0.5f, _stormShardArcRangeUnits);
            _stormShardArcDamage = Mathf.Max(1, _stormShardArcDamage);
            _stormShardArcTelegraphSeconds = Mathf.Max(0.10f, _stormShardArcTelegraphSeconds);

            _comboChainChanceStage2A = Mathf.Clamp01(_comboChainChanceStage2A);
            _comboExtend3rdChanceStage2A = Mathf.Clamp01(_comboExtend3rdChanceStage2A);
            _rhythmPairChanceStage2B = Mathf.Clamp01(_rhythmPairChanceStage2B);
            _comboOverdriveExtendChanceStage2B = Mathf.Clamp01(_comboOverdriveExtendChanceStage2B);
            _rhythmPairBreathGapSeconds = Mathf.Max(0.12f, _rhythmPairBreathGapSeconds);
            _diveComboBreathGapSeconds = Mathf.Max(0.12f, _diveComboBreathGapSeconds);
            _exhaustionLockMinSeconds = Mathf.Max(0.10f, _exhaustionLockMinSeconds);
            _exhaustionLockMaxSeconds = Mathf.Max(_exhaustionLockMinSeconds, _exhaustionLockMaxSeconds);
            _overheatDurationSeconds = Mathf.Max(0.25f, _overheatDurationSeconds);
            _overheatDamageMultiplier = Mathf.Max(1f, _overheatDamageMultiplier);
            _ultMaxSingleHitDamage = Mathf.Max(1, _ultMaxSingleHitDamage);
            _ultDamageReductionRatio = Mathf.Clamp(_ultDamageReductionRatio, 0f, 0.9f);
            _ultCombatOrthoMultiplier = Mathf.Max(1f, _ultCombatOrthoMultiplier);

            _guillotineFinalLockSeconds = Mathf.Max(0.05f, _guillotineFinalLockSeconds);
            _guillotineStage2BBoltTelegraphSeconds = Mathf.Max(0.15f, _guillotineStage2BBoltTelegraphSeconds);
            _spireLatticeSafeGapUnits = Mathf.Max(1.5f, _spireLatticeSafeGapUnits);
            _spireLatticeStage2BWaveBStaggerSeconds = Mathf.Max(0.15f, _spireLatticeStage2BWaveBStaggerSeconds);
            _blinkReapStage2BFollowUpBreathSeconds = Mathf.Max(0.10f, _blinkReapStage2BFollowUpBreathSeconds);
            _blinkReapStage2BFollowUpTelegraphSeconds = Mathf.Max(0.10f, _blinkReapStage2BFollowUpTelegraphSeconds);
            _blinkReapStage2BChainPunishSeconds = Mathf.Max(0.15f, _blinkReapStage2BChainPunishSeconds);
            _voltaicLanceFinalLockSeconds = Mathf.Max(0.05f, _voltaicLanceFinalLockSeconds);
            _ultBeat1TelegraphSeconds = Mathf.Max(0.20f, _ultBeat1TelegraphSeconds);
            _ultBeat1SafeLaneUnits = Mathf.Max(1.5f, _ultBeat1SafeLaneUnits);
            _ultBeat2TelegraphSeconds = Mathf.Max(0.20f, _ultBeat2TelegraphSeconds);
            _ultBeat3TelegraphSeconds = Mathf.Max(0.20f, _ultBeat3TelegraphSeconds);

            if (_rhythmPairs != null)
            {
                for (int i = 0; i < _rhythmPairs.Length; i++)
                {
                    _rhythmPairs[i]?.ClampForValidate();
                }
            }
        }

        private static RhythmPairEntry[] CreateDefaultRhythmPairs()
        {
            return new[]
            {
                new RhythmPairEntry(
                    RhythmPairId.SpireToLance,
                    DeathPhase2SkillId.P2_02_SpireLattice,
                    DeathPhase2SkillId.P2_05_VoltaicLance,
                    breathGapSeconds: 0.22f,
                    selectionWeight: 1),
                new RhythmPairEntry(
                    RhythmPairId.CrossToBlink,
                    DeathPhase2SkillId.P2_04_CrossRend,
                    DeathPhase2SkillId.P2_03_BlinkReap,
                    breathGapSeconds: 0.22f,
                    selectionWeight: 1),
                new RhythmPairEntry(
                    RhythmPairId.BlinkToGuillotine,
                    DeathPhase2SkillId.P2_03_BlinkReap,
                    DeathPhase2SkillId.P2_01_GuillotineDive,
                    breathGapSeconds: 0.24f,
                    selectionWeight: 1)
            };
        }
    }
}
