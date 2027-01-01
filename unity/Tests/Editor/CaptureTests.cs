using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Trysac.UnityCaptureCompare.Editor.Tests
{
    /// <summary>Renders a small scene for real. Needs a graphics device.</summary>
    public sealed class CaptureTests
    {
        private const string Folder = "Assets/CaptureCompareTests";
        private const string Out = "Temp/capture-compare-tests";

        [SetUp]
        public void SetUp()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Assert.Ignore("needs a graphics device");
            }

            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            AssetDatabase.DeleteAsset(Folder);
            AssetDatabase.CreateFolder("Assets", "CaptureCompareTests");
            Build();
        }

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            AssetDatabase.DeleteAsset(Folder);
            if (Directory.Exists(Out))
            {
                Directory.Delete(Out, true);
            }
        }

        [Test]
        public void TenCapturesOfTheSameSceneAreEqual()
        {
            var first = Shot("a", "default");
            for (var i = 0; i < 9; i++)
            {
                var result = ImageComparer.Compare(first, Shot("b", "default"), CompareOptions.Defaults);
                Assert.That(result.Verdict, Is.EqualTo("pass"));
                Assert.That(result.Mean.Value, Is.EqualTo(0m));
            }
        }

        [TestCase("dim")]
        [TestCase("remove")]
        [TestCase("text")]
        public void AChangeIsSeen(string state)
        {
            var result = ImageComparer.Compare(Shot("a", "default"), Shot("b", state), CompareOptions.Defaults);
            Debug.Log($"{state}: percent {result.Percent.Value} region {result.Region.Value} mean {result.Mean.Value}");
            Assert.That(result.Verdict, Is.EqualTo("fail"));
        }

        [Test]
        public void OverlayUiIsInTheImageUnlessItIsTurnedOff()
        {
            var with = Shot("a", "default");
            var without = Shot("b", "text", false);
            Assert.That(ImageComparer.Compare(with, without, CompareOptions.Defaults).Verdict, Is.EqualTo("fail"));
            Assert.That(ImageComparer.Compare(Shot("a", "default", false), without, CompareOptions.Defaults).Mean.Value, Is.EqualTo(0m));
            StringAssert.Contains("\"ui_layer\":false", Meta("b", "text"));
            Shot("a", "default");
            StringAssert.Contains("\"ui_layer\":true", Meta("a", "default"));
        }

        [Test]
        public void ParticlesAreFrozenAndTheTopOfTheImageIsTheSky()
        {
            var image = Shot("a", "default");
            Assert.That(image.Pixels[2], Is.GreaterThan(image.Pixels[0]), "the first row must be the blue background");
            StringAssert.Contains("\"declared_dynamic\":[]", Meta("a", "default"));
        }

        [Test]
        public void TheSceneFileAndTheQualityLevelAreNotChanged()
        {
            var before = File.ReadAllBytes(Folder + "/Room.unity");
            var level = QualitySettings.GetQualityLevel();
            Shot("a", "remove");
            CollectionAssert.AreEqual(before, File.ReadAllBytes(Folder + "/Room.unity"));
            Assert.That(QualitySettings.GetQualityLevel(), Is.EqualTo(level));
        }

        [TestCase("Nowhere", "Main", "unknown-scene")]
        [TestCase("Room", "Nobody", "unknown-camera")]
        public void UnknownNamesAreRefused(string scene, string camera, string code)
        {
            var ex = Assert.Throws<CaptureException>(() => CaptureCommand.Capture(Request("a", "default", true, scene, camera), new States(), () => DateTimeOffset.UtcNow));
            Assert.That(ex.Code, Is.EqualTo(code));
        }

        [Test]
        public void TheCommandWritesImageAndRecord()
        {
            var list = Path.Combine("Temp", "capture-list.json");
            File.WriteAllText(list, Json("cmd", "dim", true, "Room", "Main"));
            var args = new[] { "-captureList", list, "-captureState", typeof(States).FullName };
            Assert.That(CaptureCommand.Execute(args, () => DateTimeOffset.UtcNow), Is.EqualTo(0));
            Assert.That(File.Exists(Out + "/cmd/Room__Main__dim.png"));
            StringAssert.Contains("\"position\":[0,1,-5]", Flat(Out + "/cmd/Room__Main__dim.capture.json"));
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("^usage: "));
            Assert.That(CaptureCommand.Execute(new[] { "-captureList", list }, () => DateTimeOffset.UtcNow), Is.EqualTo(2));
        }

        private static PngImage Shot(string folder, string state, bool ui = true)
        {
            var path = CaptureCommand.Capture(Request(folder, state, ui, "Room", "Main"), new States(), () => DateTimeOffset.UtcNow).Single();
            return PngCodec.Decode(File.ReadAllBytes(path));
        }

        private static string Meta(string folder, string state) =>
            Flat($"{Out}/{folder}/Room__Main__{state}.meta.json");

        private static string Flat(string path) => System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(path), "\\s", string.Empty);

        private static CaptureRequest Request(string folder, string state, bool ui, string scene, string camera) =>
            CaptureRequest.Parse(Json(folder, state, ui, scene, camera));

        private static string Json(string folder, string state, bool ui, string scene, string camera) =>
            "{\"out\":\"" + Out + "/" + folder + "\",\"machine\":\"test\",\"width\":640,\"height\":360,\"seed\":7,\"version\":\"1.0.0\",\"profile\":\""
            + QualitySettings.names[QualitySettings.names.Length - 1] + "\",\"fixed_time_seconds\":1.5,\"ui_layer\":" + (ui ? "true" : "false")
            + ",\"items\":[{\"scene\":\"" + scene + "\",\"camera\":\"" + camera + "\",\"state\":\"" + state + "\"}]}";

        private static void Build()
        {
            var camera = new GameObject("Main").AddComponent<Camera>();
            camera.transform.position = new Vector3(0, 1, -5);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.1f, 0.2f, 0.6f);
            var light = new GameObject("Sun").AddComponent<Light>();
            light.type = LightType.Directional;
            light.shadows = LightShadows.Soft;
            light.intensity = 0.7f; // A clipped white floor would hide a small change of the light.
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.15f, 0.15f, 0.15f);
            light.transform.rotation = Quaternion.Euler(50, -30, 0);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "Floor";
            var small = GameObject.CreatePrimitive(PrimitiveType.Cube);
            small.name = "Small";
            small.transform.localScale = Vector3.one * 0.2f;
            small.transform.position = new Vector3(1, 0.1f, 0);
            var particles = new GameObject("Dust").AddComponent<ParticleSystem>();
            particles.transform.position = new Vector3(-1.5f, 0, 1);
            particles.GetComponent<ParticleSystemRenderer>().sharedMaterial = AssetDatabase.GetBuiltinExtraResource<Material>("Default-ParticleSystem.mat");
            var canvas = new GameObject("Hud").AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var text = new GameObject("Score").AddComponent<Text>();
            text.transform.SetParent(canvas.transform, false);
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 32;
            text.text = "SCORE 100";
            text.rectTransform.sizeDelta = new Vector2(300, 60);
            EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(), Folder + "/Room.unity");
        }

        /// <summary>The states of the test scene.</summary>
        public sealed class States : ICaptureState
        {
            /// <inheritdoc/>
            public void Apply(string state)
            {
                switch (state)
                {
                    case "dim":
                        GameObject.Find("Sun").GetComponent<Light>().intensity *= 0.95f;
                        break;
                    case "remove":
                        UnityEngine.Object.DestroyImmediate(GameObject.Find("Small"));
                        break;
                    case "text":
                        GameObject.Find("Score").GetComponent<Text>().text = "SCORE 900";
                        break;
                }
            }
        }
    }
}
