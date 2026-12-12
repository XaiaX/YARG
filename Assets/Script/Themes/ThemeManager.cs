using System.Collections.Generic;
using UnityEngine;
using YARG.Core;
using YARG.Core.Logging;
using YARG.Gameplay.Visuals;
using YARG.Settings.Customization;

namespace YARG.Themes
{
    // pattern: Imperative Shell
    public class ThemeManager : MonoSingleton<ThemeManager>
    {
        public const string NOTE_PREFAB_NAME = "note";

        public const string FRET_PREFAB_NAME = "fret";
        public const string KICK_FRET_PREFAB_NAME = "kickFret";

        public const string WHITE_KEY_PREFAB_NAME = "whiteKey";
        public const string BLACK_KEY_PREFAB_NAME = "blackKey";

        private readonly Dictionary<ThemePreset, ThemeContainer> _themeContainers = new();
        private ThemeContainer _defaultTheme;

        private void Start()
        {
            // Populate all of the default themes
            foreach (var defaultPreset in ThemePreset.Defaults)
            {
                _themeContainers.Add(defaultPreset, defaultPreset.CreateThemeContainer());
            }

            // Register custom themes
            var customContainer = CustomContentManager.ThemePresets;
            if (customContainer != null)
            {
                foreach (var preset in customContainer.CustomPresets)
                {
                    if (!_themeContainers.ContainsKey(preset))
                    {
                        var container = preset.CreateThemeContainer();
                        if (container != null)
                        {
                            _themeContainers.Add(preset, container);
                        }
                    }
                }
            }

            _defaultTheme = _themeContainers[ThemePreset.Default];
        }

        public GameObject CreateNotePrefabFromTheme(ThemePreset preset, VisualStyle style,
            GameObject noModelPrefab, string cacheVariant = "")
            => CreateNotePrefab(preset, style, noModelPrefab, cacheVariant, false);

        internal GameObject CreateEliteNotePrefab(ThemePreset preset, GameObject noModelPrefab, bool useVolumeCymbals,
            EliteFlatFlamStyle flatFlamStyle = EliteFlatFlamStyle.Classic)
            => CreateNotePrefab(preset, VisualStyle.EliteDrums, noModelPrefab, "NativeElite", useVolumeCymbals, flatFlamStyle);

        internal bool ApplyCenterBandFlatFlams(ThemeContainer container, EliteFlatFlamStyle style,
            Dictionary<ThemeNoteType, GameObject> regular, Dictionary<ThemeNoteType, GameObject> starPower)
        {
            if (style == EliteFlatFlamStyle.Classic || container != _defaultTheme) return false;
            var neutral = EliteCenterBandModels.Get(ThemeNoteType.EliteFlatFlam, style);
            var ghost = EliteCenterBandModels.Get(ThemeNoteType.EliteFlatFlamGhost, style);
            var accent = EliteCenterBandModels.Get(ThemeNoteType.EliteFlatFlamAccent, style);
            if (neutral == null || ghost == null || accent == null) return false;
            Assign(ThemeNoteType.EliteFlatFlam, neutral);
            Assign(ThemeNoteType.EliteFlatFlamGhost, ghost);
            Assign(ThemeNoteType.EliteFlatFlamAccent, accent);
            return true;

            void Assign(ThemeNoteType type, GameObject model)
            {
                regular[type] = model;
                starPower.Remove(type); // The same model receives SP colors through its material bindings.
            }
        }

        internal static EliteFlatFlamStyle FiestaFlatFlamStyle(EliteFlatFlamStyle style) =>
            style == EliteFlatFlamStyle.Classic ? EliteFlatFlamStyle.CenterBandWide : style;

