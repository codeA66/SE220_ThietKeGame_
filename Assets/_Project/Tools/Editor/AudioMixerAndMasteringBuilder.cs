using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using DeadCells.Core.Audio;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

namespace DeadCells.Tools.Editor
{
    /// <summary>
    /// Deterministic Unity Editor CLI utility that builds Assets/_Project/Audio/Resources/MasterAudioMixer.mixer
    /// with 5 typed child buses + 6 exposed volume parameters, fixes AudioImporter streaming/preload settings
    /// for Standalone & WebGL, ensures Sandbox_Player has an AudioListener, and assigns matching AudioMixerGroups
    /// onto every AudioSource across scenes and BossDeath prefabs.
    /// </summary>
    public static class AudioMixerAndMasteringBuilder
    {
        public const string MixerAssetPath = "Assets/_Project/Audio/Resources/MasterAudioMixer.mixer";

        private static readonly string[] ChildBusNames =
        {
            AudioSettingsService.GroupMusic,
            AudioSettingsService.GroupSfxGameplay,
            AudioSettingsService.GroupSfxUi,
            AudioSettingsService.GroupVo,
            AudioSettingsService.GroupAmbience
        };

        private static readonly (string GroupName, string ParamName)[] ExposedVolumeBindings =
        {
            (AudioSettingsService.GroupMaster, AudioSettingsService.ParamMasterVol),
            (AudioSettingsService.GroupMusic, AudioSettingsService.ParamMusicVol),
            (AudioSettingsService.GroupSfxGameplay, AudioSettingsService.ParamSfxVol),
            (AudioSettingsService.GroupSfxUi, AudioSettingsService.ParamUiVol),
            (AudioSettingsService.GroupVo, AudioSettingsService.ParamVoVol),
            (AudioSettingsService.GroupAmbience, AudioSettingsService.ParamAmbienceVol)
        };

        private static readonly string[] TargetScenes =
        {
            "Assets/_Project/Scenes/DeathArena.unity",
            "Assets/_Project/Scenes/Main_Level.unity",
            "Assets/_Project/Scenes/NhaGiamGiengChuong.unity",
            "Assets/_Project/Scenes/Sandbox_Player.unity"
        };

        private const string SandboxScenePath = "Assets/_Project/Scenes/Sandbox_Player.unity";
        private const string BossDeathPrefabsRoot = "Assets/_Project/Features/BossDeath/Prefabs";
        private const string VaultAPrefabPath = "Assets/_Project/Features/NhaGiamGiengChuong/Rooms/VaultA.prefab";
        private const string ReferenceFeedbackFolder = "Assets/_Project/Audio/ReferenceFeedback";
        private const string EnemyResourcesAudioFolder = "Assets/_Project/Audio/Resources/Enemies";
        private const string MusicResourcesAudioFolder = "Assets/_Project/Audio/Resources/Music";
        private const string BossDeathAudioFolder = "Assets/_Project/Features/BossDeath/Audio";
        private const string VaultAAudioFolder = "Assets/_Project/Features/NhaGiamGiengChuong/Audio";
        private const string VaultAAmbientPath = "Assets/_Project/Features/NhaGiamGiengChuong/Audio/RoomAmbient_VaultA.wav";

        private static readonly HashSet<string> BossDeathShortCombatSfxFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "purpleDLC_Death_scytheCharge01.wav",
            "purpleDLC_Death_scytheSmall_break.wav",
            "purpleDLC_Death_scytheSmall_spawn.wav",
            "purpleDLC_Death_soulShot_charge.wav",
            "purpleDLC_Death_soulShot_hit.wav",
            "purpleDLC_Death_soulShot_release.wav",
            "rtc_death_hook.wav",
            "sfx_boss2_plunge_warn_01.wav",
            "sfx_boss2_plunge_slam_01.wav",
            "sfx_boss2_shockwave_crawl_01.wav",
            "sfx_boss2_lightning_warn_01.wav",
            "sfx_boss2_lightning_strike_01.wav",
            "sfx_boss2_lightning_strike_02.wav",
            "sfx_boss2_blink_charge_01.wav",
            "sfx_boss2_blink_slash_01.wav",
            "sfx_boss2_crossrend_cast_01.wav",
            "sfx_boss2_shard_shatter_01.wav",
            "sfx_boss2_interrupt_stagger_01.wav",
            "sfx_boss2_door_slam_01.wav",
            "sfx_boss2_crown_drop_01.wav"
        };

