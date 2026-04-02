using System.Text.Json;

namespace CoreEngine.Config;

public class WeightConfig
{
    public string Name { get; set; } = "default";
    public Dictionary<string, float> Weights { get; set; } = new();

    public static WeightConfig Load(string path)
    {
        var json = File.ReadAllText(path);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var config = new WeightConfig
        {
            Name = root.GetProperty("name").GetString() ?? "default"
        };

        foreach (var prop in root.GetProperty("weights").EnumerateObject())
        {
            config.Weights[prop.Name] = prop.Value.GetSingle();
        }

        return config;
    }
}
