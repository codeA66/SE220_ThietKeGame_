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
        private float _lockDuration;

        public PlayerHurtState(PlayerContext context, PlayerStateMachine machine) : base(context, machine) { }

        public float RemainingLockTime => Mathf.Max(0f, _lockDuration - _timer);

        public override void Enter()
        {
            _timer = 0f;
            var hit = Ctx.Combat.LastDamageTaken;
            _lockDuration = Mathf.Max(Ctx.Config.HurtLockDuration, hit.Stun);
            int dir = hit.Direction != 0 ? hit.Direction : -Ctx.FacingDirection;
            Ctx.Face(-dir);
            Ctx.SetGravityScale(Ctx.Config.GravityScale);
            Ctx.SetHorizontalVelocity(dir * Mathf.Max(hit.Knockback, Ctx.Config.HurtMinKnockback));
            Ctx.SetVerticalVelocity(Ctx.Config.HurtKnockUp);
            Ctx.Animator.SetHurt(true);
            if (hit.Stun > 0f)
                Ctx.NotifyStunned(_lockDuration);
        }

        public override void Exit() => Ctx.Animator.SetHurt(false);

        public override void Tick() => Tick(Time.deltaTime);

        public void Tick(float deltaTime)
        {
            _timer += deltaTime;
            if (_timer >= _lockDuration)
                ReturnToDefault();
        }

        public override void FixedTick() => Ctx.ClampFallSpeed();
    }
}
