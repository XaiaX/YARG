// pattern: Imperative Shell
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace YARG.Tests.PlayMode
{
    public sealed partial class EliteDrumsLayoutMenuPlayModeTests
    {
#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator EliteDrumExperimentsOpenAsARegularSettingsCategory()
        {
            using var state = new SongManagerInteractionState(this);
            var menu = (Component)PositionMenu();
            const BindingFlags fields = BindingFlags.NonPublic | BindingFlags.Instance;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Menu/Settings/SettingsMenu.prefab");
            var widgets = UnityEngine.Object.Instantiate(prefab, menu.transform).GetComponent(menu.GetType());
            foreach (string name in new[] { "_headerTabs", "_scrollRect", "_searchBarContainer", "_searchBar",
                "_searchHeaderText", "_settingName", "_settingDescription" })
            {
                var field = menu.GetType().GetField(name, fields);
                field.SetValue(menu, field.GetValue(widgets));
            }
            menu.GetType().GetField("_tabsInitialized", fields).SetValue(menu, true);

            var navigator = _menuServicesRoot.GetComponent(Production("YARG.Menu.Navigation.Navigator"));
            var schemes = (ICollection)Field(navigator, "_schemeStack");
            int depth = schemes.Count;
            state.Settings.GetType().GetMethod("OpenEliteDrumExperiments").Invoke(state.Settings, null);
            yield return null;

            object CurrentTab() => menu.GetType().GetProperty("CurrentTab").GetValue(menu);
            var experiments = CurrentTab();
            Assert.That(experiments.GetType().Name, Is.EqualTo("ExperimentalTab"));
            Assert.That(schemes.Count, Is.EqualTo(depth));
            Assert.That(_dialogManager.GetType().GetProperty("IsDialogShowing").GetValue(_dialogManager), Is.False);
            var row = state.Container.GetComponentsInChildren(Production("YARG.Menu.Settings.Visuals.SliderSettingVisual"))
                .Single(r => (string)r.GetType().GetProperty("UnlocalizedName").GetValue(r) == "EliteOpenHatNeutralGlow");
            var navigation = row.GetComponent(Production("YARG.Menu.Navigation.NavigatableBehaviour"));
            menu.GetType().GetMethod("OnSelectionChanged", fields).Invoke(menu, new[] { navigation,
                Enum.Parse(Production("YARG.Menu.Navigation.SelectionOrigin"), "Navigation") });
            var preview = Field(experiments, "_drums");
            string Sequence() => preview.GetType().GetProperty("GlowPreview", fields).GetValue(preview).ToString();
            Assert.That(Sequence(), Is.EqualTo("OpenHats"));

            Call(menu, "SelectTabByName", "AllSettings");
            Assert.That(CurrentTab().GetType().Name, Is.EqualTo("AllSettingsTab"));
            Assert.That(Sequence(), Is.EqualTo("None"));
            Assert.That(schemes.Count, Is.EqualTo(depth));
        }
#endif

        [UnityTest]
        public IEnumerator ExperimentalHiHatControlsBuildWithLocalizedLabelsAndEditRealValues()
        {
            using var state = new SongManagerInteractionState(this);
            var manager = Production("YARG.Settings.SettingsManager");
            var experimental = ((IEnumerable)manager.GetField("AllSettingsTabs").GetValue(null)).Cast<object>()
                .Single(tab => (string)tab.GetType().GetProperty("Name").GetValue(tab) == "EliteDrumExperiments");
            var menu = PositionMenu();
            menu.GetType().GetProperty("CurrentTab").GetSetMethod(true).Invoke(menu, new[] { experimental });
            menu.GetType().GetMethod("UpdateSettings", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(menu, new object[] { false });
            yield return null;
            var rows = state.Container.GetComponentsInChildren(Production("YARG.Menu.Settings.Visuals.SliderSettingVisual"));
            string[] names = { "EliteHiHatWaitingOpacity", "EliteHiHatHeldOpacity", "EliteHiHatWaitingGlow",
                "EliteHiHatHeldGlow", "EliteCymbalFlamGlowMinimum", "EliteCymbalFlamGlowMaximum" };
            var gains = Shader.GetGlobalVector("_YargCymbalFlamGlowAdjustments");
            float[] saved = new float[names.Length];
            object[] settings = new object[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                settings[i] = state.Settings.GetType().GetProperty(names[i]).GetValue(state.Settings);
                saved[i] = (float)settings[i].GetType().GetProperty("Value").GetValue(settings[i]);
            }
            try
            {
                for (int i = 0; i < names.Length; i++)
                {
                    var row = rows.Single(candidate => (string)candidate.GetType().GetProperty("UnlocalizedName").GetValue(candidate) == names[i]);
                    var label = row.GetType().GetProperty("SettingLabel").GetValue(row);
                    string text = (string)label.GetType().GetProperty("text").GetValue(label);
                    Assert.That(text, Does.Contain(names[i].StartsWith("EliteCymbalFlam") ? "Cymbal Flam Pulse" : "Hi-Hat Sustain"));
                    Assert.That(text, Does.Contain("%"));
                    Assert.That((bool)row.GetType().GetProperty("IsEditable").GetValue(row), Is.True);
                    var slider = row.GetType().GetField("_slider", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(row);
                    float value = names[i] == "EliteCymbalFlamGlowMaximum" ? 150f : 37f + i;
                    slider.GetType().GetProperty("Value").SetValue(slider, value);
                    Assert.That(settings[i].GetType().GetProperty("Value").GetValue(settings[i]), Is.EqualTo(value));
                }
            }
            finally
            {
                for (int i = 0; i < names.Length; i++)
                    settings[i].GetType().GetMethod("SetValueWithoutNotify").Invoke(settings[i], new object[] { saved[i] });
                Shader.SetGlobalVector("_YargCymbalFlamGlowAdjustments", gains);
            }
        }
    }
}
