// pattern: Imperative Shell
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RendererUtils;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.UI;
using YARG.Core.Logging;
using YARG.Gameplay.Player;
using YARG.Helpers.Authoring;
using YARG.Helpers.UI;
using YARG.Settings;

namespace YARG.Gameplay.Visuals
{
    [ExecuteInEditMode]
    [RequireComponent(typeof(Camera))]
    public class HighwayCameraRendering : MonoBehaviour
    {
        public const int MAX_MATRICES = 32;

        //For multiple lanes, cap the lane width to a percentage of the screen width, 1.0f = 100% of screen width
        private const float MAX_LANE_SCREEN_WIDTH_PERCENT = 0.45f;

        //For multiple lanes, cap the lane height to a percentage of the screen height, 1.0f = 100% of screen height
        private const float MAX_LANE_SCREEN_HEIGHT_PERCENT = 0.55f;

        //In single player, allow more height
        private const float MAX_LANE_HEIGHT_SP = 0.72f;

        //This controls padding between lanes for multiple lanes by shrinking each lane from its full width
        //1.0f = no padding (full width), 0.9f means 90% of full width
        private const float MULTI_LANE_SCALE_FACTOR = 0.90f;

        [SerializeField]
        private RawImage _highwaysOutput;

        private readonly List<Camera> _cameras = new();
        private readonly List<Vector3> _highwayPositions = new();
        private readonly List<float> _raisedRotations = new();

        private Camera _renderCamera;
        private GameManager _gameManager;

        public RenderTexture HighwaysOutputTexture { get; private set; }
        public event Action<RenderTexture> OnHighwaysTextureCreated;
        private RenderTexture              _highwaysAlphaTexture;
        private RTHandle                   _highwaysAlphaTextureHandle;
        private ScriptableRenderPass       _fadeCalcPass;
        private bool                       _allowTextureRecreation = true;
        private bool                       _needsInitialization    = true;
        private RenderTexture              _previewRenderTarget;
        private RenderTexture              _previewAntialiasingTexture;
        private bool                       _needsCameraReset;
        private float                      _horizontalOffsetPx;
        private float                      _scaleMultiplier = 1f;
        private VocalTrack _vocalTrack;

        private readonly float[] _curveFactors = new float[MAX_MATRICES];
        private readonly float[] _highwayWidths = new float[MAX_MATRICES];
        private static readonly int HighwayWidthsId = Shader.PropertyToID("_YargHighwayWidths");
        private readonly float[] _highwayOrigins = new float[MAX_MATRICES];
        private readonly float[] _zeroFadePositions = new float[MAX_MATRICES];
        private readonly float[] _fadeSize = new float[MAX_MATRICES];
        private readonly float[] _fadeParams = new float[MAX_MATRICES * 2];
        private readonly Matrix4x4[] _camViewMatrices = new Matrix4x4[MAX_MATRICES];
        private readonly Matrix4x4[] _camInvViewMatrices = new Matrix4x4[MAX_MATRICES];
        private readonly Matrix4x4[] _camProjMatrices = new Matrix4x4[MAX_MATRICES];
        private readonly float[] _laneScales = new float[MAX_MATRICES];

        public static readonly int YargHighwaysNumberID = Shader.PropertyToID("_YargHighwaysN");
        public static readonly int YargHighwayCamViewMatricesID = Shader.PropertyToID("_YargCamViewMatrices");
        public static readonly int YargHighwayCamInvViewMatricesID = Shader.PropertyToID("_YargCamInvViewMatrices");
        public static readonly int YargHighwayCamProjMatricesID = Shader.PropertyToID("_YargCamProjMatrices");
        public static readonly int YargCurveFactorsID = Shader.PropertyToID("_YargCurveFactors");
        public static readonly int YargHighwayOriginsID = Shader.PropertyToID("_YargHighwayOrigins");
        public static readonly int YargFadeParamsID = Shader.PropertyToID("_YargFadeParams");
        public static readonly int YargHighwaysAlphaTextureID = Shader.PropertyToID("_YargHighwaysAlphaMask");

        private void OnEnable()
        {
            _gameManager = FindAnyObjectByType<GameManager>();
            _renderCamera = GetComponent<Camera>();
            _fadeCalcPass ??= new FadePass(this);
            _horizontalOffsetPx = 0f;
            _scaleMultiplier = 1f;

            RefreshAntialiasing();
            Shader.SetGlobalInteger(YargHighwaysNumberID, 0);
            RenderPipelineManager.beginCameraRendering += OnPreCameraRender;
            RenderPipelineManager.endCameraRendering += OnEndCameraRender;
        }

        /// <summary>
        /// Uses a caller-owned render target for this renderer. The target is borrowed:
        /// this component neither releases nor destroys it.
        /// </summary>
        public void SetPreviewRenderTarget(RenderTexture renderTarget)
        {
            if (_previewRenderTarget == renderTarget)
            {
                return;
            }

            _previewRenderTarget = renderTarget;
            if (_renderCamera == null)
            {
                _renderCamera = GetComponent<Camera>();
            }

            if (isActiveAndEnabled)
            {
                RecreateHighwayOutputTexture();
            }
            else
            {
                ReleaseHighwayOutputTexture();
                ReleasePreviewAntialiasingTexture();
                _renderCamera.targetTexture = renderTarget;
            }
            _needsCameraReset = true;
        }

        private int RenderWidth => _previewRenderTarget != null ? _previewRenderTarget.width : Screen.width;
        private int RenderHeight => _previewRenderTarget != null ? _previewRenderTarget.height : Screen.height;
        private float RenderAspect => (float)RenderWidth / Mathf.Max(RenderHeight, 1);

