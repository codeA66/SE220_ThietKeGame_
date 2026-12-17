using UnityEngine;
using UnityEngine.UI;

namespace DeadCells.HUD
{
    [DisallowMultipleComponent]
    public sealed class HealthBarView : MonoBehaviour
    {
        private static readonly Color TrailSparkColor = new Color32(255, 241, 196, 255); // #FFF1C4
        private static readonly Color RallyFillColor = new Color32(224, 120, 40, 255);   // #E07828

        [SerializeField] private RectTransform _fill;
        [SerializeField] private RectTransform _trailFill;
        [SerializeField] private Text _value;
        [SerializeField, Min(0f)] private float _trailHoldDuration = 0.15f;
        [SerializeField, Min(0.01f)] private float _trailShrinkSpeed = 1.5f;

        private float _currentFraction = 1f;
        private float _trailFraction = 1f;
        private float _rallyFraction;
        private float _holdTimer;
        private bool _initialized;

        private Image _trailSparkImage;
        private RectTransform _rallyFill;
        private Image _rallyFillImage;

        public float CurrentFillFraction => _currentFraction;
        public float TrailFillFraction => _trailFraction;
        public float RallyFillFraction => _rallyFraction;

        public RectTransform Fill => _fill;
        public RectTransform TrailFill => _trailFill;
        public Text Value => _value;

        public void Render(int current, int max)
        {
            float fraction = max > 0 ? Mathf.Clamp01((float)current / max) : 0f;
            if (!_initialized)
            {
                _initialized = true;
                _currentFraction = fraction;
                _trailFraction = fraction;
                _holdTimer = 0f;
            }
            else if (fraction < _currentFraction)
            {
                _currentFraction = fraction;
                _holdTimer = _trailHoldDuration;
            }
            else
            {
                _currentFraction = fraction;
                if (_currentFraction >= _trailFraction)
                {
                    _trailFraction = _currentFraction;
                    _holdTimer = 0f;
                }
            }

            ApplyAnchor(_fill, _currentFraction);
            ApplyAnchor(_trailFill, _trailFraction);
            UpdateTrailSparkVisibility();
            if (_rallyFill != null)
                ApplyRallyVisual();

            if (_value != null)
                _value.text = $"{current} / {max}";
        }

        /// <summary>
        /// Renders the optional Dead Cells orange-gold rally recover window behind the primary fill
        /// without altering linear <see cref="TickTrail"/> damage-lag behavior.
        /// </summary>
        public void RenderRally(float rallyFraction)
        {
            _rallyFraction = Mathf.Clamp01(rallyFraction);
            if (_rallyFraction <= _currentFraction + 0.001f)
            {
                if (_rallyFillImage != null)
                    _rallyFillImage.enabled = false;
                return;
            }

            EnsureRallyFill();
            ApplyRallyVisual();
        }

        /// <summary>
        /// Ensures a crisp 2px bright leading spark edge (#FFF1C4) sits at the right edge of the damage trail.
        /// </summary>
        public void EnsureTrailSpark()
        {
            if (_trailFill == null || _trailSparkImage != null)
                return;

            Transform existing = _trailFill.Find("TrailSpark");
            GameObject sparkGo;
            if (existing != null)
            {
                sparkGo = existing.gameObject;
                _trailSparkImage = sparkGo.GetComponent<Image>() ?? sparkGo.AddComponent<Image>();
            }
            else
            {
                sparkGo = new GameObject("TrailSpark", typeof(RectTransform), typeof(Image));
                sparkGo.transform.SetParent(_trailFill, false);
                _trailSparkImage = sparkGo.GetComponent<Image>();
            }

            var sparkRect = (RectTransform)sparkGo.transform;
            sparkRect.anchorMin = new Vector2(1f, 0f);
            sparkRect.anchorMax = new Vector2(1f, 1f);
            sparkRect.pivot = new Vector2(1f, 0.5f);
            sparkRect.anchoredPosition = Vector2.zero;
            sparkRect.sizeDelta = new Vector2(2f, 0f);

            _trailSparkImage.color = TrailSparkColor;
            _trailSparkImage.raycastTarget = false;
            UpdateTrailSparkVisibility();
        }

        private void Update() => TickTrail(Time.unscaledDeltaTime);

        public void TickTrail(float unscaledDeltaTime)
        {
            if (!_initialized || _trailFraction <= _currentFraction)
                return;

            float dt = Mathf.Max(0f, unscaledDeltaTime);
            if (_holdTimer > 0f)
            {
                float consumed = Mathf.Min(_holdTimer, dt);
                _holdTimer -= consumed;
                dt -= consumed;
            }

            if (dt > 0f)
            {
                _trailFraction = Mathf.MoveTowards(_trailFraction, _currentFraction, _trailShrinkSpeed * dt);
                ApplyAnchor(_trailFill, _trailFraction);
                UpdateTrailSparkVisibility();
            }
        }

        private void EnsureRallyFill()
        {
            if (_rallyFill != null || _fill == null || _fill.parent == null)
                return;

            Transform parent = _fill.parent;
            Transform existing = parent.Find("RallyFill");
            GameObject rallyGo;
            if (existing != null)
            {
                rallyGo = existing.gameObject;
                _rallyFill = (RectTransform)existing;
                _rallyFillImage = rallyGo.GetComponent<Image>() ?? rallyGo.AddComponent<Image>();
            }
            else
            {
                rallyGo = new GameObject("RallyFill", typeof(RectTransform), typeof(Image));
                rallyGo.transform.SetParent(parent, false);
                _rallyFill = (RectTransform)rallyGo.transform;
                _rallyFillImage = rallyGo.GetComponent<Image>();
            }

            _rallyFill.anchorMin = Vector2.zero;
            _rallyFill.anchorMax = new Vector2(_currentFraction, 1f);
            _rallyFill.pivot = new Vector2(0.5f, 0.5f);
            _rallyFill.offsetMin = Vector2.zero;
            _rallyFill.offsetMax = Vector2.zero;

            // Keep sibling order strictly TrailFill < RallyFill < Fill.
            int fillIndex = _fill.GetSiblingIndex();
            _rallyFill.SetSiblingIndex(fillIndex);

            _rallyFillImage.color = RallyFillColor;
            _rallyFillImage.raycastTarget = false;
        }

        private void ApplyRallyVisual()
        {
            if (_rallyFill == null || _rallyFillImage == null)
                return;

            float target = Mathf.Max(_currentFraction, _rallyFraction);
            bool visible = target > _currentFraction + 0.001f;
            _rallyFillImage.enabled = visible;
            if (visible)
                ApplyAnchor(_rallyFill, target);
        }

        private void UpdateTrailSparkVisibility()
        {
            if (_trailSparkImage == null)
                return;

            _trailSparkImage.enabled = _initialized && (_trailFraction - _currentFraction) > 0.004f;
        }

        private static void ApplyAnchor(RectTransform target, float fraction)
        {
            if (target == null)
                return;
            Vector2 end = target.anchorMax;
            end.x = fraction;
            target.anchorMax = end;
        }
    }
}
