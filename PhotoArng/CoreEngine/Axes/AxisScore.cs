namespace CoreEngine.Axes;

public class AxisScore
{
    public string AxisName { get; set; } = "";
    public float Score { get; set; }
    public float Weight { get; set; }
    public float WeightedScore => Score * Weight;
}
