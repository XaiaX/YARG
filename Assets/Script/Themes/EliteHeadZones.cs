using UnityEngine;
using YARG.Core.Game;
using YARG.Helpers.Extensions;
using YARG.Gameplay.Visuals;
using YARG.Settings;

namespace YARG.Themes
{
    public sealed class EliteHeadZones : MonoBehaviour
    {
        [SerializeField] private int _center, _ring;
        private Material _centerMaterial, _ringMaterial;
        private EliteHeadFinish? _appliedCenter, _appliedRing;
        private float _brightness = 1f;
        private Color _matte;
        private float _blend;

        internal bool Ghost => _center < 0;
        private static readonly int HeadMode = Shader.PropertyToID("_HeadMode");
        internal static readonly int SurfaceBrightness = Shader.PropertyToID("_SurfaceBrightness");
        private static readonly int MatteTint = Shader.PropertyToID("_DrumHeadTint");
        private static readonly int MatteBlend = Shader.PropertyToID("_DrumHeadMatteBlend");
        private static readonly int Emission = Shader.PropertyToID("_EmissionColor");

        public void Configure(int center, int ring)
        {
            _center = center;
            _ring = ring;
        }

        private void OnEnable()
        {
            if (!Application.isPlaying) return;
            if (!_ringMaterial)
            {
                var materials = GetComponent<MeshRenderer>().materials;
                _ringMaterial = materials[_ring];
                if (!Ghost) _centerMaterial = materials[_center];
            }
            ApplyFinishes();
        }

        public static void Refresh()
        {
            if (!Application.isPlaying) return;
            foreach (var zones in FindObjectsByType<EliteHeadZones>(FindObjectsSortMode.None))
            {
                zones.ApplyFinishes();
                if (zones.Ghost) zones.GetComponentInParent<NoteGroup>()?.RefreshGhostLaneTint();
            }
        }

        private void ApplyFinishes()
        {
            if (!_ringMaterial) return;
            ApplyFinish(_ringMaterial, SettingsManager.Settings.EliteDrumOuterRingFinish.Value, ref _appliedRing);
            if (_centerMaterial)
                ApplyFinish(_centerMaterial, SettingsManager.Settings.EliteDrumInnerCircleFinish.Value, ref _appliedCenter);
        }

        private void ApplyFinish(Material target, EliteHeadFinish finish, ref EliteHeadFinish? applied)
        {
            // Borrowed shaders can have highlights independent of their tint. At zero use
            // the cylinder's exact black output for every finish.
            if (_brightness == 0f && finish == EliteHeadFinish.Rectangular) finish = EliteHeadFinish.Flat;
            if (applied == finish) return;
            var source = EliteShellPalette.Get(finish == EliteHeadFinish.Rectangular ? EliteShellFinish.Rectangular : EliteShellFinish.Flat);
            var color = target.color;
            var emission = target.HasColor(Emission) ? target.GetColor(Emission) : color;
            target.shader = source.shader;
            target.CopyPropertiesFromMaterial(source);
            target.color = color;
            if (target.HasColor(Emission)) target.SetColor(Emission, emission);
            if (target.HasFloat(HeadMode))
            {
                target.SetFloat("_Finish", 2);
                target.SetFloat(HeadMode, (int)finish);
                ApplyProfile(target);
            }
            applied = finish;
        }

        private void ApplyProfile(Material target)
        {
            target.SetVector(MatteTint, _matte);
            target.SetFloat(MatteBlend, _blend);
            target.SetFloat(SurfaceBrightness, _brightness);
        }

        internal void SetProfile(ColorProfile.EliteDrumsColors colors, float brightness)
        {
            _matte = colors.DrumHead.ToUnityColor().linear;
            _blend = colors.DrumHeadMatteBlend;
            bool crossedBlack = (_brightness == 0f) != (brightness == 0f);
            _brightness = brightness;
            if (crossedBlack) ApplyFinishes();
            if (_centerMaterial && _centerMaterial.HasFloat(HeadMode)) ApplyProfile(_centerMaterial);
            if (_ringMaterial && _ringMaterial.HasFloat(HeadMode)) ApplyProfile(_ringMaterial);
        }
    }
}
