# MediScribe.NET

音声入力による医療文書作成支援アプリケーション

## 📦 ダウンロード

| ファイル | 説明 |
|---------|------|
| `MediScribe.NET.Setup.exe` | **推奨** - VC++ ランタイム付きインストーラー |
| `MediScribeNETSetup.msi` | MSI インストーラー（VC++ ランタイムが既にインストールされている環境向け） |

## 💻 システム要件

- Windows 10/11 (64-bit)
- .NET Framework 4.8
- マイク入力デバイス
- GPU（オプション）- NVIDIA CUDA / Vulkan / OpenVINO 対応

## 🚀 インストール方法

1. `MediScribe.NET.Setup.exe` をダウンロード
2. 実行してインストール
3. スタートメニューから起動

## ⚠️ 注意事項

- 初回起動時に音声認識モデル（約500MB〜1GB）がダウンロードされます
- GPU がない環境では自動的に CPU モードで動作します

## 📝 使い方

1. ホットキー（デフォルト: Pause キー）を押しながら話す
2. キーを離すと音声認識が実行され、テキストがクリップボードにコピーされます
3. 任意のアプリケーションで貼り付け

## 📚 ドキュメント

- [クイックスタート](https://github.com/kenrouse/MediScribe.NET/blob/master/docs/quickstart.md)
- [使い方ガイド](https://github.com/kenrouse/MediScribe.NET/blob/master/docs/usage.md)
- [トラブルシューティング](https://github.com/kenrouse/MediScribe.NET/blob/master/docs/troubleshooting.md)

---

