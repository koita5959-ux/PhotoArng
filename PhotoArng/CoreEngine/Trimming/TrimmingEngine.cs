using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using CoreEngine.Axes;

namespace CoreEngine.Trimming;

public class TrimmingResult
{
    public string Method { get; set; } = "";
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
    /// SmartCrop: 短辺全体を使ったベースラインクロップ → 信頼度が低ければフォーカス点に寄る
    /// </summary>
    public TrimmingResult SmartCrop(
        Image<Rgba32> image,
        Func<float[], OnnxResult> runOnnx,
        Func<int, string> resolveCategory)
    {
        int shortSide = Math.Min(image.Width, image.Height);
        int longSide = Math.Max(image.Width, image.Height);
        bool isLandscape = image.Width >= image.Height;

        // Step 1: フォーカス点の取得
        var colorResult = _colorAnalyzer.Analyze(image);
        var brightnessResult = _brightnessAnalyzer.Analyze(image);
        var cp = colorResult.FocusPoint;
        var bp = brightnessResult.FocusPoint;

        // Step 2: ベースラインクロップ（短辺基準の正方形）
        float[] baselinePixels;

        if (image.Width == image.Height)
        {
            // 正方形: クロップ不要、リサイズのみ
            baselinePixels = ResizeFullImage(image);
        }
        else
        {
            // 長辺方向のフォーカス座標の平均
            int focusCoord = isLandscape
                ? (cp.X + bp.X) / 2
                : (cp.Y + bp.Y) / 2;

            int minCenter = shortSide / 2;
            int maxCenter = longSide - shortSide / 2;
            int center = Math.Clamp(focusCoord, minCenter, maxCenter);

            // 中心座標をCropAndNormalize用に設定
            int cx = isLandscape ? center : image.Width / 2;
            int cy = isLandscape ? image.Height / 2 : center;

            baselinePixels = CropAndNormalize(image, cx, cy, shortSide);
        }

        var baselineOnnx = runOnnx(baselinePixels);
        var baselineCategory = resolveCategory(baselineOnnx.TopClassIndex);

        // Step 3: 信頼度による寄り判定
        if (baselineOnnx.TopScore >= 0.5f)
        {
            return new TrimmingResult
            {
                Method = "S-base",
                ScalePercent = 100,
                Pixels = baselinePixels,
                OnnxClassIndex = baselineOnnx.TopClassIndex,
                OnnxScore = baselineOnnx.TopScore,
                Category = baselineCategory,
                BaselineClassIndex = baselineOnnx.TopClassIndex,
                BaselineScore = baselineOnnx.TopScore,
                BaselineCategory = baselineCategory,
                SelectionReason = "confidence_sufficient"
            };
        }

        // Step 4: 寄りクロップ
        int zoomSize = Math.Max(TargetSize, (int)(shortSide * 0.5));
        zoomSize = Math.Min(zoomSize, Math.Min(image.Width, image.Height));

        int zoomCx = (cp.X + bp.X) / 2;
        int zoomCy = (cp.Y + bp.Y) / 2;

        var zoomPixels = CropAndNormalize(image, zoomCx, zoomCy, zoomSize);
        var zoomOnnx = runOnnx(zoomPixels);
        var zoomCategory = resolveCategory(zoomOnnx.TopClassIndex);

        int zoomScalePercent = (int)Math.Round(100.0 * zoomSize / shortSide);

        if (zoomOnnx.TopScore > baselineOnnx.TopScore)
        {
            return new TrimmingResult
            {
                Method = "S-zoom",
                ScalePercent = zoomScalePercent,
                Pixels = zoomPixels,
                OnnxClassIndex = zoomOnnx.TopClassIndex,
                OnnxScore = zoomOnnx.TopScore,
                Category = zoomCategory,
                BaselineClassIndex = baselineOnnx.TopClassIndex,
                BaselineScore = baselineOnnx.TopScore,
                BaselineCategory = baselineCategory,
                SelectionReason = "zoom_improved"
            };
        }

        return new TrimmingResult
        {
            Method = "S-base",
            ScalePercent = 100,
            Pixels = baselinePixels,
            OnnxClassIndex = baselineOnnx.TopClassIndex,
            OnnxScore = baselineOnnx.TopScore,
            Category = baselineCategory,
            BaselineClassIndex = baselineOnnx.TopClassIndex,
            BaselineScore = baselineOnnx.TopScore,
            BaselineCategory = baselineCategory,
            SelectionReason = "zoom_not_better"
        };
    }

    // --- 以下は BatchExecutor 互換用に維持 ---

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

        double dist = Math.Sqrt(Math.Pow(cp.X - bp.X, 2) + Math.Pow(cp.Y - bp.Y, 2));
        double overlapThreshold = cropSize * 0.5;

        if (dist < overlapThreshold)
        {
            int mx = (cp.X + bp.X) / 2;
            int my = (cp.Y + bp.Y) / 2;
            candidates.Add((CropAndNormalize(image, mx, my, cropSize), mx, my));
        }
        else
        {
            candidates.Add((CropAndNormalize(image, cp.X, cp.Y, cropSize), cp.X, cp.Y));
            candidates.Add((CropAndNormalize(image, bp.X, bp.Y, cropSize), bp.X, bp.Y));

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
    /// 元画像全体を224×224にリサイズしてImageNet正規化する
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

        float[] result = new float[3 * TargetSize * TargetSize];
        int plane = TargetSize * TargetSize;

        for (int y = 0; y < TargetSize; y++)
        {
            for (int x = 0; x < TargetSize; x++)
            {
                var p = cropped[x, y];
                int idx = y * TargetSize + x;
                result[idx] = (p.R / 255f - 0.485f) / 0.229f;
                result[plane + idx] = (p.G / 255f - 0.456f) / 0.224f;
                result[2 * plane + idx] = (p.B / 255f - 0.406f) / 0.225f;
            }
        }

        return result;
    }
}
