using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using YARG.Core;
using YARG.Core.Game;

namespace YARG.Tests.EditMode
{
    public sealed class EliteBindingGroupsEditModeTests
    {
        private const BindingFlags INSTANCE = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags STATIC = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private const string PREFIX = "Bindings.EliteDrums.Groups.";
        private static readonly string[] Sections =
            { "SnareToms", "Cymbals", "DiscreteHiHat", "PedalControlledHiHat", "FourLane", "FiveLane" };

        private GameObject _root;
        private GameObject _menuDataObject;
        private Component _tab;
        private Transform _list;
        private YargProfile _profile;
        private IDictionary _localizations;
        private Hashtable _previousLocalizations;

        private static Type Production(string name) => AppDomain.CurrentDomain.GetAssemblies()
            .Select(assembly => assembly.GetType(name, false)).First(type => type != null);

        private static object Field(object target, string name) => target.GetType().GetField(name, INSTANCE).GetValue(target);
        private static void Set(object target, string name, object value) =>
            target.GetType().GetField(name, INSTANCE).SetValue(target, value);
        private static object Property(object target, string name) => target.GetType().GetProperty(name, INSTANCE).GetValue(target);

        [SetUp]
        public void SetUp()
        {
            var localizationType = Production("YARG.Localization.LocalizationManager");
            _localizations = (IDictionary)localizationType.GetField("_localizationMap", STATIC).GetValue(null);
            _previousLocalizations = new Hashtable(_localizations);
            Assert.That((bool)localizationType.GetMethod("TryParseAndLoadLanguage", STATIC)
                .Invoke(null, new object[] { "en-US" }), Is.True);
            foreach (string section in Sections) _localizations[PREFIX + section] = "Localized " + section;

            var menuDataType = Production("YARG.Menu.Data.MenuData");
            if ((UnityEngine.Object)menuDataType.GetProperty("Instance", STATIC | BindingFlags.FlattenHierarchy).GetValue(null) == null)
            {
                _menuDataObject = new GameObject("Binding sections menu data");
                var menuData = _menuDataObject.AddComponent(menuDataType);
                Set(menuData, "_navigationIcons", AssetDatabase.LoadAssetAtPath<ScriptableObject>(
                    "Assets/Art/Menu/Data/NavigationIcons.asset"));
                if ((UnityEngine.Object)menuDataType.GetProperty("Instance", STATIC | BindingFlags.FlattenHierarchy).GetValue(null) == null)
                    menuDataType.BaseType.GetMethod("Awake", INSTANCE).Invoke(menuData, null);
            }

            _root = new GameObject("Binding sections test");
            _root.SetActive(false);
            _tab = _root.AddComponent(Production("YARG.Menu.ProfileInfo.EditBindsTab"));
            _list = new GameObject("Bindings", typeof(RectTransform), typeof(VerticalLayoutGroup)).transform;
            _list.SetParent(_root.transform, false);
            Set(_tab, "_bindsList", _list);
            Set(_tab, "_buttonGroupPrefab", AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Prefabs/Menu/ProfileInfo/EditBinds/BindGroups/ButtonBindGroup.prefab")
                .GetComponent(Production("YARG.Menu.ProfileInfo.ButtonBindGroup")));
            SetPlayer(GameMode.EliteDrums);
        }

        [TearDown]
        public void TearDown()
        {
            if (_root != null) UnityEngine.Object.DestroyImmediate(_root);
            if (_menuDataObject != null) UnityEngine.Object.DestroyImmediate(_menuDataObject);
            if (_localizations != null && _previousLocalizations != null)
            {
                _localizations.Clear();
                foreach (DictionaryEntry entry in _previousLocalizations) _localizations.Add(entry.Key, entry.Value);
            }
        }

        [Test]
        public void EliteSectionsKeepKickFirstAndEveryBindingInItsSection()
        {
            _profile.HiHatInputMapping = EliteHiHatMapping.Mixed;
            Render(Collection("CreateEliteDrumsBindings"));
            var expected = new[]
            {
                "Drums.Kick",
                "Localized SnareToms", "EliteDrums.Snare", "EliteDrums.Tom1", "EliteDrums.Tom2", "EliteDrums.Tom3",
                "Localized Cymbals", "EliteDrums.LeftCrash", "EliteDrums.Ride", "EliteDrums.RightCrash",
                "Hi-Hat Input Mapping", "Localized DiscreteHiHat", "EliteDrums.ClosedHiHat", "EliteDrums.SizzleHiHat", "EliteDrums.OpenHiHat",
                "EliteDrums.Stomp", "EliteDrums.Splash", "EliteDrums.HiHatPosition",
                "Localized PedalControlledHiHat", "EliteDrums.HiHat", "EliteDrums.HiHatPedalState",
                "Localized FourLane", "EliteDrums.FourLaneRedDrum", "EliteDrums.FourLaneYellowDrum",
                "EliteDrums.FourLaneBlueDrum", "EliteDrums.FourLaneGreenDrum", "EliteDrums.FourLaneYellowCymbal",
                "EliteDrums.FourLaneBlueCymbal", "EliteDrums.FourLaneGreenCymbal",
                "Localized FiveLane", "EliteDrums.FiveLaneRedDrum", "EliteDrums.FiveLaneBlueDrum",
                "EliteDrums.FiveLaneGreenDrum", "EliteDrums.FiveLaneYellowCymbal", "EliteDrums.FiveLaneOrangeCymbal"
            };
            var actual = _list.Cast<Transform>().Select(VisibleEntry).ToArray();
            Assert.That(actual.First(), Is.EqualTo("Drums.Kick"));
            Assert.That(Headers().Select(header => Property(header, "text")),
                Is.EqualTo(Sections.Select(section => "Localized " + section)));
            Assert.That(actual, Is.EqualTo(expected));
        }

