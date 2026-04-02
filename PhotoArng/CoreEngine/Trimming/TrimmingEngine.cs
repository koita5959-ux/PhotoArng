using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using CoreEngine.Axes;

namespace CoreEngine.Trimming;

public class TrimmingResult
{
    public string Method { get; set; } = "D-auto";
    public int ScalePercent { get; set; }
    public float[] Pixels { get; set; } = Array.Empty<float>();
    public int OnnxClassIndex { get; set; }
    public float OnnxScore { get; set; }
    public string Category { get; set; } = "";
    public int BaselineClassIndex { get; set; }
    public float BaselineScore { get; set; }
    public string BaselineCategory { get; set; } = "";
    public string SelectionReason { get; set; } = "";
}

public class TrimmingEngine
{
    private const int TargetSize = 224;

    private readonly ColorAnalyzer _colorAnalyzer = new();
    private readonly BrightnessAnalyzer _brightnessAnalyzer = new();

    /// <summary>
    /// Trim and resize image to 224x224 RGB float array (NCHW, ImageNet normalized).
    /// </summary>
    public float[] Process(Image<Rgba32> image, string method, int scalePercent)
    {
        int shortSide = Math.Min(image.Width, image.Height);
        int cropSize = ScaleResolver.GetCropSize(shortSide, scalePercent);
        cropSize = Math.Min(cropSize, Math.Min(image.Width, image.Height));

        (int cx, int cy) = method switch
        {
            "A" => GetCenterPoint(image),
            "B" => GetColorFocusPoint(image),
            "C" => GetBrightnessFocusPoint(image),
            "D" => throw new InvalidOperationException("Method D requires special handling via ProcessMethodD"),
            _ => GetCenterPoint(image)
        };

        return CropAndNormalize(image, cx, cy, cropSize);
    }

    /// <summary>
    /// Method D: generate multiple candidates from color + brightness, return all for ONNX comparison.
    /// </summary>
    public List<(float[] Pixels, int Cx, int Cy)> ProcessMethodD(
        Image<Rgba32> image, int scalePercent,
        out ColorAnalysisResult colorResult, out BrightnessAnalysisResult brightnessResult)
    {
        colorResult = _colorAnalyzer.Analyze(image);
        brightnessResult = _brightnessAnalyzer.Analyze(image);

        int shortSide = Math.Min(image.Width, image.Height);
        int cropSize = ScaleResolver.GetCropSize(shortSide, scalePercent);
        cropSize = Math.Min(cropSize, Math.Min(image.Width, image.Height));

        var candidates = new List<(float[] Pixels, int Cx, int Cy)>();

        var cp = colorResult.FocusPoint;
        var bp = brightnessResult.FocusPoint;

        // Check overlap: if the two focus points are close, merge into one candidate
        double dist = Math.Sqrt(Math.Pow(cp.X - bp.X, 2) + Math.Pow(cp.Y - bp.Y, 2));
        double overlapThreshold = cropSize * 0.5;

        if (dist < overlapThreshold)
        {
            // Merged: average point
            int mx = (cp.X + bp.X) / 2;
            int my = (cp.Y + bp.Y) / 2;
            candidates.Add((CropAndNormalize(image, mx, my, cropSize), mx, my));
        }
        else
        {
            // Separate candidates
            candidates.Add((CropAndNormalize(image, cp.X, cp.Y, cropSize), cp.X, cp.Y));
            candidates.Add((CropAndNormalize(image, bp.X, bp.Y, cropSize), bp.X, bp.Y));

            // Third candidate: center of the two
            int mx = (cp.X + bp.X) / 2;
            int my = (cp.Y + bp.Y) / 2;
            candidates.Add((CropAndNormalize(image, mx, my, cropSize), mx, my));
        }

        return candidates;
    }

    public ColorAnalysisResult AnalyzeColor(Image<Rgba32> image) => _colorAnalyzer.Analyze(image);
    public BrightnessAnalysisResult AnalyzeBrightness(Image<Rgba32> image) => _brightnessAnalyzer.Analyze(image);

    private static (int X, int Y) GetCenterPoint(Image<Rgba32> image)
        => (image.Width / 2, image.Height / 2);

    private (int X, int Y) GetColorFocusPoint(Image<Rgba32> image)
        => _colorAnalyzer.Analyze(image).FocusPoint;

    private (int X, int Y) GetBrightnessFocusPoint(Image<Rgba32> image)
        => _brightnessAnalyzer.Analyze(image).FocusPoint;

