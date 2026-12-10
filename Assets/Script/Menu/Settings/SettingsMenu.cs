// pattern: Imperative Shell
using Unity.Profiling;
using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using YARG.Core.Input;
using YARG.Helpers;
using YARG.Helpers.Extensions;
using YARG.Localization;
using YARG.Menu.Dialogs;
using YARG.Menu.Persistent;
using YARG.Menu.Navigation;
using YARG.Menu.Settings.Visuals;
using YARG.Settings;
using YARG.Settings.Customization;
using YARG.Settings.Metadata;
using YARG.Themes;

namespace YARG.Menu.Settings
{
    [DefaultExecutionOrder(-10000)]
    public class SettingsMenu : MonoSingleton<SettingsMenu>
    {
        [SerializeField]
        private HeaderTabs _headerTabs;
        [SerializeField]
        private Transform _settingsContainer;
        [SerializeField]
        private NavigationGroup _settingsNavGroup;
        [SerializeField]
        private ScrollRect _scrollRect;

        [Space]
        [SerializeField]
        private GameObject _searchBarContainer;
        [SerializeField]
        private TMP_InputField _searchBar;
        [SerializeField]
        private TextMeshProUGUI _searchHeaderText;

        [Space]
        [SerializeField]
        private Transform _previewContainerWorld;
        [SerializeField]
        private Transform _previewContainerUI;

        /// <summary>
        /// Public access so tabs (e.g. PresetSubTab) can locate the preview
        /// sidebar and add controls to its header area.
        /// </summary>
        public Transform PreviewContainerUI => _previewContainerUI;

        [Space]
        [SerializeField]
        private TextMeshProUGUI _settingName;
        [SerializeField]
        private TextMeshProUGUI _settingDescription;

        public Tab CurrentTab { get; private set; }
        private ListDialog _settingsDialog;
        private MetadataTab _dialogTab;
        private Tab PreviewTab => _dialogTab ?? CurrentTab;
        public string SearchQuery => _searchBar.text;

        public event Action SettingChanged;

        private static bool _openOnNextMenuLoad;
        private static bool _skipMenuReactivationOnDisable;

        // Workaround to avoid errors when deactivating menu during startup
        private bool _ready;
        private bool _tabsInitialized;
        private string _pendingTabName;

        private bool _showAdvanced;

        private readonly List<(NavigatableBehaviour Control, string Key)> _refreshControls = new();

        private void CacheRefreshControls()
        {
            _refreshControls.Clear();
            var rows = new Dictionary<SettingsDirectory, string>();
            var occurrences = new Dictionary<string, int>();
            int folderIndex = 0;
            int sourceIndex = 0;
            foreach (var row in _settingsContainer.GetComponentsInChildren<SettingsDirectory>())
            {
                string key;
                if (folderIndex < SettingsManager.Settings.SongFolders.Count)
                {
                    string path = SettingsManager.Settings.SongFolders[folderIndex++] ?? string.Empty;
                    occurrences.TryGetValue(path, out int occurrence);
                    occurrences[path] = occurrence + 1;
                    key = $"folder:{path.Length}:{path}:{occurrence}";
                }
                else
                {
                    key = $"source:{sourceIndex++}";
                }
                rows.Add(row, key);
            }

            var duplicates = new Dictionary<string, int>();
            foreach (var control in _settingsContainer.GetComponentsInChildren<NavigatableBehaviour>())
            {
                if (control.NavigationGroup != _settingsNavGroup) continue;
                var directory = control.GetComponentInParent<SettingsDirectory>();
                var setting = control.GetComponent<BaseSettingVisual>();
                string key;
                if (directory != null && rows.TryGetValue(directory, out var rowKey))
                {
                    // The relative control path distinguishes browse/remove within the same row.
                    key = rowKey + ":" + RelativeControlPath(directory.transform, control.transform);
                }
                else if (setting != null)
                {
                    key = $"setting:{setting.IsPresetSetting}:{setting.UnlocalizedName}";
                }
                else if (control is SettingsButton button)
                {
                    key = "action:" + button.RefreshIdentity;
                }
                else
                {
                    key = control.GetType().FullName + ":" + control.name;
                }
                duplicates.TryGetValue(key, out int occurrence);
                duplicates[key] = occurrence + 1;
                _refreshControls.Add((control, key + ":" + occurrence));
            }
        }

