# yt-saver-win（YT保存 Windows 版）

YouTube の動画を、自分の Windows 11 PC に**個人用に**保存するアプリです。
Android 版の [yt-saver（YT保存）](https://github.com/mashishiii/yt-saver) の Windows 版で、[yt-dlp](https://github.com/yt-dlp/yt-dlp) と ffmpeg を PC の中で動かします。外部の変換サーバーは使いません。

> [!WARNING]
> **YouTube の利用規約では、公式機能（YouTube Premium のオフライン再生など）以外でのダウンロードは禁止されています。**
> このアプリは個人利用に限り、**自分の動画や、ダウンロードが許可された動画**（クリエイティブ・コモンズのライセンスのものなど）だけに使ってください。
> 保存したものを再配布しないでください。使い方の責任は利用者にあります。

## できること（v0.1）

- YouTube の URL を貼り付けて「情報取得」（Enter キーでも可）
  - `youtube.com/watch`・`youtu.be`・`shorts`・`live`・`music.youtube.com` に対応
  - YouTube 以外の URL やプレイリストだけの URL は、日本語のメッセージでお知らせします
- タイトル・チャンネル名・サムネイル・長さ・その動画の最大画質を表示
- 画質を選ぶ: **最高画質 / 1080p / 720p / 480p**（MP4。Windows の標準プレーヤーで再生しやすい H.264 + AAC を優先）
- **「ダウンロード\YTDL」** フォルダに保存。保存先は「変更」で変えられ、次回も覚えています
- 進み具合を ％・速度・残り時間で表示。映像と音声の結合中も表示。「キャンセル」で途中で止められる
- うまくいかないときは「ログ」を開いて原因を確認できる
- 右上に yt-dlp のバージョンを表示。**「yt-dlp を更新」** で最新にできる（YouTube 側の変更で保存できなくなったときに使う）。yt-dlp がなければ GitHub から取得する
- ダークテーマの日本語 UI

対象外（v0.1）: プレイリストのまとめて保存、MP3 変換、字幕、YouTube 以外のサイト。

## ダウンロードと起動

1. [Releases](https://github.com/mashishiii/yt-saver-win/releases) から最新の `yt-saver-win-vX.Y.Z-win-x64.zip` をダウンロードする
2. zip を右クリック →「すべて展開」で、好きなフォルダに展開する（zip の中から直接起動しない）
3. `YtSaverWin.exe` をダブルクリックする

- **Windows 11（64bit）** 向け。.NET のインストールは不要です（アプリに同梱）
- 初回起動時に SmartScreen の「Windows によって PC が保護されました」が出ることがあります。コード署名をしていないためです。「詳細情報」→「実行」で起動できます
- `tools` フォルダ（yt-dlp.exe / ffmpeg.exe / deno.exe）は `YtSaverWin.exe` と同じ場所に置いたままにしてください

### zip の中身

| ファイル | 役割 |
| --- | --- |
| `YtSaverWin.exe` | アプリ本体 |
| `tools/yt-dlp.exe` | 動画の情報取得とダウンロード |
| `tools/ffmpeg.exe` | 映像と音声を 1 つの MP4 に結合 |
| `tools/deno.exe` | yt-dlp が YouTube の JavaScript の確認処理を解くのに使うランタイム（ないと YouTube に 403 で拒否されることがある） |
| `README.md` | この説明 |

## 使い方

1. ブラウザで YouTube の動画 URL をコピーし、「貼り付け」を押す（直接入力してもよい）
2. 「情報取得」を押す（Enter でも可）。タイトルなどが表示される
3. 画質を選び、「ダウンロード」を押す
4. 「完了」と出たら「フォルダを開く」で保存先を確認する

保存できなくなったら、右上の「yt-dlp を更新」を押してから、もう一度試してください。

設定は `%LOCALAPPDATA%\YtSaverWin\settings.json` に保存されます。

## 開発

- C# / .NET 8（アプリは WPF `net8.0-windows`、ロジックは `net8.0` のライブラリ）
- `src/YtSaverWin.Core`: URL の判定、yt-dlp の引数作成、動画情報と進捗の解析、ツールと保存先のパス解決
- `src/YtSaverWin.App`: WPF の画面
- `tests/YtSaverWin.Tests`: xUnit のテスト

```sh
dotnet build -c Release
dotnet test -c Release
# Windows で配布用に発行
dotnet publish src/YtSaverWin.App/YtSaverWin.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

### CI とリリース

- `main` への push とプルリクエストで `ci.yml` が Windows 上でビルドとテストをします
- `v*` のタグを push すると `release.yml` がテスト → 発行 → yt-dlp / ffmpeg / deno の取得 → zip 作成 → GitHub Release の作成までを行います

## ライセンス

このアプリのコードは GPL-3.0 です。配布する zip には yt-dlp（Unlicense）、ffmpeg（BtbN の GPL ビルド）、deno（MIT）が含まれます。それぞれのライセンスは各プロジェクトを参照してください。
