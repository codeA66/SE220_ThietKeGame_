using System;
using System.Collections.Generic;
using DeadCells.Core.StateMachine;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Stage 0 (100% -> >80% HP) roaming state: flies between deathDestinations >= 3.75u away
    /// clamped in [floorY + 2.5u, floorY + 4.5u], pauses 1-3s on arrival, and spawns up to 4 sickles every 5-8s.
    /// </summary>
    public sealed class DeathPhase0RoamState : IState
    {
        private const float ArenaEdgeMarginUnits = 0.6f;
        private const float LocomotionVelocityThreshold = 0.35f;

        private readonly DeathContext _ctx;
        private readonly List<Vector2> _validScratch = new List<Vector2>(12);

        private float _sickleWaveTimer;
        private int _swaySign = 1;
        private int _lastFacing = -1;
        private bool _isPlayingFlipSide;

        public Vector2 CurrentDestination { get; private set; }
        public bool IsPaused { get; private set; }
        public float PauseRemaining { get; private set; }

        public DeathPhase0RoamState(DeathContext context)
        {
            _ctx = context;
        }

        public void Enter()
        {
            IsPaused = false;
            PauseRemaining = 0f;
            _swaySign = 1;
            _lastFacing = _ctx.Motor.FacingDirection != 0 ? _ctx.Motor.FacingDirection : -1;
            _isPlayingFlipSide = false;
            Vector2 waveRange = _ctx.Data != null ? _ctx.Data.SickleWaveIntervalRange : new Vector2(5f, 8f);
            _sickleWaveTimer = _ctx.Controller.NextRandom(waveRange.x, waveRange.y);
            if (!_ctx.Animator.IsRecoveryClipActive || _ctx.Animator.IsCurrentStateFinished())
            {
                _ctx.Animator.PlayState("idle");
            }

            PickNextDestination();
        }

        public void Exit()
        {
            IsPaused = false;
            PauseRemaining = 0f;
            _isPlayingFlipSide = false;
        }

        public void Tick()
        {
            float dt = _ctx.Controller.CurrentTickDt;
            if (dt <= 0f)
            {
                return;
            }

            TickSickleWaves(dt);
            UpdateLocomotionAnimation();

            if (IsPaused)
            {
                PauseRemaining -= dt;
                if (PauseRemaining <= 0f)
                {
                    IsPaused = false;
                    PauseRemaining = 0f;
                    PickNextDestination();
                }

                return;
            }

            if (_ctx.Motor.HasArrived)
            {
                IsPaused = true;
                Vector2 pauseRange = _ctx.Data != null ? _ctx.Data.Phase0PauseRange : new Vector2(1.0f, 3.0f);
                PauseRemaining = _ctx.Controller.NextRandom(pauseRange.x, pauseRange.y);
            }
        }

        public void FixedTick() { }

        private void UpdateLocomotionAnimation()
        {
            int facing = _ctx.Motor.FacingDirection != 0 ? _ctx.Motor.FacingDirection : 1;

            if (_ctx.Animator.IsRecoveryClipActive && !_ctx.Animator.IsCurrentStateFinished())
            {
                _lastFacing = facing;
                return;
            }

            if (_isPlayingFlipSide)
            {
                if (string.Equals(_ctx.Animator.CurrentClipName, "walk_flipSide", StringComparison.Ordinal) &&
                    !_ctx.Animator.IsCurrentStateFinished())
                {
                    _lastFacing = facing;
                    return;
                }

                _isPlayingFlipSide = false;
            }

            float vx = IsPaused ? 0f : _ctx.Motor.Velocity.x;
            float signedVx = vx * facing;
            string currentClip = _ctx.Animator.CurrentClipName;

            if (facing != _lastFacing &&
                Mathf.Abs(vx) > LocomotionVelocityThreshold &&
                (string.Equals(currentClip, "walk", StringComparison.Ordinal) ||
                 string.Equals(currentClip, "walkBack", StringComparison.Ordinal)))
            {
                _lastFacing = facing;
                _isPlayingFlipSide = true;
                _ctx.Animator.PlayState("walk_flipSide");
                return;
            }

            _lastFacing = facing;
            string desiredClip = signedVx > LocomotionVelocityThreshold
                ? "walk"
                : (signedVx < -LocomotionVelocityThreshold ? "walkBack" : "idle");

            if (!string.Equals(currentClip, desiredClip, StringComparison.Ordinal))
            {
                _ctx.Animator.PlayState(desiredClip);
            }
        }

        private void PickNextDestination()
        {
            float floorY = _ctx.FloorY;
            float minY = floorY + (_ctx.Data != null ? _ctx.Data.Phase0MinCenterYOffset : 2.5f);
            float maxY = floorY + (_ctx.Data != null ? _ctx.Data.Phase0MaxCenterYOffset : 4.5f);
            float leftX = _ctx.ArenaLeftX;
            float rightX = _ctx.ArenaRightX;

            float requiredDist = _ctx.Data != null ? _ctx.Data.Phase0MinWaypointDistanceUnits : 3.75f;
            Vector2 current = _ctx.CenterPosition;
            IReadOnlyList<Transform> markers = _ctx.Bounds != null ? _ctx.Bounds.DeathDestinations : null;

            Vector2 chosen = default;
            bool found = false;

            if (markers != null && markers.Count > 0)
            {
                float threshold = requiredDist;
                for (int pass = 0; pass < 4 && !found; pass++)
                {
                    _validScratch.Clear();
                    for (int i = 0; i < markers.Count; i++)
                    {
                        Transform marker = markers[i];
                        if (marker == null)
                        {
                            continue;
                        }

                        Vector2 candidate = new Vector2(
                            Mathf.Clamp(marker.position.x, leftX, rightX),
                            Mathf.Clamp(marker.position.y, minY, maxY));
                        if (Vector2.Distance(current, candidate) >= threshold - 1e-4f)
                        {
                            _validScratch.Add(candidate);
                        }
                    }

                    if (_validScratch.Count > 0)
                    {
                        int idx = Mathf.Clamp(
                            Mathf.FloorToInt(_ctx.Controller.NextRandom(0f, _validScratch.Count - 0.0001f)),
                            0,
                            _validScratch.Count - 1);
                        chosen = _validScratch[idx];
                        found = true;
                    }
                    else
                    {
                        threshold = pass < 2 ? threshold * 0.5f : 0f;
                    }
                }
            }

            if (!found)
            {
                // Fallback synthetic waypoint >= 3.75u away when scene markers are absent
                float targetX = current.x <= (leftX + rightX) * 0.5f
                    ? Mathf.Min(rightX - 1.5f, current.x + Mathf.Max(requiredDist, 5.0f))
                    : Mathf.Max(leftX + 1.5f, current.x - Mathf.Max(requiredDist, 5.0f));
                float targetY = _ctx.Controller.NextRandom(minY, maxY);
                chosen = new Vector2(Mathf.Clamp(targetX, leftX, rightX), Mathf.Clamp(targetY, minY, maxY));
            }

            CurrentDestination = chosen;
            _swaySign = -_swaySign;
            float roamSpeed = _ctx.Data != null ? _ctx.Data.Phase0RoamSpeed : 2.0f;
            _ctx.Motor.MovePhase0RoamTo(chosen, roamSpeed, _swaySign, _ctx.SpeedMultiplier);
        }

        private void TickSickleWaves(float dt)
        {
            BossDeathData.EscalationStageConfig stage = _ctx.CurrentStageConfig;
            if (stage == null || !stage.SicklesEnabled)
            {
                return;
            }

            _sickleWaveTimer -= dt;
            if (_sickleWaveTimer > 0f)
            {
                return;
            }

            Vector2 waveRange = _ctx.Data != null ? _ctx.Data.SickleWaveIntervalRange : new Vector2(5f, 8f);
            _sickleWaveTimer = _ctx.Controller.NextRandom(waveRange.x, waveRange.y);

            if (_ctx.SickleWaveSpawner == null)
            {
                return;
            }

            int maxSickles = _ctx.Data != null ? _ctx.Data.MaxActiveSickles : 4;
            int toSpawn = Mathf.Max(0, maxSickles - _ctx.ActiveSickleCount);
            if (toSpawn <= 0)
            {
                return;
            }

            float minHeroDist = _ctx.Data != null ? _ctx.Data.SickleMinHorizontalDistanceFromHeroUnits : 3.0f;
            float minX = _ctx.ArenaLeftX + ArenaEdgeMarginUnits;
            float maxX = _ctx.ArenaRightX - ArenaEdgeMarginUnits;
            float minY = _ctx.FloorY + 2.0f;
            float maxY = _ctx.FloorY + 5.5f;
            Vector2 heroPos = _ctx.HeroCenterPosition;

            for (int i = 0; i < toSpawn; i++)
            {
                int side = (i % 2 == 0) ? -1 : 1;
                float candidateX = heroPos.x + side * _ctx.Controller.NextRandom(minHeroDist, minHeroDist + 4.5f);
                if (candidateX < minX || candidateX > maxX)
                {
                    candidateX = heroPos.x - side * _ctx.Controller.NextRandom(minHeroDist, minHeroDist + 4.5f);
                }

                candidateX = Mathf.Clamp(candidateX, minX, maxX);
                float candidateY = _ctx.Controller.NextRandom(minY, maxY);
                _ctx.SickleWaveSpawner(new Vector2(candidateX, candidateY), heroPos);
            }
        }
    }
}
