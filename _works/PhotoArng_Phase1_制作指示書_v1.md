# PhotoArng コア検証 Phase 1 制作指示書

**バージョン：v1.0**
**作成日：2026年3月31日**
**作成：C#開発プロジェクト**
**参照：PhotoArng_コア検証企画書_v0.4**

---

## 本書の位置づけ

本書はClaudeCodeへの制作指示書である。企画書v0.4のPhase 1全体（エンジン＋テストランナー＋モニタービューアー＋インストーラー）を一括で実装する。

---

## 1. プロジェクト構成

### 1-1. ルートパス

```
C:\Users\PC\Desktop\PhotoArng_app\PhotoArng\
```

VSCodeで `PhotoArng` フォルダを開いてClaudeCodeを実行する。

### 1-2. フォルダ構造（新規作成）

```
PhotoArng\
├── PhotoArng.sln                          ← ソリューションファイル
├── CoreEngine\                            ← 分類エンジン（クラスライブラリ）
│   ├── CoreEngine.csproj
│   ├── Trimming\
│   │   ├── TrimmingEngine.cs              ← トリミング位置決定の司令塔
│   │   ├── ColorAnalyzer.cs               ← HSV色目分析
│   │   ├── BrightnessAnalyzer.cs          ← 暗明分析
│   │   └── ScaleResolver.cs               ← 切り出しスケール決定
│   ├── Axes\
│   │   ├── OnnxAxis.cs                    ← ONNX判定軸
│   │   └── AxisScore.cs                   ← 軸スコアモデル
│   ├── Classification\
│   │   ├── ClassificationEngine.cs        ← 多軸合議の司令塔（Phase1はONNX単軸）
│   │   └── ClassificationResult.cs        ← 判定結果モデル
│   ├── Config\
│   │   ├── WeightConfig.cs                ← 重み設定クラス
│   │   └── ScaleConfig.cs                 ← スケール設定クラス
│   └── Performance\
│       └── PerformanceProfiler.cs         ← 工程別処理時間計測
├── TestRunner\                            ← バッチ検証実行（コンソールアプリ）
│   ├── TestRunner.csproj
│   ├── Program.cs                         ← エントリポイント
│   ├── BatchExecutor.cs                   ← 全パターン一括実行
│   └── ReportGenerator.cs                 ← CSV＋テキストレポート出力
├── MonitorViewer\                         ← モニター評価ビューアー（Windows Formsアプリ）
│   ├── MonitorViewer.csproj
│   ├── Program.cs
│   ├── MainForm.cs                        ← 画像一覧＋NG入力画面
│   └── CsvExporter.cs                     ← NG判定結果CSV出力
├── Data\
│   ├── Models\
│   │   └── mobilenetv2-7.onnx             ← 【手動配置済み・ルートからコピー】
│   ├── Config\
│   │   ├── WeightConfig_default.json      ← デフォルト重み設定
│   │   ├── ScaleConfig.json               ← スケール設定（25/50/75/100%）
│   │   └── CategoryMap.json               ← 1000クラス→5カテゴリ対応表
│   ├── Labels\
│   │   └── HumanLabel.json                ← 正解ラベル（空テンプレート）
│   └── TestImages\                        ← 【テスト画像はユーザーが手動配置】
│       └── (50枚の画像ファイル)
├── Output\                                ← 検証結果出力先
│   └── (実行時に自動生成)
├── publish\                               ← publish出力先
├── installer\                             ← インストーラー出力先
└── _works\                                ← 作業資料（既存の_workをここに統合可能）
```

### 1-3. 技術環境

| 項目 | 内容 |
|------|------|
| 言語 | C# / .NET 8.0 |
| フレームワーク | Windows Forms（MonitorViewer）、Console（TestRunner） |
| 画像処理 | SixLabors.ImageSharp（NuGet） |
| ONNX推論 | Microsoft.ML.OnnxRuntime（NuGet） |
| データ形式 | JSON（System.Text.Json） |
| ビルド | dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true |
| インストーラー | Inno Setup（MonitorViewer用） |
| 対象OS | Windows 10（モニター参加者環境） |

### 1-4. NuGetパッケージ

**CoreEngine.csproj**
```xml
<PackageReference Include="SixLabors.ImageSharp" Version="3.*" />
<PackageReference Include="Microsoft.ML.OnnxRuntime" Version="1.*" />
```

**TestRunner.csproj** — CoreEngineをプロジェクト参照
**MonitorViewer.csproj** — CoreEngineをプロジェクト参照せず独立（判定結果CSVを読むだけ）

### 1-5. ONNXモデルの配置

