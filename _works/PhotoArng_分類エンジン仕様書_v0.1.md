# PhotoArng — 分類エンジン仕様書 v0.1

作成：仕様打合せ（2026-03-30）

---

## 1. 分類エンジンの位置づけ

PhotoArng の「分類実行」ボタンが押されたとき、内部で起動するローカルAI処理。  
ネット接続不要・外部サーバー不要・無料。アプリ内部プロセスとして完結する。

---

## 2. 技術構成

| 項目 | 内容 |
|------|------|
| ライブラリ | `Microsoft.ML.OnnxRuntime`（NuGet） |
| モデル | MobileNetV2（事前学習済み、ImageNet 1000クラス） |
| モデルファイル | `mobilenet_v2.onnx`（約14MB、アプリと同梱） |
| 入力 | 224×224 ピクセルに縮小・正規化した画像テンソル |
| 出力 | 1000個の float スコア配列 |
| 処理速度 | 1枚あたり 50〜200ms（CPU） |
| ネット接続 | 不要（完全ローカル） |

---

## 3. 投げかけ〜戻り値の流れ

### Step 1：画像の前処理

```csharp
// ImageSharp（既採用）で読み込み・リサイズ
using var image = Image.Load<Rgb24>(filePath);
image.Mutate(x => x.Resize(224, 224));

// テンソルに変換（CHW形式、正規化）
var tensor = new DenseTensor<float>(new[] { 1, 3, 224, 224 });
var mean = new[] { 0.485f, 0.456f, 0.406f };
var std  = new[] { 0.229f, 0.224f, 0.225f };

image.ProcessPixelRows(accessor => {
    for (int y = 0; y < 224; y++) {
        var row = accessor.GetRowSpan(y);
        for (int x = 0; x < 224; x++) {
            tensor[0, 0, y, x] = (row[x].R / 255f - mean[0]) / std[0]; // R
            tensor[0, 1, y, x] = (row[x].G / 255f - mean[1]) / std[1]; // G
            tensor[0, 2, y, x] = (row[x].B / 255f - mean[2]) / std[2]; // B
        }
    }
});
```

### Step 2：ONNXへの投げかけ

```csharp
// セッション生成（アプリ起動時に1回だけ）
var session = new InferenceSession("mobilenet_v2.onnx");

// 推論実行
var inputs = new[] {
    NamedOnnxValue.CreateFromTensor("input", tensor)
};
using var results = session.Run(inputs);

// 戻り値：1000個の float 配列
float[] rawScores = results[0].AsEnumerable<float>().ToArray();
// rawScores.Length == 1000
```

### Step 3：戻り値の実体

```
rawScores の中身のイメージ（作業員・電気設備の画像の場合）：

インデックス  クラス名（ImageNet）        スコア
─────────────────────────────────────────────
[0]          tench（魚）                 0.0021
[1]          goldfish（金魚）             0.0019
...
[207]        golden retriever（犬）       0.0008
...
[466]        bulletproof vest（防弾ベスト） 0.0180  ← 人物関連
[491]        chain mail（鎖かたびら）      0.0062
...
[999]        toilet tissue（トイレット紙） 0.0011

※ スコアは softmax 前の生値。全1000クラス分が返る。
```

---

## 4. カテゴリ判定ロジック（PhotoArng独自）

### 設計思想

「これは何ですか？→ 建物です」の1問1答では再検証できない。  
各カテゴリへの確信度を**全クラス合計**で算出し、5カテゴリを比較して最終判定する。

### Step 4：Softmax（確率変換）

```csharp
// 生スコアを確率に変換
float maxScore = rawScores.Max();
float[] exp = rawScores.Select(s => MathF.Exp(s - maxScore)).ToArray();
float sum = exp.Sum();
float[] probs = exp.Select(v => v / sum).ToArray();
// probs の全要素の合計 == 1.0f
```

### Step 5：カテゴリスコア集計

