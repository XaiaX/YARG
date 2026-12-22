using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using YARG.Assets.Script.Helpers;
using YARG.Core.Game;
using YARG.Localization;
using YARG.Menu.Navigation;

namespace YARG.Menu.HighwayConfiguration
{
    public sealed partial class EliteDrumsLayoutMenu
    {
        private static readonly (string title, string[] settings)[] MoreGroups =
        {
            ("GemSettings", new[] { nameof(YargProfile.FlatFlamStyle),
                ProfileSettingStrings.USE_VOLUME_CYMBALS, ProfileSettingStrings.OPEN_HAT_GLOW,
                ProfileSettingStrings.OPEN_HAT_PULSE_CADENCE }),
            ("HatSustainSettings", new[] { nameof(YargProfile.HideHiHatSustains), nameof(YargProfile.OneFretHiHatSustains),
                nameof(YargProfile.ConnectSequentialOpenHats),
                nameof(YargProfile.ShowStompLeadIns), nameof(YargProfile.RoundedHiHatRings),
                nameof(YargProfile.StandingHiHatRings), nameof(YargProfile.HiHatWaveSubdivision) }),
            ("RowSettings", new[] { "ApplyHighwayRecipe", nameof(YargProfile.EliteRows),
                nameof(YargProfile.FullRowHiHat), nameof(YargProfile.CymbalsLeftOfDrums),
                nameof(YargProfile.ReduceTriangleGems), nameof(YargProfile.AnchorFrets), nameof(YargProfile.MoveThinBands), nameof(YargProfile.CompactFlamGems) }),
            ("FretSizingSettings", new[] { nameof(YargProfile.DynamicFretWidths), nameof(YargProfile.FretActivityMode),
                nameof(YargProfile.MaxDynamicFretScale), nameof(YargProfile.InactiveFretWeight),
                nameof(YargProfile.ExpandFretsForFlams), nameof(YargProfile.RapidAlternationThreshold) }),
            ("FretColorSettings", new[] { nameof(YargProfile.AutomaticFretColors), nameof(YargProfile.FretGradient),
                nameof(YargProfile.UseSplashColorForPedalLanes) }),
            ("PedalJudgingSettings", new[] { nameof(YargProfile.PedalMode), nameof(YargProfile.HiHatClosureForgiveness),
                nameof(YargProfile.HiHatClosureWindowMs), nameof(YargProfile.HatClatterEarlyMs), nameof(YargProfile.HatClatterLateMs), nameof(YargProfile.LenientHatArticulation) }),
            ("KickGuideSettings", new[] { nameof(YargProfile.KickEdgeCue), nameof(YargProfile.KickBeaterCue),
                nameof(YargProfile.KickWarningThroughMeasures), nameof(YargProfile.KickWarningSparks), nameof(YargProfile.StaggerKickWarningSparks) }),
            ("MarkerSettings", new[] { nameof(YargProfile.MarkerFrequency), nameof(YargProfile.MarkExpandingFrets),
                nameof(YargProfile.DynamicMarkerSize), nameof(YargProfile.FretDotSubdivision),
                nameof(YargProfile.DiamondFretDots), nameof(YargProfile.FretDotSizePercent), nameof(YargProfile.SmallFretDotPercent) })
        };

        private Button _moreButton;
        private Transform _profileRows;
        private YargProfile _moreProfile;
        private Action _saveMore, _refreshPage;
        private Action<YARG.Themes.ThemePreset> _saveProfileTheme;
        private bool _moreChanged;
        private RectTransform _moreBackdrop, _morePage;
        private NavigationGroup _moreNavigation;
        private bool MoreSettingsOpen => _moreBackdrop != null;

        internal static bool IsMoreSetting(string name) => MoreGroups.Any(group => group.settings.Contains(name));

