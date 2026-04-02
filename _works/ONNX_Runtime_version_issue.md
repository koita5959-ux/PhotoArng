# ONNX Runtime バージョン問題 調査メモ

## 現象

ONNX Runtime **1.24.4** がクリーン Windows 10 22H2 (Build 19045.6456) で動作しない。

## エラー詳細

```
Unable to load DLL 'onnxruntime' - 0x8007045A (ERROR_DLL_INIT_FAILED)
The type initializer for 'Microsoft.ML.OnnxRuntime.NativeMethods' threw an exception.
```

- `onnxruntime.dll` はファイルとして発見されている（パスの問題ではない）
- DLL の初期化処理自体が失敗している

## 環境情報

| 項目 | 詳細 |
|---|---|
| OS | Windows 10 Home 22H2 (Build 19045.6456) |
| .NET | 8.0 (self-contained publish) |
| ONNX Runtime | 1.24.4 (NuGet: Microsoft.ML.OnnxRuntime) |
| ONNXモデル | mobilenetv2-7.onnx (MobileNetV2) |
| VM環境 | クリーンインストール、Windows Update未適用 |

## 発生条件

- **発生する**: クリーンインストール直後の Windows 10 VM（Windows Update未適用）
- **発生しない**: 開発PC・隣席PC（Windows Updateが適用済みと推定）
- **同一VM上での挙動**: TestRunner.exe では ONNX Runtime が正常ロードされ、MonitorViewer.exe でのみ失敗していた。これは `Task.Run` 内でのカレントディレクトリ差異が原因だったが、最終的にはバージョン起因の `DLL_INIT_FAILED` に帰結した

## 推定原因

ONNX Runtime 1.24.4 のネイティブ DLL が、特定の Windows Update（VC++ ランタイム更新、またはシステム DLL 更新）に依存しており、クリーン環境ではその前提が満たされない。

候補:
- Visual C++ 再頒布可能パッケージのバージョン不足
- Universal C Runtime (UCRT) の更新が必要
- Windows SDK 関連のシステム DLL 更新が必要

## 暫定対応

ONNX Runtime を **1.16.3** に固定（2023年11月リリース）。

- VMでの動作確認済み（MonitorViewer / TestRunner 共に正常動作）
- 1.16.3 は Windows 10 22H2 での動作実績が多い安定バージョン
- CoreEngine.csproj で `Version="1.16.3"` に固定済み

## 未検証事項

- [ ] VMに Windows Update を適用した状態で 1.24.4 が動作するか
- [ ] 1.24.4 が要求する VC++ 再頒布可能パッケージの具体的なバージョン
- [ ] `dumpbin /dependents onnxruntime.dll` での依存 DLL 一覧比較（1.16.3 vs 1.24.4）

## 今後の対応

1. VMに Windows Update を適用し、1.24.4 で再検証
2. 動作する場合 → インストーラー (setup.iss) に OS 要件チェック（最低限の KB 番号）を追加して 1.24.4 に戻す
3. 動作しない場合 → VC++ 再頒布可能パッケージの同梱を検討、または 1.16.3 を正式採用

## 変更履歴

| 日付 | 内容 |
|---|---|
| 2026-04-01 | 1.24.4 で VM テスト → DLL_INIT_FAILED 発生 |
| 2026-04-01 | 1.16.3 に暫定ダウングレード → VM 動作確認 OK |
