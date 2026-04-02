using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace CoreEngine.Trimming;

public class ColorAnalysisResult
{
    public (int X, int Y) FocusPoint { get; set; }
    public Dictionary<string, double> GroupRatios { get; set; } = new();
    public string DominantGroup { get; set; } = "";
}

public class ColorAnalyzer
{
    private const int BlockSize = 64;

    private static readonly string[] GroupNames =
        { "無彩色系", "暖色系", "寒色系", "自然色系", "高彩度アクセント" };

    public ColorAnalysisResult Analyze(Image<Rgba32> image)
    {
        int bw = (image.Width + BlockSize - 1) / BlockSize;
        int bh = (image.Height + BlockSize - 1) / BlockSize;

        var blocks = new (float H, float S, float V, int Cx, int Cy)[bh, bw];

        for (int by = 0; by < bh; by++)
        {
            for (int bx = 0; bx < bw; bx++)
            {
                int x0 = bx * BlockSize;
                int y0 = by * BlockSize;
                int x1 = Math.Min(x0 + BlockSize, image.Width);
                int y1 = Math.Min(y0 + BlockSize, image.Height);

                double sumH = 0, sumS = 0, sumV = 0;
                int count = 0;

                for (int y = y0; y < y1; y++)
                {
                    for (int x = x0; x < x1; x++)
                    {
                        var p = image[x, y];
                        var (h, s, v) = RgbToHsv(p.R, p.G, p.B);
                        sumH += h;
                        sumS += s;
                        sumV += v;
                        count++;
                    }
                }

                blocks[by, bx] = (
                    (float)(sumH / count),
                    (float)(sumS / count),
                    (float)(sumV / count),
                    (x0 + x1) / 2,
                    (y0 + y1) / 2
                );
            }
        }

        // Classify each block into a color group
        var groupCounts = new Dictionary<string, int>();
        var blockGroups = new string[bh, bw];
        foreach (var g in GroupNames) groupCounts[g] = 0;

        for (int by = 0; by < bh; by++)
        {
            for (int bx = 0; bx < bw; bx++)
            {
                var b = blocks[by, bx];
                string group = ClassifyColorGroup(b.H, b.S, b.V);
                blockGroups[by, bx] = group;
                groupCounts[group]++;
            }
        }

        int totalBlocks = bh * bw;
        var groupRatios = groupCounts.ToDictionary(kv => kv.Key, kv => (double)kv.Value / totalBlocks);

        string dominant = groupCounts.MaxBy(kv => kv.Value).Key;

        // Find blocks that differ from the dominant group
        double sumX = 0, sumY = 0;
        int outlierCount = 0;

        for (int by = 0; by < bh; by++)
        {
            for (int bx = 0; bx < bw; bx++)
            {
                if (blockGroups[by, bx] != dominant)
                {
                    sumX += blocks[by, bx].Cx;
                    sumY += blocks[by, bx].Cy;
                    outlierCount++;
                }
            }
        }

        (int fx, int fy) = outlierCount > 0
            ? ((int)(sumX / outlierCount), (int)(sumY / outlierCount))
            : (image.Width / 2, image.Height / 2);

        return new ColorAnalysisResult
        {
            FocusPoint = (fx, fy),
            GroupRatios = groupRatios,
            DominantGroup = dominant
        };
    }

    private static string ClassifyColorGroup(float h, float s, float v)
    {
        // Low saturation → achromatic
        if (s < 0.15f) return "無彩色系";

        // High saturation accent
        if (s > 0.75f && v > 0.6f) return "高彩度アクセント";

        // Hue-based classification
        // Warm: red/orange/yellow (0-60, 330-360)
        if (h < 60 || h >= 330) return "暖色系";

        // Cool: blue/purple (210-330)
        if (h >= 210 && h < 330) return "寒色系";

        // Natural: green/yellow-green (60-210)
        return "自然色系";
    }

    private static (float H, float S, float V) RgbToHsv(byte r, byte g, byte b)
    {
        float rf = r / 255f, gf = g / 255f, bf = b / 255f;
        float max = Math.Max(rf, Math.Max(gf, bf));
        float min = Math.Min(rf, Math.Min(gf, bf));
        float delta = max - min;

        float h = 0;
        if (delta > 0.0001f)
        {
            if (max == rf) h = 60f * (((gf - bf) / delta) % 6f);
            else if (max == gf) h = 60f * (((bf - rf) / delta) + 2f);
            else h = 60f * (((rf - gf) / delta) + 4f);
        }
        if (h < 0) h += 360f;

        float s = max > 0.0001f ? delta / max : 0f;
        return (h, s, max);
    }
}