        internal void ConnectMoreSettings(YargProfile profile, Transform rows, Action save, Action<YARG.Themes.ThemePreset> saveTheme = null)
        {
            _profileRows = rows;
            _moreProfile = profile;
            _saveMore = save;
            _saveProfileTheme = saveTheme;
            var widths = (RectTransform)_sizingButton.transform.parent.parent;
            if (_moreButton == null)
            {
                var rect = SizingRect("More Settings", transform, widths.anchorMin, widths.anchorMax);
                rect.sizeDelta = widths.sizeDelta;
                _moreButton = SizingButton(rect, Localize.Key("Menu.EliteLayout.MoreSettings"));
                Register(_navigation, _moreButton, OpenMoreSettings);
            }
            var more = (RectTransform)_moreButton.transform.parent.parent;
            widths.anchorMax = new Vector2(.816f, widths.anchorMax.y);
            more.anchorMin = new Vector2(.821f, widths.anchorMin.y);
            more.gameObject.SetActive(true);
        }

        private void DisconnectMoreSettings()
        {
            CloseMoreSettings(false);
            if (_moreButton != null)
            {
                _moreButton.transform.parent.parent.gameObject.SetActive(false);
                var widths = (RectTransform)_sizingButton.transform.parent.parent;
                widths.anchorMax = new Vector2(.96f, widths.anchorMax.y);
            }
            _profileRows = null;
            _moreProfile = null;
            _saveMore = null;
            _saveProfileTheme = null;
        }

        private void OpenMoreSettings()
        {
            if (!BackgroundInputAllowed || _profileRows == null || _profileContextIsCurrent?.Invoke() != true) return;
            _moreBackdrop = SizingRect("More settings popup", transform, Vector2.zero, Vector2.one);
            _moreBackdrop.gameObject.AddComponent<CanvasGroup>().ignoreParentGroups = true;
            _backgroundWasInteractable = _backgroundInputGroup.interactable;
            _backgroundInputGroup.interactable = false;
            _moreBackdrop.gameObject.AddComponent<Image>().color = _popupBackdropButton.image.color;
            var dismiss = _moreBackdrop.gameObject.AddComponent<Button>();
            dismiss.transition = Selectable.Transition.None;
            dismiss.onClick.AddListener(() => CloseMoreSettings());
            _moreNavigation = _moreBackdrop.gameObject.AddComponent<NavigationGroup>();
            _moreNavigation.PushNavGroupToStack();
            ShowMorePage(0);
        }

        private void ShowMorePage(int index)
        {
            _moreNavigation.ClearNavigatables();
            if (_morePage != null)
            {
                _morePage.gameObject.SetActive(false);
                Destroy(_morePage.gameObject);
            }
            _refreshPage = null;
            _morePage = SizingRect("Settings page", _moreBackdrop, new Vector2(.13f,.08f), new Vector2(.87f,.92f));
            _morePage.gameObject.AddComponent<Image>().color = Color.clear;
            _morePage.gameObject.AddComponent<Button>().transition = Selectable.Transition.None;
            _popupLayout.CopyFrameTo(_morePage, Localize.Key("Menu.EliteLayout.MoreSettings"));
            int columns = (MoreGroups.Length + 1) / 2;
            float tabWidth = .92f / columns;
            for (int i = 0; i < MoreGroups.Length; i++)
            {
                int page = i;
                float x = .04f + i % columns * tabWidth;
                float y = .78f - (i / columns) * .084f;
                AddMoreButton(MoreGroups[i].title, x, y, x + tabWidth - .009f, y + .073f,
                    Localize.Key("Menu.EliteLayout." + MoreGroups[i].title), () => ShowMorePage(page));
            }
            var rows = MoreGroups[index].settings.Select(key => _profileRows.Find(key))
                .Where(row => row != null).ToArray();
            float pitch = Mathf.Min(.08f, .475f / Mathf.Max(1, rows.Length - 1));
            float halfHeight = Mathf.Min(.033f, pitch * .44f);
            for (int i = 0; i < rows.Length; i++)
                AddMoreControl(rows[i], .642f - pitch * i, halfHeight);
            var hint = SizingLabel(_morePage, "", .055f, .025f, .69f, .12f);
            hint.enableAutoSizing = true;
            hint.fontSizeMax = 22f;
            hint.fontSizeMin = 14f;
            _refreshPage += () => hint.text = PageHint(MoreGroups[index].title);
            AddMoreButton("Close", .72f, .035f, .952f, .11f, Localize.Key("Menu.Common.Close"), () => CloseMoreSettings());
            _refreshPage?.Invoke();
            _moreNavigation.SelectAt(index);
        }

