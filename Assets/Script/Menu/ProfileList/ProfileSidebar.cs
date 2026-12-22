// pattern: Imperative Shell
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using YARG.Assets.Script.Helpers;
using YARG.Core;
using YARG.Core.Game;
using YARG.Core.Engine.Drums;
using YARG.Input.Bindings;
using YARG.Gameplay.Visuals;
using YARG.Settings;
using YARG.Menu.Navigation;
using YARG.Helpers.Extensions;
using YARG.Localization;
using YARG.Menu.Data;
using YARG.Menu.Filters;
using YARG.Menu.Persistent;
using YARG.Menu.ProfileInfo;
using YARG.Player;
using YARG.Scores;
using YARG.Settings.Customization;
using YARG.Themes;

namespace YARG.Menu.ProfileList
{
    // This will be cleaned up when we add the new profile overview screen

    public class ProfileSidebar : MonoBehaviour
    {
        private const string NUMBER_FORMAT = "0.0###";

        private static readonly GameMode[] _gameModes =
        {
            GameMode.FiveFretGuitar,
            GameMode.SixFretGuitar,
            GameMode.EliteDrums,
            GameMode.FourLaneDrums,
            GameMode.FiveLaneDrums,
            GameMode.Vocals,
            GameMode.PartyVocals,
            GameMode.ProKeys
        };

        private static readonly StarPowerActivationType[] _starPowerActivationTypes =
        {
            StarPowerActivationType.RightmostNote,
            StarPowerActivationType.AllNotes,
        };

        private static readonly DrumFlamLayout[] _flamLayouts =
        {
            DrumFlamLayout.V,
            DrumFlamLayout.Bucket,
            DrumFlamLayout.Parallel,
        };

        private static readonly OpenLaneDisplayType[] _openLaneDisplayTypes =
        {
            OpenLaneDisplayType.Never,
            OpenLaneDisplayType.IfChartContainsOpens,
            OpenLaneDisplayType.Always,
        };

        [SerializeField]
        private GameObject _contents;
        [SerializeField]
        private TextMeshProUGUI _profileName;
        [SerializeField]
        private TMP_InputField _nameInput;
        [SerializeField]
        private Image _profilePicture;
        [SerializeField]
        private Button[] _profileActionButtons;

        [Space]
        [SerializeField]
        private GameObject _sidebarContent;
        [SerializeField]
        private TMP_Dropdown _gameModeDropdown;
        [SerializeField]
        private TMP_InputField _noteSpeedField;
        [SerializeField]
        private TMP_InputField _highwayLengthField;
        [SerializeField]
        private TMP_InputField _inputCalibrationField;
        [SerializeField]
        private Toggle _leftyFlipToggle;
        [SerializeField]
        private Toggle _rangeDisabledToggle;
        [SerializeField]
        private TMP_Dropdown _openLaneDisplayTypeDropdown;
        [SerializeField]
        private Toggle _useCymbalModelsToggle;
        private Toggle _volumeCymbalsToggle;
        private TMP_Dropdown _openHatGlowDropdown;
        private TMP_Dropdown _openHatPulseCadenceDropdown;
        [SerializeField]
        private TMP_Dropdown _starPowerActivationTypeDropdown;
        [SerializeField]
        private TMP_Dropdown _flamLayoutDropdown;
        [SerializeField]
        private Slider _fretWidthSliderPrefab;
        private (Slider Slider, TMP_Text Label) _fretWidthLimit;
        private (Slider Slider, TMP_Text Label) _inactiveFretWeight;
        [SerializeField]
        private TMP_Dropdown _engineDropdown;
        [SerializeField]
        private TMP_Dropdown _themeDropdown;
        [SerializeField]
        private TMP_Dropdown _colorProfileDropdown;
        [SerializeField]
        private TMP_Dropdown _eliteLayoutDropdown;
        [SerializeField]
        private Button _eliteLayoutConfigureButton;

        [SerializeField] private Button _midiTestButton;
        [SerializeField]
        private TMP_Dropdown _cameraPresetDropdown;
        [SerializeField]
        private TMP_Dropdown _highwayPresetDropdown;
        [SerializeField]
        private TMP_Dropdown _rockMeterPresetDropdown;

        [Space]
        [SerializeField]
        private GameObject _nameContainer;
        [SerializeField]
        private GameObject _editNameContainer;

        [Space]
        [SerializeField]
        private ProfileListMenu _profileListMenu;

        [Space]
        [SerializeField]
        private Sprite _profileGenericSprite;
        [SerializeField]
        private Sprite _profileBotSprite;

        private RectTransform _microphoneSetupRow;
        private Button _microphoneSetupButton;
        private RuntimeNavigatable _microphoneSetupNavigation;
        private MicrophoneSetup _microphoneSetup;
        internal ProfileView MicrophoneSetupOwner => _microphoneSetupNavigation != null &&
            _microphoneSetupNavigation.NavigationGroup?.SelectedBehaviour == _microphoneSetupNavigation ? _profileView : null;

        private ProfileView _profileView;
        private YargProfile _profile;
        private System.Action _saveProfilesAction = () => PlayerContainer.SaveProfiles();

        private readonly List<GameMode> _gameModesByIndex = new();
        private readonly List<OpenLaneDisplayType> _openLaneDisplayTypesByIndex = new();
        private readonly List<StarPowerActivationType> _starPowerActivationTypesByIndex = new();

        private List<Guid> _enginePresetsByIndex;
        private List<Guid> _colorProfilesByIndex;
        private List<Guid> _cameraPresetsByIndex;
        private List<Guid> _themesByIndex;
        private List<Guid> _highwayPresetsByIndex;
        private List<Guid> _rockmeterPresetsByIndex;

        private void Awake()
        {
            _eliteLayoutConfigureButton?.onClick.AddListener(OpenEliteDrumsLayoutConfigurationMenu);
            _midiTestButton?.onClick.AddListener(OpenMidiTestMenu);
            EnsureMicrophoneSetupEntry();

            // Setup dropdown items
            _gameModeDropdown.options.Clear();
            foreach (var gameMode in _gameModes)
            {
                _gameModesByIndex.Add(gameMode);

                // Create the dropdown option
                _gameModeDropdown.options.Add(new(gameMode.ToLocalizedName()));
            }
        }

        private void OnEnable()
        {
            // These things can change, so do it every time it's enabled.

            PopulateDropdownOptions();
        }