        private void ResetCameras()
        {
            if (_cameras.Count == 0)
            {
                return;
            }

            RecalculateScaleFactors();
            UpdateCameraProjectionMatrices();
            RecalculateCameraBounds();
        }

        private void ReleaseHighwayOutputTexture()
        {
            if (HighwaysOutputTexture == null)
            {
                return;
            }

            if (_renderCamera != null && _renderCamera.targetTexture == HighwaysOutputTexture)
            {
                _renderCamera.targetTexture = null;
            }
            HighwaysOutputTexture.Release();
            HighwaysOutputTexture.DiscardContents();
            if (Application.isPlaying) Destroy(HighwaysOutputTexture);
            else DestroyImmediate(HighwaysOutputTexture);
            HighwaysOutputTexture = null;
        }

        private void ReleasePreviewAntialiasingTexture()
        {
            if (_previewAntialiasingTexture == null)
            {
                return;
            }
            if (_renderCamera != null && _renderCamera.targetTexture == _previewAntialiasingTexture)
            {
                _renderCamera.targetTexture = null;
            }
            _previewAntialiasingTexture.Release();
            if (Application.isPlaying) Destroy(_previewAntialiasingTexture);
            else DestroyImmediate(_previewAntialiasingTexture);
            _previewAntialiasingTexture = null;
        }

        public void RefreshAntialiasing()
        {
            _renderCamera ??= GetComponent<Camera>();
            GraphicsManager.ApplyCameraAntialiasing(_renderCamera, false);
            var current = _renderCamera.targetTexture;
            if (current != null && _highwaysAlphaTexture != null)
            {
                var desired = GraphicsManager.ConfigureAntialiasingDescriptor(current.descriptor,
                    GraphicsManager.GetEffectiveAntialiasing(false));
                if (current.antiAliasing == desired.msaaSamples &&
                    current.width == RenderWidth && current.height == RenderHeight)
                {
                    return;
                }
            }
            RecreateHighwayOutputTexture();
        }

        private void RecreateHighwayOutputTexture()
        {
            ReleaseHighwayOutputTexture();
            ReleasePreviewAntialiasingTexture();
            var method = GraphicsManager.GetEffectiveAntialiasing(false);
            if (_previewRenderTarget != null)
            {
                var previewDescriptor = GraphicsManager.ConfigureAntialiasingDescriptor(
                    _previewRenderTarget.descriptor, method);
                if (previewDescriptor.msaaSamples != _previewRenderTarget.antiAliasing)
                {
                    // The caller owns this target. Resolve through a private target instead
                    // of releasing it or changing its sample count behind the caller's back.
                    _previewAntialiasingTexture = new RenderTexture(previewDescriptor)
                    {
                        name = "Highway preview antialiasing"
                    };
                    _previewAntialiasingTexture.Create();
                }
                _renderCamera.targetTexture = _previewAntialiasingTexture != null
                    ? _previewAntialiasingTexture : _previewRenderTarget;
                ResetHighwayAlphaTexture();
                return;
            }

            var descriptor = new RenderTextureDescriptor(RenderWidth, RenderHeight, RenderTextureFormat.DefaultHDR, 32, 0);
            descriptor = GraphicsManager.ConfigureAntialiasingDescriptor(descriptor, method);
            HighwaysOutputTexture = new RenderTexture(descriptor);
            if (_highwaysOutput != null)
            {
                _highwaysOutput.texture = HighwaysOutputTexture;
            }

            if (_renderCamera != null)
            {
                _renderCamera.targetTexture = HighwaysOutputTexture;
            }
            ResetHighwayAlphaTexture();
            OnHighwaysTextureCreated?.Invoke(HighwaysOutputTexture);
        }

        internal Vector2 CurvedWorldToViewport(Vector3 world, int index)
        {
            // Match the cylindrical vertex transform in highways.hlsl before projecting a pointer target.
            float curve = _curveFactors[index];
            if (curve != 0f)
            {
                float radius = (Mathf.Sign(curve) * 15f - curve * (13f / 3f)) * _highwayWidths[index] * .5f;
                float angle = (world.x - _highwayOrigins[index]) / radius;
                float height = radius + world.y - 100f;
                world.x = _highwayOrigins[index] + Mathf.Sin(angle) * height;
                world.y = 100f - radius + Mathf.Cos(angle) * height;
            }
            var uv = WorldToViewport(world, index);
            // The render-target GPU projection can invert Y; RawImage uses Unity texture UVs.
            if (_camProjMatrices[index].m11 < 0f) uv.y = 1f - uv.y;
            return uv;
        }

        public Vector2 WorldToViewport(Vector3 positionWs, int index)
        {
            Vector4 clipSpacePos = (_camProjMatrices[index] * _camViewMatrices[index]) * new Vector4(positionWs.x, positionWs.y, positionWs.z, 1.0f);
            // Perspective divide to get NDC
            float ndcX = clipSpacePos.x / clipSpacePos.w;
            float ndcY = clipSpacePos.y / clipSpacePos.w;

            // NDC [-1, 1] → Viewport [0, 1]
            float viewportX = (ndcX + 1.0f) * 0.5f;
            float viewportY = (ndcY + 1.0f) * 0.5f;

            Vector2 viewportPos = new Vector2(viewportX, viewportY);
            return viewportPos;
        }

