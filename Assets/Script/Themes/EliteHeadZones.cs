using UnityEngine;
using YARG.Settings;

namespace YARG.Themes
{
    public sealed class EliteHeadZones : MonoBehaviour
    {
        [SerializeField] private int _center, _ring;

        public void Configure(int center, int ring)
        {
            _center = center;
            _ring = ring;
        }

        private void OnEnable()
        {
            if (!Application.isPlaying) return;
            Apply(SettingsManager.Settings.EliteGemColorInCenter.Value);
            ApplyFinish(SettingsManager.Settings.EliteDrumColoredHeadFinish.Value);
        }

        public static void Refresh(bool gemInCenter)
        {
            if (!Application.isPlaying) return;
            foreach (var zones in FindObjectsByType<EliteHeadZones>(FindObjectsSortMode.None))
                zones.Apply(gemInCenter);
        }

        public static void RefreshFinish(EliteColoredHeadFinish finish)
        {
            Shader.SetGlobalFloat("_YargEliteColoredHeadMode", (int)finish - 1);
            if (!Application.isPlaying) return;
            foreach (var zones in FindObjectsByType<EliteHeadZones>(FindObjectsSortMode.None))
                zones.ApplyFinish(finish);
        }

        private static bool IsHead(Material material) =>
            material.HasFloat("_Finish") && material.GetFloat("_Finish") == 2f;

        private void ApplyFinish(EliteColoredHeadFinish finish)
        {
            var renderer = GetComponent<MeshRenderer>();
            var shared = renderer.sharedMaterials;
            int slot = IsHead(shared[_center]) ? _ring : _center;
            bool useCylinder = finish != EliteColoredHeadFinish.Rectangular;
            if (shared[slot].HasFloat("_DrumHeadMatteBlend") == useCylinder) return;

            // Change the instance in place so the note's tint and emission caches stay valid.
            var material = renderer.materials[slot];
            var tint = material.color;
            var emission = material.GetColor("_EmissionColor");
            var source = EliteShellPalette.Get(useCylinder ? EliteShellFinish.Flat : EliteShellFinish.Rectangular);
            material.shader = source.shader;
            material.CopyPropertiesFromMaterial(source);
            if (useCylinder) material.SetFloat("_Finish", 0);
            material.color = tint;
            material.SetColor("_EmissionColor", emission);
        }

        private void Apply(bool gemInCenter)
        {
            var renderer = GetComponent<MeshRenderer>();
            var materials = renderer.sharedMaterials;
            bool matteInCenter = IsHead(materials[_center]);
            if (matteInCenter != gemInCenter) return;
            (materials[_center], materials[_ring]) = (materials[_ring], materials[_center]);
            renderer.sharedMaterials = materials;
        }
    }
}
