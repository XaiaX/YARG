using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using YARG.Core;
using YARG.Core.Chart;
using YARG.Core.Game;
using static YARG.Core.Chart.EliteDrumNote;

namespace YARG.Tests.PlayMode
{
    public sealed class DrumDiscoHighwayRenderPlayModeTests : EliteFlamRuntimeTestBase
    {
        private InitializedClassicPlayerFixture _classic;
        private GameObject _cameraObject;
        private Component _highway;
        private RenderTexture _target;

        [UnityTearDown]
        public IEnumerator DisposeClassicCapture() => DisposeCapture();

        [UnityTest, Timeout(120000)]
        public IEnumerator EliteDiscoAndLeftyFlipKeepStemAssignmentsThroughProductionHighway()
        {
            string directory = Environment.GetEnvironmentVariable("YARG_DRUM_STEM_CAPTURE_DIRECTORY");
            if (string.IsNullOrEmpty(directory)) directory = Path.Combine(Path.GetTempPath(), "yarg-disco-highway-validation");
            Directory.CreateDirectory(directory);
            var audit = new List<string> { "output\tlefty\tsource\tpad\tstem\tcolor\tmodel\tlaneX" };
            foreach (var (output, lefty) in new[] {
                (Instrument.FourLaneDrums, false), (Instrument.FourLaneDrums, true),
                (Instrument.ProDrums, false), (Instrument.ProDrums, true) })
            {
                var snare = Source(EliteDrumPad.Snare, 0);
                snare.AddChildNote(Source(EliteDrumPad.HiHat, 1));
                var chart = PreparedElitePlayerFixture.CreateChartWithPhrases(new[]
                {
                    new Phrase(PhraseType.EliteDrums_DiscoFlip, 0, 2, 0, 1920)
                }, snare);
                var resolved = new ResolvedDrumPlayback(output, DrumSourceFormat.Elite, Difficulty.Hard,
                    Difficulty.Hard, DrumExtraKickPolicy.Include, true,
                    ResolvedDrumPlayback.CategoryFor(output, DrumSourceFormat.Elite));
                LogAssert.Expect(LogType.Log, new Regex(@"\[ED-log\] Core converted Elite difficulties: Easy=0,Medium=0,Hard=2,Expert=0,ExpertPlus=0$"));
                var prepared = DrumPlaybackPreparer.Prepare(chart, resolved).Classic;
                Assert.That(prepared, Is.Not.Null);
                // Reuse the existing classic runtime fixture with actual prepared output, not fake preview notes.
                chart.GetDrumsTrack(output).AddDifficulty(Difficulty.Hard, prepared);
                var profile = new YargProfile
                {
                    GameMode = GameMode.FourLaneDrums, CurrentInstrument = output,
                    PreferredInstrument = output, CurrentDifficulty = Difficulty.Hard,
                    UseCymbalModels = true, LeftyFlip = lefty
                };
                _classic = new InitializedClassicPlayerFixture();
                yield return _classic.Initialize(chart, profile);
                var notes = ((IEnumerable<DrumNote>) _classic.Player.GetType().GetProperty("Notes", INSTANCE)
                    .GetValue(_classic.Player)).SelectMany(note => note.ChildNotes.Prepend(note)).ToArray();
                Assert.That(notes, Has.Length.EqualTo(2));
                var elements = new Dictionary<EliteDrumPad, Component>();
                foreach (var note in notes)
                {
                    Assert.That(note.ConversionOrigin, Is.Not.Null, "The selected runtime note must retain its authored source.");
                    var source = (EliteDrumPad) note.ConversionOrigin.Source.Pad;
                    int expected = source == EliteDrumPad.Snare
                        ? (int) (output == Instrument.FourLaneDrums ? FourLaneDrumPad.YellowDrum : FourLaneDrumPad.RedDrum)
                        : (int) (output == Instrument.FourLaneDrums ? FourLaneDrumPad.RedDrum : FourLaneDrumPad.YellowCymbal);
                    Assert.That(note.Pad, Is.EqualTo(expected), $"{output}: {source} must reach the correct gameplay lane.");
                    Assert.That(note.Stem, Is.EqualTo(source == EliteDrumPad.Snare ? DrumStem.Snare : DrumStem.Else));
                    _classic.Player.GetType().GetMethod("SpawnNote", INSTANCE).Invoke(_classic.Player, new object[] { note });
                    var pool = _classic.Player.GetType().GetField("NotePool", INSTANCE).GetValue(_classic.Player);
                    var element = (Component) pool.GetType().GetMethod("GetByKey").Invoke(pool, new object[] { note });
                    Assert.That(element, Is.Not.Null);
                    var models = element.GetComponentsInChildren(Production("YARG.Themes.ThemeNote"))
                        .Where(model => model.gameObject.activeInHierarchy).ToArray();
                    Assert.That(models, Has.Length.EqualTo(1));
                    string modelName = models[0].GetType().GetProperty("NoteType").GetValue(models[0]).ToString();
                    Assert.That(modelName, Is.EqualTo(output == Instrument.ProDrums && source == EliteDrumPad.HiHat
                        ? "Cymbal" : "Normal"));
                    var ordering = _classic.Player.GetType().GetMethod("GetHighwayOrderingInfo")
                        .Invoke(_classic.Player, new object[] { note.Pad });
                    int expectedColor = source == EliteDrumPad.Snare
                        ? output == Instrument.FourLaneDrums
                            ? (int)(lefty ? ColorProfile.FourLaneDrumsFret.BlueDrum : ColorProfile.FourLaneDrumsFret.YellowDrum)
                            : (int)(lefty ? ColorProfile.FourLaneDrumsFret.GreenDrum : ColorProfile.FourLaneDrumsFret.RedDrum)
                        : output == Instrument.FourLaneDrums
                            ? (int)(lefty ? ColorProfile.FourLaneDrumsFret.GreenDrum : ColorProfile.FourLaneDrumsFret.RedDrum)
                            : (int)(lefty ? ColorProfile.FourLaneDrumsFret.BlueCymbal : ColorProfile.FourLaneDrumsFret.YellowCymbal);
                    Assert.That(ordering.GetType().GetProperty("ColorIndex").GetValue(ordering), Is.EqualTo(expectedColor));
                    elements.Add(source, element);
                    audit.Add($"{output}\t{lefty}\t{source}\t{(FourLaneDrumPad)note.Pad}\t{note.Stem}\t{expectedColor}\t{modelName}\t{element.transform.localPosition.x:F6}");
                }
                if ((output == Instrument.FourLaneDrums) != lefty)
                    Assert.That(elements[EliteDrumPad.Snare].transform.localPosition.x,
                        Is.GreaterThan(elements[EliteDrumPad.HiHat].transform.localPosition.x));
                else
                    Assert.That(elements[EliteDrumPad.Snare].transform.localPosition.x,
                        Is.LessThan(elements[EliteDrumPad.HiHat].transform.localPosition.x));
                CreateProductionCamera();
                var renderers = elements.Values.SelectMany(element => element.GetComponentsInChildren<Renderer>())
                    .Where(renderer => renderer.enabled && renderer.gameObject.activeInHierarchy).ToArray();
                Assert.That(renderers, Is.Not.Empty);
                foreach (var renderer in renderers) renderer.enabled = false;
                yield return WaitForCameraFrames();
                var baseline = ReadFrame();
                foreach (var renderer in renderers) renderer.enabled = true;
                yield return WaitForCameraFrames();
                var visible = ReadFrame();
                Assert.That(visible.Count(pixel => pixel.a > 8 && (pixel.r > 10 || pixel.g > 10 || pixel.b > 10)),
                    Is.GreaterThan(60), "The production highway must render into the owned target.");
                int changed = visible.Where((pixel, index) =>
                    Math.Abs(pixel.r - baseline[index].r) + Math.Abs(pixel.g - baseline[index].g) +
                    Math.Abs(pixel.b - baseline[index].b) > 18).Count();
                Assert.That(changed, Is.GreaterThan(8), "The prepared notes themselves must contribute visible pixels.");
                var image = new Texture2D(_target.width, _target.height, TextureFormat.RGBA32, false, true);
                try
                {
                    image.SetPixels32(visible);
                    image.Apply(false, false);
                    File.WriteAllBytes(Path.Combine(directory, $"disco-{output}{(lefty ? "-lefty" : string.Empty)}-gameplay.png"), image.EncodeToPNG());
                }
                finally { UnityEngine.Object.Destroy(image); }
                audit.Add($"{output}\t{lefty}\tvisible-note-pixels\t{changed}\t1280x720\tHighwayCameraRendering\tdefault camera preset");
                yield return DisposeCapture();
            }
            File.WriteAllLines(Path.Combine(directory, "disco-highway-model-audit.tsv"), audit);
            LogAssert.NoUnexpectedReceived();
        }

