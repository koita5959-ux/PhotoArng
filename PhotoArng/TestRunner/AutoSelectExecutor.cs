using System.Text;
using System.Text.Json;
using CoreEngine.Classification;

namespace TestRunner;

public class AutoSelectExecutor
{
    private readonly ClassificationEngine _engine;

    public AutoSelectExecutor(ClassificationEngine engine)
    {
        _engine = engine;
    }

    public List<ClassificationResult> ExecuteAll(string imagesFolder)
    {
        var imageFiles = Directory.GetFiles(imagesFolder)
            .Where(f => IsImageFile(f))
            .OrderBy(f => f)
            .ToArray();

        if (imageFiles.Length == 0)
        {
            Console.WriteLine($"警告: 画像ファイルが見つかりません: {imagesFolder}");
            return new List<ClassificationResult>();
        }

        Console.WriteLine($"画像数: {imageFiles.Length}枚 (AutoSelectモード)");
        Console.WriteLine();

        var results = new List<ClassificationResult>();

        for (int i = 0; i < imageFiles.Length; i++)
        {
            var file = imageFiles[i];
            var fileName = Path.GetFileName(file);

            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var result = _engine.ClassifyAuto(file);
                sw.Stop();

                results.Add(result);
                Console.WriteLine($"  [{i + 1}/{imageFiles.Length}] {fileName} → {result.PredictedCategory} ({result.Confidence:F3}) " +
                    $"スケール:{result.ScalePercent}% 理由:{result.SelectionReason} " +
                    $"ベースライン:{result.BaselineCategory}({result.BaselineConfidence:F3}) {sw.ElapsedMilliseconds}ms");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"  [{i + 1}/{imageFiles.Length}] {fileName} → エラー: {ex.Message}");
            }
        }

        return results;
    }

    public void GenerateCsv(List<ClassificationResult> results, string outputPath, string? humanLabelPath)
    {
        var humanLabels = LoadHumanLabels(humanLabelPath);

        var sb = new StringBuilder();

        // Header (指示書のフォーマットに準拠)
        sb.AppendLine(string.Join(",",
            "ファイル名", "エンジン判定", "信頼度", "トリミング方式", "スケール",
            "ONNXクラスIndex", "ONNXクラス名",
            "ベースライン判定", "ベースライン信頼度", "ベースラインクラスIndex", "選定理由",
            "処理時間_合計ms", "処理時間_色目ms", "処理時間_暗明ms", "処理時間_切出ms", "処理時間_ONNXms"
        ));

        foreach (var r in results)
        {
            double tColor = r.TimingMs.GetValueOrDefault("色目", 0);
            double tBright = r.TimingMs.GetValueOrDefault("暗明", 0);
            double tCrop = r.TimingMs.GetValueOrDefault("切出", 0);
            double tOnnx = r.TimingMs.GetValueOrDefault("ONNX", 0);
            double tTotal = tColor + tBright + tCrop + tOnnx;

            sb.AppendLine(string.Join(",",
                CsvEscape(r.FileName),
                CsvEscape(r.PredictedCategory),
                r.Confidence.ToString("F4"),
                r.TrimmingMethod,
                r.ScalePercent,
                r.OnnxTopClassIndex,
                CsvEscape(r.OnnxTopClassName),
                CsvEscape(r.BaselineCategory),
                r.BaselineConfidence.ToString("F4"),
                r.BaselineClassIndex,
                r.SelectionReason,
                tTotal.ToString("F1"),
                tColor.ToString("F1"),
                tBright.ToString("F1"),
                tCrop.ToString("F1"),
                tOnnx.ToString("F1")
            ));
        }

        File.WriteAllText(outputPath, sb.ToString(), Encoding.UTF8);
    }

    public void GenerateSummary(List<ClassificationResult> results, string outputPath)
    {
        var sb = new StringBuilder();
        var now = DateTime.Now;

        sb.AppendLine("=== PhotoArng AutoSelect結果サマリ ===");
        sb.AppendLine($"実行日時: {now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine($"画像数: {results.Count}枚");
        sb.AppendLine();

        // スケール分布
        sb.AppendLine("--- スケール分布 ---");
        var scaleGroups = results.GroupBy(r => r.ScalePercent).OrderBy(g => g.Key);
        foreach (var g in scaleGroups)
            sb.AppendLine($"  スケール {g.Key}%: {g.Count()}枚");
        sb.AppendLine();

        // 選定理由分布
        sb.AppendLine("--- 選定理由分布 ---");
        var reasonGroups = results.GroupBy(r => r.SelectionReason).OrderByDescending(g => g.Count());
        foreach (var g in reasonGroups)
            sb.AppendLine($"  {g.Key}: {g.Count()}枚");
        sb.AppendLine();

        // カテゴリ分布
        sb.AppendLine("--- カテゴリ分布 ---");
        var catGroups = results.GroupBy(r => r.PredictedCategory).OrderByDescending(g => g.Count());
        foreach (var g in catGroups)
            sb.AppendLine($"  {g.Key}: {g.Count()}枚");
        sb.AppendLine();

        // ベースラインと最終判定が異なった写真
        sb.AppendLine("--- ベースラインと最終判定が異なった写真 ---");
        var diffResults = results.Where(r => r.PredictedCategory != r.BaselineCategory).ToList();
        if (diffResults.Count == 0)
        {
            sb.AppendLine("  なし");
        }
        else
        {
            foreach (var r in diffResults)
                sb.AppendLine($"  {r.FileName}: ベースライン={r.BaselineCategory}({r.BaselineConfidence:F3}) → 最終={r.PredictedCategory}({r.Confidence:F3}) スケール={r.ScalePercent}% 理由={r.SelectionReason}");
        }
        sb.AppendLine();

        // 平均処理時間
        if (results.Count > 0)
        {
            double avgTotal = results.Average(r => r.TimingMs.Values.Sum());
            sb.AppendLine($"--- 平均処理時間: {avgTotal:F0}ms/枚 ---");
        }

        File.WriteAllText(outputPath, sb.ToString(), Encoding.UTF8);
    }

    private static Dictionary<string, string> LoadHumanLabels(string? path)
    {
        var labels = new Dictionary<string, string>();
        if (path == null || !File.Exists(path)) return labels;

        try
        {
            var json = File.ReadAllText(path);
            using var doc = JsonDocument.Parse(json);
            foreach (var item in doc.RootElement.GetProperty("labels").EnumerateArray())
            {
                var fn = item.GetProperty("fileName").GetString() ?? "";
                var cat = item.GetProperty("mappedCategory").GetString() ?? "";
                if (!string.IsNullOrEmpty(fn))
                    labels[fn] = cat;
            }
        }
        catch { }

        return labels;
    }

    private static bool IsImageFile(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext is ".jpg" or ".jpeg" or ".png" or ".webp";
    }

    private static string CsvEscape(string value)
    {
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n'))
            return $"\"{value.Replace("\"", "\"\"")}\"";
        return value;
    }
}