        private void PopulateDropdownOptions()
        {
            // Setup preset dropdowns
            _enginePresetsByIndex =
                CustomContentManager.EnginePresets.AddOptionsToDropdown(_engineDropdown)
                    .Select(i => i.Id).ToList();
            _themesByIndex =
                CustomContentManager.ThemePresets.AddOptionsToDropdown(_themeDropdown)
                    .Select(i => i.Id).ToList();
            _colorProfilesByIndex =
                CustomContentManager.ColorProfiles.AddOptionsToDropdown(_colorProfileDropdown)
                    .Select(i => i.Id).ToList();
            _cameraPresetsByIndex =
                CustomContentManager.CameraSettings.AddOptionsToDropdown(_cameraPresetDropdown)
                    .Select(i => i.Id).ToList();
            _highwayPresetsByIndex =
                CustomContentManager.HighwayPresets.AddOptionsToDropdown(_highwayPresetDropdown)
                    .Select(i => i.Id).ToList();
            _rockmeterPresetsByIndex =
                CustomContentManager.RockMeterPresets.AddOptionsToDropdown(_rockMeterPresetDropdown)
                    .Select(i => i.Id).ToList();

            // Set drum star power activation type
            _starPowerActivationTypeDropdown.options.Clear();
            foreach (var starPowerActivationType in _starPowerActivationTypes)
            {
                _starPowerActivationTypesByIndex.Add(starPowerActivationType);
                _starPowerActivationTypeDropdown.options.Add(new(starPowerActivationType.ToLocalizedName()));
            }

            _openLaneDisplayTypeDropdown.options.Clear();
            foreach (var openLaneDisplayType in _openLaneDisplayTypes)
            {
                _openLaneDisplayTypesByIndex.Add(openLaneDisplayType);
                _openLaneDisplayTypeDropdown.options.Add(new(openLaneDisplayType.ToLocalizedName()));
            }
        }

        private void RemoveUnusedDropdownOptions(YargProfile profile)
        {
            // TODO: Refactor presets so that this doesn't have to be so tightly coupled to the preset implementation
            //  We could use reflection to figure out what each alternate default changes and only show ones that
            //  change something relevant to the profile's game mode

            // Solo Taps only changes FiveFretGuitar
            if (profile.GameMode is not GameMode.FiveFretGuitar)
            {
                RemoveDropdownOption(_engineDropdown, _enginePresetsByIndex, EnginePreset.SoloTaps.Id);
            }

            // Casual only changes FiveFretGuitar, SixFretGuitar, and Vocals
            if (profile.GameMode is not (GameMode.FiveFretGuitar or GameMode.Vocals or GameMode.PartyVocals or GameMode.SixFretGuitar))
            {
                RemoveDropdownOption(_engineDropdown, _enginePresetsByIndex, EnginePreset.Casual.Id);
            }

            // Pro keys isn't changed by anything, apparently
            if (profile.GameMode is GameMode.ProKeys)
            {
                // We will have necessarily already removed SoloTaps and Casual, so removing Precision removes all but Default
                RemoveDropdownOption(_engineDropdown, _enginePresetsByIndex, EnginePreset.Precision.Id);
            }
        }

        private void RemoveDropdownOption(TMP_Dropdown dropdown, List<Guid> presetsByIndex, Guid guid)
        {
            for (int i = presetsByIndex.Count - 1; i >= 0; i--)
            {
                if (presetsByIndex[i] == guid)
                {
                    dropdown.options.RemoveAt(i);
                    presetsByIndex.RemoveAt(i);
                    break;
                }
            }
        }

        public void UpdateSidebar(YargProfile profile, ProfileView profileView)
        {
            _microphoneSetup?.Close();
            EnsureMicrophoneSetupEntry();
            _profile = profile;
            if (_eliteLayoutDropdown != null)
            {
                var profileListMenu = _profileListMenu != null
                    ? _profileListMenu
                    : GetComponentInParent<ProfileListMenu>(true);
                profileListMenu?.RefreshEliteLayoutDropdown(_eliteLayoutDropdown, profile);
            }
            _profileView = profileView;

            if (!PlayerContainer.IsProfileTaken(_profile))
            {
                HideContents();
                UpdateMicrophoneSetupEntry(false);
                return;
            }

            PopulateDropdownOptions();
            RemoveUnusedDropdownOptions(profile);

            _contents.SetActive(true);

            // Display the profile's options
            _profileName.text = _profile.Name;
            _gameModeDropdown.value = _gameModesByIndex.IndexOf(profile.GameMode);
            _starPowerActivationTypeDropdown.value = _starPowerActivationTypesByIndex
                .IndexOf(profile.StarPowerActivationType);
            _noteSpeedField.text = profile.NoteSpeed.ToString(NUMBER_FORMAT, CultureInfo.CurrentCulture);
            _highwayLengthField.text = profile.HighwayLength.ToString(NUMBER_FORMAT, CultureInfo.CurrentCulture);
            _inputCalibrationField.text = _profile.InputCalibrationMilliseconds.ToString();
            _leftyFlipToggle.isOn = profile.LeftyFlip;
            _rangeDisabledToggle.isOn = profile.RangeEnabled;
            _openLaneDisplayTypeDropdown.value = _openLaneDisplayTypesByIndex.IndexOf(profile.OpenLaneDisplayType);
            _useCymbalModelsToggle.isOn = profile.UseCymbalModels;
            RefreshFlamLayoutDropdown();

            // Update preset dropdowns
            _engineDropdown.SetValueWithoutNotify(
                _enginePresetsByIndex.IndexOf(profile.EnginePreset));
            _themeDropdown.SetValueWithoutNotify(
                _themesByIndex.IndexOf(profile.ThemePreset));
            _colorProfileDropdown.SetValueWithoutNotify(
                _colorProfilesByIndex.IndexOf(profile.ColorProfile));
            _cameraPresetDropdown.SetValueWithoutNotify(
                _cameraPresetsByIndex.IndexOf(profile.CameraPreset));
            _highwayPresetDropdown.SetValueWithoutNotify(
                _highwayPresetsByIndex.IndexOf(profile.HighwayPreset));
            _openLaneDisplayTypeDropdown.SetValueWithoutNotify(
                _openLaneDisplayTypesByIndex.IndexOf(profile.OpenLaneDisplayType));
            _starPowerActivationTypeDropdown.SetValueWithoutNotify(
                _starPowerActivationTypesByIndex.IndexOf(profile.StarPowerActivationType));
            _rockMeterPresetDropdown.SetValueWithoutNotify(
                _rockmeterPresetsByIndex.IndexOf(profile.RockMeterPreset));

            // Not all game modes support all engine presets.
            // If the current engine doesn't exist for the selected instrument, the above _engineDropdown
            // will be silently set to index 0, but the engine itself will not have been set, so we need
            // to explicitly set it.
            ChangeEngine();

            // Show the proper name container (hide the editing version)
            _nameContainer.SetActive(true);
            _editNameContainer.SetActive(false);

            // Display the proper profile picture
            _profilePicture.sprite = profile.IsBot ? _profileBotSprite : _profileGenericSprite;

            // Enable/disable the edit profile button
            bool interactable = !_profile.IsBot && PlayerContainer.IsProfileTaken(_profile);
            foreach (var button in _profileActionButtons)
            {
                button.interactable = interactable;
            }

            EnableSettingsForGameMode();
            UpdateMicrophoneSetupEntry(true);
        }