    /// <summary>
    /// 元画像全体のベースライン判定 + 段階的スケールで最適なトリミングを自動選択する
    /// </summary>
    public TrimmingResult AutoSelect(
        Image<Rgba32> image,
        Func<float[], OnnxResult> runOnnx,
        Func<int, string> resolveCategory)
    {
        // 1. ベースライン判定: 元画像全体を224×224にリサイズ
        var baselinePixels = ResizeFullImage(image);
        var baselineOnnx = runOnnx(baselinePixels);
        var baselineCategory = resolveCategory(baselineOnnx.TopClassIndex);

        // 2. 方式D × スケール[100, 75, 50, 25]
        var scales = new[] { 100, 75, 50, 25 };
        var candidates = new List<(float[] Pixels, OnnxResult Onnx, string Category, int Scale)>();

        foreach (var scale in scales)
        {
            var dCandidates = ProcessMethodD(image, scale, out _, out _);

            OnnxResult? best = null;
            float[]? bestPixels = null;
            foreach (var (pixels, _, _) in dCandidates)
            {
                var result = runOnnx(pixels);
                if (best == null || result.TopScore > best.TopScore)
                {
                    best = result;
                    bestPixels = pixels;
                }
            }
            candidates.Add((bestPixels!, best!, resolveCategory(best!.TopClassIndex), scale));
        }

        // 3. 最適解の選定
        // 基準1: ベースラインとカテゴリ一致 かつ 信頼度がベースライン以上
        var matchAbove = candidates
            .Where(c => c.Category == baselineCategory && c.Onnx.TopScore >= baselineOnnx.TopScore)
            .OrderByDescending(c => c.Onnx.TopScore)
            .FirstOrDefault();

        if (matchAbove.Pixels != null)
        {
            return BuildResult(matchAbove, baselineOnnx, baselineCategory, "baseline_match");
        }

        // 基準2: ベースラインとカテゴリ一致
        var matchAny = candidates
            .Where(c => c.Category == baselineCategory)
            .OrderByDescending(c => c.Onnx.TopScore)
            .FirstOrDefault();

        if (matchAny.Pixels != null)
        {
            return BuildResult(matchAny, baselineOnnx, baselineCategory, "baseline_match");
        }

        // 基準3: 一致なし → 全5結果のうち最高信頼度。ベースライン0.5以上ならベースライン優先
        if (baselineOnnx.TopScore >= 0.5f)
        {
            return new TrimmingResult
            {
                Method = "D-auto",
                ScalePercent = 0, // baseline = full image
                Pixels = baselinePixels,
                OnnxClassIndex = baselineOnnx.TopClassIndex,
                OnnxScore = baselineOnnx.TopScore,
                Category = baselineCategory,
                BaselineClassIndex = baselineOnnx.TopClassIndex,
                BaselineScore = baselineOnnx.TopScore,
                BaselineCategory = baselineCategory,
                SelectionReason = "baseline_override"
            };
        }

        var highest = candidates.OrderByDescending(c => c.Onnx.TopScore).First();
        return BuildResult(highest, baselineOnnx, baselineCategory, "highest_confidence");
    }

    private static TrimmingResult BuildResult(
        (float[] Pixels, OnnxResult Onnx, string Category, int Scale) candidate,
        OnnxResult baselineOnnx, string baselineCategory, string reason)
    {
        return new TrimmingResult
        {
            Method = "D-auto",
            ScalePercent = candidate.Scale,
            Pixels = candidate.Pixels,
            OnnxClassIndex = candidate.Onnx.TopClassIndex,
            OnnxScore = candidate.Onnx.TopScore,
            Category = candidate.Category,
            BaselineClassIndex = baselineOnnx.TopClassIndex,
            BaselineScore = baselineOnnx.TopScore,
            BaselineCategory = baselineCategory,
            SelectionReason = reason
        };
    }

    /// <summary>
    /// 元画像全体を224×224にリサイズしてImageNet正規化する（ベースライン用）
    /// </summary>
    public float[] ResizeFullImage(Image<Rgba32> image)
    {
        using var resized = image.Clone(ctx =>
        {
            ctx.Resize(TargetSize, TargetSize, KnownResamplers.Lanczos3);
        });

        float[] result = new float[3 * TargetSize * TargetSize];
        int plane = TargetSize * TargetSize;

        for (int y = 0; y < TargetSize; y++)
        {
            for (int x = 0; x < TargetSize; x++)
            {
                var p = resized[x, y];
                int idx = y * TargetSize + x;
                result[idx] = (p.R / 255f - 0.485f) / 0.229f;
                result[plane + idx] = (p.G / 255f - 0.456f) / 0.224f;
                result[2 * plane + idx] = (p.B / 255f - 0.406f) / 0.225f;
            }
        }

        return result;
    }

    private static float[] CropAndNormalize(Image<Rgba32> image, int cx, int cy, int cropSize)
    {
        // Clamp crop region to image bounds
        int halfCrop = cropSize / 2;
        int left = cx - halfCrop;
        int top = cy - halfCrop;

        left = Math.Clamp(left, 0, image.Width - cropSize);
        top = Math.Clamp(top, 0, image.Height - cropSize);

        using var cropped = image.Clone(ctx =>
        {
            ctx.Crop(new Rectangle(left, top, cropSize, cropSize));
            ctx.Resize(TargetSize, TargetSize, KnownResamplers.Lanczos3);
        });

        // Convert to NCHW float array with ImageNet normalization
        float[] result = new float[3 * TargetSize * TargetSize];
        int plane = TargetSize * TargetSize;

        for (int y = 0; y < TargetSize; y++)
        {
            for (int x = 0; x < TargetSize; x++)
            {
                var p = cropped[x, y];
                int idx = y * TargetSize + x;
                result[idx] = (p.R / 255f - 0.485f) / 0.229f;             // R
                result[plane + idx] = (p.G / 255f - 0.456f) / 0.224f;     // G
                result[2 * plane + idx] = (p.B / 255f - 0.406f) / 0.225f; // B
            }
        }

        return result;
    }
}
