// pattern: Imperative Shell
using System;
using UnityEngine;
using YARG.Core;
using YARG.Themes;
using YARG.Settings;
using YARG.Helpers.Extensions;

using YARG.Core.Diagnostics;

namespace YARG.Gameplay.Visuals
{
    public class NoteGroup : MonoBehaviour
    {
        private struct MaterialInfo
        {
            public Material MaterialCache;

            public float EmissionMultiplier;
            public float EmissionAddition;
            public float ColorMultiplier;
            public float KickBeamLiftScale;
            public float MetalTintReference;
            public bool RectangularBeam;

            public Color Emission(Color tint)
            {
                return RectangularBeam ? tint.linear * (EmissionMultiplier * RECTANGULAR_TEXTURE_GAIN) : tint * EmissionMultiplier;
            }

            public Color Tint(Color color)
            {
                float a = EmissionAddition;
                float m = ColorMultiplier;
                return new Color(color.r * m + a, color.g * m + a, color.b * m + a, color.a + 1f);
            }

            // Original values captured at From() time — used for proportional
            // scaling in OverrideZeroEmission so repeated calls don't compound.
            public float OriginalEmissionMultiplier;
            public float OriginalEmissionAddition;

            public bool OriginalEmissionEnabled;
            public bool OriginalEmissionDisabled;

            public static MaterialInfo From(MeshEmissionMaterialIndex a)
            {
                try
                {
                    Material material;
                    using (TargetedPerformance.Measure(TargetedOperation.MaterialAccess))
                        material = a.Mesh.materials[a.MaterialIndex];
                    return new MaterialInfo
                    {
                        MaterialCache = material,
                        MetalTintReference = material.HasProperty(_metalTintReference) ? material.GetFloat(_metalTintReference) : 1f,
                        KickBeamLiftScale = material.HasProperty(_kickBeamLiftScale) ? material.GetFloat(_kickBeamLiftScale) : 1f,
                        EmissionMultiplier = a.EmissionMultiplier,
                        EmissionAddition = a.EmissionAddition,
                        ColorMultiplier = a.ColorMultiplier == 0 ? 1 : a.ColorMultiplier,
                        OriginalEmissionMultiplier = a.EmissionMultiplier,
                        OriginalEmissionAddition = a.EmissionAddition,
                        OriginalEmissionEnabled = material.IsKeywordEnabled(EMISSION_ENABLED_KEYWORD),
                        OriginalEmissionDisabled = material.IsKeywordEnabled(EMISSION_DISABLED_KEYWORD),
                    };
                }
                catch (System.Exception x)
                {
                    throw x;
                }
            }
        }

        private static readonly int _drumHeadTint = Shader.PropertyToID("_DrumHeadTint");
        private static readonly int _finish = Shader.PropertyToID("_Finish");
        private Material _drumShell;
        private EliteHeadZones _headZones;
        private float _ghostBrightness = 1f;
        private Color _laneTint;

        private EliteShellFinish? _appliedShellFinish;

        internal static void RefreshEliteShellFinish(EliteShellFinish finish)
        {
            Shader.SetGlobalFloat("_YargEliteShellFinish", (float)finish);
            if (!Application.isPlaying) return;
            foreach (var group in FindObjectsByType<NoteGroup>(FindObjectsSortMode.None))
                group.ApplyShellFinish(finish);
        }

        private void ApplyShellFinish(EliteShellFinish finish)
        {
            if (_ghostBrightness == 0f && (int)finish > (int)EliteShellFinish.MattePulse) finish = EliteShellFinish.Flat;
            if (!_drumShell || _appliedShellFinish == finish) return;
            var source = EliteShellPalette.Get(finish);
            var tint = _drumShell.HasColor(_shellColor) ? _drumShell.GetColor(_shellColor) : Color.white;
            var emission = _drumShell.HasColor(_emissionColor) ? _drumShell.GetColor(_emissionColor) : Color.black;
            _drumShell.shader = source.shader;
            _drumShell.CopyPropertiesFromMaterial(source);
            _drumShell.SetOverrideTag("EliteCylinderSurface", "Shell");
            if (_drumShell.HasColor(_shellColor)) _drumShell.SetColor(_shellColor, tint);
            if (_drumShell.HasColor(_emissionColor)) _drumShell.SetColor(_emissionColor, emission);
            if (_drumShell.HasFloat(EliteHeadZones.SurfaceBrightness))
                _drumShell.SetFloat(EliteHeadZones.SurfaceBrightness, _ghostBrightness);
            _appliedShellFinish = finish;
            if (_headZones && _headZones.Ghost) RefreshGhostLaneTint();
        }
        private static readonly int _shellColor = Shader.PropertyToID("_Color");
        private static readonly int _metalTintReference = Shader.PropertyToID("_MetalTintReference");
        private MaterialInfo[] _fixedGhostStrips;
        private Color _ghostInkColor;
        private float _ghostInkGain;
        private float? _tapInkGain;
        private float? _tapFullStrength;
        private static readonly int _tapStrength = Shader.PropertyToID("_Emission_Strength");
        private static readonly int _gain = Shader.PropertyToID("_Gain");
        private static readonly int _openBeamFill = Shader.PropertyToID("_OpenBeamFill");
        private static readonly int _neutralKickGlow = Shader.PropertyToID("_NeutralKickGlow");
        private static readonly int _kickBeamLiftScale = Shader.PropertyToID("_KickBeamLiftScale");
        private static readonly int _emissionColor = Shader.PropertyToID("_EmissionColor");
        private static readonly int _secondaryColor = Shader.PropertyToID("_SecondaryColor");
        private static readonly int _secondaryEmissionColor = Shader.PropertyToID("_SecondaryEmissionColor");