        private void EnsureMicrophoneSetupEntry()
        {
            if (_microphoneSetupRow != null || _midiTestButton == null) return;
            _microphoneSetup = GetComponent<MicrophoneSetup>() ?? gameObject.AddComponent<MicrophoneSetup>();
            var row = Instantiate(_midiTestButton.transform.parent.gameObject, _sidebarContent.transform);
            row.name = "Microphone Setup";
            _microphoneSetupRow = (RectTransform) row.transform;
            var label = row.transform.Find("Option Name").GetComponent<TextMeshProUGUI>();
            SetConfigurationLabel(label, "Menu.ProfileList.MicrophoneConfiguration");
            _microphoneSetupButton = row.GetComponentInChildren<Button>(true);
            _microphoneSetupButton.onClick = new Button.ButtonClickedEvent();
            _microphoneSetupButton.onClick.AddListener(OpenMicrophoneSetup);
            // This authored button's caption is a sibling of its hit target.
            var text = row.transform.Find("Configure").GetComponent<TextMeshProUGUI>();
            SetConfigurationLabel(text, "Menu.Common.Configure");
            _microphoneSetupNavigation = row.AddComponent<RuntimeNavigatable>();
            _microphoneSetupNavigation.ConfirmCallback = OpenMicrophoneSetup;
            var normalColor = label.color;
            _microphoneSetupNavigation.SelectionVisual = selected => label.color = selected
                ? RuntimeNavigatable.SelectedTextColor : normalColor;
            row.SetActive(false);
        }

        private static void SetConfigurationLabel(TextMeshProUGUI label, string key)
        {
            // The MIDI row's localization component may not have received Awake
            // yet. Change its key as well as its text before activating the clone.
            var localization = label.GetComponent<LocalizeText>();
            if (localization != null) localization.SetLocalizationKey(key);
            else label.text = Localize.Key(key);
        }

        private void UpdateMicrophoneSetupEntry(bool joined)
        {
            if (_microphoneSetupRow == null) return;
            bool visible = joined && MicrophoneSetup.CanConfigure(_profile);
            _microphoneSetupRow.SetParent(_sidebarContent.transform, false);
            _microphoneSetupRow.SetSiblingIndex(1);
            _microphoneSetupRow.sizeDelta = new Vector2(0f, 94f);
            _microphoneSetupButton.interactable = visible;
            _microphoneSetupRow.gameObject.SetActive(visible);
            var group = visible && _profileView != null ? _profileView.NavigationGroup : null;
            if (_microphoneSetupNavigation.NavigationGroup != group)
            {
                bool focused = MicrophoneSetupOwner != null;
                _microphoneSetupNavigation.NavigationGroup?.RemoveNavigatable(_microphoneSetupNavigation);
                group?.AddNavigatable(_microphoneSetupNavigation);
                if (focused && group == null) _profileView?.NavigationGroup?.Select(_profileView);
            }
        }

        public void FocusMicrophoneSetup()
        {
            if (_microphoneSetupRow != null && _microphoneSetupRow.gameObject.activeInHierarchy)
                _profileView?.NavigationGroup?.Select(_microphoneSetupNavigation, SelectionOrigin.Navigation);
        }

        public void ReturnFromMicrophoneSetup()
        {
            var owner = MicrophoneSetupOwner;
            owner?.NavigationGroup?.Select(owner, SelectionOrigin.Navigation);
        }

        public void OpenMicrophoneSetup()
        {
            if (!MicrophoneSetup.CanConfigure(_profile) || !PlayerContainer.IsProfileTaken(_profile)) return;
            _profileView?.NavigationGroup?.Select(_profileView);
            _microphoneSetup.Show(BindingsContainer.GetBindingsForProfile(_profile), _profileView, _saveProfilesAction);
        }

        private void RefreshVolumeCymbalsToggle()
        {
            if (_volumeCymbalsToggle == null)
            {
                var template = _sidebarContent.transform.Find(ProfileSettingStrings.USE_CYMBAL_MODELS);
                var row = Instantiate(template, template.parent);
                row.name = ProfileSettingStrings.USE_VOLUME_CYMBALS;
                row.SetSiblingIndex(template.GetSiblingIndex() + 1);
                var label = row.Find("Option Name").GetComponent<TextMeshProUGUI>();
                SetConfigurationLabel(label, "Menu.ProfileList.ExperimentalCymbals");
                _volumeCymbalsToggle = row.GetComponentInChildren<Toggle>(true);
                // Replace the template's serialized callback before binding this row.
                _volumeCymbalsToggle.onValueChanged = new Toggle.ToggleEvent();
                _volumeCymbalsToggle.onValueChanged.AddListener(on =>
                {
                    _profile.UseVolumeCymbals = on;
                    UpdateOpenHatGlowAvailability();
                });
            }
            var theme = SelectedDrumTheme;
            _volumeCymbalsToggle.SetIsOnWithoutNotify(OffersVolumeCymbals(theme) && (theme.ForceVolumeCymbals || _profile.UseVolumeCymbals));
            _volumeCymbalsToggle.interactable = OffersVolumeCymbals(theme) && !theme.ForceVolumeCymbals;
        }

        private void RefreshOpenHatGlowDropdown()
        {
            if (_openHatGlowDropdown == null)
            {
                var template = _sidebarContent.transform.Find(ProfileSettingStrings.DRUM_FLAM_LAYOUT);
                var row = Instantiate(template, template.parent);
                row.name = ProfileSettingStrings.OPEN_HAT_GLOW;
                row.SetSiblingIndex(_sidebarContent.transform.Find(ProfileSettingStrings.USE_VOLUME_CYMBALS).GetSiblingIndex() + 1);
                SetConfigurationLabel(row.Find("Option Name").GetComponent<TextMeshProUGUI>(), "Menu.ProfileList.OpenHatGlow");
                _openHatGlowDropdown = row.GetComponentInChildren<TMP_Dropdown>(true);
                _openHatGlowDropdown.onValueChanged = new TMP_Dropdown.DropdownEvent();
                _openHatGlowDropdown.onValueChanged.AddListener(index =>
                {
                    _profile.OpenHatGlow = (DrumOpenHatGlow)index;
                    UpdateOpenHatGlowAvailability();
                });

                var cadenceRow = Instantiate(template, template.parent);
                cadenceRow.name = ProfileSettingStrings.OPEN_HAT_PULSE_CADENCE;
                cadenceRow.SetSiblingIndex(row.GetSiblingIndex() + 1);
                SetConfigurationLabel(cadenceRow.Find("Option Name").GetComponent<TextMeshProUGUI>(), "Menu.ProfileList.OpenHatPulseCadence");
                _openHatPulseCadenceDropdown = cadenceRow.GetComponentInChildren<TMP_Dropdown>(true);
                _openHatPulseCadenceDropdown.onValueChanged = new TMP_Dropdown.DropdownEvent();
                _openHatPulseCadenceDropdown.onValueChanged.AddListener(index =>
                    _profile.OpenHatPulseCadence = (DrumOpenHatPulseCadence)index);
            }
            _openHatGlowDropdown.ClearOptions();
            _openHatGlowDropdown.AddOptions(Enum.GetValues(typeof(DrumOpenHatGlow)).Cast<DrumOpenHatGlow>()
                .Select(mode => Localize.Key("Enum.DrumOpenHatGlow", mode)).ToList());
            _openHatGlowDropdown.SetValueWithoutNotify((int)_profile.OpenHatGlow);
            _openHatPulseCadenceDropdown.ClearOptions();
            _openHatPulseCadenceDropdown.AddOptions(Enum.GetValues(typeof(DrumOpenHatPulseCadence)).Cast<DrumOpenHatPulseCadence>()
                .Select(mode => Localize.Key("Enum.DrumOpenHatPulseCadence", mode)).ToList());
            _openHatPulseCadenceDropdown.SetValueWithoutNotify((int)_profile.OpenHatPulseCadence);
            UpdateOpenHatGlowAvailability();
        }

