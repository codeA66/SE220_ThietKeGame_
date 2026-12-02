using System;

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

            public Progress(bool hasSword, bool hasBow, PlayerWeaponSlot equipped)
            {
                HasSword = hasSword;
                HasBow = hasBow;
                Equipped = equipped;
            }
        }

        private bool _hasSword;
        private bool _hasBow;

        public PlayerWeaponSlot Equipped { get; private set; }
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

        public Progress CaptureProgress() => new Progress(_hasSword, _hasBow, Equipped);

        public void RestoreProgress(Progress progress)
        {
            _hasSword = progress.HasSword;
            _hasBow = progress.HasBow;
            Equipped = Owns(progress.Equipped) ? progress.Equipped : PlayerWeaponSlot.None;
            Changed?.Invoke(Equipped);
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