        private const float RECTANGULAR_TEXTURE_GAIN = .25f;
        private static readonly float _peakBeamLightness = Mathf.Pow(11f, 1f / 3f);
        private const float RECTANGULAR_OPEN_FILL = 1f / (8f * RECTANGULAR_TEXTURE_GAIN);
        private const float RECTANGULAR_ELITE_KICK_FILL = 1f / (4f * RECTANGULAR_TEXTURE_GAIN);
        private const float RECTANGULAR_CLASSIC_KICK_FILL = 1f / (6.25f * RECTANGULAR_TEXTURE_GAIN);
        private const string EMISSION_ENABLED_KEYWORD = "_EMISSION_ENABLED";
        private const string EMISSION_DISABLED_KEYWORD = "_EMISSION_DISABLED";

        private static readonly int _randomFloat = Shader.PropertyToID("_RandomFloat");
        private static readonly int _randomVector = Shader.PropertyToID("_RandomVector");

        // If we want info to be copied over when we copy the prefab,
        // we must make them SerializeFields.
        [SerializeField]
        private ThemeNote _themeNote;

        private (DrumOpenHatGlow style, float pulsesPerQuarter, bool preview, bool leftyFlip)? _appliedHatGlow;
        private static readonly int _pulsesPerBeat = Shader.PropertyToID("_PulsesPerBeat");
        private static readonly int _useLidShadow = Shader.PropertyToID("_UseLidShadow");
        private static readonly int _sweepDirection = Shader.PropertyToID("_SweepDirection");
        private static readonly int _wholeSurface = Shader.PropertyToID("_WholeSurface");
        private static readonly int _previewBeatRate = Shader.PropertyToID("_PreviewBeatRate");
        private static MaterialPropertyBlock _pulseProperties;
        private static readonly int _fiestaPulseAxes = Shader.PropertyToID("_FiestaPulseAxes");
        private static readonly int _cymbalFlamPulse = Shader.PropertyToID("_CymbalFlamPulse");
        private Vector4? _appliedFlamPulse;

        private void ConfigureCymbalFlamPulse(float rate, bool preview, bool leftyFlip)
        {
            var marker = _themeNote.FlatFlamMarker;
            if (marker == null || _coloredMaterialCache == null) return;
            bool flat = marker.activeSelf;
            // Alternating bells trade the peak once per selected pulse.
            float bellRate = flat ? rate : rate * .5f;
            var pulse = new Vector4(bellRate, flat ? 0f : (leftyFlip ? -1f : 1f), preview ? 2f : 0f, 0f);
            if (_appliedFlamPulse == pulse) return;
            // Only the textured cymbal surface declares this property. The well, metal and HOPO trim keep their own materials.
            foreach (var info in _coloredMaterialCache)
            {
                if (info.MaterialCache.HasProperty(_cymbalFlamPulse))
                    info.MaterialCache.SetVector(_cymbalFlamPulse, pulse);
            }
            _appliedFlamPulse = pulse;
        }

