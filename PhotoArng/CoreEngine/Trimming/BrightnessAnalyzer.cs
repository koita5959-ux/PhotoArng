using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace CoreEngine.Trimming;

public class BrightnessAnalysisResult
{
    public (int X, int Y) FocusPoint { get; set; }
    public double CenterBrightness { get; set; }
    public double FocusBrightness { get; set; }
}

public class BrightnessAnalyzer
{
    private const int BlockSize = 64;

    public BrightnessAnalysisResult Analyze(Image<Rgba32> image)
    {
        int bw = (image.Width + BlockSize - 1) / BlockSize;
        int bh = (image.Height + BlockSize - 1) / BlockSize;

        var blocks = new (double Brightness, int Cx, int Cy)[bh, bw];

        for (int by = 0; by < bh; by++)
        {
            for (int bx = 0; bx < bw; bx++)
            {
                int x0 = bx * BlockSize;
                int y0 = by * BlockSize;
                int x1 = Math.Min(x0 + BlockSize, image.Width);
                int y1 = Math.Min(y0 + BlockSize, image.Height);

                double sum = 0;
                int count = 0;

                for (int y = y0; y < y1; y++)
                {
                    for (int x = x0; x < x1; x++)
                    {
                        var p = image[x, y];
                        sum += (0.299 * p.R + 0.587 * p.G + 0.114 * p.B) / 255.0;
                        count++;
                    }
                }

                blocks[by, bx] = (sum / count, (x0 + x1) / 2, (y0 + y1) / 2);
            }
        }

        // Center 50% region average brightness
        int cxStart = bw / 4, cxEnd = bw * 3 / 4;
        int cyStart = bh / 4, cyEnd = bh * 3 / 4;
        cxEnd = Math.Max(cxEnd, cxStart + 1);
        cyEnd = Math.Max(cyEnd, cyStart + 1);

        double centerSum = 0;
        int centerCount = 0;

        for (int by = cyStart; by < cyEnd; by++)
        {
            for (int bx = cxStart; bx < cxEnd; bx++)
            {
                centerSum += blocks[by, bx].Brightness;
                centerCount++;
            }
        }

        double centerBrightness = centerCount > 0 ? centerSum / centerCount : 0.5;

        // Find blocks most different from center brightness
        double maxDiff = 0;
        for (int by = 0; by < bh; by++)
            for (int bx = 0; bx < bw; bx++)
                maxDiff = Math.Max(maxDiff, Math.Abs(blocks[by, bx].Brightness - centerBrightness));

        double threshold = maxDiff * 0.6;

        double sumX = 0, sumY = 0, sumBr = 0;
        int outlierCount = 0;

        for (int by = 0; by < bh; by++)
        {
            for (int bx = 0; bx < bw; bx++)
            {
                double diff = Math.Abs(blocks[by, bx].Brightness - centerBrightness);
                if (diff >= threshold)
                {
                    sumX += blocks[by, bx].Cx;
                    sumY += blocks[by, bx].Cy;
                    sumBr += blocks[by, bx].Brightness;
                    outlierCount++;
                }
            }
        }

        (int fx, int fy) = outlierCount > 0
            ? ((int)(sumX / outlierCount), (int)(sumY / outlierCount))
            : (image.Width / 2, image.Height / 2);

        double focusBrightness = outlierCount > 0 ? sumBr / outlierCount : centerBrightness;

        return new BrightnessAnalysisResult
        {
            FocusPoint = (fx, fy),
            CenterBrightness = centerBrightness,
            FocusBrightness = focusBrightness
        };
    }
}
