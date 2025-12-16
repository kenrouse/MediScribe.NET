# コントリビューションガイド

MediScribe.NET への貢献に興味を持っていただきありがとうございます！

## 🤝 貢献の方法

### バグ報告

1. [Issues](https://github.com/kenrouse/MediScribe.NET/issues) で既存の報告を検索
2. 新しい Issue を作成
3. 以下の情報を含めてください:
   - Windows バージョン
   - MediScribe.NET バージョン
   - 再現手順
   - 期待される動作
   - 実際の動作
   - エラーメッセージ（あれば）

### 機能リクエスト

1. [Issues](https://github.com/kenrouse/MediScribe.NET/issues) で Feature Request を作成
2. 機能の詳細な説明
3. ユースケースの説明

### コード貢献

1. リポジトリをフォーク
2. 機能ブランチを作成
3. 変更を実装
4. テスト
5. Pull Request を作成

## 🔧 開発環境のセットアップ

### 必要なツール

- Visual Studio 2022 (Community Edition 以上)
- .NET Framework 4.8 SDK
- WiX Toolset 6.0.2
- Git

### セットアップ手順

```powershell
# 1. リポジトリをクローン
git clone https://github.com/YOUR_USERNAME/MediScribe.NET.git
cd MediScribe.NET

# 2. WiX 拡張機能をインストール
dotnet tool install --global wix --version 6.0.2
wix extension add -g WixToolset.UI.wixext/6.0.2
wix extension add -g WixToolset.Util.wixext/6.0.2
wix extension add -g WixToolset.NetFx.wixext/6.0.2
wix extension add -g WixToolset.Bal.wixext/6.0.2

# 3. ソリューションを開く
start MediScribe.NET.slnx
```

## 📝 コーディング規約

### 命名規則

- **クラス名**: PascalCase (`MainWindow`, `AppSettings`)
- **メソッド名**: PascalCase (`StartRecording`, `LoadModel`)
- **プライベートフィールド**: _camelCase (`_audioBuffer`, `_modelLoaded`)
- **ローカル変数**: camelCase (`audioData`, `result`)

### コードスタイル

```csharp
// ✅ 推奨
public void StartRecording()
{
    if (_isRecording) return;
    
    _audioBuffer.SetLength(0);
    _waveIn.StartRecording();
    _isRecording = true;
}

// ❌ 非推奨
public void startRecording() {
    if (_isRecording) return;
    _audioBuffer.SetLength(0);
    _waveIn.StartRecording();
    _isRecording = true; }
```

### コメント

- 日本語コメント OK
- 複雑なロジックには説明コメントを追加
- XML ドキュメントコメントを推奨

```csharp
/// <summary>
/// WMI を使用して物理 GPU の存在を検出
/// 仮想マシンや GPU 未搭載環境では false を返す
/// </summary>
private bool DetectPhysicalGpu()
{
    // ...
}
```

## 🔀 ブランチ戦略

```
master          # 安定版（リリース可能）
├── feature/*   # 新機能開発
├── bugfix/*    # バグ修正
└── docs/*      # ドキュメント更新
```

### ブランチ命名

- `feature/add-custom-dictionary` - 新機能
- `bugfix/fix-memory-leak` - バグ修正
- `docs/update-readme` - ドキュメント

## 📋 Pull Request

### 作成手順

1. 最新の master を取得
   ```powershell
   git checkout master
   git pull upstream master
   ```

2. 機能ブランチを作成
   ```powershell
   git checkout -b feature/your-feature
   ```

3. 変更を実装・コミット
   ```powershell
   git add .
   git commit -m "Add: 新機能の説明"
   ```

4. プッシュ
   ```powershell
   git push origin feature/your-feature
   ```

5. GitHub で Pull Request を作成

### コミットメッセージ

```
Add: 新機能を追加
Fix: バグを修正
Update: 既存機能を更新
Remove: 機能を削除
Docs: ドキュメントを更新
Refactor: リファクタリング
```

### PR チェックリスト

- [ ] ビルドが成功する
- [ ] 既存機能が壊れていない
- [ ] 新機能の場合、ドキュメントを更新
- [ ] コーディング規約に従っている

## 🧪 テスト

### ローカルテスト

1. Debug ビルドでテスト
2. Release ビルドでテスト
3. インストーラーのテスト（新規インストール / アップグレード）

### テスト項目

- [ ] アプリが正常に起動する
- [ ] モデルのロードが成功する
- [ ] 音声入力・認識が動作する
- [ ] 設定の保存・読み込みが動作する
- [ ] ホットキーが反応する

## 📖 ドキュメント

### ドキュメント構成

```
docs/
├── README.md           # ドキュメントインデックス
├── quickstart.md       # クイックスタート
├── usage.md            # 使い方ガイド
├── settings.md         # 設定リファレンス
├── models.md           # モデル一覧
├── troubleshooting.md  # トラブルシューティング
├── faq.md              # FAQ
└── development/
    ├── build.md        # ビルドガイド
    ├── architecture.md # アーキテクチャ
    └── contributing.md # このファイル
```

### ドキュメント更新

コード変更時は関連ドキュメントも更新してください:
- 新機能 → 使い方ガイドを更新
- 新設定 → 設定リファレンスを更新
- API 変更 → アーキテクチャを更新

## 📜 ライセンス

貢献されたコードは、プロジェクトのライセンスに従って公開されます。

## 💬 コミュニケーション

- [GitHub Issues](https://github.com/kenrouse/MediScribe.NET/issues) - バグ報告・機能リクエスト
- [GitHub Discussions](https://github.com/kenrouse/MediScribe.NET/discussions) - 質問・議論

---

ご協力ありがとうございます！ 🎉
