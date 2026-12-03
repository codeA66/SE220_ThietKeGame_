using System;
using DeadCells.Combat;

namespace DeadCells.Player
{
    public enum PlayerWeaponSlot { Sword, Bow, None }

    /// <summary>Owns the two starter slots and their current selection.</summary>
    public sealed class PlayerWeaponLoadout
    {
        public readonly struct Progress
        {
            public readonly bool HasSword;
            public readonly bool HasBow;
            public readonly PlayerWeaponSlot Equipped;
            public readonly MeleeVariant SwordVariant;
            public readonly RangedVariant BowVariant;

            public Progress(bool hasSword, bool hasBow, PlayerWeaponSlot equipped,
                MeleeVariant swordVariant = MeleeVariant.Standard, RangedVariant bowVariant = RangedVariant.Standard)
            {
                HasSword = hasSword;
                HasBow = hasBow;
                Equipped = equipped;
                SwordVariant = swordVariant;
                BowVariant = bowVariant;
            }
        }

        private bool _hasSword;
        private bool _hasBow;

        public PlayerWeaponSlot Equipped { get; private set; }
        public MeleeVariant SwordVariant { get; private set; }
        public RangedVariant BowVariant { get; private set; }
        public event Action<PlayerWeaponSlot> Acquired;
        public event Action<PlayerWeaponSlot> Changed;

        public PlayerWeaponLoadout(bool startWithWeapons)
        {
            _hasSword = _hasBow = startWithWeapons;
            Equipped = startWithWeapons ? PlayerWeaponSlot.Sword : PlayerWeaponSlot.None;
        }

        public bool Owns(PlayerWeaponSlot slot) => slot switch
        {
            PlayerWeaponSlot.Sword => _hasSword,
            PlayerWeaponSlot.Bow => _hasBow,
            _ => false
        };

        public Progress CaptureProgress() => new Progress(_hasSword, _hasBow, Equipped, SwordVariant, BowVariant);

        public void RestoreProgress(Progress progress)
        {
            _hasSword = progress.HasSword;
            _hasBow = progress.HasBow;
            SwordVariant = _hasSword && progress.SwordVariant == MeleeVariant.Impact ? MeleeVariant.Impact : MeleeVariant.Standard;
            BowVariant = _hasBow && progress.BowVariant == RangedVariant.Shortstring ? RangedVariant.Shortstring : RangedVariant.Standard;
            Equipped = Owns(progress.Equipped) ? progress.Equipped : PlayerWeaponSlot.None;
            Changed?.Invoke(Equipped);
        }

        public bool TryEquipImpactSword()
        {
            if (!_hasSword || SwordVariant == MeleeVariant.Impact)
                return false;

            SwordVariant = MeleeVariant.Impact;
            Equipped = PlayerWeaponSlot.Sword;
            Changed?.Invoke(Equipped);
            return true;
        }

        public bool TryAcquire(PlayerWeaponSlot slot)
        {
            if (Owns(slot))
                return false;
            switch (slot)
            {
                case PlayerWeaponSlot.Sword: _hasSword = true; break;
                case PlayerWeaponSlot.Bow: _hasBow = true; break;
                default: return false;
            }

            if (Equipped == PlayerWeaponSlot.None)
                Equip(slot);
            Acquired?.Invoke(slot);
            return true;
        }

        public bool TryEquipShortstringBow()
        {
            if (!_hasBow || BowVariant == RangedVariant.Shortstring)
                return false;

            BowVariant = RangedVariant.Shortstring;
            Equipped = PlayerWeaponSlot.Bow;
            Changed?.Invoke(Equipped);
            return true;
        }

        public bool Equip(PlayerWeaponSlot slot)
        {
            if (Equipped == slot || !Owns(slot))
                return false;
            Equipped = slot;
            Changed?.Invoke(slot);
            return true;
        }
    }
}
