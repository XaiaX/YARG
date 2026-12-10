// pattern: Imperative Shell
using System;
using YARG.Core.Diagnostics;
using System.Collections.Generic;
using UnityEngine;

namespace YARG.Gameplay.Visuals
{
    public sealed class ModularPedalVisual : MonoBehaviour
    {
        public const float CURVE_SEGMENT_WIDTH = .07f;

        [SerializeField] private MeshFilter[] _sections;
        [SerializeField] private float _sectionWidth = 0.4f;
        [SerializeField] private Transform _leftEnd;
        [SerializeField] private Transform _rightEnd;
        [SerializeField] private MeshFilter _foot;
        [SerializeField, Tooltip("Authored continuous feet, from one section to the widest supported span.")]
        private Mesh[] _feetBySpan;

        private Mesh[] _sources;
        private Vector3 _leftEndRest;
        private Vector3 _rightEndRest;
        private Vector3 _footRestScale;
        private readonly Dictionary<int, Mesh[]> _meshes = new();

        public void Configure(int count)
        {
            if (count < 1) throw new ArgumentOutOfRangeException(nameof(count));
            if (_sections == null || _sections.Length == 0 || _sectionWidth <= 0f)
                throw new InvalidOperationException("Pedal sections require meshes and a positive width.");
            if (_sources == null)
            {
                if (_leftEnd != null) _leftEndRest = _leftEnd.localPosition;
                if (_rightEnd != null) _rightEndRest = _rightEnd.localPosition;
                if (_foot != null)
                {
                    if (_feetBySpan == null || _feetBySpan.Length == 0 || Array.Exists(_feetBySpan, mesh => mesh == null))
                        throw new InvalidOperationException("The pedal foot requires a mesh for each authored span.");
                    _footRestScale = _foot.transform.localScale;
                }
                _sources = new Mesh[_sections.Length];
                for (int i = 0; i < _sections.Length; i++)
                {
                    var source = _sections[i].sharedMesh;
                    if (source == null || source.subMeshCount != 1)
                        throw new InvalidOperationException("Each pedal section must have one material submesh.");
                    _sources[i] = source;
                }
            }
            if (!_meshes.TryGetValue(count, out var meshes))
            {
                using var timing = TargetedPerformance.MeasureWithContext(TargetedOperation.PedalMeshBuild, count);
                meshes = new Mesh[_sources.Length];
                for (int part = 0; part < _sources.Length; part++)
                {
                    var instances = new CombineInstance[count];
                    for (int lane = 0; lane < count; lane++)
                        instances[lane] = new CombineInstance
                        {
                            mesh = _sources[part],
                            transform = Matrix4x4.Translate(new Vector3(
                                (lane - (count - 1) / 2f) * _sectionWidth, 0, 0))
                        };
                    var mesh = new Mesh { name = $"{_sources[part].name} ({count} lanes)",
                        hideFlags = HideFlags.DontSave,
                        indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                    mesh.CombineMeshes(instances, true, true);
                    meshes[part] = mesh;
                }
                _meshes.Add(count, meshes);
            }
            for (int i = 0; i < _sections.Length; i++) _sections[i].sharedMesh = meshes[i];
            if (_foot != null)
            {
                // Elite clips the pedal to at most three lanes. A wider caller can use the widest
                // authored shape scaled to fit, while the regular beam still repeats at section width.
                int authoredSpan = Math.Min(count, _feetBySpan.Length);
                var scale = _footRestScale;
                scale.x *= count / (float) authoredSpan;
                _foot.sharedMesh = _feetBySpan[authoredSpan - 1];
                _foot.transform.localScale = scale;
            }
            float endOffset = (count - 1) * _sectionWidth * 0.5f;
            if (_leftEnd != null) _leftEnd.localPosition = _leftEndRest + Vector3.left * endOffset;
            if (_rightEnd != null) _rightEnd.localPosition = _rightEndRest + Vector3.right * endOffset;
        }

        private Mesh _flameSheet;
        private MaterialPropertyBlock _flameProperties;
        private MeshRenderer _beamRenderer;
        private static readonly int SplashHeight = Shader.PropertyToID("_YargSplashHeight");

        public void ConfigureSplashFlame(bool enabled)
        {
            if (!enabled && _flameSheet == null) return;
            var beam = _sections[0];
            if (_beamRenderer == null) _beamRenderer = beam.GetComponent<MeshRenderer>();
            _flameProperties ??= new MaterialPropertyBlock();
            _beamRenderer.GetPropertyBlock(_flameProperties);
            var bounds = beam.sharedMesh.bounds;
            float height = bounds.size.y * 1.45f;
            _flameProperties.SetVector(SplashHeight, enabled ? new Vector4(bounds.min.y, 1f / height, 0, 0) : Vector4.zero);
            if (enabled) _flameProperties.SetTexture("_YargSplashFlow", _beamRenderer.sharedMaterial.GetTexture("_NoiseTexture"));
            _beamRenderer.SetPropertyBlock(_flameProperties);
            if (!enabled) return;
            if (_flameSheet == null || !Mathf.Approximately(_flameSheet.bounds.size.x, bounds.size.x))
            {
                _flameSheet ??= new Mesh { name = "Splash flame", hideFlags = HideFlags.DontSave };
                float low = bounds.min.y, high = low + height, z = bounds.center.z;
                int segments = Mathf.Max(1, Mathf.CeilToInt(bounds.size.x / CURVE_SEGMENT_WIDTH));
                var vertices = new Vector3[2 * (segments + 1)];
                var uv = new Vector2[vertices.Length];
                var colors = new Color[vertices.Length];
                var triangles = new int[6 * segments];
                for (int i = 0; i <= segments; i++)
                {
                    int bottom = 2 * i, top = bottom + 1;
                    float u = (float)i / segments;
                    float x = Mathf.Lerp(bounds.min.x, bounds.max.x, u);
                    vertices[bottom] = new Vector3(x, low, z);
                    vertices[top] = new Vector3(x, high, z - height * .35f);
                    uv[bottom] = new Vector2(u, 0f);
                    uv[top] = new Vector2(u, 1f);
                    colors[bottom] = colors[top] = Color.white;
                    if (i == segments) break;
                    int offset = i * 6;
                    triangles[offset] = bottom;
                    triangles[offset + 1] = bottom + 2;
                    triangles[offset + 2] = top;
                    triangles[offset + 3] = bottom + 2;
                    triangles[offset + 4] = top + 2;
                    triangles[offset + 5] = top;
                }
                _flameSheet.Clear();
                _flameSheet.vertices = vertices;
                _flameSheet.uv = uv;
                _flameSheet.colors = colors;
                _flameSheet.triangles = triangles;
                _flameSheet.RecalculateNormals();
                _flameSheet.RecalculateTangents();
                _flameSheet.RecalculateBounds();
            }
            beam.sharedMesh = _flameSheet;
        }

        private void OnDestroy()
        {
            if (_flameSheet != null)
            {
                if (Application.isPlaying) Destroy(_flameSheet);
                else DestroyImmediate(_flameSheet);
            }
            foreach (var meshes in _meshes.Values)
            foreach (var mesh in meshes)
            {
                if (Application.isPlaying) Destroy(mesh);
                else DestroyImmediate(mesh);
            }
        }
    }
}