        private Vector2 CalculateFadeParams(int index, Vector3 trackPosition, float zeroFadePosition, float fadeSize)
        {
            var worldZeroFadePosition = new Vector3(trackPosition.x, trackPosition.y, zeroFadePosition - fadeSize);
            var worldFullFadePosition = new Vector3(trackPosition.x, trackPosition.y, zeroFadePosition);

            // Use the individual highway camera instead of the main render camera
            var highwayCamera = _cameras[index];
            Plane farPlane = new Plane();

            farPlane.SetNormalAndPosition(highwayCamera.transform.forward, worldZeroFadePosition);
            var fadeEnd = Mathf.Abs(farPlane.GetDistanceToPoint(highwayCamera.transform.position));

            farPlane.SetNormalAndPosition(highwayCamera.transform.forward, worldFullFadePosition);
            var fadeStart = Mathf.Abs(farPlane.GetDistanceToPoint(highwayCamera.transform.position));

            // Fix: fadeStart should be the smaller distance (closer to camera), fadeEnd should be larger
            // Swap them if they're backwards
            if (fadeStart > fadeEnd)
            {
                (fadeStart, fadeEnd) = (fadeEnd, fadeStart);
            }

            return new Vector2(fadeStart, fadeEnd);
        }

        private void RecalculateCameraBounds()
        {
            float maxWorld = float.NaN;
            float minWorld = float.NaN;
            foreach (var position in _highwayPositions)
            {
                // This doesn't matter too much as long
                // as everything fits. This is just for frustrum culling.
                var x = position.x;
                if (float.IsNaN(maxWorld) || maxWorld < x + 1)
                {
                    maxWorld = x + 5;
                }
                if (float.IsNaN(minWorld) || minWorld > x - 1)
                {
                    minWorld = x - 5;
                }
            }

            _renderCamera.transform.position = _renderCamera.transform.position.WithX((minWorld + maxWorld) / 2);
            float safeAspect = Mathf.Max(_renderCamera.aspect, 0.001f);
            float requiredHalfWidth = Math.Max(25, (maxWorld - minWorld) / safeAspect / 2f);
            _renderCamera.orthographicSize = requiredHalfWidth;
        }

        public int HighwayCount()
        {
            return _cameras.Count - (_vocalTrack != null ? 1 : 0);
        }

        public void RecalculateScaleFactors()
        {
            if (_cameras.Count == 0)
            {
                return;
            }

            foreach (var camera in _cameras)
            {
                camera.aspect = RenderAspect;
            }

            //First pass, just scale according to aspect ratio, then recalculate matrices
            for (int i = 0; i < _cameras.Count; i++)
            {
                //This works best for fake track player, but doesn't matter too much otherwise
                var aspectScaleWidth = RenderAspect / (16f / 9f);
                _laneScales[i] = _allowTextureRecreation ? aspectScaleWidth : Math.Min(aspectScaleWidth, 1.0f);
            }
            UpdateCameraProjectionMatrices();

            // Second pass, use screen width and height of the lane to adjust scale again
            for (int i = 0; i < _cameras.Count; i++)
            {
                var trackBounds = GetTrackBoundsScreenSpaceRaised(i);
                float trackWidth = trackBounds.width;
                float trackHeight = trackBounds.height;

                float targetScreenWidth = HighwayCount() == 1
                    // Special case for single non-vocals highway
                    ? Math.Min(RenderWidth, trackWidth)
                    // For multiple lanes, cap to a percentage of screen width and the scale factor to ensure padding
                    : Math.Min(RenderWidth * MAX_LANE_SCREEN_WIDTH_PERCENT, (float)RenderWidth / HighwayCount() * MULTI_LANE_SCALE_FACTOR);

                //Factor in scale multiplier (from hud scaling)
                targetScreenWidth = Math.Min(RenderWidth, targetScreenWidth * _scaleMultiplier);

                float scaleFactorWidth = targetScreenWidth / trackWidth;

                // Also calculate scale factor needed to fit within 50% of screen height
                // This single player special case is different because here we care if vocals are present
                float targetScreenHeight = _gameManager?.TotalPlayers < 2
                    ? RenderHeight * MAX_LANE_HEIGHT_SP
                    // Track height can be taller if there is only one player
                    : RenderHeight * MAX_LANE_SCREEN_HEIGHT_PERCENT;

                //Factor in scale multiplier (from hud scaling)
                targetScreenHeight = Math.Min(RenderHeight, targetScreenHeight * _scaleMultiplier);

                float scaleFactorHeight = targetScreenHeight / trackHeight;

                // Use the more restrictive scale factor
                float scaleFactor = Math.Min(scaleFactorWidth, scaleFactorHeight);
                _laneScales[i] *= scaleFactor;
            }
        }

        public void SetScaleMultiplier(float scaleMultiplier)
        {
            if (Mathf.Approximately(_scaleMultiplier, scaleMultiplier))
            {
                return;
            }
            _scaleMultiplier = scaleMultiplier;
            ResetCameras();
        }

        // This is only directly used for fake track player really
        // Rest should go through AddPlayer
        public void AddPlayerParams(Vector3 position, Camera trackCamera, float curveFactor, float zeroFadePosition, float fadeSize, float raisedRotation, bool allowTextureRecreation = true)
        {
            _allowTextureRecreation = allowTextureRecreation;
            var index = _cameras.Count;
            _cameras.Add(trackCamera);
            _raisedRotations.Add(raisedRotation);
            _highwayPositions.Add(position);
            _highwayWidths[index] = TrackPlayer.TRACK_WIDTH;
            _highwayOrigins[index] = position.x;
            UpdateCurveFactor(curveFactor, index);
            UpdateFadeParams(index, zeroFadePosition, fadeSize);
            _needsCameraReset = true;
        }

