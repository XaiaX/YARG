// pattern: Imperative Shell
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using YARG.Core;
using YARG.Core.Logging;
using YARG.Gameplay.Player;
using YARG.Helpers.Extensions;
using YARG.Themes;

namespace YARG.Gameplay.Visuals
{
    public class LaneElement : TrackElement<TrackPlayer>
    {
        // Maximum time in seconds where consecutive lanes at the same note index should be combined
        public const float COMBINE_LANE_THRESHOLD = 0.1f;

        private const float FULL_WIDTH_LANE_SCALE = 0.5f;

        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        private const string EMISSION_ENABLED_KEYWORD = "_EMISSION_ENABLED";
        private const string EMISSION_DISABLED_KEYWORD = "_EMISSION_DISABLED";
        private const string EMISSION_COLORCORRECTION = "_EMISSION_ENABLED_WITH_COLOR_CORRECTION";

        private static Dictionary<Instrument,float> _scaleByInstrument = new();

        public static void DefineLaneScale(Instrument instrument, int subdivisions, bool rescaling = false)
        {
            if (_scaleByInstrument.ContainsKey(instrument) && !rescaling)
            {
                return;
            }

            float laneScaleX = TrackPlayer.TRACK_WIDTH / subdivisions;

            if (rescaling && _scaleByInstrument.ContainsKey(instrument))
            {
                _scaleByInstrument[instrument] = laneScaleX;
            }
            else
            {
                _scaleByInstrument.Add(instrument, laneScaleX);
            }
        }

        [SerializeField]
        private Transform _meshTransform;

        [SerializeField]
        private Transform _endCapPlacement;

        [Space]
        [SerializeField]
        private SkinnedMeshRenderer _meshRenderer;

        [Space]
        [SerializeField]
        private int _innerMaterialIndex;


        public override double ElementTime => _startTime;
        [HideInInspector]
        public double EndTime;

        protected override float RemovePointOffset => _zLength;

        private Material _innerMaterial;
        private int      _startIndex;
        private int      _endIndex = -1;

        private double _startTime;

        private float _xPosition;
        private float _xOffset;

        private float _zLength;

        private float _scale;
        internal float? CapDepthScale { private get; set; }

        private Color _color;

        private bool _isFullWidth = false;
        private EliteDrumsRollLayout.PathPoint[] _rollPath;
        private ShapedRollMesh _shapedRoll;

        internal float StrikeOffset { set => StrikeLineOffset = value; }

        internal void SetRollPath(EliteDrumsRollLayout.PathPoint[] path) => _rollPath = path;

        public void SetAppearance(Instrument instrument, int index, float lateralPosition, int subdivisions, Color color)
        {
            _xPosition = GetElementX(lateralPosition, subdivisions);

            SetAppearance(instrument, index, _xPosition, color);
        }

        public void SetAppearance(Instrument instrument, int index, float lateralPosition, int subdivisions,
            Color color, float scale)
        {
            _xPosition = GetElementX(lateralPosition, subdivisions);

            SetAppearance(instrument, index, _xPosition, color, scale);
        }

        public void SetAppearance(Instrument instrument, int index, float xPosition, Color color)
        {
            SetAppearance(instrument, index, xPosition, color, _scaleByInstrument[instrument]);
        }

        public void SetAppearance(Instrument instrument, int index, float xPosition, Color color, float scale)
        {
            _startIndex = index;
            _xPosition = xPosition;
            _scale = scale;
            _color = color;
        }

        public void SetEmissionColor(float normalizedTime)
        {
            SetEmissionColor(_color, normalizedTime);
        }

        // Emission color independent of the lane's base color (e.g. 6-fret BRE lanes
        // are black at rest but glow white when hit)
        public void SetEmissionColor(Color emissionColor, float normalizedTime)
        {
            // var strength = 1 - Mathf.Sin(Mathf.Pow(normalizedTime, 0.5f) * 1.6f);
            // var strength = Mathf.Atan(normalizedTime * 8) * -0.69f + 1;
            var strength = 1 - Mathf.Pow(normalizedTime, 0.2f);
            var newColor = emissionColor * strength;

            _innerMaterial.SetColor(EmissionColor, newColor);
            _innerMaterial.DisableKeyword(EMISSION_DISABLED_KEYWORD);
            _innerMaterial.DisableKeyword(EMISSION_COLORCORRECTION);
            _innerMaterial.EnableKeyword(EMISSION_ENABLED_KEYWORD);
        }

        public void ResetEmissionState()
        {
            _innerMaterial.SetColor(EmissionColor, _color);
            _innerMaterial.DisableKeyword(EMISSION_ENABLED_KEYWORD);
            _innerMaterial.EnableKeyword(EMISSION_DISABLED_KEYWORD);
        }

