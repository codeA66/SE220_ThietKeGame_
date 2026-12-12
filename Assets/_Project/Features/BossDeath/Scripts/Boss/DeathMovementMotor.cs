using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Frame-rate-independent 30 Hz-calibrated flight motor matching Dead Cells Entity.hx + MvFly.hx.
    /// Uses the exact discrete-matched exponential recurrence:
    ///   decay = Pow(frict, dt * 30f);
    ///   vel   = vel * decay + dir * (vTerminal * (1f - decay));
    /// which yields 21.0 u/s for ScytheCombo (speed = 7.0, frict = 0.7), 7.5 u/s for move = 2.5,
    /// and 10.416667 u/s for HoverHero (frict = 0.97, accel = 1/72 cell/tick^2) across 30/50/60/120 Hz.
    /// Zero Time.time dependency.
    /// </summary>
    public sealed class DeathMovementMotor
    {
        private const float DeadCellsTickHz = 30f;
        private const float CellUnits = 0.75f;
        private const float LinearUnitsPerCellTick = 22.5f;
        private const float RoamDiagonalSwayDistanceUnits = 7.5f;

        private readonly BossDeathData _data;
        private readonly float _defaultFrictionFallback;
        private readonly float _hoverFrictionFallback;
        private float _hoverTime;
        private float _moveSpeed;
        private float _speedMultiplier = 1f;
        private int _roamSwaySign = 1;
        private bool _hasHoverVerticalOverrides;
        private float _hoverMinOverride;
        private float _hoverMaxOverride;

        public Vector2 Position { get; private set; }
        public Vector2 Velocity { get; private set; }
        public Vector2 MoveTarget { get; private set; }
        public DeathMoveMode Mode { get; private set; }
        public float ActiveFriction { get; private set; }
        public bool HasArrived { get; private set; }
        public int FacingDirection { get; private set; } = -1;

        public DeathMovementMotor(BossDeathData data, Vector2 initialPosition)
        {
            _data = data;
            _defaultFrictionFallback = 0.7f;
            _hoverFrictionFallback = 0.97f;
            Position = initialPosition;
            ActiveFriction = data != null ? data.DefaultFlyFriction : _defaultFrictionFallback;
            Mode = DeathMoveMode.None;
        }

        public DeathMovementMotor(Vector2 initialPosition, float defaultFriction = 0.7f, float hoverFriction = 0.97f)
        {
            _data = null;
            _defaultFrictionFallback = Mathf.Clamp(defaultFriction, 0.01f, 1f);
            _hoverFrictionFallback = Mathf.Clamp(hoverFriction, 0.01f, 0.999f);
            Position = initialPosition;
            ActiveFriction = _defaultFrictionFallback;
            Mode = DeathMoveMode.None;
        }

        public void SetHoverVerticalBounds(float minCenterYOffset, float maxCenterYOffset)
        {
            _hasHoverVerticalOverrides = true;
            _hoverMinOverride = Mathf.Min(minCenterYOffset, maxCenterYOffset);
            _hoverMaxOverride = Mathf.Max(minCenterYOffset, maxCenterYOffset);
        }

        public void ClearHoverVerticalBounds()
        {
            _hasHoverVerticalOverrides = false;
        }

        public void SnapTo(Vector2 worldCenterPosition)
        {
            Position = worldCenterPosition;
            Velocity = Vector2.zero;
            MoveTarget = worldCenterPosition;
            Mode = DeathMoveMode.None;
            ActiveFriction = DefaultFriction;
            HasArrived = false;
        }

        public void SetFacing(int direction)
        {
            if (direction != 0)
            {
                FacingDirection = direction < 0 ? -1 : 1;
            }
        }

        public void FaceTarget(float targetX)
        {
            float dx = targetX - Position.x;
            if (Mathf.Abs(dx) > 0.001f)
            {
                FacingDirection = dx >= 0f ? 1 : -1;
            }
        }

        /// <summary>
        /// Immediately resets active flight friction to 0.7 (Death.hx:2680) when leaving HoverHero
        /// to charge a skill so 0.97 HoverHero momentum never drifts Death across the arena.
        /// </summary>
        public void ResetForSkillCharge(bool zeroVelocity = false)
        {
            ActiveFriction = DefaultFriction;
            if (Mode == DeathMoveMode.HoverHero)
            {
                Mode = DeathMoveMode.None;
            }

            if (zeroVelocity)
            {
                Velocity = Vector2.zero;
                Mode = DeathMoveMode.None;
            }
        }

        public void StopImmediate()
        {
            ActiveFriction = DefaultFriction;
            Velocity = Vector2.zero;
            Mode = DeathMoveMode.None;
            HasArrived = false;
        }

        public void MoveConstantTo(Vector2 target, float moveSpeed, float speedMultiplier = 1f)
        {
            ActiveFriction = DefaultFriction;
            MoveTarget = target;
            _moveSpeed = Mathf.Max(0.01f, moveSpeed);
            _speedMultiplier = Mathf.Max(0.1f, speedMultiplier);
            HasArrived = false;
            Mode = DeathMoveMode.Constant;
        }

        public void MoveDistanceTo(Vector2 target, float moveSpeed, float speedMultiplier = 1f)
        {
            ActiveFriction = DefaultFriction;
            MoveTarget = target;
            _moveSpeed = Mathf.Max(0.01f, moveSpeed);
            _speedMultiplier = Mathf.Max(0.1f, speedMultiplier);
            HasArrived = false;
            Mode = DeathMoveMode.Distance;
        }

        public void MoveLinearTo(Vector2 target, float cellsPer30HzTick, float speedMultiplier = 1f)
        {
            ActiveFriction = 1.0f;
            MoveTarget = target;
            _moveSpeed = Mathf.Max(0.001f, cellsPer30HzTick);
            _speedMultiplier = Mathf.Max(0.1f, speedMultiplier);
            HasArrived = false;
            Mode = DeathMoveMode.Linear;
        }

        public void MovePhase0RoamTo(Vector2 target, float roamSpeed, int swaySign = 1, float speedMultiplier = 1f)
        {
            ActiveFriction = DefaultFriction;
            MoveTarget = target;
            _moveSpeed = Mathf.Max(0.01f, roamSpeed);
            _speedMultiplier = Mathf.Max(0.1f, speedMultiplier);
            _roamSwaySign = swaySign < 0 ? -1 : 1;
            HasArrived = false;
            Mode = DeathMoveMode.Phase0Roam;
        }

        public void BeginHoverHero()
        {
            ActiveFriction = HoverFriction;
            HasArrived = false;
            Mode = DeathMoveMode.HoverHero;
        }

        public void SetVelocityForTests(Vector2 velocity)
        {
            Velocity = velocity;
        }

        public void Step(float dt, Vector2 heroHeadPos, float floorY, float arenaLeft, float arenaRight)
        {
            if (dt <= 0f)
            {
                return;
            }

            float arrivalRadius = ArrivalRadius;

            switch (Mode)
            {
                case DeathMoveMode.Constant:
                {
                    StepNonLinearTarget(dt, _moveSpeed * _speedMultiplier, arrivalRadius);
                    break;
                }

                case DeathMoveMode.Distance:
                {
                    float dist = Vector2.Distance(Position, MoveTarget);
                    float effSpeed = Mathf.Max((dist / CellUnits) * _moveSpeed * _speedMultiplier, 1.0f);
                    StepNonLinearTarget(dt, effSpeed, arrivalRadius);
                    break;
                }

                case DeathMoveMode.Linear:
                {
                    Vector2 toTarget = MoveTarget - Position;
                    float dist = toTarget.magnitude;
                    float linearSpeed = _moveSpeed * LinearUnitsPerCellTick * _speedMultiplier;
                    if (dist <= Mathf.Max(arrivalRadius, linearSpeed * dt))
                    {
                        ArriveAtTarget();
                    }
                    else
                    {
                        Velocity = (toTarget / dist) * linearSpeed;
                        Position += Velocity * dt;
                    }

                    break;
                }

                case DeathMoveMode.Phase0Roam:
                {
                    StepPhase0Roam(dt, floorY, arenaLeft, arenaRight, arrivalRadius);
                    break;
                }

                case DeathMoveMode.HoverHero:
                {
                    StepHoverHero(dt, heroHeadPos, floorY, arenaLeft, arenaRight);
                    break;
                }

                default:
                {
                    if (Velocity.sqrMagnitude > 1e-8f)
                    {
                        float decay = Mathf.Pow(ActiveFriction, dt * DeadCellsTickHz);
                        Velocity *= decay;
                        Position += Velocity * dt;
                        ClampHorizontal(arenaLeft, arenaRight);
                    }
                    else
                    {
                        Velocity = Vector2.zero;
                    }

                    break;
                }
            }
        }

        private void StepNonLinearTarget(float dt, float effSpeed, float arrivalRadius)
        {
            Vector2 toTarget = MoveTarget - Position;
            float dist = toTarget.magnitude;
            if (dist <= arrivalRadius)
            {
                ArriveAtTarget();
                return;
            }

            Vector2 dir = toTarget / dist;
            float vTerminal = BossDeathData.MvFlyTerminalUnitsPerSec(effSpeed);
            float decay = Mathf.Pow(ActiveFriction, dt * DeadCellsTickHz);
            Velocity = Velocity * decay + dir * (vTerminal * (1f - decay));

            Vector2 step = Velocity * dt;
            if (step.magnitude >= dist || Vector2.Distance(Position + step, MoveTarget) <= arrivalRadius)
            {
                ArriveAtTarget();
            }
            else
            {
                Position += step;
            }
        }

        private void StepPhase0Roam(float dt, float floorY, float arenaLeft, float arenaRight, float arrivalRadius)
        {
            Vector2 toTarget = MoveTarget - Position;
            float dist = toTarget.magnitude;
            if (dist <= arrivalRadius)
            {
                ArriveAtTarget();
                return;
            }

            Vector2 baseDir = toTarget / dist;
            float baseAngle = Mathf.Atan2(baseDir.y, baseDir.x);
            float swayBlend = 0.35f * Mathf.Clamp01(dist / RoamDiagonalSwayDistanceUnits);
            float swayAngle = baseAngle + _roamSwaySign * (Mathf.PI * 0.25f) * swayBlend;
            Vector2 steeredDir = new Vector2(Mathf.Cos(swayAngle), Mathf.Sin(swayAngle));

            float vTerminal = BossDeathData.MvFlyTerminalUnitsPerSec(_moveSpeed * _speedMultiplier);
            float decay = Mathf.Pow(ActiveFriction, dt * DeadCellsTickHz);
            Velocity = Velocity * decay + steeredDir * (vTerminal * (1f - decay));

            Vector2 next = Position + Velocity * dt;
            float minY = floorY + (_data != null ? _data.Phase0MinCenterYOffset : 2.5f);
            float maxY = floorY + (_data != null ? _data.Phase0MaxCenterYOffset : 4.5f);
            next.x = Mathf.Clamp(next.x, arenaLeft, arenaRight);
            next.y = Mathf.Clamp(next.y, minY, maxY);

            if (Vector2.Distance(next, MoveTarget) <= arrivalRadius)
            {
                ArriveAtTarget();
            }
            else
            {
                Position = next;
                FaceTarget(MoveTarget.x);
            }
        }

        private void StepHoverHero(float dt, Vector2 heroHeadPos, float floorY, float arenaLeft, float arenaRight)
        {
            ActiveFriction = HoverFriction;
            _hoverTime += dt;

            float freq = _data != null ? _data.HoverFrequency : 2f;
            float amp = _data != null ? _data.HoverHorizontalAmplitudeUnits : 3.75f;
            float headOffset = _data != null ? _data.HoverNominalHeadOffsetUnits : 1.5f;
            float minY = floorY + (_hasHoverVerticalOverrides ? _hoverMinOverride : (_data != null ? _data.HoverMinCenterYOffset : 2.5f));
            float maxY = floorY + (_hasHoverVerticalOverrides ? _hoverMaxOverride : (_data != null ? _data.HoverMaxCenterYOffset : 4.8f));

            float targetX = Mathf.Clamp(heroHeadPos.x + Mathf.Cos(freq * _hoverTime) * amp, arenaLeft, arenaRight);
            float targetY = Mathf.Clamp(heroHeadPos.y + headOffset, minY, maxY);
            MoveTarget = new Vector2(targetX, targetY);

            Vector2 toTarget = MoveTarget - Position;
            Vector2 dir = toTarget.sqrMagnitude > 1e-6f ? toTarget.normalized : Vector2.zero;

            // HoverHero accel = 9.375 u/s^2 (1/72 cell/tick^2 at 30 Hz), frict = 0.97 -> vTerminal = (9.375 / 30) / 0.03 = 10.416667 u/s
            float hoverAccel = _data != null ? _data.HoverAccelUnitsPerSecSq : 9.375f;
            float denom = Mathf.Max(0.001f, 1f - ActiveFriction);
            float vTerminal = (hoverAccel / DeadCellsTickHz) / denom;

            float decay = Mathf.Pow(ActiveFriction, dt * DeadCellsTickHz);
            Velocity = Velocity * decay + dir * (vTerminal * (1f - decay));

            Vector2 next = Position + Velocity * dt;
            if (next.x < arenaLeft)
            {
                next.x = arenaLeft;
                if (Velocity.x < 0f)
                    Velocity = new Vector2(0f, Velocity.y);
            }
            else if (next.x > arenaRight)
            {
                next.x = arenaRight;
                if (Velocity.x > 0f)
                    Velocity = new Vector2(0f, Velocity.y);
            }

            if (next.y < minY)
            {
                next.y = minY;
                if (Velocity.y < 0f)
                    Velocity = new Vector2(Velocity.x, 0f);
            }
            else if (next.y > maxY)
            {
                next.y = maxY;
                if (Velocity.y > 0f)
                    Velocity = new Vector2(Velocity.x, 0f);
            }

            Position = next;
            FaceTarget(heroHeadPos.x);
        }

        private void ClampHorizontal(float arenaLeft, float arenaRight)
        {
            if (arenaLeft <= arenaRight)
            {
                Position = new Vector2(Mathf.Clamp(Position.x, arenaLeft, arenaRight), Position.y);
            }
        }

        private void ArriveAtTarget()
        {
            Position = MoveTarget;
            Velocity = Vector2.zero;
            HasArrived = true;
            Mode = DeathMoveMode.None;
        }

        private float DefaultFriction => _data != null ? _data.DefaultFlyFriction : _defaultFrictionFallback;
        private float HoverFriction => _data != null ? _data.HoverFriction : _hoverFrictionFallback;
        private float ArrivalRadius => _data != null ? _data.MvFlyArrivalRadiusUnits : BossDeathData.DefaultMvFlyArrivalRadiusUnits;
    }
}
