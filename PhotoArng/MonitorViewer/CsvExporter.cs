using System.Text;

namespace MonitorViewer;

public static class CsvExporter
{
    public class MonitorRow
    {
        public bool IsNg { get; set; }
        public string FileName { get; set; } = "";
        public string PredictedCategory { get; set; } = "";
        public float Confidence { get; set; }
        public string TrimmingMethod { get; set; } = "";
        public int ScalePercent { get; set; }
        public int OnnxClassIndex { get; set; }
        public string OnnxClassName { get; set; } = "";
        public double TotalTimeMs { get; set; }
        public double TimeColorMs { get; set; }
        public double TimeBrightnessMs { get; set; }
        public double TimeCropMs { get; set; }
        public double TimeOnnxMs { get; set; }
    }

    public static void Export(List<MonitorRow> rows, string outputPath)
    {
        var sb = new StringBuilder();
        sb.AppendLine("NG,ファイル名,エンジン判定,信頼度,トリミング方式,スケール,ONNXクラスIndex,ONNXクラス名,処理時間_合計ms,処理時間_色目ms,処理時間_暗明ms,処理時間_切出ms,処理時間_ONNXms");

        foreach (var row in rows)
        {
            sb.AppendLine(string.Join(",",
                row.IsNg ? "NG" : "",
                Escape(row.FileName),
                Escape(row.PredictedCategory),
                row.Confidence.ToString("F4"),
                row.TrimmingMethod,
                row.ScalePercent,
                row.OnnxClassIndex,
                Escape(row.OnnxClassName),
                row.TotalTimeMs.ToString("F1"),
                row.TimeColorMs.ToString("F1"),
                row.TimeBrightnessMs.ToString("F1"),
                row.TimeCropMs.ToString("F1"),
                row.TimeOnnxMs.ToString("F1")
            ));
        }

        File.WriteAllText(outputPath, sb.ToString(), Encoding.UTF8);
    }

    private static string Escape(string value)
    {
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n'))
            return $"\"{value.Replace("\"", "\"\"")}\"";
        return value;
    }
}
