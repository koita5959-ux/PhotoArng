using System.Text.Json;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using CoreEngine.Axes;
using CoreEngine.Trimming;
using CoreEngine.Performance;

namespace CoreEngine.Classification;

public class ClassificationEngine : IDisposable
{
    private readonly OnnxAxis _onnxAxis;
    private readonly TrimmingEngine _trimmingEngine = new();
    private readonly Dictionary<int, string> _categoryMap = new();
    private readonly Dictionary<int, string> _classNames = new();
    private readonly string[] _categories;

    public ClassificationEngine(string modelPath, string categoryMapPath)
    {
        _onnxAxis = new OnnxAxis(modelPath);

        var json = File.ReadAllText(categoryMapPath);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        _categories = root.GetProperty("categories").EnumerateArray()
            .Select(e => e.GetString()!).ToArray();

        foreach (var prop in root.GetProperty("mapping").EnumerateObject())
        {
            int index = int.Parse(prop.Name);
            _categoryMap[index] = prop.Value.GetString()!;
        }

        // Load ImageNet class names if available
        LoadClassNames(categoryMapPath);
    }

    private void LoadClassNames(string categoryMapPath)
    {
        // Use index as class name for now; could be extended with a separate labels file
        for (int i = 0; i < 1000; i++)
            _classNames[i] = $"class_{i}";
    }

    public ClassificationResult Classify(string imagePath, string trimmingMethod, int scalePercent)
        => Classify(imagePath, trimmingMethod, scalePercent, out _);

    public ClassificationResult Classify(string imagePath, string trimmingMethod, int scalePercent, out float[]? trimmedPixels)
    {
        var profiler = new PerformanceProfiler();
        var fileName = Path.GetFileName(imagePath);

        using var image = Image.Load<Rgba32>(imagePath);

        OnnxResult onnxResult;
        float[]? bestPixels = null;

        if (trimmingMethod == "D")
        {
            profiler.Start("色目");
            profiler.Start("暗明");
            var candidates = _trimmingEngine.ProcessMethodD(
                image, scalePercent,
                out var colorResult, out var brightnessResult);
            profiler.Stop("色目");
            profiler.Stop("暗明");

            profiler.Start("切出");
            profiler.Stop("切出");

            profiler.Start("ONNX");
            OnnxResult? bestResult = null;
            foreach (var (pixels, _, _) in candidates)
            {
                var result = _onnxAxis.Run(pixels);
                if (bestResult == null || result.TopScore > bestResult.TopScore)
                {
                    bestResult = result;
                    bestPixels = pixels;
                }
            }
            profiler.Stop("ONNX");
            onnxResult = bestResult!;
        }
        else
        {
            if (trimmingMethod == "B")
            {
                profiler.Start("色目");
                _trimmingEngine.AnalyzeColor(image);
                profiler.Stop("色目");
            }
            else if (trimmingMethod == "C")
            {
                profiler.Start("暗明");
                _trimmingEngine.AnalyzeBrightness(image);
                profiler.Stop("暗明");
            }

            profiler.Start("切出");
            bestPixels = _trimmingEngine.Process(image, trimmingMethod, scalePercent);
            profiler.Stop("切出");

            profiler.Start("ONNX");
            onnxResult = _onnxAxis.Run(bestPixels);
            profiler.Stop("ONNX");
        }

        string category = _categoryMap.TryGetValue(onnxResult.TopClassIndex, out var cat) ? cat : "その他";
        string className = _classNames.TryGetValue(onnxResult.TopClassIndex, out var cn) ? cn : "unknown";

        var timings = profiler.GetTimings();
        trimmedPixels = bestPixels;

        return new ClassificationResult
        {
            FileName = fileName,
            TrimmingMethod = trimmingMethod,
            ScalePercent = scalePercent,
            PredictedCategory = category,
            Confidence = onnxResult.TopScore,
            OnnxTopClassIndex = onnxResult.TopClassIndex,
            OnnxTopClassName = className,
            AxisScores = new Dictionary<string, float> { ["onnx"] = onnxResult.TopScore },
            TimingMs = timings
        };
    }

    /// <summary>
    /// SmartCrop: 短辺全体を使ったベースライン → 必要なら寄り判定
    /// </summary>
    public ClassificationResult ClassifySmart(string imagePath)
        => ClassifySmart(imagePath, out _);

    /// <summary>
    /// SmartCrop: 短辺全体を使ったベースライン → 必要なら寄り判定（トリミング画像も返す）
    /// </summary>
    public ClassificationResult ClassifySmart(string imagePath, out float[]? trimmedPixels)
    {
        var profiler = new PerformanceProfiler();
        var fileName = Path.GetFileName(imagePath);

        using var image = Image.Load<Rgba32>(imagePath);

        profiler.Start("色目");
        profiler.Start("暗明");

        var trimmingResult = _trimmingEngine.SmartCrop(
            image,
            pixels =>
            {
                profiler.Start("ONNX");
                var r = _onnxAxis.Run(pixels);
                profiler.Stop("ONNX");
                return r;
            },
            classIndex => _categoryMap.TryGetValue(classIndex, out var cat) ? cat : "その他");

        profiler.Stop("暗明");
        profiler.Stop("色目");

        string className = _classNames.TryGetValue(trimmingResult.OnnxClassIndex, out var cn) ? cn : "unknown";

        var timings = profiler.GetTimings();
        trimmedPixels = trimmingResult.Pixels;

        return new ClassificationResult
        {
            FileName = fileName,
            TrimmingMethod = trimmingResult.Method,
            ScalePercent = trimmingResult.ScalePercent,
            PredictedCategory = trimmingResult.Category,
            Confidence = trimmingResult.OnnxScore,
            OnnxTopClassIndex = trimmingResult.OnnxClassIndex,
            OnnxTopClassName = className,
            AxisScores = new Dictionary<string, float> { ["onnx"] = trimmingResult.OnnxScore },
            TimingMs = timings,
            BaselineCategory = trimmingResult.BaselineCategory,
            BaselineConfidence = trimmingResult.BaselineScore,
            BaselineClassIndex = trimmingResult.BaselineClassIndex,
            SelectionReason = trimmingResult.SelectionReason
        };
    }

    /// <summary>
    /// Save NCHW ImageNet-normalized float array back to a 224x224 PNG file.
    /// </summary>
    public static void SaveTrimmedImage(float[] pixels, string outputPath)
    {
        const int size = 224;
        var image = new Image<Rgba32>(size, size);
        int plane = size * size;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int idx = y * size + x;
                // Reverse ImageNet normalization
                float r = pixels[idx] * 0.229f + 0.485f;
                float g = pixels[plane + idx] * 0.224f + 0.456f;
                float b = pixels[2 * plane + idx] * 0.225f + 0.406f;

                image[x, y] = new Rgba32(
                    (byte)Math.Clamp(r * 255f, 0f, 255f),
                    (byte)Math.Clamp(g * 255f, 0f, 255f),
                    (byte)Math.Clamp(b * 255f, 0f, 255f));
            }
        }

        image.SaveAsPng(outputPath);
        image.Dispose();
    }

    public void Dispose()
    {
        _onnxAxis.Dispose();
        GC.SuppressFinalize(this);
    }
}
