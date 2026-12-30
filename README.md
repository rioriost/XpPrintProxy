# XpPrintProxy

VMware の Windows XP ゲストから PostScript を受信し、Windows 11 ホストのプリンターで印刷する C# 製のプロキシーです。

[Windows x64 版のダウンロード](https://github.com/rioriost/XpPrintProxy/releases/latest) · [日本語設定ガイド](README.ja.md) · [Windows でのテスト結果](https://github.com/rioriost/XpPrintProxy/actions/workflows/windows.yml)

配布用 ZIP を展開し、Windows 11 に [Ghostscript 64-bit](https://www.ghostscript.com/releases/gsdnld.html) をインストールして `setup.cmd` を実行します。実行ファイル単体ではテストページと設定補助スクリプトが含まれません。

## 開発者向け

Windows x64 で `build.cmd` を実行すると、.NET Framework の C# コンパイラーでテストをビルドし、テストが通ると本体を生成します。テストには実プリンターも Ghostscript も不要です。プロセス起動には模擬プログラムを使います。

main への push または Actions の手動実行で、Windows ランナーがビルド、テスト、ZIP 展開後の起動確認を行います。成功した各ビルドを Actions に 30 日間保存し、初回の成功時に v1.0.0 のリリースを作成します。既存のリリースは上書きしません。
