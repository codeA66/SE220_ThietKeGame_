using DeadCells.Combat;
using DeadCells.Core.Audio;
using UnityEngine;

namespace DeadCells.Player.StateMachine.States
{
    /// <summary>
    /// One press draws for the shot's ChargeTime and fires automatically. Jumping (and air jumps) keep the
    /// draw going; a press during recovery queues the next shot. Rolling cancels and spends no ammo.
    /// </summary>
    public class PlayerBowAttackState : PlayerStateBase
    {
        private BowWeaponData.Shot _shot;
        private float _timer;
        private float _recoveryDuration;
        private bool _released;
        private bool _crouching;
        private bool _queued;
        private bool _wasGrounded;
        private float _jumpHoldTimer;
        private bool _holdingJump;

        public PlayerBowAttackState(PlayerContext context, PlayerStateMachine machine) : base(context, machine) { }

        /// <summary>Weapon swap is allowed while charging (no shot fired) or once post-shot recovery finishes.</summary>
        public bool CanWeaponSwapCancel => !_released || _timer >= _recoveryDuration;

        public override void Enter()
        {
            _queued = false;
            _wasGrounded = Ctx.IsGrounded;
            _holdingJump = false;
            _jumpHoldTimer = 0f;
            _crouching = Ctx.IsGrounded && !Ctx.CanStandUp();
            BeginDraw();
        }

        private void BeginDraw()
        {
            _queued = false;
            _shot = Ctx.Bow.GetNextShot(Ctx.Weapons?.BowVariant ?? RangedVariant.Standard);
            _timer = 0f;
            _released = false;
            Ctx.FaceInput();
            UpdateCrouching();
            Ctx.Animator.DrawBow(_crouching, 0f);
            CombatAudioHub.Play(SfxId.BowDraw, 0.55f);
        }

        public override void Exit()
        {
            Ctx.Animator.HideBow();
            Ctx.Animator.SetCrouching(false);
            Ctx.TryStandUpCollider();
            Ctx.SetGravityScale(Ctx.Config.GravityScale);
        }

        public override void Tick() => Tick(Time.deltaTime);

        public void Tick(float deltaTime)
        {
            if (Ctx.Input.RollPressed && Ctx.CanRoll)
            {
                Machine.ChangeState(Machine.Roll);
                return;
            }

            bool jumped = TickJumpAndLanding();

            _timer += deltaTime;
            if (_released)
            {
                if (Ctx.Input.AttackPressed)
                    _queued = true;
                if (_timer < _recoveryDuration)
                    return;
                if (_queued && Ctx.Bow.CanShoot)
                {
                    _queued = false;
                    BeginDraw();
                    return;
                }
                FinishAttack();
                return;
            }

            float tempo = Ctx.Bow != null ? Ctx.Bow.TempoMultiplier : 1f;
            float effectiveChargeTime = _shot.ChargeTime * tempo;
            if (Ctx.Input.AttackPressed && (effectiveChargeTime <= 0f || _timer >= effectiveChargeTime * 0.5f))
                _queued = true;

            Ctx.FaceInput();
            if (!jumped)
                UpdateCrouching();
            float chargeProgress = effectiveChargeTime > 0f ? Mathf.Clamp01(_timer / effectiveChargeTime) : 1f;
            Ctx.Animator.DrawBow(_crouching, chargeProgress);
            if (_timer < effectiveChargeTime)
                return;

            if (!Ctx.Bow.CanShoot)
            {
                FinishAttack();
                return;
            }

            bool isCritical = Ctx.ConsumePerfectDodgeCritBuff();
            if (!Ctx.Bow.TryFire(Ctx.Position, Ctx.FacingDirection, _crouching, _shot, isCritical))
            {
                FinishAttack();
                return;
            }

            _released = true;
            _timer = 0f;
            float releaseAnimSpeed = _shot.AnimationSpeed / Mathf.Max(0.25f, tempo);
            float releaseDuration = Ctx.Animator.ReleaseBow(_crouching, releaseAnimSpeed);
            _recoveryDuration = Mathf.Max(_shot.RecoveryTime * tempo, releaseDuration);
        }

        public override void FixedTick()
        {
            if (_holdingJump && _jumpHoldTimer < Ctx.Config.JumpHoldTime)
            {
                float step = Mathf.Min(Time.fixedDeltaTime, Ctx.Config.JumpHoldTime - _jumpHoldTimer);
                Ctx.AddVerticalVelocity(Ctx.Config.JumpHoldBoost * step / Ctx.Config.JumpHoldTime);
                _jumpHoldTimer += step;
            }

            if (!_released)
                Ctx.FaceInput();
            float speed = Ctx.IsGrounded ? Ctx.Config.RunSpeed : Ctx.Config.AirSpeed;
            Ctx.SetHorizontalVelocity(_crouching ? 0f : Ctx.Input.MoveX * speed * Ctx.Config.AttackMoveSpeedMultiplier);
            bool falling = Ctx.Velocity.y < 0f && !Ctx.IsGrounded;
            Ctx.SetGravityScale(Ctx.Config.GravityScale * (falling ? Ctx.Config.FallGravityMultiplier : 1f));
            Ctx.ClampFallSpeed();
        }

        /// <summary>Ground jump (with coyote time) or air jump without leaving the bow state.</summary>
        private bool TickJumpAndLanding()
        {
            if (Ctx.IsGrounded && !_wasGrounded)
                Ctx.NotifyLanded();
            _wasGrounded = Ctx.IsGrounded;

            bool canStandOrAlreadyStanding = !Ctx.IsColliderCrouched || Ctx.CanStandUp();
            bool jumped = false;
            if (Ctx.JumpBuffered && Ctx.WithinCoyoteTime && !Ctx.IsDownHeld)
            {
                if (canStandOrAlreadyStanding && (!_crouching || Ctx.CanStandUp()))
                {
                    Ctx.StartJump();
                    _crouching = false;
                    Ctx.TryStandUpCollider();
                    Ctx.Animator.SetCrouching(false);
                    _holdingJump = true;
                    _jumpHoldTimer = 0f;
                    jumped = true;
                }
                else
                {
                    Ctx.ClearJumpBuffer();
                }
            }
            else if (canStandOrAlreadyStanding && Ctx.CanAirJump)
            {
                Ctx.StartAirJump();
                _holdingJump = false;
            }

            if (_holdingJump && !Ctx.Input.JumpHeld)
                _holdingJump = false;

            return jumped;
        }

        private void UpdateCrouching()
        {
            _crouching = Ctx.IsGrounded && (Ctx.IsCrouchHeld || ((_crouching || Ctx.IsColliderCrouched) && !Ctx.CanStandUp()));
            if (_crouching)
                Ctx.SetCrouchCollider(true);
            else
                Ctx.TryStandUpCollider();
            Ctx.Animator.SetCrouching(_crouching);
        }

        private void FinishAttack() => ReturnToDefault();
    }
}
