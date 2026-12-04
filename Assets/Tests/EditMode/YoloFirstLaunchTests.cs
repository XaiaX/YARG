using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;

namespace YARG.Tests.EditMode
{
    public sealed class YoloFirstLaunchTests
    {
        private string _root;
        private void Write(string path, string value)
        {
            path = Path.Combine(_root, path);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, value);
        }

        private void Initialize() => Type.GetType("YARG.Helpers.YoloFirstLaunch, Assembly-CSharp", true)
            .GetMethod("Initialize", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { _root });

        [SetUp]
        public void SetUp() => _root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown() => Directory.Delete(_root, true);

        [Test]
        public void NightlyProfilesKeepPresetIdsAndAssetsAndAreCopiedOnlyOnce()
        {
            foreach (var name in new[] { "settings.json", "profiles/profiles.json", "profiles/bindings.json",
                         "custom/colors/profile.json", "custom/elite-colors/id.json", "custom/highwayPresets/image/bg.png" })
                Write("nightly/" + name, name);
            Write("release/settings.json", "other");
            Write("yolo/logs/session.log", "log");
            Initialize();
            Assert.That(File.ReadAllText(Path.Combine(_root, "yolo/custom/highwayPresets/image/bg.png")),
                Is.EqualTo("custom/highwayPresets/image/bg.png"));
            Assert.That(File.ReadAllText(Path.Combine(_root, "yolo/custom/elite-colors/id.json")),
                Is.EqualTo("custom/elite-colors/id.json"));
            Write("yolo/settings.json", "edited");
            Initialize();
            Assert.That(File.ReadAllText(Path.Combine(_root, "yolo/settings.json")), Is.EqualTo("edited"));
            Assert.That(File.ReadAllText(Path.Combine(_root, "nightly/settings.json")), Is.EqualTo("settings.json"));
        }

        [Test]
        public void EmptyNightlyFallsBackToRelease()
        {
            Write("nightly/logs/run.log", "log");
            Write("release/profiles/bindings.json", "release");
            Initialize();
            Assert.That(File.ReadAllText(Path.Combine(_root, "yolo/profiles/bindings.json")), Is.EqualTo("release"));
        }

        [Test]
        public void ExistingPresetProtectsEntireConfiguration()
        {
            Write("yolo/custom/colors/mine.json", "mine");
            Write("nightly/settings.json", "nightly");
            Initialize();
            Assert.That(File.Exists(Path.Combine(_root, "yolo/settings.json")), Is.False);
        }

        [Test]
        public void EmptyFirstRunDoesNotImportSettingsOnALaterLaunch()
        {
            Initialize();
            Write("nightly/settings.json", "later");
            Initialize();
            Assert.That(File.Exists(Path.Combine(_root, "yolo/settings.json")), Is.False);
        }

        [Test]
        public void InterruptedPublishResumesWithoutRecopyingTheSource()
        {
            Write("yolo/profiles/profiles.json", "already moved");
            Write("yolo/.configuration-ready/settings.json", "snapshot");
            Write("nightly/settings.json", "changed since snapshot");
            Initialize();
            Assert.That(File.ReadAllText(Path.Combine(_root, "yolo/settings.json")), Is.EqualTo("snapshot"));
            Assert.That(File.ReadAllText(Path.Combine(_root, "yolo/profiles/profiles.json")), Is.EqualTo("already moved"));
        }
    }
}
