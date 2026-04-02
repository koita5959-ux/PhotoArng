using CoreEngine.Classification;
using CoreEngine.Trimming;

namespace TestRunner;

public class BatchExecutor
{
    private static readonly string[] Methods = { "A", "B", "C", "D" };

    private readonly ClassificationEngine _engine;

    public BatchExecutor(ClassificationEngine engine)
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

        Console.WriteLine($"画像数: {imageFiles.Length}枚");
        Console.WriteLine();

        var results = new List<ClassificationResult>();
        var scales = ScaleResolver.GetScales();
        int totalPatterns = Methods.Length * scales.Length;
        int patternIndex = 0;

        foreach (var method in Methods)
        {
            foreach (var scale in scales)
            {
                patternIndex++;
                Console.WriteLine($"--- パターン {patternIndex}/{totalPatterns}: 方式{method}/{scale}% ---");

                for (int i = 0; i < imageFiles.Length; i++)
                {
                    var file = imageFiles[i];
                    var fileName = Path.GetFileName(file);

                    try
                    {
                        var sw = System.Diagnostics.Stopwatch.StartNew();
                        var result = _engine.Classify(file, method, scale);
                        sw.Stop();

                        results.Add(result);
                        Console.WriteLine($"  [{i + 1}/{imageFiles.Length}] {fileName} → {result.PredictedCategory} ({result.Confidence:F3}) {sw.ElapsedMilliseconds}ms");
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"  [{i + 1}/{imageFiles.Length}] {fileName} → エラー: {ex.Message}");
                    }
                }

                Console.WriteLine();
            }
        }

        return results;
    }

    private static bool IsImageFile(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext is ".jpg" or ".jpeg" or ".png" or ".webp";
    }
}
