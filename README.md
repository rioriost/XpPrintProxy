# XpPrintProxy

[![Windows build and test](https://github.com/rioriost/XpPrintProxy/actions/workflows/windows.yml/badge.svg)](https://github.com/rioriost/XpPrintProxy/actions/workflows/windows.yml)
[![MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

Print from a Windows XP guest to a printer installed on the Windows 11 host. XpPrintProxy accepts RAW PostScript over a VMware host-only network and uses Ghostscript's `mswinpr2` device to print through the host's Windows driver. The printer needs neither a Windows XP driver nor native PostScript support.

Windows XP 用のドライバーがないプリンターを VMware 上の XP から利用するための C# 製プロキシーです。XP のアプリケーションから通常の操作で印刷できます。

**[Windows x64 版 ZIP をダウンロード](https://github.com/rioriost/XpPrintProxy/releases/latest/download/XpPrintProxy-1.0.0-win-x64.zip)** · [日本語の詳細手順](README.ja.md) · [Releases and SHA-256 checksums](https://github.com/rioriost/XpPrintProxy/releases/latest)

## Quick start / 導入手順

1. Confirm the printer works on Windows 11 x64. Install [Ghostscript for Windows x64](https://www.ghostscript.com/releases/gsdnld.html) separately. Extract the release ZIP to a local folder.
2. Use a dedicated VMware host-only adapter (usually VMnet1). Run `setup.cmd` on Windows 11, select the adapter and printer and enter the XP guest's IP address. Use `test-print.cmd` for a local A4 test.
3. Start `receive-only.cmd` on the host. On XP, add a local printer with the following settings. See the [guide](README.ja.md) for firewall setup.
4. Send a test page from XP. After seeing `DRY-RUN`, stop the proxy with Ctrl+C. Run `print.cmd` and resend the page to print it.

| XP setting / XP 側の項目 | Value / 設定値 |
| --- | --- |
| Driver / ドライバー | Generic → MS Publisher Color Printer |
| Port / ポート | Standard TCP/IP Port |
| Destination / 接続先 | Windows 11 host-only IPv4 address |
| Protocol / プロトコル | RAW, TCP 9100 |
| SNMP / 双方向通信 | Off |

**Security / 注意** — RAW TCP has no authentication or encryption. Use only trusted input and a dedicated host-only network. Keep Ghostscript updated. Run the proxy as a standard user. Never expose the listener to the LAN or the Internet.

実行中は XP からの PostScript をホストで処理します。印刷データの送信元を信頼できる XP に限定し、物理 LAN やインターネットには公開しないでください。

## Build and test

Run `build.cmd` on Windows x64 using the .NET Framework 4.8 family compiler. The tests exercise configuration, loopback TCP, PostScript handling, timeouts, failure recovery and a mock renderer. They do not use a physical printer. Windows CI also verifies the extracted executable starts. The workflow retains build artifacts for 30 days and creates the versioned release on its first successful main build. It does not replace existing releases.

## License

[MIT License](LICENSE) © 2026 Rio Fujita. Ghostscript is an external dependency with its own [license terms](https://www.ghostscript.com/licensing/). No Ghostscript binaries or printer drivers are bundled.