        private ThemePreset SelectedDrumTheme =>
            CustomContentManager.ThemePresets?.GetPresetById(_profile.ThemePreset) ?? ThemePreset.Default;

        private static bool OffersVolumeCymbals(ThemePreset theme) =>
            ThemeManager.Instance?.GetThemeContainer(theme, VisualStyle.EliteDrums)?.GetThemeComponent()?.HasEliteVolumeCymbals
            ?? (theme == ThemePreset.Default || theme == ThemePreset.FourteenNightFiesta || theme == ThemePreset.Elite);

        private void UpdateOpenHatGlowAvailability()
        {
            if (_openHatGlowDropdown == null) return;
            bool available = _profile.UseCymbalModels &&
                OffersVolumeCymbals(SelectedDrumTheme) && (_profile.UseVolumeCymbals || SelectedDrumTheme.ForceVolumeCymbals);
            _openHatGlowDropdown.interactable = available;
            _openHatPulseCadenceDropdown.interactable = available;
        }

        private void RefreshFretDotSettings()
        {
            bool elite = _profile.GameMode == GameMode.EliteDrums;
            if (!elite && _profile.GameMode is not (GameMode.FiveFretGuitar or GameMode.ProKeys)) return;
            if (!elite) ToggleRow(nameof(YargProfile.AlwaysShowFretDots), _profile.AlwaysShowFretDots == true, on => _profile.AlwaysShowFretDots = on);
            if (!elite) ToggleRow(nameof(YargProfile.ColoredFretDots), _profile.ColoredFretDots == true, on => _profile.ColoredFretDots = on);
            if (elite)
            {
                ToggleRow(nameof(YargProfile.HideHiHatSustains), _profile.HideHiHatSustains, on => _profile.HideHiHatSustains = on);
                ToggleRow(nameof(YargProfile.OneFretHiHatSustains), _profile.OneFretHiHatSustains, on => _profile.OneFretHiHatSustains = on);
                ChoiceRow(nameof(YargProfile.MarkerFrequency), (EliteMarkerFrequency[])Enum.GetValues(typeof(EliteMarkerFrequency)),
                    _profile.MarkerFrequency, n => Localize.Key("Enum.EliteMarkerFrequency", n), n => _profile.MarkerFrequency = n);
                ChoiceRow(nameof(YargProfile.EliteRows), new[] { EliteRowArrangement.Single, EliteRowArrangement.ThinBands, EliteRowArrangement.Triangles },
                    _profile.EliteRows, n => Localize.Key("Enum.EliteRowArrangement", n), n => _profile.EliteRows = n);
                ToggleRow(nameof(YargProfile.AnchorFrets), _profile.AnchorFrets, on => _profile.AnchorFrets = on);
                ToggleRow(nameof(YargProfile.CompactFlamGems), _profile.CompactFlamGems, on => _profile.CompactFlamGems = on);
                ToggleRow(nameof(YargProfile.FullRowHiHat), _profile.FullRowHiHat, on => _profile.FullRowHiHat = on);
                ToggleRow(nameof(YargProfile.CymbalsLeftOfDrums), _profile.CymbalsLeftOfDrums, on => _profile.CymbalsLeftOfDrums = on);
                ToggleRow(nameof(YargProfile.ReduceTriangleGems), _profile.ReduceTriangleGems, on => _profile.ReduceTriangleGems = on);
                ToggleRow(nameof(YargProfile.MoveThinBands), _profile.MoveThinBands, on => _profile.MoveThinBands = on);
                var recipes = ((EliteFretStudyCase[])Enum.GetValues(typeof(EliteFretStudyCase)))
                    .Where(recipe => recipe != EliteFretStudyCase.StaggeredRows).ToArray();
                ChoiceRow("ApplyHighwayRecipe", recipes, EliteFretStudyCase.Profile,
                    recipe => recipe == EliteFretStudyCase.Profile ? Localize.Key("Menu.ProfileList.ChooseLayoutRecipe") :
                        Localize.Key("Settings.Setting.EliteFretStudy.Dropdown", recipe) +
                        (recipe == SettingsManager.Settings.EliteFretStudy.Value ? Localize.Key("Menu.ProfileList.PreviousLabSelection") : ""),
                    recipe =>
                    {
                        EliteHighwayStudy.ApplyRecipe(_profile, recipe);
                        RefreshFretDotSettings();
                    });
                ToggleRow(nameof(YargProfile.ConnectSequentialOpenHats), _profile.ConnectSequentialOpenHats,
                    on => _profile.ConnectSequentialOpenHats = on);
                ToggleRow(nameof(YargProfile.UseSplashColorForPedalLanes), _profile.UseSplashColorForPedalLanes, on => _profile.UseSplashColorForPedalLanes = on);
                ToggleRow(nameof(YargProfile.ShowStompLeadIns), _profile.ShowStompLeadIns, on => _profile.ShowStompLeadIns = on);
                ToggleRow(nameof(YargProfile.RoundedHiHatRings), SelectedDrumTheme.ForceRoundedHiHatRings || _profile.RoundedHiHatRings, on => _profile.RoundedHiHatRings = on);
                ChoiceRow(nameof(YargProfile.StandingHiHatRings), new[] { false, true }, _profile.StandingHiHatRings,
                    standing => Localize.Key(standing ? "Menu.ProfileList.StandingRings" : "Menu.ProfileList.TravelingRings"),
                    standing => _profile.StandingHiHatRings = standing);
                ChoiceRow(nameof(YargProfile.HiHatWaveSubdivision), new[] { 32, 16, 8, 4, 2 }, _profile.HiHatWaveSubdivision,
                    n => $"1/{n}", n => _profile.HiHatWaveSubdivision = n);
                ChoiceRow(nameof(YargProfile.MarkExpandingFrets), new[] { 0, 1 }, _profile.MarkExpandingFrets != false ? 0 : 1,
                    n => Localize.Key(n == 0 ? "Menu.ProfileList.ExpandingFretCenters" : "Menu.ProfileList.AllFretBoundaries"),
                    n => _profile.MarkExpandingFrets = n == 0);
                ToggleRow(nameof(YargProfile.DynamicMarkerSize), _profile.DynamicMarkerSize, on => _profile.DynamicMarkerSize = on);
                ToggleRow(nameof(YargProfile.DynamicFretWidths), _profile.DynamicFretWidths, on => _profile.DynamicFretWidths = on);
                ChoiceRow(nameof(YargProfile.FretActivityMode), (EliteFretActivityMode[])Enum.GetValues(typeof(EliteFretActivityMode)),
                    _profile.FretActivityMode, mode => Localize.Key("Enum.EliteFretActivityMode", mode),
                    mode =>
                    {
                        _profile.FretActivityMode = mode;
                        RefreshFretWidthSliders();
                    });
                if (_fretWidthLimit.Slider == null)
                {
                    var maxWidth = CreateRow(nameof(YargProfile.MaxDynamicFretScale), ProfileSettingStrings.DRUM_FLAM_LAYOUT);
                    _fretWidthLimit = CreateFretWidthSlider(maxWidth,
                        YargProfile.MIN_ACTIVITY_FRET_SCALE * FRET_SCALE_STEPS_PER_UNIT,
                        YargProfile.MAX_ACTIVITY_FRET_SCALE * FRET_SCALE_STEPS_PER_UNIT + 1);
                    _fretWidthLimit.Slider.onValueChanged.AddListener(step =>
                    {
                        _profile.MaxDynamicFretScale = step == _fretWidthLimit.Slider.maxValue ? 0f : step / FRET_SCALE_STEPS_PER_UNIT;
                        RefreshFretWidthSliders();
                    });

                    var idleWeight = CreateRow(nameof(YargProfile.InactiveFretWeight), ProfileSettingStrings.DRUM_FLAM_LAYOUT);
                    _inactiveFretWeight = CreateFretWidthSlider(idleWeight,
                        YargProfile.MIN_INACTIVE_FRET_WEIGHT * IDLE_WEIGHT_STEPS_PER_UNIT,
                        YargProfile.DEFAULT_INACTIVE_FRET_WEIGHT * IDLE_WEIGHT_STEPS_PER_UNIT);
                    _inactiveFretWeight.Slider.onValueChanged.AddListener(step =>
                    {
                        _profile.InactiveFretWeight = step / IDLE_WEIGHT_STEPS_PER_UNIT;
                        RefreshFretWidthSliders();
                    });
                }
                RefreshFretWidthSliders();
                ToggleRow(nameof(YargProfile.ExpandFretsForFlams), _profile.ExpandFretsForFlams, on => _profile.ExpandFretsForFlams = on);
                ChoiceRow(nameof(YargProfile.RapidAlternationThreshold), (EliteRapidAlternation[])Enum.GetValues(typeof(EliteRapidAlternation)),
                    _profile.RapidAlternationThreshold, mode => Localize.Key("Enum.EliteRapidAlternation", mode),
                    mode => _profile.RapidAlternationThreshold = mode);
                ToggleRow(nameof(YargProfile.AutomaticFretColors), _profile.AutomaticFretColors, on => _profile.AutomaticFretColors = on);
                ChoiceRow(nameof(YargProfile.FretGradient), new[] { 0, 1, 2 }, (int)_profile.FretGradient,
                    n => Localize.Key("Menu.ProfileList.FretGradient" + (EliteFretGradient)n),
                    n => _profile.FretGradient = (EliteFretGradient)n);
            }
            ChoiceRow(nameof(YargProfile.FretDotSubdivision), new[] { 8, 16, 32, 64, 128 }, _profile.FretDotSubdivision ?? 32,
                n => $"1/{n}", n => _profile.FretDotSubdivision = n);
            ChoiceRow(nameof(YargProfile.DiamondFretDots), new[] { 0, 1 }, _profile.DiamondFretDots ? 1 : 0,
                n => Localize.Key(n == 0 ? "Menu.ProfileList.RoundDots" : "Menu.ProfileList.DiamondDots"),
                n => _profile.DiamondFretDots = n == 1);
            ChoiceRow(nameof(YargProfile.FretDotSizePercent), new[] { 25, 50, 75, 100, 125, 150, 175, 200 },
                _profile.FretDotSizePercent, n => $"{n}%", n => _profile.FretDotSizePercent = n);

            var large = _sidebarContent.transform.Find(nameof(YargProfile.FretDotSizePercent));
            SetConfigurationLabel(large.Find("Option Name").GetComponent<TextMeshProUGUI>(),
                elite ? "Menu.ProfileList.LargeFretDot" : "Menu.ProfileList.FretDotSizePercent");
            if (elite)
            {
                // Quarter-percent units preserve sizes migrated from the old relative control.
                int small = Mathf.RoundToInt(_profile.SmallFretDotPercent * 4);
                var sizes = new[] { 0, 100, 200, 300, 400, 500, 600, 700, 800, small }.Distinct().OrderBy(n => n).ToArray();
                ChoiceRow(nameof(YargProfile.SmallFretDotPercent), sizes, small,
                    n => n == 0 ? Localize.Key("Menu.ProfileList.SmallDotNone") : $"{n / 4f:0.##}%", n => _profile.SmallFretDotPercent = n / 4f);
                var smallRow = _sidebarContent.transform.Find(nameof(YargProfile.SmallFretDotPercent));
                var placement = _sidebarContent.transform.Find(nameof(YargProfile.MarkExpandingFrets));
                var dynamicSize = _sidebarContent.transform.Find(nameof(YargProfile.DynamicMarkerSize));
                placement.SetAsLastSibling();
                dynamicSize.SetAsLastSibling();
                large.SetAsLastSibling();
                smallRow.SetAsLastSibling();
            }

            void ToggleRow(string key, bool value, Action<bool> save)
            {
                var row = _sidebarContent.transform.Find(key);
                Toggle toggle;
                if (row == null)
                {
                    toggle = CreateRow(key, ProfileSettingStrings.USE_CYMBAL_MODELS).GetComponentInChildren<Toggle>(true);
                    toggle.onValueChanged = new Toggle.ToggleEvent();
                    toggle.onValueChanged.AddListener(on => save(on));
                }
                else toggle = row.GetComponentInChildren<Toggle>(true);
                toggle.SetIsOnWithoutNotify(value);
            }

        }

