using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;

namespace DeadCells.MainMenu.Editor
{
    /// <summary>
    /// Builds Assets/_Project/Scenes/MainMenu.unity with a live 24-PPU gothic Bellwell prison sanctuary
    /// backdrop, URP 2D warm/cool lighting, ACES Post-Process Volume, AudioListener, and properly bound
    /// InputSystemUIInputModule, placing MainMenu.unity at EditorBuildSettings index 0.
    /// </summary>
    public static class MainMenuSceneBuilder
    {
        private const string ScenePath = "Assets/_Project/Scenes/MainMenu.unity";
        private const string InputActionsPath = "Assets/_Project/Settings/Input/InputSystem_Actions.inputactions";
        private const string PostProcessProfilePath = "Assets/_Project/Settings/DeadCells_PostProcessProfile.asset";
        private const string PrisonSpritesDir = "Assets/_Project/Art/Environment/Prison/Sprites/";
        private const string EnvMaterialsDir = "Assets/_Project/Art/Materials/Environment/";

        private static readonly Color CameraClearColor = new Color32(8, 12, 18, 255); // #080C12

        public static void CreateFromCli()
        {
            Create();
        }

        [MenuItem("DeadCells/Create Main Menu Scene")]
        private static void Create()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            BuildCameraAndPostProcess();
            BuildEventSystem();
            BuildAtmosphericPrisonBackdrop();
            BuildMainMenuRoot();

            EditorSceneManager.SaveScene(scene, ScenePath);

            var scenes = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            Debug.Log($"Main menu scene saved to {ScenePath} and set as build index 0.");
        }