        private GameObject CreateNotePrefab(ThemePreset preset, VisualStyle style, GameObject noModelPrefab,
            string cacheVariant, bool useVolumeCymbals, EliteFlatFlamStyle flatFlamStyle = EliteFlatFlamStyle.Classic)
        {
            // Get the theme container
            var container = GetThemeContainer(preset, style);
            if (container is null)
            {
                return null;
            }

            // Distinct typed native Elite notes must never share the legacy DrumNote pool prefab.
            var themeComp = container.GetThemeComponent();
            bool fiesta = preset == ThemePreset.FourteenNightFiesta && preset.SupportedStyles.Contains(style);
            bool realistic = preset == ThemePreset.Elite && preset.SupportedStyles.Contains(style);
            bool fiestaElite = fiesta && style == VisualStyle.EliteDrums;
            bool volumeCymbals = (preset.ForceVolumeCymbals || useVolumeCymbals) && themeComp.HasEliteVolumeCymbals;
            if (fiestaElite || (realistic && style == VisualStyle.EliteDrums)) flatFlamStyle = FiestaFlatFlamStyle(flatFlamStyle);
            else if (container != _defaultTheme) flatFlamStyle = EliteFlatFlamStyle.Classic;
            string flatVariant = flatFlamStyle == EliteFlatFlamStyle.Classic ? "" : flatFlamStyle.ToString();
            var prefabKey = (style, NOTE_PREFAB_NAME + cacheVariant + (volumeCymbals ? "VolumeCymbals" : "") + flatVariant);

            // Try to get and return a cached version, otherwise we'll have to create it
            var cached = container.PrefabCache.GetValueOrDefault(prefabKey);
            if (cached != null)
            {
                return cached;
            }

            // Duplicate the prefab
            var gameObject = Instantiate(noModelPrefab, transform);
            var prefabCreator = gameObject.GetComponent<IThemeNoteCreator>();

            // Get theme models
            var regular = themeComp.GetNoteModelsForVisualStyle(style, false);
            var starPower = themeComp.GetNoteModelsForVisualStyle(style, true);

            // Resolve optional Elite slots before default models are filled, so
            // older/custom themes retain their own cymbal appearance.
            (regular, starPower) = style switch
            {
                VisualStyle.EliteDrums => ThemeNoteModelFallbacks.ResolveEliteModels(regular, starPower),
                VisualStyle.FourLaneDrums or VisualStyle.FiveLaneDrums =>
                    ThemeNoteModelFallbacks.ResolveClassicDrumModels(regular, starPower),
                _ => ThemeNoteModelFallbacks.ResolveHiHatModels(regular, starPower)
            };

            // Fill in defaults for missing models
            var defaultComp = _defaultTheme.GetThemeComponent();
            foreach (var (type, prefab) in defaultComp.GetNoteModelsForVisualStyle(style, false))
            {
                if (!regular.ContainsKey(type) && System.Array.IndexOf(ThemeNoteModelFallbacks.EliteFusedFlamTypes, type) < 0)
                {
                    YargLogger.LogFormatDebug(
                        "Theme `{0}` does not have model for note type `{1}`. Falling back to the default theme.",
                        preset.Name, type
                    );
                    regular.Add(type, prefab);
                }
            }

            foreach (var (type, prefab) in defaultComp.GetNoteModelsForVisualStyle(style, true))
            {
                if (!starPower.ContainsKey(type) &&
                    System.Array.IndexOf(ThemeNoteModelFallbacks.EliteFusedFlamTypes, type) < 0)
                {
                    YargLogger.LogFormatDebug(
                        "Theme `{0}` does not have SP model for note type `{1}`. Falling back to the default theme.",
                        preset.Name, type
                    );
                    starPower.Add(type, prefab);
                }
            }

            // Set the models
            if (volumeCymbals && (!realistic || style is VisualStyle.EliteDrums or VisualStyle.FourLaneDrums or VisualStyle.FiveLaneDrums))
                themeComp.ApplyEliteVolumeCymbals(regular, starPower);
            if (realistic) EliteThemeModels.Apply(style, flatFlamStyle, regular, starPower);
            else if (fiesta && style is (VisualStyle.FiveFretGuitar or VisualStyle.FiveLaneKeys))
                FiestaStringModels.Apply(regular, starPower);
            else if (fiesta)
            {
                FiestaPadModels.Apply(regular, starPower, style);
                FiestaKickModels.Apply(regular, starPower, style);
                FiestaCymbalModels.Apply(regular, starPower, style);
            }
            if (fiestaElite) FiestaPadFlamModels.Apply(flatFlamStyle, regular, starPower);
            if (prefabCreator is EliteDrumsNoteElement elite)
            {
                elite.UsesCurrentCymbalFamily = volumeCymbals;
                elite.HasCenterBandFlatFlams = realistic || fiestaElite || ApplyCenterBandFlatFlams(container, flatFlamStyle, regular, starPower);
            }
            prefabCreator.SetThemeModels(regular, starPower);
            if (realistic && volumeCymbals && style is (VisualStyle.EliteDrums or VisualStyle.FourLaneDrums or VisualStyle.FiveLaneDrums))
            {
                EliteThemeModels.FitCymbalWidths(gameObject);
                EliteShellPalette.ApplyCymbalRims(gameObject);
            }
            if (fiesta || realistic) FiestaNoteAppearance.Apply(gameObject, realistic && style is not (VisualStyle.FiveFretGuitar or VisualStyle.FiveLaneKeys));

            // Disable and return
            gameObject.SetActive(false);
            container.PrefabCache[prefabKey] = gameObject;
            return gameObject;
        }