        private void AddMoreButton(string name, float x0, float y0, float x1, float y1, string label, Action action)
        {
            var rect = SizingRect(name, _morePage, new Vector2(x0, y0), new Vector2(x1, y1));
            var button = SizingButton(rect, label);
            button.onClick.AddListener(() => action());
            _moreNavigation.AddNavigatable(RuntimeNavigatable.Attach(button.gameObject, action));
        }

        private void AddMoreControl(Transform source, float y, float halfHeight)
        {
            var title = source.Find("Option Name").GetComponent<TMP_Text>();
            title.GetComponent<LocalizeText>()?.UpdateText();
            var label = SizingLabel(_morePage, title.text, .055f, y-halfHeight, .55f, y+halfHeight);
            var slider = source.GetComponentInChildren<Slider>(true);
            var dropdown = source.GetComponentInChildren<TMP_Dropdown>(true);
            Selectable control;
            Action confirm = null;
            if (slider != null)
            {
                var display = Instantiate(_sizingSliderPrefab, _morePage, false);
                control = display;
                var rect = (RectTransform)display.transform;
                PositionRect(rect, new Vector2(.56f,y), new Vector2(.81f,y));
                rect.sizeDelta = new Vector2(0, 10);
                display.wholeNumbers = slider.wholeNumbers;
                display.minValue = slider.minValue;
                display.maxValue = slider.maxValue;
                display.SetValueWithoutNotify(slider.value);
                var caption = SizingLabel(_morePage, "", .82f, y-halfHeight, .95f, y+halfHeight);
                var originalCaption = source.GetComponentsInChildren<TMP_Text>(true).First(t => t.transform.parent == source && t != title);
                _refreshPage += () => { display.interactable = slider.interactable && MoreSettingApplies(source.name); display.SetValueWithoutNotify(slider.value); caption.text = originalCaption.text; };
                display.onValueChanged.AddListener(value => ChangeMore(() => slider.value = value));
            }
            else if (dropdown != null)
            {
                var display = Instantiate(dropdown, _morePage, false);
                control = display;
                PositionRect((RectTransform)display.transform, new Vector2(.55f,y-halfHeight), new Vector2(.95f,y+halfHeight));
                display.onValueChanged = new TMP_Dropdown.DropdownEvent();
                display.SetValueWithoutNotify(dropdown.value);
                display.onValueChanged.AddListener(value => ChangeMore(() => dropdown.value = value));
                confirm = () => { if (display.IsInteractable()) RuntimeNavigatable.OpenDropdownList(display); };
                _refreshPage += () => { display.interactable = dropdown.interactable && MoreSettingApplies(source.name); display.SetValueWithoutNotify(dropdown.value); };
            }
            else
            {
                var toggle = source.GetComponentInChildren<Toggle>(true);
                // The toggle's on-state graphic is a sibling in the authored widget.
                var widget = Instantiate((RectTransform)toggle.transform.parent, _morePage, false);
                widget.name = source.name;
                widget.pivot = new Vector2(1f, .5f);
                widget.anchorMin = widget.anchorMax = new Vector2(.95f, y);
                widget.sizeDelta = new Vector2(100f, 40f);
                widget.anchoredPosition = new Vector2(25f, 0f);
                var display = widget.GetComponentInChildren<Toggle>(true);
                control = display;
                display.onValueChanged = new Toggle.ToggleEvent();
                display.SetIsOnWithoutNotify(toggle.isOn);
                display.onValueChanged.AddListener(value => ChangeMore(() => toggle.isOn = value));
                confirm = () => { if (display.IsInteractable()) display.isOn = !display.isOn; };
                _refreshPage += () => { display.interactable = toggle.interactable && MoreSettingApplies(source.name); display.SetIsOnWithoutNotify(toggle.isOn); };
            }
            control.name = source.name;
            var navigation = RuntimeNavigatable.AttachTextHighlight(control.gameObject, confirm, label);
            _moreNavigation.AddNavigatable(navigation);
        }

