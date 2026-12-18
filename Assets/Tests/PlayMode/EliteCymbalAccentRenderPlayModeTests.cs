using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using YARG.Core;
using YARG.Core.Game;

namespace YARG.Tests.PlayMode
{
    /// <summary>Exercises the authored Elite cymbal-accent model in the production preview renderer.</summary>
    public sealed class EliteCymbalAccentRenderPlayModeTests
    {
        private const BindingFlags INSTANCE = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags STATIC = BindingFlags.Static | BindingFlags.Public | BindingFlags.FlattenHierarchy;

        private GameObject _world;
        private object _builder;
        private Component _player;
        private Component _themeManager;
        private bool _ownsThemeManager;
        private RenderTexture _captureTarget;
        private object _originalSettings;
        private bool _originalSettingsInitialized;
        private bool _capturedSettings;
        private bool _ownsAudio;

        private static IEnumerator WaitForRenderedFrame()
        {
            bool rendered = false;
            void OnEndFrame(UnityEngine.Rendering.ScriptableRenderContext context, Camera[] cameras) => rendered = true;
            UnityEngine.Rendering.RenderPipelineManager.endFrameRendering += OnEndFrame;
            try
            {
                for (int frame = 0; frame < 120 && !rendered; frame++) yield return null;
            }
            finally
            {
                UnityEngine.Rendering.RenderPipelineManager.endFrameRendering -= OnEndFrame;
            }
            Assert.That(rendered, Is.True, "A rendered frame must arrive before capture.");
        }

        private static Type Production(string name) => AppDomain.CurrentDomain.GetAssemblies()
            .Select(assembly => assembly.GetType(name)).First(type => type != null);

        private static object Get(object target, string name)
        {
            var property = target.GetType().GetProperty(name, INSTANCE);
            return property != null ? property.GetValue(target) : target.GetType().GetField(name, INSTANCE).GetValue(target);
        }

        private static void Set(object target, string name, object value) =>
            target.GetType().GetProperty(name, INSTANCE).SetValue(target, value);

        private static object Field(object target, string name) => target.GetType().GetField(name, INSTANCE).GetValue(target);

        private static object Call(object target, string name, params object[] args) => target.GetType()
            .GetMethods(INSTANCE).Single(method => method.Name == name && method.GetParameters().Length == args.Length)
            .Invoke(target, args);

        private static object CallStatic(Type type, string name, params object[] args) => type
            .GetMethods(STATIC).Single(method => method.Name == name && method.GetParameters().Length == args.Length)
            .Invoke(null, args);

        [UnitySetUp]
        public IEnumerator SetUpProductionTheme()
        {
            var settingsManager = Production("YARG.Settings.SettingsManager");
            var settingsContainerType = settingsManager.GetNestedType("SettingContainer", BindingFlags.Public);
            var settingsInitialized = settingsContainerType.GetField("IsInitialized", BindingFlags.Public | BindingFlags.Static);
            _originalSettings = settingsManager.GetProperty("Settings").GetValue(null);
            _originalSettingsInitialized = (bool)settingsInitialized.GetValue(null);
            _capturedSettings = true;

            var audioHandler = Production("YARG.Core.Audio.GlobalAudioHandler");
            if (audioHandler.GetField("_instance", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null) == null)
            {
                Production("YARG.Helpers.PathHelper").GetMethod("Init", BindingFlags.Public | BindingFlags.Static)
                    .Invoke(null, null);
                var bassAudioManager = Production("YARG.Audio.BASS.BassAudioManager");
                audioHandler.GetMethod("Initialize", BindingFlags.Public | BindingFlags.Static)
                    .MakeGenericMethod(bassAudioManager).Invoke(null, null);
                _ownsAudio = true;
            }

            if (_originalSettings == null)
            {
                var temporarySettings = Activator.CreateInstance(settingsContainerType);
                settingsManager.GetProperty("Settings").GetSetMethod(true).Invoke(null, new[] { temporarySettings });
                settingsInitialized.SetValue(null, true);
            }

            var themeManagerType = Production("YARG.Themes.ThemeManager");
            _themeManager = (Component)themeManagerType.GetProperty("Instance", STATIC).GetValue(null);
            if (_themeManager == null)
            {
                _themeManager = new GameObject("Cymbal accent render test ThemeManager").AddComponent(themeManagerType);
                _ownsThemeManager = true;
            }
            yield return null;
            Assert.That(themeManagerType.GetProperty("Instance", STATIC).GetValue(null), Is.SameAs(_themeManager),
                "The production ThemeManager must load the real default note theme.");
            var presetType = Production("YARG.Themes.ThemePreset");
            var visualStyleType = Production("YARG.Themes.VisualStyle");
            var defaultPreset = presetType.GetField("Default", STATIC).GetValue(null);
            var eliteStyle = Enum.Parse(visualStyleType, "EliteDrums");
            Assert.That(Call(_themeManager, "GetThemeContainer", defaultPreset, eliteStyle), Is.Not.Null);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_world != null && _captureTarget != null)
            {
                // Detach the owned target from the preview cameras (including HighwayCameraRendering)
                // before either side is destroyed, in the production menu's cleanup order.
                CallStatic(Production("YARG.Helpers.CameraPreviewTexture"), "ClearOwnedPreviewTargets",
                    _world.transform, _captureTarget);
            }
            if (_world != null) UnityEngine.Object.Destroy(_world);
            if (_captureTarget != null)
            {
                CallStatic(Production("YARG.Helpers.CameraPreviewTexture"), "ReleaseOwnedPreviewTexture",
                    _captureTarget);
            }
            _captureTarget = null;
            _world = null;
            yield return null;
            if (_ownsThemeManager && _themeManager != null)
            {
                UnityEngine.Object.Destroy(_themeManager.gameObject);
                yield return null;
            }
            _themeManager = null;
            _ownsThemeManager = false;

            if (_capturedSettings)
            {
                var settingsManager = Production("YARG.Settings.SettingsManager");
                var settingsContainerType = settingsManager.GetNestedType("SettingContainer", BindingFlags.Public);
                settingsManager.GetProperty("Settings").GetSetMethod(true).Invoke(null, new[] { _originalSettings });
                settingsContainerType.GetField("IsInitialized", BindingFlags.Public | BindingFlags.Static)
                    .SetValue(null, _originalSettingsInitialized);
                _capturedSettings = false;
            }

            if (_ownsAudio)
            {
                Production("YARG.Core.Audio.GlobalAudioHandler").GetMethod("Close", BindingFlags.Public | BindingFlags.Static)
                    .Invoke(null, null);
                _ownsAudio = false;
            }
        }

        private IEnumerator BuildElitePreview(bool? experimentalCymbals, int laneCount, EliteDrumsLayoutPreset layout = null,
            string flatFlamStyle = null, GameMode gameMode = GameMode.EliteDrums, YargProfile highwayProfile = null, bool fiesta = false, string themeName = null)
        {
            _world = new GameObject("Elite highway preview");
            var previewBuilderType = Production("YARG.Settings.Metadata.TrackPreviewBuilder");
            Func<string, GameObject> loadAsset = address =>
            {
                Assert.That(address, Is.EqualTo("SettingPreviews/TrackPreview"));
                return AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/SettingPreviews/Track/TrackPreview.prefab");
            };
            _builder = Activator.CreateInstance(previewBuilderType, new object[] { false, false, false, loadAsset });
            Set(_builder, "StartingGameMode", gameMode);
            if (themeName is "Circular" or "YARG on Fire")
                Set(_builder, "ThemeOverride", ((IEnumerable)Production("YARG.Themes.ThemePreset").GetField("Defaults", STATIC)
                    .GetValue(null)).Cast<BasePreset>().Single(t => t.Name.StartsWith(themeName, StringComparison.Ordinal)));
            else if (fiesta || themeName != null)
                Set(_builder, "ThemeOverride", Production("YARG.Themes.ThemePreset").GetField(themeName ?? "FourteenNightFiesta", STATIC).GetValue(null));
            Set(_builder, "EliteHighwayProfile", highwayProfile);
            if (experimentalCymbals.HasValue)
                Set(_builder, "UseVolumeCymbals", experimentalCymbals.Value);
            if (flatFlamStyle != null)
            {
                var property = previewBuilderType.GetProperty("FlatFlamStyle");
                Assert.That(property, Is.Not.Null, "The layout preview must receive the profile's flat flam choice.");
                property.SetValue(_builder, Enum.Parse(property.PropertyType, flatFlamStyle));
            }
            Set(_builder, "EliteLayoutOverride", layout ?? (laneCount switch
            {
                5 => EliteDrumsLayoutPreset.Compact,
                8 => EliteDrumsLayoutPreset.Full,
                10 => TenLaneLayout(),
                _ => throw new ArgumentOutOfRangeException(nameof(laneCount))
            }));
            var buildTask = Call(_builder, "BuildPreviewWorld", _world.transform);
            var awaiter = buildTask.GetType().GetMethod("GetAwaiter").Invoke(buildTask, null);
            awaiter.GetType().GetMethod("GetResult", Type.EmptyTypes).Invoke(awaiter, null);

            yield return null;
            var playerType = Production("YARG.Settings.Preview.FakeTrackPlayer");
            _player = _world.GetComponentInChildren(playerType, true);
            Assert.That(_player, Is.Not.Null, "TrackPreviewBuilder must instantiate its production FakeTrackPlayer.");
            if (gameMode == GameMode.EliteDrums)
                Assert.That(Get(Get(_player, "CurrentGameModeInfo"), "LaneCount"), Is.EqualTo(laneCount),
                    "The preview must resolve the requested layout.");
            ((Behaviour)_player).enabled = false;
        }

        private void SpotlightOpenHat(string strength, bool starPower)
        {
            var dynamics = Enum.Parse(Production("YARG.Themes.ThemeNoteType"), strength);
            var descriptor = CallStatic(Production("YARG.Settings.Preview.EliteDrumsFakeNoteGenerator"),
                "Describe", EliteDrumsColorRole.HatOpen, dynamics);
            Call(_builder, "SpotlightEliteRole", EliteDrumsColorRole.HatOpen, starPower, descriptor);
        }

        [UnityTest]
        public IEnumerator ProfileHighwayPreviewHonorsSplitRowsAndExplicitMarkerFrequency(
            [ValueSource(nameof(PreviewArrangements))] EliteRowArrangement arrangement)
        {
            var profile = new YargProfile
            {
                EliteRows = arrangement, MoveThinBands = true, MarkerFrequency = EliteMarkerFrequency.Always
            };
            yield return BuildElitePreview(true, 5, highwayProfile: profile);
            Call(_player, "Advance", .25d);
            Call(_player, "Advance", .25d);
            if (arrangement == EliteRowArrangement.Single)
            {
                Assert.That(Field(_player, "_splitFrets"), Is.Null);
                var markers = (Component)Field(_player, "_previewDots");
                Assert.That(markers.GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.Positive);
            }
            else
            {
                Assert.That(Field(_player, "_previewDots"), Is.Null);
                var frets = (Component)Field(_player, "_splitFrets");
                Assert.That(frets.gameObject.activeInHierarchy, Is.True);
                Assert.That(Get(Get(_player, "PreviewRows"), "ThinBands"), Is.True);
                var receptors = (IDictionary)Field(frets, "_frets");
                var front = (Component)receptors[(int)YARG.Core.Chart.EliteDrumNote.EliteDrumPad.Tom1];
                var rear = (Component)receptors[(int)YARG.Core.Chart.EliteDrumNote.EliteDrumPad.LeftCrash];
                if (arrangement == EliteRowArrangement.Triangles)
                    Assert.That(rear.transform.localPosition.z, Is.EqualTo(front.transform.localPosition.z));
                else
                    Assert.That(rear.transform.localPosition.z, Is.GreaterThan(front.transform.localPosition.z));
            }
        }

        private static readonly (int Lanes, bool Fiesta, bool Move, bool Triangles)[] SplitBoards =
        {
            (5, false, false, true), (5, true, false, true), (5, false, true, true), (5, true, true, true),
            (8, false, false, true), (8, true, true, true),
            (5, false, false, false), (5, true, false, false), (5, false, true, false), (5, true, true, false)
        };

        [UnityTest]
        public IEnumerator SplitCollisionOnHighway([ValueSource(nameof(SplitBoards))] (int Lanes, bool Fiesta, bool Move, bool Triangles) board)
        {
            var profile = new YargProfile
            {
                EliteRows = board.Triangles ? EliteRowArrangement.Triangles : EliteRowArrangement.ThinBands,
                FullRowHiHat = true, MoveThinBands = board.Move,
                ReduceTriangleGems = true, AutomaticFretColors = true
            };
            yield return BuildElitePreview(true, board.Lanes, highwayProfile: profile, fiesta: board.Fiesta);
            Set(_player, "AutomaticFretColors", true);
            Call(_player, "RefreshColors", ColorProfile.Fiesta);
            var frets = Field(_player, "_splitFrets");
            Assert.That(Get(frets, "ThinBandDivider") == null, Is.EqualTo(board.Triangles));
            var receptors = (IDictionary) Field(frets, "_frets");
            var tom = ((Component) receptors[(int) YARG.Core.Chart.EliteDrumNote.EliteDrumPad.Tom2]).transform;
            var ride = ((Component) receptors[(int) YARG.Core.Chart.EliteDrumNote.EliteDrumPad.Ride]).transform;
            float Gap() => Mathf.Abs(tom.localPosition.x - ride.localPosition.x);
            float rest = Gap();
            var pool = Field(_player, "_notePool");
            Call(pool, "ReturnAllObjects");
            ((IList) Field(_player, "_layoutOnsets")).Clear();
            var generator = Production("YARG.Settings.Preview.EliteDrumsFakeNoteGenerator");
            double arrival = (double) Get(_player, "PreviewTime") + .30d;
            var data = (IList) Activator.CreateInstance(_player.GetType().GetMethod("PlanPreviewChord", INSTANCE)
                .GetParameters()[0].ParameterType);
            foreach (var role in new[] { EliteDrumsColorRole.Tom2, EliteDrumsColorRole.Ride })
            {
                var descriptor = CallStatic(generator, "Describe", role, Enum.Parse(Production("YARG.Themes.ThemeNoteType"), "Normal"));
                data.Add(CallStatic(generator, "CreateRoleNote", arrival, descriptor));
            }
            Call(_player, "PlanPreviewChord", data);
            foreach (var note in data) Call(_player, "SpawnNote", note);
            var notes = ((IEnumerable) Get(pool, "AllSpawned")).Cast<Component>().ToArray();
            Assert.That(notes.Length, Is.EqualTo(2));
            var directory = Environment.GetEnvironmentVariable("YARG_TRIANGLE_CAPTURES");
            foreach (double remaining in new[] { .30d, .15d, .04d })
            {
                Set(_player, "PreviewTime", arrival - remaining);
                Call(frets, "UpdateThinBands", Get(_player, "PreviewRows"), arrival - remaining);
                string path = string.IsNullOrEmpty(directory) ? null :
                    Path.Combine(directory, $"{profile.EliteRows}-{board.Lanes}-{board.Fiesta}-{board.Move}-{Math.Round(remaining * 100)}.png");
                yield return AssertChordVisible(notes, path, true);
            }
            if (board.Lanes == 5)
            {
                float separation = Mathf.Abs(notes[0].transform.localPosition.x - notes[1].transform.localPosition.x);
                float minimum = board.Triangles ? rest * 5f / 3f : rest * (board.Move ? 1.2f : 2f);
                Assert.That(separation, Is.GreaterThanOrEqualTo(minimum - .0001f));
            }
            if (board.Lanes == 5 && profile.MoveThinBands) Assert.That(Gap(), Is.GreaterThan(rest * 1.2f));
            else Assert.That(Gap(), Is.EqualTo(rest).Within(.0001f));
        }

        [UnityTest]
        public IEnumerator SplitHatOccupiesBothRowsAtGameplayScale([ValueSource(nameof(HatPreviewLanes))] int lanes)
        {
            var profile = new YargProfile { EliteRows = EliteRowArrangement.ThinBands, FullRowHiHat = true,
                CymbalsLeftOfDrums = true };
            yield return BuildElitePreview(true, lanes, highwayProfile: profile, fiesta: true);
            Call(_builder, "SpotlightEliteRole", EliteDrumsColorRole.HatClosed, false, null);
            Call(_player, "Advance", .21d);
            var pool = Field(_player, "_notePool");
            var notes = ((IEnumerable)Get(pool, "AllSpawned")).Cast<Component>().ToArray();
            Assert.That(notes.Length, Is.Positive);
            yield return AssertChordVisible(notes, Path.Combine(Path.GetTempPath(), $"elite-split-hat-{lanes}.png"));
            var frets = (IDictionary)Field(Field(_player, "_splitFrets"), "_frets");
            var hat = (Component)frets[(int)YARG.Core.Chart.EliteDrumNote.EliteDrumPad.HiHat];
            Assert.That(hat.transform.localPosition.z, Is.EqualTo(0f).Within(.00001f));
        }

        [UnityTest]
        public IEnumerator ClickingRenderedEliteFretPreviewsItsNotesAndPauseHoldsFrame(
            [ValueSource(nameof(PreviewArrangements))] EliteRowArrangement arrangement)
        {
            var profile = new YargProfile { EliteRows = arrangement };
            yield return BuildElitePreview(true, 5, highwayProfile: profile, fiesta: true);
            var targets = Production("YARG.Helpers.CameraPreviewTexture");
            _captureTarget = (RenderTexture)CallStatic(targets, "CreateOwnedPreviewTexture", 1280, 720, "Pick a fret");
            CallStatic(targets, "SetOwnedPreviewTargets", _world.transform, _captureTarget);
            var camera = _world.GetComponentInChildren(Production("YARG.Gameplay.Visuals.HighwayCameraRendering")).GetComponent<Camera>();
            yield return WaitForRenderedFrame();
            var frets = Field(_player, arrangement == EliteRowArrangement.Single ? "_fretArray" : "_splitFrets");
            Transform fret = arrangement == EliteRowArrangement.Single ? ((Transform[])Get(frets, "PreviewColumns"))[2]
                : ((Component)((IDictionary)Field(frets, "_frets"))[(int)YARG.Core.Chart.EliteDrumNote.EliteDrumPad.LeftCrash]).transform;
            camera.Render();
            var frame = ReadFrame(_captureTarget);
            fret.gameObject.SetActive(false);
            camera.Render();
            var withoutFret = ReadFrame(_captureTarget);
            fret.gameObject.SetActive(true);
            var pixels = Enumerable.Range(0, frame.Length).Where(i =>
                Math.Abs(frame[i].b - withoutFret[i].b) + Math.Abs(frame[i].r - withoutFret[i].r) > 40).ToArray();
            Assert.That(pixels.Length, Is.GreaterThan(10));
            var point = new Vector2((float)pixels.Average(i => i % 1280 + .5) / 1280,
                (float)pixels.Average(i => i / 1280 + .5) / 720);
            if (arrangement == EliteRowArrangement.Triangles)
            {
                var band = fret.Find("Strike band");
                point = (Vector2) Call(camera.GetComponent(Production("YARG.Gameplay.Visuals.HighwayCameraRendering")),
                    "CurvedWorldToViewport", band.TransformPoint(new Vector3(.32f, .4f, -.38f)), 0);
            }
            var image = new GameObject("Preview control", typeof(UnityEngine.UI.RawImage)).GetComponent<UnityEngine.UI.RawImage>();
            var canvas = new GameObject("Inspection canvas", typeof(Canvas)).GetComponent<Canvas>();
            canvas.transform.SetParent(_world.transform, false);
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            image.transform.SetParent(canvas.transform, false);
            image.rectTransform.sizeDelta = new Vector2(480f, 320f);
            image.uvRect = new Rect(.1f, 0f, .8f, .8f);
            Canvas.ForceUpdateCanvases();
            image.texture = _captureTarget;
            Call(_builder, "AttachPreviewControls", image, AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Prefabs/Menu/Common/Buttons/SmallRoundButton.prefab"));
            var local = Rect.NormalizedToPoint(image.rectTransform.rect, Rect.PointToNormalized(image.uvRect, point));
            var screen = RectTransformUtility.WorldToScreenPoint(null, image.rectTransform.TransformPoint(local));
            var click = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current)
                { position = screen, button = UnityEngine.EventSystems.PointerEventData.InputButton.Left };
            UnityEngine.EventSystems.ExecuteEvents.Execute(image.gameObject, click, UnityEngine.EventSystems.ExecuteEvents.pointerClickHandler);
            var samples = ((IEnumerable)Field(_player, "_fretSamples")).Cast<object>().ToArray();
            var roles = samples.Select(n => (EliteDrumsColorRole)Get(Get(n, "EliteDescriptor"), "Role")).Distinct();
            Assert.That(roles, Is.EquivalentTo(arrangement == EliteRowArrangement.Single
                ? new[] { EliteDrumsColorRole.Tom1, EliteDrumsColorRole.LeftCrash } : new[] { EliteDrumsColorRole.LeftCrash }));
            Assert.That(samples.Count(n => (bool)Get(n, "EliteFlatFlam")), Is.EqualTo(samples.Length / 3));

            var pause = image.GetComponentInChildren<UnityEngine.UI.Button>();
            pause.onClick.Invoke();
            Assert.That(image.texture, Is.Not.SameAs(_captureTarget));
            double frozen = (double)Get(_player, "PreviewTime");
            Call(_player, "Advance", .3d);
            Assert.That(Get(_player, "PreviewTime"), Is.EqualTo(frozen));
            pause.onClick.Invoke();
            Assert.That(image.texture, Is.SameAs(_captureTarget));
            Call(_player, "Advance", .3d);
            Assert.That((double)Get(_player, "PreviewTime"), Is.GreaterThan(frozen));
        }