        [Test]
        public void SectionLabelsDoNotInterceptPointerOrControllerNavigation()
        {
            Render(Collection("CreateEliteDrumsBindings"));
            Assert.That(Headers(), Has.Length.EqualTo(5));
            foreach (var header in Headers())
            {
                Assert.That(Property(header, "raycastTarget"), Is.False);
                Assert.That(header.GetComponentsInChildren<Selectable>(true), Is.Empty);
                Assert.That(header.GetComponentsInChildren(Production("YARG.Menu.Navigation.NavigatableBehaviour"), true),
                    Is.Empty);
                var layout = header.GetComponent<LayoutElement>();
                Assert.That(layout, Is.Not.Null);
                Assert.That(layout.preferredHeight, Is.GreaterThan(0));
            }
        }

        [TestCase(EliteHiHatMapping.SeparateNotes, true)]
        [TestCase(EliteHiHatMapping.StrikeAndPedalReport, false)]
        [TestCase(EliteHiHatMapping.StrikeAndLivePedal, false)]
        public void MappingShowsRelevantStrikeRowsAndBothFootActions(EliteHiHatMapping mode, bool discrete)
        {
            _profile.HiHatInputMapping = mode;
            Render(Collection("CreateEliteDrumsBindings"));
            var keys = _list.Cast<Transform>().Select(VisibleEntry).ToArray();
            Assert.That(keys.Contains("EliteDrums.ClosedHiHat"), Is.EqualTo(discrete));
            Assert.That(keys.Contains("EliteDrums.HiHatPosition"), Is.EqualTo(discrete));
            Assert.That(keys.Contains("EliteDrums.HiHat"), Is.EqualTo(!discrete));
            Assert.That(keys.Contains("EliteDrums.HiHatPedalState"), Is.EqualTo(!discrete));
            Assert.That(keys, Does.Contain("EliteDrums.Stomp"));
            Assert.That(keys, Does.Contain("EliteDrums.Splash"));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OtherGameplayAndMenuListsKeepTheirExistingRows(bool menu)
        {
            SetPlayer(GameMode.FourLaneDrums);
            _tab.GetType().GetProperty("SelectingMenuBinds").GetSetMethod(true).Invoke(_tab, new object[] { menu });
            var collection = Collection(menu ? "CreateMenuBindings" : "CreateFourLaneDrumsBindings");
            Render(collection);
            Assert.That(Headers(), Is.Empty);
            Assert.That(_list.Cast<Transform>().Select(VisibleEntry), Is.EqualTo(((IEnumerable)collection)
                .Cast<object>().Select(binding => Property(binding, "Key"))));
        }

        private void SetPlayer(GameMode mode) => Set(_tab, "_currentPlayer", Activator.CreateInstance(
            Production("YARG.Player.YargPlayer"), new object[] { _profile = new YargProfile { GameMode = mode }, null }));

        private static object Collection(string factory) => Production("YARG.Input.BindingCollection")
            .GetMethod(factory, STATIC).Invoke(null, null);

        private void Render(object collection) => _tab.GetType().GetMethod("RefreshFromBindingCollection", INSTANCE)
            .Invoke(_tab, new[] { collection });

        private Component[] Headers() => _list.Cast<Transform>()
            .Select(row => row.GetComponent(Production("TMPro.TextMeshProUGUI"))).Where(text => text != null).ToArray();

        private static string VisibleEntry(Transform row)
        {
            if (row.name == "Hi-Hat Input Mapping") return row.name;
            var header = row.GetComponentInChildren(Production("YARG.Menu.ProfileInfo.BindHeader"), true);
            return header != null ? (string)Property(Field(header, "_binding"), "Key")
                : (string)Property(row.GetComponent(Production("TMPro.TextMeshProUGUI")), "text");
        }
    }
}
