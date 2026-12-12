using UnityEngine;

namespace YARG.Gameplay.Visuals
{
    public sealed class FiestaKickSlices : MonoBehaviour
    {
        [SerializeField] private MeshFilter _leftOrSingle;
        [SerializeField] private MeshFilter _right;
        [SerializeField] private bool _whiteTop;
        private Beam _leftBeam;
        private Beam _rightBeam;

        public void SetBeams(MeshFilter leftOrSingle, MeshFilter right, bool whiteTop = false)
        {
            _leftOrSingle = leftOrSingle;
            _right = right;
            _whiteTop = whiteTop;
        }

        internal static bool TryConfigureClassicFlam(NoteGroup group, Transform highway, float width, int laneCount,
            int firstHand, int secondHand, bool lefty)
        {
            var slices = group.GetComponentInChildren<FiestaKickSlices>(true);
            if (slices == null) return false;
            int occupied = 0;
            if (firstHand >= 0 && firstHand < laneCount) occupied |= 1 << firstHand;
            if (secondHand >= 0 && secondHand < laneCount) occupied |= 1 << secondHand;
            bool found = FiestaKickPlacement.FindFlamGap(laneCount, null, width, lefty, occupied, false,
                0f, 0f, out float left, out float right);
            slices.Configure(highway, width, false, 0f, 0f, found, left, right);
            return true;
        }

        public void Configure(Transform highwaySpace, float highwayWidth, bool hasPedal,
            float pedalLeft, float pedalRight, bool hasFlamGap, float gapLeft, float gapRight)
        {
            float edge = highwayWidth * .5f;
            bool split = _right;
            // A pedal can occupy every lane of a narrow kit. Still subtract it from
            // both color halves when there is no lane available for a visible gap.
            if (split && !hasFlamGap)
                gapLeft = gapRight = 0f;
            _leftBeam ??= new Beam(_leftOrSingle, _whiteTop);
            // A half-round tip has a radius of half the beam's front-to-back depth.
            float cap = !split ? FiestaKickMesh.CORNER : hasFlamGap ? _leftBeam.HalfDepth : 0f;
            _leftBeam.Fit(highwaySpace, -edge, split ? gapLeft : edge, FiestaKickMesh.CORNER,
                cap, hasPedal, pedalLeft, pedalRight);
            if (split)
            {
                _rightBeam ??= new Beam(_right, _whiteTop);
                _rightBeam.Fit(highwaySpace, gapRight, edge, cap, FiestaKickMesh.CORNER,
                    hasPedal, pedalLeft, pedalRight);
            }
        }

        private void OnDestroy()
        {
            _leftBeam?.Dispose();
            _rightBeam?.Dispose();
        }

        private sealed class Beam
        {
            private readonly MeshFilter _filter;
            private readonly Mesh _authored;
            private FiestaKickMesh _geometry;
            private Mesh _sliced;
            private Vector4 _lastSpans;
            private Vector3 _lastRadii;

            private readonly bool _whiteTop;

            public Beam(MeshFilter filter, bool whiteTop)
            {
                _filter = filter;
                _whiteTop = whiteTop;
                _authored = filter.sharedMesh;
            }

            public float HalfDepth => _authored.bounds.extents.z;

            public void Restore() => _filter.sharedMesh = _authored;

            public void Fit(Transform highwaySpace, float left, float right, float leftRadius,
                float rightRadius, bool hasPedal, float pedalLeft, float pedalRight)
            {
                var matrix = _filter.transform.worldToLocalMatrix * highwaySpace.localToWorldMatrix;
                float scale = matrix.m00;
                if (Mathf.Abs(scale) < .00001f) return;
                float Local(float x) => matrix.m03 + scale * x;
                float min = Local(left), max = Local(right);
                float cutStart = Local(pedalLeft), cutEnd = Local(pedalRight);
                if (scale < 0f)
                {
                    (min, max) = (max, min);
                    (cutStart, cutEnd) = (cutEnd, cutStart);
                    (leftRadius, rightRadius) = (rightRadius, leftRadius);
                }
                scale = Mathf.Abs(scale);
                leftRadius *= scale;
                rightRadius *= scale;
                bool cut = hasPedal && cutEnd > min && cutStart < max;
                cutStart = cut ? Mathf.Clamp(cutStart, min, max) : max;
                cutEnd = cut ? Mathf.Clamp(cutEnd, min, max) : max;
                var spans = new Vector4(min, max, cutStart, cutEnd);
                var radii = new Vector3(leftRadius, rightRadius, scale);
                var bounds = _authored.bounds;
                if (!cut && Mathf.Abs(bounds.min.x - min) < .00001f && Mathf.Abs(bounds.max.x - max) < .00001f &&
                    Mathf.Abs(leftRadius - FiestaKickMesh.CORNER) < .00001f &&
                    Mathf.Abs(rightRadius - FiestaKickMesh.CORNER) < .00001f)
                {
                    Restore();
                    return;
                }
                if (_sliced == null || spans != _lastSpans || radii != _lastRadii)
                {
                    _geometry ??= new FiestaKickMesh();
                    _geometry.Clear();
                    bool ghost = _authored.subMeshCount == 2;
                    bool accent = _authored.subMeshCount == 3;
                    _geometry.AddBeam(min, cutStart, bounds.size.z, bounds.size.y, ghost, accent,
                        leftRadius, cut ? 0f : rightRadius, scale, min, max - min, _whiteTop);
                    if (cut)
                        _geometry.AddBeam(cutEnd, max, bounds.size.z, bounds.size.y, ghost, accent,
                            0f, rightRadius, scale, min, max - min, _whiteTop);
                    _sliced ??= new Mesh { name = _authored.name + " sections", hideFlags = HideFlags.DontSave };
                    _geometry.Write(_sliced, ghost, accent);
                    _lastSpans = spans;
                    _lastRadii = radii;
                }
                _filter.sharedMesh = _sliced;
            }

            public void Dispose()
            {
                if (_sliced == null) return;
                if (Application.isPlaying) Object.Destroy(_sliced);
                else Object.DestroyImmediate(_sliced);
            }
        }
    }
}
