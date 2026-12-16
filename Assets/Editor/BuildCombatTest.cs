using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Упрощённый билд для тестирования боевой системы:
/// только CombatTestScene, без LLM/диалогов/данжей.
///
/// Автоматически исключает Assets/StreamingAssets из сборки
/// (временно перемещает за пределы Assets на время BuildPlayer) —
/// иначе в билд попадут ~2.4GB модели LLM и нативные библиотеки LlamaLib.
/// LLM/диалоги в этом билде работать не будут.
/// </summary>
public static class BuildCombatTest
{
    private const string ScenePath = "Assets/Resources/Scenes/CombatTestScene.unity";
    private const string DefaultOutput = "Builds/CombatTest/CombatTest.exe";

    private static string StreamingAssetsPath => Path.Combine(Application.dataPath, "StreamingAssets");
    private static string ExcludedPath => Path.Combine(
        Directory.GetParent(Application.dataPath).FullName, "ExcludedFromBuild", "StreamingAssets");

    [MenuItem("Tools/Build/Combat Test (Slim)")]
    public static void Build()
    {
        string output = EditorUtility.SaveFilePanel(
            "Build Combat Test",
            "Builds",
            "CombatTest.exe",
            "exe");

        if (string.IsNullOrEmpty(output)) return;

        var scenes = new[] { ScenePath };

        var options = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = output,
            target = EditorUserBuildSettings.activeBuildTarget,
            options = BuildOptions.None
        };

        string excludedDir = null;
        try
        {
            excludedDir = ExcludeStreamingAssets();

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;

            if (summary.result == BuildResult.Succeeded)
            {
                Debug.Log($"[BuildCombatTest] Билд успешен: {summary.outputPath} ({summary.totalSize / (1024 * 1024)} MB)");
                EditorUtility.RevealInFinder(summary.outputPath);
            }
            else
            {
                Debug.LogError($"[BuildCombatTest] Билд провален: {summary.result}");
            }
        }
        finally
        {
            RestoreStreamingAssets(excludedDir);
        }
    }

    /// <summary>
    /// Перемещает Assets/StreamingAssets за пределы Assets, чтобы Unity
    /// не включил его в сборку. Возвращает путь, откуда восстанавливать.
    /// </summary>
    private static string ExcludeStreamingAssets()
    {
        if (!Directory.Exists(StreamingAssetsPath)) return null;

        Directory.CreateDirectory(Path.GetDirectoryName(ExcludedPath));
        if (Directory.Exists(ExcludedPath)) Directory.Delete(ExcludedPath, true);

        Directory.Move(StreamingAssetsPath, ExcludedPath);
        Debug.Log($"[BuildCombatTest] StreamingAssets исключён из билда -> {ExcludedPath}");
        return ExcludedPath;
    }

    private static void RestoreStreamingAssets(string excludedDir)
    {
        if (excludedDir == null || !Directory.Exists(excludedDir)) return;

        try
        {
            Directory.Move(excludedDir, StreamingAssetsPath);
            Debug.Log("[BuildCombatTest] StreamingAssets возвращён в Assets");
        }
        catch (System.Exception e)
        {
            Debug.LogError($"[BuildCombatTest] НЕ УДАЛОСЬ вернуть StreamingAssets! Папка осталась в {excludedDir}: {e.Message}");
        }
    }
}
