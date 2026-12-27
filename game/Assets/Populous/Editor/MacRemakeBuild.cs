#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine.Rendering;

namespace PopulousRemake.Editor
{
    public static class MacRemakeBuild
    {
        public static void Build()
        {
            string[] args = Environment.GetCommandLineArgs();
            int outputArg = Array.IndexOf(args, "-macOutput");
            if (outputArg < 0 || outputArg + 1 >= args.Length)
                throw new ArgumentException("Pass -macOutput followed by a new .app path.");
            string output = Path.GetFullPath(args[outputArg + 1]);
            if (!output.EndsWith(".app", StringComparison.OrdinalIgnoreCase) ||
                Directory.Exists(output) || File.Exists(output))
                throw new IOException("Choose a new, unused .app path.");
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, BuildTarget.StandaloneOSX))
                throw new InvalidOperationException("Install Unity's macOS build support first.");

            int archArg = Array.IndexOf(args, "-macArchitecture");
            string arch = archArg >= 0 && archArg + 1 < args.Length ? args[archArg + 1] : "arm64";
            int targetArchitecture = arch switch
            {
                "x64" => 0,
                "arm64" => 1,
                "universal" => 2,
                _ => throw new ArgumentException("Architecture must be arm64, x64 or universal.")
            };
            var architectures = NamedBuildTarget.Standalone;
            int oldArchitecture = PlayerSettings.GetArchitecture(architectures);
            var oldBackend = PlayerSettings.GetScriptingBackend(architectures);
            bool oldDefaultGraphics = PlayerSettings.GetUseDefaultGraphicsAPIs(BuildTarget.StandaloneOSX);
            var oldGraphics = PlayerSettings.GetGraphicsAPIs(BuildTarget.StandaloneOSX);
            try
            {
                // Unity StandaloneOSX architecture 1 = Apple Silicon (arm64).
                PlayerSettings.SetArchitecture(architectures, targetArchitecture);
                PlayerSettings.SetScriptingBackend(architectures, ScriptingImplementation.Mono2x);
                PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneOSX, false);
                PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneOSX, new[] { GraphicsDeviceType.Metal });
                Directory.CreateDirectory(Path.GetDirectoryName(output));
                var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
                if (scenes.Length == 0) throw new InvalidOperationException("No enabled gameplay scenes.");
                var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = scenes,
                    locationPathName = output,
                    target = BuildTarget.StandaloneOSX,
                    options = BuildOptions.None
                });
                if (result.summary.result != BuildResult.Succeeded)
                    throw new InvalidOperationException("macOS build failed: " + result.summary.result);
            }
            finally
            {
                PlayerSettings.SetArchitecture(architectures, oldArchitecture);
                PlayerSettings.SetScriptingBackend(architectures, oldBackend);
                PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneOSX, oldGraphics);
                PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneOSX, oldDefaultGraphics);
            }
        }
    }
}
#endif