`mobilenetv2-7.onnx` は既にルート（`C:\Users\PC\Desktop\PhotoArng_app\`）にダウンロード済み。
ClaudeCodeは `Data\Models\` フォルダを作成し、csprojで以下を設定すること：

```xml
<ItemGroup>
  <None Include="..\Data\Models\mobilenetv2-7.onnx" CopyToOutputDirectory="PreserveNewest" Link="Models\mobilenetv2-7.onnx" />
</ItemGroup>
```

ユーザーがルートからコピーする。制作指示書の手順に含める必要はない。

---

## 2. CoreEngine（分類エンジン）

### 2-1. トリミングエンジン — TrimmingEngine.cs

4つのトリミング方式を実装する。入力は画像パスと切り出しスケール、出力は224×224のRGB float配列。

**方式A：中央トリミング（ベースライン）**
短辺を基準にスケール比率で正方形を算出し、画像中央から切り出し。224×224にリサイズ。

**方式B：色目ベース**
ColorAnalyzerが返す「異質色領域の重心座標」を中心に切り出し。

**方式C：暗明ベース**
BrightnessAnalyzerが返す「異質明度領域の重心座標」を中心に切り出し。

**方式D：色目＋暗明統合**
色目と暗明の候補を照合。重なれば1候補、重ならなければ2〜3候補を生成し、それぞれONNX判定して最も信頼度スコアが高い位置を採用。

**共通仕様：**
- 切り出し領域が画像外にはみ出す場合はクランプ（端に寄せる）
- リサイズは ImageSharp の Resize（Lanczos3）
- スケールは ScaleResolver から取得（25/50/75/100%の固定値）

### 2-2. ColorAnalyzer.cs

画像をブロック分割（64×64ピクセル単位）し、各ブロックのHSV平均を算出。

1. 画像全体の支配的な色グループを特定（企画書の5グループ：無彩色系・暖色系・寒色系・自然色系・高彩度アクセント）
2. 支配色と異なるグループに属するブロックを抽出
3. 異質色ブロック群の重心座標を返す

合議スコア用にも使えるよう、色グループ別の面積比も返す。

```csharp
public class ColorAnalysisResult
{
    public (int X, int Y) FocusPoint { get; set; }        // 異質色領域の重心
    public Dictionary<string, double> GroupRatios { get; set; } // 色グループ別面積比
    public string DominantGroup { get; set; }              // 支配色グループ名
}
```

### 2-3. BrightnessAnalyzer.cs

画像をブロック分割し、各ブロックの平均輝度を算出。

1. 画像中心付近（中央50%領域）の平均輝度を基準値とする
2. 基準値から最も離れた輝度を持つブロック群を抽出
3. 異質明度ブロック群の重心座標を返す

```csharp
public class BrightnessAnalysisResult
{
    public (int X, int Y) FocusPoint { get; set; }  // 異質明度領域の重心
    public double CenterBrightness { get; set; }     // 中心領域の平均輝度
    public double FocusBrightness { get; set; }      // 注目領域の平均輝度
}
```

### 2-4. ScaleResolver.cs

Phase 1は固定スケールのみ。4段階の値を返す。

```csharp
public static class ScaleResolver
{
    public static int[] GetScales() => new[] { 25, 50, 75, 100 };

