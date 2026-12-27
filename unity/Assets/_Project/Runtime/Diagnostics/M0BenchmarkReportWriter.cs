using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace ContextIsles.Runtime.Diagnostics
{
    public struct M0BenchmarkReportData
    {
        public float WarmupSeconds;
        public float MeasuredSeconds;
        public List<double> FrameTimesMs;
        public int ErrorShaderCount;
        public int FallResetCount;
        public float MaxRadiusMeters;
        public int SwitchCount;
        public double MaxSwitchFrameMs;
        public double DeepSeekDwellSeconds;
        public double ClaudeDwellSeconds;
        public bool LilToonShaderActive;
        public bool UsingLocalOverride;
    }

    public static class M0BenchmarkReportWriter
    {
        public static string BuildAndWriteJson(string outputPath, in M0BenchmarkReportData data)
        {
            List<double> frames = data.FrameTimesMs;
            int count = frames != null ? frames.Count : 0;
            double sumMs = 0d;
            int over16_7 = 0;

            for (int i = 0; i < count; i++)
            {
                double ms = frames[i];
                sumMs += ms;
                if (ms > 16.7d) over16_7++;
            }

            double[] sorted = count > 0 ? frames.ToArray() : Array.Empty<double>();
            Array.Sort(sorted);

            double avgMs = count > 0 ? sumMs / count : 0d;
            double avgFps = avgMs > 0.0001d ? 1000.0d / avgMs : 0d;
            double p50Ms = Percentile(sorted, 0.50d);
            double p95Ms = Percentile(sorted, 0.95d);
            double p99Ms = Percentile(sorted, 0.99d);

            int worstCount = Math.Max(1, (int)Math.Ceiling(count * 0.01d));
            double worstSum = 0d;
            for (int i = Math.Max(0, count - worstCount); i < count; i++)
            {
                worstSum += sorted[i];
            }

            double worst1PctMeanMs = count > 0 ? worstSum / worstCount : 0d;
            double onePctLowFps = worst1PctMeanMs > 0.0001d ? 1000.0d / worst1PctMeanMs : 0d;
            double droppedPct = count > 0 ? (100.0d * over16_7 / count) : 0d;

            Camera cam = Camera.main;
            int camW = cam != null ? cam.pixelWidth : Screen.width;
            int camH = cam != null ? cam.pixelHeight : Screen.height;

            bool passP95 = count > 0 && p95Ms <= 16.7d;
            bool passOnePctLow = count > 0 && onePctLowFps >= 50.0d;

            var sb = new StringBuilder(1024);
            sb.AppendLine("{");
            sb.AppendLine($"  \"gpu\": \"{EscapeJson(SystemInfo.graphicsDeviceName)}\",");
            sb.AppendLine($"  \"screenPhysicalPixels\": \"{Screen.width}x{Screen.height}\",");
            sb.AppendLine($"  \"cameraPixelSize\": \"{camW}x{camH}\",");
            sb.AppendLine($"  \"dpi\": {Screen.dpi.ToString("F1", CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"vSyncCount\": {QualitySettings.vSyncCount},");
            sb.AppendLine($"  \"targetFrameRate\": {Application.targetFrameRate},");
            sb.AppendLine($"  \"warmupSeconds\": {data.WarmupSeconds.ToString("F2", CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"measuredSeconds\": {data.MeasuredSeconds.ToString("F2", CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"sampleCount\": {count},");
            sb.AppendLine($"  \"avgFps\": {avgFps.ToString("F2", CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"avgFrameMs\": {avgMs.ToString("F3", CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"p50FrameMs\": {p50Ms.ToString("F3", CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"p95FrameMs\": {p95Ms.ToString("F3", CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"p99FrameMs\": {p99Ms.ToString("F3", CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"onePercentLowFps\": {onePctLowFps.ToString("F2", CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"framesOver16_7msPct\": {droppedPct.ToString("F2", CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"passP95Leq16_7ms\": {(passP95 ? "true" : "false")},");
            sb.AppendLine($"  \"passOnePercentLowGeq50fps\": {(passOnePctLow ? "true" : "false")},");
            sb.AppendLine($"  \"lilToonShaderActive\": {(data.LilToonShaderActive ? "true" : "false")},");
            sb.AppendLine($"  \"errorShaderCount\": {data.ErrorShaderCount},");
            sb.AppendLine($"  \"fallResetCount\": {data.FallResetCount},");
            sb.AppendLine($"  \"maxRadiusMeters\": {data.MaxRadiusMeters.ToString("F2", CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"switchCount\": {data.SwitchCount},");
            sb.AppendLine($"  \"maxSwitchFrameMs\": {data.MaxSwitchFrameMs.ToString("F3", CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"deepseekDwellSeconds\": {data.DeepSeekDwellSeconds.ToString("F2", CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"claudeDwellSeconds\": {data.ClaudeDwellSeconds.ToString("F2", CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"usingLocalOverride\": {(data.UsingLocalOverride ? "true" : "false")}");
            sb.AppendLine("}");

            string json = sb.ToString();
            string dir = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            File.WriteAllText(outputPath, json);
            return json;
        }

        private static double Percentile(double[] sorted, double p)
        {
            if (sorted.Length == 0) return 0d;
            int idx = Math.Min(sorted.Length - 1, Math.Max(0, (int)Math.Ceiling(p * sorted.Length) - 1));
            return sorted[idx];
        }

        private static string EscapeJson(string s)
        {
            return string.IsNullOrEmpty(s) ? string.Empty : s.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }
    }
}