        private YARG.Themes.ThemePreset ProfileThemeForSettings =>
            YARG.Settings.Customization.CustomContentManager.ThemePresets?.GetPresetById(_moreProfile.ThemePreset)
            ?? YARG.Themes.ThemePreset.Default;

        private bool UsesSingleRow => _moreProfile.EliteRows == EliteRowArrangement.Single;

        private EliteKickEdgeCue KickEdges => _moreProfile.KickEdgeCue ?? YARG.Settings.SettingsManager.Settings?.EliteKickEdges.Value ?? EliteKickEdgeCue.Rails;
        private EliteKickBeaterCue KickBeaters => _moreProfile.KickBeaterCue ?? YARG.Settings.SettingsManager.Settings?.EliteKickBeaters.Value ?? EliteKickBeaterCue.Off;

        private string PageHint(string page)
        {
            string key = page switch
            {
                "PedalJudgingSettings" => ForgivenessEnabled ? "HatWindowHint" : "HatWindowDisabledHint",
                "MarkerSettings" when !UsesSingleRow => "SplitMarkerHint",
                "MarkerSettings" when _moreProfile.MarkerFrequency == EliteMarkerFrequency.DuringExpansion &&
                    !_moreProfile.DynamicFretWidths && _moreProfile.FretActivityMode == EliteFretActivityMode.Off => "FixedMarkerHint",
                "HatSustainSettings" when _moreProfile.HideHiHatSustains => "HiddenSustainHint",
                "HatSustainSettings" when ProfileThemeForSettings.ForceRoundedHiHatRings => "RoundedSustainHint",
                "FretColorSettings" when !_moreProfile.AutomaticFretColors => "ManualFretColorHint",
                "KickGuideSettings" when KickEdges == EliteKickEdgeCue.Off && KickBeaters == EliteKickBeaterCue.Off => "KickGuideOffHint",
                _ => null
            };
            return key == null ? string.Empty : Localize.Key("Menu.EliteLayout." + key);
        }

        private bool ForgivenessEnabled => _moreProfile.HiHatClosureForgiveness ??
            YARG.Settings.SettingsManager.Settings?.EliteHiHatClosureForgiveness.Value ?? true;

