using System;
using UnityEngine;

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

        private RotatingLayer[] _runtimeLayers = Array.Empty<RotatingLayer>();
        private float[] _currentAnglesDeg = Array.Empty<float>();
        private SpriteRenderer[] _layerRenderers = Array.Empty<SpriteRenderer>();
        private Color[] _baseLayerColors = Array.Empty<Color>();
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

        public void SetEclipseState(float speedMultiplier, Color? tint = null)
        {
            if (!_initialized)
            {
                InitializeRig();
            }

            _eclipseSpeedMultiplier = float.IsNaN(speedMultiplier) ? 1f : Mathf.Max(0f, speedMultiplier);
            _hasEclipseTint = tint.HasValue;
            _eclipseTint = tint ?? Color.white;

            if (_layerRenderers == null)
            {
                return;
            }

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

        public void ResetEclipseImmediate()
        {
            SetEclipseState(1f, null);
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
                if (target != null && target.TryGetComponent(out SpriteRenderer sr))
                {
                    _layerRenderers[i] = sr;
                    _baseLayerColors[i] = sr.color;
                }
            }

            _eclipseSpeedMultiplier = 1f;
            _hasEclipseTint = false;
            _eclipseTint = Color.white;
            _initialized = true;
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
