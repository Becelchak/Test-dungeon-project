using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditorInternal;
using UnityEditor.Profiling;
using UnityEngine;

/// <summary>
/// Анализирует бинарный захват Unity Profiler (.data), сохранённый
/// через Profiler window -> Save. Меню: Tools -> Analyze Profiler Capture.
/// Ищет самый свежий .data в папке ProfilerCaptures/ в корне проекта
/// и пишет отчёт ProfilerCaptures/analysis_report.txt.
/// </summary>
public static class ProfilerCaptureAnalyzer
{
    private const int TopFrames = 5;
    private const int TopFunctions = 30;

    [MenuItem("Tools/Analyze Profiler Capture")]
    public static void Analyze()
    {
        string dir = Path.Combine(Directory.GetCurrentDirectory(), "ProfilerCaptures");
        var files = Directory.Exists(dir)
            ? Directory.GetFiles(dir, "*.data").OrderByDescending(File.GetLastWriteTime).ToArray()
            : Array.Empty<string>();

        if (files.Length == 0)
        {
            Debug.LogWarning("[ProfilerAnalyzer] .data файлы не найдены в ProfilerCaptures/");
            return;
        }

        string path = files[0];
        Debug.Log($"[ProfilerAnalyzer] Загружаю {Path.GetFileName(path)}...");

        ProfilerDriver.ClearAllFrames();
        if (!ProfilerDriver.LoadProfile(path, false))
        {
            Debug.LogError("[ProfilerAnalyzer] ProfilerDriver.LoadProfile не удался");
            return;
        }

        int first = ProfilerDriver.firstFrameIndex;
        int last = ProfilerDriver.lastFrameIndex;
        Debug.Log($"[ProfilerAnalyzer] Кадров: {last - first + 1} ({first}..{last})");

        // 1) Самые тяжёлые кадры по главному потоку
        var frameTimes = new List<(int index, double ms)>();
        for (int fi = first; fi <= last; fi++)
        {
            using (var v = ProfilerDriver.GetRawFrameDataView(fi, 0))
            {
                if (v != null && v.valid && v.threadName == "Main Thread")
                    frameTimes.Add((fi, v.frameTimeMs));
                else if (v != null && v.valid)
                {
                    // threadIndex 0 может быть не main — ищем main по имени
                }
            }
        }
        // threadIndex 0 не гарантированно Main Thread — собираем по всем потокам
        frameTimes.Clear();
        for (int fi = first; fi <= last; fi++)
        {
            for (int ti = 0; ti < 64; ti++)
            {
                using (var v = ProfilerDriver.GetRawFrameDataView(fi, ti))
                {
                    if (v == null || !v.valid) break;
                    if (v.threadName == "Main Thread")
                    {
                        frameTimes.Add((fi, v.frameTimeMs));
                        break;
                    }
                }
            }
        }

        var slowest = frameTimes.OrderByDescending(f => f.ms).Take(TopFrames).ToList();

        var sb = new StringBuilder();
        sb.AppendLine($"Profiler capture: {Path.GetFileName(path)}");
        sb.AppendLine($"Frames: {first}..{last}, total {frameTimes.Count} main-thread frames");
        sb.AppendLine();
        sb.AppendLine("== Slowest frames (Main Thread) ==");
        foreach (var f in slowest)
            sb.AppendLine($"frame {f.index}: {f.ms:F1} ms");
        sb.AppendLine();

        // 2) Self-time топ функций для каждого из самых тяжёлых кадров
        foreach (var f in slowest)
        {
            sb.AppendLine($"===== Frame {f.index} ({f.ms:F1} ms) — top self-time (Main Thread) =====");
            var selfTimes = AggregateSelfTime(f.index, "Main Thread");
            int rank = 0;
            foreach (var kv in selfTimes.OrderByDescending(k => k.Value).Take(TopFunctions))
                sb.AppendLine($"{++rank,3}. {kv.Value,10:F1} ms  {kv.Key}");
            sb.AppendLine();

            // 3) Что внутри EditorLoop/PlayerLoop съело время кадра
            sb.AppendLine($"----- Frame {f.index}: direct children of EditorLoop/PlayerLoop -----");
            foreach (var line in DumpTopLevelChildren(f.index))
                sb.AppendLine(line);
            sb.AppendLine();
        }

        string reportPath = Path.Combine(dir, "analysis_report.txt");
        File.WriteAllText(reportPath, sb.ToString());
        Debug.Log($"[ProfilerAnalyzer] Отчёт: {reportPath}");
        Debug.Log(sb.ToString());
    }