        internal void ConfigureOpenHatGlow(DrumOpenHatGlow style, float pulsesPerQuarter, bool preview, bool leftyFlip)
        {
            ConfigureCymbalFlamPulse(pulsesPerQuarter, preview, leftyFlip);
            var pulse = _themeNote.OpenHatPulse;
            if (pulse == null || _appliedHatGlow == (style, pulsesPerQuarter, preview, leftyFlip)) return;
            _pulseProperties ??= new MaterialPropertyBlock();
            pulse.GetPropertyBlock(_pulseProperties);
            // Static still draws the well at its adjustable peak brightness.
            _pulseProperties.SetFloat(_pulsesPerBeat, style.UsesPulseCadence() ? pulsesPerQuarter : 0f);
            _pulseProperties.SetFloat(_wholeSurface, style is DrumOpenHatGlow.WholeSurface or DrumOpenHatGlow.PulsingShadow ? 1f : 0f);
            bool hasLidShadow = style is DrumOpenHatGlow.StaticShadow or DrumOpenHatGlow.PulsingShadow;
            _pulseProperties.SetFloat(_useLidShadow, hasLidShadow ? 1f : 0f);
            _pulseProperties.SetFloat(_sweepDirection, style == DrumOpenHatGlow.CircularSweep ? (leftyFlip ? -1f : 1f) : 0f);
            _pulseProperties.SetFloat(_previewBeatRate, preview ? 2f : 0f);
            pulse.SetPropertyBlock(_pulseProperties);
            _appliedHatGlow = (style, pulsesPerQuarter, preview, leftyFlip);
        }

        private MaterialInfo[] _coloredMaterialCache;
        private MaterialInfo[] _coloredMaterialNoStarPowerCache;
        private MaterialInfo[] _coloredMetalMaterialCache;

        private MaterialInfo[] _coloredKick2MaterialCache;
        internal float OpenSustainStart(Transform line)
        {
            if (_themeNote.NoteType is not (ThemeNoteType.Open or ThemeNoteType.OpenHOPO)) return 0f;

            float widest = 0f;
            float start = 0f;
            foreach (var slot in _themeNote.ColorSlots)
            {
                var mesh = slot.Mesh;
                if (!mesh) continue;
                var bounds = mesh.localBounds;
                var toLine = line.worldToLocalMatrix * mesh.transform.localToWorldMatrix;
                float width = Mathf.Abs(toLine.m00) * bounds.size.x + Mathf.Abs(toLine.m01) * bounds.size.y
                    + Mathf.Abs(toLine.m02) * bounds.size.z;
                if (width <= widest) continue;
                widest = width;
                start = toLine.MultiplyPoint3x4(bounds.center).z;
            }
            return start;
        }

        public bool HasKickFlamColors => !_themeNote.SecondKickColorSlots.IsEmpty;

        public bool PedalStrikeAligned => _themeNote != null && _themeNote.PedalStrikeAligned;

        internal void SetFlatFlamMarker(bool flat)
        {
            var marker = _themeNote.FlatFlamMarker;
            if (marker != null && marker.activeSelf != flat) marker.SetActive(flat);
        }

        public void ConfigurePedalSections(int count)
        {
            var modular = GetComponentInChildren<ModularPedalVisual>(true);
            if (modular == null) return;
            modular.Configure(count);
            if (_themeNote.NoteType == ThemeNoteType.HatSplash)
                modular.ConfigureSplashFlame(YARG.Settings.SettingsManager.Settings.EliteSplashFlames.Value);
        }

        public void ConfigureKickLanes(int count) => ConfigureKickLanes(count, null);

        public void ConfigureKickLanes(int count, float[] boundaries)
        {
            var modular = GetComponentInChildren<ModularKickVisual>(true);
            if (modular != null) modular.ConfigureAtBoundaries(count, boundaries);
        }

