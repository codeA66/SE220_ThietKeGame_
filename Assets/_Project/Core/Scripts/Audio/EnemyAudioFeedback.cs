using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeadCells.Core.Audio
{
    /// <summary>
    /// Static combat feedback audio subscriber bridging <see cref="CombatFeedbackBus"/> events
    /// (enemy telegraphs, archetype attacks, enemy defeats, player crits, and rally heals)
    /// into <see cref="CombatAudioHub.PlayClip"/> with priority voice stealing, horizontal pan,
    /// and localized Vietnamese closed captions.
    /// Null-safe in EditMode and cleanly reset across domain reload / no-domain-reload Play sessions.
    /// </summary>
    public static class EnemyAudioFeedback
    {
        public const string TelegraphResourcePath = "Enemies/sfx_enemy_telegraph_01";
        public const string ZombieClawResourcePath = "Enemies/sfx_enemy_zombie_claw_01";
        public const string ZombieLungeResourcePath = "Enemies/sfx_enemy_zombie_lunge_01";
        public const string RatPounceResourcePath = "Enemies/sfx_enemy_rat_pounce_01";
        public const string ShieldDashResourcePath = "Enemies/sfx_enemy_shield_dash_01";
        public const string ArcherShootResourcePath = "Enemies/sfx_enemy_archer_shoot_01";
        public const string GrenadierThrowResourcePath = "Enemies/sfx_enemy_grenadier_throw_01";
        public const string EnemyDeathResourcePath = "Enemies/sfx_enemy_death_01";
        public const string CritChimeResourcePath = "Enemies/sfx_combat_crit_chime_01";
        public const string RallyHealResourcePath = "Enemies/sfx_combat_rally_heal_01";

        // Matches DeadCells.Enemies.EnemyAttackKind ordinals without creating a Core -> Enemies asmdef dependency.
        private const int AttackKindMelee = 0;
        private const int AttackKindLunge = 1;
        private const int AttackKindDash = 2;
        private const int AttackKindShoot = 3;
        private const int AttackKindGrenade = 4;

        private static readonly Dictionary<string, AudioClip> s_clipCache = new Dictionary<string, AudioClip>(StringComparer.Ordinal);
        private static bool s_registered;

        public static bool IsRegistered => s_registered;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            if (s_registered)
            {
                CombatFeedbackBus.EnemyTelegraphTriggered -= HandleEnemyTelegraph;
                CombatFeedbackBus.EnemyAttackExecuted -= HandleEnemyAttack;
                CombatFeedbackBus.EnemyDefeated -= HandleEnemyDefeated;
                CombatFeedbackBus.PlayerCritLanded -= HandlePlayerCritLanded;
                CombatFeedbackBus.PlayerRallyHealed -= HandlePlayerRallyHealed;
                s_registered = false;
            }

            s_clipCache.Clear();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void EnsureRegistered()
        {
            CombatFeedbackBus.EnemyTelegraphTriggered -= HandleEnemyTelegraph;
            CombatFeedbackBus.EnemyAttackExecuted -= HandleEnemyAttack;
            CombatFeedbackBus.EnemyDefeated -= HandleEnemyDefeated;
            CombatFeedbackBus.PlayerCritLanded -= HandlePlayerCritLanded;
            CombatFeedbackBus.PlayerRallyHealed -= HandlePlayerRallyHealed;

            s_registered = true;
            CombatFeedbackBus.EnemyTelegraphTriggered += HandleEnemyTelegraph;
            CombatFeedbackBus.EnemyAttackExecuted += HandleEnemyAttack;
            CombatFeedbackBus.EnemyDefeated += HandleEnemyDefeated;
            CombatFeedbackBus.PlayerCritLanded += HandlePlayerCritLanded;
            CombatFeedbackBus.PlayerRallyHealed += HandlePlayerRallyHealed;
        }

        public static string ResolveAttackResourcePath(string enemyDcId, int attackKindInt)
        {
            switch (attackKindInt)
            {
                case AttackKindMelee:
                    return ZombieClawResourcePath;
                case AttackKindLunge:
                    return string.Equals(enemyDcId, "Rat", StringComparison.OrdinalIgnoreCase)
                        ? RatPounceResourcePath
                        : ZombieLungeResourcePath;
                case AttackKindDash:
                    return ShieldDashResourcePath;
                case AttackKindShoot:
                    return ArcherShootResourcePath;
                case AttackKindGrenade:
                    return GrenadierThrowResourcePath;
                default:
                    return ZombieClawResourcePath;
            }
        }

        private static void HandleEnemyTelegraph(string enemyDcId, int attackKindInt, Vector3 worldPosition)
        {
            AudioClip clip = LoadClip(TelegraphResourcePath);
            if (clip == null)
                return;

            float pan = CombatAudioHub.ComputeWorldPan(worldPosition);
            float pitchBase = ResolveTelegraphPitchBase(enemyDcId, attackKindInt);
            CombatAudioHub.PlayClip(
                clip,
                volume: 0.78f,
                pitchJitter: 0.04f,
                panStereo: pan,
                priority: AudioPriority.Critical,
                bus: AudioBus.SfxGameplay,
                captionKey: "sfx_enemy_telegraph",
                captionText: "[Địch chuẩn bị tấn công]",
                pitchBase: pitchBase);
        }

        private static void HandleEnemyAttack(string enemyDcId, int attackKindInt, Vector3 worldPosition)
        {
            string resourcePath = ResolveAttackResourcePath(enemyDcId, attackKindInt);
            AudioClip clip = LoadClip(resourcePath);
            if (clip == null)
                return;

            float pan = CombatAudioHub.ComputeWorldPan(worldPosition);
            CombatAudioHub.PlayClip(
                clip,
                volume: 0.82f,
                pitchJitter: CombatAudioHub.DefaultCombatPitchJitter,
                panStereo: pan,
                priority: AudioPriority.High,
                bus: AudioBus.SfxGameplay,
                captionKey: ResolveAttackCaptionKey(enemyDcId, attackKindInt),
                captionText: "[Địch tấn công]");
        }

        private static void HandleEnemyDefeated(string enemyDcId, Vector3 worldPosition)
        {
            AudioClip clip = LoadClip(EnemyDeathResourcePath);
            if (clip == null)
                return;

            float pan = CombatAudioHub.ComputeWorldPan(worldPosition);
            float pitchBase = string.Equals(enemyDcId, "Rat", StringComparison.OrdinalIgnoreCase) ? 1.14f : 1.0f;
            CombatAudioHub.PlayClip(
                clip,
                volume: 0.85f,
                pitchJitter: CombatAudioHub.DefaultCombatPitchJitter,
                panStereo: pan,
                priority: AudioPriority.High,
                bus: AudioBus.SfxGameplay,
                captionKey: "sfx_enemy_death",
                captionText: "[Hạ gục kẻ địch]",
                pitchBase: pitchBase);
        }

        private static void HandlePlayerCritLanded(Vector3 worldPosition, bool isFatal)
        {
            AudioClip clip = LoadClip(CritChimeResourcePath);
            if (clip == null)
                return;

            float pan = CombatAudioHub.ComputeWorldPan(worldPosition);
            CombatAudioHub.PlayClip(
                clip,
                volume: isFatal ? 0.92f : 0.84f,
                pitchJitter: 0.03f,
                panStereo: pan,
                priority: AudioPriority.High,
                bus: AudioBus.SfxGameplay,
                captionKey: "sfx_combat_crit_chime",
                captionText: "[Đòn chí mạng]",
                pitchBase: isFatal ? 1.06f : 1.0f);
        }

        private static void HandlePlayerRallyHealed(Vector3 worldPosition, int healedAmount)
        {
            if (healedAmount <= 0)
                return;

            AudioClip clip = LoadClip(RallyHealResourcePath);
            if (clip == null)
                return;

            float pan = CombatAudioHub.ComputeWorldPan(worldPosition);
            CombatAudioHub.PlayClip(
                clip,
                volume: 0.72f,
                pitchJitter: 0.03f,
                panStereo: pan,
                priority: AudioPriority.Normal,
                bus: AudioBus.SfxGameplay,
                captionKey: "sfx_combat_rally_heal",
                captionText: "[Hồi máu phản công]");
        }

        private static AudioClip LoadClip(string resourcePath)
        {
            if (string.IsNullOrEmpty(resourcePath))
                return null;

            if (s_clipCache.TryGetValue(resourcePath, out AudioClip cached) && cached != null)
                return cached;

            AudioClip loaded = Resources.Load<AudioClip>(resourcePath);
            if (loaded != null)
                s_clipCache[resourcePath] = loaded;

            return loaded;
        }

        private static float ResolveTelegraphPitchBase(string enemyDcId, int attackKindInt)
        {
            if (string.Equals(enemyDcId, "Rat", StringComparison.OrdinalIgnoreCase))
                return 1.12f;
            if (string.Equals(enemyDcId, "Shield", StringComparison.OrdinalIgnoreCase) || attackKindInt == AttackKindDash)
                return 0.90f;
            if (attackKindInt == AttackKindGrenade)
                return 0.94f;
            if (attackKindInt == AttackKindShoot)
                return 1.04f;
            return 1.0f;
        }

        private static string ResolveAttackCaptionKey(string enemyDcId, int attackKindInt)
        {
            switch (attackKindInt)
            {
                case AttackKindMelee:
                    return "sfx_enemy_zombie_claw";
                case AttackKindLunge:
                    return string.Equals(enemyDcId, "Rat", StringComparison.OrdinalIgnoreCase)
                        ? "sfx_enemy_rat_pounce"
                        : "sfx_enemy_zombie_lunge";
                case AttackKindDash:
                    return "sfx_enemy_shield_dash";
                case AttackKindShoot:
                    return "sfx_enemy_archer_shoot";
                case AttackKindGrenade:
                    return "sfx_enemy_grenadier_throw";
                default:
                    return "sfx_enemy_attack";
            }
        }
    }
}