        public void SetHighwayWidth(int index, float width)
        {
            if (Mathf.Approximately(_highwayWidths[index], width)) return;
            _highwayWidths[index] = width;
            _needsCameraReset = true;
        }

        public void UpdateCurveFactor(float curveFactor, int index)
        {
            _curveFactors[index] = curveFactor;
            Shader.SetGlobalFloatArray(YargCurveFactorsID, _curveFactors);
        }

        private void RecalculateFadeParams()
        {
            for (int index = 0; index < _cameras.Count; ++index)
            {
                var fadeParams = CalculateFadeParams(index, _highwayPositions[index], _zeroFadePositions[index], _fadeSize[index]);
                _fadeParams[index * 2] = fadeParams.x;
                _fadeParams[index * 2 + 1] = fadeParams.y;
            }
            Shader.SetGlobalFloatArray(YargFadeParamsID, _fadeParams);
        }

        public void UpdateFadeParams(int index, float zeroFadePosition, float fadeSize)
        {
            _fadeSize[index] = fadeSize > 0.0 ? fadeSize : 0.0001f;
            _zeroFadePositions[index] = zeroFadePosition;
            RecalculateFadeParams();
        }

        public void AddTrackPlayer(TrackPlayer trackPlayer)
        {
            // This effectively disables rendering it but keeps components active
            var cameraData = trackPlayer.TrackCamera.GetUniversalAdditionalCameraData();
            cameraData.renderType = CameraRenderType.Overlay;
            AddPlayerParams(trackPlayer.transform.position, trackPlayer.TrackCamera, trackPlayer.Player.CameraPreset.CurveFactor, trackPlayer.ZeroFadePosition, trackPlayer.FadeSize, trackPlayer.Player.CameraPreset.Rotation);
            SetHighwayWidth(_cameras.Count - 1, trackPlayer.HighwayWidth);
        }

        internal bool WarmHitLighting(IEnumerable<EffectLight> effects)
        {
            if (!isActiveAndEnabled || HighwaysOutputTexture == null ||
                GraphicsSettings.currentRenderPipeline is not UniversalRenderPipelineAsset pipeline ||
                pipeline.additionalLightsRenderingMode == LightRenderingMode.Disabled)
                return false;

            var request = new UniversalRenderPipeline.SingleCameraRequest();
            if (!RenderPipeline.SupportsRenderRequest(_renderCamera, request)) return false;

            var originalTarget = _renderCamera.targetTexture;
            var originalActive = RenderTexture.active;
            var intensities = new Dictionary<Light, float>();
            try
            {
                foreach (var effect in effects)
                {
                    var light = effect.RuntimeLight;
                    if (light == null || !light.isActiveAndEnabled || effect.AuthoredIntensity <= 0 ||
                        !intensities.TryAdd(light, light.intensity)) continue;
                    light.intensity = effect.AuthoredIntensity;
                }

                if (intensities.Count == 0) return false;

                // Match the real highway target's render setup without publishing a lit frame.
                request.destination = RenderTexture.GetTemporary(HighwaysOutputTexture.descriptor);
                RenderPipeline.SubmitRenderRequest(_renderCamera, request);
                return true;
            }
            finally
            {
                foreach (var (light, intensity) in intensities)
                    light.intensity = intensity;
                _renderCamera.targetTexture = originalTarget;
                RenderTexture.active = originalActive;
                if (request.destination != null) RenderTexture.ReleaseTemporary(request.destination);
            }
        }

        public void AddVocalTrack(VocalTrack vocalTrack, int highwayIndex)
        {
            var camera = vocalTrack.GetTrackCamera();
            var cameraData = camera.GetUniversalAdditionalCameraData();
            cameraData.renderType = CameraRenderType.Overlay;
            _vocalTrack = vocalTrack;
            // Vocals have no curve or tilt — use 0 for curveFactor and raisedRotation.
            AddPlayerParams(vocalTrack.transform.position, camera, 0f, float.MaxValue, 0.0f, 0f);
        }

        public void SetHorizontalOffsetPx(float horizontalOffsetPx)
        {
            if (_cameras.Count != 1)
            {
                return;
            }

            if (Mathf.Approximately(_horizontalOffsetPx, horizontalOffsetPx))
            {
                return;
            }

            _horizontalOffsetPx = horizontalOffsetPx;
            UpdateCameraProjectionMatrices();
        }

        private void ResetHighwayAlphaTexture()
        {
            if (_highwaysAlphaTextureHandle != null)
            {
                _highwaysAlphaTextureHandle.Release();
                _highwaysAlphaTextureHandle = null;
            }

            if (_highwaysAlphaTexture != null)
            {
                _highwaysAlphaTexture.Release();
                if (Application.isPlaying) Destroy(_highwaysAlphaTexture);
                else DestroyImmediate(_highwaysAlphaTexture);
                _highwaysAlphaTexture = null;
            }

            float scaling = 1.0f;
            var descriptor = new RenderTextureDescriptor(
                (int)(RenderWidth * scaling), (int)(RenderHeight * scaling),
                RenderTextureFormat.RFloat)
            {
                mipCount = 0,
            };
            _highwaysAlphaTexture = new RenderTexture(descriptor);
            _highwaysAlphaTextureHandle = RTHandles.Alloc(_highwaysAlphaTexture);
            Shader.SetGlobalTexture(YargHighwaysAlphaTextureID, _highwaysAlphaTexture);
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnPreCameraRender;
            RenderPipelineManager.endCameraRendering -= OnEndCameraRender;

            ReleaseHighwayOutputTexture();
            ReleasePreviewAntialiasingTexture();
            if (_highwaysAlphaTexture != null)
            {
                _highwaysAlphaTextureHandle?.Release();
                _highwaysAlphaTextureHandle = null;
                _highwaysAlphaTexture.Release();
                if (Shader.GetGlobalTexture(YargHighwaysAlphaTextureID) == _highwaysAlphaTexture)
                {
                    Shader.SetGlobalTexture(YargHighwaysAlphaTextureID, null);
                }
                if (Application.isPlaying) Destroy(_highwaysAlphaTexture);
                else DestroyImmediate(_highwaysAlphaTexture);
                _highwaysAlphaTexture = null;
            }
            if (_fadeCalcPass is FadePass fadePass)
            {
                fadePass.Dispose();
                _fadeCalcPass = null;
            }
        }