        public void Initialize()
        {
            using var timing = TargetedPerformance.MeasureWithContext(TargetedOperation.NoteGroupInitialize,
                TargetedPerformance.Enabled ? (int)_themeNote.NoteType : 0);
            if (_coloredMaterialCache == null) TargetedPerformance.Current?.RecordFirstNoteGroupInitialization();
            _appliedFlamPulse = null;
            _coloredMaterialCache = ReadMaterials(_themeNote.ColorSlots);
            foreach (var info in _coloredMaterialCache)
            {
                var material = info.MaterialCache;
                if (!_drumShell && (material.HasProperty(_drumHeadTint) && material.GetFloat(_finish) == 1f ||
                    material.name.StartsWith("Shell", StringComparison.Ordinal) && material.GetTag("EliteCylinderSurface", false) == "Shell"))
                    _drumShell = material;
            }
            if (_drumShell)
            {
                _headZones = GetComponentInChildren<EliteHeadZones>(true);
                ApplyShellFinish(SettingsManager.Settings.EliteDrumShellFinish.Value);
            }
            _coloredMaterialNoStarPowerCache = ReadMaterials(_themeNote.NoStarPowerColorSlots);
            _coloredMetalMaterialCache = ReadMaterials(_themeNote.MetalColorSlots);
            _coloredSecondaryMaterialCache = ReadMaterials(_themeNote.SecondaryColorSlots);
            _coloredKick2MaterialCache = ReadMaterials(_themeNote.SecondKickColorSlots);

            if (_themeNote.NoteType is ThemeNoteType.Kick or ThemeNoteType.KickFlam or
                ThemeNoteType.DedicatedLaneKick or ThemeNoteType.DedicatedLaneKickFlam)
            {
                ApplyBeamGlow(_coloredMaterialCache, .8f, true, 0f);
                ApplyBeamGlow(_coloredKick2MaterialCache, .8f, true, 0f);
            }

            if (HasKickFlamColors)
            {
                // Highway flam beams meet across X. Dedicated kick beams are stacked front to back.
                if (_themeNote.KickFlamSwapForLefty)
                    SetFiestaPulseAxes(_coloredMaterialCache, -1f, 1f);
                else
                    SetFiestaPulseAxes(_coloredKick2MaterialCache, 1f, -1f);
            }

            // Set random values
            var randomFloat = UnityEngine.Random.Range(-1f, 1f);
            var randomVector = new Vector2(UnityEngine.Random.Range(-1f, 1f), UnityEngine.Random.Range(-1f, 1f));
            SetRandomMaterialValues(_coloredMaterialCache, randomFloat, randomVector);
            SetRandomMaterialValues(_coloredMaterialNoStarPowerCache, randomFloat, randomVector);
        }

        internal void InitializeFlamCompanion()
        {
            Initialize();
            SetFiestaPulseAxes(_coloredMaterialCache, -1f, 1f);
        }

        private static void SetFiestaPulseAxes(MaterialInfo[] surfaces, float x, float y)
        {
            foreach (var info in surfaces)
                if (info.MaterialCache.HasVector(_fiestaPulseAxes))
                    info.MaterialCache.SetVector(_fiestaPulseAxes, new Vector4(x, y, 0f, 0f));
        }

        private static MaterialInfo[] ReadMaterials(ReadOnlySpan<MeshEmissionMaterialIndex> slots)
        {
            if (slots.IsEmpty) return Array.Empty<MaterialInfo>();

            var materials = new MaterialInfo[slots.Length];
            for (int i = 0; i < slots.Length; i++)
                materials[i] = MaterialInfo.From(slots[i]);
            return materials;
        }

        private static void SetRandomMaterialValues(MaterialInfo[] materials, float randomFloat, Vector2 randomVector)
        {
            foreach (var info in materials)
            {
                var material = info.MaterialCache;

                if (material.HasFloat(_randomFloat))
                {
                    material.SetFloat(_randomFloat, randomFloat);
                }

                if (material.HasVector(_randomVector))
                {
                    material.SetVector(_randomVector, randomVector);
                }
            }
        }

        private (Renderer renderer, int index, Color emission)[] _accentTrim;
        private MaterialPropertyBlock _accentProperties;
        private static readonly int _fiestaAccentGlow = Shader.PropertyToID("_FiestaAccentGlow");
        private static readonly int _fiestaHopoGlow = Shader.PropertyToID("_FiestaHopoGlow");
        private float _accentGlowPercent = 100f;

        public void SetDrumHeadColor(YARG.Core.Game.ColorProfile.EliteDrumsColors colors)
        {
            if (!_headZones) return;
            var percent = colors.GhostShellBrightnessPercent;
            float brightness = _headZones.Ghost && float.IsFinite(percent) ? Mathf.Clamp01(percent * .01f) : 1f;
            bool changed = _ghostBrightness != brightness;
            _ghostBrightness = brightness;
            _headZones.SetProfile(colors, brightness);
            if (changed)
            {
                ApplyShellFinish(SettingsManager.Settings.EliteDrumShellFinish.Value);
                if (_drumShell.HasFloat(EliteHeadZones.SurfaceBrightness))
                    _drumShell.SetFloat(EliteHeadZones.SurfaceBrightness, brightness);
                ApplyLaneTint(_laneTint);
            }
        }

        internal void SetEliteGhostStrip(float emission)
        {
            if (_headZones || _themeNote.NoteType is not (ThemeNoteType.Ghost or
                ThemeNoteType.EliteFlatFlamGhost or ThemeNoteType.EliteVFlamGhost)) return;
            OverrideZeroEmission(float.IsFinite(emission) ? emission : 0f);
        }

