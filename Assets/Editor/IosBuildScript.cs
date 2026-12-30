using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Playcards4all.Editor
{
    public static class IosBuildScript
    {
        private const string SwiftPluginPath = "Assets/Plugins/iOS/PlaycardsLocalNetwork.swift";
        private const string DefaultOutputPath = "Builds/iOS";

        [MenuItem("Cards 4 All/Build iOS Xcode Project")]
        public static void BuildIosXcodeProject()
        {
            EnsureSwiftPluginConfigured();

            string[] scenes = EditorBuildSettings.scenes
                .Where(s => s.enabled && !string.IsNullOrEmpty(s.path))
                .Select(s => s.path)
                .ToArray();

            if (scenes.Length == 0)
            {
                scenes = new[] { "Assets/Scenes/SampleScene.unity" };
            }

            Directory.CreateDirectory(DefaultOutputPath);

            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = DefaultOutputPath,
                target = BuildTarget.iOS,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;

            Debug.Log($"[IosBuildScript] Result: {summary.result}, Output: {summary.outputPath}, Errors: {summary.totalErrors}, Warnings: {summary.totalWarnings}, Duration: {summary.totalTime}");

            if (summary.result != BuildResult.Succeeded)
            {
                if (Application.isBatchMode)
                {
                    EditorApplication.Exit(1);
                }
                else
                {
                    throw new InvalidOperationException($"iOS build failed with result: {summary.result}");
                }
            }
        }

        private static void EnsureSwiftPluginConfigured()
        {
            var importer = AssetImporter.GetAtPath(SwiftPluginPath) as PluginImporter;
            if (importer == null)
            {
                Debug.LogWarning($"[IosBuildScript] PluginImporter not found at {SwiftPluginPath}");
                return;
            }

            bool changed = false;
            if (importer.GetCompatibleWithAnyPlatform())
            {
                importer.SetCompatibleWithAnyPlatform(false);
                changed = true;
            }

            if (importer.GetCompatibleWithEditor())
            {
                importer.SetCompatibleWithEditor(false);
                changed = true;
            }

            if (!importer.GetCompatibleWithPlatform(BuildTarget.iOS))
            {
                importer.SetCompatibleWithPlatform(BuildTarget.iOS, true);
                changed = true;
            }

            if (changed)
            {
                importer.SaveAndReimport();
                Debug.Log($"[IosBuildScript] Updated iOS plugin importer settings for {SwiftPluginPath}");
            }
        }
    }
}
