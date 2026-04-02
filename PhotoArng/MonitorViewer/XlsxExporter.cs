using ClosedXML.Excel;

namespace MonitorViewer;

public static class XlsxExporter
{
    public static void Export(List<CsvExporter.MonitorRow> rows, string outputPath, string trimmedFolder)
    {
        using var workbook = new XLWorkbook();
        var ws = workbook.Worksheets.Add("判定結果");

        // Header row
        string[] headers = { "NG", "トリミング画像", "ファイル名", "エンジン判定", "信頼度",
                             "トリミング方式", "スケール", "ONNXクラスIndex", "ONNXクラス名",
                             "処理時間_合計ms", "処理時間_色目ms", "処理時間_暗明ms", "処理時間_切出ms", "処理時間_ONNXms" };

        for (int c = 0; c < headers.Length; c++)
        {
            var cell = ws.Cell(1, c + 1);
            cell.Value = headers[c];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#E0E0E0");
        }

        // Column widths
        ws.Column(1).Width = 5;   // NG
        ws.Column(2).Width = 30;  // トリミング画像
        ws.Column(3).Width = 25;  // ファイル名
        ws.Column(4).Width = 12;  // エンジン判定
        ws.Column(5).Width = 10;  // 信頼度
        ws.Column(6).Width = 12;  // トリミング方式
        ws.Column(7).Width = 8;   // スケール
        ws.Column(8).Width = 14;  // ONNXクラスIndex
        ws.Column(9).Width = 14;  // ONNXクラス名
        ws.Column(10).Width = 14; // 処理時間_合計
        ws.Column(11).Width = 14; // 処理時間_色目
        ws.Column(12).Width = 14; // 処理時間_暗明
        ws.Column(13).Width = 14; // 処理時間_切出
        ws.Column(14).Width = 14; // 処理時間_ONNX

        // Data rows
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            int r = i + 2; // 1-based, skip header

            ws.Cell(r, 1).Value = row.IsNg ? "NG" : "";
            // Column 2 (image) handled below
            ws.Cell(r, 3).Value = row.FileName;
            ws.Cell(r, 4).Value = row.PredictedCategory;
            ws.Cell(r, 5).Value = Math.Round(row.Confidence, 4);
            ws.Cell(r, 6).Value = row.TrimmingMethod;
            ws.Cell(r, 7).Value = row.ScalePercent;
            ws.Cell(r, 8).Value = row.OnnxClassIndex;
            ws.Cell(r, 9).Value = row.OnnxClassName;
            ws.Cell(r, 10).Value = Math.Round(row.TotalTimeMs, 1);
            ws.Cell(r, 11).Value = Math.Round(row.TimeColorMs, 1);
            ws.Cell(r, 12).Value = Math.Round(row.TimeBrightnessMs, 1);
            ws.Cell(r, 13).Value = Math.Round(row.TimeCropMs, 1);
            ws.Cell(r, 14).Value = Math.Round(row.TimeOnnxMs, 1);

            // Row height for image visibility (170 pixels ≈ 127.5 points)
            ws.Row(r).Height = 127.5;

            // NG row highlight
            if (row.IsNg)
            {
                ws.Range(r, 1, r, headers.Length).Style.Fill.BackgroundColor = XLColor.FromHtml("#FFFFCC");
            }

            // Insert trimmed image
            var baseName = Path.GetFileNameWithoutExtension(row.FileName);
            var trimmedPath = Path.Combine(trimmedFolder, $"{baseName}_trimmed.png");
            if (File.Exists(trimmedPath))
            {
                try
                {
                    var picture = ws.AddPicture(trimmedPath);
                    picture.MoveTo(ws.Cell(r, 2));
                    picture.WithSize(160, 160);
                }
                catch
                {
                    ws.Cell(r, 2).Value = "(画像読込エラー)";
                }
            }
            else
            {
                ws.Cell(r, 2).Value = "(画像なし)";
            }
        }

        workbook.SaveAs(outputPath);
    }
}