        private static EliteDrumNote Source(EliteDrumPad pad, int ordinal) =>
            new EliteDrumNote(pad, DrumNoteType.Neutral, EliteDrumsHatState.Indifferent,
                EliteDrumsHatPedalType.Stomp, false, DrumNoteFlags.None, NoteFlags.None,
                EliteDrumsChannelFlag.None, .75, 720, false,
                new EliteDrumSourceDefinition($"disco-capture-{pad}", ordinal, (int)pad, 720, 0, .75));

        private void CreateProductionCamera()
        {
            // The production shader curves around world Y=100, matching GameManager player placement.
            _classic.Player.transform.position = new Vector3(0, 100, 0);
            var track = (Camera) Production("YARG.Gameplay.Player.TrackPlayer").GetProperty("TrackCamera").GetValue(_classic.Player);
            var preset = (CameraPreset) _classic.Session.GetType().GetProperty("CameraPreset").GetValue(_classic.Session);
            var positioner = _classic.Player.GetType().GetField("CameraPositioner", INSTANCE).GetValue(_classic.Player);
            var settings = Production("YARG.Settings.SettingsManager").GetProperty("Settings").GetValue(null);
            var animation = settings.GetType().GetProperty("EnableHighwayAnimation").GetValue(settings);
            var animationValue = animation.GetType().GetProperty("Value");
            bool savedAnimation = (bool) animationValue.GetValue(animation);
            var setAnimation = animation.GetType().GetMethod("SetValueWithoutNotify");
            setAnimation.Invoke(animation, new object[] { false });
            try { positioner.GetType().GetMethod("Initialize").Invoke(positioner, new object[] { preset }); }
            finally { setAnimation.Invoke(animation, new object[] { savedAnimation }); }
            _target = new RenderTexture(1280, 720, 24, RenderTextureFormat.DefaultHDR) { name = "Disco gameplay capture" };
            _target.Create();
            _cameraObject = new GameObject("Disco production highway camera");
            _cameraObject.SetActive(false);
            var camera = _cameraObject.AddComponent<Camera>();
            camera.transform.position = _classic.Player.transform.position + new Vector3(0, 0, -10);
            camera.orthographic = true;
            camera.orthographicSize = 64;
            camera.nearClipPlane = .1f;
            camera.farClipPlane = 500;
            camera.cullingMask = track.cullingMask;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            _cameraObject.AddComponent(Production("UnityEngine.Rendering.Universal.UniversalAdditionalCameraData"));
            _highway = _cameraObject.AddComponent(Production("YARG.Gameplay.Visuals.HighwayCameraRendering"));
            _highway.GetType().GetMethod("SetPreviewRenderTarget").Invoke(_highway, new object[] { _target });
            _highway.GetType().GetMethod("AddTrackPlayer").Invoke(_highway, new object[] { _classic.Player });
            _cameraObject.SetActive(true);
        }

