// pattern: Imperative Shell
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace YARG.Tests.PlayMode
{
    public sealed partial class EliteDrumsLayoutMenuPlayModeTests
    {
#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator EliteDrumPopupFitsColumnChangesPreviewAndReturnsControllerNavigation()
        {
            using var state = new SongManagerInteractionState(this);
            var menu = PositionMenu();
            const BindingFlags fields = BindingFlags.NonPublic | BindingFlags.Instance;
            var area = new GameObject("Settings column", typeof(RectTransform), typeof(ScrollRect));
            area.transform.SetParent(_menuCanvasHost.transform, false);
            var prefabHeader = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Menu/Settings/SettingsMenu.prefab")
                .transform.Find("HeaderWithTabs/Button");
            Assert.That(prefabHeader.GetComponent<Button>(), Is.Not.Null);
            var header = new GameObject("HeaderWithTabs", typeof(RectTransform));
            header.transform.SetParent(((Component)menu).transform, false);
            var back = new GameObject("Button", typeof(RectTransform));
            back.transform.SetParent(header.transform, false);
            var column = (RectTransform)area.transform;
            column.sizeDelta = new Vector2(480, 520);
            column.anchoredPosition = new Vector2(-80, 0);
            menu.GetType().GetField("_scrollRect", fields).SetValue(menu, area.GetComponent<ScrollRect>());
            menu.GetType().GetField("_tabsInitialized", fields).SetValue(menu, true);
            foreach (string name in new[] { "_settingName", "_settingDescription" })
            {
                var field = menu.GetType().GetField(name, fields);
                var label = new GameObject(name, typeof(RectTransform));
                label.transform.SetParent(_menuCanvasHost.transform, false);
                field.SetValue(menu, label.AddComponent(field.FieldType));
            }

            _dialogManager.GetType().GetField("_dialogContainer", fields).SetValue(_dialogManager, _menuCanvasHost.transform);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Menu/Common/Dialogs/ListDialog.prefab");
            var list = Production("YARG.Menu.Dialogs.ListDialog");
            _dialogManager.GetType().GetField("_listPrefab", fields).SetValue(_dialogManager, prefab.GetComponent(list));
            var navigator = _menuServicesRoot.GetComponent(Production("YARG.Menu.Navigation.Navigator"));
            var stack = (ICollection)Field(navigator, "_schemeStack");
            int depth = stack.Count;
            var parentTab = menu.GetType().GetProperty("CurrentTab").GetValue(menu);
            var settings = state.Settings;
            settings.GetType().GetMethod("OpenEliteDrumExperiments").Invoke(settings, null);
            yield return null;

            var dialog = (Component)Field(menu, "_settingsDialog");
            Assert.That(dialog, Is.Not.Null);
            Assert.That(stack.Count, Is.EqualTo(depth + 1));
            var filter = (ICanvasRaycastFilter)dialog;
            Assert.That(filter.IsRaycastLocationValid(RectTransformUtility.WorldToScreenPoint(null, back.transform.position), null), Is.False);

            var title = (Component)dialog.GetType().GetProperty("Title").GetValue(dialog);
            var panel = (RectTransform)title.transform.parent;
            var panelCorners = new Vector3[4];
            var columnCorners = new Vector3[4];
            panel.GetWorldCorners(panelCorners);
            column.GetWorldCorners(columnCorners);
            for (int i = 0; i < 4; i++)
                Assert.That(Vector3.Distance(panelCorners[i], columnCorners[i]), Is.LessThan(1f));
            var tab = Field(menu, "_dialogTab");
            var preview = Field(tab, "_drums");
            var scheme = stack.Cast<object>().First();
            var entries = ((IEnumerable)scheme.GetType().GetProperty("Entries").GetValue(scheme)).Cast<object>().ToArray();
            void Press(string action)
            {
                var entry = entries.Single(e => e.GetType().GetField("Action").GetValue(e).ToString() == action);
                entry.GetType().GetMethod("Invoke", Type.EmptyTypes).Invoke(entry, null);
            }
            string Sequence() => preview.GetType().GetProperty("GlowPreview", fields).GetValue(preview).ToString();
            for (int i = 0; i < 40 && Sequence() != "OpenHats"; i++) Press("Down");
            Assert.That(Sequence(), Is.EqualTo("OpenHats"));
            Press("Red");
            Assert.That(Field(menu, "_settingsDialog"), Is.Null);
            Assert.That(Sequence(), Is.EqualTo("None"));
            Assert.That(stack.Count, Is.EqualTo(depth));
            Assert.That(menu.GetType().GetProperty("CurrentTab").GetValue(menu), Is.SameAs(parentTab));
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