        public void MultiplyScale(float scaleOffset)
        {
            _scale *= scaleOffset;

            if (Initialized)
            {
                RenderScale();
            }
        }

        public void SetTimeRange(double startTime, double endTime)
        {
            _startTime = startTime;
            EndTime = endTime;

            _zLength = GetZPositionAtTime(endTime) - GetZPositionAtTime(startTime);

            if (Initialized)
            {
                RenderLength();
            }
        }

        public void SetIndexRange(int startIndex, int endIndex)
        {
            if (endIndex == startIndex)
            {
                endIndex = -1;
            }

            _startIndex = startIndex;
            _endIndex = endIndex;
        }

        public bool ContainsIndex(int index)
        {
            if (_endIndex == -1)
            {
                return index == _startIndex;
            }

            return index >= _startIndex && index <= _endIndex;
        }

        public void SetXPosition(float position)
        {
            if (position == _xPosition)
            {
                return;
            }

            _xPosition = position;

            if (Initialized)
            {
                transform.localPosition = transform.localPosition.WithX(_xPosition + _xOffset);
            }
        }

        public void OffsetXPosition(float offset)
        {
            if (offset == _xOffset)
            {
                return;
            }

            _xOffset = offset;

            if (Initialized)
            {
                transform.localPosition = transform.localPosition.WithX(_xPosition + _xOffset);
            }
        }

        public void ToggleFullWidth(bool state)
        {
            if (state == _isFullWidth)
            {
                return;
            }

            _isFullWidth = state;

            //_meshRenderer.sortingOrder += _isFullWidth ? -50 : 50;
            _meshTransform.localPosition = _meshTransform.localPosition.WithY(_isFullWidth ? -0.01f : 0);

            if (Initialized)
            {
                RenderFullWidth();
            }
        }

        protected override void InitializeElement()
        {
            RenderFullWidth();
            RenderScale();

            // Set position
            // Prevent mesh overlap with adjacent lanes
            transform.localPosition = transform.localPosition.WithX(_xPosition + _xOffset);

            // Initialize material
            _innerMaterial = _meshRenderer.materials[_innerMaterialIndex];
            _innerMaterial.color = _color;

            if (_isFullWidth)
            {
                var newColor = _color / 48f;

                _innerMaterial.SetColor(EmissionColor, newColor);
                _innerMaterial.DisableKeyword(EMISSION_DISABLED_KEYWORD);
                _innerMaterial.DisableKeyword(EMISSION_COLORCORRECTION);
                _innerMaterial.EnableKeyword(EMISSION_ENABLED_KEYWORD);
            }
            else
            {
                ResetEmissionState();
            }

            if (_rollPath != null)
            {
                _shapedRoll ??= new ShapedRollMesh(transform, _meshRenderer);
                _shapedRoll.Build(_rollPath, _zLength);
            }
        }

        protected override void UpdateElement()
        {
        }

        protected override void HideElement()
        {
            _shapedRoll?.Hide();
            _rollPath = null;
            CapDepthScale = null;
            StrikeLineOffset = 0f;
            ToggleFullWidth(false);
        }

        protected override void GameplayDestroy() => _shapedRoll?.Dispose();

        private void RenderLength()
        {
            // Imported armature scale is not exactly 50. An approximate 0.02
            // conversion accumulates enough error to hide long lanes' final gems.
            // Measure the bone's axis in lane space; only the end cap moves.
            float unitsPerBoneUnit = transform.InverseTransformVector(
                _endCapPlacement.parent.TransformVector(Vector3.up)).z;
            if (float.IsFinite(unitsPerBoneUnit) && Mathf.Abs(unitsPerBoneUnit) > Mathf.Epsilon)
                _endCapPlacement.localPosition = _endCapPlacement.localPosition.WithY(_zLength / unitsPerBoneUnit);
        }

        private void RenderScale()
        {
            _meshTransform.localScale = new Vector3(_scale, 1f, CapDepthScale ?? _scale);
            RenderLength();
        }

        private void RenderFullWidth()
        {
            // This is the only shape key on the mesh, has an index of 0
            _meshRenderer.SetBlendShapeWeight(0, _isFullWidth ? 100 : 0);

            if (_isFullWidth == true)
            {
                SetXPosition(0);

                _scale = FULL_WIDTH_LANE_SCALE * ((Player != null ? Player.HighwayWidth : TrackPlayer.TRACK_WIDTH) / TrackPlayer.TRACK_WIDTH);

                if (Initialized)
                {
                    RenderScale();
                }
            }
            else
            {
                _meshTransform.localPosition.WithY(0);
            }
        }
    }
}