        private static readonly EliteRowArrangement[] PreviewArrangements =
            { EliteRowArrangement.Single, EliteRowArrangement.ThinBands, EliteRowArrangement.Triangles };

        private static readonly int[] HatPreviewLanes = { 5, 8 };

        [UnityTest]
        public IEnumerator EliteDrumsAboveKick([ValueSource(nameof(HatPreviewLanes))] int lanes)
        {
            yield return BuildElitePreview(false, lanes, themeName: "Elite");
            Call(_player, "RefreshColors", ColorProfile.Elite);
            var generator = Production("YARG.Settings.Preview.EliteDrumsFakeNoteGenerator");
            var pool = Field(_player, "_notePool");
            Call(pool, "ReturnAllObjects");
            foreach (var role in new[] { EliteDrumsColorRole.Kick, EliteDrumsColorRole.Snare,
                         EliteDrumsColorRole.Tom1, EliteDrumsColorRole.RightCrash })
            {
                var descriptor = CallStatic(generator, "Describe", role, Enum.Parse(Production("YARG.Themes.ThemeNoteType"), "Normal"));
                Call(_player, "SpawnNote", CallStatic(generator, "CreateRoleNote", (double)Get(_player, "PreviewTime")+.12d, descriptor));
            }
            var notes = ((IEnumerable)Get(pool, "AllSpawned")).Cast<Component>().ToArray();
            var output = Environment.GetEnvironmentVariable("YARG_ELITE_CYLINDER_CAPTURES");
            yield return AssertChordVisible(notes, string.IsNullOrEmpty(output) ? null : Path.Combine(output, lanes+"-kick-clear.png"));
            var crash = notes.Single(n => Get(Get(Get(n, "NoteRef"), "EliteDescriptor"), "Role").Equals(EliteDrumsColorRole.RightCrash));
            var baseRenderer = crash.GetComponentsInChildren<MeshRenderer>().Single(r => r.name == "Base");
            StringAssert.StartsWith("EliteVolumeCymbalBase", baseRenderer.sharedMaterials[0].name);
            var top = crash.GetComponentsInChildren<MeshRenderer>().Single(r => r.name == "Top");
            Assert.That(top.sharedMaterials[0].shader.name, Is.EqualTo("YARG/Elite/Cylinder"));
            foreach (var note in notes)
            {
                var data = Get(note, "NoteRef");
                data.GetType().GetField("ForceStarPower").SetValue(data, true);
                Call(note, "OnSettingChanged");
            }
            yield return AssertChordVisible(notes, string.IsNullOrEmpty(output) ? null : Path.Combine(output, lanes+"-kick-clear-star.png"));
            foreach (var note in notes)
            foreach (var filter in note.GetComponentsInChildren<MeshFilter>().Where(f => f.name == "Drum"))
            {
                var toHighway = note.transform.parent.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                Assert.That(filter.sharedMesh.vertices.Min(v => toHighway.MultiplyPoint3x4(v).y),
                    Is.GreaterThan(.039f), "Drum base clears the highest accent kick surface");
            }
        }

        [UnityTest]
        public IEnumerator EliteNeutralRollContrast([ValueSource(nameof(HatPreviewLanes))] int lanes)
        {
            yield return BuildElitePreview(false, lanes, themeName: "Elite");
            Call(_player, "RefreshColors", ColorProfile.Elite);
            var pool = Field(_player, "_notePool");
            Call(pool, "ReturnAllObjects");
            var generator = Production("YARG.Settings.Preview.EliteDrumsFakeNoteGenerator");
            var normal = Enum.Parse(Production("YARG.Themes.ThemeNoteType"), "Normal");
            double start = (double)Get(_player, "PreviewTime") + .12d;
            for (int i = 0; i < 10; i++)
            foreach (var role in new[] { EliteDrumsColorRole.Snare, EliteDrumsColorRole.Kick })
            {
                var descriptor = CallStatic(generator, "Describe", role, normal);
                Call(_player, "SpawnNote", CallStatic(generator, "CreateRoleNote", start + i * .045d, descriptor));
            }
            var notes = ((IEnumerable)Get(pool, "AllSpawned")).Cast<Component>().ToArray();
            var output = Environment.GetEnvironmentVariable("YARG_ELITE_CYLINDER_CAPTURES");
            var profile = (ColorProfile)ColorProfile.Elite.CopyWithNewName("Kick contrast test");
            foreach (int glow in new[] { 0, 1 })
            {
                profile.EliteDrums.NormalKickGlow = glow;
                Call(_player, "RefreshColors", profile);
                yield return AssertChordVisible(notes, string.IsNullOrEmpty(output) ? null :
                    Path.Combine(output, $"{lanes}-neutral-roll-{glow}.png"), preserveTimes: true);
            }
        }

        [UnityTest]
        public IEnumerator EliteGhostStripPreview([ValueSource(nameof(GuitarGlowThemes))] string theme,
            [Values("Classic", "CenterBandWide")] string flatStyle)
        {
            yield return BuildElitePreview(false, 5, flatFlamStyle: flatStyle, themeName: theme);
            var pool = Field(_player, "_notePool");
            var noteType = Production("YARG.Themes.ThemeNoteType");
            var profile = new ColorProfile("Ghost strips");
            foreach (bool star in new[] { false, true })
            foreach (string form in new[] { "Single", "Nonflat", "Flat" })
            {
                Call(pool, "ReturnAllObjects");
                var descriptor = CallStatic(Production("YARG.Settings.Preview.EliteDrumsFakeNoteGenerator"),
                    "Describe", EliteDrumsColorRole.Snare, Enum.Parse(noteType, "Ghost"));
                Call(_builder, "SpotlightEliteRole", EliteDrumsColorRole.Snare, star, descriptor);
                Call(_player, "Advance", .21d);
                var gem = ((IEnumerable)Get(pool, "AllSpawned")).Cast<Component>().Single();
                var data = Get(gem, "NoteRef");
                data.GetType().GetField("EliteHandFlam").SetValue(data, form != "Single");
                data.GetType().GetField("EliteFlatFlam").SetValue(data, form == "Flat");
                Call(gem, "OnSettingChanged");
                yield return AssertChordVisible(new[] { gem });
                var camera = _world.GetComponentInChildren(Production("YARG.Gameplay.Visuals.HighwayCameraRendering")).GetComponent<Camera>();
                Color32[] Capture(float value)
                {
                    profile.EliteDrums.GhostStripEmission = value;
                    Call(_player, "RefreshColors", profile);
                    camera.Render();
                    return ReadFrame(_captureTarget);
                }
                var low = Capture(0);
                var high = Capture(1);
                var restored = Capture(0);
                Assert.That(restored.SequenceEqual(low), Is.True);
                int brighter = Enumerable.Range(0, low.Length).Count(i => high[i].r - low[i].r > 12);
                if (theme == "Elite") Assert.That(high.SequenceEqual(low), Is.True);
                else Assert.That(brighter, Is.GreaterThan(12), $"{theme} {form} star={star}");
            }
        }

        [UnityTest]
        public IEnumerator EliteCylinderHighway([ValueSource(nameof(HatPreviewLanes))] int lanes)
        {
            yield return BuildElitePreview(false, lanes, themeName: "Elite");
            var pool = Field(_player, "_notePool");
            var noteType = Production("YARG.Themes.ThemeNoteType");
            string output = Environment.GetEnvironmentVariable("YARG_ELITE_CYLINDER_CAPTURES");
            foreach (string strength in new[] { "Normal", "Ghost", "Accent" })
            foreach (string form in new[] { "Single", "Nonflat", "Flat" })
            {
                Call(pool, "ReturnAllObjects");
                var descriptor = CallStatic(Production("YARG.Settings.Preview.EliteDrumsFakeNoteGenerator"),
                    "Describe", EliteDrumsColorRole.Snare, Enum.Parse(noteType, strength));
                Call(_builder, "SpotlightEliteRole", EliteDrumsColorRole.Snare, lanes == 8, descriptor);
                Call(_player, "Advance", .21d);
                var gem = ((IEnumerable)Get(pool, "AllSpawned")).Cast<Component>().Single();
                var data = Get(gem, "NoteRef");
                data.GetType().GetField("EliteHandFlam").SetValue(data, form != "Single");
                data.GetType().GetField("EliteFlatFlam").SetValue(data, form == "Flat");
                Call(gem, "OnSettingChanged");
                var mesh = gem.GetComponentsInChildren<MeshFilter>().Single(f => f.name == "Drum").sharedMesh;
                Assert.That(mesh.name, Is.EqualTo(form + (strength == "Normal" ? "Neutral" : strength)));
                int tris = Enumerable.Range(0,mesh.subMeshCount).Sum(i => (int)mesh.GetIndexCount(i) / 3);
                int expected = form switch
                {
                    "Single" => strength == "Accent" ? 712 : strength == "Normal" ? 692 : 652,
                    "Flat" => strength == "Accent" ? 1242 : strength == "Normal" ? 1222 : 1142,
                    _ => strength == "Accent" ? 1310 : strength == "Normal" ? 1302 : 1222
                };
                Assert.That(tris, Is.EqualTo(expected));
                if (form == "Single" && strength == "Normal")
                {
                    Assert.That(mesh.bounds.max.y, Is.EqualTo(.1829f).Within(.001f), "Two-thirds-height neutral drum on its full-height base");
                    Assert.That(mesh.bounds.size.x, Is.LessThan(.36f), "Compact lane clearance");
                }
                var path = string.IsNullOrEmpty(output) ? null : Path.Combine(output, $"{lanes}-{form}-{strength}.png");
                yield return AssertChordVisible(new[] { gem }, path);
                if (form == "Single" && strength == "Normal")
                {
                    var settings = Production("YARG.Settings.SettingsManager").GetProperty("Settings").GetValue(null);
                    var center = Get(settings, "EliteDrumInnerCircleFinish");
                    var saved = Get(center, "Value");
                    try
                    {
                        Set(center, "Value", Enum.Parse(saved.GetType(), "InnerPulse"));
                        var camera = _world.GetComponentInChildren(Production("YARG.Gameplay.Visuals.HighwayCameraRendering")).GetComponent<Camera>();
                        camera.Render();
                        var before = ReadFrame(_captureTarget);
                        yield return new WaitForSecondsRealtime(.35f);
                        camera.Render();
                        var after = ReadFrame(_captureTarget);
                        gem.gameObject.SetActive(false);
                        camera.Render();
                        var empty = ReadFrame(_captureTarget);
                        gem.gameObject.SetActive(true);
                        int Delta(Color32 a, Color32 b) => Math.Max(Math.Abs(a.r-b.r), Math.Max(Math.Abs(a.g-b.g), Math.Abs(a.b-b.b)));
                        int changes = Enumerable.Range(0,before.Length).Count(i =>
                            Delta(before[i],empty[i]) > 12 && Delta(before[i],after[i]) > 4);
                        Assert.That(changes, Is.GreaterThan(8), "Animated neutral playing surface");
                    }
                    finally { Set(center, "Value", saved); }
                }
            }
        }

        [Test]
        public void EliteThemeComposesIndependentModelsAndColors()
        {
            var presets = Production("YARG.Themes.ThemePreset");
            var preset = presets.GetField("Elite", STATIC).GetValue(null);
            var fiesta = presets.GetField("FourteenNightFiesta", STATIC).GetValue(null);
            var style = Production("YARG.Themes.VisualStyle");
            var element = Production("YARG.Gameplay.Visuals.EliteDrumsNoteElement");
            Assert.That(ColorProfile.Elite.Id, Is.Not.EqualTo(ColorProfile.Fiesta.Id));
            Assert.That(ColorProfile.Elite.EliteDrums, Is.Not.SameAs(ColorProfile.Fiesta.EliteDrums));
            Assert.That(ColorProfile.Elite.EliteDrums.Tom1Note, Is.EqualTo(System.Drawing.Color.FromArgb(0xD0, 0xC0, 0)));
            Assert.That(Field(preset, "PreferredColorProfile"), Is.EqualTo(ColorProfile.Elite.Id));
            _world = new GameObject("Elite theme routing");
            _world.SetActive(false);
            _world.AddComponent(element);
            var template = (GameObject)Call(_themeManager, "CreateEliteNotePrefab", preset, _world, false, EliteFlatFlamStyle.Classic);
            var models = template.GetComponentsInChildren(Production("YARG.Themes.ThemeNote"), true);
            Component Model(string type) => models.First(m => Get(m, "NoteType").ToString() == type);
            Assert.That(Model("Normal").GetComponentInChildren<MeshFilter>(true).sharedMesh.name, Is.EqualTo("SingleNeutral"));
            Assert.That(Model("KickFlamAccent").GetComponentInChildren(Production("YARG.Gameplay.Visuals.FiestaKickSlices"),true), Is.Not.Null);
            foreach (string type in new[] { "ClosedHiHat", "OpenHiHatGhost", "CymbalFlamAccent" })
                StringAssert.StartsWith("Volume", Model(type).name);
            StringAssert.StartsWith("HatSplash", Model("HatSplash").name);
            var hat = Model("ClosedHiHat");
            var foot = hat.GetComponentsInChildren<MeshFilter>(true).Single(filter => filter.name == "Base");
            var toModel = hat.transform.worldToLocalMatrix * foot.transform.localToWorldMatrix;
            var baseX = foot.sharedMesh.vertices.Select(v => toModel.MultiplyPoint3x4(v).x).ToArray();
            var drum = Model("Normal").GetComponentInChildren<MeshFilter>(true).sharedMesh;
            Assert.That(baseX.Max() - baseX.Min(), Is.EqualTo(drum.bounds.size.x).Within(.001f),
                "Elite drum and hat bases share the compact-lane footprint");
            foreach (string instrument in new[] { "FiveFretGuitar", "FiveLaneKeys", "FourLaneDrums", "FiveLaneDrums" })
            {
                var instrumentStyle = Enum.Parse(style, instrument);
                var fake = (GameObject)CallStatic(Production("YARG.Settings.Preview.FakeNote"), "CreateFakeNoteFromTheme", preset, instrumentStyle);
                try
                {
                    var groups = fake.GetComponentsInChildren(Production("YARG.Themes.ThemeNote"), true);
                    var normal = groups.First(g => Get(g, "NoteType").ToString() == "Normal");
                    if (instrument.EndsWith("Drums"))
                        Assert.That(normal.GetComponentInChildren<MeshFilter>(true).sharedMesh.name, Is.EqualTo("SingleNeutral"));
                    else
                    {
                        var fiestaFake = (GameObject)CallStatic(Production("YARG.Settings.Preview.FakeNote"), "CreateFakeNoteFromTheme", fiesta, instrumentStyle);
                        try
                        {
                            var expected = fiestaFake.GetComponentsInChildren(Production("YARG.Themes.ThemeNote"),true);
                            foreach (string key in new[] { "Normal", "HOPO", "Tap", "Open", "OpenHOPO" })
                            {
                                Mesh[] Meshes(Component[] notes) => notes.First(g => Get(g,"NoteType").ToString()==key)
                                    .GetComponentsInChildren<MeshFilter>(true).Select(f=>f.sharedMesh).ToArray();
                                CollectionAssert.AreEqual(Meshes(expected), Meshes(groups), instrument+" "+key);
                            }
                        }
                        finally { UnityEngine.Object.Destroy(fiestaFake); }
                    }
                }
                finally { UnityEngine.Object.Destroy(fake); }
            }
        }

        [Test]
        public void FiestaAndRectangularKeepIndependentDrumTemplates()
        {
            var presets = Production("YARG.Themes.ThemePreset");
            var rectangular = presets.GetField("Default", STATIC).GetValue(null);
            var fiesta = presets.GetField("FourteenNightFiesta", STATIC).GetValue(null);
            var styles = Production("YARG.Themes.VisualStyle");
            object Container(object preset, string style) =>
                Call(_themeManager, "GetThemeContainer", preset, Enum.Parse(styles, style));
            foreach (var style in new[] { "EliteDrums", "FourLaneDrums", "FiveLaneDrums", "FiveFretGuitar", "FiveLaneKeys" })
                Assert.That(Container(fiesta, style), Is.Not.SameAs(Container(rectangular, style)), style);
            Assert.That(Container(fiesta, "SixFretGuitar"), Is.SameAs(Container(rectangular, "SixFretGuitar")));

            var element = Production("YARG.Gameplay.Visuals.EliteDrumsNoteElement");
            _world = new GameObject("Unassembled Elite note");
            _world.SetActive(false);
            _world.AddComponent(element);
            GameObject Template(object preset, bool volume, EliteFlatFlamStyle flam) =>
                (GameObject)Call(_themeManager, "CreateEliteNotePrefab", preset, _world, volume, flam);
            Material[] Surfaces(GameObject obj) => obj.GetComponentsInChildren<MeshRenderer>(true)
                .SelectMany(renderer => renderer.sharedMaterials).Distinct().ToArray();

            var reference = Template(rectangular, true, EliteFlatFlamStyle.CenterBandWide);
            var original = Surfaces(reference);
            var dressed = Template(fiesta, false, EliteFlatFlamStyle.Classic);
            Assert.That(dressed, Is.Not.SameAs(reference));
            Assert.That(dressed, Is.SameAs(Template(fiesta, true, EliteFlatFlamStyle.CenterBandWide)));
            Assert.That(Get(dressed.GetComponent(element), "UsesCurrentCymbalFamily"), Is.True);
            Assert.That(Get(dressed.GetComponent(element), "HasCenterBandFlatFlams"), Is.True);
            Assert.That(Surfaces(dressed).Except(original).Any(), Is.True, "Fiesta must supply its own materials.");
            CollectionAssert.AreEqual(original, Surfaces(reference));
        }

        [TestCase("FiveFretGuitar", "FourteenNightFiesta", true)]
        [TestCase("FiveLaneKeys", "FourteenNightFiesta", true)]
        [TestCase("FourLaneDrums", "FourteenNightFiesta", true)]
        [TestCase("FiveLaneDrums", "FourteenNightFiesta", true)]
        [TestCase("EliteDrums", "FourteenNightFiesta", true)]
        [TestCase("EliteDrums", "Default", false)]
        [TestCase("FiveFretGuitar", "Default", false)]
        public void FiestaSingleRowFretsFollowInstrumentAndTheme(string styleName, string theme, bool singleRow)
        {
            var preset = Production("YARG.Themes.ThemePreset").GetField(theme, STATIC).GetValue(null);
            var style = Enum.Parse(Production("YARG.Themes.VisualStyle"), styleName);
            var ordering = new System.Collections.Generic.Dictionary<int, int> { { 1, 0 } };
            _world = new GameObject("Single-row fret test");
            var array = _world.AddComponent(Production("YARG.Gameplay.Visuals.FretArray"));
            var initialize = array.GetType().GetMethods().Single(method => method.Name == "Initialize"
                && method.GetParameters()[0].ParameterType == ordering.GetType());
            initialize.Invoke(array, new object[] { ordering, 1, null,
                new ColorProfile("Frets").FiveFretGuitar, preset, style, false });
            var fret = _world.GetComponentInChildren(Production("YARG.Gameplay.Visuals.Fret"));
            var band = fret.transform.Find("Strike band");
            Assert.That(band != null, Is.EqualTo(singleRow));
            if (!singleRow) return;

            var renderer = band.GetComponent<MeshRenderer>();
            var block = new MaterialPropertyBlock();
            float Brightness()
            {
                renderer.GetPropertyBlock(block, 2);
                return block.GetColor("_Color").maxColorComponent;
            }
            if (styleName == "EliteDrums")
            {
                Call(fret, "SetKitColors", Color.red, Color.blue, false, true, EliteFretGradient.Vertical);
                for (int surface = 0; surface < 3; surface++)
                {
                    renderer.GetPropertyBlock(block, surface);
                    Assert.That(block.GetVector("_EliteFretCymbal").w, Is.EqualTo(2f));
                    Assert.That(block.GetVector("_EliteFretAxisZ"), Is.EqualTo(new Vector4(0, 0, 1, 0)));
                }
                Call(fret, "SetColorSplit", .5f);
                Assert.That(renderer.sharedMaterial.GetFloat("_EliteFretExpansion"), Is.EqualTo(.5f));
                Call(fret, "SetKitColors", Color.green, Color.green, false, false, EliteFretGradient.Vertical);
                renderer.GetPropertyBlock(block, 2);
                Assert.That(block.GetVector("_EliteFretCymbal").w, Is.Zero);
            }
            float rest = Brightness();
            Call(fret, "SetPressed", true);
            float held = Brightness();
            Assert.That(held, Is.GreaterThan(rest));
            Call(fret, "SetSustained", true);
            Call(fret, "SetPressed", false);
            Assert.That(Brightness(), Is.EqualTo(held));
            Call(fret, "SetSustained", false);
            Assert.That(Brightness(), Is.EqualTo(rest));
            Call(fret, "PlayHitAnimation");
            Assert.That(Brightness(), Is.GreaterThan(held));
        }

