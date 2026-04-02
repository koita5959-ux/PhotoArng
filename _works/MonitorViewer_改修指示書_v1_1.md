# MonitorViewer 改修指示書

**バージョン：v1.1**
**作成日：2026年3月31日**
**作成：C#開発プロジェクト**
**対象：MonitorViewer プロジェクトの全面改修**

---

## 改修の目的

MonitorViewerを「CSVを読むだけのビューアー」から「エンジン内蔵の判定＋評価アプリ」に変更する。モニター参加者が画像フォルダを指定し、判定実行し、結果をカード形式で見てNG判定する、一連の操作をこのアプリ1つで完結させる。

---

## 1. 設計変更

### 変更前
- MonitorViewerはCoreEngine参照なし
- TestRunnerが出力したCSVを読み込んで表示するだけ

### 変更後
- MonitorViewerがCoreEngineをプロジェクト参照する
- アプリ内でエンジン判定を実行する
- 判定結果をカード（BOX）形式で表示する
- DataGridViewは使わない

### csproj変更
MonitorViewer.csproj に以下を追加：

```xml
<ItemGroup>
  <ProjectReference Include="..\CoreEngine\CoreEngine.csproj" />
</ItemGroup>

<ItemGroup>
  <None Include="..\Data\Models\mobilenetv2-7.onnx" CopyToOutputDirectory="PreserveNewest" Link="Models\mobilenetv2-7.onnx" Condition="Exists('..\Data\Models\mobilenetv2-7.onnx')" />
  <None Include="..\Data\Config\*.json" CopyToOutputDirectory="PreserveNewest" Link="Config\%(Filename)%(Extension)" />
</ItemGroup>
```

---

## 2. 操作フロー（モニター参加者の視点）

1. アプリを起動する
2. 「フォルダを選択」ボタンで画像フォルダを指定する
3. 「判定実行」ボタンを押す
4. プログレスバーが進み、1枚ずつカードが表示されていく
5. 全画像の判定が終わったら、カードをスクロールして見ていく
6. 「この分類は違う」と思った写真のNGチェックを入れる
7. モニター名を入力して「CSV出力」ボタンを押す
8. 終わったらアプリを閉じる

---

## 3. 画面レイアウト

### 上部コントロール領域

```
┌─────────────────────────────────────────────────┐
│ PhotoArng モニター評価                           │
├─────────────────────────────────────────────────┤
│                                                 │
│  フォルダ: [________________________] [選択]     │
│                                                 │
│  [判定実行]  ████████████░░░░ 7/10枚            │
│                                                 │
│  モニター名: [________]  [CSV出力]  NG: 3/10枚  │
│                                                 │
```

### カード表示領域（FlowLayoutPanel + スクロール）

```
│  ┌──────────┐  ┌──────────┐  ┌──────────┐      │
│  │          │  │          │  │          │      │
│  │  [画像]  │  │  [画像]  │  │  [画像]  │      │
│  │ 200x200  │  │ 200x200  │  │ 200x200  │      │
│  │          │  │          │  │          │      │
│  ├──────────┤  ├──────────┤  ├──────────┤      │
│  │ 判定:人物 │  │判定:食べ物│  │判定:その他│      │
│  │信頼度:0.82│  │信頼度:0.75│  │信頼度:0.43│      │
│  │ファイル名 │  │ファイル名 │  │ファイル名 │      │
│  │ □ NG     │  │ ☑ NG     │  │ □ NG     │      │
│  └──────────┘  └──────────┘  └──────────┘      │
│  ┌──────────┐  ┌──────────┐  ┌──────────┐      │
│  │  ...     │  │  ...     │  │  ...     │      │
│                                                 │
├─────────────────────────────────────────────────┤
│ 準備完了                                        │
└─────────────────────────────────────────────────┘
```

---

## 4. カード（BOX）仕様