        public GameObject CreateFretPrefabFromTheme(ThemePreset preset, VisualStyle style,
            string name = FRET_PREFAB_NAME)
        {
            return CreatePrefabFromTheme<ThemeFret, Fret>(preset, style, name);
        }

        public GameObject CreateKickFretPrefabFromTheme(ThemePreset preset, VisualStyle style)
        {
            return CreatePrefabFromTheme<ThemeKickFret, KickFret>(preset, style, KICK_FRET_PREFAB_NAME);
        }

        public GameObject CreatePrefabFromTheme<TTheme, TBind>(ThemePreset preset, VisualStyle style, string name)
            where TBind : MonoBehaviour, IThemeBindable<TTheme>
        {
            // Get the theme container
            var container = GetThemeContainer(preset, style);
            if (container is null)
            {
                return null;
            }

            var prefabKey = (style, name);

            // Try to get and return a cached version, otherwise we'll have to create it
            var cached = container.PrefabCache.GetValueOrDefault(prefabKey);
            if (cached != null)
            {
                return cached;
            }

            // Duplicate the prefab
            var prefab = container.GetThemeComponent().GetModelForVisualStyle(style, name);
            if (prefab == null)
            {
                YargLogger.LogFormatDebug(
                    "Theme `{0}` does not have model for prefab `{1}`. Falling back to the default theme.",
                    preset.Name, item2: name
                );
                prefab = _defaultTheme.GetThemeComponent().GetModelForVisualStyle(style, name);
            }
            var gameObject = Instantiate(prefab, transform);

            // Set info
            var bindComp = gameObject.AddComponent<TBind>();
            bindComp.ThemeBind = gameObject.GetComponent<TTheme>();

            // Disable and return
            gameObject.SetActive(false);
            container.PrefabCache[prefabKey] = gameObject;
            return gameObject;
        }

        public ThemeContainer GetThemeContainer(ThemePreset preset, VisualStyle style)
        {
            // Check if the theme supports the game mode
            if (!preset.SupportedStyles.Contains(style) &&
                !(style == VisualStyle.EliteDrums && preset.SupportedStyles.Contains(VisualStyle.FiveLaneDrums)))
            {
                YargLogger.LogFormatInfo("Theme `{0}` does not support `{1}`. Falling back to the default theme.",
                    preset.Name, style);
                preset = ThemePreset.Default;
            }

            // Get the theme container
            var container = _themeContainers.GetValueOrDefault(preset);
            if (container is null)
            {
                YargLogger.LogFormatWarning("Could not find theme with ID `{0}`!", preset.Id);
                return null;
            }

            return container;
        }
    }

    public enum VisualStyle
    {
        FiveFretGuitar,
        SixFretGuitar,

        FourLaneDrums,
        FiveLaneDrums,

        FiveLaneKeys,
        ProKeys,

        // Append new values to preserve serialized theme style IDs.
        EliteDrums
    }
}
