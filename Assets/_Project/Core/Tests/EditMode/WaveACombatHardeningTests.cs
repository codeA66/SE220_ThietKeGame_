using System.Collections.Generic;
using System.Reflection;
using DeadCells.Combat;
using DeadCells.Core.Audio;
using DeadCells.Enemies;
using DeadCells.Enemies.States;
using DeadCells.Player;
using DeadCells.Player.StateMachine;
using DeadCells.Player.StateMachine.States;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DeadCells.Core.Tests
{
    /// <summary>
    /// Deterministic EditMode regressions for Wave A Core/Player/Enemy combat hardening (P0-3..P0-5, P1-5..P1-9, P2-1).
    /// Covers both Positive and Negative controls for every fix.
    /// </summary>
    public sealed class WaveACombatHardeningTests
    {
        private const int GroundLayer = 6;
        private const int PlayerLayer = 7;
        private const int EnemyLayer = 8;
        private const int OneWayLayer = 9;
        private const int ClimbableLayer = 10;

        private const string MovementConfigPath = "Assets/_Project/Features/Player/Data/PlayerMovementConfig.asset";
        private const string SwordDataPath = "Assets/_Project/Features/Combat/Data/Weapon_StartSword.asset";
        private const string BowDataPath = "Assets/_Project/Features/Combat/Data/Bow_StartBow.asset";
        private const string PlayerArrowPrefabPath = "Assets/_Project/Features/Player/Prefabs/Projectile_PlayerArrow.prefab";
        private const string PlayerAnimatorPath = "Assets/_Project/Features/Player/Animations/Player.controller";
        private const string ZombieAnimatorPath = "Assets/_Project/Features/Enemies/Animations/zombie/zombie.controller";

        private GameObject _root;
        private float _savedTimeScale;

        [SetUp]
        public void SetUp()
        {
            _savedTimeScale = Time.timeScale;
            Time.timeScale = 1f;
            _root = new GameObject("__WaveACombatHardeningTestRoot");
        }

        [TearDown]
        public void TearDown()
        {
            if (_root != null)
            {
                Object.DestroyImmediate(_root);
                _root = null;
            }
            Time.timeScale = _savedTimeScale;
            Physics2D.SyncTransforms();
        }

        // ==================== P0-4: HitStop ====================

        [Test]
        public void HitStop_DisabledComponentIgnoresTriggerAndSlow_AndOverlappingSlowKeepsStrongestScale()
        {
            var go = new GameObject("HitStopHost");
            go.transform.SetParent(_root.transform);
            var hitStop = go.AddComponent<HitStop>();

            try
            {
                // Negative control: disabled HitStop must never freeze or slow Time.timeScale.
                hitStop.enabled = false;
                hitStop.Trigger(0.25f);
                Assert.AreEqual(1f, Time.timeScale, 0.001f, "Disabled HitStop.Trigger must not mutate Time.timeScale.");

                hitStop.Slow(0.25f, 0.2f);
                Assert.AreEqual(1f, Time.timeScale, 0.001f, "Disabled HitStop.Slow must not mutate Time.timeScale.");

                // Positive control: enabled HitStop combines overlapping Slow() calls with Mathf.Min.
                hitStop.enabled = true;
                hitStop.Slow(0.50f, 0.25f);
                Assert.AreEqual(0.25f, Time.timeScale, 0.001f, "Initial Slow(0.25) must set Time.timeScale to 0.25.");

                hitStop.Slow(0.30f, 0.65f);
                Assert.AreEqual(0.25f, Time.timeScale, 0.001f,
                    "Overlapping weaker Slow(0.65) must not overwrite stronger active Slow(0.25).");

                hitStop.Slow(0.80f, 0.15f);
                Assert.AreEqual(0.15f, Time.timeScale, 0.001f,
                    "Overlapping stronger Slow(0.15) must tighten active Time.timeScale to 0.15.");

                // Menu pause still takes priority and restores active slow when released.
                hitStop.SetMenuPaused(true);
                Assert.IsTrue(hitStop.IsMenuPaused);
                Assert.AreEqual(0f, Time.timeScale, 0.001f, "Menu pause must override Slow with Time.timeScale == 0.");

                hitStop.SetMenuPaused(false);
                Assert.IsFalse(hitStop.IsMenuPaused);
                Assert.AreEqual(0.15f, Time.timeScale, 0.001f, "Unpausing menu must restore active slow scale.");

                // OnDisable cleanly restores Time.timeScale to 1.
                InvokePrivateMethod(hitStop, "OnDisable");
                Assert.AreEqual(1f, Time.timeScale, 0.001f, "OnDisable must restore Time.timeScale to 1.");
            }
            finally
            {
                InvokePrivateMethod(hitStop, "OnDisable");
            }
        }

        // ==================== P0-3: PlayerContext Perfect Dodge Window ====================

        [Test]
        public void PlayerContext_EndRollAndRestoreDefaultPhysics_ClearPerfectDodgeWindow()
        {
            CreateFlatGround(_root.transform, new Vector2(0f, -0.5f));
            var harness = CreatePlayerHarness(_root.transform, Vector2.zero);
            Physics2D.SyncTransforms();

            // EndRoll must close perfect dodge immediately so roll-cancel cannot leak immunity.
            harness.Context.BeginRoll();
            Assert.IsTrue(harness.Context.IsPerfectDodgeWindowOpen, "Precondition: BeginRoll opens perfect dodge window.");
            Assert.IsTrue(harness.Context.IsInvulnerable, "Precondition: BeginRoll sets IsInvulnerable.");

            harness.Context.EndRoll();
            Assert.IsFalse(harness.Context.IsPerfectDodgeWindowOpen, "EndRoll must clear _perfectDodgeUntil.");
            Assert.IsFalse(harness.Context.IsInvulnerable, "EndRoll must clear IsInvulnerable.");
            Assert.IsFalse(harness.Context.TryRegisterPerfectDodge(), "Perfect dodge must not register after EndRoll.");

            // RestoreDefaultPhysics must also clear perfect dodge.
            harness.Context.BeginRoll();
            Assert.IsTrue(harness.Context.IsPerfectDodgeWindowOpen);

            harness.Context.RestoreDefaultPhysics();
            Assert.IsFalse(harness.Context.IsPerfectDodgeWindowOpen, "RestoreDefaultPhysics must clear _perfectDodgeUntil.");
            Assert.IsFalse(harness.Context.IsInvulnerable, "RestoreDefaultPhysics must clear IsInvulnerable.");
            Assert.IsFalse(harness.Context.TryRegisterPerfectDodge(), "Perfect dodge must not register after RestoreDefaultPhysics.");
        }

        // ==================== P0-5 + P1-6 + P2-1: Hurtbox, RecoverableArrow, PlayerBow ====================

        [Test]
        public void RecoverableArrow_SkipsDeadHurtbox_AndUsesHurtboxCachedRenderer()
        {
            LayerMask enemyMask = 1 << EnemyLayer;
            LayerMask groundMask = (1 << GroundLayer) | (1 << OneWayLayer);
            var bow = CreateBowHarness(_root.transform, Vector2.zero, enemyMask, groundMask);

            // Dead enemy standing in front of a living enemy.
            CreateEnemyTarget(_root.transform, "DeadBlocker", new Vector2(2.2f, 0f),
                new Vector2(0f, 1f), new Vector2(1f, 2f), out var deadHealth, out _);
            deadHealth.TakeDamage(new DamageInfo(9999, 1, 0f, 0f, false, _root));
            Assert.IsFalse(deadHealth.IsAlive, "Precondition: front enemy must be dead.");

            var liveGo = CreateEnemyTarget(_root.transform, "LiveTargetBehind", new Vector2(4.2f, 0f),
                new Vector2(0f, 1f), new Vector2(1f, 2f), out var liveHealth, out var liveSprite);
            var liveHurtbox = liveGo.GetComponent<Hurtbox>();
            Assert.AreSame(liveSprite, liveHurtbox.CachedRenderer, "Hurtbox.CachedRenderer must resolve target SpriteRenderer.");

            Physics2D.SyncTransforms();

            Assert.IsTrue(bow.TryFire(Vector2.zero, 1, crouching: false, bow.GetNextShot()));
            var activeArrows = GetPrivateField<List<RecoverableArrow>>(bow, "_activeArrows");
            Assert.AreEqual(1, activeArrows.Count);
            var arrow = activeArrows[0];

            StepActiveArrowsFixed(bow, 25);

            Assert.Less(liveHealth.Current, liveHealth.Max,
                "Arrow must pass through dead enemy hurtbox and damage living enemy behind it.");
            Assert.IsTrue(arrow.IsEmbeddedIn(liveHealth), "Arrow must embed in living enemy behind dead hurtbox.");

            float beforeFlipX = arrow.transform.position.x;
            liveSprite.flipX = true;
            arrow.Tick(0.02f);
            Assert.AreNotEqual(beforeFlipX, arrow.transform.position.x,
                "Embedded arrow must mirror position via Hurtbox.CachedRenderer when victim flips.");
        }

        [Test]
        public void PlayerBow_PointBlankShotHitsCloseEnemy_PreservesWallOcclusion_AndMovesDrawSfxToState()
        {
            LayerMask enemyMask = 1 << EnemyLayer;
            LayerMask groundMask = (1 << GroundLayer) | (1 << OneWayLayer);
            CreateFlatGround(_root.transform, new Vector2(0f, -0.5f));
            var harness = CreatePlayerHarness(_root.transform, Vector2.zero);

            // P2-1: GetNextShot must not play BowDraw SFX; entering PlayerBowAttackState must play it.
            var hubGo = new GameObject("AudioHub");
            hubGo.transform.SetParent(_root.transform);
            var hub = hubGo.AddComponent<CombatAudioHub>();
            try
            {
                InvokePrivateMethod(hub, "Awake");
                AudioClip bowDrawClip = ProceduralSfxLibrary.GetClip(SfxId.BowDraw);

                harness.Context.Bow.GetNextShot();
                Assert.IsFalse(AnyNonLoopSourceHasClip(hub, bowDrawClip),
                    "PlayerBow.GetNextShot() must be side-effect-free and not play SfxId.BowDraw.");

                harness.Controller.Weapons.Equip(PlayerWeaponSlot.Bow);
                harness.Machine.ForceChangeState(harness.Machine.BowAttack);
                Assert.IsTrue(AnyNonLoopSourceHasClip(hub, bowDrawClip),
                    "Entering PlayerBowAttackState must explicitly play SfxId.BowDraw.");
                harness.Machine.ForceChangeState(harness.Machine.Idle);
            }
            finally
            {
                InvokePrivateMethod(hub, "OnDestroy");
                Object.DestroyImmediate(hubGo);
            }

            // Point-blank enemy standing inside the 0.90625u muzzle blindspot (x = 0.35u).
            var closeGo = CreateEnemyTarget(_root.transform, "PointBlankEnemy", new Vector2(0.35f, 0f),
                new Vector2(0f, 0.9f), new Vector2(0.6f, 1.8f), out var closeHealth, out _);
            Physics2D.SyncTransforms();

            Assert.IsTrue(harness.Context.Bow.TryFire(Vector2.zero, 1, crouching: false, harness.Context.Bow.GetNextShot()));
            StepActiveArrowsFixed(harness.Context.Bow, 10);
            Assert.Less(closeHealth.Current, closeHealth.Max,
                "Point-blank standing enemy inside muzzle offset must be hit by PlayerBow.TryFire.");

            // Negative control: enemy behind a solid wall within muzzle offset must NOT be hit.
            Object.DestroyImmediate(closeGo);
            harness.Context.Bow.ResetShots();

            CreateBoxCollider(_root.transform, "ThinWall", GroundLayer, new Vector2(0.35f, 1.0f), new Vector2(0.15f, 2.0f));
            CreateEnemyTarget(_root.transform, "WalledCloseEnemy", new Vector2(0.80f, 0f),
                new Vector2(0f, 0.9f), new Vector2(0.5f, 1.8f), out var walledHealth, out _);
            Physics2D.SyncTransforms();

            int worldHits = 0;
            harness.Context.Bow.ArrowWorldHit += (_, _, _) => worldHits++;
            Assert.IsTrue(harness.Context.Bow.TryFire(Vector2.zero, 1, crouching: false, harness.Context.Bow.GetNextShot()));
            StepActiveArrowsFixed(harness.Context.Bow, 10);

            Assert.AreEqual(walledHealth.Max, walledHealth.Current,
                "Solid wall between player and close enemy must still block point-blank bow shots.");
            Assert.AreEqual(1, worldHits, "Wall-blocked point-blank shot must register a world wall impact.");
        }

        // ==================== P1-5: Attack Combo Carry, Swap Gating, Bow Buffer, Stagger Guard ====================

        [Test]
        public void PlayerAttackState_PreHitRollDoesNotAdvanceCombo_AndPostHitRollDoes()
        {
            CreateFlatGround(_root.transform, new Vector2(0f, -0.5f));
            var harness = CreatePlayerHarness(_root.transform, Vector2.zero);
            Physics2D.SyncTransforms();
            harness.Context.RefreshFrame();

            // Pre-hit roll-cancel on Hit 2 must NOT advance carry to Hit 3 finisher.
            harness.Context.PendingComboIndex = 2;
            harness.Machine.ForceChangeState(harness.Machine.Attack);
            var attack = (PlayerAttackState)harness.Machine.Current;

            SetInput(harness.Input, nameof(PlayerInputReader.RollPressed), true);
            attack.Tick(0.005f);
            SetInput(harness.Input, nameof(PlayerInputReader.RollPressed), false);

            Assert.AreSame(harness.Machine.Roll, harness.Machine.Current, "Roll input must cancel Attack into Roll.");
            harness.Machine.ForceChangeState(harness.Machine.Idle);
            Assert.AreEqual(2, harness.Context.TakeComboStartIndex(),
                "Pre-hit roll-cancel on Hit 2 must keep combo index at 2 instead of skipping to Hit 3 finisher.");

            // Positive control: post-hit roll-cancel on Hit 2 advances carry to Hit 3.
            SetPrivateField(harness.Context, "_rollReadyTime", float.NegativeInfinity);
            harness.Context.PendingComboIndex = 2;
            harness.Machine.ForceChangeState(harness.Machine.Attack);
            var strike1 = harness.Context.Combat.MeleeWeapon.GetStrike(1);
            float speed = strike1.AnimSpeed > 0f ? strike1.AnimSpeed : 1f;
            float hitTime = strike1.HitFrame / 30f / speed;

            attack.Tick(hitTime + 0.01f);
            SetInput(harness.Input, nameof(PlayerInputReader.RollPressed), true);
            attack.Tick(0.005f);
            SetInput(harness.Input, nameof(PlayerInputReader.RollPressed), false);

            Assert.AreSame(harness.Machine.Roll, harness.Machine.Current);
            harness.Machine.ForceChangeState(harness.Machine.Idle);
            Assert.AreEqual(3, harness.Context.TakeComboStartIndex(),
                "Post-hit roll-cancel on Hit 2 must advance combo carry to Hit 3.");
        }

        [Test]
        public void PlayerController_BlocksSwapDuringAttackActiveAndBowRecovery_BuffersLateCharge_AndGuardsStagger()
        {
            CreateFlatGround(_root.transform, new Vector2(0f, -0.5f));
            var harness = CreatePlayerHarness(_root.transform, Vector2.zero);
            Physics2D.SyncTransforms();
            harness.Context.RefreshFrame();

            // 1. Melee attack blocks weapon swap during active hit window, allows once chain threshold passes.
            harness.Context.PendingComboIndex = 1;
            harness.Machine.ForceChangeState(harness.Machine.Attack);
            var attack = (PlayerAttackState)harness.Machine.Current;
            var strike0 = harness.Context.Combat.MeleeWeapon.GetStrike(0);
            float speed = strike0.AnimSpeed > 0f ? strike0.AnimSpeed : 1f;
            float hitTime = strike0.HitFrame / 30f / speed;
            float duration = harness.Context.Animator.GetClipLength(strike0.ClipName) / speed;

            attack.Tick(hitTime + 0.01f); // Inside ActiveHitWindow
            SetInput(harness.Input, nameof(PlayerInputReader.EquipBowPressed), true);
            InvokePrivateMethod(harness.Controller, "UpdateWeaponSelection");
            SetInput(harness.Input, nameof(PlayerInputReader.EquipBowPressed), false);
            Assert.AreEqual(PlayerWeaponSlot.Sword, harness.Controller.Weapons.Equipped,
                "Weapon swap must be blocked during PlayerAttackState active hit window.");

            float clearTime = Mathf.Min(
                duration * 0.95f,
                Mathf.Max(hitTime + 0.07f, duration * harness.Context.Config.ComboChainNormalizedTime + 0.01f));
            attack.Tick(clearTime - (hitTime + 0.01f));
            Assert.AreSame(harness.Machine.Attack, harness.Machine.Current,
                "Precondition: player must still be in Attack state past active window and chain threshold.");
            SetInput(harness.Input, nameof(PlayerInputReader.EquipBowPressed), true);
            InvokePrivateMethod(harness.Controller, "UpdateWeaponSelection");
            SetInput(harness.Input, nameof(PlayerInputReader.EquipBowPressed), false);
            Assert.AreEqual(PlayerWeaponSlot.Bow, harness.Controller.Weapons.Equipped,
                "Weapon swap must succeed once PlayerAttackState clears active window and chain threshold.");

            // 2. Bow attack blocks swap during post-shot recovery and buffers late-charge AttackPressed.
            harness.Context.Bow.ResetShots();
            harness.Machine.ForceChangeState(harness.Machine.BowAttack);
            var bowState = (PlayerBowAttackState)harness.Machine.Current;
            var shot0 = harness.Context.Bow.Data.GetShot(0);

            // Late charge (>= 50% ChargeTime) buffers the next shot.
            SetInput(harness.Input, nameof(PlayerInputReader.AttackPressed), true);
            bowState.Tick(shot0.ChargeTime * 0.6f);
            SetInput(harness.Input, nameof(PlayerInputReader.AttackPressed), false);

            // Finish charge -> fires first arrow and enters recovery.
            bowState.Tick(shot0.ChargeTime * 0.5f);
            Assert.AreEqual(harness.Context.Bow.Data.AmmoCapacity - 1, harness.Context.Bow.Ammo,
                "Bow must have fired shot 1.");
            Assert.IsFalse(bowState.CanWeaponSwapCancel,
                "BowAttackState.CanWeaponSwapCancel must be false during post-shot recovery.");

            SetInput(harness.Input, nameof(PlayerInputReader.EquipSwordPressed), true);
            InvokePrivateMethod(harness.Controller, "UpdateWeaponSelection");
            SetInput(harness.Input, nameof(PlayerInputReader.EquipSwordPressed), false);
            Assert.AreEqual(PlayerWeaponSlot.Bow, harness.Controller.Weapons.Equipped,
                "Weapon swap must be blocked during BowAttackState post-shot recovery.");
            Assert.AreSame(harness.Machine.BowAttack, harness.Machine.Current);

            // Complete recovery -> buffered late-charge press must automatically begin drawing shot 2.
            // Simulate Time.time advancing past Shot 0 Cooldown in EditMode.
            SetPrivateField(harness.Context.Bow, "_readyAt", float.NegativeInfinity);
            float recovery = GetPrivateField<float>(bowState, "_recoveryDuration");
            bowState.Tick(recovery + 0.02f);
            Assert.AreSame(harness.Machine.BowAttack, harness.Machine.Current,
                "Late-charge AttackPressed must buffer and transition directly into drawing shot 2.");
            Assert.IsTrue(bowState.CanWeaponSwapCancel,
                "Second shot draw phase (pre-release) allows weapon swap cancel cleanly.");

            // 3. PlayerController.Stagger must not overwrite a longer active stun in PlayerHurtState.
            harness.Machine.ForceChangeState(harness.Machine.Idle);
            harness.Context.Combat.LastDamageTaken = new DamageInfo(10, 1, 4f, 1.0f, false, _root);
            harness.Machine.ForceChangeState(harness.Machine.Hurt);
            var hurtState = (PlayerHurtState)harness.Machine.Current;
            hurtState.Tick(0.1f); // 0.9s remaining
            Assert.AreEqual(0.9f, hurtState.RemainingLockTime, 0.01f);

            int staggerEvents = 0;
            harness.Controller.Staggered += _ => staggerEvents++;
            harness.Controller.Stagger(0.3f, -1);
            Assert.AreEqual(0, staggerEvents, "Shorter Stagger(0.3s) must not overwrite 0.9s remaining PlayerHurtState stun.");
            Assert.AreEqual(0.9f, hurtState.RemainingLockTime, 0.01f, "Remaining hurt stun lock must remain intact.");

            // Once remaining lock drops below incoming stagger duration, Stagger applies normally.
            hurtState.Tick(0.75f); // 0.15s remaining
            harness.Controller.Stagger(0.4f, -1);
            Assert.AreEqual(1, staggerEvents, "Longer Stagger(0.4s) must apply when remaining hurt lock is shorter (0.15s).");
            Assert.AreEqual(0.4f, hurtState.RemainingLockTime, 0.01f);
        }

        // ==================== P1-7: PlayerStompState Gravity Restore ====================

        [Test]
        public void PlayerStompState_RestoresGravityScaleImmediatelyUponLanding()
        {
            CreateFlatGround(_root.transform, new Vector2(0f, -0.5f));
            var harness = CreatePlayerHarness(_root.transform, Vector2.zero);
            var body = harness.Controller.GetComponent<Rigidbody2D>();
            Physics2D.SyncTransforms();
            harness.Context.RefreshFrame();

            harness.Machine.ForceChangeState(harness.Machine.Stomp);
            var stomp = (PlayerStompState)harness.Machine.Current;
            Assert.AreEqual(0f, body.gravityScale, 0.001f, "Precondition: Stomp dive zeroes gravityScale.");

            // First tick lands on ground while still staying inside StompLandDuration.
            stomp.Tick(0.01f);
            Assert.AreSame(harness.Machine.Stomp, harness.Machine.Current,
                "Player must remain in PlayerStompState during landing lock.");
            Assert.AreEqual(harness.Context.Config.GravityScale, body.gravityScale, 0.001f,
                "GravityScale must be restored immediately when _landed becomes true.");
        }

        // ==================== P1-8: Trigger-Ignoring Combat LOS ====================

        [Test]
        public void TriggerOnGroundLayer_DoesNotBlockHitQueryBowOrGrenadeLOS_OrStopStraightEnemyArrow()
        {
            LayerMask enemyMask = 1 << EnemyLayer;
            LayerMask playerMask = 1 << PlayerLayer;
            LayerMask groundMask = (1 << GroundLayer) | (1 << OneWayLayer);

            // Trigger collider placed on GroundLayer directly between attacker (0,0) and target (3,0).
            var triggerWall = CreateBoxCollider(_root.transform, "GroundTriggerZone", GroundLayer, new Vector2(1.5f, 1.0f), new Vector2(0.5f, 4.0f));
            triggerWall.isTrigger = true;

            // 1. HitQuery ignores Ground trigger.
            CreateEnemyTarget(_root.transform, "MeleeTarget", new Vector2(2.2f, 0f),
                new Vector2(0f, 1f), new Vector2(0.8f, 1.6f), out var meleeHealth, out _);
            Physics2D.SyncTransforms();

            var query = new HitQuery(enemyMask, 1 << GroundLayer);
            Assert.AreEqual(1, query.Strike(new Vector2(1.5f, 1.0f), new Vector2(3.0f, 2.0f),
                new DamageInfo(15, 1, 0f, 0f, false, _root), lineOfSightOrigin: new Vector2(0f, 1.0f)),
                "Trigger collider on Ground layer must not block HitQuery LOS.");

            // Negative control: solid wall blocks HitQuery.
            triggerWall.isTrigger = false;
            Physics2D.SyncTransforms();
            query.ResetSwing();
            Assert.AreEqual(0, query.Strike(new Vector2(1.5f, 1.0f), new Vector2(3.0f, 2.0f),
                new DamageInfo(15, 1, 0f, 0f, false, _root), lineOfSightOrigin: new Vector2(0f, 1.0f)),
                "Solid collider on Ground layer must block HitQuery LOS.");

            // 2. PlayerBow ignores Ground trigger in ResolveAimDirection.
            // Remove sub-test 1 melee target so FlyingTarget is the sole aim candidate.
            Object.DestroyImmediate(meleeHealth.gameObject);
            triggerWall.isTrigger = true;
            var bow = CreateBowHarness(_root.transform, Vector2.zero, enemyMask, groundMask);
            Vector2 origin = bow.Data.GetMuzzleOffset(crouching: false);
            CreateEnemyTarget(_root.transform, "FlyingTarget", origin + new Vector2(4.0f, 2.5f),
                Vector2.zero, new Vector2(1f, 1f), out _, out _);
            // Move trigger wall onto the diagonal between origin and flying target.
            triggerWall.transform.position = origin + new Vector2(2.0f, 1.25f);
            Physics2D.SyncTransforms();

            Vector2 aimThroughTrigger = bow.ResolveAimDirection(origin, Vector2.zero, 1, crouching: false);
            Assert.Greater(aimThroughTrigger.y, 0.2f, "Trigger collider on Ground layer must not occlude PlayerBow aim LOS.");

            triggerWall.isTrigger = false;
            Physics2D.SyncTransforms();
            Vector2 aimBlockedBySolid = bow.ResolveAimDirection(origin, Vector2.zero, 1, crouching: false);
            Assert.AreEqual(0f, aimBlockedBySolid.y, 0.001f, "Solid collider on Ground layer must occlude PlayerBow aim LOS.");

            // 3. Grenade Projectile.Explode ignores Ground trigger.
            triggerWall.isTrigger = true;
            triggerWall.transform.position = new Vector2(1.0f, 0f);
            CreatePlayerTarget(_root.transform, "BlastVictim", new Vector2(1.8f, 0f), new Vector2(0.6f, 1.4f), out var blastHealth);

            var grenade = CreateProjectile(_root.transform, "Grenade", Projectile.Mode.Lob, playerMask, groundMask, out _, out _);
            grenade.LaunchLob(Vector2.zero, Vector2.zero, 20, 0.5f, 2.9f, null, _root);
            Physics2D.SyncTransforms();
            InvokePrivateMethod(grenade, "Explode");
            Assert.AreEqual(80, blastHealth.Current, "Trigger on Ground layer must not block grenade Explode LOS.");

            // 4. Straight Projectile.OnTriggerEnter2D ignores Ground trigger, stops on solid Ground.
            var arrow = CreateProjectile(_root.transform, "EnemyArrow", Projectile.Mode.Straight, playerMask, groundMask, out _, out bool[] releasedFlag);
            arrow.LaunchStraight(Vector2.zero, new Vector2(10f, 0f), 12, 2f, _root);
            InvokePrivateMethod(arrow, "OnTriggerEnter2D", triggerWall);
            Assert.IsTrue(arrow.IsLive, "Straight enemy arrow must ignore trigger collider on Ground layer.");
            Assert.IsFalse(releasedFlag[0]);

            triggerWall.isTrigger = false;
            InvokePrivateMethod(arrow, "OnTriggerEnter2D", triggerWall);
            Assert.IsFalse(arrow.IsLive, "Straight enemy arrow must stop on non-trigger collider on Ground layer.");
            Assert.IsTrue(releasedFlag[0]);
        }

        // ==================== P1-9: Enemy Mob Attack Mechanics & Swept Arrow ====================

        [Test]
        public void EnemyChase_EnforcesVerticalReachForMeleeAndDash_WhileAllowingGrenadeAcrossPlatforms()
        {
            LayerMask groundMask = (1 << GroundLayer) | (1 << OneWayLayer);
            LayerMask targetMask = 1 << PlayerLayer;
            CreateFlatGround(_root.transform, new Vector2(0f, -0.5f));

            var playerGo = new GameObject("Player");
            playerGo.transform.SetParent(_root.transform);
            playerGo.layer = PlayerLayer;
            playerGo.transform.position = new Vector3(0.8f, 2.5f, 0f); // High platform: dy = 2.5u > HitHeight 1.65u

            EnemyData meleeData = null;
            EnemyData grenadeData = null;
            try
            {
                var meleeSkills = new[]
                {
                    new EnemyData.Skill(EnemyAttackKind.Melee, minRangeCells: 0f, maxRangeCells: 2f, hitHeightCells: 2.2f),
                    new EnemyData.Skill(EnemyAttackKind.Dash, minRangeCells: 0f, maxRangeCells: 6f, hitHeightCells: 2.2f)
                };
                var meleeCtx = CreateEnemyContext(_root.transform, Vector2.zero, groundMask, targetMask, out _, out _, out meleeData, meleeSkills);
                meleeCtx.Player = playerGo.transform;
                meleeCtx.Face(1);
                var meleeMachine = new EnemyStateMachine(meleeCtx);
                meleeMachine.ForceChangeState(meleeMachine.Chase);

                Physics2D.SyncTransforms();
                meleeCtx.RefreshFrame();
                ((EnemyChaseState)meleeMachine.Chase).Tick(0.05f);
                Assert.AreSame(meleeMachine.Chase, meleeMachine.Current,
                    "Enemy must not pick Melee or Dash when player is 2.5u above on an upper platform.");

                // Positive control: same floor (dy = 0) picks Melee immediately.
                playerGo.transform.position = new Vector3(0.8f, 0f, 0f);
                Physics2D.SyncTransforms();
                ((EnemyChaseState)meleeMachine.Chase).Tick(0.05f);
                Assert.AreSame(meleeMachine.Skills[0], meleeMachine.Current,
                    "Enemy must pick Melee when player is on the same floor within HitHeight.");

                // Grenade still fires across vertical platform separation.
                playerGo.transform.position = new Vector3(3.0f, 2.5f, 0f);
                var grenadeSkills = new[]
                {
                    new EnemyData.Skill(EnemyAttackKind.Grenade, minRangeCells: 0f, maxRangeCells: 12f, hitHeightCells: 0f)
                };
                var grenadeCtx = CreateEnemyContext(_root.transform, Vector2.zero, groundMask, targetMask, out _, out _, out grenadeData, grenadeSkills);
                grenadeCtx.Player = playerGo.transform;
                grenadeCtx.Face(1);
                var grenadeMachine = new EnemyStateMachine(grenadeCtx);
                grenadeMachine.ForceChangeState(grenadeMachine.Chase);
                Physics2D.SyncTransforms();
                grenadeCtx.RefreshFrame();

                ((EnemyChaseState)grenadeMachine.Chase).Tick(0.05f);
                Assert.AreSame(grenadeMachine.Skills[0], grenadeMachine.Current,
                    "Grenadier must still pick Grenade across vertical elevation differences.");
            }
            finally
            {
                if (meleeData != null) Object.DestroyImmediate(meleeData);
                if (grenadeData != null) Object.DestroyImmediate(grenadeData);
            }
        }

        [Test]
        public void EnemyStunState_RespectsTurnDelayOnRearFlankHit()
        {
            LayerMask groundMask = (1 << GroundLayer) | (1 << OneWayLayer);
            LayerMask targetMask = 1 << PlayerLayer;
            CreateFlatGround(_root.transform, new Vector2(0f, -0.5f));

            EnemyData data = null;
            try
            {
                var ctx = CreateEnemyContext(_root.transform, Vector2.zero, groundMask, targetMask, out _, out _, out data);
                SetPrivateField(data, "_turnDelay", 0.6f);
                ctx.Face(1);
                Physics2D.SyncTransforms();
                ctx.RefreshFrame();

                var stun = (EnemyStunState)new EnemyStateMachine(ctx).Stun;
                // Hit coming from behind pushes enemy in +1 direction (attacker is to the left).
                ctx.LastDamage = new DamageInfo(20, direction: 1, knockback: 4f, stun: 0.25f, isCritical: false, source: _root);
                stun.Enter();
                Assert.AreEqual(1, ctx.Facing,
                    "Enemy with TurnDelay > 0 (Shieldbearer) must not snap-turn 180 degrees in EnemyStunState.Enter().");

                // Negative control: TurnDelay == 0 still snaps toward attacker.
                SetPrivateField(data, "_turnDelay", 0f);
                stun.Enter();
                Assert.AreEqual(-1, ctx.Facing,
                    "Enemy with TurnDelay == 0 must still turn to face attacker in EnemyStunState.Enter().");
            }
            finally
            {
                if (data != null) Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void EnemyLunge_PreservesHorizontalVelocityAtApexOverFlatFloor()
        {
            LayerMask groundMask = (1 << GroundLayer) | (1 << OneWayLayer);
            LayerMask targetMask = 1 << PlayerLayer;
            CreateFlatGround(_root.transform, new Vector2(0f, -0.5f));

            var playerGo = new GameObject("Player");
            playerGo.transform.SetParent(_root.transform);
            playerGo.layer = PlayerLayer;
            playerGo.transform.position = new Vector3(4.0f, 0f, 0f);

            EnemyData data = null;
            try
            {
                var skills = new[]
                {
                    new EnemyData.Skill(EnemyAttackKind.Lunge, charge: 0f, recover: 0.2f, travelCells: 6f, travelDuration: 0.5f, lungeUpSpeed: 6f)
                };
                var ctx = CreateEnemyContext(_root.transform, Vector2.zero, groundMask, targetMask, out var enemyGo, out var rb, out data, skills);
                ctx.Player = playerGo.transform;
                ctx.Face(1);

                var machine = new EnemyStateMachine(ctx);
                var lunge = (EnemyLungeAttackState)machine.Skills[0];
                lunge.Enter();
                lunge.Tick(0.01f); // Enter Execute

                // Place enemy mid-air at jump apex (y = 0.85u, vy = 0) above continuous flat floor.
                enemyGo.transform.position = new Vector3(0.5f, 0.85f, 0f);
                rb.position = new Vector2(0.5f, 0.85f);
                ctx.SetVelocity(new Vector2(6f, 0f));
                Physics2D.SyncTransforms();
                ctx.RefreshFrame();
                Assert.IsFalse(ctx.IsGrounded, "Precondition: enemy at jump apex is airborne.");
                Assert.IsFalse(ctx.IsGroundAhead(1), "Precondition: short 0.6u ledge probe misses floor from 0.85u apex.");

                lunge.FixedTick();
                Assert.Greater(ctx.Velocity.x, 1f,
                    "Airborne EnemyLungeAttackState at apex over flat ground must not zero horizontal velocity.");
            }
            finally
            {
                if (data != null) Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void EnemyGrenade_NeverThrowsBackwardsAndClampsHorizontalSpeed()
        {
            LayerMask groundMask = (1 << GroundLayer) | (1 << OneWayLayer);
            LayerMask targetMask = 1 << PlayerLayer;
            CreateFlatGround(_root.transform, new Vector2(0f, -0.5f));

            var playerGo = new GameObject("Player");
            playerGo.transform.SetParent(_root.transform);
            playerGo.layer = PlayerLayer;
            playerGo.transform.position = new Vector3(3.0f, 0f, 0f);

            var spawnerGo = new GameObject("ProjectileSpawner");
            spawnerGo.transform.SetParent(_root.transform);
            var spawner = spawnerGo.AddComponent<ProjectileSpawner>();
            SetPrivateField(spawner, "_prewarm", System.Array.Empty<Projectile>());
            SetPrivateField(spawner, "_targets", targetMask);
            SetPrivateField(spawner, "_ground", groundMask);

            var grenadePrefab = CreateProjectile(_root.transform, "GrenadeTemplate", Projectile.Mode.Lob, playerMask: targetMask, groundMask: groundMask, out _, out _);
            grenadePrefab.gameObject.SetActive(false);

            EnemyData data = null;
            try
            {
                var skills = new[]
                {
                    new EnemyData.Skill(
                        EnemyAttackKind.Grenade,
                        charge: 0.2f,
                        recover: 0.2f,
                        hitFrame: 0,
                        projectilePrefab: grenadePrefab,
                        projectileCount: 3,
                        fuseTime: 1.5f,
                        blastRadiusCells: 2.9f,
                        landingSpreadCells: 1.5f)
                };
                var ctx = CreateEnemyContext(_root.transform, Vector2.zero, groundMask, targetMask, out _, out _, out data, skills);
                ctx.Player = playerGo.transform;
                ctx.Projectiles = spawner;
                ctx.Face(1);

                var machine = new EnemyStateMachine(ctx);
                var grenadeState = (EnemyGrenadeAttackState)machine.Skills[0];
                grenadeState.Enter(); // Locks facing = +1 toward player at x = +3

                // Player rolls behind Grenadier before throw executes!
                playerGo.transform.position = new Vector3(-5.0f, 0f, 0f);
                grenadeState.Tick(0.25f); // Charge -> Execute
                grenadeState.Tick(0.05f); // Throw

                var launched = spawnerGo.GetComponentsInChildren<Projectile>(includeInactive: true);
                Assert.AreEqual(3, launched.Length, "Grenadier must throw 3 grenades.");
                foreach (var p in launched)
                {
                    var rb = p.GetComponent<Rigidbody2D>();
                    Assert.Greater(rb.linearVelocity.x, 0f,
                        "Grenadier facing +1 must never throw grenades backwards through its own back.");
                }

                // Extreme distance target clamps horizontal speed cleanly (<= 14 u/s).
                // Return previous grenades cleanly to the spawner pool before re-throwing.
                foreach (var p in launched)
                    p.gameObject.SetActive(false);
                playerGo.transform.position = new Vector3(80.0f, 0f, 0f);
                grenadeState.Enter();
                grenadeState.Tick(0.25f);
                grenadeState.Tick(0.05f);

                var farLaunched = spawnerGo.GetComponentsInChildren<Projectile>(includeInactive: false);
                Assert.AreEqual(3, farLaunched.Length);
                foreach (var p in farLaunched)
                {
                    var rb = p.GetComponent<Rigidbody2D>();
                    Assert.Greater(rb.linearVelocity.x, 0f);
                    Assert.LessOrEqual(rb.linearVelocity.x, 14.01f,
                        "Grenade horizontal throw speed must be clamped cleanly.");
                }
            }
            finally
            {
                if (data != null) Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void EnemyDashAttack_TransitionsEarlyToRecoverWhenStoppedAtWall()
        {
            LayerMask groundMask = (1 << GroundLayer) | (1 << OneWayLayer);
            LayerMask targetMask = 1 << PlayerLayer;
            CreateFlatGround(_root.transform, new Vector2(0f, -0.5f));
            // Solid wall directly in front of enemy (x = 0.50).
            CreateBoxCollider(_root.transform, "BlockingWall", GroundLayer, new Vector2(0.75f, 1.0f), new Vector2(0.5f, 2.0f));

            EnemyData data = null;
            try
            {
                var skills = new[]
                {
                    new EnemyData.Skill(EnemyAttackKind.Dash, charge: 0f, recover: 0.2f, travelCells: 8f, travelDuration: 0.6f)
                };
                var ctx = CreateEnemyContext(_root.transform, Vector2.zero, groundMask, targetMask, out _, out _, out data, skills);
                ctx.Face(1);
                Physics2D.SyncTransforms();
                ctx.RefreshFrame();

                var machine = new EnemyStateMachine(ctx);
                var dash = (EnemyDashAttackState)machine.Skills[0];
                machine.ForceChangeState(dash);

                dash.Tick(0.01f); // Charge (0f) -> Execute
                dash.FixedTick(); // Hits wall -> _stopped = true
                Assert.AreEqual(0f, ctx.Velocity.x, 0.001f, "Dash hitting wall must zero velocity.");

                // Far earlier than TravelDuration (0.6s): ExecuteTick must transition to Recover and then Chase.
                dash.Tick(0.02f); // Execute -> Recover
                dash.Tick(0.25f); // Recover (0.2f) -> Chase
                Assert.AreSame(machine.Chase, machine.Current,
                    "Stopped EnemyDashAttackState must transition early to Recover -> Chase instead of stalling for TravelDuration.");
            }
            finally
            {
                if (data != null) Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void ProjectileStraight_SweptFixedUpdate_CatchesThinWallAndTarget_WhilePassingThroughRollingPlayer()
        {
            LayerMask playerMask = 1 << PlayerLayer;
            LayerMask groundMask = (1 << GroundLayer) | (1 << OneWayLayer);

            // 1. High-speed arrow catches thin wall before player behind it.
            var wall = CreateBoxCollider(_root.transform, "ThinWall", GroundLayer, new Vector2(0.45f, 0f), new Vector2(0.05f, 2f));
            CreatePlayerTarget(_root.transform, "PlayerBehindWall", new Vector2(0.85f, 0f), new Vector2(0.4f, 1.4f), out var behindWallHealth);
            var arrow1 = CreateProjectile(_root.transform, "FastArrowWall", Projectile.Mode.Straight, playerMask, groundMask, out _, out bool[] released1);
            arrow1.LaunchStraight(Vector2.zero, new Vector2(60f, 0f), 15, 2f, _root); // 1.2u/step > thin wall
            Physics2D.SyncTransforms();

            InvokePrivateMethod(arrow1, "FixedUpdate");
            Assert.IsFalse(arrow1.IsLive, "Swept straight arrow must catch thin solid wall within fixed step.");
            Assert.IsTrue(released1[0]);
            Assert.AreEqual(behindWallHealth.Max, behindWallHealth.Current, "Player behind thin wall must not take damage.");

            // 2. Without wall, swept straight arrow passes through rolling player, then damages vulnerable player.
            Object.DestroyImmediate(wall.gameObject);
            behindWallHealth.DamageFilter = _ => false;
            var arrow2 = CreateProjectile(_root.transform, "FastArrowRoll", Projectile.Mode.Straight, playerMask, groundMask, out _, out bool[] released2);
            arrow2.LaunchStraight(Vector2.zero, new Vector2(60f, 0f), 15, 2f, _root);
            Physics2D.SyncTransforms();

            InvokePrivateMethod(arrow2, "FixedUpdate");
            Assert.IsTrue(arrow2.IsLive, "Swept straight arrow must pass through invulnerable rolling player.");
            Assert.IsFalse(released2[0]);
            Assert.AreEqual(behindWallHealth.Max, behindWallHealth.Current);

            behindWallHealth.DamageFilter = null;
            InvokePrivateMethod(arrow2, "FixedUpdate");
            Assert.IsFalse(arrow2.IsLive, "Swept straight arrow must hit vulnerable player within fixed step.");
            Assert.IsTrue(released2[0]);
            Assert.AreEqual(behindWallHealth.Max - 15, behindWallHealth.Current);
        }

        // ==================== Helpers ====================

        private readonly struct PlayerHarness
        {
            public readonly PlayerController Controller;
            public readonly PlayerContext Context;
            public readonly PlayerStateMachine Machine;
            public readonly PlayerInputReader Input;

            public PlayerHarness(PlayerController controller, PlayerContext context, PlayerStateMachine machine, PlayerInputReader input)
            {
                Controller = controller;
                Context = context;
                Machine = machine;
                Input = input;
            }
        }

        private static PlayerHarness CreatePlayerHarness(Transform parent, Vector2 position)
        {
            var config = AssetDatabase.LoadAssetAtPath<PlayerMovementConfig>(MovementConfigPath);
            var swordData = AssetDatabase.LoadAssetAtPath<WeaponData>(SwordDataPath);
            var bowData = AssetDatabase.LoadAssetAtPath<BowWeaponData>(BowDataPath);
            var arrowPrefab = AssetDatabase.LoadAssetAtPath<RecoverableArrow>(PlayerArrowPrefabPath);
            var animController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(PlayerAnimatorPath);

            Assert.IsNotNull(config);
            Assert.IsNotNull(swordData);
            Assert.IsNotNull(bowData);
            Assert.IsNotNull(arrowPrefab);
            Assert.IsNotNull(animController);

            var playerGo = new GameObject("PlayerHarness");
            playerGo.transform.SetParent(parent);
            playerGo.layer = PlayerLayer;
            playerGo.transform.position = position;

            var rb = playerGo.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Dynamic;
            rb.gravityScale = config.GravityScale;
            rb.constraints = RigidbodyConstraints2D.FreezeRotation;
            rb.position = position;

            var col = playerGo.AddComponent<BoxCollider2D>();
            col.size = new Vector2(0.8f, 1.6f);
            col.offset = new Vector2(0f, 0.8f);

            var visualGo = new GameObject("Visual");
            visualGo.transform.SetParent(playerGo.transform, false);
            var sr = visualGo.AddComponent<SpriteRenderer>();
            var animator = visualGo.AddComponent<Animator>();
            animator.runtimeAnimatorController = animController;
            animator.Rebind();
            animator.Update(0f);

            var animBridge = playerGo.AddComponent<PlayerAnimatorBridge>();
            SetPrivateField(animBridge, "_animator", animator);
            InvokePrivateMethod(animBridge, "Awake");

            var input = playerGo.AddComponent<PlayerInputReader>();
            var health = playerGo.AddComponent<Health>();
            health.RestoreFull();

            var bow = playerGo.AddComponent<PlayerBow>();
            SetPrivateField(bow, "_data", bowData);
            SetPrivateField(bow, "_arrowPrefab", arrowPrefab);

            var controller = playerGo.AddComponent<PlayerController>();
            SetPrivateField(controller, "_config", config);
            SetPrivateField(controller, "_input", input);
            SetPrivateField(controller, "_animator", animBridge);
            SetPrivateField(controller, "_sprite", sr);
            SetPrivateField(controller, "_groundMask", (LayerMask)((1 << GroundLayer) | (1 << OneWayLayer)));
            SetPrivateField(controller, "_rollPassThroughMask", (LayerMask)(1 << EnemyLayer));
            SetPrivateField(controller, "_climbableMask", (LayerMask)(1 << ClimbableLayer));
            SetPrivateField(controller, "_health", health);
            SetPrivateField(controller, "_weapon", swordData);
            SetPrivateField(controller, "_bow", bow);
            SetPrivateField(controller, "_attackTargets", (LayerMask)(1 << EnemyLayer));
            SetPrivateField(controller, "_autoRespawn", false);

            InvokePrivateMethod(controller, "Awake");
            var machine = GetPrivateField<PlayerStateMachine>(controller, "_machine");
            return new PlayerHarness(controller, controller.Context, machine, input);
        }

        private static PlayerBow CreateBowHarness(Transform parent, Vector2 position, LayerMask enemyMask, LayerMask groundMask)
        {
            var bowData = AssetDatabase.LoadAssetAtPath<BowWeaponData>(BowDataPath);
            var arrowPrefab = AssetDatabase.LoadAssetAtPath<RecoverableArrow>(PlayerArrowPrefabPath);
            Assert.IsNotNull(bowData);
            Assert.IsNotNull(arrowPrefab);

            var go = new GameObject("BowHarness");
            go.transform.SetParent(parent);
            go.layer = PlayerLayer;
            go.transform.position = position;

            var health = go.AddComponent<Health>();
            health.RestoreFull();
            var stats = new PlayerRunStats(health);

            var bow = go.AddComponent<PlayerBow>();
            SetPrivateField(bow, "_data", bowData);
            SetPrivateField(bow, "_arrowPrefab", arrowPrefab);
            bow.Initialize(enemyMask, groundMask, stats);
            return bow;
        }

        private static EnemyContext CreateEnemyContext(
            Transform parent,
            Vector2 position,
            LayerMask groundMask,
            LayerMask targetMask,
            out GameObject enemyGo,
            out Rigidbody2D rb,
            out EnemyData data,
            EnemyData.Skill[] skills = null)
        {
            enemyGo = new GameObject("EnemyHarness");
            enemyGo.transform.SetParent(parent);
            enemyGo.layer = EnemyLayer;
            enemyGo.transform.position = position;

            rb = enemyGo.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Dynamic;
            rb.gravityScale = 0f;
            rb.position = position;

            var col = enemyGo.AddComponent<BoxCollider2D>();
            col.size = new Vector2(0.8f, 1.5f);
            col.offset = new Vector2(0f, 0.75f);

            var sr = enemyGo.AddComponent<SpriteRenderer>();
            var animator = enemyGo.AddComponent<Animator>();
            var animController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ZombieAnimatorPath);
            if (animController != null)
            {
                animator.runtimeAnimatorController = animController;
                animator.Rebind();
                animator.Update(0f);
            }

            var enemyAnim = enemyGo.AddComponent<EnemyAnimator>();
            SetPrivateField(enemyAnim, "_animator", animator);
            SetPrivateField(enemyAnim, "_renderer", sr);
            InvokePrivateMethod(enemyAnim, "Awake");

            var health = enemyGo.AddComponent<Health>();
            health.RestoreFull();

            data = ScriptableObject.CreateInstance<EnemyData>();
            if (skills != null)
                SetPrivateField(data, "_skills", skills);

            return new EnemyContext(rb, col, enemyAnim, health, data, groundMask, targetMask);
        }

        private static Projectile CreateProjectile(
            Transform parent,
            string name,
            Projectile.Mode mode,
            LayerMask playerMask,
            LayerMask groundMask,
            out Rigidbody2D rb,
            out bool[] releasedFlag)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent);
            go.layer = EnemyLayer;

            rb = go.AddComponent<Rigidbody2D>();
            rb.bodyType = mode == Projectile.Mode.Straight ? RigidbodyType2D.Kinematic : RigidbodyType2D.Dynamic;

            var col = go.AddComponent<BoxCollider2D>();
            col.isTrigger = mode == Projectile.Mode.Straight;
            col.size = mode == Projectile.Mode.Straight ? new Vector2(0.6f, 0.12f) : new Vector2(0.25f, 0.25f);

            var sr = go.AddComponent<SpriteRenderer>();
            var projectile = go.AddComponent<Projectile>();
            SetPrivateField(projectile, "_mode", mode);
            SetPrivateField(projectile, "_renderer", sr);

            var flag = new[] { false };
            releasedFlag = flag;
            projectile.Setup(_ => flag[0] = true, vfx: null, targets: playerMask, ground: groundMask);
            return projectile;
        }

        private static GameObject CreateEnemyTarget(
            Transform parent,
            string name,
            Vector2 position,
            Vector2 colliderOffset,
            Vector2 colliderSize,
            out Health health,
            out SpriteRenderer spriteRenderer)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent);
            go.layer = EnemyLayer;
            go.transform.position = position;

            var col = go.AddComponent<BoxCollider2D>();
            col.offset = colliderOffset;
            col.size = colliderSize;

            health = go.AddComponent<Health>();
            health.Initialize(100, 0f);

            var hurtbox = go.AddComponent<Hurtbox>();
            SetPrivateField(hurtbox, "_health", health);

            var visual = new GameObject("Visual");
            visual.transform.SetParent(go.transform, false);
            spriteRenderer = visual.AddComponent<SpriteRenderer>();
            return go;
        }

        private static BoxCollider2D CreatePlayerTarget(
            Transform parent,
            string name,
            Vector2 position,
            Vector2 size,
            out Health health)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent);
            go.layer = PlayerLayer;
            go.transform.position = position;

            health = go.AddComponent<Health>();
            health.Initialize(100, 0f);

            var col = go.AddComponent<BoxCollider2D>();
            col.isTrigger = true;
            col.size = size;

            var hurtbox = go.AddComponent<Hurtbox>();
            SetPrivateField(hurtbox, "_health", health);
            return col;
        }

        private static BoxCollider2D CreateFlatGround(Transform parent, Vector2 position) =>
            CreateBoxCollider(parent, "FlatGround", GroundLayer, position, new Vector2(24f, 1f));

        private static BoxCollider2D CreateBoxCollider(Transform parent, string name, int layer, Vector2 position, Vector2 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent);
            go.layer = layer;
            go.transform.position = position;
            var col = go.AddComponent<BoxCollider2D>();
            col.size = size;
            return col;
        }

        private static void StepActiveArrowsFixed(PlayerBow bow, int steps)
        {
            var activeArrows = GetPrivateField<List<RecoverableArrow>>(bow, "_activeArrows");
            for (int step = 0; step < steps; step++)
            {
                if (activeArrows.Count == 0)
                    break;
                foreach (var arrow in activeArrows.ToArray())
                {
                    if (arrow != null && arrow.gameObject.activeSelf)
                        InvokePrivateMethod(arrow, "FixedUpdate");
                }
            }
        }

        private static bool AnyNonLoopSourceHasClip(CombatAudioHub hub, AudioClip clip)
        {
            foreach (var src in hub.GetComponentsInChildren<AudioSource>(true))
            {
                if (!src.loop && src.clip == clip)
                    return true;
            }
            return false;
        }

        private static void SetPrivateField(object target, string fieldName, object value)
        {
            var field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, $"Missing private field {target.GetType().Name}.{fieldName}");
            field.SetValue(target, value);
        }

        private static T GetPrivateField<T>(object target, string fieldName)
        {
            var field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, $"Missing private field {target.GetType().Name}.{fieldName}");
            return (T)field.GetValue(target);
        }

        private static void InvokePrivateMethod(object target, string methodName, params object[] args)
        {
            var method = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(method, $"Missing private method {target.GetType().Name}.{methodName}");
            method.Invoke(target, args);
        }

        private static void SetInput(PlayerInputReader input, string propertyName, object value)
        {
            var prop = typeof(PlayerInputReader).GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public);
            Assert.IsNotNull(prop, $"Missing property PlayerInputReader.{propertyName}");
            prop.SetValue(input, value);
        }
    }
}
