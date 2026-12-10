// pattern: Imperative Shell
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using YARG.Gameplay.Player;
using YARG.Settings;

namespace YARG.Gameplay.Visuals
{
    /// <summary>Scrolls the charted strips with the notes and anchors the flame sprites at the beaters.</summary>
    internal sealed class EliteDoubleKickWarningVisual : MonoBehaviour
    {
        // From the strike line to the bottom of the combo meter at the default gameplay angle.
        internal const float FIRE_STRIP_RUNOUT = .55f;
        private static readonly int _timeId = Shader.PropertyToID("_SongSeconds");
        private readonly List<Vector3> _vertices = new(16);
        private readonly List<Vector4> _uv = new(16);
        private readonly List<Vector4> _sparkData = new(16);
        private readonly List<int> _triangles = new(24);
        private TrackPlayer _player;
        private MaterialPropertyBlock _properties;
        private MeshRenderer _renderer;
        private Mesh _mesh;
        private readonly Renderer[] _beaters = new Renderer[2];

        private void Awake()
        {
            _player = GetComponentInParent<TrackPlayer>();
            if (_player != null)
            {
                foreach (var fret in _player.GetComponentsInChildren<KickFret>())
                {
                    var surface = fret.ThemeBind?.BeaterSurface;
                    if (surface != null)
                        _beaters[transform.InverseTransformPoint(surface.bounds.center).x < 0f ? 0 : 1] = surface;
                }
            }
            _properties = new MaterialPropertyBlock();
            _mesh = new Mesh { name = "Elite double kick warning", indexFormat = IndexFormat.UInt32 };
            _mesh.MarkDynamic();
            gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = gameObject.AddComponent<MeshRenderer>();
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.sharedMaterial = Resources.Load<Material>("EliteDoubleKickWarning");
            _renderer.enabled = false;
        }

        internal void Show(double now, float speed, float farZ, List<(double Start, double End)> windows,
            bool rails, bool fireStrip, List<double> markers, bool staggerSparks, bool flames, float kickPulse)
        {
            _vertices.Clear();
            _uv.Clear();
            _sparkData.Clear();
            _triangles.Clear();
            const float strike = TrackPlayer.STRIKE_LINE_POS;
            float edge = (_player != null ? _player.HighwayWidth : TrackPlayer.TRACK_WIDTH) * .5f;
            if (rails || fireStrip)
            {
                foreach (var (start, end) in windows)
                {
                    float front = (float) ((start - now) * speed);
                    float chartEnd = (float) ((end - now) * speed);
                    float back = Mathf.Min(chartEnd, farZ - strike);
                    float visibleFront = Mathf.Max(front, 0);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var inner = new Vector3(side * (edge - .015f), .065f, strike + visibleFront);
                        var outer = new Vector3(side * (edge + .023f), .065f, strike + visibleFront);
                        var span = Vector3.forward * (back - visibleFront);
                        if (fireStrip)
                        {
                            var beater = _beaters[side < 0 ? 0 : 1];
                            float beaterReach = .14f;
                            if (beater != null && beater.gameObject.activeInHierarchy)
                            {
                                var bounds = beater.localBounds;
                                var m = transform.worldToLocalMatrix * beater.localToWorldMatrix;
                                var e = bounds.extents;
                                float extentZ = Mathf.Abs(m.m20) * e.x + Mathf.Abs(m.m21) * e.y + Mathf.Abs(m.m22) * e.z;
                                beaterReach = Mathf.Clamp(strike - m.MultiplyPoint3x4(bounds.center).z + extentZ, .04f, .35f);
                            }
                            float stripFront = Mathf.Max(front, -FIRE_STRIP_RUNOUT);
                            if (back <= stripFront) continue;
                            inner.z = strike + stripFront;
                            span.z = back - stripFront;
                            inner.x = side * (edge + .006f);
                            outer = inner + new Vector3(side * .16f, .16f, 0f);
                            // Anchor texture distance to chart time even as a window is clipped at the strike line.
                            const float tileLength = .68f;
                            float near = (float)((now * speed / tileLength) % 2d);
                            AddQuad(inner, outer, inner + span, outer + span, DoubleKickWarningStyle.EmberTrailsAndFlames,
                                stripFront / (farZ - strike), back / (farZ - strike), near + stripFront / tileLength,
                                near + back / tileLength, new Vector4(strike - FIRE_STRIP_RUNOUT,
                                    1f / (FIRE_STRIP_RUNOUT - beaterReach), strike + front, strike + chartEnd));
                        }
                        else AddQuad(inner, outer, inner + span, outer + span, DoubleKickWarningStyle.EdgeRails,
                            visibleFront / (farZ - strike), back / (farZ - strike), 0, 0);
                    }
                }
            }

