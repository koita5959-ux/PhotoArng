namespace CoreEngine.Classification;

public class ClassificationResult
{
    public string FileName { get; set; } = "";
    public string TrimmingMethod { get; set; } = "";
    public int ScalePercent { get; set; }
    public string PredictedCategory { get; set; } = "";
    public float Confidence { get; set; }
    public int OnnxTopClassIndex { get; set; }
    public string OnnxTopClassName { get; set; } = "";
    public Dictionary<string, float> AxisScores { get; set; } = new();
    public Dictionary<string, double> TimingMs { get; set; } = new();

    // ベースライン判定の結果（元画像全体でのONNX判定）
    public string BaselineCategory { get; set; } = "";
    public float BaselineConfidence { get; set; }
    public int BaselineClassIndex { get; set; }

    // 自動選択の選定理由
    public string SelectionReason { get; set; } = "";  // "baseline_match" / "baseline_override" / "highest_confidence"
}
