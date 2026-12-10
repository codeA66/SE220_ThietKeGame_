using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Visual contract implemented by SoulOrbEntity (T08) so DeathSoulTracker drives 0..6 orbiting souls
    /// and 60 Hz Ultimate spiral convergence into Bip001 Spine2 without per-frame allocations.
    /// </summary>
    public interface ISoulOrbVisual
    {
        GameObject GameObject { get; }
        void ConfigureOrb(int slotIndex, int totalSlots, Vector2 spawnPos, Vector2 bossCenterPos, BossDeathData data);
        void UpdateSlotCount(int slotIndex, int totalSlots);
        void BeginSpiral(float spiralDurationSeconds);
        void TickOrb(float dt, Vector2 bossCenterPos, Vector2 chestWorldPos);
    }

    /// <summary>
    /// Tracks stolen Hero souls (0..6) orbiting Boss Death and coordinates their SoulUltimate spiral.
    /// Works both headlessly in core FSM tests and with live SoulOrbEntity instances once wired.
    /// </summary>
    public sealed class DeathSoulTracker
    {
        private readonly BossDeathData _data;
        private readonly List<ISoulOrbVisual> _orbs = new List<ISoulOrbVisual>(8);
        private float _sharedPhaseAngleRad;

        public Func<int, Vector2, ISoulOrbVisual> OrbSpawner { get; set; }
        public Action<ISoulOrbVisual> OrbReleaser { get; set; }

        public int MaxSouls => _data != null ? _data.SoulsRequired : 6;
        public int SoulLevel { get; private set; }
        public bool IsFull => SoulLevel >= MaxSouls;
        public bool IsSpiraling { get; private set; }
        public IReadOnlyList<ISoulOrbVisual> ActiveOrbs => _orbs;

        public DeathSoulTracker(BossDeathData data)
        {
            _data = data;
        }

        public int StealSoul(int count, Vector2 heroHeadPos, Vector2 bossCenterPos = default)
        {
            if (count <= 0 || IsFull)
            {
                return 0;
            }

            int targetLevel = Mathf.Min(MaxSouls, SoulLevel + count);
            int added = targetLevel - SoulLevel;
            float dropUnits = _data != null ? _data.Ultimate.OrbSpawnDropUnits : (18f / 32f);
            Vector2 spawnOrigin = new Vector2(heroHeadPos.x, heroHeadPos.y - dropUnits);

            for (int i = 0; i < added; i++)
            {
                int slotIndex = SoulLevel;
                SoulLevel++;
                if (OrbSpawner != null)
                {
                    ISoulOrbVisual orb = OrbSpawner(slotIndex, spawnOrigin);
                    if (orb != null)
                    {
                        orb.ConfigureOrb(slotIndex, MaxSouls, spawnOrigin, bossCenterPos, _data);
                        if (orb is SoulOrbEntity soulOrb)
                        {
                            soulOrb.SetPhaseAngle(_sharedPhaseAngleRad);
                        }

                        _orbs.Add(orb);
                    }
                }
            }

            RebalanceOrbSlots();
            return added;
        }

        public void BeginUltimateSpiral(float durationSeconds)
        {
            IsSpiraling = true;
            for (int i = 0; i < _orbs.Count; i++)
            {
                if (_orbs[i] != null && _orbs[i].GameObject != null)
                {
                    _orbs[i].BeginSpiral(durationSeconds);
                }
            }
        }

        public void TickOrbs(float dt, Vector2 bossCenterPos, Vector2 chestWorldPos)
        {
            if (dt <= 0f || _orbs.Count == 0)
            {
                return;
            }

            float angularSpeed = IsSpiraling
                ? (_data != null ? _data.Ultimate.OrbSpiralAngularSpeedRadPerSec : SoulOrbEntity.DefaultSpiralAngularSpeedRadPerSec)
                : (_data != null ? _data.Ultimate.OrbNormalAngularSpeedRadPerSec : SoulOrbEntity.DefaultNormalAngularSpeedRadPerSec);
            _sharedPhaseAngleRad += angularSpeed * dt;

            for (int i = _orbs.Count - 1; i >= 0; i--)
            {
                ISoulOrbVisual orb = _orbs[i];
                if (orb == null || orb.GameObject == null)
                {
                    _orbs.RemoveAt(i);
                    continue;
                }

                orb.TickOrb(dt, bossCenterPos, chestWorldPos);
            }
        }

        public void ClearAll()
        {
            SoulLevel = 0;
            IsSpiraling = false;
            _sharedPhaseAngleRad = 0f;

            for (int i = _orbs.Count - 1; i >= 0; i--)
            {
                ISoulOrbVisual orb = _orbs[i];
                if (orb != null && orb.GameObject != null)
                {
                    if (OrbReleaser != null)
                    {
                        OrbReleaser(orb);
                    }
                    else
                    {
                        DestroySafe(orb.GameObject);
                    }
                }
            }

            _orbs.Clear();
        }

        private void RebalanceOrbSlots()
        {
            int count = _orbs.Count;
            int totalSlots = Mathf.Max(MaxSouls, count);
            for (int i = 0; i < count; i++)
            {
                if (_orbs[i] != null && _orbs[i].GameObject != null)
                {
                    _orbs[i].UpdateSlotCount(i, totalSlots);
                }
            }
        }

        private static void DestroySafe(GameObject obj)
        {
            if (obj == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(obj);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(obj);
            }
        }
    }
}
