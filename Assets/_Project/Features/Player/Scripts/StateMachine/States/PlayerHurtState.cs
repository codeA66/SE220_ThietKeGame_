using UnityEngine;

namespace DeadCells.Player.StateMachine.States
{
    /// <summary>
    /// Brief loss of control after taking a hit: knocked back away from the attacker, then back to
    /// Idle/Run/Fall. Invulnerability is handled by Health (DC: OnHitGlobalShield 0.5 s).
    /// </summary>
    public class PlayerHurtState : PlayerStateBase
    {
        private float _timer;
        private float _lockTime;

        public PlayerHurtState(PlayerContext context, PlayerStateMachine machine) : base(context, machine) { }

        public override void Enter()
        {
            _timer = 0f;
            var hit = Ctx.Combat.LastDamageTaken;
            int dir = hit.Direction != 0 ? hit.Direction : -Ctx.FacingDirection;
            Ctx.SetGravityScale(Ctx.Config.GravityScale);
            Ctx.Animator.SetHurt(true);

            // A damage-free stun shorter than the hurt lock (enemy contact, DC MobContactStunDuration 0.1)
            // is a light bump: small push, no knock-up, no stun effect, lock only for its own duration.
            if (hit.Amount == 0 && hit.Stun > 0f && hit.Stun < Ctx.Config.HurtLockDuration)
            {
                _lockTime = hit.Stun;
                Ctx.SetHorizontalVelocity(dir * hit.Knockback);
                return;
            }

            Ctx.Face(-dir);
            Ctx.SetHorizontalVelocity(dir * Mathf.Max(hit.Knockback, Ctx.Config.HurtMinKnockback));
            Ctx.SetVerticalVelocity(Ctx.Config.HurtKnockUp);
            _lockTime = Mathf.Max(Ctx.Config.HurtLockDuration, hit.Stun);
            if (hit.Stun > 0f)
                Ctx.NotifyStunned(_lockTime);
        }

        public override void Exit() => Ctx.Animator.SetHurt(false);

        public override void Tick()
        {
            _timer += Time.deltaTime;
            if (_timer >= _lockTime)
                ReturnToDefault();
        }

        public override void FixedTick() => Ctx.ClampFallSpeed();
    }
}
