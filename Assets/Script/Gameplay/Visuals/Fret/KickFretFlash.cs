using UnityEngine;
using UnityEngine.Serialization;

namespace YARG.Gameplay.Visuals
{
    public class KickFretFlash : MonoBehaviour
    {
        private const float SECONDS_PER_FRAME = 1f / 50f;

        [SerializeField]
        private MeshRenderer _kickFlashMesh;
        [FormerlySerializedAs("_textures")]
        [SerializeField]
        private Texture2D[] _kickFlashTextures;

        private Material _flashMaterial;
        internal MeshRenderer StrikeDivider { private get; set; }
        internal Camera TrackCamera { private get; set; }
        private int _defaultQueue;
        private Vector3 _originalPosition;
        private int _currentSprite;
        private float _updateTimer;

        private void Awake()
        {
            _originalPosition = transform.localPosition;
            _flashMaterial = _kickFlashMesh.material;
            _defaultQueue = _flashMaterial.renderQueue;

            _currentSprite = _kickFlashTextures.Length - 1;
            UpdateTexture();
        }

        public void Initialize(Color flash)
        {
            _flashMaterial.color = flash;
        }

        private void UpdateTexture()
        {
            _flashMaterial.mainTexture = _kickFlashTextures[_currentSprite];
        }

        private void Update()
        {
            _updateTimer += Time.deltaTime;
            while (_updateTimer >= SECONDS_PER_FRAME && _currentSprite < _kickFlashTextures.Length)
            {
                _updateTimer -= SECONDS_PER_FRAME;
                UpdateTexture();
                _currentSprite++;
            }
        }

        public void PlayHitAnimation()
        {
            if (StrikeDivider != null && StrikeDivider.gameObject.activeInHierarchy)
            {
                // The luminous band is centered at 60% of the height of the kick flash frames.
                var center = StrikeDivider.transform.position;
                var towardsCamera = (TrackCamera.transform.position - center).normalized;
                transform.position = center + towardsCamera * .18f - transform.TransformVector(0f, .10f, 0f);
                _flashMaterial.renderQueue = Mathf.Max(_defaultQueue, StrikeDivider.sharedMaterial.renderQueue + 1);
            }
            else
            {
                transform.localPosition = _originalPosition;
                _flashMaterial.renderQueue = _defaultQueue;
            }
            _updateTimer = 0f;
            _currentSprite = 0;
            UpdateTexture();
        }
    }
}