        private static readonly HashSet<string> BossDeathStreamingLoopFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "DeathArena_loop.ogg",
            "death_arena_amb.ogg",
            "mus_boss2_eclipse_loop_01.ogg",
            "mus_boss2_overdrive_stem_01.ogg",
            "amb_boss2_eclipse_storm_01.ogg"
        };

        [MenuItem("Tools/Dead Cells/Audio/Build Master AudioMixer & Wire Project")]
        public static void RunAllFromMenu()
        {
            RunAllFromCli();
        }

        public static void RunAllFromCli()
        {
            string previousScenePath = SceneManager.GetActiveScene().path;
            try
            {
                AudioMixer mixer = EnsureMasterAudioMixer();
                int importerUpdates = ConfigureProjectAudioImporters();
                int listenerUpdates = EnsureSandboxAudioListener();
                int sceneSourcesWired = WireSceneAudioSources(mixer);
                int prefabSourcesWired = WireBossDeathPrefabAudioSources(mixer);

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                Debug.Log(
                    $"[AudioMixerAndMasteringBuilder] Completed: mixer='{MixerAssetPath}', " +
                    $"importersUpdated={importerUpdates}, sandboxListenersAdded={listenerUpdates}, " +
                    $"sceneSourcesWired={sceneSourcesWired}, prefabSourcesWired={prefabSourcesWired}.");
            }
            finally
            {
                if (!Application.isBatchMode &&
                    !string.IsNullOrEmpty(previousScenePath) &&
                    File.Exists(previousScenePath) &&
                    SceneManager.GetActiveScene().path != previousScenePath)
                {
                    EditorSceneManager.OpenScene(previousScenePath, OpenSceneMode.Single);
                }
            }
        }

        /// <summary>
        /// Wave 3 non-BossDeath CLI entrypoint: ensures MasterAudioMixer and configures strictly
        /// non-BossDeath audio importers (Enemies, Music, ReferenceFeedback, VaultA) without
        /// opening DeathArena.unity or touching any BossDeath asset or prefab.
        /// </summary>
        public static void RunWave3NonBossDeathAudioFromCli()
        {
            EnsureMasterAudioMixer();
            int importerUpdates = ConfigureNonBossDeathAudioImporters();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log(
                $"[AudioMixerAndMasteringBuilder] Wave 3 non-BossDeath audio completed: " +
                $"mixer='{MixerAssetPath}', nonBossDeathImportersUpdated={importerUpdates}.");
        }

        public static AudioMixer EnsureMasterAudioMixer()
        {
            EnsureFolderPath("Assets/_Project/Audio/Resources");

            Assembly editorAssembly = typeof(UnityEditor.Editor).Assembly;
            Type controllerType = editorAssembly.GetType("UnityEditor.Audio.AudioMixerController")
                ?? throw new InvalidOperationException("UnityEditor.Audio.AudioMixerController type not found.");
            Type groupControllerType = editorAssembly.GetType("UnityEditor.Audio.AudioMixerGroupController")
                ?? throw new InvalidOperationException("UnityEditor.Audio.AudioMixerGroupController type not found.");
            Type exposedParamType = editorAssembly.GetType("UnityEditor.Audio.ExposedAudioParameter")
                ?? throw new InvalidOperationException("UnityEditor.Audio.ExposedAudioParameter type not found.");
            Type groupParamPathType = editorAssembly.GetType("UnityEditor.Audio.AudioGroupParameterPath")
                ?? throw new InvalidOperationException("UnityEditor.Audio.AudioGroupParameterPath type not found.");

            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath);
            if (mixer == null)
            {
                MethodInfo createAtPath = controllerType.GetMethod(
                    "CreateMixerControllerAtPath",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                    null,
                    new[] { typeof(string) },
                    null)
                    ?? throw new InvalidOperationException("AudioMixerController.CreateMixerControllerAtPath(string) not found.");

                mixer = (AudioMixer)createAtPath.Invoke(null, new object[] { MixerAssetPath });
                if (mixer == null)
                    throw new InvalidOperationException($"Failed to create AudioMixer at '{MixerAssetPath}'.");
            }

            PropertyInfo masterGroupProp = controllerType.GetProperty("masterGroup", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                ?? throw new InvalidOperationException("AudioMixerController.masterGroup property not found.");
            MethodInfo getAllGroupsMethod = controllerType.GetMethod("GetAllAudioGroupsSlow", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                ?? throw new InvalidOperationException("AudioMixerController.GetAllAudioGroupsSlow not found.");
            MethodInfo createNewGroupMethod = controllerType.GetMethod("CreateNewGroup", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                ?? throw new InvalidOperationException("AudioMixerController.CreateNewGroup not found.");
            MethodInfo addChildMethod = controllerType.GetMethod("AddChildToParent", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                ?? throw new InvalidOperationException("AudioMixerController.AddChildToParent not found.");
            MethodInfo addToViewMethod = controllerType.GetMethod("AddGroupToCurrentView", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            MethodInfo containsExposedMethod = controllerType.GetMethod("ContainsExposedParameter", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                ?? throw new InvalidOperationException("AudioMixerController.ContainsExposedParameter not found.");
            MethodInfo addExposedMethod = controllerType.GetMethod("AddExposedParameter", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                ?? throw new InvalidOperationException("AudioMixerController.AddExposedParameter not found.");
            MethodInfo onChangedExposedMethod = controllerType.GetMethod("OnChangedExposedParameter", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            PropertyInfo exposedParamsProp = controllerType.GetProperty("exposedParameters", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                ?? throw new InvalidOperationException("AudioMixerController.exposedParameters property not found.");

            MethodInfo getGuidForVolumeMethod = groupControllerType.GetMethod("GetGUIDForVolume", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                ?? throw new InvalidOperationException("AudioMixerGroupController.GetGUIDForVolume not found.");
            Type guidType = getGuidForVolumeMethod.ReturnType;
            ConstructorInfo groupParamPathCtor = groupParamPathType.GetConstructor(
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                null,
                new[] { groupControllerType, guidType },
                null)
                ?? throw new InvalidOperationException("AudioGroupParameterPath(group, GUID) constructor not found.");

            FieldInfo exposedGuidField = exposedParamType.GetField("guid", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                ?? throw new InvalidOperationException("ExposedAudioParameter.guid field not found.");
            FieldInfo exposedNameField = exposedParamType.GetField("name", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                ?? throw new InvalidOperationException("ExposedAudioParameter.name field not found.");

            UnityEngine.Object masterGroup = (UnityEngine.Object)masterGroupProp.GetValue(mixer)
                ?? throw new InvalidOperationException("MasterAudioMixer has null masterGroup.");

            var groupsByName = CollectGroupsByName(getAllGroupsMethod, mixer);
            foreach (string busName in ChildBusNames)
            {
                if (groupsByName.ContainsKey(busName))
                    continue;

                object newGroup = createNewGroupMethod.Invoke(mixer, new object[] { busName, false });
                addChildMethod.Invoke(mixer, new object[] { newGroup, masterGroup });
                if (addToViewMethod != null)
                {
                    PropertyInfo viewsProp = controllerType.GetProperty("views", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (viewsProp?.GetValue(mixer) is Array views && views.Length > 0)
                        addToViewMethod.Invoke(mixer, new object[] { newGroup });
                }
                groupsByName[busName] = (UnityEngine.Object)newGroup;
            }

            // Refresh group map and expose all 6 volume parameters with exact names.
            groupsByName = CollectGroupsByName(getAllGroupsMethod, mixer);
            foreach ((string groupName, string paramName) in ExposedVolumeBindings)
            {
                if (!groupsByName.TryGetValue(groupName, out UnityEngine.Object groupObj) || groupObj == null)
                    throw new InvalidOperationException($"Missing required AudioMixer group '{groupName}'.");

                object volGuid = getGuidForVolumeMethod.Invoke(groupObj, null);
                bool alreadyExposed = (bool)containsExposedMethod.Invoke(mixer, new object[] { volGuid });
                if (!alreadyExposed)
                {
                    object paramPath = groupParamPathCtor.Invoke(new object[] { groupObj, volGuid });
                    addExposedMethod.Invoke(mixer, new object[] { paramPath });
                }

                Array exposedArray = (Array)exposedParamsProp.GetValue(mixer);
                if (exposedArray == null)
                    throw new InvalidOperationException("AudioMixerController.exposedParameters returned null.");

                bool renamed = false;
                for (int i = 0; i < exposedArray.Length; i++)
                {
                    object entry = exposedArray.GetValue(i);
                    object entryGuid = exposedGuidField.GetValue(entry);
                    if (Equals(entryGuid, volGuid))
                    {
                        string currentName = (string)exposedNameField.GetValue(entry);
                        if (!string.Equals(currentName, paramName, StringComparison.Ordinal))
                        {
                            exposedNameField.SetValue(entry, paramName);
                            exposedArray.SetValue(entry, i);
                            renamed = true;
                        }
                        break;
                    }
                }

                if (renamed)
                {
                    exposedParamsProp.SetValue(mixer, exposedArray);
                    onChangedExposedMethod?.Invoke(mixer, null);
                }
            }

            EditorUtility.SetDirty(mixer);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // Reload and strictly verify all 6 groups and all 6 exposed parameters (batchmode-safe).
            AudioMixer verified = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath)
                ?? throw new InvalidOperationException($"Reloading '{MixerAssetPath}' failed.");

            var verifiedParamNames = new HashSet<string>(StringComparer.Ordinal);
            if (exposedParamsProp.GetValue(verified) is Array verifiedExposed)
            {
                for (int i = 0; i < verifiedExposed.Length; i++)
                {
                    object entry = verifiedExposed.GetValue(i);
                    string name = exposedNameField.GetValue(entry) as string;
                    if (!string.IsNullOrEmpty(name))
                        verifiedParamNames.Add(name);
                }
            }

            foreach ((string groupName, string paramName) in ExposedVolumeBindings)
            {
                AudioMixerGroup group = FindExactGroup(verified, groupName);
                if (group == null)
                    throw new InvalidOperationException($"Verified AudioMixer is missing group '{groupName}'.");
                if (!verifiedParamNames.Contains(paramName))
                    throw new InvalidOperationException($"Verified AudioMixer is missing exposed parameter '{paramName}'.");
            }

            return verified;
        }

        public static int ConfigureProjectAudioImporters()
        {
            int updated = ConfigureNonBossDeathAudioImporters();

            // 5. BossDeath/Audio/* -> aligned with BossDeathAssetImporter & BossDeathSceneWiringTests:
            //    Long loops (DeathArena_loop.ogg, death_arena_amb.ogg) -> Standalone Streaming + WebGL CompressedInMemory;
            //    Short combat SFX (latency-critical clips) -> DecompressOnLoad + ADPCM + preloadAudioData = true;
            //    Remaining stingers/intro/loops -> CompressedInMemory + Vorbis + loadInBackground = false + preloadAudioData = true.
            if (Directory.Exists(BossDeathAudioFolder))
            {
                var files = new List<string>();
                files.AddRange(Directory.GetFiles(BossDeathAudioFolder, "*.wav", SearchOption.AllDirectories));
                files.AddRange(Directory.GetFiles(BossDeathAudioFolder, "*.ogg", SearchOption.AllDirectories));
                files.Sort(StringComparer.OrdinalIgnoreCase);

                foreach (string file in files)
                {
                    string assetPath = file.Replace('\\', '/');
                    string fileName = Path.GetFileName(assetPath);

                    bool changed;
                    if (BossDeathStreamingLoopFiles.Contains(fileName))
                        changed = ConfigureLongStreamImporter(assetPath);
                    else if (BossDeathShortCombatSfxFiles.Contains(fileName))
                        changed = ConfigureShortSfxImporter(assetPath);
                    else
                        changed = ConfigureMediumSfxImporter(assetPath);

                    if (changed)
                        updated++;
                }
            }

            return updated;
        }

        public static int ConfigureNonBossDeathAudioImporters()
        {
            int updated = 0;

            // 1. RoomAmbient_VaultA.wav (stereo loop) -> Standalone: Streaming, WebGL: CompressedInMemory
            if (File.Exists(VaultAAmbientPath))
            {
                if (ConfigureLongStreamImporter(VaultAAmbientPath))
                    updated++;
            }

            // 2. ReferenceFeedback/*.wav -> latency-critical short SFX with preloadAudioData = true
            if (Directory.Exists(ReferenceFeedbackFolder))
            {
                string[] refWavs = Directory.GetFiles(ReferenceFeedbackFolder, "*.wav", SearchOption.TopDirectoryOnly);
                Array.Sort(refWavs, StringComparer.OrdinalIgnoreCase);
                foreach (string file in refWavs)
                {
                    string assetPath = file.Replace('\\', '/');
                    if (ConfigureShortSfxImporter(assetPath))
                        updated++;
                }
            }

            // 3. Assets/_Project/Audio/Resources/Enemies/*.wav -> Standalone DecompressOnLoad PCM, WebGL DecompressOnLoad ADPCM
            if (Directory.Exists(EnemyResourcesAudioFolder))
            {
                string[] enemyWavs = Directory.GetFiles(EnemyResourcesAudioFolder, "*.wav", SearchOption.TopDirectoryOnly);
                Array.Sort(enemyWavs, StringComparer.OrdinalIgnoreCase);
                foreach (string file in enemyWavs)
                {
                    string assetPath = file.Replace('\\', '/');
                    if (ConfigureWave3EnemySfxImporter(assetPath))
                        updated++;
                }
            }

            // 4. Assets/_Project/Audio/Resources/Music/*.ogg -> Standalone Streaming Vorbis 0.7f, WebGL CompressedInMemory Vorbis 0.7f
            if (Directory.Exists(MusicResourcesAudioFolder))
            {
                string[] musicOggs = Directory.GetFiles(MusicResourcesAudioFolder, "*.ogg", SearchOption.TopDirectoryOnly);
                Array.Sort(musicOggs, StringComparer.OrdinalIgnoreCase);
                foreach (string file in musicOggs)
                {
                    string assetPath = file.Replace('\\', '/');
                    if (ConfigureLongStreamImporter(assetPath))
                        updated++;
                }
            }

            return updated;
        }

        private static bool ConfigureLongStreamImporter(string assetPath)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as AudioImporter;
            if (importer == null)
                return false;

            bool dirty = false;
            if (!importer.loadInBackground)
            {
                importer.loadInBackground = true;
                dirty = true;
            }

            var defaultSettings = new AudioImporterSampleSettings
            {
                loadType = AudioClipLoadType.CompressedInMemory,
                compressionFormat = AudioCompressionFormat.Vorbis,
                quality = 0.7f,
                sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate,
                preloadAudioData = true
            };
            if (!SampleSettingsEqual(importer.defaultSampleSettings, defaultSettings))
            {
                importer.defaultSampleSettings = defaultSettings;
                dirty = true;
            }

            var standaloneSettings = new AudioImporterSampleSettings
            {
                loadType = AudioClipLoadType.Streaming,
                compressionFormat = AudioCompressionFormat.Vorbis,
                quality = 0.7f,
                sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate,
                preloadAudioData = true
            };
            if (!importer.ContainsSampleSettingsOverride("Standalone") ||
                !SampleSettingsEqual(importer.GetOverrideSampleSettings("Standalone"), standaloneSettings))
            {
                importer.SetOverrideSampleSettings("Standalone", standaloneSettings);
                dirty = true;
            }

            var webglSettings = new AudioImporterSampleSettings
            {
                loadType = AudioClipLoadType.CompressedInMemory,
                compressionFormat = AudioCompressionFormat.Vorbis,
                quality = 0.7f,
                sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate,
                preloadAudioData = true
            };
            if (!importer.ContainsSampleSettingsOverride("WebGL") ||
                !SampleSettingsEqual(importer.GetOverrideSampleSettings("WebGL"), webglSettings))
            {
                importer.SetOverrideSampleSettings("WebGL", webglSettings);
                dirty = true;
            }

            if (dirty)
                importer.SaveAndReimport();
            return dirty;
        }

        private static bool ConfigureWave3EnemySfxImporter(string assetPath)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as AudioImporter;
            if (importer == null)
                return false;

            bool dirty = false;
            if (importer.loadInBackground)
            {
                importer.loadInBackground = false;
                dirty = true;
            }

            var defaultSettings = new AudioImporterSampleSettings
            {
                loadType = AudioClipLoadType.DecompressOnLoad,
                compressionFormat = AudioCompressionFormat.PCM,
                quality = 1f,
                sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate,
                preloadAudioData = true
            };
            if (!SampleSettingsEqual(importer.defaultSampleSettings, defaultSettings))
            {
                importer.defaultSampleSettings = defaultSettings;
                dirty = true;
            }

            var standaloneSettings = new AudioImporterSampleSettings
            {
                loadType = AudioClipLoadType.DecompressOnLoad,
                compressionFormat = AudioCompressionFormat.PCM,
                quality = 1f,
                sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate,
                preloadAudioData = true
            };
            if (!importer.ContainsSampleSettingsOverride("Standalone") ||
                !SampleSettingsEqual(importer.GetOverrideSampleSettings("Standalone"), standaloneSettings))
            {
                importer.SetOverrideSampleSettings("Standalone", standaloneSettings);
                dirty = true;
            }

            var webglSettings = new AudioImporterSampleSettings
            {
                loadType = AudioClipLoadType.DecompressOnLoad,
                compressionFormat = AudioCompressionFormat.ADPCM,
                quality = 1f,
                sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate,
                preloadAudioData = true
            };
            if (!importer.ContainsSampleSettingsOverride("WebGL") ||
                !SampleSettingsEqual(importer.GetOverrideSampleSettings("WebGL"), webglSettings))
            {
                importer.SetOverrideSampleSettings("WebGL", webglSettings);
                dirty = true;
            }

            if (dirty)
                importer.SaveAndReimport();
            return dirty;
        }

        private static bool ConfigureShortSfxImporter(string assetPath)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as AudioImporter;
            if (importer == null)
                return false;

            bool dirty = false;
            if (importer.loadInBackground)
            {
                importer.loadInBackground = false;
                dirty = true;
            }

            var settings = new AudioImporterSampleSettings
            {
                loadType = AudioClipLoadType.DecompressOnLoad,
                compressionFormat = AudioCompressionFormat.ADPCM,
                quality = 1f,
                sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate,
                preloadAudioData = true
            };
            if (!SampleSettingsEqual(importer.defaultSampleSettings, settings))
            {
                importer.defaultSampleSettings = settings;
                dirty = true;
            }
            if (importer.ContainsSampleSettingsOverride("Standalone"))
            {
                importer.ClearSampleSettingOverride("Standalone");
                dirty = true;
            }
            if (importer.ContainsSampleSettingsOverride("WebGL"))
            {
                importer.ClearSampleSettingOverride("WebGL");
                dirty = true;
            }

            if (dirty)
                importer.SaveAndReimport();
            return dirty;
        }

        private static bool ConfigureMediumSfxImporter(string assetPath)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as AudioImporter;
            if (importer == null)
                return false;

            bool dirty = false;
            if (importer.loadInBackground)
            {
                importer.loadInBackground = false;
                dirty = true;
            }

            var settings = new AudioImporterSampleSettings
            {
                loadType = AudioClipLoadType.CompressedInMemory,
                compressionFormat = AudioCompressionFormat.Vorbis,
                quality = 0.75f,
                sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate,
                preloadAudioData = true
            };
            if (!SampleSettingsEqual(importer.defaultSampleSettings, settings))
            {
                importer.defaultSampleSettings = settings;
                dirty = true;
            }
            if (importer.ContainsSampleSettingsOverride("Standalone"))
            {
                importer.ClearSampleSettingOverride("Standalone");
                dirty = true;
            }
            if (importer.ContainsSampleSettingsOverride("WebGL"))
            {
                importer.ClearSampleSettingOverride("WebGL");
                dirty = true;
            }

            if (dirty)
                importer.SaveAndReimport();
            return dirty;
        }

        private static bool SampleSettingsEqual(AudioImporterSampleSettings a, AudioImporterSampleSettings b)
        {
            return a.loadType == b.loadType
                && a.compressionFormat == b.compressionFormat
                && Mathf.Abs(a.quality - b.quality) <= 0.005f
                && a.sampleRateSetting == b.sampleRateSetting
                && a.preloadAudioData == b.preloadAudioData;
        }

        public static int EnsureSandboxAudioListener()
        {
            if (!File.Exists(SandboxScenePath))
                return 0;

            Scene scene = EditorSceneManager.OpenScene(SandboxScenePath, OpenSceneMode.Single);
            AudioListener existing = UnityEngine.Object.FindAnyObjectByType<AudioListener>(FindObjectsInactive.Include);
            if (existing != null)
            {
                if (!existing.enabled)
                {
                    existing.enabled = true;
                    EditorSceneManager.MarkSceneDirty(scene);
                    EditorSceneManager.SaveScene(scene);
                    return 1;
                }
                return 0;
            }

            Camera cam = Camera.main ?? UnityEngine.Object.FindAnyObjectByType<Camera>(FindObjectsInactive.Include);
            GameObject target = cam != null ? cam.gameObject : new GameObject("AudioListener");
            target.AddComponent<AudioListener>();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return 1;
        }

        public static int WireSceneAudioSources(AudioMixer mixer)
        {
            int wiredTotal = 0;
            foreach (string scenePath in TargetScenes)
            {
                if (!File.Exists(scenePath))
                    continue;

                Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                AudioSource[] sources = UnityEngine.Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                bool sceneDirty = false;

                foreach (AudioSource src in sources)
                {
                    if (src == null)
                        continue;

                    AudioMixerGroup desired = ResolveMixerGroup(mixer, src);
                    if (desired != null && src.outputAudioMixerGroup != desired)
                    {
                        src.outputAudioMixerGroup = desired;
                        EditorUtility.SetDirty(src);
                        sceneDirty = true;
                        wiredTotal++;
                    }
                }

                if (sceneDirty)
                {
                    EditorSceneManager.MarkSceneDirty(scene);
                    EditorSceneManager.SaveScene(scene);
                }
            }

            return wiredTotal;
        }

        public static int WireBossDeathPrefabAudioSources(AudioMixer mixer)
        {
            var prefabPaths = new List<string>();
            if (Directory.Exists(BossDeathPrefabsRoot))
                prefabPaths.AddRange(Directory.GetFiles(BossDeathPrefabsRoot, "*.prefab", SearchOption.AllDirectories));
            if (File.Exists(VaultAPrefabPath))
                prefabPaths.Add(VaultAPrefabPath);

            prefabPaths.Sort(StringComparer.OrdinalIgnoreCase);
            int wiredTotal = 0;

            foreach (string rawPath in prefabPaths)
            {
                string prefabPath = rawPath.Replace('\\', '/');
                GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
                if (root == null)
                    continue;

                try
                {
                    bool dirty = false;
                    AudioSource[] sources = root.GetComponentsInChildren<AudioSource>(true);
                    foreach (AudioSource src in sources)
                    {
                        if (src == null)
                            continue;

                        AudioMixerGroup desired = ResolveMixerGroup(mixer, src);
                        if (desired != null && src.outputAudioMixerGroup != desired)
                        {
                            src.outputAudioMixerGroup = desired;
                            dirty = true;
                            wiredTotal++;
                        }
                    }

                    if (dirty)
                        PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            return wiredTotal;
        }

        private static AudioMixerGroup ResolveMixerGroup(AudioMixer mixer, AudioSource source)
        {
            string goName = source.gameObject != null ? source.gameObject.name : string.Empty;
            string clipName = source.clip != null ? source.clip.name : string.Empty;

            if (ContainsIgnoreCase(goName, "Music") || ContainsIgnoreCase(goName, "IntroAudio") ||
                ContainsIgnoreCase(clipName, "music_") || clipName.StartsWith("mus_", StringComparison.OrdinalIgnoreCase) ||
                ContainsIgnoreCase(clipName, "DeathArena_intro") || ContainsIgnoreCase(clipName, "DeathArena_loop"))
                return FindExactGroup(mixer, AudioSettingsService.GroupMusic);

            // Evaluate VO strictly BEFORE Ambience so clips like "vo_boss2_ambush_mock_01" never match "amb".
            if (ContainsIgnoreCase(goName, "Voice") || ContainsIgnoreCase(goName, "VO") ||
                ContainsIgnoreCase(goName, "Dialogue") || clipName.StartsWith("vo_", StringComparison.OrdinalIgnoreCase))
                return FindExactGroup(mixer, AudioSettingsService.GroupVo);

            if (ContainsIgnoreCase(goName, "Ambien") || ContainsIgnoreCase(goName, "CandleAudio") ||
                ContainsIgnoreCase(goName, "ChamberAudio") || clipName.StartsWith("amb_", StringComparison.OrdinalIgnoreCase) ||
                ContainsIgnoreCase(clipName, "_amb") || ContainsIgnoreCase(clipName, "RoomAmbient"))
                return FindExactGroup(mixer, AudioSettingsService.GroupAmbience);

            if (ContainsIgnoreCase(goName, "Scroll") || ContainsIgnoreCase(goName, "UiAudio") ||
                ContainsIgnoreCase(goName, "UI") || ContainsIgnoreCase(goName, "Menu"))
                return FindExactGroup(mixer, AudioSettingsService.GroupSfxUi);

            return FindExactGroup(mixer, AudioSettingsService.GroupSfxGameplay);
        }

        private static AudioMixerGroup FindExactGroup(AudioMixer mixer, string groupName)
        {
            AudioMixerGroup[] matches = mixer.FindMatchingGroups(groupName);
            if (matches == null || matches.Length == 0)
                return null;

            for (int i = 0; i < matches.Length; i++)
            {
                if (matches[i] != null && string.Equals(matches[i].name, groupName, StringComparison.Ordinal))
                    return matches[i];
            }
            return matches[0];
        }

        private static Dictionary<string, UnityEngine.Object> CollectGroupsByName(MethodInfo getAllGroupsMethod, AudioMixer mixer)
        {
            var result = new Dictionary<string, UnityEngine.Object>(StringComparer.Ordinal);
            if (getAllGroupsMethod.Invoke(mixer, null) is System.Collections.IEnumerable enumerable)
            {
                foreach (object item in enumerable)
                {
                    if (item is UnityEngine.Object obj && !string.IsNullOrEmpty(obj.name))
                        result[obj.name] = obj;
                }
            }
            return result;
        }

        private static void EnsureFolderPath(string assetFolderPath)
        {
            string[] segments = assetFolderPath.Split('/');
            string current = segments[0];
            for (int i = 1; i < segments.Length; i++)
            {
                string next = $"{current}/{segments[i]}";
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, segments[i]);
                current = next;
            }
        }

        private static bool ContainsIgnoreCase(string haystack, string needle)
        {
            return !string.IsNullOrEmpty(haystack) &&
                   haystack.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