        private void OnEndCameraRender(ScriptableRenderContext ctx, Camera cam)
        {
            if (cam != _renderCamera)
            {
                return;
            }
            Shader.SetGlobalInteger(YargHighwaysNumberID, 0);
            if (_previewAntialiasingTexture != null && _previewRenderTarget != null)
            {
                var command = CommandBufferPool.Get("Resolve highway preview antialiasing");
                command.Blit(_previewAntialiasingTexture, _previewRenderTarget);
                ctx.ExecuteCommandBuffer(command);
                // URP submits the camera before endCameraRendering. Submit this copy too:
                // a preview may be the last camera, with no later render to flush it.
                ctx.Submit();
                CommandBufferPool.Release(command);
            }
        }

        private void OnPreCameraRender(ScriptableRenderContext ctx, Camera cam)
        {
            if (cam != _renderCamera)
            {
                return;
            }

            if (_cameras.Count == 0)
            {
                return;
            }

            if (ScreenSizeDetector.HasScreenSizeChanged || _needsCameraReset)
            {
                ResetCameras();
                _needsCameraReset = false;
            }

            RecalculateFadeParams();

            int highwayIndex = 0;
            for (int i = 0; i < _cameras.Count; ++i)
            {
                var camera = _cameras[i];

                if (camera.orthographic)
                    continue;

                // Settings may be absent in isolated previews/tests; no tilt multiplier then.
                float tiltMultiplier = SettingsManager.Settings?.HighwayTiltMultiplier.Value ?? 0f;
                float multiplayerXOffset = GetMultiplayerXOffset(highwayIndex, HighwayCount(),
                    -1f * tiltMultiplier);
                OffsetLocalPosition(camera.transform, multiplayerXOffset);

                _camViewMatrices[i] = camera.worldToCameraMatrix;
                _camInvViewMatrices[i] = camera.cameraToWorldMatrix;
                highwayIndex++;
            }

            UpdateCameraProjectionMatrices();
            Shader.SetGlobalMatrixArray(YargHighwayCamViewMatricesID, _camViewMatrices);
            Shader.SetGlobalMatrixArray(YargHighwayCamInvViewMatricesID, _camInvViewMatrices);
            Shader.SetGlobalMatrixArray(YargHighwayCamProjMatricesID, _camProjMatrices);
            Shader.SetGlobalFloatArray(YargCurveFactorsID, _curveFactors);
            Shader.SetGlobalFloatArray(YargHighwayOriginsID, _highwayOrigins);
            Shader.SetGlobalFloatArray(HighwayWidthsId, _highwayWidths);
            Shader.SetGlobalFloatArray(YargFadeParamsID, _fadeParams);
            Shader.SetGlobalTexture(YargHighwaysAlphaTextureID, _highwaysAlphaTexture);
            Shader.SetGlobalInteger(YargHighwaysNumberID, _cameras.Count);
            var renderer = _renderCamera.GetUniversalAdditionalCameraData().scriptableRenderer;
            renderer.EnqueuePass(_fadeCalcPass);
        }
        private void LateUpdate()
        {
            if (_previewRenderTarget != null || !_allowTextureRecreation)
            {
                return;
            }

            if (ScreenSizeDetector.HasScreenSizeChanged || _needsInitialization)
            {
                RecreateHighwayOutputTexture();
                _needsInitialization = false;
            }
        }

        public void UpdateCameraProjectionMatrices()
        {
            int highwayIndex = 0;
            for (int i = 0; i < _cameras.Count; ++i)
            {
                var camera = _cameras[i];
                _camViewMatrices[i] = camera.worldToCameraMatrix;
                _camInvViewMatrices[i] = camera.cameraToWorldMatrix;

                float safeRenderWidth = Mathf.Max(RenderWidth, 0.001f);
                float horizontalOffsetNdc = _horizontalOffsetPx / safeRenderWidth * 2f;
                var projMatrix = camera.projectionMatrix;
                if (_vocalTrack != null && camera == _vocalTrack.GetTrackCamera())
                {
                    projMatrix = GetOrthographicProjectionMatrix(camera, _vocalTrack.GetVocalLayoutRect());
                    camera.projectionMatrix = projMatrix;
                }
                else
                {
                    projMatrix = GetModifiedProjectionMatrix(camera.projectionMatrix,
                        highwayIndex, HighwayCount(), _laneScales[i], horizontalOffsetNdc);
                    highwayIndex++;
                }
                _camProjMatrices[i] = GL.GetGPUProjectionMatrix(projMatrix, _renderCamera.targetTexture != null);
            }
        }