    public static int GetCropSize(int shortSide, int scalePercent)
        => Math.Max(224, shortSide * scalePercent / 100);
}
```

### 2-5. OnnxAxis.cs

MobileNetV2のONNX推論を実行する。

**入力：** 224×224のRGB float配列（NCHW形式、ImageNet正規化済み）
**出力：** 1000クラスのスコア配列

ImageNet正規化：
- R: (pixel / 255.0 - 0.485) / 0.229
- G: (pixel / 255.0 - 0.456) / 0.224
- B: (pixel / 255.0 - 0.406) / 0.225

Softmaxを適用して確率に変換し、Top-5のクラスインデックスとスコアを返す。

```csharp
public class OnnxResult
{
    public int TopClassIndex { get; set; }
    public float TopScore { get; set; }
    public List<(int ClassIndex, float Score)> Top5 { get; set; }
}
```

OnnxRuntimeのセッションは使い回す（コンストラクタでロード、IDisposable実装）。

### 2-6. ClassificationEngine.cs

Phase 1はONNX単軸のみ。CategoryMap.jsonを使って1000クラスのインデックスを5カテゴリに変換。

```csharp
public class ClassificationEngine : IDisposable
{
    public ClassificationResult Classify(string imagePath, string trimmingMethod, int scalePercent)
    {
        // 1. TrimmingEngineで224×224を切り出し
        // 2. OnnxAxisで推論
        // 3. CategoryMapで5カテゴリに変換
        // 4. PerformanceProfilerで工程別時間を記録
        // 5. ClassificationResultを返す
    }
}
```

### 2-7. ClassificationResult.cs

```csharp
public class ClassificationResult
{
    public string FileName { get; set; }
    public string TrimmingMethod { get; set; }          // A/B/C/D
    public int ScalePercent { get; set; }                // 25/50/75/100
    public string PredictedCategory { get; set; }       // 5カテゴリのいずれか
    public float Confidence { get; set; }               // 信頼度（Softmax後のTop1スコア）
    public int OnnxTopClassIndex { get; set; }          // ImageNet 1000クラスのインデックス
    public string OnnxTopClassName { get; set; }        // ImageNetクラス名
    public Dictionary<string, float> AxisScores { get; set; }  // 軸別スコア（Phase1はONNXのみ）
    public Dictionary<string, double> TimingMs { get; set; }   // 工程別処理時間（ms）
}
```

### 2-8. PerformanceProfiler.cs

Stopwatchベースの工程別計測。

```csharp
public class PerformanceProfiler
{
    public void Start(string phaseName);
    public void Stop(string phaseName);
    public Dictionary<string, double> GetTimings();  // ms単位
    public void Reset();
}
```

### 2-9. CategoryMap.json

ImageNetの1000クラスを5カテゴリ（建物・人物・食べ物・動物・その他）に対応付けるJSONファイル。

```json
{
  "categories": ["建物", "人物", "食べ物", "動物", "その他"],
  "mapping": {
    "0": "その他",
    "1": "動物",
    "2": "動物",
    ...
    "999": "その他"
  }
}
```

**ClaudeCodeへの指示：** ImageNetの1000クラスをすべて5カテゴリに振り分けたCategoryMap.jsonを生成すること。判断基準は以下の通り：
- 建物：教会、城、灯台、橋、ビル等の建造物
- 人物：人が主役になりやすいクラス（ただしImageNetには「人物」カテゴリが少ないため、衣服・スポーツ用品等を含める）
- 食べ物：食品、料理、飲料、食器
- 動物：動物全般（哺乳類、鳥類、爬虫類、魚類、昆虫）
- その他：上記に当てはまらないもの（車両、家電、楽器、自然風景等）

### 2-10. WeightConfig / ScaleConfig

**WeightConfig_default.json：**
```json
{
  "name": "default",
  "weights": {
    "onnx": 1.0,
    "color": 0.0,
    "face": 0.0,
    "edge": 0.0,
    "learning": 0.0
  }
}
```

Phase 1はONNX単軸なので他の重みは0。Phase 2以降で色分析等を追加するときに重みを設定する。

**ScaleConfig.json：**
```json
{
  "scales": [25, 50, 75, 100]
}
```

---

## 3. TestRunner（バッチ検証実行）

### 3-1. 実行方法

```
dotnet run --project TestRunner -- --images "C:\path\to\TestImages" --output "C:\path\to\Output"
```

引数なしの場合は `Data\TestImages\` と `Output\` をデフォルトで使用。

### 3-2. BatchExecutor.cs

方式4種×スケール4段階＝16パターンを一括実行。

1. TestImagesフォルダ内の画像ファイル（.jpg/.jpeg/.png）を列挙
2. 16パターンそれぞれで全画像を処理
3. 結果をList\<ClassificationResult\>に蓄積
4. ReportGeneratorに渡す

コンソールに進捗を表示：`[方式A/25%] 1/50 処理中: sample001.jpg (150ms)`

### 3-3. ReportGenerator.cs

**CSV出力（result_YYYYMMDD_HHmmss.csv）：**

企画書セクション6-5のフォーマットに準拠。Phase 1時点ではモニター列は空。

| 列名 | 内容 |
|------|------|
| ファイル名 | 画像ファイル名 |
| ソース種別 | HumanLabel.jsonから取得（未設定なら空） |
| 自由記述 | HumanLabel.jsonから取得（未設定なら空） |
| トリミング方式 | A/B/C/D |
| スケール | 25/50/75/100 |
| エンジン判定 | 5カテゴリのいずれか |
| ONNXクラス名 | ImageNetクラス名 |
| ONNXスコア | Top1のSoftmaxスコア |
| 色分析スコア | （Phase1は空） |
| 顔検出スコア | （Phase1は空） |
| エッジスコア | （Phase1は空） |
| 学習スコア | （Phase1は空） |
| 信頼度 | 総合信頼度 |
| 処理時間_色目ms | 工程別 |
| 処理時間_暗明ms | 工程別 |
| 処理時間_切出ms | 工程別 |
| 処理時間_ONNXms | 工程別 |
| 処理時間_合計ms | 合計 |
| モニターA | （空） |
| モニターB | （空） |
| モニターC | （空） |
| モニターD | （空） |
| NG数 | （空） |

**テキストレポート（summary_YYYYMMDD_HHmmss.txt）：**

16パターンの比較マトリクスを見やすく出力。

```
=== PhotoArng コア検証 Phase 1 結果サマリ ===
実行日時: 2026-04-01 14:30:00
画像数: 50枚

