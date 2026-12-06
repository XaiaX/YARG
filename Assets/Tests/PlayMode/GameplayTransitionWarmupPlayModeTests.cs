using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using YARG.Core.Game;
using Object = UnityEngine.Object;

namespace YARG.Tests.PlayMode
{
    public sealed class GameplayTransitionWarmupPlayModeTests : EliteFlamRuntimeTestBase
    {
        private static object TweenCall(string name, params object[] args) =>
            Production("DG.Tweening.TweenExtensions").GetMethods().Single(m => m.Name == name &&
                m.GetParameters().Length == args.Length).Invoke(null, args);

        [Test]
        public void WarmScoopMatchesColdCameraMotion()
        {
            var warmCamera = new GameObject("Prepared camera", typeof(Camera));
            var coldCamera = new GameObject("Reference camera", typeof(Camera));
            try
            {
                var type = Production("YARG.Gameplay.Visuals.CameraPositioner");
                object Initialize(GameObject owner, bool warm)
                {
                    var positioner = owner.AddComponent(type);
                    owner.transform.localRotation = Quaternion.Euler(CameraPreset.Default.Rotation, 0f, 0f);
                    type.GetField("_preset", INSTANCE).SetValue(positioner, CameraPreset.Default);
                    type.GetMethod("InitializeSequences", INSTANCE).Invoke(positioner, null);
                    var sequence = type.GetField("_scoop", INSTANCE).GetValue(positioner);
                    var resting = owner.transform.localRotation;
                    if (warm)
                    {
                        type.GetMethod("PrepareScoop", INSTANCE).Invoke(positioner, null);
                        Assert.That(TweenCall("IsPlaying", sequence), Is.False);
                        Assert.That(TweenCall("Elapsed", sequence, true), Is.Zero);
                        Assert.That(Quaternion.Angle(owner.transform.localRotation, resting), Is.LessThan(.01f));
                    }
                    type.GetMethod("Scoop").Invoke(positioner, null);
                    return sequence;
                }

                var prepared = Initialize(warmCamera, true);
                var reference = Initialize(coldCamera, false);
                var start = coldCamera.transform.localRotation;
                foreach (var fraction in new[] { .25f, .5f, .75f, 1f })
                {
                    TweenCall("Goto", prepared, (float) TweenCall("Duration", prepared, true) * fraction, false);
                    TweenCall("Goto", reference, (float) TweenCall("Duration", reference, true) * fraction, false);
                    Assert.That(Quaternion.Angle(warmCamera.transform.localRotation,
                        coldCamera.transform.localRotation), Is.LessThan(.05f));
                    if (fraction == .25f)
                        Assert.That(Quaternion.Angle(warmCamera.transform.localRotation, start), Is.GreaterThan(.8f));
                }
            }
            finally
            {
                Object.DestroyImmediate(warmCamera);
                Object.DestroyImmediate(coldCamera);
            }
        }

        [UnityTest]
        public IEnumerator FailMeterGlowRestoresItsEmptyFillAfterWarmup()
        {
            var type = Production("YARG.Gameplay.HUD.FailMeter");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Gameplay/HUD/FailMeter.prefab");
            var host = new GameObject("Fail meter test");
            host.SetActive(false);
            var meter = Object.Instantiate(prefab, host.transform);
            try
            {
                // The HUD drag handler destroys its owner outside the gameplay scene.
                Object.DestroyImmediate(meter.GetComponent(Production("YARG.Gameplay.GameplayBehaviour")));
                host.SetActive(true);
                var component = meter.GetComponentInChildren(type, true);
                var image = type.GetField("_meterSpGlow", INSTANCE).GetValue(component);
                var fill = image.GetType().GetProperty("fillAmount");
                var warm = type.GetMethod("WarmStarPowerGlow", INSTANCE);
                Assert.That((float) fill.GetValue(image), Is.Zero);

                var operation = warm.Invoke(component, null);
                Assert.That((float) fill.GetValue(image), Is.GreaterThan(0f));
                var awaiter = operation.GetType().GetMethod("GetAwaiter").Invoke(operation, null);
                var completed = awaiter.GetType().GetProperty("IsCompleted");
                var deadline = Time.realtimeSinceStartup + 5f;
                while (!(bool) completed.GetValue(awaiter) && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }
                Assert.That(completed.GetValue(awaiter), Is.True, "The loading warmup must finish.");
                awaiter.GetType().GetMethod("GetResult").Invoke(awaiter, null);
                Assert.That((float) fill.GetValue(image), Is.Zero);

                fill.SetValue(image, 0.75f);
                warm.Invoke(component, null);
                yield return null;
                Assert.That((float) fill.GetValue(image), Is.EqualTo(0.75f));
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [UnityTest]
        public IEnumerator PreparedAwardsDisplayOnlyOnRequestAndUseFinalStars()
        {
            var type = Production("YARG.Gameplay.HUD.TextNotifications");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Gameplay/HUD/TrackView.prefab");
            var hud = Object.Instantiate(prefab.GetComponentInChildren(type, true).gameObject);
            try
            {
                var notices = hud.GetComponent(type);
                var label = type.GetField("_text", INSTANCE).GetValue(notices);
                string Text() => (string) label.GetType().GetProperty("text").GetValue(label);
                var localize = Production("YARG.Localization.Localize").GetMethod("Key", new[] { typeof(string) });
                string Expected(string key) => (string) localize.Invoke(null, new[] { "Gameplay.Notifications." + key });
                type.GetMethod("PrepareSongMessages", INSTANCE).Invoke(notices, null);
                Assert.That(Text(), Is.Empty);
                type.GetMethod("ShowHotStart").Invoke(notices, null);
                yield return null;
                Assert.That(Text(), Is.EqualTo(Expected("HotStart")));
                type.GetMethod("ForceReset").Invoke(notices, null);
                type.GetMethod("ShowFullCombo").Invoke(notices, null);
                yield return null;
                Assert.That(Text(), Is.EqualTo(Expected("FullCombo")));

                float stars = 4;
                type.GetMethod("ShowSongFinish").Invoke(notices, new object[] { (Func<float>) (() => stars) });
                stars = 6;
                Assert.That(Text(), Is.EqualTo(Expected("FullCombo")));
                TweenCall("Complete", type.GetField("_activeAnimation", INSTANCE).GetValue(notices));
                for (int i = 0; i < 8 && Text() != Expected("CrushedIt"); i++) yield return null;
                Assert.That(Text(), Is.EqualTo(Expected("CrushedIt")));
            }
            finally
            {
                Object.DestroyImmediate(hud);
            }
        }
    }
}
