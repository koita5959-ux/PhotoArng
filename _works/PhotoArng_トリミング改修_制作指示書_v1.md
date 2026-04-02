# PhotoArng トリミングエンジン改修 制作指示書

C#開発 → ClaudeCode
作成日: 2026-04-02

---

## 前提：必ず最初に読むファイル

作業開始前に以下を読み込んでください。
- `TUNING_GUIDE.md`（パス: `PhotoArng_app\TUNING_GUIDE.md`）
- `_works/20260402_analysis_report.md`（あなたが書いた調査レポート）

---

## 改修の目的

第1回モニターテスト（50枚・4名）で判明した問題を解決する。

**最大の問題：** 50枚全てがトリミング方式D・スケール50%で処理されており、ONNXに渡される224×224画像が被写体を捉えていない写真が多数ある。トリミングの品質がそのまま分類精度のボトルネックになっている。

**この改修のゴール：** 画像ごとに最適なトリミング（方式＋スケール）を自動選択し、ONNXに被写体を正しく渡す仕組みを実装する。

---

## 改修方針

### 基本の考え方

現在のBatchExecutor（TestRunner）は、4方式×4スケール＝16パターンを総当たりで実行している。この「全パターン試して最良を選ぶ」アプローチをエンジン内部に取り込む。

ただし、16パターン全てにONNX推論を走らせるのはコストが高い。以下の2段階で絞り込む。

### 第1段階：元画像全体のONNX推論（ベースライン）

元画像全体を224×224にリサイズしてONNX推論を実行する。これを「ベースライン判定」とする。

- 元画像全体を見るため、被写体を外すリスクが最も低い
- ただし被写体が小さい場合（寄りが必要な場合）は精度が落ちる
- この結果をベースラインとして保持する

### 第2段階：スケール段階的トリミング

方式D（色目＋明暗の多候補比較）をベースに、スケールを段階的に試す。

1. スケール100%（＝元画像のほぼ全体）でクロップ＋ONNX推論
2. スケール75%でクロップ＋ONNX推論
3. スケール50%でクロップ＋ONNX推論
4. スケール25%でクロップ＋ONNX推論

### 最適解の選定ロジック

ベースライン＋4スケールの計5つの結果から、以下の基準で最適解を選ぶ。

```
選定基準（優先順）：

1. ベースラインとカテゴリが一致し、かつ信頼度がベースライン以上のもの
   → そのうち信頼度が最も高いスケールを採用
   
2. 1に該当するものがない場合、ベースラインとカテゴリが一致するもの
   → そのうち信頼度が最も高いスケールを採用

3. 一致するものが一つもない場合、全5結果のうち信頼度が最も高いものを採用
   → ただしベースラインの信頼度が0.5以上ならベースラインを優先
```

**この選定ロジックの意図：** ベースライン（全体を見た判定）をアンカーとし、トリミングで精度が上がるなら採用、下がるならベースラインに戻る。方式Dの「背景物体の高信頼度に引っ張られる」問題を、ベースラインとの一致チェックで防ぐ。

---

## 実装仕様

### 変更対象ファイル

| ファイル | 変更内容 |
|---|---|
| TrimmingEngine.cs | AutoSelectメソッドの追加 |
| ClassificationEngine.cs | AutoSelect経由での分類処理 |
| ClassificationResult.cs | ベースライン情報のフィールド追加 |
| MonitorViewer（該当箇所） | DefaultMethod/DefaultScaleのハードコード除去、AutoSelect呼び出しに変更 |

### TrimmingEngine.cs の変更

**新規メソッド：AutoSelect**

```csharp
/// <summary>
/// 元画像全体のベースライン判定 + 段階的スケールで最適なトリミングを自動選択する
/// </summary>
/// <param name="image">元画像</param>
/// <returns>最適なトリミング結果（方式・スケール・クロップ画像・ONNX結果を含む）</returns>
public TrimmingResult AutoSelect(Image<Rgb24> image)
```

処理フロー：