        private MaterialInfo[] FindFixedGhostStrips()
        {
            var strips = new System.Collections.Generic.List<MaterialInfo>();
            foreach (var slot in _themeNote.ColorSlots)
            {
                if (slot.MaterialIndex != 0) continue;
                var materials = slot.Mesh.sharedMaterials;
                if (materials.Length != 2) continue;
                var strip = materials[1];
                if (!strip || !(strip.name.StartsWith("Fiesta ink", StringComparison.Ordinal) ||
                    strip.name.StartsWith("EliteHiHatDark", StringComparison.Ordinal))) continue;

                _ghostInkColor = strip.color;
                _ghostInkGain = strip.HasFloat(_gain) ? strip.GetFloat(_gain) : 1f;
                strips.Add(MaterialInfo.From(new MeshEmissionMaterialIndex { Mesh = slot.Mesh, MaterialIndex = 1 }));
            }
            return strips.ToArray();
        }

        public void SetAccentGlow(float percent, bool classicDrums = false)
        {
            if (_themeNote.NoteType is not (ThemeNoteType.Accent or ThemeNoteType.CymbalAccent or
                ThemeNoteType.OpenHiHatAccent or ThemeNoteType.ClosedHiHatAccent or ThemeNoteType.KickAccent or
                ThemeNoteType.KickFlamAccent or ThemeNoteType.DedicatedLaneKickAccent or ThemeNoteType.DedicatedLaneKickFlamAccent or
                ThemeNoteType.EliteFlatFlamAccent or ThemeNoteType.EliteVFlamAccent or ThemeNoteType.CymbalFlamAccent or
                ThemeNoteType.OpenHiHatFlamAccent or ThemeNoteType.ClosedHiHatFlamAccent)) return;
            ApplyTrimGlow(percent, classicDrums);
        }

        private void ApplyTrimGlow(float percent, bool classicDrums = false)
        {
            percent = float.IsFinite(percent) ? Mathf.Clamp(percent, 0f, 200f) : 100f;
            bool hopo = _themeNote.NoteType == ThemeNoteType.HOPO;
            if (_accentGlowPercent == percent && (_accentTrim != null || (!hopo && !classicDrums))) return;
            _accentGlowPercent = percent;
            if (_accentTrim == null)
            {
                var slots = new System.Collections.Generic.List<(Renderer, int, Color)>();
                foreach (var renderer in GetComponentsInChildren<MeshRenderer>(true))
                {
                    var materials = renderer.sharedMaterials;
                    for (int i = 0; i < materials.Length; i++)
                    {
                        var material = materials[i];
                        if (!material) continue;
                        if (hopo && material.GetTag("HopoGlow", false) == "Cap")
                            slots.Add((renderer, i, Color.white * 6f));
                        else if (material.GetTag("EliteAccentTrim", false) == "WhiteTrim")
                            slots.Add((renderer, i, hopo ? Color.white * 4.5f : material.GetColor(_emissionColor)));
                    }
                }
                _accentTrim = slots.ToArray();
                _accentProperties = new MaterialPropertyBlock();
            }
            float scale = percent * .01f;
            float gain = scale * scale * scale;
            if (hopo && _accentTrim.Length == 0)
            {
                for (int i = 0; i < _coloredMaterialCache.Length; i++)
                {
                    ref var slot = ref _coloredMaterialCache[i];
                    if (slot.MaterialCache.GetTag("HopoGlow", false) != "Body") continue;
                    slot.MaterialCache.DisableKeyword(EMISSION_DISABLED_KEYWORD);
                    slot.MaterialCache.EnableKeyword(EMISSION_ENABLED_KEYWORD);
                    slot.EmissionMultiplier = gain;
                }
            }
            foreach (var (renderer, index, emission) in _accentTrim)
            {
                renderer.GetPropertyBlock(_accentProperties, index);
                if (hopo)
                {
                    _accentProperties.SetFloat(_fiestaHopoGlow, scale);
                    _accentProperties.SetVector(_emissionColor, emission * gain);
                }
                else
                {
                    if (classicDrums) _accentProperties.SetFloat(_fiestaHopoGlow, scale);
                    else _accentProperties.SetFloat(_fiestaAccentGlow, Mathf.Max(1f, gain));
                    _accentProperties.SetColor(_emissionColor, emission * scale);
                }
                renderer.SetPropertyBlock(_accentProperties, index);
            }
        }