        private Transform CreateRow(string key, string template)
        {
            var row = Instantiate(_sidebarContent.transform.Find(template), _sidebarContent.transform);
            row.name = key;
            SetConfigurationLabel(row.Find("Option Name").GetComponent<TextMeshProUGUI>(), "Menu.ProfileList." + key);
            return row;
        }

        private void ChoiceRow<T>(string key, T[] choices, T value, Func<T, string> label, Action<T> save)
        {
            var row = _sidebarContent.transform.Find(key);
            TMP_Dropdown dropdown;
            if (row == null)
            {
                dropdown = CreateRow(key, ProfileSettingStrings.DRUM_FLAM_LAYOUT).GetComponentInChildren<TMP_Dropdown>(true);
            }
            else dropdown = row.GetComponentInChildren<TMP_Dropdown>(true);
            dropdown.onValueChanged = new TMP_Dropdown.DropdownEvent();
            dropdown.ClearOptions();
            dropdown.AddOptions(choices.Select(label).ToList());
            dropdown.SetValueWithoutNotify(Array.IndexOf(choices, value));
            dropdown.onValueChanged.AddListener(i => save(choices[i]));
        }

        private const int FRET_SCALE_STEPS_PER_UNIT = 20;

        private const int IDLE_WEIGHT_STEPS_PER_UNIT = 100;