```
1. ベースライン判定
   - 元画像全体を224×224にリサイズ（アスペクト比を維持しない単純リサイズ）
   - ONNX推論を実行
   - 結果を baselineResult として保持

2. 方式D × スケール[100, 75, 50, 25] の4パターンを実行
   - 既存の方式D処理を各スケールで呼び出す
   - 各結果を candidates[] に格納

3. 最適解の選定
   - 上記「選定基準」に従い、最適な候補を選ぶ
   - 選ばれた候補のトリミング画像・ONNX結果・方式・スケールを返す

4. 戻り値の TrimmingResult に以下を含める
   - 選ばれた方式（"D-auto"）
   - 選ばれたスケール
   - クロップ後の224×224画像データ
   - ONNX結果（カテゴリ、信頼度、クラスIndex）
   - ベースライン結果（参考値として）
   - 選定理由（"baseline_match" / "baseline_override" / "highest_confidence"）
```

**既存メソッドへの影響：** 既存のTrim/CropAndClassifyメソッドは変更しない。AutoSelectは新規追加のみ。BatchExecutor（TestRunner）の既存動作にも影響しない。

### ClassificationResult.cs の変更

以下のフィールドを追加する。

```csharp
// ベースライン判定の結果（元画像全体でのONNX判定）
public string BaselineCategory { get; set; }
public float BaselineConfidence { get; set; }
public int BaselineClassIndex { get; set; }

// 自動選択の選定理由
public string SelectionReason { get; set; }  // "baseline_match" / "baseline_override" / "highest_confidence"
```

### MonitorViewer の変更

```
変更前：
  DefaultMethod = "D"（ハードコード）
  DefaultScale = 50（ハードコード）
  → 全画像に対し固定で Classify(image, "D", 50) を呼び出し

変更後：
  → 全画像に対し ClassificationEngine.ClassifyAuto(image) を呼び出し
  → ClassifyAutoは内部でTrimmingEngine.AutoSelectを使用
```

### ClassificationEngine.cs の変更

**新規メソッド：ClassifyAuto**

```csharp
/// <summary>
/// トリミング方式・スケールを自動選択して分類する
/// </summary>
public ClassificationResult ClassifyAuto(Image<Rgb24> image)
```

内部で `TrimmingEngine.AutoSelect(image)` を呼び出し、その結果からClassificationResultを構築して返す。

### TestRunner / BatchExecutor への影響

既存のBatchExecutor（16パターン総当たり）は**そのまま残す**。AutoSelectとは別の動線として維持する。

TestRunnerのProgram.csに、AutoSelectモードでの実行オプションを追加する。

```
既存：dotnet run --project TestRunner
  → 16パターン総当たり（従来通り）

追加：dotnet run --project TestRunner -- --auto
  → AutoSelectモードで50枚を処理し、結果をCSV出力
```

---

## CSV出力フォーマット（AutoSelectモード）

AutoSelectモードのCSV出力には、従来の列に加えて以下を含める。

```
ファイル名, エンジン判定, 信頼度, トリミング方式, スケール, ONNXクラスIndex, ONNXクラス名,
ベースライン判定, ベースライン信頼度, ベースラインクラスIndex, 選定理由,
処理時間_合計ms, 処理時間_色目ms, 処理時間_暗明ms, 処理時間_切出ms, 処理時間_ONNXms
```

---

## ビルド・動作確認

1. `build.bat` で全体ビルドが通ること
2. `dotnet run --project TestRunner -- --auto` でAutoSelectモードが動作すること
3. PaTEST0401の50枚で実行し、以下を確認すること
   - 方式・スケールが画像ごとに異なる値になること（全件同一でないこと）
   - NG9枚（011, 012, 013, 014, 016, 022, 033, 042, 048a）の判定結果が改善傾向にあること
4. CSVを `_works/` に `20260402_autoselect_result.csv` として保存すること

---

## 禁止事項

- 元画像ファイルの変更・削除・移動
- mobilenetv2-7.onnx の差し替え
- CategoryMap.json の変更（今回の範囲外。別フェーズで対応する）
- setup.iss の変更
- TUNING_GUIDE.md の変更
- 既存のBatchExecutor動作の変更

---

## 報告

作業完了後、以下を報告すること。

1. 変更したファイルの一覧と変更内容の要約
2. ビルド結果（成功/失敗）
3. AutoSelectモードでの50枚実行結果の要約
   - 方式・スケールの分布（何枚がどの方式・スケールになったか）
   - NG9枚の判定結果（改善/変化なし/悪化）
   - ベースラインと最終判定が異なった写真の一覧
4. 処理時間の平均（ベースライン追加による増加がどの程度か）
5. 実装中に判断に迷った箇所があれば、その内容と採用した判断

報告は `_works/` に `20260402_trimming_改修報告.md` として保存すること。