        private bool MoreSettingApplies(string setting) => setting switch
        {
            nameof(YargProfile.HiHatClosureWindowMs) or nameof(YargProfile.HatClatterEarlyMs)
                or nameof(YargProfile.HatClatterLateMs) => ForgivenessEnabled,
            nameof(YargProfile.KickWarningThroughMeasures) => KickEdges != EliteKickEdgeCue.Off || KickBeaters != EliteKickBeaterCue.Off,
            nameof(YargProfile.KickWarningSparks) => KickEdges == EliteKickEdgeCue.Embers,
            nameof(YargProfile.StaggerKickWarningSparks) => KickEdges == EliteKickEdgeCue.Embers &&
                (_moreProfile.KickWarningSparks ?? YARG.Settings.SettingsManager.Settings?.ShowEliteKickSparks.Value ?? true),
            nameof(YargProfile.FullRowHiHat) => _moreProfile.EliteRows == EliteRowArrangement.ThinBands,
            nameof(YargProfile.ReduceTriangleGems) => _moreProfile.EliteRows == EliteRowArrangement.Triangles,
            nameof(YargProfile.CymbalsLeftOfDrums) => !UsesSingleRow,
            nameof(YargProfile.MoveThinBands) => !UsesSingleRow,
            nameof(YargProfile.AnchorFrets) or nameof(YargProfile.FretActivityMode) or nameof(YargProfile.MaxDynamicFretScale)
                or nameof(YargProfile.InactiveFretWeight) => UsesSingleRow,
            nameof(YargProfile.MarkerFrequency) => UsesSingleRow,
            nameof(YargProfile.SmallFretDotPercent) => UsesSingleRow && _moreProfile.MarkerFrequency == EliteMarkerFrequency.Always &&
                _moreProfile.MarkExpandingFrets != false,
            nameof(YargProfile.DynamicMarkerSize) or nameof(YargProfile.MarkExpandingFrets) or nameof(YargProfile.FretDotSubdivision)
                or nameof(YargProfile.DiamondFretDots) or nameof(YargProfile.FretDotSizePercent)
                => UsesSingleRow && _moreProfile.MarkerFrequency != EliteMarkerFrequency.Never,
            nameof(YargProfile.DynamicFretWidths) => UsesSingleRow || _moreProfile.MoveThinBands,
            nameof(YargProfile.FretGradient) => UsesSingleRow && _moreProfile.AutomaticFretColors,
            nameof(YargProfile.RapidAlternationThreshold) => UsesSingleRow && _moreProfile.DynamicFretWidths,
            nameof(YargProfile.ExpandFretsForFlams) => _moreProfile.DynamicFretWidths && (UsesSingleRow || _moreProfile.MoveThinBands),
            nameof(YargProfile.RoundedHiHatRings) => !_moreProfile.HideHiHatSustains && !ProfileThemeForSettings.ForceRoundedHiHatRings,
            nameof(YargProfile.OneFretHiHatSustains) or nameof(YargProfile.ShowStompLeadIns) or
            nameof(YargProfile.ConnectSequentialOpenHats) or nameof(YargProfile.HiHatWaveSubdivision) or nameof(YargProfile.StandingHiHatRings) => !_moreProfile.HideHiHatSustains,
            ProfileSettingStrings.USE_VOLUME_CYMBALS => _moreProfile.UseCymbalModels,
            _ => true
        };

        private void ChangeMore(Action apply)
        {
            if (_profileContextIsCurrent?.Invoke() != true) return;
            apply();
            _moreChanged = true;
            _refreshPage?.Invoke();
        }

        private void CloseMoreSettings(bool restoreFocus = true)
        {
            if (!MoreSettingsOpen) return;
            NavigationGroup.RemoveFromNavigationStack(_moreNavigation);
            _moreBackdrop.gameObject.SetActive(false);
            Destroy(_moreBackdrop.gameObject);
            _morePage = null;
            _moreBackdrop = null;
            _moreNavigation = null;
            _refreshPage = null;
            _backgroundInputGroup.interactable = _backgroundWasInteractable;
            _popupDismissedFrame = Time.frameCount;
            if (_moreChanged && _profileContextIsCurrent?.Invoke() == true)
            {
                _saveMore();
                _flatFlamStyle = _moreProfile.FlatFlamStyle;
                _flamLayout = _moreProfile.FlamLayout;
                _openHatGlow = _moreProfile.OpenHatGlow;
                _openHatPulseCadence = _moreProfile.OpenHatPulseCadence;
                _useVolumeCymbals = _moreProfile.UseVolumeCymbals;
                _automaticFretColors = _moreProfile.AutomaticFretColors;
                _fretGradient = _moreProfile.FretGradient;
                if (restoreFocus) Render();
            }
            _moreChanged = false;
            if (!restoreFocus) return;
            _moreButton.GetComponent<RuntimeNavigatable>().SetSelected(true, SelectionOrigin.Programmatically);
            EventSystem.current?.SetSelectedGameObject(_moreButton.gameObject);
        }
    }
}
