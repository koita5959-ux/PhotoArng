using System.Text;
using System.Text.Json;
using CoreEngine.Classification;

namespace TestRunner;

public class ReportGenerator
{
    private static readonly string[] Methods = { "A", "B", "C", "D" };
    private static readonly int[] Scales = { 25, 50, 75, 100 };

    private readonly Dictionary<string, HumanLabel> _humanLabels = new();

    public ReportGenerator(string? humanLabelPath = null)
    {
        if (humanLabelPath != null && File.Exists(humanLabelPath))
        {
            try
            {
                var json = File.ReadAllText(humanLabelPath);
                using var doc = JsonDocument.Parse(json);
                foreach (var item in doc.RootElement.GetProperty("labels").EnumerateArray())
                {
                    var fn = item.GetProperty("fileName").GetString() ?? "";
                    if (!string.IsNullOrEmpty(fn))
                    {
                        _humanLabels[fn] = new HumanLabel
                        {
                            Source = item.GetProperty("source").GetString() ?? "",
                            FreeDescription = item.GetProperty("freeDescription").GetString() ?? "",
                            MappedCategory = item.GetProperty("mappedCategory").GetString() ?? ""
                        };
                    }
                }
            }
            catch { }
        }
    }

    public void GenerateCsv(List<ClassificationResult> results, string outputPath)
    {
        var sb = new StringBuilder();

        // Header
        sb.AppendLine(string.Join(",",
            "ファイル名", "ソース種別", "自由記述",
            "トリミング方式", "スケール", "エンジン判定",
            "ONNXクラス名", "ONNXスコア",
            "色分析スコア", "顔検出スコア", "エッジスコア", "学習スコア",
            "信頼度",
            "処理時間_色目ms", "処理時間_暗明ms", "処理時間_切出ms", "処理時間_ONNXms", "処理時間_合計ms",
            "モニターA", "モニターB", "モニターC", "モニターD", "NG数"
        ));

        foreach (var r in results)
        {
            _humanLabels.TryGetValue(r.FileName, out var label);

            double tColor = r.TimingMs.GetValueOrDefault("色目", 0);
            double tBright = r.TimingMs.GetValueOrDefault("暗明", 0);
            double tCrop = r.TimingMs.GetValueOrDefault("切出", 0);
            double tOnnx = r.TimingMs.GetValueOrDefault("ONNX", 0);
            double tTotal = tColor + tBright + tCrop + tOnnx;

            sb.AppendLine(string.Join(",",
                CsvEscape(r.FileName),
                CsvEscape(label?.Source ?? ""),
                CsvEscape(label?.FreeDescription ?? ""),
                r.TrimmingMethod,
                r.ScalePercent,
                CsvEscape(r.PredictedCategory),
                CsvEscape(r.OnnxTopClassName),
                r.Confidence.ToString("F4"),
                "", "", "", "", // Phase1空欄: 色分析/顔検出/エッジ/学習
                r.Confidence.ToString("F4"),
                tColor.ToString("F1"),
                tBright.ToString("F1"),
                tCrop.ToString("F1"),
                tOnnx.ToString("F1"),
                tTotal.ToString("F1"),
                "", "", "", "", "" // モニターA-D, NG数
            ));
        }

        File.WriteAllText(outputPath, sb.ToString(), Encoding.UTF8);
    }

    public void GenerateSummary(List<ClassificationResult> results, string outputPath)
    {
        var sb = new StringBuilder();
        var now = DateTime.Now;

        var fileNames = results.Select(r => r.FileName).Distinct().ToArray();

        sb.AppendLine("=== PhotoArng コア検証 Phase 1 結果サマリ ===");
        sb.AppendLine($"実行日時: {now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine($"画像数: {fileNames.Length}枚");
        sb.AppendLine();

        // Average confidence matrix
        sb.AppendLine("--- 方式×スケール別 平均信頼度 ---");
        sb.AppendLine($"{"",8}{string.Join("", Scales.Select(s => $"{s}%".PadLeft(8)))}");

        foreach (var m in Methods)
        {
            sb.Append($"方式{m}  ");
            foreach (var s in Scales)
            {
                var subset = results.Where(r => r.TrimmingMethod == m && r.ScalePercent == s).ToArray();
                double avg = subset.Length > 0 ? subset.Average(r => r.Confidence) : 0;
                sb.Append($"{avg:F2}".PadLeft(8));
            }
            sb.AppendLine();
        }

        sb.AppendLine();

        // Average timing matrix
        sb.AppendLine("--- 方式×スケール別 平均処理時間(ms) ---");
        sb.AppendLine($"{"",8}{string.Join("", Scales.Select(s => $"{s}%".PadLeft(8)))}");

        foreach (var m in Methods)
        {
            sb.Append($"方式{m}  ");
            foreach (var s in Scales)
            {
                var subset = results.Where(r => r.TrimmingMethod == m && r.ScalePercent == s).ToArray();
                double avg = 0;
                if (subset.Length > 0)
                {
                    avg = subset.Average(r =>
                        r.TimingMs.Values.Sum());
                }
                sb.Append($"{avg:F0}".PadLeft(8));
            }
            sb.AppendLine();
        }

        sb.AppendLine();

        // Category distribution for best pattern (D/50% or first available)
        var bestMethod = "D";
        var bestScale = 50;
        var bestSubset = results.Where(r => r.TrimmingMethod == bestMethod && r.ScalePercent == bestScale).ToArray();
        if (bestSubset.Length == 0)
            bestSubset = results.Take(1).ToArray();

        if (bestSubset.Length > 0)
        {
            sb.AppendLine($"--- カテゴリ別判定分布（方式{bestMethod}/{bestScale}%の場合）---");
            var groups = bestSubset.GroupBy(r => r.PredictedCategory).OrderByDescending(g => g.Count());
            foreach (var g in groups)
            {
                int count = g.Count();
                double pct = 100.0 * count / bestSubset.Length;
                sb.AppendLine($"{g.Key}: {count}枚 ({pct:F0}%)");
            }
        }

        File.WriteAllText(outputPath, sb.ToString(), Encoding.UTF8);
    }

    private static string CsvEscape(string value)
    {
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n'))
            return $"\"{value.Replace("\"", "\"\"")}\"";
        return value;
    }

    private class HumanLabel
    {
        public string Source { get; set; } = "";
        public string FreeDescription { get; set; } = "";
        public string MappedCategory { get; set; } = "";
    }
}