    /// <summary>
    /// Агрегирует self-time сэмплов по имени на всех потоках кадра.
    /// Self-time = длительность сэмпла минус сумма длительностей прямых детей.
    /// </summary>
    private static Dictionary<string, double> AggregateSelfTime(int frameIndex, string threadFilter = null)
    {
        var result = new Dictionary<string, double>();

        for (int ti = 0; ti < 64; ti++)
        {
            using (var v = ProfilerDriver.GetRawFrameDataView(frameIndex, ti))
            {
                if (v == null || !v.valid) break;

                string threadName = v.threadName;
                if (threadFilter != null && threadName != threadFilter) continue;
                for (int i = 0; i < v.sampleCount; i++)
                {
                    double self = ComputeSelfTimeMs(v, i);
                    if (self <= 0.001) continue;

                    string name = v.GetSampleName(i);
                    if (string.IsNullOrEmpty(name)) continue;

                    string key = $"[{threadName}] {name}";
                    result.TryGetValue(key, out double cur);
                    result[key] = cur + self;
                }
            }
        }
        return result;
    }

    /// <summary>
    /// Для главного потока кадра восстанавливает дерево сэмплов
    /// и выводит total-time прямых детей EditorLoop/PlayerLoop —
    /// показывает, какая часть кадра куда ушла.
    /// </summary>
    private static List<string> DumpTopLevelChildren(int frameIndex)
    {
        var lines = new List<string>();
        var rootNames = new HashSet<string> { "EditorLoop", "PlayerLoop" };

        for (int ti = 0; ti < 64; ti++)
        {
            using (var v = ProfilerDriver.GetRawFrameDataView(frameIndex, ti))
            {
                if (v == null || !v.valid) break;
                if (v.threadName != "Main Thread") continue;

                int n = v.sampleCount;
                var parent = new int[n];
                var depth = new int[n];
                var rem = new int[n];
                var stack = new Stack<int>();

                for (int i = 0; i < n; i++)
                {
                    while (stack.Count > 0 && rem[stack.Peek()] <= 0)
                        stack.Pop();

                    int p = stack.Count > 0 ? stack.Peek() : -1;
                    parent[i] = p;
                    depth[i] = p >= 0 ? depth[p] + 1 : 0;

                    foreach (var a in stack) rem[a]--;
                    rem[i] = v.GetSampleChildrenCountRecursive(i);
                    stack.Push(i);
                }

                for (int i = 0; i < n; i++)
                {
                    string name = v.GetSampleName(i);
                    if (name == null || !rootNames.Contains(name)) continue;
                    // Берём только верхний экземпляр (родитель - не тот же root)
                    if (parent[i] >= 0 && rootNames.Contains(v.GetSampleName(parent[i])))
                        continue;

                    var childTimes = new Dictionary<string, double>();
                    for (int j = i + 1; j < n && depth[j] > depth[i]; j++)
                    {
                        if (parent[j] != i) continue;
                        string cn = v.GetSampleName(j) ?? "?";
                        childTimes.TryGetValue(cn, out double cur);
                        childTimes[cn] = cur + v.GetSampleTimeMs(j);
                    }

                    lines.Add($"  [{name}] total {v.GetSampleTimeMs(i):F1} ms");
                    foreach (var kv in childTimes.OrderByDescending(k => k.Value).Take(20))
                        lines.Add($"      {kv.Value,10:F1} ms  {kv.Key}");
                }
            }
        }
        return lines;
    }

    /// <summary>
    /// Self-time сэмпла: длительность минус время прямых дочерних сэмплов.
    /// Дочерние сэмплы в raw-потоке идут depth-first подряд за родителем.
    /// </summary>
    private static double ComputeSelfTimeMs(RawFrameDataView v, int index)
    {
        double total = v.GetSampleTimeMs(index);
        int descendants = v.GetSampleChildrenCountRecursive(index);
        if (descendants <= 0) return total;

        double childTime = 0;
        int idx = index + 1;
        int remaining = descendants;

        while (remaining > 0 && idx < v.sampleCount)
        {
            childTime += v.GetSampleTimeMs(idx);
            int sub = v.GetSampleChildrenCountRecursive(idx);
            int subtree = 1 + sub;
            idx += subtree;
            remaining -= subtree;
        }

        return Math.Max(0, total - childTime);
    }
}