--- 方式×スケール別 平均信頼度 ---
         25%    50%    75%    100%
方式A    0.45   0.52   0.48   0.41
方式B    0.55   0.63   0.51   0.42
方式C    0.50   0.58   0.49   0.40
方式D    0.60   0.68   0.55   0.43

--- 方式×スケール別 平均処理時間(ms) ---
         25%    50%    75%    100%
方式A    95     98     102    110
方式B    120    125    130    135
方式C    110    115    120    125
方式D    155    165    175    185

--- カテゴリ別判定分布（方式D/50%の場合）---
建物: 8枚 (16%)
人物: 12枚 (24%)
食べ物: 7枚 (14%)
動物: 10枚 (20%)
その他: 13枚 (26%)
```

### 3-4. HumanLabel.json（テンプレート）

ユーザーが手動で埋めるテンプレート。ClaudeCodeは空テンプレートを生成。

```json
{
  "labels": [
    {
      "fileName": "",
      "source": "",
      "freeDescription": "",
      "mappedCategory": ""
    }
  ]
}
```

---

## 4. MonitorViewer（モニター評価ビューアー）

### 4-1. 概要

モニター参加者のPCにインストールするWindows Formsアプリ。エンジンは含まない。TestRunnerが出力したCSVと画像フォルダを読み込み、分類結果を画像と一緒に表示し、NG判定を入力してCSVに書き出す。

**PhotoArng本体への展開パス：** このビューアーの「画像一覧＋判定結果表示＋訂正入力」のUI構造は、将来PhotoArng本体の訂正UIにそのまま発展させる。

### 4-2. 起動と入力

起動時にフォルダ選択ダイアログを表示。ユーザーは「検証結果フォルダ」を選択する。このフォルダには以下が含まれている前提：

```
検証結果フォルダ\
├── result_YYYYMMDD_HHmmss.csv    ← TestRunnerの出力CSV
└── images\                        ← テスト画像のコピー
    ├── sample001.jpg
    ├── sample002.jpg
    └── ...