        private (Slider Slider, TMP_Text Label) CreateFretWidthSlider(Transform row, float minStep, float maxStep)
        {
            var template = row.GetComponentInChildren<TMP_Dropdown>(true);
            var label = Instantiate(template.captionText, row, false);
            template.gameObject.SetActive(false);
            var valueRect = label.rectTransform;
            valueRect.anchorMin = new Vector2(.73f, .04f);
            valueRect.anchorMax = new Vector2(.98f, .50f);
            valueRect.offsetMin = valueRect.offsetMax = Vector2.zero;
            label.alignment = TextAlignmentOptions.MidlineRight;
            label.raycastTarget = false;

            var slider = Instantiate(_fretWidthSliderPrefab, row, false);
            var rect = (RectTransform)slider.transform;
            rect.anchorMin = new Vector2(.04f, .27f);
            rect.anchorMax = new Vector2(.70f, .27f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(0f, 10f);
            slider.wholeNumbers = true;
            slider.minValue = minStep;
            slider.maxValue = maxStep;
            return (slider, label);
        }

        private void RefreshFretWidthSliders()
        {
            float limit = _profile.MaxDynamicFretScale;
            _fretWidthLimit.Slider.SetValueWithoutNotify(limit > 0 ? limit * FRET_SCALE_STEPS_PER_UNIT : _fretWidthLimit.Slider.maxValue);
            _fretWidthLimit.Label.text = limit > 0 ? $"{limit:0.00}×" : Localize.Key("Menu.ProfileList.UnlimitedFretWidth");
            float idle = _profile.InactiveFretWeight;
            _inactiveFretWeight.Slider.SetValueWithoutNotify(idle * IDLE_WEIGHT_STEPS_PER_UNIT);
            _inactiveFretWeight.Label.text = $"{idle:0.00}";
            bool enabled = _profile.FretActivityMode != EliteFretActivityMode.Off;
            _fretWidthLimit.Slider.interactable = enabled;
            _inactiveFretWeight.Slider.interactable = enabled;
        }

        private void InheritedCueRow<T>(string key, T? value, Action<T?> save) where T : struct, Enum
        {
            var options = ((T[])Enum.GetValues(typeof(T))).Select(option => (T?)option).Prepend(null).ToArray();
            ChoiceRow(key, options, value, option => option.HasValue
                ? Localize.Key("Enum." + typeof(T).Name, option.Value) : Localize.Key("Menu.ProfileList.RuleInherit"), save);
        }

        private void RefreshPedalJudging()
        {
            ChoiceRow(nameof(YargProfile.PedalMode), (ElitePedalMode[])Enum.GetValues(typeof(ElitePedalMode)),
                _profile.PedalMode, mode => mode.ToLocalizedName(), value => _profile.PedalMode = value);
            InheritedToggleRow(nameof(YargProfile.HiHatClosureForgiveness), _profile.HiHatClosureForgiveness,
                value => _profile.HiHatClosureForgiveness = value);
            var settings = SettingsManager.Settings;
            WindowRow(nameof(YargProfile.HiHatClosureWindowMs), _profile.HiHatClosureWindowMs,
                (int)(DrumsEngineParameters.DEFAULT_HI_HAT_CLOSURE_WINDOW * 1000), false,
                value => _profile.HiHatClosureWindowMs = value);
            WindowRow(nameof(YargProfile.HatClatterEarlyMs), _profile.HatClatterEarlyMs,
                settings?.EliteHatClatterEarlyMs.Value ?? DrumsEngineParameters.DEFAULT_CLATTER_EARLY_MS, true,
                value => _profile.HatClatterEarlyMs = value);
            WindowRow(nameof(YargProfile.HatClatterLateMs), _profile.HatClatterLateMs,
                settings?.EliteHatClatterLateMs.Value ?? DrumsEngineParameters.DEFAULT_CLATTER_LATE_MS, true,
                value => _profile.HatClatterLateMs = value);
            InheritedToggleRow(nameof(YargProfile.LenientHatArticulation), _profile.LenientHatArticulation,
                value => _profile.LenientHatArticulation = value);

            void WindowRow(string key, int? value, int fallback, bool allowZero, Action<int?> save)
            {
                var choices = Enumerable.Range(0, 21).Where(i => allowZero || i > 0)
                    .Select(i => (int?)(5 * i)).Prepend(null).ToArray();
                string label = Localize.Key(allowZero ? "Menu.ProfileList.RuleInherit" : "Menu.ProfileList.HatWindowDefault");
                ChoiceRow(key, choices, value, ms => ms.HasValue ? $"{ms.Value} ms" : $"{label} ({fallback} ms)", save);
            }
        }

        private void InheritedToggleRow(string key, bool? value, Action<bool?> save) =>
            ChoiceRow(key, new bool?[] { null, true, false }, value,
                choice => Localize.Key("Menu.ProfileList." + (choice switch
                {
                    true => "RuleEnabled",
                    false => "RuleDisabled",
                    _ => "RuleInherit"
                })), save);

        private void EnableSettingsForGameMode()
        {
            RefreshFretDotSettings();
            if (_profile.GameMode is GameMode.EliteDrums or GameMode.FourLaneDrums or GameMode.FiveLaneDrums)
                InheritedToggleRow(nameof(YargProfile.MissedGhostPreservesStreak), _profile.MissedGhostPreservesStreak,
                    value => _profile.MissedGhostPreservesStreak = value);
            if (_profile.GameMode == GameMode.EliteDrums)
            {
                bool fiesta = _profile.ThemePreset == ThemePreset.FourteenNightFiesta.Id || _profile.ThemePreset == ThemePreset.Elite.Id;
                InheritedCueRow(nameof(YargProfile.KickEdgeCue), _profile.KickEdgeCue, value => _profile.KickEdgeCue = value);
                InheritedCueRow(nameof(YargProfile.KickBeaterCue), _profile.KickBeaterCue, value => _profile.KickBeaterCue = value);
                InheritedToggleRow(nameof(YargProfile.KickWarningThroughMeasures), _profile.KickWarningThroughMeasures,
                    value => _profile.KickWarningThroughMeasures = value);
                InheritedToggleRow(nameof(YargProfile.KickWarningSparks), _profile.KickWarningSparks, value => _profile.KickWarningSparks = value);
                InheritedToggleRow(nameof(YargProfile.StaggerKickWarningSparks), _profile.StaggerKickWarningSparks,
                    value => _profile.StaggerKickWarningSparks = value);
                RefreshPedalJudging();
                var styles = fiesta ? new[] { EliteFlatFlamStyle.CenterBandWide, EliteFlatFlamStyle.CenterBandRegular }
                    : (EliteFlatFlamStyle[])Enum.GetValues(typeof(EliteFlatFlamStyle));
                ChoiceRow(nameof(YargProfile.FlatFlamStyle), styles, fiesta ? ThemeManager.FiestaFlatFlamStyle(_profile.FlatFlamStyle)
                    : _profile.FlatFlamStyle, style => Localize.Key("Enum.EliteFlatFlamStyle", style), style => _profile.FlatFlamStyle = style);
                var rows = _sidebarContent.transform;
                rows.Find(nameof(YargProfile.FlatFlamStyle)).SetSiblingIndex(rows.Find(ProfileSettingStrings.DRUM_FLAM_LAYOUT).GetSiblingIndex() + 1);
                RefreshVolumeCymbalsToggle();
                RefreshOpenHatGlowDropdown();
            }

            // The passed dictionary is empty because we don't currently have any conditionalized profile settings (we used to, but they've all been
            // superseded by the highway ordering interface). You can still populate this dictionary to conditionalize certain settings behind certain
            // values of other settings ("hide setting X if setting Y has value Z", etc.).
            var possibleSettings = _profile.GameMode.PossibleProfileSettings(new());

            for (var i = 0; i < _sidebarContent.transform.childCount; i++)
            {
                // Disable if the child's gameObject.name is not found in possibleSettings
                var child = _sidebarContent.transform.GetChild(i);

#nullable enable
                (string setting, string? overrideText)? settingInfo = null;
#nullable disable

                foreach (var possibleSetting in possibleSettings)
                {
                    if (possibleSetting.setting == child.gameObject.name)
                    {
                        settingInfo = possibleSetting;
                        break;
                    }
                }

                if (settingInfo is null || (_profile.GameMode == GameMode.EliteDrums &&
                    HighwayConfiguration.EliteDrumsLayoutMenu.IsMoreSetting(child.name)))
                {
                    child.gameObject.SetActive(false);
                }
                else
                {
                    child.gameObject.SetActive(true);
                    if (settingInfo.Value.overrideText is not null)
                    {
                        child.gameObject.transform.Find("Option Name").GetComponent<TextMeshProUGUI>().text = settingInfo.Value.overrideText;
                    }
                }
            }

            if (_midiTestButton != null)
            {
                bool visible = CanUseMidiTest();
                _midiTestButton.interactable = visible;
                _midiTestButton.transform.parent.gameObject.SetActive(visible);
            }
        }

        public void HideContents()
        {
            _microphoneSetup?.Close();
            if (_microphoneSetupRow != null) _microphoneSetupRow.gameObject.SetActive(false);
            _contents.SetActive(false);
        }

        public void SetNameEditMode(bool editing)
        {
            _nameContainer.SetActive(!editing);
            _editNameContainer.SetActive(editing);

            if (editing)
            {
                _nameInput.text = _profile.Name;
                _nameInput.Select();
            }
            else
            {
                // Set the name. Make sure to record the name change in the scores.
                _profile.Name = _nameInput.text;
                ScoreContainer.RecordPlayerInfo(_profile.Id, _profile.Name);

                // Update the UI
                _profileName.text = _profile.Name;
                _profileView.UpdateDisplay(_profile);
            }
        }

        public void SetSaveProfilesAction(System.Action saveProfilesAction)
        {
            _saveProfilesAction = saveProfilesAction ?? (() => PlayerContainer.SaveProfiles());
        }

        public void OpenMidiTestMenu()
        {
            if (!CanUseMidiTest()) return;
            var canvas = GetComponentInParent<Canvas>();
            var menu = canvas != null
                ? MenuManager.Instance.ShowMenu(MenuManager.Menu.MidiTest, canvas.rootCanvas.transform)
                : MenuManager.Instance.ShowMenu(MenuManager.Menu.MidiTest);
            menu.GetComponent<YARG.Menu.MidiTest.MidiTestMenu>().Initialize(_profile);
        }

        private bool CanUseMidiTest() => _profile != null && !_profile.IsBot &&
            (_profile.GameMode is GameMode.EliteDrums or GameMode.FourLaneDrums or GameMode.FiveLaneDrums) &&
            PlayerContainer.IsProfileTaken(_profile);

        public void OpenEliteDrumsLayoutConfigurationMenu()
        {
            if (_profile == null || _profile.GameMode != GameMode.EliteDrums)
                return;

            var profile = _profile;
            var layout = CustomContentManager.EliteDrumsLayouts.GetUsablePresetById(profile.EliteDrumsLayout)
                ?? EliteDrumsLayoutPreset.Compact;
            // The sidebar always lives under a Canvas in the running game. When a host
            // has none (isolated editor fixtures), fall back to the manager's own
            // canvas resolution instead of failing.
            var profileCanvas = GetComponentInParent<Canvas>();
            var menu = profileCanvas != null
                ? MenuManager.Instance.ShowMenu(MenuManager.Menu.EliteDrumsLayout,
                    profileCanvas.rootCanvas.transform)
                : MenuManager.Instance.ShowMenu(MenuManager.Menu.EliteDrumsLayout);
            var editor = menu.GetComponent<YARG.Menu.HighwayConfiguration.EliteDrumsLayoutMenu>();
            bool IsCurrentProfile() => PlayerContainer.Profiles.Contains(profile) && ReferenceEquals(_profile, profile);
            EliteDrumsLayoutPreset SaveLayout(EliteDrumsLayoutPreset draft)
            {
                if (!IsCurrentProfile())
                    return null;

                return CustomContentManager.EliteDrumsLayouts.CommitPreset(draft);
            }

            bool SaveColorProfile(ColorProfile colorProfile)
            {
                if (!IsCurrentProfile())
                    return false;

                if (profile.ColorProfile != colorProfile.Id)
                {
                    profile.ColorProfile = colorProfile.Id;
                    _saveProfilesAction();
                }

                return true;
            }

            bool SaveLeftyFlip(bool leftyFlip)
            {
                if (!IsCurrentProfile())
                    return false;

                if (profile.LeftyFlip != leftyFlip)
                {
                    profile.LeftyFlip = leftyFlip;
                    _saveProfilesAction();
                }

                _leftyFlipToggle.SetIsOnWithoutNotify(leftyFlip);
                return true;
            }

            editor.InitializeForProfileWithCommit(layout,
                CustomContentManager.ColorProfiles.GetPresetById(profile.ColorProfile),
                profile.LeftyFlip, SaveLayout, () => MenuManager.Instance.PopMenu(), IsCurrentProfile,
                acceptedLayout =>
                {
                    if (!IsCurrentProfile() || acceptedLayout == null ||
                        !EliteDrumsLayoutValidator.Validate(acceptedLayout).IsRuntimeSupported)
                        return false;

                    if (profile.EliteDrumsLayout != acceptedLayout.Id)
                    {
                        profile.EliteDrumsLayout = acceptedLayout.Id;
                        _saveProfilesAction();
                    }

                    RefreshEliteLayoutDropdown();
                    return true;
                }, SaveColorProfile, SaveLeftyFlip, profile.FlamLayout, profile.KeepOriginalCymbalColors,
                profile.UseVolumeCymbals, profile.OpenHatGlow, profile.OpenHatPulseCadence, profile.AutomaticFretColors, profile.FretGradient, profile.FlatFlamStyle,
                () => editor.ConnectMoreSettings(profile, _sidebarContent.transform, _saveProfilesAction, theme =>
                {
                    if (!IsCurrentProfile()) return;
                    profile.ThemePreset = theme.Id;
                    _themeDropdown.SetValueWithoutNotify(_themesByIndex.IndexOf(theme.Id));
                    EnableSettingsForGameMode();
                    _saveProfilesAction();
                }),
                CustomContentManager.ThemePresets.GetPresetById(profile.ThemePreset));
        }

        private void RefreshEliteLayoutDropdown()
        {
            if (_eliteLayoutDropdown == null || _profileListMenu == null || _profile == null)
                return;

            _profileListMenu.RefreshEliteLayoutDropdown(_eliteLayoutDropdown, _profile);
        }

        public void EditProfile()
        {
            // Only allow profile editing if it's taken
            if (!PlayerContainer.IsProfileTaken(_profile))
            {
                return;
            }

            var menu = MenuManager.Instance.PushMenu(MenuManager.Menu.ProfileInfo, false);

            menu.GetComponent<ProfileInfoMenu>().CurrentProfile = _profile;
            menu.gameObject.SetActive(true);
        }

        public void AddDevice()
        {
            _profileView.PromptAddDevice().Forget();
        }

        public void RemoveDevice()
        {
            _profileView.PromptRemoveDevice().Forget();
        }

        internal static void ApplyGameModeSelection(YargProfile profile, GameMode gameMode)
        {
            profile.GameMode = gameMode;
            profile.InitializeLiveMidiDrumModifiers();

            // Native Elite is the initial preference; a playable fallback is resolved per song.
            // Other modes retain their existing first-instrument default.
            profile.CurrentInstrument = gameMode == GameMode.EliteDrums
                ? Instrument.EliteDrums
                : gameMode.PossibleInstruments()[0];
            profile.PreferredInstrument = profile.CurrentInstrument;
            profile.EliteDrumsDownchartTarget = null;
        }

        public void ChangeGameMode()
        {
            ApplyGameModeSelection(_profile, _gameModesByIndex[_gameModeDropdown.value]);

            _profileView.UpdateDisplay(_profile);
            FiltersMenu.ResetIntensityFiltersForProfile(_profile);
            // Update sidebar when game mode changes so the correct settings are displayed
            UpdateSidebar(_profile, _profileView);
        }

        public void ChangeNoteSpeed()
        {
            if (float.TryParse(_noteSpeedField.text, out var speed))
            {
                _profile.NoteSpeed = Mathf.Clamp(speed, 0f, 100f);
            }

            // Always format it after
            _noteSpeedField.text = _profile.NoteSpeed.ToString(NUMBER_FORMAT, CultureInfo.CurrentCulture);
        }

        public void ChangeHighwayLength()
        {
            if (float.TryParse(_highwayLengthField.text, out var speed))
            {
                _profile.HighwayLength = Mathf.Clamp(speed, 0.001f, 10f);
            }

            // Always format it after
            _highwayLengthField.text = _profile.HighwayLength.ToString(NUMBER_FORMAT, CultureInfo.CurrentCulture);
        }

        public void ChangeInputCalibration()
        {
            if (long.TryParse(_inputCalibrationField.text, out long calibration))
            {
                _profile.InputCalibrationMilliseconds = calibration;
            }

            // Always format it after
            _inputCalibrationField.text = _profile.InputCalibrationMilliseconds.ToString();
        }

        public void ChangeLeftyFlip()
        {
            _profile.LeftyFlip = _leftyFlipToggle.isOn;
        }

        public void ChangeRangeDisabled()
        {
            _profile.RangeEnabled = _rangeDisabledToggle.isOn;
        }

        public void ChangeUseCymbalModels()
        {
            _profile.UseCymbalModels = _useCymbalModelsToggle.isOn;
            UpdateOpenHatGlowAvailability();
        }

        public void ChangeEngine()
        {
            _profile.EnginePreset = _enginePresetsByIndex[_engineDropdown.value];
        }

        public void ChangeOpenLaneDisplayType()
        {
            _profile.OpenLaneDisplayType = _openLaneDisplayTypesByIndex[_openLaneDisplayTypeDropdown.value];
        }

        public void ChangeStarPowerActivationType()
        {
            _profile.StarPowerActivationType = _starPowerActivationTypesByIndex[_starPowerActivationTypeDropdown.value];
        }

        private void RefreshFlamLayoutDropdown()
        {
            if (_profile == null || _flamLayoutDropdown == null) return;
            _flamLayoutDropdown.ClearOptions();
            _flamLayoutDropdown.AddOptions(_flamLayouts
                .Select(layout => Localize.Key("Enum.DrumFlamLayout", layout)).ToList());
            // Selecting a profile must not run the previous dropdown callback or
            // mark its stored preference as edited merely by displaying it.
            _flamLayoutDropdown.SetValueWithoutNotify(Math.Max(0,
                Array.IndexOf(_flamLayouts, _profile.FlamLayout)));
        }

        public void ChangeFlamLayout()
        {
            if (_profile == null || _flamLayoutDropdown == null || _profile.GameMode is not
                (GameMode.EliteDrums or GameMode.FourLaneDrums or GameMode.FiveLaneDrums)) return;
            int index = _flamLayoutDropdown.value;
            if ((uint)index >= _flamLayouts.Length) return;
            _profile.FlamLayout = _flamLayouts[index];
        }

        public void ChangeTheme()
        {
            var themeGuid = _themesByIndex[_themeDropdown.value];

            // Skip if there are no changes
            if (themeGuid == _profile.ThemePreset) return;

            _profile.ThemePreset = themeGuid;
            if (_profile.GameMode == GameMode.EliteDrums) EnableSettingsForGameMode();

            var themePreset = CustomContentManager.ThemePresets.GetPresetById(themeGuid);

            bool hasPresets = false;
            var presets = string.Empty;

            // Check camera presets
            if (CustomContentManager.CameraSettings
                .TryGetPresetById(themePreset.PreferredCameraPreset, out var cameraPreset))
            {
                hasPresets = true;
                presets += $"<color=yellow>Camera Preset: {cameraPreset.Name}</color>\n";
            }

            // Check color profiles
            if (CustomContentManager.ColorProfiles
                .TryGetPresetById(themePreset.PreferredColorProfile, out var colorProfile))
            {
                hasPresets = true;
                presets += $"<color=yellow>Color Profile: {colorProfile.Name}</color>\n";
            }

            // Skip if there are no preferred presets
            if (!hasPresets) return;

            // Ask user if they'd like to apply the preferred presets
            var dialog = DialogManager.Instance.ShowMessage("Apply Recommended Presets?",
                "This theme has recommended presets. These presets will make the theme look as intended. " +
                "Would you like to apply them?\n\n" + presets.Trim());
            dialog.ClearButtons();

            // Add buttons

            dialog.AddDialogButton("Menu.Common.DontApply", MenuData.Colors.CancelButton,
                () => DialogManager.Instance.ClearDialog());

            dialog.AddDialogButton("Menu.Common.Apply", MenuData.Colors.ConfirmButton, () =>
            {
                ApplyRecommendedPresets(cameraPreset?.Id, colorProfile?.Id);
                UpdateSidebar(_profile, _profileView);
                DialogManager.Instance.SubmitAndClearDialog();
            });
        }

        private void ApplyRecommendedPresets(Guid? cameraPresetId, Guid? colorProfileId)
        {
            _profile.CameraPreset = cameraPresetId ?? CameraPreset.Default.Id;
            _profile.ColorProfile = colorProfileId ?? ColorProfile.Default.Id;
            _cameraPresetDropdown.SetValueWithoutNotify(_cameraPresetsByIndex.IndexOf(_profile.CameraPreset));
            _colorProfileDropdown.SetValueWithoutNotify(_colorProfilesByIndex.IndexOf(_profile.ColorProfile));
        }

        public void ChangeColorProfile()
        {
            _profile.ColorProfile = _colorProfilesByIndex[_colorProfileDropdown.value];
        }

        public void ChangeCameraPreset()
        {
            _profile.CameraPreset = _cameraPresetsByIndex[_cameraPresetDropdown.value];
        }

        public void ChangeHighwayPreset()
        {
            _profile.HighwayPreset = _highwayPresetsByIndex[_highwayPresetDropdown.value];
        }

        public void ChangeRockMeterPreset()
        {
            _profile.RockMeterPreset = _rockmeterPresetsByIndex[_rockMeterPresetDropdown.value];
        }
    }
}
