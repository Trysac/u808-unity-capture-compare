using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace Trysac.UnityCaptureCompare.Editor
{
    /// <summary>
    /// Renders saved scenes in edit mode. The game loop never runs, so animators, physics and scripts stay in the saved pose
    /// unless the game changes them through <see cref="ICaptureState"/>. Scenes are changed in memory only and never saved.
    /// </summary>
    public sealed class EditorCaptureBackend : ICaptureBackend, IDisposable
    {
        private const double ReadyTimeoutSeconds = 300;
        private readonly bool _overlayUi;
        private readonly SceneSetup[] _openScenes;
        private readonly int _quality;
        private readonly bool _asyncShaders;
        private readonly bool _streaming;
        private CaptureSettings _settings;
        private bool _uiToolkit;

        /// <summary>Creates the backend and remembers the editor state that it changes.</summary>
        /// <param name="overlayUi">Whether screen space overlay canvases are drawn over the image.</param>
        /// <exception cref="CaptureException">An open scene has unsaved changes.</exception>
        public EditorCaptureBackend(bool overlayUi)
        {
            for (var i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
            {
                if (UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).isDirty)
                {
                    throw new CaptureException("unsaved-scene", "save or discard the open scene before capturing");
                }
            }

            _overlayUi = overlayUi;
            _openScenes = EditorSceneManager.GetSceneManagerSetup();
            _quality = QualitySettings.GetQualityLevel();
            _asyncShaders = ShaderUtil.allowAsyncCompilation;
            _streaming = Texture.streamingTextureForceLoadAll;
        }

        /// <inheritdoc/>
        public bool IncludesOverlayUi => _overlayUi && !_uiToolkit;

        /// <inheritdoc/>
        public CameraPosition Position { get; private set; }

        /// <inheritdoc/>
        public void Prepare(CaptureSettings settings)
        {
            var level = Array.IndexOf(QualitySettings.names, settings.Profile);
            if (level < 0)
            {
                throw new CaptureException("unknown-profile", "no quality level has the name of the profile");
            }

            if (settings.Width > SystemInfo.maxTextureSize || settings.Height > SystemInfo.maxTextureSize)
            {
                throw new CaptureException("usage", "the resolution is larger than the graphics device allows");
            }

            _settings = settings;
            QualitySettings.SetQualityLevel(level, true);
            ShaderUtil.allowAsyncCompilation = false;
            Texture.streamingTextureForceLoadAll = true;
        }

        /// <inheritdoc/>
        public void Load(string scene, string camera)
        {
            EditorSceneManager.OpenScene(FindScene(scene), OpenSceneMode.Single);
            UnityEngine.Random.InitState(Seed(_settings.Seed));
            FindCamera(camera);
        }

        /// <inheritdoc/>
        public void WaitForReady()
        {
            var clock = Stopwatch.StartNew();
            while (ShaderUtil.anythingCompiling || EditorApplication.isUpdating || Texture.streamingTextureLoadingCount > 0)
            {
                if (clock.Elapsed.TotalSeconds > ReadyTimeoutSeconds)
                {
                    throw new CaptureException("not-ready", "assets or shaders were not ready in time");
                }

                Thread.Sleep(20);
            }
        }

        /// <inheritdoc/>
        public IReadOnlyList<string> Freeze()
        {
            var declared = new SortedSet<string>(StringComparer.Ordinal);
            uint index = 0;
            foreach (var system in All<ParticleSystem>().OrderBy(PathOf, StringComparer.Ordinal))
            {
                system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                system.useAutoRandomSeed = false;
                system.randomSeed = unchecked((uint)Seed(_settings.Seed)) + ++index;
                system.Simulate((float)_settings.FixedTimeSeconds, false, true, true);
            }

            foreach (var behaviour in All<MonoBehaviour>().Where(b => b != null && b.enabled))
            {
                switch (behaviour.GetType().Name)
                {
                    case "UniversalAdditionalCameraData":
                        TurnOffTemporal(behaviour, "antialiasing", "TemporalAntiAliasing", declared);
                        break;
                    case "HDAdditionalCameraData":
                        TurnOffTemporal(behaviour, "antialiasing", "TemporalAntialiasing", declared);
                        declared.Add("auto-exposure");
                        break;
                    case "PostProcessLayer":
                        TurnOffTemporal(behaviour, "antialiasingMode", "TemporalAntialiasing", declared);
                        declared.Add("auto-exposure");
                        break;
                }
            }

            if (UsesShaderTime())
            {
                declared.Add("shader-time");
            }

            return declared.ToList();
        }

        /// <inheritdoc/>
        public PngImage Render(string scene, string camera)
        {
            var cam = FindCamera(camera);
            _uiToolkit = All<UIDocument>().Any(d => d.isActiveAndEnabled);
            var canvases = _overlayUi
                ? All<Canvas>().Where(c => c.isActiveAndEnabled && c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay).ToList()
                : new List<Canvas>();
            var mask = cam.cullingMask;
            var target = cam.targetTexture;
            var active = RenderTexture.active;
            var texture = RenderTexture.GetTemporary(new RenderTextureDescriptor(_settings.Width, _settings.Height, RenderTextureFormat.ARGB32, 24)
            {
                sRGB = QualitySettings.activeColorSpace == ColorSpace.Linear,
                msaaSamples = Math.Max(1, QualitySettings.antiAliasing),
            });
            var pixels = new Texture2D(_settings.Width, _settings.Height, TextureFormat.RGBA32, false);
            try
            {
                cam.targetTexture = texture;
                foreach (var canvas in canvases)
                {
                    // An overlay canvas is drawn by the screen, not by a camera, so it is attached to this camera for one frame.
                    canvas.renderMode = RenderMode.ScreenSpaceCamera;
                    canvas.worldCamera = cam;
                    canvas.planeDistance = cam.nearClipPlane * 1.01f;
                    cam.cullingMask |= LayersOf(canvas);
                }

                Canvas.ForceUpdateCanvases();
                cam.Render(); // The first frame uploads meshes, textures and shader variants.
                WaitForReady();
                cam.Render();
                RenderTexture.active = texture;
                pixels.ReadPixels(new Rect(0, 0, _settings.Width, _settings.Height), 0, 0, false);
                var at = cam.transform.position;
                Position = new CameraPosition(at.x, at.y, at.z);
                return new PngImage(_settings.Width, _settings.Height, TopFirst(pixels.GetRawTextureData(), _settings.Width * 4, _settings.Height));
            }
            finally
            {
                foreach (var canvas in canvases)
                {
                    canvas.worldCamera = null;
                    canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                }

                cam.cullingMask = mask;
                cam.targetTexture = target;
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(texture);
                UnityEngine.Object.DestroyImmediate(pixels);
            }
        }

        /// <summary>Restores the quality level, the editor flags and the scenes that were open.</summary>
        public void Dispose()
        {
            QualitySettings.SetQualityLevel(_quality, true);
            ShaderUtil.allowAsyncCompilation = _asyncShaders;
            Texture.streamingTextureForceLoadAll = _streaming;
            if (_openScenes.Length > 0 && _openScenes.All(s => !string.IsNullOrEmpty(s.path)))
            {
                EditorSceneManager.RestoreSceneManagerSetup(_openScenes);
            }
            else
            {
                EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            }
        }

        /// <summary>Turns the seed of the request into an engine seed; text gives the same number on every machine.</summary>
        /// <param name="seed">An integer or any text.</param>
        /// <returns>The engine seed.</returns>
        internal static int Seed(string seed)
        {
            if (int.TryParse(seed, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out var number))
            {
                return number;
            }

            var hash = 2166136261u;
            foreach (var c in seed)
            {
                hash = unchecked((hash ^ c) * 16777619u);
            }

            return unchecked((int)hash);
        }

        private static string FindScene(string name)
        {
            var found = AssetDatabase.FindAssets("t:Scene").Select(AssetDatabase.GUIDToAssetPath).Distinct()
                .Where(p => p == name || System.IO.Path.GetFileNameWithoutExtension(p) == name).ToList();
            if (found.Count != 1)
            {
                throw new CaptureException("unknown-scene", found.Count == 0 ? "no scene has that name" : "more than one scene has that name; use its path");
            }

            return found[0];
        }

        private static Camera FindCamera(string name)
        {
            // Looked up again before the frame: the game state may have replaced the camera.
            var found = All<Camera>().Where(c => c.name == name).ToList();
            if (found.Count != 1)
            {
                throw new CaptureException("unknown-camera", found.Count == 0 ? "the scene has no camera with that name" : "more than one camera has that name");
            }

            return found[0];
        }

        private static T[] All<T>()
            where T : UnityEngine.Object =>
            UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        private static string PathOf(Component c)
        {
            var path = string.Empty;
            for (var t = c.transform; t != null; t = t.parent)
            {
                path = t.GetSiblingIndex().ToString("D6", System.Globalization.CultureInfo.InvariantCulture) + t.name + "/" + path;
            }

            return path;
        }

        private static int LayersOf(Canvas canvas) =>
            canvas.GetComponentsInChildren<CanvasRenderer>(false).Aggregate(1 << canvas.gameObject.layer, (mask, r) => mask | (1 << r.gameObject.layer));

        private static void TurnOffTemporal(MonoBehaviour data, string member, string temporal, ISet<string> declared)
        {
            // By name, so that the package compiles without any render pipeline installed.
            var type = data.GetType();
            var property = type.GetProperty(member);
            var field = type.GetField(member);
            var value = property != null ? property.GetValue(data) : field?.GetValue(data);
            if (value == null || value.ToString() != temporal)
            {
                return;
            }

            var none = Enum.GetNames(value.GetType()).FirstOrDefault(n => n == "None");
            if (none == null)
            {
                declared.Add("temporal-aa");
                return;
            }

            var off = Enum.Parse(value.GetType(), none);
            if (property != null)
            {
                property.SetValue(data, off);
            }
            else
            {
                field.SetValue(data, off);
            }
        }

        private static bool UsesShaderTime()
        {
            var shaders = All<Renderer>().Where(r => r.enabled && r.gameObject.activeInHierarchy)
                .SelectMany(r => r.sharedMaterials).Where(m => m != null).Select(m => m.shader).Distinct();
            foreach (var shader in shaders)
            {
                var path = AssetDatabase.GetAssetPath(shader);
                if (!path.StartsWith("Assets/", StringComparison.Ordinal) || !System.IO.File.Exists(path))
                {
                    continue;
                }

                var text = System.IO.File.ReadAllText(path);
                if (text.Contains("_Time") || text.Contains("_SinTime") || text.Contains("_CosTime") || text.Contains("TimeNode"))
                {
                    return true;
                }
            }

            return false;
        }

        private static byte[] TopFirst(byte[] bottomFirst, int stride, int height)
        {
            var result = new byte[stride * height];
            for (var y = 0; y < height; y++)
            {
                Buffer.BlockCopy(bottomFirst, (height - 1 - y) * stride, result, y * stride, stride);
            }

            return result;
        }
    }
}