```

西村さんがTestRunnerの結果と画像をまとめてモニターに渡す運用。

### 4-3. 画面レイアウト

```
┌─────────────────────────────────────────────────┐
│ PhotoArng モニター評価ビューアー                │
├─────────────────────────────────────────────────┤
│                                                 │
│  フォルダ: [C:\Users\...\検証結果]  [選択]      │
│  方式: [▼ 方式D]  スケール: [▼ 50%]            │
│  モニター名: [________]                         │
│                                                 │
│  ┌─ DataGridView ─────────────────────────────┐│
│  │ □  | サムネイル | ファイル名  | 判定   | 信頼度│
│  │ ☑  | [img]     | sample001  | 人物   | 0.82 │
│  │ □  | [img]     | sample002  | 建物   | 0.65 │
│  │ □  | [img]     | sample003  | 食べ物 | 0.43 │
│  │ ...                                        │
│  └────────────────────────────────────────────┘│
│                                                 │
│  ☑をつけた写真 = NG（分類が間違っている）       │
│                                                 │
│  [CSV出力]   選択中: 方式D/50% NG: 3/50枚       │
│                                                 │
├─────────────────────────────────────────────────┤
│ 準備完了                                        │
└─────────────────────────────────────────────────┘
```

### 4-4. 機能仕様

**方式・スケール選択（ComboBox）：** CSVに含まれる16パターンのうち、表示するパターンを選択。切り替えるとDataGridViewが更新される。

**サムネイル列：** DataGridViewに画像サムネイル（60×60程度）を表示。画像はimagesフォルダから読み込み。

**チェックボックス列：** NG判定用。チェックを入れた行が「NGと判断した写真」。企画書の設計思想「NGだけ入力、OKには何もしない」に準拠。

**モニター名入力：** TextBoxでモニター名を入力。CSV出力時のファイル名と列名に使用。

**CSV出力ボタン：** クリックすると以下のCSVを出力。

`monitor_[モニター名]_[方式]_[スケール]_YYYYMMDD.csv`

| ファイル名 | 判定 | NG |
|-----------|------|-----|
| sample001.jpg | 人物 | NG |
| sample002.jpg | 建物 | OK |
| sample003.jpg | 食べ物 | NG |

### 4-5. 技術的注意

- DataGridViewのサムネイル表示はCellPaintingイベントで描画するか、DataGridViewImageColumnを使用
- 画像の読み込みはメモリ効率を考慮し、サムネイルサイズにリサイズしてからDataGridViewに設定
- 大量画像でもスクロールが快適に動くよう、仮想モード（VirtualMode）の採用を検討

---

## 5. インストーラー（MonitorViewer用）

### 5-1. Inno Setup構成

DesktopKitと同じパイプライン。MonitorViewerのみをインストール対象とする。

**setup.iss の要件：**

| 項目 | 値 |
|------|-----|
| AppName | PhotoArng モニター評価ビューアー |
| AppVersion | 1.0.0 |
| AppPublisher | 便利アプリシリーズ |
| DefaultDirName | {autopf}\PhotoArng_Monitor |
| DefaultGroupName | PhotoArng |
| OutputBaseFilename | PhotoArng_Monitor_Setup_v1.00 |
| SetupIconFile | （アイコンがあれば指定） |

### 5-2. publish → インストーラーの流れ

```
dotnet publish MonitorViewer -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o publish
```

publishフォルダの中身をInno Setupで固める。`build.bat` も作成すること。

---

## 6. 実装順序

ClaudeCodeは以下の順序で実装すること。各ステップでビルド確認を行う。

**Step 1：ソリューション＋プロジェクト骨格**
- PhotoArng.slnの作成
- CoreEngine（クラスライブラリ）、TestRunner（コンソール）、MonitorViewer（WinForms）の3プロジェクト作成
- NuGetパッケージの追加
- Data フォルダ構造の作成
- `dotnet build` が通ることを確認

**Step 2：CategoryMap.json生成**
- ImageNet 1000クラス→5カテゴリの対応表を生成
- JSON形式で Data\Config\ に出力

**Step 3：CoreEngine実装**
- PerformanceProfiler → ScaleResolver → ColorAnalyzer → BrightnessAnalyzer → TrimmingEngine → OnnxAxis → ClassificationEngine の順で実装
- 各クラスの単体動作確認（コンソール出力で確認可能な範囲）

**Step 4：TestRunner実装**
- BatchExecutor → ReportGenerator → Program.cs の順
- Data\TestImages\ にテスト画像がなくてもビルドが通り、画像なしのエラーメッセージが出ることを確認

**Step 5：MonitorViewer実装**
- MainForm.cs（画面レイアウト＋CSV読み込み＋サムネイル表示＋NG入力＋CSV出力）
- CsvExporter.cs

**Step 6：設定ファイル＋テンプレート**
- WeightConfig_default.json、ScaleConfig.json、HumanLabel.json（空テンプレート）を生成

**Step 7：ビルド＋インストーラー**
- build.bat の作成
- setup.iss の作成（MonitorViewer用）
- dotnet publish の確認

---

## 7. 判断基準と制約

### やること
- 企画書v0.4のPhase 1に記載された機能をすべて実装する
- 16パターン（方式4×スケール4）の一括実行と比較マトリクス出力
- モニターが使えるインストール型ビューアー
- 工程別処理時間の計測と記録

### やらないこと
- Phase 2以降の軸（色分析軸としての合議スコア、顔検出、エッジ分析、学習機能）
- トリミングエンジンの動的スケール
- UIの美装（機能が動くことが優先）
- テスト画像の自動ダウンロード

### 技術判断の権限
- usingエイリアス、クラス分割、メソッド分割等の技術的判断はClaudeCodeに委ねる
- 企画書と本制作指示書に矛盾がある場合は本制作指示書を優先する
- 本制作指示書に記載がない技術的詳細はClaudeCodeが判断してよい

---

## 8. 完了条件

以下がすべて満たされたら Phase 1 の実装完了とする。

1. `dotnet build` がエラーなしで通る
2. TestRunnerが画像フォルダを指定して16パターン一括実行できる
3. CSV＋テキストレポートが Output フォルダに出力される
4. MonitorViewerが起動し、CSVと画像フォルダを読み込んでサムネイル一覧が表示される
5. MonitorViewerでNGチェックを入れてCSV出力ができる
6. build.bat で publish が成功する
7. setup.iss でインストーラーが生成できる構成になっている（Inno Setup実行はユーザー側）

---

## 改訂履歴

| 日付 | バージョン | 内容 |
|------|-----------|------|
| 2026-03-31 | v1.0 | 初版作成（C#開発技術所見に基づく） |
