using CoreEngine.Classification;

namespace TestRunner;

class Program
{
    static int Main(string[] args)
    {
        string? imagesPath = null;
        string? outputPath = null;
        bool batchMode = args.Contains("--batch");

        // Parse arguments: --images <path> --output <path> [--batch]
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "--images") imagesPath = args[i + 1];
            if (args[i] == "--output") outputPath = args[i + 1];
        }

        // Defaults: relative to solution root
        var baseDir = AppContext.BaseDirectory;
        var solutionDir = FindSolutionDir(baseDir);

        imagesPath ??= Path.Combine(solutionDir, "Data", "TestImages");
        outputPath ??= Path.Combine(solutionDir, "Output");

        var modelPath = Path.Combine(solutionDir, "Data", "Models", "mobilenetv2-7.onnx");
        var categoryMapPath = Path.Combine(solutionDir, "Data", "Config", "CategoryMap.json");
        var humanLabelPath = Path.Combine(solutionDir, "Data", "Labels", "HumanLabel.json");

        Console.WriteLine("=== PhotoArng コア検証 TestRunner ===");
        Console.WriteLine($"モード: {(batchMode ? "BatchExecutor（16パターン総当たり）" : "SmartCrop")}");
        Console.WriteLine($"画像フォルダ: {imagesPath}");
        Console.WriteLine($"出力フォルダ: {outputPath}");
        Console.WriteLine();

        if (!Directory.Exists(imagesPath))
        {
            Console.WriteLine($"エラー: 画像フォルダが見つかりません: {imagesPath}");
            Console.WriteLine("--images オプションで画像フォルダを指定してください。");
            return 1;
        }

        if (!File.Exists(modelPath))
        {
            Console.WriteLine($"エラー: ONNXモデルが見つかりません: {modelPath}");
            Console.WriteLine("Data\\Models\\mobilenetv2-7.onnx を配置してください。");
            return 1;
        }

        if (!File.Exists(categoryMapPath))
        {
            Console.WriteLine($"エラー: CategoryMap.jsonが見つかりません: {categoryMapPath}");
            return 1;
        }

        Directory.CreateDirectory(outputPath);

        var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");

        using var engine = new ClassificationEngine(modelPath, categoryMapPath);

        if (batchMode)
        {
            var executor = new BatchExecutor(engine);
            var results = executor.ExecuteAll(imagesPath);

            if (results.Count == 0)
            {
                Console.WriteLine("処理結果が0件です。画像ファイルを確認してください。");
                return 1;
            }

            var reportGen = new ReportGenerator(humanLabelPath);

            var csvPath = Path.Combine(outputPath, $"result_{timestamp}.csv");
            reportGen.GenerateCsv(results, csvPath);
            Console.WriteLine($"CSV出力: {csvPath}");

            var summaryPath = Path.Combine(outputPath, $"summary_{timestamp}.txt");
            reportGen.GenerateSummary(results, summaryPath);
            Console.WriteLine($"サマリ出力: {summaryPath}");
        }
        else
        {
            var smartExecutor = new SmartCropExecutor(engine);
            var results = smartExecutor.ExecuteAll(imagesPath);

            if (results.Count == 0)
            {
                Console.WriteLine("処理結果が0件です。画像ファイルを確認してください。");
                return 1;
            }

            var csvPath = Path.Combine(outputPath, $"smart_{timestamp}.csv");
            smartExecutor.GenerateCsv(results, csvPath, humanLabelPath);
            Console.WriteLine($"CSV出力: {csvPath}");

            var summaryPath = Path.Combine(outputPath, $"smart_summary_{timestamp}.txt");
            smartExecutor.GenerateSummary(results, summaryPath);
            Console.WriteLine($"サマリ出力: {summaryPath}");
        }

        Console.WriteLine();
        Console.WriteLine("完了しました。");
        return 0;
    }

    private static string FindSolutionDir(string startDir)
    {
        var dir = startDir;
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir, "PhotoArng.sln")))
                return dir;
            dir = Path.GetDirectoryName(dir);
        }
        return Path.GetFullPath(Path.Combine(startDir, "..", "..", "..", ".."));
    }
}
