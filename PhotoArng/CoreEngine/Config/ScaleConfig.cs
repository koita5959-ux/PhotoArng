using System.Text.Json;

namespace CoreEngine.Config;

public class ScaleConfig
{
    public int[] Scales { get; set; } = { 25, 50, 75, 100 };

    public static ScaleConfig Load(string path)
    {
        var json = File.ReadAllText(path);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        return new ScaleConfig
        {
            Scales = root.GetProperty("scales").EnumerateArray()
                .Select(e => e.GetInt32()).ToArray()
        };
    }
}