        private static void BuildCameraAndPostProcess()
        {
            var cameraObject = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener))
            {
                tag = "MainCamera"
            };
            cameraObject.transform.position = new Vector3(0f, 0f, -10f);

            var camera = cameraObject.GetComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 7.5f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = CameraClearColor;
            camera.allowHDR = true;

            Type uacdType = ResolveUrpType(
                "UnityEngine.Rendering.Universal.UniversalAdditionalCameraData",
                "Unity.RenderPipelines.Universal.Runtime",
                "Unity.RenderPipelines.Universal.2D.Runtime");
            if (uacdType != null)
            {
                Component uacd = cameraObject.AddComponent(uacdType);
                var so = new SerializedObject(uacd);
                SetBoolProperty(so, "m_RenderPostProcessing", true);
                SetBoolProperty(so, "m_AllowHDROutput", true);
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            Type volumeType = ResolveUrpType(
                "UnityEngine.Rendering.Volume",
                "Unity.RenderPipelines.Core.Runtime");
            UnityEngine.Object profile = AssetDatabase.LoadMainAssetAtPath(PostProcessProfilePath);
            if (volumeType != null && profile != null)
            {
                var volumeGo = new GameObject("Global PostProcess Volume");
                Component volume = volumeGo.AddComponent(volumeType);
                var so = new SerializedObject(volume);
                SetBoolProperty(so, "m_IsGlobal", true);
                SetFloatProperty(so, "weight", 1f);
                SetFloatProperty(so, "priority", 0f);
                SerializedProperty profileProp = so.FindProperty("sharedProfile");
                if (profileProp != null)
                    profileProp.objectReferenceValue = profile;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void BuildEventSystem()
        {
            var eventSystemGo = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            var uiModule = eventSystemGo.GetComponent<InputSystemUIInputModule>();
            uiModule.deselectOnBackgroundClick = false;

            var inputActions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsPath);
            if (inputActions != null)
            {
                uiModule.actionsAsset = inputActions;
                BindUiInputModuleActions(uiModule, inputActions);

                var so = new SerializedObject(uiModule);
                SerializedProperty actionsProp = so.FindProperty("m_ActionsAsset");
                if (actionsProp != null)
                    actionsProp.objectReferenceValue = inputActions;
                SetBoolProperty(so, "m_DeselectOnBackgroundClick", false);
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            else
            {
                var so = new SerializedObject(uiModule);
                SetBoolProperty(so, "m_DeselectOnBackgroundClick", false);
                so.ApplyModifiedPropertiesWithoutUndo();
                Debug.LogWarning($"[MainMenuSceneBuilder] InputActionAsset not found at {InputActionsPath}.");
            }
        }

        private static void BindUiInputModuleActions(InputSystemUIInputModule uiModule, InputActionAsset actions)
        {
            InputActionMap uiMap = actions.FindActionMap("UI", throwIfNotFound: false);
            if (uiMap == null)
                return;

            InputActionReference[] allRefs = AssetDatabase.LoadAllAssetsAtPath(InputActionsPath)
                .OfType<InputActionReference>()
                .ToArray();

            InputActionReference FindRef(string actionName) =>
                allRefs.FirstOrDefault(r => r != null && r.action != null && r.action.actionMap == uiMap && r.action.name == actionName);

            uiModule.point = FindRef("Point");
            uiModule.leftClick = FindRef("Click");
            uiModule.rightClick = FindRef("RightClick");
            uiModule.middleClick = FindRef("MiddleClick");
            uiModule.scrollWheel = FindRef("ScrollWheel");
            uiModule.move = FindRef("Navigate");
            uiModule.submit = FindRef("Submit");
            uiModule.cancel = FindRef("Cancel");
        }

        private static void BuildMainMenuRoot()
        {
            var menuGo = new GameObject("MainMenu");
            var menu = menuGo.AddComponent<MainMenu>();

            var so = new SerializedObject(menu);
            SerializedProperty titleProp = so.FindProperty("_title");
            if (titleProp != null)
                titleProp.stringValue = MainMenu.CanonicalTitle;
            SerializedProperty sceneProp = so.FindProperty("_gameScene");
            if (sceneProp != null)
                sceneProp.stringValue = "NhaGiamGiengChuong";
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BuildAtmosphericPrisonBackdrop()
        {
            var root = new GameObject("MainMenuBackdrop");

            Material parallaxFarMat = LoadMaterial("Mat_ParallaxFar_Prison.mat");
            Material parallaxMidMat = LoadMaterial("Mat_ParallaxMid_Prison.mat");
            Material bannerSwayMat = LoadMaterial("Mat_Banner_Sway.mat");
            Material royalBannerMat = LoadMaterial("Mat_VaultA_BannerSway.mat");
            Material ivySwayMat = LoadMaterial("Mat_VaultA_IvySway.mat");
            Material candleFlameMat = LoadMaterial("Mat_VaultA_CandleFlame.mat");

            // 1. ParallaxFar: deep subterranean silhouettes across full 16:9 viewport (x in [-13.3, +13.3])
            var farRoot = CreateGroup("ParallaxFar", root.transform);
            Color farTint = new Color32(66, 86, 108, 255);
            for (int i = -2; i <= 3; i++)
            {
                PlaceSprite(
                    farRoot,
                    $"FarAlcove_{i + 2}",
                    "alccoveParalaxeA_00.png",
                    new Vector3(i * 5.33f - 1.2f, 1.4f, 0f),
                    "ParallaxFar",
                    -20,
                    farTint,
                    parallaxFarMat);
            }

            // 2. ParallaxMid: receding prison arches and recessed pillars
            var midRoot = CreateGroup("ParallaxMid", root.transform);
            Color midTint = new Color32(104, 124, 144, 255);
            for (int i = -2; i <= 2; i++)
            {
                PlaceSprite(
                    midRoot,
                    $"MidAlcove_{i + 2}",
                    "alccoveParalaxeB_00.png",
                    new Vector3(i * 5.33f + 0.8f, -0.4f, 0f),
                    "ParallaxMid",
                    -15,
                    midTint,
                    parallaxMidMat);
            }

            PlaceSprite(midRoot, "MidPillar_Left", "alcovePillar_00.png", new Vector3(-6.4f, -1.6f, 0f), "ParallaxMid", -12, midTint, parallaxMidMat);
            PlaceSprite(midRoot, "MidPillar_Center", "alcovePillar_00.png", new Vector3(0.4f, -1.6f, 0f), "ParallaxMid", -12, midTint, parallaxMidMat);
            PlaceSprite(midRoot, "MidPillar_Right", "alcovePillar_00.png", new Vector3(11.4f, -1.6f, 0f), "ParallaxMid", -12, midTint, parallaxMidMat, flipX: true);

            // 3. Background: Bellwell gothic stone sanctuary framing the hanging Bell on the right 2/3
            var bgRoot = CreateGroup("BackgroundArchitecture", root.transform);
            Color wallTint = new Color32(168, 178, 192, 255);
            Color columnTint = new Color32(198, 192, 182, 255);

            // Recessed gothic alcoves & arched windows
            PlaceSprite(bgRoot, "BackAlcove_Left", "prisonBigAlcove_00.png", new Vector3(-4.2f, -1.1f, 0f), "Background", -14, wallTint);
            PlaceSprite(bgRoot, "BackAlcove_Center", "archeSmall_00.png", new Vector3(4.5f, -0.8f, 0f), "Background", -14, wallTint);
            PlaceSprite(bgRoot, "BackAlcove_Right", "prisonBigAlcove_00.png", new Vector3(10.6f, -1.1f, 0f), "Background", -14, wallTint, flipX: true);
            PlaceSprite(bgRoot, "SunArchWindow_Vault", "VaultA_SunArchWindow.png", new Vector3(4.5f, 3.3f, 0f), "Background", -13, new Color32(214, 224, 236, 255));
            PlaceSprite(bgRoot, "SmallWindow_Left", "prionSmallWindow_00.png", new Vector3(-2.1f, 2.4f, 0f), "Background", -13, wallTint);
            PlaceSprite(bgRoot, "SmallWindow_Right", "prionSmallWindow_00.png", new Vector3(10.8f, 2.4f, 0f), "Background", -13, wallTint);

            // Monumental 24-PPU sandstone framing columns (pure 1:1 scale)
            PlaceSprite(bgRoot, "Column_Left", "VaultA_SandstoneColumn.png", new Vector3(-0.6f, 0.2f, 0f), "Background", -10, columnTint);
            PlaceSprite(bgRoot, "Column_Right", "VaultA_SandstoneColumn.png", new Vector3(9.6f, 0.2f, 0f), "Background", -10, columnTint, flipX: true);

            // Heavy dungeon portal & dais anchoring the sanctuary focal point
            PlaceSprite(bgRoot, "SanctuaryDoor", "bigDoor_0_00.png", new Vector3(4.5f, -3.1f, 0f), "Background", -9, new Color32(176, 174, 178, 255));
            PlaceSprite(bgRoot, "AltarDais", "VaultA_AltarDais.png", new Vector3(4.5f, -4.6f, 0f), "Background", -6, columnTint);

            // Hanging banners & ivy (using existing vertex-sway materials)
            PlaceSprite(bgRoot, "Banner_Left", "bannerBig_00.png", new Vector3(-3.0f, 1.4f, 0f), "Background", -7, Color.white, bannerSwayMat);
            PlaceSprite(bgRoot, "RoyalBanner_Left", "VaultA_RoyalBanner.png", new Vector3(1.5f, 2.8f, 0f), "Background", -7, Color.white, royalBannerMat);
            PlaceSprite(bgRoot, "RoyalBanner_Right", "VaultA_RoyalBanner.png", new Vector3(7.5f, 2.8f, 0f), "Background", -7, Color.white, royalBannerMat, flipX: true);
            PlaceSprite(bgRoot, "HangingIvy_Top", "VaultA_HangingIvy.png", new Vector3(4.5f, 6.2f, 0f), "Background", -5, Color.white, ivySwayMat);

            // Signature Bellwell motif: iron chains suspending the Prison Bell in the archway + side cage
            for (int c = 0; c < 5; c++)
            {
                PlaceSprite(bgRoot, $"BellChain_{c}", "chainTile_00.png", new Vector3(4.5f, 3.6f + c * 1.0f, 0f), "Background", -4, Color.white);
                PlaceSprite(bgRoot, $"CageChain_{c}", "chainTile_00.png", new Vector3(11.3f, 2.7f + c * 1.0f, 0f), "Background", -4, wallTint);
            }

            PlaceSprite(bgRoot, "Bellwell_CenterBell", "prisonBell_00.png", new Vector3(4.5f, 2.2f, 0f), "Background", -3, Color.white);
            PlaceSprite(bgRoot, "SuspendedCage_Right", "suspendedCage_00.png", new Vector3(11.3f, 1.4f, 0f), "Background", -3, wallTint);

            // Practical warm light sources: candelabra with HDR candle flames + prison wall lantern
            PlaceSprite(bgRoot, "Candelabra_Left", "VaultA_Candelabra.png", new Vector3(1.4f, -2.6f, 0f), "Background", -2, Color.white);
            PlaceSprite(bgRoot, "CandleFlames_Left", "VaultA_CandleFlames.png", new Vector3(1.4f, -2.6f, 0f), "VFX", 2, Color.white, candleFlameMat);

            PlaceSprite(bgRoot, "Candelabra_Right", "VaultA_Candelabra.png", new Vector3(7.6f, -2.6f, 0f), "Background", -2, Color.white, flipX: true);
            PlaceSprite(bgRoot, "CandleFlames_Right", "VaultA_CandleFlames.png", new Vector3(7.6f, -2.6f, 0f), "VFX", 2, Color.white, candleFlameMat, flipX: true);

            PlaceSprite(bgRoot, "WallLantern_Left", "prisonWallLantern_00.png", new Vector3(-2.1f, 0.8f, 0f), "Background", -2, Color.white);

            // 4. Ground: crisp 24-PPU solid dungeon floor courses anchoring the bottom edge
            var groundRoot = CreateGroup("GroundFloor", root.transform);
            for (int gx = -14; gx <= 14; gx++)
            {
                string tileName = (Mathf.Abs(gx) % 2 == 0) ? "ground_0_00.png" : "ground_1_00.png";
                PlaceSprite(groundRoot, $"FloorTop_{gx + 14}", tileName, new Vector3(gx * 1.0f, -6.15f, 0f), "Ground", 0, columnTint);
                PlaceSprite(groundRoot, $"FloorSub_{gx + 14}", "backWall_0_00.png", new Vector3(gx * 1.0f, -7.15f, 0f), "Ground", -1, wallTint);
            }

            // 5. URP 2D Chiaroscuro Lighting (cool global fill + warm 3400K amber focal torches, 0 shadow RTs)
            BuildUrp2DLights(root.transform);

            // 6. Subtle world-space rising sanctuary embers (GPU-cheap, zero shadows)
            BuildWorldEmberVfx(root.transform);
        }

        private static void BuildWorldEmberVfx(Transform parent)
        {
            var emberGo = new GameObject("MainMenu_WorldEmbers");
            emberGo.transform.SetParent(parent, false);
            emberGo.transform.position = new Vector3(4.5f, -3.2f, 0f);

            var ps = emberGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.prewarm = true;
            main.duration = 4.0f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(3.2f, 5.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.45f, 1.15f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.14f);
            main.maxParticles = 36;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1.00f, 0.78f, 0.34f, 0.85f),
                new Color(0.92f, 0.32f, 0.18f, 0.75f));

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 6.5f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(11.0f, 1.6f, 0.1f);

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.x = new ParticleSystem.MinMaxCurve(-0.22f, 0.28f);
            vel.y = new ParticleSystem.MinMaxCurve(0.35f, 0.85f);

            var colorOverLife = ps.colorOverLifetime;
            colorOverLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1.0f, 0.84f, 0.45f), 0f),
                    new GradientColorKey(new Color(0.95f, 0.42f, 0.16f), 0.7f),
                    new GradientColorKey(new Color(0.75f, 0.18f, 0.14f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.85f, 0.18f),
                    new GradientAlphaKey(0.55f, 0.72f),
                    new GradientAlphaKey(0f, 1f)
                });
            colorOverLife.color = grad;

            var renderer = emberGo.GetComponent<ParticleSystemRenderer>();
            if (renderer != null)
            {
                renderer.sortingLayerName = "VFX";
                renderer.sortingOrder = 6;
                Shader defaultParticleShader = Shader.Find("Sprites/Default");
                if (defaultParticleShader != null)
                {
                    Material spriteMat = AssetDatabase.GetBuiltinExtraResource<Material>("Sprites-Default.mat");
                    if (spriteMat != null)
                        renderer.sharedMaterial = spriteMat;
                }
            }
        }

        private static void BuildUrp2DLights(Transform parent)
        {
            Type light2DType = ResolveUrpType(
                "UnityEngine.Rendering.Universal.Light2D",
                "Unity.RenderPipelines.Universal.2D.Runtime",
                "Unity.RenderPipelines.Universal.Runtime");
            if (light2DType == null)
            {
                Debug.LogWarning("[MainMenuSceneBuilder] URP 2D Light2D type not found; skipping MainMenu 2D lighting.");
                return;
            }

            var lightsRoot = CreateGroup("Lighting2D", parent);

            int[] allSortingLayers = SortingLayer.layers.Select(l => l.id).ToArray();
            int[] pointLightLayers = BuildPointLightSortingLayerIds();

            // Global subterranean cool slate fill (~7600K)
            CreateLight2D(
                lightsRoot,
                light2DType,
                "GlobalLight_MainMenu",
                Vector3.zero,
                lightTypeValue: 4, // Global
                color: new Color(0.42f, 0.56f, 0.72f, 1f),
                intensity: 0.48f,
                innerRadius: 0f,
                outerRadius: 0f,
                falloffIntensity: 0.5f,
                sortingLayerIds: allSortingLayers);

            // Warm key light illuminating the hanging Bell and gothic vault (~3400K)
            CreateLight2D(
                lightsRoot,
                light2DType,
                "PointLight_BellVaultKey",
                new Vector3(4.5f, 2.3f, 0f),
                lightTypeValue: 3, // Point
                color: new Color(1.00f, 0.80f, 0.48f, 1f),
                intensity: 1.65f,
                innerRadius: 0.8f,
                outerRadius: 8.8f,
                falloffIntensity: 0.55f,
                sortingLayerIds: pointLightLayers);

            // Candelabra warm amber pools flanking the dais
            CreateLight2D(
                lightsRoot,
                light2DType,
                "PointLight_CandelabraLeft",
                new Vector3(1.4f, -1.4f, 0f),
                lightTypeValue: 3,
                color: new Color(0.98f, 0.65f, 0.22f, 1f),
                intensity: 1.45f,
                innerRadius: 0.4f,
                outerRadius: 6.2f,
                falloffIntensity: 0.58f,
                sortingLayerIds: pointLightLayers);

            CreateLight2D(
                lightsRoot,
                light2DType,
                "PointLight_CandelabraRight",
                new Vector3(7.6f, -1.4f, 0f),
                lightTypeValue: 3,
                color: new Color(0.98f, 0.65f, 0.22f, 1f),
                intensity: 1.45f,
                innerRadius: 0.4f,
                outerRadius: 6.2f,
                falloffIntensity: 0.58f,
                sortingLayerIds: pointLightLayers);

            // Left wall lantern warm accent peeking through the editorial scrim
            CreateLight2D(
                lightsRoot,
                light2DType,
                "PointLight_WallLantern",
                new Vector3(-2.1f, 0.9f, 0f),
                lightTypeValue: 3,
                color: new Color(1.00f, 0.78f, 0.42f, 1f),
                intensity: 1.15f,
                innerRadius: 0.25f,
                outerRadius: 5.0f,
                falloffIntensity: 0.60f,
                sortingLayerIds: pointLightLayers);

            // Cool moonlight skylight rim from the upper gothic window
            CreateLight2D(
                lightsRoot,
                light2DType,
                "PointLight_SkylightCoolRim",
                new Vector3(4.5f, 6.0f, 0f),
                lightTypeValue: 3,
                color: new Color(0.36f, 0.62f, 0.86f, 1f),
                intensity: 0.85f,
                innerRadius: 0.8f,
                outerRadius: 9.2f,
                falloffIntensity: 0.55f,
                sortingLayerIds: pointLightLayers);
        }

        private static int[] BuildPointLightSortingLayerIds()
        {
            var excluded = new HashSet<string>(StringComparer.Ordinal)
            {
                "ParallaxFar",
                "ParallaxMid",
                "Foreground"
            };

            return SortingLayer.layers
                .Where(l => !excluded.Contains(l.name))
                .Select(l => l.id)
                .ToArray();
        }

        private static void CreateLight2D(
            Transform parent,
            Type light2DType,
            string name,
            Vector3 position,
            int lightTypeValue,
            Color color,
            float intensity,
            float innerRadius,
            float outerRadius,
            float falloffIntensity,
            int[] sortingLayerIds)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = position;

            Component light = go.AddComponent(light2DType);

            // Set Light2D.lightType via reflected LightType enum ("Global" / "Point") so Unity 6 URP 2D
            // always configures the exact enum value regardless of internal serialization changes.
            var lightTypeProp = light2DType.GetProperty("lightType", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
            if (lightTypeProp != null && lightTypeProp.PropertyType.IsEnum)
            {
                string enumName = lightTypeValue == 4 ? "Global" : "Point";
                if (Enum.IsDefined(lightTypeProp.PropertyType, enumName))
                {
                    object parsed = Enum.Parse(lightTypeProp.PropertyType, enumName);
                    lightTypeProp.SetValue(light, parsed);
                }
            }

            var so = new SerializedObject(light);

            if (lightTypeProp == null)
                SetIntProperty(so, "m_LightType", lightTypeValue);
            SetColorProperty(so, "m_Color", color);
            SetFloatProperty(so, "m_Intensity", intensity);
            SetFloatProperty(so, "m_FalloffIntensity", falloffIntensity);
            SetBoolProperty(so, "m_ShadowsEnabled", false);
            SetBoolProperty(so, "m_LightVolumeEnabled", false);

            if (lightTypeValue == 3)
            {
                SetFloatProperty(so, "m_PointLightInnerRadius", innerRadius);
                SetFloatProperty(so, "m_PointLightOuterRadius", outerRadius);
            }

            SerializedProperty layersProp = so.FindProperty("m_ApplyToSortingLayers");
            if (layersProp != null && sortingLayerIds != null && sortingLayerIds.Length > 0)
            {
                layersProp.arraySize = sortingLayerIds.Length;
                for (int i = 0; i < sortingLayerIds.Length; i++)
                    layersProp.GetArrayElementAtIndex(i).intValue = sortingLayerIds[i];
            }

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Transform CreateGroup(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        private static void PlaceSprite(
            Transform parent,
            string objectName,
            string spriteFileName,
            Vector3 position,
            string sortingLayerName,
            int sortingOrder,
            Color tint,
            Material material = null,
            bool flipX = false)
        {
            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(PrisonSpritesDir + spriteFileName);
            if (sprite == null)
                return;

            var go = new GameObject(objectName, typeof(SpriteRenderer));
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            // Pure 24-PPU texel discipline: uniform scale (+-1, 1, 1) only.
            go.transform.localScale = new Vector3(flipX ? -1f : 1f, 1f, 1f);

            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = tint;
            sr.sortingLayerName = sortingLayerName;
            sr.sortingOrder = sortingOrder;
            if (material != null)
                sr.sharedMaterial = material;
        }

        private static Material LoadMaterial(string fileName)
        {
            return AssetDatabase.LoadAssetAtPath<Material>(EnvMaterialsDir + fileName);
        }

        private static Type ResolveUrpType(string fullTypeName, params string[] preferredAssemblies)
        {
            if (preferredAssemblies != null)
            {
                for (int i = 0; i < preferredAssemblies.Length; i++)
                {
                    Type candidate = Type.GetType($"{fullTypeName}, {preferredAssemblies[i]}", throwOnError: false);
                    if (candidate != null)
                        return candidate;
                }
            }

            foreach (System.Reflection.Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type found = assembly.GetType(fullTypeName, throwOnError: false);
                if (found != null)
                    return found;
            }

            return null;
        }

        private static void SetBoolProperty(SerializedObject so, string name, bool value)
        {
            SerializedProperty prop = so.FindProperty(name);
            if (prop != null)
                prop.boolValue = value;
        }

        private static void SetIntProperty(SerializedObject so, string name, int value)
        {
            SerializedProperty prop = so.FindProperty(name);
            if (prop != null)
                prop.intValue = value;
        }

        private static void SetFloatProperty(SerializedObject so, string name, float value)
        {
            SerializedProperty prop = so.FindProperty(name);
            if (prop != null)
                prop.floatValue = value;
        }

        private static void SetColorProperty(SerializedObject so, string name, Color value)
        {
            SerializedProperty prop = so.FindProperty(name);
            if (prop != null)
                prop.colorValue = value;
        }
    }
}