        private IEnumerator WaitForCameraFrames()
        {
            int renders = 0;
            var expected = _cameraObject.GetComponent<Camera>();
            void Rendered(ScriptableRenderContext context, Camera camera) { if (camera == expected) renders++; }
            RenderPipelineManager.endCameraRendering += Rendered;
            try
            {
                double deadline = Time.realtimeSinceStartupAsDouble + 15;
                while (renders < 2 && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                Assert.That(renders, Is.GreaterThanOrEqualTo(2), "The production highway camera must render through URP.");
            }
            finally { RenderPipelineManager.endCameraRendering -= Rendered; }
        }

        private Color32[] ReadFrame()
        {
            var previous = RenderTexture.active;
            var display = RenderTexture.GetTemporary(_target.width, _target.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var pixels = new Texture2D(_target.width, _target.height, TextureFormat.RGBA32, false, true);
            try
            {
                Graphics.Blit(_target, display);
                RenderTexture.active = display;
                pixels.ReadPixels(new Rect(0, 0, _target.width, _target.height), 0, 0);
                pixels.Apply(false, false);
                return pixels.GetPixels32();
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(display);
                UnityEngine.Object.Destroy(pixels);
            }
        }

        private IEnumerator DisposeCapture()
        {
            if (_cameraObject != null)
            {
                _cameraObject.SetActive(false);
                if (_highway != null)
                    _highway.GetType().GetMethod("SetPreviewRenderTarget").Invoke(_highway, new object[] { null });
                UnityEngine.Object.Destroy(_cameraObject);
            }
            _cameraObject = null;
            _highway = null;
            if (_target != null) { _target.Release(); UnityEngine.Object.Destroy(_target); }
            _target = null;
            if (_classic != null) yield return _classic.Dispose();
            _classic = null;
        }
    }
}