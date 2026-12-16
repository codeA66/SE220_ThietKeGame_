using System;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Read-only perception frame consumed by <see cref="DeathPhase2AiDirector.ChooseNextDecision"/>.
    /// Value type by design to guarantee 0 B/tick GC allocations.
    /// </summary>
    public readonly struct AiPerceptionSnapshot
    {
        public readonly float CurrentTime;
        public readonly Vector2 BossPosition;
        public readonly Vector2 HeroPosition;
        public readonly float ArenaLeftX;
        public readonly float ArenaRightX;
        public readonly float BossHpRatio;
        public readonly int StormCharge;
        public readonly DeathPhase2Stage Stage;
        public readonly bool HasSuperArmor;
        public readonly bool IsCinematicActive;
        public readonly bool IsChargingSkill;
        public readonly int ActiveStormShardCount;
        public readonly float[] SkillReadyAt;

        public AiPerceptionSnapshot(
            float currentTime,
            Vector2 bossPosition,
            Vector2 heroPosition,
            float arenaLeftX,
            float arenaRightX,
            float bossHpRatio,
            int stormCharge,
            DeathPhase2Stage stage,
            bool hasSuperArmor = false,
            bool isCinematicActive = false,
            bool isChargingSkill = false,
            int activeStormShardCount = 0,
            float[] skillReadyAt = null)
        {
            CurrentTime = currentTime;
            BossPosition = bossPosition;
            HeroPosition = heroPosition;
            ArenaLeftX = arenaLeftX;
            ArenaRightX = arenaRightX;
            BossHpRatio = bossHpRatio;
            StormCharge = stormCharge;
            Stage = stage;
            HasSuperArmor = hasSuperArmor;
            IsCinematicActive = isCinematicActive;
            IsChargingSkill = isChargingSkill;
            ActiveStormShardCount = activeStormShardCount;
            SkillReadyAt = skillReadyAt;
        }
    }

    /// <summary>
    /// Output decision produced by <see cref="DeathPhase2AiDirector"/> for the Phase 2 FSM.
    /// </summary>
    public readonly struct AiDecision
    {
        public readonly DeathPhase2Action Action;
        public readonly DeathPhase2SkillId SkillId;
        public readonly RhythmPairId RhythmPair;
        public readonly bool IsRhythmPairFirst;
        public readonly bool IsRhythmPairFollowUp;
        public readonly bool GrantsFollowUpSuperArmor;
        public readonly float RequiredBreathGapSeconds;
        public readonly float PostActionExhaustionLockSeconds;
        public readonly bool ConsumesStormChargeForUlt;
        public readonly bool ShouldTriggerOverdriveScream;

        public AiDecision(
            DeathPhase2Action action,
            DeathPhase2SkillId skillId,
            RhythmPairId rhythmPair = RhythmPairId.None,
            bool isRhythmPairFirst = false,
            bool isRhythmPairFollowUp = false,
            bool grantsFollowUpSuperArmor = false,
            float requiredBreathGapSeconds = 0f,
            float postActionExhaustionLockSeconds = 0f,
            bool consumesStormChargeForUlt = false,
            bool shouldTriggerOverdriveScream = false)
        {
            Action = action;
            SkillId = skillId;
            RhythmPair = rhythmPair;
            IsRhythmPairFirst = isRhythmPairFirst;
            IsRhythmPairFollowUp = isRhythmPairFollowUp;
            GrantsFollowUpSuperArmor = grantsFollowUpSuperArmor;
            RequiredBreathGapSeconds = requiredBreathGapSeconds;
            PostActionExhaustionLockSeconds = postActionExhaustionLockSeconds;
            ConsumesStormChargeForUlt = consumesStormChargeForUlt;
            ShouldTriggerOverdriveScream = shouldTriggerOverdriveScream;
        }

        public static AiDecision CreateOverdriveScream()
        {
            return new AiDecision(
                DeathPhase2Action.None,
                DeathPhase2SkillId.P2_01_GuillotineDive,
                shouldTriggerOverdriveScream: true);
        }
    }

    /// <summary>
    /// Deterministic, zero-allocation AI Director for Boss Death Phase 2.
    /// Handles Stage 2B Overdrive escalation, Storm Charge P2_ULT priority, range band gating,
    /// corner-escape weight boosting, 5-action anti-repeat decay, Stage 2A 2-3 hit combos,
    /// Stage 2B 2-4 hit relentless overdrive sequences, and 10s Stun Diminishing Returns
    /// without modifying BossDeathData assets or cloning heap buffers.
    /// </summary>
    public sealed class DeathPhase2AiDirector
    {
        public const float CloseRangeMaxUnits = 4.5f;
        public const float MidRangeMaxUnits = 10.5f;
        public const float CornerGuardMarginUnits = 2.0f;
        public const float CornerGuardMultiplier = 1.5f;
        public const float SecondRecentWeightDecay = 0.25f;
        public const float OutOfBandFallbackMultiplier = 0.5f;
        public const float MinSafeRhythmBreathGapSeconds = 0.22f;
        private const float Stage2BStandard3rdHitChance = 0.30f;
        private const float Stage2BOverdrive4thHitChance = 0.50f;
        private const int RecentHistoryCapacity = 5;
        private const int MaxSlidingWindowRepeats = 2;
        private const int MaxComboLength = 4;

        private struct Candidate
        {
            public DeathPhase2SkillId SkillId;
            public DeathPhase2Action Action;
            public float Weight;
        }

        private readonly struct OverdriveComboTemplate
        {
            public readonly DeathPhase2SkillId First;
            public readonly DeathPhase2SkillId Second;
            public readonly DeathPhase2SkillId Third;

            public OverdriveComboTemplate(
                DeathPhase2SkillId first,
                DeathPhase2SkillId second,
                DeathPhase2SkillId third)
            {
                First = first;
                Second = second;
                Third = third;
            }
        }

        private static readonly DeathPhase2SkillId[] ActiveSkillIds =
        {
            DeathPhase2SkillId.P2_01_GuillotineDive,
            DeathPhase2SkillId.P2_02_SpireLattice,
            DeathPhase2SkillId.P2_03_BlinkReap,
            DeathPhase2SkillId.P2_04_CrossRend,
            DeathPhase2SkillId.P2_05_VoltaicLance
        };

        private static readonly OverdriveComboTemplate[] Stage2BOverdriveTemplates =
        {
            new OverdriveComboTemplate(
                DeathPhase2SkillId.P2_03_BlinkReap,
                DeathPhase2SkillId.P2_05_VoltaicLance,
                DeathPhase2SkillId.P2_01_GuillotineDive),
            new OverdriveComboTemplate(
                DeathPhase2SkillId.P2_04_CrossRend,
                DeathPhase2SkillId.P2_02_SpireLattice,
                DeathPhase2SkillId.P2_03_BlinkReap),
            new OverdriveComboTemplate(
                DeathPhase2SkillId.P2_01_GuillotineDive,
                DeathPhase2SkillId.P2_03_BlinkReap,
                DeathPhase2SkillId.P2_04_CrossRend)
        };

        private readonly BossDeathPhase2Data _data;
        private readonly IGameRandom _rng;
        private readonly Candidate[] _candidates = new Candidate[8];
        private readonly DeathPhase2SkillId[] _recentHistory = new DeathPhase2SkillId[RecentHistoryCapacity];
        private readonly BossDeathPhase2Data.RhythmPairEntry[] _eligiblePairs = new BossDeathPhase2Data.RhythmPairEntry[4];
        private readonly int[] _eligibleTemplateIndices = new int[4];
        private readonly DeathPhase2SkillId[] _pendingComboQueue = new DeathPhase2SkillId[MaxComboLength];
        private readonly DeathPhase2SkillId[] _comboDraft = new DeathPhase2SkillId[MaxComboLength];

        private int _recentCount;
        private bool _stage2BEntered;
        private bool _hasPendingFollowUp;
        private DeathPhase2SkillId _pendingFollowUpSkill;
        private RhythmPairId _activeRhythmPair;
        private float _pendingBreathGapSeconds;
        private int _pendingQueueHead;
        private int _pendingQueueCount;
        private int _activeComboTotalHits;
        private int _activeComboStepIndex;
        private bool _lastTurnWasRhythmPair;
        private bool _lastTurnWasHeavyCombo;
        private int _stunHitCount;
        private float _stunWindowExpiresAt = float.NegativeInfinity;

        public DeathPhase2AiDirector(BossDeathPhase2Data data, IGameRandom rng = null)
        {
            _data = data ?? throw new ArgumentNullException(nameof(data));
            _rng = rng ?? new UnityGameRandom();
        }

        public bool Stage2BEntered => _stage2BEntered;
        public bool HasPendingFollowUp => _hasPendingFollowUp;
        public DeathPhase2SkillId PendingFollowUpSkill => _pendingFollowUpSkill;
        public RhythmPairId ActiveRhythmPair => _activeRhythmPair;
        public bool LastTurnWasRhythmPair => _lastTurnWasRhythmPair;
        public int PendingComboRemainingCount => _pendingQueueCount;
        public int ActiveComboLength => _activeComboTotalHits;
        public int ActiveComboStepIndex => _activeComboStepIndex;
        public int RecentHistoryCount => _recentCount;
        public int StunHitCount => _stunHitCount;
        public float StunWindowExpiresAt => _stunWindowExpiresAt;

        public void SetStage2BEntered(bool entered)
        {
            _stage2BEntered = entered;
        }

        public void ClearPendingFollowUp()
        {
            _hasPendingFollowUp = false;
            _pendingFollowUpSkill = DeathPhase2SkillId.P2_01_GuillotineDive;
            _activeRhythmPair = RhythmPairId.None;
            _pendingBreathGapSeconds = 0f;
            _pendingQueueHead = 0;
            _pendingQueueCount = 0;
            _activeComboTotalHits = 0;
            _activeComboStepIndex = 0;
        }

        public void Reset()
        {
            _recentCount = 0;
            _stage2BEntered = false;
            _lastTurnWasRhythmPair = false;
            _lastTurnWasHeavyCombo = false;
            _stunHitCount = 0;
            _stunWindowExpiresAt = float.NegativeInfinity;
            ClearPendingFollowUp();
        }

        public float SampleSoloAiLockSeconds(DeathPhase2Stage stage)
        {
            Vector2 range = stage == DeathPhase2Stage.Stage2B ? _data.Stage2BAiLockRange : _data.Stage2AAiLockRange;
            float min = Mathf.Min(range.x, range.y);
            float max = Mathf.Max(range.x, range.y);
            return Mathf.Clamp(_rng.Range(min, max), min, max);
        }

        public AiDecision ChooseNextDecision(in AiPerceptionSnapshot snap)
        {
            // 1. Stage 2B escalation gate: fires strictly once when dropping to/below threshold and idle/unblocked
            if (!_stage2BEntered &&
                snap.Stage == DeathPhase2Stage.Stage2A &&
                snap.BossHpRatio <= _data.Stage2BHpThresholdRatio &&
                !snap.IsChargingSkill &&
                !snap.IsCinematicActive)
            {
                _stage2BEntered = true;
                ClearPendingFollowUp();
                return AiDecision.CreateOverdriveScream();
            }

            if (snap.Stage == DeathPhase2Stage.Stage2B)
            {
                _stage2BEntered = true;
            }

            // 2. Queued multi-hit combo follow-up (Stage 2A 2-3 hits, Stage 2B 2-4 hits;
            //    0.22s / 0.24s Dive breath between hits; brief [0.20, 0.30]s recovery breath ONLY after 3+ hits)
            if (_hasPendingFollowUp && _pendingQueueCount > 0)
            {
                DeathPhase2SkillId followUpSkill = _pendingComboQueue[_pendingQueueHead];
                _pendingQueueHead++;
                _pendingQueueCount--;
                _activeComboStepIndex++;

                bool needsReplacement =
                    (_recentCount > 0 && followUpSkill == _recentHistory[0]) ||
                    (!IsSkillReady(in snap, followUpSkill) && CountReadyActiveSkills(in snap) > 0);
                if (needsReplacement)
                {
                    float dist = Vector2.Distance(snap.BossPosition, snap.HeroPosition);
                    bool pinned = IsCornerPinned(in snap);
                    if (TryPickReplacementFollowUp(in snap, dist, pinned, out DeathPhase2SkillId replacement))
                    {
                        followUpSkill = replacement;
                    }
                    else if (_recentCount > 0 && followUpSkill == _recentHistory[0])
                    {
                        followUpSkill = PickAnyDistinctSkill(_recentHistory[0]);
                    }
                }

                RhythmPairId pairId = _activeRhythmPair;
                BossDeathPhase2Data.Phase2SkillConfig followConfig = _data.GetSkill(followUpSkill);
                DeathPhase2Action followAction = followConfig != null ? followConfig.Action : DeathPhase2Action.GuillotineDive;

                if (_pendingQueueCount > 0)
                {
                    DeathPhase2SkillId nextQueuedSkill = _pendingComboQueue[_pendingQueueHead];
                    float nextBreathGap = ComputeComboBreathGap(nextQueuedSkill, pairBreathOverride: 0f);
                    _hasPendingFollowUp = true;
                    _pendingFollowUpSkill = nextQueuedSkill;
                    _pendingBreathGapSeconds = nextBreathGap;
                    RecordRecentSkill(followUpSkill);

                    return new AiDecision(
                        action: followAction,
                        skillId: followUpSkill,
                        rhythmPair: pairId,
                        isRhythmPairFirst: true,
                        isRhythmPairFollowUp: true,
                        grantsFollowUpSuperArmor: true,
                        requiredBreathGapSeconds: nextBreathGap,
                        postActionExhaustionLockSeconds: 0f);
                }

                int completedComboHits = _activeComboTotalHits;
                float incomingBreathGap = Mathf.Max(MinSafeRhythmBreathGapSeconds, _pendingBreathGapSeconds);
                float exhaustionLock = 0f;
                if (completedComboHits >= 3)
                {
                    float exhaustionMin = _data.ExhaustionLockMinSeconds;
                    float exhaustionMax = Mathf.Max(exhaustionMin, _data.ExhaustionLockMaxSeconds);
                    exhaustionLock = Mathf.Clamp(_rng.Range(exhaustionMin, exhaustionMax), exhaustionMin, exhaustionMax);
                }

                ClearPendingFollowUp();
                _lastTurnWasRhythmPair = true;
                _lastTurnWasHeavyCombo = completedComboHits >= 3;
                RecordRecentSkill(followUpSkill);

                return new AiDecision(
                    action: followAction,
                    skillId: followUpSkill,
                    rhythmPair: pairId,
                    isRhythmPairFirst: false,
                    isRhythmPairFollowUp: true,
                    grantsFollowUpSuperArmor: true,
                    requiredBreathGapSeconds: incomingBreathGap,
                    postActionExhaustionLockSeconds: exhaustionLock);
            }

            // 3. Storm Charge Eclipse Judgement priority
            if (snap.StormCharge >= _data.StormChargeRequiredForUlt &&
                IsSkillReady(snap, DeathPhase2SkillId.P2_ULT_EclipseJudgement))
            {
                BossDeathPhase2Data.Phase2SkillConfig ult = _data.EclipseJudgement;
                _lastTurnWasRhythmPair = false;
                _lastTurnWasHeavyCombo = false;
                return new AiDecision(
                    action: ult != null ? ult.Action : DeathPhase2Action.EclipseJudgement,
                    skillId: DeathPhase2SkillId.P2_ULT_EclipseJudgement,
                    postActionExhaustionLockSeconds: ult != null ? ult.GetPunishLockSeconds(snap.Stage) : _data.OverheatDurationSeconds,
                    consumesStormChargeForUlt: true);
            }

            int readyActiveCount = CountReadyActiveSkills(in snap);
            float distanceToHero = Vector2.Distance(snap.BossPosition, snap.HeroPosition);
            bool isStage2B = snap.Stage == DeathPhase2Stage.Stage2B || _stage2BEntered;

            // 4. Relentless multi-hit combo scheduler across BOTH Stage 2A (55% 2-hit, 20% 3rd finisher)
            //    and Stage 2B (75% 2-3 hit combos, 40% 3-4 hit overdrive sequences)
            if (TryScheduleComboChain(in snap, distanceToHero, readyActiveCount, isStage2B, out AiDecision comboFirstDecision))
            {
                return comboFirstDecision;
            }

            // 5. Solo active skill selection with range bands, corner guard, and 5-action anti-repeat
            _lastTurnWasRhythmPair = false;
            _lastTurnWasHeavyCombo = false;
            return SelectSoloActiveSkill(in snap, distanceToHero, readyActiveCount);
        }

        /// <summary>
        /// Evaluates incoming stun with Boss Death 10s Diminishing Returns: 1.0x -> 0.5x -> 0.0x.
        /// A 3rd+ hit returns 0.0 WITHOUT resetting the 10.0s window expiration timestamp.
        /// An Air Stomp interrupt during a non-Super-Armor charge cancels any queued Rhythm Pair follow-up.
        /// </summary>
        public float EvaluateStunDuration(
            float rawStunSeconds,
            float currentTime,
            bool hasSuperArmor,
            bool isCinematicActive,
            bool isAirStompInterruptOnNonSuperArmorCharge = false)
        {
            if (rawStunSeconds <= 0f || hasSuperArmor || isCinematicActive)
            {
                return 0f;
            }

            if (_stunHitCount > 0 && currentTime >= _stunWindowExpiresAt)
            {
                _stunHitCount = 0;
            }

            _stunHitCount++;
            if (_stunHitCount == 1)
            {
                _stunWindowExpiresAt = currentTime + _data.DiminishingWindowSeconds;
            }

            if (_stunHitCount >= _data.DiminishingImmuneHit)
            {
                return 0f;
            }

            float diminishingFactor = _stunHitCount <= _data.DiminishingStartHit ? 1f : 0.5f;
            if (isAirStompInterruptOnNonSuperArmorCharge)
            {
                ClearPendingFollowUp();
                return Mathf.Max(0f, _data.AirStompInterruptStaggerSeconds) * diminishingFactor;
            }

            return Mathf.Max(0f, rawStunSeconds * (1f - Mathf.Clamp01(_data.BaseStunResist)) * diminishingFactor);
        }

        private bool TryScheduleComboChain(
            in AiPerceptionSnapshot snap,
            float distanceToHero,
            int readyActiveCount,
            bool isStage2B,
            out AiDecision firstDecision)
        {
            firstDecision = default;
            if (readyActiveCount < 2)
            {
                return false;
            }

            if (isStage2B)
            {
                if (_lastTurnWasHeavyCombo || _rng.NextFloat01() >= _data.RhythmPairChanceStage2B)
                {
                    return false;
                }
            }
            else
            {
                if (_lastTurnWasRhythmPair || _rng.NextFloat01() >= _data.ComboChainChanceStage2A)
                {
                    return false;
                }
            }

            bool cornerPinned = IsCornerPinned(in snap);
            int draftCount = 0;
            RhythmPairId pairId = RhythmPairId.None;
            float pairBreathOverride = 0f;

            if (!isStage2B)
            {
                // Stage 2A (>45% HP): 55% 2-hit combo, 20% chance to extend to a 3rd finisher when off CD
                bool extendThird = readyActiveCount >= 3 && _rng.NextFloat01() < _data.ComboExtend3rdChanceStage2A;
                if (!TryPickWeightedComboSkill(in snap, distanceToHero, cornerPinned, draftCount: 0, out _comboDraft[0]))
                {
                    return false;
                }

                draftCount = 1;
                if (TryFindCanonicalFollowUp(in snap, _comboDraft[0], out DeathPhase2SkillId canonicalFollow, out RhythmPairId matchedPair, out float matchedBreath))
                {
                    _comboDraft[1] = canonicalFollow;
                    pairId = matchedPair;
                    pairBreathOverride = matchedBreath;
                    draftCount = 2;
                }
                else if (TryPickWeightedComboSkill(in snap, distanceToHero, cornerPinned, draftCount: 1, out _comboDraft[1]))
                {
                    draftCount = 2;
                }

                if (draftCount < 2)
                {
                    return false;
                }

                if (extendThird &&
                    TryPickWeightedComboSkill(in snap, distanceToHero, cornerPinned, draftCount: 2, out _comboDraft[2]))
                {
                    draftCount = 3;
                }
            }
            else
            {
                // Stage 2B (<=45% HP): 75% 2-3 hit combos, 40% push into 3-4 hit overdrive sequences
                bool isOverdriveSequence = readyActiveCount >= 3 && _rng.NextFloat01() < _data.ComboOverdriveExtendChanceStage2B;

                if (isOverdriveSequence)
                {
                    if (TrySelectStage2BOverdriveTemplate(in snap, distanceToHero, readyActiveCount, cornerPinned, out int templateIdx))
                    {
                        OverdriveComboTemplate tpl = Stage2BOverdriveTemplates[templateIdx];
                        _comboDraft[0] = tpl.First;
                        _comboDraft[1] = tpl.Second;
                        _comboDraft[2] = tpl.Third;
                        draftCount = 3;
                        pairId = MatchCanonicalPairId(_comboDraft[0], _comboDraft[1], out pairBreathOverride);
                    }
                    else
                    {
                        draftCount = BuildBaseTwoHitCombo(in snap, distanceToHero, readyActiveCount, cornerPinned, out pairId, out pairBreathOverride);
                        if (draftCount == 2 &&
                            TryPickWeightedComboSkill(in snap, distanceToHero, cornerPinned, draftCount: 2, out _comboDraft[2]))
                        {
                            draftCount = 3;
                        }
                    }

                    if (draftCount == 3 &&
                        readyActiveCount >= 4 &&
                        _rng.NextFloat01() < Stage2BOverdrive4thHitChance &&
                        TryPickWeightedComboSkill(in snap, distanceToHero, cornerPinned, draftCount: 3, out _comboDraft[3]))
                    {
                        draftCount = 4;
                    }
                }
                else
                {
                    draftCount = BuildBaseTwoHitCombo(in snap, distanceToHero, readyActiveCount, cornerPinned, out pairId, out pairBreathOverride);
                    if (draftCount == 2 &&
                        readyActiveCount >= 3 &&
                        _rng.NextFloat01() < Stage2BStandard3rdHitChance &&
                        TryPickWeightedComboSkill(in snap, distanceToHero, cornerPinned, draftCount: 2, out _comboDraft[2]))
                    {
                        draftCount = 3;
                    }
                }
            }

            if (draftCount < 2)
            {
                return false;
            }

            BossDeathPhase2Data.Phase2SkillConfig firstCfg = _data.GetSkill(_comboDraft[0]);
            if (firstCfg == null)
            {
                return false;
            }

            int followCount = draftCount - 1;
            for (int i = 0; i < followCount; i++)
            {
                _pendingComboQueue[i] = _comboDraft[i + 1];
            }

            float firstBreathGap = ComputeComboBreathGap(_comboDraft[1], pairBreathOverride);
            _pendingQueueHead = 0;
            _pendingQueueCount = followCount;
            _activeComboTotalHits = draftCount;
            _activeComboStepIndex = 0;
            _hasPendingFollowUp = true;
            _pendingFollowUpSkill = _pendingComboQueue[0];
            _activeRhythmPair = pairId;
            _pendingBreathGapSeconds = firstBreathGap;
            RecordRecentSkill(_comboDraft[0]);

            firstDecision = new AiDecision(
                action: firstCfg.Action,
                skillId: _comboDraft[0],
                rhythmPair: pairId,
                isRhythmPairFirst: true,
                isRhythmPairFollowUp: false,
                grantsFollowUpSuperArmor: false,
                requiredBreathGapSeconds: firstBreathGap,
                postActionExhaustionLockSeconds: 0f);
            return true;
        }

        private int BuildBaseTwoHitCombo(
            in AiPerceptionSnapshot snap,
            float distanceToHero,
            int readyActiveCount,
            bool cornerPinned,
            out RhythmPairId pairId,
            out float pairBreathOverride)
        {
            pairId = RhythmPairId.None;
            pairBreathOverride = 0f;

            BossDeathPhase2Data.RhythmPairEntry selectedPair = TrySelectRhythmPair(in snap, distanceToHero, readyActiveCount);
            if (selectedPair != null)
            {
                _comboDraft[0] = selectedPair.FirstSkill;
                _comboDraft[1] = selectedPair.FollowUpSkill;
                pairId = selectedPair.PairId;
                pairBreathOverride = selectedPair.BreathGapSeconds;
                return 2;
            }

            if (!TryPickWeightedComboSkill(in snap, distanceToHero, cornerPinned, draftCount: 0, out _comboDraft[0]))
            {
                return 0;
            }

            if (!TryPickWeightedComboSkill(in snap, distanceToHero, cornerPinned, draftCount: 1, out _comboDraft[1]))
            {
                return 0;
            }

            pairId = MatchCanonicalPairId(_comboDraft[0], _comboDraft[1], out pairBreathOverride);
            return 2;
        }

        private bool TrySelectStage2BOverdriveTemplate(
            in AiPerceptionSnapshot snap,
            float distanceToHero,
            int readyActiveCount,
            bool cornerPinned,
            out int chosenIndex)
        {
            chosenIndex = -1;
            if (readyActiveCount < 3)
            {
                return false;
            }

            for (int pass = 0; pass < 2; pass++)
            {
                bool requireInRange = pass == 0;
                int eligibleCount = 0;
                float totalWeight = 0f;

                for (int i = 0; i < Stage2BOverdriveTemplates.Length && eligibleCount < _eligibleTemplateIndices.Length; i++)
                {
                    OverdriveComboTemplate tpl = Stage2BOverdriveTemplates[i];
                    if (!IsSkillReady(in snap, tpl.First) ||
                        !IsSkillReady(in snap, tpl.Second) ||
                        !IsSkillReady(in snap, tpl.Third))
                    {
                        continue;
                    }

                    if (_recentCount > 0 && tpl.First == _recentHistory[0])
                    {
                        continue;
                    }

                    BossDeathPhase2Data.Phase2SkillConfig firstCfg = _data.GetSkill(tpl.First);
                    if (firstCfg == null)
                    {
                        continue;
                    }

                    bool inRange = distanceToHero >= firstCfg.MinRangeUnits && distanceToHero <= firstCfg.MaxRangeUnits;
                    if (requireInRange && !inRange)
                    {
                        continue;
                    }

                    float weight = Mathf.Max(1f, firstCfg.SelectionWeight) * GetRangeBandAffinityMultiplier(tpl.First, distanceToHero);
                    if (cornerPinned &&
                        (tpl.First == DeathPhase2SkillId.P2_01_GuillotineDive || tpl.First == DeathPhase2SkillId.P2_03_BlinkReap))
                    {
                        weight *= CornerGuardMultiplier;
                    }

                    _eligibleTemplateIndices[eligibleCount++] = i;
                    totalWeight += weight;
                }

                if (eligibleCount == 0 || totalWeight <= 0f)
                {
                    continue;
                }

                float roll = _rng.NextFloat01() * totalWeight;
                float accum = 0f;
                for (int i = 0; i < eligibleCount; i++)
                {
                    int idx = _eligibleTemplateIndices[i];
                    OverdriveComboTemplate tpl = Stage2BOverdriveTemplates[idx];
                    BossDeathPhase2Data.Phase2SkillConfig firstCfg = _data.GetSkill(tpl.First);
                    float weight = Mathf.Max(1f, firstCfg.SelectionWeight) * GetRangeBandAffinityMultiplier(tpl.First, distanceToHero);
                    if (cornerPinned &&
                        (tpl.First == DeathPhase2SkillId.P2_01_GuillotineDive || tpl.First == DeathPhase2SkillId.P2_03_BlinkReap))
                    {
                        weight *= CornerGuardMultiplier;
                    }

                    accum += weight;
                    chosenIndex = idx;
                    if (roll < accum || i == eligibleCount - 1)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private bool TryFindCanonicalFollowUp(
            in AiPerceptionSnapshot snap,
            DeathPhase2SkillId firstSkill,
            out DeathPhase2SkillId followUpSkill,
            out RhythmPairId pairId,
            out float breathGap)
        {
            followUpSkill = DeathPhase2SkillId.P2_01_GuillotineDive;
            pairId = RhythmPairId.None;
            breathGap = 0f;

            var pairs = _data.RhythmPairs;
            for (int i = 0; i < pairs.Count; i++)
            {
                BossDeathPhase2Data.RhythmPairEntry entry = pairs[i];
                if (entry == null ||
                    entry.PairId == RhythmPairId.None ||
                    entry.SelectionWeight <= 0 ||
                    entry.FirstSkill != firstSkill ||
                    entry.FollowUpSkill == firstSkill)
                {
                    continue;
                }

                if (!IsSkillReady(in snap, entry.FollowUpSkill))
                {
                    continue;
                }

                followUpSkill = entry.FollowUpSkill;
                pairId = entry.PairId;
                breathGap = entry.BreathGapSeconds;
                return true;
            }

            return false;
        }

        private RhythmPairId MatchCanonicalPairId(
            DeathPhase2SkillId firstSkill,
            DeathPhase2SkillId secondSkill,
            out float breathGap)
        {
            breathGap = 0f;
            var pairs = _data.RhythmPairs;
            for (int i = 0; i < pairs.Count; i++)
            {
                BossDeathPhase2Data.RhythmPairEntry entry = pairs[i];
                if (entry != null &&
                    entry.PairId != RhythmPairId.None &&
                    entry.FirstSkill == firstSkill &&
                    entry.FollowUpSkill == secondSkill)
                {
                    breathGap = entry.BreathGapSeconds;
                    return entry.PairId;
                }
            }

            return RhythmPairId.None;
        }

        private bool TryPickWeightedComboSkill(
            in AiPerceptionSnapshot snap,
            float distanceToHero,
            bool cornerPinned,
            int draftCount,
            out DeathPhase2SkillId chosenSkill)
        {
            chosenSkill = DeathPhase2SkillId.P2_01_GuillotineDive;
            int readyActiveCount = CountReadyActiveSkills(in snap);
            if (readyActiveCount <= draftCount)
            {
                return false;
            }

            for (int pass = 0; pass < 3; pass++)
            {
                bool inBandOnly = pass == 0;
                bool enforceWindowCap = pass < 2;
                int count = 0;
                float totalWeight = 0f;

                for (int i = 0; i < ActiveSkillIds.Length; i++)
                {
                    DeathPhase2SkillId skillId = ActiveSkillIds[i];
                    if (!IsSkillReady(in snap, skillId) || IsSkillInComboDraft(skillId, draftCount))
                    {
                        continue;
                    }

                    if (draftCount == 0 && _recentCount > 0 && skillId == _recentHistory[0])
                    {
                        continue;
                    }

                    if (draftCount == 0 && enforceWindowCap && readyActiveCount >= 2 && CountInRecentHistory(skillId) >= MaxSlidingWindowRepeats)
                    {
                        continue;
                    }

                    BossDeathPhase2Data.Phase2SkillConfig cfg = _data.GetSkill(skillId);
                    if (cfg == null || cfg.SelectionWeight <= 0)
                    {
                        continue;
                    }

                    bool inRange = distanceToHero >= cfg.MinRangeUnits && distanceToHero <= cfg.MaxRangeUnits;
                    if (inBandOnly && !inRange)
                    {
                        continue;
                    }

                    float weight = cfg.SelectionWeight;
                    weight *= (!inBandOnly && !inRange)
                        ? OutOfBandFallbackMultiplier
                        : GetRangeBandAffinityMultiplier(skillId, distanceToHero);

                    if (cornerPinned &&
                        (skillId == DeathPhase2SkillId.P2_01_GuillotineDive || skillId == DeathPhase2SkillId.P2_03_BlinkReap))
                    {
                        weight *= CornerGuardMultiplier;
                    }

                    if (draftCount == 0 && _recentCount >= 2 && skillId == _recentHistory[1])
                    {
                        weight *= SecondRecentWeightDecay;
                    }

                    _candidates[count++] = new Candidate
                    {
                        SkillId = skillId,
                        Action = cfg.Action,
                        Weight = weight
                    };
                    totalWeight += weight;
                }

                if (count == 0 || totalWeight <= 0f)
                {
                    continue;
                }

                float roll = _rng.NextFloat01() * totalWeight;
                float accum = 0f;
                int chosenIdx = 0;
                for (int i = 0; i < count; i++)
                {
                    accum += _candidates[i].Weight;
                    chosenIdx = i;
                    if (roll < accum || i == count - 1)
                    {
                        break;
                    }
                }

                chosenSkill = _candidates[chosenIdx].SkillId;
                return true;
            }

            return false;
        }

        private bool TryPickReplacementFollowUp(
            in AiPerceptionSnapshot snap,
            float distanceToHero,
            bool cornerPinned,
            out DeathPhase2SkillId replacement)
        {
            replacement = DeathPhase2SkillId.P2_01_GuillotineDive;

            for (int pass = 0; pass < 2; pass++)
            {
                bool avoidRemainingQueued = pass == 0;
                int count = 0;
                float totalWeight = 0f;

                for (int i = 0; i < ActiveSkillIds.Length; i++)
                {
                    DeathPhase2SkillId skillId = ActiveSkillIds[i];
                    if (!IsSkillReady(in snap, skillId))
                    {
                        continue;
                    }

                    if (_recentCount > 0 && skillId == _recentHistory[0])
                    {
                        continue;
                    }

                    if (avoidRemainingQueued && IsSkillInPendingQueue(skillId))
                    {
                        continue;
                    }

                    BossDeathPhase2Data.Phase2SkillConfig cfg = _data.GetSkill(skillId);
                    if (cfg == null || cfg.SelectionWeight <= 0)
                    {
                        continue;
                    }

                    float weight = cfg.SelectionWeight * GetRangeBandAffinityMultiplier(skillId, distanceToHero);
                    if (cornerPinned &&
                        (skillId == DeathPhase2SkillId.P2_01_GuillotineDive || skillId == DeathPhase2SkillId.P2_03_BlinkReap))
                    {
                        weight *= CornerGuardMultiplier;
                    }

                    _candidates[count++] = new Candidate
                    {
                        SkillId = skillId,
                        Action = cfg.Action,
                        Weight = weight
                    };
                    totalWeight += weight;
                }

                if (count == 0 || totalWeight <= 0f)
                {
                    continue;
                }

                float roll = _rng.NextFloat01() * totalWeight;
                float accum = 0f;
                int chosenIdx = 0;
                for (int i = 0; i < count; i++)
                {
                    accum += _candidates[i].Weight;
                    chosenIdx = i;
                    if (roll < accum || i == count - 1)
                    {
                        break;
                    }
                }

                replacement = _candidates[chosenIdx].SkillId;
                return true;
            }

            return false;
        }

        private float ComputeComboBreathGap(DeathPhase2SkillId nextSkill, float pairBreathOverride)
        {
            float baseGap = nextSkill == DeathPhase2SkillId.P2_01_GuillotineDive
                ? _data.DiveComboBreathGapSeconds
                : _data.RhythmPairBreathGapSeconds;
            if (pairBreathOverride > 0f)
            {
                baseGap = Mathf.Max(baseGap, pairBreathOverride);
            }

            return Mathf.Max(MinSafeRhythmBreathGapSeconds, baseGap);
        }

        private bool IsSkillInComboDraft(DeathPhase2SkillId skillId, int draftCount)
        {
            for (int i = 0; i < draftCount; i++)
            {
                if (_comboDraft[i] == skillId)
                {
                    return true;
                }
            }

            return false;
        }

        private bool IsSkillInPendingQueue(DeathPhase2SkillId skillId)
        {
            for (int i = 0; i < _pendingQueueCount; i++)
            {
                if (_pendingComboQueue[_pendingQueueHead + i] == skillId)
                {
                    return true;
                }
            }

            return false;
        }

        private static DeathPhase2SkillId PickAnyDistinctSkill(DeathPhase2SkillId excluded)
        {
            for (int i = 0; i < ActiveSkillIds.Length; i++)
            {
                if (ActiveSkillIds[i] != excluded)
                {
                    return ActiveSkillIds[i];
                }
            }

            return DeathPhase2SkillId.P2_02_SpireLattice;
        }

        private BossDeathPhase2Data.RhythmPairEntry TrySelectRhythmPair(
            in AiPerceptionSnapshot snap,
            float distanceToHero,
            int readyActiveCount)
        {
            var pairs = _data.RhythmPairs;
            int eligibleCount = 0;
            float totalWeight = 0f;
            bool forbidLastRepeat = readyActiveCount >= 2 && _recentCount > 0;

            for (int i = 0; i < pairs.Count && eligibleCount < _eligiblePairs.Length; i++)
            {
                BossDeathPhase2Data.RhythmPairEntry entry = pairs[i];
                if (entry == null || entry.PairId == RhythmPairId.None || entry.SelectionWeight <= 0)
                {
                    continue;
                }

                BossDeathPhase2Data.Phase2SkillConfig firstCfg = _data.GetSkill(entry.FirstSkill);
                BossDeathPhase2Data.Phase2SkillConfig followCfg = _data.GetSkill(entry.FollowUpSkill);
                if (firstCfg == null || followCfg == null)
                {
                    continue;
                }

                if (!IsSkillReady(in snap, entry.FirstSkill) || !IsSkillReady(in snap, entry.FollowUpSkill))
                {
                    continue;
                }

                if (distanceToHero < firstCfg.MinRangeUnits || distanceToHero > firstCfg.MaxRangeUnits)
                {
                    continue;
                }

                if (forbidLastRepeat && entry.FirstSkill == _recentHistory[0])
                {
                    continue;
                }

                if (readyActiveCount >= 2 && CountInRecentHistory(entry.FirstSkill) >= MaxSlidingWindowRepeats)
                {
                    continue;
                }

                _eligiblePairs[eligibleCount++] = entry;
                totalWeight += entry.SelectionWeight;
            }

            if (eligibleCount == 0 || totalWeight <= 0f)
            {
                return null;
            }

            float roll = _rng.NextFloat01() * totalWeight;
            float accum = 0f;
            for (int i = 0; i < eligibleCount; i++)
            {
                accum += _eligiblePairs[i].SelectionWeight;
                if (roll < accum || i == eligibleCount - 1)
                {
                    return _eligiblePairs[i];
                }
            }

            return _eligiblePairs[0];
        }

        private AiDecision SelectSoloActiveSkill(
            in AiPerceptionSnapshot snap,
            float distanceToHero,
            int readyActiveCount)
        {
            bool cornerPinned = IsCornerPinned(in snap);
            int candidateCount = BuildCandidates(in snap, distanceToHero, readyActiveCount, inBandOnly: true, cornerPinned);

            if (candidateCount == 0 || (readyActiveCount >= 2 && AllCandidatesMatchRecentZero(candidateCount)))
            {
                candidateCount = BuildCandidates(in snap, distanceToHero, readyActiveCount, inBandOnly: false, cornerPinned);
            }

            if (candidateCount == 0)
            {
                DeathPhase2SkillId earliestSkill = FindEarliestCooldownSkill(in snap);
                BossDeathPhase2Data.Phase2SkillConfig earliestCfg = _data.GetSkill(earliestSkill);
                RecordRecentSkill(earliestSkill);
                return new AiDecision(
                    action: earliestCfg != null ? earliestCfg.Action : DeathPhase2Action.SpireLattice,
                    skillId: earliestSkill,
                    postActionExhaustionLockSeconds: earliestCfg != null ? earliestCfg.GetPunishLockSeconds(snap.Stage) : 0.35f);
            }

            ApplyAntiRepeatAndWindowFilter(candidateCount, readyActiveCount, enforceWindowCap: true);
            float totalWeight = SumCandidateWeights(candidateCount);

            if (totalWeight <= 0f)
            {
                RebuildRawCandidateWeights(in snap, distanceToHero, inBandOnly: false, cornerPinned, ref candidateCount);
                ApplyAntiRepeatAndWindowFilter(candidateCount, readyActiveCount, enforceWindowCap: true);
                totalWeight = SumCandidateWeights(candidateCount);
            }

            if (totalWeight <= 0f)
            {
                RebuildRawCandidateWeights(in snap, distanceToHero, inBandOnly: false, cornerPinned, ref candidateCount);
                ApplyAntiRepeatAndWindowFilter(candidateCount, readyActiveCount, enforceWindowCap: false);
                totalWeight = SumCandidateWeights(candidateCount);
            }

            if (totalWeight <= 0f)
            {
                // Only valid case: readyActiveCount <= 1 and it happened to be last cast; restore base weights
                for (int i = 0; i < candidateCount; i++)
                {
                    BossDeathPhase2Data.Phase2SkillConfig cfg = _data.GetSkill(_candidates[i].SkillId);
                    _candidates[i].Weight = cfg != null ? Mathf.Max(1f, cfg.SelectionWeight) : 1f;
                }

                totalWeight = SumCandidateWeights(candidateCount);
            }

            float roll = _rng.NextFloat01() * totalWeight;
            float accum = 0f;
            int chosenIdx = 0;
            for (int i = 0; i < candidateCount; i++)
            {
                float w = _candidates[i].Weight;
                if (w <= 0f)
                {
                    continue;
                }

                accum += w;
                chosenIdx = i;
                if (roll < accum)
                {
                    break;
                }
            }

            Candidate chosen = _candidates[chosenIdx];
            BossDeathPhase2Data.Phase2SkillConfig chosenCfg = _data.GetSkill(chosen.SkillId);
            RecordRecentSkill(chosen.SkillId);

            return new AiDecision(
                action: chosen.Action,
                skillId: chosen.SkillId,
                postActionExhaustionLockSeconds: chosenCfg != null ? chosenCfg.GetPunishLockSeconds(snap.Stage) : 0.35f);
        }

        private int BuildCandidates(
            in AiPerceptionSnapshot snap,
            float distanceToHero,
            int readyActiveCount,
            bool inBandOnly,
            bool cornerPinned)
        {
            int count = 0;
            if (readyActiveCount <= 0)
            {
                return 0;
            }

            RebuildRawCandidateWeights(in snap, distanceToHero, inBandOnly, cornerPinned, ref count);
            return count;
        }

        private void RebuildRawCandidateWeights(
            in AiPerceptionSnapshot snap,
            float distanceToHero,
            bool inBandOnly,
            bool cornerPinned,
            ref int count)
        {
            count = 0;
            for (int i = 0; i < ActiveSkillIds.Length; i++)
            {
                DeathPhase2SkillId skillId = ActiveSkillIds[i];
                if (!IsSkillReady(in snap, skillId))
                {
                    continue;
                }

                BossDeathPhase2Data.Phase2SkillConfig cfg = _data.GetSkill(skillId);
                if (cfg == null || cfg.SelectionWeight <= 0)
                {
                    continue;
                }

                bool inRange = distanceToHero >= cfg.MinRangeUnits && distanceToHero <= cfg.MaxRangeUnits;
                if (inBandOnly && !inRange)
                {
                    continue;
                }

                float weight = cfg.SelectionWeight;
                if (!inBandOnly && !inRange)
                {
                    weight *= OutOfBandFallbackMultiplier;
                }
                else
                {
                    weight *= GetRangeBandAffinityMultiplier(skillId, distanceToHero);
                }

                if (cornerPinned &&
                    (skillId == DeathPhase2SkillId.P2_01_GuillotineDive || skillId == DeathPhase2SkillId.P2_03_BlinkReap))
                {
                    weight *= CornerGuardMultiplier;
                }

                _candidates[count++] = new Candidate
                {
                    SkillId = skillId,
                    Action = cfg.Action,
                    Weight = weight
                };
            }
        }

        private bool AllCandidatesMatchRecentZero(int candidateCount)
        {
            if (candidateCount <= 0 || _recentCount <= 0)
            {
                return false;
            }

            DeathPhase2SkillId recent0 = _recentHistory[0];
            for (int i = 0; i < candidateCount; i++)
            {
                if (_candidates[i].SkillId != recent0)
                {
                    return false;
                }
            }

            return true;
        }

        private void ApplyAntiRepeatAndWindowFilter(int candidateCount, int readyActiveCount, bool enforceWindowCap)
        {
            if (readyActiveCount < 2 || candidateCount <= 0 || _recentCount <= 0)
            {
                return;
            }

            DeathPhase2SkillId mostRecent = _recentHistory[0];
            bool hasSecondRecent = _recentCount >= 2;
            DeathPhase2SkillId secondRecent = hasSecondRecent ? _recentHistory[1] : mostRecent;

            for (int i = 0; i < candidateCount; i++)
            {
                DeathPhase2SkillId skillId = _candidates[i].SkillId;
                if (skillId == mostRecent)
                {
                    _candidates[i].Weight = 0f;
                    continue;
                }

                if (enforceWindowCap && CountInRecentHistory(skillId) >= MaxSlidingWindowRepeats)
                {
                    _candidates[i].Weight = 0f;
                    continue;
                }

                if (hasSecondRecent && skillId == secondRecent)
                {
                    _candidates[i].Weight *= SecondRecentWeightDecay;
                }
            }
        }

        private float SumCandidateWeights(int candidateCount)
        {
            float sum = 0f;
            for (int i = 0; i < candidateCount; i++)
            {
                if (_candidates[i].Weight > 0f)
                {
                    sum += _candidates[i].Weight;
                }
            }

            return sum;
        }

        private int CountReadyActiveSkills(in AiPerceptionSnapshot snap)
        {
            int ready = 0;
            for (int i = 0; i < ActiveSkillIds.Length; i++)
            {
                if (IsSkillReady(in snap, ActiveSkillIds[i]))
                {
                    ready++;
                }
            }

            return ready;
        }

        private DeathPhase2SkillId FindEarliestCooldownSkill(in AiPerceptionSnapshot snap)
        {
            DeathPhase2SkillId best = DeathPhase2SkillId.P2_02_SpireLattice;
            float earliestTime = float.PositiveInfinity;

            for (int i = 0; i < ActiveSkillIds.Length; i++)
            {
                DeathPhase2SkillId skillId = ActiveSkillIds[i];
                int idx = (int)skillId;
                float readyAt = snap.SkillReadyAt != null && (uint)idx < (uint)snap.SkillReadyAt.Length
                    ? snap.SkillReadyAt[idx]
                    : 0f;

                if (readyAt < earliestTime)
                {
                    earliestTime = readyAt;
                    best = skillId;
                }
            }

            return best;
        }

        private static bool IsSkillReady(in AiPerceptionSnapshot snap, DeathPhase2SkillId skillId)
        {
            if (snap.SkillReadyAt == null)
            {
                return true;
            }

            int idx = (int)skillId;
            if ((uint)idx >= (uint)snap.SkillReadyAt.Length)
            {
                return true;
            }

            return snap.CurrentTime >= snap.SkillReadyAt[idx];
        }

        private static bool IsCornerPinned(in AiPerceptionSnapshot snap)
        {
            bool leftPinned = snap.BossPosition.x <= snap.ArenaLeftX + CornerGuardMarginUnits &&
                              snap.HeroPosition.x > snap.BossPosition.x;
            bool rightPinned = snap.BossPosition.x >= snap.ArenaRightX - CornerGuardMarginUnits &&
                               snap.HeroPosition.x < snap.BossPosition.x;
            return leftPinned || rightPinned;
        }

        private static float GetRangeBandAffinityMultiplier(DeathPhase2SkillId skillId, float distanceToHero)
        {
            if (distanceToHero <= CloseRangeMaxUnits)
            {
                if (skillId == DeathPhase2SkillId.P2_01_GuillotineDive ||
                    skillId == DeathPhase2SkillId.P2_03_BlinkReap)
                {
                    return 1.35f;
                }

                return 1f;
            }

            if (distanceToHero <= MidRangeMaxUnits)
            {
                if (skillId == DeathPhase2SkillId.P2_03_BlinkReap ||
                    skillId == DeathPhase2SkillId.P2_04_CrossRend ||
                    skillId == DeathPhase2SkillId.P2_05_VoltaicLance)
                {
                    return 1.25f;
                }

                return 1f;
            }

            if (skillId == DeathPhase2SkillId.P2_02_SpireLattice ||
                skillId == DeathPhase2SkillId.P2_04_CrossRend ||
                skillId == DeathPhase2SkillId.P2_05_VoltaicLance)
            {
                return 1.45f;
            }

            return 1f;
        }

        private int CountInRecentHistory(DeathPhase2SkillId skillId)
        {
            int hits = 0;
            for (int i = 0; i < _recentCount; i++)
            {
                if (_recentHistory[i] == skillId)
                {
                    hits++;
                }
            }

            return hits;
        }

        private void RecordRecentSkill(DeathPhase2SkillId skillId)
        {
            int shiftLimit = Mathf.Min(_recentCount, RecentHistoryCapacity - 1);
            for (int i = shiftLimit; i >= 1; i--)
            {
                _recentHistory[i] = _recentHistory[i - 1];
            }

            _recentHistory[0] = skillId;
            if (_recentCount < RecentHistoryCapacity)
            {
                _recentCount++;
            }
        }
    }
}
