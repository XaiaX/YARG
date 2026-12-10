using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using YARG.Core;
using YARG.Core.Game;
using YARG.Core.Input;
using YARG.Helpers.Extensions;
using YARG.Input;
using YARG.Localization;
using YARG.Menu.Navigation;
using YARG.Player;

namespace YARG.Menu.ProfileInfo
{
    public class EditBindsTab : MonoBehaviour
    {
        [SerializeField]
        private ProfileInfoMenu _profileInfoMenu;

        [Space]
        [SerializeField]
        private NavigationGroup _gameModeNavGroup;
        [SerializeField]
        private InputControlDialogMenu _controlDialog;

        [Space]
        [SerializeField]
        private Transform _gameModeList;
        [SerializeField]
        private Transform _bindsList;

        [Space]
        [SerializeField]
        private GameObject _gameModeViewPrefab;

        [Space]
        [SerializeField]
        private ButtonBindGroup _buttonGroupPrefab;
        [SerializeField]
        private AxisBindGroup _axisGroupPrefab;
        [SerializeField]
        private IntegerBindGroup _integerGroupPrefab;

        [Space]
        [SerializeField]
        private MicBindGroup _micBindGroup;

        private YargPlayer _currentPlayer;
        private RuntimeNavigatable _mappingNavigation;

        public GameMode SelectedGameMode { get; private set; }
        public bool SelectingMenuBinds { get; private set; }

        private void OnEnable()
        {
            _currentPlayer = PlayerContainer.GetPlayerFromProfile(_profileInfoMenu.CurrentProfile);
            _currentPlayer.DisableInputs();

            RefreshGameModes();
        }

        private void OnDisable()
        {
            // Destroy binds list, since they register events with the bindings
            // and need to be unregistered
            _bindsList.DestroyChildren();
            _gameModeList.DestroyChildren();
            _currentPlayer.EnableInputs();
        }

        private void RefreshGameModes()
        {
            // Remove old ones
            _gameModeList.DestroyChildren();
            _gameModeNavGroup.ClearNavigatables();

            // Spawn in a game mode view for the selected game mode
            var gameModeView = Instantiate(_gameModeViewPrefab, _gameModeList);
            gameModeView.GetComponent<GameModeView>().Init(_currentPlayer.Profile.GameMode, this);
            _gameModeNavGroup.AddNavigatable(gameModeView);

            // Spawn in a game mode view for the menu binds
            gameModeView = Instantiate(_gameModeViewPrefab, _gameModeList);
            gameModeView.GetComponent<GameModeView>().InitAsMenuBindings(this);
            _gameModeNavGroup.AddNavigatable(gameModeView);

            // Select first game mode
            _gameModeNavGroup.SelectFirst();
        }

        // This is initially called from the "OnSelectionChanged." See method usages.
        public void RefreshBindings(GameMode gameMode)
        {
            SelectedGameMode = gameMode;
            SelectingMenuBinds = false;

            RefreshFromBindingCollection(_currentPlayer.Bindings[gameMode]);
        }

        public void RefreshMenuBindings()
        {
            SelectingMenuBinds = true;

            RefreshFromBindingCollection(_currentPlayer.Bindings.MenuBindings);
        }

        private void RefreshFromBindingCollection(BindingCollection collection)
        {
            if (_mappingNavigation != null)
            {
                _gameModeNavGroup.RemoveNavigatable(_mappingNavigation);
                _mappingNavigation = null;
            }
            _bindsList.DestroyChildren();

            var mode = _currentPlayer.Profile.HiHatInputMapping ??
                (collection.Mode == GameMode.EliteDrums ? collection.InferredHiHatMapping : EliteHiHatMapping.SeparateNotes);
            // Create the list of bindings
            foreach (var binding in collection)
            {
                if (collection.Mode == GameMode.EliteDrums)
                {
                    if (binding.Key == "EliteDrums.ClosedHiHat")
                        AddHiHatModeSelector(mode, collection);
                    if (!HiHatPedalStateBinding.UsesBinding(mode, (EliteDrumsAction)binding.Action))
                        continue;
                    string section = binding.Key switch
                    {
                        "EliteDrums.Snare" => "SnareToms",
                        "EliteDrums.LeftCrash" => "Cymbals",
                        "EliteDrums.ClosedHiHat" => "DiscreteHiHat",
                        "EliteDrums.Stomp" when mode is EliteHiHatMapping.StrikeAndPedalReport or EliteHiHatMapping.StrikeAndLivePedal
                            => "PedalControlledHiHat",
                        "EliteDrums.HiHat" when mode == EliteHiHatMapping.Mixed => "PedalControlledHiHat",
                        "EliteDrums.FourLaneRedDrum" => "FourLane",
                        "EliteDrums.FiveLaneRedDrum" => "FiveLane",
                        _ => null
                    };
                    if (section != null)
                        AddSectionHeader(Localize.Key("Bindings.EliteDrums.Groups", section));
                }

                switch (binding)
                {
                    case ButtonBinding button:
                        var buttonGroup = Instantiate(_buttonGroupPrefab, _bindsList);
                        buttonGroup.Init(this, _currentPlayer, button);
                        break;

                    case AxisBinding axis:
                        var axisGroup = Instantiate(_axisGroupPrefab, _bindsList);
                        axisGroup.Init(this, _currentPlayer, axis);
                        break;

                    case IntegerBinding integer:
                        var integerGroup = Instantiate(_integerGroupPrefab, _bindsList);
                        integerGroup.Init(this, _currentPlayer, integer);
                        break;
                }
            }

            // Show microphone bindings for vocal profiles, hide for others
            if (_micBindGroup != null)
            {
                bool isVocal = _currentPlayer.Profile.GameMode == GameMode.Vocals
                    || _currentPlayer.Profile.GameMode == GameMode.PartyVocals;
                if (isVocal)
                {
                    _micBindGroup.gameObject.SetActive(true);
                    _micBindGroup.Initialize(_currentPlayer.Bindings, _currentPlayer.Profile);
                }
                else
                {
                    _micBindGroup.gameObject.SetActive(false);
                }
            }
        }

