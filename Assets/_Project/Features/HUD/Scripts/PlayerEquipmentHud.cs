using DeadCells.Core;
using DeadCells.Combat;
using DeadCells.Player;
using UnityEngine;

namespace DeadCells.HUD
{
    [DisallowMultipleComponent]
    public sealed class PlayerEquipmentHud : MonoBehaviour
    {
        private static readonly Color ImpactSwordTint = new Color(0.55f, 0.9f, 1f, 1f);
        private static readonly Color ShortstringBowTint = new Color(1f, 0.72f, 0.9f, 1f);

        [SerializeField] private PlayerController _player;
        [SerializeField] private PlayerBow _bow;
        [SerializeField] private WeaponSlotView _swordSlot;
        [SerializeField] private WeaponSlotView _bowSlot;
        [SerializeField] private BowAmmoView _ammo;

        private PlayerWeaponLoadout _weapons;

        // Start binds after PlayerController.Awake creates the loadout and initializes the bow.
        private void Start() => Bind();

        private void OnEnable()
        {
            if (_player != null && _player.Weapons != null)
                Bind();
        }

        private void OnDisable()
        {
            if (_weapons == null)
                return;

            _weapons.Acquired -= OnSlotUpdated;
            _weapons.Changed -= OnSlotUpdated;
            _bow.AmmoChanged -= RenderAmmo;
            _weapons = null;
        }

        private void Bind()
        {
            if (_weapons != null)
                return;
            if (_player == null || _player.Weapons == null || _bow == null ||
                _swordSlot == null || _bowSlot == null || _ammo == null)
            {
                GameDebug.LogError("Assign the player, bow and equipment HUD views.", LogTopic.UI);
                return;
            }

            _weapons = _player.Weapons;
            _weapons.Acquired += OnSlotUpdated;
            _weapons.Changed += OnSlotUpdated;
            _bow.AmmoChanged += RenderAmmo;
            OnSlotUpdated(_weapons.Equipped);
        }

        private void OnSlotUpdated(PlayerWeaponSlot slot)
        {
            bool ownsSword = _weapons.Owns(PlayerWeaponSlot.Sword);
            bool impactSword = ownsSword && _weapons.SwordVariant == MeleeVariant.Impact;
            _swordSlot.Render(ownsSword, _weapons.Equipped == PlayerWeaponSlot.Sword);
            _swordSlot.SetIconTint(impactSword ? ImpactSwordTint : null);
            _swordSlot.SetWeaponDetails(
                impactSword ? "Trọng Kiếm" : "Kiếm",
                impactSword ? "[NẶNG]" : string.Empty,
                impactSword ? ImpactSwordTint : GothicUiChrome.BrightGold);

            bool ownsBow = _weapons.Owns(PlayerWeaponSlot.Bow);
            bool shortstringBow = ownsBow && _weapons.BowVariant == RangedVariant.Shortstring;
            _bowSlot.Render(ownsBow, _weapons.Equipped == PlayerWeaponSlot.Bow);
            _bowSlot.SetIconTint(shortstringBow ? ShortstringBowTint : null);
            _bowSlot.SetWeaponDetails(
                shortstringBow ? "Đoản Cung" : "Cung",
                shortstringBow ? "[NHANH]" : string.Empty,
                shortstringBow ? ShortstringBowTint : GothicUiChrome.BrightGold);

            RenderAmmo(_bow.Ammo, _bow.Data.AmmoCapacity);
        }

        private void RenderAmmo(int current, int max) =>
            _ammo.Render(_weapons.Owns(PlayerWeaponSlot.Bow), current, max);
    }
}
