# PhotoArng トリミングエンジン設計見直し 制作指示書 v2

C#開発 → ClaudeCode
作成日: 2026-04-02

---

## 前提：必ず最初に読むファイル

作業開始前に以下を読み込んでください。
- `PhotoArng_app\TUNING_GUIDE.md`
- `_works/20260402_analysis_report.md`

---

## GitHubリポジトリ

https://github.com/koita5959-ux/PhotoArng

作業開始前に現在の状態をコミット・プッシュすること。作業完了後も同様にコミット・プッシュすること。壊れたら戻せる状態を常に保つ。

---

## 何をやるか

**トリミングの考え方を根本から変える。**

現在のトリミングは「先に一部を切り出してからONNXに渡す」。これが間違い。画像の大部分を捨ててから判定しているので、被写体を外す。

正しいアプローチは「画像全体を見てから、必要なら寄る」。短辺全体を使った正方形でまず判定し、信頼度が低ければフォーカス点に寄って再判定する。

**これをエンジンの標準動作にする。** v1で追加したAutoSelectは削除してよい。MonitorViewer・TestRunnerの全動線をSmartCropに統一する。

---

## SmartCrop の処理フロー

```
SmartCrop(image, onnxFunc, categoryMapFunc) → TrimmingResult

Step 1：基本情報の取得
  - 短辺 = Min(Width, Height)
  - 長辺 = Max(Width, Height)
  - isLandscape = (Width >= Height)

Step 2：ベースラインクロップ（短辺基準）
  - cropSize = 短辺（画像の短辺全体を使う）
  - 長辺方向のクロップ中心をフォーカス点で決定する（後述）
  - cropSizeの正方形で切り出し → 224×224にリサイズ → ONNX推論
  - この結果を baselineResult とする

Step 3：信頼度による寄り判定
  - baselineResult.Confidence >= 0.5 の場合
    → baselineResultをそのまま最終結果として返す
  
  - baselineResult.Confidence < 0.5 の場合
    → 寄りクロップを実行する（後述）
    → 寄りの結果とbaselineを比較し、良いほうを返す

Step 4：結果の構築
  - TrimmingResult に格納して返す
    - 方式（"S-base" または "S-zoom"）
    - スケール（baselineなら100、寄りなら算出値）
    - クロップ後の224×224画像データ
    - ONNX結果
    - ベースライン結果（参考値）
    - 選定理由
```

### 中心位置決定ロジック

長辺方向のどこを中心にするか。

```
1. ColorAnalyzer で色目フォーカス点(cp)を取得
2. BrightnessAnalyzer で明暗フォーカス点(bp)を取得

3. 長辺方向のフォーカス座標を抽出
   - isLandscape → cpX, bpX（横方向のスライド）
   - !isLandscape → cpY, bpY（縦方向のスライド）

4. 2点の平均値を中心候補とする
   - center = (cpFocus + bpFocus) / 2

5. はみ出し防止のクランプ
   - minCenter = cropSize / 2
   - maxCenter = 長辺 - cropSize / 2
   - center = Clamp(center, minCenter, maxCenter)

6. 正方形の座標
   - isLandscape → left = center - cropSize/2, top = 0
   - !isLandscape → left = 0, top = center - cropSize/2
```

**正方形画像（Width == Height）：** クロップ不要。元画像を224×224にリサイズするだけ。

### 寄りクロップ

ベースラインの信頼度が0.5未満のとき実行。

```
1. 寄りサイズ = Max(224, 短辺 × 0.5)

2. 寄りの中心をフォーカス点で決定（X, Y両方）
   - center = ((cpX + bpX) / 2, (cpY + bpY) / 2)
   - クランプして画像内に収める

3. 正方形で切り出し → 224×224にリサイズ → ONNX推論
   - zoomResult とする

4. 選定
   - zoomResult.Confidence > baselineResult.Confidence → zoomResult採用
   - それ以外 → baselineResult採用
```

---

## 変更対象

### 置き換えるもの

| 対象 | 内容 |
|---|---|
| TrimmingEngine.cs | 既存のTrim/CropAndClassifyをSmartCropに置き換え。AutoSelectも不要なら削除 |
| ClassificationEngine.cs | Classify/ClassifyAutoをClassifySmartに置き換え。メインの分類メソッドをSmartCrop経由に統一 |
| ClassificationResult.cs | v1で追加したベースライン関連フィールドはそのまま活用 |
| MonitorViewer/MainForm.cs | ClassifySmartを呼び出すように変更 |
| TestRunner/Program.cs | SmartCropがデフォルト動作。BatchExecutorの16パターン総当たりは `--batch` オプションで明示的に選ぶ形に変更 |

### 削除してよいもの

- AutoSelectExecutor.cs（v1で作ったもの）
- `--auto` オプション関連のコード
- MonitorViewerのDefaultMethod/DefaultScale定数（既に不要のはず）

### 触らないもの

- ColorAnalyzer.cs / BrightnessAnalyzer.cs / ScaleResolver.cs（部品はそのまま使う）
- CategoryMap.json / WeightConfig_default.json / mobilenetv2-7.onnx
- setup.iss
- TUNING_GUIDE.md
- 元画像ファイル

---

## TestRunnerの動作

```
デフォルト（引数なし）：
  dotnet run --project TestRunner -- --images "../PaTEST0401"
  → SmartCropモードで実行

バッチモード（従来の16パターン総当たり）：
  dotnet run --project TestRunner -- --batch --images "../PaTEST0401"
  → BatchExecutorで実行（従来動作）
```

### CSV出力フォーマット

```
ファイル名, エンジン判定, 信頼度, トリミング方式, スケール,
ONNXクラスIndex, ONNXクラス名,
ベースライン判定, ベースライン信頼度, ベースラインクラスIndex, 選定理由,
処理時間_合計ms, 処理時間_色目ms, 処理時間_暗明ms, 処理時間_切出ms, 処理時間_ONNXms
```

---

## ビルド・動作確認

1. 作業前にGitHubへコミット・プッシュ
2. `dotnet build` でエラー0件
3. SmartCropモードで50枚実行し、結果をCSVで保存
4. `--batch` モードで従来のBatchExecutorが動作すること
5. 作業後にGitHubへコミット・プッシュ
6. CSVを `_works/20260402_smart_result.csv` として保存

---

## 報告

作業完了後、以下を報告すること。

1. 変更・削除したファイルの一覧と内容の要約
2. ビルド結果
3. 50枚実行結果の要約
   - 方式の分布（S-base / S-zoom が何枚か）
   - NG9枚の判定結果を、改修前の結果と並べて比較
   - ベースライン信頼度が0.5未満で寄り判定に進んだ写真の一覧
4. 処理時間の平均
5. 実装中に判断に迷った箇所があれば、その内容と採用した判断

報告は `_works/20260402_smart_改修報告.md` として保存すること。