```csharp
// カテゴリ別のImageNetインデックスリスト（事前定義）
var categoryMap = new Dictionary<string, int[]> {
    ["建物"] = new[] { 483, 484, 487, 493, /* church, barn, palace... */ },
    ["人物"] = new[] { 466, 491, 508, 515, /* vest, chain mail, suit... */ },
    ["食べ物"] = new[] { 924, 925, 926, 927, /* pizza, bagel, pretzel... */ },
    ["動物"] = new[] { 0, 1, 2, /* tench, goldfish... */ 207, 208, /* golden retriever... */ },
    ["その他"] = new[] { /* 上記に含まれないクラス */ }
};

// 各カテゴリの合計スコアを計算
var categoryScores = new Dictionary<string, float>();
foreach (var (catName, indices) in categoryMap) {
    categoryScores[catName] = indices.Sum(i => probs[i]);
}

// 例：作業員・電気設備画像の結果
// 建物:   0.142f  ← 電気設備・工場系クラスを合計
// 人物:   0.218f  ← 作業服・ヘルメット系クラスを合計  ← 最大
// 食べ物: 0.031f
// 動物:   0.089f
// その他: 0.520f
```

### Step 6：最終判定

```csharp
// 最大スコアのカテゴリを選択
string topCategory = categoryScores.OrderByDescending(kv => kv.Value).First().Key;
float topScore = categoryScores[topCategory];

// 信頼度しきい値判定（利用者が設定可能）
const float THRESHOLD = 0.15f; // デフォルト15%

ClassificationResult result;
if (topScore >= THRESHOLD) {
    result = new ClassificationResult {
        Category = topCategory,       // "人物"
        Confidence = topScore,        // 0.218f
        IsAutoClassified = true
    };
} else {
    result = new ClassificationResult {
        Category = "その他",           // 自信なし → その他へ
        Confidence = topScore,
        IsAutoClassified = false       // 手動確認フラグ
    };
}
```

---

## 5. 戻り値クラス定義

```csharp
public class ClassificationResult
{
    public string Category { get; set; }        // "建物" / "人物" / "食べ物" / "動物" / "その他"
    public float Confidence { get; set; }        // 0.0〜1.0（カテゴリスコア合計値）
    public bool IsAutoClassified { get; set; }   // true：自動判定 / false：要確認
    public Dictionary<string, float> AllScores { get; set; } // 全カテゴリのスコア（再判定用）
}
```

---

## 6. 再判定フロー

```
1回目の分類実行
  → Confidence >= しきい値 → 自動で各タブに振り分け
  → Confidence <  しきい値 → 「その他」タブに入る

利用者が「その他」タブを確認
  → 明らかに人物 → 手動で「人物」タブへドラッグ
  → 自信度を見てグレーゾーンのものだけ → [再分類] ボタン
       ↓
     しきい値を下げて再実行（例：15% → 10%）
     または AllScores を参照して第2候補カテゴリへ自動移動

最終的にどうしても収まらないものは手動で指定
```

---

## 7. 精度についての注意事項

MobileNetV2 は ImageNet（商品・自然物・動物中心）で学習したモデルであり、  
以下のケースでは誤分類が発生しやすい。

| ケース | 傾向 | 対処 |
|--------|------|------|
| AI生成画像 | 独特のテクスチャで混乱しやすい | しきい値を上げてその他に逃がす |
| 人物＋背景の複合 | 背景（建物など）に引っ張られる | 再分類または手動 |
| 抽象・幻想系 | ほぼ判定不能 | その他固定 |
| 実写写真 | 比較的安定 | 通常フロー |

**設計方針：誤分類はゼロにできない。「その他に逃がして手動確認」を前提とした設計にする。**

---

## 8. 実装クラス

| クラス | 責務 |
|--------|------|
| `ClassificationEngine` | ONNXセッション管理・推論実行・結果返却 |
| `ImagePreprocessor` | 224×224リサイズ・テンソル変換（ImageSharp使用） |
| `CategoryMapper` | 1000クラス→5カテゴリのスコア集計・マッピング定義 |
| `ClassificationResult` | 戻り値データクラス |

---

## 9. 拡張の余地（のりしろ）

| 拡張候補 | 内容 |
|---------|------|
| モデル差し替え | ResNet50等の高精度モデルへの切り替え（同じI/Fで動く） |
| カテゴリマップ編集 | 利用者がどのImageNetクラスをどのカテゴリに割り当てるか設定可能に |
| Claude API連携 | オンライン時はClaudeに画像を投げてカテゴリ＋理由を返させる（将来拡張） |
| 複数モデルの多数決 | 2〜3モデルで推論して多数決判定 |

---

## 改訂履歴

| 日付 | バージョン | 内容 |
|------|-----------|------|
| 2026-03-30 | v0.1 | 初版作成（仕様打合せに基づく） |
