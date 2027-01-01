using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Trysac.UnityCaptureCompare.Editor
{
    /// <summary>Batch mode entry point.</summary>
    public static class CaptureCommand
    {
        /// <summary>
        /// Call with <c>-executeMethod Trysac.UnityCaptureCompare.Editor.CaptureCommand.Run -captureList FILE</c>
        /// and, when the list uses states other than <c>default</c>, <c>-captureState FULL.TYPE.NAME</c>.
        /// Do not pass <c>-nographics</c>: nothing can be rendered without a graphics device.
        /// </summary>
        public static void Run()
        {
            var code = Execute(Environment.GetCommandLineArgs(), () => DateTimeOffset.UtcNow);
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(code);
            }
        }

        /// <summary>Runs with the given arguments.</summary>
        /// <param name="args">Command line; arguments of Unity itself are ignored.</param>
        /// <param name="clock">Time written in the records.</param>
        /// <returns>0 captured, 2 usage or configuration, 3 not measured because there is no graphics device.</returns>
        public static int Execute(string[] args, Func<DateTimeOffset> clock)
        {
            try
            {
                var file = Value(args, "-captureList") ?? throw new CaptureException("usage", "-captureList FILE is required");
                var request = CaptureRequest.Parse(File.ReadAllText(file));
                var state = State(Value(args, "-captureState"));
                foreach (var path in Capture(request, state, clock))
                {
                    Debug.Log("captured: " + path);
                }

                return 0;
            }
            catch (CaptureException ex)
            {
                Debug.LogError($"{ex.Code}: {ex.Message}");
                return ex.Code == "no-graphics" ? 3 : 2;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Debug.LogError("io-error: a file could not be read or written");
                return 2;
            }
        }

        /// <summary>Captures every item of a request under the project folder.</summary>
        /// <param name="request">What to capture.</param>
        /// <param name="state">Puts the game into each named state.</param>
        /// <param name="clock">Time written in the records.</param>
        /// <returns>Relative paths of the PNG files.</returns>
        /// <exception cref="CaptureException">The request cannot be captured.</exception>
        public static IReadOnlyList<string> Capture(CaptureRequest request, ICaptureState state, Func<DateTimeOffset> clock)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                throw new CaptureException("no-graphics", "Unity runs without a graphics device; remove -nographics");
            }

            var project = Path.GetDirectoryName(Application.dataPath);
            using (var backend = new EditorCaptureBackend(request.OverlayUi))
            {
                return new CaptureSession(backend, state, clock).Run(project, request.Folder, request.Items, request.Settings, request.Machine);
            }
        }

        private static ICaptureState State(string name)
        {
            if (name == null)
            {
                return new DefaultState();
            }

            var type = TypeCache.GetTypesDerivedFrom<ICaptureState>().FirstOrDefault(t => t.FullName == name && !t.IsAbstract);
            if (type == null || type.GetConstructor(Type.EmptyTypes) == null)
            {
                throw new CaptureException("usage", "-captureState must name a class with a public empty constructor that implements ICaptureState");
            }

            return (ICaptureState)Activator.CreateInstance(type);
        }

        private static string Value(string[] args, string name)
        {
            var at = Array.IndexOf(args, name);
            return at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
        }

        private sealed class DefaultState : ICaptureState
        {
            public void Apply(string state)
            {
                if (state != "default")
                {
                    throw new CaptureException("usage", "the list uses a state other than default; pass -captureState");
                }
            }
        }
    }
}
