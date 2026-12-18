using DeadCells.Core;
using DeadCells.VFX;
using UnityEngine;

namespace DeadCells.Enemies.States
{
    /// <summary>
    /// Shared skill flow: Charge (telegraph: wind-up animation + pulsing glow in Data.GlowColor, DC: skill.charge)
    /// -> Execute (subclass) -> Recover (DC: lockAiAfter). The skill's cooldown (DC: coolDown) starts when it ends.
    /// </summary>
    public abstract class EnemyAttackStateBase : EnemyStateBase
    {
        private const float TelegraphGlow = 0.6f;
        public const float TelegraphPulseHz = 2.0f;
        protected const float ClipFps = 30f;

        private enum Phase { Charge, Execute, Recover }

        private readonly int _skillIndex;
        private readonly int _chargeAnim;
        private readonly int _executeAnim;
        private Phase _phase;
        private float _phaseTimer;
        private bool _reachedExecute;

        protected EnemyAttackStateBase(EnemyContext context, EnemyStateMachine machine, int skillIndex) : base(context, machine)
        {
            _skillIndex = skillIndex;
            _chargeAnim = Animator.StringToHash(Skill.ChargeAnim);
            _executeAnim = Animator.StringToHash(Skill.ExecuteAnim);
        }

        protected EnemyData.Skill Skill => Ctx.Data.Skills[_skillIndex];

        /// <summary>Seconds since Execute started.</summary>
        protected float ExecuteTime => _phase == Phase.Execute ? _phaseTimer : 0f;

        protected float HitTime => Skill.HitFrame / ClipFps;

        public override void Enter()
        {
            _phase = Phase.Charge;
            _phaseTimer = 0f;
            _reachedExecute = false;
            Ctx.SetHorizontalVelocity(0f);
            Ctx.Animator.Play(_chargeAnim);
            CombatFeedbackBus.EmitEnemyTelegraph(Ctx.Data.DcId, (int)Skill.Kind, Ctx.Bounds.center);
            OnChargeStart();
        }

        public override void Exit()
        {
            Ctx.Animator.SetFlash(0f);
            if (_reachedExecute)
                Ctx.StartSkillCooldown(_skillIndex);
            else
                Ctx.StartPartialSkillCooldown(_skillIndex, 0.35f, 0.35f);
        }

        public override void Tick() => Tick(Time.deltaTime);

        /// <summary>Deterministic overload for EditMode tests driving Charge / Execute / Recover timers.</summary>
        public void Tick(float deltaTime)
        {
            _phaseTimer += deltaTime;
            switch (_phase)
            {
                case Phase.Charge:
                    float flash = Mathf.Lerp(0.18f, TelegraphGlow, 0.5f + 0.5f * Mathf.Sin(_phaseTimer * TelegraphPulseHz * Mathf.PI * 2f));
                    Ctx.Animator.SetFlash(flash, Ctx.Data.GlowColor);
                    if (_phaseTimer >= Skill.Charge)
                    {
                        Ctx.Animator.SetFlash(0f);
                        _phase = Phase.Execute;
                        _phaseTimer = 0f;
                        _reachedExecute = true;
                        Ctx.BeginSwing();
                        Ctx.Animator.Play(_executeAnim);
                        CombatFeedbackBus.EmitEnemyAttack(Ctx.Data.DcId, (int)Skill.Kind, Ctx.Bounds.center);
                        // The glint marks the moment the swing begins, after the glow has charged it up.
                        if (Ctx.Vfx != null)
                        {
                            Bounds body = Ctx.Bounds;
                            Ctx.Vfx.Play(GeneratedVfx.WindupGlint, new Vector3(body.center.x + Ctx.Facing * body.extents.x, body.max.y));
                        }
                        OnExecuteStart();
                    }
                    break;
                case Phase.Execute:
                    if (ExecuteTick())
                    {
                        _phase = Phase.Recover;
                        _phaseTimer = 0f;
                        OnExecuteEnd();
                    }
                    break;
                case Phase.Recover:
                    if (_phaseTimer >= Skill.Recover)
                        Machine.ChangeState(Machine.Chase);
                    break;
            }
        }

        public override void FixedTick()
        {
            if (_phase == Phase.Execute)
                ExecuteFixedTick();
            else
                Ctx.SetHorizontalVelocity(0f);
        }

        protected virtual void OnChargeStart() { }

        protected abstract void OnExecuteStart();

        /// <summary>Return true when the execution is over.</summary>
        protected abstract bool ExecuteTick();

        protected virtual void ExecuteFixedTick() => Ctx.SetHorizontalVelocity(0f);

        protected virtual void OnExecuteEnd() { }
    }
}
