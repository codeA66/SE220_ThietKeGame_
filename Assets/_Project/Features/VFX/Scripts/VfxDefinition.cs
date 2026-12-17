using UnityEngine;

namespace DeadCells.VFX
{
    /// <summary>
    /// A one-shot sprite-sequence effect: frames, playback rate and how many instances to pre-pool.
    /// </summary>
    [CreateAssetMenu(fileName = "Vfx_", menuName = "DeadCells/VFX/Definition")]
    public class VfxDefinition : ScriptableObject
    {
        [SerializeField] private Sprite[] _frames;
        [Tooltip("Playback rate in frames per second.")]
        [SerializeField] private float _fps = 30f;
        [Tooltip("Multiplied with the frames' colours. White frames (e.g. Dead Cells weapon swings) take this colour.")]
        [ColorUsage(true, true)]
        [SerializeField] private Color _tint = Color.white;
        [Tooltip("Uniform scale applied when the effect plays.")]
        [Min(0.01f)]
        [SerializeField] private float _scale = 1f;
        [Tooltip("Sorting order relative to the default layer (player is 0).")]
        [SerializeField] private int _sortingOrder = 1;
        [Tooltip("Instances created up front so playing never allocates.")]
        [Min(1)]
        [SerializeField] private int _prewarmCount = 3;
        [Tooltip("Draw with an unlit material so scene lighting cannot dim the frames, for effects that are light themselves.")]
        [SerializeField] private bool _unlit;
        [Tooltip("Optional material override (e.g. additive HDR glow material for luminous boss spell VFX).")]
        [SerializeField] private Material _materialOverride = null;

        /// <summary>Builds a definition at runtime from generated frames, for effects that have no asset.</summary>
        public static VfxDefinition Create(string definitionName, Sprite[] frames, float fps, float scale, int sortingOrder, int prewarmCount)
        {
            var definition = CreateInstance<VfxDefinition>();
            definition.name = definitionName;
            definition.hideFlags = HideFlags.HideAndDontSave;
            definition._frames = frames;
            definition._fps = fps;
            definition._scale = scale;
            definition._sortingOrder = sortingOrder;
            definition._prewarmCount = prewarmCount;
            return definition;
        }

        public Sprite[] Frames => _frames;
        public float Fps => _fps;
        public float Scale => _scale;
        public Color Tint => _tint;
        public int SortingOrder => _sortingOrder;
        public int PrewarmCount => _prewarmCount;
        public bool Unlit => _unlit;
        public Material MaterialOverride => _materialOverride;

        /// <summary>Marks a runtime-built definition as unlit and returns it.</summary>
        public VfxDefinition AsUnlit()
        {
            _unlit = true;
            return this;
        }

        /// <summary>Assigns a material override on a runtime-built definition and returns it.</summary>
        public VfxDefinition WithMaterialOverride(Material material)
        {
            _materialOverride = material;
            return this;
        }

        /// <summary>Assigns a colour tint on a runtime-built definition and returns it.</summary>
        public VfxDefinition WithTint(Color tint)
        {
            _tint = tint;
            return this;
        }
    }
}