        public void SetKickBeamColorLift(YARG.Core.Game.ColorProfile.DrumKickColors colors, bool starPower,
            bool secondKick, bool lefty)
        {
            float primary = starPower ? colors.StarPowerKickGlow : colors.NormalKickGlow;
            float secondary = starPower ? colors.StarPowerSecondKickGlow : colors.SecondKickGlow;
            if (HasKickFlamColors && lefty && _themeNote.KickFlamSwapForLefty)
                (primary, secondary) = (secondary, primary);
            bool directional = _themeNote.NoteType is ThemeNoteType.Kick or ThemeNoteType.KickFlam or
                ThemeNoteType.DedicatedLaneKick or ThemeNoteType.DedicatedLaneKickFlam;
            float fill = colors is YARG.Core.Game.ColorProfile.EliteDrumsColors
                ? RECTANGULAR_ELITE_KICK_FILL : RECTANGULAR_CLASSIC_KICK_FILL;
            ApplyBeamGlow(_coloredMaterialCache, secondKick && !HasKickFlamColors ? secondary : primary, directional, fill);
            ApplyBeamGlow(_coloredKick2MaterialCache, secondary, directional, fill);
        }

        public void SetFiveFretGlow(YARG.Core.Game.ColorProfile.FiveFretGuitarColors colors, bool starPower)
        {
            switch (_themeNote.NoteType)
            {
                case ThemeNoteType.HOPO:
                    ApplyTrimGlow(colors.HopoGlowPercent);
                    break;
                case ThemeNoteType.Open:
                    ApplyOpenGlow(starPower ? colors.OpenNoteStarPowerGlow : colors.OpenNoteGlow);
                    break;
                case ThemeNoteType.OpenHOPO:
                    ApplyOpenGlow(starPower ? colors.OpenHopoStarPowerGlow : colors.OpenHopoGlow);
                    break;
            }
        }

        private static float BeamGain(float amount)
        {
            float lightness = Mathf.Lerp(1f, _peakBeamLightness, amount);
            return lightness * lightness * lightness - 1f;
        }

        private void ApplyOpenGlow(float glow)
        {
            float amount = float.IsFinite(glow) ? Mathf.Clamp01(glow) : 0f;
            float gain = BeamGain(amount);
            for (int i = 0; i < _coloredMaterialCache.Length; i++)
            {
                ref var slot = ref _coloredMaterialCache[i];
                slot.EmissionAddition = 0f;
                if (slot.MaterialCache.HasFloat(_neutralKickGlow))
                    slot.MaterialCache.SetFloat(_neutralKickGlow, 0f);
                if (slot.MaterialCache.HasFloat(_openBeamFill))
                {
                    slot.RectangularBeam = !slot.MaterialCache.HasFloat(_neutralKickGlow);
                    slot.MaterialCache.SetFloat(_openBeamFill, slot.RectangularBeam ? gain * RECTANGULAR_OPEN_FILL : gain);
                }
                else
                {
                    slot.EmissionMultiplier = slot.OriginalEmissionMultiplier * (1f + 3f * amount);
                }
            }
        }

        private static void ApplyBeamGlow(MaterialInfo[] slots, float glow, bool directional, float fillScale)
        {
            float addition = float.IsFinite(glow) ? Mathf.Clamp01(glow) : .8f;
            float gain = BeamGain(addition);
            for (int i = 0; i < slots.Length; i++)
            {
                var material = slots[i].MaterialCache;
                if (material.HasFloat(_neutralKickGlow))
                {
                    material.SetFloat(_neutralKickGlow, directional ? gain : -1f);
                    material.SetFloat(_openBeamFill, directional ? 0f : gain);
                    slots[i].EmissionAddition = 0f;
                }
                else if (fillScale > 0f && material.GetTag("RectangularBeam", false) == "Kick")
                {
                    slots[i].RectangularBeam = true;
                    material.SetFloat(_openBeamFill, gain * fillScale);
                    slots[i].EmissionAddition = 0f;
                }
                else if (fillScale > 0f)
                    slots[i].EmissionAddition = addition * slots[i].KickBeamLiftScale;
            }
        }

        public void SetColorWithEmission(Color color, Color colorNoStarPower)
        {
            _laneTint = color;
            ApplyLaneTint(color);

            // Deal with color (no star power)
            if (_coloredMaterialNoStarPowerCache.Length == 0) return;

            foreach (var info in _coloredMaterialNoStarPowerCache)
            {
                var realColor = info.Tint(colorNoStarPower);

                info.MaterialCache.color = realColor;
                info.MaterialCache.SetColor(_emissionColor, realColor * info.EmissionMultiplier);
            }
        }

        internal void RefreshGhostLaneTint()
        {
            if (_coloredMaterialCache != null) ApplyLaneTint(_laneTint);
        }