        private static string RelativeControlPath(Transform row, Transform control)
        {
            string path = control.name;
            while (control.parent != null && control.parent != row)
            {
                control = control.parent;
                path = control.name + "/" + path;
            }
            return path;
        }

        public bool ShowAdvanced
        {
            get => SettingsManager.Settings?.ShowAdvancedSettings?.Value ?? _showAdvanced;
            private set
            {
                var setting = SettingsManager.Settings?.ShowAdvancedSettings;
                if (setting != null)
                {
                    setting.SetValueWithoutNotify(value);
                }
                else
                {
                    _showAdvanced = value;
                }
            }
        }

        public static void OpenOnNextMenuLoad()
        {
            _openOnNextMenuLoad = true;
        }

        public static bool ConsumeOpenOnNextMenuLoad()
        {
            if (!_openOnNextMenuLoad)
            {
                return false;
            }

            _openOnNextMenuLoad = false;
            return true;
        }

        public void PrepareForSceneTransition()
        {
            _skipMenuReactivationOnDisable = true;
            SceneManager.sceneLoaded -= HideAfterSceneTransition;
            SceneManager.sceneLoaded += HideAfterSceneTransition;
        }

        private void HideAfterSceneTransition(Scene scene, LoadSceneMode mode)
        {
            SceneManager.sceneLoaded -= HideAfterSceneTransition;
            gameObject.SetActive(false);
        }

        protected override void SingletonAwake()
        {
            // Settings menu defaults to active so that it will be initialized at startup
            gameObject.SetActive(false);

            _ready = true;
        }

        private void Start()
        {
            // Long setting names (e.g. preset activation-note colors) can exceed
            // the sidebar width; shrink-to-fit on one line instead of wrapping,
            // with an ellipsis as the last resort below the minimum size.
            // TODO: bake these five properties into the SettingsMenu prefab's
            // Setting Name TMP text and delete this block. They're set in code
            // only because prefab edits happen in the Unity runtime tree, not here.
            _settingName.textWrappingMode = TextWrappingModes.NoWrap;
            _settingName.overflowMode = TextOverflowModes.Ellipsis;
            _settingName.fontSizeMax = _settingName.fontSize;
            _settingName.fontSizeMin = 18f;
            _settingName.enableAutoSizing = true;

            var tabs = new List<HeaderTabs.TabInfo>();

            // Add the main tabs
            foreach (var tab in SettingsManager.DisplayedSettingsTabs)
            {
                // Load the tab sprite
                var sprite = Addressables.LoadAssetAsync<Sprite>($"TabIcons[{tab.Icon}]").WaitForCompletion();

                tabs.Add(new HeaderTabs.TabInfo
                {
                    Icon = sprite,
                    Id = tab.Name,
                    DisplayName = Localize.Key("Settings.Tab", tab.Name)
                });
            }

            _headerTabs.Tabs = tabs;
            _tabsInitialized = true;

            if (!string.IsNullOrEmpty(_pendingTabName))
            {
                var pending = _pendingTabName;
                _pendingTabName = null;
                SelectTabByName(pending);
            }
        }

        private void OnEnable()
        {
            if (!_ready)
            {
                return;
            }

            _showAdvanced = ShowAdvanced;

            _headerTabs.RefreshTabs();
            _headerTabs.TabChanged += OnTabChanged;

            _settingsNavGroup.SelectionChanged += OnSelectionChanged;

            // Set navigation scheme
            PushNavigationScheme();

            if (CurrentTab == null)
            {
                var tabId = !string.IsNullOrEmpty(_pendingTabName)
                    ? _pendingTabName
                    : _headerTabs.SelectedTabId;

                if (!string.IsNullOrEmpty(tabId))
                {
                    SelectTabByName(tabId);
                }
                else
                {
                    CurrentTab = SettingsManager.DisplayedSettingsTabs[0];
                    _searchBarContainer.SetActive(false);
                    Refresh();
                }
            }
        }

        private void OnTabChanged(string tab)
        {
            SelectTab(SettingsManager.GetTabByName(tab));
        }

