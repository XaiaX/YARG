using TMPro;
using UnityEngine;
using YARG.Core.Game;
using YARG.Helpers.UI;

namespace YARG.Gameplay.Visuals
{
    public class ComboMeter : MonoBehaviour
    {
        private static readonly int _spriteIndexProperty = Shader.PropertyToID("_SpriteIndex");
        private static readonly int _multiplierColorProperty = Shader.PropertyToID("_MultiplierColor");

        [SerializeField]
        private TextMeshPro _multiplierText;
        [SerializeField]
        private MeshRenderer _comboMesh;

        [Header("FC Ring")]
        [SerializeField]
        private MeshRenderer _ringMesh;

        [SerializeField]
        private Material _fcRingMaterial;
        [SerializeField]
        private Material _noFcRingMaterial;

        [Header("Preset Colors")]
        [SerializeField]
        private Color _defaultPresetColor;
        [SerializeField]
        private Color _customPresetColor;
        [SerializeField]
        private Color _soloTapsPresetColor;

        private TextMeshPro[] _textCache;
        private MeshRenderer _strikeDivider;
        private Material _dividerMetal;

        internal void SetStrikeDivider(MeshRenderer divider)
        {
            if (_strikeDivider != null) _strikeDivider.sharedMaterial = _dividerMetal;
            _strikeDivider = divider;
            if (divider == null) return;
            _dividerMetal = divider.sharedMaterial;
            if (_ringMesh.sharedMaterial == _fcRingMaterial) divider.sharedMaterial = _fcRingMaterial;
        }

        public void Initialize(EnginePreset preset, int maxMultiplier, bool isMultiplayer)
        {
            _multiplierText.enabled = false;
            _multiplierText.text = string.Empty;
            _textCache = MultiplierTextHelper.CreateMultiplierTextCache(maxMultiplier, _multiplierText, isMultiplayer);

            Color color;

            // Right now Solo Taps is the only default preset that has a different color. Add more here if needed.
            if (preset == EnginePreset.SoloTaps)
            {
                color = _soloTapsPresetColor;
            }
            else if (EnginePreset.Defaults.Contains(preset))
            {
                color = _defaultPresetColor;
            }
            else
            {
                color = _customPresetColor;
            }

            _comboMesh.material.SetColor(_multiplierColorProperty, color);
        }

        public void SetCombo(int multiplier, int displayMultiplier, int maxMultiplier, int combo, bool codaStarted)
        {
            // Preserve the last visible combo while the meter moves offscreen for BRE.
            if (codaStarted)
            {
                return;
            }

            _multiplierText.enabled = false;

            if (displayMultiplier > 1)
            {
                _multiplierText = _textCache[displayMultiplier - 2];
                _multiplierText.enabled = true;
            }

            int index = combo % 10;
            if (combo != 0 && index == 0)
            {
                index = 10;
            }
            else if (multiplier == maxMultiplier)
            {
                index = 10;
            }

            _comboMesh.material.SetFloat(_spriteIndexProperty, index);
        }

        public void SetFullCombo(bool isFc)
        {
            _ringMesh.sharedMaterial = isFc ? _fcRingMaterial : _noFcRingMaterial;
            if (_strikeDivider != null) _strikeDivider.sharedMaterial = isFc ? _fcRingMaterial : _dividerMetal;
        }
    }
}