        private void ApplyLaneTint(Color color)
        {
            if (_fixedGhostStrips != null)
            {
                foreach (var info in _fixedGhostStrips)
                {
                    var material = info.MaterialCache;
                    float amount = info.EmissionMultiplier;
                    material.color = Color.Lerp(_ghostInkColor, color, amount);
                    material.SetColor(_emissionColor, color * amount);
                    if (material.HasFloat(_gain)) material.SetFloat(_gain, Mathf.Lerp(_ghostInkGain, 1f, amount));
                }
            }

            foreach (var info in _coloredMaterialCache)
            {
                var tint = info.Tint(color);
                // Borrowed shaders consume tint and emission directly. Native cylinder
                // finishes apply brightness to their final result, including reflections.
                if (_ghostBrightness < 1f && !info.MaterialCache.HasFloat(EliteHeadZones.SurfaceBrightness))
                {
                    tint.r *= _ghostBrightness;
                    tint.g *= _ghostBrightness;
                    tint.b *= _ghostBrightness;
                }
                info.MaterialCache.color = tint;
                info.MaterialCache.SetColor(_emissionColor, info.Emission(tint));
            }
        }

        public void SetKickFlamColors(Color kick, Color doubleKick, bool lefty = false)
        {
            if (lefty && _themeNote.KickFlamSwapForLefty)
            {
                (kick, doubleKick) = (doubleKick, kick);
            }
            ApplyKickBeamColor(_coloredMaterialCache, kick, _themeNote.KickFlamOpacity);
            ApplyKickBeamColor(_coloredKick2MaterialCache, doubleKick, _themeNote.KickFlamOpacity);
        }

        private static void ApplyKickBeamColor(MaterialInfo[] cache, Color color, float opacity)
        {
            foreach (var info in cache)
            {
                float addition = info.EmissionAddition;
                var realColor = new Color(color.r + addition, color.g + addition,
                    color.b + addition, color.a * opacity);
                info.MaterialCache.color = realColor;
                info.MaterialCache.SetColor(_emissionColor, info.Emission(realColor));
            }
        }

        public void SetMetalColor(Color metalColor)
        {
            if (_coloredMetalMaterialCache.Length == 0) return;

            foreach (var info in _coloredMetalMaterialCache)
            {
                float multiplier = info.ColorMultiplier;
                // Some finishes bake their neutral grey into the shading. The matching palette
                // swatch must reproduce that finish, while brighter swatches retain their hue.
                if (info.MetalTintReference > 0f && info.MetalTintReference < 1f)
                {
                    float peak = metalColor.maxColorComponent;
                    float reference = info.MetalTintReference;
                    float lift = info.MaterialCache.HasFloat(_gain) ? 50f * info.MaterialCache.GetFloat(_gain) : .25f;
                    multiplier *= (1f + lift * Mathf.Max(0f, peak - reference)) / Mathf.Max(reference, peak);
                }
                var tint = new Color(metalColor.r * multiplier, metalColor.g * multiplier,
                    metalColor.b * multiplier, metalColor.a);
                info.MaterialCache.color = tint;
                info.MaterialCache.SetColor(_emissionColor, tint);
            }
        }

        private MaterialInfo[] _coloredSecondaryMaterialCache;

        public void SetSecondaryColor(Color secondary, Color secondaryNoStarPower)
        {
            if (_coloredSecondaryMaterialCache.Length == 0) return;

            // Apply secondary color (with star power)
            foreach (var info in _coloredSecondaryMaterialCache)
            {
                float a = info.EmissionAddition;
                var realColor = secondary + new Color(a, a, a);

                info.MaterialCache.SetColor(_secondaryColor, realColor);
                info.MaterialCache.SetColor(_secondaryEmissionColor, realColor * info.EmissionMultiplier);
            }

            // Note: No separate no-star-power cache for secondary, as barre notes use same SP state as primary
        }

        /// <summary>
        /// Overrides emission for colored materials that originally had zero
        /// emission (the "dark strip" materials on tap and ghost notes).
        /// Uses the ORIGINAL prefab values (captured at Initialize time) so the
        /// method is idempotent across repeated calls.
        ///
        /// At multiplier 0: original appearance preserved (no change).
        /// At multiplier 1: full emission, original darkening (EmissionAddition)
        /// scaled to zero. Values in between interpolate proportionally:
        /// newAddition = originalAddition × (1 − multiplier).
        /// </summary>
        public void OverrideZeroEmission(float multiplier)
        {
            ApplyZeroEmissionOverride(_coloredMaterialCache, multiplier);
            ApplyZeroEmissionOverride(_coloredMaterialNoStarPowerCache, multiplier);
            if (!_headZones && _themeNote.NoteType is ThemeNoteType.Ghost or ThemeNoteType.EliteFlatFlamGhost or ThemeNoteType.EliteVFlamGhost)
            {
                _fixedGhostStrips ??= FindFixedGhostStrips();
                ApplyZeroEmissionOverride(_fixedGhostStrips, multiplier);
            }
        }

