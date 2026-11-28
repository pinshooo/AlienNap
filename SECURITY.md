# Security and privacy

This beta targets a single active Windows 11 x64 console session, with a standard user token. Named pipes check account and session, reject remote clients and use first-instance ownership. AlienNap also checks the server process image path. A separately launched worker must receive a request from a verified process. The independent wake helper retains its authenticated wake request if the UI exits.

Processes with the same user permissions can access files that user can access. The pipe and executable-path checks do not protect against replacement of the EXE or other interference by a malicious same-user process. Run one AlienNap version from a trusted folder. Administrator access and physical display/driver behavior are outside this isolation boundary.

The response wait and command start have separate time limits. An exit code of 6 means the outcome may be unknown. Inspect the history before reissuing commands. In particular, avoid automatically replaying `toggle`.

## Shared PCs and executable paths

Machine-wide locks coordinate AlienNap's resident process and DDC worker operations across sessions. A local account on a shared PC may prevent startup or DDC operations by reserving a lock name, holding a lock, or blocking access to it. AlienNap stops the affected operation if the lock cannot be opened. If this happens while the monitor is already off, software wake may also fail. Keep the wake record and use the monitor's physical power button if needed.

IPC verifies the peer's executable path. Launch the panel and CLI using the same full path to the executable in its actual extracted folder. Symbolic links, junctions, `subst` drives, and 8.3 short paths are unsupported. Windows can report a different path for the same file through an alias and IPC may be rejected.

共有PCではローカルユーザーがPC全体のロックを先に確保したり、ロックへのアクセスを妨げたりすることで、AlienNapの起動やDDC通信を阻害できる場合があります。ロックを開けない場合は該当操作を中止します。消灯中にソフトウェアで復帰できないときは、未復帰記録を保持し、必要に応じて物理電源ボタンで復帰してください。

IPCは相手のEXEパスを照合します。常駐側とCLIで、実際の展開先にあるEXEの同じフルパスを使ってください。シンボリックリンク、ジャンクション、`subst` ドライブ、8.3形式の短縮パスはサポート対象外です。同じファイルでもWindowsが異なるパスを返し、IPCが拒否される場合があります。

## Verification scope

The self-tests cover command parsing and timeouts, isolated named pipes and child processes, mutex contention and access denial, target selection and recovery logic with fixtures, settings compatibility, and icon loading. They perform no DDC writes. The tests do not exercise Windows account or session switching, real display power and wake, hot-plug, screen sharing, or notification rendering by the Windows shell. See the [hardware checks](docs/en/upgrade-rollback.md#hardware-checks).

自己テストはCLIの構文とタイムアウト、隔離したパイプと子プロセス、排他とアクセス拒否、疑似データによる対象選定・復帰処理、設定互換性、アイコンの読み込みを確認します。DDC書き込みは行いません。ユーザー・セッション切り替え、実機の消灯・復帰、接続変更、画面共有、Windowsの通知表示は自己テストの範囲外です。メンテナーによる実機確認の範囲は[日本語README](README.ja.md#プライバシーと検証範囲)を参照してください。

## Reporting

Use GitHub Private vulnerability reporting once the public repository is available. Open its **Security** tab, select **Advisories**, and click **Report a vulnerability**. Submit vulnerability details through that form and keep them out of public Issues and Discussions. Include the AlienNap version, Windows version, reproduction steps, observed behavior, and the minimum relevant log excerpt.

Before sharing diagnostics, copy just the necessary lines and remove Windows names, PC names, full paths, SIDs, serial numbers, service tags, device instance IDs, EDID data and hashes, and any account or credential material. Review screenshots for the same information. Avoid publishing settings, pending wake files, full logs or crash dumps. Older AlienNap versions can include raw executable paths and device identifiers in logs.

公開後は GitHub の Private vulnerability reporting を使用します。リポジトリの **Security → Advisories → Report a vulnerability** から、AlienNapとWindowsのバージョン、再現手順、実際の動作、必要最小限のログを送信してください。脆弱性の詳細を公開IssueやDiscussionに投稿しないでください。共有前に、ユーザー名・PC名・パス・SID・モニター識別情報・アカウント情報を伏せてください。旧版のログと設定は特に注意が必要です。