        private Matrix4x4 GetOrthographicProjectionMatrix(Camera camera, Rect layoutRect)
        {
            // Calculate the "Actual" screen aspect ratio
            float screenAspect = (float)RenderWidth / Mathf.Max(RenderHeight, 1);

            // Determine the TOTAL world height needed so that the 'heightNormalized'
            // slice of the screen equals your desired camera framing (orthographicSize * 2).
            float totalWorldHeight = (camera.orthographicSize * 2.0f) / layoutRect.height;

            // Derive the TOTAL world width based on the SCREEN aspect ratio.
            // This is the step that prevents horizontal squishing or "too small" rendering.
            float totalWorldWidth = totalWorldHeight * screenAspect;

            // Calculate the center of the target Rect in 0-1 space
            float centerX = layoutRect.x + layoutRect.width / 2.0f;
            float centerY = layoutRect.y + layoutRect.height / 2.0f;

            // Define the planes.
            // We shift the 'center' of the world (0,0) to align with the center of the UI Rect.
            float left = -centerX * totalWorldWidth;
            float right = totalWorldWidth * (1.0f - centerX);
            float bottom = -centerY * totalWorldHeight;
            float top = totalWorldHeight * (1.0f - centerY);

            // Apply the matrix
            return Matrix4x4.Ortho(
                left,
                right,
                bottom,
                top,
                camera.nearClipPlane,
                camera.farClipPlane
            );
        }

        /// <summary>
        /// Builds a post-projection matrix that applies NDC-space scaling and offset,
        /// used to tile multiple viewports side-by-side in clip space.
        /// </summary>
        /// <param name="index">The index of the highway [0, N-1]</param>
        /// <param name="highwayCount">Total number of highways (N)</param>
        /// <param name="highwayScale">Scale of each highway in NDC (e.g. 1.0 means full size)</param>
        /// <param name="horizontalOffsetNdc">Additional x-offset in NDC units.</param>
        public static Matrix4x4 GetPostProjectionMatrix(int index, int highwayCount, float highwayScale,
            float horizontalOffsetNdc = 0f)
        {
            if (highwayCount < 1)
                return Matrix4x4.identity;

            // Divide screen into N equal regions: [-1, 1] => 2.0 width
            float laneWidth = 2.0f / highwayCount; // NDC horizontal span is [-1, 1] → 2.0
            float centerX = -1.0f + laneWidth * (index + 0.5f);
            float offsetX = centerX + GetMultiplayerXOffset(index, highwayCount,
                -1f * SettingsManager.Settings.HighwayTiltMultiplier.Value / highwayCount) + horizontalOffsetNdc;
            float offsetY = -1.0f + highwayScale; // Offset down if scaled vertically

            // This matrix modifies the output of clip space before perspective divide
            // Performs: clip.xy = clip.xy * scale + offset * clip.w
            Matrix4x4 postProj = Matrix4x4.identity;

            postProj.m00 = highwayScale;
            postProj.m11 = highwayScale;
            postProj.m03 = offsetX;
            postProj.m13 = offsetY;

            return postProj;
        }

        /// <summary>
        /// Generates the modified projection matrix (postProj * camProj).
        /// </summary>
        public static Matrix4x4 GetModifiedProjectionMatrix(Matrix4x4 camProj, int index, int highwayCount,
            float highwayScale, float horizontalOffsetNdc = 0f)
        {
            Matrix4x4 postProj = GetPostProjectionMatrix(index, highwayCount, highwayScale, horizontalOffsetNdc);
            return postProj * camProj; // HLSL-style: mul(postProj, proj)
        }

        // Calculate Alpha mask for the highways rt
        private sealed class FadePass : ScriptableRenderPass, IDisposable
        {
            private readonly ProfilingSampler _profilingSampler = new ProfilingSampler("CalcFadeAlphaMask");
            private readonly HighwayCameraRendering _highwayCameraRendering;
            private readonly Material               _material;
            private readonly ShaderTagId[]          _shaderTagIds = { new ShaderTagId("SRPDefaultUnlit"), new ShaderTagId("UniversalForward"), new ShaderTagId("UniversalForwardOnly") };

            public static readonly int LayerMask = ~(1 << UnityEngine.LayerMask.NameToLayer("FadeExclude"));

            public FadePass(HighwayCameraRendering highCamRend)
            {
                _highwayCameraRendering = highCamRend;
                renderPassEvent = RenderPassEvent.BeforeRendering;
                _material = new Material(Shader.Find("HighwaysAlphaMask"));
            }

