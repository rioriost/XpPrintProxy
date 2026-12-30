# XpPrintProxy 1.0.0

Windows XP の通常の印刷操作を、Windows 11 上のプリンターへ中継します。XP には汎用 PostScript ドライバーを使い、Windows 11 で Ghostscript の mswinpr2 が Windows ドライバーに出力します。Canon 機の PostScript 対応は不要です。SMB 共有、USB パススルー、XP 用の Canon ドライバーは使いません。

## 最初に確認すること

- 対象は x64 版 Windows 11 と VMware Workstation Player の XP ゲストです。Windows 11 の「テスト ページの印刷」が成功することを先に確認してください。
- [Ghostscript 公式配布ページ](https://www.ghostscript.com/releases/gsdnld.html) から Windows 64-bit 版を取得し、ホスト側にインストールしてください。更新済みの公式版を使います。Ghostscript は同梱していません。
- Windows 11 の .NET Framework 4.8 系と付属の 64 ビット C# コンパイラーを使います。Visual Studio、NuGet、.NET SDK は不要です。リリース用 ZIP にはビルド済みの実行ファイルが含まれます。実機印刷はお使いの機種で確認してください。
- ZIP はローカルの自分専用のフォルダーに展開します。例は C:\Users\ユーザー名\Apps\XpPrintProxy です。XP と共有しているフォルダーや第三者が書き込める場所は避けてください。アプリ本体は通常ユーザーとして起動します。

## 1. VMware のホストオンリー接続を確認する

1. XP の仮想マシンを停止し、ネットワークアダプターで「ホストオンリー」を選びます。既存の接続が必要なら追加の仮想 NIC として用意できます。通常は VMnet1 です。VMnet8 は通常 NAT 用です。アプリは VMware の仮想 NIC かどうかを確認しますが、ホストオンリーかどうかは VMware の設定で確認してください。
2. ホストと XP の両方で ipconfig を実行し、同じ仮想ネットワークに属する 2 つの IPv4 アドレスを確認します。XP のアドレスは DHCP 予約などで固定すると安定します。
3. 以下は例です。実際のアドレスに読み替えてください。

| 用途 | 設定例 |
|---|---|
| Windows 11 の VMnet1 | 192.168.56.1 |
| XP の仮想 NIC | 192.168.56.128 |
| RAW ポート | TCP 9100 |

## 2. ホスト側のセットアップ

1. 通常ユーザーで **setup.cmd** を実行します。リリース用 ZIP ではそのまま設定に進みます。ソース版では build.cmd がテスト用 EXE を作成し、ループバック受信、模擬プロセス起動、タイムアウトなどを確認します。テスト中に紙は出ません。失敗したら本番用 EXE のビルドに進みません。
2. 画面で Windows 11 の VMnet1 を選び、XP の IPv4 アドレスを入力します。続いてプリンター名と gswin64c.exe を選びます。候補にない場合は Ghostscript の絶対パスを入力してください。通常の場所は C:\Program Files\gs\gsバージョン\bin\gswin64c.exe です。
3. 設定内容を確認して y を入力します。設定ファイルは %LOCALAPPDATA%\XpPrintProxy\settings.json です。再設定時は既存のカスタム値も初期値に戻ります。自動チェックはプリンターの登録と Ghostscript の nullpage 出力を確認します。
4. **test-print.cmd** を起動し、印刷先が合っていれば A4 用紙を入れて y を入力します。XP を通さずホストから 1 枚のテストページを印刷します。中央の目盛りは 100 mm、外枠の余白は各 15 mm です。印刷位置を確認してください。

### ファイアウォール

受信規則が必要な場合は、同じユーザーの管理者 PowerShell で展開フォルダーを開きます。次の 1 行目で対象を確認し、正しい場合だけ 2 行目を実行して確認に応答します。通常の起動で表示される広範なネットワーク許可は不要です。組織の管理下では規則の追加を管理者に依頼してください。

```powershell
.\Firewall.ps1 -WhatIf
.\Firewall.ps1
```

プログラム、仮想 NIC、ローカル IP、送信元 IP、TCP ポートを限定します。アプリは規則を自動変更しません。管理者が別ユーザーの場合はそのユーザーから設定を読めないため、上記の条件で「セキュリティが強化された Windows Defender ファイアウォール」に手動登録してください。スクリプト実行が制限されている場合も同様です。

## 3. XP でプリンターを追加する

先にホストで **receive-only.cmd** を実行します。DRY-RUN が表示されたまま XP を操作します。

1. 「プリンタとFAX」から「プリンタのインストール」を開きます。「このコンピュータに接続されているローカル プリンタ」を選び、自動検出はオフにします。
2. 「新しいポートの作成」で Standard TCP/IP Port を選び、Windows 11 の VMnet1 の IP アドレスを入力します。プリンター本体や XP 自身の IP は指定しません。
3. デバイスの種類を「カスタム」から「設定」に進め、プロトコルを RAW、ポートを 9100、SNMP ステータスを無効にします。自動検出できない場合もカスタムに進みます。
4. 製造元 **Generic**、プリンター **MS Publisher Color Printer** を選択します。Generic / Text Only は使えません。環境によっては XP のインストールメディアが必要です。名前は Canon Proxy などにします。共有は不要です。
5. プロパティで双方向サポートをオフにし、用紙サイズを実際の用紙に合わせます。PostScript 出力は通常の印刷用にします。EPS や特殊なバイナリ通信モードは避けてください。
6. XP からテストページを印刷します。ホストに RECEIVED、DRY-RUN、OK と表示されれば受信成功です。このモードはヘッダーと受信だけを確認し、データを破棄します。印刷モードに切り替えてもこの分は印刷されません。
7. Ctrl+C で受信確認を終了し、STOP を待ちます。**print.cmd** を実行し、PRINT 表示を確認して XP からもう一度テストページを印刷します。まず 1 枚で日本語、余白、向き、色を確認してください。

## 4. 通常運用

Windows にログオンして print.cmd を起動した状態で使用します。終了は Ctrl+C です。受信中のジョブは破棄し、受信済みの待機ジョブは順番に処理してから終了します。停止時にウィンドウを強制的に閉じないでください。

任意で、通常ユーザーの PowerShell から次を実行すると、次回ログオンから最小化して本番モードを起動します。

```powershell
.\Startup.ps1
```

自動起動の解除は通常ユーザーで、ファイアウォール規則の削除は管理者で実行します。

```powershell
.\Startup.ps1 -Remove
.\Firewall.ps1 -Remove
```

IP、ポート、EXE の場所を変更した場合は、古い規則を削除して再作成します。アプリを完全に削除する場合は、上記の解除、停止、XP のプリンター削除後、展開フォルダーと %LOCALAPPDATA%\XpPrintProxy の内容を確認して削除します。

### コマンドと設定

| bin\XpPrintProxy.exe の引数 | 機能 |
|---|---|
| --setup | 対話設定。常駐開始はしません |
| --check | 設定、VMware NIC、プリンター登録、Ghostscript の nullpage 出力を確認 |
| --test-print | 確認後、付属の test-page.ps を実際に印刷 |
| --dry-run | 受信のみ。受け取ったデータは実行しません |
| --run | 受信して印刷 |

設定ファイルは UTF-8 の JSON です。編集時は停止し、全項目を残してください。パス中のバックスラッシュは JSON では二重にします。

| キー | 初期値・範囲 |
|---|---|
| ListenAddress / GuestAddress | ホストと XP の異なるプライベート IPv4。ワイルドカード不可 |
| Printer / Ghostscript | 正確な登録名と gswin64c.exe のフルパス |
| Port | 9100、1024～65535 |
| MaxJobMiB | 64、1～256 MiB |
| QueueDepth | 待ち 4 件、1～16 件。ほかに処理中と受信中が各最大 1 件 |
| IdleSeconds | 30、1～300 秒 |
| ReceiveSeconds | 300、IdleSeconds 以上 1800 秒以下 |
| PrintSeconds | 180、1～1800 秒 |

## 困ったとき

| 症状・ログ | 確認すること |
|---|---|
| ビルドで停止 | コマンドプロンプトから build.cmd を実行して最初のエラーを確認します。Framework64 の csc.exe と実行ポリシーを確認してください |
| 起動エラー | 同じユーザーの二重起動、VMnet の IP 変更、ポートの競合、Ghostscript の更新後のパスを確認します |
| RECEIVED が出ない | ホストの待受 IP、XP の送信先と送信元、RAW 9100、SNMP オフ、ファイアウォールを確認します |
| DENIED | 接続元が設定済みの XP の IP と違います |
| REJECTED | PS 以外の形式、上限超過、通信中断などです。XP が出すデータ形式や接続を確認します |
| FAILED | 印刷先の存在、Ghostscript 終了コード、タイムアウトを確認します。再送前に Windows のキューと排紙を確認します |
| OK だが紙が出ない | DRY-RUN でないこと、Windows 側キューの保留・オフライン・給紙状態、ドライバーのダイアログを確認します |
| 文字化け・欠字 | XP 側の PostScript 設定で TrueType フォントをデバイスフォントで置換せず、ソフトフォントとしてダウンロードします |
| 位置や色が違う | XP と Windows 11 両方の用紙、向き、カラー、拡大縮小を確認します。給紙や両面などはホストで既定値を設定します |

ログは %LOCALAPPDATA%\XpPrintProxy\proxy.log に記録し、約 2 MiB で 1 世代保持します。Ghostscript の標準出力・標準エラーは文書内容の記録を避けるため保存しません。成功時の OK は Ghostscript の正常終了を意味します。用紙への出力完了は確認できません。

## 制約と安全上の注意

- RAW TCP は認証・暗号化なしです。信頼する XP とホストだけの専用ホストオンリーネットワークで使い、LAN や外部にポートを公開しないでください。IP 制限は認証の代わりにはなりません。PostScript は実行可能な言語です。-dSAFER だけで完全に隔離できるわけではありません。信頼できない文書を渡さず、常に更新済みの Ghostscript を通常権限で使用します。
- 1 TCP 接続を 1 ジョブとし、正常な切断で確定します。タイムアウト・接続リセット・サイズ超過は印刷しません。正常に切断された不完全なデータの判別、複数ジョブが混在する接続、PCL、独自の Canon コマンド、双方向ステータス取得には対応しません。通常の Windows 印刷 API を通すアプリ向けです。
- ホスト側に一時的に平文の PS ファイルを作成します。成功・失敗時とも処理後に削除します。重複印刷を防ぐため自動再送しません。異常終了時の残存ファイルは次回 STALE と表示し、自動印刷しません。必要に応じて停止後に spool フォルダーを点検してください。XP の印刷完了表示はホストでの印刷成功を保証しません。
- 設定は 1 台の XP と 1 台の出力先用です。管理者権限の Windows サービスではありません。紙面の再現性はドライバーと機種に依存します。

## 参考資料

- [Ghostscript の Windows プリンター出力](https://ghostscript.readthedocs.io/en/latest/Devices.html#ms-windows-printers)
- [Windows と .NET Framework](https://learn.microsoft.com/ja-jp/dotnet/framework/install/on-windows-and-server)
- [Windows XP での MS Publisher Color Printer の選択画面](https://www.konicaminolta.jp/business/support/printers/faq/pdf/mc1650en_ps_print.pdf)（1 ページのドライバー選択部分のみ。ポートは本書どおり RAW を使用）
