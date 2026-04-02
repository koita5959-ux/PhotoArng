using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace CoreEngine.Axes;

public class OnnxResult
{
    public int TopClassIndex { get; set; }
    public float TopScore { get; set; }
    public List<(int ClassIndex, float Score)> Top5 { get; set; } = new();
}

public class OnnxAxis : IDisposable
{
    private readonly InferenceSession _session;
    private readonly string _inputName;

    public OnnxAxis(string modelPath)
    {
        _session = new InferenceSession(modelPath);
        _inputName = _session.InputMetadata.Keys.First();
    }

    public OnnxResult Run(float[] inputPixels)
    {
        var tensor = new DenseTensor<float>(inputPixels, new[] { 1, 3, 224, 224 });
        var inputs = new List<NamedOnnxValue>
        {
            NamedOnnxValue.CreateFromTensor(_inputName, tensor)
        };

        using var results = _session.Run(inputs);
        var output = results.First().AsEnumerable<float>().ToArray();

        // Apply softmax
        float maxVal = output.Max();
        var exps = output.Select(v => MathF.Exp(v - maxVal)).ToArray();
        float sumExp = exps.Sum();
        var probs = exps.Select(e => e / sumExp).ToArray();

        // Get top 5
        var top5 = probs
            .Select((score, index) => (index, score))
            .OrderByDescending(x => x.score)
            .Take(5)
            .ToList();

        return new OnnxResult
        {
            TopClassIndex = top5[0].index,
            TopScore = top5[0].score,
            Top5 = top5
        };
    }

    public void Dispose()
    {
        _session.Dispose();
        GC.SuppressFinalize(this);
    }
}