        [TestCase("FourLaneDrums")]
        [TestCase("FiveLaneDrums")]
        public void FiestaStylesClassicPadsAndCymbals(string styleName)
        {
            float GhostRatio(string layout, string part)
            {
                float Width(string suffix)
                {
                    var root = Resources.Load<GameObject>($"FiestaCymbals/{layout} Cymbal{suffix}");
                    var filter = root.GetComponentsInChildren<MeshFilter>(true).Single(f => f.name == part);
                    return filter.sharedMesh.bounds.size.x * filter.transform.lossyScale.x;
                }
                return Width("Ghost") / Width("");
            }
            foreach (string part in new[] { "Base", "Top" })
                Assert.That(GhostRatio(styleName, part), Is.EqualTo(GhostRatio("EliteDrums", part)).Within(.001f), part);

            var presets = Production("YARG.Themes.ThemePreset");
            var fiesta = presets.GetField("FourteenNightFiesta", STATIC).GetValue(null);
            var rectangular = presets.GetField("Default", STATIC).GetValue(null);
            var style = Enum.Parse(Production("YARG.Themes.VisualStyle"), styleName);
            var element = Production($"YARG.Gameplay.Visuals.{styleName}NoteElement");
            _world = new GameObject(styleName + " template");
            _world.SetActive(false);
            _world.AddComponent(element);

            GameObject Assemble(object preset) => (GameObject)Call(_themeManager,
                "CreateNotePrefabFromTheme", preset, style, _world, "");
            var original = Assemble(rectangular);
            var dressed = Assemble(fiesta);
            var noteType = Production("YARG.Themes.ThemeNote");
            foreach (string type in new[] { "Normal", "Cymbal", "Accent", "CymbalGhost" })
            {
                Material[] Materials(GameObject template) => template.GetComponentsInChildren(noteType, true)
                    .Where(note => Get(note, "NoteType").ToString() == type)
                    .SelectMany(note => note.GetComponentsInChildren<MeshRenderer>(true))
                    .SelectMany(renderer => renderer.sharedMaterials).ToArray();
                var classic = Materials(original);
                var themed = Materials(dressed);
                Assert.That(themed, Is.Not.Empty, type);
                Assert.That(classic, Is.Not.Empty, type);
                Assert.That(themed.Any(m => m.shader.name.StartsWith("YARG/Fourteen Night Fiesta/", StringComparison.Ordinal)), Is.True, type);
                Assert.That(classic.Any(m => m.shader.name.StartsWith("YARG/Fourteen Night Fiesta/", StringComparison.Ordinal)), Is.False, type);
            }
        }