            public void Dispose()
            {
                if (_material != null)
                {
                    if (Application.isPlaying) UnityEngine.Object.Destroy(_material);
                    else UnityEngine.Object.DestroyImmediate(_material);
                }
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                using (var builder = renderGraph.AddRasterRenderPass<PassData>("CalcFadeAlphaMask", out var passData, _profilingSampler))
                {
                    var resourceData = frameData.Get<UniversalResourceData>();
                    var cameraData = frameData.Get<UniversalCameraData>();
                    var renderingData = frameData.Get<UniversalRenderingData>();

                    passData.material = _material;

                    var alphaTextureHandle = renderGraph.ImportTexture(_highwayCameraRendering._highwaysAlphaTextureHandle);

                    builder.SetRenderAttachment(alphaTextureHandle, 0, AccessFlags.WriteAll);
                    // Reuse camera depth when possible. The single-sample mask needs its own
                    // depth attachment only when the main highway target is multisampled.
                    var alphaDepth = resourceData.activeDepthTexture;
                    var depthDescriptor = renderGraph.GetTextureDesc(alphaDepth);
                    if (depthDescriptor.msaaSamples != MSAASamples.None)
                    {
                        depthDescriptor.name = "Highway alpha mask depth";
                        depthDescriptor.msaaSamples = MSAASamples.None;
                        depthDescriptor.bindTextureMS = false;
                        alphaDepth = renderGraph.CreateTexture(depthDescriptor);
                    }
                    builder.SetRenderAttachmentDepth(alphaDepth, AccessFlags.WriteAll);

                    builder.AllowPassCulling(false);

                    // Create renderer list for transparents
                    var transparentDesc = new RendererListDesc(_shaderTagIds, renderingData.cullResults, cameraData.camera)
                    {
                        renderQueueRange = RenderQueueRange.transparent,
                        overrideMaterial = passData.material,
                        layerMask = LayerMask,
                    };
                    passData.transparentRendererList = renderGraph.CreateRendererList(transparentDesc);
                    builder.UseRendererList(passData.transparentRendererList);

                    // Create renderer list for opaques
                    var opaqueDesc = new RendererListDesc(_shaderTagIds, renderingData.cullResults, cameraData.camera)
                    {
                        renderQueueRange = RenderQueueRange.opaque,
                        overrideMaterial = passData.material,
                        layerMask = LayerMask,
                    };
                    passData.opaqueRendererList = renderGraph.CreateRendererList(opaqueDesc);
                    builder.UseRendererList(passData.opaqueRendererList);

                    builder.SetRenderFunc<PassData>((PassData data, RasterGraphContext context) =>
                    {
                        // Clear both color and depth
                        context.cmd.ClearRenderTarget(true, true, Color.clear);
                        context.cmd.DrawRendererList(data.transparentRendererList);
                        context.cmd.DrawRendererList(data.opaqueRendererList);
                    });
                }
            }

            private class PassData
            {
                public Material material;
                public RendererListHandle transparentRendererList;
                public RendererListHandle opaqueRendererList;
            }
        }

        // Offset is defined from -1f to 1f
        public static float GetMultiplayerXOffset(int playerIndex, int totalPlayers, float magnitude)
        {
            // No need to offset if only one or fewer players
            if (totalPlayers < 2)
            {
                return 0f;
            }

            // Take segments = (n - 1); e.g., if 3 players, have 3 highways with 2 separations
            float segmentSize = 2f / (totalPlayers - 1);

            // Offset so that the second player out three players is centered
            return magnitude * (-1f + playerIndex * segmentSize);
        }

        public static void OffsetLocalPosition(Transform transform, float xOffset)
        {
            transform.localPosition = new Vector3(xOffset, transform.localPosition.y, transform.localPosition.z);
        }

        /// <summary>
        /// Calculates the screen space position of any normalized coordinate on the track, from the strikeline.
        /// </summary>
        /// <param name="trackIndex">The index of the highway to get the position for. 0 is leftmost highway</param>
        /// <param name="x">The normalized position across the track width (0.0 is leftmost track edge. 1.0 is rightmost track edge)</param>
        /// <param name="y">The normalized position up the track (0.0 is the strikeline, 1.0 is zero fade position)</param>
        /// <param name="camRotation">Optional camera rotation (X-axis) to apply during calculation.</param>
        public Vector2? GetTrackPositionScreenSpace(int trackIndex, float x, float y, float? camRotation = null)
        {
            if (trackIndex < 0 || trackIndex >= _cameras.Count)
            {
                YargLogger.LogFormatError("Invalid track index: {0}", trackIndex);
                return Vector2.zero;
            }

            var camera = _cameras[trackIndex];
            var originalRotation = camera.transform.localRotation;

            if (camRotation.HasValue)
            {
                camera.transform.localRotation = Quaternion.Euler(new Vector3().WithX(camRotation.Value));
                _camViewMatrices[trackIndex] = camera.worldToCameraMatrix;
            }

            try
            {
                var trackPosition = _highwayPositions[trackIndex];

                // Calculate Z position (depth along the track)
                float strikelineZ = TrackPlayer.STRIKE_LINE_POS;
                float zeroFadeZ = _zeroFadePositions[trackIndex];
                float zPositionAtPercent = Mathf.LerpUnclamped(strikelineZ, zeroFadeZ, y);

                // Calculate X position (position across the track width)
                float trackWidth = _highwayWidths[trackIndex];
                float xOffset = Mathf.LerpUnclamped(-trackWidth / 2f, trackWidth / 2f, x);

                // Calculate screen space from world position
                var worldPositionAtPercent = new Vector3(
                    trackPosition.x + xOffset,
                    trackPosition.y,
                    zPositionAtPercent
                );

                var viewportPosition = WorldToViewport(worldPositionAtPercent, trackIndex);
                if (viewportPosition.HasNaN())
                {
                    return null;
                }

                return ViewportToRender(viewportPosition);
            }
            finally
            {
                camera.transform.localRotation = originalRotation;
                _camViewMatrices[trackIndex] = camera.worldToCameraMatrix;
            }
        }

        /// <summary>
        /// Calculates track position using the configured raised camera rotation for this highway.
        /// </summary>
        /// <param name="trackIndex">The index of the highway to get the position for. 0 is leftmost highway</param>
        /// <param name="x">The normalized position across the track width (0.0 is leftmost track edge. 1.0 is rightmost track edge)</param>
        /// <param name="y">The normalized position up the track (0.0 is the strikeline, 1.0 is zero fade position)</param>
        /// <returns>A Vector2 in screen pixels, or Vector2.zero if unavailable.</returns>
        public Vector2? GetTrackPositionScreenSpaceRaised(int trackIndex, float x, float y)
        {
            return GetTrackPositionScreenSpace(trackIndex, x, y, _raisedRotations[trackIndex]);
        }