        private void AddHiHatModeSelector(EliteHiHatMapping mode, BindingCollection collection)
        {
            var row = new GameObject("Hi-Hat Input Mapping", typeof(RectTransform), typeof(HorizontalLayoutGroup),
                typeof(LayoutElement));
            row.transform.SetParent(_bindsList, false);
            row.layer = _bindsList.gameObject.layer;
            row.GetComponent<LayoutElement>().preferredHeight = 60f;
            var layout = row.GetComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(20, 20, 4, 4);
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = layout.childControlHeight = true;
            var label = Instantiate(_buttonGroupPrefab.GetComponentInChildren<BindHeader>(true).LabelStyle, row.transform);
            label.text = Localize.Key("Bindings.EliteDrums.Mapping.Label");
            label.raycastTarget = false;
            var dropdown = Instantiate(_buttonGroupPrefab.DropdownTemplate, row.transform);
            dropdown.onValueChanged = new TMP_Dropdown.DropdownEvent();
            var automatic = Localize.KeyFormat("Bindings.EliteDrums.Mapping.Auto",
                Localize.Key("Bindings.EliteDrums.Mapping", collection.InferredHiHatMapping.ToString()));
            var options = new List<string> { automatic };
            foreach (EliteHiHatMapping option in Enum.GetValues(typeof(EliteHiHatMapping)))
                options.Add(Localize.Key("Bindings.EliteDrums.Mapping", option.ToString()));
            dropdown.ClearOptions();
            dropdown.AddOptions(options);
            dropdown.SetValueWithoutNotify(_currentPlayer.Profile.HiHatInputMapping.HasValue ? (int)mode + 1 : 0);
            if (_gameModeNavGroup != null)
            {
                _mappingNavigation = RuntimeNavigatable.Attach(dropdown.gameObject,
                    () => RuntimeNavigatable.OpenDropdownList(dropdown));
                _gameModeNavGroup.AddNavigatable(_mappingNavigation);
            }
            dropdown.onValueChanged.AddListener(index =>
            {
                bool restoreFocus = _mappingNavigation != null && _gameModeNavGroup.SelectedBehaviour == _mappingNavigation;
                _currentPlayer.Profile.HiHatInputMapping = index == 0 ? null : (EliteHiHatMapping)(index - 1);
                PlayerContainer.SaveProfiles();
                RefreshFromBindingCollection(collection);
                if (restoreFocus) _gameModeNavGroup.Select(_mappingNavigation);
            });
        }

        private void AddSectionHeader(string text)
        {
            var source = _buttonGroupPrefab.GetComponentInChildren<BindHeader>(true).LabelStyle;
            var row = new GameObject("Binding Section", typeof(RectTransform), typeof(LayoutElement));
            row.layer = _bindsList.gameObject.layer;
            row.transform.SetParent(_bindsList, false);

            var layout = row.GetComponent<LayoutElement>();
            layout.minHeight = 60f;
            layout.preferredHeight = 60f;
            layout.flexibleHeight = 0f;

            var label = row.AddComponent<TextMeshProUGUI>();
            label.font = source.font;
            label.fontSharedMaterial = source.fontSharedMaterial;
            label.fontSize = source.fontSize * (5f / 6f);
            label.fontStyle = source.fontStyle | FontStyles.Bold;
            label.color = source.color;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.margin = new Vector4(20f, 12f, 0f, 0f);
            label.raycastTarget = false;
            label.text = text;
        }

        public UniTask<bool> ShowControlDialog(YargPlayer player, ControlBinding binding)
        {
            return _controlDialog.Show(player, binding);
        }
    }
}