        [TestCase("Normal")]
        [TestCase("Ghost")]
        [TestCase("Accent")]
        public void FiestaFullWidthKickTracksTheHighwayCurve(string dynamic)
        {
            var prefab = Resources.Load<GameObject>("FiestaKicks/Highway" + dynamic);
            Assert.That(prefab, Is.Not.Null);
            var mesh = prefab.GetComponentInChildren<MeshFilter>().sharedMesh;
            var vertices = mesh.vertices;
            var triangles = mesh.triangles;
            float widestEdge = 0f;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                float a = vertices[triangles[i]].x;
                float b = vertices[triangles[i + 1]].x;
                float c = vertices[triangles[i + 2]].x;
                widestEdge = Mathf.Max(widestEdge, Mathf.Max(a, b, c) - Mathf.Min(a, b, c));
            }
            // The highway shader bends vertices. A long triangle would cut straight across the curve.
            Assert.That(widestEdge, Is.LessThanOrEqualTo(.08f), dynamic);
        }

        [TestCase("EliteDrums", EliteFlatFlamStyle.CenterBandWide)]
        [TestCase("EliteDrums", EliteFlatFlamStyle.CenterBandRegular)]
        [TestCase("FourLaneDrums", EliteFlatFlamStyle.Classic)]
        [TestCase("FiveLaneDrums", EliteFlatFlamStyle.Classic)]
        public void FiestaPadHardwareStaysClearOfTheOuterEnds(string styleName, EliteFlatFlamStyle flatStyle)
        {
            var style = Enum.Parse(Production("YARG.Themes.VisualStyle"), styleName);
            var preset = Production("YARG.Themes.ThemePreset").GetField("FourteenNightFiesta", STATIC).GetValue(null);
            var element = Production($"YARG.Gameplay.Visuals.{styleName}NoteElement");
            _world = new GameObject("Unassembled Fiesta pad");
            _world.SetActive(false);
            _world.AddComponent(element);
            var template = styleName == "EliteDrums"
                ? (GameObject)Call(_themeManager, "CreateEliteNotePrefab", preset, _world, true, flatStyle)
                : (GameObject)Call(_themeManager, "CreateNotePrefabFromTheme", preset, style, _world, "");
            var groups = template.GetComponentsInChildren(Production("YARG.Themes.ThemeNote"), true);
            string[] forms = styleName == "EliteDrums" ? new[] { "", "EliteFlatFlam", "EliteVFlam" } : new[] { "" };
            foreach (string form in forms)
            foreach (string strength in new[] { "Normal", "Ghost", "Accent" })
            {
                string type = form.Length == 0 ? strength : form + (strength == "Normal" ? "" : strength);
                var variants = groups.Where(note => Get(note, "NoteType").ToString() == type).ToArray();
                Assert.That(variants, Is.Not.Empty, type);
                foreach (var variant in variants)
                {
                    var foot = variant.transform.Find("Pad base");
                    Assert.That(foot, Is.Not.Null, type);
                    var baseRenderer = foot.GetComponent<MeshRenderer>();
                    var expected = strength == "Ghost" ? "Fiesta shadow basin" : "Fiesta cymbal basin";
                    Assert.That(baseRenderer.sharedMaterial.name, Does.StartWith(expected), type);
                    Assert.That(foot.localScale.y, Is.EqualTo(.034f).Within(.0001f));
                    var metal = ((IEnumerable)Get(variant, "ColoredMetalMaterials")).Cast<object>();
                    Assert.That(metal.Any(binding => (MeshRenderer)Get(binding, "Mesh") == baseRenderer), Is.True, type);
                    var surfaces = variant.GetComponentsInChildren<MeshFilter>(true)
                        .Where(f => f.transform != foot && f.sharedMesh != null && f.GetComponent<MeshRenderer>() is { enabled: true })
                        .SelectMany(f => f.GetComponent<MeshRenderer>().sharedMaterials.Select((material, slot) =>
                        {
                            var mesh = f.sharedMesh;
                            var box = mesh.GetSubMesh(Math.Min(slot, mesh.subMeshCount - 1)).bounds;
                            var matrix = variant.transform.worldToLocalMatrix * f.transform.localToWorldMatrix;
                            var corners = Enumerable.Range(0, 8).Select(i => matrix.MultiplyPoint3x4(new Vector3(
                                (i & 1) == 0 ? box.min.x : box.max.x,
                                (i & 2) == 0 ? box.min.y : box.max.y,
                                (i & 4) == 0 ? box.min.z : box.max.z)).x);
                            return (Material: material, Left: corners.Min(), Right: corners.Max());
                        })).ToArray();
                    Assert.That(surfaces, Is.Not.Empty, type);
                    float left = surfaces.Min(s => s.Left);
                    float right = surfaces.Max(s => s.Right);
                    Assert.That(foot.localScale.x - (right - left), Is.EqualTo(.006f).Within(.0005f), type);
                    foreach (var surface in surfaces)
                    {
                        // An internal flam seam can use a frame finish. Both exterior ends belong to the gem.
                        if (form.Length > 0 && surface.Left >= Mathf.Lerp(left, right, .33f)
                            && surface.Right <= Mathf.Lerp(left, right, .67f)) continue;
                        bool candy = surface.Material.shader.name == "YARG/Fourteen Night Fiesta/Candy Pad";
                        string finish = surface.Material.name;
                        Assert.That(candy || finish.StartsWith("Fiesta ink", StringComparison.Ordinal)
                            || finish.StartsWith("Fiesta accent rail", StringComparison.Ordinal), Is.True,
                            $"{styleName} {type} uses {finish} at {surface.Left:F3}..{surface.Right:F3}");
                    }
                }
            }
        }

        [Test]
        public void NativeFlatFlamTemplatesKeepIndependentProfileWidths()
        {
            var element = Production("YARG.Gameplay.Visuals.EliteDrumsNoteElement");
            var theme = Production("YARG.Themes.ThemePreset").GetField("Default", STATIC).GetValue(null);
            var type = Production("YARG.Themes.ThemeNoteType");
            _world = new GameObject("Unassembled Elite test note");
            _world.SetActive(false);
            _world.AddComponent(element);

            GameObject Template(EliteFlatFlamStyle style) => (GameObject)Call(_themeManager,
                "CreateEliteNotePrefab", theme, _world, false, style);
            var classic = Template(EliteFlatFlamStyle.Classic);
            var wide = Template(EliteFlatFlamStyle.CenterBandWide);
            var regular = Template(EliteFlatFlamStyle.CenterBandRegular);
            Assert.That(Template(EliteFlatFlamStyle.CenterBandWide), Is.SameAs(wide));
            Assert.That(Template(EliteFlatFlamStyle.Classic), Is.SameAs(classic));
            Assert.That(wide, Is.Not.SameAs(regular));
            Assert.That(Get(classic.GetComponent(element), "HasCenterBandFlatFlams"), Is.False);

            var pooledCopy = UnityEngine.Object.Instantiate(wide, _world.transform);
            Assert.That(Get(pooledCopy.GetComponent(element), "HasCenterBandFlatFlams"), Is.True);
            foreach (string model in new[] { "EliteFlatFlam", "EliteFlatFlamGhost", "EliteFlatFlamAccent" })
            foreach (bool star in new[] { false, true })
                Assert.That(Width(pooledCopy, model, star), Is.EqualTo(1.5f * Width(regular, model, star)).Within(.001f));

            foreach (string model in new[] { "Normal", "EliteVFlam", "Kick" })
                Assert.That(Width(wide, model, false), Is.EqualTo(Width(classic, model, false)).Within(.00001f));

            float Width(GameObject prefab, string model, bool star)
            {
                var geometry = Call(prefab.GetComponent(element), "ModelForType", Enum.Parse(type, model), star);
                var args = new object[] { 1f, 0f, 0f, 0f, false };
                geometry.GetType().GetMethod("Extents", INSTANCE).Invoke(geometry, args);
                return (float)args[3] - (float)args[2];
            }
        }

        private static readonly (int Lanes, string Style)[] CenterBandCases =
        {
            (5, "CenterBandWide"), (5, "CenterBandRegular"), (8, "CenterBandWide"), (8, "CenterBandRegular")
        };

        [UnityTest]
        public IEnumerator ProfileCenterBandRendersAcrossDynamics([ValueSource(nameof(CenterBandCases))] (int Lanes, string Style) mode)
        {
            yield return BuildElitePreview(true, mode.Lanes, flatFlamStyle: mode.Style);
            var pool = Field(_player, "_notePool");
            var noteType = Production("YARG.Themes.ThemeNoteType");
            var generator = Production("YARG.Settings.Preview.EliteDrumsFakeNoteGenerator");
            var target = Production("YARG.Helpers.CameraPreviewTexture");
            _captureTarget = (RenderTexture)CallStatic(target, "CreateOwnedPreviewTexture", 1280, 720, "Flat flam");
            CallStatic(target, "SetOwnedPreviewTargets", _world.transform, _captureTarget);
            var camera = _world.GetComponentInChildren(Production("YARG.Gameplay.Visuals.HighwayCameraRendering")).GetComponent<Camera>();
            yield return WaitForRenderedFrame();
            foreach (string strength in new[] { "Ghost", "Normal", "Accent" })
            {
                Call(pool, "ReturnAllObjects");
                var descriptor = CallStatic(generator, "Describe", EliteDrumsColorRole.Snare, Enum.Parse(noteType, strength));
                Call(_builder, "SpotlightEliteRole", EliteDrumsColorRole.Snare, strength == "Ghost", descriptor);
                Call(_player, "Advance", .21d);
                var gem = ((IEnumerable)Get(pool, "AllSpawned")).Cast<Component>().Single();
                var data = Get(gem, "NoteRef");
                data.GetType().GetField("EliteHandFlam").SetValue(data, true);
                data.GetType().GetField("EliteFlatFlam").SetValue(data, true);
                Call(gem, "OnSettingChanged");
                var filters = gem.GetComponentsInChildren<MeshFilter>();
                Assert.That(filters.Any(f => f.name == "Center clamp"), Is.True, $"{strength} {mode}");
                yield return AssertChordVisible(new[] { gem });
                if (strength != "Accent") continue;
                int id = Shader.PropertyToID("_YargFlamGlowPhase");
                float previous = Shader.GetGlobalFloat(id);
                try
                {
                    Shader.SetGlobalFloat(id, 1f);
                    camera.Render();
                    var bright = ReadFrame(_captureTarget);
                    Shader.SetGlobalFloat(id, 1.5f);
                    camera.Render();
                    var dim = ReadFrame(_captureTarget);
                    Assert.That(Enumerable.Range(0, bright.Length).Count(i => bright[i].r > dim[i].r + 5),
                        Is.GreaterThan(10), "The colored flam surface must still pulse on the highway.");
                }
                finally { Shader.SetGlobalFloat(id, previous); }
            }
        }

        private static readonly GameMode[] DrumModes = { GameMode.FourLaneDrums, GameMode.FiveLaneDrums, GameMode.EliteDrums };

        [UnityTest]
        public IEnumerator DrumColorPreviewShowsBothKickBeatersAtTheStrikeLine([ValueSource(nameof(DrumModes))] GameMode mode)
        {
            yield return BuildElitePreview(null, 5, gameMode: mode);
            var beaters = _player.GetComponentsInChildren(Production("YARG.Gameplay.Visuals.KickFret"));
            Assert.That(beaters.Length, Is.EqualTo(2));
            if (mode == GameMode.EliteDrums)
            {
                var colors = new ColorProfile("Beater preview");
                colors.EliteDrums.KickFret = System.Drawing.Color.Red;
                colors.EliteDrums.DoubleKickFret = System.Drawing.Color.Blue;
                Call(_player, "RefreshColors", colors);
                foreach (bool lefty in new[] { false, true })
                {
                    Set(_builder, "LeftyFlip", lefty);
                    foreach (var beater in beaters)
                    {
                        bool primary = (beater.transform.localPosition.x > 0) != lefty;
                        var materials = ((IEnumerable)Call(Get(beater, "ThemeBind"), "GetColoredMaterials")).Cast<Material>().ToArray();
                        Assert.That(materials.Length, Is.GreaterThan(0));
                        Assert.That(materials.All(m => primary ? m.color.r > m.color.b : m.color.b > m.color.r), Is.True);
                    }
                }
            }
            _captureTarget = (RenderTexture)CallStatic(Production("YARG.Helpers.CameraPreviewTexture"),
                "CreateOwnedPreviewTexture", 1280, 720, "Kick beaters");
            CallStatic(Production("YARG.Helpers.CameraPreviewTexture"), "SetOwnedPreviewTargets", _world.transform, _captureTarget);
            var camera = _world.GetComponentInChildren(Production("YARG.Gameplay.Visuals.HighwayCameraRendering")).GetComponent<Camera>();
            yield return WaitForRenderedFrame();
            camera.Render();
            var visible = ReadFrame(_captureTarget);
            foreach (var beater in beaters)
            {
                beater.gameObject.SetActive(false);
                camera.Render();
                var hidden = ReadFrame(_captureTarget);
                beater.gameObject.SetActive(true);
                Assert.That(Enumerable.Range(0, visible.Length).Count(i => Math.Abs(visible[i].r - hidden[i].r) > 8
                    || Math.Abs(visible[i].g - hidden[i].g) > 8 || Math.Abs(visible[i].b - hidden[i].b) > 8), Is.GreaterThan(20));
            }
        }

        private static readonly GameMode[] ClassicDrumModes = { GameMode.FourLaneDrums, GameMode.FiveLaneDrums };

        [UnityTest]
        public IEnumerator ClassicKickGlowSpotlights([ValueSource(nameof(ClassicDrumModes))] GameMode mode)
        {
            yield return BuildElitePreview(null, 5, gameMode: mode);
            var pool = Field(_player, "_notePool");
            var profile = new ColorProfile("Classic glow");
            ColorProfile.DrumKickColors colors = mode == GameMode.FourLaneDrums ? profile.FourLaneDrums : profile.FiveLaneDrums;
            colors.NormalKickGlow = .15f;
            colors.SecondKickGlow = .35f;
            colors.StarPowerKickGlow = .65f;
            colors.StarPowerSecondKickGlow = .85f;
            Call(_player, "RefreshColors", profile);
            int secondFret = mode == GameMode.FourLaneDrums ? (int)ColorProfile.FourLaneDrumsFret.DoubleKick :
                (int)ColorProfile.FiveLaneDrumsFret.DoubleKick;
            foreach (var (fret, star, expected) in new[]
            {
                (0, false, .15f), (secondFret, false, .35f), (0, true, .65f), (secondFret, true, .85f)
            })
            {
                Call(pool, "ReturnAllObjects");
                Call(_builder, "SpotlightLane", fret, true, false, star);
                Call(_player, "Advance", .21d);
                var note = ((IEnumerable)Get(pool, "AllSpawned")).Cast<Component>().First();
                yield return AssertChordVisible(new[] { note });
                var beam = note.GetComponentsInChildren<MeshRenderer>().SelectMany(r => r.sharedMaterials)
                    .First(m => m.name.StartsWith("KickNoteMiddle", StringComparison.Ordinal));
                Assert.That(beam.GetFloat("_OpenBeamFill") * (6.25f / 4f), Is.EqualTo(ExpectedBeamGain(expected)).Within(.001f));
            }
        }

        internal static float ExpectedBeamGain(float slider) =>
            Mathf.Pow(Mathf.Lerp(1f, Mathf.Pow(11f, 1f / 3f), slider), 3f) - 1f;

        private static readonly string[] RectangularBeams = { "Open", "OpenHOPO", "ClassicKick", "EliteKick" };

        [UnityTest]
        public IEnumerator RectangularBeamAppearance([ValueSource(nameof(RectangularBeams))] string type)
        {
            var mode = type switch
            {
                "ClassicKick" => GameMode.FourLaneDrums,
                "EliteKick" => GameMode.EliteDrums,
                _ => GameMode.FiveFretGuitar
            };
            yield return BuildElitePreview(null, 5, gameMode: mode);
            var profile = new ColorProfile("Beam comparison");
            var pool = Field(_player, "_notePool");
            Call(pool, "ReturnAllObjects");
            var noteType = Production("YARG.Themes.ThemeNoteType");
            if (mode == GameMode.EliteDrums)
            {
                var generator = Production("YARG.Settings.Preview.EliteDrumsFakeNoteGenerator");
                var descriptor = CallStatic(generator, "Describe", EliteDrumsColorRole.Kick, Enum.Parse(noteType, "Normal"));
                Call(_builder, "SpotlightEliteRole", EliteDrumsColorRole.Kick, false, descriptor);
            }
            else
                Call(_builder, "SpotlightNoteType", Enum.Parse(noteType, mode == GameMode.FourLaneDrums ? "Kick" : type), false);
            Call(_player, "Advance", .21d);
            var note = ((IEnumerable)Get(pool, "AllSpawned")).Cast<Component>().First();
            var folder = Environment.GetEnvironmentVariable("YARG_BEAM_CAPTURES");
            foreach (var color in new[] { System.Drawing.Color.FromArgb(64, 32, 0), System.Drawing.Color.FromArgb(8, 8, 8) })
            foreach (float glow in new[] { 0f, .05f, 1f })
            {
                profile.FiveFretGuitar.OpenNote = profile.FiveFretGuitar.OpenHopoNote = color;
                profile.EliteDrums.KickNote = profile.FourLaneDrums.KickNote = color;
                profile.FiveFretGuitar.OpenNoteGlow = profile.FiveFretGuitar.OpenHopoGlow = glow;
                profile.FourLaneDrums.NormalKickGlow = profile.EliteDrums.NormalKickGlow = glow;
                Call(_player, "RefreshColors", profile);
                yield return AssertChordVisible(new[] { note }, string.IsNullOrEmpty(folder) ? null :
                    Path.Combine(folder, $"{type}-{color.R}-{glow}.png"));
                var beam = note.GetComponentsInChildren<MeshRenderer>().SelectMany(r => r.sharedMaterials)
                    .First(m => m.name.StartsWith("OpenMiddle", StringComparison.Ordinal) ||
                        m.name.StartsWith("KickNoteMiddle", StringComparison.Ordinal));
                Assert.That(beam.GetTexture("_EmissionMap").name, Is.EqualTo(mode == GameMode.FiveFretGuitar ? "Note_Full" : "KickNote"));
                Assert.That(beam.IsKeywordEnabled("_EMISSION_ENABLED"), Is.True);
                Assert.That(beam.GetFloat("_Smoothness"), Is.Zero);
                var emission = beam.GetColor("_EmissionColor");
                if (glow == 0f)
                {
                    var camera = _world.GetComponentInChildren(Production("YARG.Gameplay.Visuals.HighwayCameraRendering")).GetComponent<Camera>();
                    camera.Render();
                    var pixels = ReadFrame(_captureTarget);
                    int beamRow = _captureTarget.height - 1 - 507;
                    var middle = Enumerable.Range(505, 270).Select(x => pixels[beamRow * _captureTarget.width + x]).ToArray();
                    Assert.That(middle.Average(c => (double)c.r), Is.EqualTo(color.R).Within(16));
                    Assert.That(middle.Average(c => (double)c.g), Is.EqualTo(color.G).Within(16));
                    Assert.That(middle.Average(c => (double)c.b), Is.EqualTo(color.B).Within(24));
                }
                float linearRed = Mathf.GammaToLinearSpace(color.R / 255f);
                Assert.That(emission.r, Is.LessThanOrEqualTo(linearRed * 2.01f));
                Assert.That(emission.r * beam.GetFloat("_OpenBeamFill"), Is.EqualTo(ExpectedBeamGain(glow) * linearRed).Within(.0001f));
            }
        }

        [UnityTest]
        public IEnumerator DarkOpenBeamPreservesHue()
        {
            yield return BuildElitePreview(null, 5, gameMode: GameMode.FiveFretGuitar);
            var pool = Field(_player, "_notePool");
            var profile = new ColorProfile("Dark purple beam");
            profile.FiveFretGuitar.OpenNote = System.Drawing.Color.FromArgb(7, 0, 7);
            Call(pool, "ReturnAllObjects");
            Call(_builder, "SpotlightNoteType", Enum.Parse(Production("YARG.Themes.ThemeNoteType"), "Open"), false);
            Call(_player, "Advance", .21d);
            var note = ((IEnumerable)Get(pool, "AllSpawned")).Cast<Component>().First();
            var data = Get(note, "NoteRef");
            data.GetType().GetField("Time").SetValue(data, (double)Get(_player, "PreviewTime") + .12d);
            Call(note, "RefreshPosition");
            _captureTarget = (RenderTexture)CallStatic(Production("YARG.Helpers.CameraPreviewTexture"),
                "CreateOwnedPreviewTexture", 1280, 720, "Dark purple beam");
            CallStatic(Production("YARG.Helpers.CameraPreviewTexture"), "SetOwnedPreviewTargets", _world.transform, _captureTarget);
            var camera = _world.GetComponentInChildren(Production("YARG.Gameplay.Visuals.HighwayCameraRendering")).GetComponent<Camera>();
            yield return WaitForRenderedFrame();
            var folder = Environment.GetEnvironmentVariable("YARG_BEAM_CAPTURES");
            Color32[] Capture(float glow, string name)
            {
                profile.FiveFretGuitar.OpenNoteGlow = glow;
                Call(_player, "RefreshColors", profile);
                camera.Render();
                var pixels = ReadFrame(_captureTarget);
                if (!string.IsNullOrEmpty(folder))
                    WriteFramePng(pixels, _captureTarget.width, _captureTarget.height, Path.Combine(folder, name + ".png"));
                return pixels;
            }
            var low = Capture(0f, "zero");
            var raised = Capture(.05f, "five");
            var high = Capture(1f, "full");
            Assert.That(Enumerable.Range(0, low.Length).Count(i => raised[i].g - low[i].g > 5), Is.LessThan(10));
            Assert.That(Enumerable.Range(0, low.Length).Count(i => raised[i].r > low[i].r &&
                raised[i].b > low[i].b), Is.GreaterThan(100));
            Assert.That(Enumerable.Range(0, low.Length).Count(i => high[i].r - low[i].r > 15), Is.GreaterThan(100));
            var addedLight = Enumerable.Range(0, low.Length)
                .Where(i => high[i].r - low[i].r > 15)
                .Select(i => Mathf.GammaToLinearSpace(high[i].r / 255f) - Mathf.GammaToLinearSpace(low[i].r / 255f))
                .OrderBy(value => value).ToArray();
            Assert.That(addedLight[addedLight.Length * 9 / 10] - addedLight[addedLight.Length / 10], Is.LessThan(.02f));
        }

        private static readonly string[] GuitarGlowThemes = { "FourteenNightFiesta", "Elite", "Default" };

        [UnityTest]
        public IEnumerator KickGlowMatchesSelectedColor([ValueSource(nameof(GuitarGlowThemes))] string theme)
        {
            yield return BuildElitePreview(false, 5, themeName: theme);
            var profile = new ColorProfile("Kick glow comparison");
            profile.EliteDrums.KickNote = System.Drawing.Color.FromArgb(64, 32, 0);
            var pool = Field(_player, "_notePool");
            Call(pool, "ReturnAllObjects");
            var descriptor = CallStatic(Production("YARG.Settings.Preview.EliteDrumsFakeNoteGenerator"), "Describe",
                EliteDrumsColorRole.Kick, Enum.Parse(Production("YARG.Themes.ThemeNoteType"), "Normal"));
            Call(_builder, "SpotlightEliteRole", EliteDrumsColorRole.Kick, false, descriptor);
            Call(_player, "Advance", .21d);
            var note = ((IEnumerable)Get(pool, "AllSpawned")).Cast<Component>().Single();
            var folder = Environment.GetEnvironmentVariable("YARG_BEAM_CAPTURES");
            yield return AssertChordVisible(new[] { note });
            var camera = _world.GetComponentInChildren(Production("YARG.Gameplay.Visuals.HighwayCameraRendering")).GetComponent<Camera>();
            Color32[] baseline = null;
            foreach (float glow in new[] { 0f, .05f, .25f, .5f, .75f, 1f })
            {
                profile.EliteDrums.NormalKickGlow = glow;
                Call(_player, "RefreshColors", profile);
                camera.Render();
                var pixels = ReadFrame(_captureTarget);
                if (!string.IsNullOrEmpty(folder))
                    WriteFramePng(pixels, _captureTarget.width, _captureTarget.height, Path.Combine(folder, $"{theme}-kick-{glow}.png"));
                if (glow == 0f)
                {
                    baseline = pixels;
                    continue;
                }

                float Delta(byte after, byte before) =>
                    Mathf.GammaToLinearSpace(after / 255f) - Mathf.GammaToLinearSpace(before / 255f);
                var brightest = Enumerable.Range(0, pixels.Length)
                    .Where(i => pixels[i].r > baseline[i].r + 2)
                    .OrderByDescending(i => Delta(pixels[i].r, baseline[i].r)).Take(100).ToArray();
                Assert.That(brightest.Length, Is.EqualTo(100));
                float gain = ExpectedBeamGain(glow);
                Assert.That(brightest.Average(i => Delta(pixels[i].r, baseline[i].r)),
                    Is.EqualTo(gain * Mathf.GammaToLinearSpace(64f / 255f)).Within(.008f * gain + .001f));
                Assert.That(brightest.Average(i => Delta(pixels[i].g, baseline[i].g)),
                    Is.EqualTo(gain * Mathf.GammaToLinearSpace(32f / 255f)).Within(.003f * gain + .0006f));
                Assert.That(brightest.Average(i => Delta(pixels[i].b, baseline[i].b)), Is.EqualTo(0f).Within(.002f));
            }
        }

        private static readonly string[] HopoThemes = { "FourteenNightFiesta", "Elite", "Default", "Circular", "YARG on Fire" };

        private IEnumerator EnablePreviewBloom()
        {
            var volume = _world.AddComponent(Production("UnityEngine.Rendering.Volume"));
            Set(volume, "isGlobal", true);
            var post = AssetDatabase.LoadAssetAtPath("Assets/Settings/PostProcessProfile.asset", Production("UnityEngine.Rendering.VolumeProfile"));
            volume.GetType().GetField("sharedProfile", INSTANCE).SetValue(volume, post);
            yield return null;
        }

        [UnityTest]
        public IEnumerator PausedHopoGlow([ValueSource(nameof(HopoThemes))] string theme, [Values(false, true)] bool starPower)
        {
            yield return BuildElitePreview(null, 5, gameMode: GameMode.FiveFretGuitar, themeName: theme);
            yield return EnablePreviewBloom();
            var pool = Field(_player, "_notePool");
            Call(pool, "ReturnAllObjects");
            Call(_builder, "SpotlightNoteType", Enum.Parse(Production("YARG.Themes.ThemeNoteType"), "HOPO"), starPower);
            Call(_player, "Advance", .21d);
            Set(_player, "PreviewPaused", true);
            var note = ((IEnumerable)Get(pool, "AllSpawned")).Cast<Component>().First();
            yield return AssertChordVisible(new[] { note });
            var profile = new ColorProfile("Paused HOPO");
            var camera = _world.GetComponentInChildren(Production("YARG.Gameplay.Visuals.HighwayCameraRendering")).GetComponent<Camera>();
            var folder = Environment.GetEnvironmentVariable("YARG_BEAM_CAPTURES");
            Color32[] Capture(float percent)
            {
                profile.FiveFretGuitar.HopoGlowPercent = percent;
                Call(_player, "RefreshColors", profile);
                camera.Render();
                var pixels = ReadFrame(_captureTarget);
                if (!string.IsNullOrEmpty(folder))
                    WriteFramePng(pixels, _captureTarget.width, _captureTarget.height,
                        Path.Combine(folder, $"{theme}{(starPower ? "-star" : "")}-hopo-{percent}.png"));
                return pixels;
            }

            var low = Capture(0f);
            var normal = Capture(100f);
            var high = Capture(200f);
            if (theme == "YARG on Fire")
            {
                Assert.That(Enumerable.Range(0, low.Length).Count(i => ((Color)normal[i]).maxColorComponent > ((Color)low[i]).maxColorComponent + .15f &&
                    ((Color)high[i]).maxColorComponent > ((Color)normal[i]).maxColorComponent), Is.GreaterThan(40));
                yield break;
            }
            Assert.That(Enumerable.Range(0, low.Length).Count(i => normal[i].g - low[i].g > 50 &&
                high[i].g > normal[i].g), Is.GreaterThan(100));
            var halo = Enumerable.Range(0, low.Length).Where(i => low[i].g < 70 && high[i].g < 180);
            Assert.That(halo.Count(i => high[i].g - low[i].g > 35 && high[i].g - normal[i].g > 10), Is.GreaterThan(150));
        }

        [UnityTest]
        public IEnumerator FiestaBaseMetal([ValueSource(nameof(ClassicDrumModes))] GameMode mode)
        {
            yield return BuildElitePreview(null, 5, gameMode: mode, fiesta: true);
            yield return CheckFiestaMetal(mode, new[] { "Normal", "Cymbal" });
        }

        [TestCase("Open")]
        [TestCase("OpenHOPO")]
        public void FiestaOpenColorCoversWholeTop(string shape)
        {
            var mesh = Resources.Load<GameObject>("FiestaStrings/" + shape).GetComponentInChildren<MeshFilter>().sharedMesh;
            var vertices = mesh.vertices;
            var top = mesh.GetTriangles(0).Select(index => vertices[index]).ToArray();
            float radius = mesh.bounds.extents.z;
            foreach (float sign in new[] { -1f, 1f })
            {
                float center = mesh.bounds.extents.x - radius;
                var arc = top.Where(v => sign * v.x >= center - .0001f);
                foreach (var v in arc)
                    Assert.That(new Vector2(sign * v.x - center, v.z).magnitude, Is.EqualTo(radius).Within(.0001f), shape);
            }
            Assert.That(top.Min(v => v.x), Is.EqualTo(mesh.bounds.min.x).Within(.0001f));
            Assert.That(top.Max(v => v.x), Is.EqualTo(mesh.bounds.max.x).Within(.0001f));
            Assert.That(top.Min(v => v.z), Is.EqualTo(mesh.bounds.min.z).Within(.0001f));
            Assert.That(top.Max(v => v.z), Is.EqualTo(mesh.bounds.max.z).Within(.0001f));
        }

        [UnityTest]
        public IEnumerator FiestaFiveFretMetal()
        {
            yield return BuildElitePreview(null, 5, gameMode: GameMode.FiveFretGuitar, themeName: "FourteenNightFiesta");
            yield return CheckFiestaMetal(GameMode.FiveFretGuitar, new[] { "Normal", "HOPO", "Tap", "Open", "OpenHOPO" });
        }

        private IEnumerator CheckFiestaMetal(GameMode mode, string[] shapes)
        {
            bool guitar = mode == GameMode.FiveFretGuitar;
            var profile = new ColorProfile("Fiesta base");
            var pool = Field(_player, "_notePool");
            var camera = _world.GetComponentInChildren(Production("YARG.Gameplay.Visuals.HighwayCameraRendering")).GetComponent<Camera>();
            foreach (string shape in shapes)
            foreach (bool star in new[] { false, true })
            {
                Call(pool, "ReturnAllObjects");
                bool cymbal = shape == "Cymbal";
                if (!guitar) Set(_player, "UseCymbalModels", cymbal || mode == GameMode.FiveLaneDrums);
                var type = Production("YARG.Settings.Preview.FakeNoteData");
                var data = Activator.CreateInstance(type);
                type.GetField("Time").SetValue(data, (double)Get(_player, "PreviewTime") + .3d);
                bool open = shape is "Open" or "OpenHOPO";
                type.GetField("CenterNote").SetValue(data, open);
                type.GetField("Fret").SetValue(data, open ? (int)YARG.Core.Chart.FiveFretGuitarFret.Open : cymbal || guitar ? 2 : 1);
                type.GetField("NoteType").SetValue(data, Enum.Parse(Production("YARG.Themes.ThemeNoteType"), shape));
                type.GetField("ForceStarPower").SetValue(data, star);
                Call(_player, "SpawnNote", data);
                var gem = ((IEnumerable)Get(pool, "AllSpawned")).Cast<Component>().Single();
                yield return AssertChordVisible(new[] { gem });
                Assert.That(gem.GetComponentsInChildren<MeshRenderer>().Any(r => r.name == (open ? "Bevelled beam" : cymbal ? "Top" : "Pad base")), Is.True);
                Color32[] Capture(System.Drawing.Color color)
                {
                    if (guitar)
                    {
                        if (star) profile.FiveFretGuitar.MetalStarPower = color;
                        else profile.FiveFretGuitar.Metal = color;
                    }
                    else if (star) profile.FourLaneDrums.MetalStarPower = profile.FiveLaneDrums.MetalStarPower = color;
                    else profile.FourLaneDrums.Metal = profile.FiveLaneDrums.Metal = color;
                    Call(_player, "RefreshColors", profile);
                    camera.Render();
                    return ReadFrame(_captureTarget);
                }
                var dark = Capture(System.Drawing.Color.Black);
                var lit = Capture(star ? System.Drawing.Color.Gold : System.Drawing.Color.White);
                var folder = Environment.GetEnvironmentVariable("YARG_BEAM_CAPTURES");
                if (!string.IsNullOrEmpty(folder))
                    WriteFramePng(lit, _captureTarget.width, _captureTarget.height, Path.Combine(folder, $"{mode}-base-{star}-{shape}.png"));
                var visible = Enumerable.Range(0, lit.Length).Where(i => lit[i].r > dark[i].r + 8).ToArray();
                Assert.That(visible.Length, Is.GreaterThan(15));
                float mean = (float)visible.Average(i => lit[i].r);
                Assert.That(mean, Is.GreaterThan(180f), $"Base red channel, {shape}, star={star}");
                double warmth = visible.Average(i => (lit[i].r - dark[i].r) - (lit[i].b - dark[i].b));
                if (star) Assert.That(warmth, Is.GreaterThan(40));
                else Assert.That(Math.Abs(warmth), Is.LessThan(10));
            }
        }

        [UnityTest]
        public IEnumerator FiestaClassicMarkings([ValueSource(nameof(ClassicDrumModes))] GameMode mode, [Values(false, true)] bool accent)
        {
            yield return BuildElitePreview(null, 5, gameMode: mode, fiesta: true);
            if (accent) yield return EnablePreviewBloom();
            var pool = Field(_player, "_notePool");
            var profile = new ColorProfile("Classic markings");
            var camera = _world.GetComponentInChildren(Production("YARG.Gameplay.Visuals.HighwayCameraRendering")).GetComponent<Camera>();
            foreach (bool cymbal in new[] { false, true })
            foreach (bool star in new[] { false, true })
            {
                Call(pool, "ReturnAllObjects");
                Set(_player, "UseCymbalModels", cymbal || mode == GameMode.FiveLaneDrums);
                var type = Production("YARG.Settings.Preview.FakeNoteData");
                var data = Activator.CreateInstance(type);
                type.GetField("Time").SetValue(data, (double)Get(_player, "PreviewTime") + .3d);
                type.GetField("Fret").SetValue(data, cymbal ? 2 : 1);
                type.GetField("NoteType").SetValue(data, Enum.Parse(Production("YARG.Themes.ThemeNoteType"), (cymbal ? "Cymbal" : "") + (accent ? "Accent" : "Ghost")));
                type.GetField("ForceStarPower").SetValue(data, star);
                Call(_player, "SpawnNote", data);
                var gem = ((IEnumerable)Get(pool, "AllSpawned")).Cast<Component>().Single();
                yield return AssertChordVisible(new[] { gem });
                Assert.That(gem.GetComponentsInChildren<MeshRenderer>().Any(r => r.name == (cymbal ? "Top" : "Prism")), Is.True);
                Color32[] Capture(float amount)
                {
                    if (accent)
                    {
                        ColorProfile.DrumKickColors colors = mode == GameMode.FourLaneDrums ? profile.FourLaneDrums : profile.FiveLaneDrums;
                        colors.AccentGlowPercent = amount * 2;
                    }
                    else if (mode == GameMode.FourLaneDrums) profile.FourLaneDrums.GhostStripEmission = amount;
                    else profile.FiveLaneDrums.GhostStripEmission = amount;
                    Call(_player, "RefreshColors", profile);
                    camera.Render();
                    var pixels = ReadFrame(_captureTarget);
                    var folder = Environment.GetEnvironmentVariable("YARG_BEAM_CAPTURES");
                    if (!string.IsNullOrEmpty(folder) && (accent || cymbal && amount == 0))
                        WriteFramePng(pixels, _captureTarget.width, _captureTarget.height,
                            Path.Combine(folder, $"{mode}-{cymbal}-{star}-{amount}-{accent}.png"));
                    return pixels;
                }
                var initial = accent ? Capture(50) : null;
                var low = Capture(0);
                var mid = Capture(50);
                var high = Capture(100);
                Assert.That(Capture(0).SequenceEqual(low), Is.True);
                if (accent)
                {
                    Assert.That(mid.SequenceEqual(initial), Is.True, "Default glow must match returning to 100%.");
                    int halo = Enumerable.Range(0, low.Length).Count(i => low[i].g < 70 && high[i].g < 180 &&
                        high[i].g - low[i].g > 35 && high[i].g - mid[i].g > 10);
                    Assert.That(halo, Is.GreaterThan(150), $"{mode} cymbal={cymbal} star={star}");
                }
                int brighter = Enumerable.Range(0, low.Length).Count(i =>
                    mid[i].r > low[i].r + 3 && high[i].r > mid[i].r + 3);
                Assert.That(brighter, Is.GreaterThan(8), $"{mode} cymbal={cymbal} star={star}");
            }
        }

        [UnityTest]
        public IEnumerator ClassicFretSamplesUseOnlyPlayableNotes([ValueSource(nameof(ClassicDrumModes))] GameMode mode)
        {
            bool five = mode == GameMode.FiveLaneDrums;
            yield return BuildElitePreview(null, 5, gameMode: mode);
            Assert.That(Get(Get(_player, "CurrentGameModeInfo"), "LaneCount"), Is.EqualTo(five ? 5 : 4));
            var samples = (IEnumerable)Field(_player, "_fretSamples");
            foreach (bool lefty in new[] { false, true })
            {
                Set(_player, "LeftyFlip", lefty);
                for (int beater = 0; beater < 2; beater++)
                {
                    Call(_player, "ClearSpotlights");
                    Call(_player, "QueueStandardFret", -1, beater);
                    Assert.That(samples.Cast<object>().Select(n => Get(n, "NoteType").ToString()), Is.EqualTo(Enumerable.Repeat("Kick", 8)));
                }
                for (int column = 0; column < (five ? 5 : 4); column++)
                {
                    Call(_player, "ClearSpotlights");
                    Call(_player, "QueueStandardFret", column, -1);
                    bool paired = !five && column != (lefty ? 3 : 0);
                    var expected = new System.Collections.Generic.List<string>();
                    foreach (string prefix in paired ? new[] { "Cymbal", "" } : new[] { five && column is 1 or 3 ? "Cymbal" : "" })
                    {
                        foreach (string dynamic in new[] { prefix == "" ? "Normal" : prefix, prefix + "Ghost", prefix + "Accent" })
                            expected.AddRange(Enumerable.Repeat(dynamic, paired ? 3 : 6));
                    }
                    Assert.That(samples.Cast<object>().Select(note => Get(note, "NoteType").ToString()), Is.EqualTo(expected));
                    foreach (var sample in samples)
                    {
                        Assert.That(Get(sample, "ClassicHandFlam"), Is.False);
                        Assert.That(Get(sample, "ClassicFlatFlam"), Is.False);
                        Call(_player, "ApplyLeftyToFret", sample);
                        Assert.That(Get(sample, "Fret"), Is.EqualTo(column + 1));
                    }
                }
            }
        }

        private static readonly GameMode[] BarModes = { GameMode.FiveFretGuitar, GameMode.SixFretGuitar, GameMode.EliteDrums };

        [UnityTest]
        public IEnumerator EliteBeaterSamples()
        {
            yield return BuildElitePreview(null, 5);
            var generator = Get(Get(_player, "CurrentGameModeInfo"), "Generator");
            foreach (int beater in new[] { 0, 1 })
            {
                Call(_player, "ClearSpotlights");
                Call(_player, "QueueEliteFret", generator, -1, beater);
                var notes = ((IEnumerable)Field(_player, "_fretSamples")).Cast<object>().ToArray();
                Assert.That(notes.Length, Is.EqualTo(18));
                Assert.That(notes.Distinct().Count(), Is.EqualTo(18));
                var types = notes.Select(n => Get(n, "NoteType").ToString()).ToArray();
                Assert.That(types.Distinct().Count(), Is.EqualTo(6));
                for (int i = 0; i < types.Length; i += 3)
                    Assert.That(types.Skip(i).Take(3), Is.All.EqualTo(types[i]));
            }
        }

        [UnityTest]
        public IEnumerator GuitarPreviewSustainRhythm([Values(GameMode.FiveFretGuitar, GameMode.SixFretGuitar)] GameMode mode)
        {
            yield return BuildElitePreview(null, 5, gameMode: mode);
            var pool = Field(_player, "_notePool");
            var line = Production("YARG.Gameplay.Visuals.SustainLine");
            Call(_player, "ClearSpotlights");
            bool sawChord = mode == GameMode.SixFretGuitar;
            var randomState = UnityEngine.Random.state;
            try
            {
                UnityEngine.Random.InitState(77);
                for (int slot = 0; slot < 16 || (!sawChord && slot < 128); slot++)
                {
                    Call(pool, "ReturnAllObjects");
                    Call(_player, "Advance", .201d);
                    var chord = ((IEnumerable)Get(pool, "AllSpawned")).Cast<Component>().ToArray();
                    if (slot % 8 == 7)
                    {
                        Assert.That(chord, Is.Empty);
                        continue;
                    }
                    Assert.That(chord, Is.Not.Empty);
                    if (slot % 8 == 6 && chord.Length > 1) sawChord = true;
                    foreach (var gem in chord)
                    {
                        var tail = gem.GetComponentInChildren(line);
                        Assert.That(tail != null, Is.EqualTo(slot % 8 == 6), $"Slot {slot}");
                        if (tail != null)
                            Assert.That(tail.GetComponent<MeshFilter>().sharedMesh.bounds.max.z, Is.EqualTo(1.8f).Within(.001f));
                    }
                }
                Assert.That(sawChord, Is.True);
            }
            finally
            {
                UnityEngine.Random.state = randomState;
            }
        }

        [UnityTest]
        public IEnumerator OpenSustainStartsInsideBar([Values("FourteenNightFiesta", "Default")] string theme,
            [Values("Open", "OpenHOPO")] string shape)
        {
            yield return BuildElitePreview(null, 5, gameMode: GameMode.FiveFretGuitar, themeName: theme);
            var pool = Field(_player, "_notePool");
            Call(pool, "ReturnAllObjects");
            var type = Production("YARG.Settings.Preview.FakeNoteData");
            var data = Activator.CreateInstance(type);
            type.GetField("Time").SetValue(data, (double)Get(_player, "PreviewTime") + .15d);
            type.GetField("Fret").SetValue(data, (int)YARG.Core.Chart.FiveFretGuitarFret.Open);
            type.GetField("CenterNote").SetValue(data, true);
            type.GetField("NoteType").SetValue(data, Enum.Parse(Production("YARG.Themes.ThemeNoteType"), shape));
            type.GetField("SustainDuration").SetValue(data, .3d);
            Call(_player, "SpawnNote", data);
            var gem = ((IEnumerable)Get(pool, "AllSpawned")).Cast<Component>().Single();
            var folder = Environment.GetEnvironmentVariable("YARG_BEAM_CAPTURES");
            string path = string.IsNullOrEmpty(folder) ? null : Path.Combine(folder, $"{theme}-{shape}.png");
            yield return AssertChordVisible(new[] { gem }, path, preserveTimes: true);
            var line = gem.GetComponentInChildren(Production("YARG.Gameplay.Visuals.SustainLine"));
            var bar = gem.GetComponentsInChildren<MeshRenderer>().Where(r => r.transform != line.transform)
                .OrderByDescending(r => r.bounds.size.x).First();
            var center = line.transform.InverseTransformPoint(bar.transform.TransformPoint(bar.localBounds.center));
            var bounds = line.GetComponent<MeshFilter>().sharedMesh.bounds;
            if (path != null)
            {
                Call(line, "Initialize", 1.8f, null);
                _world.GetComponentInChildren(Production("YARG.Gameplay.Visuals.HighwayCameraRendering")).GetComponent<Camera>().Render();
                WriteFramePng(ReadFrame(_captureTarget), _captureTarget.width, _captureTarget.height,
                    Path.Combine(folder, $"Before-{theme}-{shape}.png"));
            }
            Assert.That(bounds.min.z, Is.EqualTo(center.z).Within(.0001f));
            Assert.That(bounds.max.z, Is.EqualTo(1.8f).Within(.0001f));
        }

        [UnityTest]
        public IEnumerator PreviewBarSequences([ValueSource(nameof(BarModes))] GameMode mode)
        {
            yield return BuildElitePreview(null, 5, gameMode: mode);
            var targets = Production("YARG.Helpers.CameraPreviewTexture");
            _captureTarget = (RenderTexture)CallStatic(targets, "CreateOwnedPreviewTexture", 1280, 720, "Preview bar");
            CallStatic(targets, "SetOwnedPreviewTargets", _world.transform, _captureTarget);
            yield return WaitForRenderedFrame();
            var bar = _world.GetComponentInChildren(Production("YARG.Gameplay.Visuals.StarpowerBar"));
            Assert.That(bar, Is.Not.Null);
            var mesh = (MeshRenderer)Field(bar, "_starpowerBar");
            var camera = _world.GetComponentInChildren(Production("YARG.Gameplay.Visuals.HighwayCameraRendering"));
            foreach (float offset in new[] { -.8f, 0f, .8f })
            {
                var world = mesh.bounds.center + Vector3.right * (offset * mesh.bounds.extents.x);
                var point = (Vector2)Call(camera, "CurvedWorldToViewport", world, 0);
                Assert.That(Call(_player, "InspectFretAt", point), Is.True, $"Bar offset {offset}");
            }
            string[] Samples() => ((IEnumerable)Field(_player, "_fretSamples")).Cast<object>()
                .Select(note => Get(note, "NoteType").ToString()).ToArray();
            if (mode is GameMode.FiveFretGuitar or GameMode.SixFretGuitar)
            {
                Assert.That(Samples(), Is.EqualTo(Enumerable.Repeat("Open", 4).Concat(Enumerable.Repeat("OpenHOPO", 4))));
                var pool = Field(_player, "_notePool");
                for (int i = 0; i < 8; i++)
                {
                    Call(pool, "ReturnAllObjects");
                    Call(_player, "Advance", i == 4 ? .41d : .21d);
                    var note = ((IEnumerable)Get(pool, "AllSpawned")).Cast<Component>().Single();
                    var data = Get(note, "NoteRef");
                    Assert.That(Get(data, "CenterNote"), Is.True);
                    var line = note.GetComponentInChildren(Production("YARG.Gameplay.Visuals.SustainLine"));
                    Assert.That(line != null, Is.EqualTo(i % 4 == 3));
                    if (i == 0 || i == 4) yield return AssertChordVisible(new[] { note });
                    if (line == null) continue;
                    data.GetType().GetField("Time").SetValue(data, (double)Get(_player, "PreviewTime") + .15d);
                    Call(note, "RefreshPosition");
                    var view = camera.GetComponent<Camera>();
                    view.Render();
                    var pixels = ReadFrame(_captureTarget);
                    var folder = Environment.GetEnvironmentVariable("YARG_BEAM_CAPTURES");
                    if (!string.IsNullOrEmpty(folder))
                        WriteFramePng(pixels, _captureTarget.width, _captureTarget.height, Path.Combine(folder, $"{mode}-{i}.png"));
                    line.GetComponent<MeshRenderer>().enabled = false;
                    view.Render();
                    var without = ReadFrame(_captureTarget);
                    line.GetComponent<MeshRenderer>().enabled = true;
                    Assert.That(Enumerable.Range(0, pixels.Length).Count(n => !pixels[n].Equals(without[n])), Is.GreaterThan(500));
                    if (mode == GameMode.FiveFretGuitar)
                    {
                        var profile = new ColorProfile("Sustain color");
                        profile.FiveFretGuitar.OpenNote = System.Drawing.Color.Lime;
                        profile.FiveFretGuitar.OpenHopoNote = System.Drawing.Color.Red;
                        Call(_player, "RefreshColors", profile);
                        view.Render();
                        var tinted = ReadFrame(_captureTarget);
                        if (!string.IsNullOrEmpty(folder))
                            WriteFramePng(tinted, _captureTarget.width, _captureTarget.height, Path.Combine(folder, $"Tint-{i}.png"));
                        Assert.That(Enumerable.Range(0, pixels.Length).Count(n => !pixels[n].Equals(without[n]) &&
                            (i == 3 ? tinted[n].g - tinted[n].r : tinted[n].r - tinted[n].g) > 12), Is.GreaterThan(500));
                        Call(_player, "RefreshColors", new ColorProfile("Default"));
                    }
                }
                if (mode == GameMode.SixFretGuitar) yield break;
                Call(_player, "ClearSpotlights");
                Call(_player, "QueueStandardFret", 1, -1);
                Assert.That(Samples(), Is.EqualTo(new[] { "Normal", "HOPO", "Tap" }.SelectMany(t => Enumerable.Repeat(t, 4))));
                _player.GetType().GetField("_spotlightRemaining", INSTANCE).SetValue(_player, 12);
                for (int i = 0; i < 12; i++)
                {
                    Call(pool, "ReturnAllObjects");
                    Call(_player, "Advance", i % 4 == 0 ? .41d : .21d);
                    var note = ((IEnumerable)Get(pool, "AllSpawned")).Cast<Component>().Single();
                    var line = note.GetComponentInChildren(Production("YARG.Gameplay.Visuals.SustainLine"));
                    Assert.That(line != null, Is.EqualTo(i % 4 == 3));
                }
            }
            else
            {
                Assert.That(Samples(), Is.EqualTo(Enumerable.Repeat(new[] { "HatSplash", "HatStomp" }, 4).SelectMany(pair => pair)));
                Call(_player, "Advance", .21d);
                Call(_player, "Advance", .21d);
                Assert.That(Samples().Length, Is.EqualTo(7));
                Call(_player, "Advance", .20d);
                Assert.That(Samples().Length, Is.EqualTo(6));
                var trail = _world.GetComponentInChildren(Production("YARG.Gameplay.Visuals.HiHatSustainVisual"));
                Assert.That(trail, Is.Not.Null);
                var renderer = trail.GetComponent<MeshRenderer>();
                Assert.That(renderer.localBounds.size.z, Is.EqualTo(2.4f).Within(.01f));
                var view = camera.GetComponent<Camera>();
                Call(_player, "Advance", .35d);
                view.Render();
                var pixels = ReadFrame(_captureTarget);
                var folder = Environment.GetEnvironmentVariable("YARG_BEAM_CAPTURES");
                if (!string.IsNullOrEmpty(folder))
                    WriteFramePng(pixels, _captureTarget.width, _captureTarget.height, Path.Combine(folder, "Splash.png"));
                renderer.enabled = false;
                view.Render();
                var without = ReadFrame(_captureTarget);
                Assert.That(Enumerable.Range(0, pixels.Length).Count(i => without[i].a == 255 && pixels[i].a < 250),
                    Is.Zero, "The splash must preserve the opaque highway underneath.");
                Assert.That(Enumerable.Range(0, pixels.Length).Count(i => !pixels[i].Equals(without[i])), Is.GreaterThan(100));
            }
        }

        [UnityTest]
        public IEnumerator TapStripAcrossThemes([ValueSource(nameof(HopoThemes))] string theme)
        {
            yield return BuildElitePreview(null, 5, gameMode: GameMode.FiveFretGuitar, themeName: theme);
            var pool = Field(_player, "_notePool");
            var profile = new ColorProfile("Tap strip");
            foreach (bool star in new[] { false, true })
            {
                Call(pool, "ReturnAllObjects");
                Call(_builder, "SpotlightNoteType", Enum.Parse(Production("YARG.Themes.ThemeNoteType"), "Tap"), star);
                Call(_player, "Advance", .21d);
                var note = ((IEnumerable)Get(pool, "AllSpawned")).Cast<Component>().First();
                yield return AssertChordVisible(new[] { note });
                var camera = _world.GetComponentInChildren(Production("YARG.Gameplay.Visuals.HighwayCameraRendering")).GetComponent<Camera>();
                Color32[] Capture(float amount)
                {
                    profile.FiveFretGuitar.TapStripEmission = amount;
                    Call(_player, "RefreshColors", profile);
                    camera.Render();
                    var pixels = ReadFrame(_captureTarget);
                    var folder = Environment.GetEnvironmentVariable("YARG_BEAM_CAPTURES");
                    if (!string.IsNullOrEmpty(folder))
                        WriteFramePng(pixels, _captureTarget.width, _captureTarget.height, Path.Combine(folder, $"{theme}-tap-{star}-{amount}.png"));
                    return pixels;
                }
                var low = Capture(0);
                var high = Capture(100);
                var restored = Capture(0);
                Assert.That(Enumerable.Range(0, low.Length).Count(i => !low[i].Equals(restored[i])), Is.Zero);
                Assert.That(Enumerable.Range(0, low.Length).Count(i => high[i].r - low[i].r > 12 ||
                    high[i].g - low[i].g > 12 || high[i].b - low[i].b > 12), Is.GreaterThan(12), $"{theme} star={star}");
            }
        }

        [UnityTest]
        public IEnumerator FiveFretGlowControlsChangeVisibleNotes([ValueSource(nameof(GuitarGlowThemes))] string theme)
        {
            yield return BuildElitePreview(null, 5, gameMode: GameMode.FiveFretGuitar, themeName: theme);
            var pool = Field(_player, "_notePool");
            var profile = new ColorProfile("Guitar glow");
            _captureTarget = (RenderTexture)CallStatic(Production("YARG.Helpers.CameraPreviewTexture"),
                "CreateOwnedPreviewTexture", 1280, 720, "Guitar glow");
            CallStatic(Production("YARG.Helpers.CameraPreviewTexture"), "SetOwnedPreviewTargets", _world.transform, _captureTarget);
            var camera = _world.GetComponentInChildren(Production("YARG.Gameplay.Visuals.HighwayCameraRendering")).GetComponent<Camera>();
            yield return WaitForRenderedFrame();
            foreach (var (type, field, peak, star) in new[]
            {
                ("Tap", "TapStripEmission", 100f, false), ("HOPO", "HopoGlowPercent", 200f, false),
                ("Open", "OpenNoteGlow", 1f, false), ("Open", "OpenNoteStarPowerGlow", 1f, true),
                ("OpenHOPO", "OpenHopoGlow", 1f, false), ("OpenHOPO", "OpenHopoStarPowerGlow", 1f, true)
            })
            {
                Call(pool, "ReturnAllObjects");
                Call(_builder, "SpotlightNoteType", Enum.Parse(Production("YARG.Themes.ThemeNoteType"), type), star);
                Call(_player, "Advance", .21d);
                var note = ((IEnumerable)Get(pool, "AllSpawned")).Cast<Component>().First();
                var data = Get(note, "NoteRef");
                data.GetType().GetField("Time").SetValue(data, (double)Get(_player, "PreviewTime") + .12d);
                Call(note, "RefreshPosition");
                Color32[] Capture(float value)
                {
                    profile.FiveFretGuitar.GetType().GetField(field).SetValue(profile.FiveFretGuitar, value);
                    Call(_player, "RefreshColors", profile);
                    camera.Render();
                    return ReadFrame(_captureTarget);
                }
                var low = Capture(0f);
                var high = Capture(peak);
                var restored = Capture(0f);
                Assert.That(Enumerable.Range(0, low.Length).Count(i => !low[i].Equals(restored[i])), Is.Zero, field);
                Assert.That(Enumerable.Range(0, low.Length).Count(i => high[i].r - low[i].r > 12 ||
                    high[i].g - low[i].g > 12 || high[i].b - low[i].b > 12), Is.GreaterThan(12), field);
            }
        }

        [UnityTest]
        public IEnumerator FiestaAccentedKicksHaveOutlinedWhiteTops()
        {
            yield return CheckAccentedKicks(5, "FourteenNightFiesta");
        }

        [UnityTest]
        public IEnumerator EliteAccentedKicksHaveOutlinedWhiteTops([ValueSource(nameof(HatPreviewLanes))] int lanes)
        {
            yield return CheckAccentedKicks(lanes, "Elite");
        }

        private IEnumerator CheckAccentedKicks(int lanes, string theme)
        {
            yield return BuildElitePreview(false, lanes, themeName: theme);
            var pool = Field(_player, "_notePool");
            string output = Environment.GetEnvironmentVariable("YARG_ELITE_CYLINDER_CAPTURES");
            foreach (var role in new[] { EliteDrumsColorRole.Kick, EliteDrumsColorRole.KickFlam })
            {
                Call(pool, "ReturnAllObjects");
                var descriptor = CallStatic(Production("YARG.Settings.Preview.EliteDrumsFakeNoteGenerator"), "Describe",
                    role, Enum.Parse(Production("YARG.Themes.ThemeNoteType"), "Accent"));
                Call(_builder, "SpotlightEliteRole", role, lanes == 8, descriptor);
                Call(_player, "Advance", .21d);
                var gem = ((IEnumerable)Get(pool, "AllSpawned")).Cast<Component>().Single();
                var renderer = gem.GetComponentsInChildren<MeshRenderer>().First(r => r.sharedMaterials.Length == 3);
                Assert.That(renderer.sharedMaterials[0].GetTag("EliteAccentTrim", false), Is.EqualTo("WhiteTrim"));
                yield return AssertChordVisible(new[] { gem }, string.IsNullOrEmpty(output) ? null :
                    Path.Combine(output, $"{lanes}-{role}-top.png"));
            }
        }

        [UnityTest]
        public IEnumerator EliteDrumFinishChangesOnTheHighway([ValueSource(nameof(HatPreviewLanes))] int lanes)
        {
            yield return BuildElitePreview(false, lanes, themeName: "Elite");
            var settings = Production("YARG.Settings.SettingsManager").GetProperty("Settings").GetValue(null);
            var finish = Get(settings, "EliteDrumInnerCircleFinish");
            var shell = Get(settings, "EliteDrumShellFinish");
            var colored = Get(settings, "EliteDrumOuterRingFinish");
            var savedColored = Get(colored, "Value");
            var originalProfile = (ColorProfile)Get(_player, "ColorProfile");
            var profile = (ColorProfile)originalProfile.CopyWithNewName("Head zones");
            void SetBlend(float value)
            {
                profile.EliteDrums.DrumHeadMatteBlend = value;
                Call(_player, "RefreshColors", profile);
            }
            var savedShell = Get(shell, "Value");
            var saved = Get(finish, "Value");
            var pool = Field(_player, "_notePool");
            var camera = _world.GetComponentInChildren(Production("YARG.Gameplay.Visuals.HighwayCameraRendering")).GetComponent<Camera>();
            var output = Environment.GetEnvironmentVariable("YARG_ELITE_CYLINDER_CAPTURES");
            var descriptor = CallStatic(Production("YARG.Settings.Preview.EliteDrumsFakeNoteGenerator"),
                "Describe", EliteDrumsColorRole.Snare, Enum.Parse(Production("YARG.Themes.ThemeNoteType"), "Normal"));
            Call(pool, "ReturnAllObjects");
            Call(_builder, "SpotlightEliteRole", EliteDrumsColorRole.Snare, lanes == 8, descriptor);
            Call(_player, "Advance", .21d);
            var gem = ((IEnumerable)Get(pool, "AllSpawned")).Cast<Component>().Single();
            yield return AssertChordVisible(new[] { gem });
            Color32[] Capture(string mode)
            {
                camera.Render();
                var pixels = ReadFrame(_captureTarget);
                if (!string.IsNullOrEmpty(output))
                    WriteFramePng(pixels, _captureTarget.width, _captureTarget.height, Path.Combine(output, $"{lanes}-{mode}.png"));
                return pixels;
            }
            try
            {
                void Select(object setting, string value) =>
                    Set(setting, "Value", Enum.Parse(saved.GetType(), value));
                Set(shell, "Value", Enum.Parse(savedShell.GetType(), "Glass"));
                foreach (bool ring in new[] { false, true })
                {
                    var zone = ring ? colored : finish;
                    Select(ring ? finish : colored, "Matte");
                    Color32[] last = null;
                    foreach (string mode in new[] { "Glass", "Flat", "Rectangular", "InnerPulse", "Matte" })
                    {
                        Select(zone, mode);
                        var frame = Capture($"{(ring ? "ring" : "center")}-{mode}");
                        if (last != null)
                            Assert.That(frame.Where((p,i) => Math.Abs(p.r-last[i].r) > 5 ||
                                Math.Abs(p.g-last[i].g) > 5).Count(), Is.GreaterThan(6), mode);
                        last = frame;
                    }
                }
                Set(shell, "Value", Enum.Parse(savedShell.GetType(), "Glass"));
                Select(finish, "Matte");
                Select(colored, "Matte");
                profile.EliteDrums.DrumHead = System.Drawing.Color.Blue;
                SetBlend(0f);
                var laneTint = Capture("matte-lane-color");
                SetBlend(1f);
                var headTint = Capture("matte-profile-color");
                Assert.That(headTint.Where((p,i) => p.b > p.r + 80 &&
                    Math.Max(Math.Abs(laneTint[i].r - p.r), Math.Abs(laneTint[i].b - p.b)) > 20).Count(), Is.GreaterThan(30));
                Select(finish, "InnerPulse");
                var pulse = Capture("inner-pulse-outer-matte");
                yield return new WaitForSecondsRealtime(.36f);
                var later = Capture("inner-pulse-outer-matte-later");
                Assert.That(later.Where((p,i) => Math.Abs(p.r - pulse[i].r) > 5).Count(), Is.GreaterThan(8));
                foreach (var mode in Enum.GetValues(savedShell.GetType()))
                {
                    Set(shell, "Value", mode);
                    var frame = Capture("shell-" + mode);
                    Assert.That(frame.Any(p => p.b > p.r + 80 && p.b > p.g + 80), Is.True, mode.ToString());
                }
            }
            finally
            {
                Set(finish, "Value", saved);
                Set(shell, "Value", savedShell);
                Set(colored, "Value", savedColored);
                Call(_player, "RefreshColors", originalProfile);
            }
        }

        [UnityTest]
        public IEnumerator FiestaSurfaceFinishesRenderOnTheHighway([ValueSource(nameof(HatPreviewLanes))] int lanes)
        {
            yield return BuildElitePreview(true, lanes, fiesta: true);
            var pool = Field(_player, "_notePool");
            var settings = Production("YARG.Settings.SettingsManager").GetProperty("Settings").GetValue(null);
            var finish = Get(settings, "FiestaGemSurface");
            var original = Get(finish, "Value");
            var camera = _world.GetComponentInChildren(Production("YARG.Gameplay.Visuals.HighwayCameraRendering")).GetComponent<Camera>();
            var output = Environment.GetEnvironmentVariable("YARG_FIESTA_SURFACE_CAPTURES");
            try
            {
                foreach (var role in new[] { EliteDrumsColorRole.Tom1, EliteDrumsColorRole.HatIndifferent, EliteDrumsColorRole.Kick })
                {
                    Call(pool, "ReturnAllObjects");
                    Call(_builder, "SpotlightEliteRole", role, false, null);
                    Call(_player, "Advance", .21d);
                    var gem = ((IEnumerable)Get(pool, "AllSpawned")).Cast<Component>().Single();
                    yield return AssertChordVisible(new[] { gem });
                    Color32[] Capture(string label)
                    {
                        camera.Render();
                        var frame = ReadFrame(_captureTarget);
                        if (!string.IsNullOrEmpty(output))
                            WriteFramePng(frame, _captureTarget.width, _captureTarget.height,
                                Path.Combine(output, $"{lanes}-{role}-{label}.png"));
                        return frame;
                    }
                    gem.gameObject.SetActive(false);
                    var empty = Capture("empty");
                    gem.gameObject.SetActive(true);
                    Set(finish, "Value", Enum.Parse(original.GetType(), "Original"));
                    var baseline = Capture("original");
                    int Difference(Color32 a, Color32 b) => Math.Max(Math.Abs(a.r - b.r),
                        Math.Max(Math.Abs(a.g - b.g), Math.Abs(a.b - b.b)));
                    var mask = Enumerable.Range(0, empty.Length).Where(i => Difference(empty[i], baseline[i]) > 10).ToArray();
                    int Changed(Color32[] a, Color32[] b) => mask.Count(i => Difference(a[i], b[i]) > 6);
                    Set(finish, "Value", Enum.Parse(original.GetType(), "Glassy"));
                    Assert.That(Changed(baseline, Capture("glassy")), Is.GreaterThan(20), role.ToString());
                    Set(finish, "Value", Enum.Parse(original.GetType(), "InnerPulse"));
                    var first = Capture("pulse");
                    Assert.That(Changed(baseline, first), Is.GreaterThan(20), role.ToString());
                    yield return new WaitForSecondsRealtime(.36f);
                    Assert.That(Changed(first, Capture("pulse-later")), Is.GreaterThan(20), role.ToString());
                }
            }
            finally { Set(finish, "Value", original); }
        }

        [UnityTest]
        public IEnumerator FiestaFlatFlamPulseChangesTogetherAcrossTheDivider()
        {
            yield return BuildElitePreview(true, 5, fiesta: true);
            var pool = Field(_player, "_notePool");
            var descriptor = CallStatic(Production("YARG.Settings.Preview.EliteDrumsFakeNoteGenerator"),
                "Describe", EliteDrumsColorRole.Tom2, Enum.Parse(Production("YARG.Themes.ThemeNoteType"), "Normal"));
            Call(pool, "ReturnAllObjects");
            Call(_builder, "SpotlightEliteRole", EliteDrumsColorRole.Tom2, false, descriptor);
            Call(_player, "Advance", .21d);
            var gem = ((IEnumerable)Get(pool, "AllSpawned")).Cast<Component>().Single(g =>
                (EliteDrumsColorRole)Get(Get(Get(g, "NoteRef"), "EliteDescriptor"), "Role") == EliteDrumsColorRole.Tom2);
            var data = Get(gem, "NoteRef");
            data.GetType().GetField("EliteHandFlam").SetValue(data, true);
            data.GetType().GetField("EliteFlatFlam").SetValue(data, true);
            Call(gem, "OnSettingChanged");
            Assert.That(gem.GetComponentsInChildren<MeshFilter>().Any(m => m.name == "Center join"), Is.True);
            yield return AssertChordVisible(new[] { gem });

            var camera = _world.GetComponentInChildren(Production("YARG.Gameplay.Visuals.HighwayCameraRendering")).GetComponent<Camera>();
            var finish = Get(Production("YARG.Settings.SettingsManager").GetProperty("Settings").GetValue(null), "FiestaGemSurface");
            var original = Get(finish, "Value");
            try
            {
                Set(finish, "Value", Enum.Parse(original.GetType(), "InnerPulse"));
                var frames = new Color32[4][];
                for (int i = 0; i < frames.Length; i++)
                {
                    camera.Render();
                    frames[i] = ReadFrame(_captureTarget);
                    yield return new WaitForSecondsRealtime(.20f);
                }
                // Map the visible pad pixels using the geometry itself, excluding the rest of the highway.
                camera.Render();
                var withGem = ReadFrame(_captureTarget);
                gem.gameObject.SetActive(false);
                camera.Render();
                var empty = ReadFrame(_captureTarget);
                int width = _captureTarget.width;
                float mirroredError = 0, motion = 0;
                int samples = 0;
                for (int y = 0; y < _captureTarget.height; y++)
                {
                    int start = y * width;
                    bool InGem(int x) => Math.Abs(withGem[start + x].b - empty[start + x].b) > 8;
                    int left = 0, right = width - 1;
                    while (left < width && !InGem(left)) left++;
                    while (right > left && !InGem(right)) right--;
                    for (int x = left + 2; x < (left + right) / 2; x++)
                    {
                        int mirrored = right + left - x;
                        if (!InGem(x) || !InGem(mirrored)) continue;
                        for (int i = 1; i < frames.Length; i++)
                        {
                            int change = frames[i][start + x].b - frames[i-1][start + x].b;
                            int mate = frames[i][start + mirrored].b - frames[i-1][start + mirrored].b;
                            if (Math.Abs(change) + Math.Abs(mate) < 12) continue;
                            mirroredError += Math.Abs(change - mate);
                            motion += Math.Abs(change) + Math.Abs(mate);
                            samples++;
                        }
                    }
                }
                Assert.That(samples, Is.GreaterThan(40), "Inner Pulse must move on the gem itself.");
                Assert.That(mirroredError / motion, Is.LessThan(.40f),
                    "Points reflected about the divider should brighten and dim together.");
            }
            finally { Set(finish, "Value", original); }
        }

        [UnityTest]
        public IEnumerator GhostBrightnessOnTheHighway([ValueSource(nameof(HatPreviewLanes))] int lanes)
        {
            yield return BuildElitePreview(false, lanes, themeName: "Elite");
            var settings = Production("YARG.Settings.SettingsManager").GetProperty("Settings").GetValue(null);
            var ring = Get(settings, "EliteDrumOuterRingFinish");
            var shell = Get(settings, "EliteDrumShellFinish");
            var priorRing = Get(ring, "Value");
            var priorShell = Get(shell, "Value");
            var original = (ColorProfile)Get(_player, "ColorProfile");
            var profile = (ColorProfile)original.CopyWithNewName("Ghost shell test");
            var pool = Field(_player, "_notePool");
            var descriptor = CallStatic(Production("YARG.Settings.Preview.EliteDrumsFakeNoteGenerator"),
                "Describe", EliteDrumsColorRole.Snare, Enum.Parse(Production("YARG.Themes.ThemeNoteType"), "Ghost"));
            Call(pool, "ReturnAllObjects");
            Call(_builder, "SpotlightEliteRole", EliteDrumsColorRole.Snare, lanes == 8, descriptor);
            Call(_player, "Advance", .21d);
            var gem = ((IEnumerable)Get(pool, "AllSpawned")).Cast<Component>().Single();
            yield return AssertChordVisible(new[] { gem });
            var camera = _world.GetComponentInChildren(Production("YARG.Gameplay.Visuals.HighwayCameraRendering")).GetComponent<Camera>();
            string output = Environment.GetEnvironmentVariable("YARG_ELITE_CYLINDER_CAPTURES");
            try
            {
                Set(shell, "Value", Enum.Parse(priorShell.GetType(), "Glass"));
                foreach (var finish in new[] { "Matte", "Rectangular" })
                {
                    Set(ring, "Value", Enum.Parse(priorRing.GetType(), finish));
                    Color32[] previous = null;
                    foreach (float gain in new[] { 0f, 40f, 100f })
                    {
                        profile.EliteDrums.GhostShellBrightnessPercent = gain;
                        Call(_player, "RefreshColors", profile);
                        camera.Render();
                        var pixels = ReadFrame(_captureTarget);
                        if (!string.IsNullOrEmpty(output))
                            WriteFramePng(pixels, _captureTarget.width, _captureTarget.height,
                                Path.Combine(output, $"{lanes}-ghost-{finish}-{gain}.png"));
                        if (previous != null)
                            Assert.That(pixels.Where((p, i) => p.r > previous[i].r + 4).Count(),
                                Is.GreaterThan(8), $"{finish} at {gain}%");
                        previous = pixels;
                    }
                }
            }
            finally
            {
                Set(ring, "Value", priorRing);
                Set(shell, "Value", priorShell);
                Call(_player, "RefreshColors", original);
            }
        }

        [UnityTest]
        public IEnumerator EliteAccentTrimGainChangesTheRenderedNote()
        {
            yield return BuildElitePreview(true, 5);
            var pool = Field(_player, "_notePool");
            foreach (var role in new[] { EliteDrumsColorRole.Snare, EliteDrumsColorRole.HatOpen, EliteDrumsColorRole.Kick })
            {
                Call(pool, "ReturnAllObjects");
                var descriptor = CallStatic(Production("YARG.Settings.Preview.EliteDrumsFakeNoteGenerator"),
                    "Describe", role, Enum.Parse(Production("YARG.Themes.ThemeNoteType"), "Accent"));
                Call(_builder, "SpotlightEliteRole", role, false, descriptor);
                Call(_player, "Advance", .21d);
                var gem = ((IEnumerable)Get(pool, "AllSpawned")).Cast<Component>().Single();
                yield return AssertChordVisible(new[] { gem });
                var colors = new ColorProfile("Accent trim");
                var camera = _world.GetComponentInChildren(Production("YARG.Gameplay.Visuals.HighwayCameraRendering")).GetComponent<Camera>();
                Color32[] Render(float gain)
                {
                    colors.EliteDrums.AccentGlowPercent = gain;
                    Call(_player, "RefreshColors", colors);
                    camera.Render();
                    return ReadFrame(_captureTarget);
                }
                var dark = Render(0f);
                var bright = Render(200f);
                Assert.That(Enumerable.Range(0, bright.Length).Count(i => bright[i].r > dark[i].r + 2),
                    Is.GreaterThan(5), role.ToString());
            }
        }

        [UnityTest]
        public IEnumerator EliteColorSpotlightShowsPairedDynamicsOnTheSelectedModels()
        {
            yield return BuildElitePreview(null, 5);
            var pool = Field(_player, "_notePool");
            var themeNote = Production("YARG.Themes.ThemeNote");
            foreach (var role in new[] { EliteDrumsColorRole.Snare, EliteDrumsColorRole.Tom2, EliteDrumsColorRole.HatOpen,
                EliteDrumsColorRole.KickFlam, EliteDrumsColorRole.Splash })
            {
                bool star = role == EliteDrumsColorRole.HatOpen;
                Call(_builder, "SpotlightEliteColor", role, star);
                string[] models = role switch
                {
                    EliteDrumsColorRole.Snare or EliteDrumsColorRole.Tom2 => new[] { "Ghost", "Normal", "Accent", "EliteVFlamGhost",
                        "EliteVFlam", "EliteVFlamAccent", "EliteFlatFlamGhost", "EliteFlatFlam", "EliteFlatFlamAccent" },
                    EliteDrumsColorRole.HatOpen => new[] { "OpenHiHatGhost", "OpenHiHat", "OpenHiHatAccent",
                        "OpenHiHatFlamGhost", "OpenHiHatFlam", "OpenHiHatFlamAccent",
                        "OpenHiHatFlamGhost", "OpenHiHatFlam", "OpenHiHatFlamAccent" },
                    EliteDrumsColorRole.KickFlam => new[] { "KickFlamGhost", "KickFlam", "KickFlamAccent" },
                    _ => new[] { "HatSplash" }
                };
                if (role is EliteDrumsColorRole.Tom2 or EliteDrumsColorRole.HatOpen)
                {
                    var family = role == EliteDrumsColorRole.Tom2
                        ? new[] { EliteDrumsColorRole.Tom1, EliteDrumsColorRole.Tom2, EliteDrumsColorRole.Tom3 }
                        : new[] { EliteDrumsColorRole.HatIndifferent, EliteDrumsColorRole.LeftCrash, EliteDrumsColorRole.Ride, EliteDrumsColorRole.RightCrash };
                    for (int beat = 0; beat < (star ? 9 : 8); beat++)
                    {
                        Call(_builder, "SpotlightEliteColor", role, star);
                        Call(pool, "ReturnAllObjects");
                        Call(_player, "Advance", .21d);
                        var chord = ((IEnumerable)Get(pool, "AllSpawned")).Cast<Component>().Select(g => Get(g, "NoteRef")).ToArray();
                        if (star)
                            family[0] = (beat % 3) switch { 0 => EliteDrumsColorRole.HatClosed,
                                1 => EliteDrumsColorRole.HatIndifferent, _ => EliteDrumsColorRole.HatOpen };
                        Assert.That(chord.Select(data => Get(Get(data, "EliteDescriptor"), "Role")), Is.EquivalentTo(family));
                        Assert.That(chord.Select(data => Get(data, "Time")).Distinct().Count(), Is.EqualTo(1));
                        Assert.That(chord.Select(data => Get(data, "ForceStarPower")), Is.All.EqualTo(star));
                        if (beat == 0 || (star && beat < 3))
                            yield return AssertChordVisible(((IEnumerable)Get(pool, "AllSpawned")).Cast<Component>().ToArray());
                    }
                }
                for (int i = 0; i < models.Length * 2; i++)
                {
                    // Continuous color-picker edits must still let later dynamics and flams appear.
                    Call(_builder, "SpotlightEliteColor", role, star);
                    Call(pool, "ReturnAllObjects");
                    Call(_player, "Advance", .21d);
                    var chord = ((IEnumerable)Get(pool, "AllSpawned")).Cast<Component>().ToArray();
                    var gem = chord.Single(g => (EliteDrumsColorRole)Get(Get(Get(g, "NoteRef"), "EliteDescriptor"), "Role") == role);
                    var data = Get(gem, "NoteRef");
                    int step = i % 10;
                    if (role == EliteDrumsColorRole.KickFlam || step == 0)
                    {
                        Assert.That(chord.Length, Is.EqualTo(1));
                    }
                    else
                    {
                        var kick = chord.Single(g => g != gem);
                        var companion = Get(kick, "NoteRef");
                        var expectedRole = step <= 3 ? EliteDrumsColorRole.Kick :
                            step <= 6 ? EliteDrumsColorRole.DoubleKick : EliteDrumsColorRole.KickFlam;
                        var suffix = ((step - 1) % 3) switch { 0 => "Ghost", 1 => "", _ => "Accent" };
                        string kickType = expectedRole == EliteDrumsColorRole.KickFlam ? "KickFlam" : "Kick";
                        Assert.That(Get(Get(companion, "EliteDescriptor"), "Role"), Is.EqualTo(expectedRole));
                        Assert.That(Get(kick.GetComponentInChildren(themeNote), "NoteType").ToString(), Is.EqualTo(kickType + suffix));
                        Assert.That(Get(companion, "Time"), Is.EqualTo(Get(data, "Time")));
                        Assert.That(Get(companion, "ForceStarPower"), Is.EqualTo(star));
                    }
                    Assert.That(Get(data, "ForceStarPower"), Is.EqualTo(star));
                    Assert.That(Get(data, "EliteFlatFlam"), Is.EqualTo(i >= 12));
                    Assert.That(Get(gem.GetComponentInChildren(themeNote), "NoteType").ToString(),
                        Is.EqualTo(models[i / 2]), $"{role}, sample {i + 1}");
                }
            }
            // Leave the splash color idle. It keeps the usual inspection time, then returns to the kit tour.
            for (int i = 0; i <= 16; i++)
            {
                Call(pool, "ReturnAllObjects");
                Call(_player, "Advance", .21d);
                var roles = ((IEnumerable)Get(pool, "AllSpawned")).Cast<Component>()
                    .Select(gem => Get(Get(gem, "NoteRef"), "NoteType")).ToArray();
                Assert.That(roles.Contains(EliteDrumsColorRole.Splash), Is.EqualTo(i < 16));
            }
        }

        [UnityTest]
        public IEnumerator KitTourFourNoteCollisionIsVisibleOnTheHighway([ValueSource(nameof(HatPreviewLanes))] int lanes)
        {
            yield return BuildElitePreview(true, lanes);
            var pool = Field(_player, "_notePool");
            var generator = Get(Get(_player, "CurrentGameModeInfo"), "Generator");
            int cycle = (int)generator.GetType().GetProperty("CycleLength").GetValue(null);
            var chord = Array.Empty<Component>();
            for (int i = 0; i < cycle; i++)
            {
                Call(pool, "ReturnAllObjects");
                Call(_player, "Advance", .21d);
                chord = ((IEnumerable)Get(pool, "AllSpawned")).Cast<Component>().ToArray();
                if (chord.Length == 4 && chord.Any(n =>
                    (EliteDrumsColorRole)Get(Get(Get(n, "NoteRef"), "EliteDescriptor"), "Role") == EliteDrumsColorRole.Tom3))
                    break;
            }

            Assert.That(chord.Select(n => Get(Get(Get(n, "NoteRef"), "EliteDescriptor"), "Role")),
                Is.EquivalentTo(new[] { EliteDrumsColorRole.RightCrash, EliteDrumsColorRole.Tom3,
                    EliteDrumsColorRole.Kick, EliteDrumsColorRole.Splash }));
            Assert.That(chord.Count(n => (bool)Get(Get(n, "NoteRef"), "OffsetElitePair")), Is.EqualTo(lanes == 5 ? 2 : 0));
            yield return AssertChordVisible(chord);
        }

        private static readonly (int Lanes, bool Proportional)[] WeightedPreviewLayouts =
            { (5, false), (5, true), (8, false), (8, true) };

        [UnityTest]
        public IEnumerator WeightedGemSizingIsVisibleOnTheHighway(
            [ValueSource(nameof(WeightedPreviewLayouts))] (int Lanes, bool Proportional) mode)
        {
            var layout = mode.Lanes == 5 ? EliteDrumsLayoutPreset.Compact : EliteDrumsLayoutPreset.Full;
            int tom1 = Array.FindIndex(layout.Slots, slot => slot.Drum == "tom1");
            layout.FretWeights[tom1] = 1.10f;
            layout.ScaleGemHeightAndDepth = mode.Proportional;
            yield return BuildElitePreview(true, mode.Lanes, layout);
            var pool = Field(_player, "_notePool");
            Call(pool, "ReturnAllObjects");
            Call(_builder, "SpotlightEliteColor", EliteDrumsColorRole.Tom1, false);
            Call(_player, "Advance", .21d);
            var chord = ((IEnumerable)Get(pool, "AllSpawned")).Cast<Component>().ToArray();
            var scales = chord.ToDictionary(g => (EliteDrumsColorRole)Get(Get(Get(g, "NoteRef"), "EliteDescriptor"), "Role"),
                g => g.transform.localScale);
            var wide = scales[EliteDrumsColorRole.Tom1];
            var normal = scales[EliteDrumsColorRole.Tom2];
            Assert.That(wide.x / normal.x, Is.EqualTo(1.10f).Within(.001f));
            float expected = mode.Proportional ? 1.10f : 1f;
            Assert.That(wide.y / normal.y, Is.EqualTo(expected).Within(.001f));
            Assert.That(wide.z / normal.z, Is.EqualTo(expected).Within(.001f));
            string axes = mode.Proportional ? "proportional" : "horizontal";
            yield return AssertChordVisible(chord, Path.Combine(Path.GetTempPath(), $"yarg-weighted-gems-{mode.Lanes}-{axes}.png"));
        }

        private IEnumerator AssertChordVisible(Component[] chord, string capturePath = null, bool preserveTimes = false)
        {
            foreach (var gem in chord)
            {
                var data = Get(gem, "NoteRef");
                if (!preserveTimes) data.GetType().GetField("Time").SetValue(data, (double)Get(_player, "PreviewTime") + .12d);
                Call(gem, "RefreshPosition");
            }
            var targets = Production("YARG.Helpers.CameraPreviewTexture");
            _captureTarget ??= (RenderTexture)CallStatic(targets, "CreateOwnedPreviewTexture", 1280, 720, "Elite collision");
            CallStatic(targets, "SetOwnedPreviewTargets", _world.transform, _captureTarget);
            var camera = _world.GetComponentInChildren(Production("YARG.Gameplay.Visuals.HighwayCameraRendering")).GetComponent<Camera>();
            yield return WaitForRenderedFrame();
            camera.Render();
            var all = ReadFrame(_captureTarget);
            if (capturePath != null) WriteFramePng(all, _captureTarget.width, _captureTarget.height, capturePath);
            foreach (var gem in chord)
            {
                var renderers = gem.GetComponentsInChildren<Renderer>().Where(r => r.enabled).ToArray();
                foreach (var renderer in renderers) renderer.enabled = false;
                camera.Render();
                var omitted = ReadFrame(_captureTarget);
                foreach (var renderer in renderers) renderer.enabled = true;
                Assert.That(Enumerable.Range(0, all.Length).Count(i => Math.Abs(all[i].r - omitted[i].r) > 8
                    || Math.Abs(all[i].g - omitted[i].g) > 8 || Math.Abs(all[i].b - omitted[i].b) > 8),
                    Is.GreaterThan(20), $"{Get(Get(gem, "NoteRef"), "NoteType")} visible in comparison chord");
            }
        }

        [UnityTest]
        public IEnumerator VolumeCymbalFlamPreviewReusesOneJoinedModelForBothForms()
        {
            yield return BuildElitePreview(true, 5);
            SpotlightOpenHat("Accent", false);
            Call(_player, "Advance", .35d);
            var spawned = (IList)Get(Field(_player, "_notePool"), "AllSpawned");
            var note = (Component)spawned[spawned.Count - 1];
            var data = Get(note, "NoteRef");
            var themeNote = Production("YARG.Themes.ThemeNote");
            data.GetType().GetField("EliteHandFlam").SetValue(data, true);
            foreach (bool lefty in new[] { false, true })
            foreach (var layout in new[] { DrumFlamLayout.V, DrumFlamLayout.Bucket, DrumFlamLayout.Parallel })
            foreach (bool flat in new[] { true, false })
            {
                Set(_player, "LeftyFlip", lefty);
                Set(_player, "FlamLayout", layout);
                data.GetType().GetField("EliteFlatFlam").SetValue(data, flat);
                Call(note, "OnSettingChanged");
                var models = note.GetComponentsInChildren(themeNote);
                Assert.That(models, Has.Length.EqualTo(1));
                Assert.That(Get(models[0], "NoteType").ToString(), Is.EqualTo("OpenHiHatFlamAccent"));
                var marker = (GameObject)Field(models[0], "_flatFlamMarker");
                Assert.That(marker.activeInHierarchy, Is.EqualTo(flat));
            }
            data.GetType().GetField("EliteHandFlam").SetValue(data, false);
            Call(note, "OnSettingChanged");
            Assert.That(Get(note.GetComponentInChildren(themeNote), "NoteType").ToString(), Is.EqualTo("OpenHiHatAccent"));
        }

        [UnityTest]
        public IEnumerator ExperimentalGlowRowsPreviewTheirNoteFamilies()
        {
            var manager = Production("YARG.Settings.SettingsManager");
            var tab = ((IEnumerable)manager.GetField("AllSettingsTabs").GetValue(null)).Cast<object>()
                .Single(t => (string)Get(t, "Name") == "EliteDrumExperiments");
            var fakePlayer = Production("YARG.Settings.Preview.FakeTrackPlayer");
            var themeNote = Production("YARG.Themes.ThemeNote");
            _world = new GameObject("Experimental glow settings preview");
            foreach (var row in new[] { "EliteOpenHatShadowPeak", "EliteCymbalFlamGlowMaximum", "EliteDrumInnerCircleFinish" })
            {
                bool open = row == "EliteOpenHatShadowPeak";
                Call(tab, "OnSettingSelected", row);
                var task = Call(tab, "BuildPreviewWorld", _world.transform);
                var awaiter = task.GetType().GetMethod("GetAwaiter").Invoke(task, null);
                awaiter.GetType().GetMethod("GetResult").Invoke(awaiter, null);
                yield return null;
                _player = _world.GetComponentInChildren(fakePlayer);
                Assert.That(_player, Is.Not.Null, row);
                ((Behaviour)_player).enabled = false;
                var pool = Field(_player, "_notePool");
                var seen = new System.Collections.Generic.HashSet<string>();
                int cycle = open ? 9 : 36;
                for (int i = 0; i < cycle; i++)
                {
                    Call(_player, "Advance", .35d);
                    var live = ((IEnumerable)Get(pool, "AllSpawned")).Cast<Component>()
                        .OrderByDescending(n => (double)Get(Get(n, "NoteRef"), "Time")).First();
                    var data = Get(live, "NoteRef");
                    var role = ((EliteDrumsColorRole)Get(Get(data, "EliteDescriptor"), "Role")).ToString();
                    string type = Get(live.GetComponentInChildren(themeNote), "NoteType").ToString();
                    if (row == "EliteDrumInnerCircleFinish")
                        Assert.That(live.GetComponentsInChildren<MeshFilter>().Any(filter => filter.name == "Drum"), Is.True);
                    else if (open) Assert.That(type, Does.StartWith("OpenHiHat"));
                    else Assert.That(type, Does.Contain("Flam"));
                    seen.Add(role + type + Get(data, "EliteFlatFlam"));
                }
                Assert.That(seen.Count, Is.EqualTo(cycle), row);
                // Switching between endpoints must keep the current preview and cycle alive.
                var builder = Get(tab, "PreviewBuilder");
                Call(tab, "OnSettingSelected", row == "EliteDrumInnerCircleFinish" ? "EliteDrumShellFinish" : open ? "EliteOpenHatGhostGlow" : "EliteCymbalFlamGlowMinimum");
                Assert.That(Get(tab, "PreviewBuilder"), Is.SameAs(builder));
                foreach (Transform child in _world.transform.Cast<Transform>().ToArray())
                    UnityEngine.Object.Destroy(child.gameObject);
                yield return null;
            }
            Call(tab, "OnTabExit");
        }

        [UnityTest]
        public IEnumerator CymbalFlamPulseSeparatesTheBellsOnTheHighway([ValueSource(nameof(HatPreviewLanes))] int lanes)
        {
            yield return BuildElitePreview(true, lanes);
            var normal = Enum.Parse(Production("YARG.Themes.ThemeNoteType"), "Normal");
            var descriptor = CallStatic(Production("YARG.Settings.Preview.EliteDrumsFakeNoteGenerator"),
                "Describe", EliteDrumsColorRole.HatClosed, normal);
            Call(_builder, "SpotlightEliteRole", EliteDrumsColorRole.HatClosed, false, descriptor);
            Call(_player, "Advance", .35d);
            var spawned = (IList)Get(Field(_player, "_notePool"), "AllSpawned");
            var note = (Component)spawned[spawned.Count - 1];
            foreach (Component other in spawned)
                if (other != note) other.gameObject.SetActive(false);
            var data = Get(note, "NoteRef");
            data.GetType().GetField("EliteHandFlam").SetValue(data, true);
            data.GetType().GetField("Time").SetValue(data, (double)Get(_player, "PreviewTime") + .12d);
            var targets = Production("YARG.Helpers.CameraPreviewTexture");
            _captureTarget = (RenderTexture)CallStatic(targets, "CreateOwnedPreviewTexture", 1280, 720, "Cymbal flam pulse");
            CallStatic(targets, "SetOwnedPreviewTargets", _world.transform, _captureTarget);
            var camera = _world.GetComponentInChildren(Production("YARG.Gameplay.Visuals.HighwayCameraRendering")).GetComponent<Camera>();
            yield return WaitForRenderedFrame();

            const string gains = "_YargCymbalFlamGlowAdjustments";
            const string clock = "_YargFlamGlowPhase";
            var oldGains = Shader.GetGlobalVector(gains);
            var controls = Activator.CreateInstance(Production("YARG.Settings.SettingsManager").GetNestedType("SettingContainer"));
            var maximum = Get(controls, "EliteCymbalFlamGlowMaximum");
            var oldClock = Shader.GetGlobalFloat(clock);
            Color32[] Frame(float beat)
            {
                Shader.SetGlobalFloat(clock, beat);
                camera.Render();
                return ReadFrame(_captureTarget);
            }

            try
            {
                Shader.SetGlobalVector(gains, Vector4.zero);
                float previousLeft = 0f;
                foreach (bool flat in new[] { true, false })
                foreach (bool lefty in new[] { false, true })
                {
                    Set(_player, "LeftyFlip", lefty);
                    data.GetType().GetField("EliteFlatFlam").SetValue(data, flat);
                    Call(note, "OnSettingChanged");
                    Call(note, "RefreshPosition");
                    var group = note.GetComponentInChildren(Production("YARG.Gameplay.Visuals.NoteGroup"));
                    var top = group.GetComponentsInChildren<MeshRenderer>().Single(r => r.name == "Top");
                    Assert.That(top.sharedMaterials[1].GetVector("_CymbalFlamPulse").z, Is.EqualTo(2f), "Preview clock");
                    foreach (float rate in new[] { .25f, .5f, 1f, 2f, 4f })
                    {
                        Call(group, "ConfigureOpenHatGlow", DrumOpenHatGlow.Static, rate, true, lefty);
                        Assert.That(top.sharedMaterials[1].GetVector("_CymbalFlamPulse").x,
                            Is.EqualTo(flat ? rate : rate * .5f), $"Bell cadence at {rate} pulses per quarter");
                    }
                    // Hold both timing samples on the same rendered frame so shine and highway scroll cancel.
                    Call(group, "ConfigureOpenHatGlow", DrumOpenHatGlow.Static, 1f, false, lefty);
                    var beat = Frame(1f);
                    var opposite = Frame(flat ? 1.5f : 2f);
                    var mask = Enumerable.Range(0, beat.Length).Where(i => Math.Abs(beat[i].g - opposite[i].g) > 8).ToArray();
                    Assert.That(mask.Length, Is.GreaterThan(24), $"Visible bell pixels ({lanes} lanes)");
                    int middle = (mask.Min(i => i % _captureTarget.width) + mask.Max(i => i % _captureTarget.width)) / 2;
                    int left = mask.Where(i => i % _captureTarget.width < middle).Sum(i => beat[i].g - opposite[i].g);
                    int right = mask.Where(i => i % _captureTarget.width > middle).Sum(i => beat[i].g - opposite[i].g);
                    if (flat)
                    {
                        Assert.That(left, Is.Positive);
                        Assert.That(right, Is.Positive);
                        Set(maximum, "Value", 150f);
                        var boosted = Frame(1f);
                        Assert.That(mask.Count(i => boosted[i].g > beat[i].g + 3), Is.GreaterThan(12), "150% exceeds authored peak");
                        Set(maximum, "Value", 100f);
                    }
                    else
                    {
                        Assert.That(Math.Sign(left) * Math.Sign(right), Is.EqualTo(-1), "Opposite bell phases");
                        if (lefty) Assert.That(Math.Sign(left), Is.EqualTo(-Math.Sign(previousLeft)), "Mirrored lead");
                        previousLeft = left;
                    }
                }
            }
            finally
            {
                Shader.SetGlobalVector(gains, oldGains);
                Shader.SetGlobalFloat(clock, oldClock);
            }
        }

        [UnityTest]
        public IEnumerator NeutralOpenHatPulseReachesTheProjectedWell([ValueSource(nameof(HatPreviewLanes))] int laneCount) =>
            CheckOpenHatGlow("OpenHiHat", "EliteOpenHatNeutralGlow", laneCount);

        [UnityTest]
        public IEnumerator GhostOpenHatPulseReachesTheProjectedWell([ValueSource(nameof(HatPreviewLanes))] int laneCount) =>
            CheckOpenHatGlow("OpenHiHatGhost", "EliteOpenHatGhostGlow", laneCount);

        [UnityTest]
        public IEnumerator AccentOpenHatPulseReachesTheProjectedWell([ValueSource(nameof(HatPreviewLanes))] int laneCount) =>
            CheckOpenHatGlow("OpenHiHatAccent", "EliteOpenHatAccentGlow", laneCount);

        private IEnumerator CheckOpenHatGlow(string noteType, string peakSetting, int laneCount)
        {
            yield return BuildElitePreview(true, laneCount);
            string strength = noteType == "OpenHiHatGhost" ? "Ghost" : noteType == "OpenHiHatAccent" ? "Accent" : "Normal";
            SpotlightOpenHat(strength, false);
            Call(_player, "Advance", .35d);
            var pool = Field(_player, "_notePool");
            var spawned = (IList)Get(pool, "AllSpawned");
            var note = (Component)spawned[spawned.Count - 1];
            var noteRef = Get(note, "NoteRef");
            noteRef.GetType().GetField("Time").SetValue(noteRef, (double)Get(_player, "PreviewTime") + .2d);
            Call(note, "RefreshPosition");
            var group = note.GetComponentInChildren(Production("YARG.Gameplay.Visuals.NoteGroup"));
            Assert.That(group.GetComponentsInChildren<MeshRenderer>().Any(r => r.name == "Well pulse"), Is.True);

            var targets = Production("YARG.Helpers.CameraPreviewTexture");
            _captureTarget = (RenderTexture)CallStatic(targets, "CreateOwnedPreviewTexture", 1152, 960, "Open hat highway pulse");
            CallStatic(targets, "SetOwnedPreviewTargets", _world.transform, _captureTarget);
            var highway = _world.GetComponentInChildren(Production("YARG.Gameplay.Visuals.HighwayCameraRendering"));
            // A projected offset separates the player's well from its ordinary Unity camera position.
            Call(highway, "SetHorizontalOffsetPx", 96f);
            var camera = highway.GetComponent<Camera>();
            yield return WaitForRenderedFrame();

            Color32[] Capture(float phase = 1f)
            {
                Shader.SetGlobalFloat("_YargFlamGlowPhase", phase);
                camera.Render();
                return ReadFrame(_captureTarget);
            }

            int phaseId = Shader.PropertyToID("_YargFlamGlowPhase");
            float savedPhase = Shader.GetGlobalFloat(phaseId);
            const string GAINS = "_YargOpenHatGlowAdjustments";
            const string SHADOW_GAINS = "_YargOpenHatShadowAdjustments";
            var savedGains = Shader.GetGlobalVector(GAINS);
            var savedShadowGains = Shader.GetGlobalVector(SHADOW_GAINS);
            var settings = Activator.CreateInstance(Production("YARG.Settings.SettingsManager")
                .GetNestedType("SettingContainer", BindingFlags.Public));
            void Tune(string name, float value)
            {
                var slider = Get(settings, name);
                Call(slider, "SetValueWithoutNotify", value);
                Call(slider, "ForceInvokeCallback");
            }
            try
            {
                Call(Get(settings, peakSetting), "ForceInvokeCallback");
                Call(Get(settings, "EliteOpenHatGlowMinimum"), "ForceInvokeCallback");
                Call(Get(settings, "EliteOpenHatShadowMinimum"), "ForceInvokeCallback");
                Call(Get(settings, "EliteOpenHatShadowPeak"), "ForceInvokeCallback");
                float defaultPeak = (float)Get(Get(settings, peakSetting), "Value");
                group.gameObject.SetActive(false);
                var background = Capture();
                group.gameObject.SetActive(true);
                Call(group, "ConfigureOpenHatGlow", DrumOpenHatGlow.Static, 1f, false, false);
                var bright = Capture();
                // Locate the whole well even where the authored Ghost is barely brighter than the highway.
                Tune(peakSetting, 150f);
                var lit = Capture();
                Tune(peakSetting, defaultPeak);
                // Restrict comparisons to the projected note so a misplaced overlay cannot pass.
                var notePixels = Enumerable.Range(0, bright.Length)
                    .Where(i => lit[i].g - background[i].g > 30).ToArray();
                Assert.That(notePixels.Length, Is.GreaterThan(20), noteType);
                int Dimmed(Color32[] peak, Color32[] low) =>
                    notePixels.Count(i => peak[i].g - low[i].g > 15);

                if (noteType == "OpenHiHatGhost")
                {
                    Call(group, "ConfigureOpenHatGlow", DrumOpenHatGlow.Radial, 1f, false, false);
                    int BrightnessSwing()
                    {
                        var peak = Capture(1f);
                        var low = Capture(1.5f);
                        return notePixels.Sum(i => Math.Max(0, peak[i].g - low[i].g));
                    }
                    int originalSwing = BrightnessSwing();
                    Tune(peakSetting, 50f);
                    int strongerSwing = BrightnessSwing();
                    Assert.That(strongerSwing, Is.GreaterThan(originalSwing));
                    Tune(peakSetting, defaultPeak);
                }
                foreach (var mode in new[] { DrumOpenHatGlow.Radial, DrumOpenHatGlow.WholeSurface, DrumOpenHatGlow.PulsingShadow })
                {
                    foreach (float rate in new[] { 0.25f, 0.5f, 1f, 2f, 4f })
                    {
                        Call(group, "ConfigureOpenHatGlow", mode, rate, false, false);
                        var peak = Capture(1f);
                        var low = Capture(1f + 0.5f / rate);
                        var nextPeak = Capture(1f + 1f / rate);
                        int dimmed = Dimmed(peak, low);
                        Debug.Log($"{noteType} {mode} rate={rate}: {dimmed} note pixels dimmed.");
                        Assert.That(dimmed, Is.GreaterThan(8), $"{noteType} {mode} rate={rate}");
                        Assert.That(Dimmed(peak, nextPeak), Is.Zero, "The next peak must recover.");
                    }
                }

                // The two sides trade brightness. Lefty traverses the same highway pixels in reverse.
                Call(group, "ConfigureOpenHatGlow", DrumOpenHatGlow.CircularSweep, 1f, false, false);
                var clockwise = Capture(1.25f);
                var opposite = Capture(1.75f);
                Assert.That(Dimmed(clockwise, opposite), Is.GreaterThan(3), noteType + " first bright lobe");
                Assert.That(Dimmed(opposite, clockwise), Is.GreaterThan(3), noteType + " opposite bright lobe");
                Call(group, "ConfigureOpenHatGlow", DrumOpenHatGlow.CircularSweep, 1f, false, true);
                var lefty = Capture(1.25f);
                Assert.That(Dimmed(opposite, lefty) + Dimmed(lefty, opposite), Is.Zero, noteType + " lefty sweep");
                Call(group, "ConfigureOpenHatGlow", DrumOpenHatGlow.CircularSweep, 2f, false, false);
                var eighth = Capture(1.125f);
                Assert.That(Dimmed(clockwise, eighth) + Dimmed(eighth, clockwise), Is.Zero, noteType + " eighth-note sweep");

                Call(group, "ConfigureOpenHatGlow", DrumOpenHatGlow.StaticShadow, 1f, false, false);
                var shadow = Capture(1f);
                var steady = Capture(1.5f);
                Assert.That(Dimmed(bright, shadow), Is.GreaterThan(3), noteType + " shaded basin");
                Assert.That(Dimmed(shadow, steady) + Dimmed(steady, shadow), Is.Zero);
                Call(group, "ConfigureOpenHatGlow", DrumOpenHatGlow.PulsingShadow, 1f, false, false);
                var shadowPeak = Capture(1f);
                var shadowLow = Capture(1.5f);
                // The Ghost shadow changes from 8% (static) to 4% (pulsing). Measure the
                // combined change over the well, including pixels below the 15-level pulse cutoff.
                Assert.That(notePixels.Sum(i => shadow[i].g - shadowPeak[i].g), Is.GreaterThan(notePixels.Length),
                    noteType + " deeper shadow at the default pulse peak");
                Assert.That(Dimmed(shadowPeak, shadowLow), Is.GreaterThan(8), noteType + " shadow pulse");

                Tune("EliteOpenHatShadowPeak", 100f);
                var fullyLit = Capture(1f);
                Assert.That(Dimmed(bright, fullyLit) + Dimmed(fullyLit, bright), Is.Zero,
                    "At 100% the shaded peak matches the exposed peak.");
                Tune("EliteOpenHatShadowMinimum", 5f);
                var raisedTrough = Capture(1.5f);
                Tune("EliteOpenHatShadowMinimum", 0f);
                var darkTrough = Capture(1.5f);
                Assert.That(Dimmed(raisedTrough, darkTrough), Is.GreaterThan(3), noteType + " live shadow minimum");
                Assert.That(Dimmed(fullyLit, Capture(1f)), Is.Zero, "The minimum must not reduce the peak.");
                Tune("EliteOpenHatShadowPeak", 20f);
                var staticDepthPeak = Capture(1f);
                Assert.That(Dimmed(fullyLit, staticDepthPeak), Is.GreaterThan(3), noteType + " live shadow peak");
                Assert.That(Dimmed(staticDepthPeak, shadow) + Dimmed(shadow, staticDepthPeak), Is.Zero,
                    "Matching the static shadow's depth must reproduce its mask and exposed crescent.");
                var sameTrough = Capture(1.5f);
                Assert.That(Dimmed(darkTrough, sameTrough) + Dimmed(sameTrough, darkTrough), Is.Zero,
                    "The shadow peak must not move a lower shadow minimum.");

                // Move the sliders on an already visible note, including in Static mode.
                Tune(peakSetting, defaultPeak);
                Call(group, "ConfigureOpenHatGlow", DrumOpenHatGlow.Static, 1f, false, false);
                Assert.That(Dimmed(bright, Capture(1.5f)), Is.Zero);
                Tune(peakSetting, 0f);
                var off = Capture();
                Tune(peakSetting, 100f);
                var raised = Capture();
                Assert.That(Dimmed(bright, off), Is.GreaterThan(8), "Zero peak must dim the exposed well.");
                Assert.That(Dimmed(raised, bright), Is.GreaterThan(8), "Raising this role's peak must brighten it.");

                Call(group, "ConfigureOpenHatGlow", DrumOpenHatGlow.WholeSurface, 1f, false, false);
                Tune("EliteOpenHatGlowMinimum", 0f);
                Assert.That(Dimmed(raised, Capture(1.5f)), Is.GreaterThan(8));
                Tune("EliteOpenHatGlowMinimum", 200f);
                var capped = Capture(1.5f);
                Assert.That(Dimmed(raised, capped) + Dimmed(capped, raised), Is.Zero,
                    "A minimum above this role's peak must hold it steady.");
            }
            finally
            {
                Shader.SetGlobalFloat(phaseId, savedPhase);
                Shader.SetGlobalVector(GAINS, savedGains);
                Shader.SetGlobalVector(SHADOW_GAINS, savedShadowGains);
            }
        }

        [UnityTest]
        public IEnumerator ActualEliteAccentModelsRenderAndCaptureAtTenLanePreviewScale()
        {
            yield return BuildElitePreview(false, 10);
            var themeNoteType = Production("YARG.Themes.ThemeNoteType");
            var noteGroupType = Production("YARG.Gameplay.Visuals.NoteGroup");
            var fakeNoteType = Production("YARG.Settings.Preview.FakeNote");
            var cases = new[]
            {
                (Name: "normal-regular", Type: "Normal", StarPower: false),
                (Name: "normal-starpower", Type: "Normal", StarPower: true),
                (Name: "accent-regular", Type: "CymbalAccent", StarPower: false),
                (Name: "accent-starpower", Type: "CymbalAccent", StarPower: true),
                (Name: "ghost-regular", Type: "CymbalGhost", StarPower: false),
                (Name: "ghost-starpower", Type: "CymbalGhost", StarPower: true),
                (Name: "ClosedHiHatGhost-regular", Type: "ClosedHiHatGhost", StarPower: false),
                (Name: "ClosedHiHatGhost-starpower", Type: "ClosedHiHatGhost", StarPower: true),
                (Name: "ClosedHiHat-regular", Type: "ClosedHiHat", StarPower: false),
                (Name: "ClosedHiHat-starpower", Type: "ClosedHiHat", StarPower: true),
                (Name: "ClosedHiHatAccent-regular", Type: "ClosedHiHatAccent", StarPower: false),
                (Name: "ClosedHiHatAccent-starpower", Type: "ClosedHiHatAccent", StarPower: true),
                (Name: "OpenHiHatGhost-regular", Type: "OpenHiHatGhost", StarPower: false),
                (Name: "OpenHiHatGhost-starpower", Type: "OpenHiHatGhost", StarPower: true),
                (Name: "OpenHiHat-regular", Type: "OpenHiHat", StarPower: false),
                (Name: "OpenHiHat-starpower", Type: "OpenHiHat", StarPower: true),
                (Name: "OpenHiHatAccent-regular", Type: "OpenHiHatAccent", StarPower: false),
                (Name: "OpenHiHatAccent-starpower", Type: "OpenHiHatAccent", StarPower: true),
            };
            foreach (var testCase in cases)
            {
                var noteType = Enum.Parse(themeNoteType, testCase.Type);
                var pool = Field(_player, "_notePool");
                Call(pool, "ReturnAllObjects");
                Call(_builder, "SpotlightNoteType", noteType, (object)testCase.StarPower);
                Call(_player, "Advance", 0.35d);

                var spawned = (IList)pool.GetType().GetProperty("AllSpawned").GetValue(pool);
                Assert.That(spawned.Count, Is.GreaterThan(0), $"{testCase.Name}: Advance must spawn a real preview note.");
                var note = (Component)spawned[spawned.Count - 1];
                Assert.That(fakeNoteType.IsInstanceOfType(note), Is.True);
                Assert.That(note.gameObject.activeInHierarchy, Is.True);
                var noteRef = Get(note, "NoteRef");
                noteRef.GetType().GetField("Time").SetValue(noteRef,
                    Convert.ToDouble(Get(_player, "PreviewTime")) + 0.2d);
                Call(note, "RefreshPosition");
                Assert.That(Get(noteRef, "NoteType"), Is.EqualTo(noteType),
                    $"{testCase.Name}: the spotlight request must reach the spawned FakeNote.");
                var activeRenderers = note.GetComponentsInChildren<Renderer>(true)
                    .Where(renderer => renderer.enabled && renderer.gameObject.activeInHierarchy).ToArray();
                Assert.That(activeRenderers, Is.Not.Empty, $"{testCase.Name}: selected authored group must render.");

                var groups = note.GetComponentsInChildren(noteGroupType, true).Cast<Component>().ToArray();
                var activeGroups = groups.Where(group => group.gameObject.activeInHierarchy).ToArray();
                Assert.That(activeGroups.Length, Is.EqualTo(1), $"{testCase.Name}: no legacy fallback group may remain active.");
                var activeGroup = activeGroups.Single();
                var themeNote = (Component)Field(activeGroup, "_themeNote");
                Assert.That(themeNote, Is.Not.Null, $"{testCase.Name}: active group must retain its authored ThemeNote bindings.");
                if (testCase.Type == "CymbalAccent")
                {
                    var forceStarPower = (bool?)Get(noteRef, "ForceStarPower");
                    var useStarPower = forceStarPower ?? (bool)Get(_player, "ForceStarPowerNotes");
                    var expectedGroup = (Component)note.GetType()
                        .GetMethod("FindNoteGroup", INSTANCE)
                        .Invoke(note, new[] { noteType, (object)useStarPower });
                    Assert.That(activeGroup, Is.SameAs(expectedGroup),
                        $"{testCase.Name}: the active group must match production FindNoteGroup resolution, including authored star-power fallback.");
                    Assert.That(Get(themeNote, "NoteType").ToString(), Is.EqualTo("CymbalAccent"),
                        $"{testCase.Name}: the spotlight must select authored CymbalAccent, not legacy Cymbal fallback.");
                    var noteGroups = (System.Collections.IEnumerable)Field(note, "_noteGroups");
                    object activePair = null;
                    foreach (var pair in noteGroups)
                    {
                        if (ReferenceEquals(pair.GetType().GetField("Group", INSTANCE).GetValue(pair), activeGroup))
                        {
                            activePair = pair;
                            break;
                        }
                    }
                    Assert.That(activePair, Is.Not.Null,
                        $"{testCase.Name}: the active group must come from the production group table.");
                    Assert.That((bool)Get(themeNote, "StarPowerVariant"),
                        Is.EqualTo((bool)activePair.GetType().GetField("StarPower", INSTANCE).GetValue(activePair)),
                        $"{testCase.Name}: authored variant metadata must match the selected group entry (fallback to regular is expected when no SP variant is authored).");
                    Assert.That(((IEnumerable)Get(themeNote, "ColoredMaterials")).Cast<object>().Any(), Is.True,
                        "Accent color bindings must exist at runtime.");
                    Assert.That(((IEnumerable)Get(themeNote, "ColoredMetalMaterials")).Cast<object>().Any(), Is.True,
                        "Accent metal-color bindings must exist at runtime.");
                }

                var bounds = activeRenderers.Select(renderer => renderer.bounds).Aggregate(BoundsUnion);
                Assert.That(bounds.size.x, Is.GreaterThan(0.01f), $"{testCase.Name}: model bounds must be non-empty.");
                Assert.That(bounds.size.y, Is.GreaterThan(0.01f), $"{testCase.Name}: model bounds must be non-empty.");
                var camera = _world.GetComponentInChildren<Camera>(true);
                Assert.That(camera, Is.Not.Null, "The actual preview prefab must provide its known camera.");
                if (_captureTarget == null)
                {
                    _captureTarget = (RenderTexture)CallStatic(Production("YARG.Helpers.CameraPreviewTexture"),
                        "CreateOwnedPreviewTexture", 1024, 1024, "Elite cymbal accent runtime capture");
                }
                // Rebind before every case: the owned target must reach HighwayCameraRendering through its
                // preview-target API. Assigning camera.targetTexture directly leaves the highway renderer's
                // render-graph resources screen-sized, so the CalcFadeAlphaMask pass aborts the camera render
                // with a fragment-dimension mismatch and the capture stays fully transparent.
                CallStatic(Production("YARG.Helpers.CameraPreviewTexture"), "SetOwnedPreviewTargets",
                    _world.transform, _captureTarget);
                Assert.That(_captureTarget.IsCreated(), Is.True,
                    "The owned HDR preview texture must be allocated before capture.");
                Assert.That(camera.targetTexture, Is.SameAs(_captureTarget),
                    $"{testCase.Name}: preview camera must render into the owned HDR texture.");
                camera.aspect = 1f;
                camera.pixelRect = new Rect(0, 0, _captureTarget.width, _captureTarget.height);
                var viewport = camera.WorldToViewportPoint(bounds.center);
                Assert.That(viewport.z, Is.GreaterThan(camera.nearClipPlane), $"{testCase.Name}: model center is in front of preview camera.");
                foreach (float x in new[] { bounds.min.x, bounds.max.x })
                foreach (float y in new[] { bounds.min.y, bounds.max.y })
                foreach (float z in new[] { bounds.min.z, bounds.max.z })
                {
                    var corner = camera.WorldToViewportPoint(new Vector3(x, y, z));
                    Assert.That(corner.z, Is.InRange(camera.nearClipPlane, camera.farClipPlane),
                        $"{testCase.Name}: whole model bounds must fit camera depth.");
                    Assert.That(corner.x, Is.InRange(0f, 1f), $"{testCase.Name}: whole model bounds must fit camera width.");
                    Assert.That(corner.y, Is.InRange(0f, 1f), $"{testCase.Name}: whole model bounds must fit camera height.");
                }

                foreach (var renderer in activeRenderers)
                foreach (var material in renderer.sharedMaterials)
                {
                    Assert.That(material, Is.Not.Null, $"{testCase.Name}: {renderer.name} has a null runtime material slot.");
                    Assert.That(material.shader == null || !material.shader.name.Contains("LegacyLit"), Is.True,
                        $"{testCase.Name}: {renderer.name} slot {material.name} unexpectedly uses LegacyLit.");
                }

                yield return WaitForRenderedFrame();
                var pixels = ReadFrame(_captureTarget);
                AssertNonEmptyCapture(pixels, testCase.Name);
                var path = $"/tmp/yarg-elite-cymbal-accent-{testCase.Name}.png";
                WriteFramePng(pixels, _captureTarget.width, _captureTarget.height, path);
                Debug.Log($"[Elite cymbal accent runtime capture] case={testCase.Name}; image={path}; " +
                    $"camera={camera.name}; viewportCenter={viewport}; worldBoundsCenter={bounds.center}; " +
                    $"worldBoundsSize={bounds.size}; activeGroup={activeGroup.name}; themeNote={Get(themeNote, "NoteType")}; " +
                    $"starPower={Get(themeNote, "StarPowerVariant")}; colorBindings={DescribeBindings(Get(themeNote, "ColoredMaterials"))}; " +
                    $"metalBindings={DescribeBindings(Get(themeNote, "ColoredMetalMaterials"))}; materials={DescribeRuntimeMaterials(activeRenderers)}");
            }
            yield return null;
        }

        private static string DescribeBindings(object bindings)
        {
            return string.Join(" | ", ((IEnumerable)bindings).Cast<object>().Select(binding =>
            {
                var renderer = (Renderer)Field(binding, "Mesh");
                int index = (int)Field(binding, "MaterialIndex");
                var material = renderer.materials[index];
                return $"{renderer.name}[{index}]={material.name}:{material.shader?.name}:color={material.color}:" +
                    $"emissionMultiplier={Field(binding, "EmissionMultiplier")}:emissionAddition={Field(binding, "EmissionAddition")}";
            }));
        }

        private static string DescribeRuntimeMaterials(System.Collections.Generic.IEnumerable<Renderer> renderers)
        {
            return string.Join(" | ", renderers.SelectMany(renderer => renderer.materials).Select(material =>
                $"{material.name}:{material.shader?.name}:color={material.color}:metallic=" +
                (material.HasProperty("_Metallic") ? material.GetFloat("_Metallic").ToString("R") : "<not-supported>")));
        }

        private static Bounds BoundsUnion(Bounds left, Bounds right)
        {
            left.Encapsulate(right);
            return left;
        }

        private static Color32[] ReadFrame(RenderTexture source)
        {
            var previous = RenderTexture.active;
            var displayTarget = RenderTexture.GetTemporary(source.width, source.height, 0,
                RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var staging = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false, true);
            try
            {
                // Sample the HDR source through a normal GPU blit into an sRGB display target.
                // This follows the same linear-to-display transfer used by the RawImage shader,
                // instead of quantizing half-float linear values directly into 8-bit channels.
                Graphics.Blit(source, displayTarget);
                RenderTexture.active = displayTarget;
                staging.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
                staging.Apply(false, false);
                return staging.GetPixels32();
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(displayTarget);
                UnityEngine.Object.Destroy(staging);
            }
        }

        private static void AssertNonEmptyCapture(Color32[] pixels, string label)
        {
            int opaque = pixels.Count(pixel => pixel.a > 8);
            Assert.That(opaque, Is.GreaterThan(0),
                $"{label}: capture must contain non-transparent pixels; a fully transparent image means " +
                "the camera render never reached the owned preview texture.");
            int rendered = pixels.Count(pixel => pixel.a > 8 && (pixel.r > 10 || pixel.g > 10 || pixel.b > 10));
            Assert.That(rendered, Is.GreaterThan(60),
                $"{label}: preview image must contain rendered pixels (count={rendered}).");
        }

        private static void WriteFramePng(Color32[] pixels, int width, int height, string path)
        {
            var capture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            try
            {
                capture.SetPixels32(pixels);
                capture.Apply(false, false);
                File.WriteAllBytes(path, capture.EncodeToPNG());
                Debug.Log($"[Elite cymbal accent runtime capture] wrote {path} ({width}x{height}, sRGB display values)");
            }
            finally
            {
                UnityEngine.Object.Destroy(capture);
            }
        }

        private static EliteDrumsLayoutPreset TenLaneLayout()
        {
            var layout = (EliteDrumsLayoutPreset)EliteDrumsLayoutPreset.Full.CopyWithNewName("Cymbal accent render ten lane");
            layout.Slots[8] = EliteDrumsLayoutSlot.Exclusive(EliteDrumsLayoutSlotKind.Kick1);
            layout.Slots[9] = EliteDrumsLayoutSlot.Exclusive(EliteDrumsLayoutSlotKind.Kick2);
            return layout;
        }
    }
}
