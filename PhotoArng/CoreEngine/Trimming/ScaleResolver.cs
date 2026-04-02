namespace CoreEngine.Trimming;

public static class ScaleResolver
{
    public static int[] GetScales() => new[] { 25, 50, 75, 100 };

    public static int GetCropSize(int shortSide, int scalePercent)
        => Math.Max(224, shortSide * scalePercent / 100);
}