        /// <summary>
        /// Calculates an axis-aligned screen-space bounds rectangle for the visible track.
        /// This uses the same top and bottom world-space points as <see cref="GetTrackScreenSize"/>.
        /// </summary>
        /// <param name="cameraIndex">The index of the highway camera to use.</param>
        /// <param name="camRotation">Optional camera rotation (X-axis) to apply during calculation.</param>
        /// <returns>A bounds rect in screen pixels, or null if unavailable.</returns>
        public Rect? GetTrackBoundsScreenSpace(int cameraIndex, float? camRotation = null)
        {
            if (cameraIndex < 0 || cameraIndex >= _cameras.Count)
            {
                YargLogger.LogFormatError("Invalid camera index: {0}", cameraIndex);
                return null;
            }

            var camera = _cameras[cameraIndex];
            var trackPosition = _highwayPositions[cameraIndex];
            var originalRotation = camera.transform.localRotation;

            if (camRotation.HasValue)
            {
                camera.transform.localRotation = Quaternion.Euler(new Vector3().WithX(camRotation.Value));
                _camViewMatrices[cameraIndex] = camera.worldToCameraMatrix;
            }

            try
            {
                float halfWidth = _highwayWidths[cameraIndex] / 2f;
                var trackBottom = FindTrackBottom(camera, trackPosition);
                var trackTop = _zeroFadePositions[cameraIndex];

                // World space corners for the visible track segment
                Vector3 bottomLeft = new Vector3(trackPosition.x - halfWidth, trackPosition.y, trackBottom);
                Vector3 bottomRight = new Vector3(trackPosition.x + halfWidth, trackPosition.y, trackBottom);
                Vector3 topLeft = new Vector3(trackPosition.x - halfWidth, trackPosition.y, trackTop);
                Vector3 topRight = new Vector3(trackPosition.x + halfWidth, trackPosition.y, trackTop);

                // Viewport space
                Vector2 viewportBottomLeft = WorldToViewport(bottomLeft, cameraIndex);
                Vector2 viewportBottomRight = WorldToViewport(bottomRight, cameraIndex);
                Vector2 viewportTopLeft = WorldToViewport(topLeft, cameraIndex);
                Vector2 viewportTopRight = WorldToViewport(topRight, cameraIndex);

                if (viewportBottomLeft.HasNaN() ||
                    viewportBottomRight.HasNaN() ||
                    viewportTopLeft.HasNaN() ||
                    viewportTopRight.HasNaN())
                {
                    return null;
                }

                // Screen space (same Y conversion as GetTrackPositionScreenSpace)
                Vector2 screenBottomLeft = ViewportToRender(viewportBottomLeft);
                Vector2 screenBottomRight = ViewportToRender(viewportBottomRight);
                Vector2 screenTopLeft = ViewportToRender(viewportTopLeft);
                Vector2 screenTopRight = ViewportToRender(viewportTopRight);

                return GetBoundsRect(screenBottomLeft, screenBottomRight, screenTopLeft, screenTopRight);
            }
            finally
            {
                //Reset camera rotation to original position
                camera.transform.localRotation = originalRotation;
                _camViewMatrices[cameraIndex] = camera.worldToCameraMatrix;
            }
        }

        /// <summary>
        /// Calculates track bounds using the configured raised camera rotation for this highway.
        /// </summary>
        /// <param name="cameraIndex">The index of the highway camera to use.</param>
        /// <returns>A bounds rect in screen pixels, or Rect.zero if unavailable.</returns>
        public Rect GetTrackBoundsScreenSpaceRaised(int cameraIndex)
        {
            if (cameraIndex < 0 || cameraIndex >= _raisedRotations.Count)
            {
                YargLogger.LogFormatError("Invalid camera index: {0}", cameraIndex);
                return Rect.zero;
            }

            return GetTrackBoundsScreenSpace(cameraIndex, _raisedRotations[cameraIndex]) ?? Rect.zero;
        }

        // Find the actual bottom z value of the track by raycasting from the bottom center of the screen.
        // Some camera presets might have the bottom of the track off-screen.
        private static float FindTrackBottom(Camera camera, Vector3 trackPosition)
        {
            var trackPlane = new Plane(Vector3.up, new Vector3(0, trackPosition.y, 0));
            var bottomRay = camera.ViewportPointToRay(new Vector3(0.5f, 0f, 0f));
            if (!trackPlane.Raycast(bottomRay, out var enter))
            {
                // Track is off the screen at bottom position, default to best guess
                return -2f;
            }
            var bottomIntersection = bottomRay.GetPoint(enter);
            return bottomIntersection.z;
        }

        private Vector2 ViewportToRender(Vector2 viewportPosition)
        {
            return new Vector2(viewportPosition.x * RenderWidth, (1f - viewportPosition.y) * RenderHeight);
        }

        /// <summary>
        /// Builds a rect that bounds the 4 points
        /// </summary>
        private static Rect GetBoundsRect(Vector2 bottomLeft, Vector2 bottomRight, Vector2 topLeft, Vector2 topRight)
        {
            var min = Vector2.Min(
                Vector2.Min(bottomLeft, bottomRight),
                Vector2.Min(topLeft, topRight)
                );
            var max = Vector2.Max(
                Vector2.Max(bottomLeft, bottomRight),
                Vector2.Max(topLeft, topRight)
                );
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

    }

    internal static class HighwayCameraRenderingVector2Extensions
    {
        public static bool HasNaN(this Vector2 point)
        {
            return float.IsNaN(point.x) || float.IsNaN(point.y);
        }
    }
}
