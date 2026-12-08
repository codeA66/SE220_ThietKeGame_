using UnityEngine;

namespace DeadCells.Player.StateMachine.States
{
    /// <summary>
    /// Drinking a health flask on the ground. The charge is spent and the heal applied only when the
    /// 0.67 s cast finishes (DC FlaskSkill cast), so a hit that interrupts it keeps the charge.
    /// </summary>
    public class PlayerDrinkState : PlayerStateBase
    {
        private float _timer;

        public PlayerDrinkState(PlayerContext context, PlayerStateMachine machine) : base(context, machine) { }

        public override void Enter()
        {
            _timer = 0f;
            Ctx.SetGravityScale(Ctx.Config.GravityScale);
            Ctx.SetHorizontalVelocity(0f);
            Ctx.Animator.SetDrinking(true);
        }

        public override void Exit() => Ctx.Animator.SetDrinking(false);

        public override void Tick()
        {
            if (!Ctx.IsGrounded)
            {
                Machine.ChangeState(Machine.Fall);
                return;
            }

            _timer += Time.deltaTime;
            if (_timer < PlayerFlask.DrinkDuration)
                return;

            var health = Ctx.Health;
            if (health != null && health.IsAlive && Ctx.Flask.TryConsume())
                health.RestoreLivingHealth(health.Max, health.Current + PlayerFlask.HealAmount(health.Max));
            ReturnToDefault();
        }

        public override void FixedTick() => Ctx.ApplyGroundedMove(0f);
    }
}