        private void SelectTab(Tab tab)
        {
            CurrentTab?.OnTabExit();

            bool themeButtonChanged = (CurrentTab is PresetsTab) != (tab is PresetsTab);
            CurrentTab = tab;
            if (themeButtonChanged) RefreshNavigationScheme();
            Refresh();

            CurrentTab?.OnTabEnter();

            _searchBarContainer.SetActive(CurrentTab?.ShowSearchBar ?? false);
            _searchBar.text = string.Empty;
            OnSearchBarChanged();
        }

        public void SelectTabByName(string name)
        {
            if (!_tabsInitialized)
            {
                _pendingTabName = name;
                return;
            }

            if (name == ExperimentalTab.TAB_NAME)
            {
                if (_settingsDialog != null) return;
                _dialogTab = (MetadataTab) SettingsManager.GetTabByName(name);
                _settingsDialog = DialogManager.Instance.ShowList(Localize.Key("Settings.Tab", name));
                _settingsDialog.BuildSettings(_dialogTab, (RectTransform) _scrollRect.transform,
                    transform.Find("HeaderWithTabs/Button") as RectTransform, OnSelectionChanged, () =>
                {
                    _dialogTab.OnTabExit();
                    _dialogTab = null;
                    _settingsDialog = null;
                    OnSelectionChanged(_settingsNavGroup.SelectedBehaviour, SelectionOrigin.Programmatically);
                    RefreshPreview();
                });
                RefreshPreview();
                return;
            }
            _headerTabs.SelectTabById(name);

            // If the header tab does not exist, then force update to that tab
            if (_headerTabs.SelectedTabId is null)
            {
                SelectTab(SettingsManager.GetTabByName(name));
                return;
            }

            // Selecting the already-selected header tab does not fire TabChanged.
            // This matters when reopening settings after CurrentTab was cleared on close.
            if (CurrentTab?.Name != _headerTabs.SelectedTabId)
            {
                SelectTab(SettingsManager.GetTabByName(_headerTabs.SelectedTabId));
            }
        }

        public void SelectSettingByIndex(int index)
        {
            // Force it to be the navigation selection type so the scroll view properly updates
            if (_settingsDialog != null) _settingsDialog.SelectSetting(index);
            else _settingsNavGroup.SelectAt(index, SelectionOrigin.Navigation);
        }

        private void OnSelectionChanged(NavigatableBehaviour selected, SelectionOrigin selectionOrigin)
        {
            if (selected == null || CurrentTab == null)
            {
                _settingName.text = string.Empty;
                _settingDescription.text = string.Empty;
                return;
            }

            // Most setting rows carry a BaseSettingNavigatable, but some (e.g. the
            // preset color rows, whose confirm opens a color picker instead of the
            // stock edit scheme) swap in a RuntimeNavigatable. Either way the
            // BaseSettingVisual lives on the same GameObject, so fall back to it.
            var settingNav = selected.GetComponent<BaseSettingNavigatable>();
            var settingVisual = settingNav != null
                ? settingNav.BaseSettingVisual
                : selected.GetComponent<BaseSettingVisual>();

            // Action rows have no setting description. Experimental actions can still choose a preview.
            if (settingVisual == null)
            {
                _settingName.text = string.Empty;
                _settingDescription.text = string.Empty;
                if (PreviewTab is ExperimentalTab experimental && selected is SettingsButton button)
                {
                    experimental.OnSettingSelected(button.RefreshIdentity);
                }
                return;
            }

            // Set the setting name and description
            var unlocalized = settingVisual.UnlocalizedName;
            string baseKey = !settingVisual.IsPresetSetting
                ? "Settings.Setting"
                : "Settings.PresetSetting";

            // Some preset names carry manual line breaks for the narrow editor
            // column labels; the sidebar header is one auto-sized line.
            _settingName.text = Localize.Key(baseKey, unlocalized, "Name").Replace('\n', ' ');
            _settingDescription.text = settingVisual.HasDescription
                ? Localize.Key(baseKey, unlocalized, "Description")
                : string.Empty;

            // Let the tab react to the selection (e.g. the preset color editor
            // spotlights the lane whose color field was just selected).
            PreviewTab?.OnSettingSelected(unlocalized);
        }

        public void RefreshPreview(bool waitForResolution = false)
        {
            // Prevent errors if this gets called when the settings aren't opened
            if (!_ready || !gameObject.activeSelf) return;

            UpdatePreview(PreviewTab, waitForResolution).Forget();
        }

        public void Refresh()
        {
            UpdateSettings(true);
            RefreshPreview();
        }

