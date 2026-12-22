// pattern: Imperative Shell
using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using YARG.Core;
using YARG.Core.Game;

namespace YARG.Tests.PlayMode
{
    public sealed class ProfileFlamLayoutPlayModeTests
    {
        private const BindingFlags INSTANCE = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        [Test]
        public void FlatPadFlamPreferenceFollowsEliteProfileAndSharedDrumModesKeepFlamLayout()
        {
            var host = new GameObject("Flat pad flam profile sidebar test");
            host.SetActive(false);
            try
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Menu/ProfileList/ProfileListMenu.prefab");
                var instance = UnityEngine.Object.Instantiate(prefab, host.transform);
                var sidebarType = Type.GetType("YARG.Menu.ProfileList.ProfileSidebar, Assembly-CSharp", true);
                var sidebar = instance.GetComponentInChildren(sidebarType, true);
                var rows = ((GameObject)sidebarType.GetField("_sidebarContent", INSTANCE).GetValue(sidebar)).transform;
                var flamLayout = rows.Find("Flam Layout");
                var dropdownType = ((Component)sidebarType.GetField("_flamLayoutDropdown", INSTANCE).GetValue(sidebar)).GetType();
                var value = dropdownType.GetProperty("value");
                var first = new YargProfile { GameMode = GameMode.EliteDrums };
                var second = new YargProfile { GameMode = GameMode.EliteDrums, FlatFlamStyle = EliteFlatFlamStyle.CenterBandRegular };

                void Show(YargProfile profile)
                {
                    sidebarType.GetField("_profile", INSTANCE).SetValue(sidebar, profile);
                    sidebarType.GetMethod("EnableSettingsForGameMode", INSTANCE).Invoke(sidebar, null);
                }

                Show(first);
                var row = rows.Find(nameof(YargProfile.FlatFlamStyle));
                Assert.That(row, Is.Not.Null);
                Assert.That(row.gameObject.activeSelf, Is.False);
                Assert.That(row.GetSiblingIndex(), Is.EqualTo(flamLayout.GetSiblingIndex() + 1));
                var dropdown = row.GetComponentInChildren(dropdownType, true);
                Assert.That(((IList)dropdownType.GetProperty("options").GetValue(dropdown)).Count, Is.EqualTo(3));
                value.SetValue(dropdown, (int)EliteFlatFlamStyle.CenterBandWide);
                Assert.That(first.FlatFlamStyle, Is.EqualTo(EliteFlatFlamStyle.CenterBandWide));
                Assert.That(first.FlamLayout, Is.EqualTo(DrumFlamLayout.V));

                Show(second);
                Assert.That(value.GetValue(dropdown), Is.EqualTo((int)EliteFlatFlamStyle.CenterBandRegular));
                value.SetValue(dropdown, (int)EliteFlatFlamStyle.Classic);
                Assert.That(second.FlatFlamStyle, Is.EqualTo(EliteFlatFlamStyle.Classic));
                Assert.That(first.FlatFlamStyle, Is.EqualTo(EliteFlatFlamStyle.CenterBandWide));
                foreach (var mode in new[] { GameMode.FourLaneDrums, GameMode.FiveLaneDrums })
                {
                    second.GameMode = mode;
                    Show(second);
                    Assert.That(row.gameObject.activeSelf, Is.False);
                    Assert.That(flamLayout.gameObject.activeSelf, Is.True);
                }

                Show(first);
                Assert.That(row.gameObject.activeSelf, Is.False);
                Assert.That(row.GetSiblingIndex(), Is.EqualTo(flamLayout.GetSiblingIndex() + 1));
                Assert.That(value.GetValue(dropdown), Is.EqualTo((int)EliteFlatFlamStyle.CenterBandWide));
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        [Test]
        public void HatForgivenessWindowsFollowTheSelectedProfile()
        {
            var host = new GameObject("Pedal settings test");
            host.SetActive(false);
            try
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Menu/ProfileList/ProfileListMenu.prefab");
                var instance = UnityEngine.Object.Instantiate(prefab, host.transform);
                var type = Type.GetType("YARG.Menu.ProfileList.ProfileSidebar, Assembly-CSharp", true);
                var sidebar = instance.GetComponentInChildren(type, true);
                var rows = ((GameObject)type.GetField("_sidebarContent", INSTANCE).GetValue(sidebar)).transform;
                var dropdown = type.GetField("_flamLayoutDropdown", INSTANCE).FieldType;
                var value = dropdown.GetProperty("value");
                void Show(YargProfile profile)
                {
                    type.GetField("_profile", INSTANCE).SetValue(sidebar, profile);
                    type.GetMethod("RefreshPedalJudging", INSTANCE).Invoke(sidebar, null);
                }

                var first = new YargProfile { GameMode = GameMode.EliteDrums };
                var second = new YargProfile { GameMode = GameMode.EliteDrums };
                Show(first);
                var row = rows.Find(nameof(YargProfile.HiHatClosureWindowMs));
                Assert.That(row, Is.Not.Null);
                var menu = Type.GetType("YARG.Menu.HighwayConfiguration.EliteDrumsLayoutMenu, Assembly-CSharp", true);
                var grouped = menu.GetMethod("IsMoreSetting", BindingFlags.NonPublic | BindingFlags.Static);
                Assert.That(grouped.Invoke(null, new object[] { row.name }), Is.True);
                var pairing = row.GetComponentInChildren(dropdown, true);
                var early = rows.Find(nameof(YargProfile.HatClatterEarlyMs)).GetComponentInChildren(dropdown, true);
                var late = rows.Find(nameof(YargProfile.HatClatterLateMs)).GetComponentInChildren(dropdown, true);
                value.SetValue(pairing, 9);
                value.SetValue(early, 1);
                value.SetValue(late, 21);
                Assert.That(first.HiHatClosureWindowMs, Is.EqualTo(45));
                Assert.That(first.HatClatterEarlyMs, Is.Zero);
                Assert.That(first.HatClatterLateMs, Is.EqualTo(100));
                Show(second);
                Assert.That(value.GetValue(pairing), Is.Zero);
                Assert.That(value.GetValue(early), Is.Zero);
                Assert.That(value.GetValue(late), Is.Zero);
                Show(first);
                Assert.That(value.GetValue(pairing), Is.EqualTo(9));
                value.SetValue(pairing, 0);
                Assert.That(first.HiHatClosureWindowMs, Is.Null);
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        [UnityTest]
        public IEnumerator ActualDropdownCallbacksUpdateOnlyTheCurrentlySelectedProfile()
        {
            var source = PrefabUtility.LoadPrefabContents("Assets/Prefabs/Menu/ProfileList/ProfileListMenu.prefab");
            GameObject host;
            try { source.SetActive(false); host = UnityEngine.Object.Instantiate(source); }
            finally { PrefabUtility.UnloadPrefabContents(source); }
            try
            {
                var sidebarType = Type.GetType("YARG.Menu.ProfileList.ProfileSidebar, Assembly-CSharp", true);
                var sidebar = host.GetComponentInChildren(sidebarType, true);
                var dropdownField = sidebarType.GetField("_flamLayoutDropdown", INSTANCE);
                Assert.That(dropdownField, Is.Not.Null, "Every drum profile needs an independent flam dropdown.");
                var dropdown = (Component)dropdownField.GetValue(sidebar);
                Assert.That(dropdown, Is.Not.Null);
                var refresh = sidebarType.GetMethod("RefreshFlamLayoutDropdown", INSTANCE);
                Assert.That(refresh, Is.Not.Null);
                var layout = typeof(YargProfile).GetProperty("FlamLayout");
                Assert.That(layout, Is.Not.Null);
                var first = new YargProfile { GameMode = GameMode.FourLaneDrums };
                var second = new YargProfile { GameMode = GameMode.FiveLaneDrums };
                var selection = dropdown.GetType().GetProperty("value");
                sidebarType.GetField("_profile", INSTANCE).SetValue(sidebar, first);
                refresh.Invoke(sidebar, null);
                selection.SetValue(dropdown, 2);
                Assert.That(layout.GetValue(first).ToString(), Is.EqualTo("Parallel"));
                Assert.That(layout.GetValue(second).ToString(), Is.EqualTo("V"));

                sidebarType.GetField("_profile", INSTANCE).SetValue(sidebar, second);
                refresh.Invoke(sidebar, null);
                selection.SetValue(dropdown, 1);
                Assert.That(layout.GetValue(first).ToString(), Is.EqualTo("Parallel"));
                Assert.That(layout.GetValue(second).ToString(), Is.EqualTo("Bucket"));
                Assert.That(first.StarPowerActivationType, Is.EqualTo(StarPowerActivationType.RightmostNote));
                Assert.That(second.StarPowerActivationType, Is.EqualTo(StarPowerActivationType.RightmostNote));
                yield return null;
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }
    }
}
