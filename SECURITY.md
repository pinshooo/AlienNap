# Security and privacy

This beta targets a single active Windows 11 x64 console session, with a standard user token. The command and wake pipes both check account and session, reject remote clients and use first-instance ownership. AlienNap also checks the server process image path. A separately launched worker must receive a request from a verified process. Independent recovery matches the monitor and sleep request under DDC and record exclusion. Off requires an unlocked physical console and a live helper at the final guard. A cancellation arriving after that guard can only be handled by recovery after the driver operation.

Beta hardware validation covers one user at the local console. Recovery across user/session switching or physical-console disconnect is unverified. Confirm the display is on and the pending record has cleared, then quit AlienNap before making those transitions.

Beta版の実機検証対象は、単一ユーザーのローカルコンソール環境です。別ユーザー・セッションへの切り替えや物理コンソール離脱をまたぐ復帰動作は未検証です。切り替える場合は画面の点灯と未復帰記録の解消を確認し、AlienNapを終了してから操作してください。

Saved configurations keep the AW3426DW identity and a digest of the verified display configuration in the per-user settings. The worker checks the current route, device identity, EDID and layout under the DDC lock before Off. Incomplete route information holds Off. Recovery continues to use the device and request in the pending wake record. Windows route enumeration and the DDC driver write are separate operations, so a hot-plug can still race with the write.

保存済み構成には対象AW3426DWの識別子と表示構成の照合用ハッシュが含まれます。ワーカーはDDC排他内で、消灯直前に経路・機器ID・EDID・配置を確認します。表示経路の情報が不完全な場合は消灯を保留し、復帰には未復帰記録の機器IDと要求IDを使います。Windowsの表示列挙とドライバーへのDDC書き込みの間に接続が変わる余地は残ります。

The active log and up to three archives are capped at 1 MiB per file. Rotation uses a per-user global mutex across sessions. The first successful write in a process also trims oversized legacy files to their latest complete lines. Inaccessible files may remain until a later successful cleanup, and logging can skip entries during contention. Exception summaries omit free-form messages and raw worker output. The existing location and identifier redaction still applies. Review older logs before sharing them.

ログは現行1本と履歴最大3本を各1 MiBに制限し、同じユーザーの別セッションも含めて排他します。旧版の上限超過ログは回転・初回書き込み時に末尾の完全な行を残して切り詰めます。アクセスできないファイルは後続の正常な処理まで残り、混雑時のログは欠落する場合があります。任意の例外本文と子プロセスの生出力はログに残さず、従来の伏字も適用します。

Processes with the same user permissions can access files that user can access. The pipe and executable-path checks do not protect against replacement of the EXE or other interference by a malicious same-user process. Run one AlienNap version from a trusted folder. Administrator access and physical display/driver behavior are outside this isolation boundary.

The response wait and command start have separate time limits. An exit code of 6 means the outcome may be unknown. Inspect the history before reissuing commands. In particular, avoid automatically replaying `toggle`.

## Shared PCs and executable paths

Machine-wide locks coordinate AlienNap's resident process and DDC worker operations across sessions. A local account on a shared PC may prevent startup or DDC operations by reserving a lock name, holding a lock, or blocking access to it. AlienNap stops the affected operation if the lock cannot be opened. If this happens while the monitor is already off, software wake may also fail. Keep the wake record and use the monitor's physical power button if needed.

IPC verifies the peer's executable path. Launch the panel and CLI using the same full path to the executable in its actual extracted folder. Symbolic links, junctions, `subst` drives, and 8.3 short paths are unsupported. Windows can report a different path for the same file through an alias and IPC may be rejected.

共有PCではローカルユーザーがPC全体のロックを先に確保したり、ロックへのアクセスを妨げたりすることで、AlienNapの起動やDDC通信を阻害できる場合があります。ロックを開けない場合は該当操作を中止します。消灯中にソフトウェアで復帰できないときは、未復帰記録を保持し、必要に応じて物理電源ボタンで復帰してください。

IPCは相手のEXEパスを照合します。常駐側とCLIで、実際の展開先にあるEXEの同じフルパスを使ってください。シンボリックリンク、ジャンクション、`subst` ドライブ、8.3形式の短縮パスはサポート対象外です。同じファイルでもWindowsが異なるパスを返し、IPCが拒否される場合があります。

## Verification scope

The final beta.3 candidate passed 645 checks without monitor writes. The earlier beta.3 build used for hardware tests passed 531. The 366 beta.2 checks cover command parsing and timeouts, isolated named pipes and child processes, mutex contention and access denial, watch-helper recovery and disarm, pre-write sleep cancellation, lock/disconnect state transitions, concurrent log rotation, settings migration, display-route matching and rejection of incomplete enumeration, recovery readback retries, and icon loading. The fixtures perform no DDC writes. Review the [verification and known limitations](docs/en/operation.md#verification-and-known-limitations) for the current hardware scope.

beta.3最終候補ではモニター書き込みなしで645件に合格しました。実機試験に使用した修正前のbeta.3は531件です。beta.2の366件の自己テストはCLIの構文とタイムアウト、隔離したパイプと子プロセス、排他とアクセス拒否、独立復帰監視と解除、消灯直前の取り消し、ロック・セッション離脱の状態遷移、ログの同時回転、設定移行、疑似データによる表示経路照合・不完全な列挙の拒否・復帰後の再試行、アイコンの読み込みを確認します。DDC書き込みは行いません。実機確認の状況は[検証範囲と既知の制限](docs/ja/operation.md#検証範囲と既知の制限)を参照してください。

## Reporting

Use [GitHub Private vulnerability reporting](https://github.com/pinshooo/AlienNap/security/advisories/new), which is enabled for this repository. You can also open **Security → Advisories → Report a vulnerability**. GitHub sign-in is required to submit a report. Keep vulnerability details out of public Issues and Discussions. Include the AlienNap version, Windows version, reproduction steps, observed behavior, and the minimum relevant log excerpt. For ordinary bugs without security-sensitive details, use [Issues](https://github.com/pinshooo/AlienNap/issues).

Before sharing diagnostics, copy just the necessary lines and remove Windows names, PC names, full paths, SIDs, serial numbers, service tags, device instance IDs, EDID data and hashes, and any account or credential material. Review screenshots for the same information. Configuration names can contain personal information. Avoid publishing settings, pending wake files, full logs or crash dumps. Older AlienNap versions can include raw executable paths and device identifiers in logs.

有効化済みの [GitHub Private vulnerability reporting](https://github.com/pinshooo/AlienNap/security/advisories/new) を使用してください。**Security → Advisories → Report a vulnerability** からも開けます。送信にはGitHubへのサインインが必要です。AlienNapとWindowsのバージョン、再現手順、実際の動作、必要最小限のログを送信し、脆弱性の詳細を公開IssueやDiscussionに投稿しないでください。機密性のない通常の不具合は [Issues](https://github.com/pinshooo/AlienNap/issues) で報告できます。共有前に、ユーザー名・PC名・パス・SID・モニター識別情報・アカウント情報を伏せてください。構成名も個人情報を含む可能性があります。設定ファイル、未復帰記録、ログ全体、クラッシュダンプの公開は避けてください。
