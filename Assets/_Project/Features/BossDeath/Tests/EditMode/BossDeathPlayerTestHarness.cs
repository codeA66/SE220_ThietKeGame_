using System;
using System.Reflection;
using DeadCells.Combat;
using DeadCells.Player;
using DeadCells.Player.StateMachine;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DeadCells.BossDeath.Tests
{
    public sealed class BossDeathPlayerTestHarness
    {
        public const int GroundLayer = 6;
        public const int PlayerLayer = 7;
        public const int EnemyLayer = 8;
        public const int OneWayLayer = 9;
        public const int ClimbableLayer = 10;

        public const string MovementConfigPath = "Assets/_Project/Features/Player/Data/PlayerMovementConfig.asset";
        public const string SwordDataPath = "Assets/_Project/Features/Combat/Data/Weapon_StartSword.asset";
        public const string BowDataPath = "Assets/_Project/Features/Combat/Data/Bow_StartBow.asset";
        public const string ArrowPrefabPath = "Assets/_Project/Features/Player/Prefabs/Projectile_PlayerArrow.prefab";
        public const string PlayerControllerAnimPath = "Assets/_Project/Features/Player/Animations/Player.controller";

        public GameObject PlayerGo { get; }
        public Rigidbody2D Body { get; }
        public BoxCollider2D Collider { get; }
        public Animator Animator { get; }
        public PlayerAnimatorBridge AnimatorBridge { get; }
        public PlayerController Controller { get; }
        public PlayerContext Context { get; }
        public PlayerStateMachine Machine { get; }
        public PlayerInputReader Input { get; }
        public Health Health { get; }
        public LayerMask DefaultExcludeLayers { get; }
        public LayerMask GroundAndOneWayMask { get; }

        private BossDeathPlayerTestHarness(
            GameObject playerGo,
            Rigidbody2D body,
            BoxCollider2D collider,
            Animator animator,
            PlayerAnimatorBridge animatorBridge,
            PlayerController controller,
            PlayerContext context,
            PlayerStateMachine machine,
            PlayerInputReader input,
            Health health,
            LayerMask defaultExcludeLayers,
            LayerMask groundAndOneWayMask)
        {
            PlayerGo = playerGo;
            Body = body;
            Collider = collider;
            Animator = animator;
            AnimatorBridge = animatorBridge;
            Controller = controller;
            Context = context;
            Machine = machine;
            Input = input;
            Health = health;
            DefaultExcludeLayers = defaultExcludeLayers;
            GroundAndOneWayMask = groundAndOneWayMask;
        }

        public static BossDeathPlayerTestHarness Create(Transform parent, Vector2 position)
        {
            PlayerMovementConfig config = AssetDatabase.LoadAssetAtPath<PlayerMovementConfig>(MovementConfigPath);
            WeaponData swordData = AssetDatabase.LoadAssetAtPath<WeaponData>(SwordDataPath);
            BowWeaponData bowData = AssetDatabase.LoadAssetAtPath<BowWeaponData>(BowDataPath);
            RecoverableArrow arrowPrefab = AssetDatabase.LoadAssetAtPath<RecoverableArrow>(ArrowPrefabPath);
            RuntimeAnimatorController animController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(PlayerControllerAnimPath);

            Assert.IsNotNull(config, $"Missing asset at {MovementConfigPath}");
            Assert.IsNotNull(swordData, $"Missing asset at {SwordDataPath}");
            Assert.IsNotNull(bowData, $"Missing asset at {BowDataPath}");
            Assert.IsNotNull(arrowPrefab, $"Missing asset at {ArrowPrefabPath}");
            Assert.IsNotNull(animController, $"Missing asset at {PlayerControllerAnimPath}");

            var playerGo = new GameObject("BossDeathPlayerHarness");
            playerGo.transform.SetParent(parent);
            playerGo.layer = PlayerLayer;
            playerGo.transform.position = position;

            Rigidbody2D rb = playerGo.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Dynamic;
            rb.gravityScale = config.GravityScale;
            rb.constraints = RigidbodyConstraints2D.FreezeRotation;
            rb.position = position;
            LayerMask defaultExclude = rb.excludeLayers;

            BoxCollider2D col = playerGo.AddComponent<BoxCollider2D>();
            col.size = new Vector2(0.8f, 1.54f);
            col.edgeRadius = 0.03f;
            col.offset = new Vector2(0f, 0.8f);

            var visualGo = new GameObject("Visual");
            visualGo.transform.SetParent(playerGo.transform, false);
            SpriteRenderer sr = visualGo.AddComponent<SpriteRenderer>();
            Animator animator = visualGo.AddComponent<Animator>();
            animator.runtimeAnimatorController = animController;
            animator.Rebind();
            animator.Update(0f);

            PlayerAnimatorBridge animBridge = playerGo.AddComponent<PlayerAnimatorBridge>();
            SetPrivateField(animBridge, "_animator", animator);
            InvokePrivateMethod(animBridge, "Awake");

            PlayerInputReader input = playerGo.AddComponent<PlayerInputReader>();
            Health health = playerGo.AddComponent<Health>();
            health.Initialize(100, 0f);

            PlayerBow bow = playerGo.AddComponent<PlayerBow>();
            SetPrivateField(bow, "_data", bowData);
            SetPrivateField(bow, "_arrowPrefab", arrowPrefab);

            LayerMask groundMask = (1 << GroundLayer) | (1 << OneWayLayer);

            PlayerController controller = playerGo.AddComponent<PlayerController>();
            SetPrivateField(controller, "_config", config);
            SetPrivateField(controller, "_input", input);
            SetPrivateField(controller, "_animator", animBridge);
            SetPrivateField(controller, "_sprite", sr);
            SetPrivateField(controller, "_groundMask", groundMask);
            SetPrivateField(controller, "_rollPassThroughMask", (LayerMask)(1 << EnemyLayer));
            SetPrivateField(controller, "_climbableMask", (LayerMask)(1 << ClimbableLayer));
            SetPrivateField(controller, "_health", health);
            SetPrivateField(controller, "_weapon", swordData);
            SetPrivateField(controller, "_bow", bow);
            SetPrivateField(controller, "_attackTargets", (LayerMask)(1 << EnemyLayer));
            SetPrivateField(controller, "_autoRespawn", false);

            InvokePrivateMethod(controller, "Awake");

            PlayerStateMachine machine = GetPrivateField<PlayerStateMachine>(controller, "_machine");
            return new BossDeathPlayerTestHarness(
                playerGo,
                rb,
                col,
                animator,
                animBridge,
                controller,
                controller.Context,
                machine,
                input,
                health,
                defaultExclude,
                groundMask);
        }

        public static GameObject CreateGroundBox(Transform parent, string name, int layer, Vector2 position, Vector2 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent);
            go.layer = layer;
            go.transform.position = position;
            BoxCollider2D col = go.AddComponent<BoxCollider2D>();
            col.size = size;
            return go;
        }

        public static void SetPrivateField(object target, string fieldName, object value)
        {
            FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, $"Missing private field '{fieldName}' on {target.GetType().Name}");
            field.SetValue(target, value);
        }

        public static T GetPrivateField<T>(object target, string fieldName)
        {
            FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, $"Missing private field '{fieldName}' on {target.GetType().Name}");
            return (T)field.GetValue(target);
        }

        public static void InvokePrivateMethod(object target, string methodName, params object[] args)
        {
            MethodInfo method = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(method, $"Missing private method '{methodName}' on {target.GetType().Name}");
            method.Invoke(target, args ?? Array.Empty<object>());
        }
    }
}
