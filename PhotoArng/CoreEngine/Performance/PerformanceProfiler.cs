using System.Diagnostics;

namespace CoreEngine.Performance;

public class PerformanceProfiler
{
    private readonly Dictionary<string, Stopwatch> _watches = new();
    private readonly Dictionary<string, double> _timings = new();

    public void Start(string phaseName)
    {
        var sw = new Stopwatch();
        _watches[phaseName] = sw;
        sw.Start();
    }

    public void Stop(string phaseName)
    {
        if (_watches.TryGetValue(phaseName, out var sw))
        {
            sw.Stop();
            _timings[phaseName] = sw.Elapsed.TotalMilliseconds;
        }
    }

    public Dictionary<string, double> GetTimings() => new(_timings);

    public void Reset()
    {
        _watches.Clear();
        _timings.Clear();
    }
}
