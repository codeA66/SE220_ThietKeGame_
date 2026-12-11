using DeadCells.Core.Audio;
using DeadCells.Currency;
using DeadCells.Player;
using DeadCells.VFX;
using UnityEngine;

namespace DeadCells.HUD
{
    public sealed class ItemPickupFeedback : MonoBehaviour
    {
        [SerializeField] private Transform _player;
        [SerializeField] private GoldWallet _wallet;
        [SerializeField] private StarterWeaponPickup[] _weapons;
        [SerializeField] private VfxSpawner _effects;
        [SerializeField] private VfxDefinition _glint;
        [SerializeField] private AudioSource _audio;
        [SerializeField] private AudioClip _goldSound;
        [SerializeField] private AudioClip _weaponSound;

        private int _lastBalance;

        private void OnEnable()
        {
            _lastBalance = _wallet != null ? _wallet.Balance : 0;
            if (_wallet != null)
                _wallet.Changed += OnGoldCollected;
            if (_weapons != null)
            {
                foreach (var weapon in _weapons)
                    if (weapon != null)
                        weapon.Collected += OnWeaponCollected;
            }
        }

        private void OnDisable()
        {
            if (_wallet != null)
                _wallet.Changed -= OnGoldCollected;
            if (_weapons != null)
            {
                foreach (var weapon in _weapons)
                    if (weapon != null)
                        weapon.Collected -= OnWeaponCollected;
            }
        }

        private void OnGoldCollected(int balance)
        {
            int previous = _lastBalance;
            _lastBalance = balance;
            if (balance <= previous)
                return;
            if (_effects != null && _glint != null && _player != null)
                _effects.Play(_glint, _player.position + Vector3.up * 0.8f);
            if (_goldSound != null)
            {
                float pan = _player != null ? CombatAudioHub.ComputeWorldPan(_player.position) : 0f;
                if (CombatAudioHub.HasInstance)
                {
                    CombatAudioHub.PlayClip(
                        _goldSound,
                        volume: 0.68f,
                        pitchJitter: CombatAudioHub.DefaultCombatPitchJitter,
                        panStereo: pan,
                        priority: AudioPriority.Normal,
                        bus: AudioBus.SfxGameplay,
                        captionKey: "sfx_item_gold_pickup",
                        captionText: "[Gold Collected]");
                }
                else if (_audio != null)
                {
                    _audio.PlayOneShot(
                        _goldSound,
                        0.68f * AudioSettingsService.GetFallbackSourceMultiplier(AudioBus.SfxGameplay, _audio));
                }
            }
        }

        private void OnWeaponCollected(Vector3 position)
        {
            if (_effects != null && _glint != null)
                _effects.Play(_glint, position);
            if (_weaponSound != null)
            {
                float pan = CombatAudioHub.ComputeWorldPan(position);
                if (CombatAudioHub.HasInstance)
                {
                    CombatAudioHub.PlayClip(
                        _weaponSound,
                        volume: 0.78f,
                        pitchJitter: 0.03f,
                        panStereo: pan,
                        priority: AudioPriority.High,
                        bus: AudioBus.SfxGameplay,
                        captionKey: "sfx_item_weapon_pickup",
                        captionText: "[Weapon Equipped]");
                }
                else if (_audio != null)
                {
                    _audio.PlayOneShot(
                        _weaponSound,
                        0.78f * AudioSettingsService.GetFallbackSourceMultiplier(AudioBus.SfxGameplay, _audio));
                }
            }
        }
    }
}
