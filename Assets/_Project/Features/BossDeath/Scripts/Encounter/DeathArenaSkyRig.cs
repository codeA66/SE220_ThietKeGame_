using System;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Zero-allocation runtime rig driving the Dead Cells DeathArena Spine sky vortex (skeleton.json)
    /// without a Spine runtime dependency: applies the exact bone_perspectate squash (scaleY = 0.454)
    /// and smoothly rotates vortex and cloud0..8 child transforms around Z (-360 / 53.3333 deg/s base
    /// with subtle counter-rotation on outer cloud layers).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DeathArenaSkyRig : MonoBehaviour
    {
        public const float PerspectiveScaleY = 0.454f;
        public const float SpineCycleDurationSeconds = 53.3333f;
        public const float DefaultVortexDegreesPerSecond = -360f / SpineCycleDurationSeconds;
        public const float DefaultOuterCloudCounterDegreesPerSecond = 2.25f;

        [Serializable]
        public struct RotatingLayer
        {
            public Transform Target;
            public float DegreesPerSecond;
        }

        [Header("Perspective Rig (bone_perspectate)")]
        [SerializeField] private Transform _perspectiveRoot;
        [SerializeField] private Vector3 _perspectiveScale = new Vector3(1f, PerspectiveScaleY, 1f);

        [Header("Rotation Layers")]
        [SerializeField] private float _vortexDegreesPerSecond = DefaultVortexDegreesPerSecond;
        [SerializeField] private float _outerCloudCounterDegreesPerSecond = DefaultOuterCloudCounterDegreesPerSecond;
        [SerializeField] private RotatingLayer[] _layers = Array.Empty<RotatingLayer>();
        [SerializeField] private bool _autoDiscoverChildrenIfEmpty = true;

        [Header("Atmosphere & Lighting Sweep Targets (Phase 2)")]
        [SerializeField] private SpriteRenderer _skyAtmosphereWash;
        [SerializeField] private SpriteRenderer _fogBandRenderer;
        [SerializeField] private Light2D _globalLight;
        [SerializeField] private Light2D _moonKeyLight;
        [SerializeField] private SpriteRenderer[] _moonRayRenderers = Array.Empty<SpriteRenderer>();
        [SerializeField] private Light2D[] _brazierLights = Array.Empty<Light2D>();
        [SerializeField] private SpriteRenderer[] _brazierFlameRenderers = Array.Empty<SpriteRenderer>();
        [SerializeField] private SpriteRenderer[] _parallaxMidRenderers = Array.Empty<SpriteRenderer>();
        [SerializeField] private SpriteRenderer[] _groundMistRenderers = Array.Empty<SpriteRenderer>();
        [SerializeField] private GameObject[] _phase1BurstFxRoots = Array.Empty<GameObject>();

        private RotatingLayer[] _runtimeLayers = Array.Empty<RotatingLayer>();
        private float[] _currentAnglesDeg = Array.Empty<float>();
        private SpriteRenderer[] _layerRenderers = Array.Empty<SpriteRenderer>();
        private Color[] _baseLayerColors = Array.Empty<Color>();
        private Color _baseSkyWashColor = new Color(0f, 0f, 0f, 0f);
        private Color _baseFogColor = new Color(0.36f, 0.64f, 0.76f, 0.70f);
        private Color _baseGlobalLightColor = Color.white;
        private float _baseGlobalLightIntensity = 0.43f;
        private Color _baseMoonKeyColor = Color.white;
        private float _baseMoonKeyIntensity = 0.80f;
        private Color[] _baseMoonRayColors = Array.Empty<Color>();
        private Color[] _baseBrazierLightColors = Array.Empty<Color>();
        private Color[] _baseBrazierFlameColors = Array.Empty<Color>();
        private Color[] _baseParallaxMidColors = Array.Empty<Color>();
        private Color[] _baseGroundMistColors = Array.Empty<Color>();
        private bool[] _baseBurstFxActive = Array.Empty<bool>();
        private float _eclipseSpeedMultiplier = 1f;
        private bool _hasEclipseTint;
        private Color _eclipseTint = Color.white;
        private bool _initialized;

        public Transform PerspectiveRoot => _perspectiveRoot;
        public Vector3 PerspectiveScale => _perspectiveScale;
        public int LayerCount => _runtimeLayers != null ? _runtimeLayers.Length : 0;
        public float EclipseSpeedMultiplier => _eclipseSpeedMultiplier;
        public bool HasEclipseTint => _hasEclipseTint;
        public Color ActiveEclipseTint => _eclipseTint;

        private void Awake()
        {
            InitializeRig();
        }

        private void OnEnable()
        {
            if (!_initialized)
            {
                InitializeRig();
            }
            else
            {
                ApplyPerspectiveScale();
            }
        }

        private void Update()
        {
            Tick(Time.deltaTime);
        }

        public void Configure(
            Transform perspectiveRoot,
            RotatingLayer[] layers = null,
            float perspectiveScaleY = PerspectiveScaleY,
            float vortexDegreesPerSecond = DefaultVortexDegreesPerSecond,
            float outerCloudCounterDegreesPerSecond = DefaultOuterCloudCounterDegreesPerSecond)
        {
            _perspectiveRoot = perspectiveRoot;
            _perspectiveScale = new Vector3(1f, Mathf.Max(0.01f, perspectiveScaleY), 1f);
            _vortexDegreesPerSecond = vortexDegreesPerSecond;
            _outerCloudCounterDegreesPerSecond = outerCloudCounterDegreesPerSecond;
            _layers = layers ?? Array.Empty<RotatingLayer>();
            _initialized = false;
            InitializeRig();
        }

        public void ConfigureAtmosphere(
            SpriteRenderer skyAtmosphereWash,
            SpriteRenderer fogBandRenderer,
            Light2D globalLight,
            Light2D moonKeyLight,
            SpriteRenderer[] moonRayRenderers,
            Light2D[] brazierLights,
            SpriteRenderer[] brazierFlameRenderers,
            SpriteRenderer[] parallaxMidRenderers = null,
            SpriteRenderer[] groundMistRenderers = null,
            GameObject[] phase1BurstFxRoots = null)
        {
            _skyAtmosphereWash = skyAtmosphereWash;
            _fogBandRenderer = fogBandRenderer;
            _globalLight = globalLight;
            _moonKeyLight = moonKeyLight;
            _moonRayRenderers = moonRayRenderers ?? Array.Empty<SpriteRenderer>();
            _brazierLights = brazierLights ?? Array.Empty<Light2D>();
            _brazierFlameRenderers = brazierFlameRenderers ?? Array.Empty<SpriteRenderer>();
            if (parallaxMidRenderers != null) _parallaxMidRenderers = parallaxMidRenderers;
            if (groundMistRenderers != null) _groundMistRenderers = groundMistRenderers;
            if (phase1BurstFxRoots != null) _phase1BurstFxRoots = phase1BurstFxRoots;
            _initialized = false;
            InitializeRig();
        }

        public void SetEclipseState(float speedMultiplier, Color? tint = null)
        {
            if (!_initialized)
            {
                InitializeRig();
            }

            _eclipseSpeedMultiplier = float.IsNaN(speedMultiplier) ? 1f : Mathf.Max(0f, speedMultiplier);
            _hasEclipseTint = tint.HasValue;
            _eclipseTint = tint ?? Color.white;

            if (_layerRenderers != null)
            {
                for (int i = 0; i < _layerRenderers.Length; i++)
                {
                    SpriteRenderer sr = _layerRenderers[i];
                    if (sr == null)
                    {
                        continue;
                    }

                    sr.color = _hasEclipseTint ? _baseLayerColors[i] * _eclipseTint : _baseLayerColors[i];
                }
            }

            if (!_hasEclipseTint)
            {
                RestoreBaseAtmosphere();
            }
        }

        public void SetAtmosphere(
            float speedMultiplier,
            Color vortexTint,
            Color skyWashColor,
            Color fogColor,
            Color globalLightColor,
            float globalLightIntensity,
            Color brazierColor,
            float moonRayAlpha,
            Color? moonRayTintOverride = null,
            Color? parallaxMidTint = null,
            Color? groundMistTint = null,
            bool suppressPhase1BurstFx = false)
        {
            SetEclipseState(speedMultiplier, vortexTint);

            if (_skyAtmosphereWash != null)
            {
                _skyAtmosphereWash.color = skyWashColor;
            }

            if (_fogBandRenderer != null)
            {
                _fogBandRenderer.color = fogColor;
            }

            if (_globalLight != null)
            {
                _globalLight.color = globalLightColor;
                _globalLight.intensity = Mathf.Max(0.05f, globalLightIntensity);
            }

            if (_moonKeyLight != null)
            {
                _moonKeyLight.color = moonRayTintOverride ?? globalLightColor;
                _moonKeyLight.intensity = Mathf.Lerp(0.45f, 1.15f, Mathf.Clamp01(moonRayAlpha));
            }

            if (_moonRayRenderers != null)
            {
                Color rayRgb = moonRayTintOverride ?? globalLightColor;
                for (int i = 0; i < _moonRayRenderers.Length; i++)
                {
                    SpriteRenderer raySr = _moonRayRenderers[i];
                    if (raySr == null)
                    {
                        continue;
                    }

                    float baseAlpha = i < _baseMoonRayColors.Length ? _baseMoonRayColors[i].a : 0.85f;
                    raySr.color = new Color(rayRgb.r, rayRgb.g, rayRgb.b, baseAlpha * Mathf.Clamp01(moonRayAlpha));
                }
            }

            if (_brazierLights != null)
            {
                for (int i = 0; i < _brazierLights.Length; i++)
                {
                    if (_brazierLights[i] != null)
                    {
                        _brazierLights[i].color = brazierColor;
                    }
                }
            }

            if (_brazierFlameRenderers != null)
            {
                for (int i = 0; i < _brazierFlameRenderers.Length; i++)
                {
                    SpriteRenderer flameSr = _brazierFlameRenderers[i];
                    if (flameSr != null)
                    {
                        float alpha = i < _baseBrazierFlameColors.Length ? _baseBrazierFlameColors[i].a : 0.92f;
                        flameSr.color = new Color(brazierColor.r, brazierColor.g, brazierColor.b, alpha);
                    }
                }
            }

            if (parallaxMidTint.HasValue && _parallaxMidRenderers != null)
            {
                Color tint = parallaxMidTint.Value;
                for (int i = 0; i < _parallaxMidRenderers.Length; i++)
                {
                    SpriteRenderer midSr = _parallaxMidRenderers[i];
                    if (midSr != null)
                    {
                        Color baseColor = i < _baseParallaxMidColors.Length ? _baseParallaxMidColors[i] : Color.white;
                        midSr.color = baseColor * tint;
                    }
                }
            }

            if (groundMistTint.HasValue && _groundMistRenderers != null)
            {
                Color mist = groundMistTint.Value;
                for (int i = 0; i < _groundMistRenderers.Length; i++)
                {
                    SpriteRenderer mistSr = _groundMistRenderers[i];
                    if (mistSr != null)
                    {
                        float baseAlpha = i < _baseGroundMistColors.Length ? _baseGroundMistColors[i].a : 0.72f;
                        mistSr.color = new Color(mist.r, mist.g, mist.b, baseAlpha * mist.a);
                    }
                }
            }

            if (_phase1BurstFxRoots != null)
            {
                for (int i = 0; i < _phase1BurstFxRoots.Length; i++)
                {
                    GameObject fxRoot = _phase1BurstFxRoots[i];
                    if (fxRoot != null)
                    {
                        bool desiredActive = !suppressPhase1BurstFx && (i >= _baseBurstFxActive.Length || _baseBurstFxActive[i]);
                        if (fxRoot.activeSelf != desiredActive)
                        {
                            fxRoot.SetActive(desiredActive);
                        }
                    }
                }
            }
        }

        public void ResetEclipseImmediate()
        {
            SetEclipseState(1f, null);
        }

        private void RestoreBaseAtmosphere()
        {
            if (_skyAtmosphereWash != null)
            {
                _skyAtmosphereWash.color = _baseSkyWashColor;
            }

            if (_fogBandRenderer != null)
            {
                _fogBandRenderer.color = _baseFogColor;
            }

            if (_globalLight != null)
            {
                _globalLight.color = _baseGlobalLightColor;
                _globalLight.intensity = _baseGlobalLightIntensity;
            }

            if (_moonKeyLight != null)
            {
                _moonKeyLight.color = _baseMoonKeyColor;
                _moonKeyLight.intensity = _baseMoonKeyIntensity;
            }

            if (_moonRayRenderers != null)
            {
                for (int i = 0; i < _moonRayRenderers.Length && i < _baseMoonRayColors.Length; i++)
                {
                    if (_moonRayRenderers[i] != null)
                    {
                        _moonRayRenderers[i].color = _baseMoonRayColors[i];
                    }
                }
            }

            if (_brazierLights != null)
            {
                for (int i = 0; i < _brazierLights.Length && i < _baseBrazierLightColors.Length; i++)
                {
                    if (_brazierLights[i] != null)
                    {
                        _brazierLights[i].color = _baseBrazierLightColors[i];
                    }
                }
            }

            if (_brazierFlameRenderers != null)
            {
                for (int i = 0; i < _brazierFlameRenderers.Length && i < _baseBrazierFlameColors.Length; i++)
                {
                    if (_brazierFlameRenderers[i] != null)
                    {
                        _brazierFlameRenderers[i].color = _baseBrazierFlameColors[i];
                    }
                }
            }

            if (_parallaxMidRenderers != null)
            {
                for (int i = 0; i < _parallaxMidRenderers.Length && i < _baseParallaxMidColors.Length; i++)
                {
                    if (_parallaxMidRenderers[i] != null)
                    {
                        _parallaxMidRenderers[i].color = _baseParallaxMidColors[i];
                    }
                }
            }

            if (_groundMistRenderers != null)
            {
                for (int i = 0; i < _groundMistRenderers.Length && i < _baseGroundMistColors.Length; i++)
                {
                    if (_groundMistRenderers[i] != null)
                    {
                        _groundMistRenderers[i].color = _baseGroundMistColors[i];
                    }
                }
            }

            if (_phase1BurstFxRoots != null)
            {
                for (int i = 0; i < _phase1BurstFxRoots.Length && i < _baseBurstFxActive.Length; i++)
                {
                    if (_phase1BurstFxRoots[i] != null && _phase1BurstFxRoots[i].activeSelf != _baseBurstFxActive[i])
                    {
                        _phase1BurstFxRoots[i].SetActive(_baseBurstFxActive[i]);
                    }
                }
            }
        }

        public void Tick(float deltaTime)
        {
            if (!_initialized)
            {
                InitializeRig();
            }

            if (deltaTime <= 0f || _runtimeLayers == null || _runtimeLayers.Length == 0)
            {
                return;
            }

            for (int i = 0; i < _runtimeLayers.Length; i++)
            {
                Transform target = _runtimeLayers[i].Target;
                if (target == null)
                {
                    continue;
                }

                float angle = _currentAnglesDeg[i] + _runtimeLayers[i].DegreesPerSecond * _eclipseSpeedMultiplier * deltaTime;
                angle %= 360f;
                _currentAnglesDeg[i] = angle;
                target.localRotation = Quaternion.Euler(0f, 0f, angle);
            }
        }

        private void InitializeRig()
        {
            if (_perspectiveRoot == null)
            {
                _perspectiveRoot = transform.Find("PerspectiveRoot")
                    ?? transform.Find("bone_perspectate")
                    ?? transform;
            }

            ApplyPerspectiveScale();

            if (_layers != null && _layers.Length > 0)
            {
                _runtimeLayers = new RotatingLayer[_layers.Length];
                Array.Copy(_layers, _runtimeLayers, _layers.Length);
            }
            else if (_autoDiscoverChildrenIfEmpty && _perspectiveRoot != null)
            {
                int childCount = _perspectiveRoot.childCount;
                _runtimeLayers = new RotatingLayer[childCount];
                for (int i = 0; i < childCount; i++)
                {
                    Transform child = _perspectiveRoot.GetChild(i);
                    _runtimeLayers[i] = new RotatingLayer
                    {
                        Target = child,
                        DegreesPerSecond = ResolveDefaultSpeed(child != null ? child.name : string.Empty, i)
                    };
                }
            }
            else
            {
                _runtimeLayers = Array.Empty<RotatingLayer>();
            }

            _currentAnglesDeg = new float[_runtimeLayers.Length];
            _layerRenderers = new SpriteRenderer[_runtimeLayers.Length];
            _baseLayerColors = new Color[_runtimeLayers.Length];
            for (int i = 0; i < _runtimeLayers.Length; i++)
            {
                Transform target = _runtimeLayers[i].Target;
                _currentAnglesDeg[i] = target != null ? target.localEulerAngles.z : 0f;
                if (target != null)
                {
                    SpriteRenderer sr = target.TryGetComponent(out SpriteRenderer directSr)
                        ? directSr
                        : target.GetComponentInChildren<SpriteRenderer>(true);
                    if (sr != null)
                    {
                        _layerRenderers[i] = sr;
                        _baseLayerColors[i] = sr.color;
                    }
                }
            }

            if (_skyAtmosphereWash != null) _baseSkyWashColor = _skyAtmosphereWash.color;
            if (_fogBandRenderer != null) _baseFogColor = _fogBandRenderer.color;
            if (_globalLight != null)
            {
                _baseGlobalLightColor = _globalLight.color;
                _baseGlobalLightIntensity = _globalLight.intensity;
            }
            if (_moonKeyLight != null)
            {
                _baseMoonKeyColor = _moonKeyLight.color;
                _baseMoonKeyIntensity = _moonKeyLight.intensity;
            }

            _baseMoonRayColors = CaptureColors(_moonRayRenderers);
            _baseBrazierLightColors = CaptureLightColors(_brazierLights);
            _baseBrazierFlameColors = CaptureColors(_brazierFlameRenderers);
            _baseParallaxMidColors = CaptureColors(_parallaxMidRenderers);
            _baseGroundMistColors = CaptureColors(_groundMistRenderers);
            _baseBurstFxActive = CaptureActiveStates(_phase1BurstFxRoots);

            _eclipseSpeedMultiplier = 1f;
            _hasEclipseTint = false;
            _eclipseTint = Color.white;
            _initialized = true;
        }

        private static bool[] CaptureActiveStates(GameObject[] roots)
        {
            if (roots == null || roots.Length == 0)
            {
                return Array.Empty<bool>();
            }

            var states = new bool[roots.Length];
            for (int i = 0; i < roots.Length; i++)
            {
                states[i] = roots[i] != null && roots[i].activeSelf;
            }

            return states;
        }

        private static Color[] CaptureColors(SpriteRenderer[] renderers)
        {
            if (renderers == null || renderers.Length == 0)
            {
                return Array.Empty<Color>();
            }

            var colors = new Color[renderers.Length];
            for (int i = 0; i < renderers.Length; i++)
            {
                colors[i] = renderers[i] != null ? renderers[i].color : Color.white;
            }

            return colors;
        }

        private static Color[] CaptureLightColors(Light2D[] lights)
        {
            if (lights == null || lights.Length == 0)
            {
                return Array.Empty<Color>();
            }

            var colors = new Color[lights.Length];
            for (int i = 0; i < lights.Length; i++)
            {
                colors[i] = lights[i] != null ? lights[i].color : Color.white;
            }

            return colors;
        }

        private void ApplyPerspectiveScale()
        {
            if (_perspectiveRoot == null)
            {
                return;
            }

            _perspectiveRoot.localScale = _perspectiveScale;
        }

        private float ResolveDefaultSpeed(string childName, int childIndex)
        {
            if (string.IsNullOrEmpty(childName))
            {
                return _vortexDegreesPerSecond;
            }

            if (childName.IndexOf("vortex", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return _vortexDegreesPerSecond;
            }

            // Outer cloud rings gently counter-rotate for atmospheric depth against the vortex swirl.
            if (childName.IndexOf("cloud1", StringComparison.OrdinalIgnoreCase) >= 0 ||
                childName.IndexOf("cloud2", StringComparison.OrdinalIgnoreCase) >= 0 ||
                childName.IndexOf("cloud3", StringComparison.OrdinalIgnoreCase) >= 0 ||
                childName.IndexOf("cloud5", StringComparison.OrdinalIgnoreCase) >= 0 ||
                childName.IndexOf("cloud7", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                float variation = 0.85f + (childIndex % 4) * 0.15f;
                return _outerCloudCounterDegreesPerSecond * variation;
            }

            // Inner cloud rings follow the main vortex rotation with slight parallax speed separation.
            if (childName.IndexOf("cloud0", StringComparison.OrdinalIgnoreCase) >= 0 ||
                childName.IndexOf("cloud4", StringComparison.OrdinalIgnoreCase) >= 0 ||
                childName.IndexOf("cloud6", StringComparison.OrdinalIgnoreCase) >= 0 ||
                childName.IndexOf("cloud8", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                float variation = 0.90f + (childIndex % 3) * 0.15f;
                return _vortexDegreesPerSecond * variation;
            }

            return _vortexDegreesPerSecond * 0.75f;
        }
    }
}