        private void ApplyZeroEmissionOverride(MaterialInfo[] cache, float multiplier)
        {
            multiplier = Mathf.Clamp01(multiplier);

            for (int i = 0; i < cache.Length; i++)
            {
                ref var info = ref cache[i];

                if (info.OriginalEmissionMultiplier != 0f)
                    continue;

                if (_themeNote.NoteType == ThemeNoteType.Tap && info.MaterialCache.HasFloat(_tapStrength))
                {
                    _tapFullStrength ??= info.MaterialCache.GetFloat(_tapStrength);
                    info.MaterialCache.SetFloat(_tapStrength, multiplier * _tapFullStrength.Value);
                    continue;
                }

                if (_themeNote.NoteType == ThemeNoteType.Tap && info.MaterialCache.shader.name == "YARG/Fourteen Night Fiesta/Note")
                {
                    _tapInkGain ??= info.MaterialCache.GetFloat(_gain);
                    info.MaterialCache.SetFloat(_gain, Mathf.Lerp(_tapInkGain.Value, 1f, multiplier));
                }

                if (multiplier == 0f)
                {
                    info.EmissionMultiplier = info.OriginalEmissionMultiplier;
                    info.EmissionAddition = info.OriginalEmissionAddition;

                    var originalKeywords = info.MaterialCache;
                    if (info.OriginalEmissionDisabled)
                    {
                        originalKeywords.EnableKeyword(EMISSION_DISABLED_KEYWORD);
                    }
                    else
                    {
                        originalKeywords.DisableKeyword(EMISSION_DISABLED_KEYWORD);
                    }

                    if (info.OriginalEmissionEnabled)
                    {
                        originalKeywords.EnableKeyword(EMISSION_ENABLED_KEYWORD);
                    }
                    else
                    {
                        originalKeywords.DisableKeyword(EMISSION_ENABLED_KEYWORD);
                    }

                    continue;
                }

                info.EmissionMultiplier = multiplier;
                info.EmissionAddition = info.OriginalEmissionAddition * (1f - multiplier);

                var mat = info.MaterialCache;
                mat.DisableKeyword(EMISSION_DISABLED_KEYWORD);
                mat.EnableKeyword(EMISSION_ENABLED_KEYWORD);
            }
        }

        /// <summary>
        /// Resets EmissionAddition to 0 for all colored materials that
        /// originally had a non-zero addition. Used for open HOPO notes where
        /// the prefab's EmissionAddition of 1 washes the note color to white.
        /// </summary>
        public void ResetEmissionAddition()
        {
            ResetEmissionAddition(_coloredMaterialCache);
            ResetEmissionAddition(_coloredMaterialNoStarPowerCache);
        }

        private static void ResetEmissionAddition(MaterialInfo[] cache)
        {
            for (int i = 0; i < cache.Length; i++)
            {
                if (cache[i].OriginalEmissionAddition != 0f)
                {
                    cache[i].EmissionAddition = 0f;
                }
            }
        }

        public void SetActive(bool a)
        {
            using var timing = TargetedPerformance.MeasureWithContext(TargetedOperation.NoteGroupSetActive,
                TargetedPerformance.Enabled && _themeNote != null ? (int)_themeNote.NoteType : 0);
            gameObject.SetActive(a);
        }

        /// <summary>
        /// This method is only called <b>once</b> when the note prefab is being created
        /// for this theme.
        /// </summary>
        public static NoteGroup CreateNoteGroupFromTheme(Transform parent, GameObject themeModel)
        {
            var noteObj = new GameObject("Note Group");
            var noteTransform = noteObj.transform;

            noteTransform.parent = parent;
            noteTransform.localPosition = Vector3.zero;

            var noteGroup = noteObj.AddComponent<NoteGroup>();
            noteGroup.SetModelFromTheme(themeModel);

            return noteGroup;
        }

        private void SetModelFromTheme(GameObject model)
        {
            // Copy the model
            var copy = Instantiate(model, transform);
            copy.transform.localPosition = Vector3.zero;

            // Set new information
            var themeNote = copy.GetComponent<ThemeNote>();
            _themeNote = themeNote;
        }
    }
}