### 1枚のカードの構成
- **Panel** (幅220px、高さ330px程度、BorderStyle=FixedSingle)
  - **PictureBox** (200×200、SizeMode=Zoom、上部に配置)
  - **Label** 判定カテゴリ（太字、中央揃え、フォントサイズ大きめ）
  - **Label** 信頼度（小さめフォント、中央揃え）
  - **Label** ファイル名（小さめフォント、省略表示）
  - **CheckBox** 「NG」（カード下部）

### カードの色分け
- 信頼度 0.7以上：カード背景を薄い緑（高信頼）
- 信頼度 0.4〜0.7：カード背景を白（中程度）
- 信頼度 0.4未満：カード背景を薄い黄色（低信頼＝要注意）

### FlowLayoutPanel
- FlowDirection = LeftToRight
- WrapContents = true
- AutoScroll = true
- Dock = Fill（上部コントロール領域の下に配置）

---

## 5. 判定実行の仕様

### 方式とスケールの固定
Phase 1の検証段階では、方式とスケールはアプリ内で固定する。モニター参加者には選ばせない。

デフォルト：**方式D / スケール50%**

（将来的に、サマリ結果から最適パターンが判明したら、この固定値を変更する。または設定ファイルで変更可能にする。）

### 判定実行の流れ
1. フォルダ内の画像ファイル（.jpg/.jpeg/.png）を列挙
2. ClassificationEngineを生成（ONNXモデルとCategoryMapを読み込み）
3. 画像を1枚ずつ処理し、処理完了ごとにカードを追加表示
4. プログレスバーを更新
5. 全完了後、ステータスバーに「判定完了: 10枚」と表示

### 逐次表示（企画書v0.4セクション15に準拠）
「1枚ずつ結果を返す逐次処理設計とし、進行インジケーターで賢いアプリの体験を演出する。」

UIスレッドをブロックしないよう、BackgroundWorkerまたはasync/awaitで非同期処理する。1枚処理完了ごとにInvokeでUIスレッドにカードを追加。

---

## 6. CSV出力

### 出力ファイル名
`monitor_[モニター名]_YYYYMMDD_HHmmss.csv`

### CSV列
| 列名 | 内容 |
|------|------|
| ファイル名 | 画像ファイル名 |
| エンジン判定 | 5カテゴリのいずれか |
| 信頼度 | Softmaxスコア |
| ONNXクラスIndex | ImageNet 1000クラスのインデックス |
| NG | OK or NG |

### 出力先
画像フォルダと同じ階層に出力する。

---

## 7. 実装対象ファイル

| ファイル | 操作 |
|---------|------|
| MonitorViewer.csproj | 変更（CoreEngine参照追加、ONNX/Config コピー設定追加） |
| MainForm.cs | 全面書き換え |
| MainForm.Designer.cs | 全面書き換え |
| CsvExporter.cs | 修正（新しいCSVフォーマットに対応） |
| ImageCard.cs | 新規作成（カードUI用のUserControlまたはPanel生成クラス） |
| Program.cs | 変更なし |

---

## 8. 削除するもの

- DataGridView関連のコードはすべて削除
- CSV読み込み機能は削除（エンジンが直接結果を生成するため）
- 方式/スケールのComboBoxは削除

---

## 9. ONNXモデルのパス解決

MonitorViewerがexeとして単体で動く場合、ONNXモデルとCategoryMap.jsonはexeと同じフォルダのサブディレクトリにある前提とする。

```csharp
var baseDir = AppContext.BaseDirectory;
var modelPath = Path.Combine(baseDir, "Models", "mobilenetv2-7.onnx");
var categoryMapPath = Path.Combine(baseDir, "Config", "CategoryMap.json");
```

開発時（dotnet run）の場合は、ソリューションルートのDataフォルダを探索するフォールバックを入れる。

---

## 10. 完了条件

1. dotnet build がエラーなしで通る
2. dotnet run --project MonitorViewer で起動し、画像フォルダを指定して判定実行できる
3. カード形式で画像＋判定結果が表示される
4. 信頼度による色分けが機能する
5. NGチェックを入れてCSV出力ができる
6. 判定中にプログレスバーが表示され、UIがフリーズしない
7. build.bat で publish が成功する（setup.issの変更は不要、publish対象exeは同じ）
