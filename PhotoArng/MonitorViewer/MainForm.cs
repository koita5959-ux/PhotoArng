using CoreEngine.Classification;

namespace MonitorViewer;

public partial class MainForm : Form
{
    private static readonly string DesktopPath = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);

    private string _imagesFolder = "";
    private string _trimmedFolder = "";
    private readonly List<ImageCard> _cards = new();
    private CancellationTokenSource? _cts;

    public MainForm()
    {
        InitializeComponent();
    }

    private void BtnSelectFolder_Click(object? sender, EventArgs e)
    {
        using var dlg = new FolderBrowserDialog
        {
            Description = "画像フォルダを選択してください"
        };

        if (dlg.ShowDialog() != DialogResult.OK) return;

        _imagesFolder = dlg.SelectedPath;
        txtFolder.Text = _imagesFolder;

        var imageFiles = GetImageFiles(_imagesFolder);
        btnRunClassification.Enabled = imageFiles.Length > 0;
        statusLabel.Text = $"選択済み: {imageFiles.Length}枚の画像";

        if (imageFiles.Length == 0)
            MessageBox.Show("指定フォルダに画像ファイル(.jpg/.jpeg/.png/.webp)が見つかりません。",
                "情報", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private async void BtnRunClassification_Click(object? sender, EventArgs e)
    {
        var imageFiles = GetImageFiles(_imagesFolder);
        if (imageFiles.Length == 0) return;

        var (modelPath, categoryMapPath) = ResolveDataPaths();
        if (modelPath == null || categoryMapPath == null) return;

        // Create trimmed image output folder on desktop
        var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        _trimmedFolder = Path.Combine(DesktopPath, $"PhotoArng_trimmed_{timestamp}");
        Directory.CreateDirectory(_trimmedFolder);

        // Reset UI
        ClearCards();
        btnRunClassification.Enabled = false;
        btnSelectFolder.Enabled = false;
        btnExportCsv.Enabled = false;
        progressBar.Value = 0;
        progressBar.Maximum = imageFiles.Length;

        _cts = new CancellationTokenSource();
        var token = _cts.Token;

        try
        {
            statusLabel.Text = "判定実行中...";

            await Task.Run(() =>
            {
                // ONNX Runtimeがネイティブdllをカレントディレクトリから探すため、
                // exeのあるディレクトリに合わせる
                Environment.CurrentDirectory = AppContext.BaseDirectory;
                using var engine = new ClassificationEngine(modelPath, categoryMapPath);

                for (int i = 0; i < imageFiles.Length; i++)
                {
                    if (token.IsCancellationRequested) break;

                    var file = imageFiles[i];
                    ClassificationResult? result = null;
                    float[]? trimmedPixels = null;

                    try
                    {
                        result = engine.ClassifySmart(file, out trimmedPixels);

                        // Save trimmed 224x224 image
                        if (trimmedPixels != null)
                        {
                            var baseName = Path.GetFileNameWithoutExtension(file);
                            var trimmedPath = Path.Combine(_trimmedFolder, $"{baseName}_trimmed.png");
                            ClassificationEngine.SaveTrimmedImage(trimmedPixels, trimmedPath);
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"Error classifying {file}: {ex.Message}");
                    }

                    var idx = i;
                    this.Invoke(() =>
                    {
                        if (result != null)
                            AddCard(file, result);

                        progressBar.Value = idx + 1;
                        lblProgress.Text = $"{idx + 1}/{imageFiles.Length}枚";
                        UpdateNgCount();
                    });
                }
            }, token);

            statusLabel.Text = $"判定完了: {_cards.Count}枚 (トリミング画像: {_trimmedFolder})";
            btnExportCsv.Enabled = _cards.Count > 0;
        }
        catch (OperationCanceledException)
        {
            statusLabel.Text = "判定がキャンセルされました";
        }
        catch (Exception ex)
        {
            var detail = ex.InnerException != null
                ? $"{ex.Message}\n\n内部例外:\n{ex.InnerException}"
                : ex.ToString();
            MessageBox.Show($"判定実行エラー:\n{detail}", "エラー",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            statusLabel.Text = "エラーが発生しました";
        }
        finally
        {
            btnRunClassification.Enabled = true;
            btnSelectFolder.Enabled = true;
            _cts?.Dispose();
            _cts = null;
        }
    }

    private void AddCard(string imagePath, ClassificationResult result)
    {
        double totalTime = result.TimingMs.Values.Sum();
        var card = new ImageCard(imagePath, result.PredictedCategory, result.Confidence,
            result.OnnxTopClassIndex, result.OnnxTopClassName, totalTime,
            result.TimingMs.GetValueOrDefault("色目"),
            result.TimingMs.GetValueOrDefault("暗明"),
            result.TimingMs.GetValueOrDefault("切出"),
            result.TimingMs.GetValueOrDefault("ONNX"),
            result.TrimmingMethod, result.ScalePercent);
        card.NgChanged += (_, _) => UpdateNgCount();
        _cards.Add(card);
        flowCards.Controls.Add(card);
    }

    private void UpdateNgCount()
    {
        int ng = _cards.Count(c => c.IsNg);
        lblNgCount.Text = $"NG: {ng}/{_cards.Count}枚";
    }

    private void ClearCards()
    {
        foreach (var card in _cards)
            card.Dispose();
        _cards.Clear();
        flowCards.Controls.Clear();
        lblNgCount.Text = "";
    }

    private void BtnExportCsv_Click(object? sender, EventArgs e)
    {
        if (_cards.Count == 0)
        {
            MessageBox.Show("判定結果がありません。", "情報", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var monitorName = txtMonitorName.Text.Trim();
        if (string.IsNullOrEmpty(monitorName))
        {
            MessageBox.Show("モニター名を入力してください。", "入力エラー",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            txtMonitorName.Focus();
            return;
        }

        var rows = _cards.Select(c => new CsvExporter.MonitorRow
        {
            IsNg = c.IsNg,
            FileName = c.FileName,
            PredictedCategory = c.PredictedCategory,
            Confidence = c.Confidence,
            TrimmingMethod = c.TrimmingMethod,
            ScalePercent = c.ScalePercent,
            OnnxClassIndex = c.OnnxClassIndex,
            OnnxClassName = c.OnnxClassName,
            TotalTimeMs = c.TotalTimeMs,
            TimeColorMs = c.TimeColorMs,
            TimeBrightnessMs = c.TimeBrightnessMs,
            TimeCropMs = c.TimeCropMs,
            TimeOnnxMs = c.TimeOnnxMs
        }).ToList();

        var csvTimestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var outputFileName = $"monitor_{monitorName}_{csvTimestamp}.csv";
        var outputPath = Path.Combine(DesktopPath, outputFileName);

        var xlsxFileName = $"monitor_{monitorName}_{csvTimestamp}.xlsx";
        var xlsxPath = Path.Combine(DesktopPath, xlsxFileName);

        try
        {
            CsvExporter.Export(rows, outputPath);
            XlsxExporter.Export(rows, xlsxPath, _trimmedFolder);
            MessageBox.Show($"CSV出力完了:\n{outputPath}\n\nExcel出力完了:\n{xlsxPath}", "完了",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            statusLabel.Text = $"出力完了: {outputFileName} / {xlsxFileName}";
        }
        catch (Exception ex)
        {
            MessageBox.Show($"出力エラー: {ex.Message}", "エラー",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private (string? modelPath, string? categoryMapPath) ResolveDataPaths()
    {
        var baseDir = AppContext.BaseDirectory;

        var modelPath = Path.Combine(baseDir, "Models", "mobilenetv2-7.onnx");
        var categoryMapPath = Path.Combine(baseDir, "Config", "CategoryMap.json");

        if (File.Exists(modelPath) && File.Exists(categoryMapPath))
            return (modelPath, categoryMapPath);

        var solutionDir = FindSolutionDir(baseDir);
        if (solutionDir != null)
        {
            modelPath = Path.Combine(solutionDir, "Data", "Models", "mobilenetv2-7.onnx");
            categoryMapPath = Path.Combine(solutionDir, "Data", "Config", "CategoryMap.json");

            if (File.Exists(modelPath) && File.Exists(categoryMapPath))
                return (modelPath, categoryMapPath);
        }

        MessageBox.Show(
            "ONNXモデルまたはCategoryMap.jsonが見つかりません。\n" +
            $"検索パス:\n  {Path.Combine(baseDir, "Models")}\n  {Path.Combine(solutionDir ?? baseDir, "Data", "Models")}",
            "エラー", MessageBoxButtons.OK, MessageBoxIcon.Error);
        return (null, null);
    }

    private static string? FindSolutionDir(string startDir)
    {
        var dir = startDir;
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir, "PhotoArng.sln")))
                return dir;
            dir = Path.GetDirectoryName(dir);
        }
        return null;
    }

    private static string[] GetImageFiles(string folder)
    {
        if (!Directory.Exists(folder)) return Array.Empty<string>();
        return Directory.GetFiles(folder)
            .Where(f =>
            {
                var ext = Path.GetExtension(f).ToLowerInvariant();
                return ext is ".jpg" or ".jpeg" or ".png" or ".webp";
            })
            .OrderBy(f => f)
            .ToArray();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _cts?.Cancel();
        ClearCards();
        base.OnFormClosing(e);
    }
}
