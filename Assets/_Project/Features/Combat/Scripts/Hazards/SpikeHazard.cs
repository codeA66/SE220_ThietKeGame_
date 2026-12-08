using System.Collections.Generic;
using UnityEngine;

namespace DeadCells.Combat.Hazards
{
    /// <summary>
    /// Floor spikes. Damages every Hurtbox standing in the trigger, with a per-target cooldown.
    /// DC data: TrapSpikesHero 22 dmg / 2 s, TrapSpikesMob 25 dmg / 0.2 s.
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class SpikeHazard : MonoBehaviour
    {
        [SerializeField] private LayerMask _heroLayers;
        [SerializeField, Min(0)] private int _heroDamage = 22;
        [SerializeField, Min(0.05f)] private float _heroCooldown = 2f;
        [SerializeField, Min(0)] private int _mobDamage = 25;
        [SerializeField, Min(0.05f)] private float _mobCooldown = 0.2f;
        [SerializeField, Min(0f)] private float _knockUpBump = 4f;

        private readonly Dictionary<IDamageable, float> _nextHitTime = new();

        private void Awake() => GetComponent<Collider2D>().isTrigger = true;

        private void OnTriggerStay2D(Collider2D other)
        {
            if (!other.TryGetComponent(out Hurtbox hurtbox) || hurtbox.Target == null || !hurtbox.Target.IsAlive)
                return;

            var target = hurtbox.Target;
            if (_nextHitTime.TryGetValue(target, out float next) && Time.time < next)
                return;

            bool isHero = (_heroLayers.value & (1 << other.gameObject.layer)) != 0;
            int damage = isHero ? _heroDamage : _mobDamage;
            int direction = other.transform.position.x >= transform.position.x ? 1 : -1;
            var info = new DamageInfo(damage, direction, _knockUpBump, 0f, false, gameObject);
            if (target.TakeDamage(info))
                _nextHitTime[target] = Time.time + (isHero ? _heroCooldown : _mobCooldown);
        }
    }
}