        public void RefreshAndKeepPosition()
        {
            RefreshSettingsKeepPosition();
            RefreshPreview();
        }

        /// <summary>
        /// Rebuilds only the settings list (not the preview). Use for UI-only
        /// changes like collapsing/expanding group headers where the 3D preview
        /// doesn't need to restart.
        /// </summary>
        public void RefreshSettingsKeepPosition()
        {
            int? beforeIndex = _settingsNavGroup.SelectedIndex;
            string selectedKey = null;
            var actionChoices = new Dictionary<string, int?>();
            foreach (var entry in _refreshControls)
            {
                if (entry.Control == _settingsNavGroup.SelectedBehaviour) selectedKey = entry.Key;
                if (entry.Control is SettingsButton button) actionChoices[entry.Key] = button.SelectedActionIndex;
            }
            Vector2 beforePosition = _scrollRect != null ? _scrollRect.normalizedPosition : Vector2.up;
            if (_scrollRect != null)
            {
                _scrollRect.DOKill();
                _scrollRect.StopMovement();
            }

            UpdateSettings(false);

            NavigatableBehaviour restored = null;
            foreach (var entry in _refreshControls)
            {
                if (entry.Key == selectedKey) restored = entry.Control;
                if (entry.Control is SettingsButton button && actionChoices.TryGetValue(entry.Key, out var choice))
                    button.RestoreActionIndex(choice);
            }
            // Only fall back to the nearest index if the logical control was removed.
            // Programmatic selection must not scroll that control into view.
            if (restored != null)
                _settingsNavGroup.Select(restored);
            else
                _settingsNavGroup.SelectAt(GetRestoredSelectionIndex(beforeIndex, _settingsNavGroup.Count));

            if (_scrollRect != null)
            {
                Canvas.ForceUpdateCanvases();
                if (_scrollRect.content != null)
                {
                    LayoutRebuilder.ForceRebuildLayoutImmediate(_scrollRect.content);
                }
                Canvas.ForceUpdateCanvases();
                _scrollRect.normalizedPosition = beforePosition;
                _scrollRect.StopMovement();
            }
        }

        private static int? GetRestoredSelectionIndex(int? previousIndex, int count)
        {
            return previousIndex.HasValue && count > 0
                ? Mathf.Clamp(previousIndex.Value, 0, count - 1)
                : null;
        }

        private void UpdateSettings(bool resetScroll)
        {
            _showAdvanced = ShowAdvanced;

            _settingsNavGroup.ClearNavigatables();

            // Destroy is deferred until end-of-frame. Remove old rows from layout now
            // so a same-frame rebuild measures only the replacement controls.
            foreach (Transform child in _settingsContainer)
            {
                child.gameObject.SetActive(false);
            }
            _settingsContainer.DestroyChildren();

            // Build the settings tab
            CurrentTab?.BuildSettingTab(_settingsContainer, _settingsNavGroup);
            CacheRefreshControls();

            if (resetScroll)
            {
                // Make the settings nav group the main one
                _settingsNavGroup.SelectFirst();

                _scrollRect.verticalNormalizedPosition = 1f;
            }
        }

        private void SmoothScrollToTop()
        {
            _scrollRect.DOKill();
            _scrollRect
                .DOVerticalNormalizedPos(1f, 0.4f)
                .SetEase(Ease.OutCubic);
        }

        private async UniTask UpdatePreview(Tab tabInfo, bool waitForResolution)
        {
            // When Unity changes resolution, it takes two frames to apply it correctly.
            if (waitForResolution)
            {
                await UniTask.WaitForEndOfFrame(this);
                await UniTask.WaitForEndOfFrame(this);
            }

            DestroyPreview();

            if (CurrentTab == null)
                return;

            // Spawn world preview
            _previewContainerWorld.gameObject.SetActive(true);
            await tabInfo.BuildPreviewWorld(_previewContainerWorld);

            // Set render texture(s)
            CameraPreviewTexture.SetAllPreviews();

            // Spawn UI preview
            await tabInfo.BuildPreviewUI(_previewContainerUI);
        }

        private void DestroyPreview()
        {
            _previewContainerWorld.DestroyChildren();
            _previewContainerWorld.gameObject.SetActive(false);

            _previewContainerUI.DestroyChildren();
        }

        private static readonly ProfilerMarker NavigationMarker = new("YARG.Menu.SettingChanged");