            foreach (double time in markers)
            {
                if (time < now) continue;
                float distance = (float) ((time - now) * speed);
                float fadePosition = distance / (farZ - strike);
                const float height = .295f;
                const float halfWidth = .106f;
                var spark = new Vector2(staggerSparks ? SparkPhaseOffset(time) : 0f, 1f);
                for (int side = -1; side <= 1; side += 2)
                {
                    var center = new Vector3(side * (edge + .042f), .065f, strike + distance);
                    // The card spans the camera's horizontal axis at every distance.
                    // Lean its tip slightly up-highway to expose the face from above.
                    var half = Vector3.right * halfWidth;
                    var rise = new Vector3(side * height * .10f, height, height * .30f);
                    AddQuad(center - half, center - half + rise, center + half, center + half + rise,
                        DoubleKickWarningStyle.EmberTrails, fadePosition, fadePosition,
                        side < 0 ? 1 : 0, side < 0 ? 0 : 1, spark);
                }
            }

            if (flames)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    var center = new Vector3(side * (edge + .026f), .06f, strike);
                    float halfWidth = .13f;
                    var beater = _beaters[side < 0 ? 0 : 1];
                    if (beater != null && beater.gameObject.activeInHierarchy)
                    {
                        var bounds = beater.localBounds;
                        var toTrack = transform.worldToLocalMatrix * beater.localToWorldMatrix;
                        center = toTrack.MultiplyPoint3x4(bounds.center);
                        center.y += .35f * Mathf.Abs(toTrack.MultiplyVector(Vector3.up * bounds.size.y).y);
                        halfWidth = Mathf.Max(.12f, Mathf.Abs(toTrack.MultiplyVector(Vector3.right * bounds.size.x).x));
                    }
                    var half = Vector3.right * (halfWidth * (1f + .4f * kickPulse));
                    var rise = new Vector3(0, .40f, .075f) * (1f + .70f * kickPulse);
                    AddQuad(center - half, center + half, center - half + rise, center + half + rise,
                        DoubleKickWarningStyle.BeaterFlames, 0, 1, 0, 0);
                }
            }

            _mesh.Clear();
            _mesh.SetVertices(_vertices);
            _mesh.SetUVs(0, _uv);
            _mesh.SetUVs(1, _sparkData);
            _mesh.SetTriangles(_triangles, 0);
            // Ten minutes contains whole cycles of both spark layers and the beater flames.
            _properties.SetFloat(_timeId, (float) (now % 600d));
            _renderer.SetPropertyBlock(_properties);
            _renderer.enabled = _vertices.Count > 0;
        }

        // Hash the chart time so seeking reproduces a marker's phase and adjacent
        // subdivisions do not advance in a sequence along the rail.
        private static float SparkPhaseOffset(double chartTime)
        {
            ulong bits = unchecked((ulong) BitConverter.DoubleToInt64Bits(chartTime));
            uint hash = (uint) (bits >> 32) ^ (uint) bits;
            hash = unchecked((hash ^ (hash >> 16)) * 0x85ebca6bu);
            hash = unchecked((hash ^ (hash >> 13)) * 0xc2b2ae35u);
            hash ^= hash >> 16;
            return (hash >> 8) * (1f / 16777216f);
        }

        private void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, DoubleKickWarningStyle style,
            float nearV, float farV, float nearU, float farU, Vector4 spark = default)
        {
            int i = _vertices.Count;
            _vertices.Add(a);
            _vertices.Add(b);
            _vertices.Add(c);
            _vertices.Add(d);
            _uv.Add(new Vector4(0, nearV, (float) style, nearU));
            _uv.Add(new Vector4(1, nearV, (float) style, nearU));
            _uv.Add(new Vector4(0, farV, (float) style, farU));
            _uv.Add(new Vector4(1, farV, (float) style, farU));
            for (int vertex = 0; vertex < 4; vertex++) _sparkData.Add(spark);
            _triangles.Add(i);
            _triangles.Add(i + 2);
            _triangles.Add(i + 1);
            _triangles.Add(i + 1);
            _triangles.Add(i + 2);
            _triangles.Add(i + 3);
        }

        internal void Hide() => _renderer.enabled = false;

        private void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
        }
    }
}