        public void OnSettingChanged()
        {
            using var sample = NavigationMarker.Auto();
            if (!_ready || !gameObject.activeSelf) return;

            CurrentTab?.OnSettingChanged();
            _dialogTab?.OnSettingChanged();
            SettingChanged?.Invoke();
        }

        public void OnSearchBarChanged()
        {
            // Update header
            if (string.IsNullOrEmpty(_searchBar.text))
            {
                _searchHeaderText.text = Localize.Key("Menu.Settings.SearchHeader.AllCategories");
            }
            else
            {
                _searchHeaderText.text = Localize.Key("Menu.Settings.SearchHeader.Results");
            }

            // Refresh on search
            if (CurrentTab?.ShowSearchBar ?? false)
            {
                Refresh();
            }
        }

        private void PushNavigationScheme()
        {
            string advancedKey = ShowAdvanced
                ? "Menu.Settings.HideAdvanced"
                : "Menu.Settings.ShowAdvanced";

            var entries = new List<NavigationScheme.Entry>()
            {
                NavigationScheme.Entry.NavigateSelect,
                new NavigationScheme.Entry(MenuAction.Red, "Menu.Common.Back", () =>
                {
                    gameObject.SetActive(false);
                }, hide: true),
                NavigationScheme.Entry.NavigateUp,
                NavigationScheme.Entry.NavigateDown,
                _headerTabs.NavigateNextTab,
                _headerTabs.NavigatePreviousTab,
                new NavigationScheme.Entry(MenuAction.Blue, advancedKey, ToggleAdvanced)
            };
            if (CurrentTab is PresetsTab)
                entries.Add(new NavigationScheme.Entry(MenuAction.Yellow, "Menu.Settings.PreviewTheme", SelectPreviewTheme));
            _ = Navigator.Instance.PushScheme(new NavigationScheme(entries, true));
        }

        private void SelectPreviewTheme() => ShowPreviewThemes(PresetSubTab.PreviewTheme, theme =>
        {
            PresetSubTab.PreviewTheme = theme;
            RefreshPreview();
        });

        internal static void ShowPreviewThemes(ThemePreset current, Action<ThemePreset> select)
        {
            var dialog = DialogManager.Instance.ShowList(Localize.Key("Menu.Settings.PreviewTheme"));
            dialog.EnableBack();
            var themes = CustomContentManager.ThemePresets;
            foreach (var theme in themes.DefaultPresets.Concat(themes.CustomPresets))
            {
                bool selected = theme.Id == current.Id;
                dialog.AddListButton(selected ? $"✓ {theme.Name}" : theme.Name, () =>
                {
                    if (selected) return;
                    select(theme);
                }, ensureNavigatable: true);
                if (selected) dialog.SelectLast();
            }
        }

        public void EnableAdvanced(bool isEnabled)
        {
            if (isEnabled == ShowAdvanced)
            {
                return;
            }

            ShowAdvanced = isEnabled;
        }

        public void RefreshNavigationScheme()
        {
            Navigator.Instance.PopScheme();
            PushNavigationScheme();
        }

        private void ToggleAdvanced()
        {
            EnableAdvanced(!ShowAdvanced);
            RefreshNavigationScheme();
            RefreshAndKeepPosition();
            SmoothScrollToTop();
        }

        private void OnDisable()
        {
            if (!_ready)
            {
                return;
            }

            if (_settingsDialog != null) DialogManager.Instance.ClearDialog();

            // Set the current tab back to null to avoid calling OnTabExit twice
            CurrentTab?.OnTabExit();
            CurrentTab = null;

            Navigator.Instance.PopScheme();
            DestroyPreview();
            _headerTabs.TabChanged -= OnTabChanged;

            _settingsNavGroup.SelectionChanged -= OnSelectionChanged;

            // Save on close
            SettingsManager.SaveSettings();
            CustomContentManager.SaveAll();

            if (_skipMenuReactivationOnDisable)
            {
                _skipMenuReactivationOnDisable = false;
                return;
            }

            // The settings menu overlays the current menu, so avoid toggling an already-active menu.
            MenuManager.Instance.ReactivateCurrentMenu(false);
        }

        protected override void SingletonDestroy()
        {
            SceneManager.sceneLoaded -= HideAfterSceneTransition;
        }
    }
}
